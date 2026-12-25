using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>A stagecoach line between a town on the railroad (A) and one that the rails do not reach (B).</summary>
public sealed class Stage
{
    public int Id, Barn = -1, A, B, Cart = -1, Driver = -1, Guard = -1, At, Trips, Held, Waited = -1; /* the day it last waited for a train. At: 0 where the rails are, 1 at the other end, and that is where it stands or where it last stood */
    public bool Out, Shut; public double Leaves, Since, HeldAt = -1e9, Bolt = -1; public float Run; /* minutes from one end to the other */
    public long Box, Next, Took; public int BoxBank = -1; public List<int> Aboard = new();
}

/// <summary>
/// Stagecoaches. A livery barn builds a coach out of planks, iron, leather and cloth, and one of its men drives it out in the
/// morning and back when there is time. It carries the mail, whoever pays the fare, and now and then a strongbox with real money
/// of a real bank or town in it. Everything on it can be lost on the road, and all of it can be taken.
/// </summary>
public sealed partial class World
{
    public List<Stage> Stages = new(); public int NextStage; public const int CoachSeats = 6; const float CoachPace = 5.4f;

    public Stage StageBy(int id) => Stages.Find(c => c.Id == id);
    public Stage StageOn(int cart) { if (cart >= 0) foreach (var c in Stages) if (c.Cart == cart) return c; return null; }
    public Town EndOf(Stage c, int i) => T(i == 0 ? c.A : c.B);
    public Vehicle CartOf(Stage c) => c != null && (uint)c.Cart < (uint)Vehicles.Count && !Vehicles[c.Cart].Gone ? Vehicles[c.Cart] : null;
    public Stage LineBetween(Town a, Town b) { if (a != null && b != null) foreach (var c in Stages) if (!c.Shut && (c.A == a.Id && c.B == b.Id || c.A == b.Id && c.B == a.Id)) return c; return null; }
    float Mileage(Stage c) { Town a = T(c.A), b = T(c.B); return Vector2.Distance(new(a.CX, a.CY), new(b.CX, b.CY)); }
    public long CoachFare(Stage c) => 25 + (long)(Mileage(c) * 0.03f);
    public long GuardPay(Stage c) => 150 + (long)(Mileage(c) / 20);
    /// <summary>Where it stops: before the office that has the mail. Two lines from the same town do not stand in each other.</summary>
    public Vector2 StopOf(Stage c, int i) { var t = EndOf(c, i); if (PostOf(t) is not { } b) return new(t.CX, t.CY); var k = 0; foreach (var o in Stages) if (o.Id < c.Id && !o.Shut && (o.A == t.Id || o.B == t.Id)) k++; var q = Kerb(b) is { } s ? s.at + s.along * (k * 9) : b.Front + (b.ToWorld(k * 7, 0) - b.ToWorld(0, 0)); int x = (int)q.X, y = (int)q.Y; return NearestOpen(ref x, ref y, 6) ? new(x + 0.5f, y + 0.5f) : b.Front; }
    /// <summary>The street by a house, wide enough for four horses, and which way it runs there. A depot has its door toward the rails, and nobody drives a team onto the platform.</summary>
    (Vector2 at, Vector2 along)? Kerb(Building b)
    {
        var mid = b.ToWorld(b.W / 2f, b.D / 2f);
        if (NearestRoad(mid, out var d, out var i, 45) is { } r) { var best = r.P(i); var dir = Vector2.Zero; for (var e = 0; e < 40; e++) { var j = i + (e % 2 == 0 ? e / 2 : -e / 2 - 1); if (j < 1 || j >= r.N - 1) continue; var q = r.P(j); if (BuildingAt(q.X, q.Y) != null) continue; best = q; dir = r.P(Math.Min(j + 2, r.N - 1)) - r.P(Math.Max(j - 2, 0)); break; } if (dir.LengthSquared() > 0.01f) return (best, Vector2.Normalize(dir)); }
        return null;
    }
    static double Morning(double from) { var t = Math.Floor(from / 1440) * 1440 + 420; return t > from ? t : t + 1440; }
    /// <summary>When it next leaves this end, as far as anybody can tell.</summary>
    public double LeavesFrom(Stage c, int i) { if (!c.Out && c.At == i) return Math.Max(c.Leaves, Time); if (c.Out && c.At == i) return Morning(c.Since + c.Run * 2 + 90); var there = c.Out ? c.Since + c.Run : Math.Max(c.Leaves, Time) + c.Run; return i == 0 ? Morning(there) : Back(c, there); }
    /// <summary>It turns round after an hour if it can be home before dark, and else in the morning.</summary>
    double Back(Stage c, double there) { var h = (there + 70) % 1440 / 60 + c.Run / 60; return (there + 70) % 1440 >= 330 && h < 21 ? there + 70 : Morning(there); }

    // ------------------------------------------------------------------ the business

    /// <summary>A barn opens a line to every place that the rails leave out, and gives it up again when a train goes there.</summary>
    void FoundLines(bool old = false)
    {
        foreach (var c in Stages) if (!c.Shut && !c.Out && (OnWire(T(c.B)) || PostOf(T(c.B)) == null || T(c.B).Pop < 4)) { c.Shut = true; c.Driver = c.Guard = -1; c.Next = 0; Happen(Ev.Stage, OnWire(T(c.B)) ? $"The last stagecoach has left {T(c.B).Name}. The train goes there now." : $"The stagecoach no longer goes to {T(c.B).Name}.", 0.3f, T(c.B).CX, T(c.B).CY, town: c.B); }
        Stages.RemoveAll(c => c.Shut && c.Box == 0 && c.Aboard.Count == 0);
        foreach (var t in Towns)
        {
            if (OnWire(t) || t.Pop < 8 && !old || Stages.Exists(c => c.B == t.Id) || PostOf(t) is not { } there || HubOf(t) is not { } hub || PostOf(hub) is not { } here) continue; Building barn = null; foreach (var k in new[] { hub.Id, t.Id }) if (barn == null) foreach (var b in Buildings) if (b.Kind == BKind.Livery && b.Town == k && Open(b) && Stages.Count(c => c.Barn == b.Id) < 3) { barn = b; break; }
            if (barn == null || !CanWalk(here.DoorOut, there.DoorOut)) continue; var c = new Stage { Id = NextStage++, Barn = barn.Id, A = hub.Id, B = t.Id, Leaves = Morning(Time) }; c.Run = Mileage(c) * 1.25f / (CoachPace * 0.95f); Stages.Add(c); if (barn.Spec.Jobs.Length > 0) { var j = barn.Spec.Jobs[0]; barn.Biz.Slots.Add(new Slot { Trade = j.t, Wage = j.wage * Pay / 100, MinSkill = j.skill, VacantDay = Day }); }
            if (old) c.Cart = NewCoach(barn); else Happen(Ev.Stage, $"{barn.Biz.Name} means to run a stagecoach between {hub.Name} and {t.Name}.", 0.35f, barn.Center.X, barn.Center.Y, barn.Biz.Owner, place: barn.Id, town: hub.Id);
        }
    }
    int NewCoach(Building barn) { var q = barn.Front + (barn.ToWorld(-5, 0) - barn.ToWorld(0, 0)); int x = (int)q.X, y = (int)q.Y; NearestOpen(ref x, ref y, 8); var v = new Vehicle { Id = Vehicles.Count, Kind = VehicleKind.Coach, Biz = barn.Id, X = x + 0.5f, Y = y + 0.5f, LastX = x + 0.5f, LastY = y + 0.5f, Dir = barn.DirOf(1, 0) }; Vehicles.Add(v); return v.Id; }
    static readonly (G g, int n)[] CoachParts = [(G.Plank, 28), (G.Iron, 4), (G.Leather, 6), (G.Cloth, 4)];
    /// <summary>Does this barn still have to build a coach?</summary>
    bool WantsCoach(Building b) { foreach (var c in Stages) if (c.Barn == b.Id && !c.Shut && CartOf(c) == null) return true; return false; }

    void HourStages(int hour)
    {
        if (hour == 3) FoundLines(); foreach (var c in Stages)
        {
            c.Aboard.RemoveAll(id => P(id) is not { Alive: true } q || (q.IsPlayer ? MeOf(q).Coach != c.Id : q.Plan.Count == 0 || q.Plan[0].K != Step.Ride || q.Plan[0].A != c.Id)); if (c.Shut) { if (c.Box > 0) { T(c.A).Treasury += c.Box; c.Box = 0; } continue; }
            var barn = B(c.Barn); if (barn is not { Done: true, Ruined: false, Biz: { Closed: false } }) { var o = Buildings.Find(b => b.Kind == BKind.Livery && Open(b) && (b.Town == c.A || b.Town == c.B)); if (o == null) { if (!c.Out) c.Shut = true; continue; } barn = o; c.Barn = o.Id; if (CartOf(c) is { } moved) moved.Biz = o.Id; }
            if (CartOf(c) is not { } v)
            {
                c.Out = false; c.At = 0; c.Cart = Vehicles.FindIndex(q => q.Kind == VehicleKind.Coach && q.Biz == barn.Id && !q.Gone && q.Driver < 0 && StageOn(q.Id) == null); if (c.Cart >= 0 || !Array.TrueForAll(CoachParts, p => Free(barn, p.g) >= p.n)) continue;
                foreach (var (g, n) in CoachParts) Use(barn.Stock, g, n); c.Cart = NewCoach(barn); c.Leaves = Morning(Time); Happen(Ev.Stage, $"{barn.Biz.Name} has built a stagecoach. It leaves {T(c.A).Name} for {T(c.B).Name} at seven in the morning.", 0.45f, barn.Center.X, barn.Center.Y, barn.Biz.Owner, place: barn.Id, town: c.A); continue;
            }
            if (!Drives(c, P(c.Driver), barn)) c.Driver = Pick(c, barn); if (P(c.Guard) is not { Alive: true } g0 || g0.JailUntil > Time || !c.Out && g0.Health < 45) c.Guard = -1; if (c.Out) continue;
            if (c.Next == 0 && c.Leaves - Time < 780) c.Next = Consign(c).n; if (c.Guard < 0 && c.At == 0 && c.Leaves - Time < 130) c.Guard = Shotgun(c, barn);
            if (Time > c.Leaves + 220) { c.Leaves = Morning(Time); c.Next = 0; continue; } if (c.Leaves - Time > 125) continue;
            foreach (var id in new[] { c.Driver, c.Guard }) if (P(id) is { IsPlayer: false, Pose: Pose.Sleep, Rest: > 0.45f } q && q.Plan.Count > 0) { q.Plan.Clear(); q.NextThink = Time + 1; q.Pose = Pose.Stand; } // somebody knocks at the door
            if (c.At == 0 && c.Waited != Day && Find(c.A, BKind.Station) is { } st && NextTrain(st.Id) is var due && Time + due > c.Leaves && due < 200 && Time + due + 25 + c.Run < (Day + 1) * 1440 - 180) { c.Waited = Day; c.Leaves = Time + due + 25; } // the coach waits for the train
        }
    }
    bool Drives(Stage c, Person p, Building barn) => p is { Alive: true, IsPlayer: false } && p.JailUntil < Time && p.Captor < 0 && p.Gang < 0 && p.Health > 40 && p.Bleed <= 0 && (p.Job == barn.Id || c.Out);
    int Pick(Stage c, Building barn)
    {
        Person best = null; var bs = float.MinValue; foreach (var s in barn.Biz.Slots) if (s.Trade == Trade.Teamster && P(s.Worker) is { } p && Drives(c, p, barn) && CrewOf(p) == null) { var k = p.Rest + p.Health / 200 - (p.Driving >= 0 || p.Plan.Exists(x => x.K is Step.GiveCargo or Step.TakeCargo) ? 3 : 0) - Vector2.Distance(p.Pos, barn.Center) / 700; if (k > bs) { bs = k; best = p; } } return bs > -2.5f && best != null ? best.Id : -1;
    }
    /// <summary>Somebody with a gun and a steady hand, who has nothing else to do for a day or two.</summary>
    int Shotgun(Stage c, Building barn) { if (barn.Biz.Till < GuardPay(c) * 2) return -1; Person best = null; foreach (var p in People) if (p.Town == EndOf(c, c.At)?.Id && p is { Alive: true, IsPlayer: false, Navvy: < 0 } && p.Gang < 0 && p.Job < 0 && p.Adult(Day) && p.Age(Day) < 58 && Armed(p) && p.Brave > 0.4f && p.Health > 60 && p.Food > 0.3f && p.Rest > 0.3f && p.JailUntil < Time && p.Bounty == 0 && p.Ticket < 0 && CrewOf(p) == null && (best == null || p.Brave + p.Honest > best.Brave + best.Honest)) best = p; return best?.Id ?? -1; }
    Stage CrewOf(Person p) { foreach (var c in Stages) if (c.Driver == p.Id || c.Guard == p.Id) return c; return null; }

    /// <summary>What there is to send in the strongbox: money from one bank to another, or what a town owes the county, or gets from it.</summary>
    (long n, Building from, Building to) Consign(Stage c)
    {
        Town a = EndOf(c, c.At), b = EndOf(c, 1 - c.At); Building f = Find(a.Id, BKind.Bank), t = Find(b.Id, BKind.Bank); if (f is { Biz: { Closed: false } fz } && t is { Biz: { Closed: false } tz } && fz.Till - tz.Till > 60000) return (Math.Min(90000, (fz.Till - tz.Till) / 4) / 100 * 100, f, t);
        if ((Day + c.Id) % 3 != 0) return (0, null, null); if (c.At == 1) return (a.Treasury > 15000 ? Math.Min(40000, a.Treasury / 12) / 100 * 100 : 0, null, null); return (b.Treasury < 12000 && a.Treasury > 90000 ? 15000 : 0, null, null);
    }
    /// <summary>What somebody in the right place would know about the next strongbox.</summary>
    string StageNews(Person p) { if (B(p.Job)?.Kind is not (BKind.Bank or BKind.TownHall or BKind.Livery or BKind.Station)) return null; foreach (var c in Stages) if (!c.Shut && !c.Out && c.Next >= 5000 && EndOf(c, c.At).Id == p.Town) return $"The next stagecoach to {EndOf(c, 1 - c.At).Name}, on {Cal.Date((int)(c.Leaves / 1440))}, has {Goods.Money(c.Next)} in the strongbox."; return null; }

    void SetOut(Stage c, Vehicle v)
    {
        Town a = EndOf(c, c.At), b = EndOf(c, 1 - c.At); var (n, f, t) = Consign(c); n = Math.Min(n, c.Next); c.Next = 0; c.BoxBank = t?.Id ?? -1; if (n > 0) { if (f != null) f.Biz.Till -= n; else a.Treasury -= n; c.Box += n; } if (PostOf(a) is { } o) ByRoad(o, b, l => { l.Cart = v.Id; l.Via = b.Id; });
        c.Out = true; c.Since = Time; c.Trips++; Emit(Fxk.Whistle, v.X, v.Y, 0.4f);
    }
    void PullIn(Stage c, Vehicle v)
    {
        c.Out = false; c.At = 1 - c.At; var t = EndOf(c, c.At); c.Run = Mx.Lerp(c.Run, Math.Clamp((float)(Time - c.Since), 60, 900), 0.4f); var n = 0; if (PostOf(t) is { } o) n = Bags(l => l.Cart == v.Id, l => Arrive(l, o)); if (c.Box > 0) { if (B(c.BoxBank)?.Biz is { } z) z.Till += c.Box; else t.Treasury += c.Box; c.Box = 0; }
        if (B(c.Barn) is { Biz: not null } barn) { var pay = 90 + (long)(Mileage(c) * 0.06f) + n * 2; Ledger.MoneyIn += pay; /* the government pays for the mail */ Earn(barn, pay); c.Took += pay; if (c.HeldAt < c.Since && P(c.Guard) is { Alive: true } g && Vector2.Distance(g.Pos, new(v.X, v.Y)) < 30 && barn.Biz.Till >= GuardPay(c)) { barn.Biz.Till -= GuardPay(c); g.Money += GuardPay(c); if (g.IsPlayer) using (As(g)) Toast($"{Goods.Money(GuardPay(c))} for the ride. Nobody troubled the coach."); } }
        if (P(c.Guard) is { IsPlayer: true } || c.At == 0) c.Guard = -1; c.Leaves = c.At == 0 ? Morning(Time) : Back(c, Time);
    }

    // ------------------------------------------------------------------ the crew

    /// <summary>Driver and guard go by the coach's day, not by their own.</summary>
    bool CrewThink(Person p)
    {
        if (CrewOf(p) is not { } c) { if (p.Driving >= 0 && Vehicles[p.Driving].Kind == VehicleKind.Coach) LeaveWagon(p); return false; } if (CartOf(c) is not { } v || p.JailUntil > Time || p.Bleed > 0 || p.Health < 35 || p.FoeUntil > Time) return false; var guard = c.Guard == p.Id; var here = EndOf(c, c.At); var there = EndOf(c, 1 - c.At); var at = new Vector2(v.X, v.Y); var off = Vector2.Distance(p.Pos, at);
        if (c.Out)
        {
            if (p.Food < 0.3f && Meal(p.Inv) != G.Count) { Do(p, "eating beside the road", new PlanStep(Step.Eat)); return true; } if (p.Rest < 0.1f) { Do(p, "sleeping by the coach", new PlanStep(Step.Sleep) { Until = Time + 300 }); return true; }
            if (guard) { if (off > 400 || !p.IsPlayer && v.Driver < 0 && c.Driver < 0) { c.Guard = -1; return false; } Do(p, $"riding shotgun to {there.Name}", new PlanStep(Step.Ride) { A = c.Id, C = 1 - c.At, Dur = 900 }); return true; }
            if (p.Driving != v.Id && v.Driver >= 0) return false; if (p.Driving == v.Id && P(c.Guard) is { IsPlayer: true } mate && MeOf(mate).Coach < 0 && Vector2.Distance(mate.Pos, at) < 60 && Time - c.HeldAt < 40) { Do(p, "waiting for the guard", Wait(3, Pose.Drive)); return true; }
            var way = StopOf(c, 1 - c.At); List<PlanStep> plan = p.Driving == v.Id ? [] : [.. Packed(p, off), new PlanStep(Step.TakeWagon) { A = v.Id }]; plan.Add(Go(way)); plan.Add(new PlanStep(Step.Stage) { A = c.Id, C = 1 }); Do(p, $"driving the stagecoach to {there.Name}", [.. plan]); return true;
        }
        var stop = StopOf(c, c.At); var lead = 40 + Vector2.Distance(p.Pos, guard ? stop : at) / 1.6f + (guard ? 0 : Vector2.Distance(at, stop) / 4);
        if (c.Leaves - Time > lead)
        {
            if (p.Driving == v.Id) { if (c.At == 0 && B(c.Barn) is { } barn && Vector2.Distance(at, barn.Front) is > 14 and < 900) Do(p, "putting up the horses", Go(barn.Front + (barn.ToWorld(-5, 0) - barn.ToWorld(0, 0))), new PlanStep(Step.LeaveWagon)); else { LeaveWagon(p); return false; } return true; }
            if (c.At == 0 && p.Town == c.A || p.Town == here.Id) return false; if (p.Food < 0.5f && Eat(p, here)) return true;
            if (p.Rest < 0.35f || Hour is >= 20.5f or < 5 && p.Rest < 0.9f) { if (p.Money > 150 && (Haunt(p, here, BKind.Hotel) ?? Haunt(p, here, BKind.Saloon)) is { Spec.Beds: > 0 } inn && Vector2.Distance(inn.Center, p.Pos) < 400) Do(p, "taking a room", In(inn.Id, Spot.Customer), new PlanStep(Step.Buy) { A = inn.Id, B = -2 }, In(inn.Id, Spot.Bed, p.Id % inn.Spec.Beds), new PlanStep(Step.Sleep) { Until = Math.Min(Time + 540, c.Leaves - 60) }); else Do(p, "asleep in the coach", Go(at + new Vector2(1.4f, 0)), new PlanStep(Step.Sleep) { Until = Math.Min(Time + 540, c.Leaves - 60) }); return true; }
            if (PostOf(here) is { } wait && !Shut(wait)) Do(p, "waiting for the coach's time", In(wait.Id, Spot.Seat), Wait(Math.Min(45, (float)(c.Leaves - Time - lead) + 1), Pose.Sit)); else Do(p, "waiting for the coach's time", Go(at + new Vector2(1.4f, 0)), Wait(30)); return true;
        }
        if (guard) { Do(p, $"riding shotgun to {there.Name}", new PlanStep(Step.Ride) { A = c.Id, C = 1 - c.At, Dur = 400 }); return true; }
        if (p.Food < 0.35f && c.Leaves - Time > 15 && (Meal(p.Inv) != G.Count || c.Leaves - Time > 30) && Eat(p, here)) return true; List<PlanStep> l = p.Driving == v.Id ? [] : [new PlanStep(Step.TakeWagon) { A = v.Id }];
        l.AddRange([Go(stop), new PlanStep(Step.Stage) { A = c.Id }, Go(StopOf(c, 1 - c.At)), new PlanStep(Step.Stage) { A = c.Id, C = 1 }]); Do(p, $"driving the stagecoach to {there.Name}", [.. l]); return true;
    }
    int StageStep(Person p, PlanStep s)
    {
        if (StageBy(s.A) is not { Shut: false } c || CartOf(c) is not { } v || p.Driving != v.Id || c.Out != (s.C == 1)) return -1; p.Pose = Pose.Drive; if (s.C == 1) { if (s.T < 3) return 0; PullIn(c, v); if (c.At == 1) LeaveWagon(p); return 1; }
        if (s.B < 0) { s.B = 1; Say(p, $"Stage for {EndOf(c, 1 - c.At).Name}!", 5); } if (Time < c.Leaves || s.T < 6) return 0; if (P(c.Guard) is { Alive: true } g && Time < c.Leaves + 25 && !(g.IsPlayer ? MeOf(g).Coach == c.Id : Seated(g, c))) return 0; SetOut(c, v); return 1;
    }
    static bool Seated(Person p, Stage c) => p.Plan.Count > 0 && p.Plan[0] is { K: Step.Ride, B: 1 } s && s.A == c.Id;

    // ------------------------------------------------------------------ passengers

    /// <summary>Waits at the stop, pays, and sits in the coach until it gets there. A guard sits up beside the driver and pays nothing.</summary>
    int RideStep(Person p, PlanStep s)
    {
        if (StageBy(s.A) is not { Shut: false } c || CartOf(c) is not { } v) return -1; var at = new Vector2(v.X, v.Y); var guard = c.Guard == p.Id;
        if (s.B == 1)
        {
            if (!c.Out && c.At == s.C) { StepDown(p, c, v); return 1; } if (v.Driver < 0 && c.Out && Time - Math.Max(c.HeldAt, c.Since) > 60 && s.T > 60) { s.Way += Dt; if (s.Way > (guard ? 400 : 180)) { StepDown(p, c, v); return -1; } } else s.Way = 0; // nobody drives it any more
            p.X = v.X; p.Y = v.Y; p.Dir = v.Dir; p.Pose = Pose.Sit; p.Rest = Math.Min(1, p.Rest + Dt * 0.0003f); s.T = 1; if (p.Food < 0.3f && Due(40, p.Id) && Meal(p.Inv) is var g and not G.Count) { Use(p.Inv, g, 1); p.Food = Math.Min(1, p.Food + 0.46f * Goods.Of(g).Meals); } return 0;
        }
        var from = 1 - s.C; s.Way += Dt; if (s.Way > s.Dur || c.Out && !guard && c.At == from) return -1; if (guard && c.Out) { if (Vector2.Distance(p.Pos, at) > 3) return Travel(p, -1, 0, at, true) < 0 ? -1 : 0; if (v.Speed < 0.5f) Up(); return 0; }
        var stop = StopOf(c, from); var wait = stop + new Vector2(p.Id % 5 - 2, p.Id % 3 + 1.6f); if (Vector2.Distance(p.Pos, wait) > 7) { var r = Travel(p, -1, 0, wait, false); s.T = 0; return r < 0 ? -1 : 0; } if (p.Riding >= 0) Dismount(p);
        p.Pose = Pose.Stand; if (c.Out || c.At != from || v.Driver < 0 || Vector2.Distance(at, stop) > 9) return 0; if (guard) { Up(); return 0; } var fare = CoachFare(c); if (p.Money < fare || c.Aboard.Count >= CoachSeats) return -1; p.Money -= fare; Earn(B(c.Barn), fare); c.Took += fare; c.Aboard.Add(p.Id); Up(); return 0;
        void Up() { s.B = 1; s.T = 1; s.Way = 0; p.In = -1; p.Path = null; p.X = v.X; p.Y = v.Y; }
    }
    void StepDown(Person p, Stage c, Vehicle v) { c.Aboard.Remove(p.Id); var side = c.Guard == p.Id ? -1 : 1; var o = new Vector2(v.X, v.Y) + new Vector2(-MathF.Sin(v.Dir), MathF.Cos(v.Dir)) * 1.9f * side + new Vector2(R.F(-0.6f, 0.6f), R.F(-0.6f, 0.6f)); int x = (int)o.X, y = (int)o.Y; if (Cost(Idx(o.X, o.Y), false) < 0) { NearestOpen(ref x, ref y, 5); o = new(x + 0.5f, y + 0.5f); } p.X = p.LastX = o.X; p.Y = p.LastY = o.Y; p.Path = null; p.Pose = Pose.Stand; if (p.IsPlayer) MeOf(p).Coach = -1; }
    /// <summary>The steps to go by coach, if one leaves within so many minutes and there is room and money for it. Null if not.</summary>
    PlanStep Board(Person p, Town from, Town to, float within)
    {
        if (LineBetween(from, to) is not { } c || CartOf(c) == null || c.Driver < 0 || p.Money < CoachFare(c) + 30) return null; var i = c.A == from.Id ? 0 : 1; var left = LeavesFrom(c, i) - Time; if (left > within || left < Vector2.Distance(p.Pos, StopOf(c, i)) / 1.5f + 4) return null;
        var n = c.Aboard.Count; foreach (var q in People) if (q.Plan.Exists(s => s.K == Step.Ride && s.A == c.Id && s.B != 1)) n++; return n >= CoachSeats ? null : new PlanStep(Step.Ride) { A = c.Id, C = 1 - i, Dur = (float)left + 160 };
    }
    /// <summary>Off the train, and on by coach. If it only leaves in the morning, whoever can pay for a bed takes one.</summary>
    void Transfer(Person p, Town hub, Town to)
    {
        if (Board(p, hub, to, 1300) is not { } ride) return; var left = ride.Dur - 160; if (left > 300)
        { if ((Find(hub.Id, BKind.Hotel) ?? Find(hub.Id, BKind.Saloon) ?? Find(hub.Id, BKind.Boarding)) is not { Done: true, Biz: { Closed: false }, Spec.Beds: > 0 } inn || p.Money < 600) return; p.Plan.Add(In(inn.Id, Spot.Customer)); p.Plan.Add(new PlanStep(Step.EatOut) { A = inn.Id, Text = "maybe" }); p.Plan.Add(new PlanStep(Step.Buy) { A = inn.Id, B = -2, Text = "maybe" }); p.Plan.Add(In(inn.Id, Spot.Bed, p.Id % inn.Spec.Beds)); p.Plan.Add(new PlanStep(Step.Sleep) { Until = Time + left - 75, Dur = 0 }); } p.Plan.Add(ride);
    }
    /// <summary>Somebody from a small place with money in his pocket and nobody waiting for him goes to see the lights of the bigger one, and is back the next day.</summary>
    bool Spree(Person p, Town t, float h)
    {
        if (h is < 6 or > 15 || p.Job >= 0 && !Cal.IsSunday(Day) || p.Money < 700 || p.Gang >= 0 || p.Fun > 0.75f || !R.Chance(0.12f) || !p.Adult(Day) || p.Age(Day) > 66) return false; foreach (var c in Stages) if (!c.Shut && !c.Out && c.At == 1 && c.B == t.Id && Find(c.A, BKind.Saloon) is { Biz: { Closed: false }, Spec.Beds: > 0 } s && Board(p, t, T(c.A), 160) is { } ride)
        { Do(p, $"off to {T(c.A).Name} for a night", ride, In(s.Id, Spot.Barstool), new PlanStep(Step.Drink) { A = s.Id, Text = "maybe" }, Wait(R.F(40, 90), Pose.Sit), new PlanStep(Step.EatOut) { A = s.Id, Text = "maybe" }, new PlanStep(Step.Drink) { A = s.Id, Text = "maybe" }, new PlanStep(Step.Buy) { A = s.Id, B = -2, Text = "maybe" }, In(s.Id, Spot.Bed, p.Id % s.Spec.Beds), new PlanStep(Step.Sleep) { Until = Morning(Time) - 70 }, new PlanStep(Step.Ride) { A = c.Id, C = 1, Dur = 500 }); return true; } return false;
    }
    /// <summary>A day out: somebody rides over in the morning to see a friend, and comes back with the same coach.</summary>
    bool Outing(Person p, Town t, float h)
    {
        if (Stages.Count == 0 || Sky.Storm > 0.4f) return false; if (Spree(p, t, h)) return true; if (h is < 5 or > 8 || p.Money < 300 || p.Gang >= 0 || !R.Chance(0.4f) || !FreeUntil(p, 21)) return false; foreach (var c in Stages) if (!c.Shut && !c.Out && (c.A == t.Id && c.At == 0 || c.B == t.Id && c.At == 1) && c.Run < 330 && c.At == 0) { Person f = null; var most = 0.2f; foreach (var (id, r) in p.Rels) if (r.Like > most && P(id) is { Alive: true, IsPlayer: false } q && q.Town == c.B && q.Adult(Day)) { most = r.Like; f = q; } if (f == null || Board(p, t, T(c.B), 150) is not { } ride) continue; Do(p, $"off to see {f.Name} in {T(c.B).Name}", ride, new PlanStep(Step.Talk) { A = f.Id, Dur = 25 }, new PlanStep(Step.Ride) { A = c.Id, C = 0, Dur = 400 }); return true; } return false;
    }

    /// <summary>The coach somebody is sitting in or on at this moment.</summary>
    public Stage StageOf(Person p) { if (Stages.Count == 0) return null; if (p.Driving >= 0) return StageOn(p.Driving); foreach (var c in Stages) if (c.Aboard.Contains(p.Id) || c.Guard == p.Id && (p.IsPlayer ? MeOf(p).Coach == c.Id : Seated(p, c))) return c; return null; }

    // ------------------------------------------------------------------ on the road, with other people's money

    /// <summary>Why a gang would lie beside this road and not another: a coach comes by, and somebody has talked about what is in it.</summary>
    int Lure(Road r) { if (r == null || Stages.Count == 0) return 0; int a = Nodes[r.A].Town, b = Nodes[r.B].Town, best = 0; foreach (var c in Stages) if (!c.Shut && c.Cart >= 0 && (a == c.A || a == c.B || b == c.A || b == c.B)) best = Math.Max(best, Math.Max(c.Box, c.Next) >= 5000 ? 400 : 12); return best; }

    /// <summary>The guard decides whether the strongbox is worth it. True if there will be shooting.</summary>
    bool Defended(Stage c, Person foe)
    {
        c.Held++; c.HeldAt = Time; if (CartOf(c) is not { } v) return false; foreach (var id in c.Aboard.ToList()) if (P(id) is { IsPlayer: true } me) using (As(me)) { StepDown(me, c, v); Toast($"The coach stops with a jolt. {(foe.IsPlayer ? foe.Name : "Road agents")} on the road!"); }
        if (P(c.Guard) is not { Alive: true } g || Vector2.Distance(g.Pos, new(v.X, v.Y)) > 14 || g == foe) return false; if (g.IsPlayer) { using (As(g)) { if (Me.Coach >= 0) StepDown(g, c, v); Toast("Road agents! They are after the strongbox."); } return false; }
        if (Seated(g, c)) StepDown(g, c, v); if (g.Surrender <= 0 && Armed(g) && R.Chance(0.2f + g.Brave * 0.7f)) { g.FoeId = foe.Id; g.FoeUntil = Time + 40; Say(g, R.Pick(new[] { "Not today!", "Get down!", "Hands off that box!" }), 4); Do(g, "defending the strongbox", new PlanStep(Step.Attack) { A = foe.Id }); return true; } g.Plan.Clear(); g.Surrender = 14; return false;
    }
    /// <summary>The box, the mail bag, and what the passengers have on them.</summary>
    long Plunder(Person by, Stage c)
    {
        var sum = c.Box; by.Money += c.Box; c.Box = 0; foreach (var l in Mail) if (l.Cart == c.Cart) { l.Cart = -1; l.Hand = by.Id; l.Since = Time; by.Money += l.Cents; sum += l.Cents; l.Cents = 0; }
        foreach (var id in c.Aboard) if (P(id) is { Alive: true, IsPlayer: false } q) { var n = q.Money * 6 / 10; q.Money -= n; by.Money += n; sum += n; q.With(by.Id).Fear = 1; q.Fun = 0; } return sum;
    }
    void StageCrime(Person by, Stage c, long sum, string who) => Crime(by, Ev.StageRobbed, $"The stagecoach from {EndOf(c, c.At).Name} to {EndOf(c, 1 - c.At).Name} was held up {Where(by)} by {who}{(sum > 0 ? $", who took {Goods.Money(sum)}" : "")}.", sum > 4000 ? 9000 : 5000, by.X, by.Y, c.Driver, c.Barn);

    // ------------------------------------------------------------------ the player

    void CoachOptions(Person p, Action<Act, string, int, float, float> add)
    {
        if (p.In >= 0 || p.Riding >= 0 || p.Driving >= 0) return; foreach (var c in Stages)
        {
            if (CartOf(c) is not { } v) continue; var d = Vector2.Distance(p.Pos, new(v.X, v.Y)); if (d > 15) continue; var to = EndOf(c, 1 - c.At)?.Name; var gun = p.Drawn && Goods.IsGun(p.Weapon);
            if (d < 5 && !c.Out && !c.Shut && !gun && c.Leaves - Time < 100 && Vector2.Distance(new(v.X, v.Y), StopOf(c, c.At)) < 12) { var when = c.Leaves - Time < 6 ? "leaving now" : $"leaves at {Cal.Clock(c.Leaves)}"; if (c.Aboard.Count < CoachSeats) add(Act.Coach, $"Take the stagecoach to {to} ({Goods.Money(CoachFare(c))}, {when})", c.Id, v.X, v.Y); if (Armed(p) && p.Bounty == 0 && P(c.Guard) is not { IsPlayer: true }) add(Act.Shotgun, $"Ride shotgun to {to} for {Goods.Money(GuardPay(c))} ({when})", c.Id, v.X, v.Y); }
            if (d < 5 && c.Out && v.Speed < 0.4f && !gun && (c.Guard == You || Me.CoachPaid == c.Id && Time - c.HeldAt < 240)) add(Act.Coach, "Climb back onto the coach", c.Id, v.X, v.Y);
            var drive = P(v.Driver); if (gun && c.Out && drive is { Alive: true, IsPlayer: false, Surrender: <= 0 }) add(Act.HoldUp, "Stop the stagecoach", c.Id, v.X, v.Y); if (d > 3.6f || v.Speed > 0.3f || !c.Out || Stands(P(c.Driver)) || Stands(P(c.Guard))) continue;
            if (c.Box > 0) add(Act.Strongbox, "Break open the strongbox", c.Id, v.X, v.Y); if (Mail.Exists(l => l.Cart == c.Cart)) add(Act.Bag, "Take the mail bag", c.Id, v.X, v.Y); if (c.Aboard.Exists(i => P(i) is { IsPlayer: false, Money: > 50 })) add(Act.Purses, "Go through the passengers' pockets", c.Id, v.X, v.Y);
            bool Stands(Person q) => q is { Alive: true, IsPlayer: false } && q.Surrender <= 0 && Vector2.Distance(q.Pos, new(v.X, v.Y)) < 16;
        }
    }
    string PerformCoach(Option o)
    {
        var p = Player; if (StageBy(o.Id) is not { } c || CartOf(c) is not { } v) return "It has gone."; if (Vector2.Distance(p.Pos, new(v.X, v.Y)) > 16) return "It is too far away.";
        switch (o.Act)
        {
            case Act.Coach: if (c.Out) { if (c.Guard != You && Me.CoachPaid != c.Id) return "It has gone."; } else { if (c.Aboard.Count >= CoachSeats) return "There is no seat left."; var fare = CoachFare(c); if (p.Money < fare) return $"The fare is {Goods.Money(fare)}."; p.Money -= fare; Earn(B(c.Barn), fare); c.Took += fare; Me.CoachPaid = c.Id; } if (c.Guard != You) c.Aboard.Add(You); Sit(c.Guard == You ? null : "You squeeze in by the window."); return null;
            case Act.Shotgun: if (c.Out) return "It has gone."; if (P(c.Guard) is { IsPlayer: false } other && Seated(other, c)) { StepDown(other, c, v); other.Plan.Clear(); } c.Guard = You; Sit($"You climb up beside the driver, with the gun across your knees. {Goods.Money(GuardPay(c))} if the box gets there."); return null;
            case Act.HoldUp:
                if (P(v.Driver) is not { Alive: true } d) return "There is nobody on the box."; _aggressor.Add(You); p.Drawn = true; if (v.Speed > 1 && c.Bolt < Time && R.Chance(d.Brave * 0.6f)) { c.Bolt = Time + 22; Say(d, "Hyah! Hyah!", 4); Toast("The driver whips up the team!"); Crime(p, Ev.Assault, $"{p.Name} tried to stop the stagecoach to {EndOf(c, 1 - c.At).Name}.", 900, p.X, p.Y, d.Id); return null; }
                d.Plan.Clear(); d.Path = null; d.Surrender = 16; v.Speed = 0; if (Defended(c, p)) Toast("The driver pulls up. The guard goes for the gun!"); else Toast("The driver pulls up and lifts both hands."); d.With(You).Fear = 1; return null;
            case Act.Strongbox: Begin(Act.Strongbox, c.Id, p.Inv[(int)G.Dynamite] > 0 || p.Inv[(int)G.Tools] > 0 ? 7 : 13, "Breaking open the strongbox"); return null;
            case Act.Bag: { var n = GrabBag(l => l.Cart == c.Cart); Toast($"{n} {(n == 1 ? "letter" : "letters")} in the bag. Read them somewhere quiet."); if (Time - Me.StageAt > 30) { Me.StageAt = Time; StageCrime(p, c, 0, p.Name); } return null; }
            case Act.Purses: { long sum = 0; foreach (var id in c.Aboard) if (P(id) is { Alive: true, IsPlayer: false } q) { sum += Fleece(q, q.Money); q.With(You).Fear = 1; q.With(You).Like = Math.Max(-1, q.With(You).Like - 0.5f); } p.Money += sum; Toast(sum > 0 ? $"Watches, rings and {Goods.Money(sum)}." : "They have nothing left."); if (Time - Me.StageAt > 30) { Me.StageAt = Time; Me.Robberies++; StageCrime(p, c, sum, p.Name); } return null; }
        }
        return null; void Sit(string say) { Me.Coach = c.Id; Me.CoachTo = 1 - c.At; Busy = null; p.Drawn = false; p.Path = null; EndTalk(); if (say != null) Toast(say); }
    }
    void BoxLabour(Person p)
    {
        if (StageBy(BusyId) is not { Box: > 0 } c || CartOf(c) is not { } v || Vector2.Distance(p.Pos, new(v.X, v.Y)) > 4.5f) { Busy = null; return; } p.Pose = Pose.Hammer; p.Dir = MathF.Atan2(v.Y - p.Y, v.X - p.X); if (BusyT < BusyNeed) return; Busy = null;
        var n = c.Box; c.Box = 0; p.Money += n; Me.Robberies++; Emit(Fxk.Coin, p.X, p.Y); Toast($"The lock gives. {Goods.Money(n)}."); Me.StageAt = Time; StageCrime(p, c, n, p.Name);
    }
    /// <summary>In or on a coach, the player goes where it goes.</summary>
    bool OnCoach(Person p)
    {
        if (Me.Coach < 0) return false; if (StageBy(Me.Coach) is not { } c || CartOf(c) is not { } v) { Me.Coach = -1; return false; } if (c.Guard != p.Id && !c.Aboard.Contains(p.Id)) { StepDown(p, c, v); return false; }
        if (!c.Out && c.At == Me.CoachTo) { StepDown(p, c, v); Me.CoachPaid = -1; Toast($"{EndOf(c, c.At).Name}. You climb down, stiff in every joint."); return false; }
        p.In = -1; p.X = v.X; p.Y = v.Y; p.Dir = v.Dir; p.Pose = Pose.Sit; p.Rest = Math.Min(1, p.Rest + Dt * 0.0004f); Busy = null; return true;
    }
    /// <summary>The player is in a train or on a coach.</summary>
    [JsonIgnore] public bool Aboard => TrainStop >= 0 || Me.Coach >= 0;
    double CoachLeft() { if (StageBy(Me.Coach) is not { } c || CartOf(c) is not { } v) return 0; return Vector2.Distance(new(v.X, v.Y), StopOf(c, Me.CoachTo)) * 1.2f / CoachPace + (c.Out ? 0 : Math.Max(0, c.Leaves - Time)); }
    /// <summary>For the lines on the board at the office: where the coaches go from here, and when.</summary>
    public List<string> Timetable(Town t) { var l = new List<string>(); foreach (var c in Stages) if (!c.Shut && CartOf(c) != null && (c.A == t.Id || c.B == t.Id)) { var i = c.A == t.Id ? 0 : 1; var at = LeavesFrom(c, i); l.Add($"Stagecoach to {EndOf(c, 1 - i).Name}: {((int)(at / 1440) == Day ? "today" : (int)(at / 1440) == Day + 1 ? "tomorrow" : Cal.Date((int)(at / 1440)))} at {Cal.Clock(at)}, {Goods.Money(CoachFare(c))}."); } return l; }
}
