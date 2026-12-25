using System.Globalization;

namespace HowdySim.Net;

/// <summary>Takes apart what people type or paste as an address: a name or a number, with or without a port, perhaps with udp:// in front.</summary>
public static class Typed
{
    /// <summary>False when it is no address, with plain words about what is wrong with it. The port is 0 when there was none.</summary>
    public static bool Read(string s, out string name, out int port, out string wrong)
    {
        name = ""; port = 0; wrong = null; s = (s ?? "").Trim(); var k = s.IndexOf("://", StringComparison.Ordinal); if (k >= 0) s = s[(k + 3)..]; s = s.TrimEnd('/', '.', ' '); if (s == "") { wrong = "Type the address of the host."; return false; }
        k = s.LastIndexOf(':'); if (k >= 0)
        {
            if (s.IndexOf(':') != k) { wrong = "Addresses of the kind with several colons (IPv6) do not work yet. Ask for the other one, with dots."; return false; }
            if (!int.TryParse(s[(k + 1)..].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out port) || port is < 1 or > 65535) { port = 0; wrong = "The port after the colon must be a number from 1 to 65535."; return false; } s = s[..k].Trim();
        }
        if (s == "" || s.Length > 253 || s.Any(c => !char.IsLetterOrDigit(c) && c is not ('.' or '-' or '_'))) { wrong = $"\"{Texts.Clean(s, 60)}\" is no address."; return false; } name = s; return true;
    }
}
