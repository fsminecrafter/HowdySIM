using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>How somebody likes to get about. Followers keep to beaten ground, the hurried cut straight across, explorers go where nobody has trodden, and drifters are different every time.</summary>
public enum Walker : byte { Follower, Quick, Explorer, Drifter }

/// <summary>A way across open country that people keep taking although no road runs there.</summary>
public sealed class Habit { public float AX, AY, BX, BY, Uses; public int Since, Last; }

public sealed partial class World
{
    public List<Habit> Habits = new();
    [ThreadStatic] static Walker _manner; [ThreadStatic] static int _mood; [JsonIgnore] public long[] Strolls = new long[4]; [JsonIgnore] public float[] StrollWorn = new float[4], StrollLong = new float[4];

    public static Walker MannerOf(Person p, int day)
    {
        if (p.IsPlayer) return Walker.Follower; var h = Mx.Hash01(p.Id, 411); var m = h < 0.50f ? Walker.Follower : h < 0.74f ? Walker.Quick : h < 0.88f ? Walker.Explorer : Walker.Drifter; if (p.Driving >= 0) return Walker.Follower; // a wagon keeps to the road
        return m == Walker.Drifter ? (Walker)(int)(Mx.Hash01(p.Id, day, 412) * 2.99f) : m;
    }
    /// <summary>What a walker of the present kind makes of a cell that would cost anybody else this much.</summary>
    float Taste(long i, float w)
    {
        var pv = (Pave)Paving[i]; if (pv is Pave.Bridge or Pave.Rail or Pave.Board) return w; var wear = pv == Pave.Dirt ? 1 : Wear[i] / 255f; int x = Xo(i), y = Yo(i);
        if (_manner == Walker.Quick) return pv != Pave.None ? 0.96f : w >= 2 ? w : 1.02f + MathF.Max(0, w + wear * 0.55f - 1.10f) * 0.5f; // only what truly slows them down counts
        return MathF.Max(0.6f, w + (pv == Pave.None ? wear * 0.80f : 0.25f) + 0.55f * Mx.Noise(x / 21f, y / 21f, 500 + _mood));
    }
    /// <summary>The way one kind of walker would take, without anybody setting out.</summary>
    public List<Vector2> WayAs(Walker m, Vector2 a, Vector2 b, int mood = 7) { _manner = m; _mood = mood; try { return Route(a, b); } finally { _manner = Walker.Follower; } }
    /// <summary>A person's own way from here to there.</summary>
    List<Vector2> Stroll(Person p, Vector2 a, Vector2 b)
    {
        (_manner, _mood) = Humour(p, a, b); try { return Wend(a, b, p.Id); } finally { _manner = Walker.Follower; }
    }
    (Walker, int) Humour(Person p, Vector2 a, Vector2 b) => (Vector2.Distance(a, b) < 14 || p.Plan.Count > 0 && p.Plan[0].Run ? Walker.Follower : MannerOf(p, Day), p.Id % 97 + Day % 5 * 100);
    List<Vector2> Wend(Vector2 a, Vector2 b, int id)
    {
        var d = Vector2.Distance(a, b); if (_manner == Walker.Quick && d is > 230 and < 420 && !Parted(a, b) && Mx.Hash01(id, Day, 413) < 0.5f && FindPath(a, b, false, 16000, 1.9f) is { } cut) { Beaten(a, b, cut); return cut; }
        if (d > 60 && NoWay(a, b)) return null; if (Away && d > 12 && Known(a, b) is { } old) { Beaten(a, b, old); return old; }
        var way = Route(a, b); if (way != null) { Beaten(a, b, way); if (Away && d > 12) _known[Trek(a, b)] = way; } else if (d > 60) Hopeless(a, b); return way;
    }
    /// <summary>The way from this door to that one, as it was walked before. While nobody is looking people are content to go the same way every day, so long as it is still open.</summary>
    List<Vector2> Known(Vector2 a, Vector2 b)
    {
        if (_known.Count > 9000) _known.Clear(); var key = Trek(a, b); if (!_known.TryGetValue(key, out var way) || way.Count == 0 || Vector2.DistanceSquared(way[^1], b) > 4) return null; var l = Vector2.Distance(a, way[0]); for (var i = 0.5f; i < l; i += 0.5f) { var q = Vector2.Lerp(a, way[0], i / l); if (Cost(Idx(q.X, q.Y), false) < 0) return null; } foreach (var q in way) if (Cost(Idx(q.X, q.Y), false) < 0) { _known.Remove(key); return null; } Knew++; return way;
    }
    static (long, long) Trek(Vector2 a, Vector2 b) => ((long)(a.Y / 7) << 20 | (long)(a.X / 7), (long)(b.Y / 2) << 20 | (long)(b.X / 2));
    readonly Dictionary<(long, long), List<Vector2>> _known = new(); [JsonIgnore] public int Knew;
    /// <summary>Places nobody got to from around here lately. Looking again at once would be a lot of looking for nothing.</summary>
    readonly Dictionary<(long to, int from), double> _hopeless = new();
    static (long, int) Trip(Vector2 a, Vector2 b) => (Idx(b.X, b.Y), (int)(a.Y / 32) << 14 | (int)(a.X / 32));
    bool NoWay(Vector2 a, Vector2 b) => _hopeless.Count > 0 && _hopeless.TryGetValue(Trip(a, b), out var t) && Time < t;
    void Hopeless(Vector2 a, Vector2 b) { if (_hopeless.Count > 400) _hopeless.Clear(); _hopeless[Trip(a, b)] = Time + 120; }
    /// <summary>Remembers a walk over open country, so that a path many people take can become a road.</summary>
    void Beaten(Vector2 a, Vector2 b, List<Vector2> way)
    {
        if (way.Count > 6) { var k = (int)_manner; var worn = 0f; var n = 0; for (var i = 2; i < way.Count - 2; i += 2) { var c = Idx(way[i].X, way[i].Y); worn += Paving[c] != 0 ? 255 : Wear[c]; n++; } if (n > 0) { Strolls[k]++; StrollWorn[k] += worn / n; StrollLong[k] += WayLen(a, way) / MathF.Max(1, Vector2.Distance(a, b)); } }
        var d = Vector2.Distance(a, b); if (d is < 70 or > 480) return; var wild = 0; var all = 0; for (var i = 0; i < way.Count; i += 3) { all++; var q = way[i]; if (Paving[Idx(q.X, q.Y)] == 0 && !OnRoad(q)) wild++; } if (wild < all * 0.55f) return;
        foreach (var h in Habits) { var same = Near2(h.AX, h.AY, a) && Near2(h.BX, h.BY, b) || Near2(h.AX, h.AY, b) && Near2(h.BX, h.BY, a); if (!same) continue; h.Uses++; h.Last = Day; return; }
        if (Habits.Count >= 300 * Math.Max(1, Counties.Count)) Habits.RemoveAt(Habits.IndexOf(Habits.MinBy(h => h.Uses + (h.Last - Day) * 0.5f))); Habits.Add(new Habit { AX = a.X, AY = a.Y, BX = b.X, BY = b.Y, Uses = 1, Since = Day, Last = Day }); static bool Near2(float x, float y, Vector2 q) => (x - q.X) * (x - q.X) + (y - q.Y) * (y - q.Y) < 22 * 22;
    }
    /// <summary>Every known road, painted on a coarse net once a day: is this spot on or right beside one? The long roads between counties stay where they are and are painted once.</summary>
    bool OnRoad(Vector2 q)
    {
        if (_longWay == null) { _longWay = new(); foreach (var r in Roads) if (r.Trunk) Paint(_longWay, r); }
        if (_byRoad == null || _byRoadDay != Day) { _byRoad = new(); _byRoadDay = Day; foreach (var r in Roads) if (!r.Trunk) Paint(_byRoad, r); }
        int cx = Math.Clamp((int)(q.X / 4), 0, S / 4 - 1), cy = Math.Clamp((int)(q.Y / 4), 0, S / 4 - 1), k = PKey(cx >> 4, cy >> 4), bit = (cy & 15) << 4 | cx & 15; return _byRoad.TryGetValue(k, out var l) && (l[bit >> 6] >> (bit & 63) & 1) != 0 || _longWay.TryGetValue(k, out l) && (l[bit >> 6] >> (bit & 63) & 1) != 0;
        static void Paint(Dictionary<int, ulong[]> net, Road r)
        {
            for (var i = 0; i < r.N; i++) for (var y = -1; y <= 1; y++) for (var x = -1; x <= 1; x++) { int cx = (int)(r.PX[i] / 4) + x, cy = (int)(r.PY[i] / 4) + y; if (cx < 0 || cy < 0 || cx >= S / 4 || cy >= S / 4) continue; var k = PKey(cx >> 4, cy >> 4); if (!net.TryGetValue(k, out var l)) net[k] = l = new ulong[4]; var bit = (cy & 15) << 4 | cx & 15; l[bit >> 6] |= 1ul << (bit & 63); }
        }
    }
    [JsonIgnore] Dictionary<int, ulong[]> _byRoad, _longWay; [JsonIgnore] int _byRoadDay = -1;

    /// <summary>Feet, hooves and wheels: the ground wears, a busy path grows wider and is trodden into a hollow.</summary>
    public void Tread(float x, float y, int amount)
    {
        var i = Idx(x, y); if (Paving[i] is (byte)Pave.Cobble or (byte)Pave.Bridge or (byte)Pave.Rail or (byte)Pave.Board or (byte)Pave.Flag) return; Rub(i, amount); if (Paving[i] != 0) return; int cx = Xo(i), cy = Yo(i); if (Wear[i] < 150 || cx < 4 || cy < 4 || cx > S - 5 || cy > S - 5) return;
        // the middle of a busy path is no longer grass, so people walk beside each other and the edges go too
        var k = (int)((uint)(cx * 73 ^ cy * 151 ^ (int)(Time * 10)) % 4); var j = (cy + DY[k]) * Row + cx + DX[k]; if (Paving[j] == 0 && Block[j] == 0 && WaterD[j] == 0 && Wear[j] < Wear[i] - 40) Rub(j, Math.Max(1, amount / 2));
        if (Wear[i] > 215 && H[i] > WaterZ + 0.8f && (Soil)Ground[i] != Soil.Rock) { var rim = MathF.Max(H[i - 3] + H[i + 3], H[i - 3 * Row] + H[i + 3 * Row]) / 2; if (H[i] > rim - 0.12f && BuildingAt(cx + 0.5f, cy + 0.5f) == null) { H[i] -= 0.0008f * amount; if ((_sunk += amount) > 400) { _sunk = 0; Touch(cx, cy); } } }
    }
    [JsonIgnore] int _sunk;
    void Rub(long i, int amount) { var before = Wear[i] >> 3; Wear[i] = (byte)Math.Min(255, Wear[i] + amount); if (Wear[i] >> 3 != before) Touch(Xo(i), Yo(i)); }

    /// <summary>Once a day: habits nobody keeps up are forgotten, and the best trodden one becomes a road with a name.</summary>
    void DayTrails()
    {
        for (var i = Habits.Count - 1; i >= 0; i--) { var h = Habits[i]; h.Uses *= 0.94f; if (h.Uses < 0.5f) Habits.RemoveAt(i); }
        if (Day % 3 != 0 || Roads.Count > 70 + 30 * Towns.Count) return; var best = Habits.Where(h => Day - h.Since >= 5 && h.Uses >= 45).MaxBy(h => h.Uses); if (best == null) return; Habits.Remove(best); int a = Post(new(best.AX, best.AY)), b = Post(new(best.BX, best.BY)); if (a < 0 || b < 0 || a == b) return;
        if (Roads.Exists(r => r.A == a && r.B == b || r.A == b && r.B == a) || AddRoad(a, b, false) is not { } road) return; road.Trips = (int)best.Uses; WearRoad(road, 96, 1); var mid = road.P(road.N / 2); Happen(Ev.Land, $"So many people have walked from {Nodes[a].Name} to {Nodes[b].Name} that the path has become a road. They call it {road.Name}.", 0.25f, mid.X, mid.Y, town: NearestTown(mid.X, mid.Y, out _).Id);
    }
    /// <summary>A named place at one end of a path: one that has a road already, a house, or a landmark.</summary>
    int Post(Vector2 q)
    {
        var n = -1; var d = 30f; foreach (var x in Nodes) { var e = Vector2.Distance(new(x.X, x.Y), q); if (e < d && x.Gang < 0) { d = e; n = x.Id; } } if (n >= 0) return n;
        var b = BuildingsNear(q.X, q.Y, 26).Where(b => b.Project < 0 && !b.Ruined && b.Kind != BKind.Hideout).MinBy(b => Vector2.Distance(b.DoorOut, q)); if (b != null) return AddNode(NameOf(b), b.DoorOut, -1, b.Id); var l = Landmarks.Where(l => Vector2.Distance(new(l.X, l.Y), q) < 30).MinBy(l => Vector2.Distance(new(l.X, l.Y), q)); return l == null ? -1 : AddNode(l.Name, q);
    }
}
