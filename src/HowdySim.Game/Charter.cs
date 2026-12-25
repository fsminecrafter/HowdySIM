using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using Brutal.VulkanApi;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>
/// The land office's survey map, on which the place for a new town is chosen. Red ground would starve a town or cannot carry
/// one, green has good soil or ore. The same rules decide what the clerk will sell.
/// </summary>
public sealed partial class App
{
    /// <summary>A square piece of the map on a page: where it looks, how close, and what the mouse did on it this time.</summary>
    sealed class Easel
    {
        public Vector2 At, O, Mouse; public float Span = 6000, Side, S; public float2 P; public bool Hot, Click, Held, Done; public Vector2 From; public ImDrawListPtr D; float _way; bool _mine;
        public float2 M(Vector2 q) => Ink.F(P.X + (q.X - O.X) / Span * Side, P.Y + (q.Y - O.Y) / Span * Side); public float2 M(float x, float y) => M(new Vector2(x, y)); public float U => Side / Span;
        public bool Sees(Vector2 q, float more = 0) => q.X > O.X - more && q.Y > O.Y - more && q.X < O.X + Span + more && q.Y < O.Y + Span + more;
        /// <summary>Takes its place on the page. With the left button the map is dragged, unless something is being drawn on it; the right one always drags.</summary>
        public void Set(string id, float side, float least, bool draws)
        {
            S = Ink.S; Side = side; Taken.Clear(); P = ImGui.GetCursorScreenPos(); ImGui.InvisibleButton("##" + id, Ink.F(side, side)); Hot = ImGui.IsItemHovered(); D = ImGui.GetWindowDrawList(); var io = ImGui.GetIO(); var most = World.S; Span = Math.Clamp(Span, least, most); Clamp(); Vector2 Under() => O + new Vector2(io.MousePos.X - P.X, io.MousePos.Y - P.Y) / Side * Span;
            if (Hot && io.MouseWheel != 0) { var was = Under(); Span = Math.Clamp(Span * MathF.Pow(1.2f, -io.MouseWheel), least, most); O = At - new Vector2(Span / 2); At += was - Under(); Clamp(); } var left = ImGui.IsItemActive(); if (left && !_mine) { _mine = true; _way = 0; From = Under(); } Click = Done = false; if (left) _way += MathF.Abs(io.MouseDelta.X) + MathF.Abs(io.MouseDelta.Y); else if (_mine) { _mine = false; Click = _way < 5 * S; Done = true; }
            if (left && !draws && _way >= 5 * S || (Hot || _pull) && ImGui.IsMouseDown(ImGuiMouseButton.Right)) { _pull = !left; At -= new Vector2(io.MouseDelta.X, io.MouseDelta.Y) / Side * Span; Clamp(); } else _pull = false; Mouse = Under(); Held = left && _way >= 5 * S; D.PushClipRect(P, Ink.F(P.X + side, P.Y + side), true);
            void Clamp() { At = Vector2.Clamp(At, new(Span / 2), new(World.S - Span / 2)); O = At - new Vector2(Span / 2); }
        }
        bool _pull;
        public void End() { D.PopClipRect(); D.AddRect(P, Ink.F(P.X + Side, P.Y + Side), Ink.C(Ink.Black), 0, default, 2 * S); }
        /// <summary>A name on the map, with a pale edge so that it can be read on any ground.</summary>
        public readonly List<Vector4> Taken = new();
        /// <summary>The same, but only where no other name stands yet.</summary>
        public bool Fits(string n, Vector2 at, ImFontPtr f, float z, uint c, float dy) { var m = M(at); var q = Ink.Size(f, z, n); Vector4 b = new(m.X - q.X / 2 - 3 * S, m.Y - q.Y * 0.42f + dy * S, m.X + q.X / 2 + 3 * S, m.Y + q.Y * 0.42f + dy * S); foreach (var o in Taken) if (b.X < o.Z && b.Z > o.X && b.Y < o.W && b.W > o.Y) return false; Taken.Add(b); Name(n, at, f, z, c, dy); return true; }
        public void Name(string n, Vector2 at, ImFontPtr f, float z, uint c, float dy = 0) { var m = M(at); var q = Ink.Size(f, z, n); foreach (var (i, j) in Rim) D.AddText(f, z * S, Ink.F(m.X - q.X / 2 + i * 1.6f * S, m.Y - q.Y / 2 + dy * S + j * 1.6f * S), Ink.C(Ink.Sheet, 0.72f), n); D.AddText(f, z * S, Ink.F(m.X - q.X / 2, m.Y - q.Y / 2 + dy * S), Ink.C(c), n); }
        public void Dash(Vector2 a, Vector2 b, uint c, float w, float len = 9) { var p = M(a); var q = M(b); var v = new Vector2(q.X - p.X, q.Y - p.Y); var l = v.Length(); if (l < 1) return; v /= l; for (var k = 0f; k < l; k += len * 1.8f * S) { var e = MathF.Min(l, k + len * S); D.AddLine(Ink.F(p.X + v.X * k, p.Y + v.Y * k), Ink.F(p.X + v.X * e, p.Y + v.Y * e), c, w * S); } }
    }

    readonly Easel _chart = new(); Sheet _survey; Task<Vellum> _surveyor; Vector2? _lot; Verdict _judged; float _stake = 40000; readonly ImInputString _townName = new(28); string _named; string _clerk; int _charterDay = -1;

    /// <summary>Keeps the coloured sheet that goes over the map in step with what is being looked at. It is worked out on the other cores.</summary>
    void KeepSurvey(Easel e)
    {
        if (_surveyor is { IsCompleted: true } done) { _surveyor = null; if (done.IsCompletedSuccessfully) Hang(ref _survey, done.Result); else Console.Error.WriteLine($"The survey failed: {done.Exception?.GetBaseException().Message}"); } if (_surveyor != null) return;
        if (_survey != null && _survey.Of.Day == W.Day && _survey.Of.Holds(MathF.Max(0, e.O.X), MathF.Max(0, e.O.Y), MathF.Min(World.S, e.O.X + e.Span), MathF.Min(World.S, e.O.Y + e.Span)) && _survey.Of.Span < e.Span * 2.8f) return;
        var span = MathF.Min(World.S, e.Span * 1.5f); var x = Math.Clamp(e.At.X - span / 2, 0, World.S - span); var y = Math.Clamp(e.At.Y - span / 2, 0, World.S - span); W.KnowWays(); var w = W; var day = w.Day; _surveyor = Task.Run(() => new Vellum(x, y, span, 240, w.SurveyMap(x, y, span, 240), day));
    }
    void Spread(Sheet s, Easel e) { if (s == null) return; var q = s.Of; float x0 = MathF.Max(e.O.X, q.X0), y0 = MathF.Max(e.O.Y, q.Y0), x1 = MathF.Min(e.O.X + e.Span, q.X0 + q.Span), y1 = MathF.Min(e.O.Y + e.Span, q.Y0 + q.Span); if (x1 <= x0 || y1 <= y0) return; e.D.AddImage(s.Tex, e.M(x0, y0), e.M(x1, y1), Ink.F((x0 - q.X0) / q.Span, (y0 - q.Y0) / q.Span), Ink.F((x1 - q.X0) / q.Span, (y1 - q.Y0) / q.Span)); }
    void DropSurvey() { if (_surveyor != null) { try { _surveyor.Wait(); } catch (AggregateException) { } _surveyor = null; } Take(ref _survey); _lot = null; _judged = null; _charterDay = -1; _plotted = null; }

    static string Far(float m) => m < 160 ? $"{m * 1.0936f:0} yards" : $"{m / 1609.344f:0.0} miles";
    void OpenCharter(bool own) { _clerk = null; _lot = null; _judged = null; if (_charterDay < 0) { var c = W.Capital ?? W.Towns[0]; _chart.At = new(c.CX, c.CY); _chart.Span = MathF.Min(World.S, 6500); } _charterDay = W.Day; _stake = own ? 60000 : 40000; NameAgain("farming"); Turnpage(Leaf.Charter, own ? 0 : 1); }
    void NameAgain(string kind) { _named = null; W.By.NameTown(kind).Then(s => { _named = s; _townName.SetValue(s.AsSpan()); }); }

    void CharterPage()
    {
        FreshMap(); var own = _pageId == 0; if (!Ink.Open("charter", 1330, 960, own ? "Ground for a town of your own" : "Settlers for a new village")) Page = Leaf.None; var s = Ink.S; var e = _chart; var side = MathF.Min(Ink.Left - 6 * s, Ink.Width - 420 * s); var p0 = ImGui.GetCursorScreenPos(); e.Set("ground", side, 900, false); KeepSurvey(e); Lay(e.D, e.P, side, e.O, e.Span); Spread(_survey, e); var d = e.D;
        foreach (var t in W.Towns.OrderByDescending(q => W.IsCapital(q) ? 1e9f : q.Pop)) { var c = new Vector2(t.CX, t.CY); if (!e.Sees(c, 400)) continue; var m = e.M(c); if (W.IsCapital(t)) { Star(d, m.X, m.Y, 10 * s); e.Taken.Add(new(m.X - 12 * s, m.Y - 12 * s, m.X + 12 * s, m.Y + 12 * s)); e.Fits(t.Name, c, Ink.Head, 22, Ink.Red, -24); } else { d.AddCircleFilled(m, 4.5f * s, Ink.C(Ink.Black)); d.AddCircleFilled(m, 2.6f * s, Ink.C(Ink.Sheet)); if (!e.Fits(t.Name, c, Ink.Head, 16.5f, Ink.Black, -15)) e.Fits(t.Name, c, Ink.Head, 16.5f, Ink.Black, 15); } }
        if (e.Click && e.Hot) { W.KnowWays(); _lot = e.Mouse; _judged = W.Judge(e.Mouse.X, e.Mouse.Y); _clerk = null; if (_judged.No == null && _townName.ToString() == _named) NameAgain(_judged.Kind); _sound?.Click(); } var v = _judged;
        if (_lot is { } l && v != null)
        {
            if (v.No == null) { if (v.Rail.X > 0) { e.Dash(l, v.Rail, Ink.C(Ink.Black, 0.9f), 2.4f); e.Name(Far(v.ToRail), Vector2.Lerp(l, v.Rail, 0.5f), Ink.Italic, 14, Ink.Black, -9); } } var m = e.M(l); var r = MathF.Max(9 * s, 130 * e.U); d.AddCircleFilled(m, r, Ink.C(v.No == null ? Ink.Sheet : 0x7C2418u, 0.28f), 40); d.AddCircle(m, r, Ink.C(v.No == null ? Ink.Black : Ink.Red), 40, 2.2f * s); d.AddLine(m, Ink.F(m.X, m.Y - 26 * s), Ink.C(Ink.Black), 2 * s); d.AddTriangleFilled(Ink.F(m.X, m.Y - 26 * s), Ink.F(m.X + 17 * s, m.Y - 20 * s), Ink.F(m.X, m.Y - 14 * s), Ink.C(Ink.Red)); if (v.No == null) e.Name(_townName.ToString(), l, Ink.Head, 18, Ink.Red, r / s + 13);
        }
        { var m = e.M(W.Player.Pos); d.AddCircleFilled(m, 4 * s, Ink.C(Ink.Blue)); d.AddCircle(m, 6.5f * s, Ink.C(Ink.Sheet), 20, 1.6f * s); } if (_surveyor != null && _survey == null) Ink.Over(d, "The surveyors are out", Ink.Italic, 22, e.P.X + side / 2, e.P.Y + side / 2, Ink.Black); Scale(e); e.End();

        ImGui.SetCursorScreenPos(Ink.F(p0.X + side + 26 * s, p0.Y)); Ink.Pane("deed", -1, -1, () =>
        {
            // what the colours mean
            var q = ImGui.GetCursorScreenPos(); var g = ImGui.GetWindowDrawList(); var w = Ink.Width; var h = 15 * s; uint bad = Ink.C(0xBD2117), mid = Ink.C(0xEDB32E), good = Ink.C(0x1F8C29); g.AddRectFilledMultiColor(q, Ink.F(q.X + w / 2, q.Y + h), bad, mid, mid, bad); g.AddRectFilledMultiColor(Ink.F(q.X + w / 2, q.Y), Ink.F(q.X + w, q.Y + h), mid, good, good, mid); g.AddRect(q, Ink.F(q.X + w, q.Y + h), Ink.C(Ink.Black), 0, default, 1.4f * s); ImGui.Dummy(Ink.F(w, h + 2 * s)); q = ImGui.GetCursorScreenPos(); g.AddText(Ink.Italic, 15 * s, q, Ink.C(Ink.Faded), "bad ground, or too near"u8); var z = Ink.Size(Ink.Italic, 15, "good soil and ore"); g.AddText(Ink.Italic, 15 * s, Ink.F(q.X + w - z.X, q.Y), Ink.C(Ink.Faded), "good soil and ore"u8); ImGui.Dummy(Ink.F(1, 20 * s)); Ink.Rule();
            if (v == null) { Ink.Say(own ? "Click on the map where your town should stand. The government sells the ground, and the rest is up to you: the hall, the streets, who may build where, and the taxes." : "Click on the map where the village should stand. The settlers build it themselves and choose their own mayor. They pay you back with a fifth on top, as the chest allows.", Ink.Body, 18.5f); Ink.Gap(6); Ink.Say("Wheel to look closer, drag to move.", Ink.Italic, 16, Ink.Faded); return; }
            if (v.No != null) { Ink.Say("Not here", Ink.Head, 25, Ink.Red); Ink.Say(v.No, Ink.Body, 18.5f); return; }
            Ink.Say(v.Kind switch { "farming" => "Farming country", "mining" => "Mining country", "timber" => "Timber country", _ => "Cattle country" }, Ink.Head, 25, v.Good > 0.5f ? Ink.Green : Ink.Black); Ink.Gap(2); Ink.Meter("Soil", v.Soil, Ink.Green, 270, "Good earth for fields round about"); Ink.Meter("Ore", v.Ore, Ink.Brass, 270, "Bare rock with coal, iron, copper or gold in it"); Ink.Meter("Timber", v.Wood, 0x4F6B3A, 270, "Woodland to cut"); Ink.Meter("Water", v.Water, Ink.Blue, 270, "How handy a river or lake is"); Ink.Gap(4);
            Ink.Row("Nearest town", $"{W.T(v.Near)?.Name}, {Far(v.ToTown)}"); Ink.Row("Nearest railroad", v.Rail.X < 0 ? "none" : Far(v.ToRail)); if (v.Rail.X >= 0) Ink.Row("A railroad here, later", "about " + Goods.Money(v.Line), note: "farther is dearer", col: Ink.Faded); Ink.Rule();
            Ink.Label("What it is to be called"); Ink.Field("townname", _townName, 250); Ink.Beside(8); if (Ink.Button("Another", 96, size: 15)) NameAgain(v.Kind); Ink.Gap(4); var land = own ? v.Land : World.GrantFor(v); var least = World.LeastChest(own); var most = Math.Max(least, Math.Min(W.Player.Money - land, 1000000)); _stake = Math.Clamp(_stake, least, most);
            Ink.Label(own ? "Money for the town chest" : "Money for the settlers"); var k = MathF.Sqrt((_stake - least) / MathF.Max(1, most - least)); var a0 = ImGui.GetCursorScreenPos(); ImGui.InvisibleButton("##stake"u8, Ink.F(Ink.Width - 100 * s, 24 * s)); if (ImGui.IsItemActive()) { k = Math.Clamp((ImGui.GetIO().MousePos.X - a0.X) / (Ink.Width - 100 * s), 0, 1); _stake = MathF.Round((least + k * k * (most - least)) / 500) * 500; _stake = Math.Clamp(_stake, least, most); } { var w1 = Ink.Width - 100 * s; var y = a0.Y + 12 * s; g.AddLine(Ink.F(a0.X, y), Ink.F(a0.X + w1, y), Ink.C(Ink.Black), 2 * s); Ink.Diamond(g, a0.X + w1 * k, y, 8 * s, Ink.C(Ink.Red)); g.AddText(Ink.Bold, 19 * s, Ink.F(a0.X + w1 + 14 * s, a0.Y + 1 * s), Ink.C(Ink.Black), Goods.Money((long)_stake)); }
            Ink.Say(own ? "It pays for the first food, a wagon, the hall and the streets." : "It pays for the first food, a wagon and what the first houses still lack.", Ink.Italic, 15.5f, Ink.Faded); Ink.Rule(); Ink.Row(own ? "The land" : "Their claims and papers", Goods.Money(land)); Ink.Row("The chest", Goods.Money((long)_stake)); Ink.Row("Altogether", Goods.Money(land + (long)_stake), picked: true, col: W.Player.Money < land + (long)_stake ? Ink.Red : Ink.Black); Ink.Row("You have", Goods.Money(W.Player.Money), col: Ink.Faded); Ink.Gap(6);
            var shut = own ? W.NoDeed() : null; var can = shut == null && W.Player.Money >= land + (long)_stake; if (Ink.Button(own ? "Sign for the land" : "Send them off", -1, can, true, size: 21)) { var name = _townName.ToString(); W.By.Charter(_lot.Value.X, _lot.Value.Y, name, own, (long)_stake).Then(r => { var (t, no) = r; if (no != null) { _clerk = no; } else if (t != null) { _judged = null; _lot = null; _named = null; Say(own ? $"{t.Name} is yours. The first people are on their way." : $"They are on their way to found {t.Name}.", 7); Page = Leaf.None; OpenHall(t); } }); }
            if ((shut ?? _clerk ?? (can ? null : "You do not have that much on you.")) is { } why) { Ink.Gap(3); Ink.Say(why, Ink.Italic, 17, Ink.Red); }
        });
        Ink.Close();
    }
    /// <summary>The bar that says how far a mile is.</summary>
    void Scale(Easel e)
    {
        var s = e.S; var mile = 1609.344f; var len = 0.1f; foreach (var l in new[] { 0.1f, 0.25f, 0.5f, 1, 2, 5, 10, 20, 40 }) if (l * mile * e.U < 170 * s) len = l; var w = len * mile * e.U; float x1 = e.P.X + e.Side - 14 * s, y1 = e.P.Y + e.Side - 13 * s, x0 = x1 - w; var cap = len switch { 0.1f => "a tenth of a mile", 0.25f => "a quarter mile", 0.5f => "half a mile", 1 => "one mile", _ => $"{len:0} miles" }; var q = Ink.Size(Ink.Italic, 14, cap); e.D.AddRectFilled(Ink.F(MathF.Min(x0, x1 - q.X) - 8 * s, y1 - 24 * s), Ink.F(x1 + 7 * s, y1 + 7 * s), Ink.C(Ink.Sheet, 0.82f), 3 * s); e.D.AddRectFilled(Ink.F(x0, y1 - 2 * s), Ink.F(x1, y1 + 1 * s), Ink.C(Ink.Black)); e.D.AddText(Ink.Italic, 14 * s, Ink.F(x1 - q.X, y1 - 21 * s), Ink.C(Ink.Black), cap);
    }
}
