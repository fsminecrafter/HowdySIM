using System.Numerics;

namespace HowdySim.Sim;

/// <summary>What the slips on a notice board are about.</summary>
public enum Want : byte { Load, Bag, Guard, Wire, Missing, Escort, Wages, Hand }

/// <summary>Something one person needs from another, and will pay for out of their own pocket.</summary>
public sealed class Favor
{
    public int Id, Town, Who = -1, About = -1, By = -1; public Want Kind; public float X, Y; public long Pay, Sum; public double At, Until; public bool Found, Done;
}
/// <summary>One slip on the board. The number is that of the errand, the load, the town the bag goes to, the coach, the cut or the building.</summary>
public readonly record struct Posting(Want Kind, string Title, string Text, long Pay, int Id, float X, float Y, bool Taken = false);

/// <summary>
/// The notice board. Nothing on it is made up for the player: the loads are waiting, the mail is lying there, the wire is down,
/// somebody did not come home, somebody was not paid, and somebody has to go over to the next town and does not care to go alone.
/// </summary>
public sealed partial class World
{
    public List<Favor> Favors = new(); public int NextFavor; const int FavorMost = 60;

    public Favor FavorBy(int id) { foreach (var e in Favors) if (e.Id == id) return e; return null; }
    /// <summary>What the player has promised to do and has not done yet.</summary>
    public List<Favor> MyFavors() { var l = new List<Favor>(); foreach (var e in Favors) if (e.By == You && !e.Done) l.Add(e); return l; }
    /// <summary>The name of a place as one says it: near the ford, in the country east of town.</summary>
    public string About(float x, float y) { var s = PlaceName(x, y); return s.StartsWith("the country ") ? "in " + s : "near " + s; }
    static Vector2 Middle(Town t) => new(t.CX, t.CY);

    // ------------------------------------------------------------------ who needs what

    void HourFavors()
    {
        for (var i = Favors.Count - 1; i >= 0; i--) if (Lapsed(Favors[i])) Favors.RemoveAt(i); if (Favors.Count >= FavorMost || Hour is < 6 or > 22) return;
        foreach (var d in People) if (d.Dead && !d.Buried && !d.Gone && !d.IsPlayer && d.In < 0 && Day > d.DiedDay && Far(d) && !Favors.Exists(e => e.Kind == Want.Missing && e.About == d.Id) && Misses(d) is { } kin)
        { var a = d.Id * 2.4f; var off = 25 + d.Id % 40; Pin(new Favor { Kind = Want.Missing, Who = kin.Id, About = d.Id, Town = kin.Town, X = d.X + MathF.Cos(a) * off, Y = d.Y + MathF.Sin(a) * off, Pay = Math.Clamp(kin.Money / 5, 100, 1500) / 25 * 25, Until = Time + 5 * 1440 }); if (Favors.Count >= FavorMost) return; }
        foreach (var b in Buildings)
        {
            if (b.Biz is not { Closed: false, Owner: >= 0 } z || P(z.Owner) is not { Alive: true, IsPlayer: false } boss || z.Slots.Count < 2 || Favors.Exists(e => e.Kind == Want.Wages && e.About == b.Id)) continue;
            foreach (var s in z.Slots) if (P(s.Worker) is { Alive: true, IsPlayer: false, DaysUnpaid: >= 3 } p && p != boss && p.Spouse != boss.Id) { var sum = Math.Min(p.DaysUnpaid, 12) * (long)s.Wage; if (sum >= 100) Pin(new Favor { Kind = Want.Wages, Who = p.Id, About = b.Id, Town = p.Town, X = b.Center.X, Y = b.Center.Y, Sum = sum, Pay = Math.Max(25, sum / 5), Until = Time + 4 * 1440 }); break; }
            if (Favors.Count >= FavorMost) return;
        }
    }
    Favor Pin(Favor e) { e.Id = NextFavor++; e.At = Time; Favors.Add(e); return e; }
    /// <summary>Out where nobody walks past every hour.</summary>
    bool Far(Person d) { var t = NearestTown(d.X, d.Y, out var off); return t == null || off > 260; }
    /// <summary>The one at home who has begun to worry, and has something to offer.</summary>
    Person Misses(Person d)
    {
        Person best = null; var most = 0.35f; void Ask(int id, float k) { if (P(id) is { Alive: true, IsPlayer: false, Gang: < 0 } q && q.Adult(Day) && q.Money >= 300 && q.JailUntil <= Time && T(q.Town) != null && k > most && !q.Knows.Exists(i => i >= 0 && i < Events.Count && Events[i] is { Kind: Ev.Killing or Ev.Death } e && (e.Who == d.Id || e.Whom == d.Id))) { most = k; best = q; } }
        Ask(d.Spouse, 4); Ask(d.Mother, 3); Ask(d.Father, 3); foreach (var k in d.Kids) Ask(k, 3); if (best == null) foreach (var (id, r) in d.Rels) if (r.Like > most) Ask(id, r.Like); return best;
    }
    /// <summary>Whether a slip can come down: it is done, too old, or has settled itself.</summary>
    bool Lapsed(Favor e)
    {
        if (e.Done) return e.Kind != Want.Escort || Time > e.Until; var who = P(e.Who); string why = who is not { Alive: true } ? "died" : null;
        if (why == null && !e.Found) why = e.Kind switch { Want.Missing when P(e.About) is not { Dead: true, Gone: false, Buried: false } => "buried", Want.Wages when who.DaysUnpaid == 0 || who.Job != e.About => "paid", Want.Escort when who.Town != e.Town || who.Gang >= 0 => "went", _ => null };
        if (why == null && Time > e.Until) { if (e.Kind == Want.Escort && e.By < 0) { e.Done = true; e.Until = Time + 2 * 1440; return false; } why = "late"; } if (why == null) return false;
        if (Ours(e.By)) using (As(e.By))
        {
            var name = P(e.About)?.Name; Toast(why switch { "died" => $"{who?.Name ?? "They"} is dead. Nobody is waiting for that errand any more.", "buried" => $"Somebody else found {name} and has seen to the burying.", "paid" => $"{who.First} has the wages, or has given up on them.", "went" => $"{who.First} has made other plans.", _ => $"{who.First} has stopped waiting for you." });
            if (why == "late") { var r = who.With(You); r.Trust = Math.Max(-1, r.Trust - 0.2f); if (e.Kind == Want.Wages && e.Found) { r.Like = Math.Max(-1, r.Like - 0.5f); Recollect(who, Dent.Cheat, $"sent @ for {Goods.Money(e.Sum)} in wages and never saw it", 0.7f); Happen(Ev.Theft, $"{Player.Name} collected the wages of {who.Name} and kept them.", 0.4f, who.X, who.Y, You, who.Id); } else Recollect(who, Dent.Broke, "was promised help by @ and waited for nothing", 0.4f); }
        }
        return true;
    }

    // ------------------------------------------------------------------ the board

    /// <summary>Everything that is pinned up in this town this minute.</summary>
    public List<Posting> Notices(Building board)
    {
        var l = new List<Posting>(); if (T(board?.Town ?? -1) is not { } t) return l; foreach (var e in Favors) if (e.Town == t.Id && (e.By < 0 || e.By == You) && !e.Done) l.Add(Slip(e));
        foreach (var c in Cuts) if (c.Known && c.Until <= Time && NearestTown(c.X, c.Y, out _) == t) l.Add(new(Want.Wire, "The wire is down", $"It hangs {About(c.X, c.Y)}. Bring a coil and climb the pole.", 200, c.Id, c.X, c.Y));
        if (IsPost(board)) foreach (var o in Towns) if (o != t && Outbound(board, o) is var n and > 0) l.Add(new(Want.Bag, $"Mail for {o.Name}", $"{n} {(n == 1 ? "letter lies" : "letters lie")} here and nobody is going that way yet.", BagPay(t, o), o.Id, o.CX, o.CY, Me.BagFor == o.Id));
        foreach (var c in Stages) if (!c.Shut && c.Guard < 0 && !c.Out && EndOf(c, c.At) == t && CartOf(c) != null) { var at = StopOf(c, c.At); l.Add(new(Want.Guard, $"Shotgun rider to {EndOf(c, 1 - c.At).Name}", $"The coach leaves at {Cal.Clock(LeavesFrom(c, c.At))}. Bring your own gun.", GuardPay(c), c.Id, at.X, at.Y)); }
        foreach (var h in Loads(t.Id).Take(5)) { var to = B(h.To); l.Add(new(Want.Load, $"{h.Qty} {Goods.Name(h.Good).ToLowerInvariant()} for {NameOf(to)}", $"From {NameOf(B(h.From))}{(to.Town != t.Id ? $" to {T(to.Town)?.Name}" : "")}, {(int)(h.Qty * Goods.Of(h.Good).Weight)} kg.", h.Fee, h.Id, B(h.From).Front.X, B(h.From).Front.Y, Me.HaulId == h.Id)); }
        var hands = 0; if (Player.Job < 0) foreach (var b in Buildings) if (b.Town == t.Id && b.Done && b.Biz is { Closed: false } z) foreach (var s in z.Slots) if (s.Worker < 0 && Player.Skill[(int)s.Trade] >= s.MinSkill * 0.6f) { if (hands++ < 4) l.Add(new(Want.Hand, $"{Specs.TradeName(s.Trade)[..1].ToUpperInvariant()}{Specs.TradeName(s.Trade)[1..]} wanted", $"Steady work at {NameOf(b)}. Ask inside.", s.Wage, b.Id, b.Front.X, b.Front.Y)); break; }
        return l;
    }
    /// <summary>How one errand reads, and where it leads just now.</summary>
    public Posting Slip(Favor e)
    {
        var who = P(e.Who); var mine = e.By == You; switch (e.Kind)
        {
            case Want.Missing: { var d = P(e.About); var ago = Day - d.DiedDay; return e.Found ? new(e.Kind, $"{d.Name} is found", $"{who.Name} is waiting to hear of it.", e.Pay, e.Id, who.X, who.Y, mine) : new(e.Kind, $"{d.Name} has not come home", $"Gone {(ago <= 1 ? "since yesterday" : $"for {ago} days")}, last seen {About(e.X, e.Y)}. {(d.Female ? "A woman" : "A man")} of {d.Age(Day)}. {who.Name} asks for word, good or bad.", e.Pay, e.Id, e.X, e.Y, mine); }
            case Want.Wages: { var b = B(e.About); var boss = P(b?.Biz?.Owner ?? -1); return e.Found ? new(e.Kind, $"{Goods.Money(e.Sum)} for {who.First}", $"{who.Name}'s wages are in your pocket. {Goods.Money(e.Pay)} of it is yours.", e.Pay, e.Id, who.X, who.Y, mine) : new(e.Kind, $"Wages owed: {Goods.Money(e.Sum)}", $"{who.Name} has not been paid at {NameOf(b)}. {boss?.Name} may listen to you. A fifth is yours.", e.Pay, e.Id, boss?.X ?? e.X, boss?.Y ?? e.Y, mine); }
            default: { var to = T(e.About); return new(e.Kind, $"Company to {to?.Name}", $"{who.Name} is moving there with {(who.Female ? "her" : "his")} savings and will not walk that road alone.", e.Pay, e.Id, who.X, who.Y, mine); }
        }
    }
    /// <summary>Takes a slip off the board. Some only tell where to go.</summary>
    public string Accept(Want kind, int id)
    {
        if (kind == Want.Load) return HaulBy(id) is { } h ? TakeLoad(h) : "That one is gone."; if (kind == Want.Bag) return TakeBag(id) ?? $"The bag is yours. Hand it in at the post office in {T(id)?.Name}."; if (kind is not (Want.Missing or Want.Escort or Want.Wages)) return null;
        if (FavorBy(id) is not { Done: false } e || e.Kind != kind || e.By >= 0 && e.By != You) return "That one is gone."; if (e.By == You) return "You have that one already."; if (MyFavors().Count >= 3) return "You have promised enough people as it is."; if (Player.Bounty > 1500) return "Nobody trusts a wanted man with that.";
        e.By = You; e.Until = Time + (kind == Want.Escort ? 700 : 3 * 1440); Me.Journal.Add($"{Cal.Date(Day)}: {Slip(e).Title.ToLowerInvariant()}. I said I would see to it."); var who = P(e.Who);
        if (kind == Want.Escort) { who.Plan.Clear(); who.Path = null; var o = PostOf(T(e.Town)); Do(who, $"waiting for company to {T(e.About)?.Name}", Go(o?.Front ?? Middle(T(e.Town))), new PlanStep(Step.Wend) { A = e.Id }); return $"{who.First} will wait outside {(o != null ? NameOf(o) : "in the square")}."; }
        return kind == Want.Missing ? $"{who.First} thanks you. Look {About(e.X, e.Y)}." : $"{P(B(e.About)?.Biz?.Owner ?? -1)?.Name} is the one to see.";
    }
    /// <summary>Gives it up again, which nobody likes but everybody would rather know.</summary>
    public string Forsake(int id) { if (FavorBy(id) is not { } e || e.By != You || e.Done) return null; if (e.Kind == Want.Wages && e.Found) return "You have their money in your pocket. Take it to them."; e.By = -1; e.Until = Math.Max(e.Until, Time + 1440); if (P(e.Who) is { } who) { var r = who.With(You); r.Trust = Math.Max(-1, r.Trust - 0.08f); if (e.Kind == Want.Escort) { who.Plan.Clear(); e.Until = Time + 600; } } return "You let them know."; }

    // ------------------------------------------------------------------ seeing to it

    /// <summary>Finding who is looked for, and bringing the news or the money to whoever waits for it.</summary>
    void TickFavors()
    {
        if (Favors.Count == 0 || !Due(10, 3)) return; foreach (var seat in Everyone()) for (var i = 0; i < Favors.Count; i++)
        {
            var e = Favors[i]; if (e.By != You || e.Done) continue; var p = Player; if (!p.Alive) continue; var who = P(e.Who); if (who is not { Alive: true }) continue;
            if (e.Kind == Want.Missing && !e.Found && P(e.About) is { } d) { if (p.In == d.In && Vector2.DistanceSquared(p.Pos, d.Pos) < 9 * 9) { e.Found = true; e.Until = Time + 3 * 1440; Toast($"It is {d.Name}, {d.Cause ?? "dead"}. {who.First} will want to know."); Me.Journal.Add($"{Cal.Date(Day)}: found {d.Name} {About(d.X, d.Y)}."); } }
            else if (e.Found && who.In == p.In && who.Level == p.Level && Vector2.DistanceSquared(p.Pos, who.Pos) < 3.5f * 3.5f && who.Pose != Pose.Sleep && who.JailUntil <= Time) Settle(e);
        }
    }
    /// <summary>The news is told, or the money counted out.</summary>
    void Settle(Favor e)
    {
        var p = Player; var who = P(e.Who); e.Done = true; var r = who.With(You); r.Met++; who.NextThink = Math.Max(who.NextThink, Time + 3); if (e.Kind == Want.Missing)
        {
            var d = P(e.About); var pay = Math.Min(who.Money, e.Pay); who.Money -= pay; p.Money += pay; who.Fun = Math.Max(0, who.Fun - 0.4f); r.Like = Math.Min(1, r.Like + 0.2f); r.Trust = Math.Min(1, r.Trust + 0.25f); Say(who, R.Pick(new[] { $"I think I knew. Thank you for telling me to my face.", $"Then I can stop looking down the road.", $"Where? No. Tell me later. Here, take it, you earned it." }), 9); Gesture(who, Gest.Flinch, 0.5f);
            Recollect(who, Dent.Saved, $"was brought word of {d.Name} by @", 0.5f); Happen(Ev.Death, $"{d.Name} was found {About(d.X, d.Y)} by {p.Name}, {d.Cause ?? "dead"}.", 0.35f, d.X, d.Y, d.Id, You); Toast($"{who.First} gives you {Goods.Money(pay)}.");
        }
        else { var give = Math.Min(p.Money, e.Sum - e.Pay); p.Money -= give; who.Money += give; r.Like = Math.Min(1, r.Like + 0.25f); r.Trust = Math.Min(1, r.Trust + 0.3f); Say(who, R.Pick(new[] { "Every cent? I had written it off.", "You are a better hand at asking than I am.", "That will keep us a while. Thank you." }), 8); Recollect(who, Dent.Work, $"had {Goods.Money(give)} in wages brought by @", 0.4f); Toast($"{who.First} takes {Goods.Money(give)}. {Goods.Money(e.Sum - give)} is yours."); }
        Emit(Fxk.Coin, who.X, who.Y); Me.Journal.Add($"{Cal.Date(Day)}: {who.Name} has been seen to.");
    }

    /// <summary>What can be asked of whoever stands here and owes somebody.</summary>
    void DunOptions(Person p, Action<Act, string, int, float, float> add) { foreach (var e in Favors) if (e.By == You && e.Kind == Want.Wages && !e.Found && !e.Done && P(B(e.About)?.Biz?.Owner ?? -1) is { Alive: true } boss && boss.In == p.In && boss.Level == p.Level && Vector2.DistanceSquared(boss.Pos, p.Pos) < 3.2f * 3.2f && boss.Pose != Pose.Sleep) add(Act.Dun, $"Ask {boss.First} for {P(e.Who)?.First}'s {Goods.Money(e.Sum)}", e.Id, boss.X, boss.Y); }
    /// <summary>Whether they pay depends on what they have, on what they are, and on who is asking.</summary>
    string Dun(Favor e)
    {
        if (e is not { Found: false, Done: false } || P(B(e.About)?.Biz?.Owner ?? -1) is not { Alive: true } boss) return "There is nobody to ask."; if (Time < e.At) return $"{boss.First} has said no. Try again later."; var p = Player; var z = B(e.About).Biz; var r = boss.With(You); var who = P(e.Who); e.Sum = Math.Max(e.Sum, 1);
        if (boss.Money + z.Till < e.Sum) { e.At = Time + 600; Say(boss, R.Pick(new[] { "With what? Look in the till yourself.", "If I had it, they would have had it." }), 7); return $"There is not {Goods.Money(e.Sum)} in the whole business."; }
        var fear = (Goods.IsGun(p.Weapon) ? 0.15f : 0) + (p.Drawn ? 0.35f : 0) + r.Fear * 0.3f - boss.Brave * 0.35f; var will = 0.25f + boss.Honest * 0.45f + r.Like * 0.35f + r.Trust * 0.2f - boss.Greed * 0.3f + Math.Max(0, fear) + (boss.Surrender > 0 ? 1 : 0); if (p.Drawn && boss.Surrender <= 0) Crime(p, Ev.Assault, $"{p.Name} drew a gun on {boss.Name} over somebody's wages.", 500, boss.X, boss.Y, boss.Id);
        if (!R.Chance(Math.Clamp(will, 0.05f, 0.97f))) { e.At = Time + 180; r.Like = Math.Max(-1, r.Like - 0.08f); Say(boss, R.Pick(new[] { "That is between me and them. Good day to you.", "They will be paid when I am paid.", "And who might you be?" }), 7); return null; }
        var own = Math.Min(boss.Money, e.Sum); boss.Money -= own; z.Till -= e.Sum - own; z.Out += e.Sum - own; p.Money += e.Sum; if (who != null) who.DaysUnpaid = 0; e.Found = true; e.Until = Time + 4 * 1440; r.Like = Math.Max(-1, r.Like - (p.Drawn ? 0.3f : 0.03f)); if (p.Drawn) r.Fear = Math.Min(1, r.Fear + 0.4f); Emit(Fxk.Coin, p.X, p.Y); Say(boss, R.Pick(new[] { "Here. Count it, and be off.", "I meant to. Tell them that.", "All right. It has been on my mind." }), 7); Toast($"{Goods.Money(e.Sum)}. {Goods.Money(e.Pay)} of it is yours, the rest is {who?.First}'s."); return null;
    }

    // ------------------------------------------------------------------ the road to the next town

    /// <summary>With savings in the pocket and outlaws about, some would rather pay somebody than go alone. They wait for a day, and then go all the same.</summary>
    bool Company(Person p, Town t, Town to)
    {
        var e = Favors.Find(x => x.Kind == Want.Escort && x.Who == p.Id); if (e is { Done: true }) return false; if (e == null)
        {
            if (p.Money < 900 || p.Brave > 0.6f || p.Age(Day) < 16 || Hour is < 6 or > 19 || Favors.Count >= FavorMost || !Gangs.Exists(g => !g.Broken && !g.Own)) return false;
            e = Pin(new Favor { Kind = Want.Escort, Who = p.Id, About = to.Id, Town = t.Id, X = p.X, Y = p.Y, Pay = Math.Clamp(p.Money / 9, 100, 600) / 5 * 5, Until = Time + 900 });
        }
        var o = PostOf(t) ?? Find(t.Id, BKind.Saloon); if (o == null) return false; Do(p, $"asking about for company to {to.Name}", In(o.Id, Spot.Customer), Wait(R.F(20, 50))); return true;
    }
    /// <summary>One who is brought over: keeps close to whoever they are paying, and stands still when left behind.</summary>
    int WendStep(Person p, PlanStep s)
    {
        if (FavorBy(s.A) is not { Done: false } e || !Ours(e.By) || P(e.By) is not { Alive: true } g || T(e.About) is not { } to) return -1; var gap = Vector2.Distance(g.Pos, p.Pos); if (s.C == 0)
        { p.Pose = Pose.Stand; if (g.In >= 0 || gap > 11 || g.JailUntil > Time) return Time > e.Until ? -1 : 0; s.C = 1; s.Until = Time; e.Until = Time + 1440; p.Doing = $"on the way to {to.Name} with {g.First}"; Say(p, R.Pick(new[] { "You're the one? Good. Let's go while it's light.", "I have everything I own in this coat. Stay close.", "I'll keep up. Don't ride off on me." }), 8); }
        if (gap > 55) { p.Pose = Pose.Stand; p.Path = null; if (Time - s.Until > 240) { e.Done = true; e.Until = Time + 1440; using (As(g)) { var r = p.With(You); r.Like = Math.Max(-1, r.Like - 0.3f); r.Trust = Math.Max(-1, r.Trust - 0.4f); Recollect(p, Dent.Broke, $"was left standing on the road to {to.Name} by @", 0.6f); Toast($"{p.First} has gone on without you."); } return -1; } if (Time - s.Dur > 30) { s.Dur = (float)Time; Say(p, R.Pick(new[] { "Wait for me!", "Hey! I'm paying you to stay close!", "Not so fast!" }), 5); } return 0; }
        s.Until = Time; var res = Travel(p, -1, 0, Middle(to), false); if (res == 0 && Vector2.DistanceSquared(p.Pos, Middle(to)) > 30 * 30) return 0; if (res < 0) return -1;
        using (As(g)) { var pay = Math.Min(p.Money, e.Pay); p.Money -= pay; Player.Money += pay; e.Done = true; e.Until = Time; var r = p.With(You); r.Met++; r.Like = Math.Min(1, r.Like + 0.25f); r.Trust = Math.Min(1, r.Trust + 0.35f); Recollect(p, Dent.Kept, $"came safe to {to.Name} beside @", 0.5f); Say(p, "Here we are, and in one piece. Thank you.", 7); Emit(Fxk.Coin, p.X, p.Y); Toast($"{p.First} is safe in {to.Name} and gives you {Goods.Money(pay)}."); Me.Journal.Add($"{Cal.Date(Day)}: brought {p.Name} over to {to.Name}."); }
        if (B(p.Home) is { } h) h.Folk.Remove(p.Id); p.Home = -1; p.Ticket = -1; p.Town = to.Id; p.DaysJobless = 0; return 1;
    }
}
