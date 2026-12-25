using System.Numerics;
using HowdySim.Sim;

/// <summary>The salvage yard, thrown knives and what people wear: yard [place|word|knives|axe|prizes|chain|old] [save].</summary>
static class YardTest
{
    static int _bad; static void Say(bool ok, string s) { Console.WriteLine((ok ? "  ok   " : "  BAD  ") + s); if (!ok) _bad++; }
    static World New(string file, int seed = 1899) => file != null ? World.Unpack(File.ReadAllBytes(file)) : World.Create(seed, "Cole", "Harlan", false);
    static void Books(World w) { var f = new List<string>(); w.Settle(); var t = w.TotalGoods(); for (var i = 0; i < Goods.N; i++) if (t[i] != w.Ledger.Expected(i)) f.Add($"{(G)i} {t[i]} for {w.Ledger.Expected(i)}"); if (w.TotalMoney() != w.Ledger.ExpectedMoney) f.Add("money"); Say(f.Count == 0, f.Count == 0 ? "the books balance" : "the books are out: " + string.Join(", ", f)); }
    static void Real(World w, float sec) { w.Live = true; for (var i = 0; i < sec * 60; i++) { w.MovePlayer(1 / 60f, 1 / 60f); if (i % 6 == 0) w.TickBulletsForTest(); } }
    static void Field(World w) { var p = w.Player; p.In = -1; p.X = p.LastX = 620; p.Y = p.LastY = 620; p.Plan.Clear(); p.JailUntil = -1; }
    static void Go(World w, int ticks, Func<bool> until = null) { w.Live = false; for (var i = 0; i < ticks && until?.Invoke() != true; i++) { w.Tick(); w.Fx.Clear(); } }
    static Building Yard(World w) => w.Buildings.First(b => b.Kind == BKind.Junk);
    static Person Keep(World w, Building b) { var p = w.People[b.Biz.Slots.First(s => s.Worker > 0).Worker]; p.In = b.Id; p.Level = 0; p.Pose = Pose.Stand; p.Plan.Clear(); return p; }

    public static int Run(string[] a)
    {
        var what = a.Length > 0 ? a[0] : "all"; var file = a.Skip(1).FirstOrDefault(File.Exists); foreach (var (n, f) in new (string, Action<string>)[] { ("place", Place), ("purse", Purse), ("word", Word), ("knives", Knives), ("axe", Axe), ("prizes", Prizes), ("chain", Chain), ("old", Old), ("trace", Trace) }) if (what == n || what == "all" && n is not ("chain" or "old" or "trace")) { Console.WriteLine(n); f(file); } Console.WriteLine(_bad == 0 ? "all well" : $"{_bad} BAD"); return _bad;
    }

    static void Place(string file)
    {
        foreach (var seed in new[] { 1899, 7, 2024 })
        {
            var w = New(file, seed); var ys = w.Buildings.Where(b => b.Kind == BKind.Junk).ToList(); Say(ys.Count is 1 or 2, $"seed {seed}: {ys.Count} yards, {string.Join("; ", ys.Select(b => $"{b.Biz.Name} by {w.T(b.Town).Name}, {Vector2.Distance(b.Center, new(w.T(b.Town).CX, w.T(b.Town).CY)):0} m out"))}");
            foreach (var y in ys) { var s = y.Biz.Slots.Count(q => q.Worker > 0); Say(s > 0 && y.Stock[(int)G.Throw] >= 15 && y.Stock[(int)G.Charge] >= 6 && y.Stock[(int)G.Wire] >= 12 && y.Stock[(int)G.Blaster] > 0 && y.Stock[(int)G.Broadaxe] > 0, $"{s} work there; {string.Join(", ", new[] { G.Throw, G.Broadaxe, G.Dynamite, G.Charge, G.Wire, G.Blaster }.Select(g => $"{y.Stock[(int)g]} {Goods.Name(g).ToLowerInvariant()} at {Goods.Money(w.Ask(y, g))}"))}"); } Books(w);
        }
    }

    /// <summary>However it is done and however often, thirty dollars is all one person is good for.</summary>
    static void Purse(string file)
    {
        var w = New(file); var p = w.Player; Field(w); p.Drawn = false; var at = new Vector2(p.X, p.Y); w.ImportGood(p.Inv, G.Revolver, 1); w.TakeUp(p, G.Revolver); var folk = w.People.Where(o => o.Alive && !o.IsPlayer && o.Adult(w.Day) && o.Gang < 0 && !w.IsLaw(o) && o.Job >= 0).Take(12).ToList();
        void Rich(Person q, long c) { w.Ledger.MoneyIn += c - q.Money; q.Money = c; q.In = -1; q.X = q.LastX = at.X + 1; q.Y = q.LastY = at.Y; q.Brave = 0; q.Plan.Clear(); q.Path = null; w.GridsForTest(); }
        long Search(Person q) { p.Pose = Pose.Stand; var m = p.Money; w.Perform(new Option(Act.Loot, "", q.Id, q.X, q.Y)); for (var i = 0; i < 60 && w.Busy != null; i++) { w.Tick(); w.Fx.Clear(); p.X = at.X; p.Y = at.Y; q.X = at.X + 1; q.Y = at.Y; } return p.Money - m; }
        var a = folk[0]; Rich(a, 50000); var m0 = p.Money; var said = w.Threaten(a); Say(p.Money - m0 == 3000 && a.Money == 47000, $"{a.First} carries $500 and hands over {Goods.Money(p.Money - m0)}: {said}"); m0 = p.Money; said = w.Threaten(a); Say(p.Money == m0, $"the second time nothing: {said}");
        for (var i = 0; i < 40; i++) w.Pickpocket(a); Say(p.Money == m0 && a.Money == 47000, "nor by picking the pocket"); w.Die(a, 0, "was shot"); w.Toasts.Clear(); var got = Search(a); Say(got == 0 && a.Money == 47000, $"nor from the body ({string.Join(" ", w.Toasts)})"); Books(w);
        var b = folk[1]; Rich(b, 9000); m0 = p.Money; for (var i = 0; i < 200; i++) w.Pickpocket(b); Say(p.Money - m0 == 3000 && b.Money == 6000, $"a great many small thefts from {b.First} come to {Goods.Money(p.Money - m0)}, {Goods.Money(b.Money)} stays");
        var c = folk[2]; Rich(c, 100000); w.Die(c, 0, "was shot"); w.Toasts.Clear(); got = Search(c); Say(got == 3000 && c.Money == 97000, $"a body with $1000 on it gives {Goods.Money(got)} ({string.Join(" ", w.Toasts)})"); got = Search(c); Say(got == 0, $"and no more after that");
        var d = folk[3]; Rich(d, 1240); w.Die(d, 0, "was shot"); got = Search(d); Say(got == 1240 && d.Money == 0, $"a poor one gives all there is, {Goods.Money(got)}"); Books(w);
        w = World.Unpack(w.Pack()); Say(w.People[b.Id].Fleeced == 3000 && w.People[c.Id].Fleeced == 3000, "remembered in the save"); m0 = w.Player.Money; for (var i = 0; i < 40; i++) w.Pickpocket(w.People[b.Id]); Say(w.Player.Money == m0, "and still so after loading"); Books(w);
    }

    static void Word(string file)
    {
        var w = New(file); var y = Yard(w); var k = Keep(w, y); var p = w.Player; p.In = y.Id; p.X = k.X + 1; p.Y = k.Y; w.RebuildStatics(); w.GridsForTest(); w.Me.Word = false; var no = w.AskBack(y); Say(no != null, $"a stranger is told: {no}");
        var q = w.People.First(o => o.Alive && o.Gang >= 0); q.In = -1; q.X = p.X; q.Y = p.Y; Say(w.OffersForTest(q, Topic.Word), "somebody in a gang can be asked"); var honest = w.People.First(o => o.Alive && !o.IsPlayer && o.Gang < 0 && o.Honest > 0.6f && o.Adult(w.Day) && w.SlotOf(o)?.Trade != Trade.Bartender); Say(!w.OffersForTest(honest, Topic.Word), "somebody honest cannot");
        var bar = w.People.FirstOrDefault(o => o.Alive && w.SlotOf(o)?.Trade == Trade.Bartender); if (bar != null) { bar.With(0).Like = 0; var m = p.Money; p.Money = 100; w.Ledger.MoneyOut += m - 100; var s = w.SayForTest(bar, Topic.Word); Say(!w.Me.Word, $"a bartender wants paying: {s.Say}"); p.Money += 1000; w.Ledger.MoneyIn += 1000; s = w.SayForTest(bar, Topic.Word); Say(w.Me.Word && p.Money == 900, $"and paid: {s.Say}"); }
        Say(w.AskBack(y) == null, "now the curtain opens"); var law = w.People.First(o => o.Alive && w.IsLaw(o)); law.In = y.Id; law.X = p.X + 2; law.Y = p.Y; law.Pose = Pose.Stand; w.GridsForTest(); no = w.AskBack(y); Say(no != null, $"with a badge in the room: {no}"); Books(w);
        w = World.Unpack(w.Pack()); Say(w.Me.Word, "remembered in the save");
    }

    static void Knives(string file)
    {
        var w = New(file); var p = w.Player; Field(w); w.ImportGood(p.Inv, G.Throw, 12); w.TakeUp(p, G.Throw); p.Drawn = true; Real(w, 0.5f); void Throw(Vector2 at, int head = -1) { w.Ctl.AimAt = at; w.Ctl.AimDir = MathF.Atan2(at.Y - p.Y, at.X - p.X); w.Ctl.Head = head; w.Ctl.AimZ = w.StandHeight(at.X, at.Y, p.In, p.Level) + 1.1f; w.Ctl.Aim = true; w.Bloom = 0; p.Cooldown = 0; w.Ctl.Fire = true; w.MovePlayer(1 / 60f, 1 / 60f); w.Ctl.Fire = false; w.MovePlayer(1 / 60f, 1 / 60f); }
        var n0 = p.Inv[(int)G.Throw]; w.Fx.Clear(); Throw(p.Pos + new Vector2(10, 0)); Say(p.Inv[(int)G.Throw] == n0 - 1 && w.Bullets.Count == 1 && w.Bullets[0].Blade, "a click throws one"); Say(!w.Fx.Any(f => f.Kind is Fxk.Shot), "without a sound anybody would call a shot"); Books(w); var id = w.Drops.Count; for (var i = 0; i < 40 && w.Bullets.Count > 0; i++) w.TickBulletsForTest(); var d = w.Drops.Count > id ? w.Drops[^1] : null; Say(d is { Good: G.Throw, N: 1 }, d == null ? "it vanished" : $"it lands {Vector2.Distance(new(d.X, d.Y), p.Pos):0.0} m off"); Books(w);
        p.X = p.LastX = d.X; p.Y = p.LastY = d.Y; Go(w, 4); Say(d.Gone && p.Inv[(int)G.Throw] == n0, "walking over it picks it up again"); Books(w);
        foreach (var (behind, name) in new[] { (true, "from behind"), (false, "face to face") }) foreach (var dist in new[] { 5f, 10f, 16f })
        {
            int hits = 0, kills = 0; var n = 60; for (var i = 0; i < n; i++) { var q = w.People.Where(o => o.Alive && !o.IsPlayer && o.Adult(w.Day) && o.Gang < 0).Skip(i % 20).First(); var (x0, y0, in0, hp) = (q.X, q.Y, q.In, q.Health); Field(w); p.Inv[(int)G.Throw] += 0; if (p.Inv[(int)G.Throw] == 0) w.ImportGood(p.Inv, G.Throw, 5); if (p.Weapon != G.Throw || !p.Drawn || w.Me.Hand != 0) { w.TakeUp(p, G.Throw); p.Drawn = true; Real(w, 0.5f); } q.Health = 100; q.Pose = Pose.Stand; q.Surrender = 0; q.FoeUntil = -1; q.Riding = q.Driving = -1; q.In = -1; q.Level = 0; q.X = q.LastX = p.X + dist; q.Y = q.LastY = p.Y; q.Dir = behind ? 0 : MathF.PI; q.Plan.Clear(); w.GridsForTest(); var h = w.HitCount; w.HitKilled = false; Throw(q.Pos); for (var k = 0; k < 30 && w.Bullets.Count > 0; k++) w.TickBulletsForTest(); if (w.HitCount > h) { hits++; if (!q.Alive) kills++; } w.Fx.Clear(); if (q.Alive) { q.X = x0; q.Y = y0; q.In = in0; q.Health = hp; q.FoeUntil = -1; q.Bleed = 0; } if (w.People.Count(o => o.Alive) < 60) w = New(file); p = w.Player; }
            Say(hits > n * (dist < 12 ? 0.7f : 0.45f) && (behind ? kills == hits : kills < hits / 2 + 1), $"{name} at {dist:0} m: {hits * 100 / n}% hit, {kills * 100 / Math.Max(1, hits)}% of those fatal");
        }
        Books(w); w = New(file); p = w.Player; Field(w); w.ImportGood(p.Inv, G.Throw, 4); w.TakeUp(p, G.Throw); p.Drawn = true; Real(w, 0.4f); Throw(p.Pos + new Vector2(18, 0)); w = World.Unpack(w.Pack()); Say(w.Drops.Any(o => !o.Gone && o.Good == G.Throw), "a knife in the air when you save lies on the ground when you load"); Books(w);
        // through a shut window and at a wall
        var b = w.Buildings.First(o => o.Kind == BKind.Store && !o.Ruined && o.Project < 0); p = w.Player; p.In = -1; var wall = b.ToWorld(b.W / 2f, b.D + 6); p.X = p.LastX = wall.X; p.Y = p.LastY = wall.Y; Throw(b.ToWorld(b.W / 2f, b.D - 2)); var c = w.Drops.Count; for (var i = 0; i < 30 && w.Bullets.Count > 0; i++) w.TickBulletsForTest(); Say(w.Drops.Count > c && w.Drops[^1].In < 0, $"thrown at the back of the store it stays outside, {w.Drops[^1].Up:0.0} m up the wall"); Books(w);
    }

    static void Axe(string file)
    {
        var w = New(file); var p = w.Player; int Blows(G g) { var b = w.Buildings.First(o => o.Kind == BKind.House && !o.Ruined && o.Project < 0 && !(o.Harm is { Door: < 1 })); if (p.Inv[(int)g] == 0) w.ImportGood(p.Inv, g, 1); w.TakeUp(p, g); p.Drawn = true; p.In = -1; var at = b.ToWorld(b.DoorU, -0.9f); p.X = p.LastX = at.X; p.Y = p.LastY = at.Y; var to = b.ToWorld(b.DoorU, 0.5f); w.Ctl.AimAt = to; w.Ctl.AimDir = MathF.Atan2(to.Y - at.Y, to.X - at.X); w.Ctl.Aim = true; var n = 0; while (n < 40 && !(b.Harm is { Door: <= 0 })) { p.Cooldown = 0; w.SwingForTest(w.Ctl.AimDir); n++; } return n; }
        var a = Blows(G.Tools); var c = Blows(G.Broadaxe); Say(c < a && c <= 4, $"a door takes {a} blows of the axe and {c} of the double-bitted one"); Say(p.Cooldown > 0.7f, "but each of them takes longer"); Books(w);
    }

    static void Prizes(string file)
    {
        var w = New(file); var worn = w.People.Where(o => o.Alive && !o.IsPlayer).ToList(); Console.WriteLine("    " + string.Join(", ", Goods.Prizes.Select(g => $"{worn.Count(o => o.Inv[(int)g] > 0)} of {worn.Count} wear a {Goods.Name(g).ToLowerInvariant()}")) + $"; at home {string.Join(", ", Goods.Prizes.Select(g => w.Buildings.Where(b => b.Folk.Count > 0 && b.Biz == null).Sum(b => b.Stock[(int)g])))}"); var rich = worn.Where(o => o.Money > 40000).ToList(); Say(worn.Count(o => Goods.Prizes.Any(g => o.Inv[(int)g] > 0)) is var sum && sum > worn.Count / 14 && sum < worn.Count / 2, $"{sum} wear something worth taking"); Say(rich.Count == 0 || rich.Count(o => o.Inv[(int)G.GoldWatch] > 0) * 2 > rich.Count, $"{rich.Count(o => o.Inv[(int)G.GoldWatch] > 0)} of {rich.Count} rich ones have gold watches");
        var p = w.Player; var q = worn.First(o => o.Inv[(int)G.GoldWatch] + o.Inv[(int)G.Silver] > 0); q.In = -1; q.X = p.X; q.Y = p.Y; p.In = -1; q.Brave = 0; w.TakeUp(p, G.Revolver); var s = w.Threaten(q); Say(p.Inv[(int)G.GoldWatch] + p.Inv[(int)G.Silver] > 0, $"held up, they hand it over: {s}");
        var y = Yard(w); var k = Keep(w, y); p.In = y.Id; var g0 = p.Inv[(int)G.GoldWatch] > 0 ? G.GoldWatch : G.Silver; var store = w.Buildings.First(b => b.Kind == BKind.Store && b.Biz is { Closed: false }); Say(w.Bid(store, g0) == 0, "the store will not touch it"); var m = p.Money; var bid = w.Bid(y, g0); w.BuyFrom(y, p, g0, 1); Say(bid > 0 && p.Money == m + bid, $"the yard pays {Goods.Money(bid)}"); Say(w.Bid(y, G.GoldWatch) > w.Bid(y, G.GoldBuckle) && w.Bid(y, G.GoldBuckle) > w.Bid(y, G.Silver) && w.Bid(y, G.Silver) > w.Bid(y, G.Buckle), $"gold above silver: {string.Join(", ", Goods.Prizes.Select(g => $"{Goods.Name(g).ToLowerInvariant()} {Goods.Money(w.Bid(y, g))}"))}"); Books(w);
    }

    static void Chain(string file)
    {
        var w = New(file); var y = Yard(w); long sold = 0, shipped = 0; var ped = 0; var bought = new int[Goods.N]; var before = w.People.Sum(o => o.IsPlayer ? 0 : Goods.Prizes.Sum(g => o.Inv[(int)g])); y.Stock[(int)G.Throw] = Math.Min(y.Stock[(int)G.Throw], 6); w.ExportGood(y.Stock, G.Throw, 0); w.Settled(); var lost = w.Ledger.Expected((int)G.Throw) - w.TotalGoods()[(int)G.Throw]; if (lost > 0) { y.Stock[(int)G.Throw] += (int)lost; w.ExportGood(y.Stock, G.Throw, (int)lost); }
        w.ImportGood(y.Stock, G.GoldWatch, 3); var g0 = w.People.First(o => o.Alive && o.Gang >= 0); w.ImportGood(g0.Inv, G.Silver, 1); var ex0 = w.Ledger.Exported[(int)G.GoldWatch]; var low = y.Stock[(int)G.Throw]; for (var d = 0; d < 8; d++) { Go(w, 14400); foreach (var o in w.People) if (o.Doing == "doing business at the yard") ped++; }
        Say(y.Stock[(int)G.Throw] > low, $"knives restocked from {low} to {y.Stock[(int)G.Throw]}, tills {Goods.Money(y.Biz.Till)}{(y.Biz.Closed ? ", but the yard closed" : "")}"); Say(!y.Biz.Closed, "the yard stays in business"); Say(w.Ledger.Exported[(int)G.GoldWatch] > ex0 || y.Stock[(int)G.GoldWatch] < 3, $"{w.Ledger.Exported[(int)G.GoldWatch] - ex0} gold watches gone East, {y.Stock[(int)G.GoldWatch]} left at the yard, {string.Join(", ", w.Buildings.Where(b => b.Kind == BKind.Station).Select(b => b.Stock[(int)G.GoldWatch]))} at the depots"); Say(g0.Inv[(int)G.Silver] == 0 || !g0.Alive, $"the gang's watch {(g0.Alive ? g0.Inv[(int)G.Silver] == 0 ? "was sold" : "is still in a pocket" : "went with its owner")}"); Console.WriteLine($"    worn {before} at first, {w.People.Sum(o => o.IsPlayer ? 0 : Goods.Prizes.Sum(g => o.Inv[(int)g]))} now; stores {string.Join(", ", Goods.Prizes.Select(g => w.Buildings.Where(b => b.Kind == BKind.Store).Sum(b => b.Stock[(int)g])))}"); Books(w);
    }

    static void Trace(string file)
    {
        var w = New(file); var p = w.Player; Field(w); w.ImportGood(p.Inv, G.Throw, 12); w.TakeUp(p, G.Throw); p.Drawn = true; Real(w, 0.5f); var q = w.People.First(o => o.Alive && !o.IsPlayer && o.Adult(w.Day) && o.Gang < 0); q.Health = 100; q.Pose = Pose.Stand; q.Riding = q.Driving = -1; q.In = -1; q.X = p.X + 5; q.Y = p.Y; q.Dir = 0; q.Plan.Clear(); w.GridsForTest();
        w.Ctl.AimAt = q.Pos; w.Ctl.AimDir = 0; w.Ctl.Head = -1; w.Ctl.AimZ = w.StandHeight(q.X, q.Y, -1, 0) + 1.1f; w.Ctl.Aim = true; w.Bloom = 0; p.Cooldown = 0; w.Ctl.Fire = true; w.MovePlayer(1 / 60f, 1 / 60f); w.Ctl.Fire = false; Console.WriteLine($"    me {p.X:0.0} {p.Y:0.0} at {w.StandHeight(p.X, p.Y, -1, 0):0.00}, them {q.X:0.0} {q.Y:0.0} at {w.StandHeight(q.X, q.Y, -1, 0):0.00}, in air {w.Bullets.Count}, ground {w.Ground[World.Idx((int)p.X, (int)p.Y)]}, near {string.Join(",", w.PeopleNear(q.X, q.Y, 0.5f).Select(o => o.Id))}");
        for (var i = 0; i < 20 && w.Bullets.Count > 0; i++) { var b = w.Bullets[0]; Console.WriteLine($"    {b.X:0.00} {b.Y:0.00} {b.Z:0.00} up {b.DZ:0.000}, them {q.X:0.0} {q.Y:0.0} health {q.Health:0}"); w.TickBulletsForTest(); } Console.WriteLine($"    health {q.Health:0}, pose {q.Pose}");
    }

    static void Old(string file)
    {
        if (file == null) { Console.WriteLine("    needs an old save"); return; } var w = New(file); Books(w); Console.WriteLine($"    {w.Buildings.Count(b => b.Kind == BKind.Junk)} yards, {w.People.Count(o => o.Alive && Goods.Prizes.Any(g => o.Inv[(int)g] > 0))} wear something"); for (var d = 0; d < 18; d++) { Go(w, 14400); if (w.Buildings.Any(b => b.Kind == BKind.Junk && b.Done)) { Console.WriteLine($"    a yard on day {d + 1}"); break; } } Say(w.Buildings.Any(b => b.Kind == BKind.Junk) , $"somebody builds a yard: {string.Join("; ", w.Buildings.Where(b => b.Kind == BKind.Junk).Select(b => $"{b.Biz?.Name} {(b.Done ? "standing" : "going up")}"))}"); Books(w); w = World.Unpack(w.Pack()); Books(w);
    }
}
