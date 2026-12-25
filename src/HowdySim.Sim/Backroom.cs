using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>
/// The salvage yard at the edge of town buys scrap over the counter. What goes on behind the curtain is another matter: powder
/// by the keg, wire by the coil, blades made for throwing, and a fair price for a watch with no questions about whose it was.
/// Everything there came by wagon like anything else, from the depot, the wire works and a smith who does not talk.
/// </summary>
public sealed partial class World
{
    /// <summary>Goods the yard keeps out of sight.</summary>
    public static bool UnderCounter(G g) => g is G.Throw or G.Dynamite or G.Charge or G.Wire or G.Blaster || Goods.IsPrize(g);
    /// <summary>The nearest yard still in business.</summary>
    public Building YardBy(Vector2 at, float far = float.MaxValue) { Building best = null; foreach (var b in Buildings) if (b.Kind == BKind.Junk && Open(b) && Vector2.Distance(b.Center, at) is var d && d < far) { far = d; best = b; } return best; }
    Person KeeperOf(Building b) { foreach (var s in b.Biz.Slots) if (P(s.Worker) is { Alive: true } p && p.In == b.Id && p.Pose != Pose.Sleep) return p; return null; }

    /// <summary>Will the yard do business with you behind the curtain? They have to have heard of you, or you have to know what to say.</summary>
    public bool Trusted(Building b) => Me.Word || Player.Gang >= 0 || Me.Kills + Me.Robberies >= 3 || KeeperOf(b) is { } k && k.LikeOf(You) > 0.35f;
    /// <summary>Asks to be let into the back. Returns what they say if they will not have it.</summary>
    public string AskBack(Building b)
    {
        if (KeeperOf(b) is not { } k) return "There is nobody here to ask."; foreach (var q in PeopleNear(Player.X, Player.Y, 24)) if (q.Alive && !q.IsPlayer && IsLaw(q) && q.Pose != Pose.Sleep) { Say(k, "Not now. There's a badge about.", 4); return $"{k.Name} looks past you at {Describe(q)}, and shakes their head."; }
        if (!Trusted(b)) { Say(k, R.Pick(new[] { "Back? There's no back.", "Scrap iron's out front, friend.", "I don't follow you." }), 4); return "They do not know you. Somebody who does not care much for the law could tell you what to say."; }
        if (k.LikeOf(You) < -0.4f) return $"{k.Name} will not deal with you."; Know(k, Player, 0.02f, 0.03f); return null;
    }

    /// <summary>Who would know where stolen things are sold: gang folk, bartenders, and people who are none too honest themselves.</summary>
    bool KnowsWord(Person q) => !Me.Word && q.Adult(Day) && !IsLaw(q) && (q.Gang >= 0 || q.Honest < 0.4f || SlotOf(q)?.Trade == Trade.Bartender) && SlotOf(q) is not { Trade: Trade.Shopkeeper } && YardBy(q.Pos) != null;
    const long WordFee = 200; bool WordFree(Person q) => q.Gang >= 0 || q.LikeOf(You) > 0.3f;
    string WordOn(Person q)
    {
        if (YardBy(q.Pos) is not { } yard) return "There was a man. He's gone now."; if (q.LikeOf(You) < -0.15f) return "I wouldn't tell you the time of day."; var paid = !WordFree(q);
        if (paid) { if (Player.Money < WordFee) return $"Knowing things like that costs {Goods.Money(WordFee)}. Come back when you have it."; Player.Money -= WordFee; q.Money += WordFee; Emit(Fxk.Coin, q.X, q.Y); }
        Me.Word = true; Me.Journal.Add($"{Cal.Date(Day)}: heard that {yard.Biz.Name}, by {T(yard.Town)?.Name}, buys and sells without asking."); return $"{(paid ? "That'll do. " : "")}{yard.Biz.Name}, by {T(yard.Town)?.Name}. {Heading(q.Pos, yard.Center)}. Open till the small hours. Ask for what's in the back, and don't say who sent you.";
    }

    // ------------------------------------------------------------------ watches and buckles

    /// <summary>Takes whatever somebody wears that is worth having. Returns what it was, in words.</summary>
    string Strip(Person from, Person to)
    {
        var l = new List<string>(); foreach (var g in Goods.Prizes) { var n = to.IsPlayer ? Math.Min(from.Inv[(int)g], Room(g)) : from.Inv[(int)g]; if (Move(from.Inv, to.Inv, g, n) is > 0 and var k) l.Add(k == 1 ? $"a {Goods.Name(g).ToLowerInvariant()}" : $"{k} {Several(g)}"); }
        return l.Count == 0 ? null : l.Count == 1 ? l[0] : string.Join(", ", l.Take(l.Count - 1)) + " and " + l[^1];
    }
    static string Several(G g) { var n = Goods.Name(g).ToLowerInvariant(); return g switch { G.Silver or G.GoldWatch => n + "es", G.Hat or G.Jacket => n + "s", G.Boots => "pairs of boots", G.Buckle or G.GoldBuckle or G.Throw or G.Broadaxe => n.EndsWith("fe") ? n[..^2] + "ves" : n + "s", _ => n }; }
    public static string Some(G g, int n) => g == G.Boots && n == 1 ? "a pair of boots" : g is G.Hat or G.Jacket or G.Boots or G.Silver or G.GoldWatch or G.Buckle or G.GoldBuckle or G.Throw or G.Broadaxe ? n == 1 ? $"a {Goods.Name(g).ToLowerInvariant()}" : $"{n} {Several(g)}" : $"{n} {Goods.Name(g).ToLowerInvariant()}";

    /// <summary>What people of some means wear: silver first, and gold when they can.</summary>
    void Deck(Person p, bool brought)
    {
        if (p.IsPlayer || !p.Alive || !p.Adult(Day)) return; var r = new Rng(p.Id * 7919 ^ 0x51C4); float a = r.F(0, 1), b = r.F(0, 1); var m = p.Money; var hand = p.Calling is Trade.Rancher or Trade.Hunter or Trade.Outlaw or Trade.Teamster;
        void Put(G g) { p.Inv[(int)g]++; if (brought) Ledger.Imported[(int)g]++; }
        if (m > 40000 ? a < 0.75f : m > 14000 && a < 0.14f) Put(G.GoldWatch); else if (m > 14000 ? a < 0.62f : m > 5000 ? a < 0.30f : m > 1500 && a < 0.10f) Put(G.Silver);
        if (m > 30000 ? b < 0.35f : m > 12000 && b < 0.06f) Put(G.GoldBuckle); else if (hand ? b < 0.24f : m > 5000 && b < 0.14f) Put(G.Buckle);
    }
    /// <summary>Set once everybody has been given what they had all along.</summary>
    public bool Decked;
    void DeckAll(bool brought)
    {
        if (Decked) return; Decked = true; foreach (var p in People) Deck(p, brought);
        foreach (var b in Buildings) { if (!Lived(b) || b.Folk.Count == 0 || b.Kind == BKind.Hideout || b.Project >= 0 || b.Ruined || Ours(b.Owner)) continue; var r = new Rng(b.Seed ^ 0x3E11); var rank = b.Kind switch { BKind.Mansion or BKind.Villa => 4, BKind.Townhouse => 3, BKind.TallHouse => 2, BKind.House or BKind.Ranch => 1, _ => 0 }; foreach (var (g, c) in new[] { (G.Silver, 0.05f + 0.09f * rank), (G.Buckle, 0.06f + 0.04f * rank), (G.GoldWatch, 0.10f * MathF.Max(0, rank - 1)), (G.GoldBuckle, 0.06f * MathF.Max(0, rank - 1)) }) if (r.F(0, 1) < c) { b.Stock[(int)g]++; if (brought) Ledger.Imported[(int)g]++; } }
    }
    /// <summary>What somebody with money left over would like to be seen wearing next.</summary>
    static G Vanity(Person p) { bool Has(G g) => p.Inv[(int)g] > 0; var watch = Has(G.Silver) || Has(G.GoldWatch); return p.Money > 45000 && !Has(G.GoldWatch) ? G.GoldWatch : p.Money > 36000 && !Has(G.GoldBuckle) ? G.GoldBuckle : p.Money > 9000 && !watch ? G.Silver : p.Money > 6500 && !Has(G.Buckle) && !Has(G.GoldBuckle) ? G.Buckle : G.Count; }

    /// <summary>Gangs turn what they took into money, and people with nothing left part with grandfather's watch.</summary>
    bool Peddle(Person p)
    {
        var any = false; foreach (var g in Goods.Prizes) any |= p.Inv[(int)g] > 0; if (!any || p.Gang < 0 && p.Money >= 120 || YardBy(p.Pos, 1000) is not { } yard || !OpenNow(yard) || KeeperOf(yard) == null || yard.Biz.Till < 800) return false;
        Do(p, "doing business at the yard", In(yard.Id, Spot.Customer), new PlanStep(Step.Peddle) { A = yard.Id }); return true;
    }
    int PeddleStep(Person p, PlanStep s) { if (B(s.A) is not { Biz: not null } b || p.In != b.Id) return 1; p.Pose = Pose.Talk; if (s.T < 5) return 0; var had = p.Money; foreach (var g in Goods.Prizes) BuyFrom(b, p, g, p.Inv[(int)g]); if (p.Money > had) Emit(Fxk.Coin, p.X, p.Y); return 1; }
    /// <summary>The yard sends its watches out of the territory: to the depot by wagon, and East on the next train.</summary>
    void ShipPrizes()
    {
        foreach (var b in Buildings) if (b.Kind == BKind.Junk && Open(b)) foreach (var g in Goods.Prizes)
        {
            var n = Free(b, g) - 1; if (n <= 0) continue; Building st = null; var near = float.MaxValue; foreach (var id in StopB) if (B(id) is { } q && Open(q) && Vector2.Distance(q.Center, b.Center) is var d && d < near) { near = d; st = q; } if (st == null) return;
            var unit = (long)Goods.Of(g).Price * 7 / 10; if (st.Biz.Till > unit * n + 500) PlaceOrder(st, b, g, n, unit, near > LocalHaul, null);
        }
    }

    // ------------------------------------------------------------------ a knife through the air

    const float KnifeFar = 20; 
    /// <summary>Sends the knife in your hand on its way. It makes no more noise than a bird.</summary>
    void Fling(Person p)
    {
        if (p.Inv[(int)G.Throw] <= 0) return; p.Inv[(int)G.Throw]--; p.Cooldown = 0.55f; p.PoseT = 0; p.Pose = Pose.Punch; Emit(Fxk.Cloth, p.X, p.Y); _threw = p.Inv[(int)G.Throw] <= 0;
        var z = StandHeight(p.X, p.Y, p.In, p.Level) + (p.Riding >= 0 ? 2.3f : 1.45f); var d = MathF.Max(1.5f, Vector2.Distance(p.Pos, Ctl.AimAt)); var a = Ctl.AimDir + R.Gauss() * 0.018f * Loose; var rise = (Ctl.AimZ != 0 ? (Ctl.AimZ - z) / d : -0.02f) + KnifeFall * d / 2;
        Bullets.Add(new Bullet { X = p.X + MathF.Cos(a) * 0.4f, Y = p.Y + MathF.Sin(a) * 0.4f, Z = z, DX = MathF.Cos(a), DY = MathF.Sin(a), DZ = Math.Clamp(rise, -1.2f, 1.2f), Left = KnifeFar, Damage = 36, By = p.Id, In = p.In, Level = p.Level, Head = Ctl.Head, Odds = 0.6f, Blade = true });
    }
    /// <summary>How much steeper a thrown knife falls with every metre.</summary>
    const float KnifeFall = 0.017f;
    /// <summary>A knife only goes through what is open already.</summary>
    bool Gap(Bullet s, Building b, int side, float a, float z)
    {
        var h = b.Harm; var (dw, dh, way, _) = Shell.DoorOf(b); if (side == 0 && z > Shell.Floor && z < Shell.Floor + dh && MathF.Abs(a - b.DoorU) < dw / 2) return way == Way.Barn && b.Kind != BKind.Carpenter || h is { Door: <= 0 } || way == Way.Bat && z is < 0.75f or > 1.75f;
        var wins = Shell.Windows(b); for (var i = 0; i < wins.Count; i++) { var w = wins[i]; if (w.Side != side || MathF.Abs(a - w.A) > w.W / 2 || z < w.Z || z > w.Z + w.H) continue; if (h?.Of(i) is { Out: true }) return true; CrackPane(b, i, a, z, 0.3f); if (s.By == You) Broke(b, "broke a window at", 200); return false; }
        return h?.F is { } f && f.Clear(side, a, z);
    }
    /// <summary>Somebody who never saw it coming does not get up again.</summary>
    void KnifeHit(Bullet b, Person q)
    {
        var by = P(b.By); var toward = MathF.Abs(MathF.IEEERemainder(MathF.Atan2(-b.DY, -b.DX) - q.Dir, MathF.Tau)); var saw = q.Pose != Pose.Sleep && (toward < 1.1f || q.FoeUntil > Time && q.FoeId == b.By) && q.Surrender <= 0; var skull = b.Head == q.Id && R.Chance(b.Odds);
        Emit(Fxk.Thud, q.X, q.Y); Hurt(q, skull || !saw ? 140 : b.Damage * R.F(0.95f, 1.45f), b.By, "was killed by a thrown knife"); q.Bleed = Math.Min(1, q.Bleed + 0.5f); if (b.By == You) { HitCount++; HitKilled = !q.Alive; HitHead = skull; } if (by != null) GunCrime(by, q, "threw a knife at");
    }
    /// <summary>The knife comes to rest: in a wall, in the grass, or beside whoever it hit.</summary>
    void KnifeLands(Bullet b)
    {
        float x = b.X - b.DX * 0.35f, y = b.Y - b.DY * 0.35f; var floor = StandHeight(x, y, b.In, b.Level); var up = MathF.Max(0, b.Z - floor); if (b.Hit) up = 0;
        Emit(up > 0.3f ? Fxk.Chop : Fxk.Dust, x, y); Lay(G.Throw, 1, x, y, b.In, b.Level, up > 0.3f && !b.Hit && b.Left > 0 ? MathF.Min(up, 1.9f) : 0, MathF.Atan2(b.DY, b.DX));
    }
    /// <summary>Knives still in the air when the world is put away are on the ground when it is opened again.</summary>
    void GroundKnives() { for (var i = Bullets.Count - 1; i >= 0; i--) if (Bullets[i].Blade) { Bullets[i].Hit = true; KnifeLands(Bullets[i]); Bullets.RemoveAt(i); } }

    // ------------------------------------------------------------------ what lies about

    public Drop Lay(G g, int n, float x, float y, int inn = -1, int level = 0, float up = 0, float dir = 0, int look = 0) { var d = new Drop { Id = Drops.Count, X = x, Y = y, Good = g, N = n, In = inn, Level = level, Up = up, Dir = dir, Look = look }; Drops.Add(d); return d; }
    void DropOptions(Person p, Action<Act, string, int, float, float> add)
    {
        Drop best = null; var bd = 1.8f; foreach (var d in Drops) if (!d.Gone && d.Foul == 0 && d.In == p.In && (d.In < 0 || d.Level == p.Level) && Vector2.Distance(new(d.X, d.Y), p.Pos) is var q && q < bd) { bd = q; best = d; }
        if (best is { Good: G.Hat }) add(Act.Don, $"{(p.Hat > 0 ? "Swap hats for" : "Put on")} the {Called(best)}", best.Id, best.X, best.Y); if (best != null) add(Act.Pick, best.Money > 0 ? $"Pick up {Goods.Money(best.Money)}" : best.Up > 0.3f ? $"Pull out the {Goods.Name(best.Good).ToLowerInvariant()}" : best.Good == G.Hat ? $"Take the {Called(best)} along" : $"Pick up {Some(best.Good, best.N)}", best.Id, best.X, best.Y);
    }
    /// <summary>Your own knives come back to your hand when you walk past where they fell.</summary>
    void Gather(Person p)
    {
        if (!p.Alive || p.Riding >= 0 || p.Driving >= 0) return; foreach (var d in Drops) if (!d.Gone && d.Good == G.Throw && d.In == p.In && (d.In < 0 || d.Level == p.Level) && MathF.Abs(d.X - p.X) + MathF.Abs(d.Y - p.Y) < 1.1f && Room(G.Throw) > 0) { d.Gone = true; p.Inv[(int)G.Throw] += d.N; d.N = 0; Emit(Fxk.Cloth, p.X, p.Y); if (_threw && p.Weapon == G.Count) TakeUp(p, G.Throw); _threw = false; }
    }
}
