using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using HowdySim.Sim;

/// <summary>Several players in one world: that nothing of one is blamed on, paid by or done to another.</summary>
static class SeatTest
{
    static int _bad; static readonly List<string> _notes = new();
    static void Is(bool ok, string what) { if (!ok) _bad++; Console.WriteLine($"  {(ok ? "ok" : "!!")} {what}"); }

    public static int Run(string[] a)
    {
        string Arg(string k, string d) => a.FirstOrDefault(x => x.StartsWith(k + "=")) is { } v ? v[(k.Length + 1)..] : d; var what = a.FirstOrDefault() ?? "fields";
        if (what == "fields") return Fields(); var w = World.Unpack(File.ReadAllBytes(Arg("load", null)));
        if (what == "two") Two(w, int.Parse(Arg("ticks", "6000"))); else if (what == "chaos") Chaos(w, int.Parse(Arg("ticks", "6000")), int.Parse(Arg("robot", "1")), a.Contains("calm"), int.Parse(Arg("players", "2")), Arg("dump", null));
        w.EndScouts(); if (typeof(World).GetField("Unsure") is { } f && f.GetValue(null) is Dictionary<string, int> u) { Console.WriteLine($"player state used while nobody was served: {u.Count} places"); foreach (var (k, n) in u.OrderByDescending(x => x.Value)) Console.WriteLine($"  {n,7} {k}"); }
        Console.WriteLine(_bad == 0 ? "all well" : $"{_bad} faults"); return _bad == 0 ? 0 : 1;
    }

    /// <summary>Every field of the world has to be known as shared. One that belongs to a player goes into Seat instead.</summary>
    static int Fields()
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly; string Name(FieldInfo f) => f.Name.StartsWith('<') ? f.Name[1..f.Name.IndexOf('>')] : f.Name;
        var there = typeof(World).GetFields(all).Select(Name).ToHashSet(); var known = SeatMarks.Shared.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).ToHashSet(); var saved = SeatMarks.Saved.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => x + "0").ToHashSet();
        foreach (var n in there) if (!known.Contains(n) && !saved.Contains(n)) Is(false, $"World.{n} is marked neither seat nor shared. If every player has their own it belongs in Seat, otherwise name it in SeatMarks.Shared.");
        foreach (var n in known) if (!there.Contains(n)) Is(false, $"SeatMarks.Shared names {n}, and the world has no such field."); foreach (var n in saved) Is(there.Contains(n), $"{n} keeps its place in the save");
        var seat = typeof(Seat).GetFields(all).Select(Name).ToHashSet(); foreach (var n in saved) Is(seat.Contains(n[..^1]), $"Seat has {n[..^1]}"); foreach (var n in seat) if (there.Contains(n)) Is(false, $"{n} is in the world and in Seat");
        Console.WriteLine($"{there.Count} fields in the world, {seat.Count} in a seat. {(_bad == 0 ? "all well" : $"{_bad} faults")}"); return _bad == 0 ? 0 : 1;
    }

    static readonly Dictionary<Seat, List<string>> _heard = new();
    static List<string> Heard(Seat s) => _heard.TryGetValue(s, out var l) ? l : _heard[s] = new();
    static void Tick(World w) { w.Tick(); w.Fx.Clear(); foreach (var s in w.Seats) { Heard(s).AddRange(s.Toasts); s.Toasts.Clear(); } }
    static void Put(World w, Person p, Building b, Spot? at = null)
    {
        if (p.Riding >= 0) w.Dismount(p); if (p.Driving >= 0) w.LeaveWagon(p); if (at == null) { p.In = -1; p.Level = 0; p.X = p.LastX = b.Front.X; p.Y = p.LastY = b.Front.Y; return; }
        var s = w.PlanOf(b).Spots.Find(q => q.Kind == at); var o = b.ToWorld(s.U, s.V); p.In = b.Id; p.Level = s.Level; p.X = p.LastX = o.X; p.Y = p.LastY = o.Y;
    }
    static string State(World w, Seat s) { var p = w.P(s.Body); return $"{p.Money} {s.Me.Bank} {p.Bounty} {s.Me.MaskBounty} {s.Me.Robberies} {s.Me.Kills} {p.JailUntil > w.Time} {string.Join(",", p.Inv.Select((n, i) => (n, i)).Where(x => x.n > 0).Select(x => $"{(G)x.i}{x.n}"))}"; }

    static void Two(World w, int ticks)
    {
        Console.WriteLine($"the old save: {w.Seats.Count} seat, {w.People.Count} people, {Cal.Clock(w.Time)} on day {w.Day}"); Is(w.Seats.Count == 1 && w.Guests == null, "one seat, nothing about others"); Is(DetTest.Books(w) == 0, "its books are right");
        var a = w.Seats[0]; var b = w.AddSeat("key-of-bess", "Bess", "Rowe", true); var pa = w.P(a.Body); var pb = w.P(b.Body); Is(b.Body == w.People.Count - 1 && pb.IsPlayer && pb.First == "Bess", $"Bess is person {b.Body}"); Is(DetTest.Books(w) == 0, "what Bess came with is written down"); Is(w.AddSeat("key-of-bess", "Other", "Name", false) == b, "the same key gives the same seat");
        var t = w.Towns.OrderByDescending(q => q.Pop).First(); var shop = w.Buildings.Find(q => q.Town == t.Id && q.Biz is { Closed: false } && q.Kind == BKind.Store && World.Free(q, G.Canned) > 8); var law = w.Find(t.Id, BKind.Sheriff);
        foreach (var p in new[] { pa, pb }) { p.Health = 100; p.Food = p.Rest = 1; p.Riding = p.Driving = -1; p.Bounty = 0; } using (w.As(a)) { a.Me.Crew.Clear(); a.Me.MaskBounty = 0; if (a.Me.Masked) w.SetMask(false); if (w.InBed) w.GetUp(); }
        w.Warrants.RemoveAll(x => x.Who == a.Body); foreach (var e in w.Events) if (e.Who == a.Body) { e.Weight = 0; foreach (var p in w.People) p.Knows.Remove(e.Id); } var start = w.Time; long k = 0; var foe = -1; void Go(int n, Action each = null) { for (var i = 0; i < n; i++, k++) { foreach (var p in new[] { pa, w.P(b.Body) }) if (p.Alive) { p.Food = Math.Max(p.Food, 0.5f); p.Health = p == pa ? 100 : p.Health; } each?.Invoke(); Tick(w); if (pa.FoeUntil > w.Time && pa.FoeId != foe) { foe = pa.FoeId; var q = w.P(foe); Console.WriteLine($"     {Cal.Clock(w.Time)} the host is at odds with {q?.Name}, {q?.Doing}: {string.Join(" ", q?.Plan.Select(x => $"{x.K} {x.A}") ?? [])}"); } } }
        void Give(Person p, long c) { p.Money += c; w.Ledger.MoneyIn += c; } Give(pa, 20000); Give(pb, 20000);

        Console.WriteLine("both shop at once"); Put(w, pa, shop, Spot.Customer); Put(w, pb, shop, Spot.Customer); var (ma, mb, ca, cb, till) = (pa.Money, pb.Money, pa.Inv[(int)G.Canned], pb.Inv[(int)G.Canned], shop.Biz.Till); long paidA = 0, paidB = 0;
        for (var i = 0; i < 3; i++) { using (w.As(a)) { var c = pa.Money; w.Sell(shop, pa, G.Canned, 1); paidA += c - pa.Money; } using (w.As(b)) { var c = pb.Money; w.Sell(shop, pb, G.Canned, 2); paidB += c - pb.Money; } Go(5); }
        Is(pa.Inv[(int)G.Canned] - ca == 3 && ma - pa.Money == paidA && paidA > 0, $"the host has 3 tins for {paidA}"); Is(pb.Inv[(int)G.Canned] - cb == 6 && mb - pb.Money == paidB && paidB > paidA, $"Bess has 6 tins for {paidB}"); Is(DetTest.Books(w) == 0, "books");

        Console.WriteLine("Bess buys land"); int lx = 0, ly = 0; for (var i = 0; i < 4000 && lx == 0; i++) { int x = t.CX - 400 + i * 37 % 800, y = t.CY - 400 + i * 53 % 800; if (x > 10 && y > 10 && w.PlotCheck(x, y, 14, 14) == null) (lx, ly) = (x, y); } (ma, mb) = (pa.Money, pb.Money); string got; using (w.As(b)) got = w.BuyPlot(lx, ly, 14, 14); var lot = w.Plots[^1]; Is(got == null && lot.Owner == b.Body && pb.Money < mb && pa.Money == ma, $"a plot for {mb - pb.Money} {got}");
        using (w.As(a)) { Is(w.SellPlot(lot) != null && w.SetUse(lot, PlotUse.Home) != null && !lot.Sold, "the host can neither sell it nor say what it is for"); Is(w.BuyPlot(lx, ly, 14, 14)?.Contains("Bess Rowe") == true && w.StakeCheck(BKind.Shack, lx + 2, ly + 2, 0)?.Contains("Bess Rowe") == true, "nor buy it again, nor build on it"); } using (w.As(b)) Is(w.SetUse(lot, PlotUse.Home) == null && lot.Use == PlotUse.Home, "Bess can"); Is(DetTest.Books(w) == 0, "books");

        Console.WriteLine("Bess robs somebody in the street, the host stands by"); a.Ctl = new Controls(); b.Ctl = new Controls(); w.ImportGood(pb.Inv, G.Revolver, 1); foreach (var g in Goods.Rounds) w.ImportGood(pb.Inv, g, 12);
        var bar = w.Buildings.Where(q => q.Town == t.Id && q.Done && !q.Ruined).OrderByDescending(q => w.PeopleNear(q.Center.X, q.Center.Y, 25).Count(x => x.In < 0 && x.Alive && !x.IsPlayer && x.Adult(w.Day) && x.Pose != Pose.Sleep)).First(); var from = w.Events.Count; var stood = State(w, a); var like = new Dictionary<int, float>(); foreach (var p in w.People) if (p.Rels.TryGetValue(a.Body, out var r)) like[p.Id] = r.Like;
        var tries = 0; for (; tries < 60 && !w.Warrants.Exists(x => x.Who == b.Body); tries++)
        {
            Person v = null; foreach (var q in w.PeopleNear(bar.Center.X, bar.Center.Y, 120)) if (q.In < 0 && q.Alive && !q.IsPlayer && q.Adult(w.Day) && q.Pose != Pose.Sleep && q.Surrender <= 0 && q.Money > 100 && q.Driving < 0) { v = q; break; }
            if (v != null) { pa.In = pb.In = -1; pa.X = pa.LastX = v.X + 5; pa.Y = pa.LastY = v.Y; pb.X = pb.LastX = v.X + 1; pb.Y = pb.LastY = v.Y; using (w.As(b)) { w.TakeUp(pb, G.Revolver); w.Threaten(v); } } Go(20);
        }
        Is(w.Warrants.Exists(x => x.Who == b.Body), $"Bess is wanted after {tries} goes: {Goods.Money(pb.Bounty)}, {b.Me.Robberies} robberies"); Is(!w.Warrants.Exists(x => x.Who == a.Body) && pa.Bounty == 0, "nobody wants the host"); Is(!w.Events.Skip(from).Any(e => e.Who == a.Body && e.Amount > 0), "no crime in the host's name"); Is(State(w, a) == stood, "the host has what they had"); if (State(w, a) != stood) Console.WriteLine($"     {stood}\n     {State(w, a)}");
        var worse = w.People.Count(p => like.TryGetValue(p.Id, out var l) && p.Rels.TryGetValue(a.Body, out var r) && r.Like < l - 0.05f); Is(worse == 0, $"{worse} people like the host less for it"); Is(!Heard(a).Exists(x => x.Contains("wanted in")) && Heard(b).Exists(x => x.Contains("wanted in")), "only Bess was told of the price on them"); Is(DetTest.Books(w) == 0, "books");

        Console.WriteLine("the law takes Bess, and only Bess"); ma = pa.Money; if (law != null) Put(w, pb, law); if (law != null) { pa.In = -1; pa.X = pa.LastX = pb.X + 2; pa.Y = pa.LastY = pb.Y; } b.Ctl.Surrender = true; var waited = 0; for (; waited < 1500 && pb.JailUntil < w.Time; waited += 10) { Go(10); if (waited == 600) foreach (var q in w.People) if (q.Alive && q.Town == t.Id && w.IsLaw(q) && q.JailUntil < w.Time && !q.IsPlayer) { q.Plan.Clear(); q.In = -1; q.Level = 0; q.X = pb.X + 3; q.Y = pb.Y; q.Plan.Add(new PlanStep(Step.Arrest) { A = b.Body }); q.Path = null; break; } } b.Ctl.Surrender = false;
        Is(pb.JailUntil > w.Time, $"Bess is in the cells after {waited / 10} minutes"); Is(pa.JailUntil <= w.Time && pa.JailAt < 0 && pa.In != pb.JailAt && pa.Surrender <= 0, "the host walks free"); Is(pa.Money == ma, "the host paid no fine"); Is(!w.Warrants.Exists(x => x.Who == b.Body), "Bess's account is settled"); Is(!Heard(a).Exists(x => x.Contains("settled") || x.Contains("Hold H")), "the host was not told to give up"); foreach (var x in Heard(a).Distinct()) Console.WriteLine($"     told the host: {x}"); Is(DetTest.Books(w) == 0, "books");

        Console.WriteLine("the host sleeps while Bess sits in the cells and comes out"); var inn = w.Buildings.Find(q => q.Town == t.Id && q.Kind == BKind.Hotel && q.Biz is { Closed: false }) ?? w.Buildings.Find(q => World.Lets(q) && q.Biz is { Closed: false }); string no = "no inn";
        if (inn != null) { using (w.As(a)) { Put(w, pa, inn, Spot.Customer); no = w.RentRoom(inn); var i = a.Me.RoomBed; if (i >= 0) { var s = w.PlanOf(inn).Spots[i]; var o = inn.ToWorld(s.U, s.V); pa.In = inn.Id; pa.Level = s.Level; pa.X = pa.LastX = o.X; pa.Y = pa.LastY = o.Y; no = w.SitOnBed(); } } using (w.As(b)) Is(w.Register(inn).Exists(l => l.Guest == a.Body) == (a.Me.RoomAt == inn.Id), "the register shows the host to Bess"); }
        Go(80, () => { using (w.As(a)) if (w.OnEdge) w.SleepUntil(w.Time + 200); }); using (w.As(a)) Is(w.Dozing && pa.Pose == Pose.Sleep, $"the host is asleep {no}"); using (w.As(b)) Is(!w.InBed && !w.Dozing, "Bess is not in that bed"); pa.Rest = 0.3f; pb.JailUntil = Math.Min(pb.JailUntil, w.Time + 20); Go(400); Is(pb.JailUntil <= w.Time && pb.In != law?.Id && Heard(b).Exists(x => x.Contains("free citizen")), "Bess is out again"); using (w.As(a)) Is(w.Dozing, "and the host still asleep"); Is(!Heard(a).Exists(x => x.Contains("free citizen")), "the host was told nothing of it"); Go(1700); using (w.As(a)) Is(!w.Dozing && a.Woken != null, $"the host woke: {a.Woken}"); using (w.As(a)) { if (w.InBed) w.GetUp(); }

        Console.WriteLine("Bess dies and begins again"); var home = State(w, a); var body = w.P(b.Body); b.Me.Bank += 700; w.Ledger.MoneyIn += 700; var n = w.People.Count; w.P(a.Body).With(b.Body).Like = 0.4f; using (w.As(b)) w.Hurt(body, 500, -1, "fell off a roof"); Go(30); Is(body.Dead && pa.Alive, "Bess is dead, the host is not"); Is(DetTest.Books(w) == 0, "books");
        using (w.As(b)) w.NewLife("Nell", "Rowe", true); pb = w.P(b.Body); Is(pb != body && pb.First == "Nell" && pb.Alive && pb.IsPlayer && w.P(n) == body && !body.IsPlayer && body.Id == n, $"Nell is person {b.Body}, Bess lies at {n}"); Is(b.Me.Deaths == 1 && a.Me.Deaths == 0 && b.Me.Bank == 0, "the notebook is new, and it is not the host's"); Is(State(w, a) == home, "the host has lost nothing by it"); Is(pa.Rels.ContainsKey(n) && !pa.Rels.ContainsKey(b.Body), "the host remembers Bess, not Nell"); Is(w.Seats.Count == 2 && w.You == a.Body, "the host is served again"); Go(100); Is(DetTest.Books(w) == 0, "books");

        Console.WriteLine("saved and opened, leaving and coming back"); Give(pb, 1234); pb.With(3).Like = 0.33f; b.Me.Journal.Add("a line of Nell's"); b.TrainStop = -1; b.Chamber[(int)G.Revolver] = 4; var held = State(w, b); var bytes = w.Pack(); var w2 = World.Unpack(bytes); var b2 = w2.Seats[1]; Is(w2.Seats.Count == 2 && b2.Left && w2.P(b2.Body).Out && b2.Key == "key-of-bess", "Nell is in the save, and not in the world"); Is(DetTest.Books(w2) == 0, "its books are right");
        var q2 = w2.P(b2.Body); var (x2, y2) = (q2.X, q2.Y); var a2 = w2.Seats[0]; for (var i = 0; i < 300; i++) { w2.P(a2.Body).Food = 1; Tick(w2); } Is(q2.X == x2 && q2.Y == y2 && q2.Money == pb.Money && !w2.PeopleNear(x2, y2, 1).Contains(q2), "Nell is nowhere to be met, with everything still theirs"); Is(w2.AddSeat("key-of-bess", "X", "Y", false) == b2 && !b2.Left && !q2.Out && q2.First == "Nell", "by the key Nell is back"); Is(State(w2, b2) == held, "with what they had"); if (State(w2, b2) != held) Console.WriteLine($"     {held}\n     {State(w2, b2)}"); Is(b2.Me.Journal.Contains("a line of Nell's") && q2.LikeOf(3) == 0.33f && b2.Chamber[(int)G.Revolver] == 4 && b2.Me.Deaths == 1, "and what they had written, and who they like, and four in the gun"); for (var i = 0; i < 100; i++) Tick(w2); Is(w2.PeopleNear(q2.X, q2.Y, 1).Contains(q2), "and can be met"); Is(DetTest.Books(w2) == 0, "books"); w2.EndScouts();
        w.RemoveSeat(b); Go(100); Is(b.Left && pb.Out && w.Seats.Count == 2, "Nell left the running game"); Is(DetTest.Books(w) == 0, "books"); w.AddSeat("key-of-bess", null, null, false); Go((int)Math.Max(100, ticks - k)); Is(DetTest.Books(w) == 0, $"books after {(w.Time - start) / 60:0.0} hours"); Is(!w.Events.Skip(from).Any(e => e.Who == a.Body && e.Amount > 0) && pa.Bounty == 0, "and still nothing in the host's name");
        Console.WriteLine($"told the host: {string.Join(" | ", Heard(a).TakeLast(12))}"); Console.WriteLine($"told Bess: {string.Join(" | ", Heard(b).TakeLast(25))}");
    }

    /// <summary>Two or more who try everything at once, each with their own hands. With calm the first only walks about, and must come to no harm by what the others do.</summary>
    static void Chaos(World w, int ticks, int seed, bool calm, int players, string dump)
    {
        for (var i = 1; i < players; i++) w.AddSeat("p" + i, "Guest" + i, "Rowe", i % 2 == 1); var bots = w.Seats.Select((_, i) => new Robot(seed + i * 100)).ToList(); var l = new List<double>(); var i0 = 0; foreach (var s in w.Seats) { var q = w.Towns[i0++ == 0 || !calm ? seed % w.Towns.Count : (seed + i0) % w.Towns.Count]; int x = q.CX, y = q.CY; w.NearestOpen(ref x, ref y, 8); var p = w.P(s.Body); p.X = p.LastX = x; p.Y = p.LastY = y; p.In = -1; p.Riding = p.Driving = -1; }
        var a = w.Seats[0]; var pa = w.P(a.Body); if (calm) { w.Warrants.RemoveAll(x => x.Who == a.Body); pa.Bounty = 0; a.Me.MaskBounty = 0; if (a.Me.Masked) w.SetMask(false); pa.Money += 9000; w.Ledger.MoneyIn += 9000; a.Me.Crew.Clear(); } var from = w.Events.Count; var had = pa.Money; var faults = new SortedDictionary<string, int>(); var leave = new Random(seed); var was = State(w, a);
        for (var k = 0; k < ticks; k++)
        {
            for (var i = 0; i < bots.Count; i++) { var s = w.Seats[i]; if (s.Left) { if (leave.Next(300) == 0) w.AddSeat(s.Key, null, null, false); continue; } if (i > 0 && leave.Next(2500) == 0) { bots[i].Did["leave"] = bots[i].Did.GetValueOrDefault("leave") + 1; w.RemoveSeat(s); continue; } using (w.As(s)) { if (i == 0 && calm) { pa.Food = pa.Rest = 1; pa.Health = 100; w.Ctl.MX = MathF.Cos(k / 300 * 1.7f); w.Ctl.MY = MathF.Sin(k / 300 * 1.7f); } else bots[i].Hands(w); } }
            var m = pa.Money; var t0 = Stopwatch.GetTimestamp(); try { Tick(w); } catch (Exception e) when (e is not OutOfMemoryException) { var at = e.GetType().Name + " " + string.Join(" < ", e.StackTrace!.Split('\n').Where(x => x.Contains("HowdySim.Sim")).Take(3).Select(x => x.Trim().Split(" in ")[0])); faults[at] = faults.GetValueOrDefault(at) + 1; if (faults.Values.Sum() > 20) break; } l.Add(Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
            if (w.Served != a) { faults["served seat not put back"] = 1; w.Serve(a); } if (calm && pa.Money != m) Console.WriteLine($"  {Cal.Clock(w.Time)} the host's money went from {m} to {pa.Money}: {string.Join(" | ", Heard(a).TakeLast(2))}");
            if ((k + 1) % 2000 == 0) Console.WriteLine($"{k + 1,6} {Cal.Clock(w.Time)} {string.Join("; ", w.Seats.Select(s => $"{w.P(s.Body).Name} {Goods.Money(w.P(s.Body).Money)}, wanted {w.P(s.Body).Bounty}/{s.Me.MaskBounty}, {(w.P(s.Body).JailUntil > w.Time ? "jailed" : s.Left ? "left" : "about")}"))}, ledger faults {DetTest.Books(w)}");
        }
        l.Sort(); Console.WriteLine($"mean {l.Average():0.00} ms, median {l[l.Count / 2]:0.00}, {l.Count} ticks"); foreach (var (f, n) in faults) Is(false, $"{n} x {f}"); for (var i = 0; i < bots.Count; i++) { Console.WriteLine($"{w.P(w.Seats[i].Body).Name}: {string.Join(", ", bots[i].Did.Select(d => $"{d.Key} {d.Value}"))}"); foreach (var d in bots[i].Did.Keys.Where(x => x.StartsWith("!!"))) Is(false, d); }
        Is(DetTest.Books(w) == 0, "books"); foreach (var s in w.Seats) foreach (var x in w.Warrants) if (x.Who == s.Body && !w.Events.Exists(e => e.Who == s.Body && e.Amount > 0)) Is(s == a && !calm, $"a warrant for {w.P(s.Body).Name} without a deed");
        if (calm) { var mine = w.Events.Skip(from).Where(e => e.Who == a.Body && e.Amount > 0).ToList(); Is(mine.Count == 0, $"{mine.Count} deeds in the host's name: {string.Join(" | ", mine.Take(3).Select(e => e.Text))}"); Is(pa.Bounty == 0 && a.Me.MaskBounty == 0 && !w.Warrants.Exists(x => x.Who == a.Body), "the host is wanted for nothing"); Is(pa.JailUntil < w.Time && pa.JailAt < 0, "the host was not locked up"); Console.WriteLine($"  the host before {was}\n  the host after  {State(w, a)}"); Console.WriteLine($"  told the host: {string.Join(" | ", Heard(a).Distinct().TakeLast(30))}"); }
        var bytes = w.Pack(); var w2 = World.Unpack(bytes); Is(DetTest.Books(w2) == 0 && w2.Seats.Count == players, "saved and opened with books right"); if (dump != null) { File.WriteAllBytes(dump + "1.json", w2.Plainly()); var w3 = World.Unpack(w2.Pack()); File.WriteAllBytes(dump + "2.json", w3.Plainly()); w3.EndScouts(); } w2.EndScouts();
    }
}
