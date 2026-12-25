using System.Numerics;

namespace HowdySim.Sim;

/// <summary>
/// Nothing that is left lying stays for ever. Bodies go to bones and the bones into the ground, food spoils, cloth and wood
/// rot, iron rusts away, and what is worth stooping for is picked up by whoever comes past. One day here is five of the
/// calendar, so a body is a skeleton within the week.
/// </summary>
public sealed partial class World
{
    /// <summary>When a body has gone to bones, and when the bones are gone too, in warm days.</summary>
    public const float Bones = 3.4f, Dust = 10;

    /// <summary>How long a thing lasts on the ground, in days: until nobody would eat it any more, and until there is nothing left of it.</summary>
    public static (float foul, float gone) Lasts(G g) => g switch
    {
        G.Meat => (0.9f, 2.6f), G.Fish => (0.6f, 1.9f), G.Milk => (0.6f, 1.2f), G.Eggs => (1.6f, 3), G.Bread => (1.8f, 4), G.Vegetables => (2, 4.5f), G.Herbs => (3, 6), G.Flour or G.Wheat or G.Corn => (5, 9), G.Hay or G.Newspaper or G.Paper => (99, 6), G.Medicine or G.Coffee or G.Tobacco => (99, 14),
        G.Hide or G.Cloth or G.Cotton or G.Wool or G.Clothes => (99, 13), G.Hat or G.Jacket or G.Boots or G.Leather or G.Saddle or G.Holster or G.Bandolier => (99, 18), G.Log or G.Plank or G.Lumber or G.Furniture or G.Coffin or G.Luxury => (99, 34), G.Canned or G.Whiskey or G.Kerosene or G.Dynamite or G.Charge => (99, 28), _ => (99, 45)
    };
    public static bool Perishes(G g) => Lasts(g).foul < 90;

    /// <summary>How fast things go off: next to nothing in the frost, twice as fast on a hot day.</summary>
    float Warmth(float x, float y, int inn) => Math.Clamp(((inn >= 0 ? MathF.Max(TempAt(x, y), 12) : TempAt(x, y)) + 6) / 22, 0.25f, 1.6f);

    /// <summary>Once an hour.</summary>
    public void Decay()
    {
        if (Hour < 1) Overgrown(); const float Hour1 = 1 / 24f; foreach (var p in People) if (p.Dead && !p.Buried && !p.Gone && !p.IsPlayer) { Moulder(p, Hour1 * Warmth(p.X, p.Y, p.In)); Found(p); } foreach (var a in Animals) if (a is { Dead: true }) Moulder(a, Hour1 * Warmth(a.X, a.Y, a.Barn));
        for (var i = 0; i < Drops.Count; i++) if (!Drops[i].Gone) Weather(Drops[i], Hour1);
    }

    /// <summary>A ruin nobody can pay to build up again falls to the weather and the grass, once nobody is there to see it.</summary>
    void Overgrown()
    {
        foreach (var b in Buildings)
        {
            if (!b.Ruined || b.Razed || Ours(b.Owner) || b.Project >= 0 || b.Harm is not { } h || Day - h.Day < 36 || h.Mend >= 0 && !Projects[h.Mend].Done || b.Biz is { Closed: false } || Ablaze.Contains(b.Id) || Vector2.Distance(b.Center, Player.Pos) < 160 || People.Exists(p => p.In == b.Id)) continue;
            Ledger.MoneyOut += b.Loose + b.Tin + (b.Biz?.Till ?? 0); b.Loose = b.Tin = 0; if (b.Biz != null) b.Biz.Till = 0; foreach (var p in People) { if (p.Home == b.Id) p.Home = -1; if (p.Job == b.Id) Quit(p); } b.Folk.Clear(); Vanish(b);
        }
    }

    void Moulder(Person p, float by)
    {
        if (p.Rot <= 0) p.Rot = Math.Clamp(Day - p.DiedDay - 1, 0, 7) * 0.8f; /* from before there was any rot */ var was = p.Rot; p.Rot += by; if (was < 1.4f && p.Rot >= 1.4f) for (var i = 0; i < Goods.N; i++) if (Perishes((G)i) && p.Inv[i] > 0) Use(p.Inv, (G)i, p.Inv[i]); if (p.Rot < Dust) return;
        // what the clothes held is left lying on the ground, and rusts and rots there in its turn
        for (var i = 0; i < Goods.N; i++) if (p.Inv[i] > 0) { var a = R.F(0, MathF.Tau); Lay((G)i, p.Inv[i], p.X + MathF.Cos(a) * 0.7f, p.Y + MathF.Sin(a) * 0.7f, p.In, p.Level); p.Inv[i] = 0; } if (p.Money > 0) { Lay(G.Log, 0, p.X, p.Y, p.In, p.Level).Money = p.Money; p.Money = 0; }
        foreach (var g in Garb.All) if (Worn(p, g) is > 0 and var n) Ledger.Used[(int)g] += n; p.Gone = true;
    }

    void Moulder(Animal a, float by)
    {
        a.Rot += by * (a.Kind is Species.Rabbit or Species.Chicken ? 2.4f : a.Kind is Species.Cow or Species.Horse or Species.Bison ? 1 : 1.35f); if (a.Rot > 1.1f) a.MeatLeft = 0; if (a.Rot > 1.6f) a.HideLeft = 0; if (a.Rot >= Dust - 1 || a.Rot > 1.6f && (a.Barn >= 0 || a.Pen >= 0 || TownAt(a.X, a.Y) != null)) RemoveAnimal(a); // whoever keeps the yard buries it
    }
    /// <summary>Somebody has taken the meat and the hide. In the open the rest is left for the crows.</summary>
    void Boned(Animal a) { if (a.Kind is Species.Rabbit or Species.Chicken || a.Barn >= 0 || a.Pen >= 0 || TownAt(a.X, a.Y) != null) RemoveAnimal(a); else { a.MeatLeft = a.HideLeft = 0; a.Rot = MathF.Max(a.Rot, 5.5f); } }

    void Weather(Drop d, float hour)
    {
        var (foul, gone) = Lasts(d.Good); var b = d.In >= 0 ? B(d.In) : null; if (b is { Razed: true }) { d.In = -1; d.Level = 0; b = null; } var mine = b != null && OurPlace(b); var food = d.N > 0 && foul < 90;
        if (d.Foul == 0 && b != null && !mine && d.Age > 0.6f && (b.Folk.Count > 0 || b.Biz is { Closed: false })) { b.Stock[(int)d.Good] += d.N; d.N = 0; if (b.Biz != null) b.Biz.Till += d.Money; else b.Tin += d.Money; d.Money = 0; d.Gone = true; return; } // whoever lives there tidies up
        if (d.Foul == 0 && !food && mine) return; /* one's own things on one's own floor */ d.Age += hour * (food || d.Foul > 0 ? Warmth(d.X, d.Y, d.In) : b != null ? 0.5f : 1); if (food && d.Age >= foul) { Ledger.Used[(int)d.Good] += d.N; d.Foul = d.N; d.N = 0; }
        if (d.Age >= gone) { Ledger.Used[(int)d.Good] += d.N; Ledger.MoneyOut += d.Money; d.N = 0; d.Money = 0; d.Gone = true; return; }
        if (b != null || d.Age < 0.1f || d.N <= 0 && d.Money <= 0 || d.Good == G.Throw || d.Good == G.Hat || PlotAt(d.X, d.Y) != null || d.Money <= 0 && d.N * Goods.Of(d.Good).Price < 40) return; Person who = null; var bd = 13f;
        foreach (var p in PeopleNear(d.X, d.Y, bd)) if (p.Alive && !p.IsPlayer && p.In < 0 && p.Riding < 0 && p.Driving < 0 && p.FoeId < 0 && p.Adult(Day) && p.Plan.Count > 0 && p.Plan[0].K is Step.Go or Step.Wait or Step.Talk && Vector2.Distance(p.Pos, new(d.X, d.Y)) is var q && q < bd) { bd = q; who = p; } if (who != null && R.Chance(0.5f)) { who.Plan.Insert(0, new PlanStep(Step.Stoop) { A = d.Id }); who.Path = null; }
    }

    /// <summary>Goes over to something lying on the ground and puts it in a pocket.</summary>
    int StoopStep(Person p, PlanStep s)
    {
        if ((uint)s.A >= Drops.Count || Drops[s.A] is not { Gone: false } d || d.In >= 0 || d.N <= 0 && d.Money <= 0) return 1; var at = new Vector2(d.X, d.Y); if (Vector2.Distance(p.Pos, at) > 1.5f) { var r = Travel(p, -1, 0, at, false); s.T = 0; return r < 0 ? 1 : 0; }
        p.Dir = MathF.Atan2(d.Y - p.Y, d.X - p.X); p.Pose = Pose.Crouch; if (s.T < 1.2f) return 0; var n = Math.Min(d.N, Math.Max(1, (int)(25 / MathF.Max(0.05f, Goods.Of(d.Good).Weight)))); p.Inv[(int)d.Good] += n; d.N -= n; p.Money += d.Money; d.Money = 0; if (d.N <= 0) d.Gone = true; return 1;
    }
}
