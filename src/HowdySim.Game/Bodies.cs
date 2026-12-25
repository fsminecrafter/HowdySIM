using System.Numerics;
using System.Runtime.InteropServices;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>What the eye remembers of something that moves, so it can glide between simulation ticks and swing its legs.</summary>
public sealed class Seen
{
    public float X, Y, Z, Dir, Phase, Speed, Blend, Mix = 1; public long Frame = -10; public bool Fresh = true;
    public Vector2 Off; public float LeapX, LeapY;                       // ground still to be walked after being moved through a door
    public Rig Now, Left; public float Since = 99, Quick = 11; public int Key; // the last joints drawn, and how far they were from where they should be when something changed
    public int Held = -1, HeldWas = -1, Beat; public float HeldT = 9, Still, Mask, Look, Puff; // what is in the hand, how long they have stood still, the kerchief, where the head is turned
    public Figures.Tread Left_, Right_; public long FootAt = -10; public float Sink, Tired, Pant, Slant; // where the feet stand, how far the hips have sunk, and how short of breath they are
    public bool Bench, Cased; // sitting in a coach, and with the legs behind its side
    public int On = -1; public Vector3 Last, Jump; public float JumpT = 9;      // climbing on and off things
}

/// <summary>Every joint of a figure as plain numbers, so any pose can be eased into any other.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Rig
{
    public float Hip, Push, Sway, Bob, Lean, Roll, Twist, Nod, Turn, Tilt, LegL, LegR, KneeL, KneeR, SplayL, SplayR, ArmL, ArmR, ElbL, ElbR, OutL, OutR, InL, InR, Lay, GunUp, Tip;
    const int N = 27; static Span<float> F(ref Rig r) => MemoryMarshal.CreateSpan(ref r.Hip, N);
    public static Rig Less(Rig a, Rig b) { var x = F(ref a); var y = F(ref b); for (var i = 0; i < N; i++) { x[i] -= y[i]; } foreach (var i in new[] { 16, 17, 18, 19, 20, 21, 22, 23 }) x[i] = MathF.IEEERemainder(x[i], MathF.Tau); return a; }
    public float this[int i] => F(ref this)[i]; public const int Joints = N; public static readonly string[] Names = ["Hip", "Push", "Sway", "Bob", "Lean", "Roll", "Twist", "Nod", "Turn", "Tilt", "LegL", "LegR", "KneeL", "KneeR", "SplayL", "SplayR", "ArmL", "ArmR", "ElbL", "ElbR", "OutL", "OutR", "InL", "InR", "Lay", "GunUp", "Tip"];
    public static Rig Plus(Rig a, Rig b, float k) { var x = F(ref a); var y = F(ref b); for (var i = 0; i < N; i++) x[i] += y[i] * k; return a; }
}

/// <summary>
/// People. A pose says where the hands and feet should be, two-jointed limbs reach for them, and whatever changes is
/// carried over from the old shape to the new one without slowing anything that swings.
/// </summary>
public sealed partial class Figures
{
    /// <summary>The moment being drawn, between two ticks of the world.</summary>
    public double Moment; public Person Watched;

    const float Thigh = 0.42f, Shin = 0.455f, Upper = 0.29f, Lower = 0.30f;

    /// <summary>The angles that put a hand at a point. An arm never quite straightens, or the elbow would snap. The point is measured from the waist: x ahead, y to the right, z up. The last number turns the elbow out.</summary>
    static (float arm, float elbow, float o) Reach(int side, float x, float y, float z, float turn)
    {
        y -= side * 0.245f; z -= 0.50f; const float Full = Upper + Lower, Near = Full * 0.86f, Rest = Full * 0.13f; var d = MathF.Max(0.10f, MathF.Sqrt(x * x + y * y + z * z)); if (d > Near) d = Near + Rest * (1 - MathF.Exp(-(d - Near) / Rest)); var e = MathF.Acos(Math.Clamp((d * d - Upper * Upper - Lower * Lower) / (2 * Upper * Lower), -1, 1));
        float vx = Lower * MathF.Sin(e), vz = -Upper - Lower * MathF.Cos(e), q = -side * turn, ux = vx * MathF.Cos(q), uy = vx * MathF.Sin(q), rho = MathF.Sqrt(uy * uy + vz * vz); if (rho < 1e-4f) return (0, e, 0);
        var o = -MathF.Acos(Math.Clamp(y / rho, -1, 1)) - MathF.Atan2(vz, uy); var w = uy * MathF.Sin(o) + vz * MathF.Cos(o); return (MathF.IEEERemainder(MathF.Atan2(z, x) - MathF.Atan2(w, ux), MathF.Tau), e, MathF.IEEERemainder(o, MathF.Tau));
    }
    static (float leg, float knee) Step(float x, float z) { var d = Math.Clamp(MathF.Sqrt(x * x + z * z), 0.12f, (Thigh + Shin) * 0.9995f); var e = MathF.Acos(Math.Clamp((d * d - Thigh * Thigh - Shin * Shin) / (2 * Thigh * Shin), -1, 1)); return (MathF.IEEERemainder(MathF.Atan2(z, x) - MathF.Atan2(-Thigh - Shin * MathF.Cos(e), -Shin * MathF.Sin(e)), MathF.Tau), e); }

    static float Ease(float t) { t = Mx.Sat(t); return t * t * (3 - 2 * t); }
    /// <summary>Up slowly, down fast, over and over: 1 at the top.</summary>
    static float Pump(float t, float sharp) { var f = t - MathF.Floor(t); return f < sharp ? Ease(f / sharp) : 1 - MathF.Pow((f - sharp) / (1 - sharp), 1.6f); }
    /// <summary>Up, a pause, and down again within one round.</summary>
    static float Lift(float t, float up, float down) { var f = t - MathF.Floor(t); return Ease(f / up) * (1 - Ease((f - down) / (1 - down))); }

    /// <summary>One person. <paramref name="seat"/> is the height of whatever they sit on, when riding or driving.</summary>
    bool Haft(int m) => m >= 0 && (m == _m.Axe || m == _m.BigAxe);
    public void Person(World w, Person p, Seen s, float lit, float fade, float seat = 0, bool mask = false)
    {
        var size = w.SizeOf(p); var age = p.Age(w.Day); var adult = size > 0.85f; var id = (p.Id % 997 + 1) / 1000f; var t = T + p.Id * 1.37f % 600; var ph = s.Phase; var go = seat > 0 ? 0 : Mx.Smooth(0.05f, 0.9f, s.Speed); var moving = go > 0.1f;
        var pose = p.Dead ? Pose.Dead : p.Surrender > 0 && p.Riding < 0 ? Pose.HandsUp : p.Pose; if (moving && pose is Pose.Stand or Pose.Talk or Pose.Crouch or Pose.Lean or Pose.Baton or Pose.Write or Pose.Knock or Pose.Eat or Pose.Work or Pose.Drink) pose = Pose.Walk; if (!moving && pose == Pose.Walk) pose = Pose.Stand; if (seat > 0 && pose is not Pose.Aim and not Pose.HandsUp and not Pose.Dead) pose = p.Driving >= 0 ? Pose.Drive : s.Bench ? Pose.Drive : Pose.Ride;
        var trade = w.SlotOf(p)?.Trade ?? Trade.None; var crouched = p.Pose == Pose.Crouch || p.IsPlayer && w.Ctl.Crouch && pose is Pose.Stand or Pose.Walk; var blue = adult && w.InUniform(p); var female = p.Female; var man = !female && adult;
        var two = p.IsPlayer && w.TwoHolsters ? w.OffGun : G.Count; var left = two == G.Count ? -1 : _m.Guns[(int)two]; var both = left >= 0 && w.Both; var gun = Goods.IsGun(p.Weapon) ? _m.Guns[(int)p.Weapon] : p.Weapon switch { G.Knife => _m.Knife, G.Tools => _m.Axe, G.Broadaxe => _m.BigAxe, G.Throw => _m.Dart, G.Dynamite => _m.Stick, G.Charge => _m.Keg, G.Blaster => _m.BlastBox, G.Kerosene => _m.Can, G.Matches => _m.Matchstick, _ => -1 }; var arm = Goods.IsGun(p.Weapon); var longGun = arm && !Goods.IsSidearm(p.Weapon);
        float H(int n, int salt = 0) => Mx.Hash01(p.Id, n, salt); int Slot(float len, int salt = 0) => (int)MathF.Floor((t + H(salt, 77) * len) / len);

        // ---- where everything should be
        var g = new Rig { Hip = 0.866f, OutL = -0.14f, OutR = 0.14f, ElbL = 0.22f, ElbR = 0.22f }; int held = -1, off = -1, act = 0; var carry = false; var plant = true; float footL = 0.04f, footR = -0.04f, wide = 0.02f, quick = 11; int worn = -1; Vector3 shaftLow = default; float shaftAt = 0; var shaft = -1;
        void R(float x, float y, float z, float turn = 0.35f) => (g.ArmR, g.ElbR, g.OutR, g.InR) = Four(Reach(1, x, y, z, turn), turn); void L(float x, float y, float z, float turn = 0.35f) => (g.ArmL, g.ElbL, g.OutL, g.InL) = Four(Reach(-1, x, y, z, turn), turn); static (float, float, float, float) Four((float a, float e, float o) q, float turn) => (q.a, q.e, q.o, turn);
        void RightTo(float k, float x, float y, float z, float turn = 0.35f) { if (k <= 0) return; var (a, e, o) = Reach(1, x, y, z, turn); g.ArmR = Arc(g.ArmR, a, k); g.ElbR = Mx.Lerp(g.ElbR, e, k); g.OutR = Arc(g.OutR, o, k); g.InR = Mx.Lerp(g.InR, turn, k); } void LeftTo(float k, float x, float y, float z, float turn = 0.35f) { if (k <= 0) return; var (a, e, o) = Reach(-1, x, y, z, turn); g.ArmL = Arc(g.ArmL, a, k); g.ElbL = Mx.Lerp(g.ElbL, e, k); g.OutL = Arc(g.OutL, o, k); g.InL = Mx.Lerp(g.InL, turn, k); } static float Arc(float a, float b, float k) => a + MathF.IEEERemainder(b - a, MathF.Tau) * k;
        void Tool(int model, float at) { shaft = model; shaftAt = at; } // a long handle that runs through both hands, held by the right one this far up

        var tired = Panting(w, p, s); var breath = MathF.Sin(s.Pant + p.Id % 7) + 0.22f * tired * MathF.Sin(s.Pant * 2 + p.Id % 7 * 2); g.ArmL = breath * 0.02f; g.ArmR = -breath * 0.02f; g.Lean = breath * 0.008f; g.Bob = breath * 0.003f;
        var cold = p.Warm < 0.35f; var stoop = age > 64 ? 0.20f : 0; var hurt = p.Health < 45 && p.Alive; var drunk = Mx.Sat((p.Drunk - 0.3f) * 1.6f);

        void Stride(float k)
        {
            var run = Mx.Smooth(2.4f, 4.6f, s.Speed); k *= go; var old = stoop > 0 ? 0.72f : 1; var a = Mx.Lerp(0.46f, 0.98f, run) * k * old; float sn = MathF.Sin(ph), cs = MathF.Cos(ph); plant = false; var bend = Mx.Lerp(0.85f, 1.65f, run) * k;
            g.LegL = a * sn + run * 0.10f; g.LegR = -a * sn + run * 0.10f; static float Fold(float c) { c = 0.5f + 0.5f * c; return c * c * c; } g.KneeL = 0.05f * k + bend * Fold(MathF.Cos(ph + 0.15f)) + 0.10f * k * Fold(MathF.Cos(ph - 2.5f)); g.KneeR = 0.05f * k + bend * Fold(MathF.Cos(ph + 0.15f + MathF.PI)) + 0.10f * k * Fold(MathF.Cos(ph - 2.5f + MathF.PI)); // it folds as the leg comes through, and gives a little as the weight lands
            if (hurt) { g.KneeR *= 0.35f; g.LegR *= 0.55f; g.Roll += 0.10f * MathF.Max(0, sn); g.Bob -= 0.03f * MathF.Max(0, sn); } g.Bob += (Hop(ph + MathF.PI / 2) * Mx.Lerp(0.030f, 0.095f, run) - 0.022f) * k; g.Sway += 0.020f * cs * k * (1 - run * 0.6f); g.Roll += 0.022f * cs * k; g.Lean += (0.035f + run * 0.20f) * k; g.Twist += Mx.Lerp(0.13f, 0.20f, run) * sn * k; g.Turn += 0.5f * g.Twist; quick = 12;
        }
        void Swing(float k)
        {
            var run = Mx.Smooth(2.4f, 4.6f, s.Speed); k *= go; var sn = MathF.Sin(ph); var way = adult ? p.Id % 6 : 0; var amp = Mx.Lerp(way switch { 1 => 0.40f, 2 => 0.60f, 5 => 0.30f, _ => 0.46f }, 0.95f, run) * k * (female ? 0.8f : 1); g.ArmL = -amp * sn; g.ArmR = amp * sn; g.ElbL = Mx.Lerp(0.24f, 0.24f + 0.16f * MathF.Max(0, -sn), k) + run * 1.2f * k; g.ElbR = Mx.Lerp(0.24f, 0.24f + 0.16f * MathF.Max(0, sn), k) + run * 1.2f * k; g.InL = g.InR = run * 0.45f;
            if (run > 0.5f) return; if (way == 1) { g.OutL = -0.26f; g.OutR = 0.26f; g.Roll += 0.03f * MathF.Cos(ph) * k; g.Lean -= 0.02f; } else if (way == 3 && man) { R(0.10f, 0.20f, 0.02f, 0.9f); L(0.10f, -0.20f, 0.02f, 0.9f); } else if (way == 4) { g.Lean += 0.06f; g.Nod += 0.10f; } if (p.Carrying > 60) { g.Lean += 0.10f; }
        }
        void Seat(float h) { g.Hip = h; plant = false; g.LegL = g.LegR = 1.48f; g.KneeL = g.KneeR = Mx.Lerp(0.6f, 1.45f, Mx.Sat((h - 0.2f) / 0.3f)); g.SplayL = -0.08f; g.SplayR = 0.08f; quick = 7; }
        void Cross() { R(0.20f, -0.10f, 0.27f, 1.0f); L(0.23f, 0.11f, 0.30f, 1.05f); }
        void Hips() { R(0.02f, 0.21f, 0.04f, 1.45f); L(0.02f, -0.21f, 0.04f, 1.45f); }
        void Belt() { R(0.13f, 0.12f, 0.06f, 1.0f); L(0.13f, -0.12f, 0.06f, 1.0f); }
        void Weight(int side) { g.Sway += side * 0.045f; g.Roll += side * 0.035f; if (side > 0) { footL = 0.12f; footR = -0.02f; } else { footR = 0.12f; footL = -0.02f; } g.Hip -= 0.012f; }
        void LookRound(float k = 1) { g.Turn += k * 0.85f * Mx.Noise(t * 0.22f, p.Id % 97); g.Twist += k * 0.16f * Mx.Noise(t * 0.22f, p.Id % 97); g.Nod += k * 0.07f * Mx.Noise(t * 0.31f, p.Id % 89 + 30); }
        void Smoke(float pace) { worn = p.Id % 3 == 0 && !female ? _m.Pipe : _m.Cigar; var k = Lift(t / pace, 0.22f, 0.45f); L(0.05f, -0.22f, 0.02f, 1.0f); R(Mx.Lerp(0.20f, 0.19f, k), Mx.Lerp(0.22f, 0.06f, k), Mx.Lerp(0.05f, 0.67f, k), 0.75f); g.Nod -= 0.10f * Lift(t / pace - 0.45f, 0.2f, 0.6f); s.Puff = k > 0.9f ? 1.6f : s.Puff; }

        /// Run out of breath: first bent over with the hands on the knees, then upright with the hands on the hips and the head back, last a sleeve across the brow.
        void Spent()
        {
            quick = 5; if (tired > 0.55f) { act = 32; var look = Lift(t / 3.7f, 0.18f, 0.42f) * 0.42f; g.Push = -0.11f; g.Hip -= 0.075f; footL = 0.09f; footR = -0.05f; wide = 0.075f; g.Lean = 1.06f + 0.055f * breath; g.Bob += 0.016f * breath; R(0.335f, 0.125f, 0.012f, 0.25f); L(0.335f, -0.125f, 0.012f, 0.25f); g.Nod += 0.16f - 0.05f * breath - look; g.Roll += 0.02f * MathF.Sin(t * 0.9f); }
            else if (tired > 0.2f) { act = 33; Hips(); g.Lean += -0.07f - 0.045f * breath; g.Nod -= 0.20f + 0.05f * breath; g.Bob += 0.010f * breath; g.OutL -= 0.05f * breath; g.OutR += 0.05f * breath; g.Sway += 0.02f * MathF.Sin(t * 0.8f); footL = 0.08f; footR = -0.04f; wide = 0.05f; }
            else { act = 34; var k = Mx.Sat(tired / 0.2f); Weight(1); R(0.185f, 0.12f - 0.17f * (1 - k), 0.74f, 0.95f); g.Nod += 0.10f; g.Lean += 0.03f * breath; }
        }
        void Idle()
        {
            if (tired > 0.06f && adult && !p.Drawn && !blue) { Spent(); return; }
            // what the body is complaining about comes first, then habits, which everybody has their own choice of
            if (cold) { act = 11; var k = MathF.Sin(t * 13); if (H(Slot(5), 2) < 0.5f) { R(0.20f, -0.12f, 0.30f + 0.015f * k, 1.0f); L(0.22f, 0.12f, 0.32f - 0.015f * k, 1.05f); } else { act = 12; R(0.20f, 0.03f, 0.60f + 0.02f * k, 0.8f); L(0.20f, -0.03f, 0.60f - 0.02f * k, 0.8f); } g.Lean += 0.08f; g.Nod += 0.12f; g.Bob += 0.006f * MathF.Sin(t * 22); return; }
            if (drunk > 0) { act = 13; g.Roll += 0.10f * drunk * MathF.Sin(t * 1.1f); g.Lean += 0.08f * drunk * MathF.Sin(t * 0.8f + 1); g.Sway += 0.05f * drunk * MathF.Sin(t * 1.1f - 0.5f); g.Nod += 0.15f * drunk; return; }
            var n = Slot(6.5f); var h = H(n, 3); act = 1; if (hurt) { act = 14; g.Lean += 0.22f; g.Nod += 0.15f; R(0.16f, -0.02f, 0.20f, 0.9f); return; } if (p.Sick > 0.3f && h < 0.4f) { act = 15; var k = MathF.Max(0, MathF.Sin(t * 7)) * Mx.Smooth(0.2f, 0.4f, MathF.Sin(t * 1.3f)); g.Lean += 0.12f + 0.12f * k; g.Nod += 0.2f * k; R(0.17f, 0.02f, 0.64f, 0.7f); return; }
            if (p.Food < 0.2f && h < 0.35f) { act = 16; R(0.17f, -0.02f, 0.15f + 0.02f * MathF.Sin(t * 2), 0.9f); g.Lean += 0.10f; g.Nod += 0.12f; return; } if (p.Rest < 0.22f && h < 0.4f) { act = 17; var k = Lift(t / 6.5f, 0.25f, 0.6f); RightTo(k, 0.18f, 0.04f, 0.66f, 0.8f); g.Nod -= 0.22f * k; g.Lean -= 0.06f * k; return; }
            if (p.IsPlayer && (s.Still < 4 || p.Drawn)) { act = 2; g.Turn += 0; return; } if (blue) h = 0.1f + h * 0.45f; if (w.Time < p.SmokeUntil && h < 0.8f || adult && p.Id % 5 == 0 && !female && h < 0.35f) { act = 8; Weight(1); Smoke(5.2f); return; }
            if (!adult) { if (h < 0.3f) { act = 20; var k = MathF.Abs(MathF.Sin(t * 5)); g.Bob += 0.05f * k; g.ArmL = -0.3f; g.ArmR = -0.3f; g.OutL = -0.5f - 0.2f * k; g.OutR = 0.5f + 0.2f * k; plant = false; g.KneeL = g.KneeR = 0.10f * (1 - k); return; } if (h < 0.5f) { act = 21; R(-0.12f, 0.06f, 0.0f, 0.6f); L(-0.12f, -0.06f, 0.0f, 0.6f); g.Roll += 0.08f * MathF.Sin(t * 2.2f); LookRound(); return; } LookRound(1.3f); return; }
            switch ((int)(h * 12))
            {
                case 0: act = 3; Weight(1); Hips(); LookRound(0.6f); break;
                case 1: act = 4; Belt(); Weight(-1); LookRound(0.8f); break;
                case 2: act = 5; Cross(); Weight(1); LookRound(); break;
                case 3: act = 6; Weight(-1); LookRound(); if (man) { var k = Lift(t / 6.5f, 0.18f, 0.7f); RightTo(k, 0.27f, 0.04f, 0.36f, 0.6f); g.Nod += 0.34f * k; if (k > 0.3f) held = _m.Watch; } break;
                case 4: act = 7; { var k = Lift(t / 3.25f, 0.2f, 0.5f); RightTo(k, p.Hat > 0 ? 0.15f : 0.02f, 0.13f, p.Hat > 0 ? 0.83f : 0.86f, 0.6f); g.Nod += 0.10f * k; LookRound(0.5f); } break;
                case 5: act = 9; { var k = Lift(t / 6.5f, 0.3f, 0.6f); LeftTo(k, -0.10f, -0.12f, 0.02f, 1.2f); RightTo(k, -0.10f, 0.12f, 0.02f, 1.2f); g.Lean -= 0.16f * k; g.Nod -= 0.12f * k; } break;
                case 6: act = 10; Belt(); footR = 0.14f; plant = true; g.Bob += 0; g.Nod += 0.04f; g.Roll += 0.01f * MathF.Sin(t * 6); break;
                case 7: act = 18; R(-0.15f, 0.04f, 0.02f, 0.5f); L(-0.16f, -0.05f, 0.0f, 0.5f); g.Lean -= 0.04f; g.Bob += 0.012f * MathF.Max(0, MathF.Sin(t * 1.7f)); LookRound(0.8f); break;
                case 8: act = 19; Weight(1); { var k = Lift(t / 6.5f, 0.15f, 0.55f); RightTo(k, 0.10f, 0.15f, 0.64f + 0.02f * MathF.Sin(t * 9), 0.9f); g.Tilt += 0.10f * k; } break;
                case 9: act = 22; Weight(-1); R(0.10f, 0.20f, 0.03f, 1.0f); LookRound(); break;
                default: act = 1; Weight(h > 0.85f ? 1 : -1); LookRound(); break;
            }
        }

        // ---- trades
        void Counter() { g.Lean += 0.06f; g.Nod += 0.16f; }
        void Ledger() { act = 41; off = _m.Pad; held = _m.Pencil; L(0.30f, -0.07f, 0.20f, 0.6f); var k = t * 7; R(0.32f + 0.012f * MathF.Sin(k * 1.7f), -0.02f + 0.03f * MathF.Sin(t * 0.9f) + 0.008f * MathF.Sin(k), 0.25f, 0.7f); g.Nod += 0.34f; g.Lean += 0.08f; }
        void Sweep() { act = 42; var k = MathF.Sin(t * 2.5f); R(0.30f, -0.14f + 0.18f * k, 0.12f, 0.5f); L(0.22f, -0.12f - 0.05f * k, 0.46f, 0.6f); Tool(_m.Broom, 0.15f); g.Twist += -0.22f * k; g.Lean += 0.16f; g.Nod += 0.22f; footL = 0.16f; footR = -0.14f; g.Hip -= 0.02f; }
        void Wipe() { act = 43; held = _m.Cloth; var k = t * 3.4f; R(0.38f + 0.07f * MathF.Cos(k), 0.05f + 0.14f * MathF.Sin(k), 0.10f, 0.35f); L(0.28f, -0.22f, 0.10f, 0.4f); g.Lean += 0.18f; g.Twist += 0.06f * MathF.Sin(k); g.Nod += 0.15f; }
        void Shelf() { act = 44; var k = Lift(t / 3.1f, 0.35f, 0.6f); R(Mx.Lerp(0.26f, 0.36f, k), 0.10f, Mx.Lerp(0.14f, 0.72f, k), 0.3f); L(Mx.Lerp(0.26f, 0.30f, k), -0.10f, Mx.Lerp(0.14f, 0.42f, k), 0.4f); held = _m.Bottle; g.Nod -= 0.20f * k - 0.12f; g.Bob += 0.012f * k; }
        void Knead() { act = 45; var k = Lift(t * 0.85f, 0.35f, 0.5f); R(0.24f + 0.14f * k, 0.09f, 0.10f + 0.03f * (1 - k), 0.45f); L(0.24f + 0.14f * k, -0.09f, 0.10f + 0.03f * (1 - k), 0.45f); g.Lean += 0.14f + 0.16f * k; g.Nod += 0.20f; g.Push -= 0.04f * k; footL = 0.16f; footR = -0.16f; }
        void Sew() { act = 46; off = _m.Cloth; L(0.26f, -0.04f, 0.22f, 0.7f); var k = Lift(t * 0.7f, 0.4f, 0.55f); R(0.27f + 0.06f * k, 0.0f + 0.30f * k, 0.24f + 0.16f * k, 0.6f); g.Nod += 0.36f; g.Lean += 0.08f; }
        void SawWood() { act = 47; held = _m.Saw; var k = MathF.Sin(t * 5.2f); R(0.25f + 0.15f * k, 0.13f, 0.10f, 0.1f); L(0.36f, -0.16f, 0.08f, 0.3f); g.Lean += 0.30f + 0.04f * k; g.Twist += 0.14f * k; g.Nod += 0.12f; footL = 0.24f; footR = -0.18f; g.Hip -= 0.03f; }
        void File() { act = 48; off = _m.Revolver; L(0.28f, -0.05f, 0.16f, 0.6f); var k = MathF.Sin(t * 6.5f); R(0.27f + 0.06f * k, 0.08f - 0.05f * k, 0.22f, 0.5f); g.Nod += 0.34f; g.Lean += 0.10f; }
        void Pour() { act = 49; off = _m.Glass; held = _m.Bottle; var k = Lift(t / 4.2f, 0.3f, 0.7f); L(0.30f, -0.04f, 0.16f, 0.6f); R(0.29f, Mx.Lerp(0.16f, 0.08f, k), Mx.Lerp(0.20f, 0.34f, k), 0.6f); g.Tip = 1.75f * k; g.Nod += 0.22f; }
        void Polish() { act = 50; off = _m.Glass; held = _m.Cloth; var k = t * 6; L(0.24f, -0.03f, 0.30f, 0.7f); R(0.24f + 0.02f * MathF.Cos(k), 0.03f + 0.02f * MathF.Sin(k), 0.37f, 0.8f); g.Nod += 0.20f; LookRound(0.5f); }
        void Snipping() { act = 56; held = _m.Shears; var k = t * 2.1f; var snip = MathF.Max(0, MathF.Sin(t * 15)); R(0.36f + 0.05f * MathF.Cos(k), 0.10f * MathF.Sin(k * 0.7f), 0.50f + 0.05f * MathF.Sin(k) + 0.012f * snip, 0.4f); off = -1; L(0.36f + 0.03f * MathF.Cos(k + 1), -0.12f + 0.05f * MathF.Sin(k * 0.7f), 0.52f, 0.5f); g.Nod += 0.24f; g.Lean += 0.05f; footL = 0.06f; footR = -0.06f; }
        void Scrape() { act = 51; var k = Lift(t * 0.9f, 0.4f, 0.5f); R(0.20f + 0.22f * (1 - k), 0.12f, 0.30f - 0.24f * (1 - k), 0.4f); L(0.20f + 0.22f * (1 - k), -0.12f, 0.30f - 0.24f * (1 - k), 0.4f); g.Lean += 0.12f + 0.16f * (1 - k); g.Nod += 0.2f; footL = 0.18f; footR = -0.16f; }
        void PullPress() { act = 52; var k = Lift(t / 2.7f, 0.35f, 0.5f); R(0.36f - 0.16f * k, -0.06f + 0.34f * k, 0.36f - 0.06f * k, 0.3f); L(0.30f, -0.20f, 0.14f, 0.4f); g.Twist -= 0.36f * k; g.Lean += 0.06f - 0.10f * k; g.Nod += 0.14f; footL = 0.16f; footR = -0.16f; }
        void Stir() { act = 53; var k = t * 3; held = _m.Pencil; R(0.32f + 0.04f * MathF.Cos(k), 0.04f + 0.04f * MathF.Sin(k), 0.24f, 0.5f); off = _m.Cup; L(0.31f, -0.04f, 0.14f, 0.6f); g.Nod += 0.32f; }
        void Heave() { act = 54; var k = Lift(t / 3.4f, 0.35f, 0.6f); R(0.30f, 0.16f, Mx.Lerp(-0.10f, 0.28f, k), 0.2f); L(0.30f, -0.16f, Mx.Lerp(-0.10f, 0.28f, k), 0.2f); g.Lean += 0.46f * (1 - k) + 0.02f; g.Hip -= 0.16f * (1 - k); footL = 0.12f; footR = -0.10f; wide = 0.08f; if (k > 0.25f) carry = true; }
        void Trader()
        {
            var n = Slot(8, 5); var h = H(n, 9); var front = w.PeopleNear(p.X, p.Y, 3.2f).Any(q => q != p && q.In == p.In && q.Level == p.Level && q.Pose == Pose.Talk); if (front) { act = 40; Counter(); R(0.34f, 0.16f, 0.12f, 0.3f); L(0.34f, -0.16f, 0.12f, 0.3f); g.Nod += 0.05f * MathF.Sin(t * 2.6f) - 0.12f; return; }
            switch (trade)
            {
                case Trade.Barber: if (w.PeopleNear(p.X, p.Y, 1.7f).Any(q => q != p && q.In == p.In && q.Pose == Pose.Sit)) Snipping(); else if (h < 0.35f) Stir(); else if (h < 0.6f) Polish(); else Sweep(); break; case Trade.Baker: if (h < 0.75f) Knead(); else Wipe(); break; case Trade.Tailor: if (h < 0.85f) Sew(); else Ledger(); break; case Trade.Carpenter or Trade.Sawyer or Trade.Undertaker: if (h < 0.85f) SawWood(); else Scrape(); break; case Trade.Gunsmith: if (h < 0.75f) File(); else Wipe(); break;
                case Trade.Printer: if (h < 0.7f) PullPress(); else Ledger(); break; case Trade.Tanner: if (h < 0.8f) Scrape(); else Heave(); break; case Trade.Distiller: if (h < 0.4f) Stir(); else if (h < 0.7f) Pour(); else Heave(); break; case Trade.Doctor: if (h < 0.4f) Stir(); else if (h < 0.7f) Ledger(); else Shelf(); break;
                case Trade.Bartender: if (h < 0.45f) Polish(); else if (h < 0.7f) Wipe(); else if (h < 0.85f) Pour(); else Shelf(); break; case Trade.Shopkeeper: if (h < 0.3f) Ledger(); else if (h < 0.5f) Wipe(); else if (h < 0.75f) Shelf(); else Sweep(); break;
                case Trade.Hotelier or Trade.Banker or Trade.Agent or Trade.Mayor or Trade.Lawman: if (h < 0.65f) Ledger(); else Idle(); break; case Trade.Teacher or Trade.Preacher: Reading(); break; case Trade.Miller or Trade.Laborer or Trade.Teamster or Trade.Mason or Trade.Engineer or Trade.Farmer or Trade.Rancher: if (h < 0.7f) Heave(); else Sweep(); break;
                case Trade.None: Heave(); break; default: if (h < 0.5f) Scrape(); else Heave(); break;
            }
        }
        void Reading() { act = 55; off = _m.Book; L(0.31f, -0.03f, 0.30f, 0.6f); var k = Lift(t / 5.5f, 0.2f, 0.6f); R(Mx.Lerp(0.31f, 0.40f, k), Mx.Lerp(0.07f, 0.24f, k), Mx.Lerp(0.31f, 0.62f, k), 0.45f); g.Nod += 0.22f - 0.30f * k; g.Twist += 0.10f * k; }
        void Speak()
        {
            var talking = p.Bubble != null && p.BubbleUntil > w.Time || w.Conv is { } c && (c.With == p.Id || p.IsPlayer) && c.Over == false; var n = Slot(2.4f, 7); var h = H(n, 11); var k = Lift(t / 2.4f, 0.3f, 0.65f); g.Nod += 0.05f * MathF.Sin(t * 3.1f); g.Twist += 0.07f * MathF.Sin(t * 0.8f); Weight(p.Id % 2 * 2 - 1); if (trade is Trade.Preacher or Trade.Teacher && p.In == p.Job) { Reading(); return; }
            if (!talking && h < 0.55f) { act = 30; if (p.Id % 3 == 0) Cross(); else if (p.Id % 3 == 1) Belt(); else Hips(); g.Nod += 0.09f * MathF.Max(0, MathF.Sin(t * 2.4f)); return; } act = 31 + (int)(h * 6);
            switch ((int)(h * 6)) { case 0: RightTo(0.4f + 0.6f * k, 0.36f, 0.20f + 0.05f * MathF.Sin(t * 4), 0.30f, 0.2f); break; case 1: RightTo(k, 0.32f, 0.22f, 0.30f, 0.25f); LeftTo(k, 0.32f, -0.22f, 0.30f, 0.25f); g.Tilt += 0.08f * k; break; case 2: RightTo(k, 0.50f, 0.18f, 0.48f, 0.1f); L(0.02f, -0.21f, 0.04f, 1.45f); break; case 3: Hips(); g.Tilt += 0.07f * MathF.Sin(t * 1.5f); break; case 4: LeftTo(0.4f + 0.6f * k, 0.34f, -0.18f, 0.34f + 0.05f * MathF.Sin(t * 5), 0.3f); R(0.13f, 0.12f, 0.06f, 1.0f); break; default: R(0.26f, 0.05f, 0.33f + 0.03f * MathF.Sin(t * 6), 0.7f); L(0.26f, -0.05f, 0.29f, 0.7f); break; }
        }

        switch (pose)
        {
            case Pose.Stand: if (crouched) { g.Hip = 0.62f; g.Lean = 0.42f; footL = 0.20f; footR = -0.20f; R(0.24f, 0.18f, 0.10f, 0.5f); L(0.24f, -0.18f, 0.10f, 0.5f); g.Nod = -0.2f; } else if (!Far || p.IsPlayer) Idle(); g.Lean += stoop; break;
            case Pose.Walk:
                Stride(1); Swing(1); g.Lean += stoop; g.Nod -= stoop * 0.5f; if (tired > 0.1f) { var k = Mx.Sat(tired * 1.3f); var runs = Mx.Smooth(2.4f, 4.2f, s.Speed); g.Lean += k * (0.14f + 0.03f * breath); g.Roll += 0.055f * k * MathF.Sin(ph); g.Bob += (0.008f * breath - 0.015f) * k; g.Nod += k * Mx.Lerp(0.10f, -0.24f, runs) - 0.04f * k * breath; if (runs > 0.5f) { g.ElbL -= 0.45f * k; g.ElbR -= 0.45f * k; g.OutL -= 0.14f * k; g.OutR += 0.14f * k; } else if (tired > 0.45f && !p.Drawn) { act = 35; L(0.09f, -0.135f, 0.12f, 1.25f); quick = 7; } } if (crouched) { g.Hip -= 0.17f; g.Lean += 0.42f; g.KneeL += 0.5f; g.KneeR += 0.5f; g.LegL += 0.38f; g.LegR += 0.38f; g.Nod -= 0.2f; } if (cold && s.Speed < 3) { R(0.20f, -0.12f, 0.30f, 1.0f); L(0.22f, 0.12f, 0.32f, 1.05f); g.Nod += 0.14f; act = 11; } if (w.Time < p.SmokeUntil && s.Speed < 3) worn = p.Id % 3 == 0 && !female ? _m.Pipe : _m.Cigar;
                if (drunk > 0) { g.Roll += 0.15f * drunk * MathF.Sin(t * 2.1f); g.Lean += 0.10f * drunk * MathF.Sin(t * 1.7f); g.SplayL -= 0.10f * drunk; g.SplayR += 0.10f * drunk; g.OutL -= 0.25f * drunk; g.OutR += 0.25f * drunk; } if (!adult && p.Id % 2 == 0 && s.Speed < 3) { g.Bob += 0.05f * Hop(ph) * go; g.KneeL *= 1.3f; g.KneeR *= 1.3f; } break; // children skip
            case Pose.Carry: if (moving) Stride(0.8f); R(0.30f, 0.17f, 0.20f, 0.2f); L(0.30f, -0.17f, 0.20f, 0.2f); g.Lean -= 0.07f; carry = true; break;
            case Pose.Sit:
            {
                Seat(0.50f); var n = Slot(11, 4); var h = H(n, 13); g.Nod += MathF.Sin(t * 0.5f) * 0.05f; LookRound(0.7f); var cell = p.JailUntil > w.Time;
                if (p.Inv[(int)G.Newspaper] > 0 && h < 0.6f && adult) { act = 60; off = _m.Paper; L(0.34f, -0.12f, 0.34f, 0.5f); R(0.34f, 0.12f, 0.34f, 0.5f); g.Nod += 0.16f; g.Turn *= 0.3f; } else if (cell && h < 0.5f || h < 0.18f) { act = 61; g.Lean += 0.48f; g.Nod += 0.15f; R(0.36f, 0.08f, 0.14f, 0.5f); L(0.36f, -0.08f, 0.14f, 0.5f); }
                else if (h < 0.40f && !female) { act = 62; g.LegR = 1.62f; g.KneeR = 0.85f; g.SplayR = -0.22f; g.Lean -= 0.10f; R(0.26f, 0.08f, 0.06f, 0.7f); L(0.24f, -0.14f, 0.04f, 0.6f); } else if (h < 0.55f) { act = 63; Cross(); g.Lean -= 0.12f; g.LegL = 1.30f; g.KneeL = 0.95f; g.LegR = 1.28f; g.KneeR = 1.0f; } else if (h < 0.66f && adult && !female) { act = 64; Smoke(6); } else { act = 65; R(0.34f, 0.12f, 0.0f, 0.5f); L(0.34f, -0.12f, 0.0f, 0.5f); } if (!adult) { g.KneeL += 0.3f * MathF.Sin(t * 4); g.KneeR -= 0.3f * MathF.Sin(t * 4); } break;
            }
            case Pose.Eat:
            {
                if (p.In >= 0 || seat > 0) { Seat(0.50f); g.Lean += 0.10f; } var k = Lift(t / 2.3f, 0.35f, 0.55f); var chew = MathF.Sin(t * 12) * (1 - k); act = 66; if (p.In >= 0) { held = _m.Pencil; L(0.30f, -0.16f, 0.22f, 0.5f); R(Mx.Lerp(0.36f, 0.19f, k), Mx.Lerp(0.06f, 0.03f, k), Mx.Lerp(0.24f, 0.66f, k), 0.65f); } else { held = _m.Loaf; R(Mx.Lerp(0.26f, 0.18f, k), Mx.Lerp(0.14f, 0.03f, k), Mx.Lerp(0.22f, 0.62f, k), 0.65f); } g.Nod += 0.16f + 0.03f * chew; break;
            }
            case Pose.Sleep: g.Lay = 1; plant = false; g.OutL = -0.22f; g.Bob += 0.012f * breath; g.OutR = 0.3f; g.ArmL = g.ArmR = 0; if (p.Id % 2 == 0) { R(0.16f, -0.02f, 0.22f, 0.9f); } else { g.KneeL = 0.5f; g.LegL = 0.25f; } g.Turn = p.Id % 3 * 0.3f - 0.3f; quick = 5; break;
            case Pose.Dead:
            {
                plant = false; var way = p.Id % 4; var face = way == 1; g.SplayL = -0.14f - H(1) * 0.15f; g.SplayR = 0.16f + H(2) * 0.2f; g.KneeR = 0.3f + H(3) * 0.7f; g.LegR = 0.15f + H(4) * 0.3f; g.KneeL = H(5) * 0.4f; g.OutR = 0.5f + H(6) * 1.1f; g.OutL = -0.3f - H(7) * 1.1f; g.ElbR = H(8) * 1.2f; g.ElbL = H(9) * 1.2f; g.ArmR = face ? -0.2f : 0; g.Turn = H(10) * 1.4f - 0.7f; g.Twist = way == 2 ? 0.5f : 0; quick = 6; g.Lay = face ? -1 : 1; break;
            }
            case Pose.Work: if (trade == Trade.Miner) goto case Pose.Dig; if (trade is Trade.Smith or Trade.Founder) goto case Pose.Hammer; Trader(); break;
            case Pose.Hammer:
            {
                if (trade is Trade.Carpenter or Trade.Undertaker && p.In >= 0 && H(Slot(9, 6), 15) < 0.5f) { SawWood(); break; } var rate = trade == Trade.Smith ? 1.15f : 1.35f; var k = Pump(t * rate, 0.66f); act = 70; held = _m.Hammer; R(0.36f - 0.16f * k, 0.13f, 0.12f + 0.62f * k, 0.2f); L(0.35f, -0.13f, 0.12f, 0.4f); g.Lean += 0.22f - 0.14f * k; g.Twist -= 0.12f * k; g.Nod += 0.22f - 0.05f * k; footL = 0.18f; footR = -0.16f; g.Hip -= 0.03f - 0.02f * k; break;
            }
            case Pose.Chop: { var k = Pump(t * 0.95f, 0.64f); act = 71; R(0.40f - 0.40f * k, 0.02f + 0.16f * k, 0.12f + 0.62f * k, 0.5f); L(0.34f - 0.14f * k, 0.0f + 0.02f * k, 0.06f + 0.50f * k, 0.5f); Tool(p.Weapon == G.Broadaxe ? _m.BigAxe : _m.Axe, 0.18f); g.Lean += 0.34f - 0.40f * k; g.Twist += 0.30f - 0.65f * k; g.Nod += 0.1f + 0.12f * k; footL = 0.22f; footR = -0.22f; wide = 0.08f; g.Hip -= 0.07f - 0.05f * k; break; }
            case Pose.Dig:
            {
                var miner = trade == Trade.Miner; if (miner) { var k = Pump(t * 0.85f, 0.62f); act = 72; R(0.42f - 0.34f * k, 0.04f + 0.10f * k, 0.16f + 0.60f * k, 0.5f); L(0.32f - 0.10f * k, -0.04f, 0.06f + 0.46f * k, 0.5f); Tool(_m.Pick, 0.22f); g.Lean += 0.34f - 0.42f * k; g.Twist += 0.16f - 0.34f * k; g.Nod += 0.1f; footL = 0.22f; footR = -0.22f; wide = 0.07f; g.Hip -= 0.08f - 0.05f * k; }
                else { // push it in, lift, throw it aside
                    act = 73; var f = t * 0.55f % 1; var dig = Ease(f / 0.28f) * (1 - Ease((f - 0.30f) / 0.22f)); var toss = Ease((f - 0.45f) / 0.2f) * (1 - Ease((f - 0.74f) / 0.26f)); Tool(_m.Shovel, -0.16f); R(0.40f - 0.06f * toss, 0.04f + 0.10f * toss, 0.02f - 0.14f * dig + 0.22f * toss, 0.3f); L(0.16f + 0.10f * dig, -0.04f - 0.04f * toss, 0.40f - 0.18f * dig + 0.02f * toss, 0.6f); g.Lean += 0.26f + 0.24f * dig - 0.16f * toss; g.Twist += -0.60f * toss; g.Nod += 0.14f; footL = 0.24f; footR = -0.18f; wide = 0.05f; g.Hip -= 0.06f + 0.10f * dig; }
                break;
            }
            case Pose.Reap: { var k = MathF.Sin(t * 2.0f); act = 74; R(0.32f, 0.10f - 0.26f * k, 0.02f, 0.3f); L(0.20f, -0.16f - 0.16f * k, 0.22f, 0.5f); Tool(_m.Scythe, 0.14f); g.Twist += 0.55f * k; g.Lean += 0.26f; g.Nod += 0.12f; g.Turn -= 0.2f * k; footL = 0.12f - 0.10f * k; footR = -0.06f + 0.10f * k; wide = 0.09f; g.Hip -= 0.06f; break; }
            case Pose.Fish: { act = 76; var k = 0.5f + 0.5f * MathF.Sin(t * 0.7f + p.Id); R(0.27f, 0.12f, 0.10f + 0.015f * k, 0.5f); L(0.13f, -0.10f, 0.02f, 0.8f); footL = 0.13f; footR = -0.10f; wide = 0.04f; g.Lean += 0.03f + stoop; g.Nod += 0.12f; if (p.Id % 3 == 0) Weight(MathF.Sin(t * 0.13f) > 0 ? 1 : -1); break; }
            case Pose.Pan: { act = 77; var q = t * 4.2f; g.Hip = 0.50f; g.Push = -0.04f; footL = 0.26f; footR = -0.30f; g.Lean = 0.50f; g.Nod += 0.12f; R(0.42f + 0.025f * MathF.Cos(q), 0.17f + 0.025f * MathF.Sin(q), -0.06f, 0.4f); L(0.42f + 0.025f * MathF.Cos(q), -0.17f + 0.025f * MathF.Sin(q), -0.06f, 0.4f); break; }
            case Pose.Sow: { var k = Lift(t * 0.75f, 0.42f, 0.5f); act = 75; R(Mx.Lerp(0.08f, 0.42f, k), Mx.Lerp(-0.12f, 0.42f, k), Mx.Lerp(0.10f, 0.26f, k), 0.5f); L(0.08f, -0.24f, 0.10f, 1.0f); g.Twist += 0.10f - 0.34f * k; g.Lean += 0.08f; g.Nod += 0.14f; footL = 0.12f; footR = -0.10f; break; }
            case Pose.Aim:
            {
                quick = 24; if (moving) Stride(0.75f); else { footL = 0.17f; footR = -0.15f; wide = 0.05f; g.Hip -= 0.02f; } held = gun >= 0 ? gun : _m.Revolver; var jolt = MathF.Max(0, 1 - p.PoseT * 5) * Mx.Sat(p.PoseT * 30 + 0.2f); var kick = p.Reloading || both && w.LastHand == 1 ? 0 : jolt; g.Twist = longGun ? 0.10f : 0.06f; g.Lean = 0.05f - 0.07f * kick; var still = 0.004f * MathF.Sin(t * 2.3f) + 0.022f * tired * breath; g.Bob += 0.007f * tired * breath;
                if (longGun) { g.ArmR = 1.18f + 0.14f * kick; g.ElbR = 0.50f; g.OutR = 0; g.ArmL = 1.32f + 0.12f * kick; g.ElbL = 0.22f; g.OutL = 0.36f; g.Tilt = 0.14f; g.Nod = 0.06f; } else { g.ArmR = 1.52f + 0.42f * kick + still; g.ElbR = 0.05f + 0.25f * kick; g.OutR = -0.08f; if (both) { off = left; var kl = w.OffLoading || w.LastHand != 1 ? 0 : jolt; g.ArmL = 1.50f + 0.42f * kl - still; g.ElbL = 0.07f + 0.25f * kl; g.OutL = 0.08f; g.Twist = 0; act = 96; } else L(0.02f, -0.21f, 0.03f, 1.45f); } if (seat > 0) goto case Pose.Ride; break;
            }
            case Pose.HandsUp: quick = 14; R(0.06f, 0.36f, 0.94f + 0.006f * MathF.Sin(t * 11), 0.1f); L(0.06f, -0.36f, 0.94f - 0.006f * MathF.Sin(t * 12), 0.1f); g.Lean -= 0.05f; g.Nod -= 0.04f; break;
            case Pose.Bound: if (moving) { Stride(0.85f); g.Twist *= 0.5f; } R(0.23f, 0.045f, 0.02f, 0.7f); L(0.23f, -0.045f, 0.02f, 0.7f); g.Nod += 0.26f; g.Lean += 0.08f; break;
            case Pose.Talk: Speak(); g.Lean += stoop; break;
            case Pose.Write: Ledger(); Weight(1); break;
            case Pose.Baton:
            {
                var h = H(Slot(7, 8), 17); Weight(p.Id % 2 * 2 - 1); LookRound(); if (h < 0.4f) { act = 80; held = _m.Baton; R(0.20f, 0.27f, 0.10f + 0.02f * MathF.Sin(t * 9), 0.3f); L(-0.12f, -0.10f, 0.04f, 0.9f); } else if (h < 0.7f) { act = 81; held = _m.Baton; var k = Lift(t * 0.9f, 0.4f, 0.5f); L(0.27f, -0.05f, 0.16f, 0.7f); R(0.12f + 0.03f * k, 0.12f, 0.20f + 0.10f * k, 0.6f); } else { act = 82; R(-0.16f, 0.04f, 0.02f, 0.5f); L(-0.17f, -0.05f, 0.0f, 0.5f); g.Lean -= 0.05f; g.Bob += 0.014f * MathF.Max(0, MathF.Sin(t * 1.5f)); } break;
            }
            case Pose.Knock: { var k = p.PoseT < 1.5f ? MathF.Max(0, MathF.Sin(p.PoseT * 14)) : 0; act = p.PoseT < 1.5f ? 83 : 84; if (p.PoseT < 1.5f) R(0.40f - 0.07f * k, 0.12f, 0.46f, 0.35f); else R(0.40f, 0.14f + 0.02f * MathF.Sin(t * 24), 0.16f, 0.3f); g.Lean += 0.08f; g.Turn += 0.4f * MathF.Sin(t * 1.1f); footL = 0.12f; break; }
            case Pose.Lean: Weight(1); g.Push -= 0.05f; g.Lean -= 0.12f; footL = 0.20f; footR = 0.10f; LookRound(); { var h = H(Slot(10, 9), 19); if (h < 0.45f) { act = 85; Cross(); } else if (h < 0.75f) { act = 86; Belt(); } else { act = 87; Smoke(5.4f); } } break;
            case Pose.Drink: { var k = Lift(t / 5.5f, 0.16f, 0.34f); act = 88; held = p.In >= 0 ? _m.Glass : _m.Bottle; R(Mx.Lerp(0.30f, 0.20f, k), Mx.Lerp(0.14f, 0.03f, k), Mx.Lerp(0.16f, 0.60f, k), 0.65f); g.Tip = -1.15f * Ease(k * 1.6f - 0.6f); g.Nod -= 0.30f * k; L(0.28f, -0.20f, 0.10f, 0.5f); g.Lean += 0.08f * (1 - k); Weight(p.Id % 2 * 2 - 1); if (k < 0.1f) LookRound(0.8f); break; }
            case Pose.Pray: Seat(0.48f); R(0.25f, 0.015f, 0.42f, 0.85f); L(0.25f, -0.015f, 0.42f, 0.85f); g.Nod += 0.42f; g.Lean += 0.16f; break;
            case Pose.Ride:
            {
                plant = false; g.Hip = 0; g.LegL = g.LegR = 0.95f; g.SplayL = -0.52f; g.SplayR = 0.52f; g.KneeL = g.KneeR = 1.05f; var gallop = Mx.Smooth(4.5f, 8.5f, s.Speed); var trot = Mx.Smooth(1.2f, 2.8f, s.Speed) * (1 - gallop); var on = Mx.Sat(s.Speed);
                if (pose != Pose.Aim) { if (s.Speed < 0.3f && !p.Drawn) { R(0.24f, 0.12f, 0.06f, 0.6f); L(0.30f, -0.04f, 0.16f, 0.6f); LookRound(0.8f); } else { R(0.32f - 0.04f * gallop * MathF.Sin(ph), 0.07f, 0.20f + 0.05f * gallop, 0.5f); L(0.32f - 0.04f * gallop * MathF.Sin(ph), -0.07f, 0.20f + 0.05f * gallop, 0.5f); } } // reins
                g.Lean += 0.04f * on + gallop * 0.38f + 0.09f * MathF.Sin(ph - 0.5f) * gallop + 0.02f * MathF.Sin(ph * 2) * on * (1 - gallop); g.Nod -= gallop * 0.20f; g.Bob += Hop(ph) * 0.055f * trot + Hop(ph * 0.5f + 0.4f) * 0.07f * gallop; g.LegL -= 0.10f * trot * Hop(ph); g.LegR -= 0.10f * trot * Hop(ph); g.KneeL += gallop * 0.25f; g.KneeR += gallop * 0.25f; g.Roll += 0.02f * MathF.Sin(ph) * on; break;
            }
            case Pose.Drive: { Seat(0); g.KneeL = g.KneeR = 1.1f; var car = p.Driving >= 0 && w.Vehicles[p.Driving].Kind == VehicleKind.Automobile; var turn = p.IsPlayer ? w.Wheel : 0; if (car) { var a = turn * 1.1f; R(0.40f, 0.16f * MathF.Cos(a), 0.26f - 0.16f * MathF.Sin(a), 0.2f); L(0.40f, -0.16f * MathF.Cos(a), 0.26f + 0.16f * MathF.Sin(a), 0.2f); g.Roll -= turn * 0.08f * Mx.Sat(s.Speed * 0.2f); g.Bob = 0.006f * MathF.Sin(T * 40); } else { var k = 0.02f * MathF.Sin(ph * 2.9f); R(0.36f + k, 0.08f, 0.18f, 0.5f); L(0.36f - k, -0.08f, 0.18f, 0.5f); g.Bob = 0.015f * MathF.Sin(t * 9) * Mx.Sat(s.Speed); g.Lean += 0.10f; } LookRound(0.4f); break; }
            case Pose.Wave: R(0.10f, 0.36f + 0.14f * MathF.Sin(t * 8), 0.98f, 0.1f); g.Roll += 0.05f; Weight(-1); break;
            case Pose.Play: Seat(0.50f); g.Lean += 0.10f; { float a = MathF.Sin(t * 1.7f), b = MathF.Sin(t * 2.1f); L(0.38f, -0.20f + 0.12f * a, 0.26f + 0.022f * MathF.Sin(t * 13), 0.4f); R(0.38f, 0.20f + 0.12f * b, 0.26f + 0.022f * MathF.Sin(t * 16 + 1), 0.4f); g.Roll += 0.05f * a; g.Nod += 0.12f + 0.07f * MathF.Sin(t * 6.4f); g.KneeR += 0.10f * MathF.Max(0, MathF.Sin(t * 6.4f)); } break;
            case Pose.Crouch: { act = 90; g.Hip = 0.50f; g.Push = -0.02f; footL = 0.26f; footR = -0.34f; g.Lean = 0.42f; var k = t * 3.2f; R(0.40f + 0.05f * MathF.Sin(k), 0.10f + 0.06f * MathF.Cos(k), -0.02f + 0.04f * MathF.Sin(k * 1.7f), 0.4f); L(0.36f - 0.05f * MathF.Sin(k), -0.10f, -0.02f - 0.03f * MathF.Sin(k * 1.3f), 0.4f); g.Nod += 0.14f; break; }
            case Pose.Punch:
            {
                quick = 22; var f = s.Blend; var k = Mx.Smooth(0, 0.09f, f) * (1 - Mx.Smooth(0.15f, 0.42f, f)); var wind = Mx.Smooth(0, 0.04f, f) * (1 - Mx.Smooth(0.04f, 0.09f, f)); if (moving) Stride(0.8f); else { footL = 0.18f + 0.06f * k; footR = -0.18f; wide = 0.05f; } g.Hip -= 0.03f; var blade = gun >= 0 && !arm && (p.Drawn || !p.IsPlayer) ? gun : -1; R(0.22f, 0.12f, 0.46f, 0.6f); L(0.26f, -0.11f, 0.48f, 0.6f);
                if (blade >= 0 && blade == _m.Dart) { var q = Mx.Smooth(0, 0.11f, f); var back = 1 - Mx.Smooth(0.22f, 0.45f, f); held = f is < 0.05f or > 0.34f ? blade : -1; RightTo(back, Mx.Lerp(-0.10f, 0.60f, q), 0.16f, Mx.Lerp(0.95f, 0.36f, q), 0.35f); g.Twist += (0.42f - 1.0f * q) * back; g.Lean += (0.26f * q - 0.05f) * back; footL = 0.24f; footR = -0.26f; }
                else if (Haft(blade)) { held = blade; R(Mx.Lerp(0.02f, 0.46f, k), 0.10f, Mx.Lerp(0.88f, 0.20f, k), 0.3f); g.Lean += 0.30f * k - 0.05f; g.Twist += 0.3f - 0.6f * k; } else if (blade >= 0) { held = blade; RightTo(k, 0.56f, 0.04f, 0.34f, 0.2f); g.Twist -= 0.45f * k; g.Lean += 0.18f * k; }
                else if (s.Beat % 3 == 1) { LeftTo(k, 0.58f, -0.02f, 0.58f, 0.2f); g.Twist += 0.40f * k; g.Lean += 0.12f * k; } else if (s.Beat % 3 == 2) { RightTo(k, 0.36f, -0.16f, 0.62f, 1.1f); g.Twist -= 0.60f * k - 0.25f * wind; g.Roll += 0.12f * k; } else { RightTo(k, 0.58f, 0.0f, 0.56f, 0.2f); g.Twist -= 0.50f * k - 0.2f * wind; g.Lean += 0.18f * k; } g.Turn = -g.Twist * 0.5f; break;
            }
            case Pose.Dance:
            {
                plant = false; var b = t * 6.2f; float a = MathF.Max(0, MathF.Sin(b)), c = MathF.Max(0, -MathF.Sin(b)); act = 91; var kick = H(Slot(3.04f, 3), 21) < 0.5f; g.LegL = (kick ? 1.0f : 0.55f) * a; g.KneeL = (kick ? 0.25f : 0.9f) * a; g.LegR = (kick ? 1.0f : 0.55f) * c; g.KneeR = (kick ? 0.25f : 0.9f) * c; g.Bob += 0.07f * MathF.Abs(MathF.Sin(b)); g.Sway += 0.05f * MathF.Cos(b); g.Roll += 0.07f * MathF.Cos(b); if (female) { R(0.10f, 0.40f, -0.02f + 0.10f * c, 0.4f); L(0.10f, -0.40f, -0.02f + 0.10f * a, 0.4f); } else if (kick) Hips(); else { R(0.06f, 0.42f, 0.70f + 0.08f * a, 0.1f); L(0.06f, -0.42f, 0.70f + 0.08f * c, 0.1f); } g.Twist += 0.35f * MathF.Sin(b * 0.5f); g.Nod += 0.06f * MathF.Sin(b * 2); break;
            }
        }
        if (p.IsPlayer && w.Busy is { } busy && pose == Pose.Crouch && busy == Act.Loot) act = 92;

        // ---- a tool taken out is carried ready; a gun being loaded is tipped up while the other hand feeds it
        var ready = p.Drawn && gun >= 0 && held < 0 && shaft < 0 && pose is Pose.Stand or Pose.Walk or Pose.Ride or Pose.Drive or Pose.Crouch or Pose.Talk; if (ready)
        {
            held = gun; off = -1; carry = false; worn = -1; var run = Mx.Smooth(2.4f, 4.6f, s.Speed) * go; var sw = go * MathF.Sin(ph); if (longGun) { R(0.18f + 0.03f * sw, 0.15f, 0.14f + 0.10f * run, 0.3f); L(0.44f, -0.02f + 0.02f * sw, 0.26f + 0.14f * run, 0.3f); g.Twist += 0.12f; g.GunUp = 0.15f + 0.4f * run; } else if (Haft(gun)) { R(0.26f + 0.04f * sw, 0.20f, 0.20f, 0.2f); } else if (gun == _m.Can && p.IsPlayer && w.Spilling) { var far = w.Ctl.Aim ? 1f : 0f; var slosh = 0.025f * MathF.Sin(t * 6.5f); R(0.34f + 0.12f * far, 0.08f, 0.16f + 0.16f * far + slosh, 0.4f); L(0.36f + 0.12f * far, -0.07f, 0.04f + 0.14f * far + slosh, 0.6f); g.Tip = 0.80f + 0.20f * far; g.Lean += 0.16f; g.Nod += 0.26f; } else if (gun == _m.Can) { R(0.05f + 0.07f * sw, 0.25f, -0.02f, 0.1f); g.Roll += 0.03f; } else if (gun == _m.Matchstick) { R(0.26f, 0.05f, 0.36f, 0.6f); L(0.24f, -0.05f, 0.34f, 0.7f); } else { R(0.28f + 0.06f * sw, 0.18f, 0.16f + 0.14f * run, 0.25f); if (both) { off = left; L(0.28f - 0.06f * sw, -0.18f, 0.16f + 0.14f * run, 0.25f); } if (go < 0.2f) g.GunUp = 0.05f; } act = both ? 96 : gun == _m.Can && p.IsPlayer && w.Spilling ? 98 : 95;
        }
        var hoist = !ready && adult && p.Riding < 0 && p.Driving < 0 && pose is Pose.Stand or Pose.Walk or Pose.Carry && !p.Drawn && p.Inv[(int)G.Log] + p.Inv[(int)G.Lumber] > 0; if (hoist) { held = -1; off = -1; worn = -1; carry = false; R(0.20f, 0.30f, 0.60f, 0.9f); g.Lean -= 0.02f; g.Roll += 0.05f; act = 97; } // a trunk goes home on the shoulder
        if (p.Reloading && arm)
        {
            held = gun; off = -1; act = 96; var k = p.ReloadFor > 0 ? 1 - p.Cooldown / p.ReloadFor : 1; var feed = 0.5f + 0.5f * MathF.Sin(k * p.ReloadFor * 11); R(0.27f, 0.10f, 0.26f, 0.5f); L(Mx.Lerp(0.10f, 0.27f, feed), Mx.Lerp(-0.20f, 0.02f, feed), Mx.Lerp(0.04f, 0.34f, feed), 0.6f); g.GunUp = longGun ? 0.35f : 0.75f; g.Nod = 0.34f; g.Twist *= 0.3f; if (k > 0.92f) { g.GunUp += 0.5f * MathF.Sin((k - 0.92f) / 0.08f * MathF.PI); }
        }

        // ---- the lantern, after dark
        var lamp = NightK > 0.35f && p.In < 0 && adult && pose is not Pose.Sleep and not Pose.Dead && seat == 0 && off < 0 && shaft < 0 && !carry && pose is Pose.Stand or Pose.Walk or Pose.Baton or Pose.Talk or Pose.Lean or Pose.Aim && !(longGun && (p.Drawn || pose == Pose.Aim)) && !p.Reloading && (p.IsPlayer ? w.Me.Lamp : blue || p.Id % 5 < 2); if (lamp) { off = _m.Lantern; if (act is not 12) L(0.20f, -0.27f, 0.06f + 0.02f * go * MathF.Sin(ph), 0.25f); }
        // ---- a bucket of water, in a hurry
        var brigade = !p.IsPlayer && p.Plan.Count > 0 && p.Plan[0].K == Sim.Step.Douse; if (adult && seat == 0 && pose is not Pose.Sleep and not Pose.Dead and not Pose.HandsUp && (brigade || p.IsPlayer && (w.Me.Bucket || w.Busy == Act.Bucket)))
        {
            var full = brigade ? p.Plan[0].C >= 2 : w.Me.Bucket; off = full ? _m.Pail : _m.Bucket; carry = false; if (pose == Pose.Punch) { var k = Lift(p.PoseT * 1.4f, 0.3f, 0.6f); L(Mx.Lerp(0.02f, 0.50f, k), -0.10f, Mx.Lerp(-0.02f, 0.46f, k), 0.6f); g.Twist += 0.5f - 0.9f * k; g.Lean += 0.16f * k; } else if (pose != Pose.Crouch) { L(0.05f - 0.05f * go * MathF.Sin(ph), -0.27f, -0.03f, 0.1f); if (full) g.Roll -= 0.06f; }
        }
        // ---- the head follows what matters
        {
            float aim = 0; Vector2? eye = p.IsPlayer ? w.Conv is { } cv && w.P(cv.With) is { } o ? o.Pos : pose is Pose.Stand or Pose.Walk or Pose.Aim or Pose.Ride && w.Ctl.AimAt != default ? w.Ctl.AimAt : (Vector2?)null : Watched is { } me && me.In == p.In && me.Level == p.Level && p.Alive && pose is Pose.Stand or Pose.Sit or Pose.Lean or Pose.Baton or Pose.Talk or Pose.Walk or Pose.HandsUp && Vector2.DistanceSquared(me.Pos, p.Pos) < 49 && (w.Conv?.With == p.Id || w.IsLaw(p) || me.Drawn || w.Me.Masked || H(Slot(4, 12), 23) < 0.45f) ? me.Pos : null;
            if (eye is { } e) { var a = Mx.AngleDiff(s.Dir, MathF.Atan2(e.Y - s.Y, e.X - s.X)); if (MathF.Abs(a) < 2.2f && (e.X - s.X) * (e.X - s.X) + (e.Y - s.Y) * (e.Y - s.Y) > 0.3f) aim = Math.Clamp(a, -1.05f, 1.05f) * (p.IsPlayer && w.Conv == null ? 0.65f : 1); } s.Look += (aim - s.Look) * (1 - MathF.Exp(-Dt * 7)); if (MathF.Abs(s.Look) > 0.02f) { var k = Mx.Sat(MathF.Abs(s.Look) * 2.5f); g.Turn = g.Turn * (1 - k) + s.Look * 0.8f + g.Twist * 0.5f * k; g.Twist -= s.Look * 0.20f; }
        }

        // ---- small things done on top of everything else
        float mask01 = mask ? 1 : 0; if (p.Gesture != Gest.None && p.GestureFor > 0 && p.Alive)
        {
            var u = (float)(Moment - p.GestureAt); var f = u / p.GestureFor; if (f is >= 0 and < 1)
            {
                var k = Ease(u / 0.22f) * Ease((p.GestureFor - u) / 0.26f); if (k > 0.35f && p.Gesture is not Gest.Flinch and not Gest.Shout and not Gest.Lamp) { held = -1; shaft = -1; if (p.Gesture is Gest.MaskOn or Gest.MaskOff or Gest.Bandage or Gest.Dress) { off = -1; lamp = false; } }
                switch (p.Gesture)
                {
                    case Gest.MaskOn or Gest.MaskOff: { var up = Ease((f - 0.25f) / 0.5f); if (p.Gesture == Gest.MaskOff) up = 1 - up; mask01 = up; var z = Mx.Lerp(0.55f, 0.70f, up); RightTo(k, 0.12f, 0.10f, z, 0.9f); LeftTo(k, 0.12f, -0.10f, z, 0.9f); g.Nod += 0.20f * k * MathF.Sin(f * MathF.PI); break; }
                    case Gest.Eat: { var q = Lift(f * 3, 0.4f, 0.6f); RightTo(k, Mx.Lerp(0.27f, 0.18f, q), Mx.Lerp(0.12f, 0.03f, q), Mx.Lerp(0.28f, 0.62f, q), 0.65f); if (k > 0.35f) held = _m.Loaf; g.Nod += k * (0.08f + 0.03f * MathF.Sin(u * 16) * (1 - q)); break; }
                    case Gest.Drink: { var q = Lift(f, 0.28f, 0.72f); RightTo(k, 0.20f, 0.03f, Mx.Lerp(0.40f, 0.61f, q), 0.65f); if (k > 0.35f) held = w.Using == Item.Coffee ? _m.Cup : _m.Bottle; g.Tip = -1.25f * Ease(q * 1.6f - 0.6f); g.Nod -= 0.34f * q * k; break; }
                    case Gest.Smoke: { var strike = f < 0.45f; worn = p.Id % 3 == 0 && !female ? _m.Pipe : _m.Cigar; if (strike) { RightTo(k, 0.21f, 0.04f, 0.64f, 0.8f); LeftTo(k, 0.21f, -0.04f, 0.64f, 0.8f); g.Nod += 0.22f * k; if (f is > 0.12f and < 0.42f) _r.Light(new(s.X + MathF.Cos(s.Dir) * 0.2f, s.Y + MathF.Sin(s.Dir) * 0.2f, s.Z + seat + 1.5f), 2.2f, new Vector3(1, 0.6f, 0.25f) * 1.5f); } else { var q = Lift((f - 0.45f) / 0.55f, 0.3f, 0.5f); RightTo(k, 0.22f, 0.10f, Mx.Lerp(0.64f, 0.40f, 1 - q), 0.8f); g.Nod -= 0.12f * k; if (f is > 0.6f and < 0.95f) s.Puff = 1.2f; } break; }
                    case Gest.Bandage: { var q = u * 8; LeftTo(k, 0.30f, -0.04f, 0.24f, 0.7f); RightTo(k, 0.26f + 0.05f * MathF.Cos(q), 0.02f + 0.02f * MathF.Sin(q), 0.25f + 0.06f * MathF.Sin(q), 0.8f); if (k > 0.4f) held = _m.Cloth; g.Nod += 0.34f * k; break; }
                    case Gest.Dress: { var q = f * 5 % 1; var z = Mx.Lerp(0.50f, 0.08f, Mx.Sat(f * 1.3f - 0.2f)); if (f < 0.25f) { var a = Ease(f / 0.25f); RightTo(k, -0.05f, 0.40f, 0.30f + 0.2f * a, 0.2f); LeftTo(k, 0.10f, -0.05f, 0.48f, 0.9f); g.Twist -= 0.3f * k; } else { RightTo(k, 0.19f + 0.02f * MathF.Sin(q * MathF.Tau), 0.03f, z, 0.9f); LeftTo(k, 0.19f - 0.02f * MathF.Sin(q * MathF.Tau), -0.03f, z, 0.9f); } g.Nod += 0.26f * k; break; }
                    case Gest.Lamp: LeftTo(k, 0.28f, -0.12f, 0.22f, 0.5f); if (held < 0) RightTo(k, 0.28f, -0.04f, 0.28f, 0.6f); g.Nod += 0.22f * k; break;
                    case Gest.TipHat: RightTo(k, 0.16f, 0.10f, 0.80f, 0.6f); g.Nod += 0.20f * k * MathF.Sin(f * MathF.PI); g.Lean += 0.05f * k; break;
                    case Gest.Whistle: RightTo(k, 0.17f, 0.03f, 0.65f, 1.0f); g.Lean -= 0.06f * k; g.Nod -= 0.06f * k; break;
                    case Gest.Salute: RightTo(k, 0.10f, 0.13f, 0.80f, 1.1f); break; case Gest.Point: RightTo(k, 0.56f, 0.16f, 0.50f + 0.02f * MathF.Sin(u * 12), 0.1f); g.Lean += 0.06f * k; break;
                    case Gest.Wave: RightTo(k, 0.10f, 0.36f + 0.12f * MathF.Sin(u * 9), 0.96f, 0.1f); break;
                    case Gest.Lift: RightTo(k, 0.20f, 0.13f, 0.44f, 0.6f); LeftTo(k, 0.16f, -0.08f, 0.26f, 0.8f); g.Lean -= 0.12f * k; g.Nod -= 0.10f * k; break;
                    case Gest.Flinch: { var q = MathF.Pow(1 - f, 1.5f) * Ease(u / 0.05f); var side = H((int)(p.GestureAt * 10), 25) < 0.5f ? -1 : 1; g.Lean -= 0.30f * q; g.Twist += 0.45f * side * q; g.Nod += 0.25f * q; g.Push -= 0.06f * q; if (held < 0) { RightTo(q * 0.8f, 0.16f, 0.06f, 0.36f, 0.8f); LeftTo(q * 0.8f, 0.16f, -0.06f, 0.34f, 0.8f); } break; }
                    case Gest.Shout: RightTo(k, 0.17f, 0.08f, 0.66f, 0.8f); LeftTo(k, 0.17f, -0.08f, 0.66f, 0.8f); g.Lean += 0.10f * k; g.Nod -= 0.10f * k; break;
                }
            }
            else if (p.Gesture is Gest.MaskOn or Gest.MaskOff && Moment - p.GestureAt < p.GestureFor + 0.4) mask01 = p.Gesture == Gest.MaskOn ? 1 : 0;
        }
        s.Mask = s.Fresh || p.Gesture is Gest.MaskOn or Gest.MaskOff && Moment - p.GestureAt < p.GestureFor ? mask01 : Mx.MoveToward(s.Mask, mask01, Dt * 5);

        // ---- what was in the hand goes back where it lives, and the other thing comes out
        if (s.Fresh) { s.Held = s.HeldWas = held; s.HeldT = 9; } else if (s.Held != held) { s.HeldWas = s.Held; s.Held = held; s.HeldT = 0; } s.HeldT += Dt; var grab = gun >= 0 && (held == gun || s.HeldWas == gun) && s.HeldT < 0.36f; if (grab && pose is not Pose.Dead and not Pose.Punch) { var k = MathF.Sin(s.HeldT / 0.36f * MathF.PI) * 0.9f; if (longGun || Haft(gun)) { RightTo(k, -0.05f, 0.13f, 0.66f, 0.7f); g.Twist += 0.18f * k; } else RightTo(k, 0.02f, 0.25f, 0.02f, 0.5f); } if (s.HeldT < 0.17f && pose != Pose.Punch) held = s.HeldWas;

        if (plant) { var fl = Step(footL - g.Push, -(g.Hip + g.Bob)); var fr = Step(footR - g.Push, -(g.Hip + g.Bob)); (g.LegL, g.KneeL) = fl; (g.LegR, g.KneeR) = fr; g.SplayL = -g.Sway / 0.85f - wide; g.SplayR = -g.Sway / 0.85f + wide; }

        // ---- any change is carried over: the difference is kept, and melts away
        var key = HashCode.Combine(pose, act, held, shaft, off, (p.Reloading ? 1 : 0) + (p.Drawn ? 2 : 0) + (crouched ? 4 : 0) + (plant ? 8 : 0), p.Riding >= 0 ? 1 : p.Driving >= 0 ? 2 : 0, carry); if (s.Fresh) { s.Fresh = false; s.Left = default; s.Since = 99; s.Key = key; } else if (s.Key != key) { s.Left = Rig.Less(s.Now, g); s.Since = 0; s.Key = key; s.Quick = quick; }
        s.Since += Dt; { var q = s.Quick * s.Since; if (pose == Pose.Dead) { var f = Mx.Sat(s.Since / 0.62f); var fall = f * f * (1.15f - 0.15f * f); if (s.Since > 0.62f) fall = 1 - 0.05f * MathF.Sin(MathF.Min(1, (s.Since - 0.62f) / 0.22f) * MathF.PI); g.Lay *= fall; s.Left.Lay = 0; var buckle = MathF.Sin(Mx.Sat(s.Since / 0.5f) * MathF.PI); g.KneeL += 0.7f * buckle; g.KneeR += 0.6f * buckle; g.LegL += 0.35f * buckle; g.LegR += 0.3f * buckle; g.Bob -= 0.10f * buckle; } if (q < 12) g = Rig.Plus(g, s.Left, (1 + q) * MathF.Exp(-q)); } s.Now = g;

        // ---- and now the parts themselves
        var lie = MathF.Abs(g.Lay) > 0.5f; var lay = g.Lay; var flat = MathF.Abs(lay); var root = Sc(size) * Rz(s.Dir) * Tr(s.X, s.Y, s.Z + seat); if (flat > 0.001f) root = Matrix4x4.CreateRotationY(-MathF.PI / 2 * lay) * Tr(0.85f * lay, 0, (0.15f + (pose == Pose.Sleep && p.In >= 0 ? w.BedTop(p) : 0)) * flat) * root;
        uint skin = Models.Tint(SkinC[p.Skin % 10]), hair = Models.Tint(age > 58 ? HairC[6 + p.Id % 2] : HairC[p.Hair % 8]), shirt = Models.Tint(ShirtC[p.Shirt % 16], 0.75f + 0.25f * p.Cloth), pants = blue ? Models.Tint(0x222B44) : Models.Tint(PantsC[p.Pants % 8], 0.75f + 0.25f * p.Cloth), coat = blue ? Models.Tint(0x2A3450) : Models.Tint(p.Badge > 0 && !p.IsPlayer ? 0x2A2624 : GarbTint(G.Jacket, p.Coat, p.CoatColor), 0.8f + 0.2f * p.Cloth), hat = Models.Tint(p.Badge > 0 && !p.IsPlayer ? 0x1E1C1C : GarbTint(G.Hat, p.Hat, p.HatColor)); const uint White = 0xFFFFFFFF; var coated = blue || p.Coat is 1 or 2 or 4 or 7; var shod = blue ? 1 : Math.Min((int)p.Boots, 4); var leather = Models.Tint(blue ? 0x2A2422 : BootC[p.BootColor % 6]);
        var rot = p.Dead ? p.Rot : 0; if (rot > 0.4f) (skin, hair, shirt, pants, coat, hat, leather) = Spoilt(rot, skin, hair, shirt, pants, coat, hat, leather); if (rot > World.Dust - 2.5f) root *= Tr(0, 0, -0.13f * (rot - World.Dust + 2.5f)); /* the ground closes over it */ if (rot > 0.4f) Flies(rot, World.Bones, s.X, s.Y, s.Z + 0.3f, p.Id, w.TempAt(p.X, p.Y));
        void Put(int model, in Matrix4x4 m, uint tint, float l = 0) { if (model >= 0) _r.Put(model, m, tint, l, id, fade); }
        Matrix4x4 Upright(in Matrix4x4 hand, float tip) { var at = Vector3.Transform(new(0.02f, 0, -0.30f), hand); return Sc(size) * Sw(tip) * Rz(s.Dir) * Tr(at.X, at.Y, at.Z); }

        var firm = !Far && !lie && flat < 0.01f && seat == 0 && rot == 0 && p.Riding < 0 && p.Driving < 0 && s.JumpT > 0.5f && p.Lift <= 0 && g.Hip > 0.36f; if (firm) Footing(w, p, s, ref g, size, root, ph, go);
        var swell = tired > 0.05f && !lie ? Sc(1 + 0.055f * tired * (0.5f + 0.5f * breath), 1 + 0.03f * tired * (0.5f + 0.5f * breath), 1) : Matrix4x4.Identity;
        var pelvis = Rz(g.Twist * 0.5f) * Tr(g.Push, g.Sway, g.Hip + g.Bob) * root; var chest = Sw(-g.Lean) * Ox(-g.Roll) * Rz(-g.Twist) * pelvis; var skirted = female && !(p.Pants % 8 == 4 && adult);
        void Leg(float side, float swing, float knee, float splay) { if (s.Cased) return; var th = Ox(splay) * Sw(swing) * Tr(0, side * 0.085f, 0) * pelvis; if (rot > World.Bones - (side > 0 ? 0.6f : 0.2f)) { var low = Sw(-knee) * Tr(0, 0, -0.42f) * th; Put(_m.BoneThigh, th, White); Put(_m.BoneShin, low, White); if (shod > 0 && rot < 6.5f) Put(_m.Boot[shod], low, leather); return; } if (!skirted) Put(_m.Thigh, th, pants); var shin = Sw(-knee) * Tr(0, 0, -0.42f) * th; if (!skirted || shod > 0) Put(!skirted && shod is 1 or 3 && !Far ? _m.Trouser : _m.Shin, shin, skirted ? White : pants); if (firm) { Put(_m.Leg[shod], shin, shod > 0 ? leather : skin); Put(_m.Sole[shod], Toes(side < 0 ? s.Left_ : s.Right_) * shin, shod > 0 ? leather : skin); } else if (shod > 0) Put(_m.Boot[shod], shin, leather); else Put(_m.Foot, shin, skin); }
        Leg(-1, g.LegL, g.KneeL, g.SplayL); Leg(1, g.LegR, g.KneeR, g.SplayR); var blow = Mx.Sat(s.Speed * 0.2f);
        if (skirted && !s.Cased && rot < World.Bones) { var sit = pose is Pose.Sit or Pose.Play or Pose.Pray or Pose.Drive or Pose.Ride || pose == Pose.Eat && p.In >= 0; Put(_m.Skirt, (sit ? Sc(1, 1, 0.78f) * Sw(1.15f) : Sc(1 + 0.04f * MathF.Sin(ph * 2) * go, 1, (g.Hip + g.Bob) / 0.9f) * Sw(0.11f * MathF.Sin(ph) * go - 0.10f * blow) * Ox(0.04f * MathF.Cos(ph) * go)) * Tr(0, 0, 0.02f) * pelvis, coated ? coat : shirt); }
        var bony = rot > World.Bones; var furred = p.Coat == 7 && !blue; if (bony) Put(_m.Ribs, chest, White); else Put(_m.Torso, swell * chest, shirt); if (bony) { if (rot < 5.5f && p.Coat != 0) Put(_m.Vest, chest, coat); } else if (coated) { Put(furred ? _m.Fur : _m.Coat, swell * chest, coat); if (p.Coat == 4 && !blue) Put(_m.Cape, chest, coat); if ((blue || p.Coat is 2 or 4 or 7) && (!skirted || p.Coat is 4 or 7) && seat == 0 && pose is not Pose.Sit and not Pose.Play and not Pose.Pray && !(pose == Pose.Eat && p.In >= 0)) Put(furred ? _m.FurTails : p.Coat == 4 && !blue ? _m.Duster : _m.Tails, (skirted ? Sc(1.22f, 1.22f, 1) : Matrix4x4.Identity) * Sw(-0.04f - 0.28f * blow - 0.05f * MathF.Sin(ph * 2) * go) * Ox(0.05f * MathF.Cos(ph) * go) * pelvis, coat); }
        else if (p.Coat == 6) Put(_m.Vest, swell * chest, coat); else if (!Far && man && p.Id % 3 != 0) Put(_m.Suspenders, swell * chest, White); if (p.Coat == 5 && !blue && !bony) Put(_m.Poncho, (go > 0 ? Sw(-0.05f * blow) * Ox(0.02f * MathF.Cos(ph) * go) : Matrix4x4.Identity) * chest, coat); if (p.Coat == 3 && !blue && !bony) Put(_m.Apron, chest, White); if (!Far && blue && !bony) Put(_m.Brass, chest, White); if (!Far && p.Badge == 1) Put(_m.Bandolier, chest, White);
        var sleeve = coated ? coat : shirt; Matrix4x4 handR = default, handL = default;
        void Limb(float side, float swing, float elbow, float o, float turn) { var up = Ox(o) * Sw(swing) * Tr(0, side * 0.245f, 0.50f) * chest; var lo = Sw(elbow) * Rz(-side * turn) * Tr(0, 0, -0.29f) * up; if (side > 0) handR = lo; else handL = lo; if (rot > World.Bones - (side > 0 ? 0.9f : 0)) { Put(_m.BoneArm, up, White); Put(_m.BoneFore, lo, White); return; } Put(_m.Arm, up, sleeve); Put(_m.Fore, lo, sleeve); Put(_m.Hand, lo, skin); if (side > 0) handR = lo; else handL = lo; }
        // turning the forearm turns the whole chain about the upper arm, which is how the reach was worked out
        Limb(-1, g.ArmL, g.ElbL, g.OutL, g.InL); Limb(1, g.ArmR, g.ElbR, g.OutR, g.InR);
        var head = Sw(-g.Nod + (lie ? 0 : g.Lean * 0.6f)) * Ox(-g.Tilt + (lie ? 0 : g.Roll * 0.6f)) * Rz(g.Turn) * Tr(0, 0, 0.60f) * chest; var skull = rot > World.Bones - 0.5f; Put(skull ? _m.Skull : _m.Head, head, skull ? White : skin);
        if ((!Far || p.Hat == 0) && !skull) { var cut = p.HairStyle switch { 4 => _m.HairBack, 5 => _m.HairTail, 6 => _m.HairCurls, 7 => _m.HairBraids, 8 => -1, 9 => _m.HairBob, var q => female ? q % 2 == 0 ? _m.HairBun : _m.HairLong : q switch { 0 or 1 => _m.HairShort, 2 => _m.HairLong, _ => _m.HairThin } }; Put(cut, head, hair); if (man && p.Beard > 0) Put(p.Beard switch { 1 => _m.Tache, 2 => _m.Beard, 4 => _m.Bars, 5 => _m.Sides, 6 => _m.LongBeard, _ => _m.Goatee }, head, hair); if (man && !Far && w.Day - p.Shorn > 3 && p.Beard is not 2 and not 6) Put(_m.Stubble, head, Models.Tint(Mb.Mix(SkinC[p.Skin % 10], age > 58 ? HairC[6 + p.Id % 2] : HairC[p.Hair % 8], MathF.Min(0.42f, 0.16f + (w.Day - p.Shorn) * 0.03f)))); }
        var bare = p.In >= 0 && (w.B(p.In)?.Kind == BKind.Church && !female || pose == Pose.Sit && w.B(p.In)?.Kind == BKind.Barber && (p.IsPlayer ? w.Busy != null : p.Plan.Count > 0 && p.Plan[0].K == HowdySim.Sim.Step.Shear)) || pose == Pose.Sleep; if (blue ? !lie : p.Hat is > 0 and < 11 && !bare && rot < 7 && !(Far && lie)) { var rank = blue ? w.RankOf(p) : null; var top = blue ? rank is "chief of police" or "sergeant" ? _m.Cap : _m.Helmet : _m.Hats[p.Hat]; var tint = blue ? White : hat; if (pose == Pose.Dead && !blue) { var f = Ease(s.Since / 0.7f); var over = -MathF.Sign(lay == 0 ? 1 : lay); var land = Sc(size) * Rz(s.Dir + 0.7f) * Tr(s.X + MathF.Cos(s.Dir) * over * 1.25f, s.Y + MathF.Sin(s.Dir) * over * 1.25f, s.Z - 0.20f); Put(top, f >= 1 ? land : Matrix4x4.Lerp(head, land, f), tint); } else Put(top, head, tint); }
        // the kerchief hangs round the neck until it is wanted
        if (!bony) { var rag = Models.Tint(p.Gang >= 0 ? new[] { 0x9A2E28, 0x2E4A78, 0x2A2624, 0x4E6A3A }[w.Gangs[p.Gang].Color % 4] : 0x9A2E28); if (s.Mask > 0.05f) Put(_m.Bandana, Sc(1, 1, Mx.Lerp(0.6f, 1, s.Mask)) * Tr(0, 0, -0.10f * (1 - s.Mask)) * head, rag); else if (!Far && (p.IsPlayer || p.Gang >= 0 || man && p.Id % 7 == 0 && !blue)) Put(_m.Scarf, Tr(0, 0, 0.585f) * chest, p.IsPlayer || p.Gang >= 0 ? rag : Models.Tint(ShirtC[(p.Id / 7) % 16])); }
        if (w.RankOf(p) is not (null or "bounty hunter" or "railroad detective")) Put(_m.Badge, (coated ? Tr(0.02f, 0, 0) : Matrix4x4.Identity) * chest, White); if (worn >= 0 && !lie && s.Mask < 0.1f) Put(worn, head, White);
        if (s.Puff > 0 && !Far) { s.Puff -= Dt; if (worn >= 0) { var at = Vector3.Transform(new(0.22f, 0.04f, 0.09f), head); for (var i = 0; i < 3; i++) { var a = (T * 0.5f + i / 3f) % 1; _r.Puffs.Add(new Puff { P = at + new Vector3(MathF.Cos(s.Dir) * a * 0.18f + w.Sky.WindX * a * 0.1f, MathF.Sin(s.Dir) * a * 0.18f + w.Sky.WindY * a * 0.1f, a * 0.45f), R = 0.03f + a * 0.11f, C = new(0.86f, 0.86f, 0.88f, 0.34f * (1 - a) * Mx.Sat(s.Puff)), Spin = i * 2 + p.Id, Stretch = 1 }); } } }
        if (pose == Pose.Bound) { var a = Vector3.Transform(new(0, 0, -0.26f), handR); var b = Vector3.Transform(new(0, 0, -0.26f), handL); var c = (a + b) / 2; Put(_m.Cuffs, Sc(size) * Rz(s.Dir) * Tr(c.X, c.Y, c.Z), White); } if (pose == Pose.Sow) Put(_m.Sack, Sc(0.62f) * Tr(0.06f, -0.26f, 0.0f) * chest, White);

        var grip = Sw(-MathF.PI / 2) * Tr(0, 0, -0.30f);
        if (shaft >= 0 && !lie)
        {
            var a = Vector3.Transform(new(0, 0, -0.29f), handR); var b = Vector3.Transform(new(0, 0, -0.29f), handL); var up = b - a; if (Haft(shaft) || shaft == _m.Pick) { up = -up; } // the head of an axe is beyond the right hand
            if (up.LengthSquared() < 1e-4f) up = Vector3.UnitZ; up = Vector3.Normalize(up); var ahead = new Vector3(MathF.Cos(s.Dir), MathF.Sin(s.Dir), 0); if (Haft(shaft) || shaft == _m.Pick) ahead -= new Vector3(0, 0, 1.2f); var x = Vector3.Normalize(ahead - up * Vector3.Dot(ahead, up)); var y = Vector3.Cross(up, x); var at = a - up * shaftAt * size; Put(shaft, Sc(size) * new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, up.X, up.Y, up.Z, 0, at.X, at.Y, at.Z, 1), White);
        }
        if (pose is Pose.Fish or Pose.Pan && !lie) Angler(w, p, s, handR, handL, size, id, fade);
        bool Stands(int q) => q == _m.Glass || q == _m.Bottle || q == _m.Cup || q == _m.Loaf || q == _m.Book || q == _m.Pad || q == _m.Watch || q == _m.Paper || q == _m.Cloth || q == _m.Lantern || q == _m.Can || q == _m.Matchstick || q == _m.Bucket || q == _m.Pail;
        if (held >= 0 && !lie) Put(held, Stands(held) ? Upright(handR, g.Tip) : (held == _m.Baton && act == 80 ? Matrix4x4.CreateRotationZ(t * 9) : g.GunUp != 0 ? Sw(g.GunUp) : Matrix4x4.Identity) * grip * handR, White);
        if (held != gun && !Far && adult && gun >= 0 && !lie && shaft != gun) { if (Haft(gun)) { if (p.IsPlayer) Put(gun, Sw(1.35f) * Rz(MathF.PI / 2) * Tr(-0.17f, 0.12f, 0.30f) * chest, White); } else if (longGun) Put(gun, Sw(1.15f) * Rz(MathF.PI / 2) * Tr(-0.17f, 0.10f, 0.12f) * chest, White); else if (arm && gun != _m.Derringer) Put(gun, Sc(0.9f) * Sw(-1.45f) * Tr(0.0f, p.IsPlayer && w.Me.Hand == 1 ? -0.20f : 0.20f, -0.02f) * chest, White); else if (gun == _m.Knife && p.IsPlayer) Put(gun, Sw(-1.5f) * Tr(-0.06f, 0.19f, 0.0f) * chest, White); }
        /* what they wear that shines */
        if (!Far && p.Adult(w.Day) && !blue && !bony) { var watch = p.Inv[(int)G.GoldWatch] > 0 ? 0xE8BC4C : p.Inv[(int)G.Silver] > 0 ? 0xD4D8DC : 0; if (watch != 0 && p.Coat != 3) Put(_m.Fob, (coated ? Tr(0.018f, 0, 0) : Matrix4x4.Identity) * chest, Models.Tint(watch)); var plate = p.Inv[(int)G.GoldBuckle] > 0 ? 0xE8BC4C : p.Inv[(int)G.Buckle] > 0 ? 0xD4D8DC : 0; if (plate != 0 && !female) Put(_m.Plate, (coated ? Tr(0.016f, 0, 0) : Matrix4x4.Identity) * chest, Models.Tint(plate)); }
        if (blue && !Far && held != _m.Baton && !lie) Put(_m.Baton, Sw(-1.45f) * Tr(0.02f, -0.20f, 0.04f) * chest, White); if (stoop > 0 && p.Id % 2 == 0 && pose is Pose.Stand or Pose.Walk && held < 0 && shaft < 0 && adult) Put(_m.Cane, Upright(handR, 0.10f * MathF.Sin(ph) * go), White);
        if (left >= 0 && off != left && !lie && !Far && left != _m.Derringer && w.Me.Hand != 1) Put(left, Sc(0.9f) * Sw(-1.45f) * Tr(0.0f, -0.20f, -0.02f) * chest, White); if (p.IsPlayer && gun >= 0 && longGun && (w.FitOf(p.Weapon) & Fit.Sight) != 0 && !lie && !Far) Put(_m.Tube, held == gun ? (g.GunUp != 0 ? Sw(g.GunUp) : Matrix4x4.Identity) * grip * handR : Sw(1.15f) * Rz(MathF.PI / 2) * Tr(-0.17f, 0.10f, 0.12f) * chest, White);
        if (off >= 0 && !lie) Put(off, off == _m.Revolver || off == left ? (off == left && g.GunUp != 0 ? Sw(g.GunUp) : Matrix4x4.Identity) * grip * handL : off == _m.Lantern ? Sc(size) * Ox(0.12f * MathF.Sin(ph) * go) * Sw(0.10f * MathF.Cos(ph * 2) * go) * Rz(s.Dir) * Tr2(Vector3.Transform(new(0, 0, -0.33f), handL)) : off == _m.Paper ? Tr(0, 0.12f, -0.06f) * Upright(handL, -0.25f) : off == _m.Book ? Tr(0.02f, 0.03f, 0) * Upright(handL, 0.45f) : Upright(handL, off == _m.Pad ? 0.35f : 0), White, off == _m.Lantern ? 1 : 0); if (hoist) Put(_m.LogOne, Sc(2.2f, 0.125f, 0.125f) * Tr(0.12f, 0.29f, 0.70f) * chest, White); if (carry) Put(p.Id % 3 == 0 ? _m.Sack : _m.Crate, Tr(0.26f, 0, pose == Pose.Work ? 0.02f + (s.Now.Lean < 0.2f ? 0.22f : 0) : 0.24f) * chest, White);
        if (lamp && off == _m.Lantern) _r.Light(new(s.X + MathF.Cos(s.Dir) * 0.25f, s.Y + MathF.Sin(s.Dir) * 0.25f, s.Z + 1.0f + 0.03f * MathF.Sin(ph) * go), p.IsPlayer ? 8.5f : 6, new Vector3(1.0f, 0.62f, 0.28f) * NightK * (1.08f + 0.05f * MathF.Sin(t * 11)), 0.13f);
        static Matrix4x4 Tr2(Vector3 v) => Matrix4x4.CreateTranslation(v);
    }

    /// <summary>What the days do to a body: the skin goes grey and then green, the cloth takes the colour of the ground.</summary>
    static (uint, uint, uint, uint, uint, uint, uint) Spoilt(float rot, uint skin, uint hair, uint shirt, uint pants, uint coat, uint hat, uint boots)
    {
        static uint Mixed(uint a, int hex, float t) { var b = Models.Tint(hex); uint F(int s) => (uint)Math.Clamp(Mx.Lerp(a >> s & 255, b >> s & 255, t), 0, 255) << s; return F(0) | F(8) | F(16) | a & 0xFF000000; }
        var pale = Mx.Smooth(0.4f, 1.3f, rot); var foul = Mx.Smooth(1.2f, 2.8f, rot); var worn = Mx.Sat(rot * 0.13f); skin = Mixed(Mixed(skin, 0xA8A48E, pale * 0.75f), 0x5E6240, foul * 0.85f); return (skin, Mixed(hair, 0x6A5C48, worn), Mixed(shirt, 0x6E5E44, worn), Mixed(pants, 0x5E5240, worn), Mixed(coat, 0x5E5240, worn), Mixed(hat, 0x6A5C48, worn), Mixed(boots, 0x5A4C3A, worn));
    }
    /// <summary>Flies about something that has begun to turn. They keep away in the cold and in the dark.</summary>
    public void Flies(float rot, float until, float x, float y, float z, int seed, float temp)
    {
        if (rot < 0.4f || rot > until || temp < 6 || Far || NightK > 0.6f) return; var n = (int)(3 + 5 * Mx.Smooth(0.4f, 1.6f, rot)); for (var i = 0; i < n; i++) { var a = T * (2.1f + i * 0.37f) + seed + i * 2.4f; var r = 0.25f + 0.4f * Mx.Noise(T * 0.7f + i * 9, seed); _r.Puffs.Add(new Puff { P = new(x + MathF.Cos(a) * r, y + MathF.Sin(a * 1.3f) * r, z + 0.22f * MathF.Sin(a * 1.9f + i)), R = 0.018f, C = new(0.05f, 0.05f, 0.05f, 0.9f), Kind = 2, Stretch = 1 }); }
    }

    /// <summary>One leg of a beast: the upper part swings, the knee or the hock folds as it comes forward.</summary>
    void Paw(int kind, bool front, float swing, float fold, in Matrix4x4 at, uint tint, float id)
    {
        var leg = _m.Dims[kind].Leg; float up, low; if (front) { up = swing + 0.30f * fold; low = -1.15f * fold; } else { up = swing - 0.10f - 0.18f * fold; low = 0.10f + 0.78f * fold; } var top = Sw(up) * at; _r.Put(front ? _m.LegF[kind] : _m.LegB[kind], top, tint, 0, id); _r.Put(front ? _m.ShinF[kind] : _m.ShinB[kind], Sw(low) * Tr(0, 0, -leg * 0.5f) * top, tint, 0, id);
    }
    // when in the round each foot comes forward: near fore, off fore, near hind, off hind
    static readonly float[] WalkAt = [0.25f, 0.75f, 0.0f, 0.5f], TrotAt = [0.375f, 0.875f, -0.125f, 0.375f], RunAt = [0.36f, 0.52f, -0.18f, -0.04f];
    static (float swing, float fold) Gallop(int q, float ph, float speed, float fast, float go)
    {
        var trot = Mx.Smooth(1.6f, 2.8f, speed); var a = Mx.Lerp(Mx.Lerp(WalkAt[q], TrotAt[q], trot), RunAt[q], fast) * MathF.Tau; var amp = Mx.Lerp(Mx.Lerp(0.34f, 0.46f, trot), 0.86f, fast) * go; var f = ph + a; return (amp * MathF.Sin(f), Mx.Lerp(Mx.Lerp(0.40f, 0.75f, trot), 1.15f, fast) * go * MathF.Pow(0.5f + 0.5f * MathF.Cos(f), 3));
    }
}
