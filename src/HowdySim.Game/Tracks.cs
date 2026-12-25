using System.Numerics;
using System.Runtime.InteropServices;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>What everybody leaves behind in snow and mud: boots, hooves, paws and wheels. Fresh snow fills the marks and a thaw takes them.</summary>
public sealed partial class Scene
{
    struct Mark { public Vector3 P; public float Dir, R, Wide, Deep, T; public byte Kind; public bool Snow; }
    const int MostMarks = 9000; readonly Mark[] _marks = new Mark[MostMarks]; int _markN, _markAt; sealed class Foot { public float X, Y; public bool Left; public long Frame; } readonly Dictionary<int, Foot> _feet = new(); float _feetT;
    void ForgetTracks() { _markN = _markAt = 0; _feet.Clear(); }
    /// <summary>How deep something sinks in here: snow first, then wet earth, nothing on stone, planks and grass.</summary>
    (float deep, bool snow) Soft(float x, float y)
    {
        if (!World.InMap((int)x, (int)y)) return default; var c = World.Idx(x, y); var pv = (Pave)_w.Paving[c]; if (pv is not (Pave.None or Pave.Dirt or Pave.Cobble) || _w.WaterD[c] > 0 || (_w.Block[c] & (byte)Blk.Wall) != 0) return default; var ci = World.CIdx(x, y); var snow = _w.Snow[ci]; if (snow > 0.10f) return (Mx.Sat((snow - 0.06f) * 2.4f), true);
        var bare = pv == Pave.Dirt || pv == Pave.None && (_w.Wear[c] > 110 || (Soil)_w.Ground[c] == Soil.Tilled); return bare && _w.Moist[ci] > 0.52f ? (Mx.Sat((_w.Moist[ci] - 0.5f) * 2.2f) * 0.6f, false) : default;
    }
    void Press(float x, float y, float dir, byte kind, float r, float wide, float weight)
    {
        var (deep, snow) = Soft(x, y); if (deep <= 0.03f) return; _marks[_markAt] = new Mark { P = new(x, y, _w.HeightAt(x, y)), Dir = dir, R = r, Wide = wide, Deep = deep * weight, T = 1, Kind = kind, Snow = snow }; _markAt = (_markAt + 1) % MostMarks; _markN = Math.Min(MostMarks, _markN + 1);
    }
    /// <summary>Where somebody stood when the last mark was made, and whether it is time for the next one.</summary>
    bool Stepped(int key, float x, float y, float every, out Foot f, out float dir)
    {
        dir = 0; if (!_feet.TryGetValue(key, out f)) { _feet[key] = f = new Foot { X = x, Y = y }; } f.Frame = Frame; var dx = x - f.X; var dy = y - f.Y; var d = dx * dx + dy * dy; if (d < every * every) return false; dir = MathF.Atan2(dy, dx); var jump = d > 16; f.X = x; f.Y = y; f.Left = !f.Left; return !jump;
    }
    void Tracks(float dt)
    {
        if (_speed <= 0) dt = 0; var w = _w; _feetT -= dt; var any = false; for (var k = -1; k <= 1 && !any; k++) for (var j = -1; j <= 1 && !any; j++) { var q = Vector2.Clamp(new(Focus.X + k * 30, Focus.Y + j * 30), new(2), new(World.S - 3)); var ci = World.CIdx(q.X, q.Y); any = w.Snow[ci] > 0.10f || w.Moist[ci] > 0.52f; }
        if (any && Zoom < 64)
        {
            var r = MathF.Min(95, View.HalfH * View.Aspect * 1.3f + 12);
            foreach (var p in w.PeopleNear(Focus.X, Focus.Y, r)) { if (p.In >= 0 || p.Riding >= 0 || p.Driving >= 0 || p.Gone || p.Buried || p.Dead) continue; if (Stepped(p.Id, p.X, p.Y, p.Running ? 0.85f : 0.55f, out var f, out var d)) { var o = f.Left ? 0.11f : -0.11f; Press(p.X - MathF.Sin(d) * o, p.Y + MathF.Cos(d) * o, d + (f.Left ? 0.12f : -0.12f), 4, 0.155f * w.SizeOf(p), 0.42f, 1); } }
            foreach (var a in w.AnimalsNear(Focus.X, Focus.Y, r))
            {
                if (a.Dead) continue; var (kind, size, every, half) = a.Kind switch { Species.Horse => (5, 0.105f, 0.62f, 0.17f), Species.Cow => (6, 0.10f, 0.55f, 0.18f), Species.Bison => (6, 0.13f, 0.6f, 0.24f), Species.Deer or Species.Pig or Species.Sheep => (6, 0.055f, 0.42f, 0.09f), Species.Wolf => (7, 0.075f, 0.45f, 0.08f), Species.Coyote or Species.Dog => (7, 0.055f, 0.38f, 0.07f), Species.Rabbit => (7, 0.045f, 0.35f, 0.05f), _ => (7, 0.035f, 0.18f, 0.04f) };
                if (!Stepped(1 << 28 | a.Id, a.X, a.Y, every, out var f, out var d)) continue; var o = f.Left ? half : -half; float c = MathF.Cos(d), s = MathF.Sin(d); Press(a.X - s * o, a.Y + c * o, d, (byte)kind, size, 0.9f, 1); if (a.Kind is Species.Horse or Species.Cow or Species.Bison) Press(a.X - c * 1.05f + s * o * 0.9f, a.Y - s * 1.05f - c * o * 0.9f, d, (byte)kind, size * 0.95f, 0.9f, 1);
            }
            foreach (var v in w.Vehicles) { if (v.Gone || MathF.Abs(v.X - Focus.X) > r || MathF.Abs(v.Y - Focus.Y) > r || !Stepped(1 << 29 | v.Id, v.X, v.Y, 0.5f, out _, out var d)) continue; var car = v.Kind == VehicleKind.Automobile; var g = car ? 0.66f : 0.78f; for (var k = -1; k <= 1; k += 2) Press(v.X - MathF.Sin(d) * g * k, v.Y + MathF.Cos(d) * g * k, d, 8, 0.29f, car ? 0.15f : 0.11f, 1.15f); }
        }
        if (_feetT <= 0) { _feetT = 20; foreach (var k in _feet.Where(q => Frame - q.Value.Frame > 900).Select(q => q.Key).ToList()) _feet.Remove(k); }
        // falling snow fills the old marks; rain washes them out of the mud
        var fade = dt * Math.Min(_speed, 60) * ((Snows ? 0.012f * (0.3f + w.Sky.Rain) : 0) + 0.0011f); var wash = dt * Math.Min(_speed, 60) * (0.003f + (Snows ? 0 : w.Sky.Rain * 0.03f)); if (Zoom > 46) return; var thin = 1 - Mx.Smooth(32, 46, Zoom);
        for (var i = 0; i < _markN; i++)
        {
            ref var m = ref _marks[i]; if (m.T <= 0) continue; m.T -= m.Snow ? fade : wash; if (!View.Sees(m.P, 0.4f)) continue; var hold = m.Snow ? Mx.Sat((w.Snow[World.CIdx(m.P.X, m.P.Y)] - 0.04f) * 8) : 1; var a = m.Deep * Mx.Sat(m.T * 1.6f) * hold * thin; if (a < 0.02f) continue;
            _r.Marks.Add(new Puff { P = m.P, R = m.R, C = m.Snow ? new(0.10f, 0.16f, 0.27f, 0.50f * a) : new(0.05f, 0.03f, 0.02f, 0.45f * a), Kind = m.Kind, Spin = m.Dir, Stretch = m.Wide });
        }
    }

    /// <summary>The trodden look of a path that has been walked since the snow came down, for places nobody was watching.</summary>
    void Trodden(Tile t, int x0, int y0)
    {
        t.Marks.Clear(); var w = _w; if (w.Snow[World.CIdx(x0 + 32, y0 + 32)] < 0.12f && w.Snow[World.CIdx(x0 + 8, y0 + 8)] < 0.12f && w.Snow[World.CIdx(x0 + 56, y0 + 56)] < 0.12f) return;
        for (var y = Math.Max(2, y0); y < Math.Min(World.S - 3, y0 + 64); y++) for (var x = Math.Max(2, x0); x < Math.Min(World.S - 3, x0 + 64); x++)
        {
            var c = y * World.Row + x; var pv = (Pave)w.Paving[c]; if (pv is not (Pave.None or Pave.Dirt) || w.WaterD[c] > 0 || w.Block[c] != 0) continue; var wear = pv == Pave.Dirt ? 170 : w.Wear[c]; if (wear < 26) continue; var h = Mx.Hash01(x, y, 77); if (h > 0.10f + wear / 255f * 0.75f) continue; var snow = w.Snow[World.CIdx(x, y)]; if (snow < 0.12f) continue;
            float V(long i) => w.Paving[i] == (byte)Pave.Dirt ? 170 : w.Wear[i]; float gx = V(c + 2) - V(c - 2), gy = V(c + 2 * World.Row) - V(c - 2 * World.Row); var dir = gx * gx + gy * gy < 60 ? Mx.Noise(x / 17f, y / 17f, 5) * MathF.PI : MathF.Atan2(gx, -gy); if (Mx.Hash01(x, y, 78) < 0.5f) dir += MathF.PI; dir += (Mx.Hash01(x, y, 79) - 0.5f) * 0.5f;
            var n = wear > 120 ? 2 : 1; for (var k = 0; k < n; k++) { var kind = Mx.Hash01(x, y, 80 + k) is var q && q < 0.60f ? 4 : q < 0.93f ? 5 : 8; if (kind == 8 && wear < 120) kind = 4; float px = x + Mx.Hash01(x, y, 82 + k), py = y + Mx.Hash01(x, y, 84 + k); t.Marks.Add(new Puff { P = new(px, py, w.HeightAt(px, py)), R = kind == 4 ? 0.15f : kind == 5 ? 0.105f : 0.42f, C = new(0.10f, 0.16f, 0.27f, (0.16f + 0.20f * Mx.Hash01(x, y, 86 + k)) * Mx.Sat((snow - 0.08f) * 3)), Kind = kind, Spin = dir, Stretch = kind == 4 ? 0.42f : kind == 5 ? 0.9f : 0.09f }); }
        }
    }
}
