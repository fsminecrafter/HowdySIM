namespace HowdySim.Sim;

/// <summary>The rooms of those who have little and of those who have a great deal: one-roomed shops, bunks by the dozen, tenements, and on the other side of town the villas and the emporium.</summary>
public sealed partial class Layout
{
    void RowHouse(float W, float D)
    {
        // one room behind the other: the kitchen where everything happens, and two chambers at the back
        const float w = 5.0f; Part(true, w, 0, W, 0, 1.0f, 4.0f); Part(false, 3.0f, w, D, 0); Put(Furn.Stove, W - 0.75f, 3.5f, 0.8f, 0.8f, Left); At(Spot.Work, W - 1.6f, 3.5f, Right, 0, Pose.Work); TableSet(1.6f, 2.5f, 0, 4);
        Bedroom(new(Face, w + Thin, 2.92f, D - Face, 0, 1), 2, true, 0); Bedroom(new(3.08f, w + Thin, W - Face, D - Face, 0, 1), 2, true, 0); var live = new Room(Face, Face, W - Face, w - Thin, 0, -1);
        Tuck(Furn.Sink, 1.0f, 0.5f, live); Tuck(Furn.Shelf, 0.9f, 0.36f, live); Tuck(Furn.WoodBox, 0.6f, 0.45f, live); Tuck(Furn.Coats, 0.8f, 0.2f, live); Hang(live, 1);
    }

    void Tenement(float W, float D)
    {
        // one kitchen for the whole house below, and a door to every family above
        const float w = 7.5f; Part(true, w, 2.5f, W, 0, 5.0f); Part(false, 2.5f, w, D, 0); Board(3.0f, 3.7f, 1.1f, 3.4f, 0, 3); Board(W - 2.4f, 3.7f, 1.1f, 3.4f, 0, 3);
        foreach (var u in new[] { W - 1.5f, W - 3.6f }) { Put(Furn.Stove, u, w + 0.6f, 0.9f, 0.75f, Down); At(Spot.Work, u, w + 1.45f, Up, 0, Pose.Work); } Put(Furn.Table, 6.0f, D - 2.2f, 2.0f, 0.9f);
        var front = new Room(Face, Face, W - Face, w - Thin, 0, -1); var cook = new Room(2.58f, w + Thin, W - Face, D - Face, 0, 1); Tuck(Furn.Coats, 1.0f, 0.2f, front); Tuck(Furn.Coats, 1.0f, 0.2f, front); Tuck(Furn.Spittoon, 0.3f, 0.3f, front); Tuck(Furn.Barrel, 0.6f, 0.6f, front);
        Tuck(Furn.Sink, 1.1f, 0.5f, cook); Tuck(Furn.Sink, 1.1f, 0.5f, cook); Tuck(Furn.Tub, 1.6f, 0.75f, cook); Tuck(Furn.WoodBox, 0.8f, 0.5f, cook); Tuck(Furn.Shelf, 1.2f, 0.36f, cook); Hang(front, 1);
        for (var l = 1; l < Levels; l++) Storey(l, 3, 2, (i, q) => { var two = i is 2 or 3; Bedroom(q, two ? 2 : 1, two, 0); });
    }

    void Townhouse(float W, float D)
    {
        // parlour to the street, kitchen behind it, the family on the first floor and the children under the roof
        var w = Foot + 1.0f; Part(true, w, 2.5f, W, 0, 3.0f); Part(false, 2.5f, w, D, 0); Put(Furn.Fireplace, W - 1.5f, w - 0.4f, 1.5f, 0.6f, Up); Put(Furn.Stove, W - 1.5f, w + 0.55f, 0.8f, 0.7f, Down); At(Spot.Work, W - 1.5f, w + 1.4f, Up, 0, Pose.Work); TableSet(4.3f, w + 2.2f, 0, 3);
        Put(Furn.Rug, W - 1.7f, 3.4f, 2.4f, 2.6f, 0, 0, false); Seat(Furn.Sofa, W - 0.75f, 3.4f, 0.76f, 1.8f, Left, 0, 2); Seat(Furn.Armchair, W - 2.9f, 4.3f, 0.74f, 0.74f, Right, 0); Put(Furn.SideTable, W - 2.9f, 3.4f, 0.45f, 0.45f); var live = new Room(Face, Face, W - Face, w - Thin, 0, -1); var cook = new Room(2.58f, w + Thin, W - Face, D - Face, 0, 1);
        Tuck(Furn.Bookcase, 1.2f, 0.38f, live); Tuck(Furn.Clock, 0.5f, 0.34f, live); Tuck(Furn.Phonograph, 0.55f, 0.55f, live); Tuck(Furn.Coats, 0.8f, 0.2f, live); Tuck(Furn.Plant, 0.45f, 0.45f, live); Tuck(Furn.Sink, 1.1f, 0.5f, cook); Tuck(Furn.Cabinet, 1.2f, 0.42f, cook); Tuck(Furn.WoodBox, 0.7f, 0.45f, cook); Hang(live, 3);
        Storey(1, 2, 2, (i, q) => { if (i == 0) Study(q); else if (i == 2) Bath(q); else Bedroom(q, i == 3 ? 2 : 1, i == 3, 2); }); if (Levels > 2) Storey(2, 2, 2, (i, q) => { if (i < 3) Bedroom(q, 1, false, 1); else { Tuck(Furn.Trunk, 0.9f, 0.5f, q); Tuck(Furn.Trunk, 0.9f, 0.5f, q); Tuck(Furn.Crate, 0.8f, 0.8f, q); Tuck(Furn.Wardrobe, 1.05f, 0.55f, q); } });
    }
    void Study(Room q) { _own = true; Put(Furn.Rug, q.U, q.V, 1.8f, 2.2f, 0, q.Level, false); Tuck(Furn.Desk, 1.3f, 0.7f, q); Tuck(Furn.Bookcase, 1.3f, 0.38f, q); Tuck(Furn.Bookcase, 1.3f, 0.38f, q); Tuck(Furn.Armchair, 0.74f, 0.74f, q); Tuck(Furn.Plant, 0.45f, 0.45f, q); Hang(q, 2); _own = false; }

    void Villa(float W, float D)
    {
        // a dining room and a parlour on either side of the hall, and the cook out of sight at the back
        const float w = 7.0f, p = 8.0f; Part(true, w, 2.5f, W, 0, 3.0f, 9.5f); Part(false, 2.5f, w, D, 0); Part(false, p, 0, w, 0, 3.0f); Put(Furn.Fireplace, W - 1.3f, w - 0.4f, 1.5f, 0.6f, Up); Put(Furn.Stove, W - 1.5f, w + 0.6f, 0.9f, 0.75f, Down); At(Spot.Work, W - 1.5f, w + 1.45f, Up, 0, Pose.Work);
        Put(Furn.Rug, 3.1f, 3.2f, 2.8f, 4.0f, 0, 0, false); Board(3.1f, 3.2f, 1.1f, 3.0f, 0, 3); Put(Furn.Rug, 10.0f, 3.6f, 2.6f, 2.6f, 0, 0, false); Seat(Furn.Sofa, W - 0.75f, 3.5f, 0.76f, 1.8f, Left, 0, 2); Seat(Furn.Armchair, 9.1f, 4.8f, 0.74f, 0.74f, Up, 0); Put(Furn.SideTable, 10.1f, 3.5f, 0.5f, 0.5f); Put(Furn.Table, 6.0f, 9.4f, 1.8f, 0.9f);
        var dine = new Room(Face, Face, p - Thin, w - Thin, 0, -1); var salon = new Room(p + Thin, Face, W - Face, w - Thin, 0, -1); var cook = new Room(2.58f, w + Thin, W - Face, D - Face, 0, 1); if (!Tuck(Furn.Piano, 1.6f, 0.7f, salon)) Tuck(Furn.Phonograph, 0.55f, 0.55f, salon); Tuck(Furn.Bookcase, 1.2f, 0.38f, salon); Tuck(Furn.Plant, 0.45f, 0.45f, salon); Tuck(Furn.Cabinet, 1.4f, 0.42f, dine); Tuck(Furn.Clock, 0.5f, 0.34f, dine); Tuck(Furn.Coats, 0.9f, 0.2f, dine); Tuck(Furn.Plant, 0.45f, 0.45f, dine);
        Tuck(Furn.Sink, 1.2f, 0.5f, cook); Tuck(Furn.Cabinet, 1.2f, 0.42f, cook); Tuck(Furn.Shelf, 1.2f, 0.36f, cook); Tuck(Furn.WoodBox, 0.7f, 0.45f, cook); Hang(dine, 3); Hang(salon, 2); Storey(1, 3, 2, (i, q) => { if (i == 0) Bath(q); else Bedroom(q, i == 5 ? 2 : 1, i == 5, 2); });
    }

    void CornerShop(float W, float D)
    {
        Put(Furn.Counter, W / 2 + 0.6f, D - 3.2f, W - 2.6f, 0.6f, Up); At(Spot.Clerk, W / 2 + 0.2f, D - 2.3f, Up, 0, Pose.Work); At(Spot.Customer, W / 2, D - 4.2f, Down); At(Spot.Customer, W / 2 + 1.4f, D - 4.2f, Down); foreach (var u in new[] { 2.2f, 4.6f }) Put(Furn.Shelf, u, D - 0.6f, 2.2f, 0.45f, Up);
        Put(Furn.Barrel, 0.9f, 1.3f, 0.6f, 0.6f); Put(Furn.Crate, 0.9f, 2.3f, 0.8f, 0.8f); Put(Furn.Sacks, W - 0.95f, 1.4f, 1.1f, 0.9f); Put(Furn.Barrel, W - 0.8f, 2.6f, 0.6f, 0.6f);
    }

    void Emporium(float W, float D)
    {
        // everything in the world below, clothes and furniture above, and a carpet to walk on in between
        Put(Furn.Counter, W / 2 + 1.5f, D - 3.2f, W - 6.0f, 0.7f, Up); foreach (var u in new[] { 6.5f, 10.0f }) { At(Spot.Clerk, u, D - 2.3f, Up, 0, Pose.Work); At(Spot.Customer, u, D - 4.2f, Down); } At(Spot.Customer, 8.2f, D - 4.3f, Down); for (var i = 0; i < 4; i++) Put(Furn.Shelf, 4.3f + i * 2.5f, D - 0.6f, 2.2f, 0.45f, Up);
        Put(Furn.Shelf, 0.7f, 4.4f, 0.5f, 4.5f, Right); Put(Furn.Shelf, W - 0.7f, 5.6f, 0.5f, 6.5f, Left); Put(Furn.Rug, W / 2 + 0.5f, 5.0f, 1.8f, 7.0f, 0, 0, false); foreach (var (u, v) in new[] { (3.6f, 3.4f), (3.6f, 6.4f), (11.0f, 3.4f), (11.0f, 6.4f) }) Put(Furn.Table, u, v, 2.4f, 1.1f); Put(Furn.Plant, 5.4f, 0.9f, 0.45f, 0.45f); Put(Furn.Plant, 9.8f, 0.9f, 0.45f, 0.45f);
        Put(Furn.Rug, 8.4f, 5.4f, 5.0f, 4.0f, 0, 1, false); Seat(Furn.Sofa, 8.4f, 4.6f, 1.8f, 0.78f, Down, 1, 2); Seat(Furn.Armchair, 6.4f, 5.6f, 0.76f, 0.76f, Right, 1); Seat(Furn.Armchair, 10.4f, 5.6f, 0.76f, 0.76f, Left, 1); foreach (var v in new[] { 2.6f, 4.4f, 6.2f }) Put(Furn.Mirror, W - 0.36f, v, 0.3f, 1.3f, Left, 1); foreach (var v in new[] { 2.4f, 4.6f }) Put(Furn.Wardrobe, 0.6f, v, 0.55f, 1.4f, Right, 1);
        for (var i = 0; i < 3; i++) Put(Furn.Shelf, 5.6f + i * 2.7f, D - 0.6f, 2.2f, 0.45f, Up, 1); Put(Furn.Counter, 8.4f, D - 3.4f, 3.4f, 0.7f, Up, 1); At(Spot.Work, 7.8f, D - 2.5f, Up, 1, Pose.Work); At(Spot.Work, 9.2f, D - 2.5f, Up, 1, Pose.Work); Put(Furn.Table, 4.2f, 8.0f, 2.2f, 1.0f, 0, 1); Put(Furn.Table, 11.6f, 8.6f, 1.8f, 1.0f, 0, 1);
    }

    void Grog(float W, float D)
    {
        Put(Furn.Bar, W - 2.0f, 5.2f, 0.7f, 4.0f, 0); Put(Furn.Bottles, W - 0.6f, 5.2f, 0.4f, 3.2f, Left); At(Spot.Clerk, W - 1.25f, 5.0f, Left, 0, Pose.Work); for (var i = 0; i < 3; i++) At(Spot.Barstool, W - 2.8f, 3.9f + i * 1.2f, Right, 0, Pose.Drink); At(Spot.Customer, W - 2.8f, 7.5f, Right);
        TableSet(1.8f, 3.0f, 0, 3); TableSet(1.8f, 6.2f, 0, 4); Put(Furn.Barrel, 0.8f, D - 0.8f, 0.6f, 0.6f); Put(Furn.Barrel, 1.6f, D - 0.8f, 0.6f, 0.6f); Put(Furn.Crate, 2.6f, D - 0.8f, 0.8f, 0.8f); Put(Furn.Spittoon, W - 3.4f, 5.7f, 0.3f, 0.3f, 0, 0, false);
    }

    void Flophouse(float W, float D)
    {
        foreach (var v in new[] { 3.6f, 5.3f, 7.0f, 8.7f, 10.4f }) { Bed(1.32f, v, 0, Right, 1.0f, 1); Bed(W - 1.32f, v, 0, Left, 1.0f, 1); }
        Put(Furn.Counter, W - 1.5f, 2.1f, 1.9f, 0.6f, Up); At(Spot.Clerk, W - 1.6f, 2.75f, Up, 0, Pose.Work); At(Spot.Customer, W - 1.7f, 1.2f, Down); At(Spot.Customer, 5.6f, 1.6f, Down); Board(4.5f, 5.6f, 0.9f, 2.4f, 0, 2); Put(Furn.Stove, 4.5f, 8.6f, 0.8f, 0.8f, Up); At(Spot.Work, 4.5f, 9.6f, Up, 0, Pose.Work);
        Put(Furn.WoodBox, 4.5f, D - 0.7f, 0.8f, 0.5f, Up); Put(Furn.Coats, 0.4f, 1.6f, 0.2f, 1.6f, Right, 0, false); Put(Furn.Spittoon, 3.0f, 2.2f, 0.3f, 0.3f, 0, 0, false);
    }
}
