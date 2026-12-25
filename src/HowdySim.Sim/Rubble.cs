using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>One broken board or brick lying where it came to rest. It never moves again unless the floor under it goes.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)] public struct Scrap { public float X, Y, Z; public uint Q, C; public ushort HX, HY, HZ; public short B; }

/// <summary>The heaps that fallen houses leave behind, until somebody is paid to cart them off.</summary>
public sealed partial class World
{
    [JsonIgnore] public List<Scrap> Rubble = new(); public byte[] RubbleBin; [JsonIgnore] public int RubbleVersion; [JsonIgnore] public Action Packing; [JsonIgnore] readonly HashSet<int> _heaps = new(); const int MaxRubble = 9000;

    public static uint PackQ(Quaternion q) { uint B(float f) => (uint)(byte)(sbyte)Math.Clamp(MathF.Round(f * 127), -127, 127); return B(q.X) | B(q.Y) << 8 | B(q.Z) << 16 | B(q.W) << 24; }
    public static Quaternion OpenQ(uint q) { float F(int s) => (sbyte)(q >> s & 255) / 127f; return Quaternion.Normalize(new(F(0), F(8), F(16), F(24))); }

    /// <summary>Something has come to rest: it stays in the world and raises the heap a little where it lies.</summary>
    public void Rest(in Scrap s) { if (Rubble.Count >= MaxRubble) { Rubble.RemoveRange(0, 400); RubbleVersion++; } Rubble.Add(s); if (s.B >= 0 && s.B < Buildings.Count) Heap(Buildings[s.B], s); }
    const float PileEdge = 3;
    static int PileW(Building b) => (b.W + 6) * 2;
    void Heap(Building b, in Scrap s)
    {
        if (b.Harm is not { } h || s.Z > b.Z + 2.2f) return; _heaps.Add(b.Id); var w = PileW(b); var d = (b.D + 6) * 2; if (h.Pile == null || h.Pile.Length != w * d) h.Pile = new float[w * d]; var q = b.ToLocal(s.X, s.Y); float hx = s.HX * 0.002f, hy = s.HY * 0.002f, hz = s.HZ * 0.002f; var vol = 8 * hx * hy * hz * 1.7f; var dir = Vector3.Transform(Vector3.UnitX, OpenQ(s.Q)); var e = b.ToLocal(s.X + dir.X * hx, s.Y + dir.Y * hx) - q; var n = Math.Clamp((int)(hx * 4), 1, 6);
        for (var i = 0; i < n; i++) { var p = q + e * ((i + 0.5f) / n * 2 - 1); int x = (int)((p.X + PileEdge) * 2), y = (int)((p.Y + PileEdge) * 2); if (x < 0 || y < 0 || x >= w || y >= d) continue; ref var c = ref h.Pile[y * w + x]; c = MathF.Min(1.5f, c + vol / n / 0.25f); }
    }
    /// <summary>How deep the rubble is at a spot in a building's own measure.</summary>
    public static float PileAt(Building b, Vector2 q)
    {
        if (b.Harm?.Pile is not { } pile) return 0; var w = PileW(b); var d = pile.Length / w; float x = (q.X + PileEdge) * 2 - 0.5f, y = (q.Y + PileEdge) * 2 - 0.5f; int i = (int)MathF.Floor(x), j = (int)MathF.Floor(y); float fx = x - i, fy = y - j; float P(int a, int c) => a < 0 || c < 0 || a >= w || c >= d ? 0 : pile[c * w + a]; return Mx.Lerp(Mx.Lerp(P(i, j), P(i + 1, j), fx), Mx.Lerp(P(i, j + 1), P(i + 1, j + 1), fx), fy);
    }
    /// <summary>How high one stands on what is left of a house, or nothing where there is no heap.</summary>
    float? OnHeap(float x, float y)
    {
        foreach (var id in _heaps) { var b = Buildings[id]; if (!b.Ruined || !b.Contains(x, y, 2.5f)) continue; var q = b.ToLocal(x, y); var o = MathF.Max(MathF.Max(-q.X, q.X - b.W), MathF.Max(-q.Y, q.Y - b.D)); return Mx.Lerp(b.Z + Shell.Floor, HeightAt(x, y), Mx.Smooth(0, 0.6f, o)) + MathF.Min(0.7f, PileAt(b, q) * 0.8f); }
        return null;
    }
    /// <summary>Carries off as much of the heaps as has been worked away, and all of it once the place is whole again.</summary>
    public void SweepRubble()
    {
        if (Rubble.Count == 0) return; var n = Rubble.Count; Rubble.RemoveAll(s => { if (s.B < 0 || s.B >= Buildings.Count) return true; var h = Buildings[s.B].Harm; if (h == null || h.Heaped <= 0) return true; var left = h.Heap / h.Heaped; return left < 0.995f && Mx.Hash01((int)(s.Q & 0xFFFFFF), s.HX * 31 + s.B, 5) > left; }); if (Rubble.Count != n) Heaps();
    }
    void Heaps() { RubbleVersion++; foreach (var id in _heaps) if (Buildings[id].Harm is { } h) h.Pile = null; _heaps.Clear(); foreach (var s in CollectionsMarshal.AsSpan(Rubble)) if (s.B >= 0 && s.B < Buildings.Count) Heap(Buildings[s.B], s); }
    void PackRubble() { Packing?.Invoke(); RubbleBin = Rubble.Count == 0 ? null : MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(Rubble)).ToArray(); }
    void OpenRubble() { Rubble.Clear(); if (RubbleBin == null) return; Rubble.AddRange(MemoryMarshal.Cast<byte, Scrap>(RubbleBin)); RubbleBin = null; Heaps(); }
}
