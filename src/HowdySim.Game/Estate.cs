using HowdySim.Sim;
using Brutal.ImGuiApi;

namespace HowdySim.Game;

/// <summary>What is to become of a building one owns: call it off, pull it down, or sell it as it stands.</summary>
public sealed partial class App
{
    int _sure = -1; long _price; int _priceFor = -1;

    /// <summary>A button that wants to be pressed twice before it does anything that cannot be undone.</summary>
    bool Twice(int key, string once, string again, float w, bool on = true, string tip = null)
    {
        if (_sure != key) { if (Ink.Button(once, w, on, tip: tip)) _sure = key; return false; }
        var yes = Ink.Button(again, w + 60, on, true); Ink.Beside(10); if (Ink.Button("No", 80) || yes) _sure = -1; return yes;
    }

    /// <summary>One line of a list of buildings, that opens the page about it.</summary>
    void OwnRow(Building b) { if (Ink.Row(Upper(W.NameOf(b)), StateOf(b), true)) { _sure = -1; Turnpage(Leaf.Estate, b.Id); } }
    string StateOf(Building b) => W.Falling(b) ? $"coming down, {(int)(W.Projects[b.Project].Progress * 100)} in a hundred" : b.Project >= 0 ? $"{(int)(W.Projects[b.Project].Progress * 100)} in a hundred built" : b.Ruined ? "in ruins" : b.Ask > 0 ? $"for sale, {Goods.Money(b.Ask)}" : W.T(b.Town)?.Name ?? "finished";

    void EstatePage()
    {
        var b = W.B(_pageId); if (b == null || b.Razed || !W.MayScrap(b)) { Page = Leaf.None; return; } if (!Ink.Open("estate", 660, 640, Upper(W.NameOf(b)))) Page = Leaf.None; var me = W.Player; Ink.Centre($"{b.Spec.Name}, {StateOf(b)}", Ink.Italic, 18, Ink.Faded); if (Ink.Button("Show me the way", 180, size: 15)) { _goal = b.Front; _goalName = W.NameOf(b); Page = Leaf.None; } Ink.Rule();
        if (W.Falling(b)) DownLeaf(b); else
        {
            if (b.Project >= 0) { Ink.Meter("Built", W.Projects[b.Project].Progress, Ink.Green, 420); Ink.Row("Set aside for materials and builders", Goods.Money(W.Projects[b.Project].Budget)); if (Ink.Button("The plans", 160)) Turnpage(Leaf.Plans, b.Project); Ink.Gap(10); } else if (b.Owner == W.You) SaleLeaf(b);
            Ink.Label(b.Project >= 0 ? "Give up building it" : b.Ruined ? "Clear it away" : "Pull it down"); var no = W.ScrapCheck(b); Ink.Say(b.Project >= 0 ? "The money set aside is yours again, and so is what has been delivered. What is up already has to be taken down again, by you or by hired hands." : "Board by board, by you or by hired hands. The better part of the timber, brick and iron can be used once more.", Ink.Body, 17.5f); if (b.Folk.Count(id => id != W.You) is > 0 and var n) Ink.Say(n == 1 ? "Somebody lives there and will have to go." : $"{n} people live there and will have to go.", Ink.Italic, 17, Ink.Red); Ink.Gap(4); if (no != null) Ink.Say(no, Ink.Italic, 17, Ink.Red);
            if (Twice(b.Id, b.Project >= 0 ? "Stop building" : b.Ruined ? "Clear it away" : "Pull it down", b.Project >= 0 ? "Yes, stop building" : "Yes, pull it down", 200, no == null)) Say(W.By.Scrap(b), 6);
        }
        Ink.Close();
    }

    /// <summary>The state of a building that is being taken down, and who is to do it.</summary>
    void DownLeaf(Building b)
    {
        var p = W.Projects[b.Project]; Ink.Meter("Down", p.Progress, Ink.Red, 420); Ink.Label("Saved so far"); var any = false; for (var i = 0; i < Goods.N; i++) if (b.Stock[i] > 0) { any = true; Ink.Row(Goods.Name((G)i), b.Stock[i].ToString()); } if (!any) Ink.Say("Nothing yet.", Ink.Italic, 17, Ink.Faded); Ink.Gap(6); Ink.Rule(); Ink.Row("Set aside for hired hands", Goods.Money(p.Budget));
        Ink.Say("Go up to it and take it down yourself, or pay for hands to do it. When it is gone, whatever was saved goes to another place of yours close by, or is stacked on the ground.", Ink.Italic, 16.5f, Ink.Faded); Ink.Gap(6); var c = Math.Max(0, W.ScrapCost(b) - p.Budget); if (Ink.Button(c <= 0 ? "The hands are paid for" : $"Pay hands, {Goods.Money(c)}", 260, c > 0 && W.Player.Money >= c, true)) { W.By.HireBuilders(p, c); Say("Hands will come and take it down."); }
        if (p.LaborDone <= 0 && p.From > 0.999f) { Ink.Beside(10); if (Ink.Button("Leave it standing", 200)) Say(W.By.LeaveIt(b)); }
    }

    /// <summary>Selling a place as it stands, with the land and all that belongs to it.</summary>
    void SaleLeaf(Building b)
    {
        Ink.Label("Sell it as it stands"); if (W.SaleCheck(b) is { } no) { Ink.Say(no, Ink.Italic, 17.5f, Ink.Faded); Ink.Gap(10); return; }
        if (b.Ask > 0) { Ink.Row("You ask", Goods.Money(b.Ask)); Ink.Say("Somebody will come forward when they have the money and think it worth the price.", Ink.Italic, 17, Ink.Faded); if (Ink.Button("Take it off the market", 240)) Say(W.By.OfferUp(b, 0)); Ink.Gap(10); return; }
        var worth = W.WorthOf(b); if (_priceFor != b.Id) { _priceFor = b.Id; _price = worth; } var land = W.LandOf(b).Count; Ink.Row("Worth about", Goods.Money(worth), note: b.Kind == BKind.Farm ? "with the land, the barn, the fields and the animals" : land > 0 ? "with the land" : null); Ink.Row("You would ask", Goods.Money(_price)); foreach (var (s, k) in new[] { ("A lot less", -20), ("Less", -5), ("More", 5), ("A lot more", 20) }) { if (Ink.Button(s, 118, size: 15)) _price = Math.Max(100, _price + worth * k / 100); Ink.Beside(6); } ImGui.NewLine(); Ink.Gap(4); if (Ink.Button("Put it up for sale", 240, true, true)) Say(W.By.OfferUp(b, _price)); Ink.Gap(12);
    }
}
