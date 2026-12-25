using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>The state of the sky. Rain falls in patches that drift with the wind, so one farm can be soaked while the next stays dry.</summary>
public sealed class Sky
{
    public float Pressure = 0.6f, Humid = 0.4f, Temp = 14, WindX = 1.2f, WindY = 0.4f, Cloud = 0.3f, Rain, Fog, Dust, Storm;
    public float DriftX, DriftY, Trend, High = 14, Low = 5, HighT = 14, LowT = 5; public int DryDays, WetDays; public bool Snowing;
    /// <summary>How full the rivers run, 0 to 1, whether that has been in the news, and until when it hails.</summary>
    public float River; public bool InFlood; public double HailUntil = -1;
    public float Wind => MathF.Sqrt(WindX * WindX + WindY * WindY);
    public string Describe() => Describe(Snowing, Temp);
    /// <summary>The same weather looks different where it is colder.</summary>
    public string Describe(bool snow, float temp)
    {
        if (Storm > 0.5f) return snow ? "Blizzard" : "Thunderstorm"; if (Dust > 0.35f) return "Dust storm"; if (Rain > 0.45f) return snow ? "Heavy snow" : "Heavy rain"; if (Rain > 0.08f) return snow ? "Snow" : "Rain";
        if (Fog > 0.4f) return "Fog"; if (Cloud > 0.75f) return "Overcast"; if (Cloud > 0.4f) return "Cloudy"; if (temp > 33) return "Scorching"; if (Wind > 5) return "Windy"; return "Clear";
    }
}

public sealed partial class World
{
    public static int FahrenheitOf(float c) => (int)MathF.Round(c * 1.8f + 32);

    /// <summary>Local rain strength: the overall rate shaped by a drifting cloud field.</summary>
    public float RainAt(float x, float y)
    {
        if (Sky.Rain <= 0.01f) return 0;
        var n = Mx.Noise((x - Sky.DriftX) / 520f, (y - Sky.DriftY) / 520f, 77) * 0.5f + 0.5f;
        return Mx.Sat(Sky.Rain * 1.5f * Mx.Smooth(0.28f, 0.62f, n + Sky.Rain * 0.25f));
    }

    void TickWeather()
    {
        var s = Sky; s.DriftX += s.WindX * Dt * 1.5f; s.DriftY += s.WindY * Dt * 1.5f;
        var sum = Cal.Summer(Time); var h = Hour;
        var target = Mx.Lerp(-3, 27, sum) - 7 * (1 - Mx.Smooth(0.02f, 0.30f, sum)) + MathF.Sin((h - 9) / 24f * MathF.Tau) * Mx.Lerp(5, 8, sum) - s.Cloud * 3 * sum - s.Rain * 5 + (s.Pressure - 0.5f) * 6 + s.Trend * Mx.Lerp(8, 5, sum) + Bite();
        s.Temp += (target - s.Temp) * 0.004f; s.Snowing = s.Temp < 1; s.HighT = Math.Max(s.HighT, s.Temp); s.LowT = Math.Min(s.LowT, s.Temp);
        if (s.Storm > 0.5f && !s.Snowing && R.Chance(0.0035f) || s.DryDays > 5 && s.Temp > 24 && s.Cloud > 0.4f && R.Chance(0.00006f)) Lightning(); /* now and then the thunder comes without the rain */
    }

    /// <summary>For the tests: the weather alone, a coarser step at a time. Says of each day whether it was wet, and how much water is in the ground or lies on it as snow.</summary>
    public IEnumerable<(bool wet, float moist)> RainForTest(int days)
    {
        for (var d = 0; d < days; d++) { var wet = false; for (var h = 0; h < 24; h++) { for (var i = 0; i < 600; i++) { Time += Dt; TickWeather(); } HourWeather(); HourGround(0, int.MaxValue); wet |= Sky.Rain > 0.08f; } yield return (wet, Mean(d => d.Moist + d.Snow)); }
    }

    /// <summary>For the tests: the weather alone, hour by hour.</summary>
    public IEnumerable<int> HoursForTest(int hours) { for (var h = 0; h < hours; h++) { for (var i = 0; i < 600; i++) { Time += Dt; TickWeather(); } HourWeather(); HourGround(0, int.MaxValue); yield return h; } }

    /// <summary>For the tests: runs only the weather for some days and says how cold and warm each month was.</summary>
    public IEnumerable<(int month, float low, float high, float snow)> SkyForTest(int days)
    {
        var m = Cal.Month(Day); float lo = 99, hi = -99, sn = 0; for (var d = 0; d < days; d++) { for (var h = 0; h < 24; h++) { for (var i = 0; i < 600; i++) { Time += Dt; TickWeather(); } HourWeather(); HourGround(0, int.MaxValue); lo = Math.Min(lo, Sky.Temp); hi = Math.Max(hi, Sky.Temp); sn = Math.Max(sn, Mean(d => d.Snow)); } if (Cal.Month(Day) != m) { yield return (m, lo, hi, sn); m = Cal.Month(Day); (lo, hi, sn) = (99, -99, 0); } }
    }

    void Lightning()
    {
        float x = R.F(20, S - 20), y = R.F(20, S - 20); if (Anybody() is { Alive: true } p && R.Chance(0.4f)) { x = p.X + R.F(-120, 120); y = p.Y + R.F(-120, 120); }
        if (!InMap((int)x, (int)y)) return; Emit(Fxk.Thunder, x, y);
        Tree hit = null; foreach (var t in TreesNear(x, y, 14)) if (!t.Stump && (hit == null || t.Size > hit.Size)) hit = t;
        if (hit != null && R.Chance(0.5f)) { if (!Torch(hit, -1)) hit.Burnt = true; Emit(Fxk.TreeFall, hit.X, hit.Y); } else Ignite(x, y, -1);
        foreach (var a in AnimalsNear(x, y, 45)) if (a.Mood is Mood.Graze or Mood.Roam or Mood.Rest) Startle(a, x, y);
    }

    void HourWeather()
    {
        var s = Sky;
        // weather systems: pressure wanders, humidity follows it and the season
        s.Trend = Mx.Lerp(s.Trend, R.F(-1, 1), 0.06f);
        var thirst = Mx.Smooth(5, 13, s.DryDays); // a year is short here, so a drought may cost a harvest, but it breaks before it empties the country
        s.Pressure = Mx.Sat(s.Pressure + (0.58f - thirst * 0.17f - s.Pressure) * 0.03f + R.Gauss() * 0.055f + s.Trend * 0.006f);
        var month = Cal.Month(Day); var wet = month switch { 3 or 4 => 0.56f, 5 => 0.50f, 6 or 7 => 0.43f, 8 => 0.44f, 9 or 10 => 0.47f, _ => 0.46f } + thirst * 0.10f + (month is 10 or 11 or 0 or 1 or 2 ? (Winter - 0.35f) * 0.09f : 0);
        s.Humid = Mx.Sat(s.Humid + (wet + (0.5f - s.Pressure) * 0.9f - s.Humid) * 0.12f + R.Gauss() * 0.03f);
        var cloud = Mx.Sat((s.Humid - 0.28f) * 1.7f + (0.5f - s.Pressure) * 1.2f); s.Cloud = Mx.Lerp(s.Cloud, cloud, 0.35f);
        var rain = Time > 1800 && s.Cloud > 0.62f && s.Pressure < 0.52f ? Mx.Sat((s.Cloud - 0.6f) * 2.2f + (0.45f - s.Pressure) * 1.6f) : 0; s.Rain = Mx.Lerp(s.Rain, rain, 0.45f); if (s.Rain < 0.03f) s.Rain = 0;
        if (s.Rain > 0.1f) s.Humid -= s.Rain * 0.035f;
        s.Storm = Mx.Lerp(s.Storm, s.Rain > 0.5f && s.Pressure < 0.33f ? 1 : 0, 0.5f);
        var wind = 0.6f + (1 - s.Pressure) * 5f + s.Storm * 3.5f; var ang = MathF.Atan2(s.WindY, s.WindX) + R.Gauss() * 0.14f; s.WindX = Mx.Lerp(s.WindX, MathF.Cos(ang) * wind, 0.4f); s.WindY = Mx.Lerp(s.WindY, MathF.Sin(ang) * wind, 0.4f);
        var h = Hour; s.Fog = Mx.Lerp(s.Fog, s.Humid > 0.55f && s.Wind < 2.4f && h is > 3 and < 9 && s.Rain < 0.1f ? 0.8f : 0, 0.4f);
        var dry = 1 - Mean(d => d.Moist); s.Dust = Mx.Lerp(s.Dust, s.Wind > 3.4f && s.Rain < 0.02f && dry > 0.74f && s.Temp > 16 ? 0.8f : 0, 0.4f);
        if (s.Rain > 0.15f) s.DryDays = 0; if (Hour < 1) { if (s.Rain < 0.05f) { s.DryDays++; s.WetDays = 0; } else { s.WetDays++; s.DryDays = 0; } }

        // ground water and snow
        var white = 0f; foreach (var b in _belt) white += b.Snow;
        var heat = Mx.Sat((s.Temp + 2) / 34f); var sunny = h is > 7 and < 19 ? 1 - s.Cloud * 0.7f : 0.15f;
        for (var k = 0; k < 64; k++) { var r = s.Rain > 0.01f ? Mx.Sat(s.Rain * 0.75f) : 0; var n = North((k + 0.5f) * S / 64); Soak(ref _belt[k], n, r, sunny); Puddle(ref _beltPool[k], _belt[k], n, r, sunny); }
        foreach (var b in _belt) white -= b.Snow; HourRivers(MathF.Max(0, white / 64)); HourTempest();
        if (s.Storm > 0.6f && R.Chance(0.12f) && (Events.Count == 0 || !Events.TakeLast(25).Any(e => e.Kind == Ev.Storm && Time - e.Time < 900)))
            Happen(Ev.Storm, s.Snowing ? "A blizzard has closed in over the territory." : "A violent thunderstorm rolled over the territory.", 0.4f, S / 2f, S / 2f, town: -1);
        if (s.DryDays is 9 or 16 && Hour < 1) Happen(Ev.Drought, $"No rain to speak of for {s.DryDays} days. Wells are low and the grass is yellow.", 0.6f, S / 2f, S / 2f, town: -1);
    }

    /// <summary>What an hour of weather does to the country people know.</summary>
    void HourGround(int from, int to)
    {
        var sunny = Hour is > 7 and < 19 ? 1 - Sky.Cloud * 0.7f : 0.15f;
        for (var i = from; i < Math.Min(to, Patches.Count); i++) { var p = Patches[i]; for (var k = 0; k < 16; k++) { float x = p.X * 64 + (k & 3) * 16 + 8, y = p.Y * 64 + (k >> 2) * 16 + 8; Soak(ref p.W[k], p.Warm, RainAt(x, y), sunny); Puddle(ref p.Pool[k], p.W[k], p.Warm, RainAt(x, y), sunny); } }
    }

    /// <summary>An hour of rain, snow, thaw and sun on one square.</summary>
    void Soak(ref Damp d, float warm, float r, float sunny)
    {
        var t = Sky.Temp + warm; var heat = Mx.Sat((t + 2) / 34f); if (t < 1) d.Snow = Mx.Sat(d.Snow + r * 0.16f); else { d.Moist += r * 0.085f; if (d.Snow > 0) { var m = Math.Min(d.Snow, 0.02f + heat * 0.12f + r * 0.1f); d.Snow -= m; d.Moist += m * 0.3f; } }
        d.Moist = Math.Clamp(d.Moist - (0.0010f + heat * 0.0046f * sunny) * (0.25f + d.Moist), 0.02f, 1);
    }
    /// <summary>An hour of water that stands about: it gathers faster than soaked ground can drink it, and sun, wind and dry ground take it away again. Frost keeps it where it is.</summary>
    void Puddle(ref float pool, in Damp d, float warm, float r, float sunny)
    {
        var t = Sky.Temp + warm; if (t < 0) return; if (d.Snow > 0.02f) pool += 0.03f * Mx.Sat(t / 8); pool += r * 0.20f * (0.35f + 0.65f * d.Moist);
        pool = Math.Clamp(pool - (r < 0.05f ? 0.010f + 0.045f * (1 - d.Moist) * (1 - d.Moist) + Mx.Sat((t + 2) / 34f) * 0.050f * sunny + Sky.Wind * 0.0025f : 0), 0, 1);
    }
    [JsonInclude] public float[] _beltPool = new float[64];
    /// <summary>The standing water of every patch in turn, as it goes into a save. Books from before the puddles have none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public byte[] Pools;
    void PackPools() { Pools = new byte[Patches.Count * 16]; for (var i = 0; i < Patches.Count; i++) for (var k = 0; k < 16; k++) Pools[i * 16 + k] = (byte)MathF.Round(Patches[i].Pool[k] * 255); }
    void WakePools() { if (Pools != null) for (var i = 0; i < Math.Min(Patches.Count, Pools.Length / 16); i++) for (var k = 0; k < 16; k++) Patches[i].Pool[k] = Pools[i * 16 + k] / 255f; Pools = null; }
    /// <summary>How much water stands on the ground hereabouts, 0 to 1.</summary>
    public float PoolAt(float x, float y) { var c = Idx(x, y); return PatchOf(c).Pool[(int)(c >> 22 & 3) << 2 | (int)(c >> 4) & 3]; }
    /// <summary>For tests and pictures: lets water stand everywhere.</summary>
    public void Drench(float v) { foreach (var p in Patches) Array.Fill(p.Pool, v); Array.Fill(_beltPool, v); }
    /// <summary>How the ground is doing in general, in sixty-four belts from north to south. Country that nobody has seen yet is found in this state.</summary>
    [JsonInclude] public Damp[] _belt = new Damp[64];
    void Season(Patch p) { if (p.Stirred) return; p.Stirred = true; var b = _belt[Math.Clamp((int)((p.Y * 64L + 32) * 64 / S), 0, 63)]; if (b.Moist <= 0) return; foreach (ref var d in p.W.AsSpan()) { d.Moist = Mx.Sat(b.Moist * (0.7f + 0.5f * d.Fertile)); d.Snow = b.Snow; } Array.Fill(p.Pool, _beltPool[Math.Clamp((int)((p.Y * 64L + 32) * 64 / S), 0, 63)]); }

    // ------------------------------------------------------------------ plants

    void HourEcology()
    {
        foreach (var p in Patches) { var t = Sky.Temp + p.Warm; var grow = Mx.Smooth(4, 18, t) * (1 - Mx.Smooth(34, 42, t)); foreach (ref var d in p.W.AsSpan())
        {
            var m = d.Moist; var g = d.Grass; var cap = d.Fertile;
            if (g < cap) g += grow * Mx.Smooth(0.08f, 0.4f, m) * 0.010f * (0.15f + g) * (1 - g / Math.Max(cap, 0.05f));
            if (m < 0.06f && t > 4) g -= 0.0013f; if (t < -2) g -= 0.0002f; d.Grass = Math.Clamp(g, 0.03f, 1);
        } }
    }

    void DayEcologySteps()
    {
        Later("day fire", DayFire); var n = Trees.Count; for (var i = 0; i < n; i += 6000) { var from = i; Later("day trees", () => DayTrees(from, Math.Min(n, from + 6000))); } Later("day ecology", DayEcology);
    }
    /// <summary>Is all the country round here known already? Whatever grows by itself does not spread into land nobody has seen.</summary>
    bool Seen(float x, float y, float r) => Peek((int)Math.Clamp(x - r, 0, S - 1) >> 6, (int)Math.Clamp(y - r, 0, S - 1) >> 6) != null && Peek((int)Math.Clamp(x + r, 0, S - 1) >> 6, (int)Math.Clamp(y - r, 0, S - 1) >> 6) != null && Peek((int)Math.Clamp(x - r, 0, S - 1) >> 6, (int)Math.Clamp(y + r, 0, S - 1) >> 6) != null && Peek((int)Math.Clamp(x + r, 0, S - 1) >> 6, (int)Math.Clamp(y + r, 0, S - 1) >> 6) != null;
    /// <summary>Trees grow, and grown ones drop seed nearby. That is the only way the forest comes back.</summary>
    void DayTrees(int from, int to)
    {
        var warm = Cal.Month(Day) is >= 3 and <= 9;
        for (var i = from; i < to; i++)
        {
            var t = Trees[i]; if (t.Dead || !Seen(t.X, t.Y, 3)) continue;
            if (t.Stump) { if (R.Chance(t.Down ? 0.01f : 0.02f)) { t.Dead = true; t.Down = false; } continue; } if (OnWay(t.X, t.Y)) { if (t.Size < 0.45f) { Remove(t); continue; } t.InWay = true; } else t.InWay = false; // a sapling in a trail is trodden flat, a tree waits for an axe
            if (t.Burnt) { if (R.Chance(0.05f)) { t.Dead = true; Unblock(t); } continue; }
            if (warm && t.Size < 1) t.Size = Math.Min(1, t.Size + 0.006f * (0.4f + Moist[CIdx(t.X, t.Y)] * 1.6f));
            if (warm && t.Size > 0.85f && R.Chance(0.0035f)) Seedling(t);
        }
    }
    void DayEcology()
    {
        foreach (var b in Buildings) if (b.Kind == BKind.TownHall && b.Done && b.Stock[(int)G.Log] > 0) Use(b.Stock, G.Log, b.Stock[(int)G.Log]); // wood off the roads goes into the town's stoves
        // animals breed, age and die
        for (var i = 0; i < Animals.Count; i++) if (Animals[i] is { } a) DayAnimal(a);
        if (Day % 4 == 2) Wander();
    }

    void Seedling(Tree t)
    {
        var a = R.F(0, MathF.Tau); var d = R.F(4, 13); float x = t.X + MathF.Cos(a) * d, y = t.Y + MathF.Sin(a) * d; if (!InMap((int)x, (int)y) || !Seen(x, y, 3)) return;
        var i = Idx(x, y); if (Block[i] != 0 || Paving[i] != 0 || Wear[i] > 40 || OnWay(x, y, 50, 1) || (Soil)Ground[i] is Soil.Tilled or Soil.Desert) return; if (NearestRoad(new(x, y), out _, out _, 4.5f) != null) return;
        if (TownAt(x, y) is { } tn && Vector2.Distance(new(x, y), new(tn.CX, tn.CY)) < tn.Zone * 0.8f) return;
        foreach (var o in TreesNear(x, y, 3.2f)) return;
        AddTree(x, y, t.Kind, 0.06f);
    }

    public Tree AddTree(float x, float y, byte kind, float size)
    {
        Tree t = null; for (var k = 0; k < 4 && Trees.Count > 400; k++) { var c = Trees[R.I(Trees.Count)]; if (c.Dead) { t = c; break; } }
        if (t == null) { t = new Tree { Id = Trees.Count }; Trees.Add(t); }
        else { _tgrid[CIdx(t.X, t.Y)].Remove(t.Id); t.Dead = t.Stump = t.Burnt = t.Down = t.InWay = false; t.Fire = 0; t.FireBy = -1; t.Cut = t.Lie = 0; t.Logs = 0; t.Marked = -1; }
        t.X = x; t.Y = y; t.Kind = kind; t.Size = size; _tgrid[CIdx(x, y)].Add(t.Id); Block[Idx(x, y)] |= (byte)Blk.Thing; return t;
    }
    void Unblock(Tree t) { Block[Idx(t.X, t.Y)] &= (byte)~Blk.Thing; }

    /// <summary>A few beasts drift in over the edge of the map when a species has nearly gone, as they would from the wider plains.</summary>
    void Wander()
    {
        foreach (var k in new[] { Species.Deer, Species.Rabbit, Species.Wolf, Species.Coyote, Species.Bison })
        {
            int n = 0; foreach (var a in Animals) if (a is { Dead: false } && a.Kind == k) n++;
            var low = k switch { Species.Deer => 12, Species.Rabbit => 16, Species.Wolf => 3, Species.Coyote => 4, _ => 5 }; if (n >= low) continue;
            var e = R.I(4); float x = e == 0 ? 4 : e == 1 ? S - 4 : R.F(40, S - 40), y = e == 2 ? 4 : e == 3 ? S - 4 : R.F(40, S - 40); var herd = NewHerd();
            for (var i = 0; i < (k == Species.Rabbit ? 6 : k == Species.Deer || k == Species.Bison ? 5 : 2); i++) AddAnimal(k, x + R.F(-6, 6), y + R.F(-6, 6), R.I(15, 60), herd);
        }
    }

    // ------------------------------------------------------------------ animals

    int _herdSeq = 1; int NewHerd() => _herdSeq++;

    public Animal AddAnimal(Species k, float x, float y, int ageDays, int herd = -1, int owner = -1, int biz = -1)
    {
        x = Math.Clamp(x, 2, S - 3); y = Math.Clamp(y, 2, S - 3);
        var a = new Animal { Kind = k, X = x, Y = y, LastX = x, LastY = y, Dir = R.F(0, MathF.Tau), BornDay = Day - ageDays, Health = Fauna.Of(k).Health, Herd = herd, Female = R.Chance(0.5f), Coat = (byte)R.I(256), Owner = owner, OwnerBiz = biz, T = R.F(0, 20) };
        if (k == Species.Horse) a.Name = Namer.Horse(R);
        // a number is not given out again until everybody who might still be after the last one to carry it has given up
        if (_spare == null) { _spare = new(); for (var i = 0; i < Animals.Count; i++) if (Animals[i] == null) _spare.Enqueue((i, Time)); }
        while (_spare.Count > 0 && Time - _spare.Peek().since > 1440) { var i = _spare.Dequeue().id; if (Animals[i] != null) continue; a.Id = i; Animals[i] = a; return a; }
        a.Id = Animals.Count; Animals.Add(a); return a;
    }
    Queue<(int id, double since)> _spare;

    void DayAnimal(Animal a)
    {
        var f = Fauna.Of(a.Kind);
        if (a.Dead) return;
        var age = Day - a.BornDay; Yielding(a);
        if (a.Owner >= 0 || a.OwnerBiz >= 0) { if (a.Kind == Species.Horse || a.Kind == Species.Dog) { a.Food = Math.Max(a.Food, 0.6f); } }
        if (a.Food < 0.12f) { a.Health -= f.Health * 0.28f; if (a.Health <= 0) { KillAnimal(a, -1); return; } }
        else a.Health = Math.Min(f.Health, a.Health + f.Health * 0.15f);
        if (age > f.Grown * 7 && R.Chance(0.03f)) { KillAnimal(a, -1); return; }
        if (!a.Female || f.Litter == 0 || age < f.Grown || a.Food < 0.45f || a.Drove >= 0) return; var kept = Stocky(a.Kind) && a.OwnerBiz >= 0;
        a.Breed += a.Kind is Species.Pig or Species.Sheep or Species.Chicken ? 0.065f : f.Litter > 1 ? (f.Hunter ? 0.022f : 0.2f) : a.Kind == Species.Deer ? 0.085f : a.Kind == Species.Cow ? 0.12f : a.Kind == Species.Horse ? 0.012f : 0.02f;
        if (a.Breed < 1) return; a.Breed = 0;
        int n = 0, mates = 0; foreach (var o in Animals) if (o is { Dead: false } && o.Kind == a.Kind && (!kept || o.OwnerBiz == a.OwnerBiz)) { n++; if (!o.Female && Vector2.DistanceSquared(o.Pos, a.Pos) < 180 * 180) mates++; }
        if (mates == 0 || kept && !RoomFor(a) || n > a.Kind switch { Species.Rabbit => 90, Species.Deer => 130, Species.Cow => 66, /* on one range */ Species.Bison => 46, Species.Wolf => 16, Species.Coyote => 20, _ => 90 }) return;
        for (var i = 0; i < R.I(1, f.Litter + 1); i++) { var young = AddAnimal(a.Kind, a.X + R.F(-1, 1), a.Y + R.F(-1, 1), 0, a.Herd, a.Kind == Species.Horse ? -1 : a.Owner, a.OwnerBiz); young.Pen = a.Pen; young.Barn = a.Barn; young.Stall = a.Stall; }
    }

    void RemoveAnimal(Animal a)
    {
        foreach (var p in People) { if (p.Horse == a.Id) p.Horse = -1; if (p.Riding == a.Id) p.Riding = -1; }
        Unsling(a); Animals[a.Id] = null; _spare?.Enqueue((a.Id, Time));
    }

    public void KillAnimal(Animal a, int by)
    {
        if (a.Dead) return; var f = Fauna.Of(a.Kind); a.Dead = true; a.DiedDay = Day; a.Mood = Mood.Dead; a.Health = 0; Unsling(a); var g = a.Grown(Day);
        a.MeatLeft = Math.Max(a.Kind is Species.Rabbit or Species.Chicken ? 1 : 0, (int)(f.Meat * g)); a.HideLeft = g > 0.6f ? f.Hide : 0;
        if (a.Rider >= 0 && P(a.Rider) is { } r) { r.Riding = -1; r.Horse = -1; r.Health -= 6; a.Rider = -1; }
        foreach (var o in AnimalsNear(a.X, a.Y, 28)) if (o != a && !o.Dead && !Fauna.Of(o.Kind).Hunter && o.Rider < 0) Startle(o, a.X, a.Y);
        if (by >= 0 && a.OwnerBiz >= 0 && P(by) is { } k && k.Job != a.OwnerBiz && Buildings[a.OwnerBiz].Biz?.Owner != by) Crime(k, Ev.Theft, $"{k.Name} killed a {Called(a)} belonging to {Buildings[a.OwnerBiz].Biz?.Name}.", 900, a.X, a.Y, -1, a.OwnerBiz);
    }

    void Startle(Animal a, float x, float y)
    {
        if (a.Rider >= 0 || a.Mood == Mood.Tethered && a.Kind == Species.Horse && R.Chance(0.6f)) return;
        a.Mood = Mood.Flee; a.T = R.F(4, 9); if (a.Goal is 1 or 2) { a.Way = null; a.WayI = 0; a.Goal = 0; } var d = a.Pos - new Vector2(x, y); var ang = d.LengthSquared() < 0.1f ? R.F(0, 6.28f) : MathF.Atan2(d.Y, d.X) + R.F(-0.5f, 0.5f); a.TX = a.X + MathF.Cos(ang) * 60; a.TY = a.Y + MathF.Sin(ang) * 60;
    }

    void TickAnimals()
    {
        var beat = Dt; var thin = Thin();
        for (var i = 0; i < Animals.Count; i++)
        {
            Dt = beat; var a = Animals[i]; if (a == null) continue; if (thin && a.Mood != Mood.Ridden && Distant(a.X, a.Y)) { if ((i + _step & 3) != 0) continue; if (Paced) { _farBeat = beat; _farStock.Add(i); continue; } Dt = beat * 4; } Each(a, i);
        }
        Dt = beat;
    }
    void Each(Animal a, int i)
    {
            if (a.Mood == Mood.Ridden && P(a.Rider) is { } up) { a.LastX = up.LastX; a.LastY = up.LastY; if (up.IsPlayer) return; a.X = up.X; a.Y = up.Y; a.Dir = up.Dir; return; } a.LastX = a.X; a.LastY = a.Y;
            if (a.Dead || a.Mood == Mood.Ridden) return;
            var f = Fauna.Of(a.Kind); a.T -= Dt; a.Food -= Dt * (f.Hunter ? 0.00028f : 0.00052f); if (a.Food < 0) a.Food = 0;
            if (a.Turning) { a.Dir = Mx.TurnToward(a.Dir, a.Face, Dt * 2.5f); if (MathF.Abs(MathF.Sin((a.Dir - a.Face) / 2)) < 0.03f) a.Turning = false; } if (a.Barn < 0 && Due(60, i)) { if (!Room(a.X, a.Y, Stops(a))) GetOut(a); if (a.Mood is Mood.Graze or Mood.Rest or Mood.Tethered) Settle(a); }
            if (a.Mood == Mood.Tethered) { if (a.Food < 0.6f) a.Food += Dt * 0.002f; return; }
            if (a.T <= 0) { Decide(a, f); Aim(a); }
            if (Due(12, i)) Notice(a, f);
            switch (a.Mood)
            {
                case Mood.Graze:
                    if (a.Browse) { if (a.Food < 0.42f) a.Food += Dt * 0.0019f; break; }
                    var c = CIdx(a.X, a.Y); if (Grass[c] > 0.06f) { var bite = Math.Min(Grass[c] - 0.05f, Dt * 0.00022f * f.Eat); Grass[c] -= bite; a.Food = Math.Min(1, a.Food + Dt * 0.0042f * Mx.Sat(Grass[c] * 2.2f)); }
                    break;
                case Mood.Follow when a.Way != null || a.Drove >= 0: Trek(a, f); break; case Mood.Roam: case Mood.Follow: Walk(a, f.Walk); break;
                case Mood.Flee: Walk(a, f.Run); break;
                case Mood.Hunt: HuntStep(a, f); break;
            }
    }

    /// <summary>Country nobody has looked at yet. Beasts keep out of it, for it has its own: if they went in, every step would lay out more land with more beasts on it, and there would be no end to it.</summary>
    bool Unseen(float x, float y) => Peek((int)x >> 6, (int)y >> 6) == null;
    /// <summary>From the middle of a beast to the tip of its nose, in metres.</summary>
    public float Long(Animal a) => (a.Kind switch { Species.Horse => 1.25f, Species.Cow => 1.25f, Species.Bison => 1.35f, Species.Deer => 0.9f, Species.Pig or Species.Sheep => 0.7f, Species.Wolf or Species.Coyote => 0.75f, Species.Dog => 0.55f, Species.Rabbit or Species.Chicken => 0.25f, _ => 0.8f }) * MathF.Max(0.45f, a.Grown(Day));
    void Decide(Animal a, SpeciesInfo f)
    {
        a.T = R.F(5, 22); a.Browse = false; if ((a.Pen >= 0 || a.Drove >= 0 || a.Barn >= 0) && Livestock(a)) return;
        if (a.OwnerBiz >= 0 && a.Kind is Species.Cow or Species.Pig or Species.Sheep && a.OwnerBiz >= 0)
        {
            // cattle stay on their ranch's range and lie up near the house at night
            var b = Buildings[a.OwnerBiz]; var home = b.Front; var far = Vector2.Distance(a.Pos, home); if (far > 85 || Night && far > 40) { a.Mood = Mood.Roam; var q = home + new Vector2(R.F(-34, 34), R.F(-34, 34)); a.TX = q.X; a.TY = q.Y; a.T = 30; return; }
        }
        if (a.Owner >= 0 && a.Kind == Species.Dog && P(a.Owner) is { Alive: true } o) { if (o.In < 0 && Vector2.Distance(o.Pos, a.Pos) > 4) { a.Mood = Mood.Follow; a.TX = o.X + R.F(-2, 2); a.TY = o.Y + R.F(-2, 2); a.T = 1.2f; } else { a.Mood = Mood.Rest; a.T = 3; } return; }
        if (a.Kind == Species.Chicken) { var b = B(a.OwnerBiz); a.Mood = R.Chance(0.6f) ? Mood.Graze : Mood.Roam; a.T = R.F(2, 6); var h = b?.Front ?? a.Pos; a.TX = h.X + R.F(-7, 7); a.TY = h.Y + R.F(-7, 7); return; }
        if (f.Hunter)
        {
            if (a.Food < 0.55f && FindPrey(a) is { } prey) { a.Mood = Mood.Hunt; a.Target = prey.Id; a.T = R.F(20, 45); return; }
            a.Mood = Night || R.Chance(0.5f) ? Mood.Roam : Mood.Rest; HerdGoal(a, 90); if (a.Kind == Species.Wolf && Night && R.Chance(0.03f)) Emit(Fxk.Howl, a.X, a.Y); return;
        }
        if (Night && R.Chance(0.75f)) { a.Mood = Mood.Rest; return; }
        var lush = Grass[CIdx(a.X, a.Y)]; if (a.Food < 0.9f && lush > 0.14f && R.Chance(0.75f)) { a.Mood = Mood.Graze; a.T = R.F(12, 40); return; }
        // when the grass is gone, deer and rabbits live on bark and twigs. It keeps them alive, and no more than that
        if (a.Kind is Species.Deer or Species.Rabbit && lush <= 0.14f && a.Food < 0.38f)
        {
            Tree bark = null; var near = 60f; foreach (var t in TreesNear(a.X, a.Y, 60)) if (!t.Stump && !t.Burnt && Vector2.Distance(new(t.X, t.Y), a.Pos) is var d && d < near) { near = d; bark = t; }
            if (bark != null && near < 4) { a.Mood = Mood.Graze; a.Browse = true; a.T = R.F(25, 60); return; }
            if (bark != null) { a.Mood = Mood.Roam; var ang = MathF.Atan2(a.Y - bark.Y, a.X - bark.X); a.TX = bark.X + MathF.Cos(ang) * 2.2f; a.TY = bark.Y + MathF.Sin(ang) * 2.2f; a.T = 60; return; }
        }
        // walk toward better grass, staying with the herd
        a.Mood = Mood.Roam; HerdGoal(a, lush < 0.12f ? 120 : 34); var best = lush;
        for (var k = 0; k < 5; k++) { float x = a.X + R.F(-90, 90), y = a.Y + R.F(-90, 90); if (!InMap((int)x, (int)y) || Unseen(x, y)) continue; var g = Grass[CIdx(x, y)] - (TownAt(x, y) != null ? 0.6f : 0); if (g > best + 0.1f) { best = g; a.TX = x; a.TY = y; a.T = 60; } }
    }

    void HerdGoal(Animal a, float r)
    {
        if (a.Herd >= 0) foreach (var o in AnimalsNear(a.X, a.Y, 120)) if (o.Herd == a.Herd && o != a && !o.Dead && o.Id < a.Id && Vector2.Distance(o.Pos, a.Pos) > 16) { a.TX = o.X + R.F(-8, 8); a.TY = o.Y + R.F(-8, 8); a.T = 25; return; }
        a.TX = Math.Clamp(a.X + R.F(-r, r), 5, S - 6); a.TY = Math.Clamp(a.Y + R.F(-r, r), 5, S - 6); a.T = 30;
    }

    Animal FindPrey(Animal a)
    {
        Animal best = null; var bd = float.MaxValue; var big = a.Kind == Species.Wolf;
        foreach (var o in AnimalsNear(a.X, a.Y, 150))
        {
            if (o == a || o.Rider >= 0 || Fauna.Of(o.Kind).Hunter || o.Kind == Species.Dog) continue; if (o.Dead && o.MeatLeft <= 0) continue;
            var want = o.Kind switch { Species.Rabbit => 1f, Species.Chicken => 1.2f, Species.Deer => big ? 0.7f : 3f, Species.Cow => big ? 1.5f : 99, Species.Sheep => big ? 0.8f : 1.8f, Species.Pig => big ? 1.6f : 99, Species.Bison => big ? 2.6f : 99, Species.Horse => big ? 2.5f : 99, _ => 99 }; if (want > 50 && !o.Dead) continue;
            if (o.Dead) want = 0.6f; if (TownAt(o.X, o.Y) != null && !o.Dead) want *= 2.2f; var d = Vector2.Distance(o.Pos, a.Pos) * want; if (d < bd) { bd = d; best = o; }
        }
        return best;
    }

    void HuntStep(Animal a, SpeciesInfo f)
    {
        var t = An(a.Target); if (t == null || t.Dead && t.MeatLeft <= 0 || t.Rider >= 0) { a.T = 0; a.Mood = Mood.Roam; return; }
        a.TX = t.X; a.TY = t.Y; var d = Vector2.Distance(a.Pos, t.Pos);
        if (t.Dead) { if (d > 1.2f) { Walk(a, f.Walk * 1.6f); return; } a.Food = Math.Min(1, a.Food + Dt * 0.05f); if (R.Chance(Dt * 0.12f)) t.MeatLeft--; if (a.Food > 0.95f) { a.Mood = Mood.Rest; a.T = 40; } return; }
        if (d > 26) { Walk(a, f.Walk * 1.5f); return; }
        if (t.Mood != Mood.Flee && t.Mood != Mood.Tethered && R.Chance(Dt * 0.35f)) Startle(t, a.X, a.Y);
        Walk(a, f.Run);
        if (d < 1.5f && R.Chance(Dt * 3)) { t.Health -= a.Kind == Species.Wolf ? 17 : 10; Emit(Fxk.Blood, t.X, t.Y, 0.5f); Startle(t, a.X, a.Y); if (t.Health <= 0) { var cow = Stocky(t.Kind) && t.Kind != Species.Chicken && t.OwnerBiz >= 0; KillAnimal(t, -1); if (cow && R.Chance(0.5f)) Happen(Ev.Wolves, $"Wolves pulled down a {Called(t)} on the {Buildings[t.OwnerBiz].Biz?.Name} range.", 0.45f, t.X, t.Y, place: t.OwnerBiz); } }
    }

    /// <summary>Wolves take on somebody alone, not a crowd, and nobody sitting by a fire.</summary>
    bool Guarded(Person p)
    {
        var n = 0; foreach (var q in PeopleNear(p.X, p.Y, 13)) if (q.Alive && q.In < 0 && q.Adult(Day) && ++n >= 3) return true; foreach (var t in Towns) if (t.Founder >= 0 && Vector2.DistanceSquared(p.Pos, new(t.CX, t.CY)) < 70 * 70) return true; return false;
    }
    /// <summary>Wild things keep clear of people, and hungry wolves do not always.</summary>
    void Notice(Animal a, SpeciesInfo f)
    {
        if (a.Mood == Mood.Flee || a.Kind is Species.Horse or Species.Dog || Stocky(a.Kind)) return;
        var r = a.Kind switch { Species.Deer => 24f, Species.Rabbit => 11f, Species.Bison => 8f, Species.Wolf => 16f, _ => 15f };
        foreach (var p in PeopleNear(a.X, a.Y, r))
        {
            if (p.Dead || p.In >= 0) continue;
            if (a.Kind == Species.Wolf && a.Food < 0.2f && p.Riding < 0 && !Guarded(p)) { if (Vector2.Distance(p.Pos, a.Pos) < 1.7f) { Hurt(p, 8, -1, "was killed by wolves"); if (R.Chance(p.Adult(Day) ? 0.3f : 0.12f)) { Startle(a, p.X, p.Y); return; } if (p.Alive && !p.IsPlayer) { if (Goods.IsGun(p.Weapon) && Rounds(p) > 0 && p.Brave > 0.25f) { if (p.Doing != "fighting off wolves") Do(p, "fighting off wolves", new PlanStep(Step.Hunt) { A = a.Id, C = 1 }); } else Panic(p, a.X, a.Y); } } else { a.TX = p.X; a.TY = p.Y; a.Mood = Mood.Roam; a.T = 3; for (var k = 0; k < 6; k++) Walk(a, f.Run); } return; }
            if (p.Pose == Pose.Crouch && Vector2.Distance(p.Pos, a.Pos) > r * 0.4f) continue;
            Startle(a, p.X, p.Y); return;
        }
    }
}
