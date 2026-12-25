using System.Numerics;
using Brutal.ImGuiApi;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>Company and the outfit: orders given with Ctrl and a click while the clock stands still, and the page about one's own people.</summary>
public sealed partial class App
{
    bool _cue, _cueHeld; int _cueAt = -1; Vector2 _cueSpot, _cueScr; readonly HashSet<int> _cueFor = new();

    /// <summary>Who stands under the pointer, or -1.</summary>
    int Under(Vector2 m)
    {
        var v = Scene.View; var near = 20 * Ink.S; var id = -1; foreach (var (i, s) in Scene.Bodies)
        {
            if (i == 0 || W.P(i) is not { Alive: true } p || p.In >= 0 && p.In != W.Player.In) continue; var a = v.Project(new(s.X, s.Y, s.Z)); var b = Scene.HeadOf(p) is { } h ? v.Project(h) : a; var ab = b - a; var t = ab.LengthSquared() < 1 ? 0 : Math.Clamp(Vector2.Dot(m - a, ab) / ab.LengthSquared(), 0, 1); var d = Vector2.Distance(m, a + ab * t); if (d < near) { near = d; id = i; }
        }
        return id;
    }
    /// <summary>Opens the list of orders over somebody, or over a spot on the ground. The clock stops until one is chosen.</summary>
    void Beckon(int at, Vector2 spot, Vector2 scr)
    {
        _cue = true; _cueAt = at; _cueSpot = spot; _cueScr = scr; _cueFor.Clear(); foreach (var p in W.Company()) if (at < 0 || !W.WithMe(W.P(at)) || p.Id == at) _cueFor.Add(p.Id); _sound?.Page();
    }
    /// <summary>True while the mouse belongs to the orders and not to the gun.</summary>
    bool Beckoning()
    {
        var io = ImGui.GetIO(); if (_cueHeld) { if (!ImGui.IsMouseDown(ImGuiMouseButton.Left)) _cueHeld = false; return true; } if (_cue) { if (W.Company().Count == 0) _cue = false; return true; }
        if (!io.KeyCtrl || io.WantCaptureMouse || !ImGui.IsMouseClicked(ImGuiMouseButton.Left) || ImGui.IsMouseDown(ImGuiMouseButton.Right) || Page != Leaf.None || W.Conv != null || W.Company().Count == 0) return false;
        var m = new Vector2(io.MousePos.X, io.MousePos.Y); var q = Scene.View.Pick(m.X, m.Y, W.StandHeight(W.Player.X, W.Player.Y, W.Player.In, W.Player.Level)); Beckon(Under(m), new(q.X, q.Y), m); return _cueHeld = true;
    }

    void OrdersPage()
    {
        if (!_cue) return; var io = ImGui.GetIO(); var s = Ink.S; var at = W.P(_cueAt); if (at is { Alive: false }) at = null; var mine = at != null && W.WithMe(at); var crew = W.Company(); var some = crew.Where(p => _cueFor.Contains(p.Id)).ToList();
        var d = ImGui.GetBackgroundDrawList(); if (at != null && Scene.HeadOf(at) is { } top) { var b = Scene.View.Project(top); var a = Scene.View.Project(top - new Vector3(0, 0, 1.95f)); var h = MathF.Max(26 * s, a.Y - b.Y + 14 * s); var w = h * 0.36f; var c = (a + b) / 2; var col = Ink.C(mine ? Ink.Green : Ink.Red); for (var i = 0; i < 4; i++) { float x = i % 2 == 0 ? -1 : 1, y = i < 2 ? -1 : 1; var q = c + new Vector2(x * w, y * h / 2); d.AddLine(Ink.F(q.X, q.Y), Ink.F(q.X - x * 9 * s, q.Y), col, 2.6f * s); d.AddLine(Ink.F(q.X, q.Y), Ink.F(q.X, q.Y - y * 9 * s), col, 2.6f * s); } }
        else { var q = Scene.View.Project(new(_cueSpot, W.HeightAt(_cueSpot.X, _cueSpot.Y))); d.AddCircle(Ink.F(q.X, q.Y), 13 * s, Ink.C(Ink.Sheet), 24, 3 * s); d.AddCircleFilled(Ink.F(q.X, q.Y), 4 * s, Ink.C(Ink.Red), 12); }
        var rows = new List<(string t, Cue c, bool on, string why)>(); string No(Cue c) { string why = null; foreach (var p in some) { var x = W.Balks(p, c, at); if (x == null) return null; why = $"{p.First}: \"{x}\""; } return why ?? "Nobody is chosen."; }
        if (at != null && !mine) { rows.Add(($"Go for {at.First}", Cue.Attack, No(Cue.Attack) == null, No(Cue.Attack))); rows.Add(($"Rob {at.First}", Cue.Rob, No(Cue.Rob) == null, No(Cue.Rob))); } else if (!mine) rows.Add(("Go over there", Cue.Go, some.Count > 0, null));
        rows.Add(("Fight everybody who means us harm", Cue.AttackAll, No(Cue.AttackAll) == null, No(Cue.AttackAll))); foreach (var (t, c) in new[] { ("Guard me", Cue.Defend), ("Come to me", Cue.Come), ("Get away from me", Cue.Away), ("Wait where you are", Cue.Stay), ("Ride along as before", Cue.Follow) }) rows.Add((t, c, some.Count > 0, null));
        float ww = 430, wh = 176 + rows.Count * 28 + (crew.Count + 1) / 2 * 34; var px = (_cueScr.X + 46 * s) / MathF.Max(1, io.DisplaySize.X - ww * s); if (px > 1) px = (_cueScr.X - (ww + 46) * s) / MathF.Max(1, io.DisplaySize.X - ww * s); var py = Math.Clamp((_cueScr.Y - wh * s * 0.35f) / MathF.Max(1, io.DisplaySize.Y - wh * s), 0.02f, 0.98f);
        if (!Ink.Open("orders", ww, wh, at == null ? "Over there" : at.First, Math.Clamp(px, 0.01f, 0.99f), py, 30)) _cue = false; Ink.Centre(at == null ? "The clock is stopped while you think." : mine ? W.BidOf(at).What == Cue.Follow ? "rides with you" : at.Doing : W.Describe(at), Ink.Italic, 16, Ink.Faded); Ink.Gap(4);
        for (var i = 0; i < crew.Count; i++) { var p = crew[i]; var on = _cueFor.Contains(p.Id); if (Ink.Button(p.First, 178, true, on, p.Doing, 15)) { if (!_cueFor.Remove(p.Id)) _cueFor.Add(p.Id); } if (i % 2 == 0 && i + 1 < crew.Count) Ink.Beside(8); } Ink.Rule(3);
        for (var i = 0; i < rows.Count; i++) { var r = rows[i]; if (Ink.Row($"{i + 1}   {r.t}", "", r.on, false, r.on ? Ink.Black : Ink.Faded, r.why, 19) || r.on && ImGui.IsKeyPressed(ImGuiKey._1 + i, false)) { W.By.Order(some, r.c, at, _cueSpot); _cue = false; break; } }
        Ink.Close(); if (_cue && !_cueHeld && !io.WantCaptureMouse && ImGui.IsMouseClicked(ImGuiMouseButton.Left)) { _cue = false; _cueHeld = true; }
    }

    /// <summary>Who rides along and what they are about, in a corner of the picture.</summary>
    void Riding()
    {
        var l = W.Company(); if (l.Count == 0 || Page != Leaf.None) return; var d = ImGui.GetBackgroundDrawList(); var s = Ink.S; var y = ImGui.GetIO().DisplaySize.Y - 206 * s - 22 * s - 12 * s - l.Count * 23 * s; foreach (var p in l)
        {
            var b = W.BidOf(p); var t = p.Pose == Pose.Bound ? "tied up" : p.FoeUntil > W.Time ? "fighting" : b.What switch { Cue.Follow => "riding along", Cue.Come => "coming", Cue.Defend => "guarding you", Cue.Stay => "waiting", Cue.Away => "keeping away", Cue.Go => "gone ahead", Cue.Attack => "going for " + (W.P(b.At)?.First ?? "them"), Cue.Rob => "robbing " + (W.P(b.At)?.First ?? "them"), _ => "looking for a fight" };
            float x = 30 * s, h = 13 * s; d.AddRectFilled(Ink.F(x, y + 5 * s), Ink.F(x + 5 * s, y + 5 * s + h), Ink.C(Ink.Black, 0.55f)); d.AddRectFilled(Ink.F(x, y + 5 * s + h * (1 - p.Health / 100)), Ink.F(x + 5 * s, y + 5 * s + h), Ink.C(p.Health < 40 ? 0xD8402Cu : 0x9CC46Au)); Ink.Over(d, p.First, Ink.Bold, 16.5f, x + 13 * s, y, Ink.Sheet); Ink.Over(d, t, Ink.Italic, 16, x + 13 * s + Ink.Size(Ink.Bold, 16.5f, p.First + "  ").X, y, 0xD8C8A4); y += 23 * s;
        }
    }

    // ------------------------------------------------------------------ an outfit of one's own

    void OutfitTab()
    {
        var me = W.Player; if (W.Outfit is not { } g)
        {
            Ink.Say(me.Gang >= 0 ? $"You ride with {W.Gangs[me.Gang].Name}. While you do, there is no outfit of your own." : "You have no outfit.", Ink.Head, 24); Ink.Gap(6); Ink.Say("Get to know somebody well, then ask them to throw in with you for good. The first who says yes makes it an outfit. People without work say yes sooner, and so do those who never cared much for the law.", 18.5f); Ink.Gap(4); Ink.Say("With an outfit you can pick a place for a camp, out where nobody lives. Your people put it up, sleep there, hunt for the pot and practise their shooting.", 18.5f); return;
        }
        var l = W.Hands(); var c = W.Camp; Ink.Say(char.ToUpper(g.Name[0]) + g.Name[1..], Ink.Head, 28); Ink.Say(g.Story ?? "", Ink.Italic, 17, Ink.Faded); Ink.Rule();
        if (c == null) { Ink.Say("There is no camp yet. It wants empty country, well away from any town, house or signed road.", 18.5f); if (Ink.Button("Choose where the camp stands", 330, true, true)) { Placing(BKind.Hideout); } }
        else { if (Ink.Row("The camp", c.Project >= 0 ? $"{(int)(W.Projects[c.Project].Progress * 100)} parts in a hundred up" : $"{c.Folk.Count(i => W.P(i) is { Alive: true })} live there", true, tip: "Show me the way")) { _goal = c.Front; _goalName = "the camp"; Say("You turn toward the camp."); } if (c.Project >= 0) { foreach (var q in c.Spec.Cost) { var pr = W.Projects[c.Project]; Ink.Row(Goods.Name(q.Good), $"{pr.Used[(int)q.Good] + c.Stock[(int)q.Good]} of {q.N}"); } Ink.Say("They cut the logs themselves and pay for the rest out of the box, or out of your purse. You can bring things too.", Ink.Italic, 16, Ink.Faded); } else { var food = Goods.Food.Sum(k => c.Stock[(int)k]); var shot = Goods.Rounds.Sum(k => c.Stock[(int)k]); Ink.Row("Food put by", $"{food} meals"); Ink.Row("Cartridges put by", shot.ToString()); Ink.Row("Firewood", (c.Stock[(int)G.Log] + c.Stock[(int)G.Lumber]).ToString()); } }
        Ink.Gap(6); Ink.Label("The box"); Ink.Row("In it", Goods.Money(g.Loot), note: $"{Goods.Money(World.DayPay * l.Count)} a day goes out of it in shares"); foreach (var (t, n) in new[] { ("Put in $5", 500L), ("Put in $25", 2500L), ("Take out $5", -500L), ("Take out all", -g.Loot) }) { if (Ink.Button(t, 128, n > 0 ? me.Money >= n : g.Loot > 0, size: 15)) { W.By.Box(n); _sound?.Click(); } Ink.Beside(8); } ImGui.NewLine();
        Ink.Gap(6); Ink.Label($"Your people, {l.Count} of {World.OutfitMost}"); foreach (var p in l.OrderByDescending(p => W.WithMe(p)))
        {
            var near = Vector2.Distance(p.Pos, me.Pos) < 14; if (Ink.Row(p.Full, W.WithMe(p) ? "rides with you" : p.Doing ?? "", true, note: $"shoots {(p.Skill[(int)Trade.Outlaw] switch { > 0.7f => "very well", > 0.45f => "well", > 0.25f => "fairly", _ => "badly" })}{(p.DaysUnpaid > 0 ? ", unpaid" : "")}")) { _goal = p.Pos; _goalName = p.First; Say($"You set out to look for {p.First}."); }
            if (W.WithMe(p)) { if (Ink.Button("Send back to camp", 168, size: 14)) { W.By.PartWith(p); Say($"{p.First} turns back."); } } else if (Ink.Button("Ride with me", 168, near && W.Company().Count < World.CrewMost, tip: near ? null : "Go and ask them", size: 14)) { W.By.TakeAlong(p); Say($"{p.First} is riding with you."); } Ink.Beside(8); if (Ink.Button("Let go for good", 150, size: 14)) { W.By.LetGo(p); Say($"{p.First} is their own master again."); } Ink.Gap(4);
        }
    }
    void Placing(BKind k) { var s = Specs.Of(k); Scene.Placing = new Building { Id = -7, Project = -1, Kind = k, W = s.W, D = s.D, Facing = 2, Owner = W.You, Town = W.NearestTown(W.Player.X, W.Player.Y, out _).Id, Seed = 5 }; Page = Leaf.None; }
}
