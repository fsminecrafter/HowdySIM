using System.Numerics;
using Brutal.ImGuiApi;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>A rectangle being drawn on the ground with the mouse: a plot to buy, a field to break or a pen to fence.</summary>
public sealed class Survey { public int What, X, Y, W, H; public Vector2 From; public bool Down, Ok; public string Why; public Crop Crop; }

/// <summary>The player's land: buying it, saying what it is for, and laying out what goes on it.</summary>
public sealed partial class App
{
    Survey _lay; int _landTab; Species _buyKind = Species.Cow; int _buyN = 2; string _placeNo;
    static readonly string[] LayName = ["plot", "field", "pen"];
    void Lay(int what, Crop crop = Crop.None) { _lay = new Survey { What = what, Crop = crop }; Scene.Placing = null; Page = Leaf.None; }

    /// <summary>Press, drag and let go. The corner that was pressed stays where it is.</summary>
    void Surveying()
    {
        var io = ImGui.GetIO(); var l = _lay; Scene.Laying = l; if (ImGui.IsMouseClicked(ImGuiMouseButton.Right)) { if (l.Down) l.Down = false; else { _lay = null; Scene.Laying = null; } return; }
        var z = W.Player.In >= 0 ? 0 : W.HeightAt(W.Player.X, W.Player.Y); Vector3 q = default; for (var i = 0; i < 4; i++) { q = Scene.View.Pick(io.MousePos.X, io.MousePos.Y, z); z = W.HeightAt(Math.Clamp(q.X, 1, World.S - 2), Math.Clamp(q.Y, 1, World.S - 2)); } var at = new Vector2(q.X, q.Y);
        if (!l.Down) { l.From = at; if (!io.WantCaptureMouse && ImGui.IsMouseClicked(ImGuiMouseButton.Left)) l.Down = true; }
        Stretch(l, at); if (!l.Down || !ImGui.IsMouseReleased(ImGuiMouseButton.Left)) return; l.Down = false; if (l.W < 5 && l.H < 5) return; if (l.Why != null) { Say(l.Why); return; } LayDown(l);
    }
    void Stretch(Survey l, Vector2 at)
    {
        // a field or a pen keeps to the plot it was begun on, with a pace left for the fence
        if (l.What != 0 && W.PlotAt(l.From.X, l.From.Y, 2) is { } p) { Vector2 lo = new(p.X0 + 1, p.Y0 + 1), hi = new(p.X0 + p.W - 1, p.Y0 + p.H - 1); l.From = Vector2.Clamp(l.From, lo, hi); at = Vector2.Clamp(at, lo, hi); }
        int x0 = (int)MathF.Floor(MathF.Min(l.From.X, at.X)), y0 = (int)MathF.Floor(MathF.Min(l.From.Y, at.Y)), x1 = (int)MathF.Ceiling(MathF.Max(l.From.X, at.X)), y1 = (int)MathF.Ceiling(MathF.Max(l.From.Y, at.Y)); l.X = x0; l.Y = y0; l.W = Math.Max(1, x1 - x0); l.H = Math.Max(1, y1 - y0); if (l.What == 1) { l.W = Math.Max(2, l.W & ~1); l.H = Math.Max(2, l.H & ~1); }
        l.Why = l.What == 0 ? W.PlotCheck(l.X, l.Y, l.W, l.H) ?? (W.Player.Money < W.PlotPrice(l.X, l.Y, l.W, l.H) ? $"It costs {Goods.Money(W.PlotPrice(l.X, l.Y, l.W, l.H))}, and you have {Goods.Money(W.Player.Money)}." : null) : W.GroundCheck(l.X, l.Y, l.W, l.H, l.What == 2); l.Ok = l.Why == null;
    }
    string LayDown(Survey l)
    {
        string no = null; (l.What switch { 0 => W.By.BuyPlot(l.X, l.Y, l.W, l.H), 1 => W.By.LayField(l.X, l.Y, l.W / 2, l.H / 2, l.Crop), _ => W.By.LayPen(l.X, l.Y, l.W, l.H) }).Then(n => { no = n; if (n != null) { Say(n); return; } _lay = null; Scene.Laying = null; _sound?.Click();
        _landTab = l.What; if (l.What == 0) Say($"{World.Acreage(l.W * l.H)}, yours.", 4); When(() => l.What == 0 ? W.Plots.FindLast(q => q.Owner == W.You && q.X0 == l.X && q.Y0 == l.Y) : W.PlotAt(l.X + l.W / 2f, l.Y + l.H / 2f), p => Turnpage(Leaf.Land, p.Id)); }); return no;
    }
    /// <summary>The line at the foot of the screen while land is being measured out, and whether it is good news.</summary>
    (string text, bool ok)? LayHint()
    {
        if (_lay is not { } l) return null; if (!l.Down) return ($"{(l.What == 0 ? "Hold the button at one corner of the plot and drag to the other" : l.What == 1 ? "Drag out the field on your plot" : "Drag out the pen on your plot")}. Right button to leave it.", true); var size = $"{l.W} by {l.H} metres";
        return l.Why != null ? ($"{size}. {l.Why}", false) : (l.What switch { 0 => $"{size}, {Goods.Money(W.PlotPrice(l.X, l.Y, l.W, l.H))}. Let go to buy it.", 1 => $"{size}. Let go and the hands will break it.", _ => $"{size}, room for {l.W * l.H / 24} cattle or {l.W * l.H / 12} sheep. Let go to mark it out." }, true);
    }

    // ------------------------------------------------------------------ the page of a plot

    void LandPage()
    {
        if ((uint)_pageId >= W.Plots.Count || W.Plots[_pageId].Sold || W.Plots[_pageId].Owner != W.You) { Page = Leaf.None; return; } var p = W.Plots[_pageId]; var farm = p.Use == PlotUse.Farm ? W.FarmOf(p) : null; if (farm?.Biz == null) _landTab = 0; if (!Ink.Open("land", 980, 800, farm?.Biz != null ? farm.Biz.Name : $"{Upper(World.Acreage(p.W * p.H))} {(W.TownAt(p.Center.X, p.Center.Y) != null ? "in" : "near")} {W.T(p.Town)?.Name}")) Page = Leaf.None;
        Ink.Centre($"{(farm?.Biz != null ? World.Acreage(W.Plots.Where(q => !q.Sold && W.FarmOf(q) == farm).Sum(q => q.W * q.H)) + $" near {W.T(p.Town)?.Name}, bought" : "Bought")} {Cal.Date(p.Bought)}. {(p.Use == PlotUse.Open ? "It is not set aside for anything yet." : $"Set aside for {World.UseName(p.Use)}.")}", Ink.Italic, 17, Ink.Faded); if (farm?.Biz != null) Ink.Tabs(["The plot", "Fields", "Animals"], ref _landTab); else Ink.Rule(2);
        Ink.Pane("land" + _landTab, -1, -1, () => { if (_landTab == 1) FieldsLeaf(p, farm); else if (_landTab == 2) BeastsLeaf(p, farm); else PlotLeaf(p, farm); }); Ink.Close();
    }
    static string Upper(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s[1..];

    void PlotLeaf(Plot p, Building farm)
    {
        Ink.Label("What it is for"); foreach (var (u, s, tip) in new[] { (PlotUse.Farm, "A farm", "Fields, pens, a farmhouse for the hands and a barn"), (PlotUse.Home, "A home", "A house of your own, and a barn if you like"), (PlotUse.Trade, "A business", "A store, a saloon, a workshop") }) { if (Ink.Button(s, 180, true, p.Use == u, tip)) Say(W.By.SetUse(p, u)); Ink.Beside(10); } ImGui.NewLine(); Ink.Gap(10);
        if (p.Use == PlotUse.Farm) FarmLeaf(p, farm); else if (p.Use != PlotUse.Open)
        {
            Ink.Label("What stands on it"); var any = false; foreach (var b in W.Buildings) if (b.Owner == W.You && p.Holds(b.Center.X, b.Center.Y)) { any = true; OwnRow(b); } if (any) Ink.Say("Look at one to sell it, stop building it or pull it down.", Ink.Italic, 16, Ink.Faded); if (!any) Ink.Say("Nothing yet.", Ink.Italic, 18, Ink.Faded); Ink.Gap(8); if (Ink.Button(p.Use == PlotUse.Home ? "Choose a house to build" : "Choose what to build", 280, true, !any)) { _plan = p.Use == PlotUse.Home ? BKind.Cabin : BKind.Store; Turnpage(Leaf.Build, 0); }
        }
        Ink.Gap(14); Ink.Rule(); Ink.Row("Paid for the land", Goods.Money(p.Paid)); if (W.OnPlot(p) > 0) { Ink.Say("The land office only takes back empty land. A building can also be sold together with the land.", Ink.Italic, 16, Ink.Faded); if (Twice(-10 - p.Id, "Clear the whole plot", "Yes, take everything away", 240, tip: "Gives up the fields and pens, and has every building on it pulled down")) Say(W.By.ClearPlot(p), 6); Ink.Beside(10); } if (Ink.Button("Give it back to the land office", 300, W.OnPlot(p) == 0, tip: W.OnPlot(p) > 0 ? "Not while something of yours stands on it" : p.Bought == W.Day ? "They give back what you paid, today" : "They give back four fifths of what you paid")) { W.By.SellPlot(p).Then(s => { Say(s); if (p.Sold) Page = Leaf.None; }); }
    }

    void FarmLeaf(Plot p, Building farm)
    {
        Ink.Label("The farmhouse"); if (farm == null && W.Buildings.Find(b => b.Owner == W.You && b.Kind is BKind.Farm or BKind.Barn && p.Holds(b.Center.X, b.Center.Y)) is { } old) { OwnRow(old); foreach (var b in W.Buildings) if (b != old && b.Owner == W.You && p.Holds(b.Center.X, b.Center.Y)) OwnRow(b); return; } if (farm == null) { Ink.Say("A farm begins with a house. The hands who work the land live in it, and nobody will come to work without one.", Ink.Body, 18); Ink.Gap(4); if (Ink.Button("Choose where the farmhouse stands", 340, true, true)) Placing(BKind.Farm); return; }
        var z = farm.Biz; if (!farm.Done) { var j = W.Projects[farm.Project]; Ink.Meter("Built", j.Progress, Ink.Green, 420); if (Ink.Button("The plans", 160)) Turnpage(Leaf.Plans, j.Id); }
        else { Ink.Row("Hands at work", $"{z.Slots.Count(s => s.Worker >= 0)} of {z.Slots.Count}"); Ink.Row("Living in the house", $"{farm.Folk.Count} of {farm.Spec.Beds} beds"); Ink.Row("In the till", Goods.Money(z.Till), col: z.Till < z.Slots.Sum(s => s.Wage) ? Ink.Red : Ink.Black, note: z.Till < z.Slots.Sum(s => s.Wage) ? "not enough for tomorrow's wages" : null); if (Ink.Button("One hand less", 150, z.Slots.Count > 1, size: 15)) W.By.SetHands(farm, z.Slots.Count - 1); Ink.Beside(6); if (Ink.Button("One hand more", 150, z.Slots.Count < 8, size: 15)) W.By.SetHands(farm, z.Slots.Count + 1); Ink.Beside(6); if (Ink.Button("Open the books", 170, size: 15)) Turnpage(Leaf.Books, farm.Id); } Ink.Beside(6); if (Ink.Button(farm.Done ? "Sell or pull down" : "Stop building", 180, size: 15)) Turnpage(Leaf.Estate, farm.Id);
        Ink.Gap(10); Ink.Label("The barn"); var barn = W.Buildings.Find(b => b.Kind == BKind.Barn && b.Farm == farm.Id && !b.Razed); if (barn != null && (barn.Ruined || W.Falling(barn))) { OwnRow(barn); } else if (barn == null) { Ink.Say("Not needed, but the animals sleep warm in one and the wolves cannot get at them.", Ink.Body, 18); Ink.Gap(4); if (Ink.Button("Choose where the barn stands", 300)) Placing(BKind.Barn); } else if (!barn.Done) { Ink.Meter("Built", W.Projects[barn.Project].Progress, Ink.Green, 420); if (Ink.Button("The plans", 160)) Turnpage(Leaf.Plans, barn.Project); } else Ink.Row("It stands", $"{W.Animals.Count(a => a is { Dead: false } && a.Barn == barn.Id)} animals inside just now"); if (barn is { Ruined: false } && !W.Falling(barn)) { if (barn.Done) Ink.Gap(2); else Ink.Beside(6); if (Ink.Button(barn.Done ? "Pull it down" : "Stop building", 160, size: 15)) Turnpage(Leaf.Estate, barn.Id); }
        Ink.Gap(10); Ink.Label("In store"); var any = false; foreach (var g in new[] { G.Wheat, G.Corn, G.Vegetables, G.Cotton, G.Hay, G.Milk, G.Eggs, G.Wool, G.Meat, G.Hide, G.Plank }) if (farm.Stock[(int)g] > 0) { any = true; Ink.Row(Goods.Name(g), farm.Stock[(int)g].ToString()); } if (!any) Ink.Say("Nothing.", Ink.Italic, 17, Ink.Faded);
    }

    static readonly (Crop crop, string name)[] Sowable = [(Crop.None, "What pays"), (Crop.Wheat, "Wheat"), (Crop.Corn, "Corn"), (Crop.Vegetables, "Vegetables"), (Crop.Cotton, "Cotton"), (Crop.Hay, "Hay")];
    void FieldsLeaf(Plot p, Building farm)
    {
        var n = 0; foreach (var f in W.Fields)
        {
            if (f.Farm != farm.Id) continue; n++; int sod = 0, sown = 0; float ripe = 0; for (var i = 0; i < f.N; i++) { if (f.State[i] == 2) sod++; else if (f.State[i] == 1) { sown++; ripe += Mx.Sat(f.Growth[i]); } } var here = p.Holds(f.X0 + f.NX, f.Y0 + f.NY); Ink.Say($"Field {n}, {World.Acreage(f.N * 4)}{(here || p.Deed ? "" : ", on other land of yours")}", Ink.Bold, 19);
            Ink.Say(sod > 0 ? $"{(f.N - sod) * 100 / f.N} parts in a hundred of the sod is broken." : sown == 0 ? "Bare, waiting for seed." : $"{f.Crop}, {(int)(ripe / sown * 100)} parts in a hundred ripe, {sown} of {f.N} squares standing.", Ink.Italic, 17, Ink.Faded); if (f.Fence >= 0) Ink.Say(sod > 0 ? "The fence comes when the ground is broken." : $"The fence is up to post {f.Fence} of {f.Round}.", Ink.Italic, 16, Ink.Faded);
            Ink.Gap(2); foreach (var (c, name) in Sowable) { if (Ink.Button(name, 112, true, f.Want == c, c == Crop.None ? "The hands sow whatever fetches the best price" : "From the next sowing on", 14)) W.By.Plant(f, c); Ink.Beside(5); } if (Ink.Button("Give it up", 100, tip: "The fence comes down and the grass comes back", size: 14)) Say(W.By.Clear(f)); Ink.Gap(10);
        }
        if (n == 0) Ink.Say("No field yet. Mark one out, and the hands break the sod, sow it and put a fence round it. You can lend a hand yourself.", Ink.Body, 18); Ink.Gap(4); if (Ink.Button("Lay out a field", 240, true, n == 0)) Lay(1);
    }

    void BeastsLeaf(Plot p, Building farm)
    {
        var n = 0; foreach (var q in W.Pens)
        {
            if (q.Farm != farm.Id) continue; n++; var held = W.InPen(q.Id); var fed = W.Animals.Where(a => a is { Dead: false } && a.Pen == q.Id).Select(a => a.Food).DefaultIfEmpty(1).Average(); Ink.Row($"Pen {n}, {q.W} by {q.H} metres", q.Done ? $"{held:0} of {q.Space} places taken" : $"fence up to post {q.Fence} of {q.Round}", note: q.Done && held > 0 ? fed > 0.62f ? "well fed" : fed > 0.35f ? "hungry" : "starving" : null, col: fed < 0.35f ? Ink.Red : Ink.Black); if (held < 1) { if (Ink.Button("Pull it down", 130, size: 14)) Say(W.By.Clear(q)); }
        }
        if (n == 0) Ink.Say("Cows, pigs and sheep need a pen. Hens look after themselves in the yard.", Ink.Body, 18); if (Ink.Button("Mark out a pen", 220, true, n == 0)) Lay(2); Ink.Gap(10); Ink.Label("What you keep"); var any = false;
        foreach (var k in new[] { Species.Cow, Species.Pig, Species.Sheep, Species.Chicken }) { var c = W.Head(farm.Id, k); if (c == 0) continue; any = true; var young = W.Animals.Count(a => a is { Dead: false } && a.OwnerBiz == farm.Id && a.Kind == k && a.Grown(W.Day) < 1); Ink.Row($"{c} {World.Call(k, c)}", k switch { Species.Cow => "milk, meat and hides", Species.Sheep => "wool and meat", Species.Pig => "meat", _ => "eggs" }, note: young > 0 ? $"{young} still growing" : null); if (Ink.Button("Sell one", 104, size: 14)) Say(W.By.SellHead(farm, k, 1), 6); Ink.Beside(5); if (Ink.Button("Sell half", 104, c > 1, size: 14)) Say(W.By.SellHead(farm, k, (c + 1) / 2), 6); Ink.Beside(5); if (Ink.Button("Sell all", 104, c > 1, size: 14)) Say(W.By.SellHead(farm, k, c), 6); Ink.Gap(4); }
        if (!any) Ink.Say("Nothing yet.", Ink.Italic, 17, Ink.Faded); foreach (var d in W.Droves) if (d.State != 2 && (d.To == farm.Id || d.From == farm.Id && W.B(d.To).Kind == BKind.Station)) Ink.Row($"{d.N} {World.Call(d.Kind, d.N)} {(d.To == farm.Id ? "bought" : "sold")}", d.State switch { 0 => $"waiting at {W.NameOf(W.B(d.From))}", 1 => "on the road", 3 => $"on the next train to {W.T(W.B(d.From).Town)?.Name}", _ => "in the yard at the depot" });
        Ink.Gap(10); Ink.Label("The knife"); foreach (var (v, s, tip) in new[] { (-1, "As they see fit", "The hands butcher when the pen is full or the meat runs low"), (4, "Spare four", null), (8, "Spare eight", null), (16, "Spare sixteen", null), (99, "Spare them all", "No animal is butchered unless you do it yourself") }) { if (Ink.Button(s, 148, true, farm.Keep == v, tip ?? "So many grown ones of each kind are left alone", 14)) W.By.Spare(farm, v); Ink.Beside(5); } ImGui.NewLine(); Ink.Gap(10);
        Ink.Label("Buy animals"); foreach (var k in new[] { Species.Cow, Species.Pig, Species.Sheep, Species.Chicken }) { if (Ink.Button(Upper(World.Call(k, 2)), 118, true, _buyKind == k, size: 15)) _buyKind = k; Ink.Beside(6); } Ink.Beside(20); foreach (var c in new[] { 1, 2, 4, 6 }) { if (Ink.Button(c.ToString(), 44, true, _buyN == c, size: 15)) _buyN = c; Ink.Beside(5); } ImGui.NewLine();
        var no = farm.Done ? W.HeadCheck(farm, _buyKind, _buyN) : "The farmhouse has to be finished first."; var (from, each) = W.Offer(farm, _buyKind, _buyN); Ink.Row(from != null ? $"{Upper(from.Biz.Name)} would part with them" : "Nobody near has any to spare. They would come by rail", $"{Goods.Money(each)} apiece"); if (no != null) Ink.Say(no, Ink.Italic, 17, Ink.Red); if (Ink.Button($"Buy {_buyN} for {Goods.Money(each * _buyN)}", 260, no == null && W.Player.Money >= each * _buyN, true)) Say(W.By.BuyHead(farm, _buyKind, _buyN), 9); Ink.Say("One of the hands fetches them and drives them home, unless you would rather do it yourself.", Ink.Italic, 16, Ink.Faded);
    }

    /// <summary>The head of the build page: land to buy, and what is owned already.</summary>
    void LandRows()
    {
        Ink.Label("Land"); if (Ink.Row("Buy a plot of land", "farm, home or business", true)) Lay(0); foreach (var p in W.Plots) if (!p.Sold && p.Owner == W.You && !(p.Deed && W.FarmOf(p) is { } of && !p.Holds(of.Center.X, of.Center.Y)) && Ink.Row($"{Upper(World.Acreage(p.W * p.H))} near {W.T(p.Town)?.Name}", p.Use == PlotUse.Open ? "not in use" : p.Use == PlotUse.Farm && W.FarmOf(p) is { Biz: { } fz } ? fz.Name : World.UseName(p.Use), true)) { _landTab = 0; Turnpage(Leaf.Land, p.Id); } Ink.Gap(6);
    }
}

public sealed partial class Scene
{
    Model _sale; Model SaleText()
    {
        if (_sale != null) return _sale; var txt = new List<TxtVtx>(); foreach (var s in new[] { -1, 1 }) { _t.Lay(txt, "FOR SALE", 0.27f, 1.08f, 0x8A2E22, (x, y) => new Vector3(s * x, s < 0 ? -0.055f : -0.010f, 1.24f + y)); _t.Lay(txt, "THIS FIELD, INQUIRE AT THE HOUSE", 0.10f, 1.08f, 0x2E2018, (x, y) => new Vector3(s * x, s < 0 ? -0.055f : -0.010f, 1.09f + y)); } return _sale = _r.Upload(new Mb(), [], txt);
    }
    public Survey Laying; readonly Dictionary<int, float> _gates = new();
    /// <summary>The line of a rectangle being drawn on the ground, following every rise.</summary>
    void Chain()
    {
        var l = Laying; var col = l.Ok ? new Vector4(0.45f, 0.85f, 0.5f, 0.55f) : new Vector4(0.95f, 0.35f, 0.25f, 0.55f); if (!l.Down) { Dot(l.From.X, l.From.Y, 0.45f); return; } var step = MathF.Max(0.5f, (l.W + l.H) / 160f);
        for (var x = 0f; x <= l.W; x += step) { Dot(l.X + x, l.Y, 0.3f); Dot(l.X + x, l.Y + l.H, 0.3f); } for (var y = 0f; y <= l.H; y += step) { Dot(l.X, l.Y + y, 0.3f); Dot(l.X + l.W, l.Y + y, 0.3f); }
        void Dot(float x, float y, float r) => _r.Puffs.Add(new Puff { P = new(x, y, _w.HeightAt(Math.Clamp(x, 1, World.S - 2), Math.Clamp(y, 1, World.S - 2)) + 0.25f), R = r, C = col with { W = 0.85f }, Kind = 1, Glow = 1.8f, Stretch = 1 });
    }
    /// <summary>Stakes round land of one's own, the gates of the pens, and a board on any field that is for sale.</summary>
    void Acres()
    {
        if (Zoom > 85) return; var w = _w; foreach (var p in w.Plots) if (!p.Sold) { if (w.OnPlot(p) == 0) { if (Zoom < 60) Pegs(p.X0, p.Y0, p.X0 + p.W, p.Y0 + p.H, true); } else if (!p.Deed) Pegs(p.X0, p.Y0, p.X0 + p.W, p.Y0 + p.H, false); }
        foreach (var n in w.Pens)
        {
            if (n.Farm < 0) continue; if (n.Fence >= 0) { if (Zoom < 60) Pegs(n.X0 - 0.5f, n.Y0 - 0.5f, n.X0 + n.W + 0.5f, n.Y0 + n.H + 0.5f, true); continue; } var g = n.Gate; var z = w.HeightAt(g.X, g.Y); if (!View.Sees(new(g.X, g.Y, z + 0.6f), 3)) continue;
            // the gate stands open while anybody is near it
            var near = false; foreach (var q in w.PeopleNear(g.X, g.Y, 2.6f)) if (q.In < 0 && !q.Dead) near = true; if (!near) foreach (var a in w.AnimalsNear(g.X, g.Y, 2.4f)) if (!a.Dead && (a.Way != null || a.Drove >= 0)) near = true; var open = Mx.MoveToward(_gates.GetValueOrDefault(n.Id), near ? 1 : 0, _f.Dt * 1.8f); _gates[n.Id] = open; var along = n.Side is 0 or 2 ? 0 : MathF.PI / 2; var yaw = Mx.Smooth(0, 1, open) * 1.75f; var dir = new Vector2(MathF.Cos(along), MathF.Sin(along)); var turn = n.Side is 0 or 3 ? 1 : -1;
            foreach (var s in new[] { -1f, 1f }) { var h = g + dir * s * 1.95f; var hz = w.HeightAt(h.X, h.Y); _r.Put(_m.FencePost, Place(h.X, h.Y, hz, 0, new Vector3(1.25f, 1.25f, 1.15f)), 0xFFFFFFFF); var a = along + (s > 0 ? MathF.PI : 0) + s * yaw * turn; _r.Put(_m.FenceRail, Place(h.X, h.Y, hz, a, new Vector3(1.9f, 0.8f, 1)), 0xFFFFFFFF); _r.Put(_m.FenceRail, Place(h.X, h.Y, hz - 0.21f, a, new Vector3(1.9f, 0.8f, 1)), 0xFFFFFFFF); _r.Put(_m.FencePost, Place(h.X + MathF.Cos(a) * 1.84f, h.Y + MathF.Sin(a) * 1.84f, hz + 0.28f, a, new Vector3(0.6f, 0.6f, 0.72f)), 0xFFFFFFFF); }
        }
        foreach (var f in w.Fields) if (f.Sale > 0 && f.Farm >= 0 && Zoom < 60) { float x = f.X0 + f.NX, y = f.Y0 - 2.2f; var z = w.HeightAt(x, y); if (!View.Sees(new(x, y, z + 1), 3)) continue; _r.Put(_m.ForSale, Place(x, y, z), 0xFFFFFFFF); if (Zoom < 40) _r.Text(SaleText(), new(x, y, z), 1); }
    }
}
