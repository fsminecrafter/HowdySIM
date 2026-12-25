using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>
/// The first months of a new town. Until there are houses and a shop, people live around a covered wagon on the main
/// street: they sleep in tents, eat out of the wagon, fetch what they need with it, pick their stone off the fields and cut
/// their own logs. The food is bought with the money in the chest from the shops that have it.
/// </summary>
public sealed partial class World
{
    Vehicle WagonOf(Town t) => t.Wagon >= 0 && t.Wagon < Vehicles.Count && !Vehicles[t.Wagon].Gone ? Vehicles[t.Wagon] : null;
    /// <summary>All the wagons a town has bought.</summary>
    public List<Vehicle> Fleet(Town t) { var l = new List<Vehicle>(); if (WagonOf(t) is { } v) l.Add(v); if (t.More != null) foreach (var id in t.More) if (id >= 0 && id < Vehicles.Count && !Vehicles[id].Gone) l.Add(Vehicles[id]); return l; }
    /// <summary>Loads for a town that nobody has fetched yet.</summary>
    public int Backlog(Town t) { var n = 0; foreach (var h in Hauls) if (h.State == HaulState.Waiting && h.Far && B(h.To)?.Town == t.Id) n++; return n; }
    public static long WagonCost => WagonPrice;
    /// <summary>Another wagon for the town, from a livery that can spare one or by rail. Somebody has to go and bring it in.</summary>
    public string BuyWagon(Town t)
    {
        if (Fleet(t).Count >= 4) return "Four wagons are enough. There are not more hands to drive them."; var c = WagonPrice; if (t.Treasury < c) return $"A wagon costs {Goods.Money(c)}, and the chest holds {Goods.Money(t.Treasury)}."; if (GetWagon(t, new(t.CX, t.CY), c, WagonOf(t)?.Owner ?? -1) is not { } v) return "There is no wagon to be had."; if (WagonOf(t) == null) t.Wagon = v.Id; else (t.More ??= new()).Add(v.Id); return null;
    }
    /// <summary>What a freight wagon costs: its planks and iron, and as much again for whoever built it.</summary>
    static long WagonPrice => (24L * Goods.Of(G.Plank).Price + 2L * Goods.Of(G.Iron).Price) * 2;

    /// <summary>Buys a wagon and fills it with food for the first days, from the livery and the shops nearest to those who are leaving. What the shops cannot spare comes by rail.</summary>
    void FitOut(Town t, int lead, int heads)
    {
        if (GetWagon(t, P(lead)?.Pos ?? new Vector2(t.CX, t.CY), Math.Min(WagonPrice, t.Treasury / 4), lead) is not { } v) return; Stow(t, v, lead, heads); if (t.Treasury > 70000) BuyWagon(t);
    }
    Vehicle GetWagon(Town t, Vector2 at, long price, int lead)
    {
        Vehicle v = null; var bd = 5000f; foreach (var q in Vehicles)
        {
            if (q.Gone || q.Kind != VehicleKind.Wagon || q.Driver >= 0 || q.CargoWeight > 0 || q.Junk > 0 || B(q.Biz) is not { Kind: BKind.Livery, Biz: { } hires } || Ours(hires.Owner)) continue; var d = Vector2.Distance(new(q.X, q.Y), at); if (d >= bd || People.Exists(p => p.Alive && p.Plan.Exists(s => s.K == Step.TakeWagon && s.A == q.Id))) continue; var more = 0; foreach (var o in Vehicles) if (o.Biz == q.Biz && !o.Gone) more++; if (more < 2) continue; bd = d; v = q;
        }
        t.Treasury -= price; if (v != null) { Earn(B(v.Biz), price); v.Biz = -1; v.Owner = lead; }
        else
        {
            var st = StopB.Select(B).Where(b => b is { Done: true }).OrderBy(b => Vector2.Distance(b.Center, at)).FirstOrDefault(); var q = st?.Front ?? at; int x = (int)q.X, y = (int)q.Y; if (!NearestOpen(ref x, ref y, 10)) { t.Treasury += price; return null; } Ledger.MoneyOut += price; Vehicles.Add(v = new Vehicle { Id = Vehicles.Count, Kind = VehicleKind.Wagon, Owner = lead, X = x + 0.5f, Y = y + 0.5f, LastX = x + 0.5f, LastY = y + 0.5f });
        }
        return v;
    }
    void Stow(Town t, Vehicle v, int lead, int heads)
    {
        var at = new Vector2(v.X, v.Y); t.Wagon = v.Id; var here = at; var need = heads * 24; var purse = t.Treasury / 3; foreach (var b in Buildings.Where(b => b.Biz is { Closed: false } && b.Done && !b.Ruined && b.Kind is BKind.Store or BKind.Bakery or BKind.Station && Vector2.Distance(b.Center, here) < 700).OrderBy(b => Vector2.Distance(b.Center, here)).ToList()) purse -= Buy(t, b, v.Cargo, ref need, purse, 14);
        if (need > 0 && StopB.Count > 0) { var each = Goods.Of(G.Canned).Price * 5 / 4; var n = (int)Math.Min(need, purse / each); if (n > 0) { ImportGood(v.Cargo, G.Canned, n); t.Treasury -= n * each; Ledger.MoneyOut += n * each; } }
        foreach (var (g, want) in Outfits) { /* window panes and nails are light, dear to wait for, and every cabin needs some */ var lack = want; foreach (var b in Buildings) { if (lack <= 0) break; if (b.Biz is not { Closed: false } || !b.Done || b.Ruined || b.Biz.Owner == You || Vector2.Distance(b.Center, here) > 700 || !Stocks(b, g)) continue; var each = Math.Max(1, Ask(b, g)); var n = (int)Math.Min(Math.Min(lack, Free(b, g) - 6), t.Treasury / 6 / each); if (n <= 0) continue; t.Treasury -= n * each; Earn(b, n * each); Move(b.Stock, v.Cargo, g, n); lack -= n; } if (lack > 0 && StopB.Count > 0) { var each = Goods.Of(g).Price * 5L / 4; var n = (int)Math.Min(lack, t.Treasury / 6 / each); if (n > 0) { ImportGood(v.Cargo, g, n); t.Treasury -= n * each; Ledger.MoneyOut += n * each; } } }
        if (P(lead) is { Alive: true } p) { p.Plan.Clear(); Do(p, $"driving the wagon to {t.Name}", new PlanStep(Step.TakeWagon) { A = v.Id }, Go(CampSpot(t)), new PlanStep(Step.LeaveWagon)); }
    }
    /// <summary>What a party of settlers takes along to build with.</summary>
    static readonly (G g, int n)[] Outfits = [(G.Glass, 14), (G.Nails, 44)];
    /// <summary>Buys food on the town's account and leaves the shop some for its own customers. Returns what it cost.</summary>
    long Buy(Town t, Building b, int[] into, ref int need, long purse, int leave)
    {
        long spent = 0; var stock = 0; foreach (var g in Goods.Food) stock += Math.Max(0, Free(b, g)); foreach (var g in Goods.Food) { if (need <= 0 || stock <= leave) break; var each = Math.Max(1, Ask(b, g)); var n = (int)Math.Min(Math.Min(Math.Min(Free(b, g), need), stock - leave), Math.Min(purse - spent, t.Treasury) / each); if (n <= 0) continue; t.Treasury -= n * each; t.Ran += n * each; spent += n * each; Earn(b, n * each); Move(b.Stock, into, g, n); need -= n; stock -= n; } return spent;
    }

    // ------------------------------------------------------------------ the camp

    /// <summary>Where the wagon stands: beside the main street, a little off the middle.</summary>
    Vector2 CampSpot(Town t) { int x = t.CX + (t.MainAlongX ? 3 : 0), y = t.CY + (t.MainAlongX ? 0 : 3); NearestOpen(ref x, ref y, 12); return new(x + 0.5f, y + 0.5f); }
    /// <summary>Several wagons stand one behind the other.</summary>
    Vector2 ParkAt(Town t, Vehicle v) { var k = Fleet(t).IndexOf(v); if (k <= 0) return CampSpot(t); int x = t.CX + (t.MainAlongX ? 3 - k * 6 : 0), y = t.CY + (t.MainAlongX ? 0 : 3 - k * 6); NearestOpen(ref x, ref y, 12); return new(x + 0.5f, y + 0.5f); }
    [JsonIgnore] readonly Dictionary<int, List<(float x, float y, float dir)>> _tents = new();
    /// <summary>The tents of those who have no roof yet, two or three to each. They are pitched on open ground near the wagon and struck again when their owners move into a house.</summary>
    public List<(float x, float y, float dir)> Tents(Town t) => t.Founder >= 0 && _tents.TryGetValue(t.Id, out var l) ? l : [];
    void PitchTents(Town t)
    {
        var bare = 0; foreach (var p in People) if (p.Alive && !p.IsPlayer && p.Town == t.Id && p.Home < 0 && p.Gang < 0 && p.Navvy < 0) bare++; var want = Math.Min(12, (bare + 2) / 3); if (!_tents.TryGetValue(t.Id, out var l)) _tents[t.Id] = l = new(); l.RemoveAll(q => !Clear_(q.x, q.y)); if (l.Count > want) l.RemoveRange(want, l.Count - want);
        for (var k = 0; k < 90 && l.Count < want; k++) { var a = k * 2.39996f; var r = 11 + k * 0.62f; float x = t.CX + MathF.Cos(a) * r, y = t.CY + MathF.Sin(a) * r; if (l.Exists(q => Vector2.DistanceSquared(new(q.x, q.y), new(x, y)) < 26) || !Clear_(x, y)) continue; l.Add((x, y, MathF.Atan2(t.CY - y, t.CX - x))); }
        bool Clear_(float x, float y) { if (!AreaFree((int)x - 2, (int)y - 2, 5, 5)) return false; foreach (var s in t.Streets) if (s.AlongX ? x > s.X0 - 3 && x < s.X0 + s.Len + 3 && MathF.Abs(y - s.Y0) < 7.5f : y > s.Y0 - 3 && y < s.Y0 + s.Len + 3 && MathF.Abs(x - s.X0) < 7.5f) return false; return true; }
    }
    /// <summary>The fire in the middle of the camp, on open ground beside the first tent. There is none without tents.</summary>
    public Vector2 Hearth(Town t)
    {
        var l = Tents(t); if (l.Count == 0) return default; var (x, y, d) = l[0]; for (var k = 0; k < 8; k++) { var a = d + (k + 1) / 2 * 0.5f * (k % 2 == 0 ? 1 : -1); var q = new Vector2(x + MathF.Cos(a) * 4.2f, y + MathF.Sin(a) * 4.2f); if (AreaFree((int)q.X - 1, (int)q.Y - 1, 3, 3)) return q; } return default;
    }
    /// <summary>The place somebody without a roof goes to for the night.</summary>
    Vector2 Bunk(Person p, Town t) { var l = Tents(t); if (l.Count == 0) { var c = CampSpot(t); return c + new Vector2(R.F(-6, 6), R.F(-6, 6)); } var q = l[p.Id % l.Count]; return new(q.x + (p.Id % 3 - 1) * 0.6f, q.y + (p.Id / 3 % 2) * 0.7f); }
    /// <summary>Those who belong to the camp and have strayed, or never got there, are on their way.</summary>
    bool Straggler(Person p, Town t)
    {
        var d = Vector2.Distance(p.Pos, new(t.CX, t.CY)); if (d < 230 || p.Home >= 0 || p.Job >= 0 || p.Navvy >= 0 || p.In >= 0 && Hour is < 5 or > 20) return false; if (p.Food < 0.3f && Meal(p.Inv) != G.Count) { Do(p, "eating beside the road", new PlanStep(Step.Eat)); return true; } if (p.Food < 0.12f && p.Money > 8 && p.Adult(Day) && d > 600) return false; if (p.Rest < 0.12f) { Do(p, "sleeping beside the road", new PlanStep(Step.Sleep) { Until = Time + 300 }); return true; }
        Do(p, $"on the way to {t.Name}", [.. Packed(p, Afoot(p.Pos, CampSpot(t))), Go(CampSpot(t) + new Vector2(R.F(-7, 7), R.F(-4, 4)))]); return true;
    }
    /// <summary>How many meals lie in the camp.</summary>
    public int Pot(Town t) => t.Crate == null ? 0 : Meals(t.Crate);
    /// <summary>Where the food is stacked and handed out: by the fire, or where the wagon stands.</summary>
    public Vector2 Kitchen(Town t) => Hearth(t) is var h && h != default ? h : CampSpot(t);
    /// <summary>What the wagon has brought to eat is taken off it as soon as it stands in the camp, so that nobody goes hungry while it is away for planks.</summary>
    void Unpack_(Town t, Vehicle v)
    {
        if (v.Driver >= 0 && v.Speed > 0.1f || Vector2.Distance(new(v.X, v.Y), CampSpot(t)) > 45) return; foreach (var g in Goods.Food.Append(G.Glass).Append(G.Nails)) { var n = v.Cargo[(int)g]; if (n <= 0) continue; foreach (var h in Hauls) if (h.State == HaulState.Carried && h.Good == g && B(h.To).Town == t.Id) n -= h.Qty; if (n > 0) Move(v.Cargo, t.Crate ??= new int[Goods.N], g, n); }
    }
    /// <summary>Whoever is hungry and has no shop round the corner eats from what the town has laid in.</summary>
    bool Mess(Person p, Town t)
    {
        if (Pot(t) == 0 && WagonOf(t) is { } v) Unpack_(t, v); if (Pot(t) == 0) return false; var at = Kitchen(t); if (Vector2.Distance(p.Pos, at) > 900 || p.Adult(Day) && p.Money > 200 && FoodShop(p, t) is { } near && Vector2.Distance(near.Center, p.Pos) < 350) return false; var a = p.Id * 2.39996f; Do(p, "eating by the fire", Go(at + new Vector2(MathF.Cos(a), MathF.Sin(a)) * 2.6f), new PlanStep(Step.Mess) { A = t.Id, B = 1, C = p.Adult(Day) ? 6 : 4 }, new PlanStep(Step.Eat)); return true;
    }
    int MessStep(Person p, PlanStep s) { p.Pose = Pose.Crouch; if (s.T < 3) return 0; var from = s.B == 1 ? T(s.A)?.Crate : Vehicles[s.A].Cargo; if (from != null) for (; s.C > 0 && Meal(from) is var g && g != G.Count; s.C--) Move(from, p.Inv, g, 1); return 1; }

    /// <summary>Once an hour somebody looks after the wagon: brings it in if it was left on the road, goes for food before it runs out, and otherwise fetches the timber and nails that are waiting for the town.</summary>
    void CampHour(Town t)
    {
        KeeperHour(t); PitchTents(t); foreach (var v in Fleet(t)) WagonHour(t, v);
    }
    void WagonHour(Town t, Vehicle v)
    {
        if (v.Driver >= 0 || People.Exists(p => p.Alive && p.Plan.Exists(s => s.K == Step.TakeWagon && s.A == v.Id))) return; var at = new Vector2(v.X, v.Y); var home = ParkAt(t, v); var out_ = Vector2.Distance(at, home) > 40; if (!out_) Unpack_(t, v); if (!out_ && Hour is < 4 or > 14) return;
        var heads = 0; Person best = null; var bs = float.MaxValue; foreach (var p in People)
        {
            if (!p.Alive || p.IsPlayer || p.Town != t.Id || p.Gang >= 0) continue; heads++; if (p.Id == t.Steward || !p.Adult(Day) || p.Age(Day) > 62 || p.Job >= 0 || p.Navvy >= 0 || p.JailUntil > Time || p.Health < 55 || p.Bleed > 0 || p.Riding >= 0 || p.Driving >= 0 || p.Rest < (out_ ? 0.2f : 0.5f) || p.Food < 0.15f && Meals(p.Inv) == 0 && Meals(v.Cargo) == 0 || Hired(p) || p.Plan.Exists(s => s.K is Step.TakeWagon or Step.LeaveWagon)) continue; var d = Vector2.Distance(p.Pos, at) + (OwnsOpenBiz(p) ? 400 : 0); if (d < bs) { bs = d; best = p; }
        }
        if (best == null || heads == 0 || bs > 5600) return; if (out_) { if (v.CargoWeight == 0 && Vector2.Distance(at, home) > 1200 && t.Treasury < 200) return; if (t.Crate != null && Vector2.Distance(best.Pos, home) < 90) for (var k = Meals(best.Inv); k < 3 && Meal(t.Crate) is var bite && bite != G.Count; k++) Move(t.Crate, best.Inv, bite, 1); Do(best, "bringing the wagon in", new PlanStep(Step.TakeWagon) { A = v.Id }, Go(home), new PlanStep(Step.LeaveWagon)); return; }
        var have = Pot(t) + Meals(v.Cargo); Building shop = null; var near = 5800f; foreach (var b in Buildings) if (b.Biz is { Closed: false } && b.Done && !b.Ruined && b.Kind is BKind.Store or BKind.Bakery or BKind.Station && b.Town != t.Id) near = MathF.Min(near, Vector2.Distance(b.Center, home)); /* the farther the shops, the sooner somebody has to set out */ if (have < heads * Math.Clamp(5 + near * 0.0017f, 8, 15) && t.Treasury > 300 && !People.Exists(q => q.Alive && q.Town == t.Id && q.Plan.Exists(s => s.K == Step.Provision && s.B == t.Id)) && !Buildings.Exists(b => b.Town == t.Id && b.Kind is BKind.Store or BKind.Bakery && b.Biz is { Closed: false } && b.Done && Meals(b.Stock) > heads * 4)) { var sd = float.MaxValue; foreach (var b in Buildings) { if (b.Biz is not { Closed: false } || !b.Done || b.Ruined || b.Kind is not (BKind.Store or BKind.Bakery or BKind.Station) || b.Town == t.Id && b.Kind != BKind.Station) continue; var d = Vector2.Distance(b.Center, home); if (d > 5800) continue; var n = 0; foreach (var g in Goods.Food) n += Math.Max(0, Free(b, g)); if (n < 30) continue; d -= Math.Min(n, heads * 20) * 7; if (d < sd) { sd = d; shop = b; } } }
        var loads = new List<Haul>(); var kg = Meals(v.Cargo) * 1.2f; Haul first = null; double Turn(Haul h) => h.Made - (B(h.To).Done ? 0 : 100000) - Urgent(h) * 20000; /* what a site is waiting for comes before anything else, and the hall before the houses */ foreach (var h in Hauls) if (Fits(h) && (shop == null || InTown(h) && Vector2.Distance(B(h.From).Center, shop.Center) < 700) && (first == null || Turn(h) < Turn(first))) first = h; if (first != null && (shop != null || Time - first.Made > 100)) foreach (var h in Hauls.Where(h => Fits(h) && (InTown(first) ? InTown(h) : Vector2.Distance(B(h.To).Center, B(first.To).Center) < 600)).OrderBy(Turn).ToList()) { if (loads.Count >= 9) break; if (Vector2.Distance(B(h.From).Center, shop?.Center ?? B(first.From).Center) > 700) continue; var w = h.Qty * Goods.Of(h.Good).Weight; if (kg + w > 1500) continue; kg += w; loads.Add(h); }
        if (shop == null && first != null && InTown(first) && have < heads * 20 && t.Treasury > 300) { var sd = 700f; foreach (var b in Buildings) if (Larders(b) && b.Town != t.Id && Vector2.Distance(b.Center, B(first.From).Center) is var d && d < sd) { sd = d; shop = b; } } // a wagon that goes that way for timber brings something to eat as well
        if (shop == null && loads.Count == 0) return; bool InTown(Haul h) => Vector2.Distance(B(h.To).Center, home) < 600; /* a farm of the town may lie an hour out, and nobody drives past the camp with its supper to get there */ bool Fits(Haul h) => h.State == HaulState.Waiting && h.Far && !h.Player && B(h.To).Town == t.Id && Vector2.Distance(B(h.From).Center, home) < 5800;
        var plan = new List<PlanStep>(); if (Pot(t) > 0) { plan.Add(Go(Kitchen(t) + new Vector2(1.5f, 1.5f))); plan.Add(new PlanStep(Step.Mess) { A = t.Id, B = 1, C = 5 }); } plan.Add(new PlanStep(Step.TakeWagon) { A = v.Id }); 
        if (shop != null)
        {
            // one counter rarely has enough for a whole camp, so they go on from shop to shop
            var want = Math.Max(heads * 22 - have, 20); var at_ = shop; var seen = new HashSet<int>(); for (var k = 0; k < 5 && at_ != null && want > 0; k++)
            {
                seen.Add(at_.Id); plan.Add(Go(at_.Front)); plan.Add(new PlanStep(Step.Provision) { A = at_.Id, B = t.Id, C = want }); want -= Spare(at_); Building on = null; var od = 900f; foreach (var b in Buildings) if (Larders(b) && b.Town != t.Id && !seen.Contains(b.Id) && Vector2.Distance(b.Center, at_.Center) is var d && d < od && Afoot(at_.Front, b.Front, 1300) < 1300) { od = d; on = b; } at_ = on;
            }
        }
        foreach (var h in loads) { h.State = HaulState.Taken; h.Carrier = best.Id; plan.Add(Go(YardOf(B(h.From)))); plan.Add(new(Step.TakeCargo) { A = h.Id, B = v.Id, Dur = 9 }); } foreach (var h in loads) { plan.Add(Go(YardOf(B(h.To)))); plan.Add(new(Step.GiveCargo) { A = h.Id, B = v.Id, Dur = 9 }); } plan.Add(Go(home)); plan.Add(new PlanStep(Step.LeaveWagon)); best.Plan.Clear(); Do(best, shop != null ? $"fetching supplies for {t.Name}" : $"fetching {Goods.Name(loads[0].Good).ToLowerInvariant()} for {t.Name}", plan.ToArray());
    }
    /// <summary>What a shop can spare for people who buy by the crate.</summary>
    int Spare(Building b) { var n = 0; foreach (var g in Goods.Food) n += Math.Max(0, Free(b, g) - 4); return n; }
    bool Larders(Building b) => b.Biz is { Closed: false } && b.Done && !b.Ruined && b.Kind is BKind.Store or BKind.Bakery or BKind.Station or BKind.Farm && b.Biz != null && !b.Biz.Closed && Spare(b) >= 12;
    /// <summary>How much depends on a load, 0..3: a new town gets nowhere without its hall, and a house that is half up comes before one that has not been begun.</summary>
    float Urgent(Haul h) => B(h.To) is { Done: false, Project: >= 0 } b ? (b.Kind == BKind.TownHall ? 2 : 0) + Projects[b.Project].Progress + (Holds(h, b, Projects[b.Project]) ? 2.6f : 0) : 0;
    /// <summary>Whether the whole site stands idle for want of just this load.</summary>
    static bool Holds(Haul h, Building b, Project pr) { if (!pr.Short(b.Stock, 0.02f)) return false; foreach (var q in b.Spec.Cost) if (q.Good != h.Good && b.Stock[(int)q.Good] + pr.Used[(int)q.Good] < q.N * Math.Min(1, pr.Progress + 0.15f)) return false; return true; }
    /// <summary>In the middle of something that should not be broken off.</summary>
    static bool Hired(Person p) { foreach (var s in p.Plan) if (s.K is Step.GiveCargo or Step.TakeCargo or Step.Unload or Step.Attack or Step.Bury or Step.BoardTrain) return true; return false; }

    // ------------------------------------------------------------------ stone and logs

    /// <summary>Are there trees enough by a new town to build in logs? Where there are none, a cabin would have to come by wagon.</summary>
    bool WoodsBy(Town t) { var n = 0; var c = new Vector2(t.CX, t.CY); foreach (var q in Trees) if (!q.Dead && !q.Stump && q.Size > 0.5f && Vector2.DistanceSquared(new(q.X, q.Y), c) < 200 * 200 && ++n >= 40) return true; return false; }

    /// <summary>What a site needs and nobody sells: loose stone is picked up in the fields, logs are cut in the nearest wood. The builder pays by the piece.</summary>
    bool Scavenge(Person p, Town t)
    {
        foreach (var pr in Projects)
        {
            if (pr.Done || pr.Town != t.Id || pr.Bare == 0) continue; var b = B(pr.Building); if (b == null || Vector2.Distance(b.Center, p.Pos) > 520) continue; for (var k = 2; k < 4; k++)
            {
                /* panes and nails out of the crates by the fire */ if ((pr.Bare & 1 << k) == 0 || t.Crate == null) continue; var g = k == 2 ? G.Glass : G.Nails; var n = Math.Min(pr.Need[(int)g] - pr.Used[(int)g] - b.Stock[(int)g], t.Crate[(int)g]); if (n <= 0 || People.Exists(q => q.Alive && q != p && q.Plan.Count > 0 && q.Plan.Exists(s => s.K == Step.Unload && s.A == b.Id && s.C == 2))) continue;
                Do(p, $"fetching {Goods.Name(g).ToLowerInvariant()} for {NameOf(b)}", Go(Kitchen(t) + new Vector2(1.5f, 1.5f)), new PlanStep(Step.Glean) { A = (int)g, B = pr.Id + 1, C = n }, Go(b.Front), new PlanStep(Step.Unload) { A = b.Id, C = 2 }); return true;
            }
            for (var k = 0; k < 2; k++)
            {
                if ((pr.Bare & 1 << k) == 0) continue; var g = k == 0 ? G.Stone : G.Log; var lack = pr.Need[(int)g] - pr.Used[(int)g] - b.Stock[(int)g]; foreach (var q in People) if (q.Alive && q != p && q.Plan.Count > 0 && q.Plan.Exists(s => s.K == Step.Unload && s.A == b.Id)) lack -= 4; if (lack <= 0) continue;
                if (g == G.Log) { if (CampTree(b) is not { } tr) continue; tr.Marked = p.Id; var l = new List<PlanStep>(); if (!tr.Down) l.Add(new PlanStep(Step.Fell) { A = tr.Id }); l.Add(new PlanStep(Step.Buck) { A = tr.Id }); l.Add(Go(b.Front)); l.Add(new PlanStep(Step.Unload) { A = b.Id, C = pr.Payer == p.Id ? 0 : 1 }); Do(p, $"cutting logs for {NameOf(b)}", l.ToArray()); return true; }
                if (Stones(b.Center) is not { } at) continue; Do(p, $"gathering stone for {NameOf(b)}", Go(at), new PlanStep(Step.Glean) { A = (int)G.Stone, C = 4 }, Go(b.Front), new PlanStep(Step.Unload) { A = b.Id, C = pr.Payer == p.Id ? 0 : 1 }); return true;
            }
        }
        return false;
    }
    /// <summary>Stony ground near a site, or failing that any open field.</summary>
    Vector2? Stones(Vector2 c)
    {
        Vector2? best = null; var bs = -1e9f; for (var k = 0; k < 26; k++) { var a = R.F(0, MathF.Tau); var r = R.F(45, 230); int x = (int)(c.X + MathF.Cos(a) * r), y = (int)(c.Y + MathF.Sin(a) * r); if (!InMap(x, y)) continue; var i = Idx(x, y); if (Cost(i, false) < 0 || Paving[i] != 0 || WaterD[i] > 0) continue; var s = (Soil)Ground[i] switch { Soil.Rock => 120, Soil.Gravel => 90, Soil.Dry or Soil.Desert => 35, Soil.Tilled => -500, _ => 0 } - r * 0.5f; if (s > bs) { bs = s; best = new(x + 0.5f, y + 0.5f); } } return best;
    }
    /// <summary>Out of the crates for a site: whoever has the place built pays the town what the thing costs.</summary>
    int FromCrate(Person p, PlanStep s) { p.Pose = Pose.Crouch; if (s.T < 4) return 0; var pr = Projects[s.B - 1]; if (T(pr.Town) is not { Crate: { } crate } t) return 1; var n = Math.Min(s.C, crate[s.A]); var each = (long)Goods.Of((G)s.A).Price; if (pr.Payer != -1) { n = (int)Math.Min(n, pr.Budget / each); pr.Budget -= n * each; t.Treasury += n * each; } if (n > 0) Move(crate, p.Inv, (G)s.A, n); return 1; }
    int GleanStep(Person p, PlanStep s) { if (s.B > 0) return FromCrate(p, s); p.Pose = (int)(s.T / 3) % 2 == 0 ? Pose.Crouch : Pose.Dig; var each = (Soil)Ground[Idx(p.X, p.Y)] is Soil.Rock or Soil.Gravel ? 4 : 9; if (s.T < each) return 0; s.T = 0; Make(p.Inv, (G)s.A, 1); return --s.C <= 0 ? 1 : 0; }

    // ------------------------------------------------------------------ loads left on the road

    [JsonIgnore] readonly HashSet<int> _owing = new();
    /// <summary>Loads whose carrier has gone on to something else. What was not picked up yet is free for the next one; what is already on a wagon still has to be delivered.</summary>
    void StrayLoads()
    {
        _owing.Clear(); for (var i = 0; i < Hauls.Count; i++) { var h = Hauls[i]; if (h.State is not (HaulState.Taken or HaulState.Carried) || !Other(h.Carrier) || h.Player) continue; var p = P(h.Carrier); if (p is { Alive: true } && p.Plan.Exists(s => s.K == Step.GiveCargo && s.A == h.Id)) continue; if (h.State == HaulState.Taken) { h.State = HaulState.Waiting; h.Carrier = -1; continue; } if (p is not { Alive: true } || p.JailUntil > Time + 600 || h.Tries > 5) { LoseHaul(h); continue; } _owing.Add(p.Id); }
    }
    /// <summary>Takes up a delivery again that was broken off.</summary>
    bool Resume(Person p)
    {
        _owing.Remove(p.Id); var l = new List<PlanStep>(); Vehicle v = null; var mine = Hauls.FindAll(h => h.State == HaulState.Carried && h.Carrier == p.Id); if (mine.Count == 0) return false; foreach (var h in mine)
        {
            h.Tries++; if (p.Inv[(int)h.Good] >= h.Qty) { l.Add(B(h.To) is { } to && (to.Project >= 0 || !to.Done) ? Go(to.Front) : In(h.To, Spot.Customer)); l.Add(new PlanStep(Step.GiveCargo) { A = h.Id, B = -1, Dur = 3 }); continue; }
            if (v == null) { if (p.Driving >= 0 && Vehicles[p.Driving].Cargo[(int)h.Good] >= h.Qty) v = Vehicles[p.Driving]; else { var bd = 6000f; foreach (var q in Vehicles) if (!q.Gone && q.Driver < 0 && q.Cargo[(int)h.Good] >= h.Qty && Vector2.Distance(new(q.X, q.Y), p.Pos) is var d && d < bd) { bd = d; v = q; } } if (v == null) { LoseHaul(h); continue; } }
            if (v.Cargo[(int)h.Good] < h.Qty) { LoseHaul(h); continue; } l.Add(Go(YardOf(B(h.To)))); l.Add(new PlanStep(Step.GiveCargo) { A = h.Id, B = v.Id, Dur = 9 });
        }
        if (l.Count == 0) return false; if (v != null) { if (p.Driving != v.Id) l.Insert(0, new PlanStep(Step.TakeWagon) { A = v.Id }); l.Add(Go(B(v.Biz)?.Front ?? (T(p.Town) is { Wagon: >= 0 } t && t.Wagon == v.Id ? CampSpot(t) : B(mine[^1].To).Front))); l.Add(new PlanStep(Step.LeaveWagon)); } Do(p, "going on with a delivery", l.ToArray()); return true;
    }
    /// <summary>Goods nobody claims any more, left on a wagon that is back in its yard, go into the store room there.</summary>
    void ClearWagons()
    {
        foreach (var v in Vehicles) { if (v.Gone || v.Driver >= 0 || v.CargoWeight == 0 || B(v.Biz) is not { Biz: not null } b || Vector2.Distance(new(v.X, v.Y), b.Front) > 40) continue; for (var i = 0; i < Goods.N; i++) if (v.Cargo[i] > 0) { var g = (G)i; var owed = 0; foreach (var h in Hauls) if (h.State == HaulState.Carried && h.Good == g) owed += h.Qty; if (owed == 0) Move(v.Cargo, b.Stock, g, v.Cargo[i]); } }
    }
    /// <summary>How long somebody keeps going towards one place before they give it up. Wagons and new towns have a long way to go.</summary>
    float Patience(Person p) => p.Driving >= 0 ? 2600 : p.Riding >= 0 ? 900 : T(p.Town) is { Founder: >= 0 } || p.Navvy >= 0 ? 2200 : 1100;
}
