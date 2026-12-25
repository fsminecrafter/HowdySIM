using System.Numerics;
using System.Text;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>What is kept about somebody the player has dealt with, or somebody a life has been written for.</summary>
public sealed class Tale
{
    public List<string> Facts = new(), Life = new(), Said = new(); // what is true of them, what has happened to them, and what has passed between them and the player
    public long Owed, Lent; public int OwedDay, Asked = -99, Touched = -99; public bool Sweet, Written;
}

/// <summary>Something that is going to happen, with real people behind it. It may still come to nothing.</summary>
public sealed class Fated
{
    public int Id, Day, Hour, Made, Town = -1, Place = -1, Who = -1, Whom = -1, Gang = -1, Road = -1; public string Kind = "", Why = "", State = "planned", Result = ""; public bool Heard, Warned; public List<int> Hands = new();
}

/// <summary>A stranger who has written ahead and will step off a later train.</summary>
public sealed class Newcomer { public int Town, Day, Age, Fate = -1; public bool Female; public string First, Last, Story, Quirk; public Trade Trade; }

/// <summary>What came of trying something: whether it was done, and a sentence about it. A refusal says why, so that something else can be tried.</summary>
public readonly record struct Deed(bool Ok, string Text)
{
    public static Deed Done(string s) => new(true, s); public static Deed No(string s) => new(false, s);
}

/// <summary>
/// The things a storyteller may set in motion. Each is asked for in words and checked here against the same rules
/// everybody lives by: a gang can only ride out if it has riders, a mayor can only spend what is in the treasury, and nobody
/// falls in love because a stranger said so.
/// </summary>
public sealed partial class World
{
    [System.Text.Json.Serialization.JsonPropertyName("Tales")] public Dictionary<int, Tale> Tales0 = new(); public List<Fated> Fates = new(); public List<Newcomer> Expected = new();
    public Dictionary<string, string> Notes = new(); public Dictionary<string, int> Turns = new(); // each desk's notebook, and the day it last sat down to something
    public Dictionary<int, double> Barred = new(); public Dictionary<int, int> Strikes = new();    // doors somebody has shut on purpose, and works that stand still until a day

    /// <summary>What is true of somebody and what has happened to them. That is the same whoever asks, so there is one book for it.</summary>
    public Tale LifeOf(int id) { var l = _seats[0].Tales; if (!l.TryGetValue(id, out var t)) l[id] = t = new Tale(); return t; }
    /// <summary>What has passed between somebody and the player being served.</summary>
    public Tale TaleOf(int id) { if (!Tales.TryGetValue(id, out var t)) Tales[id] = t = new Tale(); return t; }
    static void Keep(List<string> l, string s, int most) { s = s?.Trim(); if (string.IsNullOrEmpty(s)) return; if (s.Length > 240) s = s[..240]; l.Add(s); if (l.Count > most) l.RemoveRange(0, l.Count - most); }
    public void Lived(Person p, string s) => Keep(LifeOf(p.Id).Life, $"{Cal.Date(Day)}: {s}", 14);

    // ------------------------------------------------------------------ how two people stand

    public static readonly string[] BondNames = ["Nemesis", "Enemy", "Unfriendly", "Stranger", "Acquaintance", "Friend", "Good friend", "Like family"];
    /// <summary>Where somebody stands with the player, from -1 (nemesis) over 0 (stranger) to 1 (family).</summary>
    public float BondAt(Person q) { var r = q.With(You); return r.Like >= 0 ? Math.Clamp(r.Like * 0.85f + r.Trust * 0.15f, 0, 1) : r.Like; }
    /// <summary>The place on the ladder, 0 to 7, as an index into <see cref="BondNames"/>.</summary>
    public int BondStep(Person q) { var b = BondAt(q); return b switch { <= -0.75f => 0, <= -0.45f => 1, <= -0.12f => 2, < 0.08f => q.With(You).Met > 5 ? 4 : 3, < 0.3f => 4, < 0.55f => 5, < 0.82f => 6, _ => 7 }; }
    public bool Sweethearts(Person q) => Tales.TryGetValue(q.Id, out var t) && t.Sweet && q.Alive;
    public string BondName(Person q) => q.Spouse == You ? "Married" : Sweethearts(q) ? "Sweetheart" : BondNames[BondStep(q)];

    /// <summary>Agreeing to walk out together. Both must be grown, unattached and at least friends.</summary>
    public Deed Court(Person q)
    {
        var me = Player; if (q.Age(Day) < 18 || me.Age(Day) < 18) return Deed.No("Refused: this is only for grown people. Turn it aside kindly."); if (q.Spouse == You) return Deed.No("You are already married to them."); if (Sweethearts(q)) return Deed.No("You are sweethearts already."); if (q.Spouse >= 0 && P(q.Spouse) is { Alive: true } s) return Deed.No($"Refused: you are married to {s.Name}."); if (me.Spouse >= 0 && P(me.Spouse) is { Alive: true }) return Deed.No("Refused: they are married to somebody else.");
        if (q.Female == me.Female) return Deed.No("Refused: you do not feel that way about them."); var step = BondStep(q); if (step < 5) return Deed.No($"Refused: they are only {An(BondNames[step].ToLowerInvariant())} to you. It takes at least a friend."); if (q.With(You).Love < 0.12f && q.LikeOf(You) < 0.5f) return Deed.No("Refused: you like them, but no more than that yet. Let them court you a little first.");
        TaleOf(q.Id).Sweet = true; var r = q.With(You); r.Love = Math.Max(r.Love, 0.5f); Lived(q, $"began walking out with {me.Name}"); Me.Journal.Add($"{Cal.Date(Day)}: walking out with {q.Name}."); Toast($"You and {q.First} are sweethearts."); Gesture(q, Gest.Wave, 1); return Deed.Done("You are sweethearts now.");
    }
    public Deed Uncourt(Person q) { if (!Sweethearts(q)) return Deed.No("You are not sweethearts."); TaleOf(q.Id).Sweet = false; q.With(You).Love *= 0.4f; Lived(q, $"broke with {Player.Name}"); Toast($"{q.First} has broken with you."); return Deed.Done("It is over between you."); }

    // ------------------------------------------------------------------ borrowing

    /// <summary>What this person could spare for the player, in cents.</summary>
    public long CouldLend(Person q) => q.Age(Day) < 16 ? 0 : Math.Max(0, Math.Min(q.Money / 3, 5000) - OwedTo(q));
    public long OwedTo(Person q) => Tales.TryGetValue(q.Id, out var t) ? t.Owed : 0;
    public Deed Lend(Person q, long cents)
    {
        var t = TaleOf(q.Id); if (cents < 1) return Deed.No("Refused: name a sum in cents, above 0."); if (q.Age(Day) < 16) return Deed.No("Refused: you are a child and have no money to lend."); if (q.With(You).Like < -0.12f) return Deed.No("Refused: you do not lend to people you dislike."); if (t.Owed > 0 && Day - t.OwedDay > 8) return Deed.No($"Refused: they still owe you {Goods.Money(t.Owed)} from {Cal.Date(t.OwedDay)}.");
        var most = CouldLend(q); if (cents > most) return Deed.No(most <= 0 ? $"Refused: you have {Goods.Money(q.Money)} and cannot spare any." : $"Refused: you can spare {Goods.Money(most)} at the very most ({most} cents)."); q.Money -= cents; Player.Money += cents; if (t.Owed <= 0) t.OwedDay = Day; t.Owed += cents; t.Lent += cents; Toast($"{q.First} lends you {Goods.Money(cents)}."); Emit(Fxk.Coin, Player.X, Player.Y); Recollect(q, Dent.Loan, $"borrowed {Goods.Money(cents)} from @", 0.1f); Me.Journal.Add($"{Cal.Date(Day)}: borrowed {Goods.Money(cents)} from {q.Name}."); return Deed.Done($"You hand over {Goods.Money(cents)}. They owe you {Goods.Money(t.Owed)} in all.");
    }
    public Deed Repay(Person q, long cents)
    {
        var t = TaleOf(q.Id); if (t.Owed <= 0) return Deed.No("They owe you nothing."); var c = Math.Min(Math.Min(cents, t.Owed), Player.Money); if (c <= 0) return Deed.No("They have no money on them."); Player.Money -= c; q.Money += c; t.Owed -= c; var r = q.With(You); r.Trust = Math.Min(1, r.Trust + 0.06f); if (t.Owed <= 0) { r.Like = Math.Min(1, r.Like + 0.05f); Recollect(q, Dent.Repaid, "paid back all # owed @", 0.3f); } else Keep(t.Said, $"{Cal.Date(Day)}: they paid back {Goods.Money(c)}, {Goods.Money(t.Owed)} still owing", 14); Emit(Fxk.Coin, q.X, q.Y); return Deed.Done(t.Owed > 0 ? $"{Goods.Money(c)} back. {Goods.Money(t.Owed)} still to come." : "Paid in full.");
    }
    /// <summary>People remember what they are owed, and like it less every day past a fortnight.</summary>
    void DayDebts()
    {
        foreach (var _ in Everyone()) foreach (var (id, t) in Tales) if (t.Owed > 0 && P(id) is { } q) { if (!q.Alive) { t.Owed = 0; continue; } if (Day - t.OwedDay <= 12) continue; var r = q.With(You); r.Like = Math.Max(-1, r.Like - 0.02f - q.Greed * 0.02f); r.Trust = Math.Max(0, r.Trust - 0.04f); }
        foreach (var k in Barred.Where(x => x.Value < Time).Select(x => x.Key).ToList()) Barred.Remove(k); foreach (var k in Strikes.Where(x => x.Value < Day).Select(x => x.Key).ToList()) { Strikes.Remove(k); if (B(k) is { Biz: not null } b) Happen(Ev.Hired, $"The hands at {b.Biz.Name} have gone back to work.", 0.35f, b.Center.X, b.Center.Y, place: k, town: b.Town); }
    }

    // ------------------------------------------------------------------ errands somebody runs because the player asked

    /// <summary>Has somebody shut this place on purpose?</summary>
    public bool Shut(Building b) => Barred.TryGetValue(b.Id, out var until) && until > Time;
    bool MayShut(Person q, Building b) => b != null && (b.Owner == q.Id || q.Home == b.Id || q.Job == b.Id || b.Biz?.Owner == q.Id);

    static readonly string[] Errands = ["go_upstairs_and_come_back", "go_outside_and_come_back", "go_downstairs", "sit_down", "wait_here", "bar_the_door", "unbar_the_door", "go_home", "go_to_place", "travel_with_them", "stop_travelling_with_them"];
    public static IReadOnlyList<string> ErrandNames => Errands;
    /// <summary>Has somebody do a small thing they were asked to. It is walked, not wished: they go there on their own feet.</summary>
    public Deed Errand(Person q, string what, string place, float minutes)
    {
        if (!q.Alive || q.IsPlayer) return Deed.No("Refused: nobody is there to do it."); if (q.JailUntil > Time) return Deed.No("Refused: you are locked up."); if (q.Surrender > 0 || q.FoeUntil > Time) return Deed.No("Refused: not in the middle of trouble."); var b = B(q.In); minutes = Math.Clamp(minutes <= 0 ? 4 : minutes, 1, 60); if (Conv?.With == q.Id) { var may = Can(); if (!may.Ok) return may; _errand = (q.Id, what, place, minutes); return Deed.Done("Agreed. You will do it as soon as you have finished speaking."); } return Set(q, what, place, minutes);
        Deed Can() => what switch { "go_upstairs_and_come_back" when b == null || b.Spec.Levels < 2 => Deed.No("Refused: there is no upstairs here."), "bar_the_door" or "unbar_the_door" when !MayShut(q, b) => Deed.No("Refused: you neither live nor work here, so the doors are not yours to shut."), "go_downstairs" when q.Level == 0 => Deed.No("Refused: you are on the ground floor already."), "go_outside_and_come_back" when b == null => Deed.No("Refused: you are outside already."), "go_to_place" when PlaceCalled(place, q) == null => Deed.No($"Refused: there is no place called \"{place}\" nearby. Use look_up or businesses first."), "go_home" when B(q.Home) == null => Deed.No("Refused: you have no home to go to."), "travel_with_them" when q.Age(Day) < 18 || BondStep(q) < 5 && q.Gang < 0 => Deed.No("Refused: you do not go off with somebody who is not at least a friend."), _ => Array.IndexOf(Errands, what) >= 0 ? Deed.Done("") : Deed.No($"Refused: unknown errand. It must be one of {string.Join(", ", Errands)}.") };
    }
    void RunErrand() { if (_errand is not { } e || Conv is { } c && (c.Waiting || Time < c.SpokeAt + 2.5)) return; _errand = null; if (P(e.who) is { Alive: true } q) Set(q, e.what, e.place, e.minutes); }
    Deed Set(Person q, string what, string place, float minutes)
    {
        var b = B(q.In); void Off(string doing, params PlanStep[] s) { if (Conv?.With == q.Id) EndTalk(); AbortHauls(q); Do(q, doing, s); q.NextThink = Time; }
        PlanStep Back() => new(Step.Back) { A = You, Dur = 3, Text = R.Pick(new[] { "There. Done.", "Here I am again.", "Right. Where were we?" }) };
        switch (what)
        {
            case "go_upstairs_and_come_back": if (b == null || b.Spec.Levels < 2) return Deed.No("Refused: there is no upstairs here."); Off("going upstairs", new PlanStep(Step.Floor) { A = b.Id, B = q.Level + 1 < b.Spec.Levels ? q.Level + 1 : q.Level - 1 }, Wait(minutes), Back()); break;
            case "go_downstairs": if (b == null || q.Level == 0) return Deed.No("Refused: you are on the ground floor already."); Off("going downstairs", new PlanStep(Step.Floor) { A = b.Id, B = 0 }, Wait(minutes)); break;
            case "go_outside_and_come_back": if (b == null) return Deed.No("Refused: you are outside already."); Off("stepping outside", Go(b.Front), Wait(minutes), Back()); break;
            case "sit_down": if (b == null) Off("sitting down", Wait(minutes, Pose.Crouch)); else Off("sitting down", In(b.Id, Spot.Seat), Wait(minutes, Pose.Sit)); break;
            case "wait_here": Off("waiting as asked", Wait(minutes, Pose.Lean)); break;
            case "bar_the_door": if (!MayShut(q, b)) return Deed.No("Refused: you neither live nor work here, so the doors are not yours to shut."); Off("shutting the doors", new PlanStep(Step.Door) { A = b.Id, B = 1, Dur = MathF.Max(20, minutes) }, Back()); break;
            case "unbar_the_door": if (!MayShut(q, b)) return Deed.No("Refused: the doors are not yours to open."); if (!Shut(b)) return Deed.No("Refused: the door is not barred."); Off("opening the doors", new PlanStep(Step.Door) { A = b.Id }, Back()); break;
            case "go_home": if (B(q.Home) is not { } h) return Deed.No("Refused: you have no home to go to."); Off("going home", In(h.Id, Spot.Seat), Wait(minutes, Pose.Sit)); break;
            case "go_to_place": if (PlaceCalled(place, q) is not { } to) return Deed.No($"Refused: there is no place called \"{place}\" nearby."); Off($"going to {NameOf(to)}", In(to.Id, Spot.Customer), Wait(minutes)); break;
            case "travel_with_them": if (WithMe(q)) return Deed.No("Refused: you are already travelling with them."); if (Me.Crew.Count >= CrewMost) return Deed.No("Refused: they already have as much company as they can lead."); if (q.Age(Day) < 18 || BondStep(q) < 5 && q.Gang < 0 && Signed(q) == null) return Deed.No("Refused: you do not go off with somebody who is not at least a friend."); AbortHauls(q); q.Plan.Clear(); TakeAlong(q); Toast($"{q.First} is riding with you."); break;
            case "stop_travelling_with_them": if (!WithMe(q)) return Deed.No("Refused: you are not travelling with them."); PartWith(q); break;
            default: return Deed.No($"Refused: unknown errand. It must be one of {string.Join(", ", Errands)}.");
        }
        return Deed.Done("You are doing it.");
    }
    Building PlaceCalled(string s, Person q) { if (string.IsNullOrWhiteSpace(s)) return null; s = s.Trim(); Building best = null; var bd = 700f; foreach (var b in Buildings) if (b.Done && b.Biz != null && (b.Biz.Name.Contains(s, StringComparison.OrdinalIgnoreCase) || b.Spec.Name.Equals(s, StringComparison.OrdinalIgnoreCase) || b.Id.ToString() == s)) { var d = Vector2.Distance(b.Center, q.Pos); if (d < bd) { bd = d; best = b; } } return best; }

    int FloorStep(Person p, PlanStep s) { var b = B(s.A); if (b == null || p.In != b.Id && p.In >= 0 || s.T > 90) return -1; if (p.Level == s.B && s.C == 1) return 1; var pl = PlanOf(b); SpotItem to = null; var near = 1e9f; foreach (var x in pl.Spots) if (x.Level == s.B && x.V > 0.5f) { var d = Vector2.Distance(new(x.U, x.V), new(Layout.StairU, s.B > 0 ? pl.Head : pl.Foot)) + (x.Kind is Spot.Stand or Spot.Seat ? 0 : 3); if (d < near) { near = d; to = x; } } var at = to == null ? p.Pos : b.ToWorld(to.U, to.V); var r = Travel(p, b.Id, s.B, at, false); if (p.Level == s.B && r != 0) { s.C = 1; p.Pose = Pose.Stand; return 1; } return r < 0 ? -1 : 0; }
    int DoorStep(Person p, PlanStep s)
    {
        var b = B(s.A); if (b == null || s.T > 90 && s.C == 0) return -1; if (s.C == 0) { var r = Travel(p, b.Id, 0, b.DoorIn, false); if (r <= 0) return r; s.C = 1; s.T = 0; p.Dir = b.DirOf(0, -1); p.Pose = Pose.Knock; } if (s.T < 2) return 0; p.Pose = Pose.Stand; Emit(Fxk.Door, b.DoorOut.X, b.DoorOut.Y);
        if (s.B == 1) { Barred[b.Id] = Time + s.Dur; foreach (var q in PeopleNear(b.Center.X, b.Center.Y, 16)) if (q.In == b.Id && !q.IsPlayer && q != p && q.Alive && q.Home != b.Id && q.Job != b.Id && q.Plan.Count > 0 && q.Plan[0].K is not (Step.Attack or Step.Rob or Step.RobShop or Step.Arrest) && q.JailUntil < Time) { AbortHauls(q); q.Plan.Clear(); q.NextThink = Time + 0.5; } Toast($"{p.First} has barred the door of {NameOf(b)}."); } else { Barred.Remove(b.Id); Toast($"{p.First} has opened the door of {NameOf(b)}."); } return 1;
    }
    int BackStep(Person p, PlanStep s) { var o = P(s.A); if (o is not { Alive: true } || s.T > 60 || Vector2.Distance(o.Pos, p.Pos) > 90) return 1; if (s.C == 0) { if (o.In != p.In || o.Level != p.Level || Vector2.Distance(o.Pos, p.Pos) > 2) { var r = Travel(p, o.In, o.Level, o.Pos, false); return r < 0 ? 1 : 0; } s.C = 1; s.T = 0; if (s.Text != null) Say(p, s.Text, 4); } p.Pose = Pose.Talk; p.Dir = MathF.Atan2(o.Y - p.Y, o.X - p.X); return s.T > s.Dur ? 1 : 0; }

    public Deed HandOver(Person q, G g, int n) { if (n < 1 || (int)g >= Goods.N) return Deed.No("Refused: say what and how many."); if (q.Inv[(int)g] < n) return Deed.No($"Refused: you carry {q.Inv[(int)g]} {Goods.Name(g).ToLowerInvariant()}. What you carry: {Carried(q)}."); if (q.With(You).Like < 0.08f && q.With(You).Fear < 0.6f) return Deed.No("Refused: you do not give your things to somebody you hardly know."); if (g == q.Weapon) return Deed.No("Refused: that is the gun you rely on."); if (Room(g) < n) return Deed.No($"Refused: {Player.First} cannot carry that. {NoRoom(g)}"); n = Math.Min(n, 5); Move(q.Inv, Player.Inv, g, n); Toast($"{q.First} gives you {n} {Goods.Name(g).ToLowerInvariant()}."); Keep(TaleOf(q.Id).Said, $"{Cal.Date(Day)}: you gave them {n} {Goods.Name(g).ToLowerInvariant()}", 14); return Deed.Done("Handed over."); }
    public string Carried(Person q) { var l = new List<string>(); for (var i = 0; i < Goods.N; i++) if (q.Inv[i] > 0) l.Add($"{q.Inv[i]} {Goods.Name((G)i).ToLowerInvariant()}"); return l.Count == 0 ? "nothing" : string.Join(", ", l); }

    // ------------------------------------------------------------------ what is going to happen

    public static readonly string[] FateKinds = ["robbery", "ambush", "protection", "dance", "speech", "collection", "strike", "duel", "posse", "newcomer"];
    /// <summary>Plans something for a later day. The people who are to do it must exist today.</summary>
    public Deed Plan(Fated f)
    {
        f.Kind = (f.Kind ?? "").Trim().ToLowerInvariant(); if (Array.IndexOf(FateKinds, f.Kind) < 0) return Deed.No($"Refused: kind must be one of {string.Join(", ", FateKinds)}."); if (f.Day <= Day) return Deed.No($"Refused: today is day {Day}. Plan for a later day."); if (f.Day > Day + 24) return Deed.No("Refused: no more than 24 days ahead."); if (Fates.Count(x => x.State == "planned") >= 14) return Deed.No("Refused: there are 14 things planned already. Let some of them happen first."); if (Fates.Exists(x => x.State == "planned" && x.Kind == f.Kind && x.Town == f.Town && x.Place == f.Place && x.Gang == f.Gang && x.Who == f.Who && Math.Abs(x.Day - f.Day) < 3)) return Deed.No("Refused: the same thing is planned already.");
        f.Hour = Math.Clamp(f.Hour, 0, 23); var place = B(f.Place); var gang = (uint)f.Gang < (uint)Gangs.Count ? Gangs[f.Gang] : null; if (place != null) f.Town = place.Town; if (f.Kind == "duel" && P(f.Who) is { } rash) f.Town = rash.Town; if (T(f.Town) == null && f.Kind is not "ambush") return Deed.No("Refused: that needs a town id.");
        switch (f.Kind)
        {
            case "robbery": if (gang == null || gang.Broken) return Deed.No("Refused: a robbery needs the id of a gang that still rides. See gangs."); if (place?.Biz == null || place.Biz.Closed || place.Kind is not (BKind.Bank or BKind.Store or BKind.Saloon or BKind.Hotel or BKind.Gunsmith)) return Deed.No("Refused: it needs the id of an open bank, store, saloon, hotel or gunsmith. See businesses."); if (Riders(gang).Count < 2) return Deed.No($"Refused: {gang.Name} has fewer than two riders fit to go."); if (f.Hour == 0) f.Hour = 14; gang.NextJobDay = Math.Max(gang.NextJobDay, f.Day + 2); break;
            case "protection": if (gang == null || gang.Broken) return Deed.No("Refused: it needs the id of a gang that still rides."); if (place?.Biz == null || place.Biz.Closed) return Deed.No("Refused: it needs the id of an open business."); if (f.Hour == 0) f.Hour = 14; gang.NextJobDay = Math.Max(gang.NextJobDay, f.Day + 1); break;
            case "ambush": if (gang == null || gang.Broken) return Deed.No("Refused: it needs the id of a gang that still rides."); if ((uint)f.Road >= (uint)Roads.Count) return Deed.No("Refused: it needs a road id."); if (Riders(gang).Count < 2) return Deed.No($"Refused: {gang.Name} has fewer than two riders fit to go."); if (f.Hour == 0) f.Hour = 10; gang.NextJobDay = Math.Max(gang.NextJobDay, f.Day + 2); break;
            case "dance": place ??= Find(f.Town, BKind.Saloon) ?? Find(f.Town, BKind.Hotel) ?? Find(f.Town, BKind.Church); if (place == null) return Deed.No("Refused: that town has no saloon, hotel or church to dance in."); f.Place = place.Id; f.Hour = 19; break;
            case "speech": if (P(T(f.Town).Mayor) is not { Alive: true }) return Deed.No("Refused: that town has no mayor to speak."); f.Who = T(f.Town).Mayor; if (f.Hour is < 9 or > 19) f.Hour = 17; break;
            case "collection": place = Find(f.Town, BKind.Church); if (place == null) return Deed.No("Refused: that town has no church."); f.Place = place.Id; while (!Cal.IsSunday(f.Day)) f.Day++; f.Hour = 10; if (P(f.Whom) is not { Alive: true }) return Deed.No("Refused: say who the money is for, by person id (whom)."); break;
            case "strike": if (place?.Biz == null || place.Biz.Closed || place.Biz.Slots.Count(s => P(s.Worker) is { Alive: true }) < 2) return Deed.No("Refused: it needs the id of an open business with at least two hands."); if (place.Biz.Owner == -1) return Deed.No("Refused: the town's own offices do not strike."); f.Hour = 7; break;
            case "duel": if (P(f.Who) is not { Alive: true } a || P(f.Whom) is not { Alive: true } c || a == c) return Deed.No("Refused: it needs two living people (who and whom)."); if (a.IsPlayer || c.IsPlayer) return Deed.No("Refused: the player cannot be made to fight."); if (a.Age(Day) < 18 || c.Age(Day) < 18) return Deed.No("Refused: both must be grown."); if (a.LikeOf(c.Id) > -0.25f) return Deed.No($"Refused: {a.Name} has nothing against {c.Name} (feeling {a.LikeOf(c.Id):0.0}, it takes -0.3 or worse). Use fall_out first."); if (!Goods.IsGun(a.Weapon)) return Deed.No($"Refused: {a.Name} owns no gun."); f.Town = a.Town; if (f.Hour is < 9 or > 20) f.Hour = 12; break;
            case "posse": if (gang == null || gang.Broken) return Deed.No("Refused: it needs the id of a gang."); if (Find(f.Town, BKind.Sheriff) == null) return Deed.No("Refused: that town has no sheriff."); if (!People.Exists(p => p.Alive && p.Gang == gang.Id && p.Bounty > 0)) return Deed.No("Refused: nobody in that gang is wanted for anything."); if (f.Hour is < 6 or > 16) f.Hour = 8; break;
            case "newcomer": if (StopB.Count == 0) return Deed.No("Refused: there is no railroad."); break;
        }
        f.Id = Fates.Count == 0 ? 1 : Fates[^1].Id + 1; f.Made = Day; f.State = "planned"; Fates.Add(f); if (Fates.Count > 60) Fates.RemoveAll(x => x.State != "planned" && Fates.Count > 40 && x.Day < Day - 20); return Deed.Done($"Planned as number {f.Id} for day {f.Day} ({Cal.Date(f.Day)}) at {f.Hour}:00.");
    }
    public Deed Unplan(int id) { var f = Fates.Find(x => x.Id == id); if (f == null) return Deed.No("Refused: no such plan."); if (f.State != "planned") return Deed.No($"Refused: that is over ({f.State})."); f.State = "called off"; Expected.RemoveAll(n => n.Fate == id); return Deed.Done("Called off."); }
    public Deed Expect(Newcomer n)
    {
        if (T(n.Town) == null) return Deed.No("Refused: unknown town id."); if (StopB.Count == 0) return Deed.No("Refused: there is no railroad."); if (Expected.Count >= 6) return Deed.No("Refused: six people are expected already."); n.Age = Math.Clamp(n.Age, 17, 70); if (n.Day <= Day) n.Day = Day + 1; if (string.IsNullOrWhiteSpace(n.First) || string.IsNullOrWhiteSpace(n.Last)) return Deed.No("Refused: they need a first and a last name."); if (People.Exists(p => p.Alive && p.First == n.First && p.Last == n.Last)) return Deed.No("Refused: somebody of that name lives here already."); if (n.Trade is Trade.Outlaw or Trade.Mayor or Trade.Lawman or Trade.Count) return Deed.No("Refused: they must come with an ordinary trade.");
        var f = new Fated { Kind = "newcomer", Town = n.Town, Day = n.Day, Why = $"{n.First} {n.Last}, {Specs.TradeName(n.Trade)}" }; var r = Plan(f); if (!r.Ok) return r; n.Fate = f.Id; Expected.Add(n); return Deed.Done($"{n.First} {n.Last} will come on the first train from day {n.Day}.");
    }

    List<Person> Riders(Gang g) => People.FindAll(p => p.Alive && p.Gang == g.Id && !p.IsPlayer && p.JailUntil < Time && p.Captor < 0 && p.Health > 55 && p.Food > 0.12f && Goods.IsGun(p.Weapon));

    /// <summary>Every hour: whatever was planned for now begins, with whoever is there to do it.</summary>
    void HourFate(int hour)
    {
        foreach (var f in Fates)
        {
            if (f.State != "planned") continue; if (!f.Heard && f.Kind is "robbery" or "protection" or "posse" or "strike" or "duel" && f.Day - Day <= 1 && hour is 11 or 18) Whisper(f); if (f.Kind == "newcomer") { if (f.Day < Day - 6) { f.State = "failed"; f.Result = "never came"; Expected.RemoveAll(n => n.Fate == f.Id); } continue; }
            if (Day < f.Day || Day == f.Day && hour < f.Hour) continue; if (Day > f.Day + 1) { f.State = "failed"; f.Result = "the time went by and nobody was there to do it"; continue; } var why = Begin(f); if (why == null) { f.State = "happened"; continue; } f.Result = why; if (Day > f.Day || hour >= Math.Min(22, f.Hour + 4)) f.State = "failed";
        }
    }

    /// <summary>Secrets leak. The day before, a couple of people in town have noticed something, and what they know can be asked about.</summary>
    void Whisper(Fated f)
    {
        f.Heard = true; var b = B(f.Place); var t = T(f.Town); if (t == null) return; var text = f.Kind switch { "robbery" => $"Hard-looking strangers have been asking what hours {b?.Biz?.Name ?? "the bank"} in {t.Name} keeps.", "protection" => $"Somebody has been telling {b?.Biz?.Name ?? "a shopkeeper"} in {t.Name} how easily a place burns.", "posse" => $"The law in {t.Name} is looking for riders to go after {Gangs[f.Gang].Name}.", "strike" => $"The hands at {b?.Biz?.Name} are talking about laying down their tools.", "duel" => $"{P(f.Who)?.Name} has sworn to settle things with {P(f.Whom)?.Name} before long.", _ => null }; if (text == null) return;
        var at = b?.Center ?? new Vector2(t.CX, t.CY); var e = Happen(f.Kind == "posse" ? Ev.Bounty : Ev.Gang, text, 0.42f, at.X, at.Y, f.Kind == "duel" ? f.Who : -1, f.Kind == "duel" ? f.Whom : -1, f.Place, f.Town); var n = 0; foreach (var p in People) if (p.Alive && !p.IsPlayer && p.Town == f.Town && p.Gang < 0 && p.Adult(Day) && (p.Job == f.Place || R.Chance(0.05f)) && n++ < 4) Learn(p, e, 0.2f); f.Hands.Add(e.Id);
    }
    /// <summary>The robbery, if any, that the player has got wind of and could still warn this town's law about.</summary>
    public Fated Tip(Town t) { if (t == null) return null; foreach (var f in Fates) if (f.State == "planned" && !f.Warned && f.Kind is "robbery" or "protection" && f.Town == t.Id && f.Hands.Count > 0 && Player.Knows.Contains(f.Hands[0])) return f; return null; }

    /// <summary>Starts it. Null means it is under way, otherwise what stood in the way.</summary>
    string Begin(Fated f)
    {
        var b = B(f.Place); var t = T(f.Town); var gang = (uint)f.Gang < (uint)Gangs.Count ? Gangs[f.Gang] : null; bool Free(Person p) => p.Alive && !p.IsPlayer && p.JailUntil < Time && p.Captor < 0 && p.FoeUntil < Time && p.Surrender <= 0 && !Engaged(p.Id) && p.Health > 40 && !(p.Plan.Count > 0 && p.Plan[0].K is Step.Attack or Step.Rob or Step.RobShop or Step.Arrest or Step.Escort or Step.BoardTrain) && p.Driving < 0;
        switch (f.Kind)
        {
            case "robbery": case "protection":
            {
                if (gang == null || gang.Broken) return "the gang is finished"; if (b?.Biz == null || b.Biz.Closed || !b.Done) return "the place is no longer open for business"; if (!OpenNow(b)) return "the doors were shut"; var l = Riders(gang).Where(Free).OrderBy(p => p.Id == gang.Leader ? 1 : 0).ToList(); if (l.Count < 2) return "too few riders were fit to go"; var hd = B(gang.Hideout); l = l.Take(f.Kind == "robbery" ? 4 : 2).ToList(); f.Hands.AddRange(l.Select(p => p.Id));
                foreach (var p in l) Do(p, f.Kind == "robbery" ? $"riding on {t?.Name}" : "collecting protection", In(b.Id, Spot.Customer), p == l[0] ? new PlanStep(f.Kind == "robbery" ? Step.RobShop : Step.Extort) { A = b.Id } : Wait(9, f.Kind == "robbery" ? Pose.Aim : Pose.Stand), In(hd.Id, Spot.Stand, -1, true), Wait(60, Pose.Sit)); gang.Heat += 0.4f; gang.NextJobDay = Math.Max(gang.NextJobDay, Day + 3);
                if (f.Warned) foreach (var p in People) if (p.Alive && p.Town == b.Town && IsLaw(p) && !p.IsPlayer && Free(p)) { Do(p, $"watching over {b.Biz.Name}", In(b.Id, Spot.Stand), Wait(150, Pose.Lean)); p.Duty = true; } f.Result = $"{l.Count} riders set out"; return null;
            }
            case "ambush": { if (gang == null || gang.Broken) return "the gang is finished"; var l = Riders(gang).Where(Free).Take(4).ToList(); if (l.Count < 2) return "too few riders were fit to go"; var r = Roads[f.Road]; var at = r.P(r.N / 2); var hd = B(gang.Hideout); l.RemoveAll(p => !Packed(p, hd)); if (l.Count < 2) return "there was nothing left to eat at the hideout"; foreach (var p in l) { var q = at + new Vector2(R.F(-9, 9), R.F(-9, 9)); Do(p, "lying in ambush", Go(q), new PlanStep(Step.Wait) { Dur = 240, Pose = Pose.Crouch, Text = "ambush" }, In(hd.Id, Spot.Stand), Wait(30, Pose.Sit)); } gang.NextJobDay = Math.Max(gang.NextJobDay, Day + 3); f.Result = $"{l.Count} riders lie in wait by {r.Name}"; return null; }
            case "dance":
            {
                if (b == null || !b.Done) return "the place has gone"; if (t.Fear > 0.75f) return "people were too frightened to come out"; var n = 0; foreach (var p in People) if (p.Town == f.Town && Free(p) && p.Age(Day) >= 6 && p.Gang < 0 && p.Food > 0.25f && p.Rest > 0.2f && !(p.Plan.Count > 0 && p.Plan[0].K is Step.Work && p.Job != b.Id) && Vector2.Distance(p.Pos, b.Center) < 260 && n < 26 && R.Chance(0.35f + p.Social * 0.5f)) { AbortHauls(p); var i = n++; Do(p, $"dancing at {NameOf(b)}", In(b.Id, i % 4 == 3 ? Spot.Seat : Spot.Stand), Wait(R.F(25, 50), i % 4 == 3 ? Pose.Sit : Pose.Dance), Wait(R.F(6, 14), Pose.Drink), Wait(R.F(20, 60), Pose.Dance)); p.Fun = 1; p.Company = 1; }
                if (n < 4) return "hardly anybody came"; Happen(Ev.Trade, $"There is a dance at {NameOf(b)} in {t.Name} tonight. {(f.Why == "" ? "" : f.Why)}".Trim(), 0.35f, b.Center.X, b.Center.Y, place: b.Id, town: t.Id); foreach (var _ in Everyone()) if (TownAt(Player.X, Player.Y) == t) Toast($"There is music at {NameOf(b)} tonight."); f.Result = $"{n} people danced"; return null;
            }
            case "speech":
            {
                if (P(t.Mayor) is not { } m || !Free(m)) return "the mayor could not come"; var hall = Find(t.Id, BKind.TownHall) ?? Find(t.Id, BKind.Church) ?? Find(t.Id, BKind.Store); var at = hall?.Front ?? new(t.CX, t.CY); Do(m, "making a speech", Go(at), Wait(45, Pose.Wave)); var n = 0; foreach (var p in People) if (p != m && p.Town == t.Id && Free(p) && p.Adult(Day) && p.In < 0 && p.Gang < 0 && Vector2.Distance(p.Pos, at) < 90 && n < 16) { var a = R.F(0, MathF.Tau); n++; Do(p, "listening to the mayor", Go(at + new Vector2(MathF.Cos(a), MathF.Sin(a)) * R.F(3, 7)), Wait(R.F(25, 40))); p.With(m.Id).Like = Math.Clamp(p.LikeOf(m.Id) + Suits(p, m) * 0.12f, -1, 1); }
                Happen(Ev.Election, $"{m.Name}, mayor of {t.Name}, spoke to {(n == 0 ? "an empty street" : n + " people")}. {f.Why}".Trim(), 0.35f, at.X, at.Y, m.Id, town: t.Id); Say(m, f.Why is { Length: > 0 and < 90 } ? f.Why : "Friends! Neighbours! Hear me out!", 9); f.Result = $"{n} people listened"; return null;
            }
            case "collection": { if (P(f.Whom) is not { Alive: true } w) return "the one it was for is gone"; long sum = 0; var n = 0; foreach (var p in People) if (p.Alive && !p.IsPlayer && p.Town == t.Id && p != w && p.Adult(Day) && p.Pious > 0.4f && p.Money > 200) { var c = (long)(5 + p.Kind * 25 * MathF.Min(4, p.Money / 2000f)); c = Math.Min(c, p.Money / 10); p.Money -= c; sum += c; n++; } if (n == 0) return "nobody had anything to give"; w.Money += sum; Happen(Ev.Trade, $"The congregation in {t.Name} collected {Goods.Money(sum)} for {w.Name}. {f.Why}".Trim(), 0.35f, b.Center.X, b.Center.Y, w.Id, place: b.Id, town: t.Id); Lived(w, $"was given {Goods.Money(sum)} by the congregation"); f.Result = $"{Goods.Money(sum)} from {n} people"; return null; }
            case "strike": { if (b?.Biz == null || b.Biz.Closed) return "the place has closed"; var n = b.Biz.Slots.Count(s => P(s.Worker) is { Alive: true }); if (n < 2) return "there were not enough hands"; Strikes[b.Id] = Day + 3; foreach (var s in b.Biz.Slots) if (P(s.Worker) is { Alive: true } p && p.Id != b.Biz.Owner) { AbortHauls(p); if (Free(p)) p.Plan.Clear(); } Happen(Ev.Hired, $"The hands at {b.Biz.Name} have laid down their tools. {f.Why}".Trim(), 0.6f, b.Center.X, b.Center.Y, place: b.Id, town: b.Town); f.Result = $"{n} hands stopped work"; return null; }
            case "duel": { if (P(f.Who) is not { } a || P(f.Whom) is not { } c || !Free(a) || !Free(c)) return "one of the two could not be found"; if (!Goods.IsGun(a.Weapon)) return "he had no gun"; Happen(Ev.Fight, $"{a.Name} has gone looking for {c.Name} in {t.Name}. {f.Why}".Trim(), 0.55f, a.X, a.Y, a.Id, c.Id, town: t.Id); Say(a, $"{c.Last}! You and me, right now!", 6); _aggressor.Add(a.Id); Do(a, $"calling out {c.Name}", new PlanStep(Step.Attack) { A = c.Id }); f.Result = "it came to shooting"; return null; }
            case "posse":
            {
                if (gang == null || gang.Broken) return "the gang is finished already"; var marks = People.FindAll(p => p.Alive && p.Gang == gang.Id && p.Bounty > 0 && p.JailUntil < Time && !p.IsPlayer); if (marks.Count == 0) return "nobody in the gang is wanted any more"; var l = People.FindAll(p => p.Town == t.Id && Free(p) && p.Adult(Day) && p.Gang < 0 && p.Bounty <= 0 && Goods.IsGun(p.Weapon) && Rounds(p) > 3 && (IsLaw(p) || p.Brave > 0.62f) && p.Pose != Pose.Sleep).OrderByDescending(p => IsLaw(p) ? 2 : p.Brave).Take(6).ToList(); if (l.Count < 3) return "too few were willing to ride";
                foreach (var p in l) { AbortHauls(p); p.Deputy = true; p.DutyUntil = Day + 1; Do(p, "riding with the posse", new PlanStep(Step.Arrest) { A = marks[R.I(marks.Count)].Id }); } Happen(Ev.Bounty, $"{l.Count} riders have left {t.Name} to bring in {gang.Name}.", 0.6f, t.CX, t.CY, l[0].Id, town: t.Id); f.Result = $"{l.Count} rode out"; return null;
            }
        }
        return "nobody knew what to do";
    }

    /// <summary>On strike, people stand outside in the daytime instead of going in. An owner who raises the pay has them back sooner.</summary>
    bool Picket(Person p, Building job)
    {
        if (!Strikes.TryGetValue(job.Id, out var until) || until < Day || job.Biz.Owner == p.Id) return false; if (Hour is < 7 or > 18) return false;
        if (P(job.Biz.Owner) is { Alive: true, IsPlayer: false } o && job.Biz.Till > 6000 && R.Chance(0.004f + o.Kind * 0.01f)) { foreach (var s in job.Biz.Slots) s.Wage += Math.Max(5, s.Wage / 10); Strikes.Remove(job.Id); Happen(Ev.Hired, $"{o.Name} has given way: a tenth more pay for the hands at {job.Biz.Name}.", 0.5f, job.Center.X, job.Center.Y, o.Id, place: job.Id, town: job.Town); return false; }
        var a = R.F(-6, 6); Do(p, "standing out on strike", Go(job.Front + new Vector2(a, R.F(-1.5f, 1.5f))), Wait(R.F(40, 90), R.Chance(0.2f) ? Pose.Wave : Pose.Stand)); return true;
    }

    // ------------------------------------------------------------------ lives

    Deed Grown(Person p, bool changes = true) => p is not { Alive: true } ? Deed.No("Refused: nobody living has that id.") : p.IsPlayer ? Deed.No("Refused: that is the player. Only the player decides about them.") : p.Age(Day) < 16 ? Deed.No($"Refused: {p.Name} is {p.Age(Day)} years old.") : changes && (p.JailUntil > Time) ? Deed.No($"Refused: {p.Name} is in jail.") : Deed.Done("");
    Deed Changed(Person p, string text, string why) { var t = LifeOf(p.Id); t.Touched = Day; Lived(p, text + (string.IsNullOrWhiteSpace(why) ? "" : $" ({why.Trim().TrimEnd('.')})")); return Deed.Done($"{p.Name} {text}."); }
    public Deed QuitWork(Person p, string why) { var g = Grown(p); if (!g.Ok) return g; if (SlotOf(p) is not { } s || B(p.Job) is not { } b) return Deed.No($"Refused: {p.Name} has no job."); if (b.Biz.Owner == p.Id) return Deed.No($"Refused: {p.Name} owns the place."); if (s.Trade == Trade.Mayor) T(b.Town).Mayor = -1; AbortHauls(p); Quit(p); p.DaysJobless = 0; Happen(Ev.Hired, $"{p.Name} has left {b.Biz.Name}.{Because(why)}", 0.25f, b.Center.X, b.Center.Y, p.Id, place: b.Id, town: b.Town); return Changed(p, $"left the job at {b.Biz.Name}", why); }
    static string Because(string why) => string.IsNullOrWhiteSpace(why) ? "" : " " + char.ToUpperInvariant(why.Trim()[0]) + why.Trim()[1..].TrimEnd('.') + ".";
    public Deed TakeWork(Person p, Building b, string why)
    {
        var g = Grown(p); if (!g.Ok) return g; if (b?.Biz == null || b.Biz.Closed || !b.Done) return Deed.No("Refused: that is not an open business."); if (p.Gang >= 0) return Deed.No($"Refused: {p.Name} rides with a gang. Use leave_gang first."); if (OwnsOpenBiz(p)) return Deed.No($"Refused: {p.Name} runs a business of their own."); if (p.Job == b.Id) return Deed.No("Refused: they work there already."); Slot best = null; foreach (var s in b.Biz.Slots) if (s.Worker < 0 && p.Skill[(int)s.Trade] >= s.MinSkill * 0.8f && !(s.Trade == Trade.Lawman && (p.Honest < 0.35f || p.Bounty > 0))) { best = s; break; }
        if (best == null) return Deed.No(b.Biz.Slots.Exists(s => s.Worker < 0) ? $"Refused: {p.Name} is not skilled enough for the open place there." : $"Refused: {b.Biz.Name} has no open place."); if (p.Town != b.Town) { var m = MoveTown(p, T(b.Town), null); if (!m.Ok) return m; } AbortHauls(p); Hire(b, best, p); Happen(Ev.Hired, $"{p.Name} has started as {Specs.TradeName(best.Trade)} at {b.Biz.Name}.", 0.25f, b.Center.X, b.Center.Y, p.Id, place: b.Id, town: b.Town); return Changed(p, $"started as {Specs.TradeName(best.Trade)} at {b.Biz.Name}", why);
    }
    static bool Kin(Person a, Person b) => a.Mother >= 0 && a.Mother == b.Mother || a.Father >= 0 && a.Father == b.Father || a.Mother == b.Id || a.Father == b.Id || b.Mother == a.Id || b.Father == a.Id;
    public Deed Marry(Person a, Person b)
    {
        foreach (var p in new[] { a, b }) { var g = Grown(p); if (!g.Ok) return g; if (p.Age(Day) < 18) return Deed.No($"Refused: {p.Name} is {p.Age(Day)}. Both must be 18."); if (P(p.Spouse) is { Alive: true } s) return Deed.No($"Refused: {p.Name} is married to {s.Name}."); if (Sweethearts(p)) return Deed.No($"Refused: {p.Name} is walking out with the player."); } if (a == b || Kin(a, b)) return Deed.No("Refused: they are close kin."); if (a.Town != b.Town) return Deed.No("Refused: they live in different towns."); float x = a.With(b.Id).Love, y = b.With(a.Id).Love; if (x < 0.35f || y < 0.35f) return Deed.No($"Refused: they are not in love enough yet (love {x:0.0} and {y:0.0}, both must reach 0.35). Use bring_together on several days first."); Wed(a, b); LifeOf(b.Id).Touched = Day; Lived(b, $"married {a.Name}"); return Changed(a, $"married {b.First}", null);
    }
    public Deed BringTogether(Person a, Person b, string why) { foreach (var p in new[] { a, b }) { var g = Grown(p); if (!g.Ok) return g; } if (a == b) return Deed.No("Refused: that is one person."); if (Turned(a, b)) return Deed.No("Refused: something has already passed between those two today. Try again another day."); var love = a.Age(Day) >= 18 && b.Age(Day) >= 18 && !Kin(a, b) && a.Spouse < 0 && b.Spouse < 0 && !Sweethearts(a) && !Sweethearts(b) && Math.Abs(a.Age(Day) - b.Age(Day)) < 20; foreach (var (x, y) in new[] { (a, b), (b, a) }) { var r = x.With(y.Id); r.Like = Math.Min(1, r.Like + 0.2f); r.Trust = Math.Min(1, r.Trust + 0.08f); if (love) r.Love = Math.Min(1, r.Love + 0.15f); r.Met++; r.LastDay = Day; } if (Vector2.Distance(a.Pos, b.Pos) < 200 && a.Plan.Count == 0) Do(a, $"calling on {b.Name}", new PlanStep(Step.Talk) { A = b.Id, Dur = 20 }); Lived(b, $"grew closer to {a.Name}{Because2(why)}"); return Changed(a, $"grew closer to {b.Name}", why); }
    static string Because2(string why) => string.IsNullOrWhiteSpace(why) ? "" : $" ({why.Trim().TrimEnd('.')})";
    public Deed FallOut(Person a, Person b, string why) { foreach (var p in new[] { a, b }) { var g = Grown(p); if (!g.Ok) return g; } if (a == b) return Deed.No("Refused: that is one person."); if (Turned(a, b)) return Deed.No("Refused: something has already passed between those two today. Try again another day."); foreach (var (x, y) in new[] { (a, b), (b, a) }) { var r = x.With(y.Id); r.Like = Math.Max(-1, r.Like - 0.3f); r.Love = Math.Max(0, r.Love - 0.2f); r.LastDay = Day; } Happen(Ev.Fight, $"{a.Name} and {b.Name} have fallen out.{Because(why)}", 0.25f, a.X, a.Y, a.Id, b.Id, town: a.Town); Lived(b, $"fell out with {a.Name}{Because2(why)}"); return Changed(a, $"fell out with {b.Name}", why); }
    [JsonIgnore] readonly Dictionary<(int, int), int> _turned = new(); bool Turned(Person a, Person b) { var k = (Math.Min(a.Id, b.Id), Math.Max(a.Id, b.Id)); if (_turned.GetValueOrDefault(k, -1) == Day) return true; _turned[k] = Day; return false; }
    public Deed MoveTown(Person p, Town t, string why) { var g = Grown(p); if (!g.Ok) return g; if (t == null) return Deed.No("Refused: unknown town id."); if (p.Town == t.Id) return Deed.No("Refused: they live there already."); if (p.Gang >= 0) return Deed.No("Refused: they live at the gang's hideout."); if (OwnsOpenBiz(p)) return Deed.No($"Refused: {p.Name} has a business to run."); AbortHauls(p); foreach (var id in Family(p)) if (P(id) is { Alive: true, IsPlayer: false } q) { if (q.Job >= 0) Quit(q); if (B(q.Home) is { } h) h.Folk.Remove(q.Id); q.Home = -1; q.Town = t.Id; q.DaysJobless = 0; if (Conv?.With != q.Id) Do(q, $"moving to {t.Name}", Go(new(t.CX + R.F(-10, 10), t.CY + R.F(-4, 4)))); } return Changed(p, $"moved to {t.Name}", why); }
    public Deed TakeToTheRoad(Person p, Gang g, string why) { var d = Grown(p); if (!d.Ok) return d; if (g == null || g.Broken) return Deed.No("Refused: no such gang."); if (p.Gang >= 0) return Deed.No("Refused: they ride with a gang already."); if (IsLaw(p)) return Deed.No("Refused: they wear a badge."); if (OwnsOpenBiz(p)) return Deed.No("Refused: they have a business to run."); if (p.Honest > 0.5f && p.Money > 1500) return Deed.No($"Refused: {p.Name} is honest ({p.Honest:0.0}) and not desperate. It takes somebody crooked or broke."); if (p.Age(Day) is < 18 or > 60) return Deed.No("Refused: not at that age."); JoinGang(p, g); return Changed(p, $"rode off to join {g.Name}", why); }
    public Deed LeaveTheRoad(Person p, string why) { var d = Grown(p); if (!d.Ok) return d; if (p.Gang < 0) return Deed.No("Refused: they ride with no gang."); var g = Gangs[p.Gang]; if (g.Leader == p.Id) return Deed.No("Refused: they lead it."); B(g.Hideout)?.Folk.Remove(p.Id); p.Gang = -1; p.Home = -1; p.Plan.Clear(); if (T(p.Town) == null) p.Town = NearestTown(p.X, p.Y, out _).Id; foreach (var q in People) if (q.Alive && q.Gang == g.Id) q.With(p.Id).Like = Math.Max(-1, q.LikeOf(p.Id) - 0.4f); return Changed(p, $"turned their back on {g.Name}", why); }
    public static readonly string[] Traits = ["courage", "greed", "kindness", "honesty", "sociability", "temper", "faith", "ambition", "drinking"];
    public Deed Alter(Person p, string trait, float by, string why)
    {
        var g = Grown(p, false); if (!g.Ok) return g; by = Math.Clamp(by, -0.15f, 0.15f); if (by == 0) return Deed.No("Refused: say by how much, from -0.15 to 0.15."); if (LifeOf(p.Id).Touched == Day) return Deed.No("Refused: enough has changed for them today."); ref var v = ref p.Brave; switch (trait) { case "courage": break; case "greed": v = ref p.Greed; break; case "kindness": v = ref p.Kind; break; case "honesty": v = ref p.Honest; break; case "sociability": v = ref p.Social; break; case "temper": v = ref p.Temper; break; case "faith": v = ref p.Pious; break; case "ambition": v = ref p.Ambition; break; case "drinking": v = ref p.Thirst; break; default: return Deed.No($"Refused: trait must be one of {string.Join(", ", Traits)}."); } v = Math.Clamp(v + by, 0.02f, 0.98f); return Changed(p, $"has {(by > 0 ? "more" : "less")} {trait} than before", why);
    }
    /// <summary>Writes something about somebody's past or character. It may not contradict what the world knows, so it is told where to look first.</summary>
    public Deed Describe(Person p, string past, string habit, string fact)
    {
        if (p is not { Alive: true } || p.IsPlayer) return Deed.No("Refused: nobody living has that id, or it is the player."); var t = LifeOf(p.Id); var n = 0; string Cut(string s, int max) { s = s?.Trim() ?? ""; return s.Length <= max ? s : s[..max].TrimEnd() + "..."; } if (!string.IsNullOrWhiteSpace(past)) { p.Backstory = Cut(past, 420); n++; } if (!string.IsNullOrWhiteSpace(habit)) { p.Quirk = Cut(habit.TrimEnd('.'), 90); n++; } if (!string.IsNullOrWhiteSpace(fact)) { Keep(t.Facts, Cut(fact, 200), 8); n++; } return n == 0 ? Deed.No("Refused: nothing was written.") : Deed.Done($"Written down for {p.Name}.");
    }

    // ------------------------------------------------------------------ the mayor

    static readonly BKind[] Civic = [BKind.School, BKind.Church, BKind.Sheriff, BKind.TownHall, BKind.Power]; static readonly BKind[] Raised = [BKind.House, BKind.TallHouse, BKind.Cabin, BKind.Row, BKind.Tenement, BKind.Townhouse, BKind.Villa, BKind.Boarding, BKind.Hotel, BKind.Doctor, BKind.Store, BKind.Bakery, BKind.Livery, BKind.School, BKind.Church, BKind.Sheriff, BKind.TownHall, BKind.Power];
    public static IEnumerable<string> RaisedNames => Raised.Select(k => k.ToString().ToLowerInvariant());
    Deed Seated(Town t) => t == null ? Deed.No("Refused: unknown town id.") : P(t.Mayor) is not { Alive: true } m ? Deed.No($"Refused: {t.Name} has no mayor just now, so nothing can be decided.") : m.JailUntil > Time ? Deed.No("Refused: the mayor is in jail.") : m.IsPlayer ? Deed.No("Refused: the player is the mayor there and decides alone.") : Deed.Done("");
    /// <summary>The town pays for a building out of its treasury. Carpenters raise it from materials that have to be bought and carried like any other.</summary>
    public Deed Decree(Town t, string what, string why)
    {
        var g = Seated(t); if (!g.Ok) return g; BKind? k = null; foreach (var x in Raised) if (x.ToString().Equals(what?.Replace(" ", "").Replace("_", ""), StringComparison.OrdinalIgnoreCase)) k = x; if (k is not { } kind) return Deed.No($"Refused: it must be one of {string.Join(", ", RaisedNames)}."); if (Array.IndexOf(Civic, kind) >= 0 && CountAll(t.Id, kind) > 0) return Deed.No($"Refused: {t.Name} has one already."); var under = Projects.Count(p => !p.Done && p.Town == t.Id && p.Payer == -1); if (under >= 3) return Deed.No($"Refused: {under} town buildings are still going up. Finish those first."); if (Projects.Count(p => !p.Done && p.Town == t.Id) >= 7) return Deed.No("Refused: the carpenters have more than they can do already.");
        var spec = Specs.Of(kind); var cost = EstimateCost(kind, t.Id); var till = spec.Jobs.Length > 0 && Array.IndexOf(Civic, kind) < 0 ? 9000L : 0; if (t.Treasury < cost * 11 / 10 + till) return Deed.No($"Refused: a {spec.Name.ToLowerInvariant()} costs about {Goods.Money(cost * 11 / 10 + till)} and the treasury holds {Goods.Money(t.Treasury)}."); if (FindLot(t, kind) is not { } lot) return Deed.No("Refused: there is no lot left that size.");
        var b = PlaceBuilding(kind, lot.x, lot.y, lot.f, t.Id); b.Owner = -1; b.Rent = Specs.RentOf(kind); t.Treasury -= cost + till; if (spec.Jobs.Length > 0) { MakeBiz(b, NewName(kind, null, t), -1, till); SetWants(b); } StartProject(b, -1, cost, "civic"); Happen(Ev.Built, $"{P(t.Mayor).Name} is having a {spec.Name.ToLowerInvariant()} raised in {t.Name} at the town's expense.{Because(why)}", 0.45f, b.Center.X, b.Center.Y, t.Mayor, place: b.Id, town: t.Id); return Deed.Done($"Work begins on a {spec.Name.ToLowerInvariant()} (building {b.Id}). {Goods.Money(t.Treasury)} is left in the treasury.");
    }
    public Deed SetTax(Town t, int cents, string why) { var g = Seated(t); if (!g.Ok) return g; cents = Math.Clamp(cents, 0, 20); if (cents == t.Tax) return Deed.No($"Refused: it is {cents} cents already."); var up = cents > t.Tax; t.Tax = cents; foreach (var p in People) if (p.Alive && p.Town == t.Id && !p.IsPlayer && p.Adult(Day)) p.With(t.Mayor).Like = Math.Clamp(p.LikeOf(t.Mayor) + (up ? -0.05f - p.Greed * 0.1f : 0.06f), -1, 1); Happen(Ev.Election, $"The house tax in {t.Name} is {(up ? "raised" : "lowered")} to {cents} cents a day.{Because(why)}", 0.45f, t.CX, t.CY, t.Mayor, town: t.Id); return Deed.Done($"The tax is {cents} cents a house a day. {(up ? "Nobody thanks the mayor for it." : "People are pleased.")}"); }
    /// <summary>Notices in the papers back East cost real money, which leaves the territory, and bring people on the next few trains.</summary>
    public Deed Advertise(Town t, long cents) { var g = Seated(t); if (!g.Ok) return g; if (cents < 500) return Deed.No("Refused: it takes at least $5 (500 cents) to be noticed."); if (cents > t.Treasury / 3) return Deed.No($"Refused: no more than a third of the treasury ({Goods.Money(t.Treasury / 3)})."); t.Treasury -= cents; Ledger.MoneyOut += cents; t.Fame = Math.Min(1, t.Fame + cents / 12000f); Happen(Ev.Election, $"{t.Name} has put notices in the papers back East to bring in settlers.", 0.3f, t.CX, t.CY, t.Mayor, town: t.Id); return Deed.Done("Notices are out. More people may come on the next trains, if there is work and bread for them."); }
    public Deed Alms(Town t, long cents) { var g = Seated(t); if (!g.Ok) return g; if (cents < 100 || cents > t.Treasury / 3) return Deed.No($"Refused: between $1 and a third of the treasury ({Goods.Money(t.Treasury / 3)})."); var poor = People.Where(p => p.Alive && !p.IsPlayer && p.Town == t.Id && p.Gang < 0 && p.Adult(Day)).OrderBy(p => p.Money).Take(8).Where(p => p.Money < 800).ToList(); if (poor.Count == 0) return Deed.No("Refused: nobody in town is that poor."); var each = cents / poor.Count; foreach (var p in poor) { t.Treasury -= each; p.Money += each; p.With(t.Mayor).Like = Math.Min(1, p.LikeOf(t.Mayor) + 0.12f); } Happen(Ev.Election, $"{t.Name} has shared out {Goods.Money(each * poor.Count)} among {poor.Count} of its poorest.", 0.35f, t.CX, t.CY, t.Mayor, town: t.Id); return Deed.Done($"{Goods.Money(each)} each to {poor.Count} people: {string.Join(", ", poor.Select(p => p.Name))}."); }
    public Deed PaveFirst(Town t, int street) { var g = Seated(t); if (!g.Ok) return g; if ((uint)street >= (uint)t.Streets.Count) return Deed.No("Refused: no such street number."); if (t.Streets[street].Paved) return Deed.No("Refused: it is paved already."); t.PaveNext = street; return Deed.Done($"{t.Streets[street].Name} is next to be paved. The hall buys cut stone while the treasury is above $600."); }

    // ------------------------------------------------------------------ places

    public Deed NamePlace(string kind, int id, int n, string name, string story)
    {
        name = name?.Trim() ?? ""; story = story?.Trim() ?? ""; if (name.Length is < 3 or > 34) return Deed.No("Refused: a name has 3 to 34 letters."); if (story.Length > 460) story = story[..460];
        switch (kind)
        {
            case "road": { if ((uint)id >= (uint)Roads.Count) return Deed.No("Refused: unknown road id."); var r = Roads[id]; if (Roads.Exists(x => x != r && x.Name == name)) return Deed.No("Refused: another road has that name."); Rename(r.Name, name); if (story != "") r.Story = story; return Deed.Done($"The road is called {name}."); }
            case "street": { if (T(id) is not { } t || (uint)n >= (uint)t.Streets.Count) return Deed.No("Refused: give the town id and the number of the street."); if (t.Streets.Exists(s => s.Name == name)) return Deed.No("Refused: another street there has that name."); t.Streets[n].Name = name; if (story != "") t.Streets[n].Story = story; return Deed.Done($"The street is called {name}."); }
            case "landmark": { if ((uint)id >= (uint)Landmarks.Count) return Deed.No("Refused: unknown landmark id."); var m = Landmarks[id]; m.Name = name; if (story != "") m.Story = story; m.Written = true; return Deed.Done($"It is called {name}."); }
            default: return Deed.No("Refused: kind must be road, street or landmark. Towns keep their names.");
        }
    }

    // ------------------------------------------------------------------ looking things up

    static string Cut(StringBuilder s, int max = 5200) => s.Length <= max ? s.ToString() : s.ToString(0, max) + "\n(cut short; ask for less at a time)";
    public Person ByName(string s)
    {
        s = s?.Trim() ?? ""; if (s.Length == 0) return null; if (int.TryParse(s, out var id)) return P(id); Person best = null; foreach (var p in People) if (p.Name.Equals(s, StringComparison.OrdinalIgnoreCase) || p.Full.Equals(s, StringComparison.OrdinalIgnoreCase)) { if (p.Alive) return p; best ??= p; } if (best != null) return best; foreach (var p in People) if (p.Alive && (p.Last.Equals(s, StringComparison.OrdinalIgnoreCase) || p.First.Equals(s, StringComparison.OrdinalIgnoreCase) || p.Nick?.Equals(s, StringComparison.OrdinalIgnoreCase) == true)) return p; return null;
    }
    public string OneLine(Person p) => $"{p.Id}: {p.Name}, {p.Age(Day)}, {(p.IsPlayer ? "the player" : p.Gang >= 0 ? $"outlaw with {Gangs[p.Gang].Name}" : SlotOf(p) is { } s ? $"{Specs.TradeName(s.Trade)} at {B(p.Job).Biz.Name}" : p.Age(Day) < 16 ? "child" : OwnsOpenBiz(p) ? "runs a business" : "out of work")}, {Goods.Money(p.Money)}{(P(p.Spouse) is { Alive: true } m ? $", married to {m.First}" : "")}{(p.Bounty > 0 ? $", wanted {Goods.Money(p.Bounty)}" : "")}{(p.IsPlayer || !p.Rels.TryGetValue(You, out var r) || r.Met == 0 ? "" : $", {BondName(p).ToLowerInvariant()} of the player")}";
    /// <summary>Everything there is to know about one person, for whoever tells the story. Not what a neighbour would know.</summary>
    public string Dossier(Person p)
    {
        if (p == null) return "Nobody by that name or number."; var s = new StringBuilder($"Id {p.Id}. "); if (!p.Alive) return s.Append($"{p.Name} is {(p.Dead ? "dead: " + p.Cause : "gone from the territory")}.").ToString(); if (p.IsPlayer) return s.Append($"{p.Name}, the player. {Goods.Money(p.Money)}, bounty {Goods.Money(p.Bounty)}. Never decide anything for them.").ToString(); s.AppendLine(Brief(p)); s.AppendLine($"Where: {Where(p)}. Money {Goods.Money(p.Money)}. Courage {p.Brave:0.0}, honesty {p.Honest:0.0}, temper {p.Temper:0.0}, kindness {p.Kind:0.0}, ambition {p.Ambition:0.0}."); var near = p.Rels.Where(x => P(x.Key) is { Alive: true }).OrderByDescending(x => MathF.Abs(x.Value.Like) + x.Value.Love).Take(6).Select(x => $"{P(x.Key).Name} ({x.Key}) like {x.Value.Like:0.0}{(x.Value.Love > 0.05f ? $" love {x.Value.Love:0.0}" : "")}"); s.AppendLine("Closest: " + string.Join("; ", near)); if (p.With(You).Met > 0) s.AppendLine($"To the player: {BondName(p)}. {Between(p)}"); return Cut(s);
    }
    /// <summary>What has passed between somebody and the player, in the words of that somebody.</summary>
    public string Between(Person q)
    {
        var s = new StringBuilder(); if (Tales.TryGetValue(q.Id, out var t)) { if (t.Said.Count > 0) s.AppendLine("Between you: " + string.Join("; ", t.Said) + "."); if (t.Owed > 0) s.AppendLine($"They owe you {Goods.Money(t.Owed)}, borrowed {Cal.Date(t.OwedDay)}{(Day - t.OwedDay > 12 ? ", and it is overdue" : "")}."); if (t.Sweet) s.AppendLine("The two of you are sweethearts."); }
        s.Append(Remembered(q)).Append(Wanting(q)); var did = Events.Where(e => e.Who == You && (e.Whom == q.Id || e.Whom >= 0 && (e.Whom == q.Spouse || q.Kids.Contains(e.Whom) || e.Whom == q.Mother || e.Whom == q.Father)) && (!e.Masked || Me.InOnIt.Contains(q.Id))).TakeLast(4).Select(e => $"{Cal.Date(Cal.Day(e.Time))}: {e.Text}").ToList(); if (did.Count > 0) s.AppendLine("What they have done to you or yours: " + string.Join(" ", did)); return s.ToString();
    }
    public string Folk(Town t, string which)
    {
        var s = new StringBuilder(); var l = People.Where(p => p.Alive && (t == null || p.Town == t.Id)); which = which?.Trim().ToLowerInvariant() ?? ""; l = which switch { "met" => l.Where(p => !p.IsPlayer && (Tales.ContainsKey(p.Id) || p.Rels.TryGetValue(You, out var r) && r.Met > 0)), "jobless" => l.Where(p => p.Job < 0 && p.Adult(Day) && p.Gang < 0), "outlaws" => l.Where(p => p.Gang >= 0), "single" => l.Where(p => p.Spouse < 0 && p.Age(Day) is >= 18 and < 60 && p.Gang < 0), "poor" => l.Where(p => p.Money < 300 && p.Adult(Day)), "rich" => l.OrderByDescending(p => p.Money).Take(12), "" or "all" => l, _ => l.Where(p => p.Last.Contains(which, StringComparison.OrdinalIgnoreCase) || SlotOf(p) is { } k && Specs.TradeName(k.Trade).Contains(which)) }; var n = 0; foreach (var p in l) if (n++ < 60) s.AppendLine(OneLine(p)); return n == 0 ? "Nobody." : Cut(s);
    }
    public string TownReport(Town t)
    {
        if (t == null) return "Unknown town id. Towns: " + string.Join("; ", Towns.Select(x => $"{x.Id}: {x.Name}")); var s = new StringBuilder($"{t.Id}: {t.Name}, {KindOf(t)}, {People.Count(p => p.Alive && p.Town == t.Id)} people, {t.Jobless} out of work, {Homeless(t.Id)} without a home. Fear {t.Fear:0.0} (0 calm, 1 terrified). People are {TemperOf(t)} (anger {t.Temper:0.0}) and {PurseOf(t)}; a day's food costs {Goods.Money(DayFood(t))}. Treasury {Goods.Money(t.Treasury)}. House tax {t.Tax} cents a day. {(t.Rail ? "On the railroad." : "No railroad.")}\n"); s.AppendLine($"Mayor: {(P(t.Mayor) is { Alive: true } m ? $"{m.Name} ({m.Id}), courage {m.Brave:0.0}, greed {m.Greed:0.0}, honesty {m.Honest:0.0}" : "none")}. {t.Story}"); s.AppendLine("Streets: " + string.Join(", ", t.Streets.Select((x, i) => $"{i} {x.Name}{(x.Paved ? " (paved)" : "")}")));
        var up = Projects.Where(p => !p.Done && p.Town == t.Id).Select(p => $"{B(p.Building).Spec.Name.ToLowerInvariant()} ({p.Progress * 100:0}%{(p.Payer == -1 ? ", town pays" : "")})"); s.AppendLine("Being built: " + (up.Any() ? string.Join(", ", up) : "nothing")); s.AppendLine($"Street lamps: {t.LampX.Count}, {Enumerable.Range(0, t.LampX.Count).Count(i => !Gas(t, i))} of them electric. Places with electric light: {Buildings.Count(b => b.Town == t.Id && b.Hook != -1)}{(Plant(t) is { } pw ? Spins(pw) ? "" : " (its machinery is wrecked)" : " (no power house)")}. Homes empty: {Buildings.Count(b => b.Town == t.Id && b.Done && b.Biz == null && Specs.IsHome(b.Kind) && b.Folk.Count == 0)}."); var dear = Goods.All.Where(g => g.Id is not (G.Coffin or G.StreetLamp or G.Automobile)).Select(g => (g.Id, k: PriceIn(t.Id, g.Id) / (float)g.Price)).Where(x => x.k > 1.4f).OrderByDescending(x => x.k).Take(6).Select(x => $"{Goods.Name(x.Id).ToLowerInvariant()} x{x.k:0.0}"); s.AppendLine("Dear: " + (dear.Any() ? string.Join(", ", dear) : "nothing")); s.AppendLine("What would cost the town: " + string.Join(", ", Raised.Where(k => Array.IndexOf(Civic, k) < 0 || CountAll(t.Id, k) == 0).Select(k => $"{k.ToString().ToLowerInvariant()} {Goods.Money(EstimateCost(k, t.Id) * 11 / 10)}"))); return Cut(s);
    }
    public string Businesses(Town t) { var s = new StringBuilder(); foreach (var b in Buildings) if (b.Biz != null && b.Done && (t == null || b.Town == t.Id)) s.AppendLine($"{b.Id}: {b.Biz.Name}, {b.Spec.Name.ToLowerInvariant()}{(t == null ? $" in {T(b.Town)?.Name}" : "")}, {(b.Biz.Closed ? "shut" : $"till {Goods.Money(b.Biz.Till)}, {b.Biz.Slots.Count(x => x.Worker >= 0)} of {b.Biz.Slots.Count} hands")}{(P(b.Biz.Owner) is { } o ? $", owner {o.Name} ({o.Id})" : b.Biz.Owner == -1 ? ", the town's" : "")}{(Strikes.ContainsKey(b.Id) ? ", on strike" : "")}"); return s.Length == 0 ? "None." : Cut(s); }
    public string GangReport() { var s = new StringBuilder(); foreach (var g in Gangs) if (!g.Broken) s.AppendLine($"{g.Id}: {g.Name}, led by {P(g.Leader)?.Name ?? "nobody"}, {People.Count(p => p.Alive && p.Gang == g.Id)} members, {Riders(g).Count} fit to ride, loot {Goods.Money(g.Loot)}, hideout near {PlaceName(B(g.Hideout).Center.X, B(g.Hideout).Center.Y)}. {g.Story}"); return s.Length == 0 ? "There is no gang left." : Cut(s); }
    public string News(int days, Town t, float least = 0.2f) { var s = new StringBuilder(); foreach (var e in Events.Where(e => Time - e.Time < days * 1440.0 && e.Weight >= least && e.Kind != Ev.History && (t == null || e.Town == t.Id || e.Town < 0)).OrderByDescending(e => e.Weight).Take(40).OrderBy(e => e.Time)) s.AppendLine($"Day {Cal.Day(e.Time)}{(t == null && T(e.Town) is { } w ? $", {w.Name}" : "")}: {(e.Masked ? "(done by a masked stranger; nobody knows who) " : "")}{e.Text}"); return s.Length == 0 ? "Nothing worth telling." : Cut(s); }
    public string PlanReport() { var s = new StringBuilder(); foreach (var f in Fates.Where(f => f.State == "planned" || Day - f.Day < 12)) s.AppendLine($"{f.Id}: {f.Kind}{(B(f.Place) is { Biz: not null } b ? $" at {b.Biz.Name}" : "")}{(T(f.Town) is { } t ? $", {t.Name}" : "")}, day {f.Day} {f.Hour}:00. {f.State}{(f.Result == "" ? "" : ": " + f.Result)}. {f.Why}"); return s.Length == 0 ? "Nothing is planned." : Cut(s); }
    /// <summary>What one person knows, for when they are asked something the player typed.</summary>
    public string Recall(Person q, string about, string name)
    {
        var t = T(q.Town) ?? NearestTown(q.X, q.Y, out _); switch (about)
        {
            case "person": { var o = ByName(name); if (o == null) return $"You know nobody called {name}."; var r = q.Rels.GetValueOrDefault(o.Id); if (r == null && o.Town != q.Town) return $"You have never met {o.Name}."; return $"{AboutTalk(q, o)} You {(r == null ? "know them only by sight" : r.Like > 0.4f ? "are fond of them" : r.Like < -0.3f ? "cannot stand them" : "neither like nor dislike them much")}."; }
            case "way": return WayTalk(q, name ?? ""); case "prices": return PriceTalk(t); case "stock": return Shelves(q, name) is { Length: > 0 } goods ? goods : "You keep no shop and sell nothing."; case "work": return WorkTalk(q, t); case "my_pockets": return $"You have {Goods.Money(q.Money)} and carry {Carried(q)}.";
            case "news": { var l = q.Knows.AsEnumerable().Reverse().Select(i => Events[i]).Where(e => Time - e.Time < 1440 * 30).Take(12).Select(e => $"- {Cal.Date(Cal.Day(e.Time))}: {(e.Masked ? "(nobody knows who did it) " : "")}{e.Text}").ToList(); return l.Count == 0 ? "You have heard nothing lately." : string.Join("\n", l); }
            default: return "Think about one of: person, way, prices, stock, work, news, my_pockets.";
        }
    }
    public string RoadReport() { var s = new StringBuilder("Roads:\n"); foreach (var r in Roads) if (Nodes[r.A].Gang < 0 && Nodes[r.B].Gang < 0) s.AppendLine($"{r.Id}: {r.Name}, {Nodes[r.A].Name} to {Nodes[r.B].Name}, {r.Trips} trips so far"); s.AppendLine("Landmarks:"); foreach (var m in Landmarks) s.AppendLine($"{m.Id}: {m.Name}{(m.Written ? "" : " (its story is not written yet)")}. {m.Story}"); return Cut(s); }
}
