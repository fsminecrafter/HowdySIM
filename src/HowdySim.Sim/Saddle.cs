using System.Numerics;

namespace HowdySim.Sim;

/// <summary>
/// How much iron a person can carry about: two small guns and one long one. A horse takes two of each, in the scabbards
/// and the saddlebags, and the rest hangs at home.
/// </summary>
public sealed partial class World
{
    public const int SmallMost = 2, LongMost = 1, Slings = 4;
    /// <summary>How many guns of the one or the other size the player has on them.</summary>
    public int Armed(bool small) { var n = 0; foreach (var g in Goods.Guns) if (Goods.IsSidearm(g) == small) n += Player.Inv[(int)g]; return n; }
    /// <summary>The player's own horse, if they sit on it or stand beside it.</summary>
    public Animal Nag { get { var p = Player; return p.Alive && An(p.Horse) is { Dead: false } h && (p.Riding == h.Id || p.In < 0 && p.Riding < 0 && p.Driving < 0 && Vector2.DistanceSquared(p.Pos, h.Pos) < 3.6f * 3.6f) ? h : null; } }
    /// <summary>What is in one of the four places on a horse: the first two are scabbards for long guns, the others hold small ones.</summary>
    public static G SlungOn(Animal h, int i) => h?.Slung == null || h.Slung[i] < 0 ? G.Count : (G)h.Slung[i];
    /// <summary>Which of the guns on them the player would hang there: the one in hand if it fits, and otherwise one that is not in the second holster.</summary>
    public G ToSling(int i)
    {
        var small = i >= 2; var p = Player; if (Goods.IsGun(p.Weapon) && Goods.IsSidearm(p.Weapon) == small && p.Inv[(int)p.Weapon] > 0) return p.Weapon;
        foreach (var g in Goods.Guns) if (Goods.IsSidearm(g) == small && p.Inv[(int)g] > (g == OffGun ? 1 : 0)) return g; return small && OffGun != G.Count ? OffGun : G.Count;
    }
    /// <summary>Hangs a gun on the horse, takes one down, or changes one for the other when both are full. Says why not, if not.</summary>
    public string Sling(int i)
    {
        if (Nag is not { } h) return "Your horse is not here."; var p = Player; var there = SlungOn(h, i); var mine = ToSling(i); var full = there != G.Count && Room(there) <= 0; if (there == G.Count && mine == G.Count) return i < 2 ? "You have no long gun on you to hang there." : "You have no small gun on you to put there.";
        h.Slung ??= [-1, -1, -1, -1]; var gone = there == G.Count || full; if (gone && mine == G.Count) return NoRoom(there); var inHand = gone && p.Weapon == mine && Me.Hand == 0 && p.Inv[(int)mine] == 1; if (inHand) TakeUp(p, G.Count);
        if (gone) { p.Inv[(int)mine]--; h.Slung[i] = (int)mine; } else h.Slung[i] = -1; if (there != G.Count) { p.Inv[(int)there]++; if (inHand || p.Weapon == G.Count) { TakeUp(p, there); p.Drawn = false; } } CheckHolsters(p); Emit(Fxk.Rattle, h.X, h.Y, 0.5f); return null;
    }
    static readonly G[] Fodder = [G.Hay, G.Corn, G.Vegetables, G.Wheat, G.Bread];
    /// <summary>What there is in the satchel that a horse would eat.</summary>
    public G Oats() { foreach (var g in Fodder) if (Player.Inv[(int)g] > 0) return g; return G.Count; }
    public string FeedNag()
    {
        if (Nag is not { } h) return "Your horse is not here."; var g = Oats(); if (g == G.Count) return "You have nothing on you a horse would eat."; if (h.Food > 0.95f) return $"{h.Name} has had enough."; if (!Use(Player.Inv, g, 1)) return null;
        h.Food = Math.Min(1, h.Food + (g is G.Hay or G.Corn ? 0.5f : 0.3f)); h.Health = Math.Min(100, h.Health + 4); Emit(Fxk.Bite, h.X, h.Y); Gesture(Player, Gest.Point, 0.8f); return null;
    }
    /// <summary>A horse that dies, or is gone for good, leaves what hung on it lying where it was.</summary>
    void Unsling(Animal h)
    {
        if (h.Slung == null) return; for (var i = 0; i < h.Slung.Length; i++) if (h.Slung[i] >= 0) Drops.Add(new Drop { Id = Drops.Count, X = h.X + R.F(-1.1f, 1.1f), Y = h.Y + R.F(-1.1f, 1.1f), Good = (G)h.Slung[i], N = 1 }); h.Slung = null;
    }
    /// <summary>Is there one of these anywhere the player keeps things? What was done to a gun is only forgotten when the gun is gone.</summary>
    bool StillOwned(int g) { if (Player.Inv[g] > 0) return true; foreach (var a in Animals) if (a is { Slung: { } s } && Array.IndexOf(s, g) >= 0) return true; foreach (var b in Buildings) if (b.Stock[g] > 0 && b.Biz == null && MyPlace(b)) return true; return false; }
    /// <summary>For books kept before there was a limit: what is too much goes on the horse, and after that to the house.</summary>
    void TidyArms()
    {
        var p = Player; if (p == null) return; var home = B(p.Home) is { Done: true, Ruined: false } b ? b : Buildings.Find(q => q.Owner == You && q.Done && !q.Ruined); foreach (var small in new[] { true, false }) while (Armed(small) > (small ? SmallMost : LongMost))
        {
            G g = G.Count; foreach (var q in Goods.Guns) if (Goods.IsSidearm(q) == small && p.Inv[(int)q] > (q == p.Weapon || (int)q == Me.Off ? 1 : 0) && (g == G.Count || Goods.Of(q).Price < Goods.Of(g).Price)) g = q; if (g == G.Count) return;
            var h = An(p.Horse) is { Dead: false } nag ? nag : null; var at = -1; if (h != null) { h.Slung ??= [-1, -1, -1, -1]; for (var i = small ? 2 : 0; i < (small ? 4 : 2); i++) if (h.Slung[i] < 0) { at = i; break; } } if (at >= 0) { p.Inv[(int)g]--; h.Slung[at] = (int)g; } else if (home != null) Move(p.Inv, home.Stock, g, 1); else return;
        }
    }
}
