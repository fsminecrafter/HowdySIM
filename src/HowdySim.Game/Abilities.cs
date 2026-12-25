using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>What you are good at. In the first minute the steps are handed out here, and afterwards the page keeps the score.</summary>
public sealed partial class App
{
    static string Several(int n) => n == 1 ? "One step" : $"{new[] { "No", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten" }[Math.Clamp(n, 0, 10)]} steps";

    /// <param name="making">Off the train a step can be taken back again. Later, what is given is given.</param>
    void Abilities(bool making)
    {
        var m = W.Me; var s = Ink.S; Ink.Say(m.Spare > 0 ? $"{Several(m.Spare)} to give out. The rest you learn by doing." : making ? "All given out. The rest you learn by doing." : "You learn by doing.", Ink.Italic, 18, m.Spare > 0 ? Ink.Red : Ink.Faded); Ink.Gap(making ? 6 : 10);
        for (var i = 0; i < Knacks.N; i++)
        {
            var k = (Knack)i; var n = m.Knack[i]; var (name, about, how) = Knacks.Of[i]; var d = ImGui.GetWindowDrawList(); var p = ImGui.GetCursorScreenPos(); var w = Ink.Width; var need = Knacks.Need(n); var full = n >= Knacks.Most;
            d.AddText(Ink.Bold, 20 * s, Ink.F(p.X, p.Y), Ink.C(Ink.Black), name); var x0 = p.X + (making ? 128 : 170) * s; for (var j = 0; j < Knacks.Most; j++) { var c = Ink.F(x0 + (10 + j * 20) * s, p.Y + 13 * s); var r = 7.5f * s; Ink.Diamond(d, c.X, c.Y, r, Ink.C(j < n ? Ink.Red : Ink.Black, j < n ? 1 : 0.16f)); if (j == n && m.Drill[i] > 0.01f) { d.PushClipRect(Ink.F(c.X - r, c.Y - r), Ink.F(c.X - r + r * 2 * Mx.Sat(m.Drill[i] / need), c.Y + r), true); Ink.Diamond(d, c.X, c.Y, r, Ink.C(Ink.Brass)); d.PopClipRect(); } }
            // the buttons sit at the end of the line, so the page does not jump when the last step is given
            var right = p.X + w; if (making) { ImGui.SetCursorScreenPos(Ink.F(right - 74 * s, p.Y - 2 * s)); ImGui.PushID(i * 2 + 1); if (Ink.Button("−", 34, n > 0, size: 17)) { W.By.Spend(k, -1); _sound?.Click(); } ImGui.PopID(); }
            if (making || m.Spare > 0) { ImGui.SetCursorScreenPos(Ink.F(right - 35 * s, p.Y - 2 * s)); ImGui.PushID(i * 2 + 2); if (Ink.Button("+", 34, m.Spare > 0 && !full, m.Spare > 0 && !full, size: 17)) { W.By.Spend(k, 1); _sound?.Click(); } ImGui.PopID(); }
            ImGui.SetCursorScreenPos(Ink.F(p.X, p.Y + 28 * s)); var worth = Knacks.Worth(k, n); Ink.Say($"{about} Now: {worth}.", 17); if (!making) Ink.Say(full ? "There is nothing left to learn." : $"{how} {m.Drill[i] / need * 100:0}% of the way to {n + 1}.", Ink.Italic, 16.5f, Ink.Faded); Ink.Gap(making ? 9 : 5); if (!making) { Ink.Hair(2); Ink.Gap(4); }
        }
    }
}
