using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>A lit stick of dynamite, in the air and then on the ground.</summary>
public sealed class Stick { [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] public int By; public Vector2 From, To; public float T; public int In = -1, Level; public const float Fly = 0.75f, Fuse = 2.3f; public Vector2 Pos => Vector2.Lerp(From, To, Mx.Sat(T / Fly)); public float Up { get { var k = Mx.Sat(T / Fly); return 1.3f * (1 - k) + MathF.Sin(k * MathF.PI) * 1.6f; } } }

/// <summary>
/// How the player moves and handles what is in their hand. Everybody else is stepped ten times a minute, which is plenty
/// for people seen from outside, but a hand on the reins notices. So the front end calls this once for every picture
/// drawn, with however much time has really gone by.
/// </summary>
public sealed partial class World
{
    [JsonIgnore] public readonly List<Stick> Sticks = new();
     
    public const float PutAway = 5;

    /// <summary>Whatever is in the air or burning down, in step with the picture: thrown sticks, fuses, falling trees. When nobody is moving the player about, the clock does it instead.</summary>
    void Stir(float dt)
    {
        _stirred = true;
        for (var i = Sticks.Count - 1; i >= 0; i--) { var s = Sticks[i]; s.T += dt; if (s.T < Stick.Fuse) continue; Sticks.RemoveAt(i); if (s.In < 0) Blast(s.To.X, s.To.Y, s.By); else Explode(new(s.To.X, s.To.Y, StandHeight(s.To.X, s.To.Y, s.In, s.Level) + 0.1f), s.In, s.Level, 1, s.By); }
        BurnFuses(dt); LandTrees();
    }
    [JsonIgnore] bool _stirred;

    public void MovePlayer(float dt, float real)
    {
        var p = Player; if (dt <= 0 || p == null) return; p.Cooldown = MathF.Max(0, p.Cooldown - dt); p.PoseT += dt; if (p.Reloading && p.Cooldown <= 0) p.Reloading = false; OffWait = MathF.Max(0, OffWait - dt); if (OffWait <= 0) OffLoading = false;
        if (_seats.Count == 1 || (Mover() is { } first ? first == _s : !_stirred)) Stir(dt); Airborne(p, dt); if (_climb != null && Climbing(p, dt)) return; if (_bed != null && Abed(p, dt)) return;
        if (!p.Alive || p.JailUntil > Time || Aboard || _s.Game != null || p.Surrender > 0 || Ctl.Surrender || p.Pose == Pose.Sleep) { Vel = default; Pace = 0; return; }
        p.Running = Ctl.Run && p.Rest > 0.03f; if (p.Riding < 0 && p.Driving < 0 && Winded(p, dt, p.Running && Ctl.MX * Ctl.MX + Ctl.MY * Ctl.MY > 0.01f && Vel.LengthSquared() > 4)) p.Running = false; Arms(p, dt, real); if (Planting > 0) { Vel = default; return; }
        for (var n = 0; dt > 1e-5f && n < 60; n++) { var h = MathF.Min(dt, 0.03f); dt -= h; if (p.Driving >= 0) Steer(p, Vehicles[p.Driving], h); else if (An(p.Riding) is { } a) Gallop(p, a, h); else Stroll(p, h); }
    }

    /// <summary>On the way through a window: from here to there, over the sill.</summary>
    internal sealed class Over { public Vector2 From, To; public float T, Far, Drop; public int In, Level; public bool Across; }
     const float ClimbTime = 0.95f;
    bool Climbing(Person p, float dt)
    {
        var c = _climb; c.T += dt / ClimbTime; var k = Mx.Smooth(0, 1, Mx.Sat(c.T)); var at = Vector2.Lerp(c.From, c.To, k); p.X = at.X; p.Y = at.Y; p.Pose = Pose.Crouch; Vel = default; p.Dir = Mx.TurnToward(p.Dir, MathF.Atan2(c.To.Y - c.From.Y, c.To.X - c.From.X), dt * 12);
        if (!c.Across && k > 0.5f) { c.Across = true; p.In = c.In; p.Level = c.Level; } p.Lift = MathF.Sin(MathF.PI * k) * 0.82f + (c.Across ? c.Drop : 0); p.LiftV = 0; if (c.T < 1) return true; _climb = null; p.Lift = 0; if (c.Drop > 0) Fall(p, c.Drop); return false;
    }

    static Vector2 Along(float dir) => new(MathF.Cos(dir), MathF.Sin(dir));

    void Stroll(Person p, float h)
    {
        var c = Ctl; var m = new Vector2(c.MX, c.MY); var l = m.Length(); var go = l > 0.1f; if (go) { Busy = null; m /= MathF.Max(1, l); } else m = default; Pace = 0;
        var want = m * (SpeedOf(p, p.Running) * 1.12f * (c.Crouch ? 0.5f : 1) * (c.Aim ? 0.55f : 1)); var gap = want - Vel; var step = h * (go ? 24 : 32); Vel = gap.Length() <= step ? want : Vel + Vector2.Normalize(gap) * step;
        if (c.Aim) p.Dir = Mx.TurnToward(p.Dir, c.AimDir, h * 24); else if (Vel.LengthSquared() > 0.05f && !(p.Drawn && p.PoseT < 0.5f && Goods.IsGun(p.Weapon))) p.Dir = Mx.TurnToward(p.Dir, MathF.Atan2(Vel.Y, Vel.X), h * 14);
        if (p.In >= 0 && p.Level > 0 && p.Lift <= 0) Plunge(p, Buildings[p.In]); Jostled(p, h); if (Vel.LengthSquared() < 1e-5f) return; var went = Slide(p, Vel * h, 0.22f, h) / h; PayOut(p);
        if (MathF.Abs(went.X) < MathF.Abs(Vel.X) * 0.5f) Vel.X = went.X; if (MathF.Abs(went.Y) < MathF.Abs(Vel.Y) * 0.5f) Vel.Y = went.Y; // leaning on a wall is not walking
    }

    /// <summary>A wagon is solid to somebody on foot, and one that pulls in where they stand moves them gently aside.</summary>
    void Jostled(Person p, float h)
    {
        if (p.In >= 0 || p.Lift > 0.5f) return; foreach (var v in Vehicles)
        {
            float dx = p.X - v.X, dy = p.Y - v.Y; if (v.Gone || dx * dx + dy * dy > 34) continue; var (front, rear, wide) = v.Kind switch { VehicleKind.Automobile => (1.35f, -1.3f, 0.8f), VehicleKind.Coach => (5.3f, -1.9f, 0.95f), _ => (3.6f, -1.8f, 0.9f) };
            float c = MathF.Cos(v.Dir), s = MathF.Sin(v.Dir), a = dx * c + dy * s, b = dy * c - dx * s; if (a <= rear || a >= front || MathF.Abs(b) >= wide) continue;
            float side = wide - MathF.Abs(b), back = a - rear, fore = front - a, least = MathF.Min(side, MathF.Min(back, fore)); var way = least == side ? new Vector2(-s, c) * (b < 0 ? -1 : 1) : new Vector2(c, s) * (least == back ? -1 : 1);
            Slide(p, way * MathF.Min(least, h * (Vel.LengthSquared() > 0.1f ? 9 : 3.5f)), 0.22f, h);
        }
    }

    /// <summary>A horse answers the reins but has its own weight: it gathers speed, sweeps round at a gallop and slows to turn about.</summary>
    void Gallop(Person p, Animal a, float h)
    {
        var c = Ctl; var m = new Vector2(c.MX, c.MY); var top = 0f;
        if (m.Length() > 0.1f) { Busy = null; var d = MathF.Atan2(m.Y, m.X); var off = MathF.Abs(Mx.AngleDiff(a.Dir, d)); a.Dir = Mx.TurnToward(a.Dir, d, h * Mx.Lerp(5.0f, 2.6f, Mx.Sat(Pace / 9))); top = SpeedOf(p, p.Running) * 1.12f * Mx.Lerp(1, 0.28f, Mx.Smooth(0.7f, 2.3f, off)); }
        Pace = Mx.MoveToward(Pace, top, h * (top > Pace ? 6.0f : 8.5f)); Vel = Along(a.Dir) * Pace;
        var was = p.Pos; if (Pace > 0.01f) Slide(p, Vel * h, 0.42f, h); Nose(p, a.Dir, Long(a) * 0.92f, h * 6); if (Pace > 0.01f) { var went = (p.Pos - was).Length() / h; if (went < Pace * 0.6f) Pace = went; }
        p.Dir = c.Aim ? Mx.TurnToward(p.Dir, c.AimDir, h * 22) : Mx.TurnToward(p.Dir, a.Dir, h * 12); a.X = p.X; a.Y = p.Y;
    }

    /// <summary>Wheels: the throttle pushes along the nose and the front axle turns it, so it cannot spin on the spot or stop dead.</summary>
    void Steer(Person p, Vehicle v, float h)
    {
        var c = Ctl; var car = v.Kind == VehicleKind.Automobile; float go = c.Throttle, turn = c.Steer;
        if (c.Point) { var m = new Vector2(c.MX, c.MY); go = turn = 0; if (m.Length() > 0.1f) { var off = Mx.AngleDiff(v.Dir, MathF.Atan2(m.Y, m.X)); go = 1; turn = Math.Clamp(off * 1.8f, -1, 1); if (MathF.Abs(off) > 2.3f && Pace < 1.2f) { go = -1; turn = -turn; } } }
        if (go != 0 || turn != 0) Busy = null; var top = SpeedOf(p, false) * (c.Run && !car ? 1.45f : 1); var back = car ? 3.0f : 1.1f;
        if (car && go != 0) { v.Fuel -= h * 0.02f; if (v.Fuel <= 0) { if (Use(p.Inv, G.Kerosene, 1)) v.Fuel = 8; else { v.Fuel = 0; go = 0; if (_dryT < Time) { _dryT = Time + 8; Toast("The motor has run dry. It takes kerosene."); } } } }
        Pace = go > 0 ? Mx.MoveToward(Pace, top, h * (Pace < 0 ? 8 : (car ? 4.2f : 2.0f) * Mx.Lerp(1, 0.3f, Mx.Sat(Pace / MathF.Max(1, top))))) : go < 0 ? Mx.MoveToward(Pace, -back, h * (Pace > 0 ? car ? 8.5f : 4.5f : 2.2f)) : Mx.MoveToward(Pace, 0, h * (car ? 1.7f : 2.6f));
        var full = (car ? 0.62f : 0.72f) * Mx.Lerp(1, car ? 0.30f : 0.62f, Mx.Sat(MathF.Abs(Pace) / (car ? 11 : 6))); Wheel = Mx.MoveToward(Wheel, turn * full, h * (turn == 0 || turn * Wheel < 0 ? 3.6f : 2.1f));
        var dir = v.Dir + Pace / (car ? 1.75f : 3.2f) * MathF.Tan(Wheel) * h; var from = new Vector2(v.X, v.Y); var d = Along(dir) * Pace * h + (S > 16384 ? _crumb : default); var at = from + d;
        if (MathF.Abs(Pace) > 0.001f)
        {
            var now = Hits(v, v.X, v.Y, v.Dir); if (Hits(v, at.X, at.Y, dir) <= now) { v.X = at.X; v.Y = at.Y; v.Dir = dir; if (S > 16384) _crumb = d - (at - from); }
            else { var hard = MathF.Abs(Pace); Emit(Fxk.Punch, v.X + MathF.Cos(v.Dir) * 1.4f, v.Y + MathF.Sin(v.Dir) * 1.4f); if (hard > 5.5f) { Emit(Fxk.Shatter, v.X, v.Y); Hurt(p, (hard - 5) * 3.2f, -1, "was thrown from an automobile"); } Pace *= -0.22f; if (MathF.Abs(Pace) < 0.3f) Pace = 0; }
        }
        p.X = v.X; p.Y = v.Y; v.Speed = MathF.Abs(Pace); Vel = Along(v.Dir) * Pace; p.Dir = c.Aim ? c.AimDir : v.Dir;
    }

    /// <summary>How many points round the edge of a vehicle are inside something solid.</summary>
    int Hits(Vehicle v, float x, float y, float dir)
    {
        var car = v.Kind == VehicleKind.Automobile; float front = car ? 1.25f : 3.5f, rear = car ? -1.2f : -1.7f, wide = car ? 0.62f : 0.72f, c = MathF.Cos(dir), s = MathF.Sin(dir); var n = 0;
        for (var i = 0; i <= 4; i++) { var a = Mx.Lerp(rear, front, i / 4f); for (var side = -1; side <= 1; side += 2) { var b = side * wide; float px = x + c * a - s * b, py = y + s * a + c * b; if (px < 3 || py < 3 || px > S - 4 || py > S - 4 || (Block[Idx(px, py)] & (byte)(Blk.Wall | Blk.Water | Blk.Fence | Blk.Thing)) != 0) n++; } }
        return n;
    }

    /// <summary>People and beasts get out of the way of wheels and hooves when they can. Those who cannot are knocked down.</summary>
    void Traffic(Person p)
    {
        var fast = MathF.Abs(Pace); if (fast < 2.5f || p.Driving < 0 && p.Riding < 0) return; var v = p.Driving >= 0 ? Vehicles[p.Driving] : null; var car = v?.Kind == VehicleKind.Automobile; var d = Vel / fast; var nose = p.Pos + d * (v == null ? 0.9f : car ? 1.3f : 3.3f);
        foreach (var q in PeopleNear(nose.X + d.X * 5, nose.Y + d.Y * 5, 7))
        {
            if (q == p || !q.Alive || q.In >= 0 || q.Riding >= 0 || q.Driving >= 0) continue; var to = q.Pos - nose; var ahead = Vector2.Dot(to, d); var side = to.X * -d.Y + to.Y * d.X; if (ahead < -1 || MathF.Abs(side) > 1.5f) continue;
            if (ahead < 0.8f && MathF.Abs(side) < (v == null ? 0.6f : 0.95f)) { if (_struck.GetValueOrDefault(q.Id) > Time) continue; _struck[q.Id] = Time + 3; Emit(Fxk.Punch, q.X, q.Y); if (v == null) { Hurt(q, fast * 1.6f, -1, "was ridden down"); q.With(p.Id).Like = Math.Max(-1, q.LikeOf(p.Id) - 0.15f); if (q.Alive) { Say(q, R.Pick(Dodges), 4); continue; } } else Hurt(q, fast * 6.5f, p.Id, car ? "was run down by an automobile" : "was run over by a wagon"); Crime(p, Ev.Assault, $"{p.Name} ran down {q.Name} {Where(q)}.", 900, q.X, q.Y, q.Id); continue; }
            if (q.Drunk < 0.5f && q.Pose != Pose.Sleep && (q.Plan.Count == 0 || q.Plan[0].Text != "dodge")) { var n = new Vector2(-d.Y, d.X) * (side >= 0 ? 1 : -1) * 2.6f; var t = q.Pos + n; if (InMap((int)t.X, (int)t.Y) && Cost(Idx(t.X, t.Y), false) >= 0) { q.Plan.Insert(0, new PlanStep(Step.Go) { X = t.X, Y = t.Y, Run = true, Text = "dodge" }); q.Path = null; if (R.Chance(0.25f)) Say(q, R.Pick(Dodges), 3); } }
        }
        foreach (var a in AnimalsNear(nose.X + d.X * 4, nose.Y + d.Y * 4, 6)) if (!a.Dead && a.Rider < 0 && a.Mood is not (Mood.Tethered or Mood.Flee)) Startle(a, nose.X, nose.Y);
    }
    static readonly string[] Dodges = ["Watch it!", "Mind where you're going!", "Are you blind?", "Easy there!", "There are people walking here!"];

    // ------------------------------------------------------------------ what is in the hand

    /// <summary>The first press of the button only takes the tool out. After that it does its work, and left alone for a while it goes back where it is worn.</summary>
    void Arms(Person p, float dt, float real)
    {
        var c = Ctl; CheckHolsters(p); DropFits(); Spilling = false; if (p.Weapon != G.Count && !Holds(p, p.Weapon)) { p.Weapon = G.Count; p.Drawn = false; } var both = Both; var have = p.Weapon != G.Count; var gun = Goods.IsGun(p.Weapon); if (!c.Fire && !c.FireOff) _letGo = true; var click = c.Fire && !_wasFire || c.FireOff && !_wasOff; _wasFire = c.Fire; _wasOff = c.FireOff;
        var sway = Mx.Sat(Vel.Length() / 5) * 0.55f + (p.Riding >= 0 ? 0.25f : 0); Bloom = Mx.MoveToward(Bloom, sway, dt * (Bloom > sway ? c.Aim ? 2.2f : 1.5f : 3));
        if (!have) { p.Drawn = false; Idle = 0; if (c.Fire && p.Cooldown <= 0 && p.Riding < 0 && p.Driving < 0 && Busy == null) Swing(p); return; }
        if (!p.Drawn) { if (click || c.Aim) { p.Drawn = true; Idle = 0; _letGo = false; _fresh = true; p.Cooldown = MathF.Max(p.Cooldown, 0.26f); OffWait = MathF.Max(OffWait, 0.3f); Emit(Fxk.Draw, p.X, p.Y, (float)p.Weapon, 1); } return; }
        if ((p.Weapon == G.Blaster || Goods.IsBlast(p.Weapon)) && Plant(p, real)) { Idle = 0; return; }
        Idle = c.Aim || c.Fire || c.FireOff || p.Cooldown > 0 || OffWait > 0 || Busy == Act.Chop ? 0 : Idle + real; if (Idle > PutAway) { p.Drawn = false; Idle = 0; Emit(Fxk.Draw, p.X, p.Y, (float)p.Weapon, 0); return; }
        if (c.Reload && gun) { Reload(p); if (both) Reload(p, true); }
        // a gun that comes out empty is loaded without being asked
        if (_fresh && p.Cooldown <= 0 && OffWait <= 0) { _fresh = false; if (gun && p.Loaded <= 0) Reload(p); if (both && OffIn() <= 0) Reload(p, true); }
        if (both) { if (!_letGo || !c.Fire && !c.FireOff) return; if (p.Riding < 0 && p.Driving < 0) p.Dir = c.AimDir; if (c.FireOff && OffWait <= 0) Pull(true); if (c.Fire && p.Cooldown <= 0) Pull(false); return; }
        if (!c.Fire || !_letGo || p.Cooldown > 0) return; if ((c.Aim || gun || p.Weapon is G.Dynamite or G.Throw) && p.Riding < 0 && p.Driving < 0) p.Dir = c.AimDir;
        void Pull(bool left) { if (Shoot(p, c.AimDir, Loose, left)) Bloom = MathF.Min(1, Bloom + (both ? 0.36f : 0.5f)); else if (click && (left ? OffIn() : p.Loaded) <= 0 && Rounds(p, left ? OffGun : p.Weapon) <= 0) Emit(Fxk.Dry, p.X, p.Y); }
        if (gun) { Pull(false); return; }
        if (p.Weapon == G.Throw) { if (click) { Fling(p); Bloom = MathF.Min(1, Bloom + 0.4f); } return; }
        if (p.Riding >= 0 && p.Weapon != G.Matches || p.Driving >= 0 && p.Weapon != G.Dynamite) return; if (p.Weapon is G.Blaster or G.Charge) { if (click) Toast(p.Weapon == G.Charge ? "Too heavy to throw. Hold Shift and the left button to set it down." : "Hold Shift and the left button to set it down."); return; }
        if (p.Weapon == G.Dynamite) { if (!click || c.Run || !Use(p.Inv, G.Dynamite, 1)) return; Sticks.Add(new Stick { By = p.Id, From = p.Pos, To = Landing(c.AimAt), In = p.In, Level = p.Level }); p.Cooldown = 0.7f; p.PoseT = 0; p.Pose = Pose.Punch; if (p.Inv[(int)G.Dynamite] <= 0) { p.Weapon = G.Count; p.Drawn = false; } return; }
        if (p.Weapon == G.Kerosene) { PourOut(p, dt); return; } if (p.Weapon == G.Matches) { if (click) StrikeOne(p); return; }
        if (Goods.Hews(p.Weapon) && Busy == null) { var at = p.Pos + Along(p.Dir) * 0.9f; foreach (var t in TreesNear(at.X, at.Y, 1.5f)) if (!t.Stump && t.Size > 0.35f) { Begin(Act.Chop, t.Id, 14 * Math.Max(0.4f, t.Size), "felling"); return; } }
        if (Busy == null) Swing(p);
    }

    /// <summary>Where a stick thrown at this spot comes down: no farther than an arm can throw, and not through a wall.</summary>
    public Vector2 Landing(Vector2 at)
    {
        var p = Player; var d = at - p.Pos; var far = Math.Clamp(d.Length(), 3, 17); d = d.LengthSquared() < 0.01f ? Along(p.Dir) : Vector2.Normalize(d); var t = 0.6f;
        for (; t < far; t += 0.3f) { var q = p.Pos + d * t; if (p.In >= 0) { var l = B(p.In).ToLocal(q.X, q.Y); if (l.X < 0.5f || l.Y < 0.5f || l.X > B(p.In).W - 0.5f || l.Y > B(p.In).D - 0.5f) return p.Pos + d * MathF.Max(0.2f, t - 0.4f); continue; } if (!InMap((int)q.X, (int)q.Y) || (Block[Idx(q.X, q.Y)] & (byte)Blk.Wall) != 0) return p.Pos + d * MathF.Max(0.5f, t - 0.6f); } return p.Pos + d * far;
    }
    /// <summary>How many times wider than its best a shot may go just now. The sight on the screen shows the same number.</summary>
    [JsonIgnore] public float Loose => (Both ? 2.9f : Ctl.Aim ? 0.8f : 2.3f) * (1 + Bloom * 2.4f) * (Player.Drunk > 0.3f ? 2.4f : 1) * Knacks.Sway(Able(Knack.Shooting));

    /// <summary>Fills the gun up again. A few rounds take less time than a whole cylinder.</summary>
    public bool Reload(Person p, bool left = false)
    { using var served = As(p);
        var g = left ? OffGun : p.Weapon; if (Armoury.Gun(g) is not { } arm || (left ? OffLoading : p.Reloading) || (left ? OffWait : p.Cooldown) > 0.5f) return false; var had = Math.Max(0, left ? OffIn() : p.Loaded); var feed = Feed(p, g); int n;
        if (p.IsPlayer)
        {
            if (p.Inv[(int)feed] <= 0 && NextLoad(g, 1) is var next && next != feed && p.Inv[(int)next] > 0) { Toast($"That was the last of the {Goods.Name(feed).ToLowerInvariant()}. Loading {Goods.Name(next).ToLowerInvariant()}."); Me.Load[(int)g] = (int)next; feed = next; had = 0; }
            var spoken = Both && Feed(p, left ? p.Weapon : OffGun) == feed ? left ? p.Loaded : OffIn() : 0; n = Math.Min(arm.Mag, p.Inv[(int)feed] - spoken);
        }
        else n = Math.Min(arm.Mag, Rounds(p, g));
        if (n <= had) return false; var t = arm.LoadTime(n - had) * (!p.IsPlayer ? 1.6f : (FitOf(g) & Fit.Action) != 0 ? 0.72f : 1) * (Both && p.IsPlayer ? 1.35f : 1) * (p.IsPlayer ? Knacks.LoadTime(Able(Knack.Reloading)) : 1); if (p.IsPlayer) Loaded(had, n, arm.Mag); if (left) { OffFrom = had; Me.OffLoaded = n; OffFor = OffWait = t; OffLoading = true; } else { p.ReloadFrom = had; p.Loaded = n; p.ReloadFor = p.Cooldown = t; p.Reloading = true; } Emit(Fxk.Load, p.X, p.Y, (float)g, t); return true;
    }
}
