using System.Numerics;
using System.Text;

namespace HowdySim.Sim;

/// <summary>A piece of nature big enough to have a name: 0 a river, 1 a lake, 2 mountains, 3 a forest, 4 a desert.</summary>
public sealed class Tract
{
    public int Id; public byte Kind; public string Name, Story; public float X, Y, R; /// <summary>Where a river comes from and where it goes.</summary>
    public float X0, Y0, X1, Y1; public static readonly string[] Kinds = ["river", "lake", "mountains", "forest", "desert"];
}

/// <summary>The same land in letters, for somebody who has to plan it from a desk, and a list of what in it deserves a name.</summary>
public static class Sketch
{
    public const string Legend = "G grass, F forest, H hills, M mountains, D desert, L lake, R river";
    /// <summary>How many squares a side the sketch of a map this size has.</summary>
    public static int Squares(int size) => size <= 4096 ? 16 : size <= 24000 ? 24 : 32;

    static char Sign(Chart c, float x, float y) { var s = c.ShoreAt(x, y); if (s.D < 0 && s.Lake) return 'L'; var m = c.Mount(x, y); return m > 0.45f ? 'M' : m > 0.16f ? 'H' : c.Waste(x, y) > 0.5f ? 'D' : c.Wood(x, y) > 0.5f ? 'F' : 'G'; }

    /// <summary>One line for every row of squares, north at the top. A square is what most of it is; a river shows wherever it runs.</summary>
    public static string[] Draw(Chart c, int n)
    {
        var o = new char[n][]; var k = (float)c.S / n; for (var i = 0; i < n; i++) o[i] = new char[n]; Parallel.For(0, n, j =>
        {
            var count = new int[128]; for (var i = 0; i < n; i++) { Array.Clear(count); for (var b = 0; b < 5; b++) for (var a = 0; a < 5; a++) count[Sign(c, (i + (a + 0.5f) / 5) * k, (j + (b + 0.5f) / 5) * k)]++; var best = 'G'; foreach (var q in "GFHMDL") if (count[q] > count[best]) best = q; o[j][i] = best; }
        });
        foreach (var r in c.Rivers) { var wide = 0f; foreach (var (_, w) in r) wide = MathF.Max(wide, w); for (var i = 0; i + 1 < r.Length; i++) { if (r[i].w < wide * 0.3f) continue; var steps = 1 + (int)(Vector2.Distance(r[i].p, r[i + 1].p) / (k * 0.5f)); for (var t = 0; t < steps; t++) { var p = Vector2.Lerp(r[i].p, r[i + 1].p, (float)t / steps) / k; if (p.X >= 0 && p.Y >= 0 && p.X < n && p.Y < n && o[(int)p.Y][(int)p.X] is not ('L' or 'M')) o[(int)p.Y][(int)p.X] = 'R'; } } }
        return [.. o.Select(l => new string(l))];
    }

    /// <summary>The rivers, lakes, ranges, forests and deserts that are big enough to be on everybody's lips, always in the same order.</summary>
    public static List<Tract> Tracts(Chart c)
    {
        var l = new List<Tract>(); void Add(Tract t) { t.Id = l.Count; l.Add(t); } var S = c.S; bool On(Vector2 p) => p.X > 0 && p.Y > 0 && p.X < S && p.Y < S; var many = S < 6000 ? 0 : S < 48000 ? 1 : 2;
        var rivers = new List<(float len, List<Vector2> p)>(); foreach (var r in c.Rivers) { var len = 0f; var on = new List<Vector2>(); for (var i = 0; i < r.Length; i++) if (On(r[i].p)) { if (on.Count > 0 && Vector2.Distance(on[^1], r[i].p) < S * 0.1f) len += Vector2.Distance(on[^1], r[i].p); on.Add(r[i].p); } if (len > S * 0.18f) rivers.Add((len, on)); }
        foreach (var (_, p) in rivers.OrderByDescending(r => r.len).Take(2 + many * 2)) { var m = p[p.Count / 2]; Add(new() { Kind = 0, X = m.X, Y = m.Y, R = 40, X0 = p[^1].X, Y0 = p[^1].Y, X1 = p[0].X, Y1 = p[0].Y }); }
        foreach (var (p, r) in c.Lakes.Where(q => On(q.p) && c.ShoreAt(q.p.X, q.p.Y).D < 0).OrderByDescending(q => q.r).Take(2 + many)) Add(new() { Kind = 1, X = p.X, Y = p.Y, R = r });
        const int n = 48; var k = (float)S / n; var sign = new char[n * n]; Parallel.For(0, n * n, i => sign[i] = Sign(c, (i % n + 0.5f) * k, (i / n + 0.5f) * k)); var seen = new bool[n * n]; var found = new List<(int kind, List<int> cells)>(); for (var i = 0; i < n * n; i++)
        {
            var kind = sign[i] switch { 'M' => 2, 'F' => 3, 'D' => 4, _ => -1 }; if (seen[i] || kind < 0) continue; var cells = new List<int> { i }; seen[i] = true; for (var q = 0; q < cells.Count; q++) { int cx = cells[q] % n, cy = cells[q] / n; foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) { int x = cx + dx, y = cy + dy; if ((uint)x >= n || (uint)y >= n || seen[y * n + x] || sign[y * n + x] != sign[i]) continue; seen[y * n + x] = true; cells.Add(y * n + x); } } if (cells.Count >= n * n * 0.009f) found.Add((kind, cells));
        }
        // the name stands in the thick of it, as far from every edge as it can get
        foreach (var kind in new[] { 2, 3, 4 }) foreach (var (_, cells) in found.Where(f => f.kind == kind).OrderByDescending(f => f.cells.Count).Take(kind == 4 ? 1 + many : 2 + many)) { var set = cells.ToHashSet(); var best = -1f; var at = cells[0]; foreach (var q in cells) { var d = 0; for (var ok = true; ok && d < n; d++) for (var b = -d; b <= d && ok; b++) for (var a = -d; a <= d && ok; a++) if (Math.Max(Math.Abs(a), Math.Abs(b)) == d) { int x = q % n + a, y = q / n + b; ok = (uint)x < n && (uint)y < n && set.Contains(y * n + x); } if (d > best) { best = d; at = q; } } Add(new() { Kind = (byte)kind, X = (at % n + 0.5f) * k, Y = (at / n + 0.5f) * k, R = MathF.Sqrt(cells.Count / MathF.PI) * k }); }
        return l;
    }

    /// <summary>Everything about a new land that can be told in a letter.</summary>
    public static string Letter(Chart c, List<Tract> tracts)
    {
        var n = Squares(c.S); var k = (float)c.S / n; var miles = c.S / 1609.344f; string At(float x, float y) => $"{Math.Clamp((int)(x / k), 0, n - 1)},{Math.Clamp((int)(y / k), 0, n - 1)}";
        var b = new StringBuilder(); b.AppendLine($"The land is {miles:0.#} miles from west to east and as many from north to south. The sketch has {n} columns and {n} rows, counted from 0; each letter is one square, {(k > 1200 ? $"{k / 1609.344f:0.#} miles" : $"{k * 1.0936f:0} yards")} across. Row 0 is the north edge, column 0 the west edge."); b.AppendLine($"{Legend}. The north edge is {c.Span:0} degrees colder than the south edge.").AppendLine(); var rows = Draw(c, n); for (var j = 0; j < n; j++) b.AppendLine($"{j,2} {rows[j]}");
        b.AppendLine().AppendLine("WITHOUT A NAME SO FAR (id, what it is, where as column,row)"); foreach (var t in tracts) b.AppendLine($"{t.Id}: {Tract.Kinds[t.Kind]}, " + (t.Kind == 0 ? $"from {At(t.X0, t.Y0)} by {At(t.X, t.Y)} to {At(t.X1, t.Y1)}" : $"around {At(t.X, t.Y)}, about {(t.R * 2 > 1200 ? $"{t.R * 2 / 1609.344f:0.#} miles" : $"{t.R * 2.19f:0} yards")} across")); return b.ToString();
    }
    /// <summary>The middle of a square of the sketch.</summary>
    public static Vector2 Spot(int size, float col, float row) { var n = Squares(size); var k = (float)size / n; return new((Math.Clamp((int)col, 0, n - 1) + 0.5f) * k, (Math.Clamp((int)row, 0, n - 1) + 0.5f) * k); }
}

public sealed partial class World
{
    /// <summary>What was wished for when this land was settled. It is kept because the same number and the same wishes always give the same land.</summary>
    public LandPlan Wishes; public List<Tract> Tracts = new();
    /// <summary>The named rivers, ranges and forests that folk round here speak of, nearest first.</summary>
    public string Hereabouts(float x, float y, int most = 5) => string.Join(", ", Tracts.Where(t => t.Name != null).Select(t => (t, d: Vector2.Distance(new(t.X, t.Y), new(x, y)) - t.R)).Where(q => q.d < 14000).OrderBy(q => q.d).Take(most).Select(q => $"{q.t.Name} ({(q.d < 300 ? "right here" : $"{MathF.Max(0.2f, q.d / 1609.344f):0.#} miles {Compass(new Vector2(q.t.X - x, q.t.Y - y))}")})"));
    /// <summary>The range, forest, desert or lake that somebody standing here is in, if it is one with a name.</summary>
    public Tract TractAt(float x, float y)
    {
        if (Chart == null || Tracts.Count == 0) return null; var s = Chart.ShoreAt(x, y); var kind = s.D < 25 ? s.Lake ? 1 : 0 : Chart.Mount(x, y) > 0.4f ? 2 : Chart.Waste(x, y) > 0.45f ? 4 : Chart.Wood(x, y) > 0.45f ? 3 : -1; if (kind < 0) return null; Tract best = null; var bd = 1.5f; foreach (var t in Tracts) { if (t.Kind != kind) continue; float d; if (kind == 0) { d = float.MaxValue; foreach (var (ax, ay) in new[] { (t.X0, t.Y0), (t.X, t.Y), (t.X1, t.Y1) }) d = MathF.Min(d, Vector2.Distance(new(ax, ay), new(x, y)) / (S * 0.14f)); } else d = Vector2.Distance(new(t.X, t.Y), new(x, y)) / MathF.Max(60, t.R); if (d < bd) { bd = d; best = t; } } return best;
    }
}
