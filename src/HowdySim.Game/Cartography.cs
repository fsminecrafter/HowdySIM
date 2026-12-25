using System.Numerics;
using System.Runtime.InteropServices;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using Brutal.VulkanApi;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>
/// Draws the country as a surveyor would: washes for the ground, contour lines, hatched shores, a symbol for every tree and
/// a plan of every house. A small territory is one sheet, two dots to the metre. Of a big one there are three: the whole of
/// it, the country around the player, and whatever stretch the open map is showing just now.
/// </summary>
public sealed partial class App
{
    /// <summary>A square of country on paper: where its corner lies, how many metres a side, and its dots.</summary>
    sealed record Vellum(float X0, float Y0, float Span, int N, byte[] Px, int Day) { public GpuBuffer Box; public GpuImage Img; public bool Holds(float x0, float y0, float x1, float y1) => x0 >= X0 - 0.5f && y0 >= Y0 - 0.5f && x1 <= X0 + Span + 0.5f && y1 <= Y0 + Span + 0.5f; public float Grain => Span / N; }
    sealed class Sheet { public Vellum Of; public GpuImage Img; public ImTextureRef Tex; }
    Sheet _wide, _close, _view; Task<(Vellum p, Vellum small, int slot)> _drawing; bool _hasMap => _wide != null && (_close != null || !OneSheet); static bool OneSheet => World.S <= 2600; float _askX, _askY, _askSpan;

    static Vellum DrawMap(World w, float X0, float Y0, float span, int n, Tree[] trees, Building[] built) => span / n <= 1.3f ? Near(w, X0, Y0, span, n, trees, built) : Wide(w.Chart, w, X0, Y0, span, n, built);
    /// <summary>The land by itself, before there is a world on it.</summary>
    static Vellum Bare(Chart land) => Wide(land, null, 0, 0, land.S, 704, null);
    static byte Byte(float v) => (byte)Math.Clamp(v * 255, 0, 255);
    static Vector3 Wash(Soil g) => g switch { Soil.Forest => new Vector3(0.70f, 0.72f, 0.52f), Soil.Rock => new(0.76f, 0.69f, 0.57f), Soil.Desert => new(0.89f, 0.76f, 0.54f), Soil.Dry => new(0.88f, 0.80f, 0.61f), Soil.Bank => new(0.83f, 0.76f, 0.58f), Soil.Tilled => new(0.78f, 0.62f, 0.42f), Soil.Gravel => new(0.74f, 0.68f, 0.58f), _ => new Vector3(0.83f, 0.80f, 0.60f) };
    static readonly Vector3 Dark = new(0.16f, 0.11f, 0.08f);

    /// <summary>Pen and brush on a sheet, in metres.</summary>
    readonly struct Brush(byte[] px, int n, float x0, float y0, float k)
    {
        public void Ink1(int mx, int my, Vector3 c, float a) { if ((uint)mx >= n || (uint)my >= n || a <= 0.01f) return; var i = (my * n + mx) * 4; px[i] = (byte)Mx.Lerp(px[i], c.X * 255, a); px[i + 1] = (byte)Mx.Lerp(px[i + 1], c.Y * 255, a); px[i + 2] = (byte)Mx.Lerp(px[i + 2], c.Z * 255, a); }
        Vector2 On(Vector2 p) => new((p.X - x0) / k, (p.Y - y0) / k);
        public void Blob(Vector2 at, float r, Vector3 c, float a = 1) { at = On(at); r /= k; if (at.X < -r - 1 || at.Y < -r - 1 || at.X > n + r + 1 || at.Y > n + r + 1) return; for (var y = (int)(at.Y - r - 1); y <= at.Y + r + 1; y++) for (var x = (int)(at.X - r - 1); x <= at.X + r + 1; x++) Ink1(x, y, c, a * Mx.Sat(r + 0.5f - Vector2.Distance(new(x + 0.5f, y + 0.5f), at))); }
        public void Stroke(Vector2 a, Vector2 b, float half, Vector3 c, float al = 1)
        {
            a = On(a); b = On(b); half /= k; if (MathF.Max(a.X, b.X) < -half - 1 || MathF.Max(a.Y, b.Y) < -half - 1 || MathF.Min(a.X, b.X) > n + half + 1 || MathF.Min(a.Y, b.Y) > n + half + 1) return; var ab = b - a; var ll = MathF.Max(1e-4f, ab.LengthSquared());
            for (var y = Math.Max(0, (int)(MathF.Min(a.Y, b.Y) - half - 1)); y <= Math.Min(n - 1, MathF.Max(a.Y, b.Y) + half + 1); y++) for (var x = Math.Max(0, (int)(MathF.Min(a.X, b.X) - half - 1)); x <= Math.Min(n - 1, MathF.Max(a.X, b.X) + half + 1); x++) { var p = new Vector2(x + 0.5f, y + 0.5f); var t = Mx.Sat(Vector2.Dot(p - a, ab) / ll); Ink1(x, y, c, al * Mx.Sat(half + 0.5f - Vector2.Distance(p, a + ab * t))); }
        }
        public void Area(float ax, float ay, float bx, float by, Vector3 c, float a = 1) { for (var y = Math.Max(0, (int)((ay - y0) / k)); y < Math.Min(n, (by - y0) / k); y++) for (var x = Math.Max(0, (int)((ax - x0) / k)); x < Math.Min(n, (bx - x0) / k); x++) Ink1(x, y, c, a); }
    }

    /// <summary>A close look, with every square metre, tree and house. Land that nobody has set foot on is worked out for the occasion.</summary>
    static Vellum Near(World w, float X0, float Y0, float span, int MapN, Tree[] trees, Building[] built)
    {
        int S = World.S; var k = span / MapN; var px = new byte[MapN * MapN * 4]; int t0 = Math.Max(0, (int)MathF.Floor((X0 - 4) / 64)), u0 = Math.Max(0, (int)MathF.Floor((Y0 - 4) / 64)), t1 = Math.Min(World.TileN - 1, (int)((X0 + span + 4) / 64)), u1 = Math.Min(World.TileN - 1, (int)((Y0 + span + 4) / 64)), tw = t1 - t0 + 1, th = u1 - u0 + 1;
        var land = new Patch[tw * th]; var wild = new System.Collections.Concurrent.ConcurrentBag<Sapling>(); Parallel.For(0, tw * th, i => { var known = w.Peek(t0 + i % tw, u0 + i / tw); land[i] = known ?? w.Sight(t0 + i % tw, u0 + i / tw); if (known == null) foreach (var q in land[i].Unborn) wild.Add(q); });
        ref readonly Cell At(int x, int y) { x = Math.Clamp(x, t0 * 64, Math.Min(S, (t1 + 1) * 64) - 1); y = Math.Clamp(y, u0 * 64, Math.Min(S, (u1 + 1) * 64) - 1); return ref land[((y >> 6) - u0) * tw + (x >> 6) - t0].C[(y & 63) << 6 | x & 63]; }
        float High(float x, float y) { x = Math.Clamp(x, 0, S - 1.001f); y = Math.Clamp(y, 0, S - 1.001f); int xi = (int)x, yi = (int)y; float fx = x - xi, fy = y - yi; return Mx.Lerp(Mx.Lerp(At(xi, yi).H, At(xi + 1, yi).H, fx), Mx.Lerp(At(xi, yi + 1).H, At(xi + 1, yi + 1).H, fx), fy); }
        // how much of a road there is in every square metre, so that it can be drawn with soft edges
        int wx = (int)MathF.Floor(X0) - 2, wy = (int)MathF.Floor(Y0) - 2, W = (int)span + 6; var way = new byte[W * W]; Parallel.For(0, W, y => { for (var x = 0; x < W; x++) { ref readonly var c = ref At(wx + x, wy + y); var pv = (Pave)c.Paving; way[y * W + x] = pv switch { Pave.Dirt => 215, Pave.Cobble or Pave.Flag => 1, Pave.Bridge or Pave.Rail or Pave.Board => 0, _ => (byte)(Mx.Smooth(38, 165, c.Wear) * 225) }; } });
        Parallel.For(0, MapN, y =>
        {
            for (var x = 0; x < MapN; x++)
            {
                float fx = X0 + (x + 0.5f) * k, fy = Y0 + (y + 0.5f) * k; var n = Mx.Noise(fx * 0.23f, fy * 0.23f, 3); var fine = Mx.Hash01(x, y, 3) - 0.5f; int gx = Math.Clamp((int)(fx + n * 1.9f + fine * 0.8f), 0, S - 1), gy = Math.Clamp((int)(fy + Mx.Noise(fy * 0.23f, fx * 0.23f, 9) * 1.9f - fine * 0.8f), 0, S - 1);
                float qx = Math.Clamp(fx - 0.5f, 0, S - 2.01f) - wx, qy = Math.Clamp(fy - 0.5f, 0, S - 2.01f) - wy; int xi = (int)qx, yi = (int)qy; float tx = qx - xi, ty = qy - yi; var i0 = yi * W + xi; float Mixed(byte[] a) => Mx.Lerp(Mx.Lerp(a[i0], a[i0 + 1], tx), Mx.Lerp(a[i0 + W], a[i0 + W + 1], tx), ty);
                ref readonly var c = ref At((int)fx, (int)fy); var h = High(fx, fy); float dx = High(fx + 1.5f, fy) - High(fx - 1.5f, fy), dy = High(fx, fy + 1.5f) - High(fx, fy - 1.5f);
                var soil = (Soil)At(gx, gy).Ground; if ((Soil)c.Ground == Soil.Tilled) soil = Soil.Tilled; else if (soil == Soil.Tilled) soil = Soil.Grass; var o = Wash(soil);
                if (c.Scorch > 60) o = Vector3.Lerp(o, new(0.42f, 0.36f, 0.31f), Mx.Sat(c.Scorch / 210f) * (0.72f + 0.2f * n)); o *= Math.Clamp(1 + (dx + dy) * 0.075f, 0.62f, 1.13f) * (1 + n * 0.022f + fine * 0.028f); if (soil == Soil.Tilled) { var f = MathF.Abs(fy % 2 - 1); o = Vector3.Lerp(o, new(0.55f, 0.38f, 0.22f), Mx.Smooth(0.45f, 0.95f, f) * 0.45f); }
                var slope = MathF.Sqrt(dx * dx + dy * dy) / 3 * k; if (h < World.WaterZ)
                {
                    // the shore is inked, and fainter lines follow it out over the shallows as on old charts
                    var deep = World.WaterZ - h; o = new Vector3(0.58f, 0.68f, 0.66f) * (1 + n * 0.02f) * (1 - 0.10f * Mx.Smooth(0.2f, 1.6f, deep)); foreach (var (at, ink) in stackalloc[] { (0.16f, 0.34f), (0.38f, 0.22f), (0.68f, 0.14f) }) o = Vector3.Lerp(o, new(0.26f, 0.36f, 0.40f), ink * (1 - Mx.Smooth(0.4f, 1.2f, MathF.Abs(deep - at) / MathF.Max(slope, 0.004f))));
                }
                else
                {
                    var r = Mixed(way) / 255f; if (r > 0.02f) { o = Vector3.Lerp(o, new(0.70f, 0.50f, 0.30f), Mx.Smooth(0.10f, 0.62f, r) * 0.86f); var rim = Mx.Smooth(0.16f, 0.30f, r) * (1 - Mx.Smooth(0.34f, 0.52f, r)); o = Vector3.Lerp(o, new(0.40f, 0.25f, 0.14f), rim * 0.45f); }
                    var road = r > 0.4f; foreach (var (step, ink) in stackalloc[] { (2f, 0.20f), (10f, 0.30f) }) { var q = h / step; var off = MathF.Abs(q - MathF.Round(q)) * step / MathF.Max(slope, 0.0045f); if (off < 1.1f && !road) o = Vector3.Lerp(o, new(0.50f, 0.32f, 0.18f), ink * (1 - Mx.Smooth(0.35f, 1.1f, off))); }
                }
                var bank = MathF.Abs(h - World.WaterZ) / MathF.Max(slope, 0.004f); if (bank < 1.6f && (c.WaterD > 0 || h > World.WaterZ - 0.2f)) o = Vector3.Lerp(o, new(0.20f, 0.24f, 0.26f), (1 - Mx.Smooth(0.6f, 1.6f, bank)) * 0.85f);
                var pv = (Pave)c.Paving; if (pv is Pave.Cobble or Pave.Flag) { o = new Vector3(0.60f, 0.55f, 0.49f) * (0.93f + 0.14f * Mx.Hash01((int)(fx * 1.4f), (int)(fy * 1.4f + ((int)(fx * 1.4f) & 1) * 0.5f), 4)); } else if (pv == Pave.Board) o = new(0.68f, 0.52f, 0.34f);
                var i = (y * MapN + x) * 4; px[i] = Byte(o.X); px[i + 1] = Byte(o.Y); px[i + 2] = Byte(o.Z); px[i + 3] = 255;
            }
        });
        var pen = new Brush(px, MapN, X0, Y0, k); var lo = new Vector2(X0 - 8, Y0 - 8); var hi = lo + new Vector2(span + 16); bool Here(float x, float y) => x > lo.X && y > lo.Y && x < hi.X && y < hi.Y;
        foreach (var i in Pieces(w, X0, Y0, span)) { var (a, b) = w.RailSpan(i); for (var s = MathF.Ceiling(a / 3) * 3; s < b; s += 3) { var (p, _) = w.RailAt(s); var (q, d) = w.RailAt(s + 3f); pen.Stroke(p, q, 0.42f, Dark); var n = new Vector2(-MathF.Sin(d), MathF.Cos(d)); pen.Stroke(p - n * 1.7f, p + n * 1.7f, 0.25f, Dark); if (w.Siding(s) is > 0.5f and var o) { pen.Stroke(p + n * o, q + n * w.Siding(s + 3), 0.3f, Dark); pen.Stroke(p + n * (o - 1.3f), p + n * (o + 1.3f), 0.2f, Dark); } } }
        if (w.Spans != null) foreach (var s in w.Spans) { if (!Here(s.A.X, s.A.Y) && !Here(s.B.X, s.B.Y)) continue; var d = s.Dir; var n = new Vector2(-d.Y, d.X); pen.Stroke(s.A, s.B, 1.7f, new(0.78f, 0.64f, 0.44f)); for (var i = -1; i <= 1; i += 2) { pen.Stroke(s.A + n * 2.3f * i, s.B + n * 2.3f * i, 0.3f, Dark); pen.Stroke(s.A + n * 2.3f * i, s.A + n * 3.6f * i - d * 1.6f, 0.3f, Dark); pen.Stroke(s.B + n * 2.3f * i, s.B + n * 3.6f * i + d * 1.6f, 0.3f, Dark); } }
        foreach (var t in trees.Where(t => !t.Stump && !t.Dead && Here(t.X, t.Y)).Select(t => new Sapling(t.X, t.Y, t.Kind, t.Size)).Concat(wild.Where(t => Here(t.X, t.Y))).OrderBy(t => t.Y))
        {
            var at = new Vector2(t.X, t.Y); var r = 1.05f * t.Size + 0.35f; var ink = new Vector3(0.20f, 0.26f, 0.14f); pen.Blob(at + new Vector2(0.7f, 0.8f), r, new(0.30f, 0.28f, 0.18f), 0.28f);
            if (t.Kind == 2) { pen.Blob(at, r * 0.95f, ink, 0.9f); pen.Blob(at, r * 0.95f - 0.45f, new(0.36f, 0.46f, 0.32f)); for (var i = 0; i < 3; i++) { var a = i * MathF.Tau / 6 + 0.3f; var v = new Vector2(MathF.Cos(a), MathF.Sin(a)) * r * 0.7f; pen.Stroke(at - v, at + v, 0.1f, ink, 0.6f); } } else { pen.Blob(at, r, ink, 0.85f); pen.Blob(at, r - 0.42f, t.Kind == 1 ? new(0.60f, 0.64f, 0.36f) : new(0.50f, 0.58f, 0.33f)); pen.Blob(at - new Vector2(r * 0.25f), r * 0.38f, new(0.68f, 0.72f, 0.46f), 0.8f); }
        }
        foreach (var b in built)
        {
            float x0 = b.X0, y0 = b.Y0, x1 = x0 + b.WX, y1 = y0 + b.WY; if (x1 < X0 - 2 || y1 < Y0 - 2 || x0 > X0 + span + 2 || y0 > Y0 + span + 2) continue; pen.Area(x0 + 0.8f, y0 + 1, x1 + 1.1f, y1 + 1.3f, Dark, 0.30f); var c = b.Project >= 0 ? new Vector3(0.75f, 0.60f, 0.42f) : b.Ruined ? new(0.48f, 0.42f, 0.36f) : b.Biz != null ? new Vector3(0.62f, 0.27f, 0.19f) : new(0.55f, 0.36f, 0.25f); pen.Area(x0, y0, x1, y1, Dark); pen.Area(x0 + 0.5f, y0 + 0.5f, x1 - 0.5f, y1 - 0.5f, c); if (b.Project >= 0 || b.Ruined) continue;
            if (b.WX > b.WY) { pen.Area(x0 + 0.5f, (y0 + y1) / 2, x1 - 0.5f, y1 - 0.5f, Dark, 0.20f); pen.Stroke(new(x0 + 0.5f, (y0 + y1) / 2), new(x1 - 0.5f, (y0 + y1) / 2), 0.2f, Dark, 0.8f); } else { pen.Area((x0 + x1) / 2, y0 + 0.5f, x1 - 0.5f, y1 - 0.5f, Dark, 0.20f); pen.Stroke(new((x0 + x1) / 2, y0 + 0.5f), new((x0 + x1) / 2, y1 - 0.5f), 0.2f, Dark, 0.8f); }
        }
        return new(X0, Y0, span, MapN, px, w.Day);
    }
    static List<int> Pieces(World w, float x0, float y0, float span) { var l = new List<int>(); for (var i = 0; i + 1 < w.RailX.Count; i++) if (MathF.Max(w.RailX[i], w.RailX[i + 1]) > x0 - 8 && MathF.Min(w.RailX[i], w.RailX[i + 1]) < x0 + span + 8 && MathF.Max(w.RailY[i], w.RailY[i + 1]) > y0 - 8 && MathF.Min(w.RailY[i], w.RailY[i + 1]) < y0 + span + 8) l.Add(i); return l; }

    /// <summary>A wide view, from the lie of the land: washes and shading, little trees for forests and peaks for mountains, rivers, roads, rails, towns and the lines between counties.</summary>
    static Vellum Wide(Chart land, World w, float X0, float Y0, float span, int n, Building[] built)
    {
        int S = land.S, E = n + 2, seed = land.Seed; var k = span / n; var px = new byte[n * n * 4]; var hs = new float[E * E]; var so = new byte[E * E]; var mt = new float[E * E]; var home = w?.Counties.Count > 1 ? w.Counties.ToArray() : null; var cty = home == null ? null : new byte[E * E];
        Parallel.For(0, E, j =>
        {
            for (var i = 0; i < E; i++)
            {
                float x = Math.Clamp(X0 + (i - 0.5f) * k, 0, S - 1), y = Math.Clamp(Y0 + (j - 0.5f) * k, 0, S - 1); var c = j * E + i; var m = mt[c] = land.Mount(x, y); if (cty != null) { var bd = float.MaxValue; for (var q = 0; q < home.Length; q++) { float ax = x - home[q].X, ay = y - home[q].Y, d = ax * ax + ay * ay; if (d < bd) { bd = d; cty[c] = (byte)q; } } }
                if (k < 24 && w?.Peek((int)x >> 6, (int)y >> 6) is { } p) { ref readonly var q = ref p.C[((int)y & 63) << 6 | (int)x & 63]; hs[c] = q.H; var road = (Pave)q.Paving is Pave.Dirt or Pave.Cobble or Pave.Flag || q.Wear > 110; so[c] = (byte)(q.WaterD > 0 ? 20 : road && k < 7 ? 21 : q.Ground); continue; }
                var s = land.ShoreAt(x, y); var ds = land.Waste(x, y); var z = hs[c] = Chart.Carve(land.Rise(x, y, s, m, ds), s); var r = Mx.Noise(x / 33f, y / 33f, seed + 20); so[c] = (byte)(z < World.WaterZ ? 20 : (int)(z < 0.05f ? Soil.Bank : m > 0.55f + r * 0.25f && z > 7 || z > 13 + r * 4 ? Soil.Rock : ds > 0.55f + r * 0.2f ? Soil.Desert : land.Wood(x, y) > 0.5f + r * 0.15f ? Soil.Forest : ds > 0.25f + r * 0.2f || Mx.Noise(x / 130f, y / 130f, seed + 21) > 0.42f ? Soil.Dry : Soil.Grass));
            }
        });
        var bump = 0.075f * 3 / (2 * k) * MathF.Min(6, 0.6f + k * 0.35f); Parallel.For(0, n, y =>
        {
            for (var x = 0; x < n; x++)
            {
                var c = (y + 1) * E + x + 1; float fx = X0 + (x + 0.5f) * k, fy = Y0 + (y + 0.5f) * k, dx = hs[c + 1] - hs[c - 1], dy = hs[c + E] - hs[c - E]; var fine = Mx.Hash01(x, y, 3) - 0.5f; var g = so[c]; var o = g == 20 ? new Vector3(0.58f, 0.68f, 0.66f) : g == 21 ? new(0.70f, 0.50f, 0.30f) : Wash((Soil)g == Soil.Tilled ? Soil.Tilled : (Soil)g);
                if (g < 20) { o = Vector3.Lerp(o, new(0.74f, 0.66f, 0.55f), Mx.Sat(mt[c] * 1.3f - 0.25f) * 0.5f); o *= Math.Clamp(1 + (dx + dy) * bump, 0.66f, 1.12f); var cold = land.Warmth(fx, fy); o = Vector3.Lerp(o, new(0.95f, 0.94f, 0.90f), Mx.Smooth(-5.5f, -13, cold) * 0.62f); }
                o *= 1 + fine * 0.026f + Mx.Noise(x / 60f, y / 60f, 5) * 0.022f; var wet = 0; if (so[c - 1] == 20) wet++; if (so[c + 1] == 20) wet++; if (so[c - E] == 20) wet++; if (so[c + E] == 20) wet++; if (g != 20 && wet > 0) o = Vector3.Lerp(o, new(0.20f, 0.24f, 0.26f), 0.7f); else if (g == 20 && wet < 4) o = Vector3.Lerp(o, new(0.26f, 0.36f, 0.40f), 0.45f);
                if (k < 4 && g < 20) { var step = k < 2.2f ? 5f : 10f; var q = hs[c] / step; var slope = MathF.Sqrt(dx * dx + dy * dy) / 2; var off = MathF.Abs(q - MathF.Round(q)) * step / MathF.Max(slope, 0.02f); if (off < 1) o = Vector3.Lerp(o, new(0.50f, 0.32f, 0.18f), 0.24f * (1 - off)); }
                if (cty != null && (cty[c] != cty[c + 1] || cty[c] != cty[c + E]) && (x + y) / 5 % 3 < 2) o = Vector3.Lerp(o, new(0.45f, 0.20f, 0.14f), 0.72f);
                var i = (y * n + x) * 4; px[i] = Byte(o.X); px[i + 1] = Byte(o.Y); px[i + 2] = Byte(o.Z); px[i + 3] = 255;
            }
        });
        var pen = new Brush(px, n, X0, Y0, k); int Kind(float x, float y) { int i = (int)((x - X0) / k) + 1, j = (int)((y - Y0) / k) + 1; return (uint)i < E && (uint)j < E ? j * E + i : -1; }
        // rivers too narrow to show by themselves
        var water = new Vector3(0.40f, 0.53f, 0.55f); bool Afloat(Vector2 q) { var c = Kind(q.X, q.Y); return c > E && c < E * E - E && so[c] == 20 && so[c - 1] == 20 && so[c + 1] == 20 && so[c - E] == 20 && so[c + E] == 20; }
        foreach (var r in land.Rivers) for (var i = 0; i + 1 < r.Length; i++) { var wide = r[i].w + r[i + 1].w; if (wide / k < 2.6f && !(Afloat(r[i].p) && Afloat(r[i + 1].p))) pen.Stroke(r[i].p, r[i + 1].p, MathF.Max(0.42f * k, wide / 2), water, Mx.Sat(0.35f + wide / k * 0.5f)); }
        // forests and mountains, each by its sign, on a net that stays where it is when the sheet is drawn again
        var net = 11 * k; for (var j = (int)MathF.Floor(Y0 / net); j <= (Y0 + span) / net; j++) for (var i = (int)MathF.Floor(X0 / net); i <= (X0 + span) / net; i++)
        {
            float x = (i + 0.15f + 0.7f * Mx.Hash01(i, j, 61)) * net, y = (j + 0.15f + 0.7f * Mx.Hash01(i, j, 62)) * net; var c = Kind(x, y); if (c < 0 || so[c] != (byte)Soil.Forest || Mx.Hash01(i, j, 63) > 0.86f) continue; var at = new Vector2(x, y); var r = (2.0f + 1.1f * Mx.Hash01(i, j, 64)) * k; pen.Blob(at + new Vector2(0.9f, 1.1f) * k, r, new(0.30f, 0.28f, 0.18f), 0.25f); var pine = land.Warmth(x, y) < 0.5f; pen.Blob(at, r, new(0.24f, 0.30f, 0.17f), 0.85f); pen.Blob(at, r - 0.8f * k, pine ? new(0.38f, 0.48f, 0.34f) : new(0.51f, 0.59f, 0.35f)); if (!pine) pen.Blob(at - new Vector2(r * 0.3f), r * 0.35f, new(0.68f, 0.72f, 0.46f), 0.7f);
        }
        if (k > 5) { net = 25 * k; for (var j = (int)MathF.Floor(Y0 / net); j <= (Y0 + span) / net + 1; j++) for (var i = (int)MathF.Floor(X0 / net); i <= (X0 + span) / net; i++) { float x = (i + 0.2f + 0.6f * Mx.Hash01(i, j, 71)) * net, y = (j + 0.2f + 0.6f * Mx.Hash01(i, j, 72)) * net; var c = Kind(x, y); if (c < 0 || so[c] >= 20 || mt[c] < 0.42f) continue; var h = (5 + 8 * Mx.Sat(mt[c] * 1.4f - 0.5f)) * k * (0.8f + 0.4f * Mx.Hash01(i, j, 73)); var top = new Vector2(x, y - h); var l = new Vector2(x - h * 0.85f, y + h * 0.15f); var r = new Vector2(x + h * 0.8f, y + h * 0.2f); for (var q = 0.12f; q < 1; q += 1.3f * k / h) pen.Stroke(Vector2.Lerp(top, r, q), Vector2.Lerp(top, new(x + h * 0.12f, y + h * 0.18f), q), 0.5f * k, new(0.52f, 0.42f, 0.33f), 0.55f); pen.Stroke(top, l, 0.55f * k, Dark, 0.72f); pen.Stroke(top, r, 0.75f * k, Dark, 0.85f); } }
        if (w == null) return new(X0, Y0, span, n, px, 0);
        // the ways across it
        var track = new Vector3(0.45f, 0.27f, 0.15f); foreach (var r in w.Roads) { if (r.N < 2 || r.Hi.X < X0 || r.Hi.Y < Y0 || r.Lo.X > X0 + span || r.Lo.Y > Y0 + span || k > 30 && !r.Trunk && (w.Nodes[r.A].Town < 0 || w.Nodes[r.B].Town < 0)) continue; var step = Math.Max(1, (int)(2.2f * k * r.N / MathF.Max(1, r.Length))); var last = r.P(0); for (var i = step; ; i += step) { var end = i >= r.N - 1; var p = r.P(end ? r.N - 1 : i); pen.Stroke(last, p, MathF.Max(1.3f, (r.Trunk ? 0.62f : 0.42f) * k), track, r.Trunk ? 0.95f : 0.8f); last = p; if (end) break; } }
        if (w.RailX.Count > 1) { var tie = MathF.Max(3, 6 * k); var began = 0f; var last = w.RailAt(0).p; for (var s = 0f; s < w.RailLen; s += MathF.Max(3, 2 * k)) { var (p, d) = w.RailAt(s); if (p.X < X0 - tie || p.Y < Y0 - tie || p.X > X0 + span + tie || p.Y > Y0 + span + tie) { last = p; continue; } pen.Stroke(last, p, MathF.Max(0.5f, 0.55f * k), Dark); last = p; if (s - began >= tie) { began = s; var q = new Vector2(-MathF.Sin(d), MathF.Cos(d)) * MathF.Max(1.7f, 2.4f * k); pen.Stroke(p - q, p + q, 0.45f * k, Dark, 0.9f); } } }
        // towns by their houses while those can be told apart, and by a ring after that
        if (k < 14) foreach (var b in built) { var half = new Vector2(MathF.Max(b.WX, 1.7f * k), MathF.Max(b.WY, 1.7f * k)) / 2; var c = b.Center; if (c.X < X0 - 20 || c.Y < Y0 - 20 || c.X > X0 + span + 20 || c.Y > Y0 + span + 20) continue; if (k < 5) pen.Area(c.X - half.X, c.Y - half.Y, c.X + half.X + 0.6f * k, c.Y + half.Y + 0.6f * k, Dark, 0.8f); pen.Area(c.X - half.X, c.Y - half.Y, c.X + half.X, c.Y + half.Y, b.Biz != null ? new(0.62f, 0.27f, 0.19f) : new(0.50f, 0.32f, 0.22f)); }
        else foreach (var t in w.Towns) { var c = new Vector2(t.CX, t.CY); var r = (t.Role == 0 ? 5.2f : 3.7f) * k; pen.Blob(c, r + 1.1f * k, new(0.93f, 0.88f, 0.74f), 0.9f); pen.Blob(c, r, Dark); pen.Blob(c, r - 1.3f * k, t.Role == 0 ? new(0.66f, 0.20f, 0.15f) : new(0.80f, 0.62f, 0.42f)); if (t.Role == 0) pen.Blob(c, r * 0.3f, new(0.95f, 0.90f, 0.78f)); }
        return new(X0, Y0, span, n, px, w.Day);
    }

    /// <summary>
    /// Has the country drawn again on another thread when a sheet has grown old or no longer reaches far enough. A big finished
    /// sheet is hung up when nobody would notice the moment it takes: behind an open page, or while you sleep.
    /// </summary>
    void KeepMap()
    {
        if (_drawing is { IsCompleted: true } done && (!OneSheet || !_hasMap || Page != Leaf.None || Speed == 0 || W.Player.Pose == Pose.Sleep))
        {
            _drawing = null; if (!done.IsCompletedSuccessfully) Console.Error.WriteLine($"The map could not be drawn: {done.Exception?.GetBaseException().Message}"); else { var (p, small, slot) = done.Result; if (slot == 0) { if (small != null) { Hang(ref _wide, small); Hang(ref _close, p); } else Hang(ref _wide, p); } else if (slot == 1) Hang(ref _close, p); else Hang(ref _view, p); }
        }
        if (_drawing != null) return; var w = W; var S = World.S; Tree[] T() => w.Trees.ToArray(); Building[] B() => w.Buildings.ToArray();
        /* a new town or a new railroad is on the maps at once */ var mark = w.RailMark * 1000 + w.Towns.Count; if (_drawnMark != mark) { if (_wide != null && _drawnMark != 0) { Take(ref _close); Take(ref _view); _wide.Of = _wide.Of with { Day = -99 }; } _drawnMark = mark; }
        if (OneSheet) { if (_wide != null && _wide.Of.Day == w.Day) return; var trees = T(); var built = B(); _drawing = Task.Run(() => { var p = DrawMap(w, 0, 0, S, S * 2, trees, built); return (Boxed(p), Boxed(Halved(p)), 0); }); return; }
        if (_wide == null || w.Day - _wide.Of.Day >= 6) { var built = B(); foreach (var r in w.Roads) w.Bounds(r); _drawing = Task.Run(() => (Boxed(DrawMap(w, 0, 0, S, 2048, null, built)), (Vellum)null, 0)); return; }
        if (Page is Leaf.Map or Leaf.Charter or Leaf.Hall && _askSpan > 0 && (_view == null || !_view.Of.Holds(_askX, _askY, _askX + _askSpan, _askY + _askSpan) || _view.Of.Span > _askSpan * 2.3f || _view.Of.Day != w.Day) && _askSpan < S * 0.8f)
        {
            var span = MathF.Min(S, _askSpan * 1.45f); var x = Math.Clamp(_askX + _askSpan / 2 - span / 2, 0, S - span); var y = Math.Clamp(_askY + _askSpan / 2 - span / 2, 0, S - span); var trees = span < 2400 ? T() : null; var built = B(); foreach (var r in w.Roads) w.Bounds(r); _drawing = Task.Run(() => (Boxed(DrawMap(w, x, y, span, 1536, trees, built)), (Vellum)null, 2)); return;
        }
        var me = w.Player.Pos; const float Round = 1024; if (_close == null || _close.Of.Day != w.Day || Vector2.Distance(me, new(_close.Of.X0 + Round / 2, _close.Of.Y0 + Round / 2)) > 300 && !Edge(_close.Of)) { var x = Math.Clamp(MathF.Round(me.X - Round / 2), 0, S - Round); var y = Math.Clamp(MathF.Round(me.Y - Round / 2), 0, S - Round); var trees = T(); var built = B(); _drawing = Task.Run(() => (Boxed(DrawMap(w, x, y, Round, 1536, trees, built)), (Vellum)null, 1)); }
        bool Edge(Vellum p) => Math.Clamp(MathF.Round(me.X - Round / 2), 0, S - Round) == p.X0 && Math.Clamp(MathF.Round(me.Y - Round / 2), 0, S - Round) == p.Y0;
    }
    int _drawnMark;
    static Vellum Halved(Vellum p) { var n = p.N / 2; var o = new byte[n * n * 4]; Parallel.For(0, n, y => { for (var x = 0; x < n; x++) for (var q = 0; q < 4; q++) { var i = (y * 2 * p.N + x * 2) * 4 + q; o[(y * n + x) * 4 + q] = (byte)((p.Px[i] + p.Px[i + 4] + p.Px[i + p.N * 4] + p.Px[i + p.N * 4 + 4]) >> 2); } }); return p with { N = n, Px = o }; }
    void FreshMap() { for (var i = 0; i < 3 && !_hasMap; i++) { KeepMap(); if (!_hasMap) { try { _drawing?.Wait(); } catch (AggregateException) { } KeepMap(); } } }
    void DropMaps() { DropSurvey(); _platTown = -1; try { if (_drawing != null) { var (p, small, _) = _drawing.Result; Unbox(p); Unbox(small); } } catch (AggregateException) { } _drawing = null; Take(ref _wide); Take(ref _close); Take(ref _view); _askSpan = 0; _mapZ = MathF.Max(1, World.S / 3000f); }
    void Take(ref Sheet s) { if (s == null) return; var old = s; s = null; Dev.Later(() => { _vk.RemoveTexture(old.Tex); Dev.DestroyImage(old.Img); }); }
    /// <summary>Lays the pixels ready where the card can fetch them. Done by whoever drew the sheet, for ten million bytes take their time.</summary>
    unsafe Vellum Boxed(Vellum p) { if (Dev.Packs && p.N % 4 == 0) { Dev.Stage(Etching.Size(p.N), out var box); Etching.Pack(p.Px, p.N, box.Mapped); return p with { Px = null, Box = box, Img = Dev.CreateTexture(p.N, p.N, VkFormat.Bc7UNormBlock) }; } p.Px.CopyTo(Dev.Stage(p.Px.Length, out var from)); return p with { Px = null, Box = from, Img = Dev.CreateTexture(p.N, p.N, VkFormat.R8G8B8A8UNorm) }; }
    void Unbox(Vellum p) { if (p?.Box == null) return; Dev.Destroy(p.Box); Dev.Later(() => Dev.DestroyImage(p.Img)); }
    void Hang(ref Sheet s, Vellum p) { Take(ref s); var img = p.Box != null ? p.Img : Dev.CreateTexture(p.N, p.N, VkFormat.R8G8B8A8UNorm, p.Px); if (p.Box != null) Dev.Fill(img, p.Box); s = new Sheet { Of = p with { Px = null, Box = null, Img = null }, Img = img, Tex = _vk.AddTexture(R.Linear, img.View, VkImageLayout.ShaderReadOnlyOptimal) }; }

    /// <summary>Lays the best sheets there are over a square of the screen that shows this stretch of country.</summary>
    void Lay(ImDrawListPtr d, float2 p, float side, Vector2 o, float span)
    {
        void One(Sheet s) { if (s == null) return; var q = s.Of; float x0 = MathF.Max(o.X, q.X0), y0 = MathF.Max(o.Y, q.Y0), x1 = MathF.Min(o.X + span, q.X0 + q.Span), y1 = MathF.Min(o.Y + span, q.Y0 + q.Span); if (x1 <= x0 || y1 <= y0) return; var u = side / span; d.AddImage(s.Tex, Ink.F(p.X + (x0 - o.X) * u, p.Y + (y0 - o.Y) * u), Ink.F(p.X + (x1 - o.X) * u, p.Y + (y1 - o.Y) * u), Ink.F((x0 - q.X0) / q.Span, (y0 - q.Y0) / q.Span), Ink.F((x1 - q.X0) / q.Span, (y1 - q.Y0) / q.Span)); }
        if (OneSheet) { One(World.S / span < 1.7f ? _wide : _close); return; } (_askX, _askY, _askSpan) = (o.X, o.Y, span); One(_wide); if (_view != null && _view.Of.Grain < _wide.Of.Grain * 0.95f && _view.Of.Span > span * 0.25f) One(_view);
    }

    /// <summary>Close up the houses are drawn again as sharp plans over the sheet, with their doors.</summary>
    void Plans(ImDrawListPtr d, Func<Vector2, float2> M, float span, float side, Vector2? mid = null)
    {
        var u = side / span; var here = mid ?? _mapAt; foreach (var p in W.Plots) if (!p.Sold && !p.Deed && MathF.Abs(p.Center.X - here.X) < span / 2 + p.W && MathF.Abs(p.Center.Y - here.Y) < span / 2 + p.H) { Vector2 q0 = new(p.X0, p.Y0), q1 = new(p.X0 + p.W, p.Y0 + p.H); d.AddRectFilled(M(q0), M(q1), Ink.C(0x4E6E44, 0.16f)); d.AddRect(M(q0), M(q1), Ink.C(0x2E4A28, 0.8f), 0, default, 1.4f); }
        if (u < 3.2f) return; var a = Mx.Smooth(3.2f, 4.6f, u); foreach (var b in W.Buildings)
        {
            if (MathF.Abs(b.Center.X - here.X) > span / 2 + 12 || MathF.Abs(b.Center.Y - here.Y) > span / 2 + 12) continue; Vector2 p0 = new(b.X0, b.Y0), p1 = new(b.X0 + b.WX, b.Y0 + b.WY); var fill = b.Project >= 0 ? 0xC09A6Au : b.Ruined ? 0x7A6A5Au : W.MyPlace(b) ? 0x4E6E44u : b.Biz != null ? 0x9E4530u : 0x8C5C40u; d.AddRectFilled(M(p0), M(p1), Ink.C(fill, a)); if (b.Project < 0 && !b.Ruined) { var m = (p0 + p1) / 2; if (b.WX > b.WY) { d.AddRectFilled(M(new(p0.X, m.Y)), M(p1), Ink.C(0x1A120C, 0.20f * a)); d.AddLine(M(new(p0.X, m.Y)), M(new(p1.X, m.Y)), Ink.C(0x1A120C, 0.7f * a), 1.2f); } else { d.AddRectFilled(M(new(m.X, p0.Y)), M(p1), Ink.C(0x1A120C, 0.20f * a)); d.AddLine(M(new(m.X, p0.Y)), M(new(m.X, p1.Y)), Ink.C(0x1A120C, 0.7f * a), 1.2f); } }
            d.AddRect(M(p0), M(p1), Ink.C(0x1A120C, a), 0, default, MathF.Max(1.2f, 0.3f * u)); if (b.Project < 0) { var o = b.DoorOut; var c = b.ToWorld(b.DoorU, 0); d.AddCircleFilled(M(Vector2.Lerp(c, o, 0.1f)), MathF.Max(2, 0.55f * u), Ink.C(0xF0DFB4, a), 10); }
        }
    }
}
