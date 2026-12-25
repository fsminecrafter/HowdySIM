using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>
/// What people keep in their drawers. Everything in a cupboard is really in the house: goods the household owns, and the
/// money they have put by. Take it and they are without it, and sooner or later somebody opens the drawer and finds out.
/// </summary>
public sealed partial class World
{
    /// <summary>A cupboard standing open in front of the player: which house, and which piece of furniture in it.</summary>
    public readonly record struct Opened(int B, int Item);
     public bool Furnished;

    static readonly Furn[] Cupboards = [Furn.Dresser, Furn.Trunk, Furn.Cabinet, Furn.Shelf, Furn.Desk, Furn.Crate, Furn.Barrel, Furn.Sacks, Furn.GunRack, Furn.Bottles, Furn.Counter, Furn.Bar, Furn.Wardrobe, Furn.Nightstand, Furn.Washstand, Furn.Sink, Furn.Bookcase, Furn.WoodBox];
    public static string FurnName(Furn f) => f switch { Furn.Bed => "mattress", Furn.GunRack => "gun rack", Furn.Sacks => "sacks", Furn.Bottles => "bottle shelf", Furn.Counter => "counter drawer", Furn.Bar => "drawer behind the bar", Furn.Sink => "cupboard under the sink", Furn.WoodBox => "wood box", _ => f.ToString().ToLowerInvariant() };
    static bool Small(G g) => Goods.Of(g).Weight <= 12 && g is not (G.Furniture or G.StreetLamp or G.Coffin);
    /// <summary>Would anybody think of keeping this in there? Higher is likelier.</summary>
    static int Keeps(Furn f, G g) => f switch
    {
        Furn.Dresser => Goods.IsPrize(g) ? 4 : g is G.Clothes or G.Luxury or G.Derringer or G.Snub or G.Cloth ? 3 : Goods.IsSidearm(g) || Goods.IsRound(g) || g is G.Holster or G.Tobacco or G.Gold or G.Medicine or G.Newspaper ? 2 : 0,
        Furn.Trunk => Goods.IsGun(g) && g is not (G.Derringer or G.Snub) || Goods.IsRound(g) || g is G.Gold or G.Knife or G.Bandolier or G.Broad or G.Holster or G.Scope or G.Dynamite or G.Charge or G.Wire or G.Blaster ? 3 : g is G.Clothes or G.Cloth or G.Luxury or G.Tools or G.Leather or G.Saddle ? 2 : 1,
        Furn.Wardrobe => g is G.Clothes || Garb.Is(g) ? 4 : g is G.Holster or G.Bandolier or G.Broad or G.Cloth ? 3 : g is G.Luxury or G.Shotgun or G.Leather ? 2 : 0, Furn.Nightstand => Goods.IsPrize(g) ? 3 : g is G.Derringer or G.Snub or G.Medicine ? 4 : Goods.IsSidearm(g) ? 3 : g is G.Tobacco or G.Luxury ? 2 : 0, Furn.Washstand => g is G.Medicine ? 3 : g is G.Cloth ? 2 : 0,
        Furn.Sink => g is G.Kerosene or G.Matches or G.Whiskey or G.Vegetables ? 2 : 0, Furn.Bookcase => g is G.Paper or G.Newspaper ? 4 : g is G.Gold ? 2 : 0, Furn.WoodBox => g is G.Coal ? 4 : g is G.Lumber or G.Plank ? 2 : 0,
        Furn.Cabinet => g is G.Whiskey or G.Medicine or G.Coffee or G.Tobacco or G.Newspaper or G.Paper or G.Luxury ? 3 : g is G.Canned or G.Bread or G.Derringer or G.Snub ? 2 : 1,
        Furn.Shelf => g is G.Eggs or G.Milk or G.Bread or G.Canned or G.Coffee or G.Vegetables or G.Meat or G.Flour or G.Kerosene or G.Matches ? 3 : 1,
        Furn.Desk => g is G.Paper or G.Newspaper or G.Derringer or G.Snub ? 3 : g is G.Tobacco or G.Whiskey ? 2 : 0,
        Furn.Crate => g is G.Canned or G.Tools or G.Dynamite or G.Charge or G.Wire or G.Blaster or G.Glass or G.Nails ? 2 : 1, Furn.Barrel => g is G.Nails or G.Whiskey or G.Flour or G.Kerosene ? 2 : 0, Furn.Sacks => g is G.Flour or G.Coffee or G.Corn or G.Wheat or G.Vegetables or G.Coal ? 3 : 0,
        Furn.GunRack => Goods.IsGun(g) || Goods.IsRound(g) || g is G.Scope ? 4 : 0, Furn.Bottles => g == G.Whiskey ? 4 : 0, _ => 0,
    };

    /// <summary>One's own house, where things can be put away as well as taken.</summary>
    /// <summary>Whether a place belongs to any player.</summary>
    bool OurPlace(Building b) { foreach (var s in _seats) using (As(s)) if (MyPlace(b)) return true; return false; }
    public bool MyPlace(Building b) => b.Owner == You || Player.Home == b.Id || b.Biz?.Owner == You;
    static bool Lived(Building b) => Specs.IsHome(b.Kind) || b.Kind is BKind.Farm or BKind.Ranch or BKind.LumberCamp or BKind.Trapper or BKind.Hideout;
    static int Held(Building b, G g) => b.Biz != null ? Free(b, g) : b.Stock[(int)g];

    /// <summary>What is in this one piece of furniture. Each kind of thing has its one place in the house, so nothing turns up twice.</summary>
    public (List<(G good, int n)> goods, long cash) Inside(Building b, int item)
    {
        var l = new List<(G, int)>(); var items = PlanOf(b).Items; var mine = MyPlace(b); for (var i = 0; i < Goods.N; i++)
        {
            var g = (G)i; var n = Held(b, g); if (n <= 0) continue; if (mine) { if (InBin(b, item, g) is > 0 and var k0) l.Add((g, k0)); continue; } if (!Small(g)) continue; int best = -1, like = 0, turn = 0; for (var k = 0; k < items.Count; k++) { var v = Cupboard(b, items[k]) && !InBits(b, k) ? Keeps(items[k].Kind, g) : 0; if (v <= 0) continue; if (v > like) { like = v; best = k; turn = 1; } else if (v == like && Mx.Hash01(b.Seed, i * 31 + k, 5) < 1f / ++turn) best = k; }
            if (best == item) l.Add((g, n));
        }
        return (l, CashIn(b, item));
    }
    bool Cupboard(Building b, FurnItem f) => Array.IndexOf(Cupboards, f.Kind) >= 0 && (f.Kind is not (Furn.Counter or Furn.Bar) || b.Biz != null) || f.Kind == Furn.Bed && Lived(b);
    long CashIn(Building b, int item)
    {
        var items = PlanOf(b).Items; if (b.Kind == BKind.Bank) return items[item].Kind == Furn.Counter ? DrawerOf(b) : 0; if (b.Biz != null && items[item].Kind is Furn.Counter or Furn.Bar) return items.FindIndex(f => f.Kind is Furn.Counter or Furn.Bar) == item ? Math.Min(b.Biz.Till / 3, 4000) : 0; if (b.Tin <= 0) return 0; if (MyPlace(b)) return b.Tin;
        int best = -1, turn = 0; for (var k = 0; k < items.Count; k++) if (Cupboard(b, items[k]) && !InBits(b, k) && items[k].Kind is Furn.Dresser or Furn.Trunk or Furn.Cabinet or Furn.Bed or Furn.Desk or Furn.Nightstand or Furn.Bookcase && Mx.Hash01(b.Seed, k, 17) < 1f / ++turn) best = k; return best == item ? b.Tin : 0;
    }

    void SearchOptions(Person p, Building b, Action<Act, string, int, float, float> add)
    {
        var open = b.Biz != null && OpenNow(b) && !MyPlace(b); if (open && p.Level == 0 && !Lived(b) || b.Kind is BKind.Sheriff && open || b.Project >= 0) return; var pl = PlanOf(b); var q = b.ToLocal(p.X, p.Y); var near = new List<(float d, int i)>();
        for (var i = 0; i < pl.Items.Count; i++)
        {
            var f = pl.Items[i]; if (f.Level != p.Level || !Cupboard(b, f) || InBits(b, i)) continue; var at = new Vector2(Math.Clamp(q.X, f.U - f.W / 2, f.U + f.W / 2), Math.Clamp(q.Y, f.V - f.D / 2, f.V + f.D / 2)); var d = Vector2.Distance(at, q) + (f.Kind == Furn.Bed ? 0.25f : 0); if (d >= 1) continue;
            var walled = false; foreach (var w in pl.Items) if (w.Kind == Furn.Wall && w.Level == p.Level) for (var k = 0.1f; k < 1 && !walled; k += 0.2f) { var m = Vector2.Lerp(q, at, k); walled = MathF.Abs(m.X - w.U) < w.W / 2 && MathF.Abs(m.Y - w.V) < w.D / 2; } if (!walled) near.Add((d, i));
        }
        foreach (var (_, best) in near.OrderBy(x => x.d).Take(3)) { var it = pl.Items[best]; var c = b.ToWorld(it.U, it.V); add(Act.Search, MyPlace(b) ? it.Kind == Furn.Bed ? "Look under the mattress" : $"Open the {FurnName(it.Kind)}" : it.Kind == Furn.Bed ? "Feel under the mattress" : it.Kind is Furn.Counter or Furn.Bar ? "Try the cash drawer" : $"Go through the {FurnName(it.Kind)}", best, c.X, c.Y); }
    }

    /// <summary>Is somebody looking on who minds? The first time costs you; after that they know already.</summary>
    bool SeenAt(Building b, string doing, long price)
    {
        var p = Player; if (MyPlace(b)) return false; Person who = null; foreach (var q in PeopleNear(p.X, p.Y, 14)) if (q != p && q.Alive && q.In == b.Id && q.Pose != Pose.Sleep && q.Age(Day) > 6 && q.Surrender <= 0 && q.Captor < 0 && q.JailUntil < Time && !(q.Gang >= 0 && q.Gang == p.Gang) && q.LikeOf(You) < 0.6f && Sees(q, p) && (who == null || q.Brave > who.Brave)) who = q;
        if (who == null) return false; if (Time - _caught < 25) return true; _caught = Time; Crime(p, Ev.Theft, $"{p.Name} was caught {doing} at {NameOf(b)}.", price, p.X, p.Y, who.Id, b.Id); Say(who, R.Pick(new[] { "Thief! Get away from there!", "What do you think you're doing?", "That is not yours!", "Help! We're being robbed!" }), 5); React(who, p); Toast("Somebody saw you."); return true;
    }

    void SearchStep(Person p)
    {
        var b = B(p.In); if (b == null || BusyId >= PlanOf(b).Items.Count) { Busy = null; return; } var f = PlanOf(b).Items[BusyId]; var at = b.ToWorld(f.U, f.V); p.Dir = Mx.TurnToward(p.Dir, MathF.Atan2(at.Y - p.Y, at.X - p.X), 0.9f); p.Pose = f.Kind is Furn.Bed or Furn.Trunk or Furn.Crate or Furn.Barrel or Furn.Sacks ? Pose.Crouch : Pose.Work; if ((int)(BusyT * 1.4f) != (int)((BusyT - Dt) * 1.4f)) Emit(Fxk.Rattle, p.X, p.Y, 0.4f);
        if (BusyT < BusyNeed) return; Busy = null; SeenAt(b, "going through the drawers", 500); Rummaging = new(b.Id, BusyId);
    }

    /// <summary>Takes things out of the open cupboard.</summary>
    public int TakeOut(G g, int n)
    {
        if (Rummaging is not { } o || B(o.B) is not { } b || Player.In != b.Id) return 0; n = Math.Min(n, MyPlace(b) ? InBin(b, o.Item, g) : Held(b, g)); if (n > 0 && Room(g) <= 0) Toast(NoRoom(g)); n = Math.Min(n, Room(g)); if (n <= 0) return 0; if (MyPlace(b)) { var bin = BinOf(b, PlanOf(b).Items[o.Item]); if (bin != null) bin.N[(int)g] = Math.Max(0, bin.N[(int)g] - n); Move(b.Stock, Player.Inv, g, n); return n; } Move(b.Stock, Player.Inv, g, n); var worth = (long)Goods.Of(g).Price * n; b.Missed += worth; SeenAt(b, $"stealing {Goods.Name(g).ToLowerInvariant()}", 300 + worth); return n;
    }
    public long TakeCash()
    {
        if (Rummaging is not { } o || B(o.B) is not { } b || Player.In != b.Id) return 0; var n = CashIn(b, o.Item); if (n <= 0) return 0; if (b.Biz != null && PlanOf(b).Items[o.Item].Kind is Furn.Counter or Furn.Bar) b.Biz.Till -= n; else b.Tin -= n; Player.Money += n; Emit(Fxk.Coin, Player.X, Player.Y); if (b.Kind == BKind.Bank && !MyPlace(b)) StrongOf(b).Front = 0; if (Me.Raid is { } rd && rd.B == b.Id) rd.Took += n; else if (!MyPlace(b)) { b.Missed += n; Me.Robberies++; SeenAt(b, "stealing money", 400 + n); } return n;
    }
    /// <summary>At home: puts something away for later, or money in the tin.</summary>
    public int PutAway_(G g, int n)
    {
        if (Rummaging is not { } o || B(o.B) is not { } b || !MyPlace(b)) return 0; var f = PlanOf(b).Items[o.Item]; var left = Holds(f.Kind) - LoadOf(b, o.Item); var fits = Goods.Of(g).Weight <= 0 ? n : (int)MathF.Floor(left / Goods.Of(g).Weight + 0.001f); n = Math.Min(n, Player.Inv[(int)g]); if (n > 0 && fits <= 0) { Toast($"There is no more room in the {FurnName(f.Kind)}."); return 0; }
        n = Math.Min(n, fits); if (n <= 0) return 0; Move(Player.Inv, b.Stock, g, n); BinOf(b, f, true).N[(int)g] += n; return n;
    }
    public void SaveUp(long c) { if (Rummaging is not { } o || B(o.B) is not { } b || !MyPlace(b)) return; c = Math.Min(c, Player.Money); Player.Money -= c; b.Tin += c; }

    // ------------------------------------------------------------------ how it gets there

    /// <summary>The things a household has had for years, better ones in the better houses.</summary>
    void Keepsakes(Building b, bool brought)
    {
        if (!Specs.IsHome(b.Kind) && b.Kind is not (BKind.Farm or BKind.Ranch) || b.Folk.Count == 0 || b.Project >= 0 || b.Ruined) return; var r = new Rng(b.Seed ^ 0x7A11); var rank = b.Kind switch { BKind.Mansion or BKind.Villa or BKind.Townhouse => 4, BKind.TallHouse => 3, BKind.House or BKind.Ranch => 2, BKind.Farm or BKind.Cabin => 1, _ => 0 }; var rural = b.Kind is BKind.Farm or BKind.Ranch or BKind.Cabin;
        void Add(G g, float chance, int lo, int hi) { var k = r.F(0, 1); var n = r.I(lo, hi + 1); if (k >= chance) return; b.Stock[(int)g] += n; if (brought) Ledger.Imported[(int)g] += n; }
        Add(G.Clothes, 0.8f, 1, 1 + rank); Add(G.Tobacco, 0.5f, 1, 3); Add(G.Whiskey, 0.35f + 0.1f * rank, 1, 2); Add(G.Medicine, 0.3f, 1, 2); Add(G.Coffee, 0.6f, 1, 3); Add(G.Newspaper, 0.2f + 0.1f * rank, 1, 2); Add(G.Cloth, 0.25f, 1, 2); Add(G.Knife, 0.15f, 1, 1); Add(rural ? G.Shells : G.NineRev, rural ? 0.7f : 0.3f, 6, 24); Add(G.Luxury, 0.06f + 0.22f * rank, 1, Math.Max(1, rank)); Add(G.Derringer, rank >= 2 ? 0.16f : 0.04f, 1, 1); Add(G.Revolver, 0.10f, 1, 1); Add(G.Shotgun, rural ? 0.28f : 0.03f, 1, 1); Add(G.Gold, rank == 4 ? 0.7f : rank == 3 ? 0.08f : 0, 1, 1 + rank / 4); Add(G.Dynamite, rank == 0 ? 0.04f : 0, 1, 2);
    }
    void Furnish(bool brought) { DeckAll(brought); if (Furnished) return; Furnished = true; foreach (var b in Buildings) Keepsakes(b, brought); }

    /// <summary>A little is put by in a tin when there is enough, and taken out again when there is not.</summary>
    void Tins(Town t)
    {
        foreach (var b in Buildings)
        {
            if (b.Town != t.Id || !Lived(b) || b.Kind == BKind.Hideout || b.Folk.Count == 0 || b.Ruined || b.Project >= 0) continue; long sum = 0; Person first = null; foreach (var id in b.Folk) if (P(id) is { Alive: true, IsPlayer: false } q && q.Adult(Day)) { sum += q.Money; first ??= q; } if (first == null) continue; var want = Math.Min(6000, sum / 6);
            if (b.Tin > want + 600) { var back = Math.Min(b.Tin - want, 1500); b.Tin -= back; first.Money += back; continue; }
            foreach (var id in b.Folk) if (P(id) is { Alive: true, IsPlayer: false } q && q.Adult(Day)) { if (q.Money < 250 && b.Tin > 0) { var c = Math.Min(400, b.Tin); b.Tin -= c; q.Money += c; } else if (q.Money > 1500 && b.Tin < want) { var c = Math.Min(Math.Min(q.Money / 12, 800), want - b.Tin); q.Money -= c; b.Tin += c; } }
        }
    }

    /// <summary>Somebody opens a drawer and finds it empty.</summary>
    void FindMissing()
    {
        foreach (var b in Buildings)
        {
            if (b.Missed <= 0 || Within(b.Id)) continue; Person q = null; foreach (var p in PeopleNear(b.Center.X, b.Center.Y, 16)) if (p.In == b.Id && p.Alive && !p.IsPlayer && p.Pose != Pose.Sleep && p.Adult(Day) && (p.Home == b.Id || p.Job == b.Id)) { q = p; break; } if (q == null || !R.Chance(0.5f)) continue;
            var lost = b.Missed; b.Missed = 0; var t = T(b.Town); var e = Happen(Ev.Theft, b.Biz != null && !Lived(b) ? $"{q.Full} opened {NameOf(b)} and found {Goods.Money(lost)} worth gone in the night." : $"{q.Full} came home to find the drawers turned out, and {Goods.Money(lost)} worth gone.", lost > 5000 ? 0.6f : 0.4f, q.X, q.Y, -1, q.Id, b.Id, b.Town); Say(q, R.Pick(new[] { "We've been robbed!", "Somebody has been in here.", "The drawers! Everything is gone!" }), 6); Gesture(q, Gest.Flinch, 0.6f); q.Fun = Math.Max(0, q.Fun - 0.3f); if (t != null) { t.Fear = Math.Min(1, t.Fear + 0.05f); t.LastCrimeDay = Day; if (!Cases.Contains(e.Id)) Cases.Add(e.Id); }
        }
    }
}
