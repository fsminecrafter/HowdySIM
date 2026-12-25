using System.Numerics;
using HowdySim.Sim;

/// <summary>Rounds, holsters and the gunsmith's bench: arms [rounds|holster|bench|heads|old|shelf] [save].</summary>
static class ArmsTest
{
    static int _bad; static void Say(bool ok, string what) { Console.WriteLine($"  {(ok ? "ok " : "BAD")} {what}"); if (!ok) _bad++; }
    static World New(string file) => file != null ? World.Unpack(File.ReadAllBytes(file)) : World.Create(1899, "Cole", "Harlan", false);
    static void Books(World w) { var f = new List<string>(); w.Settle(); var t = w.TotalGoods(); for (var i = 0; i < Goods.N; i++) if (t[i] != w.Ledger.Expected(i)) f.Add($"{(G)i} {t[i]} for {w.Ledger.Expected(i)}"); if (w.TotalMoney() != w.Ledger.ExpectedMoney) f.Add("money"); Say(f.Count == 0, f.Count == 0 ? "the books balance" : "the books are out: " + string.Join(", ", f)); }
    static void Real(World w, float sec) { w.Live = true; for (var i = 0; i < sec * 60; i++) { w.MovePlayer(1 / 60f, 1 / 60f); w.TickBulletsForTest(); } }
    static void Field(World w) { var p = w.Player; p.In = -1; p.X = p.LastX = 620; p.Y = p.LastY = 620; p.Plan.Clear(); p.JailUntil = -1; }

    public static int Run(string[] a)
    {
        var what = a.Length > 0 ? a[0] : "all"; var file = a.Skip(1).FirstOrDefault(File.Exists); foreach (var (n, f) in new (string, Action<string>)[] { ("rounds", Rounds), ("holster", Holsters), ("bench", Bench), ("heads", Heads), ("old", Old), ("shelf", Shelf) }) if (what == n || what == "all" && n != "shelf") { Console.WriteLine(n); f(file); } Console.WriteLine(_bad == 0 ? "all well" : $"{_bad} BAD"); return _bad == 0 ? 0 : 1;
    }

    static void Rounds(string file)
    {
        var w = New(file); var p = w.Player; Field(w); foreach (var g in Goods.Rounds) if (p.Inv[(int)g] > 0) w.ExportGood(p.Inv, g, p.Inv[(int)g]); foreach (var g in new[] { G.Bandolier, G.Broad }) if (p.Inv[(int)g] > 0) w.ExportGood(p.Inv, g, p.Inv[(int)g]);
        var b = w.Buildings.First(x => x.Kind == BKind.Gunsmith && x.Done && x.Biz is { Closed: false }); foreach (var g in Goods.Rounds) w.ImportGood(b.Stock, g, 900); p.Money += 100000; w.Ledger.MoneyIn += 100000; w.Settled();
        Say(w.Sell(b, p, G.Shells, 50) == 20 && w.Sell(b, p, G.Shells, 1) == 0, $"without a bandolier {p.Inv[(int)G.Shells]} shells fit"); Say(w.Sell(b, p, G.Slugs, 50) == 20, "and twenty slugs beside them"); w.ImportGood(p.Inv, G.Bandolier, 1); w.Sell(b, p, G.Shells, 400); Say(p.Inv[(int)G.Shells] == 200, $"a bandolier takes {p.Inv[(int)G.Shells]}"); w.ImportGood(p.Inv, G.Broad, 1); w.Sell(b, p, G.Shells, 400); Say(p.Inv[(int)G.Shells] == 300, $"a broad one {p.Inv[(int)G.Shells]}"); Books(w);
        w.ImportGood(p.Inv, G.Shotgun, 1); w.TakeUp(p, G.Shotgun); Say(w.Feed(p, G.Shotgun) == G.Shells && p.Loaded == 2, "a shotgun starts with shells in it"); Real(w, 0.5f); var n0 = p.Inv[(int)G.Shells]; var n1 = p.Inv[(int)G.Slugs]; w.Shoot(p, 0); Say(p.Inv[(int)G.Shells] == n0 - 1 && w.Bullets.Count == 6, $"a shell throws {w.Bullets.Count} pellets"); w.Bullets.Clear();
        Say(w.LoadWith(G.Shotgun, G.Slugs) == null && w.Feed(p, G.Shotgun) == G.Slugs, "changed over to slugs"); Real(w, 1.6f); Say(p.Loaded == 2, $"and loaded, {p.Loaded}"); w.Shoot(p, 0); Say(p.Inv[(int)G.Slugs] == n1 - 1 && w.Bullets.Count == 1 && w.Bullets[0].Damage > 60, $"a slug is one ball of {w.Bullets[0].Damage:0} at {w.Bullets[0].Left:0} m"); w.Bullets.Clear();
        Say(w.LoadWith(G.Shotgun, G.Heavy) != null, "rifle cartridges do not go in it"); while (p.Inv[(int)G.Slugs] > 0) { p.Cooldown = 0; if (!w.Shoot(p, 0)) { p.Reloading = false; p.Cooldown = 0; w.Reload(p); p.Reloading = false; } w.Bullets.Clear(); } p.Cooldown = 0; p.Reloading = false; w.Toasts.Clear(); w.Reload(p); Say(w.Feed(p, G.Shotgun) == G.Shells && p.Loaded == 2, "out of slugs, it goes back to shells"); Books(w);
        w = World.Unpack(w.Pack()); Books(w); var worst = ""; foreach (var a in Armoury.Guns) foreach (var r in a.Takes) { var s = World.Stats(a.Id, r, Fit.None, false); worst += $"\n    {Goods.Name(a.Id),-26}{Goods.Name(r),-26}hurt {s.damage * s.pellets,4:0}  reach {s.range,4:0} m  strays {s.spread * 100,5:0.0} cm a metre"; } Console.WriteLine(worst);
    }

    static void Holsters(string file)
    {
        var w = New(file); var p = w.Player; Field(w); w.Hang(G.Count); foreach (var (g, n) in new[] { (G.Revolver, 1), (G.Auto, 1), (G.Broad, 1), (G.NineRev, 60), (G.Nine, 60) }) w.ImportGood(p.Inv, g, n);
        Say(!w.CanHang(G.Auto, G.Revolver), "no second gun without a second holster"); w.ImportGood(p.Inv, G.Holster, 1); Say(w.CanHang(G.Auto, G.Revolver) && !w.CanHang(G.Revolver, G.Revolver), "with one, another gun hangs there, but not the same one twice"); w.Hang(G.Auto); Say(w.OffGun == G.Auto && w.OffIn() == 8, "the pistol hangs there loaded");
        w.ChooseOff(false, G.Revolver); p.Drawn = true; Real(w, 0.5f); Say(p.Weapon == G.Auto && w.Me.Hand == 1 && p.Loaded == 8, "it can be drawn alone"); w.Shoot(p, 0); w.TakeUp(p, G.Revolver); Say(w.OffIn() == 7 && p.Loaded == 6, "each keeps its own count"); w.ChooseOff(true, G.Revolver); p.Drawn = true; Real(w, 0.5f); Say(w.Both && p.Weapon == G.Revolver, "both at once"); w.Bullets.Clear();
        w.Ctl.AimDir = 0; w.Ctl.AimAt = p.Pos + new Vector2(20, 0); void Press(bool r, bool l) { w.Ctl.Fire = r; w.Ctl.FireOff = l; Real(w, 0.03f); w.Ctl.Fire = w.Ctl.FireOff = false; Real(w, 0.03f); } var (a0, b0) = (p.Inv[(int)G.NineRev], p.Inv[(int)G.Nine]); Press(true, false); Say(p.Inv[(int)G.NineRev] == a0 - 1 && p.Inv[(int)G.Nine] == b0, "one button fires the right hand"); Real(w, 0.6f); Press(false, true); Say(p.Inv[(int)G.NineRev] == a0 - 1 && p.Inv[(int)G.Nine] < b0, "the other the left"); Real(w, 0.6f); (a0, b0) = (p.Inv[(int)G.NineRev], p.Inv[(int)G.Nine]); Press(true, true); Say(p.Inv[(int)G.NineRev] < a0 && p.Inv[(int)G.Nine] < b0, "and both together fire both");
        for (var i = 0; i < 40 && (p.Loaded > 0 || w.OffIn() > 0); i++) { Press(true, true); Real(w, 0.5f); } w.Ctl.Reload = true; Real(w, 0.05f); w.Ctl.Reload = false; Real(w, 3); Say(p.Loaded == 6 && w.OffIn() == 8, $"both loaded again, {p.Loaded} and {w.OffIn()}"); w = World.Unpack(w.Pack()); p = w.Player; Say(w.Both && w.OffIn() == 8, "and still so after a save"); Books(w);
        w.ImportGood(p.Inv, G.Revolver, 1); w.TakeUp(p, G.Revolver); w.Hang(G.Revolver); w.ChooseOff(true, G.Revolver); p.Drawn = true; Real(w, 0.5f); Say(w.Both && w.OffGun == G.Revolver, "two of the same kind"); w.ExportGood(p.Inv, G.Revolver, 1); Real(w, 0.1f); Say(!w.Both && p.Weapon == G.Revolver, "one sold: back to one"); w.ExportGood(p.Inv, G.Holster, 1); Real(w, 0.1f); Say(w.OffGun == G.Count, "no holster, no second gun"); Books(w);
    }

    static void Bench(string file)
    {
        var w = New(file); var p = w.Player; var b = w.Buildings.First(x => x.Kind == BKind.Gunsmith && x.Done && x.Biz is { Closed: false }); p.Money += 100000; w.Ledger.MoneyIn += 100000; w.Settled(); foreach (var (g, n) in new[] { (G.Iron, 9), (G.Coal, 9), (G.Scope, 1) }) w.ImportGood(b.Stock, g, n); Say(w.Improve(b, G.Rifle, Fit.Barrel) != null, "nothing to work on yet"); w.ImportGood(p.Inv, G.Rifle, 1); w.ImportGood(p.Inv, G.Revolver, 1);
        foreach (var f in new[] { Fit.Barrel, Fit.Action, Fit.Sight }) { var c = w.FitPrice(b, G.Rifle, f); var m = p.Money; var no = w.Improve(b, G.Rifle, f); Say(no == null && p.Money == m - c, $"{f} for {Goods.Money(c)} {no}"); } Say(w.Improve(b, G.Rifle, Fit.Barrel) != null && w.Improve(b, G.Revolver, Fit.Sight) != null, "not twice, and no telescope on a revolver"); w.Ctl.Aim = true; var s = w.Stats(p, G.Rifle); var z = World.Stats(G.Rifle, w.Feed(p, G.Rifle), Fit.None, true); Say(s.damage > z.damage && s.spread < z.spread * 0.4f && s.range > z.range * 1.3f && s.wait < z.wait, $"hurt {z.damage:0} to {s.damage:0}, reach {z.range:0} to {s.range:0}, strays {z.spread:0.000} to {s.spread:0.000}, again in {z.wait:0.00} to {s.wait:0.00}"); Books(w);
        w = World.Unpack(w.Pack()); p = w.Player; Say(w.FitOf(G.Rifle) == (Fit.Barrel | Fit.Action | Fit.Sight), "kept in the save"); w.ExportGood(p.Inv, G.Rifle, 1); Field(w); Real(w, 0.1f); w.ImportGood(p.Inv, G.Rifle, 1); Say(w.FitOf(G.Rifle) == Fit.None, "gone with the gun"); Books(w);
    }

    static void Heads(string file)
    {
        foreach (var (g, d) in new[] { (G.Revolver, 6f), (G.Revolver, 18f), (G.Rifle, 30f), (G.Sharps, 55f), (G.Snub, 14f) })
        {
            var w = New(file); var p = w.Player; Field(w); var q = w.People.First(o => o.Alive && !o.IsPlayer && o.Adult(w.Day)); w.ImportGood(p.Inv, G.Broad, 1); w.ImportGood(p.Inv, g, 1); w.ImportGood(p.Inv, Armoury.Feed(g), 300); w.TakeUp(p, g); int hits = 0, heads = 0; var n = 200; w.Ctl.Aim = true; w.Ctl.AimAt = p.Pos + new Vector2(d, 0); w.Ctl.Head = q.Id; w.Bloom = 0;
            for (var i = 0; i < n; i++) { q.Health = 1e6f; q.Dead = false; q.Riding = q.Driving = -1; q.Pose = Pose.Stand; q.In = -1; q.Level = 0; q.X = q.LastX = p.X + d; q.Y = q.LastY = p.Y; q.Plan.Clear(); if (i == 0) { q.In = -1; w.RebuildStatics(); } p.Cooldown = 0; p.Loaded = 1; w.Bloom = 0; w.Ctl.AimZ = w.StandHeight(q.X, q.Y, -1, 0) + 1.62f; w.HitHead = false; var h0 = w.HitCount; w.Shoot(p, 0, w.Loose); for (var k = 0; k < 40 && w.Bullets.Count > 0; k++) w.TickBulletsForTest(); if (w.HitCount > h0) { hits++; if (w.HitHead) heads++; } w.Fx.Clear(); } Say(heads > n / 12 && heads < n * 0.95f, $"{Goods.Name(g)} at {d:0} m, aimed at the head: {heads * 100 / n}% in the head, {(hits - heads) * 100 / n}% elsewhere, {(n - hits) * 100 / n}% missed");
        }
    }

    /// <summary>A world saved when there was one cartridge for every gun.</summary>
    static void Old(string file)
    {
        if (file == null) { Console.WriteLine("    needs an old save"); return; } var w = New(file); Books(w); var armed = w.People.Where(p => p.Alive && Goods.IsGun(p.Weapon)).ToList(); var empty = armed.Where(p => World.Rounds(p) == 0).ToList(); Say(empty.Count < Math.Max(3, armed.Count / 5), $"{armed.Count} carry guns, {empty.Count} of them with nothing that fits"); Console.WriteLine("    " + string.Join(", ", Goods.Rounds.Select(g => $"{Goods.Name(g)} {w.TotalGoods()[(int)g]}"))); for (var i = 0; i < 14400; i++) { w.Tick(); w.Fx.Clear(); } Books(w); w = World.Unpack(w.Pack()); Books(w);
    }

    /// <summary>A week, then what the gunsmiths have on their shelves and in their tills.</summary>
    static void Shelf(string file)
    {
        var w = New(file); void Look() { foreach (var b in w.Buildings.Where(x => x.Kind is BKind.Gunsmith or BKind.Leather && x.Biz != null)) Console.WriteLine($"    day {w.Day} {b.Biz.Name}, {w.T(b.Town)?.Name}: {(b.Biz.Closed ? "shut, " : "")}till {Goods.Money(b.Biz.Till)}, " + string.Join(", ", b.Spec.Sells.Select(g => $"{g} {b.Stock[(int)g]}"))); }
        Look(); for (var i = 0; i < 14400 * 7; i++) { w.Tick(); w.Fx.Clear(); } Look(); Books(w); Say(w.Buildings.Any(x => x.Kind == BKind.Gunsmith && x.Biz is { Closed: false }), "there is still a gunsmith in business"); Console.WriteLine("    made/used/in: " + string.Join("  ", Goods.Guns.Concat(Goods.Rounds).Concat([G.Bandolier, G.Broad, G.Holster, G.Scope]).Select(g => $"{g} {w.Ledger.Made[(int)g]}/{w.Ledger.Used[(int)g]}/{w.Ledger.Imported[(int)g]}")));
    }
}
