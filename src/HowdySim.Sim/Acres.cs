using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

public enum PlotUse : byte { Open, Farm, Home, Trade }

/// <summary>A piece of land the player has bought and staked out. What may stand on it depends on what it is set aside for.</summary>
public sealed class Plot
{
    public int Id, Town = -1, X0, Y0, W, H, Bought; public long Paid; public PlotUse Use; [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Owner; public bool Sold, Deed; // a deed came with a place that was bought whole, and fits what stands on it
    [JsonIgnore] public Vector2 Center => new(X0 + W / 2f, Y0 + H / 2f);
    public bool Holds(float x, float y, float pad = 0) => !Sold && x >= X0 - pad && y >= Y0 - pad && x < X0 + W + pad && y < Y0 + H + pad;
    public bool Covers(int x, int y, int w, int h) => !Sold && x >= X0 && y >= Y0 && x + w <= X0 + W && y + h <= Y0 + H;
    public bool Meets(int x, int y, int w, int h) => !Sold && x < X0 + W && X0 < x + w && y < Y0 + H && Y0 < y + h;
}

/// <summary>Fenced ground for animals, with one gate. Side is the side the gate is on: 0 north, 1 east, 2 south, 3 west.</summary>
public sealed class Paddock
{
    public int Id, Farm, X0, Y0, W, H, Side, Fence, Bought, Fed = -9; // Fence counts the posts set so far, -1 when it is finished
    [JsonIgnore] public List<Vector2> Lane; [JsonIgnore] public int LaneTo = -1, LaneDay = -1; // the way from the gate to the barn door
    [JsonIgnore] public Vector2 Center => new(X0 + W / 2f, Y0 + H / 2f);
    [JsonIgnore] public bool Done => Fence < 0;
    [JsonIgnore] public int Round => (W + H) * 2 + 4;
    /// <summary>How many head it will hold, where a cow counts two, a sheep or a pig one and a hen a quarter.</summary>
    [JsonIgnore] public int Space => (int)(W * H / 12f);
    public (int x, int y, bool gate) Post(int i)
    {
        int w = W + 2, h = H + 2; bool Gx(int x) => Math.Abs(x - (X0 + W / 2)) < 2; bool Gy(int y) => Math.Abs(y - (Y0 + H / 2)) < 2;
        if (i < w) return (X0 - 1 + i, Y0 - 1, Side == 0 && Gx(X0 - 1 + i)); i -= w; if (i < h - 1) return (X0 + W, Y0 + i, Side == 1 && Gy(Y0 + i)); i -= h - 1;
        if (i < w - 1) return (X0 + W - 1 - i, Y0 + H, Side == 2 && Gx(X0 + W - 1 - i)); i -= w - 1; return (X0 - 1, Y0 + H - 1 - i, Side == 3 && Gy(Y0 + H - 1 - i));
    }
    [JsonIgnore] public Vector2 Gate => Side switch { 0 => new(X0 + W / 2 + 0.5f, Y0 - 0.5f), 1 => new(X0 + W + 0.5f, Y0 + H / 2 + 0.5f), 2 => new(X0 + W / 2 + 0.5f, Y0 + H + 0.5f), _ => new(X0 - 0.5f, Y0 + H / 2 + 0.5f) };
    [JsonIgnore] public Vector2 Out => Side switch { 0 => new(0, -1), 1 => new(1, 0), 2 => new(0, 1), _ => new(-1, 0) };
    public bool Holds(float x, float y, float pad = 0) => x >= X0 - pad && y >= Y0 - pad && x < X0 + W + pad && y < Y0 + H + pad;
}

/// <summary>Land: who owns which piece of it, what it may be used for, and how fields and pens are laid out on it.</summary>
public sealed partial class World
{
    public Roll<Plot> Plots = new(); public List<Paddock> Pens = new();

    /// <summary>Is any of this ground spoken for: staked out by the player, claimed for a field, or marked out for animals?</summary>
    bool Taken(int x, int y, int w, int h, bool mine)
    {
        if (Staked(x, y, w, h)) return true; if (!mine) foreach (var p in Plots) if (p.Meets(x, y, w, h)) return true;
        foreach (var p in Pens) if (p.Farm >= 0 && x < p.X0 + p.W + 1 && p.X0 - 1 < x + w && y < p.Y0 + p.H + 1 && p.Y0 - 1 < y + h) return true;
        foreach (var f in Fields) if (f.Farm >= 0 && x < f.X0 + f.NX * 2 + 1 && f.X0 - 1 < x + w && y < f.Y0 + f.NY * 2 + 1 && f.Y0 - 1 < y + h) return true; return false;
    }

    // ------------------------------------------------------------------ the player's land

    public Plot PlotAt(float x, float y, float pad = 0) { foreach (var p in Plots) if (p.Holds(x, y, pad)) return p; return null; }
    Plot PlotFor(int x, int y, int w, int h) { foreach (var p in Plots) if (p.Owner == You && p.Covers(x, y, w, h)) return p; return null; }
    public int OnPlot(Plot p) { var n = 0; foreach (var b in Buildings) if (b.Owner == You && p.Holds(b.Center.X, b.Center.Y)) n++; foreach (var f in Fields) if (f.Farm >= 0 && B(f.Farm)?.Owner == You && p.Holds(f.X0 + f.NX, f.Y0 + f.NY)) n++; foreach (var q in Pens) if (q.Farm >= 0 && B(q.Farm)?.Owner == You && p.Holds(q.Center.X, q.Center.Y)) n++; return n; }

    /// <summary>Town lots cost what the town is worth. Out in the country good soil and a short road to market are what one pays for.</summary>
    public long PlotPrice(int x, int y, int w, int h)
    {
        var t = NearestTown(x + w / 2f, y + h / 2f, out var d); if (d < t.Zone) return (long)(w * h * (6 + t.Wealth / 600000f)); float fert = 0; var n = 0; for (var j = 0; j <= 4; j++) for (var i = 0; i <= 4; i++) { fert += Fertile[CIdx(x + w * i / 4f, y + h * j / 4f)]; n++; }
        return Math.Max(200, (long)(w * h * (0.9f + 1.5f * fert / n) * Mx.Lerp(1.5f, 0.8f, Mx.Smooth(t.Zone, t.Zone + 420, d))));
    }
    /// <summary>Why this piece of land cannot be bought, or null if it can.</summary>
    public string PlotCheck(int x, int y, int w, int h)
    {
        if (w < 10 || h < 10) return "A plot is at least ten metres a side."; if (w > 140 || h > 140) return "The land office sells no more than 140 metres a side in one piece."; if (x < 8 || y < 8 || x + w > S - 8 || y + h > S - 8) return "That is over the line of the territory.";
        foreach (var p in Plots) if (p.Meets(x, y, w, h)) return p.Owner == You ? "Part of that is yours already." : $"Part of that belongs to {P(p.Owner)?.Name}."; foreach (var b in Buildings) if (x < b.X0 + b.WX + 1 && b.X0 - 1 < x + w && y < b.Y0 + b.WY + 1 && b.Y0 - 1 < y + h) return $"{Upper(NameOf(b))} stands on it."; foreach (var f in Fields) if (f.Farm >= 0 && x < f.X0 + f.NX * 2 + 1 && f.X0 - 1 < x + w && y < f.Y0 + f.NY * 2 + 1 && f.Y0 - 1 < y + h) return $"There is a field of {NameOf(Buildings[f.Farm])} on it."; foreach (var p in Pens) if (p.Farm >= 0 && x < p.X0 + p.W + 1 && p.X0 - 1 < x + w && y < p.Y0 + p.H + 1 && p.Y0 - 1 < y + h) return $"{Upper(NameOf(Buildings[p.Farm]))} keeps animals there.";
        int wet = 0, road = 0; for (var j = y; j < y + h; j++) for (var i = x; i < x + w; i++) { var c = j * Row + i; if (WaterD[c] > 0) wet++; if (Paving[c] != 0) road++; } if (road > 0) return "A road runs through it."; if (wet * 5 > w * h) return "Too much of it is under water."; if (NearRail(x + w / 2f, y + h / 2f) < Math.Max(w, h) / 2f + 5) return "The railroad owns the ground beside its track."; return null;
    }
    public string BuyPlot(int x, int y, int w, int h)
    {
        if (PlotCheck(x, y, w, h) is { } no) return no; var c = PlotPrice(x, y, w, h); var p = Player; if (p.Money < c) return $"The plot costs {Goods.Money(c)}."; var t = TownAt(x + w / 2f, y + h / 2f); p.Money -= c; if (t != null) t.Treasury += c; else Ledger.MoneyOut += c;
        var q = new Plot { Owner = You, Id = Plots.Count, X0 = x, Y0 = y, W = w, H = h, Paid = c, Bought = Day, Town = t?.Id ?? NearestTown(x + w / 2f, y + h / 2f, out _).Id }; Plots.Add(q); Happen(Ev.Land, $"{p.Name} has bought {Acreage(w * h)} {(t != null ? "in" : "near")} {T(q.Town).Name}.", 0.3f, q.Center.X, q.Center.Y, You, town: q.Town); return null;
    }
    public static string Acreage(int m2) { var a = m2 / 60f; return a < 1.5f ? "an acre" : $"{a:0} acres"; } // acres as this small world counts them
    public string SellPlot(Plot p)
    {
        if (p.Sold) return null; if (p.Owner != You) return "That is not yours."; if (OnPlot(p) > 0) return "Not while something of yours stands on it."; var c = p.Bought == Day ? p.Paid : p.Paid * 8 / 10; var t = TownAt(p.Center.X, p.Center.Y); if (t != null && t.Treasury >= c) t.Treasury -= c; else Ledger.MoneyIn += c; Player.Money += c; p.Sold = true; return $"The land office takes it back for {Goods.Money(c)}.";
    }
    public string SetUse(Plot p, PlotUse u)
    {
        if (p.Use == u) return null; if (p.Owner != You) return "That is not yours."; if (OnPlot(p) > 0 && p.Use != PlotUse.Open) return "What stands on it was built for something else. It would have to go first."; foreach (var b in Buildings) if (p.Holds(b.Center.X, b.Center.Y) && !Suits(u, b.Kind)) return $"{Upper(NameOf(b))} does not belong on such a plot."; p.Use = u; return null;
    }
    static bool Dwelling(BKind k) => Specs.Dwelling(k);
    /// <summary>What may be built on land that is set aside for this.</summary>
    public static bool Suits(PlotUse u, BKind k) => u switch { PlotUse.Farm => k is BKind.Farm or BKind.Barn or BKind.Shack or BKind.Cabin or BKind.House or BKind.TallHouse or BKind.Hovel or BKind.Adobe or BKind.Row, PlotUse.Home => Dwelling(k) || k == BKind.Barn, PlotUse.Trade => !Dwelling(k) && k is not (BKind.Farm or BKind.Barn or BKind.Hideout), _ => false };
    public static string UseName(PlotUse u) => u switch { PlotUse.Farm => "a farm", PlotUse.Home => "a home", PlotUse.Trade => "a business", _ => "nothing yet" };

    /// <summary>The player's own farmhouse that the land here would be worked from.</summary>
    public Building MyFarm(float x, float y) { Building best = null; var bd = 280f; foreach (var b in Buildings) if (b.Kind == BKind.Farm && b.Biz?.Owner == You && !b.Ruined && !Falling(b) && Vector2.Distance(b.Center, new(x, y)) is var d && d < bd) { bd = d; best = b; } return best; }
    public Building FarmOf(Plot p) => MyFarm(p.Center.X, p.Center.Y);

    /// <summary>Why a building cannot be staked out here, or null if it can.</summary>
    public string StakeCheck(BKind k, int x, int y, int f, Tier c = Tier.Plain)
    {
        var s = Specs.Of(k, c); int wx = (f & 1) == 0 ? s.W : s.D, wy = (f & 1) == 0 ? s.D : s.W; var plot = PlotFor(x, y, wx, wy); if (plot == null) foreach (var p in Plots) if (p.Meets(x - 1, y - 1, wx + 2, wy + 2)) return p.Owner != You ? $"That land belongs to {P(p.Owner)?.Name}." : "It has to stand wholly on your plot or wholly off it.";
        if (plot != null && plot.Use == PlotUse.Open) return "Say first what the plot is to be used for."; if (plot != null && !Suits(plot.Use, k)) return $"This plot is set aside for {UseName(plot.Use)}."; if (plot == null && k is BKind.Farm or BKind.Barn) return "That belongs on a plot of your own."; if (!AreaFree(x - 1, y - 1, wx + 2, wy + 2, false, plot != null)) return "Something is in the way.";
        if (k == BKind.Farm && plot != null && MyFarm(x + wx / 2f, y + wy / 2f) is { } had && Vector2.Distance(had.Center, plot.Center) < 90) return "You have a farmhouse here already."; if (k == BKind.Barn && plot?.Use == PlotUse.Farm && FarmOf(plot) == null) return "The farmhouse comes first. Somebody has to live here and feed them."; if (k == BKind.Hideout && NoCampAt(x + wx / 2f, y + wy / 2f) is { } nc) return nc; return null;
    }

    /// <summary>Why no field, or pen, can be laid out here on the player's own land.</summary>
    public string GroundCheck(int x, int y, int w, int h, bool pen)
    {
        if (PlotFor(x - 1, y - 1, w + 2, h + 2) is not { } p) return "It has to lie inside your plot, with room for the fence."; if (p.Use != PlotUse.Farm) return "Set the plot aside for a farm first."; if (MyFarm(x + w / 2f, y + h / 2f) == null) return "Stake out the farmhouse first. The hands who work the land live in it."; if (w < 8 || h < 8) return pen ? "A pen is at least eight metres a side." : "A field is at least eight metres a side."; if (w > 48 || h > 48) return "Nobody could work that from one gate. Forty-eight metres a side is the most.";
        if (Taken(x, y, w, h, true)) return "There is a field or a pen there already."; foreach (var b in Buildings) if (x - 1 < b.X0 + b.WX + 1 && b.X0 - 1 < x + w + 1 && y - 1 < b.Y0 + b.WY + 1 && b.Y0 - 1 < y + h + 1) return $"{Upper(NameOf(b))} is in the way.";
        int rock = 0, sand = 0; for (var j = y; j < y + h; j++) for (var i = x; i < x + w; i++) { var c = j * Row + i; if (WaterD[c] > 0) return "There is water on it."; var s = (Soil)Ground[c]; if (s == Soil.Rock) rock++; else if (s == Soil.Desert) sand++; } if (!pen && rock * 12 > w * h) return "It is bare rock."; if (!pen && sand * 3 > w * h) return "Nothing grows in sand."; return null;
    }
    public string LayField(int x, int y, int nx, int ny, Crop want = Crop.None)
    {
        if (GroundCheck(x, y, nx * 2, ny * 2, false) is { } no) return no; var b = MyFarm(x + nx, y + ny); var f = Claim(b, x, y, nx, ny); f.Want = want; f.Crop = want; if (b.Biz != null) SetWants(b); return null;
    }
    public string LayPen(int x, int y, int w, int h)
    {
        if (GroundCheck(x, y, w, h, true) is { } no) return no; var b = MyFarm(x + w / 2f, y + h / 2f); ClaimPen(b, x, y, w, h); return null;
    }
    Paddock ClaimPen(Building farm, int x, int y, int w, int h)
    {
        var d = farm.Center - new Vector2(x + w / 2f, y + h / 2f); var side = MathF.Abs(d.X) / w > MathF.Abs(d.Y) / h ? d.X > 0 ? 1 : 3 : d.Y > 0 ? 2 : 0; var p = new Paddock { Id = Pens.Count, Farm = farm.Id, X0 = x, Y0 = y, W = w, H = h, Side = side, Bought = Day }; Pens.Add(p); foreach (var t in TreesNear(x + w / 2f, y + h / 2f, Math.Max(w, h)).ToList()) if (t.Stump && !t.Down && p.Holds(t.X, t.Y, 1.5f)) { t.Dead = true; Unblock(t); } if (farm.Biz != null) SetWants(farm); return p;
    }
    /// <summary>Takes a field or a pen up again. The rails are pulled and stacked, and grass comes back by itself.</summary>
    public string Clear(Field f) { Fallow(f); return "The fence is down. Grass will have it back by summer."; }
    public string Clear(Paddock p)
    {
        foreach (var a in Animals) if (a is { Dead: false } && a.Pen == p.Id && a.OwnerBiz == p.Farm) return "There are animals in it."; if (B(p.Farm) is { } b) Make(b.Stock, G.Plank, (p.Done ? p.Round : p.Fence) / 12); for (var i = 0; i < p.Round; i++) { var (x, y, _) = p.Post(i); Unfence(x, y); } p.Farm = -1; return "The rails are down and stacked by the house.";
    }
    void Unfence(int x, int y) { if (!InMap(x, y)) return; var c = y * Row + x; if ((Block[c] & (byte)Blk.Fence) == 0) return; Block[c] &= (byte)~Blk.Fence; Touch(x, y); }
    void Fallow(Field f)
    {
        if (B(f.Farm) is { } b) { Make(b.Stock, G.Plank, (f.Fence < 0 ? f.Round : f.Fence) / 12); if (b.Biz != null) SetWants(b); } for (var i = 0; i < f.Round; i++) { var (x, y, _) = f.Post(i); Unfence(x, y); }
        for (var j = f.Y0; j < f.Y0 + f.NY * 2; j++) for (var i = f.X0; i < f.X0 + f.NX * 2; i++) { var c = j * Row + i; if ((Soil)Ground[c] == Soil.Tilled) { Ground[c] = (byte)Soil.Grass; Touch(i, j); } } Array.Fill(f.State, (byte)2); Array.Clear(f.Growth); f.Farm = -1; f.Crop = Crop.None; f.Sale = 0; f.Fence = -1;
    }

    /// <summary>Whoever buys a farm gets the land with it, and the deeds to every piece.</summary>
    void Deeds(Building b)
    {
        if (b.Kind != BKind.Farm) return; void Deed(int x, int y, int w, int h) { foreach (var p in Plots) if (p.Covers(x, y, w, h)) return; Plots.Add(new Plot { Owner = You, Id = Plots.Count, X0 = x, Y0 = y, W = w, H = h, Bought = Day, Town = b.Town, Use = PlotUse.Farm, Deed = true, Paid = PlotPrice(x, y, w, h) / 2 }); }
        Deed(b.X0 - 2, b.Y0 - 2, b.WX + 4, b.WY + 4); foreach (var f in Fields) if (f.Farm == b.Id) { f.Sale = 0; Deed(f.X0 - 1, f.Y0 - 1, f.NX * 2 + 2, f.NY * 2 + 2); } foreach (var p in Pens) if (p.Farm == b.Id) Deed(p.X0 - 1, p.Y0 - 1, p.W + 2, p.H + 2); foreach (var o in Buildings) if (o.Farm == b.Id) { o.Owner = You; Deed(o.X0 - 1, o.Y0 - 1, o.WX + 2, o.WY + 2); }
    }
    /// <summary>Changes how many hands a farm of the player's takes on.</summary>
    public string SetHands(Building b, int n)
    {
        var z = b.Biz; n = Math.Clamp(n, 1, 8); while (z.Slots.Count < n) { var j = b.Spec.Jobs[0]; z.Slots.Add(new Slot { Trade = j.t, Wage = z.Slots.Count > 0 ? z.Slots[^1].Wage : j.wage * Pay / 100, MinSkill = j.skill, VacantDay = Day }); }
        while (z.Slots.Count > n) { var i = z.Slots.FindLastIndex(s => s.Worker < 0); if (i < 0) i = z.Slots.Count - 1; if (z.Slots[i].Worker >= 0) LetGo(b, z.Slots[i]); z.Slots.RemoveAt(i); } SetWants(b); return null;
    }

    // ------------------------------------------------------------------ land that changes hands

    /// <summary>A farm that cannot pay its way sells: beasts first, then land. A neighbour with money buys, or the player, or in the end the land office.</summary>
    void FieldTrade()
    {
        foreach (var f in Fields)
        {
            if (f.Sale <= 0 || B(f.Farm) is not { Biz: { } z } from) continue; if (z.Till > 5200 && Day - f.SaleDay > 2) { f.Sale = 0; continue; }
            Building best = null; var bs = f.Sale + 5000L; foreach (var o in Buildings) if (o.Kind == BKind.Farm && o != from && o.Biz is { Closed: false } oz && !Ours(oz.Owner) && oz.Till > bs && Vector2.Distance(o.Center, new(f.X0 + f.NX, f.Y0 + f.NY)) < 480 && FieldsOf(o.Id) < 8) { bs = oz.Till; best = o; }
            if (best != null && R.Chance(0.4f)) { best.Biz.Till -= f.Sale; Earn(from, f.Sale); f.Farm = best.Id; f.Sale = 0; if (FieldsOf(best.Id) > best.Biz.Slots.Count && best.Biz.Slots.Count < 8) TakeOn(best); SetWants(best); SetWants(from); Happen(Ev.Land, $"{z.Name} has had to sell a field. {best.Biz.Name} bought it.", 0.35f, f.X0 + f.NX, f.Y0 + f.NY, best.Biz.Owner, place: best.Id, town: best.Town); }
            else if (Day - f.SaleDay > 10) { var c = f.Sale * 6 / 10; Ledger.MoneyIn += c; Earn(from, c); Fallow(f); Happen(Ev.Land, $"Nobody would buy the field {z.Name} had for sale. The land office has taken it, and it is going back to grass.", 0.25f, f.X0 + f.NX, f.Y0 + f.NY, z.Owner, place: from.Id, town: from.Town); }
        }
    }
    void SellField(Building b)
    {
        Field worst = null; var ws = float.MinValue; foreach (var f in Fields) { if (f.Farm != b.Id) continue; if (f.Sale > 0) return; var s = Vector2.Distance(b.Center, new(f.X0 + f.NX, f.Y0 + f.NY)) * 0.1f - f.N * 0.02f - f.Growth.Average() * 6; if (s > ws) { ws = s; worst = f; } } if (worst == null || FieldsOf(b.Id) < 2) return;
        worst.Sale = FieldPrice(worst.NX, worst.NY) * 9 / 10; worst.SaleDay = Day; Happen(Ev.Land, $"{b.Biz.Name} has a field for sale, {worst.N / 12} acres at {Goods.Money(worst.Sale)}. They need the money.", 0.35f, worst.X0 + worst.NX, worst.Y0 + worst.NY, b.Biz.Owner, place: b.Id, town: b.Town);
    }
    public Field ForSaleHere(float x, float y) { foreach (var f in Fields) if (f.Sale > 0 && f.Farm >= 0 && x > f.X0 - 4 && y > f.Y0 - 4 && x < f.X0 + f.NX * 2 + 4 && y < f.Y0 + f.NY * 2 + 4) return f; return null; }
    /// <summary>Buys a field somebody else has had to let go. It joins the player's own farm if there is one in reach.</summary>
    public string BuyField(Field f)
    {
        if (f.Sale <= 0 || B(f.Farm) is not { Biz: { } z } from) return "It is not for sale any more."; if (Player.Money < f.Sale) return $"They want {Goods.Money(f.Sale)}."; if (MyFarm(f.X0 + f.NX, f.Y0 + f.NY) is not { } mine) return "It is too far from any farmhouse of yours to be worked.";
        Player.Money -= f.Sale; Earn(from, f.Sale); f.Farm = mine.Id; f.Sale = 0; if (PlotFor(f.X0 - 1, f.Y0 - 1, f.NX * 2 + 2, f.NY * 2 + 2) == null) Plots.Add(new Plot { Owner = You, Id = Plots.Count, X0 = f.X0 - 1, Y0 = f.Y0 - 1, W = f.NX * 2 + 2, H = f.NY * 2 + 2, Bought = Day, Town = from.Town, Use = PlotUse.Farm, Deed = true, Paid = FieldPrice(f.NX, f.NY) }); SetWants(mine); SetWants(from);
        Happen(Ev.Land, $"{Player.Name} has bought a field from {z.Name}.", 0.35f, f.X0 + f.NX, f.Y0 + f.NY, You, place: mine.Id, town: from.Town); return $"The field is yours, {(f.Crop == Crop.None ? "bare as it lies" : $"with the {f.Crop.ToString().ToLowerInvariant()} standing on it")}.";
    }

    // ------------------------------------------------------------------ the player's own hands

    /// <summary>The square of a field of one's own that lies at one's feet and wants doing.</summary>
    void FieldOptions(Person p, Action<Act, string, int, float, float> add)
    {
        if (ForSaleHere(p.X, p.Y) is { } sale) add(Act.Deed, $"Buy this field ({Goods.Money(sale.Sale)})", sale.Id, p.X, p.Y);
        foreach (var f in Fields)
        {
            if (f.Farm < 0 || B(f.Farm).Biz?.Owner != You || p.X < f.X0 - 1 || p.Y < f.Y0 - 1 || p.X > f.X0 + f.NX * 2 + 1 || p.Y > f.Y0 + f.NY * 2 + 1) continue; var i = Math.Clamp((int)((p.Y - f.Y0) / 2), 0, f.NY - 1) * f.NX + Math.Clamp((int)((p.X - f.X0) / 2), 0, f.NX - 1);
            if (f.State[i] == 2) add(Act.Plow, "Break the sod", f.Id * 10000 + i, p.X, p.Y); else if (f.Fence >= 0 && !f.State.Contains((byte)2)) add(Act.Rail, "Set the fence posts", FenceIds + f.Id, p.X, p.Y); else if (f.State[i] == 0 && f.Crop != Crop.None && TempAt(p.Pos) > 2) add(Act.Plow, $"Sow {f.Crop.ToString().ToLowerInvariant()}", f.Id * 10000 + i, p.X, p.Y); break;
        }
        if (PlotAt(p.X, p.Y, 1.5f) is { } mine && mine.Owner == You && !Buildings.Exists(b => mine.Holds(b.Center.X, b.Center.Y) && b.Contains(p.X, p.Y, 1.5f))) add(Act.Land, mine.Use == PlotUse.Open ? "Say what this plot is for" : "Look over your land", mine.Id, p.X, p.Y);
    }
    const int FenceIds = 1000000;
    /// <summary>One more post in the ground, round a pen or a field. False when it is finished or the planks have run out.</summary>
    bool RailUp(Person p, int id)
    {
        var f = id >= FenceIds ? Fields[id - FenceIds] : null; var n = f == null ? Pens[id] : null; var farm = B(f?.Farm ?? n.Farm); var at = f?.Fence ?? n.Fence; if (farm == null || at < 0) return false; var round = f?.Round ?? n.Round;
        if (at < round) { if (at % 6 == 0 && !Use(p.Inv, G.Plank, 1) && !Use(farm.Stock, G.Plank, 1)) { Toast("The rails are made of planks, and there are none left."); return false; } Emit(Fxk.Hammer, p.X, p.Y, 1); if (n != null) { Post(n, at); n.Fence++; } else { var (x, y, gate) = f.Post(at); var c = Idx(x, y); if (!gate && InMap(x, y) && Block[c] == 0 && Paving[c] == 0 && Wear[c] < 110) { Block[c] |= (byte)Blk.Fence; Touch(x, y); } f.Fence++; } }
        if (at + 1 < round) return true; if (n != null) PenDone(n); else { f.Fence = -1; SetWants(farm); Toast("The field is fenced."); } return false;
    }
    /// <summary>Breaks or sows one square. Ends with false when there is nothing to sow with.</summary>
    bool PlowDone(Person p, int id)
    {
        var f = Fields[id / 10000]; var i = id % 10000; var q = f.PlotPos(i); if (f.State[i] == 2) { BreakSod(f, i, q); return true; } if (f.State[i] != 0) return true; var good = GoodOf(f.Crop); if (f.Crop != Crop.Hay && !Use(p.Inv, good, 1) && !Use(B(f.Farm).Stock, good, 1)) { if (p.Money < 2) return false; p.Money -= 2; Ledger.MoneyOut += 2; } f.State[i] = 1; f.Growth[i] = 0.01f; f.Health[i] = 1; return true;
    }
    void BreakSod(Field f, int i, Vector2 q) { f.State[i] = 0; int tx = (int)q.X - 1, ty = (int)q.Y - 1; for (var j = 0; j < 2; j++) for (var k = 0; k < 2; k++) { Ground[(ty + j) * Row + tx + k] = (byte)Soil.Tilled; Wear[(ty + j) * Row + tx + k] = 0; Touch(tx + k, ty + j); } }
}
