using System.Numerics;

namespace HowdySim.Sim;

/// <summary>
/// What happens when the wall on one side of a house is taken away. Everything that rested on it, the roof or a whole
/// upper storey, goes over as one piece toward the hole, turning on the wall that still stands opposite. On the way down
/// it crushes the walls beside it, and when it lands it comes apart and breaks the floor it fell on.
/// </summary>
public sealed partial class Fabric
{
    /// <summary>The storey whose walls gave way, or -1, the side it falls toward, how far over it is, how fast it turns, and where it strikes.</summary>
    public int LeanL = -1, LeanS; public float LeanA, LeanR, LeanTo; public bool Toppled; readonly float[] _firm;
    /// <summary>Is something on its way over at this moment?</summary>
    public bool Leaning => LeanL >= 0 && !Toppled;
    bool Rides(int level) => Leaning && level > LeanL;

    /// <summary>How much of one side of a storey still has something to rest on, from 0 to 1.</summary>
    public float Support(int l, int side) { int from = side switch { 0 => 0, 1 => NU, 2 => NU + NV, _ => 2 * NU + NV }, len = (side & 1) == 0 ? NU : NV, n = 0; for (var c = from; c < from + len; c++) if (_plate[l * Ring + c]) n++; return n / (float)len; }
    /// <summary>Is there anything left on top of the walls of this storey?</summary>
    public bool Above(int l) { foreach (var x in Roof) if (x is not (0 or None)) return true; for (var i = (l + 1) * Ring * Rows; i < Walls0; i++) if (Skin[i] is not (0 or None)) return true; return false; }

    /// <summary>Looks whether one side has lost so much of its wall that what lies on it has to go over.</summary>
    void Tip()
    {
        for (var l = 0; l < Levels; l++)
        {
            int worst = 0; float most = 0; Span<float> gone = stackalloc float[4]; for (var s = 0; s < 4; s++) { gone[s] = 1 - Support(l, s) / MathF.Max(0.1f, _firm[l * 4 + s]); if (gone[s] > most) { most = gone[s]; worst = s; } }
            if (!(most > 0.5f && gone[(worst + 2) % 4] < 0.35f || _failing[l] && most > 0.1f) || !Above(l)) continue;
            LeanL = l; LeanS = worst; LeanA = 0; LeanR = 0.02f; Toppled = false; var span = (worst & 1) == 0 ? D : W; LeanTo = MathF.Asin(MathF.Min(0.72f, (World.LevelH - 0.4f) / span)); Version++; return;
        }
    }
    /// <summary>One tenth of a second of going over.</summary>
    void Topple()
    {
        const float dt = 0.1f; int l = LeanL, off = l * Ring; var span = (LeanS & 1) == 0 ? D : W; LeanR = MathF.Min(1.8f, LeanR + 1.5f * 9.81f * MathF.Cos(LeanA) / span * dt * (LeanA < 0.07f ? 0.11f : 0.72f)); LeanA = MathF.Min(LeanTo, LeanA + LeanR * dt); var slope = MathF.Tan(LeanA);
        for (var c = 0; c < Ring; c++)
        {
            var t = Far(c); if (t < 0.9f) continue; for (var k = Rows - 1; k >= 0; k--) { if ((k + 0.5f) * RowH < World.LevelH - t * slope - 0.1f) break; var i = At(l, c, k); var q = WallAt(c, l, k, -0.08f); Drop(Skin, i, q, 0.9f); Drop(Frame, i, q, 0.9f); Drop(Lining, i, q, 0.9f); }
        }
        if (LeanA >= LeanTo) Land();
    }
    /// <summary>How far a stretch of wall is from the line everything turns on.</summary>
    float Far(int c) { var (s, a) = Along(c); if (s == LeanS) return (LeanS & 1) == 0 ? D : W; if (s == (LeanS + 2) % 4) return 0; return LeanS is 0 or 3 ? (LeanS == 0 ? D : W) - a : a; }
    float Far(float u, float v) => LeanS switch { 0 => D - v, 1 => u, 2 => v, _ => W - u };
    void Land()
    {
        Toppled = true; var l = LeanL; var span = (LeanS & 1) == 0 ? D : W;
        for (var m = l + 1; m < Levels; m++) { for (var c = 0; c < Ring; c++) for (var k = 0; k < Rows; k++) { var i = At(m, c, k); var q = WallAt(c, m, k, -0.08f); Drop(Skin, i, q, 1); Drop(Frame, i, q, 1); Drop(Lining, i, q, 1); } for (var i = 0; i < FU * FV; i++) Drop(Floor, m * FU * FV + i, new((i % FU + 0.5f) / 2, (i / FU + 0.5f) / 2, Shell.Floor + m * World.LevelH), 1); }
        for (var i = 0; i < Roof.Length; i++) { float u = (i % FU + 0.5f) / 2, v = (i / FU + 0.5f) / 2; Drop(Roof, i, new(u, v, RoofZ(u, v)), 1); } for (var i = 0; i < Front.Length; i++) Drop(Front, i, new((i + 0.5f) * CU, 0, Top + 0.6f), 1);
        for (var c = 0; c < Ring; c++) if (Far(c) < 0.5f && _r.Chance(0.55f)) { var i = At(l, c, Rows - 1); var q = WallAt(c, l, Rows - 1, -0.08f); Drop(Skin, i, q, 1); Drop(Frame, i, q, 1); Drop(Lining, i, q, 1); } // it tears the top off the wall it turned on
        if (l > 0) for (var i = 0; i < FU * FV; i++) { float u = (i % FU + 0.5f) / 2, v = (i / FU + 0.5f) / 2; Wear(Floor, l * FU * FV + i, 5 + 24 * Far(u, v) / span, new(u, v, Shell.Floor + l * World.LevelH)); }
        if (l == 0 && LeanS == 0) { for (var i = 0; i < Awning.Length; i++) Drop(Awning, i, new((i + 0.5f) * CU, -1, 3.1f), 0.8f); for (var i = 0; i < Post.Length; i++) Drop(Post, i, new(Posts[i], -2, 1.5f), 0.6f); }
    }

    /// <summary>Where a point of the part that went over is now, and how fast it moves, sliding down the slope as it comes apart. Both in the building's own measure.</summary>
    public (Vector3 at, Vector3 speed) Tilted(Vector3 p, float angle)
    {
        var z0 = Shell.Floor + (LeanL + 1) * World.LevelH; float t = Far(p.X, p.Y), h = p.Z - z0, c = MathF.Cos(angle), s = MathF.Sin(angle), t1 = t * c + h * s, dt = (h * c - t * s) * LeanR; var (du, dv) = LeanS switch { 0 => (0, -1), 1 => (1, 0), 2 => (0, 1), _ => (-1, 0) };
        return (new(p.X + du * (t1 - t), p.Y + dv * (t1 - t), z0 + h * c - t * s), new(du * (dt + 7 * s), dv * (dt + 7 * s), -(h * s + t * c) * LeanR));
    }
    /// <summary>Was this point part of what went over?</summary>
    public bool Rode(float z) => LeanL >= 0 && z > Shell.Floor + (LeanL + 1) * World.LevelH - 0.38f;

    /// <summary>When a house is given up, what still stands goes down to a jagged stump of wall that one can step over.</summary>
    public void Stumps()
    {
        for (var l = 0; l < Levels; l++) for (var c = 0; c < Ring; c++) { var keep = l > 0 ? 0 : (int)(Mx.Smooth(0.15f, 1, Mx.Noise(c * 0.35f, 0.5f, B.Id)) * 3.4f); for (var k = keep; k < Rows; k++) { var i = At(l, c, k); var q = WallAt(c, l, k, -0.08f); Drop(Skin, i, q, 1); Drop(Frame, i, q, 1); Drop(Lining, i, q, 1); } }
        for (var i = FU * FV; i < Floor.Length; i++) { var n = i % (FU * FV); Drop(Floor, i, new((n % FU + 0.5f) / 2, (n / FU + 0.5f) / 2, Shell.Floor + i / (FU * FV) * World.LevelH), 1); } for (var i = 0; i < Roof.Length; i++) { float u = (i % FU + 0.5f) / 2, v = (i / FU + 0.5f) / 2; Drop(Roof, i, new(u, v, RoofZ(u, v)), 1); }
        for (var i = 0; i < Front.Length; i++) Drop(Front, i, new((i + 0.5f) * CU, 0, Top + 0.6f), 1); for (var i = 0; i < Awning.Length; i++) Drop(Awning, i, new((i + 0.5f) * CU, -1, 3.1f), 1); for (var i = 0; i < Post.Length; i++) Drop(Post, i, new(Posts[i], -2, 1.5f), 1); Version++; Measure();
    }
}
