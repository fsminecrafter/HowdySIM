using Brutal.ImGuiApi;
using Brutal.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>
/// The look of everything printed on the screen: rag paper, black ink, thick-and-thin rules, dotted leaders, and
/// buttons that invert like a piece of type being pressed. All of it is drawn by hand over plain ImGui windows.
/// </summary>
public static class Ink
{
    public static float S = 1; public static ImFontPtr Body, Bold, Italic, Head, Hand, /* for codes, where a nought must not look like an O */ Key; public static ImTextureRef Paper; public static bool HasPaper; public static float T; static string _tip;

    public static uint C(uint rgb, float a = 1) => (uint)(Math.Clamp(a, 0, 1) * 255) << 24 | (rgb & 255) << 16 | rgb & 0xFF00 | rgb >> 16 & 255;
    public const uint Black = 0x2A1C14, Faded = 0x7A6448, Red = 0x7C2418, Green = 0x3C5A38, Brass = 0xA87F34, Blue = 0x2F4A5E, Sheet = 0xE9DCBF, Shade = 0xD3C19B;
    static ImDrawListPtr D => ImGui.GetWindowDrawList();
    public static float2 F(float x, float y) => new(x, y);
    /// <summary>ImGui draws straight from the bytes, but a stray hash pair would be hidden in labels, so labels never carry text.</summary>
    static int _id; static string Id => "##k" + _id++;

    public static float2 Size(ImFontPtr f, float size, string s, float wrap = -1) { if (string.IsNullOrEmpty(s)) return F(0, size * S); var r = f.CalcTextSizeA(size * S, float.MaxValue, MathF.Max(0, wrap), s); return F(MathF.Ceiling(r.X), r.Y); } // ImGui.CalcTextSize rounds the size of the letters, and drawing does not
    public static void Frame(float w, float h, float dt, float ui) { S = Math.Clamp(MathF.Min(w / 1920f, h / 1080f), 0.62f, 2.4f) * ui; T += dt; _id = 0; _tip = null; }

    // ------------------------------------------------------------------ sheets of paper

    public static void Sheet_(ImDrawListPtr d, float x, float y, float w, float h, float a = 1, bool border = true, float dark = 0)
    {
        for (var i = 1; i <= 5; i++) d.AddRectFilled(F(x - i * 1.5f * S, y - i * 0.5f * S), F(x + w + i * 2.5f * S, y + h + i * 3.4f * S), C(0x100804, 0.075f * a), 3 * S);
        if (HasPaper) { var u = x * 0.00031f % 0.3f; var v = y * 0.00043f % 0.3f; d.AddImage(Paper, F(x, y), F(x + w, y + h), F(u, v), F(u + Math.Min(0.7f, w / 1500), v + Math.Min(0.7f, h / 1500)), C(0xFFFFFF, a)); } else d.AddRectFilled(F(x, y), F(x + w, y + h), C(Sheet, a));
        var e = 26 * S; uint o = C(0x6B4A22, 0.20f * a), z = C(0x6B4A22, 0); d.AddRectFilledMultiColor(F(x, y), F(x + w, y + e), o, o, z, z); d.AddRectFilledMultiColor(F(x, y + h - e), F(x + w, y + h), z, z, o, o); d.AddRectFilledMultiColor(F(x, y), F(x + e, y + h), o, z, z, o); d.AddRectFilledMultiColor(F(x + w - e, y), F(x + w, y + h), z, o, o, z); if (dark > 0) d.AddRectFilled(F(x, y), F(x + w, y + h), C(0x3A2412, dark));
        if (!border) return; var m = 7 * S; d.AddRect(F(x + m, y + m), F(x + w - m, y + h - m), C(Black, 0.85f * a), 0, default, 2.2f * S); m = 12 * S; d.AddRect(F(x + m, y + m), F(x + w - m, y + h - m), C(Black, 0.55f * a), 0, default, 1);
        foreach (var (cx, cy) in new[] { (x + 12 * S, y + 12 * S), (x + w - 12 * S, y + 12 * S), (x + 12 * S, y + h - 12 * S), (x + w - 12 * S, y + h - 12 * S) }) { Diamond(d, cx, cy, 8 * S, C(Sheet, a)); Diamond(d, cx, cy, 5.2f * S, C(Black, 0.85f * a)); Diamond(d, cx, cy, 2 * S, C(Sheet, a)); }
    }
    public static void Diamond(ImDrawListPtr d, float x, float y, float r, uint c) => d.AddQuadFilled(F(x, y - r), F(x + r, y), F(x, y + r), F(x - r, y), c);

    /// <summary>Starts a sheet in the middle of the screen, or wherever asked. Every Open needs a Close.</summary>
    public static bool Open(string id, float w, float h, string title, float px = 0.5f, float py = 0.5f, float pad = 34, bool cross = true)
    {
        var io = ImGui.GetIO(); w = Math.Min(w * S, io.DisplaySize.X - 16); h = Math.Min(h * S, io.DisplaySize.Y - 16); var x = MathF.Round((io.DisplaySize.X - w) * px); var y = MathF.Round((io.DisplaySize.Y - h) * py); ImGui.SetNextWindowPos(F(x, y)); ImGui.SetNextWindowSize(F(w, h)); ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, F(pad * S, (title == null ? pad : 24) * S)); ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f); ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, F(8 * S, 5 * S)); Bars();
        ImGui.Begin(id, ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoNav); Sheet_(D, x, y, w, h); var keep = true;
        if (title != null) { var c = ImGui.GetCursorScreenPos(); Centre(title.ToUpperInvariant(), Head, 30, Black, 2.5f); Ornament(); if (cross) { ImGui.SetCursorScreenPos(F(x + w - 52 * S, y + 22 * S)); if (Press(F(28 * S, 28 * S), out var hot)) keep = false; var q = F(x + w - 38 * S, y + 36 * S); var r = 7 * S; var k = C(hot ? Red : Black); D.AddLine(F(q.X - r, q.Y - r), F(q.X + r, q.Y + r), k, 2.4f * S); D.AddLine(F(q.X + r, q.Y - r), F(q.X - r, q.Y + r), k, 2.4f * S); } ImGui.SetCursorScreenPos(F(c.X, y + 92 * S)); } return keep;
    }
    public static void Close() { ImGui.End(); ImGui.PopStyleColor(5); ImGui.PopStyleVar(3); }
    static void Bars() { ImGui.PushStyleColor(ImGuiCol.ScrollbarBg, (ImColor8)C(Black, 0.07f)); ImGui.PushStyleColor(ImGuiCol.ScrollbarGrab, (ImColor8)C(Black, 0.45f)); ImGui.PushStyleColor(ImGuiCol.ScrollbarGrabHovered, (ImColor8)C(Black, 0.7f)); ImGui.PushStyleColor(ImGuiCol.ScrollbarGrabActive, (ImColor8)C(Red)); ImGui.PushStyleColor(ImGuiCol.ChildBg, (ImColor8)C(0, 0)); }

    /// <summary>A part of the sheet that scrolls by itself.</summary>
    public static void Pane(string id, float w, float h, Action inside) { ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarSize, 11 * S); if (ImGui.BeginChild(id, F(w * S, h * S), default, ImGuiWindowFlags.NoNav)) inside(); ImGui.EndChild(); ImGui.PopStyleVar(1); }
    public static float Width => ImGui.GetContentRegionAvail().X; public static float Left => ImGui.GetContentRegionAvail().Y;
    public static void Beside(float gap = 8) => ImGui.SameLine(0, gap * S); public static void Gap(float h) => ImGui.Dummy(F(1, h * S));

    // ------------------------------------------------------------------ type

    public static void Say(string s, ImFontPtr f, float size, uint col = Black, float wrap = 0, float a = 1) { if (s == null) return; var p = ImGui.GetCursorScreenPos(); var w = wrap > 0 ? wrap * S : Width; var z = Size(f, size, s, w); D.AddText(f, size * S, p, C(col, a), s, w); ImGui.Dummy(z); }
    public static void Say(string s, float size = 19, uint col = Black) => Say(s, Body, size, col);
    /// <summary>Breaks a text into lines no wider than w, so that each can be centred by itself.</summary>
    public static IEnumerable<string> Lines(string s, ImFontPtr f, float size, float w)
    {
        foreach (var part in (s ?? "").Split('\n')) { if (Size(f, size, part).X <= w) { yield return part; continue; } var line = ""; foreach (var word in part.Split(' ')) { var t = line.Length == 0 ? word : line + " " + word; if (line.Length > 0 && Size(f, size, t).X > w) { yield return line; line = word; } else line = t; } if (line.Length > 0) yield return line; }
    }
    public static void Centre(string s, ImFontPtr f, float size, uint col = Black, float track = 0)
    {
        var p = ImGui.GetCursorScreenPos(); var w = Width; if (track <= 0) { var y = p.Y; foreach (var line in Lines(s, f, size, w)) { var z = Size(f, size, line); D.AddText(f, size * S, F(p.X + (w - z.X) / 2, y), C(col), line); y += z.Y; } ImGui.Dummy(F(w, y - p.Y)); return; }
        var sum = 0f; foreach (var c in s) sum += Size(f, size, c.ToString()).X + track * S; var fit = sum > w - 90 * S ? (w - 90 * S) / sum : 1; var x = p.X + (w - sum * fit) / 2; foreach (var c in s) { var t = c.ToString(); D.AddText(f, size * S * fit, F(x, p.Y), C(col), t); x += (Size(f, size, t).X + track * S) * fit; } ImGui.Dummy(F(w, size * S));
    }
    public static void Rule(float gap = 5) { Gap(gap); var p = ImGui.GetCursorScreenPos(); var w = Width; D.AddLine(p, F(p.X + w, p.Y), C(Black, 0.75f), 1.8f * S); D.AddLine(F(p.X, p.Y + 3.4f * S), F(p.X + w, p.Y + 3.4f * S), C(Black, 0.5f), 1); Gap(gap + 4); }
    public static void Hair(float gap = 4) { Gap(gap); var p = ImGui.GetCursorScreenPos(); D.AddLine(p, F(p.X + Width, p.Y), C(Black, 0.28f), 1); Gap(gap); }
    public static void Ornament() { Gap(3); var p = ImGui.GetCursorScreenPos(); var w = Width; var c = p.X + w / 2; var y = p.Y + 5 * S; D.AddLine(F(c - 150 * S, y), F(c - 16 * S, y), C(Black, 0.6f), 1.4f * S); D.AddLine(F(c + 16 * S, y), F(c + 150 * S, y), C(Black, 0.6f), 1.4f * S); Diamond(D, c, y, 6 * S, C(Red)); Diamond(D, c - 14 * S, y, 3 * S, C(Black)); Diamond(D, c + 14 * S, y, 3 * S, C(Black)); Gap(12); }
    public static void Label(string s, uint col = Faded) => Say(s.ToUpperInvariant(), Bold, 13.5f, col);

    // ------------------------------------------------------------------ things to press

    public static readonly List<System.Numerics.Vector4> Spots = new(); public static bool Spotting; // where a page can be pressed, for the restless hands
    static void Spot(float w, float h) { if (Spotting) { var p = ImGui.GetCursorScreenPos(); Spots.Add(new(p.X, p.Y, w, h)); } }
    public static bool Press(float2 size, out bool hot, bool on = true) { if (on) Spot(size.X, size.Y); var hit = ImGui.InvisibleButton(Id, F(Math.Max(1, size.X), Math.Max(1, size.Y))); hot = on && ImGui.IsItemHovered(); if (hit && on) Click?.Invoke(); return hit && on; }
    public static Action Click;
    /// <summary>The little cross that shuts a page.</summary>
    public static bool Cross() { var p = ImGui.GetCursorScreenPos(); var hit = Press(F(26 * S, 26 * S), out var hot); var q = F(p.X + 13 * S, p.Y + 13 * S); var r = 7 * S; var k = C(hot ? Red : Black); D.AddLine(F(q.X - r, q.Y - r), F(q.X + r, q.Y + r), k, 2.4f * S); D.AddLine(F(q.X + r, q.Y - r), F(q.X - r, q.Y + r), k, 2.4f * S); return hit; }
    /// <summary>A framed picture that can be pressed; what is on it is up to the caller.</summary>
    public static bool Card(float w, float h, bool on, Action<ImDrawListPtr, float, float, float, bool> draw, bool picked = false, string tip = null)
    {
        var p = ImGui.GetCursorScreenPos(); var hit = Press(F(w * S, h * S), out var hot, on); if (tip != null && ImGui.IsItemHovered()) _tip = tip; var q = F(p.X + w * S, p.Y + h * S); var deep = hot && ImGui.IsItemActive(); D.AddRectFilled(p, q, C(hot ? 0xFFF6DEu : Shade, hot ? 0.75f : picked ? 0.75f : 0.28f)); D.AddRect(p, q, C(hot || picked ? Red : Black, on ? hot || picked ? 0.95f : 0.55f : 0.25f), 0, default, (hot || picked ? 2.4f : 1.2f) * S); draw(D, p.X, p.Y + (deep ? 1.5f * S : 0), w * S, hot); return hit;
    }

    public static bool Button(string s, float w = 0, bool on = true, bool main = false, string tip = null, float size = 17)
    {
        var z = Size(Bold, size, s); var p = ImGui.GetCursorScreenPos(); var bw = w > 0 ? w * S : w < 0 ? Width : z.X + 30 * S; var bh = z.Y + 13 * S; var hit = Press(F(bw, bh), out var hot, on); var held = hot && ImGui.IsItemActive(); var q = F(p.X + bw, p.Y + bh); var ink = main ? Red : Black;
        if (hot || main) { D.AddRectFilled(p, q, C(hot ? main ? 0x9A3020u : Black : ink, held ? 0.8f : 1)); D.AddRect(F(p.X + 3 * S, p.Y + 3 * S), F(q.X - 3 * S, q.Y - 3 * S), C(Sheet, 0.5f), 0, default, 1); } else { D.AddRectFilled(p, q, C(0xFFF6DE, on ? 0.35f : 0.1f)); D.AddRect(p, q, C(ink, on ? 0.8f : 0.3f), 0, default, 1.5f * S); }
        var fit = z.X > bw - 12 * S ? (bw - 12 * S) / z.X : 1; D.AddText(Bold, size * S * fit, F(p.X + (bw - z.X * fit) / 2, p.Y + (bh - z.Y * fit) / 2), C(hot || main ? Sheet : ink, on ? 1 : 0.4f), s); if (tip != null && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) _tip = tip; return hit;
    }

    /// <summary>One line of a printed list: name, dots, figure. Can be pressed if asked.</summary>
    public static bool Row(string left, string right, bool press = false, bool picked = false, uint col = Black, string tip = null, float size = 18, string note = null)
    {
        var p = ImGui.GetCursorScreenPos(); var w = Width; var zr = Size(Body, size, right ?? ""); var full = w - (string.IsNullOrEmpty(right) ? 0 : zr.X + 22 * S); var zl = Size(picked ? Bold : Body, size, left); var fit = zl.X > full && zl.X > 0 ? Math.Max(0.6f, full / zl.X) : 1; var h = zl.Y + 5 * S; var hit = false; var hot = false; if (press) hit = Press(F(w, h), out hot); else ImGui.Dummy(F(w, h)); if (tip != null && ImGui.IsItemHovered()) _tip = tip;
        if (picked) D.AddRectFilled(F(p.X - 5 * S, p.Y), F(p.X + w + 2 * S, p.Y + h), C(Black, 0.13f)); if (hot) D.AddRectFilled(F(p.X - 5 * S, p.Y), F(p.X + w + 2 * S, p.Y + h), C(Red, 0.14f)); var ink = C(hot ? Red : col); var y = p.Y + 2 * S; D.AddText(picked ? Bold : Body, size * S * fit, F(p.X, y), ink, left); var x0 = p.X + zl.X * fit + 7 * S; if (note != null) { var zn = Size(Italic, size * 0.82f, note); if (x0 + zn.X < p.X + full) { D.AddText(Italic, size * 0.82f * S, F(x0, y + 2 * S), C(Faded), note); x0 += zn.X + 7 * S; } }
        if (string.IsNullOrEmpty(right)) return hit; for (var x = x0; x < p.X + w - zr.X - 7 * S; x += 6.5f * S) D.AddCircleFilled(F(x, p.Y + zl.Y - 4 * S), 0.85f * S, C(Black, 0.4f), 5); D.AddText(Body, size * S, F(p.X + w - zr.X, y), ink, right); return hit;
    }
    public static void Tabs(string[] names, ref int at, float size = 17)
    {
        var p0 = ImGui.GetCursorScreenPos(); var w = Width; for (var i = 0; i < names.Length; i++) { var z = Size(Bold, size, names[i]); var p = ImGui.GetCursorScreenPos(); if (Press(F(z.X + 26 * S, z.Y + 12 * S), out var hot)) at = i; if (i == at) D.AddRectFilled(p, F(p.X + z.X + 26 * S, p.Y + z.Y + 12 * S), C(Black)); D.AddText(Bold, size * S, F(p.X + 13 * S, p.Y + 6 * S), C(i == at ? Sheet : hot ? Red : Black), names[i]); if (i < names.Length - 1) Beside(0); }
        var y = p0.Y + Size(Bold, size, "X").Y + 12 * S; D.AddLine(F(p0.X, y), F(p0.X + w, y), C(Black), 2 * S); Gap(8);
    }
    public static void Meter(string name, float v, uint col, float w = 150, string tip = null)
    {
        var p = ImGui.GetCursorScreenPos(); var h = 17 * S; var lw = 64 * S; ImGui.Dummy(F(w * S + lw, h)); if (tip != null && ImGui.IsItemHovered()) _tip = tip; Gauge(D, name, v, col, p.X, p.Y, w, 64); }
    public static void Gauge(ImDrawListPtr d, string name, float v, uint col, float x, float y, float w, float lw, float a = 1)
    {
        v = Math.Clamp(v, 0, 1); lw *= S; w *= S; d.AddText(Bold, 13.5f * S, F(x, y), C(Black, a), name.ToUpperInvariant()); var x0 = x + lw; var y0 = y + 3 * S; var y1 = y + 12.5f * S; var low = v < 0.22f && MathF.Sin(T * 7) > 0; d.AddRectFilled(F(x0, y0), F(x0 + w, y1), C(Black, 0.16f * a)); d.AddRectFilled(F(x0, y0), F(x0 + w * v, y1), C(low ? Red : col, 0.9f * a)); for (var i = 1; i < 10; i++) d.AddLine(F(x0 + w * i / 10, y0), F(x0 + w * i / 10, y1), C(Sheet, 0.35f * a), 1); d.AddRect(F(x0, y0), F(x0 + w, y1), C(Black, 0.85f * a), 0, default, 1.2f * S);
    }
    public static bool Tick(string s, ref bool v) { var p = ImGui.GetCursorScreenPos(); var z = Size(Body, 18, s); var hit = Press(F(z.X + 32 * S, z.Y + 6 * S), out var hot); var b = 16 * S; var y = p.Y + (z.Y + 6 * S - b) / 2; D.AddRect(F(p.X, y), F(p.X + b, y + b), C(hot ? Red : Black), 0, default, 1.8f * S); if (v ^ hit) Diamond(D, p.X + b / 2, y + b / 2, 6 * S, C(Red)); D.AddText(Body, 18 * S, F(p.X + 26 * S, p.Y + 3 * S), C(hot ? Red : Black), s); if (hit) v = !v; return hit; }
    public static bool Slide(string s, ref float v, float lo, float hi, float w, string shown)
    {
        Say(s, 18); Beside(0); var p = ImGui.GetCursorScreenPos(); var z = 250 * S; ImGui.SetCursorScreenPos(F(ImGui.GetWindowPos().X + z, p.Y)); p = ImGui.GetCursorScreenPos(); Spot(w * S, 22 * S); ImGui.InvisibleButton(Id, F(w * S, 22 * S)); var act = ImGui.IsItemActive(); if (act) v = lo + (hi - lo) * Math.Clamp((ImGui.GetMousePos().X - p.X) / (w * S), 0, 1); var k = (v - lo) / (hi - lo); var y = p.Y + 12 * S; D.AddLine(F(p.X, y), F(p.X + w * S, y), C(Black, 0.7f), 2 * S); for (var i = 0; i <= 10; i++) D.AddLine(F(p.X + w * S * i / 10, y - 4 * S), F(p.X + w * S * i / 10, y + 4 * S), C(Black, 0.4f), 1); Diamond(D, p.X + w * S * k, y, 9 * S, C(act || ImGui.IsItemHovered() ? Red : Black)); D.AddText(Body, 17 * S, F(p.X + w * S + 18 * S, p.Y + 1 * S), C(Faded), shown); return act;
    }
    public static bool Field(string id, ImInputString text, float w, string hint = null, bool focus = false, bool enter = false, bool secret = false)
    {
        ImGui.PushFont(Hand, 25 * S); ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, F(10 * S, 4 * S)); ImGui.PushStyleColor(ImGuiCol.FrameBg, (ImColor8)C(0xFFF8E6, 0.6f)); ImGui.PushStyleColor(ImGuiCol.Text, (ImColor8)C(0x1F2A3C)); ImGui.PushStyleColor(ImGuiCol.TextSelectedBg, (ImColor8)C(Brass, 0.5f)); ImGui.PushStyleColor(ImGuiCol.InputTextCursor, (ImColor8)C(Red)); ImGui.SetNextItemWidth(w > 0 ? w * S : Width + w * S); if (focus) ImGui.SetKeyboardFocusHere(); Spot(200 * S, 30 * S); var p = ImGui.GetCursorScreenPos(); var hit = ImGui.InputText("##" + id, text, secret ? ImGuiInputTextFlags.Password : default); if (enter) hit = ImGui.IsItemDeactivated() && (ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false)); /* not by ImGui's own flag, which keeps what is typed to itself until Enter, so that a button beside the field knew nothing of it */
        var z = ImGui.GetItemRectSize(); D.AddLine(F(p.X, p.Y + z.Y), F(p.X + z.X, p.Y + z.Y), C(Black, 0.8f), 1.6f * S); if (text.IsEmpty && hint != null && !ImGui.IsItemActive()) D.AddText(Italic, 18 * S, F(p.X + 11 * S, p.Y + 7 * S), C(Faded, 0.9f), hint); ImGui.PopStyleColor(4); ImGui.PopStyleVar(1); ImGui.PopFont(); return hit;
    }

    /// <summary>A little line chart, as a newspaper might print it.</summary>
    public static void Chart(float[] v, int head, float w, float h, uint col, float norm)
    {
        var p = ImGui.GetCursorScreenPos(); ImGui.Dummy(F(w * S, h * S)); var n = v.Length; float lo = norm, hi = norm; for (var i = 0; i < n; i++) if (v[i] > 0) { lo = MathF.Min(lo, v[i]); hi = MathF.Max(hi, v[i]); } hi += 0.0001f + (hi - lo) * 0.1f; lo -= (hi - lo) * 0.1f; float Y(float x) => p.Y + h * S * (1 - (x - lo) / (hi - lo)); D.AddLine(F(p.X, p.Y + h * S), F(p.X + w * S, p.Y + h * S), C(Black, 0.6f), 1); for (var x = 0f; x < w * S; x += 8 * S) D.AddLine(F(p.X + x, Y(norm)), F(p.X + x + 4 * S, Y(norm)), C(Black, 0.35f), 1);
        float2? last = null; for (var i = 0; i < n; i++) { var x = v[(head + i) % n]; if (x <= 0) continue; var q = F(p.X + w * S * i / (n - 1), Y(x)); if (last is { } l) D.AddLine(l, q, C(col), 1.8f * S); last = q; }
        if (last is { } e) D.AddCircleFilled(e, 2.8f * S, C(Red), 10);
    }

    // ------------------------------------------------------------------ on top of everything

    /// <summary>Text on the picture itself, with a dark edge so it can be read over anything.</summary>
    public static void Over(ImDrawListPtr d, string s, ImFontPtr f, float size, float x, float y, uint col, float a = 1) { foreach (var (i, j) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1), (1, 1), (2, 2) }) d.AddText(f, size * S, F(x + i * 1.3f * S, y + j * 1.3f * S), C(0x120A05, 0.6f * a), s); d.AddText(f, size * S, F(x, y), C(col, a), s); }
    public static void Tips()
    {
        if (_tip == null) return; var d = ImGui.GetForegroundDrawList(); var z = Size(Italic, 17, _tip, 340 * S); var m = ImGui.GetMousePos(); var io = ImGui.GetIO().DisplaySize; var x = Math.Min(m.X + 18 * S, io.X - z.X - 30 * S); var y = Math.Min(m.Y + 18 * S, io.Y - z.Y - 24 * S); Sheet_(d, x, y, z.X + 22 * S, z.Y + 14 * S, 1, false); d.AddRect(F(x, y), F(x + z.X + 22 * S, y + z.Y + 14 * S), C(Black, 0.7f), 0, default, 1.2f * S); d.AddText(Italic, 17 * S, F(x + 11 * S, y + 7 * S), C(Black), _tip, 340 * S);
    }

    /// <summary>Makes a sheet of old paper: fibres, blotches and foxing.</summary>
    public static byte[] MakePaper(int n)
    {
        var px = new byte[n * n * 4]; Parallel.For(0, n, y => { for (var x = 0; x < n; x++) { var blot = Mx.Fbm(x / 190f, y / 190f, 4, 11) * 0.5f; var fib = Mx.Noise(x / 2.1f, y / 13f, 5) * 0.4f + Mx.Noise(x / 15f, y / 1.9f, 6) * 0.4f; var grain = Mx.Hash01(x, y, 9) - 0.5f; var fox = Mx.Smooth(0.66f, 0.95f, Mx.Noise(x / 24f, y / 24f, 31)) * 0.28f; var k = 1 + blot * 0.11f + fib * 0.022f + grain * 0.022f; int i = (y * n + x) * 4; px[i] = B(0xE8 * k - fox * 40); px[i + 1] = B(0xDB * k * (1 - fox * 0.06f) - fox * 42); px[i + 2] = B(0xBD * (k + blot * 0.05f) - fox * 50); px[i + 3] = 255; } });
        return px; static byte B(float v) => (byte)Math.Clamp(v, 0, 255);
    }
}
