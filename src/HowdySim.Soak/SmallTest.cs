using System.Numerics;
using HowdySim.Sim;

/// <summary>Small promises: small [jail|kind|sky|year] [save from before 1886], or small winter [days to run first, or a save].</summary>
static class SmallTest
{
    static int _bad; static void Say(bool ok, string what) { Console.WriteLine($"  {(ok ? "ok " : "BAD")} {what}"); if (!ok) _bad++; }
    static World New() => World.Create(1899, "Cole", "Harlan", false);

    public static int Run(string[] a)
    {
        if (a.Length > 2 && a[0] == "cold") return Cold(a[1..]); if (a.Length > 1 && a[0] == "compare") return Compare(a[1]); if (a.Length > 0 && a[0] == "winter") return Winter(a.Skip(1).ToArray()); var what = a.Length > 0 ? a[0] : "all"; var file = a.Skip(1).FirstOrDefault(File.Exists); foreach (var (n, f) in new (string, Action)[] { ("jail", Jail), ("kind", Kind), ("sky", Sky), ("rain", Rain), ("year", () => Year(file)) }) if (what == "all" || what == n) { Console.WriteLine(n); f(); } Console.WriteLine(_bad == 0 ? "all well" : $"{_bad} BAD"); return _bad == 0 ? 0 : 1;
    }

    /// <summary>Time served settles every price, with and without the kerchief, and what nobody had reported yet.</summary>
    static void Jail()
    {
        foreach (var masked in new[] { false, true })
        {
            var w = New(); var p = w.Player; p.X = p.LastX = 620; p.Y = p.LastY = 620; WorldEvent Do(Ev k, long n, bool mask) { w.Me.Masked = mask; var e = w.Crime(p, k, "Something was done.", n, p.X, p.Y); e.Amount = n; e.Masked = mask; e.Solved = false; return e; }
            w.Cheat(Do(Ev.Robbery, 4000, false), 0); w.Cheat(Do(Ev.ShopRobbery, 6000, true), 1); var late = Do(Ev.Assault, 900, false); var late2 = Do(Ev.Theft, 700, true); w.Me.Masked = masked; Say(p.Bounty > 0 && w.Me.MaskBounty > 0, $"wanted for {Goods.Money(p.Bounty)}, and {Goods.Money(w.Me.MaskBounty)} in the kerchief");
            w.Jail(p, null); Say(p.JailUntil > w.Time && p.Bounty == 0 && w.Me.MaskBounty == 0 && !w.Warrants.Exists(q => q.Who == 0), $"in the cells for {(p.JailUntil - w.Time) / 1440:0.0} days{(masked ? ", taken with the kerchief on" : "")}, and nothing is held against them"); w.Cheat(late, 0); w.Cheat(late2, 2); Say(p.Bounty == 0 && w.Me.MaskBounty == 0, "a late witness changes nothing");
            for (var i = 0; i < 400; i++) w.Tick(); Say(p.Bounty == 0 && w.Me.MaskBounty == 0, "nor does a while in the cell"); w.Me.Masked = false; w.Cheat(Do(Ev.Theft, 500, false), 0); Say(p.Bounty == 500, "a new crime counts anew");
        }
    }

    /// <summary>Three kindnesses in six hours, and as much offence as one likes.</summary>
    static void Kind()
    {
        var w = New(); var p = w.Player; p.Money += 500000; w.Ledger.MoneyIn += 500000; var q = w.People.First(x => x.Alive && !x.IsPlayer && x.Age(w.Day) > 25); q.With(0).Like = 0; var up = new List<float>(); for (var i = 0; i < 6; i++) { var was = q.With(0).Like; w.GiveMoney(q, 200); up.Add(q.With(0).Like - was); }
        Say(up.Count(u => u > 0) == 3 && up[3] == 0, "of six gifts of money three are taken to heart: " + string.Join(", ", up.Select(u => $"{u:0.00}"))); Say(w.KindLeft(q) < 0.1f, "and nothing is left to win for now"); w.Time += 361; Say(w.KindLeft(q) == 3, "six hours later there is"); var b4 = q.With(0).Like; w.GiveMoney(q, 200); Say(q.With(0).Like > b4, "and they warm again");
        q.Pose = Pose.Stand; q.X = p.X + 1; q.Y = p.Y; q.In = p.In; q.Level = p.Level; var start = q.With(0).Like; if (w.BeginTalk(q) is { } no) { Say(false, "will not talk: " + no); return; } for (var i = 0; i < 40 && w.Conv != null; i++) w.Finish(w.Conv, w.Conv.Token, new Reply { Say = "Well, thank you.", Like = 0.1f }, false); var top = q.With(0).Like; for (var i = 0; i < 40 && w.Conv != null; i++) w.Finish(w.Conv, w.Conv.Token, new Reply { Say = "Hm.", Like = 0.01f }, false);
        top = q.With(0).Like; Say(top > start && top <= start + 0.24f && w.KindLeft(q) < 0.25f, $"with two kindnesses left, eighty fine words lift {start:0.00} to {top:0.00} and no further"); for (var i = 0; i < 5 && w.Conv != null; i++) w.Finish(w.Conv, w.Conv.Token, new Reply { Say = "What did you call me?", Like = -0.1f }, false); Say(q.With(0).Like < top - 0.4f, $"five insults bring it down to {q.With(0).Like:0.00}");
        { var r1 = w.People.First(p => p.Alive && !p.IsPlayer && p != q && p.Gang < 0 && p.Adult(w.Day) && p.JailUntil < w.Time && p.LikeOf(0) > -0.2f); w.EndTalk(); w.Player.In = r1.In; w.Player.Level = r1.Level; w.Player.X = r1.X + 0.5f; w.Player.Y = r1.Y; r1.Pose = Pose.Stand; var hush = w.BeginTalk(r1); var was = r1.With(0).Like; for (var i = 0; i < 12 && w.Conv != null; i++) w.Finish(w.Conv, w.Conv.Token, new Reply { Say = "That is good of you.", Like = 0.04f, Trust = 0.03f }, true); Say(r1.With(0).Like > was + 0.4f, $"twelve good answers from a narrator all count: {was:0.00} to {r1.With(0).Like:0.00} {hush}"); w.EndTalk(); }
    }

    static void Sky()
    {
        var w = New(); float low = 99, high = -99; string[] m = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"]; var frost = 0; var warm = 0; foreach (var (k, lo, hi, sn) in w.SkyForTest(Cal.DaysPerYear * 2 + 1)) { Console.WriteLine($"    {m[k]}  {lo,6:0.0} to {hi,5:0.0} C   snow {sn * 100:0} %"); low = Math.Min(low, lo); high = Math.Max(high, hi); if (k is 11 or 0 or 1 && lo < -5) frost++; if (k is 5 or 6 or 7 && hi > 24) warm++; }
        Say(low is < -9 and > -30, $"the coldest is {low:0.0} C"); Say(high is > 28 and < 43, $"the hottest is {high:0.0} C"); Say(frost >= 5, $"{frost} of 6 winter months freeze hard"); Say(warm >= 5, $"{warm} of 6 summer months are warm");
    }

    /// <summary>Do beasts and people come through a winter? Runs from the first of August to the first of April, and can keep the August world to start from again.</summary>
    static int Winter(string[] a)
    {
        var file = a.FirstOrDefault(f => f.EndsWith(".howdy")); World w; void Go(World q) { q.Tick(); q.Toasts.Clear(); q.Fx.Clear(); q.Player.Food = q.Player.Rest = 1; q.Player.Health = 100; }
        if (file != null && File.Exists(file)) w = World.Unpack(File.ReadAllBytes(file)); else { w = New(); while (Cal.Month(w.Day) != 7) Go(w); if (file != null) { File.WriteAllBytes(file, w.Pack()); Console.WriteLine("kept " + file); return 0; } }
        int N(Species k) => w.Animals.Count(x => x is { Dead: false } && x.Kind == k); var hay0 = w.Ledger.Used[(int)G.Hay]; var people = w.People.Count(p => p.Alive); var was = new[] { Species.Cow, Species.Deer, Species.Rabbit, Species.Wolf, Species.Bison }.ToDictionary(k => k, N); var low = was.ToDictionary(k => k.Key, k => k.Value); var m = -1; var coldest = 99f;
        while (Cal.Month(w.Day) != 3) { for (var i = 0; i < 1200; i++) Go(w); coldest = Math.Min(coldest, w.Sky.Temp); foreach (var k in was.Keys) low[k] = Math.Min(low[k], N(k)); if (Cal.Month(w.Day) != m) { m = Cal.Month(w.Day); Console.WriteLine($"    {Cal.Date(w.Day),-20}{w.Sky.Temp,4:0} C  grass {w.Mean(q => q.Grass):0.00}  " + string.Join("  ", was.Keys.Select(k => $"{k} {N(k)}")) + $"  hay on ranches {w.Buildings.Where(b => b.Kind == BKind.Ranch).Sum(b => b.Stock[(int)G.Hay])}  people {w.People.Count(p => p.Alive)}"); } }
        Say(coldest < -10, $"a hard winter, {coldest:0} C at the worst"); Say(low[Species.Cow] > was[Species.Cow] * 0.6f, $"cattle {was[Species.Cow]} to {N(Species.Cow)}, never under {low[Species.Cow]}, on {w.Ledger.Used[(int)G.Hay] - hay0} hay"); Say(low[Species.Deer] >= 8, $"deer {was[Species.Deer]} to {N(Species.Deer)}, never under {low[Species.Deer]}"); Say(low[Species.Rabbit] >= 20, $"rabbits {was[Species.Rabbit]} to {N(Species.Rabbit)}, never under {low[Species.Rabbit]}"); Say(w.People.Count(p => p.Alive) > people * 0.95f, $"people {people} to {w.People.Count(p => p.Alive)}");
        var bad = 0; w.Settle(); var t = w.TotalGoods(); for (var i = 0; i < Goods.N; i++) if (t[i] != w.Ledger.Expected(i)) bad++; Say(bad == 0 && w.TotalMoney() == w.Ledger.ExpectedMoney, "the books balance"); return _bad == 0 ? 0 : 1;
    }

    /// <summary>How long do the dry spells last? Thirty years of weather, one after another.</summary>
    static void Rain()
    {
        var seeds = new[] { 1899, 7, 42, 1234, 99, 5150 }; var worst = new List<int>(); int dry = 0, days = 0, y = 0; var hist = new int[4]; var gate = new object();
        Parallel.ForEach(seeds, new ParallelOptions { MaxDegreeOfParallelism = 3 }, seed =>
        {
            var w = World.Create(seed, "Cole", "Harlan", false); int spell = 0, gap = 0, d = 0, wetDays = 0; var spells = new List<int>(); var gaps = new List<int>(); var parched = 0;
            foreach (var (wet, moist) in w.RainForTest(Cal.DaysPerYear * 10)) { d++; if (moist < 0.08f) { parched++; spell++; } else { if (spell > 0) spells.Add(spell); spell = 0; } if (wet) { wetDays++; if (gap > 0) gaps.Add(gap); gap = 0; } else gap++; }
            spells.Add(spell); gaps.Add(gap); lock (gate) { worst.Add(spells.Max()); dry += parched; days += d; y += wetDays; Console.WriteLine($"    land {seed}: {wetDays * 100 / d} % of days wet, parched {parched} of {d} days, longest {spells.Max()}; longest without rain: {string.Join(", ", gaps.OrderByDescending(g => g).Take(6))} days"); }
        });
        Say(dry < days * 0.10f, $"drought is the exception, {dry * 100f / days:0.0} % of the time"); Say(worst.Max() <= 18, $"and none lasts longer than a season ({worst.Max()} days)");
    }

    /// <summary>Who freezes and who starves, and where were they? cold SAVE month [OUT]: runs from the save to the first of a month (0 is January), and can keep that world.</summary>
    static int Cold(string[] a)
    {
        var w = World.Unpack(File.ReadAllBytes(a[0])); var stop = int.Parse(a[1]); var gone = w.People.Where(p => !p.Alive).Select(p => p.Id).ToHashSet(); var outside = new Dictionary<int, (float since, string trail)>(); var n = new Dictionary<string, int>(); long outNow = 0, all = 0; var cold = 0; var told = -1;
        while (Cal.Month(w.Day) != stop)
        {
            for (var i = 0; i < 300; i++) { w.Tick(); w.Toasts.Clear(); w.Fx.Clear(); w.Player.Food = w.Player.Rest = w.Player.Warm = 1; w.Player.Health = 100; }
            foreach (var p in w.People) if (p.Alive && !p.IsPlayer) { all++; if (p.In < 0) outNow++; if (p.Warm < 0.05f) cold++; if (p.In >= 0) outside.Remove(p.Id); else { var had = outside.TryGetValue(p.Id, out var was); var t0 = had ? was.since : (float)w.Time; var tr = had ? was.trail : ""; var now = $"{p.Doing ?? "-"}/{p.Pose}"; if (!tr.EndsWith(now)) tr += " > " + now; outside[p.Id] = (t0, tr.Length > 190 ? tr[^190..] : tr); } }
            if (w.Day % 4 == 0 && w.Day != told) { told = w.Day; int Food(Building b) => Goods.Food.Sum(g => b.Stock[(int)g]); var shops = w.Buildings.Where(b => b.Kind is BKind.Store or BKind.Bakery && b.Biz is { Closed: false }).ToList(); Console.WriteLine($"   {Cal.Date(w.Day)} {w.Sky.Temp:0} C: food in shops {shops.Sum(Food)}, in homes {w.Buildings.Where(b => b.Biz == null).Sum(Food)}, on farms {w.Buildings.Where(b => b.Kind == BKind.Farm).Sum(Food)}; shops without any {shops.Count(b => Food(b) == 0)} of {shops.Count}; hungry {w.People.Count(p => p.Alive && p.Food < 0.15f)}; wagons out {w.Vehicles.Count(v => !v.Gone && v.Driver >= 0)}, left standing {w.Vehicles.Count(v => !v.Gone && v.Driver < 0 && w.B(v.Biz) is { } o && Vector2.Distance(o.Center, new(v.X, v.Y)) > 60)}; chilled {w.People.Count(p => p.Alive && p.Warm < 0.24f)}, clothes in shops {shops.Sum(b => b.Stock[(int)G.Clothes])}"); }
            foreach (var p in w.People) if (!p.Alive && gone.Add(p.Id)) { n[p.Cause ?? "?"] = n.GetValueOrDefault(p.Cause ?? "?") + 1; if (p.Cause is "froze to death" or "starved") Console.WriteLine($"    {Cal.Date(w.Day)} {w.Sky.Temp:0} C {p.Name}, {w.Day - p.BornDay} days old, gang {p.Gang}, job {(w.B(p.Job)?.Kind.ToString() ?? "-")}, home {(w.B(p.Home)?.Kind.ToString() ?? "-")}, {Goods.Money(p.Money)}, food {p.Food:0.0} cloth {p.Cloth:0.0}, at {p.X:0},{p.Y:0} in {p.In}, out {(outside.TryGetValue(p.Id, out var o) ? ((float)w.Time - o.since) / 60 : 0):0} h:{(o.trail ?? "")}"); }
        }
        Console.WriteLine($"  {outNow * 100f / all:0.0} % of the time out of doors, {cold * 100f / all:0.00} % chilled through; clothes {w.People.Where(p => p.Alive && p.Adult(w.Day)).Average(p => p.Cloth):0.00} on grown people, {w.People.Where(p => p.Alive && !p.Adult(w.Day)).Average(p => p.Cloth):0.00} on children; {w.People.Count(p => p.Alive)} alive; books {(w.TotalMoney() == w.Ledger.ExpectedMoney ? "balance" : "DO NOT BALANCE")}; " + string.Join(", ", n.Select(k => $"{k.Key} {k.Value}"))); if (a.Length > 2) { File.WriteAllBytes(a[2], w.Pack()); Console.WriteLine("  kept " + a[2]); } return 0;
    }

    /// <summary>The same August twice: once with everything running, once with the weather alone.</summary>
    static int Compare(string file)
    {
        foreach (var whole in new[] { true, false })
        {
            var w = World.Unpack(File.ReadAllBytes(file)); float h = 0, p = 0, c = 0, r = 0, t = 0; var n = 0; void Note() { h += w.Sky.Humid; p += w.Sky.Pressure; c += w.Sky.Cloud; r += w.Sky.Rain; t += w.Sky.Trend; n++; if (n % 24 == 0) Console.WriteLine($"    {(whole ? "whole" : "alone")} day {n / 24}: humid {h / 24:0.00} pressure {p / 24:0.00} cloud {c / 24:0.00} rain {r / 24:0.00} trend {t / 24:0.00} water {w.Mean(q => q.Moist):0.00}"); if (n % 24 == 0) h = p = c = r = t = 0; }
            if (whole) for (var i = 0; i < 24 * 8; i++) { for (var k = 0; k < 600; k++) { w.Tick(); w.Toasts.Clear(); w.Fx.Clear(); } w.Player.Food = w.Player.Rest = 1; Note(); } else foreach (var _ in w.HoursForTest(24 * 8)) Note();
        }
        return 0;
    }

    static void Year(string file)
    {
        var w = New(); Say(Cal.Year(w.Day) == 1886, $"a new book begins in {Cal.Date(w.Day)}"); Say(w.Towns.All(t => t.FoundedYear < 1886), "every town is older than that"); var odd = w.Landmarks.SelectMany(l => System.Text.RegularExpressions.Regex.Matches(l.Story ?? "", @"\b1[89]\d\d\b").Select(x => int.Parse(x.Value))).Where(y => y > 1886).ToList(); Say(odd.Count == 0, "and so is every old story" + (odd.Count > 0 ? ", but " + string.Join(", ", odd) : ""));
        var later = w.Events.Where(e => e.Time > w.Time).ToList(); Say(later.Count == 0, "nothing in the chronicle lies ahead"); if (file != null) { var o = World.Unpack(File.ReadAllBytes(file)); Say(Cal.Year(o.Day) == 1899 && o.StartYear == 1899, $"a book begun earlier stays in {Cal.Date(o.Day)}"); } var again = World.Unpack(w.Pack()); Say(Cal.Year(again.Day) == 1886, "and the new one comes back in 1886");
    }
}
