using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>The newest a guest has said about their hands and feet.</summary>
sealed class Doings
{
    public uint No; public bool Run, Crouch, Surrender, Aim, Fire, FireOff, Point; public byte Fires, Offs, Loads; public float MX, MY, Throttle, Steer, AimDir, AimZ, X, Y, Dir, Nose; public Vector2 AimAt; public int Head, In, Level, Riding, Driving;
    /// <summary>Ticks since it came, and when it came by the clock on the wall.</summary>
    public int Age; public long Came;
}

public sealed partial class Seat
{
    [JsonIgnore] internal Doings Does; /// <summary>How often the triggers and the loading had been pressed when that was last looked at, and how many metres the feet may still make good.</summary>
    [JsonIgnore] internal byte Fired, FiredOff, Loaded; [JsonIgnore] internal float Leeway;
    /// <summary>How often the place a guest gave was not taken over because it was too far off.</summary>
    [JsonIgnore] internal int Strayed;
}

public sealed partial class Hands
{
    byte _fires, _offs, _loads; bool _fire, _off, _load; uint _told;
    /// <summary>
    /// Guest: to be called in every picture, after the keys have been read. Somebody who presses and lets go between two reports has pressed all the same.
    /// Does nothing alone or on the host.
    /// </summary>
    public void Press() { if (W.Courier == null) return; var c = W.Ctl; if (c.Fire && !_fire) _fires++; if (c.FireOff && !_off) _offs++; if (c.Reload && !_load) _loads++; _fire = c.Fire; _off = c.FireOff; _load = c.Reload; }

    internal byte[] Report()
    {
        Deliver(); Press(); var c = W.Ctl; var p = W.Player; var q = new Quill(96); q.Num(++_told); q.Byte((byte)((c.Run ? 1 : 0) | (c.Crouch ? 2 : 0) | (c.Surrender ? 4 : 0) | (c.Aim ? 8 : 0) | (c.Fire ? 16 : 0) | (c.FireOff ? 32 : 0) | (c.Point ? 64 : 0))); q.Byte(_fires); q.Byte(_offs); q.Byte(_loads);
        foreach (var v in (ReadOnlySpan<float>)[c.MX, c.MY, c.Throttle, c.Steer]) q.Byte((byte)(sbyte)MathF.Round(Math.Clamp(v, -1, 1) * 127)); q.Int(c.Head); q.Real(c.AimDir); q.Real(c.AimAt.X); q.Real(c.AimAt.Y); q.Real(c.AimZ);
        q.Real(p.X); q.Real(p.Y); q.Real(p.Dir); q.Int(p.In); q.Int(p.Level); q.Int(p.Riding); q.Int(p.Driving); q.Real(W.An(p.Riding)?.Dir ?? ((uint)p.Driving < (uint)W.Vehicles.Count ? W.Vehicles[p.Driving].Dir : 0)); return q.Span.ToArray();
    }

    internal bool Reported(int body, ReadOnlySpan<byte> m)
    {
        if (W.Courier != null || W.SeatOf(body) is not { } s || W.AtHome(s)) return false; if (s.Left) return true; try
        {
            var e = new Eye(m, 1 << 10); if (m.Length > 200) throw new Garbled("a report that long"); static float R(ref Eye e, float most) => Real(ref e) is var v && MathF.Abs(v) <= most ? v : throw new Garbled("no number"); static float Q(ref Eye e) => (sbyte)e.Byte() / 127f; static int I(ref Eye e, int below) => e.Int() is var v && v >= -1 && v < below ? (int)v : throw new Garbled("nothing has that number");
            var no = (uint)e.Upto(int.MaxValue); var f = e.Byte(); if (f > 127) throw new Garbled("no such key"); var now = Environment.TickCount64;
            var d = new Doings { No = no, Run = (f & 1) != 0, Crouch = (f & 2) != 0, Surrender = (f & 4) != 0, Aim = (f & 8) != 0, Fire = (f & 16) != 0, FireOff = (f & 32) != 0, Point = (f & 64) != 0, Fires = e.Byte(), Offs = e.Byte(), Loads = e.Byte(), MX = Q(ref e), MY = Q(ref e), Throttle = Q(ref e), Steer = Q(ref e), Came = now };
            d.Head = I(ref e, W.People.Count); d.AimDir = R(ref e, 1000); d.AimAt = new(R(ref e, 1e6f), R(ref e, 1e6f)); d.AimZ = R(ref e, 1e4f); d.X = R(ref e, 1e6f); d.Y = R(ref e, 1e6f); d.Dir = R(ref e, 1000); d.In = I(ref e, W.Buildings.Count); d.Level = I(ref e, 16); d.Riding = I(ref e, W.Animals.Count); d.Driving = I(ref e, W.Vehicles.Count); d.Nose = R(ref e, 1000); if (!e.End) throw new Garbled("something is left over");
            // the newest only. Somebody who has come back starts counting afresh, and what they pressed before is forgotten
            var same = s.Does is { } was && was.No - (long)no < 50 && now - was.Came < 2000; if (same && no <= s.Does.No) return true; if (!same) (s.Fired, s.FiredOff, s.Loaded) = (d.Fires, d.Offs, d.Loads); s.Does = d; using var served = W.As(s); if (W.Served == s) W.Follow(d); return true;
        }
        catch (Garbled x) { Nonsense++; LastNonsense = x.Message; return false; }
    }
}

public sealed partial class World
{
    /// <summary>Guest: what the hands and feet do just now, for the host. Once a tick, newest only. Also hands the pages the answers whose time has come.</summary>
    public byte[] Report() => By.Report();
    /// <summary>Host: takes a report in, and puts the body where the guest says it stands if it can have got there. False if no honest game would have sent it.</summary>
    public bool Reported(int body, ReadOnlySpan<byte> report) => By.Reported(body, report);

    /// <summary>At the start of a player's tick: a guest's keys and trigger fingers are what they have last told. Changes nothing for anybody else.</summary>
    void Heed()
    {
        if (_s.Does is not { } d || Live) return; var c = Ctl; if (++d.Age > 15) { /* nothing heard for a second and a half: they let go of everything */ c.MX = c.MY = c.Throttle = c.Steer = 0; c.Run = c.Aim = c.Fire = c.FireOff = c.Reload = c.Surrender = false; return; }
        (c.Run, c.Crouch, c.Surrender, c.Aim, c.Point, c.MX, c.MY, c.Throttle, c.Steer, c.AimDir, c.AimAt, c.AimZ, c.Head) = (d.Run, d.Crouch, d.Surrender, d.Aim, d.Point, d.MX, d.MY, d.Throttle, d.Steer, d.AimDir, d.AimAt, d.AimZ, d.Head);
        bool Pressed(ref byte seen, byte now, ref bool was) { var n = (byte)(now - seen); if (n == 0) return false; seen = n > 4 ? now : (byte)(seen + 1); was = false; _letGo = true; return true; }
        c.Fire = Pressed(ref _s.Fired, d.Fires, ref _wasFire) || d.Fire; c.FireOff = Pressed(ref _s.FiredOff, d.Offs, ref _wasOff) || d.FireOff; c.Reload = _s.Loaded != d.Loads; _s.Loaded = d.Loads;
    }

    /// <summary>One tick's steps of a player whose person the clock moves, by the keys they hold. For a guest it also counts how far they may still be put right.</summary>
    void Lead()
    {
        var p = Player; var from = p.Pos; MovePlayer(Dt, Dt); if (_s.Does == null) return; var top = Fastest(p); _s.Leeway = Math.Clamp(_s.Leeway + top * Dt * 1.15f - Vector2.Distance(from, p.Pos), 0, 0.6f + top * 0.5f);
    }
    float Fastest(Person p) => MathF.Max(MathF.Abs(Pace), SpeedOf(p, true) * (p.Driving >= 0 ? 1.45f : 1.12f));

    /// <summary>
    /// The last bit to where a guest says they stand. The body has already walked by the same keys, so it is not much. It is walked too,
    /// past the same walls and through the same doors, and altogether never faster than anybody can go. Whoever claims to stand elsewhere is left where they are.
    /// </summary>
    internal void Follow(Doings d)
    {
        var p = Player; if (!p.Alive || p.JailUntil > Time || TrainStop >= 0 || _bed != null || _climb != null || _s.Game != null || p.Surrender > 0 || p.Lift > 0 || p.Pose == Pose.Sleep || Planting > 0 || Me.Stay != null || p.Riding != d.Riding || p.Driving != d.Driving) return;
        var a = An(p.Riding); var v = p.Driving >= 0 ? Vehicles[p.Driving] : null; var top = Fastest(p); var to = new Vector2(d.X, d.Y); var gap = Vector2.Distance(p.Pos, to); if (gap > 0.6f + top * 0.6f || p.In == d.In && p.Level != d.Level) { _s.Strayed++; return; }
        if (!d.Aim) p.Dir = Mx.TurnToward(p.Dir, d.Dir, 0.6f); if (gap < 0.02f) return; var step = MathF.Min(gap, _s.Leeway); if (step < 0.01f) return;
        if (v != null) { var at = p.Pos + (to - p.Pos) * (step / gap); if (MathF.Abs(Mx.AngleDiff(v.Dir, d.Nose)) < 0.8f && Hits(v, at.X, at.Y, d.Nose) <= Hits(v, v.X, v.Y, v.Dir)) { p.X = v.X = at.X; p.Y = v.Y = at.Y; v.Dir = d.Nose; _s.Leeway -= step; } return; }
        var inside = p.In; var floor = p.Level; for (var left = step; left > 0.01f; ) { var one = MathF.Min(left, 0.12f); left -= one; var on = to - p.Pos; var l = on.Length(); if (l < 0.01f) break; var was = p.Pos; Slide(p, on / l * MathF.Min(one, l), a != null ? 0.42f : 0.22f, one / top); if (Vector2.Distance(was, p.Pos) < one * 0.2f || p.In != inside || p.Level != floor) break; }
        _s.Leeway = MathF.Max(0, _s.Leeway - step); if (a != null) { if (MathF.Abs(Mx.AngleDiff(a.Dir, d.Nose)) < 0.8f) a.Dir = d.Nose; a.X = p.X; a.Y = p.Y; }
    }
}
