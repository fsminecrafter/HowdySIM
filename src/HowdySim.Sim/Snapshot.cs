namespace HowdySim.Sim;

/// <summary>
/// The whole world for somebody who joins. It is told in the same words as the news, to a shadow that is still empty, a few
/// milliseconds after each tick, so the game of the host never stops, and at the end the shadow is exactly what the guest has been
/// sent. What has changed since then the ordinary news makes good.
/// </summary>
public sealed class Snapshot
{
    readonly World.Teller _t; readonly Quill _p = new(1 << 20); readonly IEnumerator<bool> _more; Task<byte[]> _pack;
    /// <summary>The message to send, once <see cref="Step"/> has returned true. It is some megabytes long.</summary>
    public byte[] Bytes { get; private set; } /// <summary>The longest single step and all of them together, in milliseconds.</summary>
    public double Worst, Total; public int Steps, Raw; public double PackMs, Longest; public string Slowest;

    /// <summary>Begins to describe the world for this guest. Their teller must be new, and must not be asked for news before the guest has opened what comes out of this.</summary>
    public Snapshot(World.Teller t) { _t = t; t.Greet(_p); _more = t.All(_p).GetEnumerator(); }
    /// <summary>Goes on for about so many milliseconds. Call after each tick, on the thread that runs the world, until it returns true.</summary>
    public bool Step(double ms = 2)
    {
        if (Bytes != null) return true; if (_pack != null) { if (!_pack.IsCompleted) return false; Bytes = _pack.Result; return true; }
        var t0 = System.Diagnostics.Stopwatch.GetTimestamp(); double At() => System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds; var on = true; double was = 0; while (on = _more.MoveNext()) { var now = At(); if (now - was > Longest) { Longest = now - was; Slowest = _t.Doing; } was = now; if (!_more.Current || now >= ms) break; } var took = At(); Worst = Math.Max(Worst, took); Total += took; Steps++;
        if (!on) { Raw = _p.N; _pack = Task.Run(() => { var t1 = System.Diagnostics.Stopwatch.GetTimestamp(); var b = World.Wrap(new Quill(1 << 20), _p.Span, World.Kind.World, 0, 5, 22).ToArray(); PackMs = System.Diagnostics.Stopwatch.GetElapsedTime(t1).TotalMilliseconds; return b; }); } return false;
    }
    /// <summary>
    /// Makes a mirror of what a host has sent. It takes some seconds, so do it in the background, and touch no other world meanwhile.
    /// Throws <see cref="Garbled"/> when the bytes are no world, or one from another build of the game.
    /// </summary>
    /// <param name="land">The survey of this land, if it was made already, with new Chart(seed, size), while the bytes were on their way.</param>
    public static World.Mirror Open(ReadOnlySpan<byte> b, Chart land = null, Action<string> say = null)
    {
        say?.Invoke("Opening the book"); var raw = World.Unwrap(b, World.Kind.World, 0, World.MostWorld, out var n) ?? throw new Garbled("this is not the world of a host with the same game"); try { var e = new Eye(raw.AsSpan(0, n), 6L << 30); var m = World.Mirror.Greeted(ref e, land); say?.Invoke("Walking the land again"); m.Read(ref e); m.Settle(); return m; }
        catch (Exception x) when (x is not Garbled and not OutOfMemoryException) { throw new Garbled("the world makes no sense: " + x.Message); }
    }
}
