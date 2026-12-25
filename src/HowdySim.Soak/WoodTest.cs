using System.Numerics;
using HowdySim.Sim;

/// <summary>Trees and roads, and the chain from a standing tree to a board in somebody's wall.</summary>
static class WoodTest
{
    public static int Run(string[] a)
    {
        var bad = 0; void Say(bool ok, string s) { Console.WriteLine((ok ? "  ok   " : "  BAD  ") + s); if (!ok) bad++; }
        var days = a.Length > 1 && int.TryParse(a[1], out var n) ? n : 6; var file = a.Length > 0 && File.Exists(a[0]) ? a[0] : null; var seed = file == null && a.Length > 0 && int.TryParse(a[0], out var sd) ? sd : 1899;
        var t0 = System.Diagnostics.Stopwatch.StartNew(); var w = file != null ? World.Unpack(File.ReadAllBytes(file)) : World.Create(seed, "Cole", "Harlan", false); Console.WriteLine($"  {(file ?? "new world " + seed)} in {t0.ElapsedMilliseconds} ms, {w.Trees.Count(t => !t.Dead)} trees, {w.Roads.Count} roads");
        void Roads(string when)
        {
            int mid = 0, way = 0, big = 0; foreach (var t in w.Trees) { if (t.Dead || t.Stump && !t.Down) continue; var on = false; foreach (var r in w.Roads) { for (var i = 0; i + 1 < r.N && !on; i++) { var p = r.P(i); if (MathF.Abs(p.X - t.X) > 8 || MathF.Abs(p.Y - t.Y) > 8) continue; var d = r.P(i + 1) - p; var u = Math.Clamp(Vector2.Dot(new Vector2(t.X, t.Y) - p, d) / MathF.Max(1e-4f, d.LengthSquared()), 0, 1); on = Vector2.Distance(new(t.X, t.Y), p + d * u) < 2; } if (on) break; } if (on) mid++; if (w.OnWay(t.X, t.Y)) { way++; if (t.Size > 0.45f) big++; } }
            Say(mid == 0, $"{when}: {mid} trees within 2 m of the middle of a road"); Say(big < 12, $"{when}: {way} trees standing on a street or a worn trail, {big} of them grown");
        }
        Roads("at the start"); var camps = w.Buildings.Where(b => b.Kind == BKind.LumberCamp).ToList(); foreach (var b in camps) Console.WriteLine($"    {b.Biz.Name}, {w.T(b.Town).Name}, yard {b.Yard}, {w.TreesNear(b.Center.X, b.Center.Y, 60).Count(t => !t.Stump)} trees within 60 m"); Say(camps.Count >= (file == null ? 3 : 1), $"{camps.Count} lumber camps"); Say(camps.Any(b => b.Yard != 0), "a camp has room for a yard");
        long M(G g) => w.Ledger.Made[(int)g]; long l0 = M(G.Log), b0 = M(G.Lumber), p0 = M(G.Plank); var felled = new HashSet<int>(); var fallen = 0; var yard = 0; var carry = 0; var buck = 0;
        for (var d = 0; d < days; d++)
        {
            for (var k = 0; k < 14400; k++) { w.Tick(); if (k % 20 == 0) { foreach (var t in w.Trees) if (t.Down && felled.Add(t.Id)) fallen++; foreach (var b in camps) foreach (var s in b.Biz.Slots) if (w.P(s.Worker) is { Alive: true } p) { if (p.In < 0 && p.Plan.Count > 0 && p.Plan[0].K == Step.Work && p.Pose is Pose.Work or Pose.Chop && Vector2.Distance(p.Pos, b.Center) < 16) yard++; if (p.Plan.Count > 0 && p.Plan[0].K == Step.Buck && p.Pose == Pose.Chop) buck++; if (p.Inv[(int)G.Log] > 0) carry++; } } w.Fx.Clear(); }
            var mills = w.Buildings.Where(b => b.Kind == BKind.Sawmill).ToList(); Console.WriteLine($"    day {w.Day}: felled {fallen}, logs {M(G.Log) - l0}, lumber {M(G.Lumber) - b0}, planks {M(G.Plank) - p0}; camps hold {camps.Sum(b => b.Stock[(int)G.Log])} logs, {camps.Sum(b => b.Stock[(int)G.Lumber])} lumber; mills {mills.Sum(b => b.Stock[(int)G.Lumber])} lumber, {mills.Sum(b => b.Stock[(int)G.Plank])} planks; unmet planks {w.Unmet[(int)G.Plank]} lumber {w.Unmet[(int)G.Lumber]} logs {w.Unmet[(int)G.Log]}");
        }
        Say(fallen > 5, $"{fallen} trees came down"); Say(buck > 0 && carry > 0, $"trunks are cut up ({buck}) and carried home ({carry})"); Say(yard > 0, $"somebody works in a camp's yard ({yard} glances)"); Say(M(G.Lumber) > b0, "lumber is made"); Say(M(G.Plank) > p0, "planks are made");
        Roads($"after {days} days"); var off = 0; var sum = w.TotalGoods(); for (var g = 0; g < Goods.N; g++) if (sum[g] != w.Ledger.Expected(g)) { off++; Console.WriteLine($"    {Goods.Name((G)g)}: {sum[g]} there, {w.Ledger.Expected(g)} in the books"); } Say(off == 0, "the books balance"); return bad;
    }
}
