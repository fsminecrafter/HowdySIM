using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>What a guest may know about each player in the game: what one can see by looking at them, and which room is theirs.</summary>
public sealed class Fellow
{
    public int Body, Hand, Off = -1, LastHand, Busy = -1, Using = -1, With = -1, Badge = -1, RoomAt = -1, RoomBed = -1, RoomUntil = -1, Train = -1, Fits;
    public bool Left, Masked, Lamp, Bucket, Crouch, Aim, Spilling, Blown, OffLoading, Away, Casting, Bite; public float Breath, Wheel, LineX, LineY;
}
/// <summary>A card table as anybody sees it who walks past: who sits there, what lies in the pot, and only the backs of the cards.</summary>
public sealed class Cloth
{
    public int Id, B, Item, Level; public long Ante, Pot; public float X, Y; public double Next; public int[] Spots = [], At = [], Who = []; public int Out; /* a bit for each who has thrown in */ public byte State; // 0 no cards yet, 1 a hand is on, 2 it is over, 3 over and shown
}

public sealed partial class Deal
{
    /// <summary>A hand as it looks from across the room, for the picture alone. Nobody can play it on.</summary>
    internal Deal(Cloth c) { Chairs = [.. c.Who.Select((w, i) => new Chair { Who = w, Out = (c.Out >> i & 1) != 0, In = i == 0 ? c.Pot : 0 })]; Ante = c.Ante; At = c.State == 1 ? Phase.First : Phase.Done; Shown = c.State == 3; }
}

public sealed partial class World
{
    [JsonIgnore] internal List<Fellow> Fellows = new(); [JsonIgnore] internal List<Cloth> Cloths = new();
    /// <summary>The notebook of a player, for whoever draws them: masked, a lamp in the hand, a bucket.</summary>
    public PlayerState NoteOf(Person p) => MeOf(p);

    /// <summary>Host: notes down what everybody may see of the players and of the card tables round here, for the guest who is told next.</summary>
    internal void Lay(Vector2 at)
    {
        while (Fellows.Count < _seats.Count) Fellows.Add(new()); if (Fellows.Count > _seats.Count) Fellows.RemoveRange(_seats.Count, Fellows.Count - _seats.Count);
        for (var i = 0; i < _seats.Count; i++)
        {
            var s = _seats[i]; var f = Fellows[i]; var m = s.Me; var p = P(s.Body); (f.Body, f.Left, f.Hand, f.Off, f.LastHand, f.Busy, f.Using, f.With, f.Badge) = (s.Body, s.Left, m.Hand, m.Off, s.LastHand, s.Busy is { } a ? (int)a : -1, s.Using is { } u ? (int)u : -1, s.Conv is { Over: false } c ? c.With : -1, m.BadgeTown);
            (f.RoomAt, f.RoomBed, f.RoomUntil, f.Train, f.Away) = (m.RoomAt, m.RoomBed, m.RoomUntil, s.TrainStop, m.Stay != null); (f.Masked, f.Lamp, f.Bucket, f.Crouch, f.Aim, f.Spilling, f.Blown, f.OffLoading) = (m.Masked, m.Lamp, m.Bucket, s.Ctl.Crouch, s.Ctl.Aim, s.Spilling, s.Blown, s.OffLoading);
            f.Fits = p != null && m.Fits.TryGetValue((int)p.Weapon, out var fit) ? fit : 0; f.Breath = s.Breath; f.Wheel = s.Wheel; f.Casting = s.Line != null; f.Bite = s.Line is { Bite: true }; if (s.Line is { } l) (f.LineX, f.LineY) = (l.At.X, l.At.Y);
        }
        var n = 0; foreach (var g in Games)
        {
            if (Vector2.DistanceSquared(new(g.X, g.Y), at) > 90 * 90) continue; if (n == Cloths.Count) Cloths.Add(new()); var c = Cloths[n++]; var d = g.Deal ?? g.Last; (c.Id, c.B, c.Item, c.Level, c.Ante, c.X, c.Y, c.Spots, c.At) = (g.Id, g.B, g.Item, g.Level, g.Ante, g.X, g.Y, g.Spots, g.At);
            c.State = (byte)(d == null ? 0 : g.Deal != null ? 1 : d.Shown ? 3 : 2); c.Pot = d?.Pot ?? 0; c.Next = c.State > 1 ? g.Next : 0; c.Out = 0; var many = d?.Chairs.Count ?? 0; if (c.Who.Length != many) c.Who = new int[many]; for (var i = 0; i < many; i++) { c.Who[i] = d.Chairs[i].Who; if (d.Chairs[i].Out) c.Out |= 1 << i; }
        }
        if (Cloths.Count > n) Cloths.RemoveRange(n, Cloths.Count - n);
    }

    /// <summary>Guest: makes seats and tables of what was told, so that the picture and the pages find them where they are on the host.</summary>
    internal void Lift(string what)
    {
        if (Fellows == null || Cloths == null) return; if (what == nameof(Cloths)) { Games.Clear(); foreach (var c in Cloths) { if (c.Who == null || c.At == null || c.Spots == null || c.Who.Length > 32) continue; var d = c.State == 0 ? null : new Deal(c); Games.Add(new PokerTable { Id = c.Id, B = c.B, Item = c.Item, Level = c.Level, Ante = c.Ante, X = c.X, Y = c.Y, Next = c.Next, Spots = c.Spots, At = c.At, Deal = c.State == 1 ? d : null, Last = d }); } }
        if (what != nameof(Fellows)) return; var own = _seats[0]; var were = _seats.ToArray(); _seats.RemoveRange(1, _seats.Count - 1); foreach (var f in Fellows)
        {
            if (f.Body == own.Body || (uint)f.Body >= (uint)People.Count) continue; var s = Array.Find(were, x => x.Body == f.Body) ?? new Seat { Body = f.Body }; if (_seats.Contains(s)) continue; _seats.Add(s); var m = s.Me; s.Left = f.Left; (m.Hand, m.Off, s.LastHand, m.BadgeTown, m.RoomAt, m.RoomBed, m.RoomUntil, s.TrainStop) = (f.Hand, f.Off, f.LastHand, f.Badge, f.RoomAt, f.RoomBed, f.RoomUntil, f.Train);
            s.Busy = f.Busy < 0 ? null : (Act)f.Busy; s.Using = f.Using < 0 ? null : (Item)f.Using; s.Conv = f.With < 0 ? null : s.Conv?.With == f.With ? s.Conv : new Talk { With = f.With }; m.Stay = f.Away ? m.Stay ?? new Sojourn() : null; (m.Masked, m.Lamp, m.Bucket, s.Ctl.Crouch, s.Ctl.Aim, s.Spilling, s.Blown, s.OffLoading) = (f.Masked, f.Lamp, f.Bucket, f.Crouch, f.Aim, f.Spilling, f.Blown, f.OffLoading);
            m.Fits.Clear(); if (f.Fits != 0 && P(f.Body) is { } p) m.Fits[(int)p.Weapon] = f.Fits; s.Breath = f.Breath; s.Wheel = f.Wheel; s.Line = f.Casting ? new Line { At = new(f.LineX, f.LineY), Bite = f.Bite } : null;
        }
    }
    /// <summary>Guest: after every message. Where the others aim is where they look, and whoever sits at cards has the table they sit at.</summary>
    internal void Attend() { _s.Game = _s.Poker is { } v ? Games.Find(g => g.Id == v.Table) : null; for (var i = 1; i < _seats.Count; i++) if (P(_seats[i].Body) is { } p) _seats[i].Ctl.AimAt = p.Pos + Along(p.Dir) * 8; }

    // ------------------------------------------------------------------ what a party has to know of its players

    /// <summary>Whether a player makes their own steps just now. Not while they are carried, climb, fall, sleep, sit at cards or behind bars.</summary>
    public bool Steers(Seat s) => P(s.Body) is { Alive: true } p && p.JailUntil <= Time && s.TrainStop < 0 && s.Me.Coach < 0 && p.Surrender <= 0 && !s.Ctl.Surrender && p.Pose != Pose.Sleep && p.Lift <= 0.002f && s.Planting <= 0 && s._bed == null && s.Game == null && s.Poker == null && s._climb == null && s.Me.Stay == null;
    /// <summary>Asleep in a bed, away at an inn or behind bars: somebody who only waits for the time to pass.</summary>
    public bool Idles(Seat s) => s.Me.Stay != null || s._bed is { At: Nap.Doze } || P(s.Body) is { Alive: true } p && p.JailUntil > Time;
    /// <summary>In a fight, or with the law at their heels.</summary>
    public bool Hunted(Seat s)
    {
        if (P(s.Body) is not { Alive: true } p || p.JailUntil > Time || s.Me.Stay != null) return false; if (p.FoeUntil > Time || s.Heat >= 2 || p.Surrender > 0) return true; foreach (var q in PeopleNear(p.X, p.Y, 70)) if (q != p && q.Alive && (q.FoeId == p.Id && q.FoeUntil > Time || q.Quarry == p.Id && q.Drawn)) return true; return false;
    }
    /// <summary>Somebody who has never been here gets off where the others are: at the station of the town they are in or near, and otherwise beside them.</summary>
    public void Meet(Seat s)
    {
        if (P(s.Body) is not { } p) return; Person other = null; foreach (var q in _seats) if (q != s && !q.Left && P(q.Body) is { } o) { other = o; break; } if (other == null) return; var at = other.Pos; if (NearestTown(at.X, at.Y, out var d) is { } t && d < t.Zone + 900) { p.Town = t.Id; at = Find(t.Id, BKind.Station)?.Front ?? (d > 60 ? new Vector2(t.CX, t.CY) : at); }
        if (Vector2.Distance(at, other.Pos) < 2.5f) { /* beside them, on the side away from the rails: the train stops for nobody */ var from = at; var most = -1f; for (var i = 0; i < 8; i++) { var q = from + Along(i * MathF.PI / 4 + 0.5f) * 3.6f; int qx = (int)q.X, qy = (int)q.Y; if (!NearestOpen(ref qx, ref qy, 2)) continue; var far = RailX.Count < 2 ? 9 : MathF.Min(9, NearRail(qx + 0.5f, qy + 0.5f)); if (far > most) { most = far; at = q; } } }
        int x = (int)at.X, y = (int)at.Y; NearestOpen(ref x, ref y, 12); p.X = p.LastX = x + 0.5f; p.Y = p.LastY = y + 0.5f; p.In = -1; p.Level = 0;
    }
    /// <summary>A world that nobody sits at: the first seat stands empty until its owner comes in like everybody else, by this key.</summary>
    public void Vacate(string key) { _hostless = true; _host.Key = key; if (!_host.Left) RemoveSeat(_host); } [JsonIgnore] bool _hostless; /// <summary>Whoever sits at this computer. Their hands need no telegram. On a server that is nobody.</summary>
    internal bool AtHome(Seat s) => s == _host && !_hostless;
    /// <summary>Moves a player's body a little further, past walls and never through them.</summary>
    public void Nudge(Seat s, Vector2 by, float turn, float nose)
    {
        if (P(s.Body) is not { } p) return; using var _ = As(s); p.Dir += turn; if ((uint)p.Driving < (uint)Vehicles.Count) { var v = Vehicles[p.Driving]; var at = new Vector2(v.X, v.Y) + by; if (Hits(v, at.X, at.Y, v.Dir + nose) <= Hits(v, v.X, v.Y, v.Dir)) { p.X = v.X = at.X; p.Y = v.Y = at.Y; v.Dir += nose; } return; }
        var a = An(p.Riding); if (by.LengthSquared() > 1e-6f) Slide(p, by, a != null ? 0.42f : 0.22f, Dt); if (a != null) { a.Dir += nose; a.X = p.X; a.Y = p.Y; }
    }
    /// <summary>What the player being served would miss their mark by, eased from picture to picture, for a guest whose guns fire elsewhere.</summary>
    public void Steady(float dt) { var p = Player; var sway = Mx.Sat(Vel.Length() / 5) * 0.55f + (p.Riding >= 0 ? 0.25f : 0); Bloom = Mx.MoveToward(Bloom, sway, dt * (Bloom > sway ? Ctl.Aim ? 2.2f : 1.5f : 3)); }

    /// <summary>What lies in a seat and is no business of the guest's: steps and controls they make themselves, and the host's own notes.</summary>
    const string SeatOwn = "Body Key Left Fleeced Live Vel Pace Wheel Bloom Idle Ctl Toasts Game Tell";
    /// <summary>Fields of a player that nobody has decided about yet: neither told nor on the list of those that need not be.</summary>
    static IEnumerable<string> Undecided() { var own = SeatOwn.Split(' ').ToHashSet(); return typeof(Seat).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public).Select(f => f.Name).Where(n => !own.Contains(n) && !_seatNames.Contains(n)); }
}
