using System.Numerics;
using System.Runtime.InteropServices;
using HowdySim.Sim;

namespace HowdySim.Game;

[StructLayout(LayoutKind.Sequential, Pack = 4)] public struct Vtx { public Vector3 P; public uint N, C; }
[StructLayout(LayoutKind.Sequential, Pack = 4)] public struct TxtVtx { public Vector3 P; public Vector2 U; public uint C; }

/// <summary>What a surface is made of. The numbers are read by the mesh shader.</summary>
public enum Mat : byte { Plain, Siding, Boards, Brick, Log, Stone, Shingle, Tin, Glass, Flame, Leaf, Floor, Cloth, Metal, Plaster, Earth, Blade, Fur, Lamp, Canvas, Paper, Clean, Flag, Linen, Potted }

/// <summary>Builds flat-shaded shapes. Everything in the game is made from these few primitives.</summary>
public sealed class Mb
{
    public readonly List<Vtx> V = new(); public readonly List<uint> I = new();
    public Matrix4x4 M = Matrix4x4.Identity; public Func<Vector3, Vector3> Map; uint _c; public uint Colour { get => _c; set => _c = value; }
    /// <summary>Set while a damaged house is being built: everything goes through it and comes out in pieces.</summary>
    public Breaker Break;
    public int Mark => I.Count;

    // Boards lie on walls and caps on chimneys, often in the very same plane. Every colour in a model gets a rank in the order it is first used, and
    // the shader draws each rank half a millimetre nearer, so the thing added later always wins and nothing flickers.
    readonly Dictionary<int, Dictionary<uint, int>> _ranks = new(); int _group; uint _rankC; int _rank = int.MinValue;
    /// <summary>Starts counting ranks from <paramref name="from"/>. Below zero lies behind everything else, which is where rooms belong as seen against the shell of the house.</summary>
    public void Ranks(int from, bool anew = false) { _group = from; _rank = int.MinValue; if (anew) _ranks.Remove(from); }
    int Rank() { if (_rank != int.MinValue && _rankC == _c) return _rank; if (!_ranks.TryGetValue(_group, out var d)) _ranks[_group] = d = new(); if (!d.TryGetValue(_c, out var n)) d[_c] = n = d.Count; _rankC = _c; return _rank = Math.Clamp(_group + Math.Min(n, 26), -127, 127); }

    public static uint Rgb(int hex, Mat m = Mat.Plain) => (uint)(hex >> 16 & 255) | (uint)(hex >> 8 & 255) << 8 | (uint)(hex & 255) << 16 | (uint)m << 24;
    public static int Mix(int a, int b, float t) { int F(int s) => (int)Mx.Lerp(a >> s & 255, b >> s & 255, t); return F(16) << 16 | F(8) << 8 | F(0); }
    public static int Dim(int a, float k) { int F(int s) => Math.Clamp((int)((a >> s & 255) * k), 0, 255); return F(16) << 16 | F(8) << 8 | F(0); }
    public Mb Use(int hex, Mat m = Mat.Plain) { _c = Rgb(hex, m); return this; }
    public Mb At(float x, float y, float z, float yaw = 0, float scale = 1) { M = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateRotationZ(yaw) * Matrix4x4.CreateTranslation(x, y, z); return this; }
    public Mb Home() { M = Matrix4x4.Identity; return this; }

    Vector3 T(Vector3 p) { p = Vector3.Transform(p, M); return Map != null ? Map(p) : p; }
    static uint Pack(Vector3 n) { uint B(float f) => (uint)(byte)(sbyte)Math.Clamp(MathF.Round(f * 127), -127, 127); return B(n.X) | B(n.Y) << 8 | B(n.Z) << 16; }

    void Face(Vector3 mid, ReadOnlySpan<Vector3> p)
    {
        var n = Vector3.Zero; for (var i = 1; i + 1 < p.Length; i++) n += Vector3.Cross(p[i] - p[0], p[i + 1] - p[0]); if (n.LengthSquared() < 1e-12f) return; n = Vector3.Normalize(n);
        var c = Vector3.Zero; foreach (var q in p) c += q; c /= p.Length; if (Vector3.Dot(n, c - mid) < 0) n = -n;
        var k = (uint)V.Count; var pn = Pack(n) | (uint)(byte)(sbyte)Rank() << 24; foreach (var q in p) V.Add(new Vtx { P = q, N = pn, C = _c }); for (var i = 1; i + 1 < p.Length; i++) { I.Add(k); I.Add(k + (uint)i); I.Add(k + (uint)i + 1); }
    }
    /// <summary>A flat polygon whose front is the side away from <paramref name="behind"/>.</summary>
    public Mb Poly(Vector3 behind, params Vector3[] p) { if (Break != null) { var o = Vector3.Zero; foreach (var e in p) o += e; if (Break.Lump(o / p.Length, default, _c)) return this; } Span<Vector3> q = stackalloc Vector3[p.Length]; for (var i = 0; i < p.Length; i++) q[i] = T(p[i]); Face(T(behind), q); return this; }

    /// <summary>A flag: one sheet of cloth in upright strips. All of it is laid at the top of the pole; the shader hangs it out in the wind and prints it.</summary>
    public Mb Flag(Vector3 top, float size = 1, int n = 20)
    {
        _c = Rgb(0, Mat.Flag); if (Break != null && Break.Lump(top, default, _c)) return this; var at = T(top); var pn = Pack(Vector3.UnitY) | (uint)(byte)(sbyte)Rank() << 24; var k = (uint)V.Count;
        for (var i = 0; i <= n; i++) for (var j = 0; j < 2; j++) V.Add(new Vtx { P = at, N = pn, C = (uint)MathF.Round(255f * i / n) | (uint)(j * 255) << 8 | (uint)MathF.Round(size / 4 * 255) << 16 | (uint)Mat.Flag << 24 }); for (uint i = 0; i < n; i++) { var a = k + i * 2; I.Add(a); I.Add(a + 1); I.Add(a + 3); I.Add(a); I.Add(a + 3); I.Add(a + 2); } return this;
    }

    /// <summary>A box with a separate top, so it can taper or lean.</summary>
    public Mb Hull(Vector3 a0, Vector3 a1, Vector3 a2, Vector3 a3, Vector3 b0, Vector3 b1, Vector3 b2, Vector3 b3) => Break != null && Break.Split(this, [a0, a1, a2, a3, b0, b1, b2, b3]) ? this : Raw(a0, a1, a2, a3, b0, b1, b2, b3);
    public Mb Raw(Vector3 a0, Vector3 a1, Vector3 a2, Vector3 a3, Vector3 b0, Vector3 b1, Vector3 b2, Vector3 b3)
    {
        Span<Vector3> p = [T(a0), T(a1), T(a2), T(a3), T(b0), T(b1), T(b2), T(b3)]; var m = Vector3.Zero; foreach (var q in p) m += q; m /= 8;
        Face(m, [p[0], p[1], p[2], p[3]]); Face(m, [p[4], p[5], p[6], p[7]]); for (var i = 0; i < 4; i++) { var j = (i + 1) & 3; Face(m, [p[i], p[j], p[4 + j], p[4 + i]]); }
        return this;
    }
    public Mb Box(float x0, float y0, float z0, float x1, float y1, float z1) => Hull(new(x0, y0, z0), new(x1, y0, z0), new(x1, y1, z0), new(x0, y1, z0), new(x0, y0, z1), new(x1, y0, z1), new(x1, y1, z1), new(x0, y1, z1));
    public Mb Cube(float cx, float cy, float cz, float sx, float sy, float sz) => Box(cx - sx / 2, cy - sy / 2, cz - sz / 2, cx + sx / 2, cy + sy / 2, cz + sz / 2);
    /// <summary>A block that is (sx0, sy0) at the bottom and (sx1, sy1) at the top, the top shifted by (ox, oy).</summary>
    public Mb Taper(float cx, float cy, float z0, float z1, float sx0, float sy0, float sx1, float sy1, float ox = 0, float oy = 0) { float a = sx0 / 2, b = sy0 / 2, c = sx1 / 2, d = sy1 / 2, tx = cx + ox, ty = cy + oy; return Hull(new(cx - a, cy - b, z0), new(cx + a, cy - b, z0), new(cx + a, cy + b, z0), new(cx - a, cy + b, z0), new(tx - c, ty - d, z1), new(tx + c, ty - d, z1), new(tx + c, ty + d, z1), new(tx - c, ty + d, z1)); }

    /// <summary>A round bar from a to b.</summary>
    public Mb Rod(Vector3 a, Vector3 b, float ra, float rb, int n = 6, bool caps = true, float turn = 0) => Break != null && Break.Rod(this, a, b, ra, rb, n, caps, turn) ? this : RawRod(a, b, ra, rb, n, caps, turn);
    public Mb RawRod(Vector3 a, Vector3 b, float ra, float rb, int n = 6, bool caps = true, float turn = 0)
    {
        var d = b - a; if (d.LengthSquared() < 1e-9f) return this; d = Vector3.Normalize(d); var s = Vector3.Normalize(Vector3.Cross(d, MathF.Abs(d.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitX)); var t = Vector3.Cross(d, s);
        Span<Vector3> p = stackalloc Vector3[n], q = stackalloc Vector3[n]; for (var i = 0; i < n; i++) { var g = (i + turn) * MathF.Tau / n; var o = s * MathF.Cos(g) + t * MathF.Sin(g); p[i] = T(a + o * ra); q[i] = T(b + o * rb); }
        var m = T((a + b) / 2); for (var i = 0; i < n; i++) { var j = (i + 1) % n; if (rb < 1e-4f) Face(m, [p[i], p[j], q[i]]); else if (ra < 1e-4f) Face(m, [p[i], q[j], q[i]]); else Face(m, [p[i], p[j], q[j], q[i]]); }
        if (caps) { if (ra > 1e-4f) Face(m, p); if (rb > 1e-4f) Face(m, q); }
        return this;
    }
    public Mb Post(float x, float y, float z0, float z1, float r, int n = 6) => Rod(new(x, y, z0), new(x, y, z1), r, r, n);

    /// <summary>A lumpy ball: rocks, tree crowns, heads, sacks.</summary>
    public Mb Ball(Vector3 c, Vector3 r, int rings = 4, int seg = 7, float lump = 0, int seed = 0, float from = -1, float to = 1)
    {
        if (Break != null && Break.Lump(c, r, _c)) return this; var p = new Vector3[rings + 1, seg]; for (var i = 0; i <= rings; i++) { var a = Mx.Lerp(from, to, i / (float)rings) * MathF.PI / 2; for (var j = 0; j < seg; j++) { var g = (j + (i & 1) * 0.5f) * MathF.Tau / seg; var k = 1 + lump * (Mx.Hash01(i * 31 + (i == 0 || i == rings ? 0 : j), seed, 5) - 0.5f) * 2; p[i, j] = T(c + new Vector3(MathF.Cos(a) * MathF.Cos(g) * r.X, MathF.Cos(a) * MathF.Sin(g) * r.Y, MathF.Sin(a) * r.Z) * k); } }
        var m = T(c); for (var i = 0; i < rings; i++) for (var j = 0; j < seg; j++) { var k = (j + 1) % seg; if ((i & 1) == 0) { Tri(m, p[i, j], p[i, k], p[i + 1, j]); Tri(m, p[i, k], p[i + 1, k], p[i + 1, j]); } else { Tri(m, p[i, j], p[i, k], p[i + 1, k]); Tri(m, p[i, j], p[i + 1, k], p[i + 1, j]); } }
        return this;
    }
    void Tri(Vector3 m, Vector3 a, Vector3 b, Vector3 c) => Face(m, [a, b, c]);

    /// <summary>A pitched roof over a rectangle, ridge along x when <paramref name="alongX"/>. Adds gable ends in their own colour.</summary>
    public Mb Gable(float x0, float y0, float x1, float y1, float z, float rise, bool alongX, float over, float thick, (int c, Mat m) roof, (int c, Mat m) end, int trim)
    {
        Vector3 P(float along, float across, float h) => alongX ? new(along, across, h) : new(across, along, h); float a0 = alongX ? x0 : y0, a1 = alongX ? x1 : y1, c0 = alongX ? y0 : x0, c1 = alongX ? y1 : x1, cm = (c0 + c1) / 2, half = (c1 - c0) / 2; var drop = rise * over / half;
        Use(end.c, end.m); if (Break == null) { Poly(P((a0 + a1) / 2, cm, z), P(a0, c0, z), P(a0, c1, z), P(a0, cm, z + rise)); Poly(P((a0 + a1) / 2, cm, z), P(a1, c0, z), P(a1, c1, z), P(a1, cm, z + rise)); }
        else
        {
            foreach (var (u, v) in new[] { (a0, a0 + 0.04f), (a1 - 0.04f, a1) }) Hull(P(u, c0, z), P(u, c1, z), P(v, c1, z), P(v, c0, z), P(u, cm, z + rise), P(u, cm, z + rise), P(v, cm, z + rise), P(v, cm, z + rise));
            Break.Bone = true; Use(0xC8A472, Mat.Boards); for (var a = a0 + 0.1f; a < a1; a += 0.6f) { foreach (var e in new[] { c0, c1 }) Hull(P(a, e, z - 0.02f), P(a + 0.05f, e, z - 0.02f), P(a + 0.05f, cm, z + rise - 0.02f), P(a, cm, z + rise - 0.02f), P(a, e, z - 0.16f), P(a + 0.05f, e, z - 0.16f), P(a + 0.05f, cm, z + rise - 0.16f), P(a, cm, z + rise - 0.16f)); Hull(P(a, c0, z), P(a + 0.05f, c0, z), P(a + 0.05f, c1, z), P(a, c1, z), P(a, c0, z + 0.1f), P(a + 0.05f, c0, z + 0.1f), P(a + 0.05f, c1, z + 0.1f), P(a, c1, z + 0.1f)); } Break.Bone = false;
        }
        foreach (var s in new[] { -1, 1 }) { var e = s < 0 ? c0 - over : c1 + over; Use(roof.c, roof.m); Hull(P(a0 - over, e, z - drop), P(a1 + over, e, z - drop), P(a1 + over, cm, z + rise), P(a0 - over, cm, z + rise), P(a0 - over, e, z - drop + thick), P(a1 + over, e, z - drop + thick), P(a1 + over, cm, z + rise + thick), P(a0 - over, cm, z + rise + thick)); }
        Use(trim); foreach (var a in new[] { a0 - over - 0.05f, a1 + over - 0.05f }) foreach (var s in new[] { -1, 1 }) { var e = s < 0 ? c0 - over : c1 + over; Hull(P(a, e, z - drop - 0.14f), P(a + 0.1f, e, z - drop - 0.14f), P(a + 0.1f, cm, z + rise - 0.14f), P(a, cm, z + rise - 0.14f), P(a, e, z - drop + thick + 0.02f), P(a + 0.1f, e, z - drop + thick + 0.02f), P(a + 0.1f, cm, z + rise + thick + 0.02f), P(a, cm, z + rise + thick + 0.02f)); }
        Use(Dim(roof.c, 0.8f)); Hull(P(a0 - over, cm - 0.12f, z + rise + thick - 0.04f), P(a1 + over, cm - 0.12f, z + rise + thick - 0.04f), P(a1 + over, cm + 0.12f, z + rise + thick - 0.04f), P(a0 - over, cm + 0.12f, z + rise + thick - 0.04f), P(a0 - over, cm - 0.06f, z + rise + thick + 0.06f), P(a1 + over, cm - 0.06f, z + rise + thick + 0.06f), P(a1 + over, cm + 0.06f, z + rise + thick + 0.06f), P(a0 - over, cm + 0.06f, z + rise + thick + 0.06f));
        return this;
    }
    public Mb Hip(float x0, float y0, float x1, float y1, float z, float rise, float over, int c, Mat m)
    {
        x0 -= over; y0 -= over; x1 += over; y1 += over; float w = x1 - x0, d = y1 - y0, r = Math.Min(w, d) / 2 * 0.86f; Vector3 a = new(x0, y0, z), b = new(x1, y0, z), e = new(x1, y1, z), f = new(x0, y1, z), g, h; if (w > d) { g = new(x0 + r, (y0 + y1) / 2, z + rise); h = new(x1 - r, (y0 + y1) / 2, z + rise); } else { g = new((x0 + x1) / 2, y0 + r, z + rise); h = new((x0 + x1) / 2, y1 - r, z + rise); }
        var mid = new Vector3((x0 + x1) / 2, (y0 + y1) / 2, z); Use(c, m); if (Break != null) { var t = new Vector3(0, 0, 0.08f); void Face4(Vector3 p, Vector3 q, Vector3 u, Vector3 v) => Hull(p - t, q - t, q, p, u - t, v - t, v, u); if (w > d) { Face4(a, b, g, h); Face4(f, e, g, h); Face4(a, f, g, g); Face4(b, e, h, h); } else { Face4(a, f, g, h); Face4(b, e, g, h); Face4(a, b, g, g); Face4(f, e, h, h); } } else if (w > d) { Poly(mid, a, b, h, g); Poly(mid, f, e, h, g); Poly(mid, a, f, g); Poly(mid, b, e, h); } else { Poly(mid, a, f, h, g); Poly(mid, b, e, h, g); Poly(mid, a, b, g); Poly(mid, f, e, h); }
        Use(Dim(c, 0.7f)); Box(x0, y0, z - 0.14f, x1, y1, z + 0.01f); return this;
    }
}
