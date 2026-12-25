using System.Collections;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>One square metre of ground, with everything that can be known about it side by side.</summary>
public struct Cell { public float H; public byte Ground, Wear, Paving, Block, WaterD, Scorch, Lit, Spare; }
/// <summary>What grows and soaks on sixteen metres by sixteen.</summary>
public struct Damp { public float Grass, Moist, Snow, Fertile; }
/// <summary>What the search for a way has written on a square metre.</summary>
struct Trace { public float G; public int Stamp; public byte From; }
/// <summary>A tree that stands on a patch nobody has looked at before, on its way into the world's list.</summary>
public readonly record struct Sapling(float X, float Y, byte Kind, float Size);

/// <summary>
/// Sixty-four metres of country on a side. The land is far too big to keep in memory, so a patch is made from the seed the
/// first time anything looks at it, always the same, and stays from then on.
/// </summary>
public sealed class Patch(int x, int y)
{
    public const int N = 64;
    public readonly int X = x, Y = y; public readonly Cell[] C = new Cell[N * N]; public readonly Damp[] W = new Damp[16]; internal Trace[] M, M2; internal List<Sapling> New; internal ulong Born; public IReadOnlyList<Sapling> Unborn => New ?? [];
    /// <summary>True from a change until the picture has caught up.</summary>
    public bool Dirty; public bool Stirred;
    /// <summary>Degrees warmer or colder here than in the middle of the map.</summary>
    public float Warm;
    /// <summary>How much water stands on each sixteen metres by sixteen, 0 to 1. It is kept apart from <see cref="Damp"/>, whose bytes are what a save holds.</summary>
    public readonly float[] Pool = new float[16];
    /// <summary>A number that changes when anything on the patch does.</summary>
    internal ulong Print()
    {
        var s = MemoryMarshal.Cast<Cell, ulong>(C.AsSpan()); ulong a = 0x9E3779B97F4A7C15, b = 0xC2B2AE3D27D4EB4F, c = 0x165667B19E3779F9, d = 0x27D4EB2F165667C5; for (var i = 0; i + 3 < s.Length; i += 4) { a = (a ^ s[i]) * 0x9E3779B185EBCA87; b = (b ^ s[i + 1]) * 0x9E3779B185EBCA87; c = (c ^ s[i + 2]) * 0x9E3779B185EBCA87; d = (d ^ s[i + 3]) * 0x9E3779B185EBCA87; a ^= a >> 29; b ^= b >> 29; c ^= c >> 29; d ^= d >> 29; }
        return a + b * 31 + c * 961 + d * 29791;
    }
}

public sealed partial class World
{
    /// <summary>Metres a side. It belongs to the world that is open; there is only ever one.</summary>
    public static int S = 1536;
    /// <summary>The widest a world can be, and so the length of a row in every index of square metres. It never changes, so an index means the same place in every world.</summary>
    public const long Row = 1L << 18;
    /// <summary>The coarse net for grass, moisture and snow, sixteen metres to a square, and the length of its rows.</summary>
    public const int CS = 16, CRow = 1 << 14; public static int CN => S / CS;
    public const int TileS = Patch.N; public static int TileN => S / TileS;
    public static void SetSize(int s) { S = Math.Clamp(s / TileS * TileS, 1024, 204800); }
    public static int Xo(long c) => (int)(c & (Row - 1));
    public static int Yo(long c) => (int)(c >> 18);

    // two levels: two kilometres on a side, then patches within
    readonly Patch[][] _regions = new Patch[1 << 14][]; readonly object[] _waking = [.. Enumerable.Range(0, 64).Select(_ => new object())]; readonly ConcurrentQueue<Patch> _woken = new();
    /// <summary>Every patch that anything has ever looked at, in the order in which they were first seen.</summary>
    [JsonIgnore] public readonly List<Patch> Patches = new();
    /// <summary>Patches whose picture is out of date.</summary>
    [JsonIgnore] public readonly List<Patch> Soiled = new();
    [JsonIgnore] int _keeper;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Patch PatchOf(long c) { var r = _regions[(int)(c >> 29) << 7 | (int)(c >> 11) & 127]; return r?[(int)(c >> 24 & 31) << 5 | (int)(c >> 6) & 31] ?? Wake((int)(c >> 6) & 4095, (int)(c >> 24)); }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Within(long c) => (int)(c >> 18 & 63) << 6 | (int)c & 63;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref Cell At(long c) => ref PatchOf(c).C[Within(c)];
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    ref Damp DampAt(int c) { int x = c & CRow - 1, y = c >> 14; var p = _regions[y >> 7 << 7 | x >> 7]?[(y >> 2 & 31) << 5 | x >> 2 & 31] ?? Wake(x >> 2, y >> 2); return ref p.W[(y & 3) << 2 | x & 3]; }
    /// <summary>The patch at this place in the net of patches, if anybody has been there.</summary>
    public Patch Peek(int px, int py) => (uint)px < 4096 && (uint)py < 4096 ? _regions[py >> 5 << 7 | px >> 5]?[(py & 31) << 5 | px & 31] : null;

    /// <summary>What a patch would look like that nobody has seen yet, without entering it in the books. For drawing maps.</summary>
    public Patch Sight(int px, int py) { var p = new Patch(px, py); Make(p); return p; }
    /// <summary>Makes a patch that nobody has seen yet. Any thread may ask; its trees are entered in the books by the thread that runs the world.</summary>
    public Patch Wake(int px, int py)
    {
        lock (_waking[(py & 7) << 3 | px & 7])
        {
            if (Peek(px, py) is { } old) return old; var p = new Patch(px, py); Make(p); p.Born = p.Print(); Put(p); _woken.Enqueue(p); return p;
        }
    }
    void Put(Patch p) { ref var r = ref _regions[p.Y >> 5 << 7 | p.X >> 5]; if (r == null) Interlocked.CompareExchange(ref r, new Patch[1024], null); Volatile.Write(ref r[(p.Y & 31) << 5 | p.X & 31], p); }

    /// <summary>Enters newly made country in the books. Only the thread that runs the world may do it.</summary>
    void Settle1() { if (!_woken.IsEmpty && _keeper == Environment.CurrentManagedThreadId) Adopt(); }
    /// <summary>True once the wild beasts have been let loose. Country first seen after that brings its own.</summary>
    bool _wild; readonly List<Patch> _strange = new(); bool _adopting;
    void Adopt()
    {
        while (_woken.TryDequeue(out var p))
        {
            Patches.Add(p); Spoil(p); Season(p); if (_wild) _strange.Add(p); if (p.New == null) continue;
            /* saplings */ foreach (var s in p.New) { var t = new Tree { Id = Trees.Count, X = s.X, Y = s.Y, Kind = s.Kind, Size = s.Size }; Trees.Add(t); _tgrid[CIdx(s.X, s.Y)].Add(t.Id); } p.New = null;
        }
        if (_strange.Count > 0 && !_adopting) { _adopting = true; for (var i = 0; i < _strange.Count; i++) Wildlife(_strange[i]); _strange.Clear(); _adopting = false; }
    }
    public void Spoil(Patch p) { if (p.Dirty) return; p.Dirty = true; lock (Soiled) Soiled.Add(p); }

    // the layers, so that the rest of the code can speak of one thing at a time
    [JsonIgnore] public HLayer H => new(this); [JsonIgnore] public GroundLayer Ground => new(this); [JsonIgnore] public WearLayer Wear => new(this); [JsonIgnore] public PavingLayer Paving => new(this); [JsonIgnore] public BlockLayer Block => new(this); [JsonIgnore] public WaterLayer WaterD => new(this); [JsonIgnore] public ScorchLayer Scorch => new(this); [JsonIgnore] public LitLayer Lit => new(this);
    [JsonIgnore] public GrassLayer Grass => new(this); [JsonIgnore] public MoistLayer Moist => new(this); [JsonIgnore] public SnowLayer Snow => new(this); [JsonIgnore] public FertileLayer Fertile => new(this);
    public readonly struct HLayer(World w) { public ref float this[long c] { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => ref w.At(c).H; } }
    public readonly struct GroundLayer(World w) { public ref byte this[long c] { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => ref w.At(c).Ground; } }
    public readonly struct WearLayer(World w) { public ref byte this[long c] { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => ref w.At(c).Wear; } }
    public readonly struct PavingLayer(World w) { public ref byte this[long c] { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => ref w.At(c).Paving; } }
    public readonly struct BlockLayer(World w) { public ref byte this[long c] { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => ref w.At(c).Block; } }
    public readonly struct WaterLayer(World w) { public ref byte this[long c] { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => ref w.At(c).WaterD; } }
    public readonly struct ScorchLayer(World w) { public ref byte this[long c] { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => ref w.At(c).Scorch; } }
    public readonly struct LitLayer(World w) { public ref byte this[long c] { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => ref w.At(c).Lit; } }
    public readonly struct GrassLayer(World w) { public ref float this[int c] => ref w.DampAt(c).Grass; }
    public readonly struct MoistLayer(World w) { public ref float this[int c] => ref w.DampAt(c).Moist; }
    public readonly struct SnowLayer(World w) { public ref float this[int c] => ref w.DampAt(c).Snow; }
    public readonly struct FertileLayer(World w) { public ref float this[int c] => ref w.DampAt(c).Fertile; }
    /// <summary>An average over all the country anybody has seen.</summary>
    public float Mean(Func<Damp, float> of) { double sum = 0; var n = 0; foreach (var p in Patches) foreach (ref readonly var d in p.W.AsSpan()) { sum += of(d); n++; } return n > 0 ? (float)(sum / n) : 0; }
    /// <summary>Every square metre anybody has seen, with its index.</summary>
    public IEnumerable<(long c, Cell q)> Cells() { foreach (var p in Patches) for (var i = 0; i < p.C.Length; i++) yield return (IdxOf(p, i), p.C[i]); }
    public static long IdxOf(Patch p, int i) => ((long)p.Y * 64 + (i >> 6)) * Row + p.X * 64 + (i & 63);
}

/// <summary>Lists of who is where, by the sixteen metre square. Only squares with somebody in them take any room.</summary>
public sealed class Bins
{
    readonly List<int>[][] _b = new List<int>[1 << 16][]; readonly List<int> _used = new(); static readonly List<int> Nobody = new();
    /// <summary>The list for a square, made if there is none yet.</summary>
    public List<int> this[int c]
    {
        get { int x = c & World.CRow - 1, y = c >> 14; ref var b = ref _b[y >> 6 << 8 | x >> 6]; b ??= new List<int>[4096]; ref var l = ref b[(y & 63) << 6 | x & 63]; if (l == null) { l = new List<int>(4); _used.Add(c); } return l; }
    }
    /// <summary>Empties the squares that somebody was in. Whoever wanders about would leave ever more empty lists behind, so those are given up after a while.</summary>
    public void Sweep() { if (_used.Count < 6000) { Clear(); return; } foreach (var c in _used) { int x = c & World.CRow - 1, y = c >> 14; _b[y >> 6 << 8 | x >> 6][(y & 63) << 6 | x & 63] = null; } _used.Clear(); }
    /// <summary>The list for a square, to read only.</summary>
    public List<int> Look(int c) { int x = c & World.CRow - 1, y = c >> 14; return _b[y >> 6 << 8 | x >> 6]?[(y & 63) << 6 | x & 63] ?? Nobody; }
    public void Clear() { foreach (var c in CollectionsMarshal.AsSpan(_used)) Look(c).Clear(); }
    public void Forget(int id) { foreach (var c in _used) Look(c).Remove(id); }
}

/// <summary>Counts by the sixteen metre square, for things that are nearly everywhere none.</summary>
public sealed class Tally : IEnumerable<KeyValuePair<int, int>>
{
    readonly Dictionary<int, int> _n = new();
    public int this[int c] { get => _n.GetValueOrDefault(c); set { if (value <= 0) _n.Remove(c); else _n[c] = value; } }
    public void Clear() => _n.Clear(); public int Count => _n.Count;
    public Dictionary<int, int>.Enumerator GetEnumerator() => _n.GetEnumerator(); IEnumerator<KeyValuePair<int, int>> IEnumerable<KeyValuePair<int, int>>.GetEnumerator() => _n.GetEnumerator(); IEnumerator IEnumerable.GetEnumerator() => _n.GetEnumerator();
}

/// <summary>A big square table of which only the parts in use take any room.</summary>
sealed class Sparse<T>(int bits)
{
    readonly T[][] _p = new T[1 << 2 * (bits - 6)][]; readonly int _bits = bits;
    public ref T this[int c] { get { int x = c & (1 << _bits) - 1, y = c >> _bits; ref var p = ref _p[y >> 6 << _bits - 6 | x >> 6]; p ??= new T[4096]; return ref p[(y & 63) << 6 | x & 63]; } }
    public void Clear() { foreach (var p in _p) if (p != null) Array.Clear(p); }
}
