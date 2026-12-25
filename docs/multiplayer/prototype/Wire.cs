using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HowdySim.Sim;

/// <summary>Where the news of the world is written down, byte by byte.</summary>
public sealed class Quill
{
    public byte[] B = new byte[1 << 16]; public int N;
    void Room(int n) { if (N + n > B.Length) Array.Resize(ref B, Math.Max(B.Length * 2, N + n)); }
    public void Byte(byte v) { Room(1); B[N++] = v; }
    public void Num(ulong v) { Room(10); while (v >= 128) { B[N++] = (byte)(v | 128); v >>= 7; } B[N++] = (byte)v; }
    public void Int(long v) => Num((ulong)(v << 1 ^ v >> 63));
    public void Raw(ReadOnlySpan<byte> s) { Room(s.Length); s.CopyTo(B.AsSpan(N)); N += s.Length; }
    public void Text(string s) { if (s == null) { Num(0); return; } var n = System.Text.Encoding.UTF8.GetByteCount(s); Num((ulong)n + 1); Room(n); N += System.Text.Encoding.UTF8.GetBytes(s, B.AsSpan(N)); }
    public ReadOnlySpan<byte> Span => B.AsSpan(0, N);
}
/// <summary>And read again at the other end.</summary>
public ref struct Eye(ReadOnlySpan<byte> b)
{
    readonly ReadOnlySpan<byte> _b = b; public int N;
    public readonly bool End => N >= _b.Length;
    public byte Byte() => _b[N++];
    public ulong Num() { ulong v = 0; for (var s = 0; ; s += 7) { var x = _b[N++]; v |= (ulong)(x & 127) << s; if (x < 128) return v; } }
    public long Int() { var v = Num(); return (long)(v >> 1) ^ -(long)(v & 1); }
    public ReadOnlySpan<byte> Raw(int n) { var s = _b.Slice(N, n); N += n; return s; }
    public string Text() { var n = (int)Num(); return n == 0 ? null : System.Text.Encoding.UTF8.GetString(Raw(n - 1)); }
}

/// <summary>How closely a number has to be told.</summary>
public enum Close : byte { Exact, Place, Turn, Rough, Never }

/// <summary>
/// Tells the difference between a thing as it is and as somebody elsewhere last heard of it. What has been told is noted in the
/// copy, so the copy is always exactly what they have.
/// </summary>
public abstract class Wire<T>
{
    public abstract bool Same(T now, T was);
    /// <summary>Writes what has changed and returns the thing as the reader will have it.</summary>
    public abstract T Tell(Quill p, T now, T was);
    public abstract T Hear(ref Eye e, T was);
    static Wire<T> _of; public static Wire<T> Of => _of ??= (Wire<T>)Wires.Make(typeof(T), Close.Exact);
}

public static class Wires
{
    /// <summary>Which fields need not be told, or not exactly. Names are Type.Field.</summary>
    public static readonly Dictionary<string, Close> Rules = new();
    static Wires()
    {
        void R(Close c, string s) { foreach (var x in s.Split(' ', StringSplitOptions.RemoveEmptyEntries)) Rules[x] = c; }
        R(Close.Never, "Person.Asked Person.Path Person.PathI Person.PathGoal Person.PathFails Person.LastCell Person.Bound Person.From Person.Stuck Person.StepPhase Person.NextThink Person.NextChat Person.Knows Person.Rels Person.LastX Person.LastY Person.TipAt PlanStep.T PlanStep.Way PlanStep.Until");
        R(Close.Never, "Animal.LastX Animal.LastY Animal.Way Animal.WayI Animal.Goal Animal.StepPhase Animal.T Animal.TX Animal.TY Animal.Veer Animal.VeerT Animal.Turning Animal.Side Animal.Breed Animal.Target Building.Plan Vehicle.LastX Vehicle.LastY");
        R(Close.Place, "Person.X Person.Y Animal.X Animal.Y Vehicle.X Vehicle.Y Person.Lift"); R(Close.Turn, "Person.Dir Animal.Dir Animal.Face Vehicle.Dir");
        R(Close.Rough, "Person.Health Person.Bleed Person.Food Person.Rest Person.Fun Person.Company Person.Warm Person.Drunk Person.Sick Person.Cloth Person.PoseT Person.Cooldown Person.Surrender Person.Rot Person.LiftV Person.Busted Animal.Health Animal.Food Animal.Yield Animal.Rot Vehicle.Speed Vehicle.Fuel Building.Condition Building.Smoke Building.Fuel Building.Oil");
    }
    public static bool Plain(Type t) => t.IsPrimitive || t.IsEnum || t == typeof(string) || t.IsValueType && !t.IsGenericType && t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).All(f => f.FieldType.IsPrimitive || f.FieldType.IsEnum || f.FieldType.IsValueType && Plain(f.FieldType));
    public static object Make(Type t, Close c)
    {
        object New(Type g, params Type[] of) => Activator.CreateInstance(g.MakeGenericType(of));
        if (t == typeof(float) && c == Close.Place) return new Coarse(64); if (t == typeof(float) && c == Close.Rough) return new Coarse(16); if (t == typeof(float) && c == Close.Turn) return new Compass();
        if (t == typeof(string)) return new Words(); if (t.IsValueType && !t.IsGenericType) return t.IsEnum || t.IsPrimitive && t != typeof(float) && t != typeof(double) ? New(typeof(Whole<>), t) : Plain(t) ? New(typeof(Blob<>), t) : New(typeof(Thing<>), t);
        if (t.IsArray) return New(typeof(Rank<>), t.GetElementType()); if (Nullable.GetUnderlyingType(t) is { } u) return New(typeof(Maybe<>), u);
        for (var b = t; b != null; b = b.BaseType) if (b.IsGenericType) { var g = b.GetGenericTypeDefinition(); if (g == typeof(List<>)) return New(typeof(Rolls<,>), t, b.GetGenericArguments()[0]); if (g == typeof(Dictionary<,>)) return New(typeof(Pages<,>), b.GetGenericArguments()); if (g == typeof(HashSet<>)) return New(typeof(Set<>), b.GetGenericArguments()); }
        if (t.IsValueType) return New(typeof(Thing<>), t); if (t.IsClass && !t.IsAbstract && !typeof(Delegate).IsAssignableFrom(t)) return New(typeof(Thing<>), t); throw new NotSupportedException(t.ToString());
    }

    sealed class Whole<E> : Wire<E> where E : unmanaged
    {
        static long L(E v) => Unsafe.SizeOf<E>() switch { 1 => Unsafe.As<E, byte>(ref v), 2 => Unsafe.As<E, short>(ref v), 4 => Unsafe.As<E, int>(ref v), _ => Unsafe.As<E, long>(ref v) };
        static E V(long l) { E v = default; switch (Unsafe.SizeOf<E>()) { case 1: Unsafe.As<E, byte>(ref v) = (byte)l; break; case 2: Unsafe.As<E, short>(ref v) = (short)l; break; case 4: Unsafe.As<E, int>(ref v) = (int)l; break; default: Unsafe.As<E, long>(ref v) = l; break; } return v; }
        public override bool Same(E a, E b) => L(a) == L(b); public override E Tell(Quill p, E now, E was) { p.Int(L(now)); return now; } public override E Hear(ref Eye e, E was) => V(e.Int());
    }
    sealed class Blob<E> : Wire<E> where E : struct
    {
        static ReadOnlySpan<byte> S(ref E v) => MemoryMarshal.CreateReadOnlySpan(ref Unsafe.As<E, byte>(ref v), Unsafe.SizeOf<E>());
        public override bool Same(E a, E b) => S(ref a).SequenceEqual(S(ref b)); public override E Tell(Quill p, E now, E was) { p.Raw(S(ref now)); return now; } public override E Hear(ref Eye e, E was) => Unsafe.ReadUnaligned<E>(ref MemoryMarshal.GetReference(e.Raw(Unsafe.SizeOf<E>())));
    }
    sealed class Coarse(float per) : Wire<float>
    {
        long Q(float v) => float.IsFinite(v) ? (long)MathF.Round(v * per) : 0; public override bool Same(float a, float b) => Q(a) == Q(b); public override float Tell(Quill p, float now, float was) { p.Int(Q(now) - Q(was)); return Q(now) / per; } public override float Hear(ref Eye e, float was) => (Q(was) + e.Int()) / per;
    }
    sealed class Compass : Wire<float> { static byte Q(float v) => (byte)(int)MathF.Round(v / MathF.Tau * 256); public override bool Same(float a, float b) => Q(a) == Q(b); public override float Tell(Quill p, float now, float was) { p.Byte(Q(now)); return (sbyte)Q(now) / 256f * MathF.Tau; } public override float Hear(ref Eye e, float was) => (sbyte)e.Byte() / 256f * MathF.Tau; }
    sealed class Words : Wire<string> { public override bool Same(string a, string b) => ReferenceEquals(a, b) || a == b; public override string Tell(Quill p, string now, string was) { p.Text(now); return now; } public override string Hear(ref Eye e, string was) => e.Text(); }
    sealed class Maybe<E> : Wire<E?> where E : struct
    {
        public override bool Same(E? a, E? b) => a.HasValue == b.HasValue && (!a.HasValue || Wire<E>.Of.Same(a.Value, b.Value)); public override E? Tell(Quill p, E? now, E? was) { p.Byte(now.HasValue ? (byte)1 : (byte)0); return now.HasValue ? Wire<E>.Of.Tell(p, now.Value, was.GetValueOrDefault()) : null; } public override E? Hear(ref Eye e, E? was) => e.Byte() == 0 ? null : Wire<E>.Of.Hear(ref e, was.GetValueOrDefault());
    }
    sealed class Rank<E> : Wire<E[]>
    {
        public override bool Same(E[] a, E[] b) { if (ReferenceEquals(a, b)) return true; if (a == null || b == null || a.Length != b.Length) return false; var w = Wire<E>.Of; for (var i = 0; i < a.Length; i++) if (!w.Same(a[i], b[i])) return false; return true; }
        public override E[] Tell(Quill p, E[] now, E[] was) { if (now == null) { p.Num(0); return null; } p.Num((ulong)now.Length + 1); var o = was != null && was.Length == now.Length ? was : new E[now.Length]; var w = Wire<E>.Of; var last = -1; for (var i = 0; i < now.Length; i++) if (!w.Same(now[i], o[i])) { p.Num((ulong)(i - last)); last = i; o[i] = w.Tell(p, now[i], o[i]); } p.Num(0); return o; }
        public override E[] Hear(ref Eye e, E[] was) { var n = (int)e.Num(); if (n == 0) return null; n--; var o = was != null && was.Length == n ? was : new E[n]; var i = -1; while (true) { var s = (int)e.Num(); if (s == 0) return o; i += s; o[i] = Wire<E>.Of.Hear(ref e, o[i]); } }
    }
    sealed class Rolls<L, E> : Wire<L> where L : List<E>, new()
    {
        public override bool Same(L a, L b) { if (ReferenceEquals(a, b)) return true; if (a == null || b == null || a.Count != b.Count) return false; var w = Wire<E>.Of; for (var i = 0; i < a.Count; i++) if (!w.Same(a[i], b[i])) return false; return true; }
        public override L Tell(Quill p, L now, L was) { if (now == null) { p.Num(0); return null; } p.Num((ulong)now.Count + 1); var o = was ?? new L(); CollectionsMarshal.SetCount(o, now.Count); if (was != null && RuntimeHelpers.IsReferenceOrContainsReferences<E>()) { } var w = Wire<E>.Of; var last = -1; for (var i = 0; i < now.Count; i++) if (!w.Same(now[i], o[i])) { p.Num((ulong)(i - last)); last = i; o[i] = w.Tell(p, now[i], o[i]); } p.Num(0); return o; }
        public override L Hear(ref Eye e, L was) { var n = (int)e.Num(); if (n == 0) return null; var o = was ?? new L(); CollectionsMarshal.SetCount(o, n - 1); var i = -1; while (true) { var s = (int)e.Num(); if (s == 0) return o; i += s; o[i] = Wire<E>.Of.Hear(ref e, o[i]); } }
    }
    sealed class Pages<K, V> : Wire<Dictionary<K, V>>
    {
        public override bool Same(Dictionary<K, V> a, Dictionary<K, V> b) { if (ReferenceEquals(a, b)) return true; if (a == null || b == null || a.Count != b.Count) return false; foreach (var (k, v) in a) if (!b.TryGetValue(k, out var o) || !Wire<V>.Of.Same(v, o)) return false; return true; }
        public override Dictionary<K, V> Tell(Quill p, Dictionary<K, V> now, Dictionary<K, V> was)
        {
            if (now == null) { p.Byte(0); return null; } p.Byte(1); var o = was ?? new(); foreach (var k in o.Keys.ToList()) if (!now.ContainsKey(k)) { p.Byte(1); Wire<K>.Of.Tell(p, k, default); o.Remove(k); } foreach (var (k, v) in now) { if (o.TryGetValue(k, out var q) && Wire<V>.Of.Same(v, q)) continue; p.Byte(2); Wire<K>.Of.Tell(p, k, default); o[k] = Wire<V>.Of.Tell(p, v, q); } p.Byte(0); return o;
        }
        public override Dictionary<K, V> Hear(ref Eye e, Dictionary<K, V> was) { if (e.Byte() == 0) return null; var o = was ?? new(); while (true) { var c = e.Byte(); if (c == 0) return o; var k = Wire<K>.Of.Hear(ref e, default); if (c == 1) o.Remove(k); else o[k] = Wire<V>.Of.Hear(ref e, o.GetValueOrDefault(k)); } }
    }
    sealed class Set<E> : Wire<HashSet<E>>
    {
        public override bool Same(HashSet<E> a, HashSet<E> b) => ReferenceEquals(a, b) || a != null && b != null && a.SetEquals(b);
        public override HashSet<E> Tell(Quill p, HashSet<E> now, HashSet<E> was) { if (now == null) { p.Num(0); return null; } p.Num((ulong)now.Count + 1); foreach (var x in now) Wire<E>.Of.Tell(p, x, default); return new(now); }
        public override HashSet<E> Hear(ref Eye e, HashSet<E> was) { var n = (int)e.Num(); if (n == 0) return null; var o = new HashSet<E>(); while (--n > 0) o.Add(Wire<E>.Of.Hear(ref e, default)); return o; }
    }
    abstract class Part<T> { public string Name; public abstract bool Same(T a, T b); public abstract void Tell(Quill p, T now, ref T was); public abstract void Hear(ref Eye e, ref T was); }
    delegate F Get<T, F>(ref T t); delegate void Put<T, F>(ref T t, F v);
    sealed class Part<T, F> : Part<T>
    {
        readonly Get<T, F> _get; readonly Put<T, F> _put; readonly Wire<F> _of; readonly FieldInfo _f; readonly Close _c; Wire<F> Of => _of ?? Wire<F>.Of;
        public Part(FieldInfo f, Close c)
        {
            _f = f; _c = c; Name = f.Name; if (c != Close.Exact) _of = (Wire<F>)Make(typeof(F), c); var t = Expression.Parameter(typeof(T).MakeByRefType(), "t"); var v = Expression.Parameter(typeof(F), "v"); _get = Expression.Lambda<Get<T, F>>(Expression.Field(t, f), t).Compile();
            _put = f.IsInitOnly ? (ref T x, F y) => { object o = x; f.SetValue(o, y); x = (T)o; } : Expression.Lambda<Put<T, F>>(Expression.Assign(Expression.Field(t, f), v), t, v).Compile();
        }
        public override bool Same(T a, T b) => Of.Same(_get(ref a), _get(ref b)); public override void Tell(Quill p, T now, ref T was) => _put(ref was, Of.Tell(p, _get(ref now), _get(ref was))); public override void Hear(ref Eye e, ref T was) => _put(ref was, Of.Hear(ref e, _get(ref was)));
    }
    public static readonly Dictionary<string, long> Spent = new(); public static bool Count;
    sealed class Thing<T> : Wire<T>
    {
        Part<T>[] _p; Part<T>[] P => _p ??= Build(); static readonly bool Struct = typeof(T).IsValueType;
        static Part<T>[] Build() { var l = new List<Part<T>>(); foreach (var f in typeof(T).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) { var c = Rules.GetValueOrDefault(typeof(T).Name + "." + f.Name); if (c == Close.Never || typeof(Delegate).IsAssignableFrom(f.FieldType)) continue; l.Add((Part<T>)Activator.CreateInstance(typeof(Part<,>).MakeGenericType(typeof(T), f.FieldType), f, c)); } return [.. l]; }
        public override bool Same(T a, T b) { if (!Struct) { if (ReferenceEquals(a, b)) return true; if (a == null || b == null) return false; } foreach (var p in P) if (!p.Same(a, b)) return false; return true; }
        public override T Tell(Quill p, T now, T was)
        {
            if (!Struct) { if (now == null) { p.Byte(255); return default; } if (was == null) { p.Byte(254); was = (T)RuntimeHelpers.GetUninitializedObject(typeof(T)); } }
            var l = P; for (var i = 0; i < l.Length; i++) if (!l[i].Same(now, was)) { var n = p.N; p.Byte((byte)(i + 1)); l[i].Tell(p, now, ref was); if (Count) { var k = typeof(T).Name + "." + l[i].Name; Spent[k] = Spent.GetValueOrDefault(k) + p.N - n; } } p.Byte(0); return was;
        }
        public override T Hear(ref Eye e, T was) { var c = e.Byte(); if (c == 255) return default; if (c == 254) { was = (T)RuntimeHelpers.GetUninitializedObject(typeof(T)); c = e.Byte(); } for (; c != 0; c = e.Byte()) P[c - 1].Hear(ref e, ref was); return was; }
    }
}
