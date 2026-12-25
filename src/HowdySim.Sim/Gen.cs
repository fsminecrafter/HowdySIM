using System.Numerics;

namespace HowdySim.Sim;

/// <summary>
/// Makes the territory as it stands on the morning the game begins. This is the only place where goods, money and
/// people come from nowhere; from the first tick on, the ledger accounts for everything.
/// </summary>
public sealed partial class World
{
    public float RiverA, RiverB; // where the river bends and the railroad curves
    /// <summary>Which bank of the river a place is on.</summary>
    public int Side(float x, float y) => x < RiverX(y) ? 0 : 1;
    float RiverX(float y) => 880 + 70 * MathF.Sin(y / 215f + RiverA) + 42 * Mx.Noise(y / 120f, 3.3f, Seed + 5);
    float RiverW(float y) => 8.5f + 2.2f * Mx.Noise(y / 90f, 8.1f, Seed + 6);
    /// <summary>Metres to the middle of the river, or on newer land to the nearest shore.</summary>
    float RiverDist(float x, float y) { if (Chart != null) return MathF.Max(0, Chart.Water(x, y)); var k = (RiverX(y + 2) - RiverX(y - 2)) / 4; return MathF.Abs(x - RiverX(y)) / MathF.Sqrt(1 + k * k); }
    float RailYAt(float x) => 832 + 20 * MathF.Sin(x / 330f + RiverB) + 6 * MathF.Sin(x / 140f);

    /// <summary>For the tests: lay out new worlds on the land from before maps could be chosen.</summary>
    public static bool OldLand;
    /// <summary>The smallest map and the largest, in metres a side.</summary>
    public const int Least = 2048, Most = 204800;

    public static World Create(int seed, string first, string last, bool female, Action<string> say = null, int size = Least, LandPlan plan = null, Chart land = null, Action<World> seen = null)
    {
        SetSize(OldLand ? OldS : Math.Clamp(size, Least, Most));
        Cal.First = Cal.Begins; var w = new World { Seed = seed, R = new Rng(seed), StartYear = Cal.Begins, Poled = true, Outlined = true }; w.Time = 7 * 60 + 10; w.Size = S; w.Elder = OldLand; w._keeper = Environment.CurrentManagedThreadId;
        if (w.Elder) { say?.Invoke("Raising hills and cutting a river"); w.RiverA = w.R.F(0, 6.28f); w.RiverB = w.R.F(0, 6.28f); w.GenTowns(); w.GenTerrain(); w.GenRail(); } else w.Settle(plan, say, land); w.ChooseSeat(); seen?.Invoke(w); w.RebuildStatics();
        say?.Invoke("Laying out streets"); w.GenStreets(); if (w.Elder) { say?.Invoke("Planting forests"); w.GenTrees(); } w.Thick = true;
        say?.Invoke("Putting up buildings"); foreach (var t in w.Towns) { w.GenBuildings(t); if (w.Find(t.Id, BKind.Sheriff) is { } office) w.Found(t, office); } w.SortStops(); w.LaySidings(); w.GenCountry(); w.GenHideouts();
        say?.Invoke("Wearing in the roads"); w.GenRoads(); { var sw = System.Diagnostics.Stopwatch.StartNew(); w.SweepRoads(); if (Aloud) Console.Write($"[sweep {sw.ElapsedMilliseconds}] "); } w.MakePlayer(first, last, female);
        say?.Invoke("Settling families"); foreach (var t in w.Towns) w.GenFolk(t); w.GenGangs(); w.GenGraves(); foreach (var r in w.Roads) if (w.Nodes[r.A].Building >= 0) r.Name = Namer.Road(w.R, w.Nodes[r.A], w.Nodes[r.B], w);
        say?.Invoke("Stocking shelves"); w.GenStocks(); w.GenAnimals(); w.GenHistory(); w.GenHerds(); w.RebuildStatics();
        foreach (var t in w.Towns) { t.Pop = w.People.Count(p => p.Alive && p.Town == t.Id); foreach (var b in w.Buildings) if (b.Town == t.Id && b.Biz != null) w.SetWants(b); }
        foreach (var b in w.Buildings) { b.Plan = null; if (b.Biz != null) w.SetWants(b); }
        w.SpaceTrains(Math.Max(0, w.StopB.IndexOf(w.Find(0, BKind.Station)?.Id ?? -1))); w.Furnish(false); w.DigWells(); w.Outline(); w.FoundLines(true); w.Ledger = new Ledger { Initial = w.TotalGoods(), MoneyInitial = w.TotalMoney() };
        foreach (var p in w.Patches) p.M = null; w.Train.NextRun = w.Time + 4; w.Happen(Ev.History, "The morning train pulled in.", 0.05f, w.Player.X, w.Player.Y); return w;
    }

    // ------------------------------------------------------------------ land

    void GenTowns()
    {
        var used = new HashSet<string>();
        void Add(string kind, float x, float y, bool along, int founded, long treasury)
        {
            var founder = Namer.Last(R); var t = new Town { Id = Towns.Count, Kind = kind, CX = (int)x, CY = (int)y, MainAlongX = along, FoundedYear = founded, Treasury = treasury, Name = Namer.TownName(R, kind, founder, used) }; t.Story = Namer.TownStory(R, t, (R.Chance(0.5f) ? "Colonel " : "Old ") + founder); Towns.Add(t);
        }
        float cx = 590 + R.F(-25, 25), ax = 1190 + R.F(-30, 30);
        Add("city", cx, RailYAt(cx) - 88, true, 1858, 900000); Add("cattle", ax, RailYAt(ax) - 84, true, 1867, 260000); Add("mining", 610 + R.F(-25, 25), 240 + R.F(-15, 15), R.Chance(0.5f), 1871, 200000);
        Add("farming", 430 + R.F(-20, 20), 1190 + R.F(-15, 15), R.Chance(0.5f), 1863, 160000); Add("timber", 240 + R.F(-15, 15), 440 + R.F(-20, 20), R.Chance(0.5f), 1876, 110000);
        Towns[0].Telegraph = Towns[1].Telegraph = Towns[2].Telegraph = true; Towns[0].Rail = Towns[1].Rail = true;
        foreach (var t in Towns) { var a = t.MainAlongX; t.CemX = t.CX + (a ? 118 : 72) * (R.Chance(0.5f) ? 1 : -1); t.CemY = t.CY - (a ? 72 : 118); t.Zone = t.Id == 0 ? 135 : 105; }
    }

    /// <summary>Surveys the land the seed has made, chooses places for the towns and lays the railroad and the long roads.</summary>
    void Settle(LandPlan plan, Action<string> say, Chart land)
    {
        say?.Invoke("Raising hills and letting the rivers run"); Chart = land is { } had && had.Seed == Seed && had.S == S ? had : new Chart(Seed, S); Wishes = plan; say?.Invoke("Surveying the country");
        { var names0 = new HashSet<string>(); var luck = new Rng(Seed * 17 + 3); Tracts = Sketch.Tracts(Chart); foreach (var t in Tracts) { var q = plan?.Tracts.Find(q => q.Id == t.Id); t.Name = Namer.Tract(luck, t.Kind, names0); if (q?.Name != null) { t.Name = q.Name; t.Story = q.Story; } } }
        var sv = new Survey(Chart, R); sv.Settle(plan); var used = new HashSet<string>(); var names = new HashSet<string>(); foreach (var c in plan?.Counties ?? []) foreach (var t in c.Towns) if (t.Name != null) used.Add(t.Name);
        foreach (var s in sv.Sites)
        {
            var c = new County { Id = Counties.Count, X = s.At.X, Y = s.At.Y, Name = s.Plan?.Name ?? Namer.CountyName(R, names), Story = s.Plan?.Story, Written = s.Plan?.Story != null }; names.Add(c.Name); Counties.Add(c);
            for (var k = 0; k < 5; k++)
            {
                var kind = Survey.Roles[k]; var w = s.Plan?.Towns.Find(q => q.Kind == kind); var founder = Namer.Last(R); var t = new Town { Id = Towns.Count, County = c.Id, Kind = kind, CX = (int)s.Towns[k].X, CY = (int)s.Towns[k].Y, MainAlongX = s.Along[k], FoundedYear = w is { Founded: > 1780 and < 1886 } ? w.Founded : (new[] { 1858, 1867, 1871, 1863, 1876 })[k] + (c.Id == 0 ? 0 : R.I(-5, 7)), Treasury = (new long[] { 900000, 260000, 200000, 160000, 110000 })[k], Name = w?.Name ?? Namer.TownName(R, kind, founder, used), Telegraph = k < 3, Rail = k < 2 };
                t.Motto = w?.Motto ?? t.Motto; t.Story = w?.Story ?? Namer.TownStory(R, t, (R.Chance(0.5f) ? "Colonel " : "Old ") + founder); t.Zone = k == 0 ? 135 : 105; Towns.Add(t); var best = -1e9f; for (var q = 0; q < 4; q++) { float dx = (t.MainAlongX ? 118 : 72) * ((q & 1) == 0 ? 1 : -1), dy = (t.MainAlongX ? 72 : 118) * (q < 2 || t.Rail ? -1 : 1), x = t.CX + dx, y = t.CY + dy; var sc = MathF.Min(30, Chart.ShoreAt(x, y).D) + R.F(0, 3); if (sc > best) { best = sc; t.CemX = x; t.CemY = y; } }
                Pads.Add(new Pad { X = t.CX, Y = t.CY, CemX = t.CemX, CemY = t.CemY, Level = TownLevel(t) });
            }
        }
        say?.Invoke("Laying the railroad"); (RailX, RailY, RailH) = sv.Rail(Pads); IndexRail(); _trunks = new(); for (var k = 0; k + 1 < sv.Sites.Count; k++) { var (a, b) = (from i in Enumerable.Range(k * 5, 5) from j in Enumerable.Range(k * 5 + 5, 5) orderby Vector2.Distance(new(Towns[i].CX, Towns[i].CY), new(Towns[j].CX, Towns[j].CY)) select (i, j)).First(); _trunks.Add((a, b, sv.Trunk(new(Towns[a].CX, Towns[a].CY), new(Towns[b].CX, Towns[b].CY)))); }
        IndexLanes(_trunks.Select(t => (t.p.ConvertAll(q => q.X), t.p.ConvertAll(q => q.Y)))); say?.Invoke("Growing forests"); if (S <= 2600) WakeAround([new(S / 2f, S / 2f)], S); else WakeAround(Towns.Select(t => new Vector2(t.CX, t.CY)), 480);
    }
    [System.Text.Json.Serialization.JsonIgnore] List<(int a, int b, List<Vector2> p)> _trunks = new();
    /// <summary>The five towns of a county, in the order city, cattle, mining, farming, timber.</summary>
    IEnumerable<Town[]> CountyTowns() { for (var k = 0; k + 4 < Towns.Count; k += 5) yield return [Towns[k], Towns[k + 1], Towns[k + 2], Towns[k + 3], Towns[k + 4]]; }
    /// <summary>How far south of a town the rails run, there where they pass it.</summary>
    float RailRow(Town t, float x) => Elder ? RailYAt(x) : t.CY + Survey.Yard(t.Role);

    (float x, float y, float r)[] _ponds;
    void GenTerrain()
    {
        _ponds = [(Towns[3].CX + 150, Towns[3].CY - 60, 12), (Towns[1].CX + 160, Towns[1].CY + 210, 14), (Towns[4].CX - 90, Towns[4].CY + 140, 10)]; var sd = Seed;
        Parallel.For(0, S, y =>
        {
            for (var x = 0; x < S; x++)
            {
                var d = RiverDist(x, y); var hw = RiverW(y); var valley = Mx.Smooth(hw + 4, hw + 120, d);
                var north = Mx.Smooth(620, 150, y + Mx.Noise(x / 210f, y / 210f, sd + 1) * 130); var ridge = 1 - MathF.Abs(Mx.Noise(x / 175f, y / 175f, sd + 2)); ridge *= ridge;
                var des = DesertAt(x, y); var mesa = des * Mx.Smooth(0.14f, 0.24f, Mx.Noise(x / 135f, y / 135f, sd + 3)) * (7 + 2.5f * Mx.Noise(x / 40f, y / 40f, sd + 4));
                var h = (2.1f + Mx.Fbm(x / 270f, y / 270f, 4, sd + 10) * 4.2f + north * ridge * 25 + mesa) * valley + Mx.Noise(x / 24f, y / 24f, sd + 11) * 0.22f * (0.4f + valley) + 0.35f;
                foreach (var t in Towns) { var q = Vector2.Distance(new(x, y), new(t.CX, t.CY)); if (q < 250) { var level = TownLevel(t); h = Mx.Lerp(level + Mx.Noise(x / 30f, y / 30f, sd + 12) * 0.10f, h, Mx.Smooth(135, 235, q)); } }
                foreach (var (px, py, pr) in _ponds) { var q = Vector2.Distance(new(x, y), new(px, py)) + Mx.Noise(x / 9f, y / 9f, sd + 13) * 2.2f; if (q < pr + 60) { h = Mx.Lerp(0.15f, h, Mx.Smooth(pr + 4, pr + 60, q)); if (q < pr + 3) h = Mx.Lerp(-1.5f, 0.15f, Mx.Smooth(pr * 0.35f, pr + 3, q)); } }
                var ry = RailYAt(x); var rd = MathF.Abs(y - ry); if (rd < 26) h = Mx.Lerp(RailGrade(x), h, Mx.Smooth(5, 26, rd));
                if (d < hw + 5) h = Mx.Lerp(-0.6f - 1.5f * (1 - Mx.Sat(d / hw)), Math.Max(h, 0.1f), Mx.Smooth(hw - 2.5f, hw + 5, d));
                H[y * Row + x] = h;
            }
        });
        Parallel.For(0, S, y =>
        {
            for (var x = 0; x < S; x++)
            {
                var i = y * Row + x; var h = H[i]; float gx = H[y * Row + Math.Min(S - 1, x + 1)] - H[y * Row + Math.Max(0, x - 1)], gy = H[Math.Min(S - 1, y + 1) * Row + x] - H[Math.Max(0, y - 1) * Row + x]; var sl = MathF.Sqrt(gx * gx + gy * gy) / 2;
                var depth = WaterZ - h; if (depth > 0) { WaterD[i] = (byte)Math.Clamp(depth * 80, 1, 255); if (depth > 0.3f) Block[i] |= (byte)Blk.Water; } if (sl > 0.8f) Block[i] |= (byte)Blk.Steep;
                var n = Mx.Noise(x / 33f, y / 33f, sd + 20); var f = ForestAt(x, y); var des = DesertAt(x, y);
                Ground[i] = (byte)(h < 0.05f ? Soil.Bank : sl > 0.55f || h > 13 + n * 4 ? Soil.Rock : des > 0.55f + n * 0.2f ? Soil.Desert : f > 0.5f + n * 0.15f ? Soil.Forest : des > 0.25f + n * 0.2f || Mx.Noise(x / 130f, y / 130f, sd + 21) > 0.42f ? Soil.Dry : Soil.Grass);
            }
        });
        for (var cy = 0; cy < CN; cy++) for (var cx = 0; cx < CN; cx++)
        {
            int x = cx * CS + 8, y = cy * CS + 8, c = cy * CRow + cx; var fert = (Soil)Ground[y * Row + x] switch { Soil.Desert => 0.14f, Soil.Rock => 0.28f, Soil.Dry => 0.5f, Soil.Forest => 0.6f, Soil.Bank => 0.6f, _ => 0.8f } + 0.2f * (1 - Mx.Smooth(20, 160, RiverDist(x, y))); Fertile[c] = Mx.Sat(fert); Grass[c] = Fertile[c] * R.F(0.65f, 0.95f); Moist[c] = Mx.Sat(0.18f + Fertile[c] * 0.3f);
        }
    }
    float TownLevel(Town t) => t.Kind switch { "mining" => 8.5f, "timber" => 3.4f, _ => 1.6f };
    float RailGrade(float x) { var h = 1.5f; foreach (var t in Towns) if (t.Rail) h = Mx.Lerp(TownLevel(t), h, Mx.Smooth(120, 260, MathF.Abs(x - t.CX))); return Mx.Lerp(0.75f, h, Mx.Smooth(14, 90, MathF.Abs(x - RiverX(RailYAt(x))))); }
    float DesertAt(float x, float y) => Chart != null ? Chart.Waste(x, y) : Mx.Smooth(0.66f, 0.90f, (x * 0.55f + y * 0.62f) / S + Mx.Noise(x / 240f, y / 240f, Seed + 30) * 0.09f - 0.18f * (1 - Mx.Smooth(20, 130, RiverDist(x, y))));
    float ForestAt(float x, float y) => Chart != null ? Chart.Wood(x, y) : Mx.Smooth(0.40f, 0.74f, 1.05f - (x * 0.95f + MathF.Abs(y - 400) * 0.95f) / S + Mx.Noise(x / 120f, y / 120f, Seed + 31) * 0.22f - DesertAt(x, y));

    void GenRail()
    {
        for (var x = 0f; x <= S - 1; x += 4) { RailX.Add(x); RailY.Add(RailYAt(x)); } IndexRail();
        for (var s = 0f; s < RailLen; s += 0.4f)
        {
            var (p, d) = RailAt(s); var n = new Vector2(-MathF.Sin(d), MathF.Cos(d)); for (var o = -1.4f; o <= 1.4f; o += 0.5f) { var q = p + n * o; int x = (int)q.X, y = (int)q.Y; if (!InMap(x, y)) continue; var c = y * Row + x; Paving[c] = (byte)Pave.Rail; Block[c] = (byte)(WaterD[c] > 0 ? Blk.Water : Blk.None); Wear[c] = 0; }
        }
    }

    void GenStreets()
    {
        foreach (var t in Towns)
        {
            TryStreet(t, t.MainAlongX, t.CX, t.CY, t.Role == 0 ? 210 : t.Role == 1 ? 170 : 140, 0); GrowStreets(t); if (t.Role <= 2) GrowStreets(t); if (t.Role == 0) { GrowStreets(t); GrowStreets(t); } t.Zone = t.Role == 0 ? 135 : 105;
        }
        foreach (var c in Towns) { if (c.Role != 0) continue; var m = c.Streets[0]; for (var k = 0; k < m.Len; k++) PaveRow(m, k); m.PavedTo = m.Len; m.Paved = true; if (c.Streets.Count < 2) continue; var x1 = c.Streets[1]; for (var k = 0; k < x1.Len * 2 / 3; k++) PaveRow(x1, k); x1.PavedTo = x1.Len * 2 / 3; }
    }

    void GenTrees() { Thicket(R, false); }
    /// <summary>Whether the woods of this world are as thick as they are grown today. Older ones were planted sparsely and are filled up once, when they are read.</summary>
    public bool Thick;
    const int MostTrees = 17500;
    /// <summary>How likely a tree is to stand here, and which. In the heart of a wood they stand four paces apart, on the plain there is one here and there.</summary>
    (float p, byte kind) Growth(float x, float y, Rng r)
    {
        var g = (Soil)Ground[Idx(x, y)]; var f = ForestAt(x, y); var rd = RiverDist(x, y) - RiverW(y); var grove = Mx.Smooth(0.28f, 0.5f, Mx.Noise(x / 55f, y / 55f, Seed + 40)); var glade = Mx.Smooth(-0.42f, -0.18f, Mx.Noise(x / 34f, y / 34f, Seed + 41));
        var p = f * f * (0.42f + 0.40f * grove) * (0.12f + 0.88f * glade) + grove * 0.045f + 0.003f; var kind = (byte)(y < 620 || f > 0.4f ? 2 : 0); if (rd < 26) { p = Math.Max(p, 0.075f); kind = 1; }
        if (g == Soil.Desert) { p = 0.017f; kind = 3; } if (g == Soil.Rock) { p = 0.035f; kind = 2; } if (g == Soil.Dry && kind == 0) p *= 0.5f; if (kind == 2 && r.Chance(0.1f) && f < 0.7f) kind = 0; if (g != Soil.Desert && r.Chance(0.012f)) kind = 4; return (p, kind);
    }
    void Thicket(Rng r, bool grown)
    {
        var W = S / 3 + 1; var occ = new bool[W * W]; var placed = 0; foreach (var t in Trees) if (!t.Dead) { occ[(int)(t.Y / 3) * W + (int)(t.X / 3)] = true; placed++; }
        for (var k = 0; k < 430000 && placed < MostTrees; k++)
        {
            float x = r.F(5, S - 5), y = r.F(5, S - 5); var i = Idx(x, y); if (Block[i] != 0 || Paving[i] != 0 || WaterD[i] > 0) continue; var cell = (int)(y / 3) * W + (int)(x / 3); if (occ[cell]) continue; var (p, kind) = Growth(x, y, r); if (!r.Chance(p)) continue;
            var tn = NearestTown(x, y, out var td); if (td < 105 && !r.Chance(0.0015f)) continue; if (Vector2.Distance(new(x, y), new(tn.CemX, tn.CemY)) < 16 || (Elder ? MathF.Abs(y - RailYAt(x)) < 6 : NearRail(x, y) < 8)) continue; if (grown && !Wildland(x, y, td, tn)) continue;
            occ[cell] = true; var young = r.Chance(0.22f); var t = new Tree { Id = Trees.Count, X = x, Y = y, Kind = kind, Size = young ? r.F(0.14f, 0.42f) : Math.Clamp(0.76f + r.Gauss() * 0.2f, 0.3f, 1) }; Trees.Add(t); Block[i] |= (byte)Blk.Thing; _tgrid[CIdx(x, y)].Add(t.Id); placed++;
        }
    }
    /// <summary>Land nobody has any use for: no road, no field, no yard.</summary>
    bool Wildland(float x, float y, float td, Town tn)
    {
        var i = Idx(x, y); if (Wear[i] > 40 || (Soil)Ground[i] == Soil.Tilled || td < tn.Zone * 0.9f || Scorch[i] > 0) return false; for (var b = -1; b <= 1; b++) for (var a = -1; a <= 1; a++) { var c = Idx(x + a * 3, y + b * 3); if (Paving[c] != 0 || Wear[c] > 90) return false; }
        foreach (var f in Fields) if (x > f.X0 - 5 && y > f.Y0 - 5 && x < f.X0 + f.NX * 2 + 5 && y < f.Y0 + f.NY * 2 + 5) return false; foreach (var b in BuildingsNear(x, y, 9)) return false; return NearestRoad(new(x, y), out _, out _, 5) == null;
    }

    // ------------------------------------------------------------------ buildings

    Building GenPlace(Town t, BKind k, Tier c = Tier.Plain)
    {
        if (FindLot(t, k, c) is not { } lot) return null; var b = PlaceBuilding(k, lot.x, lot.y, lot.f, t.Id, c); Raise(b); return b;
    }
    /// <summary>The train calls at the stations in the order in which it comes by them.</summary>
    void SortStops() { var l = StopS.Zip(StopB).OrderBy(q => q.First).ToList(); StopS = l.ConvertAll(q => q.First); StopB = l.ConvertAll(q => q.Second); }
    void Raise(Building b)
    {
        StampBuilding(b); b.Condition = R.F(0.65f, 1); b.BuiltDay = -R.I(200, 1500); if (b.Spec.Jobs.Length > 0) MakeBiz(b, NewName(b.Kind, null, T(b.Town), b.Tier), Specs.Public(b.Kind) ? -1 : -2, 0); b.Rent = Specs.RentOf(b.Kind, b.Tier);
    }

    /// <summary>A name nobody in the territory is using yet.</summary>
    string NewName(BKind k, Person o, Town t, Tier c = Tier.Plain) { string n = null; for (var i = 0; i < 12; i++) { n = Namer.Biz(R, k, i < 8 ? o : null, t, c); if (!Buildings.Exists(b => b.Biz != null && b.Biz.Name == n && (b.Town == t?.Id || k is not (BKind.Sheriff or BKind.Church)))) break; } return n; }

    void GenBuildings(Town t)
    {
        BKind[] list = t.Kind switch
        {
            "city" => [BKind.TownHall, BKind.Bank, BKind.Hotel, BKind.Sheriff, BKind.Store, BKind.Saloon, BKind.Church, BKind.Gunsmith, BKind.Doctor, BKind.News, BKind.Tailor, BKind.Barber, BKind.Bakery, BKind.School, BKind.Blacksmith, BKind.Undertaker, BKind.Carpenter, BKind.Livery, BKind.Boarding, BKind.Foundry, BKind.Kiln, BKind.Distillery, BKind.Sawmill, BKind.Mansion],
            "cattle" => [BKind.Saloon, BKind.Store, BKind.Sheriff, BKind.Livery, BKind.Church, BKind.Leather, BKind.Blacksmith, BKind.Bakery, BKind.Barber, BKind.Doctor, BKind.Boarding, BKind.Undertaker, BKind.Carpenter, BKind.School],
            "mining" => [BKind.Saloon, BKind.Store, BKind.Sheriff, BKind.Livery, BKind.Boarding, BKind.Blacksmith, BKind.Bakery, BKind.Church, BKind.Boarding],
            "farming" => [BKind.Store, BKind.Church, BKind.Mill, BKind.Blacksmith, BKind.School, BKind.Livery, BKind.Saloon, BKind.Mill, BKind.Bakery],
            _ => [BKind.Sawmill, BKind.Store, BKind.Saloon, BKind.Livery, BKind.Boarding],
        };
        if (t.Rail)
        {
            var s = Specs.Of(BKind.Station); int x = t.CX - 9 + (t.Role == 0 ? -34 : 26), y = (int)RailRow(t, x + 9) - s.D - 8; var b = PlaceBuilding(BKind.Station, x, y, 2, t.Id); Raise(b); StopB.Add(b.Id); var near = 0f; var bd = float.MaxValue; for (var q = 0f; q < RailLen; q += 1) { var d = Vector2.Distance(RailAt(q).p, b.Front); if (d < bd) { bd = d; near = q; } } StopS.Add(near + 14);
            for (var k = -6; k < s.W + 6; k++) for (var o = 0; o < 6; o++) { int px = x + k, py = y + s.D + o; if (Paving[py * Row + px] == 0 || Paving[py * Row + px] == (byte)Pave.Board) SetPave(px, py, Pave.Board); }
        }
        (BKind k, Tier c)[] more = t.Kind switch
        {
            "city" => [(BKind.Store, Tier.Fine), (BKind.Store, Tier.Poor), (BKind.Saloon, Tier.Poor), (BKind.Bakery, Tier.Poor), (BKind.Tailor, IsCapital(t) ? Tier.Fine : Tier.Poor), (BKind.Boarding, Tier.Poor), (BKind.Tenement, Tier.Plain)],
            "cattle" => [(BKind.Saloon, Tier.Poor), (BKind.Store, Tier.Poor)], "mining" => [(BKind.Saloon, Tier.Poor), (BKind.Boarding, Tier.Poor)], "timber" => [(BKind.Boarding, Tier.Poor)], _ => [],
        };
        // the works first, so that nobody has settled where they belong; then the shops, and beside those the ones for thinner and for fatter purses
        var all = list.Select(k => (k, c: IsCapital(t) && k is BKind.Hotel ? Tier.Fine : Tier.Plain)).Concat(more).ToList(); if (IsCapital(t)) all.Add((BKind.Saloon, Tier.Fine)); if (t.Kind == "mining") all.RemoveAt(all.FindLastIndex(q => q.k == BKind.Boarding && q.c == Tier.Plain)); foreach (var (k, c) in all.OrderBy(q => Loud(q.k) ? 0 : Works(q.k) ? 1 : 2)) GenPlace(t, k, c);
        if (t.Role == 0) for (var i = 0; i < 13; i++) { var n = t.LampX.Count; var p = NextLamp(t); AddLamp(t, p); t.LampS[^1] = LampGas; if (t.LampX.Count == n) break; }
    }

    /// <summary>How much standing timber there is within an easy walk, as a score of about 0 to 6.</summary>
    float Grove(float x, float y) { var n = 0f; foreach (var t in TreesNear(x, y, 45)) if (!t.Stump && t.Kind != 3) n += t.Size; return MathF.Min(6, n * 0.09f); }
    Building GenOut(BKind k, Town t, float r0, float r1, Func<float, float, float> score, int pad = 5, int extraW = 0, int extraH = 0, float apart = 60)
    {
        if (FindOut(k, t, r0, r1, score, pad, extraW, extraH, apart) is not { } at) return null; var o = PlaceBuilding(k, at.x, at.y, at.f, t.Id); Raise(o); return o;
    }

    /// <summary>The best spot of a couple of hundred out in the country round a town, well clear of everybody else's.</summary>
    (int x, int y, int f)? FindOut(BKind k, Town t, float r0, float r1, Func<float, float, float> score, int pad = 5, int extraW = 0, int extraH = 0, float apart = 60, int tries = 260)
    {
        (int x, int y, int f, float sc) best = (0, 0, 0, float.MinValue); LookOut(ref best, k, t, r0, r1, score, pad, extraW, extraH, apart, tries); return best.sc == float.MinValue ? null : (best.x, best.y, best.f);
    }
    /// <summary>The same search, a few spots a tick, so that nobody notices it. What to do with the spot is told afterwards.</summary>
    void SeekOut(BKind k, Town t, float r0, float r1, Func<float, float, float> score, int pad, int extraW, int extraH, float apart, Action<(int x, int y, int f)> found)
    {
        var s = Specs.Of(k); (int x, int y, int f, float sc) best = (0, 0, 0, float.MinValue); for (var i = 0; i < 13; i++) Later("looking for land", () => LookOut(ref best, k, t, r0, r1, score, pad, extraW, extraH, apart, 20));
        Later("filing on land", () => { if (best.sc == float.MinValue) return; int wx = (best.f & 1) == 0 ? s.W : s.D, wy = (best.f & 1) == 0 ? s.D : s.W; if (AreaFree(best.x - pad, best.y - pad, wx + pad * 2 + extraW, wy + pad * 2 + extraH)) found((best.x, best.y, best.f)); });
    }
    void LookOut(ref (int x, int y, int f, float sc) best, BKind k, Town t, float r0, float r1, Func<float, float, float> score, int pad, int extraW, int extraH, float apart, int tries)
    {
        var s = Specs.Of(k);
        for (var i = 0; i < tries; i++)
        {
            var a = R.F(0, MathF.Tau); var r = R.F(r0, r1); int x = (int)(t.CX + MathF.Cos(a) * r), y = (int)(t.CY + MathF.Sin(a) * r); var f = R.I(4); int wx = (f & 1) == 0 ? s.W : s.D, wy = (f & 1) == 0 ? s.D : s.W;
            var close = false; foreach (var b in Buildings) if (Vector2.Distance(b.Center, new(x, y)) < apart && (b.Town != t.Id || Vector2.Distance(b.Center, new(t.CX, t.CY)) > 100)) { close = true; break; } if (close) continue; // the cheapest question first: the rest has to look at the land itself
            if (!AreaFree(x - pad, y - pad, wx + pad * 2 + extraW, wy + pad * 2 + extraH)) continue; if (NearRail(x, y) < 40) continue;
            float lo = 1e9f, hi = -1e9f; for (var j = y; j <= y + wy + extraH; j += 4) for (var q = x; q <= x + wx + extraW; q += 4) { var h = H[j * Row + q]; lo = Math.Min(lo, h); hi = Math.Max(hi, h); }
            var sc = score(x, y) - (hi - lo) * 1.1f - (!Elder && Parted(new(x, y), new(t.CX, t.CY)) ? 9 : 0); /* not across the river if it can be helped */ if (sc > best.sc) best = (x, y, f, sc);
        }
    }

    void GenCountry() { foreach (var c in CountyTowns()) GenCountry(c[0], c[1], c[2], c[3], c[4]); }
    void GenCountry(Town city, Town cattle, Town mine, Town farm, Town wood)
    {
        for (var i = 0; i < 7; i++) { var b = GenOut(BKind.Farm, i < 5 ? farm : city, i < 5 ? 125 : 190, i < 5 ? 330 : 360, (x, y) => ((Soil)Ground[Idx(x, y)] is Soil.Grass ? 3 : 0) + Fertile[CIdx(x, y)] * 3, 4, 42, 30, 74); if (b != null) GenFields(b); }
        for (var i = 0; i < 4; i++) GenOut(BKind.Ranch, cattle, 160, 380, (x, y) => Fertile[CIdx(x, y)] * 5 - (Elder && y < cattle.CY - 250 ? 3 : 0) - (Elder ? 0 : ForestAt(x, y) * 4), 10, 0, 0, 130);
        foreach (var k in new[] { BKind.CoalMine, BKind.CoalMine, BKind.IronMine, BKind.CopperMine, BKind.GoldMine }) GenOut(k, mine, 95, Elder ? 215 : 290, (x, y) => ((Soil)Ground[Idx(x, y)] == Soil.Rock ? 4 : 0) + H[Idx(x, y)] * 0.12f, 4, 0, 0, 44);
        GenOut(BKind.Quarry, Elder || Rocky(city) >= Rocky(mine) * 0.4f ? city : mine, 150, 380, (x, y) => ((Soil)Ground[Idx(x, y)] == Soil.Rock ? 5 : 0) - Vector2.Distance(new(x, y), new(mine.CX, mine.CY)) * 0.004f, 5); GenOut(BKind.ClayPit, city, 150, 290, (x, y) => 5 - RiverDist(x, y) * 0.05f, 4); GenOut(BKind.ClayPit, farm, 140, 320, (x, y) => 5 - RiverDist(x, y) * 0.03f, 4);
        for (var i = 0; i < 3; i++) GenOut(BKind.LumberCamp, wood, 100, 260, (x, y) => ForestAt(x, y) * 6 + Grove(x, y), 11, 0, 0, 80); foreach (var t in new[] { city, mine, cattle }) if (FindOut(BKind.LumberCamp, t, 110, 360, (x, y) => ForestAt(x, y) * 6 + Grove(x, y), 11, 0, 0, 80) is { } at && Grove(at.x, at.y) > 3) Raise(PlaceBuilding(BKind.LumberCamp, at.x, at.y, at.f, t.Id)); GenOut(BKind.Trapper, wood, 150, 300, (x, y) => ForestAt(x, y) * 4, 3); GenOut(BKind.Trapper, cattle, 240, 420, (x, y) => Fertile[CIdx(x, y)] * 3 + (y < cattle.CY ? 2 : 0), 3); foreach (var t in new[] { mine, farm, city }) GenOut(BKind.Trapper, t, 150, 380, (x, y) => ForestAt(x, y) * 5 + Grove(x, y) * 0.4f, 3); foreach (var t in new[] { mine, cattle }) GenOut(BKind.Junk, t, 85, 170, OutOfSight(t), 3);
    }

    /// <summary>How much bare rock there is round a town.</summary>
    float Rocky(Town t) { var n = 0f; for (var i = 0; i < 90; i++) { var a = i * 2.4f; var d = 150 + 230 * MathF.Sqrt((i + 0.5f) / 90); float x = t.CX + MathF.Cos(a) * d, y = t.CY + MathF.Sin(a) * d; if (InMap((int)x, (int)y) && (Soil)Ground[Idx(x, y)] == Soil.Rock) n++; } return n; }

    /// <summary>Out of the sheriff's sight, but not so far that nobody comes.</summary>
    Func<float, float, float> OutOfSight(Town t) => (x, y) => 4 - MathF.Abs(Vector2.Distance(new(x, y), new(t.CX, t.CY)) - 115) * 0.05f + ForestAt(x, y) * 2;

    void GenFields(Building b)
    {
        // two plots beside the house, fenced with a gate on each side
        (int dx, int dy)[] off = [(1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, 1), (1, -1), (-1, -1)]; var made = 0;
        foreach (var (dx, dy) in off)
        {
            if (made >= 2) break; var NX = 18; var NY = 12; retry: int w = NX * 2, h = NY * 2; int x = dx > 0 ? b.X0 + b.WX + 5 : dx < 0 ? b.X0 - 5 - w : b.X0, y = dy > 0 ? b.Y0 + b.WY + 5 : dy < 0 ? b.Y0 - 5 - h : b.Y0; if (!AreaFree(x - 2, y - 2, w + 4, h + 4)) { if (NX == 18) { NX = 12; NY = 18; goto retry; } if (NX == 12) { NX = 13; NY = 9; goto retry; } continue; }
            var f = new Field { Id = Fields.Count, Farm = b.Id, X0 = x, Y0 = y, NX = NX, NY = NY, Growth = new float[NX * NY], Health = new float[NX * NY], State = new byte[NX * NY] }; f.Crop = (Fields.Count % 7) switch { 0 or 2 or 4 => Crop.Wheat, 1 or 5 => Crop.Vegetables, 3 => Crop.Corn, _ => Crop.Cotton }; Fields.Add(f); made++;
            var head = R.F(0.25f, 0.85f); for (var i = 0; i < f.N; i++) { f.Health[i] = 1; if (R.Chance(0.9f)) { f.State[i] = 1; f.Growth[i] = Math.Clamp(head + R.F(-0.1f, 0.1f), 0.05f, 1); } }
            for (var j = y; j < y + h; j++) for (var i = x; i < x + w; i++) Ground[j * Row + i] = (byte)Soil.Tilled; foreach (var t in TreesNear(x + w / 2f, y + h / 2f, 24).ToList()) if (t.X > x - 2 && t.Y > y - 2 && t.X < x + w + 2 && t.Y < y + h + 2) { t.Dead = true; Unblock(t); }
            void Post(int px, int py, int along, int len) { if (Math.Abs(along - len / 2) < 2) return; var c = py * Row + px; if (Paving[c] == 0) Block[c] |= (byte)Blk.Fence; } for (var i = -1; i <= w; i++) { Post(x + i, y - 1, i, w); Post(x + i, y + h, i, w); } for (var j = 0; j < h; j++) { Post(x - 1, y + j, j, h); Post(x + w, y + j, j, h); }
        }
    }

    /// <summary>Two places in every county where a gang could lie low: far from any town, among hills or trees, with a road not too far away to rob.</summary>
    List<(float, float)> Lairs()
    {
        var o = new List<(float, float)>(); foreach (var c in CountyTowns()) for (var k = 0; k < 2; k++)
        {
            var best = Vector2.Zero; var bs = -1e9f; for (var i = 0; i < 400; i++) { var from = c[R.I(5)]; var a = R.F(0, MathF.Tau); var d = R.F(330, 760); float x = from.CX + MathF.Cos(a) * d, y = from.CY + MathF.Sin(a) * d; if (x < 110 || y < 110 || x > S - 110 || y > S - 110) continue; var near = c.Min(t => Vector2.Distance(new(t.CX, t.CY), new(x, y))); if (near < 290 || Chart.Water(x, y) < 40 || NearRail(x, y) < 60) continue; var s = MathF.Min(near, 520) / 260 + Chart.Mount(x, y) * 1.4f + Chart.Wood(x, y) + (o.Count > 0 ? MathF.Min(1.5f, Vector2.Distance(new(o[^1].Item1, o[^1].Item2), new(x, y)) / 500) : 0) + R.F(0, 0.4f); if (s > bs) { bs = s; best = new(x, y); } } if (bs > -1e8f) o.Add((best.X, best.Y));
        }
        return o;
    }

    void GenHideouts()
    {
        foreach (var (hx, hy) in Elder ? [(1300f, 400f), (1290f, 1330f)] : Lairs())
        {
            (int x, int y, float s) best = (0, 0, -1e9f); for (var i = 0; i < 300; i++) { int x = (int)(hx + R.F(-90, 90)), y = (int)(hy + R.F(-90, 90)); if (!AreaFree(x - 8, y - 8, 26, 26)) continue; float lo = 1e9f, hi = -1e9f, around = 0; for (var j = 0; j < 10; j += 3) for (var k = 0; k < 12; k += 3) { var h = H[(y + j) * Row + x + k]; lo = Math.Min(lo, h); hi = Math.Max(hi, h); } for (var a = 0; a < 8; a++) around += HeightAt(x + MathF.Cos(a * 0.785f) * 34, y + MathF.Sin(a * 0.785f) * 34); var s = around / 8 - hi - (hi - lo) * 3; if (s > best.s) best = (x, y, s); }
            if (best.s < -1e8f) continue; var b = PlaceBuilding(BKind.Hideout, best.x, best.y, R.I(4), -1); StampBuilding(b); b.Condition = 0.5f; b.BuiltDay = -900; Gangs.Add(new Gang { Id = Gangs.Count, Hideout = b.Id, Loot = 12000, NextJobDay = 2 + R.I(3), Color = (byte)Gangs.Count });
        }
    }

    // ------------------------------------------------------------------ roads

    void GenRoads()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew(); void Took(string s) { if (Aloud) Console.Write($"[{s} {sw.ElapsedMilliseconds}] "); sw.Restart(); } var tn = new int[Towns.Count]; foreach (var t in Towns) tn[t.Id] = AddNode(t.Name, new(t.CX, t.CY), t.Id); void Main(int a, int b, int wear) { if (AddRoad(tn[a], tn[b]) is { } r) { WearRoad(r, wear, 2); r.Trips = 40; } }
        if (Elder) { Main(0, 1, 225); Main(0, 2, 205); Main(0, 3, 205); Main(0, 4, 185); Main(2, 4, 110); Main(1, 2, 120); Main(1, 3, 100); }
        else
        {
            Apart((c, Main) =>
            {
                for (var k = 1; k < 5; k++) Main(tn[c[0].Id], tn[c[k].Id], true, k == 1 ? 225 : k == 4 ? 185 : 205, 2, 40); float D(Town a, Town b) => Vector2.Distance(new(a.CX, a.CY), new(b.CX, b.CY)); /* and the short ways between the others, where going by the city would be a long way round */ foreach (var (a, b) in (from i in Enumerable.Range(1, 4) from j in Enumerable.Range(i + 1, 4 - i) let q = D(c[i], c[j]) / (D(c[i], c[0]) + D(c[0], c[j])) where q < 0.86f orderby q select (c[i], c[j])).Take(3)) Main(tn[a.Id], tn[b.Id], true, 112, 2, 40);
            });
            foreach (var (a, b, p) in _trunks) { var r = new Road { Id = Roads.Count, A = tn[a], B = tn[b], Trunk = true, PX = p.ConvertAll(q => q.X), PY = p.ConvertAll(q => q.Y), Trips = 40 }; r.Length = SegLen(r, 0, r.N - 1); r.Name = Namer.Road(R, Nodes[r.A], Nodes[r.B], this); Roads.Add(r); }
        }
        Took("main"); BuildBridges(); Took("bridges");
        var far = Buildings.Where(b => b.Town >= 0 && Vector2.Distance(b.Center, new(Towns[b.Town].CX, Towns[b.Town].CY)) >= 92).Select(b => (b, n: AddNode(NameOf(b), b.Front, -1, b.Id))).ToList(); Apart((c, lay) => { foreach (var (b, n) in far) if (Array.Exists(c, t => t.Id == b.Town)) { var small = b.Kind is BKind.Farm or BKind.Trapper; lay(n, tn[b.Town], false, small ? 105 : 165, small ? 1 : 2, 0); } });
        foreach (var g in Gangs) { var b = B(g.Hideout); var n = AddNode("hideout", b.Front, -1, b.Id, g.Id); if (AddRoad(n, tn[Elder ? 1 : Towns.MinBy(t => Vector2.Distance(new(t.CX, t.CY), b.Center)).Id], false) is { } r) WearRoad(r, 46, 1); }
        var cut = far.Where(f => !Roads.Exists(r => r.A == f.n || r.B == f.n)).Select(f => AddRoad(f.n, tn[f.b.Town])).Where(r => r != null).ToList(); if (!Elder && cut.Count > 0) { foreach (var r in cut) WearRoad(r, 105, 1); BuildBridges(); } // whoever does live across the water has a bridge of their own
        Took("lanes"); // here and there something stands in the way, and the road has always gone around it
        var used = new HashSet<string>(); var tries = 0; foreach (var q in Wishes?.Places ?? []) Wish(q, used);
        foreach (var r in Roads.Where(r => Nodes[r.A].Town >= 0 && Nodes[r.B].Town >= 0).ToList())
        {
            for (var k = 0; k < 2 && tries < 60 * Math.Max(1, Counties.Count) && !r.Trunk; k++)
            {
                tries++; var i = (int)(r.N * R.F(k == 0 ? 0.28f : 0.58f, k == 0 ? 0.48f : 0.78f)); var p = r.P(i); if (TownAt(p.X, p.Y) != null || RiverDist(p.X, p.Y) < (Elder ? 32 : 22) || NearRail(p.X, p.Y) < 24 || Landmarks.Exists(m => Vector2.Distance(new(m.X, m.Y), p) < 110)) continue;
                var kind = k == 0 ? 0 : R.I(5); var (name, story, year) = ("", "", 0); for (var q = 0; q < 12; q++) { (name, story, year) = Namer.Landmark(R, kind, Nodes[r.B].Name); if (used.Add(name)) break; } Mark(r, i, p, kind, name, story, year);
            }
        }
        Took("marks"); foreach (var r in Roads) if (R.Chance(Nodes[r.A].Town >= 0 && Nodes[r.B].Town >= 0 ? 0.45f : 0.12f) && Nodes[r.A].Gang < 0) r.Story = Namer.RoadStory(R, r.Name, Nodes[r.A].Name, Nodes[r.B].Name);
        foreach (var r in Roads) if (Nodes[r.A].Town >= 0 && Nodes[r.B].Town >= 0 && (Elder ? r.Id < 5 : r.Trunk || Towns[Nodes[r.A].Town].Role == 0)) PlantSign(r, Towns[Nodes[r.A].Town]);
    }

    /// <summary>Puts up a landmark. A boulder lies in the road, which goes round it; anything else stands beside it. Without a road it stands where it was wanted.</summary>
    void Mark(Road r, int i, Vector2 p, int kind, string name, string story, int year, bool written = false)
    {
        var solid = kind == 0 && r is not { Trunk: true }; var size = kind switch { 0 => R.F(3.2f, 4.6f), 1 => 1.2f, 2 => 2.6f, 3 => 1.4f, _ => 1.9f }; if (!solid && r != null) { var d = r.P(Math.Min(r.N - 1, i + 1)) - r.P(Math.Max(0, i - 1)); d = d.LengthSquared() > 0 ? Vector2.Normalize(d) : Vector2.UnitX; p += new Vector2(-d.Y, d.X) * (size + 4.5f); }
                var m = new Landmark { Id = Landmarks.Count, X = p.X, Y = p.Y, Name = name, Story = story, Kind = (byte)kind, Size = size, Written = written }; Landmarks.Add(m); foreach (var t in TreesNear(p.X, p.Y, MarkShape.Reach(m) + 2.5f).ToList()) { t.Dead = true; Unblock(t); } Plant(m);
                var e = Happen(Ev.Landmark, story, 0.3f, p.X, p.Y, place: -1, town: -1); e.Time = (year - Cal.First) * (double)Cal.DaysPerYear * 1440;
                if (solid && r is { Trunk: false }) { var wear = Wear[Idx(p.X, p.Y)]; for (var j = -14; j <= 14; j++) for (var q = -14; q <= 14; q++) { var c = Idx(p.X + q, p.Y + j); Wear[c] = (byte)(Wear[c] * 0.25f); } // the survey gave the rock a wide berth, so hold a wider ring clear while the road is laid again
                    var ring = new List<long>(); var rr = size + 4.5f; for (var j = -rr; j <= rr; j++) for (var q = -rr; q <= rr; q++) { var c = Idx(p.X + q, p.Y + j); if (j * j + q * q <= rr * rr && (Block[c] & (byte)Blk.Thing) == 0) { Block[c] |= (byte)Blk.Thing; ring.Add(c); } } LayRoad(r, false); foreach (var c in ring) Block[c] &= (byte)~Blk.Thing; WearRoad(r, wear, 2); }
    }
    /// <summary>A landmark somebody planned: by the road that passes nearest, and out in the wild if none does.</summary>
    void Wish(PlacePlan q, HashSet<string> used)
    {
        var at = new Vector2(q.X, q.Y); var kind = Math.Max(0, Array.IndexOf(MarkKinds, q.Kind)); if (q.Name == null || !used.Add(q.Name)) return; bool Fits(Vector2 p) => p.X > 40 && p.Y > 40 && p.X < S - 40 && p.Y < S - 40 && TownAt(p.X, p.Y) == null && RiverDist(p.X, p.Y) > 14 && NearRail(p.X, p.Y) > 24 && !Landmarks.Exists(m => Vector2.Distance(new(m.X, m.Y), p) < 110);
        Road road = null; var ri = 0; var bd = MathF.Max(260, S * 0.024f); foreach (var r in Roads) { if (Nodes[r.A].Town < 0 || Nodes[r.B].Town < 0) continue; Bound(r); if (at.X < r.Lo.X - bd || at.Y < r.Lo.Y - bd || at.X > r.Hi.X + bd || at.Y > r.Hi.Y + bd) continue; for (var i = 6; i < r.N - 6; i += 3) { var d = Vector2.Distance(r.P(i), at); if (d < bd && Fits(r.P(i))) { bd = d; road = r; ri = i; } } }
        if (road != null) { Mark(road, ri, road.P(ri), kind, q.Name, q.Story, q.Year, true); return; }
        for (var k = 0; k < 160; k++) { var a = k * 2.4f; var p = at + new Vector2(MathF.Cos(a), MathF.Sin(a)) * MathF.Sqrt(k) * MathF.Max(12, S * 0.0011f); if (!Fits(p) || Chart != null && Chart.Mount(p.X, p.Y) > 0.6f) continue; Mark(null, 0, p, kind, q.Name, q.Story, q.Year, true); return; }
    }
    public static readonly string[] MarkKinds = ["boulder", "tree", "ruin", "cairn", "wreck"];

    /// <summary>For the tests: say how long each part of the work takes.</summary>
    public static bool Aloud;
    /// <summary>Lays the roads of every county at the same time, each on a core of its own. They are entered in the books in order afterwards, so the same seed always gives the same roads.</summary>
    void Apart(Action<Town[], Action<int, int, bool, int, int, int>> work)
    {
        var l = CountyTowns().ToArray(); var made = new List<Road>[l.Length]; Parallel.For(0, l.Length, i => { var mine = made[i] = new(); work(l[i], (a, b, wet, worn, half, trips) => { var r = new Road { A = a, B = b, Trips = trips }; if (!LayRoad(r, wet)) return; mine.Add(r); WearRoad(r, worn, half); }); }); Adopt();
        foreach (var m in made) foreach (var r in m) { r.Id = Roads.Count; r.Name = Namer.Road(R, Nodes[r.A], Nodes[r.B], this); Roads.Add(r); } _legs = null;
    }

    void WearRoad(Road r, int v, int half, int from = 0, int to = int.MaxValue)
    {
        for (var i = from; i < Math.Min(to, r.N - 1); i++)
        {
            var a = r.P(i); var d = r.P(i + 1) - a; var l = d.Length(); if (l < 0.01f) continue; d /= l; var n = new Vector2(-d.Y, d.X); for (var t = 0f; t < l; t += 0.6f) for (var o = -half - 1f; o <= half + 1f; o += 0.5f)
            {
                var q = a + d * t + n * o; var c = Idx(q.X, q.Y); if (Paving[c] != 0 || (Block[c] & (byte)(Blk.Water | Blk.Thing)) != 0) continue; var w = v * (1 - Mx.Smooth(half * 0.6f, half + 1.2f, MathF.Abs(o))) * (0.8f + 0.4f * Mx.Noise(q.X / 3.1f, q.Y / 3.1f, 91)); Wear[c] = (byte)Math.Clamp(Math.Max(Wear[c], w), 0, 255);
            }
        }
    }

    // ------------------------------------------------------------------ people

    int _tycoon = 1;
    void GenFolk(Town t)
    {
        var families = new List<Person>(); Person tycoon = null;
        void Family(Person p, float marry)
        {
            families.Add(p); if (p.Age(Day) < 21 || !R.Chance(marry)) return; var s = MakePerson(t.Id, Math.Max(19, p.Age(Day) + R.I(-6, 5)), !p.Female, R.Chance(0.5f) ? Trade.Laborer : p.Calling, 0.3f, p.Last); s.Nick = null; p.Spouse = s.Id; s.Spouse = p.Id; foreach (var (a, b) in new[] { (p, s), (s, p) }) { var r = a.With(b.Id); r.Like = R.F(0.4f, 1); r.Love = R.F(0.4f, 1); r.Trust = 0.8f; r.Met = 50; }
            var kids = Math.Min(4, R.I(0, 2 + (t.Kind is "farming" or "city" ? 3 : 1))); var m = p.Female ? p : s; var f = p.Female ? s : p; for (var i = 0; i < kids; i++) { var age = R.I(0, Math.Min(16, m.Age(Day) - 18) + 1); var k = MakePerson(t.Id, age, R.Chance(0.5f), Trade.None, 0, p.Last); k.Money = 0; k.Mother = m.Id; k.Father = f.Id; k.Skin = R.Chance(0.5f) ? m.Skin : f.Skin; k.Nick = null; m.Kids.Add(k.Id); f.Kids.Add(k.Id); foreach (var q in new[] { m, f }) { k.With(q.Id).Like = 0.8f; q.With(k.Id).Like = 0.9f; q.With(k.Id).Love = 0.6f; } }
        }
        if (t.Role == 0) { tycoon = MakePerson(t.Id, 54, false, Trade.Banker, 0.8f); tycoon.Greed = 0.9f; tycoon.Honest = 0.35f; tycoon.Ambition = 0.9f; tycoon.Money = 620000; tycoon.Hat = 2; tycoon.Coat = 2; tycoon.Beard = 2; tycoon.Backstory = "Bought the iron works for a song in the panic of '93 and has been buying ever since."; _tycoon = tycoon.Id; Family(tycoon, 1); }
        foreach (var b in Buildings.ToList())
        {
            if (b.Town != t.Id || b.Biz == null) continue; var z = b.Biz; var first = true;
            foreach (var s in z.Slots)
            {
                if (!first && R.Chance(0.10f)) continue; // a few places are always short a hand
                var fem = s.Trade switch { Trade.Teacher or Trade.Entertainer => R.Chance(0.75f), Trade.Hotelier or Trade.Baker or Trade.Tailor or Trade.Shopkeeper => R.Chance(0.45f), Trade.Lawman or Trade.Miner or Trade.Lumberjack => R.Chance(0.05f), _ => R.Chance(0.14f) };
                var p = MakePerson(t.Id, first ? R.I(30, 60) : R.I(18, 48), fem, s.Trade, Math.Max(s.MinSkill, 0) + R.F(0.12f, 0.45f)); s.Worker = p.Id; p.Job = b.Id; p.MovedInDay = -R.I(10, 900); p.Backstory = R.Chance(0.5f) ? Namer.Backstory(R, p, t) : null; if (s.Trade == Trade.Mayor) { t.Mayor = p.Id; p.Money += 20000; p.Social = 0.8f; } if (s.Trade == Trade.Lawman) p.Brave = Math.Max(p.Brave, 0.6f); if (b.Kind == BKind.Junk) { p.Honest = R.F(0.04f, 0.2f); p.Greed = R.F(0.6f, 0.95f); }
                var owned = z.Owner != -1 && b.Kind != BKind.Station; if (first && owned) { if (tycoon != null && b.Kind is BKind.Foundry or BKind.Bank or BKind.Kiln or BKind.Power or BKind.Hotel) { z.Owner = tycoon.Id; b.Owner = tycoon.Id; } else if (Specs.IsMine(b.Kind) && b.Kind != BKind.ClayPit) { z.Owner = b.Kind is BKind.CoalMine && People.Count > 5 && Buildings.FindIndex(q => q.Kind == BKind.CoalMine && T(q.Town)?.County == t.County) == b.Id ? _tycoon : -2; } else { z.Owner = p.Id; b.Owner = p.Id; p.Money += 6000 + R.I(16000); Rename(b, p); } }
                Family(p, b.Kind is BKind.LumberCamp or BKind.Ranch or BKind.Trapper || Specs.IsMine(b.Kind) ? 0.22f : first ? 0.8f : 0.45f); first = false;
            }
        }
        for (var i = 0; i < (t.Role == 0 ? 7 : 3); i++) { var p = MakePerson(t.Id, R.I(17, 60), R.Chance(0.3f), R.Pick(new[] { Trade.Laborer, Trade.Miner, Trade.Rancher, Trade.Carpenter, Trade.Hunter, Trade.Teamster }), R.F(0.1f, 0.5f)); p.DaysJobless = R.I(8); Family(p, 0.2f); }
        // roofs: on the job if there is a bunk, then a house, put up long ago, then the boarding house
        foreach (var p in families.OrderBy(p => -p.Money))
        {
            var fam = this.Family(p).Count; Building h = null; if (p == tycoon) { h = Buildings.Find(b => b.Town == t.Id && b.Kind == BKind.Mansion); if (h != null) h.Owner = p.Id; }
            if (h == null && B(p.Job) is { } far && !Specs.IsHome(far.Kind) && Vector2.Distance(far.Center, new(t.CX, t.CY)) > 105) h = Bunk(far, p, fam);
            if (h == null && B(p.Job) is { } j && Specs.IsHome(j.Kind) && j.Kind != BKind.Boarding && j.Folk.Count + fam <= j.Spec.Beds) h = j; if (h == null && fam == 1 && R.Chance(0.6f)) h = Buildings.Find(b => b.Town == t.Id && b.Kind == BKind.Boarding && b.Folk.Count < b.Spec.Beds && CanWalk(b, B(p.Job)));
            if (h == null && fam == 1) h = Buildings.Find(b => b.Town == t.Id && Specs.IsHome(b.Kind) && b.Biz == null && b.Kind != BKind.Mansion && b.Folk.Count is > 0 and < 3 && b.Folk.Count < b.Spec.Beds && b.Owner < 0 && CanWalk(b, B(p.Job)));
            if (h == null) { var k = HomeOf(t, p.Money, fam, t.Kind is "timber" or "mining", p.Id); if (Specs.Standing(k) < 2 && Buildings.Find(b => b.Town == t.Id && b.Kind == BKind.Tenement && b.Folk.Count + fam <= b.Spec.Beds) is { } rooms && R.Chance(0.6f)) h = rooms; else h = GenPlace(t, k); if (h != null && B(p.Job) is { } wk && !CanWalk(h, wk) && Bunk(wk, p, fam) is { } nearer) h = nearer; if (h is { Kind: not BKind.Tenement } && (p.Money > 3000 || R.Chance(0.4f))) { h.Owner = p.Id; h.Rent = 0; } }
            h ??= Buildings.Find(b => b.Town == t.Id && Specs.IsHome(b.Kind) && b.Folk.Count + fam <= b.Spec.Beds + 2 && CanWalk(b, B(p.Job))); if (h != null) MoveIn(p, h);
        }
        // acquaintances
        var all = People.FindAll(p => p.Town == t.Id && p.Adult(Day) && !p.IsPlayer); foreach (var p in all) { for (var i = 0; i < 7; i++) { var q = R.Pick(all); if (q != p && !p.Rels.ContainsKey(q.Id)) { var l = Suits(p, q) + R.Gauss() * 0.25f; Know(p, q, l, Math.Max(0, l) * 0.5f); } } Arm(p); }
        foreach (var p in People) if (p.Town == t.Id && !p.IsPlayer && B(p.Home) is { } hm) { var sp = PickSpot(hm, Spot.Stand, -1, p); var q = hm.ToWorld(sp.U + R.F(-0.3f, 0.3f), sp.V); p.In = hm.Id; p.Level = sp.Level; p.X = p.LastX = q.X; p.Y = p.LastY = q.Y; p.NextThink = Time + R.F(0, 12); p.NextChat = Time + R.F(0, 60); } else if (p.Town == t.Id && !p.IsPlayer) { int x = t.CX + R.I(-20, 20), y = t.CY + R.I(-8, 8); NearestOpen(ref x, ref y, 6); p.X = p.LastX = x + 0.5f; p.Y = p.LastY = y + 0.5f; }
        if (tycoon != null) { var h = B(tycoon.Home); var c = AddCar(tycoon, h != null ? h.Front + (h.ToWorld(4, 0) - h.ToWorld(0, 0)) : new(t.CX, t.CY)); if (h != null) c.Dir = h.DirOf(1, 0); }
    }
    /// <summary>Hands at an outlying mine or pit live beside it in a huddle of cabins.</summary>
    Building Bunk(Building job, Person p, int fam)
    {
        foreach (var b in Buildings) if (b.Town == job.Town && Specs.IsHome(b.Kind) && b.Biz == null && Vector2.Distance(b.Center, job.Center) < 60 && b.Folk.Count + fam <= b.Spec.Beds) return b; var k = fam > 4 ? BKind.TallHouse : fam > 3 ? BKind.House : BKind.Cabin; var s = Specs.Of(k);
        for (var i = 0; i < 200; i++) { var a = R.F(0, MathF.Tau); var r = R.F(13, 22 + i * 0.13f); int x = (int)(job.Center.X + MathF.Cos(a) * r), y = (int)(job.Center.Y + MathF.Sin(a) * r); var f = R.I(4); if (!AreaFree(x - 2, y - 2, 14, 14) || Cost(Idx(job.Front.X, job.Front.Y), false) < 0) continue; var smoky = false; foreach (var q in BuildingsNear(x + 5, y + 5, 32)) if (!q.Ruined && Gap(x, y, 9, 9, q) < Apart(k, q.Kind)) { smoky = true; break; } if (smoky) continue; var n = NearestRoad(new(x + 4, y + 4), out var d, out _); if (d < 8) continue; var b = PlaceBuilding(k, x, y, f, job.Town); if (b.Contains(job.Front.X, job.Front.Y, 3) || job.Contains(b.DoorOut.X, b.DoorOut.Y, 1)) { _bgrid[CIdx(b.X0, b.Y0)].Remove(b.Id); _bgrid.Forget(b.Id); Buildings.RemoveAt(Buildings.Count - 1); continue; } Raise(b); return b; }
        return null;
    }
    void Rename(Building b, Person p) { b.Biz.Name = NewName(b.Kind, p, T(b.Town), b.Tier); b.Sign = b.Biz.Name; foreach (var n in Nodes) if (n.Building == b.Id) n.Name = b.Biz.Name; }
    void Arm(Person p)
    {
        var law = p.Calling == Trade.Lawman; var want = law || p.Calling is Trade.Hunter or Trade.Rancher or Trade.Outlaw || !p.Female && R.Chance(0.28f) || R.Chance(0.06f); if (!want) return; p.Weapon = p.Calling is Trade.Hunter ? G.Rifle : p.Calling == Trade.Rancher ? R.Chance(0.5f) ? G.Rifle : G.Revolver : p.Calling == Trade.Farmer ? G.Shotgun : law && R.Chance(0.3f) ? G.Rifle : G.Revolver; p.Weapon = p.Calling switch { Trade.Hunter when p.Id % 4 == 0 => G.Sharps, Trade.Outlaw when p.Id % 4 == 0 => G.Quick, Trade.Outlaw when p.Id % 7 == 0 => G.Pump, Trade.Hunter when p.Id % 4 == 1 => G.Bolt, Trade.Hunter when p.Id % 4 == 2 && p.Id % 3 == 0 => G.Trap, Trade.Outlaw when p.Id % 5 == 1 => G.Sawn, Trade.Outlaw when p.Id % 5 == 2 => G.Long, Trade.Farmer when p.Id % 3 == 0 => G.Trap, _ when p.Weapon == G.Rifle && p.Calling == Trade.Rancher && p.Id % 2 == 0 => G.Carbine, _ when law && p.Weapon == G.Revolver && p.Id % 3 == 0 => G.Long,
            _ when p.Weapon == G.Revolver && !law && p.Calling != Trade.Outlaw && (p.Female || p.Id % 6 == 0) => p.Id % 4 == 1 ? G.Snub : G.Derringer, _ when p.Weapon == G.Revolver && p.Calling is Trade.Banker or Trade.Mayor or Trade.Doctor or Trade.Engineer => G.Auto, _ => p.Weapon }; p.Inv[(int)p.Weapon] = 1; p.Inv[(int)Armoury.Feed(p.Weapon)] = law || p.Calling is Trade.Hunter or Trade.Outlaw ? 40 : 14; if (law || p.Calling is Trade.Hunter or Trade.Outlaw) p.Skill[(int)Trade.Outlaw] = R.F(0.45f, 0.9f);
        if (law || p.Calling is Trade.Rancher or Trade.Outlaw || p.Money > 9000 || R.Chance(0.15f)) GiveHorse(p);
    }
    void GiveHorse(Person p) { var b = B(p.Job) ?? B(p.Home); var along = R.F(-5, 5); var off = R.F(-1.5f, 1.5f); var f = b?.ToWorld(b.DoorU + along, -Shell.PorchDepth(b.Kind) - 2.4f + off) ?? (p.X < 1 && T(p.Town) is { } t ? new(t.CX, t.CY) : p.Pos) + new Vector2(along, off); int x = (int)f.X, y = (int)f.Y; NearestOpen(ref x, ref y, 6); var a = AddAnimal(Species.Horse, x + 0.5f, y + 0.5f, R.I(60, 240), -1, p.Id); a.Mood = Mood.Tethered; a.Saddled = true; a.Dir = b?.DirOf(0, 1) ?? 0; p.Horse = a.Id; }

    void GenGangs()
    {
        foreach (var g in Gangs)
        {
            var hd = B(g.Hideout); for (var i = 0; i < 8; i++)
            {
                var p = MakePerson(-1, R.I(20, i == 0 ? 50 : 42), R.Chance(0.2f), Trade.Outlaw, R.F(0.4f, 0.8f)); p.Gang = g.Id; p.Home = hd.Id; hd.Folk.Add(p.Id); p.Honest = R.F(0.04f, 0.3f); p.Brave = R.F(0.55f, 0.95f); p.Kind = R.F(0.05f, 0.5f); p.Nick ??= Namer.Nick(R, p); p.Money = 400 + R.I(1500); p.Bounty = i == 0 ? 18000 : R.Chance(0.5f) ? 2500 + R.I(6000) : 0; Arm(p);
                if (i == 0) { g.Leader = p.Id; p.Skill[(int)Trade.Outlaw] = 0.92f; p.Ambition = 0.95f; g.Name = Namer.GangName(R, p); if (Gangs[0] != g && Gangs[0].Name == g.Name) g.Name = $"the {p.Last} Gang"; g.Story = $"{p.Full} pulled them together after a bank in another state. They have not been quiet since."; p.Backstory = g.Story; } var q = hd.Front + new Vector2(R.F(-6, 6), R.F(-4, 4)); int x = (int)q.X, y = (int)q.Y; NearestOpen(ref x, ref y, 8); p.X = p.LastX = x + 0.5f; p.Y = p.LastY = y + 0.5f;
            }
            foreach (var p in People) if (p.Gang == g.Id) foreach (var q in People) if (q != p && q.Gang == g.Id) p.With(q.Id).Like = R.F(0.1f, 0.7f);
            hd.Stock[(int)G.Bread] = 24; hd.Stock[(int)G.Canned] = 40; hd.Stock[(int)G.Meat] = 20; hd.Stock[(int)G.Whiskey] = 14; hd.Stock[(int)G.NineRev] = 90; hd.Stock[(int)G.Ammo] = 40; hd.Stock[(int)G.Shells] = 30; hd.Stock[(int)G.Revolver] = 2; hd.Stock[(int)G.Dynamite] = 3;
        }
    }

    void GenGraves()
    {
        foreach (var t in Towns) for (var i = 0; i < (t.Role == 0 ? 11 : 6); i++)
        {
            var kin = People.FindAll(p => p.Town == t.Id && p.Mother < 0 && p.Adult(Day) && !p.IsPlayer); var c = R.Chance(0.6f) && kin.Count > 0 ? R.Pick(kin) : null; var died = -R.I(20, 1400); var d = MakePerson(t.Id, 0, R.Chance(0.5f), R.Pick(new[] { Trade.Laborer, Trade.Farmer, Trade.Miner, Trade.Rancher, Trade.Teacher }), 0.4f, c?.Last);
            d.Dead = true; d.Money = 0; d.DiedDay = died; d.BornDay = died - R.I(c != null ? 50 : 3, 78) * Cal.DaysPerYear - R.I(60); if (c != null) { if (d.Female) c.Mother = d.Id; else c.Father = d.Id; d.Kids.Add(c.Id); } d.Cause = R.Pick(new[] { "died of fever", "was shot dead", "died of old age", "froze to death", "was struck by the train", "died peacefully of old age" }); d.Home = -1; d.Job = -1; d.X = t.CemX; d.Y = t.CemY; PlaceGrave(d, t);
        }
    }

    // ------------------------------------------------------------------ goods, beasts, memory

    void GenStocks()
    {
        foreach (var t in Towns) t.Pop = People.Count(p => p.Alive && p.Town == t.Id);
        foreach (var b in Buildings)
        {
            if (b.Biz is { } z)
            {
                z.Till = b.Kind switch { BKind.Bank => 260000, BKind.Station => 70000, BKind.Foundry => 70000, _ when z.Owner == -1 => 0, _ => 9000 + z.Slots.Sum(s => s.Wage) * 9 }; SetWants(b);
                for (var i = 0; i < Goods.N; i++) { var g = (G)i; if (g == G.Automobile) continue; var n = z.Want[i] * R.F(0.6f, 1f); if (Produces(b, g)) n = Math.Max(n, BaseTarget(g) * R.F(0.4f, 0.8f)); b.Stock[i] += (int)n; if (b.Stock[i] > 0) z.Cost[i] = Goods.All[i].Price * (Produces(b, g) ? 0.7f : 1f); }
                if (b.Kind == BKind.Farm) { b.Stock[(int)G.Wheat] += 420; b.Stock[(int)G.Corn] += 160; b.Stock[(int)G.Vegetables] += 60; } if (b.Kind == BKind.Mill) b.Stock[(int)G.Flour] += 160;
            }
            if (Specs.IsHome(b.Kind) && b.Folk.Count > 0 && b.Kind != BKind.Hideout) { b.Stock[(int)G.Bread] += b.Folk.Count * 3; b.Stock[(int)G.Vegetables] += b.Folk.Count * 2; b.Stock[(int)G.Canned] += b.Folk.Count; b.Stock[(int)G.Coal] += 5; b.Stock[(int)G.Kerosene] += 2; b.Stock[(int)G.Matches] += 1; b.Stock[(int)G.Furniture] += Math.Min(4, b.Folk.Count); }
            if (b.Kind == BKind.Livery) { var n = T(b.Town)?.Role switch { 0 => 4, 4 => 2, _ => 3 }; for (var i = 0; i < n; i++) { var q = b.Front + (b.ToWorld(i * 3.6f, 0) - b.ToWorld(1.5f * 3.6f, 0)); int x = (int)q.X, y = (int)q.Y; NearestOpen(ref x, ref y, 6); Vehicles.Add(new Vehicle { Id = Vehicles.Count, Kind = VehicleKind.Wagon, Biz = b.Id, X = x + 0.5f, Y = y + 0.5f, LastX = x + 0.5f, LastY = y + 0.5f, Dir = b.DirOf(0, -1) }); } for (var i = 0; i < 3; i++) { var q = b.ToWorld(b.W + 2.5f, 3 + i * 2.6f); int x = (int)q.X, y = (int)q.Y; NearestOpen(ref x, ref y, 8); var a = AddAnimal(Species.Horse, x + 0.5f, y + 0.5f, R.I(50, 200), -1, -1, b.Id); a.Mood = Mood.Tethered; a.Dir = b.DirOf(1, 0); } }
        }
    }

    /// <summary>What lives wild on a piece of country that nobody has looked at before. It was always there.</summary>
    void Wildlife(Patch p)
    {
        var r = new Rng((int)(Mx.Hash(p.X, p.Y, Seed + 881) & 0x7FFFFFFF)); float x = p.X * 64 + r.F(12, 52), y = p.Y * 64 + r.F(12, 52); if (x < 60 || y < 60 || x > S - 60 || y > S - 60 || Cost(Idx(x, y), false) < 0) return; foreach (var q in Pads) if (Vector2.Distance(new(q.X, q.Y), new(x, y)) < 190) return;
        float f = Chart.Wood(x, y), d = Chart.Waste(x, y), m = Chart.Mount(x, y), warm = p.Warm, good = Fertile[CIdx(x, y)]; (Species k, int n, float odds)[] l = [(Species.Deer, 5, 0.012f + f * 0.045f - d * 0.02f), (Species.Rabbit, 4, good * 0.028f), (Species.Bison, 11, f < 0.2f && d < 0.2f && m < 0.1f && warm < 3 ? 0.007f : 0), (Species.Wolf, 4, (f * 0.5f + m * 0.5f) * (warm < 1 ? 0.012f : 0.003f)), (Species.Coyote, 2, d * 0.04f + 0.002f), (Species.Horse, 7, f < 0.2f && m < 0.1f ? 0.003f : 0)];
        foreach (var (k, n, odds) in l) { if (!r.Chance(odds)) continue; var id = NewHerd(); for (var i = 0; i < n; i++) AddAnimal(k, Math.Clamp(x + r.F(-9, 9), 5, S - 5), Math.Clamp(y + r.F(-9, 9), 5, S - 5), r.I(6, 70), id); break; }
    }

    void GenAnimals()
    {
        foreach (var b in Buildings) { if (b.Kind == BKind.Ranch) { var h = NewHerd(); for (var i = 0; i < 52; i++) { var q = b.Front + new Vector2(R.F(-46, 46), R.F(-46, 46)); if (Cost(Idx(q.X, q.Y), false) < 0) continue; AddAnimal(Species.Cow, q.X, q.Y, R.I(4, 110), h, -1, b.Id); } } if (b.Kind == BKind.Farm) for (var i = 0; i < 6; i++) AddAnimal(Species.Chicken, b.Front.X + R.F(-4, 4), b.Front.Y + R.F(-4, 4), R.I(5, 30), -1, -1, b.Id); }
        void Herds(Species k, int herds, int size, Func<float, float, bool> ok) { for (var h = 0; h < herds; h++) for (var t = 0; t < 80; t++) { float x = R.F(60, S - 60), y = R.F(60, S - 60); if (TownAt(x, y) != null || Cost(Idx(x, y), false) < 0 || !ok(x, y)) continue; var id = NewHerd(); for (var i = 0; i < size; i++) AddAnimal(k, x + R.F(-9, 9), y + R.F(-9, 9), R.I(6, 70), id); break; } }
        if (!Elder) { foreach (var q in Patches.ToArray()) Wildlife(q); _wild = true; } else { Herds(Species.Deer, 13, 5, (x, y) => ForestAt(x, y) > 0.25f || y < 650); Herds(Species.Rabbit, 12, 4, (x, y) => Fertile[CIdx(x, y)] > 0.4f); Herds(Species.Bison, 2, 11, (x, y) => x > 950 && Fertile[CIdx(x, y)] > 0.45f); Herds(Species.Wolf, 2, 4, (x, y) => y < 620); Herds(Species.Coyote, 4, 2, (x, y) => DesertAt(x, y) > 0.3f); Herds(Species.Horse, 1, 7, (x, y) => Fertile[CIdx(x, y)] > 0.6f && x > 950); }
        foreach (var p in People.ToList()) if (p.Alive && p.Adult(Day) && p.Home >= 0 && p.Gang < 0 && R.Chance(0.06f)) { var f = B(p.Home).Front; AddAnimal(Species.Dog, f.X, f.Y, R.I(20, 120), -1, p.Id).Name = R.Pick(new[] { "Duke", "Biscuit", "Sam", "Lady", "Tramp", "Scout", "Button", "General" }); }
    }

    void GenHistory()
    {
        foreach (var t in Towns) { var e = Happen(Ev.Founding, t.Story, 0.3f, t.CX, t.CY, town: t.Id); e.Time = (t.FoundedYear - Cal.First) * (double)Cal.DaysPerYear * 1440; }
        Happen(Ev.Gang, $"{Gangs[0].Name} held up a stage last month. Nobody has been caught.", 0.5f, B(Gangs[0].Hideout).Center.X, B(Gangs[0].Hideout).Center.Y, Gangs[0].Leader, town: 1).Time = -8 * 1440; Happen(Ev.History, "The papers say the men in Chicago mean to strike for a day of eight hours. Old-timers argue about what anybody would do with the rest of it.", 0.25f, S / 2f, S / 2f, town: -1).Time = -2 * 1440;
        foreach (var p in People) if (p.Alive && !p.IsPlayer) for (var i = 0; i < 4; i++) { var e = R.Pick(Events); if (!p.Knows.Contains(e.Id) && (e.Town == p.Town || e.Town < 0)) p.Knows.Add(e.Id); }
        foreach (var t in Towns) if (Find(t.Id, BKind.News) is { } n) { var l = Roads.Find(r => r.Story != null); t.Papers.Add(new Paper { Day = -1, Title = n.Biz.Name, Heads = { "RAILROAD BRINGS STRANGERS", "OUTLAW NEWS", "Notices" }, Bodies = { $"Every train sets down new faces in {t.Name}. The Council asks citizens to be civil and to count their spoons.", Events.Find(e => e.Kind == Ev.Gang).Text, "Hands wanted at the Brick Works, the mines and the farms. Dr. Pettibone's Nerve Tonic cures gout, melancholy and baldness." }, Ev = { Events.Find(e => e.Kind == Ev.Gang).Id } }); }
        Sky.Pressure = R.F(0.45f, 0.7f); Sky.Temp = 11;
    }
}
