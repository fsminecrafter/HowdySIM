using System.Net;
using System.Net.Sockets;

namespace HowdySim.Net;

/// <summary>
/// One TCP connection. It carries the very packets that UDP would, sealed and numbered as they are, each with its length in front, so everything above works the same
/// either way. Nothing waits here: what does not fit into the queue is dropped like a packet lost on the road, and the link sends it again.
/// A guest's pipe dials anew when it breaks, and the link goes on where it was.
/// </summary>
sealed class Pipe
{
    const int Most = 1 << 20, Unread = 256;
    readonly NetPeer _peer; readonly Lock _gate = new(); Socket _sock; byte[] _fill = new byte[8 << 10], _spare; int _n, _coming; bool _sending; volatile bool _shut;
    public readonly Ep At; public readonly double Born = NetPeer.Now; /// <summary>Whether a packet under a good key has come this way, and when the last one did. Only the worker looks at these.</summary>
    public bool Sure; public double Heard;
    public bool Up { get { lock (_gate) return _sock != null; } }
    public Pipe(NetPeer peer, Ep at) { _peer = peer; At = at; }

    public static Socket New() => new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
    /// <summary>A socket that listens on this port, or an error when it is taken.</summary>
    public static Socket Listen(IPAddress at, int port) { var s = New(); try { if (OperatingSystem.IsWindows()) s.ExclusiveAddressUse = true; s.Bind(new IPEndPoint(at, port)); s.Listen(32); return s; } catch { s.Dispose(); throw; } }

    /// <summary>Goes on with a connection that somebody else made to us, until it ends.</summary>
    public async Task Serve(Socket s) { lock (_gate) if (!_shut) _sock = s; if (_shut) { s.Dispose(); return; } try { await Read(s).ConfigureAwait(false); } catch (Exception e) when (e is SocketException or ObjectDisposedException) { } Close(); }

    /// <summary>Calls the host, and calls again whenever the line breaks, until it is closed.</summary>
    public async Task Dial(IPAddress from)
    {
        while (!_shut)
        {
            var s = New(); try
            {
                if (!from.Equals(IPAddress.Any)) s.Bind(new IPEndPoint(from, 0)); using (var t = new CancellationTokenSource(5000)) await s.ConnectAsync(At.Point, t.Token).ConfigureAwait(false);
                lock (_gate) if (!_shut) { _sock = s; _n = 0; _sending = false; } if (!_shut) { _peer.Reached(this); await Read(s).ConfigureAwait(false); }
            }
            catch (Exception e) when (e is SocketException or OperationCanceledException or ObjectDisposedException) { }
            lock (_gate) if (_sock == s) _sock = null; s.Dispose(); if (!_shut) await Task.Delay(400).ConfigureAwait(false);
        }
    }

    public void Close() { _shut = true; Socket s; lock (_gate) { s = _sock; _sock = null; } if (s != null) { try { s.Shutdown(SocketShutdown.Send); } catch (Exception e) when (e is SocketException or ObjectDisposedException) { } s.Dispose(); } _peer.Lost(this); }

    public void Send(ReadOnlySpan<byte> p)
    {
        Socket s; lock (_gate)
        {
            s = _sock; var n = _n + 2 + p.Length; if (s == null || n > Most) return; if (n > _fill.Length) Array.Resize(ref _fill, Math.Max(n, _fill.Length * 2)); _fill[_n] = (byte)p.Length; _fill[_n + 1] = (byte)(p.Length >> 8); p.CopyTo(_fill.AsSpan(_n + 2)); _n = n; if (_sending) return; _sending = true;
        }
        _ = Pump(s);
    }
    /// <summary>Hands over whatever has gathered, all of it at once, until there is no more.</summary>
    async Task Pump(Socket s)
    {
        byte[] b = null; try
        {
            while (true)
            {
                int n; lock (_gate) { if (_sock != s) return; if (b != null) _spare = b; if (_n == 0) { _sending = false; return; } b = _fill; n = _n; _n = 0; _fill = _spare ?? new byte[8 << 10]; _spare = null; }
                for (var at = 0; at < n;) at += await s.SendAsync(b.AsMemory(at, n - at), SocketFlags.None).ConfigureAwait(false);
            }
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException) { try { s.Dispose(); } catch (SocketException) { } } // the reader sees it too, and does the rest
    }

    async Task Read(Socket s)
    {
        var b = new byte[32 << 10]; var have = 0; while (true)
        {
            var n = await s.ReceiveAsync(b.AsMemory(have), SocketFlags.None).ConfigureAwait(false); if (n == 0) return; have += n; var at = 0;
            while (have - at >= 2) { var len = b[at] | b[at + 1] << 8; if (len is < Keys.Opening or > Link.Mtu) return; /* none of ours */ if (have - at - 2 < len) break; Interlocked.Increment(ref _coming); _peer.Take(At, b.AsSpan(at + 2, len), this); at += 2 + len; while (Volatile.Read(ref _coming) > Unread && !_shut) await Task.Delay(2).ConfigureAwait(false); /* too fast for us: the rest stays in the line, and the sender has to wait */ }
            if (at > 0) { have -= at; Buffer.BlockCopy(b, at, b, 0, have); }
        }
    }
    /// <summary>The worker has dealt with one of our packets.</summary>
    public void Took() => Interlocked.Decrement(ref _coming);
}
