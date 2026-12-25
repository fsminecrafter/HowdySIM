using System.Diagnostics;
using System.Runtime.InteropServices;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Vma;

namespace HowdySim.Game;

/// <summary>Where the memory goes: what the game keeps, what the machine set aside for it, and what lies on the graphics card.</summary>
public static class Tally
{
    static readonly Dictionary<string, (int n, long bytes)> _held = new();
    /// <summary>Notes that something was put on the card or taken off it. Any thread may call.</summary>
    public static void Count(string what, long bytes) { lock (_held) { var o = _held.GetValueOrDefault(what); _held[what] = (o.n + Math.Sign(bytes), o.bytes + bytes); } }
    [StructLayout(LayoutKind.Sequential)] struct Region { public nint Base, Whole; public uint First; public ushort Part; public nint Size; public uint State, Protect, Type; }
    [DllImport("kernel32.dll")] static extern nint VirtualQuery(nint at, out Region r, nint size);
    /// <summary>Goes through everything Windows gave this program and adds it up by what it is for.</summary>
    static string Regions()
    {
        long code = 0, shared = 0; var by = new Dictionary<nint, long>(); nint at = 0; while (VirtualQuery(at, out var r, Marshal.SizeOf<Region>()) != 0 && r.Size > 0) { if (r.State == 0x1000) { if (r.Type == 0x20000) { if ((r.Protect & 0xF0) != 0) code += r.Size; else by[r.Whole] = by.GetValueOrDefault(r.Whole) + r.Size; } else if (r.Type == 0x40000) shared += r.Size; } at = r.Base + r.Size; }
        var l = by.Values.OrderByDescending(q => q).ToList(); return $"private: machine code {Mb(code):0}, the largest {string.Join(" ", l.Take(14).Select(q => Mb(q).ToString("0")))}, {l.Count(q => q < 4 << 20)} small ones {Mb(l.Where(q => q < 4 << 20).Sum()):0}; shared {Mb(shared):0}";
    }
    /// <summary>Making a world leaves as much litter behind as the world itself takes up. While the curtain is still down, all of it goes back to Windows.</summary>
    public static double LastSweep; public static void Sweep() { var t = Stopwatch.GetTimestamp(); GC.Collect(2, GCCollectionMode.Aggressive, true, true); LastSweep = Stopwatch.GetElapsedTime(t).TotalMilliseconds; }
    static double Mb(long b) => b / 1048576.0;

    public static void Tell(string name, Gpu g, string more)
    {
        var before = GC.GetTotalMemory(false); var idle = GC.GetGCMemoryInfo(); GC.Collect(2, GCCollectionMode.Forced, true); var kept = GC.GetTotalMemory(true); var i = GC.GetGCMemoryInfo(); var me = Process.GetCurrentProcess(); me.Refresh();
        Console.WriteLine($"  MEM {name,-10} private {Mb(me.PrivateMemorySize64),5:0} MB, in use now {Mb(me.WorkingSet64),5:0}; the game's data {Mb(kept):0} (with litter {Mb(before):0}), set aside by .NET {Mb(idle.TotalCommittedBytes):0}, after sweeping {Mb(i.TotalCommittedBytes):0}, gaps {Mb(i.FragmentedBytes):0}; threads {me.Threads.Count}; swept in {LastSweep:0} ms");
        g.Vma.CalculateStatistics(out var s); var t = s.Total.Statistics; Console.WriteLine($"      card and shared: asked for {Mb((long)(ulong)t.AllocationBytes):0} MB in {t.AllocationCount} pieces, set aside {Mb((long)(ulong)t.BlockBytes):0} in {t.BlockCount} blocks");
        for (var k = 0; k < 16; k++) { var q = s.MemoryType[k].Statistics; if (q.BlockCount > 0) Console.WriteLine($"      kind {k} ({g.KindOf(k)}): {Mb((long)(ulong)q.AllocationBytes):0} of {Mb((long)(ulong)q.BlockBytes):0} MB in {q.BlockCount}"); }
        lock (_held) Console.WriteLine("      " + string.Join(", ", _held.Where(q => q.Value.n > 0).OrderByDescending(q => q.Value.bytes).Select(q => $"{q.Key} {Mb(q.Value.bytes):0.0} ({q.Value.n})"))); Console.WriteLine("      " + Regions()); if (more != null) Console.WriteLine("      " + more);
    }
}
