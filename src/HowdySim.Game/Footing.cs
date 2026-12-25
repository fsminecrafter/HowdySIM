using System.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>
/// What is under the feet. The walk is worked out for level ground; here each foot is taken from there to the ground that is
/// really below it, stays where it has been set down until it is lifted again, and lies flat on slope, stair and porch. The
/// hips sink as far as the lower foot needs.
/// </summary>
public sealed partial class Figures
{
    /// <summary>From the knee to the ankle, and from the ankle to the ground.</summary>
    const float Ankle = 0.395f, Heel = 0.06f;

    /// <summary>One foot: how far it is from where the walk would have it, the ground under it, and a small step to put it right.</summary>
    public struct Tread { public Vector2 Off, At; public float Z, Step; public bool Down; public float Bend, Slant; }

    static void Leg(Vector3 v, out float swing, out float knee, out float splay)
    {
        var d = Math.Clamp(v.Length(), 0.24f, (Thigh + Ankle) * 0.9992f); knee = MathF.Acos(Math.Clamp((d * d - Thigh * Thigh - Ankle * Ankle) / (2 * Thigh * Ankle), -1, 1)); float px = -Ankle * MathF.Sin(knee), pz = -Thigh - Ankle * MathF.Cos(knee);
        splay = MathF.Asin(Math.Clamp(v.Y * d / MathF.Max(0.01f, v.Length()) / -pz, -0.9f, 0.9f)); swing = MathF.IEEERemainder(MathF.Atan2(v.Z, v.X) - MathF.Atan2(pz * MathF.Cos(splay), px), MathF.Tau);
    }

    /// <summary>Sets both feet on the ground. The hips are lowered in <paramref name="g"/>, the legs are bent anew.</summary>
    void Footing(World w, Person p, Seen s, ref Rig g, float size, in Matrix4x4 root, float ph, float go)
    {
        var level = Rz(g.Twist * 0.5f) * Tr(g.Push, g.Sway, g.Hip + g.Bob) * root; var fresh = s.Frame - s.FootAt > 1; var dt = s.Frame == s.FootAt ? 0 : Dt; s.FootAt = s.Frame; var ahead = new Vector2(MathF.Cos(s.Dir), MathF.Sin(s.Dir)); var c = MathF.Cos(ph); var sn = MathF.Sin(ph); var walks = go > 0.12f; var run = Mx.Smooth(2.4f, 4.6f, s.Speed);
        Span<Vector3> goal = stackalloc Vector3[2]; Span<float> pitch = stackalloc float[2]; var sink = 0f;
        for (var i = 0; i < 2; i++)
        {
            ref var f = ref (i == 0 ? ref s.Left_ : ref s.Right_); var side = i == 0 ? -1f : 1f; var (sw, kn, sp) = i == 0 ? (g.LegL, g.KneeL, g.SplayL) : (g.LegR, g.KneeR, g.SplayR); var shin = Sw(-kn) * Tr(0, 0, -Thigh) * Ox(sp) * Sw(sw) * Tr(0, side * 0.085f, 0) * level;
            var a = Vector3.Transform(new Vector3(0, 0, -Ankle), shin); var lift = MathF.Max(0, Vector3.Transform(new Vector3(0, 0, -Shin), shin).Z - s.Z - 0.012f * size); var want = new Vector2(a.X, a.Y); var back = walks ? c * side > (run > 0.5f ? 0.25f : -0.05f) : lift < 0.10f; var other = i == 0 ? s.Right_.Step : s.Left_.Step;
            if (fresh || Vector2.DistanceSquared(want, f.At) > 2.2f) { f = default; f.At = want; f.Z = float.NaN; }
            if (f.Step > 0) { f.Step += dt * 3.6f; f.Off *= MathF.Exp(-dt * 11); if (f.Step >= 1) f.Step = 0; } // a small step on the spot, one foot at a time
            else if (back) { f.Off = f.At - want; var l = f.Off.Length(); var most = (walks ? 0.24f : 0.30f) * size; if (l > most) f.Off *= most / l; if (!walks && l > 0.115f * size && other <= 0) f.Step = 0.001f; }
            else f.Off *= MathF.Exp(-dt * 11);
            f.At = want + f.Off; var up = lift + (f.Step > 0 ? 0.075f * size * MathF.Sin(f.Step * MathF.PI) : 0); f.Down = back && up < 0.03f;
            float h0 = w.FootHeight(f.At.X - ahead.X * 0.05f, f.At.Y - ahead.Y * 0.05f, p.In, p.Level, s.Z), h1 = w.FootHeight(f.At.X + ahead.X * 0.13f, f.At.Y + ahead.Y * 0.13f, p.In, p.Level, s.Z); var ledge = MathF.Abs(h1 - h0) > 0.10f; var h = ledge ? MathF.Max(h0, h1) : h0 + (h1 - h0) * 0.28f; h = Math.Clamp(h, s.Z - 0.42f * size, s.Z + 0.42f * size);
            f.Z = float.IsNaN(f.Z) ? h : h > f.Z ? Mx.Lerp(f.Z, h, 1 - MathF.Exp(-dt * 26)) : Mx.Lerp(f.Z, h, 1 - MathF.Exp(-dt * 15)); if (MathF.Abs(f.Z - s.Z) > 0.6f) f.Z = h;
            // flat while it carries, heel first as it lands, off the toes as it leaves, and hanging loosely in between
            var slope = ledge ? 0 : MathF.Atan2(h1 - h0, 0.18f); var through = i == 0 ? sn : -sn; var land = walks ? 0.30f * MathF.Pow(MathF.Max(0, through), 5) * (1 - run * 0.7f) : 0; var leave = walks ? 0.62f * MathF.Pow(MathF.Max(0, -through), 4) : 0; pitch[i] = slope + (Mx.Lerp(0, (sw - kn) * 0.75f, Mx.Smooth(0.02f, 0.14f, up / size)) + land - leave) * go + (go < 1 ? (1 - go) * Mx.Lerp(0, (sw - kn) * 0.8f, Mx.Smooth(0.03f, 0.16f, up / size)) : 0);
            goal[i] = new Vector3(f.At.X, f.At.Y, f.Z + (Heel + 0.11f * MathF.Sin(MathF.Min(1, leave))) * size + up); if (back || f.Step > 0) sink = MathF.Min(sink, f.Z - s.Z);
        }
        s.Sink = fresh ? sink : Mx.Lerp(s.Sink, sink, 1 - MathF.Exp(-dt * 14)); g.Hip += s.Sink / size;
        if (!Matrix4x4.Invert(Rz(g.Twist * 0.5f) * Tr(g.Push, g.Sway, g.Hip + g.Bob) * root, out var inn)) return;
        for (var i = 0; i < 2; i++)
        {
            var v = Vector3.Transform(goal[i], inn) - new Vector3(0, (i == 0 ? -1 : 1) * 0.085f, 0); Leg(v, out var sw, out var kn, out var sp); var bend = Math.Clamp(pitch[i] - (sw - kn), -0.95f, 0.75f);
            if (i == 0) { (g.LegL, g.KneeL, g.SplayL) = (sw, kn, sp); s.Left_.Bend = bend; s.Left_.Slant = -sp * 0.9f; } else { (g.LegR, g.KneeR, g.SplayR) = (sw, kn, sp); s.Right_.Bend = bend; s.Right_.Slant = -sp * 0.9f; }
        }
    }
    /// <summary>The foot turned about the ankle.</summary>
    static Matrix4x4 Toes(in Tread f) => Tr(0, 0, Ankle) * Ox(f.Slant) * Sw(f.Bend) * Tr(0, 0, -Ankle);

    /// <summary>The back of a beast follows the hill and its legs stay upright. What is left over, when one hoof stands higher than the others, is how far that leg has to bend.</summary>
    bool Hooves(World w, Animal a, Seen s, Models.Dim d, float k, Span<float> under)
    {
        float cx = MathF.Cos(s.Dir) * k, cy = MathF.Sin(s.Dir) * k, fore = d.L * 0.36f, aft = -d.L * 0.37f, across = d.W * 0.30f; for (var q = 0; q < 4; q++) { var x = q < 2 ? fore : aft; var y = (q & 1) == 0 ? -across : across; under[q] = Math.Clamp((w.FootHeight(s.X + cx * x - cy * y, s.Y + cy * x + cx * y, -1, 0, s.Z) - s.Z) / k, -d.Leg * 0.5f, d.Leg * 0.5f); }
        float front = (under[0] + under[1]) / 2, back = (under[2] + under[3]) / 2, rise = MathF.Atan2(front - back, fore - aft), mean = back + (front - back) * -aft / (fore - aft), low = MathF.Min(MathF.Abs(under[0] - under[1]), d.Leg * 0.4f) / 2; low = MathF.Max(low, MathF.Min(MathF.Abs(under[2] - under[3]), d.Leg * 0.4f) / 2);
        var e = s.Fresh || s.Still > 8.9f && s.Slant == 0 ? 1 : 1 - MathF.Exp(-Dt * 9); s.Slant = Mx.Lerp(s.Slant, rise, e); s.Sink = Mx.Lerp(s.Sink, mean - low, e); for (var q = 0; q < 4; q++) under[q] -= s.Sink + (q < 2 ? fore : aft) * MathF.Sin(s.Slant); return true;
    }

    // ------------------------------------------------------------------ breath

    /// <summary>Called as somebody close by gasps: who, how hard, and whether it is in or out.</summary>
    public Action<Person, float, bool> Gasp;

    /// <summary>How far out of breath somebody is, and the beat of it. Of the others it is only known how long they have been running.</summary>
    float Panting(World w, Person p, Seen s)
    {
        if (!p.Alive || p.Riding >= 0 || p.Driving >= 0) { s.Tired = 0; return 0; } if (p.IsPlayer) { var to = Mx.Sat((0.62f - w.Breath) / 0.5f); if (w.Blown) to = MathF.Max(to, 0.8f); s.Tired = s.Fresh ? to : Mx.MoveToward(s.Tired, to, Dt * (to > s.Tired ? 1.1f : 0.28f)); }
        else s.Tired = s.Fresh ? 0 : Mx.Sat(s.Tired + (p.Running && s.Speed > 3 ? Dt / 17 : -Dt / 8));
        var was = s.Pant; s.Pant += Dt * Mx.Lerp(1.5f, 8.2f, MathF.Sqrt(s.Tired)); if (s.Tired > 0.22f && Gasp != null) { int a = (int)MathF.Floor(was / MathF.PI), b = (int)MathF.Floor(s.Pant / MathF.PI); if (a != b) Gasp(p, s.Tired, b % 2 == 0); } if (s.Pant > 1000) s.Pant -= 159 * MathF.Tau; return s.Tired;
    }
}
