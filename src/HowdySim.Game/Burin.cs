using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>The tool the catalogues are cut with: flat tints, hatching on the side away from the light, and an ink line round it all.</summary>
sealed class Burin(ImDrawListPtr d, float cx, float cy, float u, float a, bool fine)
{
    public const uint Steel = 0x8C8F90, Dark = 0x4A4B4C, Wood = 0x9A6236, Deep = 0x5C3820, Pale = 0xC79A64, Gold = 0xC79A44, Lead = 0x9C9C98, Card = 0xEFE2C2, Red = 0x9C3A2C, Green = 0x5E7440, Blue = 0x4E6E88, Bone = 0xE2D6B4, Black = 0x1C120A;
    readonly float _thin = MathF.Max(0.6f, (fine ? 0.5f : 0.9f) * u); public bool Fine => fine;
    public float2 P(float x, float y) => Ink.F(cx + x * u, cy + y * u);
    static uint Mix(uint c, float k) { uint F(int s) => (uint)Math.Clamp((c >> s & 255) * k, 0, 255); return F(16) << 16 | F(8) << 8 | F(0); }

    /// <summary>A closed shape. The hatching covers the given share of it, from the bottom up.</summary>
    public void Part(uint tint, float shade, params float[] v)
    {
        var n = v.Length / 2; var pts = new float2[n]; float lo = 1e9f, hi = -1e9f; for (var i = 0; i < n; i++) { pts[i] = P(v[i * 2], v[i * 2 + 1]); lo = MathF.Min(lo, v[i * 2 + 1]); hi = MathF.Max(hi, v[i * 2 + 1]); }
        d.AddConcavePolyFilled(pts, Ink.C(tint, a * 0.92f));
        if (fine && shade > 0)
        {
            var xs = new List<float>(); var step = 1.15f; for (var y = hi - 0.5f; y > lo; y -= step)
            {
                var k = (y - lo) / MathF.Max(1, hi - lo); if (k < 1 - shade) break; xs.Clear();
                for (var i = 0; i < n; i++) { float x0 = v[i * 2], y0 = v[i * 2 + 1], x1 = v[(i + 1) % n * 2], y1 = v[(i + 1) % n * 2 + 1]; if (y0 <= y == y1 <= y) continue; xs.Add(x0 + (x1 - x0) * (y - y0) / (y1 - y0)); }
                xs.Sort(); for (var i = 0; i + 1 < xs.Count; i += 2) d.AddLine(P(xs[i] + 0.3f, y), P(xs[i + 1] - 0.3f, y), Ink.C(Black, a * (0.14f + 0.36f * (k - 1 + shade) / shade)), MathF.Max(0.6f, 0.45f * u)); step *= 1.03f;
            }
        }
        for (var i = 0; i < n; i++) d.AddLine(pts[i], pts[(i + 1) % n], Ink.C(Black, a), _thin * 1.5f);
    }
    /// <summary>The same with the corners taken off twice.</summary>
    public void Soft(uint tint, float shade, params float[] v)
    {
        for (var k = 0; k < 2; k++) { var n = v.Length / 2; var o = new float[n * 4]; for (var i = 0; i < n; i++) { float x0 = v[i * 2], y0 = v[i * 2 + 1], x1 = v[(i + 1) % n * 2], y1 = v[(i + 1) % n * 2 + 1]; o[i * 4] = x0 * 0.78f + x1 * 0.22f; o[i * 4 + 1] = y0 * 0.78f + y1 * 0.22f; o[i * 4 + 2] = x0 * 0.22f + x1 * 0.78f; o[i * 4 + 3] = y0 * 0.22f + y1 * 0.78f; } v = o; }
        Part(tint, shade, v);
    }
    public void Box(uint tint, float shade, float x, float y, float w, float h) => Part(tint, shade, x, y, x + w, y, x + w, y + h, x, y + h);
    public void Oval(uint tint, float shade, float x, float y, float rx, float ry, float turn = 0, int n = 22) { var v = new float[n * 2]; var (s, c) = MathF.SinCos(turn); for (var i = 0; i < n; i++) { var (q, p) = MathF.SinCos(i * MathF.Tau / n); v[i * 2] = x + p * rx * c - q * ry * s; v[i * 2 + 1] = y + p * rx * s + q * ry * c; } Part(tint, shade, v); }
    public void Line(float x0, float y0, float x1, float y1, float t = 1, float k = 1) => d.AddLine(P(x0, y0), P(x1, y1), Ink.C(Black, a * k), _thin * t);
    public void Stroke(uint tint, float x0, float y0, float x1, float y1, float w) => d.AddLine(P(x0, y0), P(x1, y1), Ink.C(tint, a), w * u);
    public void Ring(float x, float y, float r, float from, float to, float t, float k = 1) { d.PathArcTo(P(x, y), r * u, from, to, 24); d.PathStroke(Ink.C(Black, a * k), default, _thin * t); }
    public void Curve(float t, float k, params float[] v) { for (var i = 0; i + 3 < v.Length; i += 2) Line(v[i], v[i + 1], v[i + 2], v[i + 3], t, k); }
    public void Dot(uint tint, float x, float y, float r) => d.AddCircleFilled(P(x, y), r * u, Ink.C(tint, a), 14);
    public void Glint(float x0, float y0, float x1, float y1, float k = 0.5f) { if (fine) d.AddLine(P(x0, y0), P(x1, y1), Ink.C(0xFFF8E6, a * k), MathF.Max(1, 0.9f * u)); }
    public void Grain(float x0, float y0, float x1, float y1, int n, float gap, float bend) { if (!fine) return; for (var i = 0; i < n; i++) { var last = P(x0, y0 + i * gap); for (var j = 1; j <= 8; j++) { var k = j / 8f; var at = P(x0 + (x1 - x0) * k, y0 + i * gap + (y1 - y0) * k + MathF.Sin(k * 5 + i) * bend); d.AddLine(last, at, Ink.C(0x2A1408, a * 0.4f), MathF.Max(0.6f, 0.4f * u)); last = at; } } }
    /// <summary>Lettering cut into the plate, no wider than it is allowed to be. Too small to read, it is only a line or two.</summary>
    public void Word(string t, ImFontPtr f, float size, float x, float y, float most, uint tint = Black)
    {
        if (!fine) { d.AddLine(P(x - most * 0.38f, y + size * 0.5f), P(x + most * 0.38f, y + size * 0.5f), Ink.C(tint, a * 0.7f), MathF.Max(1, size * 0.28f * u)); return; }
        var px = size * u; var z = Ink.Size(f, px / Ink.S, t).X; if (z > most * u) { px *= most * u / z; z = most * u; } var at = P(x, y); d.AddText(f, px, Ink.F(at.X - z / 2, at.Y), Ink.C(tint, a), t);
    }
    public void Ground(float y, float half = 78) { if (!fine) return; for (var i = 0; i < 7; i++) { var w = half - i * 7; d.AddLine(P(-w, y + i * 1.2f), P(w * 0.9f, y + i * 1.2f), Ink.C(Black, a * (0.22f - i * 0.025f)), MathF.Max(0.6f, 0.5f * u)); } }

    // ---- things that turn up again and again

    public void Sack(float x, float y, float w, float h, uint tint, string name)
    {
        Soft(tint, 0.5f, x - w * 0.5f, y - h * 0.72f, x - w * 0.24f, y - h * 0.86f, x + w * 0.24f, y - h * 0.86f, x + w * 0.5f, y - h * 0.72f, x + w * 0.56f, y - h * 0.3f, x + w * 0.5f, y, x - w * 0.5f, y, x - w * 0.56f, y - h * 0.3f);
        Soft(tint, 0.2f, x - w * 0.14f, y - h * 0.82f, x - w * 0.3f, y - h, x, y - h * 0.95f, x + w * 0.3f, y - h, x + w * 0.14f, y - h * 0.82f); Line(x - w * 0.17f, y - h * 0.83f, x + w * 0.17f, y - h * 0.83f, 4); if (fine) for (var i = 0; i < 5; i++) Line(x + (i - 2) * w * 0.05f, y - h * 0.8f, x + (i - 2) * w * 0.13f, y - h * 0.64f, 0.8f, 0.5f);
        if (name != null) Word(name, Ink.Head, h * 0.17f, x, y - h * 0.48f, w * 0.72f);
    }
    public void Bottle(float x, float y, float w, float h, uint glass, string name, float neck = 0.3f)
    {
        var n = w * 0.17f; Part(glass, 0.5f, x - w * 0.5f, y, x - w * 0.5f, y - h * (1 - neck) + w * 0.12f, x - w * 0.36f, y - h * (1 - neck) - w * 0.1f, x - n, y - h * (1 - neck) - w * 0.24f, x - n, y - h * 0.95f, x + n, y - h * 0.95f, x + n, y - h * (1 - neck) - w * 0.24f, x + w * 0.36f, y - h * (1 - neck) - w * 0.1f, x + w * 0.5f, y - h * (1 - neck) + w * 0.12f, x + w * 0.5f, y);
        Box(Pale, 0, x - n * 0.85f, y - h * 1.02f, n * 1.7f, h * 0.075f); Box(glass, 0, x - n * 1.25f, y - h * 0.95f, n * 2.5f, h * 0.035f); Glint(x - w * 0.38f, y - h * 0.08f, x - w * 0.38f, y - h * (1 - neck) + w * 0.14f, 0.7f); Box(Card, 0, x - w * 0.42f, y - h * 0.5f, w * 0.84f, h * 0.36f); if (name != null) Word(name, Ink.Head, MathF.Min(h * 0.13f, w * 0.26f), x, y - h * 0.42f, w * 0.74f); 
    }
    public void Tin(float x, float y, float w, float h, uint paper, string name)
    {
        Part(Steel, 0, x - w * 0.5f, y, x - w * 0.5f, y - h, x + w * 0.5f, y - h, x + w * 0.5f, y); Oval(Steel, 0, x, y, w * 0.5f, w * 0.11f); Box(paper, 0, x - w * 0.5f, y - h * 0.92f, w, h * 0.86f); if (fine) for (var i = 0; i < 9; i++) Line(x + w * (0.27f + i * 0.026f), y - h * 0.91f, x + w * (0.27f + i * 0.026f), y - h * 0.07f, 0.8f, 0.25f + i * 0.04f);
        Oval(0xB8BCBC, 0, x, y - h, w * 0.5f, w * 0.12f); if (fine) { d.AddEllipse(P(x, y - h), Ink.F(w * 0.42f * u, w * 0.09f * u), Ink.C(Black, a * 0.6f), 0, 28, _thin * 0.8f); } Glint(x - w * 0.36f, y - h * 0.88f, x - w * 0.36f, y - h * 0.1f, 0.6f); if (name != null) Word(name, Ink.Head, h * 0.17f, x - w * 0.02f, y - h * 0.8f, w * 0.8f, Card);
    }
    public void Barrel(float x, float y, float w, float h, uint tint, string name)
    {
        Soft(tint, 0.45f, x - w * 0.38f, y, x - w * 0.52f, y - h * 0.35f, x - w * 0.52f, y - h * 0.65f, x - w * 0.38f, y - h, x + w * 0.38f, y - h, x + w * 0.52f, y - h * 0.65f, x + w * 0.52f, y - h * 0.35f, x + w * 0.38f, y); foreach (var k in new[] { 0.12f, 0.3f, 0.7f, 0.88f }) { var r = w * (k is 0.12f or 0.88f ? 0.44f : 0.5f); Part(Dark, 0, x - r, y - h * k - h * 0.022f, x + r, y - h * k - h * 0.022f, x + r, y - h * k + h * 0.022f, x - r, y - h * k + h * 0.022f); } if (fine) for (var i = -3; i <= 3; i++) Curve(0.8f, 0.5f, x + i * w * 0.1f, y - 1, x + i * w * 0.135f, y - h * 0.5f, x + i * w * 0.1f, y - h + 1); if (name != null) Word(name, Ink.Head, h * 0.13f, x, y - h * 0.57f, w * 0.7f, Card);
    }
    public void Crate(float x, float y, float w, float h, uint tint, string name)
    {
        var k = w * 0.16f; Part(tint, 0, x - w * 0.5f, y - h, x - w * 0.5f + k, y - h - k * 0.8f, x + w * 0.5f + k, y - h - k * 0.8f, x + w * 0.5f, y - h); Part(Mix(tint, 0.72f), 0.6f, x + w * 0.5f, y - h, x + w * 0.5f + k, y - h - k * 0.8f, x + w * 0.5f + k, y - k * 0.8f, x + w * 0.5f, y); Box(tint, 0.25f, x - w * 0.5f, y - h, w, h);
        for (var i = 1; i < 4; i++) Line(x - w * 0.5f, y - h * i / 4, x + w * 0.5f, y - h * i / 4, 1.3f, 0.8f); for (var i = 0; i < 4; i++) Grain(x - w * 0.46f, y - h * (i + 0.8f) / 4, x + w * 0.46f, y - h * (i + 0.8f) / 4, 2, h * 0.07f, 0.5f); Box(tint, 0, x - w * 0.5f, y - h, w * 0.09f, h); Box(tint, 0, x + w * 0.41f, y - h, w * 0.09f, h); if (fine) for (var i = 0; i < 4; i++) { Dot(Dark, x - w * 0.455f, y - h * (i + 0.5f) / 4, 0.9f); Dot(Dark, x + w * 0.455f, y - h * (i + 0.5f) / 4, 0.9f); } if (name != null) Word(name, Ink.Head, h * 0.2f, x, y - h * 0.735f, w * 0.72f);
    }
    /// <summary>A lump of something out of the ground, with its faces.</summary>
    public void Lump(uint tint, float x, float y, float r, int seed, uint fleck = 0)
    {
        const int n = 9; var v = new float[n * 2]; for (var i = 0; i < n; i++) { var q = r * (0.78f + 0.3f * Mx.Hash01(seed, i, 7)); var (s, c) = MathF.SinCos(i * MathF.Tau / n + 0.2f); v[i * 2] = x + c * q; v[i * 2 + 1] = y + s * q * 0.78f; } Part(tint, 0.55f, v);
        var mx = x - r * 0.12f; var my = y - r * 0.18f; for (var i = 1; i < n; i += 2) Line(mx, my, v[i * 2], v[i * 2 + 1], 1, 0.6f); Glint(mx - r * 0.1f, my, v[10] + r * 0.2f, v[11] + r * 0.12f, 0.45f); if (fleck != 0) for (var i = 0; i < 9; i++) { var (s, c) = MathF.SinCos(Mx.Hash01(seed, i, 3) * 6.28f); var q = r * 0.66f * MathF.Sqrt(Mx.Hash01(seed, i, 5)); Dot(fleck, x + c * q, y + s * q * 0.75f, r * (0.05f + 0.07f * Mx.Hash01(seed, i, 9))); }
    }
    /// <summary>A stack of bars, drawn from the end.</summary>
    public void Bars(uint tint, float y, float w, float h, int most)
    {
        for (var row = 0; row < most; row++) for (var i = 0; i < most - row; i++) { var x = (i - (most - row - 1) / 2f) * w * 1.08f; var q = y - row * h; Part(Mix(tint, 0.8f), 0, x + w * 0.46f, q, x + w * 0.62f, q - h * 0.35f, x + w * 0.54f, q - h * 1.2f, x + w * 0.38f, q - h * 0.92f); Part(tint, 0.5f, x - w * 0.48f, q, x - w * 0.38f, q - h * 0.92f, x + w * 0.38f, q - h * 0.92f, x + w * 0.48f, q); Part(Mix(tint, 1.18f), 0, x - w * 0.38f, q - h * 0.92f, x - w * 0.22f, q - h * 1.2f, x + w * 0.54f, q - h * 1.2f, x + w * 0.38f, q - h * 0.92f); Glint(x - w * 0.32f, q - h * 0.82f, x + w * 0.3f, q - h * 0.82f, 0.8f); }
    }
}
