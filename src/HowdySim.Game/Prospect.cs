using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HowdySim.Narration;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>What is known of a land while it is still being laid out: enough to draw its towns and its railroad on the map.</summary>
sealed record Outline(int S, Chart Land, Vector2[] Rail, (Vector2 at, int role, string name)[] Towns, int Counties, int Seat)
{
    public static Outline Trace(World w)
    {
        var step = Math.Max(1, w.RailX.Count / 900); var rail = new List<Vector2>(); for (var i = 0; i < w.RailX.Count; i += step) rail.Add(new(w.RailX[i], w.RailY[i])); if (w.RailX.Count > 0) rail.Add(new(w.RailX[^1], w.RailY[^1]));
        return new(w.Size, w.Chart, [.. rail], [.. w.Towns.Select(t => (new Vector2(t.CX, t.CY), t.Role, t.Name))], w.Counties.Count, w.CapitalId);
    }
}

/// <summary>Choosing a land by its number and its size, and what is on the screen while it is laid out or a book is opened.</summary>
public sealed partial class App
{
    /// <summary>Kilometres a side that can be chosen, with the seconds and the megabytes it took to lay one out when this was written.</summary>
    static readonly (int km, int secs, int mega)[] Sizes = [(2, 5, 700), (3, 5, 700), (4, 6, 800), (6, 7, 800), (8, 8, 900), (12, 9, 1000), (16, 10, 1000), (24, 12, 1100), (32, 14, 1200), (48, 16, 1300), (64, 18, 1500), (100, 21, 1700), (150, 25, 1900), (200, 30, 2100)];
    int SizeAt => Math.Max(0, Array.FindLastIndex(Sizes, s => s.km <= Set.LandKm)); int SizeM => Math.Clamp(Sizes[SizeAt].km * 1024, World.Least, World.Most); bool _holdSize;

    // ------------------------------------------------------------------ a look at the land before anybody lives there

    Task<(Chart land, Vellum sheet)> _looking; (int seed, int size) _lookedAt; Chart _ground; Sheet _sight;
    /// <summary>Has the land of this number and size worked out and painted on other threads, always only the last one asked for.</summary>
    void Scout(int seed, int size)
    {
        if (_looking is { IsCompleted: true } t) { _looking = null; if (t.IsCompletedSuccessfully) { _ground = t.Result.land; _lookedAt = (_ground.Seed, _ground.S); Hang(ref _sight, t.Result.sheet); } else { Console.Error.WriteLine($"The land could not be looked at: {t.Exception?.GetBaseException().Message}"); _lookedAt = (seed, size); } }
        if (_looking == null && _lookedAt != (seed, size)) _looking = Task.Run(() => { var c = new Chart(seed, size); return (c, Bare(c)); });
    }
    /// <summary>The number in the field. Anything that is not a number becomes one, always the same for the same words.</summary>
    int SeedText() { var s = _seed.ToString().Trim(); if (int.TryParse(s, out var n) && n is > 0 and < 100000000) return n; if (s.Length == 0) return 0; var h = 2166136261u; foreach (var c in s.ToLowerInvariant()) h = (h ^ c) * 16777619; return 1 + (int)(h % 999999); }
    void Roll() => _seed.SetValue(Random.Shared.Next(1, 999999).ToString().AsSpan());

    void Chosen(float side)
    {
        if (SeedText() == 0) Roll(); var seed = SeedText(); var size = SizeM; Scout(seed, size); var (km, secs, mega) = Sizes[SizeAt]; var here = _lookedAt == (seed, size);
        Ink.Pane("numbers", 372, side, () =>
        {
            Ink.Label("How large"); Ink.Say($"{km} by {km} km", Ink.Head, 27); Ink.Gap(1); SizeBar(); Ink.Say($"{km / 1.609344f:0.#} miles from side to side", Ink.Italic, 16, Ink.Faded); Ink.Gap(8);
            Ink.Label("Number of the land"); Ink.Field("seed", _seed, 190, "any"); Ink.Beside(12); if (Ink.Button("Another", 130, size: 16)) Roll(); Ink.Gap(1); Ink.Say("The same number and size always make the same land. A word will do as well.", Ink.Italic, 15.5f, Ink.Faded); Ink.Gap(8);
            var n = HowdySim.Sim.Survey.CountiesFor(size); Ink.Label("What is there"); if (here && _ground != null) { var rivers = _ground.Rivers.Count(r => r.Any(p => p.p.X > 0 && p.p.Y > 0 && p.p.X < size && p.p.Y < size)); var lakes = _ground.Lakes.Count(l => l.p.X > 0 && l.p.Y > 0 && l.p.X < size && l.p.Y < size); Ink.Say($"{Many(n, "county", "counties")}, {n * 5} towns and about {n * 580 / 50 * 50:N0} people. {Many(rivers, "river", "rivers")}, {(lakes == 0 ? "no lake" : Many(lakes, "lake", "lakes"))}. The north is {(Set.Fahrenheit ? _ground.Span * 1.8f : _ground.Span):0} degrees colder than the south.", 16.5f); } else Ink.Say("Riding out to look...", Ink.Italic, 16.5f, Ink.Faded);
            Ink.Gap(6); Ink.Say($"Takes about {secs} seconds to lay out and {(mega < 1000 ? $"{mega} MB" : $"{mega / 1000f:0.#} GB")} of memory.{(km >= 100 ? " A land like this keeps a fast processor busy." : "")}", Ink.Italic, 15.5f, km >= 100 ? Ink.Red : Ink.Faded);
            if (_pen?.State == Narration.Pen.Ready) { Ink.Gap(8); var on = Set.Settle; if (Ink.Tick("Claude settles it", ref on)) Set.Settle = on; Ink.Say(on ? "It is shown this land and decides on the counties, towns, names and old stories." : "Towns and names are drawn by lot.", Ink.Italic, 15.5f, Ink.Faded); if (on) { var t = Set.KeepNamed; if (Ink.Tick("Keep it as a template afterwards", ref t)) Set.KeepNamed = t; } }
        });
        Ink.Beside(18); var d = ImGui.GetWindowDrawList(); var at = ImGui.GetCursorScreenPos(); var z = side * Ink.S; ImGui.Dummy(Ink.F(z, z)); Framed(d, at, z, _sight, null, 1, here ? 1 : 0.45f);
    }
    static string Many(int n, string one, string more) => n == 1 ? $"One {one}" : $"{n} {more}";

    /// <summary>A rule with a notch for every size. The sizes lie far apart, so the notches are even and the numbers are not.</summary>
    void SizeBar()
    {
        var d = ImGui.GetWindowDrawList(); var s = Ink.S; var p = ImGui.GetCursorScreenPos(); float w = 330 * s, x0 = p.X + 9 * s, y = p.Y + 13 * s; ImGui.InvisibleButton("size", Ink.F(w + 18 * s, 40 * s)); var hot = ImGui.IsItemHovered(); if (ImGui.IsItemActive()) { var k = (int)MathF.Round(Math.Clamp((ImGui.GetMousePos().X - x0) / w, 0, 1) * (Sizes.Length - 1)); if (Sizes[k].km != Set.LandKm) Set.LandKm = Sizes[k].km; _holdSize = true; } else if (_holdSize) { _holdSize = false; Set.Save(); }
        d.AddLine(Ink.F(x0, y), Ink.F(x0 + w, y), Ink.C(Ink.Black, 0.7f), 2 * s); for (var i = 0; i < Sizes.Length; i++) { var x = x0 + w * i / (Sizes.Length - 1); d.AddLine(Ink.F(x, y - 5 * s), Ink.F(x, y + 5 * s), Ink.C(Ink.Black, 0.5f), 1.3f * s); if (i % 2 == 0 && i < Sizes.Length - 2 || i == Sizes.Length - 1) { var t = Sizes[i].km.ToString(); var tw = Ink.Size(Ink.Body, 13, t).X; d.AddText(Ink.Body, 13 * s, Ink.F(x - tw / 2, y + 9 * s), Ink.C(Ink.Faded), t); } }
        Ink.Diamond(d, x0 + w * SizeAt / (Sizes.Length - 1), y, 9 * s, Ink.C(hot || _holdSize ? Ink.Red : Ink.Black));
    }

    /// <summary>A sheet in a double frame, with the railroad and the towns inked in as far as they are known.</summary>
    void Framed(ImDrawListPtr d, float2 p, float z, Sheet sheet, Outline o, float ink, float a = 1)
    {
        var s = Ink.S; d.AddRectFilled(p, Ink.F(p.X + z, p.Y + z), Ink.C(0xE4D3A8)); if (sheet == null) { var t = "HOWDYSIM"; var w = Ink.Size(Ink.Head, 60, t); d.AddText(Ink.Head, 60 * s, Ink.F(p.X + (z - w.X) / 2, p.Y + (z - w.Y) / 2), Ink.C(Ink.Black, 0.13f), t); } if (sheet != null) d.AddImage(sheet.Tex, p, Ink.F(p.X + z, p.Y + z), Ink.F(0, 0), Ink.F(1, 1), Ink.C(0xFFFFFF, a));
        if (o != null)
        {
            var u = z / o.S; float2 M(Vector2 q) => Ink.F(p.X + q.X * u, p.Y + q.Y * u); d.PushClipRect(p, Ink.F(p.X + z, p.Y + z), true); var many = (int)(o.Rail.Length * Mx.Sat(ink * 1.6f)); for (var i = 0; i + 1 < many; i++) d.AddLine(M(o.Rail[i]), M(o.Rail[i + 1]), Ink.C(0x1A120C, 0.9f), 2.1f * s);
            var gone = 0f; for (var i = 0; i + 1 < many; i++) { var l = Vector2.Distance(o.Rail[i], o.Rail[i + 1]) * u; gone += l; if (gone < 9 * s || l < 0.01f) continue; gone = 0; var n = (o.Rail[i + 1] - o.Rail[i]) * u / l; var c = o.Rail[i] * u; var q = new Vector2(-n.Y, n.X) * 3.6f * s; d.AddLine(Ink.F(p.X + c.X - q.X, p.Y + c.Y - q.Y), Ink.F(p.X + c.X + q.X, p.Y + c.Y + q.Y), Ink.C(0x1A120C, 0.85f), 1.4f * s); }
            for (var i = 0; i < o.Towns.Length; i++) { var t = o.Towns[i]; var b = Mx.Sat(ink * 1.6f * o.S / MathF.Max(1, t.at.X + 1) - 0.9f); if (b <= 0) continue; var c = M(t.at); var r = (t.role == 0 ? 5.4f : 3.6f) * s * (0.5f + 0.5f * b); d.AddCircleFilled(c, r + 1.4f * s, Ink.C(0xEDE0BC, b), 18); d.AddCircleFilled(c, r, Ink.C(0x1A120C, b), 18); d.AddCircleFilled(c, r - 1.5f * s, Ink.C(t.role == 0 ? 0xA83226u : 0xCB9E6Bu, b), 18); } if ((uint)o.Seat < (uint)o.Towns.Length) { var t = o.Towns[o.Seat]; var b = Mx.Sat(ink * 1.6f * o.S / MathF.Max(1, t.at.X + 1) - 0.9f); if (b > 0) { var c = M(t.at); Star(d, c.X, c.Y, 9.5f * s * (0.5f + 0.5f * b), b); } }
            foreach (var t in o.Towns) { if (t.role != 0 && o.Towns.Length > 5) continue; var b = Mx.Sat(ink * 1.6f * o.S / MathF.Max(1, t.at.X + 1) - 1.1f); if (b <= 0) continue; var c = M(t.at); var f = t.role == 0 ? 17f : 14.5f; var w = Ink.Size(Ink.Bold, f, t.name).X; var x = Math.Clamp(c.X - w / 2, p.X + 5 * s, p.X + z - w - 5 * s); var up = o.Seat >= 0 && o.Towns[o.Seat].name == t.name ? 15 : 9; var y = c.Y - (f + up) * s < p.Y ? c.Y + (up - 1) * s : c.Y - (f + up) * s; foreach (var (ox, oy) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1), (1, 1), (-1, -1), (1, -1), (-1, 1) }) d.AddText(Ink.Bold, f * s, Ink.F(x + ox * 1.4f * s, y + oy * 1.4f * s), Ink.C(0xEDE0BC, 0.85f * b), t.name); d.AddText(Ink.Bold, f * s, Ink.F(x, y), Ink.C(0x1A120C, b), t.name); }
            d.PopClipRect();
        }
        d.AddRect(Ink.F(p.X - 1, p.Y - 1), Ink.F(p.X + z + 1, p.Y + z + 1), Ink.C(Ink.Black), 0, default, 2.4f * s); d.AddRect(Ink.F(p.X - 5 * s, p.Y - 5 * s), Ink.F(p.X + z + 5 * s, p.Y + z + 5 * s), Ink.C(Ink.Black, 0.55f), 0, default, 1.1f * s);
    }

    // ------------------------------------------------------------------ while it is laid out

    /// <summary>What is being done and between which marks of the rule it lies.</summary>
    sealed record Pace(string Text, float From, float To);
    volatile Pace _pace = new("Laying out the territory", 0, 1); volatile Outline _outline; volatile Vellum _sheetIn; Sheet _loadSheet; float _filled, _inked, _veil; string _waitTitle = "A new land"; Action<World> _then; Patience _patience;
    /// <summary>The steps of laying out a land and of opening a book, with the share of the time each of them had taken when it began.</summary>
    static readonly (string say, float at)[] Course = [("Raising hills and letting the rivers run", 0), ("Surveying the country", 0.08f), ("Laying the railroad", 0.09f), ("Growing forests", 0.11f), ("Laying out streets", 0.22f), ("Putting up buildings", 0.225f), ("Wearing in the roads", 0.36f), ("Settling families", 0.90f), ("Stocking shelves", 0.95f), ("Opening the shops", 0.98f)],
        Reading = [("Opening the book", 0), ("Walking the land again", 0.42f), ("Lighting the stoves", 0.80f), ("Opening the shops", 0.95f)];
    void Pass(string s, (string say, float at)[] all, float lo, float hi) { _makingText = s; var i = Array.FindIndex(all, q => q.say == s); if (i < 0) return; _pace = new(s, Mx.Lerp(lo, hi, all[i].at), Mx.Lerp(lo, hi, i + 1 < all.Length ? all[i + 1].at : 1)); }
    static readonly string[] Lore =
    [
        "Hold Tab for the wheel of guns and tools. E turns it over to your things.", "Stand close to a window and you see into the house.", "A lone rider can wait for the train, and then let the miles go by.", "A mask keeps your name out of it. It does not keep the bounty off you.",
        "Whoever kills the only smith in town will find that nails get dear.", "Hold Shift and click to set dynamite against a wall.", "Every plank in a house was a tree that somebody felled.", "Shops keep hours. The card on the door tells you which.", "A road is only a place where enough people have walked.", "The farther north, the sooner the snow.", "Buy a plot at the land office and you can fence it, plough it and build on it.", "Kerosene burns. So does the grass around it when the summer is dry."
    ];

    /// <summary>Takes everything off the table and shows the loading page until the work is done. The land that was open is let go first, because there is only one size of map at a time.</summary>
    /// <returns>What still has to come to an end before another land can be laid out.</returns>
    Task Clear(string title, Action<World> then)
    {
        KeepNow(); var busy = new Task[] { Part(), _making, _keeping, _saving, _drawing }.Where(t => t != null).ToArray(); if (W != null) { DropMaps(); Scene.Rest(); } At = Stage.Making; _stageT = 0; Page = Leaf.None; _making = null; _fresh = null; W = null; _then = then; _waitTitle = title; _pace = new("Clearing the table", 0, 0.02f); _filled = _inked = 0; _outline = null; _sheetIn = null; Take(ref _loadSheet); _patience = null;
        return Task.Run(async () => { foreach (var t in busy) try { await t; } catch { } });
    }
    /// <summary>Back to the front page, with some small town going about its day behind it.</summary>
    void Home() { var before = Clear("", null); At = Stage.Title; Make(Random.Shared.Next(1, 999999), World.Least, false, before); }
    void Seen(World w) { _outline = Outline.Trace(w); if (w.Chart != null && _loadSheet == null && _sheetIn == null) { var c = w.Chart; Task.Run(() => { try { _sheetIn = Bare(c); } catch (Exception e) { Console.Error.WriteLine("No picture of the land: " + e.Message); } }); } }
    /// <summary>The first beats of a world take longest, because every table is made then. Better here than under the player's hand.</summary>
    static void Rouse(World w) { for (var i = 0; i < 6; i++) w.Tick(); w.Limber(); }

    void Waiting()
    {
        if (_sheetIn is { } v) { _sheetIn = null; Hang(ref _loadSheet, v); } var io = ImGui.GetIO().DisplaySize; var s = Ink.S; var o = _outline; var q = _pace; _filled = MathF.Max(_filled, q.From); _filled += (q.To - _filled) * (1 - MathF.Exp(-Dt / (o == null ? 1.6f : 1.4f + o.S / 40000f))); if (o != null && _loadSheet != null) _inked = Math.Min(1, _inked + Dt / 3.5f);
        Backdrop(ImGui.GetBackgroundDrawList(), io); Ink.Open("wait", 860, 912, _waitTitle, 0.5f, 0.5f, 60, false); var side = 640f; ImGui.Dummy(Ink.F((Ink.Width - side * s) / 2 - 8 * s, 1)); ImGui.SameLine(); var p = ImGui.GetCursorScreenPos(); ImGui.Dummy(Ink.F(side * s, side * s)); Framed(ImGui.GetWindowDrawList(), p, side * s, _loadSheet, _loadSheet == null ? null : o, _inked);
        Ink.Gap(16); Ink.Centre(q.Text + new string('.', 1 + (int)(Ink.T * 2) % 3), Ink.Italic, 22, Ink.Black); Ink.Gap(5); var b = ImGui.GetCursorScreenPos(); var w = Ink.Width; var d = ImGui.GetWindowDrawList(); d.AddRect(b, Ink.F(b.X + w, b.Y + 14 * s), Ink.C(Ink.Black, 0.8f), 0, default, 1.6f * s); d.AddRectFilled(Ink.F(b.X + 3 * s, b.Y + 3 * s), Ink.F(b.X + 3 * s + (w - 6 * s) * Mx.Sat(_filled), b.Y + 11 * s), Ink.C(Ink.Red, 0.9f)); ImGui.Dummy(Ink.F(w, 14 * s)); Ink.Gap(10);
        if (_patience is { Over: false } wait) { if (Ink.Button("Go on without waiting for Claude", -1, size: 17)) wait.End(); } else Ink.Centre(Lore[(int)(_stageT / 6 + _waitTitle.Length) % Lore.Length], Ink.Italic, 17.5f, Ink.Faded); Ink.Close();
    }
    /// <summary>The table everything lies on.</summary>
    static void Backdrop(ImDrawListPtr d, float2 z) { d.AddRectFilled(Ink.F(0, 0), z, Ink.C(0x2A1D14)); for (var i = 0; i * 118 * Ink.S < z.Y; i++) { var y = i * 118 * Ink.S; d.AddRectFilled(Ink.F(0, y), Ink.F(z.X, y + 118 * Ink.S), Ink.C(i % 2 == 0 ? 0x32231Au : 0x2D1F16u)); d.AddLine(Ink.F(0, y), Ink.F(z.X, y), Ink.C(0x120B07, 0.9f), 2.4f * Ink.S); } }
    /// <summary>The page is lifted off the finished land instead of being torn away.</summary>
    void Unveil() { if (_veil <= 0) return; ImGui.GetForegroundDrawList().AddRectFilled(Ink.F(0, 0), ImGui.GetIO().DisplaySize, Ink.C(0x2A1D14, Mx.Sat(_veil))); _veil -= MathF.Min(Dt, 1 / 30f) * 2.2f; }
}
