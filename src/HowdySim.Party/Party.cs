using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using HowdySim.Net;
using HowdySim.Sim;

namespace HowdySim.Party;

/// <summary>How a world is opened to friends. Everything has a default that will do.</summary>
public sealed class PartyOptions
{
    /// <summary>What the list of games on the local network says. Empty takes the name of whoever plays here.</summary>
    public string Name = "", Password; /// <summary>Last time's secret, see <see cref="Party.Secret"/>, so that the code friends have written down still works. 0 makes a new one.</summary>
    public ulong Secret; /// <summary>Besides the host. Seven makes eight players, and more are refused.</summary>
    public int MostGuests = 7, Port = NetHost.DefaultPort; public IPAddress Bind = IPAddress.Any; public bool Listed = true, Neighbours = true; /// <summary>By UDP, by TCP or both, and whether only this port will do, because a tunnel or a router has been told about it.</summary>
    public Carry By = Carry.Udp; public bool Exact; /// <summary>Where friends come in from outside through a tunnel or a port forwarded by hand, a name or a number with its port. It goes into the code.</summary>
    public string Address;
    /// <summary>Nobody plays at this computer: a server. The first seat belongs to whoever has this key and stands empty until they come.</summary>
    public bool Empty; public byte[] Owner;
    /// <summary>Seconds a body waits for a player whose line has broken, and how many more when they were in a fight or the law was after them.</summary>
    public double Wait = 30, Danger = 120; public BadLine Line; public Action<string> Log;
}

/// <summary>
/// A world that friends can come into. Open it, call <see cref="Poll"/> once a frame, <see cref="AfterTick"/> after every tick and
/// <see cref="BeforePicture"/> before the picture is made, all on the thread that runs the world, and dispose of it before the world is left.
/// </summary>
public sealed class Party : IDisposable
{
    /// <summary>What we know of one guest, from the moment they knock until their body has left the world.</summary>
    sealed class Guest
    {
        public int Id; public string Key, Called; public byte[] Raw; public Seat Seat; public World.Teller Teller; public Snapshot Shot; public bool Sent, Playing, Byed, /* nothing more can be sent, and the word why is on its way */ Going; public double Since = Talks.Now, LostAt = -1, Credit = 1, Danger = -1; public string Why;
        // reports of their steps: the last taken in, when, and how old it is by the beat of the clock
        public uint Report, Told, HoldTill; public bool Placed; public Verdict Said; public int Beat, Least = int.MaxValue, LeastWas = int.MaxValue, Turned; public double Heard = -1; public readonly Spot[] Trail = new Spot[32]; public Spot Last; public int Nonsense; public double NonsenseAt; public readonly Measure Talk = new(20, 60), Chat = new(1, 6), Orders = new(120, 400);
        public bool Here => Id > 0; public int Body => Seat?.Body ?? -1;
    }
    /// <summary>Where a body is and what it is on.</summary>
    readonly record struct Spot(float X, float Y, float Dir, int In, int Level, int Riding, int Driving, bool Steers, float Nose);

    public World W { get; } readonly PartyOptions _o; readonly NetHost _net; readonly List<Guest> _guests = new(); readonly HashSet<string> _banned = new(); int _fx; double _second, _step; bool _gone; readonly List<Friend> _friends = new();
    public string Code => _net.Code; public ulong Secret => _net.Secret; public int Port => _net.Port; public DoorState Internet => _net.Internet; /// <summary>Where this computer can be reached, best first.</summary>
    public IReadOnlyList<Place> Places => _net.Places();
    /// <summary>Everybody who plays, the host first. Brought up to date once a second.</summary>
    public IReadOnlyList<Friend> Friends => _friends;
    /// <summary>Chat: who said what. Also raised for what is said here.</summary>
    public event Action<string, string> Said; /// <summary>A line for everybody: who came, who went.</summary>
    public event Action<string> Notice; /// <summary>What became of the door to the internet, in plain words.</summary>
    public event Action<string> Door;

    /// <summary>For tests: every report that comes in, in words.</summary>
    public Action<string> Trace;
    Party(World w, PartyOptions o)
    {
        W = w; _o = o; World.Rehearse(); if (o.Empty) w.Vacate(o.Owner is { Length: > 0 } k ? Talks.Mark(k) : "nobody yet"); _net = NetHost.Start(new HostOptions { Name = o.Name is { Length: > 0 } n ? n : o.Empty ? "A HowdySim server" : $"{w.Player.Name}'s world", Note = Dated(), Version = Talks.Version, Password = o.Password, Secret = o.Secret, MaxGuests = Math.Clamp(o.MostGuests, 1, 8), Port = o.Port, Bind = o.Bind, Listed = o.Listed, Neighbours = o.Neighbours, Line = o.Line, By = o.By, Exact = o.Exact || o.Address is { Length: > 0 }, Owner = o.Empty ? o.Owner : null }); if (o.Address is { Length: > 0 }) _net.UseAddress(o.Address); Count();
    }
    /// <summary>Opens a world to friends. Fails with a SocketException when the port that has to be had is taken, or when there is none free at all.</summary>
    public static Party Open(World w, PartyOptions o = null) => new(w, o ?? new());
    /// <summary>What to tell the player when Open failed.</summary>
    public static string Words(SocketException e, PartyOptions o) => (o.Exact || o.Address is { Length: > 0 }) && e.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied ? $"Port {o.Port} is taken by another program on this computer. Perhaps the game or its server is open twice. Close that one, or choose another port." : "This computer will not let anybody knock: " + e.Message;
    /// <summary>Works out ahead of time what opening and joining need, a second's work. Can be called at any time, and more than once.</summary>
    public static Task Prepare() => World.Rehearse();
    string Dated() => $"{Cal.Date(W.Day)}, {(W.NearestTown(W.Player.X, W.Player.Y, out _) ?? W.Towns[0]).Name}";
    void Log(string s) => _o.Log?.Invoke(s);

    // ------------------------------------------------------------------ who is here

    /// <summary>Whether anybody besides the host has a body in the world or is on the way in. While they do, there is no pause and no hurry.</summary>
    public bool Company { get { foreach (var g in _guests) if (g.Here || g.Seat is { Left: false }) return true; return false; } }
    /// <summary>Whether anybody plays at all. A server lets its world stand still until somebody does.</summary>
    public bool Anybody { get { foreach (var s in W.Seats) if (!s.Left) return true; return false; } }
    /// <summary>Everybody who is in the world sleeps, stays at an inn or sits in jail, so time may run. Never true for an empty world.</summary>
    public bool Hushed { get { var n = 0; foreach (var s in W.Seats) if (!s.Left) { if (!W.Idles(s)) return false; n++; } return n > 0; } }
    /// <summary>Whom the others are waiting for when they sleep and time does not run.</summary>
    public string Awake { get { var l = new List<string>(); foreach (var s in W.Seats) if (!s.Left && !W.Idles(s)) l.Add(W.P(s.Body).First); return string.Join(" and ", l); } }
    string NameOf(Guest g) => W.P(g.Body) is { } p ? p.Name : g.Called;

    void Count()
    {
        _friends.Clear(); var host = W.Seats[0]; if (!host.Left && !_guests.Exists(g => g.Seat == host)) _friends.Add(Of(host, null)); foreach (var g in _guests) if (g.Seat != null) _friends.Add(Of(g.Seat, g)); else if (g.Here) _friends.Add(new() { Name = g.Called, Place = "at the door", Coming = true });
    }
    Friend Of(Seat s, Guest g) { var p = W.P(s.Body); return new() { Name = p?.Name ?? g?.Called ?? "", Place = p == null ? "" : g is { Playing: false, Here: true } ? "coming in" : p.Dead ? "dead" : s.TrainStop >= 0 ? "on the train" : W.Where(p), Body = s.Body, You = g == null, Host = g == null, Coming = g is { Here: true, Playing: false }, Lost = g is { Here: false }, Idle = W.Idles(s), Ms = g is { Here: true } ? (int)(Line(g)?.Ms ?? 0) : 0 }; }
    LineState Line(Guest g) { foreach (var i in _net.Guests) if (i.Id == g.Id) return i.Line; return null; } /// <summary>How the line of the player with this body is doing, or null.</summary>
    public LineState LineOf(int body) => _guests.Find(g => g.Here && g.Body == body) is { } g ? Line(g) : null;
    /// <summary>For tests and curious people: what the last telling took in milliseconds and bytes for this player.</summary>
    public World.Teller TellerOf(int body) => _guests.Find(g => g.Playing && g.Body == body)?.Teller;

    // ------------------------------------------------------------------ talk

    /// <summary>What the host says to everybody.</summary>
    public void Say(string line) { line = Talks.Clean(line, Talks.MostChat); if (line == "") return; Spread(W.Seats[0].Left ? "The server" : W.P(W.Seats[0].Body).Name, line); }
    void Spread(string who, string line) { Said?.Invoke(who, line); Send(Talks.Say((byte)Talks.From.Chat, q => { q.Text(who); q.Text(line); })); }
    /// <summary>A line everybody gets.</summary>
    public void Announce(string line) { Log(line); Notice?.Invoke(line); Send(Talks.Say((byte)Talks.From.Notice, q => q.Text(line))); }
    void Send(byte[] b) { foreach (var g in _guests) if (g.Here) _net.Send(g.Id, Talks.Word, b); }

    /// <summary>Asks the router to let friends in from the internet. Only ever call it when the player has clicked for it.</summary>
    public void OpenToInternet() => _net.OpenToInternet(); public void CloseToInternet() => _net.CloseToInternet(); public Carry By => _o.By;
    /// <summary>Puts the address of a tunnel into the code, or takes it out again. Returns what is wrong with it, or null. Whether the name was found comes by <see cref="Door"/>.</summary>
    public string UseAddress(string typed) => _net.UseAddress(typed); public string Trouble => _net.Trouble; public IPEndPoint Outside => _net.Outside;

    /// <summary>Sends a player away. They do not get in again while this game is open.</summary>
    public void Kick(int body, string why = "") { if (_guests.Find(g => g.Body == body && g.Seat != null) is not { } g) return; _banned.Add(g.Key); Out(g, why); }
    void Out(Guest g, string why)
    {
        why = Talks.Clean(why, 120); var name = NameOf(g); if (g.Here) _net.Kick(g.Id, why); g.Id = 0; g.Playing = false; Leave(g); _guests.Remove(g); Announce($"{name} was sent away{(why == "" ? "." : ": " + why)}"); Count();
    }
    /// <summary>Their body steps out of the world, with everything it has.</summary>
    void Leave(Guest g) { if (g.Seat is { Left: false } s) { s.Ctl = new(); W.RemoveSeat(s); } }

    // ------------------------------------------------------------------ once a frame

    /// <summary>Takes in whatever has come from the others. Not while a save is being copied, for it carries out their commands.</summary>
    public void Poll()
    {
        if (_gone) return; while (_net.Poll(out var e))
        {
            if (e.Kind == NetKind.Joined) { Knock(e); continue; } if (e.Kind == NetKind.Internet) { Door?.Invoke(e.Text); continue; } var g = _guests.Find(x => x.Id == e.Guest); if (g == null) continue;
            switch (e.Kind)
            {
                case NetKind.Left: Lost(g, e.Why); break;
                case NetKind.Newest: if (g.Playing) Steps(g, e.Data); break;
                case NetKind.Message: if (e.Channel == Talks.Commands) Order(g, e.Data); else if (e.Channel == Talks.Word) Hear(g, e.Data); else Nonsense(g, "a channel nobody uses"); break;
                case NetKind.Big: Nonsense(g, "something big"); break;
            }
        }
    }

    void Knock(NetEvent e)
    {
        GuestInfo info = null; foreach (var i in _net.Guests) if (i.Id == e.Guest) info = i; if (info == null) return; if (info.Key.Length < 8) { _net.Kick(e.Guest, "Your game has sent no key to know you by."); return; } var key = Talks.Mark(info.Key); if (_banned.Contains(key)) { _net.Kick(e.Guest, "The host does not want you back in this game."); return; }
        var g = _guests.Find(x => x.Key == key); if (g == null) { if (_guests.Count >= Math.Clamp(_o.MostGuests, 1, 8)) { _net.Kick(e.Guest, "The game is full."); return; } _guests.Add(g = new() { Key = key }); g.Seat = W.Seats.FirstOrDefault(s => s.Key == key); }
        g.Id = e.Guest; g.Called = Talks.Clean(e.Text, 40); g.Since = Talks.Now; g.Playing = g.Sent = g.Byed = g.Going = false; g.Teller = null; g.Shot = null; Log($"{(g.Seat == null ? g.Called : NameOf(g))} knocks");
        _net.Send(g.Id, Talks.Word, Talks.Say((byte)Talks.From.Welcome, q => { q.Byte(g.Seat == null ? (byte)0 : (byte)1); q.Int(W.Seed); q.Num((ulong)W.Size); q.Byte(W.Elder ? (byte)1 : (byte)0); q.Text(g.Seat == null ? "" : NameOf(g)); })); if (g.Seat != null) Begin(g); Count();
    }

    /// <summary>Begins to describe the world for them. Their body comes in once they have opened it.</summary>
    void Begin(Guest g) { g.Teller = new World.Teller(W, g.Seat.Body); g.Shot = new Snapshot(g.Teller); g.Sent = false; g.Since = Talks.Now; }

    void Lost(Guest g, Why why)
    {
        var was = g.Playing; g.Id = 0; g.Playing = false; g.Teller = null; g.Shot = null; g.LostAt = Talks.Now; g.Danger = -1; g.Byed = why is Why.Left; if (g.Seat != null) { g.Seat.Ctl = new(); if (g.Seat.Left) _guests.Remove(g); } else _guests.Remove(g);
        Log($"{(g.Seat == null ? g.Called : NameOf(g))}: {why}"); if (was && !g.Byed && why != Why.Replaced) Announce($"The line to {NameOf(g)} is broken."); Count();
    }

    /// <summary>Something that no honest game would send. A few of those, and the line is cut.</summary>
    void Nonsense(Guest g, string what) { var now = Talks.Now; if (now - g.NonsenseAt > 60) g.Nonsense = 0; if (g.Nonsense++ == 0) g.NonsenseAt = now; if (g.Nonsense is 1 or 5 or 12) Log($"{g.Called} sends nonsense: {what}"); if (g.Nonsense >= 12) Cut(g, "Your game sends things that make no sense."); }
    void Cut(Guest g, string why) { if (!g.Here) return; Log($"{g.Called} is let go: {why}"); _net.Kick(g.Id, why); Lost(g, Why.Kicked); }

    void Order(Guest g, byte[] b)
    {
        if (!g.Playing) return; if (!g.Orders.Take()) { Cut(g, "Your game sends too much at once."); return; } var s = g.Seat; var was = SpotOf(s); byte[] a; try { a = W.Obey(s.Body, b); } catch (Exception x) when (x is not OutOfMemoryException) { Log($"a command of {g.Called} went wrong: {x}"); a = null; } if (a == null) Nonsense(g, $"a command ({W.By.LastNonsense})"); else _net.Send(g.Id, Talks.Answers, a);
        if (Moved(was, SpotOf(s), 0.05f)) Hold(g); g.Last = SpotOf(s);
    }

    void Hear(Guest g, byte[] b)
    {
        if (!g.Talk.Take()) { Cut(g, "Your game sends too much at once."); return; } try
        {
            var e = new Eye(b, 1 << 20); switch ((Talks.To)e.Byte())
            {
                case Talks.To.Name: { if (g.Seat != null) break; var first = Talks.Called(e.Text(), "Cole"); var last = Talks.Called(e.Text(), "Harlan"); var lady = e.Byte() != 0; var s = g.Seat = W.AddSeat(g.Key, first, last, lady); W.Meet(s); W.RemoveSeat(s); Begin(g); break; }
                case Talks.To.Opened: if (g.Shot != null || g.Teller == null || g.Playing || !g.Sent) break; Enter(g); break;
                case Talks.To.Mend: if (g.Playing) g.Teller.Hear(e.Raw(e.Left)); break;
                case Talks.To.Chat: { var line = Talks.Clean(e.Text(), Talks.MostChat); if (line == "" || !g.Playing) break; if (g.Chat.Take()) Spread(NameOf(g), line); else _net.Send(g.Id, Talks.Word, Talks.Say((byte)Talks.From.Notice, q => q.Text("Not so fast. Nobody can read that."))); break; }
                case Talks.To.Look: { var id = (int)e.Int(); if (g.Playing) g.Teller.Look = id >= 0 && id < W.People.Count ? id : -1; break; }
                default: Nonsense(g, "a word nobody knows"); break;
            }
        }
        catch (Garbled) { Nonsense(g, "a message cut short"); }
    }

    void Enter(Guest g)
    {
        var away = g.Seat.Left; if (away) W.AddSeat(g.Key, "", "", false); g.Seat.Live = false; g.Seat.Ctl = new(); g.Seat.Toasts.Clear(); g.Playing = true; g.LostAt = -1; g.Credit = 1; g.Report = g.Told = g.HoldTill = 0; g.Placed = false; g.Said = default; g.Heard = Talks.Now; g.Least = g.LeastWas = int.MaxValue; g.Last = SpotOf(g.Seat); Array.Fill(g.Trail, g.Last); g.Beat = 0; Announce(away ? $"{NameOf(g)} has come in." : $"{NameOf(g)} is back."); Count();
    }

    // ------------------------------------------------------------------ their steps

    Spot SpotOf(Seat s) { var p = W.P(s.Body); return p == null ? default : new(p.X, p.Y, p.Dir, p.In, p.Level, p.Riding, p.Driving, W.Steers(s), W.An(p.Riding) is { } a ? a.Dir : (uint)p.Driving < (uint)W.Vehicles.Count ? W.Vehicles[p.Driving].Dir : 0); }
    static bool Moved(in Spot a, in Spot b, float most) => a.In != b.In && most < 1 || a.Level != b.Level && most < 1 || a.Riding != b.Riding || a.Driving != b.Driving || a.Steers != b.Steers || MathF.Abs(a.X - b.X) + MathF.Abs(a.Y - b.Y) > most;
    void Stand(Seat s, in Spot q) { var p = W.P(s.Body); (p.X, p.Y, p.Dir, p.In, p.Level) = (q.X, q.Y, q.Dir, q.In, q.Level); if (W.An(p.Riding) is { } a) (a.X, a.Y, a.Dir) = (q.X, q.Y, q.Nose); else if ((uint)p.Driving < (uint)W.Vehicles.Count) { var v = W.Vehicles[p.Driving]; (v.X, v.Y, v.Dir) = (q.X, q.Y, q.Nose); } }
    /// <summary>We have put their body somewhere ourselves. They are told so with the next news, and until they have heard of it what they say about their place is out of date.</summary>
    static void Hold(Guest g) { g.Placed = true; g.HoldTill = g.Told + 1; g.Least = g.LeastWas = int.MaxValue; }

    /// <summary>Takes in a report of what hands and feet are doing. It carries the one before it too, for a click must not be lost with a packet.</summary>
    void Steps(Guest g, byte[] b)
    {
        if (b.Length < 10) { Nonsense(g, "a report cut short"); return; } var seq = BinaryPrimitives.ReadUInt32LittleEndian(b); var heard = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(4)); int n = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(8)); if (10 + n > b.Length || b.Length > 700 || heard > g.Told) { Nonsense(g, "a report that cannot be"); return; } if (seq <= g.Report) return;
        if (seq == g.Report + 2 && 10 + n < b.Length) Step(g, seq - 1, heard, b.AsSpan(10 + n)); Step(g, seq, heard, b.AsSpan(10, n));
    }
    void Step(Guest g, uint seq, uint heard, ReadOnlySpan<byte> r)
    {
        // how many beats old it is, against the quickest that have come lately. An old one is held against where the body was then, and only the difference counts now
        var s = g.Seat; var was = SpotOf(s); var off = g.Beat - (int)seq; if (g.Beat - g.Turned > 40) { g.LeastWas = g.Least; g.Least = int.MaxValue; g.Turned = g.Beat; } g.Least = Math.Min(g.Least, off); var old = Math.Clamp(off - Math.Min(g.Least, g.LeastWas), 0, 12); var then = g.Trail[(g.Beat - old) & 31];
        if (old > 0 && (then.In != was.In || then.Level != was.Level || then.Riding != was.Riding || then.Driving != was.Driving || !then.Steers)) old = 0; if (old > 0) Stand(s, then); var stale = heard < g.HoldTill || !was.Steers;
        Trace?.Invoke($"   report {seq} heard {heard} hold {g.HoldTill} beat {g.Beat} old {old} stale {stale} was {was.X:0.00},{was.Y:0.00} in {was.In} then {then.X:0.00},{then.Y:0.00}");
        bool ok; try { ok = W.Reported(s.Body, r); } catch (Exception x) when (x is not OutOfMemoryException) { Log($"a report of {g.Called} went wrong: {x}"); ok = false; } if (!ok) { Stand(s, was); Nonsense(g, $"a report ({W.By.LastNonsense})"); return; }
        g.Report = seq; g.Heard = Talks.Now; if (stale) { Stand(s, was); return; } var now = SpotOf(s); g.Said = new(seq, true, false, now.X, now.Y, now.In, now.Level); if (old > 0 && now.In == then.In && now.Level == then.Level) { Stand(s, was); W.Nudge(s, new(now.X - then.X, now.Y - then.Y), Mx.AngleDiff(then.Dir, now.Dir), Mx.AngleDiff(then.Nose, now.Nose)); now = SpotOf(s); }
        // what has been put right once must not be put right again by the next report, which was on its way before
        g.Last = now; if (now.In == was.In && now.Level == was.Level) { float dx = now.X - was.X, dy = now.Y - was.Y, dd = Mx.AngleDiff(was.Dir, now.Dir), dn = Mx.AngleDiff(was.Nose, now.Nose); for (var i = 0; i < g.Trail.Length; i++) { ref var q = ref g.Trail[i]; q = q with { X = q.X + dx, Y = q.Y + dy, Dir = q.Dir + dd, Nose = q.Nose + dn }; } }
    }

    // ------------------------------------------------------------------ after every tick

    /// <summary>Tells everybody what has changed. After every tick, or after a longer stride of time.</summary>
    public void AfterTick()
    {
        if (_gone) return; var now = Talks.Now; var since = _step == 0 ? 0.1 : Math.Clamp(now - _step, 0, 0.6); _step = now; var from = Math.Min(_fx, W.Fx.Count); _fx = W.Fx.Count; 
        for (var i = 0; i < _guests.Count; i++)
        {
            var g = _guests[i]; if (g.Seat is not { } s) continue; if (!g.Playing || g.Going) { s.Toasts.Clear(); continue; }
            g.Beat++; if (now - g.Heard > 0.7) s.Ctl = new(); var at = SpotOf(s); if (Moved(g.Last, at, 3)) Hold(g); g.Last = at; g.Trail[g.Beat & 31] = at; foreach (var t in s.Toasts) g.Teller.Toast(t); s.Toasts.Clear(); g.Teller.Overhear(from);
            // ten times a second at the most, however fast time runs
            g.Credit = Math.Min(4, g.Credit + since * 10); if (g.Credit < 0.35) continue; g.Credit -= 1; var news = g.Teller.Tell(); var b = (g.Said with { Placed = g.Placed }).Before(news); g.Placed = false; g.Said = default; g.Told++; if (_net.Send(g.Id, Talks.News, b)) continue;
            // either too much is waiting for them, or they have said goodbye since we last looked. Hanging up does nothing in the second case, and Left comes in both and says which it was.
            g.Going = true; _net.Kick(g.Id, "The line is too slow for the news of the world.");
        }
        Describe(2); if (now < _second) return; _second = now + 1; Second(now);
    }

    /// <summary>Tells the first of those who wait a little more of the world, so many milliseconds' worth.</summary>
    void Describe(double ms)
    {
        foreach (var g in _guests) if (g.Shot is { } shot) { if (shot.Step(ms)) { g.Shot = null; g.Sent = true; _net.SendBig(g.Id, Talks.World, shot.Bytes); Log($"{g.Called}: {shot.Bytes.Length >> 10} KB of world, told in {shot.Total:0} ms, at most {shot.Worst:0.0} at once"); } return; }
    }

    /// <summary>Once a picture, after the ticks and before the picture empties the list of sights and sounds. On a server right after <see cref="AfterTick"/>, and then W.Fx has to be cleared.</summary>
    public void BeforePicture() { if (_gone) return; var from = Math.Min(_fx, W.Fx.Count); if (from < W.Fx.Count) foreach (var g in _guests) if (g.Playing) g.Teller.Overhear(from); if (_fx == 0) Describe(1.5); _fx = 0; /* a world that stands still has no ticks, but somebody may be at the door all the same */ var now = Talks.Now; if (now > _second + 0.5) { _second = now + 1; Second(now); } }

    void Second(double now)
    {
        for (var i = _guests.Count - 1; i >= 0; i--)
        {
            var g = _guests[i]; if (g.Here) { if (!g.Playing && now - g.Since > (g.Seat == null ? 900 : 240)) Cut(g, "It took too long."); continue; } if (g.Seat == null || g.Seat.Left) { _guests.RemoveAt(i); continue; }
            var gone = now - g.LostAt; var wait = g.Byed ? 0 : _o.Wait; if (gone < wait) continue; if (gone < wait + _o.Danger && W.Hunted(g.Seat)) { if (g.Danger < 0) { g.Danger = now; Announce($"{NameOf(g)} is gone, but there is somebody after them, so their body stays a while."); } continue; } var name = NameOf(g); Leave(g); _guests.RemoveAt(i); Announce($"{name} has left.");
        }
        Count(); _net.Note = Dated(); foreach (var g in _guests) if (g.Playing) _net.Send(g.Id, Talks.Word, Talks.Say((byte)Talks.From.Roster, q => { q.Num((ulong)_friends.Count); foreach (var f in _friends) { q.Num((ulong)(f.Body + 1)); q.Text(f.Name); q.Text(f.Place); q.Num((ulong)Math.Max(0, f.Ms)); q.Byte((byte)((f.Host ? 1 : 0) | (f.Coming ? 2 : 0) | (f.Lost ? 4 : 0) | (f.Idle ? 8 : 0))); } }));
    }

    /// <summary>Closes the game for everybody. Their people step out of the world, so that it can be played on alone or saved.</summary>
    public void Dispose() { if (_gone) return; _gone = true; _net.Dispose(); foreach (var g in _guests) Leave(g); _guests.Clear(); }
}
