using System.Numerics;

namespace HowdySim.Sim;

/// <summary>Taking back what one has begun: calling off a building, pulling one down, and selling one as it stands.</summary>
public sealed partial class World
{
    /// <summary>How much of the timber and the brick can be used once more.</summary>
    const float Salvage = 0.6f;
    static bool Sound(G g) => g is G.Plank or G.Log or G.Brick or G.CutStone or G.Stone or G.Iron or G.Nails or G.Glass;

    /// <summary>May the player decide what becomes of it? Their own places, and what the town they lead is paying for.</summary>
    public bool MayScrap(Building b) => !b.Razed && (b.Owner == You || b.Biz?.Owner == You || b.Project >= 0 && Projects[b.Project] is { Payer: -1, Why: not "down" } && T(b.Town) is {  } && T(b.Town).Founder == You);
    public bool Falling(Building b) => b.Project >= 0 && Projects[b.Project].Why == "down";
    Building AnyBarn(Building farm) => Buildings.Find(q => q.Kind == BKind.Barn && q.Farm == farm.Id && !q.Razed && !Falling(q));

    /// <summary>Why a building cannot be taken away just now, or null if it can.</summary>
    public string ScrapCheck(Building b)
    {
        if (!MayScrap(b)) return "That is not yours to pull down."; if (Falling(b)) return "It is coming down already."; if (Ablaze.Contains(b.Id)) return "It is on fire.";
        if (b.Kind == BKind.Hideout && b.Done && Outfit?.Hideout == b.Id && Hands().Count > 0) return "Your people sleep there."; if (b.Kind == BKind.Barn) foreach (var a in Animals) if (a is { Dead: false } && a.Barn == b.Id) return "There are animals inside.";
        if (b.Kind != BKind.Farm) return null; foreach (var f in Fields) if (f.Farm == b.Id) return "Its fields are worked from there. Give those up first."; foreach (var p in Pens) if (p.Farm == b.Id) return "Its pens are looked after from there. Pull those down first."; if (AnyBarn(b) != null) return "The barn belongs to it. That has to go first."; if (Animals.Exists(a => a is { Dead: false } && a.OwnerBiz == b.Id && a.Kind != Species.Horse)) return "There are still animals in the yard. Sell them first."; return null;
    }

    /// <summary>How much of a building stands, 0..1.</summary>
    float Standing(Building b) => b.Ruined ? b.Harm is { Heap: > 0 } ? 0.12f : 0 : b.Project >= 0 ? Projects[b.Project].Stand : 1 - 0.8f * (b.Harm?.F?.Wrecked ?? 0);
    public float ScrapLabor(Building b) => Math.Max(10, b.Spec.Labor * 60 * 0.2f * Standing(b));
    /// <summary>What hands would ask to take it down.</summary>
    public long ScrapCost(Building b) => Falling(b) ? (long)((Projects[b.Project].Labor - Projects[b.Project].LaborDone) * HandRate) + 5 : (long)(ScrapLabor(b) * HandRate) + 5;

    /// <summary>
    /// Stops a building that is going up, or begins to take down one that stands. The money put by comes back at once. What
    /// has been built has to be taken apart by somebody, and the better part of the material is saved.
    /// </summary>
    public string Scrap(Building b)
    {
        if (ScrapCheck(b) is { } no) return no; var name = b.Spec.Name.ToLowerInvariant(); var up = Standing(b); var was = b.Project >= 0 ? Projects[b.Project] : null; var town = was is { Payer: -1 }; var had = Player.Money; Shut(b, was); b.Harm = null; b.Blaze = null; b.Plan = null; b.Ruined = false;
        var back = Player.Money - had; var money = back > 0 ? $" {Goods.Money(back)} is yours again." : ""; if (up < 0.02f) { var where = Vanish(b); return $"The {name} is called off.{money}{where}"; }
        var p = new Project { Id = Projects.Count, Building = b.Id, Town = b.Town, Labor = Math.Max(10, b.Spec.Labor * 60 * 0.2f * up), From = up, Payer = town ? -1 : You, Player = !town, Started = Day, Why = "down" }; Projects.Add(p); b.Project = p.Id; b.MeshVersion++; if (town && T(b.Town) is { } t) { var c = Math.Min(t.Treasury, (long)(p.Labor * HandRate) + 5); t.Treasury -= c; p.Budget += c; }
        return was != null ? $"Work on the {name} has stopped.{money} What stands of it has to be taken down." : $"The {name} is to come down.{money}";
    }
    /// <summary>Changes one's mind before the first board is off.</summary>
    public string LeaveIt(Building b)
    {
        if (!Falling(b)) return null; var p = Projects[b.Project]; if (p.LaborDone > 0 || p.From < 0.999f) return "Too much of it is gone already."; p.Done = true; GiveBack(p); b.Project = -1; b.MeshVersion++; if (b.Biz is { Closed: true } z && z.Owner == You) { z.Closed = false; z.BadDays = 0; b.ForSale = false; foreach (var s in z.Slots) s.VacantDay = Day; } return $"The {b.Spec.Name.ToLowerInvariant()} stays.";
    }

    /// <summary>Everybody out, the till to its owner, and nothing more on its way there.</summary>
    void Shut(Building b, Project was)
    {
        foreach (var h in Hauls) if (h.From == b.Id && h.State is HaulState.Waiting or HaulState.Taken) CancelHaul(h); else if (h.To == b.Id && h.State is HaulState.Waiting or HaulState.Taken or HaulState.Carried) LoseHaul(h);
        if (b.Harm is { Mend: >= 0 } m) { var pr = Projects[m.Mend]; if (!pr.Done) { pr.Done = true; GiveBack(pr); } m.Mend = -1; } if (was != null) { was.Done = true; GiveBack(was); }
        if (b.Biz is { } z) { if (!z.Closed && b.Project < 0) CloseBiz(b, "was shut by its owner"); else { z.Closed = true; foreach (var s in z.Slots) { if (P(s.Worker) is { } w) { w.Job = -1; w.Plan.Clear(); } s.Worker = -1; } if (P(z.Owner) is { Alive: true } o) { o.Money += z.Till; z.Till = 0; } } }
        b.ForSale = false; b.Ask = 0; Player.Money += b.Tin + b.Loose; b.Tin = b.Loose = 0; foreach (var id in b.Folk) if (P(id) is { } q && q.Home == b.Id) q.Home = -1; b.Folk.Clear(); foreach (var s in _seats) if (P(s.Body).Home == b.Id) P(s.Body).Home = -1;
        foreach (var q in PeopleNear(b.Center.X, b.Center.Y, MathF.Max(b.W, b.D) + 2).ToList()) if (q.In == b.Id && q.Alive && !q.IsPlayer) { q.Plan.Clear(); Do(q, "getting out", Go(b.Front, true)); }
        foreach (var a in Animals) if (a != null && a.OwnerBiz == b.Id) { a.OwnerBiz = -1; if (b.Owner == You) a.Owner = You; } foreach (var v in Vehicles) if (v.Biz == b.Id) { v.Biz = -1; if (b.Owner == You) v.Owner = You; } if (Outfit is { } g && g.Hideout == b.Id) g.Hideout = -1;
    }

    /// <summary>What is saved is laid aside as the work goes on.</summary>
    void DownStep(Project p) { var b = B(p.Building); foreach (var q in b.Spec.Cost) { if (!Sound(q.Good)) continue; var i = (int)q.Good; var due = (int)(q.N * p.From * Salvage * (q.Good == G.Glass ? 0.5f : 1) * p.Progress + 0.001f) - p.Used[i]; if (due > 0) { Make(b.Stock, q.Good, due); p.Used[i] += due; } } }

    /// <summary>The last of it goes, and the ground is free again. What was in it goes to another place of the same owner close by, or lies stacked where it stood.</summary>
    string Vanish(Building b)
    {
        var mid = b.Center; var any = b.Stock.Any(n => n > 0); var to = Buildings.Find(q => q != b && q.Owner == b.Owner && Ours(b.Owner) && q.Done && Vector2.Distance(q.Center, mid) < 90); var where = !any ? "" : to != null ? $" What was left is at {NameOf(to)}." : " What was left lies stacked on the ground."; foreach (var q in People) if (q.In == b.Id) { q.In = -1; q.Level = 0; q.LastX = q.X; q.LastY = q.Y; q.Path = null; }
        for (var y = b.Y0; y < b.Y0 + b.WY; y++) for (var x = b.X0; x < b.X0 + b.WX; x++) if (InMap(x, y)) { var c = y * Row + x; Block[c] = (byte)(Block[c] & ~(int)Blk.Wall); Wear[c] = Math.Max(Wear[c], (byte)130); Touch(x, y); }
        for (var u = 0.5f; u < b.W; u++) for (var v = 0.5f; v < 2.5f; v++) { var q = b.ToWorld(u, -v); if (InMap((int)q.X, (int)q.Y) && Paving[(int)q.Y * Row + (int)q.X] == (byte)Pave.Board && BuildingAt(q.X, q.Y) == null) SetPave((int)q.X, (int)q.Y, Pave.None); }
        if (b.Yard != 0) foreach (var (x, v) in new[] { (5.5f, 2.5f), (5.5f, 3.5f), (5.5f, 4.5f), (8.5f, 4.5f), (4.5f, 8.5f), (7.5f, 8.5f) }) { var q = YardAt(b, x, v); Block[Idx(q.X, q.Y)] = (byte)(Block[Idx(q.X, q.Y)] & ~(int)Blk.Thing); }
        if (to != null) for (var i = 0; i < Goods.N; i++) Move(b.Stock, to.Stock, (G)i, b.Stock[i]); else { var k = 0; for (var i = 0; i < Goods.N; i++) while (b.Stock[i] > 0) { var n = Math.Min(b.Stock[i], Pile((G)i)); b.Stock[i] -= n; var at = mid + new Vector2((k % 4 - 1.5f) * 1.5f, (k / 4 % 5 - 1.5f) * 1.6f); Lay((G)i, n, at.X, at.Y).Dir = 0; k++; } }
        foreach (var c in Charges) if (c.B == b.Id) c.Loose = true; b.Project = -1; b.Biz = null; b.Razed = b.Ruined = true; b.Harm = null; b.Blaze = null; b.Hook = -1; b.Lit = b.Burns = false; b.Owner = b.Town = b.Farm = -1; b.X0 = b.Y0 = -9000; b.Plan = null; b.MeshVersion++; return where;
    }
    static int Pile(G g) => g is G.Plank or G.Brick or G.Log or G.CutStone or G.Stone ? 30 : 40;

    // ------------------------------------------------------------------ selling a place as it stands

    /// <summary>The land that would go with a building: the plot it stands on, if nothing else of the owner's stands there. With a farm goes everything that belongs to it.</summary>
    public List<Plot> LandOf(Building b) => Plots.Where(p => !p.Sold && (b.Kind == BKind.Farm ? p.Use == PlotUse.Farm && FarmOf(p) == b : p.Holds(b.Center.X, b.Center.Y) && OnPlot(p) == 1)).ToList();
    public string SaleCheck(Building b)
    {
        if (b.Razed || b.Owner != You) return "That is not yours."; if (!b.Done) return Falling(b) ? "It is coming down." : "Nobody buys half a house. Finish it, or call it off."; if (b.Kind == BKind.Hideout) return "The kind of people who would buy it do not pay."; if (b.Kind == BKind.Barn && B(b.Farm) is { Razed: false } && B(b.Farm).Owner == You) return "It goes with the farm."; return null;
    }
    /// <summary>What a place is worth to somebody who means to use it.</summary>
    public long WorthOf(Building b)
    {
        long House(Building q) { long c = 0; foreach (var x in q.Spec.Cost) c += PriceIn(Math.Max(0, q.Town), x.Good) * x.N; return Math.Min((long)((c + q.Spec.Labor * 60 * HandRate) * (0.45f + 0.45f * q.Condition)), PriceOf(q) * 9 / 10); }
        var v = House(b); foreach (var p in LandOf(b)) v += Math.Max(p.Paid, PlotPrice(p.X0, p.Y0, p.W, p.H) / 2) * 9 / 10; if (b.Kind != BKind.Farm) return v / 10 * 10;
        foreach (var q in Buildings) if (q.Kind == BKind.Barn && q.Farm == b.Id && q.Done) v += House(q); foreach (var f in Fields) if (f.Farm == b.Id) v += FieldPrice(f.NX, f.NY) / 2; foreach (var a in Animals) if (a is { Dead: false } && a.OwnerBiz == b.Id && a.Kind != Species.Horse) v += HeadPrice(a.Kind) * 7 / 10; return v / 10 * 10;
    }
    /// <summary>Puts a place up for sale at a price, or takes the board down again with nought.</summary>
    public string OfferUp(Building b, long ask) { if (ask <= 0) { b.Ask = 0; return "The board comes down again."; } if (SaleCheck(b) is { } no) return no; b.Ask = ask; b.AskDay = Day; return $"Word goes round that {NameOf(b)} can be had for {Goods.Money(ask)}."; }

    /// <summary>Once a day somebody may make up their mind: a neighbour who has the money, or now and then a buyer from the East.</summary>
    void Market()
    {
        foreach (var b in Buildings)
        {
            if (b.Ask <= 0) continue; using var served = As(b.Owner); if (SaleCheck(b) != null) { b.Ask = 0; continue; } var dear = b.Ask / (float)Math.Max(1, WorthOf(b)); if (!R.Chance(dear < 0.75f ? 0.8f : dear < 1.1f ? 0.45f : dear < 1.6f ? 0.12f : 0.02f)) continue; var home = b.Biz == null; Person who = null; var best = 0f;
            foreach (var p in People) { if (!p.Alive || p.IsPlayer || p.Gang >= 0 || !p.Adult(Day) || p.Town != b.Town || p.Money < b.Ask * 11 / 10 + 1000 || p.LikeOf(You) < -0.5f) continue; var s = home ? (p.Home < 0 ? 2 : B(p.Home)?.Owner == p.Id ? 0.2f : 1) + p.Money * 0.000001f : p.Ambition + (OwnsOpenBiz(p) ? 0 : 0.5f); if (s > best) { best = s; who = p; } }
            if (who == null && (home && Specs.Standing(b.Kind) < 5 || !R.Chance(0.4f))) { if ((Day - b.AskDay) % 4 == 3) Toast($"Nobody in {T(b.Town)?.Name} can pay {Goods.Money(b.Ask)} for {NameOf(b)} just now."); continue; } Convey(b, who);
        }
    }
    void Convey(Building b, Person who)
    { using var served = As(b.Owner);
        var c = b.Ask; var name = NameOf(b); var land = LandOf(b); var to = who?.Id ?? -2; b.Ask = 0; if (who != null) who.Money -= c; else Ledger.MoneyIn += c; Player.Money += c + b.Tin; b.Tin = 0; if (Player.Home == b.Id) Player.Home = -1; foreach (var p in land) p.Sold = true; b.Owner = who?.Id ?? -1; b.Folk.Remove(You);
        if (b.Biz is { } z) { Player.Money += z.Till; z.Till = 0; var put = who == null ? 6000 : Math.Min(who.Money / 3, 8000); if (who != null) who.Money -= put; else Ledger.MoneyIn += put; z.Till = put; z.Owner = to; z.Closed = false; z.BadDays = 0; if (who != null) b.Sign = z.Name = Namer.Biz(R, b.Kind, who, T(b.Town)); SetWants(b); if (Player.Job == b.Id) Quit(Player); } else if (who != null) MoveIn(who, b);
        if (b.Kind == BKind.Farm) foreach (var q in Buildings) if (q.Kind == BKind.Barn && q.Farm == b.Id && q.Owner == You) q.Owner = who?.Id ?? -1; b.MeshVersion++; Happen(Ev.Trade, $"{who?.Name ?? "A company from the East"} has bought {name} from {Player.Name} for {Goods.Money(c)}.", 0.45f, b.Center.X, b.Center.Y, who?.Id ?? -1, You, b.Id, b.Town, c); Toast($"{who?.Name ?? "A company from the East"} has bought {name}. {Goods.Money(c)} for you.");
    }

    // ------------------------------------------------------------------ a whole plot at once

    /// <summary>Has everything on a plot given up or taken down, as far as it goes. Says what stands in the way, or what is to happen.</summary>
    public string ClearPlot(Plot p)
    { if (p.Owner != You) return "That is not yours.";
        string no = null; var n = 0; foreach (var f in Fields) if (f.Farm >= 0 && B(f.Farm)?.Owner == You && p.Holds(f.X0 + f.NX, f.Y0 + f.NY)) { Clear(f); n++; } foreach (var q in Pens) if (q.Farm >= 0 && B(q.Farm)?.Owner == You && p.Holds(q.Center.X, q.Center.Y)) { var said = Clear(q); if (q.Farm >= 0) no ??= said + " Sell them first, then the pen can go."; else n++; }
        foreach (var last in new[] { false, true }) foreach (var b in Buildings) if (!b.Razed && b.Owner == You && b.Kind == BKind.Farm == last && p.Holds(b.Center.X, b.Center.Y) && !Falling(b)) { if (ScrapCheck(b) is { } why) no ??= why; else { Scrap(b); n++; } } return no ?? (n == 0 ? "There is nothing on it." : OnPlot(p) == 0 ? "The plot is empty." : "What stands on it is to come down.");
    }
}
