using System.Numerics;
using HowdySim.Sim;

/// <summary>Mines in the rock: are the tunnels walkable, do men work in them, and what happens when the roof comes down?</summary>
static class MineTest
{
    static int _bad; static void Say(bool ok, string s) { Console.WriteLine((ok ? "  ok   " : "  BAD  ") + s); if (!ok) _bad++; }
    static World New(string file, int seed = 1899) => file != null ? World.Unpack(File.ReadAllBytes(file)) : World.Create(seed, "Cole", "Harlan", false);
    static void Go(World w, int ticks) { w.Live = false; w.Player.Food = 1; for (var i = 0; i < ticks; i++) { w.Tick(); w.Fx.Clear(); w.Toasts.Clear(); } }
    static List<Building> Mines(World w) => w.Buildings.Where(b => Shell.Cave(b.Kind) && b.Done).ToList();
    static bool Books(World w) { var bad = 0; w.Settle(); var goods = w.TotalGoods(); for (var g = 0; g < Goods.N; g++) if (goods[g] != w.Ledger.Expected(g)) { bad++; Console.WriteLine($"         {Goods.Name((G)g)} {goods[g]} instead of {w.Ledger.Expected(g)}"); } var m = w.TotalMoney(); if (m != w.Ledger.ExpectedMoney) { bad++; Console.WriteLine($"         money {m} instead of {w.Ledger.ExpectedMoney}"); } return bad == 0; }
    static void Draw(World w, Building b) { var pl = w.PlanOf(b); for (var j = pl.NV - 1; j >= 0; j--) { var s = "       "; for (var i = 0; i < pl.NU; i++) { float u = (i + 0.5f) / 2, v = (j + 0.5f) / 2; var spot = pl.Spots.FindIndex(q => (int)(q.U * 2) == i && (int)(q.V * 2) == j); s += spot >= 0 ? pl.Spots[spot].Kind.ToString()[0..1] : pl.Rock[j * pl.NU + i] ? "#" : pl.Blocked(0, u, v) ? "x" : "."; } Console.WriteLine(s); } }

    public static int Run(string[] a)
    {
        var what = a.Length > 0 ? a[0] : "all"; var file = a.Skip(1).FirstOrDefault(File.Exists); var seed = a.Skip(1).Select(x => int.TryParse(x, out var n) ? n : 0).FirstOrDefault(x => x > 0); if (seed == 0) seed = 1899;
        foreach (var (n, f) in new (string, Action)[] { ("tunnels", () => Plan(file, seed)), ("work", () => Work(file, seed)), ("fall", () => Fall(file, seed)), ("blast", () => Blast(file, seed)) }) if (what == n || what == "all") { Console.WriteLine(n); f(); }
        Console.WriteLine(_bad == 0 ? "all good" : $"{_bad} BAD"); return _bad;
    }

    static void Plan(string file, int seed)
    {
        var w = New(file, seed); var l = Mines(w); Say(l.Count > 0, $"{l.Count} mines: {string.Join(", ", l.Select(b => $"{b.Biz.Name} {b.W}x{b.D}"))}"); if (l.Count == 0) return; Draw(w, l[0]); if (l.Count > 1) Draw(w, l[^1]);
        foreach (var b in l) { var pl = w.PlanOf(b); var free = pl.Reach(0); bool On(SpotItem s) { for (var y = -1; y <= 1; y++) for (var x = -1; x <= 1; x++) { int i = (int)(s.U * 2) + x, j = (int)(s.V * 2) + y; if (i >= 0 && j >= 0 && i < pl.NU && j < pl.NV && free[(j + 4) * pl.NU + i]) return true; } return false; } var lost = pl.Spots.Where(s => !On(s)).ToList(); var jobs = b.Biz.Slots.Count; var dig = pl.Spots.Count(s => s.Kind == Spot.Work); if (lost.Count > 0 || dig < 4 || pl.Spots.Any(s => pl.Blocked(0, s.U, s.V))) { Say(false, $"{b.Biz.Name}: {lost.Count} places out of reach ({string.Join(", ", lost.Select(s => s.Kind))}), {dig} faces for {jobs} men, blocked: {string.Join(", ", pl.Spots.Where(s => pl.Blocked(0, s.U, s.V)).Select(s => $"{s.Kind} {s.U:0.0},{s.V:0.0}"))}"); Draw(w, b); } }
        Say(true, "looked at the way to every working face"); var hit = l.Where(b => w.Buildings.Any(o => o != b && o.X0 < b.X0 + b.WX && b.X0 < o.X0 + o.WX && o.Y0 < b.Y0 + b.WY && b.Y0 < o.Y0 + o.WY)).ToList(); Say(hit.Count == 0, $"{hit.Count} mines overlap something");
    }

    static void Work(string file, int seed)
    {
        var w = New(file, seed); w.Player.X = 40; w.Player.Y = 40; w.Player.In = -1; var l = Mines(w); var goods = new[] { G.Coal, G.IronOre, G.CopperOre, G.GoldOre }; var was = goods.Select(g => w.Ledger.Made[(int)g]).ToArray(); var inside = new Dictionary<int, int>(); var digging = 0; var lit = 0; var seen = 0; var props = 0; var walk = new Dictionary<int, (Vector2 at, int n)>(); var stuck = 0;
        for (var i = 0; i < 480; i++) { Go(w, 60); foreach (var b in l) { var n = 0; foreach (var p in w.PeopleNear(b.Center.X, b.Center.Y, 20)) if (p.In == b.Id && p.Alive) { n++; if (p.Pose == Pose.Dig) digging++; if (p.Doing == "setting props") props++; if (w.PlanOf(b).Blocked(0, b.ToLocal(p.X, p.Y).X, b.ToLocal(p.X, p.Y).Y)) stuck++; } inside[b.Id] = Math.Max(inside.GetValueOrDefault(b.Id), n); if (n > 0) { seen++; if (b.Lit) lit++; } } }
        Console.WriteLine($"       most men at once: {string.Join(", ", l.Select(b => $"{b.Biz.Name} {inside[b.Id]} of {b.Biz.Slots.Count(s => s.Worker >= 0)}"))}"); Say(l.Count(b => inside[b.Id] >= 2) >= l.Count - 1, "men go down in the morning"); Say(digging > 100, $"seen digging {digging} times, setting props {props} times, standing inside rock {stuck} times"); Say(seen > 0 && lit > seen * 0.85f, $"lanterns lit {100 * lit / Math.Max(1, seen)}% of the time somebody was below");
        for (var k = 0; k < goods.Length; k++) Console.WriteLine($"       {Goods.Name(goods[k])}: {w.Ledger.Made[(int)goods[k]] - was[k]} raised in two days"); Say(w.Ledger.Made[(int)G.Coal] > was[0] + 60 && w.Ledger.Made[(int)G.IronOre] > was[1], "coal and iron come out"); Say(Books(w), "the books balance");
    }

    static void Fall(string file, int seed)
    {
        var w = New(file, seed); w.Player.X = 40; w.Player.Y = 40; w.Player.In = -1; var b = Mines(w).Where(x => x.Kind == BKind.IronMine).First(); for (var i = 0; i < 400 && w.PeopleNear(b.Center.X, b.Center.Y, 20).Count(p => p.In == b.Id) < 3; i++) Go(w, 60); var men = w.PeopleNear(b.Center.X, b.Center.Y, 20).Where(p => p.In == b.Id).ToList(); Say(men.Count >= 2, $"{men.Count} men below at {Cal.Clock(w.Time)}");
        var at = b.ToLocal(men[0].X, men[0].Y); w.CaveIn(b, at.X, at.Y, 1.8f, -1); Draw(w, b); Console.WriteLine("       " + w.Events.Last(e => e.Kind == Ev.Cavein).Text); Say(b.Biz.Fallen > 2000, $"{b.Biz.Fallen:0} minutes of digging"); Say(men.Where(p => p.Alive).All(p => p.In != b.Id || !w.PlanOf(b).Blocked(0, b.ToLocal(p.X, p.Y).X, b.ToLocal(p.X, p.Y).Y)), "nobody alive is left inside the rock");
        var made = w.Ledger.Made[(int)G.IronOre]; var other = w.Buildings.Count(x => x.Kind == BKind.IronMine && x.Done); var left = new HashSet<int>(); for (var i = 0; i < 40; i++) { Go(w, 30); foreach (var p in men) if (p.Alive && p.In != b.Id) left.Add(p.Id); } Say(left.Count > 0, "they got out"); var ore = b.Stock[(int)G.IronOre]; var days = 0; var why = ""; while (b.Biz.Fallen > 0 && days < 9) { Go(w, 14400); days++; if (why == "") why = w.Why(G.Iron) ?? ""; Console.WriteLine($"       day {days}: {b.Biz.Fallen:0} minutes left, {b.Biz.Slots.Count(s => s.Worker >= 0)} men, {b.Stock[(int)G.Log]} logs, {b.Stock[(int)G.Plank]} planks, iron {w.PriceIn(b.Town, G.Iron)}, nails {w.PriceIn(b.Town, G.Nails)}  {w.Why(G.Iron)}"); }
        Say(b.Biz.Fallen <= 0 && b.Falls == null, $"dug clear after {days} days"); if (other == 1) Say(why != "", $"the reason people give: {why}"); var m0 = w.Ledger.Made[(int)G.IronOre]; Go(w, 14400); Say(w.Ledger.Made[(int)G.IronOre] > m0, $"and iron ore comes up again ({w.Ledger.Made[(int)G.IronOre] - m0})"); var again = World.Unpack(w.Pack()); Say(again.PlanOf(again.B(b.Id)).Rock != null, "a saved world keeps its mines"); Say(Books(w), "the books balance");
    }

    static void Blast(string file, int seed)
    {
        var w = New(file, seed); var p = w.Player; var b = Mines(w)[0]; var pl = w.PlanOf(b); var at = b.ToWorld(b.DoorU, 9); w.Explode(new Vector3(at, b.Z + 0.4f), b.Id, 0, 1, 0); Say(b.Falls is { Count: 1 }, $"dynamite in the gallery brings the roof down ({b.Biz.Fallen:0} minutes)"); Say(b.Harm?.F == null && !b.Ruined, "the mountain itself stands"); Say(w.PlanOf(b).Blocked(0, b.DoorU, 9), "the way is blocked");
        b = Mines(w)[1]; at = b.ToWorld(b.DoorU, -0.8f); w.Explode(new Vector3(at, b.Z + 0.4f), -1, 0, 1, 0); Say(b.Falls is { Count: 1 }, "a charge at the mouth shuts it"); var reach = w.PlanOf(b).Reach(0).Count(x => x); Say(w.PlanOf(b).Spots.Any(s => s.Kind == Spot.Work), $"and there is still a place to dig from ({reach} squares open, {w.PlanOf(b).Spots.Count(s => s.Kind == Spot.Work)} places)"); Draw(w, b); Go(w, 600); w.Pack();
    }
}
