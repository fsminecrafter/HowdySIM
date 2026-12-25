using System.Text.Json.Serialization;
using System.Numerics;

namespace HowdySim.Sim;

/// <summary>What one player holds out to another, and what they would like for it. Money in cents.</summary>
public struct Bargain { public int No, From, To; public long Give, Want; public List<(G g, int n)> Gives, Wants; }

/// <summary>
/// Money and goods from one player to another. One of them makes an offer, the other takes it or does not. Nothing changes hands
/// before that, and then everything does at once. What is offered is not put aside: whoever has spent it in the meantime has no deal.
/// </summary>
public sealed partial class World
{
    readonly List<(Bargain b, long till)> _bargains = new(); int _bargainNo; const long OfferLasts = 180_000; public const float ArmsReach = 8;

    bool Beside(Person a, Person b) => a is { Alive: true, Out: false } && b is { Alive: true, Out: false } && a.JailUntil <= Time && b.JailUntil <= Time && a.In == b.In && Vector2.DistanceSquared(a.Pos, b.Pos) <= ArmsReach * ArmsReach && MeOf(a).Stay == null && MeOf(b).Stay == null;
    static bool Has(Person p, long money, List<(G g, int n)> goods) => p.Money >= money && goods.All(q => p.Inv[(int)q.g] >= q.n);
    /// <summary>The same goods named twice count together, and nothing that is no goods gets in.</summary>
    static List<(G g, int n)> Sorted(List<(G g, int n)> l) { var o = new List<(G g, int n)>(); if (l == null) return o; foreach (var (g, n) in l) { if ((uint)g >= Goods.N || n <= 0 || n > 99999) return null; var i = o.FindIndex(q => q.g == g); if (i < 0) o.Add((g, n)); else if (o[i].n + n > 99999) return null; else o[i] = (g, o[i].n + n); } return o; }
    public static string Heap(long money, List<(G g, int n)> goods) { var l = new List<string>(); if (money > 0) l.Add(Goods.Money(money)); foreach (var (g, n) in goods ?? []) l.Add($"{n} {Goods.Name(g).ToLowerInvariant()}"); return l.Count switch { 0 => "nothing", 1 => l[0], _ => string.Join(", ", l.Take(l.Count - 1)) + " and " + l[^1] }; }

    /// <summary>Holds something out to another player. An offer made to the same person before that is gone.</summary>
    public string Propose(Person to, long give, List<(G g, int n)> gives, long want, List<(G g, int n)> wants)
    {
        var me = Player; if (to is not { IsPlayer: true } || to == me) return "They would not know what to do with it."; if (!Beside(me, to)) return "They are too far away."; if (give < 0 || want < 0 || Sorted(gives) is not { } a || Sorted(wants) is not { } b || a.Count > 24 || b.Count > 24) return "Nobody could make sense of that."; if (give == 0 && a.Count == 0 && want == 0 && b.Count == 0) return "You hold out an empty hand."; if (!Has(me, give, a)) return "You have not got that much.";
        Tidings(); _bargains.RemoveAll(q => q.b.From == me.Id && q.b.To == to.Id); _bargains.Add((new Bargain { No = ++_bargainNo, From = me.Id, To = to.Id, Give = give, Want = want, Gives = a, Wants = b }, Environment.TickCount64 + OfferLasts));
        var asked = want == 0 && b.Count == 0; Tell(to, asked ? $"{me.First} holds out {Heap(give, a)} to you." : give == 0 && a.Count == 0 ? $"{me.First} asks you for {Heap(want, b)}." : $"{me.First} offers you {Heap(give, a)} for {Heap(want, b)}."); return null;
    }

    /// <summary>Takes an offer. Everything changes hands in one go, or nothing does and the reason is said.</summary>
    public string Accept(int no)
    {
        Tidings(); var i = _bargains.FindIndex(q => q.b.No == no && q.b.To == You); if (i < 0) return "That offer does not stand any more."; var b = _bargains[i].b; var me = Player; if (P(b.From) is not { IsPlayer: true } they || !Beside(me, they)) return "They are too far away.";
        if (!Has(they, b.Give, b.Gives)) { _bargains.RemoveAt(i); return $"{they.First} has not got that any more."; } if (!Has(me, b.Want, b.Wants)) return "You have not got that much.";
        // both let go first, so that a gun for a gun is no trouble, and both get it back if one of them has no room
        void Pass(Person p, List<(G g, int n)> l, int way) { foreach (var (g, n) in l) p.Inv[(int)g] += n * way; } string Room(Person p, List<(G g, int n)> l) { using var _ = As(p); string why = null; foreach (var (g, n) in l) { if (why == null && this.Room(g) < n) why = p == me ? NoRoom(g) : $"{p.First} has no room for it."; p.Inv[(int)g] += n; } Pass(p, l, -1); return why; }
        Pass(they, b.Gives, -1); Pass(me, b.Wants, -1); var cramped = Room(me, b.Gives) ?? Room(they, b.Wants); if (cramped != null) { Pass(they, b.Gives, 1); Pass(me, b.Wants, 1); return cramped; }
        Pass(me, b.Gives, 1); Pass(they, b.Wants, 1); they.Money += b.Want - b.Give; me.Money += b.Give - b.Want; _bargains.RemoveAt(i); foreach (var p in (Person[])[me, they]) { if (p.Weapon != G.Count && p.Inv[(int)p.Weapon] <= 0) { p.Weapon = G.Count; p.Drawn = false; } using var _ = As(p); Tidy(); } _hats = null;
        Emit(Fxk.Coin, me.X, me.Y); Tell(they, $"{me.First} shakes on it."); return null;
    }
    /// <summary>Turns an offer down, or takes back one's own.</summary>
    public void Decline(int no) { var i = _bargains.FindIndex(q => q.b.No == no && (q.b.To == You || q.b.From == You)); if (i < 0) return; var b = _bargains[i].b; _bargains.RemoveAt(i); if (b.To == You) Tell(P(b.From), $"{Player.First} shakes their head."); }
    /// <summary>The offers that stand between the player and others.</summary>
    public List<Bargain> Bargains() { Tidings(); var l = new List<Bargain>(); foreach (var (b, _) in _bargains) if (b.To == You || b.From == You) l.Add(b); return l; }

    void Tidings() { if (_bargains.Count > 0) { var now = Environment.TickCount64; _bargains.RemoveAll(q => now > q.till); } }
    void Tell(Person p, string s) { if (p is not { IsPlayer: true, Out: false }) return; using var _ = As(p); Toast(s); }
}

public sealed partial class Hands
{
    // ------------------------------------------------------------------ from one player to another. The host looks at everything itself, for both of them

    public Ask<string> Propose([Near(World.ArmsReach + 2)] Person to, [Of(0, 1L << 50)] long give, [Any] List<(G g, int n)> gives, [Of(0, 1L << 50)] long want, [Any] List<(G g, int n)> wants) => Go(() => W.Propose(to, give, gives, want, wants), [to, give, gives, want, wants]);
    public Ask<string> Accept([Any] int no) => Go(() => W.Accept(no), [no]);
    [Always] public Ask<bool> Decline([Any] int no) => Do(() => W.Decline(no), [no]);
    [Always] public Ask<List<Bargain>> Bargains() => Go(W.Bargains);
}
