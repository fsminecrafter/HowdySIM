using System.Numerics;

namespace HowdySim.Sim;

public sealed partial class World
{
    /// <summary>Marks the ground a landmark stands on, so that nobody plans a way through it.</summary>
    void Plant(Landmark m) { var r = MarkShape.Reach(m) + 1; for (var y = MathF.Floor(m.Y - r); y <= m.Y + r; y++) for (var x = MathF.Floor(m.X - r); x <= m.X + r; x++) if (InMap((int)x, (int)y) && MarkShape.Hits(m, new(x + 0.5f, y + 0.5f), 0.72f)) Block[Idx(x, y)] |= (byte)Blk.Thing; }
    /// <summary>Whether the ground under the landmarks has been measured by their true outline. In older worlds a man could walk through the flank of a boulder.</summary>
    public bool Outlined;
    /// <summary>Worlds from before that: the rocks become solid all the way out, and whoever stands in one steps beside it.</summary>
    void Outline()
    {
        if (!Outlined) { foreach (var m in Landmarks) Plant(m); Outlined = true; foreach (var m in Landmarks) { var r = MarkShape.Reach(m) + 2; foreach (var p in PeopleNear(m.X, m.Y, r)) if (p.In < 0) { var q = MarkShape.Beside(m, p.Pos, 0.45f); p.X = p.LastX = q.X; p.Y = p.LastY = q.Y; } foreach (var a in AnimalsNear(m.X, m.Y, r)) { var q = MarkShape.Beside(m, a.Pos, 0.6f); a.X = a.LastX = q.X; a.Y = a.LastY = q.Y; } } }
        foreach (var a in Animals) if (a is { Dead: false } && a.Barn < 0 && a.Mood != Mood.Ridden) { if (!Room(a.X, a.Y, Stops(a))) GetOut(a); Settle(a, true); }
    }
    /// <summary>Rocks and ruins turn aside whoever walks into them.</summary>
    void Round(Person p, float r) { foreach (var m in Landmarks) if (MathF.Abs(m.X - p.X) < 8 && MathF.Abs(m.Y - p.Y) < 8) { var q = MarkShape.Beside(m, p.Pos, r); p.X = q.X; p.Y = q.Y; } }

    /// <summary>The head of the horse one rides stops at rocks and house walls, as the rider does. Turning toward one pushes the horse back, no faster than its head comes round, for otherwise it would leap.</summary>
    void Nose(Person p, float dir, float far, float most)
    {
        for (var n = 0; n < 4; n++)
        {
            var q = p.Pos + new Vector2(MathF.Cos(dir), MathF.Sin(dir)) * far; if (!InMap((int)q.X, (int)q.Y)) return; var to = q;
            foreach (var m in Landmarks) if (MathF.Abs(m.X - q.X) < 8 && MathF.Abs(m.Y - q.Y) < 8) to = MarkShape.Beside(m, to, 0.12f);
            bool Solid(float x, float y) => InMap((int)x, (int)y) && (Block[Idx(x, y)] & (byte)Blk.Wall) != 0;
            if (to == q && Solid(q.X, q.Y))
            {
                float fx = q.X - MathF.Floor(q.X), fy = q.Y - MathF.Floor(q.Y), best = 9; foreach (var (d, s) in stackalloc (float, Vector2)[] { (fx, new(-1, 0)), (1 - fx, new(1, 0)), (fy, new(0, -1)), (1 - fy, new(0, 1)) }) if (d < best && !Solid(q.X + s.X, q.Y + s.Y)) { best = d; to = q + s * (d + 0.01f); }
            }
            if (to == q) return; bool Free(Vector2 v) => InMap((int)v.X, (int)v.Y) && (Block[Idx(v.X, v.Y)] & (byte)(Blk.Wall | Blk.Thing | Blk.Fence)) == 0; var at = p.Pos + (to - q); if (!Free(at)) { at = p.Pos - new Vector2(MathF.Cos(dir), MathF.Sin(dir)) * ((to - q).Length() + 0.05f); if (!Free(at)) return; } var off = at - p.Pos; var l = off.Length(); if (l > most) at = p.Pos + off * (most / l); p.X = at.X; p.Y = at.Y; if ((most -= l) <= 0) return;
        }
    }

    // ------------------------------------------------------------------ beasts and what stands in their way

    static byte Stops(Animal a) => (byte)(Blk.Wall | Blk.Thing | Blk.Water | (Fauna.Of(a.Kind).Hunter ? 0 : Blk.Fence));
    bool Room(float x, float y, byte no) => x >= 2 && y >= 2 && x <= S - 3 && y <= S - 3 && !Unseen(x, y) && (Block[Idx(x, y)] & no) == 0;
    /// <summary>Whether a beast has room to stand here facing this way: its body and its head.</summary>
    bool Fits(Animal a, float x, float y, float dir, byte no) { if (!Room(x, y, no)) return false; var l = Long(a); var (s, c) = MathF.SinCos(dir); return Room(x + c * l, y + s * l, no) && (l < 0.8f || Room(x + c * l * 0.5f, y + s * l * 0.5f, no)); }
    /// <summary>Something was built or piled up where it stood. It steps out on the nearest side.</summary>
    void GetOut(Animal a)
    {
        var no = Stops(a); if (BuildingAt(a.X, a.Y) is { } b)
        {
            var q = b.ToLocal(a.X, a.Y); var l = Long(a) + 0.3f; Span<(float d, Vector2 to)> ways = [(q.X, new(-l, q.Y)), (b.W - q.X, new(b.W + l, q.Y)), (b.D - q.Y, new(q.X, b.D + l)), (q.Y + 2, new(q.X, -Shell.PorchDepth(b.Kind) - l))]; ways.Sort((x, y) => x.d.CompareTo(y.d));
            foreach (var (_, to) in ways) { var p = b.ToWorld(to.X, to.Y); if (!Room(p.X, p.Y, no)) continue; a.X = a.LastX = p.X; a.Y = a.LastY = p.Y; return; }
        }
        int x = (int)a.X, y = (int)a.Y; if (NearestOpen(ref x, ref y, 14)) { a.X = a.LastX = x + 0.5f; a.Y = a.LastY = y + 0.5f; }
    }
    /// <summary>A beast that stands still turns until neither its head nor its tail is in a wall.</summary>
    void Settle(Animal a, bool now = false)
    {
        var no = Stops(a); a.Turning = false; if (Fits(a, a.X, a.Y, a.Dir, no) && Fits(a, a.X, a.Y, a.Dir + MathF.PI, no)) return;
        for (var pass = 0; pass < 2; pass++) if (pass == 1 && Fits(a, a.X, a.Y, a.Dir, no)) return; /* no way to stand fits it from end to end, and its head is free: turning on would only make it spin */ else for (var k = 1; k <= 9; k++) for (var s = -1; s <= 1; s += 2) { var to = a.Dir + s * k * 0.35f; if (!Fits(a, a.X, a.Y, to, no) || pass == 0 && !Fits(a, a.X, a.Y, to + MathF.PI, no)) continue; a.Face = to; if (now) a.Dir = to; else a.Turning = true; return; }
        if (!now || a.Pen >= 0) return; var at = a.Pos; for (var k = 0; k < 16; k++) { var g = k * MathF.PI / 4; var q = at + new Vector2(MathF.Cos(g), MathF.Sin(g)) * (k < 8 ? 0.9f : 1.7f); if (!Room(q.X, q.Y, no)) continue; for (var n = 0; n < 9; n++) { var to = a.Dir + n * 0.35f; if (!Fits(a, q.X, q.Y, to, no)) continue; a.X = a.LastX = q.X; a.Y = a.LastY = q.Y; a.Dir = to; return; } }
    }
    /// <summary>Walks toward where it wants to be. When something is in the way it feels for the nearest way past, and then keeps to that side until it is round.</summary>
    void Walk(Animal a, float speed)
    {
        var d = new Vector2(a.TX - a.X, a.TY - a.Y); var l = d.Length(); if (l < 0.8f) { if (a.Mood != Mood.Flee) a.T = 0; return; }
        var no = Stops(a); if (!Room(a.X, a.Y, no)) { GetOut(a); return; }
        var want = MathF.Atan2(d.Y, d.X); if (a.VeerT > 0) { a.VeerT -= Dt; want = a.Veer; } var st = speed * Dt; var dir = Mx.TurnToward(a.Dir, want, Dt * 4.5f); float nx = a.X + MathF.Cos(dir) * st, ny = a.Y + MathF.Sin(dir) * st;
        if (Fits(a, nx, ny, dir, no)) { a.X = nx; a.Y = ny; a.Dir = dir; if (a.Kind is Species.Bison or Species.Cow or Species.Horse && R.Chance(0.04f)) Tread(nx, ny, 1); return; }
        want = MathF.Atan2(d.Y, d.X); if (l < Long(a) + 1.2f && a.Mood != Mood.Hunt) { a.T = 0; return; } // near enough to a place that has something standing in it
        if (a.Side == 0) a.Side = (sbyte)(R.Chance(0.5f) ? 1 : -1); var feel = MathF.Max(0.7f, st * 1.5f);
        for (var k = 1; k <= 8; k++) for (var s = 0; s < 2; s++)
        {
            var side = s == 0 ? a.Side : (sbyte)-a.Side; if (s == 1 && k < 4) continue; /* it does not change its mind about the side for a small gain */ var to = want + side * k * 0.38f; if (!Fits(a, a.X + MathF.Cos(to) * feel, a.Y + MathF.Sin(to) * feel, to, no) || !Fits(a, a.X + MathF.Cos(to) * st, a.Y + MathF.Sin(to) * st, to, no)) continue;
            a.Side = side; a.Veer = to; a.VeerT = 0.5f + MathF.Min(1.2f, 1.5f / MathF.Max(0.5f, speed)); a.Dir = Mx.TurnToward(a.Dir, to, Dt * 9); return;
        }
        a.T = 0; a.Side = 0; a.Dir = Mx.TurnToward(a.Dir, a.Dir + 2.6f, Dt * 6);
    }
    /// <summary>Where a beast is bound for has to be somewhere it can stand.</summary>
    void Aim(Animal a) { a.Side = 0; a.VeerT = 0; if (a.Mood is not (Mood.Roam or Mood.Follow) || a.Way != null || !InMap((int)a.TX, (int)a.TY) || Unseen(a.TX, a.TY) || Room(a.TX, a.TY, Stops(a))) return; int x = (int)a.TX, y = (int)a.TY; if (NearestOpen(ref x, ref y, 9)) { a.TX = x + 0.5f; a.TY = y + 0.5f; } else { a.TX = a.X; a.TY = a.Y; } }
}

/// <summary>What a landmark takes up on the ground: the same outline for the picture, for whoever walks into it and for whoever looks for a way round.</summary>
public static class MarkShape
{
    /// <summary>One solid piece, in the landmark's own frame: where it lies, half its size, and whether it is round.</summary>
    public readonly record struct Piece(Vector2 At, Vector2 Half, bool Round);
    static readonly Piece[][] All =
    [
        [new(new(0, 0), new(1.02f, 0.88f), true), new(new(0.85f, 0.4f), new(0.5f, 0.45f), true), new(new(-0.8f, -0.5f), new(0.42f, 0.4f), true)],
        [new(new(0.05f, 0), new(0.56f, 0.56f), true)],
        [new(new(0, 0), new(0.62f, 0.47f), false), new(new(-0.05f, 2.35f), new(2.56f, 0.16f), false), new(new(-2.55f, 1f), new(0.16f, 1.4f), false)],
        [new(new(0, 0), new(0.95f, 0.95f), true)],
        [new(new(-0.12f, 0.12f), new(1.5f, 0.72f), false)],
    ];
    public static Piece[] Of(int kind) => All[Math.Clamp(kind, 0, 4)];
    public static float Turn(Landmark m) => Mx.Hash01(m.Id, 3) * 6.28f;
    /// <summary>A boulder is as big as it was written down. Everything else is drawn at the size it was made.</summary>
    public static float Scale(Landmark m) => m.Kind == 0 ? m.Size : 1;
    /// <summary>How far from its middle anything of it can be.</summary>
    public static float Reach(Landmark m) => m.Kind switch { 0 => m.Size * 1.45f, 2 => 3.6f, 4 => 1.9f, _ => 1.1f };
    static Vector2 In(Landmark m, Vector2 p) { var (s, c) = MathF.SinCos(Turn(m)); var d = p - new Vector2(m.X, m.Y); return new(d.X * c + d.Y * s, -d.X * s + d.Y * c); }
    static Vector2 Out(Landmark m, Vector2 q) { var (s, c) = MathF.SinCos(Turn(m)); return new Vector2(m.X, m.Y) + new Vector2(q.X * c - q.Y * s, q.X * s + q.Y * c); }
    /// <summary>Whether somebody this wide would be standing in it.</summary>
    public static bool Hits(Landmark m, Vector2 p, float r)
    {
        var far = Reach(m) + r; if (Vector2.DistanceSquared(p, new(m.X, m.Y)) > far * far) return false; var q = In(m, p); var k = Scale(m);
        foreach (var s in Of(m.Kind)) { var d = q - s.At * k; var h = s.Half * k + new Vector2(r); if (s.Round ? d.X * d.X / (h.X * h.X) + d.Y * d.Y / (h.Y * h.Y) < 1 : MathF.Abs(d.X) < h.X && MathF.Abs(d.Y) < h.Y) return true; }
        return false;
    }
    /// <summary>The nearest spot beside it for somebody this wide. Whoever walks at it slantwise slides along.</summary>
    public static Vector2 Beside(Landmark m, Vector2 p, float r)
    {
        var far = Reach(m) + r; if (Vector2.DistanceSquared(p, new(m.X, m.Y)) > far * far) return p; var q = In(m, p); var k = Scale(m); var hit = false;
        for (var turn = 0; turn < 3; turn++)
        {
            var any = false; foreach (var s in Of(m.Kind))
            {
                var d = q - s.At * k; var h = s.Half * k + new Vector2(r); if (s.Round) { var l = MathF.Sqrt(d.X * d.X / (h.X * h.X) + d.Y * d.Y / (h.Y * h.Y)); if (l >= 1) continue; q = s.At * k + (l < 0.001f ? new Vector2(h.X, 0) : d / l); }
                else { float ox = h.X - MathF.Abs(d.X), oy = h.Y - MathF.Abs(d.Y); if (ox <= 0 || oy <= 0) continue; if (ox < oy) d.X += d.X < 0 ? -ox : ox; else d.Y += d.Y < 0 ? -oy : oy; q = s.At * k + d; }
                any = hit = true;
            }
            if (!any) break;
        }
        return hit ? Out(m, q) : p;
    }
}
