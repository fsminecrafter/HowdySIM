using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>
/// What the player does with fire: a can of kerosene that pours wherever they point it, a box of matches, a bucket from
/// the nearest water, a coat to beat out the grass with, and the ground to roll on when nothing else is left.
/// </summary>
public sealed partial class World
{
    /// <summary>What an opened can holds, in the measure of the puddles, and how many matches there are in a box.</summary>
    public const float CanFull = 20; public const int BoxFull = 24; const float PourRate = 1.15f;
     
    /// <summary>An opened can or box is no longer in the books, but it can still be held and used.</summary>
    public bool Holds(Person p, G g) => g != G.Count && (p.Inv[(int)g] > 0 || p.IsPlayer && (g == G.Kerosene && MeOf(p).Can > 0.05f || g == G.Matches && MeOf(p).Sticks > 0));
    public bool HasFire => Holds(Player, G.Matches);

    /// <summary>With the button held, kerosene runs out of the can wherever it is pointed.</summary>
    void PourOut(Person p, float real)
    {
        Spilling = false; if (p.Riding >= 0 || p.Driving >= 0 || Busy != null) return; if (Me.Can <= 0.01f) { if (!Use(p.Inv, G.Kerosene, 1)) { Me.Can = 0; return; } Me.Can = CanFull; }
        Spilling = true; Pouring = 4; p.Dir = Ctl.AimDir; var n = MathF.Min(Me.Can, real * PourRate); Me.Can -= n; var reach = Ctl.Aim ? 1.7f : 0.85f; var d = Along(p.Dir); var at = p.Pos + d * reach;
        if (p.In >= 0) { var b = B(p.In); var q = b.ToLocal(at.X, at.Y); q = new(Math.Clamp(q.X, 0.3f, b.W - 0.3f), Math.Clamp(q.Y, 0.3f, b.D - 0.3f)); at = b.ToWorld(q.X, q.Y); } else if (WallAhead(p, p.Dir, reach + 0.25f) is { } w) at = w.At(0.18f);
        Spill(at, p.In, p.Level, n, p.Id); if (Due(4)) Emit(Fxk.Pour, at.X, at.Y);
        foreach (var q in PeopleNear(at.X, at.Y, 0.75f)) { if (q == p || !q.Alive || q.In != p.In || q.Level != p.Level) continue; var was = q.Soaked; q.Soaked = MathF.Min(1, q.Soaked + n * 0.55f); if (was < 0.15f && q.Soaked >= 0.15f) { Say(q, R.Pick(Doused), 4); q.With(p.Id).Like = MathF.Max(-1, q.LikeOf(p.Id) - 0.4f); Crime(p, Ev.Assault, $"{p.Name} poured kerosene over {q.Name} {Where(q)}.", 1200, q.X, q.Y, q.Id); if (q.Pose != Pose.Sleep) React(q, p); else q.Plan.Clear(); } }
        // nobody pours out a can in somebody else's front room without being asked what they think they are doing
        var house = B(p.In) ?? (WallAhead(p, p.Dir, 1.6f)?.B); if (house != null && house.Owner != p.Id && !(p.Home == house.Id) && Time - _seenPour > 90) { foreach (var q in PeopleNear(p.X, p.Y, 16)) if (q.Alive && !q.IsPlayer && q.Pose != Pose.Sleep && q.Gang < 0 && q.In == p.In && Sees(q, p)) { _seenPour = Time; Say(q, R.Pick(Asked), 5); Crime(p, Ev.Assault, $"{p.Name} was pouring kerosene {(p.In >= 0 ? "all over" : "along the wall of")} {NameOf(house)}.", 1500, p.X, p.Y, house.Owner, house.Id); break; } }
        foreach (var s in Slicks) if (s.Lit > 0 && s.In == p.In && Vector2.Distance(new(s.X, s.Y), at) < s.R + 0.5f && R.Chance(real * 0.35f)) { Alight(p, 6, p.Id); break; } if (Me.Can <= 0.01f && p.Inv[(int)G.Kerosene] <= 0) { Me.Can = 0; Toast("That was the last of the kerosene."); p.Weapon = G.Count; p.Drawn = false; }
    }
    static readonly string[] Doused = ["What the... is that kerosene?", "Hey! Are you out of your mind?", "Get that away from me!", "You trying to kill me?"];
    static readonly string[] Asked = ["What in God's name are you doing?", "Hey! That's kerosene!", "Put that can down!", "You there! Stop that!"];
    /// <summary>Kerosene on the ground runs together into one puddle where it can.</summary>
    public Slick Spill(Vector2 at, int inB, int level, float n, int by)
    {
        if (inB < 0 && (!InMap((int)at.X, (int)at.Y) || WaterD[Idx(at.X, at.Y)] > 0)) return null; Slick near = null; var bd = 0.34f; foreach (var s in Slicks) { if (s.In != inB || s.Level != level || s.N > 1.3f) continue; var d = Vector2.Distance(new(s.X, s.Y), at); if (d < bd) { bd = d; near = s; } }
        if (near == null) { if (Slicks.Count > 900) return null; Slicks.Add(near = new Slick { X = at.X, Y = at.Y, In = inB, Level = level }); } near.N += n; near.At = Time; near.By = by; return near;
    }

    /// <summary>One match, struck and held to whatever is in front.</summary>
    void StrikeOne(Person p)
    {
        if (p.Cooldown > 0 || Busy != null) return; if (Me.Sticks <= 0) { if (!Use(p.Inv, G.Matches, 1)) return; Me.Sticks = BoxFull; } Me.Sticks--; p.Cooldown = 0.8f; if (p.Riding < 0 && p.Driving < 0) p.Dir = Ctl.AimDir; Gesture(p, Gest.Lamp, 0.8f); Emit(Fxk.Match, p.X, p.Y); if (Me.Sticks <= 0 && p.Inv[(int)G.Matches] <= 0) { Toast("That was the last match."); p.Weapon = G.Count; p.Drawn = false; }
        if (p.In < 0) { var rain = RainAt(p.X, p.Y); if (R.Chance(rain * 0.9f)) { Toast("The rain puts the match out."); return; } if (Sky.Wind > 4 && R.Chance((Sky.Wind - 4) * 0.08f)) { Toast("The wind blows the match out."); return; } }
        if (p.Soaked > 0.1f) { Alight(p, 6, p.Id); return; } SetFire(p, p.Pos + Along(p.Dir) * 1.0f);
    }
    /// <summary>What is close enough to this spot to be lit, in the order anybody would mean it.</summary>
    bool SetFire(Person p, Vector2 at)
    {
        Person who = null; var bd = 1.15f; foreach (var q in PeopleNear(at.X, at.Y, 1.15f)) if (q != p && q.In == p.In && q.Level == p.Level && q.Aflame <= 0) { var d = Vector2.Distance(q.Pos, at) - (q.Soaked > 0 ? 0.5f : 0); if (d < bd) { bd = d; who = q; } }
        if (who != null && (who.Soaked > 0 || !Slicks.Exists(s => s.Lit <= 0 && s.In == p.In && s.Level == p.Level && Vector2.Distance(new(s.X, s.Y), at) < 1.2f))) { if (who.Soaked <= 0 && !R.Chance(who.Alive && who.Pose != Pose.Sleep ? 0.45f : 0.8f)) { if (who.Alive) { Say(who, "Hey! Watch it with that!", 3); React(who, p); } return false; } Burned(p, Ev.Fire, who.Alive ? $"{p.Name} set {who.Name} on fire {Where(who)}." : $"{p.Name} set fire to a dead body {Where(who)}.", who.Alive ? 7000 : 800, who.Pos, who.Id); if (who.Alive) { Alight(who, 7, p.Id); if (!who.IsPlayer) React(who, p); } else { who.Aflame = 12; who.FireBy = p.Id; _aflame.Add(who.Id); } return true; }
        Slick near = null; var sd = 1.5f; foreach (var s in Slicks) if (s.Lit <= 0 && s.In == p.In && s.Level == p.Level && Vector2.Distance(new(s.X, s.Y), at) - s.R is var d && d < sd) { sd = d; near = s; } if (near != null) { LightSlick(p, near); return true; }
        if (p.In >= 0)
        {
            var b = B(p.In); if (!Burns(b)) { Toast("There is nothing here that will burn."); return false; } var q = b.ToLocal(at.X, at.Y); int i = Math.Clamp((int)q.X, 0, b.W - 1), j = Math.Clamp((int)q.Y, 0, b.D - 1); var stuff = PlanOf(b).Items.Any(f => f.Level == p.Level && MathF.Abs(f.U - q.X) < f.W / 2 + 0.6f && MathF.Abs(f.V - q.Y) < f.D / 2 + 0.6f && f.Kind is not (Furn.Stove or Furn.Safe or Furn.Sink)); if (!stuff && !R.Chance(Timber(b) ? 0.35f : 0.12f)) { Toast("It smokes and goes out. It wants something that burns more easily."); return false; } Arson(p, b); Warm(b, p.Level, i, j, 0.58f, p.Id); return true;
        }
        foreach (var t in TreesNear(at.X, at.Y, 1.4f)) if (!t.Burnt && t.Fire <= 0 && (!t.Stump || t.Down)) { if (!R.Chance((t.Kind switch { 2 => 0.75f, 4 => 0.95f, 3 => 0.1f, _ => 0.45f }) * (0.25f + Dry(t.X, t.Y)))) { Toast(t.Kind == 3 ? "A cactus is mostly water." : "The bark smoulders and goes out. It is too green, or too damp."); return false; } Wild(p, t.X, t.Y); Torch(t, p.Id); return true; }
        if (WallAhead(p, p.Dir, 1.5f) is { } w) { var b = w.B; if (!Burns(b)) return false; if (!Timber(b)) { Toast($"{(b.Spec.Walls == Walls.Brick ? "Brick" : b.Spec.Walls == Walls.Adobe ? "Clay" : "Stone")} does not burn. The inside would."); return false; } var o = w.At(-0.6f); if (!R.Chance(0.22f + 0.5f * Dry(o.X, o.Y))) { Toast("It scorches the boards and goes out. Kerosene would help."); return false; } var q = b.ToLocal(o.X, o.Y); Arson(p, b); Warm(b, 0, (int)q.X, (int)q.Y, 0.54f, p.Id); return true; }
        if (Slicks.Exists(s => s.Lit > 0 && s.In == p.In && Vector2.Distance(new(s.X, s.Y), at) < s.R + 1)) return false; if (Ignite(at.X, at.Y, p.Id)) { Wild(p, at.X, at.Y); return true; } Toast(FuelAt(Idx(at.X, at.Y)) < 0.1f ? "There is nothing here that will burn." : "It is too damp to catch."); return false;
    }
    void LightSlick(Person p, Slick s) { s.Lit = 0.01f; s.By = p.Id; var b = B(s.In); if (b == null) foreach (var o in Slicks) if (o.In >= 0 && Vector2.Distance(B(o.In).DoorOut, new(s.X, s.Y)) < 25) { b = B(o.In); break; } b ??= BuildingsNear(s.X, s.Y, 1.4f).FirstOrDefault(Burns); if (b != null) Arson(p, b); else Wild(p, s.X, s.Y); }
    [JsonIgnore] readonly Dictionary<int, double> _arson = new();
    /// <summary>Setting a house on fire is a crime like any other: it takes a witness. One's own house is one's own affair, unless it stands in a town.</summary>
    void Arson(Person p, Building b)
    {
        if (_arson.TryGetValue(b.Id, out var at) && Time - at < 60) return; _arson[b.Id] = Time; var mine = b.Owner == p.Id; if (mine && TownAt(b.Center.X, b.Center.Y) == null) return; var folk = PeopleNear(b.Center.X, b.Center.Y, MathF.Max(b.W, b.D)).Any(q => q != p && q.Alive && q.In == b.Id); Burned(p, Ev.Fire, $"{p.Name} set fire to {(mine ? "their own house" : NameOf(b))}{(T(b.Town) is { } t ? $" in {t.Name}" : "")}{(folk ? " with people inside" : "")}.", mine ? 1500 : folk ? 9000 : 5000, p.Pos, b.Owner, b.Id);
    }
    /// <summary>A fire in the open is nobody's business until it is near somebody's house or crops.</summary>
    void Wild(Person p, float x, float y) { if (Time - _struck1 < 30) return; _struck1 = Time; var crop = PlotOf((int)x, (int)y, out _); var farm = crop == null ? null : B(crop.Farm); if (farm?.Biz != null && farm.Biz.Owner != p.Id) Burned(p, Ev.Fire, $"{p.Name} set fire to the fields of {farm.Biz.Name}.", 3500, p.Pos, farm.Biz.Owner, farm.Id); else if (TownAt(x, y) is { } t) Burned(p, Ev.Fire, $"{p.Name} started a fire on the edge of {t.Name}.", 1200, p.Pos); }
    void Burned(Person p, Ev kind, string text, long bounty, Vector2 at, int victim = -1, int place = -1) { _aggressor.Add(p.Id); Crime(p, kind, text, bounty, at.X, at.Y, victim, place); }

    /// <summary>An explosion sets alight what is there to burn.</summary>
    void Kindled(Vector3 at, int inB, int level, float k, int by)
    {
        foreach (var s in Slicks) if (s.Lit <= 0 && s.In == inB && Vector2.Distance(new(s.X, s.Y), new(at.X, at.Y)) < 5 * k) s.Lit = 0.01f; foreach (var p in PeopleNear(at.X, at.Y, 4 * k).ToList()) if (p.Alive && p.In == inB && (p.Soaked > 0 || R.Chance(0.12f))) Alight(p, 5, by);
        if (inB >= 0 && B(inB) is { } b) { if (Burns(b) && R.Chance(Timber(b) ? 0.4f : 0.2f)) { var q = b.ToLocal(at.X, at.Y); Warm(b, level, (int)MathF.Floor(q.X), (int)MathF.Floor(q.Y), 0.6f, by); } }
        else for (var i = 0; i < 5; i++) { var a = R.F(0, MathF.Tau); var r = R.F(1.5f, 4.5f) * k; if (R.Chance(0.45f)) Ignite(at.X + MathF.Cos(a) * r, at.Y + MathF.Sin(a) * r, by); }
    }

    // ------------------------------------------------------------------ and against it

    void FireOptions(Person p, Action<Act, string, int, float, float> add)
    {
        if (p.Aflame > 0) { add(Act.Roll, "Roll on the ground!", 0, p.X, p.Y); return; }
        if (HasFire) { Slick near = null; var bd = 1.6f; foreach (var s in Slicks) if (s.Lit <= 0 && s.In == p.In && s.Level == p.Level && Vector2.Distance(new(s.X, s.Y), p.Pos) is var d && d < bd) { bd = d; near = s; } if (near != null) add(Act.Ignite, "Light the kerosene", Slicks.IndexOf(near), near.X, near.Y); }
        if (Me.Bucket)
        {
            var b = BurningBy(p); if (b != null) add(Act.Douse, $"Throw the water on {NameOf(b)}", b.Id, p.X, p.Y); else if (p.In < 0 && Flare(p.X, p.Y, 4.5f) is { } f) add(Act.Douse, "Throw the water on the fire", -1, f.at.X, f.at.Y); else if (PeopleNear(p.X, p.Y, 3.5f).FirstOrDefault(q => q != p && q.Aflame > 0 && q.In == p.In) is { } q) add(Act.Douse, $"Throw the water over {q.Name}", -2 - q.Id, q.X, q.Y); else if (p.In < 0) add(Act.Bucket, "Empty the bucket", 1, p.X, p.Y);
        }
        else if (p.In < 0 && AnyFire && Fillable(p)) add(Act.Bucket, "Fill a bucket", 0, p.X, p.Y);
        if (p.In < 0 && p.Riding < 0 && Flare(p.X, p.Y, 2.2f) is { } g) add(Act.Beat, "Beat out the flames", 0, g.at.X, g.at.Y);
    }
    bool Fillable(Person p) => WaterBy(p.Pos, 3.2f) != null || Barrel(p) != null;
    Building Barrel(Person p) { foreach (var id in Ablaze) if (B(id) is { Ruined: false, Blaze: { Barrel: > 0 } } b && Vector2.Distance(b.ToWorld(b.W + 0.8f, 1.2f), p.Pos) < 2.6f) return b; return null; }
    /// <summary>A burning house near enough to reach with a bucket, from inside or out.</summary>
    Building BurningBy(Person p) { if (B(p.In) is { } i) return i.Blaze is { Hot: > 0 } ? i : null; foreach (var id in Ablaze) if (B(id) is { Ruined: false, Blaze: { Hot: > 0 } } b && b.Contains(p.X, p.Y, 4.2f)) return b; return null; }

    string FireAct(Option o)
    {
        var p = Player; switch (o.Act)
        {
            case Act.Roll: Begin(Act.Roll, 0, 4, "rolling on the ground"); return null;
            case Act.Beat: p.Dir = MathF.Atan2(o.Y - p.Y, o.X - p.X); Begin(Act.Beat, 0, 0.8f, "beating out the flames"); return null;
            case Act.Bucket: if (o.Id == 1) { Me.Bucket = false; Emit(Fxk.Splash, p.X, p.Y, HeightAt(p.X, p.Y) + 0.2f); return null; } Begin(Act.Bucket, 0, 1.3f, "filling a bucket"); return null;
            case Act.Douse: p.Dir = o.Id >= 0 && B(o.Id) is { } h && p.In < 0 ? MathF.Atan2(h.Center.Y - p.Y, h.Center.X - p.X) : MathF.Atan2(o.Y - p.Y, o.X - p.X); Begin(Act.Douse, o.Id, 0.5f, "throwing the water"); BusyX = o.X; BusyY = o.Y; return null;
            default: if (o.Id >= Slicks.Count || !HasFire) return null; if (Me.Sticks <= 0) { if (!Use(p.Inv, G.Matches, 1)) return null; Me.Sticks = BoxFull; } Me.Sticks--; p.Dir = MathF.Atan2(o.Y - p.Y, o.X - p.X); Gesture(p, Gest.Lamp, 0.8f); Emit(Fxk.Match, p.X, p.Y); if (p.In < 0 && R.Chance(RainAt(p.X, p.Y) * 0.9f)) return "The rain puts the match out."; if (p.Soaked > 0.1f) { Alight(p, 6, You); return null; } LightSlick(p, Slicks[o.Id]); return null;
        }
    }
    /// <summary>True while it goes on.</summary>
    bool FireLabour(Person p)
    {
        switch (Busy)
        {
            case Act.Roll: p.Pose = Pose.Crouch; return p.Aflame > 0 && BusyT < 12;
            case Act.Beat: p.Pose = Pose.Chop; if (BusyT < BusyNeed) return true; { var at = Flare(p.X, p.Y, 2.6f) is { } f ? f.at : p.Pos + Along(p.Dir); if (Stamp(at, 1.35f) > 0) Emit(Fxk.Thud, at.X, at.Y, HeightAt(at.X, at.Y), 0.2f); if (Flare(p.X, p.Y, 2.2f) is { } g) { p.Dir = MathF.Atan2(g.at.Y - p.Y, g.at.X - p.X); BusyT = 0; return true; } } return false;
            case Act.Bucket: p.Pose = Pose.Crouch; if (BusyT < BusyNeed) return true; if (WaterBy(p.Pos, 3.4f) == null && Barrel(p) is { } b) b.Blaze.Barrel--; Me.Bucket = true; Emit(Fxk.Splash, p.X, p.Y, HeightAt(p.X, p.Y) + 0.3f); return false;
            default:
            {
                p.Pose = Pose.Punch; if (BusyT < BusyNeed) return true; if (!Me.Bucket) return false; Me.Bucket = false; if (BusyId <= -2) { if (P(-2 - BusyId) is { } q) { q.Aflame = MathF.Min(q.Aflame, 0.3f); q.Soaked = 0; Emit(Fxk.Splash, q.X, q.Y, HeightAt(q.X, q.Y) + 1); q.With(You).Like = MathF.Min(1, q.LikeOf(You) + 0.5f); } return false; }
                if (BusyId == -1) { Emit(Fxk.Splash, BusyX, BusyY, HeightAt(BusyX, BusyY) + 0.4f); Stamp(new(BusyX, BusyY), 2.8f); return false; } if (B(BusyId) is not { Blaze: { } z } h) return false; var s = Seat(h, z, p.In == h.Id ? p.Pos + Along(p.Dir) : p.Pos, 0); if (s is not { } c) return false; Quench(h, c.l, c.i + 0.5f, c.j + 0.5f, 0.75f); z.Helped++; z.Helper = You; if (P(h.Owner) is { Alive: true, IsPlayer: false } own) own.With(You).Like = MathF.Min(1, own.LikeOf(You) + 0.03f); return false;
            }
        }
    }
    /// <summary>Whoever owns the place does not forget who stood in the line with a bucket.</summary>
    void Thank(Building b, Blaze z) { using var served = As(z.Helper); if (z.Helped < 2 || Ours(z.By)) return; var own = P(b.Owner ) ?? P(b.Biz?.Owner ?? -1); if (own is { Alive: true, IsPlayer: false }) { var n = Math.Min(own.Money / 5, 100 * Math.Min(8, z.Helped)); own.Money -= n; Player.Money += n; own.With(You).Like = MathF.Min(1, own.LikeOf(You) + 0.3f); Toast(n > 0 ? $"{own.Name} thanks you for the help, and gives you {Goods.Money(n)}." : $"{own.Name} thanks you for the help."); } else if (T(b.Town) is { } t && t.Treasury > 300) { t.Treasury -= 300; Player.Money += 300; Toast($"The town of {t.Name} thanks you: {Goods.Money(300)}."); } }
}
