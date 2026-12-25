using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>About a hundred metres of river or lake shore: the fish that live there and the gold that has washed down to it. Only written down once somebody has cast a line or dipped a pan in it.</summary>
public sealed class Pool
{
    public int Key; public double Seen;
    /// <summary>How many fish there are, and how many it can feed.</summary>
    public float Fish, Room;
    /// <summary>Pinches of dust still in the gravel, and how rich nature made it, from 0 to 1.</summary>
    public float Gold, Rich;
}
/// <summary>A place where gold has been found, and people know of it.</summary>
public sealed class Rush { public float X, Y; public int Day, Town, Came; public string Where; }
/// <summary>A line in the water. It is not saved.</summary>
public sealed class Line { public Vector2 At; public double Until; public bool Bite; public string Kind; public float Lb; public int Caught, Pans; public double Cast; }

public sealed partial class Seat { [JsonIgnore] public Line Line; }

/// <summary>What the water gives: fish that can run out and come back, and gold below the rock it comes from.</summary>
public sealed partial class World
{
    public List<Pool> Waters = new(); public List<Rush> Rushes = new(); [JsonIgnore] Dictionary<int, Pool> _pools; [JsonIgnore] List<Vector2> _lodes; [JsonIgnore] readonly Dictionary<int, Vector2?> _holes = new(); [JsonIgnore] int _holesDay = -1;
    const float PoolSize = 96, Richest = 900; const float BiteTime = 2.4f;

    // ------------------------------------------------------------------ the water itself

    /// <summary>Metres to the shore: more than nothing on dry land, less in the water.</summary>
    float ShoreD(float x, float y) => Chart != null ? Chart.ShoreAt(x, y).D : MathF.Abs(x - RiverX(y)) - RiverW(y);
    Vector2 Inward(Vector2 p) { var g = new Vector2(ShoreD(p.X + 1, p.Y) - ShoreD(p.X - 1, p.Y), ShoreD(p.X, p.Y + 1) - ShoreD(p.X, p.Y - 1)); return g.LengthSquared() < 1e-5f ? default : -Vector2.Normalize(g); }
    /// <summary>A place on dry land beside the water, and the water in front of it.</summary>
    public (Vector2 bank, Vector2 water)? Waterside(Vector2 at, float most)
    {
        if (Brink(at, most) is not { } b) return null; var d = Inward(b); if (d == default) return null; var w = b + d * 1.2f; for (var k = 0; k < 6 && ShoreD(w.X, w.Y) > -0.5f; k++) w += d * 0.5f; if (ShoreD(w.X, w.Y) > -0.3f || !InMap((int)w.X, (int)w.Y)) return null; return (b, w + d * Math.Clamp(Breadth(w) * 0.4f, 0.3f, 2.6f));
    }
    /// <summary>How far the middle of the water is from its shore here, sixteen metres at the most.</summary>
    float Breadth(Vector2 w) { var best = 0f; var d = Inward(w); for (var k = 0; k < 9; k++) { best = MathF.Max(best, -ShoreD(w.X, w.Y)); if (d == default) break; w += d * 2; var n = Inward(w); if (Vector2.Dot(n, d) < 0) break; d = n; } return MathF.Min(16, best); }

    public Pool PoolAt(Vector2 water)
    {
        if (_pools == null) { _pools = new(); foreach (var q in Waters) _pools[q.Key] = q; } var key = (int)(water.Y / PoolSize) << 12 | (int)(water.X / PoolSize);
        if (!_pools.TryGetValue(key, out var p)) { var room = 9 + 5.2f * Breadth(water); var rich = Vein(key); p = new Pool { Key = key, Seen = Time, Room = room, Fish = room * (0.7f + 0.3f * Mx.Hash01(key, Seed, 71)), Rich = rich, Gold = MathF.Round(Richest * rich * (0.6f + 0.4f * Mx.Hash01(key, Seed, 72))) }; Waters.Add(p); _pools[key] = p; }
        // what is left has young, and a few come in from up and down the river
        var days = (float)((Time - p.Seen) / 1440); if (days > 0.02f) { p.Seen = Time; for (var left = days; left > 0; left -= 1) { var t = MathF.Min(1, left); p.Fish = MathF.Min(p.Room, p.Fish + t * (0.20f * p.Fish * (1 - p.Fish / p.Room) + p.Room * 0.008f)); if (p.Fish >= p.Room * 0.999f) break; } } return p;
    }

    // ------------------------------------------------------------------ gold

    /// <summary>The best gravel in a stretch. It has to come out the same whoever gets there first, and wherever they stand.</summary>
    float Vein(int key) { var c = new Vector2((key & 0xFFF) + 0.5f, (key >> 12) + 0.5f) * PoolSize; var best = GoldBelow(c); foreach (var (x, y) in new[] { (-24, -24), (24, -24), (-24, 24), (24, 24) }) best = MathF.Max(best, GoldBelow(c + new Vector2(x, y))); return best; }

    /// <summary>Where there is gold in the rock: under every gold mine, and in a few places in the mountains that nobody has found.</summary>
    public List<Vector2> Lodes()
    {
        if (_lodes != null) return _lodes; _lodes = new(); foreach (var b in Buildings) if (b.Kind == BKind.GoldMine) _lodes.Add(b.Center); if (Chart == null) return _lodes; const float cell = 900; var n = (int)(S / cell);
        for (var j = 0; j <= n; j++) for (var i = 0; i <= n; i++) { if (Mx.Hash01(i, j, Seed + 900) > 0.2f) continue; var p = new Vector2((i + Mx.Hash01(i, j, Seed + 901)) * cell, (j + Mx.Hash01(i, j, Seed + 902)) * cell); if (p.X < S && p.Y < S && Chart.Mount(p.X, p.Y) > 0.45f) _lodes.Add(p); } return _lodes;
    }
    /// <summary>How much gold has come down to here, from 0 to 1. One has to go up the river from this place and see what rock it runs past.</summary>
    public float GoldBelow(Vector2 w)
    {
        const float Far = 5200, Side = 520; var near = Lodes().FindAll(l => Vector2.DistanceSquared(l, w) < (Far + Side) * (Far + Side)); if (near.Count == 0) return 0; var best = new float[near.Count];
        void Pass(Vector2 p, float gone) { for (var i = 0; i < near.Count; i++) { var d = Vector2.Distance(near[i], p); if (d < Side) best[i] = MathF.Max(best[i], MathF.Exp(-gone / 1500) * (1 - d / Side * 0.8f)); } }
        if (Chart == null) { for (var s = 0f; s < Far && w.Y - s > 0; s += 40) Pass(new(RiverX(w.Y - s), w.Y - s), s); }
        else
        {
            if (Chart.ShoreAt(w.X, w.Y).Lake) return 0; (Vector2 p, float w)[] river = null; var at = 0; var bd = 45f * 45; foreach (var r in Chart.Rivers) for (var i = 0; i < r.Length; i++) { var d = Vector2.DistanceSquared(r[i].p, w); if (d < bd) { bd = d; river = r; at = i; } } if (river == null) return 0;
            // a river is drawn from its mouth to its spring, so up the river is up the list
            var gone = 0f; Pass(river[at].p, 0); for (var i = at + 1; i < river.Length && gone < Far; i++) { gone += Vector2.Distance(river[i].p, river[i - 1].p); Pass(river[i].p, gone); }
        }
        return Math.Clamp(best.Sum(), 0, 1) is var v && v < 0.03f ? 0 : v;
    }
    /// <summary>A pan of gravel, washed out. Tells how many pinches of dust were in it.</summary>
    int Wash(Person p, Pool w)
    {
        var hope = 3.0f * w.Rich * MathF.Sqrt(Mx.Sat(w.Gold / MathF.Max(1, Richest * w.Rich * 0.8f))) * (0.75f + 0.5f * p.Skill[(int)Trade.Miner]); var n = (int)hope; if (R.Chance(hope - n)) n++; if (n > 0 && R.Chance(0.03f)) n += 4 + R.I(6); /* now and then a nugget */ n = (int)MathF.Min(n, w.Gold); w.Gold -= n; if (n > 0) Make(p.Inv, G.GoldDust, n); if (p.Skill[(int)Trade.Miner] < 0.5f) p.Skill[(int)Trade.Miner] += 0.0015f; return n;
    }
    /// <summary>Word gets round when somebody finds gold, and people with nothing better to do come and look for more.</summary>
    void Struck(Person p, Vector2 at)
    {
        if (Rushes.Exists(r => Day - r.Day < 14 && Vector2.DistanceSquared(new(r.X, r.Y), at) < 900 * 900) || NearestTown(at.X, at.Y, out var far) is not { } t || far > 3200) return; var where = $"{Compass(new(t.CX, t.CY), at)} of {t.Name}"; Rushes.Add(new Rush { X = at.X, Y = at.Y, Day = Day, Town = t.Id, Where = where }); if (Rushes.Count > 24) Rushes.RemoveAt(0);
        Happen(Ev.Rich, $"There is gold in the river {where}. {p.Name} brought in a pouch of dust.", 0.75f, at.X, at.Y, p.Id, town: t.Id); Hear(t);
    }
    static string Compass(Vector2 from, Vector2 to) { var a = MathF.Atan2(to.Y - from.Y, to.X - from.X) / MathF.Tau * 8; return ((int)MathF.Round(a + 8) % 8) switch { 0 => "east", 1 => "south-east", 2 => "south", 3 => "south-west", 4 => "west", 5 => "north-west", 6 => "north", _ => "north-east" }; }
    void Hear(Town t) { foreach (var p in People) if (p.Alive && !p.IsPlayer && p.Town == t.Id && p.Job < 0 && p.Adult(Day) && p.In >= 0) p.NextThink = Math.Min(p.NextThink, Time + R.F(20, 200)); }

    // ------------------------------------------------------------------ fish

    /// <summary>The chance of a bite in a minute. Fish feed early and late and when it rains, and a bent pin is no hook.</summary>
    float Bites(Person p, Pool w)
    {
        var h = Hour; var hour = h is > 4.5f and < 8.5f or > 17 and < 21 ? 1.5f : h is > 11 and < 15 ? 0.7f : h is < 4 or > 22 ? 0.6f : 1; return 0.052f * MathF.Pow(Mx.Sat(w.Fish / w.Room), 0.8f) * MathF.Min(1.2f, 0.6f + w.Room / 90) * hour * (Sky.Rain is > 0.05f and < 0.6f ? 1.25f : 1) * (Sky.Temp < 0 ? 0.5f : 1) * (p.Inv[(int)G.Tackle] > 0 ? 1 : 0.4f) * (0.75f + 0.6f * p.Skill[(int)Trade.Hunter]) * (w.Fish < 1 ? 0 : 1);
    }
    (string kind, float lb) Fish(Vector2 at, Pool w)
    {
        var lake = Chart != null && Chart.ShoreAt(at.X, at.Y).Lake; var cold = Chart != null && Chart.Mount(at.X, at.Y) > 0.35f || TempAt(at) < 4; var u = R.F(0, 1); float Big(float lo, float hi) { var k = R.F(0, 1); return lo + (hi - lo) * k * k * k; }
        if (cold) return u < 0.6f ? ("cutthroat trout", Big(0.5f, 6)) : u < 0.85f ? ("mountain whitefish", Big(0.5f, 3)) : ("sucker", Big(0.6f, 4)); if (lake) return u < 0.3f ? ("pike", Big(1.5f, 18)) : u < 0.6f ? ("yellow perch", Big(0.3f, 1.6f)) : u < 0.85f ? ("bass", Big(0.6f, 7)) : ("sunfish", Big(0.2f, 1));
        return u < 0.4f && w.Room > 26 ? ("catfish", Big(1, 34)) : u < 0.7f ? ("bass", Big(0.5f, 6)) : u < 0.88f ? ("sunfish", Big(0.2f, 1)) : ("sucker", Big(0.6f, 4));
    }
    /// <summary>A big one feeds several people.</summary>
    static int Portions(float lb) => Math.Clamp((int)MathF.Round(lb / 2.2f), 1, 8);
    int Land(Person p, Pool w, float lb) { w.Fish = MathF.Max(0, w.Fish - 1); var n = Portions(lb); Make(p.Inv, G.Fish, n); if (p.Skill[(int)Trade.Hunter] < 0.6f) p.Skill[(int)Trade.Hunter] += 0.002f; return n; }

    // ------------------------------------------------------------------ the player

    void WaterOptions(Person p, Action<Act, string, int, float, float> add)
    {
        if (p.In >= 0 || p.Riding >= 0 || p.Driving >= 0 || Waterside(p.Pos, 3.4f) is not { } w) return; add(Act.Angle, p.Inv[(int)G.Tackle] > 0 ? "Fish here" : "Fish here, with a bent pin", 0, w.water.X, w.water.Y); if (p.Inv[(int)G.Pan] > 0) add(Act.Pan, "Pan for gold", 0, w.water.X, w.water.Y);
    }
    string Cast(Person p) { if (Waterside(p.Pos, 3.8f) is not { } w) return "There is no water here."; p.Drawn = false; _s.Line = new Line { At = w.water, Cast = Time }; Begin(Act.Angle, 0, 2e6f, "waiting for a bite"); Emit(Fxk.Splash, w.water.X, w.water.Y, 0.3f); return null; }
    string Dip(Person p) { if (Waterside(p.Pos, 3.8f) is not { } w) return "There is no water here."; if (p.Inv[(int)G.Pan] <= 0) return "You have no pan."; p.Drawn = false; _s.Line = new Line { At = w.water, Cast = Time, Pans = _s.Line?.Pans ?? 0 }; Begin(Act.Pan, 0, 16, "washing gravel"); return null; }
    /// <summary>Down to the edge: an angler keeps the feet dry, and whoever washes gravel has to reach the water.</summary>
    void Edge(Person p, Vector2 water, bool wet) { if (StandHeight(p.X, p.Y, -1, 0) < RiverZ + (wet ? 0.10f : 0.24f) || Vector2.DistanceSquared(p.Pos, water) < 1.4f) return; var q = p.Pos + Vector2.Normalize(water - p.Pos) * 0.9f * Dt; if (Block[Idx(q.X, q.Y)] == 0) { p.X = q.X; p.Y = q.Y; } }
    void AngleStep(Person p)
    {
        if (_s.Line is not { } l) { Busy = null; return; } p.Pose = Pose.Fish; Edge(p, l.At, false); p.Dir = Mx.TurnToward(p.Dir, MathF.Atan2(l.At.Y - p.Y, l.At.X - p.X), Dt * 8); if (l.Bite) { if (Time > l.Until) { l.Bite = false; Toast("Gone. It has eaten what was on the hook."); } return; }
        if (!Due(10, p.Id)) return; var w = PoolAt(l.At); if (w.Fish < w.Room * 0.12f && Time - l.Cast is > 30 and < 31.1) Toast("Not a ripple. This stretch has been fished out."); if (R.Chance(Bites(p, w))) { (l.Kind, l.Lb) = Fish(l.At, w); l.Bite = true; l.Until = Time + BiteTime; Emit(Fxk.Splash, l.At.X, l.At.Y, 0.5f); }
    }
    /// <summary>Pulls when there is something on the line, or takes the line in.</summary>
    string Strike(Person p)
    {
        if (_s.Line is not { } l || Busy != Act.Angle) return null; if (!l.Bite) { Busy = null; _s.Line = null; return null; } l.Bite = false; var w = PoolAt(l.At); Emit(Fxk.Splash, l.At.X, l.At.Y, 0.8f); var good = p.Inv[(int)G.Tackle] > 0;
        if (l.Lb > (good ? 9 : 3) && R.Chance(good ? 0.3f : 0.6f)) { if (good && R.Chance(0.4f)) { Use(p.Inv, G.Tackle, 1); Toast("A heavy one. It took your hook and line with it."); if (p.Inv[(int)G.Tackle] <= 0) { Busy = null; _s.Line = null; } } else Toast("A heavy one, and it got off."); return null; }
        var n = Land(p, w, l.Lb); l.Caught++; Me.Fished++; var lb = l.Lb < 1 ? "small" : $"{l.Lb:0.#}-pound"; var best = l.Lb > Me.BestLb && l.Lb > 1; if (best) { Me.BestLb = l.Lb; Me.BestFish = l.Kind; } Toast($"A {lb} {l.Kind}{(n > 1 ? $", enough for {n} meals" : "")}.{(best && Me.Fished > 3 ? " Your biggest yet." : "")}"); Gesture(p, Gest.Lift, 0.8f); return null;
    }
    void PanStep(Person p)
    {
        if (_s.Line is not { } l || p.Inv[(int)G.Pan] <= 0) { Busy = null; return; } p.Pose = Pose.Pan; Edge(p, l.At, true); p.Dir = Mx.TurnToward(p.Dir, MathF.Atan2(l.At.Y - p.Y, l.At.X - p.X), Dt * 8); if (BusyT < BusyNeed) return; var w = PoolAt(l.At); var n = Wash(p, w); l.Pans++; Me.Panned += n;
        Toast(n > 5 ? $"A nugget! {n} pinches' worth." : n > 0 ? $"{n} {(n == 1 ? "pinch" : "pinches")} of dust.{(l.Pans % 4 == 1 ? w.Rich > 0.6f ? " Rich gravel: the rock it comes from must be close by." : w.Rich > 0.25f ? " Good colour. There is gold rock up the river." : " Only specks. They have come a long way down the river." : "")}" : w.Rich <= 0 ? l.Pans % 3 == 0 ? "Sand, and more sand. There is no gold rock above here." : "Nothing but sand." : w.Gold < 20 ? "This gravel has been washed out." : "Nothing in that one."); if (n >= 4) Struck(p, l.At); Begin(Act.Pan, 0, 16, "washing gravel");
    }

    // ------------------------------------------------------------------ everybody else

    /// <summary>Where the people of a town go down to the water, if it is near enough.</summary>
    public Vector2? Hole(Town t)
    {
        if (_holesDay != Day / 6) { _holes.Clear(); _holesDay = Day / 6; } if (_holes.TryGetValue(t.Id, out var h)) return h; var c = new Vector2(t.CX, t.CY); Vector2? best = null; var bd = 520f; for (var r = 0; r <= 480; r += 120) for (var a = 0; a < (r == 0 ? 1 : 10); a++) { var q = c + new Vector2(MathF.Cos(a * 0.6283f), MathF.Sin(a * 0.6283f)) * r; if (!InMap((int)q.X, (int)q.Y) || Waterside(q, 115) is not { } w) continue; var d = Vector2.Distance(w.bank, c); if (d < bd && Block[Idx(w.bank.X, w.bank.Y)] == 0) { bd = d; best = w.bank; } }
        return _holes[t.Id] = best;
    }
    /// <summary>A stand along the bank with fish in front of it, not on top of somebody else.</summary>
    Vector2? Stand(Vector2 hole, bool gold)
    {
        for (var k = 0; k < 10; k++) { var q = hole + new Vector2(R.F(-1, 1), R.F(-1, 1)) * (gold ? 35 + 24 * k : 60 + 6 * k); if (!InMap((int)q.X, (int)q.Y) || Waterside(q, 60) is not { } w || !InMap((int)w.bank.X, (int)w.bank.Y) || Block[Idx(w.bank.X, w.bank.Y)] != 0 || TownAt(w.bank.X, w.bank.Y) != null && Pavement(w.bank)) continue; var l = PoolAt(w.water); if (gold ? l.Gold < 25 : l.Fish < l.Room * 0.18f) continue; var crowd = false; foreach (var o in PeopleNear(w.bank.X, w.bank.Y, 2.5f)) if (o.Alive && o.In < 0) crowd = true; if (!crowd) return w.bank; } return null;
    }
    bool Pavement(Vector2 p) => (Pave)Paving[Idx(p.X, p.Y)] is Pave.Bridge or Pave.Rail or Pave.Board;

    /// <summary>A walk one takes for a fish: not round by the bridge, not farther than one can come back from before dark, and for a child not out of earshot.</summary>
    bool Stroll(Person p, Vector2 to) { var from = p.In >= 0 ? B(p.In).DoorOut : p.Pos; var far = p.Adult(Day) ? 420f : 230f; return Vector2.Distance(from, to) < far && !Parted(from, to) && (B(p.Home) is not { } home || Vector2.Distance(home.Center, to) < far + 200); }
    /// <summary>With an empty stomach and an empty pocket, there is still the river.</summary>
    bool FishSupper(Person p, Town t)
    {
        if (p.Age(Day) < 9 || Hour is < 5 or > 20.5f || p.Health < 25 || Hole(t) is not { } h || Vector2.Distance(h, p.Pos) > 520 || Stand(h, false) is not { } at || !Stroll(p, at)) return false; Do(p, "fishing for supper", Go(at), new PlanStep(Step.Angle) { Dur = 170, C = 3 }, new PlanStep(Step.Eat)); return true;
    }
    /// <summary>An idle hour by the water, or a chance at some gold that everybody talks about.</summary>
    bool Riverside(Person p, Town t, float h)
    {
        if (p.Age(Day) < 9 || Sky.Rain > 0.6f || Sky.Storm > 0.4f || TempAt(p.Pos) < 1) return false; if (Diggings(p, t, h)) return true; if (h is < 5 or > 19 || B(p.Home)?.Stock[(int)G.Fish] > 3 || !R.Chance(p.Job < 0 ? 0.09f : 0.05f) || (p.Id * 6151L % 100) / 100f > 0.45f || Hole(t) is not { } hole || p.Food < 0.45f || p.Rest < 0.4f || Vector2.Distance(hole, p.Pos) > 520 || Stand(hole, false) is not { } at || !Stroll(p, at)) return false;
        var steps = new List<PlanStep>(); if (p.Inv[(int)G.Tackle] <= 0 && p.Money > 200 && Goodshop(p, t, G.Tackle) is { } s) { steps.Add(In(s.Id, Spot.Customer)); steps.Add(new PlanStep(Step.Buy) { A = s.Id, B = (int)G.Tackle, C = 1 }); } steps.Add(Go(at)); steps.Add(new PlanStep(Step.Angle) { Dur = R.F(70, 190), C = 6 }); if (p.Money < 900 && Find(t.Id, BKind.Store, true) is { } store) { steps.Add(In(store.Id, Spot.Customer)); steps.Add(new PlanStep(Step.Vend) { A = store.Id }); } Do(p, "fishing", steps.ToArray()); return true;
    }
    Building Goodshop(Person p, Town t, G g) { Building best = null; var bd = 900f; foreach (var b in Buildings) if (b.Town == t.Id && b.Kind == BKind.Store && b.Biz != null && OpenNow(b) && Free(b, g) > 0 && Ask(b, g) < p.Money && Vector2.Distance(b.Center, p.Pos) is var d && d < bd) { bd = d; best = b; } return best; }
    bool Diggings(Person p, Town t, float h)
    {
        if (Rushes.Count == 0 || p.Job >= 0 || OwnsOpenBiz(p) || !p.Adult(Day) || h is < 5 or > 15 || p.Greed + (p.Money < 500 ? 0.4f : 0) < 0.45f) return false;
        foreach (var r in Rushes) { var at = new Vector2(r.X, r.Y); if (Day - r.Day > 12 || Vector2.Distance(at, p.Pos) > 2600 || PoolAt(Waterside(at, 60)?.water ?? at).Gold < 25) continue; var steps = new List<PlanStep>(); if (p.Inv[(int)G.Pan] <= 0) { if (Goodshop(p, t, G.Pan) is not { } s) return false; steps.Add(In(s.Id, Spot.Customer)); steps.Add(new PlanStep(Step.Buy) { A = s.Id, B = (int)G.Pan, C = 1 }); } if (Stand(at, true) is not { } bank || !CanWalk(p.In >= 0 ? B(p.In).DoorOut : p.Pos, bank)) continue; r.Came++; steps.Add(Go(bank)); steps.Add(new PlanStep(Step.Pan) { Dur = R.F(150, 330) }); if (Find(t.Id, BKind.Store, true) is { } store) { steps.Add(In(store.Id, Spot.Customer)); steps.Add(new PlanStep(Step.Vend) { A = store.Id }); } Do(p, "off to the diggings", steps.ToArray()); return true; } return false;
    }
    /// <summary>The lodge lives from the river when there is nothing to shoot.</summary>
    List<PlanStep> FishDuty(Person p, Building b) { if (Free(b, G.Fish) >= TargetOut(G.Fish) || Hour is < 5 or > 19 || Waterside(b.Center, 120) is not { } w || Stand(w.bank, false) is not { } at || !CanWalk(b.DoorOut, at)) return null; p.Doing = "fishing for the lodge"; return [Go(at), new PlanStep(Step.Angle) { Dur = 200, C = 9 }, In(b.Id, Spot.Work), new PlanStep(Step.Unload) { A = b.Id }]; }

    int AngleAway(Person p, PlanStep s)
    {
        if (p.In >= 0 || Waterside(p.Pos, 4.5f) is not { } w) return 1; p.Pose = Pose.Fish; Edge(p, w.water, false); p.Dir = Mx.TurnToward(p.Dir, MathF.Atan2(w.water.Y - p.Y, w.water.X - p.X), Dt * 5); p.Fun = Math.Min(1, p.Fun + Dt * 0.0006f); if (s.B < 0) s.B = 0; if (s.T > s.Dur || s.B >= s.C || Sky.Storm > 0.5f) return 1; if (!Due(10, p.Id)) return 0;
        var l = PoolAt(w.water); if (l.Fish < l.Room * 0.12f && s.T > 40) return 1; if (!R.Chance(Bites(p, l) * 0.85f)) return 0; var (kind, lb) = Fish(w.water, l); Emit(Fxk.Splash, w.water.X, w.water.Y, 0.6f); if (lb > 9 && R.Chance(0.35f)) return 0; s.B += Land(p, l, lb); Gesture(p, Gest.Lift, 0.8f); if (lb > 8 && Onlooker(p)) Say(p, R.Pick(new[] { $"Look at that {kind}!", "That's supper for the whole street.", "Come here, you beauty." }), 4); return 0;
    }
    int PanAway(Person p, PlanStep s)
    {
        if (p.In >= 0 || p.Inv[(int)G.Pan] <= 0 || Waterside(p.Pos, 4.5f) is not { } w) return 1; p.Pose = Pose.Pan; Edge(p, w.water, true); p.Dir = Mx.TurnToward(p.Dir, MathF.Atan2(w.water.Y - p.Y, w.water.X - p.X), Dt * 5); if (s.T > s.Dur) return 1; if (++s.B < 160) return 0; s.B = 0; var l = PoolAt(w.water); var n = Wash(p, l); if (n >= 4) { if (Onlooker(p)) Say(p, R.Pick(new[] { "Colour! Look at that colour!", "Gold, by God.", "Don't you all come running now." }), 4); Struck(p, w.water); } return l.Gold < 12 ? 1 : 0;
    }
    /// <summary>Sells the catch and the dust over the counter, and keeps enough fish for supper.</summary>
    int VendStep(Person p, PlanStep s) { var b = B(s.A); if (b?.Biz == null || p.In != b.Id || !OpenNow(b)) return 1; p.Pose = Pose.Talk; if (s.T < 2) return 0; var got = p.Money; BuyFrom(b, p, G.GoldDust, p.Inv[(int)G.GoldDust]); if (p.Inv[(int)G.Fish] > 2) BuyFrom(b, p, G.Fish, p.Inv[(int)G.Fish] - 2); if (p.Money > got) Emit(Fxk.Coin, p.X, p.Y); return 1; }
    public bool Nibble => _s.Line is { Bite: true };
    bool Onlooker(Person p) { foreach (var s in _seats) if (P(s.Body) is { Alive: true, In: < 0 } q && Vector2.DistanceSquared(q.Pos, p.Pos) < 900) return true; return false; }
}
