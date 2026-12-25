using System.Numerics;
using System.Runtime.InteropServices;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>Everything that burns: grass, trees, houses, spilled kerosene and people, the smoke that blows away from it, and the wells and buckets against it.</summary>
public sealed partial class Scene
{
    /// <summary>A ball of smoke or a spark that has left the fire and goes where the wind takes it.</summary>
    struct Reek { public Vector3 P, V; public float T, Life, R, Grow, Spin, A; public byte Kind; public float Shade; }
    readonly List<Reek> _reek = new(); const int MostReek = 760; float _sootT, _puffT; int _tongues; readonly Dictionary<int, List<Win>> _panesOf = new(); readonly Dictionary<int, bool> _buttAt = new();

    Vector3 Breeze => new(_w.Sky.WindX, _w.Sky.WindY, 0);
    float R01() => _x.NextSingle(); float Rn(float s) => (_x.NextSingle() * 2 - 1) * s;

    /// <summary>A few tongues of flame that stand on a spot, each as high as it likes, and lean with the wind.</summary>
    void Tongue(Vector3 g, float r, float h, float hot, int seed, int n, float size = 1, uint tint = 0)
    {
        var up = View.Up.Z; var lean = Math.Clamp(Vector3.Dot(Breeze, View.Right) * 0.075f, -0.85f, 0.85f); var (sin, cos) = MathF.SinCos(lean); var c = tint == 0 ? new Vector3(1) : new Vector3(0.45f, 0.65f, 1.9f); for (var i = 0; i < n; i++)
        {
            var q = seed * 7 + i; var o = MathF.Sqrt(Mx.Hash01(q, 3, 5)) * r; var an = q * 2.4f; var tall = h * (0.55f + 0.65f * Mx.Hash01(q, 1, 5)) * (0.55f + 0.45f * hot); var w = (0.24f + 0.15f * Mx.Hash01(q, 4, 5)) * size; w = MathF.Min(w, tall * 0.42f); var half = tall * MathF.Max(0.35f, up) * 0.5f;
            _r.Puffs.Add(new Puff { P = g + new Vector3(MathF.Cos(an) * o, MathF.Sin(an) * o, tall * 0.5f) + View.Right * (sin * half), R = w, C = new(c, 0.95f * Mx.Sat(hot * 1.3f)), Kind = -1 - Mx.Hash01(q, 6, 5), Glow = 1.55f + 0.5f * NightK, Spin = -lean, Stretch = half / w });
        }
        _tongues += n;
    }
    /// <summary>Lets go one ball of smoke. Black from houses and oil, brown and grey from grass.</summary>
    void Fume(Vector3 at, float r, float grow, float life, float shade, float a) { if (_reek.Count >= MostReek) return; _reek.Add(new Reek { P = at, V = new Vector3(Rn(0.35f), Rn(0.35f), 1.7f + R01() * 0.9f) + Breeze * 0.25f, Life = life * (0.75f + R01() * 0.5f), R = r * (0.8f + 0.4f * R01()), Grow = grow, Spin = R01() * 6, A = a * 0.82f, Shade = shade * (0.75f + 0.6f * R01()) }); }
    void Fleck(Vector3 at, float up) { if (_reek.Count >= MostReek + 160) return; _reek.Add(new Reek { P = at, V = new Vector3(Rn(0.9f), Rn(0.9f), up * (0.6f + R01() * 0.8f)) + Breeze * 0.5f, Life = 1.4f + R01() * 2.2f, R = 0.030f + R01() * 0.022f, Kind = 1, Spin = R01() * 6, A = 1 }); }

    void Wildfire(float dt)
    {
        var w = _w; var me = w.Player; _tongues = 0; var go = _speed <= 0 ? 0 : dt * MathF.Min(_speed, 4); WellsAndButts(); Puddles(me); if (w.Spilling) Stream(me);
        var span = CollectionsMarshal.AsSpan(_reek); var wind = Breeze; for (var i = 0; i < span.Length; i++)
        {
            ref var q = ref span[i]; q.T += go; var k = q.T / q.Life; if (k >= 1) continue; var want = wind * 0.85f + new Vector3(0, 0, q.Kind == 1 ? 0.5f : 1.5f * (1 - k) + 0.25f); q.V += (want - q.V) * (1 - MathF.Exp(-go * (q.Kind == 1 ? 1.1f : 0.8f))); q.P += q.V * go; if (!View.Sees(q.P, q.R + q.Grow)) continue;
            if (q.Kind == 1) { _r.Puffs.Add(new Puff { P = q.P + new Vector3(MathF.Sin(T * 5 + q.Spin) * 0.08f, MathF.Cos(T * 4 + q.Spin) * 0.08f, 0), R = q.R * (1 - k * 0.5f) * MathF.Max(1, Zoom / 26), C = new(1, 0.62f - 0.3f * k, 0.22f, 1 - k), Kind = 2, Glow = 4.5f * (1 - k) + 0.8f, Stretch = 1 }); continue; }
            var r = q.R + q.Grow * MathF.Sqrt(k); var a = q.A * Mx.Smooth(0, 0.10f, k) * (1 - Mx.Smooth(0.35f, 1, k)); var d = Vector2.Distance(new(q.P.X, q.P.Y), me.Pos); if (!Free) a *= 0.35f + 0.65f * Mx.Smooth(r * 0.5f, r + 4, d); var c = Mx.Lerp(q.Shade, 0.60f, k * 0.45f); _r.Puffs.Add(new Puff { P = q.P, R = r, C = new(c * 1.02f, c, c * 0.97f, a), Spin = q.Spin + k * 0.8f, Stretch = 1 }); if (NightK > 0.2f && k < 0.4f) _r.Puffs.Add(new Puff { P = q.P - new Vector3(0, 0, r * 0.3f), R = r * 0.9f, C = new(1, 0.34f, 0.09f, a * 0.42f * NightK * (1 - k / 0.4f)), Kind = 1, Glow = 0.55f, Stretch = 1 });
        }
        _reek.RemoveAll(q => q.T >= q.Life); if (!w.AnyFire) return; _puffT += go; var beat = 0f; if (_puffT > 0.05f) { beat = MathF.Min(_puffT, 0.2f); _puffT = 0; }
        Grassfire(beat); Torches(beat); Homes(beat); Aflame(beat);
        // one light for every sixteen metres that burn, or there would be thousands
        foreach (var (c, n) in w.HotCell) { float x = ((c & World.CRow - 1) + 0.5f) * World.CS, y = ((c >> 14) + 0.5f) * World.CS; var z = w.HeightAt(x, y); if (!View.Sees(new(x, y, z), 26)) continue; _r.Light(new(x, y, z + 2.2f), 20, new Vector3(1, 0.47f, 0.16f) * Mx.Sat(0.25f + n / 40f) * Flick(c) * (0.35f + 1.9f * NightK)); }
    }
    float Flick(int s) => 0.82f + 0.2f * MathF.Sin(T * 11 + s * 1.7f) * MathF.Sin(T * 6.3f + s) + 0.08f * MathF.Sin(T * 23 + s);

    /// <summary>Flames on the ground. There can be thousands, so far off only some are drawn and those a little larger.</summary>
    void Grassfire(float beat)
    {
        var w = _w; var all = CollectionsMarshal.AsSpan(w.Flames); if (all.Length == 0) return; var seen = 0; for (var i = 0; i < all.Length; i++) { var c = all[i].C; if (View.Sees(new(World.Xo(c), World.Yo(c), w.H[c]), 1.5f)) seen++; } if (seen == 0) return;
        var per = Zoom < 24 ? 3 : Zoom < 60 ? 2 : 1; var room = 2600f / (seen * per); if (room < 1 && per > 1) { per = Math.Max(1, (int)(per * room)); room = 2600f / (seen * per); } var size = MathF.Min(1.9f, MathF.Max(1, 1 / MathF.Sqrt(room))) * (1 + 0.5f * Mx.Smooth(45, 110, Zoom)); var fume = beat * MathF.Min(46, 3 + seen * 0.10f) / seen; var fleck = beat * MathF.Min(24, seen * 0.05f) / seen;
        for (var i = 0; i < all.Length; i++)
        {
            var f = all[i]; int x = World.Xo(f.C), y = World.Yo(f.C); var g = new Vector3(x + 0.5f, y + 0.5f, w.H[f.C]); if (!View.Sees(g, 1.5f)) continue; var wood = (Soil)w.Ground[f.C] == Soil.Forest; var hot = Mx.Smooth(0.05f, 0.6f, f.Heat) * Mx.Smooth(0, 0.16f, f.Fuel);
            if (Mx.Hash01(x, y, 9) < room) Tongue(g, 0.58f, (wood ? 1.45f : 1.0f) * size, 0.25f + 0.75f * hot, x * 7919 ^ y, per, (wood ? 1.25f : 1.05f) * size);
            if (beat > 0 && R01() < fume) Fume(g + new Vector3(0, 0, 0.8f), 0.45f, wood ? 3.0f : 2.4f, 5.5f, wood ? 0.36f : 0.50f, wood ? 0.34f : 0.27f); if (beat > 0 && R01() < fleck) Fleck(g + new Vector3(0, 0, 0.6f), 2.2f);
        }
    }

    void Torches(float beat)
    {
        var w = _w; if (w.Torches.Count == 0) return; var seen = 0; foreach (var id in w.Torches) { var t = w.Trees[id]; if (View.Sees(new(t.X, t.Y, w.HeightAt(t.X, t.Y) + 3), 5)) seen++; } if (seen == 0) return; var n = Math.Clamp(1500 / seen, 2, Zoom < 26 ? 20 : Zoom < 48 ? 13 : 7); var fume = beat * MathF.Min(2.2f, 40f / seen);
        foreach (var id in w.Torches)
        {
            var t = w.Trees[id]; var z = w.HeightAt(t.X, t.Y); if (!View.Sees(new(t.X, t.Y, z + 3), 5)) continue; var hot = Mx.Smooth(0.01f, 0.18f, t.Fire) * (1 - Mx.Smooth(0.72f, 1, t.Fire)); var tall = t.Down ? 0.5f : World.Tall(t); var climb = Mx.Smooth(0, 0.16f, t.Fire); var size = MathF.Max(1, Zoom / 34);
            for (var i = 0; i < n; i++)
            {
                // the fire goes up from the lowest branches; a pine is widest there, anything else half way up
                var h = Mx.Hash01(id, i, 31); if (h > climb + 0.1f) h *= climb; var wide = t.Kind == 2 ? 1.75f * (1.02f - h) : t.Kind == 4 ? 0.5f : 1.5f * MathF.Sin(MathF.PI * Mx.Sat(0.12f + h * 0.8f)); var a = Mx.Hash01(id, i, 32) * MathF.Tau; var o = wide * t.Size * (0.35f + 0.65f * Mx.Hash01(id, i, 33)); var up = t.Down ? 0.3f : (0.20f + 0.76f * h) * tall;
                var along = t.Down ? Along(t.Lie) * World.Tall(t) * h * 0.85f : default; Tongue(new Vector3(t.X + along.X + MathF.Cos(a) * o, t.Y + along.Y + MathF.Sin(a) * o, z + up) - View.Fwd * (0.9f * t.Size), 0.12f, 2.5f * (0.5f + 0.6f * t.Size), hot, id * 31 + i, 1, 2.3f * (0.5f + 0.55f * t.Size) * size);
            }
            if (beat > 0 && R01() < fume * hot) Fume(new(t.X + Rn(0.6f), t.Y + Rn(0.6f), z + tall * 0.9f), 0.8f * t.Size + 0.2f, 3.6f, 7, 0.26f, 0.40f); if (beat > 0 && R01() < beat * 5 * hot) Fleck(new(t.X + Rn(1), t.Y + Rn(1), z + tall * (0.4f + 0.6f * R01())), 3.4f);
        }
    }
    static Vector2 Along(float a) => new(MathF.Cos(a), MathF.Sin(a));

    void Homes(float beat)
    {
        var w = _w; if (w.Ablaze.Count == 0) return; _sootT -= _f.Dt; var soot = _sootT <= 0; if (soot) _sootT = 0.7f; var many = 0; foreach (var id in w.Ablaze) if (w.B(id) is { Blaze: { Hot: > 0 } } b0 && View.Sees(new(b0.Center, b0.Z + 4), b0.W + b0.D)) many += b0.Blaze.Hot; var room = Mx.Sat(620f / Math.Max(1, many));
        foreach (var id in w.Ablaze)
        {
            var b = w.B(id); if (b?.Blaze is not { } z || !View.Sees(new(b.Center, b.Z + 4), MathF.Max(b.W, b.D) + 9)) continue; if (soot) _r.Smudge(b); if (z.Hot <= 0) { if (beat > 0 && R01() < beat * 0.8f) Fume(new(b.ToWorld(R01() * b.W, R01() * b.D), b.Z + (b.Ruined ? 0.8f : Shell.Top(b))), 0.5f, 2.4f, 6, 0.46f, 0.20f); continue; }
            var gone = b.Harm?.F; var floors = b.Spec.Levels; var near = Zoom < 40; var open = _w.Player.In == b.Id || _watch == b.Id || gone != null; var big = MathF.Max(1, Zoom / 34); var sum = default(Vector3); var mass = 0f; var smoke = beat * MathF.Min(16, 1.5f + z.Hot * 0.16f) / z.Hot; var spark = beat * MathF.Min(26, z.Hot * 0.35f) / z.Hot;
            for (var l = 0; l <= z.Levels; l++) for (var j = 0; j < z.NV; j++) for (var i = 0; i < z.NU; i++)
            {
                var h = z.Heat[z.At(l, i, j)]; if (h < 0.3f) continue; var hot = Mx.Smooth(0.3f, 0.85f, h); float u = i + 0.5f, v = j + 0.5f; var p = b.ToWorld(u, v); var seed = id * 4096 + (l * z.NV + j) * z.NU + i; var top = l == z.Levels; float fz; var hole = false;
                if (b.Ruined) { if (l > 0) continue; fz = b.Z + 0.35f; } else if (top) { fz = Shell.RoofZ(b, u, v); hole = gone != null && gone.Gone(new(u, v, fz - 0.04f)); fz = b.Z + (hole ? Shell.Top(b) - 0.9f : fz); } else fz = b.Z + Shell.Floor + l * World.LevelH;
                mass += hot; sum += new Vector3(p, fz + 1) * hot; if (Mx.Hash01(seed, 3, 17) < 0.25f + 0.75f * room) { if (top || b.Ruined) Tongue(new(p, fz), 0.45f, (1.7f + 1.3f * hot) * (hole ? 1.5f : 1), hot, seed, Zoom < 45 ? 2 : 1, 2.1f * big); else if (near && open) Tongue(new(p, fz), 0.42f, 1.4f + 0.8f * hot, hot, seed, 2, 1.6f); }
                if (beat > 0 && (top || b.Ruined || gone != null) && R01() < smoke * 1.4f) Fume(new(p, fz + 1.2f), 0.9f, 4.4f, 9, 0.16f, 0.46f); if (beat > 0 && (top || b.Ruined) && R01() < spark) Fleck(new(p, fz + 1), 4.2f);
            }
            if (mass <= 0) continue; sum /= mass; _r.Light(sum + new Vector3(0, 0, 1.5f), MathF.Min(34, 13 + MathF.Sqrt(mass) * 2.2f), new Vector3(1, 0.46f, 0.15f) * MathF.Min(2.6f, 0.5f + mass / 30) * Flick(id) * (0.3f + 1.6f * NightK)); if (b.Ruined) continue;
            // out of the windows and the door, and up the wall above them
            if (!_panesOf.TryGetValue(id, out var wins)) { if (_panesOf.Count > 200) _panesOf.Clear(); _panesOf[id] = wins = Shell.Windows(b); } void Out(int side, float a, float zz, float wide, int l, int s)
            {
                var o = Shell.On(b, side, a, -0.6f); var h = z.Heat[z.At(Math.Clamp(l, 0, z.Levels - 1), Math.Clamp((int)o.X, 0, z.NU - 1), Math.Clamp((int)o.Y, 0, z.NV - 1))]; if (h < 0.42f) return; var hot = Mx.Smooth(0.42f, 0.9f, h); var q = Shell.On(b, side, a, 0.22f); Tongue(new(b.ToWorld(q.X, q.Y), b.Z + zz), wide * 0.32f, 2.0f + hot, hot, id * 977 + s, Zoom < 45 ? 3 : 1, 1.7f * big); if (beat > 0 && R01() < beat * 1.3f * hot) Fume(new(b.ToWorld(q.X, q.Y), b.Z + zz + 1.6f), 0.55f, 3.6f, 7.5f, 0.17f, 0.42f);
            }
            for (var k = 0; k < wins.Count; k++) { var q = wins[k]; if (q.Level < floors) Out(q.Side, q.A, q.Z + q.H * 0.45f, q.W, q.Level, k); } var (dw, dh, _, _) = Shell.DoorOf(b); Out(0, b.DoorU, Shell.Floor + dh * 0.45f, dw, 0, 777);
        }
    }

    void Aflame(float beat)
    {
        foreach (var p in _w.People) if (p.Aflame > 0 && _people.TryGetValue(p.Id, out var s) && Frame - s.Frame < 2)
        {
            var g = new Vector3(s.X, s.Y, s.Z); var low = p.Dead || p.Pose == Pose.Crouch; for (var i = 0; i < 5; i++) Tongue(g + new Vector3(0, 0, low ? 0.1f : 0.25f + i * 0.30f), low ? 0.55f : 0.17f, 0.85f, 0.95f, p.Id * 11 + i, 2, 0.95f); if (beat > 0 && R01() < beat * 3) Fume(g + new Vector3(0, 0, 1.8f), 0.3f, 1.4f, 4, 0.24f, 0.32f); _r.Light(g + new Vector3(0, 0, 1.2f), 8, new Vector3(1, 0.5f, 0.18f) * Flick(p.Id) * (0.6f + 1.6f * NightK));
        }
    }

    // ------------------------------------------------------------------ kerosene

    void Puddles(Person me)
    {
        var w = _w; if (w.Slicks.Count == 0 || Zoom > 70) return; foreach (var s in w.Slicks)
        {
            if (s.In >= 0 && (me.In != s.In || me.Level != s.Level) && _watch != s.In && w.B(s.In) is { Ruined: false }) continue; var z = w.StandHeight(s.X, s.Y, s.In, s.Level); var g = new Vector3(s.X, s.Y, z); if (!View.Sees(g, 2)) continue; var r = s.R; var k = Mx.Sat(s.N * 3);
            _r.Marks.Add(new Puff { P = g + new Vector3(0, 0, 0.006f), R = r * 1.3f, C = new(0.16f, 0.13f, 0.08f, 0.55f * k), Kind = 3.3f, Stretch = 1 });
            if (s.Lit <= 0) continue; var hot = Mx.Smooth(0, 0.5f, s.Lit); var seed = (int)(s.X * 64) * 131 + (int)(s.Y * 64); Tongue(g, r * 0.9f, 0.95f + r * 0.8f, hot, seed, Zoom < 30 ? 4 : 2, 1.25f); if (Zoom < 34) Tongue(g, r, 0.30f, hot * 0.7f, seed + 5, 3, 0.9f, 1); if ((seed & 3) == 0) _r.Light(g + new Vector3(0, 0, 0.8f), 7, new Vector3(1, 0.52f, 0.2f) * Flick(seed) * (0.5f + 1.3f * NightK)); if (R01() < _f.Dt * 0.7f) Fume(g + new Vector3(0, 0, 1), 0.3f, 1.8f, 4.5f, 0.15f, 0.36f);
        }
    }
    /// <summary>The stream from the spout of the can to wherever it is falling.</summary>
    void Stream(Person me)
    {
        Slick last = null; foreach (var s in _w.Slicks) if ((last == null || s.At >= last.At) && s.In == me.In && Vector2.Distance(new(s.X, s.Y), me.Pos) < 2.6f) last = s; if (last == null || !_people.TryGetValue(me.Id, out var b)) return; var d = Along(b.Dir); var from = new Vector3(b.X + d.X * 0.62f - d.Y * -0.10f, b.Y + d.Y * 0.62f + d.X * -0.10f, b.Z + 0.86f); var to = new Vector3(last.X, last.Y, _w.StandHeight(last.X, last.Y, last.In, last.Level)); if (Vector2.Distance(new(from.X, from.Y), new(to.X, to.Y)) > 1.7f) return;
        for (var i = 0; i < 22; i++) { var a = (i / 22f + T * 2.6f) % 1; var p = Vector3.Lerp(from, to, a); p.Z = Mx.Lerp(from.Z, to.Z, a * a); var wob = 0.02f * a; _r.Puffs.Add(new Puff { P = p + new Vector3(MathF.Sin(T * 21 + i) * wob, MathF.Cos(T * 17 + i) * wob, 0), R = 0.030f - 0.008f * a, C = new(0.80f, 0.76f, 0.56f, 0.8f), Kind = 2, Stretch = 1.6f }); }
        for (var i = 0; i < 4; i++) { var a = (T * 3 + i * 0.25f) % 1; var an = i * 1.9f + MathF.Floor(T * 3 + i * 0.25f); _r.Puffs.Add(new Puff { P = to + new Vector3(MathF.Cos(an) * a * 0.18f, MathF.Sin(an) * a * 0.18f, 0.02f + 0.12f * a * (1 - a) * 4), R = 0.016f, C = new(0.80f, 0.76f, 0.56f, 0.8f * (1 - a)), Kind = 2, Stretch = 1 }); }
    }

    // ------------------------------------------------------------------ water

    void WellsAndButts()
    {
        if (Zoom > 95) return; var w = _w; foreach (var t in w.Towns) if (t.WellX > 0) { var z = w.HeightAt(t.WellX, t.WellY); if (View.Sees(new(t.WellX, t.WellY, z + 1), 3)) _r.Put(_m.Well, Place(t.WellX, t.WellY, z, t.Id * 1.3f), 0xFFFFFFFF, 0, (t.Id + 3) / 40f); } if (Zoom > 48) return;
        foreach (var b in w.Buildings)
        {
            if (b.Town < 0 || !World.Burns(b) || !View.Sees(new(b.Center, b.Z + 1), MathF.Max(b.W, b.D) * 0.6f + 3)) continue; var p = b.ToWorld(b.W + 0.8f, 1.2f); if (!_buttAt.TryGetValue(b.Id, out var ok)) { if (_buttAt.Count > 900) _buttAt.Clear(); _buttAt[b.Id] = ok = w.BuildingAt(p.X, p.Y, 0.32f) is not { } o || o == b; } if (!ok) continue;
            var z = w.HeightAt(p.X, p.Y); var id = (b.Id % 199 + 1) / 200f; _r.Put(_m.Barrel, Place(p.X, p.Y, z, b.Id), 0xFFFFFFFF, 0, id); if (b.Blaze is not { Barrel: < 1 }) _r.Put(_m.Brim, Place(p.X, p.Y, z + 0.80f, b.Id), 0xFFFFFFFF, 0, id); var q = b.ToWorld(b.W + 0.7f, 1.78f); if (b.Id % 3 != 0) _r.Put(_m.Bucket, Place(q.X, q.Y, w.HeightAt(q.X, q.Y) + 0.30f, b.Id * 2.1f), 0xFFFFFFFF, 0, id);
        }
    }
}
