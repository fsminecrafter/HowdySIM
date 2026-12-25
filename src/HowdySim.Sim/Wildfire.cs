using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>One square metre of ground on fire. Vim runs down as a fire travels, so that it does not go round the world.</summary>
public struct Flame { public long C; public float Heat, Fuel, Vim; public int By; }

/// <summary>Kerosene somebody has poured out, on the ground or on a floor. Lit is how long it has been burning.</summary>
public sealed class Slick { public float X, Y, N, Lit; public int In = -1, Level, By = -1; public double At; [JsonIgnore] public float R => 0.24f + 0.34f * MathF.Sqrt(N); }

/// <summary>A house on fire, by square metres of every floor, with the roof as one floor more.</summary>
public sealed class Blaze
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] public int Helper; // the player who last threw water on it
    public int NU, NV, Levels; public float[] Heat, Fuel, Full; public int By = -1; public double Since, Out = -1; public float Wet, Barrel = 8, Char, Gnaw; public bool Told, Seen, Went; public int Worst, Buckets, Helped;
    [JsonIgnore] public int Hot;
    public int At(int l, int i, int j) => (l * NV + j) * NU + i;
    /// <summary>How black this spot has become, from 0 to 1.</summary>
    public float Black(int l, int i, int j) { if (i < 0 || j < 0 || i >= NU || j >= NV || l < 0 || l > Levels) return 0; var c = At(l, i, j); return Full[c] <= 0 ? 0 : Math.Clamp(1.4f * (1 - Fuel[c] / Full[c]) + Heat[c] * 0.5f, 0, 1); }
    public float Black(float u, float v, float z) { var l = z > Shell.Floor + Levels * World.LevelH - 0.1f ? Levels : Math.Clamp((int)((z - Shell.Floor) / World.LevelH), 0, Levels - 1); int i = Math.Clamp((int)u, 0, NU - 1), j = Math.Clamp((int)v, 0, NV - 1); return Black(l, i, j); }
}

/// <summary>
/// Fire. It needs something to burn, air and dry weather, and it goes where the wind sends it: through grass, up trees,
/// into houses and from house to house. Rain, roads, rivers and people with buckets stop it. What it has eaten is gone
/// from the books like anything else that was used up, and what it leaves is black until something grows there again.
/// </summary>
public sealed partial class World
{
    public List<Flame> Flames = new(); public List<Slick> Slicks = new(); public byte[] Ashes; public int WildBurnt; public double WildSince = -1; public float WildX, WildY; public int WildBy = -1;
    /// <summary>How black the ground is. 255 still glows.</summary>
    [JsonIgnore] public readonly Tally HotCell = new(); [JsonIgnore] public readonly HashSet<int> Torches = new(), Ablaze = new();
    [JsonIgnore] readonly Queue<(long c, double until)> _embers = new(); [JsonIgnore] float _fireT; [JsonIgnore] bool _anyBurnt; [JsonIgnore] int _bucketT; [JsonIgnore] readonly HashSet<int> _aflame = new(); 
    const float FireStep = 0.5f; const int MostFlames = 5200;
    public bool AnyFire => Flames.Count > 0 || Torches.Count > 0 || Ablaze.Count > 0 || _aflame.Count > 0 || Slicks.Exists(s => s.Lit > 0);

    // ------------------------------------------------------------------ what will burn

    /// <summary>How dry it is here, 0 to 1. Rain, snow, dew and cold all count.</summary>
    public float Dry(float x, float y)
    {
        var c = CIdx(x, y); if (Snow[c] > 0.10f) return 0; var d = 1 - Mx.Smooth(0.14f, 0.52f, Moist[c]); if ((Soil)Ground[Idx(x, y)] == Soil.Dry) d = d * 0.8f + 0.2f; d *= 1 - Mx.Sat(RainAt(x, y) * 1.7f); if (TempAt(x, y) < 4) d *= 0.6f; var h = Hour; if (h < 6.5f || h > 21) d *= 0.6f; return d * (1 - 0.7f * Sky.Fog);
    }
    /// <summary>What there is to burn on this square metre: grass, needles, standing corn, boardwalks. Bare earth, stone and water have nothing.</summary>
    public float FuelAt(long c)
    {
        if (Scorch[c] > 90 || (Block[c] & (byte)(Blk.Wall | Blk.Water)) != 0 || WaterD[c] > 0) return 0; var pv = (Pave)Paving[c]; if (pv == Pave.Board) return 0.55f; if (pv != Pave.None || Wear[c] > 120) return 0; int x = Xo(c), y = Yo(c); var ci = CIdx(x, y); var g = Grass[ci]; var f = (Soil)Ground[c] switch { Soil.Grass => 0.30f + 0.75f * g, Soil.Dry => 0.24f + 0.62f * g, Soil.Forest => 0.80f + 0.3f * g, Soil.Bank => 0.18f, Soil.Tilled => CropFuel(x, y), _ => 0 };
        return f * (1 - Wear[c] / 150f) * (0.55f + 0.75f * Mx.Hash01(x, y, 44));
    }
    Field PlotOf(int x, int y, out int k) { k = 0; foreach (var f in Fields) if (x >= f.X0 && y >= f.Y0 && x < f.X0 + f.NX * 2 && y < f.Y0 + f.NY * 2) { k = (y - f.Y0) / 2 * f.NX + (x - f.X0) / 2; return f; } return null; }
    float CropFuel(int x, int y) { var f = PlotOf(x, y, out var k); return f == null || f.State[k] != 1 || f.Growth[k] < 0.3f ? 0.05f : (f.Crop is Crop.Vegetables ? 0.35f : 1.0f) * f.Growth[k]; }
    /// <summary>How much the wind helps a fire along in this direction.</summary>
    float Fanned(float dx, float dy, float k) { var l = MathF.Sqrt(dx * dx + dy * dy); return l < 0.01f ? 1 : MathF.Exp(Math.Clamp((dx * Sky.WindX + dy * Sky.WindY) / l * k, -1.9f, 2.3f)); }
    public static bool Flammable(G g) => g is not (G.Stone or G.Clay or G.Sand or G.IronOre or G.CopperOre or G.GoldOre or G.Brick or G.CutStone or G.Glass or G.Iron or G.Copper or G.Gold or G.Tools or G.Nails or G.Wire or G.Silver or G.GoldWatch or G.Buckle or G.GoldBuckle or G.Dynamo or G.GasLamp or G.StreetLamp or G.Broadaxe or G.Throw or G.Knife) && !Goods.IsGun(g);
    public static bool Burns(Building b) => b.Done && !b.Ruined && b.Project < 0 && !Shell.Cave(b.Kind);
    static bool Timber(Building b) => b.Spec.Walls is Walls.Wood or Walls.Log;

    // ------------------------------------------------------------------ setting fire to things

    /// <summary>Sets a square metre of ground alight, if there is anything on it to burn. Sure: it burns even when it is damp.</summary>
    public bool Ignite(float x, float y, int by, bool sure = false, float vim = 1)
    {
        if (!InMap((int)x, (int)y)) return false; var c = Idx(x, y); if (Lit[c] != 0 || Flames.Count >= MostFlames) return false; var f = FuelAt(c); if (f < 0.10f) return false; if (!sure && Dry(x, y) < 0.05f) return false;
        if (Flames.Count == 0 && Torches.Count == 0) { WildSince = Time; WildX = x; WildY = y; WildBurnt = 0; WildBy = by; } Flames.Add(new Flame { C = c, Heat = sure ? 0.5f : 0.25f, Fuel = f, Vim = vim, By = by }); Lit[c] = 1; HotCell[CIdx(x, y)]++; return true;
    }
    /// <summary>Sets a tree alight.</summary>
    public bool Torch(Tree t, int by) { if (t.Dead || t.Burnt || t.Fire > 0 || t.Stump && !t.Down) return false; if (Flames.Count == 0 && Torches.Count == 0) { WildSince = Time; WildX = t.X; WildY = t.Y; WildBurnt = 0; WildBy = by; } t.Fire = 0.001f; t.FireBy = by; Torches.Add(t.Id); HotCell[CIdx(t.X, t.Y)]++; return true; }
    Blaze BlazeOf(Building b)
    {
        if (b.Blaze is { } z && z.NU == b.W && z.NV == b.D && z.Levels == b.Spec.Levels) return z; z = b.Blaze = new Blaze { NU = b.W, NV = b.D, Levels = b.Spec.Levels, Since = Time }; var n = z.NU * z.NV * (z.Levels + 1); z.Heat = new float[n]; z.Fuel = new float[n]; z.Full = new float[n]; var body = b.Spec.Walls switch { Walls.Wood => 1f, Walls.Log => 1.35f, _ => 0.62f }; var goods = 0f; for (var i = 0; i < Goods.N; i++) if (Flammable((G)i)) goods += b.Stock[i] * Goods.All[i].Weight; goods = Math.Min(0.6f, goods / (z.NU * z.NV * z.Levels * 60f));
        for (var l = 0; l <= z.Levels; l++) for (var c = 0; c < z.NU * z.NV; c++) z.Fuel[l * z.NU * z.NV + c] = l == z.Levels ? b.Spec.Roof == Roof.Flat && !Timber(b) ? 0.35f : 0.75f : body + goods; foreach (var f in PlanOf(b).Items) { int i = Math.Clamp((int)f.U, 0, z.NU - 1), j = Math.Clamp((int)f.V, 0, z.NV - 1); if (f.Level < z.Levels) z.Fuel[z.At(f.Level, i, j)] += 0.25f; } z.Fuel.CopyTo(z.Full, 0); return z;
    }
    /// <summary>Warms one spot of a building. Past a half it burns by itself.</summary>
    public void Warm(Building b, int l, int i, int j, float heat, int by)
    {
        if (!Burns(b)) return; var z = BlazeOf(b); var c = z.At(Math.Clamp(l, 0, z.Levels), Math.Clamp(i, 0, z.NU - 1), Math.Clamp(j, 0, z.NV - 1)); if (z.Fuel[c] <= 0) return; var was = z.Heat[c]; z.Heat[c] = Math.Min(1, was + heat * (1 - z.Wet)); if (by >= 0 && z.By < 0) z.By = by; if (z.Hot == 0 && was < 0.5f && z.Heat[c] >= 0.5f) { z.Since = Time; z.Out = -1; z.Hot = 1; } Ablaze.Add(b.Id);
    }
    /// <summary>Sets fire to a building at this place in its own measure.</summary>
    public void Enkindle(Building b, float u, float v, int level, int by) => Warm(b, level, (int)MathF.Floor(u), (int)MathF.Floor(v), 0.72f, by);
    /// <summary>Somebody's clothes catch.</summary>
    public void Alight(Person p, float minutes, int by) { using var served = As(p); if (!p.Alive || p.IsPlayer && Away || p.In < 0 && WaterD[Idx(p.X, p.Y)] > 1) return; if (p.Aflame <= 0) { Emit(Fxk.Scream, p.X, p.Y, p.Female ? 1 : 0); p.FireBy = by; if (p.IsPlayer) Toast("You are on fire! Roll on the ground, or get into water."); } p.Aflame = Math.Max(p.Aflame, minutes + p.Soaked * 19); p.Soaked = 0; _aflame.Add(p.Id); }

    // ------------------------------------------------------------------ burning

    void WakeFire()
    {
        // older books kept the black ground as runs of the same shade over a map of fixed width
        if (Ashes is { Length: > 0 }) { var c = 0; for (var i = 0; i + 4 < Ashes.Length; i += 5) { var n = BitConverter.ToInt32(Ashes, i); if (Ashes[i + 4] > 0) { for (var k = c; k < c + n && k < OldS * OldS; k++) At((long)(k / OldS) * Row + k % OldS).Scorch = Ashes[i + 4]; _anyBurnt = true; } c += n; } } Ashes = null; _anyBurnt |= Burnt; if (_anyBurnt) foreach (var p in Patches) foreach (ref var q in p.C.AsSpan()) if (q.Scorch == 255) q.Scorch = 235;
        foreach (var f in Flames) { Lit[f.C] = 1; HotCell[CIdx(Xo(f.C), Yo(f.C))]++; } foreach (var t in Trees) if (t.Fire > 0 && !t.Dead) { Torches.Add(t.Id); HotCell[CIdx(t.X, t.Y)]++; } foreach (var b in Buildings) if (b.Blaze is { } z) { foreach (var h in z.Heat) if (h >= 0.5f) z.Hot++; if (z.Heat.Any(h => h > 0.02f)) Ablaze.Add(b.Id); } foreach (var p in People) if (p is { Aflame: > 0 }) _aflame.Add(p.Id); DigWells();
    }
    /// <summary>Whether there is any black ground in the patches of this save.</summary>
    public bool Burnt;
    void PackFire()
    {
        Ashes = null; Burnt = _anyBurnt;
    }

    void TickFire()
    {
        while (_embers.Count > 0 && _embers.Peek().until < Time) { var (c, _) = _embers.Dequeue(); if (Scorch[c] == 255) { Scorch[c] = 235; Touch(Xo(c), Yo(c)); } } foreach (var turn in Everyone()) Pouring = Math.Max(0, Pouring - 1);
        if (Flames.Count == 0 && Torches.Count == 0 && Ablaze.Count == 0 && Slicks.Count == 0 && _aflame.Count == 0) { _fireT = 0; return; }
        _fireT += Dt; while (_fireT >= FireStep) { _fireT -= FireStep; StepSlicks(FireStep); StepGround(FireStep); StepTrees(FireStep); StepHouses(FireStep); StepAflame(FireStep); if (++_bucketT % 2 == 0) ShyAway(1); if (_bucketT % 6 == 0) Rally(); }
    }

    void Burned(long c, byte shade)
    {
        int x = Xo(c), y = Yo(c); Lit[c] = 0; HotCell[CIdx(x, y)]--; Scorch[c] = shade; _anyBurnt = true; WildBurnt++; Touch(x, y); if (shade == 255) _embers.Enqueue((c, Time + R.F(20, 60)));
        if ((Soil)Ground[c] == Soil.Tilled) { if (PlotOf(x, y, out var k) is { } f && f.Growth[k] > 0) { f.Growth[k] = 0; f.State[k] = 0; } } else { var ci = CIdx(x, y); Grass[ci] = MathF.Max(0.03f, Grass[ci] * (1 - 0.6f / 256)); Fertile[ci] = MathF.Min(1, Fertile[ci] + 0.05f / 256); }
    }

    static readonly (int x, int y, float w)[] Round8 = [(1, 0, 1), (-1, 0, 1), (0, 1, 1), (0, -1, 1), (1, 1, 0.68f), (-1, 1, 0.68f), (1, -1, 0.68f), (-1, -1, 0.68f)];
    void StepGround(float dt)
    {
        if (Flames.Count == 0) return; var n = Flames.Count; var blow = Sky.Wind; Span<float> fan = stackalloc float[8]; for (var k = 0; k < 8; k++) fan[k] = Fanned(Round8[k].x, Round8[k].y, 0.46f) * Round8[k].w; var crowd = 1 - Mx.Smooth(0.7f, 1, n / (float)MostFlames); var down = blow > 0.1f ? new Vector2(Sky.WindX, Sky.WindY) / blow : default;
        for (var i = 0; i < n; i++)
        {
            var f = Flames[i]; int x = Xo(f.C), y = Yo(f.C); var dry = Dry(x + 0.5f, y + 0.5f); var rain = RainAt(x, y); f.Heat = Math.Min(1, f.Heat + dt * (0.25f + 0.5f * dry)); f.Fuel -= dt * f.Heat * ((Soil)Ground[f.C] == Soil.Forest ? 0.045f : 0.085f); if (rain > 0.05f && R.Chance(rain * dt * 0.30f)) f.Fuel = 0; Flames[i] = f; if (f.Heat < 0.45f || f.Fuel <= 0) continue;
            var z = H[f.C]; for (var k = 0; k < 8; k++)
            {
                int nx = x + Round8[k].x, ny = y + Round8[k].y; if (!InMap(nx, ny)) continue; var c = ny * Row + nx; if (Lit[c] != 0) continue; if ((Block[c] & (byte)Blk.Wall) != 0) { Lap(nx, ny, f.By, dt * f.Heat); continue; } var fuel = FuelAt(c); if (fuel < 0.10f) continue;
                var hill = Math.Clamp(1 + (H[c] - z) * 1.8f, 0.5f, 2.2f); if (R.Chance(1 - MathF.Exp(-0.25f * dt * dry * fuel * fan[k] * hill * f.Vim * crowd))) Ignite(nx + 0.5f, ny + 0.5f, f.By, false, f.Vim * (1 - R.F(0.001f, 0.0075f)));
            }
            // a gust carries burning stalks ahead of the fire, over a path or a ditch
            if (blow > 2.2f && R.Chance(dt * 0.012f * dry * (blow - 2) * crowd)) { var far = R.F(2, 2 + blow * 1.6f); var q = new Vector2(x + 0.5f, y + 0.5f) + down * far + new Vector2(R.F(-1.5f, 1.5f), R.F(-1.5f, 1.5f)); if (InMap((int)q.X, (int)q.Y) && R.Chance(Dry(q.X, q.Y))) Ignite(q.X, q.Y, f.By, false, f.Vim * 0.97f); }
            if ((i + _bucketT) % 4 == 0) foreach (var t in TreesNear(x + 0.5f, y + 0.5f, 1.6f)) if (t.Fire <= 0 && !t.Burnt && R.Chance(dt * 4 * (t.Size < 0.35f ? 0.30f : t.Kind switch { 2 => 0.075f, 4 => 0.22f, 3 => 0.01f, 1 => 0.02f, _ => 0.035f }) * (0.15f + dry))) Torch(t, f.By);
        }
        for (var i = Flames.Count - 1; i >= 0; i--) if (Flames[i].Fuel <= 0) { Burned(Flames[i].C, 255); Flames[i] = Flames[^1]; Flames.RemoveAt(Flames.Count - 1); }
        if (Flames.Count == 0 && Torches.Count == 0) WildOver();
    }
    /// <summary>Flames lick at the wall of a house.</summary>
    void Lap(int x, int y, int by, float heat) { if (BuildingAt(x + 0.5f, y + 0.5f) is not { } b || !Burns(b)) return; var q = b.ToLocal(x + 0.5f, y + 0.5f); Warm(b, 0, (int)q.X, (int)q.Y, heat * (Timber(b) ? 0.075f : 0.006f) * (0.2f + Dry(x, y)), by); }
    void WildOver()
    {
        var n = WildBurnt; WildBurnt = 0; if (n < 500) return; var t = NearestTown(WildX, WildY, out var d); var acres = Math.Max(1, (int)MathF.Round(n / 4047f)); Happen(Ev.Fire, $"The fire near {PlaceName(WildX, WildY)} is out. {(n < 3000 ? "It blackened half an acre of country" : $"It blackened {acres} {(acres == 1 ? "acre" : "acres")} of country")}.", n > 8000 ? 0.7f : 0.45f, WildX, WildY, town: d < 400 ? t.Id : -1);
    }

    void StepTrees(float dt)
    {
        if (Torches.Count == 0) return; var blow = Sky.Wind; var down = blow > 0.1f ? new Vector2(Sky.WindX, Sky.WindY) / blow : default;
        foreach (var id in Torches.ToArray())
        {
            var t = Trees[id]; if (t.Dead || t.Stump && !t.Down) { Ends(t); continue; } var dry = Dry(t.X, t.Y); var rain = RainAt(t.X, t.Y); t.Fire += dt / (t.Size < 0.35f ? 9 : 34 + 46 * t.Size); if (rain > 0.1f && R.Chance(rain * dt * 0.05f)) { t.Fire = t.Fire > 0.35f ? 1 : 0; if (t.Fire == 0) { Ends(t); continue; } }
            if (t.Fire >= 1) { Ends(t); if (t.Down) { t.Down = false; t.Logs = 0; t.Dead = true; } else if (t.Size < 0.4f) { t.Dead = true; Unblock(t); } else { t.Burnt = true; if (R.Chance(0.12f)) { Topple(t, R.F(0, MathF.Tau), t.FireBy); } } continue; }
            if (t.Fire is < 0.08f or > 0.8f) continue; var hot = Mx.Smooth(0.05f, 0.25f, t.Fire) * (1 - Mx.Smooth(0.6f, 0.85f, t.Fire)) * (0.35f + 0.65f * t.Size);
            if (R.Chance(dt * 0.25f * hot)) { var a = R.F(0, MathF.Tau); var r = R.F(0.4f, 1.8f); Ignite(t.X + MathF.Cos(a) * r, t.Y + MathF.Sin(a) * r, t.FireBy); }
            foreach (var o in TreesNear(t.X, t.Y, 6.5f)) { if (o.Fire > 0 || o.Burnt || o.Stump || o.Kind == 3) continue; float dx = o.X - t.X, dy = o.Y - t.Y; var d = MathF.Sqrt(dx * dx + dy * dy); if (R.Chance(dt * 0.034f * hot * (0.1f + dry) * (o.Kind == 2 ? 1.6f : o.Kind == 4 ? 2 : 0.6f) * Fanned(dx, dy, 0.26f) / (0.5f + d * 0.25f))) Torch(o, t.FireBy); }
            if (R.Chance(dt * 0.006f * hot * (blow - 0.5f) * dry)) { var q = new Vector2(t.X, t.Y) + down * R.F(5, 5 + blow * 6) + new Vector2(R.F(-3, 3), R.F(-3, 3)); if (InMap((int)q.X, (int)q.Y)) { if (BuildingAt(q.X, q.Y) is { } b) { var u = b.ToLocal(q.X, q.Y); Warm(b, b.Spec.Levels, (int)u.X, (int)u.Y, 0.35f, t.FireBy); } else Ignite(q.X, q.Y, t.FireBy); } }
            foreach (var b in BuildingsNear(t.X, t.Y, 3.4f)) if (Burns(b)) { var u = b.ToLocal(t.X, t.Y); Warm(b, R.Chance(0.5f) ? b.Spec.Levels : b.Spec.Levels - 1, (int)u.X, (int)u.Y, dt * hot * (Timber(b) ? 0.045f : 0.012f) * (0.25f + dry), t.FireBy); }
        }
        void Ends(Tree t) { Torches.Remove(t.Id); HotCell[CIdx(t.X, t.Y)]--; t.Fire = 0; if (Torches.Count == 0 && Flames.Count == 0) WildOver(); }
    }

    void StepSlicks(float dt)
    {
        for (var i = Slicks.Count - 1; i >= 0; i--)
        {
            var s = Slicks[i]; if (s.Lit <= 0) { s.N -= dt * 0.0006f; if (Time - s.At > 1440 || s.N < 0.02f || s.In >= 0 && (B(s.In)?.Ruined ?? true)) { Slicks.RemoveAt(i); continue; } if (s.In < 0 ? Lit[Idx(s.X, s.Y)] != 0 : B(s.In).Blaze is { Hot: > 0 } z && HeatAt(B(s.In), s.X, s.Y, s.Level) > 0.5f) s.Lit = 0.01f; continue; }
            s.Lit += dt; s.N -= dt * 0.13f; if (s.N <= 0) { Slicks.RemoveAt(i); if (s.In < 0) { var c = Idx(s.X, s.Y); if (Lit[c] == 0 && Scorch[c] < 200 && Paving[c] is not (byte)Pave.Cobble and not (byte)Pave.Flag) { Scorch[c] = 210; _anyBurnt = true; Touch(Xo(c), Yo(c)); } } continue; }
            if (s.Lit > 0.6f) foreach (var o in Slicks) if (o.Lit <= 0 && MathF.Abs(o.X - s.X) + MathF.Abs(o.Y - s.Y) < 3 && Vector2.Distance(new(o.X, o.Y), new(s.X, s.Y)) < s.R + o.R + 0.25f && (o.In == s.In && o.Level == s.Level || o.In != s.In && Threshold(o, s))) o.Lit = 0.01f;
            if (s.In >= 0) { var b = B(s.In); var q = b.ToLocal(s.X, s.Y); Warm(b, s.Level, (int)q.X, (int)q.Y, dt * 0.22f, s.By); }
            else { Ignite(s.X, s.Y, s.By, true); for (var k = 0; k < 2; k++) { var a = R.F(0, MathF.Tau); if (R.Chance(0.5f)) Ignite(s.X + MathF.Cos(a), s.Y + MathF.Sin(a), s.By, R.Chance(0.4f)); } foreach (var b in BuildingsNear(s.X, s.Y, 1.1f)) if (Burns(b)) { var q = b.ToLocal(s.X, s.Y); Warm(b, 0, (int)MathF.Floor(q.X), (int)MathF.Floor(q.Y), dt * (Timber(b) ? 0.16f : 0.025f), s.By); } foreach (var t in TreesNear(s.X, s.Y, 1.3f)) if (R.Chance(dt * 0.35f)) Torch(t, s.By); }
            foreach (var p in PeopleNear(s.X, s.Y, 1.1f).ToList()) if (p.Alive && p.In == s.In && p.Level == s.Level && p.Aflame <= 0 && R.Chance(dt * (p.Soaked > 0 ? 3 : 0.5f))) Alight(p, 7, s.By);
        }
    }
    /// <summary>One lies inside and the other out, with only the door between them.</summary>
    bool Threshold(Slick a, Slick b) { var o = B(a.In >= 0 ? a.In : b.In); return a.Level == 0 && b.Level == 0 && Vector2.Distance(o.DoorOut, new(a.X, a.Y)) < 2.2f; }
    public float HeatAt(Building b, float x, float y, int level) { if (b.Blaze is not { } z) return 0; var q = b.ToLocal(x, y); return z.Heat[z.At(Math.Clamp(level, 0, z.Levels), Math.Clamp((int)q.X, 0, z.NU - 1), Math.Clamp((int)q.Y, 0, z.NV - 1))]; }

    // ------------------------------------------------------------------ houses

    [JsonIgnore] float[] _heat0 = new float[1024];
    void StepHouses(float dt)
    {
        if (Ablaze.Count == 0) return; 
        foreach (var id in Ablaze.ToArray())
        {
            var b = B(id); if (b?.Blaze is not { } z) { Ablaze.Remove(id); continue; } StepHouse(b, z, dt); z.Gnaw += dt; if (z.Gnaw >= 4 + (id & 7) * 0.12f) { if (z.Hot > 0) Gnaw(b, z, z.Gnaw); z.Gnaw = 0; } if (z.Hot > 0) { z.Worst = Math.Max(z.Worst, z.Hot); Catching(b, z, dt); Inmates(b, z, dt); }
            else if (!Warm(z)) { Ablaze.Remove(id); if (z.Out < 0) { z.Out = Time; Quenched(b, z); } }
        }
    }
    static bool Warm(Blaze z) { foreach (var h in z.Heat) if (h > 0.02f) return true; return false; }
    void StepHouse(Building b, Blaze z, float dt)
    {
        var n = z.Heat.Length; if (_heat0.Length < n) _heat0 = new float[n]; var old = _heat0; Array.Copy(z.Heat, old, n); var rain = RainAt(b.Center.X, b.Center.Y); int nu = z.NU, nv = z.NV, per = nu * nv; z.Wet = MathF.Max(0, z.Wet - dt * 0.006f); var damp = (1 - 0.35f * rain) * (1 - z.Wet) * (Snow[CIdx(b.Center.X, b.Center.Y)] > 0.3f ? 0.85f : 1); z.Hot = 0;
        for (var l = 0; l <= z.Levels; l++) for (var j = 0; j < nv; j++) for (var i = 0; i < nu; i++)
        {
            var c = (l * nv + j) * nu + i; var h = old[c]; var fuel = z.Fuel[c]; if (fuel <= 0) { z.Heat[c] = MathF.Max(0, h - dt * 0.05f); continue; }
            float N(int k) => MathF.Max(0, old[k] - 0.4f); var sum = (i > 0 ? N(c - 1) : 0) + (i < nu - 1 ? N(c + 1) : 0) + (j > 0 ? N(c - nu) : 0) + (j < nv - 1 ? N(c + nu) : 0) + (l > 0 ? N(c - per) * 2.3f : 0) + (l < z.Levels ? N(c + per) * 0.35f : 0);
            if (h >= 0.5f) { h += (1 - h) * 0.12f * dt - (l == z.Levels ? rain * 0.055f * dt : 0); z.Fuel[c] = fuel - dt * h / 82; if (h >= 0.5f) z.Hot++; } else h = MathF.Max(0, h - 0.010f * dt); h += sum * 0.072f * dt * damp; z.Heat[c] = Math.Min(1, h);
        }
        if (b.Ruined) return; if (z.Hot > 7 && b.Stock[(int)G.Kerosene] is > 0 and var cans) { Use(b.Stock, G.Kerosene, cans); for (var k = 0; k < Math.Min(24, 3 + cans); k++) z.Heat[R.I(per)] = 1; Emit(Fxk.Boom, b.Center.X, b.Center.Y, b.Z + 1.5f, 0.3f); }
        if (z.Hot > 9 && b.Stock[(int)G.Dynamite] + b.Stock[(int)G.Charge] * 4 is > 0 and var sticks && R.Chance(0.15f * dt)) { Use(b.Stock, G.Dynamite, b.Stock[(int)G.Dynamite]); Use(b.Stock, G.Charge, b.Stock[(int)G.Charge]); Explode(new(b.Center.X, b.Center.Y, b.Z + Shell.Floor + 0.6f), b.Id, 0, Math.Min(4, 0.7f + 0.35f * MathF.Sqrt(sticks)), z.By); }
        if (z.Hot > 5) foreach (var g in Goods.Rounds) if (b.Stock[(int)g] > 0 && R.Chance(0.12f * dt)) { Use(b.Stock, g, Math.Min(b.Stock[(int)g], R.I(1, 9))); Emit(Fxk.Crack, b.Center.X + R.F(-2, 2), b.Center.Y + R.F(-2, 2), b.Z + 1.5f, 1); }
    }
    /// <summary>The fire gnaws at the boards and at what holds them up, and at whatever is kept in the house.</summary>
    void Gnaw(Building b, Blaze z, float minutes)
    {
        z.Char += minutes; if (b.Ruined) return; var f = FabricOf(b); var h = b.Harm; var was = f.Fallen; for (var l = 0; l <= z.Levels; l++) for (var j = 0; j < z.NV; j++) for (var i = 0; i < z.NU; i++) if (z.Heat[z.At(l, i, j)] is > 0.6f and var heat) f.Singe(i, j, l, minutes * 0.36f * heat);
        f.Singed(); var n = f.Fallen - was; if (n > 0) { h.Heap += n * 0.3f; h.Heaped += n * 0.3f; foreach (var d in f.Dropped.Take(3)) { var at = b.ToWorld(d.X, d.Y); Emit(Fxk.Crumble, at.X, at.Y, b.Z + d.Z, 0.15f, 0); } f.Dropped.Clear(); _shaky.Add(b.Id); } h.Day = Day; if (z.By >= 0) h.By = z.By; Loosen(b); Changed(b);
        var wins = Shell.Windows(b); for (var i = 0; i < wins.Count; i++) { if (h.Of(i) is { Out: true }) continue; var w = wins[i]; var q = Shell.On(b, w.Side, w.A, -0.5f); if (w.Level < z.Levels && z.Heat[z.At(w.Level, Math.Clamp((int)q.X, 0, z.NU - 1), Math.Clamp((int)q.Y, 0, z.NV - 1))] > 0.8f && R.Chance(0.5f)) Smash(b, i, false); }
        if (z.Heat[z.At(0, Math.Clamp((int)b.DoorU, 0, z.NU - 1), 0)] > 0.7f && h.Door > 0) { h.Door -= minutes * 0.02f; if (h.Door <= 0) BurstDoor(b, false); }
        var part = minutes * 0.012f * z.Hot / z.Heat.Length * 6; for (var g = 0; g < Goods.N; g++) if (b.Stock[g] > 0 && Flammable((G)g)) { var k = b.Stock[g] * part; var m = (int)k; if (R.Chance(k - m)) m++; if (m > 0) Use(b.Stock, (G)g, Math.Min(m, b.Stock[g])); }
    }
    /// <summary>What is close to a burning house gets hot too: its neighbours, above all with the wind, the grass and the trees.</summary>
    void Catching(Building b, Blaze z, float dt)
    {
        var power = Math.Min(1.3f, z.Hot / 60f) * (b.Ruined ? 0.35f : 1); var at = b.Center; foreach (var o in BuildingsNear(at.X, at.Y, MathF.Max(b.WX, b.WY) / 2f + 11).ToList())
        {
            if (o == b || !Burns(o) || o.Blaze is { Hot: > 12 }) continue; float gx = MathF.Max(0, MathF.Max(o.X0 - (b.X0 + b.WX), b.X0 - (o.X0 + o.WX))), gy = MathF.Max(0, MathF.Max(o.Y0 - (b.Y0 + b.WY), b.Y0 - (o.Y0 + o.WY))); var gap = MathF.Sqrt(gx * gx + gy * gy); if (gap > 10) continue; var d = o.Center - at; var fan = Math.Clamp(Fanned(d.X, d.Y, 0.24f), 0.3f, 3.2f);
            var near = o.ToLocal(Math.Clamp(at.X, o.X0, o.X0 + o.WX), Math.Clamp(at.Y, o.Y0, o.Y0 + o.WY)); var seat = (int)(Time / 40) + b.Id; var u = near.X + (Mx.Hash01(seat, o.Id, 3) - 0.5f) * 3; var v = near.Y + (Mx.Hash01(seat, o.Id, 4) - 0.5f) * 3; var roof = Mx.Hash01(seat, o.Id, 5) < 0.55f; Warm(o, roof ? o.Spec.Levels : (int)(Mx.Hash01(seat, o.Id, 6) * o.Spec.Levels), (int)MathF.Floor(u), (int)MathF.Floor(v), dt * 0.042f * power * fan / (1 + gap * gap / 6) * (Timber(o) ? 1 : roof ? 0.6f : 0.12f) * (1 - 0.6f * RainAt(at.X, at.Y)), z.By);
        }
        if (R.Chance(dt * 0.6f * power)) { var a = R.F(0, MathF.Tau); var r = MathF.Max(b.WX, b.WY) * 0.5f + R.F(0, 2.5f); Ignite(at.X + MathF.Cos(a) * r, at.Y + MathF.Sin(a) * r, z.By); } if (R.Chance(dt * 0.1f * power)) foreach (var t in TreesNear(at.X, at.Y, MathF.Max(b.WX, b.WY) * 0.6f + 3)) if (R.Chance(0.1f * (0.2f + Dry(t.X, t.Y)))) Torch(t, z.By);
        if (Sky.Wind > 2.5f && !b.Ruined && R.Chance(dt * 0.05f * power * (Sky.Wind - 2))) { var q = at + Vector2.Normalize(new(Sky.WindX, Sky.WindY)) * R.F(8, 8 + Sky.Wind * 6) + new Vector2(R.F(-5, 5), R.F(-5, 5)); if (!InMap((int)q.X, (int)q.Y)) return; if (BuildingAt(q.X, q.Y) is { } o && o != b) { var u = o.ToLocal(q.X, q.Y); Warm(o, o.Spec.Levels, (int)u.X, (int)u.Y, 0.3f * (1 - o.Blaze?.Wet ?? 1), z.By); } else if (R.Chance(Dry(q.X, q.Y))) Ignite(q.X, q.Y, z.By); }
    }
    /// <summary>Smoke, heat, and people who have to get out.</summary>
    void Inmates(Building b, Blaze z, float dt)
    {
        var full = z.Hot / (float)z.Heat.Length; if (z.Hot >= 7 && !b.Ruined && !(b.Harm?.Unfit ?? false)) { z.Told = true; Empty(b, "is on fire", true); if (b.Kind == BKind.Sheriff) foreach (var q in People) if (q.Alive && q.JailAt == b.Id && q.JailUntil > Time) { q.JailUntil = -1; q.JailAt = -1; q.Plan.Clear(); if (q.IsPlayer) using (As(q)) Toast("They have opened the cells. Get out!"); } }
        foreach (var p in PeopleNear(b.Center.X, b.Center.Y, MathF.Max(b.W, b.D) + 1).ToList())
        {
            if (!p.Alive || p.In != b.Id) continue; var here = HeatAt(b, p.X, p.Y, p.Level); var smoke = Mx.Smooth(0.05f, 0.45f, full) * (p.Level > 0 ? 1.6f : 1); if (here > 0.6f && p.Aflame <= 0 && R.Chance(dt * (p.Soaked > 0 ? 2 : 0.22f))) Alight(p, 6, z.By); if (here > 0.6f) Scald(p, dt * 3.2f, z.By); if (smoke > 0.1f) Scald(p, dt * 1.7f * smoke, z.By, "choked in the smoke");
            if (p.IsPlayer || !p.Alive || p.JailUntil > Time) continue; if (p.Pose == Pose.Sleep) { if (R.Chance(dt * (0.05f + full * 1.2f))) p.Plan.Clear(); else continue; } if (p.Doing != "getting out of the fire" && (z.Hot > 2 || R.Chance(dt * 0.2f)) && !(p.Plan.Count > 0 && p.Plan[0].K == Step.Douse)) { AbortHauls(p); z.Seen = true; if (R.Chance(0.4f)) Say(p, R.Pick(Cries), 4); Do(p, "getting out of the fire", Go(b.Front + new Vector2(R.F(-3, 3), R.F(0, 3)), true), Wait(R.F(3, 9))); }
        }
    }
    static readonly string[] Cries = ["Fire!", "Fire! Everybody out!", "She's burning!", "Get out! Get out!", "Fetch water!"];
    void Quenched(Building b, Blaze z)
    {
        if (b.Ruined || z.Worst < 1) { if (z.Worst < 1) b.Blaze = null; return; } var h = HarmOf(b); h.Day = Day; if (b.Harm.F is { } f) { f.Stir = Math.Max(f.Stir, 2); _shaky.Add(b.Id); } Thank(b, z); if (z.Worst < 3) return; var saved = z.Buckets > 0; Happen(Ev.Fire, $"The fire at {NameOf(b)}{(T(b.Town) is { } t ? $" in {t.Name}" : "")} is out. {(saved ? $"It took {Math.Max(1, z.Buckets)} buckets of water" : "It burned until there was nothing left to feed it")}.", 0.5f, b.Center.X, b.Center.Y, -1, b.Owner, b.Id, b.Town);
    }

    // ------------------------------------------------------------------ people and beasts

    /// <summary>Whom a death by fire is laid to: only somebody who was seen setting it.</summary>
    int Blame(int by) => by >= 0 && Events.TakeLast(400).Any(e => e.Kind == Ev.Fire && e.Who == by && e.Witnesses > 0 && !e.Masked && Time - e.Time < 1440) ? by : -1;
    void Scald(Person p, float dmg, int by, string how = "burned to death") { if (!p.Alive || Resting(p)) return; var last = p.Health - dmg <= 0; if (!last && p.Gesture == Gest.Flinch && Time - p.GestureAt < 1.2) { p.Health -= dmg; return; } var who = last ? Blame(by) : -1; Hurt(p, dmg, who, who >= 0 ? "was burned to death" : how); }
    void StepAflame(float dt)
    {
        if (_aflame.Count == 0) return; foreach (var id in _aflame.ToArray())
        {
            var p = P(id); if (p == null || p.Aflame <= 0) { _aflame.Remove(id); continue; } using var served = p.IsPlayer ? As(p) : ByWhom(p.FireBy, p.X, p.Y); var rolling = p.Pose == Pose.Crouch && (p.IsPlayer ? Busy == Act.Roll : p.Plan.Count > 0 && p.Plan[0].Text == "roll"); p.Aflame -= dt * (p.In < 0 && WaterD[Idx(p.X, p.Y)] > 0 ? 40 : rolling ? p.Aflame > 7 ? 3 : 5 : 1 + (p.In < 0 ? RainAt(p.X, p.Y) * 2 : 0)); if (p.Aflame <= 0) { p.Aflame = 0; p.Cloth = MathF.Max(0.1f, p.Cloth - 0.5f); _aflame.Remove(id); if (p.IsPlayer) Toast("You are out. It hurts."); continue; }
            if (!p.Alive) continue; Scald(p, dt * (p.Aflame > 7 ? 13 : 4.6f), p.FireBy); if (R.Chance(dt * 0.25f)) { if (p.In < 0) Ignite(p.X, p.Y, p.FireBy); else if (B(p.In) is { } b) { var q = b.ToLocal(p.X, p.Y); Warm(b, p.Level, (int)q.X, (int)q.Y, 0.12f, p.FireBy); } } if (p.IsPlayer || !p.Alive) continue;
            if (p.Doing != "on fire") { AbortHauls(p); if (p.Riding >= 0) Dismount(p); if (p.Driving >= 0) LeaveWagon(p); var a = R.F(0, MathF.Tau); var to = p.Pos + new Vector2(MathF.Cos(a), MathF.Sin(a)) * R.F(5, 11); var roll = p.In < 0 || true; Do(p, "on fire", p.In >= 0 ? Go(B(p.In).Front, true) : new PlanStep(Step.Go) { X = Math.Clamp(to.X, 4, S - 5), Y = Math.Clamp(to.Y, 4, S - 5), Run = true }, Wait(roll ? 5 : 1, Pose.Crouch, "roll")); Emit(Fxk.Scream, p.X, p.Y, p.Female ? 1 : 0); }
        }
    }
    (Vector2 at, float d)? Flare(float x, float y, float r)
    {
        int cx = (int)(x / CS), cy = (int)(y / CS), k = (int)(r / CS) + 1; var any = false; for (var j = Math.Max(0, cy - k); j <= Math.Min(CN - 1, cy + k) && !any; j++) for (var i = Math.Max(0, cx - k); i <= Math.Min(CN - 1, cx + k); i++) if (HotCell[j * CRow + i] > 0) { any = true; break; } if (!any) return null;
        var bd = r; Vector2 best = default; var x0 = (int)x; var y0 = (int)y; var n = (int)r; for (var j = -n; j <= n; j++) for (var i = -n; i <= n; i++) if (InMap(x0 + i, y0 + j) && Lit[(y0 + j) * Row + x0 + i] != 0) { var d = MathF.Sqrt((x0 + i + 0.5f - x) * (x0 + i + 0.5f - x) + (y0 + j + 0.5f - y) * (y0 + j + 0.5f - y)); if (d < bd) { bd = d; best = new(x0 + i + 0.5f, y0 + j + 0.5f); } } foreach (var t in TreesNear(x, y, r)) if (t.Fire > 0 && Vector2.Distance(new(t.X, t.Y), new(x, y)) is var e && e < bd) { bd = e; best = new(t.X, t.Y); } return bd < r ? (best, bd) : null;
    }
    /// <summary>Whoever stands in the way of a fire gets out of it, on two legs or on four.</summary>
    void ShyAway(float dt)
    {
        if (Flames.Count == 0 && Torches.Count == 0) return;
        foreach (var p in People)
        {
            if (p is not { Alive: true } || p.In >= 0) continue; if (Lit[Idx(p.X, p.Y)] != 0 && p.Riding < 0 && p.Driving < 0) { Scald(p, dt * 1.6f, WildBy); if (p.Aflame <= 0 && R.Chance(dt * (p.Soaked > 0 ? 3 : 0.16f))) Alight(p, 5, WildBy); } if (p.IsPlayer || !p.Alive || p.Aflame > 0 || p.Plan.Count > 0 && p.Plan[0].K is Step.Beat or Step.Douse) continue; if (Flare(p.X, p.Y, 9) is not { } f) continue; if (p.Doing == "running from the fire" && p.Path != null) continue;
            AbortHauls(p); var d = p.Pos - f.at; d = d.LengthSquared() < 0.1f ? new(1, 0) : Vector2.Normalize(d); var w = Sky.Wind > 0.5f ? new Vector2(-Sky.WindY, Sky.WindX) / Sky.Wind : default; if (Vector2.Dot(w, d) < 0) w = -w; var q = p.Pos + Vector2.Normalize(d + w * 0.7f) * 34; int qx = (int)Math.Clamp(q.X, 4, S - 5), qy = (int)Math.Clamp(q.Y, 4, S - 5); NearestOpen(ref qx, ref qy, 6); if (R.Chance(0.3f)) Say(p, R.Pick(Cries), 3); Do(p, "running from the fire", Go(new(qx + 0.5f, qy + 0.5f), true), Wait(R.F(4, 12)));
        }
        foreach (var a in Animals) { if (a is not { Dead: false } || a.Rider >= 0) continue; if (Lit[Idx(a.X, a.Y)] != 0) { a.Health -= dt * 9; if (a.Health <= 0) { KillAnimal(a, -1); continue; } } if (a.Mood != Mood.Flee && Flare(a.X, a.Y, 13) is { } f) { if (a.Mood == Mood.Tethered) { if (f.d > 4) continue; a.Mood = Mood.Graze; } Startle(a, f.at.X, f.at.Y); a.T = MathF.Max(a.T, 9); } }
    }

    // ------------------------------------------------------------------ putting it out

    /// <summary>The public well of every town. It has been there as long as the town has, and if somebody builds on it another is dug.</summary>
    void DigWells()
    {
        foreach (var t in Towns)
        {
            if (t.WellX > 0 && BuildingAt(t.WellX, t.WellY, 0.6f) == null) continue; t.WellX = 0; for (var r = 5; r < 60 && t.WellX <= 0; r += 2) for (var k = 0; k < 24; k++) { var a = k * MathF.Tau / 24 + t.Id; int x = (int)(t.CX + MathF.Cos(a) * r), y = (int)(t.CY + MathF.Sin(a) * r); var ok = InMap(x, y); for (var j = -2; j <= 2 && ok; j++) for (var i = -2; i <= 2 && ok; i++) { var c = Idx(x + i, y + j); ok = Block[c] == 0 && WaterD[c] == 0 && (Paving[c] == 0 || Math.Max(Math.Abs(i), Math.Abs(j)) == 2) && Paving[c] != (byte)Pave.Rail; } if (!ok || BuildingAt(x, y, 2.6f) != null || t.LampX != null && Enumerable.Range(0, t.LampX.Count).Any(q => Vector2.Distance(new(t.LampX[q], t.LampY[q]), new(x, y)) < 3)) continue; t.WellX = x + 0.5f; t.WellY = y + 0.5f; Block[Idx(x, y)] |= (byte)Blk.Thing; break; }
        }
    }
    /// <summary>The nearest water to carry in a bucket: the town well, a farm's trough, or the river.</summary>
    public Vector2? WaterBy(Vector2 at, float far = 220)
    {
        Vector2? best = null; var bd = far; void Try(Vector2 q) { var d = Vector2.Distance(q, at); if (d < bd) { bd = d; best = q; } } foreach (var t in Towns) if (t.WellX > 0) Try(new(t.WellX, t.WellY)); foreach (var b in Buildings) if (b.Kind is BKind.Farm or BKind.Ranch && !b.Ruined && Vector2.Distance(b.Center, at) < bd + 12) Try(b.ToWorld(-2.5f, b.D + 1)); if (Brink(at, bd) is { } shore) Try(shore); return best;
    }
    /// <summary>Water on a burning building at this spot.</summary>
    public void Quench(Building b, int l, float u, float v, float much)
    {
        if (b.Blaze is not { } z) return; var spot = b.ToWorld(u, v); if (Slicks.Exists(s => s.Lit > 0 && s.In == b.Id && s.Level == l && Vector2.Distance(new(s.X, s.Y), spot) < 2.2f)) much *= 0.3f; /* water does little against burning oil */ for (var k = Math.Max(0, l - 1); k <= Math.Min(z.Levels, l + 1); k++) for (var j = 0; j < z.NV; j++) for (var i = 0; i < z.NU; i++) { var c = z.At(k, i, j); if (z.Heat[c] <= 0) continue; var d = MathF.Sqrt((i + 0.5f - u) * (i + 0.5f - u) + (j + 0.5f - v) * (j + 0.5f - v)) + MathF.Abs(k - l) * 1.2f; if (d < 2.6f) z.Heat[c] = MathF.Max(0, z.Heat[c] - much * (1 - d / 3.2f)); } z.Wet = MathF.Min(0.6f, z.Wet + 0.03f * much); z.Buckets++; Emit(Fxk.Splash, b.ToWorld(u, v).X, b.ToWorld(u, v).Y, b.Z + 1);
    }
    /// <summary>The part of the fire closest to somebody standing outside.</summary>
    (int l, int i, int j)? Seat(Building b, Blaze z, Vector2 from, int salt)
    {
        var q = b.ToLocal(from.X, from.Y); (int, int, int)? best = null; var bd = 1e9f; for (var l = 0; l <= z.Levels; l++) for (var j = 0; j < z.NV; j++) for (var i = 0; i < z.NU; i++) { if (z.Heat[z.At(l, i, j)] < 0.45f || z.Fuel[z.At(l, i, j)] <= 0) continue; var edge = Math.Min(Math.Min(i, z.NU - 1 - i), Math.Min(j, z.NV - 1 - j)); var d = Vector2.Distance(q, new(i + 0.5f, j + 0.5f)) + edge * 1.5f + l * 1.2f + Mx.Hash01(i * 31 + j, l, salt) * 4; if (d < bd) { bd = d; best = (l, i, j); } } return best;
    }
    /// <summary>Somebody has seen it. The bell is rung, and whoever is about comes with a bucket or a wet sack.</summary>
    void Rally()
    {
        foreach (var id in Ablaze)
        {
            var b = B(id); if (b?.Blaze is not { Hot: > 0 } z) continue; var at = b.Center; if (!z.Seen) { foreach (var q in PeopleNear(at.X, at.Y, 45 + z.Hot * 2)) if (q.Alive && !q.IsPlayer && q.Pose != Pose.Sleep && (q.In < 0 || q.In == b.Id) && R.Chance(z.Hot > 5 ? 0.7f : 0.25f)) { z.Seen = true; Say(q, "Fire!", 4); break; } if (!z.Seen) continue; }
            if (!z.Went && z.Hot >= 2) { z.Went = true; var more = Ablaze.Count(k => k != id && B(k) is { Blaze: { Went: true, Hot: > 0 } } o && Vector2.Distance(o.Center, at) < 120); if (more == 0) Happen(Ev.Fire, $"Fire! {Upper(NameOf(b))}{(T(b.Town) is { } t ? $" in {t.Name}" : "")} is burning.", 0.7f, at.X, at.Y, -1, b.Owner, b.Id, b.Town); else if (more is 2 or 5 or 10) Happen(Ev.Fire, $"The fire{(T(b.Town) is { } u ? $" in {u.Name}" : "")} is spreading. {more + 1} buildings are burning.", 0.75f, at.X, at.Y, -1, -1, b.Id, b.Town); foreach (var _ in Everyone()) if (Player is { Alive: true } me && Vector2.Distance(me.Pos, at) < 260 && !Away) Toast($"{Upper(NameOf(b))} is on fire."); }
            if (b.Ruined) continue; if (Find(b.Town, BKind.Church) is { } ch && Vector2.Distance(ch.Center, at) < 320) { if (R.Chance(0.75f)) Emit(Fxk.Bell, ch.Center.X, ch.Center.Y); } else if (R.Chance(0.5f)) Emit(Fxk.Bell, at.X, at.Y);
            var n = 0; foreach (var q in People) if (q.Alive && q.Plan.Count > 0 && q.Plan[0].K == Step.Douse && q.Plan[0].A == id) n++; var want = Math.Clamp(6 + z.Hot / 3, 7, 18); var home = T(b.Town); foreach (var q in PeopleNear(at.X, at.Y, 150).OrderBy(q => Vector2.DistanceSquared(q.Pos, at)).ToList()) { if (n >= want) break; if (!Willing(q, home)) continue; if (q.Pose == Pose.Sleep && !R.Chance(Vector2.Distance(q.Pos, at) < 70 ? 0.4f : 0.15f)) continue; n++; AbortHauls(q); if (R.Chance(0.25f)) Say(q, R.Pick(Cries), 4); if (q.Riding >= 0) Dismount(q); Do(q, "fighting the fire", new PlanStep(Step.Douse) { A = id }); }
        }
        if (Flames.Count == 0) return; var sent = 0; foreach (var b in Buildings)
        {
            if (!Burns(b) || Flare(b.Center.X, b.Center.Y, 15 + MathF.Max(b.W, b.D) / 2f) is not { } f) continue; sent += Beaters(f.at, T(b.Town)); if (sent > 12) return;
        }
        foreach (var fd in Fields) if (fd.Farm >= 0 && Flare(fd.X0 + fd.NX, fd.Y0 + fd.NY, 14 + Math.Max(fd.NX, fd.NY)) is { } f) { sent += Beaters(f.at, T(Buildings[fd.Farm].Town)); if (sent > 12) return; }
    }
    int Beaters(Vector2 at, Town home) { var n = 0; foreach (var q in PeopleNear(at.X, at.Y, 90)) if (q.Alive && q.Plan.Count > 0 && q.Plan[0].K == Step.Beat) n++; var had = n; foreach (var q in PeopleNear(at.X, at.Y, 90).ToList()) { if (n >= 9) break; if (!Willing(q, home) || q.Pose == Pose.Sleep && !R.Chance(0.2f)) continue; n++; AbortHauls(q); if (q.Riding >= 0) Dismount(q); Do(q, "beating out the grass fire", new PlanStep(Step.Beat)); } return n - had; }
    bool Willing(Person q, Town home) => q.Alive && !q.IsPlayer && q.Adult(Day) && q.Gang < 0 && q.Health > 55 && q.JailUntil < Time && q.FoeUntil < Time && q.Surrender <= 0 && q.Driving < 0 && q.Aflame <= 0 && q.Drunk < 0.6f && q.Brave > 0.22f && (home == null || q.Town == home.Id || q.Kind > 0.5f) && q.Age(Day) < 68 && !(q.Plan.Count > 0 && q.Plan[0].K is Step.Douse or Step.Beat or Step.Attack or Step.Arrest or Step.Escort or Step.BoardTrain);

    /// <summary>To the water, fill the bucket, back to the fire, and throw it. Over and over until it is out or the roof is.</summary>
    int DouseStep(Person p, PlanStep s)
    {
        var b = B(s.A); if (b?.Blaze is not { Hot: > 0 } z || b.Ruined || p.Health < 45) return 1; if (s.Way > 900) return 1;
        switch (s.C)
        {
            case 0:
            {
                if (s.Dur <= 0) { if (z.Barrel > 0) { z.Barrel--; s.Dur = 2; } else if (WaterBy(p.Pos) is { } w) { s.Dur = 1; s.X = w.X; s.Y = w.Y; } else return 1; } var to = s.Dur > 1.5f ? b.ToWorld(b.W + 0.8f, 1.2f) : new Vector2(s.X, s.Y); var near = s.Dur > 1.5f ? 2.2f : 2.4f; if (Vector2.Distance(p.Pos, to) > near || p.In >= 0) { s.T = 0; s.Way += Dt; var d = p.In < 0 && (p.Pos - to).LengthSquared() > 0.1f ? Vector2.Normalize(p.Pos - to) * 1.4f : default; var r = Travel(p, -1, 0, to + d, true); return r < 0 ? 1 : 0; } s.C = 1; s.T = 0; return 0;
            }
            case 1: p.Pose = Pose.Crouch; if (s.T < 1.4f) return 0; Emit(Fxk.Splash, p.X, p.Y, HeightAt(p.X, p.Y) + 0.4f); s.C = 2; s.T = 0; s.Dur = 0; return 0;
            case 2:
            {
                if (Seat(b, z, p.Pos, p.Id) is not { } f) { s.C = 0; return z.Hot > 0 ? 0 : 1; } var u = new Vector2(f.i + 0.5f, f.j + 0.5f); float l = u.X, r0 = b.W - u.X, fr = u.Y, bk = b.D - u.Y; var m = MathF.Min(MathF.Min(l, r0), MathF.Min(fr, bk)); var o = 2.4f + 0.9f * Mx.Hash01(p.Id, 5, 5); var q = m == l ? new Vector2(-o, u.Y) : m == r0 ? new(b.W + o, u.Y) : m == fr ? new(u.X, -o - (b.Spec.Porch ? 1.5f : 0)) : new(u.X, b.D + o); q += new Vector2(Mx.Hash01(p.Id, 1, 6) - 0.5f, Mx.Hash01(p.Id, 2, 6) - 0.5f) * 1.6f; var to = b.ToWorld(q.X, q.Y); int tx = (int)to.X, ty = (int)to.Y; NearestOpen(ref tx, ref ty, 4); to = new(tx + 0.5f, ty + 0.5f); if (Vector2.Distance(p.Pos, to) > 1.6f && Vector2.Distance(p.Pos, b.ToWorld(u.X, u.Y)) > 3.4f) { s.T = 0; s.Way += Dt; return Travel(p, -1, 0, to, true) < 0 ? 1 : 0; } s.C = 3; s.T = 0; var face = b.ToWorld(u.X, u.Y) - p.Pos; p.Dir = MathF.Atan2(face.Y, face.X); s.B = z.At(f.l, f.i, f.j); Gesture(p, Gest.Shout, 0.8f); return 0;
            }
            default: p.Pose = Pose.Punch; if (s.T < 0.7f) return 0; { var per = z.NU * z.NV; Quench(b, s.B / per, s.B % per % z.NU + 0.5f, s.B % per / z.NU + 0.5f, 0.62f); foreach (var o in BuildingsNear(b.Center.X, b.Center.Y, MathF.Max(b.WX, b.WY) / 2f + 7)) if (o != b && o.Blaze is { Hot: 0 } y) { for (var i = 0; i < y.Heat.Length; i++) y.Heat[i] *= 0.8f; y.Wet = MathF.Min(0.7f, y.Wet + 0.05f); } } s.C = 0; s.T = 0; s.Dur = 0; if (P(b.Owner) is { Alive: true } own && own != p) own.With(p.Id).Like = MathF.Min(1, own.LikeOf(p.Id) + 0.01f); return 0;
        }
    }
    /// <summary>With a wet sack or a shovel against the edge of a grass fire.</summary>
    int BeatStep(Person p, PlanStep s)
    {
        if (p.Health < 50 || s.Way > 400) return 1; if (s.C == 0) { if (Flare(p.X, p.Y, 26) is not { } f) return 1; s.X = f.at.X; s.Y = f.at.Y; s.C = 1; s.T = 0; } var at = new Vector2(s.X, s.Y); if (Vector2.Distance(p.Pos, at) > 1.7f || p.In >= 0) { s.T = 0; s.Way += Dt; var d = Vector2.Normalize(p.Pos - at) * 1.2f; var r = Travel(p, -1, 0, at + d, true); if (r != 0) s.C = 0; return r < 0 ? 1 : 0; }
        p.Pose = Pose.Chop; p.Dir = MathF.Atan2(at.Y - p.Y, at.X - p.X); if (s.T < 1.1f) return 0; Stamp(at, 1.5f); Emit(Fxk.Thud, at.X, at.Y, HeightAt(at.X, at.Y), 0.2f); s.C = 0; s.T = 0; return 0;
    }
    /// <summary>Beats out what burns on the ground round this spot.</summary>
    public int Stamp(Vector2 at, float r) { var n = 0; for (var i = Flames.Count - 1; i >= 0; i--) { var c = Flames[i].C; if (Vector2.DistanceSquared(new(Xo(c) + 0.5f, Yo(c) + 0.5f), at) > r * r) continue; Burned(c, 170); Flames[i] = Flames[^1]; Flames.RemoveAt(Flames.Count - 1); n++; } foreach (var t in TreesNear(at.X, at.Y, r)) if (t.Fire is > 0 and < 0.15f) { t.Fire = 0; Torches.Remove(t.Id); HotCell[CIdx(t.X, t.Y)]--; n++; } if (n > 0 && Flames.Count == 0 && Torches.Count == 0) WildOver(); return n; }

    // ------------------------------------------------------------------ how fires begin without anybody meaning it, and how the black goes away

    void DayFire()
    {
        DigWells(); if (_anyBurnt) { var any = false; foreach (var p in Patches) { var here = false; var warm = Sky.Temp + p.Warm > 6; for (var i = 0; i < p.C.Length; i++) { ref var v = ref p.C[i].Scorch; if (v == 0) continue; if (v < 255) { var less = warm ? 4 + (int)(12 * p.W[(i >> 10) << 2 | i >> 4 & 3].Moist) : 1; v = (byte)Math.Max(0, v - less); } here = true; } if (here) { any = true; Spoil(p); } } _anyBurnt = any; }
        // a lamp knocked over, a stove left too hot, a chimney nobody swept
        if (Day > 3) foreach (var b in Buildings) if (Burns(b) && (b.Lit || b.Burns) && b.Blaze == null && !Ours(b.Owner) && R.Chance(b.Burns ? 1 / 3400f : 1 / 6000f)) { var who = b; Accident(b); break; }
    }
    void Accident(Building b) { var l = R.I(b.Spec.Levels); var at = PlanOf(b).Items.Where(f => f.Kind is Furn.Stove or Furn.Lantern or Furn.Table && f.Level == l).ToList(); var (u, v) = at.Count > 0 && R.Pick(at) is { } q ? (q.U, q.V) : (R.F(1, b.W - 1), R.F(1, b.D - 1)); Enkindle(b, u, v, l, -1); }
    /// <summary>Sparks from the smokestack of a passing engine are what sets most prairies on fire.</summary>
    void Sparks(float x, float y) { if (R.Chance(0.0012f * Dry(x, y))) { var a = R.F(0, MathF.Tau); Ignite(x + MathF.Cos(a) * R.F(3, 7), y + MathF.Sin(a) * R.F(3, 7), -1); } }
}
