using System.Numerics;
using HowdySim.Sim;

/// <summary>How the towns are laid out and who lives next to what: zone SEED|SAVE [size=N] [days=N] [map] [tell]</summary>
static class ZoneTest
{
    static readonly HashSet<BKind> Work = [.. Enum.GetValues<BKind>().Where(k => k != BKind.Count && (k == BKind.Power || World.UseOf(k) == Zoned.Works))];
    static float Gap(Building a, Building b) { float dx = MathF.Max(0, MathF.Max(b.X0 - a.X0 - a.WX, a.X0 - b.X0 - b.WX)), dy = MathF.Max(0, MathF.Max(b.Y0 - a.Y0 - a.WY, a.Y0 - b.Y0 - b.WY)); return MathF.Sqrt(dx * dx + dy * dy); }

    public static int Run(string[] a)
    {
        var size = a.FirstOrDefault(x => x.StartsWith("size=")) is { } z ? int.Parse(z[5..]) : World.Least; var days = a.FirstOrDefault(x => x.StartsWith("days=")) is { } h ? int.Parse(h[5..]) : 0;
        var sw = System.Diagnostics.Stopwatch.StartNew(); var w = a[0].EndsWith(".howdy") ? World.Unpack(File.ReadAllBytes(a[0])) : World.Create(int.Parse(a[0]), "Test", "Rider", false, null, size); Console.WriteLine($"world ready in {sw.Elapsed.TotalSeconds:0.0} s"); w.Player.Plan.Clear();
        if (a.Contains("tiers")) foreach (var t in w.Towns) Console.WriteLine($"  {t.Name}: worth {t.Wealth}, {string.Join(", ", new[] { BKind.Saloon, BKind.Store, BKind.Boarding, BKind.Bakery }.Select(k => $"{k} {w.CountAll(t.Id, k)} -> {w.TierFor(t, k, t.Wealth)} ({w.EstimateCost(k, t.Id)}/{w.EstimateCost(k, t.Id, Tier.Poor)})"))}"); var bad = Look(w, a, -1); var had = w.Buildings.Count; if (days == 0) return bad == 0 ? 0 : 1;
        sw.Restart(); for (var d = 0; d < days; d++) for (var t = 0; t < 14400; t++) w.Tick(); Console.WriteLine($"--- after {days} days ({sw.Elapsed.TotalMilliseconds / days / 14400:0.000} ms a tick)"); bad += Look(w, a, had);
        foreach (var t in w.Towns) { var fresh = w.Buildings.Skip(had).Where(b => b.Town == t.Id && !b.Ruined).ToList(); if (fresh.Count > 0) Console.WriteLine($"  new in {t.Name}: {string.Join(", ", fresh.Select(b => $"{b.Spec.Name}{(b.Done ? "" : $" (going up, {w.Projects[b.Project].Why})")}"))}"); }
        return bad == 0 ? 0 : 1;
    }

    static int Look(World w, string[] a, int had)
    {
        var bad = 0; var total = new Dictionary<string, int>();
        foreach (var t in w.Towns)
        {
            var all = w.Buildings.Where(b => b.Town == t.Id && !b.Ruined && Vector2.Distance(b.Center, new(t.CX, t.CY)) < 260).ToList(); var s = w.WorksSide(t); float Way(Building b) => Vector2.Dot(b.Center - new Vector2(t.CX, t.CY), s); string Mean(IEnumerable<Building> l) { var v = l.Select(Way).ToList(); return v.Count == 0 ? "-" : $"{v.Average():0}"; }
            foreach (var b in all) { var n = b.Spec.Name; total[n] = total.GetValueOrDefault(n) + 1; }
            var near = 0; foreach (var b in all.Where(b => Work.Contains(b.Kind))) foreach (var q in all.Where(q => !Work.Contains(q.Kind))) { var need = World.Apart(b.Kind, q.Kind); var gap = Gap(b, q); if (gap >= need - 0.01f) continue; near++; if (a.Contains("tell") || near <= 3) Console.WriteLine($"  BAD {t.Name}: {b.Spec.Name} #{b.Id} is {gap:0.0} m from {q.Spec.Name} #{q.Id}, should be {need:0}{(had >= 0 ? b.Id >= had || q.Id >= had ? " (new)" : " (old)" : "")}"); } bad += near;
            var homes = all.Where(b => Specs.Dwelling(b.Kind)).ToList(); var folk = w.People.Where(p => p.Alive && p.Town == t.Id && p.Gang < 0 && !p.IsPlayer).ToList(); var out0 = folk.Count(p => p.Home < 0);
            Console.WriteLine($"{t.Name} ({t.Kind}): {folk.Count} people, {out0} without a home, {all.Count} buildings, {t.Streets.Count} streets, {near} too close | how far toward the works: works {Mean(all.Where(b => Work.Contains(b.Kind)))}, poor homes {Mean(homes.Where(b => Specs.Standing(b.Kind) <= 1))}, plain {Mean(homes.Where(b => Specs.Standing(b.Kind) is 2 or 3))}, fine {Mean(homes.Where(b => Specs.Standing(b.Kind) > 3))}, shops {Mean(all.Where(b => !Specs.Dwelling(b.Kind) && !Work.Contains(b.Kind)))}");
            if (a.Contains("map")) Map(w, t, all);
        }
        Console.WriteLine("  " + string.Join(", ", total.OrderByDescending(x => x.Value).Select(x => $"{x.Value} {x.Key}"))); w.Settle(); var goods = w.TotalGoods(); for (var g = 0; g < Goods.N; g++) if (goods[g] != w.Ledger.Expected(g)) { bad++; Console.WriteLine($"  BAD {Goods.Name((G)g)} {goods[g]} instead of {w.Ledger.Expected(g)}"); }
        if (w.TotalMoney() != w.Ledger.ExpectedMoney) { bad++; Console.WriteLine($"  BAD money off by {w.TotalMoney() - w.Ledger.ExpectedMoney}"); } return bad;
    }

    static void Map(World w, Town t, List<Building> all)
    {
        for (var y = t.CY - 170; y < t.CY + 170; y += 6)
        {
            var l = new System.Text.StringBuilder("    "); for (var x = t.CX - 200; x < t.CX + 200; x += 3)
            {
                var b = all.Find(b => x + 1.5f >= b.X0 && x + 1.5f < b.X0 + b.WX && y + 3 >= b.Y0 && y + 3 < b.Y0 + b.WY); if (b != null) l.Append(Work.Contains(b.Kind) ? World.Apart(b.Kind, BKind.House) > 20 ? '#' : 'w' : Specs.Dwelling(b.Kind) ? (char)('0' + Specs.Standing(b.Kind)) : b.Tier == Tier.Poor ? 'p' : b.Tier == Tier.Fine ? 'F' : 's');
                else l.Append(t.Streets.Exists(s => s.AlongX ? y + 3 >= s.Y0 - s.Width / 2f - 1 && y + 3 < s.Y0 + s.Width / 2f + 1 && x >= s.X0 && x < s.X0 + s.Len : x + 1 >= s.X0 - s.Width / 2f && x + 1 < s.X0 + s.Width / 2f && y >= s.Y0 && y < s.Y0 + s.Len) ? '.' : ' ');
            }
            if (l.ToString().Trim().Length > 0) Console.WriteLine(l);
        }
    }
}
