using System.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>What a town looks like before it is one: tents round a fire, streets marked with pegs, and a railroad that ends in the grass.</summary>
public sealed partial class Scene
{
    int _railMark;
    void Newtowns()
    {
        if (_railMark != _w.RailMark) { _railMark = _w.RailMark; Rails(); }
        foreach (var t in _w.Towns) if (t.Founder >= 0) { Camped(t); Pegged(t); } foreach (var p in _w.Spurs) if (!p.Open) Unfinished(p);
    }

    void Camped(Town t)
    {
        var l = _w.Tents(t); if (l.Count == 0 && _w.Pot(t) == 0 || Zoom > 90 || !View.Sees(new(t.CX, t.CY, _w.HeightAt(t.CX, t.CY)), 90)) return; for (var i = 0; i < l.Count; i++)
        {
            var (x, y, dir) = l[i]; var z = _w.HeightAt(x, y); if (!View.Sees(new(x, y, z + 1), 3)) continue; var h = Mx.Hash01((int)(x * 3), (int)(y * 3), 4); _r.Put(_m.Tent, Place(x, y, z, dir + (h - 0.5f) * 0.5f, 1), Models.Tint(new[] { 0xFFFFFF, 0xE8DCC0, 0xD8D0B8, 0xF2E6CC }[(int)(h * 3.99f)])); if (Zoom < 45) { var s = new Vector2(-MathF.Sin(dir), MathF.Cos(dir)); var q = new Vector2(x, y) + s * 1.9f + new Vector2(MathF.Cos(dir), MathF.Sin(dir)) * 0.5f; if (h < 0.4f) _r.Put(_m.CrateBox, Place(q.X, q.Y, _w.HeightAt(q.X, q.Y), h * 9, 0.8f), 0xFFFFFFFF); else if (h > 0.7f) _r.Put(_m.Barrel, Place(q.X, q.Y, _w.HeightAt(q.X, q.Y), 0, 0.9f), 0xFFFFFFFF); }
            if (NightK > 0.3f && (int)(h * 97) % 3 == 0) _r.Light(new(x + MathF.Cos(dir) * 1.9f, y + MathF.Sin(dir) * 1.9f, z + 0.7f), 3.2f, new Vector3(1, 0.62f, 0.28f) * NightK * 0.45f);
        }
        // the fire they sit round, a few steps from the wagon and off the street
        var f = _w.Kitchen(t); var fz = _w.HeightAt(f.X, f.Y); _r.Put(_m.Campfire, Place(f.X, f.Y, fz, t.Id, 1.2f), 0xFFFFFFFF); if (_w.Pot(t) is > 0 and var pot && Zoom < 60) for (var i = 0; i < Math.Min(5, 1 + pot / 60); i++) { var q = f + new Vector2(2.5f + i % 3 * 0.95f, -1.2f + i / 3 * 0.9f); _r.Put(i % 2 == 0 ? _m.CrateBox : _m.Barrel, Place(q.X, q.Y, _w.HeightAt(q.X, q.Y), i * 0.7f, 0.85f), 0xFFFFFFFF); } var dry = 1 - 0.8f * Mx.Sat(_w.Sky.Rain * 1.5f); if (Zoom < 60 && (NightK > 0.1f || _w.Hour is < 9 or > 17)) Flames(new(f.X, f.Y, fz), dry);
    }
    /// <summary>An open fire of the size people sit round.</summary>
    void Flames(Vector3 g, float warm)
    {
        if (warm < 0.05f) return; var t = T; var wind = new Vector3(_w.Sky.WindX, _w.Sky.WindY, 0); for (var i = 0; i < 13; i++) { var a = (t * (0.8f + 0.5f * Mx.Hash01(i, 1, 5)) + Mx.Hash01(i, 2, 5)) % 1; var o = Mx.Hash01(i, 3, 5) * 0.24f; var an = i * 2.4f; _r.Puffs.Add(new Puff { P = g + new Vector3(MathF.Cos(an) * o, MathF.Sin(an) * o, 0.12f + a * 0.85f * warm) + wind * a * a * 0.12f, R = (0.17f + 0.08f * Mx.Hash01(i, 4, 5)) * (1 - a * 0.75f), C = new(1, 0.72f - 0.42f * a, 0.22f - 0.16f * a, 0.85f * (1 - a) * warm), Kind = 1, Glow = 3.0f * (1 - a) + 0.6f, Spin = i + t * 2, Stretch = 1.5f }); }
        for (var i = 0; i < 9; i++) { var a = (t * 0.10f + i / 9f) % 1; _r.Puffs.Add(new Puff { P = g + new Vector3(MathF.Sin(t * 0.6f + i * 3) * 0.3f * a, MathF.Cos(t * 0.5f + i * 2) * 0.3f * a, 0.9f + a * 6.5f) + wind * a * a * 3, R = 0.18f + a * 1.1f, C = new(0.42f, 0.41f, 0.40f, 0.26f * (1 - a) * warm), Spin = i * 1.7f + a, Stretch = 1 }); }
        _r.Light(g + new Vector3(0, 0, 0.9f), 9, new Vector3(1, 0.52f, 0.20f) * warm * (0.75f + 0.18f * MathF.Sin(t * 13) * MathF.Sin(t * 7.3f)) * (0.35f + 1.35f * NightK));
    }

    void Stake(float x, float y, bool rag) { var z = _w.HeightAt(x, y); if (!View.Sees(new(x, y, z + 0.4f), 1)) return; _r.Put(_m.Peg, Place(x, y, z, x + y), 0xFFFFFFFF); if (rag) _r.Put(_m.Rag, Place(x, y, z + 0.74f, MathF.Atan2(_w.Sky.WindY, _w.Sky.WindX + 0.01f) + 0.2f * MathF.Sin(T * 5 + x)), 0xFFFFFFFF); }
    /// <summary>A street nobody has levelled yet: pegs along both sides, with a rag on every second one.</summary>
    void Pegged(Town t)
    {
        if (Zoom > 60) return; foreach (var s in t.Streets) { if (!s.Raw) continue; var half = s.Width / 2f; for (var k = (Math.Max(0, s.Graded) + 7) / 8 * 8; k <= s.Len; k += 8) foreach (var o in new[] { -half, half }) if (s.AlongX) Stake(s.X0 + k, s.Y0 + o, k % 16 == 0); else Stake(s.X0 + o, s.Y0 + k, k % 16 == 0); }
    }

    /// <summary>A line on its way to a town: what is laid already, the ties and rails at its end, and pegs where it is to go on.</summary>
    void Unfinished(Spur p)
    {
        if (Zoom > 90) return; if (p.X.Count > 1)
        {
            var laid = MathF.Min(p.Laid, p.Len); for (var s = 1f; s < p.Len; s += 2)
            {
                var (a, d, z) = _w.SpurAt(p, s); if (!View.Sees(new(a.X, a.Y, z), 6)) { s += 4; continue; } if (s <= laid) { Bed(a, d, z + 0.05f, _w.SpurAt(p, s + 1).z - _w.SpurAt(p, s - 1).z, s); var gz = _w.HeightAt(a.X, a.Y); if (z - gz > 0.45f && (int)(s / 2) % 2 == 0) { var n = new Vector2(-MathF.Sin(d), MathF.Cos(d)); foreach (var q in new[] { -1.1f, 1.1f }) _r.Put(_m.Pile, Place(a.X + n.X * q, a.Y + n.Y * q, z - 0.02f, 0, new Vector3(1, 1, (z - gz + 0.6f) / 2.6f)), 0xFFFFFFFF); _r.Put(_m.BridgeRail, Place(a.X, a.Y, z - 0.95f, d + MathF.PI / 2, new Vector3(2.6f, 1.6f, 0.9f)), 0xFFFFFFFF); } }
                else if ((int)(s / 2) % 9 == 0 && Zoom < 60) { var n = new Vector2(-MathF.Sin(d), MathF.Cos(d)) * 2; Stake(a.X + n.X, a.Y + n.Y, true); Stake(a.X - n.X, a.Y - n.Y, false); }
            }
        }
        for (var s = p.Len + 1; s < p.Laid; s += 2) { var (a, d, z) = _w.Railhead(p, s); if (View.Sees(new(a.X, a.Y, z), 3)) Bed(a, d, z + 0.05f, 0, s); }
        if (p.Stock[(int)G.Plank] + p.Stock[(int)G.Iron] > 0) { var (a, d, z) = _w.Railhead(p, p.Laid); var n = new Vector2(-MathF.Sin(d), MathF.Cos(d)); var q = a + n * 3.4f; if (View.Sees(new(q.X, q.Y, z), 4)) { var h = _w.HeightAt(q.X, q.Y); if (p.Stock[(int)G.Plank] > 0) _r.Put(_m.BeamPile, Place(q.X, q.Y, h, d), Models.Tint(0xB89A78)); if (p.Stock[(int)G.Iron] > 0) { q = a - n * 3; h = _w.HeightAt(q.X, q.Y); for (var i = 0; i < Math.Min(5, 1 + p.Stock[(int)G.Iron] / 12); i++) _r.Put(_m.RailPiece, Place(q.X + n.X * i * 0.12f, q.Y + n.Y * i * 0.12f, h + 0.02f + i * 0.05f, d), 0xFFFFFFFF); } } }
        void Bed(Vector2 a, float d, float z, float dz, float s) { _r.Put(_m.RailPiece, Shear(dz / 2) * Place(a.X, a.Y, z, d), 0xFFFFFFFF); if (Zoom < 60) for (var i = 0; i < 3; i++) { var q = i * 0.66f - 0.66f; var (sn, cs) = MathF.SinCos(d); _r.Put(_m.Tie, Place(a.X + cs * q, a.Y + sn * q, z + dz / 2 * q, d + 0.03f * MathF.Sin((s + q) * 9)), Models.Tint(0xFFFFFF, 0.85f + 0.2f * Mx.Hash01((int)((s + q) * 3), 4))); } }
    }
}
