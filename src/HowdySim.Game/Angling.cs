using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>Rod, line, float and pan, in the hands of whoever stands by the water.</summary>
public sealed partial class Figures
{
    readonly Dictionary<int, (Vector2 from, Vector2 at)> _floats = new();

    /// <summary>Where somebody's float lies. Looked up once for every place they stand.</summary>
    Vector2? FloatOf(World w, Person p)
    {
        foreach (var s in w.Seats) if (s.Body == p.Id && s.Line is { } l) return l.At; if (_floats.TryGetValue(p.Id, out var f) && Vector2.DistanceSquared(f.from, p.Pos) < 0.04f) return f.at; if (w.Waterside(p.Pos, 4.5f) is not { } q) return null; if (_floats.Count > 300) _floats.Clear(); _floats[p.Id] = (p.Pos, q.water); return q.water;
    }
    static Matrix4x4 Along(Vector3 at, Vector3 way, float size) { var z = Vector3.Normalize(way); var x = Vector3.Cross(MathF.Abs(z.Z) > 0.9f ? Vector3.UnitY : Vector3.UnitZ, z); x = Vector3.Normalize(x); var y = Vector3.Cross(z, x); return Sc(size) * new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, at.X, at.Y, at.Z, 1); }

    void Angler(World w, Person p, Seen s, in Matrix4x4 handR, in Matrix4x4 handL, float size, float id, float fade)
    {
        var a = Vector3.Transform(new(0, 0, -0.29f), handR); var b = Vector3.Transform(new(0, 0, -0.29f), handL); var u = (float)(Moment - p.GestureAt); var up = p.Gesture == Gest.Lift && u >= 0 && u < p.GestureFor ? Mx.Smooth(0, 0.18f, u) * (1 - Mx.Smooth(p.GestureFor - 0.2f, p.GestureFor, u)) : 0;
        if (p.Pose == Pose.Pan) { var c = (a + b) / 2; var q = p.PoseT * 4.2f; _r.Put(_m.GoldPan, Sc(size) * Ox(0.13f * MathF.Sin(q)) * Sw(0.16f + 0.13f * MathF.Cos(q)) * Rz(s.Dir) * Tr(c.X, c.Y, c.Z - 0.02f), 0xFFFFFFFF, 0, id, fade); return; }
        if (FloatOf(w, p) is not { } f) return; Line l = null; foreach (var q in w.Seats) if (q.Body == p.Id) l = q.Line; var bite = l is { Bite: true }; var tug = bite ? 0.05f * MathF.Sin(T * 23) : 0; var elev = 0.70f + 0.02f * MathF.Sin(T * 0.9f + p.Id) + tug + 0.55f * up; var (sn, cs) = MathF.SinCos(MathF.Atan2(f.Y - s.Y, f.X - s.X)); var way = new Vector3(cs * MathF.Cos(elev), sn * MathF.Cos(elev), MathF.Sin(elev));
        _r.Put(_m.FishPole, Along(a, way, size), 0xFFFFFFFF, 0, id, fade); if (Far) return; var tip = a + way * 2.55f * size; var z = w.RiverZ; var bob = 0.012f * MathF.Sin(T * 1.7f + p.Id) + (bite ? -0.07f + 0.05f * MathF.Sin(T * 19) : 0); var end = up > 0 ? Vector3.Lerp(new(f.X, f.Y, z), tip - new Vector3(0, 0, 1.0f), Mx.Smooth(0, 0.6f, up)) : new Vector3(f.X, f.Y, z + bob);
        // the line sags a little when nothing pulls on it
        var last = tip; const int Bits = 5; var sag = bite || up > 0 ? 0.02f : 0.22f; for (var i = 1; i <= Bits; i++) { var k = i / (float)Bits; var q = Vector3.Lerp(tip, end, k) - new Vector3(0, 0, sag * 4 * k * (1 - k)); var d = q - last; _r.Put(_m.Thread, Sc(1, 1, d.Length()) * Along(last, d, 1), 0xFFFFFFFF, 0, id, fade); last = q; }
        if (up > 0.15f) _r.Put(_m.Trout, Ox(0.5f * MathF.Sin(T * 31)) * Tr(end.X, end.Y, end.Z), 0xFFFFFFFF, 0, id, fade); else _r.Put(_m.Bobber, Tr(end.X, end.Y, end.Z), 0xFFFFFFFF, 0, id, fade);
    }
}

public sealed partial class App
{
    /// <summary>While the line is in the water: wait, and then be quick.</summary>
    void AnglingSheet(ImDrawListPtr d, float w, float h, float s)
    {
        var bite = W.Nibble; var q = bite ? "A bite! Press E" : "Waiting for a bite"; var n = bite ? null : "E takes the line in"; var z = Ink.Size(Ink.Bold, bite ? 23 : 18, q); var m = n == null ? 0 : Ink.Size(Ink.Italic, 15, n).X; var wide = MathF.Max(z.X, m) + 56 * s; var x = w / 2 - wide / 2; var y = h - 96 * s + (bite ? 4 * s * MathF.Sin(Ink.T * 30) : 0);
        Ink.Sheet_(d, x, y, wide, 58 * s, 1, false); d.AddText(Ink.Bold, (bite ? 23 : 18) * s, Ink.F(w / 2 - z.X / 2, y + (bite ? 16 : 8) * s), Ink.C(bite ? Ink.Red : Ink.Black), q); if (n != null) d.AddText(Ink.Italic, 15 * s, Ink.F(w / 2 - m / 2, y + 32 * s), Ink.C(Ink.Faded), n);
    }
}
