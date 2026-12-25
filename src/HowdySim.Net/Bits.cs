using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Text;

namespace HowdySim.Net;

/// <summary>An address and port as one small value, to compare and look up without making garbage for every packet, and whether TCP or UDP leads there.</summary>
readonly record struct Ep(uint Ip, ushort Port, bool Tcp = false)
{
    public static uint Num(IPAddress a) { Span<byte> b = stackalloc byte[4]; return a.MapToIPv4().TryWriteBytes(b, out _) ? BinaryPrimitives.ReadUInt32BigEndian(b) : 0; }
    public static Ep Of(IPEndPoint e, bool tcp = false) => new(Num(e.Address), (ushort)e.Port, tcp);
    public static Ep Of(SocketAddress a) { var b = a.Buffer.Span; return new(BinaryPrimitives.ReadUInt32BigEndian(b[4..]), BinaryPrimitives.ReadUInt16BigEndian(b[2..])); }
    public static IPAddress Addr(uint ip) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteUInt32BigEndian(b, ip); return new(b); }
    public IPAddress Address => Addr(Ip);
    public IPEndPoint Point => new(Address, Port);
    public SocketAddress Wire => Point.Serialize();
    public override string ToString() => $"{Address}:{Port}";
}

/// <summary>Reads a packet that a stranger wrote. Running over the end sets Bad and gives zeros, it never throws.</summary>
ref struct In(ReadOnlySpan<byte> d)
{
    ReadOnlySpan<byte> _d = d; public bool Bad; public readonly int Left => _d.Length;
    public ReadOnlySpan<byte> Take(int n) { if (Bad || n < 0 || n > _d.Length) { Bad = true; _d = default; return default; } var r = _d[..n]; _d = _d[n..]; return r; }
    public byte U8() { var s = Take(1); return Bad ? (byte)0 : s[0]; }
    public ushort U16() { var s = Take(2); return Bad ? (ushort)0 : BinaryPrimitives.ReadUInt16LittleEndian(s); }
    public uint U32() { var s = Take(4); return Bad ? 0 : BinaryPrimitives.ReadUInt32LittleEndian(s); }
    public ulong U64() { var s = Take(8); return Bad ? 0 : BinaryPrimitives.ReadUInt64LittleEndian(s); }
    public long U48() { long a = U32(); return a | (long)U16() << 32; }
    public string Text(int max) { var s = Take(U8()); return Bad ? "" : Texts.Clean(Encoding.UTF8.GetString(s), max); }
}

ref struct Out(Span<byte> d)
{
    readonly Span<byte> _d = d; public int N; public readonly int Room => _d.Length - N;
    public Span<byte> Take(int n) { var s = _d.Slice(N, n); N += n; return s; }
    public void U8(int v) => _d[N++] = (byte)v;
    public void U16(int v) => BinaryPrimitives.WriteUInt16LittleEndian(Take(2), (ushort)v);
    public void U32(uint v) => BinaryPrimitives.WriteUInt32LittleEndian(Take(4), v);
    public void U64(ulong v) => BinaryPrimitives.WriteUInt64LittleEndian(Take(8), v);
    public void U48(long v) { U32((uint)v); U16((int)(v >> 32)); }
    public void Put(scoped ReadOnlySpan<byte> s) => s.CopyTo(Take(s.Length));
    public void Text(string s, int max) { Span<byte> b = stackalloc byte[256]; var n = Encoding.UTF8.GetBytes(Texts.Clean(s, max), b); U8(n); Put(b[..n]); }
}

static class Texts
{
    /// <summary>A stranger's words, fit to be drawn: no line breaks, nothing invisible that turns the line around, and no longer than this many bytes.</summary>
    public static string Clean(string s, int max)
    {
        var b = new StringBuilder(); var n = 0; foreach (var r in (s ?? "").EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(r) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned) continue;
            if ((n += r.Utf8SequenceLength) > max) break; b.Append(r.ToString());
        }
        return b.ToString().Trim();
    }
}

/// <summary>Stretches of a stream, in order and never touching each other.</summary>
sealed class Ranges
{
    readonly List<(long A, long B)> _r = []; public int Count => _r.Count; public (long A, long B) First => _r[0];
    public void Add(long a, long b)
    {
        if (a >= b) return; int lo = 0, hi = _r.Count; while (lo < hi) { var m = (lo + hi) >> 1; if (_r[m].B < a) lo = m + 1; else hi = m; }
        var j = lo; for (; j < _r.Count && _r[j].A <= b; j++) { a = Math.Min(a, _r[j].A); b = Math.Max(b, _r[j].B); }
        if (j == lo) _r.Insert(lo, (a, b)); else { _r[lo] = (a, b); if (j - lo > 1) _r.RemoveRange(lo + 1, j - lo - 1); }
    }
    /// <summary>Takes away what lies below this point.</summary>
    public void Cut(long to) { var n = 0; while (n < _r.Count && _r[n].B <= to) n++; if (n > 0) _r.RemoveRange(0, n); if (_r.Count > 0 && _r[0].A < to) _r[0] = (to, _r[0].B); }
    public void Clear() => _r.Clear();
}

/// <summary>Which of the last thousand packets came, to throw out copies and to tell the sender.</summary>
sealed class Seen
{
    const int Words = 16, Span = (Words - 1) * 64; readonly ulong[] _w = new ulong[Words]; public long Max { get; private set; } = -1;
    public bool Fresh(long p) => p > Max || p > Max - Span && (_w[p >> 6 & Words - 1] >> (int)(p & 63) & 1) == 0;
    public void Add(long p) { if (p > Max) { if (Max < 0 || (p >> 6) - (Max >> 6) >= Words) Array.Clear(_w); else for (var k = (Max >> 6) + 1; k <= p >> 6; k++) _w[k & Words - 1] = 0; Max = p; } _w[p >> 6 & Words - 1] |= 1ul << (int)(p & 63); }
    /// <summary>The 64 packets that end with this one, the last of them in the top bit.</summary>
    public ulong Before(long hi)
    {
        if (hi < 0) return 0; var lo = hi - 63; ulong W(long k) => k < 0 || k <= (Max >> 6) - Words ? 0 : _w[k & Words - 1];
        var s = (int)(lo & 63); return s == 0 ? W(lo >> 6) : W(lo >> 6) >> s | W((lo >> 6) + 1) << (64 - s);
    }
}

/// <summary>So many per second, with some put by for a rush.</summary>
struct Allowance(double each, double rush)
{
    readonly double _rate = each, _most = rush; double _have = rush, _at = double.NaN;
    public bool Left(double now) { if (_rate <= 0) return true; if (!double.IsNaN(_at)) _have = Math.Min(_most, _have + (now - _at) * _rate); _at = now; return _have > 0; }
    public void Spend(double n) => _have -= n;
    public bool Take(double now) { if (!Left(now) || _have < 1 && _rate > 0) return false; _have -= 1; return true; }
}
