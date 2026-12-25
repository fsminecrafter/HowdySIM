using System.Numerics;
using HowdySim.Sim;

/// <summary>What happens to prices and tempers when something happens to the people who make things: market [land|climate|hunters|harvest|crowd|why|year] [save].</summary>
static class MarketTest
{
    static readonly string[] Mon = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
    static int _bad; static void Say(bool ok, string s) { Console.WriteLine((ok ? "  ok   " : "  BAD  ") + s); if (!ok) _bad++; }
    static World New(string file, int seed = 1899) => file != null ? World.Unpack(File.ReadAllBytes(file)) : World.Create(seed, "Cole", "Harlan", false);
    static void Go(World w, int ticks) { w.Live = false; w.Player.Food = 1; for (var i = 0; i < ticks; i++) { w.Tick(); w.Fx.Clear(); w.Toasts.Clear(); } }
    static bool Books(World w) { var bad = 0; w.Settle(); var goods = w.TotalGoods(); for (var g = 0; g < Goods.N; g++) if (goods[g] != w.Ledger.Expected(g)) { bad++; Console.WriteLine($"         {Goods.Name((G)g)} {goods[g]} instead of {w.Ledger.Expected(g)}"); } if (w.TotalMoney() != w.Ledger.ExpectedMoney) { bad++; Console.WriteLine($"         money off by {w.TotalMoney() - w.Ledger.ExpectedMoney}"); } return bad == 0; }

    public static int Run(string[] a)
    {
        var what = a.Length > 0 ? a[0] : "all"; var file = a.Skip(1).FirstOrDefault(File.Exists); var days = a.Skip(1).Select(x => int.TryParse(x, out var n) ? n : 0).FirstOrDefault(x => x > 0);
        foreach (var (n, f) in new (string, Action)[] { ("land", () => Land(file)), ("climate", () => Climate(file)), ("hunters", () => Hunters(file, days)), ("harvest", () => Harvest(file, days)), ("crowd", () => Crowds(file)), ("why", () => Why(file, days)), ("flow", () => Flow(file, days, a)), ("year", () => Year(file, days, a.Skip(1).Any(x => x == "trace"))) }) if (what == n || what == "all" && n is not ("year" or "flow")) { Console.WriteLine(n); f(); }
        Console.WriteLine(_bad == 0 ? "all well" : $"{_bad} wrong"); return _bad;
    }

    static float Price(World w, G g) { float s = 0; var n = 0; foreach (var t in w.Towns) if (t.Pop > 0) { s += w.PriceIn(t.Id, g) / (float)Goods.Of(g).Price; n++; } return s / Math.Max(1, n); }
    static float Temper(World w) => w.Towns.Where(t => t.Pop > 0).Average(t => t.Temper);
    static string Line(World w, G[] gs) => string.Join(" ", gs.Select(g => $"{Goods.Name(g)} {Price(w, g):0.00}")) + $" | food {w.FoodDays:0} temper {string.Join(" ", w.Towns.Select(t => $"{t.Temper:0.00}"))} dear {string.Join(" ", w.Towns.Select(t => $"{t.Dear:0.00}"))} purse {string.Join(" ", w.Towns.Select(t => t.Purse / 100))} deer {w.Deer}";

    /// <summary>The same country twice, once with the misfortune and once without, day by day side by side.</summary>
    static readonly Dictionary<G, (float a, float b)> Mean = new(); static (float a, float b) Mood;
    static (World a, World b) Twins(string file, int days, Action<World> harm, params G[] show)
    {
        var a = New(file); var b = New(file); foreach (var w in new[] { a, b }) { w.Player.X = 40; w.Player.Y = 40; w.Player.In = -1; } harm(b); Mean.Clear(); Mood = default;
        for (var d = 0; d < days; d++) { Parallel.Invoke(() => Go(a, 14400), () => Go(b, 14400)); Console.WriteLine($"       day {a.Day}: {Line(a, show)}\n           with it: {Line(b, show)}"); if (d < days / 2) continue; var n = (float)(days - days / 2); foreach (var g in show) { var m = Mean.GetValueOrDefault(g); Mean[g] = (m.a + Price(a, g) / n, m.b + Price(b, g) / n); } Mood = (Mood.a + Temper(a) / n, Mood.b + Temper(b) / n); }
        return (a, b);
    }

    static void Land(string file)
    {
        var w = New(file); var farms = w.Buildings.Count(b => b.Kind == BKind.Farm); var big = w.Fields.Count(f => f.N >= 200); foreach (var t in w.Towns) Console.WriteLine($"       {t.Name}: {w.Buildings.Count(b => b.Town == t.Id && b.Kind == BKind.Farm)} farms, {w.Buildings.Count(b => b.Town == t.Id && b.Kind == BKind.Trapper)} lodges, {w.Buildings.Count(b => b.Town == t.Id && Specs.IsMine(b.Kind))} mines and pits");
        Say(farms >= 6 && big >= w.Fields.Count * 0.7f, $"{farms} farms with {w.Fields.Count} fields, {big} of them large, {w.Fields.Sum(f => f.N)} plots in all"); var lodges = w.Buildings.Where(b => b.Kind == BKind.Trapper).ToList(); Say(lodges.Count >= 4, $"{lodges.Count} hunting lodges with {lodges.Sum(b => b.Biz.Slots.Count(s => s.Worker >= 0))} hunters, and {w.Deer} deer");
        foreach (var f in w.Fields) foreach (var b in w.Buildings) if (b.X0 < f.X0 + f.NX * 2 && b.X0 + b.WX > f.X0 && b.Y0 < f.Y0 + f.NY * 2 && b.Y0 + b.WY > f.Y0) Say(false, $"field {f.Id} lies under {b.Kind} {b.Id}");
    }

    static void Climate(string file)
    {
        var w = New(file); Console.WriteLine("       winters: " + string.Join(" ", Enumerable.Range(1886, 14).Select(y => $"{y}:{w.WinterOf(y):0.00}"))); var hard = 1886; var mild = Enumerable.Range(1887, 40).MinBy(w.WinterOf);
        (float[] t, float snow, int cold) Months(int year) { var x = New(file); x.Time = ((year - Cal.First) * Cal.DaysPerYear + 3 * Cal.DaysPerMonth) * 1440.0; var sum = new float[12]; var snow = 0f; var cold = 0; for (var d = 0; d < 60; d++) { foreach (var _ in x.RainForTest(1)) { } var m = Cal.Month(x.Day - 1); sum[m] += x.Sky.Temp / Cal.DaysPerMonth; snow = Math.Max(snow, x.Mean(q => q.Snow)); if (x.Sky.Temp < 0) cold++; } return (sum, snow, cold); }
        var (a, b) = (default((float[] t, float snow, int cold)), default((float[] t, float snow, int cold))); Parallel.Invoke(() => a = Months(hard), () => b = Months(mild)); string Row(float[] t) => string.Join(" ", Enumerable.Range(6, 10).Select(i => $"{Mon[i % 12]} {t[i % 12]:0}"));
        Console.WriteLine($"       {hard}: {Row(a.t)}  deepest snow {a.snow:0.00}, {a.cold} freezing midnights\n       {mild}: {Row(b.t)}  deepest snow {b.snow:0.00}, {b.cold} freezing midnights"); Say(a.t[0] < b.t[0] - 4 && a.cold > b.cold + 6, "a hard winter is colder and longer than a mild one"); Say(Math.Abs(a.t[7] - b.t[7]) < 5, "their Augusts are alike");
    }

    static void Hunters(string file, int days)
    {
        var (a, b) = Twins(file, days > 0 ? days : 7, w => { foreach (var h in w.Buildings.Where(b => b.Kind == BKind.Trapper)) { foreach (var s in h.Biz.Slots) if (w.P(s.Worker) is { } p) w.Die(p, -1, "was shot dead"); h.Biz.Closed = h.Ruined = true; } }, G.Meat, G.Hide, G.Bread);
        Say(Mean[G.Meat].b > Mean[G.Meat].a * 1.08f, $"without hunters meat costs {Mean[G.Meat].b:0.00} of the usual price, with them {Mean[G.Meat].a:0.00}"); int Game(World q) => System.Text.RegularExpressions.Regex.Match(q.Why(G.Meat), @"(\d+) cuts of game") is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0; Say(Game(a) > 50 && Game(a) > Game(b) * 5, $"{Game(a)} cuts of game with hunters, {Game(b)} without; the ranches make up for some of it, {a.Ledger.Made[(int)G.Meat]} cuts of all kinds against {b.Ledger.Made[(int)G.Meat]}"); Say(a.Deer >= 12, /* with fewer than that, new ones drift in from beyond the edge of the map */ $"{a.Deer} deer are left where they are hunted, {b.Deer} where they are not"); Console.WriteLine("       " + a.Why(G.Meat) + "\n       " + b.Why(G.Meat)); Say(b.Why(G.Meat).Contains("nobody left who hunts"), "the prices page says so"); Say(Books(a) && Books(b), "the books balance");
    }

    static void Harvest(string file, int days)
    {
        var (a, b) = Twins(file, days > 0 ? days : 8, w => { foreach (var f in w.Fields) { for (var i = 0; i < f.N; i++) f.Health[i] = 0.02f; } foreach (var x in w.Buildings.Where(x => x.Kind == BKind.Farm)) foreach (var g in new[] { G.Wheat, G.Vegetables, G.Corn }) w.Use(x.Stock, g, x.Stock[(int)g]); }, G.Wheat, G.Flour, G.Bread, G.Vegetables);
        Say(Mean[G.Bread].b > Mean[G.Bread].a * 1.12f, $"after a lost harvest bread costs {Mean[G.Bread].b:0.00} of the usual price, otherwise {Mean[G.Bread].a:0.00}"); Say(Mood.b > Mood.a + 0.05f, $"people are angrier: {Mood.b:0.00} against {Mood.a:0.00}"); Say(b.Events.Any(e => e.Kind is Ev.Drought or Ev.Frost && e.Text.Contains("wither") || e.Kind == Ev.Shortage), "the news has it"); Console.WriteLine("       " + a.Why(G.Bread) + "\n       " + b.Why(G.Bread)); Say(Books(a) && Books(b), "the books balance"); foreach (var e in b.Events.Where(e => e.Kind == Ev.Unrest)) Console.WriteLine("       " + e.Text);
    }

    static void Crowds(string file)
    {
        int broke = 0, gave = 0, came = 0; var n = 0; var seen = new HashSet<string>(); for (var k = 0; k < 6; k++)
        {
            var w = New(file); w.Player.X = 40; w.Player.Y = 40; w.Player.In = -1; for (var i = 0; i < k * 97; i++) w.R.F(); var t = w.Towns[k % 2]; while (w.Hour is < 15.2f or > 15.4f) Go(w, 60); t.Temper = k < 3 ? 0.95f : 0.55f; t.Restless = true; var most = 0; var at = false;
            for (var i = 0; i < 300 && !(at && w.Crowds.Count == 0); i++) { Go(w, 20); if (w.Crowds.Count > 0) { at = true; var c = w.Crowds[0]; most = Math.Max(most, c.Who.Count(id => w.P(id) is { Alive: true } p && Vector2.Distance(p.Pos, w.B(c.Shop).Front) < 12)); } if (i % 75 == 74 && !at) { t.Restless = true; t.Temper = k < 3 ? 0.95f : 0.55f; } if (w.Events.Any(e => e.Kind == Ev.Unrest && (e.Text.Contains("broke the windows") || e.Text.Contains("given way")))) break; }
            if (!at) continue; n++; if (most >= 4) came++; foreach (var e in w.Events.Where(e => e.Kind == Ev.Unrest)) { if (e.Text.Contains("broke the windows")) broke++; if (e.Text.Contains("given way")) gave++; Console.WriteLine($"       {most} there. {e.Text}"); } if (!Books(w)) Say(false, "the books do not balance");
        }
        Say(n >= 4 && came >= n - 1, $"{n} crowds gathered, {came} of them properly"); Say(broke > 0 && gave > 0, $"{broke} ended in broken windows, {gave} with cheaper bread");
    }

    /// <summary>Where a good is made, used and kept, day by day: market flow DAYS good=Bread.</summary>
    static void Flow(string file, int days, string[] a)
    {
        var w = New(file); w.Player.X = 40; w.Player.Y = 40; w.Player.In = -1; if (days == 0) days = 6; var gs = a.Where(x => x.StartsWith("good=")).SelectMany(x => x[5..].Split(',')).Select(Enum.Parse<G>).ToArray(); if (gs.Length == 0) gs = [G.Wheat, G.Flour, G.Bread, G.Meat]; long[] m = new long[Goods.N], u = new long[Goods.N], im = new long[Goods.N], ex = new long[Goods.N]; var log = new List<string>();
        for (var d = 0; d < days; d++)
        {
            foreach (var g in gs) { m[(int)g] = w.Ledger.Made[(int)g]; u[(int)g] = w.Ledger.Used[(int)g]; im[(int)g] = w.Ledger.Imported[(int)g]; ex[(int)g] = w.Ledger.Exported[(int)g]; }
            var busy = new Dictionary<string, (int on, int all)>(); for (var i = 0; i < 48; i++) { Go(w, 300); foreach (var b in w.Buildings) if (b.Biz is { Closed: false } && b.Done && gs.Any(g => w.Produces(b, g))) foreach (var s in b.Biz.Slots) { var k = $"{b.Kind}"; var o = busy.GetValueOrDefault(k); var p = w.P(s.Worker); busy[k] = (o.on + (p is { Alive: true } && p.Plan.Count > 0 && p.In == b.Id && p.Plan[0].K == Step.Work ? 1 : 0), o.all + 1); } }
            Console.WriteLine($"       day {w.Day}, {w.People.Count(p => p.Alive)} people: at work {string.Join(", ", busy.Select(x => $"{x.Key} {100 * x.Value.on / x.Value.all}%"))}"); foreach (var g in gs) Console.WriteLine($"          {Goods.Name(g),-8} made {w.Ledger.Made[(int)g] - m[(int)g],4} used {w.Ledger.Used[(int)g] - u[(int)g],4} in {w.Ledger.Imported[(int)g] - im[(int)g],3} out {w.Ledger.Exported[(int)g] - ex[(int)g],3}  price {Price(w, g):0.00}  held: {string.Join(", ", w.Buildings.Where(b => b.Stock[(int)g] > 0).GroupBy(b => b.Kind).OrderByDescending(x => x.Sum(b => b.Stock[(int)g])).Take(6).Select(x => $"{x.Key} {x.Sum(b => b.Stock[(int)g])}/{x.Sum(b => b.Biz?.Want[(int)g] ?? 0)}"))}, waiting {w.Hauls.Where(h => h.Good == g && h.State == HaulState.Waiting).Sum(h => h.Qty)}, on the way {w.Hauls.Where(h => h.Good == g && h.State == HaulState.Taken).Sum(h => h.Qty)}");
        }
        foreach (var b in w.Buildings) if (b.Biz != null && gs.Any(g => w.Produces(b, g))) Console.WriteLine($"          {b.Biz.Name} ({b.Kind}, {w.T(b.Town)?.Name}): {string.Join(", ", gs.Where(g => b.Stock[(int)g] > 0 || w.Produces(b, g)).Select(g => $"{Goods.Name(g)} {b.Stock[(int)g]} x{b.Biz.Mult[(int)g]:0.00}"))}, {b.Biz.Slots.Count(s => s.Worker >= 0)}/{b.Biz.Slots.Count} hands, till {b.Biz.Till / 100}, coal {b.Stock[(int)G.Coal]}");
    }

    static void Why(string file, int days)
    {
        var w = New(file); Go(w, 14400 * (days > 0 ? days : 7)); foreach (var g in Goods.All) { var s = w.Why(g.Id); Console.WriteLine($"       {g.Name,-14} {Price(w, g.Id):0.00}  {s}"); if (s.Length < 12 || s.Length > 210) Say(false, $"{g.Name}: {s.Length} letters"); } Say(true, "every price has a reason");
    }

    /// <summary>A long run through the seasons, for the balance of food, coal and people.</summary>
    static void Year(string file, int days, bool trace)
    {
        var w = New(file); w.Player.X = 40; w.Player.Y = 40; w.Player.In = -1; if (days == 0) days = 30; var coal = w.Ledger.Made[(int)G.Coal]; var used = w.Ledger.Used[(int)G.Coal]; var brought = w.Ledger.Imported[(int)G.Coal]; var start = w.People.Count(p => p.Alive); var from = w.Day;
        for (var d = 0; d < days; d++) { w.Player.Health = 100; Go(w, 14400); if (d % 3 == 2 || trace) { var cm = w.Ledger.Made[(int)G.Coal]; var cu = w.Ledger.Used[(int)G.Coal]; var ci = w.Ledger.Imported[(int)G.Coal]; Console.WriteLine($"       {Mon[Cal.Month(w.Day)]} {Cal.DayOfMonth(w.Day),2} {w.Sky.Temp,4:0}° coal +{cm - coal} +{ci - brought} by train -{cu - used} | {Line(w, [G.Bread, G.Meat, G.Coal])} | {w.People.Count(p => p.Alive)} alive"); (coal, used, brought) = (cm, cu, ci); } }
        foreach (var g in w.People.Where(p => p.Dead && p.DiedDay > from).GroupBy(p => p.Cause)) Console.WriteLine($"       {g.Count()} {g.Key}"); foreach (var e in w.Events.Where(e => e.Kind is Ev.Unrest or Ev.Cavein or Ev.Drought or Ev.Frost && Cal.Day(e.Time) >= from)) Console.WriteLine($"       day {Cal.Day(e.Time)}: {e.Text}"); Say(Books(w), "the books balance"); Say(w.People.Count(p => p.Alive) > start * 0.85f, $"{w.People.Count(p => p.Alive)} of {start} people");
    }
}
