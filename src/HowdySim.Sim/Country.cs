using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>Ground that was levelled for a town, and where the town buries its dead.</summary>
public sealed class Pad { public float X, Y, Level, CemX, CemY; public const float In = 135, Out = 235; }

/// <summary>A part of the territory with towns that live off one another.</summary>
public sealed class County { public int Id; public string Name, Story; public float X, Y; public bool Written; }

/// <summary>The land as nature made it with the oldest works of people in it, and how a patch of it comes to be.</summary>
public sealed partial class World
{
    /// <summary>The survey of the whole map. Null in worlds from before maps could be chosen.</summary>
    [JsonIgnore] public Chart Chart;
    /// <summary>What was levelled, embanked and worn in before the game began. A patch made for the first time years later still shows it.</summary>
    public List<Pad> Pads = new(); public List<float> RailH = new(); public List<County> Counties = new();
    [JsonIgnore] readonly Dictionary<int, List<int>> _railBy = new(); [JsonIgnore] Dictionary<int, List<(Vector2 a, Vector2 b, float worn)>> _laneBy = new();

    /// <summary>Has to run before the first patch is made.</summary>
    void WakeLand() { if (Elder) return; Chart ??= new Chart(Seed, Size); IndexRail(); IndexLanes(Roads.Where(r => r.Trunk).Select(r => (r.PX, r.PY))); }

    /// <summary>Degrees warmer or colder than the middle of the map, by how far north or south a place lies.</summary>
    public float North(float y) => Chart == null ? 0 : (y / S - 0.5f) * Chart.Span + (Wishes?.Warmer ?? 0);
    /// <summary>Degrees warmer or colder than the middle of the map, height included.</summary>
    public float Clime(float x, float y) => Chart == null ? 0 : Chart.Warmth(x, y) + (Wishes?.Warmer ?? 0);
    public float TempAt(float x, float y) => Sky.Temp + Clime(x, y);
    public float TempAt(Vector2 p) => TempAt(p.X, p.Y);
    public float TempAt(Building b) => b == null ? Sky.Temp : TempAt(b.X0, b.Y0);
    public float TempAt(Town t) => t == null ? Sky.Temp : TempAt(t.CX, t.CY);
    /// <summary>Whether what falls here falls as snow.</summary>
    /// <summary>Near enough for a wagon, and for people to have business with each other. What lies farther off comes and goes by train.</summary>
    public bool Local(Vector2 a, Vector2 b) { if (Counties.Count < 2) return true; var d = Vector2.DistanceSquared(a, b); if (d < 2700 * 2700) return true; if (d > 5800 * 5800) return false; /* to a new town the wagons go farther */ foreach (var t in Towns) if (t.Founder >= 0) { var c = new Vector2(t.CX, t.CY); if (Vector2.DistanceSquared(a, c) < 600 * 600 || Vector2.DistanceSquared(b, c) < 600 * 600) return true; } return false; }
    public County CountyOf(Town t) => t != null && (uint)t.County < (uint)Counties.Count ? Counties[t.County] : null;
    public string CountyName(Town t) => CountyOf(t)?.Name ?? "the territory";
    /// <summary>Does this town lie in that county? Where there are no counties everything belongs together.</summary>
    bool Within(int town, County c) => c == null || T(town)?.County == c.Id;
    public string SkyAt(float x, float y) => Sky.Describe(SnowingAt(x, y), TempAt(x, y));
    public bool SnowingAt(float x, float y) => Chart == null ? Sky.Snowing : TempAt(x, y) < 1;

    /// <summary>A guess at how hard unseen country is to get through, times twenty.</summary>
    byte Wilds(float x, float y) { if (Chart is not { } c) return 24; var s = c.ShoreAt(x, y); return s.D < -1 ? (byte)255 : (byte)(23 + c.Mount(x, y) * 14 + c.Wood(x, y) * 6 + (s.D < 6 ? 8 : 0)); }

    /// <summary>Whether there is water to cross on the straight way from one place to another.</summary>
    public bool Parted(Vector2 a, Vector2 b) => Chart == null ? Side(a.X, a.Y) != Side(b.X, b.Y) : Chart.Parted(a, b);

    /// <summary>The nearest open water, looking no further than this.</summary>
    Vector2? Brink(Vector2 at, float most)
    {
        if (Chart == null) { var rx = RiverX(at.Y); var rw = RiverW(at.Y) + 1.2f; var q = new Vector2(at.X < rx ? rx - rw : rx + rw, at.Y); return Vector2.Distance(q, at) < most ? q : null; }
        var d = Chart.ShoreAt(at.X, at.Y).D; if (d > most || d > Chart.Valley) return null; var p = at; for (var k = 0; k < 6; k++) { d = Chart.ShoreAt(p.X, p.Y).D; if (MathF.Abs(d - 1.2f) < 0.4f) break; var g = new Vector2(Chart.ShoreAt(p.X + 1, p.Y).D - Chart.ShoreAt(p.X - 1, p.Y).D, Chart.ShoreAt(p.X, p.Y + 1).D - Chart.ShoreAt(p.X, p.Y - 1).D); if (g.LengthSquared() < 1e-4f) return null; p -= Vector2.Normalize(g) * (d - 1.2f); } return InMap((int)p.X, (int)p.Y) && Vector2.Distance(p, at) < most * 1.3f ? p : null;
    }

    // ------------------------------------------------------------------ a patch comes to be

    static int PKey(int px, int py) => py << 12 | px;
    static void Across(float x0, float y0, float x1, float y1, float pad, Action<int> each)
    {
        int a0 = Math.Max(0, (int)MathF.Floor((MathF.Min(x0, x1) - pad) / 64)), a1 = Math.Min(TileN - 1, (int)MathF.Floor((MathF.Max(x0, x1) + pad) / 64)), b0 = Math.Max(0, (int)MathF.Floor((MathF.Min(y0, y1) - pad) / 64)), b1 = Math.Min(TileN - 1, (int)MathF.Floor((MathF.Max(y0, y1) + pad) / 64)); for (var y = b0; y <= b1; y++) for (var x = a0; x <= a1; x++) each(PKey(x, y));
    }
    void IndexLanes(IEnumerable<(List<float> x, List<float> y)> l)
    {
        var o = new Dictionary<int, List<(Vector2, Vector2, float)>>(); foreach (var (px, py) in l) for (var i = 0; i + 1 < px.Count; i++) { var s = (new Vector2(px[i], py[i]), new Vector2(px[i + 1], py[i + 1]), 195f); Across(px[i], py[i], px[i + 1], py[i + 1], 6, k => { if (!o.TryGetValue(k, out var b)) o[k] = b = new(); b.Add(s); }); } _laneBy = o;
    }
    static float Off(Vector2 p, Vector2 a, Vector2 b, out float t) { var d = b - a; t = Math.Clamp(Vector2.Dot(p - a, d) / MathF.Max(1e-4f, d.LengthSquared()), 0, 1); return Vector2.Distance(p, a + d * t); }

    /// <summary>Makes a patch from the chart: the same every time, on any thread, whoever asks and whenever.</summary>
    void Make(Patch p)
    {
        if (Chart is not { } land) { foreach (ref var q in p.C.AsSpan()) { q = new Cell { H = 1 }; } foreach (ref var d in p.W.AsSpan()) d = new Damp { Grass = 0.5f, Moist = 0.3f, Fertile = 0.6f }; return; }
        const int N = Patch.N, E = N + 2; int x0 = p.X * N, y0 = p.Y * N; var mid = new Vector2(x0 + 32, y0 + 32); var segs = new List<Seg>(); land.Near(x0 - 2, y0 - 2, x0 + N + 2, y0 + N + 2, segs); var near = CollectionsMarshal.AsSpan(segs); var pads = Pads.FindAll(q => Vector2.Distance(new(q.X, q.Y), mid) < Pad.Out + 48); var rail = _railBy.GetValueOrDefault(PKey(p.X, p.Y)); var lanes = _laneBy.GetValueOrDefault(PKey(p.X, p.Y));
        // what changes slowly is looked up every eight metres
        Span<float> mt = stackalloc float[121], ds = stackalloc float[121], wd = stackalloc float[121]; for (var j = 0; j < 11; j++) for (var i = 0; i < 11; i++) { float x = x0 + (i - 1) * 8, y = y0 + (j - 1) * 8; mt[j * 11 + i] = land.Mount(x, y); ds[j * 11 + i] = land.Waste(x, y); wd[j * 11 + i] = land.Wood(x, y); }
        static float Mid(ReadOnlySpan<float> f, float u, float v) { u = u / 8 + 1; v = v / 8 + 1; int i = (int)u, j = (int)v; u -= i; v -= j; var c = j * 11 + i; var a = f[c] + (f[c + 1] - f[c]) * u; var b = f[c + 11] + (f[c + 12] - f[c + 11]) * u; return a + (b - a) * v; }
        var h = new float[E * E]; var rd = rail == null ? null : new float[N * N]; for (var j = -1; j <= N; j++) for (var i = -1; i <= N; i++)
        {
            float x = x0 + i, y = y0 + j; var s = land.ShoreAt(x, y, near); var g = land.Rise(x, y, s, Mid(mt, i, j), Mid(ds, i, j)); foreach (var q in pads) { var d = Vector2.Distance(new(x, y), new(q.X, q.Y)); if (d < Pad.Out) g = Mx.Lerp(q.Level + Mx.Noise(x / 30f, y / 30f, Seed + 12) * 0.10f, g, Mx.Smooth(Pad.In, Pad.Out, d)); }
            if (rail != null) { var best = 999f; var z = 0f; foreach (var k in rail) { var d = Off(new(x, y), new(RailX[k], RailY[k]), new(RailX[k + 1], RailY[k + 1]), out var t); if (d < best) { best = d; z = Mx.Lerp(RailH[k], RailH[k + 1], t); } } if (best < 26) g = Mx.Lerp(z, g, Mx.Smooth(5, 26, best)); if ((uint)i < N && (uint)j < N) rd[j * N + i] = best; }
            h[(j + 1) * E + i + 1] = Chart.Carve(g, s);
        }
        for (var j = 0; j < N; j++) for (var i = 0; i < N; i++)
        {
            ref var q = ref p.C[j * N + i]; q = default; float x = x0 + i, y = y0 + j; var c = (j + 1) * E + i + 1; var z = q.H = h[c]; float gx = h[c + 1] - h[c - 1], gy = h[c + E] - h[c - E]; var sl = MathF.Sqrt(gx * gx + gy * gy) / 2; var depth = WaterZ - z; if (depth > 0) { q.WaterD = (byte)Math.Clamp(depth * 80, 1, 255); if (depth > 0.3f) q.Block |= (byte)Blk.Water; } if (sl > 0.8f) q.Block |= (byte)Blk.Steep;
            var n = Mx.Noise(x / 33f, y / 33f, Seed + 20); var f = Mid(wd, i, j); var des = Mid(ds, i, j); var m = Mid(mt, i, j); q.Ground = (byte)(z < 0.05f ? Soil.Bank : sl > 0.55f || z > 13 + n * 4 || m > 0.55f + n * 0.25f && z > 7 ? Soil.Rock : des > 0.55f + n * 0.2f ? Soil.Desert : f > 0.5f + n * 0.15f ? Soil.Forest : des > 0.25f + n * 0.2f || Mx.Noise(x / 130f, y / 130f, Seed + 21) > 0.42f ? Soil.Dry : Soil.Grass);
            if (rd != null && rd[j * N + i] < 1.45f) { q.Paving = (byte)Pave.Rail; q.Block = (byte)(q.WaterD > 0 ? Blk.Water : Blk.None); }
        }
        if (lanes != null) foreach (var (a, b, worn) in lanes) for (var y = Math.Max(y0, (int)(MathF.Min(a.Y, b.Y) - 4)); y <= Math.Min(y0 + N - 1, (int)(MathF.Max(a.Y, b.Y) + 4)); y++) for (var x = Math.Max(x0, (int)(MathF.Min(a.X, b.X) - 4)); x <= Math.Min(x0 + N - 1, (int)(MathF.Max(a.X, b.X) + 4)); x++) { ref var q = ref p.C[(y - y0) * N + x - x0]; if (q.Paving != 0 || (q.Block & (byte)Blk.Water) != 0) continue; var d = Off(new(x + 0.5f, y + 0.5f), a, b, out _); if (d > 3.2f) continue; q.Wear = (byte)Math.Max(q.Wear, worn * (1 - Mx.Smooth(1.2f, 3.2f, d)) * (0.8f + 0.4f * Mx.Noise(x / 3.1f, y / 3.1f, 91))); }
        var r = new Rng((int)(Mx.Hash(p.X, p.Y, Seed + 77) & 0x7FFFFFFF)); for (var k = 0; k < 16; k++)
        {
            int i = (k & 3) * 16 + 8, j = (k >> 2) * 16 + 8; var w = land.ShoreAt(x0 + i, y0 + j, near).D; var fert = Mx.Sat((Soil)p.C[j * N + i].Ground switch { Soil.Desert => 0.14f, Soil.Rock => 0.28f, Soil.Dry => 0.5f, Soil.Forest => 0.6f, Soil.Bank => 0.6f, _ => 0.8f } + 0.2f * (1 - Mx.Smooth(12, 150, w))); p.W[k] = new Damp { Fertile = fert, Grass = fert * r.F(0.65f, 0.95f), Moist = Mx.Sat(0.18f + fert * 0.3f) };
        }
        // trees, in squares a little over three metres wide so that none crowds another
        p.New = new(); const int T = 20; const float L = 64f / T; var warm = land.Warmth(mid.X, mid.Y); for (var j = 0; j < T; j++) for (var i = 0; i < T; i++)
        {
            float u = (i + r.F(0.08f, 0.92f)) * L, v = (j + r.F(0.08f, 0.92f)) * L, x = x0 + u, y = y0 + v; var c = (int)v * N + (int)u; ref var q = ref p.C[c]; if (q.Block != 0 || q.Paving != 0 || q.WaterD > 0 || q.Wear > 20 || x < 5 || y < 5 || x > S - 5 || y > S - 5) continue; if (rd != null && rd[c] < 6) continue;
            var (chance, kind) = Growth(x, y, (Soil)q.Ground, Mid(wd, u, v), land.ShoreAt(x, y, near).D, warm, r); if (!r.Chance(chance * 0.72f)) continue; var no = false; foreach (var w in pads) if (Vector2.Distance(new(w.X, w.Y), new(x, y)) < 105 && !r.Chance(0.0015f) || Vector2.Distance(new(w.CemX, w.CemY), new(x, y)) < 16) { no = true; break; } if (no) continue;
            p.New.Add(new(x, y, kind, r.Chance(0.22f) ? r.F(0.14f, 0.42f) : Math.Clamp(0.76f + r.Gauss() * 0.2f, 0.3f, 1))); q.Block |= (byte)Blk.Thing;
        }
        p.Warm = warm;
    }
    /// <summary>How likely a tree is to stand here, and which: pines where it is cold or the wood is deep, oaks in the open, cottonwoods along the water.</summary>
    (float p, byte kind) Growth(float x, float y, Soil g, float f, float shore, float warm, Rng r)
    {
        var grove = Mx.Smooth(0.28f, 0.5f, Mx.Noise(x / 55f, y / 55f, Seed + 40)); var glade = Mx.Smooth(-0.42f, -0.18f, Mx.Noise(x / 34f, y / 34f, Seed + 41)); var p = f * f * (0.42f + 0.40f * grove) * (0.12f + 0.88f * glade) + grove * 0.045f + 0.003f; var kind = (byte)(f > 0.4f || warm < -1.5f ? 2 : 0); if (kind == 2 && warm > 2 && r.Chance(Mx.Sat((warm - 2) * 0.25f))) kind = 0; if (shore < 17) { p = Math.Max(p, 0.075f); kind = 1; }
        if (g == Soil.Desert) { p = 0.017f; kind = 3; } if (g == Soil.Rock) { p = 0.035f; kind = 2; } if (g == Soil.Dry && kind == 0) p *= 0.5f; if (kind == 2 && r.Chance(0.1f) && f < 0.7f) kind = 0; if (g != Soil.Desert && r.Chance(0.012f)) kind = 4; return (p, kind);
    }

    /// <summary>Makes all the country within reach of these places at once, on every core there is.</summary>
    void WakeAround(IEnumerable<Vector2> at, float reach)
    {
        var l = new HashSet<int>(); foreach (var q in at) Across(q.X, q.Y, q.X, q.Y, reach, k => { var c = new Vector2((k & 4095) * 64 + 32, (k >> 12) * 64 + 32); if (Vector2.Distance(c, q) < reach + 46) l.Add(k); }); var o = l.Order().ToArray(); Parallel.ForEach(o, k => { if (Peek(k & 4095, k >> 12) == null) Wake(k & 4095, k >> 12); });
        var had = _woken.ToArray(); _woken.Clear(); foreach (var p in had.OrderBy(p => PKey(p.X, p.Y))) _woken.Enqueue(p); Adopt(); // in the same order every time, or the trees would be numbered differently
    }
}
