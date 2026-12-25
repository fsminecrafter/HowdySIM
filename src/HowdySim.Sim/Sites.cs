using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>What a surveyor has to say about one place as the site of a town.</summary>
public sealed class Verdict
{
    public float X, Y; /// <summary>Nought is a wretched place, one could not be better.</summary>
    public float Good; /// <summary>Why no town can stand here at all, or nothing.</summary>
    public string No; /// <summary>Each from nought to one: how much of the country round about is good earth, bare rock with ore in it, woodland and desert, and how handy the water is.</summary>
    public float Soil, Ore, Wood, Dry, Water; /// <summary>Metres between the lowest and the highest ground the town would stand on.</summary>
    public float Fall; public int Near = -1; public float ToTown, ToRail, ToRoad; public Vector2 Rail; public long Land, Line;
    /// <summary>What people would live by here, in the words <see cref="Town.Kind"/> uses.</summary>
    public string Kind => Ore > 0.45f && Ore >= Soil * 0.8f ? "mining" : Wood > 0.55f && Wood > Soil * 0.9f ? "timber" : Soil > 0.5f ? "farming" : Wood > 0.4f ? "timber" : Ore > 0.3f ? "mining" : "cattle";
}

/// <summary>
/// Choosing the ground for a new town. The same rules colour the survey map, answer the pointer and decide what the land
/// office will sell, so the map never promises what the clerk refuses.
/// </summary>
public sealed partial class World
{
    /// <summary>Closer than this to another town and the two would fight over the same fields; further than this from every one and no freight wagon comes out.</summary>
    public const float TooNear = 400, TooFar = 5200, WayFar = 3600; /* nobody cuts a road farther than that through empty country */ const float Outskirts = 380;
    static readonly Vector2[] Ringed = [.. Enumerable.Range(0, 30).Select(i => { var a = i * 2.39996f; return new Vector2(MathF.Cos(a), MathF.Sin(a)) * MathF.Sqrt((i + 0.5f) / 30); })];

    float LayOf(float x, float y) { if (Chart != null && !Surveyed(x, y)) return Chart.Height(x, y); x = Math.Clamp(x, 0, S - 1); y = Math.Clamp(y, 0, S - 1); return H[Idx(x, y)]; }
    bool Surveyed(float x, float y) => Peek((int)(x / 64), (int)(y / 64)) != null;
    /// <summary>Metres to the nearest water, below nought when standing in it.</summary>
    float ShoreOff(float x, float y) { if (Chart != null) return Chart.Water(x, y); if (WaterD[Idx(x, y)] > 0) return -1; return MathF.Max(0, RiverDist(x, y) - RiverW(y)); }

    /// <summary>Judges a place. Without the particulars it is quick enough to be asked for every dot of a map, from any thread.</summary>
    public Verdict Judge(float x, float y, bool full = true)
    {
        var v = new Verdict { X = x, Y = y, ToTown = 1e9f }; foreach (var t in Towns) { if (t.Pop <= 0 && t.Founder < 0) continue; var d = Vector2.Distance(new(t.CX, t.CY), new(x, y)); if (d < v.ToTown) { v.ToTown = d; v.Near = t.Id; } }
        float soil = 0, ore = 0, wood = 0, dry = 0, wet = 0, lo = 1e9f, hi = -1e9f, flood = 0; var n = 0;
        foreach (var r in Ringed)
        {
            var q = new Vector2(x, y) + r * Outskirts; if (!InMap((int)q.X, (int)q.Y)) continue; n++; var off = ShoreOff(q.X, q.Y); if (off < 0) { wet++; continue; }
            if (Chart is { } c) { float m = c.Mount(q.X, q.Y), w = c.Wood(q.X, q.Y), d = c.Waste(q.X, q.Y); if (m > 0.42f) { ore++; continue; } if (d > 0.5f) dry++; if (w > 0.5f) wood++; soil += Mx.Sat((d > 0.55f ? 0.12f : d > 0.25f ? 0.5f : w > 0.55f ? 0.62f : 0.85f) + 0.2f * (1 - Mx.Smooth(12, 150, off))); }
            else { var g = (Soil)Ground[Idx(q.X, q.Y)]; if (g == Soil.Rock) ore++; else if (g == Soil.Desert) dry++; if (ForestAt(q.X, q.Y) > 0.5f) wood++; if (g != Soil.Rock) soil += Fertile[CIdx(q.X, q.Y)]; }
        }
        for (var i = 0; i < 13; i++) { var a = i * MathF.Tau / 6; var q = new Vector2(x, y) + new Vector2(MathF.Cos(a + i / 7 * 0.52f), MathF.Sin(a + i / 7 * 0.52f)) * (i == 12 ? 0 : i < 6 ? 45 : 95); if (!InMap((int)q.X, (int)q.Y)) continue; if (ShoreOff(q.X, q.Y) < 3) flood++; var h = LayOf(q.X, q.Y); lo = MathF.Min(lo, h); hi = MathF.Max(hi, h); }
        n = Math.Max(1, n); v.Soil = Mx.Sat(soil / n / 0.8f); v.Ore = Mx.Sat(ore / n * 4.2f); v.Wood = Mx.Sat(wood / n * 1.7f); v.Dry = dry / n; v.Fall = MathF.Max(0, hi - lo); var near = ShoreOff(x, y); v.Water = near < 20 ? 0.6f : 1 - Mx.Smooth(150, 700, near);
        v.No = x < 260 || y < 260 || x > S - 260 || y > S - 260 ? "Too close to the edge of the territory." : near < 25 || flood > 2 ? "The river would be in the streets." : v.Fall > 9.5f ? "The ground is too steep to lay out streets." : ore / n > 0.62f ? "Nothing but rock. There is no room for a town." : v.ToTown < TooNear ? $"Too close to {T(v.Near)?.Name}. The two would fight over the same land." : v.ToTown > TooFar ? "Too far out. No freight wagon comes this way." : (v.ToRoad = ToWay(x, y)) > WayFar ? "No road comes near this place, or only on the other side of the water." : null;
        // good earth and ore are what a town lives by: either will do, both are best
        float best = MathF.Max(v.Soil, v.Ore), other = MathF.Min(v.Soil, v.Ore); v.Good = Mx.Sat(best * 0.44f + other * 0.26f + v.Water * 0.17f + v.Wood * 0.15f - v.Dry * 0.24f - Mx.Smooth(4, 9.5f, v.Fall) * 0.30f - wet / n * 0.45f - Mx.Smooth(1700, TooFar, v.ToTown) * 0.24f);
        if (!full) return v;
        if (v.No == null && BuildingsNear(x, y, 75).FirstOrDefault(b => !b.Ruined && b.Kind != BKind.Hideout) is { } had) v.No = $"{Cap(NameOf(had))} stands here already."; if (v.No == null && Plots.Find(p => !p.Sold && Vector2.Distance(p.Center, new(x, y)) < 70 + Math.Max(p.W, p.H) / 2f) is { } lot) v.No = lot.Owner == You ? "There is a plot of yours here already." : $"{P(lot.Owner)?.Name} has land here already."; if (v.No == null && Fields.Exists(f => f.Farm >= 0 && Vector2.Distance(new(f.X0 + f.NX, f.Y0 + f.NY), new(x, y)) < 80)) v.No = "Somebody farms this land.";
        v.Rail = RailNearest(x, y, out v.ToRail, out _); if (v.No == null && v.ToRail < 62) v.No = "The railroad would run through the middle of town."; v.Land = LandGrant(v); v.Line = LinePrice(v.ToRail, new(x, y), v.Rail); return v;
    }

    [JsonIgnore] Dictionary<int, List<(Road r, int i, Vector2 p)>> _ways; [JsonIgnore] int _wayRoads = -1; [JsonIgnore] readonly object _wayLock = new(); const int WayCell = 512;
    /// <summary>Every road written down by the half kilometre it passes through, so that the nearest is found at once. To be asked for before other cores need it.</summary>
    public void KnowWays()
    {
        lock (_wayLock) { if (_ways != null && _wayRoads == Roads.Count) return; var o = new Dictionary<int, List<(Road, int, Vector2)>>(); foreach (var r in Roads) { if (Nodes[r.A].Gang >= 0 || Nodes[r.B].Gang >= 0 || r.N < 12) continue; for (var i = 4; i < r.N - 4; i += 12) { var p = r.P(i); var k = ((int)p.Y / WayCell << 12) + (int)p.X / WayCell; if (!o.TryGetValue(k, out var l)) o[k] = l = new(); l.Add((r, i, p)); } } _ways = o; _wayRoads = Roads.Count; }
    }
    /// <summary>Metres to the nearest road that can be reached without getting wet.</summary>
    float ToWay(float x, float y)
    {
        KnowWays(); var at = new Vector2(x, y); int cx = (int)x / WayCell, cy = (int)y / WayCell; var best = float.MaxValue; for (var ring = 0; ring <= (int)WayFar / WayCell + 1; ring++) { if (best < (ring - 1) * WayCell) break; for (var j = -ring; j <= ring; j++) for (var i = -ring; i <= ring; i += ring == 0 || Math.Abs(j) == ring ? 1 : ring * 2) { if (cx + i < 0 || cy + j < 0 || !_ways.TryGetValue((cy + j << 12) + cx + i, out var l)) continue; var bd = best; var q = default(Vector2); foreach (var (_, _, p) in l) { var d = Vector2.Distance(p, at); if (d < bd) { bd = d; q = p; } } if (bd < best && !Parted(at, q)) best = bd; } } return best;
    }
    /// <summary>The nearest places to turn off a road for somewhere, one to a road, none of them across water.</summary>
    List<(Road r, int i, float d)> WaysTo(float x, float y, int most)
    {
        KnowWays(); var at = new Vector2(x, y); var by = new Dictionary<Road, (int i, float d)>(); foreach (var l in _ways.Values) foreach (var (r, i, p) in l) { var d = Vector2.Distance(p, at); if (d < WayFar + 100 && (!by.TryGetValue(r, out var had) || d < had.d) && !Parted(at, p)) by[r] = (i, d); } return by.OrderBy(q => q.Value.d).Take(most).Select(q => (q.Key, q.Value.i, q.Value.d)).ToList();
    }

    /// <summary>What the government asks for the ground of a whole town: more for good land and for land near people.</summary>
    static long LandGrant(Verdict v) => (long)((26000 + 74000 * v.Good + 24000 * (1 - Mx.Smooth(TooNear, 1500, v.ToTown))) / 500) * 500;


    /// <summary>The nearest point of any railroad, how far off it is, and how far along the line.</summary>
    public Vector2 RailNearest(float x, float y, out float d, out float along)
    {
        var at = new Vector2(x, y); var best = new Vector2(-1); d = 1e9f; along = 0; if (RailX == null) return best; for (var i = 0; i + 1 < RailX.Count; i++)
        {
            var a = new Vector2(RailX[i], RailY[i]); var b = new Vector2(RailX[i + 1], RailY[i + 1]); if (MathF.Min(MathF.Abs(a.X - x), MathF.Abs(b.X - x)) - MathF.Abs(a.X - b.X) > d) continue; var ab = b - a; var t = Mx.Sat(Vector2.Dot(at - a, ab) / MathF.Max(1e-4f, ab.LengthSquared())); var p = a + ab * t; var q = Vector2.Distance(p, at); if (q < d) { d = q; best = p; along = _rs[i] + t * (_rs[i + 1] - _rs[i]); }
        }
        return best;
    }

    /// <summary>Closer than this to a line that runs already, all a station needs is a platform and a loop of track.</summary>
    public const float Alongside = 250;
    /// <summary>Ties, rails and wages for one metre of track, in cents, at ordinary prices.</summary>
    public static float TrackPrice => (TiesPer6 * Goods.Of(G.Plank).Price + RailsPer6 * Goods.Of(G.Iron).Price) / 6f * 1.2f + TrackWork * HandRate * 1.15f;
    public const int TiesPer6 = 4, RailsPer6 = 2; public const float TrackWork = 9;
    /// <summary>What it takes to bring the railroad to a place: the depot, and every metre of track between it and the nearest line. Water and hills make it dearer.</summary>
    public long LinePrice(float far, Vector2 at, Vector2 rail)
    {
        var depot = EstimateCost(BKind.Station, Math.Max(0, NearestTown(at.X, at.Y, out _)?.Id ?? 0)); if (rail.X < 0) return depot; if (far <= Alongside + 90) { RailNearest(at.X, at.Y, out _, out var along); for (var s = MathF.Max(120, along - 260); s < MathF.Min(RailLen - 120, along + 260); s += 21) if (Halts(s)) return depot + (Elder ? 0 : (long)((SideHalf + SideEase * 0.6f) * 2 * TrackPrice)); } var dear = 0f; for (var i = 0; i < 24; i++) { var p = Vector2.Lerp(at, rail, (i + 0.5f) / 24); dear += ShoreOff(p.X, p.Y) < 2 ? 2.2f : (Chart?.Mount(p.X, p.Y) ?? 0) * 1.1f; } return depot + (long)((far * 2.1f + 930) * TrackPrice * (1 + dear / 24));
    }

    /// <summary>The survey map: red where a town would starve or cannot stand, green where the earth is good or there is ore. Safe to draw on another core.</summary>
    public byte[] SurveyMap(float x0, float y0, float span, int n)
    {
        var px = new byte[n * n * 4]; void Row(int j) { for (var i = 0; i < n; i++) { var v = Judge(x0 + (i + 0.5f) * span / n, y0 + (j + 0.5f) * span / n, false); var g = v.No != null ? -0.25f : Mx.Sat((v.Good - 0.24f) / 0.5f); Vector3 bad = new(0.74f, 0.13f, 0.09f), mid = new(0.93f, 0.70f, 0.18f), good = new(0.12f, 0.55f, 0.16f); var c = g <= 0 ? bad : g < 0.5f ? Vector3.Lerp(bad, mid, g * 2) : Vector3.Lerp(mid, good, g * 2 - 1); var k = (j * n + i) * 4; px[k] = (byte)(c.X * 255); px[k + 1] = (byte)(c.Y * 255); px[k + 2] = (byte)(c.Z * 255); px[k + 3] = (byte)(g < 0 ? 150 : 128); } }
        if (Chart == null) for (var j = 0; j < n; j++) Row(j); else Parallel.For(0, n, Row); return px;
    }
}
