using System.Numerics;
using HowdySim.Sim;

/// <summary>Land, farms and the animals on them: plot [start|buy|farm|night|give|rail|hand|rich|poor|old|tills] [seed] [save].</summary>
static class PlotTest
{
    static int _bad; static void Say(bool ok, string s) { Console.WriteLine((ok ? "  ok   " : "  BAD  ") + s); if (!ok) _bad++; }
    static int _seed = 1899; static string _file;
    static World New() { var w = _file != null ? World.Unpack(File.ReadAllBytes(_file)) : World.Create(_seed, "Cole", "Harlan", false); w.Live = false; return w; }
    static void Go(World w, int ticks, Action each = null) { for (var i = 0; i < ticks; i++) { w.Player.Food = w.Player.Rest = 1; w.Tick(); w.Fx.Clear(); each?.Invoke(); } }
    static void Until(World w, float hour) { do Go(w, 50); while (MathF.Abs(w.Hour - hour) > 0.1f); }
    static bool Books(World w) { var bad = 0; w.Settle(); var goods = w.TotalGoods(); for (var g = 0; g < Goods.N; g++) if (goods[g] != w.Ledger.Expected(g)) { bad++; Console.WriteLine($"         {Goods.Name((G)g)} {goods[g]} instead of {w.Ledger.Expected(g)}"); } if (w.TotalMoney() != w.Ledger.ExpectedMoney) { bad++; Console.WriteLine($"         money off by {w.TotalMoney() - w.Ledger.ExpectedMoney}"); } return bad == 0; }
    static IEnumerable<Building> Farms(World w) => w.Buildings.Where(b => b.Kind == BKind.Farm && b.Done && !b.Ruined);
    static string Stock(World w, Building b) => string.Join(" ", new[] { Species.Cow, Species.Pig, Species.Sheep, Species.Chicken }.Where(k => w.Head(b.Id, k) > 0).Select(k => $"{w.Head(b.Id, k)} {World.Call(k, w.Head(b.Id, k))}"));

    public static int Run(string[] a)
    {
        var what = a.Length > 0 ? a[0] : "all"; _file = a.Skip(1).FirstOrDefault(File.Exists); foreach (var x in a.Skip(1)) if (int.TryParse(x, out var n)) _seed = n;
        foreach (var (n, f) in new (string, Action)[] { ("start", Start), ("buy", Buy), ("farm", Farm), ("night", Nights), ("give", Give), ("rail", Rail), ("hand", Hand), ("rich", Rich), ("poor", Poor), ("old", Old), ("tills", Tills), ("down", Down), ("site", Site), ("clear", Clearing), ("sale", Sale), ("freight", Freight) }) if (what == n || what == "all") { Console.WriteLine($"-- {n}"); f(); }
        Console.WriteLine(_bad == 0 ? "all well" : $"{_bad} wrong"); return _bad;
    }

    /// <summary>Finishes a building out of thin air, with the books put right afterwards.</summary>
    static Building Ready(World w, BKind k, int x, int y) { if (w.Stake(k, x, y, 2) is { } no) { Say(false, $"{k}: {no}"); return null; } var b = w.Buildings[^1]; w.Complete(b); w.Settled(); return b; }
    static bool Free(World w, Building b, int x0, int y0) { for (var y = y0; y < y0 + b.WY; y++) for (var x = x0; x < x0 + b.WX; x++) if (w.Cost(y * World.Row + x, false) < 0) return false; return true; }

    /// <summary>Calling off a site, and taking down a house, by hired hands and by one's own.</summary>
    static void Down()
    {
        var (w, p) = Bought(60); if (p == null) return; w.SetUse(p, PlotUse.Home); int x = p.X0 + 20, y = p.Y0 + 14; var had = w.Player.Money; Console.WriteLine($"       {w.Stake(BKind.House, x, y, 2)}"); var b = w.Buildings[^1]; w.HireBuilders(w.Projects[b.Project], 60000); Console.WriteLine($"       {w.Scrap(b)}"); Say(b.Razed && w.Player.Money == had && w.OnPlot(p) == 0, "called off before the first nail: gone at once, and every cent back"); Say(w.AreaFree(x, y, b.WX, b.WY, mine: true) && w.StakeCheck(BKind.House, x, y, 2) == null, "the ground is free again"); Say(Books(w), "the books balance");
        w.Stake(BKind.House, x, y, 2); b = w.Buildings[^1]; var pr = w.Projects[b.Project]; w.HireBuilders(pr, w.EstimateCost(BKind.House, b.Town) * 2); var px = w.Player.Pos; w.Player.X = 40; w.Player.Y = 40; var t = 0; while (pr.Progress < 0.3f && t++ < 90) Go(w, 1440); Say(pr.Progress is >= 0.3f and < 1, $"built {pr.Progress * 100:0}% after {t / 10f} days"); had = w.Player.Money; var put = pr.Budget; Console.WriteLine($"       {w.Scrap(b)}"); Say(w.Falling(b) && w.Player.Money >= had + put && !w.Hauls.Exists(h => h.To == b.Id && h.State is HaulState.Waiting or HaulState.Taken or HaulState.Carried), $"work stopped, {Goods.Money(w.Player.Money - had)} back of {Goods.Money(put)}, nothing more on its way"); Say(Books(w), "the books balance"); Say(w.SellPlot(p) != null && !p.Sold, "the land office does not take it yet");
        w = World.Unpack(w.Pack()); p = w.Plots[^1]; b = w.B(b.Id); Say(w.Falling(b) && w.Projects[b.Project].From > 0.25f, "survives saving"); w.HireBuilders(w.Projects[b.Project], w.ScrapCost(b)); t = 0; while (!b.Razed && t++ < 60) Go(w, 1440); Say(b.Razed, $"hired hands had it down after {t / 10f} days"); var lie = w.Drops.Where(d => !d.Gone && p.Holds(d.X, d.Y)).GroupBy(d => d.Good).Select(g => $"{g.Sum(d => d.N)} {g.Key}").ToList(); Say(lie.Count > 0, $"stacked on the ground: {string.Join(", ", lie)}"); Say(Books(w), "the books balance"); Say(w.OnPlot(p) == 0 && w.StakeCheck(BKind.House, x, y, 2) == null, $"the plot is empty and can be built on: {w.StakeCheck(BKind.House, x, y, 2)}");
        b = Ready(w, BKind.House, x, y); if (b == null) return; Say(b.Done && w.Player.Home == b.Id, "a new house stands on the same spot"); w.Player.Money += 700; w.Ledger.MoneyInitial += 700; b.Tin = 700; w.Player.Money -= 700; had = w.Player.Money; Say(!Free(w, b, x, y), "nobody walks through it"); Console.WriteLine($"       {w.Scrap(b)}"); Say(w.Player.Money == had + 700 && w.Player.Home == -1, "what was in the tin is back in the purse"); Say(w.LeaveIt(b) is { } s && b.Done, $"second thoughts: {w.B(b.Id).Spec.Name} stands"); w.Scrap(b); pr = w.Projects[b.Project];
        w.Player.In = -1; w.Player.X = b.DoorOut.X; w.Player.Y = b.DoorOut.Y; Go(w, 3); var o = w.Options().FirstOrDefault(q => q.Act == Act.Build); Say(o.Act == Act.Build, $"standing before it: {string.Join(" | ", w.Options().Select(q => q.Label))}"); t = 0; while (!b.Razed && t++ < 4000) { if (t % 40 == 1) w.Perform(new Option(Act.Build, "", pr.Id, 0, 0)); Go(w, 10); } Say(b.Razed, $"taken down by hand in {t / 1440f:0.0} days"); Say(Books(w), "the books balance"); Say(Free(w, b, x, y), "one can walk where it stood");
        w = World.Unpack(w.Pack()); p = w.Plots[^1]; Say(w.B(b.Id).Razed && Free(w, b, x, y) && w.BuildingAt(x + 3, y + 3) == null, "still gone after loading"); had = w.Player.Money; w.SellPlot(p); Say(p.Sold && w.Player.Money > had, $"and the land office takes the plot back for {Goods.Money(w.Player.Money - had)}"); Go(w, 14400); Say(Books(w), "the books balance a day later");
    }

    /// <summary>What becomes of a site from day to day: what is ordered, what is on its way, and who is at work.</summary>
    static void Site()
    {
        var (w, p) = Bought(60); if (p == null) return; w.SetUse(p, PlotUse.Home); int x = p.X0 + 20, y = p.Y0 + 14; Console.WriteLine($"       {w.Stake(BKind.House, x, y, 2)}"); var b = w.Buildings[^1]; var pr = w.Projects[b.Project]; w.HireBuilders(pr, w.EstimateCost(BKind.House, b.Town) * 2); w.Player.X = 40; w.Player.Y = 40; var town = w.T(b.Town); Console.WriteLine($"       {town.Name}, {town.Pop} people, {Vector2.Distance(b.Center, new(town.CX, town.CY)):0} m out; the player has {Goods.Money(w.Player.Money)}, the site {Goods.Money(pr.Budget)}");
        for (var d = 0; d < 10 && pr.Progress < 0.3f; d++) { Go(w, 14400); Console.WriteLine($"       day {d + 1}, {w.Sky.Temp:0} degrees: {pr.Progress * 100:0}% built, {Goods.Money(pr.Budget)} left; here {string.Join(" ", b.Spec.Cost.Select(q => $"{b.Stock[(int)q.Good] + pr.Used[(int)q.Good]}/{q.N} {q.Good}"))}; hauls {string.Join(" ", w.Hauls.Where(h => h.To == b.Id).Select(h => $"{h.Qty}{h.Good}:{h.State}"))}; at it {w.People.Count(q => q.Alive && q.Plan.Exists(z => z.K == Step.Build && z.A == b.Id))}; {string.Join(", ", w.People.Where(q => q.Alive && q.Town == town.Id && w.SlotOf(q)?.Trade == Trade.Carpenter).Take(5).Select(q => $"{q.First} {q.Doing}"))}"); }
    }

    /// <summary>A whole farm cleared away.</summary>
    static void Clearing()
    {
        var (w, p) = Bought(); if (p == null) return; w.SetUse(p, PlotUse.Farm); var b = Ready(w, BKind.Farm, p.X0 + 32, p.Y0 + 4); if (b == null) return; w.LayField(p.X0 + 4, p.Y0 + 30, 14, 14, Crop.Vegetables); w.LayPen(p.X0 + 40, p.Y0 + 32, 26, 20); var barn = Ready(w, BKind.Barn, p.X0 + 56, p.Y0 + 4); if (barn == null) return; w.Fund(b, 40000); w.Player.X = 40; w.Player.Y = 40; Go(w, 14400 * 2); Say(w.ScrapCheck(b) != null, $"the farmhouse waits its turn: {w.ScrapCheck(b)}"); Console.WriteLine($"       {b.Folk.Count} live there, {b.Biz.Slots.Count(s => s.Worker >= 0)} work there, {w.OnPlot(p)} things on the plot");
        Console.WriteLine($"       {w.ClearPlot(p)}"); Say(!w.Fields.Exists(f => f.Farm == b.Id) && !w.Pens.Exists(q => q.Farm == b.Id), "fields and pens are given up"); Say(w.Falling(b) && w.Falling(barn), "the house and the barn are to come down"); Say(!w.People.Exists(q => q.Alive && (q.Home == b.Id || q.Job == b.Id)), "nobody lives or works there any more"); foreach (var q in new[] { b, barn }) w.HireBuilders(w.Projects[q.Project], w.ScrapCost(q)); var t = 0; while (w.OnPlot(p) > 0 && t++ < 100) Go(w, 1440); Say(w.OnPlot(p) == 0, $"empty after {t / 10f} days"); Say(Books(w), "the books balance"); w.SellPlot(p); Say(p.Sold, "and sold");
    }

    /// <summary>A house and a farm sold as they stand.</summary>
    static void Sale()
    {
        var (w, p) = Bought(); if (p == null) return; w.SetUse(p, PlotUse.Farm); var b = Ready(w, BKind.Farm, p.X0 + 32, p.Y0 + 4); if (b == null) return; var bare = w.WorthOf(b); w.LayField(p.X0 + 4, p.Y0 + 30, 14, 14, Crop.Vegetables); w.Fund(b, 30000); w.Player.X = 40; w.Player.Y = 40; Go(w, 14400); var worth = w.WorthOf(b); Say(worth > bare, $"worth {Goods.Money(bare)} bare, {Goods.Money(worth)} with a field; the land cost {Goods.Money(p.Paid)}"); Console.WriteLine($"       {w.OfferUp(b, worth)}"); var had = w.Player.Money; var day = 0; while (b.Ask > 0 && day++ < 30) Go(w, 14400); Say(b.Owner != 0 && p.Sold && w.Player.Money > had, $"sold after {day} days to {w.P(b.Owner)?.Name ?? "a company"} for {Goods.Money(w.Player.Money - had)}, till and all"); Say(w.Fields.Count(f => f.Farm == b.Id) == 1 && b.Biz is { Closed: false }, "the farm goes on under its new owner"); Say(Books(w), "the books balance"); Go(w, 14400 * 3); Say(Books(w), "and three days later");
        w = World.Unpack(w.Pack()); w.Player.Money += 500000; w.Ledger.MoneyInitial += 500000; var t = w.Towns.Where(q => q.Pop > 30).OrderByDescending(q => q.Wealth).First(); b = w.Buildings.Find(q => q.Town == t.Id && q.Kind == BKind.House && q.Done && q.Folk.Count == 0) ?? w.Buildings.Find(q => q.Town == t.Id && q.Kind == BKind.House && q.Done); w.BuyPlace(b); Console.WriteLine($"       a house in {t.Name}: {w.OfferUp(b, w.WorthOf(b) * 7 / 10)}"); had = w.Player.Money; day = 0; while (b.Ask > 0 && day++ < 40) Go(w, 14400); Say(b.Owner != 0, $"the house in town went after {day} days for {Goods.Money(w.Player.Money - had)}"); Say(Books(w), "the books balance");
    }

    /// <summary>What a new world begins with.</summary>
    static void Start()
    {
        var w = New(); var barns = w.Buildings.Where(b => b.Kind == BKind.Barn).ToList(); foreach (var b in Farms(w)) Console.WriteLine($"       {b.Biz.Name}: till {Goods.Money(b.Biz.Till)}, {w.Fields.Count(f => f.Farm == b.Id)} fields, pens {string.Join(" ", w.Pens.Where(p => p.Farm == b.Id).Select(p => $"{p.W}x{p.H} {w.InPen(p.Id):0}/{p.Space}"))}, {Stock(w, b)}, {(w.BarnOf(b.Id) != null ? "barn" : "no barn")}, hay {b.Stock[(int)G.Hay]}");
        Say(w.Pens.Count >= 2 && barns.Count >= 1, $"{Farms(w).Count()} farms, {w.Pens.Count} pens, {barns.Count} barns"); Say(barns.All(b => w.B(b.Farm)?.Kind == BKind.Farm), "every barn belongs to a farm");
        var off = w.Animals.Count(x => x != null && x.Pen >= 0 && !w.Pens[x.Pen].Holds(x.X, x.Y)); Say(off == 0, $"{w.Animals.Count(x => x != null && x.Pen >= 0)} animals stand in their pens, {off} outside");
        var over = 0; foreach (var p in w.Pens) { foreach (var b in w.Buildings) if (p.X0 - 1 < b.X0 + b.WX && b.X0 < p.X0 + p.W + 1 && p.Y0 - 1 < b.Y0 + b.WY && b.Y0 < p.Y0 + p.H + 1) over++; foreach (var f in w.Fields) if (p.X0 - 1 < f.X0 + f.NX * 2 && f.X0 < p.X0 + p.W + 1 && p.Y0 - 1 < f.Y0 + f.NY * 2 && f.Y0 < p.Y0 + p.H + 1) over++; } Say(over == 0, $"{over} pens overlap a house or a field");
        foreach (var p in w.Pens) { var way = w.FindPath(w.B(p.Farm).DoorOut, p.Center); var barn = w.BarnOf(p.Farm); var night = barn == null ? null : w.FindPath(barn.DoorOut, p.Center); Say(way != null && (barn == null || night != null), $"pen {p.Id}: gate {(way == null ? "cut off" : $"{way.Count} steps from the house")}{(barn == null ? "" : night == null ? ", barn cut off" : $", {night.Count} from the barn")}"); }
        Say(Books(w), "the books balance"); var c = World.Unpack(w.Pack()); Say(c.Pens.Count == w.Pens.Count && c.Animals.Count(x => x?.Pen >= 0) == w.Animals.Count(x => x?.Pen >= 0) && c.Buildings.Count(b => b.Kind == BKind.Barn && b.Farm >= 0) == barns.Count, "pens, animals and barns survive saving");
    }

    /// <summary>Open ground near the farming town, big enough for a farm.</summary>
    static (int x, int y)? Ground(World w, int size, int far = 420)
    {
        (int, int)? best = null; var bd = float.MaxValue; foreach (var t in w.Towns.Where(t => t.Pop > 0)) for (var r = t.Zone; r < far; r += 12) for (var k = 0; k < 32; k++) { int x = (int)(t.CX + MathF.Cos(k * MathF.Tau / 32) * r) - size / 2, y = (int)(t.CY + MathF.Sin(k * MathF.Tau / 32) * r) - size / 2; if (r >= bd || w.PlotCheck(x, y, size, size) != null || !w.AreaFree(x, y, size, size)) continue; float lo = 1e9f, hi = -1e9f; for (var j = 0; j < 5; j++) for (var i = 0; i < 5; i++) { var z = w.HeightAt(x + size * i / 4f, y + size * j / 4f); lo = Math.Min(lo, z); hi = Math.Max(hi, z); } if (hi - lo > 5) continue; var rock = 0; for (var j = 0; j < size; j += 2) for (var i = 0; i < size; i += 2) if ((Soil)w.Ground[(y + j) * World.Row + x + i] is Soil.Rock or Soil.Desert) rock++; if (rock > 0) continue; bd = r; best = (x, y); }
        return best;
    }

    static (World w, Plot p) Bought(int size = 76)
    {
        var w = New(); w.Player.Money += 900000; w.Ledger.MoneyInitial += 900000; if (Ground(w, size) is not { } g) { Say(false, "no room for a plot anywhere"); return (w, null); } w.Player.X = g.x + 3; w.Player.Y = g.y + 3; w.Player.In = -1; if (w.BuyPlot(g.x, g.y, size, size) is { } no) { Say(false, no); return (w, null); } return (w, w.Plots[^1]);
    }

    static void Buy()
    {
        var w = New(); w.Player.Money += 900000; w.Ledger.MoneyInitial += 900000; if (Ground(w, 76) is not { } g) { Say(false, "no room for a plot anywhere"); return; } var had = w.Player.Money; var price = w.PlotPrice(g.x, g.y, 76, 76); var no = w.BuyPlot(g.x, g.y, 76, 76); Say(no == null && w.Player.Money == had - price, $"bought {World.Acreage(76 * 76)} for {Goods.Money(price)} {no}"); var p = w.Plots[^1];
        Say(w.BuyPlot(g.x + 10, g.y + 10, 40, 40) != null, $"not twice: {w.PlotCheck(g.x + 10, g.y + 10, 40, 40)}"); var t = w.Towns[0]; Say(w.PlotCheck((int)t.CX - 20, (int)t.CY - 20, 40, 40) is { } why, $"not in the middle of town: {w.PlotCheck((int)t.CX - 20, (int)t.CY - 20, 40, 40)}");
        Say(w.StakeCheck(BKind.Farm, p.X0 + 30, p.Y0 + 30, 0) is { } first, $"use comes first: {w.StakeCheck(BKind.Farm, p.X0 + 30, p.Y0 + 30, 0)}"); w.SetUse(p, PlotUse.Home); Say(w.StakeCheck(BKind.Farm, p.X0 + 30, p.Y0 + 30, 0) != null && w.StakeCheck(BKind.House, p.X0 + 30, p.Y0 + 30, 0) == null, $"a home is no farm: {w.StakeCheck(BKind.Farm, p.X0 + 30, p.Y0 + 30, 0)}");
        w.SetUse(p, PlotUse.Trade); Say(w.StakeCheck(BKind.Store, p.X0 + 30, p.Y0 + 30, 0) == null && w.StakeCheck(BKind.House, p.X0 + 30, p.Y0 + 30, 0) != null, $"a shop lot takes shops: {w.StakeCheck(BKind.House, p.X0 + 30, p.Y0 + 30, 0)}"); w.SetUse(p, PlotUse.Farm); Say(w.StakeCheck(BKind.Barn, p.X0 + 30, p.Y0 + 30, 0) is { } h, $"the house comes before the barn: {w.StakeCheck(BKind.Barn, p.X0 + 30, p.Y0 + 30, 0)}"); Say(w.LayField(p.X0 + 5, p.Y0 + 5, 8, 8) is { } f1, $"and before the field: {w.LayField(p.X0 + 5, p.Y0 + 5, 8, 8)}");
        Say(w.LandPrice(p.X0 + 30, p.Y0 + 30, BKind.Farm) == 0, "the ground under the house is paid for already"); Say(w.SellPlot(p) is { } back && p.Sold, "an empty plot can be given back"); Say(Books(w), "the books balance");
    }

    /// <summary>How long goods lie at the seller before somebody carts them off, and what becomes of the oldest loads.</summary>
    static void Freight()
    {
        System.Threading.Tasks.Parallel.ForEach(new[] { 1, 7, 42 }, seed =>
        {
            var w = World.Create(seed, "Cole", "Harlan", false); w.Player.X = 40; w.Player.Y = 40; Go(w, 14400 * 10); int Age(Haul h) => (int)((w.Time - h.Made) / 1440); var wait = w.Hauls.Where(h => h.State == HaulState.Waiting).ToList(); var old = wait.Where(h => Age(h) >= 3).OrderByDescending(Age).ToList(); var text = "";
            foreach (var h in old.Take(8)) text += $"\n         {h.Qty} {h.Good} from {w.NameOf(w.B(h.From))} to {w.NameOf(w.B(h.To))}, {Age(h)} days, {System.Numerics.Vector2.Distance(w.B(h.From).Center, w.B(h.To).Center):0} m, tried {h.Tries} times{(h.Far ? ", by rail" : "")}{(h.Player ? ", for the player" : "")}"; lock (typeof(PlotTest)) { Console.WriteLine($"       land {seed}: {w.Hauls.Count} loads, {wait.Count} wait, {old.Count} of them for three days or more{text}"); Say(old.Count <= w.Hauls.Count / 5, $"loads do not lie about for days in land {seed}"); }
        });
    }

    /// <summary>The whole way: a plot, a farmhouse built by hired hands, a field, a pen, and people who come to live and work there.</summary>
    static void Farm()
    {
        var (w, p) = Bought(); if (p == null) return; w.SetUse(p, PlotUse.Farm); Console.WriteLine($"       {w.Stake(BKind.Farm, p.X0 + 32, p.Y0 + 4, 2)}"); var b = w.Buildings[^1]; Say(b.Kind == BKind.Farm && b.Biz?.Owner == 0 && b.Project >= 0, "the farmhouse is staked out"); if (b.Kind != BKind.Farm) return; w.HireBuilders(w.Projects[b.Project], w.EstimateCost(BKind.Farm, b.Town) * 2);
        Say(w.LayField(p.X0 + 4, p.Y0 + 30, 14, 14, Crop.Vegetables) is not { } a1, "a field is laid out"); Say(w.LayField(p.X0 + 10, p.Y0 + 34, 8, 8) is { } a2, $"not two on the same ground: {w.LayField(p.X0 + 10, p.Y0 + 34, 8, 8)}"); Say(w.LayPen(p.X0 + 40, p.Y0 + 32, 26, 20) is not { } a3, $"a pen is marked out {w.LayPen(p.X0 + 40, p.Y0 + 32, 26, 20)}"); Console.WriteLine($"       barn: {w.StakeCheck(BKind.Barn, p.X0 + 56, p.Y0 + 4, 2) ?? "may stand here"}");
        w.Stake(BKind.Barn, p.X0 + 56, p.Y0 + 4, 2); var barn = w.Buildings[^1]; Say(barn.Kind == BKind.Barn && barn.Farm == b.Id, "and the barn belongs to the farm"); w.HireBuilders(w.Projects[barn.Project], w.EstimateCost(BKind.Barn, b.Town) * 2); w.Player.X = 40; w.Player.Y = 40;
        var f = w.Fields[^1]; var n = w.Pens[^1]; var given = false; var days = 0; for (; days < 18; days++) { Go(w, 14400); if (b.Done && !given) { given = true; b.Biz.Till += 20000; w.Player.Money -= 20000; } Console.WriteLine($"       day {w.Day}: house {(b.Done ? "done" : $"{w.Projects[b.Project].Progress:0%}")}, barn {(barn.Done ? "done" : $"{w.Projects[barn.Project].Progress:0%}")}, hands {b.Biz.Slots.Count(s => s.Worker >= 0)}/{b.Biz.Slots.Count}, living there {b.Folk.Count}, sod {f.State.Count(s => s == 2)}/{f.N}, sown {f.State.Count(s => s == 1)}, pen {(n.Done ? "done" : $"{n.Fence}/{n.Round}")}, planks {b.Stock[(int)G.Plank]} ({b.Biz.Coming[(int)G.Plank]} on the way, {b.Biz.Want[(int)G.Plank]} wanted, {w.Buildings.Where(x => x.Biz is { Closed: false } && x.Kind == BKind.Sawmill).Sum(x => x.Stock[(int)G.Plank])} at the mills, {w.Unmet[(int)G.Plank]:0} short), mud {w.Sky.Describe()}, till {Goods.Money(b.Biz.Till)}"); if (n.Done && f.State.Count(s => s == 2) == 0 && barn.Done) break; }
        Say(b.Done, "the house stands"); Say(b.Biz.Slots.Any(s => s.Worker >= 0), "hands have been taken on"); Say(b.Folk.Any(id => w.P(id)?.Job == b.Id), $"{b.Folk.Count(id => w.P(id)?.Job == b.Id)} of them live in the farmhouse"); Say(f.State.Count(s => s == 2) < f.N * 0.7f, "sod is being broken"); Say(n.Done || n.Fence > 10, "the pen is being fenced"); Say(Books(w), "the books balance");
    }

    static void Nights()
    {
        var w = New(); w.Player.X = 40; w.Player.Y = 40; var farms = Farms(w).Where(b => w.BarnOf(b.Id) != null && w.Pens.Exists(p => p.Farm == b.Id)).ToList(); Say(farms.Count > 0, $"{farms.Count} farms with a pen and a barn"); if (farms.Count == 0) return; int[] In() { var l = w.Animals.Where(a => a is { Dead: false } && a.Pen >= 0 && farms.Exists(b => b.Id == a.OwnerBiz)).ToList(); return [l.Count(a => a.Barn >= 0), l.Count(a => a.Barn < 0 && w.Pens[a.Pen].Holds(a.X, a.Y, 0.3f)), l.Count(a => a.Barn < 0 && !w.Pens[a.Pen].Holds(a.X, a.Y, 0.3f))]; }
        for (var d = 0; d < 2; d++) { Until(w, 23.5f); var n = In(); Say(n[0] >= (n[0] + n[1] + n[2]) * 0.6f && n[2] == 0, $"half past eleven at night: {n[0]} in the barn, {n[1]} in the pen, {n[2]} on the way"); if (d == 0) { var c = World.Unpack(w.Pack()); Say(c.Animals.Count(a => a?.Barn >= 0) == w.Animals.Count(a => a?.Barn >= 0), "saved in the middle of the night they are still in the barn"); } var clash = 0; foreach (var g in w.Animals.Where(a => a is { Dead: false, Barn: >= 0 }).GroupBy(a => (a.Barn, a.Stall))) if (g.Count() > 1) clash++; Say(clash <= 1, $"{clash} stalls shared"); Until(w, 9); n = In(); Say(n[0] == 0 && n[2] <= 1, $"nine in the morning: {n[0]} in the barn, {n[1]} in the pen, {n[2]} on the way"); }
        Say(Books(w), "the books balance");
    }

    static void Give()
    {
        var w = New(); w.Player.X = 40; w.Player.Y = 40; long M(G g) => w.Ledger.Made[(int)g]; var milk0 = M(G.Milk); var wool0 = M(G.Wool); var eggs0 = M(G.Eggs); var meat0 = M(G.Meat); var head = w.Animals.Count(a => a is { Dead: false, Pen: >= 0 }); var seen = new Dictionary<string, int>(); var beat = 0; for (var d = 0; d < 7; d++) { Go(w, 14400, () => { if (++beat % 20 == 0) foreach (var p in w.People) if (p.Alive && p.Doing is "milking" or "shearing" or "gathering eggs" or "feeding the animals") seen[p.Doing] = seen.GetValueOrDefault(p.Doing) + 1; }); }
        Say(M(G.Milk) - milk0 > 0, $"{M(G.Milk) - milk0} pails of milk in a week"); Say(M(G.Wool) - wool0 > 0, $"{M(G.Wool) - wool0} fleeces"); Say(M(G.Eggs) - eggs0 > 0, $"{M(G.Eggs) - eggs0} dozen eggs"); Console.WriteLine($"       meat {M(G.Meat) - meat0}, seen {string.Join(", ", seen.Select(s => $"{s.Key} {s.Value}"))}");
        long Used(G g) => w.Ledger.Used[(int)g]; Say(Used(G.Eggs) > 0 && Used(G.Milk) > 0, $"eaten: {Used(G.Eggs)} eggs, {Used(G.Milk)} milk; wool woven {Used(G.Wool)}"); foreach (var b in Farms(w)) if (w.Pens.Exists(p => p.Farm == b.Id)) Console.WriteLine($"       {b.Biz.Name}: {Stock(w, b)}, food {w.Animals.Where(a => a is { Dead: false } && a.OwnerBiz == b.Id && a.Pen >= 0).Select(a => a.Food).DefaultIfEmpty().Average():0.00}, hay {b.Stock[(int)G.Hay]}, milk {b.Stock[(int)G.Milk]} eggs {b.Stock[(int)G.Eggs]} wool {b.Stock[(int)G.Wool]}, till {Goods.Money(b.Biz.Till)}");
        var now = w.Animals.Count(a => a is { Dead: false, Pen: >= 0 }); Say(now > head * 0.7f, $"{now} animals in the pens, {head} a week ago"); Say(Books(w), "the books balance");
    }

    /// <summary>A farm of the player's own, ready made, for the tests that begin with one.</summary>
    static (World w, Building b, Paddock n) Mine()
    {
        var w = New(); w.Player.Money += 2000000; w.Ledger.MoneyInitial += 2000000; var b = Farms(w).Where(b => w.Pens.Exists(p => p.Farm == b.Id)).OrderBy(b => w.InPen(w.Pens.Find(p => p.Farm == b.Id).Id)).First(); w.Player.X = b.Front.X; w.Player.Y = b.Front.Y; w.Player.In = -1; b.ForSale = true; Console.WriteLine($"       {w.BuyPlace(b)}"); Say(b.Biz.Owner == 0 && w.Plots.Count > 0, $"{b.Biz.Name} is bought, with {w.Plots.Count} deeds"); b.Biz.Till += 30000; w.Player.Money -= 30000; return (w, b, w.Pens.Find(p => p.Farm == b.Id));
    }

    static void Rail()
    {
        var (w, b, n) = Mine(); var before = w.Head(b.Id, Species.Pig); foreach (var o in Farms(w)) if (o != b) foreach (var a in w.Animals) if (a != null && a.OwnerBiz == o.Id && a.Kind == Species.Pig) a.BornDay = w.Day; var said = w.BuyHead(b, Species.Pig, 2); Console.WriteLine($"       {said}"); var d = w.Droves.LastOrDefault(); Say(d != null, "two pigs are ordered"); if (d == null) return; Console.WriteLine($"       {(d.State == 3 ? "by rail" : "from a neighbour")}"); var trail = 0; for (var i = 0; i < 5 && d.State != 2; i++) { Go(w, 14400, () => { if (d.State == 1) trail++; }); w.Player.X = 40; w.Player.Y = 40; Console.WriteLine($"       day {w.Day} {w.Hour:0.0}: state {d.State}, hand {w.P(d.Hand)?.Name} {w.P(d.Hand)?.Doing}"); }
        Say(d.State == 2, $"they are home, driven for {trail / 600f:0} minutes"); var pigs = w.Animals.Where(a => a is { Dead: false, Kind: Species.Pig } && a.OwnerBiz == b.Id).ToList(); Say(pigs.Count >= before + 1, $"{pigs.Count} pigs, {pigs.Count(a => w.Pens[a.Pen].Holds(a.X, a.Y, 0.3f) || a.Barn >= 0)} of them where they belong"); Say(Books(w), "the books balance");
    }

    static void Hand()
    {
        var (w, b, n) = Mine(); var p = w.Player; w.CountBeasts(); var gate = n.Gate - n.Out * 3; string Has(Act a) { foreach (var o in w.Options()) if (o.Act == a) return o.Label; return null; } bool Do(Act a) { foreach (var o in w.Options()) if (o.Act == a) { w.Perform(o); return true; } return false; } void Wait(int k) { for (var i = 0; i < k && w.Busy != null; i++) Go(w, 1); }
        Until(w, 10); var beast = w.Animals.Find(a => a is { Dead: false } && a.Pen == n.Id && a.Kind is Species.Cow or Species.Sheep) ?? w.Animals.Find(a => a is { Dead: false } && a.Pen == n.Id); beast.Yield = 1; if (beast.Kind == Species.Cow) beast.Female = true; p.X = beast.X + 1; p.Y = beast.Y; Say(Has(Act.Tend) != null || beast.Kind == Species.Pig, $"beside a {beast.Kind}: {Has(Act.Tend)}"); if (beast.Kind != Species.Pig && Do(Act.Tend)) { Wait(200); Say(beast.Yield < 1 && p.Inv[(int)G.Milk] + p.Inv[(int)G.Wool] > 0, $"in the bag: {p.Inv[(int)G.Milk]} milk, {p.Inv[(int)G.Wool]} wool"); }
        foreach (var a in w.Animals) if (a != null && a.Pen == n.Id) a.Food = 0.3f; p.X = gate.X; p.Y = gate.Y; b.Stock[(int)G.Hay] += 30; w.Ledger.Made[(int)G.Hay] += 30; Say(Has(Act.Fodder) != null, $"they are hungry: {Has(Act.Fodder)}"); if (Do(Act.Fodder)) { Wait(200); Say(w.Animals.Where(a => a is { Dead: false } && a.Pen == n.Id).Average(a => a.Food) > 0.4f, "and have been fed"); }
        var k = Species.Sheep; foreach (var o in Farms(w)) if (o != b && w.Head(o.Id, Species.Pig) > 5) k = Species.Pig; var said = w.BuyHead(b, k, 1); Console.WriteLine($"       {said}"); var d = w.Droves.LastOrDefault(); if (d == null) { Say(false, "nothing bought"); return; } if (d.State == 3) { Console.WriteLine("       comes by rail"); for (var i = 0; i < 4 && d.State == 3; i++) Go(w, 7200); } Say(d.State == 0, "it stands ready to be fetched"); if (d.State != 0) return;
        foreach (var s in b.Biz.Slots) if (w.P(s.Worker) is { } hand) hand.Plan.RemoveAll(q => q.K == Step.Drove); d.Hand = -1; var beasts = w.Animals.Where(a => a is { Dead: false } && a.Drove == d.Id).ToList(); p.X = beasts[0].X + 1; p.Y = beasts[0].Y; Say(Has(Act.Lead) != null, $"offered: {Has(Act.Lead)}"); Do(Act.Lead); Say(d.State == 1 && d.Hand == 0, "they fall in behind"); if (beasts[0].Pen >= 0) { }
        var way = w.FindPath(p.Pos, w.Whither(d), false, 200000); Say(way != null, $"{way?.Count} steps home"); if (way == null) return; var far = 0f; var walked = 0f; for (var i = 0; i < way.Count && d.State == 1; i++) for (var g = 0; g < 200 && d.State == 1; g++) { var q = way[i] - p.Pos; if (q.Length() < 0.4f) break; var v = Vector2.Normalize(q) * Math.Min(q.Length(), 3 * World.Dt); p.X += v.X; p.Y += v.Y; walked += v.Length(); Go(w, 1); if (walked > 40) far = Math.Max(far, beasts.Where(a => !a.Dead).Select(a => Vector2.Distance(a.Pos, p.Pos)).DefaultIfEmpty().Max()); }
        Say(d.State == 2, $"home after {walked:0} metres, never more than {far:0} metres behind"); Go(w, 600); Say(beasts.All(a => a.Dead || w.Pens[a.Pen].Holds(a.X, a.Y, 0.4f) || a.Barn >= 0 || a.Way != null), "and through the gate"); said = w.SellHead(b, beasts[0].Kind, 1); Console.WriteLine($"       {said}"); Say(w.Droves[^1] != d, "one is sold again"); Say(Books(w), "the books balance");
    }

    static void Tills()
    {
        var w = New(); w.Player.X = 40; w.Player.Y = 40; for (var d = 0; d < 9; d++) { Go(w, 14400); Console.WriteLine($"       day {w.Day}: {string.Join("  ", Farms(w).Select(b => $"{(b.Biz.Closed ? "x" : "")}{b.Biz.Till / 100}$/{w.FieldsOf(b.Id)}f/{w.Pens.Count(p => p.Farm == b.Id)}p/{w.Head(b.Id)}h"))}"); } foreach (var e in w.Events.Where(e => e.Kind == Ev.Land || e.Kind == Ev.Trade).TakeLast(14)) Console.WriteLine($"       {e.Text}"); Say(Books(w), "the books balance");
    }

    static void Rich()
    {
        var w = New(); w.Player.X = 40; w.Player.Y = 40; var b = Farms(w).First(b => !w.Pens.Exists(p => p.Farm == b.Id)); var f0 = w.FieldsOf(b.Id); for (var d = 0; d < 16 && !w.Pens.Any(p => p.Farm == b.Id && w.Animals.Exists(a => a is { Dead: false } && a.Pen == p.Id && a.Drove < 0)) || d < 8; d++) { if (b.Biz.Till < 40000) { var give = 60000 - b.Biz.Till; b.Biz.Till += give; w.Ledger.MoneyIn += give; } Go(w, 14400); Console.WriteLine($"       day {w.Day}: {w.FieldsOf(b.Id)} fields, pens {string.Join(" ", w.Pens.Where(p => p.Farm == b.Id).Select(p => p.Done ? $"{w.InPen(p.Id):0}/{p.Space}" : $"{p.Fence}of{p.Round}"))}, {Stock(w, b)}, barn {(w.BarnOf(b.Id) != null ? "done" : w.Buildings.Exists(o => o.Kind == BKind.Barn && o.Farm == b.Id) ? "building" : "none")}, droves {string.Join(" ", w.Droves.Where(q => q.To == b.Id).Select(q => q.State))}, {b.Biz.Balk}"); }
        Say(w.Pens.Exists(p => p.Farm == b.Id), "a rich farm marks out a pen"); Say(w.Pens.Exists(p => p.Farm == b.Id && p.Done), "and fences it"); Say(w.Droves.Exists(q => q.To == b.Id), "buys animals"); Say(w.Pens.Any(p => p.Farm == b.Id && w.Animals.Exists(a => a is { Dead: false } && a.Pen == p.Id && a.Drove < 0)), "which come home"); Say(w.FieldsOf(b.Id) > f0 || w.Buildings.Exists(o => o.Kind == BKind.Barn && o.Farm == b.Id), $"and grows: {f0} fields before, {w.FieldsOf(b.Id)} now"); Say(Books(w), "the books balance");
    }

    static void Poor()
    {
        var w = New(); w.Player.X = 40; w.Player.Y = 40; var b = Farms(w).Where(b => w.Pens.Exists(p => p.Farm == b.Id) && w.FieldsOf(b.Id) > 1).OrderByDescending(b => w.Head(b.Id)).FirstOrDefault() ?? Farms(w).First(b => w.Pens.Exists(p => p.Farm == b.Id)); var h0 = w.Head(b.Id); var f0 = w.FieldsOf(b.Id); for (var d = 0; d < 10; d++) { if (b.Biz.Till > 600) { w.Ledger.MoneyOut += b.Biz.Till - 600; b.Biz.Till = 600; } Go(w, 14400); Console.WriteLine($"       day {w.Day}: {w.FieldsOf(b.Id)} fields, {w.Fields.Count(f => f.Farm == b.Id && f.Sale > 0)} for sale, {Stock(w, b)}, droves {string.Join(" ", w.Droves.Where(q => q.From == b.Id).Select(q => q.State))}, {(b.Biz.Closed ? "closed" : "open")}"); }
        Say(w.Droves.Exists(q => q.From == b.Id) && w.Head(b.Id) < h0, $"a poor farm sells animals: {h0} before, {w.Head(b.Id)} now"); Say(w.FieldsOf(b.Id) < f0 || w.Fields.Exists(f => f.Farm == b.Id && f.Sale > 0) || f0 < 2 || w.Head(b.Id) > 8, $"then land: {f0} fields before, {w.FieldsOf(b.Id)} now"); foreach (var e in w.Events.Where(e => e.Kind is Ev.Land or Ev.Trade).TakeLast(8)) Console.WriteLine($"       {e.Text}"); Say(Books(w), "the books balance");
    }

    static void Old()
    {
        if (_file == null) { Say(false, "needs a save"); return; } var w = New(); Say(w.Pens.Count == 0, $"an old world, {Farms(w).Count()} farms, no pens"); Go(w, 14400); Say(true, "a day has passed"); Say(Books(w), "the books balance"); var c = World.Unpack(w.Pack()); Say(c.Buildings.Count == w.Buildings.Count, "saved and loaded again");
    }
}
