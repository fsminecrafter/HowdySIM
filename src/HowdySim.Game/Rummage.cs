using Brutal.ImGuiApi;
using HowdySim.Sim;

namespace HowdySim.Game;

public sealed partial class App
{
    bool _rummaged;

    /// <summary>A drawer pulled open: what is in it, and a button to help yourself. In your own house things can go back in as well.</summary>
    void RummagePage()
    {
        var me = W.Player; if (W.Rummaging is not { } o || me.In != o.B || me.FoeUntil > W.Time) { if (W.Rummaging != null) W.By.CloseUp(); Page = Leaf.None; return; } var b = W.B(o.B); var mine = W.MyPlace(b); var f = W.PlanOf(b).Items[o.Item]; var name = World.FurnName(f.Kind); var (goods, cash) = W.Inside(b, o.Item);
        if (!Ink.Open("rummage", mine ? 900 : 560, mine ? 620 : 520, mine ? "Put by" : f.Kind == Furn.Bed ? "Under the mattress" : $"In the {name}")) { Page = Leaf.None; W.By.CloseUp(); } Ink.Centre(mine ? $"What is kept in {W.NameOf(b)}" : goods.Count == 0 && cash <= 0 ? "Nothing but dust and an odd button." : $"{char.ToUpperInvariant(W.NameOf(b)[0])}{W.NameOf(b)[1..]}", Ink.Italic, 17.5f, Ink.Faded); Ink.Rule(1);
        void Line(string left, string note, string worth, Action one, Action all, string verb) { var s = Ink.S; var p = ImGui.GetCursorScreenPos(); var w = Ink.Width; var d = ImGui.GetWindowDrawList(); d.AddText(Ink.Body, 19 * s, Ink.F(p.X, p.Y + 5 * s), Ink.C(Ink.Black), left); if (note != null) d.AddText(Ink.Italic, 15.5f * s, Ink.F(p.X + Ink.Size(Ink.Body, 19, left).X + 10 * s, p.Y + 8 * s), Ink.C(Ink.Faded), note); var bw = all != null ? 150 : 78; var z = Ink.Size(Ink.Body, 16.5f, worth).X; d.AddText(Ink.Body, 16.5f * s, Ink.F(p.X + w - (bw + 14) * s - z, p.Y + 7 * s), Ink.C(Ink.Faded), worth); ImGui.SetCursorScreenPos(Ink.F(p.X + w - bw * s, p.Y)); if (Ink.Button(verb, 78, size: 15)) one(); if (all != null) { Ink.Beside(4); if (Ink.Button("All", 66, size: 15)) all(); } ImGui.SetCursorScreenPos(Ink.F(p.X, p.Y + 35 * s)); ImGui.Dummy(Ink.F(1, 0)); }
        void Take(G g, int n) { W.By.TakeOut(g, n).Then(k => { if (k > 0) { _sound?.Click(); if (!mine && Goods.Of(g).Price * k > 400) _sound?.Coin(); } }); }
        Ink.Pane("inside", mine ? 400 : -1, -58, () =>
        {
            if (mine) Ink.Label("In the house"); if (cash > 0) Line(b.Biz != null && f.Kind is Furn.Counter or Furn.Bar ? "Money in the drawer" : "Money in a tin", null, Goods.Money(cash), () => { W.By.TakeCash(); _sound?.Coin(); }, null, "Take");
            foreach (var (g, n) in goods) Line(Goods.Name(g), n > 1 ? $"{n}" : null, Goods.Money((long)Goods.Of(g).Price * n), () => Take(g, 1), n > 1 ? () => Take(g, n) : null, "Take"); if (mine && goods.Count == 0 && cash <= 0) Ink.Say("Nothing yet.", Ink.Italic, 18, Ink.Faded);
        });
        if (mine) { Ink.Beside(34); Ink.Pane("yours", -1, -58, () => { Ink.Label("On you"); if (me.Money >= 100) Line("Money", null, Goods.Money(me.Money), () => { W.By.SaveUp(Math.Min(1000, me.Money)); _sound?.Coin(); }, () => { W.By.SaveUp(me.Money); _sound?.Coin(); }, me.Money >= 1000 ? "$10" : "Put by"); for (var i = 0; i < Goods.N; i++) if (me.Inv[i] > 0) { var g = (G)i; Line(Goods.Name(g), me.Inv[i] > 1 ? $"{me.Inv[i]}" : null, "", () => { W.By.PutAway_(g, 1); _sound?.Click(); }, me.Inv[i] > 1 ? () => { W.By.PutAway_(g, me.Inv[(int)g]); _sound?.Click(); } : null, "Put by"); } }); }
        Ink.Hair(3); if (!mine && (goods.Count > 0 || cash > 0)) { if (Ink.Button("Take the lot", 0, main: true, size: 17)) { if (cash > 0) W.By.TakeCash(); foreach (var (g, n) in goods) W.By.TakeOut(g, n); _sound?.Coin(); W.By.CloseUp(); Page = Leaf.None; } Ink.Beside(14); Ink.Say($"You carry {me.Carrying} kilos.", Ink.Italic, 16, Ink.Faded); } else Ink.Say(mine ? "Money in the tin is safe from pickpockets, not from burglars." : "Somebody may have been here before you.", Ink.Italic, 16, Ink.Faded); Ink.Close();
    }
}
