using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>The line above the map where one writes what one is looking for, and the slip of paper with the answers.</summary>
public sealed partial class App
{
    readonly ImInputString _seekLine = new(48); string _sought = ""; List<Found> _finds = []; bool _findsOpen; int _findAt; float _seekT; Vector4 _findBox;

    /// <summary>The field itself. Goes above the map, and keeps the answers up to date while somebody writes.</summary>
    void SeekField(float w)
    {
        var enter = Ink.Field("seek", _seekLine, w, "Look for a town, a shop, a name, or what you want to buy", false, true); var typing = ImGui.IsItemActive() || Typing; var now = _seekLine.ToString().Trim();
        if (now != _sought) { _sought = now; _finds = W.Seek(now); _findsOpen = now.Length > 0; _findAt = 0; } else if (_findsOpen && (_seekT -= Dt) < 0) { _seekT = 2; _finds = W.Seek(now); } if (typing && now.Length > 0 && ImGui.IsMouseClicked(ImGuiMouseButton.Left)) _findsOpen = true;
        if (_findsOpen && _finds.Count > 0) { if (ImGui.IsKeyPressed(ImGuiKey.DownArrow)) _findAt = (_findAt + 1) % _finds.Count; if (ImGui.IsKeyPressed(ImGuiKey.UpArrow)) _findAt = (_findAt + _finds.Count - 1) % _finds.Count; if (enter) GoFor(_finds[Math.Min(_findAt, _finds.Count - 1)]); }
        if (_seekLine.IsEmpty) return; Ink.Beside(8); if (Ink.Button("Clear", 80, size: 16)) { _seekLine.Clear(); _sought = ""; _finds = []; _findsOpen = false; }
    }

    /// <summary>Sets the mark on what was found and turns the map to it.</summary>
    void GoFor(Found f) { _goal = f.At; _goalName = f.Name; _mapAt = f.At; _mapZ = Math.Clamp(World.S / f.Span, 1, World.S / 146f); _findsOpen = false; Say($"{f.Name} is marked on your map.", 4); }

    /// <summary>Is the mouse on the slip with the answers? Then the map below has to leave it alone.</summary>
    bool OnSlip { get { var m = ImGui.GetIO().MousePos; return _findsOpen && _sought.Length > 0 && m.X >= _findBox.X && m.Y >= _findBox.Y && m.X <= _findBox.Z && m.Y <= _findBox.W; } }

    /// <summary>The answers, on a slip laid over the corner of the map.</summary>
    void SeekSlip(ImDrawListPtr d, float2 p)
    {
        if (!_findsOpen || _sought.Length == 0) return; var s = Ink.S; float w = 480 * s, row = 45 * s, x = p.X + 8 * s, y = p.Y + 8 * s; var n = Math.Max(1, _finds.Count); var h = (_finds.Count == 0 ? 42 * s : n * row) + 12 * s; _findBox = new(x, y, x + w, y + h); d.AddRectFilled(Ink.F(x + 4 * s, y + 6 * s), Ink.F(x + w + 4 * s, y + h + 6 * s), Ink.C(0x0A0604, 0.35f), 4 * s); d.AddRectFilled(Ink.F(x, y), Ink.F(x + w, y + h), Ink.C(Ink.Sheet), 4 * s); d.AddRect(Ink.F(x, y), Ink.F(x + w, y + h), Ink.C(Ink.Black, 0.8f), 4 * s, default, 1.4f * s);
        if (_finds.Count == 0) { d.AddText(Ink.Italic, 18 * s, Ink.F(x + 14 * s, y + 14 * s), Ink.C(Ink.Faded), "Nobody has heard of anything like that."u8); return; } var m = ImGui.GetIO().MousePos;
        for (var i = 0; i < _finds.Count; i++)
        {
            var f = _finds[i]; var ry = y + 6 * s + i * row; var on = OnSlip && m.Y >= ry && m.Y < ry + row; if (on) _findAt = i; if (i == _findAt) d.AddRectFilled(Ink.F(x + 4 * s, ry), Ink.F(x + w - 4 * s, ry + row), Ink.C(0x8A6A3A, 0.22f), 3 * s); var far = Vector2.Distance(f.At, W.Player.Pos) / 1609.344f; var dist = far < 0.095f ? "close by" : far < 10 ? $"{far:0.0} miles" : $"{far:0} miles"; var dw = Ink.Size(Ink.Italic, 15, dist).X; var left = x + 14 * s;
            if (W.B(f.Building) is { Biz: not null } b && Marked(b)) { Mark(d, b, x + 25 * s, ry + row / 2, 13 * s); left = x + 48 * s; } string Cut(string t, ImFontPtr font, float z, float room) { while (t.Length > 4 && Ink.Size(font, z, t).X > room) t = t[..^2].TrimEnd() + "."; return t; }
            d.AddText(Ink.Bold, 18 * s, Ink.F(left, ry + 3 * s), Ink.C(Ink.Black), Cut(f.Name, Ink.Bold, 18, x + w - 26 * s - dw - left)); d.AddText(Ink.Italic, 15 * s, Ink.F(left, ry + 23 * s), Ink.C(Ink.Faded), Cut(f.Note, Ink.Italic, 15, x + w - 14 * s - left)); d.AddText(Ink.Italic, 15 * s, Ink.F(x + w - 14 * s - dw, ry + 5 * s), Ink.C(Ink.Faded), dist);
            if (on && ImGui.IsMouseClicked(ImGuiMouseButton.Left)) { GoFor(f); return; }
        }
    }
}
