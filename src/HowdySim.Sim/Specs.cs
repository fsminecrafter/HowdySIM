namespace HowdySim.Sim;

public enum Walls : byte { Wood, Brick, Log, Stone, Adobe }
public enum Roof : byte { FalseFront, Gable, Hip, Flat, Shed }

public sealed record BSpec(BKind Kind, string Name, int W, int D, int Levels, Walls Walls, Roof Roof, (Trade t, int n, int wage, float skill)[] Jobs, int Open, int Close,
    Qty[] Cost, float Labor, Recipe[] Recipes, G[] Sells, int Beds = 0, bool Porch = true);

/// <summary>What every kind of building is made of, who it employs and what it makes or sells. Wages are cents a day.</summary>
public static class Specs
{
    static Qty[] C(params (G g, int n)[] q) => q.Select(x => new Qty(x.g, x.n)).ToArray();
    static Recipe R(string v, float m, (G, int)[] i, params (G, int)[] o) => Recipe.R(v, m, i, o);

    static readonly BSpec[] List =
    [
        new(BKind.House, "House", 9, 8, 1, Walls.Wood, Roof.Gable, [], 0, 24, C((G.Plank, 60), (G.Nails, 8), (G.Glass, 4), (G.Stone, 10)), 26, [], [], 4),
        new(BKind.TallHouse, "Two-storey house", 9, 9, 2, Walls.Wood, Roof.Gable, [], 0, 24, C((G.Plank, 100), (G.Nails, 14), (G.Glass, 8), (G.Stone, 14)), 44, [], [], 6),
        new(BKind.Cabin, "Cabin", 7, 6, 1, Walls.Log, Roof.Gable, [], 0, 24, C((G.Log, 24), (G.Nails, 3), (G.Glass, 1)), 18, [], [], 3),
        new(BKind.Shack, "Shack", 5, 5, 1, Walls.Wood, Roof.Shed, [], 0, 24, C((G.Plank, 20), (G.Nails, 3)), 8, [], [], 2, false),
        new(BKind.Mansion, "Mansion", 15, 12, 2, Walls.Brick, Roof.Hip, [], 0, 24, C((G.Brick, 300), (G.Plank, 120), (G.Glass, 20), (G.Nails, 20), (G.CutStone, 40)), 120, [], [], 6),
        new(BKind.Boarding, "Boarding house", 11, 14, 2, Walls.Wood, Roof.Gable, [(Trade.Hotelier, 1, 140, 0.1f)], 0, 24, C((G.Plank, 130), (G.Nails, 18), (G.Glass, 10), (G.Stone, 18)), 58, [], [], 12),
        new(BKind.Saloon, "Saloon", 12, 14, 2, Walls.Wood, Roof.FalseFront, [(Trade.Bartender, 2, 160, 0.1f), (Trade.Entertainer, 2, 140, 0)], 11, 25, C((G.Plank, 140), (G.Nails, 18), (G.Glass, 8), (G.Stone, 20)), 62, [], [G.Whiskey, G.Tobacco], 4),
        new(BKind.Store, "General store", 11, 12, 1, Walls.Wood, Roof.FalseFront, [(Trade.Shopkeeper, 2, 160, 0.1f)], 8, 19, C((G.Plank, 85), (G.Nails, 12), (G.Glass, 8), (G.Stone, 12)), 38, [],
            [G.Bread, G.Meat, G.Fish, G.Vegetables, G.Eggs, G.Milk, G.Canned, G.Flour, G.Coffee, G.Tobacco, G.Kerosene, G.Matches, G.Clothes, G.Hat, G.Jacket, G.Boots, G.Tools, G.NineRev, G.Nine, G.Ammo, G.Heavy, G.Shells, G.Medicine, G.Cloth, G.Knife, G.Nails, G.Plank, G.Furniture, G.Coal, G.Saddle, G.Dynamite, G.Wire, G.Blaster, G.Luxury, G.Silver, G.GoldWatch, G.Buckle, G.GoldBuckle, G.Tackle, G.Pan]),
        new(BKind.Hotel, "Hotel", 14, 13, 3, Walls.Brick, Roof.Flat, [(Trade.Hotelier, 2, 170, 0.2f), (Trade.Laborer, 1, 110, 0)], 0, 24, C((G.Brick, 260), (G.Plank, 150), (G.Glass, 22), (G.Nails, 22), (G.CutStone, 20)), 110, [], [], 12),
        new(BKind.Bank, "Bank", 10, 11, 1, Walls.Brick, Roof.Flat, [(Trade.Banker, 2, 240, 0.3f), (Trade.Lawman, 1, 190, 0.2f)], 9, 16, C((G.Brick, 200), (G.Plank, 50), (G.Glass, 8), (G.Iron, 8), (G.CutStone, 30)), 66, [], []),
        new(BKind.Church, "Church", 10, 17, 1, Walls.Wood, Roof.Gable, [(Trade.Preacher, 1, 130, 0.2f)], 7, 20, C((G.Plank, 130), (G.Nails, 18), (G.Glass, 10), (G.Stone, 26)), 64, [], []),
        new(BKind.School, "Schoolhouse", 10, 12, 1, Walls.Wood, Roof.Gable, [(Trade.Teacher, 1, 150, 0.3f)], 8, 15, C((G.Plank, 90), (G.Nails, 12), (G.Glass, 8), (G.Stone, 14)), 40, [], []),
        new(BKind.Sheriff, "Sheriff's office", 10, 10, 1, Walls.Brick, Roof.FalseFront, [(Trade.Lawman, 3, 210, 0.2f)], 0, 24, C((G.Brick, 120), (G.Plank, 40), (G.Iron, 10), (G.Glass, 4), (G.Nails, 6)), 42, [], []),
        new(BKind.TownHall, "Town hall", 14, 12, 2, Walls.Brick, Roof.Hip, [(Trade.Mayor, 1, 260, 0), (Trade.Laborer, 2, 130, 0)], 9, 17, C((G.Brick, 260), (G.Plank, 120), (G.Glass, 18), (G.Nails, 18), (G.CutStone, 40)), 110, [], []),
        new(BKind.Doctor, "Doctor's surgery", 9, 9, 1, Walls.Wood, Roof.FalseFront, [(Trade.Doctor, 1, 300, 0.45f)], 8, 20, C((G.Plank, 65), (G.Nails, 9), (G.Glass, 6), (G.Stone, 10)), 30,
            [R("mixing tonics", 30, [(G.Herbs, 2), (G.Whiskey, 1)], (G.Medicine, 2))], [G.Medicine]),
        new(BKind.Undertaker, "Undertaker", 9, 10, 1, Walls.Wood, Roof.FalseFront, [(Trade.Undertaker, 1, 170, 0.2f)], 8, 18, C((G.Plank, 65), (G.Nails, 9), (G.Glass, 4), (G.Stone, 10)), 30,
            [R("planing a coffin", 60, [(G.Plank, 4), (G.Nails, 1)], (G.Coffin, 1))], [G.Coffin]),
        new(BKind.Blacksmith, "Blacksmith", 10, 10, 1, Walls.Wood, Roof.Gable, [(Trade.Smith, 2, 220, 0.35f)], 7, 18, C((G.Plank, 60), (G.Nails, 8), (G.Stone, 30), (G.Iron, 4)), 32,
            [R("forging tools", 40, [(G.Iron, 1), (G.Plank, 1), (G.Coal, 1)], (G.Tools, 2)), R("cutting nails", 20, [(G.Iron, 1), (G.Coal, 1)], (G.Nails, 12)), R("grinding knives", 50, [(G.Iron, 1), (G.Coal, 1)], (G.Knife, 2)), R("drawing out throwing knives", 45, [(G.Iron, 1), (G.Coal, 1)], (G.Throw, 6)), R("forging a double-bitted axe", 60, [(G.Iron, 1), (G.Plank, 1), (G.Coal, 1)], (G.Broadaxe, 1)), R("winding a blasting machine", 110, [(G.Iron, 1), (G.Copper, 1), (G.Plank, 1)], (G.Blaster, 1))], [G.Tools, G.Broadaxe, G.Nails, G.Knife, G.Blaster], 0, false),
        new(BKind.Gunsmith, "Gunsmith", 8, 10, 1, Walls.Brick, Roof.FalseFront, [(Trade.Gunsmith, 1, 290, 0.5f)], 9, 18, C((G.Brick, 90), (G.Plank, 40), (G.Glass, 5), (G.Nails, 6), (G.Iron, 4)), 34,
            [R("loading cartridges", 25, [(G.Copper, 1), (G.Coal, 1)], (G.Ammo, 50)), R("fitting a revolver", 110, [(G.Iron, 3), (G.Plank, 1)], (G.Revolver, 1)), R("rifling a barrel", 150, [(G.Iron, 4), (G.Plank, 2)], (G.Rifle, 1)), R("joining a shotgun", 130, [(G.Iron, 4), (G.Plank, 2)], (G.Shotgun, 1)), R("filing a derringer", 70, [(G.Iron, 1), (G.Plank, 1)], (G.Derringer, 1)), R("timing a double action", 170, [(G.Iron, 4), (G.Plank, 1)], (G.Quick, 1)), R("boring a heavy barrel", 260, [(G.Iron, 7), (G.Plank, 2)], (G.Sharps, 1)), R("fitting a slide action", 230, [(G.Iron, 6), (G.Plank, 2)], (G.Pump, 1)),
             R("loading 9mm for revolvers", 25, [(G.Copper, 1), (G.Coal, 1)], (G.NineRev, 50)), R("loading 9mm", 25, [(G.Copper, 1), (G.Coal, 1)], (G.Nine, 50)), R("filling shot shells", 26, [(G.Copper, 1), (G.Coal, 1), (G.Iron, 1)], (G.Shells, 50)), R("casting slugs", 34, [(G.Copper, 1), (G.Coal, 1), (G.Iron, 1)], (G.Slugs, 30)),
             R("loading rifle cartridges", 28, [(G.Copper, 1), (G.Coal, 1)], (G.Heavy, 26)), R("splitting bullet noses", 38, [(G.Copper, 1), (G.Coal, 1)], (G.Soft, 36)), R("loading fast cartridges", 34, [(G.Copper, 1), (G.Coal, 2)], (G.Swift, 26)),
             R("filing a sear", 260, [(G.Iron, 5), (G.Plank, 1)], (G.Auto, 1)), R("machining a bolt", 320, [(G.Iron, 7), (G.Plank, 1)], (G.Broom, 1)), R("drawing a long barrel", 180, [(G.Iron, 5), (G.Plank, 1)], (G.Long, 1)), R("cutting down a frame", 85, [(G.Iron, 2), (G.Plank, 1)], (G.Snub, 1)),
             R("shortening a repeater", 130, [(G.Iron, 3), (G.Plank, 2)], (G.Carbine, 1)), R("turning a bolt", 290, [(G.Iron, 7), (G.Plank, 2)], (G.Bolt, 1)), R("making an old musket over", 80, [(G.Iron, 2), (G.Plank, 2)], (G.Trap, 1)), R("cutting down a double", 95, [(G.Iron, 3), (G.Plank, 1)], (G.Sawn, 1)), R("grinding a sight", 170, [(G.Glass, 1), (G.Copper, 1)], (G.Scope, 1))],
            [G.Derringer, G.Snub, G.Revolver, G.Long, G.Quick, G.Auto, G.Broom, G.Carbine, G.Rifle, G.Trap, G.Bolt, G.Sharps, G.Sawn, G.Shotgun, G.Pump, G.NineRev, G.Nine, G.Soft, G.Ammo, G.Heavy, G.Swift, G.Shells, G.Slugs, G.Bandolier, G.Broad, G.Holster, G.Scope, G.Knife]),
        new(BKind.Livery, "Livery & freight", 14, 16, 1, Walls.Wood, Roof.Gable, [(Trade.Teamster, 4, 170, 0)], 6, 20, C((G.Plank, 120), (G.Nails, 14), (G.Log, 12)), 44, [], [G.Hay, G.Saddle], 0, false),
        new(BKind.Station, "Railroad depot", 18, 8, 1, Walls.Wood, Roof.Hip, [(Trade.Agent, 2, 200, 0.1f)], 6, 21, C((G.Plank, 110), (G.Nails, 14), (G.Glass, 10), (G.Stone, 30)), 46, [], []),
        new(BKind.Tailor, "Tailor", 8, 10, 1, Walls.Wood, Roof.FalseFront, [(Trade.Tailor, 2, 170, 0.3f)], 9, 18, C((G.Plank, 62), (G.Nails, 8), (G.Glass, 6), (G.Stone, 8)), 28,
            [R("weaving cloth", 20, [(G.Cotton, 3)], (G.Cloth, 2)), R("sewing clothes", 45, [(G.Cloth, 3)], (G.Clothes, 1)), R("blocking a hat", 40, [(G.Cloth, 1)], (G.Hat, 1)), R("cutting a coat", 70, [(G.Cloth, 3)], (G.Jacket, 1)), R("weaving wool", 22, [(G.Wool, 2)], (G.Cloth, 2))], [G.Clothes, G.Hat, G.Jacket, G.Boots, G.Cloth]),
        new(BKind.Leather, "Saddle & leather works", 10, 12, 1, Walls.Wood, Roof.FalseFront, [(Trade.Tanner, 2, 170, 0.25f)], 8, 18, C((G.Plank, 80), (G.Nails, 10), (G.Glass, 4), (G.Stone, 12)), 34,
            [R("tanning hides", 30, [(G.Hide, 2)], (G.Leather, 2)), R("stitching a saddle", 120, [(G.Leather, 5)], (G.Saddle, 1)), R("cutting a bandolier", 50, [(G.Leather, 2)], (G.Bandolier, 1)), R("riveting a broad bandolier", 110, [(G.Leather, 5), (G.Copper, 1)], (G.Broad, 1)), R("stitching a holster", 45, [(G.Leather, 2)], (G.Holster, 1)), R("lasting boots", 50, [(G.Leather, 1), (G.Nails, 1)], (G.Boots, 1))], [G.Leather, G.Boots, G.Saddle, G.Bandolier, G.Broad, G.Holster]),
        new(BKind.Bakery, "Bakery", 8, 10, 1, Walls.Wood, Roof.FalseFront, [(Trade.Baker, 2, 150, 0.2f)], 5, 17, C((G.Plank, 55), (G.Nails, 7), (G.Glass, 5), (G.Brick, 40)), 28,
            [R("baking bread", 9, [(G.Flour, 3)], (G.Bread, 6))], [G.Bread, G.Flour]),
        new(BKind.Carpenter, "Builder's yard", 12, 12, 1, Walls.Wood, Roof.Gable, [(Trade.Carpenter, 4, 190, 0.2f)], 7, 18, C((G.Plank, 90), (G.Nails, 12), (G.Stone, 14)), 36,
            [R("joining furniture", 60, [(G.Plank, 5), (G.Nails, 1)], (G.Furniture, 1))], [G.Furniture, G.Plank, G.Nails]),
        new(BKind.News, "Newspaper office", 8, 10, 1, Walls.Brick, Roof.FalseFront, [(Trade.Printer, 1, 190, 0.3f)], 6, 17, C((G.Brick, 90), (G.Plank, 36), (G.Glass, 6), (G.Nails, 5), (G.Iron, 4)), 32,
            [R("printing the paper", 60, [(G.Paper, 1)], (G.Newspaper, 30))], [G.Newspaper]),
        new(BKind.Power, "Electric power house", 12, 12, 1, Walls.Brick, Roof.Flat, [(Trade.Engineer, 1, 320, 0.5f), (Trade.Laborer, 2, 150, 0)], 0, 24, C((G.Brick, 220), (G.Iron, 10), (G.Copper, 4), (G.Dynamo, 1), (G.Glass, 6), (G.CutStone, 20)), 90, [], []),
        new(BKind.Foundry, "Foundry", 16, 14, 1, Walls.Brick, Roof.Gable, [(Trade.Founder, 3, 210, 0.25f)], 6, 18, C((G.Brick, 280), (G.Iron, 12), (G.Plank, 50), (G.Glass, 6)), 96,
            [R("smelting iron", 16, [(G.IronOre, 2), (G.Coal, 1)], (G.Iron, 1)), R("smelting copper", 20, [(G.CopperOre, 2), (G.Coal, 1)], (G.Copper, 1)), R("refining gold", 60, [(G.GoldOre, 6), (G.Coal, 1)], (G.Gold, 1)), R("melting down gold dust", 45, [(G.GoldDust, 60), (G.Coal, 1)], (G.Gold, 1)), R("casting street lamps", 120, [(G.Iron, 4), (G.Copper, 2), (G.Glass, 2)], (G.StreetLamp, 1)), R("drawing wire", 40, [(G.Copper, 1)], (G.Wire, 8)), R("casting gas lamps", 70, [(G.Iron, 3), (G.Glass, 1)], (G.GasLamp, 1)), R("winding a dynamo", 300, [(G.Iron, 12), (G.Copper, 10)], (G.Dynamo, 1))],
            [G.Iron, G.Copper, G.Wire]),
        new(BKind.Kiln, "Brick & glass works", 14, 12, 1, Walls.Brick, Roof.Gable, [(Trade.Mason, 3, 180, 0.15f)], 6, 18, C((G.Brick, 160), (G.Plank, 60), (G.Iron, 4), (G.Nails, 6)), 60,
            [R("firing bricks", 20, [(G.Clay, 5), (G.Coal, 1)], (G.Brick, 12)), R("cutting stone", 10, [(G.Stone, 2)], (G.CutStone, 3)), R("blowing glass", 25, [(G.Sand, 4), (G.Coal, 1)], (G.Glass, 2)), R("blowing light bulbs", 50, [(G.Glass, 2), (G.Copper, 1)], (G.Bulb, 10))], [G.Brick, G.CutStone, G.Glass], 0, false),
        new(BKind.Sawmill, "Plank mill", 14, 18, 1, Walls.Wood, Roof.Gable, [(Trade.Sawyer, 3, 170, 0.1f)], 6, 18, C((G.Log, 30), (G.Iron, 8), (G.Nails, 12), (G.Plank, 40)), 50,
            [R("sawing planks", 11, [(G.Lumber, 1)], (G.Plank, 6)), R("sawing logs", 14, [(G.Log, 1)], (G.Plank, 6))], [G.Plank, G.Lumber], 0, false),
        new(BKind.LumberCamp, "Lumber camp", 8, 10, 1, Walls.Log, Roof.Gable, [(Trade.Lumberjack, 5, 170, 0)], 6, 18, C((G.Log, 30), (G.Nails, 5), (G.Glass, 1)), 24, [R("squaring lumber", 6, [(G.Log, 1)], (G.Lumber, 1))], [G.Lumber, G.Log], 4),
        new(BKind.CoalMine, "Coal mine", 15, 21, 1, Walls.Wood, Roof.Gable, [(Trade.Miner, 5, 190, 0)], 6, 18, C((G.Log, 40), (G.Iron, 8), (G.Nails, 10), (G.Plank, 40)), 60, [R("hewing coal", 11, [], (G.Coal, 1)), R("blasting the seam", 70, [(G.Charge, 1)], (G.Coal, 30))], [G.Coal, G.Charge], 0, false),
        new(BKind.IronMine, "Iron mine", 14, 19, 1, Walls.Wood, Roof.Gable, [(Trade.Miner, 4, 190, 0)], 6, 18, C((G.Log, 40), (G.Iron, 8), (G.Nails, 10), (G.Plank, 40)), 60, [R("hewing ore", 12, [], (G.IronOre, 1)), R("blasting the face", 70, [(G.Charge, 1)], (G.IronOre, 26))], [G.IronOre, G.Charge], 0, false),
        new(BKind.CopperMine, "Copper mine", 13, 18, 1, Walls.Wood, Roof.Gable, [(Trade.Miner, 3, 190, 0)], 6, 18, C((G.Log, 40), (G.Iron, 8), (G.Nails, 10), (G.Plank, 40)), 60, [R("hewing ore", 15, [], (G.CopperOre, 1)), R("blasting the face", 70, [(G.Charge, 1)], (G.CopperOre, 22))], [G.CopperOre, G.Charge], 0, false),
        new(BKind.GoldMine, "Gold mine", 13, 18, 1, Walls.Wood, Roof.Gable, [(Trade.Miner, 4, 230, 0)], 6, 18, C((G.Log, 40), (G.Iron, 8), (G.Nails, 10), (G.Plank, 40)), 60, [R("chasing the vein", 55, [], (G.GoldOre, 1)), R("blasting the vein", 70, [(G.Charge, 1)], (G.GoldOre, 6))], [G.GoldOre, G.Charge], 0, false),
        new(BKind.Quarry, "Quarry", 8, 8, 1, Walls.Wood, Roof.Shed, [(Trade.Miner, 3, 170, 0)], 6, 18, C((G.Plank, 50), (G.Nails, 6), (G.Iron, 4)), 26, [R("splitting stone", 9, [], (G.Stone, 1)), R("blasting the ledge", 70, [(G.Charge, 1)], (G.Stone, 40)), R("shovelling sand", 5, [], (G.Sand, 1))], [G.Stone, G.Sand, G.Charge], 0, false),
        new(BKind.ClayPit, "Clay pit", 7, 7, 1, Walls.Wood, Roof.Shed, [(Trade.Laborer, 2, 150, 0)], 6, 18, C((G.Plank, 40), (G.Nails, 5)), 20, [R("digging clay", 5, [], (G.Clay, 1))], [G.Clay], 0, false),
        new(BKind.Farm, "Farmhouse", 10, 9, 2, Walls.Wood, Roof.Gable, [(Trade.Farmer, 4, 130, 0)], 5, 20, C((G.Plank, 100), (G.Nails, 14), (G.Glass, 6), (G.Stone, 16)), 44, [], [G.Wheat, G.Corn, G.Vegetables, G.Cotton, G.Hay], 7),
        new(BKind.Ranch, "Ranch house", 12, 10, 1, Walls.Log, Roof.Gable, [(Trade.Rancher, 4, 150, 0)], 5, 20, C((G.Log, 46), (G.Nails, 10), (G.Glass, 4), (G.Plank, 30)), 46, [], [G.Meat, G.Hide], 6),
        new(BKind.Mill, "Flour mill", 10, 10, 2, Walls.Stone, Roof.Gable, [(Trade.Miller, 2, 180, 0.2f)], 6, 18, C((G.Stone, 160), (G.Plank, 60), (G.Iron, 6), (G.Nails, 8)), 58, [R("grinding wheat", 8, [(G.Wheat, 4)], (G.Flour, 4))], [G.Flour], 0, false),
        new(BKind.Distillery, "Distillery", 11, 11, 1, Walls.Brick, Roof.Gable, [(Trade.Distiller, 2, 180, 0.25f)], 7, 18, C((G.Brick, 110), (G.Copper, 8), (G.Plank, 50), (G.Nails, 6)), 46, [R("distilling whiskey", 18, [(G.Corn, 5)], (G.Whiskey, 2))], [G.Whiskey], 0, false),
        new(BKind.Trapper, "Trapper's lodge", 7, 7, 1, Walls.Log, Roof.Gable, [(Trade.Hunter, 2, 150, 0.1f)], 4, 20, C((G.Log, 26), (G.Nails, 3), (G.Glass, 1)), 20, [], [G.Meat, G.Fish, G.Hide, G.Herbs], 2),
        new(BKind.Hideout, "Hideout", 10, 8, 1, Walls.Log, Roof.Gable, [], 0, 24, C((G.Log, 34), (G.Nails, 4)), 30, [], [], 10),
        new(BKind.Junk, "Salvage yard", 11, 10, 1, Walls.Wood, Roof.Shed, [(Trade.Shopkeeper, 2, 150, 0)], 10, 27, C((G.Plank, 60), (G.Nails, 8), (G.Glass, 2)), 24, [], [G.Tools, G.Broadaxe, G.Nails, G.Kerosene, G.Throw, G.Dynamite, G.Charge, G.Wire, G.Blaster, G.Silver, G.GoldWatch, G.Buckle, G.GoldBuckle], 2),
        new(BKind.Barber, "Barber shop", 7, 9, 1, Walls.Wood, Roof.FalseFront, [(Trade.Barber, 1, 120, 0.2f)], 8, 20, C((G.Plank, 50), (G.Nails, 6), (G.Glass, 7), (G.Stone, 6)), 22, [], []),
        new(BKind.Barn, "Barn", 12, 14, 1, Walls.Wood, Roof.Gable, [], 0, 24, C((G.Plank, 90), (G.Nails, 12), (G.Log, 10), (G.Stone, 8)), 36, [], [], 0, false),
        new(BKind.Hovel, "Tar-paper shack", 5, 6, 1, Walls.Wood, Roof.Shed, [], 0, 24, C((G.Plank, 14), (G.Nails, 2)), 5, [], [], 2, false),
        new(BKind.Adobe, "Adobe house", 8, 7, 1, Walls.Adobe, Roof.Flat, [], 0, 24, C((G.Clay, 90), (G.Log, 8), (G.Glass, 1)), 24, [], [], 3, false),
        new(BKind.Row, "Workman's cottage", 6, 10, 1, Walls.Wood, Roof.Gable, [], 0, 24, C((G.Plank, 42), (G.Nails, 6), (G.Glass, 2), (G.Stone, 5)), 18, [], [], 4),
        new(BKind.Tenement, "Tenement", 12, 13, 3, Walls.Wood, Roof.Flat, [], 0, 24, C((G.Plank, 230), (G.Nails, 30), (G.Glass, 18), (G.Stone, 24)), 96, [], [], 16, false),
        new(BKind.Townhouse, "Town house", 8, 11, 3, Walls.Brick, Roof.Flat, [], 0, 24, C((G.Brick, 210), (G.Plank, 90), (G.Glass, 16), (G.Nails, 14), (G.CutStone, 14)), 84, [], [], 6, false),
        new(BKind.Villa, "Villa", 12, 11, 2, Walls.Wood, Roof.Hip, [], 0, 24, C((G.Plank, 190), (G.Nails, 26), (G.Glass, 18), (G.Stone, 30), (G.Brick, 40)), 88, [], [], 6),
    ];

    /// <summary>The same trades for thinner and for fatter purses. They are smaller or larger, take less or more to build, and stock what their customers can pay for.</summary>
    static readonly (Tier T, BSpec S)[] Other = Others();
    static (Tier, BSpec)[] Others()
    {
        BSpec Of(BKind k) => Array.Find(List, s => s.Kind == k); BSpec shop = Of(BKind.Store), bar = Of(BKind.Saloon), inn = Of(BKind.Hotel), rooms = Of(BKind.Boarding), oven = Of(BKind.Bakery), cloth = Of(BKind.Tailor); return
        [
            (Tier.Poor, shop with { Name = "Corner shop", W = 7, D = 8, Roof = Roof.Shed, Jobs = [(Trade.Shopkeeper, 1, 130, 0)], Open = 6, Close = 21, Cost = C((G.Plank, 40), (G.Nails, 5), (G.Glass, 2)), Labor = 16, Porch = false, Sells = [G.Bread, G.Vegetables, G.Eggs, G.Canned, G.Flour, G.Coffee, G.Tobacco, G.Kerosene, G.Matches, G.Coal, G.Clothes, G.Knife, G.Nails, G.Ammo] }),
            (Tier.Fine, shop with { Name = "Emporium", W = 14, D = 14, Levels = 2, Walls = Walls.Brick, Roof = Roof.Flat, Jobs = [(Trade.Shopkeeper, 4, 190, 0.2f)], Open = 9, Cost = C((G.Brick, 270), (G.Plank, 130), (G.Glass, 26), (G.Nails, 20), (G.CutStone, 24)), Labor = 104 }),
            (Tier.Poor, bar with { Name = "Grog shop", W = 8, D = 9, Levels = 1, Roof = Roof.Shed, Jobs = [(Trade.Bartender, 1, 130, 0)], Open = 10, Close = 27, Cost = C((G.Plank, 46), (G.Nails, 6), (G.Glass, 1)), Labor = 18, Beds = 0, Porch = false }),
            (Tier.Fine, bar with { Name = "Music hall", W = 15, D = 17, Walls = Walls.Brick, Roof = Roof.Flat, Jobs = [(Trade.Bartender, 3, 190, 0.25f), (Trade.Entertainer, 4, 180, 0.2f)], Open = 14, Close = 26, Cost = C((G.Brick, 310), (G.Plank, 180), (G.Glass, 22), (G.Nails, 26), (G.CutStone, 26)), Labor = 128 }),
            (Tier.Fine, inn with { Name = "Grand hotel", W = 18, D = 15, Jobs = [(Trade.Hotelier, 3, 210, 0.35f), (Trade.Laborer, 2, 130, 0)], Cost = C((G.Brick, 420), (G.Plank, 230), (G.Glass, 40), (G.Nails, 34), (G.CutStone, 60)), Labor = 180, Beds = 16 }),
            (Tier.Poor, rooms with { Name = "Flophouse", W = 9, D = 12, Levels = 1, Roof = Roof.Shed, Jobs = [(Trade.Hotelier, 1, 110, 0)], Cost = C((G.Plank, 62), (G.Nails, 8), (G.Glass, 2)), Labor = 24, Beds = 10, Porch = false }),
            (Tier.Poor, oven with { Name = "Bread kitchen", W = 7, D = 9, Roof = Roof.Shed, Jobs = [(Trade.Baker, 1, 120, 0.05f)], Cost = C((G.Plank, 34), (G.Nails, 4), (G.Glass, 1), (G.Brick, 24)), Labor = 16, Porch = false }),
            (Tier.Fine, oven with { Name = "Confectioner's", W = 10, D = 12, Walls = Walls.Brick, Roof = Roof.FalseFront, Jobs = [(Trade.Baker, 3, 190, 0.35f)], Cost = C((G.Brick, 170), (G.Plank, 54), (G.Glass, 12), (G.Nails, 8), (G.CutStone, 10)), Labor = 56 }),
            (Tier.Poor, cloth with { Name = "Slop shop", W = 7, D = 8, Roof = Roof.Shed, Jobs = [(Trade.Tailor, 1, 130, 0.05f)], Cost = C((G.Plank, 38), (G.Nails, 5), (G.Glass, 2)), Labor = 15, Porch = false }),
            (Tier.Fine, cloth with { Name = "Outfitter's", W = 11, D = 12, Walls = Walls.Brick, Roof = Roof.FalseFront, Jobs = [(Trade.Tailor, 3, 220, 0.4f)], Cost = C((G.Brick, 180), (G.Plank, 60), (G.Glass, 14), (G.Nails, 9), (G.CutStone, 12)), Labor = 60 }),
        ];
    }
    static readonly BSpec[,] ByTier = Tiers();
    static BSpec[,] Tiers() { var a = new BSpec[(int)BKind.Count, 3]; foreach (var s in List) for (var t = 0; t < 3; t++) a[(int)s.Kind, t] = s; foreach (var (t, s) in Other) a[(int)s.Kind, (int)t] = s; return a; }
    public static BSpec Of(BKind k, Tier t) => ByTier[(int)k, (int)t];
    /// <summary>Whether this trade is carried on in such a place at all.</summary>
    public static bool Comes(BKind k, Tier t) => t == Tier.Plain || Of(k, t) != Of(k);
    /// <summary>What the same thing costs there, against an ordinary shop.</summary>
    public static float Dearness(Tier t) => t switch { Tier.Poor => 0.88f, Tier.Fine => 1.25f, _ => 1 };
    /// <summary>What a home costs a week, in the order from the poorest to the finest: 0 a hovel, 6 a mansion.</summary>
    public static int Standing(BKind k) => k switch { BKind.Hovel or BKind.Shack => 0, BKind.Cabin or BKind.Adobe or BKind.Row or BKind.Tenement => 1, BKind.House => 2, BKind.TallHouse => 3, BKind.Townhouse => 4, BKind.Villa => 5, BKind.Mansion => 6, _ => 2 };
    public static int RentOf(BKind k, Tier t = Tier.Plain) => k switch { BKind.House => 22, BKind.TallHouse => 28, BKind.Cabin => 12, BKind.Shack => 6, BKind.Hovel => 4, BKind.Adobe => 11, BKind.Row => 13, BKind.Tenement => 9, BKind.Townhouse => 45, BKind.Villa => 60, BKind.Boarding => t == Tier.Poor ? 8 : 18, _ => 0 };
    /// <summary>A place where people live and nothing else.</summary>
    public static bool Dwelling(BKind k) => k is BKind.Shack or BKind.Cabin or BKind.House or BKind.TallHouse or BKind.Mansion or BKind.Hovel or BKind.Adobe or BKind.Row or BKind.Tenement or BKind.Townhouse or BKind.Villa;

    public static IReadOnlyList<BSpec> All => List;
    /// <summary>The kinds of place that turn something into this.</summary>
    public static BSpec[] Makers(G g) => List.Where(s => s.Recipes.Any(r => r.Out.Any(q => q.Good == g))).ToArray();
    static readonly BSpec[] ByKind = Build();
    static BSpec[] Build() { var a = new BSpec[(int)BKind.Count]; foreach (var s in List) a[(int)s.Kind] = s; return a; }
    public static BSpec Of(BKind k) => ByKind[(int)k];
    public static bool IsHome(BKind k) => Dwelling(k) || k is BKind.Boarding or BKind.Farm or BKind.Ranch or BKind.LumberCamp or BKind.Trapper or BKind.Hideout;
    public static bool IsMine(BKind k) => k is BKind.CoalMine or BKind.IronMine or BKind.CopperMine or BKind.GoldMine or BKind.Quarry or BKind.ClayPit;
    public static bool Public(BKind k) => k is BKind.Church or BKind.School or BKind.Sheriff or BKind.TownHall or BKind.Power;
    public static bool Retail(BKind k) => k is BKind.Store or BKind.Saloon or BKind.Doctor or BKind.Gunsmith or BKind.Bakery or BKind.Tailor or BKind.Blacksmith or BKind.News or BKind.Leather or BKind.Carpenter or BKind.Undertaker or BKind.Junk;
    public static string TradeName(Trade t) => t switch
    {
        Trade.Smith => "blacksmith", Trade.Founder => "foundryman", Trade.Agent => "station agent", Trade.None => "drifter", Trade.Laborer => "labourer", Trade.Hotelier => "innkeeper",
        Trade.Printer => "newspaperman", Trade.Mason => "brickmaker", Trade.Hunter => "trapper", Trade.Rancher => "cowhand", _ => t.ToString().ToLowerInvariant(),
    };
}
