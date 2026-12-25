using System.Buffers.Binary;
using System.Numerics;

namespace HowdySim.Net;

/// <summary>One channel on its way out: messages laid end to end as a stream of bytes, each with its length in front, kept until the other side has them.</summary>
sealed class SendStream(long credit)
{
    readonly record struct Msg(long Start, byte[] Data, int Len) { public long End => Start + 4 + Len; }
    readonly List<Msg> _q = []; int _head; readonly Ranges _lost = new(), _there = new(); long _written, _sent, _whole;
    /// <summary>How far the other side lets us go, so that a game which is not reading does not fill up its memory.</summary>
    public long Credit = credit; public bool Pending => _lost.Count > 0 || _sent < Math.Min(_written, Credit); public bool Idle => _whole == _written;

    public void Write(byte[] data, int len) { _q.Add(new(_written, data, len)); _written += 4 + len; }

    /// <summary>The next piece to send, lost ones first.</summary>
    public bool Next(int room, out long at, out int len)
    {
        if (_lost.Count > 0) { var (a, b) = _lost.First; at = a; len = (int)Math.Min(room, b - a); _lost.Cut(a + len); return len > 0; }
        at = _sent; len = (int)Math.Min(room, Math.Min(_written, Credit) - _sent); if (len <= 0) return false; _sent += len; return true;
    }

    public void Copy(long at, Span<byte> to)
    {
        int lo = _head, hi = _q.Count - 1; while (lo < hi) { var m = (lo + hi + 1) >> 1; if (_q[m].Start <= at) lo = m; else hi = m - 1; }
        Span<byte> size = stackalloc byte[4]; for (; to.Length > 0; lo++)
        {
            var q = _q[lo]; var k = (int)(at - q.Start); if (k < 4) { BinaryPrimitives.WriteInt32LittleEndian(size, q.Len); var n = Math.Min(4 - k, to.Length); size.Slice(k, n).CopyTo(to); to = to[n..]; at += n; k += n; }
            var m = Math.Min(4 + q.Len - k, to.Length); if (m > 0) { q.Data.AsSpan(k - 4, m).CopyTo(to); to = to[m..]; at += m; }
        }
    }

    /// <summary>This piece arrived. Says how many messages, and how many bytes of them, are now over there from end to end.</summary>
    public (int Messages, long Bytes) There(long a, long b)
    {
        _there.Add(a, b); while (_there.Count > 0 && _there.First.A <= _whole) { _whole = Math.Max(_whole, _there.First.B); _there.Cut(_whole); }
        var n = 0; long bytes = 0; while (_head < _q.Count && _q[_head].End <= _whole) { bytes += _q[_head].Len; _q[_head++] = default; n++; }
        if (_head == _q.Count) { _q.Clear(); _head = 0; if (_q.Capacity > 1024) _q.Capacity = 0; } else if (_head > 256 && _head > _q.Count / 2) { _q.RemoveRange(0, _head); _head = 0; }
        return (n, bytes);
    }
    public void Lost(long a, long b) => _lost.Add(a, b);
}

/// <summary>One channel on its way in. Pieces that come too early wait in a ring no larger than what was allowed, and a message only grows as its bytes really arrive.</summary>
sealed class RecvStream(int window, int most)
{
    public long Next, Credit = window; public readonly int Window = window; byte[] _ring; readonly Ranges _early = new(); readonly byte[] _size = new byte[4]; int _sized; byte[] _part; int _got, _total;
    /// <summary>The transfer under way: how much of how much.</summary>
    public int Got => _sized == 4 ? _got : 0; public int Total => _sized == 4 ? _total : 0;

    /// <summary>False when the other side broke the rules.</summary>
    public bool Put(long at, ReadOnlySpan<byte> d, List<byte[]> done)
    {
        var end = at + d.Length; if (end > Credit) return false; if (end <= Next) return true;
        if (at > Next)
        {
            _ring ??= new byte[Window]; var p = (int)(at % Window); var n = Math.Min(d.Length, Window - p); d[..n].CopyTo(_ring.AsSpan(p)); d[n..].CopyTo(_ring); _early.Add(at, end); return _early.Count <= 4096; // more holes than packets can be on the way
        }
        if (!Feed(d[(int)(Next - at)..], done)) return false; Next = end;
        while (_early.Count > 0 && _early.First.A <= Next)
        {
            var b = _early.First.B; while (Next < b) { var p = (int)(Next % Window); var n = (int)Math.Min(b - Next, Window - p); if (!Feed(_ring.AsSpan(p, n), done)) return false; Next += n; }
            _early.Cut(Next);
        }
        return true;
    }

    bool Feed(ReadOnlySpan<byte> d, List<byte[]> done)
    {
        while (true)
        {
            if (_sized < 4) { if (d.Length == 0) return true; var n = Math.Min(4 - _sized, d.Length); d[..n].CopyTo(_size.AsSpan(_sized)); d = d[n..]; if ((_sized += n) < 4) return true; _total = BinaryPrimitives.ReadInt32LittleEndian(_size); if (_total < 0 || _total > most) return false; _got = 0; _part = []; }
            var m = Math.Min(_total - _got, d.Length); if (_got + m > _part.Length) Array.Resize(ref _part, (int)Math.Min(_total, Math.Max(_got + m, Math.Max(4096L, _part.Length * 2L))));
            d[..m].CopyTo(_part.AsSpan(_got)); _got += m; d = d[m..]; if (_got < _total) return true; done.Add(_part); _part = null; _sized = 0;
        }
    }
}

/// <summary>State that the next one replaces. One is on its way, the newest after it waits, whatever lay between is dropped. What gets lost is sent again only while nothing newer is there, so the last word always arrives.</summary>
sealed class SendNewest
{
    public const int Piece = 1000, Pieces = 64; byte[] _now, _next; int _len, _nextLen; uint _seq; ulong _new, _again, _open;
    public bool Pending => (_new | _again) != 0; static int Count(int len) => Math.Max(1, (len + Piece - 1) / Piece); static ulong All(int n) => n >= 64 ? ulong.MaxValue : (1ul << n) - 1;
    void Begin(byte[] d, int len) { _now = d; _len = len; _seq++; _new = _open = All(Count(len)); _again = 0; _next = null; }
    public void Write(byte[] d, int len) { if (_now == null || _new == 0) Begin(d, len); else { _next = d; _nextLen = len; } }
    public int NextSize { get { var i = BitOperations.TrailingZeroCount(_new != 0 ? _new : _again); return Math.Min(Piece, _len - i * Piece); } }
    public void Next(ref Out w, int channel, out uint seq, out int i)
    {
        i = BitOperations.TrailingZeroCount(_new != 0 ? _new : _again); seq = _seq; var n = Math.Min(Piece, _len - i * Piece); w.U8(channel); w.U32(_seq); w.U16(_len); w.U8(i); w.Put(_now.AsSpan(i * Piece, n));
        _new &= ~(1ul << i); _again &= ~(1ul << i); if (_new == 0 && _next != null) Begin(_next, _nextLen);
    }
    public void There(uint seq, int i) { if (seq != _seq) return; _open &= ~(1ul << i); if (_open == 0) _now = null; }
    public void Lost(uint seq, int i) { if (seq == _seq && (_open >> i & 1) != 0) _again |= 1ul << i; }
}

/// <summary>Puts state together again. Two at a time, since the first piece of one can overtake the last of the one before it.</summary>
sealed class RecvNewest
{
    struct Half { public uint Seq; public byte[] Buf; public int Len; public ulong Need; } readonly Half[] _h = new Half[2]; uint _last;
    static bool After(uint a, uint b) => (int)(a - b) > 0;
    /// <summary>The state, once its last piece is in and nothing newer went before it. Bad when the pieces do not fit together.</summary>
    public byte[] Put(uint seq, int len, int i, ReadOnlySpan<byte> d, out bool bad)
    {
        var n = Math.Max(1, (len + SendNewest.Piece - 1) / SendNewest.Piece); bad = n > SendNewest.Pieces || i >= n || d.Length != Math.Min(SendNewest.Piece, len - i * SendNewest.Piece); if (bad || !After(seq, _last)) return null;
        if (n == 1) { _last = seq; return d.ToArray(); }
        var k = _h[0].Need != 0 && _h[0].Seq == seq ? 0 : _h[1].Need != 0 && _h[1].Seq == seq ? 1 : -1;
        if (k < 0)
        {
            k = _h[0].Need == 0 ? 0 : _h[1].Need == 0 ? 1 : After(_h[1].Seq, _h[0].Seq) ? 0 : 1; ref var o = ref _h[k]; if (o.Need != 0 && !After(seq, o.Seq)) return null;
            if (o.Buf == null || o.Buf.Length < len) o.Buf = new byte[len]; o.Seq = seq; o.Len = len; o.Need = n >= 64 ? ulong.MaxValue : (1ul << n) - 1; // the room of one that never got whole is used again
        }
        ref var h = ref _h[k]; if (h.Len != len) { bad = true; return null; } d.CopyTo(h.Buf.AsSpan(i * SendNewest.Piece)); if ((h.Need &= ~(1ul << i)) != 0) return null;
        var whole = h.Buf.Length == len ? h.Buf : h.Buf.AsSpan(0, len).ToArray(); if (whole == h.Buf) h.Buf = null; _last = seq; for (var j = 0; j < 2; j++) if (_h[j].Need != 0 && !After(_h[j].Seq, seq)) _h[j].Need = 0; return whole;
    }
}
