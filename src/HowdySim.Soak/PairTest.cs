using System.Numerics;
using HowdySim.Sim;

/// <summary>Two players and the same neighbours: whose promise it is, who is remembered for what, and who is told. pair minds [seed]</summary>
static class PairTest
{
    static int _bad; static void Is(bool ok, string s) { Console.WriteLine($"  {(ok ? "ok  " : "BAD ")} {s}"); if (!ok) _bad++; }
    public static int Run(string[] a)
    {
        var w = World.Create(a.Length > 1 ? int.Parse(a[1]) : 7, "Cole", "Harlan", false); w.Settle(); var one = w.Seats[0]; var two = w.AddSeat("key-of-bess", "Bess", "Rowe", true); var pa = w.P(one.Body); var pb = w.P(two.Body);
        void Go(double hours, bool apart = true) { for (var i = 0; i < hours * 600; i++) { foreach (var p in new[] { pa, pb }) { p.Food = p.Rest = p.Warm = 1; p.Dry = 0; p.Health = 100; } w.Tick(); w.Fx.Clear(); } }
        Go(3); var q = w.People.First(p => p.Alive && !p.IsPlayer && p.Adult(w.Day) && p.Gang < 0 && p.Town >= 0 && p.Spouse >= 0 && w.P(p.Spouse) is { Alive: true } && p.Money > 500);
        Console.WriteLine($"minds: {q.Name}"); using (w.As(one)) { Is(w.Pledge(q, "bring", G.Bread, 2, 0, null, 3, "").Ok, "the host promises two loaves"); w.Recollect(q, Dent.Gift, "gave @ a hat", 0.4f); }
        using (w.As(two)) { Is(!w.VowsTo(q).Any(), "that is no promise of Bess's"); Is(w.Pledge(q, "bring", G.Bread, 4, 0, null, 2, "").Ok, "she can promise four of her own"); w.Recollect(q, Dent.Threat, "threatened @", -0.5f); }
        Is(w.MindOf(q, pa.Id).Any(m => m.Kind == Dent.Gift) && !w.MindOf(q, pa.Id).Any(m => m.Kind == Dent.Threat), "the host is remembered for the hat"); Is(w.MindOf(q, pb.Id).Any(m => m.Kind == Dent.Threat) && !w.MindOf(q, pb.Id).Any(m => m.Kind == Dent.Gift), "and Bess for the threat");
        using (w.As(two)) Is(!w.Remembered(q).Contains("a hat") && w.Remembered(q).Contains("4 bread"), "a narrator is told only of the one who is speaking");
        w.ImportGood(pa.Inv, G.Bread, 2); using (w.As(one)) Is(w.Ready(w.VowsTo(q).First()) && w.Fulfil(q, w.VowsTo(q).First()).Ok, "the host brings the loaves"); using (w.As(two)) Is(w.VowsTo(q).Count() == 1, "Bess still owes hers"); one.Toasts.Clear(); two.Toasts.Clear(); q.With(pb.Id).Trust = q.With(pa.Id).Trust = 0.5f;
        var trust = q.With(pb.Id).Trust; var fond = q.With(pa.Id).Trust; Go(24 * 3.5); Is(w.Vows.Exists(v => v.By == pb.Id && v.State == "broken") && w.Vows.Exists(v => v.By == pa.Id && v.State == "kept"), "hers is broken when the day has passed, his is kept"); Is(q.With(pb.Id).Trust < trust && q.With(pa.Id).Trust >= fond - 0.05f, $"and trust goes with it ({trust:0.00} to {q.With(pb.Id).Trust:0.00}, {fond:0.00} to {q.With(pa.Id).Trust:0.00})");
        Is(two.Me.Journal.Any(x => x.Contains("broke my word")) && !one.Me.Journal.Any(x => x.Contains("broke my word")), "it stands in her journal and not in his"); var m = w.P(q.Spouse); Is(w.MindOf(m, pb.Id).Any(x => x.From == q.Id) && w.MindOf(m, pa.Id).Any(x => x.From == q.Id), $"{m.First} has heard of both");
        Is(DetTest.Books(w) == 0, "money and goods add up"); Console.WriteLine(_bad == 0 ? "pair: all well" : $"pair: {_bad} BAD"); return _bad;
    }
}
