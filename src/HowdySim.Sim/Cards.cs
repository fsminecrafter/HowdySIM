namespace HowdySim.Sim;

/// <summary>One playing card. Rank goes from 2 to 14, the ace; suits are clubs, diamonds, hearts and spades.</summary>
public readonly record struct Card(byte Rank, byte Suit)
{
    public const string Suits = "cdhs"; public bool Red => Suit is 1 or 2;
    public string Face => Rank switch { 14 => "A", 13 => "K", 12 => "Q", 11 => "J", _ => Rank.ToString() };
    public static string Many(int r) => r switch { 14 => "aces", 13 => "kings", 12 => "queens", 11 => "jacks", 10 => "tens", 9 => "nines", 8 => "eights", 7 => "sevens", 6 => "sixes", 5 => "fives", 4 => "fours", 3 => "threes", _ => "twos" };
    public static string One(int r) => r == 6 ? "six" : Many(r)[..^1];
    public override string ToString() => Face + Suits[Suit];
    public static Card[] Pack() { var p = new Card[52]; for (var i = 0; i < 52; i++) p[i] = new((byte)(2 + i % 13), (byte)(i / 13)); return p; }
}

/// <summary>What five cards are worth. A higher number wins, and equal numbers share the pot.</summary>
public static class Poker
{
    /// <summary>The kind of hand in the top digit (0 nothing, 1 a pair, 2 two pairs, 3 three alike, 4 a straight, 5 a flush, 6 a full house, 7 four alike, 8 a straight flush), then the ranks that decide between two of the same kind.</summary>
    public static int Score(ReadOnlySpan<Card> h)
    {
        Span<byte> n = stackalloc byte[15]; var flush = true; foreach (var c in h) { n[c.Rank]++; flush &= c.Suit == h[0].Suit; }
        Span<int> by = stackalloc int[5]; var k = 0; for (var many = 4; many > 0; many--) for (var r = 14; r > 1; r--) if (n[r] == many) by[k++] = r;
        var run = k == 5 && (by[0] - by[4] == 4 || by[0] == 14 && by[1] == 5) ? by[0] == 14 && by[1] == 5 ? 5 : by[0] : 0; // the ace may stand below the two
        var kind = run > 0 && flush ? 8 : n[by[0]] == 4 ? 7 : n[by[0]] == 3 && k == 2 ? 6 : flush ? 5 : run > 0 ? 4 : n[by[0]] == 3 ? 3 : n[by[0]] == 2 && k == 3 ? 2 : n[by[0]] == 2 ? 1 : 0;
        var s = kind; if (run > 0) return s * 759375 + run * 50625; for (var i = 0; i < 5; i++) s = s * 15 + (i < k ? by[i] : 0); return s;
    }
    public static int Kind(int score) => score / 759375;
    /// <summary>The hand in words, as one would lay it down.</summary>
    public static string Name(int score)
    {
        int D(int i) => score / (int)Math.Pow(15, 4 - i) % 15; var a = D(0); var b = D(1); return Kind(score) switch { 8 => a == 14 ? "a royal flush" : $"a straight flush to the {Card.One(a)}", 7 => $"four {Card.Many(a)}", 6 => $"a full house, {Card.Many(a)} over {Card.Many(b)}", 5 => $"a flush, {Card.One(a)} high", 4 => $"a straight to the {Card.One(a)}", 3 => $"three {Card.Many(a)}", 2 => $"two pairs, {Card.Many(a)} and {Card.Many(b)}", 1 => $"a pair of {Card.Many(a)}", _ => $"{Card.One(a)} high" };
    }

    // ------------------------------------------------------------------ what a hand is worth before one knows the others

    static int[] _dealt, _drawn; static readonly Lock _gate = new();
    /// <summary>The share of all hands that this one beats, either as they are dealt or once everybody has drawn.</summary>
    public static float Beats(int score, bool drawn)
    {
        lock (_gate) if (_dealt == null) { var r = new Rng(77); int[] Many(bool draw) { var l = new int[12000]; var p = Card.Pack(); for (var i = 0; i < l.Length; i++) { for (var k = 0; k < 10; k++) { var j = k + r.I(52 - k); (p[k], p[j]) = (p[j], p[k]); } var h = p[..5]; if (draw) { var at = 5; var m = Keep(h); for (var k = 0; k < 5; k++) if ((m >> k & 1) == 0) h[k] = p[at++]; } l[i] = Score(h); } Array.Sort(l); return l; } _dealt = Many(false); _drawn = Many(true); }
        var t = drawn ? _drawn : _dealt; int lo = 0, hi = t.Length; while (lo < hi) { var m = (lo + hi) / 2; if (t[m] < score) lo = m + 1; else hi = m; } var from = lo; hi = t.Length; while (lo < hi) { var m = (lo + hi) / 2; if (t[m] <= score) lo = m + 1; else hi = m; } return (from + lo) / 2f / t.Length;
    }

    /// <summary>Which cards a sensible player keeps, a bit for each. At least one always stays.</summary>
    public static int Keep(ReadOnlySpan<Card> h)
    {
        var s = Score(h); var kind = Kind(s); if (kind >= 4 && kind != 7) return 31; Span<byte> n = stackalloc byte[15]; foreach (var c in h) n[c.Rank]++; var m = 0; for (var i = 0; i < 5; i++) if (n[h[i].Rank] > 1) m |= 1 << i; if (kind >= 2) return m;
        for (var suit = 0; suit < 4; suit++) { var f = 0; for (var i = 0; i < 5; i++) if (h[i].Suit == suit) f |= 1 << i; if (System.Numerics.BitOperations.PopCount((uint)f) == 4) return kind == 1 && n[14] + n[13] + n[12] > 1 ? m : f; }
        if (kind == 1) return m; for (var lo = 10; lo > 1; lo--) { var f = 0; var got = 0; for (var i = 0; i < 5; i++) if (h[i].Rank >= lo && h[i].Rank < lo + 4 && (got >> h[i].Rank & 1) == 0) { got |= 1 << h[i].Rank; f |= 1 << i; } if (System.Numerics.BitOperations.PopCount((uint)f) == 4) return f; }
        var top = 0; for (var i = 1; i < 5; i++) if (h[i].Rank > h[top].Rank) top = i; m = 1 << top; if (h[top].Rank > 11) for (var i = 0; i < 5; i++) if (i != top && h[i].Rank > 11) { m |= 1 << i; break; } return m;
    }
}

/// <summary>Somebody at the table: what they can lose, what they hold, and what sort of player they are.</summary>
public sealed class Chair
{
    public int Who; public long Stack, In, Bet, Won; public Card[] Hand = new Card[5]; public bool Out, Drew, Human; public int Threw, Raises; public string Last = "";
    /// <summary>From 0 to 1: daring, honesty, a short fuse, and how well they watch the others' hands.</summary>
    public float Nerve = 0.5f, Honest = 0.7f, Temper = 0.4f, Eye = 0.4f; public bool Crooked; public long Left => Stack - In; public int Score => Poker.Score(Hand);
}
public enum Wager : byte { Fold, Check, Call, Raise }

/// <summary>
/// One hand of five-card draw with fixed stakes: everybody puts in the ante, bets, changes cards, bets again and shows.
/// No money moves before the end. Then each chair knows what it has won or lost, and all of it together comes to nothing.
/// </summary>
public sealed partial class Deal
{
    public enum Phase : byte { First, Draw, Second, Done }
    public readonly List<Chair> Chairs; public readonly long Ante; public readonly int Dealer; public Phase At { get; private set; } public int Turn { get; private set; } public long Pot => Chairs.Sum(c => c.In); public long High { get; private set; } int _raises, _acted, _next; readonly Card[] _pack; readonly Rng _r;
    public string Ending = ""; public readonly List<int> Winners = new(); public bool Shown; public const int MostRaises = 3, MostNew = 4;

    public Deal(List<Chair> chairs, long ante, int dealer, Rng r)
    {
        Chairs = chairs; Ante = ante; Dealer = dealer % chairs.Count; _r = r; _pack = Card.Pack(); for (var i = 51; i > 0; i--) { var j = r.I(i + 1); (_pack[i], _pack[j]) = (_pack[j], _pack[i]); }
        foreach (var c in chairs) { c.In = Math.Min(ante, c.Stack); c.Bet = 0; c.Won = 0; c.Out = c.Stack <= 0; c.Drew = false; c.Threw = c.Raises = 0; c.Crooked = false; c.Last = ""; } for (var k = 0; k < 5; k++) foreach (var c in chairs) c.Hand[k] = _pack[_next++]; Turn = Dealer; Open(Phase.First);
    }

    public Chair Now => At == Phase.Done ? null : Chairs[Turn]; public long Step => Ante * (At == Phase.Second ? 4 : 2); int In => Chairs.Count(c => !c.Out);
    public long ToCall(Chair c) => Math.Min(c.Left, High - c.Bet); public bool CanRaise(Chair c) => _raises < MostRaises && c.Left > High - c.Bet && Chairs.Any(o => o != c && !o.Out && o.Left > 0);

    void Open(Phase p) { At = p; High = 0; _raises = _acted = 0; foreach (var c in Chairs) c.Bet = 0; Turn = Dealer; if (p != Phase.Draw && Chairs.Count(c => !c.Out && c.Left > 0) < 2) { After(); return; } Pass(true); }
    void After() { if (In < 2 || At == Phase.Second) { Finish(); return; } Open(At == Phase.First ? Phase.Draw : Phase.Second); }
    /// <summary>On to the next who still has something to say.</summary>
    void Pass(bool first = false)
    {
        if (In < 2) { Finish(); return; } for (var k = 0; k < Chairs.Count; k++)
        {
            Turn = (Turn + 1) % Chairs.Count; var c = Chairs[Turn]; if (c.Out) continue; if (At == Phase.Draw) { if (!c.Drew) return; continue; } if (c.Left > 0 && (c.Bet < High || _acted < Chairs.Count(o => !o.Out && o.Left > 0) || first)) return;
        }
        After();
    }

    /// <summary>Whoever's turn it is says what they do. What is not possible becomes the nearest thing that is.</summary>
    public void Say(Wager b)
    {
        var c = Now; if (c == null || At == Phase.Draw) return; var call = ToCall(c); if (b == Wager.Raise && !CanRaise(c)) b = Wager.Call; if (b is Wager.Call or Wager.Check) b = call > 0 ? b == Wager.Check ? Wager.Fold : Wager.Call : Wager.Check; _acted++;
        switch (b)
        {
            case Wager.Fold: c.Out = true; c.Last = "folds"; _acted--; break; case Wager.Check: c.Last = "checks"; break; case Wager.Call: Put(c, call); c.Last = c.Left == 0 ? "is all in" : "calls"; break;
            case Wager.Raise: { var was = High; Put(c, Math.Min(c.Left, High - c.Bet + Step)); c.Raises++; _raises++; if (c.Bet > High) { High = c.Bet; _acted = c.Left > 0 ? 1 : 0; } c.Last = c.Left == 0 ? "is all in" : was == 0 ? $"bets {Goods.Money(High)}" : $"raises to {Goods.Money(High)}"; break; }
        }
        Pass();
    }
    static void Put(Chair c, long n) { c.In += n; c.Bet += n; }

    /// <summary>Changes the cards that are not kept, a bit for each kept one. Four at the most.</summary>
    public void Change(int keep)
    {
        var c = Now; if (c == null || At != Phase.Draw) return; var n = 0; for (var i = 0; i < 5; i++) if ((keep >> i & 1) == 0 && n < MostNew && _next < 52) { c.Hand[i] = _pack[_next++]; n++; } c.Drew = true; c.Threw = n; c.Last = n == 0 ? "stands pat" : n == 1 ? "takes one card" : $"takes {n switch { 2 => "two", 3 => "three", _ => "four" }} cards"; Pass();
    }
    /// <summary>Gets up in the middle of a hand. What is in the pot stays there.</summary>
    public void Leave(Chair c) { if (At == Phase.Done || c.Out) return; var mine = Now == c; c.Out = true; c.Last = "leaves"; if (In < 2) Finish(); else if (mine) Pass(); }

    void Finish()
    {
        At = Phase.Done; var left = Chairs.Where(c => !c.Out).ToList(); Shown = left.Count > 1; foreach (var c in Chairs) c.Won = -c.In; if (left.Count == 0) { foreach (var c in Chairs) c.Won = 0; return; }
        // whoever could not pay in full can win no more from each of the others than they put in themselves
        var put = Chairs.Select(c => c.In).ToArray(); while (put.Any(p => p > 0))
        {
            var able = Enumerable.Range(0, Chairs.Count).Where(i => put[i] > 0 && !Chairs[i].Out).ToList(); if (able.Count == 0) { // only what folded players put in beyond the others is left: it goes to the last winners
                var rest = put.Sum(); Share(rest, Winners.Count > 0 ? Winners.ToList() : [Chairs.IndexOf(left[0])]); break; }
            var level = able.Min(i => put[i]); long pot = 0; for (var i = 0; i < put.Length; i++) { var x = Math.Min(level, put[i]); put[i] -= x; pot += x; } var best = able.Max(i => left.Count > 1 ? Chairs[i].Score : 0); var win = able.Where(i => left.Count == 1 || Chairs[i].Score == best).ToList(); if (Winners.Count == 0) Winners.AddRange(win); Share(pot, win);
        }
        var w = Chairs[Winners[0]]; Ending = !Shown ? "everybody else folded" : Winners.Count > 1 ? $"shared, with {Poker.Name(w.Score)}" : Poker.Name(w.Score);
    }
    /// <summary>Odd cents go to the first after the dealer.</summary>
    void Share(long pot, List<int> to) { to.Sort((a, b) => ((a - Dealer - 1 + Chairs.Count) % Chairs.Count).CompareTo((b - Dealer - 1 + Chairs.Count) % Chairs.Count)); for (var i = 0; i < to.Count; i++) Chairs[to[i]].Won += pot / to.Count + (i < pot % to.Count ? 1 : 0); }

    // ------------------------------------------------------------------ how people play

    /// <summary>What this person would do now. They see only their own cards, the bets, and how many cards each of the others took.</summary>
    public Wager Think(Chair c)
    {
        var second = At == Phase.Second; var beat = Poker.Beats(c.Score, second); var others = Chairs.Where(o => o != c && !o.Out).ToList(); var p = MathF.Pow(beat, others.Count * 0.85f); foreach (var o in others) { p -= 0.055f * o.Raises; if (second && o.Threw == 0 && !c.Crooked) p -= 0.10f; else if (second && o.Threw >= 3) p += 0.03f; }
        if (!second && Poker.Kind(c.Score) == 0 && System.Numerics.BitOperations.PopCount((uint)Poker.Keep(c.Hand)) == 4) p = MathF.Max(p, 0.30f); // four to a flush or a straight is worth a look
        var dare = (c.Nerve - 0.5f) * 0.30f + (c.Temper - 0.5f) * 0.08f; var call = ToCall(c); var odds = call == 0 ? 0 : call / (float)(Pot + call); var bluff = (0.02f + 0.13f * c.Nerve) * (1.25f - c.Honest) * (second && c.Threw <= 1 ? 1.7f : 1); p += _r.F(-0.05f, 0.05f);
        if (CanRaise(c) && (p > 0.66f - dare || p < 0.35f && _r.Chance(bluff)) && (call == 0 || p > 0.74f - dare || _r.Chance(0.25f + 0.4f * c.Nerve))) return Wager.Raise; if (call == 0) return Wager.Check; return p + dare * 0.8f + 0.06f > odds ? Wager.Call : Wager.Fold;
    }
    public int ThinkKeep(Chair c) { var k = Poker.Keep(c.Hand); return Poker.Kind(c.Score) == 0 && c.Raises > 0 && _r.Chance(0.35f * c.Nerve) ? 31 : k; } // whoever has bet on nothing may stand pat to make it look like something

    // ------------------------------------------------------------------ crooked play

    /// <summary>Dealing from the bottom: the best of a few hands goes to the dealer. Only before anybody has spoken.</summary>
    public void Stack(Chair c, int tries) { if (At != Phase.First || c.Drew) return; for (var t = 0; t < tries; t++) { var h = new Card[5]; for (var k = 0; k < 5; k++) { var j = _next + _r.I(52 - _next - k); h[k] = _pack[j]; (_pack[j], _pack[52 - 1 - k]) = (_pack[52 - 1 - k], _pack[j]); } if (Poker.Score(h) > c.Score) { for (var k = 0; k < 5; k++) { (c.Hand[k], _pack[52 - 1 - k]) = (h[k], c.Hand[k]); } } } c.Crooked = true; }
    /// <summary>A card out of the sleeve. It comes from another pack, so its twin may lie on the table as well.</summary>
    public void Sleeve(Chair c, int at, Card card) { if (At == Phase.Done || c.Out) return; c.Hand[at] = card; c.Crooked = true; }
    /// <summary>The same card twice among those that were shown: somebody has cheated, and everybody can see it.</summary>
    public (Chair a, Chair b)? Twins() { if (!Shown) return null; var l = Chairs.Where(c => !c.Out).ToList(); for (var i = 0; i < l.Count; i++) for (var j = i; j < l.Count; j++) for (var x = 0; x < 5; x++) for (var y = 0; y < 5; y++) if ((i != j || x < y) && l[i].Hand[x] == l[j].Hand[y]) return (l[i], l[j]); return null; }
    /// <summary>How likely it is that this pair of eyes sees a trick by that pair of hands.</summary>
    public static float Notice(Chair eye, Chair hand, float deft) => Math.Clamp(0.05f + 0.30f * eye.Eye - 0.22f * deft + 0.05f * hand.Raises, 0.01f, 0.5f);
}
