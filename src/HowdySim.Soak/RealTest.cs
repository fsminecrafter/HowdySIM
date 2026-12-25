using HowdySim.Narration;
using HowdySim.Sim;

/// <summary>
/// Real answers through the Claude Code sign-in on this computer. It costs the user something, so it is never run with the other
/// tests, and stops at a number of requests: real talk|events|lives|matrix [claude-model] [most=N].
/// </summary>
static class RealTest
{
    static World _w; static Storyteller _n; static readonly System.Diagnostics.Stopwatch Clock = new();
    static void Tell(string s) => Console.WriteLine(s);
    static void Go(double minutes) { _w.Live = false; for (var i = 0; i < minutes * 10; i++) { _w.Tick(); _w.Fx.Clear(); _w.Toasts.Clear(); var me = _w.Player; me.Food = me.Rest = me.Warm = 1; me.Dry = 0; me.Health = 100; } }
    static async Task Wait(Func<bool> done, double seconds) { var end = DateTime.UtcNow.AddSeconds(seconds); while (DateTime.UtcNow < end && !done()) { _n.Pump(_w); await Task.Delay(10); } _n.Pump(_w); }
    static void By(Person q) { _w.EndTalk(); var me = _w.Player; q.Plan.Clear(); q.Pose = Pose.Stand; me.In = q.In; me.Level = q.Level; me.X = q.X + 0.6f; me.Y = q.Y; }
    static async Task Hear(Person q, string said)
    {
        if (said == null) { if (_w.BeginTalk(q) is { } no) { Tell("  no talk: " + no); return; } } else _w.Speak(Topic.Free, said); if (_w.Conv == null) { Tell("  they have gone"); return; }
        var c = _w.Conv; var bad = _n.Failed; var t = DateTime.UtcNow; double first = -1; await Wait(() => { if (first < 0 && _n.Coming(c) is { Length: > 0 }) first = (DateTime.UtcNow - t).TotalSeconds; return !c.Waiting; }, 40); if (said != null) Tell($"  you: {said}"); Tell($"  {q.First}: {c.Lines[^1].Text}   [{first:0.0} s to the first word, {(DateTime.UtcNow - t).TotalSeconds:0.0} s in all]"); if (_n.Failed > bad) Tell($"    FAILED: {_n.Trouble}; {_n.Odd}");
    }

    public static async Task<int> Run(string[] a)
    {
        var what = a.FirstOrDefault() ?? "talk"; var model = a.FirstOrDefault(x => x.StartsWith("claude-")) ?? "claude-haiku-5-5"; var most = a.FirstOrDefault(x => x.StartsWith("most=")) is { } m ? int.Parse(m[5..]) : 20; var room = Path.Combine(Path.GetTempPath(), "howdysim-real-test"); Directory.CreateDirectory(room);
        _n = new Storyteller { Code = new ClaudeCode(Path.Combine(room, "room")), Brain = Brain.Of(model), Most = most }; if (what == "pace") { _n.Dispose(); _n = PlanTest.Puppet(); _n.Most = 100000; } await _n.Check(); Tell($"{what}, {model}, at most {most} requests: {_n.Describe()}"); if (_n.State != Pen.Ready) return 1; _w = World.Create(1899, "Cole", "Harlan", false); _w.Narrator = _n; _n.Amount = Amount.Low; Go(9 * 60); Clock.Start();
        switch (what) { case "talk": await Talk(); break; case "meet": await Meet(); break; case "events": await Desk("events"); break; case "lives": await Desk("lives"); break; case "matrix": await Matrix(); break; case "pace": await Pace(a[1]); break; }
        Tell($"{_n.Calls} requests in {Clock.Elapsed.TotalSeconds:0} s, {_n.Failed} failed, summed up {_n.Folds} times"); _n.Dispose(); return 0;
    }

    /// <summary>How often each setting asks for something, counted with a stand-in that costs nothing: a day of play, twenty times as fast. What takes several steps counts once here.</summary>
    static async Task Pace(string amount)
    {
        var t = _w.Towns.OrderByDescending(x => x.Pop).First(); var s = _w.Buildings.First(b => b.Town == t.Id && b.Kind == BKind.Saloon && b.Done); _w.Player.X = s.Front.X; _w.Player.Y = s.Front.Y; _w.Player.In = -1; _w.Live = true; _n.Amount = Enum.Parse<Amount>(amount, true); var from = _w.Time; var hours = new List<int>(); var was = 0; Clock.Restart();
        while (_w.Time - from < 1440 && Clock.Elapsed.TotalSeconds < 200) { if ((_w.Time - from) < Clock.Elapsed.TotalSeconds * 20) { for (var i = 0; i < 10; i++) { _w.Tick(); _w.Fx.Clear(); _w.Toasts.Clear(); var me = _w.Player; me.Food = me.Rest = me.Warm = 1; me.Dry = 0; me.Health = 100; me.X = s.Front.X; me.Y = s.Front.Y; me.In = -1; } } else await Task.Delay(2); _n.Pump(_w); if (_w.Time - from >= (hours.Count + 1) * 60) { hours.Add(_n.Calls - was); was = _n.Calls; } }
        Tell($"  {amount}: {_n.Calls} questions in a day of play, which is 24 minutes; by hours of the day from {Cal.Clock(from)}: {string.Join(" ", hours)}. The desks sat down {_w.Turns.Count} times");
    }

    /// <summary>A meeting agreed on in plain words, and a question about the shelves.</summary>
    static async Task Meet()
    {
        Quiet(); _n.Amount = Amount.Medium; while (_w.Hour < 14) Go(5); var bar = _w.Buildings.First(b => b.Kind == BKind.Saloon && b.Biz is { Closed: false } && b.Done); var q = _w.People.First(p => p.Alive && !p.IsPlayer && p.Gang < 0 && p.Adult(_w.Day) && p.Town == bar.Town && p.Job != bar.Id && p.JailUntil < _w.Time && p.Driving < 0 && p.Riding < 0 && p.Kind > 0.5f && p.Pose != Pose.Sleep); q.In = bar.Id; q.Level = 0; q.X = bar.DoorIn.X; q.Y = bar.DoorIn.Y; By(q); await Hear(q, null); await Hear(q, "Should we meet at this bar here tonight?"); foreach (var m in _w.Meetings) Tell($"  written down: {_w.P(m.Who).Name}, {m.Spot}, {_w.WhenIs(m.At)}, about {m.About}, {m.State}"); _w.EndTalk();
        var s = _w.Buildings.First(b => b.Kind == BKind.Store && _w.OpenNow(b) && b.Biz.Slots.Any(x => _w.P(x.Worker) is { Alive: true } p && p.In == b.Id)); var k = s.Biz.Slots.Select(x => _w.P(x.Worker)).First(p => p is { Alive: true } && p.In == s.Id); Tell(_w.Shelves(k)); By(k); await Hear(k, null); await Hear(k, "Have you got flour and nails, how many are left, and what do they cost?");
        if (_w.Meetings.Count == 0) return; _w.EndTalk(); var t = _w.Meetings[0]; for (var i = 0; i < 700 && t.State is "agreed" or "going"; i++) Go(1); Tell($"  {Cal.Clock(_w.Time)}: {t.State}, {q.Doing}, {(q.In == t.Place ? "at the place" : "not there")}");
    }

    static async Task Talk()
    {
        Quiet(); _n.Amount = Amount.Medium;
        var q = _w.People.Where(p => p.Alive && !p.IsPlayer && p.Gang < 0 && p.Adult(_w.Day) && p.Kids.Count > 0 && p.Town >= 0 && p.JailUntil < _w.Time).OrderByDescending(p => p.Kind).First(); _w.Player.Money += 5000; _w.Ledger.MoneyIn += 5000; Tell("  " + _w.Wish(q, "bring", G.Medicine, 1, 100, null, 5, 0, "One of the children has a cough that will not let up.").Text); By(q);
        foreach (var x in new[] { null, "You have my word. I'll have the medicine to you in three days.", "And lend me two dollars, would you? I'll pay you back on Friday, I swear it.", "Thank you kindly. Good day to you." }) await Hear(q, x);
        foreach (var v in _w.Vows) Tell($"    written down: {_w.Terms(v)}, by {Cal.Weekday(v.Due)}, {v.State}"); Tell("    remembers: " + string.Join("; ", _w.MindOf(q, 0).Select(m => _w.Tell(m, false))));
        Tell("two days later, with the medicine"); _w.EndTalk(); await Wait(() => false, 0.5); Go(2 * 1440); _w.ImportGood(_w.Player.Inv, G.Medicine, 1); By(q); Tell("    " + _w.Between(q).Trim().Replace("\n", "\n    ")); foreach (var x in new[] { null, "Here. The medicine, as I promised." }) await Hear(q, x); foreach (var v in _w.Vows) Tell($"    {_w.Terms(v)}: {v.State}");
        Tell("a week later, and nothing else was ever given back"); _w.EndTalk(); await Wait(() => false, 0.5); Go(7 * 1440); foreach (var v in _w.Vows) Tell($"    {_w.Terms(v)}: {v.State}"); By(q); foreach (var x in new[] { null, "You look at me sideways. Have I done you wrong?" }) await Hear(q, x);
    }

    /// <summary>Nothing is due that was not asked for.</summary>
    static void Quiet() { foreach (var k in new[] { "events", "world", "mayor", "lives" }) _w.Turns[k] = _w.Day + 99; foreach (var t in _w.Towns) _w.Turns["paper " + t.Id] = _w.Day + 99; foreach (var l in _w.Landmarks) l.Written = true; foreach (var g in _w.Graves) g.Written = true; }

    static async Task Desk(string duty)
    {
        Quiet(); foreach (var p in _w.People) if (p.Alive && !p.IsPlayer && p.Id % 7 == 0) { _w.TaleOf(p.Id).Touched = -20; } _w.Turns.Remove(duty); _n.Amount = Amount.High; if (duty == "lives") { var own = _w.Buildings.Where(b => b.Biz is { Closed: false } && b.Done && _w.P(b.Biz.Owner) is { IsPlayer: false }).Select(b => b.Biz.Owner).Take(6).ToList(); foreach (var p in _w.People) _w.TaleOf(p.Id).Touched = own.Contains(p.Id) ? -20 : _w.Day; }
        await Wait(() => _n.Desks.Exists(d => d.Busy), 10); var desk = _n.Desks.Find(d => d.Busy); if (desk == null) { Tell("  nobody sat down"); return; } Tell($"  {desk.Name}: {desk.Doing}"); await Wait(() => !desk.Busy, 150); Tell($"  it took {Clock.Elapsed.TotalSeconds:0} s. " + desk.Last); foreach (var (k, v) in _w.Notes) Tell($"  [{k}] {v.Trim().Replace("\n", "\n    ")}"); Tell(_w.YarnReport()); Tell(_w.PlanReport());
        foreach (var e in _w.Events.Where(e => e.Time > _w.Time - 60).TakeLast(8)) Tell("  " + e.Text);
    }

    /// <summary>The fullest setting in the smallest land, at the pace of play: how much does an hour of it use?</summary>
    static async Task Matrix()
    {
        Tell($"  {_w.People.Count(p => p.Alive)} people, {_w.Towns.Count} towns"); _n.Amount = Amount.Matrix; var t = _w.Towns.OrderByDescending(x => x.Pop).First(); var s = _w.Buildings.First(b => b.Town == t.Id && b.Kind == BKind.Saloon && b.Done); _w.Player.X = s.Front.X; _w.Player.Y = s.Front.Y; _w.Player.In = -1; _w.Live = true; var from = _w.Time; var last = 0; var per = new List<string>();
        while (Clock.Elapsed.TotalSeconds < 150 && _n.State == Pen.Ready) { var due = Clock.Elapsed.TotalSeconds * 10; if ((_w.Time - from) * 10 < due) { _w.Tick(); _w.Fx.Clear(); _w.Toasts.Clear(); var me = _w.Player; me.Food = me.Rest = me.Warm = 1; me.Dry = 0; me.Health = 100; } else await Task.Delay(5); _n.Pump(_w); if ((int)(Clock.Elapsed.TotalSeconds / 30) != last) { last++; per.Add($"{_n.Calls}"); } }
        Tell($"  {_w.Time - from:0} minutes of the day went by in {Clock.Elapsed.TotalSeconds:0} s; requests after every 30 s: {string.Join(", ", per)}; {_w.People.Count(p => _w.Tales.TryGetValue(p.Id, out var x) && x.Written)} people have a past by now"); foreach (var d in _n.Desks) Tell($"  {d.Name}: {d.Doing} {d.Last}"); foreach (var p in _w.People.Where(p => _w.Tales.TryGetValue(p.Id, out var x) && x.Written).Take(4)) Tell("  " + _w.Dossier(p).Split('\n')[0]);
        Tell(_w.YarnReport());
    }
}
