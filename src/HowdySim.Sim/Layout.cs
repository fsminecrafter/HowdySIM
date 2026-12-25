using System.Numerics;

namespace HowdySim.Sim;

public enum Furn : byte
{
    Wall, Bed, Table, Chair, Stove, Counter, Shelf, Barrel, Crate, Desk, Piano, Bar, Bottles, Stairs, Pew, Altar, Bench, Anvil, Forge, Safe, Cell, Press, Dynamo,
    Furnace, Saw, Still, Millstone, Coffin, Hay, Stall, Rug, Lamp, Roulette, Cabinet, Sacks, Shaft, Blackboard, Sewing, GunRack, Oven, Fireplace, Dresser, Trunk,
    Frame, Wardrobe, Washstand, Nightstand, Armchair, Sofa, Rocker, Clock, Plant, Picture, Antlers, Coats, Tub, Sink, Bookcase, Phonograph, Spittoon, SideTable, WoodBox, Churn, Bedroll, Gate, Boxes, Cage, Throne, Mirror, Rails, Cart, Prop, Lantern, Heap, Board,
}

public enum Spot : byte { Clerk, Customer, Work, Seat, Bed, Stand, Cell, Stage, Front, Barstool }

public sealed record FurnItem(Furn Kind, float U, float V, float W, float D, float Rot, int Level);
public sealed record SpotItem(Spot Kind, float U, float V, float Rot, int Level, Pose Pose);

/// <summary>
/// The inside of a building, worked out from its kind, size and seed. Coordinates are local: u along the street front,
/// v from the front wall to the back. Cells of half a metre say where you can stand.
/// </summary>
public sealed partial class Layout
{
    public readonly int NU, NV, Levels;
    public readonly bool[][] Solid;
    public readonly List<FurnItem> Items = new();
    public readonly List<SpotItem> Spots = new();
    /// <summary>Rows of cells in front of the wall, for those who stand on the balcony.</summary>
    public const int Pre = 4;
    public readonly bool Balcony;
    /// <summary>The flight of stairs: the middle of it, and where the foot and the head are. It climbs toward the back wall, with a landing behind it.</summary>
    public const float StairU = 0.9f, StairW = 1.2f; public readonly float Foot, Head;
    public bool OnStairs(Vector2 q) => Levels > 1 && q.Y > Foot && q.Y < Head && q.X < 1.65f;
    public float Rise(Vector2 q) => Mx.Sat((q.Y - Foot) / (Head - Foot));
    int Ix(int i, int j) => (j + Pre) * NU + i;
    const float Up = -MathF.PI / 2, Down = MathF.PI / 2, Right = 0, Left = MathF.PI; // toward the street, the back, +u, -u

    public Layout(Building b)
    {
        var s = b.Spec; NU = b.W * 2; NV = b.D * 2; Levels = s.Levels; Balcony = Shell.Balcony(b); Foot = b.D - 5.0f; Head = b.D - 1.5f;
        Solid = new bool[Levels][];
        for (var l = 0; l < Levels; l++)
        {
            Solid[l] = new bool[NU * (NV + Pre)];
            for (var i = 0; i < NU; i++) { Solid[l][Ix(i, 0)] = true; Solid[l][Ix(i, NV - 1)] = true; if (l != 1 || !Balcony) for (var j = -Pre; j < 0; j++) Solid[l][Ix(i, j)] = true; }
            for (var j = 0; j < NV; j++) { Solid[l][Ix(0, j)] = true; Solid[l][Ix(NU - 1, j)] = true; }
        }
        var door = (int)(b.DoorU * 2);
        Solid[0][Ix(door, 0)] = Solid[0][Ix(door - 1, 0)] = false; if (Balcony) { var i = (int)(Shell.BalcU * 2); Solid[1][Ix(i, 0)] = Solid[1][Ix(i - 1, 0)] = false; }
        float W = b.W, D = b.D; var r = new Rng(b.Seed ^ 0x5151); _b = b; _r = r; _win = Shell.Windows(b);
        if (Levels > 1)
        {
            for (var l = 0; l < Levels; l++) { Items.Add(new FurnItem(Furn.Stairs, StairU, (Foot + Head) / 2, StairW, Head - Foot, 0, l)); _hard.Add(false); for (var j = (int)(Foot * 2); j < (int)(Head * 2); j++) for (var i = 0; i < 3; i++) Solid[l][Ix(i, j)] = true; }
            for (var j = (int)(Head * 2); j < NV; j++) for (var i = 0; i < 3; i++) Solid[0][Ix(i, j)] = true; // the cupboard under the landing
        }
        _base = Solid.Select(x => (bool[])x.Clone()).ToArray();
        if (b.Own != null) foreach (var f in b.Own) Bring(f);
        else switch (b.Kind)
        {
            case BKind.Saloon when b.Tier == Tier.Poor: Grog(W, D); break; case BKind.Store when b.Tier == Tier.Poor: CornerShop(W, D); break; case BKind.Store when b.Tier == Tier.Fine: Emporium(W, D); break; case BKind.Boarding when b.Tier == Tier.Poor: Flophouse(W, D); break;
            case BKind.Row: RowHouse(W, D); break; case BKind.Tenement: Tenement(W, D); break; case BKind.Townhouse: Townhouse(W, D); break; case BKind.Villa: Villa(W, D); break;
            case BKind.Saloon: Saloon(W, D, r); break;
            case BKind.Store: Store(W, D, r); break;
            case BKind.Hotel: Hotel(W, D); break; case BKind.Boarding: Boarding(W, D); break;
            case BKind.Bank: Bank(W, D); break;
            case BKind.Barber: Barbershop(W, D); break;
            case BKind.Church: Church(W, D); break;
            case BKind.School: School(W, D); break;
            case BKind.Sheriff: Jail(W, D); break;
            case BKind.TownHall: Hall(W, D); break;
            case BKind.Livery: Livery(W, D); break; case BKind.Barn: Stalls(W, D); break;
            case BKind.House: case BKind.TallHouse: case BKind.Cabin: case BKind.Shack: case BKind.Hovel: case BKind.Adobe: case BKind.Mansion: case BKind.Farm: case BKind.Ranch:
            case BKind.LumberCamp: case BKind.Trapper: case BKind.Hideout: Home(b, W, D); break;
            case BKind.Station: Station(W, D); break;
            default: if (Shell.Cave(b.Kind)) Cavern(W, D, r); else Shop(b.Kind, W, D, r); break;
        }
        if (Balcony) for (var i = 0; i < 2; i++) { var u = W - 2.2f - i * 2.4f; Items.Add(new FurnItem(Furn.Chair, u, -0.7f, 0.45f, 0.45f, Up, 1)); _hard.Add(false); At(Spot.Stand, u, -0.75f, Up, 1, Pose.Sit); }
        if (Spots.Count == 0) At(Spot.Stand, W / 2, D / 2, Up); if (b.Own == null) Warmed();
        if (Rock == null) { At(Spot.Stand, W / 2 - 1, 1.5f, Down); At(Spot.Stand, W / 2 + 1.2f, 1.6f, Down); } _whole = Spots.ToArray(); Bare = new bool[Spots.Count];
    }
    /// <summary>Every place where people spend their day indoors has at least a small iron stove along a wall, or out on the floor where no wall is free.</summary>
    void Warmed()
    {
        if (Shell.Cave(_b.Kind) || _b.Kind is BKind.Livery or BKind.Barn or BKind.Kiln or BKind.Foundry or BKind.Blacksmith or BKind.Power or BKind.Quarry or BKind.ClayPit or BKind.Hideout) return; foreach (var f in Items) if (f.Kind is Furn.Stove or Furn.Fireplace or Furn.Oven) return;
        float W = NU / 2f, D = NV / 2f; const float w = 0.7f; var tries = new List<(float s, float u, float v, float rot)>();
        for (var side = 0; side < 4; side++) for (var t = 0.75f; t < (side % 2 == 0 ? W : D) - 0.7f; t += 0.5f) { var (u, v, rot) = side switch { 0 => (t, 0.75f, Down), 1 => (W - 0.75f, t, Left), 2 => (t, D - 0.75f, Up), _ => (0.75f, t, Right) }; if (Fits(Furn.Stove, u, v, w, w, 0, 0.1f) && !Dark(0, u, v, w, w)) tries.Add((MathF.Abs(u - W / 2) * 0.3f + MathF.Abs(v - D * 0.42f), u, v, rot)); }
        for (var u = 1.75f; u < W - 1.5f; u += 0.5f) for (var v = 2.75f; v < D - 1.5f; v += 0.5f) if (Fits(Furn.Stove, u, v, w, w, 0, 0.35f)) tries.Add((20 + Vector2.Distance(new(u, v), new(W / 2, D / 2)), u, v, Up));
        var before = Reach(0); var was = (bool[])Solid[0].Clone(); foreach (var (_, u, v, rot) in tries.OrderBy(t => t.s)) { Put(Furn.Stove, u, v, w, w, rot); if (Open(before, 0, 8, null)) return; Items.RemoveAt(Items.Count - 1); _hard.RemoveAt(_hard.Count - 1); was.CopyTo(Solid[0], 0); }
    }

    readonly List<bool> _hard = new(); readonly bool[][] _base; readonly SpotItem[] _whole;
    /// <summary>Places to sit or lie whose chair or bed is in pieces.</summary>
    public readonly bool[] Bare;

    /// <summary>The barred gate of a strongroom, -1 for none, and whether it stands open.</summary>
    public int Gate = -1; public bool Ajar;

    /// <summary>Goes over the floor again after furniture has been broken or mended. Without a list everything is whole.</summary>
    public void Refit(float[] fit)
    {
        for (var l = 0; l < Levels; l++) _base[l].CopyTo(Solid[l], 0); for (var i = 0; i < Items.Count; i++) if (_hard[i] && !(fit != null && fit[i] <= 0) && !(Ajar && i == Gate)) Fill(Items[i]);
        for (var i = 0; i < _whole.Length; i++)
        {
            var s = _whole[i]; Bare[i] = false; Spots[i] = s; if (fit == null || s.Kind is not (Spot.Seat or Spot.Bed) && s.Pose != Pose.Sit) continue; for (var k = 0; k < Items.Count; k++) { var f = Items[k]; if (fit[k] > 0 || f.Level != s.Level || f.Kind is not (Furn.Chair or Furn.Bench or Furn.Pew or Furn.Bed or Furn.Armchair or Furn.Sofa or Furn.Rocker) || MathF.Abs(f.U - s.U) > f.W / 2 + 0.1f || MathF.Abs(f.V - s.V) > f.D / 2 + 0.1f) continue; Bare[i] = true; if (s.Pose == Pose.Sit) Spots[i] = s with { Pose = Pose.Stand }; break; }
        }
    }

    void Put(Furn k, float u, float v, float w, float d, float rot = 0, int level = 0, bool solid = true)
    {
        var f = new FurnItem(k, u, v, w, d, rot, level); Items.Add(f); _hard.Add(solid); if (solid) Fill(f);
    }
    void Fill(FurnItem f)
    {
        var (_, u, v, w, d, _, level) = f;
        int i0 = (int)MathF.Floor((u - w / 2 + 0.08f) * 2), i1 = (int)MathF.Floor((u + w / 2 - 0.08f) * 2), j0 = (int)MathF.Floor((v - d / 2 + 0.08f) * 2), j1 = (int)MathF.Floor((v + d / 2 - 0.08f) * 2);
        if (i1 < i0) i1 = i0; if (j1 < j0) j1 = j0; // a thin wall lying exactly between two cells still has to stop people
        for (var j = Math.Max(0, j0); j <= Math.Min(NV - 1, j1); j++) for (var i = Math.Max(0, i0); i <= Math.Min(NU - 1, i1); i++) Solid[level][Ix(i, j)] = true;
    }
    void At(Spot k, float u, float v, float rot, int level = 0, Pose pose = Pose.Stand) => Spots.Add(new SpotItem(k, u, v, rot, level, pose));

    void TableSet(float u, float v, int level, int chairs)
    {
        Put(Furn.Table, u, v, 1.1f, 1.1f, 0, level);
        (float du, float dv, float rot)[] c = [(-0.95f, 0, Right), (0.95f, 0, Left), (0, 0.95f, Up), (0, -0.95f, Down)];
        for (var i = 0; i < chairs; i++)
        {
            Put(Furn.Chair, u + c[i].du, v + c[i].dv, 0.45f, 0.45f, c[i].rot, level, false);
            At(Spot.Seat, u + c[i].du, v + c[i].dv, c[i].rot, level, Pose.Sit);
        }
    }

    void Saloon(float W, float D, Rng r)
    {
        Put(Furn.Bar, W - 2.2f, D / 2 + 0.4f, 0.7f, D - 5.4f, 0);
        Put(Furn.Bottles, W - 0.6f, D / 2 + 0.4f, 0.4f, D - 5.4f, Left);
        for (var i = 0; i < 2; i++) At(Spot.Clerk, W - 1.3f, D / 2 - 1.4f + i * 3, Left, 0, Pose.Work);
        for (var i = 0; i < 4; i++) At(Spot.Barstool, W - 3.0f, D / 2 - 2.2f + i * 1.5f, Right, 0, Pose.Drink);
        At(Spot.Customer, W - 3.0f, D / 2 + 3.6f, Right);
        TableSet(2.6f, 3.2f, 0, 4); TableSet(6.2f, 3.2f, 0, 4); TableSet(2.6f, 6.9f, 0, 4); TableSet(6.2f, 6.9f, 0, 4); if (W > 14) { TableSet(9.4f, 3.2f, 0, 4); TableSet(9.4f, 6.9f, 0, 4); TableSet(6.2f, 10.4f, 0, 4); At(Spot.Clerk, W - 1.3f, D / 2 + 4.0f, Left, 0, Pose.Work); Put(Furn.Rug, 6.6f, D - 2.4f, 5.0f, 2.2f, 0, 0, false); At(Spot.Stage, 8.4f, D - 2.2f, Up, 0, Pose.Dance); At(Spot.Stage, 6.0f, D - 3.0f, Up, 0, Pose.Dance); }
        Put(Furn.Piano, 5.2f, D - 0.8f, 1.6f, 0.7f, Up); At(Spot.Stage, 5.2f, D - 1.8f, Down, 0, Pose.Play); At(Spot.Stage, 7.0f, D - 2.2f, Up, 0, Pose.Dance);
        Put(Furn.Stove, W / 2 + 1.4f, D - 1.0f, 0.7f, 0.7f);
        _r = r; Put(Furn.Spittoon, W - 3.4f, D / 2 - 3.0f, 0.3f, 0.3f, 0, 0, false); Put(Furn.Spittoon, W - 3.4f, D / 2 + 1.4f, 0.3f, 0.3f, 0, 0, false); Storey(1, 2, 3, (_, q) => Bedroom(q, 1, true, 1));
    }

    void Store(float W, float D, Rng r)
    {
        Put(Furn.Counter, W / 2 + 1, D - 3.2f, W - 4.6f, 0.7f, Up);
        for (var i = 0; i < 2; i++) { At(Spot.Clerk, W / 2 - 0.6f + i * 2.6f, D - 2.3f, Up, 0, Pose.Work); At(Spot.Customer, W / 2 - 0.6f + i * 2.6f, D - 4.2f, Down); }
        At(Spot.Customer, W / 2 + 0.7f, D - 4.4f, Down);
        for (var i = 0; i < 4; i++) Put(Furn.Shelf, 1.5f + i * 2.5f, D - 0.6f, 2.2f, 0.45f, Up);
        Put(Furn.Shelf, 0.7f, 5.0f, 0.5f, 4.5f, Right); Put(Furn.Shelf, W - 0.7f, 5.0f, 0.5f, 4.5f, Left);
        Put(Furn.Barrel, 2.4f, 1.6f, 0.6f, 0.6f); Put(Furn.Barrel, 3.1f, 1.5f, 0.6f, 0.6f); Put(Furn.Sacks, W - 2.2f, 1.6f, 1.2f, 0.9f);
        Put(Furn.Table, W / 2, 5.0f, 2.2f, 0.9f); Put(Furn.Crate, W - 2.6f, D - 5.4f, 0.8f, 0.8f);
    }

    void Bank(float W, float D)
    {
        // the public side, with the counter and its bars across it
        Put(Furn.Counter, (W + 1.6f) / 2, 4.9f, W - 1.7f, 0.7f, Up); Put(Furn.Cage, (W + 1.6f) / 2, 4.9f, W - 1.7f, 0.7f, Up, 0, false);
        for (var i = 0; i < 2; i++) { At(Spot.Clerk, 4.2f + i * 3, 5.9f, Up, 0, Pose.Work); At(Spot.Customer, 4.2f + i * 3, 3.8f, Down); }
        At(Spot.Stand, 1.2f, 1.7f, Right); // the guard
        Put(Furn.Bench, W - 0.8f, 2.2f, 0.5f, 2.0f, Left); Put(Furn.Plant, 0.7f, 3.4f, 0.5f, 0.5f); Put(Furn.Clock, W - 0.6f, 0.7f, 0.6f, 0.5f, Left);
        // the back: the manager's room on one side, the strongroom behind its gate on the other
        Part(true, 7.5f, 0, W, 0, 1.2f, 6.0f); Part(false, 3.7f, 7.5f, D, 0); Gate = Items.Count; Put(Furn.Gate, 6.5f, 7.5f, 1.0f, 0.2f, Up);
        Put(Furn.Desk, 1.9f, D - 1.8f, 1.6f, 0.8f, Up); At(Spot.Work, 1.9f, D - 0.9f, Up, 0, Pose.Sit); Put(Furn.Cabinet, 0.5f, 8.7f, 0.4f, 1.4f, Right);
        Put(Furn.Safe, 6.85f, D - 0.9f, 2.0f, 1.3f, Up); Put(Furn.Boxes, W - 0.4f, 9.3f, 0.5f, 2.6f, Left); Put(Furn.Boxes, 4.1f, 9.3f, 0.5f, 2.6f, Right);
    }

    void Barbershop(float W, float D)
    {
        /* two chairs before two glasses, the bottles between them, and a bench for whoever is waiting */
        for (var i = 0; i < 2; i++) { var v = 3.0f + i * 2.6f; Put(Furn.Mirror, W - 0.36f, v, 0.3f, 1.3f, Left); Put(Furn.Throne, W - 1.8f, v, 0.8f, 0.8f, Right); At(Spot.Seat, W - 1.8f, v, Right, 0, Pose.Sit); At(i == 0 ? Spot.Clerk : Spot.Work, W - 2.75f, v + 0.1f, Right, 0, Pose.Work); }
        Put(Furn.Bottles, W - 0.4f, 4.3f, 0.4f, 1.0f, Left); Put(Furn.Bench, 0.7f, 3.2f, 0.5f, 2.2f, Right); At(Spot.Customer, 1.6f, 2.0f, Right); At(Spot.Stand, 1.7f, 4.6f, Right); Put(Furn.Coats, 0.4f, 5.2f, 0.2f, 1.0f, Right, 0, false); Put(Furn.Stove, 0.9f, D - 1.0f, 0.7f, 0.7f); Put(Furn.Washstand, 2.6f, D - 0.6f, 0.8f, 0.5f, Up); Put(Furn.Cabinet, 4.2f, D - 0.6f, 1.2f, 0.45f, Up); Put(Furn.Spittoon, 2.9f, 1.4f, 0.3f, 0.3f, 0, 0, false); Put(Furn.Plant, W - 0.6f, 0.8f, 0.5f, 0.5f);
    }

    void Church(float W, float D)
    {
        Put(Furn.Altar, W / 2, D - 1.6f, 1.8f, 0.8f, Up); At(Spot.Clerk, W / 2, D - 0.8f, Up, 0, Pose.Talk); At(Spot.Work, W / 2, D - 2.8f, Down, 0, Pose.Pray);
        for (var row = 0; row < 5; row++)
            for (var side = 0; side < 2; side++)
            {
                var u = side == 0 ? 2.6f : W - 2.6f; var v = 3.2f + row * 2.0f;
                Put(Furn.Pew, u, v, 3.2f, 0.5f, Down);
                for (var k = 0; k < 3; k++) At(Spot.Seat, u - 1.1f + k * 1.1f, v - 0.05f, Down, 0, Pose.Sit);
            }
    }

    void School(float W, float D)
    {
        Put(Furn.Blackboard, W / 2, D - 0.4f, 3.4f, 0.2f, Up); Put(Furn.Desk, W / 2 + 1.8f, D - 1.8f, 1.5f, 0.8f, Up); At(Spot.Clerk, W / 2, D - 1.4f, Up, 0, Pose.Talk);
        for (var row = 0; row < 4; row++)
            for (var c = 0; c < 3; c++)
            {
                float u = 2.0f + c * 3.0f, v = 2.6f + row * 1.8f; Put(Furn.Desk, u, v + 0.7f, 1.1f, 0.5f, Down); At(Spot.Seat, u, v, Down, 0, Pose.Sit);
            }
        Put(Furn.Stove, 1.1f, D - 1.2f, 0.7f, 0.7f);
    }

    void Jail(float W, float D)
    {
        Put(Furn.Desk, 2.6f, 4.2f, 1.8f, 0.9f, Up); At(Spot.Clerk, 2.6f, 5.2f, Up, 0, Pose.Sit); At(Spot.Customer, 2.6f, 2.9f, Down);
        Put(Furn.GunRack, 0.6f, 4.6f, 0.3f, 2.0f, Right); Put(Furn.Desk, 7.2f, 4.2f, 1.6f, 0.9f, Up); At(Spot.Work, 7.2f, 5.2f, Up, 0, Pose.Sit); At(Spot.Work, 5.2f, 2.0f, Up);
        for (var i = 0; i < 3; i++)
        {
            var u0 = 0.3f + i * (W - 0.6f) / 3; var w = (W - 0.6f) / 3;
            Put(Furn.Cell, u0 + w / 2, 6.6f, w, 0.15f, Up); if (i > 0) Put(Furn.Cell, u0, 8.1f, 0.12f, 3.0f, Right);
            Put(Furn.Bench, u0 + w / 2, D - 0.8f, 1.8f, 0.5f, Up); At(Spot.Cell, u0 + w / 2, D - 1.6f, Up, 0, Pose.Sit); At(Spot.Cell, u0 + w / 2 + 0.6f, D - 2.2f, Up);
        }
    }

    void Hall(float W, float D)
    {
        Put(Furn.Desk, W - 3, D - 2.6f, 2.0f, 1.0f, Up); At(Spot.Clerk, W - 3, D - 1.6f, Up, 0, Pose.Sit); At(Spot.Customer, W - 3, D - 4.0f, Down);
        for (var i = 0; i < 2; i++) { Put(Furn.Desk, 4.2f + i * 2.8f, D - 3.2f, 1.5f, 0.8f, Up); At(Spot.Work, 4.2f + i * 2.8f, D - 2.3f, Up, 0, Pose.Sit); }
        for (var i = 0; i < 3; i++) { Put(Furn.Bench, 3.5f, 2.2f + i * 1.6f, 3.4f, 0.5f, Down); At(Spot.Seat, 2.8f, 2.2f + i * 1.6f, Down, 0, Pose.Sit); At(Spot.Seat, 4.2f, 2.2f + i * 1.6f, Down, 0, Pose.Sit); }
        Put(Furn.Cabinet, W - 0.6f, 4.0f, 0.4f, 3.0f, Left);
        Put(Furn.Table, W / 2 + 1, D / 2, 4.5f, 1.4f, 0, 1);
        for (var i = 0; i < 4; i++) { At(Spot.Seat, W / 2 - 0.6f + i * 1.1f, D / 2 - 1.1f, Down, 1, Pose.Sit); Put(Furn.Chair, W / 2 - 0.6f + i * 1.1f, D / 2 - 1.1f, 0.45f, 0.45f, Down, 1, false); }
    }

    void Livery(float W, float D)
    {
        for (var i = 0; i < 4; i++) { Put(Furn.Stall, 1.8f, 2.6f + i * 3.2f, 2.8f, 0.15f, 0); Put(Furn.Stall, W - 1.8f, 2.6f + i * 3.2f, 2.8f, 0.15f, 0); Put(Furn.Hay, 0.9f, 4.2f + i * 3.2f, 1.0f, 0.8f); }
        At(Spot.Clerk, W / 2, 4, Up, 0, Pose.Stand); At(Spot.Customer, W / 2, 2.4f, Down); for (var i = 0; i < 3; i++) At(Spot.Work, W / 2 - 1.5f + i * 1.5f, 7.5f + i, Left, 0, Pose.Dig);
        Put(Furn.Hay, W / 2, D - 1.4f, 3.0f, 1.6f); Put(Furn.Barrel, W / 2 + 3, D - 1.2f, 0.6f, 0.6f);
    }

    void Stalls(float W, float D)
    {
        for (var v = 1.45f; v < D - 2; v += 3) { Put(Furn.Stall, 1.5f, v, 2.6f, 0.15f, 0); Put(Furn.Stall, W - 1.5f, v, 2.6f, 0.15f, 0); } Put(Furn.Hay, W / 2 - 1.8f, D - 1.2f, 3.0f, 1.6f); Put(Furn.Hay, W / 2 + 1.6f, D - 1.1f, 2.2f, 1.4f); Put(Furn.Barrel, W / 2 + 3.2f, D - 0.8f, 0.6f, 0.6f);
        At(Spot.Work, W / 2, D * 0.55f, Down, 0, Pose.Dig); At(Spot.Stand, W / 2, D * 0.35f, Down);
    }

    void Station(float W, float D)
    {
        Put(Furn.Counter, W - 4.2f, D - 3.0f, 4.0f, 0.7f, Up); At(Spot.Clerk, W - 4.6f, D - 2.1f, Up, 0, Pose.Work); At(Spot.Clerk, W - 3.0f, D - 2.1f, Up, 0, Pose.Work); At(Spot.Customer, W - 4.6f, D - 4.1f, Down); At(Spot.Customer, W - 3.2f, D - 4.1f, Down);
        for (var i = 0; i < 2; i++) { Put(Furn.Bench, 3 + i * 3.6f, D / 2, 2.6f, 0.5f, Up); At(Spot.Seat, 2.4f + i * 3.6f, D / 2, Up, 0, Pose.Sit); At(Spot.Seat, 3.6f + i * 3.6f, D / 2, Up, 0, Pose.Sit); }
        Put(Furn.Crate, 1.2f, D - 1.2f, 1.2f, 1.2f); Put(Furn.Crate, 2.6f, D - 1.0f, 1.0f, 1.0f); Put(Furn.Sacks, 4.4f, D - 1.0f, 1.6f, 0.9f); Put(Furn.Desk, W - 1.2f, D - 1.0f, 1.2f, 0.7f, Up);
    }

    void Shop(BKind k, float W, float D, Rng r)
    {
        // a counter near the door for anything that deals with the public, and a workshop behind it
        var retail = Specs.Retail(k);
        var v0 = 2.2f;
        if (retail)
        {
            Put(Furn.Counter, W / 2 + 1.0f, 3.2f, W - 4.4f, 0.6f, Up); At(Spot.Clerk, W / 2 + 1, 4.1f, Up, 0, Pose.Work);
            At(Spot.Customer, W / 2 + 0.4f, 2.2f, Down); At(Spot.Customer, W / 2 + 1.8f, 2.2f, Down); v0 = 5.0f;
        }
        else { At(Spot.Clerk, 2.0f, 2.4f, Up); At(Spot.Customer, W / 2, 1.8f, Down); }
        var main = k switch
        {
            BKind.Blacksmith => Furn.Anvil, BKind.Gunsmith => Furn.GunRack, BKind.Bakery => Furn.Oven, BKind.Tailor => Furn.Sewing, BKind.Leather => Furn.Table, BKind.Carpenter => Furn.Table, BKind.Doctor => Furn.Bed,
            BKind.Undertaker => Furn.Coffin, BKind.News => Furn.Press, BKind.Power => Furn.Dynamo, BKind.Foundry => Furn.Furnace, BKind.Kiln => Furn.Furnace, BKind.Sawmill => Furn.Saw, BKind.Mill => Furn.Millstone, BKind.Distillery => Furn.Still,
            BKind.CoalMine or BKind.IronMine or BKind.CopperMine or BKind.GoldMine => Furn.Shaft, _ => Furn.Table,
        };
        var pose = k switch { BKind.Blacksmith or BKind.Carpenter or BKind.Undertaker or BKind.Foundry => Pose.Hammer, BKind.Power or BKind.Kiln => Pose.Dig, _ when Specs.IsMine(k) => Pose.Dig, _ => Pose.Work };
        var n = Math.Max(1, Math.Min(4, b_Workers(_b)));
        if (k == BKind.Power)
        {
            // steam in the boiler, an engine with a flywheel, a belt to the dynamo, and the switchboard on the back wall
            Put(Furn.Dynamo, 4.0f, 6.0f, 4.6f, 2.4f, Up); Put(Furn.Furnace, W - 2.6f, D - 3.4f, 2.4f, 2.8f, Up); Put(Furn.Board, 4.0f, D - 0.45f, 2.6f, 0.4f, Up); Put(Furn.Sacks, W - 0.9f, 4.4f, 1.1f, 1.6f); Put(Furn.WoodBox, W - 1.0f, 2.4f, 0.8f, 0.7f);
            At(Spot.Work, 4.0f, D - 1.5f, Up, 0, Pose.Work); At(Spot.Work, W - 2.6f, D - 5.5f, Up, 0, Pose.Dig); At(Spot.Work, 2.6f, 4.1f, Up, 0, Pose.Work); n = 0;
        }
        for (var i = 0; i < n; i++)
        {
            float span = D - v0 - 1.6f, u = i % 2 == 0 ? W * 0.3f : W * 0.72f, v = v0 + 0.9f + (n <= 2 ? span * 0.35f : (i / 2) * Math.Max(2.4f, span * 0.5f));
            v = Math.Min(v, D - 1.9f);
            var (fw, fd) = main switch { Furn.Anvil => (0.7f, 0.4f), Furn.GunRack => (1.6f, 0.7f), Furn.Oven => (1.8f, 1.4f), Furn.Furnace => (2.2f, 1.8f), Furn.Press => (1.8f, 1.2f), Furn.Dynamo => (2.4f, 1.8f), Furn.Saw => (3.4f, 1.2f), Furn.Still => (1.6f, 1.6f), Furn.Millstone => (1.8f, 1.8f), Furn.Coffin => (0.8f, 2.0f), Furn.Shaft => (2.2f, 2.2f), Furn.Bed => (1.1f, 2.0f), _ => (1.8f, 0.8f) };
            if (main == Furn.Shaft && i > 0) { At(Spot.Work, W / 2 - 1.5f + i, D - 1.2f, Up, 0, pose); continue; }
            Put(main, u, v, fw, fd, Up);
            At(Spot.Work, u, v - fd / 2 - 0.5f, Down, 0, pose);
            if (main == Furn.Bed) At(Spot.Bed, u, v, Up, 0, Pose.Sleep);
        }
        if (k == BKind.Junk) { /* everything anybody ever threw out */ Put(Furn.Shelf, W - 0.7f, D - 5.0f, 0.5f, 2.2f, Left); Put(Furn.Crate, 3.2f, D - 0.9f, 0.9f, 0.9f); Put(Furn.Crate, 4.2f, D - 0.9f, 0.9f, 0.9f); Put(Furn.Crate, 5.4f, D - 0.9f, 0.9f, 0.9f); Put(Furn.Sacks, 6.9f, D - 0.9f, 1.2f, 0.9f); Put(Furn.Cabinet, 8.4f, D - 0.6f, 1.2f, 0.5f, Up); Put(Furn.Barrel, 0.8f, D - 2.2f, 0.6f, 0.6f); Put(Furn.Barrel, 0.8f, D - 3.0f, 0.6f, 0.6f); Put(Furn.Trunk, 0.8f, D - 4.2f, 0.6f, 1.1f, Right); Put(Furn.Sacks, 0.9f, D - 5.6f, 0.9f, 1.1f); Put(Furn.Chair, 3.0f, D - 2.4f, 0.5f, 0.5f, 2.2f); }
        if (k == BKind.Blacksmith) Put(Furn.Forge, W / 2, D - 1.0f, 1.8f, 1.2f, Up);
        Put(Furn.Shelf, W - 0.7f, D - 2.0f, 0.5f, 2.4f, Left); if (Levels == 1) Put(Furn.Crate, 1.0f, D - 1.0f, 0.9f, 0.9f); Put(Furn.Barrel, 2.0f, D - 0.9f, 0.6f, 0.6f);
        for (var l = 1; l < Levels; l++) { for (var i = 0; i < 3; i++) Put(Furn.Sacks, W - 1.4f, 1.6f + i * 1.8f, 1.2f, 0.9f, 0, l); Put(Furn.Crate, 4.0f, D - 1.2f, 1.1f, 1.1f, 0, l); Put(Furn.Barrel, 5.4f, D - 1.0f, 0.6f, 0.6f, 0, l); }
    }
    static int b_Workers(Building b) { var n = 0; foreach (var j in b.Spec.Jobs) n += j.n; return n; }

    public bool Blocked(int level, float u, float v)
    {
        int i = (int)MathF.Floor(u * 2), j = (int)MathF.Floor(v * 2);
        if (i < 0 || j < -Pre || i >= NU || j >= NV) return true;
        return Solid[Math.Clamp(level, 0, Levels - 1)][Ix(i, j)];
    }

    /// <summary>Breadth-first walk across the floor. The grids are tiny, so nothing cleverer is needed.</summary>
    public List<Vector2> Walk(int level, Vector2 from, Vector2 to)
    {
        var path = new List<Vector2>();
        var rows = NV + Pre; int Cell(Vector2 p) => Ix(Math.Clamp((int)(p.X * 2), 0, NU - 1), Math.Clamp((int)MathF.Floor(p.Y * 2), -Pre, NV - 1));
        int a = Cell(from), g = Cell(to); if (a == g) { path.Add(to); return path; }
        Span<int> prev = stackalloc int[NU * rows]; prev.Fill(-1);
        Span<int> q = stackalloc int[NU * rows]; int h = 0, t = 0; q[t++] = a; prev[a] = a;
        var solid = Solid[Math.Clamp(level, 0, Levels - 1)]; var found = false;
        if (solid[a]) // getting up from a bed or a bench: any free place close beside it will do to start from
            for (var ring = 1; ring <= 3; ring++) for (var dy = -ring; dy <= ring; dy++) for (var dx = -ring; dx <= ring; dx++) { int nx = a % NU + dx, ny = a / NU + dy; if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != ring || dx * dx + dy * dy > 7 || nx < 0 || ny < 0 || nx >= NU || ny >= rows) continue; var n = ny * NU + nx; if (prev[n] >= 0 || solid[n]) continue; prev[n] = a; q[t++] = n; if (n == g) found = true; }
        while (h < t && !found)
        {
            var c = q[h++]; int cx = c % NU, cy = c / NU;
            for (var k = 0; k < 8; k++)
            {
                int dx = k switch { 0 => 1, 1 => -1, 4 or 5 => 1, 6 or 7 => -1, _ => 0 }, dy = k switch { 2 => 1, 3 => -1, 4 or 6 => 1, 5 or 7 => -1, _ => 0 };
                int nx = cx + dx, ny = cy + dy; if (nx < 0 || ny < 0 || nx >= NU || ny >= rows) continue;
                var n = ny * NU + nx; if (prev[n] >= 0) continue;
                if (n == g) { prev[n] = c; found = true; break; }
                if (solid[n]) continue;
                if (k >= 4 && (solid[cy * NU + nx] || solid[ny * NU + cx])) continue;
                prev[n] = c; q[t++] = n;
            }
        }
        if (!found) // the middle of a bed or a counter cannot be stood on: go to the nearest place beside it
        {
            float Away(int c) { float x = (c % NU + 0.5f) / 2 - to.X, y = (c / NU - Pre + 0.5f) / 2 - to.Y; return x * x + y * y; }
            var near = a; var best = Away(a); for (var i = 0; i < t; i++) { var d = Away(q[i]); if (d < best) { best = d; near = q[i]; } } g = near; if (g == a) { path.Add(to); return path; }
        }
        for (var c = g; c != a; c = prev[c]) path.Add(new Vector2((c % NU + 0.5f) / 2, (c / NU - Pre + 0.5f) / 2));
        path.Reverse(); if (found) path[^1] = to; else path.Add(to); return path;
    }
}
