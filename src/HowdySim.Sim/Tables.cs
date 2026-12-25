using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>Four chairs round a table in a saloon, and the game of poker that is on. It is not saved: no money moves before a hand is over, and after loading they simply deal again.</summary>
public sealed class PokerTable
{
    public int Id, B, Item, Level, Dealer, Hands; public long Ante; public float X, Y; public double Next, Asked, Since; public bool Nagged; public string Word = "";
    /// <summary>The chairs in the order one looks round the table: which of the building's seats each one is, and who has it.</summary>
    public int[] Spots, At; public Deal Deal, Last; public readonly Dictionary<int, long> Up = new(); public readonly Dictionary<int, int> Played = new();
}

/// <summary>Another player's chair as it looks from across the table.</summary>
public sealed class PokerSeen { public int Who, Threw; public string Name, Last; public long Left, In, Up; public bool Out, Now, Deals, You, Won, Drunk; public byte[] Hand; /* rank and suit in turn; nothing while the cards are face down */ }
/// <summary>All that one player may know about the game they sit in.</summary>
public sealed class PokerView
{
    public int Table; public long Ante, Pot, ToCall, Step, Left; public byte Phase; public bool Turn, MayRaise, Deals, Between; public string Word = "", Hint = "", Hand = ""; public int Sleeve, Hurry = -1, Hands; public List<PokerSeen> Chairs = new();
}

public sealed partial class Seat
{
    [JsonIgnore] public PokerTable Game; [JsonIgnore] public PokerView Poker; [JsonIgnore] internal string Tell = ""; [JsonIgnore] internal bool Bottom;
}

/// <summary>Poker in the saloons. The townspeople play for the money in their pockets, whether anybody is looking or not.</summary>
public sealed partial class World
{
    [JsonIgnore] public List<PokerTable> Games = new(); int _nextGame; bool _shuffled; static readonly long[] Antes = [2, 5, 10, 25, 50, 100]; const int BuyIn = 30, Deepest = 60;
    /// <summary>What the player sees of the game they sit in, or null.</summary>
    [JsonIgnore] public PokerView AtTable => _s.Poker;

    // ------------------------------------------------------------------ who plays

    /// <summary>How much somebody likes cards, from 0 to 1. The devout stay away, the thirsty and the greedy do not.</summary>
    static float Cardy(Person p) => p.Pious > 0.82f ? 0 : Math.Clamp(p.Thirst * 0.32f + p.Greed * 0.30f + (1 - p.Pious) * 0.26f + (p.Id * 7919L % 100) / 100f * 0.24f, 0, 1);
    bool Idling(Person p, Building b) => p.Alive && !p.IsPlayer && p.In == b.Id && p.Level == 0 && p.Adult(Day) && p.Job != b.Id && p.Plan.Count > 0 && p.Plan[0].K is Step.Wait or Step.Drink && p.Plan[0].Text is null or "cards" && p.Pose is Pose.Sit or Pose.Drink or Pose.Stand && p.JailUntil < Time && p.FoeUntil < Time && p.Surrender <= 0 && !Engaged(p.Id) && p.Quarry < 0 && !IsLaw(p);
    bool Plays(int id) { foreach (var g in Games) if (Array.IndexOf(g.At, id) >= 0) return true; return false; }
    List<Person> Willing(Building b, long ante, float least) { var c = b.Center; var l = new List<Person>(); foreach (var q in PeopleNear(c.X, c.Y, 16)) if (Idling(q, b) && q.Money >= ante * BuyIn && Cardy(q) > least && !Plays(q.Id)) l.Add(q); l.Sort((x, y) => Cardy(y) != Cardy(x) ? Cardy(y).CompareTo(Cardy(x)) : x.Id.CompareTo(y.Id)); return l; }
    /// <summary>What they can afford between them. A fine house does not deal for pennies.</summary>
    long AnteFor(Building b, List<Person> l) { if (l.Count == 0) return Antes[0]; var m = l.Select(p => p.Money).OrderBy(x => x).ElementAt(l.Count / 2) / Deepest; var a = Antes[0]; foreach (var x in Antes) if (x <= m) a = x; return Math.Max(a, b.Tier == Tier.Fine ? 10 : 2); }

    /// <summary>A table with nobody at it, or only with people who mean to play.</summary>
    PokerTable FreeTable(Building b, int item = -1)
    {
        var pl = PlanOf(b); for (var i = 0; i < pl.Items.Count; i++)
        {
            var t = pl.Items[i]; if (t.Kind != Furn.Table || t.Level != 0 || item >= 0 && i != item || InBits(b, i) || Games.Exists(g => g.B == b.Id && g.Item == i)) continue; var spots = new List<(int n, float dir)>(); var n = -1;
            foreach (var s in pl.Spots) { if (s.Kind != Spot.Seat) continue; n++; if (s.Level == 0 && Vector2.Distance(new(s.U, s.V), new(t.U, t.V)) < 1.25f) spots.Add((n, MathF.Atan2(s.V - t.V, s.U - t.U))); } if (spots.Count < 3) continue;
            var at = b.ToWorld(t.U, t.V); var busy = false; foreach (var q in PeopleNear(at.X, at.Y, 1.5f)) if (q.In == b.Id && q.Level == 0 && q.Alive && q.Pose == Pose.Sit && (q.IsPlayer ? item < 0 : !Idling(q, b) || Cardy(q) < 0.3f)) busy = true; if (busy) continue;
            return new PokerTable { Id = ++_nextGame, B = b.Id, Item = i, X = at.X, Y = at.Y, Since = Time, Next = Time + 1, Spots = spots.OrderBy(s => s.dir).Select(s => s.n).ToArray(), At = Enumerable.Repeat(-1, spots.Count).ToArray() };
        }
        return null;
    }
    SpotItem ChairOf(Building b, int seat) { var n = 0; foreach (var s in PlanOf(b).Spots) if (s.Kind == Spot.Seat && n++ == seat) return s; return null; }
    void Beckon(PokerTable g, Person p) { var k = Array.IndexOf(g.At, -1); if (k < 0) return; g.At[k] = p.Id; Do(p, $"playing poker at {NameOf(B(g.B))}", In(g.B, Spot.Seat, g.Spots[k]), Wait(R.F(60, 220), Pose.Sit, "cards")); }

    bool Coming(PokerTable g, int id) => P(id) is { Alive: true, IsPlayer: false } p && p.Plan.Count > 1 && p.Plan[0].K == Step.GoIn && p.Plan[0].A == g.B && p.Plan[1].Text == "cards" && p.Plan[0].T < 12;
    bool Seated(PokerTable g, int id)
    {
        if (P(id) is not { Alive: true } p || p.In != g.B || p.Level != g.Level || p.JailUntil > Time) return false; if (p.IsPlayer) return SeatOf(id) is { Left: false } s && s.Game == g && Vector2.DistanceSquared(p.Pos, new(g.X, g.Y)) < 5; return p.Plan.Count > 0 && p.Plan[0] is { K: Step.Wait, Text: "cards" };
    }

    // ------------------------------------------------------------------ the clock

    void TickTables()
    {
        if (!_shuffled) { _shuffled = true; Task.Run(() => Poker.Beats(0, true)); }
        if (Due(20) && Hour is >= 14 or < 2) foreach (var b in Buildings) if (b.Kind == BKind.Saloon && b.Done && !b.Ruined && b.Biz is { Closed: false }) Muster(b);
        for (var i = Games.Count - 1; i >= 0; i--) if (i < Games.Count && Time >= Games[i].Next) Onward(Games[i]);
        foreach (var s in _seats) if (s.Game is { } g) { if (!Games.Contains(g) || !Seated(g, s.Body)) { using (As(s)) LeaveTable(); } else s.Poker = Look(g, s); }
    }

    void Muster(Building b)
    {
        if (Shut(b)) return; var on = Games.FindAll(g => g.B == b.Id); var idle = Willing(b, 2, 0.42f); if (Meetings.Count > 0) idle.RemoveAll(q => Bespoken(q) != null); if (idle.Count == 0) return;
        foreach (var g in on) if (Array.IndexOf(g.At, -1) >= 0 && idle.Find(q => q.Money >= g.Ante * BuyIn && q.Money < g.Ante * 3000 && !Shuns(q, g)) is { } more && R.Chance(0.5f)) { Beckon(g, more); idle.Remove(more); }
        if (idle.Count < 3 || on.Exists(g => Array.IndexOf(g.At, -1) >= 0) || !R.Chance(0.4f)) return; var ante = AnteFor(b, idle); idle.RemoveAll(q => q.Money < ante * BuyIn); if (idle.Count < 3 || FreeTable(b) is not { } t) return; t.Ante = ante; Games.Add(t); foreach (var q in idle.Take(t.At.Length)) Beckon(t, q);
    }

    void Onward(PokerTable g)
    {
        var b = B(g.B); if (b is not { Ruined: false, Razed: false } || b.Biz is not { Closed: false } || Shut(b) || InBits(b, g.Item)) { Break(g, null); return; } if (g.Deal == null) { Shuffle(g, b); return; }
        var d = g.Deal; foreach (var c in d.Chairs) if (!c.Out && !Seated(g, c.Who)) d.Leave(c); var seen = Within(g.B);
        while (true)
        {
            var c = d.Now; if (c == null) { PayOut(g, b); return; }
            if (c.Human)
            {
                if (g.Asked == 0) g.Asked = Time; var wait = Time - g.Asked; if (wait < 80) { if (wait > 40 && !g.Nagged) { g.Nagged = true; if (Neighbour(g) is { } q) Say(q, R.Pick(new[] { "Are we playing or praying?", "Any day now, friend.", "It's your say." }), 4); } g.Next = Time + 0.2; return; }
                if (d.At == Deal.Phase.Draw) d.Change(31); else d.Say(Wager.Check); g.Asked = 0; g.Nagged = false; continue; // whoever thinks for ever has checked or folded
            }
            var p = P(c.Who); if (d.At == Deal.Phase.Draw) d.Change(d.ThinkKeep(c)); else { var bid = d.Think(c); d.Say(bid); if (seen && R.Chance(0.3f)) Say(p, Patter(bid, c, R), 2.6f); if (seen && bid is Wager.Call or Wager.Raise) Gesture(p, Gest.Point, 0.6f); } if (!seen) continue; g.Word = $"{p.First} {c.Last}."; g.Next = Time + R.F(1.1f, 2.4f); return;
        }
    }
    static string Patter(Wager b, Chair c, Rng r) => b switch { Wager.Fold => r.Pick(new[] { "Not for me.", "I'm out.", "Too rich for my blood.", "You can have it." }), Wager.Raise => r.Pick(new[] { "Let's make it interesting.", "And up.", "I'll raise.", c.Temper > 0.6f ? "Put up or go home!" : "A little more, I think." }), Wager.Call => r.Pick(new[] { "I'll see that.", "I'm in.", "Call.", "Show me." }), _ => r.Pick(new[] { "Check.", "Your say.", "I'll wait." }) };
    Person Neighbour(PokerTable g) { foreach (var id in g.At) if (Other(id) && Seated(g, id)) return P(id); return null; }

    /// <summary>Between two hands: who gets up, who has sat down, and who deals.</summary>
    void Shuffle(PokerTable g, Building b)
    {
        g.Next = Time + 1; for (var i = 0; i < g.At.Length; i++)
        {
            var id = g.At[i]; if (id < 0) continue; if (!Seated(g, id)) { if (!Coming(g, id)) g.At[i] = -1; continue; } var p = P(id); if (p.IsPlayer) { if (p.Money < g.Ante) using (As(p)) { Toast("You have nothing left to put in."); LeaveTable(); } continue; }
            // some know when to stop. A gambler does not, and stays until the money is gone
            var up = g.Up.GetValueOrDefault(id); var s = p.Plan[0]; var sense = 1 - Cardy(p); if (p.Money < g.Ante * 10 || s.Dur - s.T < 6 || up < -(p.Money + -up) * (0.75f - 0.6f * sense) || up > g.Ante * 150 && R.Chance(0.1f * sense)) { GetUp(g, p, up); continue; } if (R.Chance(0.07f)) Sip(p, b);
        }
        var here = new List<int>(); foreach (var id in g.At) if (id >= 0 && Seated(g, id)) here.Add(id); var humans = here.Count(Ours); var coming = 0; foreach (var id in g.At) if (id >= 0 && !here.Contains(id)) coming++;
        if (here.Count + coming < (humans > 0 ? 1 : 3) || humans > 0 && here.Count == humans && coming == 0 && Time - g.Since > 25 && humans < 2) { Break(g, humans > 0 ? "Nobody else sits down." : null); return; } if (here.Count < (humans > 0 ? 2 : 3)) return;
        var chairs = new List<Chair>(); foreach (var id in g.At) if (here.Contains(id)) { var p = P(id); chairs.Add(new Chair { Who = id, Human = p.IsPlayer, Stack = Math.Min(p.Money, g.Ante * Deepest), Nerve = Math.Clamp(0.2f + 0.45f * p.Brave + 0.25f * p.Greed + 0.3f * p.Drunk, 0, 1), Honest = p.Honest, Temper = p.Temper, Eye = Math.Clamp(0.15f + (p.Id * 5407L % 100) / 100f * 0.7f - 0.4f * p.Drunk, 0, 1) }); }
        g.Dealer++; g.Hands++; g.Since = Time; var d = g.Deal = new Deal(chairs, g.Ante, g.Dealer, R); g.Asked = 0; g.Nagged = false; var by = d.Chairs[d.Dealer]; g.Word = $"{P(by.Who).First} deals."; foreach (var s in _seats) if (s.Game == g) s.Tell = "";
        // a crooked dealer helps their luck along when there is something to win
        if (by.Human) { if (SeatOf(by.Who) is { Bottom: true } s) { s.Bottom = false; d.Stack(by, 3); if (Caught(g, by, Deft(s))) return; } } else if (by.Honest < 0.32f && R.Chance((0.36f - by.Honest) * 1.3f)) { d.Stack(by, 2); if (Caught(g, by, 0.3f + (by.Who * 3571L % 100) / 100f * 0.5f)) return; } g.Next = Time + 2;
    }
    void Sip(Person p, Building b) { if (b.Stock[(int)G.Whiskey] <= 0) return; var c = Math.Max(4, Ask(b, G.Whiskey) / 3); if (p.Money < c) return; p.Money -= c; Earn(b, c); if (R.Chance(0.25f)) Use(b.Stock, G.Whiskey, 1); p.Drunk = Math.Min(1, p.Drunk + 0.12f); Gesture(p, Gest.Drink, 1); }
    void GetUp(PokerTable g, Person p, long up)
    {
        var i = Array.IndexOf(g.At, p.Id); if (i >= 0) g.At[i] = -1; if (p.Plan.Count > 0 && p.Plan[0].Text == "cards") { p.Plan.Clear(); p.NextThink = Time + 1; } p.Fun = Math.Clamp(p.Fun + (up >= 0 ? 0.25f : -0.05f), 0, 1); if (Within(g.B)) Say(p, up < -g.Ante * 10 ? R.Pick(new[] { "That's me cleaned out.", "My wife will skin me.", "The cards don't love me tonight." }) : up > g.Ante * 10 ? R.Pick(new[] { "I'll quit while I'm ahead.", "Pleasure doing business.", "That buys a new hat." }) : R.Pick(new[] { "That'll do me.", "Good night, all." }), 4);
        if (up > 2500 && up > g.Ante * 60) Happen(Ev.Rich, $"{p.Name} got up from a card table at {NameOf(B(g.B))} {Goods.Money(up)} the richer.", 0.3f, p.X, p.Y, p.Id, -1, g.B, -2, up);
    }
    void Break(PokerTable g, string why) { Games.Remove(g); foreach (var id in g.At) if (id >= 0) { if (P(id) is { IsPlayer: false, Alive: true } p) { if (p.Plan.Count > 0 && (p.Plan[0].Text == "cards" || p.Plan.Count > 1 && p.Plan[1].Text == "cards")) { p.Plan.Clear(); p.NextThink = Time + 1; } } else if (SeatOf(id) is { } s && s.Game == g) using (As(s)) { if (why != null) Toast(why); LeaveTable(); } } }

    /// <summary>The hand is over: the money goes round the table, and not a cent more or less.</summary>
    void PayOut(PokerTable g, Building b)
    {
        var d = g.Deal; g.Deal = null; long pool = 0, due = 0; var paid = new Dictionary<Chair, long>(); foreach (var c in d.Chairs) if (c.Won < 0 && P(c.Who) is { } p) { var n = Math.Min(-c.Won, p.Money); p.Money -= n; pool += n; due -= c.Won; paid[c] = -n; }
        var left = pool; Chair last = null; foreach (var c in d.Chairs) if (c.Won > 0) { var n = due > 0 ? c.Won * pool / due : 0; P(c.Who).Money += n; left -= n; paid[c] = n; last = c; } if (left > 0) { last ??= d.Chairs[d.Winners.Count > 0 ? d.Winners[0] : 0]; P(last.Who).Money += left; paid[last] = paid.GetValueOrDefault(last) + left; }
        foreach (var (c, n) in paid) { g.Up[c.Who] = g.Up.GetValueOrDefault(c.Who) + n; g.Played[c.Who] = g.Played.GetValueOrDefault(c.Who) + 1; } if (d.Winners.Count == 0) { g.Next = Time + 1; return; } var w = d.Chairs[d.Winners[0]]; var who = P(w.Who); g.Word = d.Winners.Count > 1 ? $"The pot is {d.Ending}." : $"{(d.Shown ? $"{who.First} takes {Goods.Money(d.Pot)} with {d.Ending}." : $"{who.First} takes {Goods.Money(d.Pot)}. Nobody else stayed in.")}";
        var seen = Within(g.B); if (seen) { Emit(Fxk.Coin, g.X, g.Y); foreach (var c in d.Chairs) if (!c.Human && P(c.Who) is { Alive: true } q && R.Chance(0.3f)) { if (c == w) Say(q, R.Pick(new[] { "Come to papa.", "Read them and weep.", "Thank you kindly." }), 3); else if (paid.GetValueOrDefault(c) < -g.Ante * 8) Say(q, R.Pick(new[] { "Damn it all!", "You had that?", "I should have stayed home." }), 3); } }
        // winning from people wears a little on them; losing to them makes friends
        foreach (var c in d.Chairs) if (c.Human) foreach (var o in d.Chairs) if (!o.Human && P(o.Who) is { Alive: true } q && paid.GetValueOrDefault(c) is var n && Math.Abs(n) > g.Ante * 5) q.With(c.Who).Like = Math.Clamp(q.With(c.Who).Like + (n > 0 && paid.GetValueOrDefault(o) < 0 ? -0.008f - 0.012f * q.Temper : n < 0 && paid.GetValueOrDefault(o) > 0 ? 0.012f : 0), -1, 1);
        g.Last = d; g.Next = Time + (seen ? d.Shown ? 6 : 3.5 : R.F(9, 14)); if (d.Twins() is { } tw) { var hand = tw.a.Crooked ? tw.a : tw.b.Crooked ? tw.b : tw.a; var eye = d.Chairs.Find(c => c != hand && !c.Human) ?? d.Chairs.Find(c => c != hand); if (eye != null) Uproar(g, d, hand, P(eye.Who), "the same card lay on the table twice"); }
    }

    // ------------------------------------------------------------------ crooked play

    static float Deft(Seat s) => Math.Clamp(0.2f + s.Me.Deft, 0, 0.85f);
    /// <summary>Whether anybody at the table saw the trick. A player who sits there may only get a hint of it.</summary>
    bool Caught(PokerTable g, Chair hand, float deft)
    {
        foreach (var c in g.Deal.Chairs) { if (c == hand || c.Out) continue; if (c.Human) { if (SeatOf(c.Who) is { } s && R.Chance(0.55f - deft * 0.4f)) s.Tell = R.Pick(new[] { $"{P(hand.Who).First}'s thumb slid along the bottom of the pack.", $"Did {P(hand.Who).First}'s sleeve just move?", $"{P(hand.Who).First} did not look at anybody while dealing." }); continue; } if (R.Chance(Deal.Notice(c, hand, deft))) { Uproar(g, g.Deal, hand, P(c.Who), null); return true; } }
        if (SeatOf(hand.Who) is { } me) me.Me.Deft = Math.Min(0.65f, me.Me.Deft + 0.012f); return false;
    }

    /// <summary>Somebody has been caught. The hand is void, what the cheat had put in goes to the others, and the game is over.</summary>
    void Uproar(PokerTable g, Deal d, Chair hand, Person eye, string how)
    {
        var q = P(hand.Who); var b = B(g.B); var others = d.Chairs.FindAll(c => c != hand && P(c.Who) is { Alive: true }); if (g.Deal == d) { var n = Math.Min(hand.In, q.Money); if (others.Count > 0 && n > 0) { q.Money -= n; for (var i = 0; i < others.Count; i++) P(others[i].Who).Money += n / others.Count + (i < n % others.Count ? 1 : 0); } g.Deal = null; } using var served = As(q);
        Say(eye, eye.IsPlayer ? "Show us your sleeves." : R.Pick(new[] { "Cheat!", "That card came out of your sleeve!", "I saw that! From the bottom!" }), 5); foreach (var c in others) if (P(c.Who) is { IsPlayer: false } o) { var r = o.With(q.Id); r.Like = Math.Max(-1, r.Like - 0.4f); r.Trust = 0; if (q.IsPlayer) Recollect(o, Dent.Cheat, "cheated @ at cards", -0.5f); }
        if (q.IsPlayer) Crime(q, Ev.Theft, $"{q.Name} was caught cheating at cards at {NameOf(b)}{(how == null ? "" : ": " + how)}.", 300, q.X, q.Y, eye.Id, b.Id); else { Happen(Ev.Fight, $"{q.Name} was caught cheating at cards at {NameOf(b)}{(how == null ? "" : ": " + how)}.", 0.35f, q.X, q.Y, q.Id, eye.Id, b.Id); q.Honest = Math.Max(0, q.Honest - 0.01f); }
        Break(g, eye.IsPlayer ? "The game is over." : q.IsPlayer ? "The game breaks up in an uproar." : $"{q.First} was caught cheating. The game breaks up."); if (!q.IsPlayer) { Do(q, "slinking off", Go(b.Front), Wait(R.F(10, 30), Pose.Lean)); if (Within(g.B)) Say(q, R.Pick(new[] { "It's a lie!", "Easy now, easy.", "I never!" }), 4); } if (!eye.IsPlayer && eye.Temper + eye.Brave + eye.Drunk * 0.4f > 0.95f) Brawl(eye);
    }
    /// <summary>Nobody sits down again with somebody who has cheated them, for a season at least.</summary>
    bool Shuns(Person q, PokerTable g) { foreach (var id in g.At) if (id >= 0 && id != q.Id) { if (Ours(id) ? MindOf(q, id).Any(m => m.Kind == Dent.Cheat && Day - m.Day < 18) : q.LikeOf(id) < -0.35f) return true; } return false; }

    // ------------------------------------------------------------------ the player at the table

    void PokerOptions(Person p, Building b, Action<Act, string, int, float, float> add)
    {
        if (b.Kind != BKind.Saloon || b.Biz is not { Closed: false } || p.Level != 0 || _s.Game != null) return; foreach (var g in Games) if (g.B == b.Id && Vector2.Distance(p.Pos, new(g.X, g.Y)) < 2.4f) { add(Act.Poker, Array.IndexOf(g.At, -1) < 0 ? "Every chair is taken" : $"Sit in on the poker game (ante {Goods.Money(g.Ante)})", g.Id, g.X, g.Y); return; }
        var pl = PlanOf(b); for (var i = 0; i < pl.Items.Count; i++) if (pl.Items[i] is { Kind: Furn.Table, Level: 0 } t && !InBits(b, i)) { var at = b.ToWorld(t.U, t.V); if (Vector2.Distance(p.Pos, at) < 1.9f) { add(Act.Poker, "Call for a game of poker", -1 - i, at.X, at.Y); return; } }
    }
    /// <summary>Sits down at a table, or calls for a game at an empty one. Null if that went well.</summary>
    public string SitAtTable(int id)
    {
        var p = Player; if (p.In < 0 || B(p.In) is not { Kind: BKind.Saloon, Biz.Closed: false } b) return "There is no table here."; if (_s.Game != null) return null; if (Me.Masked) return "Nobody plays cards with a masked stranger."; if (Conv != null) EndTalk(); PokerTable g;
        if (id >= 0) { g = Games.Find(x => x.Id == id && x.B == b.Id); if (g == null) return "They have stopped playing."; if (Array.IndexOf(g.At, -1) < 0) return "Every chair is taken."; foreach (var o in g.At) if (Other(o) && MindOf(P(o), p.Id).Any(m => m.Kind == Dent.Cheat && Day - m.Day < 18)) { Say(P(o), "Not with you. Not after last time.", 4); return $"{P(o).First} will not play with you."; } }
        else
        {
            g = FreeTable(b, -1 - id); if (g == null) return "There are people at that table."; var l = Willing(b, 2, 0.22f); l.RemoveAll(q => MindOf(q, p.Id).Any(m => m.Kind == Dent.Cheat && Day - m.Day < 18) || q.LikeOf(p.Id) < -0.3f); if (l.Count == 0) return "Nobody here has the time or the money for a game."; g.Ante = AnteFor(b, l); while (g.Ante > 2 && p.Money < g.Ante * BuyIn) g.Ante = Antes[Array.IndexOf(Antes, g.Ante) - 1];
            if (p.Money < g.Ante * 10) return $"With {Goods.Money(p.Money)} there is no point in sitting down."; l.RemoveAll(q => q.Money < g.Ante * BuyIn); Games.Add(g); foreach (var q in l.Take(g.At.Length - 1)) Beckon(g, q); Say(p, "Anybody for cards?", 3);
        }
        if (p.Money < g.Ante * 10) return $"You would want {Goods.Money(g.Ante * 10)} at least at this table."; var k = Array.IndexOf(g.At, -1); g.At[k] = p.Id; g.Since = Time; _s.Game = g; _s.Tell = ""; _s.Bottom = false; Vel = default; Busy = null; p.Drawn = false; Hold(p, g); _s.Poker = Look(g, _s); return null;
    }
    void Hold(Person p, PokerTable g) { var b = B(g.B); if (ChairOf(b, g.Spots[Math.Max(0, Array.IndexOf(g.At, p.Id))]) is not { } s) return; var at = b.ToWorld(s.U, s.V); p.X = p.LastX = at.X; p.Y = p.LastY = at.Y; p.Dir = b.DirOf(MathF.Cos(s.Rot), MathF.Sin(s.Rot)); p.Pose = Pose.Sit; p.Rest = Math.Min(1, p.Rest + Dt * 0.0002f); }
    /// <summary>The player keeps to the chair for as long as they play.</summary>
    bool AtCards(Person p) { if (_s.Game is not { } g) return false; if (!Seated(g, p.Id)) { LeaveTable(); return false; } Hold(p, g); return true; }

    /// <summary>Gets up. In the middle of a hand, what is in the pot stays there.</summary>
    public void LeaveTable()
    {
        var g = _s.Game; _s.Game = null; _s.Poker = null; _s.Tell = ""; if (g == null) return; var p = Player; var i = Array.IndexOf(g.At, p.Id); if (i >= 0) g.At[i] = -1; if (g.Deal?.Chairs.Find(c => c.Who == p.Id) is { } c) { g.Deal.Leave(c); g.Next = Math.Min(g.Next, Time + 0.5); } var up = g.Up.GetValueOrDefault(p.Id); if (g.Played.GetValueOrDefault(p.Id) > 0) Toast(up > 0 ? $"You get up {Goods.Money(up)} the richer." : up < 0 ? $"You get up {Goods.Money(-up)} the poorer." : "You get up as you sat down.");
        if (p.Alive && p.In == g.B && p.JailUntil <= Time) { p.Pose = Pose.Stand; var away = p.Pos - new Vector2(g.X, g.Y); if (away.LengthSquared() > 0.01f && B(g.B) is { } b) { var to = p.Pos + Vector2.Normalize(away) * 0.55f; if (Clear(b, 0, to)) { p.X = p.LastX = to.X; p.Y = p.LastY = to.Y; } } }
    }
    bool Clear(Building b, int level, Vector2 at) { var q = b.ToLocal(at.X, at.Y); return q.X > 0.5f && q.Y > 0.5f && q.X < b.W - 0.5f && q.Y < b.D - 0.5f && !PlanOf(b).Items.Exists(f => f.Level == level && f.Kind is not (Furn.Chair or Furn.Rug or Furn.Spittoon) && MathF.Abs(q.X - f.U) < f.W / 2 + 0.25f && MathF.Abs(q.Y - f.V) < f.D / 2 + 0.25f); }

    (PokerTable g, Chair c) MyTurn() { var g = _s.Game; return g?.Deal?.Now is { } c && c.Who == You ? (g, c) : default; }
    void Spoke(PokerTable g, Chair c) { g.Asked = 0; g.Nagged = false; g.Word = $"{Player.First} {c.Last}."; g.Next = Time + R.F(0.8f, 1.6f); Gesture(Player, Gest.Point, 0.5f); _s.Poker = Look(g, _s); }
    public string PokerBid(Wager b) { if (MyTurn() is not { g: { } g, c: { } c } || g.Deal.At == Deal.Phase.Draw) return "It is not your turn."; g.Deal.Say(b); Spoke(g, c); return null; }
    /// <summary>Changes the cards that are not kept, a bit for each one that is.</summary>
    public string PokerChange(int keep) { if (MyTurn() is not { g: { } g, c: { } c } || g.Deal.At != Deal.Phase.Draw) return "It is not your turn."; if (5 - BitOperations.PopCount((uint)(keep & 31)) > Deal.MostNew) return "You may change four cards at the most."; g.Deal.Change(keep & 31); Spoke(g, c); return null; }
    /// <summary>A pack from the bar, to have a few cards ready that nobody has dealt.</summary>
    public string BuyPack() { var p = Player; if (_s.Game != null || p.In < 0 || B(p.In) is not { Kind: BKind.Saloon, Biz.Closed: false } b) return "They sell cards at the bar of a saloon."; if (Me.Sleeve > 0) return "You have cards up your sleeve already."; if (p.Money < 25) return "A pack costs 25 cents."; p.Money -= 25; Earn(b, 25); Me.Sleeve = 2; return null; }
    /// <summary>Swaps the card at this place for the one from the sleeve that helps the most.</summary>
    public string PokerSlip(int at)
    {
        if (Me.Sleeve <= 0) return "You have nothing up your sleeve."; if (_s.Game?.Deal is not { } d || d.Chairs.Find(x => x.Who == You) is not { Out: false } c || d.At == Deal.Phase.Done || (uint)at > 4) return "Not now."; var best = c.Hand[at]; var top = c.Score; var h = (Card[])c.Hand.Clone(); foreach (var k in Sim.Card.Pack()) if (k.Rank >= 10 && Array.IndexOf(c.Hand, k) < 0) { h[at] = k; var s = Poker.Score(h); if (s > top) { top = s; best = k; } }
        if (best == c.Hand[at]) return "None of the cards you have there would help."; Me.Sleeve--; d.Sleeve(c, at, best); var g = _s.Game; if (!Caught(g, c, Deft(_s))) _s.Poker = Look(g, _s); return null;
    }
    /// <summary>The next time the player deals, it will be from the bottom of the pack.</summary>
    public void PokerBottom(bool on) => _s.Bottom = on; [JsonIgnore] public bool PokerCrooked => _s.Bottom;
    /// <summary>Calls somebody a cheat, in this hand or the one just shown. It had better be true.</summary>
    public string PokerAccuse(int who)
    {
        var g = _s.Game; if (g == null || P(who) is not { Alive: true } q || who == You) return "They are gone."; var d = g.Deal ?? g.Last; if (d?.Chairs.Find(c => c.Who == who) is not { } hand) return "Not now."; if (hand.Crooked) { Uproar(g, d, hand, Player, "called out across the table"); return null; }
        if (q.IsPlayer) { Say(Player, $"{q.First}, you're a cheat!", 4); return null; } var r = q.With(You); r.Like = Math.Max(-1, r.Like - 0.25f); Recollect(q, Dent.Insult, "called @ a cheat for nothing", -0.35f); Say(q, R.Pick(new[] { "Take that back.", "You'd better be able to prove that.", "I've never cheated in my life!" }), 5); foreach (var id in g.At) if (Other(id) && id != who) P(id).With(You).Like -= 0.04f;
        if (q.Temper + q.Brave + q.Drunk * 0.4f > 1.05f) { Break(g, $"{q.First} jumps up, and the game is over."); Brawl(q); } return null;
    }

    PokerView Look(PokerTable g, Seat s)
    {
        var d = g.Deal ?? g.Last; var v = new PokerView { Table = g.Id, Ante = g.Ante, Word = g.Word, Hint = s.Tell, Sleeve = s.Me.Sleeve, Hands = g.Hands, Between = g.Deal == null }; var me = d?.Chairs.Find(c => c.Who == s.Body); if (d != null) { v.Pot = d.Pot; v.Phase = (byte)d.At; v.Step = d.Step; if (me != null) { v.Turn = g.Deal != null && d.Now == me; v.ToCall = d.ToCall(me); v.MayRaise = d.CanRaise(me); v.Left = me.Left; v.Hand = Poker.Name(me.Score); v.Deals = d.Chairs[d.Dealer] == me; } } if (v.Turn && g.Asked > 0) v.Hurry = (int)Math.Max(0, 80 - (Time - g.Asked));
        for (var i = 0; i < g.At.Length; i++) { var id = g.At[i]; if (id < 0 || P(id) is not { } p) { v.Chairs.Add(new PokerSeen { Who = -1 }); continue; } var c = d?.Chairs.Find(x => x.Who == id); var open = c != null && (id == s.Body || g.Deal == null && d.Shown && !c.Out); v.Chairs.Add(new PokerSeen { Who = id, Name = p.First, You = id == s.Body, Last = c == null ? Coming(g, id) ? "is coming over" : "sits in" : c.Last, Left = c == null ? Math.Min(p.Money, g.Ante * Deepest) : c.Left, In = c?.In ?? 0, Up = g.Up.GetValueOrDefault(id), Out = c?.Out ?? true, Now = g.Deal != null && d?.Now == c && c != null, Deals = c != null && d.Chairs[d.Dealer] == c, Threw = c?.Drew == true ? c.Threw : -1, Won = c != null && g.Deal == null && d.Winners.Contains(d.Chairs.IndexOf(c)), Drunk = p.Drunk > 0.45f, Hand = c == null || !open ? null : c.Hand.SelectMany(k => new[] { k.Rank, k.Suit }).ToArray() }); } return v;
    }
}
