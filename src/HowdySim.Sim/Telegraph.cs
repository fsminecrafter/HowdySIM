using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>A place where the telegraph wire beside the railroad hangs down.</summary>
public sealed class Cut
{
    public int Id, By = -1; public float X, Y; public double At, Until = -1; /* being mended by the crew of a train */ public bool Known; public string How = "";
    [JsonIgnore] public float S = -1, Len = -1; // where along the line that is, and how long the line was when that was worked out
}

/// <summary>
/// The telegraph runs from pole to pole beside the rails, so every town with a depot is on the wire. Between two of them a
/// message goes at once, as long as the wire is whole. Everybody else, and everybody beyond a cut, waits for the mail.
/// </summary>
public sealed partial class World
{
    public List<Cut> Cuts = new(); public int NextCut; public const float PoleGap = 38, PoleFrom = 12, PoleOff = 5.2f;

    public Vector2 PolePos(int k) { var (p, d) = RailAt(PoleFrom + k * PoleGap); return p + new Vector2(MathF.Sin(d), -MathF.Cos(d)) * PoleOff; }
    public int Poles => RailX.Count < 2 ? 0 : (int)((RailLen - PoleFrom) / PoleGap) + 1;
    /// <summary>A pole stands there, and is not left out for a house or a river.</summary>
    public bool Stands(int k) { if (k < 0 || k >= Poles) return false; var q = PolePos(k); return q.X >= 3 && q.Y >= 3 && q.X <= S - 3 && q.Y <= S - 3 && BuildingAt(q.X, q.Y, 2) == null && WaterD[Idx(q.X, q.Y)] == 0; }

    /// <summary>How far along the railroad the nearest rails to a place are, and how far away they lie. Below zero where there are none near.</summary>
    public (float s, float d) Along(Vector2 at, float most = 90)
    {
        if (RailX.Count < 2) return (-1, 1e9f); var bs = -1f; var bd = most; var r = (int)(most / 64) + 1; int cx = (int)at.X >> 6, cy = (int)at.Y >> 6; var any = false;
        for (var y = cy - r; y <= cy + r; y++) for (var x = cx - r; x <= cx + r; x++) foreach (var i in RailsIn(x, y)) { any = true; var (a, b) = RailSpan(i); for (var s = a; s < b; s += 8) Try(s); }
        if (!any && most > 500) for (var s = 0f; s < RailLen; s += 24) Try(s);
        if (bs >= 0) for (var step = 4f; step > 0.2f; step /= 2) { Try(bs - step); Try(bs + step); }
        return (bs, bs < 0 ? 1e9f : bd); void Try(float s) { if (s < 0 || s > RailLen) return; var d = Vector2.Distance(RailAt(s).p, at); if (d < bd) { bd = d; bs = s; } }
    }
    /// <summary>Where a cut lies along the line. A branch that is spliced in moves everything after it.</summary>
    float SOf(Cut c) { if (c.Len != RailLen) { c.S = Along(new(c.X, c.Y), 40).s; if (c.S < 0) c.S = Along(new(c.X, c.Y), 6000).s; c.Len = RailLen; } return c.S; }
    /// <summary>The span a cut has taken down: from this pole to the next.</summary>
    public int SpanOf(Cut c) => (int)MathF.Floor((SOf(c) - PoleFrom) / PoleGap);
    public Cut CutAt(int span) { foreach (var c in Cuts) if (SpanOf(c) == span) return c; return null; }

    /// <summary>Which stop on the line is this town's, -1 for none that works.</summary>
    int WireStop(Town t) { if (t == null) return -1; for (var i = 0; i < StopB.Count && i < StopS.Count; i++) if (B(StopB[i]) is { Done: true, Ruined: false, Biz: not null } b && b.Town == t.Id) return i; return -1; }
    public bool OnWire(Town t) => WireStop(t) >= 0;
    /// <summary>Whether a message goes from one town to the other at once.</summary>
    public bool Linked(Town a, Town b)
    {
        if (a == null || b == null) return false; if (a == b) return true; int i = WireStop(a), j = WireStop(b); if (i < 0 || j < 0) return false; if (Cuts.Count == 0) return true;
        float s = Math.Min(StopS[i], StopS[j]), e = Math.Max(StopS[i], StopS[j]); foreach (var c in Cuts) if (SOf(c) is var at && at > s && at < e) return false; return true;
    }

    /// <summary>The wire comes down between the two poles nearest to a place.</summary>
    public Cut Sever(Vector2 at, int by, string how)
    {
        var (s, d) = Along(at, 60); if (s < 0) return null; var k = Math.Clamp((int)MathF.Floor((s - PoleFrom) / PoleGap), 0, Math.Max(0, Poles - 2)); if (Poles < 2 || CutAt(k) != null) return null; var mid = RailAt(PoleFrom + (k + 0.5f) * PoleGap).p;
        var c = new Cut { Id = NextCut++, X = mid.X, Y = mid.Y, At = Time, By = by, How = how }; Cuts.Add(c); foreach (var q in new[] { PolePos(k), PolePos(k + 1) }) Emit(Fxk.Bolt, q.X, q.Y, 5); return c;
    }
    void Mend(Cut c)
    {
        if (!Cuts.Remove(c)) return; var (a, b) = Ends(c); if (c.Known) Happen(Ev.Wire, $"The telegraph between {a?.Name ?? "the end of the line"} and {b?.Name ?? "the end of the line"} is whole again.", 0.2f, c.X, c.Y, town: (a ?? b)?.Id ?? -1); foreach (var w in Warrants) if (w.Wire > Time) w.Wire = Time; // whatever has been waiting goes at once
    }
    /// <summary>The towns on either side of a cut.</summary>
    (Town, Town) Ends(Cut c) { Town a = null, b = null; float sa = -1, sb = float.MaxValue; var s = SOf(c); for (var i = 0; i < StopB.Count && i < StopS.Count; i++) { if (StopS[i] <= s && StopS[i] > sa) { sa = StopS[i]; a = T(B(StopB[i])?.Town ?? -1); } if (StopS[i] > s && StopS[i] < sb) { sb = StopS[i]; b = T(B(StopB[i])?.Town ?? -1); } } return (a, b); }

    /// <summary>A storm, a whirlwind or a stick of dynamite takes the wire down as surely as a pair of pliers.</summary>
    void WireHit(float x, float y, float far, string how) { if (RailX.Count < 2 || Along(new(x, y), far + PoleOff + 2) is not { s: >= 0 } q) return; var k = (int)MathF.Round((q.s - PoleFrom) / PoleGap); if (Vector2.Distance(PolePos(k), new(x, y)) < far || how == "whirlwind") Sever(new(x, y), -1, how); }

    const float LineWalk = 2400; // as far as somebody is sent out from a depot. Beyond that the next train sees to it
    /// <summary>The operators notice when nothing comes through any more, and somebody is sent along the wire with a new coil.</summary>
    void HourWire(int hour)
    {
        if (Sky.Wind > 19 && Poles > 4 && R.Chance(0.03f)) { var k = R.I(Poles - 1); if (Stands(k)) Sever(PolePos(k), -1, "wind"); }
        foreach (var c in Cuts.ToList())
        {
            if (SOf(c) < 0) { Cuts.Remove(c); continue; }
            if (!c.Known)
            {
                if (Time - c.At < 100 || hour is < 6 or > 21) continue; var (a, b) = Ends(c); if (!StopB.Exists(id => B(id) is { } st && Staffed(st))) continue; c.Known = true; var where = a != null && b != null ? $"between {a.Name} and {b.Name}" : $"beyond {(a ?? b)?.Name}";
                Happen(Ev.Wire, c.By >= 0 ? $"The telegraph {where} is dead. Somebody has cut the wire." : $"The telegraph {where} is dead. The {c.How switch { "wind" or "whirlwind" => "storm", _ => "blast" }} brought the wire down.", 0.4f, c.X, c.Y, town: (a ?? b)?.Id ?? -1); if (c.By >= 0) foreach (var t in new[] { a, b }) if (t != null) t.Fear = Math.Min(1, t.Fear + 0.02f); continue;
            }
            if (c.Until > 0 || hour is < 6 or > 16 || Sky.Storm > 0.6f || People.Exists(p => p.Alive && p.Plan.Exists(s => s.K == Step.Splice && s.A == c.Id))) continue;
            Building from = null; var near = LineWalk; for (var i = 0; i < StopB.Count && i < StopS.Count; i++) if (B(StopB[i]) is { Done: true, Ruined: false, Biz: { Closed: false } } st && MathF.Abs(StopS[i] - SOf(c)) is var d && d < near && Free(st, G.Wire) > 0) { near = d; from = st; } if (from == null) continue;
            Person man = null; foreach (var s in from.Biz.Slots) if (P(s.Worker) is { Alive: true, IsPlayer: false } p && Fit(p)) { man = p; if (p.In != from.Id || p.Rest > 0.6f) break; } if (man == null) continue;
            AbortHauls(man); Move(from.Stock, man.Inv, G.Wire, 1); var at = PolePos(SpanOf(c)); Do(man, "following the dead wire", [.. Packed(man, near), new PlanStep(Step.Splice) { A = c.Id, X = at.X, Y = at.Y }, In(from.Id, Spot.Clerk)]);
        }
        bool Fit(Person p) => p.JailUntil < Time && p.Captor < 0 && p.FoeUntil < Time && p.Health > 45 && p.Bleed <= 0 && p.Food > 0.3f && p.Rest > 0.35f && p.Pose != Pose.Sleep && p.Driving < 0;
    }
    /// <summary>Up the pole with a coil over the shoulder, and the two ends are twisted together again.</summary>
    int SpliceStep(Person p, PlanStep s)
    {
        if (Cuts.Find(c => c.Id == s.A) is not { } cut || cut.Until > 0) return 1; var at = new Vector2(s.X, s.Y); if (p.In >= 0 || Vector2.Distance(p.Pos, at) > 1.9f) { var r = Reach(p, s, at, 1.7f); return r < 0 ? -1 : 0; }
        if (p.Riding >= 0) { Dismount(p); return 0; } p.Dir = MathF.Atan2(at.Y - p.Y, at.X - p.X); p.Pose = Pose.Hammer; if (s.T < 40) return 0; if (!Use(p.Inv, G.Wire, 1)) return -1; Mend(cut); return 1;
    }
    /// <summary>A cut ahead that is too far from any depot to walk to: the train stops beside it, and its crew mends the wire.</summary>
    Cut WireAhead(Train t, float left, out float off)
    {
        off = 0; if (Cuts.Count == 0 || t.Spur >= 0) return null; Cut best = null; foreach (var c in Cuts)
        {
            if (!c.Known || c.Until > 0) continue; var s = SOf(c); var d = (s - t.S) * t.Dir; if (d < 0.2f || d > left) continue; var near = float.MaxValue; foreach (var h in StopS) near = MathF.Min(near, MathF.Abs(h - s)); if (near < LineWalk && Time - c.At < 2880) continue;
            if (WireStore(c) == null) continue; left = d; off = s; best = c;
        }
        return best;
    }
    Building WireStore(Cut c) { Building b = null; var near = float.MaxValue; for (var i = 0; i < StopB.Count && i < StopS.Count; i++) if (B(StopB[i]) is { Biz: not null } st && Free(st, G.Wire) > 0 && MathF.Abs(StopS[i] - SOf(c)) is var d && d < near) { near = d; b = st; } return b; }
    void TrainMends(Train t, Cut c) { t.Speed = 0; t.Hold = Time + 34; c.Until = Time + 30; if (WireStore(c) is { } st) Use(st.Stock, G.Wire, 1); Emit(Fxk.Whistle, c.X, c.Y); }
    void TickWire() { if (Cuts.Count > 0 && Due(10, 3)) for (var i = Cuts.Count - 1; i >= 0; i--) if (Cuts[i].Until > 0 && Time >= Cuts[i].Until) Mend(Cuts[i]); }

    // ------------------------------------------------------------------ what the player can do at a pole

    /// <summary>The pole within reach, -1 for none.</summary>
    public int PoleBy(Vector2 at) { if (RailX.Count < 2) return -1; var (s, d) = Along(at, PoleOff + 2.6f); if (s < 0) return -1; var k = (int)MathF.Round((s - PoleFrom) / PoleGap); return Stands(k) && Vector2.Distance(PolePos(k), at) < 2.1f ? k : -1; }
    void WireOptions(Person p, Action<Act, string, int, float, float> add)
    {
        if (p.In >= 0 || p.Riding >= 0 || p.Driving >= 0 || PoleBy(p.Pos) is not (>= 0 and var k)) return; var q = PolePos(k); if ((CutAt(k) ?? CutAt(k - 1)) is { Until: <= 0 } c) { if (p.Inv[(int)G.Wire] > 0) add(Act.Splice, "Join the broken telegraph wire", c.Id, q.X, q.Y); return; }
        if (p.Inv[(int)G.Knife] > 0 || p.Inv[(int)G.Tools] > 0 || p.Weapon == G.Knife) add(Act.Snip, "Climb up and cut the telegraph wire", k, q.X, q.Y);
    }
    void WireLabour(Person p)
    {
        var cutting = Busy == Act.Snip; p.Pose = Pose.Hammer; if (BusyT < BusyNeed) return; var id = BusyId; Busy = null;
        if (cutting)
        {
            if (Sever(PolePos(id), p.Id, "hand") is not { } c) { Toast("It is down already."); return; } var (a, b) = Ends(c); Toast(a != null && b != null ? $"The wire drops. {a.Name} and {b.Name} cannot reach each other now, until somebody mends it." : "The wire drops into the grass."); Crime(p, Ev.Wire, $"{p.Name} cut the telegraph wire{(a != null && b != null ? $" between {a.Name} and {b.Name}" : "")}.", 1200, p.X, p.Y); return;
        }
        if (Cuts.Find(x => x.Id == id) is not { } cut) return; if (!Use(p.Inv, G.Wire, 1)) { Toast("You have no wire."); return; } var known = cut.Known; var mine = cut.By == p.Id; Mend(cut); Toast("You twist the ends together. The wire is whole again.");
        if (known && !mine && WireStore(cut) is { } st && st.Biz.Till > 250) { st.Biz.Till -= 200; p.Money += 200; Toast($"The railroad pays you {Goods.Money(200)} for it at {T(st.Town)?.Name}."); }
    }
}
