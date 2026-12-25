using Brutal.ImGuiApi;
using Brutal.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

public sealed partial class App
{
    float _dark; bool _onEdge;

    /// <summary>Sitting on the bed: which part of the day to wake in.</summary>
    void BedPage()
    {
        var me = W.Player; if (!W.OnEdge) { Page = Leaf.None; return; } if (!Ink.Open("bed", 900, 372, null, 0.5f, 0.93f)) Page = Leaf.None;
        Ink.Centre("Sleep until", Ink.Head, 28); Ink.Centre($"It is {Cal.Clock(W.Time)}. {(me.Rest < 0.15f ? "You can hardly keep your eyes open." : me.Rest < 0.45f ? "You are tired." : me.Rest < 0.8f ? "You could do with some rest." : "You are not really tired.")}{(me.Food < 0.25f ? " Your stomach is empty, and may wake you." : "")}", Ink.Italic, 18, Ink.Faded); Ink.Gap(8);
        var list = World.Wakings.Select(z => (z.Name, z.Hour, at: W.Next(z.Hour))).OrderBy(z => z.at).ToList(); var gap = 16f; var each = (Ink.Width / Ink.S - gap * 3) / 4;
        for (var i = 0; i < list.Count; i++)
        {
            var (name, hour, at) = list[i]; var left = at - W.Time; var on = left <= World.LongestSleep; if (i > 0) Ink.Beside(gap); var half = (int)Math.Round(left / 30); var h = half / 2; var far = left < 55 ? $"in {(int)Math.Round(left / 10) * 10} minutes" : half == 2 ? "in an hour" : half == 3 ? "in an hour and a half" : $"in {h}{(half % 2 == 1 ? " and a half" : "")} hours"; var morrow = Cal.Day(at) > W.Day;
            if (Ink.Card(each, 206, on, (d, x, y, w, hot) => { var s = Ink.S; Sky(d, hour, x + 8 * s, y + 8 * s, w - 16 * s, 112 * s, on ? 1 : 0.35f); void Mid(string t, ImFontPtr f, float size, float ty, uint c) { var z = Ink.Size(f, size, t).X; d.AddText(f, size * s, Ink.F(x + (w - z) / 2, ty), Ink.C(c, on ? 1 : 0.45f), t); } Mid(name, Ink.Head, 22, y + 124 * s, hot ? Ink.Red : Ink.Black); Mid($"{(hour % 12 == 0 ? 12 : hour % 12)} o'clock{(morrow && hour != 7 ? " tomorrow" : "")}", Ink.Body, 16.5f, y + 154 * s, Ink.Black); Mid(on ? far : "too long to lie abed", Ink.Italic, 15.5f, y + 176 * s, Ink.Faded); }) || on && ImGui.IsKeyPressed(ImGuiKey._1 + i, false)) { W.By.SleepUntil(at).Then(_ => { _onEdge = false; Page = Leaf.None; }); }
        }
        Ink.Gap(6); Ink.Centre("Press 1 to 4, or walk off to get up again", Ink.Italic, 15.5f, Ink.Faded); Ink.Close();
    }

    /// <summary>A little engraving of the sky at that hour over the same few hills.</summary>
    static void Sky(ImDrawListPtr d, int hour, float x, float y, float w, float h, float a)
    {
        var s = Ink.S; var (top, low) = hour switch { 7 => (0x9DB8C4u, 0xF2C79Au), 12 => (0x7FA9C2u, 0xD6E2DCu), 18 => (0x6B5A7Cu, 0xE8965Au), _ => (0x141A2Eu, 0x35405Au) }; d.AddRectFilledMultiColor(Ink.F(x, y), Ink.F(x + w, y + h), Ink.C(top, a), Ink.C(top, a), Ink.C(low, a), Ink.C(low, a)); d.PushClipRect(Ink.F(x, y), Ink.F(x + w, y + h), true);
        var (sx, sy) = hour switch { 7 => (0.28f, 0.70f), 12 => (0.5f, 0.24f), 18 => (0.74f, 0.68f), _ => (0.70f, 0.30f) }; float cx = x + w * sx, cy = y + h * sy, r = 13 * s;
        if (hour == 22) { for (var i = 0; i < 26; i++) { float u = Mx.Hash01(i, 3, 7), v = Mx.Hash01(i, 9, 5); d.AddCircleFilled(Ink.F(x + u * w, y + v * h * 0.7f), (0.7f + Mx.Hash01(i, 1, 2) * 0.9f) * s, Ink.C(0xF4EBD2, a * (0.5f + 0.5f * MathF.Sin(Ink.T * 1.6f + i))), 6); } d.AddCircleFilled(Ink.F(cx, cy), r, Ink.C(0xF2E8CC, a), 24); d.AddCircleFilled(Ink.F(cx + r * 0.45f, cy - r * 0.2f), r * 0.9f, Ink.C(0x1C2338, a), 24); }
        else { var sun = hour == 12 ? 0xFFF4D0u : hour == 7 ? 0xFFE2A8u : 0xFFC070u; for (var i = 0; i < 16; i++) { var q = i * MathF.PI / 8 + Ink.T * 0.08f; float r0 = r * 1.35f, r1 = r * (i % 2 == 0 ? 2.5f : 1.9f); d.AddLine(Ink.F(cx + MathF.Cos(q) * r0, cy + MathF.Sin(q) * r0), Ink.F(cx + MathF.Cos(q) * r1, cy + MathF.Sin(q) * r1), Ink.C(sun, a * 0.75f), 1.6f * s); } d.AddCircleFilled(Ink.F(cx, cy), r, Ink.C(sun, a), 28); }
        uint far = hour == 22 ? 0x232B40u : hour == 18 ? 0x6A4A56u : 0x8E9A78u, near = hour == 22 ? 0x10131Eu : hour == 18 ? 0x3A2A34u : 0x566040u; void Hills(float lift, float amp, float wave, uint c) { var n = 28; for (var i = 0; i < n; i++) { float u0 = i / (float)n, u1 = (i + 1) / (float)n; float H(float u) => y + h * (lift - amp * (MathF.Sin(u * wave) + 0.5f * MathF.Sin(u * wave * 2.3f + 1))); d.AddQuadFilled(Ink.F(x + u0 * w, H(u0)), Ink.F(x + u1 * w + 0.6f, H(u1)), Ink.F(x + u1 * w + 0.6f, y + h), Ink.F(x + u0 * w, y + h), Ink.C(c, a)); } } Hills(0.74f, 0.05f, 6, far); Hills(0.88f, 0.03f, 4.1f, near);
        float bx = x + w * 0.44f, by = y + h * 0.90f, bw = 24 * s, bh = 13 * s; var ink = Ink.C(hour == 22 ? 0x06080Eu : 0x2A1C14u, a); d.AddRectFilled(Ink.F(bx, by - bh), Ink.F(bx + bw, by), ink); d.AddTriangleFilled(Ink.F(bx - 3 * s, by - bh), Ink.F(bx + bw / 2, by - bh - 10 * s), Ink.F(bx + bw + 3 * s, by - bh), ink); d.AddRectFilled(Ink.F(bx + bw * 0.72f, by - bh - 12 * s), Ink.F(bx + bw * 0.84f, by - bh - 2 * s), ink); if (hour != 12) d.AddRectFilled(Ink.F(bx + 5 * s, by - bh + 4 * s), Ink.F(bx + 10 * s, by - bh + 9 * s), Ink.C(0xFFC860, a)); d.PopClipRect(); d.AddRect(Ink.F(x, y), Ink.F(x + w, y + h), Ink.C(Ink.Black, 0.8f * a), 0, default, 1.6f * s);
    }

    /// <summary>The eyelids: closes over the picture as sleep comes, and shows the hours going by.</summary>
    void Eyelids(bool asleep)
    {
        _dark = Mx.MoveToward(_dark, asleep ? 1 : 0, Dt * (asleep ? 0.9f : 1.5f)); if (_dark <= 0.001f) return; var d = ImGui.GetBackgroundDrawList(); var io = ImGui.GetIO().DisplaySize; var s = Ink.S; var k = Mx.Smooth(0, 1, _dark); d.AddRectFilled(Ink.F(0, 0), io, Ink.C(0x050308, 0.62f * k)); var lid = io.Y * 0.16f * k; d.AddRectFilled(Ink.F(0, 0), Ink.F(io.X, lid), Ink.C(0x050308, 1)); d.AddRectFilled(Ink.F(0, io.Y - lid), io, Ink.C(0x050308, 1));
        if (!asleep) return; void Mid(string t, ImFontPtr f, float size, float y, uint c) { var z = Ink.Size(f, size, t).X; Ink.Over(d, t, f, size, (io.X - z) / 2, y, c, k); } Mid(Cal.Clock(W.Time), Ink.Head, 44, io.Y * 0.40f, Ink.Sheet); var until = World.Wakings.FirstOrDefault(z => (int)(W.Me.Until % 1440) == z.Hour * 60).Name; Mid(until == null ? "Sleeping" : $"Sleeping until {(Cal.Day(W.Me.Until) > W.Day && W.Hour < 18 ? "tomorrow " : "")}{until.ToLowerInvariant()}", Ink.Italic, 23, io.Y * 0.40f + 54 * s, Ink.Shade); Mid("Press E to get up", Ink.Italic, 17, io.Y - lid + 12 * s, Ink.Shade);
        float w = 460 * s, x0 = (io.X - w) / 2, y0 = io.Y * 0.40f + 98 * s; var left = Math.Clamp((float)(1 - (W.Me.Until - W.Time) / Math.Max(1, W.Me.Until - _fellAsleep)), 0, 1); d.AddLine(Ink.F(x0, y0), Ink.F(x0 + w, y0), Ink.C(Ink.Sheet, 0.35f * k), 2 * s); d.AddLine(Ink.F(x0, y0), Ink.F(x0 + w * left, y0), Ink.C(Ink.Sheet, 0.9f * k), 2 * s); Ink.Diamond(d, x0 + w * left, y0, 6 * s, Ink.C(Ink.Sheet, k));
    }
    double _fellAsleep;
}
