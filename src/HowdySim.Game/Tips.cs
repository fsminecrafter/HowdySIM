using System.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>Wreckage that has been swept up: piles at the roadside, a load on a wagon, an armful, and the tip outside town where it burns.</summary>
public sealed partial class Wreck
{
    static uint Dye(uint rgb, Mat m, float k) { float r = (rgb >> 16 & 255) * k, g = (rgb >> 8 & 255) * k, b = (rgb & 255) * k; return Models.Tint((int)Math.Min(255, r) << 16 | (int)Math.Min(255, g) << 8 | (int)Math.Min(255, b)) & 0xFFFFFF | (uint)m << 24; }
    static readonly uint[] Boards = [0xA8845A, 0x8E6E4A, 0xB99A70, 0x7C5C40, 0xC8B08A, 0xD8D0C0, 0x9A6A4A];
    /// <summary>A pile of so many broken pieces, always the same ones for the same seed, so that it only grows or shrinks.</summary>
    void Mound(Renderer r, Matrix4x4 root, int n, float wide, float tall, float stone, int seed, float char_ = 0, float across = 1, bool small = false)
    {
        for (var i = 0; i < n; i++)
        {
            float H(int k) => Mx.Hash01(i, k, seed); var o = MathF.Sqrt((i + 0.4f) / n) * (0.75f + 0.35f * H(1)); var a = i * 2.39996f + H(2); var up = MathF.Max(0, 1 - o) * (0.35f + 0.65f * H(3)); var p = new Vector3(MathF.Cos(a) * o * wide, MathF.Sin(a) * o * wide * across, 0.05f + up * tall);
            var hard = H(4) < stone; var h = hard ? new Vector3(0.12f + 0.05f * H(5), 0.065f, 0.045f) * (H(6) < 0.3f ? 1.7f : 1) : new Vector3(0.22f + 0.55f * H(5), 0.05f + 0.05f * H(6), 0.018f + 0.02f * H(7)); if (small) h *= 0.62f;
            var q = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, H(8) * MathF.Tau) * Quaternion.CreateFromAxisAngle(Vector3.UnitY, (H(9) - 0.5f) * (0.3f + 1.1f * (1 - o))) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, (H(10) - 0.5f) * 0.8f);
            var burnt = Mx.Sat(char_ * 1.5f - H(11) * 0.5f); var c = hard ? Dye(H(12) < 0.8f ? 0xA8583Eu : 0x9A948Au, H(12) < 0.8f ? Mat.Brick : Mat.Stone, 0.85f + 0.2f * H(13)) : Dye(Boards[(int)(H(12) * Boards.Length)], Mat.Boards, (0.8f + 0.3f * H(13)) * (1 - 0.82f * burnt));
            var m = Matrix4x4.CreateScale(h * 2) * Matrix4x4.CreateFromQuaternion(q) * Matrix4x4.CreateTranslation(p) * root; r.Put(_unit[c >> 24 & 31], new Inst { M0 = new(m.M11, m.M21, m.M31, m.M41), M1 = new(m.M12, m.M22, m.M32, m.M42), M2 = new(m.M13, m.M23, m.M33, m.M43), Tint = c & 0xFFFFFF, Fade = 1, Id = (i % 97 + 1) / 200f });
        }
    }
    public void Load(Renderer r, Matrix4x4 bed, Vehicle v) { if (v.Junk > 1) Mound(r, Matrix4x4.CreateTranslation(-0.35f, 0, 0.88f) * bed, 10 + (int)(v.Junk / World.WagonLoad * 46), 1.05f, 0.25f + v.Junk / World.WagonLoad * 0.55f, v.JunkStone, v.Id * 17 + 3, 0, 0.5f); }
    public void Armful(Renderer r, Matrix4x4 at, Person p) { if (p.Junk > 0.5f) Mound(r, at, 7, 0.16f, 0.16f, p.JunkStone, p.Id, 0, 1, true); }

    /// <summary>What lies at the roadside in front of a wrecked house, waiting for the wagon.</summary>
    public void Kerb(Renderer r, Building b) { if (b.Junk < 1) return; var n = 5 + (int)MathF.Min(130, b.Junk * 0.06f); var wide = 0.45f + 0.17f * MathF.Cbrt(b.Junk); var at = b.ToWorld(b.DoorU > b.W / 2f ? b.W * 0.2f : b.W * 0.8f, -2.4f - wide * 0.6f); Mound(r, Matrix4x4.CreateRotationZ(b.DirOf(1, 0)) * Matrix4x4.CreateTranslation(at.X, at.Y, _w.HeightAt(at.X, at.Y)), n, wide, wide * 0.55f, World.Stony(b), b.Id * 31 + 7, 0, 0.6f); }

    /// <summary>The tip: bricks that nobody wants, boards on top of them, and now and then a fire that can be seen from the street.</summary>
    public void Tip(Renderer r, Town t, float time, float night, float zoom, Vector3 wind)
    {
        if (t.TipWood + t.TipStone < 1) return; var g = new Vector3(t.TipX, t.TipY, _w.HeightAt(t.TipX, t.TipY)); var root = Matrix4x4.CreateTranslation(g);
        if (t.TipStone > 1) Mound(r, root, 10 + (int)MathF.Min(170, t.TipStone * 0.05f), 1.2f + 0.16f * MathF.Cbrt(t.TipStone), 0.4f + 0.04f * MathF.Cbrt(t.TipStone), 0.94f, t.Id + 91, 0.7f);
        var w = 0.7f + 0.17f * MathF.Cbrt(t.TipWood); if (t.TipWood > 1) Mound(r, root * Matrix4x4.CreateTranslation(0, 0, 0.12f), 10 + (int)MathF.Min(190, t.TipWood * 0.06f), w, w * 0.62f, 0, t.Id + 17, t.TipFire); var f = t.TipFire; if (f <= 0.02f || zoom > 90) return;
        var n = 6 + (int)(18 * f); for (var i = 0; i < n; i++) { var a = (time * (0.7f + 0.5f * Mx.Hash01(i, 1, 3)) + Mx.Hash01(i, 2, 3)) % 1; var o = Mx.Hash01(i, 3, 3) * w * 0.62f; var an = i * 2.4f; var p = g + new Vector3(MathF.Cos(an) * o, MathF.Sin(an) * o, 0.25f + w * 0.3f + a * (0.9f + 1.5f * f)) + wind * a * a * 0.35f; r.Puffs.Add(new Puff { P = p, R = (0.30f + 0.42f * f) * (1 - a * 0.75f), C = new(1, 0.72f - 0.42f * a, 0.22f - 0.16f * a, 0.85f * (1 - a)), Kind = 1, Glow = 3.2f * (1 - a) + 0.6f, Spin = i + time * 2, Stretch = 1.5f }); }
        for (var i = 0; i < 16; i++) { var a = (time * 0.085f + i / 16f) % 1; var p = g + new Vector3(MathF.Sin(time * 0.6f + i * 3) * 0.5f * a, MathF.Cos(time * 0.5f + i * 2) * 0.5f * a, 1.2f + w * 0.5f + a * 13) + wind * a * a * 5; r.Puffs.Add(new Puff { P = p, R = 0.7f + a * 3.4f, C = new(0.30f, 0.28f, 0.27f, 0.46f * (1 - a) * Mx.Sat(f * 2)), Spin = i * 1.7f + a, Stretch = 1 }); }
        r.Light(g + new Vector3(0, 0, 1.4f), 9 + 7 * f, new Vector3(1, 0.50f, 0.18f) * f * (0.9f + 0.25f * MathF.Sin(time * 13) * MathF.Sin(time * 7.3f)) * (0.6f + 1.6f * night));
    }
}
