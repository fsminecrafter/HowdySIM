using System.Numerics;

namespace HowdySim.Sim;

/// <summary>Trestles across a road with a gap in the middle, knocked together out of planks the town paid for.</summary>
public sealed class Barricade { public int Id, Town, Road, Need = 5, Planks; public float X, Y, Dir; public bool Up; public double Since; public List<long> Cells = new(); }

/// <summary>
/// How hard the law comes down on the player. Seven rungs, by the price on the face being shown, and each town counts for
/// itself: the one it happened in goes all the way, its neighbours less the further off they are. From the fifth rung on a
/// town shuts itself up, with barricades of real planks and every badge in the street, until nobody has seen you for days.
/// </summary>
public sealed partial class World
{
    public Roll<Barricade> Barricades = new(); public int NextBarricade;

    /// <summary>What each rung costs to reach, in cents: 15, 80, 150, 400, 800, 1600 and 3200 dollars.</summary>
    public static readonly long[] Rungs = [1500, 8000, 15000, 40000, 80000, 160000, 320000];
    public static int Rung(long price) { var n = 0; while (n < Rungs.Length && price >= Rungs[n]) n++; return n; }

    static readonly float[] Keen = [0.45f, 0.45f, 1, 1.7f, 2.6f, 4, 4, 4]; // how quickly a face is placed
    const double EaseAfter = 3 * 1440, FireFor = 120;

    /// <summary>0 nothing against this face here, 1 a word with you, 2 patrols, 3 shot at if you run, 4 shot on sight, 5 the town locked down, 6 its neighbours too, 7 the whole county.</summary>
    public int GradeIn(int town, bool mask)
    {
        if (T(town) is not { } t || Posted(You, mask, town) < 300) return 0; var top = Rung(mask ? Me.MaskBounty : Player.Bounty); if (top <= 1) return 1;
        long most = 0; var last = Me.SeenAt; foreach (var w in Warrants) if (w.Who == You && w.Mask == mask) { most = Math.Max(most, w.Amount); last = Math.Max(last, w.Since); }
        var d = float.MaxValue; foreach (var w in Warrants) if (w.Who == You && w.Mask == mask && w.Amount * 4 >= most && T(w.Town) is { } o) d = MathF.Min(d, Vector2.Distance(new(o.CX, o.CY), new(t.CX, t.CY)));
        var g = d < 1 || top == 7 ? top : top switch { 2 => 1, 3 or 4 => 2, 5 => d <= 2000 ? 3 : 2, _ => d <= 2000 ? 5 : d <= 4000 ? 4 : d <= 5000 ? 3 : d <= 6000 ? 2 : 1 };
        return g > 4 && Time - last > EaseAfter ? 4 : g;
    }
    /// <summary>What the player can expect from the law of the nearest town, going by the face they are showing.</summary>
    public int GradeHere() => GradeIn(NearestTown(Player.X, Player.Y, out _).Id, Me.Masked);
    /// <summary>The town where the worst of it was done.</summary>
    Town Scene(bool mask) { Warrant w = null; foreach (var x in Warrants) if (x.Who == You && x.Mask == mask && (w == null || x.Amount > w.Amount)) w = x; return w == null ? null : T(w.Town); }

    /// <summary>Has the player lately let fly at somebody with a badge? Until then the lower rungs use a nightstick.</summary>
    bool Fired => Time - Me.FiredAt < FireFor;
    void FiredOn()
    {
        var me = Player; var way = new Vector2(MathF.Cos(me.Dir), MathF.Sin(me.Dir)); foreach (var q in PeopleNear(me.X, me.Y, 46)) if (!q.IsPlayer && q.Alive && (IsLaw(q) || q.Quarry == You) && q.In == me.In) { var v = q.Pos - me.Pos; var l = v.Length(); if (l < 1.5f || Vector2.Dot(v / l, way) > 0.97f) { Me.FiredAt = Time; return; } }
    }
    /// <summary>May this officer use a gun on the player, as things stand?</summary>
    bool MayShoot(Person p) => Fired || Me.Raid is { } r && p.In == r.B || p.Quarry != You && GradeIn(p.Town, Me.Masked) >= 4;

    // ------------------------------------------------------------------ what a town does about it

    bool _alarm;
    public void SetAlerts()
    {
        _alarm = false; Seat county = null, hush = null;
        foreach (var t in Towns)
        {
            var g = -1; Seat most = null; foreach (var s in Everyone()) if (Math.Max(GradeIn(t.Id, false), GradeIn(t.Id, true)) is var k && k > g) { g = k; most = s; } if (g > 0) t.For = most.Body; if (g == t.Alert) continue; using var served = As(t.For); var was = t.Alert; t.Alert = g; var who = GradeIn(t.Id, true) >= g ? "the masked stranger" : Player.Name;
            if (g >= 5 && was < 5) { t.Fear = Math.Min(1, t.Fear + 0.05f); Happen(Ev.Bounty, $"{t.Name} is locked down on account of {who}. There are barricades going up on every road.", 0.85f, t.CX, t.CY, You, town: t.Id); if (g < 7) Toast($"{t.Name} is locked down. They will shoot on sight, and the roads are watched."); }
            if (g < 5 && was >= 5) { hush = _s; Happen(Ev.Bounty, $"The lockdown in {t.Name} is over. Nobody has seen {who} for days.", 0.5f, t.CX, t.CY, You, town: t.Id); } if (g >= 7 && was < 7) county = _s; Posts(t);
        }
        using var last = As(county ?? hush); if (county != null) { Toast("The whole county is locked down. Shops shut at noon, houses are searched, and everybody is looking for you."); Happen(Ev.Bounty, "Every town in the county is locked down. Shops are to shut at noon, and no door is to stay closed to the law.", 1, Player.X, Player.Y, You); } else if (hush != null) Toast("The barricades are coming down. They think you have gone.");
    }

    /// <summary>Marks out where barricades belong: where the roads come into town, and out in the county when it has come to that.</summary>
    void Posts(Town t)
    {
        Barricades.RemoveAll(x => x.Town == t.Id && !x.Up && t.Alert < x.Need); if (t.Alert < 5) return;
        foreach (var r in Roads)
        {
            if (Nodes[r.A].Gang >= 0 || Nodes[r.B].Gang >= 0 || r.N < 4) continue; bool a = Nodes[r.A].Town == t.Id, b = Nodes[r.B].Town == t.Id;
            if ((a || b) && !Barricades.Exists(x => x.Town == t.Id && x.Road == r.Id && x.Need == 5)) for (var k = 1; k < r.N - 1; k++) { var i = a ? k : r.N - 1 - k; if (Vector2.Distance(r.P(i), new(t.CX, t.CY)) > t.Zone + 8 && Post(r, i, 5)) break; }
            if (t.Alert >= 7 && r.Length > 260 && !Barricades.Exists(x => x.Road == r.Id && x.Need == 7) && NearestTown(r.P(r.N / 2).X, r.P(r.N / 2).Y, out _) == t) for (var k = 0; k < r.N / 4; k++) if (Post(r, r.N / 2 + k, 7)) break;
        }
        bool Post(Road r, int i, int need)
        {
            if (i < 1 || i > r.N - 2) return false; var p = r.P(i); var d = r.P(i + 1) - r.P(i - 1); if (d.LengthSquared() < 0.01f || WaterD[Idx(p.X, p.Y)] > 0 || BuildingsNear(p.X, p.Y, 9).Any() || (Pave)Paving[Idx(p.X, p.Y)] is Pave.Bridge or Pave.Rail || Barricades.Exists(x => Vector2.Distance(new(x.X, x.Y), p) < 30)) return false;
            var q = new Barricade { Id = NextBarricade++, Town = t.Id, Road = r.Id, Need = need, X = p.X, Y = p.Y, Dir = MathF.Atan2(d.Y, d.X), Since = Time }; if (Footing(q).Count < 4) return false; Barricades.Add(q); return true;
        }
    }
    static Vector2 Beside(Barricade x, float along, float across) { float c = MathF.Cos(x.Dir), s = MathF.Sin(x.Dir); return new(x.X + c * along - s * across, x.Y + s * along + c * across); }
    /// <summary>The cells the two trestles stand on. The middle of the road stays open, wide enough for a wagon.</summary>
    List<long> Footing(Barricade x)
    {
        var l = new List<long>(); foreach (var side in new[] { -1, 1 }) for (var o = 2.4f; o < 5.2f; o += 0.7f) { var q = Beside(x, 0, o * side); if (!InMap((int)q.X, (int)q.Y)) continue; var c = Idx(q.X, q.Y); if (Block[c] == 0 && WaterD[c] == 0 && (Pave)Paving[c] is not (Pave.Rail or Pave.Bridge) && !l.Contains(c)) l.Add(c); } return l;
    }
    public void Raise(Barricade x) { x.Cells = Footing(x); foreach (var c in x.Cells) Block[c] |= (byte)Blk.Thing; x.Up = true; }
    void Strike(Barricade x) { foreach (var c in x.Cells) Block[c] &= (byte)~Blk.Thing; x.Cells.Clear(); x.Up = false; }
    /// <summary>A charge close by leaves nothing of a barricade but splinters.</summary>
    void Splinter(Vector2 at, float far) { foreach (var x in Barricades.ToList()) if (x.Up && Vector2.Distance(new(x.X, x.Y), at) < far) { Strike(x); Barricades.Remove(x); Emit(Fxk.Smash, x.X, x.Y); if (T(x.Town) is { } t) Posts(t); } }

    /// <summary>While the whole county is after somebody, shops shut at noon and the saloon and the bank not open at all.</summary>
    public bool Curfew(Building b) => b.Biz != null && T(b.Town) is { Alert: >= 7 } && (b.Kind is BKind.Saloon or BKind.Bank or BKind.Gunsmith || Hour >= 12 && b.Kind is BKind.Store or BKind.Tailor or BKind.Barber or BKind.Leather or BKind.Bakery or BKind.News or BKind.Livery);

    // ------------------------------------------------------------------ and what its officers do

    const int BarrierPlanks = 6;
    /// <summary>What an officer does while there is a price on the player worth turning out for. Nothing, when it is an ordinary day.</summary>
    List<PlanStep> AlarmDuty(Person p, Building b, Town t)
    {
        bool Taken(Barricade x) => People.Exists(q => q != p && q.Alive && q.Town == t.Id && q.Plan.Exists(k => k.K == Step.Barrier && k.A == x.Id));
        if (Barricades.Find(x => x.Town == t.Id && x.Up && t.Alert < x.Need && !Taken(x)) is { } old) { p.Doing = "taking a barricade down"; return [new PlanStep(Step.Barrier) { A = old.Id, B = 1 }]; } if (t.Alert < 2) return null;
        if (t.Alert >= 5)
        {
            if (!Barricades.Exists(x => x.Town == t.Id)) Posts(t); if (Barricades.Find(x => x.Town == t.Id && !x.Up && !Taken(x)) is { } gap && (p.Inv[(int)G.Plank] >= BarrierPlanks || b.Stock[(int)G.Plank] >= BarrierPlanks || Find(t.Id, BKind.TownHall) is { } hall && Free(hall, G.Plank) >= BarrierPlanks || PlankShop(t) != null)) { p.Doing = "putting up a barricade"; return [new PlanStep(Step.Barrier) { A = gap.Id }]; }
            var post = Barricades.Where(x => x.Town == t.Id && x.Up).Select(x => (x, n: People.Count(q => q != p && q.Alive && q.Plan.Exists(k => k.K == Step.Wait && k.B == -9 && k.A == x.Id)))).Where(x => x.n < 2).OrderBy(x => x.n * 1000 + Vector2.Distance(new(x.x.X, x.x.Y), p.Pos)).FirstOrDefault().x;
            if (post != null && R.Chance(0.5f)) { p.Doing = "holding a barricade"; var side = p.Id % 2 == 0 ? 1 : -1; return [Go(Beside(post, 1.6f, 1.9f * side), true), new PlanStep(Step.Wait) { A = post.Id, B = -9, Dur = R.F(35, 70), Pose = Pose.Baton }]; }
            if (t.Alert >= 7 && R.Chance(0.45f) && Suspected(t) is { } house) { p.Doing = $"searching {NameOf(house)}"; return [new PlanStep(Step.Search) { A = house.Id }]; }
        }
        if (!R.Chance(t.Alert switch { 2 => 0.35f, 3 => 0.55f, 4 => 0.85f, _ => 1 })) return null; if (t.Alert < 4 || R.Chance(0.4f)) { p.Doing = $"riding round {t.Name}"; return Round(p, t); }
        p.Doing = "going through the streets"; var plan = new List<PlanStep>(); for (var i = 0; i < 4; i++) { var s = t.Streets[R.I(t.Streets.Count)]; var k = R.F(4, Math.Max(5, s.Len - 4)); var off = (R.Chance(0.5f) ? 1 : -1) * (s.Width / 2f + 1.2f); plan.Add(Go(s.AlongX ? new(s.X0 + k, s.Y0 + off) : new(s.X0 + off, s.Y0 + k), t.Alert >= 5 && R.Chance(0.3f))); plan.Add(Wait(R.F(2, 6), Pose.Baton)); } return plan;
    }
    /// <summary>Out past the last houses and once about the town, on horseback for whoever has a horse close by.</summary>
    List<PlanStep> Round(Person p, Town t)
    {
        var plan = new List<PlanStep>(); if (p.Riding < 0 && An(p.Horse) is { Dead: false, Rider: < 0 } nag && Vector2.Distance(nag.Pos, p.Pos) < 160) { plan.Add(Go(nag.Pos)); plan.Add(new PlanStep(Step.Mount) { A = nag.Id }); }
        var a = MathF.Atan2(p.Y - t.CY, p.X - t.CX); var turn = R.Chance(0.5f) ? 1 : -1; for (var i = 0; i < 5; i++) { var r = t.Zone + R.F(12, 46); int x = Math.Clamp((int)(t.CX + MathF.Cos(a) * r), 6, S - 7), y = Math.Clamp((int)(t.CY + MathF.Sin(a) * r), 6, S - 7); a += turn * R.F(0.7f, 1.25f); if (!NearestOpen(ref x, ref y, 6) || WaterD[Idx(x, y)] > 0) continue; plan.Add(Go(new(x + 0.5f, y + 0.5f))); plan.Add(Wait(R.F(3, 9))); } return plan;
    }
    /// <summary>Where the law gets boards in a hurry: the nearest shop that has them, then the railroad depot, and failing that any smith or livery with six to spare.</summary>
    Building PlankShop(Town t)
    {
        Building best = null; var bd = 700f; foreach (var x in Buildings) if (x.Biz is { Closed: false } && x.Done && !x.Ruined && (Stocks(x, G.Plank) || !Ours(x.Biz.Owner)) && Free(x, G.Plank) >= BarrierPlanks && Ask(x, G.Plank) * BarrierPlanks <= t.Treasury) { var d = Vector2.Distance(x.Center, new(t.CX, t.CY)) + (Stocks(x, G.Plank) ? 0 : x.Kind == BKind.Station ? 200 : 350); if (d < bd) { bd = d; best = x; } } return best;
    }

    /// <summary>Fetches planks, carries them out to the road and puts them up. The other way about when it is over: down they come, and back to the office for next time.</summary>
    int BarrierStep(Person p, PlanStep s)
    {
        var x = Barricades.Find(q => q.Id == s.A); if (B(p.Job) is not { Kind: BKind.Sheriff } b) b = Find(p.Town, BKind.Sheriff); var t = T(p.Town); if (b == null || t == null || x == null && s.C < 3) return 1; if ((s.Way += Dt) > 420) return 1; var down = s.B == 1; if (s.C == 0 && (down || p.Inv[(int)G.Plank] >= BarrierPlanks)) { s.C = 1; p.Path = null; }
        if (s.C == 0)
        {
            var from = b.Stock[(int)G.Plank] >= BarrierPlanks ? b : Find(t.Id, BKind.TownHall) is { } hall && Free(hall, G.Plank) >= BarrierPlanks ? hall : null; var own = from != null; from ??= PlankShop(t); if (from == null) return 1; var sp = PickSpot(from, own ? Spot.Stand : Spot.Customer, p.Id, p); if (Travel(p, from.Id, sp.Level, from.ToWorld(sp.U, sp.V), true) is var go && go <= 0) { s.T = 0; return go < 0 ? 1 : 0; } p.Pose = own ? Pose.Crouch : Pose.Talk; if (s.T < 3) return 0;
            if (own) Move(from.Stock, p.Inv, G.Plank, BarrierPlanks); else { var cost = Math.Min(t.Treasury, Ask(from, G.Plank) * BarrierPlanks + 50); t.Treasury -= cost; p.Money += cost; var had = p.Money; Sell(from, p, G.Plank, BarrierPlanks); var left = Math.Max(0, cost - (had - p.Money)); p.Money -= left; t.Treasury += left; } if (p.Inv[(int)G.Plank] < BarrierPlanks) return 1; s.C = 1; p.Path = null; return 0;
        }
        if (s.C == 1) { var at = Beside(x, 0.9f, 1.7f); if (Vector2.Distance(p.Pos, at) > 1.2f || p.In >= 0) { s.T = 0; var go = Travel(p, -1, 0, at, true); if (go <= 0 || Vector2.Distance(p.Pos, at) > 5) return go == 0 ? 0 : 1; } s.C = 2; s.T = 0; }
        if (s.C == 2)
        {
            p.Dir = x.Dir + MathF.PI; p.Pose = Pose.Hammer; if (R.Chance(0.03f)) Emit(Fxk.Hammer, p.X, p.Y, 1); if (s.T < (down ? 6 : 10)) return 0; if (!down) { if (x.Up || !Use(p.Inv, G.Plank, BarrierPlanks)) return 1; x.Planks = BarrierPlanks; Raise(x); return 1; }
            if (x.Up) { Strike(x); Make(p.Inv, G.Plank, Math.Max(0, x.Planks - 1)); } Barricades.Remove(x); s.C = 3; p.Path = null;
        }
        if (p.In != b.Id) return Travel(p, b.Id, 0, b.DoorIn, false) < 0 ? 1 : 0; Move(p.Inv, b.Stock, G.Plank, p.Inv[(int)G.Plank]); return 1;
    }

    /// <summary>Whose door to knock at: yours first, then your friends', then anybody's.</summary>
    Building Suspected(Town t)
    { using var served = As(t.For);
        Building best = null; var bs = 0f; foreach (var b in Buildings) { if (b.Town != t.Id || !b.Done || b.Ruined || !Lived(b) && b.Owner != You) continue; if (Math.Abs(_searched.GetValueOrDefault(b.Id, -1e9) - Time) < 1440) continue; var s = R.F(0, 0.6f) + (b.Owner == You || Player.Home == b.Id || Me.RoomAt == b.Id ? 2 : 0); foreach (var i in b.Folk) if (P(i) is { Alive: true } q && q.Rels.TryGetValue(You, out var r) && r.Like > 0.3f) s += r.Like; if (s > bs) { bs = s; best = b; } } if (best != null) _searched[best.Id] = Time; return best;
    }
    readonly Dictionary<int, double> _searched = new();
    /// <summary>Knocks, goes in without waiting to be asked, and looks through the rooms.</summary>
    int SearchStep(Person p, PlanStep s)
    {
        var b = B(s.A); if (b == null || b.Ruined || (s.Way += Dt) > 300) return 1;
        if (s.C == 0) { if (p.In != b.Id && (p.In >= 0 || Vector2.Distance(p.Pos, b.DoorOut) > 0.9f)) { s.T = 0; return Travel(p, -1, 0, b.DoorOut, true) < 0 ? 1 : 0; } if (p.In < 0) { p.Dir = b.DirOf(0, 1); p.Pose = Pose.Knock; if (s.T < 0.2f) { Emit(Fxk.Rattle, p.X, p.Y); Say(p, R.Pick(new[] { "Open up! Law!", "We're coming in!", "Everybody stay where you are!" }), 4); } if (s.T < 3) return 0; } s.C = 1; s.T = 0; p.Path = null; }
        var l = PlanOf(b).Spots; var n = Math.Min(4, l.Count); if (s.C > n) return 1; var sp = l[(s.C * 7 + b.Id) % l.Count]; var r = Travel(p, b.Id, sp.Level, b.ToWorld(sp.U, sp.V), false); if (r < 0) { s.C++; s.T = 0; return 0; } if (r == 0) { s.T = 0; return 0; } p.Pose = s.C % 2 == 0 ? Pose.Crouch : Pose.Stand; if (s.T < 4) return 0;
        if (s.C == 2) foreach (var q in PeopleNear(p.X, p.Y, 9)) if (q != p && !q.IsPlayer && q.In == b.Id && q.Alive && q.Adult(Day) && q.Pose != Pose.Sleep) { Say(q, R.Pick(new[] { "There's nobody here but us!", "You've no right!", "Look all you like.", "Mind the crockery!" }), 4); Gesture(q, Gest.Flinch, 0.6f); q.Fun = Math.Max(0, q.Fun - 0.1f); break; } s.C++; s.T = 0; p.Path = null; return 0;
    }

    /// <summary>With the whole county after somebody, ordinary people with a gun and some nerve go out and look as well.</summary>
    bool SearchParty(Person p, Town t)
    { using var served = As(t.For);
        if (t.Alert < 7 || Hour is < 7 or > 20 || p.Brave < 0.5f || p.LikeOf(You) > 0.3f || !Armed(p) || p.Health < 60 || p.Rest < 0.25f || !R.Chance(0.3f)) return false; Do(p, "out looking with the others", [.. Round(p, t)]); return true;
    }
    /// <summary>Somebody in the street has seen who it is. They shout for the law, and the bold ones come themselves.</summary>
    void Cry(Person by)
    {
        Seen(Player); Say(by, R.Pick(new[] { "There! It's them!", "Over here! They're over here!", "That's the one off the poster!" }), 5); Gesture(by, Gest.Shout, 1.4f); by.Dir = MathF.Atan2(Player.Y - by.Y, Player.X - by.X); Toast($"{Cap(Describe(by))} is shouting for the law.");
        foreach (var q in PeopleNear(by.X, by.Y, 120).ToList()) if (q.Alive && !q.IsPlayer && q.Pose != Pose.Sleep && q.JailUntil < Time && q.Surrender <= 0 && !(q.Plan.Count > 0 && q.Plan[0].K is Step.Attack or Step.Arrest or Step.Escort) && (IsLaw(q) || Vector2.Distance(q.Pos, by.Pos) < 26 && q.Gang < 0 && q.Adult(Day) && q.Brave > 0.55f && q.LikeOf(You) < 0.3f && Armed(q))) { AbortHauls(q); if (IsLaw(q)) q.Duty = true; Do(q, $"going after {(Me.Masked ? "a masked stranger" : Player.Name)}", new PlanStep(Step.Arrest) { A = You }); }
    }

    // ------------------------------------------------------------------ hunters

    /// <summary>How many hunters the price on the player brings, how many days lie between trains that have one aboard, how likely, and how many at once.</summary>
    static (int most, int gap, float chance, int together) Draw(int rung) => rung switch { < 2 => (0, 0, 0, 0), 2 => (1, 4, 0.35f, 1), 3 => (2, 2, 0.5f, 1), 4 => (4, 1, 0.9f, 2), 5 => (6, 0, 1, 2), 6 => (10, 0, 1, 4), _ => (16, 0, 1, 5) };
    /// <summary>With a price that size nobody waits for a tip: they ride the country round the town it happened in.</summary>
    bool Scour(Person p)
    {
        var rung = Rung(p.QuarryMask ? Me.MaskBounty : Player.Bounty); if (rung < 4 || Scene(p.QuarryMask) is not { } t || !R.Chance(rung >= 6 ? 0.75f : 0.6f)) return false; var far = rung switch { 4 => 420f, 5 => 600f, _ => 5000f }; var plan = new List<PlanStep>(); if (p.Riding < 0 && An(p.Horse) is { Dead: false, Rider: < 0 } nag && Vector2.Distance(nag.Pos, p.Pos) < 300) { plan.Add(Go(nag.Pos)); plan.Add(new PlanStep(Step.Mount) { A = nag.Id }); }
        var at = p.Pos; for (var i = 0; i < 3; i++) for (var k = 0; k < 6; k++) { var a = R.F(0, MathF.Tau); var q = at + new Vector2(MathF.Cos(a), MathF.Sin(a)) * R.F(50, 170); int x = (int)q.X, y = (int)q.Y; if (x < 12 || y < 12 || x > S - 13 || y > S - 13 || Vector2.Distance(q, new(t.CX, t.CY)) > far || !NearestOpen(ref x, ref y, 5) || WaterD[Idx(x, y)] > 0) continue; at = new(x + 0.5f, y + 0.5f); plan.Add(Go(at)); plan.Add(Wait(R.F(5, 14))); break; }
        if (at == p.Pos) { plan.Add(Go(new(t.CX + R.F(-40, 40), t.CY + R.F(-20, 20)))); } Do(p, "riding the country for tracks", [.. plan]); return true;
    }
}
