using System.Numerics;
using HowdySim.Sim;

/// <summary>"bridge [save]": every bridge reaches firm ground at both ends, can be walked and driven over, and every road that led over the river still does.</summary>
static class BridgeTest
{
    public static int Run(string[] a)
    {
        int bad = 0, all = 0; void Ok(bool ok, string s) { Console.WriteLine((ok ? "  ok  " : "  BAD ") + s); if (!ok) bad++; }
        foreach (var file in a.Length > 0 ? a : ["1899", "7", "42"])
        {
            var w = int.TryParse(file, out var seed) ? World.Create(seed, "Cole", "Harlan", false) : World.Unpack(File.ReadAllBytes(file)); var name = Path.GetFileNameWithoutExtension(file); var wet = 0; var steps = 0f; var cut = 0;
            foreach (var s in w.Spans)
            {
                foreach (var (p, d) in new[] { (s.A, -s.Dir), (s.B, s.Dir) }) for (var o = -1.5f; o <= 1.5f; o += 1.5f) { var q = p + d * 1.2f + new Vector2(-d.Y, d.X) * o; if (w.WaterD[World.Idx(q.X, q.Y)] > 0 || w.Block[World.Idx(q.X, q.Y)] != 0) wet++; }
                var last = w.StandHeight(s.X0 - s.Dir.X, s.Y0 - s.Dir.Y, -1, 0); for (var t = -0.75f; t <= s.Len + 1; t += 0.25f) { var q = s.A + s.Dir * t; var z = w.StandHeight(q.X, q.Y, -1, 0); steps = MathF.Max(steps, MathF.Abs(z - last)); last = z; if (w.Cost(World.Idx(q.X, q.Y), false) < 0) cut++; }
            }
            all += w.Spans.Count; Ok(wet == 0, $"{name}: {w.Spans.Count} bridges, {string.Join(", ", w.Spans.Select(s => $"{s.Len:0} m"))}; {wet} ends in the water"); Ok(steps < 0.3f, $"{name}: the highest step on the way over is {steps * 100:0} cm"); Ok(cut == 0, $"{name}: {cut} places on the deck where nobody can pass");
            var loose = 0; foreach (var (i, q) in w.Cells()) if (q.Paving == (byte)Pave.Bridge && w.SpanAt(World.Xo(i) + 0.5f, World.Yo(i) + 0.5f) == null) loose++; Ok(loose == 0, $"{name}: {loose} loose planks");
            var under = w.Roads.Count(r => Enumerable.Range(0, r.N).Any(i => (w.Block[World.Idx(r.PX[i], r.PY[i])] & (byte)Blk.Water) != 0)); Ok(under == 0, $"{name}: {under} roads run through deep water"); var gap = 0f; foreach (var r in w.Roads) for (var i = 0; i + 1 < r.N; i++) gap = MathF.Max(gap, Vector2.Distance(r.P(i), r.P(i + 1))); Ok(gap < 9, $"{name}: the widest gap in a road is {gap:0.0} m");
            var lost = 0; foreach (var x in w.Towns) foreach (var y in w.Towns) if (x.Id < y.Id && w.Route(new(x.CX, x.CY), new(y.CX, y.CY)) == null) { lost++; Console.WriteLine($"    no way from {x.Name} to {y.Name}"); } Ok(lost == 0, $"{name}: every town can be reached from every other");
            var w2 = World.Unpack(w.Pack()); Ok(w2.Spans.Count == w.Spans.Count && w2.Spans.All(s => w2.SpanAt((s.X0 + s.X1) / 2, (s.Y0 + s.Y1) / 2) != null), $"{name}: the same after saving and loading");
        }
        Ok(all > 0, $"{all} bridges in all"); Console.WriteLine(bad == 0 ? "all good" : $"{bad} BAD"); return bad;
    }
}
