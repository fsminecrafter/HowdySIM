using System.Numerics;

namespace HowdySim.Sim;

/// <summary>
/// How houses are divided up. A dwelling has a room to live in, a kitchen by the chimney and proper bedrooms with doors;
/// upstairs a corridor runs from the stairs with rooms on either side of it. Beds stand with the head to the outer wall,
/// one or two to a room, and the rest of the furniture finds its own place along the walls.
/// </summary>
public sealed partial class Layout
{
    /// <summary>A room by the inside faces of its walls. Far says which wall the beds have their heads against: +1 the back one, -1 the front one.</summary>
    readonly record struct Room(float U0, float V0, float U1, float V1, int Level, int Far) { public float W => U1 - U0; public float D => V1 - V0; public float U => (U0 + U1) / 2; public float V => (V0 + V1) / 2; }
    Building _b; Rng _r; List<Win> _win; bool _own; // _own: a bedroom is being furnished, whose chair is for whoever sleeps there
    const float Face = 0.26f, Thin = 0.08f;

    public static bool Flat(Furn k) => k is Furn.Rug or Furn.Picture or Furn.Frame or Furn.Antlers;
    static bool High(Furn k) => k is Furn.Wardrobe or Furn.Cabinet or Furn.Shelf or Furn.Bookcase or Furn.Clock or Furn.Bottles or Furn.GunRack or Furn.Coats;

    /// <summary>A partition with doorways a metre wide in it. Doors are given by where they begin, on the half metre.</summary>
    void Part(bool across, float at, float from, float to, int level, params float[] doors)
    {
        var a = from; foreach (var d in doors.Append(float.MaxValue).Order())
        {
            var end = Math.Min(to, d); if (end - a > 0.05f) { if (across) Put(Furn.Wall, (a + end) / 2, at, end - a, 0.15f, 0, level); else Put(Furn.Wall, at, (a + end) / 2, 0.15f, end - a, 0, level); } if (d >= to) break;
            if (across) Put(Furn.Frame, d + 0.5f, at, 1.0f, 0.15f, 0, level, false); else Put(Furn.Frame, at, d + 0.5f, 0.15f, 1.0f, 0, level, false); a = d + 1;
        }
    }

    /// <summary>A bed of any width. The spots to lie on are given by how many are to sleep in it.</summary>
    void Bed(float u, float v, int level, float rot, float wide, int sleepers)
    {
        var along = MathF.Abs(MathF.Cos(rot)) > 0.5f; Put(Furn.Bed, u, v, along ? 2.0f : wide, along ? wide : 2.0f, rot, level);
        for (var i = 0; i < sleepers; i++) { var o = sleepers == 1 ? 0 : (i == 0 ? -1 : 1) * wide / 4; At(Spot.Bed, u + (along ? 0 : o), v + (along ? o : 0), rot, level, Pose.Sleep); }
    }
    void Seat(Furn k, float u, float v, float w, float d, float rot, int level, int seats = 1, bool solid = true)
    {
        Put(k, u, v, w, d, rot, level, solid); var x = w > d; for (var i = 0; i < seats; i++) { var o = seats == 1 ? 0 : (i - (seats - 1) / 2f) * 0.62f; At(Spot.Seat, u + (x ? o : 0), v + (x ? 0 : o), rot, level, Pose.Sit); }
    }
    /// <summary>A long table with chairs down both sides.</summary>
    void Board(float u, float v, float w, float d, int level, int aside)
    {
        Put(Furn.Table, u, v, w, d, 0, level); var x = w >= d; var len = x ? w : d;
        for (var i = 0; i < aside; i++) for (var s = -1; s <= 1; s += 2) { var o = (i + 0.5f) / aside * len - len / 2; var off = ((x ? d : w) / 2 + 0.38f) * s; var rot = x ? s < 0 ? Down : Up : s < 0 ? Right : Left; Seat(Furn.Chair, u + (x ? o : off), v + (x ? off : o), 0.45f, 0.45f, rot, level, 1, false); }
    }

    /// <summary>Furnishes a bedroom. Kind of bed: one for one, one for two, or two apart.</summary>
    void Bedroom(Room q, int sleepers, bool couple, int fine)
    {
        var rot = q.Far > 0 ? Up : Down; var wall = q.Far > 0 ? q.V1 : q.V0; var v = wall - q.Far * 1.03f; var head = wall - q.Far * 0.24f; var l = q.Level; var side = _r.Chance(0.5f) ? 1 : -1; _own = true;
        if (couple)
        {
            var u = q.W > 3.9f && _r.Chance(0.35f) ? (side > 0 ? q.U1 - 1.55f : q.U0 + 1.55f) : q.U; var narrow = q.W < 2.84f; if (narrow) u = side > 0 ? q.U1 - 0.86f : q.U0 + 0.86f; /* no room on both sides: against the wall, with one side to get out */ Put(Furn.Rug, u, v - q.Far * 0.75f, 2.4f, 1.5f, 0, l, false); Bed(u, v, l, rot, 1.6f, Math.Max(1, sleepers));
            if (narrow) Put(Furn.Nightstand, u - side * 1.06f, head, 0.42f, 0.40f, rot, l); else if (q.W > 2.8f) { Put(Furn.Nightstand, u - 1.06f, head, 0.42f, 0.40f, rot, l); if (q.W > 3.1f) Put(Furn.Nightstand, u + 1.06f, head, 0.42f, 0.40f, rot, l); }
        }
        else if (sleepers == 1)
        {
            var u = side > 0 ? q.U1 - 0.64f : q.U0 + 0.64f; Bed(u, v, l, rot, 1.1f, 1); Put(Furn.Nightstand, u - side * 0.80f, head, 0.42f, 0.40f, rot, l); Put(Furn.Rug, u - side * 1.25f, v - q.Far * 0.2f, 1.2f, 1.7f, 0, l, false);
        }
        else { Bed(q.U0 + 0.64f, v, l, rot, 1.1f, 1); Bed(q.U1 - 0.64f, v, l, rot, 1.1f, 1); if (q.W > 2.9f) Put(Furn.Nightstand, q.U, head, 0.46f, 0.40f, rot, l); if (q.W > 3.3f) Put(Furn.Rug, q.U, v - q.Far * 0.35f, 1.1f, 1.6f, 0, l, false); }
        Tuck(Furn.Wardrobe, 1.05f, 0.55f, q); Tuck(Furn.Dresser, 0.95f, 0.45f, q); if (fine > 0) Tuck(Furn.Washstand, 0.65f, 0.42f, q); if (sleepers > 1 || fine == 0) Tuck(Furn.Trunk, 0.85f, 0.5f, q);
        if (fine > 1 && q.D > 4.2f) Tuck(Furn.Armchair, 0.72f, 0.72f, q); else Tuck(Furn.Chair, 0.45f, 0.45f, q); if (fine > 1) Tuck(Furn.Plant, 0.4f, 0.4f, q); Hang(q, fine > 0 ? 2 : 1); _own = false;
    }

    /// <summary>
    /// A floor of rooms: a passage along the stairs on the left, a corridor across the house, and rooms in front of it and
    /// behind it. Three rows of rooms take two corridors. Every room is furnished by <paramref name="fit"/>, front row first.
    /// </summary>
    void Storey(int level, int cols, int rows, Action<int, Room> fit)
    {
        float W = NU / 2f, D = NV / 2f; const float hall = 2.5f, lane = 1.5f; static float Half(float x) => MathF.Floor(x * 2) / 2; var each = (W - hall) / cols; var cuts = new List<(float a, float b, int far, float wall)>();
        if (rows == 2) { var c = MathF.Floor((D - lane) / 2 * 2) / 2; Part(true, c, hall, W, level, Doors(c)); Part(true, c + lane, hall, W, level, Doors(c + lane)); cuts.Add((Face, c - Thin, -1, c)); cuts.Add((c + lane + Thin, D - Face, 1, c + lane)); }
        else { var deep = Half((D - 2 * lane) / 3); float c = deep, e = D - deep - lane; Part(true, c, hall, W, level, Doors(c)); Part(true, c + lane, hall, W, level, Doors(c + lane)); Part(true, e, hall, W, level); Part(true, e + lane, hall, W, level, Doors(e + lane)); cuts.Add((Face, c - Thin, -1, c)); cuts.Add((c + lane + Thin, e - Thin, 1, c + lane)); cuts.Add((e + lane + Thin, D - Face, 1, e + lane)); }
        float[] Doors(float at) { var l = new float[cols]; for (var i = 0; i < cols; i++) l[i] = Half(hall + (i + 0.5f) * each - 0.5f); return l; }
        var n = 0; foreach (var (a, b, far, _) in cuts) { var v0 = a == Face ? 0 : a - Thin; var v1 = b == D - Face ? D : b + Thin; Part(false, hall, v0, v1, level); for (var i = 1; i < cols; i++) Part(false, Half(hall + i * each), v0, v1, level); }
        foreach (var (a, b, far, _) in cuts) for (var i = 0; i < cols; i++) fit(n++, new Room((i == 0 ? hall : Half(hall + i * each)) + Thin, a, i == cols - 1 ? W - Face : Half(hall + (i + 1) * each) - Thin, b, level, far));
        _own = true; var nook = new Room(Face, Face, hall - Thin, Math.Min(Foot - 1, cuts[0].wall - 0.2f), level, -1); if (Balcony) { Tuck(Furn.Plant, 0.4f, 0.4f, nook); } else { Tuck(Furn.Desk, 1.1f, 0.6f, nook); Tuck(Furn.Bookcase, 1.0f, 0.35f, nook); } Tuck(Furn.Armchair, 0.72f, 0.72f, nook); _own = false;
        if (cols > 1 && W > 10) { Put(Furn.Rug, (hall + W) / 2, cuts[0].wall + lane / 2, W - hall - 1.2f, 0.9f, 0, level, false); Tuck(Furn.SideTable, 0.45f, 0.45f, new Room(W - 1.2f, cuts[0].wall + Thin, W - Face, cuts[0].wall + lane - Thin, level, 1)); }
    }

    // ------------------------------------------------------------------ what the player puts in

    static bool Loose(Furn k) => Flat(k) || k is Furn.Chair or Furn.Bedroll or Furn.Coats;
    /// <summary>Sets down one piece of the player's own, with the places to sit, lie or work that go with it.</summary>
    void Bring(FurnItem f)
    {
        Items.Add(f); _hard.Add(!Loose(f.Kind)); if (!Loose(f.Kind)) Fill(f); float c = MathF.Cos(f.Rot), s = MathF.Sin(f.Rot); switch (f.Kind)
        {
            case Furn.Bed: case Furn.Bedroll: { var along = f.W > f.D; var wide = along ? f.D : f.W; if (wide > 1.4f) foreach (var o in new[] { -wide / 4, wide / 4 }) At(Spot.Bed, f.U + (along ? 0 : o), f.V + (along ? o : 0), f.Rot, f.Level, Pose.Sleep); else At(Spot.Bed, f.U, f.V, f.Rot, f.Level, Pose.Sleep); break; }
            case Furn.Chair: case Furn.Rocker: case Furn.Armchair: At(Spot.Seat, f.U, f.V, f.Rot, f.Level, Pose.Sit); break;
            case Furn.Sofa: case Furn.Bench: for (var i = 0; i < 2; i++) { var o = i * 0.62f - 0.31f; At(Spot.Seat, f.U + (f.W > f.D ? o : 0), f.V + (f.W > f.D ? 0 : o), f.Rot, f.Level, Pose.Sit); } break;
            case Furn.Stove: { float u = f.U + c * 0.9f, v = f.V + s * 0.9f; if (u > 0.4f && v > 0.4f && u < NU / 2f - 0.4f && v < NV / 2f - 0.4f) At(Spot.Work, u, v, f.Rot + MathF.PI, f.Level, Pose.Work); break; }
        }
    }
    /// <summary>Could this piece stand here? Null if so, otherwise what is wrong with it.</summary>
    public string Try(FurnItem f)
    {
        float W = NU / 2f, D = NV / 2f; if (f.Level < 0 || f.Level >= Levels) return "There is no floor there."; if (f.Kind is Furn.Wall or Furn.Frame)
        {
            if (f.U - f.W / 2 < -0.01f || f.V - f.D / 2 < -0.01f || f.U + f.W / 2 > W + 0.01f || f.V + f.D / 2 > D + 0.01f) return "That is outside the house."; foreach (var o in Items)
            {
                if (o.Level != f.Level || o.Kind is Furn.Rug) continue; float a = (f.W + o.W) / 2 - MathF.Abs(f.U - o.U), b = (f.D + o.D) / 2 - MathF.Abs(f.V - o.V); if (a < 0.03f || b < 0.03f) continue; if (o.Kind is Furn.Wall or Furn.Frame && Math.Max(a, b) < 0.2f) continue; return o.Kind == Furn.Stairs ? "The stairs are there." : "Something is in the way.";
            }
            if (f.Level == 0 && MathF.Abs(f.U - _b.DoorU) < f.W / 2 + 0.7f && f.V - f.D / 2 < 1.1f) return "That would block the front door."; if (Levels > 1 && f.U - f.W / 2 < 2.0f && f.V + f.D / 2 > Foot - 0.9f && f.Kind == Furn.Wall) return "Leave the stairs clear.";
        }
        else if (f.Kind is Furn.Picture or Furn.Antlers or Furn.Coats) { if (!OnWall(f)) return "It has to hang on an outer wall."; if (!Fits(f.Kind, f.U, f.V, f.W, f.D, f.Level, 0) || f.Kind != Furn.Coats && Dark(f.Level, f.U, f.V, f.W + 0.1f, f.D + 0.1f)) return "There is something there already."; }
        else if (!Fits(f.Kind, f.U, f.V, f.W, f.D, f.Level, 0.004f)) { if (f.U - f.W / 2 < 0.2f || f.V - f.D / 2 < 0.2f || f.U + f.W / 2 > W - 0.2f || f.V + f.D / 2 > D - 0.2f) return "That is outside the house."; if (f.Level == 0 && MathF.Abs(f.U - _b.DoorU) < f.W / 2 + 0.8f && f.V - f.D / 2 < 1.8f) return "Leave the front door clear."; return Levels > 1 && f.U - f.W / 2 < 2.45f && f.V + f.D / 2 > Foot - 1 ? "Leave the stairs clear." : "Something is in the way."; }
        var used = f.Kind is Furn.Bed or Furn.Bedroll ? Spot.Bed : f.Kind is Furn.Chair or Furn.Rocker or Furn.Armchair or Furn.Sofa or Furn.Bench ? Spot.Seat : Spot.Stand; var before = Reach(f.Level); if (Loose(f.Kind)) return used == Spot.Stand || Near(before, new SpotItem(used, f.U, f.V, 0, f.Level, Pose.Stand)) ? null : "Nobody could get at it there."; var ways = Ways(f.Level); var was = (bool[])Solid[f.Level].Clone(); Fill(f); Items.Add(f); var ok = Open(before, f.Level, 14, ways); var got = used == Spot.Stand || Near(Reach(f.Level), new SpotItem(used, f.U, f.V, 0, f.Level, Pose.Stand)) && (f.Kind != Furn.Bed || Ways(f.Level)[^1] > 0); if (got && f.Kind == Furn.Stove) got = Near(Reach(f.Level), new SpotItem(Spot.Work, f.U + MathF.Cos(f.Rot) * 0.9f, f.V + MathF.Sin(f.Rot) * 0.9f, 0, f.Level, Pose.Stand)); else if (got && World.Holds(f.Kind) > 0) got = Handy(Reach(f.Level), f); Items.RemoveAt(Items.Count - 1); Solid[f.Level] = was; return ok && !got ? "Nobody could get at it there." : ok ? null : f.Kind == Furn.Wall ? "That would close it off. Leave a way through." : "That would block the way.";
    }
    /// <summary>A piece set down near a point, turned a quarter at a time: partitions keep to the half metre, pictures seek out the nearest wall, and everything else slides up against walls and partitions.</summary>
    public FurnItem Snap(Craft c, int turn, float u, float v, int level)
    {
        float W = NU / 2f, D = NV / 2f; turn &= 3; var rot = turn switch { 0 => Up, 1 => Right, 2 => Down, _ => Left }; var (w, d) = (turn & 1) == 0 ? (c.W, c.D) : (c.D, c.W);
        if (c.Kind is Furn.Wall or Furn.Frame) { float G(float x, float len) => len < 0.3f ? MathF.Round(x * 2) / 2 : MathF.Round((x - len / 2) * 2) / 2 + len / 2; return new(c.Kind, Math.Clamp(G(u, w), w < 0.3f ? 0.5f : w / 2, w < 0.3f ? W - 0.5f : W - w / 2), Math.Clamp(G(v, d), d < 0.3f ? 0.5f : d / 2, d < 0.3f ? D - 0.5f : D - d / 2), w, d, 0, level); }
        if (c.Kind is Furn.Picture or Furn.Antlers or Furn.Coats)
        {
            var off = 0.215f + c.D / 2; var side = 0; var bd = v; if (W - u < bd) { bd = W - u; side = 1; } if (D - v < bd) { bd = D - v; side = 2; } if (u < bd) side = 3; float a = MathF.Round(u * 10) / 10, e = MathF.Round(v * 10) / 10, h = c.W / 2 + 0.25f;
            return side switch { 0 => new(c.Kind, Math.Clamp(a, h, W - h), off, c.W, c.D, Down, level), 1 => new(c.Kind, W - off, Math.Clamp(e, h, D - h), c.D, c.W, Left, level), 2 => new(c.Kind, Math.Clamp(a, h, W - h), D - off, c.W, c.D, Up, level), _ => new(c.Kind, off, Math.Clamp(e, h, D - h), c.D, c.W, Right, level) };
        }
        const float lip = 0.23f; u = MathF.Round(u * 8) / 8; v = MathF.Round(v * 8) / 8; float du = 0.32f, dv = 0.32f, su = 0, sv = 0; void Near(ref float best, ref float move, float to) { if (MathF.Abs(to) < best) { best = MathF.Abs(to); move = to; } }
        Near(ref du, ref su, lip - (u - w / 2)); Near(ref du, ref su, W - lip - (u + w / 2)); Near(ref dv, ref sv, lip - (v - d / 2)); Near(ref dv, ref sv, D - lip - (v + d / 2));
        foreach (var f in Items) if (f.Kind == Furn.Wall && f.Level == level)
        {
            const float gap = 0.006f; if (f.W < 0.3f && MathF.Abs(v - f.V) < (f.D + d) / 2) { Near(ref du, ref su, f.U + f.W / 2 + gap - (u - w / 2)); Near(ref du, ref su, f.U - f.W / 2 - gap - (u + w / 2)); }
            if (f.D < 0.3f && MathF.Abs(u - f.U) < (f.W + w) / 2) { Near(ref dv, ref sv, f.V + f.D / 2 + gap - (v - d / 2)); Near(ref dv, ref sv, f.V - f.D / 2 - gap - (v + d / 2)); }
        }
        return new(c.Kind, Math.Clamp(u + su, lip + w / 2, W - lip - w / 2), Math.Clamp(v + sv, lip + d / 2, D - lip - d / 2), w, d, rot, level);
    }
    bool OnWall(FurnItem f) { float W = NU / 2f, D = NV / 2f; return f.W > f.D ? f.V - f.D / 2 < 0.3f || f.V + f.D / 2 > D - 0.3f : f.U - f.W / 2 < 0.3f || f.U + f.W / 2 > W - 0.3f; }

    // ------------------------------------------------------------------ whole houses

    void Home(Building b, float W, float D)
    {
        var r = _r; switch (b.Kind)
        {
            case BKind.House:
            {
                const float w = 4.5f; Part(true, w, 0, W, 0, 3.0f, 5.0f); Part(false, 4.5f, w, D, 0); Put(Furn.Stove, W - 1.5f, w - 0.55f, 0.8f, 0.7f, Up); At(Spot.Work, W - 1.5f, w - 1.35f, Down, 0, Pose.Work); TableSet(2.1f, 2.3f, 0, 4);
                Bedroom(new(Face, w + Thin, 4.42f, D - Face, 0, 1), 2, true, 0); Bedroom(new(4.58f, w + Thin, W - Face, D - Face, 0, 1), 2, false, 0); var live = new Room(Face, Face, W - Face, w - Thin, 0, 1);
                Seat(Furn.Rocker, W - 2.4f, 1.6f, 0.62f, 0.8f, Down, 0); Put(Furn.Rug, W - 2.3f, 2.0f, 1.9f, 1.4f, 0, 0, false); Tuck(Furn.Sink, 1.1f, 0.5f, live); Tuck(Furn.Cabinet, 1.1f, 0.42f, live); Tuck(Furn.WoodBox, 0.7f, 0.45f, live); Tuck(Furn.Shelf, 1.0f, 0.36f, live); if (r.Chance(0.5f)) Tuck(Furn.Clock, 0.46f, 0.32f, live); Tuck(Furn.Coats, 0.8f, 0.2f, live); if (r.Chance(0.4f)) Tuck(Furn.Churn, 0.4f, 0.4f, live); Hang(live, 2); break;
            }
            case BKind.Ranch:
            {
                const float w = 6; Part(true, w, 0, W, 0, 2.5f, 5.0f, 8.5f); Part(false, 4, w, D, 0); Part(false, 8, w, D, 0); Put(Furn.Fireplace, W - 1.5f, w - 0.4f, 1.6f, 0.6f, Up); var live = new Room(Face, Face, W - Face, w - Thin, 0, 1);
                Board(2.5f, 2.5f, 1.0f, 2.4f, 0, 3); Put(Furn.Stove, 0.75f, 5.2f, 0.8f, 0.8f, Right); At(Spot.Work, 1.6f, 5.2f, Left, 0, Pose.Work); At(Spot.Clerk, 6.2f, 4.3f, Up); At(Spot.Customer, 6.0f, 2.6f, Down);
                Put(Furn.Rug, W - 1.9f, 3.6f, 2.6f, 2.0f, 0, 0, false); Seat(Furn.Armchair, W - 3.1f, 3.9f, 0.74f, 0.74f, Right, 0); Seat(Furn.Rocker, W - 0.8f, 3.6f, 0.62f, 0.8f, Down, 0);
                Bedroom(new(Face, w + Thin, 3.92f, D - Face, 0, 1), 2, true, 1); Bedroom(new(4.08f, w + Thin, 7.92f, D - Face, 0, 1), 2, false, 0); Bedroom(new(8.08f, w + Thin, W - Face, D - Face, 0, 1), 2, false, 0);
                Tuck(Furn.Sink, 1.1f, 0.5f, live); Tuck(Furn.Cabinet, 1.2f, 0.42f, live); Tuck(Furn.GunRack, 1.2f, 0.35f, live); Tuck(Furn.Desk, 1.3f, 0.7f, live); Tuck(Furn.WoodBox, 0.7f, 0.45f, live); Tuck(Furn.Sacks, 1.2f, 0.8f, live); Tuck(Furn.Coats, 0.8f, 0.2f, live); Hang(live, 2, true); break;
            }
            case BKind.TallHouse: case BKind.Farm:
            {
                var w = Foot + 1.0f; Part(true, w, 2.5f, W, 0, 3.0f); Part(false, 2.5f, w, D, 0); Put(Furn.Fireplace, W - 1.5f, w - 0.4f, 1.5f, 0.6f, Up); Put(Furn.Stove, W - 1.5f, w + 0.55f, 0.8f, 0.7f, Down); At(Spot.Work, W - 1.5f, w + 1.4f, Up, 0, Pose.Work);
                TableSet(4.5f, w + 2.2f, 0, 4); var cook = new Room(2.58f, w + Thin, W - Face, D - Face, 0, 1); var live = new Room(Face, Face, W - Face, w - Thin, 0, -1); if (b.Biz != null) { At(Spot.Clerk, 3.3f, 3.3f, Up); At(Spot.Customer, 3.4f, 1.7f, Down); }
                Put(Furn.Rug, W - 1.7f, 2.6f, 2.4f, 1.9f, 0, 0, false); Seat(Furn.Armchair, W - 2.8f, 2.9f, 0.74f, 0.74f, Right, 0); Seat(Furn.Rocker, W - 0.8f, 2.7f, 0.62f, 0.8f, Down, 0); Put(Furn.SideTable, W - 2.8f, 2.1f, 0.45f, 0.45f, 0, 0);
                Tuck(Furn.Sink, 1.1f, 0.5f, cook); Tuck(Furn.Cabinet, 1.2f, 0.42f, cook); Tuck(Furn.WoodBox, 0.7f, 0.45f, cook); Tuck(Furn.Shelf, 1.0f, 0.36f, cook); if (b.Kind == BKind.Farm) { Tuck(Furn.Churn, 0.4f, 0.4f, cook); Tuck(Furn.Sacks, 1.2f, 0.8f, live); } else Tuck(Furn.Sofa, 1.7f, 0.75f, live); Tuck(Furn.Bookcase, 1.0f, 0.35f, live); Tuck(Furn.Clock, 0.46f, 0.32f, live); Tuck(Furn.Coats, 0.8f, 0.2f, live); Tuck(Furn.Plant, 0.4f, 0.4f, live); Hang(live, 3);
                var farm = b.Kind == BKind.Farm; Storey(1, 2, 2, (i, q) => Bedroom(q, i is 1 or 3 || i == 0 && farm ? 2 : 1, i == 3, i == 3 ? 1 : 0)); break;
            }
            case BKind.Mansion:
            {
                Part(false, 5.5f, 0, 5.5f, 0, 3.0f); Part(true, 5.5f, 0, 5.5f, 0); Part(false, 10, 0, D, 0, 3.0f, 8.5f); Part(true, 7, 10, W, 0, 10.5f); Put(Furn.Fireplace, W - 1.5f, 6.6f, 1.7f, 0.6f, Up); Put(Furn.Stove, W - 1.5f, 7.55f, 0.9f, 0.75f, Down); At(Spot.Work, W - 1.5f, 8.4f, Up, 0, Pose.Work);
                var salon = new Room(Face, Face, 5.42f, 5.42f, 0, -1); var dine = new Room(10.08f, Face, W - Face, 6.92f, 0, 1); var cook = new Room(10.08f, 7.08f, W - Face, D - Face, 0, 1); var music = new Room(2.0f, 7.0f, 9.92f, D - Face, 0, 1); var hall = new Room(5.58f, Face, 9.92f, 6.8f, 0, -1);
                Board(12.4f, 3.3f, 1.2f, 3.2f, 0, 4); Put(Furn.Rug, 12.4f, 3.3f, 3.2f, 4.4f, 0, 0, false); Put(Furn.Rug, 2.8f, 2.8f, 3.0f, 2.4f, 0, 0, false); Seat(Furn.Sofa, 2.8f, 4.6f, 1.8f, 0.78f, Up, 0, 2); Seat(Furn.Armchair, 1.0f, 2.8f, 0.76f, 0.76f, Right, 0); Seat(Furn.Armchair, 4.4f, 2.0f, 0.76f, 0.76f, Left, 0); Put(Furn.SideTable, 2.8f, 2.8f, 0.55f, 0.55f, 0, 0);
                Put(Furn.Piano, 4.4f, D - 0.7f, 1.6f, 0.7f, Up); At(Spot.Stage, 4.4f, D - 1.7f, Down, 0, Pose.Play); Put(Furn.Rug, 6.4f, 8.8f, 3.0f, 2.2f, 0, 0, false); Seat(Furn.Sofa, 7.3f, 10.6f, 1.8f, 0.78f, Up, 0, 2); Seat(Furn.Armchair, 5.2f, 8.6f, 0.76f, 0.76f, Right, 0); Put(Furn.Rug, 7.6f, 3.4f, 1.8f, 4.2f, 0, 0, false);
                Tuck(Furn.Bookcase, 1.4f, 0.38f, salon); Tuck(Furn.Bookcase, 1.4f, 0.38f, salon); Tuck(Furn.Phonograph, 0.55f, 0.55f, salon); Tuck(Furn.Plant, 0.45f, 0.45f, salon); Tuck(Furn.Cabinet, 1.6f, 0.45f, dine); Tuck(Furn.Clock, 0.5f, 0.34f, hall); Tuck(Furn.Coats, 0.9f, 0.2f, hall); Tuck(Furn.Plant, 0.45f, 0.45f, hall); Tuck(Furn.Desk, 1.4f, 0.75f, music); Tuck(Furn.Bookcase, 1.4f, 0.38f, music); Tuck(Furn.Plant, 0.45f, 0.45f, music);
                Tuck(Furn.Sink, 1.2f, 0.5f, cook); Tuck(Furn.Cabinet, 1.2f, 0.42f, cook); Tuck(Furn.Shelf, 1.2f, 0.36f, cook); Tuck(Furn.WoodBox, 0.7f, 0.45f, cook); Put(Furn.Table, 12.2f, 10.0f, 1.6f, 0.8f); Hang(salon, 3); Hang(dine, 2); Hang(hall, 1); Hang(music, 2);
                Storey(1, 3, 2, (i, q) => { if (i == 0) Bath(q); else Bedroom(q, i == 5 ? 2 : 1, i is 5 or 4, 2); }); break;
            }
            case BKind.Shack: case BKind.Hovel:
                Bed(W - 1.1f, D - 1.30f, 0, Up, 1.6f, 2); Put(Furn.Stove, 0.8f, D - 0.85f, 0.7f, 0.7f, Right); At(Spot.Work, 1.6f, D - 1.4f, Down, 0, Pose.Work); Put(Furn.Table, 0.95f, 1.6f, 0.8f, 0.8f); Seat(Furn.Chair, 0.95f, 2.4f, 0.45f, 0.45f, Up, 0, 1, false);
                { var all = new Room(Face, Face, W - Face, D - Face, 0, 1); Tuck(Furn.Trunk, 0.85f, 0.5f, all); Tuck(Furn.Shelf, 0.8f, 0.34f, all); Tuck(Furn.WoodBox, 0.6f, 0.4f, all); Hang(all, 1); } break;
            case BKind.LumberCamp:
            {
                var all = new Room(Face, Face, W - Face, D - Face, 0, 1); foreach (var v in new[] { 5.2f, 7.1f, 9.0f }) { Bed(1.32f, v, 0, Right, 1.0f, 1); if (v < 9) Put(Furn.Trunk, 0.55f, v + 0.95f, 0.5f, 0.75f, Right, 0); } foreach (var v in new[] { 7.4f, 9.0f }) Bed(W - 1.32f, v, 0, Left, 1.0f, 1);
                Put(Furn.Stove, W - 0.8f, D * 0.62f - 0.6f, 0.8f, 0.8f, Left); Board(2.4f, 2.4f, 2.4f, 0.9f, 0, 3); At(Spot.Work, W - 1.7f, D * 0.62f - 0.6f, Right, 0, Pose.Work); Biz(W, D); Tuck(Furn.Coats, 1.0f, 0.2f, all); Tuck(Furn.Sink, 1.1f, 0.5f, all); Tuck(Furn.WoodBox, 0.8f, 0.5f, all); Tuck(Furn.Shelf, 1.0f, 0.36f, all); Tuck(Furn.Barrel, 0.6f, 0.6f, all); Hang(all, 1, true); break;
            }
            case BKind.Hideout:
            {
                var all = new Room(Face, Face, W - Face, D - Face, 0, 1); foreach (var v in new[] { 5.0f, 7.1f }) Bed(1.32f, v, 0, Right, 1.0f, 1); Bed(W - 1.32f, 7.1f, 0, Left, 1.0f, 1);
                foreach (var u in new[] { 3.4f, 4.5f, 5.6f, 6.7f }) Roll(u, D - 1.35f, Up); foreach (var v in new[] { 1.3f, 2.3f, 3.3f }) Roll(W - 1.35f, v, Left); void Roll(float u, float v, float rot) { var x = MathF.Abs(MathF.Cos(rot)) > 0.5f; Put(Furn.Bedroll, u, v, x ? 1.9f : 0.75f, x ? 0.75f : 1.9f, rot, 0, false); At(Spot.Bed, u, v, rot, 0, Pose.Sleep); }
                Put(Furn.Stove, W - 0.8f, 4.95f, 0.8f, 0.8f, Left); At(Spot.Work, W - 1.7f, 4.95f, Right, 0, Pose.Work); Board(2.3f, 2.3f, 2.2f, 1.0f, 0, 3); Tuck(Furn.GunRack, 1.4f, 0.4f, all); Tuck(Furn.Crate, 0.8f, 0.8f, all); Tuck(Furn.Barrel, 0.6f, 0.6f, all); Tuck(Furn.Trunk, 0.9f, 0.5f, all); Tuck(Furn.Trunk, 0.9f, 0.5f, all); Hang(all, 1, true); break;
            }
            default: // a cabin or a trapper's lodge: one room, with the beds in the corners and the stove between them
            {
                var all = new Room(Face, Face, W - Face, D - Face, 0, 1); var two = b.Kind is BKind.Cabin or BKind.Adobe; if (two) Bed(1.12f, D - 1.30f, 0, Up, 1.6f, 2); else Bed(0.90f, D - 1.30f, 0, Up, 1.1f, 1); Bed(W - 0.90f, D - 1.30f, 0, Up, 1.1f, 1); Put(Furn.Rug, W / 2, D - 1.6f, 1.6f, 1.2f, 0, 0, false);
                Put(Furn.Stove, W - 0.75f, D - 3.0f, 0.8f, 0.8f, Left); At(Spot.Work, W - 1.6f, D - 3.0f, Right, 0, Pose.Work); TableSet(1.7f, 1.75f, 0, two ? 3 : 2); if (b.Biz != null) Biz(W, D);
                Tuck(Furn.Trunk, 0.9f, 0.5f, all); Tuck(Furn.Shelf, 1.0f, 0.36f, all); Tuck(Furn.Dresser, 0.95f, 0.45f, all); Tuck(Furn.WoodBox, 0.7f, 0.45f, all); if (!two) { Tuck(Furn.GunRack, 1.0f, 0.35f, all); Tuck(Furn.Barrel, 0.6f, 0.6f, all); } else Tuck(Furn.Sink, 1.0f, 0.5f, all); Hang(all, 2, !two); break;
            }
        }
    }
    void Biz(float W, float D) { if (_b.Biz == null) return; At(Spot.Clerk, W / 2 + 0.6f, D / 2 - 0.4f, Up); At(Spot.Customer, W / 2 + 0.2f, 2.2f, Down); Tuck(Furn.Sacks, 1.2f, 0.8f, new Room(Face, Face, W - Face, D - Face, 0, 1)); }

    /// <summary>The one bathroom in the house, with a tin tub on claw feet.</summary>
    void Bath(Room q)
    {
        _own = true; Put(Furn.Tub, q.U, q.Far > 0 ? q.V1 - 0.55f : q.V0 + 0.55f, 1.7f, 0.8f, q.Far > 0 ? Up : Down, q.Level); Put(Furn.Rug, q.U, q.V, 1.6f, 1.0f, 0, q.Level, false); Tuck(Furn.Washstand, 0.75f, 0.45f, q); Tuck(Furn.Cabinet, 1.0f, 0.4f, q); Tuck(Furn.Stove, 0.6f, 0.6f, q); Tuck(Furn.Chair, 0.45f, 0.45f, q); Tuck(Furn.Plant, 0.4f, 0.4f, q); Hang(q, 1); _own = false;
    }

    void Hotel(float W, float D)
    {
        // the lobby on the left with the desk at the back of it, the dining room on the right and the kitchen behind that
        Part(false, 9, 0, D, 0, 5.0f, 9.5f); Part(true, 8, 9, W, 0, 9.5f); Put(Furn.Counter, 5.9f, D - 3.0f, 3.0f, 0.7f, Up); At(Spot.Clerk, 5.4f, D - 2.1f, Up, 0, Pose.Work); At(Spot.Clerk, 6.4f, D - 2.1f, Up, 0, Pose.Work); At(Spot.Customer, 5.4f, D - 4.1f, Down); At(Spot.Customer, 6.5f, D - 4.1f, Down); Put(Furn.Cabinet, 5.9f, D - 0.5f, 2.6f, 0.4f, Up);
        TableSet(12.4f, 2.0f, 0, 4); TableSet(10.7f, 4.4f, 0, 4); TableSet(12.6f, 6.3f, 0, 4); if (W > 16) { TableSet(15.7f, 2.2f, 0, 4); TableSet(15.9f, 5.4f, 0, 4); } Put(Furn.Stove, W - 1.5f, 8.55f, 0.9f, 0.75f, Down); At(Spot.Work, W - 1.5f, 9.4f, Up, 0, Pose.Work); Put(Furn.Table, 11.6f, 11.0f, 1.8f, 0.8f);
        Put(Furn.Rug, 3.0f, 3.2f, 3.4f, 2.6f, 0, 0, false); Seat(Furn.Sofa, 3.0f, 4.9f, 1.9f, 0.78f, Up, 0, 3); Seat(Furn.Armchair, 1.2f, 3.2f, 0.76f, 0.76f, Right, 0); Seat(Furn.Armchair, 4.8f, 3.2f, 0.76f, 0.76f, Left, 0); Put(Furn.SideTable, 3.0f, 3.2f, 0.55f, 0.55f); Put(Furn.Rug, 7.0f, 4.6f, 1.5f, 6.4f, 0, 0, false);
        var lobby = new Room(Face, Face, 8.92f, D - Face, 0, -1); var dine = new Room(9.08f, Face, W - Face, 7.92f, 0, -1); var cook = new Room(9.08f, 8.08f, W - Face, D - Face, 0, 1); Tuck(Furn.Clock, 0.5f, 0.34f, lobby); Tuck(Furn.Phonograph, 0.55f, 0.55f, lobby); Tuck(Furn.Plant, 0.45f, 0.45f, lobby); Tuck(Furn.Plant, 0.45f, 0.45f, lobby); Tuck(Furn.Coats, 0.9f, 0.2f, lobby); Tuck(Furn.Trunk, 0.9f, 0.5f, lobby); Tuck(Furn.Spittoon, 0.3f, 0.3f, lobby); Tuck(Furn.Cabinet, 1.4f, 0.42f, dine); Tuck(Furn.Plant, 0.45f, 0.45f, dine);
        Tuck(Furn.Sink, 1.2f, 0.5f, cook); Tuck(Furn.Shelf, 1.2f, 0.36f, cook); Tuck(Furn.WoodBox, 0.8f, 0.5f, cook); Tuck(Furn.Barrel, 0.6f, 0.6f, cook); Hang(lobby, 3); Hang(dine, 2); for (var l = 1; l < Levels; l++) Storey(l, W > 16 ? 4 : 3, 2, (i, q) => Bedroom(q, 1, i is 1 or 4, 2));
    }

    void Boarding(float W, float D)
    {
        // one long table for all the lodgers, a parlour corner by the door, and the landlady's kitchen across the back
        const float w = 8.5f; Part(true, w, 2.5f, W, 0, 3.0f); Part(false, 2.5f, w, D, 0); Board(2.2f, 4.6f, 1.1f, 4.0f, 0, 4); Put(Furn.Counter, W - 2.0f, 6.0f, 2.2f, 0.6f, Up); At(Spot.Clerk, W - 2.4f, 7.0f, Up, 0, Pose.Work); At(Spot.Clerk, W - 1.5f, 7.0f, Up, 0, Pose.Work); At(Spot.Customer, W - 2.4f, 5.0f, Down); At(Spot.Customer, W - 1.4f, 5.0f, Down);
        Put(Furn.Rug, W - 2.0f, 2.4f, 2.6f, 2.0f, 0, 0, false); Seat(Furn.Sofa, W - 2.0f, 0.75f, 1.8f, 0.76f, Down, 0, 2); Seat(Furn.Armchair, W - 0.75f, 2.6f, 0.74f, 0.74f, Left, 0); Seat(Furn.Rocker, W - 3.3f, 3.0f, 0.62f, 0.8f, Up, 0); Put(Furn.Stove, W - 1.5f, w + 0.6f, 0.9f, 0.75f, Down); At(Spot.Work, W - 1.5f, w + 1.45f, Up, 0, Pose.Work); Put(Furn.Table, 6.6f, 11.4f, 2.0f, 0.9f); 
        var front = new Room(Face, Face, W - Face, w - Thin, 0, -1); var cook = new Room(2.58f, w + Thin, W - Face, D - Face, 0, 1); Tuck(Furn.Clock, 0.46f, 0.32f, front); Tuck(Furn.Coats, 1.0f, 0.2f, front); Tuck(Furn.Cabinet, 1.2f, 0.4f, front); Tuck(Furn.Plant, 0.4f, 0.4f, front); Tuck(Furn.Spittoon, 0.3f, 0.3f, front); Tuck(Furn.Sink, 1.2f, 0.5f, cook); Tuck(Furn.Cabinet, 1.2f, 0.42f, cook); Tuck(Furn.Shelf, 1.2f, 0.36f, cook); Tuck(Furn.WoodBox, 0.8f, 0.5f, cook); Tuck(Furn.Churn, 0.4f, 0.4f, cook); Tuck(Furn.Tub, 1.6f, 0.75f, cook); Hang(front, 3);
        Storey(1, 2, 3, (_, q) => Bedroom(q, 2, false, 1));
    }

    // ------------------------------------------------------------------ along the walls

    /// <summary>Finds a place along the walls of a room for one more thing, where it blocks neither a door, nor a chair, nor the way to anything, and hides no window.</summary>
    bool Tuck(Furn k, float w, float d, Room q)
    {
        var first = _r.I(4); bool[] before = null; int[] ways = null; for (var t = 0; t < 4; t++)
        {
            var side = (first + t) % 4; if (k == Furn.Coats && side switch { 0 => q.V0 > 0.3f, 1 => q.U1 < NU / 2f - 0.3f, 2 => q.V1 < NV / 2f - 0.3f, _ => q.U0 > 0.3f }) continue; var along = (side & 1) == 0 ? q.W : q.D; var n = (int)((along - w) / 0.25f); if (n < 1) continue; var off = _r.I(n); for (var i = 0; i < n; i++)
            {
                var a = w / 2 + 0.02f + (i + off) % n * 0.25f; var (u, v, fw, fd, rot) = side switch { 0 => (q.U0 + a, q.V0 + d / 2, w, d, Down), 1 => (q.U1 - d / 2, q.V0 + a, d, w, Left), 2 => (q.U0 + a, q.V1 - d / 2, w, d, Up), _ => (q.U0 + d / 2, q.V0 + a, d, w, Right) };
                if (!Fits(k, u, v, fw, fd, q.Level, 0.05f) || !Backed(side, q, u, v, fw, fd) || High(k) && Dark(q.Level, u, v, fw, fd)) continue; before ??= Reach(q.Level); ways ??= Ways(q.Level); var was = (bool[])Solid[q.Level].Clone(); Put(k, u, v, fw, fd, rot, q.Level); if (Open(before, q.Level, 8, ways) && (k is not (Furn.Chair or Furn.Armchair or Furn.Rocker or Furn.Sofa) || Near(Reach(q.Level), new(Spot.Seat, u, v, rot, q.Level, Pose.Sit))) && (World.Holds(k) <= 0 || Handy(Reach(q.Level), Items[^1]))) { var sit = _own ? Spot.Stand : Spot.Seat; if (k is Furn.Chair or Furn.Armchair or Furn.Rocker) At(sit, u, v, rot, q.Level, Pose.Sit); else if (k == Furn.Sofa) for (var j = 0; j < 2; j++) At(sit, u + (fw > fd ? j * 0.62f - 0.31f : 0), v + (fw > fd ? 0 : j * 0.62f - 0.31f), rot, q.Level, Pose.Sit); return true; }
                Solid[q.Level] = was; Items.RemoveAt(Items.Count - 1); _hard.RemoveAt(_hard.Count - 1);
            }
        }
        return false;
    }
    /// <summary>Is there wall behind it the whole way? In an open plan the edge of a room may be no more than a line on the floor.</summary>
    bool Backed(int side, Room q, float u, float v, float w, float d)
    {
        float W = NU / 2f, D = NV / 2f; var outer = side switch { 0 => q.V0 < 0.3f, 1 => q.U1 > W - 0.3f, 2 => q.V1 > D - 0.3f, _ => q.U0 < 0.3f }; if (outer) return true;
        foreach (var e in new[] { -0.45f, 0, 0.45f }) { var (x, y) = side switch { 0 => (u + e * w, q.V0 - 0.08f), 1 => (q.U1 + 0.08f, v + e * d), 2 => (u + e * w, q.V1 + 0.08f), _ => (q.U0 - 0.08f, v + e * d) }; var on = false; foreach (var f in Items) if (f.Kind == Furn.Wall && f.Level == q.Level && MathF.Abs(x - f.U) <= f.W / 2 + 0.02f && MathF.Abs(y - f.V) <= f.D / 2 + 0.02f) { on = true; break; } if (!on) return false; } return true;
    }
    /// <summary>Would it stand in front of a window?</summary>
    bool Dark(int level, float u, float v, float w, float d)
    {
        float W = NU / 2f, D = NV / 2f; foreach (var x in _win) if (x.Level == level) { var (lo, hi, near) = x.Side switch { 0 => (u - w / 2, u + w / 2, v - d / 2 < 0.4f), 2 => (u - w / 2, u + w / 2, v + d / 2 > D - 0.4f), 1 => (v - d / 2, v + d / 2, u + w / 2 > W - 0.4f), _ => (v - d / 2, v + d / 2, u - w / 2 < 0.4f) }; var at = x.A; if (near && lo < at + x.W / 2 && hi > at - x.W / 2) return true; } return false;
    }
    /// <summary>Room for it between the other things, clear of doorways, stairs and places where people stand?</summary>
    public bool Fits(Furn k, float u, float v, float w, float d, int level, float gap)
    {
        float W = NU / 2f, D = NV / 2f; if (u - w / 2 < 0.2f || v - d / 2 < 0.2f || u + w / 2 > W - 0.2f || v + d / 2 > D - 0.2f) return false; var flat = Flat(k);
        bool Hit(float x, float y, float hw, float hd) => MathF.Abs(u - x) < w / 2 + hw && MathF.Abs(v - y) < d / 2 + hd;
        if (Levels > 1) { if (Hit(StairU - 0.05f, (Foot + Head) / 2, 0.75f, (Head - Foot) / 2 + 0.05f) || Hit(0.8f, Foot - 0.5f, 0.8f, 0.5f) || Hit(0.8f, D - 0.75f, 0.8f, 0.75f)) return false; if (!flat && Hit(2.0f, (Foot + D) / 2, 0.45f, (D - Foot) / 2)) return false; }
        if (!flat && level == 0 && Hit(_b.DoorU, 0.9f, 0.8f, 0.9f)) return false; if (!flat && Balcony && level == 1 && Hit(Shell.BalcU, 0.9f, 0.7f, 0.9f)) return false;
        foreach (var f in Items) { if (f.Level != level) continue; if (f.Kind == Furn.Frame) { if (!flat && Hit(f.U, f.V, f.W / 2 + (f.W < f.D ? 0.6f : 0), f.D / 2 + (f.W < f.D ? 0 : 0.6f))) return false; continue; } if (Flat(f.Kind) != flat || k == Furn.Rug && f.Kind != Furn.Rug) continue; var g = f.Kind == Furn.Wall ? 0 : gap; if (Hit(f.U, f.V, f.W / 2 + g, f.D / 2 + g)) return false; }
        if (flat) return true; foreach (var s in Spots) if (s.Level == level && s.Kind != Spot.Bed && (_b.Own == null || s.Kind == Spot.Work) && Hit(s.U, s.V, 0.3f, 0.3f)) return false;
        return level != 0 || _b.Own != null || !Hit(W / 2 - 1, 1.5f, 0.3f, 0.3f) && !Hit(W / 2 + 1.2f, 1.6f, 0.3f, 0.3f);
    }
    /// <summary>Everywhere one can walk to on a floor, from the door or the head of the stairs.</summary>
    public bool[] Reach(int level)
    {
        var solid = Solid[level]; var on = new bool[solid.Length]; var q = new Stack<(int x, int y)>(); q.Push(level == 0 ? ((int)(_b.DoorU * 2), 1) : (1, NV - 2)); while (q.Count > 0) { var (x, y) = q.Pop(); if (x < 0 || y < 0 || x >= NU || y >= NV || on[Ix(x, y)] || solid[Ix(x, y)]) continue; on[Ix(x, y)] = true; q.Push((x + 1, y)); q.Push((x - 1, y)); q.Push((x, y + 1)); q.Push((x, y - 1)); } return on;
    }
    /// <summary>Can everything still be got at that could be before? No more than a few squares of floor may be cut off.</summary>
    public bool Open(bool[] before, int level, int spare, int[] ways) { if (ways != null) { var now = Ways(level); var k = 0; foreach (var f in Items) if (f.Kind == Furn.Bed && f.Level == level && k < ways.Length) { if (ways[k] > 0 && now[k] == 0 || _b.Own == null && MathF.Min(f.W, f.D) > 1.4f && now[k] < ways[k]) return false; k++; } } var after = Reach(level); foreach (var f in Items) if (f.Level == level && World.Holds(f.Kind) > 0 && Handy(before, f) && !Handy(after, f)) return false; int had = 0, got = 0; for (var i = 0; i < before.Length; i++) { if (before[i]) had++; if (after[i]) got++; } if (got == 0 || got < had - spare) return false; foreach (var s in Spots) if (s.Level == level && Near(before, s) && !Near(after, s)) return false; return true; }
    /// <summary>Can somebody standing on free floor put a hand on it, with no partition between?</summary>
    public bool Handy(bool[] on, FurnItem f)
    {
        for (var j = Math.Max(0, (int)((f.V - f.D / 2 - 0.95f) * 2)); j < Math.Min(NV, (f.V + f.D / 2 + 0.95f) * 2); j++) for (var i = Math.Max(0, (int)((f.U - f.W / 2 - 0.95f) * 2)); i < Math.Min(NU, (f.U + f.W / 2 + 0.95f) * 2); i++)
        {
            if (!on[Ix(i, j)]) continue; float x = i / 2f + 0.25f, y = j / 2f + 0.25f, a = Math.Clamp(x, f.U - f.W / 2, f.U + f.W / 2), b = Math.Clamp(y, f.V - f.D / 2, f.V + f.D / 2); if ((a - x) * (a - x) + (b - y) * (b - y) > 0.9f) continue; var walled = false; foreach (var w in Items) if (w.Kind == Furn.Wall && w.Level == f.Level && MathF.Abs(w.U - f.U) < (w.W + f.W) / 2 + 1 && MathF.Abs(w.V - f.V) < (w.D + f.D) / 2 + 1) for (var k = 0.1f; k < 1 && !walled; k += 0.2f) walled = MathF.Abs(Mx.Lerp(x, a, k) - w.U) < w.W / 2 && MathF.Abs(Mx.Lerp(y, b, k) - w.V) < w.D / 2; if (!walled) return true;
        }
        return false;
    }
    /// <summary>On how many sides one can get out of each bed on this floor.</summary>
    public int[] Ways(int level)
    {
        var l = new List<int>(); foreach (var b in Items) if (b.Kind == Furn.Bed && b.Level == level)
        {
            var n = 0; var along = b.W > b.D; var half = (along ? b.D : b.W) / 2; foreach (var way in new[] { -1, 1 }) foreach (var off in new[] { 0.3f, 0.5f }) { float o = (half + off) * way, u = b.U + (along ? 0 : o), v = b.V + (along ? o : 0); if (Blocked(level, u, v)) continue; var wall = false; foreach (var w in Items) if (w.Kind == Furn.Wall && w.Level == level) for (var k = 0.2f; k <= 1 && !wall; k += 0.1f) { float x = Mx.Lerp(b.U, u, k), y = Mx.Lerp(b.V, v, k); wall = MathF.Abs(x - w.U) < w.W / 2 + 0.03f && MathF.Abs(y - w.V) < w.D / 2 + 0.03f; } if (wall) continue; n++; break; }
            l.Add(n);
        }
        return l.ToArray();
    }
    public bool Near(bool[] on, SpotItem s) { var far = s.Kind is Spot.Bed or Spot.Seat || s.Pose == Pose.Sit ? 2 : 1; for (var j = -far; j <= far; j++) for (var i = -far; i <= far; i++) { int x = (int)(s.U * 2) + i, y = (int)MathF.Floor(s.V * 2) + j; if (x >= 0 && y >= 0 && x < NU && y < NV && on[Ix(x, y)]) return true; } return false; }

    /// <summary>Pictures on the outer walls of a room, where there is bare wall between the windows; antlers for those who hunt.</summary>
    void Hang(Room q, int n, bool game = false)
    {
        float W = NU / 2f, D = NV / 2f; for (var t = 0; t < 14 && n > 0; t++)
        {
            var side = _r.I(4); var w = _r.F(0.45f, 0.8f); var (u, v, fw, fd, rot) = side switch { 0 => (_r.F(q.U0 + 0.5f, q.U1 - 0.5f), 0.235f, w, 0.04f, Down), 1 => (W - 0.235f, _r.F(q.V0 + 0.5f, q.V1 - 0.5f), 0.04f, w, Left), 2 => (_r.F(q.U0 + 0.5f, q.U1 - 0.5f), D - 0.235f, w, 0.04f, Up), _ => (0.235f, _r.F(q.V0 + 0.5f, q.V1 - 0.5f), 0.04f, w, Right) };
            if (side switch { 0 => q.V0 > 0.3f, 1 => q.U1 < W - 0.3f, 2 => q.V1 < D - 0.3f, _ => q.U0 > 0.3f } || Dark(q.Level, u, v, fw + 0.24f, fd + 0.24f) || Levels > 1 && u < 1.7f && v > Foot - 0.4f || side == 0 && MathF.Abs(u - (q.Level == 0 ? _b.DoorU : Balcony ? Shell.BalcU : -9)) < 1.3f) continue;
            var ok = true; foreach (var f in Items) if (f.Level == q.Level && (High(f.Kind) || f.Kind is Furn.Picture or Furn.Antlers or Furn.Fireplace or Furn.Piano or Furn.Stove or Furn.Wall) && MathF.Abs(f.U - u) < (f.W + fw) / 2 + 0.1f && MathF.Abs(f.V - v) < (f.D + fd) / 2 + 0.25f) { ok = false; break; } if (!ok) continue; Put(game && _r.Chance(0.6f) ? Furn.Antlers : Furn.Picture, u, v, fw, fd, rot, q.Level, false); n--;
        }
    }
}
