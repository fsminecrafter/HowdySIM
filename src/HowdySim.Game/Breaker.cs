using System.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>One board, brick or beam that has come off a house: its middle, its half size, which way it lies and what it is made of.</summary>
public struct Shard { public Vector3 P, H; public Quaternion Q; public uint C; }

/// <summary>
/// Takes the plain blocks a house is drawn from and divides the damaged ones into what they are really made of: rows of
/// siding, floorboards, bricks, shingles. What is still there is drawn, what has gone since last time is handed over as
/// loose pieces of the same size, colour and place.
/// </summary>
public sealed class Breaker
{
    readonly record struct Grain(float Pitch, float Step, float Min, float Max, float Thin, bool Wood);
    static Grain Of(Mat m) => m switch
    {
        Mat.Siding => new(0.19f, 0.2f, 0.5f, 1.9f, 0.03f, true), Mat.Boards => new(0.24f, 0.2f, 0.6f, 2.0f, 0.05f, true), Mat.Floor => new(0.22f, 0.2f, 0.6f, 2.2f, 0.045f, true), Mat.Log => new(0.30f, 0.25f, 0.8f, 2.8f, 0.26f, true),
        Mat.Brick => new(0.17f, 0.13f, 0.26f, 0.9f, 0.14f, false), Mat.Stone => new(0.26f, 0.16f, 0.25f, 0.6f, 0.26f, false), Mat.Shingle => new(0.28f, 0.21f, 0.3f, 0.85f, 0.035f, true), Mat.Tin => new(0.56f, 0.25f, 0.6f, 1.6f, 0.02f, false),
        Mat.Plaster or Mat.Paper => new(0.34f, 0.17f, 0.3f, 0.8f, 0.03f, false), Mat.Glass => new(0.3f, 0.2f, 0.15f, 0.35f, 0.012f, false), Mat.Cloth or Mat.Linen or Mat.Canvas => new(0.5f, 0.25f, 0.4f, 1.0f, 0.03f, false), Mat.Earth => new(0.4f, 0.25f, 0.3f, 0.8f, 0.08f, false), _ => new(0.3f, 0.2f, 0.4f, 1.6f, 0.12f, true),
    };

    readonly Fabric _f, _was; readonly Func<Vector3, Vector3> _map; readonly int _seed; readonly List<Shard> _out; byte[] _look = new byte[4096];
    /// <summary>Set while the frame of the house is being drawn, which outlasts its boards and only shows where they are gone.</summary>
    public bool Bone;
    /// <summary>Nothing drawn now throws off pieces, because another part of the model already does.</summary>
    public bool Quiet;
    /// <summary>Overrides the grid for a whole thing at once, such as a table: 1 has just gone, 2 went before, 3 is there whatever happens.</summary>
    public int Force;

    public Breaker(Fabric now, Fabric was, Func<Vector3, Vector3> map, int seed, List<Shard> shards) { _f = now; _was = was; _map = map; _seed = seed; _out = shards; }

    public bool Gone(Vector3 p) => _f.Gone(p, !Bone);
    /// <summary>0 still there, 1 gone, 2 gone since the last time.</summary>
    public int Look(Vector3 p) => !_f.Gone(p, !Bone) ? 0 : _was == null || _was.Gone(p, !Bone) ? 1 : 2;
    float Rnd(int a, int b, int c = 0) => Mx.Hash01(a * 7919 + b * 31 + _seed, b * 17 + c, c + 3);

    static Vector3 At(ReadOnlySpan<Vector3> c, Vector3 q) { var lo = Vector3.Lerp(Vector3.Lerp(c[0], c[1], q.X), Vector3.Lerp(c[3], c[2], q.X), q.Y); var hi = Vector3.Lerp(Vector3.Lerp(c[4], c[5], q.X), Vector3.Lerp(c[7], c[6], q.X), q.Y); return Vector3.Lerp(lo, hi, q.Z); }
    static void Part(Mb m, ReadOnlySpan<Vector3> c, Vector3 lo, Vector3 hi, bool again = false)
    {
        var (a0, a1, a2, a3) = (At(c, lo), At(c, new(hi.X, lo.Y, lo.Z)), At(c, new(hi.X, hi.Y, lo.Z)), At(c, new(lo.X, hi.Y, lo.Z))); var (b0, b1, b2, b3) = (At(c, new(lo.X, lo.Y, hi.Z)), At(c, new(hi.X, lo.Y, hi.Z)), At(c, hi), At(c, new(lo.X, hi.Y, hi.Z))); if (again) m.Hull(a0, a1, a2, a3, b0, b1, b2, b3); else m.Raw(a0, a1, a2, a3, b0, b1, b2, b3);
    }

    /// <summary>Draws a block in pieces. Returns false when it is untouched and can be drawn whole.</summary>
    public bool Split(Mb m, ReadOnlySpan<Vector3> c)
    {
        if (Force == 3) return false; var lo = c[0]; var hi = c[0]; foreach (var q in c) { lo = Vector3.Min(lo, q); hi = Vector3.Max(hi, q); } if (Force == 0 && _f.Sound(lo, hi)) return Bone;
        Span<Vector3> d = [(c[1] - c[0] + c[2] - c[3] + c[5] - c[4] + c[6] - c[7]) / 4, (c[3] - c[0] + c[2] - c[1] + c[7] - c[4] + c[6] - c[5]) / 4, (c[4] - c[0] + c[5] - c[1] + c[6] - c[2] + c[7] - c[3]) / 4]; Span<float> len = [d[0].Length(), d[1].Length(), d[2].Length()];
        var thin = len[0] <= len[1] && len[0] <= len[2] ? 0 : len[1] <= len[2] ? 1 : 2; int x = (thin + 1) % 3, y = (thin + 2) % 3; if (len[thin] < 1e-5f) return true; var mat = (Mat)(m.Colour >> 24); var g = Of(mat);
        if (Force > 0) { if (Force != 1 || Quiet) return true; int u = len[x] >= len[y] ? x : y, v = u == x ? y : x, nu = Math.Clamp((int)MathF.Round(len[u] / 0.9f), 1, 12), nv = Math.Clamp((int)MathF.Round(len[v] / 0.42f), 1, 8); for (var j = 0; j < nv; j++) for (var i = 0; i < nu; i++) { var a = Vector3.Zero; var b = Vector3.One; a[u] = i / (float)nu; b[u] = (i + 1f) / nu; a[v] = j / (float)nv; b[v] = (j + 1f) / nv; Shed(c, a, b, u, v, thin, g, m.Colour, len[thin] < 0.2f); } return true; }
        if (len[thin] > 0.75f) { Shell(m, c, len); return true; }

        // which way the rows run, the same way the surface is painted
        float upx = MathF.Abs(d[x].Z) / len[x], upy = MathF.Abs(d[y].Z) / len[y]; int row, run; switch (mat)
        {
            case Mat.Siding: case Mat.Brick: case Mat.Log: case Mat.Stone: case Mat.Shingle: case Mat.Paper: case Mat.Plaster: row = MathF.Max(upx, upy) > 0.3f ? upx > upy ? x : y : len[x] < len[y] ? x : y; run = row == x ? y : x; break;
            case Mat.Boards: case Mat.Tin: run = MathF.Max(upx, upy) > 0.3f && MathF.Min(len[x], len[y]) > 0.3f ? upx > upy ? x : y : len[x] > len[y] ? x : y; row = run == x ? y : x; break;
            case Mat.Floor: { var o = _map(Vector3.Zero); var mx = _map(d[x]) - o; row = MathF.Abs(mx.X) > MathF.Abs(mx.Y) ? x : y; run = row == x ? y : x; break; }
            default: run = len[x] > len[y] ? x : y; row = run == x ? y : x; break;
        }
        float lr = len[run], lw = len[row]; var half = new Vector3(0.5f); var p0 = half; p0[row] = 0; var p1 = half; p1[row] = 1; var q0 = _map(At(c, p0)); var q1 = _map(At(c, p1)); var dir = (q1 - q0) / MathF.Max(1e-5f, (q1 - q0).Length()); var f0 = MathF.Abs(dir.Z) > 0.3f ? q0.Z / dir.Z : Vector3.Dot(q0, dir);
        Span<float> cut = stackalloc float[130]; var nr = 0; cut[nr++] = 0; var first = (int)MathF.Ceiling((f0 + 0.03f) / g.Pitch); if (lw > g.Pitch * 1.35f) for (var k = first; nr < 128 && k * g.Pitch < f0 + lw - 0.03f; k++) cut[nr++] = (k * g.Pitch - f0) / lw; cut[nr] = 1; var n = Math.Clamp((int)MathF.Ceiling(lr / g.Step), 1, 400); if (_look.Length < nr * n) _look = new byte[nr * n];

        var any = false; for (var r = 0; r < nr; r++)
        {
            var id = first + r; var slip = mat == Mat.Brick ? ((id & 1) * 0.13f + (Rnd(id, 5) - 0.5f) * 0.16f) / lr : (Rnd(id, 1) - 0.5f) * 0.34f / lr; var bump = (Rnd(id, 2) - 0.5f) * 0.16f / MathF.Max(0.2f, lw); var p = half; p[row] = Math.Clamp((cut[r] + cut[r + 1]) / 2 + bump, 0.01f, 0.99f);
            for (var i = 0; i < n; i++) { p[run] = Math.Clamp((i + 0.5f) / n + slip + (g.Wood ? 0 : (Rnd(id, i, 7) - 0.5f) * 0.12f / lr), 0.01f, 0.99f); var s = (byte)Look(At(c, p)); _look[r * n + i] = s; any |= s != 0; }
        }
        if (!any) return false; var full = -1; var keep = m.Colour; var pale = Mb.Rgb(0xD9BC8E); void Flush(Mb mb, ReadOnlySpan<Vector3> cc, ReadOnlySpan<float> ct, int to) { if (full < 0) return; var a = Vector3.Zero; var b = Vector3.One; a[row] = ct[full]; b[row] = ct[to]; Part(mb, cc, a, b); full = -1; }
        for (var r = 0; r < nr; r++)
        {
            var whole = true; for (var i = 0; i < n && whole; i++) whole = _look[r * n + i] == 0; if (whole) { if (full < 0) full = r; continue; } Flush(m, c, cut, r); var id = first + r;
            for (var i = 0; i < n;)
            {
                var s = _look[r * n + i]; var j = i + 1; while (j < n && _look[r * n + j] == s) j++; var a = Vector3.Zero; var b = Vector3.One; a[row] = cut[r]; b[row] = cut[r + 1]; a[run] = i / (float)n; b[run] = j / (float)n;
                if (s == 0)
                {
                    var ea = i > 0; var eb = j < n; if (ea) a[run] = MathF.Max(0, a[run] + (Rnd(id, i, 11) - 0.5f) * 0.12f / lr); if (eb) b[run] = MathF.Min(1, b[run] + (Rnd(id, j, 13) - 0.5f) * 0.12f / lr); if (b[run] > a[run]) Part(m, c, a, b);
                    if (g.Wood && len[thin] < 0.3f) { m.Colour = pale; if (ea) Splinter(m, c, run, row, thin, cut[r], cut[r + 1], a[run], -1, lr, id, i); if (eb) Splinter(m, c, run, row, thin, cut[r], cut[r + 1], b[run], 1, lr, id, j); m.Colour = keep; }
                }
                else if (s == 2 && !Quiet) for (var at = i; at < j;) { var l = Math.Max(1, (int)MathF.Round(Mx.Lerp(g.Min, g.Max, Rnd(id, at, 17)) / lr * n)); if (j - at - l < Math.Max(1, g.Min * 0.6f / lr * n)) l = j - at; a[run] = at / (float)n; b[run] = (at + l) / (float)n; Shed(c, a, b, run, row, thin, g, keep, false); at += l; }
                i = j;
            }
        }
        Flush(m, c, cut, nr); return true;

    }
    /// <summary>The broken end of a board: a few pale spikes where the paint stops.</summary>
    void Splinter(Mb m, ReadOnlySpan<Vector3> c, int run, int row, int thin, float r0, float r1, float at, int way, float lr, int id, int i)
    {
        for (var k = 0; k < 2; k++)
        {
            var w0 = r0 + (r1 - r0) * (k + Rnd(id, i, 19 + k) * 0.35f) / 2; var w1 = MathF.Min(r1, w0 + (r1 - r0) * (0.22f + 0.2f * Rnd(id, i, 23 + k))); var far = Math.Clamp(at + (0.03f + 0.13f * Rnd(id, i, 29 + k)) / lr * way, 0, 1); var back = Math.Clamp(at - way * 0.01f / lr, 0, 1); var mid = (w0 + w1) / 2; Vector3 P(float s, float w, float t) { var q = Vector3.Zero; q[run] = s; q[row] = w; q[thin] = t; return q; }
            m.Raw(At(c, P(back, w0, 0.12f)), At(c, P(back, w1, 0.12f)), At(c, P(back, w1, 0.88f)), At(c, P(back, w0, 0.88f)), At(c, P(far, mid, 0.3f)), At(c, P(far, mid, 0.3f)), At(c, P(far, mid, 0.7f)), At(c, P(far, mid, 0.7f)));
        }
    }

    /// <summary>A thick block is really hollow: four walls and a lid.</summary>
    void Shell(Mb m, ReadOnlySpan<Vector3> c, ReadOnlySpan<float> len)
    {
        float s = 0.12f / len[0], t = 0.12f / len[1], r = 0.12f / len[2]; Part(m, c, new(0, 0, 0), new(1, t, 1), true); Part(m, c, new(0, 1 - t, 0), new(1, 1, 1), true); Part(m, c, new(0, t, 0), new(s, 1 - t, 1), true); Part(m, c, new(1 - s, t, 0), new(1, 1 - t, 1), true); Part(m, c, new(s, t, 1 - r), new(1 - s, 1 - t, 1), true);
    }

    void Shed(ReadOnlySpan<Vector3> c, Vector3 lo, Vector3 hi, int run, int row, int thin, Grain g, uint colour, bool whole)
    {
        var mid = (lo + hi) / 2; Vector3 Way(ReadOnlySpan<Vector3> cc, int a) { var p = mid; p[a] = lo[a]; var q = mid; q[a] = hi[a]; return _map(At(cc, q)) - _map(At(cc, p)); }
        var x = Way(c, run); var y = Way(c, row); var z = Way(c, thin); float lx = x.Length(), ly = y.Length(), lz = z.Length(); if (lx < 0.02f || ly < 0.004f) return; x /= lx; y -= x * Vector3.Dot(x, y); if (y.LengthSquared() < 1e-8f) return; y = Vector3.Normalize(y); z = Vector3.Cross(x, y);
        _out.Add(new Shard { P = _map(At(c, mid)), H = new Vector3(lx, ly, whole ? lz : MathF.Min(lz, g.Thin)) / 2, Q = Turn(x, y, z), C = colour });
    }
    static Quaternion Turn(Vector3 x, Vector3 y, Vector3 z) => Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1)));

    /// <summary>Round bars, such as posts, pipes and chimneys, come apart in lengths of about a metre.</summary>
    public bool Rod(Mb m, Vector3 a, Vector3 b, float ra, float rb, int n, bool caps, float turn)
    {
        if (Force == 3) return false; var r = new Vector3(MathF.Max(ra, rb)); if (Force == 0 && _f.Sound(Vector3.Min(a, b) - r, Vector3.Max(a, b) + r)) return false; var l = Vector3.Distance(a, b); if (l < 1e-5f) return true; var k = Force > 0 ? 1 : Math.Clamp((int)MathF.Round(l / 1.1f), 1, 14);
        for (var i = 0; i < k; i++)
        {
            float t0 = i / (float)k, t1 = (i + 1f) / k; var p = Vector3.Lerp(a, b, t0); var q = Vector3.Lerp(a, b, t1); var s = Force > 0 ? Force == 1 ? 2 : 1 : Look((p + q) / 2); if (s == 0) { m.RawRod(p, q, Mx.Lerp(ra, rb, t0), Mx.Lerp(ra, rb, t1), n, caps || k > 1, turn); continue; } if (s != 2 || Quiet) continue;
            if (Force > 0 && l < 0.2f && ra > 0.25f) { var (o, e) = ((_map(a) + _map(b)) / 2, _map(b) - _map(a)); var up = Vector3.Normalize(e); var ax = Vector3.Normalize(Vector3.Cross(up, MathF.Abs(up.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY)); var ay = Vector3.Cross(up, ax); const int N = 6; for (var j = 0; j < N; j++) { var at = ((j + 0.5f) / N * 2 - 1) * ra; var half = MathF.Sqrt(MathF.Max(0.01f, ra * ra - at * at)); var cut = 0.35f + 0.3f * Rnd(j, 3); foreach (var (s0, s1) in new[] { (-1f, cut * 2 - 1), (cut * 2 - 1, 1f) }) _out.Add(new Shard { P = o + ay * at + ax * half * (s0 + s1) / 2, H = new(half * (s1 - s0) / 2, ra / N * 0.96f, l / 2), Q = Turn(ax, ay, up), C = m.Colour }); } continue; } // a round table top is made of boards
            var w = MathF.Max(0.01f, Mx.Lerp(ra, rb, (t0 + t1) / 2)); var (p2, q2) = (_map(p), _map(q)); var x = Vector3.Normalize(q2 - p2); var y = Vector3.Normalize(Vector3.Cross(x, MathF.Abs(x.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitX)); _out.Add(new Shard { P = (p2 + q2) / 2, H = new(Vector3.Distance(p2, q2) / 2, w * 0.9f, w * 0.9f), Q = Turn(x, y, Vector3.Cross(x, y)), C = m.Colour });
        }
        return true;
    }
    /// <summary>Anything that is not a block or a bar goes as one piece, by where its middle is.</summary>
    public bool Lump(Vector3 at, Vector3 half, uint colour)
    {
        if (Force == 3) return false; var s = Force > 0 ? Force == 1 ? 2 : 1 : _f.Sound(at - half, at + half) ? 0 : Look(at); if (s == 0) return false; if (s == 2 && !Quiet && half.X > 0) _out.Add(new Shard { P = _map(at), H = half * 0.8f, Q = Quaternion.Identity, C = colour }); return true;
    }
}
