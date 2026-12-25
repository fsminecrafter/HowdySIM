using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>
/// Copies a thing with everything that belongs in a save, as fast as the machine can: writing a whole world down as
/// text takes half a second, copying it takes a few thousandths, and the writing can then be done from the copy while
/// the game goes on. The copy is kept and written over the next time, for making a hundred thousand new things is what
/// would take the time. What a save leaves out is not copied but shared, and nobody who writes looks at it.
/// </summary>
static class Twin
{
    static readonly MethodInfo Self = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
    static bool Kept(MemberInfo m) => m.GetCustomAttribute<JsonIgnoreAttribute>() is not { Condition: JsonIgnoreCondition.Always };
    /// <summary>Whether a plain copy of the value is a whole copy.</summary>
    public static bool Plain(Type t) => t == typeof(string) || t.IsPrimitive || t.IsEnum || t.IsValueType && Parts(t).All(f => Plain(f.FieldType));
    /// <summary>The fields a save would write, also those behind a property.</summary>
    public static IEnumerable<FieldInfo> Parts(Type t)
    {
        foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public)) if (Kept(f)) yield return f;
        for (var b = t; b != null && b != typeof(object) && b != typeof(ValueType); b = b.BaseType) foreach (var f in b.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)) if (f.Name[0] == '<' && f.Name.IndexOf('>') is > 1 and var e && t.GetProperty(f.Name[1..e]) is { } p && Kept(p)) yield return f;
    }
    /// <summary>Whether a save asks the thing questions that it answers from fields of its own; then those have to come along too.</summary>
    static bool Speaks(Type t) => !t.IsValueType && t.GetProperties(BindingFlags.Instance | BindingFlags.Public).Any(p => p.CanRead && p.GetIndexParameters().Length == 0 && Kept(p) && !Parts(t).Any(f => f.Name == $"<{p.Name}>k__BackingField"));
    static Expression Call(Expression of, Expression old) => Plain(of.Type) ? of : Expression.Invoke(Expression.Field(null, typeof(Twin<>).MakeGenericType(of.Type), "Of"), of, old);
    /// <summary>Makes the way to copy one kind of thing: from the first over the second, which is an old copy, or null when there is none yet.</summary>
    internal static Func<T, T, T> Build<T>()
    {
        var t = typeof(T); if (Plain(t)) return (y, _) => y;
        if (t.IsArray) return Made<T>(t.GetArrayRank() > 1 ? nameof(Flat) : Plain(t.GetElementType()) ? nameof(Bare) : nameof(Row), t.GetArrayRank() > 1 ? t : t.GetElementType());
        for (var b = t; b != null; b = b.BaseType) if (b.IsGenericType) { var g = b.GetGenericTypeDefinition(); if (g == typeof(List<>)) return Made<T>(nameof(Line), t, b.GetGenericArguments()[0]); if (g == typeof(Dictionary<,>)) return Made<T>(nameof(Book), [t, .. b.GetGenericArguments()]); if (g == typeof(HashSet<>)) return Made<T>(nameof(Heap), [t, .. b.GetGenericArguments()]); }
        if (t.IsInterface || t.IsAbstract || typeof(IEnumerable).IsAssignableFrom(t)) throw new NotSupportedException("no way to copy " + t);
        var x = Expression.Parameter(t, "x"); var o = Expression.Parameter(t, "old"); var y0 = Expression.Variable(t, "y"); var whole = t.IsValueType || Speaks(t); var none = Expression.Constant(null, typeof(object));
        var l = new List<Expression> { Expression.Assign(y0, t.IsValueType ? x : whole ? Expression.Convert(Expression.Call(x, Self), t) : Expression.Coalesce(o, Expression.Convert(Expression.Call(typeof(RuntimeHelpers).GetMethod(nameof(RuntimeHelpers.GetUninitializedObject)), Expression.Constant(t)), t))) };
        foreach (var f in Parts(t))
        {
            if (whole && Plain(f.FieldType)) continue; Expression was = whole && !t.IsValueType ? Expression.Condition(Expression.ReferenceEqual(o, none), Expression.Default(f.FieldType), Expression.Field(o, f)) : Expression.Field(whole ? o : y0, f); var now = Call(Expression.Field(x, f), was);
            l.Add(f.IsInitOnly ? Expression.Call(Expression.Constant(f), typeof(FieldInfo).GetMethod("SetValue", [typeof(object), typeof(object)]), y0, Expression.Convert(now, typeof(object))) : Expression.Assign(Expression.Field(y0, f), now));
        }
        l.Add(y0); Expression body = Expression.Block(t, [y0], l); if (!t.IsValueType) body = Expression.Condition(Expression.ReferenceEqual(x, none), Expression.Constant(null, t), body, t);
        return Expression.Lambda<Func<T, T, T>>(body, x, o).Compile();
    }
    static Func<T, T, T> Made<T>(string how, params Type[] of) => (Func<T, T, T>)Delegate.CreateDelegate(typeof(Func<T, T, T>), typeof(Twin).GetMethod(how, BindingFlags.Static | BindingFlags.NonPublic).MakeGenericMethod(of));
    static A Flat<A>(A a, A old) where A : class => (A)((Array)(object)a)?.Clone();
    static E[] Bare<E>(E[] a, E[] old) { if (a == null) return null; if (old == null || old.Length != a.Length) return (E[])a.Clone(); a.AsSpan().CopyTo(old); return old; }
    static E[] Row<E>(E[] a, E[] old) { if (a == null) return null; var b = old != null && old.Length == a.Length ? old : new E[a.Length]; for (var i = 0; i < a.Length; i++) b[i] = Twin<E>.Of(a[i], b[i]); return b; }
    static L Line<L, E>(L a, L old) where L : List<E>, new()
    {
        if (a == null) return null; var b = old ?? new L(); var n = a.Count; CollectionsMarshal.SetCount(b, n); if (Plain(typeof(E))) { CollectionsMarshal.AsSpan(a).CopyTo(CollectionsMarshal.AsSpan(b)); return b; }
        const int Lot = 1500; if (n <= Lot) Some(0); else Parallel.For(0, (n + Lot - 1) / Lot, Some); return b;
        void Some(int k) { var from = CollectionsMarshal.AsSpan(a); var to = CollectionsMarshal.AsSpan(b); var of = Twin<E>.Of; for (var i = k * Lot; i < Math.Min(n, k * Lot + Lot); i++) to[i] = of(from[i], to[i]); }
    }
    static D Book<D, K, V>(D a, D old) where D : Dictionary<K, V>, new() { if (a == null) return null; var b = old ?? new D(); if (Plain(typeof(V))) { b.Clear(); foreach (var (k, v) in a) b.Add(k, v); return b; } var was = new Dictionary<K, V>(b); b.Clear(); foreach (var (k, v) in a) b.Add(k, Twin<V>.Of(v, was.GetValueOrDefault(k))); return b; }
    static H Heap<H, E>(H a, H old) where H : HashSet<E>, new() { if (a == null) return null; var b = old ?? new H(); b.Clear(); foreach (var e in a) b.Add(e); return b; }

    /// <summary>Gets every kind of copy ready beforehand, so that the first one is as quick as the rest.</summary>
    public static void Ready(Type t, HashSet<Type> done = null)
    {
        done ??= []; if (Plain(t) || !done.Add(t)) return; typeof(Twin<>).MakeGenericType(t).GetMethod("Set").Invoke(null, null);
        if (t.IsArray) { Ready(t.GetElementType(), done); return; } var inner = false; for (var b = t; b != null; b = b.BaseType) if (b.IsGenericType) foreach (var g in b.GetGenericArguments()) { inner = true; Ready(g, done); } if (inner && !t.IsValueType) return;
        foreach (var f in Parts(t).ToList()) Ready(f.FieldType, done);
    }
}

static class Twin<T>
{
    public static Func<T, T, T> Of = First;
    static T First(T x, T old) { Set(); return Of(x, old); }
    public static void Set() { if (Of.Method.Name == nameof(First)) Of = Twin.Build<T>(); }
}
