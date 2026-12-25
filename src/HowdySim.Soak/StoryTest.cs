using System.Numerics;
using System.Text.Json;
using HowdySim.Narration;
using HowdySim.Sim;

/// <summary>What people remember of the player, promises, favours and stories that go on for days: story [memory|vows|favour|yarn|old|save|tools] [save].</summary>
static class StoryTest
{
    static class Word { public static readonly Topic Agree = Of("Agree"), Decline = Of("Decline"), Fulfil = Of("Fulfil"); static Topic Of(string s) => Enum.Parse<Topic>(s); }
    static int _bad; static void Say(bool ok, string s) { Console.WriteLine((ok ? "  ok   " : "  BAD  ") + s); if (!ok) _bad++; }
    static World New(string file, int seed = 1899) { var w = file != null ? World.Unpack(File.ReadAllBytes(file)) : World.Create(seed, "Cole", "Harlan", false); w.Settled(); return w; }
    /// <summary>The books are never set right in here: what is wrong stays wrong and shows.</summary>
    static void Books(World w, string when) { w.Settle(); var t = w.TotalGoods(); var f = Enumerable.Range(0, Goods.N).Where(i => t[i] != w.Ledger.Expected(i)).Select(i => $"{(G)i} {t[i] - w.Ledger.Expected(i):+0;-0}").ToList(); var m = w.TotalMoney() - w.Ledger.ExpectedMoney; if (m != 0) f.Add($"money {m:+0;-0} cents"); Say(f.Count == 0, f.Count == 0 ? $"money and goods add up {when}" : $"{when}: " + string.Join(", ", f.Take(8))); }
    static void Go(World w, float hours, Func<bool> until = null) { w.Live = false; for (var i = 0; i < hours * 600 && until?.Invoke() != true; i++) { w.Tick(); w.Fx.Clear(); w.Toasts.Clear(); var me = w.Player; me.Food = me.Rest = me.Warm = 1; me.Dry = 0; me.Health = 100; } }
    static Person Neighbour(World w, Func<Person, bool> fit = null) => w.People.Where(p => p.Alive && !p.IsPlayer && p.Gang < 0 && p.Adult(w.Day) && p.Job >= 0 && p.Town >= 0 && (fit?.Invoke(p) ?? true)).OrderByDescending(p => p.Kids.Count + (p.Spouse >= 0 ? 3 : 0)).First();
    /// <summary>The player walks up to somebody, wherever they are.</summary>
    static string Meet(World w, Person q) { w.EndTalk(); var me = w.Player; me.In = q.In; me.Level = q.Level; me.X = q.X + 0.6f; me.Y = q.Y; q.Plan.Clear(); q.Pose = Pose.Stand; if (w.BeginTalk(q) is { } no) { Console.WriteLine("    no talk: " + no); return ""; } return w.Conv.Lines.LastOrDefault()?.Text ?? ""; }
    static string Answer(World w, Topic t, int about = -1) { w.Speak(t, null, about); return w.Conv?.Lines[^1].Text ?? "(gone)"; }

    public static int Run(string[] a)
    {
        var what = a.Length > 0 ? a[0] : "all"; var file = a.Skip(1).FirstOrDefault(File.Exists); foreach (var (n, f) in new (string, Action<string>)[] { ("memory", Memory), ("vows", Vows), ("favour", Favour), ("yarn", Yarns), ("old", Old), ("save", Save), ("tools", Tools) }) if (what == n || what == "all") { Console.WriteLine(n); f(file); }
        Console.WriteLine(_bad == 0 ? "story: all ok" : $"story: {_bad} BAD"); return _bad == 0 ? 0 : 1;
    }

    /// <summary>The same things done the way a narrator does them: by name and with JSON.</summary>
    static void Tools(string file)
    {
        var w = New(file); Go(w, 3); var me = w.Player; var q = Neighbour(w); var o = Neighbour(w, p => p != q && p.Town == q.Town && p.Id != q.Spouse); var all = Kit.Reading.Concat(Kit.Events).Concat(Kit.Talking).ToDictionary(k => k.Name); string last = "";
        bool Do(string name, object args) { var d = JsonSerializer.SerializeToElement(args); var r = all[name].Do(new Hand { World = w, Self = q }, new Args(d.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone()))); last = r.Text; return r.Ok; }
        w.Say(q, "", 0); Say(Do("note_promise", new { kind = "bring", item = "medicine", count = 2, days = 4 }), "note_promise: " + last); Say(w.Vows[^1] is { Good: G.Medicine, Qty: 2 } v && v.Due == w.Day + 4, "it is the right one"); var n = w.Vows[^1].Id; Say(!Do("take_what_was_promised", new { promise = n }), "nothing is taken that is not there: " + last); w.ImportGood(me.Inv, G.Medicine, 2); me.X = q.X + 0.6f; me.Y = q.Y; me.In = q.In; me.Level = q.Level; Say(Do("take_what_was_promised", new { promise = n }) && w.Vows.Find(x => x.Id == n).State == "kept", "take_what_was_promised: " + last);
        Say(Do("note_promise", new { kind = "other", what = "mend the fence", days = 3 }) && Do("judge_promise", new { promise = w.Vows[^1].Id, kept = false }) && w.Vows[^1].State == "broken", "judge_promise: " + last);
        w.Wish(q, "bring", G.Bread, 3, 200, null, 5, 0, "the children have eaten nothing since Sunday"); Say(w.Wants(q) != null && Do("accept_their_yes", new { }) && w.Vows[^1].Good == G.Bread, "accept_their_yes: " + last); w.Wish(o, "bring", G.Bread, 1, 0, null, 5, 0, "a long winter"); q = o; Say(Do("accept_their_no", new { }) && w.Wants(o) == null, "accept_their_no: " + last); q = Neighbour(w);
        object[] steps = [new { what = "fall_out", who = q.Name, whom = o.Id.ToString(), days_after = 0, why = "a borrowed mule" }, new { what = "ask_player", who = o.Name, days_after = 1, ask = "bring", item = "medicine", count = 1, reward = 150, why = "The mule kicked me and it will not heal." }, new { what = "grow_close", who = q.Name, whom = o.Name, days_after = 2, only_if = "yes", why = "the wound healed" }, new { what = "quit_job", who = o.Name, days_after = 2, only_if = "no", why = "a stiff leg" }];
        Say(Do("plan_story", new { title = "The mule and the fence", town = w.T(q.Town).Name, why = "a mule lent and not brought back", steps }), "plan_story: " + last); Say(w.Yarns[^1] is { Penned: true, Beats.Count: 4 } y && y.Beats[1] is { What: "ask_player", Good: G.Medicine, Reward: 150 } && y.Beats[2].If == "yes", "its steps are understood"); Say(!Do("plan_story", new { title = "Another", town = w.T(q.Town).Name, steps }), "one at a time in a town: " + last); Say(Do("stories", new { }) && last.Contains("The mule and the fence"), "stories tells of it");
        Say(Do("end_story", new { id = w.Yarns[^1].Id, why = "enough" }) && w.Yarns[^1].State != "going on", "end_story: " + last); Say(Do("plan_story", new { title = "As text", town = w.T(q.Town).Name, steps = JsonSerializer.Serialize(steps) }), "a list written as text is read too: " + last); Say(!Do("plan_story", new { title = "Nonsense", town = w.Towns[^1].Name, steps = new object[] { new { what = "rain_frogs" }, new { what = "marry", who = "nobody" } } }), "nonsense is refused: " + last); Say(!Do("plan_story", new { title = "Player", town = w.Towns[^1].Name, steps = new object[] { new { what = "quit_job", who = me.Name }, new { what = "dance" } } }), "nobody decides for the player: " + last); Books(w, "afterwards");
    }

    static void Memory(string file)
    {
        var w = New(file); Go(w, 3); var q = Neighbour(w, p => p.Spouse >= 0 && p.Kids.Count > 0); var wife = w.P(q.Spouse); var before = wife.LikeOf(0); Console.WriteLine($"    {q.Name}, married to {wife.Name}"); Meet(w, q); Answer(w, Topic.Insult); Answer(w, Topic.Threat); w.EndTalk();
        var l = w.MindOf(q, 0).ToList(); Say(l.Exists(m => m.Kind == Dent.Insult) && l.Exists(m => m.Kind == Dent.Threat), $"{q.First} remembers {l.Count} things: {string.Join("; ", l.Select(m => w.Tell(m, false)))}"); w.Recollect(q, Dent.Threat, "threatened @", -0.35f); Say(w.MindOf(q, 0).Count() == l.Count, "the same thing again is the same memory: " + w.Tell(w.MindOf(q, 0).First(m => m.Kind == Dent.Threat), true));
        Go(w, 26); var h = w.MindOf(wife, 0).ToList(); Say(h.Count > 0 && h[0].From == q.Id && wife.LikeOf(0) < before, $"{wife.First} has heard of it and thinks less of the player ({before:0.00} to {wife.LikeOf(0):0.00})"); var hello = Meet(w, wife); Say(hello.Contains("threatened"), $"{wife.First} says: {hello}"); w.EndTalk(); Console.WriteLine("    " + w.Remembered(wife).Replace("\n", " ").Trim());
        var m1 = new Memo { Day = w.Day, Weight = 0.1f }; var m2 = new Memo { Day = w.Day, Weight = -0.6f }; var d = w.Day; w.Time += 1440 * 36; Say(w.Fresh(m1) < 0.03f && w.Fresh(m2) > 0.35f, $"after half a year a small thing is gone ({w.Fresh(m1):0.00}) and a great one is not ({w.Fresh(m2):0.00})"); w.Time = d * 1440 + 600;
        for (var i = 0; i < 60; i++) w.Recollect(q, Dent.Gift, "gave @ trinket " + i, 0.05f); for (var i = 0; i < 5; i++) w.Recollect(q, Dent.Talk, "He spoke of matter " + i, 0.12f); Say(w.MindOf(q, 0).Count(m => m.Kind == Dent.Talk && m.Text.Contains("matter")) == 2, "two lines out of a day's talk are kept"); Say(w.MindOf(q, 0).Count() <= 24 && w.MindOf(q, 0).Any(m => m.Kind == Dent.Threat), $"sixty small things do not push out the great one ({w.MindOf(q, 0).Count()} kept)");
        var plain = Neighbour(w, p => p != q && p != wife && !w.Tales.ContainsKey(p.Id)); w.Say(plain, "", 0); w.Tales.Remove(plain.Id); w.Recollect(plain, Dent.Saved, "pulled @ out of the river", 0.8f); w.Recollect(plain, Dent.Talk, "He spoke well of my mother", 0.1f); w.Pledge(plain, "bring", G.Flour, 1, 0, null, 3, ""); var told = w.Standing(plain); Say(told.Contains("they pulled you out of the river") && told.Contains("- ") && told.Contains(": He spoke well of my mother") && told.Contains("They gave you their word"), $"a narrator is told all of it, also about {plain.First}, of whom there is no tale"); w.EndTalk();
        w.NewLife("Ada", "Finch", true); Say(!w.MindOf(q, 0).Any() && w.MindOf(q, w.People[^1].Id).Any(), "a new life starts with a clean slate, and the dead one is remembered"); Books(w, "afterwards");
    }

    static void Vows(string file)
    {
        var w = New(file); Go(w, 3); var me = w.Player; var q = Neighbour(w); var r = q.With(0); w.Say(q, "", 0); Say(w.Pledge(q, "bring", G.Flour, 2, 0, null, 3, "").Ok, "a promise is written down"); Say(!w.Pledge(q, "bring", G.Flour, 5, 0, null, 3, "").Ok, "the same thing is not promised twice"); Say(!w.Pledge(q, "bring", G.Flour, 0, 0, null, 3, "").Ok && !w.Pledge(q, "dance", G.Flour, 1, 0, null, 3, "").Ok && !w.Pledge(q, "other", G.Flour, 1, 0, null, 3, "").Ok, "nonsense is refused");
        var t0 = r.Trust; Meet(w, q); Say(!w.Topics().Exists(t => t.t == Word.Fulfil), "nothing to hand over without the flour"); w.EndTalk(); w.ImportGood(me.Inv, G.Flour, 2); var had = q.Inv[(int)G.Flour]; var hello = Meet(w, q); Say(w.Topics().Exists(t => t.t == Word.Fulfil), $"with the flour there is ({hello})"); var id = w.Topics().Find(t => t.t == Word.Fulfil).about; var says = Answer(w, Word.Fulfil, id); w.EndTalk(); Say(q.Inv[(int)G.Flour] == had + 2 && me.Inv[(int)G.Flour] == 0 && r.Trust > t0 && w.Vows[^1].State == "kept", $"handed over, trust {t0:0.00} to {r.Trust:0.00}: {says}"); Say(w.MindOf(q, 0).Any(m => m.Kind == Dent.Kept), w.Tell(w.MindOf(q, 0).First(m => m.Kind == Dent.Kept), true));
        w.Pledge(q, "pay", 0, 0, 300, null, 2, ""); var t1 = r.Trust; Go(w, 24 * 3.2f); Say(w.Vows[^1].State == "broken" && r.Trust < t1, $"a promise that is not kept is broken on its day, trust {t1:0.00} to {r.Trust:0.00}"); Say(w.MindOf(q, 0).Any(m => m.Kind == Dent.Broke), w.Tell(w.MindOf(q, 0).First(m => m.Kind == Dent.Broke), true));
        var s = w.Buildings.First(b => b.Kind is BKind.Saloon or BKind.Store or BKind.Hotel && b.Done && b.Biz is { Closed: false } && b.Town == q.Town); w.EndTalk(); me.In = -1; me.X = s.Center.X + 60; me.Y = s.Center.Y + 60; Say(w.Pledge(q, "come", 0, 0, 0, s, 2, "").Ok, "to come somewhere"); Go(w, 5); Say(w.Vows[^1].State == "open", "is not kept from afar"); var f = s.Front; me.X = f.X; me.Y = f.Y; Go(w, 2.2f, () => { me.X = f.X; me.Y = f.Y; return w.Vows[^1].State == "kept"; }); Say(w.Vows[^1].State == "kept", "and is kept by being there");
        Say(w.Pledge(q, "other", 0, 0, 0, null, 2, "mend the fence").Ok && w.Judge(q, w.Vows[^1].Id, true).Ok && w.Vows[^1].State == "kept", "what only they can judge is judged by them"); Books(w, "afterwards");
    }

    static void Favour(string file)
    {
        var w = New(file); Go(w, 3); var me = w.Player; var q = Neighbour(w, p => p.Money > 300 && p.Town >= 0); Say(!w.Wish(q, "bring", G.Medicine, 2, 0, null, 6, q.Money + 1, "").Ok, "nobody offers more than they have"); Say(w.Wish(q, "bring", G.Medicine, 2, 0, null, 6, 100, "The little one is ailing").Ok, $"{q.Name} wants something"); var f = w.Wants(q);
        var near = 0f; Go(w, 40, () => { if (f.State != "asked" && q.Pose != Pose.Sleep && w.Conv == null) { me.In = -1; me.Level = 0; var at = w.B(q.In) is { } h ? h.Front : q.Pos + new Vector2(6, 0); if (Vector2.Distance(at, me.Pos) > 25) { me.X = at.X; me.Y = at.Y; } } near = Vector2.Distance(q.Pos, me.Pos); return f.State == "asked" && near < 3; }); Say(f.State == "asked" && near < 3, $"they come looking for the player and walk up ({near:0.0} m away)");
        var hello = Meet(w, q); Say(hello.Contains("medicine"), hello); Say(w.Topics().Exists(t => t.t == Word.Agree) && w.Topics().Exists(t => t.t == Word.Decline), "one can say yes or no: " + w.Topics().Find(t => t.t == Word.Agree).label); var yes = Answer(w, Word.Agree); w.EndTalk(); Say(f.State == "agreed" && w.VowsTo(q).Count() == 1, yes); w.ImportGood(me.Inv, G.Medicine, 2); var m = me.Money; Meet(w, q); Answer(w, Word.Fulfil, w.VowsTo(q).First().Id); w.EndTalk(); Say(f.State == "done" && me.Money == m + 100, "and is paid for it");
        w.Wish(q, "pay", 0, 0, 500, null, 6, 0, "The rent is due"); Meet(w, q); Answer(w, Word.Decline); w.EndTalk(); Say(w.Favours[^1].State == "declined", "saying no is an answer too");
        // in the player's own words, first without a narrator and then with one who only talks
        foreach (var told in new Ear[] { null, new() })
        {
            var who = told == null ? "typed" : "typed, with a narrator"; if (told != null) w.Narrator = told; var p = Neighbour(w, x => x.Money > 300 && w.Wants(x) == null && !w.VowsTo(x).Any() && x != q); w.Wish(p, "bring", G.Bread, 2, 0, null, 6, 50, "There is nothing left"); w.Wants(p).Aired = true; Meet(w, p); told?.Answer(w); w.Speak(Topic.Free, "You have my word, I'll see to it."); told?.Answer(w); Say(w.VowsTo(p).Count() == 1 && w.Wants(p) == null, $"{who}: a word given is written down. {w.Conv?.Lines[^1].Text}");
            w.ImportGood(me.Inv, G.Bread, 2); m = me.Money; w.Speak(Topic.Free, "Here is the bread, as I promised."); told?.Answer(w); Say(!w.VowsTo(p).Any() && me.Money == m + 50, $"{who}: and the bread changes hands. {w.Conv?.Lines[^1].Text} (paid {me.Money - m} cents, {w.VowsTo(p).Count()} promises left, {string.Join(", ", w.Vows.Where(v => v.To == p.Id).Select(v => w.Terms(v) + " " + v.State))}; {string.Join(", ", w.Favours.Where(v => v.Who == p.Id).Select(v => w.Put(v) + " " + v.Reward + " " + v.State))})"); w.EndTalk(); if (told != null) Say(told.Heard.Count(x => x != null) == 2, "the narrator was told both: " + string.Join(" | ", told.Heard.Where(x => x != null)));
            w.Wish(p, "bring", G.Medicine, 1, 0, null, 6, 0, "A cough"); w.Wants(p).Aired = true; w.ImportGood(me.Inv, G.Medicine, 1); Meet(w, p); told?.Answer(w); var label = w.Topics().Find(t => t.t == Word.Fulfil).label; var had = p.Inv[(int)G.Medicine]; w.Speak(Topic.Free, "Here you are, a bottle of medicine."); told?.Answer(w); Say(label != null && p.Inv[(int)G.Medicine] == had + 1, $"{who}: brought without any promise, it is taken all the same ({label})"); w.EndTalk(); q = p;
        }
        Books(w, "afterwards");
    }

    /// <summary>A narrator who says a word or two and does nothing, as one may.</summary>
    sealed class Ear : INarrator
    {
        public readonly List<string> Heard = new(); (Talk c, int token)? _c;
        public bool Talk(World w, Talk c, Topic t, string said, Reply plain) { Heard.Add(w.Deeded); w.Deeded = null; _c = (c, c.Token); return true; }
        public void Answer(World w) { if (_c is { } x) { _c = null; w.Finish(x.c, x.token, new Reply { Say = "Well now.", Mood = "civil" }, true); } }
        public void Paper(World w, Paper p, Town t) { } public bool Banter(World w, Person a, Person b, WorldEvent news) => false; public void Pump(World w) { }
    }

    static void Yarns(string file)
    {
        foreach (var yes in new[] { true, false })
        {
            var w = New(file); Go(w, 3); var me = w.Player; var a = Neighbour(w, p => p.Money > 200); var c = w.People.First(p => p.Alive && !p.IsPlayer && p != a && p.Town == a.Town && p.Adult(w.Day) && p.Gang < 0 && p.Id != a.Spouse && p.Mother != a.Id && p.Father != a.Id && a.Mother != p.Id && a.Father != p.Id && p.Health > 80);
            var y = new Yarn { Town = a.Town, Title = "The quarrel", Beats = [new() { What = "fall_out", Who = a.Id, Whom = c.Id, Text = "over a mule" }, new() { What = "ask_player", After = 1, Who = c.Id, Kind = "bring", Good = G.Whiskey, Qty = 1, Text = "To make it up" }, new() { What = "grow_close", If = "yes", Who = a.Id, Whom = c.Id, Text = "over a glass" }, new() { What = "fall_out", If = "no", Who = c.Id, Whom = a.Id, Text = "again" }] }; var d = w.Spin(y); Say(d.Ok, d.Text); var like = a.LikeOf(c.Id);
            Go(w, 24 * 3, () => y.Beats[1].State == "under way"); Say(y.Beats[0].State == "done" && a.LikeOf(c.Id) < like && y.Beats[1].State == "under way", $"they fall out ({like:0.00} to {a.LikeOf(c.Id):0.00}), and {c.First} wants to ask"); if (yes) { w.ImportGood(me.Inv, G.Whiskey, 1); Meet(w, c); Answer(w, Word.Agree); Answer(w, Word.Fulfil, w.VowsTo(c).First().Id); w.EndTalk(); } else { Meet(w, c); Answer(w, Word.Decline); w.EndTalk(); }
            Go(w, 24 * 4, () => y.State != "going on"); Say(y.State == "over" && y.Beats[2].State == (yes ? "done" : "skipped") && y.Beats[3].State == (yes ? "skipped" : "done"), $"with a {(yes ? "yes" : "no")} it goes on that way: {string.Join(", ", y.Beats.Select(b => b.What + " " + b.State))}; {y.Outcome}"); Books(w, "afterwards");
        }
        {
            var w = New(file); var a = Neighbour(w); var t = a.Town; Deed Try(params Beat[] b) => w.Spin(new Yarn { Town = t, Title = "Nonsense", Beats = [.. b] }); Beat Ok() => new() { What = "quit_job", Who = a.Id }; var no = new[] { Try(Ok()), Try(Ok(), new() { What = "fly" }), Try(Ok(), new() { What = "marry", Who = a.Id, Whom = 0 }), Try(Ok(), new() { What = "duel", Who = a.Id, Whom = a.Id }), Try(Ok(), new() { What = "robbery", Gang = 99, Place = 1 }), Try(Ok(), new() { What = "quit_job", Who = a.Id, If = "yes" }), Try(Ok(), new() { What = "ask_player", Who = a.Id, Kind = "bring", Qty = 900 }), Try(Ok(), new() { What = "steal", Who = a.Id, Place = -5 }) }; Say(no.All(x => !x.Ok) && w.Yarns.Count == 0, "what cannot be is refused, and says why"); foreach (var x in no.Take(4)) Console.WriteLine("    " + x.Text);
            var y = new Yarn { Town = t, Title = "Cut short", Beats = [Ok(), new() { What = "move_town", After = 2, Who = a.Id, Town = w.Towns.First(x => x.Id != t).Id }] }; w.Spin(y); Go(w, 24 * 2, () => y.Beats[0].State == "done"); w.Die(a, -1, "fell from a horse"); Go(w, 24 * 5, () => y.State != "going on"); Say(y.State == "came to nothing", $"a story ends when somebody in it dies: {y.Outcome}");
        }
    }

    /// <summary>The four old stories, each played to its end without the player lifting a finger.</summary>
    static void Old(string file)
    {
        var kinds = new HashSet<string>(); var ends = new List<string>(); Parallel.ForEach(new[] { 1899, 7, 42 }, seed =>
        {
            var w = New(file, seed); w.YarnDay = -20; w.Live = false; var n = 0; for (var i = 0; i < 24 * 26; i++) { Go(w, 1); if (w.Yarns.Count > n) { n = w.Yarns.Count; var y = w.Yarns[^1]; lock (kinds) kinds.Add(y.Beats[0].What + y.Beats[1].What); Console.WriteLine($"    land {seed}, day {w.Day}: {y.Title} ({y.Why})"); } }
            foreach (var y in w.Yarns.Where(y => y.State != "going on")) lock (ends) ends.Add(y.State); Books(w, $"after 26 days in land {seed}"); Say(w.Yarns.All(y => y.State != "going on" || w.Day - y.Made < 26), "none of them hangs"); foreach (var y in w.Yarns) Console.WriteLine($"      {y.Title}: {y.State}, {string.Join(", ", y.Beats.Select(b => $"{b.What} {b.State}{(b.Result.Length > 0 ? $" ({b.Result})" : "")}"))}"[..Math.Min(420, $"      {y.Title}: {y.State}, {string.Join(", ", y.Beats.Select(b => $"{b.What} {b.State}{(b.Result.Length > 0 ? $" ({b.Result})" : "")}"))}".Length)]);
        });
        Say(kinds.Count >= 2 && ends.Count >= 3, $"{kinds.Count} kinds of story, {ends.Count} came to an end: {string.Join(", ", ends.GroupBy(e => e).Select(g => $"{g.Count()} {g.Key}"))}");
    }

    static void Save(string file)
    {
        var w = New(file); Go(w, 3); var q = Neighbour(w, p => w.B(p.Job)?.Biz?.Owner != p.Id); w.Recollect(q, Dent.Gift, "gave @ a hat", 0.3f); w.Pledge(q, "bring", G.Bread, 3, 0, null, 5, ""); w.Wish(Neighbour(w, p => p != q), "come", 0, 0, 0, w.Buildings.First(b => b.Done && b.Biz != null), 6, 0, "There is a dance"); var o = Neighbour(w, p => p != q); w.Spin(new Yarn { Town = q.Town, Title = "Kept in a book", Beats = [new() { What = "quit_job", Who = q.Id }, new() { What = "ask_player", Who = o.Id, Kind = "pay", Cents = 100 }] });
        var v = World.Unpack(w.Pack()); Say(v.MindOf(v.P(q.Id), 0).Any(m => m.Text == "gave @ a hat") && v.VowsTo(v.P(q.Id)).Count() == 1 && v.Favours.Count == w.Favours.Count && v.Yarns.Count == 1 && v.Yarns[0].Beats.Count == 2 && v.Yarns[0].Title == "Kept in a book", "memories, promises, favours and stories are saved"); Go(v, 24 * 3); Say(v.Yarns[0].Beats[0].State == "done", $"and go on after loading ({v.Yarns[0].Beats[0].State}, {v.Yarns[0].Beats[0].Result})");
    }
}
