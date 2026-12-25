using System.Numerics;

namespace HowdySim.Sim;

/// <summary>What somebody who rides with the player has been told to do.</summary>
public enum Cue : byte { Follow, Come, Attack, AttackAll, Rob, Defend, Stay, Away, Go }
public sealed class Bidding { public int Who, At = -1; public Cue What; public float X, Y; public double Since, Quiet; public bool Begun; public long Had, Owes; }

/// <summary>
/// Those who ride with the player, and the player's own outfit. Company can be told what to do; whether they do it depends
/// on who they are. An outfit has a camp out in the empty country, a box of money, and mouths to feed.
/// </summary>
public sealed partial class World
{
    public const int CrewMost = 6, OutfitMost = 12, FromTown = 130; public const long DayPay = 75;
    bool CrewOf(int who, Person p) => (_seats.Count == 1 ? _s : SeatOf(who) ?? _s).Me.Crew.Contains(p.Id);
    public bool WithMe(Person p) => Me.Crew.Contains(p.Id);
    public List<Person> Company() { var l = new List<Person>(); foreach (var id in Me.Crew) if (P(id) is { Alive: true } p) l.Add(p); return l; }
    public void TakeAlong(Person p) { if (!Me.Crew.Contains(p.Id)) Me.Crew.Add(p.Id); Me.Bids.RemoveAll(b => b.Who == p.Id); SignOn(p); }
    public void PartWith(Person p) { Me.Crew.Remove(p.Id); if (Me.Bids.Find(b => b.Who == p.Id) is { } b) { Settle(p, b); Me.Bids.Remove(b); } p.NextThink = Time; }
    public Bidding BidOf(Person p) { var b = Me.Bids.Find(q => q.Who == p.Id); if (b == null) { b = new Bidding { Who = p.Id, Since = Time }; if (Courier == null) Me.Bids.Add(b); } return b; }
    static void Now(Bidding b, Cue what, double time) { b.What = what; b.At = -1; b.Since = b.Quiet = time; b.Begun = false; }

    /// <summary>Is this somebody who means the player harm just now?</summary>
    public bool MeansHarm(Person q)
    {
        if (!q.Alive || q.IsPlayer || q.Surrender > 0 || q.JailUntil > Time || q.Pose is Pose.Sleep or Pose.Bound || WithMe(q)) return false; if (q.FoeUntil > Time && (q.FoeId == You || Me.Crew.Contains(q.FoeId))) return true;
        if (q.Plan.Count > 0 && q.Plan[0] is { K: Step.Attack or Step.Arrest or Step.Rob or Step.Stalk } && q.Plan[0].A == You) return true; if (q.Gang >= 0 && q.Gang != Player.Gang && q.Drawn) return true; return Heat >= 2 && q.Duty && IsLaw(q);
    }
    Person NearestHarm(Person p, float reach) { Person best = null; foreach (var q in PeopleNear(p.X, p.Y, reach)) if (MeansHarm(q)) { var d = Vector2.Distance(q.Pos, p.Pos) + (q.In != p.In ? 12 : 0); if (d < reach) { reach = d; best = q; } } return best; }

    /// <summary>Would they do this if asked? Says in their own words why not.</summary>
    public string Balks(Person p, Cue what, Person at)
    {
        if (what is not (Cue.Attack or Cue.Rob) || at == null) return what == Cue.AttackAll && p.Brave < 0.22f && !Mine(p) ? "I didn't sign on to be shot at." : null; if (at.IsPlayer || at == p) return "Very funny."; if (at.Age(Day) < 16) return "That's a child. No."; if (WithMe(at)) return "We ride together. No.";
        if (p.Spouse == at.Id || p.Mother == at.Id || p.Father == at.Id || at.Mother == p.Id || at.Father == p.Id) return "That's my own family you're pointing at."; if (p.LikeOf(at.Id) > 0.45f) return $"{at.First} is a friend of mine. I won't."; var bond = p.With(You).Like + (Mine(p) ? 0.35f : 0);
        if (Partner(p) is { } pa && (!IsLaw(at) || pa.Faith > 0.5f || MeansHarm(at))) return null; /* they signed on for this */ if (IsLaw(at) && bond < 0.6f && !MeansHarm(at)) return "That's the law. I'm not hanging for you."; if (what == Cue.Rob) return p.Honest > 0.62f && !Mine(p) || p.Honest > 0.85f ? "I'm no thief." : p.Brave < 0.3f ? "What if they shoot?" : null;
        if (p.Brave < 0.25f && bond < 0.7f) return "I'm no fighter."; return !MeansHarm(at) && p.Honest > 0.6f && p.Kind > 0.5f && !Mine(p) ? "They've done nothing. I won't do murder." : null;
    }
    /// <summary>Tells somebody in the player's company what to do. Returns false if they will not.</summary>
    public bool Order(Person p, Cue what, Person at = null, Vector2 spot = default)
    {
        if (!WithMe(p) || !p.Alive || p.Captor >= 0 || p.JailUntil > Time || at == null && what is (Cue.Attack or Cue.Rob)) return false; if (Balks(p, what, at) is { } no) { Say(p, no, 5); Gesture(p, Gest.Flinch, 0.5f); return false; } var b = BidOf(p); if (what == Cue.Rob && (at.Surrender > 0 && at.Money <= 0 || Had(at) >= MostOff)) { Say(p, "They've nothing left to take."); return false; }
        Now(b, what, Time); b.At = at?.Id ?? -1; if (what is Cue.Stay) (b.X, b.Y) = (p.X, p.Y); else if (what == Cue.Go) (b.X, b.Y) = (spot.X, spot.Y);
        else if (what == Cue.Away) { var d = p.Pos - Player.Pos; d = d.LengthSquared() < 0.2f ? new(MathF.Cos(Player.Dir), MathF.Sin(Player.Dir)) : Vector2.Normalize(d); (b.X, b.Y) = (p.X, p.Y); for (var k = 0; k < 9; k++) { var a = MathF.Atan2(d.Y, d.X) + (k + 1) / 2 * (k % 2 == 0 ? 0.35f : -0.35f); var x = Math.Clamp(p.X + MathF.Cos(a) * 62, 8, S - 8); var y = Math.Clamp(p.Y + MathF.Sin(a) * 62, 8, S - 8); if (!Blocked((int)x, (int)y)) { (b.X, b.Y) = (x, y); break; } } }
        AbortHauls(p); p.Plan.Clear(); p.Path = null; p.Surrender = 0; if (what is Cue.Come or Cue.Away or Cue.Stay or Cue.Go) { p.FoeUntil = -1; p.Drawn = false; }
        Say(p, what switch { Cue.Attack => R.Pick(new[] { "Consider it done.", "Leave them to me.", "On my way." }), Cue.AttackAll => R.Pick(new[] { "Let's have them.", "All of them? All right.", "With pleasure." }), Cue.Rob => R.Pick(new[] { "Keep an eye out.", "Easy money.", "Watch the street for me." }), Cue.Defend => R.Pick(new[] { "Nobody gets near you.", "I've got your back." }), Cue.Come => R.Pick(new[] { "Coming!", "Right behind you." }), Cue.Away => R.Pick(new[] { "I'm gone.", "You'll know where to find me." }), Cue.Stay => R.Pick(new[] { "I'll wait here.", "Don't be long." }), _ => R.Pick(new[] { "Right.", "All right." }) }, 3); Gesture(p, Gest.Salute, 0.6f); return true;
    }
    /// <summary>Whoever hears the player send somebody to do harm knows whose idea it was.</summary>
    public void Egged(Person at, Cue what)
    {
        if (at.IsPlayer) return; at.With(You).Like = Math.Max(-1, at.With(You).Like - 0.5f); foreach (var q in PeopleNear(Player.X, Player.Y, 9)) { if (q == at || q.IsPlayer || !q.Alive || WithMe(q) || q.In != Player.In || q.Pose == Pose.Sleep) continue; var r = q.With(You); r.Like = Math.Max(-1, r.Like - 0.12f); r.Fear = Math.Min(1, r.Fear + 0.08f); if (Me.Masked) continue; if (IsLaw(q) && what == Cue.Attack && !MeansHarm(at)) Crime(Player, Ev.Robbery, $"{Player.Name} was heard setting hired guns on {at.Name}.", 800, Player.X, Player.Y, at.Id); }
    }
    bool Blocked(int x, int y) => x < 2 || y < 2 || x >= S - 2 || y >= S - 2 || Block[Idx(x, y)] != 0;

    /// <summary>Hands the player their share of what was taken on their word.</summary>
    void Settle(Person p, Bidding b) { if (b.Owes <= 0) return; var c = Math.Min(b.Owes, p.Money); b.Owes = 0; if (c <= 0) return; p.Money -= c; Player.Money += c; Emit(Fxk.Coin, Player.X, Player.Y); Toast($"{p.First} hands you your share: {Goods.Money(c)}."); Me.Robberies++; }

    /// <summary>Somebody riding along with the player: does as told, and otherwise keeps up and takes their side.</summary>
    bool Tail(Person p)
    {
        var me = Player; if (!me.Alive || me.JailUntil > Time) { PartWith(p); return false; } if (p.JailUntil > Time) { PartWith(p); Toast($"{p.First} is behind bars."); return false; } if (p.Captor >= 0 || p.Surrender > 0) return false; var b = BidOf(p); var far = Vector2.Distance(me.Pos, p.Pos); var sent = b.What is Cue.Stay or Cue.Away or Cue.Go or Cue.Attack or Cue.Rob;
        if (far > (sent ? 520 : 170)) { PartWith(p); Toast($"{p.First} has lost you and turned back."); return false; }
        bool Fight(Person o, string doing) { if (Vector2.Distance(o.Pos, p.Pos) > 80) { p.Doing = doing; if (Travel(p, o.In, o.Level, o.Pos, true) < 0) p.Path = null; p.NextThink = Time + 2; return true; } if (p.Plan.Count == 0 || p.Plan[0].K != Step.Attack || p.Plan[0].A != o.Id) { p.Plan.Clear(); p.Path = null; Do(p, doing, new PlanStep(Step.Attack) { A = o.Id, Dur = 80 }); } return false; }
        void Done(string word) { if (word != null) Say(p, word, 4); p.Plan.Clear(); p.Path = null; p.Drawn = false; Now(b, Cue.Follow, Time); }
        switch (b.What)
        {
            case Cue.Attack: { var o = P(b.At); if (o is not { Alive: true }) Done(R.Pick(new[] { "It's done.", "That's that." })); else if (o.Surrender > 0 || o.JailUntil > Time) Done("They've given up."); else if (Time - b.Since > 200) Done("I lost them."); else return Fight(o, $"going for {o.First}"); break; }
            case Cue.AttackAll: { if (NearestHarm(p, 75) is { } o) { b.Quiet = Time; return Fight(o, "fighting them off"); } if (Time - b.Quiet > 6) Done(b.Quiet > b.Since ? "That's the last of them." : "I see nobody to fight."); break; }
            case Cue.Rob:
            {
                var o = P(b.At); if (!b.Begun) { if (o is not { Alive: true }) { Done(null); break; } b.Begun = true; b.Had = p.Money; p.Plan.Clear(); p.Path = null; Do(p, $"robbing {o.First}", new PlanStep(Step.Rob) { A = o.Id }); return false; }
                if (p.Plan.Count > 0 && p.Plan[0].K is Step.Rob or Step.Attack && Time - b.Since < 200) return false; var got = p.Money - b.Had; if (got > 0) { b.Owes += got * 6 / 10; Done($"{Goods.Money(got)}. Not bad."); } else Done("Nothing to show for it."); break;
            }
            case Cue.Defend: if (NearestHarm(me, 55) is { } h) return Fight(h, "defending you"); break;
            case Cue.Stay or Cue.Away or Cue.Go:
            {
                if (p.FoeUntil > Time && p.FoeId >= 0 && b.What != Cue.Away) return false; if (p.Plan.Count > 0) { p.Plan.Clear(); p.Path = null; } var to = new Vector2(b.X, b.Y); p.NextThink = Time + 2; p.Doing = b.What == Cue.Away ? "keeping away" : "waiting for you"; if (b.What == Cue.Stay || Vector2.Distance(p.Pos, to) < 1.5f) { p.Pose = p.Riding >= 0 ? Pose.Ride : b.What == Cue.Away ? Pose.Crouch : Pose.Stand; p.Path = null; return true; }
                if (Travel(p, -1, 0, to, b.What == Cue.Away || Vector2.Distance(p.Pos, to) > 14) < 0) { (b.X, b.Y) = (p.X, p.Y); p.Path = null; } return true;
            }
            case Cue.Come: if (far < 3.5f && p.In == me.In) Now(b, Cue.Follow, Time); break;
        }
        if (b.What != Cue.Come)
        {
            if (p.FoeUntil > Time || p.Plan.Count > 0 && p.Plan[0].K == Step.Attack) return false;
            if (me.FoeUntil > Time && P(me.FoeId) is { Alive: true, Surrender: <= 0 } foe && foe != p && !WithMe(foe) && Vector2.Distance(foe.Pos, p.Pos) < 60) { p.Plan.Clear(); Do(p, "taking your side", new PlanStep(Step.Attack) { A = foe.Id }); return false; }
        }
        if (b.Owes > 0 && far < 4 && p.In == me.In) Settle(p, b); if (p.Plan.Count > 0) { AbortHauls(p); p.Plan.Clear(); p.Path = null; } p.Doing = b.What == Cue.Defend ? "guarding you" : "riding with you"; p.NextThink = Time + 2;
        if (me.Riding >= 0 && p.Riding < 0 && An(p.Horse) is { Dead: false, Rider: < 0 } a && Vector2.Distance(a.Pos, p.Pos) < 40) { if (Vector2.Distance(a.Pos, p.Pos) < 2.2f) Mount(p, a); else Travel(p, -1, 0, a.Pos, true); return true; } if (me.Riding < 0 && p.Riding >= 0 && far < 8) Dismount(p);
        var i = Math.Max(0, Me.Crew.IndexOf(p.Id)); if (far > 3.2f + i * 0.8f || p.In != me.In || p.Level != me.Level) { var c = MathF.Cos(me.Dir); var s = MathF.Sin(me.Dir); float bk = 1.6f + i / 2 * 1.5f, sd = Me.Crew.Count < 2 ? 0 : i % 2 == 0 ? 1.1f : -1.1f; var back = me.Pos - new Vector2(c * bk + s * sd, s * bk - c * sd); if (me.In >= 0 || Blocked((int)back.X, (int)back.Y)) back = me.Pos; if (Travel(p, me.In, me.Level, back, far > 9 || me.Running) < 0) p.Path = null; }
        else { p.Pose = p.Riding >= 0 ? Pose.Ride : Pose.Stand; p.Path = null; } return true;
    }

    /// <summary>What company costs by the day. Friends and the player's own people ride for nothing.</summary>
    void DayCompany() { foreach (var _ in Everyone()) DayCompany1(); }
    void DayCompany1()
    {
        foreach (var p in Company())
        {
            var r = p.With(You); p.Food = Math.Max(p.Food, 0.4f); r.Like = Math.Min(1, r.Like + 0.02f); r.Trust = Math.Min(1, r.Trust + 0.02f); if (p.Gang >= 0 && p.Gang == Player.Gang || r.Like > 0.6f && Partner(p) == null) continue; if (Partner(p) is { } k) { Wavers(p, k); continue; } // they live off their share
            if (Player.Money >= 150) { Player.Money -= 150; p.Money += 150; } else { PartWith(p); Toast($"{p.First} wants paying, and you can't. They've gone their own way."); }
        }
        Me.Crew.RemoveAll(id => P(id) is not { Alive: true }); Me.Bids.RemoveAll(b => !Me.Crew.Contains(b.Who)); DayOutfit();
    }

    // ------------------------------------------------------------------ an outfit of one's own

    public Gang Outfit => Gangs.Find(g => g.Own && !g.Broken && (_seats.Count == 1 || g.Leader == You));
    /// <summary>One of the player's own people.</summary>
    public bool Mine(Person p) => p.Gang >= 0 && Gangs[p.Gang] is { Own: true, Broken: false };
    public Building Camp => Outfit is { Hideout: >= 0 } g && B(g.Hideout) is { Ruined: false } b ? b : null;
    public List<Person> Hands() { var g = Outfit; return g == null ? [] : People.FindAll(p => p.Alive && !p.IsPlayer && p.Gang == g.Id); }

    /// <summary>Asks somebody to throw in with the player. Returns what they say to it.</summary>
    public (bool yes, string say) ThrowIn(Person q)
    {
        var r = q.With(You); var me = Player; if (IsLaw(q)) return (false, "I wear a badge. I'll forget you asked."); if (q.Age(Day) < 18) return (false, "Ma would skin me."); if (Hands().Count >= OutfitMost) return (false, "Looks to me like you've enough mouths already."); if (Me.AskedDay.GetValueOrDefault(q.Id, -9) >= Day - 1) return (false, "I gave you my answer. Ask me another day.");
        Me.AskedDay[q.Id] = Day; var need = 0.62f - Tongue * 0.6f - (q.Job < 0 ? 0.18f : 0) - (1 - q.Honest) * 0.22f - (WithMe(q) ? 0.08f : 0) - MathF.Min(0.12f, (Me.Kills + Me.Robberies * 2) * 0.01f) + (Else(q.Spouse) ? 0.10f : 0) + (q.Kids.Count > 0 ? 0.08f : 0); if (r.Like < need || r.Trust < 0.12f) return (false, r.Like < need - 0.25f ? R.Pick(new[] { "I hardly know you.", "You want me to leave everything for you? Why?" }) : R.Pick(new[] { "Not yet. Let me see more of you first.", "It's tempting. But no, not now." }));
        var g = Outfit; if (g == null) { Gangs.Add(g = new Gang { Id = Gangs.Count, Name = $"the {me.Last} Outfit", Leader = You, Hideout = -1, Own = true, Color = (byte)(Gangs.Count % 4), Story = $"{me.Name} started it with {q.Name} on {Cal.Date(Day)}." }); me.Gang = g.Id; Me.Journal.Add($"{Cal.Date(Day)}: {q.Name} threw in with me. That makes two of us. We'll need a camp."); }
        Charmed(q, 0, true); if (q.Job >= 0) Quit(q); q.Gang = g.Id; q.DaysUnpaid = 0; if (Camp is { Done: true, Project: < 0 } c) MoveToCamp(q, c); Happen(Ev.Gang, $"{q.Name} has thrown in with {me.Name}.", 0.35f, q.X, q.Y, q.Id, You); return (true, R.Pick(new[] { "All right. I'm with you. Don't make a fool of me.", "I thought you'd never ask.", "It beats dying of boredom. I'm in." }));
    }
    void MoveToCamp(Person p, Building c) { if (B(p.Home) is { } h) h.Folk.Remove(p.Id); p.Home = c.Id; if (!c.Folk.Contains(p.Id)) c.Folk.Add(p.Id); }
    /// <summary>Lets one of the player's people go back to an ordinary life.</summary>
    public void LetGo(Person p) { if (!Mine(p)) return; PartWith(p); p.Gang = -1; p.Plan.Clear(); p.Path = null; p.Town = NearestTown(p.X, p.Y, out _).Id; if (Camp is { } c && p.Home == c.Id) { c.Folk.Remove(p.Id); p.Home = -1; } }
    /// <summary>Why a camp cannot stand here, or null if it can.</summary>
    public string NoCampAt(float x, float y)
    {
        if (Player.Gang >= 0 && !Gangs[Player.Gang].Own) return "You ride with somebody else's gang."; if (Outfit == null) return "A camp is for an outfit. Get somebody to throw in with you first."; if (Camp != null) return "Your outfit has a camp already."; var t = NearestTown(x, y, out var d); if (d < t.Zone + FromTown) return $"Too near {t.Name}. A camp wants {(int)(t.Zone + FromTown - d)} metres more between it and the town.";
        foreach (var b in BuildingsNear(x, y, 70)) if (!b.Ruined && Vector2.Distance(b.Center, new(x, y)) < 70) return $"Too near {NameOf(b)}."; foreach (var r in Roads) if (r.Signed) for (var i = 0; i < r.N; i += 4) if (Vector2.DistanceSquared(r.P(i), new(x, y)) < 22 * 22) return "Too near the road. Anybody would ride into it."; var wood = 0; foreach (var q in TreesNear(x, y, 165)) if (!q.Dead && !q.Stump && (q.Down || q.Size > 0.5f)) wood++; return wood < 12 ? "There is hardly a tree near here, and a camp is built of logs." : null;
    }
    /// <summary>Can people from the nearest town walk here at all, or is there a river without a bridge between?</summary>
    public string CutOff(float x, float y) { var t = NearestTown(x, y, out _); if (t == null) return null; int px = (int)x, py = (int)y; return NearestOpen(ref px, ref py, 12) && FindPath(new(t.CX, t.CY), new(px + 0.5f, py + 0.5f), false, 400000) != null ? null : $"Nobody can get here from {t.Name}. The water is in the way, and there is no bridge."; }
    void CampStaked(Building b) { Outfit.Hideout = b.Id; Say(Player, "This will do.", 4); foreach (var p in Hands()) if (!WithMe(p)) { p.Plan.Clear(); p.NextThink = Time; } }
    void CampDone(Building b) { foreach (var p in Hands()) MoveToCamp(p, b); if (Player.Home < 0) Player.Home = b.Id; Toast("The camp stands. Your people have somewhere to sleep."); }

    /// <summary>How one of the player's people spends the day when not riding along. False means as anybody else would.</summary>
    bool OutfitThink(Person p)
    {
        var g = Gangs[p.Gang]; var c = Camp; if (c == null) return false; if (!c.Done || c.Project >= 0) return RaiseCamp(p, c); if (p.Home != c.Id) MoveToCamp(p, c); var h = Hour; if (p.Food < 0.4f || p.Health < 50 || p.Rest < 0.25f || h is > 1 and < 8 && p.Rest < 0.85f) { GangThink(p); return true; }
        var rounds = 0; foreach (var k in Goods.Rounds) rounds += c.Stock[(int)k]; if (rounds < 60 && g.Loot > 500 && p.Id % 2 == 0 && h is > 8 and < 16 && Goods.IsGun(p.Weapon) && Find(NearestTown(c.Center.X, c.Center.Y, out _).Id, BKind.Gunsmith, true) is { } s && Free(s, Feed(p, p.Weapon)) >= 20) { var k = Feed(p, p.Weapon); var c0 = Math.Min(g.Loot, Ask(s, k) * 40); g.Loot -= c0; p.Money += c0; Do(p, "fetching ammunition for the camp", In(s.Id, Spot.Customer), new PlanStep(Step.Buy) { A = s.Id, B = (int)k, C = 40 }, In(c.Id, Spot.Stand), Wait(6, Pose.Work)); return true; }
        if (h is >= 9 and < 18 && Goods.IsGun(p.Weapon) && Rounds(p) > 14 && p.Skill[(int)Trade.Outlaw] < 0.9f && R.Chance(0.35f)) { Do(p, "practising", Go(Range(c, p.Id % 3)), new PlanStep(Step.Drill) { A = c.Id, B = p.Id % 3, Dur = R.F(25, 45) }); return true; }
        if (c.Stock[(int)G.Lumber] + c.Stock[(int)G.Log] < 8 && h is >= 8 and < 19 && R.Chance(0.3f) && CampTree(c) is { } t) { p.Plan.Clear(); Do(p, "fetching firewood", Fetch(p, c, t, "fetching firewood").ToArray()); return true; } GangThink(p); return true;
    }
    Tree CampTree(Building c) { Tree best = null; var bd = 170f * 170; foreach (var t in Trees) if (!t.Dead && !t.Stump && (t.Down || t.Size > 0.5f) && (t.Marked < 0 || !Claimed(t)) && !_awkward.Contains(t.Id)) { var d = Vector2.DistanceSquared(new(t.X, t.Y), c.Center); if (d < bd) { bd = d; best = t; } } return best; }
    /// <summary>Where somebody rolls out their blanket while there is no roof yet: in a ring around the fire.</summary>
    public Vector2 Fire(Building c) => c.ToWorld(c.W / 2f, -4.2f);
    public Vector2 Bedroll(Building c, int i) { var f = Fire(c); var a = MathF.Atan2(c.Center.Y - f.Y, c.Center.X - f.X) + MathF.PI * (0.36f + 0.155f * (i % 9)); var q = f + new Vector2(MathF.Cos(a), MathF.Sin(a)) * 2.3f; int x = (int)q.X, y = (int)q.Y; return !Blocked(x, y) ? q : NearestOpen(ref x, ref y, 5) ? new(x + 0.5f, y + 0.5f) : c.Front; }
    /// <summary>Until the camp stands its people live beside it, on the ground, and put it up themselves out of the woods around it.</summary>
    bool RaiseCamp(Person p, Building c)
    {
        if (p.Health < 50 || c.Project < 0) return false; var g = Gangs[p.Gang]; var pr = Projects[c.Project]; if (pr.Done) return false; var i0 = Math.Max(0, Hands().IndexOf(p)); var bed = Bedroll(c, i0);
        var near = Vector2.Distance(p.Pos, c.Center) < 60; if (p.In < 0 && near && Meal(p.Inv) == G.Count && Meal(c.Stock) != G.Count && Vector2.Distance(p.Pos, c.Front) < 6) Move(c.Stock, p.Inv, Meal(c.Stock), 3);
        if (p.Food < 0.45f || !near && Meal(p.Inv) == G.Count && Hour is > 6 and < 19)
        {
            if (near && Meal(p.Inv) == G.Count && Meal(c.Stock) != G.Count) { Do(p, "getting grub", Go(c.Front)); return true; }
            if (Meal(p.Inv) != G.Count) { Do(p, "eating by the fire", Go(bed), new PlanStep(Step.Eat)); return true; } var t = NearestTown(c.Center.X, c.Center.Y, out _); if (FoodShop(p, t) is not { } s) return false; var k = MealOf(s); var cost = Ask(s, k) * 18; if (p.Money < cost) { var draw = Math.Min(g.Loot, cost - p.Money); g.Loot -= draw; p.Money += draw; } if (p.Money < Ask(s, k)) return false;
            Do(p, "buying supplies", In(s.Id, Spot.Customer), new PlanStep(Step.Buy) { A = s.Id, B = (int)k, C = (int)Math.Min(18, p.Money / Math.Max(1, Ask(s, k))) }, new PlanStep(Step.Eat), Go(c.Front), new PlanStep(Step.Unload) { A = c.Id }); return true;
        }
        if (p.Rest < 0.22f || Hour is < 5.5f or > 21) { Do(p, "sleeping by the fire", Go(bed), new PlanStep(Step.Sleep) { Until = Time + 480 }); return true; }
        foreach (var q in c.Spec.Cost)
        {
            var i = (int)q.Good; var need = pr.Need[i] - pr.Used[i] - c.Stock[i]; foreach (var o in Hands()) if (o != p && o.Plan.Exists(x => x.K == Step.Unload && x.A == c.Id)) need -= q.Good == G.Log ? o.Plan.Exists(x => x.K is Step.Fell or Step.Buck) ? 4 : 0 : o.Plan.Exists(x => x.K == Step.Buy && x.B == i) ? need : 0; if (need <= 0) continue; if (p.Inv[i] > 0) { Do(p, "bringing timber in", Go(c.Front), new PlanStep(Step.Unload) { A = c.Id }); return true; }
            if (q.Good == G.Log) { if (CampTree(c) is not { } t) continue; t.Marked = p.Id; var l = new List<PlanStep>(); if (!t.Down) l.Add(new PlanStep(Step.Fell) { A = t.Id }); l.Add(new PlanStep(Step.Buck) { A = t.Id }); l.Add(Go(c.Front)); l.Add(new PlanStep(Step.Unload) { A = c.Id }); Do(p, "felling timber for the camp", l.ToArray()); return true; }
            Building shop = null; foreach (var s in Buildings) if (s.Biz is { Closed: false } && s.Done && Array.IndexOf(s.Spec.Sells, q.Good) >= 0 && Free(s, q.Good) > 0 && Hour is > 7.5f and < 16 && (shop == null || Vector2.Distance(s.Center, c.Center) < Vector2.Distance(shop.Center, c.Center))) shop = s; if (shop == null) continue;
            need = Math.Min(need, Free(shop, q.Good)); var cost = Ask(shop, q.Good) * need; if (p.Money < cost) { var draw = Math.Min(g.Loot, cost - p.Money); g.Loot -= draw; p.Money += draw; } if (p.Money < cost) { var draw = Math.Min(Player.Money, cost - p.Money); Player.Money -= draw; p.Money += draw; } if (p.Money < Ask(shop, q.Good)) continue;
            Do(p, $"buying {Goods.Name(q.Good).ToLowerInvariant()} for the camp", In(shop.Id, Spot.Customer), new PlanStep(Step.Buy) { A = shop.Id, B = i, C = need }, Go(c.Front), new PlanStep(Step.Unload) { A = c.Id }); return true;
        }
        if (!pr.Short(c.Stock)) { Do(p, "raising the camp", Go(c.Front), new PlanStep(Step.Build) { A = pr.Id, B = -1, Until = Time + 150 }); return true; } Do(p, "sitting by the fire", Go(bed), Wait(R.F(20, 40), Pose.Sit)); return true;
    }

    /// <summary>Where one stands to shoot at the marks beside the camp, and where the marks are.</summary>
    public static Vector2 Range(Building c, int i) => c.ToWorld(c.W + 3.0f, 1.2f + i * 2.0f);
    public static Vector2 MarkAt(Building c, int i) => c.ToWorld(c.W + 13.0f, 1.2f + i * 2.0f);
    int DrillStep(Person p, PlanStep s)
    {
        if (B(s.A) is not { } c || Rounds(p) < 8 || s.T > s.Dur || !Goods.IsGun(p.Weapon)) { p.Drawn = false; return 1; } var at = MarkAt(c, s.B); p.Dir = MathF.Atan2(at.Y - p.Y, at.X - p.X); p.Drawn = true; p.Pose = Pose.Aim; if (s.T < s.C * 4 + 2) return 0; s.C++;
        Use(p.Inv, Feed(p, p.Weapon), 1); Emit(Fxk.Shot, p.X + MathF.Cos(p.Dir) * 0.8f, p.Y + MathF.Sin(p.Dir) * 0.8f, p.Dir, (float)p.Weapon, p.Id); Emit(Fxk.Dust, at.X, at.Y); ref var k = ref p.Skill[(int)Trade.Outlaw]; k = Math.Min(0.92f, k + 0.0025f * (1 - k)); return 0;
    }

    void DayOutfit()
    {
        if (Outfit is not { } g) return; foreach (var p in Hands())
        {
            if (p.JailUntil > Time) continue; if (g.Loot >= DayPay) { g.Loot -= DayPay; p.Money += DayPay; p.DaysUnpaid = 0; } else if (Player.Money >= DayPay) { Player.Money -= DayPay; p.Money += DayPay; p.DaysUnpaid = 0; } else { p.DaysUnpaid++; p.With(You).Like -= 0.04f; }
            if (p.DaysUnpaid < 3 || p.With(You).Like > 0.7f || R.Chance(0.4f)) continue; LetGo(p); p.DaysUnpaid = 0; Toast($"{p.First} has left the outfit. You can't eat promises."); Happen(Ev.Gang, $"{p.Name} has quit {g.Name} and is looking for honest work.", 0.3f, p.X, p.Y, p.Id);
        }
    }
    /// <summary>Money into the outfit's box, or out of it when negative.</summary>
    public void Box(long c) { if (Outfit is not { } g) return; c = Math.Clamp(c, -g.Loot, Player.Money); Player.Money -= c; g.Loot += c; }
    /// <summary>The player is gone. The boldest takes over if there is a camp to take over; otherwise everybody goes home.</summary>
    void OrphanOutfit(int old) { foreach (var g in Gangs) if (g.Own && (_seats.Count == 1 || g.Leader == You)) { g.Own = false; if (g.Hideout >= 0 && B(g.Hideout) is { Done: true, Project: < 0 }) { if (g.Leader == You) NewBoss(g); continue; } g.Broken = true; g.Leader = -1; foreach (var p in People) if (p != null && p.Gang == g.Id) { if (p.Alive) p.Money += g.Loot; else continue; g.Loot = 0; p.Gang = -1; } if (g.Loot > 0) { Ledger.MoneyOut += g.Loot; g.Loot = 0; } } }
}
