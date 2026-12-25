using System.Numerics;

namespace HowdySim.Sim;

/// <summary>
/// How the territory grows without being told to. Farmers buy the land next door and break it for another field,
/// hands with savings file on homesteads of their own, shops that cannot keep up take on help, families move to
/// better houses, towns open relief kitchens. Every acre is dug, fenced and paid for by somebody.
/// </summary>
public sealed partial class World
{
    /// <summary>How many days everybody could eat from what is stored in the territory today.</summary>
    public float FoodDays = 20;
    static readonly int[] _keep = [20, 16, 12, 9, 9, 9, 12, 18, 26, 32, 32, 26];
    /// <summary>How many days' food people like to see put by at this time of the year. The most before winter.</summary>
    public float FoodGoal => _keep[Cal.Month(Day)];
    public bool Lean => FoodDays < FoodGoal * 0.6f;

    void CountFood()
    {
        double m = 0; var n = 0; foreach (var b in Buildings) { if (!b.Done) continue; var s = b.Stock; m += s[(int)G.Bread] + s[(int)G.Meat] * 1.5 + s[(int)G.Fish] + s[(int)G.Vegetables] + s[(int)G.Canned] + s[(int)G.Flour] * 2 + s[(int)G.Wheat] * 1.7; }
        foreach (var p in People) if (p.Alive && !p.Gone) n++; FoodDays = (float)(m / Math.Max(1, n * 1.8));
    }
    /// <summary>What the railroad brings on top of its usual freight when the territory cannot feed itself.</summary>
    int ReliefFreight(G g)
    {
        if (g is not (G.Flour or G.Canned) || StopB.Count == 0) return 0; var lack = FoodGoal - FoodDays; if (lack <= 0) return 0; var n = 0; foreach (var t in Towns) n += t.Pop;
        var meals = lack * n * 1.8f * 0.2f / StopB.Count; return (int)Math.Min(g == G.Flour ? 500 : 500, g == G.Flour ? meals * 0.6f / 2 : meals * 0.4f);
    }

    /// <summary>The town pays for a meal for those who have nothing.</summary>
    void Relief(Town t)
    {
        var fed = 0; foreach (var p in People) { if (!p.Alive || p.IsPlayer || p.Town != t.Id || p.Gang >= 0 || p.Food > 0.4f || p.Money > 60 || t.Treasury < 3000) continue; if (!p.Adult(Day) && (P(p.Mother) is { Alive: true, Money: > 200 } || P(p.Father) is { Alive: true, Money: > 200 })) continue; var c = 70 - p.Money; if (c <= 0) continue; t.Treasury -= c; p.Money += c; fed++; }
        if (fed >= 6 && Time - t.LastRelief > 1440 * 12) { t.LastRelief = Time; Happen(Ev.Trade, $"The council of {t.Name} is paying for meals for {fed} people who have nothing.", 0.35f, t.CX, t.CY, t.Mayor, town: t.Id); }
    }

    // ------------------------------------------------------------------ land

    /// <summary>A day's decisions about growing, taken one household and one business at a time.</summary>
    void DayGrowthSteps()
    {
        Later("count food", CountFood); foreach (var t in Towns) Later("relief", () => Relief(t));
        for (var i = 0; i < Buildings.Count; i++) if (Buildings[i] is { Done: true, Biz: { Closed: false } } b) { if (b.Kind == BKind.Farm) Later("farm land", () => Broaden(b)); else Later("enlarge", () => Enlarge(b)); if (b.Kind == BKind.Ranch) Later("herds", () => Restock(b)); }
        Later("count beasts", CountBeasts); for (var i = 0; i < Buildings.Count; i++) if (Buildings[i] is { Done: true, Kind: BKind.Farm, Biz: not null } b) Later("livestock", () => Husband(b)); Later("field trade", FieldTrade);
        if (Counties.Count < 2) { Later("homestead", () => Homestead(null)); Later("outland works", () => OutWorks(null)); } else foreach (var c in Counties) { Later("homestead", () => Homestead(c)); Later("outland works", () => OutWorks(c)); }
    }

    public int FieldsOf(int farm) { var n = 0; foreach (var f in Fields) if (f.Farm == farm) n++; return n; }

    /// <summary>Is there room for a field here? Trees may stand on it, since they can be felled. Returns a score, or a very low number if not.</summary>
    float FieldScore(int x, int y, int w, int h)
    {
        if (x < 8 || y < 8 || x + w > S - 8 || y + h > S - 8 || NearRail(x + w / 2f, y + h / 2f) < 30) return -1e9f; foreach (var t in Towns) if (t.Pop > 0 && Vector2.Distance(new(x + w / 2f, y + h / 2f), new(t.CX, t.CY)) < t.Zone * 0.8f) return -1e9f;
        bool Bad(long c) { ref var q = ref At(c); return (q.Block & (byte)(Blk.Wall | Blk.Water | Blk.Fence)) != 0 || q.WaterD > 0 || q.Paving != 0 || (Soil)q.Ground is Soil.Tilled or Soil.Rock or Soil.Desert; }
        for (var i = x - 2; i < x + w + 2; i++) if (Bad((y + h / 2) * Row + i)) return -1e9f; for (var j = y - 2; j < y + h + 2; j++) if (Bad(j * Row + x + w / 2)) return -1e9f; if (Taken(x - 1, y - 1, w + 2, h + 2, false)) return -1e9f; float fert = 0, lo = 1e9f, hi = -1e9f, worn = 0; var n = 0; var stuck = 0;
        for (var j = y - 2; j < y + h + 2; j++) for (var i = x - 2; i < x + w + 2; i++)
        {
            var c = j * Row + i; if ((Block[c] & (byte)(Blk.Wall | Blk.Water | Blk.Fence)) != 0 || WaterD[c] > 0 || Paving[c] != 0) return -1e9f; var s = (Soil)Ground[c]; if (s is Soil.Tilled or Soil.Rock or Soil.Desert) return -1e9f;
            if ((Block[c] & (byte)Blk.Thing) != 0) stuck++; if (Wear[c] > 90) worn++; if ((i + j) % 4 == 0) { var z = H[c]; lo = Math.Min(lo, z); hi = Math.Max(hi, z); fert += Fertile[CIdx(i, j)]; n++; }
        }
        if (hi - lo > 3.4f || worn > 26) return -1e9f;
        var trees = 0; foreach (var t in TreesNear(x + w / 2f, y + h / 2f, Math.Max(w, h))) if (t.X > x - 2 && t.Y > y - 2 && t.X < x + w + 2 && t.Y < y + h + 2 && !t.Dead) trees++; if (stuck > trees) return -1e9f; // a boulder nobody can shift
        return fert / Math.Max(1, n) * 3 - trees * 0.12f - (hi - lo) * 0.2f - worn * 0.03f;
    }

    /// <summary>The best unbroken land beside this farm, looking out from the house and from each of its fields.</summary>
    (int x, int y, int nx, int ny)? FieldSpot(Building b, bool far = false)
    {
        (int x, int y, int nx, int ny)? best = null; var bs = -1e8f; var from = new List<(int x, int y, int w, int h, int gap)> { (b.X0, b.Y0, b.WX, b.WY, 5) }; foreach (var f in Fields) if (f.Farm == b.Id) from.Add((f.X0, f.Y0, f.NX * 2, f.NY * 2, 4)); if (far) foreach (var q in from.ToList()) { from.Add((q.x, q.y, q.w, q.h, 16)); from.Add((q.x, q.y, q.w, q.h, 34)); }
        foreach (var (x, y, w, h, gap) in from) foreach (var (nx, ny) in new[] { (22, 14), (14, 22), (18, 12), (12, 18), (13, 9), (9, 13), (9, 9) }) for (var dy = -1; dy <= 1; dy++) for (var dx = -1; dx <= 1; dx++)
        {
            if (dx == 0 && dy == 0) continue; int fw = nx * 2, fh = ny * 2, px = dx > 0 ? x + w + gap : dx < 0 ? x - gap - fw : x, py = dy > 0 ? y + h + gap : dy < 0 ? y - gap - fh : y; var s = FieldScore(px, py, fw, fh); if (s < -1e8f) continue;
            s += nx * ny * 0.008f - Vector2.Distance(new(px + nx, py + ny), b.Center) * 0.02f; if (s > bs) { bs = s; best = (px, py, nx, ny); }
        }
        return best;
    }

    /// <summary>New land is only grass with stakes at its corners until somebody has felled, broken and fenced it.</summary>
    public Field Claim(Building farm, int x, int y, int nx, int ny)
    {
        var n = nx * ny; var f = new Field { Id = Fields.Count, Farm = farm.Id, X0 = x, Y0 = y, NX = nx, NY = ny, Growth = new float[n], Health = new float[n], State = new byte[n], Fence = 0, Bought = Day }; Array.Fill(f.State, (byte)2); Fields.Add(f); return f;
    }
    public long FieldPrice(int nx, int ny) => nx * ny * 4 * 4;

    /// <summary>Would another field pay? The farmer looks at prices, at the hands there are and at what is in the till.</summary>
    void Broaden(Building b)
    {
        var z = b.Biz; if (Ours(z.Owner) || Hard(b)) return; var m = Cal.Month(Day); var rich = z.Till > 20000; if (m is 10 or 11 || !R.Chance(rich ? 0.6f : 0.3f)) return; var have = 0; foreach (var f in Fields) if (f.Farm == b.Id) { have++; if (f.Fence >= 0) { z.Balk = "the last field is not broken yet"; return; } }
        var hands = z.Slots.Count(s => s.Worker >= 0); var most = Math.Min(8, z.Slots.Count + 1); if (hands < z.Slots.Count - 1) { z.Balk = "we are short of hands"; return; }
        if (have >= most) { if (have < 8 && z.Slots.Count < 8 && z.Till > 9000 && hands == z.Slots.Count) TakeOn(b); return; }
        if (b.Stock[(int)G.Wheat] + b.Stock[(int)G.Corn] + b.Stock[(int)G.Vegetables] > (rich ? 1300 : 450)) { z.Balk = "we cannot sell what we have"; return; } // the barn is full of what nobody has bought yet
        var pay = Math.Max(z.Mult[(int)G.Wheat], z.Mult[(int)G.Vegetables]); if (pay < 0.85f && FoodDays > FoodGoal + 10) { z.Balk = "prices are too low"; return; }
        var owner = P(z.Owner) is { Alive: true } o ? o : null; var price = FieldPrice(18, 12); var purse = z.Till + (owner?.Money ?? 0) / 2; if (purse < price + 3500) { z.Balk = "there is no money for it"; return; } if (FieldSpot(b, rich) is not { } s) { z.Balk = "there is no good ground left beside us"; return; } z.Balk = null;
        price = FieldPrice(s.nx, s.ny); var till = Math.Min(z.Till, price); z.Till -= till; if (till < price) owner.Money -= price - till; var t = T(b.Town); if (t != null) t.Treasury += price; else Ledger.MoneyOut += price; var nf = Claim(b, s.x, s.y, s.nx, s.ny); SetWants(b);
        Happen(Ev.Land, $"{owner?.Name ?? z.Name} has bought {s.nx * s.ny / 12} acres beside {(owner != null ? z.Name : "the farm")} to break for another field.", 0.35f, nf.X0 + s.nx, nf.Y0 + s.ny, owner?.Id ?? -1, place: b.Id, town: b.Town);
    }

    /// <summary>The hard part of a new field: felling what stands on it, turning the sod and fencing it.</summary>
    List<PlanStep> BreakDuty(Person p, Building b)
    {
        foreach (var f in Fields)
        {
            if (f.Farm != b.Id || f.Fence < 0) continue; int w = f.NX * 2, h = f.NY * 2; var sod = 0; foreach (var s in f.State) if (s == 2) sod++;
            if (sod > 0)
            {
                foreach (var t in TreesNear(f.X0 + f.NX, f.Y0 + f.NY, Math.Max(w, h))) if (t.X > f.X0 - 2 && t.Y > f.Y0 - 2 && t.X < f.X0 + w + 2 && t.Y < f.Y0 + h + 2 && !t.Dead)
                { if (t.Stump && !t.Down) { t.Dead = true; Unblock(t); continue; } if (t.Marked >= 0 && t.Marked != p.Id && P(t.Marked) is { Alive: true } o && o.Plan.Exists(q => q.K is Step.Fell or Step.Buck && q.A == t.Id)) continue; t.Marked = p.Id; p.Doing = "clearing land"; return [new PlanStep(Step.Fell) { A = t.Id }, new PlanStep(Step.Buck) { A = t.Id }, In(b.Id, Spot.Work), new PlanStep(Step.Unload) { A = b.Id }]; }
                var plan = new List<PlanStep>(); for (var i = 0; i < f.N && plan.Count < 8; i++) if (f.State[i] == 2 && !Claimed(f.Id, i, p)) plan.Add(new PlanStep(Step.Plot) { A = f.Id, B = i }); if (plan.Count > 0) { p.Doing = "breaking new ground"; return plan; }
                continue;
            }
            if (f.Fence >= f.Round) { f.Fence = -1; SetWants(b); Happen(Ev.Land, $"The new field at {b.Biz.Name} is broken and fenced.", 0.2f, f.X0 + f.NX, f.Y0 + f.NY, b.Biz.Owner, place: b.Id, town: b.Town); continue; }
            if (b.Stock[(int)G.Plank] < 2 || People.Exists(q => q != p && q.Job == b.Id && q.Plan.Exists(s => s.K == Step.Fence))) continue; Move(b.Stock, p.Inv, G.Plank, Math.Min(6, b.Stock[(int)G.Plank])); p.Doing = "putting up a fence"; return [new PlanStep(Step.Fence) { A = f.Id }, new PlanStep(Step.Unload) { A = b.Id, B = 1 }];
        }
        return null;
    }

    int FenceStep(Person p, PlanStep s)
    {
        var f = Fields[s.A]; if (f.Farm < 0 || f.Fence < 0 || f.Fence >= f.Round) return 1; var (x, y, gate) = f.Post(f.Fence); var q = new Vector2(x + 0.5f, y + 0.5f); var inner = new Vector2(Math.Clamp(q.X, f.X0 + 0.6f, f.X0 + f.NX * 2 - 0.6f), Math.Clamp(q.Y, f.Y0 + 0.6f, f.Y0 + f.NY * 2 - 0.6f));
        if (Vector2.Distance(p.Pos, inner) > 1.2f) { var r = Reach(p, s, inner, 1.2f); return r < 0 ? 1 : 0; }
        p.Dir = MathF.Atan2(q.Y - p.Y, q.X - p.X); p.Pose = Pose.Hammer; if (s.T < 1.1f) return 0; s.T = 0; if (R.Chance(0.5f)) Emit(Fxk.Hammer, p.X, p.Y, 1);
        if (f.Fence % 6 == 0 && !Use(p.Inv, G.Plank, 1)) return 1; f.Fence++; var c = Idx(x, y);
        if (!gate && InMap(x, y) && Block[c] == 0 && Paving[c] == 0 && Wear[c] < 110) { Block[c] |= (byte)Blk.Fence; Touch(x, y); } // a worn path keeps its gap
        return f.Fence >= f.Round ? 1 : 0;
    }

    // ------------------------------------------------------------------ hands, herds and new places

    /// <summary>One more place at the bench, at the ordinary wage.</summary>
    void TakeOn(Building b)
    {
        var j = b.Spec.Jobs[0]; b.Biz.Slots.Add(new Slot { Trade = j.t, Wage = j.wage * Pay / 100, MinSkill = j.skill, VacantDay = Day }); Happen(Ev.Hired, $"{b.Biz.Name} is looking for another {Specs.TradeName(j.t)}.", 0.2f, b.Center.X, b.Center.Y, b.Biz.Owner, place: b.Id, town: b.Town);
    }

    /// <summary>A freight company with more loads waiting than it can shift takes on drivers and builds wagons for them.</summary>
    void MoreWagons(Building b)
    {
        var z = b.Biz; var wagons = 0; foreach (var v in Vehicles) if (v.Biz == b.Id && v.Kind == VehicleKind.Wagon && !v.Gone) wagons++; var waiting = 0; foreach (var h in Hauls) if (h.State == HaulState.Waiting && h.Far && Time - h.Made > 240) waiting++;
        if (waiting > 24 && z.Slots.Count < 10 && z.Slots.Count <= wagons + 1 && z.Till > 3000 && !z.Slots.Exists(s => s.Worker < 0) && R.Chance(0.5f)) TakeOn(b);
        if (wagons >= z.Slots.Count || b.Stock[(int)G.Plank] < 24 || b.Stock[(int)G.Iron] < 2) return; Use(b.Stock, G.Plank, 24); Use(b.Stock, G.Iron, 2); int x = (int)b.Front.X, y = (int)b.Front.Y; if (!NearestOpen(ref x, ref y, 8)) return;
        Vehicles.Add(new Vehicle { Id = Vehicles.Count, Kind = VehicleKind.Wagon, Biz = b.Id, X = x + 0.5f, Y = y + 0.5f, LastX = x + 0.5f, LastY = y + 0.5f, Dir = b.DirOf(1, 0) }); Happen(Ev.Built, $"{z.Name} has put another freight wagon on the road.", 0.25f, b.Front.X, b.Front.Y, z.Owner, place: b.Id, town: b.Town);
    }

    /// <summary>A business that sells faster than it can make takes on help, and lets the place go again if times turn.</summary>
    void Enlarge(Building b)
    {
        if (b.Kind == BKind.Livery && !Ours(b.Biz.Owner)) { MoreWagons(b); return; }
        var z = b.Biz; if ((Ours(z.Owner) || z.Owner == -1) || b.Spec.Jobs.Length == 0 || Specs.Public(b.Kind)) return; var usual = 0; foreach (var j in b.Spec.Jobs) usual += j.n;
        if (z.Slots.Count > usual && z.Slots[^1].Worker < 0 && z.Till < 4000) { z.Slots.RemoveAt(z.Slots.Count - 1); return; }
        if (z.Slots.Count >= Math.Max(usual + 1, usual * 2) || z.Till < (b.Kind == BKind.Bakery ? 8000 : 12000) || z.Slots.Exists(s => s.Worker < 0) || !R.Chance(0.2f)) return;
        foreach (var r in b.Spec.Recipes) if (r.Out.Length > 0) { var g = r.Out[0].Good; if (Unmet[(int)g] > BaseTarget(g) / 3 && z.Mult[(int)g] > 1.3f && Array.TrueForAll(r.In, i => b.Stock[(int)i.Good] >= i.N)) { TakeOn(b); return; } }
        if (b.Kind is BKind.LumberCamp or BKind.Ranch && (z.Mult[(int)G.Lumber] > 1.6f || z.Mult[(int)G.Meat] > 1.7f)) TakeOn(b);
    }

    /// <summary>A ranch short of cattle buys from one that has plenty, and the animals are driven over.</summary>
    void Restock(Building b)
    {
        var z = b.Biz; var mine = 0; foreach (var a in Animals) if (a is { Dead: false, Kind: Species.Cow } && a.OwnerBiz == b.Id) mine++; if (mine >= 14 || z.Till < 4000 || !R.Chance(0.25f)) return;
        Building from = null; var most = 24; foreach (var o in Buildings) { if (o == b || o.Kind != BKind.Ranch || o.Biz is not { Closed: false } || !Local(o.Center, b.Center)) continue; var n = 0; foreach (var a in Animals) if (a is { Dead: false, Kind: Species.Cow } && a.OwnerBiz == o.Id) n++; if (n > most) { most = n; from = o; } } if (from == null) return;
        var herd = NewHerd(); var bought = 0; foreach (var a in Animals) if (a is { Dead: false, Kind: Species.Cow } && a.OwnerBiz == from.Id && bought < 6 && z.Till > 1400 && Day - a.BornDay > 8) { z.Till -= 900; Earn(from, 900); a.OwnerBiz = b.Id; a.Herd = herd; bought++; }
        if (bought > 1) Happen(Ev.Trade, $"{z.Name} has bought {bought} head of cattle from {from.Biz.Name}.", 0.25f, b.Center.X, b.Center.Y, z.Owner, place: b.Id, town: b.Town);
    }

    /// <summary>Someone with savings and a farmer's hands files on open land and builds a place of their own.</summary>
    void Homestead(County cy)
    {
        if (Day % 2 != 0 || Cal.Month(Day) is 10 or 11 or 0 || Projects.Count(p => !p.Done && p.Why == "homestead" && Within(p.Town, cy)) >= 2) return; int farms = 0, ranches = 0; foreach (var b in Buildings) if (b.Biz is { Closed: false } && Within(b.Town, cy)) { if (b.Kind == BKind.Farm) farms++; else if (b.Kind == BKind.Ranch) ranches++; }
        var ranch = ranches < 7 && R.Chance(0.3f); if (!ranch && farms >= 18) return; var kind = ranch ? BKind.Ranch : BKind.Farm; var trade = ranch ? Trade.Rancher : Trade.Farmer; Person best = null; var bs = 0.75f;
        foreach (var p in People)
        {
            if (!p.Alive || p.IsPlayer || p.Gang >= 0 || !p.Adult(Day) || p.Age(Day) > 60 || p.Town < 0 || !Within(p.Town, cy) || OwnsOpenBiz(p) || SlotOf(p) is { MinSkill: > 0.3f } || p.Aim > 0 || T(p.Town) is { } own && Planned(own)) continue; var cost = EstimateCost(kind, p.Town); if (p.Money < cost + 2600) continue;
            var s = p.Ambition * 0.7f + p.Skill[(int)trade] * 0.6f + (p.Calling == trade ? 0.35f : 0) + (p.Job < 0 ? 0.2f : 0) + (p.Spouse >= 0 ? 0.1f : 0) + R.F(0, 0.25f); if (s > bs) { bs = s; best = p; }
        }
        if (best == null) return; var t = T(best.Town); if (ranch) SeekOut(kind, t, 170, 400, (x, y) => Fertile[CIdx(x, y)] * 5, 10, 0, 0, 120, o => FileOn(best, kind, t, o)); else SeekOut(kind, t, 130, 400, (x, y) => ((Soil)Ground[Idx(x, y)] is Soil.Grass ? 3 : 0) + Fertile[CIdx(x, y)] * 3, 4, 36, 30, 62, o => FileOn(best, kind, t, o));
    }
    void FileOn(Person best, BKind kind, Town t, (int x, int y, int f) o)
    {
        var ranch = kind == BKind.Ranch; if (!best.Alive || best.Money < EstimateCost(kind, t.Id) + 2600 || OwnsOpenBiz(best)) return; // it was a while ago that they set out to look
        var c = EstimateCost(kind, t.Id); var nb = PlaceBuilding(kind, o.x, o.y, o.f, t.Id); var till = Math.Min(best.Money - c, 9000); best.Money -= c + till; MakeBiz(nb, NewName(kind, best, t), best.Id, till); nb.Owner = best.Id; StartProject(nb, best.Id, c, "homestead");
        if (!ranch && FieldSpot(nb) is { } s0) Claim(nb, s0.x, s0.y, s0.nx, s0.ny); var d = nb.Center - new Vector2(t.CX, t.CY); Happen(Ev.Land, $"{best.Name} has filed on open land {Compass(d)} of {t.Name} and means to {(ranch ? "run cattle" : "farm")} there.", 0.45f, nb.Center.X, nb.Center.Y, best.Id, place: nb.Id, town: t.Id);
    }
    static string Compass(Vector2 d) { string[] n = ["east", "southeast", "south", "southwest", "west", "northwest", "north", "northeast"]; return n[((int)MathF.Round(MathF.Atan2(d.Y, d.X) / (MathF.PI / 4)) + 8) % 8]; }

    /// <summary>When something has been wanting for days, somebody opens a new pit, quarry or camp to supply it.</summary>
    void OutWorks(County c)
    {
        if (Day % 3 != 1 || Projects.Count(p => !p.Done && p.Why == "works" && Within(p.Town, c)) >= 1) return; (BKind k, G g)[] able = [(BKind.LumberCamp, G.Lumber), (BKind.Quarry, G.Stone), (BKind.ClayPit, G.Clay), (BKind.CoalMine, G.Coal), (BKind.IronMine, G.IronOre), (BKind.Trapper, G.Meat)];
        var pick = -1; var bs = 1.35f; for (var i = 0; i < able.Length; i++)
        {
            float mult = 0; var n = 0; foreach (var b in Buildings) if (b.Kind == able[i].k && b.Biz is { Closed: false } && Within(b.Town, c)) { mult += b.Biz.Mult[(int)able[i].g]; n++; } if (n >= (able[i].k == BKind.Trapper ? 8 : 5) || able[i].k == BKind.Trapper && Deer < 45) continue; mult = n == 0 ? 2.7f : mult / n; if (Unmet[(int)able[i].g] < 30) continue; if (mult > bs) { bs = mult; pick = i; }
        }
        if (pick < 0) return; var (kind, good) = able[pick]; var t = Towns.Where(t => t.Pop > 0 && t.Founder < 0 && Within(t.Id, c)).OrderBy(t => kind switch { BKind.LumberCamp => t.Kind == "timber" ? 0 : 1, BKind.Trapper => Buildings.Count(b => b.Kind == BKind.Trapper && b.Town == t.Id && b.Biz is { Closed: false }), BKind.CoalMine or BKind.IronMine => t.Kind == "mining" ? 0 : 1, _ => t.Id }).First(); var cost = EstimateCost(kind, t.Id);
        Person inv = null; foreach (var p in People) if (p is { Alive: true, IsPlayer: false, Gang: < 0 } && p.Adult(Day) && Within(p.Town, c) && p.Money > cost + 6000 && (inv == null || p.Ambition > inv.Ambition)) inv = p; if (inv == null && !R.Chance(0.35f)) return;
        SeekOut(kind, t, 95, 400, kind switch { BKind.LumberCamp or BKind.Trapper => (x, y) => ForestAt(x, y) * 6, BKind.ClayPit => (x, y) => 5 - RiverDist(x, y) * 0.05f, _ => (x, y) => ((Soil)Ground[Idx(x, y)] == Soil.Rock ? 4 : 0) + H[Idx(x, y)] * 0.1f }, 4, 0, 0, 60, o => OpenWorks(kind, good, t, inv, o));
    }
    void OpenWorks(BKind kind, G good, Town t, Person inv, (int x, int y, int f) o)
    {
        var cost = EstimateCost(kind, t.Id); if (inv != null && (!inv.Alive || inv.Money < cost)) return;
        var nb = PlaceBuilding(kind, o.x, o.y, o.f, t.Id); var till = inv == null ? 9000 : Math.Min(inv.Money - cost, 9000); if (inv == null) { Ledger.MoneyIn += cost + till; MakeBiz(nb, NewName(kind, null, t), -2, till); } else { inv.Money -= cost + till; MakeBiz(nb, NewName(kind, inv, t), inv.Id, till); nb.Owner = inv.Id; }
        StartProject(nb, inv?.Id ?? -3, cost, "works"); Happen(Ev.Built, $"{inv?.Name ?? "An Eastern company"} is opening a new {Specs.Of(kind).Name.ToLowerInvariant()} near {t.Name}. {Goods.Name(good)} {(Goods.Are(good) == "are" ? "have" : "has")} been short.", 0.45f, nb.Center.X, nb.Center.Y, inv?.Id ?? -1, place: nb.Id, town: t.Id);
    }
}
