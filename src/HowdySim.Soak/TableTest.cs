using System.Numerics;
using HowdySim.Sim;

/// <summary>Poker in the saloons: poker night [seed] | play [seed] | cheat [seed] | two [seed]</summary>
static class TableTest
{
    static int _bad; static World _w; static void Is(bool ok, string s) { Console.WriteLine($"  {(ok ? "ok  " : "BAD ")} {s}"); if (!ok) _bad++; }
    static void Go(Func<bool> until, double minutes, Action each = null) { for (var i = 0; i < minutes * 10; i++) { foreach (var s in _w.Seats) if (_w.P(s.Body) is { Alive: true } p) { p.Food = p.Rest = p.Warm = 1; p.Dry = 0; p.Health = 100; } _w.Tick(); _w.Fx.Clear(); each?.Invoke(); if (until != null && until()) return; } }
    static void Give(Person p, long c) { p.Money += c; _w.Ledger.MoneyIn += c; }
    static Building Saloon() { var w = _w; return w.Buildings.Where(b => b.Kind == BKind.Saloon && b.Done && b.Biz is { Closed: false } && b.Tier != Tier.Poor).OrderByDescending(b => w.T(b.Town)?.Pop ?? 0).First(); }
    /// <summary>Some townspeople with money in their pockets, sitting in the saloon with nothing to do.</summary>
    static List<Person> Crowd(Building b, int n, long cents) { var w = _w; var l = w.People.Where(p => p.Alive && !p.IsPlayer && p.Town == b.Town && p.Adult(w.Day) && p.Pious < 0.7f && p.Job != b.Id && p.Gang < 0 && p.JailUntil < w.Time && p.In >= 0 && w.B(p.In)?.Kind != BKind.Sheriff).OrderBy(p => p.Pious).Take(n).ToList(); foreach (var p in l) { if (p.Money < cents) Give(p, cents - p.Money); p.Plan.Clear(); p.Riding = p.Driving = -1; p.In = b.Id; p.Level = 0; var at = b.DoorIn; p.X = p.LastX = at.X; p.Y = p.LastY = at.Y; p.Greed = MathF.Max(p.Greed, 0.6f); p.Thirst = MathF.Max(p.Thirst, 0.6f); p.Plan.Add(new PlanStep(Step.GoIn) { A = b.Id, B = (int)Spot.Seat, C = 8 + l.IndexOf(p) }); p.Plan.Add(new PlanStep(Step.Wait) { Dur = 400, Pose = Pose.Sit }); p.Food = p.Rest = 1; p.Fun = 0.2f; } return l; }
    static void Place(Person p, Building b, bool table) { var pl = _w.PlanOf(b).Items; bool Room(int i) => pl[i].Kind == Furn.Table && pl[i].Level == 0 && !_w.Games.Exists(g => g.B == b.Id && g.Item == i && Array.IndexOf(g.At, -1) < 0); var k = -1; foreach (var g in _w.Games) if (g.B == b.Id && g.At.Any(_w.Ours) && Room(g.Item)) k = g.Item; if (k < 0) k = Enumerable.Range(0, pl.Count).First(Room); var t = pl[k]; var at = b.ToWorld(t.U + 0.75f, t.V + 0.75f); p.In = b.Id; p.Level = 0; p.X = p.LastX = at.X; p.Y = p.LastY = at.Y; p.Riding = p.Driving = -1; }
    static void Till(int hour) { Go(() => (int)(_w.Time / 60) % 24 == hour, 1500); }
    static void Move(Seat s, Action<PokerView> look = null) { using (_w.As(s)) { if (_w.AtTable is not { Turn: true } v) return; look?.Invoke(v); if (v.Phase == 1) { var me = v.Chairs.Find(c => c.You); var h = new Card[5]; for (var i = 0; i < 5; i++) h[i] = new(me.Hand[i * 2], me.Hand[i * 2 + 1]); _w.PokerChange(Poker.Keep(h)); } else _w.PokerBid(v.ToCall > v.Ante * 8 ? Wager.Fold : Wager.Call); } }

    public static int Run(string[] a)
    {
        var part = a.FirstOrDefault() ?? "night"; _w = World.Create(a.Length > 1 ? int.Parse(a[1]) : 7, "Cole", "Harlan", false); _w.Settle(); var w = _w; var me = w.Seats[0]; var p = w.Player;
        switch (part) { case "night": Night(); break; case "play": Play(); break; case "cheat": Cheat(); break; case "two": Two(); break; }
        Is(DetTest.Books(w) == 0, "money and goods add up"); Is(!w.People.Exists(x => x.Money < 0), "nobody has less than nothing"); Console.WriteLine(_bad == 0 ? "poker: all well" : $"poker: {_bad} BAD"); return _bad;
    }

    static void Night()
    {
        var w = _w; Till(14); var hands = new Dictionary<int, int>(); var places = new HashSet<int>(); var who = new HashSet<int>(); long most = 0; double odd = 0; var antes = new SortedSet<long>(); var watch = new System.Diagnostics.Stopwatch(); var strays = 0; var purse = w.People.ToDictionary(x => x.Id, x => x.Money);
        Go(() => (int)(w.Time / 60) % 24 == 3, 14 * 60, () => { foreach (var g in w.Games) { hands[g.Id] = g.Hands; if (g.Hands > 0) places.Add(g.B); antes.Add(g.Ante); foreach (var (id, up) in g.Up) { who.Add(id); most = Math.Max(most, Math.Abs(up)); } if (g.Deal != null) foreach (var c in g.Deal.Chairs) if (w.P(c.Who) is { } q && !c.Out && (q.In != g.B || Vector2.Distance(q.Pos, new(g.X, g.Y)) > 1.6f)) strays++; } });
        Console.WriteLine($"  one night: {hands.Count} games in {places.Count} of {w.Buildings.Count(b => b.Kind == BKind.Saloon && b.Done)} saloons, {hands.Values.Sum()} hands, {who.Count} players, antes {string.Join(" ", antes)} cents; the biggest win or loss {Goods.Money(most)}"); Is(hands.Values.Sum() > 10, "people play among themselves"); Is(strays == 0, $"and only those who sit at the table ({strays} strays)"); Is(w.Games.Count == 0 || w.Games.TrueForAll(g => g.Hands >= 0), "");
    }

    static void Play()
    {
        var w = _w; var me = w.Seats[0]; Till(18); var b = Saloon(); var l = Crowd(b, 4, 4000); var p = w.Player; if (p.Money < 5000) Give(p, 5000 - p.Money); Place(p, b, true); Go(null, 3); Place(p, b, true); var o = w.Options().Find(x => x.Act == Act.Poker); Is(o.Label != null, $"at a table one can play: {o.Label}"); var no = w.SitAtTable(o.Id); Is(no == null, no ?? "down one sits"); if (no != null) return;
        long start = p.Money; var hid = true; var turns = 0; var hands = 0; Go(() => w.AtTable == null || w.AtTable.Hands > 25, 900, () => { if (w.AtTable is { } t) hands = Math.Max(hands, t.Hands); Move(me, v => { turns++; foreach (var c in v.Chairs) if (c.Who >= 0 && !c.You && c.Hand != null) hid = false; }); });
        Is(hands > 8, $"{hands} hands with {turns} turns, {Goods.Money(Math.Abs(p.Money - start))} {(p.Money >= start ? "won" : "lost")}; {w.AtTable?.Word}"); Is(hid, "nobody's cards can be seen before they are shown"); var at = p.Pos; if (w.AtTable != null) w.LeaveTable(); Is(w.AtTable == null && p.Pose == Pose.Stand && Vector2.Distance(at, p.Pos) < 1.2f, "one can get up again"); var x0 = p.X; w.Ctl.MX = 0; Go(null, 1);
        // somebody who does not say anything
        Crowd(b, 4, 4000); Go(null, 3); Place(p, b, true); if (w.Options().Find(x => x.Act == Act.Poker) is { Label: not null } again && w.SitAtTable(again.Id) == null) { var was = w.AtTable.Hands; Go(() => w.AtTable == null || w.AtTable.Hands > was + 2, 600); Is(w.AtTable == null || w.AtTable.Hands > was + 1, "the others do not wait for ever"); if (w.AtTable != null) w.LeaveTable(); }
        // a save in the middle of a hand
        Crowd(b, 4, 4000); Go(null, 3); Place(p, b, true); if (w.Options().Find(x => x.Act == Act.Poker) is { Label: not null } third && w.SitAtTable(third.Id) == null) { Go(() => w.AtTable is { Turn: true }, 60); var w2 = World.Unpack(w.Pack()); Is(w2.TotalMoney() == w.TotalMoney() && w2.AtTable == null, "saved in the middle of a hand, nothing is lost"); for (var i = 0; i < 300; i++) w2.Tick(); Is(DetTest.Books(w2) == 0, "and it goes on"); }
    }

    static void Cheat()
    {
        var w = _w; var me = w.Seats[0]; Till(18); var b = Saloon(); var p = w.Player; Give(p, 20000); Place(p, b, true); var caught = 0; var slips = 0; var till = b.Biz.Till; Is(w.BuyPack() == null && me.Me.Sleeve == 2 && b.Biz.Till == till + 25, "a pack is paid for at the bar"); var crimes = w.Events.Count(e => e.Who == p.Id && e.Kind == Ev.Theft); List<int> with = null;
        for (var n = 0; n < 60 && caught == 0; n++)
        {
            Crowd(b, 4, 6000); Go(null, 3); Place(p, b, true); if (w.AtTable == null) { var o = w.Options().Find(x => x.Act == Act.Poker); if (o.Label == null || w.SitAtTable(o.Id) is { } no && no != null) { Go(null, 30); continue; } }
            Go(() => w.AtTable == null, 60, () => { if (w.AtTable is { Turn: true, Phase: 1 } v) { with = v.Chairs.Where(c => c.Who >= 0 && !c.You).Select(c => c.Who).ToList(); if (me.Me.Sleeve == 0) me.Me.Sleeve = 2; for (var i = 4; i >= 0 && w.AtTable != null; i--) if (w.PokerSlip(i) == null) { slips++; break; } } Move(me); }); if (w.Events.Count(e => e.Who == p.Id && e.Kind == Ev.Theft) > crimes) caught++;
        }
        Is(caught == 1 && w.AtTable == null, $"caught after {slips} cards from the sleeve"); var minds = with.Count(id => w.MindOf(w.P(id), p.Id).Any(m => m.Kind == Dent.Cheat)); Is(minds > 0, $"{minds} of {with.Count} will remember it"); Console.WriteLine("     " + w.Events.Last(e => e.Kind == Ev.Theft && e.Who == p.Id).Text);
        // called out: a real cheat, and somebody honest
        me.Me.Sleeve = 0; p.FoeUntil = 0; foreach (var id in with) w.Memos.Remove(id); foreach (var q in w.People) { q.FoeUntil = 0; if (!q.IsPlayer) q.With(0).Like = MathF.Max(0, q.With(0).Like); } p.Bounty = 0; w.Warrants.Clear(); foreach (var q in w.People) q.Knows.Clear(); var real = false; var wrong = false; for (var n = 0; n < 40 && !(real && wrong); n++)
        {
            var l = Crowd(b, 4, 6000); foreach (var q in l) { q.Honest = 0.02f; q.Temper = q.Brave = 0.1f; } p.Health = 100; Go(null, 3); Place(p, b, true); if (w.AtTable == null) { var o = w.Options().Find(x => x.Act == Act.Poker); if (o.Label == null || w.SitAtTable(o.Id) is { } no && no != null) { Go(null, 20); continue; } }
            Go(() => w.AtTable == null || real && wrong, 60, () => { var g = w.Games.Find(x => x.Deal != null && x.Deal.Chairs.Exists(c => c.Human)); if (g == null) { Move(me); return; } var crook = g.Deal.Chairs.Find(c => c.Crooked && !c.Human); var good = g.Deal.Chairs.Find(c => !c.Crooked && !c.Human && w.P(c.Who).Alive); if (crook != null && !real) { var q = w.P(crook.Who); var m = p.Money + 0; real = w.PokerAccuse(crook.Who) == null && w.AtTable == null; Is(real && q.Doing == "slinking off", $"{q.First} dealt from the bottom, is called out and leaves"); return; } if (crook == null && good != null && !wrong) { var q = w.P(good.Who); var like = q.With(0).Like; wrong = w.PokerAccuse(good.Who) == null; Is(wrong && q.With(0).Like < like - 0.2f, $"{q.First} did not, and takes offence: \"{q.Bubble}\""); return; } Move(me); });
        }
        Is(real && wrong, "both came up");
    }

    static void Two()
    {
        var w = _w; var one = w.Seats[0]; var two = w.AddSeat("key-of-bess", "Bess", "Rowe", true); var pa = w.P(one.Body); var pb = w.P(two.Body); Till(18); var b = Saloon(); Crowd(b, 2, 4000); Give(pa, 9000); Give(pb, 9000); Place(pa, b, true); Place(pb, b, true); Go(null, 3); Place(pa, b, true); Place(pb, b, true); Option o; using (w.As(one)) { o = w.Options().Find(x => x.Act == Act.Poker); Is(w.SitAtTable(o.Id) == null, "the host calls for a game"); }
        using (w.As(two)) { var j = w.Options().Find(x => x.Act == Act.Poker); Is(j.Label != null && w.SitAtTable(j.Id) == null, $"Bess sits down with them: {j.Label}"); } Is(pa.Pos != pb.Pos && Vector2.Distance(pa.Pos, pb.Pos) > 0.8f, "on chairs of their own"); var hid = true; var ta = 0; var tb = 0; var hands = 0; long sum = pa.Money + pb.Money;
        Go(() => one.Poker == null || two.Poker == null || hands > 12, 500, () => { hands = Math.Max(hands, one.Poker?.Hands ?? 0); Move(one, v => { ta++; hid &= v.Chairs.TrueForAll(c => c.Who < 0 || c.You == (c.Hand != null)); }); Move(two, v => { tb++; hid &= v.Chairs.TrueForAll(c => c.Who < 0 || c.You == (c.Hand != null)); }); }); Is(hands > 6 && ta > 5 && tb > 5, $"{hands} hands, {ta} and {tb} turns"); Is(hid, "neither sees the other's cards"); using (w.As(two)) if (w.AtTable != null) w.LeaveTable(); Is(two.Poker == null && (one.Poker == null || one.Game != null), "one of them can leave"); w.RemoveSeat(one.Body == 0 ? two : one); Go(null, 20); Is(!w.Games.Exists(g => Array.IndexOf(g.At, pb.Id) >= 0), "nobody plays on for a guest who has left the game");
    }
}
