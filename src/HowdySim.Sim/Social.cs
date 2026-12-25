using System.Numerics;

namespace HowdySim.Sim;

/// <summary>Talk, gossip, courtship, families, sickness and the newspapers.</summary>
public sealed partial class World
{
    /// <summary>Two people get to know each other a little better (or worse).</summary>
    public void Know(Person a, Person b, float like, float trust)
    {
        if (a == null || b == null || a == b) return; foreach (var (x, y) in new[] { (a, b), (b, a) }) { var r = x.With(y.Id); r.Like = Math.Clamp(r.Like + like, -1, 1); r.Trust = Math.Clamp(r.Trust + trust, 0, 1); r.Met++; r.LastDay = Day; }
    }

    /// <summary>How well two temperaments sit together, roughly -0.5 to 0.5.</summary>
    static float Suits(Person a, Person b) => 0.42f - MathF.Abs(a.Honest - b.Honest) * 0.5f - MathF.Abs(a.Pious - b.Pious) * 0.35f - (a.Temper + b.Temper) * 0.22f + (a.Kind + b.Kind) * 0.22f - MathF.Abs(a.Thirst - b.Thirst) * 0.12f;

    void TryChat(Person p)
    {
        TryAmbush(p); if (p.Pose is Pose.Sleep or Pose.Aim or Pose.Punch or Pose.HandsUp or Pose.Ride or Pose.Drive || p.FoeUntil > Time || p.Surrender > 0 || p.Running && p.Pose == Pose.Walk) return;
        foreach (var q in PeopleNear(p.X, p.Y, 3.4f)) if (q != p && q.Alive && q.In == p.In && q.Level == p.Level && q.Pose is not (Pose.Sleep or Pose.Aim or Pose.Punch or Pose.HandsUp) && q.FoeUntil < Time && !q.IsPlayer) { Chat(p, q); return; }
    }

    bool Overheard(Person a) { foreach (var _ in Everyone()) if (Player is { } me && a.In == me.In && Vector2.DistanceSquared(a.Pos, me.Pos) < 30 * 30) return true; return false; }
    public void Chat(Person a, Person b)
    {
        var s = Suits(a, b) + R.Gauss() * 0.16f; if (a.IsPlayer || b.IsPlayer) { Know(a, b, 0.01f, 0.01f); return; } Know(a, b, s * 0.14f, MathF.Max(0, s) * 0.05f); a.Company = Math.Min(1, a.Company + 0.2f); b.Company = Math.Min(1, b.Company + 0.2f);
        var news = Gossip(a, b); Gossip(b, a); if (Overheard(a)) { if (!Ears(a).Banter(this, a, b, news)) Say(a, Namer.Smalltalk(R, a, b, news, this), 6); }
        if (a.LikeOf(b.Id) < -0.45f + Bitter(a) * 0.3f && a.Temper > 0.6f - Bitter(a) * 0.25f && R.Chance(0.02f + Bitter(a) * 0.05f)) Brawl(a);
    }

    /// <summary>The best story one knows and the other does not changes hands, along with what it says about people.</summary>
    WorldEvent Gossip(Person from, Person to)
    {
        WorldEvent best = null; var bs = 0.12f; for (var i = from.Knows.Count - 1; i >= 0 && i > from.Knows.Count - 14; i--) { var e = Events[from.Knows[i]]; var s = e.Weight - (float)(Time - e.Time) / 1440f * 0.035f; if (s > bs && !to.Knows.Contains(e.Id)) { bs = s; best = e; } } if (best != null) Learn(to, best, 0.5f); return best;
    }
    public void Learn(Person p, WorldEvent e, float force)
    {
        if (p.Knows.Contains(e.Id)) return; p.Knows.Add(e.Id); if (p.Knows.Count > 70) p.Knows.RemoveRange(0, 25); if (e.Masked || P(e.Who) is not { } w || w == p) return;
        var bad = e.Kind switch { Ev.Killing => 0.55f, Ev.Robbery or Ev.ShopRobbery or Ev.TrainRobbed => 0.4f, Ev.Assault => 0.3f, Ev.Theft => 0.2f, _ => 0f }; if (bad > 0) { var r = p.With(w.Id); var victim = p.LikeOf(e.Whom); r.Like = Math.Clamp(r.Like - bad * force * (0.4f + p.Honest) * (victim < -0.2f ? -0.4f : 1 + victim), -1, 1); r.Fear = Math.Min(1, r.Fear + bad * force * 0.6f); } else if (e.Kind is Ev.Bounty or Ev.Built or Ev.Player && e.Weight > 0.2f) p.With(w.Id).Like = Math.Min(1, p.With(w.Id).Like + 0.06f);
    }

    /// <summary>What a town at large thinks of somebody, -1 to 1.</summary>
    public float Standing(int town, int who) { float s = 0; var n = 0; foreach (var p in People) if (p.Alive && p.Town == town && p.Id != who && p.Rels.TryGetValue(who, out var r)) { s += r.Like; n++; } return n == 0 ? 0 : s / MathF.Sqrt(n) / 3f; }

    void HourSocial(int hour)
    {
        // news that happens in a town spreads on its own a little: people look out of windows
        foreach (var e in Events.TakeLast(30)) if (Time - e.Time < 61 && e.Town >= 0 && e.Weight > 0.3f) foreach (var p in PeopleNear(e.X, e.Y, 60)) if (p.Alive && !p.IsPlayer && p.Pose != Pose.Sleep && R.Chance(0.3f)) Learn(p, e.Masked || P(e.Who) == null ? e : e, 0.3f);
    }

    // ------------------------------------------------------------------ courtship and family

    bool Courting(Person p, Town t)
    {
        if (p.Spouse >= 0 || p.Age(Day) is < 18 or > 58 || p.Rest < 0.3f || Hour is < 15 or > 22 || !R.Chance(0.22f + p.Social * 0.15f)) return false; Person best = null; var bs = 0.2f;
        foreach (var q in People) { if (q == p || !q.Alive || q.Spouse >= 0 || q.Town != p.Town || q.Gang >= 0 || q.Female == p.Female && (p.Id * 31 + 7) % 16 != 0 || Math.Abs(q.Age(Day) - p.Age(Day)) > 14 || q.Age(Day) < 18 || q.IsPlayer || q.Mother >= 0 && q.Mother == p.Mother || q.Id == p.Mother || q.Id == p.Father || p.Id == q.Mother || p.Id == q.Father) continue; var r = p.Rels.GetValueOrDefault(q.Id); var s = (r?.Love ?? 0) + (r?.Like ?? 0) * 0.6f + Suits(p, q) * 0.5f + 0.1f - Vector2.Distance(p.Pos, q.Pos) / 900f; if (s > bs) { bs = s; best = q; } }
        if (best == null) return false; Do(p, $"calling on {best.Name}", new PlanStep(Step.Talk) { A = best.Id, Dur = R.F(15, 40) }); var a = p.With(best.Id); var b = best.With(p.Id); var warm = Math.Max(0, 0.05f + Suits(p, best) * 0.16f + R.Gauss() * 0.03f); a.Love = Math.Min(1, a.Love + warm * 1.2f); b.Love = Math.Min(1, b.Love + warm);
        if (a.Love > 0.7f && b.Love > 0.6f && a.Like > 0.2f && p.Money + best.Money > 1500) Wed(p, best); return true;
    }

    public void Wed(Person a, Person b)
    {
        a.Spouse = b.Id; b.Spouse = a.Id; a.With(b.Id).Love = b.With(a.Id).Love = 1; a.With(b.Id).Like = Math.Max(0.7f, a.LikeOf(b.Id)); b.With(a.Id).Like = Math.Max(0.7f, b.LikeOf(a.Id)); var (w, h) = a.Female ? (a, b) : (b, a); var maiden = w.Last; if (w.Female && !h.Female && !w.IsPlayer) w.Last = h.Last; var t = T(a.Town); var ch = t == null ? null : Find(t.Id, BKind.Church); var pos = ch?.Center ?? a.Pos; Happen(Ev.Wedding, $"{h.Name} and Miss {w.First} {maiden} were married{(ch != null ? $" at {ch.Biz.Name}" : "")} in {t?.Name}.", 0.35f, pos.X, pos.Y, a.Id, b.Id, ch?.Id ?? -1, t?.Id ?? -1); Emit(Fxk.Bell, pos.X, pos.Y);
        if (a.IsPlayer || b.IsPlayer) return; var ha = B(a.Home); var hb = B(b.Home); var best = ha != null && ha.Owner == a.Id ? ha : hb != null && hb.Owner == b.Id ? hb : ha ?? hb; if (best != null && best.Folk.Count < best.Spec.Beds) MoveIn(a, best);
    }

    void DayPeople(int from, int to)
    {
        for (var i = from; i < Math.Min(to, People.Count); i++)
        {
            var p = People[i]; if (!p.Alive) continue; var age = p.Age(Day);
            if (p.Due > 0) { p.Due--; if (p.Due <= 0) Born(p); } else if (p.Female && P(p.Spouse) is { Alive: true } h && !h.Female && age is >= 18 and <= 42 && !p.IsPlayer && !h.IsPlayer && p.Kids.Count(k => P(k) is { Alive: true }) < 5 && p.Food > 0.3f && R.Chance(0.016f)) p.Due = 50;
            if (p.IsPlayer) continue; Fray(p); if (age > 60 && R.Chance((age - 58) * 0.00035f)) { Die(p, -1, "died peacefully of old age"); continue; }
            // illness follows cold, hunger and crowding, and passes between people under one roof
            var risk = 0.0016f + (TempAt(p.Pos) < 3 ? 0.004f * (1.2f - p.Cloth) : 0) + (p.Food < 0.25f ? 0.006f : 0) + (p.Home < 0 ? 0.003f : 0); if (B(p.Home) is { } b) foreach (var o in b.Folk) if (P(o) is { Sick: > 0.3f }) risk += 0.05f; if (p.Sick <= 0 && R.Chance(risk)) { p.Sick = R.F(0.4f, 1); if (R.Chance(0.12f)) Happen(Ev.Sick, $"Fever has laid {p.Name} low in {T(p.Town)?.Name}.", 0.2f, p.X, p.Y, p.Id); }
            if (age == 16 && p.Calling == Trade.None) { p.Calling = R.Pick(new[] { Trade.Laborer, Trade.Farmer, Trade.Miner, Trade.Rancher, Trade.Shopkeeper, Trade.Carpenter }); p.Skill[(int)p.Calling] = 0.2f; Dress(p); }
            if (p.Skill[(int)Trade.Teacher] > 0.2f && age == 16) for (var k = 0; k < p.Skill.Length; k++) p.Skill[k] += 0.05f;
            if (p.DaysHungry > 4 && p.Town >= 0) { T(p.Town).Fear = Math.Min(1, T(p.Town).Fear + 0.02f); p.DaysHungry = 2; } foreach (var r in p.Rels.Values) { r.Fear = Math.Max(0, r.Fear - 0.02f); if (Day - r.LastDay > 12) r.Like *= 0.985f; }
            if (p.Horse < 0 && p.Money > 16000 && p.Adult(Day) && p.Gang < 0 && R.Chance(0.04f)) foreach (var l in Buildings) if (l.Town == p.Town && l.Kind == BKind.Livery && Open(l) && HorseForSale(l) is { } hs) { p.Money -= HorsePrice; Earn(l, HorsePrice); hs.OwnerBiz = -1; hs.Owner = p.Id; p.Horse = hs.Id; break; }
        }
    }
    public const long HorsePrice = 4800;
    public Animal HorseForSale(Building b) { foreach (var a in Animals) if (a is { Dead: false, Kind: Species.Horse, Rider: < 0 } && a.OwnerBiz == b.Id && Day - a.BornDay > 30) return a; return null; }

    void Born(Person m)
    {
        var f = P(m.Spouse); var girl = R.Chance(0.5f); var k = MakePerson(m.Town, 0, girl, Trade.None, 0, (f ?? m).Last); k.BornDay = Day; k.Money = 0; k.Mother = m.Id; k.Father = f?.Id ?? -1; m.Kids.Add(k.Id); f?.Kids.Add(k.Id); k.Skin = R.Chance(0.5f) ? m.Skin : (f ?? m).Skin; k.Hair = R.Chance(0.5f) ? m.Hair : (f ?? m).Hair; k.X = k.LastX = m.X; k.Y = k.LastY = m.Y; k.In = m.In; k.Level = m.Level; k.Nick = null; foreach (var q in new[] { m, f }) if (q != null) { k.With(q.Id).Like = 0.9f; q.With(k.Id).Like = 0.95f; q.With(k.Id).Love = 0.6f; } if (B(m.Home) is { } h) { k.Home = h.Id; h.Folk.Add(k.Id); } if (m.Pose != Pose.Sleep) Say(m, "It's time...", 4); Happen(Ev.Birth, $"A {(girl ? "daughter" : "son")}, {k.First}, was born to {m.First} and {f?.Name ?? "no named father"}.", 0.22f, m.X, m.Y, m.Id, k.Id, town: m.Town);
    }

    // ------------------------------------------------------------------ papers

    void DayNews()
    {
        foreach (var t in Towns)
        {
            if (Day % 2 != 0) continue; var press = Find(t.Id, BKind.News); if (press == null || press.Stock[(int)G.Newspaper] < 5 || press.Biz.Slots.TrueForAll(s => P(s.Worker) is not { Alive: true })) continue; var since = t.Papers.Count > 0 ? t.Papers[^1].Day * 1440.0 : Time - 2880;
            // the editor prints what happened here, and only the larger news from elsewhere on the wire
            var last = t.Papers.Count > 0 ? t.Papers[^1].Ev : null; /* what the wire does not bring comes with the mail, two days late */ var picks = Events.Where(e => e.Time >= since - 2880 && e.Kind is not (Ev.Funeral or Ev.History or Ev.Landmark) && (e.Town == t.Id || e.Town < 0 || Linked(T(e.Town), t) ? e.Time >= since && (e.Town == t.Id || e.Town < 0 || e.Weight >= 0.55f) : e.Weight >= 0.55f && e.Time < since) && last?.Contains(e.Id) != true).OrderByDescending(e => e.Weight + (e.Town == t.Id ? 0.2f : 0)).Take(5).ToList(); if (picks.Count == 0) continue;
            var p = new Paper { Day = Day, Title = press.Biz.Name }; foreach (var e in picks) { p.Heads.Add(Namer.Headline(R, e, this)); p.Bodies.Add(e.Text); p.Ev.Add(e.Id); } var ads = Namer.Advert(R, t, this); if (ads != null) { p.Heads.Add("Notices"); p.Bodies.Add(ads); } t.Papers.Add(p); if (t.Papers.Count > 30) t.Papers.RemoveAt(0); Narrator.Paper(this, p, t);
        }
    }
    /// <summary>Changes what a place is called, everywhere it has been written down.</summary>
    public void Rename(string from, string to)
    {
        if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(to) || from == to) return; string F(string s) => s?.Replace(from, to);
        foreach (var t in Towns) { t.Name = F(t.Name); t.Story = F(t.Story); foreach (var s in t.Streets) s.Story = F(s.Story); foreach (var p in t.Papers) { p.Title = F(p.Title); for (var i = 0; i < p.Heads.Count; i++) { p.Heads[i] = p.Heads[i].Replace(from.ToUpperInvariant(), to.ToUpperInvariant()); p.Bodies[i] = F(p.Bodies[i]); } } } foreach (var n in Nodes) n.Name = F(n.Name); foreach (var r in Roads) { r.Name = F(r.Name); r.Story = F(r.Story); } foreach (var b in Buildings) { if (b.Biz != null) b.Biz.Name = F(b.Biz.Name); b.Sign = F(b.Sign); b.MeshVersion++; }
        foreach (var s in Signs) for (var i = 0; i < s.Lines.Count; i++) s.Lines[i] = F(s.Lines[i]); foreach (var m in Landmarks) m.Story = F(m.Story); foreach (var e in Events) e.Text = F(e.Text); foreach (var p in People) p.Backstory = F(p.Backstory);
    }

    /// <summary>Where something terrible happened out on the road, somebody piles up stones, and the place gets a name.</summary>
    void DayMemory()
    {
        foreach (var e in Events.TakeLast(60)) if (e.Kind == Ev.Killing && e.Weight >= 0.3f && Time - e.Time is > 1440 and <= 2880 && TownAt(e.X, e.Y) == null && P(e.Whom) is { } d && !Landmarks.Exists(m => Vector2.Distance(new(m.X, m.Y), new(e.X, e.Y)) < 40) && Landmarks.Count < 40)
        {
            int x = (int)e.X + 2, y = (int)e.Y + 2; if (!NearestOpen(ref x, ref y, 6) || Paving[y * Row + x] != 0 || WaterD[y * Row + x] > 0) continue; var m = new Landmark { Id = Landmarks.Count, X = x + 0.5f, Y = y + 0.5f, Kind = 3, Size = 1.4f, Name = $"{d.Last}'s Cross", Story = $"{d.Name} {d.Cause ?? "was killed"} here in {Cal.Year(Day)}.{(P(e.Who) is { } k && !e.Masked ? $" It was {k.Name} who did it." : " Nobody ever found out who did it.")} Friends piled the stones." }; Landmarks.Add(m); Plant(m); Happen(Ev.Landmark, $"Friends of {d.Name} have raised a cairn where {(d.Female ? "she" : "he")} fell.", 0.15f, m.X, m.Y, town: -1);
        }
    }
    void ReadPaper(Person p) { var t = T(p.Town); if (t == null || t.Papers.Count == 0) return; foreach (var e in t.Papers[^1].Ev) Learn(p, Events[e], 0.35f); if (!p.IsPlayer) Use(p.Inv, G.Newspaper, 1); }
}

/// <summary>
/// Whoever supplies the words. The simulation always fills in something serviceable on its own; a cleverer narrator
/// may replace it later. Calls must return at once, and results are applied from <see cref="Pump"/> on the sim thread.
/// </summary>
public interface INarrator
{
    /// <summary>Returns true if it will supply the words, by calling <see cref="World.Finish"/> later. <paramref name="plain"/> is what the rules would have said.</summary>
    bool Talk(World w, Talk c, Topic t, string said, Reply plain);
    void Paper(World w, Paper p, Town t);
    /// <summary>Somebody has written to a player. The letter says all it has to already; it may be put better while it is on its way.</summary>
    void Letter(World w, Person from, Letter l, string why) { }
    /// <summary>Two people have started talking near the player. Returns true if it will put the words over their heads.</summary>
    bool Banter(World w, Person a, Person b, WorldEvent news);
    void Pump(World w);
}

public sealed class OfflineNarrator : INarrator
{
    public bool Talk(World w, Talk c, Topic t, string said, Reply plain) => false;
    public void Paper(World w, Paper p, Town t) { }
    public bool Banter(World w, Person a, Person b, WorldEvent news) => false;
    public void Pump(World w) { }
}
