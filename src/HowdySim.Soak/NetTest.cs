using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using HowdySim.Net;
using Way = HowdySim.Net.Door;

/// <summary>The wires between players, all of it on 127.0.0.1: net [code|join|rough|wire|big|door|fuzz|lan|router|gone|many|tcp|tunnel|port], with by=tcp or by=both for hosts that use those, or net load [seconds] [bytes per second of the host's line] for what the game itself will send, or net wild [seconds] [seed] for lines and traffic drawn by lot. No game world, no real network, no real router.</summary>
static class NetTest
{
    static int _bad; static void Say(bool ok, string what) { Console.WriteLine($"  {(ok ? "ok " : "BAD")} {what}"); if (!ok) _bad++; }
    static readonly IPAddress Me = IPAddress.Loopback; static double Now => NetPeer.Now; static Carry _by = Carry.Udp;

    /// <summary>One player at their computer: polls as a game would and writes down what came.</summary>
    sealed class Side : IDisposable
    {
        public readonly NetPeer P; public readonly List<NetEvent> All = []; public Action<NetEvent> On; public NetHost Host => (NetHost)P; public NetGuest Guest => (NetGuest)P; public bool In => Guest.State == GuestState.In;
        public Side(NetPeer p) { P = p; Sides.Add(this); }
        public void Poll() { while (P.Poll(out var e)) { All.Add(e); On?.Invoke(e); } }
        public int Count(NetKind k, int ch = -1, int from = -1) => All.Count(e => e.Kind == k && (ch < 0 || e.Channel == ch) && (from < 0 || e.Guest == from));
        public IEnumerable<NetEvent> Got(NetKind k, int ch, int from = 0) => All.Where(e => e.Kind == k && e.Channel == ch && e.Guest == from); public NetEvent? Left => All.Where(e => e.Kind == NetKind.Left).Cast<NetEvent?>().LastOrDefault();
        public void Dispose() { P.Dispose(); Sides.Remove(this); if (P.Faults > 0) Say(false, $"{P.GetType().Name} stumbled {P.Faults} times: {P.Fault}"); }
    }
    static readonly List<Side> Sides = [];
    static bool Until(double seconds, Func<bool> ok) { for (var end = Now + seconds; ;) { foreach (var s in Sides.ToArray()) s.Poll(); if (ok()) return true; if (Now > end) return false; Thread.Sleep(1); } }
    static void Rest(double seconds) => Until(seconds, () => false);
    static void Clear() { foreach (var s in Sides.ToArray()) s.Dispose(); }

    static Side Host(Action<HostOptions> more = null) { var o = new HostOptions { Name = "Sweetwater", Version = "0.1.0", Bind = Me, Port = 0, OpenHere = true, By = _by, Listed = false }; more?.Invoke(o); return new(NetHost.Start(o)); }
    static Side Join(string where, string name = "Cole", Action<GuestOptions> more = null) { var o = new GuestOptions { Name = name, Version = "0.1.0", Bind = Me }; more?.Invoke(o); return new(NetGuest.Join(where, o)); }
    static Side Join(Side host, string name = "Cole", Action<GuestOptions> more = null) => Join($"127.0.0.1:{host.Host.Port}", name, more);
    static byte[] Note(int n, int size) { var b = new byte[Math.Max(4, size)]; BinaryPrimitives.WriteInt32LittleEndian(b, n); for (var i = 4; i < b.Length; i++) b[i] = (byte)(n * 31 + i * 7); return b; }
    static int Num(byte[] b) => b is { Length: >= 4 } ? BinaryPrimitives.ReadInt32LittleEndian(b) : -1; static bool Sound(byte[] b) { var n = Num(b); for (var i = 4; i < b.Length; i++) if (b[i] != (byte)(n * 31 + i * 7)) return false; return true; }
    static bool InOrder(IEnumerable<NetEvent> l, int count) { var n = 0; foreach (var e in l) if (Num(e.Data) != n++ || !Sound(e.Data)) return false; return n == count; }
    static double Mid(List<double> l, double at = 0.5) { if (l.Count == 0) return double.NaN; l.Sort(); return l[Math.Min(l.Count - 1, (int)(l.Count * at))]; }

    public static int Run(string[] a)
    {
        foreach (var x in a) if (x.StartsWith("by=")) _by = Enum.Parse<Carry>(x[3..], true); a = [.. a.Where(x => !x.StartsWith("by="))];
        var what = a.Length > 0 ? a[0] : "all"; var all = Stopwatch.StartNew(); var ran = 0; void Weigh() => Load(a.Length > 1 ? double.Parse(a[1]) : 5, a.Length > 2 ? double.Parse(a[2]) : 0);
        if (what == "wild") { Wild(a.Length > 1 ? double.Parse(a[1]) : 60, a.Length > 2 ? int.Parse(a[2]) : 1); Clear(); ran++; }
        foreach (var (n, f) in new (string, Action)[] { ("code", Codes), ("join", Joining), ("rough", Rough), ("wire", Wire), ("load", Weigh), ("big", Big), ("door", Door), ("fuzz", Fuzz), ("lan", Lan), ("router", Routers), ("gone", Gone), ("many", Many), ("tcp", Tcp), ("tunnel", Tunnels), ("port", Ports) }) if (what == n || what == "all")
        { ran++; var t = Stopwatch.StartNew(); Console.WriteLine(n); try { f(); } catch (Exception e) { Say(false, e.ToString()); } Clear(); Console.WriteLine($"      {t.Elapsed.TotalSeconds:0.0} s"); }
        if (ran == 0) Say(false, $"there is no test called {what}"); Console.WriteLine(_bad == 0 ? $"all well, {all.Elapsed.TotalSeconds:0} s" : $"{_bad} BAD, {all.Elapsed.TotalSeconds:0} s"); return _bad == 0 ? 0 : 1;
    }

    static void Codes()
    {
        var luck = new Random(5); void Show(string what, params string[] at) { var c = JoinCode.Make([.. at.Select(IPEndPoint.Parse)], JoinCode.NewSecret()); Console.WriteLine($"      {what}: {c} ({c.Count(char.IsLetterOrDigit)} characters)"); }
        Show("local network", "192.168.1.23:41899"); Show("with Tailscale", "192.168.1.23:41899", "100.101.102.103:41899"); Show("with the internet", "192.168.1.23:41899", "203.0.113.77:41899"); Show("with both", "192.168.1.23:41899", "100.101.102.103:41899", "203.0.113.77:41899"); Show("internet on another port", "10.0.0.5:41899", "203.0.113.77:51234");
        var good = 0; var codes = new List<string>(); for (var i = 0; i < 3000; i++)
        {
            var port = luck.Next(3) > 0 ? NetHost.DefaultPort + luck.Next(8) : luck.Next(1, 65536); var at = new List<IPEndPoint>(); for (var k = luck.Next(1, 5); k > 0; k--)
            {
                byte[] ip = [(byte)luck.Next(1, 224), (byte)luck.Next(256), (byte)luck.Next(256), (byte)luck.Next(256)]; switch (luck.Next(6)) { case 0: ip[0] = 192; ip[1] = 168; break; case 1: ip[0] = 10; break; case 2: ip[0] = 172; ip[1] = (byte)luck.Next(16, 32); break; case 3: ip[0] = 100; ip[1] = (byte)luck.Next(64, 128); break; case 4: ip[0] = (byte)luck.Next(25, 27); break; }
                at.Add(new(new IPAddress(ip), at.Count > 0 && luck.Next(3) == 0 ? luck.Next(1, 65536) : port));
            }
            var secret = JoinCode.NewSecret(); var c = JoinCode.Make(at, secret); codes.Add(c); var typed = luck.Next(3) switch { 0 => c.ToLowerInvariant().Replace("-", " "), 1 => c.Replace("-", "").Replace('0', 'o').Replace('1', 'l'), _ => c.Replace('0', 'O').Replace('1', 'I') + " " }; var r = JoinCode.Read(typed, out _); if (r != null && r.Secret == secret && r.At.SequenceEqual(at)) good++;
        }
        Say(good == 3000, $"{good} of 3000 codes come back as they were, in small letters, without dashes, with O for 0 and l for 1"); Say(codes.TrueForAll(c => !c.Any(x => "OILU".Contains(x))), "no code holds an O, I, L or U");
        const string abc = "0123456789ABCDEFGHJKMNPQRSTVWXYZ"; int one = 0, oneMissed = 0, swap = 0, swapMissed = 0, wild = 0, wildMissed = 0; foreach (var c0 in codes.Take(400))
        {
            var c = c0.Replace("-", ""); for (var i = 0; i < c.Length; i++) { var x = c.ToCharArray(); x[i] = abc[(abc.IndexOf(x[i]) + luck.Next(1, 32)) % 32]; one++; if (JoinCode.Read(new(x), out _) != null) oneMissed++; if (i + 1 < c.Length && c[i] != c[i + 1]) { x = c.ToCharArray(); (x[i], x[i + 1]) = (x[i + 1], x[i]); swap++; if (JoinCode.Read(new(x), out _) != null) swapMissed++; } }
            for (var k = 0; k < 20; k++) { var x = c.ToList(); if (k % 2 == 0) x.RemoveAt(luck.Next(x.Count)); else x.Insert(luck.Next(x.Count), abc[luck.Next(32)]); if (new string([.. x]) == c) continue; wild++; if (JoinCode.Read(new([.. x]), out _) != null) wildMissed++; }
        }
        Say(oneMissed == 0, $"{one} codes with one wrong letter, {oneMissed} unnoticed"); Say(swapMissed == 0, $"{swap} with two neighbours swapped, {swapMissed} unnoticed"); Say(wildMissed <= wild / 300, $"{wild} with a letter missing or too many, {wildMissed} unnoticed (one in a thousand is what ten bits promise)");
        var odd = 0; foreach (var s in new[] { "", " ", "-", null, "A", "HELLO!", new string('Z', 5000), "ÄÖÜ-12345", "12345-67890-ABCDE", "\0\0\0" }) if (JoinCode.Read(s, out var wrong) == null && !string.IsNullOrEmpty(wrong)) odd++; Say(odd == 10, "nonsense gets a plain answer and no exception");
    }

    static void Joining()
    {
        var h = Host(o => o.FromGuests = new() { Message = 100_000 }); var g = new[] { Join(h, "Cole"), Join(h.Host.Code, "Ada\n\u202Eevil"), Join(h, "") };
        Say(Until(5, () => h.Count(NetKind.Joined) == 3 && g.All(x => x.In)), $"three guests are in: {string.Join(", ", h.Host.Guests.Select(x => $"{x.Id} {x.Name}"))}"); Say(h.Host.Guests.Any(x => x.Name == "Adaevil") && h.Host.Guests.Any(x => x.Name.StartsWith("Guest ")), "names are cleaned, and one without a name gets a number"); Say(g.All(x => x.Guest.HostName == "Sweetwater" && x.Guest.Id > 0), "each knows the name of the game and their own number");
        for (var ch = 0; ch < 32; ch++) for (var n = 0; n < 5; n++) { h.Host.SendAll(ch, Note(n, n * 700)); foreach (var x in g) x.Guest.Send(ch, Note(n, n * 300)); } for (var ch = 0; ch < 64; ch++) { h.Host.SendNewestAll(ch, Note(ch, 60)); foreach (var x in g) x.Guest.SendNewest(ch, Note(ch, 2500)); }
        for (var ch = 0; ch < 4; ch++) { h.Host.SendBig(g[ch % 3].Guest.Id, ch, Note(ch, 300_000)); g[ch % 3].Guest.SendBig(ch, Note(ch, 200_000)); }
        Say(Until(8, () => g.All(x => x.Count(NetKind.Message) >= 160 && x.Count(NetKind.Newest) >= 64) && h.Count(NetKind.Message) >= 480 && h.Count(NetKind.Newest) >= 192 && h.Count(NetKind.Big) >= 4 && g.Sum(x => x.Count(NetKind.Big)) >= 4 && h.Count(NetKind.Delivered) >= 4), "something came on every channel, both ways");
        Say(g.All(x => Enumerable.Range(0, 32).All(ch => InOrder(x.Got(NetKind.Message, ch), 5) && InOrder(h.Got(NetKind.Message, ch, x.Guest.Id), 5))), "all 32 channels complete and in order"); Say(h.All.Concat(g.SelectMany(x => x.All)).Where(e => e.Data != null).All(e => Sound(e.Data)), "every byte is as it was sent"); Say(g.All(x => Enumerable.Range(0, 64).All(ch => x.Got(NetKind.Newest, ch).All(e => Num(e.Data) == ch))), "state is on its own channel");
        Say(h.Host.Send(g[0].Guest.Id, 0, []) && Until(2, () => g[0].Got(NetKind.Message, 0).Count() == 6) && g[0].Got(NetKind.Message, 0).Last().Data.Length == 0, "an empty message arrives as one"); Say(!g[0].Guest.Send(0, new byte[100_001]) && g[0].Guest.Send(0, Note(9, 100_000)) && Until(2, () => h.Got(NetKind.Message, 0, g[0].Guest.Id).Any(e => e.Data.Length == 100_000)), "one that is too large is turned down at once, the largest allowed gets through"); Say(!h.Host.Send(99, 0, [1]), "nothing can be sent to a guest who is not there");
        var id = g[1].Guest.Id; g[1].Guest.Leave(); Say(Until(2, () => h.Left is { } l && l.Guest == id && l.Why == Why.Left) && h.Host.Guests.Count == 2, "one leaves, and the host hears it at once"); h.Host.Kick(g[2].Guest.Id, "No cheating."); Say(Until(2, () => g[2].Left is { } l && l.Why == Why.Kicked && l.Text == "No cheating.") && h.Host.Guests.Count == 1, $"one is sent away: \"{Plain.Words(g[2].Left?.Why ?? 0, g[2].Left?.Text)}\""); var back = Join(h, "Ada"); Say(Until(3, () => back.In) && back.Guest.Id == 4, "and one comes back, under a new number"); Rest(1.2);
        var line = h.Host.Guests[0].Line; Say(line.Ms is > 0 and < 60, $"round trip {line.Ms:0.00} ms, {line.InPerSecond:0} bytes in and {line.OutPerSecond:0} out per second, loss {line.Loss:P0}"); h.Host.Stop(); Say(Until(2, () => g[0].Left?.Why == Why.HostClosed && back.Left?.Why == Why.HostClosed), "the host closes the game and both are told");
    }

    static void Rough()
    {
        BadLine Bad(int seed) => new() { Delay = 150, Jitter = 30, Loss = 0.05, Reorder = 0.01, Twice = 0.02, Seed = seed }; var h = Host(o => o.Line = Bad(1)); var t0 = Now; var g = new[] { 2, 3, 4 }.Select(s => Join(h, $"Guest {s}", o => o.Line = Bad(s))).ToArray(); Say(Until(10, () => h.Count(NetKind.Joined) == 3 && g.All(x => x.In)), $"three guests get in over 150 ms each way with 5% lost, in {Now - t0:0.0} s");
        const int N = 200; var late = new List<double>(); var sent = new double[N]; foreach (var x in g) x.On = e => { if (e.Kind == NetKind.Message && e.Channel == 0) late.Add((Now - sent[Num(e.Data)]) * 1000); }; t0 = Now; var world = new byte[1_000_000]; new Random(9).NextBytes(world); h.Host.SendBig(g[0].Guest.Id, 0, world);
        for (var n = 0; n < N; n++) { sent[n] = Now; for (var ch = 0; ch < 3; ch++) h.Host.SendAll(ch, Note(n, 20 + n % 60 * ch * 20)); foreach (var x in g) { x.Guest.Send(1, Note(n, 40)); x.Guest.SendNewest(5, Note(n, 40)); } h.Host.SendNewestAll(7, Note(n, 400)); h.Host.SendNewestAll(8, Note(n, 6000)); Rest(0.01); }
        var all = Until(12, () => g.All(x => Enumerable.Range(0, 3).All(ch => x.Count(NetKind.Message, ch) == N)) && g.All(x => h.Count(NetKind.Message, 1, x.Guest.Id) == N)); Say(all && g.All(x => Enumerable.Range(0, 3).All(ch => InOrder(x.Got(NetKind.Message, ch), N)) && InOrder(h.Got(NetKind.Message, 1, x.Guest.Id), N)), $"{N * 12} messages, none missing, none twice, all in order, {Now - t0:0.0} s"); Console.WriteLine($"      a message takes {Mid(late):0} ms in the middle, {Mid(late, 0.95):0} for the slowest twentieth, {Mid(late, 1):0} at worst");
        Say(Until(3, () => g.All(x => Num(x.Got(NetKind.Newest, 7).LastOrDefault().Data) == N - 1 && Num(x.Got(NetKind.Newest, 8).LastOrDefault().Data) == N - 1) && g.All(x => Num(h.Got(NetKind.Newest, 5, x.Guest.Id).LastOrDefault().Data) == N - 1)), "the last state always arrives in the end"); bool Rising(IEnumerable<NetEvent> l) { var was = -1; foreach (var e in l) { if (Num(e.Data) <= was || !Sound(e.Data)) return false; was = Num(e.Data); } return true; }
        Say(g.All(x => Rising(x.Got(NetKind.Newest, 7)) && Rising(x.Got(NetKind.Newest, 8))), $"state never goes backwards; of {N} small ones {g.Average(x => x.Count(NetKind.Newest, 7)):0} came, of {N} in six pieces {g.Average(x => x.Count(NetKind.Newest, 8)):0}"); Say(Until(25, () => g[0].Count(NetKind.Big) == 1) && g[0].Got(NetKind.Big, 0).First().Data.AsSpan().SequenceEqual(world), $"1 MB on the side came whole after {Now - t0:0.0} s"); var l = h.Host.Guests[0].Line; Say(l.Ms is > 280 and < 480 && l.Loss is > 0.01 and < 0.2, $"measured: round trip {l.Ms:0} ms, loss {l.Loss:P1}"); foreach (var x in h.Host.Guests) Console.WriteLine($"      {x.Name}: {x.Link.Inside}");
    }

    /// <summary>What the game will really send, after sections 4 and 5 of docs/multiplayer/DESIGN.md: ten ticks a second, four guests, one of whom fetches the world meanwhile.</summary>
    static void Load(double seconds, double rate)
    {
        const int World = 0, Answers = 1, Chat = 2, Commands = 0, State = 0, Fx = 0; BadLine Line(int seed) => new() { Delay = 100, Jitter = 20, Loss = 0.02, Seed = seed, Rate = seed == 1 ? rate : 0 }; var h = Host(o => { o.Line = Line(1); o.MaxGuests = 4; }); var g = Enumerable.Range(2, 4).Select(s => Join(h, $"Guest {s - 1}", o => o.Line = Line(s))).ToArray();
        if (!Until(10, () => h.Count(NetKind.Joined) == 4 && g.All(x => x.In))) { Say(false, "the four guests did not get in"); return; } var luck = new Random(8); byte[] Pack(int n, int size) { var b = new byte[size]; luck.NextBytes(b); BinaryPrimitives.WriteInt32LittleEndian(b, n); BitConverter.TryWriteBytes(b.AsSpan(4), Now); return b; } static double Age(byte[] b) => (Now - BitConverter.ToDouble(b, 4)) * 1000;
        var world = new byte[4_000_000]; luck.NextBytes(world); var fetching = false; List<double> calm = [], busy = [], fetcher = [], answers = [], state = [], fx = [], chat = []; var next = new int[4]; var wrong = 0; var progress = 0; double asked = 0, took = 0; var talked = 0; var heard = 0;
        for (var i = 0; i < 4; i++) { var k = i; g[i].On = e => { switch (e.Kind) { case NetKind.Message when e.Channel == World: if (Num(e.Data) != next[k]++) wrong++; (k == 3 && fetching ? fetcher : fetching ? busy : calm).Add(Age(e.Data)); break; case NetKind.Message when e.Channel == Answers: answers.Add(Age(e.Data)); break; case NetKind.Message: chat.Add(Age(e.Data)); heard++; break; case NetKind.Newest: fx.Add(Age(e.Data)); break; case NetKind.Progress: progress++; break; case NetKind.Big: fetching = false; took = Now - asked; if (!e.Data.AsSpan().SequenceEqual(world)) wrong++; break; } }; }
        h.On = e => { if (e.Kind == NetKind.Newest) state.Add(Age(e.Data)); else if (e.Kind == NetKind.Message && e.Channel == Commands) { var b = new byte[90]; e.Data.AsSpan(0, 12).CopyTo(b); h.Host.Send(e.Guest, Answers, b); } else if (e.Kind == NetKind.Message) h.Host.SendAll(Chat, e.Data); };
        var t0 = Now; var ticks = (int)(seconds * 10); long bytes = 0; for (var n = 0; n < ticks; n++)
        {
            foreach (var x in h.Host.Guests) { var d = Pack(n, luck.Next(900, 1501)); bytes += d.Length; h.Host.Send(x.Id, World, d); h.Host.SendNewest(x.Id, Fx, Pack(n, luck.Next(60, 600))); } foreach (var x in g) { x.Guest.SendNewest(State, Pack(n, 48)); if (luck.Next(7) == 0) x.Guest.Send(Commands, Pack(n, 40)); if (luck.Next(30) == 0) { x.Guest.Send(Chat, Pack(n, 60)); talked++; } }
            if (n == ticks / 5) { asked = Now; fetching = true; h.Host.SendBig(g[3].Guest.Id, 0, world); } Until(Math.Max(0, t0 + (n + 1) * 0.1 - Now), () => false);
        }
        var all = Until(60, () => next.All(x => x == ticks) && !fetching && heard == talked * 4); Say(all && wrong == 0, $"{ticks} differences to each of four guests, {bytes / 4 / seconds / 1000:0.0} KB a second each, complete and in order"); void Tell(string what, List<double> l) { if (l.Count > 0) Console.WriteLine($"      {what}: {Mid(l):0} ms in the middle, {Mid(l, 0.95):0} for the slowest twentieth, {Mid(l, 0.99):0} for the slowest hundredth, {Mid(l, 1):0} at worst, of {l.Count}"); }
        Console.WriteLine($"      how old things are on arrival, of which 100 to 120 ms are the line{(rate > 0 ? $"; the host can send {rate / 1e6:0.0} MB a second" : "")}"); Tell("differences, nobody fetching", calm); Tell("differences to the others while one fetches the world", busy); Tell("differences to the one who fetches", fetcher); Tell("command to answer and back", answers); Tell("state to the host", state); Tell("effects", fx); Tell("chat, there and out to all", chat);
        Say(took > 0 && progress > 5, $"the world, 4 MB, in {took:0.0} s with {progress} steps of progress"); Say(Mid(calm) < 160 && Mid(calm, 1) < 1500, "differences are no later than the line makes them, apart from lost packets"); if (rate == 0) Say(Mid(busy) < 180, "one who fetches the world does not hold up the others"); var line = h.Host.Guests.Select(x => x.Line).ToList(); Say(line.All(l => l.Ms is > 195 and < 330), $"measured: round trip {line.Average(l => l.Ms):0} ms, loss {line.Average(l => l.Loss):P1}, out {line.Take(3).Average(l => l.OutPerSecond) / 1000:0.0} KB a second to a guest who plays"); foreach (var x in h.Host.Guests) Console.WriteLine($"      {x.Name}: {x.Link.Inside}");
    }

    /// <summary>Somebody in the middle who sees every packet, damages some, sends old ones again, and can turn up under a new port as routers do.</summary>
    sealed class Meddler : IDisposable
    {
        readonly UdpClient _front = new(new IPEndPoint(Me, 0)); UdpClient _back; readonly IPEndPoint _host; IPEndPoint _guest; public readonly List<byte[]> Seen = []; public double Damage, Again; readonly Random _luck = new(4); public string At => _front.Client.LocalEndPoint.ToString(); public int Port => ((IPEndPoint)_back.Client.LocalEndPoint).Port;
        public Meddler(int port) { _host = new(Me, port); Turn(); _ = Pass(_front, true); }
        public void Turn() { var was = _back; _back = new(new IPEndPoint(Me, 0)); _ = Pass(_back, false); was?.Dispose(); }
        async Task Pass(UdpClient from, bool out_)
        {
            try
            {
                while (true)
                {
                    var r = await from.ReceiveAsync(); if (out_) _guest = r.RemoteEndPoint; lock (Seen) Seen.Add(r.Buffer.ToArray()); void Go(byte[] b) { if (out_) _back.Send(b, _host); else _front.Send(b, _guest); }
                    if (_luck.NextDouble() < Damage) r.Buffer[_luck.Next(r.Buffer.Length)] ^= (byte)(1 << _luck.Next(8)); Go(r.Buffer); if (_luck.NextDouble() < Again) { byte[] old; lock (Seen) old = Seen[_luck.Next(Seen.Count)]; Go(old); }
                }
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException) { }
        }
        public void Replay() { byte[][] all; lock (Seen) all = [.. Seen]; foreach (var b in all) _back.Send(b, _host); }
        public void Dispose() { _front.Dispose(); _back.Dispose(); }
    }

    static void Wire()
    { var was = _by; _by = Carry.Udp; /* whoever meddles here only knows UDP; the packets are the same by TCP */ try { Wire2(); } finally { _by = was; } }
    static void Wire2()
    {
        const string words = "the gold lies under the old oak"; var h = Host(o => o.Password = "rattlesnake"); using var m = new Meddler(h.Host.Port) { Damage = 0.05, Again = 0.1 }; var g = Join(m.At, "Cole Younger", o => { o.Password = "rattlesnake"; o.Key = "a key of his own"u8.ToArray(); }); Say(Until(8, () => g.In && h.Count(NetKind.Joined) == 1), "a guest gets in past somebody who damages and repeats packets"); byte[] Line(int n) => [.. BitConverter.GetBytes(n), .. Encoding.UTF8.GetBytes(words)];
        for (var n = 0; n < 120; n++) { h.Host.SendAll(0, Line(n)); g.Guest.Send(0, Line(n)); Until(0.001, () => false); } bool Whole(IEnumerable<NetEvent> l, int count) { var n = 0; foreach (var e in l) if (!e.Data.AsSpan().SequenceEqual(Line(n++))) return false; return n == count; } var id = g.Guest.Id; Until(8, () => g.Count(NetKind.Message) >= 120 && h.Count(NetKind.Message) >= 120); Rest(0.2); Say(Whole(g.Got(NetKind.Message, 0), 120) && Whole(h.Got(NetKind.Message, 0, id), 120), "120 messages each way, undamaged, none twice");
        bool Told(string s) { var b = Encoding.UTF8.GetBytes(s); lock (m.Seen) return m.Seen.Any(p => p.AsSpan().IndexOf(b) >= 0); } Say(!Told(words) && !Told("oak") && !Told("rattlesnake") && !Told("Cole Younger") && !Told("a key of his own") && Told("Sweetwater"), $"of {m.Seen.Count} packets that went by none shows a message, the password, the player's name or their key (the name of the game is public)");
        m.Damage = m.Again = 0; var was = m.Port; m.Turn(); h.Host.SendAll(1, Line(0)); g.Guest.Send(1, Line(0)); Say(Until(5, () => h.Count(NetKind.Message, 1) == 1 && g.Count(NetKind.Message, 1) == 1) && h.Host.Guests[0].Address.Port == m.Port && m.Port != was, "a guest whose router gives them a new port plays on"); g.Dispose(); Until(2, () => h.Host.Guests.Count == 0);
        using var m2 = new Meddler(h.Host.Port); var key = RandomNumberGenerator.GetBytes(16); g = Join(m2.At, "Cole", o => { o.Password = "rattlesnake"; o.Key = key; }); Until(4, () => g.In && h.Count(NetKind.Joined) == 2); g.Guest.Send(2, Line(0)); Until(2, () => h.Count(NetKind.Message, 2) == 1); g.Dispose(); Until(2, () => h.Host.Guests.Count == 0); m2.Replay(); Rest(0.25); m2.Replay(); Rest(0.25); Say(h.Count(NetKind.Joined) == 2 && h.Count(NetKind.Message, 2) == 1 && h.Host.Guests.Count == 0, "playing the whole visit to the host again brings nobody in and says nothing twice");
        var back = Join(h, "Cole", o => { o.Password = "rattlesnake"; o.Key = key; }); Until(4, () => back.In && h.Count(NetKind.Joined) == 3); m2.Replay(); Rest(0.5); Say(back.In && h.Host.Guests.Count == 1 && h.Count(NetKind.Joined) == 3, "nor does it push out the same player, who is back by now");
    }

    /// <summary>Lines and traffic drawn by lot, to find what nobody thought of. The seed tells how to have the same again.</summary>
    static void Wild(double seconds, int seed)
    {
        for (var end = Now + seconds; Now < end && _bad == 0; seed++)
        {
            var luck = new Random(seed); BadLine Line() => new() { Delay = luck.Next(150), Jitter = luck.Next(3) * luck.Next(60), Loss = luck.Next(3) * luck.NextDouble() * 0.08, Reorder = luck.Next(2) * luck.NextDouble() * 0.1, Twice = luck.Next(2) * luck.NextDouble() * 0.1, Rate = luck.Next(2) * luck.Next(100_000, 3_000_000), QueueMs = luck.Next(50, 400), Seed = luck.Next() }; var a = Line(); var b = Line(); var h = Host(o => { o.Line = a; o.FromGuests = new() { Unread = 200_000 }; }); var g = new[] { Join(h, "Cole", o => { o.Line = b; o.Patience = 20; }), Join(h, "Ada", o => { o.Line = Line(); o.Patience = 20; }) }; var t0 = Now;
            if (!Until(25, () => h.Count(NetKind.Joined) == 2 && g.All(x => x.In))) { Say(false, $"seed {seed}: did not get in ({string.Join(", ", g.Select(x => x.Guest.Why))})"); return; }
            var said = new Dictionary<(Side, int, int, NetKind), int>(); var most = (int)Math.Min(300_000, a.Rate > 0 ? a.Rate : 300_000); long left = luck.Next(20_000, most), sum = 0; while (left > 0)
            {
                var to = g[luck.Next(2)]; var up = luck.Next(2) == 0; var from = up ? to : h; var id = up ? 0 : to.Guest.Id; var kind = luck.Next(20) switch { 0 => NetKind.Big, < 6 => NetKind.Newest, _ => NetKind.Message }; var ch = luck.Next(kind == NetKind.Big ? 4 : 3); var k = (up ? h : to, up ? to.Guest.Id : 0, ch, kind); var n = said.GetValueOrDefault(k); said[k] = n + 1; var d = Note(n, luck.Next(4) == 0 ? luck.Next(20_000) : luck.Next(200)); left -= d.Length; sum += d.Length;
                switch (kind) { case NetKind.Big when up: to.Guest.SendBig(ch, d); break; case NetKind.Big: h.Host.SendBig(id, ch, d); break; case NetKind.Newest when up: to.Guest.SendNewest(ch, d); break; case NetKind.Newest: h.Host.SendNewest(id, ch, d); break; case NetKind.Message when up: to.Guest.Send(ch, d); break; default: h.Host.Send(id, ch, d); break; } if (luck.Next(12) == 0) Until(luck.NextDouble() * 0.04, () => false);
            }
            bool Fine() => said.All(s => { var (at, who, ch, kind) = s.Key; var l = at.Got(kind, ch, who); return kind == NetKind.Newest ? Num(l.LastOrDefault().Data) == s.Value - 1 : l.Count() == s.Value; }); bool Good() => said.All(s => { var (at, who, ch, kind) = s.Key; var l = at.Got(kind, ch, who).ToList(); if (kind != NetKind.Newest) return InOrder(l, s.Value); var was = -1; foreach (var e in l) { if (Num(e.Data) <= was || !Sound(e.Data)) return false; was = Num(e.Data); } return true; });
            var all = Until(60, Fine); var text = $"seed {seed}: {sum / 1000} KB in {Now - t0:0.0} s, line {a.Delay:0}+{a.Jitter:0} ms, {a.Loss:P0} lost, {a.Reorder:P0} overtaken, {a.Twice:P0} twice, {a.Rate / 1000:0} KB/s"; if (!all || !Good()) { Say(false, text); foreach (var s in said) { var l = s.Key.Item1.Got(s.Key.Item4, s.Key.Item3, s.Key.Item2).ToList(); Console.WriteLine($"        {(s.Key.Item1 == h ? "host" : "guest")} from {s.Key.Item2} channel {s.Key.Item3} {s.Key.Item4}: {l.Count} of {s.Value}"); } foreach (var x in h.Host.Guests) Console.WriteLine($"        {x.Link.Inside}"); foreach (var x in Sides) if (x.Left is { } gone) Console.WriteLine($"        {gone}"); } else Say(true, text); Clear();
        }
    }

    static void Big()
    {
        var world = new byte[10 << 20]; new Random(3).NextBytes(world); void Go(string what, BadLine a, BadLine b, double most, double quick)
        {
            var h = Host(o => o.Line = a); var g = Join(h, "Cole", o => o.Line = b); if (!Until(5, () => h.Count(NetKind.Joined) == 1 && g.In)) { Say(false, "did not get in"); return; } var late = new List<double>(); g.On = h.On = e => { if (e.Kind == NetKind.Message) late.Add((Now - BitConverter.ToDouble(e.Data)) * 1000); };
            var t0 = Now; var next = 0.0; h.Host.SendBig(g.Guest.Id, 0, world); var done = Until(most, () => { if (Now >= next) { next = Now + 0.016; var b8 = BitConverter.GetBytes(Now); h.Host.SendAll(0, b8); g.Guest.Send(0, b8); } return g.Count(NetKind.Big) == 1; }); var took = Now - t0; var steps = g.All.Where(e => e.Kind == NetKind.Progress).ToList();
            Say(done && g.Got(NetKind.Big, 0).First().Data.AsSpan().SequenceEqual(world), $"{what}: 10 MB in {took:0.00} s, {10.49 / took:0.0} MB/s"); Say(steps.Count > 3 && steps.All(e => e.Total == world.Length) && steps.Zip(steps.Skip(1)).All(p => p.First.Done <= p.Second.Done), $"{what}: progress in {steps.Count} steps"); var worst = Mid(late, 0.95); Say(late.Count > 3 && worst < quick, $"{what}: {late.Count} small messages meanwhile, {Mid(late):0.0} ms in the middle, {worst:0.0} for the slowest twentieth, {Mid(late, 1):0.0} at worst"); Say(Until(2, () => h.Count(NetKind.Delivered) == 1), $"{what}: the host hears that it arrived"); Clear();
        }
        Go("free line", null, null, 10, 60); Go("4 MB/s, 20 ms each way", new() { Rate = 4e6, Delay = 20 }, new() { Rate = 1e6, Delay = 20 }, 14, 130);
    }

    static void Door()
    {
        Why Try(Side h, out Side g, Action<GuestOptions> more = null, string where = null) { var x = g = Join(where ?? $"127.0.0.1:{h.Host.Port}", "Cole", more); Until(9, () => x.Guest.State != GuestState.Knocking); return x.In ? Why.None : x.Guest.Why; }
        var h = Host(o => { o.Password = "rattlesnake"; o.MaxGuests = 2; }); Say(Try(h, out _) == Why.NeedsPassword, "without the password it is asked for"); Say(Try(h, out _, o => o.Password = "Rattlesnake") == Why.WrongPassword, "a wrong one is turned down"); Say(Try(h, out var v, o => { o.Password = "rattlesnake"; o.Version = "0.2.0"; }) == Why.WrongVersion && v.Guest.Text == "0.1.0", $"another version is told so: \"{Plain.Words(v.Guest.Why, v.Guest.Text)}\"");
        Say(Try(h, out var one, o => o.Password = "rattlesnake") == Why.None, "the right one opens the door"); Say(Try(h, out _, null, h.Host.Code) == Why.None, "the join code opens it as well"); Say(Try(h, out _, o => o.Password = "rattlesnake") == Why.Full, "the third finds the game full"); one.Guest.Leave(); Until(2, () => h.Host.Guests.Count == 1); Say(Try(h, out _, o => o.Password = "rattlesnake") == Why.None, "until somebody leaves");
        var c = JoinCode.Read(h.Host.Code, out _); Say(Try(h, out _, null, JoinCode.Make(c.At, c.Secret ^ 1)) == Why.WrongCode, "a code with another secret is turned down"); var tries = new List<Why>(); for (var i = 0; i < 6; i++) tries.Add(Try(h, out _, o => o.Password = $"guess {i}")); Say(tries[0] == Why.WrongPassword && tries[^1] == Why.TooManyTries, $"guessing is stopped: {string.Join(", ", tries)}"); Clear();
        h = Host(o => o.Neighbours = false); Say(Try(h, out _) == Why.NeedsCode, "a host can ask neighbours for the code too"); Say(Try(h, out _, null, h.Host.Code) == Why.None, "and with it they get in"); var again = h.Host.Secret; Clear(); h = Host(o => o.Secret = again); Say(JoinCode.Read(h.Host.Code, out _).Secret == again, "a host can keep last time's secret"); Clear();
        var bad = new[] { "", "127.0.0.1:99999", "127.0.0.1:abc", "::1", "HELLO THERE", "0123-4567-89AB-CDEF" }.Select(s => { var g = Join(s); Until(3, () => g.Guest.State == GuestState.Out); return g.Guest; }).ToList(); Say(bad.All(g => g.Why == Why.BadAddress && g.Text != ""), $"nonsense gets plain words: {string.Join(" / ", bad.Select(g => g.Text))}"); var t0 = Now; Say(Try(null, out _, o => o.Patience = 1.5, "127.0.0.1:9") == Why.NoAnswer, $"nobody there: no answer, after {Now - t0:0.0} s"); Clear();
        var first = Host(o => o.Port = 45110); var second = Host(o => o.Port = 45110); Say(first.Host.Port == 45110 && second.Host.Port is > 45110 and < 45118, $"two games on one computer take ports {first.Host.Port} and {second.Host.Port}");
    }

    static void Fuzz()
    {
        var h = Host(); var ok = Join(h); Until(3, () => h.Count(NetKind.Joined) == 1); var luck = new Random(11); using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ReceiveBufferSize = 1 << 20 }; s.Bind(new IPEndPoint(Me, 0)); var to = new IPEndPoint(Me, h.Host.Port); long sent = 0, back = 0; var most = 0; var buf = new byte[65536];
        for (var i = 0; i < 12000; i++)
        {
            var b = new byte[luck.Next(8) switch { 0 => luck.Next(1, 30), 1 => 1200, 2 => 340, 3 when i % 50 == 0 => luck.Next(1201, 60000), _ => luck.Next(1, 1200) }]; luck.NextBytes(b); if (i % 3 == 0) b[0] = 1; else if (b.Length > 6) { "HWDY"u8.CopyTo(b); b[4] = (byte)(luck.Next(10) == 0 ? luck.Next(256) : 1); b[5] = (byte)luck.Next(0, 9); } s.SendTo(b, to); sent += b.Length;
            while (s.Available > 0) { var n = s.Receive(buf); back += n; most = Math.Max(most, n); } if (i % 500 == 0) Until(0.002, () => false);
        }
        Rest(0.3); while (s.Available > 0) back += s.Receive(buf); Say(h.P.Faults == 0 && !h.P.Over, $"12000 packets of garbage, {sent >> 20} MB, and the host stands"); Say(back < sent / 4 && most <= 280, $"it answered with {back >> 10} KB in all, {most} bytes at most to a knock of 280 or more"); s.SendTo([.. "HWDY\u0001\u0001"u8, .. new byte[40]], to); Rest(0.1); Say(s.Available == 0, "a short knock gets no answer, so nobody can be flooded by way of a host"); ok.Guest.Send(0, Note(1, 50)); Say(Until(2, () => h.Count(NetKind.Message) == 1) && h.Host.Guests.Count == 1, "the guest who was there noticed nothing"); var late = Join(h, "Late"); Say(Until(5, () => late.In), "and another can still come in"); late.Dispose(); Until(1, () => h.Host.Guests.Count == 1);

        // a guest with a doctored game, who has the keys: every one of these must cost them the connection and nothing else
        static byte[] F(params object[] p) { var m = new MemoryStream(); foreach (var o in p) m.Write(o switch { int v => [(byte)v], ushort v => BitConverter.GetBytes(v), uint v => BitConverter.GetBytes(v), long v => BitConverter.GetBytes(v)[..6], byte[] v => v, _ => throw new InvalidOperationException() }); return m.ToArray(); }
        var evil = new (string, byte[])[] { ("a message of two billion bytes", F(6, 0, 0L, (ushort)8, new byte[] { 255, 255, 255, 127, 1, 2, 3, 4 })), ("a length below zero", F(6, 0, 0L, (ushort)4, new byte[] { 255, 255, 255, 255 })), ("one just over the limit", F(6, 0, 0L, (ushort)4, BitConverter.GetBytes(65537))), ("a big one over the limit", F(6, 32, 0L, (ushort)4, BitConverter.GetBytes((4 << 20) + 1))), ("bytes far ahead of what was allowed", F(6, 0, 1L << 40, (ushort)4, new byte[4])), ("a channel that does not exist", F(6, 77, 0L, (ushort)1, new byte[1])), ("a piece cut short", F(6, 0, 0L, (ushort)500, new byte[3])), ("word of packets never sent", F(2, 1L << 30, (ushort)0, 0)), ("leave to send on a channel never used", F(3, 9, 99L)), ("state with a piece missing its end", F(5, 1, 5u, (ushort)2500, 0, new byte[600])), ("piece 200 of one", F(5, 1, 5u, (ushort)10, 200, new byte[10])), ("an unknown kind", F(99)), ("an unknown goodbye", F(4, 250, 0)) };
        var fell = new List<string>(); foreach (var (what, b) in evil) { var g = Join(h, "Mallory"); if (!Until(4, () => g.In)) { fell.Add(what + " (did not get in)"); continue; } var id = g.Guest.Id; g.Guest.Blurt(b); if (!Until(2, () => h.Left is { } l && l.Guest == id && l.Why == Why.Broken)) fell.Add(what); g.Dispose(); } Say(fell.Count == 0, fell.Count == 0 ? $"{evil.Length} kinds of malice from inside, each thrown out" : "not thrown out: " + string.Join(", ", fell));
        var mem = GC.GetTotalMemory(true); var rounds = 0; for (var i = 0; i < 25; i++)
        {
            var g = Join(h, "Mallory"); if (!Until(4, () => g.In)) break; for (var k = 0; k < 50; k++) { var b = new byte[luck.Next(1, 1100)]; luck.NextBytes(b); b[0] = (byte)luck.Next(1, 7); if (b.Length > 8 && k % 2 == 0) { b[1] = (byte)luck.Next(0, 36); for (var j = 3; j < 8; j++) b[j] = 0; } g.Guest.Blurt(b); } Until(0.03, () => h.Host.Guests.Count == 1); g.Dispose(); rounds++;
        }
        Say(rounds == 25 && h.P.Faults == 0, $"{rounds} guests blurting {rounds * 50} random packets under a good key, no stumble{(h.P.Fault != null ? ": " + h.P.Fault : "")}"); ok.Guest.Send(0, Note(2, 50)); Say(Until(2, () => h.Got(NetKind.Message, 0, ok.Guest.Id).Count() == 2), "and still the first guest is served"); h.All.Clear(); Rest(0.2); var more = GC.GetTotalMemory(true) - mem; Say(more < 8 << 20, $"memory is {more / 1024} KB off from before");
    }

    static void Lan()
    {
        using var b = new LanBrowser(true); Say(b.Games.Count == 0, "the list is empty at first"); var one = Host(o => { o.Port = NetHost.DefaultPort; o.Note = "Spring 1899"; o.Listed = true; }); var two = Host(o => { o.Port = NetHost.DefaultPort; o.Name = "Bitter Creek"; o.Password = "x"; o.Listed = true; }); Host(o => { o.Port = NetHost.DefaultPort; o.Name = "Hidden"; o.Listed = false; });
        Say(Until(4, () => b.Games.Count == 2), $"two games are listed and a hidden one is not: {string.Join("; ", b.Games.Select(g => $"{g.Name}, {g.Note}, {g.Players} of {g.MaxPlayers}, version {g.Version}, {(g.NeedsPassword ? "password" : "open")}, {g.Ms} ms, {g.At}"))}"); if (b.Games.Count != 2) return; Say(b.Games[0].NeedsPassword && !b.Games[1].NeedsPassword && !b.Games[1].NeedsCode && b.Games[1].Note == "Spring 1899" && Until(4, () => b.Games.Count == 2 && b.Games.All(g => g.Ms < 60)), "with password, note and round trip");
        var guest = new Side(NetGuest.Join(b.Games[1], new() { Name = "Cole", Version = "0.1.0", Bind = Me })); Say(Until(3, () => guest.In) && Until(3, () => b.Games.FirstOrDefault(g => g.Name == "Sweetwater")?.Players == 2), "one is joined from the list, which then counts two players"); one.Host.Note = "Summer 1899"; Say(Until(3, () => b.Games.Any(g => g.Note == "Summer 1899")), "the note can change"); var plain = Join("127.0.0.1", "Ada"); Say(Until(3, () => plain.In), "the address alone finds the port by itself");
        var t0 = Now; two.P.Vanish(); one.Host.Stop(); Say(Until(6, () => b.Games.Count == 0), $"both are off the list {Now - t0:0.0} s after they went");
    }

    /// <summary>A router for the test: tells where it is, describes itself and opens ports, or finds some way not to.</summary>
    sealed class FakeRouter : IDisposable
    {
        public string Mode, Ip = "203.0.113.77"; public readonly List<string> Asked = []; public readonly Dictionary<int, (int Port, string To, int Lease)> Open = []; /// <summary>UDP, TCP or both, as they are open now.</summary>
        public readonly HashSet<string> Kinds = []; readonly UdpClient _ssdp = new(new IPEndPoint(Me, 0)), _pmp = new(new IPEndPoint(Me, 0)); readonly TcpListener _http = new(Me, 0); int _said;
        public FakeRouter(string mode) { Mode = mode; _http.Start(); _ = Find(); _ = Serve(); _ = Pmp(); }
        public RouterOptions Ask(bool pmp = false) => new() { Me = Me, Wait = 0.45, LeaseSeconds = 2, Ssdp = pmp ? null : (IPEndPoint)_ssdp.Client.LocalEndPoint, Pmp = pmp ? (IPEndPoint)_pmp.Client.LocalEndPoint : null };
        async Task Find()
        {
            try
            {
                while (true)
                {
                    var r = await _ssdp.ReceiveAsync(); if (Mode == "silent" || !Encoding.ASCII.GetString(r.Buffer).Contains("InternetGatewayDevice:1")) continue; var at = Mode == "lure" ? "http://192.0.2.1:80/x.xml" : $"http://127.0.0.1:{((IPEndPoint)_http.LocalEndpoint).Port}/desc.xml"; await _ssdp.SendAsync(Encoding.ASCII.GetBytes("garbage\r\n\r\n"), r.RemoteEndPoint);
                    await _ssdp.SendAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nCACHE-CONTROL: max-age=120\r\nLocation: {at}\r\nST: urn:schemas-upnp-org:device:InternetGatewayDevice:1\r\n\r\n"), r.RemoteEndPoint);
                }
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException) { }
        }
        const string Soap = "http://schemas.xmlsoap.org/soap/envelope/", About = "<?xml version=\"1.0\"?><root xmlns=\"urn:schemas-upnp-org:device-1-0\"><device><deviceType>urn:schemas-upnp-org:device:InternetGatewayDevice:1</deviceType><serviceList><service><serviceType>urn:schemas-upnp-org:service:Layer3Forwarding:1</serviceType><controlURL>/l3</controlURL></service></serviceList><deviceList><device><deviceList><device><serviceList><service><serviceType>urn:schemas-upnp-org:service:WANIPConnection:1</serviceType><serviceId>x</serviceId><controlURL>/ctl/IPConn</controlURL></service></serviceList></device></deviceList></device></deviceList></device></root>";
        async Task Serve()
        {
            try
            {
                while (true)
                {
                    using var c = await _http.AcceptTcpClientAsync(); var s = c.GetStream(); var b = new byte[65536]; var n = 0; string head; while (true) { var k = await s.ReadAsync(b.AsMemory(n)); n += k; head = Encoding.UTF8.GetString(b, 0, n); if (k == 0) break; var body = head.IndexOf("\r\n\r\n"); if (body < 0) continue; var m = Regex.Match(head, @"Content-Length: (\d+)", RegexOptions.IgnoreCase); if (n - body - 4 >= (m.Success ? int.Parse(m.Groups[1].Value) : 0)) break; }
                    var code = "200 OK"; string text; string Arg(string k) => Regex.Match(head, $"<{k}>([^<]*)</{k}>").Groups[1].Value; string Yes(string inside = "") => $"<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"{Soap}\"><s:Body><u:Response xmlns:u=\"urn:schemas-upnp-org:service:WANIPConnection:1\">{inside}</u:Response></s:Body></s:Envelope>";
                    string Wrong(int e) { code = "500 Internal Server Error"; return $"<s:Envelope xmlns:s=\"{Soap}\"><s:Body><s:Fault><faultcode>s:Client</faultcode><faultstring>UPnPError</faultstring><detail><UPnPError xmlns=\"urn:schemas-upnp-org:control-1-0\"><errorCode>{e}</errorCode><errorDescription>no</errorDescription></UPnPError></detail></s:Fault></s:Body></s:Envelope>"; }
                    if (head.StartsWith("GET")) text = Mode == "rubbish" ? "<root><unclosed" : About;
                    else
                    {
                        var what = Regex.Match(head, "#(\\w+)\"").Groups[1].Value; var ext = int.TryParse(Arg("NewExternalPort"), out var p) ? p : 0; text = what switch { "GetExternalIPAddress" => Yes($"<NewExternalIPAddress>{Ip}</NewExternalIPAddress>"), "AddPortMapping" when Mode == "refuse" => Wrong(606), "AddPortMapping" when Mode == "forever" && Arg("NewLeaseDuration") != "0" => Wrong(725), "AddPortMapping" when Mode == "taken" && _said++ == 0 => Wrong(718), "AddPortMapping" or "DeletePortMapping" => Yes(), _ => Wrong(401) };
                        lock (Asked) { Asked.Add(what); if (code[0] == '2' && what == "AddPortMapping") Open[ext] = (int.Parse(Arg("NewInternalPort")), Arg("NewInternalClient"), int.Parse(Arg("NewLeaseDuration"))); else if (what == "DeletePortMapping") Open.Remove(ext); if (code[0] == '2' && what == "AddPortMapping") Kinds.Add(Arg("NewProtocol")); else if (what == "DeletePortMapping") Kinds.Remove(Arg("NewProtocol")); }
                    }
                    var d = Encoding.UTF8.GetBytes(text); await s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {code}\r\nContent-Type: text/xml\r\nContent-Length: {d.Length}\r\nConnection: close\r\n\r\n")); await s.WriteAsync(d);
                }
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException or IOException) { }
        }
        async Task Pmp()
        {
            try
            {
                while (true)
                {
                    var r = await _pmp.ReceiveAsync(); var q = r.Buffer; byte[] a; if (q[1] == 0) { a = new byte[12]; a[1] = 128; IPAddress.Parse(Ip).GetAddressBytes().CopyTo(a, 8); }
                    else { a = new byte[16]; a[1] = (byte)(128 + q[1]); var into = BinaryPrimitives.ReadUInt16BigEndian(q.AsSpan(4)); var life = BinaryPrimitives.ReadInt32BigEndian(q.AsSpan(8)); if (Mode == "refuse") a[3] = 2; else lock (Asked) { Asked.Add("pmp"); var of = q[1] == 2 ? "TCP" : "UDP"; if (life == 0) { Open.Clear(); Kinds.Remove(of); } else { Open[50123] = (into, "", life); Kinds.Add(of); } } q.AsSpan(4, 2).CopyTo(a.AsSpan(8)); BinaryPrimitives.WriteUInt16BigEndian(a.AsSpan(10), 50123); q.AsSpan(8, 4).CopyTo(a.AsSpan(12)); }
                    await _pmp.SendAsync(a, r.RemoteEndPoint);
                }
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException) { }
        }
        public int Mapped { get { lock (Asked) return Open.Count; } }
        public int Times(string what) { lock (Asked) return Asked.Count(x => x == what); }
        public void Dispose() { _ssdp.Dispose(); _pmp.Dispose(); _http.Stop(); }
    }

    static void Routers()
    {
        static DoorState Ask(FakeRouter r, Side h, bool pmp = false, bool forever = false) { var o = r.Ask(pmp); o.AllowPermanent = forever; h.Host.OpenToInternet(o); Until(8, () => h.Count(NetKind.Internet) > 0); return h.Host.Internet; }
        using (var r = new FakeRouter("good"))
        {
            var h = Host(); var before = h.Host.Code; Rest(0.3); Say(r.Asked.Count == 0 && h.Host.Internet.Door == Way.Shut, "a host asks the router for nothing by itself"); var d = Ask(r, h); Say(d.Door == Way.Open && d.Public.ToString() == $"203.0.113.77:{h.Host.Port}", $"asked to, it opens {d.Public}, {d.Detail}"); (int Port, string To, int Lease) m; lock (r.Asked) r.Open.TryGetValue(h.Host.Port, out m); Say(m.Port == h.Host.Port && m.To == "127.0.0.1" && m.Lease == 2, $"for this computer, on a lease of {m.Lease} s");
            var c = JoinCode.Read(h.Host.Code, out _); Say(h.Host.Code != before && c.At.Any(e => e.Equals(d.Public)), $"the code has the public address now: {h.Host.Code}"); Say(Until(4, () => r.Times("AddPortMapping") >= 3), "the lease is renewed while the game runs"); var near = Join(h.Host.Code); Say(Until(4, () => near.In), "a guest in the same house gets in with the same code"); h.Dispose(); Say(r.Mapped == 0 && r.Times("DeletePortMapping") > 0, "and the port is given back at the end");
        }
        foreach (var (mode, ip, want, what) in new[] { ("refuse", "203.0.113.77", Way.Refused, "a router that refuses"), ("silent", "", Way.NoRouter, "a router that says nothing"), ("lure", "", Way.NoRouter, "one that points at another machine"), ("rubbish", "", Way.NoRouter, "one that talks rubbish"), ("good", "100.72.3.4", Way.BehindAnotherNat, "one whose own address the provider shares out"), ("good", "192.168.0.7", Way.BehindAnotherNat, "one behind another router"), ("good", "0.0.0.0", Way.Refused, "one that is not on the internet"), ("forever", "203.0.113.77", Way.Refused, "one that only opens for good") })
            using (var r = new FakeRouter(mode) { Ip = ip }) { var h = Host(); var t0 = Now; var d = Ask(r, h); Say(d.Door == want && r.Mapped == 0, $"{what}: {d.Door} after {Now - t0:0.0} s{(d.Detail != "" ? $" ({d.Detail})" : "")}"); h.Dispose(); }
        using (var r = new FakeRouter("forever")) { var h = Host(); var d = Ask(r, h, false, true); Say(d.Door == Way.Open && r.Mapped == 1, "with leave from the player it opens for good"); h.Host.CloseToInternet(); Say(Until(3, () => r.Mapped == 0) && h.Host.Internet.Door == Way.Shut, "and shuts when asked to"); h.Dispose(); }
        using (var r = new FakeRouter("refuse")) { var h = Host(); var no = Ask(r, h); r.Mode = "good"; h.All.Clear(); var yes = Ask(r, h); Say(no.Door == Way.Refused && yes.Door == Way.Open && r.Mapped == 1, "after a no it can be asked again, once UPnP is switched on"); h.Host.CloseToInternet(); Ask(r, h); Until(8, () => h.Host.Internet.Door == Way.Open); Rest(0.5); Say(h.Host.Internet.Door == Way.Open && r.Mapped == 1, $"switched off and straight on again it is really open: {h.Host.Internet.Door}, {r.Mapped} in the router"); h.Dispose(); Say(r.Mapped == 0, "and that one is given back too"); }
        using (var r = new FakeRouter("taken")) { var h = Host(); var d = Ask(r, h); Say(d.Door == Way.Open && d.Public.Port != h.Host.Port && JoinCode.Read(h.Host.Code, out _).At.Any(e => e.Equals(d.Public)), $"a port that is taken in the router: another one, {d.Public}, and the code knows it"); h.Dispose(); Say(r.Mapped == 0, "given back as well"); }
        using (var r = new FakeRouter("good")) { var h = Host(); var d = Ask(r, h, true); Say(d.Door == Way.Open && d.Public.ToString() == "203.0.113.77:50123", $"NAT-PMP: {d.Public}, {d.Detail}"); h.Dispose(); Say(Until(1, () => r.Mapped == 0), "NAT-PMP: given back"); } using (var r = new FakeRouter("refuse")) { var h = Host(); Say(Ask(r, h, true).Door == Way.Refused, "NAT-PMP: refused"); }
    }

    // ------------------------------------------------------------------ TCP, tunnels and ports

    /// <summary>What playit.gg does, on this computer: it listens at an address of its own and passes everything on to the host, by UDP and TCP alike, so that every guest seems to sit at the host's computer.</summary>
    sealed class Tunnel : IDisposable
    {
        readonly int _to; readonly UdpClient _udp; readonly TcpListener _tcp; readonly Dictionary<IPEndPoint, UdpClient> _back = []; readonly List<Socket> _lines = []; public int Lines, Port; public bool Dead; public double Slow;
        public Tunnel(int to, bool udp = true, bool tcp = true)
        {
            _to = to; for (var i = 0; ; i++) try { _tcp = new(Me, 0); _tcp.Start(); Port = ((IPEndPoint)_tcp.LocalEndpoint).Port; if (udp) _udp = new(new IPEndPoint(Me, Port)); break; } catch (SocketException) when (i < 20) { _tcp.Stop(); } if (udp) _ = Udp(); if (tcp) _ = Tcp(); else _tcp.Stop();
        }
        async Task Udp() { try { while (true) { var r = await _udp.ReceiveAsync(); UdpClient b; lock (_back) if (!_back.TryGetValue(r.RemoteEndPoint, out b)) { _back[r.RemoteEndPoint] = b = new(new IPEndPoint(Me, 0)); _ = Home(b, r.RemoteEndPoint); } await b.SendAsync(r.Buffer, new IPEndPoint(Me, _to)); } } catch (Exception e) when (e is SocketException or ObjectDisposedException) { } }
        async Task Home(UdpClient b, IPEndPoint to) { try { while (true) { var r = await b.ReceiveAsync(); await _udp.SendAsync(r.Buffer, to); } } catch (Exception e) when (e is SocketException or ObjectDisposedException) { } }
        async Task Tcp() { try { while (true) { var a = await _tcp.AcceptSocketAsync(); if (Dead) { a.Dispose(); continue; } var b = Pipe.New(); try { await b.ConnectAsync(Me, _to); } catch (SocketException) { a.Dispose(); b.Dispose(); continue; } a.NoDelay = true; lock (_lines) { _lines.Add(a); _lines.Add(b); Lines++; } _ = Pass(a, b); _ = Pass(b, a); } } catch (Exception e) when (e is SocketException or ObjectDisposedException) { } }
        async Task Pass(Socket a, Socket b) { var d = new byte[7001]; try { while (true) { var n = await a.ReceiveAsync(d); if (n == 0) break; if (Slow > 0) await Task.Delay((int)Slow); for (var at = 0; at < n;) at += await b.SendAsync(d.AsMemory(at, n - at)); } } catch (Exception e) when (e is SocketException or ObjectDisposedException) { } a.Dispose(); b.Dispose(); }
        /// <summary>Breaks every TCP line, as a tunnel does when it starts anew.</summary>
        public void Cut() { lock (_lines) { foreach (var s in _lines) s.Dispose(); _lines.Clear(); } }
        public void Dispose() { Cut(); _udp?.Dispose(); _tcp.Stop(); lock (_back) foreach (var b in _back.Values) b.Dispose(); }
    }
    static Why Knock(string where, out Side g, Action<GuestOptions> more = null) { var x = g = Join(where, "Cole", more); Until(12, () => x.Guest.State != GuestState.Knocking); return x.In ? Why.None : x.Guest.Why; }

    static void Tcp()
    {
        var h = Host(o => o.By = Carry.Tcp); bool Open(Action a) { try { a(); return true; } catch (SocketException) { return false; } } Say(Open(() => new UdpClient(new IPEndPoint(Me, h.Host.Port)).Dispose()), "a host by TCP alone listens at no UDP port"); var t0 = Now; Say(Knock(h.Host.Code, out var g) == Why.None && g.Guest.ByTcp && Until(2, () => h.Host.Guests.Count == 1) && h.Host.Guests[0].ByTcp, $"a guest who knows nothing about it gets in by TCP, in {Now - t0:0.0} s"); t0 = Now; Say(Knock(h.Host.Code, out var g2, o => o.By = Carry.Tcp) == Why.None, $"one who is told to use TCP in {Now - t0:0.00} s"); Say(Knock(h.Host.Code, out _, o => { o.By = Carry.Udp; o.Patience = 2; }) == Why.NoAnswer, "and one who only speaks UDP hears nothing"); Clear();
        h = Host(o => o.By = Carry.Udp); Say(!Open(() => { using var c = Pipe.New(); c.Connect(Me, h.Host.Port); }), "a host by UDP alone answers nobody by TCP"); Say(Knock(h.Host.Code, out g) == Why.None && !g.Guest.ByTcp, "guests come by UDP"); Say(Knock(h.Host.Code, out _, o => { o.By = Carry.Tcp; o.Patience = 2; }) == Why.NoAnswer, "and one who only speaks TCP finds nobody"); Clear();
        h = Host(o => o.By = Carry.Both); Say(Knock(h.Host.Code, out g) == Why.None && !g.Guest.ByTcp && Knock(h.Host.Code, out g2, o => o.By = Carry.Tcp) == Why.None && g2.Guest.ByTcp, "with both, UDP comes first and TCP works as well"); using (var t = new Tunnel(h.Host.Port, udp: false)) { t0 = Now; Say(Knock($"127.0.0.1:{t.Port}", out var g3) == Why.None && g3.Guest.ByTcp, $"where UDP is not let through, TCP is found in {Now - t0:0.0} s"); } Clear();

        // a line that breaks in the middle
        h = Host(o => o.By = Carry.Tcp); using var w = new Tunnel(h.Host.Port, udp: false); g = Join($"127.0.0.1:{w.Port}"); Until(5, () => g.In && h.Count(NetKind.Joined) == 1); var world = new byte[3_000_000]; new Random(3).NextBytes(world); h.Host.SendBig(g.Guest.Id, 0, world);
        for (var n = 0; n < 300; n++) { h.Host.SendAll(0, Note(n, 900)); g.Guest.Send(0, Note(n, 200)); g.Guest.SendNewest(0, Note(n, 40)); Rest(0.01); if (n is 60 or 150 or 220) w.Cut(); } Until(8, () => g.Count(NetKind.Message) == 300 && h.Count(NetKind.Message) == 300 && g.Count(NetKind.Big) == 1);
        Say(InOrder(g.Got(NetKind.Message, 0), 300) && InOrder(h.Got(NetKind.Message, 0, g.Guest.Id), 300) && w.Lines >= 4, $"the line is cut three times and dialled anew: 300 messages each way, none missing, none twice, {w.Lines} lines in all"); Say(g.Got(NetKind.Big, 0).FirstOrDefault().Data is { } d && d.AsSpan().SequenceEqual(world) && h.Count(NetKind.Joined) == 1 && h.Count(NetKind.Left) == 0, "the world that was on its way came whole, and the game noticed nothing"); w.Dead = true; w.Cut(); t0 = Now; Say(Until(14, () => g.Left?.Why == Why.Lost) && Until(3, () => h.Left?.Why == Why.Lost), $"when it stays cut, both sides know after {Now - t0:0.0} s"); Clear();

        // strangers
        h = Host(o => o.By = Carry.Both); g = Join(h, "Ada", o => o.By = Carry.Tcp); Until(4, () => h.Count(NetKind.Joined) == 1); var luck = new Random(5); var mute = new List<Socket>(); var mem = GC.GetTotalMemory(true); for (var i = 0; i < 300; i++) { var s = Pipe.New(); try { s.Connect(Me, h.Host.Port); mute.Add(s); } catch (SocketException) { s.Dispose(); } } Say(Knock($"127.0.0.1:{h.Host.Port}", out var late, o => o.By = Carry.Tcp) == Why.None, $"with {mute.Count} silent lines open a friend still gets in"); foreach (var s in mute) s.Dispose();
        for (var i = 0; i < 400; i++) { using var s = Pipe.New(); try { s.Connect(Me, h.Host.Port); for (var k = luck.Next(1, 6); k > 0; k--) { var b = new byte[luck.Next(1, 5000)]; luck.NextBytes(b); if (i % 2 == 0) for (var at = 0; at + 60 < b.Length; at += 42) { b[at] = 40; b[at + 1] = 0; "HWDY"u8.CopyTo(b.AsSpan(at + 2)); b[at + 6] = 1; b[at + 7] = (byte)luck.Next(9); } s.Send(b); } } catch (SocketException) { } if (i % 20 == 0) Until(0.002, () => false); }
        using (var s = Pipe.New()) { s.Connect(Me, h.Host.Port); s.SendTimeout = 200; var b = new byte[42 * 1500]; for (var at = 0; at < b.Length; at += 42) { b[at] = 40; "HWDY"u8.CopyTo(b.AsSpan(at + 2)); b[at + 6] = 1; b[at + 7] = 1; } var n = 0; t0 = Now; try { while (Now - t0 < 1.5) n += s.Send(b); } catch (SocketException) { } Rest(0.1); Console.WriteLine($"      a flood of small packets: {n / 1.5e6:0} MB a second taken"); }
        Say(h.P.Faults == 0 && !h.P.Over, $"400 lines of garbage and a flood, and the host stands{(h.P.Fault != null ? ": " + h.P.Fault : "")}"); g.Guest.Send(0, Note(1, 50)); Say(Until(3, () => h.Count(NetKind.Message) == 1) && h.Host.Guests.Count == 2 && g.In, "those who were in noticed nothing"); Say(Until(12, () => h.Host.PipeCount == 2), $"and the lines of strangers are gone: {h.Host.PipeCount} left"); h.All.Clear(); Say(GC.GetTotalMemory(true) - mem < 12 << 20, $"memory is {(GC.GetTotalMemory(true) - mem) / 1024} KB off from before");
        h.Host.Stop(); Say(Until(2, () => g.Left?.Why == Why.HostClosed), "a goodbye arrives by TCP as well"); var port = h.Host.Port; Clear(); h = Host(o => { o.By = Carry.Both; o.Port = port; o.Exact = true; }); Say(h.Host.Port == port, "and the same port can be opened again at once");
    }

    static void Tunnels()
    {
        foreach (var by in new[] { Carry.Udp, Carry.Tcp })
        {
            var mine = RandomNumberGenerator.GetBytes(16); var h = Host(o => { o.By = by; o.OpenHere = false; o.Owner = mine; }); using var t = new Tunnel(h.Host.Port, by == Carry.Udp, by == Carry.Tcp); var at = $"127.0.0.1:{t.Port}"; Console.WriteLine($"      by {by}");
            Say(Knock(at, out _) == Why.NeedsCode, "a stranger who comes through the tunnel is asked for the code, though they seem to sit at this computer"); Say(Knock(at, out _, o => o.Key = RandomNumberGenerator.GetBytes(16)) == Why.NeedsCode, "with a key of their own as well"); Say(Knock($"127.0.0.1:{h.Host.Port}", out var own, o => o.Key = mine) == Why.None, "the owner walks in"); own.Guest.Leave(); Until(2, () => h.Host.Guests.Count == 0);
            var bare = h.Host.Code; Say(h.Host.UseAddress($"  {(by == Carry.Tcp ? "tcp" : "udp")}://localhost:{t.Port}/ ") == null && Until(5, () => h.Host.Outside != null) && h.Host.Code != bare && JoinCode.Read(h.Host.Code, out _).At.Any(e => e.Port == t.Port), $"the address of the tunnel is looked up and goes into the code: {h.Host.Code}"); Say(h.Count(NetKind.Internet) == 1, $"the host is told: {h.All.LastOrDefault(e => e.Kind == NetKind.Internet).Text}");
            var c = JoinCode.Read(h.Host.Code, out _); var far = JoinCode.Make([.. c.At.Where(e => e.Port == t.Port)], c.Secret); var g = Enumerable.Range(0, 7).Select(i => Join(far, $"Guest {i}", o => o.Key = RandomNumberGenerator.GetBytes(16))).ToArray(); Say(Until(10, () => g.All(x => x.In)) && h.Host.Guests.Count == 7, $"seven friends come through it at once with the code: {string.Join(", ", g.Select(x => x.In ? "in" : x.Guest.Why.ToString()))}"); for (var n = 0; n < 50; n++) { h.Host.SendAll(0, Note(n, 1000)); foreach (var x in g) x.Guest.Send(0, Note(n, 100)); Rest(0.005); } Say(Until(5, () => g.All(x => InOrder(x.Got(NetKind.Message, 0), 50) && InOrder(h.Got(NetKind.Message, 0, x.Guest.Id), 50))), "and everything reaches everybody"); Clear();
        }
        var q = Host(o => { o.OpenHere = false; o.Password = "silver"; }); using (var t = new Tunnel(q.Host.Port)) Say(Knock($"localhost:{t.Port}", out _) == Why.NeedsPassword && Knock($"localhost:{t.Port}", out _, o => o.Password = "silver") == Why.None, "with a password the bare address of the tunnel will do as well"); Clear();
        q = Host(); Say(Knock($"127.0.0.1:{q.Host.Port}", out var a) == Why.None, "where it is allowed, people on this computer walk in"); a.Guest.Leave(); q.Host.UseAddress("203.0.113.5:4000"); Say(q.Host.Code.Length > 12 && Knock($"127.0.0.1:{q.Host.Port}", out _) == Why.NeedsCode, "but never once there is a tunnel"); q.Host.UseAddress(null); Say(q.Host.Outside == null && Knock($"127.0.0.1:{q.Host.Port}", out _) == Why.None, "and again when it is taken out");
        var said = new[] { "name.at.ply.gg", "name.at.ply.gg:0", "a b:77", "name.at.ply.gg:abc", "2001:db8::1", "http://" }.Select(s => q.Host.UseAddress(s)).ToList(); Say(said.TrueForAll(s => s is { Length: > 10 }) && q.Host.Trouble == said[^1], $"nonsense gets plain words: {string.Join(" / ", said)}"); Say(q.Host.UseAddress("nowhere.invalid:4000") == null && Until(8, () => q.Host.Trouble != null), $"a name that does not exist: {q.Host.Trouble}"); Say(JoinCode.Read(q.Host.Code, out _) != null, "and there is a code all the same");
    }

    static void Ports()
    {
        foreach (var by in new[] { Carry.Udp, Carry.Tcp, Carry.Both }) { var h = Host(o => { o.By = by; o.Port = 45210; o.Exact = true; }); var no = ""; try { Host(o => { o.By = by; o.Port = 45210; o.Exact = true; }); } catch (SocketException e) { no = e.SocketErrorCode.ToString(); } Say(h.Host.Port == 45210 && no != "", $"by {by}: a port that was asked for is taken or refused, never swapped for another ({no})"); Clear(); }
        using var b = new LanBrowser(true); var far = Host(o => { o.Port = 45310; o.Exact = true; o.Listed = true; }); Say(Until(4, () => b.Games.Count == 1) && b.Games[0].At.Port == 45310, $"a game at a port of its own is still in the list: {(b.Games.Count > 0 ? b.Games[0].At : "no")}"); if (b.Games.Count == 1) { var g = new Side(NetGuest.Join(b.Games[0], new() { Name = "Cole", Version = "0.1.0", Bind = Me })); Say(Until(3, () => g.In), "and can be joined from there"); } var usual = Host(o => { o.Port = NetHost.DefaultPort; o.Exact = true; o.Listed = true; o.Name = "Bitter Creek"; }); Say(Until(4, () => b.Games.Count == 2), "beside one at the usual port"); Clear();
        foreach (var pmp in new[] { false, true }) foreach (var by in new[] { Carry.Udp, Carry.Tcp, Carry.Both }) using (var r = new FakeRouter("good")) { var h = Host(o => o.By = by); h.Host.OpenToInternet(r.Ask(pmp)); Until(8, () => h.Count(NetKind.Internet) > 0); string want = by switch { Carry.Udp => "UDP", Carry.Tcp => "TCP", _ => "TCP UDP" }, got; lock (r.Asked) got = string.Join(" ", r.Kinds.Order()); h.Dispose(); Until(1, () => r.Kinds.Count == 0); Say(got == want && h.Host.Internet.Door == Way.Open && r.Kinds.Count == 0, $"{(pmp ? "NAT-PMP" : "UPnP")}, by {by}: the router opens {got}, and takes it back ({h.Host.Internet.Door} {h.Host.Internet.Detail})"); }
    }

    static void Gone()
    {
        var key = RandomNumberGenerator.GetBytes(16); var h = Host(o => { o.Timeout = 2; o.MaxGuests = 2; }); var g = Join(h, "Cole", o => { o.Timeout = 2; o.Key = key; }); var k = Join(h, "Ada", o => o.Timeout = 2); Until(4, () => h.Count(NetKind.Joined) == 2 && g.In && k.In); Rest(2.3); Say(h.Host.Guests.Count == 2 && g.In, "with nothing to say for longer than the timeout, the line stays up"); var id = g.Guest.Id; g.P.Vanish(); Rest(0.7); var q = h.Host.Guests.FirstOrDefault(x => x.Id == id)?.Quiet ?? 0; Say(q > 0.3, $"a guest whose plug was pulled has been quiet for {q:0.0} s");
        var other = Join(h, "Jed"); Until(3, () => other.Guest.State == GuestState.Out); Say(other.Guest.Why == Why.Full, "their seat is still kept, so somebody else finds the game full"); Rest(0.1); g = Join(h, "Cole", o => { o.Timeout = 2; o.Key = key; }); Say(Until(3, () => g.In && h.Count(NetKind.Joined) == 3) && h.All.Any(e => e.Kind == NetKind.Left && e.Guest == id && e.Why is Why.Replaced or Why.Lost) && h.Host.Guests.Count == 2 && h.Host.Guests.Any(x => x.Key.SequenceEqual(key)), $"but they get in again at once with their key, as number {g.Guest.Id} for {id} ({h.Left?.Why})"); g.Guest.Send(0, Note(7, 30)); Say(Until(2, () => h.Got(NetKind.Message, 0, g.Guest.Id).Any()), "and play on");
        id = g.Guest.Id; var t0 = Now; g.P.Vanish(); Say(Until(4, () => h.Left is { } l && l.Guest == id && l.Why == Why.Lost) && Now - t0 < 3.5, $"gone for good, they are lost after {Now - t0:0.0} s"); Say(h.Host.Guests.Count == 1 && !h.Host.Send(id, 0, [1]) && k.In, "the other one stays"); t0 = Now; h.P.Vanish(); Say(Until(4, () => k.Left?.Why == Why.Lost) && Now - t0 < 3.5, $"the host's plug is pulled: lost after {Now - t0:0.0} s"); Say(!k.Guest.Send(0, [1]), "and nothing more can be sent"); Clear();
        h = Host(); g = Join(h); Until(3, () => h.Count(NetKind.Joined) == 1); id = g.Guest.Id; var big = new byte[256 << 10]; Sides.Remove(g); for (var i = 0; i < 40; i++) h.Host.Send(id, i % 4, big); Rest(0.5); var unread = g.P.Unread; Say(unread is >= 16 and <= 24 && h.Host.Guests.Count == 1, $"a game that does not read for a while has {unread} of 40 messages of 256 KB lying there, and the host keeps the rest"); Sides.Add(g); Say(Until(3, () => g.Count(NetKind.Message) == 40), "once it reads again, all of them come"); Sides.Remove(g);
        for (var i = 0; i < 160; i++) h.Host.Send(id, i % 4, big); Say(Until(4, () => h.Left?.Why == Why.TooSlow), "one that never reads is let go once 32 MB wait for them"); Sides.Add(g);
    }

    static void Many()
    {
        var h = Host(o => o.FromGuests = new()); var g = new[] { Join(h, "Cole"), Join(h, "Ada"), Join(h, "Jed") }; Until(4, () => h.Count(NetKind.Joined) == 3 && g.All(x => x.In)); var got = new int[3]; var wrong = 0; for (var i = 0; i < 3; i++) { var n = i; g[i].On = e => { if (e.Kind == NetKind.Message && Num(e.Data) != got[n]++) wrong++; }; } var from = new Dictionary<int, int>(); h.On = e => { if (e.Kind != NetKind.Message) return; var was = from.GetValueOrDefault(e.Guest); if (Num(e.Data) != was) wrong++; from[e.Guest] = was + 1; };
        var full = new byte[6 << 20]; foreach (var x in g) { h.Host.SendBig(x.Guest.Id, 0, full); x.Guest.SendBig(0, full); } Until(10, () => h.Count(NetKind.Big) == 3 && g.All(x => x.Count(NetKind.Big) == 1)); // the notes on packets under way are kept and used again, so let them all be made first
        var mem = new List<long>(); const int N = 10000; for (var round = 1; round <= 4; round++)
        {
            var t0 = Now; for (var n = (round - 1) * N; n < round * N; n++) { h.Host.SendAll(0, Note(n, 40)); foreach (var x in g) x.Guest.Send(3, Note(n, 24)); if (n % 400 == 0) Until(0.001, () => false); }
            var ok = Until(15, () => got.All(x => x == round * N) && from.Count == 3 && from.Values.All(x => x == round * N)); var took = Now - t0; foreach (var s in Sides) { s.All.Clear(); s.All.TrimExcess(); } Until(2, () => h.Host.Guests.All(x => x.Line.Waiting == 0)); mem.Add(GC.GetTotalMemory(true)); Say(ok && wrong == 0, $"round {round}: {N * 6} messages in {took:0.00} s, all in order, {mem[^1] >> 10} KB in use after it, {h.Host.Guests.Sum(x => x.Line.Waiting)} bytes waiting, {h.P.Unread + g.Sum(x => x.P.Unread)} events unread");
        }
        Say(mem[3] - mem[1] < 200 << 10, $"{(mem[3] - mem[1]) / 1024} KB more after the fourth round than after the second"); var cpu = Process.GetCurrentProcess().TotalProcessorTime; Rest(1); var idle = (Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalMilliseconds / 1000; Console.WriteLine($"      with nothing to do, four sides and this test use {idle:P1} of one core");
        var threads = Process.GetCurrentProcess().Threads.Count; Clear(); for (var i = 0; i < 8; i++) { var a = Host(); Join(a); Until(3, () => a.Count(NetKind.Joined) == 1); Clear(); } var after = Process.GetCurrentProcess().Threads.Count; Say(after <= threads + 4, $"eight games started and closed leave no threads behind ({threads} before, {after} now)");
    }
}
