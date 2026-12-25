using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>A hand of twenty-one against whoever is sitting across the table, for their money and yours.</summary>
public sealed class Cards
{
    public int With; public long Stake; public List<int> Mine = new(), Theirs = new(), Deck = new(); public bool Over, Cheated; public string Word = ""; public int Won;
    public static int Worth(List<int> h) { int s = 0, a = 0; foreach (var c in h) { var r = c % 13 + 1; s += Math.Min(10, r); if (r == 1) a++; } while (a > 0 && s + 10 <= 21) { s += 10; a--; } return s; }
    public static string Face(int c) => (c % 13) switch { 0 => "A", 10 => "J", 11 => "Q", 12 => "K", var n => (n + 1).ToString() };
}

public sealed partial class World
{
     [System.Text.Json.Serialization.JsonPropertyName("TrainStop")] public int TrainStop0 = -1; [System.Text.Json.Serialization.JsonPropertyName("TrainBy")] public int TrainBy0; /* the station the player is riding to, and in which train */

    void MoreOptions(Person p, Action<Act, string, int, float, float> add)
    {
        if (p.In >= 0)
        {
            var b = B(p.In); if (IsPost(b) && p.Level == 0) { add(Act.Post, "Ask for the mail, write or telegraph", p.In, p.X, p.Y); add(Act.Jobs, "Read the notice board", p.In, p.X, p.Y); } var q = b.ToLocal(p.X, p.Y); var counter = PlanOf(b).Spots.Exists(s => s.Level == p.Level && s.Kind is Spot.Customer or Spot.Barstool && Vector2.Distance(new(s.U, s.V), q) < 2.4f); if (b.Kind == BKind.Bank) BankOptions(p, b, add); if (b.Kind == BKind.Bank && b.Biz is { Closed: false } && p.Level == 0 && Me.Raid == null) { add(Act.Bank, "See the teller", b.Id, p.X, p.Y); if (MayHoldUp(p, b)) add(Act.Till, "Hold up the bank", b.Id, p.X, p.Y); } if (b.Kind == BKind.Sheriff) add(Act.Posters, "Look over the wanted notices", b.Id, p.X, p.Y);
            if (b.Owner == You || p.Home == b.Id && b.Biz == null) { if (HearthOf(b) is { } fire && fire.Level == p.Level && Vector2.Distance(new(fire.U, fire.V), q) < 1.7f) add(Act.Stoke, b.Burns ? "Rake out the fire" : b.Fuel > 0 ? "Light the fire" : "Light the fire (takes a sack of coal or a log)", b.Id, p.X, p.Y); if ((Dim || b.Lit) && p.Level == 0 && Vector2.Distance(p.Pos, b.DoorIn) < 1.6f) add(Act.Lamps, b.Lit ? "Turn down the lamps" : "Light the lamps", b.Id, p.X, p.Y); }
            PowerOptions(p, b, add); if (b.Kind == BKind.Barber && b.Biz is { Closed: false } && BarberOf(b) != null) add(Act.Barber, "Take the barber's chair", b.Id, p.X, p.Y); if (counter && b.Biz is { Closed: false } && Garb.All.Any(g => Stocks(b, g))) add(Act.Mirror, b.Kind == BKind.Leather ? "Try on boots" : "Try on hats, coats and boots", b.Id, p.X, p.Y); foreach (var f in PlanOf(b).Items) if (f.Kind is Furn.Wardrobe or Furn.Mirror && f.Level == p.Level && Vector2.Distance(new(f.U, f.V), q) < 1.5f) { add(Act.Mirror, "Change what you are wearing", -1, p.X, p.Y); break; }
            if (b.Kind == BKind.TownHall && b.Done) { if (MyTown() is { } own) add(Act.Hall, b.Town == own.Id ? $"Go over the plan of {own.Name}" : $"Send orders to {own.Name}", own.Id, p.X, p.Y); if (IsCapitol(b)) add(Act.Charter, "Buy land for a town of your own", 0, p.X, p.Y); add(Act.Charter, "Pay for settlers to found a village", 1, p.X, p.Y); }
            if (b.Kind == BKind.Junk && b.Biz is { Closed: false } && KeeperOf(b) != null) add(Act.Back, Trusted(b) ? "See what is in the back" : "Ask about the back room", b.Id, p.X, p.Y);
            if (b.Kind == BKind.Saloon && b.Biz is { Closed: false } && p.Level == 0) { if (Player2(b) is { } foe) add(Act.Cards, $"Play cards with {foe.Name}", foe.Id, foe.X, foe.Y); PokerOptions(p, b, add); if (counter && Me.Sleeve == 0) add(Act.Pack, "Buy a pack of cards (25 cents)", b.Id, p.X, p.Y); if (counter && Free(b, G.Whiskey) > 2) add(Act.Round, "Buy the house a round", b.Id, p.X, p.Y); } if (b.Biz != null && b.Biz.Owner == You) add(Act.Books, "Go over the books", b.Id, p.X, p.Y); if (b.Kind is BKind.Livery or BKind.Station && Loads(b.Town).Count > 0 && Me.HaulId < 0) add(Act.Freight, "Read the freight board", b.Id, p.X, p.Y); return;
        }
        else if (p.Riding < 0) { WireOptions(p, add); CoachOptions(p, add); if (BagSize() > 0 && TownAt(p.X, p.Y) == null) add(Act.Rifle, "Open the letters you carry", -1, p.X, p.Y); } DunOptions(p, add); if (p.In < 0 && p.Riding < 0) foreach (var t in Towns) if (t.Founder == You && Vector2.Distance(p.Pos, new(t.CX, t.CY)) < 34) { add(Act.Hall, $"Go over the plan of {t.Name}", t.Id, p.X, p.Y); break; }
        foreach (var b in BuildingsNear(p.X, p.Y, 3.4f)) if (b.Project >= 0 && Projects[b.Project].Player) { add(Act.Plans, "Look over the plans", b.Project, p.X, p.Y); break; }
        for (var i = 0; i < TrainN; i++)
        {
            var t = TrainNo(i); if (t.State != 2 || Vector2.Distance(TrainAt(t, t.S, 16).p, p.Pos) >= 11 && Vector2.Distance(TrainAt(t, t.S, 4).p, p.Pos) >= 9) continue; var told = 0;
            for (var k = t.StopI + 1; k < StopB.Count && told < 5; k++) { var st = At(t, k); var to = T(B(StopB[st]).Town); if (k > t.StopI + 1 && to?.Role != 0) continue; told++; add(Act.Ride, $"Take the train to {to?.Name} ({Goods.Money(FareTo(t, st))})", i * 1000 + st, p.X, p.Y); }
            if (Goods.IsGun(p.Weapon) && !t.Robbed && t.Payroll > 0) add(Act.RobTrain, "Rob the express car", i, p.X, p.Y);
        }
    }
    /// <summary>What a seat costs: a dollar and a dime to get in, and six cents for every kilometre beyond the first.</summary>
    long FareTo(Train t, int st) => 110 + (long)MathF.Max(0, (MathF.Abs(StopS[st] - t.S) - 2500) / 1000 * 6);
    Person Player2(Building b) { Person best = null; var bd = 5f; foreach (var q in PeopleNear(Player.X, Player.Y, 9)) if (!q.IsPlayer && q.Alive && q.In == b.Id && q.Level == Player.Level && q.Adult(Day) && q.Money >= 25 && q.Pose != Pose.Sleep && SlotOf(q)?.Trade != Trade.Bartender && q.Pious < 0.85f && q.With(You).Like > -0.5f) { var d = Vector2.Distance(q.Pos, Player.Pos); if (d < bd) { bd = d; best = q; } } return best; }

    string PerformMore(Option o)
    {
        var p = Player; switch (o.Act)
        {
            case Act.Round: { var b = B(o.Id); var n = 0; long cost = 0; foreach (var q in PeopleNear(p.X, p.Y, 14).ToList()) if (!q.IsPlayer && q.Alive && q.In == b.Id && q.Adult(Day)) { var u = Ask(b, G.Whiskey); if (Free(b, G.Whiskey) <= 0 || p.Money < u) break; p.Money -= u; Earn(b, u); Use(b.Stock, G.Whiskey, 1); cost += u; n++; q.Drunk = Math.Min(1, q.Drunk + 0.22f); q.Fun = 1; Know(p, q, 0.08f, 0.02f); } if (n == 0) return "Nobody to drink with."; Emit(Fxk.Cheer, p.X, p.Y); Toast($"{n} {(n == 1 ? "glass" : "glasses")} raised to you, for {Goods.Money(cost)}."); return null; }
            case Act.Ride: { var t = TrainNo(o.Id / 1000); var to = o.Id % 1000; if (t.State != 2 || to >= StopB.Count) return "It has gone."; var fare = FareTo(t, to); if (p.Money < fare) return $"The fare is {Goods.Money(fare)}."; p.Money -= fare; Earn(B(StopB[At(t, t.StopI)]), fare); TrainStop = to; TrainBy = o.Id / 1000; if (p.Riding >= 0) Dismount(p); EndTalk(); Toast("You find a seat by the window."); t.LeaveAt = Math.Min(t.LeaveAt, Time + 4); return null; }
            case Act.Dun: return Dun(FavorBy(o.Id)); case Act.Snip: Begin(Act.Snip, o.Id, 9, "Up the pole, with the pliers"); return null; case Act.Splice: Begin(Act.Splice, o.Id, 22, "Joining the wire"); return null; case Act.Coach or Act.Shotgun or Act.HoldUp or Act.Strongbox or Act.Bag or Act.Purses: return PerformCoach(o); case Act.Rifle: return RifleBag();
            case Act.Miles: return BeginRide(); case Act.Poker: return SitAtTable(o.Id); case Act.Angle: return Cast(p); case Act.Strike: return Strike(p); case Act.Pan: return Dip(p); case Act.Pack: { var no = BuyPack(); if (no == null) Toast("A new pack, and two good cards from it are in your sleeve."); return no; }
            case Act.RobTrain: { var t = TrainNo(o.Id); if (t.State != 2) return "It has gone."; t.Robbed = true; p.Drawn = true; _aggressor.Add(You); var got = t.Payroll; t.Payroll = 0; p.Money += got; Me.Robberies++; var st = B(StopB[At(t, t.StopI)]); Emit(Fxk.Dynamite, p.X, p.Y); Emit(Fxk.Coin, p.X, p.Y); Toast($"The safe gives up {Goods.Money(got)}. Now run."); Crime(p, Ev.TrainRobbed, $"{p.Name} robbed the express car at {T(st.Town)?.Name} and got away with the payroll, {Goods.Money(got)}.", 15000, p.X, p.Y, -1, st.Id); t.LeaveAt = Time + 3; foreach (var q in PeopleNear(p.X, p.Y, 30).ToList()) if (!q.IsPlayer && q.Alive && q.Gang < 0) { if (q.Brave > 0.72f && Goods.IsGun(q.Weapon)) React(q, p); else Panic(q, p.X, p.Y); } return null; }
            default: return null;
        }
    }

    /// <summary>In a carriage, the player simply goes where the train goes.</summary>
    bool OnTrain(Person p)
    {
        if (TrainStop < 0) return false; var t = TrainNo(TrainBy); var (c, d, _) = TrainAt(t, t.S, 22); c = new(Math.Clamp(c.X, 1, S - 2), Math.Clamp(c.Y, 1, S - 2)); p.In = -1; p.X = p.LastX = c.X; p.Y = p.LastY = c.Y; p.Dir = d; p.Pose = Pose.Sit; p.Rest = Math.Min(1, p.Rest + Dt * 0.0006f); Busy = null;
        if (t.State == 0 || t.State == 2 && At(t, t.StopI) == TrainStop) { var st = B(StopB[Math.Min(TrainStop, StopB.Count - 1)]); var f = st.Front; int x = (int)f.X, y = (int)f.Y; NearestOpen(ref x, ref y, 6); p.X = p.LastX = x + 0.5f; p.Y = p.LastY = y + 0.5f; TrainStop = -1; Toast($"{T(st.Town)?.Name}. You step down with the other passengers."); } return true;
    }

    /// <summary>Puts something down on the ground, where anyone may pick it up.</summary>
    public void PutDown(G g, int n)
    {
        var p = Player; n = Math.Min(n, p.Inv[(int)g]); if (n <= 0) return; if (p.In >= 0) { if (B(p.In) is { } b && (b.Owner == You || p.Home == b.Id)) { Move(p.Inv, b.Stock, g, n); Toast($"Left {n} {Goods.Name(g).ToLowerInvariant()} here."); } else Toast("This is somebody else's floor."); return; }
        var look = Garb.Is(g) ? LookOut(g) : 0; p.Inv[(int)g] -= n; Lay(g, n, p.X + R.F(-0.6f, 0.6f), p.Y + R.F(-0.6f, 0.6f), p.In, p.Level, 0, R.F(0, 6), look).Born = Time; _hats = null; if (p.Weapon == g && p.Inv[(int)g] <= 0) p.Weapon = G.Count;
    }

    // ------------------------------------------------------------------ cards

    public string SitDown(int with, long stake)
    {
        if (P(with) is not { Alive: true } q || q.In != Player.In) return "They have left the table."; if (Player.Money < stake) return "You can't cover that."; if (q.Money < stake) return $"{q.First} can't cover that."; var t = new Cards { With = with, Stake = stake, Won = Table?.With == with ? Table.Won : 0 }; for (var i = 0; i < 52; i++) t.Deck.Add(i); for (var i = 51; i > 0; i--) { var j = R.I(i + 1); (t.Deck[i], t.Deck[j]) = (t.Deck[j], t.Deck[i]); }
        void Deal(List<int> h) { h.Add(t.Deck[^1]); t.Deck.RemoveAt(t.Deck.Count - 1); } Deal(t.Mine); Deal(t.Theirs); Deal(t.Mine); Deal(t.Theirs); Table = t; t.Word = $"{q.First} deals."; if (Cards.Worth(t.Mine) == 21) Stand(); return null;
    }
    public void Hit(bool palm = false)
    {
        var t = Table; if (t is not { Over: false }) return; var i = t.Deck.Count - 1; if (palm)
        {
            t.Cheated = true; var need = 21 - Cards.Worth(t.Mine); for (var k = i; k >= 0; k--) if (Math.Min(10, t.Deck[k] % 13 + 1) == Math.Min(10, need)) { i = k; break; } var q = P(t.With); if (q != null && R.Chance(0.16f + q.Skill[(int)Trade.Bartender] * 0.1f + (1 - q.Drunk) * 0.18f)) { t.Over = true; t.Word = "\"That card came out of your sleeve!\""; q.With(You).Like = Math.Max(-1, q.With(You).Like - 0.5f); q.With(You).Trust = 0; Say(q, "Cheat!", 4); Crime(Player, Ev.Theft, $"{Player.Name} was caught cheating {q.Name} at cards.", 300, q.X, q.Y, q.Id); if (q.Temper + q.Brave > 0.95f) React(q, Player); return; }
        }
        t.Mine.Add(t.Deck[i]); t.Deck.RemoveAt(i); if (Cards.Worth(t.Mine) > 21) Settle(-1, "Bust."); else if (Cards.Worth(t.Mine) == 21) Stand();
    }
    public void Stand() { var t = Table; if (t is not { Over: false }) return; while (Cards.Worth(t.Theirs) < 17) { t.Theirs.Add(t.Deck[^1]); t.Deck.RemoveAt(t.Deck.Count - 1); } int a = Cards.Worth(t.Mine), b = Cards.Worth(t.Theirs); Settle(b > 21 || a > b ? 1 : a == b ? 0 : -1, b > 21 ? $"{P(t.With)?.First} goes bust." : a > b ? "Your hand." : a == b ? "Even. The stakes go back." : $"{P(t.With)?.First} takes it."); }
    void Settle(int w, string word)
    {
        var t = Table; t.Over = true; t.Word = word; if (P(t.With) is not { Alive: true } q) return; var n = w > 0 ? Math.Min(t.Stake, q.Money) : Math.Min(t.Stake, Player.Money); if (w > 0) { q.Money -= n; Player.Money += n; Emit(Fxk.Coin, Player.X, Player.Y); Know(Player, q, -0.015f - q.Greed * 0.02f, 0); t.Won++; if (t.Won > 4 && R.Chance(0.3f)) { t.Word += $" {q.First} pushes back the chair. \"You're too lucky for me.\""; q.With(You).Like -= 0.05f; } } else if (w < 0) { Player.Money -= n; q.Money += n; Know(Player, q, 0.03f, 0.01f); } q.Fun = Math.Min(1, q.Fun + 0.1f); Player.Fun = Math.Min(1, Player.Fun + 0.15f);
    }

    // ------------------------------------------------------------------ running a place of your own

    public string Draw(Building b, long c) { if (b?.Biz == null || b.Biz.Owner != You) return null; c = Math.Min(c, b.Biz.Till); b.Biz.Till -= c; Player.Money += c; Emit(Fxk.Coin, Player.X, Player.Y); return $"{Goods.Money(c)} out of the till."; }
    public string Fund(Building b, long c) { if (b?.Biz == null || b.Biz.Owner != You) return null; c = Math.Min(c, Player.Money); Player.Money -= c; b.Biz.Till += c; return $"{Goods.Money(c)} into the till."; }
    public void SetWage(Building b, Slot s, int wage) { if (b?.Biz?.Owner == You) s.Wage = Math.Clamp(wage, 40, 900); }
    public void LetGo(Building b, Slot s) { if (b?.Biz?.Owner != You || P(s.Worker) is not { } p) return; Quit(p); p.With(You).Like = Math.Max(-1, p.With(You).Like - 0.3f); Toast($"{p.Name} has been let go."); }

    public IEnumerable<Person> WantedList() => People.Where(p => p.Alive && p.Bounty >= 1500).OrderByDescending(p => p.Bounty).Take(8);
    /// <summary>Where a wanted person was last heard of. The notices are a day behind, as notices are.</summary>
    public string LastSeen(Person p) { for (var i = Events.Count - 1; i >= 0 && i > Events.Count - 600; i--) if (Events[i].Who == p.Id && !Events[i].Masked) return $"{PlaceName(Events[i].X, Events[i].Y)}, {Cal.Date(Cal.Day(Events[i].Time))}"; return p.Gang >= 0 ? $"rides with {Gangs[p.Gang].Name}" : "whereabouts unknown"; }
}
