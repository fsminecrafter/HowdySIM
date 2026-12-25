using System.Numerics;

namespace HowdySim.Sim;

/// <summary>A window: which wall (0 front, 1 right, 2 back, 3 left), how far along it, the sill, the size, whether it is a shop front, shuttered or arched, and on which floor.</summary>
public readonly record struct Win(int Side, float A, float Z, float W, float H, bool Shop, bool Shut, bool Arch, int Level);
public enum Way : byte { Single, Double, Barn, Bat }

/// <summary>
/// The outside of a building as far as the world needs to know it: where the windows and doors are, how high the roof
/// comes and whether there is a balcony. The picture is drawn from the same numbers, so a shot at a window hits the window.
/// </summary>
public static class Shell
{
    public const float Floor = 0.25f, BalcU = 1.5f, BalcW = 0.96f, BalcH = 2.05f;

    /// <summary>The way in: how wide, how high, and what hangs in it.</summary>
    public static (float w, float h, Way kind, bool glass) DoorOf(BKind k) => k switch
    {
        BKind.Livery or BKind.Barn => (4.2f, 2.75f, Way.Barn, false), BKind.Foundry or BKind.Kiln or BKind.Sawmill or BKind.Blacksmith or BKind.Carpenter => (2.8f, 2.45f, Way.Barn, false),
        _ when Specs.IsMine(k) => (2.2f, 2.25f, Way.Barn, false), BKind.Saloon => (1.2f, 2.25f, Way.Bat, false), BKind.Church => (1.7f, 2.4f, Way.Double, false),
        BKind.Hotel or BKind.Bank => (1.5f, 2.15f, Way.Double, true), BKind.TownHall or BKind.Mansion or BKind.Villa => (1.5f, 2.15f, Way.Double, false), _ => (1.05f, 2.15f, Way.Single, Specs.Retail(k)),
    };
    public static (float w, float h, Way kind, bool glass) DoorOf(Building b) => b.Tier switch { Tier.Poor => (1.05f, 2.10f, Way.Single, false), Tier.Fine => (1.6f, 2.25f, Way.Double, true), _ => DoorOf(b.Kind) };
    /// <summary>Dug into the rock instead of built.</summary>
    public static bool Cave(BKind k) => k is BKind.CoalMine or BKind.IronMine or BKind.CopperMine or BKind.GoldMine;
    public static bool Barnish(BKind k) => k is BKind.Livery or BKind.Barn or BKind.Foundry or BKind.Kiln or BKind.Sawmill or BKind.Blacksmith or BKind.Carpenter || Specs.IsMine(k);
    /// <summary>Saloons and hotels have a balcony over the porch, reached from the passage upstairs.</summary>
    public static bool Balcony(BKind k) => k is BKind.Saloon or BKind.Hotel or BKind.Boarding;
    public static bool Balcony(Building b) => b.Spec.Levels > 1 && Balcony(b.Kind);
    /// <summary>Four walls and little else.</summary>
    static bool Mean(BKind k) => k is BKind.Shack or BKind.Hovel; static bool Low(BKind k) => Mean(k) || k is BKind.Cabin or BKind.Adobe;
    public static float PorchDepth(BKind k) => k == BKind.Station ? 3.2f : 2.1f;

    public static List<Win> Windows(Building b)
    {
        float W = b.W, D = b.D; var l = new List<Win>(); var s = b.Spec; var k = b.Kind; var du = b.DoorU; var shop = Specs.Retail(k) && k is not (BKind.Blacksmith or BKind.Carpenter); var shut = new Rng(b.Seed).Chance(0.4f) && Specs.IsHome(k); var brick = s.Walls == Walls.Brick; if (Cave(k)) return l;
        if (!Barnish(k))
        {
            if (shop || k is BKind.Hotel or BKind.Saloon) { var w0 = W / 2 - 1.2f; foreach (var c in new[] { du - 0.9f - w0 / 2, du + 0.9f + w0 / 2 }) { var ww = Math.Min(w0 - 0.5f, 3.6f); if (ww > 0.9f && c - ww / 2 > 0.2f && c + ww / 2 < W - 0.2f) l.Add(new(0, c, 0.92f, ww, 1.70f, true, false, false, 0)); } }
            else for (var a = 1.3f; a < W - 0.8f; a += 2.3f) if (MathF.Abs(a - du) > 1.35f) l.Add(new(0, a, 1.05f, Low(k) && k != BKind.Cabin ? 0.6f : 0.95f, Low(k) && k != BKind.Cabin ? 0.7f : 1.35f, false, shut && s.Walls == Walls.Wood, brick, 0));
            foreach (var side in new[] { 1, 3 }) { var n = Math.Max(1, (int)(D / (k == BKind.Church ? 3.2f : 3.6f))); if (Mean(k)) n = side == 1 ? 1 : 0; for (var i = 0; i < n; i++) l.Add(new(side, D * (i + 0.5f) / n, k == BKind.Church ? 1.1f : 1.05f, Low(k) ? 0.6f : 0.9f, k == BKind.Church ? 2.0f : Low(k) ? 0.7f : 1.3f, false, false, k == BKind.Church || brick, 0)); }
            for (var i = 0; i < (int)(W / 4.2f); i++) if (k != BKind.Church && !Mean(k)) l.Add(new(2, W * (i + 0.5f) / Math.Max(1, (int)(W / 4.2f)), 1.05f, 0.85f, 1.2f, false, false, false, 0));
        }
        else foreach (var side in new[] { 1, 3 }) for (var i = 0; i < (int)(D / 3.5f); i++) l.Add(new(side, D * (i + 0.5f) / (int)(D / 3.5f), 1.5f, 1.0f, 0.8f, false, false, false, 0));
        for (var v = 1; v < s.Levels; v++)
        {
            var z = Floor + v * World.LevelH + 0.85f; var nf = Math.Max(2, (int)(W / 2.5f)); for (var i = 0; i < nf; i++) { var a = W * (i + 0.5f) / nf; if (v == 1 && Balcony(k) && MathF.Abs(a - BalcU) < 1.3f || v == 1 && k == BKind.Villa && a > W - 3.6f) continue; l.Add(new(0, a, z, 0.95f, 1.4f, false, shut, brick, v)); }
            foreach (var side in new[] { 1, 3 }) for (var i = 0; i < Math.Max(1, (int)(D / 3.6f)); i++) l.Add(new(side, D * (i + 0.5f) / Math.Max(1, (int)(D / 3.6f)), z, 0.9f, 1.35f, false, false, brick, v)); for (var i = 0; i < (int)(W / 4.2f); i++) l.Add(new(2, W * (i + 0.5f) / (int)(W / 4.2f), z, 0.85f, 1.2f, false, false, false, v));
        }
        if (k == BKind.Bank) l.RemoveAll(w => { var q = On(b, w.Side, w.A, 0); return q.X > 3.7f && q.Y > 7.4f; }); // no window looks into a strongroom
        return l;
    }

    /// <summary>How far along the front the porch posts stand.</summary>
    public static float[] Posts(Building b)
    {
        float W = b.W; if (b.Kind is BKind.Bank or BKind.TownHall) return [b.DoorU - 3.15f, b.DoorU - 1.05f, b.DoorU + 1.05f, b.DoorU + 3.15f]; if (b.Kind is BKind.Church or BKind.School) return [];
        var n = Math.Max(2, (int)MathF.Round(W / 2.8f)); var l = new List<float>(); for (var i = 0; i <= n; i++) { var a = 0.12f + (W - 0.24f) * i / n; if (MathF.Abs(a - b.DoorU) >= 0.7f) l.Add(a); } return l.ToArray();
    }

    public static float Top(Building b) => Cave(b.Kind) ? 4.6f + b.W * 0.14f : Floor + b.Spec.Levels * World.LevelH;
    public static float Peak(Building b) => Cave(b.Kind) ? Top(b) + 0.6f : Top(b) + (b.Spec.Roof switch { Roof.Gable => Rise(b), Roof.Hip => 1.8f, Roof.FalseFront => 1.1f, _ => 0.6f });
    /// <summary>How high the roof is over this spot of the house.</summary>
    public static float RoofZ(Building b, float u, float v)
    {
        var top = Top(b); var rise = Rise(b); return b.Spec.Roof switch
        {
            Roof.Gable => top + (RidgeAlongU(b) ? 1 - MathF.Abs(v / b.D * 2 - 1) : 1 - MathF.Abs(u / b.W * 2 - 1)) * rise, Roof.Hip => top + MathF.Min(MathF.Min(u, b.W - u), MathF.Min(v, b.D - v)) / (Math.Min(b.W, b.D) / 2f) * 1.9f,
            Roof.Shed => top + 0.8f * (1 - v / b.D), Roof.FalseFront => top + (1 - MathF.Abs(u / b.W * 2 - 1)) * MathF.Min(1.7f, b.W * 0.15f), _ => top,
        };
    }
    public static float Rise(Building b) => Math.Min(3.4f, (RidgeAlongU(b) ? b.D : b.W) * (b.Kind == BKind.Church ? 0.46f : 0.30f));
    public static bool RidgeAlongU(Building b) => b.Kind is BKind.Church or BKind.School or BKind.Livery or BKind.Barn or BKind.Blacksmith or BKind.Sawmill or BKind.Mill || b.Kind is not (BKind.Farm or BKind.Ranch or BKind.Foundry) && (b.Seed >> 3 & 1) == 0 ? false : true;

    /// <summary>From a wall and a distance along it to the building's own ground plan. <paramref name="o"/> is how far outside the wall.</summary>
    public static Vector2 On(Building b, int side, float a, float o) => side switch { 0 => new(a, -o), 1 => new(b.W + o, a), 2 => new(a, b.D + o), _ => new(-o, a) };
    public static float Len(Building b, int side) => (side & 1) == 0 ? b.W : b.D;
}
