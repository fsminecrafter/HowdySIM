using System.Numerics; using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>
/// Who minds the shop. A place is only open in the hours it has hands for, somebody stays behind the counter all that
/// time, the first one in lights the lamp and the stove, and the last one out puts both out and turns the key.
/// </summary>
public sealed partial class World
{
    // ------------------------------------------------------------------ hours

    /// <summary>Places with a counter, where people walk in expecting to be served.</summary>
    public static bool Fronted(BKind k) => Specs.Retail(k) || k is BKind.Bank or BKind.Station or BKind.Hotel or BKind.Barber;
    static bool RestsSunday(BKind k) => k is not (BKind.Saloon or BKind.Hotel or BKind.Sheriff or BKind.Power or BKind.Farm or BKind.Ranch or BKind.Boarding or BKind.Doctor or BKind.Church);
    /// <summary>Singers and guards do not serve.</summary>
    static bool Serves(Trade t) => t is not (Trade.Entertainer or Trade.Lawman);
    /// <summary>These go out on jobs, so one alone keeps the shop only in the morning.</summary>
    static bool Roams(BKind k) => k is BKind.Carpenter or BKind.Undertaker;

    int Hands(Building b) { var n = 0; foreach (var s in b.Biz.Slots) if (Serves(s.Trade) && P(s.Worker) is { Alive: true } p && p.JailUntil <= Time) n++; return n; }

    /// <summary>The hours on the door today. An end past 24 means the small hours of the next morning. Equal numbers mean there is nobody to open up.</summary>
    public (float a, float z) Hours(Building b) => Hours(b, Day);
    (float a, float z) Hours(Building b, int day)
    {
        float o = b.Biz.Open, c = b.Biz.Close;
        if (Fronted(b.Kind))
        {
            var n = Hands(b); if (n == 0) return (0, 0);
            if (n == 1) { if (Roams(b.Kind)) c = o + 5; else if (b.Kind == BKind.Hotel) (o, c) = (6.5f, 21.5f); else if (c - o > 13) { if (c > 24) o = c - 13; else c = o + 13; } }
        }
        if (RestsSunday(b.Kind) && Cal.IsSunday(day)) { if (c <= 13) return (0, 0); o = Math.Max(o, 13); } return (o, c);
    }
    static bool Within(float h, float a, float z) => z > 24 ? h >= a || h < z - 24 : h >= a && h < z;

    /// <summary>What the card in the door says.</summary>
    public string Notice(Building b)
    {
        if (b?.Biz == null) return null; if (b.Biz.Closed) return "Out of business"; if (Barred.Count > 0 && Shut(b)) return "Closed by order"; if (Curfew(b)) return "Closed for the curfew";
        var (a, z) = Hours(b); if (z <= a) return Hands(b) == 0 && Fronted(b.Kind) ? "Closed. Help wanted" : "Closed today"; var h = Hour; if (a <= 0 && z >= 24) return "Open day and night";
        if (Within(h, a, z)) return Fronted(b.Kind) && !Staffed(b) ? "Back soon" : $"Open until {Clocked(z)}"; if (h < a) return $"Closed. Opens at {Clocked(a)}";
        var (o, _) = Cal.IsSunday(Day + 1) && RestsSunday(b.Kind) ? (Math.Max(13f, b.Biz.Open), 0) : (b.Biz.Open, 0); return $"Closed. Opens at {Clocked(o)} tomorrow";
    }
    static string Clocked(float h) { h %= 24; var m = (int)MathF.Round((h - MathF.Floor(h)) * 60); var n = (int)h; return $"{(n % 12 == 0 ? 12 : n % 12)}{(m > 0 ? $":{m:00}" : "")} {(n < 12 ? "AM" : "PM")}"; }

    // ------------------------------------------------------------------ shifts

    /// <summary>Whole days in the short-houred shops. Where the day is long the hands split it, with an hour or two together in the middle.</summary>
    (float a, float z) Shift(Building b, Slot s, Person p)
    {
        var k = b.Kind; var i = b.Biz.Slots.IndexOf(s);
        if (k is BKind.Sheriff or BKind.Boarding or BKind.Power) { if (k == BKind.Sheriff && T(b.Town) is { Alert: >= 5 }) return i % 2 == 0 ? (5, 20) : (16, 31); return i switch { 0 => k == BKind.Power ? (16, 26) : (7, 18), 1 => k == BKind.Power ? (7, 18) : (17, 28), _ => (12, 23) }; }
        if (k == BKind.Church) return (9, 13); if (k == BKind.Saloon && s.Trade == Trade.Entertainer) return (17, 25);
        var (o, c) = Hours(b); if (!Fronted(k) || !Serves(s.Trade)) return (o, c);
        int n = 0, me = 0; foreach (var q in b.Biz.Slots) if (Serves(q.Trade) && P(q.Worker) is { Alive: true } w && w.JailUntil <= Time) { if (q == s) me = n; n++; }
        if (k == BKind.Hotel) return n switch { >= 3 => me switch { 0 => (6, 15), 1 => (14, 23), _ => (22, 30.5f) }, 2 => me == 0 ? (6, 18.5f) : (18, 30.5f), _ => (o, c) };
        if (n <= 1) { if (Roams(k) && c > o) c = b.Biz.Close; return (o, c); }
        if (c - o <= 12.5f) return (o, c); var len = Math.Max((c - o) / 2 + 0.75f, 9); return me % 2 == 0 ? (o, o + len) : (c - len, c);
    }

    /// <summary>How long before the hour somebody has to set out, in hours.</summary>
    float Lead(Person p, Building b) => p.In == b.Id ? 0.25f : Math.Min(5, Vector2.Distance(p.Pos, b.Center) * 1.4f / (p.Age(Day) > 62 ? 78 : 105) + (p.Food < 0.5f ? 0.8f : 0.4f));
    public bool OnShift(Person p, Building b, Slot s) { var (a, z) = Shift(b, s, p); if (z <= a) return false; var lead = Lead(p, b); return Within(Hour, a, z) || Hour >= a - lead && Hour < a || a - lead < 0 && Hour >= 24 + a - lead; }

    /// <summary>Is somebody else standing there who can serve, and means to stay?</summary>
    bool Covered(Person p, Building b)
    {
        foreach (var s in b.Biz.Slots) if (s.Worker != p.Id && Serves(s.Trade) && P(s.Worker) is { Alive: true } q && q.In == b.Id && q.Plan.Count > 0 && q.Plan[0].K is Step.Work && q.Plan[0].A == b.Id && q.Surrender <= 0) return true; return false;
    }
    /// <summary>The counter would be left empty if this one walked off.</summary>
    bool Minds(Person p, Building b, Slot s) => Fronted(b.Kind) && Serves(s.Trade) && (OpenNow(b) || Opening(p, b, s)) && !Covered(p, b);
    bool Opening(Person p, Building b, Slot s) { var (o, c) = Hours(b); var h = Hour; return c > o && h < o && h > o - 2.5f && Shift(b, s, p).a < o + 0.1f; }
    /// <summary>The shop is open, or about to be, and waits for this one.</summary>
    static bool Awaited(BKind k) => Fronted(k) || k is BKind.Church or BKind.School;
    bool Needed(Person p, Building b, Slot s) => Awaited(b.Kind) && Serves(s.Trade) && !(Barred.Count > 0 && Shut(b)) && !Curfew(b) && OnShift(p, b, s) && !Covered(p, b);

    /// <summary>Nobody dawdles over a drink, a stroll or a long sleep while the shop they keep stands empty.</summary>
    void Recall(Person p)
    {
        if (B(p.Job) is not { Biz.Closed: false } b || !Awaited(b.Kind) || Meetings.Count > 0 && Bespoken(p) is { } m && m.Place != b.Id || p.FoeUntil > Time || p.Captor >= 0 || p.JailUntil > Time || p.Health < 36 || p.Rest < 0.12f || p.Food < 0.4f && !(p.Food > 0.15f && Meal(p.Inv) != G.Count)) return;
        foreach (var s in p.Plan) if (s.K is not (Step.Go or Step.GoIn or Step.Wait or Step.Talk or Step.Drink or Step.EatOut or Step.Buy or Step.Shear) || s.Text is "doctor" or "thaw") return; if (SlotOf(p) is not { } slot || Strikes.Count > 0 && Strikes.ContainsKey(b.Id) || !Needed(p, b, slot)) return;
        p.Path = null; GoWork(p, b, slot);
    }
    /// <summary>Those who keep a shop open late lie down for an hour or two after dinner.</summary>
    bool Siesta(Person p, Building b, Slot s) { if (!Fronted(b.Kind)) return false; var (a, z) = Shift(b, s, p); var h = Hour; return z > 20.5f && z > a && h > 9 && h < a - 2 - Lead(p, b) && p.Rest < 0.72f - (z - 20.5f) * -0.03f; }
    /// <summary>Is there time for the sermon before the shop has to be opened?</summary>
    bool FreeUntil(Person p, float h) { if (B(p.Job) is not { Biz.Closed: false } b || SlotOf(p) is not { } s) return true; var (a, z) = Shift(b, s, p); return z <= a || a >= h + Lead(p, b) || z <= Hour; }

    /// <summary>Off to work, with something from the larder in the pocket.</summary>
    void GoWork(Person p, Building job, Slot slot)
    {
        if (p.In >= 0 && p.In == p.Home && B(p.Home) is { } home) for (var i = 0; i < 2 && Meals(p.Inv) < 2 && Meals(home.Stock) > home.Folk.Count; i++) Move(home.Stock, p.Inv, Meal(home.Stock), 1);
        var (a, z) = Shift(job, slot, p); var h = Hour; var left = z - h; if (z > 24 && h < z - 24) left = z - 24 - h; else if (left < 0) left += 24;
        p.Duty = slot.Trade == Trade.Lawman; Do(p, $"working at {job.Biz.Name}", new PlanStep(Step.Work) { A = job.Id, Until = Time + (Fronted(job.Kind) ? left * 60 : Math.Min(left * 60, 300 + R.F(0, 60))) });
    }
    public static int Meals(int[] s) { var n = 0; foreach (var g in Goods.Food) n += s[(int)g]; return n; }

    /// <summary>What the one behind the counter may do without leaving it. A doctor still runs to the wounded.</summary>
    List<PlanStep> CounterDuty(Person p, Building b, Slot slot)
    {
        if (p.Food < 0.5f && (Meal(p.Inv) != G.Count || Feeds(b.Kind) && MealOf(b) != G.Count && p.Money >= 12)) return Provision(p, b);
        if (p.Food < 0.3f && Provision(p, b) is { } out_) return out_; return slot.Trade == Trade.Doctor ? Attend(b) : null;
    }
    List<PlanStep> Attend(Building b) { foreach (var q in PeopleNear(b.Center.X, b.Center.Y, 150)) if (q.Alive && q.Bleed > 0.15f && q.Surrender <= 0 && Use(b.Stock, G.Medicine, 1)) { q.Bleed = 0; q.Health += 15; return [Go(q.Pos, true), Wait(10, Pose.Crouch)]; } return null; }

    // ------------------------------------------------------------------ opening up and closing

    [JsonIgnore] public bool Dim => Hour < 6.6f || Hour > 18.4f || Sky.Rain > 0.75f && (Hour < 8.5f || Hour > 16);
    const float SackLasts = 1300, LogLasts = 1100, CanLasts = 3000; // minutes

    /// <summary>The stove, hearth or oven that warms a place, null if there is none.</summary>
    public FurnItem HearthOf(Building b) { FurnItem best = null; foreach (var f in PlanOf(b).Items) if (f.Kind is Furn.Oven || f.Kind is Furn.Stove or Furn.Fireplace && (best == null || f.Level < best.Level)) { best = f; if (f.Kind == Furn.Oven) break; } return best; }

    /// <summary>Lights the lamps, if there is oil in them or a can to fill them from.</summary>
    public bool Light(Building b)
    {
        if (b.Lit) return true; if (Current(b)) return b.Bright = b.Lit = true; if (b.Oil <= 0) { if ((b.Biz != null ? Free(b, G.Kerosene) : b.Stock[(int)G.Kerosene]) <= 0 || !Use(b.Stock, G.Kerosene, 1)) return false; b.Oil = CanLasts; } return b.Lit = true;
    }
    /// <summary>Lights the stove. A sack of coal lasts the best part of a day, and what is left when it is raked out is there tomorrow.</summary>
    public bool Kindle(Building b)
    {
        if (b.Burns) return true; if (HearthOf(b) == null) return false;
        if (b.Fuel <= 0) { bool Has(G g) => (b.Biz != null ? Free(b, g) : b.Stock[(int)g]) > 0; if (Has(G.Coal) && Use(b.Stock, G.Coal, 1)) b.Fuel = SackLasts; else if (Has(G.Log) && Use(b.Stock, G.Log, 1)) b.Fuel = LogLasts; else return false; }
        return b.Burns = true;
    }
    static bool Bakes(Building b) => b.Kind == BKind.Bakery;
    bool Chilly(Building b) => Bakes(b) || TempAt(b) < (b.Burns ? 13 : 10);

    /// <summary>Anything about the lamps and the stove that wants seeing to while the place is open.</summary>
    PlanStep Tending(Building b)
    {
        if (!Fronted(b.Kind) || Time < b.Seen) return null; var cold = Chilly(b); b.Seen = Time + 12;
        if (Dim != b.Lit && (b.Lit || Current(b) || b.Oil > 0 || Free(b, G.Kerosene) > 0) || cold != b.Burns && (b.Burns || HearthOf(b) != null && (b.Fuel > 0 || Free(b, G.Coal) > 0 || Free(b, G.Log) > 0)) && !Smelts(b)) return new PlanStep(Step.Hearth) { A = b.Id, B = 0 }; return null;
    }
    static bool Smelts(Building b) => b.Kind is BKind.Blacksmith or BKind.Foundry or BKind.Kiln or BKind.Power;

    /// <summary>Walks to the stove, sees to it and to the lamp. With B = 1 everything goes out for the night.</summary>
    int HearthStep(Person p, PlanStep s)
    {
        var b = B(s.A); if (b == null || p.In != b.Id) return 1; var f = HearthOf(b); var fire = f != null && f.Level == p.Level && (s.B == 1 ? b.Burns : Chilly(b) != b.Burns);
        if (fire && s.C == 0) { var at = new Vector2(f.U + MathF.Cos(f.Rot) * (f.D / 2 + 0.55f), f.V + MathF.Sin(f.Rot) * (f.D / 2 + 0.55f)); if (at.X < 0.4f || at.Y < 0.4f || at.X > b.W - 0.4f || at.Y > b.D - 0.4f) at = new(Math.Clamp(at.X, 0.5f, b.W - 0.5f), Math.Clamp(at.Y, 0.5f, b.D - 0.5f)); var r = s.T > 30 ? 1 : Travel(p, b.Id, f.Level, b.ToWorld(at.X, at.Y), false); if (r == 0) return 0; s.C = 1; s.T = 0; }
        if (fire) p.Dir = b.DirOf(-MathF.Cos(f.Rot), -MathF.Sin(f.Rot)); p.Pose = fire ? Pose.Crouch : Pose.Stand; if (s.T < (fire ? 3.5f : 1.2f)) { if (!fire && s.B < 2 && p.GestureAt < Time - 2) Gesture(p, Gest.Lamp, 1.1f); return 0; }
        if (s.B == 1) { b.Lit = false; if (!Smelts(b)) b.Burns = false; } else { if (Dim || Shell.Cave(b.Kind)) Light(b); else b.Lit = false; if (!Smelts(b)) { if (Chilly(b)) Kindle(b); else b.Burns = false; } } return 1;
    }

    /// <summary>The last one of the staff still in the building.</summary>
    bool LastIn(Person p, Building b) { foreach (var s in b.Biz.Slots) if (s.Worker != p.Id && P(s.Worker) is { Alive: true } q && q.In == b.Id && q.Pose != Pose.Sleep && q.Plan.Exists(x => x.K == Step.Work && x.A == b.Id)) return false; return true; }
    /// <summary>Time to shut: customers are shown out, then the stove is raked out and the lamp turned down.</summary>
    bool ShutUp(Person p, Building b, PlanStep s)
    {
        if (s.C == 1 || p.In != b.Id || !Fronted(b.Kind) || OpenNow(b) || !LastIn(p, b)) return false; s.C = 1; var any = false;
        foreach (var q in PeopleNear(b.Center.X, b.Center.Y, 14)) if (q != p && q.In == b.Id && q.Alive && !q.IsPlayer && q.Pose is not (Pose.Sleep or Pose.HandsUp) && q.Home != b.Id && q.Job != b.Id && q.FoeUntil < Time && q.JailUntil <= Time) { any = true; if (q.Plan.Count > 0 && q.Plan[0].K is Step.Wait or Step.Talk or Step.Drink or Step.EatOut) { q.Plan.Clear(); q.NextThink = Time; } }
        if (any || Within(b.Id)) Say(p, "Closing time! Drink up." is var c && b.Kind == BKind.Saloon ? c : "We are closing now."); p.Doing = $"shutting up {b.Biz.Name}"; p.Plan.Insert(0, new PlanStep(Step.Hearth) { A = b.Id, B = 1 }); return true;
    }

    /// <summary>The player sees to a fire of their own, out of the coal in the house or in their bags.</summary>
    string Stoke(Person p, Building b)
    {
        if (b == null || p.In != b.Id) return null; Gesture(p, Gest.Lamp, 1); if (b.Burns) { b.Burns = false; return "You rake out the fire. What is left will do for tomorrow."; }
        if (b.Fuel <= 0 && b.Stock[(int)G.Coal] + b.Stock[(int)G.Log] <= 0) { if (Move(p.Inv, b.Stock, G.Coal, 1) == 0 && Move(p.Inv, b.Stock, G.Log, 1) == 0) return "There is no coal in the house and none in your bags. The general store sells it by the sack."; } return Kindle(b) ? null : "It will not take.";
    }
    string Lamps(Person p, Building b)
    {
        if (b == null || p.In != b.Id) return null; Gesture(p, Gest.Lamp, 1); if (b.Lit) { b.Lit = false; return null; } if (b.Oil <= 0 && b.Stock[(int)G.Kerosene] <= 0) Move(p.Inv, b.Stock, G.Kerosene, 1); return Light(b) ? null : "The lamps are dry. They take kerosene.";
    }

    // ------------------------------------------------------------------ every stove and lamp in the territory

    [JsonIgnore] int _sweep = -1; [JsonIgnore] int[] _up = [], _abed = []; public bool Stoked;
    void HearthTick()
    {
        if (!Stoked) { Stoked = true; foreach (var b in Buildings) { b.Lit = b.Burns = false; b.Smoke = 0; b.Fuel = 200 + Mx.Hash01(b.Id, 91) * 700; b.Oil = 400 + Mx.Hash01(b.Id, 92) * 2500; } }
        if (++_sweep >= 40 || _up.Length < Buildings.Count) { _sweep = 0; if (_up.Length < Buildings.Count) { _up = new int[Buildings.Count + 16]; _abed = new int[Buildings.Count + 16]; } Array.Clear(_up); Array.Clear(_abed); foreach (var p in People) if (p.In >= 0 && p.Alive && !p.Gone && !p.Out) (p.Pose == Pose.Sleep ? _abed : _up)[p.In]++; }
        for (var i = _sweep; i < Buildings.Count; i += 40) See(Buildings[i], 40 * Dt);
    }
    void See(Building b, float m)
    {
        if (!b.Done || b.Ruined) { b.Lit = b.Burns = b.Bright = false; b.Smoke = 0; return; }
        if (b.Burns) { b.Fuel -= m * (Bakes(b) ? 4 : 1); if (b.Fuel <= 0) { b.Fuel = 0; b.Burns = false; } } if (!b.Lit) b.Bright = false; else if (!b.Bright) { b.Oil -= m; if (b.Oil <= 0) { b.Oil = 0; b.Lit = false; } }
        if (b.Kind == BKind.Power) { b.Burns = T(b.Town) is { PowerOn: true }; if (b.Burns) b.Lit = b.Bright = true; } b.Smoke = b.Burns ? Math.Max(b.Smoke - m * 0.02f, b.Kind == BKind.Power ? 1 : 0.42f) : Math.Max(0, b.Smoke - m * 0.03f);
        if (b.Kind == BKind.Power && b.Burns) return; // it lights itself
        if (b.Kind == BKind.Hideout) { b.Lit = _up[b.Id] > 0 && Dim; if (_up[b.Id] > 0 && TempAt(b) < 16) b.Smoke = Math.Max(b.Smoke, 0.5f); return; } // they burn what lies about
        if (Fronted(b.Kind) && b.Biz is { Closed: false } || Ours(b.Owner)) return; // shopkeepers see to their own, and so does the player
        var up = _up[b.Id]; var h = Hour; if (up > 0 && (Dim || Shell.Cave(b.Kind))) Light(b); else b.Lit = false; if (Smelts(b)) return;
        var cook = up > 0 && Specs.IsHome(b.Kind) && h is (> 5.5f and < 8) or (> 17.5f and < 19.5f); if (cook || up > 0 && TempAt(b) < (b.Burns ? 13 : 10) || _abed[b.Id] > 0 && TempAt(b) < 1) Kindle(b); else b.Burns = false;
    }
    /// <summary>How much of the cold outside gets into a room without a fire.</summary>
    float Draughty(Person p) => p.In >= 0 && TempAt(p.Pos) < -3 && !Buildings[p.In].Burns ? Mx.Sat((-3 - TempAt(p.Pos)) / 45f) * (1.2f - p.Cloth * 0.8f) : 0;
}
