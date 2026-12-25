using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>Finding the way, and the roads that form because people keep finding the same one.</summary>
public sealed partial class World
{
    [JsonIgnore] int _gen; // counties are laid out side by side on several threads, so every search has a number and a queue of its own
    [ThreadStatic] static PriorityQueue<long, float> _queue;
    [JsonIgnore] bool _ford; /* somebody is looking for a place to wade across, not for a place to build a bridge */
    [JsonIgnore] public int PathBudget; [JsonIgnore] public long PathNodes, PathMiss, PathMissNodes; [JsonIgnore] public Dictionary<string, (int n, long nodes)> PathWho = new(); [JsonIgnore] public List<string> PathLog = new();
    static readonly int[] DX = [1, -1, 0, 0, 1, 1, -1, -1], DY = [0, 0, 1, -1, 1, -1, 1, -1];

    /// <summary>How hard a cell is to cross. Worn and paved ground is quicker, which is what makes trails form.</summary>
    public float Cost(long i, bool build) => Cost(ref At(i), build);
    static float Cost(ref Cell q, bool build)
    {
        var b = (Blk)q.Block; var p = (Pave)q.Paving;
        if ((b & (Blk.Wall | Blk.Thing | Blk.Fence)) != 0) return -1;
        if (p == Pave.Bridge) return 0.6f;
        if ((b & Blk.Water) != 0) return build && p != Pave.Rail ? 9f : -1; // nobody walks the trestle
        var c = (Soil)q.Ground switch { Soil.Forest => 1.35f, Soil.Rock => 1.5f, Soil.Tilled => 2.6f, Soil.Desert => 1.1f, Soil.Bank => 1.3f, _ => 1.15f };
        if ((b & Blk.Steep) != 0) c += 2.5f;
        c -= q.Wear * (0.55f / 255f);
        if (p is Pave.Dirt or Pave.Cobble or Pave.Flag) c = 0.55f; else if (p == Pave.Board) c = 0.6f; else if (p == Pave.Rail) c = 1.6f;
        return c;
    }

    /// <summary>A* over the metre grid. Returns world points, smoothed, or null if there is no way through.</summary>
    public List<Vector2> FindPath(Vector2 a, Vector2 b, bool build = false, int maxNodes = 60000, float greed = 1.55f, bool near = false)
    {
        int sx = Math.Clamp((int)a.X, 0, S - 1), sy = Math.Clamp((int)a.Y, 0, S - 1), gx = Math.Clamp((int)b.X, 0, S - 1), gy = Math.Clamp((int)b.Y, 0, S - 1);
        var start = sy * Row + sx; var goal = gy * Row + gx;
        if (start == goal) return [b];
        if (Cost(goal, build) < 0) { if (!NearestOpen(ref gx, ref gy, 4)) return null; goal = gy * Row + gx; b = new(gx + 0.5f, gy + 0.5f); if (start == goal) return [b]; }
        var far = Math.Max(Math.Abs(gx - sx), Math.Abs(gy - sy)); if (!build && !_roomy && !near && far > 56 && Corridor(sx, sy, gx, gy)) { if (Search(a, b, start, goal, gx, gy, build, maxNodes, 1.45f, true) is { } quick) return quick; if (maxNodes <= 16000) return null; maxNodes = Math.Min(maxNodes, 90000); }
        return Search(a, b, start, goal, gx, gy, build, maxNodes, greed, false);
    }
    List<Vector2> Search(Vector2 a, Vector2 b, long start, long goal, int gx, int gy, bool build, int maxNodes, float greed, bool lane)
    {
        var aside = _aside; var net = Net_;         int sx = Xo(start), sy = Yo(start); var gen = Interlocked.Add(ref _gen, 2); var open = _queue ??= new(4096); open.Clear(); MarkAt(start) = new Trace { G = 0, Stamp = gen, From = 255 };
        const float min = 0.55f;
        float Est(int x, int y) { int dx = Math.Abs(x - gx), dy = Math.Abs(y - gy); return (Math.Max(dx, dy) + 0.414f * Math.Min(dx, dy)) * min * greed; }
        open.Enqueue(start, Est(sx, sy)); var n = 0; var found = false;
        while (open.TryDequeue(out var c, out _))
        {
            if (c == goal) { found = true; break; }
            int cx = Xo(c), cy = Yo(c); ref var mc = ref MarkAt(c); if (mc.Stamp == gen + 1) continue; mc.Stamp = gen + 1; var gc = mc.G; var hc = At(c).H;
            if (++n > maxNodes) break; if (aside && (n & 63) == 0) Pause();
            for (var k = 0; k < 8; k++)
            {
                int nx = cx + DX[k], ny = cy + DY[k]; if ((uint)nx >= (uint)S || (uint)ny >= (uint)S || lane && net.Way[(ny >> 3) * RRow + (nx >> 3)].Lane != net.LaneGen) continue;
                var i = ny * Row + nx; var pt = PatchOf(i); var at = Within(i); ref var m = ref (aside ? pt.M2 ??= Sheet() : pt.M ??= Sheet())[at]; if (m.Stamp == gen + 1) continue; ref var q = ref pt.C[at]; var w = Cost(ref q, build); if (w < 0) continue; if (build && _ford && w == 9) w = 1.1f; if (_roomy && Cramped(i)) w += 1.3f; if (_manner != Walker.Follower) w = Taste(i, w);
                if (k >= 4 && (Cost(cy * Row + nx, build) < 0 || Cost(ny * Row + cx, build) < 0)) continue;
                var g = gc + w * (k >= 4 ? 1.414f : 1f) + MathF.Abs(q.H - hc) * 0.8f;
                if (m.Stamp == gen && m.G <= g) continue;
                m.Stamp = gen; m.G = g; m.From = (byte)k; open.Enqueue(i, g + Est(nx, ny));
            }
        }
        PathNodes += n; if (n > 2000) lock (_why) _why.Add($"{(lane ? "lane" : "open")} {(found ? "" : "!")}{n}/{maxNodes} for {Math.Max(Math.Abs(gx - sx), Math.Abs(gy - sy))}"); if (!found) { PathMiss++; PathMissNodes += n; return null; }
        var cells = new List<long>(); for (var c = goal; c != start;) { cells.Add(c); var k = MarkAt(c).From; c -= DY[k] * Row + DX[k]; }
        cells.Reverse();
        var pts = new List<Vector2>(cells.Count + 1);
        foreach (var c in cells) pts.Add(new(Xo(c) + 0.5f, Yo(c) + 0.5f));
        pts[^1] = b;
        return SmoothPath(a, pts, build);
    }

    // ------------------------------------------------------------------ the lie of the land, eight metres at a time

    /// <summary>Scratch paper for finding ways, one sheet to a patch. What is on it from before does no harm, since every search has a number of its own.</summary>
    [JsonIgnore] readonly System.Collections.Concurrent.ConcurrentStack<Trace[]> _sheets = new();
    Trace[] Sheet() => _sheets.TryPop(out var s) ? s : new Trace[Patch.N * Patch.N];
    /// <summary>Takes the paper back from everywhere, or in the end there would be a sheet on every patch anybody ever crossed. Between two searches only.</summary>
    void TidySheets() { var kept = _sheets.Count; foreach (var p in Patches) if (p.M is { } s) { p.M = null; if (kept++ < 256) _sheets.Push(s); } }
    ref Trace MarkAt(long c) { var p = PatchOf(c); return ref (_aside ? p.M2 ??= Sheet() : p.M ??= Sheet())[Within(c)]; }
    struct Way8 { public float G; public int Seen, Lane; public byte Rough, From; }
    const int RRow = 1 << 15; static int RN => S >> 3; /// <summary>The country eight metres at a time, as one searcher has it in mind. There are two of them, so that neither writes over the notes of the other.</summary>
    sealed class Net8 { public readonly Sparse<Way8> Way = new(15); public int LaneGen, Rgen; public readonly PriorityQueue<int, float> Open = new(1024); public bool Stale; }
    [JsonIgnore] readonly Net8 _net = new(); [JsonIgnore] Net8 _netB; Net8 Net_ => _aside ? _netB : _net;
    /// <summary>What was thought about the ground is forgotten, now or, by the one who is in the middle of a search, before the next.</summary>
    void ForgetGround() { _net.Way.Clear(); if (_netB != null) _netB.Stale = true; } [JsonIgnore] public int LaneTries, LaneFails; [JsonIgnore] readonly List<string> _why = new();
    /// <summary>How hard an eight metre square is to get through, times twenty; 255 where nothing can. Worked out when first asked for and again after the ground there has changed.</summary>
    byte Rough(Net8 net, int c)
    {
        ref var r = ref net.Way[c]; if (r.Rough != 0) return r.Rough; int x0 = (c & RRow - 1) * 8, y0 = (c >> 15) * 8; if (Peek(x0 >> 6, y0 >> 6) == null) return Wilds(x0 + 4, y0 + 4); var sum = 0f; var open = 0; for (var y = y0; y < y0 + 8; y++) for (var x = x0; x < x0 + 8; x++) { var k = Cost(y * Row + x, false); if (k >= 0) { sum += k; open++; } }
        return r.Rough = open < 8 ? (byte)255 : (byte)Math.Clamp((sum / open + (64 - open) * 0.05f) * 20, 1, 250);
    }
    /// <summary>Finds roughly which way to go and marks a strip of country along it, so that a long journey need not be worked out over every metre of the county.</summary>
    [JsonIgnore] bool _afar; /* looking for the way of a new road, once, and it may take a moment */
    bool Corridor(int sx, int sy, int gx, int gy)
    {
        LaneTries++; var net = Net_; var aside = _aside; if (net.Stale) { net.Stale = false; net.Way.Clear(); } var _way = net.Way; var _ropen = net.Open; int s = (sy >> 3) * RRow + (sx >> 3), g = (gy >> 3) * RRow + (gx >> 3), tx = gx >> 3, ty = gy >> 3; net.Rgen += 2; _ropen.Clear(); { ref var o = ref _way[s]; o.G = 0; o.Seen = net.Rgen; o.From = 255; } _ropen.Enqueue(s, 0); var found = false; var n = 0;
        while (_ropen.TryDequeue(out var c, out _))
        {
            if (c == g) { found = true; break; } ref var wc = ref _way[c]; if (wc.Seen == net.Rgen + 1) continue; wc.Seen = net.Rgen + 1; if (++n > (_afar ? 120000 : 12000)) break; if (aside && (n & 63) == 0) Pause(); int cx = c & RRow - 1, cy = c >> 15;
            for (var k = 0; k < 8; k++)
            {
                int nx = cx + DX[k], ny = cy + DY[k]; if ((uint)nx >= (uint)RN || (uint)ny >= (uint)RN) continue; var i = ny * RRow + nx; ref var wi = ref _way[i]; if (wi.Seen == net.Rgen + 1) continue; var w = Rough(net, i); if (w == 255 && i != g) continue; var q = wc.G + w * (k >= 4 ? 1.414f : 1); if (wi.Seen == net.Rgen && wi.G <= q) continue;
                wi.Seen = net.Rgen; wi.G = q; wi.From = (byte)k; int dx = Math.Abs(nx - tx), dy = Math.Abs(ny - ty); _ropen.Enqueue(i, q + (Math.Max(dx, dy) + 0.414f * Math.Min(dx, dy)) * (_afar ? 25 : 17));
            }
        }
        PathNodes += n; if (n > 1000) _why.Add($"rough {n}"); if (!found) { LaneFails++; return false; } net.LaneGen++;
        for (var c = g; ; ) { int cx = c & RRow - 1, cy = c >> 15; for (var y = Math.Max(0, cy - 1); y <= Math.Min(RN - 1, cy + 1); y++) for (var x = Math.Max(0, cx - 1); x <= Math.Min(RN - 1, cx + 1); x++) _way[y * RRow + x].Lane = net.LaneGen; if (c == s) break; var k = _way[c].From; c -= DY[k] * RRow + DX[k]; }
        return true;
    }

    List<Vector2> SmoothPath(Vector2 a, List<Vector2> p, bool build)
    {
        // average away the staircase, keeping to open ground, then drop points that add nothing
        for (var pass = 0; pass < 3; pass++)
            for (var i = 1; i < p.Count - 1; i++)
            {
                var q = (p[i - 1] + p[i] * 2 + p[i + 1]) / 4;
                if (Cost(Idx(q.X, q.Y), build) >= 0) p[i] = q;
            }
        var o = new List<Vector2>(p.Count / 2 + 2); var last = a;
        for (var i = 0; i < p.Count - 1; i++)
        {
            var d1 = p[i] - last; var d2 = p[i + 1] - p[i];
            if (d1.LengthSquared() > 9 || !build && !Clear(last.X, last.Y, p[i + 1].X, p[i + 1].Y, Blk.Wall | Blk.Fence | Blk.Thing | Blk.Water) || MathF.Abs(d1.X * d2.Y - d1.Y * d2.X) > 0.12f * d1.Length() * d2.Length()) { o.Add(p[i]); last = p[i]; }
        }
        o.Add(p[^1]); return o;
    }

    public bool NearestOpen(ref int x, ref int y, int r)
    {
        for (var k = 0; k <= r; k++)
            for (var dy = -k; dy <= k; dy++) for (var dx = -k; dx <= k; dx++)
                if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == k && InMap(x + dx, y + dy) && Cost((y + dy) * Row + x + dx, false) >= 0) { x += dx; y += dy; return true; }
        return false;
    }

    // ------------------------------------------------------------------ roads between places

    /// <summary>The nearest point on any road. With <paramref name="dry"/> only one that can be reached without getting wet.</summary>
    public Road NearestRoad(Vector2 p, out float dist, out int at, float max = float.MaxValue, bool dry = false)
    {
        Road best = null; dist = max; at = 0;
        foreach (var r in Roads)
        {
            Bound(r); if (p.X < r.Lo.X - dist || p.Y < r.Lo.Y - dist || p.X > r.Hi.X + dist || p.Y > r.Hi.Y + dist) continue; var x = CollectionsMarshal.AsSpan(r.PX); var y = CollectionsMarshal.AsSpan(r.PY); var d2 = dist < 1e9f ? dist * dist : float.MaxValue;
            for (var i = 0; i < x.Length; i += 3) { float dx = x[i] - p.X, dy = y[i] - p.Y, d = dx * dx + dy * dy; if (d < d2 && (!dry || !Parted(p, new(x[i], y[i])))) { d2 = d; dist = MathF.Sqrt(d); best = r; at = i; } }
        }
        return best;
    }
    /// <summary>The rectangle a road stays within, worked out again whenever its length has changed.</summary>
    public void Bounds(Road r) => Bound(r);
    static void Bound(Road r) { var k = r.N * 31 + BitConverter.SingleToInt32Bits(r.Length); if (r.Known == k) return; r.Known = k; var lo = new Vector2(1e9f); var hi = new Vector2(-1e9f); for (var i = 0; i < r.N; i++) { lo = Vector2.Min(lo, r.P(i)); hi = Vector2.Max(hi, r.P(i)); } r.Lo = lo; r.Hi = hi; }

    /// <summary>Whether the straight line between two places really goes through water.</summary>
    bool Soaked(Vector2 a, Vector2 b) { var l = Vector2.Distance(a, b); for (var i = 0f; i <= l; i += 0.7f) { var q = Vector2.Lerp(a, b, i / MathF.Max(l, 0.1f)); if ((Block[Idx(q.X, q.Y)] & (byte)Blk.Water) != 0) return true; } return false; }
    /// <summary>Whether somebody could walk from one door to another. It is asked before anybody is given a roof or a job, and the answer is kept for a couple of days, since a bridge can come or go.</summary>
    public bool CanWalk(Vector2 a, Vector2 b) { var asks = 1; return CanWalk(a, b, ref asks); }
    /// <summary>The same where there are many places to choose from. Each answer nobody knows yet costs one of the asks, and with none left the place is passed over for now: whoever wonders about a dozen deer beyond the river does not hold up the whole country meanwhile.</summary>
    bool CanWalk(Vector2 a, Vector2 b, ref int asks)
    {
        if (Vector2.Distance(a, b) < 12 || !Parted(a, b)) return true; var k = ((long)(a.Y / 8) << 20 | (long)(a.X / 8), (long)(b.Y / 8) << 20 | (long)(b.X / 8)); if (_walks.TryGetValue(k, out var had) && Day - had.day < 3) return had.ok;
        if (asks-- <= 0) return false; if (_walks.Count > 4000) _walks.Clear(); var ok = WayAs(Walker.Follower, a, b) != null; _walks[k] = (ok, Day); return ok;
    }
    readonly Dictionary<(long, long), (bool ok, int day)> _walks = new();
    /// <summary>
    /// About how many metres somebody would really walk: a shop just over the river may be an hour away by the bridge. It is reckoned from the
    /// chart by the nearest bridge, without looking for the way itself. The largest number there is when no bridge is that near.
    /// </summary>
    public float Afoot(Vector2 a, Vector2 b, float most = float.MaxValue)
    {
        var l = Vector2.Distance(a, b) * 1.15f; if (l < 14 || l >= most || !Parted(a, b)) return l; if (Spans == null) return float.MaxValue; var best = most; var found = false;
        foreach (var s in Spans)
        {
            Vector2 p = s.A, q = s.B; if (Vector2.DistanceSquared(a, q) + Vector2.DistanceSquared(p, b) < Vector2.DistanceSquared(a, p) + Vector2.DistanceSquared(q, b)) (p, q) = (q, p); var way = (Vector2.Distance(a, p) + s.Len + Vector2.Distance(q, b)) * 1.15f; if (way >= best) continue;
            var o = Vector2.Normalize(q - p) * 6; if (Parted(a, p - o) || Parted(q + o, b)) continue; best = way; found = true;
        }
        return found ? best : float.MaxValue;
    }
    /// <summary>The nearest of several places by the way there, not by the crow.</summary>
    Building Nearest(Vector2 from, List<(float d, Building b)> l, float most)
    {
        l.Sort((x, y) => x.d.CompareTo(y.d)); Building best = null; var bd = most; foreach (var (d, b) in l) { if (d >= bd) break; var far = Afoot(from, b.DoorOut, bd); if (far < bd) { bd = far; best = b; } } return best;
    }
    public bool CanWalk(Building a, Building b) => a == null || b == null || a == b || CanWalk(a.DoorOut, b.DoorOut);

    /// <summary>Plans a journey. Anything long goes by road: nearest point on the network, along it, then across country.</summary>
    public List<Vector2> Route(Vector2 a, Vector2 b)
    {
        var direct = Vector2.Distance(a, b); var over = Parted(a, b); if (over && direct < 230 && !Soaked(a, b)) over = false; // the chart knows the shores only roughly; close by, the ground itself has the last word
        if (direct < 12 || Roads.Count == 0) return FindPath(a, b, false, 8000); if (direct < 230) { var near = FindPath(a, b, false, over ? 5000 : 14000, 1.8f, over); if (near != null) return near; }
        var most = (int)Math.Min(260000, 24000 + direct * 500); var reach = Elder ? float.MaxValue : 900; var ra = NearestRoad(a, out var da, out var ia, reach, true); var rb = NearestRoad(b, out var db, out var ib, reach, true); // the river is crossed by road and bridge
        if (ra == null || rb == null || !over && da + db > direct * 0.9f) return over && !Elder && direct > 480 ? null : FindPath(a, b, false, over ? 16000 : most, 1.8f, over); /* in a bend of the river every road looks as if it lay on the other side */
        var mid = new List<Vector2>();
        if (ra == rb) Along(ra, ia, ib, mid);
        else
        {
            Legs(); var n = Nodes.Count; var dist = new float[n]; var via = new Leg[n]; var done = new bool[n]; Array.Fill(dist, float.MaxValue); Leg la = null, lb = null; foreach (var l in _legs) { if (l.R == ra && ia >= l.I0 && ia <= l.I1) la ??= l; if (l.R == rb && ib >= l.I0 && ib <= l.I1) lb ??= l; } if (la == null || lb == null) return FindPath(a, b, false, most, 1.8f);
            dist[la.A] = SegLen(ra, la.I0, ia) + la.HopA; dist[la.B] = Math.Min(dist[la.B], SegLen(ra, ia, la.I1) + la.HopB);
            var next = new PriorityQueue<int, float>(); next.Enqueue(la.A, dist[la.A]); next.Enqueue(la.B, dist[la.B]);
            while (next.TryDequeue(out var u, out _))
            {
                if (done[u]) continue; done[u] = true; if (done[lb.A] && done[lb.B]) break;
                foreach (var l in _from[u]) { var v = l.A == u ? l.B : l.A; if (done[v] || dist[u] + l.Len >= dist[v]) continue; dist[v] = dist[u] + l.Len; via[v] = l; next.Enqueue(v, dist[v]); }
            }
            float ta = dist[lb.A] + SegLen(rb, lb.I0, ib) + lb.HopA, tb = dist[lb.B] + SegLen(rb, ib, lb.I1) + lb.HopB; var end = ta < tb ? lb.A : lb.B;
            if (dist[end] == float.MaxValue) return FindPath(a, b, false, most, 1.8f);
            var hops = new List<(Leg l, int to)>(); var c = end; while (via[c] != null) { hops.Add((via[c], c)); c = via[c].A == c ? via[c].B : via[c].A; }
            hops.Reverse(); Join(mid, ra, ia, c == la.A ? la.I0 : la.I1);
            foreach (var (l, to) in hops) { l.R.Trips++; l.R.TripsToday++; Join(mid, l.R, to == l.B ? l.I0 : l.I1, to == l.B ? l.I1 : l.I0); }
            Join(mid, rb, end == lb.A ? lb.I0 : lb.I1, ib);
        }
        ra.Trips++; ra.TripsToday++;
        if (mid.Count < 2) return FindPath(a, b);
        var first = FindPath(a, mid[0], false, 80000); var last = FindPath(mid[^1], b, false, 80000);
        if (first == null || last == null) return over ? null : FindPath(a, b, false, most, 1.8f);
        first.AddRange(mid); first.AddRange(last);
        // when the roads go a long way round, people cut across, and that is how the next road starts
        if (!over && direct < 480) { var way = WayLen(a, first); if (way > direct * 1.7f && FindPath(a, b, false, 12000, 2.1f) is { } cut && WayLen(a, cut) < way * 0.8f) return cut; }
        return first;
    }
    /// <summary>A stretch of road between two places where one can turn off it: its ends, and every town it passes through on the way.</summary>
    sealed class Leg { public Road R; public int I0, I1, A, B; public float Len, HopA, HopB; }
    [JsonIgnore] List<Leg>[] _from; [JsonIgnore] List<Leg> _legs; [JsonIgnore] int _legDay = -1, _legRoads;
    List<Leg> Legs()
    {
        if (_legs != null && _legDay == Day && _legRoads == Roads.Count) return _legs; _legDay = Day; _legRoads = Roads.Count; var o = new List<Leg>(Roads.Count + 8);
        foreach (var r in Roads)
        {
            if (r.N < 2) continue; Bound(r); var stops = new List<(int i, int node, float hop)> { (0, r.A, 0), (r.N - 1, r.B, 0) };
            for (var k = 0; k < Nodes.Count; k++)
            {
                if (k == r.A || k == r.B || Nodes[k].Town < 0 && !Nodes[k].Fork) continue; var at = new Vector2(Nodes[k].X, Nodes[k].Y); if (at.X < r.Lo.X - 90 || at.Y < r.Lo.Y - 90 || at.X > r.Hi.X + 90 || at.Y > r.Hi.Y + 90) continue; var bi = -1; var bd = 90f; for (var i = 3; i < r.N - 3; i++) { var d = Vector2.Distance(r.P(i), at); if (d < bd) { bd = d; bi = i; } } if (bi >= 0 && !Parted(at, r.P(bi))) stops.Add((bi, k, bd));
            }
            stops.Sort((x, y) => x.i.CompareTo(y.i)); for (var i = 0; i + 1 < stops.Count; i++) { var (s, e) = (stops[i], stops[i + 1]); o.Add(new Leg { R = r, I0 = s.i, I1 = e.i, A = s.node, B = e.node, HopA = s.hop, HopB = e.hop, Len = SegLen(r, s.i, e.i) + s.hop + e.hop }); }
        }
        _from = new List<Leg>[Nodes.Count]; for (var i = 0; i < _from.Length; i++) _from[i] = new(2); foreach (var l in o) { _from[l.A].Add(l); if (l.B != l.A) _from[l.B].Add(l); } return _legs = o;
    }
    /// <summary>Goes on along another road, walking across town to it if the two do not touch.</summary>
    void Join(List<Vector2> o, Road r, int a, int b) { if (o.Count > 0 && Vector2.Distance(o[^1], r.P(a)) > 6 && FindPath(o[^1], r.P(a), false, 8000, 1.9f) is { } cross) o.AddRange(cross); Along(r, a, b, o); }
    static float WayLen(Vector2 a, List<Vector2> p) { var l = 0f; foreach (var q in p) { l += Vector2.Distance(a, q); a = q; } return l; }
    static float SegLen(Road r, int a, int b) { var l = 0f; for (var i = Math.Min(a, b); i < Math.Max(a, b); i++) l += Vector2.Distance(r.P(i), r.P(i + 1)); return l; }
    /// <summary>Down a road. Where something has come to lie in it since it was laid, a rock or a barricade, the way goes round that and not through.</summary>
    void Along(Road r, int a, int b, List<Vector2> o)
    {
        var d = a <= b ? 1 : -1; var gap = false; for (var i = a; ; i += d)
        {
            var p = r.P(i); if (Cost(Idx(p.X, p.Y), false) < 0) gap = true;
            else { if (gap && o.Count > 0 && !Clear(o[^1].X, o[^1].Y, p.X, p.Y, Blk.Wall | Blk.Fence | Blk.Thing) && FindPath(o[^1], p, false, 6000, 2.5f) is { } round) o.AddRange(round); gap = false; o.Add(p); } if (i == b) break;
        }
    }

    /// <summary>Lays (or re-lays) a road between two nodes along the easiest line as the ground is today.</summary>
    public bool LayRoad(Road r, bool bridges, bool quick = false)
    {
        Node a = Nodes[r.A], b = Nodes[r.B];
        _roomy = !quick; _afar = quick; var p = FindPath(new(a.X, a.Y), new(b.X, b.Y), bridges, quick ? 300000 : 900000, 1.25f); _roomy = _afar = false; if (p == null) return false;
        // even spacing makes nearest-point lookups and lanes simple
        r.PX.Clear(); r.PY.Clear(); r.Length = 0; var last = new Vector2(a.X, a.Y); r.PX.Add(last.X); r.PY.Add(last.Y); var carry = 0f; const float step = 3f;
        foreach (var q in p)
        {
            var d = Vector2.Distance(last, q); if (d < 1e-4f) continue; var dir = (q - last) / d; var t = step - carry;
            while (t <= d) { var w = last + dir * t; r.PX.Add(w.X); r.PY.Add(w.Y); t += step; }
            carry = d - (t - step); r.Length += d; last = q;
        }
        r.PX.Add(b.X); r.PY.Add(b.Y); r.LaidDay = Day; _legs = null;
        if (bridges) for (var i = 0; i < r.N; i++) Bridge(r.P(i), i + 1 < r.N ? r.P(i + 1) - r.P(i) : Vector2.UnitX);
        return true;
    }

    /// <summary>A new building stands on a road: the road bends around it.</summary>
    void Detour(Building b)
    {
        foreach (var r in Roads)
        {
            int i0 = -1, i1 = -1; for (var i = 0; i < r.N; i++) if (b.Contains(r.PX[i], r.PY[i], 1.2f)) { if (i0 < 0) i0 = i; i1 = i; } if (i0 < 0) continue;
            int s = Math.Max(0, i0 - 6), e = Math.Min(r.N - 1, i1 + 6); var way = FindPath(r.P(s), r.P(e), false, 60000); if (way == null) continue;
            Splice(r, s, e, way);
        }
    }

    /// <summary>Puts another way in place of a road's points from s to e.</summary>
    void Splice(Road r, int s, int e, List<Vector2> way)
    {
        var x = new List<float>(); var y = new List<float>(); var last = r.P(s); foreach (var q in way) { var d = Vector2.Distance(last, q); var n = Math.Max(1, (int)MathF.Round(d / 3)); for (var k = 1; k <= n; k++) { var w = Vector2.Lerp(last, q, k / (float)n); x.Add(w.X); y.Add(w.Y); } last = q; }
        r.PX.RemoveRange(s + 1, e - s); r.PY.RemoveRange(s + 1, e - s); r.PX.InsertRange(s + 1, x); r.PY.InsertRange(s + 1, y); r.Length = SegLen(r, 0, r.N - 1); _legs = null;
    }

    /// <summary>One stretch of a road finds its way anew, as the ground has been worn since. A whole road at once would hold up the picture.</summary>
    public void Relay(Road r, int round)
    {
        const int piece = 48; if (r.N < 6) return; var parts = Math.Max(1, (r.N - 1 + piece / 2) / piece); var k = round % parts; int s = (r.N - 1) * k / parts, e = (r.N - 1) * (k + 1) / parts;
        _roomy = true; var way = FindPath(r.P(s), r.P(e), false, 24000, 1.25f); _roomy = false; if (way == null) return; Splice(r, s, e, way); r.LaidDay = Day;
    }

    void Bridge(Vector2 p, Vector2 dir)
    {
        if ((Block[Idx(p.X, p.Y)] & (byte)Blk.Water) == 0 || dir.LengthSquared() < 1e-4f) return;
        dir = Vector2.Normalize(dir); var n = new Vector2(-dir.Y, dir.X);
        for (var t = -2.5f; t <= 2.5f; t += 0.5f) for (var s = -2f; s <= 2f; s += 0.5f)
        {
            var q = p + dir * t + n * s; int x = (int)q.X, y = (int)q.Y; if (!InMap(x, y)) continue;
            if ((Block[y * Row + x] & (byte)Blk.Water) != 0 || WaterD[y * Row + x] > 0) { Block[y * Row + x] &= (byte)~Blk.Water; SetPave(x, y, Pave.Bridge); }
        }
    }

    public Road AddRoad(int a, int b, bool bridges = true, bool quick = false)
    {
        foreach (var e in Roads) if ((e.A == a && e.B == b) || (e.A == b && e.B == a)) return e;
        var r = new Road { Id = Roads.Count, A = a, B = b }; if (!LayRoad(r, bridges, quick)) return null;
        r.Name = Namer.Road(R, Nodes[a], Nodes[b], this); Roads.Add(r);
        return r;
    }

    public int AddNode(string name, Vector2 p, int town = -1, int building = -1, int gang = -1)
    {
        int x = (int)p.X, y = (int)p.Y; NearestOpen(ref x, ref y, 8);
        Nodes.Add(new Node { Id = Nodes.Count, Name = name, X = x + 0.5f, Y = y + 0.5f, Town = town, Building = building, Gang = gang }); return Nodes.Count - 1;
    }

    // ------------------------------------------------------------------ wear

    /// <summary>Grass slowly takes back what nobody walks on. The cursor covers all known country about once a day.</summary>
    void DecayPaths()
    {
        if (Patches.Count == 0) return; var per = (Patches.Count * (Patch.N * Patch.N / 64) / (14400 / 64) + 1) * (int)MathF.Round(Dt / Beat);
        for (var k = 0; k < per; k++)
        {
            if (_wearCursor >= Patch.N * Patch.N) { _wearCursor = 0; _wearPatch++; } if (_wearPatch >= Patches.Count) _wearPatch = 0; var p = Patches[_wearPatch]; var i = _wearCursor++; ref var q = ref p.C[i];
            if (q.Wear == 0) continue; var d = q.Paving == (byte)Pave.Dirt ? 0 : 2 + (p.W[(i >> 10) << 2 | i >> 4 & 3].Moist > 0.45f ? 2 : 0);
            var w = Math.Max(0, q.Wear - d); if (w >> 3 != q.Wear >> 3) Touch(p.X * 64 + (i & 63), p.Y * 64 + (i >> 6)); q.Wear = (byte)w;
        }
    }
    [JsonIgnore] int _wearPatch;

    /// <summary>Roads shift to follow the trail people really use, and well-used forks get a signpost once someone makes one.</summary>
    void DayRoads()
    {
        DayTrails();
        foreach (var r in Roads) r.TripsToday = 0;
        if (Roads.Count > 0) { var r = Roads[Day % Roads.Count]; if (!r.Trunk) Relay(r, Day / Roads.Count); }
        foreach (var r in Roads)
        {
            if (r.Signed || r.Trips < 30) continue;
            var a = Nodes[r.A]; var town = Towns[a.Town >= 0 ? a.Town : Nodes[r.B].Town >= 0 ? Nodes[r.B].Town : 0];
            AskForSign(town, r);
        }
    }
}
