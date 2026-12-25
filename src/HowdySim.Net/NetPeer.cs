using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace HowdySim.Net;

/// <summary>
/// What host and guest have in common: one UDP socket, a thread that reads it and a thread that does everything else. TCP connections, if there are any, bring their packets to the same thread.
/// The game only ever touches two queues, so nothing it calls here can make a frame wait.
/// </summary>
public abstract class NetPeer : IDisposable
{
    internal const int Channels = Link.Channels, BigChannels = Link.BigChannels, NewestChannels = Link.NewestChannels;
    internal enum Do : byte { Message, Newest, Big, Drop, Stop, Other }
    internal readonly record struct Cmd(Do What, Link To, int Channel = 0, byte[] Data = null, int Len = 0, string Text = null, Action Act = null);
    /// <summary>The newest state nobody has read yet; what comes in on top of it takes its place.</summary>
    internal sealed class Latest { public Link Link; public int Channel; public byte[] Data; }
    internal sealed class Way { public Link Link; public int Channel; public long Done, Total; public int Queued; }
    readonly record struct Item(NetEvent E, Link From, Latest New, Way Way);

    internal static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
    internal readonly byte[] Bare = new byte[Link.Mtu], Sealed = new byte[Link.Mtu]; internal double Timeout = 10; internal volatile bool Over; internal volatile int Faults; internal Exception Fault;
    readonly Socket _sock; /// <summary>The TCP connections by the address at the other end.</summary>
    private protected readonly ConcurrentDictionary<Ep, Pipe> Pipes = new(); Pipe _via; readonly Thread _reader, _worker; readonly AutoResetEvent _bell = new(false); int _rung, _coming; readonly ConcurrentQueue<(Ep From, byte[] Buf, int N, Pipe Via)> _in = new(); readonly ConcurrentQueue<Cmd> _cmds = new(); readonly ConcurrentQueue<Item> _events = new(); readonly ConcurrentQueue<byte[]> _spare = new(); int _spares;
    readonly BadLine _bad; readonly Random _luck; readonly PriorityQueue<(byte[] Buf, int N, Ep At, SocketAddress To), (double, long)> _late = new(); long _lateN; double _busy;

    /// <summary>Without a socket nothing goes by UDP.</summary>
    private protected NetPeer(Socket sock, BadLine bad, string name) { _sock = sock; _bad = bad; if (bad != null) _luck = new(bad.Seed); _reader = new(Read) { IsBackground = true, Name = name + " reader", Priority = ThreadPriority.AboveNormal }; _worker = new(Work) { IsBackground = true, Name = name, Priority = ThreadPriority.AboveNormal }; }
    private protected void Go() { _worker.Start(); if (_sock != null) _reader.Start(); }

    /// <summary>A socket on this port, or an error when it is taken. Windows is told not to report other people's closed ports as our own errors.</summary>
    internal static Socket Bind(IPAddress at, int port)
    {
        var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp); try { if (OperatingSystem.IsWindows()) { s.ExclusiveAddressUse = true; s.IOControl(unchecked((int)0x9800000C), [0, 0, 0, 0], null); } s.ReceiveBufferSize = 4 << 20; s.SendBufferSize = 1 << 20; s.Bind(new IPEndPoint(at, port)); return s; } catch { s.Dispose(); throw; }
    }

    // ------------------------------------------------------------------ the game's side

    /// <summary>The next thing that happened, if any. Call it once a frame until it says false.</summary>
    public bool Poll(out NetEvent e)
    {
        while (_events.TryDequeue(out var i))
        {
            if (i.New is { } l) { var d = Interlocked.Exchange(ref l.Data, null); if (d == null) continue; e = new(NetKind.Newest, l.Link.Guest, l.Channel, d); return true; }
            if (i.Way is { } w) { Volatile.Write(ref w.Queued, 0); e = new(NetKind.Progress, w.Link.Guest, w.Channel, Done: Interlocked.Read(ref w.Done), Total: Interlocked.Read(ref w.Total)); return true; }
            i.From?.Took(i.E.Data.Length + 64); e = i.E; return true;
        }
        e = default; return false;
    }

    private protected static void Check(int channel, int most) { if ((uint)channel >= (uint)most) throw new ArgumentOutOfRangeException(nameof(channel), $"channels go from 0 to {most - 1}"); }
    /// <summary>Hands something to the worker. False when it can not go: the line is down, it is too large, or too much is waiting already, and then the line is given up.</summary>
    private protected bool Offer(Link l, Do what, int channel, byte[] d, int len, NetLimits lim)
    {
        if (l is not { Open: true }) return false; if (len > (what == Do.Big ? lim.Big : what == Do.Newest ? SendNewest.Piece * SendNewest.Pieces : lim.Message)) return false;
        if (what == Do.Message && Interlocked.Add(ref l.Waiting, len + 64) > lim.Unsent || what == Do.Big && Interlocked.Add(ref l.BigWaiting, len) > lim.BigUnsent) { Tell(new(Do.Drop, l, (int)Why.TooSlow)); return false; }
        Tell(new(what, l, channel, d, len)); return true;
    }
    internal void Tell(Cmd c) { _cmds.Enqueue(c); Wake(); }
    internal void Wake() { if (Interlocked.Exchange(ref _rung, 1) == 0) try { _bell.Set(); } catch (ObjectDisposedException) { } }

    /// <summary>Ends it and tells the others, without waiting.</summary>
    private protected void Halt() => Tell(new(Do.Stop, null));
    /// <summary>Ends it and waits the moment it takes to say goodbye. Call this when the program closes.</summary>
    public virtual void Dispose() { Halt(); if (Thread.CurrentThread != _worker) _worker.Join(600); GC.SuppressFinalize(this); }
    /// <summary>For tests: gone without a word, as when the plug is pulled.</summary>
    internal void Vanish() { Over = true; Hush(); Wake(); }
    /// <summary>Closes every way in and out.</summary>
    private protected virtual void Hush() { _sock?.Dispose(); foreach (var p in Pipes.Values) p.Close(); }
    internal int Unread => _events.Count;

    // ------------------------------------------------------------------ the worker's side

    private protected abstract void Begin(double now);
    private protected abstract void Packet(Ep from, ReadOnlySpan<byte> p, double now);
    private protected abstract double Turn(double now);
    private protected abstract void Handle(in Cmd c, double now);
    private protected bool Done;
    internal virtual void Came(Link l) { }
    internal virtual void Went(Link l) { }
    internal void Say(NetEvent e, Link from = null) => _events.Enqueue(new(e, from, null, null));
    internal void Newest(Link l, Latest slot, byte[] d) { if (Interlocked.Exchange(ref slot.Data, d) == null) _events.Enqueue(new(default, null, slot, null)); }
    internal void Progress(Link l, Way w, long done, long total) { Interlocked.Exchange(ref w.Total, total); Interlocked.Exchange(ref w.Done, done); if (Interlocked.Exchange(ref w.Queued, 1) == 0) _events.Enqueue(new(default, null, null, w)); }

    byte[] Rent() { if (!_spare.TryDequeue(out var b)) return new byte[Link.Mtu]; Interlocked.Decrement(ref _spares); return b; }
    void Return(byte[] b) { if (Interlocked.Increment(ref _spares) <= 2048) _spare.Enqueue(b); else Interlocked.Decrement(ref _spares); }

    void Read()
    {
        var b = new byte[65536]; var from = new SocketAddress(AddressFamily.InterNetwork); while (!Over)
        {
            int n; try { n = _sock.ReceiveFrom(b, SocketFlags.None, from); } catch (ObjectDisposedException) { return; } catch (SocketException) { if (Over) return; Thread.Sleep(5); continue; }
            if (n is 0 or > Link.Mtu || Volatile.Read(ref _coming) > 8192) continue; // nothing of ours is longer, and a flood is dropped here where it costs least
            Interlocked.Increment(ref _coming); Take(Ep.Of(from), b.AsSpan(0, n), null);
        }
    }
    internal void Take(Ep from, ReadOnlySpan<byte> d, Pipe via) { var p = Rent(); d.CopyTo(p); _in.Enqueue((from, p, d.Length, via)); Wake(); }
    /// <summary>A TCP line stands, for the first time or again.</summary>
    internal virtual void Reached(Pipe p) { }
    internal void Lost(Pipe p) => Pipes.TryRemove(new(p.At, p));
    /// <summary>The packet at hand came under a good key, so whoever is at the other end of its line is one of ours.</summary>
    internal void Vouch(double now) { if (_via is { } p) { p.Sure = true; p.Heard = now; } }

    void Work()
    {
        try
        {
            Begin(Now); while (!Over)
            {
                for (var i = 0; i < 2048 && _in.TryDequeue(out var p); i++) { if (p.Via == null) Interlocked.Decrement(ref _coming); _via = p.Via; try { Packet(p.From, p.Buf.AsSpan(0, p.N), Now); } catch (Exception e) { Faults++; Fault = e; } _via = null; p.Via?.Took(); Return(p.Buf); } // a stranger's packet must never end the game
                while (_cmds.TryDequeue(out var c)) if (c.What == Do.Other) c.Act(); else Handle(c, Now);
                var next = Turn(Now); if (_bad != null) next = Math.Min(next, Late()); if (Done) break; if (!_in.IsEmpty || !_cmds.IsEmpty) continue;
                var ms = (int)Math.Clamp(Math.Ceiling((next - Now) * 1000), 0, 1000); if (ms > 0) _bell.WaitOne(ms); Interlocked.Exchange(ref _rung, 0);
            }
        }
        catch (Exception e) { Faults++; Fault = e; Broke(); }
        finally { Over = true; Hush(); End(); }
    }
    private protected virtual void Broke() { }
    private protected virtual void End() { }

    /// <summary>Out onto the network. What cannot be sent counts as lost, and is sent again like anything else that got lost.</summary>
    internal void Raw(ReadOnlySpan<byte> p, Ep at_, SocketAddress to = null)
    {
        if (_bad == null) { Push(p, at_, to); return; }
        if (_luck.NextDouble() < _bad.Loss) return; var now = Now; var at = now; if (_bad.Rate > 0) { if (_busy < now) _busy = now; if ((_busy - now) * 1000 > _bad.QueueMs) return; at = _busy += (p.Length + 28) / _bad.Rate; }
        at += (_bad.Delay + _luck.NextDouble() * _bad.Jitter) / 1000; if (_luck.NextDouble() < _bad.Reorder) at += 0.01 + _luck.NextDouble() * 0.06; for (var n = _luck.NextDouble() < _bad.Twice ? 2 : 1; n > 0; n--) { var b = Rent(); p.CopyTo(b); _late.Enqueue((b, p.Length, at_, to), (at, _lateN++)); }
    }
    double Late() { while (_late.TryPeek(out _, out var at)) { if (at.Item1 > Now) return at.Item1; var (b, n, a, to) = _late.Dequeue(); Push(b.AsSpan(0, n), a, to); Return(b); } return double.MaxValue; }
    void Push(ReadOnlySpan<byte> p, Ep at, SocketAddress to) { if (at.Tcp) { if (Pipes.TryGetValue(at, out var q)) q.Send(p); return; } if (_sock == null) return; try { _sock.SendTo(p, SocketFlags.None, to ?? at.Wire); } catch (SocketException) { } catch (ObjectDisposedException) { } }
}
