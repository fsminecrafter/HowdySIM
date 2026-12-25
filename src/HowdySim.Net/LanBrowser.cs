using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace HowdySim.Net;

/// <summary>A game on the local network. Players counts the host as well. NeedsCode is a game without a password whose host only lets in those who have the join code.</summary>
public sealed record LanGame(ulong Id, string Name, string Note, int Players, int MaxPlayers, string Version, bool NeedsPassword, bool NeedsCode, double Ms, IPEndPoint At);

/// <summary>
/// The list of games on the local network. It calls out once a second and lists who answers, so a guest never has to be reachable,
/// and a host that is gone drops off the list after a few unanswered calls. Read Games whenever the list is drawn.
/// </summary>
public sealed class LanBrowser : IDisposable
{
    const double Every = 1, Forget = 3.5; sealed class Seen { public LanGame Game; public double At, Ms; }
    volatile LanGame[] _games = []; public IReadOnlyList<LanGame> Games => _games; readonly ConcurrentDictionary<Ep, byte> _also = new(); readonly bool _here; readonly Socket _sock; readonly Thread _t; volatile bool _over;

    /// <summary>With hereOnly it only looks on this computer, for tests.</summary>
    public LanBrowser(bool hereOnly = false)
    {
        _here = hereOnly; _sock = NetPeer.Bind(hereOnly ? IPAddress.Loopback : IPAddress.Any, 0); _sock.EnableBroadcast = true; _t = new(Run) { IsBackground = true, Name = "howdy browser" }; _t.Start();
    }
    /// <summary>Also asks at this address, for places that calling out to everyone does not reach, such as a friend on Tailscale. Only private addresses get an answer.</summary>
    public void Ask(IPEndPoint e) => _also[Ep.Of(e)] = 0;

    void Run()
    {
        var found = new Dictionary<ulong, Seen>(); var asked = new Queue<(ulong Nonce, double At)>(); var next = 0.0; var b = new byte[2048]; var from = new SocketAddress(AddressFamily.InterNetwork); var p = new byte[Keys.ProbeSize];
        try
        {
            while (!_over)
            {
                var now = NetPeer.Now; if (now >= next)
                {
                    next = now + Every; var nonce = BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8)); asked.Enqueue((nonce, now)); while (asked.Count > 4) asked.Dequeue(); Array.Clear(p); var w = Keys.Start(p, Keys.Probe); w.U64(nonce);
                    var to = new List<IPAddress> { IPAddress.Loopback }; if (!_here) to.AddRange(Places.Everyone()); foreach (var a in to) for (var i = 0; i < NetHost.Ports; i++) Call(new(a, NetHost.DefaultPort + i)); foreach (var e in _also.Keys) Call(e.Point);
                    foreach (var k in found.Where(f => now - f.Value.At > Forget).Select(f => f.Key).ToList()) found.Remove(k); Show();
                }
                if (!_sock.Poll(50_000, SelectMode.SelectRead)) continue; int n; try { n = _sock.ReceiveFrom(b, SocketFlags.None, from); } catch (SocketException) { continue; }
                var r = new In(b.AsSpan(0, n)); if (!r.Take(4).SequenceEqual(Keys.Magic) || r.U8() != Keys.Proto || r.U8() != Keys.Answer) continue; var said = r.U64(); var id = r.U64(); int flags = r.U8(), players = r.U8(), most = r.U8(); string name = r.Text(Keys.NameMax), note = r.Text(Keys.NoteMax), version = r.Text(Keys.VersionMax); int port = r.U16(); if (r.Bad || port == 0) continue;
                var sent = double.NaN; foreach (var (o, at) in asked) if (o == said) sent = at; if (double.IsNaN(sent) || !found.ContainsKey(id) && found.Count >= 64) continue; now = NetPeer.Now; var ms = (now - sent) * 1000; // only answers to what we just asked count, so nobody can fill the list from afar
                var closed = (flags & 3) == 0; var me = new IPEndPoint(Ep.Of(from).Address, port); /* the game may be at another port than the one that answers */ if (found.TryGetValue(id, out var s)) { if (!s.Game.At.Equals(me) && now - s.At < 2.5 && (closed || !s.Game.NeedsCode)) continue; /* the same game by another way that is no better */ s.Ms = Math.Min(ms, s.Ms * 0.7 + ms * 0.3); } else found[id] = s = new() { Ms = ms };
                s.At = now; s.Game = new(id, name, note, players, most, version, (flags & 1) != 0, closed, Math.Round(s.Ms, 1), me); Show();
            }
        }
        catch (Exception e) when (e is ObjectDisposedException or SocketException) { }
        finally { _sock.Dispose(); }
        void Call(IPEndPoint e) { try { _sock.SendTo(p, e); } catch (SocketException) { } }
        void Show() => _games = [.. found.Values.Select(f => f.Game).OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.Id)];
    }
    public void Dispose() { _over = true; _t.Join(300); GC.SuppressFinalize(this); }
}
