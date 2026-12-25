using System.Numerics;

namespace HowdySim.Sim;

/// <summary>What somebody wishes for in a new territory. Anything left out is decided on the spot, and a wish that the land does not allow is granted as near to it as can be.</summary>
public sealed class LandPlan { public string Name, Story; public List<CountyPlan> Counties = new(); public List<PlacePlan> Places = new(); public List<TractPlan> Tracts = new(); /// <summary>Degrees the whole country is warmer than the sketch says, or colder.</summary>
    public float Warmer; }
public sealed class TractPlan { public int Id; public string Name, Story; }
public sealed class CountyPlan { public string Name, Story; public float X = -1, Y = -1; public List<TownPlan> Towns = new(); }
public sealed class TownPlan { public string Kind, Name, Story, Motto, Side; public float X = -1, Y = -1; public int Founded; }
public sealed class PlacePlan { public string Name, Story, Kind; public float X = -1, Y = -1; public int Year; }

/// <summary>Where a county and its five towns are to stand.</summary>
public sealed class Site { public Vector2 At; public Vector2[] Towns = new Vector2[5]; public bool[] Along = new bool[5]; public CountyPlan Plan; }

/// <summary>
/// The men with the chains and the spyglass. They look over land that nobody lives in and say where towns can stand, where
/// the railroad goes and which way the long roads take.
/// </summary>
public sealed class Survey(Chart land, Rng r)
{
    public static readonly string[] Roles = ["city", "cattle", "mining", "farming", "timber"];
    public readonly Chart Land = land; readonly int S = land.S; public readonly List<Site> Sites = new();
    /// <summary>From the middle of a railroad town down to the rails.</summary>
    public static float Yard(int role) => role == 0 ? 88 : 84;
    public static int CountiesFor(int size) => size switch { < 6000 => 1, < 12000 => 2, < 24000 => 3, < 48000 => 4, < 96000 => 6, < 160000 => 8, _ => 10 };

    // ------------------------------------------------------------------ counties and towns

    struct Look { public Vector2 P; public float Water, Mount, Wood, Waste, Peak, Grove; public bool Dry; }

    public void Settle(LandPlan plan)
    {
        var n = CountiesFor(S); if (plan is { Counties.Count: > 0 }) n = Math.Min(n, plan.Counties.Count); var wish = plan?.Counties.Take(n).ToList() ?? new(); while (wish.Count < n) wish.Add(null); if (n > 1) wish = [.. wish.OrderBy(w => w is { X: >= 0 } ? w.X : S * 0.5f)]; var last = new Vector2(-1, S * 0.5f); var edge = MathF.Min(S / 2f, MathF.Max(1250, S * 0.07f));
        for (var k = 0; k < n; k++)
        {
            float lo = n == 1 ? edge : MathF.Max(edge, last.X + 4200), hi = MathF.Min(S - edge, (k + 1f) / n * S - (k + 1 < n ? 900 : 0)); var w = wish[k]; if (n > 1 && w is { X: >= 0 }) { hi = S - edge - (n - 1 - k) * 5000; if (k + 1 < n && wish[k + 1] is { X: >= 0 } next) hi = MathF.Min(hi, MathF.Max(w.X + 600, next.X - 4300)); } if (hi < lo) hi = MathF.Min(S - edge, lo + 500); var tried = new List<(Vector2 p, float s)>(); var many = S <= 2600 ? 1 : 90; for (var i = 0; i < many; i++)
            {
                var c = S <= 2600 ? new Vector2(S / 2f) : new Vector2(r.F(lo, hi), r.F(edge, S - edge)); if (w is { X: >= 0, Y: >= 0 } && i < 60) c = new(Math.Clamp(w.X + r.Gauss() * S * 0.02f, lo, hi), Math.Clamp(w.Y + r.Gauss() * S * 0.02f, edge, S - edge)); var s = Promise(c) - (last.X < 0 || w is { X: >= 0 } ? 0 : MathF.Abs(c.Y - last.Y) / S * 1.6f); if (w is { X: >= 0, Y: >= 0 }) s -= Vector2.Distance(c, new(w.X, w.Y)) / MathF.Min(S, 24000) * 20; tried.Add((c, s));
            }
            Site best = null; foreach (var (c, _) in tried.OrderByDescending(t => t.s).Take(12)) for (var apart = 455f; apart > 290 && best == null; apart -= 40) best = Found(c, MathF.Min(1000, S / 2f - 250), apart, w); if (best == null) for (var apart = 420f; apart > 200 && best == null; apart -= 30) best = Found(new((lo + hi) / 2, S / 2f), S / 2f - 250 is var q && q < 1600 ? q : 1600, apart, w, true); if (best == null) throw new InvalidDataException("The surveyors found no room for a town on this land."); best.Plan = w; Sites.Add(best); last = best.At;
        }
    }

    /// <summary>A quick look round from a hilltop: is there grass, water, wood and rock within an hour's walk?</summary>
    float Promise(Vector2 c)
    {
        float grass = 0, rock = 0, wood = 0, wet = 0, water = 0; for (var i = 0; i < 40; i++) { var a = i * 2.4f; var d = 1000 * MathF.Sqrt((i + 0.5f) / 40); float x = c.X + MathF.Cos(a) * d, y = c.Y + MathF.Sin(a) * d; var m = Land.Mount(x, y); var w = Land.Wood(x, y); var s = Land.Water(x, y); if (s < 0) wet++; else { if (m > 0.4f) rock++; else if (w > 0.5f) wood++; else if (Land.Waste(x, y) < 0.4f) grass++; if (s is > 60 and < 420) water++; } }
        return Mx.Sat(grass / 18) * 1.5f + Mx.Sat(rock / 4) * 1.2f + Mx.Sat(wood / 6) + Mx.Sat(water / 6) * 0.8f - Mx.Sat((wet - 5) / 10) * 2 - Mx.Sat((rock - 16) / 12) * 1.5f + r.F(0, 0.3f);
    }

    /// <summary>A point of the compass as a direction on the map.</summary>
    public static Vector2 Toward(string side) { var d = Vector2.Zero; side = side.ToLowerInvariant(); if (side.Contains("north")) d.Y--; if (side.Contains("south")) d.Y++; if (side.Contains("west")) d.X--; if (side.Contains("east")) d.X++; return d == Vector2.Zero ? d : Vector2.Normalize(d); }

    Site Found(Vector2 c, float reach, float apart, CountyPlan plan, bool any = false)
    {
        const float step = 32; var l = new List<Look>(); for (var y = c.Y - reach; y <= c.Y + reach; y += step) for (var x = c.X - reach; x <= c.X + reach; x += step)
        {
            if (x < 245 || y < 245 || x > S - 245 || y > S - 245) continue; var q = new Look { P = new(MathF.Round(x), MathF.Round(y)), Mount = Land.Mount(x, y) }; if (q.Mount > (any ? 0.8f : 0.5f)) continue; q.Water = Land.Water(x, y); if (q.Water < (any ? 100 : 128)) continue; q.Wood = Land.Wood(x, y); q.Waste = Land.Waste(x, y);
            for (var k = 0; k < 8; k++) { float cs = MathF.Cos(k * 0.785f), sn = MathF.Sin(k * 0.785f); q.Peak += Land.Mount(x + cs * 175, y + sn * 175) / 8; q.Grove += Land.Wood(x + cs * 190, y + sn * 190) / 8; } q.Dry = true; for (var o = -160; o <= 160 && q.Dry; o += 32) q.Dry = Land.ShoreAt(x + o, y + 88).D > 9; l.Add(q);
        }
        if (l.Count == 0) return null; var site = new Site(); var have = new List<Vector2>(); for (var role = 0; role < 5; role++)
        {
            var w = plan?.Towns.Find(t => t.Kind == Roles[role]); var bs = -1e9f; var pick = -1; for (var i = 0; i < l.Count; i++)
            {
                var q = l[i]; var ok = true; foreach (var o in have) if (Vector2.Distance(o, q.P) < apart) { ok = false; break; } if (!ok) continue; if (role < 2 && !q.Dry) continue; if (role == 1) { var d = q.P - have[0]; if (MathF.Abs(d.X) < MathF.Max(400, apart * 0.9f) || MathF.Abs(d.Y) > MathF.Abs(d.X) * 0.75f) continue; }
                var s = Mx.Hash01((int)q.P.X, (int)q.P.Y, 5) * 0.25f - (role == 0 ? Vector2.Distance(q.P, c) / 700 : MathF.Max(0, Vector2.Distance(q.P, have[0]) - 760) / 260); s += role switch
                {
                    0 => -q.Mount * 5 - q.Waste * 1.6f - q.Wood * 1.1f - MathF.Max(0, q.Water - 190) / 330, 1 => -q.Mount * 5 - q.Wood * 1.6f - q.Waste * 2.8f - MathF.Max(0, q.Water - 400) / 900, 2 => MathF.Min(0.75f, q.Peak) * 5 - q.Mount * 2.2f - q.Waste * 0.4f, 3 => -q.Waste * 3.5f - q.Mount * 5 - q.Wood * 1.7f - MathF.Max(0, q.Water - 260) / 500, _ => MathF.Min(0.85f, q.Grove) * 4 - q.Mount * 1.5f - q.Peak * 0.6f - q.Wood * 0.4f
                };
                if (w is { X: >= 0, Y: >= 0 }) s -= Vector2.Distance(q.P, new(w.X, w.Y)) / 130; else if (role > 0 && w?.Side != null) s -= Vector2.Distance(q.P, have[0] + Toward(w.Side) * MathF.Min(reach * 0.75f, 640)) / 230; if (s > bs) { bs = s; pick = i; }
            }
            if (pick < 0) return null; have.Add(l[pick].P); site.Towns[role] = l[pick].P; site.Along[role] = role < 2 || r.Chance(0.5f);
        }
        site.At = have[0]; return site;
    }

    // ------------------------------------------------------------------ the railroad

    /// <summary>One line from the west edge to the east, by every railroad town. Gives the course and how high the bed lies.</summary>
    public (List<float> x, List<float> y, List<float> h) Rail(List<Pad> pads)
    {
        var stops = Sites.SelectMany(s => new[] { (s.Towns[0], 0), (s.Towns[1], 1) }).OrderBy(t => t.Item1.X).ToList(); var all = Sites.SelectMany(s => s.Towns).ToList(); var way = new List<(Vector2 p, bool firm)>(); const float Run = 165; const float gap = 12;
        float Cost(float x, float y) { var w = Land.ShoreAt(x, y); var c = 1 + Land.Mount(x, y) * 7 + (w.D < 0 ? w.Lake ? 60 : 6 : w.D < 30 ? 1.3f : 0); foreach (var t in all) { var d = Vector2.Distance(t, new(x, y)); if (d < 215) c += d < 160 ? 40 : 6; } return c; }
        Vector2 From(int i) => stops[i].Item1 + new Vector2(Run, Yard(stops[i].Item2)); Vector2 To(int i) => stops[i].Item1 + new Vector2(-Run, Yard(stops[i].Item2));
        void Leg(Vector2 a, Vector2 b) { foreach (var p in Even(Way(a, b, Cost), gap)) way.Add((p, false)); }
        void Straight(int i) { var y = stops[i].Item1.Y + Yard(stops[i].Item2); for (var o = -Run; o <= Run; o += gap) way.Add((new(stops[i].Item1.X + o, y), MathF.Abs(o) < 112)); }
        Leg(new(0, Math.Clamp(To(0).Y + r.F(-90, 90), 60, S - 60)), To(0)); for (var i = 0; i < stops.Count; i++) { Straight(i); if (i + 1 < stops.Count) Leg(From(i), To(i + 1)); } Leg(From(stops.Count - 1), new(S - 1, Math.Clamp(From(stops.Count - 1).Y + r.F(-90, 90), 60, S - 60)));
        for (var k = way.Count - 1; k > 0; k--) if (Vector2.Distance(way[k].p, way[k - 1].p) < 1) way.RemoveAt(k); for (var pass = 0; pass < 46; pass++) { var was = way[0].p; for (var i = 1; i < way.Count - 1; i++) { var p = way[i].p; if (!way[i].firm) way[i] = ((was + p * 2 + way[i + 1].p) / 4, false); was = p; } }
        var fine = Even([.. way.Select(w => w.p)], S > 20000 ? 8 : 4); var x = fine.ConvertAll(p => p.X); var yy = fine.ConvertAll(p => p.Y); var n = fine.Count; var step = S > 20000 ? 8f : 4f;
        // the bed follows the land in long easy grades, comes in level at every platform and low over the water
        var h = new float[n]; Parallel.For(0, n, i => { float px = fine[i].X, py = fine[i].Y; var s = Land.ShoreAt(px, py); var g = Land.Rise(px, py, s); foreach (var q in pads) { var d = Vector2.Distance(fine[i], new(q.X, q.Y)); if (d < Pad.Out) g = Mx.Lerp(q.Level, g, Mx.Smooth(Pad.In, Pad.Out, d)); } h[i] = MathF.Max(1.2f, g); });
        var half = (int)(95 / step); for (var pass = 0; pass < 3; pass++) { var sum = new double[n + 1]; for (var i = 0; i < n; i++) sum[i + 1] = sum[i] + h[i]; for (var i = 0; i < n; i++) { int a = Math.Max(0, i - half), b = Math.Min(n, i + half + 1); h[i] = (float)((sum[b] - sum[a]) / (b - a)); } }
        var wet = new float[n]; for (var i = 0; i < n; i++) wet[i] = Land.ShoreAt(fine[i].X, fine[i].Y).D < 2 ? 0 : i > 0 ? wet[i - 1] + step : 9999; for (var i = n - 2; i >= 0; i--) wet[i] = MathF.Min(wet[i], wet[i + 1] + step);
        for (var i = 0; i < n; i++) { foreach (var (t, role) in stops) { var d = Vector2.Distance(fine[i], t + new Vector2(0, Yard(role))); if (d < 260) h[i] = Mx.Lerp(pads.MinBy(q => Vector2.DistanceSquared(new(q.X, q.Y), t)).Level, h[i], Mx.Smooth(120, 260, d)); } h[i] = Mx.Lerp(0.75f, h[i], Mx.Smooth(8, 90, wet[i])); } return (x, yy, [.. h]);
    }

    // ------------------------------------------------------------------ long roads

    /// <summary>The road from one county to the next, from town to town. It goes round lakes and keeps to the valleys.</summary>
    public List<Vector2> Trunk(Vector2 a, Vector2 b)
    {
        var all = Sites.SelectMany(s => s.Towns).ToList(); float Cost(float x, float y) { var w = Land.ShoreAt(x, y); var c = 1 + Land.Mount(x, y) * 3 + Land.Wood(x, y) * 0.4f + (w.D < 0 ? w.Lake ? 80 : 14 : w.D < 12 ? 1 : 0); foreach (var t in all) if (t != a && t != b && Vector2.Distance(t, new(x, y)) < 190) c += 8; return c; }
        var p = Even(Way(a, b, Cost), 9); for (var pass = 0; pass < 12; pass++) { var was = p[0]; for (var i = 1; i < p.Count - 1; i++) { var q = p[i]; p[i] = (was + q * 2 + p[i + 1]) / 4; was = q; } } return Even(p, 3);
    }

    // ------------------------------------------------------------------ finding a way over the chart

    /// <summary>The easiest way between two places. A long one is found on a coarse net first and gone over again finely near both ends.</summary>
    List<Vector2> Way(Vector2 a, Vector2 b, Func<float, float, float> cost)
    {
        var d = Vector2.Distance(a, b); if (d < 5500) return Net(a, b, MathF.Max(16, d / 260), 900, cost); var far = Net(a, b, d / 260, MathF.Max(2500, d * 0.22f), cost); int i = 0, j = far.Count - 1; while (i < far.Count - 1 && Vector2.Distance(far[i], a) < 2600) i++; while (j > i && Vector2.Distance(far[j], b) < 2600) j--; var o = Net(a, far[i], 24, 900, cost); for (var k = i + 1; k < j; k++) o.Add(far[k]); o.AddRange(Net(far[j], b, 24, 900, cost)); return o;
    }
    List<Vector2> Net(Vector2 a, Vector2 b, float cell, float room, Func<float, float, float> cost)
    {
        float x0 = MathF.Max(0, MathF.Min(a.X, b.X) - room), y0 = MathF.Max(0, MathF.Min(a.Y, b.Y) - room), x1 = MathF.Min(S - 1, MathF.Max(a.X, b.X) + room), y1 = MathF.Min(S - 1, MathF.Max(a.Y, b.Y) + room); int w = (int)((x1 - x0) / cell) + 2, h = (int)((y1 - y0) / cell) + 2; var c = new float[w * h]; Parallel.For(0, h, y => { for (var x = 0; x < w; x++) c[y * w + x] = cost(MathF.Min(S - 1, x0 + x * cell), MathF.Min(S - 1, y0 + y * cell)); });
        int At(Vector2 p) => Math.Clamp((int)MathF.Round((p.Y - y0) / cell), 0, h - 1) * w + Math.Clamp((int)MathF.Round((p.X - x0) / cell), 0, w - 1); int s = At(a), g = At(b); var best = new float[w * h]; Array.Fill(best, float.MaxValue); var from = new int[w * h]; var q = new PriorityQueue<int, float>(); best[s] = 0; from[s] = -1; q.Enqueue(s, 0); var done = new bool[w * h];
        while (q.TryDequeue(out var i, out _)) { if (i == g) break; if (done[i]) continue; done[i] = true; int cx = i % w, cy = i / w; for (var dy = -1; dy <= 1; dy++) for (var dx = -1; dx <= 1; dx++) { int nx = cx + dx, ny = cy + dy; if (dx == 0 && dy == 0 || (uint)nx >= (uint)w || (uint)ny >= (uint)h) continue; var o = ny * w + nx; if (done[o]) continue; var v = best[i] + (c[i] + c[o]) / 2 * (dx != 0 && dy != 0 ? 1.4142f : 1); if (v >= best[o]) continue; best[o] = v; from[o] = i; int gx = Math.Abs(nx - g % w), gy = Math.Abs(ny - g / w); q.Enqueue(o, v + Math.Max(gx, gy) + 0.4142f * Math.Min(gx, gy)); } }
        var l = new List<Vector2>(); for (var i = g; i >= 0; i = from[i]) l.Add(new(x0 + i % w * cell, y0 + i / w * cell)); l.Reverse(); l[0] = a; if (l.Count > 1) l[^1] = b; else l.Add(b); return l;
    }
    /// <summary>The same line with a point every so many metres.</summary>
    public static List<Vector2> Even(List<Vector2> p, float gap)
    {
        var o = new List<Vector2> { p[0] }; var last = p[0]; var need = gap; for (var i = 1; i < p.Count; i++) { var d = Vector2.Distance(last, p[i]); if (d < 1e-4f) continue; var dir = (p[i] - last) / d; var t = need; while (t <= d) { o.Add(last + dir * t); t += gap; } need = t - d; last = p[i]; } if (Vector2.Distance(o[^1], p[^1]) > gap * 0.3f) o.Add(p[^1]); else o[^1] = p[^1]; return o;
    }
}
