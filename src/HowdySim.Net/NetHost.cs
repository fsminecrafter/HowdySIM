using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace HowdySim.Net;

public sealed class HostOptions
{
    /// <summary>Shown in the list of games on the local network. The note is for something like the date in the game.</summary>
    public string Name = "A game", Note = "";
    /// <summary>Only guests with the very same version get in.</summary>
    public string Version = "";
    /// <summary>With a password, everyone needs it or the join code. Without one, those on the same local network just walk in unless Neighbours is off, and everybody else needs the code.</summary>
    public string Password; public bool Neighbours = true;
    /// <summary>The secret in the join code. Give last time's (see NetHost.Secret) and friends can use the old code again, 0 makes a new one.</summary>
    public ulong Secret; public int MaxGuests = 8, Port = NetHost.DefaultPort;
    public IPAddress Bind = IPAddress.Any; public bool Listed = true;
    /// <summary>Seconds without a sign of life until a guest counts as lost.</summary>
    public double Timeout = 10; public NetLimits FromGuests = NetLimits.FromGuest; public BadLine Line;
}

/// <summary>A game that others can join. Start it, call Poll every frame, dispose it at the end.</summary>
public sealed class NetHost : NetPeer
{
    /// <summary>Tried first; if it is taken, the seven after it, and then any that is free.</summary>
    public const int DefaultPort = 41899, Ports = 8;
    public int Port { get; } public ulong Secret { get; } public string Name { get; } volatile string _note; public string Note { get => _note; set => _note = value ?? ""; }
    /// <summary>What a friend types to join. It changes when the door to the internet opens, so show it anew then.</summary>
    public string Code => _code; volatile string _code; public bool HasPassword => _o.Password != null;
    volatile GuestInfo[] _guests = []; public IReadOnlyList<GuestInfo> Guests => _guests; public DoorState Internet => _door; volatile DoorState _door = new(Door.Shut);
    readonly HostOptions _o; readonly string _version; readonly NetLimits _toGuests = new(); readonly ConcurrentDictionary<int, Link> _byGuest = new(); readonly Dictionary<uint, Link> _byConn = []; readonly Dictionary<UInt128, Link> _byRandom = []; readonly List<Link> _all = []; int _lastGuest; double _stopAt, _codeAt;
    readonly byte[] _salt = RandomNumberGenerator.GetBytes(16), _cookies = RandomNumberGenerator.GetBytes(32), _id = RandomNumberGenerator.GetBytes(8); readonly ECDiffieHellman _key = Keys.New(); readonly byte[] _public; byte[] _codeKey, _wordKey; readonly Lock _codeLock = new(); Router _router; Task _shutting = Task.CompletedTask; IPEndPoint _byHand;
    sealed class Tries { public int Wrong; public double At, Until; } readonly Dictionary<uint, Tries> _tries = []; Allowance _hellos = new(500, 500), _joins = new(60, 60), _probes = new(200, 200);

    NetHost(HostOptions o, Socket s) : base(s, o.Line, "howdy host")
    {
        _o = o; Port = ((IPEndPoint)s.LocalEndPoint).Port; Secret = o.Secret != 0 ? o.Secret & (1ul << JoinCode.SecretBits) - 1 : JoinCode.NewSecret(); Name = Texts.Clean(o.Name, Keys.NameMax); _note = o.Note ?? ""; _version = Texts.Clean(o.Version, Keys.VersionMax); if (o.Password == "") o.Password = null; Timeout = o.Timeout; _public = Keys.Public(_key); NewCode(); Go();
    }

    /// <summary>Starts to listen. The only thing that can go wrong is that no port at all is to be had, which is a SocketException.</summary>
    public static NetHost Start(HostOptions o)
    {
        for (var i = 0; i < Ports; i++) try { if (o.Port > 0 && o.Port + i < 65536) return new(o, Bind(o.Bind, o.Port + i)); } catch (SocketException e) when (e.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied) { }
        return new(o, Bind(o.Bind, 0));
    }

    // ------------------------------------------------------------------ the game's side

    Link To(int guest) => _byGuest.TryGetValue(guest, out var l) ? l : null;
    /// <summary>Sends a message that will not get lost and keeps its place in the channel (0 to 31). False when the guest is gone or it is larger than NetLimits.Message.</summary>
    public bool Send(int guest, int channel, ReadOnlySpan<byte> d) { Check(channel, Channels); return To(guest) is { } l && Offer(l, Do.Message, channel, d.ToArray(), d.Length, _toGuests); }
    public void SendAll(int channel, ReadOnlySpan<byte> d, int except = -1) { Check(channel, Channels); var b = d.ToArray(); foreach (var g in _guests) if (g.Id != except) Offer(g.Link, Do.Message, channel, b, b.Length, _toGuests); }
    /// <summary>Sends state that the next one on the same channel (0 to 63) replaces. Up to 64000 bytes, best under 1000, since one that needs several packets is late if any of them is lost.</summary>
    public bool SendNewest(int guest, int channel, ReadOnlySpan<byte> d) { Check(channel, NewestChannels); return To(guest) is { } l && Offer(l, Do.Newest, channel, d.ToArray(), d.Length, _toGuests); }
    public void SendNewestAll(int channel, ReadOnlySpan<byte> d, int except = -1) { Check(channel, NewestChannels); var b = d.ToArray(); foreach (var g in _guests) if (g.Id != except) Offer(g.Link, Do.Newest, channel, b, b.Length, _toGuests); }
    /// <summary>Sends something large (channel 0 to 3) behind everything else. The array is not copied, so leave it alone afterwards.</summary>
    public bool SendBig(int guest, int channel, byte[] d) { Check(channel, BigChannels); return To(guest) is { } l && Offer(l, Do.Big, channel, d, d.Length, _toGuests); }
    public void Kick(int guest, string text = "") { if (To(guest) is { } l) Tell(new(Do.Drop, l, (int)Why.Kicked, Text: text)); }
    /// <summary>Closes the game for everybody, without waiting.</summary>
    public void Stop() => Halt();
    public override void Dispose() { base.Dispose(); Task.WaitAll([_router?.Close() ?? Task.CompletedTask, _shutting], 2500); }

    // ------------------------------------------------------------------ the way in from the internet

    /// <summary>Asks the router to let friends in from the internet. Only ever happens when this is called. The answer comes as an Internet event and stands in Internet, and after a no it can be asked again; the port is given back when the game ends.</summary>
    public void OpenToInternet(RouterOptions o = null)
    {
        lock (_codeLock) { if (Over || _router != null && _door.Door is Door.Trying or Door.Open) return; if (_router != null) _shutting = _router.Close(); var r = _router = new(o ?? new(), Port); r.Changed += s => { lock (_codeLock) if (_router != r) return; _door = s; NewCode(); Say(new(NetKind.Internet, 0, Text: Plain.Words(s.Door))); }; _door = new(Door.Trying); r.Start(_shutting); }
    }
    public void CloseToInternet() { Router r; lock (_codeLock) { r = _router; _router = null; } if (r == null) return; _door = new(Door.Shut); NewCode(); Say(new(NetKind.Internet, 0, Text: Plain.Words(Door.Shut))); _shutting = r.Close(); }
    /// <summary>For a player who has forwarded the port in the router by hand: puts this address into the join code. Null takes it out again.</summary>
    public void UsePublicAddress(IPEndPoint e) { _byHand = e; NewCode(); }
    /// <summary>Where this computer can be reached, best first, for showing beside the code.</summary>
    public IReadOnlyList<Place> Places()
    {
        var l = _o.Bind.Equals(IPAddress.Any) ? Net.Places.Mine() : [new Place(_o.Bind, IPAddress.IsLoopback(_o.Bind) ? PlaceKind.Here : PlaceKind.Lan, "")]; if ((_byHand ?? _door.Public) is { } p) l.Add(new(p.Address, PlaceKind.Internet, "")); return l;
    }
    void NewCode()
    {
        lock (_codeLock)
        {
            var l = new List<IPEndPoint>(); var all = Places(); void Add(PlaceKind k) { if (l.Count < 4 && all.FirstOrDefault(p => p.Kind == k) is { } p) l.Add(new(p.Address, Port)); }
            foreach (var k in (PlaceKind[])[PlaceKind.Lan, PlaceKind.Vpn, PlaceKind.Here]) Add(k); if ((_byHand ?? _door.Public) is { } e) { if (l.Count == 0 && e.Port != Port) Add(PlaceKind.Other); l.Add(e); } else Add(PlaceKind.Internet); if (l.Count == 0) Add(PlaceKind.Other); if (l.Count == 0) l.Add(new(IPAddress.Loopback, Port)); _code = JoinCode.Make(l, Secret);
        }
    }

    // ------------------------------------------------------------------ the worker's side

    private protected override void Begin(double now) { _codeKey = Keys.OfCode(Secret, _salt); if (_o.Password != null) _wordKey = Keys.OfPassword(_o.Password, _salt); _codeAt = now + 30; }

    private protected override void Handle(in Cmd c, double now)
    {
        switch (c.What)
        {
            case Do.Message: c.To.Write(c.Channel, c.Data, c.Len); break;
            case Do.Newest: c.To.WriteNewest(c.Channel, c.Data, c.Len); break;
            case Do.Big: c.To.Write(Channels + c.Channel, c.Data, c.Len); break;
            case Do.Drop: c.To.Close((Why)c.Channel, c.Text ?? "", now); break;
            case Do.Stop: if (_stopAt > 0) break; _stopAt = now + 0.3; foreach (var l in _all) if (l.Sure) l.Close(Why.HostClosed, "", now); else l.Dead = true; break;
        }
    }

    private protected override double Turn(double now)
    {
        var next = now + 1; for (var i = _all.Count - 1; i >= 0; i--) { var l = _all[i]; next = Math.Min(next, l.Tick(now)); if (!l.Dead) continue; _all.RemoveAt(i); _byConn.Remove(l.Conn); _byRandom.Remove(l.Random); _byGuest.TryRemove(l.Guest, out _); l.Free(); }
        if (_stopAt > 0) { if (_all.Count == 0 || now >= _stopAt) Done = true; return Math.Min(next, _stopAt); }
        if (now > _codeAt) { _codeAt = now + 30; Task.Run(NewCode); } return next; // the addresses can change, for instance when Tailscale is switched on
    }
    private protected override void End() { foreach (var l in _all) l.Free(); _all.Clear(); _guests = []; _byGuest.Clear(); _key.Dispose(); _ = _router?.Close(); }

    static bool Same(byte[] a, byte[] b) => a.Length > 0 && CryptographicOperations.FixedTimeEquals(a, b);
    internal override void Came(Link l)
    {
        // the same player again: the old seat is given up only now that they have spoken under the new keys, so an old knock played back moves nobody out
        foreach (var o in _all) if (o != l && o.Open && Same(o.Info.Key, l.Info.Key)) { if (o.Sure) o.Close(Why.Replaced, "", Now); else { o.Open = false; o.Dead = true; } }
        _byGuest[l.Guest] = l; _guests = [.. _guests, l.Info]; Say(new(NetKind.Joined, l.Guest, Text: l.Info.Name));
    }
    internal override void Went(Link l) { _byGuest.TryRemove(l.Guest, out _); if (!l.Sure) return; _guests = [.. _guests.Where(g => g.Id != l.Guest)]; Say(new(NetKind.Left, l.Guest, Why: l.Why, Text: l.Text)); }

    private protected override void Packet(Ep from, ReadOnlySpan<byte> p, double now)
    {
        if (p[0] == Keys.Data) { if (p.Length > Link.Head && _byConn.TryGetValue(BinaryPrimitives.ReadUInt32LittleEndian(p[1..]), out var l)) l.Receive(from, p, now); return; }
        if (_stopAt > 0 || p.Length < Keys.Opening || !p[..4].SequenceEqual(Keys.Magic)) return; var r = new In(p[Keys.Opening..]); switch (p[5])
        {
            case Keys.Hello: if (p.Length < Keys.HelloSize || !_hellos.Take(now)) break; if (p[4] != Keys.Proto) Refuse(from, r.Take(16), Why.WrongVersion, _version); else Challenge(from, r.Take(16), now); break;
            case Keys.Join: if (p[4] == Keys.Proto) Join(from, ref r, now); break;
            case Keys.Probe: if (_o.Listed && p[4] == Keys.Proto && p.Length >= Keys.ProbeSize && _probes.Take(now) && Net.Places.MayAsk(from.Ip)) Answer(from, r.Take(8)); break;
        }
    }

    int Flags(Ep from) => (_wordKey != null ? 1 : 0) | (_wordKey == null && _o.Neighbours && Net.Places.Near(from.Ip) ? 2 : 0);

    void Answer(Ep from, ReadOnlySpan<byte> nonce)
    {
        var w = Keys.Start(Sealed, Keys.Answer); w.Put(nonce); w.Put(_id); w.U8(Flags(from)); w.U8(_guests.Length + 1); w.U8(Math.Min(255, _o.MaxGuests + 1)); w.Text(Name, Keys.NameMax); w.Text(_note, Keys.NoteMax); w.Text(_version, Keys.VersionMax); Raw(Sealed.AsSpan(0, w.N), from.Wire);
    }

    /// <summary>Proves that they really are at that address before anything is remembered or worked out for them. The host needs no memory for it, so knocking a million times costs it nothing.</summary>
    void Cookie(Ep from, ReadOnlySpan<byte> random, long slot, Span<byte> to)
    {
        Span<byte> m = stackalloc byte[30], h = stackalloc byte[32]; BinaryPrimitives.WriteUInt32LittleEndian(m, from.Ip); BinaryPrimitives.WriteUInt16LittleEndian(m[4..], from.Port); random.CopyTo(m[6..]); BinaryPrimitives.WriteInt64LittleEndian(m[22..], slot); HMACSHA256.HashData(_cookies, m, h); h[..16].CopyTo(to);
    }

    void Challenge(Ep from, ReadOnlySpan<byte> random, double now)
    {
        var w = Keys.Start(Sealed, Keys.Challenge); w.Put(random); Cookie(from, random, (long)(now / 10), w.Take(16)); w.Put(_salt); w.Put(_public); w.U8(Flags(from)); w.Text(_version, Keys.VersionMax); w.Text(Name, Keys.NameMax); Raw(Sealed.AsSpan(0, w.N), from.Wire);
    }
    void Refuse(Ep from, ReadOnlySpan<byte> random, Why why, string text = "") { var w = Keys.Start(Sealed, Keys.Refuse); w.Put(random); w.U8((int)why); w.Text(text, Keys.VersionMax); Raw(Sealed.AsSpan(0, w.N), from.Wire); }

    void Join(Ep from, ref In r, double now)
    {
        var random = r.Take(16); var cookie = r.Take(16); int mode = r.U8(); var pub = r.Take(64); var proof = r.Take(32); var version = r.Text(Keys.VersionMax); if (r.Bad || r.Left is < 18 or > 18 + Keys.NameMax + Keys.KeyMax) return; var name = r.Take(r.Left);
        Span<byte> c = stackalloc byte[16]; var slot = (long)(now / 10); Cookie(from, random, slot, c); if (!CryptographicOperations.FixedTimeEquals(c, cookie)) { Cookie(from, random, slot - 1, c); if (!CryptographicOperations.FixedTimeEquals(c, cookie)) return; }
        var key = BinaryPrimitives.ReadUInt128LittleEndian(random); if (_byRandom.TryGetValue(key, out var old)) { if (!old.Sure && old.At == from) Raw(old.Welcome, from.Wire); return; } // our welcome got lost
        if (version != _version) { Refuse(from, random, Why.WrongVersion, _version); return; }
        var flags = Flags(from); if (mode > 2) return; if (mode == Keys.ModeOpen && (flags & 2) == 0 || mode == Keys.ModePassword && _wordKey == null) { Refuse(from, random, (flags & 1) != 0 ? Why.NeedsPassword : Why.NeedsCode); return; }
        if (_tries.TryGetValue(from.Ip, out var t)) { if (now < t.Until) { Refuse(from, random, Why.TooManyTries); return; } if (now - t.At > 60) t.Wrong = 0; } if (!_joins.Take(now)) return;
        var bond = Keys.Bond.Make(_key, pub, mode == Keys.ModeCode ? _codeKey : mode == Keys.ModePassword ? _wordKey : null, random, _salt, cookie, _public, pub, mode, version); if (bond == null) return;
        if (!CryptographicOperations.FixedTimeEquals(proof, bond.GuestProof()))
        {
            if (t == null) { if (_tries.Count >= 1024) foreach (var k in _tries.Where(q => now - q.Value.At > 60 && now > q.Value.Until).Select(q => q.Key).ToList()) _tries.Remove(k); if (_tries.Count >= 1024) return; _tries[from.Ip] = t = new(); }
            t.At = now; if (++t.Wrong >= 6) t.Until = now + 60; Refuse(from, random, mode == Keys.ModeCode ? Why.WrongCode : Why.WrongPassword); return;
        }
        var plain = new byte[name.Length - 16]; using (var a = bond.Name()) try { a.Decrypt(new byte[12], name[..^16], name[^16..], plain); } catch (CryptographicException) { return; } if (t != null) t.Wrong = 0;
        var q = new In(plain); var called = q.Text(Keys.NameMax); var who = q.Take(q.U8()).ToArray(); if (q.Bad || who.Length > Keys.KeyMax) return;
        if (_all.Count(l => l.Open && !Same(l.Info.Key, who)) >= _o.MaxGuests) { Refuse(from, random, Why.Full); return; } if (_all.Count(l => !l.Sure && l.At.Ip == from.Ip) >= 3) return; // knocked but never came in

        var fresh = RandomNumberGenerator.GetBytes(16); uint conn; do conn = BitConverter.ToUInt32(RandomNumberGenerator.GetBytes(4)); while (_byConn.ContainsKey(conn)); var guest = ++_lastGuest;
        var w = Keys.Start(Sealed, Keys.Welcome); w.Put(random); w.Put(fresh); w.U32(conn); w.Put(bond.HostProof([.. fresh, .. BitConverter.GetBytes(conn)])); var body = new byte[80]; var b = new Out(body); b.U32((uint)guest); b.U32((uint)_o.FromGuests.Message); b.U32((uint)_o.FromGuests.Big); b.Text(Name, Keys.NameMax);
        using (var a = bond.Body(fresh)) { var into = w.Take(b.N); a.Encrypt(new byte[12], body.AsSpan(0, b.N), into, w.Take(16)); }
        var n = new Link(this, true, conn, guest, from, bond.ToGuest(fresh), bond.ToHost(fresh), _o.FromGuests, now) { Welcome = Sealed.AsSpan(0, w.N).ToArray(), Random = key }; n.Info = new() { Link = n, Id = guest, Name = called == "" ? $"Guest {guest}" : called, Key = who }; _all.Add(n); _byConn[conn] = n; _byRandom[key] = n; Raw(n.Welcome, from.Wire);
    }
}
