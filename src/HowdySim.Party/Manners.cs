using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using HowdySim.Net;
using HowdySim.Sim;

namespace HowdySim.Party;

/// <summary>Somebody in the game, as the list of players shows them.</summary>
public sealed record Friend
{
    public string Name = "", Place = ""; /// <summary>The delay of their line, there and back. 0 for the host.</summary>
    public int Ms, Body = -1; /// <summary>You is whoever sits at this computer. Coming: still opening the world. Lost: the line is down and we wait for them. Idle: asleep, at an inn or in jail, so that time may run.</summary>
    public bool You, Host, Coming, Lost, Idle;
}

/// <summary>What host and guest say to each other besides the news of the world.</summary>
static class Talks
{
    // channels. Reliable, from the host: news of the world, answers to commands, everything else. From a guest: commands, everything else
    public const int News = 0, Answers = 1, Word = 2, Commands = 0; /* newest only, from a guest */ public const int State = 0; /* big, from the host */ public const int World = 0;
    public enum From : byte { Welcome, Chat, Notice, Roster, Refused } public enum To : byte { Name, Opened, Mend, Chat, Look, Lost }
    public const int MostChat = 200, MostName = 20;

    /// <summary>Host and guest must be the same build, and tell the same things in the same way.</summary>
    public static string Version => $"{Build} {Loom.Schema & 0xFFFFFFFF:x8}"; public static string Build => (typeof(Sim.World).Assembly.GetName().Version ?? new(0, 0)).ToString(3);
    /// <summary>What a player is known by in the world of a host. Only a fingerprint of their key lies in the save, so that nobody can pass for them elsewhere.</summary>
    public static string Mark(ReadOnlySpan<byte> key) => key.Length == 0 ? "" : Convert.ToHexString(SHA256.HashData([.. "howdy seat"u8, .. key]))[..32];
    public static byte[] NewKey() => RandomNumberGenerator.GetBytes(16);

    public static string Words(Why why, string text)
    {
        if (why != Why.WrongVersion) return Plain.Words(why, text); var his = (text ?? "").Split(' ')[0]; return his == "" ? "The host has another version of the game. Both of you need the same one." : his == Build ? $"The host also has version {his}, but not the very same one. Both of you should fetch the game anew." : $"The host has version {his} of the game and you have {Build}. Both of you need the same one.";
    }
    /// <summary>A stranger's words, fit to be drawn on one line.</summary>
    public static string Clean(string s, int most)
    {
        var b = new StringBuilder(); foreach (var r in (s ?? "").EnumerateRunes()) { if (b.Length >= most) break; var c = Rune.GetUnicodeCategory(r); if (c is System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator or System.Globalization.UnicodeCategory.PrivateUse or System.Globalization.UnicodeCategory.OtherNotAssigned or System.Globalization.UnicodeCategory.Surrogate) { if (b.Length > 0 && b[^1] != ' ') b.Append(' '); } else b.Append(r); } return b.ToString().Trim();
    }
    /// <summary>A name for somebody in the world: letters, and what may stand between them.</summary>
    public static string Called(string s, string other) { var t = new string([.. Clean(s, MostName * 2).Where(c => char.IsLetter(c) || c is ' ' or '-' or '\'' or '.')]).Trim(' ', '-', '\'', '.'); if (t.Length > MostName) t = t[..MostName].TrimEnd(); return t == "" ? other : char.ToUpperInvariant(t[0]) + t[1..]; }

    public static byte[] Say(byte what, Action<Quill> more = null) { var q = new Quill(64); q.Byte(what); more?.Invoke(q); return q.Span.ToArray(); }
    public static double Now => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
}

/// <summary>What goes in front of every piece of news: the last report of theirs the host has taken in, and where it had their body at that very moment. Placed: the host has moved the body by itself, and what they say about their place counts for nothing until they have heard of it.</summary>
readonly record struct Verdict(uint Ack, bool Fresh, bool Placed, float X, float Y, int In, int Level)
{
    public byte[] Before(ReadOnlySpan<byte> news)
    {
        var n = Fresh ? 18 : 1; var b = new byte[n + news.Length]; b[0] = (byte)((Fresh ? 1 : 0) | (Placed ? 2 : 0)); if (Fresh) { BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(1), Ack); BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(5), X); BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(9), Y); BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(13), In); b[17] = (byte)Level; } news.CopyTo(b.AsSpan(n)); return b;
    }
    public static Verdict Of(byte[] b, out byte[] news)
    {
        var n = b.Length > 0 && (b[0] & 1) != 0 ? 18 : 1; if (b.Length < n) { news = []; return default; } news = b[n..]; var placed = (b[0] & 2) != 0; return n == 1 ? new() { Placed = placed } : new(BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(1)), true, placed, BinaryPrimitives.ReadSingleLittleEndian(b.AsSpan(5)), BinaryPrimitives.ReadSingleLittleEndian(b.AsSpan(9)), BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(13)), b[17]);
    }
}

/// <summary>So many a second in the long run, and this many at once.</summary>
sealed class Measure(double each, double most) { readonly double _most = most; double _have = most, _at = Talks.Now; public bool Take(double n = 1) { var now = Talks.Now; _have = Math.Min(_most, _have + (now - _at) * each); _at = now; if (_have < n) return false; _have -= n; return true; } }
