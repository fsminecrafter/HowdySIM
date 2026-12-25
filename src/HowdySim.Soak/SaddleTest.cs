using HowdySim.Sim;

/// <summary>What one can carry, and what hangs on the horse: saddle [save].</summary>
static class SaddleTest
{
    static int _bad; static void Say(bool ok, string what) { Console.WriteLine($"  {(ok ? "ok " : "BAD")} {what}"); if (!ok) _bad++; }
    static void Books(World w, string when) { var f = ""; var t = w.TotalGoods(); for (var i = 0; i < Goods.N; i++) if (t[i] != w.Ledger.Expected(i)) f += $" {(G)i} {t[i]} for {w.Ledger.Expected(i)}"; if (w.TotalMoney() != w.Ledger.ExpectedMoney) f += " money"; Say(f == "", $"the books are right {when}{f}"); }
    static void Bare(World w) { foreach (var g in Goods.Guns.Append(G.Holster)) if (w.Player.Inv[(int)g] > 0) w.ExportGood(w.Player.Inv, g, w.Player.Inv[(int)g]); w.Player.Weapon = G.Count; }

    public static int Run(string[] a)
    {
        var file = a.FirstOrDefault(File.Exists); var w = file != null ? World.Unpack(File.ReadAllBytes(file)) : World.Create(1899, "Cole", "Harlan", false); w.Settled(); var p = w.Player; p.In = -1; p.X = p.LastX = 620; p.Y = p.LastY = 620; p.Plan.Clear(); p.JailUntil = -1; Bare(w);
        var shop = w.Buildings.First(x => x.Kind == BKind.Gunsmith && x.Done && x.Biz is { Closed: false }); foreach (var g in Goods.Guns) w.ImportGood(shop.Stock, g, 4); p.Money += 400000; w.Ledger.MoneyIn += 400000;
        Say(w.Sell(shop, p, G.Revolver, 1) == 1 && w.Sell(shop, p, G.Auto, 1) == 1 && w.Sell(shop, p, G.Snub, 1) == 0, "two small guns, and not a third"); Say(w.Sell(shop, p, G.Rifle, 1) == 1 && w.Sell(shop, p, G.Shotgun, 1) == 0, "one long gun, and not a second"); Say(w.NoRoom(G.Snub).Contains("Two small"), w.NoRoom(G.Snub));
        Say(w.Nag == null && w.Sling(0) != null, "without a horse there is nowhere to hang one"); var h = w.AddAnimal(Species.Horse, p.X + 1.5f, p.Y, 400, -1, 0); h.Saddled = true; p.Horse = h.Id; Say(w.Nag == h, "the horse stands beside you");
        w.TakeUp(p, G.Rifle); w.Improve(shop, G.Rifle, Fit.Barrel); var fit = w.FitOf(G.Rifle); Say(w.Sling(0) == null && p.Inv[(int)G.Rifle] == 0 && World.SlungOn(h, 0) == G.Rifle && p.Weapon == G.Count, "the rifle goes in the scabbard and out of the hand"); Books(w, "with a gun on the horse");
        for (var i = 0; i < 40; i++) { w.MovePlayer(1 / 60f, 1 / 60f); w.TickBulletsForTest(); }
        Say(w.Sell(shop, p, G.Shotgun, 1) == 1 && w.Sling(1) == null && w.Sell(shop, p, G.Sharps, 1) == 1, "a shotgun beside it, and room for one more on you"); Say(w.Sling(2) == null && w.Sling(3) == null && w.Armed(true) == 0, "both small guns in the saddlebags"); Say(w.Sling(2) == null && w.Armed(true) == 1, "and one out again");
        w.TakeUp(p, G.Sharps); Say(w.Sling(0) == null && p.Inv[(int)G.Rifle] == 1 && World.SlungOn(h, 0) == G.Sharps && p.Weapon == G.Rifle, "with both places full the two change over"); Say(w.FitOf(G.Rifle) == fit && fit != Fit.None, $"and the new barrel is still on it ({w.FitOf(G.Rifle)})"); Books(w, "after changing over");
        w = World.Unpack(w.Pack()); p = w.Player; h = w.Nag; Say(h != null && World.SlungOn(h, 0) == G.Sharps && World.SlungOn(h, 1) == G.Shotgun, "all of it is there after saving"); w.Mount(p, h); Say(w.Nag == h && w.Sling(2) == null, "and works from the saddle"); w.Dismount(p);
        w.ImportGood(p.Inv, G.Corn, 2); h.Food = 0.3f; Say(w.FeedNag() == null && h.Food > 0.7f && p.Inv[(int)G.Corn] == 1, "it eats the corn"); var n0 = w.Drops.Count(d => !d.Gone); var on = Enumerable.Range(0, 4).Count(i => World.SlungOn(h, i) != G.Count); w.KillAnimal(h, -1); Say(w.Drops.Count(d => !d.Gone) == n0 + on && on > 0 && w.Nag == null, $"a dead horse leaves its {on} guns on the ground"); Books(w, "after that");
        Bare(w); foreach (var g in new[] { G.Revolver, G.Auto, G.Snub, G.Long, G.Rifle, G.Bolt, G.Shotgun }) w.ImportGood(p.Inv, g, 1); var house = w.Buildings.First(b => b.Kind == BKind.House && b.Done && !b.Ruined); p.Home = house.Id; w = World.Unpack(w.Pack()); p = w.Player; Say(w.Armed(true) == 2 && w.Armed(false) == 1, $"an old book with seven guns: {w.Armed(true)} small and {w.Armed(false)} long are left on you"); Books(w, "and the rest hangs at home");
        Console.WriteLine(_bad == 0 ? "saddle: all well" : $"saddle: {_bad} BAD"); return _bad;
    }
}
