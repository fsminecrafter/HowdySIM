using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>
/// A mayor the founder has hired. It is somebody out of the territory with a temper of their own. They sit in the town hall,
/// divide up the land, lay streets, have the hall, the police station, the railroad and the power house built, and see to the
/// taxes. For that they take a quarter of what the town makes in a day, and never less than two dollars, out of the town chest.
/// </summary>
public sealed partial class World
{
    /// <summary>What a hired mayor takes a day even when the town makes nothing.</summary>
    public const long LeastFee = 200;
    /// <summary>The hired mayor of a town, or nobody when the founder looks after it alone.</summary>
    public Person Keeper(Town t) => t.Steward > 0 && P(t.Steward) is { Alive: true } p ? p : null;
    /// <summary>A quarter of the profit, or two dollars if that is more.</summary>
    public static long FeeOf(long profit) => Math.Max(LeastFee, profit / 4);

    /// <summary>In how much of a hurry somebody is with other people's money: nought sits on the chest, one spends it as it comes in.</summary>
    static float Drive(Person p) => Mx.Sat(0.5f + (p.Ambition - 0.5f) * 1.6f);
    /// <summary>What kind of a mayor somebody would make, in a few words.</summary>
    public static string MayorWay(Person p) => (Drive(p) switch { < 0.36f => "Careful, keeps plenty in the chest", > 0.64f => "In a hurry, builds as soon as there is money", _ => "Steady, builds when it can be afforded" }) + (p.Kind > 0.58f ? " and is easy on taxes." : p.Kind < 0.4f ? " and is hard on taxes." : ".");

    /// <summary>Up to three people who would take the office, as different from each other as can be found.</summary>
    public List<Person> Candidates(Town t)
    {
        var at = new Vector2(t.CX, t.CY); var l = new List<(Person p, float s)>(); foreach (var p in People)
        {
            if (!p.Alive || p.IsPlayer || p.Gone || p.Gang >= 0 || p.Navvy >= 0 || p.Bounty > 0 || p.JailUntil > Time || p.Deputy || p.Badge > 0 || p.Health < 50 || p.Age(Day) is < 27 or > 66 || p.LikeOf(You) < -0.25f || T(p.Town) is not { } o || o.Mayor == p.Id || o.Steward == p.Id || p.Id == t.Founder) continue; var d = Vector2.Distance(new(o.CX, o.CY), at); if (d > 6500) continue;
            l.Add((p, p.Honest * 0.6f + p.Ambition * 0.3f + p.Skill[(int)Trade.Mayor] * 1.5f + p.Skill[(int)Trade.Banker] * 0.8f + (o == t ? 0.4f : 0) + p.LikeOf(You) * 0.4f - d / 9000));
        }
        var r = new List<Person>(); foreach (var (lo, hi) in new[] { (-1f, 0.36f), (0.36f, 0.64f), (0.64f, 2f) }) foreach (var (p, _) in l.Where(q => Drive(q.p) >= lo && Drive(q.p) < hi).OrderByDescending(q => q.s).ThenBy(q => q.p.Id).Take(30)) if (!OwnsOpenBiz(p)) { r.Add(p); break; } return r;
    }

    /// <summary>Puts somebody in charge of a town of one's own. Says why if they will not have it.</summary>
    public string Appoint(Town t, Person p)
    {
        if (t.Founder != You) return $"{t.Name} is not yours to give away."; if (p is not { Alive: true, IsPlayer: false }) return "Nobody by that name."; if (p.Id == t.Steward) return $"{p.Name} is mayor already."; if (t.Treasury < LeastFee) return $"Nobody takes the office before there is {Goods.Money(LeastFee)} in the chest.";
        if (p.Town != t.Id) { var was = p.Job >= 0; if (was) Quit(p); if (MoveTown(p, t, null) is { Ok: false }) return $"{p.Name} cannot get away just now."; } else if (p.Job >= 0) Quit(p);
        if (t.Steward > 0) Discharge(t); t.Steward = t.Mayor = p.Id; t.Unpaid = 0; t.PaidDay = Day; p.Calling = Trade.Mayor; p.Aim = 0; Log(t, $"{p.Name} took office."); Happen(Ev.Election, $"{Player.Name} has put {p.Name} in charge of {t.Name}.", 0.5f, t.CX, t.CY, p.Id, You, town: t.Id); Later("mayor", () => Govern(t)); return null;
    }
    /// <summary>The office is empty again, and the founder decides alone.</summary>
    public void Discharge(Town t)
    {
        var p = P(t.Steward); t.Steward = -1; t.Mayor = You; t.Unpaid = 0; if (HallOf(t) is { Biz: { } z } hall) { if (p != null && p.Job == hall.Id) Quit(p); z.Slots.RemoveAll(s => s.Trade == Trade.Mayor); } if (p is { Alive: true }) Log(t, $"{p.Name} left office.");
    }
    /// <summary>What the mayor has done lately, newest last, with the day.</summary>
    void Log(Town t, string s) { t.Acts ??= new(); t.Acts.Add($"{Day}|{s}"); if (t.Acts.Count > 14) t.Acts.RemoveAt(0); }

    /// <summary>Once an hour: is the mayor still there, have they a desk, are they paid, and is there something to decide?</summary>
    void KeeperHour(Town t)
    { using var served = As(t.Founder);
        if (!Ours(t.Founder)) return; if (t.Steward > 0)
        {
            if (P(t.Steward) is not { Alive: true, Gone: false } p) { var n = P(t.Steward)?.Name ?? "The mayor"; Discharge(t); Toast($"{n}, your mayor in {t.Name}, is dead. The town is without one."); }
            else if (p.Town != t.Id || p.Gang >= 0) { Discharge(t); Toast($"{p.Name} has walked out on {t.Name}. The town is without a mayor."); }
            else
            {
                t.Mayor = p.Id; if (HallOf(t) is { Done: true, Biz: { } z } hall && p.Job != hall.Id && p.JailUntil < Time) { /* the pay is the share, so the post itself carries none */ var s = z.Slots.Find(q => q.Trade == Trade.Mayor); if (s == null) z.Slots.Insert(0, s = new Slot { Trade = Trade.Mayor, Wage = 0, VacantDay = Day }); s.Wage = 0; Hire(hall, s, p); }
                if ((int)Hour is >= 7 and <= 18 && (int)Hour % 2 == 1) Later("mayor", () => Govern(t));
            }
        }
        if (Day > t.PaidDay && Hour >= 6) Settle_(t);
    }
    /// <summary>In the morning the books of the day before are closed, and the mayor takes the share.</summary>
    void Settle_(Town t)
    { using var served = As(t.Founder);
        t.PaidDay = Day; t.TookLast = t.Took; t.RanLast = t.Ran; t.Took = t.Ran = 0; t.FeeLast = 0; if (Keeper(t) is not { } p) return; var fee = FeeOf(t.TookLast - t.RanLast); var pay = Math.Min(fee, t.Treasury); t.Treasury -= pay; p.Money += pay; t.FeeLast = pay; if (pay >= fee) { t.Unpaid = 0; return; }
        if (++t.Unpaid >= 3) { Discharge(t); Toast($"{p.Name} has not been paid for three days and has thrown the keys of {t.Name} on the table."); Happen(Ev.Election, $"{p.Name} has resigned as mayor of {t.Name}. The chest was empty.", 0.45f, t.CX, t.CY, p.Id, town: t.Id); } else Toast($"The chest of {t.Name} is empty. {p.Name} is still owed {Goods.Money(fee - pay)}.");
    }

    // ------------------------------------------------------------------ what a hired mayor decides

    [JsonIgnore] readonly Dictionary<(int town, int what), int> _vain = new(); [JsonIgnore] System.Threading.Tasks.Task<(Spur way, (int x, int y) depot, long cost, string no)> _line; [JsonIgnore] int _lineOf = -1;
    /// <summary>Where a second street may cross the first, how far from the middle and how long to each side, the best place first.</summary>
    static readonly (float off, float half)[] Crossings = [(25, 110), (-25, 110), (45, 110), (-45, 110), (0, 110), (25, 70), (-25, 70), (45, 70), (-45, 70), (25, 45), (-25, 45)];
    bool Vain(Town t, int what, int days) => _vain.TryGetValue((t.Id, what), out var d) && Day - d < days;

    /// <summary>One look at the state of the town, and at most one decision. The land comes first, then the hall, then room for whoever wants to build, and the rest as the chest allows.</summary>
    void Govern(Town t)
    { using var served = As(t.Founder);
        if (Keeper(t) is not { } m || m.JailUntil > Time || !Ours(t.Founder)) return; var drive = Drive(m); var keep = (long)Math.Max(9000 * (1.5f - drive), t.RanLast * (9 - 5 * drive)); bool Spare(long c) => t.Treasury - c >= keep; void Did(string s, bool wire = false) { Log(t, s); if (wire) Toast($"Word from {t.Name}: {s}"); }
        if (t.Quarters.Count == 0 && !t.Auto) { Divide(t); Did("Divided up the land for homes, shops, workshops, farms and timber."); return; }
        if (t.Streets.Count == 1 && !Vain(t, 1, 6)) { var c = t.Streets[0].AlongX; foreach (var (o, r) in Crossings) if ((c ? LayStreet(t, t.CX + o, t.CY - r, t.CX + o, t.CY + r) : LayStreet(t, t.CX - r, t.CY + o, t.CX + r, t.CY + o)) == null) { Did($"Had {t.Streets[^1].Name} staked out."); return; } _vain[(t.Id, 1)] = Day; }
        if (Fleet(t).Count < Math.Min(4, 1 + t.Pop / 12) && Backlog(t) > 6 && !Vain(t, 4, 2) && Spare(WagonPrice) && BuyWagon(t) == null) { _vain[(t.Id, 4)] = Day; Did($"Bought another freight wagon. {Backlog(t)} loads were waiting."); return; }
        if (HallOf(t) == null) { if (Build(BKind.TownHall)) Did("The town hall is ordered.", true); return; }
        if (Pinched(t) is { } use) { if (Extend(t, use.u, use.k, t.Treasury - keep / 2)) { Did(use.u is Zoned.Farms or Zoned.Wild ? $"Set more land aside for {UseName(use.u)}." : $"Laid out {t.Streets[^1].Name} to make room for {UseName(use.u)}."); return; } _vain[(t.Id, 10 + (int)use.u)] = Day; }
        if (!HallStands(t)) return; if (!Vain(t, 2, 2)) { _vain[(t.Id, 2)] = Day; if (Reckon(t, m, keep) is { } s) { Did(s); return; } }
        if (t.Pop >= 18 && Able(BKind.Sheriff) && Build(BKind.Sheriff)) { Did("A police station is ordered.", true); return; }
        if (CountAll(t.Id, BKind.Sheriff) > 0) { var men = Math.Clamp(1 + t.Pop / 28, 1, 7); if (men > t.Officers && Spare(3000)) { SetForce(t, t.Officers + 1); Did($"The force is to be {t.Officers} strong."); return; } if (!t.Police && t.Pop > 80 && Spare(UniformCost(t)) && Uniform(t) == null) { Did("Bought uniforms for the police.", true); return; } }
        if (t.Pop >= 20 && SpurOf(t) == null && CountAll(t.Id, BKind.Station) == 0 && !Vain(t, 3, 9) && Rails_To(t, m, keep)) return;
        if (t.Pop > 26 && Able(BKind.Church) && Build(BKind.Church)) { Did("A church is ordered.", true); return; } if (t.Pop > 38 && Able(BKind.School) && Build(BKind.School)) { Did("A school is ordered.", true); return; }
        if (t.Pop > 55 && Able(BKind.Power) && Build(BKind.Power)) Did("A power house is ordered. There is to be electric light.", true);

        /* one public building at a time, or the wagons bring a little for each and none gets finished */ bool Able(BKind k) => !Projects.Exists(p => !p.Done && p.Town == t.Id && p.Payer == -1 && B(p.Building) is { Kind: not BKind.Station }) && CountAll(t.Id, k) == 0 && !Vain(t, 100 + (int)k, 4) && Spare(EstimateCost(k, t.Id) * 11 / 10);
        bool Build(BKind k) { if (LotFor(t, k) is { } l && Order(t, k, l.x, l.y, l.f, m) == null) return true; _vain[(t.Id, 100 + (int)k)] = Day; return false; }
    }

    /// <summary>Shops along the main street, homes beside and behind them, workshops on the other side, and farms and timber where the ground suits each best.</summary>
    void Divide(Town t)
    {
        var m = t.Streets[0]; float Look(int side) { var sum = 0f; for (var i = -3; i <= 3; i++) for (var j = 1; j <= 3; j++) { int a = i * 105, c = side * (j * 100 + 40), x = t.CX + (m.AlongX ? a : c), y = t.CY + (m.AlongX ? c : a); if (InMap(x, y)) sum += Elder ? Fertile[CIdx(x, y)] * -1 : MathF.Max(Chart.Wood(x, y), Chart.Mount(x, y)); } return sum; }
        var wild = Look(1) > Look(-1) ? 1 : -1; void Z(int a, int c, int b, int d, int side, Zoned u) { int lo = Math.Min(c * side, d * side), hi = Math.Max(c * side, d * side); if (m.AlongX) SetAside(t, t.CX + a, t.CY + lo, b - a, hi - lo, u); else SetAside(t, t.CX + lo, t.CY + a, hi - lo, b - a, u); }
        Z(-400, 125, 400, 400, wild, Zoned.Wild); Z(-400, 125, 400, 400, -wild, Zoned.Farms); Z(-60, 40, 60, 125, -wild, Zoned.Homes); Z(-140, -40, -45, 40, 1, Zoned.Homes); Z(-60, 40, 60, 125, wild, Zoned.Works); Z(-45, -40, 75, 40, 1, Zoned.Shops);
    }
    /// <summary>What people want to build and find no room for.</summary>
    (Zoned u, BKind k)? Pinched(Town t)
    {
        if (t.Auto) return null; if (!Vain(t, 10 + (int)Zoned.Homes, 3) && Homeless(t.Id) > 0 && FindLot(t, Specs.Of(BKind.Cabin).W, Specs.Of(BKind.Cabin).D, false, Zoned.Homes) == null) return (Zoned.Homes, BKind.Cabin); foreach (var (k, _) in Wanted(t).OrderByDescending(w => w.much).Take(5)) { var u = UseOf(k); if (!Vain(t, 10 + (int)u, 3) && SpotFor(t, k) == null) return (u, k); } return null;
    }
    /// <summary>Makes room: another street with land on both sides of it, or another piece of open country.</summary>
    bool Extend(Town t, Zoned u, BKind k, long purse)
    {
        var was = t.Quarters; if (u is Zoned.Farms or Zoned.Wild)
        {
            for (var i = 0; i < 32; i++) { var a = i * MathF.Tau / 16; var r = i < 16 ? 235 : 320; int x = t.CX + (int)(MathF.Cos(a) * r) - 80, y = t.CY + (int)(MathF.Sin(a) * r) - 80; if (was.Exists(q => q.Use is not (Zoned.Farms or Zoned.Wild) && q.Meets(x, y, 160, 160)) || Buildings.Exists(b => b.Town == t.Id && !b.Ruined && UseOf(b.Kind) != u && b.Center.X > x && b.Center.X < x + 160 && b.Center.Y > y && b.Center.Y < y + 160)) continue; if (SetAside(t, x, y, 160, 160, u) == null && SpotOut(t, k) != null) return true; t.Quarters = was; } return false;
        }
        var ways = new List<(Vector2 a, Vector2 b, Street s, float d)>(); void Way(float ax, float ay, float bx, float by) { var (s, no) = StreetFor(t, ax, ay, bx, by); if (no == null && StreetCost(s) <= purse) ways.Add((new(ax, ay), new(bx, by), s, Vector2.Distance(StreetAt(s, s.Len / 2), new(t.CX, t.CY)))); }
        foreach (var o in t.Streets.ToArray())
        {
            foreach (var off in new[] { -64, 64 }) if (o.AlongX) Way(o.X0, o.Y0 + off, o.X0 + Math.Clamp(o.Len, 90, 170), o.Y0 + off); else Way(o.X0 + off, o.Y0, o.X0 + off, o.Y0 + Math.Clamp(o.Len, 90, 170)); foreach (var at in new[] { 0.06f, 0.5f, 0.94f }) foreach (var len in new[] { -130, 130 }) if (o.AlongX) Way(o.X0 + o.Len * at, o.Y0, o.X0 + o.Len * at, o.Y0 + len); else Way(o.X0, o.Y0 + o.Len * at, o.X0 + len, o.Y0 + o.Len * at);
            /* or simply farther along the street there is */ if (o.AlongX) { Way(o.X0 + o.Len, o.Y0, o.X0 + o.Len + 110, o.Y0); Way(o.X0 - 110, o.Y0, o.X0, o.Y0); } else { Way(o.X0, o.Y0 + o.Len, o.X0, o.Y0 + o.Len + 110); Way(o.X0, o.Y0 - 110, o.X0, o.Y0); }
        }
        var z = Specs.Of(k); foreach (var w in ways.OrderBy(q => q.d).Take(9))
        {
            foreach (var side in new[] { -1, 1 }) { int x = w.s.X0, y = w.s.Y0, l = w.s.Len; var (rx, ry, rw, rh) = w.s.AlongX ? (x, side < 0 ? y - 36 : y, l, 36) : (side < 0 ? x - 36 : x, y, 36, l); if (Buildings.Exists(b => b.Town == t.Id && !b.Ruined && UseOf(b.Kind) is var bu && bu != u && bu != Zoned.Civic && b.Center.X > rx && b.Center.X < rx + rw && b.Center.Y > ry && b.Center.Y < ry + rh)) continue; SetAside(t, rx, ry, rw, rh, u); }
            t.Streets.Add(w.s); var room = FindLot(t, z.W, z.D, u != Zoned.Homes, u) != null; t.Streets.Remove(w.s); if (room && LayStreet(t, w.a.X, w.a.Y, w.b.X, w.b.Y) == null) return true; t.Quarters = was;
        }
        return false;
    }
    /// <summary>Every other day the mayor goes over the books: an empty chest asks for taxes, a full one can do without some of them.</summary>
    string Reckon(Town t, Person m, long keep)
    {
        var hard = m.Kind < 0.4f; int top = hard ? 9 : m.Kind > 0.58f ? 5 : 7, low = hard ? 4 : 2; if (t.Treasury < keep && t.TookLast <= t.RanLast + LeastFee && Allure(t).all > 0.12f && t.Temper < 0.4f) { var (a, b) = (Math.Min(top, t.Tax + 1), Math.Min(top, t.Levy + 1)); if (a <= t.Tax && b <= t.Levy) return null; SetRates(t, Math.Max(a, t.Tax), Math.Max(b, t.Levy), m.Id); return $"Raised the taxes to {t.Tax} cents a house and {t.Levy} cents in the dollar."; }
        if (t.Treasury > keep * 4 && (t.Tax > low || t.Levy > low) && (Allure(t).all < 0.3f || t.Temper > 0.35f)) { SetRates(t, t.Tax > low ? t.Tax - 1 : t.Tax, t.Levy > low ? t.Levy - 1 : t.Levy, m.Id); return $"Lowered the taxes to {t.Tax} cents a house and {t.Levy} cents in the dollar."; } return null;
    }
    /// <summary>Has a line surveyed when the chest could pay for one. In the game that is worked out on another core, so that nothing stands still meanwhile.</summary>
    bool Rails_To(Town t, Person m, long keep)
    {
        if (RailX.Count < 2 || StopS.Count == 0) return false; var at = new Vector2(t.CX, t.CY); var near = RailNearest(at.X, at.Y, out var far, out _); if (t.Treasury - LinePrice(far, at, near) * 23 / 20 < keep) return false; (Spur, (int, int), long, string) plan;
        if (!Paced) plan = PlanRail(t); else if (_line == null) { _lineOf = t.Id; _line = System.Threading.Tasks.Task.Run(() => PlanRail(t)); return true; } else { if (!_line.IsCompleted) return true; var l = _line; _line = null; if (_lineOf != t.Id || !l.IsCompletedSuccessfully) return false; plan = l.Result; }
        if (plan.Item4 != null || t.Treasury - plan.Item3 < keep / 2 || OrderRail(t, plan, m) != null) { _vain[(t.Id, 3)] = Day; return false; } Log(t, "Ordered a railroad and a depot."); Toast($"Word from {t.Name}: A railroad and a depot are ordered."); return true;
    }
}
