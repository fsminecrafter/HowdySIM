using System.Numerics;
using HowdySim.Sim;

/// <summary>Whether everything that is left lying goes in the end, and whether the books still balance: decay [seed] [days=N].</summary>
static class DecayTest
{
    static int _bad; static void Say(bool ok, string s) { Console.WriteLine((ok ? "  ok   " : "  BAD  ") + s); if (!ok) _bad++; }
    static bool Books(World w) { var bad = 0; w.Settle(); var goods = w.TotalGoods(); for (var g = 0; g < Goods.N; g++) if (goods[g] != w.Ledger.Expected(g)) { bad++; Console.WriteLine($"         {Goods.Name((G)g)} {goods[g]} instead of {w.Ledger.Expected(g)}"); } var m = w.TotalMoney(); if (m != w.Ledger.ExpectedMoney) { bad++; Console.WriteLine($"         money {m} instead of {w.Ledger.ExpectedMoney}"); } return bad == 0; }
    static void Go(World w, int ticks) { for (var i = 0; i < ticks; i++) { w.Player.Food = w.Player.Rest = 1; w.Tick(); w.Fx.Clear(); } }

    public static int Run(string[] a)
    {
        var seed = 7; var days = 2; foreach (var x in a) if (x.StartsWith("days=")) days = int.Parse(x[5..]); else if (int.TryParse(x, out var n)) seed = n;
        var w = World.Create(seed, "Cole", "Harlan", false); w.Live = false; Go(w, 20); Say(Books(w), "the books balance to begin with");
        // far from any town, all sorts of things at once
        var at = Vector2.Zero; var r = new Rng(5); for (var i = 0; i < 4000; i++) { var q = new Vector2(r.F(60, World.S - 60), r.F(60, World.S - 60)); w.NearestTown(q.X, q.Y, out var d); if (d > 420 && w.Cost((int)q.Y * World.Row + (int)q.X, false) >= 0 && w.PlotAt(q.X, q.Y) == null) { at = q; break; } }
        var dead = w.People.First(p => p.Alive && !p.IsPlayer && p.Adult(w.Day) && p.Job < 0 && p.Gang < 0 && p.In < 0 || p.Alive && !p.IsPlayer && p.Adult(w.Day) && p.Gang < 0 && p.Money > 200); w.Die(dead, -1, "fell over"); dead.In = -1; dead.Level = 0; dead.X = dead.LastX = at.X; dead.Y = dead.LastY = at.Y; dead.Dir = 1; w.Make(dead.Inv, G.Bread, 2); w.Make(dead.Inv, G.Knife, 1); var purse = dead.Money;
        var cow = w.AddAnimal(Species.Cow, at.X + 6, at.Y, 60); cow.BornDay = w.Day - 60; w.KillAnimal(cow, -1); var deer = w.AddAnimal(Species.Deer, at.X - 6, at.Y, 60); deer.BornDay = w.Day - 60; w.KillAnimal(deer, -1); Say(cow.MeatLeft > 0 && cow.HideLeft > 0, $"a dead cow holds {cow.MeatLeft} meat and {cow.HideLeft} hides");
        var stock = new int[Goods.N]; var laid = new List<(G g, Drop d, float foul, float gone)>(); var k = 0; foreach (var g in new[] { G.Meat, G.Bread, G.Vegetables, G.Milk, G.Wheat, G.Clothes, G.Plank, G.Canned, G.Knife, G.Newspaper }) { w.Make(stock, g, 5); stock[(int)g] = 0; laid.Add((g, w.Lay(g, 5, at.X + k++ * 1.5f, at.Y + 8), -1, -1)); }
        var tough = w.Day; Say(Books(w), "and with everything laid out"); float grey = -1, bones = -1, dust = -1, cowBones = -1, cowGone = -1, meatOff = -1; var most = 0;
        for (var h = 1; h <= 24 * 60; h++)
        {
            w.Decay(); var t = h / 24f; if (grey < 0 && dead.Rot > 0.4f) grey = t; if (bones < 0 && dead.Rot > World.Bones) bones = t; if (dust < 0 && dead.Gone) dust = t; if (meatOff < 0 && cow.MeatLeft == 0) meatOff = t; if (cowBones < 0 && cow.Rot > World.Bones) cowBones = t; if (cowGone < 0 && w.Animals[cow.Id] != cow) cowGone = t;
            for (var i = 0; i < laid.Count; i++) { var l = laid[i]; if (l.foul < 0 && l.d.Foul > 0) l.foul = t; if (l.gone < 0 && l.d.Gone) l.gone = t; laid[i] = l; } most = Math.Max(most, w.Drops.Count(d => !d.Gone)); if (h is 24 * 5 or 24 * 13) Say(Books(w), $"the books balance after {h / 24} days");
        }
        Console.WriteLine($"       at {w.TempAt(at):0} degrees"); Say(grey > 0 && bones > grey && dust > bones, $"the body turns after {grey:0.0} days, is bones after {bones:0.0} and gone after {dust:0.0}"); Say(meatOff > 0 && cowBones > meatOff && cowGone > cowBones, $"the cow: meat spoilt after {meatOff:0.0} days, bones after {cowBones:0.0}, gone after {cowGone:0.0}");
        foreach (var l in laid) Say(l.gone > 0 && (!World.Perishes(l.g) || l.foul > 0 && l.foul < l.gone), $"{Goods.Name(l.g)}: {(l.foul > 0 ? $"rotten after {l.foul:0.0} days, " : "")}gone after {l.gone:0.0}");
        var left = w.Drops.Count(d => !d.Gone); Say(left == 0, $"{left} of up to {most} things still on the ground after 60 days"); if (left > 0) foreach (var d in w.Drops.Where(d => !d.Gone).Take(6)) Console.WriteLine($"         {d.N} {d.Good} {Goods.Money(d.Money)} in {w.B(d.In)?.Kind} age {d.Age:0.0} foul {d.Foul}"); Say(w.People.Count(p => p.Dead && !p.Gone && !p.Buried) == 0, "no body left above the ground"); Say(w.Animals.Count(x => x is { Dead: true }) == 0, "no carcass left"); Say(Books(w), "the books balance");
        // a purse in a busy street, and things on one's own floor and on somebody else's
        w = World.Create(seed, "Cole", "Harlan", false); w.Live = false; Go(w, 20); while (w.Hour is < 9 or > 10) Go(w, 100); var town = w.Towns.MaxBy(t => t.Pop); var purses = new List<Drop>(); w.Settle(); var o = w.People.Where(p => p.Alive && !p.IsPlayer && p.In < 0 && p.Town == town.Id && p.Money > 500).Take(6).ToList(); foreach (var p in o) { var d = w.Lay(G.Log, 0, p.X, p.Y); d.Money = 200; p.Money -= 200; purses.Add(d); }
        var home = w.Buildings.First(b => b.Done && !b.Ruined && b.Kind == BKind.House && b.Folk.Count > 0 && b.Owner != 0); w.Make(stock, G.Tools, 1); stock[(int)G.Tools] = 0; var inside = w.Lay(G.Tools, 1, home.Center.X, home.Center.Y, home.Id); var had = home.Stock[(int)G.Tools]; var h0 = w.Time; Go(w, days * 14400); Say(purses.Count > 0 && purses.Count(d => d.Gone) * 2 >= purses.Count, $"{purses.Count(d => d.Gone)} of {purses.Count} purses dropped in {town.Name} have been picked up after {(w.Time - h0) / 1440:0.0} days"); Say(inside.Gone && inside.N == 0, "tools left on a family's floor have been put away"); Say(Books(w), "the books balance");
        var ruin = w.Buildings.First(b => b.Done && b.Kind == BKind.Farm && b.Owner != 0 && Vector2.Distance(b.Center, w.Player.Pos) > 200); w.Raze(ruin); Say(ruin.Ruined && Books(w), "a farm is blown to pieces"); ruin.Harm.Day -= 50; if (ruin.Harm.Mend >= 0) w.Projects[ruin.Harm.Mend].Done = true; while (w.Hour is > 0.5f) Go(w, 100); w.Decay(); Say(ruin.Razed && Books(w), "and the ruin is gone after a season with nobody to pay for it");
        Console.WriteLine($"       after {days} days: {w.Drops.Count(d => !d.Gone)} things on the ground, {w.Animals.Count(x => x is { Dead: true })} carcasses, {w.People.Count(p => p.Dead && !p.Gone && !p.Buried)} bodies");
        Console.WriteLine(_bad == 0 ? "all well" : $"{_bad} wrong"); return _bad;
    }
}
