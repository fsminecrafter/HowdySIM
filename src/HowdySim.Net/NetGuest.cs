using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace HowdySim.Net;

public sealed class GuestOptions
{
    /// <summary>What the host sees us as.</summary>
    public string Name = ""; public string Version = "", Password;
    /// <summary>Up to 32 random bytes that the game makes once and keeps in its settings. A player who lost the connection takes over their old seat with it at once, instead of waiting until the host has given them up. Only the host sees it.</summary>
    public byte[] Key = [];
    /// <summary>Both tries UDP first, and TCP as well when nobody has answered after a moment. Nobody has to know how the host is to be reached.</summary>
    public Carry By = Carry.Both; public IPAddress Bind = IPAddress.Any; /// <summary>Seconds to go on knocking.</summary>
    public double Patience = 10; public double Timeout = 10; public NetLimits FromHost = new(); public BadLine Line;
}

public enum GuestState { Knocking, In, Out }

/// <summary>Our side of somebody else's game. Joining goes on by itself; Poll gives Joined, or Left with the reason.</summary>
public sealed class NetGuest : NetPeer
{
    enum Step { Knock, Answered, Joining, Failed }
    sealed class Road { public Ep At; public SocketAddress To; public Step Step; public byte[] Random = RandomNumberGenerator.GetBytes(16), Cookie, Salt, Public, Letter; public int Flags; public double Again, Wait = 0.25, Since, DialAt; public bool Dialled; public Keys.Bond Bond; public Why Why = Why.NoAnswer; public string Text = ""; }
    readonly GuestOptions _o; readonly string _where, _version; readonly List<Road> _roads = []; readonly ECDiffieHellman _key = Keys.New(); ulong? _secret; bool _known; double _until; volatile Link _link; volatile GuestState _state; volatile NetLimits _toHost = new(); int _id;
    public GuestState State => _state; /// <summary>Our number in this game, as the host counts.</summary>
    public int Id => _id; public string HostName { get; private set; } = ""; public Why Why { get; private set; } public string Text { get; private set; } = "";
    public LineState Line => _link?.State ?? LineState.None; public double Quiet => _link is { } l ? Math.Max(0, Now - l.Heard) : 0; public IPEndPoint Address => _link?.At.Point; public bool ByTcp => _link?.At.Tcp == true;

    NetGuest(string where, GuestOptions o, Socket s) : base(s, o.Line, "howdy guest") { _o = o; _where = where; _version = Texts.Clean(o.Version, Keys.VersionMax); Timeout = o.Timeout; }

    /// <summary>Joins by whatever the player typed: a join code, or an address or name with or without a port. Bad input is no exception, it comes back as Left with BadAddress.</summary>
    public static NetGuest Join(string where, GuestOptions o) { var g = new NetGuest(where?.Trim() ?? "", o, o.By == Carry.Tcp ? null : Bind(o.Bind, 0)); g.Go(); return g; }
    /// <summary>Joins a game from the list on the local network.</summary>
    public static NetGuest Join(LanGame game, GuestOptions o) => Join(game.At.ToString(), o);

    public bool Send(int channel, ReadOnlySpan<byte> d) { Check(channel, Channels); return Offer(_link, Do.Message, channel, d.ToArray(), d.Length, _toHost); }
    public bool SendNewest(int channel, ReadOnlySpan<byte> d) { Check(channel, NewestChannels); return Offer(_link, Do.Newest, channel, d.ToArray(), d.Length, _toHost); }
    public bool SendBig(int channel, byte[] d) { Check(channel, BigChannels); return Offer(_link, Do.Big, channel, d, d.Length, _toHost); }
    /// <summary>Says goodbye, or gives up knocking. No Left event follows, since the game knows.</summary>
    public void Leave() => Halt();

    // ------------------------------------------------------------------ the worker's side

    private protected override void Begin(double now)
    {
        _until = now + _o.Patience; var s = _where; var code = !s.Contains('.') && !s.Contains(':') && !s.Equals("localhost", StringComparison.OrdinalIgnoreCase); if (code) { var c = JoinCode.Read(s, out var wrong); if (c == null) { Finish(Why.BadAddress, wrong); return; } _secret = c.Secret; foreach (var e in c.At) Add(e); _known = true; return; }
        if (!Typed.Read(s, out s, out var port, out var no)) { Finish(Why.BadAddress, no); return; }
        // without a port, the host may be on any of the usual ones
        void All(IPAddress a) { if (port > 0) Add(new(a, port)); else for (var i = 0; i < NetHost.Ports; i++) Add(new(a, NetHost.DefaultPort + i)); _known = true; }
        if (IPAddress.TryParse(s, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork) { All(ip); return; }
        Task.Run(async () => { IPAddress[] l = []; try { l = await Dns.GetHostAddressesAsync(s, AddressFamily.InterNetwork).ConfigureAwait(false); } catch (Exception e) when (e is SocketException or ArgumentException) { } Tell(new(Do.Other, null, Act: () => { if (l.Length == 0) Finish(Why.BadAddress, $"There is no computer called \"{Texts.Clean(s, 60)}\"."); foreach (var a in l.Take(3)) All(a); })); });
    }
    void Add(IPEndPoint e)
    {
        void One(Ep at, double wait) { if (!_roads.Exists(w => w.At == at)) _roads.Add(new() { At = at, To = at.Tcp ? null : at.Wire, DialAt = Now + wait }); }
        if (_o.By != Carry.Tcp) One(Ep.Of(e), 0); if (_o.By != Carry.Udp) One(Ep.Of(e, true), _o.By == Carry.Both ? 0.7 : 0);
    }
    void Dial(Road w) { w.Dialled = true; var p = new Pipe(this, w.At); Pipes[w.At] = p; if (Over) p.Close(); else _ = p.Dial(_o.Bind); }
    /// <summary>The TCP line stands: knock at once, or go on where the last one broke off.</summary>
    internal override void Reached(Pipe p) => Tell(new(Do.Other, null, Act: () => { if (_link is { } l) { if (l.At == p.At && l.Open) l.Greet(); } else if (_roads.Find(w => w.At == p.At) is { } w) w.Again = 0; }));

    void Finish(Why why, string text) { if (_state == GuestState.Out) return; Why = why; Text = text; _state = GuestState.Out; Say(new(NetKind.Left, 0, Why: why, Text: text)); if (_link == null) Done = true; }
    void Fail(Road w, Why why, string text, double now) { w.Step = Step.Failed; w.Why = why; w.Text = text; if (why != Why.NoAnswer) _until = Math.Min(_until, now + 1.5); } // somebody did answer, so the other addresses only get a moment more

    private protected override void Handle(in Cmd c, double now)
    {
        switch (c.What)
        {
            case Do.Message: c.To.Write(c.Channel, c.Data, c.Len); break;
            case Do.Newest: c.To.WriteNewest(c.Channel, c.Data, c.Len); break;
            case Do.Big: c.To.Write(Channels + c.Channel, c.Data, c.Len); break;
            case Do.Drop: c.To.Close((Why)c.Channel, c.Text ?? "", now); break;
            case Do.Stop: if (_state != GuestState.Out) { _state = GuestState.Out; Why = Why.Left; } if (_link == null) Done = true; else _link.Close(Why.Left, "", now); break;
        }
    }

    private protected override double Turn(double now)
    {
        if (_link is { } l) { var t = l.Tick(now); if (l.Dead) Done = true; return t; } if (Done) return now;
        foreach (var w in _roads) if (w.Step == Step.Joining && now - w.Since > 4) Fail(w, Why.NoAnswer, "", now); if (!_roads.Exists(w => w.Step == Step.Joining) && _roads.Find(w => w.Step == Step.Answered) is { } a) Knock(a, now); // one at a time, or the host would count us twice
        var next = now + 0.25; foreach (var w in _roads)
        {
            if (w.At.Tcp && w.Step == Step.Knock) { if (!w.Dialled) { if (now < w.DialAt || _roads.Exists(q => q.Step is Step.Answered or Step.Joining)) { next = Math.Min(next, Math.Max(w.DialAt, now + 0.02)); continue; } Dial(w); } if (!Pipes.TryGetValue(w.At, out var line) || !line.Up) continue; } // it knocks as soon as the line stands
            if (w.Step is Step.Knock or Step.Joining && now >= w.Again)
            {
                if (w.Step == Step.Joining) { Raw(w.Letter, w.At, w.To); w.Again = now + 0.4; } else { Sealed.AsSpan(0, Keys.HelloSize).Clear(); var o = Keys.Start(Sealed, Keys.Hello); o.Put(w.Random); Raw(Sealed.AsSpan(0, Keys.HelloSize), w.At, w.To); w.Again = now + w.Wait; w.Wait = Math.Min(1, w.Wait * 1.5); }
            }
            next = Math.Min(next, w.Step is Step.Knock or Step.Joining ? w.Again : next);
        }
        if (_known && (now > _until && !_roads.Exists(w => w.Step == Step.Joining) || _roads.TrueForAll(w => w.Step == Step.Failed)) || now > _until + 5) { var w = _roads.Find(w => w.Step == Step.Failed && w.Why != Why.NoAnswer); Finish(w?.Why ?? Why.NoAnswer, w?.Text ?? ""); } return next;
    }

    /// <summary>Answers the challenge with what we have: the code's secret, the password, or nothing where nothing is needed.</summary>
    void Knock(Road w, double now)
    {
        var word = !string.IsNullOrEmpty(_o.Password); int mode; if (_secret != null) mode = Keys.ModeCode; else if ((w.Flags & 1) != 0) { if (!word) { Fail(w, Why.NeedsPassword, "", now); return; } mode = Keys.ModePassword; } else if ((w.Flags & 2) != 0) mode = Keys.ModeOpen; else { Fail(w, Why.NeedsCode, "", now); return; }
        var secret = mode == Keys.ModeCode ? Keys.OfCode(_secret.Value, w.Salt) : mode == Keys.ModePassword ? Keys.OfPassword(_o.Password, w.Salt) : null; var mine = Keys.Public(_key); w.Bond = Keys.Bond.Make(_key, w.Public, secret, w.Random, w.Salt, w.Cookie, w.Public, mine, mode, _version); if (w.Bond == null) { Fail(w, Why.Broken, "", now); return; }
        var b = new byte[Link.Mtu]; var o = Keys.Start(b, Keys.Join); o.Put(w.Random); o.Put(w.Cookie); o.U8(mode); o.Put(mine); o.Put(w.Bond.GuestProof()); o.Text(_version, Keys.VersionMax); var name = new byte[120]; var n = new Out(name); n.Text(_o.Name, Keys.NameMax); var key = (_o.Key ?? []).AsSpan(0, Math.Min(Keys.KeyMax, _o.Key?.Length ?? 0)); n.U8(key.Length); n.Put(key);
        using (var a = w.Bond.Name()) { var into = o.Take(n.N); a.Encrypt(new byte[12], name.AsSpan(0, n.N), into, o.Take(16)); } w.Letter = b[..o.N]; w.Step = Step.Joining; w.Since = Now; w.Again = 0;
    }

    private protected override void Packet(Ep from, ReadOnlySpan<byte> p, double now)
    {
        if (p[0] == Keys.Data) { if (_link is { } l && p.Length > Link.Head && BinaryPrimitives.ReadUInt32LittleEndian(p[1..]) == l.Conn) l.Receive(from, p, now); return; }
        if (_link != null || Done || p.Length < Keys.Opening + 16 || !p[..4].SequenceEqual(Keys.Magic)) return; var r = new In(p[Keys.Opening..]); var random = r.Take(16); Road w = null; foreach (var q in _roads) if (q.At == from && random.SequenceEqual(q.Random)) w = q; if (w == null) return;
        if (p[5] == Keys.Refuse) { var why = (Why)r.U8(); var text = r.Text(Keys.VersionMax); if (!r.Bad && w.Step is Step.Knock or Step.Joining && why is >= Why.Full and <= Why.TooManyTries) Fail(w, why, text, now); return; }
        if (p[4] != Keys.Proto) return; if (p[5] == Keys.Challenge && w.Step == Step.Knock)
        {
            var cookie = r.Take(16); var salt = r.Take(16); var pub = r.Take(64); int flags = r.U8(); var version = r.Text(Keys.VersionMax); var name = r.Text(Keys.NameMax); if (r.Bad) return; if (version != _version) { Fail(w, Why.WrongVersion, version, now); return; }
            w.Cookie = cookie.ToArray(); w.Salt = salt.ToArray(); w.Public = pub.ToArray(); w.Flags = flags; w.Step = Step.Answered; HostName = name;
        }
        else if (p[5] == Keys.Welcome && w.Step == Step.Joining)
        {
            var fresh = r.Take(16); var conn = r.U32(); var proof = r.Take(32); if (r.Bad || r.Left is < 16 or > 200 || !CryptographicOperations.FixedTimeEquals(proof, w.Bond.HostProof([.. fresh, .. BitConverter.GetBytes(conn)]))) return; var body = r.Take(r.Left); var plain = new byte[body.Length - 16];
            using (var a = w.Bond.Body(fresh)) try { a.Decrypt(new byte[12], body[..^16], body[^16..], plain); } catch (CryptographicException) { return; }
            var b = new In(plain); _id = (int)b.U32(); _toHost = new() { Message = (int)b.U32(), Big = (int)b.U32() }; HostName = b.Text(Keys.NameMax); if (b.Bad) return; var n = new Link(this, false, conn, 0, from, w.Bond.ToHost(fresh), w.Bond.ToGuest(fresh), _o.FromHost, now); n.Greet(); foreach (var q in Pipes.Values) if (q.At != from) q.Close(); _state = GuestState.In; _link = n; Say(new(NetKind.Joined, _id, Text: HostName));
        }
    }
    internal void Blurt(byte[] d) => Tell(new(Do.Other, null, Act: () => { if (_link is { Open: true } l) l.Blurt(d); }));
    internal override void Went(Link l) { if (l.Why != Why.Left || _state != GuestState.Out) Finish(l.Why, l.Text); }
    private protected override void Broke() => Finish(Why.Broken, "");
    private protected override void End() { _link?.Free(); _key.Dispose(); }
}
