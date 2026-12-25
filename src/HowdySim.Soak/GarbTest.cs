using System.Numerics;
using HowdySim.Sim;

/// <summary>Hats, coats, boots and the barber: garb [shop|barber|hats|folk|chain|old] [save].</summary>
static class GarbTest
{
    static int _bad; static void Say(bool ok, string s) { Console.WriteLine((ok ? "  ok   " : "  BAD  ") + s); if (!ok) _bad++; }
    static World New(string file, int seed = 1899) => file != null ? World.Unpack(File.ReadAllBytes(file)) : World.Create(seed, "Cole", "Harlan", false);
    static void Books(World w) { var f = new List<string>(); w.Settle(); var t = w.TotalGoods(); for (var i = 0; i < Goods.N; i++) if (t[i] != w.Ledger.Expected(i)) f.Add($"{(G)i} {t[i]} for {w.Ledger.Expected(i)}"); if (w.TotalMoney() != w.Ledger.ExpectedMoney) f.Add("money"); Say(f.Count == 0, f.Count == 0 ? "the books balance" : "the books are out: " + string.Join(", ", f)); }
    static void Go(World w, int ticks, Func<bool> until = null) { w.Live = false; for (var i = 0; i < ticks && until?.Invoke() != true; i++) { w.Tick(); w.Fx.Clear(); } }
    static Person Keep(World w, Building b) { var p = w.People[b.Biz.Slots.First(s => s.Worker > 0).Worker]; p.In = b.Id; p.Level = 0; var c = w.PlanOf(b).Spots.First(s => s.Kind is Spot.Clerk); var at = b.ToWorld(c.U, c.V); p.X = p.LastX = at.X; p.Y = p.LastY = at.Y; p.Pose = Pose.Stand; p.Plan.Clear(); p.NextThink = w.Time + 60; return p; }
    static void Rich(World w, long m) { w.Player.Money += m; w.Ledger.MoneyIn += m; }
    static void Put(World w, Building b) { var p = w.Player; p.In = b.Id; p.Level = 0; var c = w.PlanOf(b).Spots.First(s => s.Kind is Spot.Customer or Spot.Seat); var at = b.ToWorld(c.U, c.V); p.X = p.LastX = at.X; p.Y = p.LastY = at.Y; w.GridsForTest(); }

    public static int Run(string[] a)
    {
        var what = a.Length > 0 ? a[0] : "all"; var file = a.Skip(1).FirstOrDefault(File.Exists);
        foreach (var (n, f) in new (string, Action<string>)[] { ("shop", Shop), ("barber", Barber), ("hats", Hats), ("folk", Folk), ("chain", Chain), ("old", Old) }) if (what == n || what == "all" && n is not ("chain" or "old")) { Console.WriteLine(n); f(file); }
        Console.WriteLine(_bad == 0 ? "all well" : $"{_bad} wrong"); return _bad;
    }

    static void Shop(string file)
    {
        var w = New(file); Books(w); while (w.Hour < 11 || w.Hour > 15) Go(w, 50); var t = w.Buildings.First(b => b.Kind == BKind.Tailor && b.Biz is { Closed: false }); var p = w.Player; for (var i = 0; i < 400 && (World.Free(t, G.Jacket) == 0 || World.Free(t, G.Hat) == 0 || w.Hour is < 11 or > 15); i++) Go(w, 100); /* the last coat may just have gone */ Keep(w, t); Put(w, t); Say(World.Free(t, G.Hat) > 0 && World.Free(t, G.Jacket) > 0 && World.Free(t, G.Boots) > 0, $"the tailor has {t.Stock[(int)G.Hat]} hats, {t.Stock[(int)G.Jacket]} coats and {t.Stock[(int)G.Boots]} pairs of boots");
        Say(w.Options().Any(o => o.Act == Act.Mirror), "standing at the counter you can try things on"); var was = (p.Hat, p.HatColor); Rich(w, 20000 - p.Money); var till = t.Biz.Till; var plain = w.GarbPrice(t, G.Hat, 1); var top = w.GarbPrice(t, G.Hat, 5); Say(top > plain * 2, $"a plain hat is {Goods.Money(plain)}, a silk one {Goods.Money(top)}");
        var no = w.BuyGarb(t, G.Hat, 7, 4); Say(no == null && p.Hat == 7 && p.HatColor == 4, $"bought a sombrero and put it on {no}"); var c = w.Tidy(); Say(c.Count == 1 && c[0].Good == G.Hat && c[0].Cut == was.Hat && c[0].Tint == was.HatColor && p.Inv[(int)G.Hat] == 1, "the old one is in the bundle"); Say(t.Biz.Till > till, "the money is in the till");
        no = w.Don(c[0]); Say(no == null && p.Hat == was.Hat && w.Tidy().Count == 1 && w.Tidy()[0].Cut == 7, "and can be changed back into"); no = w.BuyGarb(t, G.Jacket, 7, 1); Say(no == null && p.Coat == 7, $"a buffalo coat for {Goods.Money(w.GarbPrice(t, G.Jacket, 7))} {no}"); no = w.BuyGarb(t, G.Boots, 4, 2); Say(no == null && p.Boots == 4, "and moccasins"); w.Doff(G.Boots); Say(p.Boots == 0 && p.Inv[(int)G.Boots] == 2, "taking them off leaves you barefoot"); Books(w);
        var w2 = World.Unpack(w.Pack()); Say(w2.Player.Coat == 7 && w2.Me.Closet.Count == w.Me.Closet.Count && w2.Me.Closet[0].Cut == w.Me.Closet[0].Cut, "all of it is in the save"); Books(w2);
        p.In = -1; p.X = p.LastX = 620; p.Y = p.LastY = 620; w.PutDown(G.Hat, 1); var d = w.Drops[^1]; Say(d.Good == G.Hat && (d.Look & 255) == 7, "put down, it is still a sombrero"); w.GridsForTest(); var o = w.Options().First(q => q.Act == Act.Don); w.Perform(o); Say(p.Hat == 7 && !w.Drops[^1].Gone && (w.Drops[^1].Look & 255) == was.Hat, $"\"{o.Label}\" leaves the other lying there"); o = w.Options().First(q => q.Act == Act.Pick); w.Perform(o); Say(w.Tidy().Exists(r => r.Good == G.Hat && r.Cut == was.Hat), $"\"{o.Label}\" puts it in the bundle, cut and all"); Books(w);
        w.PutDown(G.Hat, 1); p.Money = 0; w.Ledger.MoneyOut += w.Ledger.ExpectedMoney - w.TotalMoney(); Keep(w, t); Put(w, t); Say(w.BuyGarb(t, G.Hat, 1, 1) != null, "no money, no hat");
    }

    static void Barber(string file)
    {
        var w = New(file); while (w.Hour < 11 || w.Hour > 15) Go(w, 50); var b = w.Buildings.FirstOrDefault(q => q.Kind == BKind.Barber && q.Biz is { Closed: false }); Say(b != null, $"{w.Buildings.Count(q => q.Kind == BKind.Barber)} barbers, {(b == null ? "" : b.Biz.Name)}"); if (b == null) return; var p = w.Player; var k = Keep(w, b); Put(w, b); Rich(w, 1000); foreach (var q in w.People) if (q.In == b.Id && q != k && !q.IsPlayer) { q.In = -1; q.Plan.Clear(); } w.GridsForTest();
        Say(w.Options().Any(o => o.Act == Act.Barber), "the chair is offered"); p.Bounty = 3000; var m = p.Money; var cost = World.ShearPrice(p, 8, p.Hair, 6); var no = w.SitDown(b, 8, p.Hair, 6); Say(no == null && w.Busy == Act.Shear, $"you sit down ({no})"); Go(w, 200, () => w.Busy == null); Say(p.HairStyle == 8 && p.Beard == 6 && p.Money == m - cost, $"and get up bald with a long beard, {Goods.Money(cost)} the poorer"); Say(w.Me.Fresh > 0.5f, $"the poster is {w.Me.Fresh:P0} out of date"); p.Bounty = 0; Books(w);
        k.In = -1; Say(w.SitDown(b, 0, 0, 0) != null, "without a barber nobody cuts anything");
    }

    static void Hats(string file)
    {
        var w = New(file); var p = w.Player; p.In = -1; p.X = p.LastX = 620; p.Y = p.LastY = 620; var some = w.People.Where(q => q.Alive && !q.IsPlayer && q.Hat > 0 && q.Adult(w.Day) && !w.IsLaw(q)).Take(6).ToList(); var q0 = some[0]; q0.In = -1; q0.Level = 0; q0.X = q0.LastX = 626; q0.Y = q0.LastY = 620; q0.Plan.Clear(); q0.Riding = q0.Driving = -1; q0.Pose = Pose.Stand; var hat = q0.Hat; w.GridsForTest();
        w.Die(q0, 0, "was shot dead"); var d = w.Drops.FindLast(x => x.Good == G.Hat); Say(q0.Hat == 0 && d != null && (d.Look & 255) == hat && Vector2.Distance(new(d.X, d.Y), q0.Pos) is > 1 and < 1.7f && d.X > q0.X, "the hat of the dead rolls away from whoever shot them"); Books(w);
        var q1 = some[1]; q1.In = -1; q1.Level = 0; q1.X = q1.LastX = 640; q1.Y = q1.LastY = 620; q1.Plan.Clear(); q1.Pose = Pose.Stand; q1.Riding = q1.Driving = -1; q1.Food = q1.Rest = 1; hat = q1.Hat; w.GridsForTest(); d = w.Unhat(q1, 0, 5); q1.NextThink = w.Time + 1.2; Say(q1.Hat == 0 && d != null, "a hat blows off"); q1.Health = 100; q1.Bleed = 0; Go(w, 260, () => q1.Hat > 0); Say(q1.Hat == hat && d.Gone, $"and its owner runs after it ({q1.Doing})"); Books(w);
        /* shots over the head */
        var q2 = some[2]; q2.In = -1; q2.Level = 0; q2.X = q2.LastX = 630; q2.Y = q2.LastY = 630; q2.Plan.Clear(); q2.Pose = Pose.Stand; q2.Riding = q2.Driving = -1; q2.Health = 100; w.GridsForTest(); w.Bullets.Add(new Bullet { X = 624, Y = 630, Z = w.StandHeight(630, 630, -1, 0) + 1.86f * w.SizeOf(q2), DX = 1, Left = 20, Damage = 40, By = 0, In = -1 }); for (var i = 0; i < 6; i++) w.TickBulletsForTest(); Say(q2.Hat == 0 && q2.Health >= 100, $"an inch high takes the hat and nothing else (health {q2.Health:0})"); Say(w.Drops.FindLast(x => x.Good == G.Hat && !x.Gone) is { } h2 && h2.X > 630, "it flies on past them");
        var many = w.Drops.Count(x => x.Good == G.Hat && !x.Gone); foreach (var x in w.Drops) if (x.Good == G.Hat) x.Born = w.Time - 1440 * 30; w.Player.JailUntil = -1; var day = w.Day; while (w.Day == day) Go(w, 100); Go(w, 200); Say(w.Drops.Count(x => x.Good == G.Hat && !x.Gone && w.Time - x.Born > 1440 * 12) == 0, $"{many} old hats rot away"); Books(w);
    }

    static void Folk(string file)
    {
        var w = New(file); var a = w.People.Where(q => q.Alive && q.Adult(w.Day)).ToList(); Say(a.All(q => q.Boots > 0), "nobody grown starts out barefoot"); Console.WriteLine("       hats: " + string.Join(", ", a.GroupBy(q => q.Hat).OrderByDescending(g => g.Count()).Select(g => $"{Garb.Hats[g.Key].Name.ToLowerInvariant()} {g.Count()}"))); Console.WriteLine("       coats: " + string.Join(", ", a.GroupBy(q => q.Coat).OrderByDescending(g => g.Count()).Select(g => $"{Garb.Coats[g.Key].Name.ToLowerInvariant()} {g.Count()}"))); Console.WriteLine("       boots: " + string.Join(", ", a.GroupBy(q => q.Boots).Select(g => $"{Garb.Boots[g.Key].Name.ToLowerInvariant()} {g.Count()}")));
        Say(a.Select(q => q.Hat).Distinct().Count() >= 9, "nearly every kind of hat is about"); foreach (var q in a.Take(3)) Console.WriteLine("       " + q.Name + " " + World.Attire(q)); var baby = w.People.Where(q => q.Age(w.Day) < 3).ToList(); Say(baby.All(q => q.Hat == 0 && q.Boots == 0), $"{baby.Count} babies without a hat");
    }

    static void Chain(string file)
    {
        var w = New(file); var d0 = w.Day; Books(w); var sold = 0; var cuts = 0; var bare = 0; while (w.Day < d0 + 6) { w.Tick(); foreach (var f in w.Fx) if (f.Kind == Fxk.Snip) cuts++; w.Fx.Clear(); }
        foreach (var g in Garb.All) Console.WriteLine($"       {Goods.Name(g)}: made {w.Ledger.Made[(int)g]}, by rail {w.Ledger.Imported[(int)g]}, worn out {w.Ledger.Used[(int)g]}, away {w.Ledger.Exported[(int)g]}; on shelves {w.Buildings.Sum(b => b.Stock[(int)g])}");
        Say(w.Ledger.Made[(int)G.Hat] > 0 && w.Ledger.Made[(int)G.Boots] > 0, "hats and boots are made here"); bare = w.People.Count(q => q.Alive && q.Adult(w.Day) && q.Boots == 0); Say(bare < 14, $"{bare} grown people are barefoot"); foreach (var b in w.Buildings.Where(q => q.Kind == BKind.Barber)) Console.WriteLine($"       {b.Biz.Name}, {w.T(b.Town).Name}: till {Goods.Money(b.Biz.Till)}, closed {b.Biz.Closed}"); var shorn = w.People.Count(q => q.Alive && q.Shorn > d0); Say(shorn > 8, $"{shorn} people have been to the barber's"); Books(w); _ = sold; _ = cuts;
    }

    static void Old(string file)
    {
        var w = World.Unpack(File.ReadAllBytes(file)); Books(w); Say(w.People.All(q => q == null || q.Skill.Length == (int)Trade.Count), "everybody has a line for the new trade"); Say(w.Player.Boots > 0, $"you are {World.Attire(w.Player)}"); var d0 = w.Day; while (w.Day < d0 + 18 && !w.Buildings.Any(b => b.Kind == BKind.Barber)) { w.Tick(); w.Fx.Clear(); } Console.WriteLine($"       founded on day {w.Day - d0}"); Books(w); var n = w.Buildings.Count(b => b.Kind == BKind.Barber); Say(n > 0, $"{n} barbers ({w.Projects.Count(q => !q.Done && w.B(q.Building).Kind == BKind.Barber)} being built)"); foreach (var g in Garb.All) Console.WriteLine($"       {Goods.Name(g)}: on shelves {w.Buildings.Sum(b => b.Stock[(int)g])}, made {w.Ledger.Made[(int)g]}, by rail {w.Ledger.Imported[(int)g]}");
    }
}
