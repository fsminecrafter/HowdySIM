using System.Net;
using System.Security.Cryptography;

namespace HowdySim.Net;

/// <summary>
/// Everything a friend needs in one short line to read out over the phone: where the host is, on up to four addresses, and the secret that lets them in.
/// 0 and O, and 1, I and L count as the same, dashes and blanks do not count, and a slip of one letter or two swapped ones is always noticed.
/// </summary>
public sealed class JoinCode
{
    const string Letters = "0123456789ABCDEFGHJKMNPQRSTVWXYZ"; const int Check = 10; public const int SecretBits = 35;
    // how the common kinds of address are shortened: what they begin with, and how many bits that saves
    static readonly (uint Net, int Bits)[] Short = [(0xC0A80000, 16), (0x0A000000, 8), (0xAC100000, 12), (0x64400000, 10), (0x19000000, 8), (0x1A000000, 8), (0x7F000001, 32), (0, 0)];
    public IReadOnlyList<IPEndPoint> At { get; private init; } public ulong Secret { get; private init; }

    public static ulong NewSecret() { Span<byte> b = stackalloc byte[8]; RandomNumberGenerator.Fill(b); return BitConverter.ToUInt64(b) & (1ul << SecretBits) - 1; }

    /// <summary>The code for these addresses, in groups for the eye. The first address gives the port; only an address on the internet may have another one.</summary>
    public static string Make(IReadOnlyList<IPEndPoint> at, ulong secret)
    {
        if (at.Count is 0 or > 4) throw new ArgumentException("a code holds one to four addresses"); var b = new List<bool>(); void Put(ulong v, int n) { while (n-- > 0) b.Add((v >> n & 1) != 0); }
        var port = at[0].Port; Put(0, 1); /* room for another kind of code one day */ Put((ulong)at.Count - 1, 2); if (port - NetHost.DefaultPort is >= 0 and < 8 and var off) { Put(0, 1); Put((ulong)off, 3); } else { Put(1, 1); Put((ulong)port, 16); }
        foreach (var e in at) { var ip = Ep.Num(e.Address); var k = e.Port != port ? 7 : Array.FindIndex(Short, s => s.Bits == 0 || Places.In(ip, s.Net, s.Bits)); Put((ulong)k, 3); Put(ip & (uint)((1ul << 32 - Short[k].Bits) - 1), 32 - Short[k].Bits); if (k == 7) { Put(e.Port != port ? 1u : 0, 1); if (e.Port != port) Put((ulong)e.Port, 16); } }
        Put(secret & (1ul << SecretBits) - 1, SecretBits); while ((b.Count + Check) % 5 != 0) b.Add(false); Put(Sum(b, b.Count), Check);
        var c = new char[b.Count / 5]; for (var i = 0; i < c.Length; i++) { var v = 0; for (var j = 0; j < 5; j++) v = v << 1 | (b[i * 5 + j] ? 1 : 0); c[i] = Letters[v]; }
        var groups = (c.Length + 4) / 5; var s = new List<string>(); for (int g = 0, i = 0; g < groups; g++) { var n = (c.Length - i + groups - g - 1) / (groups - g); s.Add(new(c, i, n)); i += n; } return string.Join('-', s);
    }

    /// <summary>A remainder of ten bits. It catches every fault that lies within ten bits of itself, so any one letter and any two neighbours.</summary>
    static ulong Sum(List<bool> b, int n) { var r = 0x3FFu; for (var i = 0; i < n; i++) { var top = (r >> 9 & 1) != 0 ^ b[i]; r = r << 1 & 0x3FF; if (top) r ^= 0x233; } return r; }

    /// <summary>Reads what somebody typed. Null when it is no code, with plain words about what is wrong with it.</summary>
    public static JoinCode Read(string text, out string wrong)
    {
        wrong = null; var b = new List<bool>(); foreach (var raw in text ?? "")
        {
            var ch = char.ToUpperInvariant(raw); if (ch is '-' or '_' or '.' or '\u2013' or '\u2014' || char.IsWhiteSpace(ch)) continue; ch = ch switch { 'O' => '0', 'I' or 'L' => '1', 'U' => 'V', _ => ch };
            var v = Letters.IndexOf(ch); if (v < 0) { wrong = $"There is no \"{raw}\" in a join code."; return null; } if (b.Count > 300) { wrong = "That is too long for a join code."; return null; } for (var j = 4; j >= 0; j--) b.Add((v >> j & 1) != 0);
        }
        if (b.Count == 0) { wrong = "Type the join code, or the address of the host."; return null; } if (b.Count < 55) { wrong = "That join code is too short. Is there a part missing?"; return null; }
        var end = b.Count - Check; var at = 0; var ok = true; ulong Get(int n) { if (at + n > end) { ok = false; return 0; } ulong v = 0; while (n-- > 0) v = v << 1 | (b[at++] ? 1u : 0); return v; }
        var sum = Sum(b, end); var said = 0ul; for (var i = end; i < b.Count; i++) said = said << 1 | (b[i] ? 1u : 0); if (sum != said) { wrong = "There is a typing mistake in that join code."; return null; }
        if (Get(1) != 0) { wrong = "That join code is from a newer version of the game."; return null; } var count = (int)Get(2) + 1; var port = Get(1) == 0 ? NetHost.DefaultPort + (int)Get(3) : (int)Get(16); var l = new List<IPEndPoint>();
        for (var i = 0; i < count; i++) { var k = (int)Get(3); var s = Short[k]; var ip = s.Net | (uint)Get(32 - s.Bits); var p = port; if (k == 7 && Get(1) != 0) p = (int)Get(16); if (ip == 0 || p == 0) ok = false; else l.Add(new(Ep.Addr(ip), p)); }
        var secret = Get(SecretBits); while (ok && at < end) if (Get(1) != 0) ok = false; if (!ok || b.Count - Check - at > 0 || l.Count == 0) { wrong = "There is a typing mistake in that join code."; return null; } return new JoinCode { At = l, Secret = secret };
    }
}
