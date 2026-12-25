using System.Numerics;
using HowdySim.Sim;

/// <summary>Walks every commute on paper: how much longer than a straight line is the way people take, and who lives too far from work? usage: soak routes [save]</summary>
static class RouteTest
{
    static float Len(Vector2 a, List<Vector2> p) { var l = 0f; foreach (var q in p) { l += Vector2.Distance(a, q); a = q; } return l; }
    public static int Run(string file)
    {
        var w = file != null ? World.Unpack(File.ReadAllBytes(file)) : World.Create(1899, "Cole", "Harlan", false); foreach (var r in w.Roads) { float ea = Vector2.Distance(r.P(0), new(w.Nodes[r.A].X, w.Nodes[r.A].Y)), eb = Vector2.Distance(r.P(r.N - 1), new(w.Nodes[r.B].X, w.Nodes[r.B].Y)); Console.WriteLine($"  {r.Name}: node {r.A} to {r.B}, {r.Length:0} m, {r.N} points, ends off by {ea:0}/{eb:0}"); }
        var far = new List<(float d, string s)>(); foreach (var p in w.People) if (p.Alive && w.B(p.Job) is { } j && w.B(p.Home) is { } h) { var d = Vector2.Distance(j.Center, h.Center); far.Add((d, $"{p.Name} lives in {w.T(h.Town)?.Name ?? "the country"} ({h.Kind}), works in {w.T(j.Town)?.Name} ({j.Biz?.Name})")); }
        Console.WriteLine($"{far.Count} people with a home and work: {far.Count(f => f.d > 200)} over 200 m, {far.Count(f => f.d > 300)} over 300 m, {far.Count(f => f.d > 450)} over 450 m"); foreach (var (d, s) in far.OrderByDescending(f => f.d).Take(14)) Console.WriteLine($"    {d:0} m  {s}");
        var R = new Random(5); var bad = new List<(float k, string s)>(); var n = 0; var sum = 0f; var bs = w.Buildings.Where(b => b.Done && !b.Ruined).ToList(); for (var i = 0; i < 700; i++) { var a = bs[R.Next(bs.Count)]; var b = bs[R.Next(bs.Count)]; var d = Vector2.Distance(a.DoorOut, b.DoorOut); if (d is < 60 or > 700) continue; var q = w.Route(a.DoorOut, b.DoorOut); if (q == null) { bad.Add((99, $"no way from {a.DoorOut} to {b.DoorOut}")); continue; } var k = Len(a.DoorOut, q) / d; n++; sum += k; bad.Add((k, $"{Len(a.DoorOut, q):0} m for {d:0} m, {a.DoorOut.X:0},{a.DoorOut.Y:0} to {b.DoorOut.X:0},{b.DoorOut.Y:0}")); }
        Console.WriteLine($"{n} journeys: the way is {sum / n:0.00} times the straight line on average, {bad.Count(b => b.k > 1.8f)} over 1.8 times"); foreach (var (k, s) in bad.OrderByDescending(b => b.k).Take(12)) Console.WriteLine($"    {k:0.0}  {s}"); foreach (var (a, b) in new[] { (new Vector2(599, 679), new Vector2(483, 779)), (new(469, 767), new(617, 667)), (new(452, 1050), new(626, 714)) }) { var ra = w.NearestRoad(a, out var da, out var ia, float.MaxValue, true); var rb = w.NearestRoad(b, out var db, out var ib, float.MaxValue, true); if (ra == null || rb == null) continue; Console.WriteLine($"  {a}: {ra.Name} {ia}/{ra.N} off {da:0} side {w.Side(a.X, a.Y)}; {b}: {rb.Name} {ib}/{rb.N} off {db:0} side {w.Side(b.X, b.Y)}"); } return 0;
    }
}
