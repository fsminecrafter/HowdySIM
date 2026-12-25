using System.Reflection;
using System.Runtime.CompilerServices;

namespace HowdySim.Game;

/// <summary>Turns the whole game into machine code on a quiet thread while the title page is up, so that the first shot, blast or trade does not have to wait for it.</summary>
static class Warmup
{
    public static int Done; public static double Seconds;
    public static void Start()
    {
        new Thread(() =>
        {
            var t = System.Diagnostics.Stopwatch.StartNew(); const BindingFlags all = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
            foreach (var a in new[] { typeof(Sim.World).Assembly, typeof(Warmup).Assembly }) foreach (var c in a.GetTypes())
            {
                if (c.ContainsGenericParameters) continue; foreach (var m in c.GetMethods(all).Cast<MethodBase>().Concat(c.GetConstructors(all)))
                    if (!m.IsAbstract && !m.ContainsGenericParameters && !m.IsConstructor | !m.IsStatic) try { RuntimeHelpers.PrepareMethod(m.MethodHandle); Done++; } catch (Exception) { /* it will be done when it is first used */ }
            }
            Seconds = t.Elapsed.TotalSeconds;
        }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "warm-up" }.Start();
    }
}
