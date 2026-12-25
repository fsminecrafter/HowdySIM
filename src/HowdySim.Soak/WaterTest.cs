using System.Numerics;
using HowdySim.Sim;

/// <summary>Fishing and gold panning: water map | fish | gold | folk [seed] [days] | rush</summary>
static class WaterTest
{
    static int _bad; static World _w; static void Is(bool ok, string s) { Console.WriteLine($"  {(ok ? "ok  " : "BAD ")} {s}"); if (!ok) _bad++; }
    static void Go(Func<bool> until, double minutes, Action each = null) { for (var i = 0; i < minutes * 10; i++) { foreach (var s in _w.Seats) if (_w.P(s.Body) is { Alive: true } p) { p.Food = p.Rest = p.Warm = 1; p.Dry = 0; p.Health = 100; } _w.Tick(); _w.Fx.Clear(); each?.Invoke(); if (until != null && until()) return; } }
    static void Give(Person p, G g, int n) { p.Inv[(int)g] += n; _w.Settle(); _w.Settled(); }
    static void Till(int hour) => Go(() => (int)(_w.Time / 60) % 24 == hour, 1500);
    static Option Can(Act a) => _w.Options().Find(o => o.Act == a);
    static void Put(Vector2 at) { var p = _w.Player; p.In = -1; p.Level = 0; p.Riding = p.Driving = -1; p.X = p.LastX = at.X; p.Y = p.LastY = at.Y; }
    /// <summary>Places along the rivers, one every so often.</summary>
    static List<(Vector2 bank, Vector2 water)> Banks(int step)
    {
        var w = _w; var l = new List<(Vector2, Vector2)>(); if (w.Chart == null) { for (var y = 60; y < World.S - 60; y += step) if (Find(new(880, y), 200) is { } q) l.Add(q); return l; } foreach (var r in w.Chart.Rivers) { var gone = 0f; for (var i = 1; i < r.Length; i++) { gone += Vector2.Distance(r[i].p, r[i - 1].p); if (gone < step || r[i].p.X < 60 || r[i].p.Y < 60 || r[i].p.X > World.S - 60 || r[i].p.Y > World.S - 60) continue; gone = 0; if (w.Waterside(r[i].p, 40) is { } q) l.Add(q); } } return l;
        (Vector2, Vector2)? Find(Vector2 at, float most) => w.Waterside(at, most);
    }

    public static int Run(string[] a)
    {
        var part = a.FirstOrDefault() ?? "fish"; var file = a.FirstOrDefault(x => x.EndsWith(".howdy")); var seed = a.Length > 1 && int.TryParse(a[1], out var sd) ? sd : 7; _w = file != null ? World.Unpack(File.ReadAllBytes(file)) : World.Create(seed, "Cole", "Harlan", false); _w.Settle(); _w.Settled(); var w = _w;
        switch (part) { case "map": Map(); break; case "fish": Fish(); break; case "gold": Gold(); break; case "folk": Folk(a.Length > 2 ? int.Parse(a[2]) : 4); break; case "rush": Rush(); break; }
        Is(DetTest.Books(w) == 0, "money and goods add up"); Console.WriteLine(_bad == 0 ? "water: all well" : $"water: {_bad} BAD"); return _bad;
    }

    static void Map()
    {
        var w = _w; var t0 = System.Diagnostics.Stopwatch.GetTimestamp(); var lodes = w.Lodes(); var ms = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds; var banks = Banks(300); t0 = System.Diagnostics.Stopwatch.GetTimestamp(); var rich = banks.Select(b => w.GoldBelow(b.water)).ToList(); var each = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds / Math.Max(1, banks.Count); var mines = w.Buildings.Where(b => b.Kind == BKind.GoldMine).ToList();
        Console.WriteLine($"  {World.S / 1000f:0.#} km, {lodes.Count} places with gold in the rock ({mines.Count} mines), {banks.Count} places looked at along the rivers: {rich.Count(r => r > 0)} with some gold, {rich.Count(r => r > 0.3f)} good, {rich.Count(r => r > 0.6f)} rich; finding the rock {ms:0.#} ms, a place {each:0.##} ms"); Console.WriteLine("  water near town: " + string.Join(", ", w.Towns.Select(t => $"{t.Name} {(w.Hole(t) is { } h ? $"{Vector2.Distance(h, new(t.CX, t.CY)):0} m" : "none")}")));
        // up the river from every place with gold there has to be such rock
        Is(banks.Count > 3, "there is water to stand beside"); for (var i = 0; i < banks.Count; i++) if (rich[i] > 0 && !lodes.Exists(l => Vector2.Distance(l, banks[i].water) < 5800)) { Is(false, "gold with no rock it could come from"); break; }
    }

    static void Fish()
    {
        var w = _w; var p = w.Player; var me = w.Seats[0]; Till(17); var q = Banks(120).OrderByDescending(b => w.PoolAt(b.water).Room).First(); Put(q.bank); var pool = w.PoolAt(q.water); var full = pool.Fish; Is(pool.Room > 12 && full > pool.Room * 0.6f, $"a stretch for {pool.Room:0} fish with {full:0} in it"); var o = Can(Act.Angle); Is(o.Label == "Fish here, with a bent pin", o.Label ?? "nothing"); Give(p, G.Tackle, 1); o = Can(Act.Angle); Is(o.Label == "Fish here", o.Label ?? "nothing");
        Is(w.Perform(o) == null && w.Busy == Act.Angle && p.Pose is Pose.Fish or Pose.Stand, "a line in the water"); var got = 0; var kinds = new HashSet<string>(); var t0 = w.Time; Go(() => w.Time - t0 > 240, 300, () => { if (me.Line is { Bite: true } l) { var had = p.Inv[(int)G.Fish]; kinds.Add($"{l.Kind} {l.Lb:0.0}"); w.Perform(Can(Act.Strike)); if (p.Inv[(int)G.Fish] > had) got++; } if (w.Busy != Act.Angle) { if (p.Inv[(int)G.Tackle] <= 0) Give(p, G.Tackle, 1); w.Perform(Can(Act.Angle)); } });
        Is(got > 5 && p.Inv[(int)G.Fish] >= got, $"four hours of an evening: {got} fish, {p.Inv[(int)G.Fish]} meals ({string.Join(", ", kinds.Take(6))})"); Is(pool.Fish < full - got * 0.6f, $"there are fewer left: {pool.Fish:0} of {full:0}"); Is(me.Me.Fished == got && me.Me.BestLb > 0, $"the biggest was a {me.Me.BestLb:0.0}-pound {me.Me.BestFish}"); var n = p.Inv[(int)G.Fish]; p.Food = 0.4f; w.Consume(G.Fish); Is(p.Inv[(int)G.Fish] == n - 1 && p.Food > 0.7f, "a fish can be eaten");
        // missing a bite costs nothing but the fish
        w.Perform(Can(Act.Angle)); if (w.Busy != Act.Angle) w.Perform(Can(Act.Angle)); var before = p.Inv[(int)G.Fish]; Go(() => me.Line is { Bite: true }, 600); var seen = me.Line is { Bite: true }; Go(null, 4); Is(seen && me.Line is { Bite: false } && p.Inv[(int)G.Fish] == before, "whoever is too slow gets nothing"); w.Ctl.MX = 1; Go(null, 0.5); w.Ctl.MX = 0; Is(w.Busy == null, "walking off ends it");
        // an empty river, and a year later
        pool.Fish = 0.4f; Put(q.bank); w.Perform(Can(Act.Angle)); var bites = 0; Go(null, 90, () => { if (me.Line is { Bite: true }) bites++; }); Is(bites == 0, "nothing bites where nothing swims"); w.Perform(Can(Act.Strike)); var room = pool.Room; var f = new List<string>(); for (var d = 1; d <= 30; d++) { pool.Seen -= 1440; if (d % 6 == 0) f.Add($"{w.PoolAt(q.water).Fish:0}"); } Is(pool.Fish > room * 0.7f && pool.Fish <= room, $"it fills up again, month by month: {string.Join(" ", f)} of {room:0}");
        var w2 = World.Unpack(w.Pack()); Is(w2.Waters.Count == w.Waters.Count && Math.Abs(w2.PoolAt(q.water).Fish - pool.Fish) < 0.6f && w2.Seats[0].Me.Fished == me.Me.Fished, "and all that is saved");
    }

    static void Gold()
    {
        var w = _w; var p = w.Player; var me = w.Seats[0]; var banks = Banks(150).Select(b => (b, r: w.GoldBelow(b.water))).ToList(); var best = banks.OrderByDescending(b => b.r).First(); var none = banks.Find(b => b.r == 0 && w.PoolAt(b.b.water).Rich == 0); Is(best.r > 0, $"the best gravel: {best.r:0.00}"); if (best.r <= 0) return; Till(8); Put(best.b.bank); Is(Can(Act.Pan).Label == null, "without a pan there is no panning"); Give(p, G.Pan, 1); var o = Can(Act.Pan); Is(o.Label != null && w.Perform(o) == null, o.Label ?? "nothing");
        var pool = w.PoolAt(best.b.water); var full = pool.Gold; var log = new List<int>(); for (var h = 0; h < 12; h++) { var had = p.Inv[(int)G.GoldDust]; Go(null, 60, () => { if (w.Busy == null) w.Perform(Can(Act.Pan)); }); log.Add(p.Inv[(int)G.GoldDust] - had); } Is(log.Sum() > 5, $"twelve hours of it: {string.Join(" ", log)} pinches an hour, worth {Goods.Money(log.Sum() * 17)}; {pool.Gold:0} of {full:0} left"); Is(full - pool.Gold > log.Sum() - 1.5f, "what is in the pouch is gone from the river"); Is(best.r < 0.35f || w.Rushes.Count == 1, $"word gets round: {(w.Rushes.Count > 0 ? w.Rushes[0].Where : "nobody has heard")}");
        pool.Gold = 0; var last = p.Inv[(int)G.GoldDust]; Go(null, 60); Is(p.Inv[(int)G.GoldDust] == last, "an empty bar gives nothing"); if (none.b.bank != default) { w.Ctl.MX = 1; Go(null, 0.4); w.Ctl.MX = 0; Put(none.b.bank); w.Perform(Can(Act.Pan)); Go(null, 120); Is(p.Inv[(int)G.GoldDust] == last && w.PoolAt(none.b.water).Rich == 0, "and where there is no gold rock above there is none"); }
        // to the store with it
        var store = w.Buildings.First(b => b.Kind == BKind.Store && b.Biz is { Closed: false, Till: > 3000 }); p.In = store.Id; var had2 = p.Money; var n = w.BuyFrom(store, p, G.GoldDust, p.Inv[(int)G.GoldDust]); Is(n == Math.Min(last, n) && n > 0 && p.Money == had2 + n * 17, $"the store gives {Goods.Money(p.Money - had2)} for {n} pinches"); var dust = store.Stock[(int)G.GoldDust]; p.In = -1; Go(() => store.Stock[(int)G.GoldDust] < dust, 3 * 1440); Is(store.Stock[(int)G.GoldDust] < dust, $"and passes it on: {dust} -> {store.Stock[(int)G.GoldDust]}{string.Join("", w.Hauls.Where(h => h.Good == G.GoldDust).Take(1).Select(h => " to " + w.NameOf(w.B(h.To))))}");
    }

    static void Folk(int days)
    {
        var w = _w; var end = w.Time + days * 1440; var anglers = new HashSet<int>(); var supper = new HashSet<int>(); var lodge = new HashSet<int>(); var most = 0; var far = 0; long starve = 0; var stuck = 0; var sold = 0;
        Go(() => w.Time >= end, days * 1440 + 10, () => { if ((int)(w.Time * 10) % 50 != 0) return; var now = 0; foreach (var p in w.People) { if (!p.Alive || p.IsPlayer || p.Plan.Count == 0) continue; if (p.Pose == Pose.Fish) { now++; anglers.Add(p.Id); if (p.Doing == "fishing for supper") supper.Add(p.Id); if (p.Doing == "fishing for the lodge") lodge.Add(p.Id); if (w.Waterside(p.Pos, 4.5f) == null) far++; if (p.Plan[0].T > 400) stuck++; } if (p.Plan[0].K == Step.Vend) sold++; } most = Math.Max(most, now); });
        var fish = w.Buildings.Sum(b => b.Stock[(int)G.Fish]) + w.People.Sum(p => p.Alive ? p.Inv[(int)G.Fish] : 0); Console.WriteLine($"  {days} days, {w.People.Count(p => p.Alive)} people: {anglers.Count} fished ({supper.Count} for their supper, {lodge.Count} for a lodge), {most} at once; {w.Waters.Count} stretches, {w.Waters.Count(q => q.Fish < q.Room * 0.3f)} nearly empty; {fish} fish in larders and pockets, {w.Buildings.Where(b => b.Kind == BKind.Store).Sum(b => b.Stock[(int)G.Fish])} in the stores; sold over the counter {sold}; hungry {w.People.Count(p => p.Alive && p.Food < 0.1f)}"); Is(anglers.Count > 3, "people go fishing"); Is(far == 0, $"beside the water and nowhere else ({far})"); Is(stuck == 0, "and go home again");
    }

    static void Rush()
    {
        var w = _w; Till(6); var towns = w.Towns.Where(t => t.Pop > 15).ToList(); var spot = Banks(120).Where(b => towns.Exists(t => Vector2.Distance(new(t.CX, t.CY), b.bank) < 1500)).Select(b => (b, r: w.GoldBelow(b.water))).OrderByDescending(b => b.r).FirstOrDefault(); if (spot.r <= 0) { Console.WriteLine("  no gold near a town in this land"); return; } var t = towns.OrderBy(t => Vector2.Distance(new(t.CX, t.CY), spot.b.bank)).First(); var pool = w.PoolAt(spot.b.water); var full = pool.Gold; w.Rushes.Add(new Rush { X = spot.b.water.X, Y = spot.b.water.Y, Day = w.Day, Town = t.Id, Where = "here" });
        if (Environment.GetEnvironmentVariable("WHY") != null)
        {
            var rr = new Rng(5); var why = new Dictionary<string, int>(); for (var k = 0; k < 60; k++) { var q = spot.b.water + new Vector2(rr.F(-1, 1), rr.F(-1, 1)) * 45; var ws = w.Waterside(q, 60); var y = ws is not { } u ? "no waterside" : w.Block[World.Idx(u.bank.X, u.bank.Y)] != 0 ? $"blocked {(Blk)w.Block[World.Idx(u.bank.X, u.bank.Y)]}" : w.PoolAt(u.water).Gold < 25 ? $"no gold {w.PoolAt(u.water).Rich:0.00}" : "fine"; why[y] = why.GetValueOrDefault(y) + 1; } Console.WriteLine("  " + string.Join(", ", why.Select(x => $"{x.Key} {x.Value}")));
            Till(10); var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance; var m = typeof(World).GetMethod("Diggings", bf); var st = typeof(World).GetMethod("Stand", bf); var gs = typeof(World).GetMethod("Goodshop", bf); Console.WriteLine($"  bank to stand on: {st.Invoke(w, [new Vector2(w.Rushes[0].X, w.Rushes[0].Y), true]) ?? "none"}");
            foreach (var p in w.People.Where(p => p.Alive && p.Town == t.Id && p.Job < 0 && p.Adult(w.Day) && !p.IsPlayer)) { var shop = gs.Invoke(w, [p, t, G.Pan]); Console.WriteLine($"  {p.Name}: greed {p.Greed:0.00}, {Goods.Money(p.Money)}, {p.Doing}, shop {(shop as Building)?.Id}, off {(m.Invoke(w, [p, t, w.Hour]))}, thinks in {p.NextThink - w.Time:0}"); }
        }
        var came = new HashSet<int>(); var end = w.Time + 5 * 1440; var dust = 0; Go(() => w.Time >= end, 7300, () => { if ((int)(w.Time * 10) % 50 != 0) return; foreach (var p in w.People) if (p.Alive && p.Pose == Pose.Pan) came.Add(p.Id); dust = Math.Max(dust, w.Buildings.Sum(b => b.Stock[(int)G.GoldDust])); });
        Console.WriteLine($"  gravel {spot.r:0.00}, {Vector2.Distance(new(t.CX, t.CY), spot.b.bank):0} m from {t.Name} ({t.Pop} people, {w.People.Count(p => p.Alive && p.Town == t.Id && p.Job < 0 && p.Adult(w.Day))} without work): {came.Count} came to dig, {full - pool.Gold:0} of {full:0} pinches washed out, up to {dust} in the stores"); foreach (var b in w.Buildings) if (b.Kind == BKind.Store && b.Town == t.Id) Console.WriteLine($"  {w.NameOf(b)} open {b.Biz is { Closed: false }}, pans {b.Stock[(int)G.Pan]}, wants {b.Biz.Want[(int)G.Pan]}, coming {b.Biz.Coming[(int)G.Pan]}, till {b.Biz.Till}; depot has {w.Buildings.Where(q => q.Kind == BKind.Station).Sum(q => q.Stock[(int)G.Pan])}"); Is(came.Count > 0, "people without work try their luck");
    }
}
