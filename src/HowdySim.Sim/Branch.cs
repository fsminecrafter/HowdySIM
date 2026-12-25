using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>A new piece of railroad: it leaves the old line, runs past a town and comes back to the old line further on. While it is being laid the trains go on using the old one.</summary>
public sealed class Spur
{
    public int Id, Town, Depot = -1; public List<float> X = new(), Y = new(), H = new(); /// <summary>Where on the old line it begins and ends, and how far along itself the platform is, in metres.</summary>
    public float From, To, Halt; public float Len, Side; /// <summary>Metres laid so far, first of the line and then of the siding, and the minutes of work that have gone into the next one.</summary>
    public float Laid, Sweat; public long Fund, Spent; public int[] Stock = new int[Goods.N]; public List<int> Gang = new(); public bool Open; public int Begun;
    [JsonIgnore] public float[] S; [JsonIgnore] public HashSet<int> Tiles; [JsonIgnore] public float Goal => Len + Side; [JsonIgnore] public bool Finished => Laid >= Goal - 0.01f;
}

/// <summary>
/// Railroads for new towns. A town beside the line only needs a depot. Any other pays for the line to be led past it, so the
/// further away it is the more ties, rails and wages that takes. The company sends a gang and the material on the next
/// train, and they lay it metre by metre from the old line. When the last spike is in, trains take the new way.
/// </summary>
public sealed partial class World
{
    public Roll<Spur> Spurs = new(); /// <summary>Goes up whenever the line has been changed, so that whoever has drawn it draws it again.</summary>
    [JsonIgnore] public int RailMark; const int Cell_ = 20; const float RailGrade_ = 0.026f;

    static void Measure(Spur p) { p.S = new float[p.X.Count]; for (var i = 1; i < p.S.Length; i++) p.S[i] = p.S[i - 1] + Vector2.Distance(new(p.X[i], p.Y[i]), new(p.X[i - 1], p.Y[i - 1])); p.Tiles = new(); for (var i = 0; i + 1 < p.X.Count; i++) Across(p.X[i], p.Y[i], p.X[i + 1], p.Y[i + 1], 16, k => p.Tiles.Add(k)); }
    /// <summary>A point of a new line, so many metres from where it leaves the old one, with the way it runs and how high its bed lies.</summary>
    public (Vector2 p, float dir, float z) SpurAt(Spur p, float s)
    {
        if (p.S == null) Measure(p); if (p.X.Count < 2) { var (q, d) = RailAt(p.From); return (q, d, RailH.Count > 1 ? RailTop(p.From) : LayOf(q.X, q.Y)); } s = Math.Clamp(s, 0, p.Len); var i = Array.BinarySearch(p.S, s); if (i < 0) i = ~i - 1; i = Math.Clamp(i, 0, p.S.Length - 2); var a = new Vector2(p.X[i], p.Y[i]); var b = new Vector2(p.X[i + 1], p.Y[i + 1]); var t = (s - p.S[i]) / MathF.Max(0.01f, p.S[i + 1] - p.S[i]); return (Vector2.Lerp(a, b, t), MathF.Atan2(b.Y - a.Y, b.X - a.X), Mx.Lerp(p.H[i], p.H[i + 1], t));
    }
    /// <summary>Where the gang is at work: on the line itself, and when that is done on the siding beside the platform.</summary>
    public (Vector2 p, float dir, float z) Railhead(Spur p, float laid)
    {
        if (laid < p.Len) return SpurAt(p, laid); var k = p.Side <= 0 ? 0 : (laid - p.Len) / p.Side; var at = p.Halt - Pulled + (k * 2 - 1) * (SideHalf + SideEase * 0.6f); Vector2 q; float d, z; if (p.X.Count < 2) { (q, d) = RailAt(p.From + at); z = RailH.Count > 1 ? RailTop(p.From + at) : LayOf(q.X, q.Y); } else (q, d, z) = SpurAt(p, at); var off = SideOff * (1 - Mx.Smooth(SideHalf, SideHalf + SideEase, MathF.Abs(at - p.Halt + Pulled))); return (q + new Vector2(-MathF.Sin(d), MathF.Cos(d)) * off, d, z);
    }
    /// <summary>Is ground wanted for a railroad that is not there yet?</summary>
    bool Railbound(int x, int y, int w, int h)
    {
        foreach (var p in Spurs)
        {
            if (p.Open || p.X.Count < 2) continue; if (p.S == null) Measure(p); var hit = false; for (var ty = y >> 6; ty <= y + h >> 6 && !hit; ty++) for (var tx = x >> 6; tx <= x + w >> 6 && !hit; tx++) hit = p.Tiles.Contains(PKey(tx, ty)); if (!hit) continue;
            for (var i = 0; i + 1 < p.X.Count; i++) { float lx = MathF.Min(p.X[i], p.X[i + 1]) - 7, hx = MathF.Max(p.X[i], p.X[i + 1]) + 7, ly = MathF.Min(p.Y[i], p.Y[i + 1]) - 6, hy = MathF.Max(p.Y[i], p.Y[i + 1]) + 8; if (lx < x + w && x < hx && ly < y + h && y < hy) return true; }
        }
        return false;
    }

    // ------------------------------------------------------------------ surveying

    /// <summary>What a railroad for a town would be: the way it would run, where the depot would stand and what it costs altogether, or why there cannot be one.</summary>
    public (Spur way, (int x, int y) depot, long cost, string no) PlanRail(Town t)
    {
        if (RailX.Count < 2 || StopS.Count == 0) return (null, default, 0, "There is no railroad in the territory."); if (Spurs.Exists(p => p.Town == t.Id) || CountAll(t.Id, BKind.Station) > 0) return (null, default, 0, "There is one already."); var at = new Vector2(t.CX, t.CY); RailNearest(at.X, at.Y, out var far, out var along); var sp = Specs.Of(BKind.Station); var depot = EstimateCost(BKind.Station, t.Id) * 11 / 10; var side = Elder ? 0 : (SideHalf + SideEase * 0.6f) * 2;
        bool Room(float cx, float cy, float s0) { /* a platform of its own, clear of the others */ int x = (int)cx - 9, y = (int)cy - sp.D - 8; if (!AreaFree(x - 1, y - 1, sp.W + 2, sp.D + 2, true) || BuildingAt(cx - 60, cy + 4, 3) != null || BuildingAt(cx + 60, cy + 4, 3) != null) return false; foreach (var h in StopS) if (s0 >= 0 && MathF.Abs(h - Pulled - s0) < 240) return false; return true; }
        if (far <= Alongside + 90)
        {
            (float s, float sc)? best = null; for (var s = MathF.Max(120, along - 260); s < MathF.Min(RailLen - 120, along + 260); s += 7) { if (!Halts(s)) continue; var (p, _) = RailAt(s); if (!Room(p.X, p.Y, s)) continue; var sc = Vector2.Distance(p, at); if (best == null || sc < best.Value.sc) best = (s, sc); }
            if (best is { } b) { var (p, _) = RailAt(b.s); return (new Spur { Town = t.Id, From = b.s, To = b.s, Halt = Pulled, Side = side }, ((int)p.X - 9, (int)p.Y - sp.D - 8), depot + (long)(side * TrackPrice), null); }
        }
        // where the trains would stand: a level stretch from west to east, near the town and not through it
        var rows = new List<(float cx, float cy, float sc)>(); foreach (var side_ in new[] { 1, -1 }) for (var dy = 62; dy <= 300; dy += 14) for (var dx = -340; dx <= 340; dx += 34)
        {
            float cx = t.CX + dx, cy = t.CY + dy * side_; if (cx < 260 || cx > S - 260 || cy < 60 || cy > S - 60) continue; float lo = 1e9f, hi = -1e9f; var wet = false; for (var k = -4; k <= 4 && !wet; k++) { var x = cx + k * 31; wet = ShoreOff(x, cy) < 9; var h = LayOf(x, cy); lo = MathF.Min(lo, h); hi = MathF.Max(hi, h); } if (wet || hi - lo > 7) continue; var sc = dy * 0.03f + MathF.Abs(dx) * 0.022f + (hi - lo) * 1.6f + (side_ < 0 ? 0.6f : 0); foreach (var q in t.Quarters) if (q.Use is Zoned.Homes or Zoned.Shops && q.Holds(cx, cy)) sc += 2.5f; rows.Add((cx, cy, sc));
        }
        Spur won = null; var place = default((int, int)); var cheap = float.MaxValue; var tried = 0; foreach (var (cx, cy, sc) in rows.OrderBy(r => r.sc))
        {
            if (tried >= 7 || won != null && tried >= 4) break; if (!Room(cx, cy, -1) || Walled(cx, cy)) continue; if (Junctions(cx, cy, along, far) is not { } j) continue; tried++; if (Lead(cx, cy, j.a, j.b) is not { } way) continue; var cost = way.Len + sc * 30; if (cost < cheap) { cheap = cost; won = way; place = ((int)cx - 9, (int)cy - sp.D - 8); }
        }
        if (won == null) return (null, default, 0, "The surveyors have found no way for it. There is water, rock or a town in between."); won.Town = t.Id; won.Side = side; return (won, place, depot + (long)(won.Goal * TrackPrice * Dear(won)), null);
        bool Walled(float cx, float cy) { for (var k = -125; k <= 125; k += 12) { if (BuildingAt(cx + k, cy + 2, 6) != null) return true; } foreach (var f in Fields) if (f.Farm >= 0 && MathF.Abs(f.X0 + f.NX - cx) < 125 + f.NX && MathF.Abs(f.Y0 + f.NY - cy) < 9 + f.NY) return true; return false; }
    }
    /// <summary>Could a train stand here on the old line: straight, from west to east, on dry land and well away from the next station?</summary>
    bool Halts(float s) { var (p, d) = RailAt(s); if (MathF.Abs(MathF.Sin(d)) > 0.13f || MathF.Cos(d) < 0 || MathF.Abs(MathF.Sin(RailAt(s - 50).dir)) > 0.2f || MathF.Abs(MathF.Sin(RailAt(s + 50).dir)) > 0.2f) return false; foreach (var h in StopS) if (MathF.Abs(h - Pulled - s) < 240) return false; return ShoreOff(p.X - 60, p.Y + 4) >= 6 && ShoreOff(p.X + 60, p.Y + 4) >= 6; }
    /// <summary>How much more than on level ground the work costs: trestles over water, cuttings and banks.</summary>
    float Dear(Spur p) { if (p.X.Count < 2) return 1; var sum = 0f; for (var i = 0; i < p.X.Count; i++) sum += Toil(p.X[i], p.Y[i], p.H[i]); return sum / p.X.Count; }
    float Toil(float x, float y, float z) => 1 + (ShoreOff(x, y) < 1 ? 1.6f : 0) + MathF.Min(1.5f, MathF.Abs(z - LayOf(x, y)) * 0.3f);

    /// <summary>Where the new line would leave the old one and where it would come back: west of the platform and east of it, with no other station in between.</summary>
    (float a, float b)? Junctions(float cx, float cy, float along, float far)
    {
        var reach = far * 1.2f + 700; (float, float)? best = null; var bs = float.MaxValue; var west = new List<(float s, float d)>(); var east = new List<(float s, float d)>(); for (var s = MathF.Max(60, along - reach); s < MathF.Min(RailLen - 60, along + reach); s += 30)
        {
            var near = false; foreach (var h in StopS) if (MathF.Abs(s - h + Pulled) < SideHalf + SideEase + 34) { near = true; break; } if (near) continue; var (p, d) = RailAt(s); var way = new Vector2(MathF.Cos(d), MathF.Sin(d)); var o = new Vector2(cx - 180, cy) - (p + way * Off_); var l = o.Length(); /* the less it has to turn, where it leaves the old line and where it comes to the platform, the better */ if (l > 60) west.Add((s, l + Turn(o.X / l) + Turn(Vector2.Dot(o, way) / l))); o = p - way * Off_ - new Vector2(cx + 180, cy); l = o.Length(); if (l > 60) east.Add((s, l + Turn(o.X / l) + Turn(Vector2.Dot(o, way) / l)));
        }
        foreach (var (a, da) in west) foreach (var (b, db) in east) { if (b < a + 300) continue; var sc = da + db - (b - a) * 0.35f; if (sc >= bs) continue; var between = false; foreach (var h in StopS) if (h > a && h < b) { between = true; break; } if (between) continue; bs = sc; best = (a, b); } return best; static float Turn(float dot) => (1 - dot) * 260 + (dot < -0.2f ? 500 : 0);
    }
    /// <summary>Lays the way out from the old line past the platform and back again, or nothing if there is none.</summary>
    Spur Lead(float cx, float cy, float a, float b)
    {
        var (pa, da) = RailAt(a); var (pb, db) = RailAt(b); static Vector2 V(float d) => new(MathF.Cos(d), MathF.Sin(d)); var a1 = pa + V(da) * Off_; var b1 = pb - V(db) * Off_; var w0 = new Vector2(cx - 180, cy); var e0 = new Vector2(cx + 180, cy); var l = new List<Vector2> { pa, a1 }; if (!Approach_(l, a1, V(da), w0, new(1, 0), false)) return null; l.Add(w0); l.Add(new(cx - 122, cy)); l.Add(new(cx + 122, cy)); l.Add(e0); var r = new List<Vector2> { pb, b1 }; if (!Approach_(r, b1, -V(db), e0, new(-1, 0), true)) return null; r.Reverse(); l.AddRange(r); var p = new Spur { From = a, To = b }; Bend(l, p); if (!Ease(p, cx, cy)) return null; Measure(p); p.Len = p.S[^1]; var bd = float.MaxValue; for (var s = 0f; s < p.Len; s += 1) { var d = Vector2.Distance(SpurFlat(p, s), new(cx, cy)); if (d < bd) { bd = d; p.Halt = s + Pulled; } } Level(p, cx, cy); return p;
    }
    const float Off_ = 92;
    /// <summary>Adds the way from one point to another. Where it would have to turn sharply at either end it goes round in a half circle instead.</summary>
    bool Approach_(List<Vector2> l, Vector2 a, Vector2 ahead, Vector2 b, Vector2 into, bool _)
    {
        var o = b - a; var tail = new List<Vector2>(); if (Vector2.Dot(Vector2.Normalize(o), ahead) < -0.2f) { var side = new Vector2(-ahead.Y, ahead.X); if (Vector2.Dot(side, o) < 0) side = -side; foreach (var (u, v) in Half) l.Add(a + ahead * (u * Loop) + side * (v * Loop)); a = l[^1]; }
        o = b - a; if (o.Length() > 1 && Vector2.Dot(Vector2.Normalize(o), into) < -0.2f) { var side = new Vector2(-into.Y, into.X); if (Vector2.Dot(side, -o) < 0) side = -side; for (var k = Half.Length - 1; k >= 0; k--) tail.Add(b - into * (Half[k].u * Loop) + side * (Half[k].v * Loop)); b = tail[0]; }
        if (Track(a, b) is not { } way) return false; foreach (var q in l.Skip(2).Concat(tail)) if (ShoreOff(q.X, q.Y) < -40 || BuildingAt(q.X, q.Y, 9) != null || !InMap((int)q.X, (int)q.Y)) return false; l.AddRange(way); l.AddRange(tail); return true;
    }
    const float Loop = 95; static readonly (float u, float v)[] Half = [(0.55f, 0.08f), (0.97f, 0.62f), (0.97f, 1.38f), (0.55f, 1.92f), (0, 2)];
    static Vector2 SpurFlat(Spur p, float s) { var i = Array.BinarySearch(p.S, s); if (i < 0) i = ~i - 1; i = Math.Clamp(i, 0, p.S.Length - 2); return Vector2.Lerp(new(p.X[i], p.Y[i]), new(p.X[i + 1], p.Y[i + 1]), (s - p.S[i]) / MathF.Max(0.01f, p.S[i + 1] - p.S[i])); }

    /// <summary>The cheapest way over the country in squares of twenty metres, drawn straight wherever that costs hardly more.</summary>
    List<Vector2> Track(Vector2 a, Vector2 b)
    {
        const float C = Cell_; var pad = 260 + Vector2.Distance(a, b) * 0.2f; float x0 = MathF.Max(40, MathF.Min(a.X, b.X) - pad), y0 = MathF.Max(40, MathF.Min(a.Y, b.Y) - pad), x1 = MathF.Min(S - 40, MathF.Max(a.X, b.X) + pad), y1 = MathF.Min(S - 40, MathF.Max(a.Y, b.Y) + pad); int w = (int)((x1 - x0) / C) + 1, h = (int)((y1 - y0) / C) + 1; if (w < 2 || h < 2 || w * h > 120000) return null; var bar = new bool[w * h]; var toll = new float[w * h]; Array.Fill(toll, -1);
        foreach (var q in Buildings) { if (q.Ruined || q.X0 > x1 || q.Y0 > y1 || q.X0 + q.WX < x0 || q.Y0 + q.WY < y0) continue; Block_(q.X0 - 12, q.Y0 - 12, q.WX + 24, q.WY + 24); } foreach (var f in Fields) if (f.Farm >= 0 && f.X0 < x1 && f.Y0 < y1 && f.X0 + f.NX * 2 > x0 && f.Y0 + f.NY * 2 > y0) Block_(f.X0 - 8, f.Y0 - 8, f.NX * 2 + 16, f.NY * 2 + 16); foreach (var q in Plots) if (q.X0 < x1 && q.Y0 < y1 && q.X0 + q.W > x0 && q.Y0 + q.H > y0) Block_(q.X0 - 8, q.Y0 - 8, q.W + 16, q.H + 16); foreach (var q in Pens) if (q.Farm >= 0 && q.X0 < x1 && q.Y0 < y1 && q.X0 + q.W > x0 && q.Y0 + q.H > y0) Block_(q.X0 - 8, q.Y0 - 8, q.W + 16, q.H + 16); foreach (var t in Towns) Block_((int)t.CemX - 18, (int)t.CemY - 18, 36, 36);
        void Block_(int x, int y, int ww, int hh) { for (var j = Math.Max(0, (int)MathF.Ceiling((y - y0) / C)); j < h && y0 + j * C <= y + hh; j++) for (var i = Math.Max(0, (int)MathF.Ceiling((x - x0) / C)); i < w && x0 + i * C <= x + ww; i++) bar[j * w + i] = true; }
        float Toll(int i) { ref var q = ref toll[i]; if (q >= 0) return q; float x = x0 + i % w * C, y = y0 + i / w * C; var r = RailX.Count < 2 ? 1e9f : NearRail(x, y); q = 1 + (ShoreOff(x, y) < 4 ? 3.2f : 0) + (r < 34 ? 5 : 0); foreach (var t in Towns) foreach (var s in t.Streets) if (s.AlongX ? x > s.X0 - 10 && x < s.X0 + s.Len + 10 && MathF.Abs(y - s.Y0) < 22 : y > s.Y0 - 10 && y < s.Y0 + s.Len + 10 && MathF.Abs(x - s.X0) < 22) { q += 3; break; } return q; }
        var lay = new float[w * h]; Array.Fill(lay, float.NaN); float Lay_(int i) { if (float.IsNaN(lay[i])) lay[i] = LayOf(x0 + i % w * C, y0 + i / w * C); return lay[i]; }
        int At_(Vector2 q) => Math.Clamp((int)MathF.Round((q.Y - y0) / C), 0, h - 1) * w + Math.Clamp((int)MathF.Round((q.X - x0) / C), 0, w - 1); int st = At_(a), go = At_(b); bar[st] = bar[go] = false; var g = new float[w * h]; Array.Fill(g, float.MaxValue); var from = new int[w * h]; Array.Fill(from, -1); var shut = new bool[w * h]; var open = new PriorityQueue<int, float>(); g[st] = 0; open.Enqueue(st, 0); var gx = go % w; var gy = go / w;
        while (open.TryDequeue(out var c, out _)) { if (c == go) break; if (shut[c]) continue; shut[c] = true; int cx = c % w, cy = c / w; for (var k = 0; k < 8; k++) { int nx = cx + DX[k], ny = cy + DY[k]; if ((uint)nx >= (uint)w || (uint)ny >= (uint)h) continue; var n = ny * w + nx; if (shut[n] || bar[n]) continue; var step = k >= 4 ? 1.414f : 1; var q = g[c] + step * (Toll(n) + MathF.Max(0, MathF.Abs(Lay_(n) - Lay_(c)) / step - 0.5f) * 1.6f); if (q >= g[n]) continue; g[n] = q; from[n] = c; float ex = Math.Abs(nx - gx), ey = Math.Abs(ny - gy); open.Enqueue(n, q + MathF.Max(ex, ey) + 0.414f * MathF.Min(ex, ey)); } }
        if (from[go] < 0 && go != st) return null; var way = new List<int>(); for (var c = go; c >= 0; c = from[c]) way.Add(c); way.Reverse(); Vector2 P_(int c) => new(x0 + c % w * C, y0 + c / w * C);
        var o = new List<Vector2>(); for (var i = 0; i < way.Count - 1;) { var to = i + 1; for (var j = Math.Min(way.Count - 1, i + 70); j > i + 1; j -= 2) { var p = P_(way[i]); var q = P_(way[j]); var n = (int)(Vector2.Distance(p, q) / 14) + 1; var cost = 0f; var ok = true; var last = way[i]; for (var k = 1; k <= n && ok; k++) { var c = At_(Vector2.Lerp(p, q, (float)k / n)); ok = !bar[c]; cost += (Toll(c) + MathF.Max(0, MathF.Abs(Lay_(c) - Lay_(last)) - 0.5f) * 1.6f) * 14 / C; last = c; } if (ok && cost <= (g[way[j]] - g[way[i]]) * 1.12f + 0.6f) { to = j; break; } } i = to; if (i < way.Count - 1) o.Add(P_(way[i])); }
        return o;
    }
    /// <summary>Rounds every corner off as widely as there is room for.</summary>
    static void Bend(List<Vector2> l, Spur p)
    {
        for (var i = l.Count - 2; i > 0; i--) if (Vector2.Distance(l[i], l[i - 1]) < 6) l.RemoveAt(i); void Put(Vector2 q) { if (p.X.Count > 0 && Vector2.Distance(q, new(p.X[^1], p.Y[^1])) < 0.6f) return; p.X.Add(q.X); p.Y.Add(q.Y); p.H.Add(0); } void Run(Vector2 q) { if (p.X.Count == 0) { Put(q); return; } var a = new Vector2(p.X[^1], p.Y[^1]); var n = (int)MathF.Ceiling(Vector2.Distance(a, q) / 9); for (var k = 1; k <= n; k++) Put(Vector2.Lerp(a, q, (float)k / n)); }
        Run(l[0]); for (var i = 1; i < l.Count - 1; i++)
        {
            var u = l[i - 1] - l[i]; var v = l[i + 1] - l[i]; float lu = u.Length(), lv = v.Length(); u /= lu; v /= lv; var turn = MathF.PI - MathF.Acos(Math.Clamp(Vector2.Dot(u, v), -1, 1)); if (turn < 0.03f) { Run(l[i]); continue; } var cut = MathF.Min(MathF.Min(lu * (i == 1 ? 0.9f : 0.49f), lv * (i == l.Count - 2 ? 0.9f : 0.49f)), 170 * MathF.Tan(turn / 2)); var s = l[i] + u * cut; var e = l[i] + v * cut; Run(s); var n = Math.Max(2, (int)(cut * 2 / 6)); /* a parabola between the two: gentle where it begins and ends, as a railroad curve should be */ for (var k = 1; k <= n; k++) { var t = (float)k / n; Put((1 - t) * (1 - t) * s + 2 * t * (1 - t) * l[i] + t * t * e); }
        }
        Run(l[^1]);
    }
    /// <summary>Draws every bend out like a bent lath until an engine can take it, without touching the ends or the platform. False if that runs into a house.</summary>
    bool Ease(Spur p, float cx, float cy)
    {
        // points at even distances, so that a bend can be judged by the angle from one to the next
        var from = new List<Vector2>(); for (var i = 0; i < p.X.Count; i++) from.Add(new(p.X[i], p.Y[i])); var q = new List<Vector2> { from[0] }; const float Step = 8; var left = Step; for (var i = 0; i + 1 < from.Count; i++) { var l = Vector2.Distance(from[i], from[i + 1]); var at = 0f; while (l - at >= left) { at += left; q.Add(Vector2.Lerp(from[i], from[i + 1], at / l)); left = Step; } left -= l - at; } if (Vector2.Distance(q[^1], from[^1]) < 3) q[^1] = from[^1]; else q.Add(from[^1]);
        var n = q.Count; var o = q.ToArray(); var held = new bool[n]; for (var i = 0; i < n; i++) held[i] = i < 3 || i >= n - 3 || MathF.Abs(o[i].Y - cy) < 0.05f && MathF.Abs(o[i].X - cx) < 126; var on = new bool[n];
        for (var pass = 0; pass < 260; pass++)
        {
            var sharp = false; Array.Clear(on); var w = 5 + pass / 9; for (var i = 1; i < n - 1; i++) { var a = o[i] - o[i - 1]; var b = o[i + 1] - o[i]; var turn = MathF.Abs(MathF.Atan2(a.X * b.Y - a.Y * b.X, Vector2.Dot(a, b))); if (turn < (a.Length() + b.Length()) * 0.5f / 55) continue; sharp = true; for (var k = Math.Max(0, i - w); k <= Math.Min(n - 1, i + w); k++) on[k] = true; } if (!sharp) break;
            for (var go = 0; go < 10; go++) for (var i = 2; i < n - 2; i++) if (on[i] && !held[i]) o[i] = ((o[i - 1] + o[i + 1]) * 4 - o[i - 2] - o[i + 2]) / 6;
        }
        p.X.Clear(); p.Y.Clear(); p.H.Clear(); foreach (var v in o) { p.X.Add(v.X); p.Y.Add(v.Y); p.H.Add(0); } for (var i = 2; i < n - 2; i++) if (!InMap((int)o[i].X, (int)o[i].Y) || BuildingAt(o[i].X, o[i].Y, 5) != null) return false; return true;
    }
    /// <summary>How high the bed lies: as the land does, but never steeper than an engine can pull, dead level along the platform, and well above any water.</summary>
    void Level(Spur p, float cx, float cy)
    {
        var n = p.X.Count; var raw = new float[n]; for (var i = 0; i < n; i++) raw[i] = MathF.Max(LayOf(p.X[i], p.Y[i]), ShoreOff(p.X[i], p.Y[i]) < 5 ? WaterZ + 2.1f : -1e9f); var h = new float[n]; for (var i = 0; i < n; i++) { float s = 0, w = 0; for (var j = Math.Max(0, i - 5); j <= Math.Min(n - 1, i + 5); j++) { var k = 6 - Math.Abs(i - j); s += raw[j] * k; w += k; } h[i] = s / w; }
        var held = new List<(float s, float z)> { (0, Bedding(p.From)), (p.Len, Bedding(p.To)) }; var mean = 0f; var m = 0; for (var i = 0; i < n; i++) if (MathF.Abs(p.S[i] - p.Halt + Pulled) < SideHalf + SideEase + 8) { mean += h[i]; m++; } mean /= Math.Max(1, m); var from = p.Halt - Pulled - SideHalf - SideEase; var till = p.Halt - Pulled + SideHalf + SideEase; mean = Math.Clamp(mean, MathF.Max(held[0].z - from * RailGrade_, held[1].z - (p.Len - till) * RailGrade_), MathF.Min(held[0].z + from * RailGrade_, held[1].z + (p.Len - till) * RailGrade_)); held.Add((from, mean)); held.Add((till, mean));
        for (var i = 0; i < n; i++) { var s = p.S[i]; if (s >= from && s <= till) { h[i] = mean; continue; } foreach (var (hs, z) in held) { var most = MathF.Abs(s - hs) * RailGrade_; h[i] = Math.Clamp(h[i], z - most, z + most); } } h[0] = held[0].z; h[n - 1] = held[1].z; for (var i = 1; i < n; i++) if (p.S[i] < from || p.S[i] > till) { var most = (p.S[i] - p.S[i - 1]) * RailGrade_ * 1.2f; h[i] = Math.Clamp(h[i], h[i - 1] - most, h[i - 1] + most); } for (var i = n - 2; i >= 0; i--) if (p.S[i] < from || p.S[i] > till) { var most = (p.S[i + 1] - p.S[i]) * RailGrade_ * 1.2f; h[i] = Math.Clamp(h[i], h[i + 1] - most, h[i + 1] + most); } for (var i = 0; i < n; i++) p.H[i] = h[i];
        float Bedding(float s) { if (RailH.Count > 1) return RailTop(s); var q = RailAt(s).p; return LayOf(q.X, q.Y); }
    }

    // ------------------------------------------------------------------ building it

    /// <summary>Orders the railroad for a town out of its chest: the depot like any public building, and the line from the company.</summary>
    public string OrderRail(Town t, (Spur, (int x, int y), long, string)? plan = null, Person by = null)
    {
        if (!HallStands(t)) return HallOf(t) == null ? "The town hall comes first. The company only deals with a proper town." : "Wait until the town hall is finished."; var (p, d, cost, no) = plan ?? PlanRail(t); if (no != null) return no; if (plan != null && (Spurs.Exists(q => q.Town == t.Id) || !AreaFree(d.x - 1, d.y - 1, Specs.Of(BKind.Station).W + 2, Specs.Of(BKind.Station).D + 2, true))) return "Something has been built there meanwhile."; if (t.Treasury < cost) return $"It costs {Goods.Money(cost)}, and the chest holds {Goods.Money(t.Treasury)}."; t.Treasury -= cost; var house = EstimateCost(BKind.Station, t.Id) * 11 / 10;
        var b = PlaceBuilding(BKind.Station, d.x, d.y, 2, t.Id); b.Owner = -1; MakeBiz(b, $"{t.Name} Depot", -2, 0); StartProject(b, -1, house, "civic"); p.Id = Spurs.Count; p.Depot = b.Id; p.Fund = cost - house; p.Begun = Day; Spurs.Add(p); Measure(p); if (by == null) Me.Built++;
        Happen(Ev.Built, p.Len > 0 ? $"The railroad is to run past {t.Name}. {t.Name} pays for {p.Len / 1609:0.0} miles of new line, and the company sends a gang on the next train." : $"{t.Name} is to have a depot of its own on the railroad.", 0.7f, b.Center.X, b.Center.Y, You, place: b.Id, town: t.Id); return null;
    }
    /// <summary>The line a town is waiting for, if it has ordered one.</summary>
    public Spur SpurOf(Town t) => Spurs.Find(p => p.Town == t.Id);

    /// <summary>Where a train on its way has to stop for a gang to get off or for ties and rails to be thrown down, or nothing.</summary>
    Spur Wanting(Train t, out float at)
    {
        at = 0; Spur best = null; foreach (var p in Spurs) { if (p.Open || p.Finished || t.Spur == p.Id) continue; var left = (int)MathF.Ceiling((p.Goal - p.Laid) / 6); if (p.Gang.Count >= Crewed(p) && p.Stock[(int)G.Plank] >= Math.Min(left, 40) * TiesPer6 && p.Stock[(int)G.Iron] >= Math.Min(left, 40) * RailsPer6 && Meals(p.Stock) > p.Gang.Count * 2) continue; var s = p.From + 24 * t.Dir; if ((s - t.S) * t.Dir < 0.2f) continue; if (best == null || (s - at) * t.Dir < 0) { best = p; at = s; } } return best;
    }
    static int Crewed(Spur p) => Math.Clamp((int)(p.Goal / 190), 4, 12);
    void SetOff(Train t, Spur p)
    {
        t.Spur = p.Id; t.Hold = Time + 22; t.Speed = 0; if (T(p.Town) is not { } town) return; var at = RailAt(p.From).p; for (var i = p.Gang.Count - 1; i >= 0; i--) if (P(p.Gang[i]) is not { Alive: true } w || w.Navvy != p.Id) p.Gang.RemoveAt(i); var n = Crewed(p) - p.Gang.Count; var fresh = p.Gang.Count == 0;
        for (var i = 0; i < n; i++) { var w = MakePerson(town.Id, R.I(18, 44), false, Trade.Laborer, R.F(0.3f, 0.6f)); w.Female = false; w.Money = 300 + R.I(900); Ledger.MoneyIn += w.Money; w.Navvy = p.Id; w.MovedInDay = Day; w.Food = 0.9f; w.Rest = 0.8f; w.Backstory = "Came out West laying track, a mile at a time."; int x = (int)(at.X + R.F(-8, 8)), y = (int)(at.Y + (R.Chance(0.5f) ? 1 : -1) * R.F(4, 9)); NearestOpen(ref x, ref y, 8); w.X = w.LastX = x + 0.5f; w.Y = w.LastY = y + 0.5f; ImportGood(w.Inv, G.Bread, 3); Deck(w, true); p.Gang.Add(w.Id); }
        void Bring(G g, int most) { var each = Goods.Of(g).Price * 11 / 10; var k = (int)Math.Min(most, p.Fund / Math.Max(1, each)); if (k <= 0) return; ImportGood(p.Stock, g, k); p.Fund -= k * each; p.Spent += k * each; Ledger.MoneyOut += k * each; } var six = Math.Min((int)MathF.Ceiling((p.Goal - p.Laid) / 6), 230); Bring(G.Iron, six * RailsPer6 - p.Stock[(int)G.Iron]); Bring(G.Plank, six * TiesPer6 - p.Stock[(int)G.Plank]); Bring(G.Canned, Math.Max(0, p.Gang.Count * 12 - Meals(p.Stock)));
        Emit(Fxk.Whistle, at.X, at.Y); if (fresh) Happen(Ev.Built, $"A gang of {p.Gang.Count} got off the train out in the country to lay the railroad to {town.Name}.", 0.5f, at.X, at.Y, -1, town: town.Id);
    }

    /// <summary>A day in a railroad gang: eat out of the cans the company sends, lay track while it is light, sleep beside it.</summary>
    bool NavvyThink(Person p)
    {
        if ((uint)p.Navvy >= (uint)Spurs.Count || Spurs[p.Navvy] is not { } sp || sp.Finished || p.Job >= 0) { p.Navvy = -1; return false; } var head = Railhead(sp, sp.Laid).p; var d = Vector2.Distance(head, p.Pos); var h = Hour; if (p.Food < 0.45f) { if (Meal(p.Inv) == G.Count && d < 60) for (var k = 0; k < 3; k++) if (Meal(sp.Stock) is var g && g != G.Count) Move(sp.Stock, p.Inv, g, 1); if (Meal(p.Inv) != G.Count) { Do(p, "eating beside the track", new PlanStep(Step.Eat)); return true; } if (d > 60 && Meals(sp.Stock) > 0) { Do(p, "going back to the railhead to eat", Go(head + new Vector2(R.F(-4, 4), R.F(3, 6)))); return true; } if (p.Food < 0.25f) return false; }
        if (p.Rest < 0.15f || (h >= 20.5f || h < 5) && p.Rest < 0.9f) { Do(p, "sleeping beside the track", Go(head + new Vector2(R.F(-9, 9), (p.Id % 2 * 2 - 1) * R.F(5, 9))), new PlanStep(Step.Sleep) { Until = Time + 500 }); return true; }
        if (h is >= 5.5f and < 19.5f && Sky.Storm < 0.5f && Supplied(sp)) { Do(p, "laying track", Go(head + new Vector2(R.F(-3, 3), R.F(-2, 2))), new PlanStep(Step.Track) { A = sp.Id, Until = Time + 260 }); return true; }
        Do(p, Supplied(sp) ? "resting beside the track" : "waiting for the train with the rails", Go(head + new Vector2(R.F(-10, 10), (p.Id % 2 * 2 - 1) * R.F(4, 8))), Wait(R.F(40, 90), R.Chance(0.6f) ? Pose.Sit : Pose.Stand)); return true;
    }
    static bool Supplied(Spur p) => (int)p.Laid % 6 != 0 || p.Stock[(int)G.Plank] >= TiesPer6 && p.Stock[(int)G.Iron] >= RailsPer6;
    int TrackStep(Person p, PlanStep s)
    {
        if ((uint)s.A >= (uint)Spurs.Count || Spurs[s.A] is not { } sp || sp.Finished || Time > s.Until || p.Food < 0.12f) return 1; var (at, dir, _) = Railhead(sp, sp.Laid); if (Vector2.Distance(p.Pos, at) > 9) { p.Plan.Insert(0, Go(at + new Vector2(R.F(-3, 3), R.F(-3, 3)))); p.Path = null; return 0; }
        p.Pose = p.Id % 3 == 0 ? Pose.Dig : p.Id % 3 == 1 ? Pose.Hammer : (int)(Time / 6 + p.Id) % 2 == 0 ? Pose.Carry : Pose.Hammer; p.Dir = MathF.Atan2(at.Y - p.Y, at.X - p.X); if (p.Pose == Pose.Hammer && Due(16, p.Id * 5)) Emit(Fxk.Hammer, p.X, p.Y, p.Dir); s.C++; if (s.C >= 100) { /* ten minutes' pay */ s.C = 0; var pay = Math.Min(sp.Fund, (long)MathF.Round(HandRate * 10 * Dt * 10)); sp.Fund -= pay; sp.Spent += pay; p.Money += pay; }
        sp.Sweat += Dt; var need = TrackWork * (sp.Laid < sp.Len ? Toil(at.X, at.Y, SpurAt(sp, sp.Laid).z) : 1); if (sp.Sweat < need) return 0; if (!Supplied(sp)) return 1; sp.Sweat -= need; if ((int)sp.Laid % 6 == 0) { Use(sp.Stock, G.Plank, TiesPer6); Use(sp.Stock, G.Iron, RailsPer6); } var was = sp.Laid; sp.Laid = MathF.Min(sp.Goal, MathF.Floor(sp.Laid) + 1); if (sp.Laid <= sp.Len) { if ((int)was / 8 != (int)sp.Laid / 8 || sp.Laid >= sp.Len) Bank_(sp, (int)was / 8 * 8, sp.Laid); } Rails_(sp, was, sp.Laid); return 0;
    }
    /// <summary>Digs and fills one stretch of the bed, each spot of ground once.</summary>
    void Bank_(Spur p, float a, float b)
    {
        var (qa, _, _) = SpurAt(p, a); var (qb, _, _) = SpurAt(p, b); int x0 = Math.Max(1, (int)(MathF.Min(qa.X, qb.X) - 22)), x1 = Math.Min(S - 2, (int)(MathF.Max(qa.X, qb.X) + 22)), y0 = Math.Max(1, (int)(MathF.Min(qa.Y, qb.Y) - 22)), y1 = Math.Min(S - 2, (int)(MathF.Max(qa.Y, qb.Y) + 22)); var i0 = Math.Max(0, Array.FindLastIndex(p.S, s => s <= a - 26)); var i1 = Array.FindIndex(p.S, s => s >= b + 26); if (i1 < 0) i1 = p.S.Length - 1;
        for (var y = y0; y <= y1; y++) for (var x = x0; x <= x1; x++)
        {
            var q = new Vector2(x, y); var best = 1e9f; var s = 0f; var z = 0f; for (var i = i0; i < i1; i++) { var d = Off(q, new(p.X[i], p.Y[i]), new(p.X[i + 1], p.Y[i + 1]), out var t); if (d < best) { best = d; s = Mx.Lerp(p.S[i], p.S[i + 1], t); z = Mx.Lerp(p.H[i], p.H[i + 1], t); } } if (best > 22 || s < a || s >= b && b < p.Len) continue; var c = Idx(x, y); if (WaterD[c] > 0 || (Block[c] & (byte)(Blk.Wall | Blk.Fence)) != 0 || (Soil)Ground[c] == Soil.Tilled || best > 6 && BuildingAt(x, y, 4) != null) continue;
            var was = H[c]; var now = Mx.Lerp(z, was, Mx.Smooth(5, 22, best)); if (MathF.Abs(now - was) < 0.01f) continue; if (now <= WaterZ + 0.05f) now = WaterZ + 0.05f; H[c] = now; if (best < 9) Block[c] &= (byte)~Blk.Steep; Touch(x, y);
        }
    }
    /// <summary>Clears the trees and puts ties and rails down between two points of the line.</summary>
    void Rails_(Spur p, float a, float b)
    {
        for (var s = a; s <= b; s += 0.4f) { var (q, d, _) = s < p.Len ? SpurAt(p, s) : Railhead(p, s); foreach (var t in TreesNear(q.X, q.Y, 5).ToList()) Remove(t); var n = new Vector2(-MathF.Sin(d), MathF.Cos(d)); for (var k = -1.4f; k <= 1.4f; k += 0.5f) { var o = q + n * k; int x = (int)o.X, y = (int)o.Y; if (!InMap(x, y)) continue; var c = Idx(x, y); if ((Block[c] & (byte)Blk.Wall) != 0) continue; Paving[c] = (byte)Pave.Rail; Block[c] = (byte)(WaterD[c] > 0 ? Blk.Water : Blk.None); Wear[c] = 0; Touch(x, y); } }
    }

    // ------------------------------------------------------------------ opening it

    /// <summary>When the track is down and the depot stands, and no train is on that part of the line, the trains are sent the new way.</summary>
    void RailWorks()
    {
        foreach (var p in Spurs) { if (p.Open || !p.Finished || B(p.Depot) is not { Done: true, Ruined: false } b) continue; var busy = false; for (var i = 0; i < TrainN; i++) { var t = TrainNo(i); if (t.State != 0 && MathF.Max(t.S, t.S - t.Dir * TrainLong) > p.From - 160 && MathF.Min(t.S, t.S - t.Dir * TrainLong) < p.To + 160) busy = true; } if (busy) continue; Splice(p, b); return; }
    }
    void Splice(Spur p, Building depot)
    { using var served = As(T(p.Town)?.Founder ?? -1);
        var town = T(p.Town); var next = new (int a, int stop)[TrainN]; for (var i = 0; i < TrainN; i++) { var t = TrainNo(i); next[i] = (t.State, t.State == 0 ? -1 : At(t, t.StopI)); } var rides = _seats.Select(s => s.TrainStop >= 0 ? StopB[s.TrainStop] : -1).ToArray(); var halts = next.Select(q => q.a == 2 ? StopB[q.stop] : -1).ToArray(); var more = 0f; if (p.S == null) Measure(p);
        if (p.X.Count > 1)
        {
            // the old rails in between are taken up, and what is left is a track people can walk
            for (var s = p.From + 7; s < p.To - 7; s += 0.4f) { var (q, d) = RailAt(s); if (Peek(Math.Clamp((int)q.X, 0, S - 1) >> 6, Math.Clamp((int)q.Y, 0, S - 1) >> 6) == null) { s += 20; continue; } var n = new Vector2(-MathF.Sin(d), MathF.Cos(d)); for (var k = -1.6f; k <= 1.6f; k += 0.5f) { var o = q + n * k; int x = (int)o.X, y = (int)o.Y; if (!InMap(x, y)) continue; var c = Idx(x, y); if (Paving[c] != (byte)Pave.Rail) continue; Paving[c] = 0; if (WaterD[c] == 0) { Wear[c] = 150; Block[c] = 0; } Touch(x, y); } }
            int i0 = Array.BinarySearch(_rs, p.From - 5), i1 = Array.BinarySearch(_rs, p.To + 5); i0 = i0 < 0 ? ~i0 : i0; i1 = i1 < 0 ? ~i1 : i1 + 1; /* keep all before the first and from the second on */ var high = RailH.Count > 1; RailX.RemoveRange(i0, i1 - i0); RailY.RemoveRange(i0, i1 - i0); RailX.InsertRange(i0, p.X); RailY.InsertRange(i0, p.Y); if (high) { RailH.RemoveRange(i0, i1 - i0); RailH.InsertRange(i0, p.H); } more = p.Len - (p.To - p.From); IndexRail(); for (var i = 0; i < p.S.Length; i += 3) Rails_(p, p.S[i], p.S[i]); /* the joints with the old line */ Rails_(p, 0, 8); Rails_(p, p.Len - 8, p.Len - 0.1f);
        }
        for (var i = 0; i < StopS.Count; i++) if (StopS[i] > p.To) StopS[i] += more; foreach (var q in Spurs) if (q != p && !q.Open && q.From > p.To) { q.From += more; q.To += more; } var at = p.From + p.Halt; var k0 = StopS.FindIndex(s => s > at); if (k0 < 0) k0 = StopS.Count; StopS.Insert(k0, at); StopB.Insert(k0, depot.Id);
        for (var i = 0; i < TrainN; i++) { var t = TrainNo(i); if (t.S > p.To) t.S += more; if (t.State == 0) continue; if (halts[i] >= 0) { t.StopI = At(t, StopB.IndexOf(halts[i])); continue; } var n = 0; while (n < StopS.Count && (HaltS(t, n) - t.S) * t.Dir < 0.3f) n++; t.StopI = n; } for (var i = 0; i < rides.Length; i++) if (rides[i] >= 0) _seats[i].TrainStop = StopB.IndexOf(rides[i]);
        if (!Elder) { Rails_(p, p.Len, p.Goal); } p.Open = true; RailMark++; foreach (var id in p.Gang) if (P(id) is { } w) w.Navvy = -1; for (var i = 0; i < Goods.N; i++) if (p.Stock[i] > 0) Move(p.Stock, depot.Stock, (G)i, p.Stock[i]); if (town != null) town.Treasury += p.Fund; else Ledger.MoneyOut += p.Fund; p.Fund = 0; ForgetGround();
        Happen(Ev.Opened, $"The last spike is in. From today the train stops at {town?.Name}.", 0.9f, depot.Center.X, depot.Center.Y, You, place: depot.Id, town: p.Town); foreach (var turn in Everyone()) Toast($"The railroad to {town?.Name} is open. The next train will stop there.");
    }
    /// <summary>For the tests: puts so many metres down at once, with material from outside.</summary>
    public void LayForTest(Spur p, float metres) { var till = MathF.Min(p.Goal, p.Laid + metres); while (p.Laid < till) { var was = p.Laid; p.Laid = MathF.Min(p.Goal, MathF.Floor(p.Laid) + 1); if (p.Laid <= p.Len && ((int)was / 8 != (int)p.Laid / 8 || p.Laid >= p.Len)) Bank_(p, (int)was / 8 * 8, p.Laid); Rails_(p, was, p.Laid); } }
}
