using System.Numerics;
using System.Runtime.InteropServices;
using Brutal.VulkanApi;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>
/// The ground on the card. It holds only a square of country around the camera, and that square wraps: a place keeps its
/// spot in the pictures for as long as it lies inside, and what comes in at one side takes the room of what went out at the other.
/// </summary>
public sealed unsafe partial class Renderer
{
    /// <summary>Metres a side of the square on the card. The shaders know the same number.</summary>
    public const int Win = 1024; const int WinT = Win / 64, WinC = Win / 16;
    /// <summary>Whether water stands anywhere on the ground that is on the card.</summary>
    bool _anyWet => _kSweep - _wetAt <= WinT * WinT + 64; int _wetAt = -99999;
    readonly (int x, int y)[] _slots = new (int, int)[WinT * WinT]; (int x, int y) _mid = (-9999, 0); readonly List<(int x, int y)> _due = new(), _up = new(); readonly HashSet<(int x, int y)> _smudge = new(); readonly byte[] _kb = new byte[WinC * WinC * 4]; Task _asking; int _kSweep;

    static int Slot(int tx, int ty) => (ty & WinT - 1) * WinT + (tx & WinT - 1);
    bool Held(int tx, int ty) => _slots[Slot(tx, ty)] == (tx, ty);
    static bool Real(int tx, int ty) => (uint)tx < World.TileN && (uint)ty < World.TileN;
    static (int x, int y) TileAt(Vector3 p) => ((int)MathF.Floor(p.X / 64), (int)MathF.Floor(p.Y / 64));

    /// <summary>Puts a world's ground on the card. Called again when another world is loaded.</summary>
    public void LoadGround(World w, Vector3 focus)
    {
        _asking?.Wait(); _asking = null; _smudge.Clear(); _mid = TileAt(focus); Reckon(true); var all = _due.ToArray(); _due.Clear(); var hs = new float[Win * Win]; var cs = new byte[Win * Win * 4];
        Parallel.ForEach(all, t =>
        {
            Span<float> h = stackalloc float[4096]; var c = new byte[4096 * 4]; Heights(w, t.x, t.y, h); Control(w, t.x, t.y, c); int x0 = (t.x & WinT - 1) * 64, y0 = (t.y & WinT - 1) * 64;
            for (var j = 0; j < 64; j++) { h.Slice(j * 64, 64).CopyTo(hs.AsSpan((y0 + j) * Win + x0)); c.AsSpan(j * 256, 256).CopyTo(cs.AsSpan(((y0 + j) * Win + x0) * 4)); }
        });
        foreach (var t in all) { _slots[Slot(t.x, t.y)] = t; Coarse(w, t.x, t.y); }
        G.Device.WaitIdle(); G.DestroyImage(_height); G.DestroyImage(_ctl); G.DestroyImage(_coarse);
        _height = G.CreateTexture(Win, Win, VkFormat.R32SFloat, MemoryMarshal.AsBytes(hs.AsSpan())); _ctl = G.CreateTexture(Win, Win, VkFormat.R8G8B8A8UNorm, cs); _coarse = G.CreateTexture(WinC, WinC, VkFormat.R8G8B8A8UNorm, _kb); WriteSets(); foreach (var p in w.Soiled) p.Dirty = false; w.Soiled.Clear();
    }

    /// <summary>Lists what ought to be on the card and is not, nearest first.</summary>
    void Reckon(bool all)
    {
        _due.Clear(); for (var y = _mid.y - WinT / 2; y < _mid.y + WinT / 2; y++) for (var x = _mid.x - WinT / 2; x < _mid.x + WinT / 2; x++) if (all || !Held(x, y)) _due.Add((x, y));
        _due.Sort((a, b) => Far(b).CompareTo(Far(a))); // the nearest last, where they are cheap to take
    }
    int Far((int x, int y) t) => Math.Max(Math.Abs(t.x - _mid.x), Math.Abs(t.y - _mid.y));

    /// <summary>How high the ground is on one tile. Beyond the edge of the map the last metre goes on for ever.</summary>
    static void Heights(World w, int tx, int ty, Span<float> to)
    {
        if (Real(tx, ty)) { var c = w.PatchOf(World.Idx(tx * 64, ty * 64)).C; for (var i = 0; i < 4096; i++) to[i] = c[i].H; return; }
        for (var i = 0; i < 4096; i++) to[i] = w.H[Edge(tx * 64 + (i & 63), ty * 64 + (i >> 6))];
    }
    static long Edge(int x, int y) => Math.Clamp(y, 0, World.S - 1) * World.Row + Math.Clamp(x, 0, World.S - 1);

    static void Control(World w, int tx, int ty, Span<byte> b)
    {
        static void One(in Cell q, Span<byte> b, int o) { b[o] = (byte)(q.Ground & 7 | (q.Scorch == 255 ? 31 : (q.Scorch * 30 + 127) / 254) << 3); b[o + 1] = q.Wear; b[o + 2] = q.Paving; b[o + 3] = q.WaterD; }
        if (!Real(tx, ty)) { for (var i = 0; i < 4096; i++) One(w.At(Edge(tx * 64 + (i & 63), ty * 64 + (i >> 6))), b, i * 4); return; }
        int x0 = tx * 64, y0 = ty * 64; var c = w.PatchOf(World.Idx(x0, y0)).C; for (var i = 0; i < 4096; i++) One(c[i], b, i * 4);
        // under a house that has burnt the same place says how black it is there; walls, floors and furniture look it up
        foreach (var h in w.Buildings)
        {
            if (h.Blaze is not { } z || h.X0 + h.WX <= x0 || h.Y0 + h.WY <= y0 || h.X0 >= x0 + 64 || h.Y0 >= y0 + 64) continue; for (var y = Math.Max(y0, h.Y0); y < Math.Min(y0 + 64, h.Y0 + h.WY); y++) for (var x = Math.Max(x0, h.X0); x < Math.Min(x0 + 64, h.X0 + h.WX); x++) { var q = h.ToLocal(x + 0.5f, y + 0.5f); var k = 0f; for (var l = 0; l <= z.Levels; l++) k = MathF.Max(k, z.Black(l, (int)q.X, (int)q.Y)); var o = ((y - y0) * 64 + x - x0) * 4; b[o] = (byte)(b[o] & 7 | (int)(k * 30) << 3); }
        }
    }
    /// <summary>Grass, moisture and snow of one tile, into the copy kept here.</summary>
    void Coarse(World w, int tx, int ty)
    {
        var p = w.Peek(Math.Clamp(tx, 0, World.TileN - 1), Math.Clamp(ty, 0, World.TileN - 1)); if (p == null) return; int x0 = (tx & WinT - 1) * 4, y0 = (ty & WinT - 1) * 4, ox = tx < 0 ? 0 : tx >= World.TileN ? 3 : -1, oy = ty < 0 ? 0 : ty >= World.TileN ? 3 : -1;
        for (var y = 0; y < 4; y++) for (var x = 0; x < 4; x++) { ref readonly var d = ref p.W[(oy < 0 ? y : oy) * 4 + (ox < 0 ? x : ox)]; var o = ((y0 + y) * WinC + x0 + x) * 4; _kb[o] = (byte)(Mx.Sat(d.Grass) * 255); _kb[o + 1] = (byte)(Mx.Sat(d.Moist) * 255); _kb[o + 2] = (byte)(Mx.Sat(d.Snow) * 255); var pool = p.Pool[(oy < 0 ? y : oy) * 4 + (ox < 0 ? x : ox)]; _kb[o + 3] = (byte)(pool * 255); if (pool > 0.02f) _wetAt = _kSweep; }
    }

    /// <summary>A house has grown blacker: its patch of the ground picture is sent again, without touching the grass on it.</summary>
    public void Smudge(Building b) { for (var y = b.Y0 / 64; y <= (b.Y0 + b.WY) / 64; y++) for (var x = b.X0 / 64; x <= (b.X0 + b.WX) / 64; x++) _smudge.Add((x, y)); }

    /// <summary>Copies ground to the card: what has changed at once, what comes into the square before anybody can see it, and the rest of the visible ground a tile at a time.</summary>
    void Ground(World w, Vector3 focus, List<Vector2> tiles)
    {
        var up = _up; up.Clear(); var mid = TileAt(focus); if (mid != _mid) { _mid = mid; Reckon(false); }
        for (var i = w.Soiled.Count - 1; i >= 0 && up.Count < 48; i--) { var p = w.Soiled[i]; w.Soiled.RemoveAt(i); p.Dirty = false; if (Held(p.X, p.Y)) up.Add((p.X, p.Y)); }
        foreach (var t in _smudge) if (Held(t.x, t.y) && !up.Contains(t)) up.Add(t); _smudge.Clear();
        if (_due.Count > 0)
        {
            // what is in the picture, and one tile round it, cannot wait
            var see = 2; foreach (var t in tiles) see = Math.Max(see, Math.Max(Math.Abs((int)t.X / 64 - mid.x), Math.Abs((int)t.Y / 64 - mid.y)) + 1); var spare = 6; List<(int x, int y)> asleep = null;
            for (var i = _due.Count - 1; i >= 0; i--)
            {
                var t = _due[i]; var must = Far(t) <= see; if (!must && spare <= 0) break; if (!must && w.Peek(Math.Clamp(t.x, 0, World.TileN - 1), Math.Clamp(t.y, 0, World.TileN - 1)) == null) { if (Far(t) <= 7) (asleep ??= new()).Add(t); if (asleep?.Count > 24) break; continue; }
                if (!must) spare--; _due.RemoveAt(i); _slots[Slot(t.x, t.y)] = t; Coarse(w, t.x, t.y); if (!up.Contains(t)) up.Add(t);
            }
            if (asleep != null && _asking is null or { IsCompleted: true }) _asking = Task.Run(() => { foreach (var t in asleep) w.Wake(Math.Clamp(t.x, 0, World.TileN - 1), Math.Clamp(t.y, 0, World.TileN - 1)); });
        }
        if (tiles.Count > 0) { var t = tiles[_sweep++ % tiles.Count]; if (!up.Contains(((int)t.X / 64, (int)t.Y / 64))) up.Add(((int)t.X / 64, (int)t.Y / 64)); }
        Reserve(up.Count * (4096 * 8 + 512) + _kb.Length + 256); To(_height, Rd, Td); To(_ctl, Rd, Td); To(_coarse, Rd, Td); var ring = G.Current.Ring.Handle;
        foreach (var (tx, ty) in up)
        {
            if (!Held(tx, ty)) continue; // another tile has taken its place on the card since it was listed
            int x = (tx & WinT - 1) * 64, y = (ty & WinT - 1) * 64; Heights(w, tx, ty, G.RingAlloc<float>(4096, out var ho)); Gpu.CopyToImage(_c, ring, ho, _height.Handle, x, y, 64, 64, 64);
            Control(w, tx, ty, G.RingAlloc<byte>(4096 * 4, out var co)); Gpu.CopyToImage(_c, ring, co, _ctl.Handle, x, y, 64, 64, 64);
        }
        for (var i = 0; i < 32; i++) { var t = _slots[_kSweep++ & WinT * WinT - 1]; Coarse(w, t.x, t.y); }
        _kb.CopyTo(G.RingAlloc<byte>(_kb.Length, out var ko)); Gpu.CopyToImage(_c, ring, ko, _coarse.Handle, 0, 0, WinC, WinC, WinC);
        To(_height, Td, Rd); To(_ctl, Td, Rd); To(_coarse, Td, Rd);
    }
}
