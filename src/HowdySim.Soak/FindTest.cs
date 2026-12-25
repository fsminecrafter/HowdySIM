using System.Numerics;
using HowdySim.Sim;

/// <summary>Asks the map for things the way a player would type them: find SEED|SAVE</summary>
static class FindTest
{
    public static int Run(string[] a)
    {
        var w = a[0].EndsWith(".howdy") ? World.Unpack(File.ReadAllBytes(a[0])) : World.Create(int.Parse(a[0]), "Test", "Rider", false); var bad = 0; void Ok(bool ok, string what) { if (!ok) bad++; Console.WriteLine($"  {(ok ? "ok  " : "BAD ")} {what}"); }
        void Kind(string ask, BKind k, Tier? tier = null)
        {
            var l = w.Seek(ask); var there = w.Buildings.Any(b => b.Kind == k && b.Done && !b.Razed && b.Biz != null && (tier == null || b.Tier == tier)); var first = l.Count > 0 ? w.B(l[0].Building) : null;
            Ok(there ? first?.Kind == k && (tier == null || first.Tier == tier) : true, $"\"{ask}\" gives {(l.Count > 0 ? $"{l[0].Name} ({l[0].Note})" : "nothing")}{(there ? "" : ", and there is none here")}");
        }
        Kind("illegal", BKind.Junk); Kind("stolen goods", BKind.Junk); Kind("criminal seller", BKind.Junk); Kind("gun", BKind.Gunsmith); Kind("doctor", BKind.Doctor); Kind("horses", BKind.Livery); Kind("sheriff", BKind.Sheriff); Kind("train", BKind.Station);
        Kind("grog shop", BKind.Saloon, Tier.Poor); Kind("corner shop", BKind.Store, Tier.Poor); Kind("emporium", BKind.Store, Tier.Fine); Kind("flophouse", BKind.Boarding, Tier.Poor); Kind("grand hotel", BKind.Hotel, Tier.Fine);
        foreach (var t in w.Towns) { var l = w.Seek(t.Name); Ok(l.Count > 0 && l.Any(f => f.Name == t.Name && Vector2.Distance(f.At, new(t.CX, t.CY)) < 1), $"\"{t.Name}\" is found where it lies"); } foreach (var m in w.Landmarks.Take(4)) Ok(w.Seek(m.Name).Any(f => f.Name == m.Name), $"\"{m.Name}\" is found");
        Ok(w.Seek("xqzzy").Count == 0, "nonsense finds nothing"); Ok(w.Seek("   ").Count == 0 && w.Seek("").Count == 0, "an empty line finds nothing"); Ok(w.Seek("a").Count <= 9, "never more than nine lines");
        var sw = System.Diagnostics.Stopwatch.StartNew(); for (var i = 0; i < 50; i++) w.Seek("sal"); var ms = sw.Elapsed.TotalMilliseconds / 50; Ok(ms < 8, $"{ms:0.00} ms to look"); Console.WriteLine(bad == 0 ? "all fine" : $"{bad} BAD"); return bad == 0 ? 0 : 1;
    }
}
