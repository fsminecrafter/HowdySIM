using System.Numerics;
using Brutal.ImGuiApi;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>Furnishing one's own house: the list of what can be made, and setting it down with the mouse.</summary>
public sealed partial class App
{
    int _fitMode; // 0 not at it, 1 setting down something new, 2 choosing a piece to move, 3 carrying one, 4 choosing a piece to take apart
    Craft _fitCraft = World.Crafts[3]; int _fitTurn, _fitItem = -1, _fitGroup; string _fitNo; Layout _fitWithout; Building FitHouse => W.B(W.Player.In) is { } b && W.MayFit(b) ? b : null;

    void StartFitting(int mode) { _fitMode = mode; _fitItem = -1; _fitNo = null; _fitWithout = null; Page = Leaf.None; }
    void StopFitting(bool back) { _fitMode = 0; _fitItem = -1; _fitWithout = null; Scene.Fitting = null; if (back && FitHouse is { } b) { Page = Leaf.Furnish; _pageId = b.Id; } }

    /// <summary>The point on the floor of the house under the mouse.</summary>
    Vector2 OnFloor(Building b, int level) { var io = ImGui.GetIO(); var q = Scene.View.Pick(io.MousePos.X, io.MousePos.Y, b.Z + Shell.Floor + level * World.LevelH); return b.ToLocal(q.X, q.Y); }

    void FittingHands(Person me)
    {
        var io = ImGui.GetIO(); if (FitHouse is not { } b || me.FoeUntil > W.Time || !me.Alive) { StopFitting(false); return; } if (W.Busy != null) { Scene.Fitting = null; return; }
        var q = OnFloor(b, me.Level); var click = !io.WantCaptureMouse && ImGui.IsMouseClicked(ImGuiMouseButton.Left); if (Hit(ImGuiKey.R)) _fitTurn = _fitTurn + (io.KeyShift ? 3 : 1) & 3; if (!io.WantCaptureMouse && ImGui.IsMouseClicked(ImGuiMouseButton.Right)) { if (_fitMode == 3) { StartFitting(2); return; } StopFitting(true); return; }
        if (_fitMode is 2 or 4)
        {
            var pl = W.PlanOf(b); _fitItem = -1; var best = 0.35f; for (var i = 0; i < pl.Items.Count; i++) { var f = pl.Items[i]; if (f.Level != me.Level || !W.Movable(b, i)) continue; float x = MathF.Max(0, MathF.Abs(q.X - f.U) - f.W / 2), y = MathF.Max(0, MathF.Abs(q.Y - f.V) - f.D / 2), d = MathF.Sqrt(x * x + y * y) + (f.Kind == Furn.Rug ? 0.3f : 0); if (d < best) { best = d; _fitItem = i; } }
            Scene.Fitting = _fitItem >= 0 ? (b, pl.Items[_fitItem]) : null; Scene.FitOk = _fitMode == 2; if (!click || _fitItem < 0) return;
            if (_fitMode == 4) { Try(W.By.TakeApart(b, _fitItem), () => _sound?.Click()); return; }
            var was = pl.Items[_fitItem]; _fitCraft = new Craft(was.Kind, World.PieceTitle(was.Kind), "", MathF.Abs(MathF.Cos(was.Rot)) > 0.5f && was.Kind is not (Furn.Wall or Furn.Frame) ? was.D : Math.Max(was.W, was.Kind is Furn.Wall or Furn.Frame ? was.D : 0), MathF.Abs(MathF.Cos(was.Rot)) > 0.5f && was.Kind is not (Furn.Wall or Furn.Frame) ? was.W : was.Kind is Furn.Wall or Furn.Frame ? Math.Min(was.W, was.D) : was.D, 0, []); _fitTurn = was.Kind is Furn.Wall or Furn.Frame ? was.W > was.D ? 0 : 1 : (int)MathF.Round((was.Rot + MathF.PI / 2) / (MathF.PI / 2)) & 3;
            var item = _fitItem; _fitWithout = W.Without(b, item); _fitItem = item; _fitMode = 3; _sound?.Click(); return;
        }
        var plan = _fitMode == 3 ? _fitWithout ?? W.PlanOf(b) : W.PlanOf(b); var at = plan.Snap(_fitCraft, _fitTurn, q.X, q.Y, me.Level); _fitNo = _fitMode == 1 && W.Wanting(b, _fitCraft, out _) is { } need ? $"You still need {need}." : plan.Try(at) ?? (Vector2.Distance(b.ToLocal(me.X, me.Y), new(at.U, at.V)) > 6.5f ? "Stand nearer to it." : null); Scene.Fitting = (b, at); Scene.FitOk = _fitNo == null; if (!click) return; if (_fitNo != null) { Say(_fitNo, 3); return; }
        if (_fitMode == 3) Try(W.By.Shift(b, _fitItem, at), () => { _sound?.Click(); if (_fitMode == 3) StartFitting(2); }); else Try(W.By.FitUp(b, _fitCraft, at), () => Scene.Fitting = null);
    }

    (string text, bool ok)? FitHint() => _fitMode switch
    {
        1 => _fitNo != null ? ($"{_fitCraft.Name}. {_fitNo} R to turn it, Esc for the list.", false) : ($"{_fitCraft.Name}. Click to set it down, R to turn it, Esc for the list.", true),
        2 => _fitItem >= 0 && FitHouse is { } b && _fitItem < W.PlanOf(b).Items.Count ? ($"Click to pick up the {World.PieceTitle(W.PlanOf(b).Items[_fitItem].Kind).ToLowerInvariant()}. Esc for the list.", true) : ("Point at the piece you want to move. Esc for the list.", true),
        3 => _fitNo != null ? ($"{_fitCraft.Name}. {_fitNo}", false) : ($"Click to put the {_fitCraft.Name.ToLowerInvariant()} here, R to turn it.", true),
        4 => _fitItem >= 0 && FitHouse is { } b && _fitItem < W.PlanOf(b).Items.Count ? ($"Click to take the {World.PieceTitle(W.PlanOf(b).Items[_fitItem].Kind).ToLowerInvariant()} apart. You keep about half of the material.", true) : ("Point at the piece you want to take apart. Esc for the list.", true),
        _ => null,
    };

    void FurnishPage()
    {
        var me = W.Player; if (FitHouse is not { } b) { Page = Leaf.None; return; } if (!Ink.Open("furnish", 980, 720, "Furnish the house")) Page = Leaf.None; Ink.Centre(b.Own is { Count: 0 } ? "Four walls and a bare floor. Make what you need out of planks, nails and cloth, or carry in pieces from the carpenter's." : "Made on the spot out of what you carry and what is put by in the house.", Ink.Italic, 17, Ink.Faded); Ink.Rule(1); Ink.Tabs(World.CraftGroups, ref _fitGroup); Ink.Gap(4); if (_fitCraft.Group != World.CraftGroups[_fitGroup]) _fitCraft = World.Crafts.First(c => c.Group == World.CraftGroups[_fitGroup]);
        Ink.Pane("pieces", 430, -64, () => { foreach (var c in World.Crafts) if (c.Group == World.CraftGroups[_fitGroup]) { var no = W.Wanting(b, c, out _); if (Ink.Row(c.Name, no == null ? "ready to make" : "", true, _fitCraft == c, no == null ? Ink.Black : Ink.Faded)) { _fitCraft = c; _sound?.Click(); } } }); Ink.Beside(38);
        Ink.Pane("piece", -1, -64, () =>
        {
            var c = _fitCraft; var no = W.Wanting(b, c, out var ready); int Have(G g) => me.Inv[(int)g] + b.Stock[(int)g]; Ink.Say(c.Name, Ink.Head, 27); Ink.Say(c.Kind is Furn.Picture or Furn.Antlers or Furn.Coats ? "Hangs on an outer wall." : $"{c.W * 100:0} by {c.D * 100:0} centimetres{(World.Holds(c.Kind) is > 0 and var kg ? $". Holds {kg:0} kilos" : "")}.", Ink.Italic, 17.5f, Ink.Faded); Ink.Gap(6); Ink.Label("It takes"); foreach (var q in c.Cost) Ink.Row($"{q.N}  {Goods.Name(q.Good).ToLowerInvariant()}", $"{Have(q.Good)} at hand", col: Have(q.Good) >= q.N ? Ink.Green : Ink.Black);
            if (c.Joiner) { Ink.Gap(3); Ink.Row("or one piece of furniture, ready made", $"{Have(G.Furniture)} at hand", col: Have(G.Furniture) > 0 ? Ink.Green : Ink.Black); } Ink.Gap(6); Ink.Row("Time", ready ? "a moment" : $"{c.Minutes:0} minutes"); Ink.Gap(12); if (Ink.Button("Choose where it goes", -1, no == null, true, size: 19)) StartFitting(1); if (no != null) { Ink.Gap(5); Ink.Say($"You still need {no}. Sawmills and carpenters sell planks and furniture; general stores have nails and cloth.", Ink.Italic, 16, Ink.Faded); }
        });
        Ink.Hair(3); var any = W.PlanOf(b).Items.Where((_, i) => W.Movable(b, i)).Any(); if (Ink.Button("Move a piece", 170, any, size: 16)) StartFitting(2); Ink.Beside(10); if (Ink.Button("Take one apart", 170, any, size: 16)) StartFitting(4); Ink.Beside(18); Ink.Say("You are free to walk about while you choose the place.", Ink.Italic, 16, Ink.Faded); Ink.Close();
    }
}
