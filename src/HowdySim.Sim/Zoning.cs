using System.Numerics;

namespace HowdySim.Sim;

/// <summary>
/// Which part of an old town belongs to whom. Nobody drew it up on paper there: the works lie together on one side, by the
/// railroad if there is one, the poor live as near to them as the smoke allows, and whoever has money builds on the other
/// side of the main street, among their own kind. Where the player has founded the town, the plan of the mayor decides instead.
/// </summary>
public sealed partial class World
{
    /// <summary>Smoke, hammering and wagons: nobody sleeps next door to one of these if it can be helped.</summary>
    static bool Loud(BKind k) => k is BKind.Foundry or BKind.Kiln or BKind.Sawmill or BKind.Distillery or BKind.Power;
    static bool Works(BKind k) => k == BKind.Power || UseOf(k) == Zoned.Works;
    static bool Quiet(BKind k) => Specs.Dwelling(k) || k is BKind.Boarding or BKind.Hotel or BKind.School or BKind.Church or BKind.Doctor;
    /// <summary>How many metres there have to be between two buildings of these kinds.</summary>
    public static float Apart(BKind a, BKind b)
    {
        if (Works(a) == Works(b)) return 0; if (Works(b)) (a, b) = (b, a); return Loud(a) ? Quiet(b) ? 24 : 9 : Quiet(b) ? 11 : 2;
    }

    static readonly Vector2[] Winds = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];
    /// <summary>The direction from the middle of a town toward its works. It is chosen once: by the rails, or where the works already stand.</summary>
    public Vector2 WorksSide(Town t)
    {
        if (t.Side > 0) return Winds[t.Side - 1]; var sum = Vector2.Zero; var n = 0; foreach (var b in Buildings) if (b.Town == t.Id && Works(b.Kind) && !b.Ruined && Vector2.Distance(b.Center, new(t.CX, t.CY)) < 170) { sum += b.Center - new Vector2(t.CX, t.CY); n += Loud(b.Kind) ? 2 : 1; }
        bool a = t.Streets.Count > 0 ? t.Streets[0].AlongX : t.MainAlongX; float off = a ? sum.Y : sum.X; if (n < 2 || MathF.Abs(off) < 8 * n) off = t.Rail ? NearRail(t.CX, t.CY + 60) < NearRail(t.CX, t.CY - 60) ? 1 : -1 : ((t.Id * 7 + Seed) & 1) == 0 ? 1 : -1;
        t.Side = (sbyte)(a ? off > 0 ? 3 : 4 : off > 0 ? 1 : 2); return Winds[t.Side - 1];
    }

    static float Gap(int x, int y, int w, int h, Building b) { float dx = MathF.Max(0, MathF.Max(b.X0 - x - w, x - b.X0 - b.WX)), dy = MathF.Max(0, MathF.Max(b.Y0 - y - h, y - b.Y0 - b.WY)); return MathF.Sqrt(dx * dx + dy * dy); }

    /// <summary>How well the quarter suits it, by how far toward the works it lies: nought is right, more is worse.</summary>
    static float Quarter(BKind k, Tier c, float toward, float far, bool main)
    {
        if (Works(k)) return (toward < 26 ? (26 - toward) * 1.6f : 0) + (main ? 34 : 0) + (Loud(k) ? MathF.Max(0, 60 - far) * 0.7f : 0);
        if (Specs.Dwelling(k)) return Specs.Standing(k) switch { <= 1 => MathF.Abs(toward - 18) * 0.35f + (main ? 14 : 0), 2 => MathF.Max(0, toward - 6) * 0.7f, 3 => MathF.Max(0, toward + 8) * 0.8f, 4 => MathF.Max(0, toward) * 1.1f, _ => MathF.Max(0, toward + 34) * 1.2f + (main ? 30 : 0) };
        return c switch { Tier.Poor => MathF.Abs(toward - 22) * 0.6f + (main ? 16 : 0), Tier.Fine => MathF.Max(0, toward + 4) * 0.9f, _ => MathF.Max(0, toward - 22) * 0.7f };
    }
    /// <summary>What the neighbours make of it. Minus one if it may not stand there at all.</summary>
    float Neighbours(Town t, BKind k, Tier c, int x, int y, int w, int h)
    {
        var s = 12f; var home = Specs.Dwelling(k); var rank = Specs.Standing(k); foreach (var b in BuildingsNear(x + w / 2f, y + h / 2f, 24 + MathF.Max(w, h) / 2f))
        {
            if (b.Ruined || b.Town < 0) continue; var gap = Gap(x, y, w, h, b); if (gap < Apart(k, b.Kind)) return -1; var near = MathF.Max(0, 1 - gap / 26); if (home && Specs.Dwelling(b.Kind)) s += (MathF.Abs(rank - Specs.Standing(b.Kind)) - 1) * 2.6f * near; // like builds beside like
            else if (home && b.Kind == BKind.Saloon) s += rank * 1.4f * near; else if (Works(k) && Works(b.Kind)) s -= 3 * near;
        }
        return MathF.Max(0, s);
    }

    /// <summary>A lot for this very kind of building, in the part of town where it belongs.</summary>
    public (int x, int y, int f)? FindLot(Town t, BKind k, Tier c = Tier.Plain)
    {
        var s = Specs.Of(k, c); return FindLot(t, s.W, s.D, UseOf(k) != Zoned.Homes && k is not (BKind.Foundry or BKind.Kiln or BKind.Distillery or BKind.Power or BKind.Sawmill or BKind.Carpenter or BKind.Mill or BKind.Livery), UseOf(k), k, c);
    }

    // ------------------------------------------------------------------ who builds what

    /// <summary>Whether the ground round a town is dry enough that people build with mud bricks.</summary>
    bool Arid(Town t) { if (t.Dry == 0) { var n = 0; for (var i = 0; i < 80; i++) { var a = i * 2.4f; var d = 40 + 240 * MathF.Sqrt((i + 0.5f) / 80); float x = t.CX + MathF.Cos(a) * d, y = t.CY + MathF.Sin(a) * d; if (InMap((int)x, (int)y) && (Soil)Ground[Idx(x, y)] is Soil.Desert or Soil.Dry) n++; } t.Dry = (sbyte)(n > 34 ? 1 : -1); } return t.Dry > 0; }
    /// <summary>The kind of home somebody with this much money has built, for so many heads. What the poor build depends on what lies about.</summary>
    BKind HomeOf(Town t, long money, int heads, bool woods, int who)
    {
        // two people with the same money do not build the same house
        var taste = Mx.Hash01(who, t.Id, 77); var whim = Mx.Hash01(who, 5, 191); var m = money * (0.75f + taste * 0.5f); var city = t.Kind == "city" || t.Pop > 150; var hut = woods ? BKind.Cabin : Arid(t) && whim < 0.75f ? BKind.Adobe : BKind.Row;
        var k = m > 160000 && city ? BKind.Mansion : m > 30000 ? city && whim < 0.45f ? BKind.Townhouse : BKind.Villa : m > 15000 ? city && whim < 0.65f ? BKind.Townhouse : BKind.TallHouse : m > 8500 ? whim < 0.55f ? BKind.TallHouse : BKind.House : m > 4500 ? whim < 0.7f ? BKind.House : hut : m > 1800 ? hut : m > 900 ? woods ? BKind.Cabin : BKind.Shack : woods && whim < 0.6f ? BKind.Cabin : BKind.Hovel;
        // the poor lie three to a bed; who can afford it has a room for the children
        int Hold(BKind q) => Specs.Of(q).Beds + (Specs.Standing(q) <= 1 ? 2 : 1); while (heads > Hold(k) && k is not (BKind.TallHouse or BKind.Townhouse or BKind.Villa or BKind.Mansion)) k = Specs.Standing(k) == 0 ? hut : k == BKind.House || k == BKind.Row && m > 3000 ? BKind.TallHouse : k == BKind.Row ? BKind.House : BKind.Row; return k;
    }
    /// <summary>For whom somebody opens a shop: the first one serves everybody, the next looks for those the first one does not.</summary>
    public Tier TierFor(Town t, BKind k, long purse)
    {
        bool poor = false, fine = false; var n = 0; foreach (var b in Buildings) if (b.Town == t.Id && b.Kind == k && !b.Ruined && b.Biz is { Closed: false }) { n++; poor |= b.Tier == Tier.Poor; fine |= b.Tier == Tier.Fine; }
        bool May(Tier c) => Specs.Comes(k, c) && purse > EstimateCost(k, t.Id, c) * 5 / 4; if (n == 0) return May(Tier.Plain) || !May(Tier.Poor) ? Tier.Plain : Tier.Poor; if (!fine && Rich(t) && May(Tier.Fine)) return Tier.Fine; return !poor && May(Tier.Poor) ? Tier.Poor : Tier.Plain;
    }
    /// <summary>A town with people in it who do not have to count what they spend.</summary>
    static bool Rich(Town t) => t.Pop > 95 && t.Wealth > 1600000;

    // ------------------------------------------------------------------ who goes where

    /// <summary>0 for those who count every cent, 2 for those who need not.</summary>
    static int Purse(Person p) => p.Money < 700 ? 0 : p.Money < 9000 ? 1 : 2;
    /// <summary>How far a place is from what this person is used to, 0 to 2.</summary>
    static int Odd(Person p, Building b) => Math.Abs(Purse(p) - (b.Tier == Tier.Poor ? 0 : b.Tier == Tier.Fine ? 2 : 1));
    /// <summary>The one of several places of a kind where somebody goes tonight: near, for people like them, and not the same one every time.</summary>
    Building Haunt(Person p, Town t, BKind k)
    {
        Building best = null; var bs = float.MaxValue; foreach (var b in Buildings) if (b.Town == t.Id && b.Kind == k && b.Done && b.Biz is { Closed: false } && OpenNow(b)) { var s = Vector2.Distance(b.Center, p.Pos) / 140 + Odd(p, b) * 0.7f + Mx.Hash01(p.Id, Day, b.Id) * 0.8f; if (s < bs) { bs = s; best = b; } } return best;
    }

    /// <summary>Somebody with money to put out builds rooms by the dozen for those who have none, and lives off the rent.</summary>
    void Landlord(Town t)
    {
        if (t.Founder >= 0 || t.Pop < 70 || Homeless(t.Id) < 5 || Projects.Exists(p => !p.Done && p.Town == t.Id && B(p.Building).Kind == BKind.Tenement)) return; var free = 0; foreach (var b in Buildings) if (b.Town == t.Id && b.Kind is BKind.Tenement or BKind.Boarding && b.Done && !b.Ruined) free += b.Spec.Beds - b.Folk.Count; if (free > 4) return;
        var cost = EstimateCost(BKind.Tenement, t.Id); Person o = null; foreach (var p in People) if (p is { Alive: true, IsPlayer: false, Gang: < 0 } && p.Town == t.Id && p.Adult(Day) && p.Money > cost * 3 / 2 && (o == null || p.Greed + p.Ambition > o.Greed + o.Ambition)) o = p;
        if (o == null || FindLot(t, BKind.Tenement) is not { } lot) return; var nb = PlaceBuilding(BKind.Tenement, lot.x, lot.y, lot.f, t.Id); nb.Owner = o.Id; nb.Rent = Specs.RentOf(nb.Kind); o.Money -= cost; StartProject(nb, o.Id, cost, "home"); Happen(Ev.Built, $"{o.Name} is putting up a tenement in {t.Name}. Sixteen will sleep under one roof, and every one of them will pay for it.", 0.35f, nb.Center.X, nb.Center.Y, o.Id, place: nb.Id, town: t.Id);
    }
}
