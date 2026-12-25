using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>
/// The table in the town hall with the plan of the town on it. The mayor says where the hall stands, draws streets, sets land
/// aside, fixes the taxes and orders a station, police and electric light. Who comes and what they build is up to the people.
/// </summary>
public sealed partial class App
{
    enum Pencil { Hand, Street, Homes, Shops, Works, Farms, Wild, Clear, Hall, Police, Power, Church, School }
    static readonly (Pencil t, Zoned u, string s, uint c, string tip)[] Inks = [(Pencil.Homes, Zoned.Homes, "Homes", 0x3F6E3A, "Cabins and houses, and boarding houses"), (Pencil.Shops, Zoned.Shops, "Shops", 0x2F5C8C, "Stores, saloons, hotels, a doctor, a bank"), (Pencil.Works, Zoned.Works, "Workshops", 0xB06A1E, "A carpenter, a smithy, a livery stable, a mill"), (Pencil.Farms, Zoned.Farms, "Farms", 0xC2A228, "Fields and pastures. Give them plenty of room, on good soil"), (Pencil.Wild, Zoned.Wild, "Mines, wood", 0x6E4A7A, "Mines, quarries and logging camps, where there is rock or forest")];
    static readonly Dictionary<BKind, Pencil> Stamps = new() { [BKind.TownHall] = Pencil.Hall, [BKind.Sheriff] = Pencil.Police, [BKind.Power] = Pencil.Power, [BKind.Church] = Pencil.Church, [BKind.School] = Pencil.School };

    readonly Easel _plat = new(); Pencil _pencil; int _hallTab, _platTown = -1, _ghostF = 2; bool _spun; string _mayorNote; float _noteFor; (Spur way, (int x, int y) depot, long cost, string no)? _plotted; int _plottedDay; bool _dragging;

    void OpenHall(Town t) { if (t == null) return; if (_platTown != t.Id) { _platTown = t.Id; _plat.At = new(t.CX, t.CY); _plat.Span = 520; _plotted = null; } _pencil = Pencil.Hand; _hallTab = 0; _hiring = false; _mayorNote = null; Turnpage(Leaf.Hall, t.Id); }
    /// <summary>Orders are given in the town itself or over the wire from any other town hall.</summary>
    bool AtDesk(Town t) => Vector2.Distance(W.Player.Pos, new(t.CX, t.CY)) < 450 || W.Player.In >= 0 && W.B(W.Player.In)?.Kind == BKind.TownHall;
    void Remark(string s, float t = 7) { _mayorNote = s; _noteFor = t; if (s != null) _sound?.Click(); }

    void HallPage()
    {
        if (W.T(_pageId) is not { } t || t.Founder != W.You) { Page = Leaf.None; return; } FreshMap(); if (!Ink.Open("hall", 1390, 980, t.Name)) { Page = Leaf.None; } var s = Ink.S; var e = _plat; var side = MathF.Min(Ink.Left - 34 * s, Ink.Width - 470 * s); var p0 = ImGui.GetCursorScreenPos(); var desk = AtDesk(t); if (!desk) _pencil = Pencil.Hand; _noteFor -= Dt; if (_noteFor <= 0) _mayorNote = null;
        e.Set("plat", side, 150, _pencil is >= Pencil.Street and <= Pencil.Clear); Lay(e.D, e.P, side, e.O, e.Span); Plans(e.D, e.M, e.Span, side, e.At); Plat(t, e); if (desk) Drawn(t, e); Scale(e); e.End();
        var line = _mayorNote ?? _pencil switch { Pencil.Hand => "Wheel to look closer, drag to move", Pencil.Street => "Drag where the street is to run", Pencil.Clear => "Drag over land that is no longer to be set aside", >= Pencil.Hall => "Click where it is to stand. R turns it", _ => $"Drag over the land for {World.UseName(Inks.First(q => q.t == _pencil).u)}" }; ImGui.GetWindowDrawList().AddText(Ink.Italic, 16.5f * s, Ink.F(p0.X + 2 * s, p0.Y + side + 7 * s), Ink.C(_mayorNote != null ? Ink.Red : Ink.Faded), line);
        ImGui.SetCursorScreenPos(Ink.F(p0.X + side + 26 * s, p0.Y)); Ink.Pane("orders", -1, -1, () =>
        {
            Ink.Row("The town chest", Goods.Money(t.Treasury), size: 20, col: t.Treasury < 5000 ? Ink.Red : Ink.Black); Ink.Row("People", $"{t.Pop}", size: 20, note: t.Awaited > 0 ? $"{t.Awaited} more mean to come" : null); OfficeRow(t, desk); if (!desk) Ink.Say($"You are {Far(Vector2.Distance(W.Player.Pos, new(t.CX, t.CY)))} away. Orders are given in town, or by wire from any town hall.", Ink.Italic, 16, Ink.Red); Ink.Gap(4); if (_hiring) { HiringLeaf(t, desk); return; } Ink.Tabs(["What there is to do", "Money", "How it goes"], ref _hallTab); if (_hallTab == 0) StepsLeaf(t, desk); else if (_hallTab == 1) ChestLeaf(t, desk); else TownLeaf(t);
        });
        Ink.Close();
    }

    // ------------------------------------------------------------------ the plan on the table

    /// <summary>What has been decided so far: land set aside, streets, the way of the railroad, places being built.</summary>
    void Plat(Town t, Easel e)
    {
        var s = e.S; var d = e.D; foreach (var q in t.Quarters) { var c = q.Use == Zoned.Civic ? 0x6A6A6Au : Inks.First(i => i.u == q.Use).c; float2 a = e.M(q.X0, q.Y0), b = e.M(q.X0 + q.W, q.Y0 + q.H); d.AddRectFilled(a, b, Ink.C(c, 0.24f)); d.AddRect(a, b, Ink.C(c, 0.95f), 0, default, 1.8f * s); if (q.W * e.U > 60 * s && q.H * e.U > 26 * s) { var n = q.Use == Zoned.Civic ? "Public" : Inks.First(i => i.u == q.Use).s; e.Name(n, new(q.X0 + q.W / 2f, q.Y0 + (q.H * e.U > 90 * s ? q.H * 0.2f : q.H / 2f)), Ink.Italic, 15, c); } }
        foreach (var r in t.Streets) { Vector2 a = new(r.X0, r.Y0), b = r.AlongX ? new(r.X0 + r.Len, r.Y0) : new(r.X0, r.Y0 + r.Len); var half = r.Width / 2f; var way = r.AlongX ? new Vector2(0, half) : new(half, 0); if (r.Raw) { var k = Math.Clamp(r.Graded, 0, r.Len); var mid = r.AlongX ? new Vector2(r.X0 + k, r.Y0) : new(r.X0, r.Y0 + k); d.AddRectFilled(e.M(a - way), e.M(mid + way), Ink.C(0xB28A56, 0.85f)); e.Dash(mid - way, b - way, Ink.C(Ink.Black, 0.8f), 1.6f, 6); e.Dash(mid + way, b + way, Ink.C(Ink.Black, 0.8f), 1.6f, 6); e.Dash(b - way, b + way, Ink.C(Ink.Black, 0.8f), 1.6f, 6); } else d.AddRectFilled(e.M(a - way), e.M(b + way), Ink.C(r.Paved ? 0x9C948Au : 0xB28A56u, 0.55f)); if (r.Len * e.U > 90 * s) e.Name(r.Name, Vector2.Lerp(a, b, r.AlongX ? 0.82f : 0.86f), Ink.Italic, 13.5f, 0x3A2A1A); }
        void Way(Spur p, uint c) { if (p.X.Count < 2) return; for (var k = 0f; k < p.Len; k += 26) { var a = W.SpurAt(p, k).p; if (!e.Sees(a, 60)) continue; var b = W.SpurAt(p, MathF.Min(p.Len, k + 15)).p; d.AddLine(e.M(a), e.M(b), Ink.C(c), 2.6f * s); } }
        if (W.SpurOf(t) is { Open: false } sp) { Way(sp, Ink.Black); for (var k = 0f; k + 12 < MathF.Min(sp.Laid, sp.Len); k += 12) { var a = W.SpurAt(sp, k).p; if (e.Sees(a, 60)) d.AddLine(e.M(a), e.M(W.SpurAt(sp, k + 12).p), Ink.C(Ink.Red), 3.4f * s); } } else if (_plotted is { no: null } pl) { Way(pl.way, Ink.Red); var z = Specs.Of(BKind.Station); d.AddRect(e.M(pl.depot.x, pl.depot.y), e.M(pl.depot.x + z.W, pl.depot.y + z.D), Ink.C(Ink.Red), 0, default, 2 * s); e.Name("Depot", new(pl.depot.x + z.W / 2f, pl.depot.y + z.D / 2f), Ink.Italic, 14, Ink.Red); }
        foreach (var b in W.Buildings) if (b.Town == t.Id && b.Project >= 0 && !W.Projects[b.Project].Done && e.Sees(b.Center, 20)) { var a = e.M(b.X0, b.Y0); var c = e.M(b.X0 + b.WX, b.Y0 + b.WY); d.AddRect(a, c, Ink.C(Ink.Red), 0, default, 1.6f * s); if (e.U > 1.1f) e.Fits($"{(int)(W.Projects[b.Project].Progress * 100)}%", b.Center, Ink.Bold, 12.5f, Ink.Red, 0); }
        string told = null; foreach (var b in W.Buildings) if (b.Town == t.Id && e.Hot && b.Contains(e.Mouse.X, e.Mouse.Y, 0.5f)) told = b.Project >= 0 ? $"{b.Spec.Name}, being built" : b.Biz?.Name ?? (W.P(b.Owner) is { } o ? $"{b.Spec.Name} of {o.Name}" : b.Spec.Name); { var m = e.M(W.Player.Pos); if (e.Sees(W.Player.Pos)) { d.AddCircleFilled(m, 4 * s, Ink.C(Ink.Blue)); d.AddCircle(m, 6 * s, Ink.C(Ink.Sheet), 18, 1.5f * s); } } if (told != null && _pencil == Pencil.Hand) Beside_(e, told, Ink.Black);
        { /* how far the town's land goes */ var r = World.TownReach; Vector2 a = new(t.CX - r, t.CY - r), c = new(t.CX + r, t.CY + r); e.Dash(a, new(c.X, a.Y), Ink.C(Ink.Black, 0.5f), 1.4f, 12); e.Dash(new(c.X, a.Y), c, Ink.C(Ink.Black, 0.5f), 1.4f, 12); e.Dash(c, new(a.X, c.Y), Ink.C(Ink.Black, 0.5f), 1.4f, 12); e.Dash(new(a.X, c.Y), a, Ink.C(Ink.Black, 0.5f), 1.4f, 12); }
    }
    /// <summary>A few words next to the mouse.</summary>
    static void Beside_(Easel e, string n, uint c) { var s = e.S; var m = e.M(e.Mouse); var l = Ink.Lines(n, Ink.Bold, 15, 300 * s).ToList(); var w = l.Max(q => Ink.Size(Ink.Bold, 15, q).X) + 18 * s; var h = l.Count * 18 * s + 9 * s; var x = MathF.Min(m.X + 16 * s, e.P.X + e.Side - w - 4 * s); var y = MathF.Min(m.Y + 14 * s, e.P.Y + e.Side - h - 4 * s); e.D.AddRectFilled(Ink.F(x, y), Ink.F(x + w, y + h), Ink.C(Ink.Sheet, 0.94f), 3 * s); e.D.AddRect(Ink.F(x, y), Ink.F(x + w, y + h), Ink.C(Ink.Black, 0.6f), 3 * s, default, 1.2f * s); for (var i = 0; i < l.Count; i++) e.D.AddText(Ink.Bold, 15 * s, Ink.F(x + 9 * s, y + (4 + i * 18) * s), Ink.C(c), l[i]); }

    /// <summary>What the pencil in hand would do where the mouse is, and does when the button is let go.</summary>
    void Drawn(Town t, Easel e)
    {
        var s = e.S; var d = e.D; if (ImGui.IsKeyPressed(ImGuiKey.R, false)) { _ghostF = _ghostF + 1 & 3; _spun = true; } var end = _dragging && e.Done; if (e.Held) _dragging = true; else if (!end) _dragging = false; if (end) _dragging = false;
        if (_pencil == Pencil.Street && (e.Held || end))
        {
            var (r, no) = W.StreetFor(t, e.From.X, e.From.Y, e.Mouse.X, e.Mouse.Y); Vector2 a = new(r.X0, r.Y0), b = r.AlongX ? new(r.X0 + r.Len, r.Y0) : new(r.X0, r.Y0 + r.Len); var way = r.AlongX ? new Vector2(0, 4) : new(4, 0); d.AddRectFilled(e.M(a - way), e.M(b + way), Ink.C(no == null ? 0x3F6E3Au : Ink.Red, 0.45f)); d.AddRect(e.M(a - way), e.M(b + way), Ink.C(no == null ? 0x24401Eu : Ink.Red), 0, default, 2 * s); Beside_(e, no ?? $"{r.Len * 1.0936f:0} yards, {Goods.Money(World.StreetCost(r))} in wages", no == null ? Ink.Black : Ink.Red); if (end) Remark(W.By.LayStreet(t, e.From.X, e.From.Y, e.Mouse.X, e.Mouse.Y));
        }
        else if (_pencil is >= Pencil.Homes and <= Pencil.Clear && (e.Held || end))
        {
            int x0 = (int)MathF.Min(e.From.X, e.Mouse.X), y0 = (int)MathF.Min(e.From.Y, e.Mouse.Y), w = (int)MathF.Abs(e.From.X - e.Mouse.X), h = (int)MathF.Abs(e.From.Y - e.Mouse.Y); var clear = _pencil == Pencil.Clear; var c = clear ? Ink.Black : Inks.First(q => q.t == _pencil).c; d.AddRectFilled(e.M(x0, y0), e.M(x0 + w, y0 + h), Ink.C(c, clear ? 0.2f : 0.38f)); d.AddRect(e.M(x0, y0), e.M(x0 + w, y0 + h), Ink.C(c), 0, default, 2.2f * s); Beside_(e, World.Acreage(w * h), Ink.Black); if (end) Remark(W.By.SetAside(t, x0, y0, w, h, clear ? null : Inks.First(q => q.t == _pencil).u));
        }
        else if (_pencil >= Pencil.Hall && e.Hot)
        {
            var k = Stamps.First(q => q.Value == _pencil).Key; var z = Specs.Of(k); if (!_spun) _ghostF = Toward(t, k, e.Mouse); var b = new Building { Kind = k, W = z.W, D = z.D, Facing = _ghostF }; b.X0 = (int)(e.Mouse.X - b.WX / 2f); b.Y0 = (int)(e.Mouse.Y - b.WY / 2f); var no = W.OrderSpot(t, k, b.X0, b.Y0, _ghostF); var c = no == null ? 0x24401Eu : Ink.Red; d.AddRectFilled(e.M(b.X0, b.Y0), e.M(b.X0 + b.WX, b.Y0 + b.WY), Ink.C(c, 0.45f)); d.AddRect(e.M(b.X0, b.Y0), e.M(b.X0 + b.WX, b.Y0 + b.WY), Ink.C(c), 0, default, 2.2f * s); var door = e.M(b.ToWorld(b.W / 2f, -1.5f)); d.AddCircleFilled(door, 4 * s, Ink.C(c)); if (no != null) Beside_(e, no, Ink.Red); if (e.Click) Raise(t, k, b.X0, b.Y0, _ghostF);
        }
    }
    /// <summary>The way a house looks when its door is to open on the nearest street.</summary>
    int Toward(Town t, BKind k, Vector2 at)
    {
        var z = Specs.Of(k); var best = _ghostF; var bd = float.MaxValue; for (var f = 0; f < 4; f++) { var b = new Building { Kind = k, W = z.W, D = z.D, Facing = f }; b.X0 = (int)(at.X - b.WX / 2f); b.Y0 = (int)(at.Y - b.WY / 2f); var q = b.ToWorld(z.W / 2f, -4); foreach (var r in t.Streets) { var c = r.AlongX ? new Vector2(Math.Clamp(q.X, r.X0, r.X0 + r.Len), r.Y0) : new(r.X0, Math.Clamp(q.Y, r.Y0, r.Y0 + r.Len)); var v = Vector2.Distance(q, c); if (v < bd) { bd = v; best = f; } } } return best;
    }
    void Raise(Town t, BKind k, int x, int y, int f) { W.By.Order(t, k, x, y, f).Then(no => { Remark(no ?? $"The {Specs.Of(k).Name.ToLowerInvariant()} is ordered.", no == null ? 4 : 7); if (no == null) { _pencil = Pencil.Hand; _spun = false; _plotted = null; } }); }

    // ------------------------------------------------------------------ what there is to do

    /// <summary>The head of one thing to do: its number, or a tick when it is done.</summary>
    static void Heading(int n, string s, bool done, bool must = true) { var p = ImGui.GetCursorScreenPos(); var d = ImGui.GetWindowDrawList(); var k = Ink.S; var c = Ink.F(p.X + 13 * k, p.Y + 13 * k); d.AddCircleFilled(c, 12 * k, Ink.C(done ? Ink.Green : Ink.Black), 24); if (done) { d.AddLine(Ink.F(c.X - 5 * k, c.Y), Ink.F(c.X - 1 * k, c.Y + 5 * k), Ink.C(Ink.Sheet), 2.4f * k); d.AddLine(Ink.F(c.X - 1 * k, c.Y + 5 * k), Ink.F(c.X + 6 * k, c.Y - 5 * k), Ink.C(Ink.Sheet), 2.4f * k); } else { var z = Ink.Size(Ink.Bold, 16, $"{n}"); d.AddText(Ink.Bold, 16 * k, Ink.F(c.X - z.X / 2, c.Y - z.Y / 2), Ink.C(Ink.Sheet), $"{n}"); } d.AddText(Ink.Head, 20 * k, Ink.F(p.X + 34 * k, p.Y + 1 * k), Ink.C(Ink.Black), s); if (!must) { var z = Ink.Size(Ink.Head, 20, s); d.AddText(Ink.Italic, 15 * k, Ink.F(p.X + 42 * k + z.X, p.Y + 6 * k), Ink.C(Ink.Faded), "if you like"u8); } ImGui.Dummy(Ink.F(1, 28 * k)); }

    /// <summary>One public building: ordered by pointing at the plan, or wherever the surveyor thinks best.</summary>
    void Public(Town t, BKind k, bool desk, string why)
    {
        var name = Specs.Of(k).Name; var b = W.Buildings.Find(q => q.Kind == k && q.Town == t.Id && !q.Ruined); if (b != null) { if (b.Project >= 0 && !W.Projects[b.Project].Done) { var j = W.Projects[b.Project]; Ink.Meter("Built", j.Progress, Ink.Green, 280); var lack = b.Spec.Cost.Where(q => j.Used[(int)q.Good] + b.Stock[(int)q.Good] < q.N).Select(q => Goods.Name(q.Good).ToLowerInvariant()).ToList(); if (lack.Count > 0) Ink.Say("Still to come: " + string.Join(", ", lack.Take(5)) + (lack.Count > 5 ? " and more" : ""), Ink.Italic, 15.5f, Ink.Faded); } return; }
        var no = W.OrderNo(t, k); if (why != null) Ink.Say(why, Ink.Body, 17); var on = _pencil == Stamps[k]; if (Ink.Button(on ? "Click on the plan" : "Choose the place", 176, desk && no == null, on || k == BKind.TownHall, size: 15.5f)) { _pencil = on ? Pencil.Hand : Stamps[k]; _spun = false; } Ink.Beside(6); if (Ink.Button("Where the surveyor thinks best", 236, desk && no == null, size: 15.5f)) { if (W.LotFor(t, k) is { } l) Raise(t, k, l.x, l.y, l.f); else Remark("The surveyor finds no lot on the streets there are. Draw another."); }
        Ink.Say(no ?? $"About {Goods.Money(W.EstimateCost(k, t.Id) * 11 / 10)} from the chest.", Ink.Italic, 15.5f, no == null ? Ink.Faded : Ink.Red);
    }

    void StepsLeaf(Town t, bool desk)
    {
        var hall = W.HallStands(t); void Tool(Pencil p, string s, float w, string tip = null) { if (Ink.Button(s, w, desk, _pencil == p, tip, 15.5f)) _pencil = _pencil == p ? Pencil.Hand : p; }
        Heading(1, "The town hall", hall); if (!hall) Public(t, BKind.TownHall, desk, "Nothing is official before it stands: no police, no railroad, no electric light."); Ink.Gap(7);
        Heading(2, "A railroad station", W.StopB.Any(q => W.B(q)?.Town == t.Id && W.B(q).Done), false); if (W.SpurOf(t) is { } sp) { if (!sp.Open) { Ink.Meter("Laid", sp.Goal <= 0 ? 1 : sp.Laid / sp.Goal, Ink.Blue, 280); Ink.Say($"{Far(sp.Laid)} of {Far(sp.Goal)}, {sp.Gang.Count} {(sp.Gang.Count == 1 ? "man" : "men")} at work, {Goods.Money(sp.Fund - sp.Spent)} left", Ink.Italic, 15.5f, Ink.Faded); } if (W.B(sp.Depot) is { Done: false } dp && dp.Project >= 0) Ink.Meter("Depot", W.Projects[dp.Project].Progress, Ink.Green, 280); else if (sp.Open) Ink.Say("Trains stop here.", Ink.Italic, 16, Ink.Faded); }
        else if (W.CountAll(t.Id, BKind.Station) == 0)
        {
            if (_plotted != null && _plottedDay != W.Day) _plotted = null; if (_plotted is not { } pl) { Ink.Say("The farther away the rails are, the dearer the line.", Ink.Body, 17); if (Ink.Button("Have a line surveyed", 220, desk, size: 15.5f)) { _plotted = W.PlanRail(t); _plottedDay = W.Day; if (_plotted.Value.no == null && _plotted.Value.way.X.Count > 1) { var way = _plotted.Value.way; float x0 = way.X.Min(), x1 = way.X.Max(), y0 = way.Y.Min(), y1 = way.Y.Max(); _plat.Span = MathF.Max(600, MathF.Max(MathF.Max(x1 - x0, y1 - y0), 0) * 1.25f + 120); _plat.At = new((x0 + x1) / 2, (y0 + y1) / 2); } } }
            else if (pl.no != null) Ink.Say(pl.no, Ink.Italic, 16.5f, Ink.Red); else { Ink.Row(pl.way.Len > 0 ? $"{Far(pl.way.Len)} of line and a depot" : "A depot beside the line", Goods.Money(pl.cost)); var can = hall && t.Treasury >= pl.cost; if (Ink.Button("Order it", 150, desk && can, true, size: 15.5f)) { W.By.OrderRail(t).Then(no => { Remark(no ?? "The company sends a gang on the next train."); if (no == null) _plotted = null; }); } if (!can) Ink.Say(!hall ? "The hall has to stand first." : $"The chest is {Goods.Money(pl.cost - t.Treasury)} short.", Ink.Italic, 15.5f, Ink.Red); }
        }
        Ink.Gap(7); Heading(3, "Streets", t.Streets.Count > 1 && !t.Streets.Exists(q => q.Raw)); Tool(Pencil.Street, "Draw a street", 176, "Houses and shops stand along the streets"); Ink.Gap(1);
        for (var i = 0; i < t.Streets.Count; i++) { var r = t.Streets[i]; if (!r.Raw && t.Streets.Count > 6) continue; Ink.Row(r.Name, r.Raw ? r.Graded <= 4 ? "staked out" : $"{100 * r.Graded / r.Len}% level" : r.Paved ? "paved" : "in use", size: 16.5f); if (r.Raw && r.Graded <= 4 && i > 0 && Ink.Button($"Take {r.Name} off the plan", 0, desk, size: 13.5f)) { Remark(W.By.DropStreet(t, i)); break; } }
        Ink.Gap(7); Heading(4, "What the land is for", t.Quarters.Count > 0 || t.Auto); for (var i = 0; i < Inks.Length; i++) { var q = Inks[i]; var at = ImGui.GetCursorScreenPos(); Tool(q.t, "   " + q.s, 134, q.tip); ImGui.GetWindowDrawList().AddRectFilled(Ink.F(at.X + 9 * Ink.S, at.Y + 10 * Ink.S), Ink.F(at.X + 20 * Ink.S, at.Y + 21 * Ink.S), Ink.C(q.c)); if (i % 3 != 2) Ink.Beside(6); } Tool(Pencil.Clear, "Clear", 134, "Land that is not set aside stays empty"); var auto = t.Auto; if (Ink.Tick("Let people build where they please", ref auto) && desk) W.By.SetAuto(t, auto); if (!t.Auto && t.Quarters.Count == 0) Ink.Say("Nobody can build before some land is set aside.", Ink.Italic, 15.5f, Ink.Red);
        Ink.Gap(7); Heading(5, "Taxes", true); Rates(t, desk);
        Ink.Gap(7); Heading(6, "Police", W.Find(t.Id, BKind.Sheriff) != null, false); Public(t, BKind.Sheriff, desk, null); if (W.CountAll(t.Id, BKind.Sheriff) > 0)
        {
            var st = W.Buildings.Find(q => q.Kind == BKind.Sheriff && q.Town == t.Id && !q.Ruined); var on = st?.Biz?.Slots.Count(q => q.Worker >= 0) ?? 0; Ink.Row("Men on the force", $"{on} of {t.Officers}", note: st?.Biz == null ? null : $"{Goods.Money(st.Biz.Slots.Sum(q => q.Wage))} a day"); if (Ink.Button("One man less", 130, desk && t.Officers > 1, size: 14.5f)) W.By.SetForce(t, t.Officers - 1); Ink.Beside(6); if (Ink.Button("One man more", 130, desk && t.Officers < 8, size: 14.5f)) W.By.SetForce(t, t.Officers + 1); if (!t.Police) { Ink.Beside(6); if (Ink.Button("Buy uniforms", 130, desk, tip: $"{Goods.Money(W.UniformCost(t))}. A trained force with helmets and numbered badges", size: 14.5f)) W.By.Uniform(t).Then(no => Remark(no ?? "The coats and helmets are here.")); }
        }
        Ink.Gap(7); Heading(7, "Electric light", W.Find(t.Id, BKind.Power) != null, false); Public(t, BKind.Power, desk, null); if (W.Find(t.Id, BKind.Power) is { Done: true }) Ink.Say(t.PowerOn ? "The dynamo is running. Houses ask to be wired up as they can pay for it." : "The power house stands, but the dynamo is still.", Ink.Italic, 15.5f, Ink.Faded);
        Ink.Gap(9); Ink.Rule(); Ink.Label("More for the town"); { var wait = W.Backlog(t); var fleet = W.Fleet(t).Count; Ink.Row("Freight wagons", $"{fleet}", note: wait > 0 ? $"{wait} {(wait == 1 ? "load is" : "loads are")} waiting to be fetched" : null, size: 17); if (Ink.Button($"Buy a wagon for {Goods.Money(World.WagonCost)}", 0, desk && fleet < 4 && t.Treasury >= World.WagonCost, size: 15.5f, tip: "Planks, glass and nails come sooner, and so do the houses")) W.By.BuyWagon(t).Then(no => Remark(no ?? "Somebody is sent to bring it in.")); Ink.Gap(4); } foreach (var k in new[] { BKind.Church, BKind.School }) { Ink.Say(Specs.Of(k).Name, Ink.Bold, 17); if (W.Find(t.Id, k) is { Done: true }) Ink.Say("It stands.", Ink.Italic, 15.5f, Ink.Faded); else Public(t, k, desk, null); Ink.Gap(3); }
    }

    void Rates(Town t, bool desk)
    {
        float a = t.Tax, b = t.Levy; void Pick(string s, ref float v, string shown, string tip) { Ink.Row(s, shown, size: 17, tip: tip); if (Ink.Button("Less", 70, desk && v > 0, size: 14)) v--; Ink.Beside(6); if (Ink.Button("More", 70, desk && v < 20, size: 14)) v++; }
        Pick("Every house pays", ref a, $"{t.Tax} cents a day", "Taken from whoever owns the house"); Pick("Shops pay", ref b, $"{t.Levy} cents in the dollar", "Of what they take in"); if ((int)a != t.Tax || (int)b != t.Levy) W.By.SetRates(t, (int)a, (int)b); Ink.Say(t.Tax + t.Levy > 14 ? "People grumble, and those who hear of it stay away." : t.Tax + t.Levy < 5 ? "Word gets about that it is cheap to live here." : "About what is asked elsewhere.", Ink.Italic, 15.5f, t.Tax + t.Levy > 14 ? Ink.Red : Ink.Faded);
    }

    void ChestLeaf(Town t, bool desk)
    {
        Ink.Row("In the chest", Goods.Money(t.Treasury)); Ink.Row("You put in, all told", Goods.Money(Math.Max(0, t.Put))); Ink.Row("You carry", Goods.Money(W.Player.Money), col: Ink.Faded); Ink.Gap(5);
        foreach (var (n, c) in new[] { ("$10", 1000L), ("$100", 10000L), ("$500", 50000L) }) { if (Ink.Button("Put in " + n, 130, desk && W.Player.Money >= c, size: 15)) Remark(W.By.Chest(t, c)); Ink.Beside(6); } ImGui.NewLine(); foreach (var (n, c) in new[] { ("$10", 1000L), ("$100", 10000L), ("$500", 50000L) }) { if (Ink.Button("Take " + n, 130, desk && t.Treasury >= c, size: 15, tip: c > Math.Max(0, t.Put) ? "That is more than you put in. The town can count." : null)) Remark(W.By.Chest(t, -c)); Ink.Beside(6); } ImGui.NewLine(); Ink.Gap(8);
        BooksLeaf(t); Ink.Label("What costs the town money"); long wages = 0; foreach (var b in W.Buildings) if (b.Town == t.Id && b.Biz is { Owner: -1, Closed: false } z) { var w = z.Slots.Where(q => q.Worker >= 0).Sum(q => q.Wage); if (w <= 0) continue; wages += w; Ink.Row(z.Name, Goods.Money(w) + " a day", size: 17); } if (wages == 0) Ink.Say("Nobody is on the payroll yet.", Ink.Italic, 16.5f, Ink.Faded); Ink.Gap(8);
        var g = t.Grants; if (Ink.Tick("Help people who are short to open a trade", ref g) && desk) W.By.SetGrants(t, g); Ink.Say("The chest makes up what they lack, never more than a third of what is in it. Shops and farms come sooner that way.", Ink.Italic, 15.5f, Ink.Faded); Ink.Gap(8); Ink.Label("Taxes"); Rates(t, desk);
    }

    void TownLeaf(Town t)
    {
        ActsLeaf(t); var (all, parts) = W.Allure(t); Ink.Label("Why people come, or stay away"); foreach (var (why, by) in parts.OrderByDescending(q => q.by)) { Ink.Row(why, by > 0 ? new string('+', Math.Clamp((int)(by * 16 + 1), 1, 5)) : new string('-', Math.Clamp((int)(-by * 16 + 1), 1, 5)), col: by > 0 ? Ink.Green : Ink.Red, size: 17); } Ink.Gap(2); Ink.Say(all < 0.08f ? "As things are, nobody wants to come." : all < 0.3f ? "Now and then somebody makes up their mind to come." : all < 0.6f ? "People talk about the place, and some pack their things." : "Everybody wants to come here.", Ink.Italic, 16.5f, all < 0.08f ? Ink.Red : Ink.Faded); Ink.Gap(8);
        if (!string.IsNullOrEmpty(t.Snag)) { Ink.Label("What people complain of", Ink.Red); foreach (var l in t.Snag.Split('\n')) Ink.Say(l, Ink.Body, 17, Ink.Red); Ink.Gap(8); } Ink.Label("What the town could do with"); var w = W.Wanted(t).OrderByDescending(q => q.much).Take(7).ToList(); if (w.Count == 0) Ink.Say("Nothing just now.", Ink.Italic, 16.5f, Ink.Faded); foreach (var (k, _) in w) { var u = World.UseOf(k); var ok = W.RoomFor(t, u); Ink.Row(Specs.Of(k).Name, ok ? "there is land" : $"no land for {World.UseName(u)}", col: ok ? Ink.Black : Ink.Red, size: 17); } Ink.Gap(8);
        Ink.Label("Being built"); var any = false; foreach (var j in W.Projects) if (!j.Done && j.Town == t.Id && W.B(j.Building) is { } b) { any = true; Ink.Row(j.Why == "down" ? $"{b.Spec.Name}, coming down" : b.Biz?.Name ?? $"{b.Spec.Name}{(W.P(b.Owner) is { } o ? " of " + o.Name : "")}", $"{(int)(j.Progress * 100)}%", size: 17); } if (!any) Ink.Say("Nothing.", Ink.Italic, 16.5f, Ink.Faded); Ink.Gap(8); Ink.Label("Who lives here"); foreach (var g in W.People.Where(p => p.Alive && p.Town == t.Id && !p.IsPlayer).GroupBy(p => p.Job >= 0 && W.B(p.Job)?.Biz?.Slots.Find(q => q.Worker == p.Id) is { } sl ? Specs.TradeName(sl.Trade) : p.Adult(W.Day) ? "without steady work" : "children").OrderByDescending(q => q.Count())) Ink.Row(Upper(g.Key), g.Count().ToString(), size: 17);
    }
}
