using System.Numerics;
using HowdySim.Sim;

/// <summary>Finds people who have been at one and the same step for ten hours without moving from the spot, and those who go without food while there is some.</summary>
static class Stuck
{
    static readonly Dictionary<int, (PlanStep s, double since, Vector2 at, bool told)> _at = new(); static readonly HashSet<int> _thin = new(); static readonly Dictionary<int, (Vector2 at, double since)> _spot = new(); static readonly Dictionary<int, List<string>> _log = new(); public static int Found, Thin; static int _drawn; static World _w;
    /// <summary>The ground around a spot, one letter to a metre: # wall, o thing, ~ water, = fence, ^ too steep.</summary>
    public static void Draw(World w, Vector2 at, int rx = 46, int ry = 20)
    {
        for (var y = (int)at.Y - ry; y <= at.Y + ry; y++) { var l = new System.Text.StringBuilder("      "); for (var x = (int)at.X - rx; x <= at.X + rx; x++) { if (x == (int)at.X && y == (int)at.Y) { l.Append('@'); continue; } if (!World.InMap(x, y)) { l.Append(' '); continue; } var c = (Blk)w.Block[World.Idx(x, y)]; l.Append((c & Blk.Wall) != 0 ? '#' : (c & Blk.Thing) != 0 ? 'o' : (c & Blk.Water) != 0 ? '~' : (c & Blk.Fence) != 0 ? '=' : (c & Blk.Steep) != 0 ? '^' : w.Paving[World.Idx(x, y)] != 0 ? ',' : '.'); } Console.WriteLine(l); }
    }
    /// <summary>What lies between somebody and the place they want to get to.</summary>
    static void Way(World w, Person p)
    {
        foreach (var (what, to) in new[] { ("goal", p.PathGoal), ("job", w.B(p.Job)?.DoorOut ?? default), ("home", w.B(p.Home)?.DoorOut ?? default) }) { if (to == default) continue; var d = Vector2.Distance(p.Pos, to); var wet = 0; var hard = 0; for (var i = 0f; i < d; i++) { var q = Vector2.Lerp(p.Pos, to, i / d); var c = (Blk)w.Block[World.Idx(q.X, q.Y)]; if ((c & Blk.Water) != 0) wet++; else if (w.Cost(World.Idx(q.X, q.Y), false) < 0) hard++; } var n0 = w.PathNodes; var way = d > 0.5f ? w.WayAs(Walker.Follower, p.Pos, to) : new(); Console.WriteLine($"      {what}: {to.X:0.0},{to.Y:0.0}, {d:0} m off, {wet} m of water and {hard} m of other things between, cell itself {w.Cost(World.Idx(to.X, to.Y), false):0.0}, here {w.Cost(World.Idx(p.X, p.Y), false):0.0}, a way of {way?.Count ?? -1} steps, {w.PathNodes - n0} nodes"); }
    }
    /// <summary>Somebody hungry on the wrong bank, with no bridge within reach, has to get home all the same.</summary>
    public static bool args_;
    public static int Wade(World w, string only = null)
    {
        var rnd = new Random(5); var tried = 0; var home = 0;
        foreach (var p in w.People.ToList())
        {
            if (tried >= 4) break; if (!p.Alive || p.IsPlayer || p.Gang >= 0 || !p.Adult(w.Day) || w.B(p.Home) is not { } h) continue; if (only != null && h.Kind.ToString() != only) continue; Vector2? from = null; for (var k = 0; k < 60 && from == null; k++) { var a = rnd.NextSingle() * MathF.Tau; var q = h.DoorOut + new Vector2(MathF.Cos(a), MathF.Sin(a)) * (40 + rnd.NextSingle() * (only != null ? 330 : 200)); if (World.InMap((int)q.X, (int)q.Y) && w.Cost(World.Idx(q.X, q.Y), false) >= 0 && !w.CanWalk(q, h.DoorOut)) from = q; }
            if (from is not { } at) continue; tried++; if (args_) { var q0 = w.PathNodes; var straight = w.FindPath(at, h.DoorOut, true, 400000, 1.8f); Console.WriteLine($"       from {at.X:0},{at.Y:0} to {h.DoorOut.X:0},{h.DoorOut.Y:0}: parted {w.Parted(at, h.DoorOut)}, as a builder {straight?.Count ?? -1} steps, {w.PathNodes - q0} nodes, from the other end {w.WayAs(Walker.Follower, h.DoorOut, at)?.Count ?? -1} steps"); } p.In = -1; p.Level = 0; p.X = p.LastX = at.X; p.Y = p.LastY = at.Y; p.Path = null; p.Food = 0.2f; p.Riding = -1; p.Plan.Clear(); p.Plan.Add(new PlanStep(Step.GoIn) { A = h.Id, B = (int)HowdySim.Sim.Spot.Seat, C = -1 }); p.Doing = "going home"; var t0 = w.Time; var wet = 0f; var cold = 1f; var told = 0; while (w.Time - t0 < 1500 && p.In != h.Id && p.Alive) { if (args_ && w.Time - t0 > told * 100) { told++; Console.WriteLine($"       {w.Time - t0:0} min: {p.X:0},{p.Y:0} in {w.B(p.In)?.Kind} food {p.Food:0.00} {p.Doing}: {string.Join(" ", p.Plan.Take(4).Select(x => x.K))}, towards {p.PathGoal.X:0},{p.PathGoal.Y:0}, {Vector2.Distance(p.Pos, p.PathGoal):0} m, parted {w.Parted(p.Pos, p.PathGoal)}, path {p.Path?.Count}, fails {p.PathFails}"); } w.Tick(); if (p.In < 0 && ((Blk)w.Block[World.Idx(p.X, p.Y)] & Blk.Water) != 0) { wet += World.Dt; cold = MathF.Min(cold, p.Warm); } }
            var over = p.In == h.Id || w.CanWalk(p.In >= 0 ? w.B(p.In).DoorOut : p.Pos, h.DoorOut); if (over) home++; Console.WriteLine($"  {(over ? "ok  " : "BAD ")} {p.Name}, {Vector2.Distance(at, h.DoorOut):0} m from home across the water: {(p.In == h.Id ? $"home after {w.Time - t0:0} minutes" : $"still at {p.X:0},{p.Y:0}, {p.Doing}")}, {wet:0} of them in the water, warmth down to {cold:0.00}, health {p.Health:0}");
        }
        Console.WriteLine(tried == 0 ? "  nobody lives where the water cuts them off" : $"  {home} of {tried} got across"); return home == tried ? 0 : 1;
    }
    /// <summary>What the map of the waters and the ground itself say about the way between two spots.</summary>
    public static void Spot(World w, Vector2 a, Vector2 b)
    {
        Draw(w, (a + b) / 2, 50, 24); Console.WriteLine($"  the check: {(w.Parted(a, b) ? "water between" : "dry")}, on foot {w.FindPath(a, b, false, 60000)?.Count ?? -1} steps, the planned way {w.WayAs(Walker.Follower, a, b)?.Count ?? -1}");
        foreach (var (n, p) in new[] { ("from", a), ("to", b) }) { var r = w.NearestRoad(p, out var d, out _, 3000, true); var r2 = w.NearestRoad(p, out var d2, out _, 3000, false); Console.WriteLine($"  {n} {p.X:0},{p.Y:0}: nearest road on this side {(r == null ? "none" : $"{d:0} m")}, on any side {(r2 == null ? "none" : $"{d2:0} m")}, town {w.Towns.MinBy(t => Vector2.Distance(new(t.CX, t.CY), p))?.Name} {w.Towns.Min(t => Vector2.Distance(new(t.CX, t.CY), p)):0} m"); }
    }
    /// <summary>Who in this world cannot get from home to work and back on foot, and whether real water is the reason.</summary>
    public static int Reach(World w)
    {
        int all = 0, none = 0, dry = 0; var by = new Dictionary<string, int>();
        foreach (var p in w.People) { if (!p.Alive || p.IsPlayer || w.B(p.Home) is not { } h || w.B(p.Job) is not { } j || h == j) continue; all++; Vector2 a = h.DoorOut, b = j.DoorOut; var way = w.WayAs(Walker.Follower, a, b); if (way != null) continue; none++; var d = Vector2.Distance(a, b); var wet = 0; for (var i = 0f; i < d; i += 0.5f) { var q = Vector2.Lerp(a, b, i / d); if (((Blk)w.Block[World.Idx(q.X, q.Y)] & Blk.Water) != 0) wet++; } if (wet == 0) dry++; var k = $"{h.Kind} -> {j.Kind}{(wet == 0 ? " (dry!)" : "")}"; by[k] = by.GetValueOrDefault(k) + 1; if (none <= 12) Console.WriteLine($"      {p.Name}: {h.Kind} at {a.X:0},{a.Y:0} to the {j.Kind} at {b.X:0},{b.Y:0}, {d:0} m, water {wet / 2f:0.0} m, the check says {(w.Parted(a, b) ? "water between" : "dry")}"); }
        Console.WriteLine($"  {all} go out to work, {none} cannot get there, {dry} of them with no water in the way: {string.Join(", ", by.OrderByDescending(q => q.Value).Take(12).Select(q => $"{q.Key} {q.Value}"))}"); return none;
    }
    public static void Look(World w)
    {
        if (_w != w) { _w = w; _at.Clear(); _thin.Clear(); _spot.Clear(); _log.Clear(); }
        foreach (var p in w.People)
        {
            if (!p.Alive || p.IsPlayer || p.Gone || p.JailUntil > w.Time || p.Plan.Count == 0) { _at.Remove(p.Id); continue; }
            var s = p.Plan[0]; if (!_spot.TryGetValue(p.Id, out var sp) || Vector2.DistanceSquared(sp.at, p.Pos) > 9) _spot[p.Id] = sp = (p.Pos, w.Time); if (p.Food < 0.3f) { if (!_log.TryGetValue(p.Id, out var l)) _log[p.Id] = l = new(); var line = $"{Cal.Clock(w.Time)} food {p.Food:0.00} rest {p.Rest:0.00} at {p.X:0},{p.Y:0} in {w.B(p.In)?.Kind} {p.Doing}: {string.Join(" ", p.Plan.Take(4).Select(x => x.K))} T{s.T:0} path {p.Path?.Count}/{p.PathI} fails {p.PathFails}"; if (l.Count < 80) l.Add(line); } else _log.Remove(p.Id); if (p.Food > 0.05f && p.PathFails == 0) _thin.Remove(p.Id); else if ((p.Food <= 0 && p.Health < 60 || p.PathFails > 0 && w.Time - sp.since > 400) && _thin.Add(p.Id)) { Thin++; Console.WriteLine($"  {(p.Food <= 0 ? "starving" : "no way out")}, day {w.Day} {Cal.Clock(w.Time)}: {p.Name} of {w.T(p.Town)?.Name}, {Goods.Money(p.Money)}, health {p.Health:0}, rest {p.Rest:0.00}, sick {p.Sick:0.0}, {(p.Adult(w.Day) ? "" : "a child, ")}{(w.T(p.Town) is { } t ? $"{Vector2.Distance(p.Pos, new(t.CX, t.CY)):0} m out, {w.Pot(t)} meals in the camp, {Goods.Money(t.Treasury)} in the chest, " : "")}job {w.B(p.Job)?.Kind}, {p.Doing}: {string.Join(" ", p.Plan.Take(5).Select(x => x.K))}; {w.Time - sp.since:0} minutes on this spot, home {(w.B(p.Home) is { } hm ? $"{hm.Kind} {Vector2.Distance(hm.Center, p.Pos):0} m away" : "none")}"); if (Thin <= 6 && _log.TryGetValue(p.Id, out var ll)) foreach (var x in ll) Console.WriteLine("      " + x); if (w.Time - sp.since > 300 && _drawn++ < 9) Way(w, p); }
            if (!_at.TryGetValue(p.Id, out var o) || o.s != s || Vector2.DistanceSquared(o.at, p.Pos) > 9) { _at[p.Id] = (s, w.Time, p.Pos, false); continue; }
            if (o.told || w.Time - o.since < (s.K is Step.Sleep or Step.Work or Step.Wait ? 1500 : 600)) continue; _at[p.Id] = o with { told = true }; Found++;
            Console.WriteLine($"  stuck, day {w.Day} {Cal.Clock(w.Time)}: {p.Name}, {p.Doing}, {s.K} A{s.A} B{s.B} C{s.C} at {p.X:0.0},{p.Y:0.0} in {w.B(p.In)?.Kind}, path {p.Path?.Count}, food {p.Food:0.00}{(s.K is Step.Fell or Step.Buck && s.A < w.Trees.Count ? $", tree at {w.Trees[s.A].X:0.0},{w.Trees[s.A].Y:0.0} down {w.Trees[s.A].Down} cut {w.Trees[s.A].Cut:0.00}" : "")}");
        }
    }
}
