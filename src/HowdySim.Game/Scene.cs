using System.Numerics;
using System.Runtime.InteropServices;
using Brutal.VulkanApi;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>
/// Decides what is in the picture: looks at the simulated world around the camera, places every visible thing, lights
/// the lamps, and turns any building that stands between the camera and the player into a blank see-through shell.
/// </summary>
public sealed partial class Scene
{
    struct Bit { public Vector3 P, V; public float R, GR, Life, T, Grav, Glow, Spin, Stretch, Floor; public Vector4 C; public float Kind; }
    struct Stain { public Vector3 P; public float R, T; public Vector4 C; }
    sealed class Tile { public List<(int m, Inst i)> Solid = new(), Litter = new(); public List<Puff> Marks = new(); public Task<Tile> Job; public bool Stale; public long Built = -1; public float MinZ, MaxZ; public bool Wet; }

    readonly Renderer _r; readonly Models _m; readonly Figures _f; readonly Houses _h; readonly Glyphs _t; World _w; readonly Wreck _wreck; public Wreck Wreck => _wreck;
    public readonly View View = new(); readonly Dictionary<(int x, int y), Tile> _tiles = new(); readonly List<Vector2> _vis = new(), _wet = new();
    readonly Dictionary<int, Seen> _people = new(), _beasts = new(), _carts = new(); readonly Dictionary<int, float> _fade = new(); readonly Dictionary<int, (Model m, int key)> _signs = new(); readonly Dictionary<int, float[]> _lampDir = new();
    readonly List<Bit> _bits = new(); readonly List<Stain> _stains = new(); readonly Random _x = new(5); float[] _railZ; readonly List<(Vector3 p, float dir, int id)> _poles = new();
    public float T, Shake, Zoom = 15, ZoomTo = 15, Yaw = -MathF.PI / 4, YawTo = -MathF.PI / 4, FlashT, NightK; public long Frame; public Vector3 Focus; public bool Free; public Vector2 FreeAt; int _sweep; float _leaf, _green, _hour;
    /// <summary>Close to and face on, for hats and haircuts.</summary>
    public bool Glass, TryShorn; public float GlassTurn; public Look? Trying; float _gl; public Building Placing; public bool PlacingOk; public int Hover = -1; public readonly List<(Fxk kind, Vector3 at, float a, float b, int id)> Heard = new();

    /// <summary>Breaths drawn since the sound was last made.</summary>
    public readonly List<(Vector2 At, float K, bool In, float Pitch)> Gasps = new();
    public Scene(Renderer r, Models m, Glyphs t) { _r = r; _m = m; _t = t; _f = new Figures(r, m); _f.Gasp = (p, k, into) => { if (Gasps.Count < 12 && Zoom < 30) Gasps.Add((p.Pos, k, into, p.Female ? 1.18f : p.Id % 5 * 0.03f + 0.92f)); }; _h = new Houses(r, t); _wreck = new Wreck(m.Units); _f.Rubble = (at, v) => _wreck.Load(_r, at, v); }

    /// <summary>Lets go of a world that is about to be put away, so that its memory can be used for the next one.</summary>
    public void Rest() { _h.Forget(); _w = null; }
    /// <summary>A test that cannot wait three quarters of a minute.</summary>
    public bool Haste;
    public string Hoard() => $"{_h.Kept}, {_signs.Count} signs, {_tiles.Count} squares of country with {_tiles.Values.Sum(t => t.Solid.Count + t.Litter.Count)} things on them";
    public void Load(World w)
    {
        _w = w; _h.Forget(); ForgetSpans(); ForgetTracks(); _early = 3; foreach (var s in _signs.Values) _r.Free(s.m); _signs.Clear(); _people.Clear(); _beasts.Clear(); _carts.Clear(); _fade.Clear(); _look.Clear(); _door.Clear(); _left = -1; _bits.Clear(); _stains.Clear(); _lampDir.Clear(); w.Fx.Clear(); _wreck.Load(w); var lying = w.Rubble.Select(s => (int)s.B).ToHashSet(); foreach (var b in w.Buildings) if (b.Harm != null) _h.Know(b, b.Harm.Heap <= 0 || lying.Contains(b.Id));
        _tiles.Clear(); Rails(); var p = w.Player; if (p != null) Focus = new(p.X, p.Y, w.StandHeight(p.X, p.Y, p.In, p.Level)); _r.LoadGround(w, Focus);
    }
    /// <summary>What the scene knows about one square of ground, worked out the first time it comes into the picture.</summary>
    Tile TileOf(int tx, int ty)
    {
        if (_tiles.TryGetValue((tx, ty), out var t)) return t; t = new Tile { MinZ = 1e9f, MaxZ = -1e9f }; var c = _w.PatchOf(World.Idx(tx * 64, ty * 64)).C; for (var y = 0; y < 64; y += 2) for (var x = 0; x < 64; x += 2) { var h = c[y * 64 + x].H; t.MinZ = MathF.Min(t.MinZ, h); t.MaxZ = MathF.Max(t.MaxZ, h); } t.Wet = t.MinZ < World.WaterZ + 0.6f; return _tiles[(tx, ty)] = t;
    }

    /// <summary>The track runs level where the ground dips, so the line crosses water and gullies on a trestle.</summary>
    void Rails()
    {
        _poles.Clear(); _poleAt.Clear(); if (_w.RailX.Count < 2 || _w.RailH.Count > 1) { _railZ = []; return; } var n = (int)(_w.RailLen / 2) + 1; var g = new float[n]; for (var i = 0; i < n; i++) { var p = _w.RailAt(i * 2).p; g[i] = _w.HeightAt(Math.Clamp(p.X, 1, World.S - 2), Math.Clamp(p.Y, 1, World.S - 2)); } _railZ = new float[n];
        for (var i = 0; i < n; i++) { var s = 0f; var c = 0; for (var j = -9; j <= 9; j++) if (i + j >= 0 && i + j < n) { s += MathF.Max(g[i + j], 0.8f); c++; } _railZ[i] = MathF.Max(s / c, g[i] + 0.05f); }
        for (var s = 12f; s < _w.RailLen; s += 38) { var (p, d) = _w.RailAt(s); var q = p + new Vector2(MathF.Sin(d), -MathF.Cos(d)) * 5.2f; if (q.X < 3 || q.Y < 3 || q.X > World.S - 3 || q.Y > World.S - 3) continue; var ok = _w.BuildingAt(q.X, q.Y, 2) == null && _w.WaterD[World.Idx(q.X, q.Y)] == 0; _poles.Add((new(q.X, q.Y, _w.HeightAt(q.X, q.Y)), d, ok ? 1 + (int)((s - 12) / 38 + 0.5f) : 0)); }
    }
    float RailZ(float s) { if (_railZ.Length == 0) return _w.RailH.Count > 1 ? _w.RailTop(s) + 0.05f : 0; var f = Math.Clamp(s / 2, 0, _railZ.Length - 1.001f); var i = (int)f; return Mx.Lerp(_railZ[i], _railZ[Math.Min(i + 1, _railZ.Length - 1)], f - i); }

    static Matrix4x4 Place(float x, float y, float z, float yaw = 0, float s = 1) => Matrix4x4.CreateScale(s) * Matrix4x4.CreateRotationZ(yaw) * Matrix4x4.CreateTranslation(x, y, z);
    static Matrix4x4 Place(float x, float y, float z, float yaw, Vector3 s) => Matrix4x4.CreateScale(s) * Matrix4x4.CreateRotationZ(yaw) * Matrix4x4.CreateTranslation(x, y, z);

    // ------------------------------------------------------------------ one frame

    /// <summary>Milliseconds the last picture spent on ground, trees, buildings, street, folk and sparks.</summary>
    public readonly double[] Took = new double[6]; public int Rebuilt => _h.Built;
    /// <param name="alpha">how far we are between the last two ticks</param>
    public void Build(float dt, float alpha, float speed)
    {
        _alpha = alpha; Frame++; T += dt; _r.Clear(); var w = _w; var me = w.Player; _hour = w.Away ? 10.2f : (float)((w.Time + (alpha - 1) * World.Dt) / 60 % 24); NightK = 1 - Mx.Smooth(5.2f, 6.9f, _hour) * (1 - Mx.Smooth(18.6f, 20.4f, _hour)); _f.T = T; _f.Moment = w.Time + (alpha - 1) * World.Dt; _f.Watched = me; _f.NightK = NightK;
        Zoom = Mx.Lerp(Zoom, ZoomTo, 1 - MathF.Exp(-dt * 9)); Yaw += Mx.AngleDiff(Yaw, YawTo) * (1 - MathF.Exp(-dt * 8)); Shake = MathF.Max(0, Shake - dt * 2.2f); FlashT = MathF.Max(0, FlashT - dt * 3.5f);
        _speed = speed; _f.Dt = dt * MathF.Max(1, speed); if (speed <= 0) _f.Dt = 0; var mine = Own(me, alpha, dt); Follow(me, mine, dt, dt * speed); _gl = Mx.Lerp(_gl, Glass ? 1 : 0, 1 - MathF.Exp(-dt * 6)); if (_gl < 0.004f) _gl = 0; var v = View; v.HalfH = Mx.Lerp(Zoom, 1.32f, _gl); v.Yaw = Yaw; v.Pitch = Mx.Lerp(Mx.Lerp(0.66f, 0.80f, Mx.Sat((Zoom - 10) / 50)), 0.33f, _gl); v.Near = _gl == 0 ? v.Range : MathF.Min(v.Range, 1.05f + (1 - _gl) * 60); if (_gl > 0) _f.Dt = MathF.Max(_f.Dt, dt); v.Aspect = _r.G.SwapWidth / (float)Math.Max(1, _r.G.SwapHeight); v.W = _r.G.SwapWidth; v.H = _r.G.SwapHeight; v.Solve();
        v.Focus = Focus + (Shake > 0 ? v.Right * (MathF.Sin(T * 61) * Shake * 0.25f) + v.Up * (MathF.Cos(T * 47) * Shake * 0.2f) : default) + (_gl > 0 ? v.Right * (v.HalfH * v.Aspect * 0.36f * _gl) + new Vector3(0, 0, 0.06f * _gl) : default); if (_gl > 0) { var lit = NightK * 0.9f + (me.In >= 0 ? 0.45f : 0.12f); _r.Light(new Vector3(mine.X, mine.Y, mine.Z + 1.9f) - new Vector3(MathF.Cos(Yaw), MathF.Sin(Yaw), 0) * 1.5f + v.Right * 0.5f, 4.5f, new Vector3(1, 0.90f, 0.76f) * lit * _gl, -1); } _f.Far = Zoom > 34;
        var c = System.Diagnostics.Stopwatch.GetTimestamp(); void Lap(int i) { var n = System.Diagnostics.Stopwatch.GetTimestamp(); Took[i] = (n - c) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; c = n; } SkyAndSun(me, mine); Ground(dt); Lap(0); Trees(); Lap(1); Buildings(dt, me, mine); Lap(2); Newtowns(); Lines(); Crossings(); Crops(); Street(); Lap(3); foreach (var fx in w.Fx) Happen(fx); w.Fx.Clear(); Folk(dt, alpha, me); Lap(4); Tracks(dt); Pieces(dt * speed, dt); Wildfire(dt); Gales(); Lap(5);
        if (Laying != null) Chain(); if (Placing != null) Blueprint(); if (Fitting != null) Sketch(); else if (_piece != null) { _r.Free(_piece); _piece = null; _pieceOf = default; }
    }
    public void Paint(CommandBuffer cmd, Action<CommandBuffer> ui) => _r.Draw(cmd, _w, View, _vis, _wet, ui);

    float _alpha, _speed, _camZ; Vector2 _slack, _lead, _was; bool _wasFree = true;

    /// <summary>
    /// The camera sits on the player exactly, so nothing on the screen can shiver against them. All the easing is in two
    /// slow offsets: one leans ahead when moving fast or aiming, the other hides the step when somebody is moved at a stroke.
    /// </summary>
    void Follow(Person me, Seen mine, float dt, float gone)
    {
        if (Free) { var to = new Vector3(FreeAt, _w.HeightAt(FreeAt.X, FreeAt.Y)); Focus = Vector3.Distance(Focus, to) > 30 ? to : Vector3.Lerp(Focus, to, 1 - MathF.Exp(-dt * 10)); _wasFree = true; return; }
        var at = new Vector2(mine.X, mine.Y); var z = mine.Z + 0.9f; if (_wasFree) { _wasFree = false; _slack = new Vector2(Focus.X, Focus.Y) - at; if (_slack.Length() > 60) _slack = default; _lead = default; _camZ = z; _was = at; }
        var jump = at - _was - _w.Vel * gone; _was = at; if (jump.Length() > 30) { _slack = _lead = default; _camZ = z; } else if (jump.Length() > 0.6f + gone * 2) _slack -= jump; _slack *= MathF.Exp(-dt * 6);
        var want = _w.Vel * (me.Riding >= 0 || me.Driving >= 0 ? 0.30f : 0.12f); if (_w.Ctl.Aim) { var d = _w.Ctl.AimAt - at; var l = d.Length(); var glass = (_w.FitOf(me.Weapon) & Fit.Sight) != 0; if (l > 0.1f) want += d / l * (glass ? MathF.Min(l * 0.58f, Zoom * 1.5f) : MathF.Min(l * 0.28f, Zoom * 0.30f)); }
        if (_watch >= 0 && _w.B(_watch) is { } seen) { var off = seen.Center - at; var l = off.Length(); if (l > 0.1f) want += off / l * MathF.Min(2.4f, l * 0.6f); }
        _lead = Vector2.Lerp(_lead, want, 1 - MathF.Exp(-dt * (_w.Ctl.Aim ? 5 : 2.4f))); _camZ = Mx.Lerp(_camZ, z, 1 - MathF.Exp(-dt * 7)); Focus = new(at + _slack + _lead, _camZ);
    }

    static float Stride(Species k) => k switch { Species.Horse or Species.Cow or Species.Bison => 2.1f, Species.Deer => 1.7f, Species.Rabbit => 0.7f, Species.Pig or Species.Sheep => 1.0f, Species.Chicken => 0.5f, _ => 1.1f };
    /// <summary>How long a step is at this speed. It lengthens gradually, so the legs never skip.</summary>
    float Stride(Animal a) { var run = _beasts.TryGetValue(a.Id, out var s) ? Figures.Fast(a.Kind, s.Speed) : 0; return Stride(a.Kind) * (1 + run); }
    float Step(int id) => _people.TryGetValue(id, out var s) ? Mx.Lerp(1.45f, 2.5f, Mx.Smooth(1.9f, 3.9f, s.Speed)) : 1.45f;

    /// <summary>The player and whatever carries them are moved for every picture, so they are drawn exactly where they are.</summary>
    Seen Own(Person me, float alpha, float dt)
    {
        var w = _w; var z = w.StandHeight(me.X, me.Y, me.In, me.Level); var sp = w.Vel.Length() * 0.82f;
        if (w.TrainStop >= 0) { var on = w.TrainNo(w.TrainBy); var (p, d, _) = w.TrainAt(on, RailNow(on, alpha), 22); return Set(_people, me.Id, p.X, p.Y, d, 0, dt, z, 1.45f); }
        if (w.An(me.Riding) is { } h) { var s = Set(_beasts, h.Id, me.X, me.Y, h.Dir, sp, dt, z, Stride(h)); return Seat(me, s, me.Dir); }
        if (w.Me.Coach >= 0 && w.CartOf(w.StageBy(w.Me.Coach) ?? new Sim.Stage { Cart = -1 }) is { } on2) { var c = Glide(_carts, on2.Id, on2.X, on2.Y, on2.LastX, on2.LastY, on2.Dir, alpha, dt, w.StandHeight(on2.X, on2.Y, -1, 0), MathF.Tau, 8); return Set(_people, me.Id, c.X, c.Y, c.Dir, 0, dt, c.Z, 1.45f); }
        if (me.Driving >= 0) { var v = w.Vehicles[me.Driving]; var s = Set(_carts, v.Id, v.X, v.Y, v.Dir, sp, dt, z, MathF.Tau * (w.Pace < 0 ? -1 : 1)); return Seat(me, s, me.Dir); }
        return Set(_people, me.Id, me.X, me.Y, _gl > 0 && me.Pose != Pose.Sit ? me.Dir + Mx.AngleDiff(me.Dir, Yaw + MathF.PI + GlassTurn) * _gl : me.Dir, sp, dt, z, Step(me.Id));
    }
    Seen Set(Dictionary<int, Seen> d, int id, float x, float y, float dir, float speed, float dt, float z, float stride)
    {
        if (!d.TryGetValue(id, out var s)) d[id] = s = new(); if (Frame - s.Frame > 2) { s.X = x; s.Y = y; s.Z = z; s.Speed = speed; s.Dir = dir; s.Fresh = true; } var step = MathF.Sqrt((x - s.X) * (x - s.X) + (y - s.Y) * (y - s.Y)); if (step < 3) s.Phase += step / stride * MathF.Tau; s.Speed = Mx.Lerp(s.Speed, speed, 1 - MathF.Exp(-dt * 12)); s.X = x; s.Y = y; s.Dir = dir; s.Off = default; s.Z = MathF.Abs(z - s.Z) > 1.5f ? z : Mx.Lerp(s.Z, z, 1 - MathF.Exp(-dt * 16)); s.Frame = Frame; return s;
    }
    /// <summary>A rider goes exactly where the horse goes, in step with it.</summary>
    Seen Seat(Person p, Seen on, float dir) { if (!_people.TryGetValue(p.Id, out var s)) _people[p.Id] = s = new(); if (Frame - s.Frame > 2) s.Fresh = true; s.X = on.X; s.Y = on.Y; s.Z = on.Z; s.Phase = on.Phase; s.Speed = on.Speed; s.Dir = dir; s.Off = default; s.Frame = Frame; return s; }
    /// <summary>Where the engine is between one tick and the next.</summary>
    static float RailNow(Train t, float alpha) => t.State == 1 ? t.S - t.Dir * t.Speed * World.Dt * (1 - alpha) : t.S;

    /// <param name="leap">a longer move than this in one tick is a step through a door or the like; the figure walks it instead of flying</param>
    Seen Glide(Dictionary<int, Seen> d, int id, float x, float y, float lx, float ly, float dir, float a, float dt, float z, float stride, float turn = 11, float leap = 4)
    {
        if (!d.TryGetValue(id, out var s)) d[id] = s = new(); if (s.Frame == Frame) return s; var fresh = Frame - s.Frame > 2; float nx = Mx.Lerp(lx, x, a), ny = Mx.Lerp(ly, y, a), jump = MathF.Abs(x - lx) + MathF.Abs(y - ly);
        if (jump > leap) { nx = x; ny = y; if (!fresh && jump < 4 && (s.LeapX != x || s.LeapY != y)) { s.LeapX = x; s.LeapY = y; s.Off = new Vector2(s.X - x, s.Y - y); } jump = 0; } if (s.Off != default) { var l = s.Off.Length(); var k = l - dt * MathF.Max(1, _speed) * 2.7f; s.Off = k <= 0 || fresh ? default : s.Off * (k / l); nx += s.Off.X; ny += s.Off.Y; jump = MathF.Max(jump, 0.27f); }
        if (fresh) { s.X = nx; s.Y = ny; s.Z = z; s.Dir = dir; s.Speed = 0; s.Fresh = true; } var step = MathF.Sqrt((nx - s.X) * (nx - s.X) + (ny - s.Y) * (ny - s.Y)); if (step > 4) step = 0; if (step > 1e-4f && MathF.Cos(MathF.Atan2(ny - s.Y, nx - s.X) - s.Dir) < -0.35f) step = -step; /* backwards */ s.Phase += step / stride * MathF.Tau; s.Speed = Mx.Lerp(s.Speed, jump / World.Dt * 0.82f, 1 - MathF.Exp(-dt * 14)); s.X = nx; s.Y = ny; s.Z = MathF.Abs(z - s.Z) > 1.5f ? z : Mx.Lerp(s.Z, z, 1 - MathF.Exp(-dt * 16));
        s.Dir += Mx.AngleDiff(s.Dir, dir) * (1 - MathF.Exp(-dt * turn)); s.Frame = Frame; return s;
    }

    static Vector3 L3(Vector3 a, Vector3 b, float t) => Vector3.Lerp(a, b, Mx.Sat(t));

    void SkyAndSun(Person me, Seen mine)
    {
        var w = _w; var k = w.Sky; var summer = Cal.Summer(w.Time); float rise = Mx.Lerp(6.9f, 4.9f, summer), set = Mx.Lerp(17.4f, 19.9f, summer), day = (_hour - rise) / (set - rise); var up = day is > 0 and < 1; var az = Mx.Lerp(-0.55f, MathF.PI - 0.15f, Mx.Sat(day)); var el = MathF.Sin(Mx.Sat(day) * MathF.PI) * Mx.Lerp(0.52f, 0.88f, summer);
        var overcast = Mx.Sat(k.Cloud * 0.75f + k.Rain * 0.5f + k.Dust * 0.5f + k.Fog * 0.4f); var sunk = Mx.Smooth(0.02f, 0.28f, el);
        if (up) { var e = MathF.Max(el, 0.20f); _r.SunDir = Vector3.Normalize(new(MathF.Cos(az) * MathF.Cos(e), MathF.Max(0.18f, MathF.Sin(az)) * MathF.Cos(e) * 0.85f, MathF.Sin(e))); _r.SunCol = L3(new(1.9f, 0.82f, 0.36f), new(1.62f, 1.46f, 1.22f), Mx.Smooth(0.1f, 0.6f, el)) * sunk * Mx.Lerp(1, 0.28f, Mx.Smooth(0.35f, 1, overcast)); }
        else { _r.SunDir = Vector3.Normalize(new(-0.45f, 0.55f, 0.72f)); _r.SunCol = new Vector3(0.20f, 0.28f, 0.50f) * 0.62f * (1 - overcast * 0.7f) * Mx.Smooth(0, 0.06f, MathF.Min(MathF.Abs(day), MathF.Abs(day - 1))); }
        var lum = up ? sunk : 0; var dusk = up ? 1 - Mx.Smooth(0.05f, 0.55f, el) : MathF.Max(0, 1 - MathF.Min(MathF.Abs(day), MathF.Abs(day - 1)) * 14);
        _r.SkyCol = L3(new(0.075f, 0.10f, 0.19f), L3(new(0.34f, 0.42f, 0.56f), new(0.50f, 0.52f, 0.55f), overcast) * Mx.Lerp(1, 0.78f, overcast * k.Rain), lum) + new Vector3(0.20f, 0.12f, 0.12f) * dusk * 0.8f * (up ? 1 : 0.5f); _r.GndCol = L3(new(0.035f, 0.04f, 0.07f), new Vector3(0.27f, 0.22f, 0.17f) * Mx.Lerp(1, 0.7f, overcast), lum);
        var fog = L3(new(0.05f, 0.065f, 0.11f), new(0.78f, 0.78f, 0.76f), lum); if (k.Dust > 0.05f) fog = L3(fog, new Vector3(0.86f, 0.60f, 0.36f) * (0.15f + 0.85f * lum), k.Dust * 1.6f); _r.FogCol = fog + new Vector3(0.22f, 0.10f, 0.05f) * dusk * 0.5f;
        _leaf = Mx.Smooth(0.16f, 0.30f, Cal.Summer(w.Time)); _green = Mx.Smooth(0.12f, 0.62f, summer) * (1 - 0.30f * Autumn); _r.Tim = new(T, _hour, _green, 1 - _leaf); _r.Wind = new(k.WindX, k.WindY, k.Wind, k.Cloud); _r.Wet = new(Snows ? 0 : k.Rain, k.Fog, k.Dust, FlashT * FlashT * 2.6f); _r.Drift = new(k.DriftX + k.WindX * World.Dt * 1.5f * _alpha, k.DriftY + k.WindY * World.Dt * 1.5f * _alpha);
        var inside = me.In >= 0 ? w.B(me.In) : null; _r.Ply = new(mine.X, mine.Y, mine.Z, inside != null ? Shell.Cave(inside.Kind) ? 2 : 1 : 0); _r.Box = inside != null ? new(inside.X0, inside.Y0, inside.X0 + inside.WX, inside.Y0 + inside.WY) : default; _r.FallN = _r.HailN = 0; _r.River = w.RiverZ; if (w.Hailing) _r.HailN = (int)(9000 * MathF.Max(0.35f, k.Rain));
        if (k.Rain > 0.03f) { _r.FallKind = Snows ? 1 : 0; _r.FallN = (int)((Snows ? 36000 : 44000) * Mx.Sat(k.Rain * 1.1f)); } else if (k.Dust > 0.08f) { _r.FallKind = 2; _r.FallN = (int)(17000 * Mx.Sat(k.Dust * 1.3f)); } if (_r.FallN > 0) { var far = _r.FallKind < 0.5f ? 1.2f : _r.FallKind < 1.5f ? 0.9f : 2.6f; var on = Math.Clamp(T - _blownT, 0, 0.1f) * far; _blown = new((_blown.X + k.WindX * on) % 4096, (_blown.Y + k.WindY * on) % 4096); } _blownT = T; _r.Blown = _blown; _r.Breeze = Glass ? 0 : 1;
    }
    /// <summary>How warm it is where the camera looks, and whether what falls there is snow.</summary>
    float Heat_ => _w.TempAt(Focus.X, Focus.Y);
    Vector2 _blown; float _blownT;
    bool Snows => _w.SnowingAt(Focus.X, Focus.Y);
    float Autumn => Mx.Smooth(8.2f, 10.0f, Cal.Month(_w.Day) + (Cal.DayOfMonth(_w.Day) - 1) / 30f) * (Cal.Month(_w.Day) >= 8 ? 1 : 0);

    // ------------------------------------------------------------------ ground and what grows on it

    int _early = 3;
    void Ground(float dt)
    {
        _early--; _vis.Clear(); _wet.Clear(); var w = _w; foreach (var p in w.Soiled) if (_tiles.TryGetValue((p.X, p.Y), out var d)) d.Stale = true; var lush = 1.02f - 0.78f * Mx.Smooth(20, 62, Zoom); var built = 0; _sweep++;
        var deep = View.HalfH / MathF.Sin(View.Pitch); var reach = MathF.Sqrt(View.HalfH * View.HalfH * View.Aspect * View.Aspect + deep * deep) + 90; int lo(float v) => Math.Max(0, (int)((v - reach) / 64)); int hi(float v) => Math.Min(World.TileN - 1, (int)((v + reach) / 64));
        if (Frame % 256 == 0) _h.Tidy(w, new(Focus.X, Focus.Y), Haste ? 1500 : 45000); if (Frame % 512 == 0) foreach (var (k, q) in _tiles) if (q.Job == null && Math.Max(MathF.Abs(k.x * 64 - Focus.X), MathF.Abs(k.y * 64 - Focus.Y)) > 900) _tiles.Remove(k);
        for (var ty = lo(View.Focus.Y); ty <= hi(View.Focus.Y); ty++) for (var tx = lo(View.Focus.X); tx <= hi(View.Focus.X); tx++)
        {
            var i = ty * 31 + tx; if (!View.Sees(new(tx * 64 + 32, ty * 64 + 32, View.Focus.Z), 90)) continue; var t = TileOf(tx, ty); if (!View.Sees(new(tx * 64 + 32, ty * 64 + 32, (t.MinZ + t.MaxZ) / 2), 46 + (t.MaxZ - t.MinZ) / 2)) continue; _vis.Add(new(tx * 64, ty * 64)); if (t.Wet) _wet.Add(new(tx * 64, ty * 64)); if (Zoom > 75) continue;
            // what grows there is worked out on another thread; only a place seen for the very first time while the picture is still being set up is done at once
            if (t.Job is { IsCompleted: true } job) { t.Job = null; if (job.IsCompletedSuccessfully) { var q = job.Result; (t.Solid, t.Litter, t.Marks) = (q.Solid, q.Litter, q.Marks); } else Console.Error.WriteLine($"  a patch of ground went wrong: {job.Exception?.GetBaseException()}"); }
            if (t.Job != null) built++; else if (t.Built < 0 && _early > 0) { Litter(t, tx * 64, ty * 64); Trodden(t, tx * 64, ty * 64); t.Built = Frame + (i * 7 & 127); t.Stale = false; }
            else if (built < 4 && (t.Built < 0 || t.Stale && Frame - t.Built > 24 || Frame - t.Built > 900)) { t.Built = Frame + (t.Built < 0 ? i * 7 & 127 : 0); t.Stale = false; int x0 = tx * 64, y0 = ty * 64; t.Job = Task.Run(() => { var q = new Tile(); Litter(q, x0, y0); Trodden(q, x0, y0); return q; }); built++; }
            foreach (var (m, n) in t.Solid) _r.Put(m, n); // seen from high up the grass thins out one tuft after another, each shrinking away, and what is left stands a little taller
            var k = 0; var tall = 1 + 0.5f * (1.02f - lush); foreach (var (m, n) in t.Litter) { var rank = (k++ * 0.618034f) % 1; if (rank >= lush || !View.Sees(new(n.M0.W, n.M1.W, n.M2.W), 1)) continue; if (lush >= 1) { _r.Put(m, n); continue; } var s = tall * Mx.Sat((lush - rank) * 9); var o = n; o.M0 = new(n.M0.X * s, n.M0.Y * s, n.M0.Z * s, n.M0.W); o.M1 = new(n.M1.X * s, n.M1.Y * s, n.M1.Z * s, n.M1.W); o.M2 = new(n.M2.X * s, n.M2.Y * s, n.M2.Z * s, n.M2.W); _r.Put(m, o); }
            if (Zoom < 34 && t.Marks.Count > 0) { var fade = 1 - Mx.Smooth(24, 34, Zoom); foreach (var q in t.Marks) if (View.Sees(q.P, 0.5f)) { var p = q; p.C.W *= fade; _r.Marks.Add(p); } }
        }
    }

    /// <summary>Works out grass, flowers, stones, fences and bridge planks for one square of ground.</summary>
    void Litter(Tile t, int x0, int y0)
    {
        t.Solid.Clear(); t.Litter.Clear(); var w = _w; var summer = Cal.Summer(w.Time); var flowers = Mx.Smooth(0.25f, 0.5f, summer) * (1 - Autumn); var fl = new[] { 0xE8C040, 0xD86A4A, 0x8A7ACA, 0xF0ECE0, 0xE08AA0 };
        for (var y = y0; y < y0 + 64; y++) for (var x = x0; x < x0 + 64; x++)
        {
            var c = y * World.Row + x; var pv = (Pave)w.Paving[c]; var bl = (Blk)w.Block[c]; float h = w.H[c];
            if (pv == Pave.Bridge) continue; // the bridges are drawn whole, see Crossings
            if ((bl & Blk.Fence) != 0)
            {
                bool F(int a, int b) => World.InMap(a, b) && (w.Block[b * World.Row + a] & (byte)Blk.Fence) != 0; bool e = F(x + 1, y), s = F(x, y + 1), corner = !(e && F(x - 1, y)) && !(s && F(x, y - 1)); if (corner || ((x + y) & 1) == 0) t.Solid.Add((_m.FencePost, Renderer.Pack(Place(x + 0.5f, y + 0.5f, h), 0xFFFFFFFF, 0, 0, 1)));
                if (e) { var d = w.HeightAt(x + 1.5f, y + 0.5f) - w.HeightAt(x + 0.5f, y + 0.5f); t.Solid.Add((_m.FenceRail, Renderer.Pack(Shear(d) * Place(x + 0.5f, y + 0.5f, h), 0xFFFFFFFF, 0, 0, 1))); } if (s) { var d = w.HeightAt(x + 0.5f, y + 1.5f) - w.HeightAt(x + 0.5f, y + 0.5f); t.Solid.Add((_m.FenceRail, Renderer.Pack(Shear(d) * Place(x + 0.5f, y + 0.5f, h, MathF.PI / 2), 0xFFFFFFFF, 0, 0, 1))); } continue;
            }
            if (pv != Pave.None || (bl & Blk.Wall) != 0 || w.WaterD[c] > 3) continue; var wear = w.Wear[c]; if (wear > 70) continue; var soil = (Soil)w.Ground[c]; if (soil == Soil.Tilled) continue; var ci = World.CIdx(x, y); float hs = Mx.Hash01(x, y, 91), px = x + Mx.Hash01(x, y, 3), py = y + Mx.Hash01(x, y, 4), yaw = hs * 40, gz = w.Grass[ci], sn = w.Snow[ci]; var pz = w.HeightAt(px, py);
            void Add(int m, float s, uint tint) => t.Litter.Add((m, Renderer.Pack(Place(px, py, pz, yaw, s), tint, 0, 0, 1)));
            if (w.WaterD[c] > 0 || soil == Soil.Bank) { if (hs < 0.07f) Add(_m.Reed, 0.7f + hs * 5, Models.Tint(0xF0F0E0)); else if (hs > 0.975f) Add(_m.Rock, 0.5f + (hs - 0.975f) * 30, Models.Tint(0x9A9084)); continue; }
            if (soil is Soil.Rock or Soil.Gravel) { if (hs < 0.018f) Add(_m.Rock, 0.6f + hs * 50, Models.Tint(0x8C847A)); else if (hs < 0.022f) Add(_m.Boulder, 0.5f + hs * 20, Models.Tint(0x948A7E)); else if (hs > 0.95f) Add(_m.Pebbles, 1, Models.Tint(0x9A9084)); continue; }
            if (soil == Soil.Desert) { if (hs < 0.016f) Add(_m.Sage, 0.6f + hs * 30, Models.Tint(0xD0CCA8)); else if (hs < 0.021f) Add(_m.Rock, 0.5f + hs * 30, Models.Tint(0xB88A66)); else if (hs < 0.05f) Add(_m.TuftA, 0.9f, Models.Tint(0xC8A868)); else if (hs > 0.985f) Add(_m.Pebbles, 1, Models.Tint(0xB08A68)); continue; }
            if (sn > 0.45f) continue; if (w.Scorch[c] > 70) { if (hs < 0.16f) Add(_m.Cinder, 0.8f + hs * 4, 0xFFFFFFFF); continue; }
            if (soil == Soil.Forest && wear < 40) { var dense = Mx.Sat(Mx.Noise(x * 0.09f, y * 0.09f, 21) * 0.8f + 0.55f); if (hs > 0.30f && hs < 0.30f + 0.105f * dense) { Add(_m.Fern, 0.8f + Mx.Hash01(x, y, 5) * 0.7f, Models.Tint(Mb.Mix(0x80683A, 0x47662F, _green), 0.8f + 0.35f * Mx.Hash01(x, y, 6))); continue; } if (hs > 0.60f && hs < 0.60f + 0.020f * dense) { Add(_m.Bush, 0.6f + Mx.Hash01(x, y, 5) * 0.8f, Models.Tint(Mb.Mix(0x6E5C3C, 0x41602E, _green), 0.8f + 0.3f * Mx.Hash01(x, y, 6))); continue; } if (hs > 0.70f && hs < 0.70f + 0.010f * dense) { Add(_m.Sapling, 0.7f + Mx.Hash01(x, y, 5) * 0.8f, Models.Tint(0x4C6644, 0.9f + 0.25f * Mx.Hash01(x, y, 6))); continue; } }
            var clump = Mx.Sat(Mx.Noise(x * 0.13f, y * 0.13f, 8) * 0.6f + 0.5f); var density = (soil == Soil.Forest ? 0.10f : soil == Soil.Dry ? 0.17f : 0.34f) * (0.25f + gz) * (0.35f + clump * 1.3f) * (1 - wear / 90f); var green = Mx.Sat((gz * 0.75f + w.Moist[ci] * 0.45f) * (0.35f + 0.65f * _green) * 1.5f - 0.25f) * (soil == Soil.Dry ? 0.55f : 1);
            if (hs < density) Add(hs * 7 % 1 < 0.35f ? _m.TuftB : _m.TuftA, 0.75f + Mx.Hash01(x, y, 5) * 0.7f, Models.Tint(Mb.Mix(0xD2BC82, soil == Soil.Forest ? 0x76864C : 0x8E9E5C, green), 0.95f + 0.25f * Mx.Hash01(x, y, 6)));
            else if (hs > 1 - 0.010f * flowers * (0.3f + w.Moist[ci]) && clump > 0.45f) Add(_m.Flower, 0.9f, Models.Tint(fl[Math.Clamp((int)((Mx.Noise(x * 0.04f, y * 0.04f, 12) * 0.5f + 0.5f) * 5), 0, 4)])); else if (soil == Soil.Dry && hs > 0.988f) Add(_m.Sage, 0.7f, Models.Tint(0xC8C8A0)); else if (hs is > 0.982f and < 0.9845f) Add(_m.Rock, 0.5f + clump, Models.Tint(0x988E80)); else if (soil == Soil.Forest && hs is > 0.95f and < 0.962f) Add(_m.Sage, 0.9f, Models.Tint(Mb.Mix(0xA88850, 0x5E7A3C, _green)));
        }
    }
    static Matrix4x4 Shear(float d) => new(1, 0, d, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1);

    readonly Dictionary<int, float> _fell = new(); // when each tree started to come down, for as long as it is falling
    void Trees()
    {
        var w = _w; var reach = View.HalfH * MathF.Max(View.Aspect, 1 / MathF.Sin(View.Pitch)) * 1.25f + 10; var aut = Autumn; var far = Zoom > 60;
        foreach (var t in w.TreesNear(Focus.X, Focus.Y, MathF.Min(reach * 1.2f, 260)))
        {
            var z = w.HeightAt(t.X, t.Y); if (!View.Sees(new(t.X, t.Y, z + 3 * t.Size), 5.5f * t.Size + 1)) continue; var h = Mx.Hash01(t.Id, 7); var yaw = h * MathF.Tau; var v = t.Id % 3; var s = t.Size * 1.15f; var at = Place(t.X, t.Y, z, yaw, s);
            if (t.Stump && !far) _r.Put(_m.Stump, at, 0xFFFFFFFF); if (t.Stump && !t.Down) continue; var k = t.Burnt ? 4 : t.Kind;
            if (t.Down)
            {
                // it leans, gathers speed, strikes the ground and settles
                var age = _fell.TryGetValue(t.Id, out var f0) ? T - f0 : 99; var tip = MathF.Pow(Mx.Sat(age / 1.5f), 2.3f) * 1.55f; if (age is > 1.5f and < 2.3f) tip -= 0.07f * MathF.Sin((age - 1.5f) / 0.8f * MathF.PI); at = Matrix4x4.CreateScale(s) * Matrix4x4.CreateRotationZ(yaw - t.Lie) * Matrix4x4.CreateRotationY(tip) * Matrix4x4.CreateRotationZ(t.Lie) * Matrix4x4.CreateTranslation(t.X, t.Y, z + 0.32f * s);
                if (t.Cut > 0.01f)
                {
                    var len = World.Tall(t) * 0.86f; var n = Math.Max(1, (int)t.Logs); var d = new Vector2(MathF.Cos(t.Lie), MathF.Sin(t.Lie)); for (var i = 0; i < n; i++) { var u = (i + 0.5f) / n; var off = u < t.Cut; var q = new Vector2(t.X, t.Y) + d * (0.4f + (len - 0.4f) * u) + new Vector2(-d.Y, d.X) * (off ? (Mx.Hash01(t.Id, i, 3) - 0.5f) * 0.35f : 0); var thick = Mx.Lerp(0.27f, 0.11f, u) * s; _r.Put(_m.LogOne, Place(q.X, q.Y, w.HeightAt(q.X, q.Y) + thick + (off ? 0 : 0.06f), t.Lie + (off ? (Mx.Hash01(t.Id, i, 4) - 0.5f) * 0.35f : 0), new Vector3((len - 0.4f) / n * 0.95f, thick, thick)), 0xFFFFFFFF); }
                    if (t.Cut > 0.5f) continue; at = Matrix4x4.CreateScale(1 - t.Cut, 1 - t.Cut, 1) * at; goto leaves;
                }
            }
            _r.Put(_m.Trunk[k][v], at, t.Burnt ? Models.Tint(0x37312D) : t.Fire > 0 ? Models.Tint(Mb.Mix(0xFFFFFF, 0x3A322C, Mx.Smooth(0.05f, 0.6f, t.Fire))) : Renderer.Singed(0xFFFFFFFF)); leaves: if (_m.Crown[k][v] < 0) continue;
            int summer = k == 0 ? Mb.Mix(0x6A8044, 0x546E36, h) : k == 1 ? Mb.Mix(0x7E9050, 0x6C8042, h) : Mb.Mix(0x3C5840, 0x4A6644, h), fall = k == 0 ? Mb.Mix(0xB0602A, 0x8A4426, h) : 0xD8A83A, spring = k == 2 ? summer : 0x8CA254; var leaf = k == 2 ? 1 : Mx.Sat(_leaf * 1.3f - h * 0.3f) * (1 - Mx.Smooth(0.75f, 1.0f, aut * 0.9f + h * 0.2f)); if (leaf < 0.08f) continue;
            var col = k == 2 ? summer : Mb.Mix(Mb.Mix(spring, summer, Mx.Smooth(0.3f, 0.6f, Cal.Summer(w.Time))), fall, Mx.Sat(aut * 2.2f - h * 0.5f)); if (t.Fire > 0) { col = Mb.Mix(col, 0x2E2018, Mx.Smooth(0.02f, 0.42f, t.Fire)); leaf *= 1 - Mx.Smooth(0.30f, 0.92f, t.Fire); if (leaf < 0.05f) continue; } _r.Put(_m.Crown[k][v], at, Models.Tint(col), 0, 0, leaf);
        }
    }

    /// <summary>Land that is bought but not yet fenced: a peg with a red rag at every corner and a string from one to the next.</summary>
    void Pegs(Field f) => Pegs(f.X0 - 0.5f, f.Y0 - 0.5f, f.X0 + f.NX * 2 + 0.5f, f.Y0 + f.NY * 2 + 0.5f, true);
    void Pegs(float x0, float y0, float x1, float y1, bool strung)
    {
        if (!View.Sees(new((x0 + x1) / 2, (y0 + y1) / 2, _w.HeightAt((x0 + x1) / 2, (y0 + y1) / 2)), MathF.Max(x1 - x0, y1 - y0) * 0.75f + 3)) return;
        var c = new[] { new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(x0, y1) }; float H(Vector2 p) => _w.HeightAt(p.X, p.Y);
        for (var i = 0; i < 4; i++)
        {
            var a = c[i]; var b = c[(i + 1) & 3]; var d = b - a; var n = Math.Max(2, (int)(d.Length() / 6)); var turn = MathF.Atan2(d.Y, d.X);
            for (var k = 0; k < (strung ? n : 1); k++)
            {
                var p = a + d * k / n; var q = a + d * (k + 1) / n; var z = H(p); var dz = H(q) - z; var l = d.Length() / n; _r.Put(_m.Peg, Place(p.X, p.Y, z, turn, new Vector3(1, 1, k == 0 ? 1 : 0.8f)), 0xFFFFFFFF); if (k == 0) _r.Put(_m.Rag, Place(p.X, p.Y, z + 0.74f, 0.6f + 0.35f * MathF.Sin(T * 3 + p.X)), 0xFFFFFFFF);
                if (strung) _r.Put(_m.String, Matrix4x4.CreateScale(MathF.Sqrt(l * l + dz * dz), 1, 1) * Matrix4x4.CreateRotationY(-MathF.Atan2(dz, l)) * Place(p.X, p.Y, z + 0.6f, turn), 0xFFFFFFFF);
            }
        }
    }

    void Crops()
    {
        Acres(); if (Zoom > 85) return; var w = _w; var snow = 0f; foreach (var f in w.Fields)
        {
            if (f.Farm < 0) continue; if (f.Fence >= 0 && Zoom < 60) Pegs(f); if (f.Crop == Crop.None) continue; var c = new Vector3(f.X0 + f.NX, f.Y0 + f.NY, 0); c.Z = w.HeightAt(c.X, c.Y); if (!View.Sees(c, MathF.Max(f.NX, f.NY) * 1.5f + 3)) continue; snow = w.Snow[World.CIdx(c.X, c.Y)];
            for (var i = 0; i < f.N; i++)
            {
                if (f.State[i] == 0 || f.Growth[i] < 0.04f) continue; var p = f.PlotPos(i); var z = w.HeightAt(p.X, p.Y); if (!View.Sees(new(p.X, p.Y, z), 2)) continue; float g = Mx.Sat(f.Growth[i]), hp = Mx.Sat(f.Health[i]); var (young, ripe) = f.Crop switch { Crop.Wheat => (0x8AA84A, 0xE0B850), Crop.Corn => (0x7CA23E, 0x9CA048), Crop.Vegetables => (0x76A044, 0x5E8A3A), Crop.Cotton => (0xA8B070, 0xF6F2E8), _ => (0x92AC52, 0xC0B060) };
                var col = Mb.Mix(0x8A6A40, Mb.Mix(young, ripe, Mx.Smooth(0.55f, 1, g)), Mx.Smooth(0.15f, 0.6f, hp)); _r.Put(_m.CropM[(int)f.Crop], Place(p.X, p.Y, z, (i & 1) * MathF.PI, new Vector3(0.92f, 0.92f, 0.12f + 0.88f * g)), Models.Tint(col));
            }
        }
    }

    // ------------------------------------------------------------------ buildings

    /// <summary>Does the sight line from the camera to this point run through the building? Tested with some margin, so it clears before the player is lost.</summary>
    bool InTheWay(Building b, Vector3 p, float pad)
    {
        var d = -View.Fwd; float lo = 0.02f, hi = 60; float top = b.Z + Shell.Peak(b) + 0.6f; if (b.Kind == BKind.Church) top += 4;
        bool Cut(float o, float dir, float a, float z) { if (MathF.Abs(dir) < 1e-5f) return o > a && o < z; float t0 = (a - o) / dir, t1 = (z - o) / dir; if (t0 > t1) (t0, t1) = (t1, t0); lo = MathF.Max(lo, t0); hi = MathF.Min(hi, t1); return lo < hi; }
        // the margin is only on the far sides: whoever stands before a wall on this side of it hides nothing
        return Cut(p.X, d.X, b.X0 - (d.X > 0 ? pad : -0.1f), b.X0 + b.WX + (d.X > 0 ? -0.1f : pad)) && Cut(p.Y, d.Y, b.Y0 - (d.Y > 0 ? pad : -0.1f), b.Y0 + b.WY + (d.Y > 0 ? -0.1f : pad)) && Cut(p.Z, d.Z, b.Z - 0.2f, top);
    }

    static readonly List<int> ShellParts = [Houses.Ground, Houses.Upper, Houses.Top, Houses.Outside, Houses.Panes, Houses.High, Houses.Dark, Houses.Third, Houses.HighCasing], WholeParts = [.. ShellParts, Houses.Leaf, Houses.Deck, Houses.Awning, Houses.Casing], Overhead = [Houses.Awning], Footing = [Houses.Deck];

    /// <summary>
    /// The roof of the porch, or the balcony, hides the windows and the door below it from this angle. So it thins out
    /// while the player is under it or in front of it, and comes back when they have gone.
    /// </summary>
    float Porch(Building b, Vector3 body, float dt)
    {
        if (!b.Spec.Porch || b.Kind is BKind.Church or BKind.School) return 1; var now = _awning.GetValueOrDefault(b.Id, 1); var q = b.ToLocal(body.X, body.Y); var me = _w.Player; var deep = Shell.PorchDepth(b.Kind); var gone = !Free && me.Alive && q.X > -3.5f && q.X < b.W + 3.5f && q.Y > -deep - 4.5f && (me.In == b.Id ? me.Level == 0 : me.In < 0 && q.Y < 0.6f);
        if (!gone && !Free && me.In != b.Id && MathF.Abs(q.X - b.W / 2f) < b.W / 2f + 12 && q.Y is > -24 and < 4) { var d = -View.Fwd; var p0 = b.ToWorld(-0.3f, -deep - 0.4f); var p1 = b.ToWorld(b.W + 0.3f, 0); float lo = 0.02f, hi = 60; bool Cut(float o, float v, float m, float n) { if (m > n) (m, n) = (n, m); if (MathF.Abs(v) < 1e-5f) return o > m && o < n; float t0 = (m - o) / v, t1 = (n - o) / v; if (t0 > t1) (t0, t1) = (t1, t0); lo = MathF.Max(lo, t0); hi = MathF.Min(hi, t1); return lo < hi; } gone = Cut(body.X, d.X, p0.X, p1.X) && Cut(body.Y, d.Y, p0.Y, p1.Y) && Cut(body.Z, d.Z, b.Z + 2.7f, b.Z + (Shell.Balcony(b) ? 4.6f : 3.6f)); }
        now = Mx.Lerp(now, gone ? 0.13f : 1, 1 - MathF.Exp(-dt * 8)); if (now > 0.985f && !gone) _awning.Remove(b.Id); else _awning[b.Id] = now; return now;
    }
    readonly Dictionary<int, float> _awning = new(), _upDoor = new(); long _since; // when this frame began with the houses

    readonly Dictionary<int, float> _look = new(), _door = new(); readonly List<(float d, Building b)> _near = new(); int _left = -1; // how far one can see in, how far doors stand open, and the house last left

    /// <summary>Picks the houses close enough to look into. Everything farther off keeps dark windows and an empty shell.</summary>
    void Peer(float dt, Person me)
    {
        _near.Clear(); var most = Zoom > 34 || Free && Zoom > 24 ? 0 : Zoom < 20 ? 14 : 10; var f = new Vector2(Focus.X, Focus.Y);
        if (most > 0) foreach (var b in _w.BuildingsNear(Focus.X, Focus.Y, View.HalfH * View.Aspect + 10)) { if (b.Project >= 0 || b.Ruined || Shell.Cave(b.Kind) || me.In == b.Id && !Free || !View.Sees(new(b.Center, b.Z + 4), MathF.Max(b.W, b.D) * 0.75f + 4)) continue; _near.Add((Vector2.DistanceSquared(b.Center, f), b)); }
        _near.Sort((a, b) => a.d.CompareTo(b.d)); if (_near.Count > most) _near.RemoveRange(most, _near.Count - most); var far = 1 - Mx.Smooth(24, 33, Zoom); var made = 0; _seeing.Clear();
        foreach (var (_, b) in _near) { if (!_h.Furnished(b)) { if (made++ > 0) continue; _h.Interior(_w, b); } _seeing.Add(b.Id); _look[b.Id] = Mx.MoveToward(_look.GetValueOrDefault(b.Id), far, dt * 3); }
        _gone.Clear(); foreach (var (id, v) in _look) if (!_seeing.Contains(id)) _gone.Add(id); foreach (var id in _gone) { var v = _look[id] - dt * 3; if (v <= 0) _look.Remove(id); else _look[id] = v; }
    }
    public string Peeped() => string.Join(", ", _look.Select(q => $"{_w.B(q.Key).Kind} {q.Key} {q.Value:0.0}"));
    readonly HashSet<int> _seeing = new(); readonly List<int> _gone = new();
    /// <summary>Does that building stand between the eye and the room the player is in?</summary>
    bool OverRoom(Building b, Person me)
    {
        var h = _w.B(me.In); if (h == null || Vector2.Distance(h.Center, b.Center) > 45) return false; var z = h.Z + Shell.Floor + me.Level * World.LevelH + 0.4f; var q = h.ToLocal(me.X, me.Y);
        foreach (var (u, v) in new[] { (0.2f, 0.2f), (0.8f, 0.2f), (0.2f, 0.8f), (0.8f, 0.8f), (0.5f, 0.5f) }) { var at = new Vector2(Math.Clamp(u * h.W, q.X - 6, q.X + 6), Math.Clamp(v * h.D, q.Y - 6, q.Y + 6)); var p = h.ToWorld(at.X, at.Y); if (InTheWay(b, new(p, z), 0.3f)) return true; } return false;
    }
    public bool Opaque(int building) => _fade.GetValueOrDefault(building, 1) > 0.9f;
    bool SeeIn(int building) => _w.B(building).Harm?.F != null && _fade.GetValueOrDefault(building, 1) > 0.5f || _look.TryGetValue(building, out var v) && v > 0.05f && _fade.GetValueOrDefault(building, 1) > 0.9f || building == _left && _fade.ContainsKey(building);

    /// <summary>The front door: shut in the wall as a rule, swung inward while somebody goes through, or propped open in trading hours on a warm day. The one onto the balcony likewise.</summary>
    float _veil = 1, _veilUp = 1;
    /// <summary>A door is drawn thin while the player stands right behind it, or it would hide them.</summary>
    float Veil(Building b, float u, float w, float h, int level, float now, float dt)
    {
        var me = _w.Player; if (Free || me.In != b.Id || me.Level != level || !_people.TryGetValue(me.Id, out var s)) return me.In == b.Id ? 1 : now; var p = new Vector3(s.X, s.Y, s.Z + 0.95f); var d = -View.Fwd; var q = b.ToLocal(p.X, p.Y); var e = b.ToLocal(p.X + d.X, p.Y + d.Y) - q; var hid = false;
        if (MathF.Abs(e.Y) > 1e-4f) { var t = -q.Y / e.Y; var z = p.Z + d.Z * t - b.Z - level * World.LevelH; hid = t > 0 && MathF.Abs(q.X + e.X * t - u) < w / 2 + 0.4f && z < h + 0.9f; } return Mx.MoveToward(now, hid ? 0.28f : 1, dt * 4);
    }
    /// <summary>Of a house one is in, only the doors on the same floor are to be seen. The balcony door of any other belongs to its front, and fades with it.</summary>
    void Doors(Building b, Model m, Vector3 at, float lit, float id, float dt, bool front)
    {
        var mine = _w.Player.In == b.Id && !Free; if (mine) { var (dw, dh, _, _) = Shell.DoorOf(b); _veil = Veil(b, b.DoorU, dw, dh, 0, _veil, dt); _veilUp = Veil(b, Shell.BalcU, Shell.BalcW, Shell.BalcH, 1, _veilUp, dt); } float thin = mine ? _veil : 1, thinUp = mine ? _veilUp : 1;
        var (w, h, kind, glass) = Shell.DoorOf(b); if (kind != Way.Barn && b.Harm is not { Door: <= 0 } && !(mine && _w.Player.Level > 0))
        {
            var warm = kind != Way.Bat && Specs.Retail(b.Kind) && _w.TempAt(b) > 17 && _w.Sky.Rain < 0.1f && b.Biz is { Closed: false } && _w.OpenNow(b); var open = Swung(_door, b, b.DoorU, 0, warm ? 0.82f : 0, kind == Way.Bat, dt); if (open <= 0.01f) _r.Static(m, Houses.Leaf, at, lit, id, true, thin);
            else
            {
                var turn = open * (kind == Way.Bat ? 1.25f + 0.16f * MathF.Sin(T * 9) * (1 - open) : 1.72f); var col = Models.Tint(kind == Way.Bat ? 0x8A4A2C : _h.DoorColor(b)); var mesh = kind == Way.Bat ? _m.BatLeaf : glass ? _m.GlassLeaf : _m.DoorLeaf; float z = b.Z + (kind == Way.Bat ? 0.75f : 0.262f), tall = kind == Way.Bat ? 1.0f : h - 0.012f, du = b.DoorU;
                void One(float hinge, float way, float wide) { var p = b.ToWorld(hinge, 0.075f); _r.Put(mesh, Place(p.X, p.Y, z, b.DirOf(MathF.Cos(turn) * way, MathF.Sin(turn)), new Vector3(wide, 1, tall)), col, 0, 0, thin); }
                if (kind == Way.Single) One(du - w / 2, 1, w); else { var half = kind == Way.Bat ? 0.56f : w / 2; One(du - w / 2, 1, half); One(du + w / 2, -1, half); }
            }
        }
        var up = mine ? _w.Player.Level == 1 : front; if (up && Shell.Balcony(b) && Tilt(b, at) == null) _r.Static(m, Houses.HighCasing, at, lit, id); if (up && Shell.Balcony(b) && !b.Ruined && b.Harm is not { High: <= 0 }) { var open = Swung(_upDoor, b, Shell.BalcU, 1, 0, false, dt); if (open <= 0.01f) _r.Static(m, Houses.High, at, lit, id, true, thinUp); else { var p = b.ToWorld(Shell.BalcU - Shell.BalcW / 2, 0.075f); _r.Put(_m.GlassLeaf, Place(p.X, p.Y, b.Z + Shell.Floor + World.LevelH + 0.012f, b.DirOf(MathF.Cos(open * 1.6f), MathF.Sin(open * 1.6f)), new Vector3(Shell.BalcW, 1, Shell.BalcH - 0.012f)), Models.Tint(_h.DoorColor(b)), 0, 0, thinUp); } }
    }
    /// <summary>Whether this person is on the way through the door. Walking past does not open it, and neither does pushing at one that is locked.</summary>
    bool Passing(Person p, Building b, Vector2 sill, int level, float open)
    {
        using var served = _w.As(p); var off = Vector2.Distance(p.Pos, sill); if (p.In == b.Id) return p.Level == level && (p.IsPlayer ? off < 0.8f || Vector2.Dot(_w.Vel, sill - p.Pos) > 0.05f : off < 0.6f || p.Path != null && (level > 0 || Vector2.Distance(p.PathGoal, b.DoorIn) < 0.8f)); if (level > 0 || p.In >= 0) return false;
        if (open > 0.3f && off < 1.0f && (p.IsPlayer ? _left == b.Id && _w.Vel.LengthSquared() > 0.05f : p.From == b.Id && p.Path != null)) return true; // just come out, and not clear of it yet
        return p.IsPlayer ? _w.Welcome(b) && (off < 0.8f || Vector2.Dot(_w.Vel, sill - p.Pos) > 0.05f) : p.Bound == b.Id && p.Path != null && Vector2.Distance(p.PathGoal, b.DoorOut) < 0.8f;
    }
    /// <summary>For tests: how far the front door of a building stands open.</summary>
    public float Ajar(int b) => _door.GetValueOrDefault(b);
    /// <summary>How far a door stands open just now, by who is at it.</summary>
    float Swung(Dictionary<int, float> all, Building b, float u, int level, float rest, bool loose, float dt)
    {
        var open = all.GetValueOrDefault(b.Id); if (Zoom >= 40) return open; var sill = b.ToWorld(u, 0); var want = 0f;
        foreach (var p in _w.PeopleNear(sill.X, sill.Y, 1.7f)) if (p.Alive && p.Pose != Pose.Sleep && Passing(p, b, sill, level, open)) { want = 1; break; }
        if (want == 0) want = rest; open += (want - open) * (1 - MathF.Exp(-dt * (want > open ? 11 : 4.5f))); if (open < 0.01f && want == 0) { all.Remove(b.Id); return 0; } return all[b.Id] = open;
    }

    /// <summary>A fade of more than one tells the shader that this is a room seen from the street, which is lit from within instead of by the sun.</summary>
    const float Room = 2;
    /// <summary>A number below zero tells the shader that there is a roof overhead, so that no snow settles on the furniture.</summary>
    static float Dry(float id) => -id - 1e-4f;
    /// <summary>A roof or a storey on its way over turns on the wall that still stands opposite. Gives the place of everything that goes with it.</summary>
    Matrix4x4? Tilt(Building b, Vector3 at)
    {
        if (b.Harm?.F is not { LeanL: >= 0 } f || f.Toppled && f.LeanA <= 0) return null; var turn = f.LeanA - (f.Toppled ? 0 : f.LeanR * World.Dt * (1 - _alpha)); if (turn <= 0) return null; var o = Shell.On(b, (f.LeanS + 2) % 4, 0, 0); var h = new Vector3(b.ToWorld(o.X, o.Y), b.Z + Shell.Floor + (f.LeanL + 1) * World.LevelH); var a = f.LeanS switch { 0 => b.DirOf(0, -1), 1 => b.DirOf(1, 0), 2 => b.DirOf(0, 1), _ => b.DirOf(-1, 0) };
        return Matrix4x4.CreateTranslation(at - h) * Matrix4x4.CreateFromAxisAngle(new(-MathF.Sin(a), MathF.Cos(a), 0), turn) * Matrix4x4.CreateTranslation(h);
    }
    /// <summary>Which parts of the outside go over with it, when the walls of this storey have given way.</summary>
    static bool Riding(Building b, int part, int level) => part switch { Houses.Upper or Houses.High or Houses.HighCasing => level < 1, Houses.Third => level < 2, Houses.Top or Houses.Dark => true, Houses.Outside => b.Kind is BKind.School or BKind.TownHall or BKind.Sheriff or BKind.Mill, _ => false };
    readonly List<int> _going = new(), _staying = new();
    /// <summary>Rooms seen through the glass: all four walls and the furniture.</summary>
    void Rooms(Building b, Vector3 at, float id)
    {
        var m = _h.Interior(_w, b); var lit = b.Lit ? MathF.Max(NightK, 0.4f) : 0; var open = b.Ruined || b.Harm?.F is { } f && (f.Lost.roof > 0.12f || f.Leaning); var tilt = Tilt(b, at); for (var l = 0; l < b.Spec.Levels; l++) for (var i = 0; i < 5; i++) if (tilt is { } q && l > b.Harm.F.LeanL) _r.Static(m, l * Houses.InParts + i, q, i == 0 && !b.Lit ? -1 : lit, id, true); else _r.Static(m, l * Houses.InParts + i, at, i == 0 && !b.Lit ? -1 : lit, open ? id : Dry(id), open, open ? 1 : Room); if (Zoom < 30) Fires(b, _w.PlanOf(b), 0, false);
    }

    /// <summary>New damage: both models are built again in pieces, and whatever came off goes flying or drops.</summary>
    static readonly int Hands = Math.Clamp(Environment.ProcessorCount / 2, 2, 6);
    void Shatter(Building b)
    {
        var late = _w.Time - b.Harm.When > 2.0 * Math.Max(1, _speed); // a big bang hurts half a street at once: a few houses a frame, each on a core of its own, the outside first and its rooms a frame later
        var hurt = _h.HurtOf(b.Id); if (!late && _h.Pending >= Hands) return; var rooms = hurt is { Within: true }; if (!rooms && !_h.Refresh(b, T)) return; hurt ??= _h.HurtOf(b.Id);
        var _kicks = hurt.Kicks; if (rooms) { hurt.Within = false; _h.Order(_w, b, true); return; } else { if (late) { _h.Exterior(_w, b); hurt.Within = false; _h.Interior(_w, b); } else { _h.Order(_w, b, false); hurt.Within = true; } _kicks.Clear(); if (b.Harm.F is { } f) { foreach (var (p, power) in f.Kicks) _kicks.Add((new(b.ToWorld(p.X, p.Y), b.Z + p.Z), power)); f.Kicks.Clear(); } } if (!late) return; var l = hurt.Shards; var o = new Vector3(b.X0, b.Y0, b.Z);
        { var share = b.Harm.Heaped > 0 ? b.Harm.Heap / b.Harm.Heaped : 0; foreach (var s in l) if (_x.NextSingle() < share) _wreck.Lay(o + s.P, s.H, s.C, b.Id, 1.6f); l.Clear(); }
    }
    /// <summary>Takes in the houses that were rebuilt on the other cores since the last picture, and lets go what has come off them. Before the simulation goes on.</summary>
    public void Collect() => _h.Fetch(_w, j => Burst(j.B));
    void Burst(Building b)
    {
        if (_h.HurtOf(b.Id) is not { } hurt || b.Harm == null) return; var _kicks = hurt.Kicks; var l = hurt.Shards; if (l.Count == 0) return; var o = new Vector3(b.X0, b.Y0, b.Z); float N(float s) => (_x.NextSingle() * 2 - 1) * s;
        _wreck.Wake(b); var thick = Math.Max(3, l.Count / 45); var went = b.Harm.F is { LeanL: >= 0, LeanA: > 0 } ? b.Harm.F : null; var fell = _h.HurtOf(b.Id) is { Razed: true, WasRazed: false }; var turn = Quaternion.Identity; if (went != null) { var a = went.LeanS switch { 0 => b.DirOf(0, -1), 1 => b.DirOf(1, 0), 2 => b.DirOf(0, 1), _ => b.DirOf(-1, 0) }; turn = Quaternion.CreateFromAxisAngle(new(-MathF.Sin(a), MathF.Cos(a), 0), went.LeanA); } for (var i = 0; i < l.Count; i++)
        {
            var s = l[i]; var p = o + s.P; var v = new Vector3(N(0.35f), N(0.35f), N(0.3f)); var spin = 1.6f; var t = b.ToLocal(p.X, p.Y);
            if (went is { } g && g.Rode(s.P.Z)) { var (q, u) = g.Tilted(new(t, s.P.Z), g.LeanA); p = new(b.ToWorld(q.X, q.Y), b.Z + q.Z); var r = b.ToWorld(u.X, u.Y) - b.ToWorld(0, 0); v += new Vector3(r, u.Z) * (0.8f + 0.3f * _x.NextSingle()); s.Q = Quaternion.Normalize(turn * s.Q); spin = 0.7f + g.LeanR; }
            else if (fell) { var (x, y, near) = (0f, 0f, 1.2f); if (t.Y < near) { near = t.Y; y = -1; } if (b.W - t.X < near) { near = b.W - t.X; (x, y) = (1, 0); } if (b.D - t.Y < near) { near = b.D - t.Y; (x, y) = (0, 1); } if (t.X < near) (x, y) = (-1, 0); var r = b.ToWorld(x, y) - b.ToWorld(0, 0); v += new Vector3(r, 0) * (s.P.Z * 0.8f); } // the last walls go over outward, the top of them fastest
            foreach (var (k, power) in _kicks) { var d = p - k; var r = d.Length() + 0.25f; var hard = MathF.Min(15, 11 * power / (0.35f + r * r)) * (0.55f + 0.7f * _x.NextSingle()); if (hard < 0.15f) continue; v += (d / r + new Vector3(N(0.35f), N(0.35f), 0.25f + N(0.3f))) * hard; spin += hard * 1.5f; }
            _wreck.Throw(p, s.H, s.Q, s.C, b.Id, v, new(N(spin), N(spin), N(spin))); if (i % thick == 0 && _bits.Count < 2600) { var dust = (Mat)(s.C >> 24) is Mat.Brick or Mat.Stone or Mat.Plaster; _bits.Add(new Bit { P = p, V = v * 0.15f + new Vector3(N(0.5f), N(0.5f), 0.3f), R = 0.25f, GR = 0.6f, Life = 1.0f + _x.NextSingle() * 1.0f, C = dust ? new(0.66f, 0.58f, 0.52f, 0.30f) : new(0.70f, 0.62f, 0.50f, 0.20f), Stretch = 1, Spin = _x.NextSingle() * 6 }); }
        }
        l.Clear();
    }

    int _watch = -1, _pane; float _lean; // the house being looked into, by which window, and how long one has stood there
    /// <summary>The house whose window the player is standing at, if any. The front of it is lifted away as if one had stepped in.</summary>
    public int Watching => _watch;
    void Watch(Person me, float dt)
    {
        var at = Free || !me.Alive || Zoom > 40 || _w.Busy != null || me.Drawn && me.Weapon is G.Dynamite or G.Blaster or G.Charge ? null : _w.WindowBy(me, _watch >= 0 ? 1.35f : 1.0f); if (at is not { } w || _watch >= 0 && w.b.Id != _watch) { _watch = -1; _lean = 0; if (at == null) return; } var (b, i) = at.Value; _pane = i;
        if (_watch >= 0) return; _lean = _w.Vel.LengthSquared() > 1.2f ? 0 : _lean + dt; if (_lean > 0.18f) { _watch = b.Id; _h.Interior(_w, b); }
    }

    void Buildings(float dt, Person me, Seen mine)
    {
        _since = System.Diagnostics.Stopwatch.GetTimestamp();
        Watch(me, dt);         Peer(dt, me); _wreck.Step(_speed > 0 ? dt * MathF.Min(_speed, 3) : 0); _wreck.Draw(_r, View, Zoom); foreach (var t in _w.Towns) if (t.TipWood + t.TipStone >= 1 && View.Sees(new(t.TipX, t.TipY, _w.HeightAt(t.TipX, t.TipY) + 3), t.TipFire > 0 ? 14 : 5)) _wreck.Tip(_r, t, T, NightK, Zoom, new Vector3(_w.Sky.WindX, _w.Sky.WindY, 0)); var w = _w; var body = new Vector3(mine.X, mine.Y, mine.Z + 0.9f); var k = 1 - MathF.Exp(-dt * 7);
        foreach (var b in w.Buildings)
        {
            var c = new Vector3(b.Center, b.Z + 4); if (!View.Sees(c, MathF.Max(b.W, b.D) * 0.75f + 9)) continue; var at = new Vector3(b.X0, b.Y0, b.Z); var id = (b.Id % 199 + 1) / 200f; var lit = b.Lit ? MathF.Max(NightK, 0.4f) : 0;
            var inside = me.In == b.Id && !Free || _watch == b.Id; if (inside) _left = b.Id; var torn = b.Harm?.F != null && Zoom < 62; if (b.Harm != null) Shatter(b); var m = _h.Exterior(w, b); var order = Vector3.Dot(c, View.Fwd) * -1; var look = _look.GetValueOrDefault(b.Id); var porch = Porch(b, body, dt); var whole = b.Project < 0 && !b.Ruined; if (torn) look = 1;
            var hide = !inside && !Free && !b.Ruined && (InTheWay(b, body, 0.9f) || InTheWay(b, body + new Vector3(0, 0, 0.9f), 0.4f) || me.In >= 0 && b.Id != me.In && OverRoom(b, me)); var fade = _fade.TryGetValue(b.Id, out var f) ? f : 1; fade = Mx.Lerp(fade, inside ? 0 : hide ? 0.24f : 1, inside || b.Id == _left ? 1 - MathF.Exp(-dt * 11) : k); if (fade > 0.985f && !hide && !inside) { _fade.Remove(b.Id); if (b.Id == _left) _left = -1; } else _fade[b.Id] = fade; if (b.Id == _left && hide && fade > 0.22f) _left = -1; // whoever stands behind the house they came out of sees no more of it than of any other
            // the way in is always drawn solid, however thin the rest of the house has become
            if (me.In != b.Id || Free || me.Level < 1) _r.Static(m, Houses.Casing, at, lit, id); if (inside || fade > 0.985f || b.Id == _left) _r.Static(m, Houses.Deck, at, lit, id); else { _r.Ghost(m, Footing, at, lit, id, fade, order + 0.4f); porch = MathF.Min(porch, fade); } if (whole) { Doors(b, m, at, lit, id, dt, !inside && fade > 0.985f); DoorCard(b); }
            if (inside) porch = Within(b, me, mine, at, id, porch); if (porch > 0.985f) _r.Static(m, Houses.Awning, at, lit, id); else if (porch > 0.02f) _r.Ghost(m, Overhead, at, lit, id, porch, order + 0.5f); if (inside && fade < 0.02f) continue;
            var tilt = Tilt(b, at); if (tilt is { } way && b.Harm.F is { } bent)
            {
                var solid = fade > 0.985f; _going.Clear(); _staying.Clear(); foreach (var i in ShellParts) if (i != Houses.High) { var go = Riding(b, i, bent.LeanL); if (!solid) (go ? _going : _staying).Add(i); else if (go) _r.Static(m, i, way, lit, id); else _r.Static(m, i, at, lit, id); }
                if (solid) Rooms(b, at, id); else { _r.Ghost(m, [.. _going], way, lit * 0.6f, id, fade, order); _r.Ghost(m, [.. _staying], at, lit * 0.6f, id, fade, order + 0.1f); }
            }
            else if (fade > 0.985f) { for (var i = 0; i < Houses.Panes; i++) _r.Static(m, i, at, lit, id); _r.Static(m, Houses.Third, at, lit, id); if (look > 0.02f) { _r.Glass(m, Houses.Panes, at, lit, id, Mx.Lerp(1, 0.22f, look)); Rooms(b, at, id); } else { _r.Static(m, Houses.Panes, at, lit, id); _r.Static(m, Houses.Dark, at, lit, id); } _r.Text(m, at, 1); }
            else { if (b.Id == _left && !inside && !hide) Rooms(b, at, id); _r.Ghost(m, ShellParts, at, lit * 0.6f, id, fade, order); _r.Text(m, at, fade * fade); } if (inside) continue;
            if (b.Junk >= 1 && Zoom < 75) _wreck.Kerb(_r, b); if (b.Harm is { Mend: >= 0 }) Site(b); if (b.Done) { Chimney(b); Yard(b); if (b.Kind == BKind.Hideout) CampFire(b); if (lit > 0) { var p = b.ToWorld(b.DoorU + 1.6f, -1.6f); _r.Light(new(p, b.Z + 2.0f), 7.5f, new Vector3(1.0f, 0.60f, 0.26f) * lit * 1.25f); } } else Site(b);
        }
    }

    /// <summary>
    /// The room the player stands in: walls toward the camera are cut down, floors above are lifted away. On the stairs
    /// the next floor comes in gradually. Returns how solid the balcony should be.
    /// </summary>
    float Within(Building b, Person me, Seen mine, Vector3 at, float id, float porch)
    {
        if (!b.Ruined && b.Harm?.F is not { Lost.roof: > 0.12f }) id = Dry(id); var m = _h.Interior(_w, b); var pl = _w.PlanOf(b); var q = b.ToLocal(mine.X, mine.Y); var watch = me.In != b.Id; var on = watch ? 0 : me.Level; var pane = watch ? Shell.Windows(b)[_pane].Side : -1; var up = on + (!watch && pl.OnStairs(q) && on < pl.Levels - 1 ? pl.Rise(q) : 0); var gloom = !b.Lit ? 1 - (watch ? 0.75f : 0.82f) * NightK : 1; var glow = MathF.Max(b.Lit ? 0.6f : 0.25f, NightK) * gloom; var lean = Tilt(b, at); float Shown(int l) => l == 0 ? 1 : Mx.Smooth(l - 0.8f, l - 0.15f, up);
        for (var l = 0; l < pl.Levels; l++)
        {
            var show = Shown(l); if (show < 0.02f) break; if (lean is { } way && l > b.Harm.F.LeanL) { for (var i = 0; i < 5; i++) _r.Static(m, l * Houses.InParts + i, way, glow, id, true, show); continue; } var over = l + 1 < pl.Levels ? Shown(l + 1) : 0; var o = l * Houses.InParts; _r.Static(m, o, at, b.Lit && !b.Bright ? glow : -1, id, true, show); /* with the lamps out nothing on the tables burns */
            for (var s = 0; s < 4; s++) { var a = s switch { 0 => b.DirOf(0, -1), 1 => b.DirOf(1, 0), 2 => b.DirOf(0, 1), _ => b.DirOf(-1, 0) }; var facing = MathF.Cos(a) * View.Fwd.X + MathF.Sin(a) * View.Fwd.Y < 0.02f || s == pane; if (!facing) _r.Static(m, o + 1 + s, at, 0, id, false, show); else { if (over < 0.98f) _r.Static(m, o + 5 + s, at, 0, id, false, show); if (over > 0.02f) _r.Static(m, o + 1 + s, at, 0, id, false, over); } }
            if (!watch && on > l && over > 0.02f) _r.Static(m, o + 9, at, 0, id, false, over);
        }
        if (Shell.Cave(b.Kind)) { Lanterns(b, pl, mine); return porch; } _r.Text(m, at, 1); var z = b.Z + 0.25f + up * World.LevelH; var warm = b.Bright ? new Vector3(1.0f, 0.84f, 0.62f) * 1.12f : new Vector3(1.0f, 0.66f, 0.34f); if (b.Bright && _w.T(b.Town) is { } own) warm *= World.Glow(own, _w.Time); for (var i = 0; i < Math.Max(1, b.D / 6); i++) { var p = b.ToWorld(b.W * (i % 2 == 0 ? 0.35f : 0.65f), b.D * (i + 0.5f) / Math.Max(1, b.D / 6)); _r.Light(new(p, z + 2.3f), 8.5f, warm * (0.25f + 1.35f * MathF.Max(NightK, b.Lit ? 0.5f : 0)) * gloom); if (b.Hook != -1) { var h = Place(p.X, p.Y, z + 2.2f, b.Id); _r.Put(_m.HungBulb, h); _r.Put(_m.BulbLit, h, b.Bright ? 0xFFFFFFFF : Models.Tint(0xB8C0BC), b.Bright ? MathF.Max(NightK, 0.4f) : 0); } }
        Fires(b, pl, on, true); if (b.Kind == BKind.Power && _w.DynamoOf(b) is >= 0 and var dy && !World.InBits(b, dy)) { var it = pl.Items[dy]; var t = _w.T(b.Town); _spin = Mx.Lerp(_spin, t is { PowerOn: true } ? 7.5f : 0, 1 - MathF.Exp(-_f.Dt * 0.9f)); _wheel = (_wheel + _spin * _f.Dt) % MathF.Tau; var at2 = b.ToWorld(it.U - 0.35f, it.V - 0.55f); _r.Put(_m.Flywheel, Matrix4x4.CreateRotationY(_wheel) * Place(at2.X, at2.Y, b.Z + 0.25f + 1.10f, b.DirOf(1, 0)), 0xFFFFFFFF); }
        return pl.Balcony ? MathF.Max(porch * (on == 0 ? 0.4f : 1), Shown(1)) : porch;
    }

    /// <summary>Under the rock it is night at any hour. There is what falls in at the mouth, the lanterns while somebody keeps them, and the stub of candle one carries oneself.</summary>
    void Lanterns(Building b, Layout pl, Seen mine)
    {
        var z = b.Z + 0.25f; var mouth = b.ToWorld(b.DoorU, 0.6f); var day = _r.SkyCol * 2.2f + _r.SunCol * 0.35f; _r.Light(new(mouth, z + 1.7f), 6.5f, day); if (!b.Lit) _r.Light(new(mine.X, mine.Y, z + 1.5f), 4.6f, new Vector3(1, 0.62f, 0.30f) * (0.62f + 0.05f * MathF.Sin(T * 9)));
        else foreach (var f in pl.Items) if (f.Kind == Furn.Lantern) { var p = b.ToWorld(f.U + 0.2f, f.V); var lick = 0.92f + 0.08f * MathF.Sin(T * 7 + f.V * 5); _r.Put(_m.Blaze, Place(p.X, p.Y, z + 1.35f, 0, new Vector3(0.05f, 0.05f, 0.09f * lick)), 0xFFFFFFFF, 1); _r.Light(new(p, z + 1.75f), 6.4f, new Vector3(1.0f, 0.62f, 0.30f) * 1.75f * lick); }
    }

    /// <summary>What burns in the stoves and hearths, while anybody keeps them going.</summary>
    void Fires(Building b, Layout pl, int on, bool glow)
    {
        if (!b.Burns) return; foreach (var f in pl.Items)
        {
            if (f.Level != on || f.Kind is not (Furn.Stove or Furn.Fireplace or Furn.Forge or Furn.Furnace or Furn.Oven)) continue; float c = MathF.Cos(f.Rot), s = MathF.Sin(f.Rot), z = b.Z + 0.25f + on * World.LevelH, lick = 0.85f + 0.15f * MathF.Sin(T * 11 + f.U * 3) + 0.08f * MathF.Sin(T * 23 + f.V);
            var ha = (f.Kind == Furn.Fireplace ? MathF.Abs(c) * f.W + MathF.Abs(s) * f.D : f.W) / 2; Vector2 at; Vector3 size; float h;
            switch (f.Kind)
            {
                case Furn.Stove: at = new(f.U + c * (ha + 0.022f), f.V + s * (ha + 0.022f)); size = new(0.02f, 0.26f, 0.17f * lick); h = 0.40f; break;
                case Furn.Fireplace: at = new(f.U + c * (-ha + 0.3f), f.V + s * (-ha + 0.3f)); size = new(0.17f, 0.52f, 0.50f * lick); h = 0.36f; break;
                case Furn.Forge: at = new(f.U, f.V); size = new(f.W * 0.52f, f.D * 0.48f, 0.26f * lick); h = 0.92f; break;
                default: at = new(f.U, f.V - f.D / 2 - 0.03f); size = new(0.70f, 0.10f, 0.42f * lick); h = 0.72f; break;
            }
            var p = b.ToWorld(at.X, at.Y); _r.Put(_m.Blaze, Place(p.X, p.Y, z + h, f.Kind is Furn.Stove or Furn.Fireplace ? b.DirOf(c, s) : b.DirOf(1, 0), size), 0xFFFFFFFF, 1); if (glow) _r.Light(new(p, z + 0.8f), 5, new Vector3(1, 0.45f, 0.15f) * lick);
        }
    }
    /// <summary>A card by the shop door: cream when somebody will serve you, red when nobody will.</summary>
    void DoorCard(Building b)
    {
        if (Zoom > 34 || !b.Done || b.Ruined || b.Biz is null || !World.Fronted(b.Kind) || b.Harm is { Door: <= 0 }) return; var (w, h, _, _) = Shell.DoorOf(b); var p = b.ToWorld(b.DoorU + w / 2 + 0.33f, -0.075f); var open = _w.OpenNow(b) && _w.Staffed(b); _r.Put(open ? _m.CardOpen : _m.CardShut, Place(p.X, p.Y, b.Z + 0.25f + MathF.Min(1.62f, h - 0.4f), b.DirOf(1, 0)), 0xFFFFFFFF, b.Lit ? NightK * 0.4f : 0);
    }

    void Chimney(Building b)
    {
        if (b.Smoke <= 0.02f || Zoom > 70 || Houses.Flue(b) is not { } f) return; var big = b.Kind is BKind.Foundry or BKind.Power or BKind.Kiln; var black = big || b.Kind is BKind.Blacksmith; var wind = new Vector2(_w.Sky.WindX, _w.Sky.WindY); var blow = _w.Sky.Wind; var life = big ? 10f : 7.7f; var rise = (big ? 12f : 6.2f) / (1 + blow * (big ? 0.16f : 0.26f)); var reach = life * 0.62f; var n = (int)((big ? 14 : 7) + MathF.Min(14, blow * (big ? 1.9f : 1.7f)));
        // hot smoke goes straight up; then the wind takes it, and the harder it blows the flatter and longer the plume lies
        for (var i = 0; i < n; i++) { var a = (T / life + i / (float)n + b.Id * 0.37f) % 1; var gust = MathF.Sin(T * 1.3f - a * 7 + b.Id) * 0.10f * blow * a; var p = f + new Vector3(MathF.Sin(T * 0.7f + i * 3) * 0.25f * a, MathF.Cos(T * 0.6f + i * 2) * 0.25f * a, rise * MathF.Pow(a, 0.62f) + gust * 0.7f) + new Vector3(wind * reach * (a * a * 0.45f + a * 0.55f) * (1 + gust * 0.25f), 0); var thin = (1 - a) * Mx.Sat(b.Smoke) / (1 + blow * 0.035f); _r.Puffs.Add(new Puff { P = p, R = (big ? 0.7f : 0.22f) + a * (big ? 3.2f : 1.3f) * (1 + blow * 0.05f), C = black ? new(0.27f, 0.26f, 0.25f, 0.50f * thin) : new(0.72f, 0.70f, 0.68f, 0.34f * thin), Spin = i * 1.7f + a, Stretch = 1 }); }
    }

    /// <summary>The yard of a lumber camp: the log deck, a steam saw squaring trunks, two trestles for the broadaxe and the lumber waiting for a wagon.</summary>
    void Camp(Building b, Put6 at, int logs, int lumber)
    {
        if (b.Yard == 0) { for (var i = 0; i < Math.Min(3, (logs + 17) / 18); i++) at(_m.LogPile, b.W + 1.6f, 2 + i * 4, MathF.PI / 2, 1, 0xFFFFFFFF, 0); return; }
        float U(float x) => b.Yard > 0 ? b.W + x : -x; const uint W = 0xFFFFFFFF; const float Q = MathF.PI / 2; var flip = b.Yard > 0 ? 0 : MathF.PI; for (var i = 0; i < Math.Min(2, (logs + 24) / 25); i++) at(_m.LogPile, U(1.6f), 2.2f + i * 4.2f, Q, 1, W, 0);
        for (var i = 0; i < Math.Min(4, (lumber + 14) / 15); i++) at(_m.BeamPile, U(3.4f + i * 1.7f), -1.2f, Q, 0.95f, W, 0); at(_m.Dust, U(4.4f), 1.4f, 1, 0.8f, W, 0); at(_m.Dust, U(6.1f), 7.9f, 0, 0.6f, W, 0);
        bool saw = false; int hew = 0; foreach (var s in b.Biz.Slots) if (_w.P(s.Worker) is { Alive: true, In: < 0 } p && Vector2.DistanceSquared(p.Pos, b.Center) < 300) { if (p.Pose == Pose.Work && b.Biz.Progress > 0) saw = true; if (p.Pose == Pose.Chop) hew++; }
        at(_m.SawBench, U(5.5f), 3.5f, flip, 1, W, 0); at(_m.Boiler, U(8.5f), 4.6f, 0, 1, W, 0); at(_m.LeanTo, U(8.5f), 3.9f, flip, 1, W, 0); var mid = b.ToWorld(U(5.5f), 3.5f); var z = _w.HeightAt(mid.X, mid.Y); var turn = b.DirOf(1, 0); var id = (b.Id % 199 + 1) / 200f;
        _r.Put(_m.Blade, Matrix4x4.CreateRotationX(saw ? T * 41 : 0.3f) * Place(mid.X, mid.Y, z + 0.78f, turn), W, 0, id); var go = saw ? T * 0.28f % 1 : 0.15f; var along = b.ToWorld(U(5.5f), 3.5f + (go - 0.5f) * 2.0f); if (logs > 0) _r.Put(_m.LogOne, Place(along.X, along.Y, z + 0.94f, turn + Q, new Vector3(2.0f, 0.17f, 0.17f)), W, 0, id);
        if (saw) { if (_x.NextSingle() < 0.5f && _bits.Count < 3000) _bits.Add(new Bit { P = new Vector3(mid.X, mid.Y, z + 1.1f), V = new(_x.NextSingle() * 1.8f - 0.9f, _x.NextSingle() * 1.8f - 0.9f, 0.9f + _x.NextSingle()), R = 0.03f, GR = 0.05f, Life = 0.9f, C = new(0.88f, 0.74f, 0.50f, 0.9f), Kind = 2, Grav = 7, Floor = z }); var top = b.ToWorld(U(8.5f), 5.15f); for (var i = 0; i < 9; i++) { var a = (T * 0.16f + i / 9f) % 1; _r.Puffs.Add(new Puff { P = new Vector3(top.X, top.Y, z + 4.3f + a * 4.5f) + new Vector3(_w.Sky.WindX, _w.Sky.WindY, 0) * a * a * 2.4f, R = 0.2f + a * 1.1f, C = new(0.55f, 0.53f, 0.51f, 0.40f * (1 - a)), Spin = i * 1.7f + a, Stretch = 1 }); } }
        foreach (var x in new[] { 4.5f, 7.5f }) { at(_m.Trestle, U(x), 8.5f, 0, 1, W, 0); if (logs > 2) { var q = b.ToWorld(U(x), 8.5f); _r.Put(hew > 0 ? _m.LogOne : _m.LogOne, Place(q.X, q.Y, _w.HeightAt(q.X, q.Y) + 0.78f, turn, new Vector3(2.3f, 0.17f, 0.17f)), W, 0, id); } }
    }
    delegate void Put6(int model, float u, float v, float turn, float scale, uint tint, float up);

    /// <summary>Goods standing in the yard are drawn from what the business really has in stock.</summary>
    void Yard(Building b)
    {
        if (Zoom > 48) return; var h = b.Seed; const uint White = 0xFFFFFFFF; var id = (b.Id % 199 + 1) / 200f;
        void At(int m, float u, float v, float turn = 0, float s = 1, uint tint = White, float up = 0) { var p = b.ToWorld(u, v); if (_w.BuildingAt(p.X, p.Y, 0.1f) is { } o && o != b) return; _r.Put(m, Place(p.X, p.Y, (v < 0 && v > -2.1f && b.Spec.Porch ? b.Z + 0.18f : _w.HeightAt(p.X, p.Y)) + up, b.DirOf(1, 0) + turn, s), tint, 0, id); }
        int St(G g) => b.Stock[(int)g]; int Piles(int n, int per) => Math.Min(3, (n + per - 1) / per); const float Q = MathF.PI / 2;
        switch (b.Kind)
        {
            case BKind.Sawmill: for (var i = 0; i < Piles(St(G.Lumber) + St(G.Log), 22); i++) At(i == 0 && St(G.Lumber) < 4 ? _m.LogPile : _m.BeamPile, 2.2f + i * 4, b.D + 1.5f); At(_m.Dust, -1.5f, b.D - 3, 0.4f, 1.1f); At(_m.Dust, -1.2f, b.D - 5.4f, 2, 0.7f); for (var i = 0; i < Piles(St(G.Plank), 90); i++) At(_m.PlankPile, b.W + 1.1f, 3 + i * 3.6f, Q); break; case BKind.LumberCamp: Camp(b, At, St(G.Log), St(G.Lumber)); break;
            case BKind.CoalMine: case BKind.IronMine: case BKind.CopperMine: case BKind.GoldMine: { var ore = b.Kind switch { BKind.CoalMine => G.Coal, BKind.IronMine => G.IronOre, BKind.CopperMine => G.CopperOre, _ => G.GoldOre }; var tint = b.Kind switch { BKind.CoalMine => Models.Tint(0x2E2C2C), BKind.IronMine => Models.Tint(0x8A5844), BKind.CopperMine => Models.Tint(0x6E8A72), _ => Models.Tint(0xB09A62) }; for (var i = 0; i < Piles(St(ore), 40); i++) At(_m.OreHeap, -1.6f, 1.5f + i * 2.8f, i, 1.0f, tint); break; }
            case BKind.Quarry: for (var i = 0; i < Piles(St(G.Stone), 50); i++) At(_m.OreHeap, -1.6f, 1.5f + i * 2.8f, i, 1.1f, Models.Tint(0xA8A094)); break; case BKind.ClayPit: for (var i = 0; i < Piles(St(G.Clay), 50); i++) At(_m.OreHeap, -1.6f, 1.5f + i * 2.8f, i, 1.1f, Models.Tint(0xA86A48)); break;
            case BKind.Kiln: for (var i = 0; i < Piles(St(G.Brick), 60); i++) At(_m.BrickPile, 1.2f + i * 1.8f, b.D + 1.0f); for (var i = 0; i < Piles(St(G.CutStone), 40); i++) At(_m.BrickPile, 7 + i * 1.8f, b.D + 1.0f, 0, 1, Models.Tint(0xFFF0E0)); break; case BKind.Foundry: for (var i = 0; i < Piles(St(G.Coal), 40); i++) At(_m.OreHeap, 3 + i * 2.8f, b.D + 1.5f, 0, 1, Models.Tint(0x2E2C2C)); break; case BKind.Power: for (var i = 0; i < Piles(St(G.Coal), 25); i++) At(_m.OreHeap, 6 + i * 2.6f, b.D + 1.5f, 0, 0.9f, Models.Tint(0x2E2C2C)); break;
            case BKind.Carpenter: for (var i = 0; i < Piles(St(G.Plank), 70); i++) At(_m.PlankPile, 2 + i * 3.6f, b.D + 1.0f); break; case BKind.Livery: for (var i = 0; i < Piles(St(G.Hay), 20) * 2; i++) At(_m.Hay, b.W + 0.7f, 2 + i * 1.1f, Q); At(_m.Trough, b.DoorU + 4.8f, -1.2f); At(_m.Hitch, b.DoorU - 4.6f, -1.6f); break;
            case BKind.Saloon: case BKind.Store: case BKind.Sheriff: case BKind.Hotel: case BKind.Bank: At(_m.Hitch, b.DoorU + 3.4f, -2.7f); if (h % 2 == 0) At(_m.Trough, b.DoorU - 3.2f, -2.8f); if (b.Kind is BKind.Saloon or BKind.Store) { At(_m.Barrel, 0.55f, -0.45f); At(_m.Barrel, 1.2f, -0.5f, 0, 0.9f); } if (b.Kind == BKind.Store) { At(_m.CrateBox, b.W - 0.7f, -0.6f); if (St(G.Plank) + St(G.Furniture) > 0) At(_m.CrateBox, b.W - 0.7f, -0.6f, 0.3f, 0.75f, White, 0.72f); } if (b.Kind is BKind.Saloon or BKind.Sheriff or BKind.Hotel) At(_m.Bench, b.W - 2.6f, -0.35f, -Q, 0.9f); break;
            case BKind.Station: for (var i = 0; i < 4; i++) At(i % 2 == 0 ? _m.CrateBox : _m.Barrel, 1 + i * 0.95f, -0.7f, i * 0.3f, 0.95f); At(_m.Bench, b.W - 3.2f, -0.35f, -Q); At(_m.Bench, b.W - 5.6f, -0.35f, -Q); break; case BKind.Undertaker: if (St(G.Coffin) > 0) At(_m.Coffin, b.W - 1.4f, -0.8f, 0, 0.95f); break; case BKind.Distillery: for (var i = 0; i < Math.Min(6, St(G.Whiskey) / 8); i++) At(_m.Barrel, 1 + i % 3 * 0.75f, b.D + 0.6f + i / 3 * 0.75f); break; case BKind.Blacksmith: At(_m.Wheel, b.W + 0.2f, 2.4f, Q, 0.6f, White, 0.6f); At(_m.Barrel, b.DoorU - 2.3f, -0.6f); break;
            case BKind.Junk: At(_m.Wheel, b.W + 0.25f, 1.6f, Q, 0.75f, White, 0.75f); At(_m.Wheel, b.W + 0.30f, 2.9f, Q, 0.6f, Models.Tint(0xB0A090), 0.6f); At(_m.CrateBox, 1.0f, -0.8f, 0.2f); At(_m.CrateBox, 1.1f, -0.8f, 0.5f, 0.75f, White, 0.72f); At(_m.Barrel, 2.0f, -0.7f); At(_m.OreHeap, b.W + 2.2f, 5.6f, 1.2f, 0.9f, Models.Tint(0x7A4C36)); At(_m.OreHeap, b.W + 2.6f, 8.6f, 2.6f, 0.7f, Models.Tint(0x5A5C5E)); At(_m.Trough, b.W + 1.6f, 11.2f, 0.4f); At(_m.PlankPile, 3, b.D + 1.1f); At(_m.Barrel, -0.7f, 3.0f); At(_m.Barrel, -0.7f, 3.8f, 0, 0.9f, Models.Tint(0xB08868)); At(_m.CrateBox, -0.9f, 6.2f, 0.3f); break;
            case BKind.Mill: for (var i = 0; i < Math.Min(5, St(G.Flour) / 20); i++) At(_m.Sack, 1.2f + i * 0.7f, -0.6f, i, 1.1f, White, 0.18f); break;
            case BKind.Farm: case BKind.Ranch: case BKind.Cabin: case BKind.House: case BKind.TallHouse: case BKind.Trapper: case BKind.Boarding: case BKind.Hideout: if (h % 3 != 0 || b.Spec.Walls == Walls.Log) At(_m.Firewood, -0.45f, 2.2f, Q); if (h % 5 == 0) At(_m.Barrel, b.W + 0.45f, 1.0f); if (b.Kind is BKind.Farm or BKind.Ranch) { At(_m.Trough, -2.5f, b.D + 1); for (var i = 0; i < Piles(St(G.Hay), 25) * 2; i++) At(_m.Hay, 1 + i * 1.1f, b.D + 0.8f); } if (b.Spec.Porch && h % 4 == 1) At(_m.Bench, 1.7f, -0.35f, -Q, 0.85f); if (b.Kind == BKind.Hideout) { At(_m.CrateBox, 1, -1.2f, 0.4f); At(_m.Barrel, 2, -1.1f); } break;
        }
        if (b.Smoke > 0.02f && b.Kind == BKind.Hideout && NightK > 0.3f) _r.Light(new(b.DoorOut, b.Z + 1.2f), 8, new Vector3(1, 0.5f, 0.2f) * 1.3f);
    }

    /// <summary>The fire in front of a camp, the blankets round it while there is no roof, and the bottles they shoot at.</summary>
    void CampFire(Building b)
    {
        if (Zoom > 60) return; var id = (b.Id % 199 + 1) / 200f; var up = b.Project < 0; var own = _w.Camp == b; var f = _w.Fire(b); var z = _w.HeightAt(f.X, f.Y); _r.Put(_m.Campfire, Place(f.X, f.Y, z, b.Seed, 1.15f), 0xFFFFFFFF, 0, id);
        if (own && !up) { var l = _w.Hands(); for (var i = 0; i < l.Count; i++) { var q = _w.Bedroll(b, i); var to = f - q; _r.Put(_m.Bedroll, Place(q.X, q.Y, _w.HeightAt(q.X, q.Y) + 0.01f, MathF.Atan2(to.Y, to.X), 1), Models.Tint(new[] { 0x8A3A30, 0x3E5470, 0x6A6A4A, 0x7A5A3A, 0x5A4A5E }[l[i].Id % 5]), 0, id); } } if (own && up) for (var i = 0; i < 3; i++) { var q = World.MarkAt(b, i); if (_w.BuildingAt(q.X, q.Y, 0.3f) == null) _r.Put(_m.Mark, Place(q.X, q.Y, _w.HeightAt(q.X, q.Y), b.DirOf(1, 0) + MathF.PI / 2, 1), 0xFFFFFFFF, 0, id); }
        var k = 0; foreach (var p in _w.PeopleNear(f.X, f.Y, 16)) if (p.Alive && p.In < 0) k++; var warm = (NightK > 0.15f || Heat_ < 9 || !up) && (k > 0 || up && b.Smoke > 0.02f) ? 1 - 0.8f * Mx.Sat(_w.Sky.Rain * 1.5f) : 0; if (warm < 0.05f) return; var t = T; var g = new Vector3(f.X, f.Y, z); var wind = new Vector3(_w.Sky.WindX, _w.Sky.WindY, 0);
        for (var i = 0; i < 13; i++) { var a = (t * (0.8f + 0.5f * Mx.Hash01(i, 1, 5)) + Mx.Hash01(i, 2, 5)) % 1; var o = Mx.Hash01(i, 3, 5) * 0.24f; var an = i * 2.4f; _r.Puffs.Add(new Puff { P = g + new Vector3(MathF.Cos(an) * o, MathF.Sin(an) * o, 0.12f + a * 0.85f * warm) + wind * a * a * 0.12f, R = (0.17f + 0.08f * Mx.Hash01(i, 4, 5)) * (1 - a * 0.75f), C = new(1, 0.72f - 0.42f * a, 0.22f - 0.16f * a, 0.85f * (1 - a) * warm), Kind = 1, Glow = 3.0f * (1 - a) + 0.6f, Spin = i + t * 2, Stretch = 1.5f }); }
        for (var i = 0; i < 9; i++) { var a = (t * 0.10f + i / 9f) % 1; _r.Puffs.Add(new Puff { P = g + new Vector3(MathF.Sin(t * 0.6f + i * 3) * 0.3f * a, MathF.Cos(t * 0.5f + i * 2) * 0.3f * a, 0.9f + a * 6.5f) + wind * a * a * 3, R = 0.18f + a * 1.1f, C = new(0.42f, 0.41f, 0.40f, 0.26f * (1 - a) * warm), Spin = i * 1.7f + a, Stretch = 1 }); }
        _r.Light(g + new Vector3(0, 0, 0.9f), 9, new Vector3(1, 0.52f, 0.20f) * warm * (0.75f + 0.18f * MathF.Sin(t * 13) * MathF.Sin(t * 7.3f)) * (0.35f + 1.35f * NightK));
    }

    /// <summary>A plot being built on shows the materials that have actually arrived.</summary>
    void Site(Building b)
    {
        if (b.Kind == BKind.Hideout) CampFire(b);
        if (b.Site < 0 || Zoom > 55) return; var id = (b.Id % 199 + 1) / 200f; var n = 0; void Pile(int m, int have, int per, float s, uint tint) { for (var i = 0; i < Math.Min(2, (have + per - 1) / per); i++) { var p = b.ToWorld(1.5f + n * 3.3f % Math.Max(3, b.W - 1), -2.0f - n * 3.3f / Math.Max(3, b.W - 1) % 1); n++; _r.Put(m, Place(p.X, p.Y, _w.HeightAt(p.X, p.Y), b.DirOf(1, 0), s), tint, 0, id); } }
        Pile(_m.PlankPile, b.Stock[(int)G.Plank], 45, 0.85f, 0xFFFFFFFF); Pile(_m.BrickPile, b.Stock[(int)G.Brick] + b.Stock[(int)G.Stone] + b.Stock[(int)G.CutStone], 80, 1, 0xFFFFFFFF); Pile(_m.LogPile, b.Stock[(int)G.Log], 14, 0.8f, 0xFFFFFFFF); Pile(_m.CrateBox, b.Stock[(int)G.Nails] + b.Stock[(int)G.Glass] + b.Stock[(int)G.Iron], 60, 0.8f, 0xFFFFFFFF);
    }

    /// <summary>What the player is about to set down at home, drawn where it would stand, or the piece under the hand.</summary>
    public (Building b, FurnItem f)? Fitting; public bool FitOk; Model _piece; (int b, Furn k, float w, float d, float rot) _pieceOf; static readonly List<int> One = [0];
    void Sketch()
    {
        var (b, f) = Fitting.Value; var key = (b.Id, f.Kind, f.W, f.D, f.Rot); if (_piece == null || key != _pieceOf) { _r.Free(_piece); _piece = _h.Single(_w, b, f); _pieceOf = key; }
        var o = b.ToWorld(f.U, f.V) - b.ToWorld(0, 0); var z = b.Z + Shell.Floor + f.Level * World.LevelH + 0.012f; _r.Ghost(_piece, One, new(b.X0 + o.X, b.Y0 + o.Y, z), 0.6f, 0.5f, 0.72f, -1e4f, FitOk ? Models.Tint(0xB8F0B0) : Models.Tint(0xF09080));
        var col = FitOk ? new Vector4(0.45f, 0.85f, 0.5f, 0.6f) : new Vector4(0.95f, 0.35f, 0.25f, 0.6f); float w = f.W / 2 + 0.04f, d = f.D / 2 + 0.04f; void Dot(float x, float y) { var p = b.ToWorld(f.U + x, f.V + y); _r.Puffs.Add(new Puff { P = new(p, z + 0.03f), R = 0.07f, C = col, Kind = 1, Glow = 1.8f, Stretch = 1 }); }
        for (var x = -w; x < w; x += 0.12f) { Dot(x, -d); Dot(x, d); } for (var y = -d; y < d; y += 0.12f) { Dot(-w, y); Dot(w, y); }
    }
    void Blueprint()
    {
        var b = Placing; b.Z = _w.HeightAt(b.Center.X, b.Center.Y); _r.Ghost(_h.Exterior(_w, b), WholeParts, new(b.X0, b.Y0, b.Z), 0, 0.5f, 0.62f, -1e4f, PlacingOk ? Models.Tint(0xB8F0B0) : Models.Tint(0xF09080)); var col = PlacingOk ? new Vector4(0.45f, 0.85f, 0.5f, 0.55f) : new Vector4(0.95f, 0.35f, 0.25f, 0.55f); for (var u = 0f; u <= b.W; u += 0.5f) foreach (var v in new[] { 0f, b.D }) Dot(b.ToWorld(u, v)); for (var v = 0f; v <= b.D; v += 0.5f) foreach (var u in new[] { 0f, b.W }) Dot(b.ToWorld(u, v)); for (var u = b.DoorU - 0.8f; u <= b.DoorU + 0.8f; u += 0.3f) for (var v = 0f; v > -2; v -= 0.4f) if (MathF.Abs(u - b.DoorU) < 0.8f + v * 0.35f) Dot(b.ToWorld(u, v));
        void Dot(Vector2 p) => _r.Puffs.Add(new Puff { P = new(p, _w.HeightAt(p.X, p.Y) + 0.25f), R = 0.3f, C = col with { W = 0.85f }, Kind = 1, Glow = 1.8f, Stretch = 1 });
    }

    // ------------------------------------------------------------------ rails, wires, lamps, signs, graves

    void Lines()
    {
        var w = _w; if (w.RailX.Count < 2) { Mains(); return; } if (_railZ.Length == 0) { NewLines(); return; } for (var s = 1f; s < w.RailLen; s += 2)
        {
            var (p, d) = w.RailAt(s); var z = RailZ(s); if (!View.Sees(new(p.X, p.Y, z), 3)) continue; var dz = RailZ(s + 1) - RailZ(s - 1); _r.Put(_m.RailPiece, Shear(dz / 2) * Place(p.X, p.Y, z, d), 0xFFFFFFFF); if (Zoom < 60) for (var i = 0; i < 3; i++) { var q = s - 0.66f + i * 0.66f; var (tp, td) = w.RailAt(q); _r.Put(_m.Tie, Place(tp.X, tp.Y, RailZ(q), td + 0.03f * MathF.Sin(q * 9)), Models.Tint(0xFFFFFF, 0.85f + 0.2f * Mx.Hash01((int)(q * 3), 4))); }
            var gz = w.HeightAt(Math.Clamp(p.X, 1, World.S - 2), Math.Clamp(p.Y, 1, World.S - 2)); if (z - gz > 0.45f && (int)(s / 2) % 2 == 0) { var side = new Vector2(-MathF.Sin(d), MathF.Cos(d)); foreach (var q in new[] { -1.1f, 1.1f }) _r.Put(_m.Pile, Place(p.X + side.X * q, p.Y + side.Y * q, z - 0.02f, 0, new Vector3(1, 1, (z - gz + 0.6f) / 2.6f)), 0xFFFFFFFF); _r.Put(_m.BridgeRail, Place(p.X, p.Y, z - 0.95f, d + MathF.PI / 2, new Vector3(2.6f, 1.6f, 0.9f)), 0xFFFFFFFF); }
        }
        for (var i = 0; i < _poles.Count; i++) { var a = _poles[i]; if (a.id == 0) continue; if (View.Sees(a.p + new Vector3(0, 0, 3), 5)) _r.Put(_m.Pole, Place(a.p.X, a.p.Y, a.p.Z, a.dir), 0xFFFFFFFF); if (Zoom > 45 || i + 1 >= _poles.Count || _poles[i + 1].id == 0) continue; var b = _poles[i + 1]; var mid = (a.p + b.p) / 2; if (!View.Sees(mid, 22)) continue; var dd = b.p - a.p; var len = new Vector2(dd.X, dd.Y).Length(); if (len > 60) continue; if (w.Cuts.Count > 0 && w.CutAt(a.id - 1) is { } cut) { Loose(a.p, b.p, cut); continue; } _r.Put(_m.Wire[Models.Thick(Zoom)], Matrix4x4.CreateScale(len, 1, 1) * Shear(dd.Z / len) * Place(a.p.X, a.p.Y, a.p.Z, MathF.Atan2(dd.Y, dd.X)), 0xFFFFFFFF); }
        Mains(); _f.NightK = NightK; for (var i = 0; i < w.TrainN; i++) { var t = w.TrainNo(i); _f.Train(w, t, RailZ, View, RailNow(t, _alpha)); }
    }

    /// <summary>Where the wire was cut, or the wind had it: two ends in the grass, one from each pole.</summary>
    void Loose(Vector3 a, Vector3 b, Cut c) { foreach (var (p, q) in new[] { (a, b), (b, a) }) { var d = q - p; var gz = _w.HeightAt(Math.Clamp(p.X + d.X * 0.12f, 1, World.S - 2), Math.Clamp(p.Y + d.Y * 0.12f, 1, World.S - 2)); _r.Put(_m.WireEnd[Models.Thick(Zoom)], Shear((gz - p.Z) / 4.5f) * Place(p.X, p.Y, p.Z, MathF.Atan2(d.Y, d.X)), 0xFFFFFFFF); } }

    readonly HashSet<int> _stretch = new(), _poleDone = new(); readonly Dictionary<int, (Vector3 p, float dir, bool ok)> _poleAt = new();
    /// <summary>The line on land that was made from a chart: only what is in the picture, found by the tiles it crosses. The land was graded for it, so its bed is known without looking at the ground.</summary>
    void NewLines()
    {
        var w = _w; _stretch.Clear(); _poleDone.Clear(); foreach (var t in _vis) foreach (var i in w.RailsIn((int)t.X >> 6, (int)t.Y >> 6)) _stretch.Add(i); foreach (var i in _stretch)
        {
            var (s0, s1) = w.RailSpan(i); for (var s = MathF.Ceiling((s0 - 1) / 2) * 2 + 1; s < s1; s += 2)
            {
                var (p, d) = w.RailAt(s); var z = RailZ(s); if (!View.Sees(new(p.X, p.Y, z), 7)) continue; Bed(s, p, d, 0, z); if (w.Siding(s) is > 0.3f and var off) { var side = new Vector2(-MathF.Sin(d), MathF.Cos(d)); Bed(s, p + side * off, d + MathF.Atan((w.Siding(s + 1) - w.Siding(s - 1)) / 2), 1, z); }
                if (p.X < 1 || p.Y < 1 || p.X > World.S - 2 || p.Y > World.S - 2) continue; var gz = w.HeightAt(p.X, p.Y); if (z - gz > 0.45f && (int)(s / 2) % 2 == 0) { var side = new Vector2(-MathF.Sin(d), MathF.Cos(d)); foreach (var q in new[] { -1.1f, 1.1f }) _r.Put(_m.Pile, Place(p.X + side.X * q, p.Y + side.Y * q, z - 0.02f, 0, new Vector3(1, 1, (z - gz + 0.6f) / 2.6f)), 0xFFFFFFFF); _r.Put(_m.BridgeRail, Place(p.X, p.Y, z - 0.95f, d + MathF.PI / 2, new Vector3(2.6f, 1.6f, 0.9f)), 0xFFFFFFFF); }
            }
            for (var k = Math.Max(0, (int)((s0 - 12) / 38) - 1); 12 + k * 38 < s1 + 38 && 12 + k * 38 < w.RailLen; k++)
            {
                if (!_poleDone.Add(k)) continue; var a = PoleNo(k); if (!a.ok) continue; if (View.Sees(a.p + new Vector3(0, 0, 3), 5)) _r.Put(_m.Pole, Place(a.p.X, a.p.Y, a.p.Z, a.dir), 0xFFFFFFFF); if (Zoom > 45 || 12 + (k + 1) * 38 >= w.RailLen) continue; var rough = w.RailAt(12 + k * 38 + 19).p; if (!View.Sees(new(rough.X, rough.Y, a.p.Z + 4), 24)) continue; var b = PoleNo(k + 1); if (!b.ok) continue;
                var dd = b.p - a.p; var len = new Vector2(dd.X, dd.Y).Length(); if (len > 60) continue; if (w.Cuts.Count > 0 && w.CutAt(k) is { } cut) { Loose(a.p, b.p, cut); continue; } _r.Put(_m.Wire[Models.Thick(Zoom)], Matrix4x4.CreateScale(len, 1, 1) * Shear(dd.Z / len) * Place(a.p.X, a.p.Y, a.p.Z, MathF.Atan2(dd.Y, dd.X)), 0xFFFFFFFF);
            }
        }
        Mains(); _f.NightK = NightK; for (var i = 0; i < w.TrainN; i++) { var t = w.TrainNo(i); _f.Train(w, t, RailZ, View, RailNow(t, _alpha)); }
        void Bed(float s, Vector2 p, float d, int salt, float z) { var dz = RailZ(s + 1) - RailZ(s - 1); _r.Put(_m.RailPiece, Shear(dz / 2) * Place(p.X, p.Y, z, d), 0xFFFFFFFF); if (Zoom < 60) for (var i = 0; i < 3; i++) { var q = i * 0.66f - 0.66f; var (sn, cs) = MathF.SinCos(d); _r.Put(_m.Tie, Place(p.X + cs * q, p.Y + sn * q, RailZ(s + q), d + 0.03f * MathF.Sin((s + q) * 9 + salt)), Models.Tint(0xFFFFFF, 0.85f + 0.2f * Mx.Hash01((int)((s + q) * 3), 4 + salt))); } }
    }
    (Vector3 p, float dir, bool ok) PoleNo(int k)
    {
        if (_poleAt.TryGetValue(k, out var o)) return o; var (p, d) = _w.RailAt(12 + k * 38); var q = p + new Vector2(MathF.Sin(d), -MathF.Cos(d)) * 5.2f; if (q.X < 3 || q.Y < 3 || q.X > World.S - 3 || q.Y > World.S - 3) return _poleAt[k] = default; return _poleAt[k] = (new(q.X, q.Y, _w.HeightAt(q.X, q.Y)), d, _w.BuildingAt(q.X, q.Y, 2) == null && _w.WaterD[World.Idx(q.X, q.Y)] == 0);
    }

    float _spin, _wheel;
    /// <summary>The town's own wires: pole to pole from the power house, and a drop to every house that has light.</summary>
    void Mains()
    {
        var fine = Models.Thick(Zoom); var w = _w; foreach (var t in w.Towns)
        {
            if (t.Poles.Count == 0) continue; var plant = w.Plant(t); for (var i = 0; i < t.Poles.Count; i++)
            {
                var q = t.Poles[i]; var z = w.HeightAt(q.X, q.Y); var foot = new Vector3(q.X, q.Y, z); if (!View.Sees(foot + new Vector3(0, 0, 3), 26)) continue; var root = q.From < 0 ? plant == null ? foot : new Vector3(World.RootOf(plant), plant.Z + 5.75f) : new Vector3(t.Poles[q.From].X, t.Poles[q.From].Y, w.HeightAt(t.Poles[q.From].X, t.Poles[q.From].Y) + 7.15f); var way = MathF.Atan2(q.Y - root.Y, q.X - root.X);
                if (q.Tilt > 0) { var fall = q.Tilt * q.Tilt * (MathF.PI / 2 - 0.03f); _r.Put(_m.PowerPole, Matrix4x4.CreateRotationZ(way - q.Dir) * Matrix4x4.CreateRotationY(fall) * Matrix4x4.CreateRotationZ(q.Dir) * Matrix4x4.CreateTranslation(foot), 0xFFFFFFFF); continue; }
                _r.Put(_m.PowerPole, Place(q.X, q.Y, z, way), 0xFFFFFFFF); if (Zoom > 60 || q.From >= 0 && t.Poles[q.From].Tilt > 0) continue; Line(_m.LineWire[fine], root, foot + new Vector3(0, 0, 7.15f));
            }
            if (Zoom > 50) continue; foreach (var b in w.Buildings)
            {
                if (b.Town != t.Id || b.Hook == -1 || b.Ruined || !View.Sees(new(b.Center, b.Z + 5), 24)) continue; Vector3 from; if (b.Hook == -2) { if (plant == null) continue; from = new(World.RootOf(plant), plant.Z + 5.75f); } else { if (b.Hook >= t.Poles.Count || t.Poles[b.Hook].Tilt > 0) continue; var q = t.Poles[b.Hook]; from = new(q.X, q.Y, w.HeightAt(q.X, q.Y) + 6.5f); }
                var l = b.ToLocal(from.X, from.Y); var e = b.ToWorld(Math.Clamp(l.X, 0.4f, b.W - 0.4f), Math.Clamp(l.Y, 0.15f, b.D - 0.15f)); Line(_m.HouseWire[fine], from, new(e, b.Z + Shell.Top(b) - 0.25f));
            }
        }
        void Line(int m, Vector3 a, Vector3 b) { var d = b - a; var len = new Vector2(d.X, d.Y).Length(); if (len is < 0.5f or > 60) return; _r.Put(m, Matrix4x4.CreateScale(len, 1, len / 25) * Shear(d.Z / len) * Place(a.X, a.Y, a.Z, MathF.Atan2(d.Y, d.X)), 0xFFFFFFFF); }
    }

    float LampYaw(Town t, int i)
    {
        if (!_lampDir.TryGetValue(t.Id, out var a) || a.Length <= i) { a = new float[t.LampX.Count]; for (var j = 0; j < a.Length; j++) { float best = 1e9f, yaw = 0; foreach (var s in t.Streets) { float dx = s.AlongX ? 0 : s.X0 + s.Width / 2f - t.LampX[j], dy = s.AlongX ? s.Y0 + s.Width / 2f - t.LampY[j] : 0, along = s.AlongX ? t.LampX[j] - s.X0 : t.LampY[j] - s.Y0, d = MathF.Abs(dx + dy) + (along < -4 || along > s.Len + 4 ? 50 : 0); if (d < best) { best = d; yaw = MathF.Atan2(dy, dx); } } a[j] = yaw; } _lampDir[t.Id] = a; } return a[i];
    }

    void Street()
    {
        var w = _w; foreach (var t in w.Towns) for (var i = 0; i < t.LampX.Count; i++)
        {
            var p = new Vector3(t.LampX[i], t.LampY[i], 0); p.Z = w.HeightAt(p.X, p.Y); if (!View.Sees(p + new Vector3(0, 0, 2.4f), 9)) continue; var yaw = LampYaw(t, i); var m = Place(p.X, p.Y, p.Z, yaw); if (World.Shattered(t, i)) { _r.Put(_m.LampStub, m, 0xFFFFFFFF, 0, 0.35f); continue; } var lit = w.Burning(t, i); if (World.Gas(t, i))
            {
                // a flame behind glass: small, yellow and never quite still
                _r.Put(_m.GasPost, m, 0xFFFFFFFF, 0, 0.35f); _r.Put(_m.GasHead, m, 0xFFFFFFFF, 0, 0.35f); if (!lit) { _r.Put(_m.GasLit, m, Models.Tint(0x8C968E), 0, 0.35f); continue; } var f = MathF.Max(NightK, 0.25f) * (0.82f + 0.10f * MathF.Sin(T * 7.3f + i * 2.1f) + 0.08f * MathF.Sin(T * 17.9f + i * 5)); _r.Put(_m.GasLit, m, Models.Tint(0xFFC46A), f, 0.35f);
                var c = p + new Vector3(0, 0, 3.15f); _r.Light(c - new Vector3(0, 0, 0.2f), 9.5f, new Vector3(1.0f, 0.62f, 0.27f) * 1.7f * f * NightK); _r.Puffs.Add(new Puff { P = c, R = 0.95f, C = new(1, 0.70f, 0.36f, 0.22f * f * NightK), Kind = 1, Glow = 1.1f, Stretch = 1 }); continue;
            }
            var on = lit ? MathF.Max(NightK, 0.2f) * World.Glow(t, w.Time) : 0; _r.Put(_m.LampPost, m, 0xFFFFFFFF, 0, 0.35f); _r.Put(_m.LampHead, m, 0xFFFFFFFF, on, 0.35f);
            if (on > 0) { var l = p + new Vector3(MathF.Cos(yaw) * 0.4f, MathF.Sin(yaw) * 0.4f, 4.1f); _r.Light(l - new Vector3(0, 0, 0.4f), 13, new Vector3(1.0f, 0.90f, 0.72f) * 2.5f * on * NightK); _r.Puffs.Add(new Puff { P = l + new Vector3(0, 0, 0.2f), R = 1.5f, C = new(1, 0.92f, 0.76f, 0.20f * on * NightK), Kind = 1, Glow = 1.2f, Stretch = 1 }); }
        }
        foreach (var x in w.Barricades)
        {
            if (!x.Up || !View.Sees(new Vector3(x.X, x.Y, w.HeightAt(x.X, x.Y) + 1), 6)) continue; for (var side = -1; side <= 1; side += 2) { var a = x.Dir + MathF.PI / 2; var q = new Vector2(x.X, x.Y) + new Vector2(MathF.Cos(a), MathF.Sin(a)) * 3.75f * side; var z = w.HeightAt(q.X, q.Y); _r.Put(_m.Barrier, Place(q.X, q.Y, z, a + side * 0.07f), Models.Tint(0xFFFFFF, 0.92f + 0.08f * (x.Id % 2)), 0, 1.2f); if (NightK > 0.2f) { var l = new Vector3(q.X, q.Y, z + 1.36f); _r.Put(_m.Lantern, Place(q.X, q.Y, z + 1.36f, a, 1.5f)); _r.Light(l, 7, new Vector3(1, 0.62f, 0.28f) * NightK * 1.1f); } }
        }
        foreach (var s in w.Signs) { var p = new Vector3(s.X, s.Y, w.HeightAt(s.X, s.Y)); if (!View.Sees(p + new Vector3(0, 0, 1.5f), 3)) continue; _r.Put(_m.SignPost, Place(p.X, p.Y, p.Z), 0xFFFFFFFF, 0, 0.36f); for (var i = 0; i < s.Lines.Count; i++) _r.Put(_m.SignArm, Place(p.X, p.Y, p.Z + 2.28f - i * 0.33f, s.Dirs[i]), Models.Tint(0xFFFFFF, 0.9f + 0.1f * (i % 2)), 0, 0.36f); if (Zoom < 40) _r.Text(SignText(s), p, 1); }
        foreach (var l in w.Landmarks) { var p = new Vector3(l.X, l.Y, w.HeightAt(l.X, l.Y)); if (View.Sees(p, 6 * l.Size)) _r.Put(l.Kind switch { 0 => _m.LmBoulder, 1 => _m.LmTree, 2 => _m.LmRuin, 3 => _m.LmCairn, _ => _m.LmWreck }, Place(p.X, p.Y, p.Z, Mx.Hash01(l.Id, 3) * 6.28f, l.Kind == 0 ? l.Size : 1), l.Kind == 0 ? Models.Tint(Mb.Mix(0xB8A898, 0xC07E58, Mx.Hash01(l.Id, 8))) : 0xFFFFFFFF, 0, 0.37f); }
        if (Zoom < 60) foreach (var g in w.Graves) { var p = new Vector3(g.X, g.Y, w.HeightAt(g.X, g.Y)); if (View.Sees(p, 2)) _r.Put(g.Person % 3 == 0 ? _m.GraveStone : _m.Cross, Place(p.X, p.Y, p.Z, 0), 0xFFFFFFFF, 0, 0.38f); }
        Felt(); if (Zoom < 45) foreach (var d in w.Drops) if (!d.Gone && (d.In < 0 || d.In == w.Player.In && d.Level == w.Player.Level || d.In != w.Player.In && SeeIn(d.In))) Lying(d);
    }

    Model SignText(Sign s)
    {
        var key = s.Lines.Count; foreach (var l in s.Lines) key = key * 31 + l.GetHashCode(); foreach (var d in s.Dirs) key = key * 31 + (int)(d * 100); if (_signs.TryGetValue(s.Id, out var e) && e.key == key) return e.m; if (e.m != null) _r.Free(e.m); var txt = new List<TxtVtx>();
        for (var i = 0; i < s.Lines.Count; i++) { var d = s.Dirs[i]; float c = MathF.Cos(d), n = MathF.Sin(d), z = 2.28f - i * 0.33f; foreach (var side in new[] { -1, 1 }) { var off = side < 0 ? -0.096f : -0.053f; _t.Lay(txt, s.Lines[i], 0.20f, 1.12f, 0x2E2018, (x, y) => { var a = 0.66f + x * side; return new Vector3(c * a - n * off, n * a + c * off, z + y); }); } }
        var m = _r.Upload(new Mb(), [], txt); _signs[s.Id] = (m, key); return m;
    }

    // ------------------------------------------------------------------ everyone and everything that moves

    void Folk(float dt, float alpha, Person me)
    {
        var w = _w; float r = View.HalfH * MathF.Max(View.Aspect, 1 / MathF.Sin(View.Pitch)) * 1.2f + 6; if (Zoom > 85) return; var seen = new HashSet<int>();
        foreach (var v in w.Vehicles) { if (v.Gone) continue; var z = w.StandHeight(v.X, v.Y, -1, 0); if (!View.Sees(new(v.X, v.Y, z + 1), 6)) continue; var s = Glide(_carts, v.Id, v.X, v.Y, v.LastX, v.LastY, v.Dir, alpha, dt, z, MathF.Tau, 8); _f.Wagon(w, v, s, v.Driver == w.You ? w.Wheel : 0); Trail(s, dt, 1.6f); }
        foreach (var a in w.AnimalsNear(Focus.X, Focus.Y, r))
        {
            Beast(a);
        }
        // what stands in a barn is only seen by looking into it
        foreach (var b in w.BuildingsNear(Focus.X, Focus.Y, r)) if (b.Kind == BKind.Barn && (b.Id == me.In && !Free || SeeIn(b.Id))) foreach (var a in w.Animals) if (a is { Dead: false } && a.Barn == b.Id) Beast(a);
        void Beast(Animal a)
        {
            var z = w.StandHeight(a.X, a.Y, a.Barn, 0); if (!View.Sees(new(a.X, a.Y, z + 0.6f), 2.5f) || Zoom > 66 && Fauna.Of(a.Kind).Size < 0.5f) return; var s = Glide(_beasts, a.Id, a.X, a.Y, a.LastX, a.LastY, a.Dir, alpha, dt, z, Stride(a), 9); _f.Animal(w, a, s, 0); if (a.Kind is Species.Horse or Species.Bison or Species.Cow && s.Speed > 3) Trail(s, dt, 1);
        }
        foreach (var p in w.PeopleNear(Focus.X, Focus.Y, r)) if (p != me) One(p); One(me);
        void One(Person p)
        {
            using var served = w.As(p); /* another player is drawn with what they have in hand themselves, not with ours */ if (_gl > 0.5f && !p.IsPlayer && p.In == me.In && Vector2.DistanceSquared(p.Pos, me.Pos) < 1.9f) return; if (p.Gone || p.Buried || p.IsPlayer && w.TrainStop >= 0 || p.In >= 0 && !(p.In == me.In && !Free ? p.Level <= me.Level || w.StandHeight(p.X, p.Y, p.In, p.Level) < w.StandHeight(me.X, me.Y, me.In, me.Level) + 1.4f : (p.In == _watch ? p.Level == 0 : SeeIn(p.In)) || w.PlanOf(w.B(p.In)).Balcony && p.Level == 1 && w.B(p.In).ToLocal(p.X, p.Y).Y < 0)) return; var z = w.StandHeight(p.X, p.Y, p.In, p.Level); if (!View.Sees(new(p.X, p.Y, z + 1), 2) || !seen.Add(p.Id)) return; float seat = 0, dir = p.Dir;
            Seen s; if (p.Riding >= 0 && w.An(p.Riding) is { } h && _beasts.TryGetValue(h.Id, out var hs) && hs.Frame == Frame) { var d = _m.Dims[(int)h.Kind]; seat = d.Leg + d.D * 0.28f + 0.46f + Figures.Gait(h.Kind, d, hs).bob + hs.Sink; s = p == me ? _people[p.Id] : Seat(p, hs, p.Pose == Pose.Aim ? p.Dir : hs.Dir); }
            else s = Glide(_people, p.Id, p.X, p.Y, p.LastX, p.LastY, dir, alpha, dt, z, Step(p.Id), 9, 0.9f); var run = p.Running && p.Riding < 0;
            s.Bench = s.Cased = false; if (p.Driving >= 0 && p.Driving < w.Vehicles.Count) { var v = w.Vehicles[p.Driving]; var car = v.Kind == VehicleKind.Automobile; if (_carts.TryGetValue(v.Id, out var cs)) { var side = p.IsPlayer || car ? 0.2f : -0.2f; float o = car ? -0.35f : v.Kind == VehicleKind.Coach ? 1.14f : 1.12f; if (v.Kind == VehicleKind.Coach) side = -0.27f; s.X = cs.X + MathF.Cos(cs.Dir) * o - MathF.Sin(cs.Dir) * side; s.Y = cs.Y + MathF.Sin(cs.Dir) * o + MathF.Cos(cs.Dir) * side; s.Z = cs.Z; s.Dir = cs.Dir; s.Speed = cs.Speed; s.Phase = cs.Phase; seat = car ? 1.13f : v.Kind == VehicleKind.Coach ? 2.0f : 1.53f; } }
            else if (p.In < 0 && w.Stages.Count > 0 && (p.IsPlayer || p.Plan.Count > 0 && p.Plan[0].K is Sim.Step.Ride or Sim.Step.Stage) && w.StageOf(p) is { } st && w.CartOf(st) is { } cv && _carts.TryGetValue(cv.Id, out var ks) && ks.Frame == Frame)
            {
                /* the guard on the box beside the driver, the others on two benches that face each other */ var n = st.Aboard.IndexOf(p.Id); var (o, side, back) = n < 0 ? (1.14f, 0.27f, 0f) : (n % 2 == 0 ? -0.66f : 0.56f, n / 2 == 0 ? -0.34f : n / 2 == 1 ? 0.34f : 0, n % 2 == 0 ? 0 : MathF.PI); s.X = ks.X + MathF.Cos(ks.Dir) * o - MathF.Sin(ks.Dir) * side; s.Y = ks.Y + MathF.Sin(ks.Dir) * o + MathF.Cos(ks.Dir) * side; s.Z = ks.Z; s.Dir = ks.Dir + back; s.Speed = 0; seat = n < 0 ? 2.0f : 1.30f; s.Bench = true; s.Cased = n >= 0;
            }
            Climb(p, s, ref seat, dt); if (p.Lift > 0) seat += p.Lift;
            if (p.Pose == Pose.Punch) { s.Blend += dt * _speed; if (MathF.Abs(s.Blend - p.PoseT) > 0.12f) { if (p.PoseT < s.Blend) s.Beat++; s.Blend = p.PoseT; } } var trying = p == me && Trying is not null; var was = trying ? Look.Of(p) : default; var shorn = p.Shorn; if (trying) { Trying.Value.On(p); if (TryShorn) p.Shorn = w.Day; } _f.Person(w, p, s, 0, p.In >= 0 && (p.In != me.In || Free) && p.In != _left ? Room : 1, seat, p.IsPlayer ? w.Me.Masked : p.Gang >= 0 && (p.Drawn || p.Pose == Pose.Aim)); if (trying) { was.On(p); p.Shorn = shorn; } if (p.Junk > 0.5f && p.Alive) _wreck.Armful(_r, Matrix4x4.CreateRotationZ(s.Dir) * Matrix4x4.CreateTranslation(s.X + MathF.Cos(s.Dir) * 0.34f, s.Y + MathF.Sin(s.Dir) * 0.34f, s.Z + seat + 0.92f), p); if (run && s.Speed > 3 && p.In < 0) Trail(s, dt, 0.5f);
            if (p.Dead && p.KilledBy >= 0 && _stains.Count < 260 && !_stains.Exists(q => MathF.Abs(q.P.X - s.X) + MathF.Abs(q.P.Y - s.Y) < 0.5f)) _stains.Add(new Stain { P = new(s.X, s.Y, z + 0.01f), R = 0.75f, C = new(0.30f, 0.03f, 0.02f, 0.75f), T = 900 });
            if (Heat_ < 3 + 7 * s.Tired && p.Alive && p.In < 0 && Zoom < 24 && (s.Tired > 0.2f ? MathF.Sin(s.Pant) > 0 && MathF.Sin(s.Pant - dt * 9) <= 0 : (T * 0.4f + p.Id * 0.31f) % 1 < dt * 0.4f)) _bits.Add(new Bit { P = new Vector3(s.X + MathF.Cos(s.Dir) * 0.25f, s.Y + MathF.Sin(s.Dir) * 0.25f, z + seat + 1.55f), V = new(MathF.Cos(s.Dir) * 0.4f, MathF.Sin(s.Dir) * 0.4f, 0.25f), R = 0.07f, GR = 0.3f, Life = 1.3f, C = new(0.95f, 0.96f, 1, 0.35f), Stretch = 1 });
        }
        foreach (var s in w.Sticks) { var p = new Vector3(s.Pos, 0); p.Z = w.StandHeight(p.X, p.Y, s.In, s.Level) + s.Up + 0.06f; _r.Put(_m.Stick, Matrix4x4.CreateRotationY(1.5f + MathF.Min(s.T, Stick.Fly) * 14) * Place(p.X, p.Y, p.Z, 0.6f), 0xFFFFFFFF); _r.Puffs.Add(new Puff { P = p + new Vector3(0, 0, 0.12f), R = 0.16f + 0.06f * MathF.Sin(T * 50), C = new(1, 0.8f, 0.4f, 1), Kind = 1, Glow = 5, Spin = T * 20, Stretch = 1 }); _r.Light(p + new Vector3(0, 0, 0.3f), 3.5f, new Vector3(1, 0.65f, 0.25f) * (1.2f + 0.4f * MathF.Sin(T * 43))); }
        Dynamite(me, dt); foreach (var b in w.Bullets) { if (b.Dead || b.In != me.In && b.In >= 0 && !SeeIn(b.In)) continue; var z = b.Z + b.DZ * b.Speed * World.Dt * (alpha - 1); if (b.Blade) { _r.Put(_m.Dart, Matrix4x4.CreateRotationY(T * 22) * Matrix4x4.CreateRotationZ(MathF.Atan2(b.DY, b.DX)) * Matrix4x4.CreateTranslation(b.X + b.DX * b.Speed * World.Dt * (alpha - 1), b.Y + b.DY * b.Speed * World.Dt * (alpha - 1), z), 0xFFFFFFFF); continue; } var d = new Vector3(b.DX, b.DY, b.DZ); d = d.LengthSquared() > 0 ? Vector3.Normalize(d) : Vector3.UnitX; var sx = Vector3.Dot(d, View.Right); var sy = Vector3.Dot(d, View.Up); _r.Puffs.Add(new Puff { P = new(b.X + b.DX * 75 * World.Dt * (alpha - 1), b.Y + b.DY * 75 * World.Dt * (alpha - 1), z), R = 0.9f, C = new(1, 0.86f, 0.55f, 0.9f), Spin = MathF.Atan2(sy, sx), Kind = 1, Glow = 3, Stretch = 0.05f }); }
        if (Hover >= 0 && w.P(Hover) is { Gone: false } q2 && _people.TryGetValue(Hover, out var hv)) for (var i = 0; i < 20; i++) { var a = i * MathF.Tau / 20 + T; _r.Puffs.Add(new Puff { P = new(hv.X + MathF.Cos(a) * 0.55f, hv.Y + MathF.Sin(a) * 0.55f, hv.Z + 0.06f), R = 0.07f, C = new(1, 0.88f, 0.55f, 0.8f), Kind = 1, Glow = 1.6f, Stretch = 1 }); }
    }

    /// <summary>Charges on walls and floors, the wires between them, the machine, and where the next one would go.</summary>
    void Dynamite(Person me, float dt)
    {
        var w = _w; bool Shown(int b) => b < 0 || b == me.In || SeeIn(b); foreach (var c in w.Charges) if (View.Sees(c.At, 1) && (c.Side < 4 && w.B(c.B) is { } h && (c.In < 0 || Shown(c.In)) || c.Side >= 4 && Shown(c.In))) Sticks(c, 0xFFFFFFFF);
        foreach (var b in w.Boxes) if (Shown(b.In) && View.Sees(b.At, 1)) { var at = Place(b.X, b.Y, b.Z - 0.03f, b.Dir + MathF.PI / 2); _r.Put(_m.BlastBox, at, 0xFFFFFFFF, 0, 0.41f); var k = b.Pushed > 0 ? Mx.Smooth(0.8f, 0.68f, b.Pushed) : 0; _r.Put(_m.BlastBar, Matrix4x4.CreateTranslation(0, 0, -0.17f * k) * at, 0xFFFFFFFF, 0, 0.41f); }
        foreach (var l in w.Wires) Cord(l, null); if (w.Paying != null) { var s = _people.TryGetValue(me.Id, out var q) ? q : null; Cord(w.Paying, s != null ? new Vector3(s.X, s.Y, s.Z + 0.75f) : null); }
        if (me.Weapon is not (G.Dynamite or G.Blaster or G.Charge) || !me.Drawn || !w.Ctl.Run || me.Riding >= 0 || me.Driving >= 0 || Free) return; var spot = w.SetAt(me.Weapon == G.Blaster); var glow = 0.6f + 0.4f * MathF.Sin(T * 7); spot.Heavy = me.Weapon == G.Charge; if (me.Weapon != G.Blaster) Sticks(spot, Models.Tint(0xFFE0B0, 0.7f + 0.3f * glow)); else _r.Put(_m.BlastBox, Place(spot.X, spot.Y, spot.Z - 0.03f, spot.Dir + MathF.PI / 2), Models.Tint(0xFFE0B0, 0.7f + 0.3f * glow));
        var n = 24; var right = spot.Side < 4 ? new Vector3(-MathF.Sin(spot.Dir), MathF.Cos(spot.Dir), 0) : Vector3.UnitX; var up = spot.Side < 4 ? Vector3.UnitZ : Vector3.UnitY; for (var i = 0; i < n; i++) { var a = i * MathF.Tau / n; var done = i / (float)n < w.Planting; _r.Puffs.Add(new Puff { P = spot.At + (right * MathF.Sin(a) + up * MathF.Cos(a)) * 0.34f + (spot.Side < 4 ? new Vector3(MathF.Cos(spot.Dir), MathF.Sin(spot.Dir), 0) * 0.06f : new Vector3(0, 0, 0.05f)), R = done ? 0.05f : 0.028f, C = done ? new(1, 0.55f, 0.2f, 1) : new(1, 0.9f, 0.65f, 0.75f), Kind = 1, Glow = done ? 2.4f : 1.3f, Stretch = 1 }); }
    }
    /// <summary>Something somebody dropped, threw or lost: shown as what it is where there is a shape for it.</summary>
    readonly Dictionary<int, float> _flung = new();
    void Lying(Drop d)
    {
        var z = _w.StandHeight(d.X, d.Y, d.In, d.Level); if (!View.Sees(new Vector3(d.X, d.Y, z), 1)) return; const uint White = 0xFFFFFFFF; var flat = Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateRotationZ(d.Dir) * Matrix4x4.CreateTranslation(d.X, d.Y, z + 0.03f);
        if (d.Foul > 0) { var (foul, gone) = World.Lasts(d.Good); var left = Mx.Sat((gone - d.Age) / MathF.Max(0.1f, gone - foul)); var size = (0.55f + 0.45f * MathF.Sqrt(left)) * MathF.Min(1.5f, 0.75f + d.Foul * 0.04f); _r.Put(_m.Slops, Matrix4x4.CreateScale(size, size, size * (0.3f + 0.7f * left)) * Place(d.X, d.Y, z, d.Id), Models.Tint(d.Good switch { G.Meat => 0xD0A08C, G.Vegetables or G.Herbs => 0xC4D8A0, G.Milk => 0xF4F0D8, _ => 0xE8D8B0 }), 0, 0.39f); _f.Flies(0.5f + left, 9, d.X, d.Y, z + 0.15f, d.Id, _w.TempAt(d.X, d.Y)); return; }
        var worn = Mx.Sat(d.Age / World.Lasts(d.Good).gone); if (worn > 0.8f) { z -= (worn - 0.8f) * 0.9f; flat *= Matrix4x4.CreateTranslation(0, 0, (0.8f - worn) * 0.4f); } // half in the ground already
        if (d.Money > 0 && d.N == 0) _r.Put(_m.CoinBag, Place(d.X, d.Y, z, d.Id), White, 0, 0.39f); else if (d.Good == G.Throw) { for (var i = 0; i < Math.Min(d.N, 4); i++) _r.Put(_m.Dart, d.Up > 0.3f ? Matrix4x4.CreateRotationY(0.12f) * Matrix4x4.CreateRotationZ(d.Dir) * Matrix4x4.CreateTranslation(d.X + MathF.Cos(d.Dir) * 0.2f, d.Y + MathF.Sin(d.Dir) * 0.2f, z + d.Up) : flat * Matrix4x4.CreateTranslation(i * 0.08f, i * 0.05f, 0), White); if (Zoom < 26 && d.In == _w.Player.In) _r.Puffs.Add(new Puff { P = new(d.X, d.Y, z + d.Up + 0.05f), R = 0.05f + 0.03f * MathF.Sin(T * 3 + d.Id), C = new(1, 0.95f, 0.8f, 0.8f), Kind = 1, Glow = 1.4f, Stretch = 1 }); }
        else if (d.Good == G.Hat)
        {
            var cut = Math.Clamp(d.Look & 255, 1, 10); var tint = Models.Tint(Figures.GarbTint(G.Hat, cut, d.Look >> 8)); var rest = Matrix4x4.CreateTranslation(0, 0, cut == 9 ? -0.20f : -0.24f) * Place(d.X, d.Y, z, d.Dir); var age = _w.Time - d.Born;
            if (age < 1.6 && (d.FX != 0 || d.FY != 0) && Vector2.Distance(new(d.FX, d.FY), new(d.X, d.Y)) is var far) { if (!_flung.TryGetValue(d.Id, out var from)) { if (_flung.Count > 40) _flung.Clear(); _flung[d.Id] = from = T - (float)age; } var long_ = 0.45f + 0.14f * far; var f = Mx.Sat((T - from) / long_); if (f < 1) { var up = Mx.Lerp(_w.StandHeight(d.FX, d.FY, d.In, d.Level) + d.FZ, z, f * f) + MathF.Sin(f * MathF.PI) * 0.35f; rest = Matrix4x4.CreateTranslation(0, 0, -0.24f) * Matrix4x4.CreateRotationX(MathF.Sin(f * MathF.PI) * 1.1f) * Matrix4x4.CreateRotationZ(d.Dir + (1 - f) * 7) * Matrix4x4.CreateTranslation(Mx.Lerp(d.FX, d.X, f), Mx.Lerp(d.FY, d.Y, f), up); } }
            _r.Put(_m.Hats[cut], rest, tint);
        }
        else if (d.Good == G.Boots) { var cut = Math.Clamp(d.Look & 255, 1, 4); var tint = Models.Tint(Figures.GarbTint(G.Boots, cut, d.Look >> 8)); foreach (var side in new[] { -0.09f, 0.09f }) _r.Put(_m.Boot[cut], Matrix4x4.CreateTranslation(side * 0.3f, side, 0.457f) * Place(d.X, d.Y, z, d.Dir), tint); }
        else if (d.Good == G.Jacket) _r.Put(_m.Folded, Place(d.X, d.Y, z, d.Dir), Models.Tint(Figures.GarbTint(G.Jacket, Math.Max(1, d.Look & 255), d.Look >> 8))); else if (Goods.IsGun(d.Good)) _r.Put(_m.Guns[(int)d.Good], flat, White); else if (d.Good is G.Knife or G.Tools or G.Broadaxe) _r.Put(d.Good == G.Knife ? _m.Knife : d.Good == G.Tools ? _m.Axe : _m.BigAxe, d.Good == G.Knife ? flat : Matrix4x4.CreateRotationY(MathF.PI / 2) * flat, White); else _r.Put(_m.Drop, Place(d.X, d.Y, z, d.Id), White, 0, 0.39f);
    }
    void Sticks(Charge c, uint tint)
    {
        var n = Math.Min(c.Sticks, 7); var wall = c.Side < 4; var turn = wall ? c.Dir + MathF.PI / 2 : c.Dir + 0.5f; if (c.Heavy) { for (var i = 0; i < Math.Min(n, 6); i++) { var x = (i % 3 - (Math.Min(n, 3) - 1) / 2f) * 0.28f; var up = i / 3; _r.Put(_m.Keg, wall ? Matrix4x4.CreateTranslation(x, -0.09f, -0.06f + up * 0.36f) * Place(c.X, c.Y, c.Z, turn) : Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(x, 0.04f, 0.06f + up * 0.17f) * Place(c.X, c.Y, c.Z, turn), tint, 0, 0.4f); } } else for (var i = 0; i < n; i++) { var row = i < 4 ? 0 : 1; var x = (i - row * 4 - ((row == 0 ? Math.Min(n, 4) : n - 4) - 1) / 2f) * 0.066f; _r.Put(_m.Stick, wall ? Matrix4x4.CreateTranslation(x, -0.033f - row * 0.06f, -0.08f) * Place(c.X, c.Y, c.Z, turn) : Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(x, 0.08f, 0.012f + row * 0.06f) * Place(c.X, c.Y, c.Z, turn), tint, 0, 0.4f); }
        if (n > 1 && !c.Heavy) _r.Put(_m.Strap, Matrix4x4.CreateScale(0.066f * Math.Min(n, 4) + 0.02f, 0.5f, wall ? 1.9f : 1) * (wall ? Matrix4x4.CreateTranslation(0, -0.045f, 0) : Matrix4x4.CreateTranslation(0, 0, 0.034f)) * Place(c.X, c.Y, c.Z, turn), tint, 0, 0.4f);
        if (c.Fuse < 0 || c.Wired) return; var left = Mx.Sat(c.Fuse / World.FuseTime); var o = wall ? new Vector3(MathF.Cos(c.Dir) * 0.04f, MathF.Sin(c.Dir) * 0.04f, 0.15f + 0.1f * left) : new Vector3(-MathF.Sin(turn + MathF.PI) * 0.2f, MathF.Cos(turn + MathF.PI) * 0.2f, 0.06f); var p = c.At + o; _r.Puffs.Add(new Puff { P = p, R = 0.15f + 0.06f * MathF.Sin(T * 50), C = new(1, 0.8f, 0.4f, 1), Kind = 1, Glow = 5, Spin = T * 20, Stretch = 1 }); _r.Light(p, 3.5f, new Vector3(1, 0.65f, 0.25f) * (1.2f + 0.4f * MathF.Sin(T * 43)));
        if (_bits.Count < 2800) for (var i = 0; i < 2; i++) if (_x.NextSingle() < 0.5f) _bits.Add(new Bit { P = p, V = new((_x.NextSingle() - 0.5f) * 1.6f, (_x.NextSingle() - 0.5f) * 1.6f, 0.6f + _x.NextSingle() * 1.2f), R = 0.02f, Life = 0.35f, C = new(1, 0.75f, 0.35f, 1), Kind = 2, Glow = 4, Grav = 6, Floor = c.Z - 0.1f, Stretch = 1 }); if (_x.NextSingle() < 0.35f) _bits.Add(new Bit { P = p, V = new(0, 0, 0.6f), R = 0.05f, GR = 0.25f, Life = 0.9f, C = new(0.85f, 0.84f, 0.82f, 0.35f), Stretch = 1 });
    }
    void Cord(Wire l, Vector3? hand)
    {
        void Line(Vector3 a, Vector3 b) { var d = b - a; var n = new Vector2(d.X, d.Y).Length(); if (n + MathF.Abs(d.Z) < 0.01f || !View.Sees(a, 2)) return; if (n < 0.05f) { _r.Put(_m.Cord, Matrix4x4.CreateScale(MathF.Abs(d.Z), 1, 1) * Matrix4x4.CreateRotationY(d.Z > 0 ? -MathF.PI / 2 : MathF.PI / 2) * Place(a.X, a.Y, a.Z), 0xFFFFFFFF); return; } _r.Put(_m.Cord, Matrix4x4.CreateScale(n, 1, 1) * Shear(d.Z / n) * Place(a.X, a.Y, a.Z, MathF.Atan2(d.Y, d.X)), 0xFFFFFFFF); }
        Vector3 P(int i) => new(l.X[i], l.Y[i], l.Z[i] + 0.015f); for (var i = 0; i + 1 < l.X.Count; i++) { var a = P(i); var b = P(i + 1); if (i == 0 && MathF.Abs(a.Z - b.Z) > 0.3f || i + 2 == l.X.Count && MathF.Abs(a.Z - b.Z) > 0.3f) { var foot = a.Z > b.Z ? new Vector3(a.X, a.Y, b.Z) : new Vector3(b.X, b.Y, a.Z); Line(a, foot); Line(foot, b); } else Line(a, b); } if (hand is { } h) Line(P(l.X.Count - 1), h);
    }

    public IEnumerable<(int id, Seen s)> Bodies => _people.Where(q => q.Value.Frame == Frame).Select(q => (q.Key, q.Value));

    /// <summary>Getting on a horse, up to the box or down again takes a moment: they swing over in an arc from where they were.</summary>
    void Climb(Person p, Seen s, ref float seat, float dt)
    {
        var on = p.Riding >= 0 ? p.Riding : p.Driving >= 0 ? 1000000 + p.Driving : -1; var now = new Vector3(s.X, s.Y, s.Z + seat); if (s.Fresh) { s.On = on; s.JumpT = 9; } else if (s.On != on) { s.On = on; s.Jump = s.Last - now; s.JumpT = s.Jump.Length() < 5 ? 0 : 9; } s.JumpT += dt * MathF.Max(1, _speed); const float Long = 0.46f; if (s.JumpT < Long) { var k = s.JumpT / Long; var left = 1 - k * k * (3 - 2 * k); s.X += s.Jump.X * left; s.Y += s.Jump.Y * left; seat += s.Jump.Z * left + 0.38f * MathF.Sin(k * MathF.PI); if (on < 0 && seat < 0) seat = 0; } s.Last = new(s.X, s.Y, s.Z + seat);
    }

    /// <summary>Where somebody's head is right now, for speech bubbles and names.</summary>
    public Seen FeetOf(Person p) => _people.TryGetValue(p.Id, out var s) && Frame - s.Frame < 2 ? s : null;
    public Vector3? HeadOf(Person p) => _people.TryGetValue(p.Id, out var s) && Frame - s.Frame < 2 ? new Vector3(s.X, s.Y, s.Z + (p.Riding >= 0 ? 3.1f : p.Driving >= 0 ? 2.9f : _w.Stages.Count > 0 && _w.StageOf(p) != null ? 3.1f : p.Dead || p.Pose == Pose.Sleep ? 0.9f : 1.95f * _w.SizeOf(p))) : p.Driving >= 0 && _carts.TryGetValue(p.Driving, out var c) && Frame - c.Frame < 2 ? new Vector3(c.X, c.Y, c.Z + 3) : null;

    public Seen BeastAt(int id) => _beasts.TryGetValue(id, out var s) && Frame - s.Frame < 2 ? s : null;

    void Trail(Seen s, float dt, float size)
    {
        if (s.Speed < 1.5f || Zoom > 64) return; var i = World.Idx(s.X, s.Y); var pv = (Pave)_w.Paving[i]; if (pv is not (Pave.None or Pave.Dirt)) return; var ci = World.CIdx(s.X, s.Y); if (_w.Moist[ci] > 0.75f || _w.Sky.Rain > 0.1f && !Snows) return; var snow = _w.Snow[ci] > 0.25f; if (_x.NextSingle() > dt * s.Speed * 2.6f) return;
        _bits.Add(new Bit { P = new Vector3(s.X - MathF.Cos(s.Dir) * size + (_x.NextSingle() - 0.5f) * size, s.Y - MathF.Sin(s.Dir) * size + (_x.NextSingle() - 0.5f) * size, s.Z + 0.15f), V = new((_x.NextSingle() - 0.5f) * 0.5f + _w.Sky.WindX * 0.2f, (_x.NextSingle() - 0.5f) * 0.5f + _w.Sky.WindY * 0.2f, 0.35f), R = 0.16f * size + 0.1f, GR = 0.55f, Life = 1.2f, C = snow ? new(0.95f, 0.97f, 1, 0.5f) : new(0.80f, 0.66f, 0.48f, 0.30f), Stretch = 1, Spin = _x.NextSingle() * 6 });
    }

    // ------------------------------------------------------------------ sparks, smoke, blood and chips

    void Happen(Fx f)
    {
        var z = _w.HeightAt(Math.Clamp(f.X, 0, World.S - 1), Math.Clamp(f.Y, 0, World.S - 1)); var me = _w.Player; if (_w.BuildingAt(f.X, f.Y) is { } b) { z = b.Z + 0.25f; if (me.In == b.Id) z += me.Level * World.LevelH; } if (f.A != 0 && f.Kind is Fxk.Crack or Fxk.Shatter or Fxk.Burst or Fxk.Crumble or Fxk.Thud or Fxk.Dynamite or Fxk.Plunger or Fxk.Smash) z = f.A; else if (f.A != 0 && f.Kind is Fxk.Chop or Fxk.Spark) z = f.A - (f.Kind == Fxk.Chop ? 0.8f : 1.3f); var p = new Vector3(f.X, f.Y, z); Heard.Add((f.Kind, p, f.A, f.B, f.Id)); if (f.Kind == Fxk.Thunder) { FlashT = 1; for (var i = 0; i < 14; i++) Bolt(p, i); return; } if (!View.Sees(p, 12)) return; float N(float s) => (_x.NextSingle() * 2 - 1) * s;
        switch (f.Kind)
        {
            case Fxk.Shot: { var d = new Vector3(MathF.Cos(f.A), MathF.Sin(f.A), 0); var m = p + d * 0.35f + new Vector3(0, 0, 1.36f); Add(m, d * 0.6f, 0.26f, 0.4f, 0.07f, new(1, 0.80f, 0.42f, 1), 1, 7); Add(m + d * 0.35f, d, 0.16f, 0.3f, 0.06f, new(1, 0.9f, 0.6f, 1), 1, 7); _r.Light(m, 8, new Vector3(1, 0.72f, 0.35f) * 5); for (var i = 0; i < 6; i++) Add(m + d * i * 0.16f, d * (1.6f - i * 0.2f) + new Vector3(N(0.25f), N(0.25f), 0.25f), 0.10f, 0.5f, 1.1f + _x.NextSingle() * 0.6f, new(0.86f, 0.85f, 0.82f, 0.45f)); if (f.Id == _w.You) Shake = MathF.Max(Shake, 0.35f); break; }
            case Fxk.Blood: for (var i = 0; i < 4 + f.A * 12; i++) Add(p + new Vector3(N(0.1f), N(0.1f), 1.1f), new(N(1.6f), N(1.6f), 0.6f + _x.NextSingle() * 1.8f), 0.035f + _x.NextSingle() * 0.03f, 0, 1.4f, new(0.42f, 0.03f, 0.02f, 0.95f), 2, 0, 9, z); if (_stains.Count < 260) _stains.Add(new Stain { P = p + new Vector3(N(0.4f), N(0.4f), 0.012f), R = 0.14f + f.A * 0.35f, C = new(0.28f, 0.03f, 0.02f, 0.65f), T = 600 }); break;
            case Fxk.Chop: for (var i = 0; i < 6; i++) Add(p + new Vector3(N(0.2f), N(0.2f), 0.8f), new(N(1.8f), N(1.8f), 1 + _x.NextSingle() * 1.6f), 0.05f, 0, 1.1f, new(0.78f, 0.62f, 0.40f, 1), 2, 0, 9, z); break; case Fxk.Hammer: for (var i = 0; i < 3; i++) Add(p + new Vector3(N(0.5f), N(0.5f), 1.0f), new(N(1.2f), N(1.2f), 1.2f), 0.025f, 0, 0.5f, f.A > 0 ? new(1, 0.7f, 0.3f, 1) : new(0.8f, 0.68f, 0.5f, 1), 2, f.A > 0 ? 4 : 0, 8, z); break;
            case Fxk.TreeFall: if (_fell.Count > 60) _fell.Clear(); if (f.Id >= 0) _fell[f.Id] = T; for (var i = 0; i < 22; i++) Add(p + new Vector3(N(2), N(2), 0.3f + _x.NextSingle()), new(N(1), N(1), 0.8f), 0.3f, 0.7f, 1.8f, new(0.72f, 0.62f, 0.46f, 0.4f)); break; case Fxk.Spark: for (var i = 0; i < 8; i++) Add(p + new Vector3(0, 0, 1.3f), new(N(2.6f), N(2.6f), N(1.5f) + 1), 0.03f, 0, 0.45f, new(1, 0.75f, 0.35f, 1), 2, 4, 9, z); Add(p + new Vector3(0, 0, 1.3f), default, 0.12f, 0.7f, 0.8f, new(0.7f, 0.65f, 0.58f, 0.5f)); break;
            case Fxk.Dynamite: Shake = MathF.Max(Shake, 1.7f * MathF.Sqrt(MathF.Max(0.5f, f.B)) * Mx.Sat(1.1f - Vector2.Distance(new(f.X, f.Y), me.Pos) / 70)); _r.Light(p + new Vector3(0, 0, 1.5f), 26, new Vector3(1, 0.6f, 0.25f) * 14); for (var i = 0; i < 26; i++) Add(p + new Vector3(N(1), N(1), 0.6f), new(N(5), N(5), _x.NextSingle() * 5), 0.5f, 2.2f, 0.28f + _x.NextSingle() * 0.25f, new(1, 0.62f, 0.22f, 0.9f), 1, 5); for (var i = 0; i < 40; i++) Add(p + new Vector3(N(1.5f), N(1.5f), 0.6f), new(N(3), N(3), 1 + _x.NextSingle() * 3), 0.6f, 1.2f, 2.6f + _x.NextSingle() * 1.6f, new(0.30f, 0.28f, 0.26f, 0.6f)); for (var i = 0; i < 30; i++) Add(p, new(N(8), N(8), 4 + _x.NextSingle() * 6), 0.07f, 0, 2, new(0.42f, 0.33f, 0.24f, 1), 2, 0, 10, z); _stains.Add(new Stain { P = p + new Vector3(0, 0, 0.012f), R = 2.6f, C = new(0.07f, 0.06f, 0.05f, 0.7f), T = 2400 }); break;
            case Fxk.Dust: case Fxk.Puff: for (var i = 0; i < 7; i++) Add(p + new Vector3(N(0.4f), N(0.4f), 0.3f), new(N(0.5f), N(0.5f), 0.5f), 0.2f, 0.6f, 1.4f, new(0.78f, 0.68f, 0.52f, 0.4f)); break; case Fxk.Punch: for (var i = 0; i < 4; i++) Add(p + new Vector3(N(0.2f), N(0.2f), 1.4f), new(N(0.9f), N(0.9f), 0.7f), 0.08f, 0.3f, 0.5f, new(0.9f, 0.82f, 0.66f, 0.5f)); break;
            case Fxk.Crack: for (var i = 0; i < 5; i++) Add(p, new(N(1.4f), N(1.4f), _x.NextSingle()), 0.022f, 0, 0.8f, new(0.85f, 0.92f, 0.95f, 0.9f), 2, 1.2f, 9, z - 1.2f); break;
            case Fxk.Pour: for (var i = 0; i < 2; i++) Add(p + new Vector3(N(0.12f), N(0.12f), 0.06f), new(N(0.7f), N(0.7f), 0.7f), 0.018f, 0, 0.4f, new(0.78f, 0.74f, 0.55f, 0.8f), 2, 0, 8, z); break;
            case Fxk.Hiss: for (var i = 0; i < 9; i++) Add(p + new Vector3(N(0.4f), N(0.4f), 0.3f), new(N(0.5f), N(0.5f), 1.3f + _x.NextSingle()), 0.28f, 0.9f, 1.7f, new(0.92f, 0.93f, 0.94f, 0.42f)); break;
            case Fxk.Whoosh: _r.Light(p + new Vector3(0, 0, 1), 12, new Vector3(1, 0.55f, 0.2f) * 4); for (var i = 0; i < 9; i++) Add(p + new Vector3(N(0.5f), N(0.5f), 0.3f), new(N(0.8f), N(0.8f), 1.8f + _x.NextSingle() * 1.4f), 0.34f, 0.5f, 0.5f, new(1, 0.62f, 0.22f, 0.8f), 1, 3); break;
            case Fxk.Snip: if (_w.PeopleNear(f.X, f.Y, 0.6f).FirstOrDefault() is { } cq) { var hc = Models.Tint(Figures.HairC[cq.Hair % 8]); for (var i = 0; i < 3; i++) Add(new Vector3(f.X + N(0.12f), f.Y + N(0.12f), z + 1.28f), new(N(0.35f), N(0.35f), N(0.2f)), 0.018f, 0, 1.4f, new((hc & 255) / 255f, (hc >> 8 & 255) / 255f, (hc >> 16 & 255) / 255f, 1), 2, 0.4f, 5, z); } break;
            case Fxk.Thud: for (var i = 0; i < 5; i++) Add(p + new Vector3(N(0.3f), N(0.3f), 0.05f), new(N(0.6f), N(0.6f), 0.25f), 0.12f, 0.5f, 0.8f, new(0.76f, 0.68f, 0.54f, 0.35f)); break;
            case Fxk.Crumble: Shake = MathF.Max(Shake, 0.12f + 0.35f * f.B * Mx.Sat(1 - (Vector2.Distance(new(f.X, f.Y), me.Pos) - 8) / 30)); for (var i = 0; i < 5 + f.B * 8; i++) Add(p + new Vector3(N(1.2f), N(1.2f), N(0.5f)), new(N(0.9f), N(0.9f), N(0.4f)), 0.4f, 1.0f, 1.8f + _x.NextSingle() * 1.6f, f.Id == 1 ? new(0.66f, 0.58f, 0.52f, 0.34f) : new(0.72f, 0.64f, 0.50f, 0.32f)); break;
            case Fxk.Bills: for (var i = 0; i < Math.Clamp(20 + f.A * 0.05f, 20, 90); i++) Add(p + new Vector3(N(0.8f), N(0.8f), 0.6f + _x.NextSingle() * 0.8f), new(N(1.5f), N(1.5f), 0.8f + _x.NextSingle() * 1.7f), 0.045f + _x.NextSingle() * 0.02f, 0, 3.5f + _x.NextSingle() * 3, i % 4 == 0 ? new(0.85f, 0.42f, 0.14f, 1) : new(0.50f, 0.62f, 0.42f, 1), 2, i % 4 == 0 ? 1.5f : 0, 1.1f, z); break;
            case Fxk.Boom: Shake = MathF.Max(Shake, 0.9f * MathF.Sqrt(MathF.Max(0.3f, f.B)) * Mx.Sat(1.1f - Vector2.Distance(new(f.X, f.Y), me.Pos) / 60)); for (var i = 0; i < 16 + 18 * f.B; i++) Add(p + new Vector3(N(0.7f), N(0.7f), N(0.6f)), new(N(1.1f), N(1.1f), 0.5f + _x.NextSingle() * 0.9f), 0.45f, 0.9f, 2.2f + _x.NextSingle() * 2.2f, new(0.52f, 0.47f, 0.41f, 0.42f)); break;
            case Fxk.Smash: for (var i = 0; i < 7; i++) Add(p + new Vector3(N(0.5f), N(0.5f), N(0.3f)), new(N(0.8f), N(0.8f), 0.3f + N(0.3f)), 0.16f, 0.5f, 0.7f + _x.NextSingle() * 0.7f, f.B == 1 ? new(0.66f, 0.58f, 0.52f, 0.30f) : new(0.72f, 0.64f, 0.50f, 0.26f)); break;
            case Fxk.Burst: if (_w.B(f.Id) is { } db) { var (dw, dh, way, _) = Shell.DoorOf(db); var high = f.A > db.Z + 3; if (high) (dw, dh) = (Shell.BalcW, Shell.BalcH); var du = high ? Shell.BalcU : db.DoorU; var z0 = db.Z + Shell.Floor + (high ? World.LevelH : 0); var push = db.ToLocal(me.X, me.Y).Y < 0 ? 1f : -1f; var n = Math.Max(4, (int)(dw / 0.22f)); var col = Mb.Rgb(_h.DoorColor(db), Mat.Boards); for (var i = 0; i < n; i++) { var a = du - dw / 2 + dw * (i + 0.5f) / n; var half = _x.NextSingle() < 0.5f; for (var j = 0; j < (half ? 2 : 1); j++) { var hh = half ? dh * 0.25f : dh / 2; var at = db.ToWorld(a, 0.08f); var dir = db.DirOf(N(0.5f), push); var fast = 1.2f + _x.NextSingle() * 2.4f; _wreck.Throw(new(at, z0 + (half ? dh * (0.25f + 0.5f * j) : dh / 2)), new(hh, dw / n / 2, 0.022f), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, db.DirOf(1, 0)) * Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2), col, db.Id, new(MathF.Cos(dir) * fast, MathF.Sin(dir) * fast, 0.4f + N(0.5f)), new(N(3), N(3), N(3))); } } for (var i = 0; i < 12; i++) Add(p + new Vector3(N(0.4f), N(0.4f), N(0.8f)), new(N(2), N(2), _x.NextSingle() * 2), 0.04f, 0, 1.1f, new(0.82f, 0.68f, 0.46f, 1), 2, 0, 9, z0); } break;
            case Fxk.Shatter when f.Id >= 0 && _w.B(f.Id) is { } gb: { var at = gb.ToLocal(f.X, f.Y); var q = Shell.Windows(gb).MinBy(v => { var s = Shell.On(gb, v.Side, v.A, 0); return Vector2.DistanceSquared(s, at) + (gb.Z + v.Z + v.H / 2 - f.A) * (gb.Z + v.Z + v.H / 2 - f.A); }); var n = Math.Clamp((int)(5 + f.B * 9), 6, 26); var side = me.In == gb.Id ? 1f : -1f; for (var i = 0; i < n; i++) { var s = Shell.On(gb, q.Side, q.A + N(q.W * 0.45f), -0.06f); var e = Shell.On(gb, q.Side, q.A, 1) - Shell.On(gb, q.Side, q.A, 0); var d = gb.DirOf(e.X, e.Y); var o = gb.ToWorld(s.X, s.Y); var fast = (_x.NextSingle() < 0.75f ? side : -side) * _x.NextSingle() * 2.2f; var size = 0.05f + _x.NextSingle() * 0.13f; _wreck.Throw(new(o, gb.Z + q.Z + q.H * _x.NextSingle()), new(size, size * (0.5f + 0.5f * _x.NextSingle()), 0.006f), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, d + MathF.PI / 2) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2), Mb.Rgb(0xE4F2F4, Mat.Glass), gb.Id, new(MathF.Cos(d) * fast + N(0.5f), MathF.Sin(d) * fast + N(0.5f), N(0.6f)), new(N(7), N(7), N(7))); } for (var i = 0; i < 16; i++) Add(p + new Vector3(N(0.5f), N(0.5f), N(0.6f)), new(N(2), N(2), _x.NextSingle()), 0.025f, 0, 1.2f, new(0.80f, 0.90f, 0.93f, 0.9f), 2, 0.9f, 9, gb.Z + Shell.Floor); break; }
            case Fxk.Shatter: for (var i = 0; i < 14; i++) Add(p + new Vector3(N(0.4f), N(0.4f), 1.4f), new(N(2), N(2), 1 + _x.NextSingle()), 0.035f, 0, 1, new(0.78f, 0.86f, 0.88f, 0.9f), 2, 0.8f, 9, z); break; case Fxk.Splash: for (var i = 0; i < 10; i++) Add(p, new(N(1.2f), N(1.2f), 1.5f + _x.NextSingle()), 0.04f, 0, 0.8f, new(0.75f, 0.84f, 0.88f, 0.8f), 2, 0, 8, World.WaterZ); break;
        }
        void Add(Vector3 at, Vector3 v, float r, float gr, float life, Vector4 c, float kind = 0, float glow = 0, float grav = 0, float floor = -99) { if (_bits.Count < 3000) _bits.Add(new Bit { P = at, V = v, R = r, GR = gr, Life = life, C = c, Kind = kind, Glow = glow, Grav = grav, Floor = floor, Stretch = 1, Spin = _x.NextSingle() * 6 }); }
    }
    void Bolt(Vector3 p, int i) { var a = p + new Vector3(Mx.Hash01(i, (int)p.X) * 3 - 1.5f, Mx.Hash01(i, (int)p.Y, 2) * 3 - 1.5f, 0) * (i / 14f) * 2; _bits.Add(new Bit { P = a + new Vector3(0, 0, i * 2.2f), R = 1.4f, Life = 0.16f, C = new(0.85f, 0.9f, 1, 1), Kind = 1, Glow = 9, Stretch = 0.12f, Spin = 1.57f + (Mx.Hash01(i, 3, (int)p.X) - 0.5f) * 1.1f }); }

    void Pieces(float dt, float real)
    {
        foreach (var s in CollectionsMarshal.AsSpan(_stains)) { if (!View.Sees(s.P, s.R)) continue; var c = s.C; c.W *= Mx.Sat(s.T / 60); _r.Puffs.Add(new Puff { P = s.P, R = s.R, C = c, Kind = 3, Stretch = 1 }); }
        for (var i = 0; i < _stains.Count; i++) { var s = _stains[i]; s.T -= dt * (_w.Sky.Rain > 0.1f ? 6 : 1); _stains[i] = s; } _stains.RemoveAll(s => s.T <= 0); var span = CollectionsMarshal.AsSpan(_bits);
        for (var i = 0; i < span.Length; i++)
        {
            ref var b = ref span[i]; b.T += MathF.Min(real, 0.05f); b.V.Z -= b.Grav * real; b.P += b.V * real; b.V *= 1 - MathF.Min(0.9f, real * (b.Grav > 0 ? 0.3f : 1.6f)); if (b.Grav > 0 && b.P.Z < b.Floor + 0.03f) { b.P.Z = b.Floor + 0.03f; b.V = default; } var k = Mx.Sat(1 - b.T / b.Life); var c = b.C; c.W *= b.Kind >= 2 ? Mx.Sat(k * 4) : k; _r.Puffs.Add(new Puff { P = b.P, R = b.R + b.GR * (1 - k) * b.Life, C = c, Spin = b.Spin, Kind = b.Kind, Glow = b.Glow, Stretch = b.Stretch });
        }
        _bits.RemoveAll(b => b.T >= b.Life);
    }
}
