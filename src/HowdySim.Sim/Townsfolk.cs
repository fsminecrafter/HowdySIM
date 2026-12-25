using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>
/// What draws people to a new town and what they do when they get there. Every reason is written down with its weight, so
/// the mayor can read why nobody comes. Whoever steps off the train has savings and mostly a plan: a farm, a shop, a pit.
/// If there is ground set aside for it they buy planks and break ground; if not they say so.
/// </summary>
public sealed partial class World
{
    // ------------------------------------------------------------------ reasons to come

    /// <summary>How much people back East want to come here, about nought to one, and why.</summary>
    public (float all, List<(string why, float by)> parts) Allure(Town t)
    {
        var l = new List<(string, float)>(); void Add(string s, float v) { if (MathF.Abs(v) > 0.012f) l.Add((s, v)); } int homes = 0, beds = 0, open = 0, places = 0, law = 0, lit = 0; foreach (var b in Buildings) { if (b.Town != t.Id || !b.Done || b.Ruined) continue; places++; if (Specs.IsHome(b.Kind) && b.Kind != BKind.Hideout) { homes++; beds += Math.Max(0, b.Spec.Beds - b.Folk.Count); } if (b.Biz is { Closed: false } z) { foreach (var s in z.Slots) if (s.Worker < 0) open++; else if (b.Kind == BKind.Sheriff) law++; } if (b.Kind == BKind.Power && b.Biz is { Closed: false }) lit = 1; }
        var sites = Projects.Count(p => !p.Done && p.Town == t.Id); var idle = Math.Max(0, t.Jobless - 5 - sites * 2); var without = Homeless(t.Id) - 6 - sites; var want = Wanted(t); var gaps = want.Count(w => RoomFor(t, UseOf(w.kind)));
        Add("Free land and a new start", 0.26f); Add(t.Earth > t.Ores ? "Good earth" : "Ore in the hills", (MathF.Max(t.Earth, t.Ores) - 0.45f) * 0.5f); Add("Trades nobody has taken up yet", MathF.Min(0.24f, gaps * 0.045f)); Add("Places that want hands", MathF.Min(0.2f, open * 0.03f)); var camp = Mx.Smooth(3, 20, Day - t.Born); /* nobody expects a job and a bed of a place that is being staked out */ Add("People without work", -camp * MathF.Min(0.45f, idle * 0.035f / (1 + t.Pop / 90f))); Add("People without a roof", -(0.15f + 0.85f * camp) * MathF.Min(0.3f, MathF.Max(0, without - beds) * 0.022f));
        Add(t.Tax > 4 ? "The house tax" : "A low house tax", Math.Clamp((4 - t.Tax) * 0.016f, -0.32f, 0.07f)); Add(t.Levy > 4 ? "What the town takes from shops" : "Low taxes on trade", Math.Clamp((4 - t.Levy) * 0.022f, -0.34f, 0.09f)); Add("Fear", -t.Fear * 0.8f); Add("Bad blood in the town", -MathF.Max(0, t.Temper - 0.1f) * 0.6f); Add(t.Police ? "A police force" : "Somebody keeps the peace", law > 0 ? t.Police ? 0.09f : 0.06f : 0); if (t.Pop > 30 && law == 0) Add("No law", -0.08f);
        var rail = Buildings.Exists(b => b.Kind == BKind.Station && b.Town == t.Id && b.Done && StopB.Contains(b.Id)); Add(rail ? "The train stops here" : "A long way from the train", rail ? 0.2f : -0.06f); Add("Electric light", lit > 0 && t.PowerOn ? 0.1f : 0); Add("Street lamps", t.LampX.Count > 0 ? 0.03f : 0); Add("Paved streets", t.Streets.Count(s => s.Paved) * 0.03f); Add("A church and a school", (CountAll(t.Id, BKind.Church) > 0 ? 0.03f : 0) + (CountAll(t.Id, BKind.School) > 0 ? 0.04f : 0)); Add("Notices in the Eastern papers", t.Fame * 0.5f); Add("It is getting crowded", -MathF.Max(0, t.Pop - 60) / 700f); if (places == 0) Add("Nothing stands there yet", -0.22f);
        if (t.Founder >= 0 && Day - t.Born > 2) { var meals = Pot(t); foreach (var b in Buildings) if (b.Town == t.Id && b.Done && !b.Ruined && b.Biz is { Closed: false } && b.Kind is BKind.Store or BKind.Bakery or BKind.Farm) meals += Meals(b.Stock); Add("Hardly enough to eat", -0.7f * Mx.Sat(1 - meals / (6f * Math.Max(4, t.Pop)))); } // word gets round where the kettles are empty
        var sum = 0f; foreach (var (_, v) in l) sum += v; return (Math.Clamp(sum, 0, 1.3f), l);
    }
    /// <summary>What the town could do with, and how badly. The soil, the rock and the woods decide what the land can feed.</summary>
    public List<(BKind kind, float much)> Wanted(Town t)
    {
        var l = new List<(BKind, float)>(); int N(BKind k) { var n = 0; foreach (var b in Buildings) if (b.Kind == k && b.Town == t.Id && !b.Ruined && b.Biz is not { Closed: true }) n++; return n; } void Try(BKind k, float w) { if (w > 0) l.Add((k, w)); } var pop = t.Pop;
        Try(BKind.Store, N(BKind.Store) == 0 ? 1.6f : pop / MathF.Max(1, N(BKind.Store)) > 100 ? 0.9f : 0); Try(BKind.Carpenter, N(BKind.Carpenter) == 0 && pop > 5 ? 1.2f : 0); Try(BKind.Saloon, N(BKind.Saloon) == 0 && pop > 9 ? 0.9f : pop / MathF.Max(1, N(BKind.Saloon)) > 85 ? 0.8f : 0);
        var farms = N(BKind.Farm); if (t.Earth > 0.3f) { Try(BKind.Farm, farms < 1 + t.Earth * 7 && farms < 1 + pop / 6 ? 0.7f + t.Earth * 0.6f - farms * 0.07f : 0); Try(BKind.Ranch, N(BKind.Ranch) < 1 + t.Earth * 2 && pop > 12 ? 0.45f - N(BKind.Ranch) * 0.15f : 0); }
        if (t.Ores > 0.25f) { var pits = N(BKind.CoalMine) + N(BKind.IronMine) + N(BKind.CopperMine) + N(BKind.GoldMine) + N(BKind.Quarry); if (pits < 1 + t.Ores * 4 && pits < 1 + pop / 9) { Try(BKind.IronMine, N(BKind.IronMine) == 0 ? 0.9f * t.Ores + 0.2f : 0.25f); Try(BKind.CoalMine, N(BKind.CoalMine) == 0 ? 0.9f * t.Ores + 0.2f : 0.3f); Try(BKind.Quarry, N(BKind.Quarry) == 0 ? 0.5f : 0); Try(BKind.CopperMine, N(BKind.CopperMine) == 0 && pits > 1 ? 0.4f : 0); Try(BKind.GoldMine, t.Ores > 0.6f && N(BKind.GoldMine) == 0 && pits > 2 ? 0.35f : 0); } }
        if (t.Woods > 0.3f) { Try(BKind.LumberCamp, N(BKind.LumberCamp) < 1 + t.Woods * 2 && pop > 6 ? 0.75f * t.Woods + 0.1f - N(BKind.LumberCamp) * 0.2f : 0); Try(BKind.Sawmill, N(BKind.Sawmill) == 0 && N(BKind.LumberCamp) > 0 ? 0.8f : 0); }
        Try(BKind.Boarding, pop > 14 && Homeless(t.Id) > 4 && N(BKind.Boarding) < 1 + pop / 70 ? 1.0f : 0); Try(BKind.Blacksmith, N(BKind.Blacksmith) == 0 && pop > 16 ? 0.7f : 0); Try(BKind.Livery, N(BKind.Livery) == 0 && pop > 14 ? 0.7f : 0); Try(BKind.Doctor, N(BKind.Doctor) == 0 && pop > 24 ? 0.7f : 0); Try(BKind.Bakery, N(BKind.Bakery) == 0 && pop > 28 ? 0.6f : 0); Try(BKind.Mill, N(BKind.Mill) == 0 && farms > 1 && pop > 24 ? 0.4f : 0);
        Try(BKind.Barber, N(BKind.Barber) == 0 && pop > 40 ? 0.45f : 0); Try(BKind.Tailor, N(BKind.Tailor) == 0 && pop > 46 ? 0.45f : 0); Try(BKind.Undertaker, N(BKind.Undertaker) == 0 && pop > 40 ? 0.4f : 0); Try(BKind.Gunsmith, N(BKind.Gunsmith) == 0 && pop > 50 ? 0.4f : 0); Try(BKind.Hotel, N(BKind.Hotel) == 0 && pop > 55 ? 0.45f : 0); Try(BKind.News, N(BKind.News) == 0 && pop > 70 ? 0.35f : 0); Try(BKind.Kiln, N(BKind.Kiln) == 0 && pop > 45 ? 0.35f : 0); Try(BKind.Leather, N(BKind.Leather) == 0 && N(BKind.Ranch) > 0 && pop > 40 ? 0.35f : 0); return l;
    }

    /// <summary>Once a day: word gets about, and some make up their minds.</summary>
    void DrawFolk(Town t)
    {
        var a = Allure(t).all; var n = MathF.Max(0, a - 0.05f) * (6 + t.Pop * 0.035f); var c = (int)n + (R.Chance(n - (int)n) ? 1 : 0); t.Awaited = Math.Min(14, t.Awaited + c); if (Other(t.Founder) && t.Treasury > WagonPrice * 4 && Fleet(t).Count < Math.Min(3, 1 + t.Pop / 14) && Backlog(t) > 7) BuyWagon(t);
        if (t.Due > 0 && t.Treasury > 22000) { var pay = Math.Min(t.Due, (t.Treasury - 22000) / 3); if (pay >= 100) { t.Treasury -= pay; using var served = As(t.DueTo); Me.Bank += pay; t.Due -= pay; Toast(t.Due > 0 ? $"{t.Name} has paid {Goods.Money(pay)} into your account at the bank. {Goods.Money(t.Due)} is still to come." : $"{t.Name} has paid back the last of what you put up, {Goods.Money(pay)}. It is at the bank."); } }
    }

    /// <summary>The station people get off at who are bound for a town.</summary>
    Building StopFor(Town t) { Building best = null; var bd = float.MaxValue; foreach (var id in StopB) if (B(id) is { } b) { var d = Vector2.Distance(b.Center, new(t.CX, t.CY)); if (d < bd) { bd = d; best = b; } } return best; }
    /// <summary>Those bound for the new towns get off the train, with what they have saved and what they mean to do with it.</summary>
    void SetDown(Building st, Func<Town, Trade, float, long, Person> arrive, Func<bool> full)
    {
        foreach (var t in Towns)
        {
            if (t.Founder < 0 || t.Awaited <= 0 || StopFor(t) != st) continue; var want = Wanted(t).Where(w => RoomFor(t, UseOf(w.kind))).ToList(); while (t.Awaited > 0 && !full())
            {
                t.Awaited--; var sum = want.Sum(w => w.much); BKind? aim = null; if (sum > 0 && R.Chance(0.62f)) { var q = R.F(0, sum); foreach (var (k, m) in want) { q -= m; if (q > 0) continue; aim = k; break; } } Person p; if (aim is { } kind) { var cost = EstimateCost(kind, t.Id); p = arrive(t, Specs.Of(kind).Jobs[0].t, R.F(0.35f, 0.7f), (long)(cost * R.F(0.95f, 1.6f)) + 2500 + R.I(5000)); p.Aim = (byte)((int)kind + 1); p.Ambition = MathF.Max(p.Ambition, 0.6f); want.RemoveAll(w => w.kind == kind && kind != BKind.Farm); } else p = arrive(t, R.Pick(new[] { Trade.Laborer, Trade.Laborer, Trade.Carpenter, Trade.Farmer, Trade.Miner, Trade.Teamster, Trade.Lawman, Trade.Hunter }), R.F(0.1f, 0.5f), 1500 + (long)(MathF.Exp(R.Gauss() * 0.8f) * 3000));
                ImportGood(p.Inv, G.Bread, 6); if (R.Chance(aim != null ? 0.5f : 0.28f) && t.Awaited > 0 && !full()) { t.Awaited--; var q = arrive(t, Trade.Laborer, 0.2f, 900); ImportGood(q.Inv, G.Bread, 6); q.Female = !p.Female; Dress(q); q.First = Namer.First(R, q.Female); q.Last = p.Last; p.Spouse = q.Id; q.Spouse = p.Id; p.With(q.Id).Love = q.With(p.Id).Love = 0.8f; p.With(q.Id).Like = q.With(p.Id).Like = 0.7f; }
            }
        }
    }

    // ------------------------------------------------------------------ what they do when they are there

    /// <summary>Everybody who came with a plan looks for a lot, and those with savings and no plan look at what is missing.</summary>
    void Aims(Town t)
    {
        var want = Wanted(t); if (!Planned(t) || HallOf(t) != null) { if (want.Count > 0 && Day % 2 == 0) { /* somebody already here sees the gap */ Person best = null; var bs = 0.9f; foreach (var p in People) if (p is { Alive: true, IsPlayer: false, Aim: 0 } && p.Id != t.Steward && p.Town == t.Id && p.Gang < 0 && p.Navvy < 0 && p.Adult(Day) && p.Age(Day) < 62 && !OwnsOpenBiz(p) && SlotOf(p) is not { MinSkill: > 0.25f }) { var s = p.Ambition + p.Money / 20000f + (p.Job < 0 ? 0.3f : 0) + R.F(0, 0.2f); if (s > bs) { bs = s; best = p; } } if (best != null) { var k = want.OrderByDescending(w => w.much + best.Skill[(int)Specs.Of(w.kind).Jobs[0].t] * 0.8f + (RoomFor(t, UseOf(w.kind)) ? 1 : 0)).First().kind; best.Aim = (byte)((int)k + 1); } } }
        else return; t.Snag = null; var n = 0; foreach (var p in People) if (p is { Alive: true, IsPlayer: false, Aim: > 0 } && p.Town == t.Id && n < 6) { n++; var id = p.Id; Later("aims", () => Pursue(t, P(id))); }
    }
    void Pursue(Town t, Person p)
    {
        if (p is not { Alive: true, Aim: > 0 } || p.Town != t.Id) return; var k = (BKind)(p.Aim - 1); if (OwnsOpenBiz(p) || Projects.Exists(x => !x.Done && x.Payer == p.Id)) { p.Aim = 0; return; } var want = Wanted(t); if (!want.Exists(w => w.kind == k)) { p.Aim = 0; return; } if (Vector2.Distance(p.Pos, new(t.CX, t.CY)) > 420) return; if (Projects.Count(x => !x.Done && x.Town == t.Id && x.Payer != -1) >= 4 + t.Pop / 12) return;
        var tier = TierFor(t, k, p.Money); var name = Specs.Of(k, tier).Name.ToLowerInvariant(); if (!RoomFor(t, UseOf(k))) { Grumble(t, $"{p.Name} would open {An(name)}, but no land is set aside for {UseName(UseOf(k))}."); return; } var cost = EstimateCost(k, t.Id, tier); var need = cost + 2600; if (p.Money < need) { var lack = need - p.Money; if (t.Grants && lack < t.Treasury / 3) { t.Treasury -= lack; p.Money += lack; } else { Grumble(t, $"{p.Name} would open {An(name)}, but is {Goods.Money(lack)} short."); return; } }
        if (SpotFor(t, k, tier) is not { } lot) { Grumble(t, UseOf(k) == Zoned.Wild ? $"{p.Name} is looking for {(k == BKind.LumberCamp ? "timber" : "rock")} on the land set aside, and finds none." : $"{p.Name} would open {An(name)}, but there is no free lot that size{(Planned(t) ? $" near a street on the land for {UseName(UseOf(k))}" : "")}."); return; }
        Pitch(t, k, p, cost, lot, tier); p.Aim = 0;
    }
    /// <summary>A place for something in a town: beside a street for shops and houses, out on the land for farms and pits.</summary>
    (int x, int y, int f)? SpotFor(Town t, BKind k, Tier c = Tier.Plain) { var s = Specs.Of(k, c); return UseOf(k) is Zoned.Farms or Zoned.Wild ? SpotOut(t, k) : k == BKind.Junk && !Planned(t) ? FindOut(k, t, 70, 170, OutOfSight(t), 3) : FindLot(t, s.W, s.D, UseOf(k) != Zoned.Homes, UseOf(k), k, c); }
    float Stony(float x, float y) { var i = Idx(x, y); return ((Soil)Ground[i] == Soil.Rock ? 0.6f : 0) + (Chart?.Mount(x, y) ?? 0) + Mx.Sat((H[i] - 8) / 16f) * 0.3f; }
    (int x, int y, int f)? SpotOut(Town t, BKind k)
    {
        Func<float, float, float> score = k switch { BKind.LumberCamp or BKind.Trapper => (x, y) => ForestAt(x, y) * 6, BKind.ClayPit => (x, y) => 5 - MathF.Max(0, ShoreOff(x, y)) * 0.05f, BKind.Farm => (x, y) => ((Soil)Ground[Idx(x, y)] is Soil.Grass ? 3 : 0) + Fertile[CIdx(x, y)] * 3, BKind.Ranch => (x, y) => Fertile[CIdx(x, y)] * 5, _ => (x, y) => Stony(x, y) * 6 }; var least = k switch { BKind.LumberCamp => 1.8f, BKind.ClayPit => 0, BKind.Farm or BKind.Ranch or BKind.Trapper => -1e8f, _ => 1.4f }; int pad = k == BKind.Ranch ? 8 : 4, ew = k == BKind.Farm ? 30 : 0, eh = k == BKind.Farm ? 24 : 0;
        if (!Planned(t)) return FindOut(k, t, k == BKind.Farm ? 100 : 85, 420, (x, y) => score(x, y) is var v && v < least ? -1e9f : v, pad, ew, eh, 60, 200) is { } at && score(at.x, at.y) >= least ? at : null;
        var s = Specs.Of(k); var use = UseOf(k); (int x, int y, int f)? best = null; var bs = -1e8f; foreach (var q in t.Quarters) if (q.Use == use) for (var i = 0; i < 90; i++) { var f = R.I(4); int wx = (f & 1) == 0 ? s.W : s.D, wy = (f & 1) == 0 ? s.D : s.W; if (q.W < wx + 4 || q.H < wy + 4) break; int x = q.X0 + 2 + R.I(q.W - wx - 3), y = q.Y0 + 2 + R.I(q.H - wy - 3); var sc = score(x + wx / 2f, y + wy / 2f); if (sc < least || sc <= bs - 2) continue; if (!AreaFree(x - 3, y - 3, wx + 6, wy + 6) || NearRail(x, y) < 24) continue; float lo = 1e9f, hi = -1e9f; for (var j = y; j <= y + wy; j += 4) for (var r = x; r <= x + wx; r += 4) { var h = H[Idx(r, j)]; lo = MathF.Min(lo, h); hi = MathF.Max(hi, h); } sc -= (hi - lo) * 1.1f; if (k == BKind.Farm && !AreaFree(x - 2, y - 2, Math.Min(wx + 26, q.X0 + q.W - x), Math.Min(wy + 20, q.Y0 + q.H - y))) sc -= 2; foreach (var b in BuildingsNear(x, y, 34)) if (!b.Ruined && UseOf(b.Kind) == use) { sc -= 2.5f; break; } if (sc > bs) { bs = sc; best = (x, y, f); } } return best;
    }
    void Pitch(Town t, BKind k, Person p, long cost, (int x, int y, int f) lot, Tier tier = Tier.Plain)
    {
        var b = PlaceBuilding(k, lot.x, lot.y, lot.f, t.Id, tier); var till = Math.Min(p.Money - cost, 20000); p.Money -= cost + till; MakeBiz(b, NewName(k, p, t, tier), p.Id, till); b.Owner = p.Id; StartProject(b, p.Id, cost, UseOf(k) == Zoned.Farms ? "homestead" : "business"); t.LastGrowDay = Day; if (k == BKind.Farm && FieldSpot(b) is { } s) Claim(b, s.x, s.y, s.nx, s.ny); var d = b.Center - new Vector2(t.CX, t.CY);
        Happen(Ev.Built, UseOf(k) is Zoned.Farms or Zoned.Wild ? $"{p.Name} has staked a claim {Compass(d)} of {t.Name} and is raising {An(b.Spec.Name.ToLowerInvariant())}." : $"{p.Name} has broken ground on {An(b.Spec.Name.ToLowerInvariant())} in {t.Name}.", 0.35f, b.Center.X, b.Center.Y, p.Id, place: b.Id, town: t.Id);
    }

    /// <summary>Something that keeps the town from growing, for the mayor to read. The last few are kept.</summary>
    static void Grumble(Town t, string s) { if (t.Snag == null) t.Snag = s; else if (!t.Snag.Contains(s) && t.Snag.Split('\n').Length < 4) t.Snag += "\n" + s; }

    /// <summary>A place without a shop does not go hungry while there is money in the chest: somebody walks to the nearest one with a sack, and shares it out on the main street.</summary>
    void Larder(Town t)
    {
        if (WagonOf(t) != null || t.Treasury < 800 || People.Exists(p => p.Town == t.Id && p.Plan.Exists(s => s.K is Step.Provision or Step.Ration))) return; var have = 0; var heads = 0; Person best = null; var bs = -1f; foreach (var p in People) { if (!p.Alive || p.IsPlayer || p.Town != t.Id || p.Gang >= 0) continue; heads++; have += Meals(p.Inv); if (p.Adult(Day) && p.Age(Day) < 55 && p.Job < 0 && p.JailUntil < Time && p.Health > 70 && p.Rest > 0.35f && p.Navvy < 0 && Vector2.Distance(p.Pos, new(t.CX, t.CY)) < 300) { var s = p.Honest + p.Food; if (s > bs) { bs = s; best = p; } } }
        if (best == null || have >= heads * 4 || FoodShop(best, t, false) != null) return; Building shop = null; var bd = 5800f; foreach (var b in Buildings) if (b.Biz is { Closed: false } && b.Done && !b.Ruined && b.Kind is BKind.Store or BKind.Bakery or BKind.Station && MealOf(b) is var g && g != G.Count && Free(b, g) >= 12) { var d = Vector2.Distance(b.Center, new(t.CX, t.CY)); if (d < bd) { bd = d; shop = b; } } if (shop == null) return;
        Do(best, $"fetching food for {t.Name}", In(shop.Id, Spot.Customer), new PlanStep(Step.Provision) { A = shop.Id, B = t.Id, C = Math.Clamp(heads * 6 - have, 10, 70) }, Go(new(t.CX + R.F(-5, 5), t.CY + R.F(-3, 3))), new PlanStep(Step.Ration) { A = t.Id });
    }
    int ProvisionStep(Person p, PlanStep s)
    {
        p.Pose = Pose.Talk; if (s.T < 8) return 0; if (T(s.B) is not { } t || B(s.A) is not { Biz: not null } b) return 1; for (var k = 0; k < 4 && s.C > 0; k++) { var g = MealOf(b); if (g == G.Count) break; var each = Math.Max(1, Ask(b, g)); var n = (int)Math.Min(Math.Min(Free(b, g) - 4, s.C), t.Treasury / each); if (n <= 0) break; t.Treasury -= n * each; Earn(b, n * each); Move(b.Stock, p.Driving >= 0 ? Vehicles[p.Driving].Cargo : p.Inv, g, n); s.C -= n; } return 1;
    }
    int RationStep(Person p, PlanStep s)
    {
        p.Pose = Pose.Carry; if (s.T < 6) return 0; s.T = 0; if (T(s.A) is not { } t || Meals(p.Inv) <= 6 || s.C++ > 14) return 1; foreach (var q in PeopleNear(p.X, p.Y, 220)) { if (q == p || !q.Alive || q.IsPlayer || q.Town != t.Id || q.Gang >= 0) continue; while (Meals(q.Inv) < 5 && Meals(p.Inv) > 5) if (Meal(p.Inv) is var g && g == G.Count || Move(p.Inv, q.Inv, g, 1) == 0) break; } return 0;
    }

    // ------------------------------------------------------------------ what the mayor orders

    /// <summary>What a mayor can have raised at the town's expense.</summary>
    public static readonly BKind[] ByOrder = [BKind.TownHall, BKind.Sheriff, BKind.Power, BKind.Church, BKind.School];
    /// <summary>Why this public building cannot be ordered at all just now, wherever it is to stand.</summary>
    public string OrderNo(Town t, BKind k)
    {
        if (k != BKind.TownHall && !HallStands(t)) return HallOf(t) == null ? "The town hall comes first. Somebody has to keep the books." : "Wait until the town hall is finished."; if (CountAll(t.Id, k) > 0) return $"{t.Name} has one already."; if (k == BKind.Power && t.Pop < 12) return "There is hardly anybody here to buy the current."; var c = EstimateCost(k, t.Id) * 11 / 10; return t.Treasury < c ? $"It costs about {Goods.Money(c)}, and the chest holds {Goods.Money(t.Treasury)}." : null;
    }
    public string OrderSpot(Town t, BKind k, int x, int y, int f)
    {
        var s = Specs.Of(k); int wx = (f & 1) == 0 ? s.W : s.D, wy = (f & 1) == 0 ? s.D : s.W; if (Vector2.Distance(new(x + wx / 2f, y + wy / 2f), new(t.CX, t.CY)) > (k == BKind.TownHall ? 150 : 320)) return k == BKind.TownHall ? "The hall belongs in the middle of town." : "That is too far out."; if (!AreaFree(x - 1, y - 1, wx + 2, wy + 2)) return "Something is in the way."; if (NearRail(x + wx / 2f, y + wy / 2f) < Math.Max(wx, wy) / 2f + 7) return "Too close to the rails.";
        float lo = 1e9f, hi = -1e9f; for (var j = y; j <= y + wy; j += 3) for (var i = x; i <= x + wx; i += 3) { var h = H[Idx(i, j)]; lo = MathF.Min(lo, h); hi = MathF.Max(hi, h); } return hi - lo > 4.5f ? "The ground is too steep." : null;
    }
    /// <summary>The lot the surveyor would choose: on a street, near the middle.</summary>
    public (int x, int y, int f)? LotFor(Town t, BKind k) { var s = Specs.Of(k); return FindLot(t, s.W, s.D, k != BKind.Power, Zoned.Civic, k); }
    /// <summary>Has a public building raised. The town buys what it needs and pays whoever works on it.</summary>
    public string Order(Town t, BKind k, int x, int y, int f, Person by = null)
    {
        if ((OrderNo(t, k) ?? OrderSpot(t, k, x, y, f)) is { } no) return no; var cost = EstimateCost(k, t.Id) * 11 / 10; t.Treasury -= cost; var b = PlaceBuilding(k, x, y, f, t.Id); b.Owner = -1; MakeBiz(b, k == BKind.TownHall ? $"{t.Name} Town Hall" : NewName(k, null, t), -1, 0); if (k == BKind.TownHall && Ours(t.Founder)) b.Biz.Slots.RemoveAll(s => s.Trade == Trade.Mayor); if (k == BKind.Sheriff) Garrison(t, b); StartProject(b, -1, cost, "civic"); if (by == null) Me.Built++;
        Happen(Ev.Built, $"{(by ?? Player).Name}{(by == null && Keeper(t) != null ? ", who founded the place," : ", the mayor,")} is having {An(b.Spec.Name.ToLowerInvariant())} raised in {t.Name}.", 0.45f, b.Center.X, b.Center.Y, by?.Id ?? You, place: b.Id, town: t.Id); return null;
    }
    /// <summary>As many places on the force as the mayor will pay for.</summary>
    void Garrison(Town t, Building office)
    {
        var l = office.Biz.Slots; t.Officers = Math.Clamp(t.Officers, 1, 8); while (l.Count < t.Officers) l.Add(new Slot { Trade = Trade.Lawman, Wage = t.Police ? 190 : 210 * Pay / 100, MinSkill = 0.1f, VacantDay = Day - 1, Advertised = true }); while (l.Count > t.Officers) { var at = l.FindLastIndex(s => s.Worker < 0); if (at < 0) at = l.Count - 1; if (P(l[at].Worker) is { } w) { Quit(w); Say(w, "So that's that. I'll hand in the badge."); } l.RemoveAt(at); }
        if (office.Done && t.Police && !(office.Biz.Name ?? "").EndsWith("Police")) NameStation(t, office);
    }
    public void SetForce(Town t, int men) { t.Officers = Math.Clamp(men, 1, 8); if (Find(t.Id, BKind.Sheriff) is { Biz: not null } b) Garrison(t, b); }
    /// <summary>Coats, helmets and numbered badges, by mail from the East.</summary>
    public long UniformCost(Town t) => 1400L * Math.Max(1, t.Officers);
    public string Uniform(Town t) { if (t.Police) return "They wear it already."; if (Find(t.Id, BKind.Sheriff) is not { Done: true } b) return "There is no station yet."; var c = UniformCost(t); if (t.Treasury < c) return $"That costs {Goods.Money(c)}, and the chest holds {Goods.Money(t.Treasury)}."; t.Treasury -= c; Ledger.MoneyOut += c; t.Police = true; NameStation(t, b); Garrison(t, b); Happen(Ev.Election, $"{t.Name} has a police force now, with helmets and numbered badges.", 0.6f, b.Center.X, b.Center.Y, You, town: t.Id); return null; }

    /// <summary>Sets both taxes. People notice, and hold it for or against the mayor.</summary>
    public void SetRates(Town t, int tax, int levy, int by_ = -1)
    { if (by_ < 0) by_ = You;
        tax = Math.Clamp(tax, 0, 20); levy = Math.Clamp(levy, 0, 20); var by = (tax - t.Tax) * 0.8f + (levy - t.Levy); if (by == 0) return; t.Tax = tax; t.Levy = levy; foreach (var p in People) if (p.Alive && !p.IsPlayer && p.Id != by_ && p.Town == t.Id && p.Adult(Day)) p.With(by_).Like = Math.Clamp(p.LikeOf(by_) - Math.Clamp(by * (0.02f + p.Greed * 0.02f), -0.08f, 0.2f), -1, 1);
    }
    /// <summary>Puts money into the chest, or takes it out. Whoever takes more than they ever put in is robbing the town, and the town can count.</summary>
    public string Chest(Town t, long c)
    {
        if (c > 0) { c = Math.Min(c, Player.Money); if (c <= 0) return "You have nothing on you."; Player.Money -= c; t.Treasury += c; t.Put += c; return null; }
        c = Math.Min(-c, t.Treasury); if (c <= 0) return "The chest is empty."; t.Treasury -= c; Player.Money += c; var over = Math.Max(0, c - Math.Max(0, t.Put)); t.Put -= c; if (over > 500) { t.Temper = Math.Min(1, t.Temper + over / 60000f); foreach (var p in People) if (p.Alive && !p.IsPlayer && p.Town == t.Id && p.Adult(Day)) p.With(You).Like = Math.Clamp(p.LikeOf(You) - over / 40000f * (0.5f + p.Honest), -1, 1); Happen(Ev.Theft, $"{Player.Name}, the mayor, has taken {Goods.Money(over)} out of the town chest of {t.Name} that was never put in.", 0.5f, t.CX, t.CY, You, town: t.Id); return "That was the town's money. People will hear of it."; } return null;
    }
    /// <summary>For tests: money from outside for the chest, and a building finished at once with goods from outside.</summary>
    public void Treat(Town t, long c) { t.Treasury += c; Ledger.MoneyIn += c; }
    public void Complete(Building b) { if (Projects.Find(p => p.Building == b.Id && !p.Done) is not { } p) return; for (var i = 0; i < Goods.N; i++) { var lack = p.Need[i] - b.Stock[i] - p.Used[i]; if (lack > 0) ImportGood(b.Stock, (G)i, lack); } p.LaborDone = p.Labor; Finish(p); }
    /// <summary>Whoever inherits a town that belonged to a dead mayor has to elect one.</summary>
    void Bequeath(int heir) { foreach (var t in Towns) { if (t.Mayor == You) t.Mayor = -1; if (t.Founder != You) { if (t.DueTo == You) t.Due = 0; continue; } if (t.Steward > 0) Discharge(t); t.Mayor = -1; t.Founder = Math.Max(1, heir); t.Auto = true; t.Due = 0; if (HallOf(t) is { Biz: { } z } && !z.Slots.Exists(s => s.Trade == Trade.Mayor)) z.Slots.Insert(0, new Slot { Trade = Trade.Mayor, Wage = 260 * Pay / 100, VacantDay = Day }); } }
}
