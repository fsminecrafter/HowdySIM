using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

public enum Soil : byte { Grass, Dry, Desert, Rock, Forest, Bank, Tilled, Gravel }
public enum Pave : byte { None, Dirt, Cobble, Board, Rail, Bridge, Flag }

[Flags] public enum Blk : byte { None = 0, Wall = 1, Thing = 2, Water = 4, Fence = 8, Steep = 16 }

/// <summary>
/// The whole simulated territory. The class is split by subject across files: people, trade, weather, crime and so
/// on. Nothing here knows about graphics, so the same world runs in the game and in the headless soak test.
/// </summary>
public sealed partial class World
{
    public static float Dt = Beat;         // game minutes in a tick; also real seconds at normal speed. Longer only while the weeks go by at an inn

    public int Seed;
    public Rng R;
    public double Time;
    public Ledger Ledger = new();

    public Roll<Person> People = new();
    public Roll<Animal> Animals = new();
    public Roll<Building> Buildings = new();
    public Roll<Field> Fields = new();
    public Roll<Tree> Trees = new();
    public Roll<Vehicle> Vehicles = new();
    public Roll<Town> Towns = new();
    public Roll<Gang> Gangs = new();
    public Roll<Node> Nodes = new();
    public Roll<Road> Roads = new();
    public Roll<Haul> Hauls = new();
    public Roll<Project> Projects = new();
    public Roll<WorldEvent> Events = new();
    public Roll<Sign> Signs = new();
    public Roll<Landmark> Landmarks = new();
    public Roll<Grave> Graves = new();
    public Roll<Drop> Drops = new();
    public List<float> RailX = new(), RailY = new();
    public List<float> StopS = new(); public List<int> StopB = new();
    public Train Train = new();
    [System.Text.Json.Serialization.JsonPropertyName("Me")] public PlayerState Me0 = new();
    public Sky Sky = new();

    [JsonIgnore] public List<Bullet> Bullets = new();
    [JsonIgnore] public List<Fx> Fx = new();       // one-shot sights and sounds for the front end, drained every frame
    [JsonIgnore] public INarrator Narrator = new OfflineNarrator();

    [JsonIgnore] public Person Player => P(_s.Body);
    [JsonIgnore] public int Day => Cal.Day(Time);
    [JsonIgnore] public float Hour => Cal.Hour(Time);
    [JsonIgnore] public bool Night => Hour < 5.5f || Hour > 20.5f;

    // ------------------------------------------------------------------ ticking

    int _lastHour = -1, _lastDay = -1; int _wearCursor;

    public void Tick()
    {
        _keeper = Environment.CurrentManagedThreadId; Adopt(); using var host = As(_seats[0]); Between(); Time += Dt; foreach (var _ in Everyone()) StayTick(); var t = System.Diagnostics.Stopwatch.GetTimestamp();
        void Lap(int i) { var n = System.Diagnostics.Stopwatch.GetTimestamp(); Prof[i] += n - t; t = n; }
        RebuildGrids(); Lap(0);
        TickWeather(); TickTempest(); TickTrain(); TickWire(); TickPost(); TickFavors(); if (Meetings.Count > 0 && Due(10)) TickMeetings(); if (Spurs.Count > 0 && Due(50)) RailWorks(); Lap(1);
        TickPeople(); TickTables(); Gusts(); if ((_seats.Count == 1 ? !Live || Away : Mover() == null) && !_stirred) Stir(Dt); _stirred = false; foreach (var _ in Everyone()) { TickRaid(); Watch(); if (_errand != null) RunErrand(); } Lap(2);
        TickAnimals(); if (Due(5)) TickDroves(); Lap(3);
        TickVehicles(); TickBullets(); if (Due(3)) foreach (var _ in Everyone()) Gather(Player); TickHarm(); foreach (var t0 in Towns) TipBurns(t0, Dt); foreach (var p in _falling) Airborne(p, Dt); _falling.RemoveAll(p => p.Lift <= 0 && p.LiftV == 0); Lap(4);
        DecayPaths(); HearthTick(); TickPoles(); TickCrowds(); TickFire(); Lap(5);
        var h = (int)(Time / 60);
        if (h != _lastHour) { if (_lastHour >= 0) Hourly(h % 24); _lastHour = h; }
        var d = Day;
        if (d != _lastDay) { if (_lastDay >= 0) Daily(); _lastDay = d; } Settle(1);
        Lap(6);
    }
    /// <summary>Where the time goes: grids, weather and trains, people, animals, vehicles, wear, hourly and daily work, and pathfinding within the people share.</summary>
    [JsonIgnore] public long[] Prof = new long[10];

    /// <summary>True once in so many tenths of a minute, however long the stride. The salt spreads people over the ticks.</summary>
    bool Due(int every, int salt = 0) => ((long)Math.Round(Time * 10) + salt) % every < (long)MathF.Round(Dt * 10);

    void Hourly(int hour)
    {
        TidySheets();
        Later("weather", HourWeather); for (var k = 0; k < Patches.Count; k += 500) { var from = k; var last = k + 500 >= Patches.Count; Later("weather", () => HourGround(from, last ? int.MaxValue : from + 500)); } Later("ecology", HourEcology); HourTradeSteps(hour); Later("towns", () => HourTowns(hour)); Later("gangs", () => HourGangs(hour)); Later("fate", () => HourFate(hour)); Later("stories", () => { HourVows(); HourFavours(hour); HourYarns(hour); }); Later("law", () => HourLaw(hour)); Later("social", () => HourSocial(hour)); Later("crowds", () => HourCrowds(hour)); foreach (var _ in Everyone()) if (Me.Orders.Count > 0) TickOrders(); Later("missing", FindMissing); Later("wire", () => HourWire(hour)); Later("post", () => HourPost(hour)); Later("stages", () => HourStages(hour)); Later("favors", HourFavors);
    }

    void Daily()
    {
        Later("day people", ForgetGround); for (var k = 0; k < People.Count; k += 400) { var from = k; var last = k + 400 >= People.Count; Later("day people", () => DayPeople(from, last ? int.MaxValue : from + 400)); } Later("day hats", DayHats); DayTradeSteps(); DayGrowthSteps(); DayFarmsSteps(); DayEcologySteps(); DayTownsSteps(); Later("day seasons", DaySeasons); Later("day roads", DayRoads); Later("day gangs", DayGangs); Later("day news", DayNews); Later("day company", DayCompany); Later("day debts", DayDebts); Later("day minds", DayMinds); Later("day stories", DayYarns); Later("day banks", DayBanks); Later("day memory", DayMemory);
    }

    /// <summary>
    /// The work of an hour or a day is queued and done a little at a time over the next few ticks, in the same order it
    /// always was, so that striking midnight does not stop the clock for everyone.
    /// </summary>
    [JsonIgnore] readonly Queue<(string name, Action act)> _later = new(); [JsonIgnore] public Dictionary<string, (double worst, double total, int n)> Chores = new();
    void Later(string name, Action act) => _later.Enqueue((name, act));
    /// <summary>Does this many pieces of the queued work.</summary>
    [JsonIgnore] public string LastChore = "";
    public void Settle(int most = int.MaxValue)
    {
        while (_later.Count > 0 && most-- > 0) { var t = System.Diagnostics.Stopwatch.GetTimestamp(); var (n, a) = _later.Dequeue(); a(); var took = (System.Diagnostics.Stopwatch.GetTimestamp() - t) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; var c = Chores.GetValueOrDefault(n); LastChore = n; Chores[n] = (Math.Max(c.worst, took), c.total + took, c.n + 1); }
    }

    // ------------------------------------------------------------------ places

    public static bool InMap(int x, int y) => (uint)x < (uint)S && (uint)y < (uint)S;
    public static long Idx(float x, float y) => (long)Math.Clamp((int)y, 0, S - 1) << 18 | (uint)Math.Clamp((int)x, 0, S - 1);
    public static int CIdx(float x, float y) => Math.Clamp((int)(y / CS), 0, CN - 1) << 14 | Math.Clamp((int)(x / CS), 0, CN - 1);

    public float HeightAt(float x, float y)
    {
        x = Math.Clamp(x, 0, S - 1.001f); y = Math.Clamp(y, 0, S - 1.001f);
        int xi = (int)x, yi = (int)y; int x1 = Math.Min(xi + 1, S - 1), y1 = Math.Min(yi + 1, S - 1); float fx = x - xi, fy = y - yi;
        return Mx.Lerp(Mx.Lerp(H[yi * Row + xi], H[yi * Row + x1], fx), Mx.Lerp(H[y1 * Row + xi], H[y1 * Row + x1], fx), fy);
    }

    public void Touch(int x, int y) { if (InMap(x, y)) { Spoil(PatchOf(y * Row + x)); { var at = (y >> 3) * RRow + (x >> 3); _net.Way[at].Rough = 0; if (_netB != null) _netB.Way[at].Rough = 0; } } }
    public void SetPave(int x, int y, Pave p) { if (!InMap(x, y)) return; Paving[y * Row + x] = (byte)p; Touch(x, y); }

    public Building B(int id) => (uint)id < (uint)Buildings.Count ? Buildings[id] : null;
    public Person P(int id) => (uint)id < (uint)People.Count ? People[id] : null;
    public Town T(int id) => (uint)id < (uint)Towns.Count ? Towns[id] : null;
    public Animal An(int id) => (uint)id < (uint)Animals.Count ? Animals[id] : null;

    public Building BuildingAt(float x, float y, float pad = 0)
    {
        var l = _bgrid.Look(CIdx(x, y));
        foreach (var id in l) if (Buildings[id].Contains(x, y, pad)) return Buildings[id];
        return null;
    }

    /// <summary>Ground height for someone standing here, including the floor they are on.</summary>
    public float StandHeight(float x, float y, int inside, int level)
    {
        if (inside >= 0) { var b = Buildings[inside]; var z = b.Z + Shell.Floor + level * LevelH; if (b.Spec.Levels > 1 && level < b.Spec.Levels - 1) { var pl = PlanOf(b); var q = b.ToLocal(x, y); if (pl.OnStairs(q)) z += LevelH * pl.Rise(q); } return z; }
        if (_heaps.Count > 0 && OnHeap(x, y) is { } up) return up; var i = Idx(x, y); var h = HeightAt(x, y);
        var pv = (Pave)Paving[i];
        if (pv == Pave.Bridge) return SpanAt(x, y) is { } sp ? MathF.Max(h, sp.Z(sp.Local(new(x, y)).along)) : Math.Max(h, BridgeZ);
        if (h < WaterZ - 1.1f) h = WaterZ - 1.1f; // whoever wades is never under altogether
        // up the edge of a porch and over a sill the ground rises gradually, so nobody jumps
        const float e = 0.2f; var deck = (Paving[Idx(x - e, y - e)] == (byte)Pave.Board ? 1 : 0) + (Paving[Idx(x + e, y - e)] == (byte)Pave.Board ? 1 : 0) + (Paving[Idx(x - e, y + e)] == (byte)Pave.Board ? 1 : 0) + (Paving[Idx(x + e, y + e)] == (byte)Pave.Board ? 1 : 0); if (pv == Pave.Board) deck = Math.Max(deck, 2); h += 0.045f * deck;
        if (Doorway(new(x, y)) is { Ruined: false } d) { var q = d.ToLocal(x, y); h = Mx.Lerp(h, d.Z + Shell.Floor, Mx.Smooth(-0.55f, -0.02f, q.Y) * (1 - Mx.Smooth(0.9f, 1.2f, MathF.Abs(q.X - d.DoorU)))); }
        return h;
    }
    /// <summary>What a single foot stands on: every stair and the edge of every porch, where <see cref="StandHeight"/> rises evenly. <paramref name="near"/> is the height of whoever it belongs to.</summary>
    public float FootHeight(float x, float y, int inside, int level, float near)
    {
        if (inside >= 0) { var b = Buildings[inside]; var z = b.Z + Shell.Floor + level * LevelH; if (b.Spec.Levels > 1) { var pl = PlanOf(b); var q = b.ToLocal(x, y); if (pl.OnStairs(q)) { var up = LevelH * MathF.Ceiling(pl.Rise(q) * 16 - 0.02f) / 16; if (level < b.Spec.Levels - 1) z += up; else if (near < z - 0.05f) z += up - LevelH; } } return z; }
        var pv = (Pave)Paving[Idx(x, y)]; if (pv == Pave.Bridge || _heaps.Count > 0 && OnHeap(x, y) != null || Doorway(new(x, y)) != null) return StandHeight(x, y, inside, level); var h = MathF.Max(HeightAt(x, y), WaterZ - 1.1f); return pv == Pave.Board ? h + 0.18f : h;
    }
    public const float LevelH = 3.1f, BridgeZ = 0.35f, WaterZ = -0.45f;

    public Town NearestTown(float x, float y, out float dist)
    {
        Town best = null; dist = float.MaxValue;
        foreach (var t in Towns) { var d = Vector2.Distance(new(x, y), new(t.CX, t.CY)); if (d < dist) { dist = d; best = t; } }
        return best;
    }
    public Town TownAt(float x, float y) { var t = NearestTown(x, y, out var d); return d < t.Zone + 25 ? t : null; }
    public string PlaceName(float x, float y)
    {
        var t = NearestTown(x, y, out var d); if (d < t.Zone + 20) return t.Name;
        foreach (var l in Landmarks) if (Vector2.Distance(new(x, y), new(l.X, l.Y)) < 45) return l.Name;
        var r = NearestRoad(new(x, y), out var rd, out _); if (r != null && rd < 25) return r.Name; if (TractAt(x, y) is { Name: { } nm }) return nm;
        var dx = x - t.CX; var dy = y - t.CY; var dir = MathF.Abs(dx) > MathF.Abs(dy) ? (dx > 0 ? "east" : "west") : (dy > 0 ? "south" : "north");
        return $"the country {dir} of {t.Name}";
    }

    // ------------------------------------------------------------------ neighbours

    [JsonIgnore] readonly Bins _pgrid = new(), _agrid = new(), _tgrid = new(), _bgrid = new();

    void RebuildGrids()
    {
        _pgrid.Sweep(); _agrid.Sweep();
        foreach (var p in People) if (!p.Gone && !p.Buried && !p.Out) _pgrid[CIdx(p.X, p.Y)].Add(p.Id);
        for (var i = 0; i < Animals.Count; i++) { var a = Animals[i]; if (a != null) _agrid[CIdx(a.X, a.Y)].Add(i); }
    }
    public void RebuildStatics()
    {
        ForgetGround(); _tgrid.Clear(); _bgrid.Clear();
        foreach (var t in Trees) if (!t.Dead) _tgrid[CIdx(t.X, t.Y)].Add(t.Id);
        foreach (var b in Buildings) IndexBuilding(b);
        RebuildGrids();
    }
    void IndexBuilding(Building b)
    {
        for (var cy = (b.Y0 - 2) / CS; cy <= (b.Y0 + b.WY + 2) / CS; cy++) for (var cx = (b.X0 - 2) / CS; cx <= (b.X0 + b.WX + 2) / CS; cx++)
            if (cx >= 0 && cy >= 0 && cx < CN && cy < CN) { var l = _bgrid[cy * CRow + cx]; if (!l.Contains(b.Id)) l.Add(b.Id); }
    }

    static IEnumerable<int> Near(Bins grid, float x, float y, float r)
    {
        int x0 = Math.Max(0, (int)((x - r) / CS)), x1 = Math.Min(CN - 1, (int)((x + r) / CS)), y0 = Math.Max(0, (int)((y - r) / CS)), y1 = Math.Min(CN - 1, (int)((y + r) / CS));
        for (var cy = y0; cy <= y1; cy++) for (var cx = x0; cx <= x1; cx++) { var l = grid.Look(cy * CRow + cx); for (var i = 0; i < l.Count; i++) yield return l[i]; }
    }
    public IEnumerable<Person> PeopleNear(float x, float y, float r) { foreach (var id in Near(_pgrid, x, y, r)) { var p = People[id]; if ((p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y) <= r * r) yield return p; } }
    public IEnumerable<Animal> AnimalsNear(float x, float y, float r) { foreach (var id in Near(_agrid, x, y, r)) { var p = Animals[id]; if (p != null && p.Barn < 0 && (p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y) <= r * r) yield return p; } }
    public IEnumerable<Tree> TreesNear(float x, float y, float r) { Settle1(); foreach (var id in Near(_tgrid, x, y, r)) { var p = Trees[id]; if (!p.Dead && (p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y) <= r * r) yield return p; } }
    public IEnumerable<Building> BuildingsNear(float x, float y, float r) { var seen = new HashSet<int>(); foreach (var id in Near(_bgrid, x, y, r)) if (seen.Add(id)) { var b = Buildings[id]; if (b.Contains(x, y, r)) yield return b; } }

    /// <summary>Can one spot see another? Buildings block, and walls of the same building do not.</summary>
    public bool Sees(Person a, Person b)
    {
        if (a.In != b.In) return false;
        if (a.In >= 0) return a.Level == b.Level;
        return Clear(a.X, a.Y, b.X, b.Y, Blk.Wall);
    }
    public bool Clear(float ax, float ay, float bx, float by, Blk mask)
    {
        var d = MathF.Max(MathF.Abs(bx - ax), MathF.Abs(by - ay)); var n = (int)(d * 1.4f) + 1;
        for (var i = 1; i < n; i++) { var t = i / (float)n; if ((Block[Idx(ax + (bx - ax) * t, ay + (by - ay) * t)] & (byte)mask) != 0) return false; }
        return true;
    }

    // ------------------------------------------------------------------ goods and money. All changes go through here.

    public void Make(int[] stock, G g, int n) { if (n <= 0) return; stock[(int)g] += n; Ledger.Made[(int)g] += n; }
    public bool Use(int[] stock, G g, int n) { if (n <= 0) return true; if (stock[(int)g] < n) return false; stock[(int)g] -= n; Ledger.Used[(int)g] += n; return true; }
    public static int Move(int[] from, int[] to, G g, int n) { n = Math.Min(n, from[(int)g]); if (n <= 0) return 0; from[(int)g] -= n; to[(int)g] += n; return n; }
    public void ImportGood(int[] stock, G g, int n) { stock[(int)g] += n; Ledger.Imported[(int)g] += n; }
    public void ExportGood(int[] stock, G g, int n) { stock[(int)g] -= n; Ledger.Exported[(int)g] += n; }

    public long TotalMoney()
    {
        long m = 0; foreach (var s in _seats) m += s.Me.Bank; for (var i = 0; i < TrainN; i++) m += TrainNo(i).Payroll; foreach (var l in Mail) m += l.Cents; foreach (var c in Stages) m += c.Box;
        foreach (var p in People) if (!p.Gone) m += p.Money;
        foreach (var b in Buildings) { m += b.Loose + b.Tin; if (b.Biz != null) m += b.Biz.Till; }
        foreach (var t in Towns) m += t.Treasury; foreach (var p in Spurs) m += p.Fund;
        foreach (var g in Gangs) m += g.Loot;
        foreach (var p in Projects) if (!p.Done) m += p.Budget;
        foreach (var d in Drops) if (!d.Gone) m += d.Money;
        foreach (var h in Hauls) if (h.State is HaulState.Waiting or HaulState.Taken or HaulState.Carried) m += h.Fee;
        return m;
    }
    public long[] TotalGoods()
    {
        var t = new long[Goods.N];
        void Add(int[] s) { for (var i = 0; i < Goods.N; i++) t[i] += s[i]; }
        foreach (var p in People) if (!p.Gone) { Add(p.Inv); foreach (var g in Garb.All) t[(int)g] += Worn(p, g); }
        foreach (var b in Buildings) Add(b.Stock);
        foreach (var v in Vehicles) if (!v.Gone) Add(v.Cargo);
        foreach (var d in Drops) if (!d.Gone) t[(int)d.Good] += d.N; foreach (var b in Bullets) if (b.Blade) t[(int)G.Throw]++; foreach (var a in Animals) if (a is { Slung: { } s }) foreach (var g in s) if (g >= 0) t[g]++;
        for (var i = 0; i < TrainN; i++) Add(TrainNo(i).Freight); foreach (var p in Spurs) Add(p.Stock); foreach (var q in Towns) if (q.Crate != null) Add(q.Crate);
        return t;
    }

    // ------------------------------------------------------------------ news

    public WorldEvent Happen(Ev kind, string text, float weight, float x, float y, int who = -1, int whom = -1, int place = -1, int town = -2, long amount = 0)
    {
        var t = town == -2 ? TownAt(x, y)?.Id ?? -1 : town;
        var e = new WorldEvent { Id = Events.Count, Time = Time, Kind = kind, Text = text, Weight = weight, X = x, Y = y, Who = who, Whom = whom, Place = place, Town = t, Amount = amount };
        Events.Add(e);
        return e;
    }
    public void Toast(string s) { if (Toasts.Count < 40) Toasts.Add(s); }
    public void Emit(Fxk k, float x, float y, float a = 0, float b = 0, int id = -1) { if (Fx.Count < 512) Fx.Add(new Fx(k, x, y, a, b, id)); }
}

/// <summary>Things worth seeing or hearing that leave no trace in the simulation itself.</summary>
public enum Fxk : byte { Draw, Load, Dry, Shot, Blood, Dust, Chop, TreeFall, Hammer, Thunder, Punch, Coin, Whistle, Bell, Splash, Door, Hoof, Spark, Puff, Shatter, Dynamite, Howl, Cluck, Moo, Neigh, Scream, Cheer, PoliceWhistle, Cloth, Bite, Gulp, Match, Rattle, Crack, Burst, Crumble, Thud, Plunger, Groan, Smash, Bolt, Bills, Snip, Boom, Pour, Hiss, Whoosh }
public readonly record struct Fx(Fxk Kind, float X, float Y, float A, float B, int Id);
