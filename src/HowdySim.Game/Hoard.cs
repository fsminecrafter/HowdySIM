using System.Reflection;
using System.Runtime.CompilerServices;

namespace HowdySim.Game;

/// <summary>Walks through everything the game holds on to and adds up which field keeps how much. For looking into memory only; it takes a few seconds.</summary>
static class Hoard
{
    const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    static readonly Dictionary<Type, (long size, FieldInfo[] refs)> _known = new();
    static (long size, FieldInfo[] refs) Of(Type t)
    {
        if (_known.TryGetValue(t, out var k)) return k; long n = 16; var l = new List<FieldInfo>(); for (var b = t; b != null && b != typeof(object); b = b.BaseType) foreach (var f in b.GetFields(Own)) { var q = f.FieldType; if (q.IsPointer || q.IsByRef || q.IsByRefLike) { n += 8; continue; } n += Width(q); if (Refs(q)) l.Add(f); }
        return _known[t] = (n, [.. l]);
    }
    static int Width(Type t) { if (!t.IsValueType) return 8; if (t.IsEnum) t = Enum.GetUnderlyingType(t); try { return (int)typeof(Unsafe).GetMethod("SizeOf")!.MakeGenericMethod(t).Invoke(null, null)!; } catch { return 8; } }
    static readonly Dictionary<Type, bool> _has = new();
    static bool Refs(Type t) { if (t.IsPointer || t.IsPrimitive || t.IsEnum || t.IsByRefLike) return false; if (!t.IsValueType) return true; if (_has.TryGetValue(t, out var h)) return h; _has[t] = false; return _has[t] = t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Any(f => Refs(f.FieldType)); }

    public static void Tell(object root, int lines)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance); var by = new Dictionary<string, (long bytes, int n)>(); var q = new Queue<(object o, string by)>(); var up = new Dictionary<object, (object from, string by)>(ReferenceEqualityComparer.Instance); object now = null; void Look(object o, string at) { if (o != null && o is not Type and not MemberInfo and not Assembly and not System.Threading.Thread && seen.Add(o)) { q.Enqueue((o, at)); up[o] = (now, at); } }
        Look(root, "the game"); foreach (var a in new[] { typeof(Sim.World).Assembly, typeof(App).Assembly }) foreach (var t in a.GetTypes()) if (!t.ContainsGenericParameters) foreach (var f in t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)) if (!f.IsLiteral && Refs(f.FieldType)) try { Look(f.GetValue(null), $"{t.Name}.{f.Name}"); } catch { }
        while (q.TryDequeue(out var x))
        {
            var (o, at) = x; now = o; var t = o.GetType(); long n; if (o is string s) n = 22 + s.Length * 2; else if (o is Array r) { var e = t.GetElementType()!; n = 24 + r.LongLength * Width(e); if (Refs(e)) foreach (var i in r) if (i != null) { if (!e.IsValueType) Look(i, at); else foreach (var f in Of(e).refs) Fields(i, f, at); } }
            else { var (size, refs) = Of(t); n = size; var mine = t.Assembly == typeof(App).Assembly || t.Assembly == typeof(Sim.World).Assembly; foreach (var f in refs) Fields(o, f, mine && !t.Name.Contains('<') ? $"{t.Name}.{f.Name}" : at); }
            var c = by.GetValueOrDefault(at); by[at] = (c.bytes + n, c.n + 1);
        }
        void Fields(object o, FieldInfo f, string at) { object v; try { v = f.GetValue(o); } catch { return; } if (v == null) return; if (!f.FieldType.IsValueType) Look(v, at); else foreach (var g in Of(f.FieldType).refs) Fields(v, g, at); }
        foreach (var w in seen.OfType<Sim.World>()) { var s = ""; object o = w; for (var i = 0; i < 12 && o != null; i++) { var (f, at) = up[o]; s += $" <- {at} of {f?.GetType().Name ?? "nothing"}"; o = f; } Console.WriteLine($"    WORLD of {w.Patches.Count} patches{s}"); }
        Console.WriteLine($"  HOARD {by.Values.Sum(v => v.bytes) / 1048576.0:0} MB in {seen.Count} things"); foreach (var (k, v) in by.OrderByDescending(v => v.Value.bytes).Take(lines)) Console.WriteLine($"    {v.bytes / 1048576.0,7:0.0} MB  {v.n,8}  {k}");
    }
}
