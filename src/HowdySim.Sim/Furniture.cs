using System.Numerics;

namespace HowdySim.Sim;

/// <summary>
/// Tables, shelves and beds can be broken: by a blast, by the roof coming down on them, by bullets, or by somebody with
/// an axe and a grudge. What is broken no longer stands in the way, holds nothing, and has to be made again out of wood.
/// </summary>
public sealed partial class World
{
    /// <summary>How much a piece can take before it falls apart. Iron things and stone outlast the house.</summary>
    static float Tough(Furn f) => f switch
    {
        Furn.Mirror => 11, Furn.Throne => 60, Furn.Bottles => 12, Furn.Chair => 14, Furn.Lamp => 6, Furn.Picture or Furn.Antlers or Furn.Plant => 6, Furn.Coats or Furn.Churn or Furn.Nightstand or Furn.SideTable or Furn.Rocker => 16, Furn.Washstand or Furn.Phonograph or Furn.Clock => 24, Furn.WoodBox or Furn.Bookcase or Furn.Armchair => 32, Furn.Sofa or Furn.Wardrobe or Furn.Sink => 42, Furn.Bedroll => 60, Furn.Frame => 50, Furn.Tub => 130, Furn.Crate => 22, Furn.Coffin => 24, Furn.Barrel => 26, Furn.Blackboard => 26, Furn.Table => 30, Furn.Shelf => 30, Furn.Sewing => 30, Furn.Bench => 30, Furn.Trunk => 34, Furn.GunRack => 36, Furn.Cabinet => 36,
        Furn.Desk => 40, Furn.Dresser => 40, Furn.Bed => 40, Furn.Pew => 42, Furn.Stall => 44, Furn.Roulette => 40, Furn.Sacks => 46, Furn.Counter => 60, Furn.Bar => 70, Furn.Piano => 60, Furn.Altar => 60, Furn.Still => 60, Furn.Wall => 60, Furn.Rug => 70, Furn.Saw => 110, Furn.Stove => 140,
        Furn.Forge or Furn.Oven or Furn.Press => 170, Furn.Fireplace or Furn.Furnace => 230, Furn.Dynamo => 120, Furn.Board => 45, Furn.Millstone => 320, Furn.Cage => 60, Furn.Boxes => 170, Furn.Gate => 210, _ => float.MaxValue,
    };
    /// <summary>How high it stands, for bullets to pass over.</summary>
    static float Tall(Furn f) => f switch { Furn.Wall => 2.5f, Furn.Picture or Furn.Antlers or Furn.Frame or Furn.Bedroll => 0, Furn.Spittoon => 0.25f, Furn.Wardrobe or Furn.Clock or Furn.Bookcase or Furn.Shelf or Furn.Cabinet or Furn.Bottles or Furn.Fireplace or Furn.Furnace or Furn.Blackboard or Furn.Board => 2.1f, Furn.GunRack or Furn.Still or Furn.Millstone => 1.9f, Furn.Safe or Furn.Oven or Furn.Dresser or Furn.Press or Furn.Dynamo => 1.7f, Furn.Piano or Furn.Stall or Furn.Bed => 1.3f, Furn.Counter or Furn.Bar or Furn.Altar => 1.05f, Furn.Chair or Furn.Pew or Furn.Armchair or Furn.Sofa or Furn.Rocker or Furn.Plant => 0.95f, Furn.Rug or Furn.Shaft or Furn.Cell or Furn.Stairs or Furn.Gate or Furn.Cage => 0, Furn.Boxes or Furn.Mirror => 2.1f, Furn.Throne => 1.1f, _ => 0.85f };
    static bool Metal(Furn f) => f is Furn.Throne or Furn.Stove or Furn.Press or Furn.Dynamo or Furn.Still or Furn.Safe or Furn.Anvil or Furn.Tub or Furn.Spittoon or Furn.Gate or Furn.Boxes or Furn.Cage or Furn.Board; static bool Stony(Furn f) => f is Furn.Fireplace or Furn.Furnace or Furn.Oven or Furn.Forge or Furn.Millstone;
    public static string PieceName(Furn f) => f switch { Furn.GunRack => "gun rack", Furn.Bottles => "bottle shelf", Furn.Wall => "partition", Furn.Sewing => "sewing table", Furn.Frame => "door frame", Furn.Coats => "coat pegs", Furn.SideTable => "side table", Furn.WoodBox => "wood box", Furn.Sink => "kitchen sink", Furn.Tub => "bathtub", Furn.Clock => "clock", Furn.Rocker => "rocking chair", Furn.Gate => "barred gate", Furn.Boxes => "deposit boxes", Furn.Board => "switchboard", Furn.Cage => "teller's cage", Furn.Throne => "barber's chair", Furn.Mirror => "looking glass", Furn.Lamp => "lamp", Furn.Safe => "vault", _ => f.ToString().ToLowerInvariant() };

    /// <summary>Is this piece of furniture in bits?</summary>
    public static bool InBits(Building b, int item) => b.Harm?.Fit is { } f && item >= 0 && item < f.Length && f[item] <= 0;

    /// <summary>Knocks a piece of furniture about. Returns true when that was the end of it.</summary>
    public bool Batter(Building b, int item, float harm, int by)
    {
        var pl = PlanOf(b); var it = pl.Items[item]; var t = Tough(it.Kind); if (t > 1e6f || harm <= 0 || Shell.Cave(b.Kind)) return false; var h = HarmOf(b); if (h.Fit == null) { h.Fit = new float[pl.Items.Count]; Array.Fill(h.Fit, 1); } if (h.Fit[item] <= 0) return false; h.Fit[item] -= harm / t; h.Day = Day; if (by >= 0) h.By = by; if (h.Fit[item] > 0) return false;
        h.Fit[item] = 0; Spill(b, item, it); pl.Refit(h.Fit); var n = Math.Clamp(t / 12, 2, 12); h.Heap += n; h.Heaped += n; var at = b.ToWorld(it.U, it.V); var z = b.Z + Shell.Floor + it.Level * LevelH; Emit(Fxk.Smash, at.X, at.Y, z + 0.5f, Metal(it.Kind) ? 2 : Stony(it.Kind) ? 1 : 0); if (it.Kind is Furn.Bottles or Furn.Dresser or Furn.Cabinet) Emit(Fxk.Shatter, at.X, at.Y, z + 1.2f, 0.8f, b.Id); Changed(b); Wrecked(b, it.Kind, by); return true;
    }
    /// <summary>What was in it is on the floor: bottles are gone for good, money is there for the taking.</summary>
    void Spill(Building b, int item, FurnItem it)
    {
        if (it.Kind is Furn.Bottles or Furn.Bar && b.Stock[(int)G.Whiskey] is > 0 and var w) Use(b.Stock, G.Whiskey, Math.Max(1, w / 3)); if (OurPlace(b) || b.Ruined) return; var cash = CashIn(b, item); if (cash <= 0) return; if (b.Biz != null && it.Kind is Furn.Counter or Furn.Bar) b.Biz.Till -= cash; else b.Tin -= cash; b.Loose += cash;
    }

    /// <summary>A blast goes through the rooms. Another storey or a wall in between takes the worst of it.</summary>
    void Shock(Building b, Vector3 p, float power, int by, bool inside)
    {
        var pl = PlanOf(b); for (var i = 0; i < pl.Items.Count; i++)
        {
            var it = pl.Items[i]; if (it.Kind == Furn.Stairs) continue; var z = Shell.Floor + it.Level * LevelH; var q = new Vector3(Math.Clamp(p.X, it.U - it.W / 2, it.U + it.W / 2), Math.Clamp(p.Y, it.V - it.D / 2, it.V + it.D / 2), z + 0.5f); var d2 = Vector3.DistanceSquared(p, q); if (d2 > 60 * power) continue; var same = p.Z > z - 0.2f && p.Z < z + LevelH - 0.2f; Batter(b, i, 95 * power / (0.6f + d2) * (same ? 1 : 0.3f) * (inside ? 1 : 0.45f) * R.F(0.8f, 1.2f), by);
        }
    }
    /// <summary>What comes down lands on what stood below it, and what stood on a floor goes with the floor.</summary>
    void Crush(Building b, Fabric f)
    {
        var pl = PlanOf(b); for (var i = 0; i < pl.Items.Count; i++)
        {
            var it = pl.Items[i]; if (it.Kind == Furn.Stairs || it.V < 0 || InBits(b, i)) continue; if (it.Level > 0 && !f.HasFloor(it.Level, it.U, it.V)) { Batter(b, i, 1e5f, -1); continue; }
            var z = Shell.Floor + it.Level * LevelH + 0.6f; var top = it.Level + 1 < pl.Levels && f.HasFloor(it.Level + 1, it.U, it.V) ? z + LevelH - 0.7f : 99; var hit = 0; float w = it.W / 2 + 0.15f, d = it.D / 2 + 0.15f; foreach (var q in f.Dropped) if (q.Z > z && q.Z < top && MathF.Abs(q.X - it.U) < w && MathF.Abs(q.Y - it.V) < d) hit++; if (hit > 0) Batter(b, i, hit * (f.Mass ? 5 : 2.6f), -1);
        }
    }
    /// <summary>A bullet crossing a room. Returns false when something in the room has stopped it.</summary>
    bool Riddle(Bullet s, Building b, Vector2 q)
    {
        var pl = PlanOf(b); if (pl.Rock != null) { if (!pl.Blocked(0, q.X, q.Y)) return true; Emit(Fxk.Spark, s.X, s.Y, s.Z); return false; } var z = s.Z - b.Z - Shell.Floor - s.Level * LevelH; for (var i = 0; i < pl.Items.Count; i++)
        {
            var it = pl.Items[i]; if (it.Level != s.Level || i == s.Through || MathF.Abs(q.X - it.U) > MathF.Max(0.12f, it.W / 2) || MathF.Abs(q.Y - it.V) > MathF.Max(0.12f, it.D / 2) || z > Tall(it.Kind) || InBits(b, i)) continue; s.Through = i; if (it.Kind is Furn.Shelf or Furn.Chair or Furn.GunRack && R.Chance(0.4f)) continue; // between the boards
            var hard = Metal(it.Kind) || Stony(it.Kind); Emit(hard ? Fxk.Spark : Fxk.Chop, s.X, s.Y, s.Z); if (it.Kind == Furn.Bottles) Emit(Fxk.Shatter, s.X, s.Y, s.Z, 0.3f, b.Id); var gone = Batter(b, i, s.Damage * (hard ? 0.05f : 0.4f), s.By); if (s.By == You && gone) Broke(b, "shot up the furniture of", 400); if (hard) return false; s.Damage *= it.Kind switch { Furn.Wall => 0.65f, Furn.Bottles or Furn.Chair or Furn.Blackboard => 0.9f, Furn.Sacks => 0.2f, _ => 0.6f }; if (s.Damage < 9) return false;
        }
        return true;
    }
    /// <summary>The piece of furniture straight ahead of somebody indoors, and how far off it is.</summary>
    (int item, float far)? FurnAhead(Person p, float dir, float reach)
    {
        if (p.In < 0) return null; var b = Buildings[p.In]; var pl = PlanOf(b); var a = b.ToLocal(p.X, p.Y); var v = Along(dir); var d = b.ToLocal(p.X + v.X, p.Y + v.Y) - a;
        for (var t = 0.1f; t <= reach; t += 0.12f) { var q = a + d * t; for (var i = 0; i < pl.Items.Count; i++) { var it = pl.Items[i]; if (it.Level == p.Level && Tough(it.Kind) < 1e6f && it.Kind != Furn.Rug && MathF.Abs(q.X - it.U) < it.W / 2 + 0.1f && MathF.Abs(q.Y - it.V) < it.D / 2 + 0.1f && !InBits(b, i)) return (i, t); } } return null;
    }
    /// <summary>An axe through a table, or a boot through a chair.</summary>
    bool SmashUp(Person p, float dir, float reach)
    {
        if (FurnAhead(p, dir, reach) is not { } f) return false; var b = Buildings[p.In]; var it = PlanOf(b).Items[f.item]; var tool = p.Drawn ? p.Weapon : G.Count; var axe = Goods.Hews(tool); if (it.Kind == Furn.Wall && !axe) return false; var at = p.Pos + Along(dir) * MathF.Max(0.3f, f.far); var hard = Metal(it.Kind) || Stony(it.Kind);
        Emit(hard ? Fxk.Spark : axe ? Fxk.Chop : Fxk.Thud, at.X, at.Y, b.Z + Shell.Floor + it.Level * LevelH + 0.8f); if (!Batter(b, f.item, (tool == G.Broadaxe ? 26 : axe ? 15 : tool == G.Knife ? 3 : 4.5f) * (hard ? 0.25f : 1) * R.F(0.8f, 1.2f), p.Id)) return true; if (p.IsPlayer) { Broke(b, "smashed up the furniture of", 500); if (b.Owner == You) Toast($"The {PieceName(it.Kind)} is in pieces."); } return true;
    }
    /// <summary>Two people at each other's throats do not look where they are going.</summary>
    void Stumble(Person hit) { if (hit.In < 0 || !R.Chance(0.3f)) return; if (FurnAhead(hit, R.F(0, MathF.Tau), 1.1f) is not { } f || PlanOf(Buildings[hit.In]).Items[f.item].Kind is Furn.Wall) return; Batter(Buildings[hit.In], f.item, R.F(4, 11), hit.Id); }

    /// <summary>What it takes to put the furniture right again.</summary>
    static void Joinery(Building b, Layout pl, Action<G, float> add, ref float labor)
    {
        if (b.Harm.Fit is not { } fit) return; float wood = 0, iron = 0, cloth = 0, brick = 0, glass = 0; var n = 0; for (var i = 0; i < Math.Min(fit.Length, pl.Items.Count); i++) { if (fit[i] > 0) continue; n++; var it = pl.Items[i]; var big = MathF.Max(0.25f, it.W * it.D); if (it.Kind == Furn.Dynamo) add(G.Dynamo, 1); else if (Metal(it.Kind)) iron += 2 + big; else if (Stony(it.Kind)) brick += 6 * big; else wood += it.Kind switch { Furn.Chair => 0.4f, Furn.Rug or Furn.Sacks or Furn.Bedroll or Furn.Plant => 0, Furn.Picture or Furn.Antlers => 0.2f, _ => 0.8f + big * 0.8f }; if (it.Kind is Furn.Bed or Furn.Rug or Furn.Altar or Furn.Sewing or Furn.Sacks or Furn.Armchair or Furn.Sofa or Furn.Bedroll) cloth += 1; if (it.Kind is Furn.Bottles or Furn.Dresser) glass += 0.5f; labor += 8 + Tough(it.Kind) * 0.12f; }
        if (n == 0) return; add(G.Plank, wood); add(G.Nails, wood / 6); add(G.Iron, iron); add(G.Cloth, cloth); add(G.Brick, brick); add(G.Glass, glass);
    }
    /// <summary>Puts back this many of the broken pieces.</summary>
    void Refurnish(Building b, float share)
    {
        if (b.Harm?.Fit is not { } fit) return; var left = fit.Count(x => x <= 0); var n = (int)MathF.Ceiling(left * share); if (n <= 0) return; for (var i = 0; i < fit.Length && n > 0; i++) if (fit[i] <= 0) { fit[i] = 1; n--; } PlanOf(b).Refit(fit);
    }
}
