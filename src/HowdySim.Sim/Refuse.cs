using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>
/// What becomes of a fallen house. Whoever works on the site sweeps the wreckage together at the roadside, a wagon carts it
/// out of town to the tip, and there the boards are burned and the bricks stay lying.
/// Loads are measured like the heaps are: one for every broken piece of wall, floor or roof.
/// </summary>
public sealed partial class World
{
    /// <summary>How much goes on a wagon, and how much one person carries.</summary>
    public const float WagonLoad = 900, ArmLoad = 45;
    public static float Stony(Building b) => b.Spec.Walls is Walls.Brick or Walls.Stone or Walls.Adobe ? 0.6f : 0.08f;

    /// <summary>Wreckage goes from where it fell to the pile by the road.</summary>
    void SweepUp(Building b, float n) { if (b.Harm is { } h) { n = Math.Min(n, h.Heap); h.Heap -= n; if (h.Heap < 0.01f) h.Heap = 0; } if (n > 0) b.Junk += n; }

    /// <summary>Where a town takes its rubbish: open ground outside, away from the graveyard and from every house.</summary>
    public Vector2? TipOf(Town t)
    {
        if (t.TipX != 0) return new(t.TipX, t.TipY); if (t.TipTried == Day && Day > 0) return null; t.TipTried = Day; var best = float.MaxValue; Vector2 at = default; var c = new Vector2(t.CX, t.CY); var r = new Rng(t.Id * 7919 + 31);
        for (var i = 0; i < 160; i++)
        {
            var a = r.F(0, MathF.Tau); var d = r.F(t.Zone * 0.9f, t.Zone + 95); var q = c + new Vector2(MathF.Cos(a), MathF.Sin(a)) * d; if (!TipFits(q, 5)) continue;
            var s = d + (Vector2.Distance(q, new(t.CemX, t.CemY)) < 45 ? 500 : 0); foreach (var b in Buildings) if (Vector2.DistanceSquared(b.Center, q) < 42 * 42) s += 60; foreach (var f in Fields) if (Vector2.Distance(f.PlotPos(f.N / 2), q) < 30) s += 300; var road = 60f; for (var k = 6; k < 40; k += 4) for (var m = 0; m < 8; m++) { var o = q + new Vector2(MathF.Cos(m * 0.785f), MathF.Sin(m * 0.785f)) * k; if (InMap((int)o.X, (int)o.Y) && IsRoad((Pave)Paving[Idx(o.X, o.Y)])) road = Math.Min(road, k); } s += road * 2; if (s < best) { best = s; at = q; }
        }
        if (best == float.MaxValue) return null; t.TipX = at.X; t.TipY = at.Y; for (var y = -5; y <= 5; y++) for (var x = -5; x <= 5; x++) if (x * x + y * y < 26 + 9 * Mx.Hash01(x, y, t.Id)) { int gx = (int)at.X + x, gy = (int)at.Y + y; if (!InMap(gx, gy)) continue; Ground[gy * Row + gx] = (byte)Soil.Gravel; Wear[gy * Row + gx] = 200; Touch(gx, gy); } return at;
    }
    static bool IsRoad(Pave s) => s != Pave.None;
    bool TipFits(Vector2 q, int r) { var z = 0f; for (var y = -r; y <= r; y++) for (var x = -r; x <= r; x++) { int gx = (int)q.X + x, gy = (int)q.Y + y; if (!InMap(gx - 4, gy - 4) || !InMap(gx + 4, gy + 4) || Block[gy * Row + gx] != 0 || Cost(gy * Row + gx, false) < 0 || IsRoad((Pave)Paving[gy * Row + gx])) return false; z = Math.Max(z, MathF.Abs(HeightAt(gx, gy) - HeightAt(q.X, q.Y))); } return z < 1.6f; }

    /// <summary>The site with most waiting at the roadside that nobody is on the way to.</summary>
    Building JunkSite(Vector2 from, int town, float least, float reach)
    {
        Building best = null; var bs = 0f; foreach (var b in Buildings) { if (b.Junk < least || town >= 0 && b.Town != town || Vector2.Distance(b.Center, from) > reach || b.Town < 0) continue; if (b.Junk > bs && !People.Exists(q => q.Alive && q.Plan.Exists(s => s.K == Step.Load && s.A == b.Id))) { bs = b.Junk; best = b; } } return best;
    }
    /// <summary>A teamster's turn at the wreckage. The town pays for the cartage.</summary>
    List<PlanStep> CartDuty(Person p, Building yard, Vehicle w)
    {
        if ((JunkSite(yard.Center, -1, 40, 700) ?? (Hour is > 7 and < 11 ? JunkSite(yard.Center, -1, 1, 700) : null)) is not { } b || /* small rubbish waits for the morning round */ T(b.Town) is not { } t || TipOf(t) is not { } tip) return null; p.Doing = $"carting rubble from {NameOf(b)}"; var side = Vector2.Normalize(b.Front - tip); var by = tip + side * 5.5f;
        var plan = new List<PlanStep> { new(Step.TakeWagon) { A = w.Id }, Go(YardOf(b)), new(Step.Load) { A = b.Id, B = w.Id } }; if (b.Junk < WagonLoad * 0.6f) foreach (var o in Buildings) if (o != b && o.Town == b.Town && o.Junk >= 1) { plan.Add(Go(YardOf(o))); plan.Add(new(Step.Load) { A = o.Id, B = w.Id }); break; }
        plan.Add(Go(by)); plan.Add(new(Step.Tip) { A = t.Id, B = w.Id }); plan.Add(Go(yard.Front + new Vector2((w.Id % 4 - 1.5f) * 3.5f * (yard.Facing % 2 == 0 ? 1 : 0), (w.Id % 4 - 1.5f) * 3.5f * (yard.Facing % 2 == 1 ? 1 : 0)))); plan.Add(new(Step.LeaveWagon)); return plan;
    }
    /// <summary>Town hands burn what will burn, and carry the wreckage off themselves where there is no freight yard.</summary>
    List<PlanStep> TipDuty(Person p, Town t)
    {
        if (t.TipWood > 250 && t.TipFire <= 0 && Sky.Rain < 0.15f && Sky.Storm < 0.4f && Hour is > 8 and < 17 && TipOf(t) is { } fire && !People.Exists(q => q.Alive && q.Plan.Exists(s => s.K == Step.Burn && s.A == t.Id))) { p.Doing = "burning rubbish at the tip"; return [Go(fire + new Vector2(4.6f, 1.2f)), new PlanStep(Step.Burn) { A = t.Id }, Wait(35, Pose.Stand, "watching the fire")]; }
        if (Find(t.Id, BKind.Livery) != null && Vehicles.Exists(v => !v.Gone && B(v.Biz)?.Town == t.Id)) return null; return ByHand(p, t, 1);
    }
    List<PlanStep> ByHand(Person p, Town t, float least) { if (JunkSite(p.Pos, t.Id, least, 400) is not { } b || TipOf(t) is not { } tip) return null; p.Doing = "carrying rubble to the tip"; return [Go(YardOf(b)), new PlanStep(Step.Load) { A = b.Id, B = -1 }, Go(tip + Vector2.Normalize(b.Front - tip) * 3.5f), new PlanStep(Step.Tip) { A = t.Id, B = -1 }]; }
    /// <summary>Neighbours lend a hand with what is lying about, for nothing. Their own house first.</summary>
    bool HelpClear(Person p, Town t, float h)
    {
        if (h is < 8 or > 19 || Sky.Rain > 0.3f || !p.Adult(Day) || p.Gang >= 0) return false; Building at = null; var bd = 95f; foreach (var b in Buildings) { if (b.Harm is not { Heap: > 8 } || b.Town != t.Id || _shaky.Contains(b.Id) || Ours(b.Owner) && b.Ruined == false) continue; var d = Vector2.Distance(b.Center, p.Pos) * (b.Id == p.Home || b.Id == p.Job || b.Owner == p.Id ? 0.3f : 1); if (d < bd) { bd = d; at = b; } }
        if (at == null || !R.Chance(at.Id == p.Home || at.Owner == p.Id ? 0.8f : 0.12f + 0.3f * p.Ambition)) return false; Do(p, at.Owner == p.Id ? "clearing up at home" : "helping to clear the rubble", Go(at.Front), new PlanStep(Step.Clear) { A = at.Id, Until = Time + R.F(35, 80) }); return true;
    }

    int ClearStep(Person p, PlanStep s)
    {
        var b = B(s.A); if (b?.Harm is not { Heap: > 0 } h || Time > s.Until) return 1; if (s.B < 0) s.B = R.I(1000); var q = SiteSpot(b, s.B); if (p.In >= 0 || Vector2.Distance(p.Pos, q) > 1.3f) { var r = Travel(p, -1, 0, q, false); return r < 0 ? 1 : 0; }
        p.Pose = s.C % 90 < 60 ? Pose.Crouch : Pose.Work; p.Dir = MathF.Atan2(b.Center.Y - p.Y, b.Center.X - p.X); var was = (int)h.Heap / 100; SweepUp(b, Dt * 4); if ((int)h.Heap / 100 != was) SweepRubble(); if (++s.C % 240 == 0) { s.B = R.I(1000); Emit(Fxk.Thud, p.X, p.Y, HeightAt(p.X, p.Y), 0.1f); } return 0;
    }
    static Vector2 SiteSpot(Building b, int n) { var k = n % 100 / 100f; return (n / 100 % 4) switch { 0 => b.ToWorld(b.W * k, -1.3f), 1 => b.ToWorld(b.W + 1.2f, b.D * k), 2 => b.ToWorld(b.W * k, b.D + 1.2f), _ => b.ToWorld(-1.2f, b.D * k) }; }
    int LoadStep(Person p, PlanStep s)
    {
        var b = B(s.A); if (b == null || b.Junk <= 0) return 1; p.Pose = s.C++ % 50 < 28 ? Pose.Crouch : Pose.Work; if (s.T < (s.B >= 0 ? 16 : 5)) return 0; var stone = Stony(b);
        if (s.B >= 0) { var v = Vehicles[s.B]; var n = Math.Min(b.Junk, WagonLoad - v.Junk); if (n <= 0) return 1; v.JunkStone = (v.JunkStone * v.Junk + stone * n) / (v.Junk + n); v.Junk += n; b.Junk -= n; if (T(b.Town) is { } t && B(v.Biz) is { Biz: not null } y) { var fee = Math.Min(t.Treasury, 40 + (long)(n * 0.08f)); t.Treasury -= fee; Earn(y, fee); } }
        else { var n = Math.Min(b.Junk, ArmLoad); p.Junk = n; p.JunkStone = stone; b.Junk -= n; } if (b.Junk < 0.05f) b.Junk = 0; Emit(Fxk.Thud, p.X, p.Y, HeightAt(p.X, p.Y), 0.25f); return 1;
    }
    int TipStep(Person p, PlanStep s)
    {
        var t = T(s.A); if (t == null) return 1; p.Pose = Pose.Work; if (s.T < (s.B >= 0 ? 9 : 2)) return 0; float n, stone; if (s.B >= 0) { var v = Vehicles[s.B]; (n, stone) = (v.Junk, v.JunkStone); v.Junk = v.JunkStone = 0; } else { (n, stone) = (p.Junk, p.JunkStone); p.Junk = p.JunkStone = 0; }
        t.TipWood += n * (1 - stone); t.TipStone = Math.Min(12000, t.TipStone + n * stone); if (n > 0) Emit(Fxk.Dust, t.TipX, t.TipY, HeightAt(t.TipX, t.TipY) + 0.4f, 0.6f); return 1;
    }
    int BurnStep(Person p, PlanStep s) { var t = T(s.A); if (t == null || t.TipWood < 40) return 1; p.Pose = Pose.Crouch; p.Dir = MathF.Atan2(t.TipY - p.Y, t.TipX - p.X); if (s.T < 4) return 0; if (t.TipFire <= 0) { t.TipFire = 0.05f; Emit(Fxk.Match, p.X, p.Y); } return 1; }
    /// <summary>The fire at the tip catches, burns the boards down and goes out. Rain puts it out before that.</summary>
    void TipBurns(Town t, float minutes)
    {
        if (t.TipFire <= 0) return; var want = Mx.Sat(t.TipWood / 420); t.TipFire = Mx.Lerp(t.TipFire, want * (1 - 0.8f * Sky.Rain), Math.Min(1, minutes * 0.12f)); t.TipWood = Math.Max(0, t.TipWood - minutes * (1 + 11 * t.TipFire)); if (t.TipWood <= 0.5f || Sky.Rain > 0.7f) { t.TipFire -= minutes * 0.05f; if (t.TipFire <= 0.02f) { t.TipFire = 0; if (t.TipWood < 25) t.TipWood = 0; } }
    }
    [JsonIgnore] public bool AnyTip => Towns.Exists(t => t.TipWood + t.TipStone > 0);
}
