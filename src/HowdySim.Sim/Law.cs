using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>A price on somebody: who or which mask, what for, which town pays, and which towns have the notice up.</summary>
public sealed class Warrant
{
    public int Who, Town; public bool Mask, Rail; public long Amount; public double Since, Wire = -1; public string For = ""; public List<int> Posted = new(); public Dictionary<int, double> Sent = new(); /* the towns it has been written to, and when */
}

/// <summary>Small things the hands and head do on top of whatever the rest of the body is at.</summary>
public enum Gest : byte { None, MaskOn, MaskOff, Eat, Drink, Smoke, Bandage, Dress, Lamp, TipHat, Whistle, Salute, Point, Wave, Flinch, Shout, Pat, Lift }

/// <summary>What can be taken out of the pockets in a hurry.</summary>
public enum Item : byte { Mask, Food, Coffee, Whiskey, Tobacco, Medicine, Clothes, Lamp }

/// <summary>
/// The law. A rich town votes itself a police force in blue, with a chief, a detective and men who walk a beat. Everywhere
/// else there is a sheriff, who swears in whoever will take the badge. None of them knows where anybody is: they act on what
/// they see, what witnesses bring them and what comes down the wire. Big rewards bring hunters in on the train.
/// </summary>
public sealed partial class World
{
    public List<Warrant> Warrants = new(); public List<int> Cases = new();

    // ------------------------------------------------------------------ who is who

    public bool IsLaw(Person p) => p.Deputy || SlotOf(p)?.Trade == Trade.Lawman;
    public string LawName(Town t) => t == null ? "The law" : t.Police ? $"The {t.Name} police" : $"The sheriff of {t.Name}";
    public string RankOf(Person p)
    {
        if (p.Badge == 1) return "bounty hunter"; if (p.Badge == 2) return "railroad detective"; if (p.IsPlayer) return p.Deputy ? T(MeOf(p).BadgeTown)?.Police == true ? "patrolman" : "deputy" : null;
        if (SlotOf(p) is { Trade: Trade.Lawman } s && B(p.Job) is { Kind: BKind.Sheriff } b) { var i = b.Biz.Slots.IndexOf(s); return T(b.Town)?.Police == true ? i switch { 0 => "chief of police", 1 => "detective", 2 => "sergeant", _ => p.Female ? "police officer" : "patrolman" } : i == 0 ? "sheriff" : "deputy"; } return p.Deputy ? "deputy" : null;
    }
    /// <summary>Is this person in the blue coat and helmet just now? The detective never is.</summary>
    public bool InUniform(Person p) => p.IsPlayer ? p.Deputy && T(MeOf(p).BadgeTown)?.Police == true && !MeOf(p).Masked : p.Duty && SlotOf(p)?.Trade == Trade.Lawman && B(p.Job) is { Kind: BKind.Sheriff } b && T(b.Town)?.Police == true && b.Biz.Slots.Count > 1 && b.Biz.Slots[1].Worker != p.Id;

    static int GarbOf(Person p) => p.Shirt | p.Pants << 4 | p.Coat << 7 | p.Hat << 10 | p.HatColor << 14 | p.CoatColor << 17 | p.Hair << 20 | p.HairStyle << 23 | p.Boots << 27;
    /// <summary>Would this person have no idea who is behind the kerchief?</summary>
    public bool Faceless(Person q) => Me.Masked && !Me.InOnIt.Contains(q.Id);

    long Posted(int who, bool mask, int town) { long n = 0; foreach (var w in Warrants) if (w.Who == who && w.Mask == mask && w.Posted.Contains(town)) n += w.Amount; return n; }
    /// <summary>What the law of a town would take somebody in for, going by the face they are showing.</summary>
    public long PriceOn(Person q, int town) { using var served = As(q); return !q.IsPlayer ? q.Bounty : Posted(You, Me.Masked, town); }
    public IEnumerable<Town> PostedIn(bool mask) => Towns.Where(t => Posted(You, mask, t.Id) > 0);
    /// <summary>0 nothing, then one for each rung of the ladder in Lockdown.cs, up to seven.</summary>
    public static int Stars(long price) => price <= 0 ? 0 : Math.Max(1, Rung(price));


    // ------------------------------------------------------------------ warrants

    void LawLearns(WorldEvent e, Town t)
    { using var served = As(e.Who);
        if (e.Solved || t == null) return; e.Solved = true; if (e.Who == You && !e.Masked) Me.Fresh = 0; var c = P(e.Who); if (c is not { Alive: true }) return; var mask = e.Masked && c.IsPlayer; var w = Warrants.Find(x => x.Who == c.Id && x.Mask == mask && x.Town == t.Id); if (w == null) Warrants.Add(w = new Warrant { Who = c.Id, Mask = mask, Town = t.Id, Since = Time, Posted = [t.Id] });
        w.Amount += e.Amount; w.Since = Time; w.For = Charge(e.Kind); if (e.Kind == Ev.TrainRobbed) w.Rail = true; if (w.Amount >= 1500 && w.Posted.Count < Towns.Count && w.Wire < 0) w.Wire = Time + (t.Police ? 60 : 200);
        if (mask) { Me.MaskBounty += e.Amount; Happen(Ev.Bounty, $"{LawName(t)} {(t.Police ? "are" : "is")} looking for a masked stranger, {Goods.Money(Me.MaskBounty)} reward. Nobody can say who.", 0.45f, e.X, e.Y, town: t.Id); Toast($"{t.Name} wants the masked stranger: {Goods.Money(Posted(You, true, t.Id))}. Nobody knows it is you."); }
        else { c.Bounty += e.Amount; if (c.Bounty >= 2000 && Stars(c.Bounty) > Stars(c.Bounty - e.Amount)) Happen(Ev.Bounty, $"{t.Name} has posted {Goods.Money(c.Bounty)} for {c.Full}, wanted {(c.Bounty > 8000 ? "dead or alive" : "for questioning")}.", 0.5f, e.X, e.Y, c.Id, town: t.Id); if (c.IsPlayer) { Toast($"You are wanted in {t.Name}: {Goods.Money(Posted(You, false, t.Id))} on your head"); if (c.Deputy) { c.Deputy = false; Me.BadgeTown = -1; Toast("They take your badge back."); } } }
        if (c.IsPlayer) _alarm = true; if (c.IsPlayer && Time - e.Time < 20) Seen(c); if (e.X > 0 && TownAt(e.X, e.Y) == t && !Cases.Contains(e.Id)) Cases.Add(e.Id); if (e.Amount >= 6000 && !t.Police && Time - e.Time < 240) Posse(t, c, e);
    }
    /// <summary>What the notice says somebody did, worst first.</summary>
    public string ChargesOn(int who, bool mask) => string.Join(", ", Warrants.Where(w => w.Who == who && w.Mask == mask && w.For != "").OrderByDescending(w => w.Amount).Select(w => w.For).Distinct().Take(3));

    /// <summary>For the tests: the law of a town hears of something at once.</summary>
    public void Cheat(WorldEvent e, int town = 0) => LawLearns(e, Towns[town]);
    static string Charge(Ev k) => k switch { Ev.Killing => "murder", Ev.ShopRobbery => "armed robbery", Ev.Robbery => "highway robbery", Ev.TrainRobbed => "train robbery", Ev.StageRobbed => "holding up a stagecoach", Ev.Wire => "cutting the telegraph", Ev.Assault => "assault", Ev.Theft => "theft", Ev.Fight => "disturbing the peace", Ev.Escape => "breaking jail", _ => "mischief" };

    /// <summary>Strikes out what is against somebody, everywhere or in one town, and adds up what is left.</summary>
    void Clear(Person p, int town = -1, bool mask = false) { Warrants.RemoveAll(w => w.Who == p.Id && w.Mask == mask && (town < 0 || w.Posted.Contains(town))); Tally(p); }
    void Tally(Person p) { using var served = As(p); long n = 0, m = 0; foreach (var w in Warrants) if (w.Who == p.Id) { if (w.Mask) m += w.Amount; else n += w.Amount; } p.Bounty = n; if (p.IsPlayer) { Me.MaskBounty = m; _alarm = true; } }

    /// <summary>Somebody has put a name to the mask. Everything the masked stranger did is now yours.</summary>
    void Unmask(Person by, string how)
    {
        Me.Suspect = 0; if (Me.MaskBounty <= 0) return; var t = T(by?.Town ?? 0) ?? Towns[0]; foreach (var w in Warrants.ToList()) if (w.Who == You && w.Mask) { w.Mask = false; if (Warrants.Find(x => x != w && x.Who == You && !x.Mask && x.Town == w.Town) is { } o) { o.Amount += w.Amount; foreach (var i in w.Posted) if (!o.Posted.Contains(i)) o.Posted.Add(i); Warrants.Remove(w); } } foreach (var e in Events) if (e.Who == You && e.Masked) { e.Masked = false; e.Text = e.Text.Replace("A masked stranger", Player.Name).Replace("a masked stranger", Player.Name); }
        Tally(Player); Toast($"{how} The masked stranger has a name now: yours. {Goods.Money(Player.Bounty)}."); Happen(Ev.Bounty, $"The masked stranger is {Player.Name}. {how}", 0.8f, Player.X, Player.Y, You, by?.Id ?? -1, town: t.Id); Me.Journal.Add($"{Cal.Date(Day)}: they know who wore the kerchief.");
    }

    // ------------------------------------------------------------------ the kerchief

    /// <summary>Pulls the kerchief up or down. Whoever is looking has seen both faces.</summary>
    public void SetMask(bool on)
    {
        var me = Player; if (Me.Masked == on) return; var eyes = new List<Person>(); foreach (var q in PeopleNear(me.X, me.Y, 18)) if (!q.IsPlayer && q.Alive && q.Pose != Pose.Sleep && q.Age(Day) > 7 && Looking(q, me, 18)) eyes.Add(q);
        var known = eyes.Find(IsLaw) ?? eyes.Find(q => q.Quarry == You); Me.Masked = on; Me.Noticed = 0; foreach (var q in eyes) if (!Me.InOnIt.Contains(q.Id)) Me.InOnIt.Add(q.Id); if (Me.MaskBounty > 0 && known != null) { Unmask(known, $"{known.Name} was watching when you {(on ? "covered" : "bared")} your face."); Hail(known); return; }
        if (Me.MaskBounty > 0 && eyes.Find(q => q.Adult(Day) && q.Honest > 0.4f && q.LikeOf(You) < 0.45f && q.Gang < 0) is { } teller && Find(teller.Town, BKind.Sheriff) is { } s) { AbortHauls(teller); Do(teller, "running for the sheriff", In(s.Id, Spot.Customer, -1, true), new PlanStep(Step.Report) { A = -1, B = 1, C = You }); Toast($"{Cap(Describe(teller))} saw your face, and is off to tell."); return; }
        Toast(on ? eyes.Count == 0 ? "Nobody saw you pull it up. With this on, you are nobody." : $"{Cap(Describe(eyes[0]))} saw you pull it up, and will know you." : eyes.Count == 0 ? "Nobody saw. You are yourself again." : $"{Cap(Describe(eyes[0]))} saw you take it off.");
    }
    static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>Is somebody awake, turned this way and with a clear view? The dark shortens it, and a lamp in your hand undoes that.</summary>
    bool Looking(Person q, Person at, float range)
    { using var served = As(at);
        var d = Vector2.Distance(q.Pos, at.Pos); if (at.In < 0 && Night) range *= at.IsPlayer && !Me.Lamp ? LampNear(at.X, at.Y) ? 0.6f : 0.34f : 0.75f; if (at.IsPlayer && Ctl.Crouch && Vel.LengthSquared() < 9) range *= 0.7f; if (d > range || q.Pose == Pose.Sleep || q.JailUntil > Time || q.Captor >= 0) return false;
        if (d > 3.5f) { var a = MathF.Atan2(at.Y - q.Y, at.X - q.X) - q.Dir; a = MathF.Abs(MathF.IEEERemainder(a, MathF.Tau)); if (a > 1.75f) return false; } return Sees(q, at);
    }
    bool LampNear(float x, float y) { if (NearestTown(x, y, out var d) is not { } t || d > t.Zone + 20) return false; for (var i = 0; i < t.LampX.Count; i++) if ((t.LampX[i] - x) * (t.LampX[i] - x) + (t.LampY[i] - y) * (t.LampY[i] - y) < 81 && Burning(t, i)) return true; return false; }

    // ------------------------------------------------------------------ eyes on the player

    void Seen(Person me) { using var served = As(me); Me.SeenAt = Time; Me.SeenX = me.X; Me.SeenY = me.Y; Me.SeenIn = me.In; Me.SeenLevel = me.Level; }
     
    /// <summary>Is the player making off, on foot or otherwise?</summary>
    bool Running => MathF.Max(Vel.Length(), MathF.Abs(Pace)) > 1.3f;

    /// <summary>Who can see the player, and what they make of it. Nobody with a badge acts on anything that does not pass through here.</summary>
    void Watch()
    {
        if (_alarm) SetAlerts(); if (++_watch % 3 != 0) return; var dt = Dt * 3; var me = Player; if (Away || me is not { Alive: true } || me.JailUntil > Time || Aboard) { Heat = 0; return; } var town = TownAt(me.X, me.Y); float rate = 0; var sly = Knacks.Notice(Able(Knack.Stealth)); Person eye = null; var heat = 0; var armed = me.Drawn && Goods.IsGun(me.Weapon) && me.FoeUntil < Time && me.In < 0; var same = !Me.Masked && Me.MaskBounty > 0 && GarbOf(me) == Me.MaskGarb && Time - Me.MaskAt < 2880;
        foreach (var q in PeopleNear(me.X, me.Y, 48))
        {
            if (q.IsPlayer || !q.Alive || q.Surrender > 0) continue; var k = q.Plan.Count > 0 ? q.Plan[0] : null; var after = k != null && k.A == You && k.K is Step.Arrest or Step.Attack; var law = IsLaw(q) || q.Quarry == You; if (!law && (_watch + q.Id) % 4 != 0) continue; var range = law ? 46 : 22; if (!Looking(q, me, range)) continue;
            if (q.Adult(Day)) { Me.SpotAt = Time; Me.SpotX = me.X; Me.SpotY = me.Y; Me.SpotMask = Me.Masked; } var grade = q.Quarry == You ? 3 : GradeIn(q.Town, Me.Masked); if (!law && (grade < 7 || !q.Adult(Day) || q.Gang >= 0 || WithMe(q) || q.LikeOf(You) > 0.3f)) continue; if (after) { Seen(me); heat = 3; continue; } if (me.Deputy && q.Quarry != You && !Me.Masked) continue;
            var price = q.Quarry == You ? q.QuarryMask == Me.Masked ? Me.Masked ? Me.MaskBounty : me.Bounty : 0 : PriceOn(me, q.Town); var near = 1 - Vector2.Distance(q.Pos, me.Pos) / range; var r = price >= 300 ? near * (0.22f + Math.Min(price, 24000) / 24000f * 0.5f) * Keen[grade] * (law ? 1 : 1.6f) * (Me.Masked ? 1 : 1 - 0.6f * Me.Fresh) * sly : Me.Masked && q.Quarry < 0 && town != null ? near * 0.22f * sly : armed && town?.Police == true ? near * 0.3f : 0; if (same && Posted(You, true, q.Town) > 0) Me.Suspect += near * near * 0.035f * dt * sly; if (r > rate) { rate = r; eye = q; }
        }
        if (eye != null) NoticedBy = eye.Id; if (eye != null && Me.Noticed > 0.3f && Time - _stare > 7 && eye.Plan.Count > 0 && eye.Plan[0].K is Step.Go or Step.Wait && (eye.Quarry == You || GradeIn(eye.Town, Me.Masked) >= 2)) { _stare = Time; eye.Path = null; eye.Plan.Insert(0, Wait(3.5f)); eye.Dir = MathF.Atan2(me.Y - eye.Y, me.X - eye.X); } Me.Noticed = rate > 0 ? Math.Min(1, Me.Noticed + rate * dt) : Math.Max(0, Me.Noticed - 0.10f * dt); if (heat == 0 && Time - Me.SeenAt < 60) foreach (var q in People) if (q.Alive && !q.IsPlayer && q.Plan.Count > 0 && q.Plan[0] is { K: Step.Arrest } && q.Plan[0].A == You) { heat = 2; break; } if (heat == 0 && Me.Noticed > 0.04f) heat = 1; Heat = heat;
        if (Me.Suspect >= 1 && same) { var by = eye ?? People.Find(q => q.Alive && IsLaw(q) && !q.IsPlayer && q.Town == (town?.Id ?? 0)); Unmask(by, "Same coat, same hat: somebody at the station put two and two together."); if (by != null && Looking(by, me, 46)) Hail(by); return; } if (Me.Noticed < 1 || eye == null) return;
        if (!IsLaw(eye) && eye.Quarry != You) { Cry(eye); Me.Noticed = 0; return; } if (PriceOn(me, eye.Town) >= 300 || eye.Quarry == You) { Hail(eye); Me.Noticed = 0; return; }
        // nothing against you yet, only the look of you
        if (Time - _told > 30) { _told = Time; Me.Noticed = 0.55f; Say(eye, Me.Masked ? R.Pick(new[] { "You! Take that rag off your face.", "Let's see who's under there. Off with it.", "Nobody goes masked in this town." }) : R.Pick(new[] { "Put the gun away. There's an ordinance.", "Holster that. This is a city, not a range.", "Iron out of sight, friend." }), 6); Gesture(eye, Gest.Point, 1.6f); eye.Dir = MathF.Atan2(me.Y - eye.Y, me.X - eye.X); if (eye.Plan.Count > 0) eye.Plan.Insert(0, Wait(6)); Toast(Me.Masked ? "An officer wants your face bare. Take the kerchief off, or be gone." : "Guns are not carried openly here. Put it away."); return; }
        var e = Happen(Ev.Fight, Me.Masked ? $"A masked stranger would not show a face to {eye.Name} {Where(me)}." : $"{me.Name} would not put a gun away when told {Where(me)}.", 0.25f, me.X, me.Y, You); e.Amount = 500; e.Masked = Me.Masked; LawLearns(e, T(eye.Town)); Me.Noticed = 0; Hail(eye);
    }

    /// <summary>One of them has recognised you. In a city that means a whistle, and every officer in earshot comes running.</summary>
    void Hail(Person by)
    {
        if (by.Plan.Count > 0 && by.Plan[0] is { K: Step.Arrest or Step.Attack } && by.Plan[0].A == You) return; var me = Player; Seen(me); After(by); if (by.Quarry == You) { Toast($"{by.Name} has come a long way to find you."); return; } if (T(by.Town)?.Police == true) { Emit(Fxk.PoliceWhistle, by.X, by.Y); Gesture(by, Gest.Whistle, 1.3f); } else Say(by, R.Pick(new[] { "That's the one!", "Hey! You!", "Stop right there!" }), 4);
        foreach (var q in PeopleNear(by.X, by.Y, T(by.Town)?.Police == true ? 120 : 60).ToList()) if (q != by && q.Alive && !q.IsPlayer && IsLaw(q) && q.Pose != Pose.Sleep && q.JailUntil < Time && q.Surrender <= 0 && !(q.Plan.Count > 0 && q.Plan[0].K is Step.Attack or Step.Arrest or Step.Escort)) After(q);
        void After(Person q) { if (q.In == q.Home && q.Pose == Pose.Sleep) return; AbortHauls(q); if (q.Quarry < 0) q.Duty = true; Do(q, $"going after {(Me.Masked ? "a masked stranger" : me.Name)}", new PlanStep(Step.Arrest) { A = You }); }
    }

    // ------------------------------------------------------------------ pursuit and arrest

    int ArrestStep(Person p, PlanStep s)
    {
        var o = P(s.A); if (o is not { Alive: true } || o.JailUntil > Time || o.Captor >= 0 && o.Captor != p.Id) { p.Drawn = false; return 1; } if (o.IsPlayer) { if (Away) { p.Drawn = false; return 1; } return Chase(p, s, o); } if (o.Bounty <= 0 || s.T > 120) { p.Drawn = false; return 1; } var d = Vector2.Distance(p.Pos, o.Pos);
        if (o.In != p.In || o.Level != p.Level || d > (s.C == 0 ? 12 : 2.2f)) { if (R.Chance(0.1f)) p.Path = null; var r = Travel(p, o.In, o.Level, o.Pos, true); return r < 0 ? 1 : 0; }
        if (s.C == 0) { s.C = 1; s.T = 0; p.Drawn = true; Say(p, $"{o.Last}! Hands where I can see them!", 5); var odds = 0; foreach (var q in PeopleNear(o.X, o.Y, 22)) if (q != p && q.Alive && IsLaw(q)) odds++; else if (q != o && q.Alive && q.Gang >= 0 && q.Gang == o.Gang) odds--; var nerve = o.Brave + o.Skill[(int)Trade.Outlaw] * 0.4f + o.Bounty / 80000f - odds * 0.15f - 0.14f + R.Gauss() * 0.18f; if (nerve is > 0.86f and < 1.1f && o.Health > 50 && d > 4) { Say(o, R.Pick(new[] { "Not today!", "You'll have to catch me!", "Hell with this!" }), 3); Panic(o, p.X, p.Y); s.C = 0; s.T = 20; return 0; } if (nerve >= 1.1f && Armed(o)) { _aggressor.Add(o.Id); React(o, p); Do(p, $"shooting it out with {o.Name}", new PlanStep(Step.Attack) { A = o.Id }); return 0; } AbortHauls(o); o.Plan.Clear(); o.Surrender = 20; return 0; }
        p.Pose = Pose.Aim; p.Dir = MathF.Atan2(o.Y - p.Y, o.X - p.X); if (s.T < 3) return 0; Bind(o, p); p.Plan.Insert(1, new PlanStep(Step.Escort) { A = o.Id }); p.Drawn = false; return 1;
    }
    /// <summary>Somebody who has a gun out, or has just used one.</summary>
    bool Dangerous(Person p) => p.Drawn && Goods.IsGun(p.Weapon) && p.Surrender <= 0;
    void Bind(Person o, Person by) { if (o.Riding >= 0) Dismount(o); if (o.Driving >= 0) LeaveWagon(o); AbortHauls(o); o.Plan.Clear(); o.Path = null; o.Surrender = 0; o.Drawn = false; o.Captor = by.Id; o.Pose = Pose.Bound; o.Doing = "under arrest"; }

    /// <summary>Walks a prisoner to the cells. They go on foot through the street, where everybody can see it.</summary>
    int EscortStep(Person p, PlanStep s)
    {
        var o = P(s.A); if (o is not { Alive: true } || o.Captor != p.Id) return 1; var b = Cells(p); if (b == null) { o.Captor = -1; return 1; } p.Doing = $"taking {o.Name} in"; if (s.T > 900) { Jail(o, p, b); return 1; } var gap = Vector2.Distance(p.Pos, o.Pos); if (gap > 7 && p.In == o.In) { p.Pose = Pose.Stand; return 0; }
        var sp = PickSpot(b, Spot.Cell, o.Id % 3, o); var at = b.ToWorld(sp.U, sp.V); if (p.In != b.Id || Vector2.Distance(p.Pos, at) > 2.4f) { var r = Travel(p, b.Id, sp.Level, at, false); return r < 0 ? 1 : 0; } if (o.In != b.Id) { p.Pose = Pose.Stand; return 0; } Jail(o, p, b); return 1;
    }
    Building Cells(Person p) { Building best = null; var bd = float.MaxValue; foreach (var b in Buildings) if (b.Kind == BKind.Sheriff && b.Done && !b.Ruined && b.Biz is { Closed: false }) { var d = Vector2.Distance(b.Center, p.Pos); if (d < bd) { bd = d; best = b; } } return best; }

    /// <summary>A prisoner follows whoever took them. False once they are loose.</summary>
    bool Led(Person p)
    {
        var c = P(p.Captor); var d = c == null ? 999 : Vector2.Distance(c.Pos, p.Pos); if (c is not { Alive: true } || c.JailUntil > Time || d > 36) { p.Captor = -1; p.Plan.Clear(); if (c != null) { Happen(Ev.Escape, $"{p.Name} slipped away from {c.Name} {Where(p)}.", 0.45f, p.X, p.Y, p.Id, c.Id); Panic(p, c.X, c.Y); } return false; }
        if (c.In != p.In || c.Level != p.Level || d > 1.9f) { if (R.Chance(0.15f)) p.Path = null; var back = c.In == p.In ? c.Pos - new Vector2(MathF.Cos(c.Dir), MathF.Sin(c.Dir)) * 1.1f : c.Pos; Travel(p, c.In, c.Level, back, d > 5 || c.Riding >= 0); } p.Pose = Pose.Bound; return true;
    }

    /// <summary>After the player. They run to where they last saw you, look about for a while, and give it up.</summary>
    int Chase(Person p, PlanStep s, Person o)
    { using var served = As(o);
        var hunter = p.Quarry == You; var price = hunter ? p.QuarryMask == Me.Masked ? Me.Masked ? Me.MaskBounty : o.Bounty : 0 : PriceOn(o, p.Town); var d = Vector2.Distance(p.Pos, o.Pos); var sees = d < 60 && Looking(p, o, 60); var grade = hunter ? 0 : GradeIn(p.Town, Me.Masked); var shoot = Fired || grade >= 4;
        if (price <= 0) { p.Drawn = false; if (sees && d < 25 && !Me.Masked && Me.MaskBounty > 0) { Say(p, R.Pick(new[] { "You there. Seen a fellow with a rag on his face?", "Which way did the masked one go?", "Clear the street! Anybody see a man in a kerchief?" }), 5); p.Dir = MathF.Atan2(o.Y - p.Y, o.X - p.X); } return 1; }
        if (sees) { Seen(o); s.X = s.Y = 0; if (d < 9 && Dozing) Rouse("The law is standing over your bed.", true); } else if (Time - Me.SeenAt > (hunter ? 45 : grade >= 5 ? 150 : grade >= 4 ? 100 : 60)) { p.Drawn = false; Say(p, R.Pick(new[] { "Gone. Damn it.", "Lost the trail.", "Can't have got far." }), 4); if (hunter) p.TipAt = -1e9; return 1; }
        if (!sees)
        {
            p.Drawn = false; var last = new Vector2(Me.SeenX, Me.SeenY); if (s.X == 0 && (p.In != Me.SeenIn || Vector2.Distance(p.Pos, last) > 3)) { var go = Travel(p, Me.SeenIn, Me.SeenLevel, last, true); if (go >= 0) return 0; }
            if (s.X == 0 || Vector2.Distance(p.Pos, new(s.X, s.Y)) < 2.5f || R.Chance(0.004f)) { var r = 9 + (float)(Time - Me.SeenAt) * 0.7f; var a = R.F(0, MathF.Tau); int x = (int)(last.X + MathF.Cos(a) * r), y = (int)(last.Y + MathF.Sin(a) * r); NearestOpen(ref x, ref y, 6); s.X = x + 0.5f; s.Y = y + 0.5f; p.Path = null; if (R.Chance(0.35f)) Say(p, R.Pick(new[] { "Check the alleys.", "Where'd they go?", "Try round the back.", "Keep looking." }), 3); }
            Travel(p, -1, 0, new(s.X, s.Y), R.Chance(0.5f)); return 0;
        }
        var down = o.Health < 45 && d < 2.6f && o.In == p.In; if (shoot && !down && o.Surrender <= 0 && !Ctl.Surrender && Armed(p) && o.In == p.In && o.Level == p.Level && d < Stats(p, p.Weapon).range * 0.7f) { if (s.C == 0) Say(p, R.Pick(new[] { "There! Open fire!", "Shoot!", "That's the one! Bring them down!" }), 4); goto force; } if (!down && (o.In != p.In || o.Level != p.Level || d > (s.C == 0 ? grade == 3 ? 30 : 12 : 2.2f))) { if (R.Chance(0.1f)) p.Path = null; var r = Travel(p, o.In, o.Level, o.Pos, true); if (s.C == 1 && o.Surrender <= 0 && (s.T > 7 || grade == 3 && s.T > 1.4f && Running)) goto force; return r < 0 ? 1 : 0; }
        if (s.C == 0) { s.C = 1; s.T = 0; p.Drawn = true; o.FoeId = p.Id; o.FoeUntil = Time + 4; Say(p, hunter ? $"{(Me.Masked ? "You, in the kerchief" : o.Name)}. {Goods.Money(price)} says you're coming with me." : grade == 3 && d > 12 ? "Stand still, or we shoot!" : Me.Masked ? "You, in the kerchief! Hands up!" : $"{o.Last}! Hands where I can see them!", 5); if (hunter || Time - _found > 25) Toast($"{(hunter ? p.Name : T(p.Town)?.Police == true ? "The police have" : "The law has")}{(hunter ? " has a gun on you" : " found you")}. Hold H to surrender, or make a run for it."); if (!hunter) _found = Time; p.Pose = Pose.Aim; return 0; }
        p.Dir = MathF.Atan2(o.Y - p.Y, o.X - p.X); p.Pose = Pose.Aim; if (o.Surrender > 0 || down) { if (s.T < 3) return 0; Jail(o, p); p.Drawn = false; return 1; } if (s.T <= 7 && !(grade == 3 && s.T > 1.4f && Running)) return 0;
    force: // a nightstick, until you shoot at them; from the third rung on for running, and above that for being seen at all
        var hard = Armed(p) && (shoot || (hunter ? price >= 15000 : grade >= 3) && (Dangerous(o) || Running)); if (hard) o.FoeId = p.Id; var fight = new PlanStep(Step.Attack) { A = You, C = hard ? 0 : 1, Dur = hard ? 40 : 18 }; p.Plan.Clear(); p.Plan.Add(fight); p.Plan.Add(new PlanStep(Step.Arrest) { A = You }); p.Path = null; p.Doing = $"bringing in {(Me.Masked ? "a masked stranger" : o.Name)}"; return 0;
    }

    public void Jail(Person o, Person by, Building b = null)
    { using var served = As(o);
        b ??= by == null || by.IsPlayer ? Cells(o) : Find(by.Town, BKind.Sheriff) ?? Cells(o); if (b == null) return; o.Captor = -1; if (o.IsPlayer && Me.Masked) { Me.Masked = false; Unmask(by, "They pulled the kerchief down to see who they had."); } var t = T(b.Town); var price = o.Bounty; var days = price < 1000 ? 0.4f : Math.Clamp(1 + price / 4000f, 1, 12);
        if (o.Riding >= 0) Dismount(o); if (o.Driving >= 0) LeaveWagon(o); var fine = Math.Min(o.Money, price / 2); o.Money -= fine; t.Treasury += fine; t.Took += fine; if (by != null && (by.Badge == 1 || by.IsPlayer) && price > 0) { var pay = Math.Min(price, t.Treasury); t.Treasury -= pay; by.Money += pay; Happen(Ev.Bounty, $"{by.Name} brought in {o.Name} and was paid {Goods.Money(pay)} by {t.Name}.", 0.55f, b.Center.X, b.Center.Y, by.Id, o.Id, b.Id, t.Id); if (by.IsPlayer) { using (As(by)) Toast($"Reward: {Goods.Money(pay)}"); Emit(Fxk.Coin, by.X, by.Y); } }
        o.JailAt = b.Id; o.JailUntil = Time + days * 1440; o.Surrender = 0; o.Drawn = false; o.FoeId = -1; o.Running = false; var bench = t.Police ? "The magistrate gave" : "The judge gave"; var text = days < 1 ? $"{o.Name} is sleeping it off in the {t.Name} cells." : $"{bench} {o.Name} {(days < 2 ? "a day" : $"{(int)days} days")} in the {t.Name} cells for {Warrants.Find(w => w.Who == o.Id && !w.Mask)?.For ?? "what was posted"}, and a fine of {Goods.Money(fine)}."; Clear(o); if (o.IsPlayer) { Clear(o, -1, true); foreach (var e in Events) if (e.Who == You) e.Solved = true; Me.InOnIt.Clear(); if (price > 0) Toast("What you were wanted for is settled. Nothing is held against you once you are out."); } o.Bounty = 0; _aggressor.Remove(o.Id);
        foreach (var g in Goods.Guns.Concat(Goods.Rounds)) if (o.Inv[(int)g] > 0 && o.IsPlayer) Move(o.Inv, b.Stock, g, o.Inv[(int)g]); if (o.IsPlayer) { if (o.Health < 45 || o.Bleed > 0) { o.Health = Math.Max(o.Health, 40); o.Bleed = 0; Toast("Somebody bandages you up in the cell."); } o.Weapon = G.Count; o.Loaded = 0; Me.Noticed = Me.Suspect = 0; Me.SeenAt = -1e9; } o.Plan.Clear(); var sp = o.IsPlayer && _seats.Count > 1 ? OwnCell(b, o) : PickSpot(b, Spot.Cell, o.Id % 3, o); var q = b.ToWorld(sp.U, sp.V); o.In = b.Id; o.Level = 0; if (o.IsPlayer || Vector2.Distance(o.Pos, q) > 4) { o.X = o.LastX = q.X; o.Y = o.LastY = q.Y; } o.Path = null; if (o.Job >= 0 && days > 2) Quit(o); Happen(Ev.Arrest, text, 0.5f, b.Center.X, b.Center.Y, by?.Id ?? -1, o.Id, b.Id, t.Id);
        if (o.IsPlayer) foreach (var s in _seats) if (!s.Left && s.Body != o.Id) Tell(P(s.Body), $"{o.First} is locked up in {t.Name}. Bail is {Goods.Money(BailOf(o))}, paid at the jail.");
    }

    // ------------------------------------------------------------------ an officer's day

    /// <summary>Whoever is on duty fetches food for the prisoners from a shop, and the town pays for it.</summary>
    List<PlanStep> FeedCells(Person p, Building b, Town t)
    {
        var held = People.Count(q => q.Alive && q.JailAt == b.Id && q.JailUntil > Time); if (held == 0) return null; if (p.In == b.Id) foreach (var f in Goods.Food) if (p.Inv[(int)f] > 1) Move(p.Inv, b.Stock, f, p.Inv[(int)f] - 1);
        if (Goods.Food.Sum(f => b.Stock[(int)f]) >= held * 2 || b.Biz.Slots.Exists(s => P(s.Worker) is { } o && o != p && o.Doing == "fetching food for the cells") || FoodShop(p, t) is not { } shop) return null; var g = MealOf(shop); var n = Math.Min(held * 4, Free(shop, g)); var cost = Math.Min(PriceIn(t.Id, g) * n, t.Treasury); if (n <= 0 || cost <= 0) return null; t.Treasury -= cost; p.Money += cost; p.Doing = "fetching food for the cells";
        return [In(shop.Id, Spot.Customer), new PlanStep(Step.Buy) { A = shop.Id, B = (int)g, C = n }, In(b.Id, Spot.Stand), Wait(3, Pose.Work)];
    }
    /// <summary>Prisoners eat what is in the jail's cupboard. If nobody has brought anything for days, the door is opened.</summary>
    void FeedPrisoners()
    {
        foreach (var p in People)
        {
            if (!p.Alive || p.JailUntil <= Time || p.Food > 0.5f || B(p.JailAt) is not { } b) continue; var g = Meal(b.Stock); if (g != G.Count) { Use(b.Stock, g, 1); p.Food = Math.Min(1, p.Food + 0.5f); Gesture(p, Gest.Eat, 1.5f); }
            else if (p.Food < 0.07f && !p.IsPlayer) { p.JailUntil = Time; p.Plan.Clear(); Happen(Ev.Escape, $"{p.Name} was let out of the {T(b.Town)?.Name} cells early. There was nothing left to feed them.", 0.4f, p.X, p.Y, p.Id, -1, b.Id); }
        }
    }

    List<PlanStep> LawDuty(Person p, Building b)
    {
        var t = T(b.Town); p.Duty = true; Person w = null; var bd = 230f;
        foreach (var q in People)
        {
            // somebody wanted has to be seen, or pointed out by someone in the street; and one badge does not go up against a whole gang
            if (!q.Alive || q.IsPlayer || q.Out || q.Bounty < 1500 || q.JailUntil > Time || q.Captor >= 0) continue; var d = Vector2.Distance(q.Pos, p.Pos); if (d >= bd || !(d < 45 && Looking(p, q, 45)) && !(Vector2.Distance(q.Pos, b.Center) < t.Zone && R.Chance(0.2f))) continue;
            var odds = 0; foreach (var o in PeopleNear(q.X, q.Y, 24)) if (o.Alive && q.Gang >= 0 && o.Gang == q.Gang) odds++; foreach (var o in PeopleNear(p.X, p.Y, 40)) if (o.Alive && IsLaw(o) && o.JailUntil < Time) odds--; if (odds > 0) continue; bd = d; w = q;
        }
        if (w != null && Goods.IsGun(p.Weapon)) { if (Rounds(p) < 6) BuyAmmo(p, b.Town); p.Doing = $"going after {w.Name}"; return [new PlanStep(Step.Arrest) { A = w.Id }]; }
        foreach (var _ in Everyone()) if (Player is var me && me.Alive && me.JailUntil < Time && Time - Me.SeenAt < 50 && PriceOn(me, t.Id) >= 300 && Vector2.Distance(new(Me.SeenX, Me.SeenY), b.Center) < 330) { p.Doing = "joining the search"; return [new PlanStep(Step.Arrest) { A = You }]; }
        if (FeedCells(p, b, t) is { } errand) return errand; if (AlarmDuty(p, b, t) is { } alarm) return alarm;
        if (Goods.IsGun(p.Weapon) && Rounds(p) < 12 && p.Money > 100) BuyAmmo(p, b.Town); Cases.RemoveAll(i => Time - Events[i].Time > 2880);
        foreach (var i in Cases) if (Events[i].Town == t.Id) { Cases.Remove(i); p.Doing = $"looking into the {Charge(Events[i].Kind)}"; return [new PlanStep(Step.Inspect) { A = i }]; }
        var n = b.Biz.Slots.FindIndex(s => s.Worker == p.Id); if (t.Police)
        {
            if (n == 0 && R.Chance(0.75f) || n == 1 && R.Chance(0.5f)) return null; var st = t.Streets[Math.Max(0, n < 0 ? R.I(t.Streets.Count) : n - 2 + (Day & 1)) % t.Streets.Count]; p.Doing = $"walking a beat on {st.Name}"; var plan = new List<PlanStep>(); var k = R.F(4, 14); for (var side = p.Id % 2 == 0 ? 1 : -1; k < st.Len - 4; k += R.F(24, 40), side = R.Chance(0.4f) ? -side : side)
            {
                var off = side * (st.Width / 2f + 1.5f); var at = st.AlongX ? new Vector2(st.X0 + k, st.Y0 + off) : new Vector2(st.X0 + off, st.Y0 + k); plan.Add(Go(at)); if (Hour is > 19.5f or < 6) foreach (var s in BuildingsNear(at.X, at.Y, 11)) if (s.Biz is { Closed: false } && s.Done && !OpenNow(s) && !Specs.Public(s.Kind)) { plan.Add(new PlanStep(Step.TryDoor) { A = s.Id }); break; } plan.Add(Wait(R.F(3, 9), R.Chance(0.7f) ? Pose.Baton : Pose.Stand)); if (plan.Count > 14) break;
            }
            return plan;
        }
        if (!R.Chance(n == 0 ? 0.45f : 0.65f)) return null; if (R.Chance(0.4f)) { p.Doing = "minding the street from the porch"; var d = b.DoorOut; return [Go(d + (b.DoorOut - b.DoorIn) * 0.3f), Wait(R.F(12, 30), Pose.Lean)]; }
        { p.Doing = "on patrol"; var s = t.Streets[R.I(t.Streets.Count)]; var k = R.F(4, s.Len - 4); var a = s.AlongX ? new Vector2(s.X0 + k, s.Y0 + 4) : new Vector2(s.X0 + 4, s.Y0 + k); var plan = new List<PlanStep> { Go(a), Wait(R.F(5, 15)) }; if (Night && Find(t.Id, BKind.Saloon, true) is { } sal) { plan.Add(In(sal.Id, Spot.Customer)); plan.Add(Wait(12)); } return plan; }
    }

    /// <summary>Shops are tried at night, to see that they are locked and that nobody is inside.</summary>
    int TryDoorStep(Person p, PlanStep s)
    {
        var b = B(s.A); if (b == null || b.Ruined) return 1; if (p.In >= 0 || Vector2.Distance(p.Pos, b.DoorOut) > 0.9f) { var r = Reach(p, s, b.DoorOut, 0.9f); return r < 0 ? 1 : 0; } p.Dir = b.DirOf(0, 1); p.Pose = Pose.Knock; if (s.C == 0) { s.C = 1; Emit(Fxk.Rattle, p.X, p.Y); }
        if (s.T < 3) return 0; foreach (var _ in Everyone()) if (Player is var me && me.In == b.Id && Locked(b) | _forced.Contains(b.Id) && b.Biz?.Owner != You && me.Job != b.Id) { Say(p, "Who's in there? Come out!", 5); var e = Happen(Ev.Theft, $"{(Me.Masked ? "A masked stranger" : me.Name)} was found inside {NameOf(b)} after closing.", 0.4f, p.X, p.Y, You, place: b.Id); e.Amount = 1600; e.Masked = Me.Masked; LawLearns(e, T(p.Town)); Hail(p); } return 1;
    }

    /// <summary>Goes to where it happened, has a look, and asks whoever was there.</summary>
    int InspectStep(Person p, PlanStep s)
    { using var served = As(Events[s.A].Who);
        var e = Events[s.A]; if (s.C == 0) { var inn = e.Place >= 0 && B(e.Place) is { Ruined: false, Project: < 0 } pb && pb.Contains(e.X, e.Y, 1) ? e.Place : -1; if (p.In != inn || Vector2.Distance(p.Pos, new(e.X, e.Y)) > 2.5f) { var r = Reach(p, s, new(e.X, e.Y), 2.5f, inn); return r < 0 ? 1 : 0; } p.Pose = s.T % 8 < 4.5f ? Pose.Crouch : Pose.Write; if (s.T < 9) return 0; s.C = 1; s.T = 0; s.B = -1; foreach (var q in PeopleNear(p.X, p.Y, 34)) if (q != p && !q.IsPlayer && q.Alive && q.Adult(Day) && q.Pose != Pose.Sleep && q.Knows.Contains(e.Id) && (s.B < 0 || q.Honest > P(s.B).Honest)) s.B = q.Id; return s.B < 0 ? 1 : 0; }
        var w = P(s.B); if (w is not { Alive: true } || s.T > 40) return 1; if (w.In != p.In || w.Level != p.Level || Vector2.Distance(w.Pos, p.Pos) > 2) { var r = Travel(p, w.In, w.Level, w.Pos, false); return r < 0 ? 1 : 0; } if (s.C == 1) { s.C = 2; s.T = 0; Say(p, R.Pick(new[] { "Tell me what you saw.", "From the beginning, if you please.", "Which way did they go?" }), 4); if (w.Plan.Count > 0) w.Plan.Insert(0, Wait(8, Pose.Talk)); else w.Plan.Add(Wait(8, Pose.Talk)); w.Dir = MathF.Atan2(p.Y - w.Y, p.X - w.X); } p.Pose = Pose.Write; p.Dir = MathF.Atan2(w.Y - p.Y, w.X - p.X); if (s.T < 7) return 0;
        Say(w, e.Masked ? R.Pick(new[] { "Had a rag over the face. Could have been anybody.", "I never saw a face. Just the eyes." }) : R.Pick(new[] { "I'd know that face anywhere.", "I saw the whole thing." }), 4); if (!e.Solved) LawLearns(e, T(p.Town)); else if (e.Masked && e.Who == You) { if (Me.InOnIt.Contains(w.Id) && w.LikeOf(You) < 0.4f) Unmask(p, $"{w.Name} told {p.Name} who it was."); else Me.Suspect += 0.12f; } return 1;
    }

    /// <summary>The sheriff calls for riders. They come because they are brave, or angry, or bored.</summary>
    void Posse(Town t, Person after, WorldEvent e)
    {
        var l = new List<Person>(); foreach (var p in PeopleNear(t.CX, t.CY, t.Zone + 40)) if (p.Alive && !p.IsPlayer && p != after && p.Town == t.Id && p.Adult(Day) && p.Age(Day) < 58 && p.Gang < 0 && p.Brave + p.LikeOf(after.Id) * -0.2f > 0.6f && Goods.IsGun(p.Weapon) && Rounds(p) > 3 && p.Health > 70 && p.Pose != Pose.Sleep && p.JailUntil < Time && p.Bounty <= 0 && !(p.Plan.Count > 0 && p.Plan[0].K is Step.Attack or Step.Arrest)) l.Add(p); if (l.Count < 2) return;
        l = l.OrderByDescending(p => p.Brave + R.F(0, 0.2f)).Take(5).ToList(); foreach (var p in l) { p.Deputy = true; p.DutyUntil = Day + 1; AbortHauls(p); Do(p, "riding with the posse", after.IsPlayer ? new PlanStep(Step.Arrest) { A = You } : Go(new(e.X + R.F(-6, 6), e.Y + R.F(-6, 6)), true), after.IsPlayer ? Wait(2) : new PlanStep(Step.Arrest) { A = after.Id }); if (R.Chance(0.4f)) Say(p, R.Pick(new[] { "I'm in.", "Saddle up!", "Let's get this done." }), 4); } Happen(Ev.Bounty, $"{l.Count} riders have been sworn in at {t.Name} to go after {(e.Masked ? "the masked stranger" : after.Name)}.", 0.6f, t.CX, t.CY, l[0].Id, after.Id, town: t.Id); if (after.IsPlayer) Toast($"{t.Name} is raising a posse: {l.Count} riders.");
    }

    // ------------------------------------------------------------------ badges

    /// <summary>A small town pins a badge on whoever asks for one. That is sometimes a mistake.</summary>
    void Muster(Town t, Building office)
    {
        var have = 0; foreach (var p in People) if (p.Deputy && p.Town == t.Id && p.Alive && !p.IsPlayer) { have++; if (p.DutyUntil < Day) { p.Deputy = p.Duty = false; have--; } } if (t.Police && t.Alert < 5 || t.Treasury < 4000) return; var trouble = Day - t.LastCrimeDay < 3 || t.Fear > 0.3f || People.Exists(p => p.Alive && p.Bounty >= 4000 && p.JailUntil < Time && Vector2.Distance(p.Pos, new(t.CX, t.CY)) < 600); var want = trouble ? 1 + t.Pop / 60 : 0; if (t.Alert >= 4) want = Math.Max(want, t.Alert switch { 4 => 2 + t.Pop / 60, 5 => 2 + t.Pop / 30, 6 => 3 + t.Pop / 25, _ => 4 + t.Pop / 18 }); if (have >= want) return;
        Person best = null; var bs = t.Alert >= 5 ? 0.6f : 0.95f; foreach (var p in People) if (p.Alive && !p.IsPlayer && p.Town == t.Id && p.Job < 0 && p.Gang < 0 && !p.Deputy && p.Adult(Day) && p.Age(Day) < 62 && p.Bounty <= 0 && p.JailUntil < Time && p.Quarry < 0 && p.Health > 60) { var s = p.Brave + (Goods.IsGun(p.Weapon) ? 0.2f : 0) + (p.Money < 500 ? 0.2f : 0) + p.Ambition * 0.2f + R.F(0, 0.15f); if (s > bs) { bs = s; best = p; } } if (best == null) return;
        best.Deputy = true; best.DutyUntil = Day + R.I(3, 8); if (!Goods.IsGun(best.Weapon)) foreach (var g in Goods.Guns) if (office.Stock[(int)g] > 0) { Move(office.Stock, best.Inv, g, 1); foreach (var q in Armoury.Gun(g).Takes) if (Move(office.Stock, best.Inv, q, 12) > 0) break; best.Weapon = g; break; } Happen(Ev.Hired, $"{best.Name} put a hand up and is a deputy in {t.Name} now{(best.Honest < 0.35f ? ". Not everybody is comforted" : "")}.", 0.3f, office.Center.X, office.Center.Y, best.Id, town: t.Id);
    }

    /// <summary>A town that has grown rich stops making do with a sheriff.</summary>
    void Force(Town t, Building office)
    {
        if (Planned(t)) { Garrison(t, office); return; }
        if (!t.Police && (t.Kind == "city" || t.Pop > 150 && t.Treasury > 260000 && t.LampX.Count > 0 && t.Streets.Exists(s => s.Paved))) { t.Police = true; Happen(Ev.Election, $"{t.Name} has voted itself a police force, with helmets, numbered badges and a detective.", 0.7f, t.CX, t.CY, town: t.Id); NameStation(t, office); }
        if (t.Police && office.Biz.Slots.Count < 6 && t.Treasury > 40000) office.Biz.Slots.Add(new Slot { Trade = Trade.Lawman, Wage = 190, MinSkill = 0.1f, VacantDay = Day, Advertised = true });
    }
    /// <summary>Who keeps the peace when the territory begins: a force in the city, two men in a cow town, one anywhere else.</summary>
    void Found(Town t, Building office)
    {
        var l = office.Biz.Slots; if (t.Kind == "city") { t.Police = true; while (l.Count < 6) l.Add(new Slot { Trade = Trade.Lawman, Wage = 190, MinSkill = 0.1f, VacantDay = 0 }); NameStation(t, office); } else while (l.Count > (t.Kind == "cattle" ? 2 : 1)) l.RemoveAt(l.Count - 1);
    }
    void NameStation(Town t, Building b) { b.Biz.Name = b.Sign = $"{t.Name} Police"; b.MeshVersion++; }

    public string Enlist(Person by)
    {
        var me = Player; var t = T(by.Town); if (t == null) return "Not here."; if (me.Bounty > 0) return "With your name on that wall? I ought to lock you up for asking."; if (t.Police) { if (Standing(t.Id, You) < 0.04f || Me.Kills > 0 && Standing(t.Id, You) < 0.2f) return "The force takes men with references. Come back when people here speak well of you."; }
        me.Deputy = true; Me.BadgeTown = t.Id; Me.BadgeDay = Day; Happen(Ev.Hired, $"{me.Name} has been sworn in at {t.Name}.", 0.4f, me.X, me.Y, You, town: t.Id); Me.Journal.Add($"{Cal.Date(Day)}: took a badge in {t.Name}."); return t.Police ? "Raise your right hand. ...Here's your coat and helmet. A dollar ninety a day, and keep the buttons shined." : "Raise your right hand. That'll do. A dollar and a quarter a day, and bring your own gun.";
    }
    public string Resign() { Player.Deputy = false; Me.BadgeTown = -1; return "Leave the badge on the desk. No hard feelings."; }

    public (long price, bool mask) BribeFor(Person q) { var mask = Me.MaskBounty > Player.Bounty && Me.InOnIt.Contains(q.Id); var base_ = q.Quarry == You ? (q.QuarryMask ? Me.MaskBounty : Player.Bounty) * 5 / 4 : PriceOn(Player, q.Town) * 7 / 10; return (Math.Max(300, base_), mask); }
    public string Bribe(Person q)
    {
        var me = Player; var (c, _) = BribeFor(q); if (me.Money < c) return "You haven't got that kind of money."; if (q.Quarry == You) { me.Money -= c; q.Money += c; q.Quarry = -1; q.Badge = 0; q.Plan.Clear(); return "Well now. That's more than the notice says, and no digging. I never saw you."; }
        var t = T(q.Town); if (q.Honest < (t?.Police == true ? 0.46f : 0.52f) + Tongue * 0.6f) { Charmed(q, 0, true); me.Money -= c; q.Money += c; Clear(me, q.Town); Me.SeenAt = -1e9; return "That notice must have blown down in the wind. Mind it doesn't blow back up."; } var e = Happen(Ev.Theft, $"{me.Name} tried to buy {q.Name} off.", 0.35f, me.X, me.Y, You, q.Id); e.Amount = 800; LawLearns(e, t); return "You'd better not have just said that.";
    }

    // ------------------------------------------------------------------ taking people in yourself

    public string Collar(Person q)
    {
        var me = Player; if (q.Bounty < 300) return "There is nothing against them."; _aggressor.Remove(You); var nerve = q.Brave + q.Skill[(int)Trade.Outlaw] * 0.4f + q.Bounty / 60000f - (me.Drawn && Goods.IsGun(me.Weapon) ? 0.25f : 0) - (q.Health < 50 ? 0.4f : 0) - (q.Pose == Pose.Sleep ? 0.6f : 0) + R.Gauss() * 0.14f; if (q.Surrender <= 0 && nerve > 0.66f) { _aggressor.Add(q.Id); Say(q, R.Pick(new[] { "You'll have to drag me.", "Not today.", "Come and try it." }), 3); React(q, me); return $"{q.Name} is not coming quietly."; }
        Bind(q, me); var s = Cells(me); Toast($"You tie {q.Name}'s hands. Walk them to {(s != null ? NameOf(s) : "a jail")}{(s != null && T(s.Town) is { } t ? $" in {t.Name}" : "")}."); return null;
    }
    Person Captive() { foreach (var q in PeopleNear(Player.X, Player.Y, 12)) if (q.Captor == You && q.Alive) return q; return null; }

    // ------------------------------------------------------------------ hunters

    [System.Text.Json.Serialization.JsonPropertyName("LastHunter")] public int LastHunter0 = -4;
    (Person who, bool mask, long price) Prize(Vector2 from)
    {
        Person best = null; var mask = false; long top = 0; foreach (var p in People) if (p.Alive && !p.Out && p.JailUntil < Time && p.Captor < 0 && p.Bounty > top && Local(p.Pos, from)) { top = p.Bounty; best = p; } foreach (var _ in Everyone()) if (Me.MaskBounty > top && Player.Alive && Local(Player.Pos, from)) { top = Me.MaskBounty; best = Player; mask = true; } return (best, mask, top);
    }
    /// <summary>A big enough reward is read about in other places, and somebody who lives by such things gets off the train.</summary>
    void CallHunters(Building st, Func<Town, Trade, float, long, Person> arrive)
    {
        foreach (var w in Warrants) if (w.Rail && P(w.Who) is { Alive: true } robber) { w.Rail = false; for (var i = 0; i < 2; i++) { var p = arrive(T(st.Town), Trade.Lawman, 0.8f, 6000); Arm(p, i == 0 ? G.Auto : G.Pump); p.Badge = 2; Clad(p, () => { p.Hat = 2; p.HatColor = 3; p.Coat = 2; }); p.Quarry = robber.Id; p.QuarryMask = w.Mask; } Happen(Ev.Bounty, $"The railroad has sent two detectives of its own to {T(st.Town).Name}. They are not saying much.", 0.6f, st.Front.X, st.Front.Y, town: st.Town); return; }
        var (who, mask, price) = Prize(st.Front); if (who == null || price < 7000) return; using var served = As(SeatOf(who.Id) ?? _seats[0]); var mine = who.IsPlayer; var draw = mine ? Draw(Rung(price)) : (most: 1, gap: 7, chance: Math.Min(0.5f, 0.06f + price / 200000f), together: 1); var busy = People.Count(p => p.Alive && p.Quarry >= 0 && p.Badge == 1); if (busy >= draw.most || Day - LastHunter < draw.gap || !R.Chance(draw.chance)) return; LastHunter = Day; for (var each = Math.Min(draw.together, draw.most - busy); each > 0; each--) {
        var h = arrive(T(st.Town), Trade.Hunter, 0.7f, 7000); h.Female = R.Chance(0.12f); if (h.Female) h.First = Namer.First(R, true); Dress(h); Arm(h, R.Chance(0.6f) ? h.Id % 2 == 0 ? G.Bolt : G.Rifle : G.Shotgun); h.Badge = 1; Clad(h, () => { h.Hat = 1; h.HatColor = 3; h.Coat = 4; }); h.Quarry = who.Id; h.QuarryMask = mask; h.Nick ??= Namer.Nick(R, h); h.Doing = "come about a reward"; Happen(Ev.Bounty, $"{h.Full}, who hunts people for the reward, stepped off the train at {T(st.Town).Name} and asked about {(mask ? "the masked stranger" : who.Name)}.", 0.6f, st.Front.X, st.Front.Y, h.Id, who.Id, town: st.Town); if (who.IsPlayer && each == 1) Toast($"Word is that a bounty hunter has come in at {T(st.Town).Name}, asking after {(mask ? "a masked stranger" : "you")}.");
        }
    }
    void Arm(Person p, G g) { ImportGood(p.Inv, g, 1); ImportGood(p.Inv, Armoury.Feed(g), 40); ImportGood(p.Inv, G.Canned, 4); p.Weapon = g; p.Brave = R.F(0.74f, 0.96f); p.Skill[(int)Trade.Outlaw] = R.F(0.6f, 0.85f); p.Health = 100; }

    /// <summary>Asks questions, rides to where the answers point, and looks about. Returns false when there is nobody worth hunting.</summary>
    bool HunterThink(Person p, Town t)
    {
        var q = P(p.Quarry); var price = p.QuarryMask ? Me.MaskBounty : q?.Bounty ?? 0; if (q is not { Alive: true, Out: false } || price < (q.IsPlayer ? Rungs[1] : 1000) || q.JailUntil > Time || Day - p.MovedInDay > 16)
        {
            var (n, m, c) = Prize(p.Pos); if (p.Badge == 1 && n != null && c >= 4000 && Day - p.MovedInDay <= 16) { p.Quarry = n.Id; p.QuarryMask = m; p.TipAt = -1e9; return HunterThink(p, t); } p.Quarry = -1; p.Badge = 0; if (StopB.Count == 0) return false; p.Ticket = StopB.MinBy(b => Vector2.DistanceSquared(B(b).Center, p.Pos)); return Leaving(p);
        }
        if (p.Horse < 0 && p.Money > HorsePrice + 1500 && Find(t.Id, BKind.Livery, true) is { } lv && HorseForSale(lv) != null) { Do(p, "buying a horse", In(lv.Id, Spot.Customer), new PlanStep(Step.BuyNag) { A = lv.Id }); return true; }
        // nobody walks alone into a den of them: wait until the one you want comes out
        var friends = 0; if (!q.IsPlayer && q.Gang >= 0) foreach (var o in PeopleNear(q.X, q.Y, 24)) if (o != q && o.Alive && o.Gang == q.Gang) friends++; if (friends > 1) { p.TipAt = -1e9; Do(p, "biding time", Go(new(t.CX + R.F(-14, 14), t.CY + R.F(-5, 5))), Wait(R.F(40, 90), Pose.Lean)); return true; }
        if (!q.IsPlayer && Vector2.Distance(q.Pos, p.Pos) < 75 && Goods.IsGun(p.Weapon)) { Do(p, $"going after {q.Name}", new PlanStep(Step.Arrest) { A = q.Id }); return true; }
        if (Time - p.TipAt < 900) { var at = new Vector2(p.TipX, p.TipY); p.TipAt = -1e9; Do(p, "following a lead", Go(at), new PlanStep(Step.Stalk) { X = at.X, Y = at.Y, Dur = 70 }); if (p.Riding < 0 && An(p.Horse) is { Dead: false, Rider: < 0 } nag && Vector2.Distance(nag.Pos, p.Pos) is > 45 and < 450) p.Plan.InsertRange(0, [Go(nag.Pos), new PlanStep(Step.Mount) { A = nag.Id }]); return true; }
        if (q.IsPlayer && Scour(p)) return true; var where = NearestTown(q.IsPlayer ? Me.SpotX : q.X, q.IsPlayer ? Me.SpotY : q.Y, out _); var place = new[] { BKind.Saloon, BKind.Store, BKind.Hotel, BKind.Livery }.Select(k => Find(where.Id, k, true)).Where(b => b != null).OrderBy(_ => R.F()).FirstOrDefault(); if (place == null) { Do(p, "biding time", Go(new(where.CX + R.F(-12, 12), where.CY + R.F(-5, 5))), Wait(R.F(20, 50), Pose.Lean)); return true; }
        Do(p, "asking questions", In(place.Id, Spot.Customer), new PlanStep(Step.AskAbout) { A = p.Quarry }); return true;
    }

    int AskStep(Person p, PlanStep s)
    {
        if (s.B < 0) { foreach (var q in PeopleNear(p.X, p.Y, 12)) if (q != p && !q.IsPlayer && q.Alive && q.In == p.In && q.Level == p.Level && q.Adult(Day) && q.Pose != Pose.Sleep) { s.B = q.Id; break; } if (s.B < 0) return s.T > 25 ? 1 : 0; Say(p, p.QuarryMask ? "Looking for somebody who goes about in a kerchief. Seen one?" : $"I'm looking for {P(s.A)?.Name}. Seen that face?", 5); s.T = 0; }
        var w = P(s.B); p.Pose = Pose.Talk; if (w != null) { p.Dir = MathF.Atan2(w.Y - p.Y, w.X - p.X); w.Dir = p.Dir + MathF.PI; } if (s.T < 6) return 0; var o = P(s.A); using var served = As(o); if (o == null || w is not { Alive: true }) return 1; if (w.LikeOf(o.Id) > 0.4f && !(o.IsPlayer && p.QuarryMask)) { Say(w, "Never heard of them.", 4); return 1; }
        if (o.IsPlayer) { if (Me.SpotMask == p.QuarryMask && Time - Me.SpotAt < 1440) { p.TipX = Math.Clamp(Me.SpotX + R.F(-9, 9), 4, S - 5); p.TipY = Math.Clamp(Me.SpotY + R.F(-9, 9), 4, S - 5); p.TipAt = Time; Say(w, $"Saw somebody like that near {PlaceName(Me.SpotX, Me.SpotY)}.", 4); } else if (!p.QuarryMask && B(o.Home) is { } h && R.Chance(0.5f)) { p.TipX = h.DoorOut.X; p.TipY = h.DoorOut.Y; p.TipAt = Time; Say(w, "Has a place hereabouts, I think.", 4); } else if (o.In < 0 && !p.QuarryMask && R.Chance(0.12f)) { p.TipX = Math.Clamp(o.X + R.F(-30, 30), 4, S - 5); p.TipY = Math.Clamp(o.Y + R.F(-30, 30), 4, S - 5); p.TipAt = Time; Say(w, $"There's been smoke up by {PlaceName(o.X, o.Y)}. Somebody camping.", 4); } else Say(w, R.Pick(new[] { "Not lately.", "Can't help you.", "Not for a while." }), 4); }
        else if (R.Chance(0.5f)) { p.TipX = o.X; p.TipY = o.Y; p.TipAt = Time; Say(w, $"Try {PlaceName(o.X, o.Y)}. You didn't hear it from me.", 4); } else Say(w, "Couldn't say.", 4); return 1;
    }
    /// <summary>Looks about where a lead pointed. Close to a camp, they read the ground and close in.</summary>
    int StalkStep(Person p, PlanStep s)
    {
        var q = P(p.Quarry); if (q == null || s.T > s.Dur) return 1; if (!q.IsPlayer && Vector2.Distance(q.Pos, p.Pos) < 60) { Do(p, $"going after {q.Name}", new PlanStep(Step.Arrest) { A = q.Id }); return 0; } if (s.C == 0 || Vector2.Distance(p.Pos, new(s.X, s.Y)) < 2) { s.C = 1; var tracks = q.IsPlayer && q.In < 0 && Vector2.Distance(q.Pos, p.Pos) < 95 && R.Chance(0.6f); int x = (int)(tracks ? q.X + R.F(-12, 12) : s.X + R.F(-18, 18)), y = (int)(tracks ? q.Y + R.F(-12, 12) : s.Y + R.F(-18, 18)); NearestOpen(ref x, ref y, 6); s.X = x + 0.5f; s.Y = y + 0.5f; p.Path = null; } Travel(p, -1, 0, new(s.X, s.Y), false); return 0;
    }
    int BuyNagStep(Person p, PlanStep s) { p.Pose = Pose.Talk; if (s.T < 6) return 0; var b = B(s.A); if (b?.Biz == null || HorseForSale(b) is not { } h || p.Money < HorsePrice) return 1; p.Money -= HorsePrice; Earn(b, HorsePrice); h.OwnerBiz = -1; h.Owner = p.Id; p.Horse = h.Id; h.Mood = Mood.Tethered; h.X = h.LastX = b.Front.X; h.Y = h.LastY = b.Front.Y; return 1; }

    // ------------------------------------------------------------------ the hours

    void HourLaw(int hour)
    {
        FeedPrisoners(); _alarm = true;
        foreach (var turn in Everyone()) if (Player.Bounty > 0 && !Warrants.Exists(w => w.Who == You && !w.Mask)) Warrants.Add(new Warrant { Who = You, Town = NearestTown(Player.X, Player.Y, out _).Id, Amount = Player.Bounty, Since = Time, For = "an old matter", Posted = Towns.Select(t => t.Id).ToList() }); // from a save made before notices were kept town by town
        foreach (var w in Warrants) if (w.Wire >= 0 && Time >= w.Wire) w.Wire = Notify(w) ? -1 : Time + 50; // whoever the wire does not reach gets a letter
        if (hour == 10) foreach (var e in Events.TakeLast(80)) if (e.Kind is Ev.Killing or Ev.ShopRobbery && !e.Solved && e.Witnesses > 0 && Time - e.Time is > 300 and < 2000) foreach (var t in Towns) if (t.Telegraph && e.Town == t.Id) { LawLearns(e, t); break; }
        // somebody who has seen under the kerchief may think better of keeping quiet
        foreach (var _ in Everyone()) if (Me.MaskBounty > 0) foreach (var id in Me.InOnIt) if (P(id) is { Alive: true } q && q.Honest > 0.5f && q.LikeOf(You) < 0.4f && q.Gang < 0 && q.Adult(Day) && q.Knows.Exists(k => Events[k] is { Masked: true } && Events[k].Who == You) && R.Chance(0.10f)) { Unmask(q, $"{q.Name} went to the law and told them who was under the kerchief."); break; }
        foreach (var _ in Everyone()) Me.Suspect = Math.Max(0, Me.Suspect - 0.02f); foreach (var t in Towns) if (Find(t.Id, BKind.Sheriff) is { Done: true, Biz: { Closed: false } } o) { if (hour == 4) Force(t, o); if (hour is 8 or 17) Muster(t, o); else if (t.Alert >= 5 && hour is > 6 and < 22) { Muster(t, o); if (t.Alert >= 6) Muster(t, o); } }
        if (hour == 18) foreach (var p in People) if (p.Deputy && p.Alive && !p.Out && T(p.IsPlayer ? MeOf(p).BadgeTown : p.Town) is { } t) { using var served = As(p); var pay = Math.Min(t.Police ? 190 : 125, t.Treasury); t.Treasury -= pay; t.Ran += pay; p.Money += pay; if (p.IsPlayer && pay > 0) Toast($"{t.Name} pays you {Goods.Money(pay)} for the day."); }
        if (hour != 4) return; _aggressor.RemoveWhere(id => P(id) is not { Alive: true } q || q.FoeUntil < Time - 600);
        // small matters are forgotten, masks sooner than names
        foreach (var w in Warrants) { var age = (Time - w.Since) / 1440; if (w.Amount < 1500 && age > 5) w.Amount = 0; else if (w.Mask && age > 3) w.Amount = w.Amount * 92 / 100; else if (age > 24) w.Amount = w.Amount * 96 / 100; } var touched = Warrants.Select(w => w.Who).Distinct().ToList(); Warrants.RemoveAll(w => w.Amount < 100 || P(w.Who) is not { Alive: true }); foreach (var id in touched) if (P(id) is { } p) Tally(p); foreach (var p in People) if (p.Alive && !p.IsPlayer && p.Bounty is > 0 and < 1500 && Day % 4 == 0 && !Warrants.Exists(w => w.Who == p.Id)) p.Bounty = 0;
    }

    // ------------------------------------------------------------------ pockets

     
    public void Gesture(Person p, Gest g, float minutes) { p.Gesture = g; p.GestureAt = Time; p.GestureFor = minutes; }
    G BestFood(Person p) { foreach (var g in new[] { G.Bread, G.Vegetables, G.Fish, G.Meat, G.Canned }) if (p.Inv[(int)g] > 0) return g; return G.Count; }
    public int Holding(Item i) { var v = Player.Inv; return i switch { Item.Mask or Item.Lamp => 1, Item.Food => Goods.Food.Sum(g => v[(int)g]), Item.Coffee => v[(int)G.Coffee], Item.Whiskey => v[(int)G.Whiskey], Item.Tobacco => v[(int)G.Tobacco], Item.Medicine => v[(int)G.Medicine], _ => v[(int)G.Clothes] }; }

    /// <summary>Starts on something from the pockets. It takes a moment, and you can walk while you do it.</summary>
    public string Take(Item i)
    {
        var p = Player; if (Using != null || p.JailUntil > Time || p.Surrender > 0) return null; if (Holding(i) <= 0) return i switch { Item.Food => "You have nothing to eat.", Item.Coffee => "You are out of coffee.", Item.Whiskey => "The bottle is empty. There is no bottle.", Item.Tobacco => "No tobacco left.", Item.Medicine => "You have no medicine.", _ => "You have nothing to change into." };
        (Gest g, float t) = i switch { Item.Mask => (Me.Masked ? Gest.MaskOff : Gest.MaskOn, 0.9f), Item.Food => (Gest.Eat, 3.2f), Item.Coffee or Item.Whiskey => (Gest.Drink, 2.2f), Item.Tobacco => (Gest.Smoke, 2.8f), Item.Medicine => (Gest.Bandage, 3.0f), Item.Clothes => (Gest.Dress, 4.5f), _ => (Gest.Lamp, 0.5f) };
        if (i != Item.Lamp && p.Drawn) { p.Drawn = false; Idle = 0; } Using = i; UsingT = 0; UsingFor = t; Gesture(p, g, t); Emit(i is Item.Mask or Item.Clothes ? Fxk.Cloth : i == Item.Food ? Fxk.Bite : i is Item.Coffee or Item.Whiskey ? Fxk.Gulp : i is Item.Tobacco or Item.Lamp ? Fxk.Match : Fxk.Cloth, p.X, p.Y); return null;
    }
    void TickPockets(Person p)
    {
        if (Using is not { } i) return; UsingT += Dt; if (UsingT < UsingFor) return; Using = null; switch (i)
        {
            case Item.Mask: SetMask(!Me.Masked); break; case Item.Lamp: Me.Lamp = !Me.Lamp; if (Night) Toast(Me.Lamp ? "You light the lantern." : "You put the lantern out. The dark is on your side."); break; case Item.Food: if (BestFood(p) is var f && f != G.Count && Consume(f) is { } s) Toast(s); break;
            case Item.Tobacco: if (Consume(G.Tobacco) is { } sm) { p.SmokeUntil = Time + 90; Toast(sm); } break;
            case Item.Clothes: { var was = GarbOf(p); if (Consume(G.Clothes) is not { } c) break; if (GarbOf(p) == was) p.Shirt = (byte)((p.Shirt + 1 + R.I(14)) % 16); if (!p.Female) p.Pants = (byte)((p.Pants + 1 + R.I(6)) % 8); var eyes = false; foreach (var q in PeopleNear(p.X, p.Y, 18)) if (!q.IsPlayer && q.Alive && IsLaw(q) && Looking(q, p, 18)) eyes = true; if (!eyes) Me.Suspect = 0; Toast(Me.MaskBounty > 0 ? eyes ? "Fresh clothes, with the law looking on." : "Fresh clothes. Nobody will know you by your coat now." : c); break; }
            default: if (Consume(i == Item.Coffee ? G.Coffee : i == Item.Whiskey ? G.Whiskey : G.Medicine) is { } t) Toast(t); break;
        }
    }
}
