using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>
/// The economy. Businesses keep stock, set their own prices from how scarce a thing is and what it cost them, and
/// order what they need from whoever sells it cheapest once carriage is counted. Nothing moves unless somebody carries it.
/// </summary>
public sealed partial class World
{
    [JsonIgnore] public int[] Unmet = new int[Goods.N];
    [JsonIgnore] readonly int[] _unmetNext = new int[Goods.N];
    public int[] ShortSince = Enumerable.Repeat(-1, Goods.N).ToArray();

    /// <summary>1 when the last person who could make a thing has just died; fades as news settles or a successor starts work.</summary>
    public float[] Scare = new float[Goods.N];
    public const float LocalHaul = 260;

    /// <summary>How much of its own product a workplace likes to keep ready for buyers.</summary>
    static int BaseTarget(G g) => g switch
    {
        G.Plank => 140, G.Brick => 220, G.CutStone => 110, G.Glass => 30, G.Iron => 30, G.Copper => 16, G.Gold => 6, G.Tools => 14, G.Nails => 48, G.Knife => 3, G.Throw => 24, G.Broadaxe => 3, G.Flour => 130, G.Bread => 100, G.Leather => 10, G.Saddle => 2,
        G.Cloth => 18, G.Clothes => 10, G.Hat => 7, G.Jacket => 5, G.Boots => 8, G.Whiskey => 40, G.Revolver => 4, G.Rifle => 3, G.Shotgun => 2, G.Ammo => 250, G.NineRev => 300, G.Nine or G.Shells => 120, G.Heavy => 90, G.Slugs or G.Soft or G.Swift => 45, G.Medicine => 14, G.Furniture => 4, G.Coffin => 3, G.Newspaper => 40, G.StreetLamp => 0, G.Log => 60, G.Coal => 130,
        G.IronOre => 70, G.CopperOre => 50, G.GoldOre => 40, G.Stone => 90, G.Sand => 50, G.Clay => 100, G.Wheat => 260, G.Corn => 160, G.Vegetables => 90, G.Cotton => 90, G.Hay => 80, G.Hide => 8, G.Meat => 50, G.Fish => 14, G.GoldDust => 60, G.Wool => 16, G.Milk or G.Eggs => 18, G.Herbs => 10, G.Wire => 24, G.Bulb => 30, G.GasLamp => 2, G.Dynamo => 1, G.Blaster => 2, G.Lumber => 70, G.Derringer => 2, G.Quick => 2, G.Sharps or G.Pump or G.Auto or G.Broom or G.Bolt or G.Sawn or G.Broad => 1, G.Long or G.Snub or G.Carbine or G.Trap or G.Bandolier or G.Holster or G.Scope => 2, _ => 6,
    };
    public int TargetOut(G g) => BaseTarget(g) + (g == G.Coal && Cal.Month(Day) is >= 7 or <= 1 ? 200 : 0) + /* the pits heap it up before the cold */ Math.Min(Unmet[(int)g], Math.Max(4, BaseTarget(g)));

    public static int Free(Building b, G g) => b.Stock[(int)g] - b.Biz.Reserved[(int)g];
    public long Ask(Building b, G g) => Math.Max(1, (long)MathF.Round(Goods.Of(g).Price * Math.Max(0.3f, b.Biz.Mult[(int)g]) * Specs.Dearness(b.Tier)));
    public bool Open(Building b) => b.Done && b.Biz is { Closed: false };
    public bool OpenNow(Building b) { if (!Open(b) || Barred.Count > 0 && Shut(b) || Curfew(b)) return false; var (o, c) = Hours(b); return c > o && Within(Hour, o, c); }
    /// <summary>Is someone there to serve? A shop whose keeper is dead or gone sells nothing.</summary>
    public bool Staffed(Building b) { foreach (var s in b.Biz.Slots) if (P(s.Worker) is { Alive: true } p && (p.In == b.Id || InYard(b, p)) && p.Pose != Pose.Sleep) return true; return b.Biz.Slots.Count == 0; }

    public bool Produces(Building b, G g)
    {
        foreach (var r in b.Spec.Recipes) foreach (var o in r.Out) if (o.Good == g) return true;
        return b.Kind switch { BKind.Farm => g is G.Wheat or G.Corn or G.Vegetables or G.Cotton or G.Hay || FromBeasts(b, g), BKind.Ranch => g is G.Meat or G.Hide, BKind.Trapper => g is G.Meat or G.Hide or G.Herbs or G.Fish, BKind.LumberCamp => g == G.Log, _ => false };
    }
    public bool Stocks(Building b, G g) => Array.IndexOf(b.Spec.Sells, g) >= 0;
    bool Wholesale(Building b, G g) => Produces(b, g) || g == G.GoldDust && b.Kind == BKind.Store || b.Kind == BKind.Station && Goods.Of(g).Import;

    public Building MakeBiz(Building b, string name, int owner, long till)
    {
        var s = b.Spec; b.Biz = new Biz { Name = name, Owner = owner, Till = till, Open = s.Open, Close = s.Close };
        Array.Fill(b.Biz.Mult, 1f);
        foreach (var j in s.Jobs) for (var i = 0; i < j.n; i++) b.Biz.Slots.Add(new Slot { Trade = j.t, Wage = j.wage * Pay / 100, MinSkill = j.skill, VacantDay = Day });
        if (Specs.IsMine(b.Kind)) b.Biz.Reserve = b.Kind == BKind.GoldMine ? R.I(900, 2200) : R.I(9000, 26000);
        b.Sign ??= name; SetWants(b); return b;
    }

    // ------------------------------------------------------------------ wants

    void SetWants(Building b)
    {
        var z = b.Biz; var w = z.Want; Array.Clear(w); if (z.Closed) return; var t = T(b.Town); var pop = t?.Pop ?? 20;
        foreach (var r in b.Spec.Recipes)
        {
            // stock enough for a couple of days' work, but only of things that are worth making
            var o = r.Out[0].Good; if (b.Kind is BKind.Sawmill or BKind.LumberCamp && r.In[0].Good == G.Log) continue; if (o is G.StreetLamp or G.GasLamp or G.Dynamo or G.Bulb && Unmet[(int)o] == 0 && b.Stock[(int)o] == 0) continue;
            var batches = o switch { G.Revolver or G.Rifle or G.Shotgun => 2, G.Derringer or G.Quick or G.Sharps or G.Pump or G.Auto or G.Broom or G.Long or G.Snub or G.Carbine or G.Bolt or G.Trap or G.Sawn or G.Scope or G.Bandolier or G.Broad or G.Holster => 1, G.Slugs or G.Soft or G.Swift or G.Heavy => 1, G.NineRev or G.Nine or G.Shells => 2, G.Saddle => 1, G.Coffin => 2, G.Furniture => 3, G.StreetLamp or G.GasLamp or G.Bulb => 2, G.Dynamo => 1, G.Gold => 4, G.Knife or G.Broadaxe => 1, G.Throw => 2, G.Newspaper => 4, G.Ammo => 3, _ => (int)Math.Clamp(700 / r.Minutes, 6, 34) };
            foreach (var i in r.In) if (i.Good != G.Charge) w[(int)i.Good] += i.N * batches;
        }
        void Min(G g, float n) => w[(int)g] = Math.Max(w[(int)g], (int)MathF.Ceiling(n));
        switch (b.Kind)
        {
            case BKind.Store:
                var whole = 0f; foreach (var q in Buildings) if (q.Kind == BKind.Store && q.Town == b.Town && Open(q)) whole += Custom(q.Tier); var share = Custom(b.Tier) / Math.Max(1, whole); static float Custom(Tier c) => c == Tier.Poor ? 0.5f : c == Tier.Fine ? 1.2f : 1;
                Min(G.Bread, pop * 1.2f * share); Min(G.Meat, pop * 0.5f * share); Min(G.Vegetables, pop * 1.1f * share); Min(G.Canned, pop * (TempAt(b) < 8 || Lean ? 2f : 0.6f) * share); Min(G.Milk, pop * 0.2f * share); Min(G.Eggs, pop * 0.25f * share); Min(G.Flour, pop * 0.1f); Min(G.Coffee, pop * 0.25f * share); Min(G.Tobacco, pop * 0.2f * share);
                if (t != null && Hole(t) != null) { Min(G.Fish, 2 + pop * 0.1f * share); Min(G.Tackle, 2 + pop * 0.01f); } Min(G.Pan, t != null && Rushes.Exists(r => r.Town == t.Id && Day - r.Day < 14) ? 6 : t?.Kind == "mining" ? 2 : 1); Min(G.Kerosene, pop * 0.35f * share); Min(G.Matches, 5 + pop * 0.05f); Min(G.Clothes, (2 + pop * 0.06f) * (Cal.Month(Day) is >= 8 or 0 ? 1.7f : 1)); Min(G.Hat, 2 + pop * 0.015f); Min(G.Boots, 2 + pop * 0.02f); Min(G.Jacket, Cal.Month(Day) is >= 7 or 0 ? 2 + pop * 0.015f : 1); Min(G.Tools, 3 + pop * 0.04f); Min(G.Ammo, 80); Min(G.NineRev, 90); Min(G.Nine, 30); Min(G.Shells, 40); Min(G.Heavy, 30); Min(G.Medicine, 3); Min(G.Cloth, 4); Min(G.Knife, 2); Min(G.Nails, 12); Min(G.Plank, 20); Min(G.Furniture, 1); Min(G.Saddle, 1);
                Min(G.Dynamite, t?.Kind == "mining" ? 10 : 3); Min(G.Wire, t?.Kind == "mining" ? 8 : 4); Min(G.Blaster, 1); Min(G.Coal, TempAt(b) < 12 ? pop * 0.5f : pop * 0.15f); if (t != null && t.Wealth > 400000) { Min(G.Luxury, 4); Min(G.Silver, 2); Min(G.Buckle, 2); Min(G.GoldWatch, 1); Min(G.GoldBuckle, 1); } else if (pop > 25) { Min(G.Silver, 1); Min(G.Buckle, 1); } if (b.Tier == Tier.Fine) { Min(G.Luxury, 6); Min(G.Jacket, 4); Min(G.Hat, 5); Min(G.Furniture, 2); } if (b.Tier != Tier.Plain) for (var i = 0; i < Goods.N; i++) if (w[i] > 0 && !Stocks(b, (G)i)) w[i] = 0; break;
            case BKind.Tailor: Min(G.Boots, 5); w[(int)G.Wool] = Math.Min(w[(int)G.Wool], 16); break;
            case BKind.Junk: Min(G.Throw, 30); Min(G.Broadaxe, 5); Min(G.Dynamite, 18); Min(G.Charge, 12); Min(G.Wire, 24); Min(G.Blaster, 3); Min(G.Tools, 3); Min(G.Nails, 10); Min(G.Kerosene, 6); break;
            case BKind.Saloon: Min(G.Whiskey, 14 + pop * 0.45f); Min(G.Tobacco, 8); Min(G.Meat, 10 + pop * 0.12f); Min(G.Vegetables, 10 + pop * 0.12f); Min(G.Bread, 8 + pop * 0.12f); Min(G.Coffee, 4); break;
            case BKind.Hotel: case BKind.Boarding: Min(G.Meat, 8); Min(G.Eggs, 6); Min(G.Milk, 4); Min(G.Vegetables, 12); Min(G.Bread, 14); Min(G.Coffee, 6); Min(G.Coal, TempAt(b) < 12 ? 8 : 3); break;
            case BKind.Power: if (t != null) PowerWants(b, t, Min); break;
            case BKind.Livery: Min(G.Hay, 40); Min(G.Saddle, 1); { var n = 0; foreach (var v in Vehicles) if (v.Biz == b.Id && !v.Gone) n++; if (n < z.Slots.Count) { Min(G.Plank, 30); Min(G.Iron, 2); } if (WantsCoach(b)) foreach (var (g, k) in CoachParts) Min(g, k + 2); } break;
            case BKind.Farm: foreach (var f in Fields) if (f.Farm == b.Id && f.Fence >= 0) Min(G.Plank, 16); foreach (var n in Pens) if (n.Farm == b.Id && !n.Done) Min(G.Plank, 16); if (HayNeed(b) is > 0 and var hay) Min(G.Hay, hay); break;
            case BKind.Mill: w[(int)G.Wheat] = w[(int)G.Wheat] * (Cal.Month(Day) is >= 6 and <= 11 ? 4 : 2); break; // the miller lays in grain for the winter
            case BKind.Ranch: Min(G.Hay, Cal.Month(Day) is >= 7 or <= 2 ? 150 : TempAt(b) < 10 ? 60 : 16); break; // the haymow is filled before the first snow
            case BKind.Gunsmith: Min(G.Knife, 2); Min(G.Bandolier, 1); Min(G.Broad, 1); Min(G.Holster, 1); foreach (var (g, most) in new[] { (G.Iron, 46), (G.Plank, 16), (G.Copper, 12), (G.Coal, 14) }) w[(int)g] = Math.Min(w[(int)g], most); break; // one bench cannot use more than this
            case BKind.TownHall:
                if (t != null) { if (StreetToPave(t) != null && t.Treasury > 60000) Min(G.CutStone, 120); if (t.Treasury > 9000 && LampJob(t) is { } lj) Min(lj.electric ? G.StreetLamp : G.GasLamp, lj.electric ? 4 : 2); { var gas = 0; for (var i = 0; i < t.LampX.Count; i++) if (Gas(t, i)) gas++; if (gas > 0) Min(G.Kerosene, 3 + gas / 3f); } Min(G.Plank, 8); Min(G.Nails, 2); } break;
            case BKind.Undertaker: Min(G.Plank, 12); break;
            case BKind.Station:
                foreach (var g in Goods.All)
                {
                    if (g.Import && g.Id != G.Automobile) Min(g.Id, ImportTarget(g.Id));
                    // the railroad buys what sells back East, when it is cheap enough here
                    if (g.Export && !g.Import) Min(g.Id, g.Id switch { G.Gold => 30, G.GoldDust => 80, G.Hide => 30, G.Leather => 30, G.Wheat => FoodDays > FoodGoal + 4 ? 300 : 0, G.Corn => FoodDays > FoodGoal ? 200 : 0, _ => 20 });
                }
                break;
        }
        if (b.Kind != BKind.CoalMine && !Smelts(b) && HearthOf(b) != null) Min(G.Coal, w[(int)G.Coal] + (Bakes(b) ? 5 : TempAt(b) < 10 ? 3 : 1)); Min(G.Kerosene, 2); if (Fronted(b.Kind) && b.Kind is not (BKind.Store or BKind.Bakery or BKind.Saloon or BKind.Hotel or BKind.Station)) Min(G.Canned, 1 + Hands(b)); /* a tin or two in the back room, so that dinner does not shut the shop */
        if (NeedsTools(b.Kind)) Min(G.Tools, 2); if (Specs.IsMine(b.Kind) && b.Kind != BKind.ClayPit) Min(G.Charge, z.Reserve > 0 ? 5 : 0); if (Shell.Cave(b.Kind)) Min(G.Log, b.Falls != null ? 8 : 3);
        // places out of town keep a larder for their hands
        if (t != null && (Specs.IsMine(b.Kind) || b.Kind is BKind.Farm or BKind.Ranch or BKind.LumberCamp or BKind.Trapper or BKind.Sawmill or BKind.Foundry or BKind.Kiln or BKind.Distillery or BKind.Mill) && Vector2.Distance(b.Center, new(t.CX, t.CY)) > 90) { var mouths = 0; foreach (var s in z.Slots) if (s.Worker >= 0) mouths++; mouths = Math.Max(mouths, b.Folk.Count); if (mouths > 0) { Min(G.Canned, mouths * (TempAt(b) < 6 ? 5 : 3)); if (b.Kind != BKind.Ranch) Min(G.Meat, mouths); if (b.Kind != BKind.Farm) Min(G.Vegetables, mouths * 2); } }
    }
    static bool NeedsTools(BKind k) => Specs.IsMine(k) || k is BKind.LumberCamp or BKind.Sawmill or BKind.Farm or BKind.Ranch or BKind.Carpenter or BKind.Foundry or BKind.Kiln or BKind.Blacksmith;
    /// <summary>Nobody ties up money in a drawer full of gold watches because every town asked for one in the same week.</summary>
    static int MostAsked(G g) => Goods.IsPrize(g) ? 1 : g == G.Jacket ? 4 : Garb.Is(g) ? 8 : 400;
    int ImportTarget(G g) => Math.Min(MostAsked(g), Unmet[(int)g]) + ReliefFreight(g) + g switch { G.Canned => 60, G.Coffee => 40, G.Tobacco => 40, G.Kerosene => 60, G.Matches => 20, G.Tackle => 6, G.Pan => 3, G.Paper => 8, G.Cotton => 10, G.Nails => 20, G.Glass => 10, G.Medicine => 8, G.Ammo or G.NineRev => 120, G.Nine or G.Shells or G.Heavy => 60, G.Slugs or G.Soft or G.Swift => 20, G.Auto or G.Broom or G.Bolt or G.Scope or G.Bandolier or G.Holster => 1, G.Luxury => 4, G.Cloth => 8, G.Clothes => 4, G.Hat or G.Boots => 3, G.Jacket => 2, G.Tools => 6, G.Dynamite => 10, G.Throw => 6, G.Broadaxe => 1, G.Silver or G.Buckle => 2, G.GoldWatch or G.GoldBuckle => 1, G.Charge => 6, G.Wire => 8, G.Blaster => 1, G.Flour => 40, G.Whiskey => 6, _ => 0 };
    public int CountBiz(int town, BKind k) { var n = 0; foreach (var b in Buildings) if (b.Kind == k && b.Town == town && Open(b)) n++; return n; }

    // ------------------------------------------------------------------ hourly trade

    void HourTradeSteps(int hour)
    {
        Later("trade", () => Array.Clear(_unmetNext)); for (var k = 0; k < Buildings.Count; k += 24) { var from = k; Later("trade", () => { for (var i = from; i < Math.Min(from + 24, Buildings.Count); i++) Keep(Buildings[i], hour); }); }
        for (var k = 0; k < Projects.Count; k += 12) { var from = k; Later("materials", () => { for (var i = from; i < Math.Min(from + 12, Projects.Count); i++) if (!Projects[i].Done) OrderMaterials(Projects[i]); }); }
        Later("trade end", () => HourTrade(hour)); if (hour % 6 == 0) foreach (var t in Towns) Later("price log", () => LogPrices(t)); if (hour == 18) { Later("payday", Payday); Later("share out", ShareOut); } Later("decay", Decay);
    }
    /// <summary>Four times a day a town's prices are written down, for the charts.</summary>
    void LogPrices(Town t) { for (var i = 0; i < Goods.N; i++) t.PriceLog[i][t.LogHead] = PriceIn(t.Id, (G)i) / 100f; t.LogHead = (t.LogHead + 1) % 48; }
    /// <summary>One shopkeeper's hour: look over the shelves, set the prices and write the orders.</summary>
    void Keep(Building b, int hour)
    {
        if (b.Biz == null || !b.Done) return; var z = b.Biz; if (z.Closed) return;
        if (hour % 6 == b.Id % 6) SetWants(b);
        for (var i = 0; i < Goods.N; i++)
        {
            var g = (G)i; var makes = Produces(b, g); var sells = makes || Stocks(b, g) || b.Kind == BKind.Station && (Goods.All[i].Import || Goods.All[i].Export);
            if (g == G.GoldDust && b.Kind == BKind.Store) { z.Mult[i] = 0.95f / Specs.Dearness(b.Tier); continue; } // gold has one price, wherever it is weighed
            if (!sells) continue;
            float target = makes ? b.Kind == BKind.Trapper && g == G.Meat ? 10 : BaseTarget(g) : Math.Max(1, z.Want[i]); if (g is G.StreetLamp or G.GasLamp) target = 2; else if (g == G.Dynamo) target = 1; else if (g == G.Bulb) target = 30; var r = Math.Max(0, Free(b, g)) / target;
            var want = r < 0.8f ? Mx.Lerp(2.7f, 1f, r / 0.8f) : Mx.Lerp(1f, 0.6f, Mx.Sat((r - 0.8f) / 1.4f));
            if (b.Kind == BKind.Station) want = Goods.All[i].Import ? Math.Clamp(want, 1.3f, 1.9f) : 0.9f; else if (!makes) want = Math.Max(want, 1.15f);
            if (b.Kind == BKind.Trapper) want = Math.Min(want, 1.3f); /* two men with a mule take what they are offered */
            if (b.Kind == BKind.Junk && UnderCounter(g)) want = Math.Max(want, 1.35f); // the price of not being asked
            var floor = z.Cost[i] * (makes ? 1.08f : 1.15f) / Goods.All[i].Price; if (r < 1.5f) want = Math.Max(want, floor);
            want *= (1 + Scare[i] * 0.95f) * Worry(g); if (Goods.All[i].Meals > 0 && T(b.Town) is { } tw && Day < tw.CheapTill && b.Kind is BKind.Store or BKind.Bakery) want = Math.Min(want, 1.05f); z.Mult[i] += (want - z.Mult[i]) * (Scare[i] > 0.3f || want < z.Mult[i] * 0.6f ? 0.09f : 0.035f);
        }
        OrderStock(b, hour);
    }

    void HourTrade(int hour)
    {
        if (hour % 6 == 2) ShipPrizes();
        for (var i = 0; i < Goods.N; i++) Unmet[i] = _unmetNext[i];
        // give up on orders nobody has collected for days
        StrayLoads(); if (hour % 6 == 3) ClearWagons(); for (var i = 0; i < Hauls.Count; i++) { var h = Hauls[i]; if (h.State == HaulState.Waiting && Time - h.Made > 1440 * 3) CancelHaul(h); }
        Hauls.RemoveAll(h => h.State is HaulState.Done or HaulState.Lost && Time - h.Made > 2880);
    }

    /// <summary>What a thing goes for in this town: the cheapest open seller here, or the ordinary price marked up for carriage.</summary>
    public long PriceIn(int town, G g)
    {
        long best = long.MaxValue, any = long.MaxValue;
        foreach (var b in Buildings) { if (b.Biz == null || !Open(b) || !(Produces(b, g) || Stocks(b, g) || b.Kind == BKind.Station && Goods.Of(g).Import)) continue; var a = Ask(b, g); if (Free(b, g) <= 0) a = (long)(a * 1.15f); if (b.Town == town) best = Math.Min(best, a); else any = Math.Min(any, a * 5 / 4); }
        return best != long.MaxValue ? best : any != long.MaxValue ? any : Goods.Of(g).Price * 2;
    }

    (Building b, long unit) Supplier(Building buyer, Vector2 at, G g, int qty)
    {
        Building best = null; var bc = float.MaxValue; long unit = 0;
        foreach (var s in Buildings)
        {
            if (s == buyer || s.Biz == null || !Open(s) || Spare(s, g) <= 0 || !Local(s.Center, at)) continue; if (buyer?.Kind == BKind.Station && Free(s, g) < BaseTarget(g) * 1.3f && g is not (G.Gold or G.GoldDust or G.Hide or G.Leather)) continue;
            if (Garb.Is(g) && buyer?.Biz != null && s.Kind is BKind.Tailor or BKind.Leather && Free(s, g) <= 3) continue; /* the last few stay in the window */ var w = Wholesale(s, g); if (!w && !(Stocks(s, g) && buyer?.Kind is not (BKind.Store or BKind.Station))) continue;
            if (buyer?.Kind == BKind.Station && s.Kind == BKind.Station) continue;
            var a = Ask(s, g); if (!w) a = a * 11 / 10; var d = Vector2.Distance(s.Center, at); var c = a + Goods.Of(g).Weight * d * 0.0009f + (d > LocalHaul ? a * 0.08f + 25f / Math.Max(1, Math.Min(qty, Free(s, g))) : 0); /* a wagon costs the same to hitch up for one sack */ if (Free(s, g) < Math.Min(qty, 3)) c *= 1.3f;
            if (c < bc) { bc = c; best = s; unit = a; }
        }
        return (best, unit);
    }

    /// <summary>What a place will part with. A farm keeps the hay its own animals need.</summary>
    int Spare(Building s, G g) => Free(s, g) - (g == G.Hay && s.Kind == BKind.Farm ? HayNeed(s) : 0);

    void OrderStock(Building b, int hour)
    {
        var z = b.Biz;
        for (var i = 0; i < Goods.N; i++)
        {
            var g = (G)i; var want = z.Want[i]; if (want <= 0) continue;
            var have = Free(b, g) + z.Coming[i]; var lack = want - have; if (lack <= want * 0.3f && have > 0) continue; if (lack <= 0) continue;
            if (b.Kind == BKind.Station && Goods.Of(g).Import) { _unmetNext[i] += 0; continue; } // the depot is filled by train
            var (s, unit) = Supplier(b, b.Center, g, lack);
            if (s == null) { if (g != G.GoldDust) _unmetNext[i] += lack; continue; }
            if (b.Kind == BKind.Station && unit > Goods.Of(g).Price * 0.97f) continue;
            if (unit > Goods.Of(g).Price * 3.2f && g is not (G.Coal or G.IronOre or G.Flour)) { _unmetNext[i] += lack / 2; continue; }
            var qty = Math.Min(lack, Spare(s, g)); var far = Vector2.Distance(s.Center, b.Center) > LocalHaul; var cap = (int)((far ? 900 : 170) / Goods.Of(g).Weight); qty = Math.Min(qty, Math.Max(1, cap));
            var purse = b.Biz.Owner == -1 ? (T(b.Town)?.Treasury ?? 0) / 2 : (long)(z.Till * 0.55f); if (unit * qty > purse) qty = (int)(purse / Math.Max(1, unit)); if (qty <= 0) { _unmetNext[i] += lack; continue; }
            if (qty < lack) _unmetNext[i] += (lack - qty) / 2;
            PlaceOrder(b, s, g, qty, unit, far, null);
        }
    }

    public Haul PlaceOrder(Building to, Building s, G g, int qty, long unit, bool far, Project p)
    {
        var d = Vector2.Distance(s.Center, to.Center); long fee = far ? 25 + (long)(Goods.Of(g).Weight * qty * d * 0.00075f) : 6 + (long)(Goods.Of(g).Weight * qty * 0.06f), pay = unit * qty;
        if (p != null) { if (p.Budget < pay + fee) { qty = (int)((p.Budget - fee) / Math.Max(1, unit)); if (qty <= 0) return null; pay = unit * qty; } p.Budget -= pay + fee; }
        else if (to.Biz.Owner == -1 && T(to.Town) is { } t) { if (t.Treasury < pay + fee) return null; t.Treasury -= pay + fee; if (to.Done) t.Ran += pay + fee; }
        else { if (to.Biz.Till < pay + fee) return null; to.Biz.Till -= pay + fee; to.Biz.Out += pay + fee; to.Biz.Coming[(int)g] += qty; }
        if (p == null && to.Biz.Owner == -1) to.Biz.Coming[(int)g] += qty;
        Earn(s, pay); s.Biz.Reserved[(int)g] += qty;
        if (to.Biz != null) { ref var c = ref to.Biz.Cost[(int)g]; var each = (pay + fee) / (float)qty; c = c <= 0 ? each : Mx.Lerp(c, each, 0.35f); }
        var h = new Haul { Id = _haulSeq++, Good = g, Qty = qty, From = s.Id, To = to.Id, Paid = pay, Fee = fee, Made = Time, Far = far }; Hauls.Add(h); return h;
    }
    int _haulSeq = 1; public int HaulSeq { get => _haulSeq; set => _haulSeq = value; }
    public Haul HaulBy(int id) { foreach (var h in Hauls) if (h.Id == id) return h; return null; }

    void Earn(Building b, long c) { b.Biz.Till += c; b.Biz.In += c; }

    void CancelHaul(Haul h)
    {
        Building f = B(h.From), t = B(h.To); h.State = HaulState.Lost; if (h.Carrier >= 0) { h.Carrier = -1; }
        f.Biz.Reserved[(int)h.Good] = Math.Max(0, f.Biz.Reserved[(int)h.Good] - h.Qty); ClearComing(h);
        var back = Math.Min(h.Paid, f.Biz.Till); f.Biz.Till -= back; back += h.Fee; h.Fee = 0; Refund(t, back);
    }
    void Refund(Building t, long c) { if (t.Site >= 0 && !Projects[t.Site].Done) Projects[t.Site].Budget += c; else if (t.Biz != null && t.Biz.Owner != -1) t.Biz.Till += c; else if (T(t.Town) is { } tn) tn.Treasury += c; else Ledger.MoneyOut += c; }
    int SiteFor(Building t, G g) => t.Project >= 0 ? t.Project : t.Harm is { Mend: >= 0 } m && Projects[m.Mend].Need[(int)g] > 0 ? m.Mend : -1;
    void ClearComing(Haul h) { var t = B(h.To); if (SiteFor(t, h.Good) is >= 0 and var s) _coming[(s, (int)h.Good)] = Math.Max(0, _coming.GetValueOrDefault((s, (int)h.Good)) - h.Qty); else if (t.Biz != null) t.Biz.Coming[(int)h.Good] = Math.Max(0, t.Biz.Coming[(int)h.Good] - h.Qty); }
    [JsonIgnore] readonly Dictionary<(int, int), int> _coming = new();

    /// <summary>The carrier picks the goods up at the supplier.</summary>
    public bool TakeCargo(Haul h, int[] into)
    {
        var f = B(h.From); if (h.State is HaulState.Done or HaulState.Lost or HaulState.Carried) return false; f.Biz.Reserved[(int)h.Good] = Math.Max(0, f.Biz.Reserved[(int)h.Good] - h.Qty);
        var n = Move(f.Stock, into, h.Good, h.Qty); if (n == 0) { h.State = HaulState.Lost; ClearComing(h); Refund(B(h.To), h.Fee); h.Fee = 0; return false; }
        if (n < h.Qty) { ClearComing(h); h.Qty = n; AddComing(h); }
        h.State = HaulState.Carried; return true;
    }
    void AddComing(Haul h) { var t = B(h.To); if (SiteFor(t, h.Good) is >= 0 and var s) _coming[(s, (int)h.Good)] = _coming.GetValueOrDefault((s, (int)h.Good)) + h.Qty; else if (t.Biz != null) t.Biz.Coming[(int)h.Good] += h.Qty; }

    /// <summary>The carrier hands the goods over. Returns the fee earned.</summary>
    public long GiveCargo(Haul h, int[] from)
    {
        if (h.State != HaulState.Carried) return 0; var t = B(h.To); ClearComing(h); Move(from, t.Stock, h.Good, h.Qty); h.State = HaulState.Done; t.MeshVersion++; var fee = h.Fee; h.Fee = 0; return fee;
    }
    /// <summary>The cargo never arrived: stolen, or the carrier is dead.</summary>
    void LoseHaul(Haul h) { if (h.State is HaulState.Done or HaulState.Lost) return; if (h.State != HaulState.Carried) { CancelHaul(h); return; } ClearComing(h); h.State = HaulState.Lost; Refund(B(h.To), h.Fee); h.Fee = 0; }

    // ------------------------------------------------------------------ making things

    /// <summary>A worker puts in some minutes at the bench. Returns the pose that suits what they are doing.</summary>
    bool Ordered(Building b, G g) { foreach (var s in _seats) foreach (var x in s.Me.Orders) if (x.B == b.Id && x.Good == g && !x.Ready) return true; return false; }
    void Produce(Building b, Person w, float minutes)
    {
        var rs = b.Spec.Recipes; if (rs.Length == 0) return; if (Shell.Cave(b.Kind) && Shoring(b, w, minutes)) return; var z = b.Biz; if (Bakes(b) && !b.Burns) { minutes *= 0.3f; } // with a cold oven there is little to do but scrape up kindling
        var r = rs[Math.Clamp(z.RecipeI, 0, rs.Length - 1)];
        if (z.Progress <= 0)
        {
            var pick = -1; var worst = 1f;
            for (var i = 0; i < rs.Length; i++)
            {
                var o = rs[i].Out[0].Good; var can = true; var blast = false; foreach (var q in rs[i].In) { if (q.Good == G.Charge) blast = true; if (Free(b, q.Good) < q.N + (q.Good == G.Charge ? 2 : 0)) { can = false; break; } } if (!can) continue;
                if (z.Reserve <= 0) continue; var t = TargetOut(o); if (t <= 0) continue; var ratio = Free(b, o) / (float)t; if (Ordered(b, o)) ratio = -1; if (blast && ratio > 0.4f) continue; /* powder is dear: only when they are behind */ if (ratio < worst || blast && ratio <= worst) { worst = ratio; pick = i; }
            }
            if (pick < 0) { w.Doing = z.Reserve <= 0 ? "staring at a worked-out seam" : "waiting on materials"; return; }
            z.RecipeI = pick; r = rs[pick];
        }
        var skill = w.Skill[(int)w.Calling]; var slot = z.Slots.Find(s => s.Worker == w.Id); if (slot != null) skill = w.Skill[(int)slot.Trade];
        z.Progress += minutes * (0.65f + skill * 0.7f) * (b.Stock[(int)G.Tools] > 0 || !NeedsTools(b.Kind) ? 1 : 0.45f); w.Doing = r.Verb;
        if (slot != null) w.Skill[(int)slot.Trade] = Math.Min(1, w.Skill[(int)slot.Trade] + minutes * 0.0000045f); b.Smoke = Math.Min(1, b.Smoke + 0.02f); if (Smelts(b)) { b.Burns = true; b.Fuel = Math.Max(b.Fuel, 14); }
        if (NeedsTools(b.Kind)) { z.ToolWear += minutes / 5200f; if (z.ToolWear >= 1) { z.ToolWear = 0; Use(b.Stock, G.Tools, 1); } }
        if (z.Progress < r.Minutes) return;
        foreach (var q in r.In) if (Free(b, q.Good) < q.N) { z.Progress = 0; return; }
        z.Progress = 0; float cost = (slot?.Wage ?? 150) / 540f * r.Minutes;
        foreach (var q in r.In) { Use(b.Stock, q.Good, q.N); cost += q.N * (z.Cost[(int)q.Good] > 0 ? z.Cost[(int)q.Good] : Goods.Of(q.Good).Price); }
        foreach (var q in r.Out) { Make(b.Stock, q.Good, q.N); ref var c = ref z.Cost[(int)q.Good]; c = c <= 0 ? cost / q.N : Mx.Lerp(c, cost / q.N, 0.2f); if (z.Reserve < int.MaxValue) z.Reserve -= q.N; }
        if (Shell.Cave(b.Kind) && r.In.Length > 0) Shotfired(b, w); if (z.Reserve <= 0 && !z.Closed) { Happen(Ev.Closed, $"The {z.Name} is worked out. There is nothing left down there.", 0.7f, b.Center.X, b.Center.Y, place: b.Id, town: b.Town); }
    }

    // ------------------------------------------------------------------ selling to people

    /// <summary>Sells from a shop over the counter. Returns how many changed hands.</summary>
    public int Sell(Building b, Person to, G g, int n)
    {
        if (b.Biz == null) return 0; n = Math.Min(n, Math.Max(0, Free(b, g))); if (to.IsPlayer) n = Math.Min(n, Room(g)); var u = Ask(b, g); n = (int)Math.Min(n, to.Money / Math.Max(1, u)); if (n <= 0) return 0;
        to.Money -= u * n; Earn(b, u * n); Move(b.Stock, to.Inv, g, n); return n;
    }
    /// <summary>What a shop will pay the public for something brought in over the counter.</summary>
    public long Bid(Building b, G g)
    {
        var z = b.Biz; if (z == null) return 0; if (Goods.IsPrize(g)) return b.Kind == BKind.Junk ? (long)Goods.Of(g).Price * 45 / 100 : 0; /* nobody else buys a watch without asking whose it was */ if (g == G.GoldDust) return b.Kind == BKind.Store ? Goods.Of(g).Price * 17 / 20 : 0; /* weighed on the counter */ var uses = z.Want[(int)g] > 0 || Stocks(b, g); if (!uses && b.Kind != BKind.Store) return 0;
        var full = b.Stock[(int)g] > Math.Max(4, z.Want[(int)g] * 1.6f); return (long)(Goods.Of(g).Price * Math.Clamp(z.Mult[(int)g] <= 0 ? 1 : z.Mult[(int)g], 0.6f, 2f) * (uses ? full ? 0.35f : 0.68f : 0.4f));
    }
    public int BuyFrom(Building b, Person from, G g, int n)
    {
        var u = Bid(b, g); if (u <= 0) return 0; n = Math.Min(n, from.Inv[(int)g]); n = (int)Math.Min(n, b.Biz.Till / u); if (n <= 0) return 0;
        b.Biz.Till -= u * n; b.Biz.Out += u * n; from.Money += u * n; Move(from.Inv, b.Stock, g, n); ref var c = ref b.Biz.Cost[(int)g]; c = c <= 0 ? u : Mx.Lerp(c, u, 0.2f); return n;
    }

    // ------------------------------------------------------------------ wages, hiring, failure

    void Payday()
    {
        foreach (var b in Buildings)
        {
            if (b.Biz == null || !b.Done || b.Biz.Closed) continue; var z = b.Biz; var t = T(b.Town); var unpaid = false;
            foreach (var s in z.Slots)
            {
                if (P(s.Worker) is not { Alive: true } w || w.IsPlayer || w.JailUntil > Time) continue; if (w.Id == z.Owner) continue;
                if (z.Owner == -1 && t != null) { var pay = Math.Min(s.Wage, t.Treasury); t.Treasury -= pay; t.Ran += pay; w.Money += pay; if (pay < s.Wage) unpaid = true; w.DaysUnpaid = pay < s.Wage ? w.DaysUnpaid + 1 : 0; continue; }
                if (z.Till < s.Wage && z.Owner == -2) { var put = s.Wage * 3 - z.Till; z.Till += put; Ledger.MoneyIn += put; }
                if (z.Till >= s.Wage) { z.Till -= s.Wage; z.Out += s.Wage; w.Money += s.Wage; w.DaysUnpaid = 0; } else { unpaid = true; w.DaysUnpaid++; }
                if (w.DaysUnpaid > 4) { Quit(w); Say(w, "I don't work for free!"); }
            }
            if (z.Owner >= 0 && P(z.Owner) is { Alive: true } o)
            {
                long keep = 5000 + z.Slots.Sum(s => s.Wage) * 8 + StockCost(b) / 3;
                if (z.Till > keep) { var d = (z.Till - keep) * 3 / 10; z.Till -= d; o.Money += d; } else if (unpaid && o.Money > 4000) { var d = o.Money / 3; o.Money -= d; z.Till += d; } else if (!o.IsPlayer && o.Money < 200 && z.Till > 800) { z.Till -= 150; o.Money += 150; }
            }
            else if (z.Owner == -2 && z.Till > 60000) { var d = (z.Till - 60000) / 4; z.Till -= d; Ledger.MoneyOut += d; }
            else if (z.Owner == -1 && z.Till > 0 && t != null) { t.Treasury += z.Till; t.Took += z.Till; z.Till = 0; }
            if (t != null && z.Owner != -1) { var tax = Math.Min(z.Till, z.In * t.Levy / 100 + (t.Levy > 0 ? 10 : 0)); z.Till -= tax; t.Treasury += tax; t.Took += tax; }
            z.BadDays = unpaid ? z.BadDays + 1 : 0; z.LastIn = z.In; z.LastOut = z.Out; z.In = z.Out = 0;
            if (z.BadDays > 6 && z.Owner != -1) CloseBiz(b, "could not pay its hands");
        }
    }
    /// <summary>A household keeps one purse: what one brings in, the others at home can spend.</summary>
    void ShareOut()
    {
        foreach (var p in People)
        {
            if (!p.Alive || p.IsPlayer || p.Gang >= 0) continue;
            if (P(p.Spouse) is { Alive: true, IsPlayer: false } s && s.Id > p.Id) { var sum = p.Money + s.Money; p.Money = sum / 2; s.Money = sum - p.Money; }
            if (p.Adult(Day) && p.Money < 60 && p.Home >= 0) foreach (var id in B(p.Home).Folk) if (P(id) is { Alive: true, IsPlayer: false } q && q != p && q.Money > 400 && (q.Last == p.Last || q.LikeOf(p.Id) > 0.4f)) { q.Money -= 100; p.Money += 100; break; }
        }
    }
    long StockCost(Building b) { long c = 0; for (var i = 0; i < Goods.N; i++) c += (long)b.Biz.Want[i] * Goods.All[i].Price; return c; }

    public void CloseBiz(Building b, string why)
    {
        var z = b.Biz; if (z.Closed) return; z.Closed = true; z.ClosedDay = Day; b.ForSale = true; foreach (var s in z.Slots) { if (P(s.Worker) is { } w) { w.Job = -1; w.Plan.Clear(); } s.Worker = -1; } b.MeshVersion++;
        if (P(z.Owner) is { Alive: true } o) { o.Money += z.Till; z.Till = 0; }
        Happen(Ev.Closed, $"{z.Name} in {T(b.Town)?.Name ?? "the territory"} has shut its doors. It {why}.", 0.5f, b.Center.X, b.Center.Y, place: b.Id, town: b.Town);
    }

    public void Quit(Person p) { if (B(p.Job)?.Biz is { } z) foreach (var s in z.Slots) if (s.Worker == p.Id) { s.Worker = -1; s.VacantDay = Day; s.Advertised = false; } p.Job = -1; p.DaysUnpaid = 0; p.Plan.Clear(); }
    public void Hire(Building b, Slot s, Person p) { if (p.Job >= 0) Quit(p); s.Worker = p.Id; p.Job = b.Id; p.DaysJobless = 0; s.Advertised = false; p.Plan.Clear(); if (s.Trade == Trade.Mayor && T(b.Town) is { } t) t.Mayor = p.Id; }
    public Slot SlotOf(Person p) => B(p.Job)?.Biz?.Slots.Find(s => s.Worker == p.Id);

    void DayTradeSteps() { for (var k = 0; k < Buildings.Count; k += 12) { var from = k; Later("hiring", () => { for (var i = from; i < Math.Min(from + 12, Buildings.Count); i++) Staff(Buildings[i]); }); } Later("day trade", DayTrade); foreach (var town in Towns.ToList()) Later("invest", () => Invest(town)); Later("shortages", Shortages); }
    void Staff(Building b)
    {
        if (b.Biz == null || !b.Done) return; var z = b.Biz;
        if (z.Closed) { Revive(b); return; }
        // a dead or departed owner leaves the business to family, then to the best hand, then to auction
        if (z.Owner >= 0 && P(z.Owner) is { } own && !own.Alive) Inherit(b, own);
        foreach (var s in z.Slots)
        {
            if (P(s.Worker) is { Alive: true }) { if (s.Wage > BaseWage(b, s) && R.Chance(0.1f)) s.Wage -= 5; continue; }
            if (s.Worker >= 0) { s.Worker = -1; s.VacantDay = Day; }
            Person best = null; var bs = float.MinValue;
            foreach (var p in People)
            {
                if (!p.Alive || p.IsPlayer || p.Job >= 0 || p.Gang >= 0 || p.Town != b.Town || p.JailUntil > Time || !p.Adult(Day) || p.Age(Day) > 72) continue; if (OwnsOpenBiz(p)) continue;
                if (p.Skill[(int)s.Trade] < s.MinSkill * 0.8f) continue; if (s.Trade == Trade.Lawman && (p.Honest < 0.35f || p.Bounty > 0)) continue;
                var sc = p.Skill[(int)s.Trade] + p.Money * -0.000005f + (p.Calling == s.Trade ? 0.5f : 0) + R.F(0, 0.1f); if (sc > bs && CanWalk(B(p.Home), b)) { bs = sc; best = p; }
            }
            if (best != null) { Hire(b, s, best); continue; }
            if (s.Wage < BaseWage(b, s) * 17 / 10 && Day > s.VacantDay) s.Wage += 10;
            if (Day - s.VacantDay >= 1) s.Advertised = true; // word goes out by wire; someone may come on a later train
        }
    }

    void DayTrade()
    {
        for (var i = 0; i < Goods.N; i++) if (Scare[i] > 0) { Scare[i] *= Makers((G)i) > 0 ? 0.55f : 0.93f; if (Scare[i] < 0.05f) Scare[i] = 0; }
    }
    /// <summary>Notes real shortages once, when they begin and when they end.</summary>
    void Shortages()
    {
        for (var i = 0; i < Goods.N; i++)
        {
            var g = (G)i; if (g is G.StreetLamp or G.GasLamp or G.Bulb or G.Dynamo or G.Automobile or G.Newspaper or G.Saddle or G.Luxury or G.Knife or G.Herbs or G.Paper or G.Dynamite or G.Charge or G.Wire or G.Blaster or G.Throw or G.Broadaxe or G.Wool or G.Milk or G.Eggs or G.Matches || Goods.IsPrize(g)) continue; var hot = 0f; var n = 0;
            foreach (var b in Buildings) if (b.Biz != null && Open(b) && (Produces(b, g) || Stocks(b, g))) { hot += b.Biz.Mult[i]; n++; }
            if (n == 0) continue; hot /= n;
            if (hot > 1.75f && ShortSince[i] < 0) { ShortSince[i] = Day; Happen(Ev.Shortage, $"{Goods.Name(g)} {(Plural(g) ? "are" : "is")} running short across the territory. Prices have climbed to {Goods.Money((long)(Goods.Of(g).Price * hot))}.", 0.6f, S / 2f, S / 2f, town: -1, amount: i); }
            else if (hot < 1.25f && ShortSince[i] >= 0) { ShortSince[i] = -1; Happen(Ev.Glut, $"{Goods.Name(g)} can be had again at an honest price.", 0.25f, S / 2f, S / 2f, town: -1, amount: i); }
        }
    }
    /// <summary>How many living, hired hands in the whole territory can make this.</summary>
    int Makers(G g) { var n = 0; foreach (var b in Buildings) if (b.Biz != null && Open(b) && Produces(b, g)) foreach (var s in b.Biz.Slots) if (P(s.Worker) is { Alive: true }) n++; return n; }
    /// <summary>When the last maker of something dies, whoever still has any on the shelf knows what it is worth.</summary>
    void Frighten(Person dead)
    {
        var b = B(dead.Job); if (b?.Biz == null) return; List<string> l = null; foreach (var r in b.Spec.Recipes) { var g = r.Out[0].Good; if (g is G.StreetLamp or G.GasLamp or G.Bulb or G.Dynamo or G.Newspaper || Scare[(int)g] > 0.5f || Makers(g) > 0) continue; Scare[(int)g] = 1; if (ShortSince[(int)g] < 0) ShortSince[(int)g] = Day; (l ??= new()).Add(Goods.Name(g).ToLowerInvariant()); }
        if (l != null) Happen(Ev.Shortage, $"With {dead.Name} dead there is nobody left in the territory who makes {string.Join(", ", l.Take(4))}. Those who have any are holding out for more.", 0.75f, dead.X, dead.Y, whom: dead.Id, place: b.Id, amount: (int)b.Spec.Recipes[0].Out[0].Good);
    }
    static bool Plural(G g) => Goods.Name(g).EndsWith('s') && g is not G.Glass;
    static int BaseWage(Building b, Slot s) { foreach (var j in b.Spec.Jobs) if (j.t == s.Trade) return j.wage * Pay / 100; return 100; }
    const int Pay = 66; // the wage table is written for skilled men in good years
    public bool OwnsOpenBiz(Person p) { foreach (var b in Buildings) if (b.Biz != null && b.Biz.Owner == p.Id && !b.Biz.Closed) return true; return false; }

    void Inherit(Building b, Person dead)
    {
        var z = b.Biz; Person heir = null;
        foreach (var id in new[] { dead.Spouse }.Concat(dead.Kids)) if (P(id) is { Alive: true } k && k.Adult(Day)) { heir = k; break; }
        if (heir != null) { z.Owner = heir.Id; b.Owner = b.Owner == dead.Id ? heir.Id : b.Owner; Happen(Ev.Trade, $"{heir.Name} has taken over {z.Name} after the death of {dead.Name}.", 0.45f, b.Center.X, b.Center.Y, heir.Id, place: b.Id, town: b.Town); return; }
        Person hand = null; foreach (var s in z.Slots) if (P(s.Worker) is { Alive: true } w && (hand == null || w.Ambition > hand.Ambition)) hand = w;
        if (hand != null) { z.Owner = hand.Id; Happen(Ev.Trade, $"{hand.Name}, who worked there, has taken on {z.Name}.", 0.4f, b.Center.X, b.Center.Y, hand.Id, place: b.Id, town: b.Town); return; }
        CloseBiz(b, "has no one left to run it");
    }

    /// <summary>A shut business is worth money to someone with savings and nerve, if the town still has a use for it.</summary>
    void Revive(Building b)
    {
        if (Day - b.Biz.ClosedDay < 2 || b.Biz.Reserve <= 0 || !R.Chance(0.3f)) return; Person best = null; var bs = 0f;
        foreach (var p in People) { if (!p.Alive || p.IsPlayer || p.Gang >= 0 || !p.Adult(Day) || p.Town != b.Town || p.Money < 9000) continue; var s = p.Ambition + p.Money * 0.0000008f + (b.Spec.Jobs.Length > 0 && p.Calling == b.Spec.Jobs[0].t ? 0.8f : 0); if (s > bs) { bs = s; best = p; } }
        if (best == null) return; var z = b.Biz; var cost = Math.Min(best.Money / 4, 8000); var put = Math.Min((best.Money - cost) / 2, 30000); best.Money -= cost + put; if (P(z.Owner) is { Alive: true } o) o.Money += cost; else if (T(b.Town) is { } t) t.Treasury += cost; else Ledger.MoneyOut += cost;
        z.Till += put; z.Owner = best.Id; z.Closed = false; z.BadDays = 0; b.ForSale = false; b.Owner = best.Id; b.MeshVersion++; z.Name = Namer.Biz(R, b.Kind, best, T(b.Town)); b.Sign = z.Name; foreach (var s in z.Slots) { s.VacantDay = Day; }
        Happen(Ev.Opened, $"{best.Name} has bought the shuttered {b.Spec.Name.ToLowerInvariant()} in {T(b.Town)?.Name} and opened {z.Name}.", 0.45f, b.Center.X, b.Center.Y, best.Id, place: b.Id, town: b.Town);
    }

    // ------------------------------------------------------------------ building

    public Project StartProject(Building b, int payer, long budget, string why, bool player = false)
    {
        var p = new Project { Id = Projects.Count, Building = b.Id, Town = b.Town, Labor = b.Spec.Labor * 60, Payer = payer, Budget = budget, Started = Day, Why = why, Player = player };
        foreach (var q in b.Spec.Cost) p.Need[(int)q.Good] = q.N; b.Project = p.Id; Projects.Add(p); StampBuilding(b); b.MeshVersion++;
        // whoever was standing, or sleeping, where the walls go up steps aside
        foreach (var q in PeopleNear(b.Center.X, b.Center.Y, MathF.Max(b.WX, b.WY)).ToList()) if (q.Alive && q.In < 0 && b.Contains(q.X, q.Y, 0.3f)) { int x = (int)q.X, y = (int)q.Y; if (!NearestOpen(ref x, ref y, 16)) continue; q.X = q.LastX = x + 0.5f; q.Y = q.LastY = y + 0.5f; q.Path = null; if (!q.IsPlayer && q.Pose == Pose.Sleep) { q.Plan.Clear(); q.Pose = Pose.Stand; q.NextThink = Time; } }
        if (T(b.Town) is { Founder: >= 0 } camp) PitchTents(camp); return p;
    }
    public long EstimateCost(BKind k, int town, Tier tier = Tier.Plain) { long c = 0; var s = Specs.Of(k, tier); foreach (var q in s.Cost) c += PriceIn(town, q.Good) * q.N; return c * 125 / 100 + (long)(s.Labor * HandRate * 60); }

    void OrderMaterials(Project p)
    {
        var b = B(p.Building); if (p.Player && p.Budget <= 0) return; p.Bare = 0; var fresh = T(p.Town) is { Founder: >= 0 };
        for (var i = 0; i < Goods.N; i++)
        {
            if (p.Need[i] <= 0) continue; var lack = p.Need[i] - p.Used[i] - b.Stock[i] - _coming.GetValueOrDefault((p.Id, i)); if (lack <= 0) continue; var g = (G)i;
            if (fresh && g is G.Glass or G.Nails && T(p.Town).Crate is { } crate && crate[i] > 0) { p.Bare |= g == G.Glass ? 4 : 8; lack -= crate[i]; if (lack <= 0) continue; } var (s, unit) = Supplier(null, b.Center, g, lack); if (g is G.Stone or G.Log && (s == null || fresh && Vector2.Distance(s.Center, b.Center) > 600) && (g == G.Stone || CampTree(b) != null)) { p.Bare |= g == G.Stone ? 1 : 2; continue; } if (s == null) { if (g != G.GoldDust) _unmetNext[i] += lack; continue; }
            var far = Vector2.Distance(s.Center, b.Center) > LocalHaul; var qty = Math.Min(Math.Min(lack, Free(s, g)), Math.Max(1, (int)((far ? 900 : 170) / Goods.Of(g).Weight))); if (qty < lack) _unmetNext[i] += lack - qty;
            if (PlaceOrder(b, s, g, qty, unit, far, p) is { } h) AddComing(h); else if (p.Budget < unit * 2 && !Ours(p.Payer)) TopUp(p);
        }
        /* Freight from far away can eat what was put by for the builders. Whoever pays adds to it, as long as they keep enough to live on. */
        if (!p.Player && !Ours(p.Payer) && p.Budget < 120 && p.LaborDone < p.Labor && !p.Short(b.Stock, 0.02f) && (p.Payer == -1 || P(p.Payer) is { Alive: true, Money: > 1200 })) TopUp(p);
    }
    void TopUp(Project p) { if (p.Payer == -1) { var t = T(p.Town); var x = Math.Min(t.Treasury / 2, 6000); t.Treasury -= x; p.Budget += x; } else if (P(p.Payer) is { Alive: true } o) { var x = Math.Min(o.Money / 2, 6000); o.Money -= x; p.Budget += x; } }

    /// <summary>What a builder's yard asks for a minute of one carpenter's time, in cents.</summary>
    public const float HandRate = 0.6f;

    /// <summary>Carpenters put in time on a site. Materials are used up as the work advances.</summary>
    public bool BuildWork(Project p, float minutes, Building yard)
    {
        var b = B(p.Building); if (p.Done) return false; if (p.Short(b.Stock)) return false; var before = p.Progress; p.LaborDone += minutes;
        if (yard?.Biz != null) { p.Owed += minutes * HandRate; var c = Math.Min(p.Budget, (long)p.Owed); if (p.Owed >= 1) p.Owed -= (long)p.Owed; p.Budget -= c; Earn(yard, c); }
        for (var i = 0; i < Goods.N; i++) { var due = (int)(p.Need[i] * p.Progress + 0.5f) - p.Used[i]; if (due > 0) { due = Math.Min(due, b.Stock[i]); if (Use(b.Stock, (G)i, due)) p.Used[i] += due; } }
        if (p.Why == "down") DownStep(p); else if (b.Harm != null && p.Why is "repair" or "clear") MendStep(p, before); if ((int)(before * 8) != (int)(p.Progress * 8)) b.MeshVersion++; if (p.LaborDone >= p.Labor) Finish(p); return true;
    }

    void Finish(Project p)
    { using var served = As(p.Payer);
        var b = B(p.Building); p.Done = true; if (p.Why == "down") { GiveBack(p); var what = b.Spec.Name.ToLowerInvariant(); var where = Vanish(b); if (p.Player) Toast($"The {what} is gone.{where}"); return; } if (p.Why is "repair" or "clear") { for (var i = 0; i < Goods.N; i++) { var d = Math.Min(p.Need[i] - p.Used[i], b.Stock[i]); if (d > 0) Use(b.Stock, (G)i, d); } MendDone(p); return; } b.Project = -1; b.BuiltDay = Day; b.Condition = 1; b.MeshVersion++;
        for (var i = 0; i < Goods.N; i++) { var d = Math.Min(p.Need[i] - p.Used[i], b.Stock[i]); if (d > 0) Use(b.Stock, (G)i, d); }
        if (p.Budget > 0) { if (p.Payer == -1) T(p.Town).Treasury += p.Budget; else if (P(p.Payer) is { Alive: true } o) { if (b.Biz != null) b.Biz.Till += p.Budget; else o.Money += p.Budget; } else Ledger.MoneyOut += p.Budget; p.Budget = 0; }
        if (b.Kind == BKind.Hideout && Outfit?.Hideout == b.Id) CampDone(b);
        var t = T(b.Town); if (b.Biz != null) { SetWants(b); foreach (var s in b.Biz.Slots) s.VacantDay = Day; if (P(b.Biz.Owner) is { Alive: true, IsPlayer: false, Job: < 0 } ow && b.Biz.Slots.Count > 0) Hire(b, b.Biz.Slots[0], ow); }
        else if (P(b.Owner) is { Alive: true } own && !own.IsPlayer && b.Kind != BKind.Tenement) MoveIn(own, b);
        Happen(b.Biz != null ? Ev.Opened : Ev.Built, b.Biz != null ? $"{b.Biz.Name} has opened for business in {t?.Name}." : $"A new {b.Spec.Name.ToLowerInvariant()} stands finished in {t?.Name ?? "open country"}{(P(b.Owner) is { } x ? $", built for {x.Name}" : "")}.", b.Biz != null ? 0.55f : 0.3f, b.Center.X, b.Center.Y, b.Owner, place: b.Id, town: b.Town);
        if (p.Player) { Me.Built++; Toast($"Your {b.Spec.Name.ToLowerInvariant()} is finished."); if (b.Own is { Count: 0 }) Toast("It is bare boards inside. Furnish it with planks, nails and cloth, or with pieces from the carpenter's."); }
    }

    /// <summary>People with money look for something their town lacks. This is how new businesses start.</summary>
    /// <summary>Somebody in this town looks for a gap in its trade. Finding the plot and breaking ground come in the ticks after.</summary>
    void Invest(Town t)
    {
        {
            if (t.Founder >= 0 || Day - t.LastGrowDay < 4 || Projects.Count(p => !p.Done && p.Town == t.Id) >= 3) return;
            BKind? want = null; var score = 0.35f;
            void Try(BKind k, float s) { if (s > score && CountAll(t.Id, k) == 0 | s > 1.2f) { score = s; want = k; } }
            var pop = t.Pop; int N(BKind k) => CountAll(t.Id, k);
            Try(BKind.Bakery, N(BKind.Bakery) == 0 && pop > 34 ? 0.6f : 0); Try(BKind.Doctor, N(BKind.Doctor) == 0 && pop > 30 ? 0.7f : 0); Try(BKind.Tailor, pop > 55 ? 0.45f : 0); Try(BKind.Barber, N(BKind.Barber) == 0 && pop > 48 ? 0.62f : 0); Try(BKind.Saloon, N(BKind.Saloon) == 0 && pop > 14 ? 0.9f : pop / Math.Max(1f, N(BKind.Saloon)) > 85 ? 1.3f : 0); Try(BKind.Store, N(BKind.Store) == 0 ? 1.1f : pop / Math.Max(1f, N(BKind.Store)) > 100 ? 1.25f : 0);
            Try(BKind.Blacksmith, N(BKind.Blacksmith) == 0 && pop > 25 ? 0.65f : 0); Try(BKind.Boarding, t.Pop > 40 && Homeless(t.Id) > 4 && N(BKind.Boarding) < 3 ? 1.3f : 0); Try(BKind.Undertaker, pop > 45 ? 0.5f : 0); Try(BKind.Gunsmith, pop > 60 ? 0.48f : 0); Try(BKind.Leather, t.Kind == "cattle" ? 0.55f : 0); Try(BKind.Hotel, pop > 70 ? 0.4f : 0);
            // where there is one of a kind already, there is room for another beneath it, and in a rich town for one above it
            foreach (var (k, from) in Second) { if (N(k) == 0 || pop < from) continue; bool low = false, high = false; foreach (var b in Buildings) if (b.Kind == k && b.Town == t.Id && !b.Ruined) { low |= b.Tier == Tier.Poor; high |= b.Tier == Tier.Fine; } if (!low && Specs.Comes(k, Tier.Poor)) Try(k, 1.205f + from * 0.0001f); if (!high && Specs.Comes(k, Tier.Fine) && Rich(t)) Try(k, 1.215f + from * 0.0001f); }
            if (t.Kind is "mining" or "cattle") Try(BKind.Junk, pop > 18 && N(BKind.Junk) == 0 ? 1.22f : 0); /* sooner or later somebody sees the need */
            if (Unmet[(int)G.Plank] > 150 && t.Kind == "timber") Try(BKind.Sawmill, 1.21f); if (want is not { } kind) return;
            var tier = TierFor(t, kind, long.MaxValue); /* whether anybody can pay for it, comes next */ var cost = EstimateCost(kind, t.Id, tier); if (CountAll(t.Id, kind) == 0 && Specs.Comes(kind, Tier.Poor) && !People.Exists(p => p is { Alive: true, IsPlayer: false } && p.Gang < 0 && p.Town == t.Id && p.Money > cost * 5 / 4)) { tier = Tier.Poor; cost = EstimateCost(kind, t.Id, tier); } /* better a poor one than none */ Person inv = null; foreach (var p in People) if (p is { Alive: true, IsPlayer: false } && p.Gang < 0 && p.Town == t.Id && p.Adult(Day) && p.Money > cost * 5 / 4 && (inv == null || p.Ambition + (OwnsOpenBiz(p) ? 0 : 0.3f) > inv.Ambition + (OwnsOpenBiz(inv) ? 0 : 0.3f))) inv = p;
            var company = inv == null && t.Pop > 30 && R.Chance(0.16f); if (inv == null && !company) return; // now and then Eastern money steps in
            Later("invest, plot", () => { if ((kind == BKind.Junk ? FindOut(kind, t, 70, 170, OutOfSight(t), 3) : FindLot(t, kind, tier)) is { } lot) Later("invest, ground", () => BreakGround(t, kind, inv, cost, lot, tier)); });
        }
    }
    static readonly (BKind k, int from)[] Second = [(BKind.Saloon, 45), (BKind.Store, 55), (BKind.Boarding, 60), (BKind.Bakery, 75), (BKind.Tailor, 80), (BKind.Hotel, 100)];
    void BreakGround(Town t, BKind kind, Person inv, long cost, (int x, int y, int f) lot, Tier tier = Tier.Plain)
    {
        {
            var company = inv == null; if (!company && (!inv.Alive || inv.Money < cost)) return; var b = PlaceBuilding(kind, lot.x, lot.y, lot.f, t.Id, tier); long till = 9000;
            if (company) { Ledger.MoneyIn += cost + till; MakeBiz(b, NewName(kind, null, t, tier), -2, till); } else { till = Math.Min(inv.Money - cost, 20000); inv.Money -= cost + till; MakeBiz(b, NewName(kind, inv, t, tier), inv.Id, till); b.Owner = inv.Id; }
            StartProject(b, company ? -3 : inv.Id, cost, "business"); t.LastGrowDay = Day;
            Happen(Ev.Built, $"{(company ? "An Eastern company" : inv.Name)} has broken ground on {An(b.Spec.Name.ToLowerInvariant())} in {t.Name}.", 0.35f, b.Center.X, b.Center.Y, company ? -1 : inv.Id, place: b.Id, town: t.Id);
        }
    }
    public int CountAll(int town, BKind k) { var n = 0; foreach (var b in Buildings) if (b.Kind == k && b.Town == town && !b.Ruined) n++; return n; }
}
