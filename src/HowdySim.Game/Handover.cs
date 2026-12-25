using System.Numerics;
using Brutal.ImGuiApi;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>Two players at the same spot: what one holds out, what they would like for it, and what the other has offered.</summary>
public sealed partial class App
{
    int _swap = -1; long _swapGive, _swapWant; readonly Dictionary<G, int> _swapGives = new(), _swapWants = new(); List<Bargain> _bargains = []; float _bargainsAt = -9; bool _swapAsk;

    /// <summary>Turning to another player opens this page instead of a talk. False for everybody else.</summary>
    bool Barter(int id) { if (W.P(id) is not { IsPlayer: true } q || q == W.Player) return false; if (_swap != id) { _swapGive = _swapWant = 0; _swapGives.Clear(); _swapWants.Clear(); _bargains = []; } _swap = id; _swapAsk = false; _bargainsAt = -9; Page = Leaf.None; _sound?.Page(); return true; }

    void SwapPage()
    {
        if (_swap < 0) return; var me = W.Player; if (W.P(_swap) is not { Alive: true, IsPlayer: true, Out: false } q || q.In != me.In || System.Numerics.Vector2.Distance(q.Pos, me.Pos) > World.ArmsReach || Page != Leaf.None) { _swap = -1; return; }
        if (Ink.T - _bargainsAt > 0.7f) { _bargainsAt = Ink.T; W.By.Bargains().Then(l => _bargains = l ?? []); }
        if (!Ink.Open("swap", 860, 640, q.Name)) _swap = -1; Ink.Centre("Whatever you agree on changes hands at once, or not at all.", Ink.Italic, 17, Ink.Faded); Ink.Rule(2);
        foreach (var b in _bargains)
        {
            if (b.From != q.Id && b.To != q.Id) continue; var mine = b.From == me.Id; var (a, c) = (World.Heap(b.Give, b.Gives), World.Heap(b.Want, b.Wants)); Ink.Say(mine ? c == "nothing" ? $"You hold out {a}." : $"You have offered {a} for {c}." : c == "nothing" ? $"{q.First} holds out {a} to you." : $"{q.First} offers {a} for {c}.", Ink.Bold, 19); ImGui.PushID(b.No);
            if (mine) { if (Ink.Button("Take it back", 130, size: 15)) { W.By.Decline(b.No); _bargainsAt = -9; } } else { if (Ink.Button(c == "nothing" ? "Take it" : "Shake on it", 130, main: true, size: 15)) { Try(W.By.Accept(b.No), () => { _sound?.Coin(); Say("Done."); }); _bargainsAt = -9; } Ink.Beside(8); if (Ink.Button("No, thank you", 130, size: 15)) { W.By.Decline(b.No); _bargainsAt = -9; } } ImGui.PopID(); Ink.Gap(5);
        }
        void Coins(ref long v, long most) { Ink.Say(Goods.Money(v), Ink.Head, 24); foreach (var (t, c) in new[] { ("$10 less", -1000L), ("$1 less", -100L), ("$1 more", 100L), ("$10 more", 1000L) }) { if (Ink.Button(t, 86, size: 14)) v = Math.Clamp(v + c, 0, most); Ink.Beside(5); } ImGui.NewLine(); }
        void Lot(Dictionary<G, int> l, G g, int most, string note) { var n = l.GetValueOrDefault(g); var by = ImGui.GetIO().KeyShift ? 10 : 1; ImGui.PushID((int)g); if (Ink.Button("−", 30, n > 0, size: 14)) n = Math.Max(0, n - by); Ink.Beside(4); if (Ink.Button("+", 30, n < most, size: 14)) n = Math.Min(most, n + by); ImGui.PopID(); Ink.Beside(10); Ink.Say(n > 0 ? $"{n} {Goods.Name(g).ToLowerInvariant()}{note}" : Goods.Name(g) + note, n > 0 ? Ink.Bold : Ink.Body, 17, n > 0 ? Ink.Black : Ink.Faded); if (n > 0) l[g] = n; else l.Remove(g); }
        if (Ink.Button("What you hold out", 200, true, !_swapAsk, size: 16)) _swapAsk = false; Ink.Beside(8); if (Ink.Button("What you would like for it", 240, true, _swapAsk, size: 16)) _swapAsk = true; ImGui.NewLine(); Ink.Gap(3); _swapGive = Math.Min(_swapGive, Math.Max(0, me.Money));
        Ink.Pane(_swapAsk ? "wants" : "gives", -1, -104, () =>
        {
            if (_swapAsk) { Coins(ref _swapWant, 100_000_000); Ink.Gap(3); for (var i = 0; i < Goods.N; i++) Lot(_swapWants, (G)i, 9999, ""); return; }
            Coins(ref _swapGive, Math.Max(0, me.Money)); Ink.Gap(3); var any = false; for (var i = 0; i < Goods.N; i++) { var g = (G)i; if (_swapGives.TryGetValue(g, out var n) && n > me.Inv[i]) { if (me.Inv[i] > 0) _swapGives[g] = me.Inv[i]; else _swapGives.Remove(g); } if (me.Inv[i] <= 0) continue; any = true; Lot(_swapGives, g, me.Inv[i], $", of {me.Inv[i]}"); } if (!any) Ink.Say("Your pockets are empty.", Ink.Italic, 17, Ink.Faded);
        });
        var gives = _swapGives.Select(z => (z.Key, z.Value)).ToList(); var wants = _swapWants.Select(z => (z.Key, z.Value)).ToList(); var none = _swapGive + _swapWant == 0 && gives.Count + wants.Count == 0; Ink.Hair(3); Ink.Say(none ? "Shift counts in tens." : $"You give {World.Heap(_swapGive, gives)}, and get {World.Heap(_swapWant, wants)}.", Ink.Italic, 17, Ink.Faded);
        if (Ink.Button(wants.Count == 0 && _swapWant == 0 ? "Hold it out" : "Make the offer", 200, !none, true, size: 18)) { Try(W.By.Propose(q, _swapGive, gives, _swapWant, wants), () => { _swapGive = _swapWant = 0; _swapGives.Clear(); _swapWants.Clear(); Say($"{q.First} is thinking it over."); }); _bargainsAt = -9; } Ink.Close();
    }
}
