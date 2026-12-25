using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace HowdySim.Net;

public enum PlaceKind { Lan, Vpn, Internet, Here, Other }

/// <summary>An address under which this computer can be reached, with the name of its adapter to show beside it, such as Tailscale.</summary>
public sealed record Place(IPAddress Address, PlaceKind Kind, string Name);

/// <summary>What the computer's own network adapters say about who is near and who is far.</summary>
static class Places
{
    readonly record struct Home(uint Ip, uint Mask, uint Gate, PlaceKind Kind, string Name);
    static readonly string[] Vpns = ["tailscale", "hamachi", "radmin", "zerotier"];
    static readonly Lock Gate = new(); static List<Home> _homes; static double _at;

    public static bool In(uint ip, uint net, int bits) => (ip ^ net) >> 32 - bits == 0;
    /// <summary>Addresses that nobody can reach from the internet: private ones, and those that a provider shares out among many homes.</summary>
    public static bool Private(uint ip) => In(ip, 0x0A000000, 8) || In(ip, 0xAC100000, 12) || In(ip, 0xC0A80000, 16) || In(ip, 0x64400000, 10) || In(ip, 0xA9FE0000, 16) || In(ip, 0x7F000000, 8) || In(ip, 0, 8) || In(ip, 0xC0000000, 24);
    /// <summary>This computer itself, or whatever a program on it passes on.</summary>
    public static bool Here(uint ip) => In(ip, 0x7F000000, 8) || Homes().Exists(h => h.Ip == ip);
    /// <summary>Hamachi and Radmin borrow these from the real internet, but whoever comes from there is in the same private network.</summary>
    static bool Borrowed(uint ip) => In(ip, 0x19000000, 8) || In(ip, 0x1A000000, 8);

    static List<Home> Homes()
    {
        lock (Gate)
        {
            if (_homes != null && NetPeer.Now - _at < 20) return _homes; var l = new List<Home>(); try
            {
                foreach (var a in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (a.OperationalStatus != OperationalStatus.Up || a.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue; var ip = a.GetIPProperties(); uint gate = 0; foreach (var g in ip.GatewayAddresses) if (g.Address.AddressFamily == AddressFamily.InterNetwork && Ep.Num(g.Address) is var n and not 0) gate = n;
                    foreach (var u in ip.UnicastAddresses)
                    {
                        if (u.Address.AddressFamily != AddressFamily.InterNetwork) continue; var me = Ep.Num(u.Address); if (In(me, 0xA9FE0000, 16)) continue; var name = Array.Find(Vpns, v => a.Description.Contains(v, StringComparison.OrdinalIgnoreCase) || a.Name.Contains(v, StringComparison.OrdinalIgnoreCase));
                        l.Add(new(me, Ep.Num(u.IPv4Mask), gate, name != null ? PlaceKind.Vpn : gate != 0 && Private(me) ? PlaceKind.Lan : gate != 0 ? PlaceKind.Internet : PlaceKind.Other, name != null ? char.ToUpperInvariant(name[0]) + name[1..] : a.Name));
                    }
                }
            }
            catch (NetworkInformationException) { }
            _at = NetPeer.Now; return _homes = l;
        }
    }

    /// <summary>Best first: the home network, then the private networks between friends, then the rest.</summary>
    public static List<Place> Mine() => Homes().OrderBy(h => (int)h.Kind).Select(h => new Place(Ep.Addr(h.Ip), h.Kind, h.Name)).ToList();
    public static List<(IPAddress Me, IPAddress Router)> Routers() => Homes().Where(h => h.Kind == PlaceKind.Lan).Select(h => (Ep.Addr(h.Ip), Ep.Addr(h.Gate))).ToList();
    /// <summary>Where to call out to everyone on the networks we are in. The one address for all only goes out on one adapter, so each network gets its own.</summary>
    public static List<IPAddress> Everyone() { var l = new List<IPAddress> { IPAddress.Broadcast }; foreach (var h in Homes()) if (h.Mask is not (0 or uint.MaxValue)) l.Add(Ep.Addr(h.Ip | ~h.Mask)); return l.Distinct().ToList(); }
    /// <summary>May they hear that there is a game here? Whoever is near, and friends on a private network whose adapter does not say who belongs to it, as Tailscale's.</summary>
    public static bool MayAsk(uint ip) => Near(ip) || (Private(ip) || Borrowed(ip)) && !Homes().Exists(h => h.Gate == ip);

    /// <summary>Is this one of us: this computer, or another on the same private network? Not the router, since some of them put their own address on everything they let in from outside.</summary>
    public static bool Near(uint ip)
    {
        if (In(ip, 0x7F000000, 8)) return true; foreach (var h in Homes()) if (ip == h.Ip) return true; else if (ip == h.Gate) return false;
        if (Private(ip) || Borrowed(ip)) foreach (var h in Homes()) if (h.Mask != 0 && ((ip ^ h.Ip) & h.Mask) == 0) return true; return false;
    }
}
