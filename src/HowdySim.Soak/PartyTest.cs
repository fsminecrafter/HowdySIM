using System.Diagnostics;
using System.Net;
using System.Numerics;
using HowdySim.Net;
using HowdySim.Party;
using HowdySim.Sim;

/// <summary>Playing together over a real line on 127.0.0.1, with a delay and losses put in: party [line|walk|rude|cut|bye|long] [save] [minutes=] [guests=] [ms=] [loss=].</summary>
static partial class PartyTest
{
    static int _bad; static void Say(bool ok, string s) { Console.WriteLine((ok ? "  ok   " : "  BAD  ") + s); if (!ok) _bad++; } static void Tell(string s) => Console.WriteLine("       " + s);
    static double _ms = 120, _loss = 0.02; static BadLine Poor(int seed) => new() { Delay = _ms / 2 * 0.8, Jitter = _ms / 2 * 0.4, Loss = _loss, Seed = seed };
    static bool Books(World w) { var f = new List<string>(); w.Settle(); var t = w.TotalGoods(); for (var i = 0; i < Goods.N; i++) if (t[i] != w.Ledger.Expected(i)) f.Add($"{(G)i} {t[i]} for {w.Ledger.Expected(i)}"); if (w.TotalMoney() != w.Ledger.ExpectedMoney) f.Add($"money off by {w.TotalMoney() - w.Ledger.ExpectedMoney}"); if (f.Count > 0) Tell("books: " + string.Join(", ", f)); return f.Count == 0; }
    static double Mb() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); return GC.GetTotalMemory(true) / 1048576.0; }
    /// <summary>Lets this program sleep for a millisecond and not for fifteen, so that there are sixty pictures a second.</summary>
    [System.Runtime.InteropServices.DllImport("winmm")] static extern uint timeBeginPeriod(uint ms);
    static string Home => Environment.GetEnvironmentVariable("HOWDYSIM_HOME") ?? throw new Exception("set HOWDYSIM_HOME to a scratch folder first");
    /// <summary>A small land at ten in the morning, made once and then read again.</summary>
    static World New(string file)
    {
        if (file == null) { file = Path.Combine(Home, "ten.howdy"); if (!File.Exists(file)) { var n = World.Create(1899, "Cole", "Harlan", false); while (n.Hour < 10) { n.Tick(); n.Fx.Clear(); } World.WriteSave(file, n.Pack()); } } return World.Unpack(File.ReadAllBytes(file));
    }

    static Carry _by;
    public static int Run(string[] a)
    {
        string Of(string k, string or) => a.FirstOrDefault(s => s.StartsWith(k + "="))?[(k.Length + 1)..] ?? or; _ms = double.Parse(Of("ms", "120")); _loss = double.Parse(Of("loss", "2")) / 100; _by = Enum.Parse<Carry>(Of("by", "udp"), true); var what = a.FirstOrDefault(s => !s.Contains('=') && !File.Exists(s)) ?? "all"; var file = a.FirstOrDefault(File.Exists);
        if (what == "guest") return Alone(Of("at", ""), byte.Parse(Of("key", "1")), int.Parse(Of("seed", "1")), double.Parse(Of("minutes", "1"), System.Globalization.CultureInfo.InvariantCulture), Of("name", "Mae")); timeBeginPeriod(1); Party.Prepare().Wait(); if (what is "line" or "all") Line(file); if (what is "rude" or "all") Rude(file); if (what is "walk" or "all") Walk(file, Of("how", "")); if (what is "cut" or "all") Cut(file); if (what is "bye" or "all") Bye(file); if (what is "jail" or "all") Jail(file, Of("how", "")); if (what == "long") Long(file, double.Parse(Of("minutes", "10"), System.Globalization.CultureInfo.InvariantCulture), int.Parse(Of("guests", "3")));
        Console.WriteLine(_bad == 0 ? "party: all ok" : $"party: {_bad} BAD"); return _bad == 0 ? 0 : 1;
    }

    // ------------------------------------------------------------------ a host and guests in one program, by the real clock

    /// <summary>A guest with somebody who watches how smoothly their picture runs.</summary>
    sealed class Beside(Visit v)
    {
        public readonly Visit V = v; public Action<Beside, float> Do; public readonly List<string> Heard = new(), Toasts = new(); public int Pictures, Leaps; public float Worst, Way, Quickest; public double Worked, Longest; float _v; Vector2 _was; int _in, _level, _on; bool _seen; public int Shots; public BadLine Line; public string Where = ""; public List<string> Log;
        public void Fresh() { Log?.Clear(); Pictures = Leaps = 0; Worst = Way = Quickest = 0; Worked = Longest = 0; _seen = false; V.Eased = V.Jumped = 0; Where = ""; }
        public void Picture(float dt)
        {
            if (V.State == VisitState.Playing) Do?.Invoke(this, dt); var t = Stopwatch.GetTimestamp(); var a = V.Frame(dt); var ms = Stopwatch.GetElapsedTime(t).TotalMilliseconds; if (V.W is not { } w || V.State != VisitState.Playing) { _seen = false; return; } Pictures++; Worked += ms; Longest = Math.Max(Longest, ms); foreach (var f in w.Fx) if (f.Kind == Fxk.Shot && f.Id == w.You) Shots++; w.Fx.Clear(); Toasts.AddRange(w.Toasts); w.Toasts.Clear();
            // how far the body on the picture has gone, and how much of that its own speed does not explain
            var p = w.Player; var at = new Vector2(p.LastX + (p.X - p.LastX) * a, p.LastY + (p.Y - p.LastY) * a); var on = p.Riding * 7 + p.Driving; if (_seen && p.In == _in && p.Level == _level && on == _on) { var d = Vector2.Distance(at, _was); Way += d; var v0 = Math.Max(w.Vel.Length(), MathF.Abs(w.Pace)); var v = Math.Max(v0, _v); _v = v0; Quickest = Math.Max(Quickest, d / dt); var over = d - v * dt; if (over > Worst) { Worst = over; Where = $"{at.X:0},{at.Y:0} in {p.In}/{p.Level} riding {p.Riding} driving {p.Driving} at {v:0.0} m/s, {dt * 1000:0} ms"; } if (over > 0.12f) Leaps++; } (_was, _in, _level, _on, _seen) = (at, p.In, p.Level, on, true);
        }
    }
    sealed class Stage : IDisposable
    {
        public readonly World W; public readonly Party P; public readonly List<Beside> All = new(); public readonly List<string> Notes = new(), Talk = new(), Log = new(); public double Ticks, Told, Slowest, TellSlowest; public int N; public Action Each; double _acc; public bool Fast;
        public Stage(World w, PartyOptions o = null) { W = w; o ??= new(); o.Bind = IPAddress.Loopback; o.Port = 0; o.Listed = false; o.Neighbours = false; o.By = _by; o.Line ??= Poor(5); o.Log = Log.Add; P = Party.Open(w, o); P.Notice += Notes.Add; P.Said += (a, b) => Talk.Add($"{a}: {b}"); }
        public Beside Join(string first, byte key, int seed = 0, string name = "friend") { var line = Poor(seed + 100 + key); var b = new Beside(Visit.Join(P.Code, new() { First = first, Last = "Tully", Lady = true, Name = name, Key = [.. Enumerable.Repeat(key, 16)], Bind = IPAddress.Loopback, Line = line, Log = s => Log.Add($"[{first ?? "?"}] {s}") })); b.Line = line; b.Log = Log; b.V.Said += (x, y) => b.Heard.Add($"{x}: {y}"); b.V.Notice += b.Heard.Add; All.Add(b); return b; }
        /// <summary>Runs host and guests side by side for so many seconds, or until something is so.</summary>
        public bool Run(double seconds, Func<bool> until = null)
        {
            var t = Stopwatch.StartNew(); double last = 0; while (t.Elapsed.TotalSeconds < seconds)
            {
                var now = t.Elapsed.TotalSeconds; var dt = now - last; if (dt < 1 / 62.0) { Thread.Sleep(1); continue; } last = now; P.Poll(); _acc = Math.Min(_acc + dt, 0.5); while (_acc >= 0.1) { _acc -= 0.1; Beat(); } P.BeforePicture(); W.Fx.Clear(); W.Toasts.Clear(); foreach (var b in All.ToArray()) b.Picture((float)Math.Min(dt, 0.1)); if (until?.Invoke() == true) return true;
            }
            return until == null;
        }
        /// <summary>Ticks over 60 ms: which one, the hour in the world, how long, and what of it the memory cleaner took.</summary>
        public readonly List<string> Slow = new();
        public void Beat() { Each?.Invoke(); var h = W.Time; var gc = GC.GetTotalPauseDuration(); var t = Stopwatch.GetTimestamp(); W.Tick(); var ms = Stopwatch.GetElapsedTime(t).TotalMilliseconds; if (ms > 60) Slow.Add($"tick {N}, {Cal.Clock(h)}, {ms:0} ms, cleaner {(GC.GetTotalPauseDuration() - gc).TotalMilliseconds:0}"); Ticks += ms; Slowest = Math.Max(Slowest, ms); t = Stopwatch.GetTimestamp(); P.AfterTick(); ms = Stopwatch.GetElapsedTime(t).TotalMilliseconds; Told += ms; TellSlowest = Math.Max(TellSlowest, ms); N++; }
        /// <summary>Stands everything still until nothing is under way any more, and compares.</summary>
        public void Same(Beside b, string when)
        {
            b.Do = null; b.V.W.Ctl = new(); foreach (var s in W.Seats) s.Ctl = new(); var quiet = 0; Run(8, () => P.TellerOf(b.V.Body) is { Quiet: true } ? ++quiet > 30 : (quiet = 0) > 0); /* no more ticks: what is on the way comes in */ var had = b.V.Mirror.Played; for (var i = 0; i < 90; i++) { P.Poll(); b.Picture(0.02f); Thread.Sleep(10); }
            b.V.Mirror.Predict = false; b.V.Mirror.Yield(); var d = World.Compare(P.TellerOf(b.V.Body), b.V.Mirror); Say(d.Count == 0 && b.V.Mirror.Drifted == 0, $"{when}: {d.Count} differences{(d.Count > 0 ? ": " + string.Join(", ", d.Take(12)) : "")}, {b.V.Mirror.Drifted} checks failed in {b.V.Mirror.Played} messages"); if (d.Contains("Me")) { var his = System.Text.Json.JsonSerializer.SerializeToNode(W.SeatOf(b.V.Body).Me, new System.Text.Json.JsonSerializerOptions { IncludeFields = true }).AsObject(); var mine = System.Text.Json.JsonSerializer.SerializeToNode(b.V.W.Me, new System.Text.Json.JsonSerializerOptions { IncludeFields = true }).AsObject(); foreach (var (k, v) in his) if (v?.ToJsonString() != mine[k]?.ToJsonString()) Tell($"Me.{k}: {v?.ToJsonString()} on the host, {mine[k]?.ToJsonString()} on the guest"); }
        }
        public void Dispose() { foreach (var b in All) b.V.Dispose(); P.Dispose(); }
    }
    static void Put(World w, Person p, Vector2 at, int inn = -1, int level = 0) { p.X = p.LastX = at.X; p.Y = p.LastY = at.Y; p.In = inn; p.Level = level; p.Path = null; }

    static void Line(string file)
    {
        Console.WriteLine($"coming, going and talking, {_ms:0} ms there and back, {_loss * 100:0.#} % lost"); var w = New(file); using var s = new Stage(w); Tell($"code {s.P.Code}, port {s.P.Port}"); var host = w.Player; var t = Stopwatch.StartNew(); var a = s.Join("Mae", 1); var ok = s.Run(40, () => a.V.State == VisitState.Playing); Say(ok, $"in after {t.Elapsed.TotalSeconds:0.0} s, state {a.V.State} {a.V.Why}"); foreach (var l in s.Log) Tell("log: " + l); if (!ok) return; var body = a.V.Body; var me = w.P(body);
        Say(me.Name == "Mae Tully" && me.Female && a.V.W.You == body, $"{me.Name}, body {body}, {Vector2.Distance(me.Pos, host.Pos):0} m from the host, at {w.Where(me)}"); s.Run(2.5); Say(a.V.Friends.Count == 2 && a.V.Friends[0].Host && a.V.Friends[1].You && a.V.Friends[1].Ms > _ms * 0.6 && a.V.Friends[1].Ms < _ms * 2 + 40, "list on the guest: " + string.Join("; ", a.V.Friends.Select(f => $"{f.Name}, {f.Place}, {f.Ms} ms{(f.You ? ", that is me" : "")}{(f.Host ? ", host" : "")}"))); Say(s.P.Friends.Count == 2 && s.P.Friends[0].You, "list on the host: " + string.Join("; ", s.P.Friends.Select(f => $"{f.Name}, {f.Place}, {f.Ms} ms")));
        // talk
        a.V.Say("Howdy\nthere\u202e, partner"); s.P.Say("Welcome to town"); w.Toast("only for the host"); using (w.As(w.SeatOf(body))) w.Toast("only for Mae"); s.Run(1.2); Say(s.Talk.Contains("Mae Tully: Howdy there , partner") && a.Heard.Contains("Mae Tully: Howdy there , partner") && a.Heard.Contains("Cole Harlan: Welcome to town"), "talk both ways: " + string.Join(" | ", a.Heard)); Say(a.Toasts.Contains("only for Mae") && !a.Toasts.Contains("only for the host"), "a line for Mae alone reaches Mae alone"); a.V.Say(new string('x', 5000)); for (var i = 0; i < 30; i++) a.V.Say("spam " + i); s.Run(1); Say(s.Talk.Count(x => x.Contains("spam")) < 8 && s.Talk.All(x => x.Length < 230), $"of thirty lines at once {s.Talk.Count(x => x.Contains("spam"))} were passed on, the longest {s.Talk.Max(x => x.Length)} letters");
        // acting
        me.Money += 5000; w.Ledger.MoneyIn += 5000; var shop = w.Buildings.First(b => b.Kind == BKind.Store && b.Done && b.Biz is { Closed: false } && b.Town == 0); Put(w, me, shop.DoorIn, shop.Id); s.Run(1); var g = (G)Enumerable.Range(0, Goods.N).First(i => shop.Stock[i] > 3 && !Goods.IsPrize((G)i) && World.Free(shop, (G)i) > 2 && Goods.Of((G)i).Weight < 2 && w.Ask(shop, (G)i) < 1000); var had = me.Inv[(int)g]; var stock = shop.Stock[(int)g]; int? got = null; t.Restart(); a.V.W.By.Sell(a.V.W.Buildings[shop.Id], a.V.W.Player, g, 2).Then(n => got = n); s.Run(3, () => got != null); Say(got > 0 && me.Inv[(int)g] == had + got, $"bought {got} {Goods.Name(g)}, the answer after {t.ElapsedMilliseconds} ms"); s.Run(0.6); Say(a.V.W.Player.Inv[(int)g] == me.Inv[(int)g] && a.V.W.Player.Money == me.Money, "and guest and host know the same of purse and pockets"); Say(a.V.Body == body && a.V.W.Player.In == shop.Id, $"the guest stands in the store: {a.V.W.Player.In} / {shop.Id}");
        s.Same(a, "after shopping");
        // going and coming back
        var purse = me.Money; Put(w, me, shop.DoorOut + new Vector2(2, 0)); s.Run(1); var at = me.Pos; a.V.Leave(); Say(a.V.State == VisitState.Over && a.V.Why == "", "gone home"); s.Run(2.5); Say(me.Out && w.SeatOf(body).Left && s.P.Friends.Count == 1 && !s.P.Company, "the body has left the world: " + s.Notes.LastOrDefault()); s.All.Clear(); var c = s.Join("Somebody", 1); s.Run(40, () => c.V.State == VisitState.Playing); Say(c.V.Body == body && me is { Out: false } && me.Money == purse && Vector2.Distance(me.Pos, at) < 3 && c.V.W.Player.Name == "Mae Tully", $"back as {c.V.W?.Player.Name} with {Goods.Money(me.Money)}, {Vector2.Distance(me.Pos, at):0.0} m from where they left"); s.Same(c, "after coming back");
        // two of them, the second without a name to begin with
        var b2 = s.Join(null, 2); s.Run(40, () => b2.V.State == VisitState.Naming); Say(b2.V.State == VisitState.Naming, $"a stranger is asked for a name: {b2.V.State}"); s.Run(1); b2.V.Name("  jeb<b>\n", "o'hara 77", false); s.Run(40, () => b2.V.State == VisitState.Playing); Say(b2.V.W?.Player.Name == "Jebb O'hara", $"and is {b2.V.W?.Player.Name}"); s.Run(2); Say(c.V.W.Seats.Count == 3 && c.V.W.P(b2.V.Body).IsPlayer && !c.V.W.Other(b2.V.Body), "Mae sees Jebb for a player");
        // everybody sleeps
        s.Run(1); foreach (var q in w.Seats) using (w.As(q)) if (w.Buildings.First(b => World.Lets(b) && b.Done && !b.Ruined && b.Biz is { Closed: false }) is var inn) { var p = w.P(q.Body); p.Riding = p.Driving = -1; p.Money += 2000; w.Ledger.MoneyIn += 2000; Put(w, p, inn.DoorIn, inn.Id); if (q == w.Seats[1]) Say(!s.P.Hushed && s.P.Awake.Contains("Mae"), "while somebody is awake nobody hurries: " + s.P.Awake); var no = w.BeginStay(inn, w.Time + 600); if (no != null) Tell($"{p.Name}: {no}"); }
        Say(s.P.Hushed && w.AllAway, "all of them away"); var h = w.Time; var n0 = c.V.Mirror.Played; s.Fast = true; t.Restart(); while (w.AllAway && t.Elapsed.TotalSeconds < 30) { s.P.Poll(); w.PassTime(40); s.P.AfterTick(); foreach (var b in s.All) b.Picture(0.045f); Thread.Sleep(2); } Say(w.Time - h >= 599, $"{w.Time - h:0} minutes of the world in {t.Elapsed.TotalSeconds:0.0} s, {c.V.Mirror.Played - n0} messages"); s.Run(2); Say(Math.Abs(c.V.W.Time - w.Time) < 2 && c.V.State == VisitState.Playing, $"the guest's clock is {(c.V.W.Time - w.Time) * 60:0} s of the world off"); s.Same(c, "after the night"); s.Same(b2, "and the other");
        // sent away
        s.P.Kick(b2.V.Body, "Cheating at cards."); s.Run(1.5); Say(b2.V.State == VisitState.Over && b2.V.Why.Contains("Cheating at cards"), "sent away: " + b2.V.Why); s.All.Remove(b2); var b3 = s.Join("Jeb", 2); s.Run(10, () => b3.V.State == VisitState.Over); Say(b3.V.State == VisitState.Over && b3.V.Body < 0, "and not let in again: " + b3.V.Why); s.All.Remove(b3);
        // saved, and opened again
        me.Money += 7; w.Ledger.MoneyIn += 7; var pack = w.Pack(); Say(Books(w), "the books of the host add up"); s.Run(1); s.P.Dispose(); s.Run(0.5); for (var i = 0; i < 60 && c.V.State != VisitState.Over; i++) { c.Picture(0.02f); Thread.Sleep(20); } Say(c.V.State == VisitState.Over && c.V.Why != "", "the host closes: " + c.V.Why); var w2 = World.Unpack(pack); using var s2 = new Stage(w2); Say(w2.P(body).Out && w2.SeatOf(body).Left, "in the save the guests are away"); var d = s2.Join("Nobody", 1); s2.Run(40, () => d.V.State == VisitState.Playing); Say(d.V.Body == body && d.V.W.Player.Money == me.Money, $"after loading {d.V.W?.Player.Name} is back with {Goods.Money(d.V.W?.Player.Money ?? 0)}"); s2.Same(d, "in the loaded world"); Say(Books(w2), "the books of the loaded world add up"); foreach (var l in s.Log.Concat(s2.Log).Where(l => l.Contains("wrong") || l.Contains("nonsense"))) Say(false, l);
    }

    /// <summary>Guests that no honest game would make.</summary>
    static void Rude(string file)
    {
        Console.WriteLine("guests with bad manners"); _ms = 20; var w = New(file); using var s = new Stage(w); var r = new Random(4); var good = s.Join("Mae", 1); s.Run(40, () => good.V.State == VisitState.Playing); NetGuest Raw(byte key, string version = null) => NetGuest.Join(s.P.Code, new GuestOptions { Name = "rude\n\u202e", Version = version ?? Talks.Version, Key = key == 0 ? [] : [.. Enumerable.Repeat(key, 16)], Bind = IPAddress.Loopback });
        void Wait(NetGuest g, double sec, out NetEvent last, Action<NetEvent> each = null) { NetEvent l = default; s.Run(sec, () => { while (g.Poll(out var e)) { l = e; each?.Invoke(e); } return l.Kind == NetKind.Left; }); last = l; }
        using (var g = Raw(9, "0.0.7 deadbeef")) { Wait(g, 5, out var e); Say(e.Why == Why.WrongVersion && Talks.Words(e.Why, "0.0.7 deadbeef").Contains("0.0.7"), $"another version: \"{Talks.Words(e.Why, e.Text)}\" / \"{Talks.Words(e.Why, "0.0.7 deadbeef")}\""); } using (var g = Raw(0)) { Wait(g, 5, out var e); Say(e.Why == Why.Kicked, "no key: " + e.Text); }
        foreach (var how in new[] { "words", "commands", "reports", "a flood of words", "a flood of commands", "something big", "before a name" })
        {
            using var g = Raw((byte)(20 + how.Length)); Wait(g, 3, out _, e => { if (e.Kind == NetKind.Message && e.Channel == Talks.Word && how != "before a name") g.Send(Talks.Word, Talks.Say((byte)Talks.To.Name, q => { q.Text("Rude"); q.Text("Dog"); q.Byte(0); })); if (e.Kind == NetKind.Big) g.Send(Talks.Word, Talks.Say((byte)Talks.To.Opened)); }); s.Run(1, () => { while (g.Poll(out var e)) if (e.Kind == NetKind.Big) g.Send(Talks.Word, Talks.Say((byte)Talks.To.Opened)); return false; }); var body = w.Seats[^1].Body; var before = w.People.Count; NetEvent l = default; var sent = 0; s.Run(8, () =>
            {
                while (g.Poll(out var e)) l = e; if (l.Kind == NetKind.Left) return true; byte[] Junk(int n) { var b = new byte[r.Next(1, n)]; r.NextBytes(b); return b; } switch (how) { case "words" or "before a name": g.Send(Talks.Word, Junk(80)); break; case "commands": g.Send(Talks.Commands, Junk(60)); break; case "reports": { var b = Junk(90); if (b.Length > 10) { BitConverter.TryWriteBytes(b, sent + 1); BitConverter.TryWriteBytes(b.AsSpan(4), 1); BitConverter.TryWriteBytes(b.AsSpan(8), (ushort)(b.Length - 10)); } g.SendNewest(0, b); break; } case "a flood of words": for (var i = 0; i < 30; i++) g.Send(Talks.Word, Talks.Say((byte)Talks.To.Look, q => q.Int(3))); break; case "a flood of commands": for (var i = 0; i < 60; i++) g.Send(Talks.Commands, [.. new byte[] { (byte)(i + 1), 6, 0, 1, 1 }]); break; case "something big": g.SendBig(0, new byte[100000]); break; } sent++; return false;
            });
            Say(l.Kind == NetKind.Left && l.Why == Why.Kicked, $"{how}: let go after {sent} times, \"{l.Text}\"");
        }
        s.Run(3); Say(good.V.State == VisitState.Playing && good.V.Mirror.Drifted == 0, "the honest guest has noticed nothing"); s.Same(good, "the honest guest"); Say(Books(w), "and the books add up"); Say(!s.Log.Any(x => x.Contains("wrong")), "nothing went wrong inside: " + string.Join(" | ", s.Log.Where(x => x.Contains("wrong")).Take(2))); foreach (var l in s.Log.Where(x => x.Contains("nonsense")).Take(6)) Tell(l);
    }
    /// <summary>A hand on the guest's controls: off somewhere else every second and a half, now and then to a door, and never far from where it began.</summary>
    static Action<Beside, float> Wander(int seed, Vector2 from, float reach, float doors, bool shoot = false)
    {
        var r = new Random(seed); var left = 0f; return (b, dt) => { var w = b.V.W; var p = w.Player; var c = w.Ctl; left -= dt; c.Fire = c.Reload = false; if (shoot && r.Next(90) == 0) { if (p.Loaded == 0) c.Reload = true; else c.Fire = true; } if (left > 0) return; left = 0.8f + r.NextSingle() * 1.4f; var a = r.NextSingle() * MathF.Tau; if (r.NextSingle() < doors) { var q = w.Buildings.Where(q => q.Done && !q.Ruined).MinBy(q => Vector2.DistanceSquared(q.DoorOut, p.Pos) * (0.4f + r.NextSingle())); var to = p.In == q.Id ? q.DoorOut : q.DoorIn; a = MathF.Atan2(to.Y - p.Y, to.X - p.X); } if (Vector2.Distance(p.Pos, from) > reach) a = MathF.Atan2(from.Y - p.Y, from.X - p.X); c.MX = MathF.Cos(a); c.MY = MathF.Sin(a); c.Run = r.Next(2) == 0; c.Point = true; c.AimDir = a; c.AimAt = p.Pos + new Vector2(c.MX, c.MY) * 20; };
    }
    static void Walk(string file, string only)
    {
        Console.WriteLine($"our own steps, {_ms:0} ms there and back, {_loss * 100:0.#} % lost"); var w = New(file); using var s = new Stage(w); var a = s.Join("Mae", 1); if (!s.Run(60, () => a.V.State == VisitState.Playing)) { Say(false, "not in: " + a.V.Why); return; } var me = w.P(a.V.Body); var seat = w.SeatOf(me.Id); var town = w.Towns[0]; var mid = new Vector2(town.CX, town.CY); s.Each = () => { me.Health = 100; me.Food = me.Rest = me.Warm = 1; };
        void Judge(string how, float most, int jumped) { var v = a.V; Say(a.Worst < most && v.Jumped <= jumped, $"{how}: {a.Way:0} m in {a.Pictures} pictures, at most {a.Quickest:0.0} m/s; {v.Eased} times eased back, {v.Jumped} put right at once; more than its own speed explains: {a.Leaps} pictures over 12 cm, worst {a.Worst * 100:0} cm ({a.Where}); {a.Worked / Math.Max(1, a.Pictures):0.00} ms a picture, longest {a.Longest:0.0}"); foreach (var l in s.Log.Where(l => l.Contains(" out") || l.Contains("another house"))) Tell(l); s.Log.Clear(); }
        var trace = new Queue<string>(); void Note(string l) { trace.Enqueue(l); if (trace.Count > 70) trace.Dequeue(); } a.V.Trace = Note; s.P.Trace = Note; 
        void Still(double sec = 1.2) { trace.Clear(); a.Do = null; a.V.W.Ctl.MX = a.V.W.Ctl.MY = 0; a.V.W.Ctl.Run = false; s.Run(sec); } float Apart() => Vector2.Distance(me.Pos, a.V.W.Player.Pos); void Agree(float most) { var g = a.V.W.Player; var d = Apart(); Say(d < most && g.In == me.In && g.Level == me.Level, $"standing still both agree to {d * 100:0} cm, in {me.In}"); if (d >= most) foreach (var l in trace.TakeLast(24)) Tell(l); }
        bool On(string how) => only == "" || how.Contains(only);
        if (On("foot")) { Put(w, me, mid); Still(); a.Fresh(); a.Do = Wander(3, mid, 60, 0); s.Run(25); a.Do = null; Judge("on foot", 0.12f, 0); Still(); Agree(0.12f); }
        if (On("stops")) { Put(w, me, mid); Still(); a.Fresh(); var worst = 0f; for (var k = 0; k < 18; k++) { a.Do = Wander(100 + k, mid, 60, 0); s.Run(1.7); Still(); worst = Math.Max(worst, Apart()); if (worst > 0.15f) break; } Say(worst < 0.15f, $"eighteen times set off and stopped, never more than {worst * 100:0} cm apart when standing"); Judge("setting off and stopping", 0.12f, 0); }
        if (On("doors")) { Put(w, me, mid); Still(); a.Fresh(); a.Do = Wander(5, mid, 60, 0.6f); var doors = 0; var was = -1; s.Run(40, () => { if (a.V.W.Player.In != was) { doors++; was = a.V.W.Player.In; } return false; }); Judge($"through doors ({doors} times)", 0.15f, 1); Still(); Agree(0.15f); }
        if (On("stairs"))
        {
            var b = w.Buildings.First(b => b.Done && !b.Ruined && w.PlanOf(b).Items.Any(i => i.Kind == Furn.Stairs)); var st = w.PlanOf(b).Items.First(i => i.Kind == Furn.Stairs && i.Level == 0); Vector2 low = b.ToWorld(st.U, st.V - st.D / 2 - 0.5f), high = b.ToWorld(st.U, st.V + st.D / 2 + 0.5f); Put(w, me, low, b.Id); Still(); a.Fresh(); var go = high; a.Do = (q, dt) => { var p = q.V.W.Player; if (Vector2.Distance(p.Pos, go) < 0.3f) go = go == high ? low : high; var d = Vector2.Normalize(go - p.Pos); q.V.W.Ctl.MX = d.X; q.V.W.Ctl.MY = d.Y; }; int ups = 0, was = 0, hosts = 0, had = 0; s.Run(40, () => { if (a.V.W.Player.Level != was) { ups++; was = a.V.W.Player.Level; } if (me.Level != had) { hosts++; had = me.Level; } return false; }); Still(); Say(ups > 2 && me.Level == a.V.W.Player.Level, $"{ups} times up or down the stairs on the guest, {hosts} on the host, in the end on floor {a.V.W.Player.Level} and {me.Level}"); Judge("on the stairs", 0.15f, 1);
        }
        if (On("horse"))
        {
            var h = w.Animals.First(q => q is { Dead: false, Kind: Species.Horse, Rider: < 0 }); Put(w, me, mid); h.Barn = -1; h.X = h.LastX = mid.X + 1; h.Y = h.LastY = mid.Y; h.Owner = me.Id; me.Horse = h.Id; Still(); var o = a.V.W.Options().Find(o => o.Act == Act.Mount); if (o.Label != null) a.V.W.By.Perform(o); s.Run(2, () => a.V.W.Player.Riding >= 0); Say(me.Riding == h.Id && a.V.W.Player.Riding == h.Id, $"in the saddle: {me.Riding} and {a.V.W.Player.Riding}"); s.Run(1); a.Fresh(); a.Do = Wander(8, mid, 110, 0); s.Run(40); Judge("on a horse", 0.35f, 1); Still(4); Agree(0.3f);
            using (w.As(seat)) w.Dismount(me); Still(1.5);
        }
        if (On("wagon")) foreach (var kind in new[] { VehicleKind.Wagon, VehicleKind.Automobile })
        {
            var v = w.Vehicles.FirstOrDefault(q => q.Kind == kind && q.Driver < 0); if (v == null) { v = new Vehicle { Id = w.Vehicles.Count, Kind = kind, Fuel = kind == VehicleKind.Wagon ? 0 : 50 }; w.Vehicles.Add(v); } Put(w, me, mid + new Vector2(1, 0)); v.X = v.LastX = mid.X; v.Y = v.LastY = mid.Y; v.Owner = me.Id; Still(); using (w.As(seat)) w.BoardWagon(me, v); s.Run(1.5); Say(a.V.W.Player.Driving == v.Id, $"on the {kind}"); a.Fresh(); a.Do = Wander(9, mid, 110, 0); s.Run(30); Judge($"with the {kind}", 0.35f, 1); Still(4); Agree(0.3f); using (w.As(seat)) w.LeaveWagon(me); Still(1.5);
        }
        if (On("shove"))
        {
            var open = w.Towns[0]; var at = mid + new Vector2(0, 0); Put(w, me, at); Still(); a.Fresh(); a.Do = Wander(11, mid, 60, 0); s.Run(2); for (var k = 0; k < 6; k++) { me.X += k % 2 == 0 ? 0.9f : -0.9f; s.Run(2); } Judge("shoved by the host 0.9 m now and then", 0.2f, 0); Still(); Agree(0.12f); a.Fresh(); Put(w, me, mid + new Vector2(25, 5)); var t = Stopwatch.StartNew(); s.Run(3, () => Apart() < 0.3f); Say(Apart() < 0.3f, $"carried off 25 m, the guest is there after {t.ElapsedMilliseconds} ms, {a.V.Jumped} time put right"); s.Run(0.5);
        }
        if (On("shoot"))
        {
            Put(w, me, mid); me.Inv[(int)G.Revolver]++; me.Inv[(int)Armoury.Feed(G.Revolver)] += 60; w.Settled(); using (w.As(seat)) { w.TakeUp(me, G.Revolver); me.Drawn = true; } Still(); a.Fresh(); a.Shots = 0; var c = a.V.W.Ctl; var host = 0; var fired = 0; for (var k = 0; k < 5; k++) { var n = a.Shots; c.AimDir = 0; c.AimAt = me.Pos + new Vector2(20, 0); c.Fire = true; var left = me.Loaded; var frames = 0; s.Run(1, () => { c.Fire = frames++ < 1; return a.Shots > n; }); if (frames <= 3 && a.Shots > n) fired++; c.Fire = false; s.Run(1.2); host += left - me.Loaded; } Say(fired == 5 && a.Shots == 5 && host == 5, $"of five pulls {fired} went off in the same picture, {a.Shots} shots seen by the shooter, {host} fired by the host; in hand {me.Weapon} with {me.Loaded}, on the guest {a.V.W.Player.Weapon} with {a.V.W.Player.Loaded}");
        }
        if (On("wild")) { Put(w, me, mid); Still(); a.Fresh(); a.Do = Wander(21, mid, 80, 0.4f, true); s.Run(40); Judge("everything at once", 0.2f, 2); }
        s.Same(a, "after all that"); Say(Books(w), "the books add up"); Tell($"host: {s.Ticks / s.N:0.0} ms a tick, telling {s.Told / s.N:0.00}, longest {s.TellSlowest:0.0}; report {a.V.ReportBytes} bytes");
    }
    // ------------------------------------------------------------------ guests in programs of their own

    /// <summary>What the commands builder's test does with a hand at random: buying, talking, riding, stealing, working. It is private there.</summary>
    static readonly System.Reflection.MethodInfo _move = typeof(CommandTest).GetMethod("Move", (System.Reflection.BindingFlags)40);
    /// <summary>A whole guest, in a program of its own, that does whatever comes into its head.</summary>
    static int Alone(string at, byte key, int seed, double minutes, string name)
    {
        timeBeginPeriod(1); var r = new Random(seed); var log = new List<string>(); var b = new Beside(Visit.Join(at, new() { First = name, Last = "Tully", Name = name, Key = [.. Enumerable.Repeat(key, 16)], Bind = IPAddress.Loopback, Line = Poor(seed), Log = log.Add, Again = 30 })) { Log = null }; var t = Stopwatch.StartNew(); double last = 0, act = 0; var did = 0; var refused = 0; var wander = (Action<Beside, float>)null; var states = new HashSet<VisitState>(); double mem = 0, lag = 0, lagN = 0; var broken = 0; var before = 0; World was = null; var stop = false; Task.Run(() => { while (Console.ReadLine() is { } l) if (l == "stop") stop = true; stop = true; });
        while (!stop && t.Elapsed.TotalMinutes < minutes)
        {
            var now = t.Elapsed.TotalSeconds; var dt = now - last; if (dt < 1 / 62.0) { Thread.Sleep(1); continue; } last = now; b.Picture((float)Math.Min(dt, 0.1)); if (states.Add(b.V.State)) Console.WriteLine($"{name} {now:0.0}: {b.V.State} {b.V.Doing} {b.V.Why}"); if (b.V.State == VisitState.Over) break; if (b.V.State != VisitState.Playing) continue; var w = b.V.W; if (w != was) { if (was != null) broken++; was = w; wander = Wander(seed, w.Player.Pos, 90, 0.35f, true); Console.WriteLine($"{name} body {b.V.Body} {w.Player.Name}, {w.Player.Money} cents"); }
            lag += b.V.Mirror.Lag; lagN++; if (mem == 0 && now > 20) mem = Mb(); wander(b, (float)dt); if (now > act) { act = now + 0.4 + r.NextDouble() * 1.2; try { var p = w.Player; var (x, y, inn, level) = (p.X, p.Y, p.In, p.Level); var s = (string)_move.Invoke(null, [w, r, true]); did++; if (s == "go") { /* a guest cannot put itself elsewhere; the host of this test does that now and then */ (p.X, p.Y, p.In, p.Level) = (x, y, inn, level); (p.LastX, p.LastY) = (x, y); } } catch (System.Reflection.TargetInvocationException x) { Console.WriteLine($"{name} BAD {x.InnerException}"); break; } } if (r.Next(4000) == 0) b.V.Say("Anybody seen my horse?");
            if (b.V.Mirror.Drifted > before) { before = b.V.Mirror.Drifted; Console.WriteLine($"{name} BAD {before} checks failed by now, {Cal.Clock(w.Time)}"); }
        }
        var m = b.V.Mirror; Console.WriteLine($"{name} end: {b.V.State} {b.V.Why}; {m?.Drifted} checks failed, dry {m?.Starved} times, reserve {lag / Math.Max(1, lagN) * 1000:0} ms, {did} actions, {b.Way:0} m, {b.Pictures} pictures of {b.Worked / Math.Max(1, b.Pictures):0.00} ms (longest {b.Longest:0}), {b.V.Eased} eased, {b.V.Jumped} put right, {b.Leaps} leaps over 12 cm (worst {b.Worst * 100:0} cm, {b.Where}), new worlds {broken}, memory {mem:0} to {Mb():0} MB"); foreach (var l in log.Where(l => l.Contains("broken") || l.Contains("over"))) Console.WriteLine($"{name} log: {l}"); b.V.Dispose(); return m is { Drifted: 0 } ? 0 : 1;
    }
    sealed class Child : IDisposable
    {
        public readonly Process P; public readonly List<string> Out = new(); public readonly string Name; public readonly byte Key;
        public Child(string code, string name, byte key, int seed, double minutes) { Name = name; Key = key; var i = new ProcessStartInfo(Environment.ProcessPath) { RedirectStandardOutput = true, RedirectStandardInput = true, UseShellExecute = false }; foreach (var a in new[] { typeof(PartyTest).Assembly.Location, "party", "guest", "at=" + code, "key=" + key, "seed=" + seed, "minutes=" + minutes.ToString(System.Globalization.CultureInfo.InvariantCulture), "name=" + name, "ms=" + _ms, "loss=" + _loss * 100 }) i.ArgumentList.Add(a); P = Process.Start(i); P.OutputDataReceived += (_, e) => { if (e.Data != null) lock (Out) Out.Add(e.Data); }; P.BeginOutputReadLine(); }
        public string Line(string with) { lock (Out) return Out.LastOrDefault(l => l.Contains(with)); }
        public int Body => Line(" body ") is { } l ? int.Parse(l.Split(' ')[2]) : -1; public void Stop() { try { P.StandardInput.WriteLine("stop"); P.StandardInput.Flush(); } catch (IOException) { } } public void Dispose() { if (!P.HasExited) P.Kill(); P.Dispose(); }
    }
    static void Long(string file, double minutes, int guests)
    {
        Console.WriteLine($"{guests} guests in programs of their own for {minutes:0.#} minutes, {_ms:0} ms there and back, {_loss * 100:0.#} % lost"); var w = New(file); byte[] pack; ulong secret; var names = new[] { "Mae", "Jeb", "Ada", "Sam", "Liz", "Tom", "Eve" }; var kids = new List<Child>(); int[] bodies; long[] purse; using (var s = new Stage(w, new() { Line = Poor(3) }))
        {
            secret = s.P.Secret; for (var i = 0; i < guests; i++) kids.Add(new(s.P.Code, names[i], (byte)(i + 1), i + 1, minutes + 5)); var ok = s.Run(90, () => s.P.Friends.Count(f => f is { Coming: false, Lost: false }) == guests + 1); Say(ok, $"all in: {string.Join("; ", s.P.Friends.Select(f => $"{f.Name}, {f.Place}, {f.Ms} ms"))}"); if (!ok) { foreach (var k in kids) foreach (var l in k.Out) Tell(l); foreach (var k in kids) k.Dispose(); return; } s.Run(3); bodies = [.. kids.Select(k => k.Body)]; Say(bodies.All(b => b >= 0) && bodies.Distinct().Count() == guests, "bodies " + string.Join(", ", bodies));
            foreach (var b in bodies) { w.P(b).Money += 100000; w.Ledger.MoneyIn += 100000; } var r = new Random(7); var left = 0; var put = 0; var me = w.Player; s.Each = () => { foreach (var q in w.Seats) if (w.P(q.Body) is { Alive: true } p) { p.Food = MathF.Max(p.Food, 0.5f); p.Rest = MathF.Max(p.Rest, 0.5f); if (p.Health < 30 && r.Next(3) > 0) p.Health = 60; } if (s.N % 60 == 0) { var b = bodies[s.N / 60 % guests]; if (w.SeatOf(b) is { Left: false } q && w.Steers(q) && w.P(b) is { Riding: < 0, Driving: < 0 } p) { var l = w.Buildings.Where(x => x.Town == 0 && x.Done && !x.Ruined && x.Biz is { Closed: false } && w.PlanOf(x).Spots.Count > 0).ToList(); var h = l[r.Next(l.Count)]; var at = w.PlanOf(h).Spots[r.Next(w.PlanOf(h).Spots.Count)]; Put(w, p, h.ToWorld(at.U, at.V), h.Id, at.Level); put++; } } if (--left < 0) { left = r.Next(10, 40); var a = r.NextSingle() * MathF.Tau; var c = w.Seats[0].Ctl; c.MX = MathF.Cos(a); c.MY = MathF.Sin(a); } };
            var mem = Mb(); var start = Stopwatch.StartNew(); var crash = false; var gone = false; Child again = null, back = null; string crashed = "", home = ""; var bad = 0; var t1 = 0.0; var bytes = new List<int>(); while (start.Elapsed.TotalMinutes < minutes)
            {
                s.Run(Math.Min(15, Math.Max(1, minutes * 60 - start.Elapsed.TotalSeconds)), () => { foreach (var b in bodies) if (s.P.TellerOf(b) is { } l) bytes.Add(l.Sent); return false; }); var at = start.Elapsed.TotalMinutes / minutes; if (!Books(w)) { bad++; w.Settled(); }
                if (!crash && at > 0.3) { crash = true; var k = kids[0]; k.P.Kill(); crashed = $"{k.Name} crashes"; var t = Stopwatch.StartNew(); s.Run(20, () => s.P.Friends.Any(f => f.Lost)); crashed += $", noticed after {t.Elapsed.TotalSeconds:0.0} s"; again = new(s.P.Code, "Nobody", k.Key, 11, minutes + 5); t.Restart(); s.Run(40, () => again.Body >= 0); Say(again.Body == bodies[0], crashed + $", comes back after {t.Elapsed.TotalSeconds:0.0} s into body {again.Body} (was {bodies[0]}) as {again.Line(" body ")}"); foreach (var l in k.Out.Where(l => l.Contains("BAD"))) Say(false, l); kids[0] = again; }
                if (!gone && at > 0.6 && guests > 1) { gone = true; var k = kids[1]; k.Stop(); var t = Stopwatch.StartNew(); s.Run(150, () => w.SeatOf(bodies[1]).Left); home = $"{k.Name} goes home, out of the world after {t.Elapsed.TotalSeconds:0.0} s"; var money = w.P(bodies[1]).Money; s.Run(3); foreach (var l in k.Out) Tell(l); if (k.Out.Any(l => l.Contains("BAD"))) Say(false, k.Name + " had faults"); back = new(s.P.Code, "Nobody", k.Key, 12, minutes + 5); s.Run(40, () => back.Body >= 0); Say(back.Body == bodies[1], home + $", and comes back into body {back.Body} with {Goods.Money(w.P(back.Body)?.Money ?? 0)} (had {Goods.Money(money)})"); kids[1] = back; }
                if (t1 == 0 && at > 0.35) t1 = Mb();
            }
            Say(bad == 0 && Books(w), $"the books add up, {bad} times they did not"); Say(w.By.Faults == 0, $"{w.By.Faults} commands ran into something nobody had thought of: {w.By.LastFault}"); Say(w.By.Nonsense == 0, $"{w.By.Nonsense} commands or reports taken for nonsense: {w.By.LastNonsense}"); foreach (var l in s.Log.Where(l => l.Contains("wrong") || l.Contains("nonsense") || l.Contains("let go")).Distinct().Take(8)) Say(false, l); bytes.Sort(); Tell("slow ticks: " + (s.Slow.Count == 0 ? "none" : string.Join("; ", s.Slow.Take(12)))); Tell($"put into a shop by the host {put} times"); Tell($"host: {s.N} ticks of {s.Ticks / s.N:0.0} ms (longest {s.Slowest:0}), telling {guests} guests {s.Told / s.N:0.00} ms (longest {s.TellSlowest:0}); news {bytes.Average():0} bytes a guest and tick, 99 % under {bytes[bytes.Count * 99 / 100]}, most {bytes[^1]}; memory {mem:0}, {t1:0}, {Mb():0} MB"); foreach (var n in s.Notes.Distinct().TakeLast(12)) Tell("notice: " + n); Say(s.P.Friends.Count(f => f is { Coming: false, Lost: false }) == guests + 1, "all still here at the end");
            foreach (var k in kids) k.Stop(); s.Run(4); foreach (var k in kids) { k.P.WaitForExit(3000); foreach (var l in k.Out) Tell(l); Say(k.P.HasExited && k.P.ExitCode == 0 && !k.Out.Any(l => l.Contains("BAD")), $"{k.Name}: {(k.P.HasExited ? "code " + k.P.ExitCode : "has not ended")}"); k.Dispose(); } pack = w.Pack(); purse = [.. bodies.Select(b => w.P(b).Money)];
        }
        w = null; w = World.Unpack(pack); using var s2 = new Stage(w, new() { Secret = secret, Line = Poor(4) }); Say(bodies.All(b => w.P(b).Out && w.SeatOf(b).Left), "saved and loaded: the guests are away"); kids.Clear(); for (var i = 0; i < guests; i++) kids.Add(new(s2.P.Code, "Nobody", (byte)(i + 1), 40 + i, 5)); s2.Run(60, () => kids.All(k => k.Body >= 0)); Say(kids.Select(k => k.Body).SequenceEqual(bodies), $"and come back into their bodies: {string.Join(", ", kids.Select(k => k.Line(" body ")))}"); Say(kids.Select((k, i) => k.Line(" body ")?.EndsWith($", {purse[i]} cents") == true).All(x => x), "with the money they had: " + string.Join(", ", purse)); s2.Run(8); foreach (var k in kids) k.Stop(); s2.Run(3); foreach (var k in kids) { k.P.WaitForExit(3000); Say(k.P.HasExited && k.P.ExitCode == 0, k.Line(" end") ?? k.Name); k.Dispose(); } Say(Books(w), "and the books add up");
    }

    /// <summary>A goodbye that comes in while the host is busy with a tick, after it has looked for news and before it tells its own, is a goodbye all the same.</summary>
    static void Bye(string file)
    {
        Console.WriteLine("goodbyes in the middle of a tick"); var w = New(file); using var s = new Stage(w); var body = -1; for (var i = 0; i < 4; i++)
        {
            var a = s.Join("Mae", 1, i); if (!s.Run(60, () => a.V.State == VisitState.Playing)) { Say(false, a.V.Why); return; } body = a.V.Body; s.Run(1); s.Notes.Clear(); s.Log.Clear(); s.Each = () => { s.Each = null; a.V.Leave(); Thread.Sleep(300); }; s.Run(2.5); s.All.Clear();
            Say(w.P(body).Out && w.SeatOf(body).Left && s.Notes.SequenceEqual(["Mae Tully has left."]), $"left for good at once: {string.Join(" ", s.Notes)} ({string.Join("; ", s.Log.Where(l => l[0] != '['))})");
        }
        // the same player from another window: the old line is closed by the host, and nobody need hear of it
        var b = s.Join("Mae", 1, 7); if (!s.Run(60, () => b.V.State == VisitState.Playing)) { Say(false, b.V.Why); return; } s.Run(1); s.Notes.Clear(); s.Each = () => Thread.Sleep(60); var c = s.Join("Mae", 1, 8); s.Run(60, () => c.V.State == VisitState.Playing); s.Each = null; s.Run(1); Say(c.V.Body == body && b.V.Reason == Why.Replaced && !s.Notes.Any(n => n.Contains("broken")), $"taken over from another window: {b.V.Why} {string.Join(" ", s.Notes)}"); Say(Books(w), "the books add up");
    }

    /// <summary>The line is dead for a while, and then it is there again.</summary>
    static void Cut(string file)
    {
        Console.WriteLine("a line that breaks"); var w = New(file); using var s = new Stage(w, new() { Wait = 14, Danger = 10 }); var a = s.Join("Mae", 1); if (!s.Run(60, () => a.V.State == VisitState.Playing)) { Say(false, a.V.Why); return; } var body = a.V.Body; var town = w.Towns[0]; Put(w, w.P(body), new(town.CX, town.CY)); s.Run(1); a.Do = Wander(3, new(town.CX, town.CY), 60, 0); s.Run(3);
        a.Fresh(); a.Line.Loss = 1; s.Run(4); a.Line.Loss = _loss; s.Run(3); Say(a.V.State == VisitState.Playing && a.V.Mirror.Drifted == 0, $"four seconds of silence are got over: {a.V.State}, {a.V.Eased} eased, {a.V.Jumped} put right, worst {a.Worst * 100:0} cm"); a.Do = null;
        a.Line.Loss = 1; var t = Stopwatch.StartNew(); var seen = false; s.Run(30, () => { seen |= s.P.Friends.Any(f => f.Lost); return seen; }); Say(seen && !w.P(body).Out && w.P(body).Pos != default, $"the host notices after {t.Elapsed.TotalSeconds:0.0} s, the body stays: {s.Notes.LastOrDefault()}"); s.Run(6); a.Line.Loss = _loss; t.Restart(); var ok = s.Run(40, () => a.V.State == VisitState.Playing && s.P.Friends.Any(f => !f.Host && !f.Lost && !f.Coming)); Say(ok && a.V.Body == body, $"back after {t.Elapsed.TotalSeconds:0.0} s by itself: {a.V.State} {a.V.Why}, {s.Notes.LastOrDefault()}"); s.Same(a, "after coming back");
        a.Line.Loss = 1; t.Restart(); s.Run(60, () => w.P(body).Out); Say(w.P(body).Out, $"nobody comes back: the body leaves after {t.Elapsed.TotalSeconds:0.0} s: {s.Notes.LastOrDefault()}"); a.Line.Loss = _loss; s.Run(2);
        // gone in the middle of a fight
        s.All.Clear(); a.V.Dispose(); a = s.Join("Mae", 1); s.Run(60, () => a.V.State == VisitState.Playing); w.P(body).FoeUntil = w.Time + 500; w.P(body).FoeId = w.People.First(q => q.Alive && !q.IsPlayer).Id; s.Run(1); a.V.Leave(); t.Restart(); s.Run(4); var there = !w.P(body).Out; s.Run(30, () => w.P(body).Out); Say(there && w.P(body).Out, $"who leaves in a fight stays in it for a while: {t.Elapsed.TotalSeconds:0.0} s, {string.Join(" ", s.Notes.TakeLast(2))}"); Say(Books(w), "the books add up");
    }
}
