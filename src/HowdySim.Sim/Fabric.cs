using System.Numerics;

namespace HowdySim.Sim;

/// <summary>A hole or dent: which wall, how far along, how high, how wide.</summary>
public struct Mark { public byte Side; public float A, Z, R; }

/// <summary>One window that is no longer whole. The holes are places where something went through the glass.</summary>
public sealed class Pane { public int Win; public bool Out, NoSash; public List<Mark> Holes = new(); public int Seed; }

/// <summary>What has happened to a building. A sound one has none of this.</summary>
public sealed class Harm
{
    public List<Pane> Panes = new(); public List<Mark> Marks = new(); public float Door = 1, High = 1; // strength left in the front door and the balcony door
    public byte[] Cells; public int By = -1, Day, Mend = -1; public float Heap, Heaped; public bool Unfit, Told; public float[] Fit; // rubble still lying about, and how much there was
    [System.Text.Json.Serialization.JsonIgnore] public Fabric F; [System.Text.Json.Serialization.JsonIgnore] public int Version; [System.Text.Json.Serialization.JsonIgnore] public double When = -99;
    /// <summary>How high the rubble lies, in half metres over the plot and three metres round it. Worked out again from the pieces after loading.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public float[] Pile;
    public Pane Of(int win) { foreach (var p in Panes) if (p.Win == win) return p; return null; }
}

/// <summary>
/// The bones of one building: boards, studs, bricks, floors and rafters in cells of about forty centimetres, with how
/// much each can still take and what it rests on. The outer skin gives way first, then the frame. Whatever has nothing
/// left under it comes down, a little at a time, and if too little is left standing on one floor the rest follows.
/// Only buildings that have been damaged have one.
/// </summary>
public sealed partial class Fabric
{
    public const int Rows = 10; public const float RowH = World.LevelH / Rows; const byte None = 255, FloorCover = 8, RoofCover = 6;
    public readonly Building B; public readonly int NU, NV, Ring, Levels, FU, FV, Walls0; public readonly float CU, CV, W, D, Top; public readonly bool Mass, Logs, HasFront, HasPorch, Balcony;
    /// <summary>What every cell can still take: 0 is gone, 255 was never there.</summary>
    public readonly byte[] Skin, Frame, Lining, Floor, Roof, Front, Deck, Awning, Post; public readonly float[] Posts; public readonly List<Win> Wins;
    /// <summary>Set whenever something has shifted, until everything has come to rest.</summary>
    public int Stir; public int Version, Fallen; public readonly List<(Vector3 at, float power)> Kicks = new(); public readonly List<Vector3> Dropped = new();
    readonly byte[][] _all; readonly bool[] _carry, _plate, _hold; readonly int[] _whole; readonly bool[] _failing; readonly Rng _r;

    public Fabric(Building b)
    {
        B = b; W = b.W; D = b.D; Levels = b.Spec.Levels; NU = (int)MathF.Round(W / 0.4f); NV = (int)MathF.Round(D / 0.4f); CU = W / NU; CV = D / NV; Ring = 2 * (NU + NV); FU = b.W * 2; FV = b.D * 2; Top = Shell.Top(b); _r = new Rng(b.Seed ^ 0x7E57);
        var s = b.Spec; Logs = s.Walls == Walls.Log; Mass = s.Walls is Walls.Brick or Walls.Stone or Walls.Adobe || Logs; HasFront = s.Roof == HowdySim.Sim.Roof.FalseFront; HasPorch = s.Porch; Balcony = Shell.Balcony(b); Wins = Shell.Windows(b); Walls0 = Ring * Rows * Levels;
        Skin = new byte[Walls0]; Frame = new byte[Walls0]; Lining = new byte[Walls0]; Floor = new byte[FU * FV * Levels]; Roof = new byte[FU * FV]; Front = new byte[HasFront ? NU : 0]; Posts = HasPorch ? Shell.Posts(b) : []; Deck = new byte[HasPorch ? NU : 0]; Awning = new byte[HasPorch ? NU : 0]; Post = new byte[Posts.Length];
        _all = [Skin, Frame, Lining, Floor, Roof, Front, Deck, Awning, Post]; _carry = new bool[Ring * Levels]; _plate = new bool[Ring * Levels]; _hold = new bool[Walls0]; _whole = new int[Levels]; _failing = new bool[Levels];
        byte skin = (byte)(s.Walls switch { Walls.Brick => 46, Walls.Stone => 70, Walls.Log => 48, Walls.Adobe => 36, _ => 12 }); var (dw, dh, _, _) = Shell.DoorOf(b);
        for (var l = 0; l < Levels; l++) for (var c = 0; c < Ring; c++)
        {
            var (side, a) = Along(c); for (var k = 0; k < Rows; k++)
            {
                var z = Shell.Floor + l * World.LevelH + (k + 0.5f) * RowH; var i = At(l, c, k); var open = side == 0 && (l == 0 && MathF.Abs(a - b.DoorU) < dw / 2 && z < Shell.Floor + dh || l == 1 && Balcony && MathF.Abs(a - Shell.BalcU) < Shell.BalcW / 2 && z < Shell.Floor + World.LevelH + Shell.BalcH);
                if (!open) foreach (var w in Wins) if (w.Side == side && MathF.Abs(a - w.A) < w.W / 2 && z > w.Z && z < w.Z + w.H) { open = true; break; }
                Skin[i] = open ? None : skin; Lining[i] = open ? None : (byte)9; Frame[i] = open || Mass ? None : (byte)34;
            }
        }
        for (var l = 0; l < Levels; l++) for (var j = 0; j < FV; j++) for (var i = 0; i < FU; i++) { float u = (i + 0.5f) / 2, v = (j + 0.5f) / 2; Floor[(l * FV + j) * FU + i] = l > 0 && u < 1.5f && v > D - 5 && v < D - 1.5f ? None : (byte)17; }
        Array.Fill(Roof, (byte)14); Array.Fill(Front, (byte)13); Array.Fill(Deck, (byte)16); Array.Fill(Awning, (byte)13); Array.Fill(Post, (byte)22); Weigh(); for (var l = 0; l < Levels; l++) { var n = 0; for (var c = 0; c < Ring; c++) if (_carry[l * Ring + c]) n++; _whole[l] = Math.Max(1, n); } _firm = new float[Levels * 4]; for (var l = 0; l < Levels; l++) for (var side = 0; side < 4; side++) _firm[l * 4 + side] = Support(l, side);
    }

    // ------------------------------------------------------------------ where things are

    public int At(int level, int col, int row) => (level * Ring + col) * Rows + row;
    /// <summary>The columns run round the outside in one ring, so that a corner holds both its walls.</summary>
    public int Col(int side, float a) { var n = (side & 1) == 0 ? NU : NV; var i = Math.Clamp((int)(a / ((side & 1) == 0 ? CU : CV)), 0, n - 1); return side switch { 0 => i, 1 => NU + i, 2 => NU + NV + (NU - 1 - i), _ => 2 * NU + NV + (NV - 1 - i) }; }
    public (int side, float a) Along(int c) { if (c < NU) return (0, (c + 0.5f) * CU); c -= NU; if (c < NV) return (1, (c + 0.5f) * CV); c -= NV; if (c < NU) return (2, (NU - 1 - c + 0.5f) * CU); c -= NU; return (3, (NV - 1 - c + 0.5f) * CV); }
    Vector3 WallAt(int c, int l, int k, float o) { var (s, a) = Along(c); var q = Shell.On(B, s, a, o); return new(q.X, q.Y, Shell.Floor + l * World.LevelH + (k + 0.5f) * RowH); }
    public int Plan(float u, float v) => Math.Clamp((int)(v * 2), 0, FV - 1) * FU + Math.Clamp((int)(u * 2), 0, FU - 1);
    public float RoofZ(float u, float v) => Shell.RoofZ(B, u, v);

    /// <summary>Is whatever was built at this spot gone? The spot is in the building's own measure; height counts from the ground it stands on.</summary>
    /// <param name="cover">ask about the boards and shingles on top, which go before the joists and rafters below them</param>
    public bool Gone(Vector3 p, bool cover = false)
    {
        float u = p.X, v = p.Y, z = p.Z; float o = -v; var side = 0; if (u - W > o) { o = u - W; side = 1; } if (v - D > o) { o = v - D; side = 2; } if (-u > o) { o = -u; side = 3; }
        if (z > Top - 0.05f || z > Top - 0.75f && o > 0.10f && !(HasPorch && side == 0 && o > 0.9f))
        {
            if (o > 1.3f) return false; if (HasFront && v < 0.36f && z > Top - 0.06f) return Front[Math.Clamp((int)(u / CU), 0, NU - 1)] == 0;
            if (B.Spec.Roof == Sim.Roof.Flat && o > -0.36f) { var c = Col(side, (side & 1) == 0 ? u : v); return Skin[At(Levels - 1, c, Rows - 1)] == 0 || !_plate[(Levels - 1) * Ring + c]; }
            return Roof[Plan(u, v)] < (cover ? RoofCover : 1);
        }
        if (o > 0.3f && side == 0 && HasPorch && v > -Shell.PorchDepth(B.Kind) - 0.6f)
        {
            var i = Math.Clamp((int)(u / CU), 0, NU - 1); var zr = Balcony ? 3.1f : 2.75f; if (z < 0.22f) return Deck[i] == 0; if (z > zr) return Awning[i] == 0;
            if (Posts.Length == 0) return false; var best = 0; for (var n = 1; n < Posts.Length; n++) if (MathF.Abs(Posts[n] - u) < MathF.Abs(Posts[best] - u)) best = n; return Post[best] == 0;
        }
        if (o > 1.2f || z < Shell.Floor - 0.02f) return false;
        if (o > -0.34f)
        {
            var l = Math.Clamp((int)((z - Shell.Floor) / World.LevelH), 0, Levels - 1); var k = Math.Clamp((int)((z - Shell.Floor - l * World.LevelH) / RowH), 0, Rows - 1); var c = Col(side, (side & 1) == 0 ? u : v); var arr = o > -0.06f ? Skin : o < -0.142f ? Lining : Mass ? Skin : Frame;
            return Near(arr, l, c, k) == 0;
        }
        var f = Math.Clamp((int)((z - Shell.Floor + 0.40f) / World.LevelH), 0, Levels - 1); return Floor[f * FU * FV + Plan(u, v)] < (cover ? FloorCover : 1);
    }
    /// <summary>Is there a piece of this floor here to land on? The hole for the stairs is not one.</summary>
    public bool Slab(int level, float u, float v) => Floor[level * FU * FV + Plan(u, v)] is not (0 or None);
    /// <summary>Does anything of the wall still stand in the way here? Doorways and windows do not count.</summary>
    public bool Solid(int side, float a, float z) { if (z < Shell.Floor || z >= Top) return false; var l = (int)((z - Shell.Floor) / World.LevelH); var i = At(l, Col(side, a), Math.Clamp((int)((z - Shell.Floor - l * World.LevelH) / RowH), 0, Rows - 1)); return Skin[i] is not (0 or None) || Lining[i] is not (0 or None); }
    /// <summary>The cell here, or the closest real one beside an opening, which is what a window frame is nailed to.</summary>
    byte Near(byte[] arr, int l, int c, int k)
    {
        var x = arr[At(l, c, k)]; if (x != None) return x; for (var d = 1; d < 8; d++) { foreach (var q in stackalloc int[] { -d, d }) { x = arr[At(l, (c + q + Ring) % Ring, k)]; if (x != None) return x; if (k + q >= 0 && k + q < Rows) { x = arr[At(l, c, k + q)]; if (x != None) return x; } } } return 1;
    }
    /// <summary>Is everything between these two corners still whole? A quick answer for parts far from any damage.</summary>
    public bool Sound(Vector3 a, Vector3 b)
    {
        if (_low.X > _high.X) return true; return b.X < _low.X - 0.6f || b.Y < _low.Y - 0.6f || b.Z < _low.Z - 0.6f || a.X > _high.X + 0.6f || a.Y > _high.Y + 0.6f || a.Z > _high.Z + 0.6f;
    }
    Vector3 _low = new(1e9f), _high = new(-1e9f); void Spread(Vector3 p) { _low = Vector3.Min(_low, p); _high = Vector3.Max(_high, p); }
    /// <summary>Works out afresh how far the damage reaches, for instance after repairs.</summary>
    public void Measure()
    {
        _low = new(1e9f); _high = new(-1e9f); for (var l = 0; l < Levels; l++) for (var c = 0; c < Ring; c++) for (var k = 0; k < Rows; k++) { var i = At(l, c, k); if (Skin[i] == 0 || Frame[i] == 0 || Lining[i] == 0) Spread(WallAt(c, l, k, 0)); }
        for (var i = 0; i < Floor.Length; i++) if (Floor[i] < FloorCover) { var n = i % (FU * FV); Spread(new(n % FU / 2f, n / FU / 2f, Shell.Floor + i / (FU * FV) * World.LevelH)); } for (var i = 0; i < Roof.Length; i++) if (Roof[i] < RoofCover) { float u = i % FU / 2f, v = i / FU / 2f; Spread(new(u, v, RoofZ(u, v))); Spread(new(u, v, Top - 0.3f)); if (u < 1) Spread(new(-0.6f, v, Top - 0.3f)); if (u > W - 1) Spread(new(W + 0.6f, v, Top - 0.3f)); Spread(new(u, v, RoofZ(u, v) + 5)); }
        for (var i = 0; i < NU; i++) { var u = (i + 0.5f) * CU; if (HasFront && Front[i] == 0) { Spread(new(u, 0, Top)); Spread(new(u, -0.3f, Top + 2.8f)); } if (HasPorch && (Deck[i] == 0 || Awning[i] == 0)) { Spread(new(u, 0, 0)); Spread(new(u, -3.6f, 4.8f)); } } for (var i = 0; i < Post.Length; i++) if (Post[i] == 0) { Spread(new(Posts[i] - 2, -3.6f, 0)); Spread(new(Posts[i] + 2, 0, 3.4f)); }
    }

    // ------------------------------------------------------------------ what it can take

    bool Wear(byte[] arr, int i, float dmg, Vector3 at)
    {
        var x = arr[i]; if (x is 0 or None) return false; dmg *= 0.72f + _r.F() * 0.56f; if (dmg < 0.5f) return false; if (dmg < x) { arr[i] = (byte)(x - dmg); return false; } arr[i] = 0; Fallen++; Dropped.Add(at); return true;
    }
    /// <summary>An explosion at a spot in the building's own measure. Skin goes first, then what holds it up.</summary>
    public void Blast(Vector3 p, float power)
    {
        var was = Fallen; float Hit(Vector3 q) => 62 * power / (0.45f + Vector3.DistanceSquared(p, q));
        for (var l = 0; l < Levels; l++) for (var c = 0; c < Ring; c++) for (var k = 0; k < Rows; k++) { var i = At(l, c, k); var q = WallAt(c, l, k, -0.08f); var d = Hit(q); if (d < 1) continue; Wear(Skin, i, d, q); Wear(Lining, i, d, q); Wear(Frame, i, d, q); }
        for (var i = 0; i < Floor.Length; i++) { var n = i % (FU * FV); var q = new Vector3((n % FU + 0.5f) / 2, (n / FU + 0.5f) / 2, Shell.Floor - 0.05f + i / (FU * FV) * World.LevelH); Wear(Floor, i, Hit(q), q); } for (var i = 0; i < Roof.Length; i++) { float u = (i % FU + 0.5f) / 2, v = (i / FU + 0.5f) / 2; var q = new Vector3(u, v, RoofZ(u, v)); Wear(Roof, i, Hit(q), q); }
        for (var i = 0; i < NU; i++) { var u = (i + 0.5f) * CU; if (HasFront) { var q = new Vector3(u, 0, Top + 0.6f); Wear(Front, i, Hit(q), q); } if (!HasPorch) continue; var v = Math.Clamp(p.Y, -Shell.PorchDepth(B.Kind), -0.2f); var dq = new Vector3(u, v, 0.1f); Wear(Deck, i, Hit(dq), dq); dq.Z = Balcony ? 3.3f : 3.1f; Wear(Awning, i, Hit(dq), dq); } for (var i = 0; i < Post.Length; i++) { var q = new Vector3(Posts[i], -Shell.PorchDepth(B.Kind) + 0.15f, 1.3f); Wear(Post, i, Hit(q), q); }
        Kicks.Add((p, power)); if (Kicks.Count > 30) Kicks.RemoveAt(0); Stir = 12; Version++; Measure();
    }
    /// <summary>Fire on one square metre of a floor, or of the roof when <paramref name="l"/> is above the last one. It eats boards, studs, joists and shingles, but not brick or stone.</summary>
    public void Singe(int u, int v, int l, float dmg)
    {
        var was = Fallen; var top = l >= Levels; void Plane(byte[] arr, int plane, float d) { for (var j = 0; j < 2; j++) for (var i = 0; i < 2; i++) { var n = Math.Min(FV - 1, v * 2 + j) * FU + Math.Min(FU - 1, u * 2 + i); Wear(arr, plane * FU * FV + n, d, new((n % FU + 0.5f) / 2, (n / FU + 0.5f) / 2, arr == Roof ? RoofZ((n % FU + 0.5f) / 2, (n / FU + 0.5f) / 2) : Shell.Floor + plane * World.LevelH - 0.05f)); } }
        if (top) Plane(Roof, 0, dmg); else { Plane(Floor, l, dmg * 0.55f); if (l + 1 < Levels) Plane(Floor, l + 1, dmg * 1.05f); else Plane(Roof, 0, dmg * 0.6f); }
        if (!top) for (var side = 0; side < 4; side++)
        {
            if (side == 0 ? v > 0 : side == 1 ? u < B.W - 1 : side == 2 ? v < B.D - 1 : u > 0) continue; var a0 = (side & 1) == 0 ? u : v; var len = (side & 1) == 0 ? NU : NV; var step = (side & 1) == 0 ? CU : CV; for (var a = a0 + step / 2; a < a0 + 1; a += step) { var c = Col(side, a); for (var k = 0; k < Rows; k++) { var i = At(l, c, k); var q = WallAt(c, l, k, -0.08f); var d = dmg * (0.75f + 0.05f * k); if (!Mass || Logs) Wear(Skin, i, d * (Logs ? 1.7f : 0.95f), q); Wear(Lining, i, d * 1.1f, q); Wear(Frame, i, d * 1.45f, q); } }
        }
        if (v == 0) for (var a = u + CU / 2; a < u + 1; a += CU) { var i = Math.Clamp((int)(a / CU), 0, NU - 1); if (top && HasFront) Wear(Front, i, dmg, new(a, 0, Top + 0.6f)); if (HasPorch && l == 0) { Wear(Awning, i, dmg * 0.8f, new(a, -1, 3.1f)); Wear(Deck, i, dmg * 0.6f, new(a, -1, 0.1f)); for (var n = 0; n < Posts.Length; n++) if (MathF.Abs(Posts[n] - a) < 0.5f) Wear(Post, n, dmg * 0.5f, new(Posts[n], -1.5f, 1.2f)); } }
        if (Fallen > was) { Version++; _burnt = true; }
    }
    bool _burnt;
    /// <summary>After a round of burning: lets what has lost its hold come down.</summary>
    public void Singed() { if (!_burnt) return; _burnt = false; Stir = Math.Max(Stir, 12); Measure(); }
    /// <summary>One blow at a spot on a wall, from an axe or a boot. Returns whether something broke off.</summary>
    public bool Chop(int side, float a, float z, float dmg, bool inside)
    {
        var l = Math.Clamp((int)((z - Shell.Floor) / World.LevelH), 0, Levels - 1); var k = Math.Clamp((int)((z - Shell.Floor - l * World.LevelH) / RowH), 0, Rows - 1); var c = Col(side, a); var broke = false;
        for (var dk = -1; dk <= 1; dk++) for (var dc = -1; dc <= 1; dc++)
        {
            var kk = k + dk; if (kk < 0 || kk >= Rows) continue; var i = At(l, (c + dc + Ring) % Ring, kk); var q = WallAt((c + dc + Ring) % Ring, l, kk, -0.08f); var d = dmg * (dk == 0 && dc == 0 ? 1 : 0.45f); byte[][] order = inside ? [Lining, Frame, Skin] : [Skin, Frame, Lining];
            foreach (var arr in order) { if (arr[i] is 0 or None) continue; broke |= Wear(arr, i, d, q); break; }
        }
        Kicks.Add((new Vector3(Shell.On(B, side, a, inside ? -0.6f : 0.6f), z), 0.04f)); if (broke) { Stir = 12; Version++; Measure(); } return broke;
    }

    // ------------------------------------------------------------------ what holds what

    bool Stands(byte x) => x != 0;
    /// <summary>Finds which posts and stretches of wall still carry what is above them.</summary>
    void Weigh()
    {
        for (var l = 0; l < Levels; l++)
        {
            var off = l * Ring; bool Base(int c) => l == 0 || _plate[off - Ring + c];
            if (Mass) for (var k = 0; k < Rows; k++)
            {
                for (var c = 0; c < Ring; c++) { var i = At(l, c, k); var ok = false; if (Skin[i] is not (0 or None)) { if (k == 0) ok = Base(c); else { var reach = Logs ? 3 : 1; for (var q = -reach; q <= reach && !ok; q++) ok = _hold[At(l, (c + q + Ring) % Ring, k - 1)]; } } _hold[i] = ok; }
                for (var c = 0; c < Ring; c++) { var i = At(l, c, k); if (Skin[i] != None) continue; for (var q = 1; q < 12 && !_hold[i]; q++) { foreach (var e in stackalloc int[] { -q, q }) { var n = At(l, (c + e + Ring) % Ring, k); if (Skin[n] is not (0 or None) && _hold[n]) _hold[i] = true; } } } // a lintel rests on what stands beside the opening
            }
            for (var c = 0; c < Ring; c++) { var full = Base(c); var open = false; for (var k = 0; k < Rows && full; k++) { var i = At(l, c, k); var x = Mass ? Skin[i] : Frame[i]; if (x == None) open = true; else if (x == 0 || Mass && !_hold[i]) full = false; } _carry[off + c] = full && !open; }
            for (var c = 0; c < Ring; c++) { int a = 99, b = 99; for (var q = 0; q < 12; q++) { if (a == 99 && _carry[off + (c - q + Ring) % Ring]) a = q; if (b == 99 && _carry[off + (c + q) % Ring]) b = q; } _plate[off + c] = a + b <= 11 || Math.Min(a, b) <= 3; }
            if (!Mass) for (var c = 0; c < Ring; c++)
            {
                var up = Base(c); for (var k = 0; k < Rows; k++) { var i = At(l, c, k); up &= Stands(Frame[i]); _hold[i] = up && Frame[i] != None; } var down = _plate[off + c]; for (var k = Rows - 1; k >= 0; k--) { var i = At(l, c, k); down &= Stands(Frame[i]) && Frame[i] != None; _hold[i] |= down; }
            }
        }
    }

    bool Drop(byte[] arr, int i, Vector3 at, float chance) { if (arr[i] is 0 or None || !_r.Chance(chance)) return false; arr[i] = 0; Fallen++; Dropped.Add(at); return true; }

    /// <summary>One moment of coming down. Call it ten times a second while <see cref="Stir"/> is above zero.</summary>
    public bool Settle()
    {
        if (Stir <= 0) return false; var was = Fallen; Weigh(); if (Leaning) { Topple(); Stir = Math.Max(Stir, 12); } else { Tip(); if (Leaning) Stir = 12; }
        for (var l = 0; l < Levels; l++)
        {
            if (Rides(l)) continue; var off = l * Ring; var n = 0; for (var c = 0; c < Ring; c++) if (_carry[off + c]) n++; if (!_failing[l] && Above(l) && (n < _whole[l] * (Mass ? 0.36f : 0.40f) || !(Mass && !Logs && B.Blaze != null) && Share(l + 1 < Levels ? Count(Floor, (l + 1) * FU * FV, (l + 2) * FU * FV) : Count(Roof)) > 0.62f)) _failing[l] = true; // too few are left and they buckle, or nothing ties the tops of the walls together any more. Brick that has only been burnt out stands on by its own weight
            if (_failing[l] && n > 0 && !(Leaning && LeanL <= l)) for (var c = 0; c < Ring; c++) if (_r.Chance(0.16f)) { var k = _r.I(Rows); var i = At(l, c, k); var q = WallAt(c, l, k, -0.08f); if (Mass) { for (var e = 0; e < 3; e++) Drop(Skin, At(l, c, Math.Min(Rows - 1, k + e)), q, 1); } else Drop(Frame, i, q, 1); }
            for (var c = 0; c < Ring; c++) for (var k = 0; k < Rows; k++)
            {
                var i = At(l, c, k); var q = WallAt(c, l, k, -0.08f);
                if (Mass) { if (!_hold[i] && Skin[i] is not (0 or None)) Drop(Skin, i, q, 0.3f); if (Lining[i] is not (0 or None) && (Skin[i] == 0 || !_plate[off + c] && _failing[l])) Drop(Lining, i, q, 0.5f); continue; }
                if (!_hold[i]) Drop(Frame, i, q, 0.3f); if (Skin[i] is 0 or None && Lining[i] is 0 or None) continue; var held = false; for (var dc = -2; dc <= 2 && !held; dc++) for (var dk = -1; dk <= 1 && !held; dk++) { if (k + dk is < 0 or >= Rows) continue; var m = At(l, (c + dc + Ring) % Ring, k + dk); held = Frame[m] is not (0 or None) && _hold[m]; }
                if (!held) { Drop(Skin, i, q, 0.45f); Drop(Lining, i, q, 0.45f); }
            }
            if (l + 1 < Levels && !Rides(l + 1)) Span(Floor, (l + 1) * FU * FV, l, (u, v) => Shell.Floor + (l + 1) * World.LevelH);
        }
        if (!Leaning) Rafters(); var top = (Levels - 1) * Ring; for (var i = 0; i < Front.Length && !Leaning; i++) if (!_plate[top + i] || Skin[At(Levels - 1, i, Rows - 1)] == 0) Drop(Front, i, new((i + 0.5f) * CU, 0, Top + 0.6f), 0.5f);
        for (var i = 0; i < Awning.Length; i++)
        {
            var u = (i + 0.5f) * CU; var near = Posts.Length == 0; for (var n = 0; n < Posts.Length; n++) near |= Post[n] != 0 && MathF.Abs(Posts[n] - u) < 3.4f; var wall = _plate[i] && (Balcony || Skin[At(0, i, Rows - 1)] != 0); if (!near || !wall) Drop(Awning, i, new(u, -1, 3.1f), 0.5f);
        }
        for (var n = 0; n < Post.Length; n++) { var d = Math.Clamp((int)(Posts[n] / CU), 0, NU - 1); if (Deck[d] == 0) Drop(Post, n, new(Posts[n], -2, 1.5f), 0.6f); else { var any = false; for (var i = Math.Max(0, d - 3); i <= Math.Min(NU - 1, d + 3); i++) any |= Awning[i] != 0; if (!any) Drop(Post, n, new(Posts[n], -2, 1.5f), 0.08f); } }
        if (Fallen == was) Stir--; else { Stir = 10; Version++; Measure(); } return Fallen != was;
    }
    /// <summary>Floors and flat roofs: joists from one side wall to the other, held at both ends or for a short way from one.</summary>
    void Span(byte[] arr, int off, int l, Func<float, float, float> z)
    {
        for (var j = 0; j < FV; j++)
        {
            var v = (j + 0.5f) / 2; bool lo = _plate[l * Ring + Col(3, v)], hi = _plate[l * Ring + Col(1, v)]; int a = 0, b = 0, row = off + j * FU; while (a < FU && arr[row + a] != 0) a++; if (a == FU && lo && hi) continue; while (b < FU && arr[row + FU - 1 - b] != 0) b++;
            var reach = 4 + (int)(Mx.Hash01(j, B.Id, 3) * 4); for (var i = 0; i < FU; i++) { if (lo && i < Math.Min(a, reach) || hi && FU - 1 - i < Math.Min(b, reach)) continue; var u = (i + 0.5f) / 2; Drop(arr, row + i, new(u, v, z(u, v)), 0.4f); }
        }
    }
    void Rafters()
    {
        var l = Levels - 1; var kind = B.Spec.Roof; if (kind is Sim.Roof.Flat or Sim.Roof.Shed) { Span(Roof, 0, l, RoofZ); return; }
        var alongU = kind == Sim.Roof.Gable && Shell.RidgeAlongU(B); var hip = kind == Sim.Roof.Hip;
        for (var j = 0; j < FV; j++) for (var i = 0; i < FU; i++)
        {
            var c = j * FU + i; if (Roof[c] == 0) continue; float u = (i + 0.5f) / 2, v = (j + 0.5f) / 2; int side, deep; if (hip) { float a = u, b = W - u, e = v, f = D - v, m = MathF.Min(MathF.Min(a, b), MathF.Min(e, f)); side = m == a ? 3 : m == b ? 1 : m == e ? 0 : 2; deep = (int)(m * 2); } else if (alongU) { side = v < D / 2 ? 0 : 2; deep = side == 0 ? j : FV - 1 - j; } else { side = u < W / 2 ? 3 : 1; deep = side == 3 ? i : FU - 1 - i; }
            var held = _plate[l * Ring + Col(side, (side & 1) == 0 ? u : v)]; var (di, dj) = side switch { 0 => (0, -1), 1 => (1, 0), 2 => (0, 1), _ => (-1, 0) }; for (var q = 1; q <= deep && held; q++) held = Roof[(j + dj * q) * FU + i + di * q] != 0;
            if (held && deep > 4 + (int)(Mx.Hash01(i + j * 31, B.Id, 9) * 3) && !hip) { var across = alongU ? (FV - 1 - j) * FU + i : j * FU + FU - 1 - i; held = Roof[across] != 0; } // a rafter leans on the one opposite
            if (!held) Drop(Roof, c, new(u, v, RoofZ(u, v)), 0.4f);
        }
    }

    // ------------------------------------------------------------------ using it

    /// <summary>Is there a hole in the wall here that a person can walk through?</summary>
    public bool Through(int side, float a, int level)
    {
        if (level >= Levels) return false; foreach (var d in stackalloc float[] { -0.24f, 0, 0.24f }) { var c = Col(side, Math.Clamp(a + d, 0.05f, Shell.Len(B, side) - 0.05f)); for (var k = 1; k < 6; k++) { var i = At(level, c, k); if (Skin[i] is not (0 or None) || Lining[i] is not (0 or None) || Frame[i] is not (0 or None)) return false; } } return true;
    }
    public bool Clear(int side, float a, float z) { if (z < Shell.Floor || z >= Top) return false; var l = (int)((z - Shell.Floor) / World.LevelH); var i = At(l, Col(side, a), Math.Clamp((int)((z - Shell.Floor - l * World.LevelH) / RowH), 0, Rows - 1)); return Skin[i] == 0 && Lining[i] is 0 or None && Frame[i] is 0 or None; }
    public bool HasFloor(int level, float u, float v) => v < 0 ? Awning.Length == 0 || Awning[Math.Clamp((int)(u / CU), 0, NU - 1)] != 0 : level <= 0 || Floor[level * FU * FV + Plan(u, v)] != 0;
    public bool HasRoof(float u, float v) => Roof[Plan(u, v)] != 0;

    static (int lost, int all) Count(byte[] a, int from = 0, int to = -1) { int lost = 0, all = 0; if (to < 0) to = a.Length; for (var i = from; i < to; i++) { if (a[i] == None) continue; all++; if (a[i] == 0) lost++; } return (lost, Math.Max(1, all)); }
    static float Share((int lost, int all) x) => x.lost / (float)x.all;
    /// <summary>How much is gone, from 0 to 1: of the walls, the frame, the floors above the ground and the roof.</summary>
    public (float skin, float frame, float floor, float roof) Lost => (Share(Count(Skin)), Share(Count(Mass ? Skin : Frame)), Levels > 1 ? Share(Count(Floor, FU * FV)) : 0, Share(Count(Roof)));
    public float Wrecked { get { var (s, f, g, r) = Lost; return Math.Max(f, Math.Max(g, (r + s) / 2)); } }
    public int LostCells { get { var n = 0; foreach (var a in _all) n += Count(a).lost; foreach (var x in Floor) if (x is > 0 and < FloorCover) n++; foreach (var x in Roof) if (x is > 0 and < RoofCover) n++; return n; } }

    /// <summary>Puts back this many lost pieces, from the bottom up and the frame before the boards, the way it is built.</summary>
    public void Restore(int n)
    {
        if (n <= 0) return; void Put(byte[] a, int i, byte full) { if (n > 0 && a[i] < (a == Floor ? FloorCover : a == Roof ? RoofCover : 1)) { a[i] = full; n--; } } byte skin = (byte)(Logs ? 48 : Mass ? B.Spec.Walls == Walls.Stone ? 70 : 46 : 12); Array.Clear(_failing); if (!Leaning) { LeanL = -1; LeanA = LeanR = 0; }
        var per = FU * FV; for (var l = 0; l < Levels; l++) { for (var i = l * per; i < (l + 1) * per; i++) Put(Floor, i, 17); for (var k = 0; k < Rows; k++) for (var c = 0; c < Ring; c++) { if (!Mass) Put(Frame, At(l, c, k), 34); else Put(Skin, At(l, c, k), skin); } }
        for (var i = 0; i < Roof.Length; i++) Put(Roof, i, 14); for (var l = 0; l < Levels; l++) for (var k = 0; k < Rows; k++) for (var c = 0; c < Ring; c++) { Put(Skin, At(l, c, k), skin); Put(Lining, At(l, c, k), 9); }
        for (var i = 0; i < Front.Length; i++) Put(Front, i, 13); for (var i = 0; i < Deck.Length; i++) Put(Deck, i, 16); for (var i = 0; i < Post.Length; i++) Put(Post, i, 22); for (var i = 0; i < Awning.Length; i++) Put(Awning, i, 13); Weigh(); Version++; Measure();
    }

    public byte[] Pack() { var n = 0; foreach (var a in _all) n += a.Length; var r = new byte[n]; n = 0; foreach (var a in _all) { a.CopyTo(r, n); n += a.Length; } return r; }
    public static Fabric Unpack(Building b, byte[] data) { var f = new Fabric(b); var n = 0; foreach (var a in f._all) n += a.Length; if (data == null || data.Length != n) return f; n = 0; foreach (var a in f._all) { Array.Copy(data, n, a, 0, a.Length); n += a.Length; } f.Stir = 12; f.Weigh(); f.Measure(); return f; }
}
