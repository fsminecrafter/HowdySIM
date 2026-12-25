using System.Numerics;
using HowdySim.Sim;

static partial class HouseTest
{
    static readonly BKind[] Dwellings = [BKind.Shack, BKind.Cabin, BKind.House, BKind.TallHouse, BKind.Farm, BKind.Ranch, BKind.Mansion, BKind.Boarding, BKind.Hotel, BKind.Saloon, BKind.LumberCamp, BKind.Trapper, BKind.Hideout, BKind.Hovel, BKind.Adobe, BKind.Row, BKind.Tenement, BKind.Townhouse, BKind.Villa];
    static readonly (BKind K, Tier T)[] Plots = [.. Dwellings.Select(k => (k, Tier.Plain)), .. Enum.GetValues<BKind>().Where(k => k != BKind.Count).SelectMany(k => new[] { (k, Tier.Poor), (k, Tier.Fine) }).Where(p => Specs.Comes(p.Item1, p.Item2))];
    static Building Blank(BKind k, int seed, Tier c = Tier.Plain) { var s = Specs.Of(k, c); return new Building { Id = 0, Kind = k, Tier = c, Seed = seed, W = s.W, D = s.D, Biz = s.Jobs.Length > 0 ? new Biz() : null }; }

    /// <summary>What a floor looks like from above, half a metre to a letter, the street at the bottom.</summary>
    static void Draw(Layout l, int level)
    {
        for (var j = l.NV * 2 - 1; j >= 0; j--)
        {
            var row = "      "; for (var i = 0; i < l.NU * 2; i++)
            {
                float u = (i + 0.5f) / 4, v = (j + 0.5f) / 4; var c = l.Blocked(level, u, v) ? ':' : ' '; foreach (var f in l.Items) if (f.Level == level && MathF.Abs(u - f.U) <= f.W / 2 && MathF.Abs(v - f.V) <= f.D / 2) { var n = f.Kind switch { Furn.Wall => '#', Furn.Frame => '_', Furn.Rug => c == ' ' ? '.' : c, Furn.Bed => 'B', Furn.Bedroll => 'b', Furn.Table => 'T', Furn.Chair => 'c', Furn.Stairs => '/', Furn.Wardrobe => 'W', Furn.Dresser => 'D', Furn.Nightstand => 'n', Furn.Washstand => 'w', Furn.Trunk => 't', Furn.Stove => 'S', Furn.Fireplace => 'F', Furn.Armchair => 'A', Furn.Sofa => 'O', Furn.Rocker => 'R', Furn.Cabinet => 'K', Furn.Sink => 'I', Furn.Shelf => 'L', Furn.Bookcase => 'k', Furn.Clock => 'C', Furn.Plant => 'P', Furn.Coats => 'h', Furn.Piano => 'p', Furn.Counter or Furn.Bar => '=', Furn.Picture or Furn.Antlers => '-', _ => 'x' }; if (f.Kind == Furn.Rug && c != ' ') continue; c = n; }
                foreach (var s in l.Spots) if (s.Level == level && s.Kind is Spot.Work or Spot.Clerk or Spot.Customer or Spot.Stand && MathF.Abs(s.U - u) < 0.126f && MathF.Abs(s.V - v) < 0.126f) c = '*'; row += c;
            }
            Console.WriteLine(row);
        }
    }

    /// <summary>Every kind of dwelling, many times over: enough beds, no rows of them, everything within reach and nothing inside anything else.</summary>
    static void Plans()
    {
        var show = Environment.GetEnvironmentVariable("SHOW"); var sum = new SortedDictionary<string, int>(); void Bad(string what) => sum[what] = sum.GetValueOrDefault(what) + 1; var kinds = new HashSet<Furn>(); const int seeds = 60;
        foreach (var (k, tier) in Plots)
        {
            var name = tier == Tier.Plain ? k.ToString() : $"{k}:{tier}";
            var items = 0; var most = 0; for (var seed = 1; seed <= seeds; seed++)
            {
                var b = Blank(k, seed * 7919 + 13, tier); var l = new Layout(b); items += l.Items.Count; foreach (var f in l.Items) kinds.Add(f.Kind); if (show != null && name == show && seed == 1) for (var lv = 0; lv < l.Levels; lv++) { Console.WriteLine($"    {name}, floor {lv}"); Draw(l, lv); }
                var beds = l.Spots.Count(s => s.Kind == Spot.Bed); if (beds < b.Spec.Beds) Bad($"{name}: {beds} places to sleep for {b.Spec.Beds}");
                for (var lv = 0; lv < l.Levels; lv++)
                {
                    var on = l.Reach(lv); foreach (var s in l.Spots) if (s.Level == lv && s.V >= 0 && !l.Near(on, s) && !(s.Kind == Spot.Bed && l.Spots.Any(o => o != s && o.Kind == Spot.Bed && o.Level == lv && Vector2.Distance(new(s.U, s.V), new(o.U, o.V)) < 0.85f && l.Near(on, o)))) Bad($"{name}: cannot get to {s.Kind} at {s.U:0.0} {s.V:0.0} on floor {lv}"); foreach (var s in l.Spots) if (s.Level == lv && s.V >= 0 && s.Kind is Spot.Clerk or Spot.Customer or Spot.Work && l.Blocked(lv, s.U, s.V)) Bad($"{name}: {s.Kind} stands in the furniture at {s.U:0.0} {s.V:0.0}");
                    var here = l.Items.Where(f => f.Level == lv && !Layout.Flat(f.Kind)).ToList(); for (var i = 0; i < here.Count; i++) { var f = here[i]; if (f.V >= 0 && (f.U - f.W / 2 < 0 || f.V - f.D / 2 < 0 || f.U + f.W / 2 > b.W || f.V + f.D / 2 > b.D)) Bad($"{name}: {f.Kind} sticks out of the house at {f.U:0.0} {f.V:0.0}"); for (var j = i + 1; j < here.Count; j++) { var g = here[j]; if (f.Kind == Furn.Wall && g.Kind == Furn.Wall) continue; float ou = (f.W + g.W) / 2 - MathF.Abs(f.U - g.U), ov = (f.D + g.D) / 2 - MathF.Abs(f.V - g.V); if (ou > 0.06f && ov > 0.06f) Bad($"{name}: {f.Kind} at {f.U:0.0} {f.V:0.0} runs into {g.Kind} at {g.U:0.0} {g.V:0.0} on floor {lv}"); } }
                    // two beds side by side in one room are fine if there is room to get up between them; three in a row are a dormitory
                    if (k is not BKind.Hideout and not BKind.LumberCamp) { var bs = here.Where(f => f.Kind == Furn.Bed).ToList(); foreach (var f in bs) { var row = bs.Count(g => MathF.Abs(g.V - f.V) < 0.5f && !here.Any(w => w.Kind == Furn.Wall && w.D > w.W && w.U > Math.Min(f.U, g.U) && w.U < Math.Max(f.U, g.U) && MathF.Abs(w.V - f.V) < w.D / 2)); most = Math.Max(most, row); if (row > 2) Bad($"{name}: {row} beds in a row on floor {lv}"); foreach (var g in bs) if (g != f && MathF.Abs(g.V - f.V) < 1 && MathF.Abs(g.U - f.U) - (f.W + g.W) / 2 < 0.5f && !here.Any(w => w.Kind == Furn.Wall && w.D > w.W && w.U > Math.Min(f.U, g.U) && w.U < Math.Max(f.U, g.U) && MathF.Abs(w.V - f.V) < w.D / 2)) Bad($"{name}: two beds pushed together on floor {lv}"); } }
                    if (l.Ways(lv).Any(n => n == 0)) Bad($"{name}: no side to get out of a bed on floor {lv}");
                }
            }
            Console.WriteLine($"    {name,-15} {items / (float)seeds:0.0} pieces, at most {most} beds to a row");
        }
        foreach (var (what, n) in sum.Take(60)) Console.WriteLine($"    {n,3}x {what}"); Ok(sum.Count == 0, $"{Plots.Length * seeds} houses laid out without fault"); Ok(kinds.Count >= 34, $"{kinds.Count} kinds of furniture in them"); var missing = Enum.GetValues<Furn>().Where(f => f >= Furn.Frame && f is not (Furn.Gate or Furn.Boxes or Furn.Cage or Furn.Throne or Furn.Mirror or Furn.Rails or Furn.Cart or Furn.Prop or Furn.Lantern or Furn.Heap or Furn.Board) && !kinds.Contains(f)).ToList(); Ok(missing.Count == 0, $"every new piece is used somewhere{(missing.Count > 0 ? ": not " + string.Join(", ", missing) : "")}");
        var sw = System.Diagnostics.Stopwatch.StartNew(); for (var i = 0; i < 200; i++) _ = new Layout(Blank(Dwellings[i % Dwellings.Length], i)); var ms = sw.Elapsed.TotalMilliseconds / 200; Ok(ms < 4, $"{ms:0.00} ms to lay one out");
    }
}
