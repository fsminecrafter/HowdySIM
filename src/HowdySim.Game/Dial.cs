using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>
/// The dial of a vault, and an ear against the door. Turned slowly it speaks a little louder near the right number; leaning
/// on the wheel there drops a bolt. What has been found stays found.
/// </summary>
public sealed partial class App
{
    float _spin, _ear, _slip, _boltT; int _notch = -1; bool _turning; float _turnFrom;

    void DialPage()
    {
        var b = W.B(_pageId); var me = W.Player; if (b?.Biz == null || me.In != b.Id || b.Strong is not { Open: false } v || W.Busy != null) { Page = Leaf.None; _spin = 0; return; }
        if (!Ink.Open("dial", 540, 716, "The vault")) Page = Leaf.None; var s = Ink.S; var d = ImGui.GetWindowDrawList(); var io = ImGui.GetIO();
        // what is known so far
        Ink.Centre(v.Told ? $"The clerk said {v.Combo[0]}, {v.Combo[1]}, {v.Combo[2]}" : v.Got == 0 ? "Three numbers. Turn it slowly, and listen." : v.Got == 1 ? "One bolt is back. Two to go." : "Two bolts are back. One to go.", Ink.Italic, 18, v.Told ? Ink.Green : Ink.Faded); Ink.Gap(4);
        var p = ImGui.GetCursorScreenPos(); var cx = p.X + Ink.Width / 2; for (var i = 0; i < 3; i++) { var x = cx + (i - 1) * 92 * s; var on = i < v.Got; d.AddRectFilled(Ink.F(x - 36 * s, p.Y), Ink.F(x + 36 * s, p.Y + 40 * s), Ink.C(on ? 0x2E2A24 : 0xCDBE98u), 3 * s); d.AddRect(Ink.F(x - 36 * s, p.Y), Ink.F(x + 36 * s, p.Y + 40 * s), Ink.C(Ink.Black, i == v.Got ? 1 : 0.5f), 3 * s, default, (i == v.Got ? 2.4f : 1.2f) * s); var q = on ? $"{v.Combo[i]:00}" : "?"; var z = Ink.Size(Ink.Bold, 24, q); d.AddText(Ink.Bold, 24 * s, Ink.F(x - z.X / 2, p.Y + 20 * s - z.Y / 2), Ink.C(on ? 0xE8C66Au : Ink.Faded), q); }
        ImGui.Dummy(Ink.F(10, 50 * s));
        // the dial itself
        p = ImGui.GetCursorScreenPos(); var r = 172 * s; var c = new Vector2(p.X + Ink.Width / 2, p.Y + r + 12 * s); ImGui.InvisibleButton("face"u8, Ink.F(Ink.Width, 2 * r + 24 * s)); var over = ImGui.IsItemHovered(); var m = new Vector2(io.MousePos.X, io.MousePos.Y) - c;
        var was = v.At; var by = 0f; var want = 0f; if (Down(ImGuiKey.D) || Down(ImGuiKey.RightArrow)) want = 1; if (Down(ImGuiKey.A) || Down(ImGuiKey.LeftArrow)) want -= 1; want *= io.KeyShift ? 34 : 9; _spin = Mx.MoveToward(_spin, want, Dt * (want == 0 ? 120 : 46)); by += _spin * Dt; if (over && io.MouseWheel != 0) by += io.MouseWheel * 0.5f;
        var a0 = MathF.Atan2(m.Y, m.X); if (over && ImGui.IsMouseClicked(ImGuiMouseButton.Left) && m.Length() > r * 0.34f) { _turning = true; _turnFrom = a0; } if (_turning) { if (!ImGui.IsMouseDown(ImGuiMouseButton.Left)) _turning = false; else { by -= MathF.IEEERemainder(a0 - _turnFrom, MathF.Tau) / MathF.Tau * 100; _turnFrom = a0; } }
        W.By.Dial(b, by); var speed = Dt > 0 ? MathF.Abs(by) / Dt : 0; var feel = W.Feel(b); var hush = 1 - Mx.Sat((speed - 8) / 22); _ear = Mx.Lerp(_ear, feel * hush, 1 - MathF.Exp(-Dt * 9)); if ((int)v.At != _notch) { _notch = (int)v.At; if (by != 0) _sound?.Notch(0.16f + 0.5f * feel * hush, 1.5f - 0.75f * feel * hush); }
        // lean on it
        _slip = Math.Max(0, _slip - Dt * 2.2f); _boltT = Math.Max(0, _boltT - Dt * 1.6f); var lean = Hit(ImGuiKey.E) || Hit(ImGuiKey.Enter) || over && ImGui.IsMouseClicked(ImGuiMouseButton.Left) && m.Length() < r * 0.3f;
        Vector2 At(float n, float rad) { var a = (n - v.At) / 100 * MathF.Tau - MathF.PI / 2; return c + new Vector2(MathF.Cos(a), MathF.Sin(a)) * rad; } float2 F(Vector2 q) => Ink.F(q.X, q.Y); var jolt = _slip > 0 ? MathF.Sin(_slip * 40) * 4 * s * _slip : 0; c.X += jolt;
        d.AddCircleFilled(Ink.F(c.X + 4 * s, c.Y + 8 * s), r + 6 * s, Ink.C(0, 0.28f), 96); d.AddCircleFilled(F(c), r + 6 * s, Ink.C(0x4A4E50), 96); d.AddCircleFilled(F(c), r, Ink.C(0x1E2022), 96); d.AddCircle(F(c), r + 2 * s, Ink.C(0x9AA0A2, 0.6f), 96, 1.6f * s);
        for (var i = 0; i < 100; i++) { var big = i % 10 == 0; var mid = i % 5 == 0; d.AddLine(F(At(i, r - 5 * s)), F(At(i, r - (big ? 24 : mid ? 18 : 12) * s)), Ink.C(0xE9E4D2, big ? 1 : 0.7f), (big ? 2.4f : 1.3f) * s); if (big) { var q = $"{i}"; var z = Ink.Size(Ink.Bold, 19, q); var o = At(i, r - 40 * s); d.AddText(Ink.Bold, 19 * s, Ink.F(o.X - z.X / 2, o.Y - z.Y / 2), Ink.C(0xE9E4D2), q); } }
        d.AddCircleFilled(F(c), r * 0.62f, Ink.C(0x34383A), 72); d.AddCircle(F(c), r * 0.62f, Ink.C(0x0C0D0E, 0.8f), 72, 2 * s); for (var i = 0; i < 40; i++) { var a = (i / 40f - v.At / 100) * MathF.Tau; var u = new Vector2(MathF.Cos(a), MathF.Sin(a)); d.AddLine(F(c + u * r * 0.56f), F(c + u * r * 0.62f), Ink.C(0x5C6264), 2 * s); }
        for (var i = 0; i < 3; i++) { var a = -v.At / 100 * MathF.Tau + i * MathF.Tau / 3; var u = new Vector2(MathF.Cos(a), MathF.Sin(a)); d.AddLine(F(c), F(c + u * r * 0.44f), Ink.C(0xB08A3A), 9 * s); d.AddLine(F(c), F(c + u * r * 0.44f), Ink.C(0xE0BC62), 4 * s); d.AddCircleFilled(F(c + u * r * 0.44f), 12 * s, Ink.C(0xB08A3A), 24); d.AddCircleFilled(F(c + u * r * 0.44f - new Vector2(3, 3) * s), 5 * s, Ink.C(0xF2DC9A), 16); }
        d.AddCircleFilled(F(c), 24 * s, Ink.C(0x8E6C28), 32); d.AddCircleFilled(F(c), 19 * s, Ink.C(_boltT > 0 ? 0xF2DC9Au : 0xC8A04Au), 32); d.AddTriangleFilled(Ink.F(c.X, c.Y - r + 3 * s), Ink.F(c.X - 10 * s, c.Y - r - 17 * s), Ink.F(c.X + 10 * s, c.Y - r - 17 * s), Ink.C(Ink.Red));
        // the ear: a needle that trembles louder near the notch
        Ink.Gap(6); p = ImGui.GetCursorScreenPos(); var w = 300 * s; var x0 = p.X + Ink.Width / 2 - w / 2; d.AddRectFilled(Ink.F(x0, p.Y + 6 * s), Ink.F(x0 + w, p.Y + 14 * s), Ink.C(Ink.Black, 0.16f), 4 * s); var shake = _ear * (1 + 0.10f * MathF.Sin(Ink.T * 47) + 0.06f * MathF.Sin(Ink.T * 83)); d.AddRectFilled(Ink.F(x0, p.Y + 6 * s), Ink.F(x0 + w * Mx.Sat(shake), p.Y + 14 * s), Ink.C(_ear > 0.86f ? Ink.Green : _ear > 0.5f ? Ink.Brass : Ink.Faded), 4 * s); for (var i = 1; i < 10; i++) d.AddLine(Ink.F(x0 + w * i / 10, p.Y + 4 * s), Ink.F(x0 + w * i / 10, p.Y + 16 * s), Ink.C(Ink.Black, 0.25f), 1); var word = speed > 24 ? "Too fast to hear anything" : _ear > 0.86f ? "There. Something is loose behind it" : _ear > 0.3f ? "A faint scrape" : "Nothing"; ImGui.Dummy(Ink.F(10, 20 * s)); Ink.Centre(_slip > 0.2f ? "Wrong. The dial jumps out of your fingers." : word, Ink.Italic, 17, _slip > 0.2f ? Ink.Red : Ink.Black); Ink.Gap(2);
        if (Ink.Button("Lean on the wheel", 190, true, true, size: 18)) lean = true; Ink.Beside(14); Ink.Say($"No. {(int)v.At:00}", Ink.Bold, 22); if (W.Me.Raid is { } j) { Ink.Beside(16); Folk(d, j, ImGui.GetCursorScreenPos().X, ImGui.GetCursorScreenPos().Y + 13 * s, s, Ink.C(Ink.Black)); ImGui.NewLine(); }
        Ink.Say("A and D turn it, Shift turns it fast, or drag it round. E leans on the wheel. Esc steps away, and the dial stays as it is.", Ink.Italic, 14.5f, Ink.Faded); Ink.Close();
        if (lean) W.By.TryDial(b).Then(right => { if (right) { _boltT = 1; if (v.Open) { Page = Leaf.None; _spin = 0; } } else _slip = 1; });
    }

    static uint MoodOf(Held h) => h.T < World.Calm ? 0x3E8A3Au : h.T < World.Restless ? 0xD6A21Eu : 0xC8281Cu;

    /// <summary>A dot for everybody in the bank, in the colour of their nerve.</summary>
    void Folk(ImDrawListPtr d, Raid j, float x, float y, float s, uint edge)
    {
        foreach (var h in j.Folk.OrderBy(h => h.T)) { if (W.P(h.Id) is not { Alive: true }) continue; d.AddCircleFilled(Ink.F(x + 6 * s, y), 6.4f * s, edge, 18); d.AddCircleFilled(Ink.F(x + 6 * s, y), 5 * s, Ink.C(MoodOf(h)), 18); x += 16 * s; }
    }
    /// <summary>How the robbery stands, under the map in the corner.</summary>
    float RaidNote(ImDrawListPtr d, float rx, float ry, float s)
    {
        if (W.Me.Raid is not { } j || W.B(j.B) is not { } b) return ry; var inside = W.Player.In == b.Id; var worst = j.Folk.Where(h => W.P(h.Id) is { Alive: true }).Select(h => h.T).DefaultIfEmpty(0).Max(); var q = j.Told ? "The law has been told" : !inside && j.OutAt >= 0 ? $"The alarm goes up in {Math.Max(0, (int)(World.Alarm - (W.Time - j.OutAt)))} s" : worst >= World.Restless ? "Somebody is off to tell" : worst >= World.Calm ? $"Somebody will run in {(int)(World.Restless - worst)} s" : j.Folk.Count == 0 ? "Nobody here" : $"They stay quiet for {(int)(World.Calm - worst)} s";
        var z = Ink.Size(Ink.Bold, 16.5f, q); var n = j.Folk.Count(h => W.P(h.Id) is { Alive: true }); var w = MathF.Max(z.X, n * 16 * s) + 30 * s; Ink.Sheet_(d, rx - w, ry, w, 56 * s, 1, false); d.AddText(Ink.Bold, 16.5f * s, Ink.F(rx - w + 15 * s, ry + 7 * s), Ink.C(j.Told || worst >= World.Calm ? Ink.Red : Ink.Black), q); Folk(d, j, rx - w + 15 * s, ry + 40 * s, s, Ink.C(Ink.Black)); return ry + 64 * s;
    }
}
