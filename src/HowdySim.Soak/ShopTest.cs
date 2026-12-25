using System.Numerics;
using HowdySim.Sim;

/// <summary>Who minds the shops, and what they leave burning: shop [count [days]|doors|stoves|closing] [save].</summary>
static class ShopTest
{
    static int _bad; static void Say(bool ok, string s) { Console.WriteLine((ok ? "  ok   " : "  BAD  ") + s); if (!ok) _bad++; }
    static World New(string file, int seed = 1899) => file != null ? World.Unpack(File.ReadAllBytes(file)) : World.Create(seed, "Cole", "Harlan", false);
    static void Go(World w, int ticks) { w.Live = false; for (var i = 0; i < ticks; i++) { w.Tick(); w.Fx.Clear(); w.Toasts.Clear(); } }

    public static int Run(string[] a)
    {
        var what = a.Length > 0 ? a[0] : "all"; var file = a.Skip(1).FirstOrDefault(File.Exists);
        foreach (var (n, f) in new (string, Action<string>)[] { ("count", s => Count(s, a)), ("doors", Doors), ("closing", Closing), ("coal", s => Coal(s, a)), ("own", Own), ("sunday", Sunday), ("hearths", Hearths), ("stock", s => Shelf(s, a)) }) if (what == n || what == "all") { Console.WriteLine(n); f(file); }
        Console.WriteLine(_bad == 0 ? "all well" : $"{_bad} wrong"); return _bad;
    }
    static void Count(string file, string[] a)
    {
        var w = New(file); var days = a.Skip(1).Select(x => int.TryParse(x, out var n) ? n : 0).FirstOrDefault(x => x > 0); if (days == 0) days = 4; Go(w, 200); var open = new Dictionary<BKind, (int on, int all)>(); var why = new Dictionary<string, int>(); var hours = new int[24, 2];
        for (var i = 0; i < days * 1440 / 4; i++)
        {
            Go(w, 40); foreach (var b in w.Buildings) { if (b.Biz == null || !b.Done || b.Biz.Closed || !Specs.Retail(b.Kind) && b.Kind is not (BKind.Bank or BKind.Hotel or BKind.Station) || !w.OpenNow(b)) continue; var on = w.Staffed(b); var o = open.GetValueOrDefault(b.Kind); open[b.Kind] = (o.on + (on ? 1 : 0), o.all + 1); var h = (int)w.Hour; hours[h, 1]++; if (on) { hours[h, 0]++; continue; }
                foreach (var s in b.Biz.Slots) { var p = w.P(s.Worker); if (p == null || !p.Alive || !w.OnShift(p, b, s) || s.Trade is Trade.Entertainer or Trade.Lawman) continue; var t = p is not { Alive: true } ? "nobody hired" : p.JailUntil > w.Time ? "in jail" : p.Doing == null ? "?" : string.Join(' ', p.Doing.Split(' ').Take(2)); if (p?.Plan.Count > 0 && t == "working at") t = "working, now at " + p.Plan[0].K; t = $"{b.Kind} {b.Biz.Slots.IndexOf(s)}/{b.Biz.Slots.Count(q => w.P(q.Worker) is { Alive: true })}: {t} [{(p?.Plan.Count > 0 ? p.Plan[0].K : "-")}] {(p.Rest < 0.15f ? "tired" : p.Food < 0.4f ? "hungry" : p.Health < 55 ? "ill" : "")} {(int)w.Hour}h"; why[t] = why.GetValueOrDefault(t) + 1; } }
        }
        foreach (var (k, o) in open.OrderBy(x => x.Value.on / (float)x.Value.all)) Console.WriteLine($"       {k,-12} {100f * o.on / o.all,5:0.0}% of {o.all}"); Console.WriteLine("       by hour: " + string.Join(" ", Enumerable.Range(0, 24).Where(h => hours[h, 1] > 0).Select(h => $"{h}:{100 * hours[h, 0] / hours[h, 1]}"))); foreach (var (t, n) in why.OrderByDescending(x => x.Value).Take(30)) Console.WriteLine($"       {n,5} {t}"); var sum = 100f * open.Values.Sum(x => x.on) / open.Values.Sum(x => x.all); Say(sum > 97 /* people are late when the roads are mud */, $"a shop that is open has somebody in it {sum:0.0}% of the time");
    }

    static bool Books(World w) { var bad = 0; w.Settle(); var goods = w.TotalGoods(); for (var g = 0; g < Goods.N; g++) if (goods[g] != w.Ledger.Expected(g)) { bad++; Console.WriteLine($"         {Goods.Name((G)g)} {goods[g]} instead of {w.Ledger.Expected(g)}"); } if (w.TotalMoney() != w.Ledger.ExpectedMoney) { bad++; Console.WriteLine($"         money off by {w.TotalMoney() - w.Ledger.ExpectedMoney}"); } return bad == 0; }
    static bool Shop(Building b) => b.Biz is { Closed: false } && b.Done && World.Fronted(b.Kind) && b.Kind is not (BKind.Hotel or BKind.Station);
    static void Doors(string file)
    {
        var w = New(file); w.Player.X = 40; w.Player.Y = 40; w.Player.In = -1; Go(w, 14400 * 2); int wrong = 0, open = 0, shut = 0, late = 0; for (var i = 0; i < 360; i++) { Go(w, 40); foreach (var b in w.Buildings.Where(Shop)) { var locked = w.Locked(b); if (locked == w.Staffed(b)) wrong++; if (locked) shut++; else { open++; if (!w.OpenNow(b)) late++; } } }
        Say(wrong == 0 && open > 0 && shut > 0, $"a door is unlocked exactly while somebody works there ({open} unlocked, of those {late} before or after hours, {shut} locked)");
        while (w.Hour is < 2.9f or > 3.1f) Go(w, 20); var s = w.Buildings.First(b => b.Kind == BKind.Store && Shop(b)); Say(w.Locked(s) && w.Notice(s).StartsWith("Closed. Opens at"), $"at three in the morning {s.Biz.Name} is locked: {w.Notice(s)}"); while (w.Hour is < 10.9f or > 11.1f || Cal.IsSunday(w.Day)) Go(w, 20); Say(!w.Locked(s), $"at eleven it is not: {w.Notice(s)}");
        foreach (var k in s.Biz.Slots) if (w.P(k.Worker) is { } p) w.Die(p, -1, "was shot dead"); Say(w.Locked(s) && !w.OpenNow(s), $"with the keepers dead: {w.Notice(s)}");
        foreach (var b in w.Buildings.Where(b => b.Biz != null && b.Done).GroupBy(b => b.Kind).Select(g => g.First())) Console.WriteLine($"         {b.Kind,-12} {w.Notice(b)}");
    }
    static void Closing(string file)
    {
        var w = New(file); w.Player.X = 40; w.Player.Y = 40; w.Player.In = -1; Go(w, 14400); while (w.Hour is < 14 or > 14.1f || Cal.IsSunday(w.Day)) Go(w, 20); var l = w.Buildings.Where(b => Shop(b) && w.HearthOf(b) != null && w.Staffed(b)).ToList(); foreach (var b in l) { b.Fuel = Math.Max(b.Fuel, 900); b.Oil = Math.Max(b.Oil, 900); } int lit = 0, burn = 0, n = 0, left = 0, dark = 0, cold = 0, on = 0, kindled = 0; var was = new Dictionary<int, bool>(); var steps = 0;
        for (var i = 0; i < 720 * 2; i++)
        {
            w.Sky.Temp = 2; Go(w, 5); steps += w.People.Count(p => p.Alive && p.Plan.Count > 0 && p.Plan[0].K == Step.Hearth && p.Pose == Pose.Crouch) > 0 ? 1 : 0;
            foreach (var b in l) { if (b.Biz.Closed) continue; var here = w.Staffed(b); if (here && w.OpenNow(b)) { n++; if (b.Burns) burn++; if (w.Dim) { on++; if (b.Lit) lit++; } } if (was.GetValueOrDefault(b.Id) && !here && !w.OpenNow(b)) { left++; if (!b.Lit) dark++; if (!b.Burns) cold++; if (b.Lit || b.Burns) Console.WriteLine($"         {Cal.Clock(w.Time)} {b.Kind} left with {(b.Lit ? "lamp " : "")}{(b.Burns ? "stove" : "")}: {string.Join(", ", b.Biz.Slots.Select(s => w.P(s.Worker) is { } p ? $"{s.Trade} {p.Doing} [{(p.Plan.Count > 0 ? p.Plan[0].K : "-")}] rest {p.Rest:0.00} food {p.Food:0.00}" : "-"))}"); } if (!was.GetValueOrDefault(b.Id) && here && i > 700) kindled++; was[b.Id] = here; }
        }
        Say(burn > n * 0.85f, $"on a cold day the stove is lit {100 * burn / Math.Max(1, n)}% of the time a shop is minded"); Say(lit > on * 0.8f, $"after dark the lamps are lit {100 * lit / Math.Max(1, on)}%"); Say(steps > 0, $"somebody is seen kneeling at a stove ({steps})");
        Say(left > 5 && dark > left * 0.9f && cold > left * 0.9f, $"{left} times the last one went home: lamps out {dark}, stove out {cold}"); Say(Books(w), "the books balance");
    }
    static void Coal(string file, string[] a)
    {
        var w = New(file); var days = a.Skip(1).Select(x => int.TryParse(x, out var n) ? n : 0).FirstOrDefault(x => x > 0); if (days == 0) days = 3; Go(w, 100); float At(G g) => (float)w.Towns.Average(t => w.PriceIn(t.Id, g)) / (float)Goods.Of(g).Price; var was = (w.Ledger.Made[(int)G.Coal], w.Ledger.Used[(int)G.Coal], w.Ledger.Used[(int)G.Kerosene]); int homes = 0, warm = 0, lamps = 0, lit = 0;
        for (var i = 0; i < days * 36; i++) { Go(w, 400); foreach (var b in w.Buildings) if (b.Done && !b.Ruined && Specs.IsHome(b.Kind) && b.Kind != BKind.Hideout && w.People.Any(p => p.Alive && p.In == b.Id && p.Pose != Pose.Sleep)) { if (w.Sky.Temp < 8) { homes++; if (b.Burns) warm++; } if (w.Dim) { lamps++; if (b.Lit) lit++; } } }
        Console.WriteLine($"         {days} days, now {w.Sky.Temp:0} degrees: coal made {w.Ledger.Made[(int)G.Coal] - was.Item1}, burnt {w.Ledger.Used[(int)G.Coal] - was.Item2}, kerosene burnt {w.Ledger.Used[(int)G.Kerosene] - was.Item3}; coal at {At(G.Coal):0.00}, kerosene {At(G.Kerosene):0.00}, bread {At(G.Bread):0.00} of the usual price"); Say(homes == 0 || warm > homes * 0.75f, $"in the cold {warm} of {homes} homes with somebody up have a fire"); Say(lit > lamps * 0.8f, $"after dark {lit} of {lamps} have a lamp lit");
        Say(w.Buildings.Where(b => Specs.IsHome(b.Kind) && b.Done).Count(b => w.Dim && b.Lit && !w.People.Any(p => p.Alive && p.In == b.Id)) < 6, "no lamps burn in empty houses"); Say(Books(w), "the books balance");
    }
    static void Own(string file)
    {
        var w = New(file); var p = w.Player; Go(w, 50); while (w.Hour is < 20 or > 20.2f) Go(w, 20); var h = w.Buildings.First(b => b.Kind == BKind.House && b.Done && !b.Ruined && w.HearthOf(b) is { Level: 0 }); foreach (var id in h.Folk.ToList()) if (w.P(id) is { } o) { o.Home = -1; if (o.In == h.Id) { o.In = -1; o.X = h.DoorOut.X; o.Y = h.DoorOut.Y; } } h.Folk.Clear(); h.Owner = 0; p.Home = h.Id; h.Folk.Add(0); h.Burns = h.Lit = false; h.Fuel = h.Oil = 0; foreach (var g in new[] { G.Coal, G.Log, G.Kerosene }) w.ExportGood(h.Stock, g, h.Stock[(int)g]); foreach (var g in new[] { G.Coal, G.Log, G.Kerosene }) w.ExportGood(p.Inv, g, p.Inv[(int)g]);
        var f = w.HearthOf(h); var at = h.ToWorld(f.U + MathF.Cos(f.Rot) * 1.0f, f.V + MathF.Sin(f.Rot) * 1.0f); p.In = h.Id; p.Level = 0; p.X = at.X; p.Y = at.Y; p.Plan.Clear(); Option? Find(Act a) => w.Options().Where(o => o.Act == a).Cast<Option?>().FirstOrDefault(); var s = Find(Act.Stoke); Say(s != null, $"by the fireplace: {s?.Label}"); if (s == null) return; var no = w.Perform(s.Value); Say(!h.Burns && no != null, $"without coal: {no}");
        w.ImportGood(p.Inv, G.Coal, 2); no = w.Perform(s.Value); Say(h.Burns && p.Inv[(int)G.Coal] == 1 && h.Fuel > 900, $"with a sack in the bags it burns ({no})"); var full = h.Fuel; Go(w, 300); Say(h.Burns && h.Fuel < full - 15, $"and goes on burning: {h.Fuel:0} minutes left"); no = w.Perform(Find(Act.Stoke).Value); Say(!h.Burns && h.Fuel > 800, $"{no}");
        p.X = h.DoorIn.X; p.Y = h.DoorIn.Y; w.ImportGood(p.Inv, G.Kerosene, 1); var lamp = Find(Act.Lamps); Say(lamp != null, $"by the door: {lamp?.Label}"); if (lamp != null) { w.Perform(lamp.Value); Say(h.Lit && p.Inv[(int)G.Kerosene] == 0, "the lamps are filled and lit"); } Say(Books(w), "the books balance");
    }
    static void Sunday(string file)
    {
        var w = New(file); w.Player.X = 40; w.Player.Y = 40; w.Player.In = -1; while (!Cal.IsSunday(w.Day) || w.Hour is < 9.9f or > 10) Go(w, 20); var ch = w.Buildings.First(b => b.Kind == BKind.Church && b.Done); var in_ = w.People.Count(p => p.Alive && p.In == ch.Id); var st = w.Buildings.First(b => b.Kind == BKind.Store && Shop(b)); Say(!w.OpenNow(st) && in_ > 4, $"Sunday at ten: {st.Biz.Name} says {w.Notice(st)}, {in_} people are in church"); var pr = w.P(ch.Biz.Slots[0].Worker); Say(pr is { Alive: true } && pr.In == ch.Id, $"{pr?.Name} is there to preach ({pr?.Doing}, rest {pr?.Rest:0.00}, food {pr?.Food:0.00}, job {w.B(pr?.Job ?? -1)?.Kind})"); while (w.Hour < 14) Go(w, 20); Say(w.OpenNow(st) && w.Staffed(st), $"at two: {w.Notice(st)}");
    }
    static void Hearths(string file)
    {
        var w = New(file); var none = w.Buildings.Where(b => b.Done && b.Kind != BKind.Hideout && w.HearthOf(b) == null).GroupBy(b => b.Kind).Select(g => $"{g.Key} {g.Count()}"); Console.WriteLine("         without a stove: " + string.Join(", ", none));
        while (w.Hour is < 18.3f or > 18.4f) Go(w, 10); for (var i = 0; i < 6; i++) { Go(w, 100); Console.WriteLine($"         {Cal.Clock(w.Time)}: " + string.Join(", ", w.Buildings.Where(b => Shop(b) && w.OpenNow(b)).Select(b => $"{b.Kind} {(b.Lit ? "lit" : "dark")} oil {b.Oil:0} cans {World.Free(b, G.Kerosene)}{(w.Staffed(b) ? "" : " empty")}"))); }
        Say(w.Buildings.Where(b => Shop(b) && w.OpenNow(b) && w.Staffed(b)).All(b => b.Lit), "an hour after dusk every open shop is lit");
    }
    /// <summary>How often the shops of a kind have each of their goods to sell: stock KIND [days].</summary>
    static void Shelf(string file, string[] a)
    {
        var w = New(file); var kind = a.Select(x => Enum.TryParse<BKind>(x, true, out var k) && !int.TryParse(x, out _) ? k : BKind.Count).FirstOrDefault(k => k != BKind.Count, BKind.Tailor); var days = a.Select(x => int.TryParse(x, out var n) ? n : 0).FirstOrDefault(x => x > 0); if (days == 0) days = 4; var had = new int[Goods.N]; var seen = new int[Goods.N]; var sum = new float[Goods.N];
        for (var i = 0; i < days * 48; i++) { Go(w, 300); foreach (var b in w.Buildings) if (b.Kind == kind && b.Done && b.Biz is { Closed: false } && w.OpenNow(b)) foreach (var g in Specs.Of(kind).Sells) { seen[(int)g]++; var n = World.Free(b, g); if (n > 0) had[(int)g]++; sum[(int)g] += n; } }
        for (var g = 0; g < Goods.N; g++) if (seen[g] > 0) Console.WriteLine($"         {Goods.Name((G)g),-22} on the shelf {100f * had[g] / seen[g],3:0}% of the time, {sum[g] / seen[g]:0.0} on average, {w.Towns.Average(t => w.PriceIn(t.Id, (G)g)) / (double)Goods.Of((G)g).Price:0.00} of the usual price, asked for in vain {w.Unmet[g]}"); Say(Books(w), "the books balance");
    }
}
