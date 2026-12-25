using System.Buffers.Binary;
using System.Net;
using System.Numerics;
using HowdySim.Net;
using HowdySim.Sim;

namespace HowdySim.Party;

/// <summary>Knocking: looking for the host. Naming: we are new there and need a name, see <see cref="Visit.Name"/>. Loading: the world is on its way. Playing. Again: the line is down and we try to get back. Over: see <see cref="Visit.Why"/>.</summary>
public enum VisitState { Knocking, Naming, Loading, Playing, Again, Over }

public sealed class VisitOptions
{
    /// <summary>Sixteen random bytes that this player's settings keep for ever, see <see cref="Visit.NewKey"/>. They bring us back to our own person.</summary>
    public byte[] Key = []; /// <summary>What the host reads before we have a person of our own.</summary>
    public string Name = "", Password; /// <summary>If we are new there: who we want to be. Without a first name the visit stops at Naming and waits for <see cref="Visit.Name"/>.</summary>
    public string First, Last = ""; public bool Lady;
    /// <summary>Called once, on the thread that calls Frame, before the world of the host is opened: the game has to let go of any world it still has, for the size of the land is the same for the whole program. The visit goes on when the task is done.</summary>
    public Func<Task> Clearing;
    /// <summary>Seconds to go on trying when the line has broken.</summary>
    public double Again = 30, Patience = 10; public IPAddress Bind = IPAddress.Any; public BadLine Line; public Action<string> Log;
}

/// <summary>
/// Playing in somebody else's world. Join, then call <see cref="Frame"/> once a picture in place of the loop with World.Tick. While the
/// state is Playing or Again, <see cref="W"/> is the world to draw; after a broken line it is a new one, so look at it in every picture.
/// </summary>
public sealed class Visit : IDisposable
{
    readonly string _where; readonly VisitOptions _o; readonly Task<string> _version = Task.Run(() => Talks.Version); NetGuest _net; World.Mirror _m, _coming; Task _clear; bool _cleared; Task<Chart> _land; Task<World.Mirror> _open; byte[] _bytes; bool _wasIn, _known; double _tryAt, _until; int _torn; (int seed, int size, bool elder) _there;
    public VisitState State { get; private set; } /// <summary>How far the world has come, 0 to 1, and what is being done just now in plain words.</summary>
    public float Progress { get; private set; } public string Doing { get; private set; } = "Looking for the host"; /// <summary>Why it is over, in plain words. Empty when we left by ourselves.</summary>
    public string Why { get; private set; } = ""; public Net.Why Reason { get; private set; } public string HostName { get; private set; } = "";
    /// <summary>The world as the host has told it. Never tick it, never change it: what we want done goes through W.By.</summary>
    public World W => _m?.W; public World.Mirror Mirror => _m; public int Body => _m?.Body ?? -1;
    /// <summary>Everybody who plays, the host first; news of it comes once a second.</summary>
    public IReadOnlyList<Friend> Friends { get; private set; } = []; public event Action<string, string> Said; public event Action<string> Notice;
    public LineState Line => _net?.Line ?? LineState.None; /// <summary>Seconds since the last sign of life from the host. From two or three on the page may say so.</summary>
    public double Quiet => _net?.Quiet ?? 0;
    /// <summary>For whom everybody else is waiting who sleeps, or empty.</summary>
    public string Awake => string.Join(" and ", Friends.Where(f => !f.Idle && !f.Coming).Select(f => f.Name));

    Visit(string where, VisitOptions o) { _where = where; _o = o; }
    /// <summary>Joins by a join code, or by an address with or without a port. Bad input is no exception but comes back as Over with the reason.</summary>
    public static Visit Join(string typed, VisitOptions o = null) => new(typed ?? "", o ?? new());
    /// <summary>Joins a game from the list on the local network, see HowdySim.Net.LanBrowser.</summary>
    public static Visit Join(LanGame game, VisitOptions o = null) => Join(game.At.ToString(), o);
    public static byte[] NewKey() => Talks.NewKey(); /// <summary>Works out ahead of time what joining needs, a second's work.</summary>
    public static Task Prepare() => World.Rehearse();
    void Log(string s) => _o.Log?.Invoke(s);

    // ------------------------------------------------------------------ what the player does besides playing

    /// <summary>Who we want to be in this world, when the state is Naming.</summary>
    public void Name(string first, string last, bool lady) { if (State != VisitState.Naming) return; Tell(Talks.To.Name, q => { q.Text(first); q.Text(last); q.Byte(lady ? (byte)1 : (byte)0); }); Load(); }
    public void Say(string line) { line = Talks.Clean(line, Talks.MostChat); if (line != "" && State == VisitState.Playing) Tell(Talks.To.Chat, q => q.Text(line)); }
    /// <summary>Whose acquaintances we want to see, all of them, for the page about them; -1 for nobody.</summary>
    public void Look(int id) { if (id == _look || State != VisitState.Playing) return; _look = id; Tell(Talks.To.Look, q => q.Int(id)); } int _look = -1;
    /// <summary>Goes home. Our person steps out of the world and waits there until we come back.</summary>
    public void Leave() { if (State != VisitState.Over) End(Net.Why.None, ""); }
    public void Dispose() { Leave(); _net?.Dispose(); }
    /// <summary>While nobody can hear us, nothing we want is done: a mirror must never carry out a command itself.</summary>
    static readonly Action<byte[]> Nobody = _ => { };
    /// <summary>What is still being worked out in the background. Another land may only be laid out or opened when it has come to an end, after leaving too.</summary>
    public Task Settled => Task.WhenAll(_works.ToArray()); readonly List<Task> _works = new(); T Works<T>(T t) where T : Task { _works.RemoveAll(q => q.IsCompleted); _works.Add(t); return t; }
    void Drop() { _open = null; }
    void Tell(Talks.To what, Action<Quill> more = null) => _net?.Send(Talks.Word, Talks.Say((byte)what, more));
    void End(Net.Why why, string text) { State = VisitState.Over; Reason = why; Why = why == Net.Why.None ? text : Talks.Words(why, text); Log($"over: {why} {text}"); _net?.Leave(); if (W is { } w) w.Courier = Nobody; }

    // ------------------------------------------------------------------ coming in

    void Load() { State = _m != null ? VisitState.Again : VisitState.Loading; Doing = "The host describes the world"; Progress = 0.02f; if (_m == null && !_cleared) { _cleared = true; _clear = _o.Clearing?.Invoke() ?? Task.CompletedTask; } if (_m == null) { var (seed, size, elder) = _there; var clear = _clear; if (!elder && size is >= 1024 and <= 204800) _land = Works(Task.Run(async () => { await clear; return new Chart(seed, size); })); } }

    void Poll()
    {
        if (State == VisitState.Over) return; var now = Talks.Now; if (_net == null)
        {
            if (!_version.IsCompleted || now < _tryAt) return; if (_version.IsFaulted) { End(Net.Why.None, "This copy of the game is damaged: " + _version.Exception.GetBaseException().Message); return; }
            _net = NetGuest.Join(_where, new GuestOptions { Name = _o.First is { Length: > 0 } f ? $"{f} {_o.Last}".Trim() : _o.Name, Version = _version.Result, Password = _o.Password, Key = _o.Key.Length >= 8 ? _o.Key : Talks.NewKey(), Bind = _o.Bind, Patience = _o.Patience, Line = _o.Line });
        }
        while (_net != null && _net.Poll(out var e)) switch (e.Kind)
        {
            case NetKind.Joined: _wasIn = true; _until = now + _o.Again; HostName = _net.HostName; Log($"in, at {HostName}"); break;
            case NetKind.Left: Lost(e.Why, e.Text); return;
            case NetKind.Progress: _until = now + _o.Again; if (_open == null) { Doing = "The world is on its way"; Progress = 0.05f + 0.7f * (float)(e.Done / (double)Math.Max(1, e.Total)); } break;
            case NetKind.Big: if (e.Channel == Talks.World && _open == null && _coming == null) { _bytes = e.Data; Progress = 0.75f; } break;
            case NetKind.Message: if (e.Channel == Talks.News) News(e.Data); else if (e.Channel == Talks.Answers) W?.Answered(e.Data); else if (e.Channel == Talks.Word) Hear(e.Data); break;
        }
        if (_bytes != null && _open == null && (_m != null || _clear is { IsCompleted: true })) { var b = _bytes; _bytes = null; var land = _m != null ? Task.FromResult(_m.W.Chart) : _land ?? Task.FromResult<Chart>(null); _open = Works(Task.Run(async () => { var l = await land; return Snapshot.Open(b, l, s => Doing = s); })); }
        if (_open is { IsCompleted: true } o) { _open = null; _land = null; if (o.IsFaulted) { var x = o.Exception.GetBaseException(); Log(x.ToString()); End(Net.Why.None, "The world of the host could not be opened: " + x.Message); return; } _coming = o.Result; _acks.Clear(); Progress = 0.95f; Doing = "Stepping in"; Tell(Talks.To.Opened); }
        if (_open != null) Progress = Math.Min(0.94f, Progress + 0.0008f);
        if (State == VisitState.Again && now > _until && _coming == null && _open == null) End(_net == null ? Net.Why.Lost : Net.Why.None, "The host cannot be reached any more.");
    }

    void Lost(Net.Why why, string text)
    {
        Log($"the line: {why} {text}"); _net.Dispose(); _net = null; _coming = null; _bytes = null; if (W is { } w) w.Courier = Nobody; Drop(); var now = Talks.Now; if (!_wasIn || why is not (Net.Why.Lost or Net.Why.TooSlow or Net.Why.Broken or Net.Why.NoAnswer)) { End(why, text); return; }
        if (State != VisitState.Again) { _until = now + _o.Again; State = VisitState.Again; Doing = "Trying to get back"; } else if (now > _until) { End(why, text); return; } _tryAt = now + 1;
    }
    /// <summary>What we have got from the host makes no sense any more, so we ask for all of it anew. If that happens again and again there is no use in it.</summary>
    void Mend(string why) { Log("the mirror is broken: " + why); if (++_torn > 3) { End(Net.Why.Broken, ""); return; } _net?.Dispose(); _net = null; _coming = null; if (W is { } w) w.Courier = Nobody; _until = Talks.Now + _o.Again; State = VisitState.Again; Doing = "Trying to get back"; _tryAt = Talks.Now + 0.3; }

    void Hear(byte[] b)
    {
        try
        {
            var e = new Eye(b, 1 << 20); switch ((Talks.From)e.Byte())
            {
                case Talks.From.Welcome:
                {
                    _known = e.Byte() != 0; _there = ((int)e.Int(), e.Upto(204800), e.Byte() != 0); var name = e.Text(); if (_m != null && (_m.W.Seed != _there.seed || _m.W.Size != _there.size)) { _m = null; _cleared = false; } // the host has opened another world meanwhile
                    if (_known) { Doing = $"Welcome back, {name}"; Load(); } else if (_o.First is { Length: > 0 }) { State = VisitState.Naming; Name(_o.First, _o.Last, _o.Lady); } else { State = VisitState.Naming; Doing = "Who are you?"; } break;
                }
                case Talks.From.Chat: { var who = e.Text(); Said?.Invoke(who, e.Text()); break; } case Talks.From.Notice: Notice?.Invoke(e.Text()); break;
                case Talks.From.Roster: { var n = e.Upto(64); var l = new List<Friend>(n); while (n-- > 0) { var body = e.Upto(1 << 24) - 1; var name = e.Text() ?? ""; var place = e.Text() ?? ""; var ms = e.Upto(1 << 20); var f = e.Byte(); l.Add(new() { Name = name, Place = place, Ms = ms, Body = body, You = body == Body, Host = (f & 1) != 0, Coming = (f & 2) != 0, Lost = (f & 4) != 0, Idle = (f & 8) != 0 }); } Friends = l; break; }
            }
        }
        catch (Garbled) { }
    }

    // ------------------------------------------------------------------ once a picture

    readonly Queue<Verdict> _acks = new();
    void News(byte[] b) { var m = _coming ?? _m; if (m == null) return; _acks.Enqueue(Verdict.Of(b, out var news)); m.Put(news); }

    /// <summary>
    /// Takes in what has come, moves the world on and our own body with it, by what W.Ctl says, and tells the host of our steps. Returns how far the picture
    /// is between the last two beats, for Scene.Build. In place of the loop with W.Tick, W.Between and W.MovePlayer, none of which may be called here.
    /// </summary>
    public float Frame(float dt)
    {
        Poll(); if (_coming is { } c) { c.Play(dt); if (c.Broken) { Mend(c.Why); return 1; } if (c.Ready) Step(c); } if (_m == null) return 1; if (State != VisitState.Playing) { if (W.Ctl != null) W.Vel = default; return 1; }
        var had = _m.Played; var alpha = _m.Play(dt); if (_m.Broken) { Mend(_m.Why); return 1; } while (_m.Asks() is { } q) Tell(Talks.To.Mend, p => p.Raw(q)); Verdict last = default; for (; had < _m.Played && _acks.Count > 0; had++) { var a = _acks.Dequeue(); last = (a.Fresh ? a : last) with { Placed = a.Placed || last.Placed }; }
        _clock += dt; Own(dt, last); Report(dt); return alpha;
    }
    /// <summary>The new world is ready to be drawn: from here on it is the world.</summary>
    void Step(World.Mirror c)
    {
        _m = c; _coming = null; for (var n = c.Played; n > 0 && _acks.Count > 0; n--) _acks.Dequeue(); c.W.Courier = b => { if (State == VisitState.Playing) _net?.Send(Talks.Commands, b); }; _seq = _from = 0; _prev = null; _look = -1; _shots.Clear(); Forget(); State = VisitState.Playing; Progress = 1; Doing = ""; Log("playing");
    }

    // ------------------------------------------------------------------ our own body

    /// <summary>Where we were, by our own count, at every picture of the last seconds, and at every report we have sent.</summary>
    struct Mark { public double At; public float X, Y; public int In, Level; }
    readonly Mark[] _trail = new Mark[128], _sent = new Mark[128]; int _n; double _clock; uint _seq, _from; Vector2 _debt; int _astray, _out, _riding = -1, _driving = -1;
    /// <summary>For tests: every step of it in words.</summary>
    public Action<string> Trace; /// <summary>How often our body was not where the host had it: eased back, and put there at once.</summary>
    public int Eased, Jumped; /// <summary>How far out it was the last time, in metres.</summary>
    public float Off { get; private set; }

    /// <summary>What we have noted of our way counts no more, for we have been put somewhere else.</summary>
    void Forget() { _n = 0; _debt = default; _astray = _out = 0; _from = _seq + 1; }
    void Own(float dt, Verdict said)
    {
        var w = W; var p = w.Player; if (p == null) return; var steers = w.Steers(w.Served); if (steers != _m.Predict) { _m.Predict = steers; Forget(); if (steers) { p.LastX = p.X; p.LastY = p.Y; } } if (p.Riding != _riding || p.Driving != _driving) { (_riding, _driving) = (p.Riding, p.Driving); if (steers) _m.Yield(); Forget(); }
        if (Trace != null && said != default) Trace($"{_clock:0.00} news {_m.Played} {said} seq {_seq} from {_from} ours {p.X:0.00},{p.Y:0.00} in {p.In} debt {_debt} off {Off:0.00} ctl {w.Ctl.MX:0.0},{w.Ctl.MY:0.0} waiting {_m.Waiting}");
        if (steers) { if (said.Placed) Placed(p); else if (said.Fresh && said.Ack >= _from && _seq - said.Ack < 100) Compare(p, said); if (Quiet < 0.8) _m.Walk(dt); /* when the host has fallen silent the whole world stands still, and so do we, or we would be fetched back */ Pay(p, dt); _trail[_n++ & 127] = new() { At = _clock, X = p.X, Y = p.Y, In = p.In, Level = p.Level }; } w.Steady(dt); Shots(w, p, dt);
    }

    /// <summary>
    /// The host says where it had our body when it had taken in one of our reports. What it has taken over agrees to a hand's breadth. Where it does not, a door
    /// was shut there or somebody stood in the way, and we have to give in; but not at once, for the host first walks after us as fast as feet can go.
    /// </summary>
    void Compare(Person p, Verdict said)
    {
        ref var m = ref _sent[said.Ack & 127]; if (m.In != said.In || m.Level != said.Level) { if (++_astray >= 5) { Log($"in another house or on another floor: ours {m.In}/{m.Level}, theirs {said.In}/{said.Level}"); Jump(); } return; }
        _astray = 0; var d = new Vector2(said.X - m.X, said.Y - m.Y); Off = d.Length(); if (Off < 0.3f) { _out = 0; if (Off < 0.1f || _debt == default) _debt = default; else _debt = d; return; } if (++_out < 4) return; if (Off > 3) { Log($"{Off:0.0} m out"); Jump(); return; } if (_out == 4) Eased++; _debt = d;
    }
    /// <summary>The host has moved our body by itself: up the stairs, into the saddle, over by a blow. A little beside our way is eased, anything else is taken as it is.</summary>
    void Placed(Person p)
    {
        var t = _m.Truth; var best = float.MaxValue; Vector2 d = default; for (var i = Math.Max(0, _n - 127); i < _n; i++) { ref var m = ref _trail[i & 127]; if (m.At < _clock - 1 || m.In != t.In || m.Level != t.Level) continue; var q = t.Pos - new Vector2(m.X, m.Y); if (q.Length() < best) { best = q.Length(); d = q; } }
        if (best > 1.5f || p.In != t.In || p.Level != t.Level) { Jump(); return; } _debt = d; _from = _seq + 1; _out = 0; Eased++;
    }
    void Jump() { Jumped++; _m.Yield(); Forget(); }
    /// <summary>Eases the body over by what it owes, a little in every picture, and the way behind it too, so that nothing is counted twice.</summary>
    void Pay(Person p, float dt)
    {
        var owed = _debt.Length(); if (owed == 0) return; var s = _debt * MathF.Min(1 - MathF.Exp(-dt * 9), (2.5f + 3 * owed) * dt / owed); if (owed < 0.02f) s = _debt; _debt -= s; p.X += s.X; p.Y += s.Y; p.LastX = p.X; p.LastY = p.Y; foreach (var l in new[] { _trail, _sent }) for (var i = 0; i < l.Length; i++) { l[i].X += s.X; l[i].Y += s.Y; }
        if (W.An(p.Riding) is { } a) (a.X, a.Y, a.LastX, a.LastY) = (p.X, p.Y, p.X, p.Y); else if ((uint)p.Driving < (uint)W.Vehicles.Count) { var v = W.Vehicles[p.Driving]; (v.X, v.Y, v.LastX, v.LastY) = (p.X, p.Y, p.X, p.Y); }
    }

    // ------------------------------------------------------------------ telling the host

    float _next; byte[] _prev; /// <summary>Bytes of the last report, for whoever wants to know.</summary>
    public int ReportBytes { get; private set; }
    /// <summary>With the pointer outside the window nobody knows where it points, and the host takes no number that is none.</summary>
    void Sane(Controls c)
    {
        static float F(float v, float most, float other) => MathF.Abs(v) <= most ? v : other; var p = W.Player; c.AimDir = F(c.AimDir, 900, p.Dir); if (!(MathF.Abs(c.AimAt.X) + MathF.Abs(c.AimAt.Y) < 9e5f)) c.AimAt = p.Pos + new Vector2(MathF.Cos(c.AimDir), MathF.Sin(c.AimDir)) * 8; c.AimZ = F(c.AimZ, 9e3f, 0); c.MX = F(c.MX, 9, 0); c.MY = F(c.MY, 9, 0); c.Throttle = F(c.Throttle, 9, 0); c.Steer = F(c.Steer, 9, 0);
    }
    void Report(float dt)
    {
        Sane(W.Ctl); W.By.Press(); _next -= dt; if (_next > 0) return; _next = MathF.Max(_next + 0.1f, 0.02f); var now = W.Report(); if (now == null) return;
        var b = new byte[10 + now.Length + (_prev?.Length ?? 0)]; BinaryPrimitives.WriteUInt32LittleEndian(b, ++_seq); BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), _m.Played); BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(8), (ushort)now.Length); now.CopyTo(b, 10); _prev?.CopyTo(b, 10 + now.Length); _prev = now; _sent[_seq & 127] = new() { At = _clock, X = W.Player.X, Y = W.Player.Y, In = W.Player.In, Level = W.Player.Level }; ReportBytes = b.Length; _net?.SendNewest(Talks.State, b);
    }

    // ------------------------------------------------------------------ our own guns

    readonly Queue<double> _shots = new(); bool _let = true, _click; float _wait, _waitOff;
    /// <summary>The flash and bang of our own gun come at the pull of the trigger, not a moment later when the host has fired it. The host's word of the same shot is then left out.</summary>
    void Shots(World w, Person p, float dt)
    {
        while (_shots.Count > 0 && _clock - _shots.Peek() > 1.5) _shots.Dequeue(); for (var i = w.Fx.Count - 1; i >= 0 && _shots.Count > 0; i--) if (w.Fx[i].Kind == Fxk.Shot && w.Fx[i].Id == p.Id) { w.Fx.RemoveAt(i); _shots.Dequeue(); }
        var c = w.Ctl; _wait -= dt; _waitOff -= dt; var press = c.Fire || c.FireOff; var click = press && !_click; _click = press; if (!press) { _let = true; return; } if (!p.Drawn) { if (click) _let = false; return; } if (!_let || !p.Alive || p.Reloading || p.Surrender > 0 || !Goods.IsGun(p.Weapon) || !w.Steers(w.Served)) return;
        void Pull(bool left) { var g = left ? w.OffGun : p.Weapon; if (!Goods.IsGun(g) || (left ? w.OffIn() : p.Loaded) <= _shots.Count) return; ref var wait = ref _waitOff; if (!left) wait = ref _wait; if (wait > 0) return; wait = w.Stats(p, g).wait * 1.05f; var both = w.Both; var side = both ? left ? 0.26f : -0.26f : 0; var a = c.AimDir; w.Emit(Fxk.Shot, p.X + MathF.Sin(a) * side + MathF.Cos(a) * 0.8f, p.Y - MathF.Cos(a) * side + MathF.Sin(a) * 0.8f, a, (float)g, p.Id); w.LastHand = left ? 1 : 0; w.Bloom = MathF.Min(1, w.Bloom + (both ? 0.36f : 0.5f)); _shots.Enqueue(_clock); }
        if (w.Both) { if (c.FireOff) Pull(true); if (c.Fire) Pull(false); } else if (c.Fire && (p.Cooldown <= 0.05f || _shots.Count > 0)) Pull(false);
    }
}
