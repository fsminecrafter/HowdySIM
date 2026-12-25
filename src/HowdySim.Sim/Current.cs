using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>A pole carrying the current. Each hangs from an earlier one, or from the power house itself.</summary>
public sealed class Pole { public float X, Y, Tilt, Dir; public int From = -1; public bool Down; [JsonIgnore] public Vector2 At => new(X, Y); }

/// <summary>
/// Light after dark. A young town burns gas lamps along its main street, and somebody from the town hall goes round
/// lighting them. When the council can pay for a power house, linemen carry the wires out pole by pole, the street lamps
/// are changed one at a time, and whoever can afford it has bulbs put in. Break the dynamo and all of it goes dark.
/// </summary>
public sealed partial class World
{
    public const byte LampGas = 1, LampLit = 2, LampOut = 4; const float Stretch = 25, Reach_ = 24;
    [JsonIgnore] readonly Dictionary<int, double> _noWay = new();

    public Building Plant(Town t) { foreach (var b in Buildings) if (b.Kind == BKind.Power && b.Town == t.Id && b.Done && !b.Ruined && b.Project < 0) return b; return null; }
    /// <summary>Which piece in the power house is the dynamo, or -1.</summary>
    public int DynamoOf(Building b) => PieceOf(b, Furn.Dynamo);
    public bool Spins(Building plant) => plant != null && DynamoOf(plant) is >= 0 and var i && !InBits(plant, i) && !InBits(plant, PieceOf(plant, Furn.Board));
    /// <summary>Where the wires leave the power house: a pair of posts with insulators behind it.</summary>
    public static Vector2 RootOf(Building plant) => plant.ToWorld(2.45f, plant.D + 1.6f);
    public int PieceOf(Building b, Furn k) { var l = PlanOf(b).Items; for (var i = 0; i < l.Count; i++) if (l[i].Kind == k) return i; return -1; }

    static void Lined(Town t) { while (t.LampS.Count < t.LampX.Count) t.LampS.Add(0); }
    public static bool Gas(Town t, int i) => i < t.LampS.Count && (t.LampS[i] & LampGas) != 0;
    public static bool Shattered(Town t, int i) => i < t.LampS.Count && (t.LampS[i] & LampOut) != 0;

    /// <summary>Poles the current still reaches. A line that is down cuts off everything behind it.</summary>
    bool[] Fed(Town t)
    {
        if (t.Fed != null && t.Fed.Length == t.Poles.Count) return t.Fed; var a = new bool[t.Poles.Count]; for (var i = 0; i < a.Length; i++) { var p = t.Poles[i]; a[i] = !p.Down && p.Tilt < 0.1f && (p.From < 0 || a[p.From]); }
        t.LampFrom = new int[t.LampX.Count]; for (var i = 0; i < t.LampX.Count; i++) t.LampFrom[i] = NearPole(t, new(t.LampX[i], t.LampY[i]), Reach_ + 4); return t.Fed = a;
    }
    static void Rewire(Town t) => t.Fed = null;
    static int NearPole(Town t, Vector2 q, float most) { var best = -1; var bd = most * most; for (var i = 0; i < t.Poles.Count; i++) { var d = Vector2.DistanceSquared(t.Poles[i].At, q); if (d < bd) { bd = d; best = i; } } return best; }
    /// <summary>Does this street lamp burn just now?</summary>
    public bool Burning(Town t, int i)
    {
        if (i < t.LampS.Count) { if ((t.LampS[i] & LampOut) != 0) return false; if ((t.LampS[i] & LampGas) != 0) return (t.LampS[i] & LampLit) != 0; } if (!t.PowerOn) return false; var f = Fed(t); if (t.LampFrom.Length <= i) { Rewire(t); f = Fed(t); } var p = t.LampFrom[i]; return p >= 0 && f[p];
    }
    /// <summary>How brightly the bulbs burn. They come up slowly while the dynamo gathers speed, and never sit quite still.</summary>
    public static float Glow(Town t, double now) { var a = (float)(now - t.OnAt); return Mx.Smooth(0, 3, a) * (0.985f + 0.015f * MathF.Sin((float)now * 9)); }
    /// <summary>Is there current at the lamps of this building?</summary>
    public bool Current(Building b)
    {
        if (b.Hook == -1 || T(b.Town) is not { PowerOn: true } t) return false; if (b.Hook == -2) return true; var f = Fed(t); return b.Hook < f.Length && f[b.Hook];
    }

    // ------------------------------------------------------------------ the hour

    /// <summary>Sacks of coal an hour for everything that hangs on the wires.</summary>
    float LoadOf(Town t) { var n = 0f; for (var i = 0; i < t.LampX.Count; i++) if (!Gas(t, i) && !Shattered(t, i)) n += 1; foreach (var b in Buildings) if (b.Town == t.Id && b.Hook != -1 && !b.Ruined) n += b.Spec.Levels * 1.4f; return n; }
    void HourPower(Town t, int hour)
    {
        Lined(t); var plant = Plant(t); if (plant != null) plant.Hook = -2; var dark = hour >= 17 || hour < 7; if (plant == null) { PowerOff(t); if (!dark) Snuff(t); return; } if (!dark) { Snuff(t); PowerOff(t); return; }
        var man = plant.Biz.Slots.Find(s => s.Trade == Trade.Engineer && P(s.Worker) is { Alive: true } q && q.JailUntil <= Time); t.Owed += LoadOf(t) / 55f + 0.3f; var sacks = (int)t.Owed; t.Owed -= sacks; var wrecked = !Spins(plant);
        if (t.Pulled && hour != t.PulledAt && P(man?.Worker ?? -1) is { } eng && (eng.In == plant.Id || hour is >= 7 and < 19)) t.Pulled = false;
        var on = man != null && !plant.Biz.Closed && !wrecked && !t.Pulled && (sacks == 0 ? plant.Stock[(int)G.Coal] > 0 : Use(plant.Stock, G.Coal, sacks)); if (on) { PowerUp(t); plant.Smoke = 1; plant.Lit = plant.Bright = true; } else PowerOff(t);
        if (!on && hour == 19 && t.LampS.Exists(s => (s & LampGas) == 0) && !Events.TakeLast(60).Any(e => e.Kind == Ev.Blackout && e.Town == t.Id && Time - e.Time < 5000))
            Happen(Ev.Blackout, wrecked ? $"{t.Name} is dark. The machinery at the power house is wrecked, and there will be no current until it is made good." : man == null ? $"The electric lamps of {t.Name} stayed dark. There is no engineer to run the power house." : t.Pulled ? $"The electric lamps of {t.Name} stayed dark. Somebody has thrown the main switch." : $"The electric lamps of {t.Name} stayed dark. The power house has no coal.", 0.6f, t.CX, t.CY, place: plant.Id, town: t.Id);
    }
    void PowerUp(Town t)
    {
        if (t.PowerOn) return; t.PowerOn = true; t.OnAt = Time; Rewire(t); if (!t.Wired && t.Poles.Count > 0) { t.Wired = true; Happen(Ev.Lamps, $"The dynamo in {t.Name} turned for the first time tonight. People stood in the street to look at a lamp that burns without a flame.", 0.8f, t.CX, t.CY, town: t.Id); }
        foreach (var b in Buildings) if (b.Town == t.Id && b.Lit && !b.Bright && Current(b)) b.Bright = true; // somebody turns the oil lamp down and presses the button
    }
    /// <summary>The current stops. Everything that hung on it goes out in the same second.</summary>
    void PowerOff(Town t) { if (!t.PowerOn) return; t.PowerOn = false; t.CutAt = Time; foreach (var b in Buildings) if (b.Town == t.Id && b.Bright) { b.Bright = false; b.Lit = false; b.Seen = 0; } }
    /// <summary>A line has come down or a dynamo has stopped: whoever sits behind it is in the dark.</summary>
    void Darken(Town t) { Rewire(t); foreach (var b in Buildings) if (b.Town == t.Id && b.Bright && !Current(b)) { b.Bright = false; b.Lit = false; b.Seen = 0; } }
    void Snuff(Town t) { for (var i = 0; i < t.LampS.Count; i++) t.LampS[i] &= unchecked((byte)~LampLit); }

    /// <summary>Called when a piece of furniture breaks: the dynamo takes the whole town with it.</summary>
    void Wrecked(Building b, Furn f, int by)
    {
        if (f is not (Furn.Dynamo or Furn.Board) || b.Kind != BKind.Power || T(b.Town) is not { } t) return; var lit = t.PowerOn; var c = PlanOf(b).Items[PieceOf(b, f)]; var at = b.ToWorld(c.U, c.V); for (var i = 0; i < 6; i++) Emit(Fxk.Bolt, at.X + R.F(-1.2f, 1.2f), at.Y + R.F(-0.9f, 0.9f), b.Z + 1 + R.F(0, 1)); PowerOff(t); if (!t.LampS.Exists(s => (s & LampGas) == 0) && !Buildings.Exists(q => q.Town == t.Id && q.Hook >= 0) || !lit && InBits(b, PieceOf(b, f == Furn.Dynamo ? Furn.Board : Furn.Dynamo))) return;
        Happen(Ev.Blackout, $"{(lit ? $"Every electric lamp in {t.Name} went out at once" : $"There will be no electric light in {t.Name} tonight")}. The {(f == Furn.Dynamo ? "dynamo" : "switchboard")} at the power house has been smashed.", 0.8f, b.Center.X, b.Center.Y, place: b.Id, town: t.Id); t.Fear = Math.Min(1, t.Fear + 0.12f); foreach (var _ in Everyone()) if (Vector2.Distance(Player.Pos, new(t.CX, t.CY)) < 260) Toast(lit ? "Every lamp in town goes out." : "That is the end of the " + (f == Furn.Dynamo ? "dynamo" : "switchboard") + ". The town will be dark tonight."); 
    }
    /// <summary>Dynamite next to a pole brings it down with its wires. Street lamps fare no better.</summary>
    void FellPoles(Vector3 at, float power)
    {
        var far = 3.4f * MathF.Sqrt(power); foreach (var t in Towns)
        {
            if (Vector2.Distance(new(t.CX, t.CY), new(at.X, at.Y)) > t.Zone + 160) continue; var hit = false; for (var i = 0; i < t.Poles.Count; i++) { var p = t.Poles[i]; if (p.Down || Vector2.Distance(p.At, new(at.X, at.Y)) > far) continue; p.Down = true; p.Tilt = 0.02f; p.Dir = MathF.Atan2(p.Y - at.Y, p.X - at.X); hit = true; Block[Idx(p.X, p.Y)] &= unchecked((byte)~(byte)Blk.Thing); Emit(Fxk.Bolt, p.X, p.Y, 6); }
            Lined(t); for (var i = 0; i < t.LampX.Count; i++) if (!Shattered(t, i) && Vector2.Distance(new(t.LampX[i], t.LampY[i]), new(at.X, at.Y)) < far) { t.LampS[i] = (byte)((t.LampS[i] | LampOut) & ~LampLit); Emit(Fxk.Shatter, t.LampX[i], t.LampY[i], 3.6f, 0.6f); hit = true; } if (hit) Darken(t);
        }
    }
    void TickPoles() { foreach (var t in Towns) foreach (var p in t.Poles) if (p.Down && p.Tilt < 1) p.Tilt = Math.Min(1, p.Tilt * (1 + 2.6f * Dt) + 0.02f * Dt); }

    /// <summary>The engineer sees which switch is open, and closes it.</summary>
    int BreakerStep(Person p, PlanStep s)
    {
        var b = B(s.A); if (b == null || T(b.Town) is not { Pulled: true } t || !Spins(b)) return 1; var it = PlanOf(b).Items[PieceOf(b, Furn.Board)]; var at = b.ToWorld(it.U + 0.7f, it.V - 0.9f); if (p.In != b.Id || Vector2.Distance(p.Pos, at) > 0.8f) { if (s.T > 60) return -1; var r = Travel(p, b.Id, 0, at, false); return r < 0 ? -1 : 0; }
        p.Dir = b.DirOf(0, 1); p.Pose = Pose.Stand; if (s.C == 0) { s.C = 1; s.T = 0; Gesture(p, Gest.Lamp, 1.2f); } if (s.T < 2.5f) return 0; t.Pulled = false; Emit(Fxk.Bolt, at.X, at.Y, b.Z + 1.6f); if ((Hour >= 17 || Hour < 7) && b.Stock[(int)G.Coal] > 0) { PowerUp(t); b.Lit = b.Bright = true; } return 1;
    }

    // ------------------------------------------------------------------ carrying the wires out

    /// <summary>Can this place pay for having bulbs put in, and does anybody there want them? The well-off go first.</summary>
    float Wants(Building b, Town t)
    { using var served = As(b.Owner);
        if (b.Hook != -1 || !b.Done || b.Ruined || b.Project >= 0 || b.Town != t.Id || b.Harm?.F != null || Shell.Cave(b.Kind) || b.Kind is BKind.Power or BKind.Hideout or BKind.Shack or BKind.Hovel or BKind.Barn or BKind.LumberCamp or BKind.Quarry or BKind.ClayPit || b.CutOff > Day || Vector2.Distance(b.Center, new(t.CX, t.CY)) > t.Zone + 25) return -1; if (_noWay.TryGetValue(b.Id, out var until) && until > Time) return -1;
        var c = HookCost(b); if (Ours(b.Owner)) return b.Asked && Player.Money >= c ? 9 : -1; if (b.Asked) return 8; if (Day - b.BuiltDay < 1) return -1; if (Specs.Public(b.Kind)) return t.Treasury > 30000 ? 3 : -1; if (b.Biz is { } z) return z.Closed || z.Till < c * 5 + 2500 ? -1 : 2 + z.Till / 100000f; var m = Purse(b); return m > c * 9 ? 1 + m / 200000f : -1;
    }
    long Purse(Building b) { long m = 0; if (b.Owner >= 0 && P(b.Owner) is { Alive: true } o && b.Folk.Contains(o.Id)) return o.Money; foreach (var id in b.Folk) if (P(id) is { Alive: true } q) m += q.Money; return m; }
    static int BulbsOf(Building b) => 2 + b.Spec.Levels * 2 + b.W * b.D / 60;
    public long HookCost(Building b) => BulbsOf(b) * Goods.Of(G.Bulb).Price + 2 * Goods.Of(G.Wire).Price + 80;
    bool Bill(Building b, Town t, long c)
    { using var served = As(b.Owner);
        if (b.Owner == You) { if (b.Biz is { } my && my.Till >= c) { my.Till -= c; return true; } if (Player.Money < c) return false; Player.Money -= c; return true; } if (Specs.Public(b.Kind)) { if (t.Treasury < c) return false; t.Treasury -= c; return true; } if (b.Biz is { Closed: false } z) { if (z.Till < c) return false; z.Till -= c; return true; }
        if (P(b.Owner) is { Alive: true } o && b.Folk.Contains(o.Id) && o.Money >= c) { o.Money -= c; return true; } if (Purse(b) < c || b.Owner >= 0 && P(b.Owner) is { Alive: true } w && b.Folk.Contains(w.Id)) return false; foreach (var id in b.Folk) if (P(id) is { Alive: true } q && c > 0) { var n = Math.Min(c, q.Money); q.Money -= n; c -= n; } return c <= 0;
    }
    /// <summary>Everybody on the wires pays the company by the day, and the town pays for its street lamps. Whoever cannot is cut off.</summary>
    void DayPower(Town t)
    {
        var plant = Plant(t); if (plant?.Biz == null) return; foreach (var b in Buildings) { if (b.Town != t.Id || b.Hook == -1) continue; if (b.Ruined) { b.Hook = -1; continue; } if (b.Kind == BKind.Power || b.Biz == null && b.Folk.Count == 0) continue; var c = (b.Biz != null ? 5 : 2) * b.Spec.Levels; if (Bill(b, t, c)) { Earn(plant, c); b.Owing = 0; } else if (++b.Owing > 3) { b.Hook = -1; b.Owing = 0; b.Bright = false; b.CutOff = Day + 8; if (Ours(b.Owner)) using (As(b.Owner)) Toast($"The power company has cut off {NameOf(b)}. The bill was not paid."); } }
        var lamps = 0; for (var i = 0; i < t.LampX.Count; i++) if (!Gas(t, i)) lamps++; var due = Math.Min(t.Treasury, lamps * 3L); if (plant.Biz.Owner != -1 && due > 0) { t.Treasury -= due; t.Ran += due; Earn(plant, due); }
    }

    /// <summary>Would a pole stand here without being in the way?</summary>
    bool PoleRoom(Town t, float x, float y)
    {
        if (!InMap((int)x, (int)y) || x < 6 || y < 6 || x > S - 6 || y > S - 6) return false; var i = Idx(x, y); if (Block[i] != 0 || Paving[i] is (byte)Pave.Rail or (byte)Pave.Bridge || BuildingAt(x, y, 0.7f) != null || NearRail(x, y) < 4) return false; for (var k = 0; k < t.LampX.Count; k++) if (MathF.Abs(t.LampX[k] - x) + MathF.Abs(t.LampY[k] - y) < 2.5f) return false;
        foreach (var b in BuildingsNear(x, y, 5)) if (Vector2.DistanceSquared(b.DoorOut, new(x, y)) < 4.5f) return false; foreach (var s in t.Streets) { var a = s.AlongX ? x - s.X0 : y - s.Y0; var o = s.AlongX ? y - s.Y0 : x - s.X0; if (a > -4 && a < s.Len + 4 && MathF.Abs(o) < s.Width / 2f + 0.6f) return false; } return true;
    }
    float Across(Vector2 a, Vector2 b) { var d = Vector2.Distance(a, b); var n = 0f; for (var k = 2f; k < d - 1; k += 2) { var q = Vector2.Lerp(a, b, k / d); if (BuildingAt(q.X, q.Y) != null) n += 7; } return n; }
    /// <summary>The next pole on the way to a place, or null when the line cannot get there.</summary>
    (Vector2 at, int from)? NextPole(Town t, Vector2 to, Building plant)
    {
        // from the nearest pole if the ground allows, or else from one of the next few
        var l = new List<(float d, int i)> { (Vector2.Distance(RootOf(plant), to), -1) }; for (var i = 0; i < t.Poles.Count; i++) if (!t.Poles[i].Down) l.Add((Vector2.Distance(t.Poles[i].At, to), i)); l.Sort(); for (var k = 0; k < Math.Min(l.Count, 5); k++) if (Onward(t, to, plant, l[k].i, l[0].d) is { } r) return r; return null;
    }
    (Vector2 at, int from)? Onward(Town t, Vector2 to, Building plant, int from, float near)
    {
        var a = from < 0 ? RootOf(plant) : t.Poles[from].At; var most = from < 0 ? Stretch + 5 : Stretch; var least = from < 0 ? 5 : 9; Vector2? best = null; var bs = near - 3;
        void Try(float x, float y, float extra) { Vector2 q = new(x, y); var l = Vector2.Distance(q, a); if (l > most || l < least) return; var s = Vector2.Distance(q, to) + extra; if (s >= bs || !PoleRoom(t, x, y)) return; s += Across(a, q); if (s < bs) { bs = s; best = q; } }
        foreach (var s in t.Streets) for (var side = -1; side <= 1; side += 2) for (var tight = 0; tight < 2; tight++) { var off = side * (s.Width / 2f + (tight == 0 ? 2.3f : 1.1f)) + 0.5f; if (MathF.Abs(s.AlongX ? a.Y - s.Y0 - off : a.X - s.X0 - off) > most) continue; var mid = s.AlongX ? a.X - s.X0 : a.Y - s.Y0; for (var k = MathF.Max(-2, mid - most); k < MathF.Min(s.Len + 2, mid + most); k += 3) Try(s.AlongX ? s.X0 + k : s.X0 + off, s.AlongX ? s.Y0 + off : s.Y0 + k, tight * 1.5f); }
        for (var i = 0; i < 28; i++) for (var r = most - 2; r > least; r -= 6) Try(a.X + MathF.Cos(i * 0.2244f) * r, a.Y + MathF.Sin(i * 0.2244f) * r, 3); return best is { } w ? (w, from) : null;
    }
    float Gap(Building b, Vector2 q) { var l = b.ToLocal(q.X, q.Y); return new Vector2(MathF.Max(0, MathF.Max(-l.X, l.X - b.W)), MathF.Max(0, MathF.Max(-l.Y, l.Y - b.D))).Length(); }
    int PoleFor(Building b, Town t, Building plant) { var best = -1; var bd = Reach_; for (var i = 0; i < t.Poles.Count; i++) if (!t.Poles[i].Down) { var d = Gap(b, t.Poles[i].At); if (d < bd) { bd = d; best = i; } } return best < 0 && Gap(b, RootOf(plant)) < 18 ? -2 : best; }

    /// <summary>What the linemen have to do next: a line that is down comes first, then the street lamps, then whoever has asked.</summary>
    (Step k, Vector2 at, int a, int b)? LineJob(Town t, Building plant)
    {
        for (var i = 0; i < t.Poles.Count; i++) if (t.Poles[i].Down) return (Step.Raise, t.Poles[i].At, i, -2);
        // whoever wants light and lives beside the line gets it as the line goes by
        Building who = null; var most = 0f; foreach (var b in Buildings) { var w = Wants(b, t); if (w <= most) continue; if (PoleFor(b, t, plant) == -1) continue; most = w; who = b; } if (who != null && (t.BulbsShort == 0 || plant.Stock[(int)G.Bulb] >= BulbsOf(who))) return (Step.Hook, who.Front, who.Id, PoleFor(who, t, plant));
        // the main street first, lamp by lamp
        for (var i = 0; i < Math.Min(t.LampX.Count, 40); i++) { var q = new Vector2(t.LampX[i], t.LampY[i]); if (!Gas(t, i) || NearPole(t, q, Reach_) >= 0) continue; if (_noWay.TryGetValue(-1 - t.Id * 100 - i, out var no) && no > Time) continue; if (NextPole(t, q, plant) is { } n) return (Step.Raise, n.at, -1, n.from); _noWay[-1 - t.Id * 100 - i] = Time + 1440 * 5; }
        who = null; most = 0; foreach (var b in Buildings) { var w = Wants(b, t); if (w > most && PoleFor(b, t, plant) == -1) { most = w; who = b; } } if (who == null) return null;
        if (NextPole(t, who.Center, plant) is { } p) return (Step.Raise, p.at, -1, p.from); _noWay[who.Id] = Time + 1440 * 4; return null;
    }
    List<PlanStep> LineDuty(Person p, Building b)
    {
        var t = T(b.Town); if (t == null || Sky.Wind > 15 || Sky.Rain > 0.5f && !t.Poles.Exists(q => q.Down) || /* a line that is down cannot wait for the weather */ b != Plant(t) || b.Stock[(int)G.Wire] < 2) return null; foreach (var q in People) if (q != p && q.Alive && q.Town == t.Id && q.Plan.Exists(s => s.K is Step.Raise or Step.Hook)) return null;
        if (LineJob(t, b) is not { } j) return null; if (j.k == Step.Raise && b.Stock[(int)G.Log] < 1) return null; if (j.k == Step.Hook && b.Stock[(int)G.Bulb] < BulbsOf(B(j.a))) { t.BulbsShort = BulbsOf(B(j.a)); return null; } t.BulbsShort = 0;
        p.Doing = j.k == Step.Hook ? $"bringing electric light to {NameOf(B(j.a))}" : j.a >= 0 ? "setting a pole up again" : "putting up a pole for the wires"; return [new PlanStep(j.k) { X = j.at.X, Y = j.at.Y, A = j.a, B = j.b }];
    }
    /// <summary>A hole is dug, the pole goes up with a rope on it, and then the wire is drawn tight.</summary>
    int RaiseStep(Person p, PlanStep s)
    {
        var t = T(p.Town); var b = B(p.Job); var at = new Vector2(s.X, s.Y); if (t == null || b?.Kind != BKind.Power) return -1; if (Vector2.Distance(p.Pos, at) > 2.4f) { var r = Reach(p, s, at, 2.2f); return r < 0 ? -1 : 0; } p.Dir = MathF.Atan2(at.Y - p.Y, at.X - p.X);
        if (s.C == 0) { p.Pose = Pose.Dig; if (s.T < 22) return 0; if (b.Stock[(int)G.Log] < 1 || b.Stock[(int)G.Wire] < 2) return -1; Use(b.Stock, G.Log, 1); Use(b.Stock, G.Wire, 2); if (s.A < 0) { if (!PoleRoom(t, s.X, s.Y)) return 1; t.Poles.Add(new Pole { X = s.X, Y = s.Y, From = s.B, Tilt = 0.95f, Dir = p.Dir }); s.A = t.Poles.Count - 1; } else { t.Poles[s.A].Down = false; t.Poles[s.A].Tilt = 0.95f; } s.C = 1; Rewire(t); }
        var q = t.Poles[s.A]; if (q.Down) return -1; p.Pose = Pose.Hammer; q.Tilt = Math.Max(0, q.Tilt - Dt * 0.05f); if (q.Tilt > 0) return 0; if (s.T < 60) return 0; Block[Idx(q.X, q.Y)] |= (byte)Blk.Thing; Rewire(t); return 1;
    }
    int HookStep(Person p, PlanStep s)
    {
        var t = T(p.Town); var b = B(s.A); using var served = As(b?.Owner ?? -1); var plant = B(p.Job); if (t == null || b == null || plant?.Kind != BKind.Power || b.Ruined || b.Hook != -1) return 1; var at = new Vector2(s.X, s.Y); if (Vector2.Distance(p.Pos, at) > 1.8f) { var r = Reach(p, s, at, 1.6f); return r < 0 ? -1 : 0; } p.Dir = b.DirOf(0, 1); p.Pose = Pose.Hammer; if (s.T < 40) return 0;
        var n = BulbsOf(b); if (plant.Stock[(int)G.Bulb] < n || plant.Stock[(int)G.Wire] < 2) return 1; var hook = s.B >= 0 && (s.B >= t.Poles.Count || t.Poles[s.B].Down) ? PoleFor(b, t, plant) : s.B; if (hook == -1) return 1; var c = HookCost(b); if (!Bill(b, t, c)) { b.CutOff = Day + 4; b.Asked = false; return 1; } Earn(plant, c); Use(plant.Stock, G.Bulb, n); Use(plant.Stock, G.Wire, 2); b.Hook = hook; b.Asked = false; b.Owing = 0; Emit(Fxk.Bolt, b.Front.X, b.Front.Y, 3);
        if (b.Owner == You) Toast($"{Upper(NameOf(b))} has electric light."); else if (!Buildings.Exists(q => q != b && q.Town == t.Id && q.Hook != -1 && q.Biz == null) && b.Biz == null) Happen(Ev.Lamps, $"{Upper(NameOf(b))} is the first home in {t.Name} with electric light. The neighbours have been in to see it.", 0.4f, b.Center.X, b.Center.Y, b.Owner, -1, b.Id, t.Id); return 1;
    }
    /// <summary>The power house keeps poles, wire and bulbs for the work that is waiting.</summary>
    void PowerWants(Building b, Town t, Action<G, float> min)
    {
        min(G.Coal, 40 + LoadOf(t) * 0.5f); var asks = 0; var bulbs = 0; foreach (var q in Buildings) if (Wants(q, t) >= 0) { asks++; bulbs = Math.Max(bulbs, BulbsOf(q)); } var dead = t.Poles.Count(p => p.Down); var gas = 0; for (var i = 0; i < t.LampX.Count; i++) if (Gas(t, i)) gas++; if (asks == 0 && dead == 0 && gas == 0) return; min(G.Log, 9); min(G.Wire, 18); if (asks > 0) min(G.Bulb, Math.Max(24, bulbs + 6));
    }

    // ------------------------------------------------------------------ street lamps

    /// <summary>The lamp the town would see to next: where it stands, which one it is (or -1 for a new one), and whether it is to be an electric one.</summary>
    public (Vector2 at, int i, bool electric)? LampJob(Town t)
    {
        Lined(t); var plant = Plant(t); var live = plant != null && t.Poles.Count > 0; for (var i = 0; i < t.LampX.Count; i++) { var q = new Vector2(t.LampX[i], t.LampY[i]); var wire = live && NearPole(t, q, Reach_) >= 0; if (Shattered(t, i)) return (q, i, wire || !Gas(t, i)); if (wire && Gas(t, i)) return (q, i, true); }
        if (LampTarget(t) <= t.LampX.Count) return null; var n = NextLamp(t); return (n, -1, live && NearPole(t, n, Reach_) >= 0);
    }
    void SetLamp(Town t, Building hall, Vector2 at, int i, bool electric)
    {
        Lined(t); if (i < 0) { AddLamp(t, at); t.LampS[^1] = electric ? (byte)0 : LampGas; } else { if (Gas(t, i) && !Shattered(t, i)) Make(hall.Stock, G.GasLamp, 1); /* the old one still has years in it */ t.LampS[i] = electric ? (byte)0 : LampGas; } Rewire(t);
        if (electric && !t.Changed) { t.Changed = true; Happen(Ev.Lamps, $"The first electric street lamp in {t.Name} has gone up. Folk stand under it like it was the moon.", 0.7f, at.X, at.Y, town: t.Id); }
    }
    /// <summary>Somebody with a ladder and a match, lamp after lamp, before it is quite dark.</summary>
    PlanStep Lamplight(Person p, Building hall, Town t)
    {
        if (Hour is < 16.6f or > 22.5f || Plant(t) != null && !t.LampS.Exists(s => (s & LampGas) != 0)) return null; Lined(t); if (NextUnlit(t, p.Pos) < 0 || hall.Stock[(int)G.Kerosene] <= 0 && t.LampOil <= 0) return null; foreach (var q in People) if (q != p && q.Alive && q.Town == t.Id && q.Plan.Exists(s => s.K == Step.Lighter)) return null; p.Doing = "lighting the street lamps"; return new PlanStep(Step.Lighter);
    }
    static int NextUnlit(Town t, Vector2 q) { var best = -1; var bd = 1e9f; for (var i = 0; i < t.LampS.Count; i++) { if ((t.LampS[i] & (LampGas | LampLit | LampOut)) != LampGas) continue; var d = Vector2.DistanceSquared(new(t.LampX[i], t.LampY[i]), q); if (d < bd) { bd = d; best = i; } } return best; }
    int LighterStep(Person p, PlanStep s)
    {
        var t = T(p.Town); var hall = B(p.Job); if (t == null || hall?.Kind != BKind.TownHall || Hour is > 0.5f and < 16) return 1; if (s.A < 0 || s.A >= t.LampS.Count || (t.LampS[s.A] & (LampLit | LampOut)) != 0) { s.A = NextUnlit(t, p.Pos); s.T = 0; s.C = 0; if (s.A < 0) return 1; } var at = new Vector2(t.LampX[s.A], t.LampY[s.A]);
        if (s.C == 0) { if (Vector2.Distance(p.Pos, at) > 1.7f) { if (s.T > 90) { s.A = -1; return 1; } var r = Travel(p, -1, 0, at, false); if (r < 0) return 1; if (r == 0 || Vector2.Distance(p.Pos, at) > 2.4f) return 0; } s.C = 1; s.T = 0; Gesture(p, Gest.Lamp, 1.6f); }
        p.Dir = MathF.Atan2(at.Y - p.Y, at.X - p.X); p.Pose = Pose.Stand; if (s.T < 1.8f) return 0; if (t.LampOil <= 0) { if (!Use(hall.Stock, G.Kerosene, 1)) return 1; t.LampOil = 5; } t.LampOil--; t.LampS[s.A] |= LampLit; s.A = -1; s.C = 0; s.T = 0; return NextUnlit(t, p.Pos) < 0 ? 1 : 0;
    }

    // ------------------------------------------------------------------ the player

    void PowerOptions(Person p, Building b, Action<Act, string, int, float, float> add)
    {
        if (b.Kind != BKind.Power || T(b.Town) is not { } t) return; var i = PieceOf(b, Furn.Board); if (i >= 0 && Spins(b)) { var it = PlanOf(b).Items[i]; if (Vector2.Distance(new(it.U, it.V), b.ToLocal(p.X, p.Y)) < 2.3f) add(Act.Switch, t.Pulled ? "Throw the main switch back" : t.PowerOn ? "Throw the main switch: the town goes dark" : "Throw the main switch, so that nothing comes on tonight", b.Id, p.X, p.Y); }
        if (b.Biz is not { Closed: false } || !b.Biz.Slots.Exists(s => P(s.Worker) is { Alive: true } q && q.In == b.Id)) return; var n = 0; foreach (var q in Buildings) if (q.Owner == You && q.Town == t.Id && q.Done && !q.Ruined && q.Hook == -1 && !q.Asked && q.Kind is not (BKind.Shack or BKind.Hovel or BKind.Barn or BKind.Hideout) && n++ < 3) add(Act.Current, $"Have electric light put in at {NameOf(q)} ({Goods.Money(HookCost(q))})", q.Id, p.X, p.Y);
    }
    string AskForLight(Building b) { if (b == null || b.Owner != You) return null; var c = HookCost(b); if (Player.Money < c && (b.Biz?.Till ?? 0) < c) return $"They want {Goods.Money(c)} for the bulbs and the wiring."; b.Asked = true; b.CutOff = 0; _noWay.Remove(b.Id); return "They will send a man. If the wires do not reach you yet, the poles come first."; }
    string ThrowSwitch(Person p, Building b)
    {
        if (b == null || T(b.Town) is not { } t) return null; Gesture(p, Gest.Lamp, 0.8f); var i = PieceOf(b, Furn.Board); if (i < 0 || !Spins(b)) return null; var c = PlanOf(b).Items[i]; var at = b.ToWorld(c.U, c.V - 0.3f); Emit(Fxk.Bolt, at.X, at.Y, b.Z + 1.6f); if (t.Pulled) { t.Pulled = false; return "The brushes spark and the big wheel begins to hum."; } var was = t.PowerOn; t.Pulled = true; t.PulledAt = (int)Hour; PowerOff(t); if (p.Job != b.Id) Broke(b, "threw the main switch at", 300);
        return was ? "The hum dies away, and outside every lamp goes out. It will hold until the engineer finds out." : "Nothing will come on tonight, until the engineer finds out.";
    }

    // ------------------------------------------------------------------ worlds that had a power house before there were poles

    /// <summary>The lines are put up at once along the streets, and the better half of the town is on them.</summary>
    void Electrify()
    {
        foreach (var t in Towns)
        {
            Lined(t); var plant = Plant(t); if (plant == null || t.Poles.Count > 0) continue; t.Wired = t.Changed = true; for (var i = 0; i < t.LampX.Count; i++) { Vector2 q = new(t.LampX[i], t.LampY[i]); Lead_(q); if (NearPole(t, q, Reach_ + 4) < 0) t.LampS[i] = LampGas; /* where the wires cannot get to, gas has to do */ }
            foreach (var b in Buildings.Where(b => b.Town == t.Id && !Ours(b.Owner) && Wants(b, t) >= 0).OrderByDescending(b => Wants(b, t)).Take(22).ToList()) { if (PoleFor(b, t, plant) == -1) Lead_(b.Center); var h = PoleFor(b, t, plant); if (h != -1) b.Hook = h; }
            void Lead_(Vector2 to) { for (var k = 0; k < 16 && NearPole(t, to, Reach_ - 3) < 0; k++) { if (NextPole(t, to, plant) is not { } n) return; t.Poles.Add(new Pole { X = n.at.X, Y = n.at.Y, From = n.from }); Block[Idx(n.at.X, n.at.Y)] |= (byte)Blk.Thing; } } Rewire(t);
        }
    }
}
