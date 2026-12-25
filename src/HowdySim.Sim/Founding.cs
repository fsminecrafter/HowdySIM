using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>What a piece of a town may be used for. Halls, churches and the like may stand anywhere.</summary>
public enum Zoned : byte { Homes, Shops, Works, Farms, Wild, Civic }
/// <summary>A rectangle of ground the mayor has set aside.</summary>
public sealed class Quarter { public int X0, Y0, W, H; public Zoned Use; public bool Holds(float x, float y) => x >= X0 && y >= Y0 && x < X0 + W && y < Y0 + H; public bool Meets(float x, float y, float w, float h) => x < X0 + W && X0 < x + w && y < Y0 + H && Y0 < y + h; }

/// <summary>
/// New towns. Somebody pays the government for the ground, a road is found to the nearest neighbour, a street is staked out,
/// and people who have nothing to lose where they are pack bread for the way and walk there. From then on the place has to
/// live by itself: whoever comes brings savings and a trade, or goes home again.
/// </summary>
public sealed partial class World
{
    /// <summary>How far from its middle a town may lay streets and set land aside.</summary>
    public const int TownReach = 430;
    /// <summary>What a metre of street costs in wages, in cents, and how many minutes one pair of hands needs for it.</summary>
    public const int GradePay = 6; const float GradeTime = 2.4f;

    /// <summary>What the government asks from settlers, who get their land cheaper because they mean to live on it.</summary>
    public static long GrantFor(Verdict v) => v.Land * 2 / 5 / 500 * 500;
    /// <summary>The least that has to be in the chest of a new place, or nobody will go.</summary>
    public static long LeastChest(bool own) => own ? 10000 : 25000;
    /// <summary>Why the land office will not deal with the player, or nothing.</summary>
    public string NoDeed() => Player.Bounty > 0 ? $"The clerk looks at you, then at the notice on the wall. Nobody sells land to somebody with {Goods.Money(Player.Bounty)} on their head." : Me.Masked ? "Nobody signs a deed with a kerchief over the face." : null;
    /// <summary>The town the player founded and runs, if one is near enough to give orders in; otherwise the first there is.</summary>
    public Town MyTown() { Town best = null; var bd = float.MaxValue; foreach (var t in Towns) if (t.Founder == You) { var d = Vector2.Distance(new(t.CX, t.CY), Player.Pos); if (d < bd) { bd = d; best = t; } } return best; }
    /// <summary>The hall of a town, finished or not.</summary>
    public Building HallOf(Town t) { foreach (var b in Buildings) if (b.Kind == BKind.TownHall && b.Town == t.Id && !b.Ruined) return b; return null; }
    public bool HallStands(Town t) => HallOf(t) is { Done: true };
    /// <summary>A name nobody has used yet, for the clerk to suggest.</summary>
    public string NameTown(string kind) { var used = Towns.Select(t => t.Name).ToHashSet(); return Namer.TownName(R, kind, Player.Last, used); }

    // ------------------------------------------------------------------ signing the deed

    /// <summary>Buys the ground of a town. For the player's own city the player will be mayor; otherwise settlers go there, run it themselves and pay the money back.</summary>
    public (Town t, string no) Charter(float x, float y, string name, bool own, long chest)
    {
        if (own && NoDeed() is { } shut) return (null, shut); var v = Judge(x, y); if (v.No != null) return (null, v.No);
        name = name?.Trim() ?? ""; if (name.Length is < 3 or > 24) return (null, "A town needs a name, three to twenty-four letters long."); if (Towns.Exists(q => q.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return (null, "There is a town of that name already.");
        if (chest < LeastChest(own)) return (null, $"Nobody will go with less than {Goods.Money(LeastChest(own))} in the chest."); var land = own ? v.Land : GrantFor(v); if (Player.Money < land + chest) return (null, $"That comes to {Goods.Money(land + chest)}. You have {Goods.Money(Player.Money)}.");
        if (MainStreet((int)x, (int)y) is not { } m) return (null, "There is no straight stretch of firm ground here for a street."); var near = T(v.Near) ?? NearestTown(x, y, out _); if (near == null) return (null, "There is nobody left in the territory to settle it.");
        var t = new Town { Id = Towns.Count, Name = name, Kind = v.Kind, County = near.County, CX = m.cx, CY = m.cy, MainAlongX = m.along, FoundedYear = Cal.Year(Day), Zone = 105, Founder = own ? You : 1, Earth = v.Soil, Ores = v.Ore, Woods = v.Wood, LastGrowDay = Day, Born = Day, Temper = 0.05f }; Towns.Add(t);
        var node = AddNode(name, new(m.cx, m.cy), t.Id); if (!Connect(node, out var road)) { Nodes.RemoveRange(node, Nodes.Count - node); Towns.RemoveAt(t.Id); return (null, $"No wagon can get here from any road. There is water in the way, or rock."); }
        if (road != null) { WearRoad(road, 78, 1); road.Signed = false; }
        Player.Money -= land + chest; if (Capital is { } gov && gov != t) gov.Treasury += land; else Ledger.MoneyOut += land; t.Treasury = chest; if (own) { t.Mayor = You; t.Put = chest; } else t.DueTo = You; if (!own) t.Due = (land + chest) * 6 / 5;
        t.Streets.Add(new Street { AlongX = m.along, X0 = m.along ? m.cx + m.lo : m.cx, Y0 = m.along ? m.cy : m.cy + m.lo, Len = m.hi - m.lo, Rank = 0, Width = 10, Graded = 0, Name = Namer.Street(R, t, 0) }); _raw = null;
        (t.CemX, t.CemY) = Yard(t); DigWells(); t.Story = own ? $"{Player.Full} bought the ground in {t.FoundedYear} and staked out {t.Streets[0].Name} with a ball of string." : $"Settled in {t.FoundedYear} by people from {near.Name} with nothing much to lose, on money put up by {Player.Full}.";
        var n = Volunteers(t, Math.Clamp(4 + (int)(v.Good * 5) + (int)(chest / 12000), 5, 16)); if (!own && n.lead >= 0) t.Founder = n.lead; t.Pop = n.came; FitOut(t, n.lead, n.came + t.Awaited); PitchTents(t);
        Me.Journal.Add($"{Cal.Date(Day)}: {(own ? "bought the ground for" : "sent settlers out to found")} {name}, {Vector2.Distance(new(near.CX, near.CY), new(t.CX, t.CY)) / 1609f:0.0} miles {Compass(new Vector2(t.CX - near.CX, t.CY - near.CY))} of {near.Name}.");
        Happen(Ev.History, own ? $"{Player.Name} has bought the ground for a new town {Compass(new Vector2(t.CX - near.CX, t.CY - near.CY))} of {near.Name}. It is to be called {name}." : $"{n.came} people have set out from around {near.Name} to found a new village. They mean to call it {name}. {Player.Name} is paying for it.", 0.85f, t.CX, t.CY, You, town: near.Id); return (t, null);
    }

    /// <summary>Finds the new town a road: a fork off the nearest one that can be reached without crossing water. Nobody builds a bridge for a town that does not exist yet.</summary>
    bool Connect(int node, out Road made)
    {
        made = null; var at = new Vector2(Nodes[node].X, Nodes[node].Y); foreach (var (r, i, d) in WaysTo(at.X, at.Y, 5)) { if (d < 40) return true; var fork = AddNode(r.Name, r.P(i)); Nodes[fork].Fork = true; made = AddRoad(node, fork, false, true); if (made != null) return true; Nodes.RemoveAt(fork); } return false;
    }

    /// <summary>Looks around a place for the longest and flattest straight run a main street could have.</summary>
    (int cx, int cy, bool along, int lo, int hi)? MainStreet(int x, int y)
    {
        (int, int, bool, int, int)? best = null; var bs = 0f; for (var k = 0; k < 25; k++)
        {
            var a = k * 2.39996f; var r = k == 0 ? 0 : 9 * MathF.Sqrt(k); int cx = x + (int)(MathF.Cos(a) * r), cy = y + (int)(MathF.Sin(a) * r); if (!InMap(cx, cy) || HeightAt(cx, cy) < WaterZ + 0.5f) continue;
            foreach (var along in new[] { true, false }) { var (lo, hi) = Straight(along, cx, cy, 130); if (hi - lo < 62 || hi < 20 || lo > -20) continue; float low = 1e9f, high = -1e9f; for (var i = lo; i <= hi; i += 6) { var h = HeightAt(along ? cx + i : cx, along ? cy : cy + i); low = MathF.Min(low, h); high = MathF.Max(high, h); } var s = hi - lo - (high - low) * 11 - r * 0.9f; if (s > bs) { bs = s; best = (cx, cy, along, lo, hi); } }
        }
        return best;
    }
    /// <summary>How far a street could run both ways from a point before something is in its way.</summary>
    (int lo, int hi) Straight(bool alongX, int cx, int cy, int len)
    {
        bool Ok(int k) { int x = alongX ? cx + k : cx, y = alongX ? cy : cy + k; if (!InMap(x - 6, y - 6) || !InMap(x + 6, y + 6)) return false; for (var o = -4; o <= 4; o++) { var c = alongX ? (y + o) * Row + x : y * Row + x + o; if ((Block[c] & (byte)(Blk.Wall | Blk.Water | Blk.Fence)) != 0 || Paving[c] == (byte)Pave.Rail) return false; } return true; }
        int lo = 0, hi = 0; while (hi < len / 2 && Ok(hi)) hi++; while (lo > -len / 2 && Ok(lo)) lo--; return (lo, hi);
    }
    /// <summary>Where the dead will lie: dry ground, a little way out.</summary>
    (float x, float y) Yard(Town t) { var best = -1e9f; float bx = t.CX + 100, by = t.CY + 80; for (var k = 0; k < 12; k++) { var a = k * MathF.Tau / 12 + 0.4f; float x = t.CX + MathF.Cos(a) * 128, y = t.CY + MathF.Sin(a) * 128; if (!InMap((int)x, (int)y)) continue; var s = MathF.Min(40, ShoreOff(x, y)) - MathF.Abs(LayOf(x, y) - LayOf(t.CX, t.CY)) * 3 + R.F(0, 6); if (s > best) { best = s; bx = x; by = y; } } return (bx, by); }

    // ------------------------------------------------------------------ those who go

    /// <summary>Picks people who would sooner start over than stay: the jobless, the ambitious, and friends of whoever pays. The rest of the number will come by train.</summary>
    (int came, int lead) Volunteers(Town t, int n)
    {
        var at = new Vector2(t.CX, t.CY); var l = new List<(Person p, float s)>(); foreach (var p in People)
        {
            if (p is not { Alive: true, IsPlayer: false } || p.Gang >= 0 || p.Town < 0 || p.Town == t.Id || !p.Adult(Day) || p.Age(Day) > 56 || p.JailUntil > Time || p.Bounty > 0 || p.Quarry >= 0 || p.Deputy || p.Health < 60 || p.Food < 0.2f || p.Navvy >= 0 || p.Captor >= 0 || Engaged(p.Id) && Conv?.With != p.Id || T(p.Town) is not { } from || from.Pop < 18 || SlotOf(p) is { MinSkill: > 0.25f } || OwnsOpenBiz(p)) continue;
            var d = Vector2.Distance(p.Pos, at); if (d > 6500) continue; var s = (p.Job < 0 ? 0.9f : 0) + p.Ambition * 0.8f + (p.Money < 1500 ? 0.25f : 0) + p.LikeOf(You) * 0.6f + p.Skill[(int)Trade.Carpenter] * 0.4f + p.Skill[(int)Trade.Farmer] * 0.2f - d / 4200 - from.Temper * -0.4f + R.F(0, 0.35f); if (s > 0.7f) l.Add((p, s));
        }
        var came = 0; var lead = -1; foreach (var (p, _) in l.OrderByDescending(q => q.s))
        {
            if (came >= n) break; if (p.Town == t.Id) continue; var fam = Family(p); if (came + fam.Count > n + 2) continue; var stake = Math.Min(400, t.Treasury / 20); t.Treasury -= stake; p.Money += stake;
            foreach (var id in fam) if (P(id) is { Alive: true } q) { Provide(q, p, 11); Quit(q); } if (!MoveTown(p, t, null).Ok) { p.Money -= stake; t.Treasury += stake; continue; } if (lead < 0) lead = p.Id; came += fam.Count;
        }
        t.Awaited += Math.Max(0, n - came); return (came, lead);
    }
    /// <summary>Bread and cans for the road, bought in the town they are leaving, as long as money and shelves last.</summary>
    void Provide(Person p, Person pays, int meals)
    {
        if (T(p.Town) is not { } t) return; for (var k = 0; k < 4 && Meals(p.Inv) < meals; k++) { if (FoodShop(p, t, false) is not { } s) return; var g = MealOf(s); var each = Math.Max(1, Ask(s, g)); var n = (int)Math.Min(Math.Min(Free(s, g), meals - Meals(p.Inv)), pays.Money / each); if (n <= 0) return; pays.Money -= n * each; Earn(s, n * each); Move(s.Stock, p.Inv, g, n); }
    }

    // ------------------------------------------------------------------ what land is for

    public static Zoned UseOf(BKind k) => k switch
    {
        BKind.Boarding => Zoned.Homes, _ when Specs.Dwelling(k) => Zoned.Homes, BKind.Farm or BKind.Ranch or BKind.Barn => Zoned.Farms, BKind.LumberCamp or BKind.CoalMine or BKind.IronMine or BKind.CopperMine or BKind.GoldMine or BKind.Quarry or BKind.ClayPit or BKind.Trapper => Zoned.Wild,
        BKind.Blacksmith or BKind.Livery or BKind.Carpenter or BKind.Foundry or BKind.Kiln or BKind.Sawmill or BKind.Mill or BKind.Distillery or BKind.Junk => Zoned.Works, BKind.Church or BKind.School or BKind.Sheriff or BKind.TownHall or BKind.Power or BKind.Station => Zoned.Civic, _ => Zoned.Shops,
    };
    public static string UseName(Zoned u) => u switch { Zoned.Homes => "homes", Zoned.Shops => "shops", Zoned.Works => "workshops", Zoned.Farms => "farms", Zoned.Wild => "mines and timber", _ => "public buildings" };
    /// <summary>Does the mayor decide what goes where? In every other town people build as they please.</summary>
    bool Planned(Town t) => Ours(t.Founder) && !t.Auto;
    bool MayStand(Town t, Zoned use, float x, float y) { if (!Ours(t.Founder) || use == Zoned.Civic) return true; foreach (var q in t.Quarters) if (q.Holds(x, y)) return q.Use == use; return t.Auto; }
    public bool RoomFor(Town t, Zoned use) => !Planned(t) || use == Zoned.Civic || t.Quarters.Exists(q => q.Use == use);

    /// <summary>Sets a rectangle aside. What lay under it before is cut away; with no use given, that is all that happens.</summary>
    public string SetAside(Town t, int x, int y, int w, int h, Zoned? use)
    {
        int x0 = Math.Max(x, t.CX - TownReach), y0 = Math.Max(y, t.CY - TownReach), x1 = Math.Min(x + w, t.CX + TownReach), y1 = Math.Min(y + h, t.CY + TownReach); x0 = Math.Max(x0, 8); y0 = Math.Max(y0, 8); x1 = Math.Min(x1, S - 8); y1 = Math.Min(y1, S - 8); if (x1 - x0 < 12 || y1 - y0 < 12) return "That is too small to build on.";
        var keep = new List<Quarter>(); foreach (var q in t.Quarters) { if (!q.Meets(x0, y0, x1 - x0, y1 - y0)) { keep.Add(q); continue; } void Piece(int ax, int ay, int bx, int by) { if (bx - ax >= 6 && by - ay >= 6) keep.Add(new Quarter { X0 = ax, Y0 = ay, W = bx - ax, H = by - ay, Use = q.Use }); } int qx = q.X0 + q.W, qy = q.Y0 + q.H, my = Math.Max(q.Y0, y0), ny = Math.Min(qy, y1); Piece(q.X0, q.Y0, qx, my); Piece(q.X0, ny, qx, qy); Piece(q.X0, my, Math.Max(q.X0, x0), ny); Piece(Math.Min(qx, x1), my, qx, ny); }
        if (use is { } u) keep.Add(new Quarter { X0 = x0, Y0 = y0, W = x1 - x0, H = y1 - y0, Use = u }); if (keep.Count > 160) return "The plan has too many small pieces. Clear some of it first."; t.Quarters = keep; t.Snag = null; return null;
    }

    // ------------------------------------------------------------------ streets by order of the mayor

    [JsonIgnore] List<(Town t, int k)> _raw;
    /// <summary>Streets that are staked out and not yet levelled, anywhere.</summary>
    List<(Town t, int k)> RawStreets() { if (_raw != null) return _raw; var l = new List<(Town, int)>(); foreach (var t in Towns) if (t.Founder >= 0) for (var k = 0; k < t.Streets.Count; k++) if (t.Streets[k].Raw) l.Add((t, k)); return _raw = l; }

    /// <summary>What a street from here to there would be, laid straight along the longer way, or why there cannot be one.</summary>
    public (Street s, string no) StreetFor(Town t, float ax, float ay, float bx, float by)
    {
        var along = MathF.Abs(bx - ax) >= MathF.Abs(by - ay); int a = (int)MathF.Min(along ? ax : ay, along ? bx : by), b = (int)MathF.Max(along ? ax : ay, along ? bx : by), c = (int)(along ? ay : ax); foreach (var o in t.Streets) if (o.AlongX != along) { /* ends that nearly meet another street are drawn up to it */ var at = along ? o.X0 : o.Y0; var from = along ? o.Y0 : o.X0; if (c < from - 8 || c > from + o.Len + 8) continue; if (Math.Abs(a - at) < 12) a = at; if (Math.Abs(b - at) < 12) b = at; }
        var s = new Street { AlongX = along, X0 = along ? a : c, Y0 = along ? c : a, Len = b - a, Rank = t.Streets.Count == 0 ? 0 : 1 + Math.Min(7, t.Streets.Count), Width = 8, Graded = 0 }; if (s.Len < 30) return (s, "Drag farther. A street needs a hundred feet at least."); if (s.Len > 320) return (s, "That is too long for one street."); int mx = along ? (a + b) / 2 : c, my = along ? c : (a + b) / 2; if (Math.Max(Math.Abs(mx - t.CX), Math.Abs(my - t.CY)) + s.Len / 2 > TownReach) return (s, "That is outside the town's land.");
        foreach (var o in t.Streets) if (o.AlongX == along) { int oc = along ? o.Y0 : o.X0, of = along ? o.X0 : o.Y0; if (Math.Abs(oc - c) < 30 && of < b + 6 && a < of + o.Len + 6) return (s, $"Too close to {o.Name}. The lots between need room."); }
        var rail = 0; float lo = 1e9f, hi = -1e9f; for (var k = 0; k <= s.Len; k++) { int x = along ? a + k : c, y = along ? c : a + k; if (!InMap(x - 7, y - 7) || !InMap(x + 7, y + 7)) return (s, "That runs off the map."); for (var o = -4; o <= 4; o++) { int px = along ? x : x + o, py = along ? y + o : y; var i = Idx(px, py); if ((Block[i] & (byte)Blk.Water) != 0 || WaterD[i] > 0) return (s, "There is water in the way."); if ((Block[i] & (byte)Blk.Wall) != 0) return (s, $"{Cap(NameOf(BuildingAt(px, py, 1)) is { } w && w != "nowhere" ? w : "a building")} is in the way."); if ((Soil)Ground[i] == Soil.Tilled || (Block[i] & (byte)Blk.Fence) != 0) return (s, "There is a field in the way."); } if (Paving[Idx(x, y)] == (byte)Pave.Rail && ++rail > 14) return (s, "It would run along the rails."); if (k % 8 == 0) { var h = HeightAt(x, y); lo = MathF.Min(lo, h); hi = MathF.Max(hi, h); } }
        if (hi - lo > 4 + s.Len * 0.075f) return (s, "It is too steep there for wagons."); foreach (var p in Plots) if (p.Meets(s.X0 - (along ? 0 : 5), s.Y0 - (along ? 5 : 0), along ? s.Len : 10, along ? 10 : s.Len)) return (s, p.Owner == You ? "A plot of yours lies there." : $"Land of {P(p.Owner)?.Name} lies there."); return (s, null);
    }
    public static long StreetCost(Street s) => (long)s.Len * GradePay;
    public string LayStreet(Town t, float ax, float ay, float bx, float by)
    {
        var (s, no) = StreetFor(t, ax, ay, bx, by); if (no != null) return no; if (t.Treasury < StreetCost(s)) return $"The chest holds {Goods.Money(t.Treasury)}. Levelling it costs {Goods.Money(StreetCost(s))} in wages."; s.Name = Namer.Street(R, t, s.Rank); while (t.Streets.Exists(q => q.Name == s.Name)) s.Name = Namer.Street(R, t, 2 + R.I(6)); t.Streets.Add(s); _raw = null; t.Zone = Math.Clamp(MathF.Max(t.Zone, Vector2.Distance(StreetAt(s, s.Len / 2), new(t.CX, t.CY)) + 45), 90, 300); return null;
    }
    /// <summary>Takes a staked street off the plan again, before anybody has put a spade to it.</summary>
    public string DropStreet(Town t, int k) { if ((uint)k >= (uint)t.Streets.Count || k == 0) return "That one stays."; var s = t.Streets[k]; if (!s.Raw || s.Graded > 4) return "People use it already."; t.Streets.RemoveAt(k); if (t.PaveNext == k) t.PaveNext = -1; else if (t.PaveNext > k) t.PaveNext--; _raw = null; foreach (var p in People) p.Plan.RemoveAll(q => q.K == Step.Grade); return null; }
    static Vector2 StreetAt(Street s, int k) => s.AlongX ? new(s.X0 + k + 0.5f, s.Y0 + 0.5f) : new(s.X0 + 0.5f, s.Y0 + k + 0.5f);

    /// <summary>Is a street planned here, or a railroad, that nobody can see yet?</summary>
    bool Staked(int x, int y, int w, int h) { foreach (var (t, k) in RawStreets()) { var s = t.Streets[k]; var half = s.Width / 2 + 1; if (s.AlongX ? x < s.X0 + s.Len && s.X0 < x + w && y < s.Y0 + half && s.Y0 - half < y + h : x < s.X0 + half && s.X0 - half < x + w && y < s.Y0 + s.Len && s.Y0 < y + h) return true; } return Railbound(x, y, w, h); }

    bool GradeGig(Person p, Town t)
    {
        if (t.Founder < 0 || t.Treasury < GradePay * 4 || RawStreets().Count == 0) return false; foreach (var (o, k) in RawStreets()) { if (o != t) continue; var s = t.Streets[k]; var at = StreetAt(s, s.Graded); if (Vector2.Distance(p.Pos, at) > 700) continue; var on = 0; foreach (var q in People) if (q.Plan.Exists(z => z.K == Step.Grade && z.A == t.Id && z.B == k)) on++; if (on >= 5) continue; Do(p, $"levelling {s.Name}", Go(at + new Vector2(R.F(-2, 2), R.F(-2, 2))), new PlanStep(Step.Grade) { A = t.Id, B = k, Until = Time + 220 }); return true; } return false;
    }
    int GradeStep(Person p, PlanStep s)
    {
        if (T(s.A) is not { } t || (uint)s.B >= (uint)t.Streets.Count || Time > s.Until) return 1; var q = t.Streets[s.B]; if (!q.Raw || t.Treasury < GradePay) return 1; var at = StreetAt(q, q.Graded); if (Vector2.Distance(p.Pos, at) > 8) { p.Plan.Insert(0, Go(at + new Vector2(R.F(-3, 3), R.F(-3, 3)))); p.Path = null; return 0; }
        p.Pose = Pose.Dig; p.Dir = MathF.Atan2(at.Y - p.Y, at.X - p.X); if (s.T < GradeTime) return 0; s.T = 0; GradeRow(q, q.Graded); q.Graded++; t.Treasury -= GradePay; p.Money += GradePay; if (!q.Raw) { q.Graded = 99999; _raw = null; Happen(Ev.Built, $"{q.Name} in {t.Name} is level from end to end and fit for wagons.", 0.35f, at.X, at.Y, p.Id, town: t.Id); } return 0;
    }
    /// <summary>One metre of a street: trees out, stones out, earth trodden flat.</summary>
    void GradeRow(Street s, int k)
    {
        for (var o = -s.Width / 2 - 2; o <= s.Width / 2 + 2; o++)
        {
            int x = s.AlongX ? s.X0 + k : s.X0 + o, y = s.AlongX ? s.Y0 + o : s.Y0 + k; if (!InMap(x, y)) continue; var c = Idx(x, y); if ((Block[c] & (byte)Blk.Thing) != 0) foreach (var tr in TreesNear(x + 0.5f, y + 0.5f, 1.2f).ToList()) Remove(tr); if (Math.Abs(o) > s.Width / 2) continue; if (Paving[c] == 0 && (Block[c] & (byte)(Blk.Wall | Blk.Water)) == 0) { Paving[c] = (byte)Pave.Dirt; Wear[c] = Math.Max(Wear[c], (byte)170); } Touch(x, y);
        }
    }
}
