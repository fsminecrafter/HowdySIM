using System.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>A tornado as one sees it: the funnel, the dust it stands in and what it carries round.</summary>
public sealed partial class Scene
{
    const float Tall = 62; // metres of funnel; the top is out of the picture unless one looks from far off

    /// <summary>Where the middle of the funnel is at some height. It bends, and the bend wanders upwards.</summary>
    Vector2 Stem(Twister t, float h, float r) { var k = h / Tall; var s = MathF.Sin(T * 0.55f - k * 3.1f + t.Dir * 7); var c = MathF.Cos(T * 0.41f - k * 2.3f + t.Dir * 5); return t.Pos + new Vector2(s, c) * (r * 0.95f * k * (1.4f - 0.4f * k)); }
    /// <summary>Narrow at the foot and wide where it hangs from the cloud.</summary>
    static float Girth(float h, float r) { var k = h / Tall; return r * (0.46f + 0.30f * k + 1.9f * k * k * k + 0.42f * MathF.Exp(-h * 0.55f)); }

    void Gales()
    {
        var w = _w; if (w.Twisters.Count == 0) return; var me = w.Player; foreach (var t in w.Twisters)
        {
            var f = t.Force(w.Time); if (f <= 0.01f) continue; var g = w.HeightAt(t.X, t.Y); if (!View.Sees(new(t.X, t.Y, g + Tall * 0.4f), Tall * 0.75f)) continue; var r = t.R * (0.4f + 0.6f * f); var seed = (int)t.From & 1023;
            // while it is young the funnel hangs in the air and the dust below already turns
            var foot = Tall * (1 - Mx.Smooth(0.05f, 0.7f, f)); var dusk = 1 - 0.55f * NightK; var n = Zoom > 60 ? 260 : 560; for (var i = 0; i < n; i++)
            {
                var a0 = Mx.Hash01(i, seed, 1); var h = Tall * MathF.Pow((i + a0) / n, 0.86f); if (h < foot) continue; var wide = Girth(h, r); var turn = i * 2.39996f - T * (3.4f / (0.35f + wide / r)) - T * 0.35f; var c = Stem(t, h, r); var (sin, cos) = MathF.SinCos(turn); var rim = 0.62f + 0.34f * Mx.Hash01(i, seed, 2);
                var p = new Vector3(c.X + cos * wide * rim, c.Y + sin * wide * rim, g + h); var size = wide * (0.46f + 0.26f * Mx.Hash01(i, seed, 3)); var front = Vector3.Dot(new(cos, sin, 0), View.Fwd); // the near side is lit, the far side is not
                var tone = (0.21f - 0.10f * front + 0.09f * Mx.Hash01(i, seed, 4)) * dusk; var k = h / Tall; var dirt = 1 - Mx.Smooth(0, 0.35f, k); var col = Vector3.Lerp(new Vector3(0.94f, 0.98f, 1.04f), new Vector3(1.22f, 0.98f, 0.72f), dirt) * tone;
                _r.Puffs.Add(new Puff { P = p, R = size, C = new(col, 0.78f * f * (1 - Mx.Smooth(0.78f, 1, k)) * Clear(p, size, me)), Spin = turn, Stretch = 0.62f });
            }
            // the skirt: earth thrown out along the ground, which falls back again
            for (var i = 0; i < (Zoom > 60 ? 90 : 220); i++)
            {
                var age = (T * (0.34f + 0.2f * Mx.Hash01(i, seed, 5)) + Mx.Hash01(i, seed, 6)) % 1; var turn = i * 2.39996f - T * 1.5f - age * 2.2f; var out_ = r * (0.40f + 1.15f * MathF.Sqrt(age)); var p = new Vector3(t.X + MathF.Cos(turn) * out_, t.Y + MathF.Sin(turn) * out_, 0); p.Z = w.HeightAt(p.X, p.Y) + r * (0.16f + 0.9f * age * (1 - age)); var size = r * (0.16f + 0.34f * age); var tone = (0.27f + 0.12f * Mx.Hash01(i, seed, 7)) * dusk;
                _r.Puffs.Add(new Puff { P = p, R = size, C = new(new Vector3(1.12f, 0.93f, 0.70f) * tone, 0.50f * MathF.Min(1, f * 1.6f) * (1 - age) * Mx.Smooth(0, 0.12f, age) * Clear(p, size, me)), Spin = turn, Stretch = 0.8f });
            }
            // boards, branches and sods on their way round; it carries more once it has had a house
            var bits = Zoom > 60 ? 0 : (int)((26 + 26 * MathF.Min(3, t.Houses)) * f); for (var i = 0; i < bits; i++)
            {
                var up = (T * (0.05f + 0.05f * Mx.Hash01(i, seed, 8)) + Mx.Hash01(i, seed, 9)) % 1; var h = 1 + up * up * 34; var wide = Girth(h, r) * (0.95f + 0.75f * Mx.Hash01(i, seed, 10)); var turn = i * 2.39996f - T * (2.6f + 1.2f * Mx.Hash01(i, seed, 11)); var c = Stem(t, h, r); var p = new Vector3(c.X + MathF.Cos(turn) * wide, c.Y + MathF.Sin(turn) * wide, g + h);
                var board = i % 3 != 0 && t.Houses > 0; _r.Puffs.Add(new Puff { P = p, R = board ? 0.5f + 0.5f * Mx.Hash01(i, seed, 12) : 0.16f + 0.14f * Mx.Hash01(i, seed, 12), C = board ? new(new Vector3(0.40f, 0.29f, 0.19f) * dusk, 1) : new(new Vector3(0.17f, 0.15f, 0.10f) * dusk, 1), Kind = 2, Glow = 1, Spin = T * (3 + i % 5) + i, Stretch = board ? 0.16f + 0.12f * MathF.Abs(MathF.Sin(T * 4 + i)) : 0.7f });
            }
        }
    }
    /// <summary>What drifts across somebody one is steering must not hide them.</summary>
    float Clear(Vector3 p, float r, Person me) { if (Free || !me.Alive) return 1; var o = new Vector3(me.X, me.Y, _w.HeightAt(me.X, me.Y) + 1) - p; var side = new Vector2(Vector3.Dot(o, View.Right), Vector3.Dot(o, View.Up)).Length(); return Vector3.Dot(o, View.Fwd) < 0 ? 1 : 0.22f + 0.78f * Mx.Smooth(r * 0.4f, r + 2.5f, side); }

    /// <summary>How near the closest funnel is to a spot, from 0 to 1, for the ears and for the light.</summary>
    public static float Roar(World w, float x, float y) { var k = 0f; foreach (var t in w.Twisters) { var d = Vector2.Distance(new(x, y), t.Pos); k = MathF.Max(k, t.Force(w.Time) / (1 + d * d / (170f * 170f))); } return k; }
    /// <summary>The weather in a word, the worst of it first.</summary>
    public static string Weather(World w, string plain) => w.Twisters.Count > 0 && Roar(w, w.Player.X, w.Player.Y) > 0.03f ? "Tornado" : w.Hailing ? "Hail" : w.Sky.InFlood && w.Swell > 0.2f && w.Sky.Rain < 0.45f ? "High water" : w.TempAt(w.Player.X, w.Player.Y) > 34 && w.Sky.Rain < 0.05f ? "Blazing hot" : plain;
}
