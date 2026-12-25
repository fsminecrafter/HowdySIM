using System.Numerics;
using System.Runtime.CompilerServices;

namespace HowdySim.Sim;

/// <summary>Small seedable generator (xoshiro256**) whose state can be saved with the world.</summary>
public sealed class Rng
{
    public ulong A, B, C, D;
    public Rng() : this(1) { }
    public Rng(int seed)
    {
        var x = (ulong)seed * 0x9E3779B97F4A7C15UL + 0x1234567UL;
        ulong Next() { x += 0x9E3779B97F4A7C15UL; var z = x; z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL; z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL; return z ^ (z >> 31); }
        A = Next(); B = Next(); C = Next(); D = Next();
    }
    public ulong U64()
    {
        var r = BitOperations.RotateLeft(B * 5, 7) * 9; var t = B << 17;
        C ^= A; D ^= B; B ^= C; A ^= D; C ^= t; D = BitOperations.RotateLeft(D, 45);
        return r;
    }
    public float F() => (U64() >> 40) * (1f / (1 << 24));
    public float F(float a, float b) => a + (b - a) * F();
    /// <summary>Integer in [a, b).</summary>
    public int I(int a, int b) => b <= a ? a : a + (int)(U64() % (ulong)(b - a));
    public int I(int n) => I(0, n);
    public bool Chance(float p) => F() < p;
    public T Pick<T>(IReadOnlyList<T> l) => l[I(l.Count)];
    public float Gauss() { var u = MathF.Max(F(), 1e-6f); return MathF.Sqrt(-2 * MathF.Log(u)) * MathF.Cos(6.2831853f * F()); }
    /// <summary>A trait-like value in 0..1 bunched around the middle.</summary>
    public float Bell(float mean = 0.5f, float sd = 0.2f) => Math.Clamp(mean + Gauss() * sd, 0.02f, 0.98f);
}

public static class Mx
{
    public static float Lerp(float a, float b, float t) => a + (b - a) * t;
    public static float Sat(float x) => x < 0 ? 0 : x > 1 ? 1 : x;
    public static float Smooth(float a, float b, float x) { var t = Sat((x - a) / (b - a)); return t * t * (3 - 2 * t); }
    public static float MoveToward(float a, float b, float d) => MathF.Abs(b - a) <= d ? b : a + MathF.Sign(b - a) * d;
    public static float AngleDiff(float a, float b) { var d = (b - a) % MathF.Tau; if (d > MathF.PI) d -= MathF.Tau; if (d < -MathF.PI) d += MathF.Tau; return d; }
    public static float TurnToward(float a, float b, float d) { var x = AngleDiff(a, b); return MathF.Abs(x) <= d ? b : a + MathF.Sign(x) * d; }

    public static uint Hash(int x, int y, int s = 0)
    {
        var h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)s * 2246822519u;
        h = (h ^ (h >> 13)) * 1274126177u; return h ^ (h >> 16);
    }
    public static float Hash01(int x, int y, int s = 0) => (Hash(x, y, s) & 0xFFFFFF) / (float)0x1000000;

    public static float Noise(float x, float y, int s = 0)
    {
        int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y); float fx = x - xi, fy = y - yi;
        fx = fx * fx * fx * (fx * (fx * 6 - 15) + 10); fy = fy * fy * fy * (fy * (fy * 6 - 15) + 10);
        float G(int gx, int gy, float dx, float dy) { var a = Hash01(gx, gy, s) * MathF.Tau; return MathF.Cos(a) * dx + MathF.Sin(a) * dy; }
        float ux = x - xi, uy = y - yi;
        var a0 = Lerp(G(xi, yi, ux, uy), G(xi + 1, yi, ux - 1, uy), fx);
        var a1 = Lerp(G(xi, yi + 1, ux, uy - 1), G(xi + 1, yi + 1, ux - 1, uy - 1), fx);
        return Lerp(a0, a1, fy) * 1.5f; // roughly -1..1
    }
    public static float Fbm(float x, float y, int oct, int s = 0)
    {
        float sum = 0, amp = 0.5f, f = 1;
        for (var i = 0; i < oct; i++) { sum += Noise(x * f, y * f, s + i * 17) * amp; amp *= 0.5f; f *= 2.03f; }
        return sum;
    }
}

/// <summary>
/// The calendar. One real second is one game minute at normal speed. Six played days make a month (each stands for
/// about five), so a year is 72 days and crops, herds and families move at a pace you can actually watch.
/// </summary>
public static class Cal
{
    public const int DaysPerMonth = 6, DaysPerYear = DaysPerMonth * 12;
    public const int StartMonth = 3; // April
    public static readonly string[] Months = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];
    public static readonly string[] Weekdays = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];
    public static int Day(double t) => (int)Math.Floor(t / 1440.0);
    public static float Hour(double t) => (float)(t / 60.0 - Math.Floor(t / 1440.0) * 24.0);
    public static int AbsDay(int day) => day + StartMonth * DaysPerMonth;
    public static int Month(int day) => ((AbsDay(day) / DaysPerMonth) % 12 + 12) % 12;
    /// <summary>The year the open book began in. Books begun before the game moved to 1886 keep their own.</summary>
    public static int First = Begins; public const int Begins = 1886;
    public static int Year(int day) => First + (int)Math.Floor(AbsDay(day) / (double)DaysPerYear);
    public static int DayOfMonth(int day) => 1 + ((AbsDay(day) % DaysPerMonth + DaysPerMonth) % DaysPerMonth) * 5;
    public static string Weekday(int day) => Weekdays[((day + 6) % 7 + 7) % 7];
    public static bool IsSunday(int day) => (day + 6) % 7 == 0;
    public static string Date(int day) => $"{Months[Month(day)]} {DayOfMonth(day)}, {Year(day)}";
    public static string Clock(double t) { var m = (int)(t % 1440); int h = m / 60, mm = m % 60; return $"{(h % 12 == 0 ? 12 : h % 12)}:{mm:00} {(h < 12 ? "AM" : "PM")}"; }
    /// <summary>0 at midwinter, 1 at midsummer.</summary>
    public static float Summer(double t) { var y = (AbsDay(0) + t / 1440.0) / DaysPerYear; return 0.5f - 0.5f * (float)Math.Cos((y - 0.04) * Math.Tau); }
    public static string Season(int day) => Month(day) switch { 11 or 0 or 1 => "Winter", 2 or 3 or 4 => "Spring", 5 or 6 or 7 => "Summer", _ => "Autumn" };
}
