using System.Numerics;
using HowdySim.Sim;

/// <summary>Beds, drawers and things made to order: "home bed", "home loot", "home theft", "home arms", each with an optional save file.</summary>
static class HomeTest
{
    static int _bad; static void Say(bool ok, string s) { Console.WriteLine((ok ? "  ok   " : "  BAD  ") + s); if (!ok) _bad++; }
    static World New(string file) => file != null && File.Exists(file) ? World.Unpack(File.ReadAllBytes(file)) : World.Create(1899, "Cole", "Harlan", false);
    static void Books(World w) { var off = 0; var sum = w.TotalGoods(); for (var g = 0; g < Goods.N; g++) if (sum[g] != w.Ledger.Expected(g)) { off++; Console.WriteLine($"    {Goods.Name((G)g)}: {sum[g]} there, {w.Ledger.Expected(g)} in the books"); } var m = w.TotalMoney(); if (m != w.Ledger.ExpectedMoney) { off++; Console.WriteLine($"    money: {m} there, {w.Ledger.ExpectedMoney} in the books"); } Say(off == 0, "the books balance"); }
    static void Put(World w, Building b, Vector2 q, int level) { var at = b.ToWorld(q.X, q.Y); var p = w.Player; p.X = p.LastX = at.X; p.Y = p.LastY = at.Y; p.In = b.Id; p.Level = level; w.Vel = default; }
    static Vector2 Beside(Layout pl, Building b, float u, float v, int level) { var best = new Vector2(u, v); var bd = 99f; for (var i = 1; i < b.W * 2; i++) for (var j = 1; j < b.D * 2; j++) { var q = new Vector2(i / 2f + 0.25f, j / 2f + 0.25f); var d = Vector2.Distance(q, new(u, v)); if (d < bd && !pl.Blocked(level, q.X, q.Y)) { bd = d; best = q; } } return best; }
    static void Go(World w, int ticks, Func<bool> until = null) { w.Live = false; for (var i = 0; i < ticks && until?.Invoke() != true; i++) { w.Tick(); w.Fx.Clear(); } }

    public static int Run(string[] a)
    {
        var only = a.Length > 0 ? a[0] : null; var file = a.Length > 1 ? a[1] : null; if (only is null or "bed") Bed(file); if (only is null or "loot") Loot(file); if (only is null or "theft") Theft(file); if (only is null or "arms") Arms(file); if (only is null or "nags") Nags(file); Console.WriteLine(_bad == 0 ? "all well" : $"{_bad} BAD"); return _bad;
    }

    static void Bed(string file)
    {
        var w = New(file); var p = w.Player; int tried = 0, sat = 0, wedged = 0; var kinds = new Dictionary<string, int>();
        foreach (var b in w.Buildings) // every bed in the country can be sat on and got out of again
        {
            if (b.Ruined || b.Project >= 0) continue; var pl = w.PlanOf(b); foreach (var s in pl.Spots) { if (s.Kind != Spot.Bed || b.Kind == BKind.Doctor) continue; if (tried % 7 != 0 && tried > 60) { tried++; continue; } tried++; Put(w, b, Beside(pl, b, s.U, s.V, s.Level), s.Level); p.Food = 1; p.FoeUntil = -1; w.Live = true; var no = w.SitOnBed(); if (no != null) { if (!no.EndsWith("in it.")) { var me = b.ToLocal(p.X, p.Y); if (kinds.Values.Sum() < 9) Console.WriteLine($"    {b.Kind} {b.Id}: bed {s.U:0.00} {s.V:0.00} rot {s.Rot:0.0} on {s.Level}, standing at {me.X:0.00} {me.Y:0.00}; round it {string.Join(", ", pl.Items.Where(f => f.Level == s.Level && !Layout.Flat(f.Kind) && MathF.Abs(f.U - s.U) < f.W / 2 + 1.1f && MathF.Abs(f.V - s.V) < f.D / 2 + 1.3f).Select(f => $"{f.Kind} {f.U:0.0} {f.V:0.0} {f.W:0.0}x{f.D:0.0}"))}"); kinds[$"{b.Kind}: {no}"] = kinds.GetValueOrDefault($"{b.Kind}: {no}") + 1; } else sat++; continue; }
                for (var i = 0; i < 400 && !w.OnEdge; i++) w.MovePlayer(1 / 60f, 1 / 60f); if (!w.OnEdge) { kinds[$"{b.Kind}: never sat"] = kinds.GetValueOrDefault($"{b.Kind}: never sat") + 1; w.GetUp(); } else sat++; w.GetUp(); for (var i = 0; i < 400 && w.InBed; i++) w.MovePlayer(1 / 60f, 1 / 60f); var q = b.ToLocal(p.X, p.Y); if (w.InBed || pl.Blocked(p.Level, q.X, q.Y)) wedged++; }
        }
        Say(kinds.Count == 0, $"{tried} beds looked at; {string.Join("; ", kinds.Select(k => $"{k.Value} x {k.Key}"))}"); Say(wedged == 0, $"{wedged} times stuck in the furniture after getting up");
        var home = w.Buildings.First(b => b.Kind == BKind.Boarding && b.Done && !b.Ruined); w.Me.RoomAt = home.Id; w.Me.RoomUntil = 99999; var bed = w.PlanOf(home).Spots.First(s => s.Kind == Spot.Bed);
        foreach (var (name, hour) in World.Wakings)
        {
            w.Live = false; Put(w, home, Beside(w.PlanOf(home), home, bed.U, bed.V, bed.Level), bed.Level); p.Rest = 0.2f; p.Food = 1; p.FoeUntil = -1; p.Health = 100; var no = w.SitOnBed(); for (var k = 0; k < 5 && no != null; k++) { Go(w, 300); no = w.SitOnBed(); } Go(w, 200, () => w.OnEdge); if (!w.OnEdge) { Say(false, $"could not sit down before {name}: {no}"); continue; }
            var at = w.Next(hour); var from = w.Time; w.SleepUntil(at); Go(w, 12); Say(w.Dozing && p.Pose == Pose.Sleep, $"asleep at {Cal.Clock(from)}"); var up = -1.0; for (var i = 0; i < 16000 && w.InBed; i++) { p.Food = MathF.Max(p.Food, 0.5f); w.Tick(); w.Fx.Clear(); if (!w.Dozing && up < 0) up = w.Time; } Say(Math.Abs(up - at) < 0.5, $"{name}: woke at {Cal.Clock(up)}, wanted {Cal.Clock(at)}, rest {p.Rest:0.00}. {w.Woken}"); Say(!w.InBed && p.Pose != Pose.Sleep, "on their feet again");
        }
        void Down() { foreach (var s in w.PlanOf(home).Spots) if (s.Kind == Spot.Bed) { Put(w, home, Beside(w.PlanOf(home), home, s.U, s.V, s.Level), s.Level); if (w.SitOnBed() == null) return; } Console.WriteLine("    every bed is taken"); }
        p.Food = 0.11f; Down(); Go(w, 200, () => w.OnEdge); w.SleepUntil(w.Next(7)); Go(w, 3000, () => !w.InBed); Say(!w.InBed && w.Woken.Contains("Hunger"), $"hunger: {w.Woken}");
        p.Food = 1; Down(); Go(w, 200, () => w.OnEdge); w.SleepUntil(w.Next(12)); Go(w, 100); w = World.Unpack(w.Pack()); p = w.Player; Go(w, 3); Say(w.Dozing, "still asleep after saving and loading"); w.Blast(p.X + 30, p.Y); Go(w, 1); Say(!w.Dozing, $"a blast: {w.Woken}"); Go(w, 60, () => !w.InBed);
        // somebody else's bed
        w = New(file); p = w.Player; w.Me.RoomAt = -1; var other = w.Buildings.Where(b => b.Kind is BKind.House or BKind.Cabin or BKind.TallHouse && b.Folk.Count > 1 && b.Done && !b.Ruined).First(); bed = w.PlanOf(other).Spots.First(s => s.Kind == Spot.Bed); Put(w, other, Beside(w.PlanOf(other), other, bed.U, bed.V, bed.Level), bed.Level); w.Live = false; Go(w, 2); Say(w.Options().Any(o => o.Act == Act.Sleep), "somebody else's bed can be lain in"); w.SitOnBed(); Go(w, 200, () => w.OnEdge); if (w.OnEdge) { w.SleepUntil(w.Next(22)); p.Food = 1; Go(w, 30); Go(w, 9000, () => !w.Dozing && p.Pose != Pose.Sleep); Console.WriteLine($"    ended at {Cal.Clock(w.Time)}: {w.Woken}"); }
    }

    /// <summary>Stands wherever one can stand near it and sees whether it can be opened from there.</summary>
    static bool Offer(World w, Building b, int i) { var pl = w.PlanOf(b); var f = pl.Items[i]; foreach (var q in Enumerable.Range(1, b.W * 2).SelectMany(x => Enumerable.Range(1, b.D * 2).Select(y => new Vector2(x / 2f + 0.25f, y / 2f + 0.25f))).Where(q => !pl.Blocked(f.Level, q.X, q.Y) && MathF.Abs(q.X - f.U) < f.W / 2 + 1 && MathF.Abs(q.Y - f.V) < f.D / 2 + 1).OrderBy(q => Vector2.Distance(q, new(f.U, f.V)))) { Put(w, b, q, f.Level); if (w.Options().Any(o => o.Act == Act.Search && o.Id == i)) return true; } return false; }

    static void Loot(string file)
    {
        var w = New(file); int looked = 0, hid = 0; var homes = 0; var none = new List<string>(); int wrong = 0, cut = 0, with = 0; long tin = 0; var kinds = new Dictionary<string, (int n, int full)>(); var per = new Dictionary<BKind, (int n, long worth)>();
        foreach (var b in w.Buildings)
        {
            if (b.Ruined || b.Project >= 0 || !Specs.IsHome(b.Kind)) continue; homes++; var pl = w.PlanOf(b); var sum = new int[Goods.N]; long cash = 0; var full = 0; long worth = 0; for (var i = 0; i < pl.Items.Count; i++) { var (goods, c) = w.Inside(b, i); foreach (var (g, n) in goods) { sum[(int)g] += n; worth += (long)Goods.Of(g).Price * n; } cash += c; if (goods.Count > 0 || c > 0) full++; if (pl.Items[i].Kind is Furn.Dresser or Furn.Trunk or Furn.Cabinet or Furn.Shelf or Furn.Bed) { var k = pl.Items[i].Kind.ToString(); var v = kinds.GetValueOrDefault(k); kinds[k] = (v.n + 1, v.full + (goods.Count > 0 || c > 0 ? 1 : 0)); } }
            if (full == 0) none.Add(b.Kind.ToString()); else with++; if (w.MyPlace(b)) continue; for (var i = 0; i < Goods.N; i++) { var held = b.Biz != null ? World.Free(b, (G)i) : b.Stock[i]; if (sum[i] > held) wrong++; } if (cash > b.Tin + (b.Biz == null ? 0 : Math.Min(b.Biz.Till / 3, 4000))) wrong++; tin += b.Tin; var z = per.GetValueOrDefault(b.Kind); per[b.Kind] = (z.n + 1, z.worth + worth + cash);
            // nothing new may stand in the way
            var door = new Vector2(b.DoorU, 0.75f); foreach (var s in pl.Spots) if (s.Level == 0) { var path = pl.Walk(0, door, new(s.U, s.V)); var last = path.Count > 1 ? path[^2] : door; if (Vector2.Distance(path[^1], new(s.U, s.V)) > 0.1f || path.Count > 1 && Vector2.Distance(last, new(s.U, s.V)) > 1.9f) { cut++; Console.WriteLine($"    {b.Kind} {b.Id}, {b.W} by {b.D}: {s.Kind} at {s.U:0.0} {s.V:0.0}, last free step {last.X:0.0} {last.Y:0.0}; trunk {string.Join(" ", pl.Items.Where(f => f.Kind is Furn.Trunk or Furn.Shelf or Furn.Desk).Select(f => $"{f.Kind} {f.U:0.0} {f.V:0.0}"))}"); } }
            for (var l = 1; l < pl.Levels; l++) { var head = new Vector2(Layout.StairU, pl.Head + 0.4f); foreach (var s in pl.Spots) if (s.Level == l) { var path = pl.Walk(l, head, new(s.U, s.V)); var last = path.Count > 1 ? path[^2] : head; if (Vector2.Distance(path[^1], new(s.U, s.V)) > 0.1f || Vector2.Distance(last, new(s.U, s.V)) > 1.9f && path.Count < 3) { cut++; Console.WriteLine($"    {b.Kind} {b.Id}, {b.W} by {b.D}: {s.Kind} upstairs at {s.U:0.0} {s.V:0.0} on {l}, {path.Count} steps, last {last.X:0.0} {last.Y:0.0}"); } } }
            for (var i = 0; i < pl.Items.Count; i++) { var f = pl.Items[i]; if (f.Kind is not (Furn.Dresser or Furn.Trunk or Furn.Cabinet or Furn.Shelf or Furn.Desk)) continue; looked++; var ok = Offer(w, b, i); if (!ok) { hid++; Console.WriteLine($"    {b.Kind} {b.Id}: the {f.Kind} at {f.U:0.0} {f.V:0.0} on {f.Level} cannot be opened from anywhere"); } }
        }
        Say(hid == 0, $"{looked} cupboards, {hid} of them out of reach"); Say(wrong == 0, $"{homes} homes: nothing is in two places ({wrong})"); Say(cut == 0, $"{cut} places out of reach from the door"); Say(with > homes * 0.75f, $"{with} have something in them; empty: {string.Join(", ", none.GroupBy(x => x).Select(g => $"{g.Count()} {g.Key}"))}"); foreach (var (k, v) in kinds) Console.WriteLine($"    {k}: {v.n}, {v.full} with something in"); foreach (var (k, v) in per) Console.WriteLine($"    {k}: {v.n} homes, {Goods.Money(v.worth / v.n)} worth each"); Books(w);
        for (var d = 0; d < 3; d++) { Go(w, 14400); Console.WriteLine($"    day {w.Day}: {Goods.Money(w.Buildings.Sum(b => b.Tin))} in {w.Buildings.Count(b => b.Tin > 0)} tins"); } Say(w.Buildings.Sum(b => b.Tin) > 1000, "people put money by"); Books(w);
    }

    static void Theft(string file)
    {
        var w = New(file); var p = w.Player; Go(w, 1500); w.Live = false;
        var b = w.Buildings.Where(x => x.Kind is BKind.House or BKind.TallHouse or BKind.Cabin && x.Done && !x.Ruined && x.Folk.Count > 0 && !w.MyPlace(x) && !w.People.Any(q => q.Alive && !q.IsPlayer && q.In == x.Id)).OrderByDescending(x => Enumerable.Range(0, w.PlanOf(x).Items.Count).Max(i => w.Inside(x, i).goods.Count)).First(); b.Tin += 500; p.Money -= Math.Min(p.Money, 500); w.Ledger.MoneyIn += 500 - Math.Min(500, 2500 - p.Money > 0 ? 500 : 0); w.Settled(); var pl = w.PlanOf(b); var got = 0; long cash = 0; var asked = 0; Console.WriteLine($"    nobody is home at {w.NameOf(b)}");
        for (var i = 0; i < pl.Items.Count; i++)
        {
            var (goods, c) = w.Inside(b, i); if (goods.Count == 0 && c == 0) continue; var f = pl.Items[i]; p.FoeUntil = -1; Offer(w, b, i); var o = w.Options().FirstOrDefault(x => x.Act == Act.Search); asked++; if (o.Label == null || o.Id != i) { Console.WriteLine($"    {f.Kind}: offered {(o.Label ?? "nothing")}"); if (o.Label == null) { Say(false, $"nothing offered at the {f.Kind}"); continue; } } w.Perform(o); Go(w, 60, () => w.Rummaging != null); if (w.Rummaging is not { } r) { Say(false, $"the {f.Kind} never opened"); continue; } (goods, c) = w.Inside(b, r.Item); Console.WriteLine($"    {o.Label}: {string.Join(", ", goods.Select(g => $"{g.n} {Goods.Name(g.good).ToLowerInvariant()}"))}{(c > 0 ? $", {Goods.Money(c)}" : "")}"); cash += w.TakeCash(); foreach (var (g, n) in goods) got += w.TakeOut(g, n); w.Rummaging = null;
        }
        Say(got > 0, $"took {got} things and {Goods.Money(cash)} out of {asked} places"); Books(w); Say(p.Bounty == 0, "nobody saw it"); Say(b.Missed > 0, $"{Goods.Money(b.Missed)} worth is gone"); var ev = w.Events.Count; Put(w, b, new(b.DoorU, 1), 0); p.In = -1; p.X = p.LastX = b.DoorOut.X; p.Y = p.LastY = b.DoorOut.Y; w.Ledger.MoneyIn += 0; Go(w, 14400, () => b.Missed == 0); var e = w.Events.Skip(ev).FirstOrDefault(x => x.Kind == Ev.Theft && x.Place == b.Id); Say(e != null, $"found out: {e?.Text}"); var case_ = e != null && w.Cases.Contains(e.Id); Say(case_ || w.T(b.Town) == null, "the law has been told"); Books(w);
        // and with somebody looking on
        w = New(file); p = w.Player; Go(w, 1200); foreach (var x in w.Buildings.Where(x => x.Kind is BKind.House or BKind.Cabin or BKind.TallHouse && !w.MyPlace(x) && x.Done && !x.Ruined)) { var q = w.People.FirstOrDefault(q => q.Alive && q.In == x.Id && q.Level == 0 && q.Adult(w.Day) && q.Pose != Pose.Sleep); if (q == null) continue; pl = w.PlanOf(x); var k = pl.Items.FindIndex(f => f.Level == 0 && f.Kind is Furn.Trunk or Furn.Shelf or Furn.Cabinet); if (k < 0) continue; Put(w, x, Beside(pl, x, pl.Items[k].U, pl.Items[k].V, 0), 0); q.Dir = MathF.Atan2(p.Y - q.Y, p.X - q.X); if (!w.Sees(q, p)) continue; q.Plan.Clear(); q.NextThink = w.Time + 60; w.Perform(new Option(Act.Search, "", k, 0, 0)); Go(w, 40, () => w.Rummaging != null || w.Busy == null); var c = w.Events.LastOrDefault(y => y.Kind == Ev.Theft && y.Who == 0); Say(c != null, $"{q.Name} looked on: {c?.Text}"); if (c == null) Console.WriteLine($"    rummaging {w.Rummaging != null}, busy {w.Busy}, still there {q.In == x.Id} on {q.Level} asleep {q.Pose == Pose.Sleep}, gang {q.Gang}, sees {w.Sees(q, p)}, doing {q.Doing}, me in {p.In} of {x.Id}"); break; }
    }

    static void Arms(string file)
    {
        var w = New(file); var p = w.Player; w.Live = false; Go(w, 600); var b = w.Buildings.First(x => x.Kind == BKind.Gunsmith && x.Done && x.Biz is { Closed: false }); foreach (var g in Goods.Guns) Console.WriteLine($"    {Goods.Name(g)}: {b.Stock[(int)g]} in stock, {Goods.Money(w.Ask(b, g))}"); p.Money += 20000; w.Ledger.MoneyIn += 20000; w.Settled(); var first = new[] { G.Derringer, G.Sharps }; foreach (var g in first) Say(w.Bespeak(b, g) == null, $"ordered a {Goods.Name(g).ToLowerInvariant()}"); Say(w.Bespeak(b, G.Sharps) != null, "not twice"); Books(w); var day = w.Time; Go(w, 14400 * 6, () => w.Me.Orders.All(o => o.Ready)); Say(w.Me.Orders.All(o => o.Ready), $"ready after {(w.Time - day) / 1440:0.0} days"); Say(w.Collect(b) == 2 && p.Inv[(int)G.Sharps] == 1 && p.Inv[(int)G.Derringer] == 1, "collected"); Books(w); w = World.Unpack(w.Pack()); Books(w);
        foreach (var g in Goods.Guns) { w.ImportGood(w.Player.Inv, g, 1); w.ImportGood(w.Player.Inv, Armoury.Feed(g), 40); var q = w.Player; q.In = -1; q.X = 620; q.Y = 620; w.TakeUp(q, g); q.Drawn = true; q.Cooldown = 0; q.Loaded = 0; w.Reload(q); var t = 0; w.Live = true; while (q.Reloading && t++ < 300) w.MovePlayer(1 / 60f, 1 / 60f); var full = q.Loaded; var shots = 0; for (var i = 0; i < 900 && q.Loaded > 0; i++) { q.Cooldown = MathF.Max(0, q.Cooldown - 1 / 60f); if (w.Shoot(q, 0)) shots++; } Say(shots == World.GunOf(g).mag && full == shots, $"{Goods.Name(g)}: loads in {t / 60f:0.00} s, fires {shots}"); }
    }

    /// <summary>Two days of life: how often a saddled horse is left on somebody's porch, and whether horses ever jump.</summary>
    static void Nags(string file)
    {
        var w = New(file); int seen = 0, porch = 0, jumps = 0; var was = new Dictionary<int, Vector2>(); for (var t = 0; t < 28800; t++)
        {
            w.Tick(); w.Fx.Clear(); foreach (var a in w.Animals) { if (a is not { Dead: false, Kind: Species.Horse }) continue; if (was.TryGetValue(a.Id, out var l) && Vector2.Distance(l, a.Pos) > 4.5f) { jumps++; Console.WriteLine($"    {a.Mood} horse {a.Id} went {Vector2.Distance(l, a.Pos):0.0} m, rider {w.P(a.Rider)?.Doing ?? "none"}"); } was[a.Id] = a.Pos; }
            if (t % 600 != 0) continue; foreach (var a in w.Animals) { if (a is not { Dead: false, Kind: Species.Horse, Rider: < 0 }) continue; seen++; foreach (var b in w.BuildingsNear(a.X, a.Y, 4)) { var q = b.ToLocal(a.X, a.Y); if (b.Spec.Porch && q.X > 0 && q.X < b.W && q.Y < 0 && q.Y > -Shell.PorchDepth(b.Kind)) { porch++; break; } } }
        }
        Say(porch < seen * 0.01f, $"{porch} of {seen} glances found a horse on a porch"); Say(jumps < 5, $"{jumps} leaps of more than four metres in a tick"); Books(w);
    }
}
