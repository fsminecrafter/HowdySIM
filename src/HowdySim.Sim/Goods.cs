namespace HowdySim.Sim;

public enum G : byte
{
    Log, Stone, Clay, Sand, Coal, IronOre, CopperOre, GoldOre, Wheat, Corn, Vegetables, Cotton, Hay, Hide, Meat, Herbs,
    Plank, Brick, CutStone, Glass, Iron, Copper, Gold, Tools, Nails, Flour, Bread, Leather, Saddle, Cloth, Clothes, Whiskey,
    Revolver, Rifle, Shotgun, Ammo, Medicine, Furniture, Coffin, Newspaper,
    Canned, Coffee, Tobacco, Kerosene, Paper, Luxury, Dynamite, Knife, StreetLamp, Automobile,
    Wire, Blaster, Lumber, Derringer, Quick, Sharps, Pump,
    NineRev, Nine, Shells, Slugs, Heavy, Soft, Swift, Auto, Broom, Long, Snub, Carbine, Bolt, Trap, Sawn, Bandolier, Broad, Holster, Scope, Charge, Throw, Broadaxe, Silver, GoldWatch, Buckle, GoldBuckle, Hat, Jacket, Boots, Wool, Milk, Eggs, GasLamp, Bulb, Dynamo, Matches, Fish, GoldDust, Tackle, Pan, // new goods go here, just before the count; a save that knows fewer of them is widened when it is read
    Count,
}

public sealed record GoodInfo(G Id, string Name, int Price, float Weight, bool Import, bool Export, float Meals = 0, string Unit = "");

public static class Goods
{
    public const int N = (int)G.Count;
    /// <summary>Price is the ordinary price in cents. Import goods can be ordered from back East, export goods sell there.</summary>
    public static readonly GoodInfo[] All =
    [
        new(G.Log, "Logs", 34, 30, false, false, 0, "log"),
        new(G.Stone, "Rough stone", 8, 20, false, false),
        new(G.Clay, "Clay", 4, 10, false, false),
        new(G.Sand, "Sand", 3, 10, false, false),
        new(G.Coal, "Coal", 12, 10, true, true, 0, "sack"),
        new(G.IronOre, "Iron ore", 10, 15, false, false),
        new(G.CopperOre, "Copper ore", 14, 15, false, false),
        new(G.GoldOre, "Gold ore", 150, 12, false, false),
        new(G.Wheat, "Wheat", 6, 5, false, true, 0, "bushel"),
        new(G.Corn, "Corn", 5, 5, false, true, 0, "bushel"),
        new(G.Vegetables, "Vegetables", 9, 3, false, false, 1),
        new(G.Cotton, "Cotton", 12, 3, true, true),
        new(G.Hay, "Hay", 3, 4, false, false, 0, "bale"),
        new(G.Hide, "Hides", 90, 8, false, true),
        new(G.Meat, "Meat", 16, 3, false, false, 1.5f, "cut"),
        new(G.Herbs, "Herbs", 18, 0.5f, false, false),
        new(G.Plank, "Planks", 12, 6, true, true, 0, "board"),
        new(G.Brick, "Bricks", 4, 3, true, false),
        new(G.CutStone, "Cut stone", 8, 10, false, false),
        new(G.Glass, "Glass", 45, 5, true, false, 0, "pane"),
        new(G.Iron, "Steel", 65, 12, true, true, 0, "bar"),
        new(G.Copper, "Copper", 95, 12, true, true, 0, "bar"),
        new(G.Gold, "Gold", 1600, 6, false, true, 0, "bar"),
        new(G.Tools, "Tools", 110, 4, true, false),
        new(G.Nails, "Nails", 12, 1, true, false, 0, "box"),
        new(G.Flour, "Flour", 9, 4, true, false, 0, "sack"),
        new(G.Bread, "Bread", 11, 1, false, false, 1, "loaf"),
        new(G.Leather, "Leather", 135, 4, false, true),
        new(G.Saddle, "Saddle", 1400, 15, true, true),
        new(G.Cloth, "Cloth", 35, 2, true, false, 0, "bolt"),
        new(G.Clothes, "Clothes", 240, 2, true, false, 0, "suit"),
        new(G.Whiskey, "Whiskey", 45, 2, true, true, 0, "bottle"),
        new(G.Revolver, "Revolver", 1200, 2, true, false),
        new(G.Rifle, "Repeater rifle", 1800, 4, true, false),
        new(G.Shotgun, "Shotgun", 1500, 4, true, false),
        new(G.Ammo, "Repeater cartridges", 3, 0.05f, true, false, 0, "round"),
        new(G.Medicine, "Medicine", 100, 0.5f, true, false, 0, "tonic"),
        new(G.Furniture, "Furniture", 320, 20, true, false),
        new(G.Coffin, "Coffin", 450, 30, false, false),
        new(G.Newspaper, "Newspaper", 3, 0.2f, false, false),
        new(G.Canned, "Canned peaches", 15, 1, true, false, 1, "tin"),
        new(G.Coffee, "Coffee", 20, 1, true, false, 0, "pound"),
        new(G.Tobacco, "Tobacco", 15, 0.3f, true, false, 0, "pouch"),
        new(G.Kerosene, "Kerosene", 12, 3, true, false, 0, "can"),
        new(G.Paper, "Newsprint", 10, 2, true, false, 0, "ream"),
        new(G.Luxury, "Fine goods", 500, 2, true, false),
        new(G.Dynamite, "Dynamite", 60, 1, true, false, 0, "stick"),
        new(G.Knife, "Hunting knife", 150, 0.5f, true, false),
        new(G.StreetLamp, "Electric street lamp", 900, 40, false, false),
        new(G.Automobile, "Automobile", 125000, 600, true, false),
        new(G.Wire, "Copper wire", 35, 1, true, false, 0, "coil"),
        new(G.Blaster, "Blasting machine", 950, 4, true, false),
        new(G.Lumber, "Lumber", 50, 26, false, false, 0, "beam"),
        new(G.Derringer, "Pocket derringer", 650, 0.4f, true, false),
        new(G.Quick, "Double-action revolver", 1750, 1.8f, true, false),
        new(G.Sharps, "Buffalo rifle", 3200, 6, true, false),
        new(G.Pump, "Repeating shotgun", 2700, 4.5f, true, false),
        new(G.NineRev, "9mm revolver rounds", 3, 0.03f, true, false, 0, "round"),
        new(G.Nine, "9mm cartridges", 3, 0.03f, true, false, 0, "round"),
        new(G.Shells, "12 gauge shells", 5, 0.1f, true, false, 0, "shell"),
        new(G.Slugs, "12 gauge slugs", 8, 0.11f, true, false, 0, "shell"),
        new(G.Heavy, "Rifle cartridges", 6, 0.07f, true, false, 0, "round"),
        new(G.Soft, "9mm soft-nosed rounds", 5, 0.03f, true, false, 0, "round"),
        new(G.Swift, "High-velocity cartridges", 7, 0.05f, true, false, 0, "round"),
        new(G.Auto, "Self-loading pistol", 2900, 1.8f, true, false),
        new(G.Broom, "Broomhandle pistol", 3600, 2.4f, true, false),
        new(G.Long, "Long-barrelled revolver", 1900, 2.5f, true, false),
        new(G.Snub, "Pocket revolver", 900, 1, true, false),
        new(G.Carbine, "Saddle carbine", 1500, 3.2f, true, false),
        new(G.Bolt, "Bolt-action rifle", 3400, 4.4f, true, false),
        new(G.Trap, "Old army rifle", 900, 4.6f, true, false),
        new(G.Sawn, "Coach gun", 1100, 3, true, false),
        new(G.Bandolier, "Bandolier", 450, 1, true, false),
        new(G.Broad, "Broad bandolier", 1100, 2, true, false),
        new(G.Holster, "Second holster", 420, 0.7f, true, false),
        new(G.Scope, "Telescopic sight", 1200, 0.6f, true, false), new(G.Charge, "Mining charge", 180, 6, true, false),
        new(G.Throw, "Throwing knife", 70, 0.25f, true, false), new(G.Broadaxe, "Double-bitted axe", 340, 2.8f, true, false),
        new(G.Silver, "Silver watch", 1100, 0.12f, true, true), new(G.GoldWatch, "Gold watch", 5200, 0.14f, true, true), new(G.Buckle, "Silver belt buckle", 450, 0.2f, true, true), new(G.GoldBuckle, "Gold belt buckle", 2400, 0.25f, true, true),
        new(G.Hat, "Hat", 260, 0.4f, true, false), new(G.Jacket, "Coat", 620, 2, true, false), new(G.Boots, "Boots", 430, 1.4f, true, false, 0, "pair"),
        new(G.Wool, "Wool", 30, 3, false, true, 0, "fleece"), new(G.Milk, "Milk", 7, 2, false, false, 0.7f, "pail"), new(G.Eggs, "Eggs", 8, 0.6f, false, false, 0.8f, "dozen"),
        new(G.GasLamp, "Gas street lamp", 380, 30, true, false), new(G.Bulb, "Light bulbs", 22, 0.1f, true, false, 0, "bulb"), new(G.Dynamo, "Dynamo", 3200, 400, true, false), new(G.Matches, "Matches", 6, 0.05f, true, false, 0, "box"),
        new(G.Fish, "Fish", 9, 1.5f, false, false, 1.1f, "fish"), new(G.GoldDust, "Gold dust", 20, 0.02f, false, true, 0, "pinch"), new(G.Tackle, "Hook and line", 20, 0.1f, true, false), new(G.Pan, "Gold pan", 45, 1.2f, true, false),
    ];
    public static GoodInfo Of(G g) => All[(int)g];
    public static string Name(G g) => All[(int)g].Name;
    public static string Are(G g) { var n = Name(g); return n.EndsWith('s') && !n.EndsWith("ss") ? "are" : "is"; }
    public static readonly G[] Food = [G.Bread, G.Meat, G.Vegetables, G.Eggs, G.Milk, G.Fish, G.Canned];
    public static readonly G[] Guns = [G.Revolver, G.Rifle, G.Shotgun, G.Quick, G.Pump, G.Sharps, G.Derringer, G.Long, G.Snub, G.Auto, G.Broom, G.Carbine, G.Trap, G.Bolt, G.Sawn];
    public static readonly G[] Sidearms = [G.Revolver, G.Long, G.Quick, G.Snub, G.Derringer, G.Auto, G.Broom], Rifles = [G.Rifle, G.Carbine, G.Trap, G.Bolt, G.Sharps], Scatters = [G.Shotgun, G.Sawn, G.Pump];
    public static readonly G[] Rounds = [G.NineRev, G.Nine, G.Soft, G.Ammo, G.Heavy, G.Swift, G.Shells, G.Slugs];
    /// <summary>What people wear that is worth taking off them, the best last.</summary>
    public static readonly G[] Prizes = [G.Buckle, G.Silver, G.GoldBuckle, G.GoldWatch]; public static bool IsPrize(G g) => g is G.Buckle or G.Silver or G.GoldBuckle or G.GoldWatch;
    /// <summary>Anything with an axe head on it.</summary>
    public static bool Hews(G g) => g is G.Tools or G.Broadaxe;
    /// <summary>Things that are set down and go off later.</summary>
    public static bool IsBlast(G g) => g is G.Dynamite or G.Charge;
    public static bool IsGun(G g) => Armoury.Gun(g) != null; public static bool IsRound(G g) => Armoury.Load(g) != null; static bool On(G g, Rack r) => Armoury.Gun(g)?.Rack == r;
    public static bool IsSidearm(G g) => On(g, Rack.Side); public static bool IsRifle(G g) => On(g, Rack.Long); public static bool IsScatter(G g) => On(g, Rack.Scatter);
    public static string Money(long cents) => (cents < 0 ? "-" : "") + $"${Math.Abs(cents) / 100}.{Math.Abs(cents) % 100:00}";
}

public readonly record struct Qty(G Good, int N);

/// <summary>Something a workplace can make: what goes in, what comes out, and the minutes of labour it takes.</summary>
public sealed record Recipe(string Verb, Qty[] In, Qty[] Out, float Minutes)
{
    public static Recipe R(string verb, float min, (G g, int n)[] i, params (G g, int n)[] o) =>
        new(verb, i.Select(x => new Qty(x.g, x.n)).ToArray(), o.Select(x => new Qty(x.g, x.n)).ToArray(), min);
}

/// <summary>
/// The book-keeping that keeps the world honest. Every unit of every good enters through a source (dug, grown, made,
/// shipped in) and leaves through a sink (used, eaten, shipped out, ruined). The soak test checks the sums.
/// </summary>
public sealed class Ledger
{
    public long[] Initial = new long[Goods.N], Made = new long[Goods.N], Used = new long[Goods.N], Imported = new long[Goods.N], Exported = new long[Goods.N];
    public long MoneyInitial, MoneyIn, MoneyOut;
    public long Expected(int g) => Initial[g] + Made[g] + Imported[g] - Used[g] - Exported[g];
    public long ExpectedMoney => MoneyInitial + MoneyIn - MoneyOut;
}
