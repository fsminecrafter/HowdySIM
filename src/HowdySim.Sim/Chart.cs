using System.Numerics;
using System.Runtime.InteropServices;

namespace HowdySim.Sim;

/// <summary>A stretch of river between two points, with how wide the water is to either side at each.</summary>
public readonly record struct Seg(float X0, float Y0, float X1, float Y1, float W0, float W1);

/// <summary>What the water does at a place: metres to the nearest shore (less than nothing when standing in it) and how deep the bed lies there.</summary>
public struct Shore { public float D, Bed; public bool Lake; }

/// <summary>
/// The land as nature made it, worked out once from the seed for the whole map and a good way beyond its edges. Heights are
/// laid down first, then rain runs over them: where it gathers there are rivers, where it cannot get out there are lakes.
/// Mountains, woods and deserts follow from height, rain and how far south a place lies. The chart is coarse; the fine
/// shape of every square metre is worked out from it, always the same, the first time somebody comes by.
/// </summary>
public sealed class Chart
{
    public readonly int S, Seed, N; public readonly float Cs, Off;
    /// <summary>How mountainous a place is, 0 to 1; scores for woods and for desert, taken further by <see cref="Wood"/> and <see cref="Waste"/>; metres to the nearest lake shore and river.</summary>
    readonly float[] _mount, _wood, _waste, _lake, _far;
    /// <summary>Every river, each from its mouth up to its spring.</summary>
    public readonly List<(Vector2 p, float w)[]> Rivers = new(); public readonly List<(Vector2 p, float r)> Lakes = new();
    readonly Seg[][] _bins; readonly float _bin; readonly int _bn; static readonly Seg[] None = [];
    /// <summary>Beyond this many metres from the water its valley is no longer felt.</summary>
    public const float Valley = 125; readonly float _high; /// <summary>Degrees between the north edge and the south edge.</summary>
    public readonly float Span;

    public Chart(int seed, int size)
    {
        Seed = seed; S = size; Cs = Math.Clamp(size / 768f, 8, 256); var margin = MathF.Max(700, 0.3f * size); Off = -margin; N = (int)MathF.Ceiling((size + 2 * margin) / Cs) + 1; var n = N; var sd = seed * 31 + 7; var r = new Rng(sd); var big = MathF.Log2(size / 2048f) / MathF.Log2(100); _high = 46 * Mx.Smooth(0.12f, 0.6f, big); Span = Mx.Lerp(8, 22, Mx.Sat(big));
        float wave = MathF.Max(1100, size * 0.5f), slope = r.F(0, MathF.Tau), side = r.F(0, MathF.Tau); var oct = Math.Clamp((int)MathF.Log2(wave / (3 * Cs)), 3, 8); var local = size > 5000 ? 0.55f : 0; var e = new float[n * n]; _mount = new float[n * n]; var wet = new float[n * n]; float cs = MathF.Cos(slope), sn = MathF.Sin(slope), cb = MathF.Cos(side), sb = MathF.Sin(side);
        // the bones: a long slope one way, hills upon it, and mountains on whichever side they happen to stand
        Parallel.For(0, n, j =>
        {
            for (var i = 0; i < n; i++)
            {
                var c = j * n + i; float x = X(i), y = X(j), u = x / size - 0.5f, v = y / size - 0.5f; _mount[c] = Mx.Fbm(x / (wave * 0.62f), y / (wave * 0.62f), 3, sd + 50) + (u * cb + v * sb) * 0.75f - v * 0.35f + (local > 0 ? Mx.Fbm(x / 2300, y / 2300, 2, sd + 60) * local : 0);
                wet[c] = Mx.Fbm(x / (wave * 0.55f), y / (wave * 0.55f), Math.Clamp(oct - 1, 3, 6), sd + 70) + (local > 0 ? Mx.Fbm(x / 2600, y / 2600, 2, sd + 80) * local : 0); e[c] = (u * cs + v * sn) * 0.85f + Mx.Fbm(x / wave, y / wave, oct, sd) * 0.8f + Mx.Noise(i / 2.7f, j / 2.7f, sd + 40) * 0.012f + Mx.Hash01(i, j, sd + 41) * 0.004f;
            }
        });
        Rank(_mount); Rank(wet); Parallel.For(0, n, j => { for (var i = 0; i < n; i++) { var c = j * n + i; float x = X(i), y = X(j); var m = _mount[c] = Mx.Smooth(0.76f, 0.94f, _mount[c]); if (m > 0) { var rg = 1 - MathF.Abs(Mx.Noise(x / (wave * 0.17f), y / (wave * 0.17f), sd + 90)); e[c] += m * (0.10f + 0.22f * rg * rg); } } });

        // rain runs down. Starting from the outer rim the lowest place in reach is always taken next, so everything finds a way out along the lowest ground there is, and hollows fill to the brim
        var down = new int[n * n]; var level = new float[n * n]; var order = new int[n * n]; Array.Fill(down, -2); var q = new PriorityQueue<int, float>(n * 8); for (var i = 0; i < n; i++) foreach (var c in new[] { i, (n - 1) * n + i, i * n, i * n + n - 1 }) if (down[c] == -2) { down[c] = -1; level[c] = e[c]; q.Enqueue(c, e[c]); }
        var at = 0; while (q.TryDequeue(out var c, out _))
        {
            order[at++] = c; int cx = c % n, cy = c / n; for (var k = 0; k < 8; k++) { int x = cx + DX[k], y = cy + DY[k]; if ((uint)x >= (uint)n || (uint)y >= (uint)n) continue; var o = y * n + x; if (down[o] != -2) continue; down[o] = c; level[o] = MathF.Max(e[o], level[c]); q.Enqueue(o, e[o]); }
        }
        var flow = new float[n * n]; var run = new float[n * n]; var cell = Cs * Cs / 1e6f; for (var c = 0; c < flow.Length; c++) flow[c] = cell * (0.45f + 1.1f * wet[c]);
        // one great river comes in from beyond the map: the drop that has the longest way to go through it brings a whole river along
        var start = -1; var longest = 0f; for (var k = 0; k < at; k++) { var c = order[k]; if (down[c] < 0) continue; var inside = In(X(c % n), X(c / n)); run[c] = run[down[c]] + (inside ? 1 : 0); if (!inside && run[c] > longest) { longest = run[c]; start = c; } }
        var least = 1.6f * MathF.Pow(size / 2048f, 0.75f); if (start >= 0) flow[start] += least * (size <= 4096 ? 9 : 14); for (var k = at - 1; k >= 0; k--) { var c = order[k]; if (down[c] >= 0) flow[down[c]] += flow[c]; }

        // hollows that hold water all year
        var wide = Dips(e, level, r); _lake = Distance(wide, n, Cs, true);

        // rivers, from the mouth up, always following the bigger water; what is left over at a fork is a river of its own
        var spot = new Vector2[n * n]; var todo = new Queue<int>(); var from = new Queue<bool>(); for (var k = 0; k < at; k++) if (down[order[k]] == -1 && flow[order[k]] >= least) { todo.Enqueue(order[k]); from.Enqueue(false); }
        var channel = new bool[n * n]; var segs = new List<Seg>();
        while (todo.TryDequeue(out var c))
        {
            var fork = from.Dequeue(); var pts = new List<Vector2>(); var ws = new List<float>(); var cells = new List<int>(); if (fork) { pts.Add(spot[down[c]]); ws.Add(HalfWidth(flow[c] / least)); cells.Add(-1); }
            while (c >= 0)
            {
                channel[c] = true; cells.Add(c); pts.Add(new(X(c % n), X(c / n))); ws.Add(HalfWidth(flow[c] / least)); int cx = c % n, cy = c / n, up = -1; var side2 = new List<int>(3); for (var k = 0; k < 8; k++) { int x = cx + DX[k], y = cy + DY[k]; if ((uint)x >= (uint)n || (uint)y >= (uint)n) continue; var o = y * n + x; if (down[o] != c || flow[o] < least) continue; if (up < 0 || flow[o] > flow[up]) { if (up >= 0) side2.Add(up); up = o; } else side2.Add(o); }
                foreach (var o in side2) { todo.Enqueue(o); from.Enqueue(true); } c = up;
            }
            // the net shows in the course; a few rounds of averaging with the neighbours take that away
            for (var pass = 0; pass < 9; pass++) { var was = pts.ToArray(); for (var i = 1; i < pts.Count - 1; i++) pts[i] = (was[i - 1] + was[i] * 2 + was[i + 1]) / 4; } for (var i = 0; i < cells.Count; i++) if (cells[i] >= 0) spot[cells[i]] = pts[i]; if (pts.Count < 4) continue;
            Course(pts, ws, segs);
        }
        _far = Distance(channel, n, Cs, false);

        // the net of river pieces, so that a place need only look at those near it
        _bin = MathF.Max(128, size / 512f); _bn = (int)MathF.Ceiling(size / _bin) + 2; var bins = new List<Seg>[_bn * _bn]; foreach (var s in segs)
        {
            var pad = Valley + MathF.Max(s.W0, s.W1) + 2; int bx0 = B(MathF.Min(s.X0, s.X1) - pad), bx1 = B(MathF.Max(s.X0, s.X1) + pad), by0 = B(MathF.Min(s.Y0, s.Y1) - pad), by1 = B(MathF.Max(s.Y0, s.Y1) + pad); for (var y = Math.Max(0, by0); y <= Math.Min(_bn - 1, by1); y++) for (var x = Math.Max(0, bx0); x <= Math.Min(_bn - 1, bx1); x++) (bins[y * _bn + x] ??= new()).Add(s);
        }
        _bins = bins.Select(b => b?.ToArray() ?? None).ToArray();

        // what grows: deserts where it is dry and far south, woods where it is wet, cool or high
        _wood = new float[n * n]; _waste = new float[n * n]; Parallel.For(0, n, j => { for (var i = 0; i < n; i++) { var c = j * n + i; var lat = X(j) / size; var m = _mount[c]; var by = MathF.Exp(-_far[c] / (0.06f * size + 200)); _waste[c] = (1 - wet[c]) * 0.55f + lat * 0.55f - m * 0.10f - by * 0.12f; _wood[c] = wet[c] * 0.55f + (1 - lat) * 0.32f + m * 0.16f + by * 0.05f; } });
        Rank(_waste); Rank(_wood); for (var c = 0; c < _wood.Length; c++) { _waste[c] = 0.78f + (_waste[c] - 0.83f) * 2.2f; _wood[c] = 0.57f + (_wood[c] - 0.64f) * 1.6f; }
    }

    static readonly int[] DX = [1, -1, 0, 0, 1, 1, -1, -1], DY = [0, 0, 1, -1, 1, -1, 1, -1];
    float X(int i) => Off + i * Cs; bool In(float x, float y) => x > 0 && y > 0 && x < S && y < S; int B(float v) => (int)MathF.Floor(v / _bin) + 1;
    /// <summary>Metres of water to either side of the middle of a river that has gathered this many times what a brook needs.</summary>
    static float HalfWidth(float much) => Math.Clamp(2.6f + 1.75f * MathF.Log2(MathF.Max(1, much)), 2.6f, 13.5f);

    /// <summary>Puts a number between 0 and 1 for every value: how much of the map has less than it. However the seed falls there is then the same share of everything.</summary>
    void Rank(float[] f)
    {
        var some = new List<float>(); var step = Math.Max(1, (int)(S / Cs / 160)); for (var j = 0; j < N; j += step) for (var i = 0; i < N; i += step) if (In(X(i), X(j))) some.Add(f[j * N + i]); some.Sort(); const int K = 256; var mark = new float[K + 1]; for (var k = 0; k <= K; k++) mark[k] = some[Math.Min(some.Count - 1, k * (some.Count - 1) / K)];
        Parallel.For(0, N, j => { for (var i = 0; i < N; i++) { var c = j * N + i; var v = f[c]; if (v <= mark[0]) { f[c] = 0; continue; } if (v >= mark[K]) { f[c] = 1; continue; } int a = 0, b = K; while (b - a > 1) { var m = (a + b) / 2; if (mark[m] <= v) a = m; else b = m; } f[c] = (a + (v - mark[a]) / MathF.Max(1e-9f, mark[b] - mark[a])) / K; } });
    }

    /// <summary>Finds the hollows and keeps the best of them as lakes. The rest have silted up long ago.</summary>
    bool[] Dips(float[] e, float[] level, Rng r)
    {
        var n = N; var seen = new bool[n * n]; var found = new List<(List<int> cells, float worth)>(); var most = MathF.Pow(0.17f * S, 2) * (S > 40000 ? 0.25f : 1); var stack = new Stack<int>();
        for (var c0 = 0; c0 < seen.Length; c0++)
        {
            if (seen[c0] || level[c0] - e[c0] < 1e-6f) continue; var l = level[c0]; var cells = new List<int>(); var deep = 0f; stack.Push(c0); seen[c0] = true; while (stack.TryPop(out var c)) { cells.Add(c); deep = MathF.Max(deep, l - e[c]); int cx = c % n, cy = c / n; for (var k = 0; k < 4; k++) { int x = cx + DX[k], y = cy + DY[k]; if ((uint)x >= (uint)n || (uint)y >= (uint)n) continue; var o = y * n + x; if (seen[o] || level[o] - e[o] < 1e-6f || MathF.Abs(level[o] - l) > 1e-6f) continue; seen[o] = true; stack.Push(o); } }
            var area = cells.Count * Cs * Cs; if (area < 1600 || cells.Count < 6) continue; if (area > most) { cells.Sort((a, b) => e[a].CompareTo(e[b])); cells.RemoveRange((int)(most / (Cs * Cs)), cells.Count - (int)(most / (Cs * Cs))); area = most; } if (!cells.Any(c => In(X(c % n), X(c / n)))) continue; found.Add((cells, deep * MathF.Sqrt(area) * r.F(0.7f, 1.3f)));
        }
        var room = 0.017f * S * S; var lake = new bool[n * n]; var many = 0; foreach (var (cells, _) in found.OrderByDescending(f => f.worth)) { var area = cells.Count * Cs * Cs; if (area > room || many >= 3 + S / 900) continue; room -= area; many++; var mid = Vector2.Zero; foreach (var c in cells) { lake[c] = true; mid += new Vector2(X(c % n), X(c / n)); } Lakes.Add((mid / cells.Count, MathF.Sqrt(area / MathF.PI))); } return lake;
    }

    /// <summary>Metres to the nearest marked cell; for lakes also how far inside, as a number below nought.</summary>
    static float[] Distance(bool[] on, int n, float cs, bool both)
    {
        float[] One(bool want)
        {
            var d = new float[n * n]; for (var i = 0; i < d.Length; i++) d[i] = on[i] == want ? 0 : 1e7f; const float a = 1, b = 1.4142f;
            for (var y = 0; y < n; y++) for (var x = 0; x < n; x++) { var c = y * n + x; var v = d[c]; if (v == 0) continue; if (x > 0) v = MathF.Min(v, d[c - 1] + a); if (y > 0) { v = MathF.Min(v, d[c - n] + a); if (x > 0) v = MathF.Min(v, d[c - n - 1] + b); if (x < n - 1) v = MathF.Min(v, d[c - n + 1] + b); } d[c] = v; }
            for (var y = n - 1; y >= 0; y--) for (var x = n - 1; x >= 0; x--) { var c = y * n + x; var v = d[c]; if (v == 0) continue; if (x < n - 1) v = MathF.Min(v, d[c + 1] + a); if (y < n - 1) { v = MathF.Min(v, d[c + n] + a); if (x > 0) v = MathF.Min(v, d[c + n - 1] + b); if (x < n - 1) v = MathF.Min(v, d[c + n + 1] + b); } d[c] = v; } return d;
        }
        var o = One(true); if (both) { var i = One(false); for (var c = 0; c < o.Length; c++) o[c] = (o[c] > 0 ? o[c] - 0.5f : 0.5f - i[c]) * cs; } else for (var c = 0; c < o.Length; c++) o[c] *= cs; return o;
    }

    /// <summary>Draws one river finely enough to stand beside, with bends of every size.</summary>
    void Course(List<Vector2> pts, List<float> ws, List<Seg> segs)
    {
        var step = Math.Clamp(Cs / 3, 7, 26); var o = new List<(Vector2 p, float w)>(); for (var i = 0; i + 1 < pts.Count; i++)
        {
            Vector2 a = pts[Math.Max(0, i - 1)], b = pts[i], c = pts[i + 1], d = pts[Math.Min(pts.Count - 1, i + 2)]; var k = Math.Max(1, (int)(Vector2.Distance(b, c) / step)); for (var j = 0; j < k; j++) { var t = j / (float)k; o.Add((Bend(Spline(a, b, c, d, t)), Mx.Lerp(ws[i], ws[i + 1], t))); }
        }
        o.Add((Bend(pts[^1]), 1.2f)); for (var i = 0; i < o.Count; i++) { var left = (o.Count - 1 - i) * step; if (left < 160) o[i] = (o[i].p, MathF.Min(o[i].w, 1.2f + left * 0.02f)); } // a spring is a trickle
        var pad = 300f; var near = false; for (var i = 0; i + 1 < o.Count; i++) { Vector2 a = o[i].p, b = o[i + 1].p; if (MathF.Max(a.X, b.X) < -pad || MathF.Max(a.Y, b.Y) < -pad || MathF.Min(a.X, b.X) > S + pad || MathF.Min(a.Y, b.Y) > S + pad) continue; near = true; segs.Add(new(a.X, a.Y, b.X, b.Y, o[i].w, o[i + 1].w)); } if (near) Rivers.Add(o.ToArray());
    }
    static Vector2 Spline(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t) => 0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
    Vector2 Bend(Vector2 p) { var o = Vector2.Zero; var l = 95f; for (var k = 0; l <= MathF.Max(280, Cs * 7); k++, l *= 2.3f) o += new Vector2(Mx.Noise(p.X / l, p.Y / l, Seed + 400 + k), Mx.Noise(p.X / l, p.Y / l, Seed + 440 + k)) * l * 0.13f; return p + o; }

    // ------------------------------------------------------------------ asking the chart

    float Look(float[] f, float x, float y)
    {
        float u = Math.Clamp((x - Off) / Cs, 0, N - 1.001f), v = Math.Clamp((y - Off) / Cs, 0, N - 1.001f); int i = (int)u, j = (int)v; u -= i; v -= j; var c = j * N + i; var a = f[c] + (f[c + 1] - f[c]) * u; var b = f[c + N] + (f[c + N + 1] - f[c + N]) * u; return a + (b - a) * v;
    }
    /// <summary>0 on the plain, 1 in the heart of the mountains.</summary>
    public float Mount(float x, float y) => Look(_mount, x, y);
    /// <summary>How much a place is woodland, 0 to 1.</summary>
    public float Wood(float x, float y) => Mx.Smooth(0.40f, 0.74f, Look(_wood, x, y) + Rough(x, y, 120, 31) * 0.22f - Waste(x, y));
    /// <summary>How much a place is desert, 0 to 1.</summary>
    public float Waste(float x, float y) => Mx.Smooth(0.66f, 0.90f, Look(_waste, x, y) + Rough(x, y, 240, 30) * 0.09f);
    /// <summary>A ragged edge; on big maps, where one kind of country passes into the next over miles, in larger pieces.</summary>
    float Rough(float x, float y, float l, int s) { var a = Mx.Noise(x / l, y / l, Seed + s); return Cs <= 16 ? a : a * 0.34f + Mx.Noise(x / (l * 9), y / (l * 9), Seed + s + 200) * 0.36f; }
    /// <summary>Degrees warmer or colder than the middle of the map at river level.</summary>
    public float Warmth(float x, float y) => (y / S - 0.5f) * Span - Mount(x, y) * (2 + _high * 0.12f);
    /// <summary>Metres to the nearest water, close by exactly and further off roughly.</summary>
    public float Water(float x, float y) { var s = ShoreAt(x, y); return s.D < Valley ? s.D : MathF.Max(Valley, MathF.Min(Look(_far, x, y), Look(_lake, x, y))); }

    /// <summary>The river pieces that can matter anywhere within a rectangle.</summary>
    public void Near(float x0, float y0, float x1, float y1, List<Seg> o)
    {
        o.Clear(); int bx0 = Math.Clamp(B(x0), 0, _bn - 1), bx1 = Math.Clamp(B(x1), 0, _bn - 1), by0 = Math.Clamp(B(y0), 0, _bn - 1), by1 = Math.Clamp(B(y1), 0, _bn - 1); for (var y = by0; y <= by1; y++) for (var x = bx0; x <= bx1; x++) foreach (var s in _bins[y * _bn + x])
        {
            var pad = Valley + MathF.Max(s.W0, s.W1) + 1; if (MathF.Max(s.X0, s.X1) + pad < x0 || MathF.Min(s.X0, s.X1) - pad > x1 || MathF.Max(s.Y0, s.Y1) + pad < y0 || MathF.Min(s.Y0, s.Y1) - pad > y1) continue; if ((bx0 != bx1 || by0 != by1) && o.Contains(s)) continue; o.Add(s);
        }
    }
    public Shore ShoreAt(float x, float y) => ShoreAt(x, y, _bins[Math.Clamp(B(y), 0, _bn - 1) * _bn + Math.Clamp(B(x), 0, _bn - 1)]);
    public Shore ShoreAt(float x, float y, ReadOnlySpan<Seg> near)
    {
        var best = 1e9f; var half = 1f; foreach (ref readonly var s in near)
        {
            float dx = s.X1 - s.X0, dy = s.Y1 - s.Y0, t = Math.Clamp(((x - s.X0) * dx + (y - s.Y0) * dy) / MathF.Max(1e-4f, dx * dx + dy * dy), 0, 1), ex = x - s.X0 - dx * t, ey = y - s.Y0 - dy * t, w = s.W0 + (s.W1 - s.W0) * t, d = MathF.Sqrt(ex * ex + ey * ey) - w; if (d < best) { best = d; half = w; }
        }
        var o = new Shore { D = best, Bed = best < 0 ? -0.6f - MathF.Min(1.5f, 0.14f * half + 0.4f) * Mx.Sat(-best / half) : -0.6f }; var l = Look(_lake, x, y); if (l < Valley * 2 + Cs) { l += Mx.Noise(x / 9f, y / 9f, Seed + 13) * 1.5f + Mx.Noise(x / 41f, y / 41f, Seed + 14) * 6; if (Cs > 30) l += Mx.Noise(x / 230f, y / 230f, Seed + 15) * 34 + Mx.Noise(x / 900f, y / 900f, Seed + 16) * Cs * 0.4f; if (l < o.D) { o.D = l; o.Lake = true; o.Bed = -0.6f - 1.7f * Mx.Sat(-l / 26); } } return o;
    }

    /// <summary>The lie of the land before anybody dug in it, without the beds of rivers and lakes.</summary>
    public float Rise(float x, float y, in Shore s) => Rise(x, y, s, Mount(x, y), Waste(x, y));
    /// <summary>The same for somebody who has already looked up how mountainous and how dry it is there.</summary>
    public float Rise(float x, float y, in Shore s, float m, float d)
    {
        var valley = Mx.Smooth(4, Valley - 5, s.D); var h = 2.1f + Mx.Fbm(x / 270f, y / 270f, 4, Seed + 10) * 4.2f; if (valley > 0)
        {
            if (m > 0.002f) { var a = 1 - MathF.Abs(Mx.Noise(x / 175f, y / 175f, Seed + 2)); h += m * a * a * 25; if (_high > 0) { var b = 1 - MathF.Abs(Mx.Noise(x / 640f, y / 640f, Seed + 3)); h += m * b * b * _high; } }
            if (d > 0.002f) h += d * Mx.Smooth(0.14f, 0.24f, Mx.Noise(x / 135f, y / 135f, Seed + 4)) * (7 + 2.5f * Mx.Noise(x / 40f, y / 40f, Seed + 5));
        }
        return h * valley + Mx.Noise(x / 24f, y / 24f, Seed + 11) * 0.22f * (0.4f + valley) + 0.35f;
    }
    /// <summary>Lets the water into the land.</summary>
    public static float Carve(float h, in Shore s) => s.D < 5 ? Mx.Lerp(s.Bed, MathF.Max(h, 0.1f), Mx.Smooth(-2.5f, 5, s.D)) : h;
    public float Height(float x, float y) { var s = ShoreAt(x, y); return Carve(Rise(x, y, s), s); }

    /// <summary>Whether there is water to cross on the straight way between two places.</summary>
    public bool Parted(Vector2 a, Vector2 b)
    {
        var d = b - a; var l = d.Length(); if (l < 0.1f) return false; d /= l; var lakes = Look(_lake, (a.X + b.X) / 2, (a.Y + b.Y) / 2) < l / 2 + Cs; Seg[] last = null; for (var t = 0f; ; t += _bin * 0.5f)
        {
            var p = a + d * MathF.Min(t, l); var near = _bins[Math.Clamp(B(p.Y), 0, _bn - 1) * _bn + Math.Clamp(B(p.X), 0, _bn - 1)]; if (near != last) foreach (ref readonly var s in near.AsSpan()) if (Cross(a, b, new(s.X0, s.Y0), new(s.X1, s.Y1))) return true; last = near; if (t >= l) break;
        }
        if (lakes) for (var t = 0f; t < l; t += 12) { var p = a + d * t; if (Look(_lake, p.X, p.Y) < 0) return true; } return false;
    }
    static bool Cross(Vector2 a, Vector2 b, Vector2 c, Vector2 d) { static float T(Vector2 p, Vector2 q, Vector2 r) => (q.X - p.X) * (r.Y - p.Y) - (q.Y - p.Y) * (r.X - p.X); return T(a, b, c) > 0 != T(a, b, d) > 0 && T(c, d, a) > 0 != T(c, d, b) > 0; }
}
