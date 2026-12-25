using System.Buffers;
using System.Collections.Concurrent;
using System.IO.Compression;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HowdySim.Sim;

/// <summary>What became of a message from the host.</summary>
public enum Heard : byte
{
    /// <summary>Taken in.</summary>
    Fine,
    /// <summary>It was no message at all, or not the next one. Nothing has been touched.</summary>
    Refused,
    /// <summary>It looked right and made no sense half-way through. The mirror can no longer be trusted: join again.</summary>
    Torn
}

/// <summary>The ground on the wire: only what differs, one layer of the ground after the other, since like packs well with like.</summary>
public static class Turf
{
    public const int N = Patch.N * Patch.N, Layers = 9;
    static byte Get(in Cell c, int k) => k switch { 1 => c.Ground, 2 => c.Wear, 3 => c.Paving, 4 => c.Block, 5 => c.WaterD, 6 => c.Scorch, 7 => c.Lit, _ => c.Spare };
    static void Set(ref Cell c, int k, byte v) { switch (k) { case 1: c.Ground = v; break; case 2: c.Wear = v; break; case 3: c.Paving = v; break; case 4: c.Block = v; break; case 5: c.WaterD = v; break; case 6: c.Scorch = v; break; case 7: c.Lit = v; break; default: c.Spare = v; break; } }
    static ReadOnlySpan<uint> Words(ReadOnlySpan<Cell> c) => MemoryMarshal.Cast<Cell, uint>(c);
    public static bool Same(ReadOnlySpan<Cell> a, ReadOnlySpan<Cell> b) => MemoryMarshal.AsBytes(a).SequenceEqual(MemoryMarshal.AsBytes(b));
    /// <summary>Writes how the ground is now to somebody who has it as it was. Without a "was" everything is told.</summary>
    public static void Tell(Quill p, ReadOnlySpan<Cell> now, ReadOnlySpan<Cell> was)
    {
        Span<short> at = stackalloc short[N]; var n = 0; var mask = 0; if (was.IsEmpty) { for (var i = 0; i < N; i++) at[n++] = (short)i; mask = (1 << Layers) - 1; }
        else { var a = Words(now); var b = Words(was); for (var i = 0; i < N; i++) { uint x = a[i * 3] ^ b[i * 3], y = a[i * 3 + 1] ^ b[i * 3 + 1], z = a[i * 3 + 2] ^ b[i * 3 + 2]; if ((x | y | z) == 0) continue; at[n++] = (short)i; if (x != 0) mask |= 1; for (var k = 0; k < 4; k++) { if ((y >> k * 8 & 255) != 0) mask |= 2 << k; if ((z >> k * 8 & 255) != 0) mask |= 32 << k; } } }
        p.Num((ulong)mask); for (var k = 0; k < Layers; k++)
        {
            if ((mask >> k & 1) == 0) continue; var end = 0; var i = 0; while (i < n)
            {
                bool Differs(ReadOnlySpan<Cell> now, ReadOnlySpan<Cell> was, int c) => was.IsEmpty || (k == 0 ? BitConverter.SingleToInt32Bits(now[c].H) != BitConverter.SingleToInt32Bits(was[c].H) : Get(now[c], k) != Get(was[c], k));
                if (!Differs(now, was, at[i])) { i++; continue; } var from = i; do i++; while (i < n && at[i] == at[i - 1] + 1 && Differs(now, was, at[i])); p.Num((ulong)(at[from] - end)); p.Num((ulong)(i - from)); for (var q = from; q < i; q++) if (k == 0) p.Real(now[at[q]].H); else p.Byte(Get(now[at[q]], k)); end = at[i - 1] + 1;
            }
            p.Num(0); p.Num(0);
        }
    }
    public static void Hear(ref Eye e, Span<Cell> c)
    {
        var mask = e.Upto((1 << Layers) - 1); for (var k = 0; k < Layers; k++) if ((mask >> k & 1) != 0) for (var at = 0; ;) { at += e.Upto(N); var n = e.Upto(N); if (n == 0) break; if (at + n > N) throw new Garbled("ground beyond the edge of a patch"); for (var i = 0; i < n; i++, at++) if (k == 0) { var h = e.Real(); c[at].H = float.IsFinite(h) ? h : throw new Garbled("ground without a height"); } else Set(ref c[at], k, e.Byte()); }
    }
    /// <summary>A number for what matters from afar: heights, roads, walls, water and black ground, but not how much the grass is trodden.</summary>
    public static ulong Gist(ReadOnlySpan<Cell> c) { var w = Words(c); ulong h = 7; for (var i = 0; i < w.Length; i += 3) h = Loom.Mix(h, (ulong)w[i] << 32 | (w[i + 1] & 0xFFFF00FF) ^ (w[i + 2] & 0xC0FF) * 0x10001); return h; }
    public static void Read(Patch p, Span<byte> to) { for (var i = 0; i < 16; i++) { ref var d = ref p.W[i]; to[i] = Q(d.Grass); to[16 + i] = Q(d.Moist); to[32 + i] = Q(d.Snow); to[48 + i] = Q(d.Fertile); to[64 + i] = Q(p.Pool[i]); } static byte Q(float v) => (byte)(Math.Clamp(v, 0, 1) * 250 + 0.5f); }
    public static void Write(Patch p, ReadOnlySpan<byte> b) { for (var i = 0; i < 16; i++) { p.W[i] = new Damp { Grass = b[i] / 250f, Moist = b[16 + i] / 250f, Snow = b[32 + i] / 250f, Fertile = b[48 + i] / 250f }; p.Pool[i] = b[64 + i] / 250f; } p.Stirred = true; }
    public const int Damps = 80;
}

/// <summary>A few threads of low rank for the slow part of telling the ground, so that neither the world nor the picture has to wait for a processor.</summary>
static class Diggers
{
    static readonly ConcurrentQueue<Action> _q = new(); static readonly SemaphoreSlim _bell = new(0); static int _hands; static readonly int Most = Math.Clamp(Environment.ProcessorCount / 4, 1, 4);
    public static void Do(Action a) { _q.Enqueue(a); _bell.Release(); Hire(); }
    static void Hire() { while (true) { var n = Volatile.Read(ref _hands); if (n >= Most || n > 0 && _q.Count <= n) return; if (Interlocked.CompareExchange(ref _hands, n + 1, n) != n) continue; new Thread(Work) { IsBackground = true, Name = "ground for guests" }.Start(); return; } }
    /* they step back only once they run: whoever starts a thread waits until it does, and on a busy computer one of low rank can take half a second */
    static void Work() { Thread.CurrentThread.Priority = ThreadPriority.BelowNormal; while (true) { _bell.Wait(); if (_q.TryDequeue(out var a)) a(); } }
}

public sealed partial class Fabric
{
    internal void Tap(Action<byte[]> each) { foreach (var a in _all) each(a); }
    /// <summary>Puts what the cells can still take where it belongs and works out again what that means for the rest.</summary>
    internal bool Fill(ReadOnlySpan<byte> d) { var n = 0; foreach (var a in _all) n += a.Length; if (d.Length != n) return false; n = 0; foreach (var a in _all) { d.Slice(n, a.Length).CopyTo(a); n += a.Length; } Weigh(); Measure(); return true; }
}

public sealed partial class World
{
    /// <summary>Goes up whenever the way of telling changes although no field has.</summary>
    public const int Speech = 1;
    /// <summary>How each patch differs from the seed, found once and kept for whoever joins next.</summary>
    internal readonly ConcurrentDictionary<int, (ulong print, int rails, byte[] told)> _folds = new();

    // ------------------------------------------------------------------ what there is to tell

    /// <summary>
    /// What belongs to one player and not to the world: told to that player in every tick.
    /// </summary>
    const string SeatNames = "Me Busy BusyId BusyT BusyNeed BusyText BusyX BusyY Rummaging Using UsingT UsingFor Heat NoticedBy Paying Planting Spilling Breath Blown Woken LastStay HitCount HitKilled HitHead LastHand Pouring Conv Table TrainStop TrainBy OffWait OffFor OffFrom OffLoading Watched Chamber Tales LastHunter Line Deeded Poker Bottom _bed";
    /// <summary>Where those fields are. SEAT: typeof(Seat).</summary>
    static readonly Type Holder = typeof(Seat);
    /// <summary>The object they are read from and written to, for the player with this body. SEAT: w.SeatOf(body).</summary>
    static object SeatHeld(World w, int body) => w.SeatOf(body) ?? w._seats[0];
    /// <summary>What moves or burns down in front of one's eyes.</summary>
    const string FastNames = "Sticks Twisters Train Others Charges Boxes Fellows Cloths";
    /// <summary>Told in a way of its own, at the beginning, or never.</summary>
    const string Untold = "Seed R Time Ledger Trees Flames Size Elder GoodsN StartYear Ashes RubbleBin Pools Guests OldGrass OldMoist OldSnow OldFertile Habits Burnt Swept Thick RailLen";
    static readonly HashSet<string> _seatNames = [.. SeatNames.Split(' ')], _fastNames = [.. FastNames.Split(' ')], _untold = [.. Untold.Split(' ')];
    static FieldInfo[] Kept() => [.. Twin.Parts(typeof(World)).Where(f => !_untold.Contains(f.Name)).OrderBy(f => f.Name, StringComparer.Ordinal)]; static bool IsRoll(Type t) => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(Roll<>);
    static Loom.Matter[] _slow, _fast, _seat; static Strand[] _strands; static readonly Lock _loomLock = new();
    static Loom.Matter[] Mattering(HashSet<string> l, Type of) => [.. l.Order(StringComparer.Ordinal).Select(n => (n, f: Slot(of, n))).Where(q => q.f != null).Select(q => { var m = Loom.Matter.Make(q.f, Loom.Rules.GetValueOrDefault(q.n)); m.Name = q.n; return m; })]; static FieldInfo Slot(Type t, string n) { const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic; return t.GetField(n, all) ?? t.GetField($"<{n}>k__BackingField", all); }
    static void Weave() { lock (_loomLock) { if (_strands != null) return; _fast = Mattering(_fastNames, typeof(World)); _seat = Mattering(_seatNames, Holder); _slow = [.. Kept().Where(f => !IsRoll(f.FieldType) && !_fastNames.Contains(f.Name) && !_seatNames.Contains(f.Name)).Select(f => Loom.Matter.Make(f))]; var l = Kept().Where(f => IsRoll(f.FieldType)).Select(f => (Strand)Activator.CreateInstance(typeof(Strand<>).MakeGenericType(f.FieldType.GetGenericArguments()[0]), f)).ToArray(); for (var i = 0; i < l.Length; i++) l[i].At = i; _strands = l; } }
    internal static Loom.Matter[] SlowMatters { get { Weave(); return _slow; } } internal static Loom.Matter[] FastMatters { get { Weave(); return _fast; } } internal static Loom.Matter[] SeatMatters { get { Weave(); return _seat; } } internal static Strand[] Strands { get { Weave(); return _strands; } }
    /// <summary>Everything that is told, by name, for the number of the build and for tests.</summary>
    public static IEnumerable<(string name, Type of)> Told() { foreach (var s in Strands) yield return (s.Name, s.Of); foreach (var m in SlowMatters.Concat(FastMatters).Concat(SeatMatters)) yield return (m.Name, m.Of); yield return ("Rel", typeof(Rel)); }
    /// <summary>Fields of the world that a save keeps and a guest never hears of.</summary>
    public static IEnumerable<string> Withheld() => _untold;

    /// <summary>
    /// Does everything once with a world that has nothing in it. The code for telling is made while the program runs, and that takes half a second in all, which
    /// must not fall into the ticks after somebody has knocked. To be called in the background when a game is opened to others.
    /// </summary>
    public static Task Rehearse() => Task.Run(() =>
    {
        var h = Loom.Schema; var w = new World { R = new Rng(1), Elder = true }; foreach (var s in Strands) { s.One(w); s.One(w); } w.Trees.Add(new Tree { X = 9, Y = 9 }); w.IndexRail(); var p = new Patch(0, 0); w.Put(p); w.Patches.Add(p); for (var k = 0; k < 40; k++) { p.C[k].Ground = 9; var t = new Teller(w, 0); foreach (var _ in t.All(new Quill())) { } w.People[1].X += 3; w.People[1].Money++; w.Sky.Rain += 0.1f; for (var i = 0; i < 8; i++) t.Tell(); }
    });

    enum Tag : byte { End, Things, Count, Checks, Slow, Fast, Seat, SlowCheck, Own, Bond, Known, Leap, Trees, NewTrees, TreeCheck, Bones, Flames, FlamesGone, Scraps, Shots, Sounds, Toasts, Ground, GroundWhole, GroundCheck, Damp, Land, Wake }

    /// <summary>One of the long lists of the world: people, animals, houses.</summary>
    internal abstract class Strand
    {
        public string Name; public int At; public Type Of;
        /// <summary>Ticks for one round, and how many things share a check.</summary>
        public int Every = 200, Bunch = 8;
        public abstract int Count(World w); public abstract void One(World w); public abstract void Size(World w, int n); public abstract Shade Begin(); public abstract void Hear(Mirror m, ref Eye e, int id); public abstract ulong Sum(Mirror m, int id, ulong h);
    }
    /// <summary>What one guest has of one of those lists.</summary>
    internal abstract class Shade
    {
        public Strand S; public int Next; public float Owed; public abstract int Had { get; } public abstract void Size(int n);
        public abstract bool Tell(Quill p, World w, int id, bool quick); public abstract void Again(Quill p, World w, int id); public abstract string Differ(World w, int id); public abstract ulong Sum(int id, ulong h);
    }
    sealed class Strand<T> : Strand where T : class
    {
        internal readonly Func<World, Roll<T>> List; internal readonly Loom.Thing<T> Way;
        public Strand(FieldInfo f)
        {
            Name = f.Name; Of = typeof(T); List = (Func<World, Roll<T>>)(object)Getter<Roll<T>>(f); Way = (Loom.Thing<T>)Wire<T>.Of; if (typeof(T) == typeof(Person) || typeof(T) == typeof(Animal) || typeof(T) == typeof(Building) || typeof(T) == typeof(Vehicle)) Bunch = 1; if (typeof(T) == typeof(WorldEvent)) Every = 600;
        }
        static Func<World, V> Getter<V>(FieldInfo f) { var w = System.Linq.Expressions.Expression.Parameter(typeof(World), "w"); return System.Linq.Expressions.Expression.Lambda<Func<World, V>>(System.Linq.Expressions.Expression.Field(w, f), w).Compile(); }
        public override int Count(World w) => List(w).Count; public override void One(World w) => List(w).Add(Way.New()); public override Shade Begin() => new Shade<T>(this);
        public override void Size(World w, int n) { var l = List(w); var had = l.Count; CollectionsMarshal.SetCount(l, n); if (n > had) CollectionsMarshal.AsSpan(l)[had..].Clear(); }
        public override void Hear(Mirror m, ref Eye e, int id)
        {
            var l = List(m.W); if ((uint)id >= (uint)l.Count) throw new Garbled($"{Name} has no number {id}"); var live = l[id]; var before = m.Before(live); if (m.Told(live) is { } told) { if (Way.Hear(ref e, told) is not { } got) throw new Garbled("what we ride is nothing"); m.Take(live, got, () => Way.Over(live, got)); } else l[id] = live = Way.Hear(ref e, live); m.After(live, id, before);
        }
        public override ulong Sum(Mirror m, int id, ulong h) { var l = List(m.W); if ((uint)id >= (uint)l.Count) return 0; return Way.Sum(m.Told(l[id]) ?? l[id], h); }
    }
    sealed class Shade<T> : Shade where T : class
    {
        public readonly List<T> Was = new(); readonly Strand<T> _s; public Shade(Strand<T> s) { S = _s = s; } public override int Had => Was.Count;
        public override void Size(int n) { var had = Was.Count; CollectionsMarshal.SetCount(Was, n); if (n > had) CollectionsMarshal.AsSpan(Was)[had..].Clear(); }
        public override bool Tell(Quill p, World w, int id, bool quick)
        {
            var now = _s.List(w)[id]; ref var was = ref CollectionsMarshal.AsSpan(Was)[id]; if (now != null && was != null) return _s.Way.Tell(p, now, was, quick); if (now == null && was == null) return false; was = _s.Way.Tell(p, now, was); return true;
        }
        public override void Again(Quill p, World w, int id) => Was[id] = _s.Way.Again(p, _s.List(w)[id]); public override ulong Sum(int id, ulong h) => _s.Way.Sum(Was[id], h); public override string Differ(World w, int id) { var now = _s.List(w)[id]; return _s.Way.Same(now, Was[id]) ? "" : _s.Way.Differ(now, Was[id]); }
    }

    // ------------------------------------------------------------------ the envelope

    internal const byte Magic = 0xD7; internal const int Flap = 11, MostNews = 24 << 20, MostWorld = 512 << 20; public enum Kind : byte { News = 1, World = 2 }
    static uint Seal(ReadOnlySpan<byte> raw, Kind k, uint seq) { var h = Loom.Bits(raw, Loom.Mix(Loom.Schema, (ulong)k << 32 | seq)); return (uint)(h ^ h >> 32); }
    /// <summary>Packs a message and puts a seal on it that only fits these bytes at this place in the talk between two games of the same build.</summary>
    internal static ReadOnlySpan<byte> Wrap(Quill o, ReadOnlySpan<byte> raw, Kind k, uint seq, int quality, int window)
    {
        o.N = 0; o.Byte(Magic); o.Byte((byte)k); Span<byte> b = stackalloc byte[4]; BitConverter.TryWriteBytes(b, seq); o.Raw(b); BitConverter.TryWriteBytes(b, Seal(raw, k, seq)); o.Raw(b); var at = o.N; o.Byte(1); o.Num((ulong)raw.Length); var room = BrotliEncoder.GetMaxCompressedLength(raw.Length); if (o.B.Length < o.N + room) Array.Resize(ref o.B, o.N + room);
        if (raw.Length > 40 && BrotliEncoder.TryCompress(raw, o.B.AsSpan(o.N), out var n, quality, window) && n < raw.Length) { o.N += n; return o.Span; } o.N = at; o.Byte(0); o.Num((ulong)raw.Length); o.Raw(raw); return o.Span;
    }
    /// <summary>Opens the envelope. Anything that is not exactly what the host has sent comes back as null.</summary>
    internal static byte[] Unwrap(ReadOnlySpan<byte> m, Kind k, uint seq, int most, out int len)
    {
        len = 0; if (m.Length < Flap + 1 || m[0] != Magic || m[1] != (byte)k || BitConverter.ToUInt32(m[2..]) != seq) return null; var seal = BitConverter.ToUInt32(m[6..]); var packed = m[10]; if (packed > 1) return null; try
        {
            var e = new Eye(m[Flap..]); len = e.Upto(most); var body = e.Raw(e.Left); byte[] raw; if (packed == 0) { if (body.Length != len) return null; raw = body.ToArray(); } else { /* no honest packing shrinks by more than this */ if (len > body.Length * 4096L + 4096) return null; raw = new byte[len]; if (!BrotliDecoder.TryDecompress(body, raw, out var n) || n != len) return null; } return Seal(raw.AsSpan(0, len), k, seq) == seal ? raw : null;
        }
        catch (Garbled) { return null; }
    }

    /// <summary>A tree in as few numbers as will do: it is a hundred thousand times this.</summary>
    readonly record struct Twig(int X, int Y, byte Kind, byte Size, byte Flags, byte Lie, byte Cut, byte Logs, byte Fire, int By, int Marked)
    {
        public static byte Q(float v, float per) => (byte)(Math.Clamp(v * per, 0, 255) + 0.5f);
        public static Twig Of(Tree t) => new((int)Loom.Grid(t.X, 64), (int)Loom.Grid(t.Y, 64), t.Kind, Q(t.Size, 200), (byte)((t.Dead ? 1 : 0) | (t.Stump ? 2 : 0) | (t.Burnt ? 4 : 0) | (t.InWay ? 8 : 0) | (t.Down ? 16 : 0)), (byte)(int)MathF.Round(t.Lie / MathF.Tau * 256), Q(t.Cut, 250), t.Logs, t.Fire > 0 ? Math.Max((byte)1, Q(t.Fire, 250)) : (byte)0, t.FireBy, t.Marked);
        /// <summary>What a tree is told by. All of them grow a hair every midnight, which nobody could see, so the size only counts in steps of two hundredths.</summary>
        public uint Sum { get { var h = Loom.Mix((ulong)(uint)X << 32 | (uint)Y, Kind | (ulong)(Size >> 2) << 8 | (ulong)Flags << 16 | (ulong)Lie << 24 | (ulong)Cut << 32 | (ulong)Logs << 40 | (ulong)Fire << 48); h = Loom.Mix(h, (ulong)(uint)By << 32 | (uint)Marked); return (uint)(h ^ h >> 32) | 1; } }
        bool More => Lie != 0 || Cut != 0 || Logs != 0 || Fire != 0 || By != -1 || Marked != -1;
        public void Tell(Quill p, ref int x, ref int y) { p.Int(X - x); p.Int(Y - y); x = X; y = Y; p.Byte((byte)(Flags | (More ? 32 : 0))); p.Byte(Kind); p.Byte(Size); if (!More) return; p.Byte(Lie); p.Byte(Cut); p.Byte(Logs); p.Byte(Fire); p.Int(By); p.Int(Marked); }
        public static Twig Hear(ref Eye e, ref int x, ref int y) { var a = x + e.Int(); var b = y + e.Int(); if (a < 0 || b < 0 || a > (long)S * 64 || b > (long)S * 64) throw new Garbled("a tree beyond the edge of the world"); x = (int)a; y = (int)b; var f = e.Byte(); var k = e.Byte(); var s = e.Byte(); if ((f & 32) == 0) return new(x, y, k, s, f, 0, 0, 0, 0, -1, -1); return new(x, y, k, s, (byte)(f & 31), e.Byte(), e.Byte(), e.Byte(), e.Byte(), (int)e.Int(), (int)e.Int()); }
        public void Put(Tree t) { t.X = X / 64f; t.Y = Y / 64f; t.Kind = Kind; t.Size = Size / 200f; t.Dead = (Flags & 1) != 0; t.Stump = (Flags & 2) != 0; t.Burnt = (Flags & 4) != 0; t.InWay = (Flags & 8) != 0; t.Down = (Flags & 16) != 0; t.Lie = (sbyte)Lie / 256f * MathF.Tau; t.Cut = Cut / 250f; t.Logs = Logs; t.Fire = Fire / 250f; t.FireBy = By; t.Marked = Marked; }
    }

    // ------------------------------------------------------------------ the host's side

    /// <summary>
    /// Tells one guest what has changed. It keeps a shadow, a note of everything it has ever told them, and so always knows
    /// exactly what they have. Call <see cref="Tell"/> on the thread that runs the world, after every tick and before anything is drawn.
    /// </summary>
    public sealed class Teller
    {
        readonly World w; /// <summary>The person this guest plays. SEAT: seat.Body.</summary>
        public readonly int Body; readonly Quill _p = new(1 << 15), _out = new(1 << 15); readonly Shade[] _t; readonly Shade<Person> _folk; readonly Shade<Animal> _stock; readonly Shade<Building> _houses; readonly Shade<Vehicle> _carts; readonly object[] _slowWas, _fastWas, _seatWas; static readonly Loom.Thing<Person> _own = new(true); static readonly Wire<Rel> _rel = Wire<Rel>.Of;
        internal uint Seq; int _n, _slowAt, _open = -1, _last; double _time; float _dt = Beat;
        /// <summary>How far round the guest everything is told in every tick, in metres. Up to half as far again the steps of people and animals come once a second, and the rest of the world in turn every twenty.</summary>
        public float Reach = 130;
        /// <summary>Somebody whose whole acquaintance the guest wants to see, for the page about them. -1 for nobody.</summary>
        public int Look = -1; int _lookWas = -1; Dictionary<int, Rel> _known;
        /// <summary>Up to this many bytes before packing go into a message; what can wait then waits.</summary>
        public int Budget = 12000; public int Quality = 4;
        /// <summary>What the last call took and wrote: milliseconds, bytes before and after packing.</summary>
        public double Ms, PackMs; public int Raw, Sent; public readonly double[] Lap = new double[12]; long _lapAt;

        public Teller(World world, int body)
        {
            w = world; Body = body; _t = [.. Strands.Select(s => s.Begin())]; _folk = _t.OfType<Shade<Person>>().First(); _stock = _t.OfType<Shade<Animal>>().First(); _houses = _t.OfType<Shade<Building>>().First(); _carts = _t.OfType<Shade<Vehicle>>().First(); _slowWas = new object[SlowMatters.Length]; _fastWas = new object[FastMatters.Length]; _seatWas = new object[SeatMatters.Length];
        }
        void Rec(Tag t) { Shut(); _p.Byte((byte)t); }
        void Shut() { if (_open >= 0) { _p.Num(0); _open = -1; } }
        /// <summary>Tells one thing of a list, if there is anything new about it.</summary>
        bool One(Shade t, int id, bool quick, bool again = false)
        {
            var (n0, o0, l0) = (_p.N, _open, _last); if (_open != t.S.At || id == _last) { Shut(); _p.Byte((byte)Tag.Things); _p.Byte((byte)t.S.At); _open = t.S.At; _last = -1; } _p.Int(id - _last); if (again) t.Again(_p, w, id); else if (!t.Tell(_p, w, id, quick)) { _p.N = n0; (_open, _last) = (o0, l0); return false; } _last = id; return true;
        }
        void Mark(int i) { var n = System.Diagnostics.Stopwatch.GetTimestamp(); Lap[i] += (n - _lapAt) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; _lapAt = n; }

        /// <summary>The news since the last call, ready to be sent on a channel that loses nothing and keeps the order. The bytes are good until the next call.</summary>
        public ReadOnlySpan<byte> Tell()
        {
            var t0 = _lapAt = System.Diagnostics.Stopwatch.GetTimestamp(); _p.N = 0; _open = -1; _n++; Seq++; Clock(); News(); Mark(0); Mine(); Mark(1); Near(); Mark(2); Moving(); Mark(3); Mends(); Woods(); Mark(4); Bones(); Mark(5); Fires(); Heaps(); Shots(); Sounds(); Mark(6); Sweep(); Mark(7); Ground(); Mark(8); Rec(Tag.End);
            Raw = _p.N; var t1 = System.Diagnostics.Stopwatch.GetTimestamp(); var o = Wrap(_out, _p.Span, Kind.News, Seq, Quality, 16); Sent = o.Length; Mark(9); PackMs = System.Diagnostics.Stopwatch.GetElapsedTime(t1).TotalMilliseconds; Ms = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds; return o;
        }

        // ---- time

        void Clock()
        {
            _time += World.Dt; var jump = BitConverter.DoubleToInt64Bits(_time) != BitConverter.DoubleToInt64Bits(w.Time); var pace = World.Dt != _dt; if (pace) _dt = World.Dt; _time = w.Time; _p.Byte((byte)((jump ? 1 : 0) | (pace ? 2 : 0))); if (jump) _p.Raw(BitConverter.GetBytes(_time)); if (pace) _p.Real(_dt); foreach (var p in CollectionsMarshal.AsSpan(_folk.Was)) Run(p, _dt);
        }
        /// <summary>Two clocks everybody carries run on both sides without a word: how long they have stood as they do, and how long until they can strike again.</summary>
        internal static void Run(Person p, float dt) { if (p == null || p.Dead || p.Gone) return; p.PoseT += dt; if (p.Cooldown > 0) p.Cooldown = MathF.Max(0, p.Cooldown - dt); }

        // ---- lists that have grown come first, for anything told later may speak of what is new in them

        void News()
        {
            foreach (var t in _t) { var n = t.S.Count(w); var had = t.Had; if (n == had) continue; Rec(Tag.Count); _p.Byte((byte)t.S.At); _p.Num((ulong)n); t.Size(n); if (t.Next >= n) t.Next = 0; for (var i = had; i < n; i++) One(t, i, false); }
            var m = w.Trees.Count; if (m > _twigs.Count) { Rec(Tag.NewTrees); _p.Num((ulong)_twigs.Count); _p.Num((ulong)(m - _twigs.Count)); int x = 0, y = 0; for (var i = _twigs.Count; i < m; i++) { var q = Twig.Of(w.Trees[i]); q.Tell(_p, ref x, ref y); _twigs.Add(q.Sum); } }
        }

        // ---- the guest's own person and everything that is theirs

        void Mine()
        {
            var me = w.P(Body); if (me == null) return; ref var was = ref CollectionsMarshal.AsSpan(_folk.Was)[Body]; Shut(); var n = _p.N; Rec(Tag.Own); _p.Num((ulong)Body); if (!_own.Tell(_p, me, was, false)) _p.N = n;
            Few(SeatMatters, _seatWas, Tag.Seat, SeatHeld(w, Body)); if (me.Riding >= 0 && w.An(me.Riding) != null) One(_stock, me.Riding, false); if (me.Horse >= 0 && me.Horse != me.Riding && _n % 10 == 0 && w.An(me.Horse) != null) One(_stock, me.Horse, false); if ((uint)me.Driving < (uint)w.Vehicles.Count) One(_carts, me.Driving, false);
        }
        void Few(Loom.Matter[] l, object[] was, Tag t, object of) { Shut(); for (var i = 0; i < l.Length; i++) { var n = _p.N; _p.Byte((byte)t); _p.Num((ulong)i); if (!l[i].Tell(_p, of, ref was[i])) _p.N = n; } }

        // ---- whoever is near

        Vector2 _at; readonly List<int> _bonds = new(), _leapt = new();
        void Near()
        {
            var me = w.P(Body); if (me != null) _at = me.Pos; var wide = Reach * 1.5f; int x0 = Math.Max(0, (int)((_at.X - wide) / CS)), x1 = Math.Min(CN - 1, (int)((_at.X + wide) / CS)), y0 = Math.Max(0, (int)((_at.Y - wide) / CS)), y1 = Math.Min(CN - 1, (int)((_at.Y + wide) / CS)); var turn = _n % 10; _bonds.Clear(); _leapt.Clear(); Crowd = 0;
            var had = CollectionsMarshal.AsSpan(_folk.Was); for (var cy = y0; cy <= y1; cy++) for (var cx = x0; cx <= x1; cx++) foreach (var id in w._pgrid.Look(cy * CRow + cx))
            {
                if (id == Body) continue; var p = w.People[id]; var d = Vector2.DistanceSquared(p.Pos, _at); if (d > wide * wide) continue; var mine = id % 10 == turn; var near = d <= Reach * Reach; if (!near && !mine) continue; if (near) Crowd++; var x = had[id].X; var y = had[id].Y; One(_folk, id, !(near && mine)); if (near && mine) _bonds.Add(id); if (MathF.Abs(p.X - x) + MathF.Abs(p.Y - y) > 0.5f && p.X == p.LastX && p.Y == p.LastY) _leapt.Add(id);
            }
            var beasts = CollectionsMarshal.AsSpan(_stock.Was); for (var cy = y0; cy <= y1; cy++) for (var cx = x0; cx <= x1; cx++) foreach (var id in w._agrid.Look(cy * CRow + cx)) { if (w.Animals[id] is not { } a || beasts[id] == null) continue; var d = Vector2.DistanceSquared(a.Pos, _at); if (d > wide * wide) continue; var mine = id % 10 == turn; var near = d <= Reach * Reach; if (near || mine) One(_stock, id, !(near && mine)); }
            for (var i = 0; i < w.Vehicles.Count; i++) { var v = w.Vehicles[i]; if (v.Gone && _carts.Was[i].Gone) continue; var d = Vector2.DistanceSquared(new(v.X, v.Y), _at); if (d <= wide * wide && (d <= Reach * Reach || i % 10 == turn)) One(_carts, i, i % 10 != turn); }
            foreach (var id in _leapt) { Rec(Tag.Leap); _p.Num((ulong)id); } Bonds();
        }
        /// <summary>How many people were near enough to be told of in the last tick.</summary>
        public int Crowd;
        /// <summary>What somebody thinks of the guest. What they think of others only the page about them asks for.</summary>
        void Bonds()
        {
            foreach (var id in _bonds) { if (!w.People[id].Rels.TryGetValue(Body, out var r)) continue; var was = _folk.Was[id].Rels.GetValueOrDefault(Body); if (was != null && _rel.Same(r, was)) continue; Rec(Tag.Bond); _p.Num((ulong)id); _folk.Was[id].Rels[Body] = _rel.Tell(_p, r, was); } _bonds.Clear();
            if (Look != _lookWas) { _known = null; _lookWas = Look; } if (_n % 10 == 0 && w.P(Look) is { } q && !Wire<Dictionary<int, Rel>>.Of.Same(q.Rels, _known)) { Rec(Tag.Known); _p.Num((ulong)Look); _p.Byte(_known == null ? (byte)1 : (byte)0); _known = Wire<Dictionary<int, Rel>>.Of.Tell(_p, q.Rels, _known); }
        }

        void Moving()
        {
            w.Lay(_at); Few(FastMatters, _fastWas, Tag.Fast, w); var turn = _n % 10; var far = Reach + 40; var me = w.P(Body);
            for (var i = turn; i < w.Buildings.Count; i += 10) { var b = w.Buildings[i]; var d = Vector2.DistanceSquared(b.Center, _at); if (d > far * far) continue; One(_houses, i, false); if ((uint)b.Project < (uint)w.Projects.Count) One(Of<Project>(), b.Project, false); } if (me != null && _n % 3 == 0 && w.B(me.In) != null) One(_houses, me.In, false);
            var drops = Of<Drop>(); for (var i = turn; i < w.Drops.Count; i += 10) { var d = w.Drops[i]; if (Vector2.DistanceSquared(new(d.X, d.Y), _at) < far * far) One(drops, i, false); } var crops = Of<Field>(); for (var i = _n % 40; i < w.Fields.Count; i += 40) { var f = w.Fields[i]; if (Vector2.DistanceSquared(new(f.X0 + f.NX, f.Y0 + f.NY), _at) < far * far) One(crops, i, false); }
        }
        Shade<T> Of<T>() where T : class { foreach (var t in _t) if (t is Shade<T> q) return q; throw new KeyNotFoundException(typeof(T).Name); }

        // ---- the whole world in turn, with a check that finds what has gone wrong at the other end

        void Sweep()
        {
            foreach (var t in _t)
            {
                var c = t.Had; if (c == 0) continue; t.Owed += (float)c / (c < 60 ? 40 : t.S.Every); var n = Math.Min(c, (int)t.Owed); if (n == 0) continue; if (_p.N > Budget) { t.Owed = Math.Min(t.Owed, 50); continue; } t.Owed -= n; if (t.Next + n > c) n = c - t.Next; var from = t.Next; for (var i = from; i < from + n; i++) { if (t == _folk) { if (i != Body) One(t, i, false); _bonds.Add(i); } else One(t, i, false); }
                t.Next = from + n >= c ? 0 : from + n; Rec(Tag.Checks); _p.Byte((byte)t.S.At); _p.Num((ulong)from); _p.Num((ulong)n); for (var i = from; i < from + n; i += t.S.Bunch) { ulong h = Seq; for (var k = i; k < Math.Min(i + t.S.Bunch, from + n); k++) h = t.Sum(k, h); _p.Byte((byte)(h >> 40)); }
            }
            if (_bonds.Count > 0) Bonds(); var l = SlowMatters; _slowAt = (_slowAt + 1) % l.Length; Sluggish(_slowAt); Rec(Tag.SlowCheck); _p.Num((ulong)_slowAt); _p.Byte((byte)(Loom.Mix(l[_slowAt].Sum(_slowWas[_slowAt]), Seq) >> 40));
        }

        void Sluggish(int i) { Shut(); var n = _p.N; _p.Byte((byte)Tag.Slow); _p.Num((ulong)i); if (!SlowMatters[i].Tell(_p, w, ref _slowWas[i])) _p.N = n; }

        // ---- what the guest has found to be wrong

        const byte AskMark = 0xD8; internal const int AskMatter = 250, AskGround = 251, AskTrees = 252, AskFires = 253; readonly Queue<(int what, int id)> _asked = new(); /// <summary>How many things had to be told again because the guest had them wrong. On a sound line between equal builds this stays nought.</summary>
        public int Mended;
        /// <summary>Takes in what a guest has written back. Nonsense is passed over.</summary>
        public bool Hear(ReadOnlySpan<byte> m)
        {
            try { var e = new Eye(m, 1 << 16); if (e.Byte() != AskMark) return false; var n = e.Upto(64); while (n-- > 0) { var q = ((int)e.Byte(), e.Upto(int.MaxValue)); if (_asked.Count < 256 && !_asked.Contains(q)) _asked.Enqueue(q); } return e.End; } catch (Garbled) { return false; }
        }
        internal static byte[] Asking(List<(int what, int id)> l) { var p = new Quill(256); p.Byte(AskMark); var n = Math.Min(64, l.Count); p.Num((ulong)n); for (var i = 0; i < n; i++) { p.Byte((byte)l[i].what); p.Num((ulong)l[i].id); } l.RemoveRange(0, n); return p.Span.ToArray(); }
        void Mends()
        {
            for (var k = 0; k < 24 && _asked.Count > 0 && _p.N < Budget * 2; k++)
            {
                var (what, id) = _asked.Dequeue(); Mended++; if (what < _t.Length) { var t = _t[what]; if (id < t.Had) One(t, id, false, true); }
                else if (what == AskMatter && id < SlowMatters.Length) { _slowWas[id] = null; Rec(Tag.Slow); var at = _p.N; _p.Num((ulong)id | 1024); if (!SlowMatters[id].Tell(_p, w, ref _slowWas[id])) { _p.N = at; _p.Num((ulong)id | 2048); } }
                else if (what == AskGround && _plats.TryGetValue(id, out var g) && !g.Busy && w.Peek(g.X, g.Y) is { } p) Whole(g, p);
                else if (what == AskTrees && id * TreeBunch < _twigs.Count) { Rec(Tag.Trees); int x = 0, y = 0; for (var i = id * TreeBunch; i < Math.Min(_twigs.Count, (id + 1) * TreeBunch); i++) { var q = Twig.Of(w.Trees[i]); _p.Num((ulong)(i == id * TreeBunch ? i + 1 : 1)); q.Tell(_p, ref x, ref y); _twigs[i] = q.Sum; } _p.Num(0); }
                else if (what == AskFires) { _flames.Clear(); _scraps.Clear(); _rubble = -1; Rec(Tag.FlamesGone); }
            }
        }

        // ---- trees

        internal const int TreeBunch = 256; internal List<uint> _twigs = new(); readonly List<int> _wood = new(); int _treeAt, _bunchAt;
        void Woods()
        {
            if (_n % 40 == 1) { _wood.Clear(); var r = Reach + 30; int x0 = Math.Max(0, (int)((_at.X - r) / CS)), x1 = Math.Min(CN - 1, (int)((_at.X + r) / CS)), y0 = Math.Max(0, (int)((_at.Y - r) / CS)), y1 = Math.Min(CN - 1, (int)((_at.Y + r) / CS)); for (var cy = y0; cy <= y1; cy++) for (var cx = x0; cx <= x1; cx++) _wood.AddRange(w._tgrid.Look(cy * CRow + cx)); _wood.Sort(); }
            var n0 = _p.N; var any = false; int x = 0, y = 0, last = -1; void Look(int i) { var q = Twig.Of(w.Trees[i]); var s = q.Sum; if (_twigs[i] == s) return; if (!any) { Rec(Tag.Trees); any = true; } if (i <= last) { _p.Num(0); Rec(Tag.Trees); x = y = 0; last = -1; } _p.Num((ulong)(i - last)); last = i; q.Tell(_p, ref x, ref y); _twigs[i] = s; }
            foreach (var i in _felled) if (i < _twigs.Count) Look(i); _felled.Clear(); for (var i = _n % 4; i < _wood.Count; i += 4) Look(_wood[i]); if (_p.N < Budget && _twigs.Count > 0) { var n = _twigs.Count / 600 + 1; for (var k = 0; k < n; k++) { if (_treeAt >= _twigs.Count) _treeAt = 0; Look(_treeAt++); } } if (any) _p.Num(0);
            if (_n % 3 == 0 && _twigs.Count > 0) { if (_bunchAt * TreeBunch >= _twigs.Count) _bunchAt = 0; ulong h = Seq; for (var i = _bunchAt * TreeBunch; i < Math.Min(_twigs.Count, (_bunchAt + 1) * TreeBunch); i++) h = Loom.Mix(h, _twigs[i]); Rec(Tag.TreeCheck); _p.Num((ulong)_bunchAt++); _p.Byte((byte)(h >> 40)); }
        }

        // ---- broken houses

        internal sealed class Frame { public byte[] Cells; public int Version = -1, Harm = -1, Kicks; public (int, int, float, float, float, bool, int, int) Lean; } internal readonly Dictionary<int, Frame> _frames = new(); byte[] _cells = [];
        void Bones()
        {
            for (var i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i]; if (b.Harm is not { } h) { if (_frames.Count > 0 && _frames.Remove(i)) One(_houses, i, false); continue; } if (h.F is not { } f) { if (_frames.Remove(i)) { One(_houses, i, false); Rec(Tag.Bones); _p.Num((ulong)i); _p.Byte(0); } continue; }
                var has = _frames.TryGetValue(i, out var was); var lean = (f.LeanL, f.LeanS, f.LeanA, f.LeanR, f.LeanTo, f.Toppled, f.Stir, f.Fallen); if (has && was.Version == f.Version && was.Harm == h.Version && was.Lean == lean && (i + _n) % 200 != 0 || !has && _p.N > Budget) continue; if (!has) _frames[i] = was = new Frame(); One(_houses, i, false);
                Rec(Tag.Bones); _p.Num((ulong)i); _p.Byte(1); var n = 0; f.Tap(a => { if (_cells.Length < n + a.Length) Array.Resize(ref _cells, (n + a.Length) * 2); a.CopyTo(_cells, n); n += a.Length; }); var now = _cells.AsSpan(0, n); if (was.Cells == null || was.Cells.Length != n) { was.Cells = new byte[n]; new Fabric(b).Tap(FillFrom(was.Cells)); }
                _p.Num((ulong)n); var old = was.Cells.AsSpan(); for (var at = 0; ;) { var skip = now[at..].CommonPrefixLength(old[at..]); at += skip; if (at >= n) break; var len = 1; while (at + len < n && (now[at + len] != old[at + len] || at + len + 1 < n && now[at + len + 1] != old[at + len + 1])) len++; _p.Num((ulong)skip); _p.Num((ulong)len); _p.Raw(now.Slice(at, len)); at += len; } _p.Num(0); _p.Num(0); now.CopyTo(old);
                was.Version = f.Version; was.Harm = h.Version; was.Lean = lean; _p.Num((ulong)f.Version); _p.Int(f.Stir); _p.Num((ulong)f.Fallen); _p.Int(f.LeanL); _p.Int(f.LeanS); _p.Real(f.LeanA); _p.Real(f.LeanR); _p.Real(f.LeanTo); _p.Byte(f.Toppled ? (byte)1 : (byte)0); var kicks = has ? Math.Min(6, f.Kicks.Count) : 0; _p.Byte((byte)kicks); foreach (var (q, power) in f.Kicks.Skip(f.Kicks.Count - kicks)) { _p.Real(q.X); _p.Real(q.Y); _p.Real(q.Z); _p.Real(power); }
            }
        }
        internal static Action<byte[]> FillFrom(byte[] to) { var n = 0; return a => { a.CopyTo(to, n); n += a.Length; }; }

        // ---- fire on the ground

        internal struct Ember { public byte H, F; public int Turn; } internal readonly Dictionary<long, Ember> _flames = new(); readonly List<long> _gone = new();
        void Fires()
        {
            if (_n % 5 != 0 || w.Flames.Count == 0 && _flames.Count == 0) return; var far = Reach * 2; var any = false; int x = (int)_at.X, y = (int)_at.Y; foreach (ref readonly var f in CollectionsMarshal.AsSpan(w.Flames))
            {
                int fx = Xo(f.C), fy = Yo(f.C); if (MathF.Abs(fx - _at.X) > far || MathF.Abs(fy - _at.Y) > far) continue; ref var was = ref CollectionsMarshal.GetValueRefOrAddDefault(_flames, f.C, out var had); byte h = Twig.Q(f.Heat, 32), q = Twig.Q(f.Fuel, 32); was.Turn = _n; if (had && Math.Abs(was.H - h) < 3 && Math.Abs(was.F - q) < 3) continue; was.H = h; was.F = q; if (!any) { Rec(Tag.Flames); _p.Num((ulong)x); _p.Num((ulong)y); any = true; } _p.Byte(1); _p.Int(fx - x); _p.Int(fy - y); _p.Byte(h); _p.Byte(q); x = fx; y = fy;
            }
            _gone.Clear(); foreach (var (c, f) in _flames) if (f.Turn != _n) _gone.Add(c); foreach (var c in _gone) { _flames.Remove(c); if (!any) { Rec(Tag.Flames); _p.Num((ulong)x); _p.Num((ulong)y); any = true; } int fx = Xo(c), fy = Yo(c); _p.Byte(2); _p.Int(fx - x); _p.Int(fy - y); x = fx; y = fy; } if (any) { _p.Byte(0); _p.Num((ulong)_flames.Count); }
        }

        // ---- broken boards, which only ever come at the end of the list and go from anywhere

        internal readonly List<Scrap> _scraps = new(); int _rubble = -1; static bool Alike(in Scrap a, in Scrap b) => MemoryMarshal.AsBytes(new ReadOnlySpan<Scrap>(in a)).SequenceEqual(MemoryMarshal.AsBytes(new ReadOnlySpan<Scrap>(in b)));
        void Heaps(int most = 160)
        {
            var now = CollectionsMarshal.AsSpan(w.Rubble); if (_rubble == w.RubbleVersion && _scraps.Count == now.Length) return; var old = CollectionsMarshal.AsSpan(_scraps); var j = 0; if (_rubble != w.RubbleVersion) { for (var i = 0; i < old.Length && j < now.Length; i++) if (Alike(old[i], now[j])) j++; } else j = old.Length; var add = Math.Min(now.Length - j, _p.N > Budget ? 0 : most); if (add == 0 && j == old.Length) { _rubble = w.RubbleVersion; return; }
            Rec(Tag.Scraps); if (j == old.Length) _p.Byte(0); else { _p.Byte(1); int k = 0, i = 0; while (i < old.Length) { var keep = 0; while (i < old.Length && k < j && Alike(old[i], now[k])) { keep++; i++; k++; } var drop = 0; while (i < old.Length && !(k < j && Alike(old[i], now[k]))) { drop++; i++; } _p.Num((ulong)keep); _p.Num((ulong)drop); } }
            _p.Num((ulong)add); _p.Raw(MemoryMarshal.AsBytes(now.Slice(j, add))); _p.Num((ulong)(j + add)); _scraps.Clear(); _scraps.AddRange(now[..(j + add)]); _rubble = w.RubbleVersion;
        }

        // ---- what is over in a moment: bullets, flashes, noises

        bool _shot; void Shots()
        {
            if (w.Bullets.Count == 0 && !_shot) return; var far = Reach * 2; var n = 0; foreach (var b in w.Bullets) if (n < 200 && Vector2.DistanceSquared(new(b.X, b.Y), _at) < far * far) n++; if (n == 0 && !_shot) return; _shot = n > 0; Rec(Tag.Shots); _p.Num((ulong)n);
            foreach (var b in w.Bullets) { if (Vector2.DistanceSquared(new(b.X, b.Y), _at) >= far * far || n-- <= 0) continue; _p.Int(Loom.Grid(b.X, 64)); _p.Int(Loom.Grid(b.Y, 64)); _p.Int(Loom.Grid(b.Z, 64)); _p.Int(Loom.Grid(b.DX, 1024)); _p.Int(Loom.Grid(b.DY, 1024)); _p.Int(Loom.Grid(b.DZ, 1024)); _p.Int(Loom.Grid(b.Left, 4)); _p.Int(b.By); _p.Int(b.In); _p.Int(b.Level); _p.Byte((byte)((b.Dead ? 1 : 0) | (b.Blade ? 2 : 0) | (b.Hit ? 4 : 0))); }
        }
        readonly List<Fx> _fx = new(); readonly List<string> _toasts = new(); /// <summary>Which sights and sounds this guest has made themselves and already seen, so that they do not come back as an echo.</summary>
        public Func<Fx, bool> Echo;
        /// <summary>How far a noise carries, in metres.</summary>
        static float Carries(Fxk k) => k switch { Fxk.Thunder => 1e9f, Fxk.Dynamite or Fxk.Boom or Fxk.Whistle or Fxk.Bell => 1500, Fxk.Shot or Fxk.PoliceWhistle or Fxk.Howl or Fxk.Groan => 500, _ => 160 };
        /// <summary>Notes the one-shot sights and sounds. Has to be called before <see cref="World.Fx"/> is emptied, so once for every picture on a host with a screen and once for every tick on one without.</summary>
        public void Overhear(int from = 0) { if (Seq > 0) for (var i = from; i < w.Fx.Count; i++) { var f = w.Fx[i]; var r = Carries(f.Kind); if (Vector2.DistanceSquared(new(f.X, f.Y), _at) >= r * r || Echo?.Invoke(f) == true) continue; if (f.Kind == Fxk.TreeFall && f.Id >= 0) { _felled.Add(f.Id); _fx.Insert(0, f); /* told with the tree, however much else is heard */ } else if (_fx.Count < 160) _fx.Add(f); else Unheard++; } }
        /// <summary>Trees that were heard to fall and must be seen to fall in the same tick, not when their turn comes.</summary>
        readonly List<int> _felled = new();
        /// <summary>Noises left out because too many came at once, and how many are waiting to be told.</summary>
        public int Unheard { get; private set; } public int Noises => _fx.Count;
        /// <summary>A line on the guest's screen. SEAT: seat.Toasts go this way.</summary>
        public void Toast(string s) { if (_toasts.Count < 40) _toasts.Add(s); }
        void Sounds()
        {
            if (_toasts.Count > 0) { Rec(Tag.Toasts); _p.Num((ulong)_toasts.Count); foreach (var s in _toasts) _p.Text(s); _toasts.Clear(); } if (_fx.Count == 0) return; var n = Math.Min(_fx.Count, 40); Rec(Tag.Sounds); _p.Num((ulong)n); for (var i = 0; i < n; i++) { var f = _fx[i]; _p.Byte((byte)f.Kind); _p.Int(Loom.Grid(f.X, 32)); _p.Int(Loom.Grid(f.Y, 32)); _p.Real(f.A); _p.Real(f.B); _p.Int(f.Id); } _fx.RemoveRange(0, n);
        }

        // ---- the ground

        /// <summary>One patch as this guest has it. Near by a full copy is kept, elsewhere only how it differs from what the seed makes of it.</summary>
        internal sealed class Plat { public int X, Y, Key, Round; public Cell[] Has; public byte[] Told; public ulong Gist; public byte[] Damp; public volatile bool Busy; public bool Lost; }
        internal readonly ConcurrentDictionary<int, Plat> _plats = new(); readonly List<Plat> _close = new(); readonly ConcurrentQueue<Action> _ready = new(); int _farAt, _jobs; bool _moved; (int, int) _mid = (-9, -9);
        /// <summary>Ground within this many metres is kept exactly; what lies farther follows when roads or walls have changed.</summary>
        public float Ground_ = 210; /// <summary>True when no work in the background is under way. For tests.</summary>
        public bool Quiet => _jobs == 0 && _ready.IsEmpty;
        static readonly ArrayPool<Cell> _cellPool = ArrayPool<Cell>.Create(Turf.N, 200); static Cell[] Fresh(ReadOnlySpan<Cell> of) { var c = _cellPool.Rent(Turf.N); if (c.Length != Turf.N) c = new Cell[Turf.N]; of.CopyTo(c); return c; }
        void Job(Plat g, Func<Action> work, bool quick = false) { g.Busy = true; Interlocked.Increment(ref _jobs); Action job = () => { Action then = null; try { then = work(); } catch (Exception e) when (e is Garbled or InvalidOperationException or IndexOutOfRangeException or ArgumentException) { Console.Error.WriteLine("ground for a guest: " + e.Message); } _ready.Enqueue(() => { g.Busy = false; then?.Invoke(); }); Interlocked.Decrement(ref _jobs); }; if (quick) ThreadPool.UnsafeQueueUserWorkItem(static j => ((Action)j)(), job); else Diggers.Do(job); }
        /// <summary>Ground as the seed makes it. Old land has no seed for it, so there it begins as nothing.</summary>
        internal static Cell[] Seeded(World w, int x, int y) => w.Elder ? new Cell[Turf.N] : w.Sight(x, y).C;
        /// <summary>True without a doubt, and without the work of making it anew, when a patch is still as the seed has made it. Along the railroad nothing is certain, since the line may have moved.</summary>
        static bool Virgin(World w, Patch p, ulong print) => !w.Elder && print == p.Born && !w._railBy.ContainsKey(PKey(p.X, p.Y));
        internal static Cell[] Unfold(World w, Plat g) { var c = Seeded(w, g.X, g.Y); if (g.Told != null) { var e = new Eye(g.Told); Turf.Hear(ref e, c); } return c; }
        internal static byte[] Fold(ReadOnlySpan<Cell> now, ReadOnlySpan<Cell> seed) { if (Turf.Same(now, seed)) return null; var p = new Quill(1024); Turf.Tell(p, now, seed); return p.Span.ToArray(); }
        internal Plat PlatOf(int px, int py) => _plats.GetOrAdd(PKey(px, py), k => new Plat { X = px, Y = py, Key = k });

        /// <summary>Tells a patch without relying on anything that was told before.</summary>
        void Whole(Plat g, Patch p) { Rec(Tag.GroundWhole); _p.Num((ulong)g.Key); g.Has ??= Fresh(p.C); p.C.CopyTo(g.Has, 0); Turf.Tell(_p, g.Has, []); g.Lost = false; g.Told = null; _moved = true; }
        Dictionary<int, ulong> _rails; int _railN = -1;
        /// <summary>When the railroad is led another way, the seed makes other ground along it than it did. What was told as a difference from the old ground is worth nothing any more.</summary>
        void Line()
        {
            if (w._rs.Length == _railN) return; var now = new Dictionary<int, ulong>(); foreach (var (k, l) in w._railBy) { ulong h = 1; foreach (var i in l) h += Loom.Mix((ulong)BitConverter.SingleToUInt32Bits(w.RailX[i]) << 32 | BitConverter.SingleToUInt32Bits(w.RailY[i]), 3); now[k] = h; } var first = _railN < 0; _railN = w._rs.Length; var was = _rails; _rails = now; if (first) return;
            for (var i = 0; i < SlowMatters.Length; i++) if (SlowMatters[i].Name is "RailX" or "RailY" or "RailH" or "StopS" or "StopB" or "Spurs") Sluggish(i); Rec(Tag.Land); foreach (var k in was.Keys.Union(now.Keys)) if (was.GetValueOrDefault(k) != now.GetValueOrDefault(k) && _plats.TryGetValue(k, out var g) && g.Has == null) g.Lost = true;
        }

        void Ground()
        {
            Line(); while (_ready.TryDequeue(out var a)) a(); var mid = ((int)_at.X >> 6, (int)_at.Y >> 6); if (mid != _mid || _moved) { _mid = mid; Gather(); }
            // near by: everything, each patch every two seconds
            for (var i = _n % 20; i < _close.Count; i += 20)
            {
                var g = _close[i]; var p = w.Peek(g.X, g.Y); if (p == null) { /* not by the diggers, for it holds a lock that the world may be waiting for */ if (!g.Busy) Job(g, () => { w.Wake(g.X, g.Y); return null; }, true); continue; } Soak(g, p, 2); if (g.Busy) continue;
                if (g.Has == null) { if (g.Told == null && !g.Lost && Virgin(w, p, p.Print())) g.Has = Fresh(p.C); else if (g.Lost) Whole(g, p); else Job(g, () => { var c = Unfold(w, g); return () => { g.Has = c; if (Off(g) * 64 > Ground_ + 32) _moved = true; }; }); continue; }
                if (_p.N < Budget && !Turf.Same(p.C, g.Has)) Differs(g, p); if (++g.Round % 30 == 5) { Rec(Tag.GroundCheck); _p.Num((ulong)g.Key); _p.Raw(BitConverter.GetBytes((uint)(Print(g.Has) >> 20))); }
            }
            // far off: one patch a tick, and only if it would look different on the map
            if (w.Patches.Count == 0 || _p.N > Budget) return; { if (_farAt >= w.Patches.Count) _farAt = 0; var p = w.Patches[_farAt++]; var g = PlatOf(p.X, p.Y); if (g.Busy) return; if (g.Has != null) { if (!Turf.Same(p.C, g.Has)) Differs(g, p); return; } if (g.Damp != null) Soak(g, p, 30); var gist = Turf.Gist(p.C); if (g.Lost) { Whole(g, p); return; } if (gist == g.Gist) return; if (g.Gist == 0 && g.Told == null && Virgin(w, p, p.Print())) { g.Gist = gist; return; } var now = Fresh(p.C); Job(g, () => { var seed = Seeded(w, g.X, g.Y); var was = seed.AsSpan().ToArray(); if (g.Told != null) { var e = new Eye(g.Told); Turf.Hear(ref e, was); } var q = new Quill(1024); var same = Turf.Same(now, was); if (!same) Turf.Tell(q, now, was); var told = Fold(now, seed); _cellPool.Return(now); return () => { g.Gist = gist; if (same) return; g.Told = told; Rec(Tag.Ground); _p.Num((ulong)g.Key); _p.Raw(q.Span); }; }); }
        }
        void Differs(Plat g, Patch p) { Rec(Tag.Ground); _p.Num((ulong)g.Key); Turf.Tell(_p, p.C, g.Has); p.C.CopyTo(g.Has, 0); }
        static ulong Print(Cell[] c) { ulong h = 3; foreach (var x in MemoryMarshal.Cast<Cell, ulong>(c.AsSpan(0, Turf.N))) h = Loom.Mix(h, x); return h; } internal static uint PrintOf(Cell[] c) => (uint)(Print(c) >> 20);
        void Gather()
        {
            _moved = false; _close.Clear(); var r = (int)MathF.Ceiling(Ground_ / 64); for (var y = -r; y <= r; y++) for (var x = -r; x <= r; x++) { int px = _mid.Item1 + x, py = _mid.Item2 + y; if (px < 0 || py < 0 || px >= TileN || py >= TileN || MathF.Sqrt(x * x + y * y) * 64 > Ground_ + 32) continue; _close.Add(PlatOf(px, py)); } _close.Sort((a, b) => Off(a).CompareTo(Off(b)));
            foreach (var g in _plats.Values) if (g.Has != null && Off(g) * 64 > Ground_ + 128) { if (g.Busy) { _moved = true; continue; } var had = g.Has; g.Gist = Turf.Gist(had); Job(g, () => { var told = Fold(had, Seeded(w, g.X, g.Y)); return () => { g.Told = told; g.Has = null; _cellPool.Return(had); }; }); }
        }
        float Off(Plat g) => MathF.Sqrt((g.X - _mid.Item1) * (g.X - _mid.Item1) + (g.Y - _mid.Item2) * (g.Y - _mid.Item2));
        /// <summary>Grass, wet, snow and puddles, when they have changed by this much.</summary>
        void Soak(Plat g, Patch p, int least)
        {
            Span<byte> now = stackalloc byte[Turf.Damps]; Turf.Read(p, now); var first = g.Damp == null; if (first) g.Damp = new byte[Turf.Damps]; var most = 0; if (!first) { if (now.SequenceEqual(g.Damp)) return; for (var i = 0; i < Turf.Damps; i++) most = Math.Max(most, Math.Abs(now[i] - g.Damp[i])); if (most < least) return; }
            Rec(Tag.Damp); _p.Num((ulong)g.Key); var mask = first ? 63 : 0; for (var k = 0; k < 5; k++) if (!now.Slice(k * 16, 16).SequenceEqual(g.Damp.AsSpan(k * 16, 16))) mask |= 1 << k; _p.Byte((byte)mask); for (var k = 0; k < 5; k++) if ((mask >> k & 1) != 0) for (var i = k * 16; i < k * 16 + 16; i++) _p.Byte((byte)(now[i] - g.Damp[i])); now.CopyTo(g.Damp);
        }

        // ---- for joining: everything there is, in helpings

        /// <summary>Writes the whole world into the pen a little at a time. Whatever changes meanwhile is made good by the ordinary news later on.</summary>
        internal string Doing; internal IEnumerable<bool> All(Quill to)
        {
            if (w.P(Body) is { } me) _at = me.Pos; _time = w.Time; _dt = World.Dt; Line(); for (var i = 0; i < SlowMatters.Length; i++) { Doing = SlowMatters[i].Name; Into(to, () => Sluggish(i)); yield return true; }
            foreach (var t in _t) { Doing = t.S.Name; Into(to, () => { Rec(Tag.Count); _p.Byte((byte)t.S.At); var n = t.S.Count(w); _p.Num((ulong)n); t.Size(n); }); for (var i = 0; i < t.Had; i += 25) { Into(to, () => { var many = Math.Min(t.Had, t.S.Count(w)); for (var k = i; k < Math.Min(many, i + 25); k++) One(t, k, false); }); yield return true; } }
            Doing = "trees"; while (_twigs.Count < w.Trees.Count) { Into(to, () => { Rec(Tag.NewTrees); var from = _twigs.Count; var n = Math.Min(1500, w.Trees.Count - from); _p.Num((ulong)from); _p.Num((ulong)n); int x = 0, y = 0; for (var i = from; i < from + n; i++) { var q = Twig.Of(w.Trees[i]); q.Tell(_p, ref x, ref y); _twigs.Add(q.Sum); } }); yield return true; }
            // the ground: the comparing with the seed is slow, so others do it, and only the copying is done here
            Doing = "ground"; Into(to, () => Rec(Tag.Land)); var many = w.Patches.Count; var done = new List<Plat>(); for (var i = 0; i < many; i++)
            {
                while (_jobs >= 64) { while (_ready.TryDequeue(out var a)) a(); if (_jobs >= 64) yield return false; } var p = w.Patches[i]; var g = PlatOf(p.X, p.Y); var print = p.Print(); g.Gist = Turf.Gist(p.C); if (Virgin(w, p, print)) { yield return true; continue; } done.Add(g); if (w._folds.TryGetValue(g.Key, out var f) && f.print == print && f.rails == w._rs.Length) { g.Told = f.told; yield return true; continue; }
                var now = Fresh(p.C); var rails = w._rs.Length; Job(g, () => { var told = Fold(now, Seeded(w, g.X, g.Y)); _cellPool.Return(now); w._folds[g.Key] = (print, rails, told); return () => g.Told = told; }); yield return true;
            }
            while (!Quiet) { while (_ready.TryDequeue(out var a)) a(); if (!Quiet) yield return false; } done.RemoveAll(g => g.Told == null); Into(to, () => { Rec(Tag.Wake); _p.Num((ulong)done.Count); foreach (var g in done) _p.Num((ulong)g.Key); }); foreach (var g in done) { Into(to, () => { Rec(Tag.Ground); _p.Num((ulong)g.Key); _p.Raw(g.Told); }); yield return true; }
            for (var i = 0; i < many; i++) { var p = w.Patches[i]; var g = PlatOf(p.X, p.Y); if (g.Damp == null && w._folds.ContainsKey(g.Key)) Into(to, () => Soak(g, p, 0)); if (i % 20 == 0) yield return true; }
            Doing = "the rest"; for (var more = true; more; ) { var n = to.N; Into(to, Bones); more = to.N - n > Budget; yield return true; } Into(to, () => { Fires(); Heaps(4000); Mine(); Few(FastMatters, _fastWas, Tag.Fast, w); Rec(Tag.End); });
        }
        /// <summary>The beginning of a talk: which land this is. A guest can survey it while the rest is still on its way.</summary>
        internal void Greet(Quill to) { to.Num((ulong)w.Size); to.Int(w.Seed); to.Int(w.StartYear); to.Byte(w.Elder ? (byte)1 : (byte)0); to.Num((ulong)Body); to.Real(World.Dt); to.Raw(BitConverter.GetBytes(w.Time)); }
        void Into(Quill to, Action write) { _p.N = 0; _open = -1; write(); Shut(); to.Raw(_p.Span); }

        /// <summary>Roughly how many bytes the shadow takes. For tests.</summary>
        public string Hoard() => $"{_folk.Had} people, {_stock.Had} animals, {_houses.Had} houses, {_twigs.Count} trees, {_plats.Count} patches known, {_plats.Values.Count(g => g.Has != null)} of them whole, {_plats.Values.Sum(g => g.Told?.Length ?? 0) / 1024} KB of ground differences, {_frames.Count} broken houses, {_flames.Count} flames, {_scraps.Count} scraps";
        internal World WorldOf => w; internal Vector2 Spot => _at; internal Shade[] Shades => _t; internal object[] SlowWas => _slowWas; internal object[] FastWas => _fastWas; internal object[] SeatWas => _seatWas; internal double TimeWas { get => _time; set => _time = value; }
    }

    // ------------------------------------------------------------------ the guest's side

    /// <summary>
    /// A world that never ticks. It holds what the host tells and nothing else, so nobody but <see cref="Hear"/> may change it, except
    /// for the steps of one's own body, by <see cref="Walk"/>, while <see cref="Predict"/> is on.
    /// </summary>
    public sealed class Mirror
    {
        public readonly World W; /// <summary>The person we play. SEAT: also the seat to serve, W.Serve(...), before anything is drawn.</summary>
        public readonly int Body; internal uint Seq; static readonly Loom.Thing<Person> _own = new(true); static readonly Wire<Rel> _rel = Wire<Rel>.Of;
        /// <summary>Set once a message has made no sense. Nothing is heard any more after that; the only way on is to join again.</summary>
        public bool Broken; public string Why = ""; /// <summary>Things that were not as the host had told them. Nought, unless something here has changed the mirror.</summary>
        public int Drifted; public double Ms; public int Raw;
        /// <summary>True once the first news after joining has been taken in. Before that the picture may speak of things that are not there yet.</summary>
        public bool Ready { get; private set; } /// <summary>How many messages have been taken in and played.</summary>
        public uint Played => Seq;
        internal Mirror(World w, int body) { W = w; Body = body; }
        /// <summary>An empty world of the right size, to be filled with what the host has sent for joining.</summary>
        internal static Mirror Greeted(ref Eye e, Chart land)
        {
            var size = e.Upto(204800); var seed = (int)e.Int(); var year = (int)e.Int(); var elder = e.Byte() != 0; var body = e.Upto(1 << 24); var dt = e.Real(); var time = BitConverter.ToDouble(e.Raw(8)); if (size < 1024 || size % TileS != 0 || year is < 1500 or > 3000 || !(dt > 0 && dt < 100) || !double.IsFinite(time) || time < 0 || time > 1e10) throw new Garbled("a land that cannot be");
            Cal.First = year; SetSize(size); World.Dt = dt; var w = new World { Seed = seed, R = new Rng(seed), StartYear = year, Size = size, Elder = elder, Time = time, _keeper = -1, _wild = false, GoodsN = Goods.N, Poled = true, Outlined = true, Thick = true }; w._seats[0].Body = body; foreach (var m in SlowMatters.Concat(FastMatters)) m.Clear(w); foreach (var m in SeatMatters) m.Clear(SeatHeld(w, body)); if (land != null && land.Seed == seed && land.S == size && !elder) w.Chart = land; return new Mirror(w, body) { _building = true };
        }

        // ---- one's own body

        /// <summary>Whether we move our body ourselves, with <see cref="Walk"/>, and do not wait for the host. What the host says about it then goes to <see cref="Truth"/>, and place and heading here are left alone.</summary>
        public bool Predict { get => _predict; set { if (_predict == value) return; _predict = value; if (value) Hold(); else Release(); } } bool _predict;
        /// <summary>Our body as the host has it.</summary>
        public Person Truth => _me ?? W.P(Body); Person _me; Animal _horse; Vehicle _cart;
        void Hold() { var p = W.P(Body); if (p == null) return; _me = Copy(p); Saddle(); }
        static T Copy<T>(T of) where T : class, new() { var o = new T(); ((Loom.Thing<T>)Wire<T>.Of).Over(o, of); return o; }
        void Saddle() { if (_me == null) return; var a = W.An(_me.Riding); if (_horse != null && a?.Id != _horse.Id) { if (W.An(_horse.Id) is { } old) ((Loom.Thing<Animal>)Wire<Animal>.Of).Over(old, _horse); _horse = null; } if (a != null && _horse == null) _horse = Copy(a); var v = (uint)_me.Driving < (uint)W.Vehicles.Count ? W.Vehicles[_me.Driving] : null; if (_cart != null && v?.Id != _cart.Id) { if ((uint)_cart.Id < (uint)W.Vehicles.Count) ((Loom.Thing<Vehicle>)Wire<Vehicle>.Of).Over(W.Vehicles[_cart.Id], _cart); _cart = null; } if (v != null && _cart == null) _cart = Copy(v); }
        void Release() { if (_me != null && W.P(Body) is { } p) _own.Over(p, _me); if (_horse != null && W.An(_horse.Id) is { } a) ((Loom.Thing<Animal>)Wire<Animal>.Of).Over(a, _horse); if (_cart != null) ((Loom.Thing<Vehicle>)Wire<Vehicle>.Of).Over(W.Vehicles[_cart.Id], _cart); _me = null; _horse = null; _cart = null; }
        internal T Told<T>(T live) where T : class => !_predict || live == null ? null : live switch { Person p when p.Id == Body => _me as T, Animal a when _horse != null && a.Id == _horse.Id => _horse as T, Vehicle v when _cart != null && v.Id == _cart.Id => _cart as T, _ => null };
        /// <summary>Takes over what the host says about something we move ourselves, but not where it is.</summary>
        internal void Take<T>(T live, T told, Action over) { switch (live) { case Person p: { var (x, y, d, b, l) = (p.X, p.Y, p.Dir, p.In, p.Level); over(); (p.X, p.Y, p.Dir, p.In, p.Level) = (x, y, d, b, l); break; } case Animal a: { var (x, y, d) = (a.X, a.Y, a.Dir); over(); (a.X, a.Y, a.Dir) = (x, y, d); break; } case Vehicle v: { var (x, y, d, s) = (v.X, v.Y, v.Dir, v.Speed); over(); (v.X, v.Y, v.Dir, v.Speed) = (x, y, d, s); break; } default: over(); break; } }

        /// <summary>How far our own body is from where the host has it, and infinitely far when they are not in the same house or on the same floor.</summary>
        public float Gap => _me == null || W.P(Body) is not { } p ? 0 : p.In != _me.In || p.Level != _me.Level ? float.PositiveInfinity : Vector2.Distance(p.Pos, _me.Pos);
        /// <summary>Puts our body where the host has it, at once.</summary>
        public void Yield()
        {
            if (_me == null || W.P(Body) is not { } p) return; _own.Over(p, _me); p.LastX = p.X; p.LastY = p.Y; if (Mount is { } a) { ((Loom.Thing<Animal>)Wire<Animal>.Of).Over(a, _horse); a.LastX = a.X; a.LastY = a.Y; } if (Cart is { } v) { ((Loom.Thing<Vehicle>)Wire<Vehicle>.Of).Over(v, _cart); v.LastX = v.X; v.LastY = v.Y; } W.Vel = default; W.Pace = 0;
        }
        /// <summary>
        /// Our own next steps, by what the controls say, so that nobody has to wait for the host to see themselves walk. Once for every picture, after <see cref="Play"/>.
        /// Only steps: <see cref="World.MovePlayer"/> also fires guns, burns fuses and sets off dynamite, and must never be called on a mirror. Whatever
        /// a step does besides, such as running into a wall with an automobile, is undone here, for that is for the host to say.
        /// </summary>
        public void Walk(float dt)
        {
            if (!_predict || _me == null || !(dt > 0) || W.P(Body) is not { } p) return; var c = W.Ctl; if (_me.Lift > 0 || !W.Steers(W.Served)) { Yield(); return; }
            var (fx, toasts, busy, paying) = (W.Fx.Count, W.Toasts.Count, W.Busy, W.Paying); W.Paying = null; /* somebody in the air does not fall through a broken floor a second time */ p.Lift = 0.001f; p.Running = c.Run && !W.Blown && _me.Rest > 0.03f; var run = p.Running; var cart = Cart; var horse = Mount; if (cart != null) p.Health = 1e6f; /* only at the wheel, where it does not matter for the speed: whether a crash hurts is for the host to say */
            for (dt = MathF.Min(dt, 0.25f); dt > 1e-5f; ) { var h = MathF.Min(dt, 0.03f); dt -= h; if (cart != null) { if (cart.Kind == VehicleKind.Automobile && _cart.Fuel <= 0) { W.Vel = default; W.Pace = 0; break; } cart.Fuel = 9; W.Steer(p, cart, h); } else if (horse != null) W.Gallop(p, horse, h); else W.Stroll(p, h); }
            W.Busy = busy; W.Paying = paying; if (W.Fx.Count > fx) W.Fx.RemoveRange(fx, W.Fx.Count - fx); if (W.Toasts.Count > toasts) W.Toasts.RemoveRange(toasts, W.Toasts.Count - toasts); Take(p, _me, () => _own.Over(p, _me)); p.Running = run; if (_me.Pose is Pose.Stand or Pose.Walk) p.Pose = W.Vel.LengthSquared() > 0.05f ? Pose.Walk : Pose.Stand; p.LastX = p.X; p.LastY = p.Y;
            if (horse != null) { Take(horse, _horse, () => ((Loom.Thing<Animal>)Wire<Animal>.Of).Over(horse, _horse)); horse.LastX = horse.X; horse.LastY = horse.Y; } if (cart != null) { Take(cart, _cart, () => ((Loom.Thing<Vehicle>)Wire<Vehicle>.Of).Over(cart, _cart)); cart.LastX = cart.X; cart.LastY = cart.Y; }
        }

        // ---- hearing

        readonly List<(int what, int id)> _ask = new(); bool _lit, _sheds, _rails, _spans, _woods; int _lookId = -1; Dictionary<int, Rel> _known; readonly Dictionary<long, (byte h, byte f)> _flames = new();
        /// <summary>What to send back to the host, or null. Ask after every message.</summary>
        public byte[] Asks() => _ask.Count == 0 ? null : Teller.Asking(_ask);
        void Ask(int what, int id) { Drifted++; if (_ask.Count < 256 && !_ask.Contains((what, id))) _ask.Add((what, id)); }

        /// <summary>Takes in one message, in the order the host sent them. After it the world is one tick older and ready to be drawn.</summary>
        public Heard Hear(ReadOnlySpan<byte> m)
        {
            if (Broken) return Heard.Torn; var t0 = System.Diagnostics.Stopwatch.GetTimestamp(); var raw = Unwrap(m, Kind.News, Seq + 1, MostNews, out var len); if (raw == null) return Heard.Refused; Raw = len;
            try { var e = new Eye(raw.AsSpan(0, len)); Time(ref e); Begin(); Read(ref e); Finish(); Seq++; Ready = true; Ms = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds; return Heard.Fine; }
            catch (Exception x) when (x is not OutOfMemoryException) { Broken = true; Why = x is Garbled ? x.Message : x.GetType().Name + ": " + x.Message; return Heard.Torn; }
        }
        void Time(ref Eye e) { var f = e.Byte(); W.Time += World.Dt; if ((f & 1) != 0) { var t = BitConverter.ToDouble(e.Raw(8)); if (!double.IsFinite(t) || t < 0 || t > 1e10) throw new Garbled("a time that never comes"); W.Time = t; } if ((f & 2) != 0) { var d = e.Real(); if (!(d > 0 && d < 100)) throw new Garbled("a tick without a length"); World.Dt = d; } }
        /// <summary>What happens at the start of a tick in a world that lives: everybody notes where they stood, so that the picture can glide from there.</summary>
        void Begin()
        {
            Adopt(); foreach (var p in CollectionsMarshal.AsSpan(W.People)) { if (p == null) continue; Teller.Run(Told(p) ?? p, World.Dt); if (_predict && p.Id == Body) { p.PoseT = _me.PoseT; p.Cooldown = _me.Cooldown; continue; } p.LastX = p.X; p.LastY = p.Y; } foreach (var a in CollectionsMarshal.AsSpan(W.Animals)) if (a != null && a != Mount) { a.LastX = a.X; a.LastY = a.Y; } foreach (var v in CollectionsMarshal.AsSpan(W.Vehicles)) if (v != null && v != Cart) { v.LastX = v.X; v.LastY = v.Y; }
        }
        Animal Mount => _horse == null ? null : W.An(_horse.Id); Vehicle Cart => _cart == null || (uint)_cart.Id >= (uint)W.Vehicles.Count ? null : W.Vehicles[_cart.Id];
        /// <summary>Enters country that somebody has looked at for the first time. Its trees are not planted here: the host tells of them.</summary>
        internal void Adopt() { while (W._woken.TryDequeue(out var p)) { W.Patches.Add(p); W.Spoil(p); W.Season(p); p.New = null; } }
        Patch PatchAt(int key) { int x = key & 4095, y = key >> 12; if (x >= TileN || y >= TileN) throw new Garbled("ground beyond the edge of the world"); if (W.Peek(x, y) is { } p) return p; p = W.Wake(x, y); Adopt(); return p; }

        internal void Read(ref Eye e)
        {
            while (true) switch ((Tag)e.Byte())
            {
                case Tag.End: if (!e.End) throw new Garbled("something after the end"); return;
                case Tag.Count: { var s = Which(ref e); var n = e.Many(200); var had = s.Count(W); s.Size(W, n); if (n < had) Shrunk(s); break; }
                case Tag.Things: { var s = Which(ref e); long id = -1; while (true) { var d = e.Int(); if (d == 0) break; id += d; if (id < 0 || id > int.MaxValue) throw new Garbled("a number below nought"); s.Hear(this, ref e, (int)id); } break; }
                case Tag.Checks: { var s = Which(ref e); var n0 = s.Count(W); var from = e.Upto(n0); var n = e.Upto(n0 - from); for (var i = from; i < from + n; i += s.Bunch) { ulong h = Seq + 1; var to = Math.Min(i + s.Bunch, from + n); for (var k = i; k < to; k++) h = s.Sum(this, k, h); if (e.Byte() != (byte)(h >> 40)) for (var k = i; k < to; k++) Ask(s.At, k); } break; }
                case Tag.Slow: { var i = e.Upto(4095); var l = SlowMatters; var k = i & 1023; if (k >= l.Length) throw new Garbled("no such matter"); if (i >= 1024) l[k].Clear(W); if (i < 2048) l[k].Hear(ref e, W); Matter(l[k].Name); break; }
                case Tag.SlowCheck: { var l = SlowMatters; var i = e.Upto(l.Length - 1); if (e.Byte() != (byte)(Loom.Mix(l[i].SumOf(W), Seq + 1) >> 40)) Ask(Teller.AskMatter, i); break; }
                case Tag.Fast: { var l = FastMatters; var i = e.Upto(l.Length - 1); l[i].Hear(ref e, W); W.Lift(l[i].Name); break; }
                case Tag.Seat: { var l = SeatMatters; l[e.Upto(l.Length - 1)].Hear(ref e, SeatHeld(W, Body)); break; }
                case Tag.Own: { var id = e.Upto(W.People.Count - 1); if (id != Body) throw new Garbled("somebody else's body"); var p = W.People[id] ?? throw new Garbled("nobody"); if (_predict) { _me ??= Copy(p); var got = _own.Hear(ref e, _me) ?? throw new Garbled("nobody"); Take(p, got, () => _own.Over(p, got)); Saddle(); } else if (_own.Hear(ref e, p) != p) throw new Garbled("nobody"); After(p, id, 0); break; }
                case Tag.Bond: { var p = Somebody(ref e); p.Rels[Body] = _rel.Hear(ref e, p.Rels.GetValueOrDefault(Body)) ?? new Rel(); break; }
                case Tag.Known: { var p = Somebody(ref e); if (e.Byte() != 0 || p.Id != _lookId) { _known = null; _lookId = p.Id; } _known = Wire<Dictionary<int, Rel>>.Of.Hear(ref e, _known) ?? []; var mine = p.Rels.GetValueOrDefault(Body); p.Rels = new(_known); if (mine != null) p.Rels[Body] = mine; break; }
                case Tag.Leap: { var p = Somebody(ref e); if (p.Id != Body || !_predict) { p.LastX = p.X; p.LastY = p.Y; } break; }
                case Tag.NewTrees: { var from = e.Upto(W.Trees.Count); if (from != W.Trees.Count) throw new Garbled("trees that follow on nothing"); var n = e.Many(100); int x = 0, y = 0; W.Trees.EnsureCapacity(from + n); for (var i = 0; i < n; i++) { var t = new Tree { Id = from + i }; Twig.Hear(ref e, ref x, ref y).Put(t); W.Trees.Add(t); if (!t.Dead) W._tgrid[CIdx(t.X, t.Y)].Add(t.Id); if (t.Fire > 0) _lit = true; } break; }
                case Tag.Trees: { int x = 0, y = 0; long i = -1; while (true) { var d = e.Upto(1 << 28); if (d == 0) break; i += d; if (i >= W.Trees.Count) throw new Garbled("no such tree"); var t = W.Trees[(int)i]; var (cell, dead, fire) = (CIdx(t.X, t.Y), t.Dead, t.Fire); Twig.Hear(ref e, ref x, ref y).Put(t); var now = CIdx(t.X, t.Y); if (!dead && (t.Dead || now != cell)) W._tgrid[cell].Remove(t.Id); if (!t.Dead && (dead || now != cell)) W._tgrid[now].Add(t.Id); if (fire > 0 != t.Fire > 0 || t.Fire > 0 && dead != t.Dead) _lit = true; } break; }
                case Tag.TreeCheck: { var b = e.Upto(W.Trees.Count / Teller.TreeBunch); ulong h = Seq + 1; for (var i = b * Teller.TreeBunch; i < Math.Min(W.Trees.Count, (b + 1) * Teller.TreeBunch); i++) h = Loom.Mix(h, Twig.Of(W.Trees[i]).Sum); if (e.Byte() != (byte)(h >> 40)) Ask(Teller.AskTrees, b); break; }
                case Tag.Bones: Bones(ref e); break; case Tag.Flames: Flames(ref e); break; case Tag.FlamesGone: _flames.Clear(); _scraps.Clear(); W.Flames.Clear(); W.Rubble.Clear(); W.Heaps(); _lit = true; break; case Tag.Scraps: Scraps(ref e); break;
                case Tag.Shots: { var n = e.Upto(200); W.Bullets.Clear(); while (n-- > 0) { float G(ref Eye q, float per) => (float)(q.Int() / (double)per); var b = new Bullet { X = G(ref e, 64), Y = G(ref e, 64), Z = G(ref e, 64), DX = G(ref e, 1024), DY = G(ref e, 1024), DZ = G(ref e, 1024), Left = G(ref e, 4), By = (int)e.Int(), In = (int)e.Int(), Level = (int)e.Int() }; var f = e.Byte(); b.Dead = (f & 1) != 0; b.Blade = (f & 2) != 0; b.Hit = (f & 4) != 0; W.Bullets.Add(b); } break; }
                case Tag.Sounds: { var n = e.Upto(64); while (n-- > 0) { var f = new Fx((Fxk)e.Byte(), e.Int() / 32f, e.Int() / 32f, e.Real(), e.Real(), (int)e.Int()); if (W.Fx.Count < 512 && f.Kind <= Fxk.Whoosh) W.Fx.Add(f); } break; }
                case Tag.Toasts: { var n = e.Upto(64); while (n-- > 0) if (e.Text() is { } s) W.Toast(s); break; }
                case Tag.Ground: { var p = PatchAt(e.Upto(1 << 24)); Turf.Hear(ref e, p.C); W.Spoil(p); break; }
                case Tag.GroundWhole: { var p = PatchAt(e.Upto(1 << 24)); Turf.Hear(ref e, p.C); W.Spoil(p); break; }
                case Tag.GroundCheck: { var key = e.Upto(1 << 24); var p = PatchAt(key); if (BitConverter.ToUInt32(e.Raw(4)) != Teller.PrintOf(p.C)) Ask(Teller.AskGround, key); break; }
                case Tag.Damp: { var p = PatchAt(e.Upto(1 << 24)); Span<byte> b = stackalloc byte[Turf.Damps]; var mask = e.Byte(); if ((mask & 32) == 0) Turf.Read(p, b); else b.Clear(); for (var k = 0; k < 5; k++) if ((mask >> k & 1) != 0) for (var i = k * 16; i < k * 16 + 16; i++) b[i] += e.Byte(); Turf.Write(p, b); break; }
                case Tag.Land: if (_building) { if (W.Elder) for (var y = 0; y < TileN; y++) for (var x = 0; x < TileN; x++) { if (W.Peek(x, y) != null) continue; var p = new Patch(x, y); W.Put(p); W.Patches.Add(p); W.Spoil(p); } else W.WakeLand(); } else { if (W.RailX.Count == W.RailY.Count) W.IndexRail(); _rails = false; } break;
                case Tag.Wake: { var n = e.Many(52000); var l = new int[n]; for (var i = 0; i < n; i++) { l[i] = e.Upto(1 << 24); if ((l[i] & 4095) >= TileN || l[i] >> 12 >= TileN) throw new Garbled("ground beyond the edge of the world"); } Parallel.For(0, n, i => W.Wake(l[i] & 4095, l[i] >> 12)); Adopt(); break; }
                default: throw new Garbled("news of no known kind");
            }
        }
        static Strand Which(ref Eye e) { var l = Strands; return l[e.Upto(l.Length - 1)]; }
        Person Somebody(ref Eye e) => W.People[e.Upto(W.People.Count - 1)] ?? throw new Garbled("nobody");
        void Shrunk(Strand s) { if (s.Of == typeof(Building)) _sheds = true; }

        // ---- what follows from what was heard

        /// <summary>A number for how a building is built and furnished. When it changes the plan of its rooms has to be drawn up again.</summary>
        internal ulong Before(object o) => o is Building b ? Shape(b) : 0;
        static ulong Shape(Building b) { var h = Loom.Mix((ulong)b.Kind << 40 | (ulong)b.Tier << 32 | (uint)b.Seed, (ulong)(uint)b.X0 << 32 | (uint)b.Y0); h = Loom.Mix(h, (ulong)(uint)b.W << 40 | (ulong)(uint)b.D << 16 | (uint)b.Facing); h = Loom.Mix(h, (ulong)(uint)b.MeshVersion << 32 | (uint)b.Inner); h = Loom.Mix(h, (b.Project >= 0 ? 1ul : 0) | (b.Ruined ? 2ul : 0) | (b.Razed ? 4ul : 0) | (b.Strong is { Gate: true } ? 8ul : 0) | (ulong)(b.Falls?.Count ?? 0) << 8); h = Wire<float[]>.Of.Sum(b.Harm?.Fit, h); return Wire<List<FurnItem>>.Of.Sum(b.Own, h); }
        internal void After(object o, int id, ulong before)
        {
            switch (o)
            {
                case Person p: if (p.Aflame > 0) W._aflame.Add(id); else W._aflame.Remove(id); if (MathF.Abs(p.X - p.LastX) + MathF.Abs(p.Y - p.LastY) > 6 && !(_predict && id == Body)) { p.LastX = p.X; p.LastY = p.Y; } break;
                case Animal a: if (MathF.Abs(a.X - a.LastX) + MathF.Abs(a.Y - a.LastY) > 12 && a != Mount) { a.LastX = a.X; a.LastY = a.Y; } break; case Vehicle v: if (MathF.Abs(v.X - v.LastX) + MathF.Abs(v.Y - v.LastY) > 12 && v != Cart) { v.LastX = v.X; v.LastY = v.Y; } break;
                case Building b: if (Shape(b) != before) { b.Plan = null; if (!_building) { W._bgrid.Forget(id); W.IndexBuilding(b); } } if (b.Blaze is { } z && (z.Hot > 0 || z.Heat != null && z.Heat.Any(h => h > 0.02f))) W.Ablaze.Add(id); else W.Ablaze.Remove(id); if (b.Harm == null && W._heaps.Contains(id)) _woods = true; break;
                case Spur s: if (s.X != null && s.Y != null && s.X.Count == s.Y.Count) Measure(s); break;
            }
        }
        void Matter(string name) { switch (name) { case "RailX" or "RailY" or "RailH" or "StopS": _rails = true; break; case "Spans": _spans = true; break; } }
        internal bool _building;
        void Finish()
        {
            Adopt(); if (_sheds) { _sheds = false; W._bgrid.Clear(); foreach (var b in W.Buildings) W.IndexBuilding(b); } if (_rails) { _rails = false; if (W.RailX.Count == W.RailY.Count) W.IndexRail(); } if (_spans) { _spans = false; if (W.Spans != null) W.IndexDecks(); } if (_woods) { _woods = false; W.Heaps(); }
            if (_lit) { _lit = false; W.HotCell.Clear(); W.Torches.Clear(); foreach (ref readonly var f in CollectionsMarshal.AsSpan(W.Flames)) W.HotCell[CIdx(Xo(f.C), Yo(f.C))]++; foreach (var t in CollectionsMarshal.AsSpan(W.Trees)) if (t.Fire > 0 && !t.Dead) { W.Torches.Add(t.Id); W.HotCell[CIdx(t.X, t.Y)]++; } } W.Attend(); W.RebuildGrids();
        }
        /// <summary>After joining, once for all: what a loaded world works out for itself.</summary>
        internal void Settle() { _building = false; _lit = true; _rails = _spans = _sheds = true; W.ForgetGround(); Finish(); }

        void Bones(ref Eye e)
        {
            var id = e.Upto(W.Buildings.Count - 1); var b = W.Buildings[id]; var has = e.Byte(); if (has == 0) { if (b.Harm != null) b.Harm.F = null; return; } if (b.Harm is not { } h) throw new Garbled("the bones of a sound house"); var f = h.F ??= new Fabric(b); var c = f.Pack(); if (e.Upto(1 << 20) != c.Length) throw new Garbled("the bones of another house");
            for (var at = 0; ;) { at += e.Upto(c.Length); var n = e.Upto(c.Length); if (n == 0) break; if (at + n > c.Length) throw new Garbled("bones past the end"); e.Raw(n).CopyTo(c.AsSpan(at)); at += n; } f.Fill(c); f.Version = e.Upto(int.MaxValue); f.Stir = (int)e.Int(); f.Fallen = e.Upto(int.MaxValue); f.LeanL = (int)Math.Clamp(e.Int(), -1, f.Levels - 1); f.LeanS = (int)Math.Clamp(e.Int(), 0, 3); f.LeanA = e.Real(); f.LeanR = e.Real(); f.LeanTo = e.Real(); f.Toppled = e.Byte() != 0; var k = e.Byte(); f.Kicks.Clear(); while (k-- > 0) f.Kicks.Add((new(e.Real(), e.Real(), e.Real()), e.Real()));
        }
        void Flames(ref Eye e)
        {
            int x = e.Upto(S), y = e.Upto(S); while (true) { var c = e.Byte(); if (c == 0) break; if (c > 2) throw new Garbled("a flame neither lit nor out"); var a = x + e.Int(); var b = y + e.Int(); if (a < 0 || b < 0 || a >= S || b >= S) throw new Garbled("a flame beyond the edge of the world"); x = (int)a; y = (int)b; var i = y * Row + x; if (c == 1) _flames[i] = (e.Byte(), e.Byte()); else _flames.Remove(i); }
            if (e.Upto(int.MaxValue) != _flames.Count) Ask(Teller.AskFires, 0); W.Flames.Clear(); foreach (var (i, f) in _flames) W.Flames.Add(new Flame { C = i, Heat = f.h / 32f, Fuel = f.f / 32f, Vim = 1, By = -1 }); _lit = true;
        }
        /// <summary>The boards as the host has told them. The picture throws boards of its own and lays them into the world where they land; the next news puts the true ones in their place.</summary>
        internal readonly List<Scrap> _scraps = new();
        void Scraps(ref Eye e)
        {
            var l = _scraps; if (e.Byte() != 0) { int from = 0, to = 0; while (from < l.Count) { var keep = e.Upto(l.Count - from); for (var i = 0; i < keep; i++) l[to++] = l[from++]; var drop = e.Upto(l.Count - from); from += drop; if (keep + drop == 0) throw new Garbled("a heap that never ends"); } l.RemoveRange(to, l.Count - to); } var n = e.Upto(5000); if (l.Count + n > MaxRubble + 1000) throw new Garbled("too much rubble"); var span = MemoryMarshal.Cast<byte, Scrap>(e.Raw(n * Unsafe.SizeOf<Scrap>())); l.AddRange(span); if (e.Upto(int.MaxValue) != l.Count) Ask(Teller.AskFires, 0); W.Rubble.Clear(); W.Rubble.AddRange(l); W.Heaps();
        }

        // ---- ten messages a second, sixty pictures

        readonly ConcurrentQueue<byte[]> _in = new(); double _clock, _base = double.NaN, _late, _have = double.NaN, _acc; long _came; int _new; /// <summary>How many seconds the picture lags behind the newest news on purpose, so that a late message is not noticed, and how often there was nothing to show all the same.</summary>
        public double Lag { get; private set; } = 0.1; public int Starved; public int Waiting => _in.Count; /// <summary>How fast the picture runs just now; a little off one while the reserve is made up.</summary>
        public double Rate { get; private set; } = 1;
        /// <summary>Hands over a message as it comes in, on any thread. <see cref="Play"/> takes it in when its time has come.</summary>
        public void Put(byte[] m) { _in.Enqueue(m); Interlocked.Increment(ref _new); }
        /// <summary>
        /// Call once for every picture with the seconds since the last one. It takes in whatever is due and returns how far the picture
        /// is between the last two ticks, from 0 to 1, which is the alpha of Scene.Build. The reserve grows by itself when the line is uneven.
        /// </summary>
        public float Play(double dt)
        {
            dt = Math.Clamp(dt, 0, 0.5); _clock += dt; var tick = (double)World.Beat; for (var n = Interlocked.Exchange(ref _new, 0); n > 0; n--) { var late = _clock - _came++ * tick; if (double.IsNaN(_base)) _base = late; _base = Math.Min(_base + tick * 0.002, late); _late = Math.Max(_late * 0.9985, Math.Min(late - _base, 1)); }
            Lag = Math.Clamp(_late + 0.05, 0.06, 0.6); var have = _in.Count * tick + (tick - _acc); _have = double.IsNaN(_have) ? have : _have + (have - _have) * Math.Min(1, dt * 2); var over = _have - (Lag + tick / 2); if (Math.Abs(have - _have) > 0.6) _have = have; Rate = over > 0.35 ? 1 + over * 4 : 1 + Math.Clamp(over * 0.8, -0.12, 0.12);
            _acc += dt * Rate; while (_acc >= tick) { if (!_in.TryDequeue(out var m)) { _acc = tick; if (Ready) Starved++; break; } if (Hear(m) != Heard.Fine) { Broken = true; if (Why == "") Why = "a message was not the next one"; break; } _acc -= tick; } return (float)Math.Clamp(_acc / tick, 0, 1);
        }
    }

    // ------------------------------------------------------------------ for tests

    public void BirthForTest(Person mother) => Born(mother); public static byte[] SealForTest(byte[] raw, uint seq) => Wrap(new Quill(), raw, Kind.News, seq, 4, 16).ToArray(); public static byte[] UnsealForTest(byte[] m, uint seq, Kind k = Kind.News) { var b = Unwrap(m, k, seq, MostNews, out var n); return b?[..n]; } public static string MissingForTest() => string.Join(" ", _seatNames.Concat(_fastNames).Where(n => !SeatMatters.Concat(FastMatters).Any(m => m.Name == n)).Concat(Undecided()));
    /// <summary>What a guest does not have yet although it is so in the world of the host. Empty once the world has stood still for a whole round.</summary>
    public static List<string> Behind(Teller t)
    {
        var bad = new List<string>(); var w = t.WorldOf; w.Lay(t.Spot); foreach (var k in t.Shades) for (var i = 0; i < k.S.Count(w); i++) { var how = i >= k.Had ? "unknown" : k.Differ(w, i); /* the clocks everybody carries run on in the shadow while the world stands still */ if (how is not ("" or "PoseT" or "Cooldown" or "Cooldown PoseT")) bad.Add($"{k.S.Name} {i} ({how})"); } void Few(Loom.Matter[] l, object[] was, object of) { for (var i = 0; i < l.Length; i++) { var o = was[i]; if (l[i].Tell(new Quill(), of, ref o)) bad.Add(l[i].Name); } } Few(SlowMatters, t.SlowWas, w); Few(FastMatters, t.FastWas, w); Few(SeatMatters, t.SeatWas, SeatHeld(w, t.Body)); for (var i = 0; i < w.Trees.Count; i++) if (i >= t._twigs.Count || Twig.Of(w.Trees[i]).Sum != t._twigs[i]) bad.Add("tree " + i);
        foreach (var p in w.Patches) { if (!t._plats.TryGetValue(PKey(p.X, p.Y), out var g)) { bad.Add($"ground {p.X},{p.Y} unknown"); continue; } if (g.Busy) continue; var has = g.Has ?? Teller.Unfold(w, g); if (g.Has != null ? !Turf.Same(p.C, has) : Turf.Gist(p.C) != Turf.Gist(has)) bad.Add($"ground {p.X},{p.Y}"); } return bad;
    }
    /// <summary>Compares what a guest has with what the host believes they have, thing by thing. Returns what differs.</summary>
    public static List<string> Compare(Teller t, Mirror m)
    {
        var bad = new List<string>(); foreach (var k in t.Shades) { if (k.Had != k.S.Count(m.W)) { bad.Add($"{k.S.Name}: {k.S.Count(m.W)} where {k.Had} were told"); continue; } for (var i = 0; i < k.Had; i++) if (k.Sum(i, 5) != k.S.Sum(m, i, 5)) bad.Add($"{k.S.Name} {i}"); }
        void Few(Loom.Matter[] l, object[] was, object of) { for (var i = 0; i < l.Length; i++) if (l[i].Sum(was[i]) != l[i].SumOf(of)) bad.Add(l[i].Name); } Few(SlowMatters, t.SlowWas, m.W); Few(FastMatters, t.FastWas, m.W); Few(SeatMatters, t.SeatWas, SeatHeld(m.W, m.Body));
        if (t._twigs.Count != m.W.Trees.Count) bad.Add("trees: the number"); else for (var i = 0; i < t._twigs.Count; i++) if (Twig.Of(m.W.Trees[i]).Sum != t._twigs[i]) bad.Add("tree " + i); if (BitConverter.DoubleToInt64Bits(t.TimeWas) != BitConverter.DoubleToInt64Bits(m.W.Time)) bad.Add("the time");
        foreach (var g in t._plats.Values) { if (g.Busy) continue; if (m.W.Peek(g.X, g.Y) is not { } p) { if (g.Told != null) bad.Add($"patch {g.X},{g.Y} is missing"); continue; } var has = g.Has ?? Teller.Unfold(m.W, g); if (!Turf.Same(p.C, has.AsSpan(0, Turf.N))) bad.Add($"ground {g.X},{g.Y}"); if (g.Damp != null) { var b = new byte[Turf.Damps]; Turf.Read(p, b); if (!b.AsSpan().SequenceEqual(g.Damp)) bad.Add($"damp {g.X},{g.Y}"); } }
        foreach (var (id, f) in t._frames) if (m.W.B(id)?.Harm?.F?.Pack() is not { } c || !c.AsSpan().SequenceEqual(f.Cells)) bad.Add($"bones {id}"); if (t._flames.Count != m.W.Flames.Count || m.W.Flames.Any(f => !t._flames.TryGetValue(f.C, out var q) || q.H != Twig.Q(f.Heat, 32))) bad.Add($"flames {m.W.Flames.Count} for {t._flames.Count}"); if (!MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(t._scraps)).SequenceEqual(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(m._scraps)))) bad.Add("rubble"); return bad;
    }
}
