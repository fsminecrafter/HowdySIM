using System.Numerics;
using System.Text.Json;
using HowdySim.Narration;
using HowdySim.Sim;

/// <summary>Meeting somebody later: tryst [one|many|no|save|two] [seed]. Everything is agreed on the way a narrator does it, by its tool.</summary>
static class TrystTest
{
    static int _bad; static string _last = ""; static void Say(bool ok, string s) { Console.WriteLine((ok ? "  ok   " : "  BAD  ") + s); if (!ok) _bad++; }
    static World New(int seed) { var w = World.Create(seed, "Cole", "Harlan", false); w.Settled(); return w; }
    static readonly List<string> Told = new();
    static void Go(World w, float hours, Func<bool> until = null) { w.Live = false; for (var i = 0; i < hours * 600 && until?.Invoke() != true; i++) { w.Tick(); w.Fx.Clear(); foreach (var s in w.Seats) using (w.As(s)) { Told.AddRange(w.Toasts); w.Toasts.Clear(); var me = w.Player; me.Food = me.Rest = me.Warm = 1; me.Dry = 0; me.Health = 100; } } }
    static void Until(World w, float hour) { Go(w, 25, () => MathF.Abs(w.Hour - hour) < 0.02f); }
    static bool Do(World w, Person q, string name, object args) { var d = JsonSerializer.SerializeToElement(args); var r = Kit.Talking.First(k => k.Name == name).Do(new Hand { World = w, Self = q }, new Args(d.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone()))); _last = r.Text; return r.Ok; }
    static void Put(World w, Building b) { var me = w.Player; me.In = b.Id; me.Level = 0; me.X = me.LastX = b.DoorIn.X; me.Y = me.LastY = b.DoorIn.Y; } static void Away(World w, Building b) { var me = w.Player; me.In = -1; me.Level = 0; me.X = me.LastX = b.Center.X + 60; me.Y = me.LastY = b.Center.Y + 60; }
    static Building Bar(World w, int town) => w.Buildings.First(b => b.Kind == BKind.Saloon && b.Town == town && b.Done && b.Biz is { Closed: false });
    static List<Person> Folk(World w, Building s) => w.People.Where(p => p.Alive && !p.IsPlayer && p.Gang < 0 && p.Adult(w.Day) && p.Town == s.Town && p.Job != s.Id && p.Driving < 0 && p.Riding < 0 && Vector2.Distance(p.Pos, s.Center) < 160).OrderBy(p => p.Id).ToList();
    /// <summary>Somebody who says yes to tonight at the saloon.</summary>
    static Person Yes(World w, Building s, float hour) { foreach (var q in Folk(w, s)) if (w.MeetingWith(q) == null && Do(w, q, "arrange_meeting", new { place = s.Biz.Name, day = 0, hour = (int)hour, minute = (int)(hour % 1 * 60), about = "the loan for the mill" })) return q; return null; }

    public static int Run(string[] a)
    {
        var what = a.Length > 0 ? a[0] : "all"; var seed = a.Length > 1 ? int.Parse(a[1]) : 7; foreach (var (n, f) in new (string, Action<int>)[] { ("one", One), ("no", No), ("save", Save), ("two", Two), ("shop", Shop), ("many", Many) }) if (what == n || what == "all") { Console.WriteLine(n); Told.Clear(); f(seed); }
        Console.WriteLine(_bad == 0 ? "tryst: all ok" : $"tryst: {_bad} BAD"); return _bad == 0 ? 0 : 1;
    }

    static void One(int seed)
    {
        var w = New(seed); Until(w, 14); var s = Bar(w, w.Towns[0].Id); var q = Yes(w, s, 20); Say(q != null, $"{q?.Name} says yes: {_last}"); var m = w.MeetingWith(q); Away(w, s); Say(w.Standing(q).Contains("You have agreed to meet them at " + s.Biz.Name + ", tonight at 8:00 PM. It is about this: the loan for the mill."), "the narrator is told of it");
        Say(Do(w, q, "arrange_meeting", new { place = s.Biz.Name, day = 0, hour = 21 }) && w.MyMeetings().Count == 1 && Cal.Hour(m.At) == 21, "it can be moved: " + _last); Go(w, 9, () => m.State == "waiting"); Say(m.State == "waiting" && q.In == s.Id, $"{q.First} is there at {Cal.Clock(w.Time)}, {q.Doing}"); Go(w, 1.2f, () => w.Time > m.At + 20); Say(m.State == "waiting" && q.In == s.Id, $"and still at {Cal.Clock(w.Time)}, {q.Pose}"); Say(Told.Any(t => t.Contains("You are to meet")) && Told.Any(t => t.Contains("is waiting for you")), "the player is reminded: " + string.Join(" / ", Told.Where(t => t.Contains(q.First))));
        var r = q.With(w.You); var trust = r.Trust; Put(w, s); string said = null; Go(w, 0.7f, () => { said ??= q.Bubble; return m.State == "together" && Vector2.Distance(q.Pos, w.Player.Pos) < 2.5f && said != null; }); Say(m.State == "together" && Vector2.Distance(q.Pos, w.Player.Pos) < 2.5f, $"{q.First} comes over: {said}"); Say(r.Trust > trust && w.MindOf(q, w.You).Any(x => x.Kind == Dent.Kept), "and thinks better of the player: " + w.Tell(w.MindOf(q, w.You).First(x => x.Kind == Dent.Kept), true)); Say(w.Standing(q).Contains("You are meeting them right now"), "the narrator knows they have met");
        var other = Folk(w, s).First(p => p != q); other.In = q.In; other.Level = 0; other.X = w.Player.X + 0.2f; other.Y = w.Player.Y; Say(w.Options().Find(o => o.Act == Act.Talk).Id == q.Id, "talking is offered with them and not with a bystander"); Say(w.BeginTalk(q) == null, "they can talk"); Go(w, 0.3f); Say(w.Conv != null, "without being called away"); w.EndTalk(); var by = 0; var played = 0; for (var i = 0; i < 40; i++) { Go(w, 1 / 60f); if (m.State != "together") break; by += Vector2.Distance(q.Pos, w.Player.Pos) < 4 ? 1 : 0; if (q.Doing.Contains("poker")) played++; } Say(by >= 36 && played == 0, $"stays beside the player for {by} of 40 minutes, {played} at cards"); Go(w, 2, () => m.State == "done"); Say(m.State == "done", $"it ends at {Cal.Clock(w.Time)}"); Go(w, 1.5f); Say(!q.Doing.StartsWith("meeting"), $"and {q.First} goes on with the day: {q.Doing}");
        // kept waiting
        Until(w, 15); Away(w, s); var o = Yes(w, s, 20.5f); m = w.MeetingWith(o); r = o.With(w.You); trust = r.Trust = 0.5f; Go(w, 10, () => !m.Open); Say(m.State == "missed" && r.Trust < trust, $"{o.First} waits in vain until {Cal.Clock(w.Time)}, trust {trust:0.00} to {r.Trust:0.00}: {w.Tell(w.MindOf(o, w.You).First(x => x.Kind == Dent.Broke), true)}");
        // and somebody who cannot come
        Until(w, 15); var p = Yes(w, s, 20); m = w.MeetingWith(p); var jail = w.Find(p.Town, BKind.Sheriff); p.JailAt = jail.Id; p.JailUntil = w.Time + 1440; Put(w, s); Go(w, 10, () => !m.Open); Say(m.State == "failed" && w.Standing(p).Contains("did not come: you were locked up"), $"{p.First} in jail does not come: {Told[^1]} The narrator is told why");
        var dead = Yes(w, s, w.Hour < 21 ? 21 : 23); if (dead != null) { m = w.MeetingWith(dead); dead.Health = -5; Go(w, 6, () => !m.Open); Say(m.State == "failed", "nor do the dead: " + Told.Last(t => t.Contains(dead.First))); } Books(w);
    }
    static void Books(World w) { w.Settle(); var t = w.TotalGoods(); var f = Enumerable.Range(0, Goods.N).Where(i => t[i] != w.Ledger.Expected(i)).Select(i => $"{(G)i} {t[i] - w.Ledger.Expected(i):+0;-0}").ToList(); if (w.TotalMoney() != w.Ledger.ExpectedMoney) f.Add("money"); Say(f.Count == 0, "money and goods add up " + string.Join(", ", f)); }

    static void No(int seed)
    {
        var w = New(seed); Until(w, 13); var s = Bar(w, w.Towns[0].Id); var q = Yes(w, s, 20); Say(Do(w, q, "call_off_meeting", new { }) && w.MyMeetings().Count == 0, "called off: " + _last); Say(!Do(w, q, "call_off_meeting", new { }), _last); void Not(string why, Person p, object args) => Say(!Do(w, p, "arrange_meeting", args), why + ": " + _last);
        Not("over", q, new { place = "here", day = 0, hour = 9 }); Not("nonsense hour", q, new { place = "here", day = 0, hour = 40 }); Not("no hour", q, new { place = "here", day = 0 }); Not("no such place", q, new { place = "Moulin Rouge", day = 0, hour = 20 }); var shop = w.Buildings.First(b => b.Kind == BKind.Store && b.Town == q.Town && b.Biz is { Closed: false }); Not("shut at night", q, new { place = shop.Biz.Name, day = 0, hour = 22 });
        var busy = w.People.First(p => p.Alive && !p.IsPlayer && p.Town == q.Town && w.B(p.Job) is { Kind: BKind.Store or BKind.Livery or BKind.Blacksmith or BKind.Mill }); Not("at work", busy, new { place = s.Biz.Name, day = 2, hour = 11 }); Not("a child", w.People.First(p => p.Alive && p.Age(w.Day) is > 6 and < 13), new { place = "here", day = 1, hour = 15 }); q.With(w.You).Like = -0.8f; Not("an enemy", q, new { place = s.Biz.Name, day = 0, hour = 20 }); q.With(w.You).Like = 0;
        Say(Do(w, q, "arrange_meeting", new { place = "my home", day = "1", hour = "19" }), "numbers as words, at home: " + _last); var l = w.Landmarks.OrderBy(x => Vector2.Distance(new(x.X, x.Y), q.Pos)).First(); if (Do(w, q, "arrange_meeting", new { place = l.Name, day = 0, hour = 21 })) { var m = w.MeetingWith(q); Go(w, 10, () => m.State == "waiting"); Say(m.State == "waiting" && q.In < 0, $"at a landmark: {_last} There at {Cal.Clock(w.Time)}"); } else Console.WriteLine("       landmark: " + _last);
    }

    static void Save(int seed)
    {
        var w = New(seed); Until(w, 14); var s = Bar(w, w.Towns[0].Id); Away(w, s); var q = Yes(w, s, 20); w = World.Unpack(w.Pack()); w.Settled(); q = w.P(q.Id); var m = w.MeetingWith(q); Say(m is { About: "the loan for the mill" }, "an appointment is in the save"); Go(w, 8, () => m.State == "waiting"); Say(m.State == "waiting", "and is kept after loading"); w = World.Unpack(w.Pack()); w.Settled(); q = w.P(q.Id); m = w.MeetingWith(q); Put(w, w.B(s.Id)); Go(w, 0.7f, () => m.State == "together"); Say(m.State == "together", "also when it was saved while they wait");
    }

    static void Two(int seed)
    {
        var w = New(seed); Until(w, 14); var s = Bar(w, w.Towns[0].Id); Away(w, s); var one = w.Seats[0]; var two = w.AddSeat("bess", "Bess", "Tully", true); using (w.As(two)) Away(w, s); Person q; using (w.As(two)) q = Yes(w, s, 20); Say(w.MyMeetings().Count == 0 && w.Meetings.Count == 1, "it is the guest's meeting and not the host's"); var m = w.Meetings[0]; Say(!Do(w, q, "arrange_meeting", new { place = s.Biz.Name, day = 0, hour = 21 }), "the same evening cannot be given to both: " + _last);
        Go(w, 8, () => m.State == "waiting"); Put(w, s); Go(w, 0.5f); Say(m.State == "waiting", "the host walking in does not count"); using (w.As(two)) Put(w, s); Go(w, 0.5f, () => m.State == "together"); Say(m.State == "together" && q.With(two.Body).Trust > q.With(one.Body).Trust, "the guest does");
    }

    /// <summary>A whole town and more says yes to all sorts of hours. How many come, and when?</summary>
    static void Many(int seed)
    {
        var w = New(seed); int asked = 0, no = 0, there = 0, late = 0, died = 0; var rng = new Random(seed); var sorry = new Dictionary<string, int>(); foreach (var h in new[] { 9f, 13f, 17f })
        {
            Until(w, h); var l = new List<Meeting>(); foreach (var t in w.Towns.Take(3)) { var s = Bar(w, t.Id); Away(w, s); foreach (var q in Folk(w, s).OrderBy(_ => rng.Next()).Take(14)) { asked++; w.Meetings.RemoveAll(m => m.Open && !l.Contains(m)); var with = l.ToList(); foreach (var x in with) w.Meetings.Remove(x); var ok = Do(w, q, "arrange_meeting", new { place = s.Biz.Name, day = 0, hour = rng.Next((int)h + 2, 23), minute = 0 }); w.Meetings.AddRange(with); if (ok) l.Add(w.Meetings.Find(m => m.Who == q.Id && m.Open)); else no++; } }
            Away(w, w.B(l[0].Place)); w.Player.X += 100; Go(w, 14, () => l.All(m => m.Since >= 0 || !m.Open)); foreach (var m in l) { if (m.Since >= 0) { there++; if (m.Since > m.At + 20) late++; } else if (w.P(m.Who) is not { Alive: true }) died++; else { var y = m.State + ": " + m.Why; sorry[y] = sorry.GetValueOrDefault(y) + 1; } }
        }
        Say(there >= (asked - no) * 0.85f, $"{asked} asked, {no} could not agree, {there} came, {late} of them more than 20 minutes late, {died} died"); foreach (var (y, n) in sorry) Console.WriteLine($"       {n}x {y}"); Books(w);
    }

    /// <summary>Do shopkeepers know what is on their shelves?</summary>
    static void Shop(int seed)
    {
        var w = New(seed); Until(w, 11); int shops = 0, lines = 0, wrong = 0, longest = 0; string most = "";
        foreach (var b in w.Buildings.Where(b => b.Biz is { Closed: false } && b.Done && b.Spec.Sells.Length > 0)) foreach (var q in b.Biz.Slots.Select(s => w.P(s.Worker)).Where(p => p is { Alive: true }).Take(1)) { if (!w.Counters(q).Contains(b)) continue; shops++; var s = w.Shelves(q); if (s.Length > longest) { longest = s.Length; most = s; } foreach (var g in b.Spec.Sells) { lines++; var n = World.Free(b, g); var name = Goods.Name(g).ToLowerInvariant(); if (n > 0 ? !s.ToLowerInvariant().Contains(name + ", ") || !s.Contains($" each, {n} left") && !s.Contains($", {n} left") : !s.ToLowerInvariant().Contains(name) && !World.UnderCounter(g)) { wrong++; Console.WriteLine($"       {b.Biz.Name}: {name} {n}"); } } }
        Say(shops > 20 && wrong == 0, $"{shops} shopkeepers know all {lines} kinds of goods, the longest list is {longest} letters"); Console.WriteLine(most);
        Say(!w.Buildings.Where(b => b.Biz is { Closed: false } && b.Done).SelectMany(b => b.Biz.Slots).Select(s => w.P(s.Worker)).Any(p => p != null && w.Shelves(p).Contains("from $0.0")), "no coat for a cent"); var store = w.Buildings.First(b => b.Kind == BKind.Store && w.OpenNow(b) && w.Staffed(b)); var k = store.Biz.Slots.Select(s => w.P(s.Worker)).First(p => p is { Alive: true } && p.In == store.Id); G has = store.Spec.Sells.First(g => World.Free(store, g) > 3 && Goods.Name(g).Length > 4); Put(w, store); void Ask(string said) { if (w.Conv == null) w.BeginTalk(k); w.Speak(Topic.Free, said); Console.WriteLine($"       {said}\n         {w.Conv?.Lines[^1].Text}"); } string Heard() => w.Conv?.Lines[^1].Text ?? "";
        Ask($"Do you have any {Goods.Name(has).ToLowerInvariant()}?"); Say(Heard().Contains(World.Free(store, has).ToString()) && Heard().Contains(Goods.Money(w.Ask(store, has))), "the right number and price"); var kept = World.Free(store, has); store.Stock[(int)has] -= kept; store.Biz.Coming[(int)has] = 0; Ask($"Do you have any {Goods.Name(has).ToLowerInvariant()}?"); Say(Heard().Contains("Clean out"), "and when there is none"); store.Stock[(int)has] += kept; Ask("What do you sell?"); Say(Heard().Contains("There's"), "the shelves as a whole"); Ask("Do you buy hides?"); Say(Heard().Contains("I'd give you") || Heard().Contains("no use"), "what they would pay"); Ask("Got any shotgun shells?"); Ask("How much is a gold watch?"); Ask("Do you have any gold watches?"); w.EndTalk();
        Do(w, k, "recall", new { about = "stock", name = Goods.Name(has) }); Say(_last.Contains($"{kept} left"), "the tool: " + _last); Do(w, k, "recall", new { about = "stock", name = "boots" }); Console.WriteLine("       " + _last); var none = w.People.First(p => p.Alive && !p.IsPlayer && p.Gang < 0 && p.Adult(w.Day) && w.Counters(p).Count == 0); Do(w, none, "recall", new { about = "stock" }); Say(_last.Contains("keep no shop") && w.Shelves(none) == "", "somebody without a shop: " + _last);
        var yard = w.Buildings.FirstOrDefault(b => b.Kind == BKind.Junk && b.Biz is { Closed: false }); if (yard != null && yard.Biz.Slots.Select(s => w.P(s.Worker)).FirstOrDefault(p => p is { Alive: true }) is { } j) { yard.Stock[(int)G.Dynamite] += 3; Say(w.Shelves(j).Contains("which you deny to this stranger"), "a yard keeps its back room to itself"); w.Me.Word = true; Say(w.Shelves(j).Contains("may know about"), "until it trusts the player"); }
        foreach (var (said, want) in new[] { ("a box of shotgun shells", G.Shells), ("nails", G.Nails), ("some planks", G.Plank), ("a bottle of whisky", G.Whiskey), ("9mm cartridges", G.Nine), ("canned peaches", G.Canned), ("boots", G.Boots), ("hunting knives", G.Knife), ("gold watches", G.GoldWatch), ("a box of matches", G.Matches) }) if (World.GoodsIn(said).FirstOrDefault(G.Count) != want) Say(false, $"{said} is taken for {string.Join(", ", World.GoodsIn(said))}");
    }
}
