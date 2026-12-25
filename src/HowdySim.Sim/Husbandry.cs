using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>Animals that have been bought and are on their way. Somebody has to walk over, or down to the depot, and drive them home.</summary>
public sealed class Drove
{
    public int Id, From = -1, To, By, Pen = -1, Hand = -1, N, Made; public Species Kind; public long Paid;
    public byte State; // 0 waiting to be fetched, 1 on the road, 2 home, 3 coming by rail, 4 in the yard waiting for the train
    [JsonIgnore] public List<Vector2> Trail; // where the one in front has walked; the animals come along behind
}

/// <summary>Cows, pigs, sheep and hens: the pens and barns they live in, what they give, and how they change hands.</summary>
public sealed partial class World
{
    public Roll<Drove> Droves = new();

    public static bool Stocky(Species k) => k is Species.Cow or Species.Pig or Species.Sheep or Species.Chicken;
    /// <summary>How much room an animal takes: a sheep or a pig is one, a cow two.</summary>
    public static float Bulk(Species k) => k switch { Species.Cow or Species.Horse => 2, Species.Chicken => 0.25f, _ => 1 };
    public static string Call(Species k, int n) => k switch { Species.Cow => n == 1 ? "cow" : "cattle", Species.Pig => n == 1 ? "pig" : "pigs", Species.Sheep => "sheep", Species.Chicken => n == 1 ? "hen" : "hens", _ => n == 1 ? Fauna.Of(k).Name : Fauna.Of(k).Name + "s" };
    public int Head(int biz, Species k = Species.Count) { var n = 0; foreach (var a in Animals) if (a is { Dead: false } && a.OwnerBiz == biz && (k == Species.Count ? Stocky(a.Kind) : a.Kind == k)) n++; return n; }
    /// <summary>What a pen holds, counting what has been bought for it and is still on the way.</summary>
    public float InPen(int pen) { var n = 0f; foreach (var a in Animals) if (a is { Dead: false } && a.Pen == pen && a.Drove < 0) n += Bulk(a.Kind); foreach (var d in Droves) if (d.State != 2 && d.Pen == pen) n += Bulk(d.Kind) * d.N; return n; }
    public Building BarnOf(int farm) { foreach (var b in Buildings) if (b.Kind == BKind.Barn && b.Farm == farm && b.Done && !b.Ruined && b.Project < 0) return b; return null; }
    const float BarnRoom = 26;
    float InBarn(int barn) { var n = 0f; foreach (var a in Animals) if (a is { Dead: false } && (a.Barn == barn || a.Way != null && a.Goal == 2 && a.Bound == barn)) n += Bulk(a.Kind); return n; }
    /// <summary>Where the animals stand in a barn: along both walls first, heads to the manger.</summary>
    public static (Vector2 at, float dir) StallAt(Building b, int i) { var rows = Math.Max(1, (int)((b.D - 3.6f) / 1.5f)); i %= rows * 4; var right = (i & 1) == 1; var inner = i >= rows * 2; var v = 2.2f + i / 2 % rows * 1.5f; var u = inner ? 3.9f : 1.9f; return (b.ToWorld(right ? b.W - u : u, v), b.DirOf(right ? 1 : -1, 0)); }

    // ------------------------------------------------------------------ how they live

    bool Bedtime => Hour >= 20 || Hour < 6 || Sky.Storm > 0.6f || Sky.Temp < -9;
    bool Tended(int farm) { if (B(farm) is not { } b) return false; if (Ours(b.Owner) || b.Folk.Count > 0) return true; foreach (var s in b.Biz?.Slots ?? []) if (P(s.Worker) is { Alive: true }) return true; return false; }

    /// <summary>The daily round of an animal that belongs to a farm: the pen by day, the barn by night if there is one. False if it lives some other way.</summary>
    bool Livestock(Animal a)
    {
        if (a.Drove >= 0 && Droves[a.Drove].State == 1) { Join(a); return true; }
        if (a.Pen >= 0 && (Pens[a.Pen] is not { } q || q.Farm < 0)) a.Pen = -1; if (a.Pen < 0) { if (a.Barn >= 0) Turnout(a); if (a.Drove < 0) return false; a.Mood = Grass[CIdx(a.X, a.Y)] > 0.1f && a.Food < 0.9f ? Mood.Graze : Mood.Rest; a.T = R.F(6, 16); return true; }
        var p = Pens[a.Pen]; var barn = Buildings.Count > 0 ? BarnOf(p.Farm) : null; if (a.Barn >= 0 && (barn == null || barn.Id != a.Barn)) Turnout(a);
        if (a.Barn >= 0) { if (Bedtime || !Tended(p.Farm)) { a.Mood = Mood.Rest; a.T = R.F(12, 30); return true; } Turnout(a); if (LaneOf(p, barn) is { } way) { SetOff(a, [.. way, p.Gate, p.Gate - p.Out * R.F(2, 5)], 1); return true; } }
        if (!p.Holds(a.X, a.Y, 0.2f)) { if (FindPath(a.Pos, p.Gate + p.Out * 1.5f, false, 30000) is { } back) SetOff(a, [.. back, p.Gate, p.Gate - p.Out * R.F(2, 5)], 1); else { var at = p.Gate - p.Out * 3; if (a.T > 0 && R.Chance(0.05f)) { a.X = a.LastX = at.X; a.Y = a.LastY = at.Y; } a.Mood = Mood.Rest; a.T = 20; } return true; }
        if (Bedtime && barn != null && Tended(p.Farm) && InBarn(barn.Id) + Bulk(a.Kind) <= BarnRoom && LaneOf(p, barn) is { } lane) { var l = new List<Vector2> { p.Gate - p.Out * 1.5f, p.Gate }; for (var i = lane.Count - 1; i >= 0; i--) l.Add(lane[i]); l.Add(barn.DoorIn); a.Bound = barn.Id; SetOff(a, l, 2); return true; }
        if (Night && R.Chance(0.75f)) { a.Mood = Mood.Rest; return true; } if (a.Food < 0.93f && Grass[CIdx(a.X, a.Y)] > 0.1f && R.Chance(0.7f)) { a.Mood = Mood.Graze; a.T = R.F(10, 30); return true; }
        a.Mood = R.Chance(0.6f) ? Mood.Roam : Mood.Rest; a.TX = R.F(p.X0 + 1, p.X0 + p.W - 1); a.TY = R.F(p.Y0 + 1, p.Y0 + p.H - 1); a.T = R.F(8, 24); return true;
    }
    void Turnout(Animal a) { if (B(a.Barn) is { } b) { var o = b.DoorOut; a.X = a.LastX = o.X; a.Y = a.LastY = o.Y; } a.Barn = -1; }
    void SetOff(Animal a, List<Vector2> way, int goal) { a.Way = way; a.WayI = 0; a.Goal = goal; a.Mood = Mood.Follow; a.T = 600; }
    /// <summary>The way from the barn door to the gate of a pen, looked up once a day.</summary>
    List<Vector2> LaneOf(Paddock p, Building barn) { if (p.LaneTo != barn.Id || p.LaneDay != Day) { p.LaneTo = barn.Id; p.LaneDay = Day; p.Lane = FindPath(barn.DoorOut, p.Gate + p.Out * 1.5f, false, 30000); } return p.Lane; }

    /// <summary>One tick of an animal that is being driven somewhere or knows the way home.</summary>
    void Trek(Animal a, SpeciesInfo f)
    {
        if (a.Way != null)
        {
            if (!Along(a, a.Way, f.Walk * 2, a.Way.Count, 0.22f)) return; var g = a.Goal; a.Way = null; a.WayI = 0; a.Goal = 0; if (g == 3) return; a.T = 0; if (g != 2 || B(a.Bound) is not { Kind: BKind.Barn, Ruined: false } b) return;
            var taken = new HashSet<int>(); foreach (var o in Animals) if (o is { Dead: false } && o.Barn == b.Id) taken.Add(o.Stall); a.Stall = 0; while (taken.Contains(a.Stall)) a.Stall++; a.Barn = b.Id; var (at, dir) = StallAt(b, a.Stall); a.X = a.LastX = at.X; a.Y = a.LastY = at.Y; a.Dir = dir; a.Mood = Mood.Rest; a.T = 20; return;
        }
        if (a.Drove >= 0 && Droves[a.Drove] is { State: 1, Trail: { } t }) { Along(a, t, MathF.Max(3.1f, f.Walk * 2), t.Count - 2 - a.Rank, 0.5f); a.T = 600; return; } a.Mood = Mood.Graze; a.T = 0;
    }
    /// <summary>Walks along a line of points. True at the end of it.</summary>
    bool Along(Animal a, List<Vector2> way, float speed, int end, float spread)
    {
        var left = speed * Dt; end = Math.Min(end, way.Count); var off = (a.Id % 5 - 2) * spread; while (a.WayI < end && left > 0)
        {
            var to = way[a.WayI]; if (a.WayI > 0 && a.WayI < way.Count - 1) { var d0 = way[a.WayI + 1] - way[a.WayI - 1]; if (d0.LengthSquared() > 0.01f) { var by = to + Vector2.Normalize(new(-d0.Y, d0.X)) * off; if (Room(by.X, by.Y, Stops(a))) to = by; } }
            var d = to - a.Pos; var l = d.Length(); if (l <= left) { a.X = to.X; a.Y = to.Y; left -= l; a.WayI++; } else { a.X += d.X / l * left; a.Y += d.Y / l * left; left = 0; } if (l > 0.05f) a.Dir = Mx.TurnToward(a.Dir, MathF.Atan2(d.Y, d.X), Dt * 6);
        }
        if (R.Chance(0.05f)) Tread(a.X, a.Y, 1); return a.WayI >= end;
    }

    // ------------------------------------------------------------------ what they give

    static bool Penned(Animal a) => a.Pen >= 0 || a.Kind == Species.Chicken && a.OwnerBiz >= 0;
    /// <summary>A day's milk, wool and eggs, and the young. Called once a day for every animal kept on a farm.</summary>
    void Yielding(Animal a)
    {
        if (!Penned(a) || a.Drove >= 0) return; var grown = Day - a.BornDay >= Fauna.Of(a.Kind).Grown; if (!grown || a.Food < 0.3f) return;
        a.Yield = Math.Min(1, a.Yield + a.Kind switch { Species.Cow => a.Female ? 0.5f + a.Food * 0.5f : 0, Species.Sheep => 1 / 12f, Species.Chicken => a.Female && TempAt(a.X, a.Y) > -4 ? 0.55f : 0, _ => 0 });
    }
    /// <summary>Is there room at home for more of them?</summary>
    bool RoomFor(Animal a) => a.Kind == Species.Chicken ? Head(a.OwnerBiz, a.Kind) < 14 : a.Pen < 0 || InPen(a.Pen) + Bulk(a.Kind) <= Pens[a.Pen].Space * 1.1f;
    static int BeastBit(Species k) => 1 << (int)k;
    /// <summary>Does this farm keep the animal such a thing comes from?</summary>
    static bool FromBeasts(Building b, G g) => b.Stock[(int)g] > 0 && g is G.Wool or G.Milk or G.Eggs or G.Meat or G.Hide || g switch { G.Wool => (b.Beasts & BeastBit(Species.Sheep)) != 0, G.Milk => (b.Beasts & BeastBit(Species.Cow)) != 0, G.Eggs => (b.Beasts & BeastBit(Species.Chicken)) != 0, G.Meat => (b.Beasts & (BeastBit(Species.Pig) | BeastBit(Species.Sheep))) != 0, _ => false };
    public void CountBeasts() { foreach (var b in Buildings) b.Beasts = 0; foreach (var a in Animals) if (a is { Dead: false } && a.OwnerBiz >= 0 && a.Drove < 0) Buildings[a.OwnerBiz].Beasts |= BeastBit(a.Kind); }
    /// <summary>The hay a farm keeps back for its own animals.</summary>
    public int HayNeed(Building b) { var n = 0f; foreach (var p in Pens) if (p.Farm == b.Id) n += InPen(p.Id); return (int)(n * (Cal.Month(Day) is >= 7 or <= 1 ? 5 : 2)); }

    // ------------------------------------------------------------------ the chores

    bool Taken(Step k, int a, Person me) { foreach (var q in People) if (q != me && q.Alive && q.Plan.Count > 0) foreach (var s in q.Plan) if (s.K == k && s.A == a) return true; return false; }

    List<PlanStep> HerdDuty(Person p, Building b)
    {
        if (!Night && Hour < 14.5f && Sky.Storm < 0.4f) foreach (var d in Droves) if (d.By == b.Id && d.State == 0 && d.Hand < 0) { d.Hand = p.Id; p.Doing = $"going for the {Call(d.Kind, d.N)}"; return [new PlanStep(Step.Drove) { A = d.Id }, In(b.Id, Spot.Work)]; }
        foreach (var n in Pens)
        {
            if (n.Farm != b.Id || n.Done) continue; Tree tr = null; foreach (var t in TreesNear(n.Center.X, n.Center.Y, Math.Max(n.W, n.H))) if (n.Holds(t.X, t.Y, 1.5f) && !t.Dead) { if (t.Stump && !t.Down) { t.Dead = true; Unblock(t); continue; } if (t.Marked >= 0 && t.Marked != p.Id && P(t.Marked) is { Alive: true } o && o.Plan.Exists(q => q.K is Step.Fell or Step.Buck && q.A == t.Id)) continue; tr = t; break; }
            if (tr != null) { tr.Marked = p.Id; p.Doing = "clearing the ground for a pen"; return [new PlanStep(Step.Fell) { A = tr.Id }, new PlanStep(Step.Buck) { A = tr.Id }, In(b.Id, Spot.Work), new PlanStep(Step.Unload) { A = b.Id }]; }
            if (n.Fence >= n.Round) { PenDone(n); continue; } if (b.Stock[(int)G.Plank] < 2 || Taken(Step.Rail, n.Id, p)) continue; Move(b.Stock, p.Inv, G.Plank, Math.Min(6, b.Stock[(int)G.Plank])); p.Doing = "fencing a pen"; return [new PlanStep(Step.Rail) { A = n.Id }, new PlanStep(Step.Unload) { A = b.Id, B = 1 }];
        }
        if (b.Beasts == 0 || Night) return null; Animal milk = null, wool = null, egg = null; List<PlanStep> Home(PlanStep s, string doing) { p.Doing = doing; return [s, In(b.Id, Spot.Work), new PlanStep(Step.Unload) { A = b.Id }]; }
        foreach (var a in Animals) { if (a == null || a.OwnerBiz != b.Id || a.Drove >= 0 || a.Barn >= 0) continue; if (a.Dead) { if (a.MeatLeft > 0 && !Taken(Step.Slaughter, a.Id, p)) return Home(new PlanStep(Step.Slaughter) { A = a.Id }, "dressing a carcass"); continue; } if (a.Yield < 1) continue; if (a.Kind == Species.Cow) milk ??= a; else if (a.Kind == Species.Sheep) wool ??= a; else if (a.Kind == Species.Chicken) egg ??= a; }
        foreach (var n in Pens) if (n.Farm == b.Id && n.Done && Hungry(n) && Feed(b) != G.Count && !Taken(Step.Fodder, n.Id, p)) { p.Doing = "feeding the animals"; return [In(b.Id, Spot.Work), new PlanStep(Step.Fodder) { A = n.Id }]; }
        if (milk != null && !Taken(Step.Tend, milk.Id, p)) return Home(new PlanStep(Step.Tend) { A = milk.Id }, "milking"); if (egg != null && !Taken(Step.Tend, egg.Id, p)) return Home(new PlanStep(Step.Tend) { A = egg.Id }, "gathering eggs"); if (wool != null && TempAt(p.Pos) > 4 && !Taken(Step.Tend, wool.Id, p)) return Home(new PlanStep(Step.Tend) { A = wool.Id }, "shearing");
        var asks = 1; if (Goods.IsGun(p.Weapon) && Rounds(p) > 3) foreach (var a in AnimalsNear(b.Center.X, b.Center.Y, 90)) if (a.Kind is Species.Wolf or Species.Coyote && !a.Dead && CanWalk(b.DoorOut, a.Pos, ref asks)) { p.Doing = "driving off wolves"; return [new PlanStep(Step.Hunt) { A = a.Id, C = 1 }]; }
        if (R.Chance(0.3f) && ForTheKnife(b) is { } beast && !Taken(Step.Slaughter, beast.Id, p)) return Home(new PlanStep(Step.Slaughter) { A = beast.Id }, $"butchering a {Called(beast)}"); return null;
    }
    static string Called(Animal a) => a.Kind switch { Species.Cow => a.Female ? "cow" : "steer", Species.Chicken => a.Female ? "hen" : "rooster", _ => Fauna.Of(a.Kind).Name };
    void PenDone(Paddock n) { n.Fence = -1; var b = Buildings[n.Farm]; SetWants(b); Happen(Ev.Land, $"There is a new pen for animals at {b.Biz.Name}.", 0.2f, n.Center.X, n.Center.Y, b.Biz.Owner, place: b.Id, town: b.Town); if (Ours(b.Owner)) using (As(b.Owner)) Toast("The pen is fenced. It can take animals now."); }
    bool Hungry(Paddock n) { var f = 0f; var k = 0; foreach (var a in Animals) if (a is { Dead: false } && a.Pen == n.Id) { f += a.Food; k++; } return k > 0 && f / k < 0.62f; }
    static G Feed(Building b) => b.Stock[(int)G.Hay] > 0 ? G.Hay : b.Stock[(int)G.Corn] > 0 ? G.Corn : b.Stock[(int)G.Vegetables] > 30 ? G.Vegetables : G.Count;
    /// <summary>One animal more than the farm means to keep, old ones and males first. The last of a pair is spared.</summary>
    Animal ForTheKnife(Building b)
    {
        foreach (var k in new[] { Species.Pig, Species.Sheep, Species.Cow, Species.Chicken })
        {
            if ((b.Beasts & BeastBit(k)) == 0) continue; int grown = 0, males = 0; Animal him = null, her = null; var full = k == Species.Chicken ? 0.5f : 0f; foreach (var a in Animals) if (a is { Dead: false } && a.OwnerBiz == b.Id && a.Kind == k && a.Drove < 0 && a.Barn < 0 && (k == Species.Chicken || a.Pen >= 0) && Day - a.BornDay >= Fauna.Of(k).Grown) { grown++; if (a.Female) { if (her == null || a.BornDay < her.BornDay) her = a; } else { males++; if (him == null || a.BornDay < him.BornDay) him = a; } if (a.Pen >= 0 && full <= 0) full = InPen(a.Pen) / Pens[a.Pen].Space; }
            var keep = b.Keep >= 0 ? b.Keep : k switch { Species.Pig => 5, Species.Sheep => 7, Species.Cow => 5, _ => 8 }; if (grown <= keep || b.Keep < 0 && (full < 0.4f && !Hard(b) || full < 0.8f && Free(b, G.Meat) > 12)) continue; // a young herd is left to grow if (males > 1 && him != null) return him; if (grown - males > 2 && her != null) return her;
        }
        return null;
    }
    int RailStep(Person p, PlanStep s)
    {
        var n = Pens[s.A]; if (n.Farm < 0 || n.Done || n.Fence >= n.Round) return 1; var (x, y, gate) = n.Post(n.Fence); var q = new Vector2(x + 0.5f, y + 0.5f); var inner = new Vector2(Math.Clamp(q.X, n.X0 + 0.6f, n.X0 + n.W - 0.6f), Math.Clamp(q.Y, n.Y0 + 0.6f, n.Y0 + n.H - 0.6f));
        if (Vector2.Distance(p.Pos, inner) > 1.2f) { var r = Reach(p, s, inner, 1.2f); return r < 0 ? 1 : 0; } p.Dir = MathF.Atan2(q.Y - p.Y, q.X - p.X); p.Pose = Pose.Hammer; if (s.T < 1.1f) return 0; s.T = 0; if (R.Chance(0.5f)) Emit(Fxk.Hammer, p.X, p.Y, 1);
        if (n.Fence % 6 == 0 && !Use(p.Inv, G.Plank, 1)) return 1; Post(n, n.Fence++); if (n.Fence < n.Round) return 0; PenDone(n); return 1;
    }
    void Post(Paddock n, int i) { var (x, y, gate) = n.Post(i); if (gate || !InMap(x, y)) return; var c = y * Row + x; if ((Block[c] & (byte)(Blk.Wall | Blk.Water)) == 0) { Block[c] |= (byte)Blk.Fence; Touch(x, y); } }

    int FodderStep(Person p, PlanStep s)
    {
        var n = Pens[s.A]; if (n.Farm < 0 || B(n.Farm) is not { } b) return 1; var at = n.Gate - n.Out * 1.6f; if (Vector2.Distance(p.Pos, at) > 1.6f) { var r = Reach(p, s, at, 1.6f); return r < 0 ? 1 : 0; } p.Pose = Pose.Dig; if (s.T < 9) return 0; Foddered(n, b); return 1;
    }
    /// <summary>Forks out feed for one meal. What there is goes round evenly.</summary>
    void Foddered(Paddock n, Building b)
    {
        var bulk = 0f; foreach (var a in Animals) if (a is { Dead: false } && a.Pen == n.Id) bulk += Bulk(a.Kind); var need = Math.Max(1, (int)MathF.Ceiling(bulk / 3)); var got = 0; while (got < need && Feed(b) is var g && g != G.Count) { var k = Math.Min(need - got, b.Stock[(int)g]); if (k <= 0 || !Use(b.Stock, g, k)) break; got += k; }
        foreach (var a in Animals) if (a is { Dead: false } && a.Pen == n.Id) a.Food = Math.Min(1, a.Food + 0.5f * got / need); n.Fed = Day;
    }
    int TendStep(Person p, PlanStep s) { var a = An(s.A); if (a == null || a.Dead || a.Yield < 1 || a.Barn >= 0) return 1; if (Vector2.Distance(p.Pos, a.Pos) > 1.7f) { var r = Reach(p, s, a.Pos, 1.7f); return r < 0 ? 1 : 0; } Hold(a); p.Dir = MathF.Atan2(a.Y - p.Y, a.X - p.X); p.Pose = Pose.Crouch; if (s.T < TendTime(a)) return 0; Tend(p, a); return 1; }
    static readonly string[] Words = ["no", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve"];
    static string Several(int n) => n >= 0 && n < Words.Length ? Words[n] : n.ToString();
    static float TendTime(Animal a) => a.Kind switch { Species.Sheep => 11, Species.Cow => 7, _ => 3 };
    static void Hold(Animal a) { if (a.Mood is Mood.Roam or Mood.Graze or Mood.Rest) { a.Mood = Mood.Rest; a.T = Math.Max(a.T, 2); } }
    /// <summary>Takes what the animal has to give: a pail of milk, a fleece, or the eggs lying about where the hens are.</summary>
    string Tend(Person p, Animal a)
    {
        var (g, n) = a.Kind switch { Species.Cow => (G.Milk, 3), Species.Sheep => (G.Wool, 2), _ => (G.Eggs, 0) }; a.Yield = 0; if (g == G.Eggs) { n = 1; foreach (var o in AnimalsNear(a.X, a.Y, 7)) if (o.Kind == a.Kind && !o.Dead && o.OwnerBiz == a.OwnerBiz && o.Yield >= 1) { o.Yield = 0; n++; } } if (g == G.Wool) Emit(Fxk.Cloth, a.X, a.Y); Make(p.Inv, g, n); return g switch { G.Milk => "A full pail.", G.Wool => "The fleece comes off in one piece.", _ => n == 1 ? "A nest of eggs." : $"{n} nests of eggs." };
    }

    // ------------------------------------------------------------------ buying and selling

    /// <summary>The going price of one animal.</summary>
    public long HeadPrice(Species k) => k switch { Species.Cow => 900, Species.Pig => 380, Species.Sheep => 340, Species.Chicken => 35, _ => HorsePrice };
    /// <summary>How many grown ones of a kind a place would part with.</summary>
    int ToSpare(Building b, Species k) { var n = 0; foreach (var a in Animals) if (a is { Dead: false } && a.OwnerBiz == b.Id && a.Kind == k && a.Drove < 0 && Day - a.BornDay >= Fauna.Of(k).Grown / 2) n++; return b.Biz is { Closed: true } || Hard(b) ? n : n - k switch { Species.Cow => b.Kind == BKind.Ranch ? 24 : 4, Species.Pig => 4, Species.Sheep => 5, _ => 4 }; }
    /// <summary>A farm that has been scraping the bottom of the till.</summary>
    bool Hard(Building b) => b.Biz is { } z && (z.Till < 1300 || z.BadDays > 1);
    /// <summary>Who would sell so many, and for how much apiece. No building means they come by rail from back East.</summary>
    public (Building from, long each) Offer(Building to, Species k, int n)
    {
        Building best = null; var bd = 620f; foreach (var b in Buildings) if (b.Kind is BKind.Farm or BKind.Ranch && b != to && b.Biz != null && !Ours(b.Biz.Owner) && b.Done && Vector2.Distance(b.Center, to.Center) is var d && d < bd && (b.Beasts & BeastBit(k)) != 0 && ToSpare(b, k) >= n && (Hard(b) || !Droves.Exists(o => o.To == b.Id && o.Kind == k && Day - o.Made < 14))) { bd = d; best = b; }
        var price = HeadPrice(k); return (best, best == null ? price * 3 / 2 : Hard(best) ? price * 4 / 5 : price);
    }
    /// <summary>The nearest depot, where freight for a place is put down.</summary>
    Building Depot(Building b) { Building best = null; var bd = float.MaxValue; foreach (var id in StopB) if (B(id) is { } s && Vector2.Distance(s.Center, b.Center) is var d && d < bd) { bd = d; best = s; } return best; }
    /// <summary>The pen on this farm with the most room left.</summary>
    public Paddock PenWithRoom(int farm, float bulk) { Paddock best = null; var room = bulk; foreach (var p in Pens) if (p.Farm == farm && p.Done && p.Space - InPen(p.Id) is var left && left >= room) { room = left; best = p; } return best; }
    /// <summary>Why this many cannot be had for the farm, or null.</summary>
    public string HeadCheck(Building to, Species k, int n) => k == Species.Chicken ? Head(to.Id, k) + Droves.Where(d => d.State != 2 && d.To == to.Id && d.Kind == k).Sum(d => d.N) + n > 24 ? "Two dozen hens is all one yard can keep." : null : Pens.Exists(p => p.Farm == to.Id && p.Done) ? PenWithRoom(to.Id, Bulk(k) * n) == null ? "The pen will not hold so many." : null : Pens.Exists(p => p.Farm == to.Id) ? "The pen has to be fenced first." : "They need a pen first.";
    public string BuyHead(Building to, Species k, int n)
    {
        var z = to.Biz; if (HeadCheck(to, k, n) is { } no) return no; var (from, each) = Offer(to, k, n); var cost = each * n; var mine = z.Owner == You; if ((mine ? Player.Money : z.Till) < cost) return $"They cost {Goods.Money(cost)}."; if (from == null && Depot(to) == null) return "Nobody has any to sell, and there is no railroad to bring them.";
        if (mine) Player.Money -= cost; else { z.Till -= cost; z.Out += cost; } var d = new Drove { Id = Droves.Count, To = to.Id, By = to.Id, Kind = k, N = n, Paid = cost, Made = Day, Pen = k == Species.Chicken ? -1 : PenWithRoom(to.Id, Bulk(k) * n).Id }; Droves.Add(d);
        if (from == null) { Ledger.MoneyOut += cost; d.State = 3; d.From = Depot(to).Id; return $"{Upper(Several(n))} {Call(k, n)} will come on the next train to {T(B(d.From).Town)?.Name}. {(n == 1 ? "It has" : "They have")} to be fetched from the depot."; }
        Earn(from, cost); d.From = from.Id; Mark(d, from); Happen(Ev.Trade, $"{z.Name} has bought {Several(n)} {Call(k, n)} from {from.Biz.Name}.", 0.25f, to.Center.X, to.Center.Y, z.Owner, place: to.Id, town: to.Town); return $"{Upper(Several(n))} {Call(k, n)}, yours. {(n == 1 ? "It stands" : "They stand")} at {from.Biz.Name} until somebody drives {(n == 1 ? "it" : "them")} home.";
    }
    /// <summary>Picks out the ones that go: half-grown and grown, at least one of each sort if it can be had.</summary>
    void Mark(Drove d, Building from)
    {
        var l = Animals.Where(a => a is { Dead: false } && a.OwnerBiz == from.Id && a.Kind == d.Kind && a.Drove < 0 && Day - a.BornDay >= Fauna.Of(d.Kind).Grown / 2).OrderByDescending(a => a.BornDay).ToList(); var pick = new List<Animal>(); if (d.N > 1 && l.Find(a => !a.Female) is { } he) { pick.Add(he); l.Remove(he); } foreach (var a in l.Where(a => a.Female).Concat(l.Where(a => !a.Female))) if (pick.Count < d.N) pick.Add(a);
        foreach (var a in pick) { a.Drove = d.Id; a.OwnerBiz = d.To; a.Yield = 0; } d.N = pick.Count; CountBeasts();
    }
    /// <summary>Sells some of a place's animals: to a neighbour who has the money and the room, otherwise to the railroad's buyer.</summary>
    public string SellHead(Building from, Species k, int n)
    {
        n = Math.Min(n, Head(from.Id, k)); if (n <= 0) return $"There are no {Call(k, 2)} to sell."; Building best = null; Paddock into = null; var bd = 620f; foreach (var b in Buildings) if (b != from && b.Kind is BKind.Farm or BKind.Ranch && b.Biz is { Closed: false } z && !Ours(z.Owner) && z.Till > HeadPrice(k) * n + 4500 && Vector2.Distance(b.Center, from.Center) is var d0 && d0 < bd) { var p = k == Species.Chicken ? null : PenWithRoom(b.Id, Bulk(k) * n); if (k == Species.Chicken ? Head(b.Id, k) + n > 14 || b.Kind == BKind.Ranch : p == null && !(b.Kind == BKind.Ranch && k == Species.Cow)) continue; bd = d0; best = b; into = p; }
        var rail = best == null; if (rail && Depot(from) == null) return "Nobody hereabouts is buying."; var pay = rail ? HeadPrice(k) * n * 7 / 10 : HeadPrice(k) * n; var d = new Drove { Id = Droves.Count, From = from.Id, To = rail ? Depot(from).Id : best.Id, By = rail ? from.Id : best.Id, Kind = k, N = n, Made = Day, Pen = into?.Id ?? -1, Paid = pay }; Droves.Add(d);
        if (!rail) { best.Biz.Till -= pay; best.Biz.Out += pay; Earn(from, pay); } Mark(d, from); foreach (var a in Animals) if (a != null && a.Drove == d.Id && rail) a.OwnerBiz = from.Id; if (!Ours(from.Biz.Owner)) Happen(Ev.Trade, $"{from.Biz.Name} has sold {Several(n)} {Call(k, n)}{(rail ? " to the railroad's buyer" : $" to {best.Biz.Name}")}.", 0.25f, from.Center.X, from.Center.Y, from.Biz.Owner, place: from.Id, town: from.Town);
        return rail ? $"The railroad's buyer will pay {Goods.Money(pay)} when {(n == 1 ? "it stands" : "they stand")} in the yard at the depot in {T(B(d.To).Town)?.Name}." : $"{Upper(best.Biz.Name)} gives {Goods.Money(pay)} and will send for them.";
    }

    // ------------------------------------------------------------------ on the road

    IEnumerable<Animal> Of(Drove d) { foreach (var a in Animals) if (a is { Dead: false } && a.Drove == d.Id) yield return a; }
    /// <summary>Where one has to go to fetch them: the gate of the pen they are in, or the animals themselves.</summary>
    Vector2? Muster(Drove d) { foreach (var a in Of(d)) return a.Barn >= 0 && B(a.Barn) is { } b ? b.DoorOut : a.Pen >= 0 && Pens[a.Pen] is { Farm: >= 0 } p && p.Holds(a.X, a.Y, 1) ? p.Gate + p.Out * 2 : a.Pos; return null; }
    public Vector2 Whither(Drove d) => d.Pen >= 0 && Pens[d.Pen].Farm >= 0 ? Pens[d.Pen].Gate + Pens[d.Pen].Out * 2.5f : B(d.To).Front;
    void Lead(Drove d, Person p)
    {
        d.State = 1; d.Hand = p.Id; d.Trail = [p.Pos]; var k = 0; foreach (var a in Of(d)) { if (a.Barn >= 0) Turnout(a); a.Pen = -1; a.Rank = k++; a.Way = null; a.WayI = 0; a.Goal = 0; a.T = 0; a.Saddled = false; } Gesture(p, Gest.Whistle, 1.2f);
    }
    /// <summary>An animal that belongs to a drove finds its way to where the drove set out, then falls in behind.</summary>
    void Join(Animal a)
    {
        var d = Droves[a.Drove]; if (d.Trail == null || d.Trail.Count == 0) { a.Mood = Mood.Rest; a.T = 3; return; } a.Mood = Mood.Follow; a.T = 600; if (a.Way != null || a.WayI > 0) return; var way = Vector2.Distance(a.Pos, d.Trail[0]) < 1.5f ? null : FindPath(a.Pos, d.Trail[0], false, 40000); if (way != null) SetOff(a, way, 3); else { a.Way = null; a.WayI = 1; }
    }
    void TickDroves()
    {
        foreach (var d in Droves)
        {
            if (d.State is not (0 or 1) || d.Hand < 0) continue; var h = P(d.Hand); if (h is not { Alive: true } || h.JailUntil > Time || !h.IsPlayer && !h.Plan.Exists(s => s.K == Step.Drove && s.A == d.Id)) { d.Hand = -1; d.State = 0; d.Trail = null; foreach (var a in Of(d)) { a.Way = null; a.WayI = 0; a.T = 0; } continue; }
            if (d.State == 0) continue; d.Trail ??= [h.Pos]; if (h.In < 0 && Vector2.Distance(d.Trail[^1], h.Pos) > 1.4f) d.Trail.Add(h.Pos); if (h.IsPlayer && Vector2.Distance(h.Pos, Whither(d)) < 9) Arrive(d);
        }
    }
    void Arrive(Drove d)
    {
        var to = B(d.To); var yard = to.Kind == BKind.Station; var herd = yard ? -1 : Animals.Find(a => a is { Dead: false } && a.OwnerBiz == to.Id && a.Drove < 0 && a.Herd >= 0)?.Herd ?? NewHerd(); var n = 0; foreach (var a in Of(d).ToList()) { n++; a.Way = null; a.WayI = 0; a.Goal = 0; a.T = 0; a.Mood = Mood.Graze; if (yard) continue; a.Drove = -1; a.Pen = d.Pen; a.Herd = herd; } d.State = (byte)(yard ? 4 : 2); using var served = As(Ours(d.Hand) ? d.Hand : to.Biz?.Owner ?? -1); if (Ours(d.Hand) || Ours(to.Biz?.Owner ?? -1)) Toast(yard ? $"The {Call(d.Kind, n)} stand in the yard. They go with the next train." : $"The {Call(d.Kind, n)} are home."); d.Hand = -1; d.Trail = null; if (!yard) { CountBeasts(); SetWants(to); }
    }
    int DroveStep(Person p, PlanStep s)
    {
        if ((uint)s.A >= Droves.Count) return 1; var d = Droves[s.A]; if (d.State is not (0 or 1) || d.Hand != p.Id) return 1;
        if (s.C == 0)
        {
            if (Muster(d) is not { } at) { d.State = 2; d.Hand = -1; return 1; } if (Vector2.Distance(p.Pos, at) > 4) { s.T = 0; s.Way += Dt; var r = Travel(p, -1, 0, at, false); return r < 0 || s.Way > 1200 ? -1 : r > 0 && Vector2.Distance(p.Pos, at) > 9 ? -1 : r > 0 ? Off() : 0; } return Off();
            int Off() { Lead(d, p); s.C = 1; s.T = 0; s.Way = 0; p.Doing = $"driving {Call(d.Kind, d.N)} home"; return 0; }
        }
        if (s.C == 1) { p.Pose = Pose.Stand; if (s.T < 3 || s.T < 60 && Of(d).Any(a => a.Way != null || a.Mood != Mood.Follow)) return 0; s.C = 2; s.T = 0; return 0; }
        var goal = Whither(d); if (Vector2.Distance(p.Pos, goal) > 3.5f)
        {
            var last = int.MaxValue; foreach (var a in Of(d)) last = Math.Min(last, a.Way != null ? 0 : a.WayI + a.Rank); if (last != int.MaxValue && d.Trail != null && d.Trail.Count - last > 16 && s.T < 90) { p.Pose = Pose.Stand; return 0; } s.T = 0; s.Way += Dt; var r = Travel(p, -1, 0, goal, false); if (r == 0 && s.Way < 1500) return 0; if (Vector2.Distance(p.Pos, goal) > 14) return -1;
        }
        Arrive(d); return 1;
    }
    /// <summary>The train has stopped. Animals that were sent for come down the ramp, and those that were sold go up it.</summary>
    void Stockcars(Building st)
    {
        foreach (var d in Droves)
        {
            if (d.State == 3 && d.From == st.Id)
            {
                var b = B(d.To); var herd = NewHerd(); int x = (int)st.Front.X, y = (int)st.Front.Y; for (var i = 0; i < d.N; i++) { int ax = x + R.I(-6, 7), ay = y + R.I(-6, 7); if (!NearestOpen(ref ax, ref ay, 8)) (ax, ay) = (x, y); var a = AddAnimal(d.Kind, ax + 0.5f, ay + 0.5f, R.I((int)Fauna.Of(d.Kind).Grown, (int)Fauna.Of(d.Kind).Grown * 2), herd, -1, d.To); a.Drove = d.Id; a.Female = i > 0; a.Food = 0.6f; } d.State = 0; d.Made = Day; if (Ours(b.Biz?.Owner ?? -1)) using (As(b.Biz.Owner)) Toast($"Your {Call(d.Kind, d.N)} are at the depot in {T(st.Town)?.Name}.");
            }
            else if (d.State == 4 && d.To == st.Id) { var n = 0; foreach (var a in Of(d).ToList()) { RemoveAnimal(a); n++; } if (n > 0 && B(d.From) is { Biz: not null } from) { var pay = d.Paid * n / Math.Max(1, d.N); Ledger.MoneyIn += pay; Earn(from, pay); if (Ours(from.Biz.Owner)) using (As(from.Biz.Owner)) Toast($"{Goods.Money(pay)} from the railroad for your {Call(d.Kind, n)}."); } d.State = 2; }
        }
    }

    // ------------------------------------------------------------------ how other farms go about it

    /// <summary>The best ground for a pen near this farm.</summary>
    (int x, int y, int w, int h)? PenSpot(Building b)
    {
        (int x, int y, int w, int h)? best = null; var bs = -1e8f; foreach (var gap in new[] { 6, 12 }) foreach (var (w, h) in new[] { (26, 18), (18, 26), (20, 14), (14, 20) }) for (var dy = -1; dy <= 1; dy++) for (var dx = -1; dx <= 1; dx++) for (var o = -1; o <= 1; o++)
        {
            if (dx == 0 && dy == 0 || dx != 0 && dy != 0 && o != 0) continue; int x = dx > 0 ? b.X0 + b.WX + gap : dx < 0 ? b.X0 - gap - w : b.X0 + o * 9 - w / 2 + b.WX / 2, y = dy > 0 ? b.Y0 + b.WY + gap : dy < 0 ? b.Y0 - gap - h : b.Y0 + o * 9 - h / 2 + b.WY / 2; var s = FieldScore(x, y, w, h); if (s < -1e8f || !AreaFree(x - 2, y - 2, w + 4, h + 4)) continue; s += w * h * 0.004f - Vector2.Distance(new(x + w / 2f, y + h / 2f), b.Center) * 0.05f; if (s > bs) { bs = s; best = (x, y, w, h); }
        }
        return best;
    }
    /// <summary>Somewhere for a barn between the house and the pens, with its doors toward them.</summary>
    (int x, int y, int f)? BarnSpot(Building b)
    {
        var s = Specs.Of(BKind.Barn); (int x, int y, int f)? best = null; var bs = float.MaxValue; var goal = Pens.Find(p => p.Farm == b.Id)?.Gate ?? b.Front; for (var r = 10; r < 62; r += 3) for (var k = 0; k < 24; k++)
        {
            var c = b.Center + new Vector2(MathF.Cos(k * MathF.Tau / 24), MathF.Sin(k * MathF.Tau / 24)) * r; for (var f = 0; f < 4; f++) { int wx = (f & 1) == 0 ? s.W : s.D, wy = (f & 1) == 0 ? s.D : s.W, x = (int)c.X - wx / 2, y = (int)c.Y - wy / 2; var front = f switch { 0 => new Vector2(x + wx / 2f, y - 3), 1 => new(x + wx + 3, y + wy / 2f), 2 => new(x + wx / 2f, y + wy + 3), _ => new(x - 3, y + wy / 2f) }; var d = Vector2.Distance(front, goal) + Vector2.Distance(front, b.Front) * 0.4f; if (d >= bs) continue; if (!AreaFree(x - 3, y - 3, wx + 6, wy + 6) || NearRail(c.X, c.Y) < 20) continue; float lo = 1e9f, hi = -1e9f; for (var j = 0; j <= 4; j++) for (var i = 0; i <= 4; i++) { var z = HeightAt(x + wx * i / 4f, y + wy * j / 4f); lo = Math.Min(lo, z); hi = Math.Max(hi, z); } if (hi - lo > 2) continue; bs = d; best = (x, y, f); }
        }
        return best;
    }

    /// <summary>What a farmer decides about animals of an evening. Good years go into pens, stock and a barn; bad ones take them away again, and then the land.</summary>
    void Husband(Building b)
    {
        var z = b.Biz; if (z == null || b.Kind is not (BKind.Farm or BKind.Ranch)) return; if (z.Closed) { if (b.Kind == BKind.Farm && Day - z.ClosedDay > 5) foreach (var a in Animals) if (a is { Dead: false } && a.OwnerBiz == b.Id && a.Drove < 0 && Stocky(a.Kind)) { if (a.Barn >= 0) Turnout(a); a.Pen = -1; a.OwnerBiz = -1; } return; }
        if (Ours(z.Owner) || b.Kind != BKind.Farm) return;
        if (Hard(b)) { if (Day % 3 != b.Id % 3 || Droves.Exists(d => d.From == b.Id && d.State is 0 or 1 or 4)) return; var most = Species.Count; var n = 0; foreach (var k in new[] { Species.Cow, Species.Pig, Species.Sheep }) if (Head(b.Id, k) is var h && h * Bulk(k) > n) { n = (int)(h * Bulk(k)); most = k; } if (most != Species.Count) SellHead(b, most, n < 9 ? 99 : Math.Max(2, Head(b.Id, most) / 2)); if (n < 9) SellField(b); return; }
        if (Cal.Month(Day) is 10 or 11 || !R.Chance(z.Till > 20000 ? 0.75f : 0.35f) || Fields.Exists(f => f.Farm == b.Id && f.Sale > 0)) return; Paddock pen = null; var pens = 0; foreach (var p in Pens) if (p.Farm == b.Id) { pens++; if (!p.Done) return; pen = p; }
        if (pen == null) { if (z.Till > 8500 && PenSpot(b) is { } s) { var c = s.w * s.h * 4L; z.Till -= c; if (T(b.Town) is { } t) t.Treasury += c; else Ledger.MoneyOut += c; ClaimPen(b, s.x, s.y, s.w, s.h); Happen(Ev.Land, $"{z.Name} means to keep animals and has marked out a pen.", 0.3f, s.x + s.w / 2f, s.y + s.h / 2f, z.Owner, place: b.Id, town: b.Town); } return; }
        if (Droves.Exists(d => d.To == b.Id && d.State != 2)) return; var room = PenWithRoom(b.Id, 0)?.Space - InPen(PenWithRoom(b.Id, 0)?.Id ?? -1) ?? 0; var full = pens > 0 ? 1 - room / pen.Space : 0;
        if (InPen(pen.Id) >= 8 && BarnOf(b.Id) == null && !Buildings.Exists(o => o.Kind == BKind.Barn && o.Farm == b.Id) && z.Till > EstimateCost(BKind.Barn, b.Town) + 4500 && Projects.Count(p => !p.Done && p.Why == "barn") < 2 && BarnSpot(b) is { } at) { var c = EstimateCost(BKind.Barn, b.Town); z.Till -= c; var nb = PlaceBuilding(BKind.Barn, at.x, at.y, at.f, b.Town); nb.Farm = b.Id; nb.Owner = b.Owner; StartProject(nb, z.Owner, c, "barn"); Happen(Ev.Land, $"{z.Name} is putting up a barn.", 0.35f, nb.Center.X, nb.Center.Y, z.Owner, place: nb.Id, town: b.Town); return; }
        if (full < 0.45f && z.Till > 5200) { var k = Kept(b); var n = Math.Min(k == Species.Cow ? 3 : 4, (int)(room / Bulk(k))); var (_, each) = Offer(b, k, n); if (n > 0 && z.Till > each * n + 3000) BuyHead(b, k, n); return; }
        if (full > 0.85f && pens < 3 && z.Till > 11000 && PenSpot(b) is { } s2) { var c = s2.w * s2.h * 4L; z.Till -= c; if (T(b.Town) is { } t) t.Treasury += c; else Ledger.MoneyOut += c; ClaimPen(b, s2.x, s2.y, s2.w, s2.h); }
    }
    /// <summary>What this farm keeps. They stay with one kind, the one they know.</summary>
    Species Kept(Building b) { foreach (var k in new[] { Species.Pig, Species.Sheep, Species.Cow }) if ((b.Beasts & BeastBit(k)) != 0) return k; return ((int)((uint)b.Seed >> 5) % 3) switch { 0 => Species.Pig, 1 => Species.Sheep, _ => Species.Cow }; }

    /// <summary>Some farms have kept animals since before the story begins.</summary>
    void GenHerds()
    {
        var keep = R; R = new Rng(Seed ^ 0x5EED); var i = 0; try
        {
            foreach (var b in Buildings.ToList())
            {
                if (b.Kind != BKind.Farm) continue; i++; if (i % 5 is 0 or 3 || PenSpot(b) is not { } s) continue; var n = ClaimPen(b, s.x, s.y, s.w, s.h); foreach (var t in TreesNear(n.Center.X, n.Center.Y, 30).ToList()) if (n.Holds(t.X, t.Y, 1.8f)) { t.Dead = true; Unblock(t); } for (var k = 0; k < n.Round; k++) Post(n, k); n.Fence = -1; n.Bought = -R.I(200, 900);
                var kind = (i % 3) switch { 0 => Species.Cow, 1 => Species.Pig, _ => Species.Sheep }; var herd = NewHerd(); var many = (int)(n.Space * R.F(0.3f, 0.55f) / Bulk(kind)); for (var k = 0; k < many; k++) { var a = AddAnimal(kind, R.F(n.X0 + 1, n.X0 + n.W - 1), R.F(n.Y0 + 1, n.Y0 + n.H - 1), R.I(10, 44), herd, -1, b.Id); a.Pen = n.Id; a.Female = k > 0 && (k < 3 || R.Chance(0.7f)); a.Yield = R.F(0, 1); } Make(b.Stock, G.Hay, 40 + many * 6);
                if (i % 2 == 1 && BarnSpot(b) is { } at) { var nb = PlaceBuilding(BKind.Barn, at.x, at.y, at.f, b.Town); nb.Farm = b.Id; nb.Owner = b.Owner; StampBuilding(nb); nb.Condition = R.F(0.6f, 1); nb.BuiltDay = -R.I(100, 900); nb.MeshVersion++; }
            }
        }
        finally { R = keep; } CountBeasts(); foreach (var b in Buildings) if (b.Kind == BKind.Farm && b.Biz != null) SetWants(b);
    }

    // ------------------------------------------------------------------ the player among them

    void HerdOptions(Person p, Action<Act, string, int, float, float> add)
    {
        Animal near = null; var bd = 2.4f; void Look(Animal a) { if (a.Dead || !Stocky(a.Kind) || a.OwnerBiz < 0) return; var d = Vector2.Distance(a.Pos, p.Pos) - (a.Yield >= 1 && Buildings[a.OwnerBiz].Biz?.Owner == You ? 0.8f : 0); if (d < bd) { bd = d; near = a; } } if (p.In >= 0) { foreach (var a in Animals) if (a is { Dead: false } && a.Barn == p.In) Look(a); } else foreach (var a in AnimalsNear(p.X, p.Y, 3)) Look(a);
        if (near != null)
        {
            var d = near.Drove >= 0 ? Droves[near.Drove] : null; if (d is { State: 0 } && B(d.By)?.Biz?.Owner == You) { add(Act.Lead, B(d.To).Kind == BKind.Station ? $"Drive the {Call(d.Kind, d.N)} to the depot" : $"Drive the {Call(d.Kind, d.N)} home", d.Id, near.X, near.Y); return; } if (d != null || Buildings[near.OwnerBiz].Biz?.Owner != You) return;
            if (near.Yield >= 1) add(Act.Tend, near.Kind switch { Species.Cow => "Milk the cow", Species.Sheep => "Shear the sheep", _ => "Gather the eggs" }, near.Id, near.X, near.Y); if (p.Weapon == G.Knife && p.Drawn) add(Act.Knife, $"Butcher the {Called(near)}", near.Id, near.X, near.Y);
        }
        if (p.In >= 0) return; foreach (var n in Pens) if (n.Farm >= 0 && B(n.Farm).Biz?.Owner == You && n.Holds(p.X, p.Y, 2.5f)) { if (!n.Done) { if (p.Inv[(int)G.Plank] + B(n.Farm).Stock[(int)G.Plank] > 0 || n.Fence % 6 != 0) add(Act.Rail, "Set the fence posts", n.Id, p.X, p.Y); } else if (Hungry(n) && Feed(B(n.Farm)) != G.Count) add(Act.Fodder, "Feed the animals", n.Id, p.X, p.Y); break; }
    }
}
