using System.Linq.Expressions;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace HowdySim.Sim;

/// <summary>Where the news of the world is written down, byte by byte.</summary>
public sealed class Quill(int room = 1 << 14)
{
    public byte[] B = new byte[room]; public int N;
    void Room(int n) { if (N + n > B.Length) Array.Resize(ref B, Math.Max(B.Length * 2, N + n)); }
    public void Byte(byte v) { if (N == B.Length) Room(1); B[N++] = v; }
    public void Num(ulong v) { Room(10); while (v >= 128) { B[N++] = (byte)(v | 128); v >>= 7; } B[N++] = (byte)v; }
    public void Int(long v) => Num((ulong)(v << 1 ^ v >> 63));
    public void Raw(ReadOnlySpan<byte> s) { Room(s.Length); s.CopyTo(B.AsSpan(N)); N += s.Length; }
    public void Real(float v) { Room(4); Unsafe.WriteUnaligned(ref B[N], v); N += 4; }
    public void Text(string s) { if (s == null) { Num(0); return; } var n = Encoding.UTF8.GetByteCount(s); Num((ulong)n + 1); Room(n); N += Encoding.UTF8.GetBytes(s, B.AsSpan(N)); }
    public ReadOnlySpan<byte> Span => B.AsSpan(0, N);
}

/// <summary>What was read makes no sense: it is cut short, too big, or speaks of things that are not there.</summary>
public sealed class Garbled(string what) : Exception(what);

/// <summary>
/// And read again at the other end. The bytes come from another computer, so nothing is believed: it never reads past the end, and
/// it keeps count of the memory it has been asked to make room for, so that a few bytes cannot demand a gigabyte.
/// </summary>
public ref struct Eye(ReadOnlySpan<byte> b, long room = 48 << 20)
{
    readonly ReadOnlySpan<byte> _b = b; long _room = room; public int N;
    public readonly bool End => N >= _b.Length; public readonly int Left => _b.Length - N;
    static Exception Short() => new Garbled("it ends too early");
    public byte Byte() { if ((uint)N >= (uint)_b.Length) throw Short(); return _b[N++]; }
    public ulong Num() { ulong v = 0; for (var s = 0; s < 70; s += 7) { var x = Byte(); v |= (ulong)(x & 127) << s; if (x < 128) return v; } throw new Garbled("a number without an end"); }
    public long Int() { var v = Num(); return (long)(v >> 1) ^ -(long)(v & 1); }
    /// <summary>A number that may not be larger than this.</summary>
    public int Upto(int most) { var v = Num(); if (v > (ulong)Math.Max(0, most)) throw new Garbled($"{v} where {most} is the most"); return (int)v; }
    /// <summary>How many things follow, when each takes this much memory.</summary>
    public int Many(int size) { var v = Num(); if (v > 1 << 28) throw new Garbled("too many"); Room((long)v * size); return (int)v; }
    public void Room(long bytes) { _room -= bytes; if (_room < 0) throw new Garbled("it asks for too much memory"); }
    public ReadOnlySpan<byte> Raw(int n) { if ((uint)n > (uint)(_b.Length - N)) throw Short(); var s = _b.Slice(N, n); N += n; return s; }
    public float Real() => Unsafe.ReadUnaligned<float>(ref MemoryMarshal.GetReference(Raw(4)));
    public string Text() { var n = Upto(1 << 24); if (n == 0) return null; Room(n * 2L); return Encoding.UTF8.GetString(Raw(n - 1)); }
}

/// <summary>How closely a number has to be told: to the sixty-fourth of a metre, the 256th part of a turn, a sixteenth, a 256th, a clock that both sides let run by themselves, or not at all.</summary>
public enum Close : byte { Exact, Place, Turn, Rough, Fine, Clock, Never }

/// <summary>
/// Tells the difference between a thing as it is and as somebody elsewhere last heard of it. What has been told is noted in the
/// copy, the shadow, so the shadow is always exactly what they have, down to the last bit.
/// </summary>
public abstract class Wire<T>
{
    /// <summary>Near enough the same that nothing need be told.</summary>
    public abstract bool Same(T now, T was);
    /// <summary>Writes what has changed and returns the thing as the reader will have it.</summary>
    public abstract T Tell(Quill p, T now, T was);
    public abstract T Hear(ref Eye e, T was);
    /// <summary>A number that is the same on both sides as long as the thing is.</summary>
    public abstract ulong Sum(T v, ulong h);
    static Wire<T> _of; public static Wire<T> Of => _of ??= (Wire<T>)Loom.Make(typeof(T), Close.Exact);
}

/// <summary>Makes the ways of telling, one for every kind of thing there is in the world, from the fields it has.</summary>
public static class Loom
{
    /// <summary>Which fields need not be told, or not exactly. Names are Type.Field. A field that a save leaves out is only told when it stands in <see cref="Shown"/>.</summary>
    public static readonly Dictionary<string, Close> Rules = new();
    /// <summary>Fields no save keeps but the picture needs.</summary>
    public static readonly HashSet<string> Shown = new();
    /// <summary>What has to be up to date in every tick for things near by. The rest of them follows once a second.</summary>
    public static readonly HashSet<string> Quick = new();
    static Loom()
    {
        void R(Close c, string s) { foreach (var x in s.Split(' ', StringSplitOptions.RemoveEmptyEntries)) Rules[x] = c; } void In(HashSet<string> h, string s) { foreach (var x in s.Split(' ', StringSplitOptions.RemoveEmptyEntries)) h.Add(x); }
        In(Shown, "Person.Gesture Person.GestureAt Person.GestureFor Person.Bubble Person.BubbleUntil Person.Lift Person.ReloadFor Person.ReloadFrom Person.Reloading Person.Bound Person.From Person.Path Person.PathGoal Building.MeshVersion Building.Inner Building.Beasts Harm.When Harm.Version Town.Fed Town.LampFrom Blaze.Hot Blaster.Pushed Biz.Balk Project.Bare");
        In(Quick, "Person.Dir Animal.Dir Vehicle.Dir Person.In Person.Level Person.Pose Person.PoseT Person.Running Person.Riding Person.Driving Person.Weapon Person.Drawn Person.Dead Person.Gone Person.Aflame Person.Cooldown Person.Gesture Person.GestureAt Person.GestureFor Person.Bubble Person.BubbleUntil Person.Lift Person.ReloadFor Person.ReloadFrom Person.Reloading Person.Bound Person.From Person.Path Person.PathGoal Person.Captor Person.Surrender Person.Health");
        In(Quick, "Animal.Dead Animal.Mood Animal.Rider Animal.Barn Vehicle.Speed Vehicle.Driver Vehicle.Gone");
        R(Close.Never, "Person.Rels Person.Knows Person.LastX Person.LastY Person.LastCell Person.TipAt Person.NextThink Person.NextChat PlanStep.T PlanStep.Way PlanStep.Until PlanStep.Dur PlanStep.Text");
        R(Close.Never, "Animal.LastX Animal.LastY Animal.T Animal.TX Animal.TY Animal.Breed Animal.Target Vehicle.LastX Vehicle.LastY Harm.Cells Talk.About Talk.Spare Talk.Past");
        R(Close.Place, "Person.X Person.Y Person.Lift Animal.X Animal.Y Vehicle.X Vehicle.Y Drop.X Drop.Y Train.S Twister.X Twister.Y"); R(Close.Turn, "Person.Dir Animal.Dir Vehicle.Dir Twister.Dir");
        R(Close.Rough, "Person.Health Person.Bleed Person.Food Person.Rest Person.Fun Person.Company Person.Warm Person.Drunk Person.Sick Person.Dry Person.Cloth Person.Surrender Person.Rot Person.Aflame Person.Soaked Person.Junk Person.JunkStone Person.Due Animal.Health Animal.Food Animal.Thirst Animal.Yield Animal.Rot Vehicle.Speed Vehicle.Fuel Vehicle.Junk Vehicle.JunkStone Train.Speed");
        R(Close.Rough, "Building.Condition Building.Smoke Building.Fuel Building.Oil Building.Junk Biz.Progress Biz.Fallen Project.LaborDone Project.Owed Drop.Age Blaze.Heat Blaze.Fuel Blaze.Wet Blaze.Barrel Blaze.Gnaw Blaze.Char Field.Growth Field.Health Field.Water Gang.Heat Biz.Cost Town.PriceLog Town.TipWood Town.TipStone Town.TipFire Town.Owed Sky.DriftX Sky.DriftY");
        R(Close.Fine, "Person.Skill Biz.Mult Biz.Props Biz.ToolWear Sky.Pressure Sky.Humid Sky.Temp Sky.WindX Sky.WindY Sky.Cloud Sky.Rain Sky.Fog Sky.Dust Sky.Storm Sky.Trend Sky.High Sky.Low Sky.HighT Sky.LowT Sky.River Town.Fear Town.Temper Town.Dear Town.Fame Rel.Like Rel.Trust Rel.Fear Rel.Love Rel.Warmed");
        R(Close.Clock, "Person.PoseT Person.Cooldown"); /* bars on the screen of one player, by the name of the field alone, since it lies in the seat */ R(Close.Fine, "BusyT UsingT Breath OffWait Planting Fellow.Wheel"); R(Close.Rough, "Fellow.Breath"); R(Close.Place, "Fellow.LineX Fellow.LineY"); R(Close.Never, "Berth.Mid Berth.Edge Berth.Beside Berth.Stand Berth.From Berth.T Berth.Hurry Berth.Way");
    }
    public static float Per(Close c) => c switch { Close.Place => 64, Close.Rough => 16, Close.Fine => 256, Close.Clock => 32, _ => 0 };

    // ------------------------------------------------------------------ small sums and comparisons, called from the compiled code

    public static ulong Mix(ulong h, ulong v) { h = (h ^ v) * 0x9E3779B97F4A7C15; return h ^ h >> 29; }
    public static ulong Bits(ReadOnlySpan<byte> b, ulong h) { h = Mix(h, (ulong)b.Length); var l = MemoryMarshal.Cast<byte, ulong>(b); foreach (var x in l) h = Mix(h, x); foreach (var x in b[(l.Length * 8)..]) h = Mix(h, x); return h; }
    public static ulong Letters(string s, ulong h) => s == null ? Mix(h, 77) : Bits(MemoryMarshal.AsBytes(s.AsSpan()), h);
    public static bool Far(float now, float was, float half) => !(MathF.Abs(now - was) <= half) && (float.IsFinite(now) || was != 0);
    public static bool Swung(float now, float was) { var d = (now - was) / MathF.Tau; d -= MathF.Round(d); return MathF.Abs(d) > 0.55f / 256; }
    /// <summary>Two clocks that run by themselves on both sides are only set again when one has been turned back, or while it is early enough to matter.</summary>
    public static bool Ticks(float now, float was) => (now < 2 || was < 2) && !(MathF.Abs(now - was) <= 0.12f) && float.IsFinite(now);
    public static long Grid(float v, float per) => float.IsFinite(v) ? (long)MathF.Round(Math.Clamp(v, -1e12f, 1e12f) * per) : 0;

    public static bool Plain(Type t) => t.IsPrimitive || t.IsEnum || t.IsValueType && !t.IsGenericType && t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).All(f => Plain(f.FieldType));
    static int Size(Type t) => t.IsEnum ? Size(Enum.GetUnderlyingType(t)) : t == typeof(bool) || t == typeof(byte) || t == typeof(sbyte) ? 1 : t == typeof(short) || t == typeof(ushort) || t == typeof(char) ? 2 : t == typeof(int) || t == typeof(uint) || t == typeof(float) ? 4 : t.IsPrimitive ? 8 : t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Sum(f => Size(f.FieldType));
    /// <summary>A struct whose bytes are all its own. One with gaps between its fields is told field by field, for nobody knows what lies in the gaps.</summary>
    static bool Solid(Type t) => Plain(t) && !t.IsPrimitive && !t.IsEnum && Size(t) == (int)typeof(Unsafe).GetMethod(nameof(Unsafe.SizeOf)).MakeGenericMethod(t).Invoke(null, null);

    public static object Make(Type t, Close c)
    {
        object New(Type g, params Type[] of) => Activator.CreateInstance(g.MakeGenericType(of));
        if (t == typeof(float) && c is Close.Place or Close.Rough or Close.Fine or Close.Clock && t == typeof(float)) return new Coarse(Per(c)); if (t == typeof(float) && c == Close.Turn) return new Compass(); if (t == typeof(float[]) && Per(c) > 0) return new Net(Per(c)); if (t == typeof(List<PlanStep>)) return new Next(); if (t == typeof(List<Vector2>)) return new Going();
        if (t == typeof(string)) return new Words(); if (t.IsPrimitive && t != typeof(float) && t != typeof(double) || t.IsEnum) return New(typeof(Whole<>), t); if (t.IsPrimitive || t.IsValueType && !t.IsGenericType && Solid(t)) return New(typeof(Blob<>), t);
        if (t.IsArray) { if (t.GetArrayRank() > 1) throw new NotSupportedException("no way to tell " + t); var of = t.GetElementType(); if (Per(c) > 0 && of == typeof(float[])) return new Nets(Per(c)); return New(Plain(of) && (of.IsPrimitive || of.IsEnum || Solid(of)) ? typeof(Row<>) : typeof(Rank<>), of); }
        if (Nullable.GetUnderlyingType(t) is { } u) return New(typeof(Maybe<>), u);
        for (var b = t; b != null; b = b.BaseType) if (b.IsGenericType) { var g = b.GetGenericTypeDefinition(); if (g == typeof(List<>)) return New(typeof(Rolls<,>), t, b.GetGenericArguments()[0]); if (g == typeof(Dictionary<,>)) return New(typeof(Pages<,>), b.GetGenericArguments()); if (g == typeof(HashSet<>)) return New(typeof(Heap<>), b.GetGenericArguments()); }
        if (t.IsValueType || t.IsClass && !t.IsAbstract && !typeof(Delegate).IsAssignableFrom(t) && t != typeof(object)) return New(typeof(Thing<>), t); throw new NotSupportedException("no way to tell " + t);
    }

    /// <summary>The fields of a kind of thing that are told, always in the same order.</summary>
    public static List<(FieldInfo f, Close c)> Parts(Type t)
    {
        var l = Twin.Parts(t).ToList(); foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) if (Shown.Contains(t.Name + "." + f.Name) && !l.Contains(f)) l.Add(f); if (t.IsValueType) l = [.. t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)];
        return [.. l.Select(f => (f, c: Rules.GetValueOrDefault(t.Name + "." + f.Name))).Where(q => q.c != Close.Never && !typeof(Delegate).IsAssignableFrom(q.f.FieldType)).OrderBy(q => q.f.Name, StringComparer.Ordinal)];
    }

    /// <summary>A number for the build: both sides have to tell the same fields of the same things in the same way, or they would misunderstand each other.</summary>
    public static ulong Schema => _schema != 0 ? _schema : _schema = Mix(Survey(), Hands.Schema); static ulong _schema;
    static ulong Survey()
    {
        var h = 0x5EEDul; var done = new HashSet<Type>(); void See(Type t)
        {
            if (!done.Add(t)) return; h = Letters(t.Name, h); if (t.IsEnum) { h = Letters(string.Join(",", Enum.GetNames(t)), h); return; } if (t.IsPrimitive || t == typeof(string)) return; if (t.IsArray) { See(t.GetElementType()); return; } if (t.IsGenericType || t.BaseType is { IsGenericType: true }) { foreach (var g in (t.IsGenericType ? t : t.BaseType).GetGenericArguments()) See(g); return; }
            /* made here and now, so that a field nobody knows how to tell is found when the program starts and not in the middle of a game */ typeof(Wire<>).MakeGenericType(t).GetProperty("Of").GetValue(null); foreach (var (f, c) in Parts(t)) { h = Mix(Letters(f.Name, h), (ulong)c); if (Quick.Contains(t.Name + "." + f.Name)) h = Mix(h, 5); See(f.FieldType); }
        }
        foreach (var t in World.Told()) { h = Letters(t.name, h); See(t.of); } return Mix(Mix(h, Goods.N), World.Speech);
    }

    // ------------------------------------------------------------------ numbers, words and lists of them

    sealed class Whole<E> : Wire<E> where E : unmanaged
    {
        static readonly bool Yes = typeof(E) == typeof(bool);
        static long L(E v) => Unsafe.SizeOf<E>() switch { 1 => Unsafe.As<E, byte>(ref v), 2 => Unsafe.As<E, short>(ref v), 4 => Unsafe.As<E, int>(ref v), _ => Unsafe.As<E, long>(ref v) };
        static E V(long l) { E v = default; if (Yes) l = l != 0 ? 1 : 0; switch (Unsafe.SizeOf<E>()) { case 1: Unsafe.As<E, byte>(ref v) = (byte)l; break; case 2: Unsafe.As<E, short>(ref v) = (short)l; break; case 4: Unsafe.As<E, int>(ref v) = (int)l; break; default: Unsafe.As<E, long>(ref v) = l; break; } return v; }
        public override bool Same(E a, E b) => L(a) == L(b); public override E Tell(Quill p, E now, E was) { p.Int(L(now)); return now; } public override E Hear(ref Eye e, E was) => V(e.Int()); public override ulong Sum(E v, ulong h) => Mix(h, (ulong)L(v));
    }
    sealed class Blob<E> : Wire<E> where E : struct
    {
        static ReadOnlySpan<byte> S(ref E v) => MemoryMarshal.CreateReadOnlySpan(ref Unsafe.As<E, byte>(ref v), Unsafe.SizeOf<E>());
        public override bool Same(E a, E b) => S(ref a).SequenceEqual(S(ref b)); public override E Tell(Quill p, E now, E was) { p.Raw(S(ref now)); return now; } public override E Hear(ref Eye e, E was) => Unsafe.ReadUnaligned<E>(ref MemoryMarshal.GetReference(e.Raw(Unsafe.SizeOf<E>()))); public override ulong Sum(E v, ulong h) => Bits(S(ref v), h);
    }
    sealed class Coarse(float per) : Wire<float>
    {
        readonly float _half = 0.55f / per; public override bool Same(float a, float b) => !Far(a, b, _half);
        public override float Tell(Quill p, float now, float was) { var q = Grid(now, per); p.Int(q - Grid(was, per)); return q / per; } public override float Hear(ref Eye e, float was) => (Grid(was, per) + e.Int()) / per; public override ulong Sum(float v, ulong h) => Mix(h, BitConverter.SingleToUInt32Bits(v));
    }
    sealed class Compass : Wire<float>
    {
        static byte Q(float v) => (byte)(int)MathF.Round(v / MathF.Tau * 256); static float V(byte b) => (sbyte)b / 256f * MathF.Tau; public override bool Same(float a, float b) => !Swung(a, b); public override float Tell(Quill p, float now, float was) { p.Byte(Q(now)); return V(Q(now)); } public override float Hear(ref Eye e, float was) => V(e.Byte()); public override ulong Sum(float v, ulong h) => Mix(h, BitConverter.SingleToUInt32Bits(v));
    }
    sealed class Words : Wire<string> { public override bool Same(string a, string b) => ReferenceEquals(a, b) || a == b; public override string Tell(Quill p, string now, string was) { p.Text(now); return now; } public override string Hear(ref Eye e, string was) => e.Text(); public override ulong Sum(string v, ulong h) => Letters(v, h); }
    sealed class Maybe<E> : Wire<E?> where E : struct
    {
        public override bool Same(E? a, E? b) => a.HasValue == b.HasValue && (!a.HasValue || Wire<E>.Of.Same(a.Value, b.Value)); public override E? Tell(Quill p, E? now, E? was) { p.Byte(now.HasValue ? (byte)1 : (byte)0); return now.HasValue ? Wire<E>.Of.Tell(p, now.Value, was.GetValueOrDefault()) : null; } public override E? Hear(ref Eye e, E? was) => e.Byte() == 0 ? null : Wire<E>.Of.Hear(ref e, was.GetValueOrDefault()); public override ulong Sum(E? v, ulong h) => v.HasValue ? Wire<E>.Of.Sum(v.Value, h) : Mix(h, 3);
    }
    /// <summary>An array of plain numbers. What is still the same is skipped as fast as memory can be read.</summary>
    sealed class Row<E> : Wire<E[]> where E : unmanaged
    {
        static Span<byte> S(E[] a) => MemoryMarshal.AsBytes(a.AsSpan());
        public override bool Same(E[] a, E[] b) => ReferenceEquals(a, b) || a != null && b != null && a.Length == b.Length && S(a).SequenceEqual(S(b));
        public override E[] Tell(Quill p, E[] now, E[] was)
        {
            if (now == null) { p.Num(0); return null; } p.Num((ulong)now.Length + 1); var o = was != null && was.Length == now.Length ? was : new E[now.Length]; var w = Wire<E>.Of; var last = -1; var i = 0; var size = Unsafe.SizeOf<E>();
            while (true) { i += S(now)[(i * size)..].CommonPrefixLength(S(o)[(i * size)..]) / size; if (i >= now.Length) break; p.Num((ulong)(i - last)); last = i; o[i] = w.Tell(p, now[i], o[i]); i++; } p.Num(0); return o;
        }
        public override E[] Hear(ref Eye e, E[] was) { var n = e.Many(Unsafe.SizeOf<E>()); if (n == 0) return null; n--; var o = was != null && was.Length == n ? was : new E[n]; long i = -1; while (true) { var s = e.Upto(n); if (s == 0) return o; if ((i += s) >= n) throw new Garbled("past the end of a row"); o[i] = Wire<E>.Of.Hear(ref e, o[i]); } }
        public override ulong Sum(E[] v, ulong h) => v == null ? Mix(h, 9) : Bits(S(v), h);
    }
    /// <summary>An array of measures that need not be exact.</summary>
    sealed class Net(float per) : Wire<float[]>
    {
        readonly float _half = 0.55f / per; int Next(float[] a, float[] b, int i)
        {
            if (Vector.IsHardwareAccelerated) { var h = new Vector<float>(_half); for (var n = Vector<float>.Count; i + n <= a.Length; i += n) if (!Vector.LessThanOrEqualAll(Vector.Abs(new Vector<float>(a, i) - new Vector<float>(b, i)), h)) break; } for (; i < a.Length; i++) if (Far(a[i], b[i], _half)) return i; return a.Length;
        }
        public override bool Same(float[] a, float[] b) => ReferenceEquals(a, b) || a != null && b != null && a.Length == b.Length && Next(a, b, 0) == a.Length;
        public override float[] Tell(Quill p, float[] now, float[] was) { if (now == null) { p.Num(0); return null; } p.Num((ulong)now.Length + 1); var o = was != null && was.Length == now.Length ? was : new float[now.Length]; var last = -1; for (var i = Next(now, o, 0); i < now.Length; i = Next(now, o, i + 1)) { p.Num((ulong)(i - last)); last = i; var q = Grid(now[i], per); p.Int(q - Grid(o[i], per)); o[i] = q / per; } p.Num(0); return o; }
        public override float[] Hear(ref Eye e, float[] was) { var n = e.Many(4); if (n == 0) return null; n--; var o = was != null && was.Length == n ? was : new float[n]; long i = -1; while (true) { var s = e.Upto(n); if (s == 0) return o; if ((i += s) >= n) throw new Garbled("past the end of a net"); o[i] = (Grid(o[i], per) + e.Int()) / per; } }
        public override ulong Sum(float[] v, ulong h) => v == null ? Mix(h, 9) : Bits(MemoryMarshal.AsBytes(v.AsSpan()), h);
    }
    sealed class Nets(float per) : Rank<float[]> { readonly Wire<float[]> _of = new Net(per); protected override Wire<float[]> Each => _of; }
    class Rank<E> : Wire<E[]>
    {
        protected virtual Wire<E> Each => Wire<E>.Of;
        public override bool Same(E[] a, E[] b) { if (ReferenceEquals(a, b)) return true; if (a == null || b == null || a.Length != b.Length) return false; var w = Each; for (var i = 0; i < a.Length; i++) if (!w.Same(a[i], b[i])) return false; return true; }
        public override E[] Tell(Quill p, E[] now, E[] was) { if (now == null) { p.Num(0); return null; } p.Num((ulong)now.Length + 1); var o = was != null && was.Length == now.Length ? was : new E[now.Length]; var w = Each; var last = -1; for (var i = 0; i < now.Length; i++) if (!w.Same(now[i], o[i])) { p.Num((ulong)(i - last)); last = i; o[i] = w.Tell(p, now[i], o[i]); } p.Num(0); return o; }
        public override E[] Hear(ref Eye e, E[] was) { var n = e.Many(16); if (n == 0) return null; n--; var o = was != null && was.Length == n ? was : new E[n]; long i = -1; while (true) { var s = e.Upto(n); if (s == 0) return o; if ((i += s) >= n) throw new Garbled("past the end of an array"); o[i] = Each.Hear(ref e, o[i]); } }
        public override ulong Sum(E[] v, ulong h) { if (v == null) return Mix(h, 9); h = Mix(h, (ulong)v.Length); foreach (var x in v) h = Each.Sum(x, h); return h; }
    }
    sealed class Rolls<L, E> : Wire<L> where L : List<E>, new()
    {
        public override bool Same(L a, L b) { if (ReferenceEquals(a, b)) return true; if (a == null || b == null || a.Count != b.Count) return false; var w = Wire<E>.Of; for (var i = 0; i < a.Count; i++) if (!w.Same(a[i], b[i])) return false; return true; }
        public override L Tell(Quill p, L now, L was) { if (now == null) { p.Num(0); return null; } p.Num((ulong)now.Count + 1); var o = Sized(was, now.Count); var w = Wire<E>.Of; var last = -1; for (var i = 0; i < now.Count; i++) if (!w.Same(now[i], o[i])) { p.Num((ulong)(i - last)); last = i; o[i] = w.Tell(p, now[i], o[i]); } p.Num(0); return o; }
        public override L Hear(ref Eye e, L was) { var n = e.Many(16); if (n == 0) return null; n--; var o = Sized(was, n); long i = -1; while (true) { var s = e.Upto(n); if (s == 0) return o; if ((i += s) >= n) throw new Garbled("past the end of a list"); o[(int)i] = Wire<E>.Of.Hear(ref e, o[(int)i]); } }
        static L Sized(L o, int n) { o ??= new L(); var had = o.Count; CollectionsMarshal.SetCount(o, n); if (n > had) CollectionsMarshal.AsSpan(o)[had..].Clear(); return o; }
        public override ulong Sum(L v, ulong h) { if (v == null) return Mix(h, 9); h = Mix(h, (ulong)v.Count); var w = Wire<E>.Of; for (var i = 0; i < v.Count; i++) h = w.Sum(v[i], h); return h; }
    }
    sealed class Pages<K, V> : Wire<Dictionary<K, V>>
    {
        public override bool Same(Dictionary<K, V> a, Dictionary<K, V> b) { if (ReferenceEquals(a, b)) return true; if (a == null || b == null || a.Count != b.Count) return false; foreach (var (k, v) in a) if (!b.TryGetValue(k, out var o) || !Wire<V>.Of.Same(v, o)) return false; return true; }
        public override Dictionary<K, V> Tell(Quill p, Dictionary<K, V> now, Dictionary<K, V> was)
        {
            if (now == null) { p.Byte(0); return null; } p.Byte(1); var o = was ?? new(); foreach (var k in o.Keys.ToList()) if (!now.ContainsKey(k)) { p.Byte(1); Wire<K>.Of.Tell(p, k, default); o.Remove(k); }
            foreach (var (k, v) in now) { var had = o.TryGetValue(k, out var q); if (had && Wire<V>.Of.Same(v, q)) continue; p.Byte(2); Wire<K>.Of.Tell(p, k, default); o[k] = Wire<V>.Of.Tell(p, v, q); } p.Byte(0); return o;
        }
        public override Dictionary<K, V> Hear(ref Eye e, Dictionary<K, V> was) { if (e.Byte() == 0) return null; var o = was ?? new(); while (true) { var c = e.Byte(); if (c == 0) return o; e.Room(48); var k = Wire<K>.Of.Hear(ref e, default); if (k == null) throw new Garbled("a page without a name"); if (c == 1) o.Remove(k); else o[k] = Wire<V>.Of.Hear(ref e, o.GetValueOrDefault(k)); } }
        public override ulong Sum(Dictionary<K, V> v, ulong h) { if (v == null) return Mix(h, 9); ulong all = 0; foreach (var (k, x) in v) all += Wire<V>.Of.Sum(x, Wire<K>.Of.Sum(k, 1)); return Mix(h, all); }
    }
    sealed class Heap<E> : Wire<HashSet<E>>
    {
        public override bool Same(HashSet<E> a, HashSet<E> b) => ReferenceEquals(a, b) || a != null && b != null && a.SetEquals(b);
        public override HashSet<E> Tell(Quill p, HashSet<E> now, HashSet<E> was) { if (now == null) { p.Num(0); return null; } p.Num((ulong)now.Count + 1); foreach (var x in now) Wire<E>.Of.Tell(p, x, default); return new(now); }
        public override HashSet<E> Hear(ref Eye e, HashSet<E> was) { var n = e.Many(32); if (n == 0) return null; var o = new HashSet<E>(); while (--n > 0) o.Add(Wire<E>.Of.Hear(ref e, default)); return o; }
        public override ulong Sum(HashSet<E> v, ulong h) { if (v == null) return Mix(h, 9); ulong all = 0; foreach (var x in v) all += Wire<E>.Of.Sum(x, 1); return Mix(h, all); }
    }
    /// <summary>Of all that somebody means to do, a guest only needs to know what they are at now.</summary>
    sealed class Next : Wire<List<PlanStep>>
    {
        static PlanStep First(List<PlanStep> l) => l is { Count: > 0 } ? l[0] : null; static List<PlanStep> With(List<PlanStep> l, PlanStep s) { l ??= new(1); l.Clear(); if (s != null) l.Add(s); return l; }
        public override bool Same(List<PlanStep> a, List<PlanStep> b) => Wire<PlanStep>.Of.Same(First(a), First(b)); public override List<PlanStep> Tell(Quill p, List<PlanStep> now, List<PlanStep> was) => With(was, Wire<PlanStep>.Of.Tell(p, First(now), First(was)));
        public override List<PlanStep> Hear(ref Eye e, List<PlanStep> was) => With(was, Wire<PlanStep>.Of.Hear(ref e, First(was))); public override ulong Sum(List<PlanStep> v, ulong h) => Wire<PlanStep>.Of.Sum(First(v), h);
    }
    /// <summary>A way somebody walks is not told, only that they are on one: doors open for those who are.</summary>
    sealed class Going : Wire<List<Vector2>>
    {
        public override bool Same(List<Vector2> a, List<Vector2> b) => a == null == (b == null); public override List<Vector2> Tell(Quill p, List<Vector2> now, List<Vector2> was) { p.Byte(now == null ? (byte)0 : (byte)1); return now == null ? null : was ?? []; } public override List<Vector2> Hear(ref Eye e, List<Vector2> was) => e.Byte() == 0 ? null : was ?? []; public override ulong Sum(List<Vector2> v, ulong h) => Mix(h, v == null ? 0ul : 1);
    }

    // ------------------------------------------------------------------ things with fields

    /// <summary>One field of a thing or of the world, for the reading side, where speed matters less.</summary>
    public abstract class Part<T> { public string Name; public FieldInfo F; public abstract void Hear(ref Eye e, ref T was); public abstract bool Same(T a, T b); }
    delegate V Get<T, V>(ref T t); delegate void Put<T, V>(ref T t, V v);
    sealed class Part<T, V> : Part<T>
    {
        readonly Get<T, V> _get; readonly Put<T, V> _put; readonly Wire<V> _of;
        public Part(FieldInfo f, Wire<V> of)
        {
            F = f; Name = f.Name; _of = of; var t = Expression.Parameter(typeof(T).MakeByRefType(), "t"); var v = Expression.Parameter(typeof(V), "v"); _get = Expression.Lambda<Get<T, V>>(Expression.Field(t, f), t).Compile();
            _put = f.IsInitOnly ? (ref T x, V y) => { if (y is { } && !typeof(V).IsValueType && ReferenceEquals(f.GetValue(x), y)) return; object o = x; f.SetValue(o, y); x = (T)o; } : Expression.Lambda<Put<T, V>>(Expression.Assign(Expression.Field(t, f), v), t, v).Compile();
        }
        public override void Hear(ref Eye e, ref T was) => _put(ref was, _of.Hear(ref e, _get(ref was))); public override bool Same(T a, T b) => _of.Same(_get(ref a), _get(ref b));
    }
    /// <summary>Sets a field that is meant never to be set again, when a list has to be put into a thing that was just made.</summary>
    public static void Force(object o, object v, FieldInfo f) { if (!ReferenceEquals(f.GetValue(o), v)) f.SetValue(o, v); }

    /// <summary>
    /// A thing with fields. On the wire: the number of a field and its difference, again and again, then nought. 255 stands for nothing
    /// at all, 254 for a new thing, 253 for "forget what you had", 250 and 251 for a step with and without a turn, which is what most of the talk is about.
    /// The comparing is compiled to one long function for each kind, for the host does it for thousands of them in every tick.
    /// </summary>
    public sealed class Thing<T> : Wire<T>
    {
        delegate T Telling(Quill p, T now, T was, bool quick); static readonly bool Struct = typeof(T).IsValueType;
        readonly Telling _tell; readonly Func<T, T, bool> _same; readonly Func<T, ulong, ulong> _sum; readonly Part<T>[] _p; readonly Part<T> _x, _y, _dir; readonly Action<T, T> _over; readonly Func<T> _new;
        /// <summary>How many bytes each field has cost, when anybody wants to know.</summary>
        public static long[] Spent;
        public Thing() : this(false) { }
        /// <param name="own">For the player's own body: what is rough for others is told finely, for the bars on the screen show it.</param>
        public Thing(bool own)
        {
            var t = typeof(T); var parts = Parts(t); if (parts.Count > 249) throw new NotSupportedException(t + " has too many fields"); _p = new Part<T>[parts.Count]; var p = Expression.Parameter(typeof(Quill), "p"); var now = Expression.Parameter(t, "now"); var was = Expression.Parameter(t, "was"); var quick = Expression.Parameter(typeof(bool), "quick"); var h = Expression.Parameter(typeof(ulong), "h"); var to = Expression.Parameter(t, "to"); var from = Expression.Parameter(t, "from");
            List<Expression> first = [], later = [], same = [], sum = [], over = []; var byteOf = typeof(Quill).GetMethod(nameof(Quill.Byte)); Expression differs = Expression.Constant(false); Expression dx = null, dy = null, dd = null; int ix = -1, iy = -1, id = -1; var tells = new Expression[parts.Count];
            for (var i = 0; i < parts.Count; i++)
            {
                var (f, c) = parts[i]; if (own && c == Close.Rough) c = Close.Fine; var v = f.FieldType; var of = c == Close.Exact ? typeof(Wire<>).MakeGenericType(v).GetProperty("Of").GetValue(null) : Loom.Make(v, c); var wire = Expression.Constant(of, typeof(Wire<>).MakeGenericType(v)); _p[i] = (Part<T>)Activator.CreateInstance(typeof(Part<,>).MakeGenericType(t, v), f, of); Expression a = Expression.Field(now, f), b = Expression.Field(was, f);
                var d = Differs(a, b, c, wire); var tell = Expression.Call(wire, wire.Type.GetMethod("Tell"), p, a, b); Expression set = f.IsInitOnly ? Struct ? throw new NotSupportedException(t + " is read-only") : Expression.Call(typeof(Loom).GetMethod(nameof(Force)), was, Expression.Convert(tell, typeof(object)), Expression.Constant(f)) : Expression.Assign(b, tell); tells[i] = set;
                var part = Expression.IfThen(d, Expression.Block(Expression.Call(p, byteOf, Expression.Constant((byte)(i + 1))), set, Expression.Call(typeof(Thing<T>).GetMethod(nameof(Count)), p, Expression.Constant(i)))); (Quick.Contains(t.Name + "." + f.Name) ? first : later).Add(part); same.Add(d); sum.Add(Expression.Assign(h, Summed(Expression.Field(now, f), h, wire))); if (!Struct) over.Add(f.IsInitOnly ? Expression.Call(typeof(Loom).GetMethod(nameof(Force)), to, Expression.Convert(Expression.Field(from, f), typeof(object)), Expression.Constant(f)) : Expression.Assign(Expression.Field(to, f), Expression.Field(from, f)));
                if (f.Name == "X" && c == Close.Place) { ix = i; dx = d; _x = _p[i]; } if (f.Name == "Y" && c == Close.Place) { iy = i; dy = d; _y = _p[i]; } if (f.Name == "Dir" && c == Close.Turn) { id = i; dd = d; _dir = _p[i]; }
            }
            if (ix >= 0 && iy >= 0 && id >= 0) first.Insert(0, Expression.IfThen(Expression.OrElse(dx, dy), Expression.IfThenElse(dd, Expression.Block(Expression.Call(p, byteOf, Expression.Constant((byte)250)), tells[ix], tells[iy], tells[id]), Expression.Block(Expression.Call(p, byteOf, Expression.Constant((byte)251)), tells[ix], tells[iy]))));
            _tell = Expression.Lambda<Telling>(Expression.Block(t, [.. first, Expression.IfThen(Expression.Not(quick), Expression.Block([.. later, Expression.Empty()])), was]), p, now, was, quick).Compile(); foreach (var d in same) differs = Expression.OrElse(differs, d);
            _same = Expression.Lambda<Func<T, T, bool>>(Expression.Not(differs), now, was).Compile(); _sum = Expression.Lambda<Func<T, ulong, ulong>>(Expression.Block(typeof(ulong), [.. sum, h]), now, h).Compile(); if (!Struct) { _over = Expression.Lambda<Action<T, T>>(Expression.Block([.. over, Expression.Empty()]), to, from).Compile(); _new = t.GetConstructor(Type.EmptyTypes) != null ? Expression.Lambda<Func<T>>(Expression.New(t)).Compile() : () => (T)RuntimeHelpers.GetUninitializedObject(typeof(T)); }
        }
        static Expression Differs(Expression a, Expression b, Close c, Expression wire)
        {
            var t = a.Type; Expression Is(string how, params Expression[] of) => Expression.Call(typeof(Loom).GetMethod(how), of); if (t == typeof(float)) return c == Close.Turn ? Is(nameof(Swung), a, b) : c == Close.Clock ? Is(nameof(Ticks), a, b) : Per(c) > 0 ? Is(nameof(Far), a, b, Expression.Constant(0.55f / Per(c))) : Expression.NotEqual(Expression.Call(typeof(BitConverter).GetMethod(nameof(BitConverter.SingleToInt32Bits)), a), Expression.Call(typeof(BitConverter).GetMethod(nameof(BitConverter.SingleToInt32Bits)), b));
            if (t == typeof(double)) return Expression.NotEqual(Expression.Call(typeof(BitConverter).GetMethod(nameof(BitConverter.DoubleToInt64Bits)), a), Expression.Call(typeof(BitConverter).GetMethod(nameof(BitConverter.DoubleToInt64Bits)), b)); if (t.IsPrimitive || t.IsEnum) return Expression.NotEqual(a, b); return Expression.Not(Expression.Call(wire, wire.Type.GetMethod("Same"), a, b));
        }
        static Expression Summed(Expression a, Expression h, Expression wire) => a.Type.IsEnum || a.Type == typeof(int) || a.Type == typeof(byte) || a.Type == typeof(long) ? Expression.Call(typeof(Loom).GetMethod(nameof(Mix)), h, Expression.Convert(a.Type.IsEnum ? Expression.Convert(a, Enum.GetUnderlyingType(a.Type)) : a, typeof(ulong))) : Expression.Call(wire, wire.Type.GetMethod("Sum"), a, h);
        public static void Count(Quill p, int i) { if (Spent != null) { Spent[i] += p.N - _at; _at = p.N; } } static int _at; public static void From(Quill p) => _at = p.N; public string NameOf(int i) => _p[i].Name; public int Fields => _p.Length; /// <summary>The names of the fields in which two things differ.</summary>
        public string Differ(T a, T b) => a == null || b == null ? "all" : string.Join(" ", _p.Where(p => !p.Same(a, b)).Select(p => p.Name));
        public T New() => Struct ? default : _new();
        public override bool Same(T a, T b) { if (!Struct) { if (ReferenceEquals(a, b)) return true; if (a == null || b == null) return false; } return _same(a, b); }
        public override T Tell(Quill p, T now, T was)
        {
            if (!Struct) { if (now == null) { p.Byte(255); return default; } if (was == null) { p.Byte(254); was = _new(); } } was = _tell(p, now, was, false); p.Byte(0); return was;
        }
        /// <summary>Tells a thing that is there on both sides, all of it or only what must never be late. Writes nothing at all when there is nothing to tell, and says whether there was.</summary>
        public bool Tell(Quill p, T now, T was, bool quick) { var n = p.N; _tell(p, now, was, quick); if (p.N == n) return false; p.Byte(0); return true; }
        /// <summary>Tells all of a thing to somebody whose own copy has gone wrong. The shadow starts afresh.</summary>
        public T Again(Quill p, T now) { if (now == null) { p.Byte(255); return default; } p.Byte(253); var was = _new(); _tell(p, now, was, false); p.Byte(0); return was; }
        public override T Hear(ref Eye e, T was)
        {
            var c = e.Byte(); if (c == 255 && !Struct) return default; if (c == 254 && !Struct) { e.Room(400); was = _new(); c = e.Byte(); }
            else if (c == 253 && !Struct) { e.Room(400); var o = _new(); for (c = e.Byte(); c != 0; c = e.Byte()) One(ref e, ref o, c); if (was == null) return o; _over(was, o); return was; }
            if (!Struct && was == null) throw new Garbled("news of a " + typeof(T).Name + " that is not there"); for (; c != 0; c = e.Byte()) One(ref e, ref was, c); return was;
        }
        void One(ref Eye e, ref T was, byte c) { if (c is 250 or 251 && _dir != null) { _x.Hear(ref e, ref was); _y.Hear(ref e, ref was); if (c == 250) _dir.Hear(ref e, ref was); } else if (c - 1 < _p.Length) _p[c - 1].Hear(ref e, ref was); else throw new Garbled($"a {typeof(T).Name} has no field {c}"); }
        /// <summary>Copies what is told from one to the other and leaves the rest alone.</summary>
        public void Over(T to, T from) => _over(to, from);
        public override ulong Sum(T v, ulong h) => !Struct && v == null ? Mix(h, 11) : _sum(v, h);
    }

    // ------------------------------------------------------------------ one field of the world itself

    /// <summary>Something the world, or a player, has one of: the sky, the news, a list too short to be worth a book of its own.</summary>
    public abstract class Matter
    {
        public string Name; public Type Of;
        /// <summary>Tells the difference, if there is any; the shadow is kept by the caller.</summary>
        public abstract bool Tell(Quill p, object now, ref object was); public abstract void Hear(ref Eye e, object w); /// <summary>Empties it, so that a new mirror and an empty shadow begin alike.</summary>
        public abstract void Clear(object w); public abstract ulong SumOf(object w); public abstract ulong Sum(object was);
        public static Matter Make(FieldInfo f, Close c = Close.Exact) { var m = (Matter)Activator.CreateInstance(typeof(Matter<>).MakeGenericType(f.FieldType), f, c); m.Name = f.Name; m.Of = f.FieldType; return m; }
    }
    sealed class Matter<V> : Matter
    {
        readonly Func<object, V> _get; readonly Action<object, V> _put; readonly Wire<V> _of; readonly FieldInfo _f; sealed class Box { public V Is; }
        public Matter(FieldInfo f, Close c)
        {
            _f = f; _of = (Wire<V>)Loom.Make(typeof(V), c); var w = Expression.Parameter(typeof(object), "w"); var v = Expression.Parameter(typeof(V), "v"); var slot = Expression.Field(Expression.Convert(w, f.DeclaringType), f); _get = Expression.Lambda<Func<object, V>>(slot, w).Compile(); _put = f.IsInitOnly ? (x, y) => Force(x, y, f) : Expression.Lambda<Action<object, V>>(Expression.Assign(slot, v), w, v).Compile();
        }
        public override bool Tell(Quill p, object now, ref object was) { var b = (Box)(was ??= new Box()); var v = _get(now); if (_of.Same(v, b.Is)) return false; b.Is = _of.Tell(p, v, b.Is); return true; }
        public override void Hear(ref Eye e, object w) => _put(w, _of.Hear(ref e, _get(w))); public override void Clear(object w) => _f.SetValue(w, default(V)); public override ulong SumOf(object w) => _of.Sum(_get(w), 1); public override ulong Sum(object was) => was == null ? _of.Sum(default, 1) : _of.Sum(((Box)was).Is, 1);
    }
}
