using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Xml;

namespace HowdySim.Net;

/// <summary>What became of asking the router to let friends in from the internet.</summary>
public enum Door
{
    Shut, Trying,
    /// <summary>The port is open and Public is the address for friends.</summary>
    Open,
    /// <summary>No router spoke up: UPnP is switched off there, or there is none.</summary>
    NoRouter,
    /// <summary>The router answered and will not do it.</summary>
    Refused,
    /// <summary>The router has no address of its own on the internet, so opening its port would help nobody.</summary>
    BehindAnotherNat
}
/// <summary>Detail is for a log or a curious player, Plain.Words(Door) is for everybody.</summary>
public sealed record DoorState(Door Door, IPEndPoint Public = null, string Detail = "");

public sealed class RouterOptions
{
    /// <summary>Seconds to wait for a router to speak up, and how long it keeps the port open if this computer is cut off. The lease is renewed while the game runs.</summary>
    public double Wait = 3; public int LeaseSeconds = 3600;
    /// <summary>Some routers only open ports for good. That is refused unless this is set, since a crash would leave the port open.</summary>
    public bool AllowPermanent;
    /// <summary>For tests: a router of one's own. Everything left null is the real one.</summary>
    public IPEndPoint Ssdp, Pmp; public IPAddress Me;
}

/// <summary>Asks the player's own router for a way in, by NAT-PMP or UPnP, keeps the lease alive and gives it back.</summary>
sealed class Router(RouterOptions o, int port, Carry by = Carry.Udp)
{
    /// <summary>What to let through. The first has to work out; the second, if there is one, is asked for at the same number and may fail.</summary>
    readonly string[] _through = by switch { Carry.Tcp => ["TCP"], Carry.Both => ["UDP", "TCP"], _ => ["UDP"] };
    const string Tag = "HowdySim"; static readonly string[] Kinds = ["urn:schemas-upnp-org:service:WANIPConnection:1", "urn:schemas-upnp-org:service:WANIPConnection:2", "urn:schemas-upnp-org:service:WANPPPConnection:1"];
    public event Action<DoorState> Changed; readonly CancellationTokenSource _stop = new(); Task _work = Task.CompletedTask; Task _closing; Func<Task> _undo; readonly Lock _gate = new();
    readonly HttpClient _http = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(2) }) { Timeout = TimeSpan.FromSeconds(4), MaxResponseContentBufferSize = 256 << 10 };

    /// <summary>Waits for the one before to be done, or it would give back the very port this one has just been given.</summary>
    public void Start(Task before) => _work = Task.Run(async () => { await before.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing); await Run().ConfigureAwait(false); });
    /// <summary>Stops asking and gives the port back.</summary>
    public Task Close() { lock (_gate) return _closing ??= Task.Run(async () => { _stop.Cancel(); try { await _work.ConfigureAwait(false); } catch (Exception e) when (e is OperationCanceledException or IOException) { } await Undo().ConfigureAwait(false); _http.Dispose(); }); }
    async Task Undo() { var u = _undo; _undo = null; if (u != null) try { await u().WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); } catch (Exception) { } } // if the router is gone as well, the lease runs out by itself

    async Task Run()
    {
        DoorState last = null; var fails = 0; while (!_stop.IsCancellationRequested)
        {
            DoorState s; try { s = await Open(_stop.Token).ConfigureAwait(false); } catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; } catch (Exception e) { s = new(Door.NoRouter, Detail: e.Message); }
            if (_stop.IsCancellationRequested) return; if (s.Door != Door.Open && last is { Door: Door.Open } && ++fails < 3) { await Rest(30).ConfigureAwait(false); continue; } // a router that starts anew is back in a minute
            if (s != last) { last = s; Changed?.Invoke(s); } if (s.Door != Door.Open) { await Undo().ConfigureAwait(false); return; } fails = 0; await Rest(Math.Max(1, o.LeaseSeconds / 2.0)).ConfigureAwait(false);
        }
    }
    async Task Rest(double seconds) { try { await Task.Delay(TimeSpan.FromSeconds(seconds), _stop.Token).ConfigureAwait(false); } catch (OperationCanceledException) { } }

    int _mapped; // the outside port we got last time, to ask for the same one again
    async Task<DoorState> Open(CancellationToken stop)
    {
        var homes = o.Me != null ? [(o.Me, o.Pmp?.Address ?? o.Ssdp?.Address ?? o.Me)] : Places.Routers(); if (homes.Count == 0) return new(Door.NoRouter, Detail: "this computer is not behind a router"); DoorState best = null; foreach (var (me, gate) in homes)
        {
            if (o.Me == null || o.Pmp != null) { var a = await ByPmp(me, o.Pmp ?? new(gate, 5351), stop).ConfigureAwait(false); if (a.Door is Door.Open or Door.BehindAnotherNat) return a; best = Better(best, a); }
            if (o.Me == null || o.Ssdp != null) { var a = await ByUpnp(me, gate, stop).ConfigureAwait(false); if (a.Door is Door.Open or Door.BehindAnotherNat) return a; best = Better(best, a); }
        }
        return best ?? new(Door.NoRouter); static DoorState Better(DoorState a, DoorState b) => a is { Door: Door.Refused } ? a : b;
    }
    static DoorState Inner(uint ip) => new(Door.BehindAnotherNat, Detail: $"the router's own address is {Ep.Addr(ip)}");

    // ------------------------------------------------------------------ NAT-PMP, a few bytes each way

    async Task<DoorState> ByPmp(IPAddress me, IPEndPoint gate, CancellationToken stop)
    {
        using var s = new UdpClient(new IPEndPoint(me, 0)); if (OperatingSystem.IsWindows()) s.Client.IOControl(unchecked((int)0x9800000C), [0, 0, 0, 0], null);
        async Task<byte[]> Ask(byte[] q, int size)
        {
            foreach (var wait in new[] { 250, 500 })
            {
                await s.SendAsync(q, gate, stop).ConfigureAwait(false); using var t = CancellationTokenSource.CreateLinkedTokenSource(stop); t.CancelAfter(wait);
                try { while (true) { var r = await s.ReceiveAsync(t.Token).ConfigureAwait(false); if (r.RemoteEndPoint.Equals(gate) && r.Buffer.Length >= size && r.Buffer[0] == 0 && r.Buffer[1] == q[1] + 128) return r.Buffer; } } catch (OperationCanceledException) when (!stop.IsCancellationRequested) { }
            }
            return null;
        }
        static byte[] Map(string what, int inside, int outside, int seconds) { var q = new byte[12]; q[1] = (byte)(what == "TCP" ? 2 : 1); BinaryPrimitives.WriteUInt16BigEndian(q.AsSpan(4), (ushort)inside); BinaryPrimitives.WriteUInt16BigEndian(q.AsSpan(6), (ushort)outside); BinaryPrimitives.WriteInt32BigEndian(q.AsSpan(8), seconds); return q; }
        var a = await Ask([0, 0], 8).ConfigureAwait(false); if (a == null) return new(Door.NoRouter); var code = BinaryPrimitives.ReadUInt16BigEndian(a.AsSpan(2)); if (code != 0 || a.Length < 12) return new(Door.Refused, Detail: $"NAT-PMP error {code}");
        var ip = BinaryPrimitives.ReadUInt32BigEndian(a.AsSpan(8)); if (Places.Private(ip)) return Inner(ip);
        _undo = async () => { using var u = new UdpClient(new IPEndPoint(me, 0)); for (var i = 0; i < 2; i++) foreach (var q in _through) await u.SendAsync(Map(q, port, 0, 0), gate, CancellationToken.None).ConfigureAwait(false); }; // set before asking, so that nothing stays open if we are interrupted
        var m = await Ask(Map(_through[0], port, _mapped > 0 ? _mapped : port, o.LeaseSeconds), 16).ConfigureAwait(false); if (m == null) { await Undo().ConfigureAwait(false); return new(Door.Refused, Detail: "NAT-PMP gave no answer about the port"); } code = BinaryPrimitives.ReadUInt16BigEndian(m.AsSpan(2)); if (code != 0) { _undo = null; return new(Door.Refused, Detail: $"NAT-PMP error {code}"); }
        _mapped = BinaryPrimitives.ReadUInt16BigEndian(m.AsSpan(10)); foreach (var q in _through[1..]) await Ask(Map(q, port, _mapped, o.LeaseSeconds), 16).ConfigureAwait(false); return new(Door.Open, new(Ep.Addr(ip), _mapped), "by NAT-PMP");
    }

    // ------------------------------------------------------------------ UPnP

    async Task<DoorState> ByUpnp(IPAddress me, IPAddress gate, CancellationToken stop)
    {
        using var s = new UdpClient(new IPEndPoint(me, 0)); if (OperatingSystem.IsWindows()) s.Client.IOControl(unchecked((int)0x9800000C), [0, 0, 0, 0], null); var to = o.Ssdp ?? new(IPAddress.Parse("239.255.255.250"), 1900); if (o.Ssdp == null) { s.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, me.GetAddressBytes()); s.Ttl = 2; }
        string[] who = ["urn:schemas-upnp-org:device:InternetGatewayDevice:1", "urn:schemas-upnp-org:device:InternetGatewayDevice:2", .. Kinds[..1], Kinds[2]]; async Task Call() { foreach (var k in who) await s.SendAsync(Encoding.ASCII.GetBytes($"M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 1\r\nST: {k}\r\n\r\n"), to, stop).ConfigureAwait(false); }
        await Call().ConfigureAwait(false); using var t = CancellationTokenSource.CreateLinkedTokenSource(stop); t.CancelAfter(TimeSpan.FromSeconds(o.Wait)); var again = Task.Run(async () => { try { await Task.Delay(700, t.Token).ConfigureAwait(false); await Call().ConfigureAwait(false); } catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException) { } }, CancellationToken.None);
        var seen = new HashSet<Uri>(); DoorState best = null; try
        {
            while (seen.Count < 8)
            {
                UdpReceiveResult r; try { r = await s.ReceiveAsync(t.Token).ConfigureAwait(false); } catch (OperationCanceledException) when (!stop.IsCancellationRequested) { break; }
                var from = r.RemoteEndPoint.Address; if (!from.Equals(gate) && !Places.Near(Ep.Num(from))) continue; var at = Location(r.Buffer); if (at == null || at.Host != from.ToString() || !seen.Add(at)) continue; // only the box that answered is asked further, wherever it would like to send us
                var a = await Try(me, at, stop).ConfigureAwait(false); if (a == null) continue; if (a.Door is Door.Open or Door.BehindAnotherNat) return a; best = a;
            }
        }
        finally { t.Cancel(); await again.ConfigureAwait(false); }
        return best ?? new(Door.NoRouter);
    }
    static Uri Location(byte[] b) { if (b.Length > 4096) return null; foreach (var l in Encoding.Latin1.GetString(b).Split('\n')) if (l.StartsWith("LOCATION:", StringComparison.OrdinalIgnoreCase)) return Uri.TryCreate(l[9..].Trim(), UriKind.Absolute, out var u) && u.Scheme == "http" ? u : null; return null; }

    /// <summary>Null when this box cannot open ports at all.</summary>
    async Task<DoorState> Try(IPAddress me, Uri at, CancellationToken stop)
    {
        List<(string Kind, Uri Control)> services; try { services = Services(await _http.GetStringAsync(at, stop).ConfigureAwait(false), at); } catch (Exception e) when (e is HttpRequestException or XmlException or TaskCanceledException && !stop.IsCancellationRequested) { return null; }
        DoorState best = null; foreach (var (kind, control) in services)
        {
            var (code, said) = await Soap(control, kind, "GetExternalIPAddress", [], stop).ConfigureAwait(false); if (code < 0) continue; var known = said.TryGetValue("NewExternalIPAddress", out var text) && IPAddress.TryParse(text, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork ? Ep.Num(ip) : 0;
            if (known == 0) { best ??= new(Door.Refused, Detail: code != 0 ? $"UPnP error {code} when asked for its address" : "the router has no address on the internet"); continue; } if (Places.Private(known)) return Inner(known);
            var lease = o.LeaseSeconds; for (int i = 0, outside = _mapped > 0 ? _mapped : port; i < 8; i++)
            {
                var ext = outside; _undo = async () => { foreach (var q in _through) await Soap(control, kind, "DeletePortMapping", [("NewRemoteHost", ""), ("NewExternalPort", $"{ext}"), ("NewProtocol", q)], CancellationToken.None).ConfigureAwait(false); };
                Task<(int Code, Dictionary<string, string>)> Add(string q) => Soap(control, kind, "AddPortMapping", [("NewRemoteHost", ""), ("NewExternalPort", $"{ext}"), ("NewProtocol", q), ("NewInternalPort", $"{port}"), ("NewInternalClient", $"{me}"), ("NewEnabled", "1"), ("NewPortMappingDescription", Tag), ("NewLeaseDuration", $"{lease}")], stop); (code, _) = await Add(_through[0]).ConfigureAwait(false);
                if (code == 0) { _mapped = ext; foreach (var q in _through[1..]) await Add(q).ConfigureAwait(false); return new(Door.Open, new(Ep.Addr(known), ext), lease == 0 ? "by UPnP, until it is taken back" : "by UPnP"); }
                if (code < 0) { await Undo().ConfigureAwait(false); break; } _undo = null; // it said no, and the port may be somebody else's, so there is nothing of ours to take back
                if (code == 725 && lease > 0) { if (!o.AllowPermanent) return new(Door.Refused, Detail: "the router only opens ports for good (UPnP error 725)"); lease = 0; continue; }
                if (code is not (718 or 729)) { best = new(Door.Refused, Detail: $"UPnP error {code}"); break; } outside = Random.Shared.Next(20000, 60000); best = new(Door.Refused, Detail: "the port is taken in the router"); // some other computer in the house has this one
            }
            if (best == null) best = new(Door.Refused, Detail: "the router gave no answer about the port");
        }
        return best;
    }

    static XmlReader Xml(string s) => XmlReader.Create(new StringReader(s), new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 512 << 10, IgnoreWhitespace = true, IgnoreComments = true });
    static List<(string, Uri)> Services(string xml, Uri at)
    {
        var l = new List<(string, Uri)>(); string kind = null, path = null, name = ""; using var x = Xml(xml); while (x.Read())
        {
            if (x.NodeType == XmlNodeType.Element) { name = x.LocalName; if (name == "service") kind = path = null; } else if (x.NodeType == XmlNodeType.Text) { if (name == "serviceType") kind = x.Value.Trim(); else if (name == "controlURL") path = x.Value.Trim(); }
            else if (x.NodeType == XmlNodeType.EndElement && x.LocalName == "service" && kind != null && path != null && Array.IndexOf(Kinds, kind) >= 0 && Uri.TryCreate(at, path, out var u) && u.Scheme == "http" && u.Host == at.Host && l.Count < 6) l.Add((kind, u));
        }
        return l;
    }

    /// <summary>One question to the router. 0 is a yes, above 0 the router's own error number, -1 no sensible answer.</summary>
    async Task<(int Code, Dictionary<string, string> Said)> Soap(Uri to, string kind, string what, (string, string)[] args, CancellationToken stop)
    {
        var said = new Dictionary<string, string>(); var b = new StringBuilder($"<?xml version=\"1.0\"?>\r\n<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body><u:{what} xmlns:u=\"{kind}\">"); foreach (var (k, v) in args) b.Append($"<{k}>{v}</{k}>"); b.Append($"</u:{what}></s:Body></s:Envelope>\r\n");
        using var m = new HttpRequestMessage(HttpMethod.Post, to) { Content = new StringContent(b.ToString(), Encoding.UTF8, "text/xml") }; m.Headers.TryAddWithoutValidation("SOAPAction", $"\"{kind}#{what}\""); try
        {
            using var r = await _http.SendAsync(m, stop).ConfigureAwait(false); var text = await r.Content.ReadAsStringAsync(stop).ConfigureAwait(false); var name = ""; if (text.Length > 0) { using var x = Xml(text); while (x.Read()) if (x.NodeType == XmlNodeType.Element) name = x.LocalName; else if (x.NodeType == XmlNodeType.Text) said[name] = x.Value.Trim(); }
            if (r.IsSuccessStatusCode) return (0, said); return (said.TryGetValue("errorCode", out var c) && int.TryParse(c, out var n) && n > 0 ? n : (int)r.StatusCode, said);
        }
        catch (Exception e) when (e is HttpRequestException or XmlException or TaskCanceledException && !stop.IsCancellationRequested) { return (-1, said); }
    }
}
