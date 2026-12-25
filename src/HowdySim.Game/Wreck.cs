using System.Numerics;
using System.Runtime.InteropServices;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>
/// Pieces of houses in the air. Every one is a rigid box with its own weight, spin and corners that strike the ground,
/// the floors and each other's heap. Once a piece lies still it is handed to the world as rubble and costs nothing more.
/// </summary>
public sealed partial class Wreck
{
    struct Bod { public Vector3 P, V, W, H, I; public Quaternion Q; public float R, Still, Age, Drag, High; public uint C; public short B; }

    Bod[] _a = new Bod[1024]; int _n; World _w; readonly int[] _unit; readonly List<(int m, Inst i, Vector3 p, float s)> _rest = new(); int _seen = -1; float _left; readonly Random _x = new(11);
    const int Most = 4200; const float H = 1 / 60f;
    public int Active => _n; public int Resting => _rest.Count; public double Ms;
    /// <summary>How many pieces may still be set loose before the rest is laid down at once.</summary>
    public int Room => Most - _n;

    public Wreck(int[] units) { _unit = units; }
    /// <summary>One broken piece of every material, one metre long each way, to be stretched to size.</summary>
    public static int[] Units(Renderer r)
    {
        var _unit = new int[96]; const int White = 0xFFFFFF; static Vector3 V(float x, float y, float z) => new(x, y, z);
        for (var i = 0; i < 32; i++)
        {
            var m = (Mat)i; _unit[i] = m switch
            {
                Mat.Siding or Mat.Boards or Mat.Floor or Mat.Plain or Mat.Shingle => r.Add(b => { b.Use(White, m).Box(-0.44f, -0.5f, -0.5f, 0.43f, 0.5f, 0.5f); foreach (var (y0, y1, e) in new[] { (-0.5f, -0.1f, 0.5f), (-0.05f, 0.28f, 0.47f), (0.22f, 0.5f, 0.5f) }) { b.Hull(V(0.43f, y0, -0.5f), V(0.43f, y1, -0.5f), V(0.43f, y1, 0.5f), V(0.43f, y0, 0.5f), V(e, (y0 + y1) / 2, -0.2f), V(e, (y0 + y1) / 2, -0.2f), V(e, (y0 + y1) / 2, 0.2f), V(e, (y0 + y1) / 2, 0.2f)); b.Hull(V(-0.44f, -y0, -0.5f), V(-0.44f, -y1, -0.5f), V(-0.44f, -y1, 0.5f), V(-0.44f, -y0, 0.5f), V(-e, -(y0 + y1) / 2, -0.2f), V(-e, -(y0 + y1) / 2, -0.2f), V(-e, -(y0 + y1) / 2, 0.2f), V(-e, -(y0 + y1) / 2, 0.2f)); } }),
                Mat.Brick => r.Add(b => { b.Use(White, m).Box(-0.5f, -0.5f, -0.5f, 0.36f, 0.02f, 0.5f).Box(-0.34f, -0.02f, -0.5f, 0.5f, 0.5f, 0.5f); }), Mat.Stone => r.Add(b => { b.Use(White, m).Taper(0, 0, -0.5f, 0.5f, 0.8f, 1, 1, 0.8f, 0.03f, -0.04f); }),
                Mat.Glass => r.Add(b => { b.Use(White, m).Hull(V(-0.5f, -0.4f, -0.5f), V(0.5f, -0.5f, -0.5f), V(0.1f, 0.5f, -0.5f), V(-0.2f, 0.35f, -0.5f), V(-0.5f, -0.4f, 0.5f), V(0.5f, -0.5f, 0.5f), V(0.1f, 0.5f, 0.5f), V(-0.2f, 0.35f, 0.5f)); }),
                Mat.Plaster or Mat.Paper or Mat.Earth => r.Add(b => { b.Use(White, m).Hull(V(-0.5f, -0.3f, -0.5f), V(0.42f, -0.5f, -0.5f), V(0.5f, 0.34f, -0.5f), V(-0.36f, 0.5f, -0.5f), V(-0.5f, -0.3f, 0.5f), V(0.42f, -0.5f, 0.5f), V(0.5f, 0.34f, 0.5f), V(-0.36f, 0.5f, 0.5f)); }),
                Mat.Log => r.Add(b => b.Use(White, m).Rod(V(-0.5f, 0, 0), V(0.5f, 0, 0), 0.5f, 0.5f, 7)), _ => r.Add(b => b.Use(White, m).Box(-0.5f, -0.5f, -0.5f, 0.5f, 0.5f, 0.5f)),
            };
        }
        // further away a plain board does: first one that still throws a shadow, then one that does not
        for (var i = 32; i < 96; i++) { var m = (Mat)(i & 31); _unit[i] = r.Add(b => { if (m == Mat.Log) b.Use(White, m).Rod(V(-0.5f, 0, 0), V(0.5f, 0, 0), 0.5f, 0.5f, 4); else b.Use(White, m).Box(-0.5f, -0.5f, -0.5f, 0.5f, 0.5f, 0.5f); }, i < 64); }
        return _unit;
    }
    /// <summary>Which model of a piece to draw when it is this long and the picture is this wide, or none when it would hardly be a dot.</summary>
    static int Model(int mat, float size, float zoom, bool flying) => size * 460 / zoom < (flying ? 1.6f : 2.6f) ? -1 : zoom < (flying ? 13 : 8) && size > 0.12f ? mat : size > (zoom < 16 ? 0.35f : 0.6f) ? mat + 32 : mat + 64;
    public void Load(World w) { _w = w; _n = 0; _seen = -1; _rest.Clear(); w.Packing = Freeze; }
    /// <summary>When the game is saved, whatever is in the air is written down where it would land.</summary>
    void Freeze() { for (var i = 0; i < _n; i++) Lay(_a[i].P, _a[i].H, _a[i].C, _a[i].B, 0); _n = 0; }

    public void Throw(Vector3 p, Vector3 half, Quaternion q, uint c, int b, Vector3 v, Vector3 w)
    {
        if (_n >= Most) { Lay(p, half, c, b, 0.4f); return; } if (_n == _a.Length) Array.Resize(ref _a, _n * 2); half = Vector3.Max(half, new(0.006f)); var g = Vector3.Max(half, new(0.05f)); g *= g; var flat = MathF.Min(half.X, MathF.Min(half.Y, half.Z));
        _a[_n++] = new Bod { P = p, Q = q, H = half, V = v, W = w, I = new(3 / (g.Y + g.Z), 3 / (g.X + g.Z), 3 / (g.X + g.Y)), R = half.Length(), Drag = Math.Clamp(0.012f / flat, 0.03f, 0.9f), C = c, B = (short)b, High = p.Z };
    }
    /// <summary>Puts a piece on the ground without letting it fall, for what came down while nobody was looking.</summary>
    public void Lay(Vector3 p, Vector3 half, uint c, int b, float spread)
    {
        p.X += (_x.NextSingle() * 2 - 1) * spread; p.Y += (_x.NextSingle() * 2 - 1) * spread; var o = b >= 0 ? _w.B(b) : null; var z = Under(o, p.X, p.Y, p.Z + 0.1f); var thin = half.X <= half.Y && half.X <= half.Z ? 0 : half.Y <= half.Z ? 1 : 2; var t = half[thin]; var q = Quaternion.CreateFromYawPitchRoll(0, (_x.NextSingle() - 0.5f) * 0.35f, 0) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, _x.NextSingle() * MathF.Tau); if (thin == 0) q *= Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2); else if (thin == 1) q *= Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2); Rest(new(p.X, p.Y, z + t + 0.02f), half, Quaternion.Normalize(q), c, b);
    }
    void Rest(Vector3 p, Vector3 h, Quaternion q, uint c, int b) { ushort U(float f) => (ushort)Math.Clamp((int)(f * 500 + 0.5f), 1, 65535); var s = new Scrap { X = p.X, Y = p.Y, Z = p.Z, Q = World.PackQ(q), C = c, HX = U(h.X), HY = U(h.Y), HZ = U(h.Z), B = (short)b }; var v = _w.RubbleVersion; _w.Rest(s); if (v == _w.RubbleVersion && _seen == v) _rest.Add(Show(s)); }

    (int, Inst, Vector3, float) Show(in Scrap s) => ((int)(s.C >> 24 & 31), Pose(new(s.X, s.Y, s.Z), World.OpenQ(s.Q), new Vector3(s.HX, s.HY, s.HZ) * 0.002f, s.C, s.Q), new(s.X, s.Y, s.Z), Math.Max(s.HX, Math.Max(s.HY, s.HZ)) * 0.004f);
    static Inst Pose(Vector3 p, Quaternion q, Vector3 h, uint c, uint id) { var x = Vector3.Transform(Vector3.UnitX, q) * (h.X * 2); var y = Vector3.Transform(Vector3.UnitY, q) * (h.Y * 2); var z = Vector3.Transform(Vector3.UnitZ, q) * (h.Z * 2); return new Inst { M0 = new(x.X, y.X, z.X, p.X), M1 = new(x.Y, y.Y, z.Y, p.Y), M2 = new(x.Z, y.Z, z.Z, p.Z), Tint = c & 0xFFFFFF, Fade = 1, Id = (id % 97 + 1) / 200f }; } // no alpha in the tint: the shader then measures boards and bricks in metres, not in lengths of the piece

    // ------------------------------------------------------------------ what there is to land on

    /// <summary>The highest thing under this spot that a piece starting at height z could lie on.</summary>
    float Under(Building b, float x, float y, float z)
    {
        x = Math.Clamp(x, 1, World.S - 2); y = Math.Clamp(y, 1, World.S - 2); var g = _w.HeightAt(x, y); if (b?.Harm == null) return g; var q = b.ToLocal(x, y); if (b.Harm.F is not { } f) { if (q.X < 0 || q.Y < 0 || q.X > b.W || q.Y > b.D) return g; for (var l = b.Spec.Levels - 1; l > 0; l--) if (z > b.Z + Shell.Floor + l * World.LevelH - 0.12f) return b.Z + Shell.Floor + l * World.LevelH; return b.Z + Shell.Floor + World.PileAt(b, q); } if (q.X < -3.4f || q.Y < -3.4f || q.X > b.W + 3.4f || q.Y > b.D + 3.4f) return g;
        if (q.X > 0 && q.Y > 0 && q.X < b.W && q.Y < b.D)
        {
            if (!b.Ruined) { if (z > b.Z + f.Top - 0.2f && f.HasRoof(q.X, q.Y)) { var r = b.Z + f.RoofZ(q.X, q.Y) + 0.1f; if (z > r - 0.35f) return r; } } for (var l = f.Levels - 1; l > 0; l--) { var s = b.Z + Shell.Floor + l * World.LevelH; if (z > s - 0.12f && f.Slab(l, q.X, q.Y)) return s; }
            g = MathF.Max(g, b.Z + Shell.Floor);
        }
        else if (f.HasPorch && q.Y < 0 && q.Y > -Shell.PorchDepth(b.Kind) && q.X > 0 && q.X < b.W) { var i = Math.Clamp((int)(q.X / f.CU), 0, f.NU - 1); if (f.Awning[i] != 0) { var s = b.Z + (f.Balcony ? Shell.Floor + World.LevelH : 3.0f + 0.5f * (1 + q.Y / Shell.PorchDepth(b.Kind))); if (z > s - 0.15f) return s; } if (f.Deck[i] != 0) g = MathF.Max(g, b.Z + 0.18f); }
        return g + World.PileAt(b, q);
    }

    // ------------------------------------------------------------------ falling

    public void Step(float dt)
    {
        if (_n == 0) { _left = 0; Ms = 0; return; } var t0 = System.Diagnostics.Stopwatch.GetTimestamp(); _left = MathF.Min(_left + dt, H * 3); while (_left >= H) { _left -= H; Move(); } Ms = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
    }
    void Move()
    {
        // each piece only looks at the world, never at the others, so the work can be shared out
        if (_n > 500) Parallel.For(0, (_n + 255) / 256, Share); else for (var i = 0; i < _n; i++) Fly(ref _a[i]); for (var i = _n - 1; i >= 0; i--) { ref var b = ref _a[i]; if (b.Still < 0.22f && b.Age < 14) continue; var c = b; _a[i] = _a[--_n]; Rest(c.P, c.H, c.Q, c.C, c.B); }
    }
    void Share(int k) { for (var i = k * 256; i < Math.Min(_n, k * 256 + 256); i++) Fly(ref _a[i]); }

    static readonly Vector3[] Corner = [new(-1, -1, -1), new(1, 1, 1), new(1, -1, -1), new(-1, 1, 1), new(-1, 1, -1), new(1, -1, 1), new(1, 1, -1), new(-1, -1, 1)];
    void Fly(ref Bod b)
    {
        b.Age += H; var own = b.B >= 0 ? _w.Buildings[b.B] : null; var was = b.P; b.V.Z -= 9.81f * H; b.V *= 1 - b.Drag * H * MathF.Min(6, b.V.Length()) * 0.25f; b.P += b.V * H; var w = b.W.Length(); if (w > 24) { b.W *= 24 / w; w = 24; } if (w > 1e-4f) b.Q = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(b.W / w, w * H) * b.Q); // the newer turn comes after the older one
        if (own != null) Walls(ref b, own, was); if (!float.IsFinite(b.P.X + b.P.Y + b.P.Z)) { b.P = was; b.V = b.W = default; b.Still = 1; return; }
        var under = Under(own, b.P.X, b.P.Y, b.P.Z + 0.05f); if (b.P.Z - b.R > under + 0.25f) { b.Still = 0; return; }

        var ux = Vector3.Transform(Vector3.UnitX, b.Q); var uy = Vector3.Transform(Vector3.UnitY, b.Q); var uz = Vector3.Transform(Vector3.UnitZ, b.Q); var deep = 0f; var hit = 0; var big = b.R > 0.35f;
        Vector3 Inv(Vector3 t, in Bod o) => ux * (Vector3.Dot(t, ux) * o.I.X) + uy * (Vector3.Dot(t, uy) * o.I.Y) + uz * (Vector3.Dot(t, uz) * o.I.Z);
        for (var k = 0; k < 8; k++)
        {
            var c = Corner[k]; var r = ux * (c.X * b.H.X) + uy * (c.Y * b.H.Y) + uz * (c.Z * b.H.Z); var q = b.P + r; var s = big ? Under(own, q.X, q.Y, MathF.Max(q.Z, b.P.Z) + 0.05f) : under; var d = s - q.Z; if (d < -0.004f) continue; if (d > 0.6f) continue; hit++; deep = MathF.Max(deep, d); var v = b.V + Vector3.Cross(b.W, r); if (v.Z > 0.05f) continue;
            var n = new Vector3(r.Y, -r.X, 0); var kn = 1 + Vector3.Dot(Vector3.Cross(Inv(n, b), r), Vector3.UnitZ); var jn = -v.Z * (v.Z < -1.4f ? 1.24f : 1) / kn * 0.8f; b.V.Z += jn; b.W += Inv(n * jn, b);
            var t = new Vector3(v.X, v.Y, 0); var tl = t.Length(); if (tl < 1e-3f) continue; t /= -tl; var rt = Vector3.Cross(r, t); var kt = 1 + Vector3.Dot(Vector3.Cross(Inv(rt, b), r), t); var jt = MathF.Min(tl / kt * 0.8f, 0.62f * jn + 0.004f); b.V += t * jt; b.W += Inv(rt * jt, b);
        }
        if (hit == 0) { b.Still = 0; return; } b.P.Z += MathF.Max(0, deep - 0.004f) * 0.35f; b.W *= 1 - 4.5f * H; b.V *= 1 - 0.8f * H; var slow = b.V.LengthSquared() + b.W.LengthSquared() * b.R * b.R; if (slow < 0.06f + 0.02f * b.Age && hit >= (b.Age > 4 ? 1 : 2)) b.Still += H; else b.Still = MathF.Max(0, b.Still - H * 2);
    }
    /// <summary>Walls that still stand stop what flies against them, from inside and from outside, and so do the neighbours'.</summary>
    void Walls(ref Bod b, Building own, Vector3 was)
    {
        if (!own.Ruined && own.Harm != null && b.P.Z < own.Z + Shell.Top(own))
        {
            var f = own.Harm.F;
            var p = own.ToLocal(was.X, was.Y); var q = own.ToLocal(b.P.X, b.P.Y); var i0 = p.X > 0 && p.Y > 0 && p.X < own.W && p.Y < own.D; var i1 = q.X > 0 && q.Y > 0 && q.X < own.W && q.Y < own.D;
            if (i0 != i1) { var o = i0 ? q : p; var side = o.Y <= 0 ? 0 : o.X >= own.W ? 1 : o.Y >= own.D ? 2 : 3; if (f == null || f.Solid(side, (side & 1) == 0 ? q.X : q.Y, b.P.Z - own.Z)) { b.P.X = was.X; b.P.Y = was.Y; b.V.X *= -0.25f; b.V.Y *= -0.25f; return; } }
        }
        if ((_w.Block[World.Idx(Math.Clamp(b.P.X, 1, World.S - 2), Math.Clamp(b.P.Y, 1, World.S - 2))] & (byte)Blk.Wall) == 0 || own.Contains(b.P.X, b.P.Y)) return; if (_w.BuildingAt(b.P.X, b.P.Y) is { Ruined: false } n && b.P.Z < n.Z + Shell.Top(n)) { b.P.X = was.X; b.P.Y = was.Y; b.V.X *= -0.25f; b.V.Y *= -0.25f; }
    }

    /// <summary>Rubble that lay on a floor or a roof that is no longer there starts to fall again.</summary>
    public void Wake(Building b)
    {
        if (b.Harm?.F is not { } f) return; var l = _w.Rubble; var any = false; for (var i = l.Count - 1; i >= 0; i--)
        {
            var s = l[i]; if (s.B != b.Id || s.Z < b.Z + 2.4f || _n >= Most) continue; var under = Under(b, s.X, s.Y, s.Z + 0.1f); if (s.Z - under < 0.45f) continue; l.RemoveAt(i); any = true; Throw(new(s.X, s.Y, s.Z), new Vector3(s.HX, s.HY, s.HZ) * 0.002f, World.OpenQ(s.Q), s.C, s.B, default, new(_x.NextSingle() - 0.5f, _x.NextSingle() - 0.5f, 0));
        }
        if (any) _seen = -1;
    }

    public void Draw(Renderer r, View v, float zoom)
    {
        if (_seen != _w.RubbleVersion) { _seen = _w.RubbleVersion; _rest.Clear(); foreach (var s in CollectionsMarshal.AsSpan(_w.Rubble)) _rest.Add(Show(s)); } if (zoom > 75) return;
        foreach (ref readonly var s in CollectionsMarshal.AsSpan(_rest)) if (Model(s.m, s.s, zoom, false) is >= 0 and var k && v.Sees(s.p, 1.5f)) r.Put(_unit[k], s.i); for (var i = 0; i < _n; i++) { ref var b = ref _a[i]; if (Model((int)(b.C >> 24 & 31), MathF.Max(b.H.X, MathF.Max(b.H.Y, b.H.Z)) * 2, zoom, true) is >= 0 and var k && v.Sees(b.P + b.V * _left, 2)) r.Put(_unit[k], Pose(b.P + b.V * _left, b.Q, b.H, b.C, (uint)(b.C * 31 + (uint)(b.R * 900)))); }
    }
}
