using System.Numerics;
using HowdySim.Sim;

/// <summary>Checks of houses: stairs, balconies, windows, doors, and how they come apart. usage: house [name]</summary>
static partial class HouseTest
{
    static int _bad; static void Ok(bool yes, string what) { if (!yes) _bad++; Console.WriteLine($"  {(yes ? "ok " : "BAD")} {what}"); }
    public static int Run(string only)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew(); foreach (var (name, test) in new (string, Action)[] { ("stairs", Stairs), ("blast", Blasts), ("glass", Glass), ("prompts", Prompts), ("wire", Wiring), ("mend", () => Mending(0)), ("mend2", () => Mending(1)), ("saved", Saved), ("jail", Jail), ("lean", Lean), ("furniture", Furniture), ("heavy", Heavy), ("tip", Tipping), ("plans", Plans), ("own", Own) }) if (only == null || only == name) { Console.WriteLine($"-- {name}"); test(); }
        Console.WriteLine($"{(_bad == 0 ? "all good" : $"{_bad} BAD")}, {sw.Elapsed.TotalSeconds:0} s"); return _bad;
    }
    static readonly Dictionary<int, List<string>> _log = new();
    static World New() { var w = World.Create(1899, "Test", "Rider", false); w.Player.Plan.Clear(); return w; }
    static void Tick(World w) { w.Player.Food = w.Player.Rest = 1; w.Player.Health = 100; w.Tick(); w.Fx.Clear(); }

    /// <summary>A day and a night of ordinary life: people go up to bed, come down again, sit on the balcony and never stick on the stairs.</summary>
    static void Stairs()
    {
        var w = New(); var since = new Dictionary<int, int>(); int worst = 0, climbs = 0, balcony = 0, upstairs = 0, jumps = 0; var who = ""; var last = new Dictionary<int, (float z, int into)>(); var slept = new HashSet<int>();
        for (var t = 0; t < 14400 * 2; t++)
        {
            Tick(w); foreach (var p in w.People)
            {
                if (p.In >= 0 && w.B(p.In).Spec.Levels > 1) { if (!_log.TryGetValue(p.Id, out var hl)) _log[p.Id] = hl = new(); hl.Add($"{w.B(p.In).ToLocal(p.X, p.Y)} level {p.Level} {p.Pose} {p.Doing} step {(p.Plan.Count > 0 ? p.Plan[0].K : 0)}"); if (hl.Count > 30) hl.RemoveRange(0, 15); }
                if (!p.Alive || p.IsPlayer || p.In < 0) { since.Remove(p.Id); last.Remove(p.Id); continue; } var b = w.B(p.In); if (b.Spec.Levels < 2) { last.Remove(p.Id); continue; } var pl = w.PlanOf(b); var q = b.ToLocal(p.X, p.Y); var z = w.StandHeight(p.X, p.Y, p.In, p.Level);
                if (last.TryGetValue(p.Id, out var l) && l.into == p.In && MathF.Abs(l.z - z) > 0.8f) { jumps++; if (jumps < 4) { foreach (var h in _log.GetValueOrDefault(p.Id, new()).TakeLast(8)) Console.WriteLine("      " + h); } if (jumps < 4) Console.WriteLine($"    {p.Name} went from {l.z:0.0} to {z:0.0} at {q}, {p.Doing}"); } last[p.Id] = (z, p.In);
                if (pl.OnStairs(q)) { var n = since[p.Id] = since.GetValueOrDefault(p.Id) + 1; if (n == 1) climbs++; if (n == 60) { Console.WriteLine($"    {p.Name} is stuck in {b.Kind} {b.W} by {b.D}, path {(p.Path == null ? "none" : string.Join(" ", p.Path.Select(x => $"{b.ToLocal(x.X, x.Y)}")))} at {p.PathI}"); foreach (var h in _log[p.Id].TakeLast(6)) Console.WriteLine("      " + h); } if (n > worst) { worst = n; who = $"{p.Name}, {p.Pose} {p.Doing}, level {p.Level} at {q}"; } } else since.Remove(p.Id); if (p.Level > 0) { upstairs++; if (p.Pose == Pose.Sleep) slept.Add(p.Id); if (q.Y < 0) balcony++; }
            }
        }
        Console.WriteLine($"    {climbs} times on the stairs, longest {worst / 10f:0.0} min ({who}); {slept.Count} slept upstairs; {balcony / 10} minutes spent on balconies"); Ok(climbs > 40, "people use the stairs"); Ok(worst < 60, "nobody stays on the stairs for six minutes"); Ok(jumps == 0, $"nobody jumps between floors ({jumps})"); Ok(slept.Count > 10, "people sleep upstairs");
    }

    static Building Pick(World w, BKind k) => w.Buildings.First(b => b.Kind == k && b.Done);
    static void Run(World w, int ticks) { for (var i = 0; i < ticks; i++) { w.Live = false; Tick(w); } }
    static string Lost(Building b) { if (b.Harm?.F is not { } f) return "none"; var (a, c, d, e) = f.Lost; return $"skin {a:P0} frame {c:P0} floor {d:P0} roof {e:P0}, {f.LostCells} pieces{(b.Harm.Unfit ? ", unfit" : "")}{(b.Ruined ? ", RAZED" : "")}"; }
    static void Books(World w, string when) { var off = 0; var g = w.TotalGoods(); for (var i = 0; i < Goods.N; i++) if (g[i] != w.Ledger.Expected(i)) { off++; Console.WriteLine($"    {Goods.Name((G)i)}: {g[i]} but the books say {w.Ledger.Expected(i)}"); } var m = w.TotalMoney() - w.Ledger.ExpectedMoney; Ok(off == 0 && m == 0, $"the books balance {when} (money off by {m})"); }

    /// <summary>One stick makes a hole, a few along one wall bring the house down, and brick takes more than boards.</summary>
    /// <summary>A window goes with its wall, and so does the offer to climb in at it.</summary>
    static void Prompts()
    {
        var w = New(); Run(w, 20); var b = Pick(w, BKind.TallHouse); var wins = Shell.Windows(b); var gone = 0; var stale = 0; var kept = 0; int Offers(bool only) { var n = 0; for (var i = 0; i < wins.Count; i++) { var v = wins[i]; if (v.Level != 0) continue; var a = v.A; var (u, t) = v.Side switch { 0 => (a, -0.7f), 1 => (b.W + 0.7f, a), 2 => (a, b.D + 0.7f), _ => (-0.7f, a) }; var broken = b.Harm?.F is { } f && (f.Clear(v.Side, MathF.Max(0.05f, a - v.W / 2 - 0.15f), v.Z + v.H / 2) || f.Clear(v.Side, MathF.Min(Shell.Len(b, v.Side) - 0.05f, a + v.W / 2 + 0.15f), v.Z + v.H / 2) || f.Clear(v.Side, a, MathF.Max(0.3f, v.Z - 0.25f))); Stand(w, b, u, t); var o = w.Options().Exists(q => q.Act is Act.Smash or Act.Climb && q.Id == b.Id * 100 + i); if (only && broken) { gone++; if (o) stale++; } else if (o) kept++; } return n; }
        Offers(false); var all = kept; Ok(all > 2, $"{all} sound windows can be broken"); var c = b.ToWorld(b.W + 0.1f, wins.First(v => v.Side == 1 && v.Level == 0).A + 0.6f); w.Explode(new(c.X, c.Y, b.Z + 1.2f), -1, 0, 1.9f, 0); Run(w, 80); Ok(!b.Ruined, "two sticks beside a window leave the house up"); kept = 0; Offers(true); Ok(gone > 0 && stale == 0, $"{gone} windows went with the wall, and {stale} of them still have a prompt"); Ok(kept > 0, $"the other {kept} still do");
    }

    static void Blasts()
    {
        foreach (var (kind, sticks, spots) in new[] { (BKind.TallHouse, 1, 1), (BKind.TallHouse, 2, 4), (BKind.Saloon, 1, 1), (BKind.Saloon, 3, 4), (BKind.Hotel, 1, 1), (BKind.Hotel, 4, 5), (BKind.Cabin, 1, 1), (BKind.Cabin, 3, 3), (BKind.Mill, 1, 1), (BKind.Sheriff, 2, 1), (BKind.Church, 4, 4) })
        {
            var w = New(); if (w.Buildings.FirstOrDefault(b => b.Kind == kind && b.Done) is not { } b) continue; var inside = w.People.Count(p => p.Alive && p.In == b.Id); var alive = w.People.Count(p => p.Alive); var sw = System.Diagnostics.Stopwatch.StartNew();
            for (var i = 0; i < spots; i++) { var a = b.D * (i + 0.5f) / spots; var q = b.ToWorld(b.W + 0.1f, a); w.Explode(new(q.X, q.Y, b.Z + 1.3f), -1, 0, MathF.Pow(sticks, 0.9f), 0); } var ms = sw.Elapsed.TotalMilliseconds; var first = Lost(b); var t = 0; var worst = 0.0; while (t < 600) { var t0 = System.Diagnostics.Stopwatch.GetTimestamp(); Tick(w); worst = Math.Max(worst, System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds); t++; if (b.Ruined || b.Harm?.F is { Stir: <= 0 }) { Run(w, 2); break; } }
            var out0 = b.Harm.Panes.Count(p => p.Out); Console.WriteLine($"    {kind}, {spots} x {sticks}: at once {first}; after {t / 10f:0.0} s {Lost(b)}; {out0} of {Shell.Windows(b).Count} windows out, {alive - w.People.Count(p => p.Alive)} dead ({inside} were in), {ms:0.0} ms, worst tick {worst:0.0} ms");
            if (spots == 1 && sticks == 1) Ok(!b.Ruined && b.Harm.F.LostCells > 8, $"one stick makes a hole in a {kind} and no more"); if (spots >= 3 && sticks >= 2) Ok(b.Ruined, $"enough of them bring a {kind} down"); if (b.Ruined) { Ok(!w.People.Any(p => p.In == b.Id), "nobody is left inside a building that is gone"); Ok((w.Block[World.Idx(b.Center.X, b.Center.Y)] & (byte)Blk.Wall) == 0, "the heap can be walked over"); }
            Run(w, 400); Books(w, "after the blast");
        }
    }

    static void Stand(World w, Building b, float u, float v, int level = -1) { var q = b.ToWorld(u, v); var p = w.Player; p.X = p.LastX = q.X; p.Y = p.LastY = q.Y; p.In = level < 0 ? -1 : b.Id; p.Level = Math.Max(0, level); w.Vel = default; }
    static void Real(World w, float sec) { w.Live = true; for (var i = 0; i < sec * 60; i++) { w.MovePlayer(1 / 60f, 1 / 60f); if (i % 6 == 5) { w.Player.Food = w.Player.Rest = 1; w.Tick(); w.Fx.Clear(); } } }
    static void Click(World w, Vector2 at, float dir) { w.Ctl.AimDir = dir; w.Ctl.AimAt = at; w.Ctl.Fire = true; Real(w, 0.05f); w.Ctl.Fire = false; Real(w, 0.05f); }

    /// <summary>Shots crack a window and then break it, bullets go on into the room, doors give way to an axe, and a broken window can be climbed through.</summary>
    static void Glass()
    {
        var w = New(); var p = w.Player; var b = w.Buildings.First(x => x.Kind is BKind.TallHouse or BKind.House && x.Done && Enumerable.Range(0, 12).All(i => { var g = x.ToWorld(x.W + 0.4f + i * 0.4f, 2.25f); return (w.Block[World.Idx(g.X, g.Y)] & (byte)(Blk.Wall | Blk.Thing)) == 0; })); Run(w, 20); foreach (var g in new[] { G.Revolver, G.NineRev, G.Tools, G.Knife }) { var n = g == G.NineRev ? 200 : 1; p.Inv[(int)g] += n; w.Ledger.Made[(int)g] += n; }
        var wins = Shell.Windows(b); var i = wins.FindIndex(q => q.Side == 1 && q.Level == 0); var win = wins[i]; Stand(w, b, b.W + 3.4f, win.A); var dir = b.DirOf(-1, 0); w.TakeUp(p, G.Revolver); p.Loaded = 6; Real(w, 0.4f); w.Ctl.Aim = true; w.Ctl.AimDir = dir; Real(w, 0.3f); var shots = 0; var log = new List<string>(); var indoors = false;
        while (shots < 12 && b.Harm?.Of(i) is not { Out: true }) { p.Cooldown = 0; p.Loaded = 6; p.Dir = dir; w.Ctl.AimDir = dir; w.Ctl.AimZ = b.Z + win.Z + 0.6f; w.Ctl.AimAt = b.ToWorld(b.W, win.A); if (!w.Shoot(p, dir, 0.1f)) break; shots++; for (var k = 0; k < 6; k++) { w.TickBulletsForTest(); indoors |= w.Bullets.Any(q => q.In == b.Id); } log.Add($"{b.Harm?.Of(i)?.Holes.Count ?? 0} holes"); if (shots == 1) Console.WriteLine($"    first shot from {b.ToLocal(p.X, p.Y)}, height {w.StandHeight(p.X, p.Y, -1, 0) - b.Z:0.00}, window {i} at {win.A:0.0}/{win.Z:0.0}; marks {string.Join(" ", b.Harm?.Marks.Select(m => $"{m.Side}:{m.A:0.0},{m.Z:0.0}") ?? [])}; panes {string.Join(" ", b.Harm?.Panes.Select(q => q.Win + ":" + q.Holes.Count) ?? [])}"); } w.Ctl.Aim = false; w.Ctl.AimZ = 0;
        Console.WriteLine($"    {shots} shots: {string.Join(", ", log)}"); Ok(b.Harm?.Of(i) is { Out: true } && shots is >= 2 and <= 6, "a window cracks first and breaks after a few shots"); Ok(indoors, "the bullets go on into the room");
        Stand(w, b, b.W + 0.7f, win.A); var opt = w.Options(); Ok(opt.Exists(o => o.Act == Act.Climb), "there is a prompt to climb in: " + string.Join(" | ", opt.Select(o => o.Label))); w.Perform(opt.Find(o => o.Act == Act.Climb)); var top = 0f; for (var k = 0; k < 90; k++) { w.MovePlayer(1 / 60f, 1 / 60f); top = MathF.Max(top, p.Lift); } Ok(p.In == b.Id && p.Level == 0, $"and it puts the player in the room, over the sill ({top:0.00} m)"); var q0 = b.ToLocal(p.X, p.Y); Ok(!w.PlanOf(b).Blocked(0, q0.X, q0.Y), $"standing somewhere free ({q0})");
        var back = b.ToWorld(b.W - 0.75f, win.A); if (!w.PlanOf(b).Blocked(0, b.W - 0.75f, win.A)) { p.X = back.X; p.Y = back.Y; } Console.WriteLine($"    now at {b.ToLocal(p.X, p.Y)} of {b.W}x{b.D}, blocked {w.PlanOf(b).Blocked(0, b.W - 0.75f, win.A)}, near {w.WindowBy(p, 1.6f)?.i}"); opt = w.Options(); Ok(opt.Exists(o => o.Act == Act.Climb && o.Label.Contains("out")), "and one to climb out again: " + string.Join(" | ", opt.Select(o => o.Label))); w.Perform(opt.Find(o => o.Act == Act.Climb)); Real(w, 1.3f); Ok(p.In < 0, "which works");
        var j = wins.FindIndex(q => q.Side == 1 && q.Level == 0 && q != win); if (j >= 0) { Stand(w, b, b.W + 0.7f, wins[j].A); opt = w.Options(); Ok(opt.Exists(o => o.Act == Act.Smash), "an unbroken window offers to be broken"); w.TakeUp(p, G.Knife); w.Perform(opt.Find(o => o.Act == Act.Smash)); Ok(b.Harm.Of(j).Out, "and breaks"); }
        foreach (var (tool, name, most) in new[] { (G.Tools, "an axe", 8), (G.Count, "boots and fists", 16) }) { w = New(); p = w.Player; p.Inv[(int)G.Tools]++; w.Ledger.Made[(int)G.Tools]++; b = Pick(w, BKind.House); Stand(w, b, b.DoorU, -0.8f); dir = b.DirOf(0, 1); w.TakeUp(p, tool); p.Drawn = tool != G.Count; Real(w, 0.5f); var blows = 0; while (blows < 30 && b.Harm is not { Door: <= 0 }) { p.Cooldown = 0; p.Dir = dir; w.Ctl.AimDir = dir; w.SwingForTest(dir); blows++; } Ok(b.Harm is { Door: <= 0 } && blows <= most, $"a door gives way to {name} after {blows} blows"); Ok(!w.Locked(b), "and is not locked any more"); w.Ctl.AimDir = dir; var m = b.ToWorld(b.DoorU, 3) - p.Pos; w.Ctl.MX = m.X / 4; w.Ctl.MY = m.Y / 4; Real(w, 1.2f); w.Ctl.MX = w.Ctl.MY = 0; Ok(p.In == b.Id, "and can be walked through"); }
        w = New(); p = w.Player; b = Pick(w, BKind.TallHouse); var c = b.ToWorld(b.W + 0.1f, 4.5f); w.Explode(new(c.X, c.Y, b.Z + 1), -1, 0, 2, 0); Run(w, 80); Stand(w, b, b.W + 1.2f, 4.5f); p.Health = 100; { var m = b.ToWorld(b.W - 3, 4.5f) - p.Pos; w.Ctl.MX = m.X / 4; w.Ctl.MY = m.Y / 4; Real(w, 1.4f); w.Ctl.MX = w.Ctl.MY = 0; Ok(p.In == b.Id, $"a hole in the wall can be walked through (now at {b.ToLocal(p.X, p.Y)})"); }
    }

    /// <summary>Three charges on one wire, one machine, one push. And the plain way, with a match.</summary>
    static void Wiring()
    {
        var w = New(); var p = w.Player; var b = Pick(w, BKind.Store); Run(w, 20); foreach (var (g, n) in new[] { (G.Dynamite, 8), (G.Wire, 8), (G.Blaster, 1) }) { p.Inv[(int)g] += n; w.Ledger.Made[(int)g] += n; }
        void Press(float dir) { w.Ctl.AimDir = dir; w.Ctl.Run = w.Ctl.Fire = true; Real(w, 0.7f); w.Ctl.Run = w.Ctl.Fire = false; Real(w, 0.1f); } void Hold(G g) { w.TakeUp(p, g); Real(w, 0.4f); }
        var ids = new List<int>(); foreach (var a in new[] { 2f, 5f, 8f }) { Hold(G.Dynamite); Stand(w, b, b.W + 0.8f, a); Press(b.DirOf(-1, 0)); } Ok(w.Charges.Count == 3 && w.Charges.All(c => c.Side == 1 && c.B == b.Id), $"three sticks on the wall ({string.Join(", ", w.Charges.Select(c => $"wall {c.Side} at {c.A:0.0}, {c.Z - b.Z:0.0} up"))})"); Ok(p.Inv[(int)G.Dynamite] == 5, "and three fewer in the satchel");
        void Walk(Vector2 to) { for (var i = 0; i < 400 && Vector2.Distance(p.Pos, to) > 0.15f; i++) { var d = Vector2.Normalize(to - p.Pos) * 0.1f; p.X += d.X; p.Y += d.Y; w.PayOutForTest(); } } bool Do(Act a) { var o = w.Options(); var i = o.FindIndex(x => x.Act == a); if (i < 0) { Console.WriteLine($"    no {a} among {string.Join(" | ", o.Select(x => x.Label))}"); return false; } w.Perform(o[i]); return true; }
        for (var i = 0; i < 2; i++) { var c = w.Charges[i]; var d = w.Charges[i + 1]; Stand(w, b, b.W + 0.8f, c.A); Ok(Do(Act.Wire), "a wire can be fixed to a charge"); Walk(b.ToWorld(b.W + 0.8f, d.A)); Ok(Do(Act.Join), "and joined to the next"); }
        Ok(Do(Act.Wire), "a last wire to the machine"); Walk(b.ToWorld(b.W + 9, 14)); Hold(G.Blaster); Press(b.DirOf(0, 1)); Ok(w.Boxes.Count == 1 && w.Wires.Count == 3, $"the machine joins itself to the wire in hand ({w.Wires.Count} wires, {w.Wires.Sum(x => x.Length):0} m, {p.Inv[(int)G.Wire]} coils left)"); Ok(w.Boxes.Count > 0 && w.Net(w.Boxes[0].Id).Count == 3, "and has all three charges on it");
        var all = w.Pack(); var v = World.Unpack(all); Ok(v.Charges.Count == 3 && v.Wires.Count == 3 && v.Boxes.Count == 1 && v.Net(v.Boxes[0].Id).Count == 3, "a save keeps charges, wires and machine"); var was = p.Health; Ok(Do(Act.Push), "push"); Real(w, 1.2f); Ok(w.Charges.Count == 0 && w.Wires.Count == 0, "all three have gone off"); Console.WriteLine($"    {Lost(b)}"); Run(w, 200); Console.WriteLine($"    then {Lost(b)}"); Ok(b.Harm?.F?.LostCells > 100, "and the store has felt it"); Ok(Do(Act.Unplant), "the machine can be picked up"); Books(w, "with wire and machine back in the satchel");
        Hold(G.Dynamite); var h = Pick(w, BKind.House); Stand(w, h, h.W + 3.5f, 3); Press(h.DirOf(1, 0)); Ok(w.Charges.Count == 1 && w.Charges[0].Side == 255, "with no wall in reach it goes on the ground"); Ok(Do(Act.Fuse), "light it"); p.X += 30; Real(w, World.FuseTime - 1); Ok(w.Charges.Count == 1, "it still burns a second before"); Real(w, 1.4f); Ok(w.Charges.Count == 0, "and then it is gone"); Run(w, 100); Books(w, "at the end");
    }

    /// <summary>Broken windows, holes and flattened houses get mended by the same builders and out of the same stocks as everything else.</summary>
    static void Mending(int part)
    {
        var w = New(); Run(w, 100); var p = w.Player; var a = w.Buildings.First(b => b.Kind == BKind.TallHouse && b.Done && w.P(b.Owner) is { IsPlayer: false } && b.Town == 0); var s = w.Buildings.First(b => b.Kind == BKind.Saloon && b.Done && b.Town == 0); var z = w.Buildings.First(b => b.Kind == BKind.House && b.Done && b.Town == 0 && w.P(b.Owner) is { IsPlayer: false }); foreach (var o in new[] { a, z }) { w.P(o.Owner).Money += 60000; w.Ledger.MoneyIn += 60000; }
        var q = a.ToWorld(a.W + 0.1f, 4); if (part == 0) { w.Smash(s, 0, false); w.Smash(s, 2, true); w.Explode(new(q.X, q.Y, a.Z + 1.2f), -1, 0, 1, -1); } else for (var i = 0; i < 4; i++) { q = z.ToWorld(i % 2 == 0 ? -0.1f : z.W + 0.1f, 2 + i * 1.5f); w.Explode(new(q.X, q.Y, z.Z + 1), -1, 0, 3, -1); } Run(w, 200); Console.WriteLine($"    tall house {Lost(a)}; house {Lost(z)}"); Ok(z.Ruined == (part == 1), part == 1 ? "a house is down" : "a window is out and there is a hole"); int da = part - 1, ds = part - 1, dz = part == 0 ? 0 : -1, cleared = dz; var d0 = w.Day;
        while (w.Day < d0 + (part == 0 ? 12 : 26) && (da < 0 || ds < 0 || dz < 0)) { Tick(w); if (da < 0 && a.Harm == null) da = w.Day - d0; if (ds < 0 && s.Harm == null) ds = w.Day - d0; if (cleared < 0 && z.Harm is { Heap: <= 0 }) cleared = w.Day - d0; if (dz < 0 && z.Harm == null && z.Project < 0 && !z.Ruined) dz = w.Day - d0; }
        Console.WriteLine($"    windows mended on day {ds}, hole on day {da}, rubble cleared on day {cleared}, house rebuilt on day {dz}; open work: {string.Join("; ", w.Projects.Where(x => !x.Done && x.Why is "repair" or "clear" or "rebuild").Select(x => $"{x.Why} {w.NameOf(w.B(x.Building))} {x.Progress:P0}"))}"); Ok(ds >= 0, "the saloon has its windows back"); Ok(da >= 0, "the hole has been closed"); Ok(cleared >= 0, "the rubble has been carted off"); Ok(dz >= 0, "and the house stands again"); Books(w, "after all that building");
    }

    /// <summary>Damage survives saving, and a save from before there was blasting wire still loads.</summary>
    static void Saved()
    {
        var w = New(); Run(w, 50); var b = Pick(w, BKind.Saloon); var q = b.ToWorld(b.W + 0.1f, 5); w.Explode(new(q.X, q.Y, b.Z + 1.2f), -1, 0, 2, 0); w.CrackPane(b, 0, 2, 1.5f, 0.3f); Run(w, 120); var f = b.Harm.F; var lost = f.LostCells; var sw = System.Diagnostics.Stopwatch.StartNew(); var data = w.Pack(); var v = World.Unpack(data); var c = v.B(b.Id); Ok(c.Harm?.F?.LostCells == lost && c.Harm.Panes.Count == b.Harm.Panes.Count, $"the same {lost} pieces are missing after loading ({data.Length / 1024} KB)"); for (var i = 0; i < 300; i++) Tick(v); Console.WriteLine($"    then {Lost(c)}"); Books(v, "in the loaded world");
        var old = Path.Combine(Environment.GetEnvironmentVariable("HOWDYSIM_OLDSAVES") ?? ".", "oldsave.howdy"); foreach (var file in new[] { old, old.Replace("oldsave", "w"), old.Replace("oldsave", "w3") }) if (File.Exists(file)) { var o = World.Unpack(File.ReadAllBytes(file)); Ok(o.People.All(p => p.Inv.Length == Goods.N && p.Weapon is not (G.Wire or G.Blaster)) && o.Buildings.All(x => x.Stock.Length == Goods.N), $"{Path.GetFileName(file)} loads, with room for the new goods"); for (var i = 0; i < 3000; i++) Tick(o); Books(o, "in it"); Console.WriteLine($"    wire in shops {o.Buildings.Sum(x => x.Stock[(int)G.Wire])}, machines {o.Buildings.Sum(x => x.Stock[(int)G.Blaster])}"); }
    }

    /// <summary>Dynamite on the wall of a jail lets out whoever sits behind it, the player too.</summary>
    static void Jail()
    {
        foreach (var me in new[] { false, true })
        {
            var w = New(); Run(w, 600); var b = w.Buildings.First(x => x.Kind == BKind.Sheriff && x.Done); var who = me ? w.Player : w.People.First(q => q.Alive && !q.IsPlayer && q.Gang < 0 && q.Adult(w.Day) && q.In < 0 && q.Town == b.Town); var cell = w.PlanOf(b).Spots.First(s => s.Kind == Spot.Cell); var at = b.ToWorld(cell.U, cell.V); who.Plan.Clear(); who.In = b.Id; who.Level = 0; who.X = who.LastX = at.X; who.Y = who.LastY = at.Y; who.JailAt = b.Id; who.JailUntil = w.Time + 4000; Run(w, 60); Ok(who.JailUntil > w.Time && who.In == b.Id, $"{who.Name} sits in a cell at {cell.U:0.0} {cell.V:0.0} of {b.W} by {b.D}");
            var side = 0; var bd = 99f; for (var s = 1; s < 4; s++) { var d = s == 1 ? b.W - cell.U : s == 2 ? b.D - cell.V : cell.U; if (d < bd) { bd = d; side = s; } } var q2 = Shell.On(b, side, (side & 1) == 0 ? cell.U : cell.V, 0.1f); var g = b.ToWorld(q2.X, q2.Y); w.Explode(new(g.X, g.Y, b.Z + 1.1f), -1, 0, 1, 0); for (var i = 0; i < 30; i++) { w.Tick(); w.Fx.Clear(); } Ok(who.JailUntil <= w.Time, $"a hole in the wall lets them out; {b.Harm?.F?.Lost}"); Ok(w.Events.Any(e => e.Kind == Ev.Escape && e.Who == who.Id), $"and everybody hears of it: {w.Events.LastOrDefault(e => e.Kind == Ev.Escape)?.Text}"); Ok(who.Alive, "one stick does not kill them"); Console.WriteLine($"    alive {who.Alive}, health {who.Health:0}, wanted for {who.Bounty}");
            if (me && who.Alive) { var bad = 0; w.Live = true; var side2 = side; for (var i = 0; i < 400 && who.In >= 0; i++) { var d = b.DirOf(side2 == 1 ? 1 : side2 == 3 ? -1 : 0, side2 == 2 ? 1 : 0); w.Ctl.MX = MathF.Cos(d); w.Ctl.MY = MathF.Sin(d); w.MovePlayer(1 / 60f, 1 / 60f); bad++; } if (who.In >= 0) { var o = b.ToLocal(who.X, who.Y); Console.WriteLine($"    stands at {o.X:0.00} {o.Y:0.00} of {b.W} x {b.D}, cell {cell.U:0.00} {cell.V:0.00}, side {side2}, pose {who.Pose}, jail {who.JailUntil:0} at {w.Time:0}, level {who.Level}, busy {w.Busy}, vel {w.Vel}; holes {string.Join(" ", Enumerable.Range(0, 24).Select(k => k * 0.25f - 3 + ((side2 & 1) == 0 ? cell.U : cell.V)).Where(a => b.Harm?.F != null).Select(a => $"{a:0.00}{(b.Harm.F.Through(side2, a, 0) ? "+" : "-")}"))}; blocked {w.PlanOf(b).Blocked(0, o.X - 0.22f, o.Y + 0.25f)} {w.PlanOf(b).Blocked(0, o.X + 0.22f, o.Y + 0.25f)}"); } Ok(who.In < 0, $"the player walks out through it after {bad / 60f:0.0} s"); w.Ctl.MX = w.Ctl.MY = 0; }
        }
    }
}
