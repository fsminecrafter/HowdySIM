using System.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>The bridges: a plank deck on log stringers, bents of piles driven into the riverbed, rails, and stone where it meets the bank.</summary>
public sealed partial class Scene
{
    readonly Dictionary<int, Model> _spanM = new();
    void Crossings()
    {
        if (_w.Spans == null) return; foreach (var s in _w.Spans)
        {
            var mid = (s.A + s.B) / 2; if (!View.Sees(new(mid, 0.5f), s.Len / 2 + 4)) continue; if (!_spanM.TryGetValue(s.Id, out var m)) _spanM[s.Id] = m = Timber(s); _r.Static(m, 0, new Vector3(s.X0, s.Y0, 0), 0, 0.31f);
        }
    }
    void ForgetSpans() { foreach (var m in _spanM.Values) _r.Free(m); _spanM.Clear(); }

    Model Timber(Span s)
    {
        var d = s.Dir; var n = new Vector2(-d.Y, d.X); var len = s.Len; const float half = Span.Half; var m = new Mb(); Vector3 P(float a, float o, float z) => new(d.X * a + n.X * o, d.Y * a + n.Y * o, z); float Bed(float a, float o) { var q = s.A + d * a + n * o; return _w.HeightAt(q.X, q.Y); }
        void Bar(float a0, float a1, float o0, float o1, float lo, float hi) { float z0 = s.Z(a0), z1 = s.Z(a1); m.Hull(P(a0, o0, z0 + lo), P(a1, o0, z1 + lo), P(a1, o1, z1 + lo), P(a0, o1, z0 + lo), P(a0, o0, z0 + hi), P(a1, o0, z1 + hi), P(a1, o1, z1 + hi), P(a0, o1, z0 + hi)); }
        // planks laid across, every one a little different, a few of them newer than the rest
        for (var (a, i) = (0f, 0); a < len - 0.05f; i++) { var w = 0.22f + 0.05f * Mx.Hash01(i, s.Id, 3); var h = Mx.Hash01(i, s.Id, 5); m.Use(h > 0.94f ? 0xC0A070 : Mb.Mix(0x7E664A, 0xA48A64, h), Mat.Floor); Bar(a, Math.Min(len, a + w - 0.018f), -half + 0.05f * Mx.Hash01(i, 7, s.Id), half - 0.05f * Mx.Hash01(i, 8, s.Id), -0.07f, 0); a += w; }
        // two worn runners for the wheels
        for (var side = -1; side <= 1; side += 2) for (var a = 0.3f; a < len - 0.4f; a += 3.6f) { m.Use(Mb.Mix(0x97805C, 0x86704E, Mx.Hash01((int)a, side, 2)), Mat.Boards); Bar(a, Math.Min(len - 0.3f, a + 3.57f), side * 0.80f - 0.2f, side * 0.80f + 0.2f, 0, 0.028f); }
        // stringers under the deck and a kerb on top of it
        for (var a = 0f; a < len; a += 2) { var e = Math.Min(len, a + 2.02f); m.Use(0x5C4834, Mat.Log); foreach (var o in new[] { -1.8f, -0.6f, 0.6f, 1.8f }) Bar(a, e, o - 0.13f, o + 0.13f, -0.36f, -0.07f); m.Use(0x7A6248, Mat.Boards); Bar(a, e, -half, -half + 0.16f, 0, 0.13f); Bar(a, e, half - 0.16f, half, 0, 0.13f); }
        // bents: four raking piles, a cap and a cross of planks
        var bents = Math.Max(1, (int)MathF.Round(len / 4.6f) - 1); for (var k = 1; k <= bents; k++)
        {
            var a = len * k / (bents + 1); var top = s.Z(a) - 0.36f; if (top - Bed(a, 0) < 0.25f) continue; m.Use(0x5E4A38, Mat.Log); foreach (var (o, rake) in new[] { (-1.85f, -0.35f), (-0.65f, 0), (0.65f, 0), (1.85f, 0.35f) }) { var z = Bed(a, o + rake) - 0.7f; m.Rod(P(a, o + rake, z), P(a, o, top), 0.17f, 0.15f, 8); }
            m.Use(0x6A543E, Mat.Boards); m.Hull(P(a - 0.15f, -half - 0.12f, top - 0.24f), P(a + 0.15f, -half - 0.12f, top - 0.24f), P(a + 0.15f, half + 0.12f, top - 0.24f), P(a - 0.15f, half + 0.12f, top - 0.24f), P(a - 0.15f, -half - 0.12f, top), P(a + 0.15f, -half - 0.12f, top), P(a + 0.15f, half + 0.12f, top), P(a - 0.15f, half + 0.12f, top));
            var low = Math.Max(Bed(a, 0) + 0.1f, World.WaterZ - 0.5f); if (top - low > 0.7f) { m.Rod(P(a + 0.17f, -1.9f, low), P(a + 0.17f, 1.8f, top - 0.2f), 0.055f, 0.055f, 4); m.Rod(P(a - 0.17f, 1.9f, low), P(a - 0.17f, -1.8f, top - 0.2f), 0.055f, 0.055f, 4); }
        }
        // rails: posts with a knee outside, a top rail and a middle one
        var posts = Math.Max(2, (int)MathF.Round(len / 2.1f)); for (var side = -1; side <= 1; side += 2)
        {
            var o = side * (half - 0.05f); for (var k = 0; k <= posts; k++)
            {
                var a = Mx.Lerp(0.12f, len - 0.12f, k / (float)posts); var z = s.Z(a); var end = k == 0 || k == posts; m.Use(Mb.Mix(0x7A6248, 0x6A5440, Mx.Hash01(k, side, s.Id)), Mat.Boards); var t = end ? 0.09f : 0.06f; var h = end ? 1.22f : 1.05f; m.Hull(P(a - t, o - t, z - 0.34f), P(a + t, o - t, z - 0.34f), P(a + t, o + t, z - 0.34f), P(a - t, o + t, z - 0.34f), P(a - t, o - t, z + h), P(a + t, o - t, z + h), P(a + t, o + t, z + h), P(a - t, o + t, z + h));
                if (!end) m.Rod(P(a, o + side * 0.42f, z - 0.30f), P(a, o + side * 0.05f, z + 0.62f), 0.035f, 0.035f, 4); if (k == posts) continue; var b = Mx.Lerp(0.12f, len - 0.12f, (k + 1) / (float)posts); m.Use(0x8A7252, Mat.Boards); Bar(a, b, o - 0.055f, o + 0.055f, 0.98f, 1.07f); Bar(a, b, o - 0.03f, o + 0.03f, 0.50f, 0.60f);
            }
        }
        // the abutments: rough courses of stone holding the bank back
        foreach (var (at, way) in new[] { (0f, 1), (len, -1) }) for (var row = 0; row < 5; row++) for (var k = 0; k < 6; k++) { var w = (half * 2 + 0.5f) / 6; var o = -half - 0.25f + k * w + (row & 1) * 0.12f; var top = s.Z(at) - 0.08f - row * 0.27f; var x = at + way * (0.42f + row * 0.05f + 0.06f * Mx.Hash01(k, row, s.Id)); m.Use(Mb.Mix(0x8C8272, 0xA79C88, Mx.Hash01(k * 7 + row, s.Id, 9)), Mat.Stone); float x0 = Math.Min(at - way * 0.35f, x), x1 = Math.Max(at - way * 0.35f, x); m.Hull(P(x0, o, top - 0.25f), P(x1, o, top - 0.25f), P(x1, o + w - 0.02f, top - 0.25f), P(x0, o + w - 0.02f, top - 0.25f), P(x0, o, top), P(x1, o, top), P(x1, o + w - 0.02f, top), P(x0, o + w - 0.02f, top)); }
        return _r.Upload(m, [0, m.Mark], null);
    }
}
