using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>
/// The woods and what is made of them. A tree is felled and comes down, the trunk is cut up where it lies, the logs are
/// carried to the camp, squared into lumber in its yard, carted to a plank mill, and only there do they become boards.
/// Also keeps the roads clear: nobody cuts a road through a wood and leaves the trees standing in it.
/// </summary>
public sealed partial class World
{
    /// <summary>Set once the roads of this world have been cleared. Worlds from before that was done are cleared when they are read.</summary>
    public int Swept;
    [JsonIgnore] readonly List<(int tree, double at, int by)> _toppling = new();

    public static float Tall(Tree t) => (t.Kind switch { 2 => 7.4f, 1 => 6.4f, 3 => 3.2f, _ => 5.4f }) * t.Size * 1.15f;
    static int LogsIn(Tree t) { var n = Math.Max(1, (int)(t.Size * (t.Kind == 2 ? 7 : 5))); return t.Kind == 3 ? 0 : t.Burnt ? n / 2 : n; }

    /// <summary>Brings a tree down, as near the wanted direction as it can without landing on a house.</summary>
    public void Topple(Tree t, float dir, int by = -1)
    {
        if (t.Stump || t.Dead) return; var len = Tall(t); var best = dir; var bs = float.MaxValue;
        for (var k = 0; k < 9; k++)
        {
            var a = dir + (k % 2 == 0 ? 1 : -1) * ((k + 1) / 2) * 0.5f; var s = k * 0.7f; var d = new Vector2(MathF.Cos(a), MathF.Sin(a));
            for (var r = 1.2f; r < len; r += 0.8f) { var q = new Vector2(t.X, t.Y) + d * r; if (!InMap((int)q.X, (int)q.Y)) { s += 30; break; } var c = (Blk)Block[Idx(q.X, q.Y)]; if ((c & Blk.Wall) != 0) s += 25; if ((c & Blk.Fence) != 0) s += 4; if ((c & Blk.Thing) != 0) s += 1; if (Paving[Idx(q.X, q.Y)] != 0) s += 1.5f; }
            if (s < bs) { bs = s; best = a; }
        }
        t.Logs = (byte)LogsIn(t); t.Stump = true; t.InWay = false; t.Down = t.Logs > 0; t.Lie = best; t.Cut = 0; Unblock(t); Emit(Fxk.TreeFall, t.X, t.Y, t.Size, best, t.Id); if (t.Size > 0.35f) _toppling.Add((t.Id, Time + 1.5, by));
    }
    /// <summary>A trunk takes a moment to reach the ground, and whoever is still standing there is sorry.</summary>
    void LandTrees()
    {
        for (var i = _toppling.Count - 1; i >= 0; i--)
        {
            var (id, at, by) = _toppling[i]; if (Time < at) continue; _toppling.RemoveAt(i); var t = Trees[id]; var len = Tall(t); var a = new Vector2(t.X, t.Y); var d = new Vector2(MathF.Cos(t.Lie), MathF.Sin(t.Lie)); Emit(Fxk.Thud, t.X + d.X * len * 0.6f, t.Y + d.Y * len * 0.6f, HeightAt(t.X + d.X * len * 0.6f, t.Y + d.Y * len * 0.6f) + 0.1f, 1);
            bool Under(Vector2 p) { var q = p - a; var along = Vector2.Dot(q, d); return along > 0.8f && along < len && MathF.Abs(q.X * d.Y - q.Y * d.X) < 0.55f + (along > len * 0.4f ? 0.5f : 0); }
            foreach (var p in PeopleNear(a.X, a.Y, len + 1).ToList()) if (p.Alive && p.In < 0 && p.Driving < 0 && Under(p.Pos)) Hurt(p, 70 * t.Size * R.F(0.6f, 1.2f), by == p.Id ? -1 : by, "was crushed by a falling tree");
            foreach (var q in AnimalsNear(a.X, a.Y, len + 1).ToList()) if (!q.Dead && q.Rider < 0 && Under(q.Pos) && R.Chance(0.6f)) KillAnimal(q, by);
        }
    }

    /// <summary>Trees nobody could get within an axe's reach of.</summary>
    [System.Text.Json.Serialization.JsonIgnore] readonly HashSet<int> _awkward = new();
    int FellStep(Person p, PlanStep s)
    {
        var t = Trees[s.A]; if (t.Dead || t.Stump) return 1;
        if (Vector2.Distance(p.Pos, new(t.X, t.Y)) is var far && far > 2.6f)
        {
            var d = Vector2.Normalize(p.Pos - new Vector2(t.X, t.Y)) * 1.6f; var r = Travel(p, -1, 0, new(t.X + d.X, t.Y + d.Y), false); s.Way += Dt;
            if (r < 0 || s.Way > 420 || r > 0 && far > 4) { _awkward.Add(t.Id); if (t.Marked == p.Id) t.Marked = -1; return -1; } /* there is no getting at this one */ if (r == 0) return 0;
        }
        p.Pose = Pose.Chop; p.Dir = MathF.Atan2(t.Y - p.Y, t.X - p.X); s.C++; if (s.C % 11 == 0) Emit(Fxk.Chop, t.X, t.Y); if (s.C * Dt < 24 * Math.Max(0.4f, t.Size)) return 0;
        if (R.Chance(0.5f)) Say(p, "Timber!", 3); Topple(t, p.Dir, p.Id); return 1;
    }

    /// <summary>Walks up the fallen trunk, lopping the limbs and cutting it to length. The logs are there only when that is done.</summary>
    int BuckStep(Person p, PlanStep s)
    {
        var t = Trees[s.A]; if (t.Dead || !t.Down) return 1; if (_toppling.Exists(q => q.tree == t.Id)) { p.Pose = Pose.Stand; return 0; }
        var to = BuckAt(t, p.Pos); if (Vector2.Distance(p.Pos, to) > 0.9f) { var r = Travel(p, -1, 0, to, false); if (r < 0) return s.B++ > 2 ? 1 : 0; if (r == 0) return 0; }
        var on = Trunk(t, t.Cut); p.Pose = Pose.Chop; p.Dir = MathF.Atan2(on.Y - p.Y, on.X - p.X); s.C++; if (s.C % 11 == 5) Emit(Fxk.Chop, on.X, on.Y); t.Cut += Dt / (14 * Math.Max(0.4f, t.Size)); if (t.Cut < 1) return 0; CutUp(t, p.Inv); return 1;
    }
    static Vector2 Trunk(Tree t, float f) { var l = Tall(t) * 0.86f; return new(t.X + MathF.Cos(t.Lie) * (0.6f + (l - 0.6f) * f), t.Y + MathF.Sin(t.Lie) * (0.6f + (l - 0.6f) * f)); }
    static Vector2 BuckAt(Tree t, Vector2 from) { var q = Trunk(t, t.Cut); var n = new Vector2(-MathF.Sin(t.Lie), MathF.Cos(t.Lie)); if (Vector2.Dot(from - q, n) < 0) n = -n; return q + n * 1.05f; }
    public void CutUp(Tree t, int[] into) { if (!t.Down) return; Make(into, G.Log, t.Logs); t.Logs = 0; t.Down = false; t.Cut = 1; t.Marked = -1; }
    /// <summary>How far somebody stands from a trunk on the ground.</summary>
    public static float ToTrunk(Tree t, Vector2 p) { var a = new Vector2(t.X, t.Y); var d = new Vector2(MathF.Cos(t.Lie), MathF.Sin(t.Lie)); var l = Math.Clamp(Vector2.Dot(p - a, d), 0, Tall(t) * 0.86f); return Vector2.Distance(p, a + d * l); }
    public float BuckTime(Tree t) => 9 * Math.Max(0.4f, t.Size);

    bool Claimed(Tree t, Person p = null) => t.Marked >= 0 && t.Marked != p?.Id && P(t.Marked) is { Alive: true } m && m.Plan.Exists(x => x.K is Step.Fell or Step.Buck && x.A == t.Id);

    /// <summary>What an axeman does next: cut up what is already down, then whatever stands in a road, then the nearest good tree.</summary>
    List<PlanStep> FellDuty(Person p, Building b)
    {
        if (Free(b, G.Log) >= TargetOut(G.Log) || Sky.Storm > 0.5f) return null; if (b.Biz.Slots.FindIndex(q => q.Worker == p.Id) >= 3 && Free(b, G.Log) > 3 && Free(b, G.Lumber) < TargetOut(G.Lumber)) return null; Tree best = null; var bd = float.MaxValue;
        foreach (var r in new[] { 60f, 130f, 230f })
        {
            foreach (var t in TreesNear(b.Center.X, b.Center.Y, r)) { if (t.Stump && !t.Down || !t.Stump && t.Size < 0.6f && !t.Burnt && !t.InWay || Claimed(t, p) || _awkward.Contains(t.Id)) continue; var d = Vector2.Distance(new(t.X, t.Y), b.Center) + R.F(0, 14) - (t.Down ? 90 : t.InWay ? 60 : 0); if (d < bd) { bd = d; best = t; } } if (best != null) break;
        }
        if (best == null) { if (R.Chance(0.05f)) Happen(Ev.Shortage, $"The hills around {b.Biz.Name} are cut bare. The axemen have nothing left to fell.", 0.4f, b.Center.X, b.Center.Y, place: b.Id, town: b.Town); return null; }
        return Fetch(p, b, best, "felling timber");
    }
    List<PlanStep> Fetch(Person p, Building b, Tree t, string doing) { t.Marked = p.Id; p.Doing = t.Down ? "cutting up a trunk" : doing; var o = new List<PlanStep>(); if (!t.Down) o.Add(new PlanStep(Step.Fell) { A = t.Id }); o.Add(new PlanStep(Step.Buck) { A = t.Id }); if (YardSpot(b, 4) is { } y) o.Add(Go(y.at)); else o.Add(In(b.Id, Spot.Work)); o.Add(new PlanStep(Step.Unload) { A = b.Id }); return o; }

    /// <summary>A town hand with nothing better to do clears the trees that have come up where people drive.</summary>
    List<PlanStep> RoadDuty(Person p, Building b)
    {
        Tree best = null; var bd = 340f; foreach (var t in TreesNear(b.Center.X, b.Center.Y, 340)) { if (!t.InWay || t.Stump || Claimed(t, p)) continue; var d = Vector2.Distance(new(t.X, t.Y), b.Center); if (d < bd) { bd = d; best = t; } } return best == null ? null : Fetch(p, b, best, "clearing the road");
    }

    // ------------------------------------------------------------------ the yard of a lumber camp

    /// <summary>A place in the yard, where x counts outward from the cabin's side wall and v back from its front.</summary>
    public static Vector2 YardAt(Building b, float x, float v) => b.ToWorld(b.Yard > 0 ? b.W + x : -x, v);
    static readonly (float x, float v, float dx, float dv, Pose pose)[] YardPlaces = [(6.5f, 2.0f, -1, 0.25f, Pose.Work), (4.4f, 4.6f, 1, -0.1f, Pose.Work), (4.5f, 7.5f, 0, 1, Pose.Chop), (7.5f, 7.5f, 0, 1, Pose.Chop), (3.1f, 5.6f, -1, 0, Pose.Work)];
    (Vector2 at, float dir, Pose pose)? YardSpot(Building b, int i) { if (b.Yard == 0) return null; var s = YardPlaces[i % YardPlaces.Length]; var at = YardAt(b, s.x, s.v); if (Cost(Idx(at.X, at.Y), false) < 0) return null; var q = YardAt(b, s.x + s.dx, s.v + s.dv) - at; return (at, MathF.Atan2(q.Y, q.X), s.pose); }

    /// <summary>Levels and clears the ground beside a camp for the log deck, the saw shed and the trestles.</summary>
    void StampYard(Building b)
    {
        if (b.Kind != BKind.LumberCamp || b.Yard != 0) return;
        foreach (var side in new sbyte[] { 1, -1 })
        {
            b.Yard = side; var free = true; for (var x = 0.5f; x < 10 && free; x++) for (var v = -2.5f; v < 10 && free; v++) { var q = YardAt(b, x, v); if (!InMap((int)q.X, (int)q.Y)) { free = false; break; } var c = Idx(q.X, q.Y); if ((Block[c] & (byte)(Blk.Wall | Blk.Water | Blk.Fence)) != 0 || Paving[c] != 0 || WaterD[c] > 0) free = false; } if (!free) { b.Yard = 0; continue; }
            var mid = YardAt(b, 5, 4); foreach (var t in TreesNear(mid.X, mid.Y, 12).ToList()) { var q = b.ToLocal(t.X, t.Y); var x = side > 0 ? q.X - b.W : -q.X; if (x > -1 && x < 11.5f && q.Y > -4 && q.Y < 11.5f) { t.Dead = true; t.Down = false; Unblock(t); } }
            for (var x = -0.5f; x < 12; x++) for (var v = -4.5f; v < 12; v++) { var q = YardAt(b, x, v); int px = (int)q.X, py = (int)q.Y; if (!InMap(px, py)) continue; var c = py * Row + px; var off = MathF.Max(MathF.Max(x - 9.5f, 0), MathF.Max(-2.5f - v, v - 9.5f)); if (WaterD[c] == 0 && (Block[c] & (byte)Blk.Wall) == 0) H[c] = Mx.Lerp(b.Z, H[c], Mx.Smooth(0, 2.6f, off)); if (off <= 0 && x > 0) Wear[c] = Math.Max(Wear[c], (byte)(150 + 60 * Mx.Noise(px / 2.3f, py / 2.3f, 17))); Touch(px, py); }
            foreach (var (x, v) in new[] { (5.5f, 2.5f), (5.5f, 3.5f), (5.5f, 4.5f), (8.5f, 4.5f), (4.5f, 8.5f), (7.5f, 8.5f) }) { var q = YardAt(b, x, v); Block[Idx(q.X, q.Y)] |= (byte)Blk.Thing; } return;
        }
    }
    int YardWork(Person p, Building b, Vector2 at, float dir, Pose pose)
    {
        if (p.In != -1 || Vector2.DistanceSquared(p.Pos, at) > 0.35f) { var r = Travel(p, -1, 0, at, false); return r < 0 ? -1 : 0; }
        p.Dir = dir; p.Pose = pose; Produce(b, p, Dt); if (b.Biz.Progress <= 0) p.Pose = Pose.Stand; else if (pose == Pose.Chop && R.Chance(0.03f)) Emit(Fxk.Chop, at.X + MathF.Cos(dir), at.Y + MathF.Sin(dir)); return 0;
    }
    /// <summary>Is somebody minding this camp, if only out in its yard?</summary>
    bool InYard(Building b, Person p) => b.Yard != 0 && p.In < 0 && Vector2.DistanceSquared(p.Pos, b.Center) < 400;

    // ------------------------------------------------------------------ clear roads

    /// <summary>Is this spot part of a road, a street or a trail people have worn?</summary>
    public bool OnWay(float x, float y, int wear = 88, int many = 8)
    {
        int cx = (int)x, cy = (int)y, n = 0; if (cx < 3 || cy < 3 || cx > S - 4 || cy > S - 4) return false;
        for (var j = -2; j <= 2; j++) for (var i = -2; i <= 2; i++) { if (i * i + j * j > 6) continue; var c = (cy + j) * Row + cx + i; if (Paving[c] != 0) return true; if (Wear[c] > wear && ++n >= many) return true; } return false;
    }
    void Remove(Tree t)
    {
        t.Dead = true; t.Down = t.InWay = false; Unblock(t); int x = (int)t.X, y = (int)t.Y; var c = y * Row + x; if (x < 1 || y < 1 || x > S - 2 || y > S - 2 || Paving[c] != 0) return; var around = (Wear[c - 1] + Wear[c + 1] + Wear[c - Row] + Wear[c + Row]) / 4; if (around > Wear[c]) { Wear[c] = (byte)around; Touch(x, y); } // the road closes over where it stood
    }
    /// <summary>Takes out every tree that stands in a road, a street or a worn trail, with room for the crown.</summary>
    void SweepRoads()
    {
        foreach (var r in Roads) for (var i = 0; i + 1 < r.N; i++)
        {
            var a = r.P(i); if (r.Trunk && Peek((int)a.X >> 6, (int)a.Y >> 6) == null) continue; var d = r.P(i + 1) - a; var l2 = d.LengthSquared(); foreach (var t in TreesNear(a.X, a.Y, 6).ToList()) { var q = new Vector2(t.X, t.Y); var u = l2 < 1e-4f ? 0 : Math.Clamp(Vector2.Dot(q - a, d) / l2, 0, 1); if (Vector2.Distance(q, a + d * u) < 2.5f + 0.9f * t.Size) Remove(t); }
        }
        foreach (var t in Trees) if (!t.Dead && OnWay(t.X, t.Y)) Remove(t); foreach (var b in Buildings) if (b.Project < 0) StampYard(b); Swept = 1;
    }
    /// <summary>When people lay out a road they leave a little room on both sides of it.</summary>
    bool Cramped(long i) { int x = Xo(i), y = Yo(i); if (x < 2 || y < 2 || x > S - 3 || y > S - 3) return false; const byte T = (byte)Blk.Thing; return ((Block[i - 1] | Block[i + 1] | Block[i - Row] | Block[i + Row] | Block[i - 2] | Block[i + 2] | Block[i - 2 * Row] | Block[i + 2 * Row] | Block[i - Row - 1] | Block[i - Row + 1] | Block[i + Row - 1] | Block[i + Row + 1]) & T) != 0; }
    [ThreadStatic] static bool _roomy;
}
