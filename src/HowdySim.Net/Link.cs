using System.Buffers.Binary;
using System.Net;
using System.Numerics;
using System.Security.Cryptography;

namespace HowdySim.Net;

/// <summary>
/// One guest on the line, or the host as a guest sees it. Every packet has its own number and is never sent twice; what was in a lost one
/// goes out again in a new one. How much may be under way follows the delay rather than the losses, so that a big transfer
/// fills the line without piling up in the router in front of the small messages, and a wireless network that drops a packet now and then is not taken for a full one.
/// </summary>
sealed class Link
{
    public const int Mtu = 1200, Head = 11, Room = Mtu - Head - 16, Channels = 32, BigChannels = 4, NewestChannels = 64; const int Ring = 4096, Least = 16 * Mtu, Most = 2048 * Mtu, Spare = 32 * Mtu; const uint SmallMask = uint.MaxValue; const ulong BigMask = 0xFul << Channels;
    const int FPing = 1, FAck = 2, FCredit = 3, FClose = 4, FNewest = 5, FStream = 6;
    readonly record struct Part(byte Kind, byte Channel, long A, int N); sealed class Rec { public long Pn = -1; public double At; public int Size; public bool Flying; public readonly List<Part> Parts = new(4); }

    readonly NetPeer _peer; readonly bool _host; readonly AesGcm _tx, _rx; readonly NetLimits _take; public readonly uint Conn; public readonly int Guest; public Ep At; SocketAddress _to;
    public volatile bool Open = true; public bool Dead, Sure; public Why Why; public string Text = ""; public GuestInfo Info; public byte[] Welcome; public UInt128 Random; readonly double _born; double _heard; public double Heard => Volatile.Read(ref _heard);
    readonly SendStream[] _out = new SendStream[Channels + BigChannels]; readonly RecvStream[] _in = new RecvStream[Channels + BigChannels]; readonly SendNewest[] _newOut = new SendNewest[NewestChannels]; readonly RecvNewest[] _newIn = new RecvNewest[NewestChannels]; readonly NetPeer.Latest[] _latest = new NetPeer.Latest[NewestChannels]; readonly NetPeer.Way[] _way = new NetPeer.Way[BigChannels];
    ulong _wait, _waitNew, _credit, _held; readonly List<byte[]> _done = []; int _turn; long _unread; Allowance _messages, _bytes; public long Waiting, BigWaiting;
    public volatile LineState State = LineState.None;

    public Link(NetPeer peer, bool host, uint conn, int guest, Ep at, AesGcm tx, AesGcm rx, NetLimits take, double now)
    {
        _peer = peer; _host = host; Conn = conn; Guest = guest; At = at; _to = at.Tcp ? null : at.Wire; _tx = tx; _rx = rx; _take = take; _born = _heard = _lastSent = _rateAt = _tokensAt = _minAt = now; _messages = new(take.MessagesPerSecond, take.MessagesPerSecond * 5.0); _bytes = new(take.BytesPerSecond, take.BytesPerSecond * 16.0);
    }
    public void Free() { _tx.Dispose(); _rx.Dispose(); }

    // both sides must agree on how far a stream may run ahead before the first word about it; guests get less room, since there are many of them and nobody vouches for them
    static int Window(int id, bool toHost) => id < Channels ? 256 << 10 : toHost ? 512 << 10 : 2 << 20;

    // ------------------------------------------------------------------ what the game wants sent

    public void Write(int channel, byte[] d, int len) { if (!Open) return; (_out[channel] ??= new(Window(channel, !_host))).Write(d, len); Mark(channel); }
    public void WriteNewest(int channel, byte[] d, int len) { if (!Open) return; (_newOut[channel] ??= new()).Write(d, len); _waitNew |= 1ul << channel; }
    public void Greet() { Sure = true; _ping = true; }
    void Mark(int id) { if (_out[id].Pending) _wait |= 1ul << id; else _wait &= ~(1ul << id); }

    /// <summary>The game has read this much, called from its own thread.</summary>
    public void Took(int n) { var v = Interlocked.Add(ref _unread, -n); if (v < _take.Unread && v + n >= _take.Unread) _peer.Wake(); }

    // ------------------------------------------------------------------ packets in

    readonly Seen _seen = new(); double _seenAt, _owedSince; int _owed; long _gotPackets, _gotFrom, _bytesIn, _bytesOut;

    public void Receive(Ep from, ReadOnlySpan<byte> p, double now)
    {
        if (Dead || p.Length < Head + 16) return; long pn = BinaryPrimitives.ReadUInt32LittleEndian(p[5..]) | (long)BinaryPrimitives.ReadUInt16LittleEndian(p[9..]) << 32; if (!_seen.Fresh(pn)) return;
        Span<byte> nonce = stackalloc byte[12]; nonce.Clear(); BinaryPrimitives.WriteInt64LittleEndian(nonce, pn); var n = p.Length - Head - 16; var plain = _peer.Bare.AsSpan(0, n);
        try { _rx.Decrypt(nonce, p.Slice(Head, n), p[(Head + n)..], plain, p[..Head]); } catch (CryptographicException) { return; }
        if (pn > _seen.Max) { _seenAt = now; if (from != At && _host) { At = from; _to = from.Tcp ? null : from.Wire; } } // a router may give a guest a new port in the middle of a game, and so does a TCP line that was dialled anew
        _seen.Add(pn); Volatile.Write(ref _heard, now); _peer.Vouch(now); _gotPackets++; _bytesIn += p.Length; if (!Sure) { Sure = true; if (_host) _peer.Came(this); }
        if (!Open) return; if (!Read(plain, now)) Close(Why.Broken, "", now);
    }

    bool Read(ReadOnlySpan<byte> d, double now)
    {
        var r = new In(d); var owed = false; while (r.Left > 0)
        {
            var kind = r.U8(); if (kind != FAck) owed = true; switch (kind)
            {
                case FPing: break;
                case FAck: if (!Acks(ref r, now)) return false; break;
                case FCredit: { var id = r.U8(); var to = r.U48(); if (r.Bad || id >= _out.Length || _out[id] is not { } s) return false; if (to > s.Credit) { s.Credit = to; Mark(id); } break; }
                case FClose: { var why = (Why)r.U8(); var text = r.Text(Keys.TextMax); if (r.Bad) return false; Text = text; End(why is Why.Left or Why.HostClosed or Why.Kicked or Why.TooSlow or Why.Broken or Why.Lost or Why.Replaced ? why : Why.Broken, false); return true; }
                case FNewest:
                    {
                        int ch = r.U8(); var seq = r.U32(); int len = r.U16(), i = r.U8(); if (r.Bad || ch >= NewestChannels) return false; var n = Math.Min(SendNewest.Piece, len - i * SendNewest.Piece); if (n < 0) return false; var b = r.Take(n); if (r.Bad) return false;
                        var whole = (_newIn[ch] ??= new()).Put(seq, len, i, b, out var bad); if (bad) return false; if (whole != null) _peer.Newest(this, _latest[ch] ??= new() { Link = this, Channel = ch }, whole); break;
                    }
                case FStream:
                    {
                        int id = r.U8(); var at = r.U48(); var b = r.Take(r.U16()); if (r.Bad || id >= _in.Length) return false; var big = id >= Channels; var s = _in[id] ??= new(Window(id, _host), big ? _take.Big : _take.Message);
                        var fine = s.Put(at, b, _done); foreach (var m in _done) { Interlocked.Add(ref _unread, m.Length + 64); _messages.Spend(1); _bytes.Spend(m.Length); _peer.Say(new(big ? NetKind.Big : NetKind.Message, Guest, big ? id - Channels : id, m), this); } _done.Clear(); if (!fine) return false;
                        if (big && s.Total > 0) _peer.Progress(this, _way[id - Channels] ??= new() { Link = this, Channel = id - Channels }, s.Got, s.Total); Extend(id, now); break;
                    }
                default: return false;
            }
            if (r.Bad) return false;
        }
        if (owed && _owed++ == 0) _owedSince = now; return true;
    }

    /// <summary>Lets the other side go on with a channel, unless the game is behind with reading or this sender is over its allowance.</summary>
    void Extend(int id, double now)
    {
        var s = _in[id]; if (s.Next + s.Window - s.Credit < s.Window / 4) return; if (Interlocked.Read(ref _unread) >= _take.Unread || !_messages.Left(now) || !_bytes.Left(now)) { _held |= 1ul << id; return; }
        s.Credit = s.Next + s.Window; _credit |= 1ul << id; _held &= ~(1ul << id);
    }

    // ------------------------------------------------------------------ what arrived and what did not

    readonly Rec[] _ring = new Rec[Ring]; long _pn, _oldest, _top = -1, _round; double _srtt = 0.2, _var = 0.05, _min = double.MaxValue, _minWas = double.MaxValue, _minAt, _lossAt = double.MaxValue, _asked, _lastSent; bool _timed; int _flying, _tries;
    int _window = 32 * Mtu, _peak, _roundGot, _roundLost; double _roundMin = double.MaxValue; bool _slow = true; double _tokens = 16 * Mtu, _tokensAt; double _sentN, _lostN;

    bool Acks(ref In r, double now)
    {
        var top = r.U48(); var delay = r.U16() / 10000.0; int words = r.U8(); if (r.Bad || words > 8 || top >= _pn) return false; var any = false;
        var rec = _ring[top & Ring - 1]; if (rec is { Flying: true } && rec.Pn == top) { var raw = now - rec.At; Rtt(Math.Max(raw - delay, Math.Min(raw, 0.0001)), now); any = true; There(rec); }
        for (var k = 0; k < words; k++) { var bits = r.U64(); if (r.Bad) return false; var lo = top - 1 - 64 * k - 63; for (; bits != 0; bits &= bits - 1) { var pn = lo + BitOperations.TrailingZeroCount(bits); if (pn < _oldest) continue; rec = _ring[pn & Ring - 1]; if (rec is { Flying: true } && rec.Pn == pn) { any = true; There(rec); } } }
        if (top > _top) _top = top; if (any) { _tries = 0; _asked = now; } if (top >= _round) Steer(now); return true;
    }

    void Rtt(double s, double now)
    {
        if (!_timed) { _srtt = s; _var = s / 2; _timed = true; } else { _var = _var * 0.75 + Math.Abs(_srtt - s) * 0.25; _srtt = _srtt * 0.875 + s * 0.125; }
        if (now - _minAt > 15) { _minWas = _min; _min = s; _minAt = now; } _min = Math.Min(_min, s); _roundMin = Math.Min(_roundMin, s); // the shortest way of the last half minute, since the way may change
        if (!_slow) return; _last[_lastN++ & 7] = s; if (_lastN < 8) return; var floor = Math.Min(_min, _minWas); var low = _last.Min(); if (low - floor <= Math.Max(0.03, floor / 4)) return;
        _slow = false; _window = Math.Clamp((int)(_flying * floor / low), Least, Most); Round(); // still doubling, and packets begin to queue: stop here, before the queue in the router is full and everybody else waits in it
    }
    readonly double[] _last = new double[8]; int _lastN;

    void There(Rec r)
    {
        r.Flying = false; _flying -= r.Size; _roundGot += r.Size; foreach (var p in r.Parts) if (p.Kind == FStream)
        {
            var (n, bytes) = _out[p.Channel].There(p.A, p.A + p.N); if (n == 0) continue; if (p.Channel < Channels) Interlocked.Add(ref Waiting, -bytes - 64L * n); else { Interlocked.Add(ref BigWaiting, -bytes); while (n-- > 0) _peer.Say(new(NetKind.Delivered, Guest, p.Channel - Channels)); }
        }
        else if (p.Kind == FNewest) _newOut[p.Channel].There((uint)p.A, p.N);
    }

    void Gone(Rec r, bool full)
    {
        r.Flying = false; _flying -= r.Size; _lostN++; if (full) _roundLost += r.Size; foreach (var p in r.Parts) switch (p.Kind)
        {
            case FStream: _out[p.Channel].Lost(p.A, p.A + p.N); _wait |= 1ul << p.Channel; break;
            case FNewest: _newOut[p.Channel].Lost((uint)p.A, p.N); if (_newOut[p.Channel].Pending) _waitNew |= 1ul << p.Channel; break;
            case FCredit: _credit |= 1ul << p.Channel; break;
        }
    }

    /// <summary>Gives up packets that later ones have overtaken by more than the usual wobble.</summary>
    void Losses(double now)
    {
        while (_oldest < _pn && !(_ring[_oldest & Ring - 1] is { Flying: true } o && o.Pn == _oldest)) _oldest++;
        _lossAt = double.MaxValue; var late = _srtt + Math.Max(_srtt / 8, Math.Max(4 * _var, 0.01)); for (var p = _oldest; p < _top; p++) { var r = _ring[p & Ring - 1]; if (r is not { Flying: true } || r.Pn != p) continue; if (now - r.At < late) { _lossAt = r.At + late; break; } Gone(r, true); }
        if (_flying <= 0 || now < AskAt) return; // nothing at all came back: send the oldest again, less and less often
        var again = 0; for (var p = _oldest; p < _pn && again < 2; p++) if (_ring[p & Ring - 1] is { Flying: true } r && r.Pn == p) { Gone(r, false); again++; } _tries++; _asked = now; _ping = true;
    }
    double AskAt => _asked + Math.Min(2, (_srtt + Math.Max(4 * _var, 0.02) + 0.03) * (1 << Math.Min(_tries, 6)));

    /// <summary>Once per round trip: more under way, or less?</summary>
    void Steer(double now)
    {
        var all = _roundGot + _roundLost; if (all > 0)
        {
            var loss = (double)_roundLost / all; var floor = Math.Min(_min, _minWas); var queue = _roundMin == double.MaxValue ? 0 : _roundMin - floor;
            var limit = Math.Max(0.03, floor / 4); var sure = loss - 2 * Math.Sqrt(loss * (1 - loss) * Mtu / all); // what is left of it when bad luck is taken off: on a wireless network a few in thirty get lost by chance
            if (sure > 0.08) { _window = (int)(_window * 0.7); _slow = false; }
            else if (queue > limit) { _window = Math.Clamp((int)(1.1 * _roundGot * floor / _roundMin), _window / 2, _window * 9 / 10); _slow = false; }
            else if (_peak > _window * 0.7) _window += _slow ? _window : Math.Max(2 * Mtu, queue < limit / 4 ? _window / 5 : loss < 0.02 ? _window / 10 : 0);
            _window = Math.Clamp(_window, Least, Most);
        }
        Round();
    }
    void Round() { _roundGot = _roundLost = 0; _peak = _flying; _roundMin = double.MaxValue; _round = _pn; }

    // ------------------------------------------------------------------ packets out

    bool _ping; int _byes; double _byeAt, _rateAt; double _inRate, _outRate; long _inWas, _outWas;

    /// <summary>Sends what may go now. Gives the time at which there will be something to do again.</summary>
    public double Tick(double now)
    {
        if (!Open)
        {
            if (Dead) return now; if (now >= _byeAt) { if (_byes-- <= 0) { Dead = true; return now; } Bye(now); _byeAt = now + 0.04; } return _byeAt;
        }
        if (now - _heard > _peer.Timeout) { End(Why.Lost, false); return now; }
        if (!Sure && now - _born > 5) { Open = false; Dead = true; return now; } // knocked and never came in
        if (_held != 0) for (var m = _held; m != 0; m &= m - 1) Extend(BitOperations.TrailingZeroCount(m), now);
        if (now - _lastSent >= 1) _ping = true; Losses(now);
        var rate = (_slow ? 2.0 : 1.25) * _window / Math.Max(_srtt, 0.001); _tokens = Math.Min(Math.Max(16 * Mtu, rate * 0.02), _tokens + (now - _tokensAt) * rate); _tokensAt = now;
        for (var n = 0; n < 4096; n++)
        {
            var room = _pn - _oldest < Ring - 1; var small = room && _flying < _window + Spare && (_ping || _credit != 0 || (_wait & SmallMask) != 0 || _waitNew != 0); var big = room && _flying < _window && _tokens > 0 && (_wait & BigMask) != 0;
            if (!small && !big && !(_owed > 0 && (_owed >= 4 || now - _owedSince >= 0.02))) break; if (!Packet(now, small, big, big && (n & 3) == 3)) break;
        }
        Rates(now); var next = Math.Min(now + (_held != 0 ? 0.05 : 0.25), _lastSent + 1); if (_owed > 0) next = Math.Min(next, _owedSince + 0.02); if (_flying > 0) next = Math.Min(next, Math.Min(_lossAt, AskAt)); if ((_wait & BigMask) != 0 && _flying < _window) next = Math.Min(next, now + 0.001); return next;
    }

    bool Packet(double now, bool small, bool big, bool bigFirst)
    {
        var w = new Out(_peer.Bare.AsSpan(0, Room)); var r = small || big ? _ring[_pn & Ring - 1] ??= new() : null; r?.Parts.Clear();
        if (_owed > 0) Ack(ref w, now); if (bigFirst) Streams(ref w, r, BigMask);
        if (small)
        {
            for (; _credit != 0 && w.Room >= 8; _credit &= _credit - 1) { var id = BitOperations.TrailingZeroCount(_credit); w.U8(FCredit); w.U8(id); w.U48(_in[id].Credit); r.Parts.Add(new(FCredit, (byte)id, 0, 0)); }
            Streams(ref w, r, SmallMask); Newests(ref w, r); if (_ping && r.Parts.Count == 0 && w.Room > 0) { w.U8(FPing); r.Parts.Add(new(FPing, 0, 0, 0)); }
        }
        if (big && !bigFirst) Streams(ref w, r, BigMask); if (w.N == 0) return false; var size = Seal(w.N); if (r == null || r.Parts.Count == 0) return true;
        if (_flying == 0) _asked = now; r.Pn = _pn - 1; r.At = now; r.Size = size; r.Flying = true; _flying += size; _peak = Math.Max(_peak, _flying); _sentN++; _lastSent = now; _ping = false; if (big) _tokens -= size; return true;
    }

    void Streams(ref Out w, Rec r, ulong which)
    {
        for (var k = 0; k < Channels && w.Room > 32 && (_wait & which) != 0; k++)
        {
            var m = _wait & which; var hi = m & ~0ul << (_turn & 31); if (which == BigMask) hi = m; var id = BitOperations.TrailingZeroCount(hi != 0 ? hi : m); var s = _out[id]; // each channel in its turn, so that a busy one does not shut out the rest
            while (w.Room > 32 && s.Pending) { if (!s.Next(w.Room - 10, out var at, out var len)) break; w.U8(FStream); w.U8(id); w.U48(at); w.U16(len); s.Copy(at, w.Take(len)); r.Parts.Add(new(FStream, (byte)id, at, len)); } Mark(id); if (which != BigMask) _turn = id + 1;
        }
    }

    void Newests(ref Out w, Rec r)
    {
        for (var m = _waitNew; m != 0; m &= m - 1)
        {
            var ch = BitOperations.TrailingZeroCount(m); var s = _newOut[ch]; while (s.Pending && w.Room >= 9 + s.NextSize) { w.U8(FNewest); s.Next(ref w, ch, out var seq, out var i); r.Parts.Add(new(FNewest, (byte)ch, seq, i)); } if (!s.Pending) _waitNew &= ~(1ul << ch);
        }
    }

    void Ack(ref Out w, double now)
    {
        var top = _seen.Max; w.U8(FAck); w.U48(top); w.U16((int)Math.Min(65535, (now - _seenAt) * 10000)); Span<ulong> b = stackalloc ulong[8]; var n = 0; for (var k = 0; k < 8; k++) if ((b[k] = _seen.Before(top - 1 - 64 * k)) != 0) n = k + 1;
        w.U8(n); for (var k = 0; k < n; k++) w.U64(b[k]); _owed = 0;
    }

    int Seal(int n)
    {
        var p = _peer.Sealed.AsSpan(0, Head + n + 16); p[0] = Keys.Data; BinaryPrimitives.WriteUInt32LittleEndian(p[1..], Conn); BinaryPrimitives.WriteUInt32LittleEndian(p[5..], (uint)_pn); BinaryPrimitives.WriteUInt16LittleEndian(p[9..], (ushort)(_pn >> 32));
        Span<byte> nonce = stackalloc byte[12]; nonce.Clear(); BinaryPrimitives.WriteInt64LittleEndian(nonce, _pn++); _tx.Encrypt(nonce, _peer.Bare.AsSpan(0, n), p.Slice(Head, n), p[(Head + n)..], p[..Head]); _peer.Raw(p, At, _to); _bytesOut += p.Length; return p.Length;
    }

    internal string Inside => $"window {_window / Mtu} packets, {(_slow ? "still finding out" : "steady")}, under way {_flying / Mtu}, shortest {Math.Min(_min, _minWas) * 1000:0} ms, now {_srtt * 1000:0} ± {_var * 1000:0} ms, sent {_pn}";
    /// <summary>For tests: anything at all, under a good key, as a guest with a doctored game could send it.</summary>
    internal void Blurt(ReadOnlySpan<byte> d) { d.CopyTo(_peer.Bare); Seal(d.Length); }

    /// <summary>Hangs up, and says so a few times, since a goodbye can get lost as well.</summary>
    public void Close(Why why, string text, double now) { if (!Open) return; Text = text; End(why, true); _byes = 3; _byeAt = now; }
    void Bye(double now) { var w = new Out(_peer.Bare.AsSpan(0, Room)); w.U8(FClose); w.U8((int)Why); w.Text(Text, Keys.TextMax); Seal(w.N); }
    void End(Why why, bool told) { if (!Open) return; Open = false; Why = why; if (!told) Dead = true; _peer.Went(this); }

    void Rates(double now)
    {
        var dt = now - _rateAt; if (dt < 0.5) return; _rateAt = now; _inRate += ((_bytesIn - _inWas) / dt - _inRate) * 0.6; _outRate += ((_bytesOut - _outWas) / dt - _outRate) * 0.6; _inWas = _bytesIn; _outWas = _bytesOut;
        if (_seen.Max - _gotFrom > 20) { _sentN += _seen.Max - _gotFrom; _lostN += _seen.Max - _gotFrom - _gotPackets; _gotFrom = _seen.Max; _gotPackets = 0; } // a gap in the numbers is a packet that never came, or one that is late and evens this out next time
        State = new(_srtt * 1000, _var * 1000, _inRate, _outRate, _sentN > 0 ? Math.Clamp(_lostN / _sentN, 0, 1) : 0, Interlocked.Read(ref Waiting), Interlocked.Read(ref BigWaiting)); _sentN *= 0.85; _lostN *= 0.85;
    }
}
