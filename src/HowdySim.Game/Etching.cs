using System.Buffers.Binary;
using System.Numerics;

namespace HowdySim.Game;

/// <summary>
/// Packs a drawn sheet into the card's own small format (BC7, its sixth way of writing a block): sixteen dots in sixteen
/// bytes instead of sixty-four, sixteen steps between two colours chosen for each block. Ink on paper comes out as it went in.
/// </summary>
public static class Etching
{
    static readonly int[] Steps = [0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64];
    public static int Size(int n) => n * n;

    public static unsafe void Pack(byte[] px, int n, byte* to)
    {
        fixed (byte* from = px) { var f = from; Parallel.For(0, n / 4, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 3) }, by => { for (var bx = 0; bx < n / 4; bx++) Block(f + (by * 4L * n + bx * 4) * 4, n * 4, to + ((long)by * (n / 4) + bx) * 16); }); }
    }

    static unsafe void Block(byte* p, int row, byte* to)
    {
        Span<Vector3> c = stackalloc Vector3[16]; var mean = Vector3.Zero; for (var i = 0; i < 16; i++) { var q = p + (i >> 2) * row + (i & 3) * 4; mean += c[i] = new(q[0], q[1], q[2]); } mean /= 16;
        float xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0; foreach (var q in c) { var d = q - mean; xx += d.X * d.X; xy += d.X * d.Y; xz += d.X * d.Z; yy += d.Y * d.Y; yz += d.Y * d.Z; zz += d.Z * d.Z; }
        Vector3 a = mean, b = mean; Span<int> ix = stackalloc int[16]; ix.Clear();
        if (xx + yy + zz > 0.5f)
        {
            // the direction in which the colours of the block differ most
            var ax = xx >= yy && xx >= zz ? new Vector3(xx, xy, xz) : yy >= zz ? new Vector3(xy, yy, yz) : new Vector3(xz, yz, zz); for (var i = 0; i < 5; i++) { ax = new(xx * ax.X + xy * ax.Y + xz * ax.Z, xy * ax.X + yy * ax.Y + yz * ax.Z, xz * ax.X + yz * ax.Y + zz * ax.Z); var m = MathF.Max(MathF.Abs(ax.X), MathF.Max(MathF.Abs(ax.Y), MathF.Abs(ax.Z))); if (m < 1e-6f) break; ax /= m; }
            ax = Vector3.Normalize(ax); float lo = float.MaxValue, hi = float.MinValue; foreach (var q in c) { var t = Vector3.Dot(q - mean, ax); lo = MathF.Min(lo, t); hi = MathF.Max(hi, t); } a = mean + ax * lo; b = mean + ax * hi;
            Index(c, a, b, ix);
            // and the two ends once more, now that every dot has its step
            float aa = 0, ab = 0, bb = 0; Vector3 ra = default, rb = default; for (var i = 0; i < 16; i++) { var v = Steps[ix[i]] / 64f; var u = 1 - v; aa += u * u; ab += u * v; bb += v * v; ra += c[i] * u; rb += c[i] * v; }
            var det = aa * bb - ab * ab; if (det > 1e-3f) { a = (ra * bb - rb * ab) / det; b = (rb * aa - ra * ab) / det; }
        }
        static int Q(float v) => Math.Clamp((int)MathF.Round((v - 1) / 2), 0, 127); int r0 = Q(a.X), g0 = Q(a.Y), b0 = Q(a.Z), r1 = Q(b.X), g1 = Q(b.Y), b1 = Q(b.Z);
        Index(c, new(r0 * 2 + 1, g0 * 2 + 1, b0 * 2 + 1), new(r1 * 2 + 1, g1 * 2 + 1, b1 * 2 + 1), ix);
        if (ix[0] >= 8) { (r0, r1) = (r1, r0); (g0, g1) = (g1, g0); (b0, b1) = (b1, b0); for (var i = 0; i < 16; i++) ix[i] = 15 - ix[i]; } // the first dot has only three bits
        ulong x = 1ul << 6 | (ulong)r0 << 7 | (ulong)r1 << 14 | (ulong)g0 << 21 | (ulong)g1 << 28 | (ulong)b0 << 35 | (ulong)b1 << 42 | 127ul << 49 | 127ul << 56 | 1ul << 63, y = 1ul | (ulong)ix[0] << 1; for (var i = 1; i < 16; i++) y |= (ulong)ix[i] << (i * 4);
        BinaryPrimitives.WriteUInt64LittleEndian(new Span<byte>(to, 8), x); BinaryPrimitives.WriteUInt64LittleEndian(new Span<byte>(to + 8, 8), y);
    }
    static void Index(ReadOnlySpan<Vector3> c, Vector3 a, Vector3 b, Span<int> ix) { var d = b - a; var l = d.LengthSquared(); if (l < 1e-6f) { ix.Clear(); return; } d *= 15 / l; for (var i = 0; i < 16; i++) ix[i] = Math.Clamp((int)(Vector3.Dot(c[i] - a, d) + 0.5f), 0, 15); }

    /// <summary>Unpacks a sheet again, to see what the packing did to it.</summary>
    public static unsafe byte[] Unpack(byte* from, int n)
    {
        var o = new byte[n * n * 4]; for (var by = 0; by < n / 4; by++) for (var bx = 0; bx < n / 4; bx++) { var s = from + ((long)by * (n / 4) + bx) * 16; ulong x = BinaryPrimitives.ReadUInt64LittleEndian(new ReadOnlySpan<byte>(s, 8)), y = BinaryPrimitives.ReadUInt64LittleEndian(new ReadOnlySpan<byte>(s + 8, 8)); int E(int at) => (int)(x >> at & 127) * 2 + 1; for (var i = 0; i < 16; i++) { var k = Steps[i == 0 ? (int)(y >> 1 & 7) : (int)(y >> i * 4 & 15)]; var t = ((by * 4 + (i >> 2)) * n + bx * 4 + (i & 3)) * 4; for (var q = 0; q < 3; q++) o[t + q] = (byte)((E(7 + q * 14) * (64 - k) + E(14 + q * 14) * k + 32) >> 6); o[t + 3] = 255; } } return o;
    }
}
