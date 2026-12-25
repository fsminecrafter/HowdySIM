using System.Numerics;
using Brutal;
using Brutal.ImGuiApi;

namespace HowdySim.Game;

/// <summary>
/// Letters for the world itself: signs over doors, signposts and blackboards. The glyphs are drawn once from a system
/// font and kept in one small picture.
/// </summary>
public sealed unsafe class Glyphs
{
    struct Gl { public float Adv, X0, Y0, X1, Y1, U0, V0, U1, V1; public bool Any; }
    readonly Gl[] _g = new Gl[256]; public readonly byte[] Px; public const int W = 1024, H = 512; readonly float _cap;

    public Glyphs(ImFontPtr font, float size)
    {
        Px = new byte[W * H]; var baked = font.GetFontBaked(size); for (uint c = 32; c < 256; c++) baked.FindGlyph(c);
        var tex = ImGui.GetIO().Fonts.TexData; int tw = tex.Width, th = tex.Height, bpp = tex.BytesPerPixel; var src = (byte*)(nint)tex.GetPixels(); int px = 1, py = 1, row = 0;
        for (uint c = 32; c < 256; c++)
        {
            if (c is > 126 and < 160) continue; var g = baked.FindGlyph(c); var o = new Gl { Adv = g.AdvanceX / size, X0 = g.X0 / size, X1 = g.X1 / size, Y0 = g.Y0, Y1 = g.Y1 };
            int x0 = (int)MathF.Round(g.U0 * tw), y0 = (int)MathF.Round(g.V0 * th), w = (int)MathF.Round(g.U1 * tw) - x0, h = (int)MathF.Round(g.V1 * th) - y0; if (w > 0 && h > 0 && c != 32)
            {
                if (px + w + 2 > W) { px = 1; py += row + 2; row = 0; } if (py + h + 2 > H) break; for (var y = 0; y < h; y++) for (var x = 0; x < w; x++) Px[(py + y) * W + px + x] = src[((y0 + y) * tw + x0 + x) * bpp + (bpp == 4 ? 3 : 0)];
                o.U0 = px / (float)W; o.V0 = py / (float)H; o.U1 = (px + w) / (float)W; o.V1 = (py + h) / (float)H; o.Any = true; px += w + 2; row = Math.Max(row, h);
            }
            _g[c] = o;
        }
        _cap = (_g['H'].Y0 + _g['H'].Y1) / 2; for (var i = 0; i < 256; i++) { _g[i].Y0 = (_cap - _g[i].Y0) / size; _g[i].Y1 = (_cap - _g[i].Y1) / size; }
    }

    public float Width(string s, float size) { var w = 0f; foreach (var c in s) if (c < 256) w += _g[c].Adv; return w * size; }

    /// <summary>Lays out one line centred on the origin. <paramref name="place"/> turns (right, up) into a spot in the mesh.</summary>
    public void Lay(List<TxtVtx> to, string s, float size, float max, int color, Func<float, float, Vector3> place)
    {
        var w = Width(s, size); var k = w > max ? max / w : 1; var x = -w * k / 2; var high = k < 0.55f ? Math.Max(k, 0.55f) : 1; var col = Mb.Rgb(color) & 0xFFFFFF | 0xFF000000;
        foreach (var c in s)
        {
            if (c >= 256) continue; var g = _g[c]; if (g.Any) { float a = x + g.X0 * size * k, b = x + g.X1 * size * k, t = g.Y0 * size * high, u = g.Y1 * size * high; TxtVtx V(float px, float py, float tu, float tv) => new() { P = place(px, py), U = new(tu, tv), C = col }; var p = V(a, t, g.U0, g.V0); var q = V(b, t, g.U1, g.V0); var r = V(b, u, g.U1, g.V1); var d = V(a, u, g.U0, g.V1); to.AddRange([p, q, r, p, r, d]); }
            x += g.Adv * size * k;
        }
    }
}
