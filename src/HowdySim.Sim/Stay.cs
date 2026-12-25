using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>A long stay under somebody else's roof: where, since when, until when, and how things stood on the day it began.</summary>
public sealed class Sojourn { public int At = -1, FirstEvent, Heads; public double Began, Until; public int[] Pops = []; public long[] Prices = []; public long Purse, Bank; }

public enum Dish : byte { Supper, Plate, Coffee, Whiskey }

/// <summary>
/// Rooms by the night, meals from the kitchen's own shelves, a hot bath, and letting the weeks go by. Whoever stays on for
/// long earns bed and board by helping about the house, so that nothing is charged and nothing runs out; but everybody
/// else goes on living, and the calendar is as true for the one who waited as for the rest.
/// </summary>
public sealed partial class World
{
    // ------------------------------------------------------------------ rooms

    public static bool Lets(Building b) => b.Kind is BKind.Hotel or BKind.Boarding or BKind.Saloon;
    public readonly record struct Let(int Bed, int No, int Level, bool Front, int Guest, long Price);

    /// <summary>Every bed in the house as a line in the register: the number on the door, who has it, and what it costs a night.</summary>
    int Lodger(Building b, int bed) { if (_seats.Count > 1) foreach (var s in _seats) if (s.Me.RoomAt == b.Id && s.Me.RoomUntil >= Day && s.Me.RoomBed == bed) return s.Body; return -1; }
    public List<Let> Register(Building b)
    {
        var l = new List<Let>(); var pl = PlanOf(b); var folk = b.Folk.Where(i => P(i) is { Alive: true }).ToList(); var n = 0; var on = new int[8];
        for (var i = 0; i < pl.Spots.Count; i++)
        {
            var s = pl.Spots[i]; if (s.Kind != Spot.Bed || pl.Bare[i]) continue; var no = (s.Level + 1) * 100 + ++on[s.Level]; var mine = Me.RoomAt == b.Id && Me.RoomUntil >= Day && Me.RoomBed == i; var front = s.V < b.D * 0.42f; var guest = mine ? You : Lodger(b, i);
            if (guest < 0) { while (n < folk.Count && Ours(folk[n])) n++; if (n < folk.Count) guest = folk[n++]; } l.Add(new(i, no, s.Level, front, guest, RoomPrice(b) * (front ? 130 : 100) / 100 / 5 * 5));
        }
        if (n < folk.Count) for (var i = l.Count - 1; i >= 0 && n < folk.Count; i--) if (l[i].Guest < 0) l[i] = l[i] with { Guest = folk[n++] };
        return l;
    }

    /// <summary>Takes a room for some nights, or keeps the one already taken. Says why not, or null.</summary>
    public string Lodge(Building b, int bed, int nights)
    {
        if (b.Biz is not { Closed: false } || !Lets(b)) return "Nobody lets rooms here."; var i = Register(b).FindIndex(q => q.Bed == bed); if (i < 0) return "There is no such room."; var r = Register(b)[i]; if (Else(r.Guest)) return $"{P(r.Guest).Name} has that one.";
        nights = Math.Clamp(nights, 1, 30); var c = r.Price * nights; if (Player.Money < c) return "You cannot pay for that."; Player.Money -= c; Earn(b, c); var on = r.Guest == You ? Me.RoomUntil : Day; Me.RoomAt = b.Id; Me.RoomBed = bed; Me.RoomUntil = on + nights; return null;
    }

    public static long BathPrice(Building b) => b.Kind == BKind.Hotel ? 25 : 15;
    /// <summary>A hot bath takes a sack of coal under the boiler.</summary>
    public string Bathe(Building b)
    {
        if (Free(b, G.Coal) <= 0) return "There is no coal to heat the water with."; var c = BathPrice(b); if (Player.Money < c) return "You cannot pay for a bath."; if (Time - Me.BathedAt < 300) return "You are as clean as you will get today.";
        Player.Money -= c; Earn(b, c); Use(b.Stock, G.Coal, 1); Me.BathedAt = Time; Player.Warm = 1; Player.Fun = Math.Min(1, Player.Fun + 0.3f); Player.Rest = Math.Min(1, Player.Rest + 0.06f); Player.Health = Math.Min(Hale(Player), Player.Health + 3); return null;
    }

    static readonly (G g, int n)[][] Dishes = [[(G.Meat, 1), (G.Vegetables, 1), (G.Bread, 1)], [(G.Vegetables, 1), (G.Bread, 1)], [(G.Coffee, 1)], [(G.Whiskey, 1)]];
    /// <summary>What a dish costs: what is on the plate, and a bit over for the cook. Zero if the kitchen has not got it.</summary>
    public long DishPrice(Building b, Dish d) { var c = 0L; foreach (var (g, n) in Dishes[(int)d]) { if (Free(b, g) < n) return 0; c += Ask(b, g) * n; } return d == Dish.Coffee ? Math.Max(5, c / 4) : d == Dish.Whiskey ? Math.Max(10, c / 3) : c * 3 / 2; }
    public string Dine(Building b, Dish d)
    {
        var p = Player; var c = DishPrice(b, d); if (c == 0) return "The kitchen is out of that."; if (p.Money < c) return "You cannot pay for it."; if (d <= Dish.Plate && p.Food > 0.94f) return "You could not eat another bite."; p.Money -= c; Earn(b, c);
        // a pound of coffee makes four pots, and a bottle fills three glasses
        if (d == Dish.Coffee) { if (++Me.Poured[0] >= 4) Me.Poured[0] = 0; if (Me.Poured[0] == 1) Use(b.Stock, G.Coffee, 1); p.Rest = Math.Min(1, p.Rest + 0.12f); p.Warm = Math.Min(1, p.Warm + 0.2f); Gesture(p, Gest.Drink, 1.8f); }
        else if (d == Dish.Whiskey) { if (++Me.Poured[1] >= 3) Me.Poured[1] = 0; if (Me.Poured[1] == 1) Use(b.Stock, G.Whiskey, 1); p.Drunk = Math.Min(1, p.Drunk + 0.16f); p.Fun = Math.Min(1, p.Fun + 0.12f); Gesture(p, Gest.Drink, 1.8f); }
        else { var meals = 0f; foreach (var (g, n) in Dishes[(int)d]) { Use(b.Stock, g, n); meals += Goods.Of(g).Meals * n; } p.Food = Math.Min(1, p.Food + 0.42f * meals); p.Fun = Math.Min(1, p.Fun + (d == Dish.Supper ? 0.12f : 0.04f)); p.DaysHungry = 0; Gesture(p, Gest.Eat, 2.4f); }
        return null;
    }

    // ------------------------------------------------------------------ letting time go by

    /// <summary>Waiting out the weeks at an inn: out of everybody's way, and in need of nothing.</summary>
    /// <summary>Whether every player in the game is out of the world for a while. Only then may time be hurried along.</summary>
    [JsonIgnore] public bool AllAway { get { foreach (var s in _seats) if (!s.Left && s.Me.Stay == null) return false; return true; } }
    /// <summary>Whether every player in the game sits in a cell, where there is nothing to do but wait. Friends who stay at an inn meanwhile are in nobody's way.</summary>
    [JsonIgnore] public bool AllLocked { get { foreach (var s in _seats) if (!s.Left && s.Me.Stay == null && (P(s.Body) is not { Alive: true } p || p.JailUntil <= Time)) return false; return true; } }
    [JsonIgnore] public bool Away => Me.Stay != null;
    public const int LongestStay = Cal.DaysPerYear * 10;

    /// <summary>Why one cannot settle in for a while just now, or null.</summary>
    public string NoStay(Building b)
    {
        var p = Player; if (b?.Biz is not { Closed: false } || !Lets(b) || b.Ruined || !b.Done) return "This is no place to stay."; if (p.In != b.Id) return "You are not there."; if (p.FoeUntil > Time) return "Not with somebody after you."; if (Heat >= 2) return "Not with the law on your heels.";
        if (Alert(b.Town) != null) return Alert(b.Town); if (p.Bleed > 0) return "You are bleeding. See to that first."; if (Me.HaulId >= 0) return "Somebody is waiting for the load you promised to carry."; if (Captive() != null) return "Not with a prisoner on your hands."; return null;
    }
    /// <summary>What the town would do about a stranger with a price on them who sits in one place for weeks.</summary>
    string Alert(int town) => PriceOn(Player, town) > 0 ? "Your face is on a bill across the street. Nobody would let you sit here for weeks." : null;

    public string BeginStay(Building b, double until)
    {
        if (NoStay(b) is { } no) return no; if (until - Time < 60) return "That is no time at all."; until = Math.Min(until, Time + LongestStay * 1440.0); var p = Player;
        foreach (var q in Company().ToList()) PartWith(q); Busy = null; _bed = null; p.Drawn = false; p.Path = null; Vel = default; Pace = 0; if (Conv != null) EndTalk(); if (p.Pose is Pose.Sleep or Pose.Sit or Pose.Walk) p.Pose = Pose.Stand;
        Me.Stay = new Sojourn { At = b.Id, Began = Time, Until = until, FirstEvent = Events.Count, Heads = People.Count, Pops = Towns.Select(t => t.Pop).ToArray(), Prices = Enumerable.Range(0, Goods.N).Select(i => PriceIn(b.Town, (G)i)).ToArray(), Purse = p.Money, Bank = Me.Bank }; return null;
    }

    /// <summary>How many minutes it is yet to the station the player is riding to, with the halts on the way.</summary>
    public double RideLeft()
    {
        if (Me.Coach >= 0) return CoachLeft(); if (TrainStop < 0) return 0; var t = TrainNo(TrainBy); var halts = 0; for (var k = t.StopI; k < StopB.Count && At(t, k) != TrainStop; k++) halts++; var to = StopB.Count == 0 ? 0 : HaltS(t, Math.Min(StopB.Count - 1, t.StopI + halts)); return Math.Abs(to - t.S) / Math.Max(1, Cruise) + halts * 80 + (t.State == 2 ? Math.Max(0, t.LeaveAt - Time) : 0);
    }
    /// <summary>The long hours on a train, let go by in the same way as the weeks at an inn. It ends where the ride does.</summary>
    public string BeginRide()
    {
        if (!Aboard) return "You are not on a train."; var p = Player; var left = RideLeft(); if (left < 20) return "You are nearly there."; Busy = null; p.Drawn = false; if (Conv != null) EndTalk(); var town = Me.Coach >= 0 ? EndOf(StageBy(Me.Coach), Me.CoachTo).Id : B(StopB[TrainStop])?.Town ?? 0;
        Me.Stay = new Sojourn { At = -1, Began = Time, Until = Time + left, FirstEvent = Events.Count, Heads = People.Count, Pops = Towns.Select(t => t.Pop).ToArray(), Prices = Enumerable.Range(0, Goods.N).Select(i => PriceIn(town, (G)i)).ToArray(), Purse = p.Money, Bank = Me.Bank }; return null;
    }

    public void EndStay(string why = null)
    {
        if (Me.Stay is not { } s) return; LastStay = s; s.Until = Time; Me.Stay = null; var p = Player; p.FoeUntil = -1; Me.Noticed = 0; Heat = 0; p.Food = Math.Max(p.Food, 0.8f); p.Rest = Math.Max(p.Rest, 0.8f); p.Warm = 1; p.Fun = Math.Max(p.Fun, 0.5f); p.Company = Math.Max(p.Company, 0.5f); if (why != null) Toast(why);
        if (B(s.At) is { } b && p.In == b.Id && b.Ruined) { var o = b.DoorOut; p.In = -1; p.Level = 0; p.X = p.LastX = o.X; p.Y = p.LastY = o.Y; }
    }

    void StayTick()
    {
        if (Me.Stay is not { } s) return; if (s.At < 0) { if (!Aboard) EndStay(); else if (Time >= s.Until - 1) s.Until = Time + Math.Max(5, RideLeft()); return; } var b = B(s.At); if (Time >= s.Until) { EndStay(); return; } if (b == null || b.Ruined) { EndStay("The house has come down around you."); return; } if (b.Biz is not { Closed: false }) { EndStay($"{(b.Biz?.Name is { } n ? n : "The house")} has shut its doors. You will have to move on."); return; }
    }

    /// <summary>Runs the world for so many milliseconds with a longer stride than usual. Nobody is looking closely.</summary>
    public int PassTime(double ms)
    {
        var t = System.Diagnostics.Stopwatch.GetTimestamp(); var most = ms * System.Diagnostics.Stopwatch.Frequency / 1000; var n = 0; Dt = Stride; try { while ((AllAway || AllLocked) && System.Diagnostics.Stopwatch.GetTimestamp() - t < most) { Tick(); Fx.Clear(); n++; } } finally { Dt = Beat; } return n;
    }
    public const float Beat = 0.1f, Stride = 0.4f;

    /// <summary>What there is to tell somebody who has been out of the world since then: the weightiest things first picked, then put in order.</summary>
    public List<WorldEvent> Missed(Sojourn s, int most)
    {
        var home = B(s.At)?.Town ?? -1; float Tell(WorldEvent e) { var k = e.Weight; if (e.Town == home) k += 0.3f; foreach (var i in new[] { e.Who, e.Whom }) if (P(i) is { } q && !q.IsPlayer) { if (q.Rels.TryGetValue(You, out var r) && r.Met > 0) k += 0.25f + r.Like * 0.4f + r.Love; if (Player.Spouse == i || Player.Kids.Contains(i)) k += 3; } if (B(e.Place) is { } b && (b.Owner == You || b.Biz?.Owner == You)) k += 1.5f; return e.Kind switch { Ev.Shortage or Ev.Glut or Ev.Hired or Ev.History or Ev.TrainIn or Ev.Harvest => k - 0.35f, Ev.Wedding or Ev.Founding or Ev.Election or Ev.Landmark or Ev.Rich or Ev.Lamps or Ev.Paved => k + 0.25f, _ => k }; }
        var l = new List<(float k, WorldEvent e)>(); var perKind = new Dictionary<(Ev, int), int>(); for (var i = s.FirstEvent; i < Events.Count; i++) if (!string.IsNullOrEmpty(Events[i].Text)) l.Add((Tell(Events[i]), Events[i])); var take = new List<WorldEvent>();
        foreach (var (_, e) in l.OrderByDescending(x => x.k)) { var key = (e.Kind, e.Town); var n = perKind.GetValueOrDefault(key); if (n >= 3) continue; perKind[key] = n + 1; take.Add(e); if (take.Count >= most) break; } return take.OrderBy(e => e.Time).ToList();
    }
}
