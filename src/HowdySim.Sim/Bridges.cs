using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>A wagon bridge: one straight deck from firm ground on one bank to firm ground on the other.</summary>
public sealed class Span
{
    public int Id; public float X0, Y0, X1, Y1, Z0, Z1, Rise; public const float Half = 2.15f;
    [JsonIgnore] public Vector2 A => new(X0, Y0); [JsonIgnore] public Vector2 B => new(X1, Y1); [JsonIgnore] public float Len => Vector2.Distance(A, B); [JsonIgnore] public Vector2 Dir => Vector2.Normalize(B - A);
    /// <summary>How far along the deck and how far to the side of its middle a point is.</summary>
    public (float along, float aside) Local(Vector2 p) { var d = Dir; var q = p - A; return (Vector2.Dot(q, d), q.Y * d.X - q.X * d.Y); }
    /// <summary>The deck climbs from the bank, runs level over the water and comes down again on the far side.</summary>
    public float Z(float along) { var l = Len; var t = Mx.Sat(along / l); var ramp = Math.Min(0.5f, 5.5f / l); return Mx.Lerp(Z0, Z1, Mx.Smooth(0, 1, t)) + Rise * Mx.Smooth(0, ramp, t) * Mx.Smooth(0, ramp, 1 - t); }
}

public sealed partial class World
{
    public List<Span> Spans; [JsonIgnore] Dictionary<long, int> _deck = new();
    void IndexDecks() { _deck.Clear(); foreach (var s in Spans) Deck(s, c => _deck[c] = s.Id); }
    public Span SpanAt(float x, float y) => _deck.TryGetValue(Idx(x, y), out var i) ? Spans[i] : null;
    void Deck(Span s, Action<long> each)
    {
        int x0 = (int)(Math.Min(s.X0, s.X1) - 3), x1 = (int)(Math.Max(s.X0, s.X1) + 3), y0 = (int)(Math.Min(s.Y0, s.Y1) - 3), y1 = (int)(Math.Max(s.Y0, s.Y1) + 3); var len = s.Len;
        for (var y = y0; y <= y1; y++) for (var x = x0; x <= x1; x++) { if (!InMap(x, y)) continue; var (a, o) = s.Local(new(x + 0.5f, y + 0.5f)); if (a > -0.2f && a < len + 0.2f && MathF.Abs(o) <= Span.Half + 0.05f && Paving[y * Row + x] != (byte)Pave.Rail) each(y * Row + x); }
    }

    /// <summary>Firm, dry and open ground across the whole width of a deck.</summary>
    bool Bank(Vector2 p, Vector2 n)
    {
        for (var o = -2.4f; o <= 2.4f; o += 0.8f) { var q = p + n * o; int x = (int)q.X, y = (int)q.Y; if (!InMap(x, y)) return false; var i = y * Row + x; if (WaterD[i] > 0 || (Block[i] & (byte)~Blk.Steep) != 0 || H[i] < WaterZ + 0.22f) return false; } return true;
    }
    /// <summary>The best line over the river near a point: short, not too far off the road's own direction, with room on both banks.</summary>
    Span Cross(Vector2 mid, Vector2 dir)
    {
        Span best = null; var bs = float.MaxValue; var side = new Vector2(-dir.Y, dir.X);
        for (var k = -4; k <= 4; k++) for (var a = -8; a <= 8; a++)
        {
            var c = mid + side * (k * 5f); var ang = a * 0.15f; float cs = MathF.Cos(ang), sn = MathF.Sin(ang); var d = new Vector2(dir.X * cs - dir.Y * sn, dir.X * sn + dir.Y * cs); var n = new Vector2(-d.Y, d.X); if (!InMap((int)c.X, (int)c.Y) || WaterD[Idx(c.X, c.Y)] == 0) continue;
            float End(Vector2 way) { for (var t = 1f; t < 46; t += 0.5f) { var q = c + way * t; if (!InMap((int)q.X, (int)q.Y) || (Pave)Paving[Idx(q.X, q.Y)] == Pave.Rail || (Block[Idx(q.X, q.Y)] & (byte)(Blk.Wall | Blk.Thing)) != 0) return -1; if (Bank(q, n) && Bank(q + way, n) && Bank(q + way * 2.2f, n)) return t + 0.8f; } return -1; }
            var f = End(d); if (f < 0) continue; var b = End(-d); if (b < 0) continue; var len = f + b; var p0 = c - d * b; var p1 = c + d * f; float z0 = HeightAt(p0.X, p0.Y), z1 = HeightAt(p1.X, p1.Y); var s = len + MathF.Abs(a) * 0.9f + MathF.Abs(k) * 1.3f + MathF.Abs(z0 - z1) * 3 + MathF.Max(0, len - 30); if (s >= bs) continue;
            var near = false; for (var t = 0f; t <= len && !near; t += 1.5f) { var q = p0 + d * t; for (var o = -3f; o <= 3 && !near; o += 1.5f) near = Paving[Idx(q.X + n.X * o, q.Y + n.Y * o)] == (byte)Pave.Rail; } if (near) continue;
            bs = s; best = new Span { X0 = p0.X, Y0 = p0.Y, X1 = p1.X, Y1 = p1.Y, Z0 = z0 + 0.05f, Z1 = z1 + 0.05f, Rise = MathF.Max(0.22f, BridgeZ + 0.12f - (z0 + z1) / 2) };
        }
        return best;
    }

    /// <summary>Takes up every loose plank and builds a proper bridge wherever a road has to get over water, then leads the road onto it.</summary>
    public void BuildBridges()
    {
        Spans = new(); _deck.Clear(); var wasRoomy = _roomy; var loose = new List<long>(); foreach (var pt in Patches) for (var i = 0; i < pt.C.Length; i++) if (pt.C[i].Paving == (byte)Pave.Bridge) loose.Add(IdxOf(pt, i)); foreach (var i in loose) { SetPave(Xo(i), Yo(i), Pave.None); if (WaterD[i] > 24) Block[i] |= (byte)Blk.Water; }
        foreach (var r in Roads.OrderByDescending(r => Nodes[r.A].Town >= 0 && Nodes[r.B].Town >= 0).ToList())
        {
            for (var guard = 0; guard < (r.Trunk ? 90 : 6); guard++)
            {
                bool Wet(int i) { var p = r.P(i); if (r.Trunk && Chart != null && Chart.ShoreAt(p.X, p.Y).D > 4) return false; return (Block[Idx(p.X, p.Y)] & (byte)Blk.Water) != 0; }
                var from = -1; for (var i = 1; i < r.N - 1 && from < 0; i++) if (Wet(i)) from = i; if (from < 0) break; var to = from; while (to + 1 < r.N - 1 && (Wet(to + 1) || to + 2 < r.N - 1 && Wet(to + 2))) to++;
                var a = r.P(from - 1); var b = r.P(Math.Min(r.N - 1, to + 1)); var dir = b - a; if (dir.LengthSquared() < 0.1f) dir = Vector2.UnitX; dir = Vector2.Normalize(dir); var mid = (r.P(from) + r.P(to)) / 2; if (WaterD[Idx(mid.X, mid.Y)] == 0) mid = r.P(from);
                var s = Spans.Where(x => Vector2.Distance((x.A + x.B) / 2, mid) < 45).MinBy(x => Vector2.Distance((x.A + x.B) / 2, mid)); if (s == null) { s = Cross(mid, dir); if (s == null) { Straight(r, from, to); continue; } s.Id = Spans.Count; Spans.Add(s); Deck(s, c => { Block[c] &= (byte)~(Blk.Water | Blk.Steep); SetPave(Xo(c), Yo(c), Pave.Bridge); _deck[c] = s.Id; }); }
                var (p, q) = Vector2.Distance(a, s.A) <= Vector2.Distance(a, s.B) ? (s.A, s.B) : (s.B, s.A); var d = Vector2.Normalize(q - p); if (!Lead(r, from, to, p - d * 1.5f, q + d * 1.5f)) { Straight(r, from, to); }
            }
        }
        _roomy = wasRoomy; _legs = null;
    }
    /// <summary>Where there is no place for a bridge the road is only a ford: the points in the water are dropped and people find their own way round.</summary>
    void Straight(Road r, int from, int to) { r.PX.RemoveRange(from, to - from + 1); r.PY.RemoveRange(from, to - from + 1); r.Length = SegLen(r, 0, r.N - 1); }
    bool Lead(Road r, int from, int to, Vector2 p, Vector2 q)
    {
        for (var back = 5; back <= 45; back += 10)
        {
            int s = Math.Max(0, from - back), e = Math.Min(r.N - 1, to + back); while (s > 0 && (Block[Idx(r.PX[s], r.PY[s])] & (byte)Blk.Water) != 0) s--; while (e < r.N - 1 && (Block[Idx(r.PX[e], r.PY[e])] & (byte)Blk.Water) != 0) e++;
            var one = FindPath(r.P(s), p, false, 60000); var two = one == null ? null : FindPath(q, r.P(e), false, 60000); if (two == null || back < 45 && (WayLen(r.P(s), one) > 40 + Vector2.Distance(r.P(s), p) * 2 || WayLen(q, two) > 40 + Vector2.Distance(q, r.P(e)) * 2)) continue;
            var way = new List<Vector2>(one) { q }; way.AddRange(two); var x = new List<float>(); var y = new List<float>(); var last = r.P(s); foreach (var w in way) { var d = Vector2.Distance(last, w); if (d < 0.4f) continue; var n = Math.Max(1, (int)MathF.Round(d / 3)); for (var k = 1; k <= n; k++) { var v = Vector2.Lerp(last, w, k / (float)n); x.Add(v.X); y.Add(v.Y); } last = w; }
            var worn = Math.Max(Wear[Idx(r.PX[s], r.PY[s])], (byte)60); r.PX.RemoveRange(s + 1, e - s); r.PY.RemoveRange(s + 1, e - s); r.PX.InsertRange(s + 1, x); r.PY.InsertRange(s + 1, y); r.Length = SegLen(r, 0, r.N - 1); WearRoad(r, worn, worn > 150 ? 2 : 1, s, s + x.Count + 1); return true;
        }
        return false;
    }
}
