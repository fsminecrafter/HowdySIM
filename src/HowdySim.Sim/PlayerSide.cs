using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>What the front end wants the player to do this tick.</summary>
public sealed class Controls
{
    public float MX, MY; public bool Run, Crouch, Surrender, Aim, Fire, FireOff, Reload; public int Head = -1; public float AimDir; public Vector2 AimAt;
    /// <summary>How high the thing under the pointer is, when the front end knows. Zero means level with the shoulder.</summary>
    public float AimZ;
    /// <summary>At the wheel: forward and back, left and right, and whether to steer by pointing where to go instead.</summary>
    public float Throttle, Steer; public bool Point;
}

public enum Act : byte { Talk, Mount, Dismount, Board, GetOff, Loot, Skin, Chop, Pick, Read, Work, Build, Deliver, PickUpOrder, Sleep, Trade, Force, Harvest, Stairs, Feed, Till, Doctor, Grave, Deposit, Bank, Cards, Round, Books, Plans, Posters, Freight, Ride, RobTrain, Arrest, HandOver, Smash, Climb, Fuse, Unplant, Wire, Join, Wind, Push, Grab, Order, Buck, Search, Fit, Furnish, Lodge, Key, Dial, Empty, Back, Don, Mirror, Shear, Barber, Stoke, Lamps, Deed, Land, Plow, Tend, Lead, Knife, Rail, Fodder, Switch, Current, Ignite, Roll, Bucket, Douse, Beat, Miles, Charter, Hall, Drink, Poker, Pack, Angle, Strike, Pan, Snip, Splice, Post, Coach, Shotgun, HoldUp, Strongbox, Bag, Purses, Rifle, Jobs, Dun, Bail, Unlock }
public readonly record struct Option(Act Act, string Label, int Id, float X, float Y);

/// <summary>
/// The player is person number 0 and lives by the same rules as everybody else. These are the things they can choose
/// to do; every one of them uses the same goods, money and witnesses the other townsfolk use.
/// </summary>
public sealed partial class World
{
       

    void TickPlayer(Person p)
    {
        Heed(); var c = Ctl; if (p.JailUntil > Time) { p.Pose = Pose.Sit; p.Food = Math.Max(p.Food, 0.35f); p.Rest = Math.Max(p.Rest, 0.7f); p.Fun = Math.Max(p.Fun, 0.15f); p.Company = Math.Max(p.Company, 0.15f); return; } if (p.JailAt >= 0) { p.JailAt = -1; p.JailUntil = -1; var jb = B(p.In); if (jb != null) { var q = jb.DoorOut; p.In = -1; p.X = p.LastX = q.X; p.Y = p.LastY = q.Y; } Toast("You are a free citizen again. Try to stay one."); }
        if (OnTrain(p) || OnCoach(p)) { Using = null; return; } TickPockets(p); Learn(p); if (AtCards(p)) { Using = null; return; }
        p.Surrender = c.Surrender ? 1.5f : Math.Max(0, p.Surrender - Dt); if (p.Surrender > 0) { p.Pose = Pose.HandsUp; p.Drawn = false; return; } if (_bed != null || p.Pose == Pose.Sleep) { if (!Live && _bed != null) Lead(); if (p.Pose == Pose.Sleep) Doze(p); if (_bed != null) return; }
        if (!Live) Lead(); var moving = Vel.LengthSquared() > 0.04f; if (p.Running && moving && p.Riding < 0 && p.Driving < 0) p.Rest = Math.Max(0, p.Rest - Dt * 0.00035f);
        if (Busy != null) { Labour(p); return; } // walking off puts an end to it
        var gun = p.Drawn && Goods.IsGun(p.Weapon); var firing = gun && !p.Reloading && p.PoseT < 0.6f && p.Pose != Pose.Punch; var aim = (c.Aim && p.Drawn || firing || Both && p.Drawn && (c.Fire || c.FireOff)) && !(p.Reloading && (!Both || OffLoading)) && p.Weapon != G.Count;
        p.Pose = p.Driving >= 0 ? Pose.Drive : p.Riding >= 0 ? aim && gun ? Pose.Aim : Pose.Ride : p.Pose == Pose.Punch && p.PoseT < 0.42f ? Pose.Punch : aim && gun ? Pose.Aim : c.Crouch ? Pose.Crouch : moving ? Pose.Walk : Pose.Stand;
        if (p.In < 0 && moving) Trail(p); if (p.In < 0) Peep(p); Traffic(p);
    }

    /// <summary>Can the player walk in at this door just now?</summary>
    public bool Welcome(Building b) => b.Project < 0 && !b.Ruined && !Locked(b);

    /// <summary>
    /// Takes the player a step further and tells how far that was. Far from the corner of a big map a place is only good to a
    /// centimetre, about as much as a step at two hundred pictures a second, so what the rounding swallows is kept for the next step.
    /// </summary>
    Vector2 Slide(Person p, Vector2 d, float r, float h)
    {
        var was = p.Pos; if (S <= 16384) { Slid(p, d, r, h); return p.Pos - was; } var old = _crumb; Slid(p, d + old, r, h); var left = d + old - (p.Pos - was); _crumb = new(MathF.Abs(left.X) < 0.02f ? left.X : 0, MathF.Abs(left.Y) < 0.02f ? left.Y : 0); return p.Pos - was + _crumb - old;
    }
    void Slid(Person p, Vector2 d, float r, float h)
    {
        bool InDoor(Building b, Vector2 q) => MathF.Abs(q.X - b.DoorU) < 0.62f && q.Y < 0.62f;
        bool Solid(float x, float y)
        {
            if (p.In >= 0) { var b = Buildings[p.In]; var q = b.ToLocal(x, y); return !(p.Level == 0 && InDoor(b, q)) && PlanOf(b).Blocked(p.Level, q.X, q.Y) && Gap(b, q, p.Level, 1.35f) < 0; } // what stood against a blown wall can be climbed over
            if (x < 2 || y < 2 || x > S - 3 || y > S - 3) return true; var bl = (Blk)Block[Idx(x, y)]; if ((bl & (Blk.Wall | Blk.Water | Blk.Fence)) == 0) return false;
            return (bl & Blk.Wall) == 0 || p.Riding >= 0 || p.Driving >= 0 || BuildingAt(x, y) is not { } w || (!InDoor(w, w.ToLocal(x, y)) || !Welcome(w)) && Gap(w, w.ToLocal(x, y), 0) < 0;
        }
        // where the middle of a body fits through a blown wall, its shoulders do too: a hole is measured with room for them
        bool Hole(float x, float y) { var w = p.In >= 0 ? Buildings[p.In] : p.Riding >= 0 || p.Driving >= 0 ? null : BuildingAt(x, y) ?? BuildingAt(x - r, y - r) ?? BuildingAt(x + r, y + r) ?? BuildingAt(x - r, y + r) ?? BuildingAt(x + r, y - r); return w is { Ruined: false, Harm.F: not null } && Gap(w, w.ToLocal(x, y), p.In >= 0 ? p.Level : 0, p.In >= 0 ? 1.35f : 0.62f) >= 0; }
        bool Free(float x, float y) => !Solid(x - r, y - r) && !Solid(x + r, y - r) && !Solid(x - r, y + r) && !Solid(x + r, y + r) || Hole(x, y);
        if (p.In >= 0 && Flight(p, d, h)) return;
        // a doorway draws in whoever is heading for it, so nobody has to hit it square
        if (p.Riding < 0 && p.Driving < 0)
        {
            var b = p.In >= 0 ? p.Level == 0 ? Buildings[p.In] : null : Doorway(p.Pos); if (b != null) { var q = b.ToLocal(p.X, p.Y); var to = b.ToLocal(p.X + d.X, p.Y + d.Y) - q; var du = b.DoorU - q.X; if (MathF.Abs(du) < 1.0f && (p.In < 0 ? q.Y is > -1.1f and < 0.7f && to.Y > MathF.Abs(to.X) * 0.6f && Welcome(b) : q.Y < 1.1f && to.Y < -MathF.Abs(to.X) * 0.6f)) { var pull = Math.Clamp(du, -2.6f * h, 2.6f * h); d += b.ToWorld(q.X + pull, q.Y) - p.Pos; } }
        }
        if (p.Riding < 0 && p.Driving < 0 && p.Level == 0 && (p.In >= 0 ? Buildings[p.In] : Ahead(p.Pos, d)) is { Ruined: false, Harm.F: { } torn } hit) d += Draw(hit, torn, p, d, h);
        var stuck = !Free(p.X, p.Y); if (stuck || Free(p.X + d.X, p.Y)) p.X += d.X; if (stuck || Free(p.X, p.Y + d.Y)) p.Y += d.Y;
        if (stuck && p.In >= 0)
        {
            // whoever finds a wardrobe set down on them may step out of it, but never through the outside wall
            var b = Buildings[p.In]; var q = b.ToLocal(p.X, p.Y); if (!(p.Level == 0 && InDoor(b, q)) && Gap(b, q, p.Level, 1.35f) < 0) { var at = b.ToWorld(Math.Clamp(q.X, 0.4f, b.W - 0.4f), Math.Clamp(q.Y, p.Level == 1 && PlanOf(b).Balcony ? -1.2f : 0.4f, b.D - 0.4f)); p.X = at.X; p.Y = at.Y; }
        }
        if (p.In < 0) foreach (var t in TreesNear(p.X, p.Y, 0.6f + r)) if (!t.Stump && t.Size > 0.4f) { var q = p.Pos - new Vector2(t.X, t.Y); var l = q.Length(); var m = 0.33f + r; if (l < m && l > 0.01f) { q = q / l * m; p.X = t.X + q.X; p.Y = t.Y + q.Y; } }
        if (p.In < 0) Round(p, r + 0.08f);
        // a hole in the wall is as good as a door
        if (p.Riding < 0 && p.Driving < 0) { var w = p.In >= 0 ? Buildings[p.In] : BuildingAt(p.X, p.Y); if (w is { Ruined: false, Harm.F: not null }) { var q = w.ToLocal(p.X, p.Y); if (p.In < 0 ? Gap(w, q, 0) >= 0 && q.X > 0.14f && q.Y > 0.14f && q.X < w.W - 0.14f && q.Y < w.D - 0.14f : (q.X < 0.02f || q.Y < 0.02f || q.X > w.W - 0.02f || q.Y > w.D - 0.02f) && Gap(w, q, p.Level) >= 0) { if (p.In < 0) { p.In = w.Id; p.Level = 0; } else { var far = p.Level * LevelH; p.In = -1; p.Level = 0; if (far > 0) Fall(p, far); } return; } } }
        // crossing the sill changes which side of the wall you are on and nothing else
        if (p.In >= 0) { var b = Buildings[p.In]; var q = b.ToLocal(p.X, p.Y); if (p.Level == 0 && q.Y < 0.04f && MathF.Abs(q.X - b.DoorU) < 0.8f) { p.In = -1; Emit(Fxk.Door, p.X, p.Y); } }
        else if (p.Riding < 0 && p.Driving < 0 && Doorway(p.Pos) is { } b) { var q = b.ToLocal(p.X, p.Y); if (q.Y > 0.14f && q.Y < 0.9f && MathF.Abs(q.X - b.DoorU) < 0.62f && Welcome(b)) { p.In = b.Id; p.Level = 0; Emit(Fxk.Door, p.X, p.Y); } }
    }
    /// <summary>The house one is about to walk into, if any.</summary>
    Building Ahead(Vector2 at, Vector2 d) { var l = d.Length(); if (l < 1e-5f) return null; d /= l; return BuildingAt(at.X + d.X * 0.5f, at.Y + d.Y * 0.5f) ?? BuildingAt(at.X + d.X, at.Y + d.Y); }
    /// <summary>A hole in a wall draws in whoever walks at the wall close beside it, as a doorway does.</summary>
    static Vector2 Draw(Building b, Fabric f, Person p, Vector2 d, float h)
    {
        var q = b.ToLocal(p.X, p.Y); var to = b.ToLocal(p.X + d.X, p.Y + d.Y) - q; if (to.LengthSquared() < 1e-9f) return default; var inside = p.In >= 0; if (!inside) to = -to;
        var side = MathF.Abs(to.Y) > MathF.Abs(to.X) * 1.7f ? to.Y < 0 ? 0 : 2 : MathF.Abs(to.X) > MathF.Abs(to.Y) * 1.7f ? to.X > 0 ? 1 : 3 : -1; if (side < 0) return default;
        var away = side switch { 0 => q.Y, 1 => b.W - q.X, 2 => b.D - q.Y, _ => q.X }; if (inside ? away > 1.1f : away is < -0.9f or > 0.3f) return default;
        var a = (side & 1) == 0 ? q.X : q.Y; if (a < 0 || a > Shell.Len(b, side) || f.Through(side, a, 0)) return default;
        for (var k = 1; k <= 7; k++) foreach (var s in stackalloc[] { -0.1f * k, 0.1f * k }) if (f.Through(side, a + s, 0)) { var go = Math.Clamp(s, -2.6f * h, 2.6f * h); return b.ToWorld(q.X + ((side & 1) == 0 ? go : 0), q.Y + ((side & 1) == 0 ? 0 : go)) - p.Pos; }
        return default;
    }
    /// <summary>Which wall has a hole big enough to walk through just here, or -1.</summary>
    static int Gap(Building b, Vector2 q, int level, float deep = 0.62f)
    {
        if (b.Harm?.F is not { } f) return -1; if (q.X < -0.6f || q.Y < -0.6f || q.X > b.W + 0.6f || q.Y > b.D + 0.6f) return -1; if (q.Y < deep && f.Through(0, q.X, level)) return 0; if (q.X > b.W - deep && f.Through(1, q.Y, level)) return 1; if (q.Y > b.D - deep && f.Through(2, q.X, level)) return 2; return q.X < deep && f.Through(3, q.Y, level) ? 3 : -1;
    }
    /// <summary>A flight of stairs is open at its two ends only, and whoever walks at one of them goes up or down it.</summary>
    bool Flight(Person p, Vector2 d, float h)
    {
        var b = Buildings[p.In]; var pl = PlanOf(b); if (pl.Levels < 2) return false; var q = b.ToLocal(p.X, p.Y); var to = b.ToLocal(p.X + d.X, p.Y + d.Y) - q; var off = MathF.Abs(q.X - Layout.StairU);
        if (!pl.OnStairs(q) && !(off < 0.8f && (p.Level < pl.Levels - 1 && q.Y <= pl.Foot && q.Y > pl.Foot - 0.45f && to.Y > MathF.Abs(to.X) * 0.5f || p.Level > 0 && q.Y >= pl.Head && q.Y < pl.Head + 0.45f && to.Y < -MathF.Abs(to.X) * 0.5f))) return false;
        const float lane = 0.33f; var u = q.X + to.X * 0.72f; u = Math.Clamp(u, MathF.Min(q.X + 3 * h, Layout.StairU - lane), MathF.Max(q.X - 3 * h, Layout.StairU + lane)); var v = q.Y + to.Y * 0.72f; if (pl.OnStairs(q) && p.Level == pl.Levels - 1) p.Level--; if (q.Y < pl.Head && v >= pl.Head) v = MathF.Max(v, pl.Head + 0.02f); else if (q.Y >= pl.Head && v < pl.Head) v = MathF.Min(v, pl.Head - 0.02f); var at = b.ToWorld(u, v); p.X = at.X; p.Y = at.Y;
        if (q.Y < pl.Head && v >= pl.Head) p.Level = Math.Min(p.Level + 1, pl.Levels - 1); else if (q.Y >= pl.Head && v < pl.Head) p.Level = Math.Max(0, p.Level - 1); return true;
    }
    /// <summary>The building whose door is within a step of here.</summary>
    Building Doorway(Vector2 at) { foreach (var id in Near(_bgrid, at.X, at.Y, 2)) { var b = Buildings[id]; var q = b.ToLocal(at.X, at.Y); if (MathF.Abs(q.X - b.DoorU) < 1.2f && q.Y is > -1.4f and < 1.0f) return b; } return null; }

    /// <summary>Shops lock up at night, and private houses are locked to strangers.</summary>
    public bool Locked(Building b)
    {
        var p = Player; if (b.Owner == p.Id || p.Home == b.Id || b.Biz?.Owner == p.Id || _forced.Contains(b.Id) || Me.RoomAt == b.Id && Me.RoomUntil >= Day || b.Harm is { Door: <= 0 }) return false; if (Barred.Count > 0 && Shut(b) || Curfew(b)) return true; if (b.Kind is BKind.Hideout or BKind.Barn) return false; if (b.Biz is { Closed: true }) return true; if (b.Kind is BKind.Church or BKind.Sheriff or BKind.Hotel or BKind.Boarding or BKind.Livery or BKind.Station) return false;
        if (b.Biz != null) return !Specs.Public(b.Kind) && !(Fronted(b.Kind) ? Staffed(b) : OpenNow(b)); foreach (var id in b.Folk) if (P(id) is { Alive: true } o && o.LikeOf(p.Id) > 0.25f) return false; return true;
    }

    /// <summary>The E key should do the likeliest thing: the bed or the cupboard one stands at comes before somebody across the room, and windows come last.</summary>
    void Arrange(List<Option> l, Person p, Building b)
    {
        float Off(Option o) => Vector2.Distance(p.Pos, new(o.X, o.Y)); var thing = float.MaxValue; foreach (var o in l) if (o.Act is Act.Sleep or Act.Search) thing = MathF.Min(thing, Off(o)); if (thing > 90) return; var mine = MyBed(b);
        int Rank(Option o) => o.Act switch { Act.Talk => Off(o) > MathF.Max(0.9f, thing - 0.2f) ? 3 : 0, Act.Sleep => mine ? 1 : 2, Act.Search => mine ? 2 : 1, Act.Smash or Act.Climb => 5, _ => l.IndexOf(o) == 0 ? 0 : 4 }; var sorted = l.OrderBy(Rank).ToList(); l.Clear(); l.AddRange(sorted);
    }

    static bool HasAxe(Person p) => p.Inv[(int)G.Tools] > 0 || p.Inv[(int)G.Broadaxe] > 0;
    void Swing(Person p)
    {
        p.Cooldown = p.Weapon == G.Broadaxe && p.Drawn ? 0.85f : 0.55f; p.PoseT = 0; p.Pose = Pose.Punch; var dir = Ctl.Aim ? Ctl.AimDir : p.Dir; var at = p.Pos + new Vector2(MathF.Cos(dir), MathF.Sin(dir)) * 1.0f; foreach (var q in PeopleNear(at.X, at.Y, 1.0f)) if (q != p && q.Alive && q.In == p.In && q.Level == p.Level) { var knife = p.Weapon == G.Knife && p.Drawn; var big = p.Weapon == G.Broadaxe && p.Drawn; var axe = Goods.Hews(p.Weapon) && p.Drawn; Emit(Fxk.Punch, q.X, q.Y); var first = q.FoeId != p.Id; Hurt(q, knife ? R.F(18, 34) : big ? R.F(46, 78) : axe ? R.F(24, 42) : R.F(6, 12), p.Id, knife ? "was knifed" : axe ? "was killed with an axe" : "was beaten to death"); Stumble(q); if (first && q.Alive && q.Bounty < 1500) { _aggressor.Add(p.Id); Crime(p, Ev.Assault, $"{p.Name} {(knife ? "pulled a knife on" : axe ? "took an axe to" : "struck")} {q.Name} {Where(q)}.", knife || axe ? 1600 : 500, q.X, q.Y, q.Id); } return; }
        foreach (var a in AnimalsNear(at.X, at.Y, 1.2f)) if (!a.Dead && a.Rider < 0) { a.Health -= p.Drawn && p.Weapon is G.Knife or G.Tools or G.Broadaxe ? p.Weapon == G.Broadaxe ? 40 : 18 : 6; if (a.Health <= 0) KillAnimal(a, p.Id); else Startle(a, p.X, p.Y); return; }
        Strike(p, dir);
    }

    // ------------------------------------------------------------------ what can be done right here

    public List<Option> Options()
    {
        var p = Player; var l = new List<Option>(); if (!p.Alive || p.JailUntil > Time) return l; void Add(Act a, string s, int id, float x, float y) => l.Add(new Option(a, s, id, x, y)); if (Busy == Act.Angle && _s.Line is { } line) { Add(Act.Strike, line.Bite ? "Strike!" : "Take the line in", 0, p.X, p.Y); return l; } if (TrainStop >= 0) { if (!Away && RideLeft() is var left && left > 45) Add(Act.Miles, $"Let the miles go by, {(left > 1440 * 1.5 ? $"{left / 1440:0.#} days" : left > 90 ? $"{left / 60:0} hours" : $"{left:0} minutes")} to {T(B(StopB[TrainStop])?.Town ?? -1)?.Name}", 0, p.X, p.Y); return l; }
        if (Me.Coach >= 0) { if (!Away && RideLeft() is var road && road > 45) Add(Act.Miles, $"Let the miles go by, {(road > 90 ? $"{road / 60:0} hours" : $"{road:0} minutes")} to {EndOf(StageBy(Me.Coach), Me.CoachTo)?.Name}", 0, p.X, p.Y); if (CartOf(StageBy(Me.Coach)) is { Speed: < 0.5f }) Add(Act.GetOff, "Climb down", -1, p.X, p.Y); return l; }
        if (p.Riding >= 0) { Add(Act.Dismount, "Dismount", p.Riding, p.X, p.Y); return l; } if (p.Driving >= 0) { Add(Act.GetOff, "Climb down", p.Driving, p.X, p.Y); DeliverOption(p, Add); return l; }
        FireOptions(p, Add); DrinkOption(p, Add); ChargeOptions(p, Add); HouseOptions(p, Add); Person near = null; var bd = 2.6f; foreach (var q in PeopleNear(p.X, p.Y, 2.6f)) { if (q == p || q.In != p.In || q.Level != p.Level) continue; var d = Vector2.Distance(q.Pos, p.Pos); if (d < 2.6f && Meetings.Count > 0 && Bespoken(q) is { } tryst && tryst.With == You) d = 0; /* whoever came to meet them goes before a bystander */ if (d < bd) { bd = d; near = q; } } if (near != null) { if (near.Alive) { if (near.Captor == You) { } else if (near.Bounty >= 300 && (near.Surrender > 0 || near.Health < 45 || near.Pose == Pose.Sleep || p.Drawn && Goods.IsGun(p.Weapon))) Add(Act.Arrest, $"Take {near.Name} in ({Goods.Money(near.Bounty)})", near.Id, near.X, near.Y); Add(Act.Talk, near.IsPlayer ? $"Trade with {near.Full}" : $"Talk to {(near.With(You).Met > 1 || near.Nick != null ? near.Full : Describe(near))}", near.Id, near.X, near.Y); } else Add(Act.Loot, near.Rot > Bones ? $"Search the bones of {near.Name}" : $"Go through {near.Name}'s pockets", near.Id, near.X, near.Y); }
        if (Captive() is { } cap && Buildings.Find(b => b.Kind == BKind.Sheriff && b.Done && (p.In == b.Id || p.In < 0 && Vector2.Distance(b.Front, p.Pos) < 9)) is { } cells) Add(Act.HandOver, $"Hand over {cap.Name} ({Goods.Money(cap.Bounty)})", cells.Id, p.X, p.Y);
        if (p.In >= 0)
        {
            var b = B(p.In); var pl = PlanOf(b); var q = b.ToLocal(p.X, p.Y); CellOptions(p, b, Add);
            foreach (var s in pl.Spots) { if (s.Level != p.Level || Vector2.Distance(new(s.U, s.V), q) > 1.9f) continue; var w = b.ToWorld(s.U, s.V); if (s.Kind == Spot.Bed && b.Kind != BKind.Doctor && !l.Exists(o => o.Act == Act.Sleep) && BedBy(p, 1.9f) != null) { Add(Act.Sleep, MyBed(b) ? "Go to bed" : Specs.IsHome(b.Kind) ? "Lie down in somebody else's bed" : "Lie down, though the bed is not paid for", b.Id, w.X, w.Y); break; } if (s.Kind == Spot.Customer && b.Biz is { Closed: false } && b.Spec.Sells.Length + (b.Kind == BKind.Station ? 1 : 0) > 0) { Add(Act.Trade, $"Trade at {b.Biz.Name}", b.Id, w.X, w.Y); if (p.Weapon != G.Count && Goods.IsGun(p.Weapon)) Add(Act.Till, "Hold up the till", b.Id, w.X, w.Y); break; } if (s.Kind == Spot.Work && p.Job == b.Id) { Add(Act.Work, "Work your shift", b.Id, w.X, w.Y); break; } }
            if (p.Level == 0 && b.Biz is { Closed: false } && Lets(b)) Add(Act.Lodge, b.Kind == BKind.Saloon ? "Ask about rooms, or stay a while" : "Look at the register", b.Id, p.X, p.Y);
            if (p.Level == 0 && b.Biz is { Closed: false } && b.Spec.Sells.Length > 0 && !l.Exists(o => o.Act == Act.Trade)) { Add(Act.Trade, $"Trade at {b.Biz.Name}", b.Id, p.X, p.Y); if (p.Weapon != G.Count && Goods.IsGun(p.Weapon)) Add(Act.Till, "Hold up the till", b.Id, p.X, p.Y); }
            if (b.Biz is { Closed: false } && p.Job == b.Id && !l.Exists(o => o.Act == Act.Work)) Add(Act.Work, "Work your shift", b.Id, p.X, p.Y); SearchOptions(p, b, Add); if (b.Kind == BKind.Barn) HerdOptions(p, Add); DropOptions(p, Add); MoreOptions(p, Add); DeliverOption(p, Add); if (MayFit(b)) Add(Act.Furnish, b.Own is { Count: 0 } ? "Furnish the house" : "Change the furniture", b.Id, p.X, p.Y); Arrange(l, p, b); return l;
        }
        foreach (var a in AnimalsNear(p.X, p.Y, 2.4f)) { if (a.Dead) { if (a.MeatLeft + a.HideLeft > 0) Add(Act.Skin, $"Dress the {Fauna.Of(a.Kind).Name}", a.Id, a.X, a.Y); } else if (a.Kind == Species.Horse && a.Rider < 0) Add(Act.Mount, a.Owner == You ? $"Mount {a.Name}" : a.Owner >= 0 || a.OwnerBiz >= 0 ? $"Steal {a.Name}" : $"Catch and mount {a.Name}", a.Id, a.X, a.Y); }
        foreach (var v in Vehicles) if (!v.Gone && v.Driver < 0 && v.Kind != VehicleKind.Coach && Vector2.Distance(new(v.X, v.Y), p.Pos) < 3.2f) Add(Act.Board, v.Kind == VehicleKind.Automobile ? v.Owner == You ? "Drive the automobile" : "Take the automobile" : v.Owner == You ? "Take the reins" : "Take the wagon", v.Id, v.X, v.Y);
        DropOptions(p, Add);
        foreach (var s in Signs) if (Vector2.Distance(new(s.X, s.Y), p.Pos) < 2.6f) { Add(Act.Read, "Read the signpost", s.Id, s.X, s.Y); break; } foreach (var m in Landmarks) if (Vector2.Distance(new(m.X, m.Y), p.Pos) < m.Size + 3) { Add(Act.Read, $"Look at {m.Name}", 10000 + m.Id, m.X, m.Y); break; } foreach (var g in Graves) if (Vector2.Distance(new(g.X, g.Y), p.Pos) < 1.8f) { Add(Act.Grave, "Read the headstone", Graves.IndexOf(g), g.X, g.Y); break; }
        foreach (var b in BuildingsNear(p.X, p.Y, 3.4f)) { if (b.Project >= 0) { var pr = Projects[b.Project]; if (pr.Payer == You || pr.Player) { var miss = Missing(pr, b, p); if (miss > 0) Add(Act.Deposit, "Put materials on the site", pr.Id, p.X, p.Y); } if (!pr.Short(b.Stock)) Add(Act.Build, pr.Why == "down" ? "Take it down, board by board" : pr.Player ? "Build" : "Lend a hand building (paid)", pr.Id, p.X, p.Y); } else if (Locked(b) && Vector2.Distance(b.DoorOut, p.Pos) < 1.6f) Add(Act.Force, b.Biz is { Closed: true } ? "Break into the empty building" : Notice(b) is { } card ? $"Force the door ({char.ToLowerInvariant(card[0])}{card[1..]})" : "Force the door", b.Id, b.DoorOut.X, b.DoorOut.Y); }
        Tree tr = null; foreach (var t in TreesNear(p.X, p.Y, 1.9f)) if (!t.Stump && t.Size > 0.35f) { tr = t; break; } if (tr != null && HasAxe(p)) Add(Act.Chop, "Fell this tree", tr.Id, tr.X, tr.Y); if (HasAxe(p)) foreach (var t in TreesNear(p.X, p.Y, 9)) if (t.Down && ToTrunk(t, p.Pos) < 1.5f && !_toppling.Exists(q => q.tree == t.Id)) { Add(Act.Buck, $"Cut the trunk into logs ({t.Logs})", t.Id, p.X, p.Y); break; }
        foreach (var f in Fields) { if (f.Farm < 0 || p.X < f.X0 - 1 || p.Y < f.Y0 - 1 || p.X > f.X0 + f.NX * 2 + 1 || p.Y > f.Y0 + f.NY * 2 + 1) continue; for (var i = 0; i < f.N; i++) if (f.State[i] == 1 && f.Growth[i] >= 1 && Vector2.Distance(f.PlotPos(i), p.Pos) < 1.7f) { Add(Act.Harvest, Buildings[f.Farm].Biz.Owner == You ? $"Harvest {f.Crop.ToString().ToLowerInvariant()}" : $"Steal {f.Crop.ToString().ToLowerInvariant()}", f.Id * 10000 + i, p.X, p.Y); break; } }
        HerdOptions(p, Add); MoreOptions(p, Add); DeliverOption(p, Add); FieldOptions(p, Add); WaterOptions(p, Add); return l;
    }

    void DeliverOption(Person p, Action<Act, string, int, float, float> add)
    {
        if (HaulBy(Me.HaulId) is not { } h) return; var from = B(h.From); var to = B(h.To); if (h.State == HaulState.Taken && (p.In == from.Id || p.In < 0 && Vector2.Distance(p.Pos, from.Front) < 9)) add(Act.PickUpOrder, $"Load {h.Qty} {Goods.Name(h.Good).ToLowerInvariant()}", h.Id, p.X, p.Y); else if (h.State == HaulState.Carried && (p.In == to.Id || p.In < 0 && Vector2.Distance(p.Pos, to.Front) < 9)) add(Act.Deliver, $"Deliver {Goods.Name(h.Good).ToLowerInvariant()} to {NameOf(to)}", h.Id, p.X, p.Y);
    }
    static int Missing(Project pr, Building b, Person p) { var n = 0; for (var i = 0; i < Goods.N; i++) if (pr.Need[i] > 0) n += Math.Min(p.Inv[i], Math.Max(0, pr.Need[i] - pr.Used[i] - b.Stock[i])); return n; }
    public string Describe(Person q) { if (RankOf(q) is { } rank) return "the " + rank; var s = SlotOf(q); var age = q.Age(Day); var who = age < 13 ? q.Female ? "the girl" : "the boy" : age > 62 ? q.Female ? "the old woman" : "the old man" : q.Female ? "the woman" : "the man"; return s != null ? $"the {Specs.TradeName(s.Trade)}" : who; }

    /// <summary>Carries out an option. Returns text to show in a reading panel, or null.</summary>
    public string Perform(Option o)
    {
        var p = Player;
        switch (o.Act)
        {
            case Act.Drink: Gesture(p, Gest.Drink, 2.2f); p.Pose = Pose.Crouch; p.PoseT = 0; p.Dry = 0; Emit(Fxk.Splash, p.X, p.Y, HeightAt(p.X, p.Y) + 0.2f); return null; case Act.Ignite or Act.Roll or Act.Bucket or Act.Douse or Act.Beat: return FireAct(o); case Act.Stoke: return Stoke(p, B(o.Id)); case Act.Lamps: return Lamps(p, B(o.Id)); case Act.Dismount: Dismount(p); return null; case Act.GetOff: if (Me.Coach >= 0) { if (StageBy(Me.Coach) is { } coach && CartOf(coach) is { } cart) StepDown(p, coach, cart); Me.Coach = -1; return null; } LeaveWagon(p); return null; case Act.Stairs: p.Level = Math.Clamp(p.Level + o.Id, 0, PlanOf(B(p.In)).Levels - 1); return null;
            case Act.Mount: { var a = An(o.Id); if (a == null || a.Dead) return null; if (a.Owner != You && (Other(a.Owner) || a.OwnerBiz >= 0)) { var who = P(a.Owner)?.Name ?? B(a.OwnerBiz)?.Biz?.Name; if (P(a.Owner) is { } ow) ow.Horse = -1; a.Owner = You; a.OwnerBiz = -1; Crime(p, Ev.Theft, $"{p.Name} stole {a.Name}, a horse belonging to {who}.", 5000, p.X, p.Y, -1); } a.Owner = You; p.Horse = a.Id; Mount(p, a); return null; }
            case Act.Board: { var v = Vehicles[o.Id]; BoardWagon(p, v); if (v.Owner != You) { Crime(p, Ev.Theft, $"{p.Name} drove off with {(v.Kind == VehicleKind.Automobile ? "an automobile" : "a freight wagon")} that was not theirs.", v.Kind == VehicleKind.Automobile ? 9000 : 3500, p.X, p.Y, v.Owner, v.Biz); } return null; }
            case Act.Search: Rummaging = null; Begin(o.Act, o.Id, MyPlace(B(p.In)) ? 0.8f : 2.6f, "searching"); return null; case Act.Loot: Begin(o.Act, o.Id, 3, "searching"); return null; case Act.Skin: Begin(o.Act, o.Id, 8, "dressing the carcass"); return null; case Act.Buck: Begin(o.Act, o.Id, BuckTime(Trees[o.Id]), "cutting up the trunk"); return null; case Act.Chop: Begin(o.Act, o.Id, 14 * Math.Max(0.4f, Trees[o.Id].Size) * (p.Weapon == G.Broadaxe ? 0.7f : 1), "felling"); return null; case Act.Harvest: Begin(o.Act, o.Id, 2.5f, "cutting"); return null; case Act.Force: Begin(o.Act, o.Id, 6, "working the lock"); return null; case Act.Work: Begin(o.Act, o.Id, 1e9f, "working"); return null; case Act.Build: Begin(o.Act, o.Id, 1e9f, "building"); return null;
            case Act.Don: { var d = Drops[o.Id]; if (d.Gone) return null; var (cut, tint) = (p.Hat, p.HatColor); TakeHat(p, d); if (cut > 0) { Lay(G.Hat, 1, d.X, d.Y, d.In, d.Level, 0, p.Dir, cut | tint << 8).Born = Time; _hats = null; } Emit(Fxk.Cloth, p.X, p.Y); Changed(p); if (P(d.Whose) is { Alive: true, IsPlayer: false } o1 && Vector2.Distance(o1.Pos, p.Pos) < 14 && o1.In == p.In) { o1.With(You).Like -= 0.06f; Say(o1, R.Pick(new[] { "That is my hat!", "I'll have that back, if you please.", "Hey. My hat." })); } return null; }
            case Act.Pick: { var d = Drops[o.Id]; if (d.Gone) return null; d.Gone = true; p.Money += d.Money; d.Money = 0; if (d.N > 0) { var n = Math.Min(d.N, Room(d.Good)); p.Inv[(int)d.Good] += n; d.N -= n; if (Garb.Is(d.Good) && d.Look > 0) { Tidy(); if (Me.Closet.FindLast(r => r.Good == d.Good) is { } mine) { mine.Cut = (byte)(d.Look & 255); mine.Tint = (byte)(d.Look >> 8); } } if (d.N > 0) { d.Gone = false; if (n == 0) return NoRoom(d.Good); } } Emit(Fxk.Coin, p.X, p.Y); return null; }
            case Act.Plow: Begin(o.Act, o.Id, Fields[o.Id / 10000].State[o.Id % 10000] == 2 ? 5 : 2, Fields[o.Id / 10000].State[o.Id % 10000] == 2 ? "breaking the sod" : "sowing"); return null; case Act.Tend: Begin(o.Act, o.Id, An(o.Id) is { } beast ? TendTime(beast) * 0.8f : 1, "busy with the animal"); return null; case Act.Knife: Begin(o.Act, o.Id, 1.2f, "butchering"); return null; case Act.Fodder: Begin(o.Act, o.Id, 4, "forking out feed"); return null; case Act.Rail: Begin(o.Act, o.Id, 1e9f, "fencing"); return null; case Act.Switch: Toast(ThrowSwitch(p, B(o.Id))); return null; case Act.Current: Toast(AskForLight(B(o.Id))); return null; case Act.Deed: Toast(BuyField(Fields[o.Id])); return null;
            case Act.Lead: { var d = Droves[o.Id]; if (d.State != 0) return null; Lead(d, p); Toast($"They fall in behind you. {(B(d.To).Kind == BKind.Station ? "Walk them to the depot." : "Walk them home, and not too fast.")}"); return null; }
            case Act.Read: if (o.Id >= 10000) { var m = Landmarks[o.Id - 10000]; return $"{m.Name}\n{m.Story}"; } return string.Join("\n", Signs[o.Id].Lines.Select((x, i) => $"{Compass(Signs[o.Id].Dirs[i])}  {x}"));
            case Act.Grave: { var g = Graves[o.Id]; var d = P(g.Person); return $"{d.Name}\n{Cal.Year(d.BornDay)} - {Cal.Year(d.DiedDay)}\n{g.Epitaph}"; }
            case Act.PickUpOrder: { var h = HaulBy(o.Id); var kg = h.Qty * Goods.Of(h.Good).Weight; if (p.Driving < 0 && kg > 90) return $"{h.Qty} {Goods.Name(h.Good).ToLowerInvariant()} weighs {(int)kg} kilos. You will need a wagon."; if (TakeCargo(h, p.Driving >= 0 ? Vehicles[p.Driving].Cargo : p.Inv)) Toast($"Loaded. Take it to {NameOf(B(h.To))} in {T(B(h.To).Town)?.Name}."); else { Me.HaulId = -1; Toast("There was nothing left to load."); } return null; }
            case Act.Deliver: { var h = HaulBy(o.Id); var src = p.Driving >= 0 && Vehicles[p.Driving].Cargo[(int)h.Good] > 0 ? Vehicles[p.Driving].Cargo : p.Inv; if (src[(int)h.Good] < h.Qty) return "You do not have the whole load with you."; var fee = GiveCargo(h, src); p.Money += fee; Me.HaulId = -1; Me.Hauled++; Toast($"Delivered. You are paid {Goods.Money(fee)}."); Emit(Fxk.Coin, p.X, p.Y); foreach (var s in B(h.To).Biz?.Slots ?? []) if (P(s.Worker) is { } w) Know(p, w, 0.06f, 0.05f); if (P(B(h.To).Biz?.Owner ?? -1) is { } boss) Recollect(boss, Dent.Work, $"hauled {Goods.Name(h.Good).ToLowerInvariant()} for @", 0.12f); return null; }
            case Act.Deposit: { var pr = Projects[o.Id]; var b = B(pr.Building); for (var i = 0; i < Goods.N; i++) if (pr.Need[i] > 0) Move(p.Inv, b.Stock, (G)i, Math.Min(p.Inv[i], Math.Max(0, pr.Need[i] - pr.Used[i] - b.Stock[i]))); b.MeshVersion++; return null; }
            case Act.Fuse or Act.Unplant or Act.Wire or Act.Join or Act.Wind or Act.Push: ChargeAct(o.Act, o.Id); return null; case Act.Smash or Act.Climb or Act.Grab or Act.Order: return HouseAct(o); case Act.Till: HoldUp(B(o.Id)); return null; case Act.Key: Swing(B(o.Id), true); return null; case Act.Bail: return Bail(p, P(o.Id)); case Act.Unlock: return Unlock(p, P(o.Id)); case Act.Empty: Begin(Act.Empty, o.Id, 14, "filling the bag"); return null; case Act.Arrest: return Collar(P(o.Id)); case Act.HandOver: if (Captive() is { } held) { Say(held, R.Pick(new[] { "This isn't over.", "You'll hear from me.", "How much did they give you?" }), 4); Jail(held, p, B(o.Id)); } return null; default: return PerformMore(o);
        }
    }
    public static string Compass(float a) { string[] n = ["E", "SE", "S", "SW", "W", "NW", "N", "NE"]; return n[(int)MathF.Round((a % MathF.Tau + MathF.Tau) % MathF.Tau / MathF.Tau * 8) % 8]; }

    void Begin(Act a, int id, float need, string text) { Busy = a; BusyId = id; BusyT = 0; BusyNeed = need; BusyText = text; }
    void Labour(Person p)
    {
        BusyT += Dt; p.PoseT += 0;
        switch (Busy)
        {
            case Act.Snip or Act.Splice: WireLabour(p); return; case Act.Unlock: UnlockStep(p); return; case Act.Strongbox: BoxLabour(p); return; case Act.Angle: AngleStep(p); return; case Act.Pan: PanStep(p); return; case Act.Roll or Act.Bucket or Act.Douse or Act.Beat: if (FireLabour(p)) return; break; case Act.Search: SearchStep(p); return; case Act.Shear: ShearStep(p); return; case Act.Fit: FitStep(p); return; case Act.Empty: EmptyStep(p); return;
            case Act.Loot: p.Pose = Pose.Crouch; if (BusyT < BusyNeed) return; { var d = P(BusyId); if (d.Calling == Trade.Banker && Find(d.Town, BKind.Bank) is { } kb && !Me.Keys.Contains(kb.Id)) { Me.Keys.Add(kb.Id); Toast($"A key on a chain: the strongroom of {NameOf(kb)}."); } var got = Fleece(d, d.Money); p.Money += got; var left = d.Money > 0; var worn = Strip(d, p); var any = false; for (var i = 0; i < Goods.N; i++) if (d.Inv[i] > 0 && Pocket(d.Inv, (G)i, d.Inv[i]) > 0) any = true; if (p.Weapon == G.Count) foreach (var g in Goods.Guns) if (p.Inv[(int)g] > 0) p.Weapon = g; Toast(worn != null ? $"You find {(got > 0 ? Goods.Money(got) + " and " : "")}{worn}{(any ? ", with a few belongings" : "")}." : got > 0 || any ? $"You find {Goods.Money(got)}{(any ? " and a few belongings" : "")}." : left ? $"You have had your {Goods.Money(MostOff)} off {d.First}. The rest is for the next of kin." : "Nothing. Somebody got here first."); if (left && got > 0) Toast($"The rest stays where it is. {Goods.Money(MostOff)} is the most you take off anybody."); if (d.Gang < 0) Crime(p, Ev.Theft, $"{p.Name} was seen robbing the body of {d.Name}.", 800, p.X, p.Y, -1); } break;
            case Act.Skin: p.Pose = Pose.Crouch; if (BusyT < BusyNeed) return; if (An(BusyId) is { } a) { Bagged(a); Make(p.Inv, G.Meat, a.MeatLeft); Make(p.Inv, G.Hide, a.HideLeft); Toast($"You take {a.MeatLeft} cuts of meat and {a.HideLeft} {(a.HideLeft == 1 ? "hide" : "hides")}."); Boned(a); } break;
            case Act.Chop: p.Pose = Pose.Chop; { var t = Trees[BusyId]; p.Dir = MathF.Atan2(t.Y - p.Y, t.X - p.X); if ((int)(BusyT * 1.1f) != (int)((BusyT - Dt) * 1.1f)) Emit(Fxk.Chop, t.X, t.Y); if (BusyT < BusyNeed) return; Topple(t, p.Dir, p.Id); Toast(t.Down ? "It is coming down. Cut up the trunk for the logs." : "It is down."); } break;
            case Act.Buck: p.Pose = Pose.Chop; { var t = Trees[BusyId]; if (!t.Down) { Busy = null; return; } var on = Trunk(t, t.Cut); p.Dir = MathF.Atan2(on.Y - p.Y, on.X - p.X); if ((int)(BusyT * 1.2f) != (int)((BusyT - Dt) * 1.2f)) Emit(Fxk.Chop, on.X, on.Y); t.Cut = MathF.Min(0.99f, BusyT / BusyNeed); if (BusyT < BusyNeed) return; var n = t.Logs; CutUp(t, p.Inv); Toast($"{n} {(n == 1 ? "log" : "logs")}."); } break;
            case Act.Harvest: p.Pose = Pose.Crouch; if (BusyT < BusyNeed) return; { var f = Fields[BusyId / 10000]; var i = BusyId % 10000; var b = B(f.Farm); if (f.State[i] == 1) { Make(p.Inv, GoodOf(f.Crop), Math.Max(1, (int)(YieldOf(f.Crop) * f.Health[i]))); f.State[i] = 0; f.Growth[i] = 0; if (b.Biz.Owner != You) Crime(p, Ev.Theft, $"{p.Name} was seen helping themselves to {b.Biz.Name}'s crop.", 200, p.X, p.Y, -1, b.Id); } } break;
            case Act.Plow: p.Pose = Fields[BusyId / 10000].State[BusyId % 10000] == 2 ? Pose.Dig : Pose.Sow; if (BusyT < BusyNeed) return; if (!PlowDone(p, BusyId)) Toast("There is no seed left, and no money for more."); break;
            case Act.Tend: { if (An(BusyId) is not { Dead: false } beast) break; Hold(beast); p.Dir = MathF.Atan2(beast.Y - p.Y, beast.X - p.X); p.Pose = Pose.Crouch; if (BusyT < BusyNeed) return; Toast(Tend(p, beast)); } break;
            case Act.Knife: { if (An(BusyId) is not { Dead: false } beast) break; Hold(beast); p.Pose = Pose.Crouch; if (BusyT < BusyNeed) return; Emit(Fxk.Blood, beast.X, beast.Y, 0.6f); KillAnimal(beast, p.Id); } break;
            case Act.Fodder: { var n = Pens[BusyId]; p.Pose = Pose.Dig; if (BusyT < BusyNeed) return; if (B(n.Farm) is { } b) Foddered(n, b); } break;
            case Act.Rail: { p.Pose = Pose.Hammer; if ((int)(BusyT / 0.6f) == (int)((BusyT - Dt) / 0.6f)) return; if (!RailUp(p, BusyId)) break; } return;
            case Act.Force: p.Pose = Pose.Crouch; if (BusyT < BusyNeed) return; _forced.Add(BusyId); Emit(Fxk.Shatter, p.X, p.Y); { var b = B(BusyId); if (b.Biz is not { Closed: true }) Crime(p, Ev.Theft, $"{p.Name} broke into {NameOf(b)}.", 1200, p.X, p.Y, -1, b.Id); } break;
            case Act.Work: { var b = B(BusyId); var s = SlotOf(p); if (b?.Biz == null || s == null || p.In != b.Id || p.Rest < 0.05f || p.Food < 0.05f) { Busy = null; return; } p.Pose = Pose.Work; p.DoingWork(this, b); Produce(b, p, Dt); Me.WorkedMinutes++; if (Me.WorkedMinutes % 600 == 0) { var pay = Math.Max(1, (long)(s.Wage / 9f)); if (b.Biz.Owner == -1 && T(b.Town) is { } t && t.Treasury >= pay) t.Treasury -= pay; else if (b.Biz.Till >= pay) b.Biz.Till -= pay; else { Toast("The till is empty. No pay today."); Busy = null; return; } p.Money += pay; Emit(Fxk.Coin, p.X, p.Y); } return; }
            case Act.Build: { var pr = Projects[BusyId]; p.Pose = Pose.Hammer; if ((int)BusyT != (int)(BusyT - Dt)) Emit(Fxk.Hammer, p.X, p.Y); var had = pr.Budget; if (!BuildWork(pr, Dt * 3f, null)) { Busy = null; if (!pr.Done) Toast("Nothing more can be done until more materials arrive."); return; } if (!pr.Player && Me.WorkedMinutes++ % 100 == 99 && pr.Budget > 8) { pr.Budget -= 8; p.Money += 8; } if (pr.Done) Busy = null; return; }
        }
        Busy = null;
    }

    // ------------------------------------------------------------------ dealings

    public void HoldUp(Building b)
    {
        var p = Player; if (b?.Biz == null || !Goods.IsGun(p.Weapon)) return; if (b.Kind == BKind.Bank) { StartRaid(b); return; } p.Drawn = true; var fought = false; foreach (var q in PeopleNear(p.X, p.Y, 14)) if (q != p && q.In == b.Id && q.Alive) { if (q.Brave > 0.7f && Armed(q)) { React(q, p); fought = true; } else { AbortHauls(q); q.Plan.Clear(); q.Surrender = 14; Say(q, "Don't shoot! Take it!"); } }
        var take = b.Biz.Till * (b.Kind == BKind.Bank ? 4 : 7) / 10; b.Biz.Till -= take; p.Money += take; Me.Robberies++; _aggressor.Add(You); Emit(Fxk.Coin, p.X, p.Y); Toast($"You clear {Goods.Money(take)} out of the till.{(fought ? " Not everyone is standing still for it." : "")}"); Crime(p, Ev.ShopRobbery, $"{p.Name} held up {b.Biz.Name} in {T(b.Town)?.Name} and got away with {Goods.Money(take)}.", 6000, p.X, p.Y, -1, b.Id);
    }

    /// <summary>The most cash the player ever gets off one person, however it is done and however often. What they carry beyond that stays with them, and goes to their family when they are buried.</summary>
    public const long MostOff = 3000;
    /// <summary>Takes up to so many cents off somebody, within that limit. The caller puts them where they go.</summary>
    long Fleece(Person q, long want) { var n = Math.Max(0, Math.Min(Math.Min(want, q.Money), MostOff - Had(q))); q.Money -= n; Had(q) += n; return n; }

    /// <summary>Point a gun at somebody and ask for their money.</summary>
    public string Threaten(Person q)
    {
        var p = Player; _aggressor.Add(You); p.Drawn = true; var nerve = q.Brave + (Armed(q) ? 0.3f : -0.35f) - q.With(You).Fear * 0.3f + R.Gauss() * 0.1f; if (!Goods.IsGun(p.Weapon)) nerve += 0.35f; if (nerve > 0.78f) { Crime(p, Ev.Robbery, $"{p.Name} tried to rob {q.Name} {Where(q)} and got a fight instead.", 1800, q.X, q.Y, q.Id); React(q, p); return "You picked the wrong one, friend."; }
        if (SlotOf(q)?.Trade == Trade.Banker && !Me.Keys.Contains(q.Job)) { Me.Keys.Add(q.Job); Toast($"You take the key to the strongroom of {NameOf(B(q.Job))} off them."); }
        var had = Had(q) > 0; var take = Fleece(q, q.Money * 8 / 10); p.Money += take; var worn = Strip(q, p); q.Surrender = 9; AbortHauls(q); q.Plan.Clear(); if (!Faceless(q)) { q.With(You).Fear = 1; q.With(You).Like = -0.9f; } Me.Robberies++; Emit(Fxk.Coin, p.X, p.Y); Crime(p, Ev.Robbery, $"{p.Name} {(take > 0 ? $"robbed {q.Name} of {Goods.Money(take)}" : $"held {q.Name} up")} {Where(q)}.", 2600, q.X, q.Y, q.Id); if (Had(q) >= MostOff && q.Money > 0) Toast($"{Goods.Money(MostOff)} is the most you take off anybody."); if (take <= 0) return worn != null ? $"Please... {worn}. You've had my money." : had ? "You've had all you're getting from me." : "I haven't a cent on me, I swear."; return worn != null ? $"Please... {Goods.Money(take)}, and {worn}. {(q.Money > 0 ? "Leave me the rest, I beg you." : "That's everything.")}" : q.Money > 0 ? $"Please... here, {Goods.Money(take)}. Leave me the rest." : $"Please... {Goods.Money(take)} is all I have.";
    }

    public bool Pickpocket(Person q) { var p = Player; var ok = R.Chance(0.35f + 0.05f * Able(Knack.Stealth) + (Ctl.Crouch ? 0.25f : 0) + q.Drunk * 0.4f + (q.Pose == Pose.Sleep ? 0.4f : 0)); if (ok) { Practise(Knack.Stealth, 5); var t = Math.Max(1, q.Money * R.I(10, 45) / 100); t = Fleece(q, t); p.Money += t; G gem = G.Count; foreach (var g in Goods.Prizes) if (q.Inv[(int)g] > 0 && R.Chance(0.45f)) gem = g; if (gem != G.Count) Move(q.Inv, p.Inv, gem, 1); Toast(t <= 0 ? gem != G.Count ? $"You lift {Some(gem, 1)}." : q.Money > 0 ? $"You have had your {Goods.Money(MostOff)} off {q.First} already." : "Empty pockets." : gem != G.Count ? $"You lift {Goods.Money(t)} and {Some(gem, 1)}." : $"You lift {Goods.Money(t)}."); if (t > 0 || gem != G.Count) Emit(Fxk.Coin, p.X, p.Y); } else { Crime(p, Ev.Theft, $"{p.Name} was caught with a hand in {q.Name}'s pocket.", 700, q.X, q.Y, q.Id); Say(q, "Thief!"); React(q, p); } return ok; }
    public bool Shoplift(Building b, G g) { var p = Player; if (Free(b, g) <= 0 || Room(g) <= 0) return false; Move(b.Stock, p.Inv, g, 1); var seen = false; foreach (var q in PeopleNear(p.X, p.Y, 12)) if (q.In == p.In && q != p && q.Alive && q.Pose != Pose.Sleep && R.Chance(0.3f * Knacks.Notice(Able(Knack.Stealth)))) seen = true; if (!seen) Practise(Knack.Stealth, 2); if (seen) Crime(p, Ev.Theft, $"{p.Name} was caught stealing {Goods.Name(g).ToLowerInvariant()} from {b.Biz.Name}.", 300 + Goods.Of(g).Price, p.X, p.Y, -1, b.Id); return seen; }

    public string BuyHorse(Building b) { var p = Player; if (HorseForSale(b) is not { } h) return "There is no horse for sale just now."; if (p.Money < HorsePrice) return "You cannot afford a horse."; p.Money -= HorsePrice; Earn(b, HorsePrice); h.OwnerBiz = -1; h.Owner = You; if (An(p.Horse) is { } old && !old.Dead) old.Owner = You; p.Horse = h.Id; h.Mood = Mood.Tethered; var f = b.Front; h.X = h.LastX = f.X; h.Y = h.LastY = f.Y; return $"{h.Name} is yours, tethered out front."; }
    public string RentRoom(Building b) { var l = Register(b); var i = l.FindIndex(q => q.Guest == You); if (i < 0) i = l.FindIndex(q => q.Guest < 0 && !q.Front); if (i < 0) i = l.FindIndex(q => q.Guest < 0); if (i < 0) return "There is not a bed to be had in the house tonight."; var c = l[i].Price; if (Lodge(b, l[i].Bed, 1) is { } no) return no; return $"You have a room upstairs until tomorrow night, for {Goods.Money(c)}."; }
    public string TakeJob(Building b, Slot s) { var p = Player; if (P(s.Worker) is { Alive: true } has) return has == p ? "You already work there." : "The place is taken."; if (p.Bounty > 1500) return "Nobody hires a wanted man."; if (p.Skill[(int)s.Trade] < s.MinSkill * 0.6f) return $"You don't know enough to be a {Specs.TradeName(s.Trade)}."; Hire(b, s, p); return $"You are hired as {Specs.TradeName(s.Trade)} at {b.Biz.Name}, {Goods.Money(s.Wage)} a day. Work at your station whenever you please."; }
    public string PayOff() { var p = Player; var t = TownAt(p.X, p.Y); if (p.Bounty <= 0) return "There is nothing against your name."; if (p.Money < p.Bounty) return "You don't have enough."; p.Money -= p.Bounty; if (t != null) t.Treasury += p.Bounty; else Ledger.MoneyOut += p.Bounty; Clear(p); p.Bounty = 0; _aggressor.Remove(You); return "Paid in full. Mind yourself."; }
    public bool Gift(Person q, G g) { var p = Player; if (p.Inv[(int)g] <= 0) return false; Move(p.Inv, q.Inv, g, 1); var v = Goods.Of(g).Price; var like = Math.Min(0.3f, 0.04f + MathF.Sqrt(v) / 160f) * (1.2f - q.Greed * 0.2f); var r = q.With(You); like *= Warms(q, 1); r.Like = Math.Min(1, r.Like + like); r.Trust = Math.Min(1, r.Trust + like * 0.5f); Keep(TaleOf(q.Id).Said, $"{Cal.Date(Day)}: they gave you {Goods.Name(g).ToLowerInvariant()}", 14); if (g == G.Luxury && like > 0) r.Love = Math.Min(1, r.Love + 0.12f); p.With(q.Id).Like += 0.05f; return true; }
    public bool GiveMoney(Person q, long c) { var p = Player; if (p.Money < c || c <= 0) return false; p.Money -= c; q.Money += c; var r = q.With(You); r.Like = Math.Min(1, r.Like + Math.Min(0.35f, c / (float)(q.Money + 400)) * Warms(q, 1)); Keep(TaleOf(q.Id).Said, $"{Cal.Date(Day)}: they gave you {Goods.Money(c)}", 14); return true; }
    public string Propose(Person q) { var p = Player; var r = q.With(You); if (q.Spouse >= 0) return "I'm already married."; if (p.Spouse >= 0) return "You have a spouse already!"; if (q.Age(Day) < 18 || p.Age(Day) < 18) return "Don't be foolish."; if (r.Love < 0.55f || r.Like < 0.35f) { r.Love = Math.Max(0, r.Love - 0.05f); return "I think you and I had better know each other longer than this."; } Wed(p, q); p.With(q.Id).Love = 1; Me.Journal.Add($"{Cal.Date(Day)}: married {q.Name}."); if (B(p.Home) is { } h && h.Folk.Count < h.Spec.Beds) MoveIn(q, h); return "Yes. Yes, I will."; }

    /// <summary>Buys a plot and marks out a building. Materials come from the player's own pack, or from hired builders with a budget.</summary>
    public string Stake(BKind k, int x, int y, int f, Tier tier = Tier.Plain)
    {
        var s = Specs.Of(k, tier); int wx = (f & 1) == 0 ? s.W : s.D, wy = (f & 1) == 0 ? s.D : s.W; if (StakeCheck(k, x, y, f, tier) is { } no) return no; if (k == BKind.Hideout && CutOff(x + wx / 2f, y + wy / 2f) is { } cut) return cut; var t = TownAt(x + wx / 2f, y + wy / 2f); var land = LandPrice(x, y, k, tier); if (Player.Money < land) return $"The plot costs {Goods.Money(land)}."; Player.Money -= land; if (t != null) t.Treasury += land; else Ledger.MoneyOut += land; var b = PlaceBuilding(k, x, y, f, t?.Id ?? NearestTown(x, y, out _).Id, tier); b.Owner = You; if (s.Jobs.Length > 0 && !Specs.Public(k)) MakeBiz(b, Namer.Biz(R, k, Player, t, tier), You, 0); if (k == BKind.Hideout) CampStaked(b); else if (Specs.IsHome(k)) { if (b.Biz == null) b.Own = new(); /* a farmhouse is fitted out for the hands who live in it */ if (Player.Home < 0) Player.Home = b.Id; } if (k == BKind.Barn) b.Farm = MyFarm(b.Center.X, b.Center.Y)?.Id ?? -1; StartProject(b, You, 0, "player", true); return null;
    }
    public long LandPrice(int x, int y, BKind k, Tier c = Tier.Plain) { var s = Specs.Of(k, c); if (k == BKind.Hideout || PlotAt(x + s.W / 2f, y + s.D / 2f) != null) return 0; var t = NearestTown(x, y, out var d); return (long)(s.W * s.D * (d < t.Zone ? 6 + t.Wealth / 600000f : 1.5f)); }
    public string HireBuilders(Project p, long budget) { if (Player.Money < budget) return "You do not have that much."; Player.Money -= budget; p.Budget += budget; return $"{Goods.Money(budget)} set aside. The builder's yard will order materials and send hands."; }
    public string BuyPlace(Building b) { var c = PriceOf(b); if (Player.Money < c) return $"They want {Goods.Money(c)}."; Player.Money -= c; if (P(b.Owner) is { Alive: true } o) o.Money += c; else if (T(b.Town) is { } t) t.Treasury += c; else Ledger.MoneyOut += c; b.Owner = You; b.ForSale = false; Deeds(b); if (b.Biz != null) { b.Biz.Owner = You; b.Biz.Closed = false; b.Biz.BadDays = 0; b.Sign = b.Biz.Name = Namer.Biz(R, b.Kind, Player, T(b.Town), b.Tier); SetWants(b); } else if (Player.Home < 0) Player.Home = b.Id; b.MeshVersion++; Happen(Ev.Trade, $"{Player.Name} has bought {NameOf(b)}.", 0.4f, b.Center.X, b.Center.Y, You, place: b.Id); return $"{NameOf(b)} is yours."; }
    public long PriceOf(Building b) { long c = 0; foreach (var q in b.Spec.Cost) c += Goods.Of(q.Good).Price * q.N; return (long)(c * (0.5f + b.Condition * 0.7f)) + (b.Biz != null && !b.Biz.Closed ? b.Biz.Till + 8000 : 0); }

    public string Bank(int what, long c)
    {
        var p = Player; var b = B(p.In); if (b?.Kind != BKind.Bank) return null; switch (what) { case 0: c = Math.Min(c, p.Money); p.Money -= c; Me.Bank += c; return $"{Goods.Money(c)} on deposit."; case 1: c = Math.Min(c, Me.Bank); Me.Bank -= c; p.Money += c; return $"{Goods.Money(c)} in hand."; case 2: if (Me.Loan > 0) return "You owe us already."; if (p.Bounty > 0) return "Not with that notice on the wall."; c = Math.Min(Math.Min(c, 20000 + Me.Built * 10000), b.Biz.Till); b.Biz.Till -= c; p.Money += c; Me.Loan = c * 115 / 100; Me.LoanDue = Day + 24; return $"{Goods.Money(c)} lent. {Goods.Money(Me.Loan)} is due by {Cal.Date(Me.LoanDue)}."; default: c = Math.Min(Me.Loan, p.Money); p.Money -= c; Me.Loan -= c; Earn(b, c); return Me.Loan > 0 ? $"{Goods.Money(Me.Loan)} still to pay." : "Your debt is cleared."; }
    }

    public string Consume(G g)
    {
        var p = Player; switch (g)
        {
            case G.Bread or G.Meat or G.Vegetables or G.Canned or G.Eggs or G.Milk or G.Fish: if (!Use(p.Inv, g, 1)) return null; p.Food = Math.Min(1, p.Food + 0.4f * Goods.Of(g).Meals); return "That's better."; case G.Whiskey: if (!Use(p.Inv, g, 1)) return null; p.Drunk = Math.Min(1, p.Drunk + 0.4f); p.Fun = 1; p.Warm = 1; return "It burns all the way down."; case G.Coffee: if (!Use(p.Inv, g, 1)) return null; p.Rest = Math.Min(1, p.Rest + 0.15f); p.Drunk = Math.Max(0, p.Drunk - 0.2f); return "Hot and black."; case G.Tobacco: if (!Use(p.Inv, g, 1)) return null; p.Fun = Math.Min(1, p.Fun + 0.2f); return "You roll a smoke."; case G.Medicine: if (!Use(p.Inv, g, 1)) return null; p.Bleed = 0; p.Health = Math.Min(100, p.Health + 35); p.Sick = Math.Max(0, p.Sick - 0.6f); return "It tastes like turpentine, but the bleeding stops."; case G.Clothes: if (!Use(p.Inv, g, 1)) return null; p.Cloth = 1; p.Shirt = (byte)R.I(16); p.Pants = (byte)R.I(8); return "A fresh suit of clothes."; case G.Newspaper: return "paper";
            case G.Kerosene or G.Matches: if (!Holds(p, g)) return null; TakeUp(p, p.Weapon == g ? G.Count : g); return p.Weapon == G.Count ? "Put away." : g == G.Kerosene ? "Hold the left button to pour. Right button pours farther out." : "Click to strike a match."; case G.Dynamite or G.Blaster or G.Charge: TakeUp(p, p.Weapon == g ? G.Count : g); return p.Weapon == G.Count ? "Put away." : "In your hand. Hold Shift and the left button to plant it."; case G.Wire: return "Set down a charge or the machine, then fix the wire to it."; default: if (Goods.IsGun(g) || g is G.Knife or G.Throw or G.Broadaxe or G.Tools) { TakeUp(p, p.Weapon == g ? G.Count : g); return p.Weapon == G.Count ? "Put away." : $"{Goods.Name(g)} ready."; } return null;
        }
    }

    /// <summary>The player is dead. The body stays, the estate passes on, and a new arrival takes their place in the same world.</summary>
    public void NewLife(string first, string last, bool female)
    {
        var old = People[You]; old.IsPlayer = false; old.Id = People.Count; People.Add(old); foreach (var p in People) { if (p.Rels.Remove(You, out var r)) p.Rels[old.Id] = r; if (p.Spouse == You) p.Spouse = old.Id; if (p.Mother == You) p.Mother = old.Id; if (p.Father == You) p.Father = old.Id; if (p.KilledBy == You) p.KilledBy = old.Id; if (p.FoeId == You) p.FoeId = -1; for (var i = 0; i < p.Kids.Count; i++) if (p.Kids[i] == You) p.Kids[i] = old.Id; p.Plan.RemoveAll(s => s.K is Step.Attack or Step.Arrest or Step.Rob or Step.Talk && s.A == You); }
        foreach (var b in Buildings) { if (b.Owner == You) b.Owner = old.Id; if (b.Biz != null) { if (b.Biz.Owner == You) b.Biz.Owner = old.Id; foreach (var s in b.Biz.Slots) if (s.Worker == You) s.Worker = -1; } for (var i = 0; i < b.Folk.Count; i++) if (b.Folk[i] == You) b.Folk[i] = old.Id; } foreach (var a in Animals) if (a != null && a.Owner == You) a.Owner = -1; foreach (var v in Vehicles) if (v.Owner == You) v.Owner = -1; foreach (var e in Events) { if (e.Who == You) e.Who = old.Id; if (e.Whom == You) e.Whom = old.Id; } foreach (var g in Graves) if (g.Person == You) g.Person = old.Id; foreach (var p in Projects) if (p.Payer == You) { p.Payer = old.Id; p.Player = false; }
        Bequeath(old.Id); PassMinds(old.Id); Warrants.RemoveAll(w => w.Who == You && w.Mask); foreach (var w in Warrants) if (w.Who == You) w.Who = old.Id; foreach (var p in People) { if (p.Quarry == You) p.Quarry = old.Id; if (p.Captor == You) p.Captor = -1; } old.Deputy = false; OrphanOutfit(old.Id); Using = null; Heat = 0;
        if (Me.Bank > 0) { Ledger.MoneyOut += Me.Bank; } Me = new PlayerState { Deaths = Me.Deaths + 1 }; _aggressor.Remove(You); _forced.Clear(); Busy = null; People[You] = null; if (_s == _seats[0]) foreach (var p in People) { if (p != null) p.Fleeced = 0; } else _s.Fleeced.Clear(); MakePlayer(first, last, female);
    }
    public void MakePlayer(string first, string last, bool female)
    {
        var p = MakePerson(0, 26, female, Trade.None, 0.2f, last); People.RemoveAt(People.Count - 1); p.Id = You; p.First = first; p.IsPlayer = true; p.Nick = null; p.Money = 2500; Ledger.MoneyIn += 2500; p.Town = 0; Clad(p, () => { p.Hat = (byte)(female ? 4 : 1); p.HatColor = 2; p.Coat = 1; p.CoatColor = 2; p.Boots = 2; p.BootColor = 1; }); p.Shorn = Day; p.Food = p.Rest = 0.85f; p.Cloth = 0.8f; p.Skill[(int)Trade.Outlaw] = 0.4f; for (var i = 0; i < p.Skill.Length; i++) p.Skill[i] = Math.Max(p.Skill[i], 0.12f); if (You >= People.Count) People.Add(p); else People[You] = p; ImportGood(p.Inv, G.Bread, 3); ImportGood(p.Inv, G.Canned, 2); ImportGood(p.Inv, G.Knife, 1); p.Weapon = G.Knife;
        var st = Find(0, BKind.Station) ?? (StopB.Count > 0 ? B(StopB[0]) : null); var at = st?.Front ?? new Vector2(S / 2f, S / 2f); int x = (int)at.X, y = (int)at.Y; NearestOpen(ref x, ref y, 8); p.X = p.LastX = x + 0.5f; p.Y = p.LastY = y + 0.5f; p.Dir = MathF.PI / 2; p.In = -1;
    }
}

public static class PersonExt
{
    /// <summary>Working at something is how you get better at it.</summary>
    public static void DoingWork(this Person p, World w, Building b) { var s = w.SlotOf(p); if (s != null) p.Skill[(int)s.Trade] = Math.Min(1, p.Skill[(int)s.Trade] + World.Dt * 0.00012f); }
}
