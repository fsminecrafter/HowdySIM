using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>Going to bed: step up beside it, sit down on the edge, settle on an hour, lie down, and get up again the same way.</summary>
public sealed partial class World
{
    internal enum Nap : byte { Walk, Down, Sit, Lie, Doze, Up, Out }
    internal sealed class Berth { public int B, Level; public Vector2 Mid, Edge, Beside, Stand, From; public float Dir, Face, T, Hurry = 1; public List<Vector2> Way; public Nap At; }

    /// <summary>In or on a bed, at any stage of it.</summary>
    [JsonIgnore] public bool InBed => _bed != null;
    /// <summary>Sitting on the edge, making up one's mind.</summary>
    [JsonIgnore] public bool OnEdge => _bed is { At: Nap.Sit };
    [JsonIgnore] public bool Dozing => _bed is { At: Nap.Doze };

    public static readonly (string Name, int Hour)[] Wakings = [("Morning", 7), ("Noon", 12), ("Evening", 18), ("Night", 22)];
    public const int LongestSleep = 18 * 60;
    /// <summary>When that part of the day next comes round.</summary>
    public double Next(int hour) { var at = Math.Floor(Time / 1440) * 1440 + hour * 60; return at - Time < 20 ? at + 1440 : at; }

    /// <summary>A bed one has a right to: at home, in one's own building, in a paid room, or among the gang.</summary>
    public bool MyBed(Building b) => b.Owner == You || Player.Home == b.Id || Me.RoomAt == b.Id && Me.RoomUntil >= Day || b.Kind == BKind.Hideout && Player.Gang >= 0;

    /// <summary>How high above the floor a sleeper lies. The gang mostly make do with a blanket on the boards.</summary>
    public float BedTop(Person p) { if (B(p.In) is not { } b) return 0; var q = b.ToLocal(p.X, p.Y); foreach (var f in PlanOf(b).Items) if (f.Level == p.Level && f.Kind is Furn.Bed or Furn.Bedroll or Furn.Bench or Furn.Pew or Furn.Sofa && MathF.Abs(f.U - q.X) < f.W / 2 && MathF.Abs(f.V - q.Y) < f.D / 2) return f.Kind switch { Furn.Bed => 0.5f, Furn.Bedroll => 0.07f, _ => 0.4f }; return 0.02f; }

    Berth BedBy(Person p, float reach)
    {
        if (p.In < 0 || B(p.In) is not { } b || b.Ruined) return null; var pl = PlanOf(b); var q = b.ToLocal(p.X, p.Y); var near = new List<(float d, SpotItem s)>();
        for (var i = 0; i < pl.Spots.Count; i++) if (pl.Spots[i] is var s && s.Kind == Spot.Bed && s.Level == p.Level && !pl.Bare[i]) { var d = Vector2.Distance(new(s.U, s.V), q); if (d < reach) near.Add((d, s)); }
        foreach (var (_, z) in near.OrderBy(x => x.d)) if (BerthAt(p, b, pl, q, z) is { } bed) return bed; return null; // in a double bed the far side will do as well
    }
    static Berth BerthAt(Person p, Building b, Layout pl, Vector2 q, SpotItem z)
    {
        var mid = new Vector2(z.U, z.V); var long_ = new Vector2(MathF.Cos(z.Rot), MathF.Sin(z.Rot)); var across = new Vector2(-long_.Y, long_.X);
        float Room(int side) // how much of a gap there is on that side to put one's feet in
        {
            var a = mid + across * side * 0.84f; if (a.X < 0.35f || a.Y < 0.35f || a.X > b.W - 0.35f || a.Y > b.D - 0.35f) return -1; var gap = 1f;
            foreach (var f in pl.Items) { if (f.Level != z.Level || Layout.Flat(f.Kind) || f.Kind == Furn.Chair) continue; if (f.Kind is Furn.Bed or Furn.Bedroll && MathF.Abs(f.U - mid.X) < f.W / 2 && MathF.Abs(f.V - mid.Y) < f.D / 2) { if (MathF.Abs(f.U - a.X) < f.W / 2 && MathF.Abs(f.V - a.Y) < f.D / 2) return -1; continue; } gap = Math.Min(gap, MathF.Max(MathF.Abs(a.X - f.U) - f.W / 2, MathF.Abs(a.Y - f.V) - f.D / 2)); } return gap;
        }
        float l = Room(-1), r = Room(1); var way = Vector2.Dot(q - mid, across) >= 0 ? 1 : -1; if ((way > 0 ? r : l) < 0.02f && (way > 0 ? l : r) > (way > 0 ? r : l)) way = -way;
        for (var turn = 0; turn < 2; turn++, way = -way) // the side they stand on, and if there is no getting there, the other
        {
            if (turn > 0 && (way > 0 ? r : l) < 0.02f) break; var beside = mid + across * way * 0.84f; var path = pl.Walk(p.Level, q, beside); var far = 0f; var at = q; var stand = q; foreach (var c in path) { far += Vector2.Distance(at, c); at = c; if (!pl.Blocked(p.Level, c.X, c.Y)) stand = c; } if (far > 5.5f) continue;
            return new Berth { B = b.Id, Level = p.Level, Mid = b.ToWorld(mid.X, mid.Y), Edge = b.ToWorld(mid.X + across.X * way * 0.34f, mid.Y + across.Y * way * 0.34f), Beside = b.ToWorld(beside.X, beside.Y), Stand = b.ToWorld(stand.X, stand.Y), Dir = b.DirOf(long_.X, long_.Y), Face = b.DirOf(across.X * way, across.Y * way), Way = path.ConvertAll(c => b.ToWorld(c.X, c.Y)) };
        }
        return null;
    }

    /// <summary>Walks up to the nearest bed and sits down on it. Says why not, if not.</summary>
    public string SitOnBed()
    {
        var p = Player; if (_bed != null || BedBy(p, 1.9f) is not { } bed) return "You cannot get at the bed from here."; foreach (var q in PeopleNear(bed.Mid.X, bed.Mid.Y, 1)) if (q != p && q.Alive && q.In == bed.B && q.Level == bed.Level && q.Pose is Pose.Sleep or Pose.Sit) return $"{q.Name} is in it.";
        if (p.FoeUntil > Time) return "Not with somebody after you."; Busy = null; p.Drawn = false; _bed = bed; bed.From = p.Pos; return null;
    }

    /// <summary>Lies down and sleeps until the given time, if nothing happens first.</summary>
    public void SleepUntil(double at) { if (_bed is not { At: Nap.Sit } d) return; Me.Until = at; d.At = Nap.Lie; d.T = 0; d.From = Player.Pos; }
    public void GetUp() { if (_bed is not { } d || d.At is Nap.Up or Nap.Out) return; var lying = d.At is Nap.Lie or Nap.Doze; d.At = lying ? Nap.Up : Nap.Out; d.T = 0; d.From = Player.Pos; Me.Until = -1; }
    /// <summary>Something ends the sleep early.</summary>
    public void Rouse(string why, bool fast = false) { if (_bed is not { } d) { if (Player.Pose == Pose.Sleep) Player.Pose = Pose.Stand; return; } if (d.At is Nap.Up or Nap.Out) return; if (fast) d.Hurry = 2; if (d.At is Nap.Lie or Nap.Doze) { Woken = why; if (why != null) Toast(why); } GetUp(); }
    void Noise(float x, float y, float far, string why) { foreach (var _ in Everyone()) if (Dozing && Vector2.Distance(Player.Pos, new(x, y)) < far) Rouse(why, true); }

    /// <summary>The moving about, drawn out over real moments.</summary>
    bool Abed(Person p, float dt)
    {
        var d = _bed; if (!p.Alive || p.JailUntil > Time || p.Captor >= 0 || p.Surrender > 0 || p.In != d.B || p.Level != d.Level || Buildings[d.B].Ruined) { _bed = null; Me.Until = -1; if (p.Pose is Pose.Sleep or Pose.Sit) p.Pose = Pose.Stand; return false; }
        Vel = default; Pace = 0; void Put(Vector2 q) { p.X = q.X; p.Y = q.Y; } float K(float need) { d.T += dt * d.Hurry / need; return Mx.Smooth(0, 1, Mx.Sat(d.T)); } void On(Nap n) { d.At = n; d.T = 0; d.From = p.Pos; }
        switch (d.At)
        {
            case Nap.Walk:
            {
                p.Pose = Pose.Walk; var left = 2.1f * dt; while (left > 0 && d.Way.Count > 0) { var to = d.Way[0] - p.Pos; var l = to.Length(); if (l <= left) { Put(d.Way[0]); d.Way.RemoveAt(0); left -= l; continue; } Put(p.Pos + to / l * left); Vel = to / l * 2.1f; p.Dir = Mx.TurnToward(p.Dir, MathF.Atan2(to.Y, to.X), dt * 12); left = 0; }
                if (d.Way.Count == 0) { Vel = default; On(Nap.Down); } break;
            }
            case Nap.Down: { p.Dir = Mx.TurnToward(p.Dir, d.Face, dt * 9); var turned = MathF.Abs(Mx.AngleDiff(p.Dir, d.Face)) < 0.7f; if (!turned) { p.Pose = Pose.Stand; break; } p.Pose = Pose.Sit; Put(Vector2.Lerp(d.From, d.Edge, K(0.6f))); if (d.T >= 1) On(Nap.Sit); break; }
            case Nap.Sit: p.Pose = Pose.Sit; p.Dir = Mx.TurnToward(p.Dir, d.Face, dt * 9); Put(d.Edge); if (p.FoeUntil > Time) Rouse(null, true); break;
            case Nap.Lie: p.Pose = Pose.Sleep; Put(Vector2.Lerp(d.From, d.Mid, K(1.1f))); p.Dir = Mx.TurnToward(p.Dir, d.Dir, dt * 2.6f); if (d.T >= 1) { p.Dir = d.Dir; On(Nap.Doze); } break;
            case Nap.Doze: p.Pose = Pose.Sleep; p.Dir = d.Dir; Put(d.Mid); break;
            case Nap.Up: p.Pose = Pose.Sit; Put(Vector2.Lerp(d.From, d.Edge, K(0.9f))); p.Dir = Mx.TurnToward(p.Dir, d.Face, dt * 3.4f * d.Hurry); if (d.T >= 1) { if (d.T < 1 + 0.5f / 0.9f && d.Hurry < 2) break; On(Nap.Out); } break;
            case Nap.Out: { p.Pose = d.T > 0.35f && Vector2.Distance(d.Edge, d.Stand) > 1 ? Pose.Walk : Pose.Stand; var long_ = Vector2.Distance(d.From, d.Stand); Put(Vector2.Lerp(d.From, d.Stand, K(MathF.Max(0.45f, long_ / 2)))); if (d.T >= 1) { _bed = null; p.Pose = Pose.Stand; return false; } break; }
        }
        return true;
    }

    /// <summary>The clock running while one sleeps, and everything that can cut it short.</summary>
    void Doze(Person p)
    {
        if (_bed == null) { if (BedBy(p, 1.2f) is { } found) { found.At = Nap.Doze; _bed = found; if (Me.Until < Time) Me.Until = Next(7); } else { p.Pose = Pose.Stand; return; } } // a world kept while asleep
        if (_bed.At != Nap.Doze) return; p.Rest = Math.Min(1, p.Rest + Dt / 460f); p.Fun = Math.Max(p.Fun, 0.1f); var b = B(_bed.B);
        if (Time >= Me.Until) { Rouse(p.Rest > 0.8f ? $"{Cal.Clock(Time)}. You feel rested." : $"{Cal.Clock(Time)}. You could have slept longer."); return; }
        if (p.FoeUntil > Time) { Rouse("Somebody is after you!", true); return; } if (p.Food < 0.08f) { Rouse("Hunger wakes you."); return; }
        if (!Due(20) || MyBed(b)) return;
        foreach (var q in PeopleNear(p.X, p.Y, 7)) if (q != p && q.Alive && q.In == b.Id && q.Level == p.Level && q.Pose != Pose.Sleep && q.Adult(Day) && (q.Home == b.Id || q.Job == b.Id || b.Owner == q.Id) && q.LikeOf(You) < 0.5f && Sees(q, p))
        {
            Say(q, q.Home == b.Id ? R.Pick(new[] { "Who in blazes are you? Out of my bed!", "There is somebody in my bed!", "Out! Get out of my house!" }) : R.Pick(new[] { "That bed has not been paid for.", "Up with you. Beds are for guests who pay." }), 6); var r = q.With(You); r.Like = Math.Max(-1, r.Like - 0.25f); r.Trust = Math.Max(-1, r.Trust - 0.2f); Gesture(q, Gest.Point, 1.6f); if (q.Plan.Count > 0) q.Plan.Insert(0, Wait(5)); Rouse($"{q.Name} shakes you awake."); return;
        }
    }
}
