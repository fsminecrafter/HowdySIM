using System.Numerics;
using Brutal.ImGuiApi;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>The founder's side of the mayor's office: who sits in it, who could, what they have done, and what they cost.</summary>
public sealed partial class App
{
    bool _hiring; List<Person> _seekers; int _soughtDay = -1, _soughtFor = -1;

    static string Share => $"A quarter of the day's profit, and never less than {Goods.Money(World.LeastFee)}";
    /// <summary>Who runs the town, with a button to change that. Opens the list of those who would take the office.</summary>
    void OfficeRow(Town t, bool desk)
    {
        var m = W.Keeper(t); Ink.Row("Mayor", m?.Name ?? "You", size: 20, note: m == null || t.FeeLast <= 0 ? null : $"yesterday {Goods.Money(t.FeeLast)}", tip: m == null ? "You decide everything yourself" : World.MayorWay(m));
        if (Ink.Button(_hiring ? "Back to the plan" : m == null ? "Hire a mayor" : "Hire another", 168, desk, !_hiring && m == null, !_hiring && m == null ? "Somebody who runs the town for you. " + Share : null, 15.5f)) { _hiring = !_hiring; _soughtDay = -1; } if (m != null) { Ink.Beside(6); if (Ink.Button($"Let {(m.Female ? "her" : "him")} go", 130, desk, tip: "You decide alone again", size: 15.5f)) { W.By.Discharge(t); _hiring = false; Remark($"{m.Name} hands you the keys."); } }
    }
    void HiringLeaf(Town t, bool desk)
    {
        Ink.Label("Who would take the office"); Ink.Say("A mayor divides up the land, lays streets, orders the hall, police, a railroad and electric light when the chest allows, and sees to the taxes. You can still give orders yourself.", Ink.Body, 17); Ink.Gap(2); Ink.Say($"{Share}, out of the town chest. After three days without pay the mayor leaves.", Ink.Italic, 16.5f, Ink.Red); Ink.Gap(7);
        if (_soughtDay != W.Day || _soughtFor != t.Id) { _seekers = W.Candidates(t); _soughtDay = W.Day; _soughtFor = t.Id; } if (_seekers.Count == 0) Ink.Say("Nobody within a day's ride wants the office.", Ink.Italic, 17, Ink.Faded);
        foreach (var p in _seekers) { if (!p.Alive) continue; Ink.Rule(); Ink.Say(p.Name, Ink.Head, 21); var job = p.Job >= 0 && W.B(p.Job)?.Biz?.Slots.Find(q => q.Worker == p.Id) is { } sl ? Specs.TradeName(sl.Trade).ToLowerInvariant() : "without steady work"; Ink.Say($"{p.Age(W.Day)} years old, {job}, from {W.T(p.Town)?.Name}", Ink.Italic, 16, Ink.Faded); Ink.Say(World.MayorWay(p), Ink.Body, 17); Ink.Gap(1); if (Ink.Button($"Hire {p.Name}", 0, desk && t.Treasury >= World.LeastFee, true, size: 15.5f)) { var done = false; W.By.Appoint(t, p).Then(no => { Remark(no ?? $"{p.Name} is mayor of {t.Name}."); if (no == null) { _hiring = false; done = true; } }); if (done) break; } Ink.Gap(5); }
        if (t.Treasury < World.LeastFee) Ink.Say("Put some money into the chest first.", Ink.Italic, 16, Ink.Red);
    }
    /// <summary>What came in and went out yesterday, and what the mayor took of it.</summary>
    void BooksLeaf(Town t)
    {
        Ink.Label("Yesterday"); Ink.Row("Taxes and fees taken in", Goods.Money(t.TookLast), size: 17); Ink.Row("Wages and supplies", Goods.Money(t.RanLast), size: 17); var made = t.TookLast - t.RanLast; Ink.Row(made < 0 ? "Loss" : "Profit", Goods.Money(Math.Abs(made)), size: 17, col: made < 0 ? Ink.Red : Ink.Green); if (W.Keeper(t) is { } m) Ink.Row($"Share of {m.Name}", Goods.Money(t.FeeLast), size: 17, tip: Share); Ink.Say("What is spent on building is not counted here.", Ink.Italic, 15.5f, Ink.Faded); Ink.Gap(8);
    }
    void ActsLeaf(Town t)
    {
        if (t.Acts is not { Count: > 0 } l) return; Ink.Label("What the mayor has done"); for (var i = l.Count - 1; i >= Math.Max(0, l.Count - 7); i--) { var at = l[i].IndexOf('|'); if (at < 0 || !int.TryParse(l[i][..at], out var day)) continue; var ago = W.Day - day; Ink.Say($"{(ago <= 0 ? "Today" : ago == 1 ? "Yesterday" : $"{ago} days ago")}: {l[i][(at + 1)..]}", Ink.Body, 16.5f); } Ink.Gap(8);
    }
}
