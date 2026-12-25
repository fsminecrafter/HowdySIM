using System.Diagnostics;
using System.Numerics;
using HowdySim.Sim;



/// <summary>roads SEED|SAVE: re-lays every road stretch by stretch, several times over, and looks at what became of them.</summary>
static class RoadTest
{
    public static int Run(string[] a)
    {
        var from = a.Length > 0 ? a[0] : "7"; var w = File.Exists(from) ? World.Unpack(File.ReadAllBytes(from)) : World.Create(int.Parse(from), "Cole", "Harlan", false);
        var bad = 0; void Say(bool ok, string s) { Console.WriteLine($"  {(ok ? "ok  " : "BAD ")} {s}"); if (!ok) bad++; }
        for (var i = 0; i < 20; i++) w.Tick();
        (float gap, int shut, float len, int n) Look() { float gap = 0, len = 0; int shut = 0, n = 0; foreach (var r in w.Roads) if (!r.Trunk) { n++; len += r.Length; for (var i = 1; i < r.N; i++) { gap = MathF.Max(gap, Vector2.Distance(r.P(i - 1), r.P(i))); if ((w.Block[World.Idx(r.PX[i], r.PY[i])] & (byte)(Blk.Wall | Blk.Water)) != 0) shut++; } } return (gap, shut, len, n); }
        var was = Look(); var ends = w.Roads.Select(r => (r.P(0), r.P(r.N - 1))).ToArray(); double worst = 0, all = 0; var times = 0;
        for (var round = 0; round < 24; round++) foreach (var r in w.Roads) { if (r.Trunk) continue; var t = Stopwatch.GetTimestamp(); w.Relay(r, round); var ms = Stopwatch.GetElapsedTime(t).TotalMilliseconds; if (round > 0) { worst = Math.Max(worst, ms); all += ms; times++; } }
        var now = Look(); Console.WriteLine($"       {was.n} roads, {was.len:0} m before and {now.len:0} m after");
        Say(now.gap <= MathF.Max(was.gap, 6.5f), $"no gaps: the widest step is {now.gap:0.0} m, before {was.gap:0.0}");
        Say(now.shut <= was.shut, $"{now.shut} points lie in a wall or in water, before {was.shut}");
        Say(now.len < was.len * 1.03f, "they have not grown longer");
        Say(w.Roads.Select((r, i) => Vector2.Distance(r.P(0), ends[i].Item1) + Vector2.Distance(r.P(r.N - 1), ends[i].Item2)).Max() < 1.5f, "every road still begins and ends where it did");
        Say(worst < 16, $"a stretch takes {all / Math.Max(1, times):0.0} ms, the slowest {worst:0.0}");
        for (var i = 0; i < 3000; i++) w.Tick(); Say(w.People.Count(p => p.Alive) > 50, "the world goes on for five hours"); Console.WriteLine(bad == 0 ? "all well" : $"{bad} wrong"); return bad == 0 ? 0 : 1;
    }
}
