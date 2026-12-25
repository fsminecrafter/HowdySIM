using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>Something the player can put together at home: how big it is, what it takes and how long.</summary>
public sealed record Craft(Furn Kind, string Name, string Group, float W, float D, float Minutes, Qty[] Cost, bool Joiner = true);
/// <summary>What has been put away in one particular cupboard. The goods themselves are in the stock of the house.</summary>
public sealed class Bin { public float U, V; public int L; public int[] N = new int[Goods.N]; }

/// <summary>
/// A house one has raised oneself is four walls and a floor. Partitions, beds, tables and cupboards are made on the spot
/// out of planks, nails and cloth, or carried in ready-made from the carpenter's, and set down where one wants them.
/// </summary>
public sealed partial class World
{
    static Craft Of(Furn k, string name, string group, float w, float d, float min, bool joiner, params (G g, int n)[] q) => new(k, name, group, w, d, min, q.Select(x => new Qty(x.g, x.n)).ToArray(), joiner);
    public static readonly Craft[] Crafts =
    [
        Of(Furn.Wall, "Partition, one metre", "Walls", 1, 0.15f, 3, false, (G.Plank, 3), (G.Nails, 1)), Of(Furn.Wall, "Partition, two metres", "Walls", 2, 0.15f, 5, false, (G.Plank, 6), (G.Nails, 1)), Of(Furn.Frame, "Doorway", "Walls", 1, 0.15f, 4, false, (G.Plank, 2), (G.Nails, 1)),
        Of(Furn.Bed, "Bed", "Bedroom", 1.1f, 2, 8, true, (G.Plank, 6), (G.Nails, 1), (G.Cloth, 2)), Of(Furn.Bed, "Double bed", "Bedroom", 1.6f, 2, 10, true, (G.Plank, 9), (G.Nails, 2), (G.Cloth, 3)), Of(Furn.Bedroll, "Bedroll", "Bedroom", 0.75f, 1.9f, 1, false, (G.Cloth, 2)), Of(Furn.Nightstand, "Nightstand", "Bedroom", 0.42f, 0.4f, 4, true, (G.Plank, 2), (G.Nails, 1)),
        Of(Furn.Wardrobe, "Wardrobe", "Bedroom", 1.05f, 0.55f, 10, true, (G.Plank, 9), (G.Nails, 2)), Of(Furn.Dresser, "Dresser with a mirror", "Bedroom", 0.95f, 0.45f, 9, true, (G.Plank, 6), (G.Nails, 1), (G.Glass, 1)), Of(Furn.Trunk, "Chest", "Bedroom", 0.9f, 0.5f, 6, true, (G.Plank, 4), (G.Nails, 1), (G.Iron, 1)), Of(Furn.Washstand, "Washstand", "Bedroom", 0.65f, 0.42f, 5, true, (G.Plank, 3), (G.Nails, 1), (G.Brick, 2)),
        Of(Furn.Table, "Table", "Living", 1.1f, 1.1f, 6, true, (G.Plank, 4), (G.Nails, 1)), Of(Furn.Table, "Long table", "Living", 2.2f, 1, 8, true, (G.Plank, 7), (G.Nails, 1)), Of(Furn.Chair, "Chair", "Living", 0.45f, 0.45f, 3, true, (G.Plank, 2)), Of(Furn.Bench, "Bench", "Living", 1.8f, 0.45f, 3, true, (G.Plank, 3), (G.Nails, 1)), Of(Furn.Rocker, "Rocking chair", "Living", 0.62f, 0.8f, 6, true, (G.Plank, 3), (G.Nails, 1), (G.Cloth, 1)),
        Of(Furn.Armchair, "Armchair", "Living", 0.74f, 0.74f, 8, true, (G.Plank, 3), (G.Nails, 1), (G.Cloth, 2)), Of(Furn.Sofa, "Settee", "Living", 1.8f, 0.78f, 11, true, (G.Plank, 5), (G.Nails, 1), (G.Cloth, 4)), Of(Furn.SideTable, "Side table with a lamp", "Living", 0.45f, 0.45f, 4, true, (G.Plank, 2), (G.Glass, 1)), Of(Furn.Bookcase, "Bookcase", "Living", 1, 0.35f, 8, true, (G.Plank, 6), (G.Nails, 1), (G.Paper, 2)), Of(Furn.Desk, "Desk", "Living", 1.3f, 0.7f, 8, true, (G.Plank, 6), (G.Nails, 1)),
        Of(Furn.Stove, "Iron stove", "Kitchen", 0.8f, 0.8f, 8, false, (G.Iron, 6)), Of(Furn.Fireplace, "Fireplace", "Kitchen", 1.6f, 0.6f, 14, false, (G.Brick, 40), (G.Plank, 1)), Of(Furn.Sink, "Sink with a pump", "Kitchen", 1.1f, 0.5f, 8, false, (G.Plank, 4), (G.Nails, 1), (G.Iron, 2)), Of(Furn.Cabinet, "Cabinet", "Kitchen", 1.2f, 0.42f, 9, true, (G.Plank, 8), (G.Nails, 2)), Of(Furn.Shelf, "Shelves", "Kitchen", 1, 0.36f, 5, true, (G.Plank, 4), (G.Nails, 1)),
        Of(Furn.WoodBox, "Wood box", "Kitchen", 0.7f, 0.45f, 3, true, (G.Plank, 3), (G.Nails, 1)), Of(Furn.Barrel, "Barrel", "Kitchen", 0.6f, 0.6f, 5, true, (G.Plank, 3), (G.Iron, 1)), Of(Furn.Crate, "Crate", "Kitchen", 0.8f, 0.8f, 3, true, (G.Plank, 3), (G.Nails, 1)), Of(Furn.Churn, "Butter churn", "Kitchen", 0.4f, 0.4f, 4, true, (G.Plank, 2)),
        Of(Furn.Rug, "Rug", "Comforts", 2.2f, 1.5f, 1, false, (G.Cloth, 3)), Of(Furn.Picture, "Picture", "Comforts", 0.7f, 0.04f, 1, false, (G.Plank, 1), (G.Paper, 1)), Of(Furn.Antlers, "Antlers", "Comforts", 0.6f, 0.04f, 1, false, (G.Hide, 1), (G.Plank, 1)), Of(Furn.Plant, "Potted fern", "Comforts", 0.4f, 0.4f, 1, false, (G.Brick, 2)), Of(Furn.Coats, "Coat pegs", "Comforts", 0.8f, 0.2f, 1, false, (G.Plank, 1)), Of(Furn.Clock, "Grandfather clock", "Comforts", 0.46f, 0.32f, 8, false, (G.Plank, 5), (G.Nails, 1), (G.Luxury, 1)),
        Of(Furn.Phonograph, "Phonograph", "Comforts", 0.55f, 0.55f, 2, false, (G.Luxury, 3), (G.Plank, 2)), Of(Furn.Tub, "Bathtub", "Comforts", 1.7f, 0.8f, 6, false, (G.Iron, 5)), Of(Furn.GunRack, "Gun rack", "Comforts", 1.2f, 0.35f, 5, true, (G.Plank, 5), (G.Nails, 1)),
    ];
    /// <summary>What a piece is called in the furnishing book.</summary>
    public static string PieceTitle(Furn k) => k switch { Furn.Wall => "Partition", Furn.Bed => "Bed", Furn.Table => "Table", _ => Array.Find(Crafts, c => c.Kind == k)?.Name ?? char.ToUpperInvariant(PieceName(k)[0]) + PieceName(k)[1..] };
    public static readonly string[] CraftGroups = ["Walls", "Bedroom", "Living", "Kitchen", "Comforts"];

    /// <summary>May the player shift the furniture about in here?</summary>
    public bool MayFit(Building b) => b != null && b.Owner == You && Specs.IsHome(b.Kind) && b.Project < 0 && !b.Ruined;
    static int Fixed(Building b) => b.Spec.Levels > 1 ? b.Spec.Levels : 0; // the stairs come first in the list and are part of the house

    /// <summary>A house bought with everything in it becomes the player's to rearrange, piece by piece.</summary>
    void TakeOver(Building b) { if (b.Own != null) return; var pl = PlanOf(b); b.Own = pl.Items.Skip(Fixed(b)).Where(f => f.V >= 0).ToList(); var fit = b.Harm?.Fit; b.Plan = null; if (fit != null && PlanOf(b).Items.Count != fit.Length) b.Harm.Fit = null; b.Inner++; }

    int AtHand(Building b, G g) => Player.Inv[(int)g] + Held(b, g);
    /// <summary>What is still wanting for this piece, or null when everything is there. A ready-made piece from the carpenter's does instead of the wood.</summary>
    public string Wanting(Building b, Craft c, out bool ready) { ready = c.Joiner && AtHand(b, G.Furniture) > 0; if (ready) return null; var l = new List<string>(); foreach (var q in c.Cost) if (AtHand(b, q.Good) is var n && n < q.N) l.Add(Few(q.Good, q.N - n)); return l.Count == 0 ? null : string.Join(", ", l); }

    static string Few(G g, int n) { var s = Goods.Name(g).ToLowerInvariant(); return g == G.Nails ? n == 1 ? "a box of nails" : $"{n} boxes of nails" : n > 1 ? $"{n} {s}" : s.EndsWith('s') && g is not (G.Glass or G.Luxury) ? $"a {s[..^1]}" : $"1 {s}"; }
    /// <summary>Would it stand well there? Null if so, otherwise the reason why not.</summary>
    public string FitProblem(Building b, FurnItem f) => PlanOf(b).Try(f) ?? (Player.Level != f.Level ? "That is on another floor." : Vector2.Distance(b.ToLocal(Player.X, Player.Y), new(f.U, f.V)) > 6.5f ? "Stand nearer to it." : null);

      
    /// <summary>Starts putting a piece together where it is to stand.</summary>
    public string FitUp(Building b, Craft c, FurnItem f)
    {
        if (!MayFit(b) || Player.In != b.Id) return "This is not your house."; if (Busy != null) return "One thing at a time."; TakeOver(b); if (Wanting(b, c, out var ready) is { } no) return $"You still need {no}."; if (FitProblem(b, f) is { } bad) return bad;
        _making = f; _craft = c; _ready = ready; Begin(Act.Fit, b.Id, ready ? 1.5f : c.Minutes, ready ? $"setting down the {c.Name.ToLowerInvariant()}" : $"making a {c.Name.ToLowerInvariant()}"); return null;
    }
    void FitStep(Person p)
    {
        var b = B(BusyId); if (b == null || p.In != b.Id || _making == null) { Busy = null; return; } var at = b.ToWorld(_making.U, _making.V); p.Dir = Mx.TurnToward(p.Dir, MathF.Atan2(at.Y - p.Y, at.X - p.X), 0.9f); p.Pose = _ready || _craft.Kind is Furn.Rug or Furn.Bedroll or Furn.Plant ? Pose.Crouch : Pose.Hammer; if (!_ready && (int)(BusyT * 1.6f) != (int)((BusyT - Dt) * 1.6f)) Emit(Fxk.Hammer, at.X, at.Y, b.Z + Shell.Floor + p.Level * LevelH + 0.5f);
        if (BusyT < BusyNeed) return; Busy = null; if (Wanting(b, _craft, out var ready) is { } no) { Toast($"You still need {no}."); return; } if (PlanOf(b).Try(_making) is { } bad) { Toast(bad); return; }
        void Spend(G g, int n) { var k = Math.Min(n, p.Inv[(int)g]); Use(p.Inv, g, k); Use(b.Stock, g, n - k); } if (ready) Spend(G.Furniture, 1); else foreach (var q in _craft.Cost) Spend(q.Good, q.N);
        if (b.Harm?.Fit is { } fit) { var l = fit.ToList(); l.Insert(Math.Min(l.Count, Fixed(b) + b.Own.Count), 1); b.Harm.Fit = l.ToArray(); } b.Own.Add(_making); b.Plan = null; b.Inner++; _making = null; Me.Made++;
    }

    /// <summary>The house as it would be with one piece carried out of it, to try that piece somewhere else.</summary>
    public Layout Without(Building b, int item) { TakeOver(b); var i = item - Fixed(b); if (i < 0 || i >= b.Own.Count) return PlanOf(b); var f = b.Own[i]; b.Own.RemoveAt(i); var l = new Layout(b); b.Own.Insert(i, f); return l; }
    /// <summary>May this piece of the plan be picked up? The stairs and the chairs on the balcony stay where they are.</summary>
    public bool Movable(Building b, int item) => MayFit(b) && item >= Fixed(b) && item < PlanOf(b).Items.Count && PlanOf(b).Items[item].V >= 0;
    string InUse(Building b, FurnItem f) { if (Vector2.Distance(b.ToLocal(Player.X, Player.Y), new(f.U, f.V)) > 6.5f) return "Stand nearer to it."; if (InBed) return "Get up first."; var at = b.ToWorld(f.U, f.V); foreach (var q in PeopleNear(at.X, at.Y, 1.1f)) if (q.In == b.Id && q.Level == f.Level && q.Pose is Pose.Sleep or Pose.Sit && !q.IsPlayer) return $"{q.Name} is using it."; return null; }
    /// <summary>Carries a piece to another place in the house, with everything that is in it.</summary>
    public string Shift(Building b, int item, FurnItem to)
    {
        if (Player.In != b.Id || !Movable(b, item)) return "That is part of the house."; if (Busy != null) return "One thing at a time."; var f = PlanOf(b).Items[item]; if (InUse(b, f) is { } who) return who; if (to.Kind != f.Kind || to.Level != f.Level) return "That is on another floor."; if (Without(b, item).Try(to) is { } no) return no; if (Vector2.Distance(b.ToLocal(Player.X, Player.Y), new(to.U, to.V)) > 6.5f) return "Stand nearer to it.";
        if (BinOf(b, f) is { } bin) { bin.U = to.U; bin.V = to.V; } b.Own[item - Fixed(b)] = to; b.Plan = null; b.Inner++; Rummaging = null; var at = b.ToWorld(to.U, to.V); Emit(Fxk.Rattle, at.X, at.Y, 0.6f); return null;
    }

    /// <summary>Knocks a piece apart again. Better than half of the material can be used once more.</summary>
    public string TakeApart(Building b, int item)
    {
        if (!MayFit(b) || Player.In != b.Id) return "This is not your house."; if (!Movable(b, item)) return "That is part of the house."; var f = PlanOf(b).Items[item]; if (InUse(b, f) is { } who) return who;
        TakeOver(b); var broken = InBits(b, item); var c = Array.Find(Crafts, x => x.Kind == f.Kind && MathF.Abs(Math.Max(x.W, x.D) - Math.Max(f.W, f.D)) < 0.3f) ?? Array.Find(Crafts, x => x.Kind == f.Kind); var i = item - Fixed(b); b.Own.RemoveAt(i); if (b.Harm?.Fit is { } fit) b.Harm.Fit = fit.Where((_, k) => k != item).ToArray(); b.Bins?.RemoveAll(x => x.L == f.Level && MathF.Abs(x.U - f.U) < 0.1f && MathF.Abs(x.V - f.V) < 0.1f); b.Plan = null; b.Inner++; Rummaging = null;
        var at = b.ToWorld(f.U, f.V); Emit(Fxk.Hammer, at.X, at.Y, b.Z + 0.6f); if (!broken && c != null) foreach (var q in c.Cost) { var n = (int)MathF.Round(q.N * 0.6f); if (n > 0) Make(b.Stock, q.Good, n); } return null;
    }

    // ------------------------------------------------------------------ cupboards with something in them

    /// <summary>How much can be put away in a piece of furniture, in kilos.</summary>
    public static float Holds(Furn f) => f switch { Furn.Bed => 6, Furn.Nightstand => 8, Furn.Washstand => 10, Furn.Desk => 20, Furn.Sink => 30, Furn.Dresser => 50, Furn.Bookcase or Furn.Bottles => 50, Furn.Shelf or Furn.WoodBox or Furn.Barrel => 70, Furn.GunRack or Furn.Sacks => 80, Furn.Wardrobe or Furn.Crate => 100, Furn.Trunk or Furn.Counter or Furn.Bar => 120, Furn.Cabinet => 140, _ => 0 };
    static Bin BinOf(Building b, FurnItem f, bool make = false) { var x = b.Bins?.Find(q => q.L == f.Level && MathF.Abs(q.U - f.U) < 0.1f && MathF.Abs(q.V - f.V) < 0.1f); if (x != null) { if (x.N.Length < Goods.N) Array.Resize(ref x.N, Goods.N); } else if (make) (b.Bins ??= new()).Add(x = new Bin { U = f.U, V = f.V, L = f.Level }); return x; }
    /// <summary>What is in one cupboard of one's own: what was put there, and whatever lies about the house that belongs in such a place.</summary>
    int InBin(Building b, int item, G g) { var f = PlanOf(b).Items[item]; int n = Held(b, g), i = (int)g, sum = 0; if (n <= 0) return 0; if (b.Bins != null) foreach (var x in b.Bins) if (i < x.N.Length) { if (sum + x.N[i] > n) x.N[i] = Math.Max(0, n - sum); sum += x.N[i]; } return (BinOf(b, f)?.N[i] ?? 0) + (n > sum && Belongs(b, g) == item ? n - sum : 0); }
    /// <summary>Where the household would keep this if nobody said otherwise.</summary>
    int Belongs(Building b, G g) { var items = PlanOf(b).Items; int best = -1, like = 0, turn = 0; for (var k = 0; k < items.Count; k++) { var v = Cupboard(b, items[k]) && !InBits(b, k) ? Keeps(items[k].Kind, g) + 1 : 0; if (v <= 0 || items[k].Kind is Furn.Bed && v < 2) continue; if (v > like) { like = v; best = k; turn = 1; } else if (v == like && Mx.Hash01(b.Seed, (int)g * 31 + k, 5) < 1f / ++turn) best = k; } return best; }
    public float LoadOf(Building b, int item) { var w = 0f; for (var i = 0; i < Goods.N; i++) if (InBin(b, item, (G)i) is > 0 and var n) w += n * Goods.Of((G)i).Weight; return w; }
}
