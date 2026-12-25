using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>
/// One player: whose body they have, their notebook, and everything about their hands and eyes that is nobody else's
/// business. The world always serves one seat at a time; what the rest of the code calls Player, Me, Ctl and so on is
/// that of the seat being served.
/// </summary>
public sealed partial class Seat
{
    /// <summary>The person they are. It stays the same number through every life they lead.</summary>
    public int Body;
    /// <summary>What a returning player is known by. Empty for whoever sits at the machine itself.</summary>
    public string Key;
    /// <summary>They have left the game. Their person is out of the world until they come back; what they own stays theirs.</summary>
    public bool Left;
    /// <summary>What they have taken off people, for the limit on it. Whoever sits at the machine itself has it written on the people.</summary>
    public Dictionary<int, long> Fleeced = new();
    /// <summary>The tornado they have been told of.</summary>
    [JsonIgnore] internal Twister Sighted;
}

public sealed partial class World
{
    public World() => _s = _host = _seats[0];
    readonly List<Seat> _seats = [new Seat()]; readonly Seat _host; Seat _s;
    /// <summary>The players besides the first, for the save. Not there at all in a world of one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<Seat> Guests;

    /// <summary>Every player there is, also those who have left. The first is whoever sits at the machine itself.</summary>
    [JsonIgnore] public IReadOnlyList<Seat> Seats => _seats;
    /// <summary>The seat being served.</summary>
    [JsonIgnore] public Seat Served => _s;
    /// <summary>The person of the player being served.</summary>
    [JsonIgnore] public int You => _s.Body;
    /// <summary>Whether this is the person of any player.</summary>
    public bool Ours(int id) => id == _host.Body || _seats.Count > 1 && SeatOf(id) != null;
    /// <summary>Somebody, but no player.</summary>
    public bool Other(int id) => id >= 0 && !Ours(id);
    /// <summary>Somebody, but not the player being served.</summary>
    public bool Else(int id) => id >= 0 && id != _s.Body;
    public Seat SeatOf(int id) { foreach (var s in _seats) if (s.Body == id) return s; return null; }

    /// <summary>From here on the world serves this player.</summary>
    public void Serve(Seat s) => _s = s;
    /// <summary>Serves a player until the end of the block. Somebody who is no player changes nothing.</summary>
    public Turn As(int id) => _seats.Count == 1 ? default : As(SeatOf(id));
    public Turn As(Person p) => _seats.Count == 1 || p is not { IsPlayer: true } ? default : As(SeatOf(p.Id));
    public Turn As(Seat s) { if (s == null || s == _s) return default; var t = new Turn(this, _s); _s = s; return t; }
    public readonly struct Turn(World w, Seat was) : IDisposable { public void Dispose() { if (w != null) w._s = was; } }

    /// <summary>Every player who is in the game, served one after the other.</summary>
    public Sitting Everyone() => new(this);
    public struct Sitting(World w) : IDisposable
    {
        readonly Seat _was = w._s; int _i = -1;
        public readonly Sitting GetEnumerator() => this; public readonly Seat Current => w._seats[_i];
        public bool MoveNext() { while (++_i < w._seats.Count) if (!w._seats[_i].Left) { w._s = w._seats[_i]; return true; } return false; }
        public readonly void Dispose() => w._s = _was;
    }

    // ------------------------------------------------------------------ whose business something is

    /// <summary>The player somebody has the most to do with just now: whoever they talk to, ride with, chase or work for, and otherwise whoever is nearest.</summary>
    public Seat SeatFor(Person p)
    {
        if (_seats.Count == 1) return _s; if (p.IsPlayer) return SeatOf(p.Id) ?? _s; Seat o = null;
        foreach (var s in _seats) if (!s.Left && (s.Conv?.With == p.Id || s.Me.Crew.Contains(p.Id))) return s;
        if (p.Captor >= 0) o = SeatOf(p.Captor); if (o == null && p.Plan.Count > 0) o = Aim(p.Plan[0]); if (o == null && p.Plan.Count > 1) o = Aim(p.Plan[1]);
        if (o == null && p.Quarry >= 0) o = SeatOf(p.Quarry); if (o == null && p.FoeUntil > Time) o = SeatOf(p.FoeId); if (o is { Left: false }) return o;
        foreach (var s in _seats) if (s.Me.Raid is { } r) foreach (var h in r.Folk) if (h.Id == p.Id) return s;
        if ((uint)p.Gang < (uint)Gangs.Count && Gangs[p.Gang].Own && SeatOf(Gangs[p.Gang].Leader) is { } boss) return boss; if (p.Job >= 0 && B(p.Job)?.Biz is { } z && SeatOf(z.Owner) is { } pays) return pays;
        return SeatNear(p.X, p.Y);
    }
    /// <summary>The player a step of somebody's plan is about, if it is about one.</summary>
    Seat Aim(PlanStep s) => s.K switch { Step.Attack or Step.Arrest or Step.Rob or Step.Talk or Step.Back or Step.AskAbout or Step.Escort => SeatOf(s.A), Step.Report => s.A < 0 ? SeatOf(s.C) : SeatOf(Events[s.A].Who), Step.Inspect => s.A < 0 ? null : SeatOf(Events[s.A].Who), _ => null };
    /// <summary>The nearest player who is in the game.</summary>
    public Seat SeatNear(float x, float y)
    {
        if (_seats.Count == 1) return _s; var best = _seats[0]; var bd = float.MaxValue; foreach (var s in _seats) if (!s.Left && P(s.Body) is { } p) { var d = Vector2.DistanceSquared(p.Pos, new(x, y)); if (d < bd) { bd = d; best = s; } } return best;
    }
    /// <summary>Serves the player who did something, or the one that whoever did it has to do with, or failing that the nearest.</summary>
    Turn ByWhom(int who, float x, float y) => _seats.Count == 1 ? default : As(SeatOf(who) ?? (P(who) is { } p ? SeatFor(p) : SeatNear(x, y)));
    /// <summary>The notebook of the player whose person this is.</summary>
    PlayerState MeOf(Person p) => _seats.Count == 1 ? _s.Me : (SeatOf(p.Id) ?? _s).Me;
    /// <summary>A player who is out of everybody's way for a while, or has left the game.</summary>
    bool Resting(Person p) => p.IsPlayer && (p.Out || MeOf(p).Stay != null);
    /// <summary>Whether any player is in this building.</summary>
    bool Within(int b) { if (_seats.Count == 1) return P(_s.Body).In == b; foreach (var s in _seats) if (!s.Left && P(s.Body)?.In == b) return true; return false; }
    /// <summary>Whether somebody is spoken for by any player, in talk or as company.</summary>
    bool Engaged(int id) { foreach (var s in _seats) if (s.Conv?.With == id || s.Me.Crew.Contains(id)) return true; return false; }
    /// <summary>A player for something to happen near. Costs no luck in a world of one.</summary>
    Person Anybody() { if (_seats.Count == 1) return Player; var n = 0; foreach (var s in _seats) if (!s.Left) n++; if (n == 0) return null; n = R.I(n); foreach (var s in _seats) if (!s.Left && n-- == 0) return P(s.Body); return null; }
    /// <summary>What the player being served has had off somebody.</summary>
    ref long Had(Person q) { if (_s == _host) return ref q.Fleeced; return ref CollectionsMarshal.GetValueRefOrAddDefault(_s.Fleeced, q.Id, out _); }
    /// <summary>Whose steps carry the fuses along between the beats of the clock: the first player who moves by themselves. Nobody, if the clock has to do it.</summary>
    Seat Mover() { foreach (var s in _seats) if (!s.Left && s.Live && s.Me.Stay == null) return s; return null; }

    readonly List<Vector2> _eyes = new();
    void Eyes() { _eyes.Clear(); for (var i = 1; i < _seats.Count; i++) if (_seats[i] is { Left: false } s && P(s.Body) is { } p) { _eyes.Add(p.Pos); if (s.Watched is { } at) _eyes.Add(at); } }
    bool FarOff(float x, float y) { foreach (var e in _eyes) { float a = x - e.X, b = y - e.Y; if (a * a + b * b <= 700 * 700) return false; } return true; }

    // ------------------------------------------------------------------ coming and going

    /// <summary>Somebody joins. Whoever has been here before by that key gets their own person back, and the name is not looked at.</summary>
    public Seat AddSeat(string key, string first, string last, bool female)
    {
        if (string.IsNullOrEmpty(key)) throw new ArgumentException("A player needs a key to be known by.", nameof(key));
        if (_seats.Find(x => x.Key == key) is { } old) { if (old.Left) Return(old); return old; }
        var s = new Seat { Key = key, Body = People.Count, Fresh = true }; _seats.Add(s); using (As(s)) MakePlayer(first, last, female); _alarm = true; return s;
    }
    void Return(Seat s)
    {
        s.Left = false; _alarm = true; if (P(s.Body) is not { } p) return; p.Out = false; if (p.Dead) return; if (p.In >= 0 && B(p.In) is not { Ruined: false, Razed: false }) { p.In = -1; p.Level = 0; }
        if (p.In < 0) { int x = (int)p.X, y = (int)p.Y; NearestOpen(ref x, ref y, 12); if (x != (int)p.X || y != (int)p.Y) { p.X = x + 0.5f; p.Y = y + 0.5f; } } p.LastX = p.X; p.LastY = p.Y; p.FoeUntil = -1; p.Surrender = 0; p.Pose = Pose.Stand;
    }
    /// <summary>Somebody leaves the game. Their person goes out of the world with everything in their pockets, and what they own stays theirs.</summary>
    public void RemoveSeat(Seat s)
    {
        if (s.Left || s == _host && !_hostless) return; using (As(s))
        {
            var p = Player; if (Conv != null) EndTalk(); foreach (var q in Company().ToList()) PartWith(q); Me.Crew.Clear(); if (Me.Raid is { } r) EndRaid(r); if (Me.Stay != null) EndStay(); if (Me.HaulId >= 0) DropLoad(); Busy = null; Using = null; Paying = null; _bed = null; _climb = null; Vel = default; Pace = Wheel = 0; Ctl = new(); Heat = 0; Watched = null; Toasts.Clear();
            if (TrainStop >= 0) { if (B(StopB[Math.Min(TrainStop, StopB.Count - 1)]) is { } st) { int x = (int)st.Front.X, y = (int)st.Front.Y; NearestOpen(ref x, ref y, 8); p.In = -1; p.X = p.LastX = x + 0.5f; p.Y = p.LastY = y + 0.5f; } TrainStop = -1; }
            if (StageBy(Me.Coach) is { } line && CartOf(line) is { } cart) StepDown(p, line, cart); Me.Coach = -1; if (p.Riding >= 0) Dismount(p); if (p.Driving >= 0) LeaveWagon(p); AbortHauls(p); if (!p.Dead) { p.Pose = Pose.Stand; p.Aflame = 0; _aflame.Remove(p.Id); p.Drawn = false; p.Path = null; p.Plan.Clear(); }
            foreach (var d in Droves) if (d.Hand == You) { d.Hand = -1; d.State = 0; d.Trail = null; foreach (var a in Of(d)) { a.Way = null; a.WayI = 0; a.T = 0; } }
            foreach (var q in People) { if (q.Captor == You) q.Captor = -1; if (q.FoeId == You) q.FoeId = -1; if (q.Plan.Exists(k => k.K is Step.Attack or Step.Arrest or Step.Rob or Step.Talk or Step.Back && k.A == You)) { q.Plan.Clear(); q.Path = null; q.Drawn = false; q.NextThink = Time + 1; } }
            p.Out = true;
        }
        s.Left = true; _alarm = true;
    }

    /// <summary>Somebody who has left gives up everything they had here and will not be back. Leaves the books to be settled.</summary>
    void Dissolve(Seat s)
    {
        if (s == _host) return; RemoveSeat(s); using (As(s))
        {
            foreach (var p in Projects) if (p.Payer == You && !p.Done) { p.Player = false; p.Payer = -1; } foreach (var p in Plots) if (p.Owner == You) p.Sold = true; var me = Player; me.Out = false; NewLife("Cole", "Harlan", false);
            foreach (var b in Buildings) { if (b.Owner == me.Id) b.Owner = -1; if (b.Biz != null && b.Biz.Owner == me.Id) b.Biz.Owner = -1; } foreach (var p in People) if (p.Spouse == me.Id) p.Spouse = -1; me.Spouse = -1; if (me.Alive) Depart(me); var none = Player; none.IsPlayer = false; Depart(none);
        }
        _seats.Remove(s);
    }

    /// <summary>Puts what the seats hold where a save looks for it.</summary>
    void Fold() { var s = _seats[0]; Me0 = s.Me; TrainStop0 = s.TrainStop; TrainBy0 = s.TrainBy; Tales0 = s.Tales; LastHunter0 = s.LastHunter; Chamber0 = s.Chamber; Guests = _seats.Count > 1 ? _seats.GetRange(1, _seats.Count - 1) : null; }
    /// <summary>The other way round, after opening one.</summary>
    void Unfold() { var s = _seats[0]; s.Me = Me0; s.TrainStop = TrainStop0; s.TrainBy = TrainBy0; s.Tales = Tales0; s.LastHunter = LastHunter0; s.Chamber = Chamber0; if (Guests != null) _seats.AddRange(Guests); _s = s; }
    /// <summary>In a world that has just been opened nobody but the host has come in yet.</summary>
    void EmptySeats() { foreach (var s in _seats.ToArray()) { s.Me.Stay = null; if (!s.Left) RemoveSeat(s); } if (P(_host.Body) is { Out: true }) Return(_host); /* the last time this world was open on a server */ }
}
