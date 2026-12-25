using System.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>
/// Turns a building from the simulation into geometry. Outside: walls by material, doors, windows, porch, roof, sign and
/// the fittings of its trade, or the bare frame while it is going up. Inside: floors, papered walls and furniture, cut
/// open on the side toward the camera.
/// </summary>
public sealed partial class Houses
{
    public const int Ground = 0, Upper = 1, Top = 2, Outside = 3, Panes = 4, Leaf = 5, Deck = 6, Awning = 7, Casing = 8, High = 9, Dark = 10, Third = 11, HighCasing = 12, OutParts = 13, InParts = 10; // inside, for each floor: the floor, four high walls, four low walls, and a piece of wall to close the way out with
    readonly Renderer _r; readonly Glyphs _t; readonly Dictionary<int, (Model m, int key)> _out = new(), _in = new();

    Mb _m; Building _b; float W, D; List<TxtVtx> _txt; int _wall, _trim, _roofC, _door; Mat _wallM, _roofM; Rng _rng; World _w;

    public Houses(Renderer r, Glyphs t) { _r = r; _t = t; }
    /// <summary>A damaged building as it was drawn last, and as it is now. The difference is what has just come off.</summary>
    public sealed class Hurt { public Fabric Now, Was; public float[] Fit, WasFit; public bool Razed, WasRazed; public int Shown = -1, Stamp; public double Next; public readonly List<Shard> Shards = new(); public bool Within; public readonly List<(Vector3 p, float power)> Kicks = new(); }
    readonly Dictionary<int, Hurt> _hurt = new(); Harm _harm; bool _razed, _wasRazed;
    public Hurt HurtOf(int b) => _hurt.GetValueOrDefault(b);
    static Fabric Copy(Building b) => b.Harm?.F is { } f ? Fabric.Unpack(b, f.Pack()) : null;
    /// <summary>Called for every damage that was there when the world was loaded, so that it does not all fall down again.</summary>
    public void Know(Building b, bool lying) { var h = new Hurt { Now = lying ? Copy(b) : null, Fit = lying ? (float[])b.Harm.Fit?.Clone() : null, Razed = lying && b.Ruined, Shown = lying ? b.Harm.Version : -1, Stamp = 1 }; _hurt[b.Id] = h; }
    /// <summary>Takes note of new damage. Returns true when the models have to be built again, and then the pieces that came loose are in Shards.</summary>
    public bool Refresh(Building b, double now)
    {
        if (b.Harm == null) { _hurt.Remove(b.Id); return false; } if (!_hurt.TryGetValue(b.Id, out var h)) _hurt[b.Id] = h = new Hurt(); if (h.Shown == b.Harm.Version || now < h.Next) return false; h.Next = now + 0.09; h.Shown = b.Harm.Version; h.Stamp++; h.Shards.Clear(); h.Was = h.Now ?? (b.Harm.F != null ? new Fabric(b) : null); h.Now = Copy(b); h.WasFit = h.Fit; h.Fit = (float[])b.Harm.Fit?.Clone(); h.WasRazed = h.Razed; h.Razed = b.Ruined; return true;
    }
    public void Forget() { foreach (var j in _jobs) j.Work.Wait(); _jobs.Clear(); _hurt.Clear(); foreach (var x in _out.Values) _r.Free(x.m); foreach (var x in _in.Values) _r.Free(x.m); _out.Clear(); _in.Clear(); _outSeen.Clear(); _inSeen.Clear(); }

    /// <summary>When each model was last drawn. One that has not been for a while, and stands far away, gives its memory back and is made again when somebody returns.</summary>
    readonly Dictionary<int, long> _outSeen = new(), _inSeen = new(); static long Now => Environment.TickCount64; public int Dropped;
    public void Tidy(World w, Vector2 focus, long idle = 45000)
    {
        void Go(Dictionary<int, (Model m, int key)> on, Dictionary<int, long> seen, float far) { foreach (var (id, e) in on) { if (Now - seen.GetValueOrDefault(id) < idle || id < 0) continue; var b = w.B(id); if (b != null && (Vector2.Distance(b.Center, focus) < far || Ordered(b) || HurtOf(id) is { Within: true })) continue; _r.Free(e.m); on.Remove(id); seen.Remove(id); Dropped++; } }
        Go(_out, _outSeen, 420); Go(_in, _inSeen, 160);
    }
    public string Kept => $"{_out.Count} houses and {_in.Count} rooms (dropped {Dropped})";

    static Vector3 V(float x, float y, float z) => new(x, y, z);

    // ------------------------------------------------------------------ holes in the walls, the same seen from outside and from within

    public int DoorColor(Building b) => new[] { 0x6B3E28, 0x3F5A4E, 0x7A2E26, 0x4A4A5C, 0x8A6034 }[b.Tint / 7 % 5];

    readonly List<(float a0, float a1, float z)> _dark = new(); List<Win> _wins; readonly List<(int side, float a0, float a1, float z0, float z1)> _holes = new(); readonly List<(int side, float a0, float a1, float o0, float o1, float z0, float z1, int c, Mat m, int win)> _panes = new();
    void Openings()
    {
        _wins ??= Shell.Windows(_b); _holes.Clear(); _panes.Clear(); foreach (var w in _wins) _holes.Add((w.Side, w.A - w.W / 2, w.A + w.W / 2, w.Z, w.Z + w.H)); var (dw, dh, _, _) = Shell.DoorOf(_b); _holes.Add((0, _b.DoorU - dw / 2, _b.DoorU + dw / 2, 0.25f, 0.25f + dh)); if (Shell.Balcony(_b)) { var z = Shell.Floor + World.LevelH; _holes.Add((0, Shell.BalcU - Shell.BalcW / 2, Shell.BalcU + Shell.BalcW / 2, z, z + Shell.BalcH)); }
    }
    /// <summary>One wall from z0 to z1 with every opening left out of it, so the thickness of the wall shows in the reveals.</summary>
    void Wall(int side, float z0, float z1, float o0, float o1, float a0 = 0, float a1 = -1)
    {
        if (a1 < 0) a1 = Len(side); var zs = new List<float> { z0, z1 }; foreach (var h in _holes) if (h.side == side) { if (h.z0 > z0 && h.z0 < z1) zs.Add(h.z0); if (h.z1 > z0 && h.z1 < z1) zs.Add(h.z1); } zs.Sort();
        for (var i = 0; i + 1 < zs.Count; i++)
        {
            float lo = zs[i], hi = zs[i + 1]; if (hi - lo < 0.004f) continue; var mid = (lo + hi) / 2; var x = a0; while (x < a1 - 0.004f)
            {
                var next = a1; var skip = a1; foreach (var h in _holes) if (h.side == side && h.z0 < mid && h.z1 > mid && h.a1 > x + 0.001f && h.a0 < next) { next = h.a0; skip = h.a1; }
                if (next > x + 0.004f) Slab(side, x, next, o0, o1, lo, hi); x = skip;
            }
        }
    }
    void Walls4(float z0, float z1)
    {
        if (_m.Break == null || _b.Spec.Walls != Walls.Wood) { for (var side = 0; side < 4; side++) Wall(side, z0, z1, -0.14f, 0); return; }
        for (var side = 0; side < 4; side++) Wall(side, z0, z1, -0.035f, 0); var keep = _m.Colour; _m.Break.Bone = true; C(0xC8A472, Mat.Boards);
        for (var side = 0; side < 4; side++) { var len = Len(side); for (var a = 0.2f; a < len; a += 0.4f) Stud(side, a, z0 + 0.05f, z1 - 0.10f); Wall(side, z0, z0 + 0.05f, -0.135f, -0.036f); Wall(side, z1 - 0.10f, z1 - 0.052f, -0.135f, -0.036f); Wall(side, z1 - 0.05f, z1, -0.135f, -0.036f); foreach (var h in _holes) if (h.side == side && h.z0 >= z0 - 0.1f && h.z1 < z1) { Slab(side, h.a0 - 0.1f, h.a1 + 0.1f, -0.135f, -0.036f, h.z1, MathF.Min(z1 - 0.1f, h.z1 + 0.14f)); if (h.z0 > z0 + 0.2f) Slab(side, h.a0 - 0.05f, h.a1 + 0.05f, -0.135f, -0.036f, h.z0 - 0.05f, h.z0); } }
        _m.Break.Bone = false; _m.Colour = keep;
    }
    /// <summary>One upright in the wall, left out where there is a window or a door.</summary>
    void Stud(int side, float a, float z0, float z1) { var z = z0; foreach (var h in _holes) if (h.side == side && a > h.a0 - 0.03f && a < h.a1 + 0.03f && h.z1 > z0 && h.z0 < z1) { if (h.z0 > z + 0.02f) Slab(side, a - 0.025f, a + 0.025f, -0.135f, -0.036f, z, h.z0); z = MathF.Max(z, h.z1); } if (z1 > z + 0.02f) Slab(side, a - 0.025f, a + 0.025f, -0.135f, -0.036f, z, z1); }
    Pane Broken(Win q) => _harm?.Of(_wins.IndexOf(q)); bool Lost(int side, float a, float o, float z) => _m.Break != null && _m.Break.Gone(On(side, a, o, z));

    /// <summary>A thin straight line on the plane of a wall.</summary>
    void Streak(int side, Vector2 p, Vector2 q, float w0, float w1, float o0, float o1)
    {
        var d = q - p; var l = d.Length(); if (l < 0.004f) return; d /= l; var n = new Vector2(-d.Y, d.X); Vector3 P(Vector2 at, float o) => On(side, at.X, o, at.Y); _m.Raw(P(p - n * w0, o0), P(q - n * w1, o0), P(q + n * w1, o0), P(p + n * w0, o0), P(p - n * w0, o1), P(q - n * w1, o1), P(q + n * w1, o1), P(p + n * w0, o1));
    }
    /// <summary>Cracks run out from every hole to the edge of the pane, with a few rings across them. Panes lie either in the outer frame or are seen from within.</summary>
    void Cracks(Win w, Pane p, float o0, float o1)
    {
        var lo = new Vector2(w.A - w.W / 2, w.Z); var hi = new Vector2(w.A + w.W / 2, w.Z + w.H); var hard = 0f; for (var k = 0; k < p.Holes.Count; k++)
        {
            var h = p.Holes[k]; var c = new Vector2(h.A, h.Z); var r = new Rng(p.Seed + k * 77); hard += h.R; var n = 7 + r.I(4); var ring = new Vector2[n, 3]; C(0xEAF2F4, Mat.Clean); for (var i = 0; i < n; i++)
            {
                var a = (i + r.F(-0.3f, 0.3f)) * MathF.Tau / n; var far = MathF.Min(w.W, w.H) * (0.35f + 0.9f * hard) * r.F(0.6f, 1.3f); var at = c; for (var s = 0; s < 3; s++) { var d = new Vector2(MathF.Cos(a), MathF.Sin(a)); var to = at + d * far * (s == 0 ? 0.22f : s == 1 ? 0.33f : 0.45f); to = Vector2.Clamp(to, lo, hi); Streak(w.Side, at, to, s == 0 ? 0.011f : s == 1 ? 0.007f : 0.005f, s == 2 ? 0.002f : 0.005f, o0, o1); ring[i, s] = at = to; a += r.F(-0.22f, 0.22f); }
            }
            for (var i = 0; i < n; i++) { if (r.Chance(0.75f)) Streak(w.Side, ring[i, 0], ring[(i + 1) % n, 0], 0.005f, 0.005f, o0, o1); if (r.Chance(0.2f + hard * 0.4f)) Streak(w.Side, ring[i, 1], ring[(i + 1) % n, 1], 0.004f, 0.004f, o0, o1); }
            C(0xF4F8F8, Mat.Clean); Streak(w.Side, c - new Vector2(0.034f, 0), c + new Vector2(0.034f, 0), 0.032f, 0.032f, o0, o1 + 0.001f); C(0x0E0C0C, Mat.Clean); Streak(w.Side, c - new Vector2(0.019f, 0), c + new Vector2(0.019f, 0), 0.018f, 0.018f, o0 - 0.001f, o1 + 0.002f);
        }
    }
    /// <summary>What is left in the frame once the glass has gone: teeth round the edge.</summary>
    void Teeth(Win w, Pane p, float o0, float o1)
    {
        if (p.NoSash) return; var r = new Rng(p.Seed ^ 0x51); C(0xFFFFFF, Mat.Glass); float a0 = w.A - w.W / 2, a1 = w.A + w.W / 2, z0 = w.Z, z1 = w.Z + w.H; void Edge(Vector2 from, Vector2 to, Vector2 into) { var l = Vector2.Distance(from, to); var d = (to - from) / l; for (var t = 0f; t < l;) { var b = r.F(0.10f, 0.26f); if (r.Chance(0.72f)) { var p0 = from + d * t; var p1 = from + d * MathF.Min(l, t + b); var tip = Vector2.Lerp(p0, p1, r.F(0.15f, 0.85f)) + into * r.F(0.06f, 0.30f) * MathF.Min(1, w.W); Vector3 P(Vector2 q, float o) => On(w.Side, q.X, o, q.Y); _m.Raw(P(p0, o0), P(p1, o0), P(tip, o0), P(tip, o0), P(p0, o1), P(p1, o1), P(tip, o1), P(tip, o1)); } t += b; } }
        Edge(new(a0, z0), new(a1, z0), new(0, 1)); Edge(new(a0, z1), new(a1, z1), new(0, -0.8f)); Edge(new(a0, z0), new(a0, z1), new(0.8f, 0)); Edge(new(a1, z0), new(a1, z1), new(-0.8f, 0));
    }
    /// <summary>Bullet holes and axe cuts in the walls.</summary>
    void Scars()
    {
        if (_harm == null) return; var hard = _b.Spec.Walls is Walls.Brick or Walls.Stone or Walls.Adobe; foreach (var q in _harm.Marks) { if (q.Side > 3 || Lost(q.Side, q.A, -0.01f, q.Z)) continue; var c = new Vector2(q.A, q.Z); var s = new Vector2(q.R, 0); C(hard ? 0xD8C8B4 : 0xD2B48A, Mat.Clean); Streak(q.Side, c - s * 1.7f, c + s * 1.9f, q.R * 1.5f, q.R * 1.2f, 0, 0.003f); C(0x120D0A, Mat.Clean); Streak(q.Side, c - s, c + s, q.R, q.R, 0, 0.005f); }
    }
    void Pane(int side, float a0, float a1, float o0, float o1, float z0, float z1, int c = 0xFFFFFF, Mat m = Mat.Glass, int win = -1) => _panes.Add((side, a0, a1, o0, o1, z0, z1, c, m, win));
    void Rim(int side, float a0, float a1, float z0, float z1, float t, float o0, float o1) { Slab(side, a0 - t, a0, o0, o1, z0 - t, z1 + t); Slab(side, a1, a1 + t, o0, o1, z0 - t, z1 + t); Slab(side, a0, a1, o0, o1, z1, z1 + t); Slab(side, a0, a1, o0, o1, z0 - t, z0); }
    void Bars(Win w) { float a = w.A, z = w.Z; if (w.Shop) { var n = Math.Max(2, (int)(w.W / 0.7f)); for (var i = 1; i < n; i++) { var x = a - w.W / 2 + w.W * i / n; Slab(w.Side, x - 0.025f, x + 0.025f, -0.10f, -0.035f, z, z + w.H); } Slab(w.Side, a - w.W / 2, a + w.W / 2, -0.10f, -0.035f, 2.12f, 2.17f); } else { Slab(w.Side, a - 0.025f, a + 0.025f, -0.10f, -0.035f, z, z + w.H); Slab(w.Side, a - w.W / 2, a + w.W / 2, -0.10f, -0.035f, z + w.H * 0.5f - 0.025f, z + w.H * 0.5f + 0.025f); } }
    public static int Stage(World w, Building b) => b.Project < 0 ? 99 : (int)(w.Projects[b.Project].Stand * 9.99f);

    /// <summary>How many models of houses have been made so far.</summary>
    public int Built;
    public Model Exterior(World w, Building b)
    {
        _outSeen[b.Id] = Now; var name = SignText(w, b); var hurt = b.Harm != null ? HurtOf(b.Id) : null; var key = Key(w, b, hurt, name);
        if (_out.TryGetValue(b.Id, out var e) && (e.key == key || e.m != null && Ordered(b))) return e.m; if (e.m != null) _r.Free(e.m);
        Built++; var marks = Outer(w, b, hurt, name); var m = _r.Upload(_m, marks, _txt); _out[b.Id] = (m, key); return m;
    }
    List<int> Outer(World w, Building b, Hurt hurt, string name)
    {
        _w = w; Begin(b); Breaking(b, hurt); var marks = new List<int>(); if (b.Ruined && _m.Break == null) Ruin(marks); else if (b.Ruined && b.Harm.Heap <= 0) { marks.Add(0); C(0x8E8474, Mat.Stone); _m.Break = null; _m.Box(-0.08f, -0.08f, -1.2f, W + 0.08f, D + 0.08f, 0.12f); } else if (b.Project >= 0) Frame(marks, w.Projects[b.Project]); else if (Shell.Cave(b.Kind)) Mound(marks, name); else House(marks, name); while (marks.Count <= OutParts) marks.Add(_m.Mark); return marks;
    }
    public Model Interior(World w, Building b)
    {
        _inSeen[b.Id] = Now; var hurt = b.Harm != null ? HurtOf(b.Id) : null; var key = (hurt?.Stamp ?? 0) * 100000 + b.Inner; if (_in.TryGetValue(b.Id, out var e) && (e.key == key || e.m != null && (hurt is { Within: true } || Ordered(b)))) return e.m; if (e.m != null) _r.Free(e.m); Built++; var marks = Inner(w, b, hurt); var m = _r.Upload(_m, marks, _txt); _in[b.Id] = (m, key); return m;
    }
    List<int> Inner(World w, Building b, Hurt hurt) { _w = w; Begin(b); Breaking(b, hurt, true); var marks = new List<int>(); if (Shell.Cave(b.Kind)) Hollow(marks); else Inside(marks); return marks; }

    // ------------------------------------------------------------------ hands on the other cores

    /// <summary>
    /// One model being made on another core. It is ordered once the scene is laid out and fetched before the simulation
    /// takes its next step, so nothing about the house can change while somebody is measuring it.
    /// </summary>
    public sealed class Job { public Building B; public bool Within; internal Houses By; internal List<int> Marks; internal Task Work; }
    readonly List<Job> _jobs = new(); readonly Stack<Houses> _idle = new(); public int Pending => _jobs.Count;
    bool Ordered(Building b) { foreach (var j in _jobs) if (j.B == b) return true; return false; }
    public void Order(World w, Building b, bool within)
    {
        if (Ordered(b)) return; var hurt = HurtOf(b.Id); var name = SignText(w, b); w.PlanOf(b); var by = _idle.Count > 0 ? _idle.Pop() : new Houses(_r, _t); var j = new Job { B = b, Within = within, By = by }; _jobs.Add(j); j.Work = Task.Run(() => j.Marks = within ? by.Inner(w, b, hurt) : by.Outer(w, b, hurt, name));
    }
    /// <summary>Takes in everything that was ordered. What came loose is in the shards of each house.</summary>
    public void Fetch(World w, Action<Job> then)
    {
        if (_jobs.Count == 0) return; foreach (var j in _jobs) j.Work.Wait(); var all = _jobs.ToArray(); _jobs.Clear();
        foreach (var j in all)
        {
            var b = j.B; var hurt = HurtOf(b.Id); var on = j.Within ? _in : _out; var key = j.Within ? (hurt?.Stamp ?? 0) * 100000 + b.Inner : Key(w, b, hurt, SignText(w, b)); if (on.TryGetValue(b.Id, out var e) && e.m != null) _r.Free(e.m); (j.Within ? _inSeen : _outSeen)[b.Id] = Now; on[b.Id] = (_r.Upload(j.By._m, j.Marks, j.By._txt), key); Built++; j.By._m = null; _idle.Push(j.By); then?.Invoke(j);
        }
    }
    static int Key(World w, Building b, Hurt hurt, string name) => HashCode.Combine(Stage(w, b) * 1000 + (hurt?.Stamp ?? 0) + (b.Biz is { Fallen: > 0 } ? 7 : 0), b.Ruined, name, b.Biz?.Closed ?? false, b.ForSale, b.Kind, b.Facing);
    float[] _fit, _wasFit;
    void Breaking(Building b, Hurt h, bool inner = false) { _fit = h?.Fit; _wasFit = h?.WasFit; _harm = h != null ? b.Harm : null; _razed = h?.Razed ?? false; _wasRazed = h?.WasRazed ?? false; if (h != null && (h.Now != null || inner && (_fit != null || _wasFit != null))) _m.Break = new Breaker(h.Now ?? new Fabric(b), h.Was, _m.Map, b.Seed, Ordered(b) ? new() : h.Shards); } // while another hand is sorting the pieces, they are not counted twice

    /// <summary>One piece of furniture by itself, standing at the corner the house is measured from.</summary>
    public Model Single(World w, Building b, FurnItem f) { _w = w; Begin(b); _fit = _wasFit = null; _harm = null; _razed = _wasRazed = false; _m.Break = null; Piece(f with { U = 0, V = 0 }, 0); return _r.Upload(_m, [0, _m.Mark], null); }
    public bool Furnished(Building b) => _in.ContainsKey(b.Id);
    static string SignText(World w, Building b) => b.Biz is { Closed: true } ? "CLOSED" : b.Kind is BKind.Farm or BKind.Ranch or BKind.Trapper or BKind.LumberCamp or BKind.Hideout ? null : !string.IsNullOrEmpty(b.Sign) ? b.Sign : b.Kind switch { BKind.Church => "", BKind.Station => w.T(b.Town)?.Name ?? "Depot", BKind.Sheriff => "Sheriff", BKind.TownHall => "Town Hall", BKind.School => "School", _ => b.Biz != null && b.Kind is not (BKind.Farm or BKind.Ranch or BKind.Trapper or BKind.LumberCamp or BKind.Hideout) ? b.Biz.Name : "" };

    void Begin(Building b)
    {
        _inner = false;         _b = b; W = b.W; D = b.D; _wins = Shell.Windows(b); _m = new Mb { Map = p => { var q = b.ToWorld(p.X, p.Y); return new(q.X - b.X0, q.Y - b.Y0, p.Z); } }; _txt = new(); _rng = new Rng(b.Seed); var s = b.Spec;
        int[] paint = [0xE9E1D0, 0xE6D5AA, 0xA3B191, 0x98ABB0, 0xA24A38, 0xCFA256, 0xA8947A, 0xCFA08C, 0x93905F, 0xD8D2C4, 0xB98A5A, 0x7F9790], brick = [0x9A5240, 0x86483A, 0xA6664E, 0x92543F], roofs = [0x6E5748, 0x5C534C, 0x80503C, 0x525E58, 0x74624C];
        _wallM = s.Walls switch { Walls.Wood => Mat.Siding, Walls.Brick => Mat.Brick, Walls.Log => Mat.Log, Walls.Stone => Mat.Stone, _ => Mat.Plaster };
        _wall = s.Walls switch { Walls.Wood => paint[b.Tint % paint.Length], Walls.Brick => brick[b.Tint % brick.Length], Walls.Log => b.Tint % 2 == 0 ? 0x94714F : 0x86684C, Walls.Stone => 0xA89C8A, _ => 0xD8BE98 };
        if (b.Kind is BKind.Shack or BKind.CoalMine or BKind.IronMine or BKind.CopperMine or BKind.GoldMine or BKind.Quarry or BKind.ClayPit or BKind.Sawmill or BKind.Carpenter or BKind.Blacksmith) { _wallM = Mat.Boards; _wall = b.Tint % 3 == 0 ? 0x8E7A62 : b.Tint % 3 == 1 ? 0xA08666 : 0x7E7264; }
        if (b.Kind is BKind.Livery or BKind.Barn) { _wallM = Mat.Boards; _wall = b.Kind == BKind.Barn ? b.Tint % 3 == 2 ? 0x8E7A62 : 0x963A2C : b.Tint % 2 == 0 ? 0x9C4232 : 0x8A6A4A; }
        if (b.Kind == BKind.Church) _wall = 0xF0EADC; if (b.Kind == BKind.School) _wall = b.Tint % 2 == 0 ? 0xA8432F : 0xEDE5D2;
        _trim = s.Walls == Walls.Brick ? 0xD9CDB4 : s.Walls == Walls.Log ? 0x5E4632 : _wallM == Mat.Boards ? 0x5E4E3E : _wall == 0xA24A38 || b.Tint % 4 != 0 ? 0xF2EBDC : 0x4E6456; _door = new[] { 0x6B3E28, 0x3F5A4E, 0x7A2E26, 0x4A4A5C, 0x8A6034 }[b.Tint / 7 % 5];
        _roofM = b.Kind is BKind.Foundry or BKind.Kiln or BKind.Sawmill or BKind.Quarry or BKind.ClayPit or BKind.Power ? Mat.Tin : Mat.Shingle; _roofC = _roofM == Mat.Tin ? 0x8E8A84 : roofs[b.Tint / 5 % roofs.Length]; Dress(b);
    }

    // ------------------------------------------------------------------ helpers that think in walls: side 0 front, 1 right, 2 back, 3 left

    Vector3 On(int side, float a, float o, float z) => side switch { 0 => V(a, -o, z), 1 => V(W + o, a, z), 2 => V(a, D + o, z), _ => V(-o, a, z) };
    float Len(int side) => (side & 1) == 0 ? W : D;
    void Slab(int side, float a0, float a1, float o0, float o1, float z0, float z1) => _m.Hull(On(side, a0, o0, z0), On(side, a1, o0, z0), On(side, a1, o1, z0), On(side, a0, o1, z0), On(side, a0, o0, z1), On(side, a1, o0, z1), On(side, a1, o1, z1), On(side, a0, o1, z1));
    Mb C(int c, Mat m = Mat.Plain) => _m.Use(c, m);

    void Blind(int side, float a, float z, float w = 0.95f, float h = 1.35f, bool shutters = false, bool arched = false)
    {
        var closed = _b.Biz is { Closed: true }; C(_trim); Slab(side, a - w / 2 - 0.10f, a + w / 2 + 0.10f, 0, 0.06f, z - 0.10f, z + h + 0.10f); Slab(side, a - w / 2 - 0.16f, a + w / 2 + 0.16f, 0, 0.14f, z - 0.16f, z - 0.08f); if (arched) Slab(side, a - w / 2 - 0.16f, a + w / 2 + 0.16f, 0, 0.12f, z + h + 0.08f, z + h + 0.22f);
        C(0xFFFFFF, Mat.Glass); Slab(side, a - w / 2, a + w / 2, 0, 0.075f, z, z + h); C(_trim); Slab(side, a - 0.025f, a + 0.025f, 0, 0.095f, z, z + h); Slab(side, a - w / 2, a + w / 2, 0, 0.095f, z + h * 0.5f - 0.025f, z + h * 0.5f + 0.025f);
        if (shutters) { C(_door, Mat.Boards); Slab(side, a - w / 2 - 0.52f, a - w / 2 - 0.12f, 0, 0.07f, z - 0.05f, z + h + 0.05f); Slab(side, a + w / 2 + 0.12f, a + w / 2 + 0.52f, 0, 0.07f, z - 0.05f, z + h + 0.05f); }
        if (closed) { C(0x9A8466, Mat.Boards); Slab(side, a - w / 2 - 0.15f, a + w / 2 + 0.15f, 0.08f, 0.12f, z + 0.15f, z + 0.42f); Slab(side, a - w / 2 - 0.12f, a + w / 2 + 0.18f, 0.08f, 0.12f, z + 0.68f, z + 0.95f); }
    }
    void Window(Win q)
    {
        var (side, a, z, w, h, _, shutters, arched, _) = q; var closed = _b.Biz is { Closed: true }; C(_trim); Rim(side, a - w / 2, a + w / 2, z, z + h, 0.10f, -0.06f, 0.06f); Slab(side, a - w / 2 - 0.16f, a + w / 2 + 0.16f, 0, 0.14f, z - 0.16f, z - 0.08f); if (arched) Slab(side, a - w / 2 - 0.16f, a + w / 2 + 0.16f, 0, 0.12f, z + h + 0.08f, z + h + 0.22f);
        Pane(side, a - w / 2, a + w / 2, -0.075f, -0.06f, z, z + h, win: _wins.IndexOf(q)); if (Broken(q) is not { NoSash: true }) Bars(q);
        if (shutters) { C(_door, Mat.Boards); Slab(side, a - w / 2 - 0.52f, a - w / 2 - 0.12f, 0, 0.07f, z - 0.05f, z + h + 0.05f); Slab(side, a + w / 2 + 0.12f, a + w / 2 + 0.52f, 0, 0.07f, z - 0.05f, z + h + 0.05f); }
        if (closed) { C(0x9A8466, Mat.Boards); Slab(side, a - w / 2 - 0.15f, a + w / 2 + 0.15f, 0.06f, 0.10f, z + 0.15f, z + 0.42f); Slab(side, a - w / 2 - 0.12f, a + w / 2 + 0.18f, 0.06f, 0.10f, z + 0.68f, z + 0.95f); }
    }
    void ShopWindow(Win q)
    {
        var (side, a, z, w, h) = (q.Side, q.A, q.Z, q.W, q.H); C(_trim); Rim(side, a - w / 2, a + w / 2, z, z + h, 0.12f, -0.06f, 0.10f); C(_door, Mat.Boards); Slab(side, a - w / 2, a + w / 2, 0, 0.13f, 0.30f, 0.80f); C(_trim); if (Broken(q) is not { NoSash: true }) Bars(q); Pane(side, a - w / 2, a + w / 2, -0.075f, -0.06f, z, z + h, win: _wins.IndexOf(q));
        if (_b.Biz is { Closed: true }) { C(0x9A8466, Mat.Boards); Slab(side, a - w / 2 - 0.1f, a + w / 2 + 0.1f, 0.10f, 0.15f, 1.1f, 1.4f); Slab(side, a - w / 2 - 0.1f, a + w / 2 + 0.1f, 0.10f, 0.15f, 1.9f, 2.2f); }
    }
    /// <summary>The frame and step of the front door. The door itself is a separate part, so that it can stand open.</summary>
    void DoorFrame(float z, float a, float w, float h)
    {
        C(_trim); Slab(0, a - w / 2 - 0.12f, a - w / 2, -0.16f, 0.08f, z, z + h + 0.14f); Slab(0, a + w / 2, a + w / 2 + 0.12f, -0.16f, 0.08f, z, z + h + 0.14f); Slab(0, a - w / 2, a + w / 2, -0.16f, 0.08f, z + h, z + h + 0.14f); if (z < 1) { C(0x948A7C, Mat.Stone); Slab(0, a - w / 2 - 0.2f, a + w / 2 + 0.2f, 0, 0.45f, -0.3f, 0.16f); } C(Mb.Dim(_trim, 0.8f)); Slab(0, a - w / 2, a + w / 2, -0.14f, 0.04f, z - 0.05f, z + 0.012f);
    }
    /// <summary>The doors hung in the opening, shut.</summary>
    void Leaves(float z, float a, float w, float h, Way kind, bool glass)
    {
        void One(float x0, float x1, bool knobRight)
        {
            float c = (x0 + x1) / 2, q = (x1 - x0) * 0.34f; C(_door, Mat.Boards); if (!glass) Slab(0, x0, x1, -0.10f, -0.05f, z + 0.012f, z + h); else { Slab(0, x0, x1, -0.10f, -0.05f, z + 0.012f, z + 1.0f); Slab(0, x0, x1, -0.10f, -0.05f, z + 1.9f, z + h); Slab(0, x0, c - q, -0.10f, -0.05f, z + 1.0f, z + 1.9f); Slab(0, c + q, x1, -0.10f, -0.05f, z + 1.0f, z + 1.9f); C(0xFFFFFF, Mat.Glass); Slab(0, c - q, c + q, -0.08f, -0.07f, z + 1.0f, z + 1.9f); }
            C(Mb.Dim(_door, 0.8f)); Slab(0, c - q, c + q, -0.05f, -0.035f, z + 0.2f, z + 0.8f); if (!glass) Slab(0, c - q, c + q, -0.05f, -0.035f, z + 1.0f, z + 1.85f); foreach (var q2 in _harm?.Marks ?? []) if (q2.Side == (z < 1 ? 8 : 9) && q2.A > x0 + 0.04f && q2.A < x1 - 0.04f) { var p = new Vector2(q2.A, q2.Z); var s = new Vector2(0.02f + q2.R * 0.25f, q2.R * 1.5f); C(0xD2B48A, Mat.Clean); Streak(0, p - s * 1.35f, p + s * 1.35f, q2.R * 0.42f, q2.R * 0.3f, -0.05f, -0.034f); C(0x120D0A, Mat.Clean); Streak(0, p - s, p + s, q2.R * 0.22f, q2.R * 0.14f, -0.05f, -0.033f); } C(0xD0A848, Mat.Metal); var k = knobRight ? x1 - 0.12f : x0 + 0.05f; Slab(0, k, k + 0.07f, -0.05f, 0.0f, z + 0.9f, z + 1.0f);
        }
        if (kind == Way.Single) One(a - w / 2, a + w / 2, true); else if (kind == Way.Double) { One(a - w / 2, a - 0.005f, true); One(a + 0.005f, a + w / 2, false); } else if (kind == Way.Bat) { C(0x8A4A2C, Mat.Boards); Slab(0, a - 0.58f, a - 0.02f, -0.08f, -0.03f, 0.75f, 1.75f); Slab(0, a + 0.02f, a + 0.58f, -0.08f, -0.03f, 0.75f, 1.75f); }
    }
    void BarnDoor(int side, float a, float w, float h, bool open)
    {
        foreach (var s in new[] { -1, 1 }) { var c = open ? a + s * (w * 0.72f) : a + s * w * 0.25f; C(Mb.Dim(_wall, 1.12f), Mat.Boards); Slab(side, c - w / 4, c + w / 4, 0.03f, 0.10f, 0.08f, h); C(_trim); Slab(side, c - w / 4, c + w / 4, 0.03f, 0.13f, 0.12f, 0.26f); Slab(side, c - w / 4, c + w / 4, 0.03f, 0.13f, h - 0.16f, h - 0.02f); Slab(side, c - w / 4, c - w / 4 + 0.1f, 0.03f, 0.13f, 0.12f, h); Slab(side, c + w / 4 - 0.1f, c + w / 4, 0.03f, 0.13f, 0.12f, h); } C(0x3A3630, Mat.Metal); Slab(side, a - w, a + w, 0.04f, 0.10f, h + 0.02f, h + 0.10f);
    }
    /// <summary>Painted letters on a wall or board, centred at (a, z), never wider than <paramref name="max"/>.</summary>
    void Letters(int side, float a, float o, float z, string s, float size, float max, int color) { if (string.IsNullOrEmpty(s)) return; if (_m.Break != null) { var w = MathF.Min(max, _t.Width(s, size)) / 2; for (var i = -3; i <= 3; i++) if (Lost(side, a + w * i / 3, o - 0.1f, z)) return; } var flip = side is 1 or 2 ? -1 : 1; _t.Lay(_txt, s, size, max, color, (x, y) => _m.Map(On(side, a + x * flip, o, z + y))); }
    void Corners(float z0, float z1) { C(_trim); foreach (var (x, y) in new[] { (0f, 0f), (W, 0f), (0f, D), (W, D) }) _m.Box(x - (x == 0 ? 0.05f : 0.10f), y - (y == 0 ? 0.05f : 0.10f), z0, x + (x == 0 ? 0.10f : 0.05f), y + (y == 0 ? 0.10f : 0.05f), z1); }
    void Chimney(float u, float v, float z0, float z1, bool brick = true) { C(brick ? 0x9A5440 : 0x9A8E7E, brick ? Mat.Brick : Mat.Stone); _m.Box(u - 0.32f, v - 0.32f, z0, u + 0.32f, v + 0.32f, z1); C(0x6E6258); _m.Box(u - 0.38f, v - 0.38f, z1 - 0.12f, u + 0.38f, v + 0.38f, z1); C(0x1C1816, Mat.Clean); _m.Box(u - 0.2f, v - 0.2f, z1, u + 0.2f, v + 0.2f, z1 + 0.02f); }
    void Pipe(float u, float v, float z0, float z1, float r = 0.10f) { C(0x4A4642, Mat.Metal); _m.Post(u, v, z0, z1, r, 7); _m.Rod(V(u, v, z1 + 0.06f), V(u, v, z1 + 0.20f), r * 2.1f, 0.02f, 7); }
    void Stack(float u, float v, float z1, float r) { C(0x9A5440, Mat.Brick); _m.Rod(V(u, v, 0), V(u, v, z1), r, r * 0.68f, 10); C(0x6A4034, Mat.Brick); _m.Rod(V(u, v, z1 - 0.5f), V(u, v, z1), r * 0.78f, r * 0.84f, 10); C(0x141110, Mat.Clean); _m.Rod(V(u, v, z1), V(u, v, z1 + 0.02f), r * 0.6f, r * 0.6f, 10); }

    /// <summary>Where smoke leaves this building, relative to its corner, or null when it has no chimney.</summary>
    public static Vector3? Flue(Building b)
    {
        float w = b.W, d = b.D; (float u, float v, float z)? q = b.Kind switch { BKind.Foundry => (w - 2.2f, d - 2.0f, 13.6f), BKind.Power => (w - 2.0f, d - 2.0f, 12.6f), BKind.Kiln => (2.2f, d - 2.4f, 8.2f), BKind.Distillery => (w - 1.6f, d - 1.6f, 8.6f), BKind.Blacksmith => (w / 2, d - 1.0f, 6.3f), BKind.Bakery => (w - 1.4f, d - 1.4f, 5.6f), BKind.Church or BKind.Shack when b.Kind == BKind.Church => null, BKind.Livery or BKind.Barn or BKind.Quarry or BKind.ClayPit or BKind.Carpenter or BKind.Bank or BKind.Undertaker => null, BKind.CoalMine or BKind.IronMine or BKind.CopperMine or BKind.GoldMine or BKind.Mill or BKind.Sawmill => null, BKind.Shack or BKind.Hovel => (1.0f, d - 1.0f, 3.9f), BKind.Tenement => (w - 2.2f, 2.0f, Shell.Top(b) + 1.6f), _ when b.Tier == Tier.Poor => (1.0f, d - 1.0f, 3.9f), _ => (w - 1.5f, d * 0.62f, Shell.Peak(b) + 1.5f) };
        if (q is not { } f) return null; var p = b.ToWorld(f.u, f.v); return new(p.X, p.Y, b.Z + f.z);
    }

    // ------------------------------------------------------------------ outside

    void House(List<int> marks, string sign)
    {
        var s = _b.Spec; var k = _b.Kind; float h0 = 0.25f, h1 = h0 + World.LevelH, top = h0 + s.Levels * World.LevelH, du = _b.DoorU; var shop = Specs.Retail(k) && k is not (BKind.Blacksmith or BKind.Carpenter); var r = _rng; r.Chance(0.4f); Openings();
        marks.Add(0); C(0x8E8474, Mat.Stone); foreach (var side in new[] { 0, 1, 2, 3 }) Slab(side, -0.08f, Len(side) + 0.08f, -0.14f, 0.08f, -1.2f, h0); // the footing runs under the walls only: the floor between them belongs to the rooms
        var open = k is BKind.Sawmill or BKind.Kiln or BKind.Blacksmith or BKind.Quarry or BKind.ClayPit;
        C(_wall, _wallM); Walls4(h0, h1); if (!open && _wallM != Mat.Log) Corners(h0, h1);
        if (_wallM == Mat.Log) { C(Mb.Dim(_wall, 0.85f), Mat.Boards); foreach (var (x, y) in new[] { (0f, 0f), (W, 0f), (0f, D), (W, D) }) for (var z = h0 + 0.15f; z < h1; z += 0.6f) { _m.Rod(V(x - 0.28f, y, z), V(x + 0.28f, y, z), 0.14f, 0.14f, 6); _m.Rod(V(x, y - 0.28f, z + 0.3f), V(x, y + 0.28f, z + 0.3f), 0.14f, 0.14f, 6); } }

        // ground floor openings
        var (dw, dh, way, glazed) = Shell.DoorOf(_b); _dark.Clear(); if (way == Way.Barn) _dark.Add((du - dw / 2, du + dw / 2, 0.25f + dh)); else if (way == Way.Bat) _dark.Add((du - 0.6f, du + 0.6f, 2.5f));
        foreach (var q in _wins) if (q.Level == 0) { if (q.Shop) ShopWindow(q); else Window(q); }
        if (k == BKind.Sheriff) foreach (var side in new[] { 1, 2, 3 }) { C(0x2A2826, Mat.Metal); for (var i = 0; i < 4; i++) { var a = Len(side) * 0.5f - 0.36f + i * 0.24f; Slab(side, a - 0.02f, a + 0.02f, 0.08f, 0.15f, 1.0f, 2.4f); } }

        marks.Add(_m.Mark);
        if (s.Levels > 1)
        {
            C(_wall, _wallM); Walls4(h1, h1 + World.LevelH); if (_wallM != Mat.Log) Corners(h1, h1 + World.LevelH); C(_trim); foreach (var side in new[] { 0, 1, 2, 3 }) Slab(side, -0.06f, Len(side) + 0.06f, 0, 0.08f, h1 - 0.10f, h1 + 0.10f);
            foreach (var q in _wins) if (q.Level == 1) Window(q); else if (q.Level > 1) Pane(q.Side, q.A - q.W / 2, q.A + q.W / 2, -0.075f, -0.06f, q.Z, q.Z + q.H, win: _wins.IndexOf(q)); // the glass of the top floor is drawn with all the rest, its walls come last
        }
        Scars();

        marks.Add(_m.Mark); Roofing(top, sign, shop);
        marks.Add(_m.Mark); Fittings(top); Trappings(top); foreach (var q in _panes) if (q.win >= 0 && _harm?.Of(q.win) is { Out: false } p) Cracks(_wins[q.win], p, -0.058f, -0.054f);
        marks.Add(_m.Mark); foreach (var q in _panes) { var p = q.win >= 0 ? _harm?.Of(q.win) : null; if (p is { Out: true }) { if (!Lost(q.side, (q.a0 + q.a1) / 2, -0.05f, q.z0 - 0.05f)) Teeth(_wins[q.win], p, q.o0, q.o1); continue; } C(q.c, q.m); Slab(q.side, q.a0 + 0.002f, q.a1 - 0.002f, q.o0, q.o1, q.z0 + 0.002f, q.z1 - 0.002f); }
        marks.Add(_m.Mark); Leaves(0.25f, du, dw, dh, way, glazed);
        marks.Add(_m.Mark); Porch(true);
        marks.Add(_m.Mark); Porch(false);
        marks.Add(_m.Mark); if (way == Way.Barn) BarnDoor(0, du, dw, 0.25f + dh, k != BKind.Carpenter); else DoorFrame(0.25f, du, dw, dh);
        marks.Add(_m.Mark); if (Shell.Balcony(_b)) Leaves(h1, Shell.BalcU, Shell.BalcW, Shell.BalcH, Way.Single, true);
        marks.Add(_m.Mark); C(0x16110E, Mat.Clean); foreach (var q in _dark) Slab(0, q.a0, q.a1, -0.22f, -0.20f, 0.25f, q.z);
        marks.Add(_m.Mark); if (s.Levels > 2) { C(_wall, _wallM); Walls4(h1 + World.LevelH, top); if (_wallM != Mat.Log) Corners(h1 + World.LevelH, top); foreach (var q in _wins) if (q.Level > 1) Window(q); }
        marks.Add(_m.Mark); if (Shell.Balcony(_b)) DoorFrame(h1, Shell.BalcU, Shell.BalcW, Shell.BalcH);
        marks.Add(_m.Mark);
    }

    void Roofing(float top, string sign, bool shop)
    {
        var s = _b.Spec; var k = _b.Kind; var alongU = Shell.RidgeAlongU(_b); var rise = Shell.Rise(_b); (int, Mat) roof = (_roofC, _roofM), end = (_wall, _wallM == Mat.Log ? Mat.Boards : _wallM);
        switch (s.Roof)
        {
            case Roof.Gable:
                _m.Gable(0, 0, W, D, top, rise, alongU, 0.45f, 0.10f, roof, end, _trim); if (!alongU && rise > 1.6f && k != BKind.Church) { if (k is BKind.Livery or BKind.Barn) { C(0x1A1512, Mat.Clean); Slab(0, W / 2 - 0.7f, W / 2 + 0.7f, 0, 0.04f, top + 0.15f, top + 1.5f); C(_trim); Slab(0, W / 2 - 0.82f, W / 2 - 0.7f, 0, 0.09f, top + 0.1f, top + 1.6f); Slab(0, W / 2 + 0.7f, W / 2 + 0.82f, 0, 0.09f, top + 0.1f, top + 1.6f); C(0x5E4836); _m.Box(W / 2 - 0.08f, -1.5f, top + rise - 0.5f, W / 2 + 0.08f, 0.3f, top + rise - 0.34f); C(0xB89A68); _m.Post(W / 2, -1.35f, top - 0.2f, top + rise - 0.5f, 0.02f, 4); } else Blind(0, W / 2, top + 0.2f, 0.7f, 0.85f); } break;
            case Roof.Hip: _m.Hip(0, 0, W, D, top, 1.9f, 0.55f, _roofC, _roofM); break;
            case Roof.Flat: C(Mb.Dim(_roofC, 0.8f), Mat.Earth); _m.Box(0.1f, 0.1f, top, W - 0.1f, D - 0.1f, top + 0.08f); C(_wall, _wallM); foreach (var side in new[] { 0, 1, 2, 3 }) Slab(side, 0, Len(side), -0.25f, 0.02f, top, top + 0.75f); C(_trim); foreach (var side in new[] { 0, 1, 2, 3 }) { Slab(side, -0.18f, Len(side) + 0.18f, -0.3f, 0.18f, top + 0.72f, top + 0.88f); Slab(side, -0.10f, Len(side) + 0.10f, 0, 0.12f, top + 0.10f, top + 0.22f); for (var a = 0.4f; a < Len(side); a += 0.8f) Slab(side, a - 0.08f, a + 0.08f, 0, 0.15f, top + 0.52f, top + 0.72f); } break;
            case Roof.Shed: C(_roofC, _roofM); _m.Hull(V(-0.4f, -0.5f, top + 0.75f), V(W + 0.4f, -0.5f, top + 0.75f), V(W + 0.4f, D + 0.4f, top - 0.1f), V(-0.4f, D + 0.4f, top - 0.1f), V(-0.4f, -0.5f, top + 0.87f), V(W + 0.4f, -0.5f, top + 0.87f), V(W + 0.4f, D + 0.4f, top + 0.02f), V(-0.4f, D + 0.4f, top + 0.02f)); C(_wall, _wallM); _m.Hull(V(0, 0, top), V(W, 0, top), V(W, 0.1f, top), V(0, 0.1f, top), V(0, 0, top + 0.75f), V(W, 0, top + 0.75f), V(W, 0.1f, top + 0.74f), V(0, 0.1f, top + 0.74f)); foreach (var x in new[] { 0f, W }) _m.Poly(V(W / 2, D / 2, top), V(x, 0, top), V(x, D, top), V(x, 0, top + 0.75f)); break;
            case Roof.FalseFront:
                _m.Gable(0.02f, 0.48f, W - 0.02f, D, top, Math.Min(1.7f, W * 0.15f), false, 0.22f, 0.09f, roof, end, _trim); { var z = top; float hh = k == BKind.Saloon ? 1.9f : 1.55f + _b.Tint % 3 * 0.15f; var style = _b.Tint / 3 % 3; C(_wall, _wallM); Slab(0, -0.05f, W + 0.05f, -0.22f, 0.0f, z - 0.05f, z + hh); C(_trim);
                    if (style == 0) { Slab(0, -0.22f, W + 0.22f, -0.28f, 0.26f, z + hh - 0.04f, z + hh + 0.14f); Slab(0, -0.14f, W + 0.14f, -0.22f, 0.14f, z + hh - 0.18f, z + hh - 0.04f); for (var a = 0.3f; a < W; a += 0.7f) Slab(0, a - 0.06f, a + 0.06f, 0, 0.2f, z + hh - 0.36f, z + hh - 0.18f); }
                    else if (style == 1) { C(_wall, _wallM); Slab(0, W * 0.22f, W * 0.78f, -0.22f, 0.0f, z + hh, z + hh + 0.55f); C(_trim); Slab(0, -0.12f, W * 0.22f, -0.25f, 0.16f, z + hh - 0.04f, z + hh + 0.08f); Slab(0, W * 0.78f, W + 0.12f, -0.25f, 0.16f, z + hh - 0.04f, z + hh + 0.08f); Slab(0, W * 0.22f - 0.1f, W * 0.78f + 0.1f, -0.25f, 0.18f, z + hh + 0.52f, z + hh + 0.66f); }
                    else { C(_wall, _wallM); for (var i = 0; i < 8; i++) { float a = i / 8f, b = (i + 1) / 8f, y = MathF.Sin((a + b) / 2 * MathF.PI) * 0.75f; Slab(0, W * a, W * b, -0.22f, 0.0f, z + hh - 0.02f, z + hh + y); C(_trim); Slab(0, W * a - 0.03f, W * b + 0.03f, -0.26f, 0.14f, z + hh + y - 0.02f, z + hh + y + 0.12f); C(_wall, _wallM); } }
                    if (!string.IsNullOrEmpty(sign)) { var bw = Math.Min(W - 0.8f, Math.Max(3.4f, _t.Width(sign, 0.62f) + 0.8f)); C(_b.Biz is { Closed: true } ? 0xA89A84 : new[] { 0x3E2A20, 0x2E4038, 0xE8DCC0, 0x5A2420, 0x2C3444 }[_b.Tint / 11 % 5], Mat.Canvas); Slab(0, W / 2 - bw / 2, W / 2 + bw / 2, 0, 0.09f, z + 0.28f, z + 1.22f); C(0xC8A050); foreach (var q in new[] { 0.24f, 1.20f }) Slab(0, W / 2 - bw / 2 - 0.05f, W / 2 + bw / 2 + 0.05f, 0, 0.12f, z + q, z + q + 0.07f); Letters(0, W / 2, 0.13f, z + 0.75f, sign, 0.62f, bw - 0.4f, _b.Tint / 11 % 5 == 2 || _b.Biz is { Closed: true } ? 0x3A2218 : 0xF6E6B8); } } break;
        }
        if (s.Roof != Roof.FalseFront && !string.IsNullOrEmpty(sign))
        {
            var bw = Math.Min(W - 0.4f, Math.Max(2.6f, _t.Width(sign, 0.52f) + 0.7f)); var z = k == BKind.Livery ? 3.35f : s.Levels > 1 ? 3.15f : k == BKind.Station ? 3.02f : k is BKind.Farm or BKind.Ranch && s.Porch ? 3.62f : Math.Min(top - 0.45f, 2.95f); var o = k == BKind.Station ? 3.3f : 0.05f; if (k is BKind.Hotel or BKind.TownHall or BKind.Bank || _b.Tier == Tier.Fine) { z = top + 0.05f; if (_b.Tier == Tier.Fine) o = 0.2f; } C(k == BKind.Livery ? 0xE8DCC0 : 0x34281F, Mat.Canvas); Slab(0, _b.DoorU - bw / 2, _b.DoorU + bw / 2, o, o + 0.09f, z, z + 0.72f); Letters(0, _b.DoorU, o + 0.13f, z + 0.36f, sign, 0.52f, bw - 0.3f, k == BKind.Livery ? 0x5A2018 : 0xF2E2B4);
        }
        // chimneys and stacks
        if (Flue(_b) is not null)
        {
            switch (k)
            {
                case BKind.Hovel: case BKind.Saloon or BKind.Store or BKind.Boarding or BKind.Tailor when _b.Tier == Tier.Poor: Pipe(1.0f, D - 1.0f, top - 0.2f, 3.8f, 0.08f); break; case BKind.Tenement: break;
                case BKind.Foundry: Stack(W - 2.2f, D - 2.0f, 13.5f, 0.95f); Stack(W - 5.0f, D - 2.0f, 11.0f, 0.75f); break; case BKind.Power: Stack(W - 2.0f, D - 2.0f, 12.5f, 0.85f); break; case BKind.Kiln: Stack(2.2f, D - 2.4f, 8.0f, 0.7f); break;
                case BKind.Distillery: Pipe(W - 1.6f, D - 1.6f, top, 8.3f, 0.22f); break; case BKind.Blacksmith: Chimney(W / 2, D - 1.0f, top, 6.2f); break; case BKind.Bakery: Chimney(W - 1.4f, D - 1.4f, top, 5.5f); break; case BKind.Shack: Pipe(1.0f, D - 1.0f, top - 0.2f, 3.6f, 0.08f); break;
                default: if (s.Walls is Walls.Log or Walls.Stone) Chimney(W - 1.5f, D * 0.62f, top - 0.3f, Shell.Peak(_b) + 1.4f, false); else Chimney(W - 1.5f, D * 0.62f, top - 0.3f, Shell.Peak(_b) + 1.4f); break;
            }
        }
    }

    /// <summary>The porch in two halves: the deck with its posts, which stays, and what is overhead, which is thinned out when somebody is under it.</summary>
    void Porch(bool under)
    {
        var s = _b.Spec; var k = _b.Kind; if (!s.Porch) return; var two = Shell.Balcony(_b); float zr = two ? Shell.Floor + World.LevelH - 0.16f : 2.95f, dp = Shell.PorchDepth(k);
        if (under) { C(0xA88A64, Mat.Floor); _m.Box(0, -dp, -0.25f, W, 0, 0.18f); C(0x6E5A44); _m.Box(-0.02f, -dp - 0.04f, -0.3f, W + 0.02f, -dp + 0.02f, 0.12f); }
        if (k is BKind.Bank or BKind.TownHall or BKind.Church or BKind.School) { if (k is BKind.Bank or BKind.TownHall) { if (under) { C(0xE4DAC4, Mat.Plaster); for (var i = 0; i < 4; i++) { var a = _b.DoorU + (i - 1.5f) * 2.1f; _m.Post(a, -1.5f, 0.18f, 3.05f, 0.21f, 10); _m.Cube(a, -1.5f, 0.28f, 0.56f, 0.56f, 0.2f); _m.Cube(a, -1.5f, 3.05f, 0.56f, 0.56f, 0.18f); } return; } C(0xE4DAC4, Mat.Plaster); _m.Box(_b.DoorU - 3.7f, -1.9f, 3.12f, _b.DoorU + 3.7f, 0, 3.42f); _m.Gable(_b.DoorU - 3.7f, -1.9f, _b.DoorU + 3.7f, 0, 3.42f, 1.0f, false, 0.12f, 0.1f, (0xD8CCB4, Mat.Plain), (0xE4DAC4, Mat.Plaster), 0xE4DAC4); } return; }
        if (under) {
        var post = s.Walls == Walls.Log ? 0x7A5E44 : _trim; C(post); var n = Math.Max(2, (int)MathF.Round(W / 2.8f)); for (var i = 0; i <= n; i++) { var a = 0.12f + (W - 0.24f) * i / n; if (MathF.Abs(a - _b.DoorU) < 0.7f) continue; _m.Box(a - 0.065f, -dp + 0.08f, 0.18f, a + 0.065f, -dp + 0.21f, zr); C(Mb.Dim(post, 0.92f)); foreach (var q in new[] { -1, 1 }) _m.Hull(V(a, -dp + 0.1f, zr - 0.42f), V(a + q * 0.05f, -dp + 0.1f, zr - 0.42f), V(a + q * 0.05f, -dp + 0.18f, zr - 0.42f), V(a, -dp + 0.18f, zr - 0.42f), V(a + q * 0.36f, -dp + 0.1f, zr - 0.04f), V(a + q * 0.42f, -dp + 0.1f, zr - 0.04f), V(a + q * 0.42f, -dp + 0.18f, zr - 0.04f), V(a + q * 0.36f, -dp + 0.18f, zr - 0.04f)); C(post); }
        }
        else if (two) { C(0x9A7C58, Mat.Floor); _m.Box(-0.05f, -dp - 0.05f, zr, W + 0.05f, 0, zr + 0.16f); C(_trim); _m.Box(0, -dp + 0.04f, zr + 1.02f, W, -dp + 0.12f, zr + 1.10f); for (var a = 0.1f; a < W; a += 0.22f) _m.Box(a, -dp + 0.06f, zr + 0.16f, a + 0.05f, -dp + 0.10f, zr + 1.04f); foreach (var a in new[] { 0.04f, W - 0.04f }) { _m.Box(a - 0.04f, -dp + 0.04f, zr + 1.02f, a + 0.04f, 0, zr + 1.10f); for (var v = -dp + 0.2f; v < -0.1f; v += 0.22f) _m.Box(a - 0.02f, v, zr + 0.16f, a + 0.02f, v + 0.05f, zr + 1.04f); } if (_b.Project < 0) foreach (var f in _w.PlanOf(_b).Items) if (f.Level == 1 && f.V < 0) { var q = _m.Break; if (q != null) { q.Force = q.Look(V(f.U, f.V, zr + 0.1f)) switch { 2 => 1, 1 => 2, _ => 3 }; } Furnish(f, zr + 0.16f); if (q != null) q.Force = 0; } }
        else { C(_roofC, _roofM); _m.Hull(V(-0.15f, -dp - 0.25f, zr), V(W + 0.15f, -dp - 0.25f, zr), V(W + 0.15f, 0.05f, zr + 0.48f), V(-0.15f, 0.05f, zr + 0.48f), V(-0.15f, -dp - 0.25f, zr + 0.09f), V(W + 0.15f, -dp - 0.25f, zr + 0.09f), V(W + 0.15f, 0.05f, zr + 0.57f), V(-0.15f, 0.05f, zr + 0.57f)); C(_trim); _m.Box(-0.1f, -dp + 0.02f, zr - 0.12f, W + 0.1f, -dp + 0.2f, zr); }
        if (under && Specs.IsHome(k) && !two && s.Walls == Walls.Wood) { C(_trim); for (var a = 0.2f; a < W - 0.1f; a += 0.26f) if (MathF.Abs(a - _b.DoorU) > 0.85f) _m.Box(a, -dp + 0.11f, 0.18f, a + 0.05f, -dp + 0.16f, 0.95f); _m.Box(0.1f, -dp + 0.09f, 0.93f, _b.DoorU - 0.8f, -dp + 0.18f, 1.01f); _m.Box(_b.DoorU + 0.8f, -dp + 0.09f, 0.93f, W - 0.1f, -dp + 0.18f, 1.01f); }
    }

    /// <summary>The hall of the capital: a drum of white columns, a gilded dome that is seen from every street, a lantern and a flag on each side of the door.</summary>
    void Capitol(float top)
    {
        float c = W / 2, d = D / 2, z = top + 0.5f; C(0xB9AE9A, Mat.Clean); _m.Rod(V(c, d, z), V(c, d, z + 1.0f), 4.2f, 4.05f, 20); C(0xEFE8D6, Mat.Clean); _m.Rod(V(c, d, z + 1.0f), V(c, d, z + 3.9f), 2.85f, 2.85f, 20, false); C(0x4C4A48, Mat.Glass); for (var i = 0; i < 12; i++) { var a = (i + 0.5f) * MathF.Tau / 12; var q = new Vector2(MathF.Cos(a), MathF.Sin(a)); _m.Rod(V(c + q.X * 2.8f, d + q.Y * 2.8f, z + 2.4f), V(c + q.X * 2.92f, d + q.Y * 2.92f, z + 2.4f), 0.42f, 0.42f, 8); }
        C(0xF6F0DE, Mat.Clean); for (var i = 0; i < 12; i++) { var a = i * MathF.Tau / 12; float x = c + MathF.Cos(a) * 3.5f, y = d + MathF.Sin(a) * 3.5f; _m.Rod(V(x, y, z + 1.0f), V(x, y, z + 3.7f), 0.22f, 0.18f, 7, false); _m.Cube(x, y, z + 1.08f, 0.52f, 0.52f, 0.16f); _m.Cube(x, y, z + 3.68f, 0.5f, 0.5f, 0.14f); }
        _m.Rod(V(c, d, z + 3.75f), V(c, d, z + 4.05f), 3.95f, 4.05f, 24); _m.Rod(V(c, d, z + 4.05f), V(c, d, z + 4.7f), 3.35f, 3.25f, 24); C(0xE2B23E, Mat.Metal); _m.Ball(V(c, d, z + 4.7f), V(3.2f, 3.2f, 3.5f), 7, 24, 0, 0, 0, 1); C(0xB98A2A, Mat.Metal); for (var i = 0; i < 12; i++) { var a = i * MathF.Tau / 12; for (var k = 0; k < 5; k++) { float e0 = k * MathF.PI / 11, e1 = (k + 1) * MathF.PI / 11; Vector3 P(float e) => V(c + MathF.Cos(a) * MathF.Cos(e) * 3.23f, d + MathF.Sin(a) * MathF.Cos(e) * 3.23f, z + 4.7f + MathF.Sin(e) * 3.53f); _m.Rod(P(e0), P(e1), 0.07f, 0.07f, 4, false); } }
        C(0xF6F0DE, Mat.Clean); _m.Rod(V(c, d, z + 8.0f), V(c, d, z + 8.3f), 1.0f, 1.0f, 12); for (var i = 0; i < 6; i++) { var a = i * MathF.Tau / 6; _m.Rod(V(c + MathF.Cos(a) * 0.72f, d + MathF.Sin(a) * 0.72f, z + 8.3f), V(c + MathF.Cos(a) * 0.72f, d + MathF.Sin(a) * 0.72f, z + 9.5f), 0.09f, 0.09f, 5, false); } _m.Rod(V(c, d, z + 9.5f), V(c, d, z + 9.65f), 1.0f, 1.0f, 12); C(0xE2B23E, Mat.Metal); _m.Ball(V(c, d, z + 9.65f), V(0.85f, 0.85f, 0.9f), 4, 12, 0, 0, 0, 1);
        Flag(c, d, z + 13.6f, z + 10.4f); foreach (var u in new[] { 1.1f, W - 1.1f }) Flag(u, -2.1f, 7.4f);
    }

    void Fittings(float top)
    {
        var k = _b.Kind; var r = _rng;
        switch (k)
        {
            case BKind.Church: { var c = W / 2; C(_wall, _wallM); _m.Box(c - 1.3f, -0.6f, 0.25f, c + 1.3f, 1.9f, top + 3.2f); C(_trim); _m.Box(c - 1.42f, -0.72f, top + 3.1f, c + 1.42f, 2.02f, top + 3.3f); foreach (var (x, y) in new[] { (-1.15f, -0.45f), (1.15f, -0.45f), (-1.15f, 1.75f), (1.15f, 1.75f) }) _m.Box(c + x - 0.12f, y - 0.12f, top + 3.3f, c + x + 0.12f, y + 0.12f, top + 4.9f); C(0xC89A3C, Mat.Metal); _m.Rod(V(c, 0.65f, top + 4.4f), V(c, 0.65f, top + 3.75f), 0.18f, 0.42f, 9); C(_trim); _m.Box(c - 1.42f, -0.72f, top + 4.9f, c + 1.42f, 2.02f, top + 5.1f); C(_roofC, Mat.Shingle); _m.Taper(c, 0.65f, top + 5.1f, top + 8.8f, 2.9f, 2.8f, 0.06f, 0.06f); C(0xD8B050, Mat.Metal); _m.Cube(c, 0.65f, top + 9.3f, 0.07f, 0.07f, 1.1f); _m.Cube(c, 0.65f, top + 9.45f, 0.55f, 0.07f, 0.07f); C(0x1A1512); Slab(0, c - 0.85f, c + 0.85f, 0.6f, 0.62f, 0.3f, 2.7f); C(_door, Mat.Boards); Slab(0, c - 0.8f, c - 0.02f, 0.6f, 0.68f, 0.3f, 2.6f); Slab(0, c + 0.02f, c + 0.8f, 0.6f, 0.68f, 0.3f, 2.6f); C(0x8A4A6A, Mat.Glass); _m.Rod(V(c, -0.6f, 4.0f), V(c, -0.68f, 4.0f), 0.55f, 0.55f, 12); break; }
            case BKind.School: C(_trim); foreach (var (x, y) in new[] { (-0.5f, 0.6f), (0.5f, 0.6f), (-0.5f, 1.6f), (0.5f, 1.6f) }) _m.Box(W / 2 + x - 0.07f, y - 0.07f, top + 1.6f, W / 2 + x + 0.07f, y + 0.07f, top + 3.9f); C(0xC89A3C, Mat.Metal); _m.Rod(V(W / 2, 1.1f, top + 3.7f), V(W / 2, 1.1f, top + 3.2f), 0.10f, 0.28f, 8); C(_roofC, Mat.Shingle); _m.Taper(W / 2, 1.1f, top + 3.9f, top + 4.8f, 1.5f, 1.5f, 0.05f, 0.05f); Flag(1.0f, -1.2f, 6.5f); break;
            case BKind.TownHall when _w.IsCapitol(_b): Capitol(top); break;
            case BKind.TownHall: { float c = W / 2, d = D / 2; C(_trim); _m.Box(c - 1.2f, d - 1.2f, top + 1.2f, c + 1.2f, d + 1.2f, top + 3.8f); C(0xF6F0DC, Mat.Clean); foreach (var q in new[] { -1, 1 }) { _m.Rod(V(c, d + q * 1.2f, top + 2.9f), V(c, d + q * 1.25f, top + 2.9f), 0.62f, 0.62f, 14); _m.Rod(V(c + q * 1.2f, d, top + 2.9f), V(c + q * 1.25f, d, top + 2.9f), 0.62f, 0.62f, 14); } C(0x1E1A16, Mat.Clean); foreach (var q in new[] { -1, 1 }) { _m.Cube(c, d + q * 1.27f, top + 3.1f, 0.05f, 0.02f, 0.45f); _m.Cube(c + 0.14f, d + q * 1.27f, top + 2.9f, 0.32f, 0.02f, 0.05f); } C(0x6E8A78, Mat.Metal); _m.Ball(V(c, d, top + 3.8f), V(1.3f, 1.3f, 1.3f), 4, 10, 0, 0, 0, 1); Flag(c, d, top + 8.2f, top + 5.0f); break; }
            case BKind.Station: C(0x8A7050, Mat.Boards); { float x = W + 3.4f, y = D - 2.6f; foreach (var (a, b) in new[] { (-1f, -1f), (1f, -1f), (-1f, 1f), (1f, 1f) }) _m.Rod(V(x + a * 1.2f, y + b * 1.2f, -0.4f), V(x + a * 0.95f, y + b * 0.95f, 4.2f), 0.13f, 0.11f, 5); C(0x9A6A44, Mat.Boards); _m.Rod(V(x, y, 4.2f), V(x, y, 6.6f), 1.65f, 1.55f, 14); C(0x3A3632, Mat.Metal); foreach (var z in new[] { 4.5f, 5.3f, 6.2f }) _m.Rod(V(x, y, z), V(x, y, z + 0.08f), 1.67f, 1.66f, 14, false); C(_roofC, Mat.Shingle); _m.Rod(V(x, y, 6.6f), V(x, y, 7.7f), 1.85f, 0.05f, 12); C(0x3A3632, Mat.Metal); _m.Rod(V(x, y - 1.5f, 4.6f), V(x, y - 3.0f, 3.9f), 0.11f, 0.11f, 6); } break;
            case BKind.Mill: { C(0x7E6A54, Mat.Boards); float c = W / 2; _m.Box(c - 1.6f, D * 0.5f - 1.6f, top + Shell.Rise(_b) - 0.8f, c + 1.6f, D * 0.5f + 1.6f, top + Shell.Rise(_b) + 1.9f); _m.Gable(c - 1.6f, D * 0.5f - 1.6f, c + 1.6f, D * 0.5f + 1.6f, top + Shell.Rise(_b) + 1.9f, 1.0f, true, 0.25f, 0.08f, (_roofC, _roofM), (0x7E6A54, Mat.Boards), _trim); C(0x9A8466, Mat.Boards); for (var i = 0; i < 12; i++) { float a = i * MathF.Tau / 12, b = a + MathF.Tau / 12; Vector3 P(float t, float q, float o) => V(W + o, D / 2 + MathF.Cos(t) * q, 2.4f + MathF.Sin(t) * q); _m.Hull(P(a, 2.35f, 0.25f), P(a, 2.6f, 0.25f), P(b, 2.6f, 0.25f), P(b, 2.35f, 0.25f), P(a, 2.35f, 1.15f), P(a, 2.6f, 1.15f), P(b, 2.6f, 1.15f), P(b, 2.35f, 1.15f)); _m.Rod(V(W + 0.7f, D / 2, 2.4f), P(a, 2.4f, 0.7f), 0.07f, 0.07f, 4, false); _m.Hull(P(a, 2.5f, 0.2f), P(a, 2.95f, 0.2f), P(a + 0.06f, 2.95f, 0.2f), P(a + 0.06f, 2.5f, 0.2f), P(a, 2.5f, 1.2f), P(a, 2.95f, 1.2f), P(a + 0.06f, 2.95f, 1.2f), P(a + 0.06f, 2.5f, 1.2f)); } C(0x4A3A2C); _m.Rod(V(W, D / 2, 2.4f), V(W + 1.4f, D / 2, 2.4f), 0.16f, 0.16f, 7); break; }
            case BKind.Farm: { float x = W + 3.2f, y = 3.0f; C(0x8A8680, Mat.Metal); foreach (var (a, b) in new[] { (-1f, -1f), (1f, -1f), (-1f, 1f), (1f, 1f) }) _m.Rod(V(x + a * 0.9f, y + b * 0.9f, -0.3f), V(x + a * 0.12f, y + b * 0.12f, 7.2f), 0.05f, 0.04f, 4); for (var i = 1; i < 5; i++) { var w = 0.9f - i * 0.155f; var z = i * 1.45f; foreach (var q in new[] { -1, 1 }) { _m.Cube(x, y + q * w, z, w * 2, 0.04f, 0.04f); _m.Cube(x + q * w, y, z, 0.04f, w * 2, 0.04f); } } C(0x6A8A90, Mat.Glass); _m.Rod(V(x, y, 0.0f), V(x, y, 0.5f), 1.15f, 1.15f, 12); C(0x8A6A48, Mat.Boards); _m.Rod(V(x, y, -0.1f), V(x, y, 0.56f), 1.22f, 1.22f, 12, false); break; }
            case BKind.Foundry: C(0x5A5650, Mat.Metal); _m.Rod(V(2.6f, D - 1.8f, 0), V(2.6f, D - 1.8f, top + 2.6f), 0.95f, 0.95f, 12); _m.Rod(V(2.6f, D - 1.8f, top + 2.6f), V(2.6f, D - 1.8f, top + 3.5f), 0.95f, 0.3f, 12); _m.Rod(V(2.6f, D - 1.8f, top + 3.2f), V(W - 2.2f, D - 2.0f, top + 4.4f), 0.2f, 0.2f, 7); break;
            case BKind.Kiln: C(0xA8624A, Mat.Brick); foreach (var q in new[] { 0f, 1f }) { var x = W + 2.8f; var y = 2.4f + q * 5.2f; _m.Rod(V(x, y, -0.4f), V(x, y, 1.5f), 2.1f, 2.0f, 12, false); _m.Ball(V(x, y, 1.5f), V(2.0f, 2.0f, 1.7f), 4, 12, 0, 0, 0, 1); C(0x1C1512, Mat.Clean); _m.Box(x - 2.15f, y - 0.45f, 0, x - 1.9f, y + 0.45f, 1.3f); C(0xA8624A, Mat.Brick); _m.Post(x, y, 3.0f, 3.8f, 0.3f, 8); } break;
            case BKind.Power: C(0x8A8A86, Mat.Metal); foreach (var q in new[] { 1.5f, 3.4f }) { _m.Post(q, D + 1.6f, 0, 5.8f, 0.10f, 6); C(0xA8C4BC, Mat.Glass); foreach (var z in new[] { 5.2f, 5.6f }) _m.Post(q, D + 1.6f, z, z + 0.16f, 0.17f, 7); C(0x8A8A86, Mat.Metal); } break;
            case BKind.Distillery: C(0x9A6A40, Mat.Boards); _m.Rod(V(W + 1.6f, D - 2.2f, 0), V(W + 1.6f, D - 2.2f, 3.4f), 1.2f, 1.1f, 12); C(0x3A3632, Mat.Metal); foreach (var z in new[] { 0.4f, 1.6f, 2.8f }) _m.Rod(V(W + 1.6f, D - 2.2f, z), V(W + 1.6f, D - 2.2f, z + 0.08f), 1.22f, 1.20f, 12, false); break;
            case BKind.Sheriff: C(0xE2C25A, Mat.Metal); { var z = top + 1.62f; for (var i = 0; i < 5; i++) { float a = i * MathF.Tau / 5 + 0.31f; _m.Hull(V(W / 2 - 0.02f, -0.16f, z), V(W / 2 + MathF.Cos(a - 0.6f) * 0.17f, -0.16f, z + MathF.Sin(a - 0.6f) * 0.17f), V(W / 2 + MathF.Cos(a - 0.6f) * 0.17f, -0.22f, z + MathF.Sin(a - 0.6f) * 0.17f), V(W / 2 - 0.02f, -0.22f, z), V(W / 2 + MathF.Cos(a) * 0.42f, -0.16f, z + MathF.Sin(a) * 0.42f), V(W / 2 + MathF.Cos(a + 0.6f) * 0.17f, -0.16f, z + MathF.Sin(a + 0.6f) * 0.17f), V(W / 2 + MathF.Cos(a + 0.6f) * 0.17f, -0.22f, z + MathF.Sin(a + 0.6f) * 0.17f), V(W / 2 + MathF.Cos(a) * 0.42f, -0.22f, z + MathF.Sin(a) * 0.42f)); } } break;
            case BKind.Saloon: C(0x2E2A26, Mat.Metal); _m.Box(W - 0.6f, -2.5f, 2.35f, W - 0.54f, -1.4f, 2.41f); C(0xD8A048, Mat.Glass); _m.Post(W - 0.57f, -2.1f, 1.85f, 2.3f, 0.12f, 7); break;
            case BKind.Undertaker: case BKind.Doctor: case BKind.Gunsmith: case BKind.Bakery: case BKind.Tailor: Shingle(k); break;
            case BKind.Barber: /* the striped pole */ foreach (var px in new[] { 0.55f, W - 0.55f }) { C(0xE8E2D4, Mat.Clean); _m.Post(px, -0.30f, 0.55f, 2.15f, 0.085f, 10); C(0xC9A24A, Mat.Metal); _m.Ball(V(px, -0.30f, 2.25f), V(0.11f, 0.11f, 0.11f), 4, 9); _m.Post(px, -0.30f, 0.45f, 0.57f, 0.11f, 10); _m.Post(px, -0.30f, 2.11f, 2.19f, 0.11f, 10); for (var i = 0; i < 9; i++) for (var j = 0; j < 8; j++) { float a0 = j * MathF.Tau / 8, a1 = (j + 1) * MathF.Tau / 8, z0 = 0.58f + i * 0.17f + j * 0.0213f; if (z0 > 2.02f) continue; C(i % 2 == 0 ? 0xB03A34 : 0x34507A, Mat.Clean); Vector3 Q(float a, float r, float z) => V(px + MathF.Cos(a) * r, -0.30f + MathF.Sin(a) * r, z); _m.Hull(Q(a0, 0.080f, z0), Q(a0, 0.0885f, z0), Q(a1, 0.0885f, z0 + 0.0213f), Q(a1, 0.080f, z0 + 0.0213f), Q(a0, 0.080f, z0 + 0.075f), Q(a0, 0.0885f, z0 + 0.075f), Q(a1, 0.0885f, z0 + 0.0963f), Q(a1, 0.080f, z0 + 0.0963f)); } } break;
            case BKind.Junk: C(0x8A6A48, Mat.Boards); foreach (var y in new[] { 0f, 3.2f, 6.4f, 9.6f }) _m.Post(W + 4.6f, y, -0.3f, 1.7f, 0.07f, 5); foreach (var x in new[] { 1.2f, 2.9f }) _m.Post(W + x + 0.4f, 9.9f, -0.3f, 1.7f, 0.07f, 5); C(0x7A6048, Mat.Boards); foreach (var z in new[] { 0.5f, 1.05f, 1.5f }) { _m.Box(W + 4.56f, 0, z, W + 4.64f, 9.7f, z + 0.16f); _m.Box(W + 0.1f, 9.86f, z, W + 4.6f, 9.94f, z + 0.16f); } C(0x6A4030, Mat.Metal); _m.Rod(V(W + 1.2f, 4.4f, 0.2f), V(W + 3.4f, 7.2f, 0.9f), 0.10f, 0.10f, 7); _m.Rod(V(W + 3.4f, 4.0f, 0.1f), V(W + 1.6f, 6.6f, 0.7f), 0.05f, 0.05f, 5); break;
        }
    }
    /// <summary>The little pictures that hung over doors for people who could not read.</summary>
    void Shingle(BKind k)
    {
        C(0x2E2A26, Mat.Metal); var u = 0.9f; _m.Box(u - 0.03f, -2.3f, 2.60f, u + 0.03f, -0.0f, 2.66f); float y = -1.5f, z = 2.2f;
        switch (k)
        {
            case BKind.Doctor: C(0x6A4A2E); _m.Post(u, y, z - 0.2f, z + 0.1f, 0.04f, 6); _m.Ball(V(u, y, z - 0.22f), V(0.16f, 0.12f, 0.10f), 3, 8); break; case BKind.Gunsmith: C(0x4A4E54, Mat.Metal); _m.Cube(u, y, z + 0.05f, 0.07f, 0.9f, 0.09f); C(0x7A4A28); _m.Hull(V(u - 0.03f, y + 0.32f, z - 0.25f), V(u + 0.03f, y + 0.32f, z - 0.25f), V(u + 0.03f, y + 0.5f, z - 0.25f), V(u - 0.03f, y + 0.5f, z - 0.25f), V(u - 0.03f, y + 0.25f, z + 0.08f), V(u + 0.03f, y + 0.25f, z + 0.08f), V(u + 0.03f, y + 0.45f, z + 0.08f), V(u - 0.03f, y + 0.45f, z + 0.08f)); break;
            case BKind.Bakery: C(0xC8904A, Mat.Plaster); _m.Ball(V(u, y, z), V(0.12f, 0.36f, 0.17f), 4, 9); break; case BKind.Tailor: C(0xB8BCC0, Mat.Metal); foreach (var q in new[] { -1, 1 }) { _m.Rod(V(u, y - q * 0.1f, z - 0.3f), V(u, y + q * 0.16f, z + 0.18f), 0.02f, 0.03f, 4); _m.Rod(V(u - 0.02f, y + q * 0.18f, z + 0.25f), V(u + 0.02f, y + q * 0.18f, z + 0.25f), 0.10f, 0.10f, 9); } break;
            default: C(0x2A201A, Mat.Boards); _m.Hull(V(u - 0.04f, y - 0.10f, z - 0.4f), V(u + 0.04f, y - 0.10f, z - 0.4f), V(u + 0.04f, y + 0.10f, z - 0.4f), V(u - 0.04f, y + 0.10f, z - 0.4f), V(u - 0.04f, y - 0.2f, z + 0.1f), V(u + 0.04f, y - 0.2f, z + 0.1f), V(u + 0.04f, y + 0.2f, z + 0.1f), V(u - 0.04f, y + 0.2f, z + 0.1f)); break;
        }
    }
    void Flag(float u, float v, float z, float from = 0)
    {
        C(0xD8D0C0); _m.Post(u, v, from, z, 0.05f, 6); C(0xC89A3C, Mat.Metal); _m.Ball(V(u, v, z + 0.05f), V(0.08f, 0.08f, 0.08f)); _m.Flag(V(u, v, z - 0.05f), 1.1f);
    }

    // ------------------------------------------------------------------ going up, and falling down

    void Frame(List<int> marks, Project p)
    {
        var s = _b.Spec; var g = p.Stand; float h0 = 0.25f, top = h0 + s.Levels * World.LevelH; var wood = 0xC8A472; marks.Add(0);
        C(0xC8A472, Mat.Boards); foreach (var (x, y) in new[] { (-0.5f, -0.5f), (W + 0.5f, -0.5f), (-0.5f, D + 0.5f), (W + 0.5f, D + 0.5f) }) _m.Box(x - 0.05f, y - 0.05f, -0.2f, x + 0.05f, y + 0.05f, 0.7f); C(0xE8DCC0); foreach (var y in new[] { -0.5f, D + 0.5f }) _m.Rod(V(-0.5f, y, 0.6f), V(W + 0.5f, y, 0.6f), 0.012f, 0.012f, 3); foreach (var x in new[] { -0.5f, W + 0.5f }) _m.Rod(V(x, -0.5f, 0.6f), V(x, D + 0.5f, 0.6f), 0.012f, 0.012f, 3);
        if (g > 0.02f) { C(0x8E8474, Mat.Stone); foreach (var side in new[] { 0, 1, 2, 3 }) Slab(side, 0, Len(side), -0.35f, 0.05f, -0.5f, Mx.Lerp(0, h0, Mx.Sat(g / 0.12f))); } if (g > 0.12f) { C(0xB89468, Mat.Floor); _m.Box(0.1f, 0.1f, h0 - 0.08f, W - 0.1f, D - 0.1f, h0); }
        var fr = Mx.Sat((g - 0.15f) / 0.35f); if (fr > 0) { var zt = Mx.Lerp(h0 + 0.8f, top, fr); C(wood, Mat.Boards); foreach (var side in new[] { 0, 1, 2, 3 }) { for (var a = 0.06f; a <= Len(side); a += 0.75f) { if (side == 0 && MathF.Abs(a - _b.DoorU) < 0.6f && fr < 1) continue; Slab(side, a - 0.05f, a + 0.05f, -0.14f, -0.02f, h0, zt); } Slab(side, 0, Len(side), -0.15f, -0.01f, zt - 0.1f, zt); for (var l = 1; l < s.Levels; l++) if (zt > h0 + l * World.LevelH) Slab(side, 0, Len(side), -0.15f, -0.01f, h0 + l * World.LevelH - 0.12f, h0 + l * World.LevelH + 0.04f); } }
        marks.Add(_m.Mark); var wl = Mx.Sat((g - 0.45f) / 0.35f); if (wl > 0) { C(_wall, _wallM); var zt = Mx.Lerp(h0, top, wl); foreach (var side in new[] { 2, 3, 1, 0 }) { var mine = Mx.Sat(wl * 1.6f - (side switch { 2 => 0, 3 => 0.2f, 1 => 0.4f, _ => 0.6f })); if (mine <= 0) continue; var z1 = Mx.Lerp(h0, top, mine); if (side == 0) { Slab(0, 0, _b.DoorU - 0.65f, -0.06f, 0, h0, z1); Slab(0, _b.DoorU + 0.65f, W, -0.06f, 0, h0, z1); if (z1 > 2.5f) Slab(0, _b.DoorU - 0.65f, _b.DoorU + 0.65f, -0.06f, 0, 2.5f, z1); } else Slab(side, 0, Len(side), -0.06f, 0, h0, z1); } }
        marks.Add(_m.Mark); var rf = Mx.Sat((g - 0.72f) / 0.28f); if (rf > 0) { var rise = s.Roof is Roof.Gable or Roof.FalseFront ? 2.0f : 1.4f; C(wood, Mat.Boards); for (var y = 0.1f; y <= D; y += 0.9f) { _m.Hull(V(-0.3f, y - 0.05f, top - 0.2f), V(0, y - 0.05f, top - 0.2f), V(0, y + 0.05f, top - 0.2f), V(-0.3f, y + 0.05f, top - 0.2f), V(W / 2 - 0.15f, y - 0.05f, top + rise), V(W / 2 + 0.02f, y - 0.05f, top + rise), V(W / 2 + 0.02f, y + 0.05f, top + rise), V(W / 2 - 0.15f, y + 0.05f, top + rise)); _m.Hull(V(W, y - 0.05f, top - 0.2f), V(W + 0.3f, y - 0.05f, top - 0.2f), V(W + 0.3f, y + 0.05f, top - 0.2f), V(W, y + 0.05f, top - 0.2f), V(W / 2 - 0.02f, y - 0.05f, top + rise), V(W / 2 + 0.15f, y - 0.05f, top + rise), V(W / 2 + 0.15f, y + 0.05f, top + rise), V(W / 2 - 0.02f, y + 0.05f, top + rise)); } _m.Box(W / 2 - 0.06f, 0, top + rise - 0.1f, W / 2 + 0.06f, D, top + rise + 0.08f); if (rf > 0.4f) { C(_roofC, _roofM); var y1 = D * Mx.Sat((rf - 0.4f) / 0.6f); _m.Hull(V(-0.35f, 0, top - 0.16f), V(W / 2, 0, top + rise + 0.06f), V(W / 2, y1, top + rise + 0.06f), V(-0.35f, y1, top - 0.16f), V(-0.35f, 0, top - 0.08f), V(W / 2, 0, top + rise + 0.14f), V(W / 2, y1, top + rise + 0.14f), V(-0.35f, y1, top - 0.08f)); _m.Hull(V(W + 0.35f, 0, top - 0.16f), V(W / 2, 0, top + rise + 0.06f), V(W / 2, y1 * 0.7f, top + rise + 0.06f), V(W + 0.35f, y1 * 0.7f, top - 0.16f), V(W + 0.35f, 0, top - 0.08f), V(W / 2, 0, top + rise + 0.14f), V(W / 2, y1 * 0.7f, top + rise + 0.14f), V(W + 0.35f, y1 * 0.7f, top - 0.08f)); } }
        marks.Add(_m.Mark); if (g > 0.2f && g < 0.97f) { C(0xA88C62, Mat.Boards); foreach (var a in new[] { 0.3f, W - 0.3f }) { _m.Box(a - 0.05f, D + 0.9f, -0.2f, a + 0.05f, D + 1.0f, top); _m.Box(a - 0.05f, D + 0.1f, 1.7f, a + 0.05f, D + 1.0f, 1.8f); } _m.Box(0.1f, D + 0.15f, 1.8f, W - 0.1f, D + 0.95f, 1.86f); if (s.Levels > 1) _m.Box(0.1f, D + 0.15f, 4.4f, W - 0.1f, D + 0.95f, 4.46f); C(0x9A7C54); _m.Rod(V(W + 0.5f, 1.0f, 0), V(W + 0.08f, 1.0f, top - 0.2f), 0.04f, 0.04f, 4); _m.Rod(V(W + 0.5f, 1.45f, 0), V(W + 0.08f, 1.45f, top - 0.2f), 0.04f, 0.04f, 4); for (var z = 0.4f; z < top - 0.3f; z += 0.4f) { var x = Mx.Lerp(W + 0.5f, W + 0.08f, z / (top - 0.2f)); _m.Rod(V(x, 1.0f, z), V(x, 1.45f, z), 0.025f, 0.025f, 4); } } marks.Add(_m.Mark);
    }
    void Ruin(List<int> marks)
    {
        marks.Add(0); C(0x8E8474, Mat.Stone); _m.Box(-0.05f, -0.05f, -0.5f, W + 0.05f, D + 0.05f, 0.15f); C(0x2E2620, Mat.Boards); foreach (var side in new[] { 0, 1, 2, 3 }) for (var a = 0f; a < Len(side); a += 0.8f) Slab(side, a, a + 0.8f, -0.12f, 0, 0.15f, 0.3f + _rng.F() * _rng.F() * 2.6f); C(0x241E1A, Mat.Boards); for (var i = 0; i < 9; i++) { float x = _rng.F(0.6f, W - 0.6f), y = _rng.F(0.6f, D - 0.6f), a = _rng.F(0, 6.28f); _m.Rod(V(x, y, 0.2f), V(x + MathF.Cos(a) * 2, y + MathF.Sin(a) * 2, 0.2f + _rng.F(0, 1.3f)), 0.09f, 0.08f, 4); } Chimney(W - 1.5f, D * 0.62f, 0, 3.4f); for (var i = 0; i < 4; i++) marks.Add(_m.Mark);
    }

    // ------------------------------------------------------------------ inside

    void Inside(List<int> marks)
    {
        var pl = _w.PlanOf(_b); var k = _b.Kind; var rough = _b.Spec.Walls == Walls.Log || _wallM == Mat.Boards; int[] papers = [0xC8B48C, 0xB8A898, 0xA8B4A0, 0xC89C88, 0xB4A078, 0xA0A8B4]; var paper = papers[_b.Seed % papers.Length & 7 % papers.Length]; var homey = !rough && (Specs.IsHome(k) || k is BKind.Hotel or BKind.Saloon or BKind.Bank or BKind.Doctor or BKind.Tailor or BKind.Barber or BKind.TownHall);
        marks.Add(0); Openings(); _inner = true;
        for (var l = 0; l < pl.Levels; l++)
        {
            _m.Ranks(Behind);             float z = 0.25f + l * World.LevelH, hi = z + 2.75f; C(rough ? 0x9A7C58 : 0xA87C50, Mat.Floor); if (l == 0) _m.Box(In, In, z - 0.15f, W - In, D - In, z); else { _m.Box(1.5f, In, z - 0.15f, W - In, D - In, z); _m.Box(In, In, z - 0.15f, 1.5f, pl.Foot, z); _m.Box(In, pl.Head, z - 0.15f, 1.5f, D - In, z); } if (l == 0) { C(0x7E7264, Mat.Stone); _m.Box(-0.06f, -0.06f, -1, W + 0.06f, D + 0.06f, z - 0.14f); }
            if (_m.Break is { } brk)
            {
                if (l > 0) { brk.Bone = true; C(0xB8946A, Mat.Boards); for (var v = 0.25f; v < D - 0.1f; v += 0.5f) { var x = v > pl.Foot && v < pl.Head ? 1.5f : 0.1f; _m.Box(x, v - 0.03f, z - 0.36f, W - 0.1f, v + 0.03f, z - 0.16f); } brk.Bone = false; }
                for (var i = 0; i < pl.Items.Count; i++) if (pl.Items[i] is var f && f.Level == l && f.V >= 0 && Hung(f) < 0) { brk.Force = _razed && f.Kind != Furn.Safe ? _wasRazed || Bits(_wasFit, i) ? 1 : 2 : Bits(_fit, i) ? Bits(_wasFit, i) ? 1 : 2 : f.Kind is Furn.Stairs or Furn.Safe ? brk.Look(V(f.U, f.V, z - 0.05f)) : 0; brk.Force = brk.Force switch { 2 => 1, 1 => 2, _ => 3 }; Furnish(f, z); brk.Force = 0; }
            }
            else foreach (var f in pl.Items) if (f.Level == l && f.V >= 0 && Hung(f) < 0) Furnish(f, z); marks.Add(_m.Mark);
            _m.Ranks(Behind + 4); for (var pass = 0; pass < 2; pass++) for (var side = 0; side < 4; side++)
            {
                if (_m.Break != null) _m.Break.Quiet = pass == 1; var top = pass == 0 ? hi : z + 0.42f; var len = Len(side); var front = side == 0 && (l == 0 || l == 1 && pl.Balcony); var (dw, dh, _, _) = Shell.DoorOf(_b); float d = _b.DoorU; if (l == 1) (dw, dh, d) = (Shell.BalcW, Shell.BalcH, Shell.BalcU);
                C(rough ? Mb.Dim(_wall, 0.95f) : homey ? paper : 0xCBBFA8, rough ? _wallM : homey ? Mat.Paper : Mat.Plaster); Wall(side, z, top, -0.26f, _m.Break != null && _b.Spec.Walls == Walls.Wood ? -0.235f : -0.145f, 0.15f, len - 0.15f); if (_m.Break != null) _m.Break.Quiet = true;
                if (!Shell.Cave(k)) { C(_wall, _wallM); Wall(side, z - (l > 0 ? World.LevelH - 2.75f : 0.14f), top, -0.146f, Skin, -Skin, len + Skin); // the outer wall at its real thickness, a hair inside the shell: from upstairs one sees the storeys below from without
                    if (pass == 0) { C(_trim); foreach (var q in _wins) if (q.Side == side && q.Level == l) { Rim(side, q.A - q.W / 2, q.A + q.W / 2, q.Z, q.Z + q.H, 0.095f, -0.06f, 0.05f); if (!q.Shop) Slab(side, q.A - q.W / 2 - 0.15f, q.A + q.W / 2 + 0.15f, Skin, 0.125f, q.Z - 0.155f, q.Z - 0.085f); } } }
                C(_trim); var o1 = Shell.Cave(k) ? -0.145f : Skin; var c0 = Shell.Cave(k) ? 0.15f : -Skin; void Cap(float a0, float a1) => Slab(side, a0, a1, -0.29f, o1, top - 0.04f, top + 0.05f); if (front && pass == 1) { Cap(c0, d - dw / 2); Cap(d + dw / 2, len - c0); } else Cap(c0, len - c0);
                if (front && pass == 0) { Slab(0, d - dw / 2 - 0.10f, d - dw / 2, -0.30f, -0.145f, z, z + dh + 0.05f); Slab(0, d + dw / 2, d + dw / 2 + 0.10f, -0.30f, -0.145f, z, z + dh + 0.05f); Slab(0, d - dw / 2 - 0.10f, d + dw / 2 + 0.10f, -0.30f, -0.145f, z + dh, z + dh + 0.12f); }
                if (pass == 0) foreach (var q in _wins) if (q.Side == side && q.Level == l)
                { C(_trim); Rim(side, q.A - q.W / 2 + 0.012f, q.A + q.W / 2 - 0.012f, q.Z + 0.012f, q.Z + q.H - 0.012f, 0.092f, -0.30f, -0.14f); var pane = Broken(q); if (pane is not { NoSash: true }) Bars(q); if (pane is { Out: false }) Cracks(q, pane, -0.084f, -0.078f); else if (pane != null && !Lost(side, q.A, -0.2f, q.Z - 0.05f)) Teeth(q, pane, -0.075f, -0.06f); if (homey && !q.Shop) { C(0xE8DCC8, Mat.Linen); Slab(side, q.A - q.W / 2 - 0.16f, q.A - q.W / 2 + 0.12f, -0.36f, -0.31f, q.Z - 0.15f, q.Z + q.H + 0.1f); Slab(side, q.A + q.W / 2 - 0.12f, q.A + q.W / 2 + 0.16f, -0.36f, -0.31f, q.Z - 0.15f, q.Z + q.H + 0.1f); } }
                if (pass == 0) for (var i = 0; i < pl.Items.Count; i++) if (pl.Items[i] is var h && h.Level == l && Hung(h) == side) { if (_m.Break is { } hb) { hb.Quiet = false; hb.Force = _razed || Bits(_fit, i) ? _wasRazed || Bits(_wasFit, i) ? 2 : 1 : 3; } Furnish(h, z); if (_m.Break != null) _m.Break.Force = 0; _m.Ranks(Behind + 4); }
                marks.Add(_m.Mark); if (_m.Break != null) _m.Break.Quiet = false;
            }
            // from upstairs one does not see the doors below: the wall is closed there
            if (_m.Break != null) _m.Break.Quiet = true; if (!Shell.Cave(k) && (l == 0 && Shell.DoorOf(_b).kind != Way.Barn || l == 1 && pl.Balcony)) { var (w, h, _, _) = Shell.DoorOf(_b); float u = _b.DoorU; if (l == 1) (w, h, u) = (Shell.BalcW, Shell.BalcH, Shell.BalcU); C(_wall, _wallM); Slab(0, u - w / 2, u + w / 2, -0.12f, Skin, z - 0.14f, z + h + 0.01f); }
            marks.Add(_m.Mark); if (_m.Break != null) _m.Break.Quiet = false;
        }
    }

    /// <summary>What hangs on an outer wall comes and goes with that wall when it is cut away for the view. Gives the side, or -1.</summary>
    int Hung(FurnItem f) => f.Kind is not (Furn.Picture or Furn.Antlers or Furn.Coats) ? -1 : f.V < 0.5f && f.W > f.D ? 0 : f.U > W - 0.5f && f.D > f.W ? 1 : f.V > D - 0.5f && f.W > f.D ? 2 : f.U < 0.5f && f.D > f.W ? 3 : -1;
    static bool Bits(float[] fit, int i) => fit != null && i < fit.Length && fit[i] <= 0;
    /// <summary>One piece of furniture, built in place. The layout gives its middle, its footprint and which way it faces.</summary>
    /// <summary>Rooms rank behind the shell, furniture a little before floors and walls.</summary>
    const int Behind = -60; bool _inner;
    /// <summary>How far in from the outer face floors, partitions and rugs end, so that none of them shows on the outside.</summary>
    const float In = 0.16f, Skin = -0.012f;
    FurnItem Within(FurnItem f)
    {
        if (f.Kind is not (Furn.Wall or Furn.Rug) || f.V < 0) return f; float a = MathF.Max(f.U - f.W / 2, In), b = MathF.Min(f.U + f.W / 2, W - In), c = MathF.Max(f.V - f.D / 2, In), d = MathF.Min(f.V + f.D / 2, D - In);
        return b - a < 0.05f || d - c < 0.05f ? f : f with { U = (a + b) / 2, V = (c + d) / 2, W = b - a, D = d - c };
    }
    void Furnish(FurnItem f, float z) { if (_inner) f = Within(f); _m.Ranks(_inner ? Behind + 30 : 28, true); Piece(f, z); _m.Ranks(_inner ? Behind : 0); }
    void Piece(FurnItem f, float z)
    {
        if (Fine(f, z) || Pit(f, z)) return;
        float u = f.U, v = f.V, w = f.W / 2, d = f.D / 2; var wood = 0x8A5E38; var dark = 0x5E3C24; float c = MathF.Cos(f.Rot), s = MathF.Sin(f.Rot); var r = new Rng(_b.Seed ^ (int)(u * 71) ^ (int)(v * 331));
        void Bx(float x0, float y0, float z0, float x1, float y1, float z1) => _m.Box(u + x0, v + y0, z + z0, u + x1, v + y1, z + z1); Vector3 P(float x, float y, float h) => V(u + x, v + y, z + h); Vector3 F(float along, float across, float h) => V(u + c * along - s * across, v + s * along + c * across, z + h); // along the way it faces
        void Fb(float a0, float b0, float z0, float a1, float b1, float z1) => _m.Hull(F(a0, b0, z0), F(a1, b0, z0), F(a1, b1, z0), F(a0, b1, z0), F(a0, b0, z1), F(a1, b0, z1), F(a1, b1, z1), F(a0, b1, z1));
        void Legs(float h, float t = 0.04f) { foreach (var (a, b) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) }) Bx(a * (w - 0.08f) - t, b * (d - 0.08f) - t, 0, a * (w - 0.08f) + t, b * (d - 0.08f) + t, h); } void Goods3(float h, int n) { for (var i = 0; i < n; i++) { var col = new[] { 0xB04A38, 0xD8B060, 0x5E7E6A, 0x8A6A9A, 0xE0D4B8, 0x4E6A8A }[r.I(6)]; float gx = r.F(-w + 0.12f, w - 0.12f), gy = r.F(-d + 0.1f, d - 0.1f), gs = r.F(0.06f, 0.12f); C(col, Mat.Canvas); if (r.Chance(0.5f)) Bx(gx - gs, gy - gs * 0.8f, h, gx + gs, gy + gs * 0.8f, h + r.F(0.12f, 0.28f)); else _m.Post(u + gx, v + gy, z + h, z + h + r.F(0.14f, 0.26f), gs * 0.8f, 7); } }
        switch (f.Kind)
        {
            case Furn.Wall: C(0xC4B89E, Mat.Plaster); Bx(-w, -d, 0, w, d, 1.25f); C(_trim); Bx(-w - 0.02f, -d - 0.02f, 1.22f, w + 0.02f, d + 0.02f, 1.29f); break;
            case Furn.Bed: { var h = MathF.Sign(s) == 0 ? 1 : MathF.Sign(s); C(dark); Bx(-w, -d, 0.2f, w, d, 0.36f); Legs(0.3f, 0.05f); Bx(-w, h > 0 ? -d : d - 0.08f, 0, w, h > 0 ? -d + 0.08f : d, 1.05f); Bx(-w, h > 0 ? d - 0.08f : -d, 0, w, h > 0 ? d : -d + 0.08f, 0.65f); C(0xEFE6D4, Mat.Linen); Bx(-w + 0.04f, -d + 0.08f, 0.36f, w - 0.04f, d - 0.08f, 0.54f); C(new[] { 0x9A4A3C, 0x4E6A7C, 0x7A7A4A, 0xB08A4A }[r.I(4)], Mat.Linen); Bx(-w + 0.01f, h > 0 ? -d + 0.65f : -d + 0.08f, 0.40f, w - 0.01f, h > 0 ? d - 0.08f : d - 0.65f, 0.59f); C(0xF6F0E2, Mat.Linen); Bx(-w + 0.18f, h > 0 ? -d + 0.14f : d - 0.5f, 0.54f, w - 0.18f, h > 0 ? -d + 0.5f : d - 0.14f, 0.66f); break; }
            case Furn.Table: C(dark); Legs(0.7f); C(wood, Mat.Floor); if (_b.Kind == BKind.Saloon) { C(0x4E6A4A, Mat.Linen); _m.Rod(P(0, 0, 0.72f), P(0, 0, 0.78f), w * 1.05f, w * 1.05f, 12); C(0xF0E8D8, Mat.Clean); for (var i = 0; i < 5; i++) { float gx = r.F(-0.3f, 0.3f), gy = r.F(-0.3f, 0.3f); Bx(gx - 0.05f, gy - 0.07f, 0.78f, gx + 0.05f, gy + 0.07f, 0.79f); } C(0x9A5A24, Mat.Glass); _m.Post(u + 0.2f, v + 0.1f, z + 0.78f, z + 0.98f, 0.04f, 6); } else { Bx(-w, -d, 0.70f, w, d, 0.77f); Goods3(0.77f, _b.Kind is BKind.Store or BKind.Leather or BKind.Carpenter ? 8 : 3); } break;
            case Furn.Chair: C(wood); Fb(-0.2f, -0.2f, 0.42f, 0.2f, 0.2f, 0.47f); Fb(-0.22f, -0.2f, 0.42f, -0.17f, 0.2f, 0.95f); C(dark); Legs(0.42f, 0.022f); break;
            case Furn.Stove: C(0x2E2C2A, Mat.Metal); Bx(-w, -d, 0.15f, w, d, 0.85f); Legs(0.2f, 0.04f); _m.Post(u, v, z + 0.85f, z + 2.75f, 0.09f, 7); C(0x120E0C, Mat.Clean); Fb(w, -0.14f, 0.3f, w + 0.02f, 0.14f, 0.5f); C(0x4A4844, Mat.Metal); _m.Post(u + 0.15f, v - 0.1f, z + 0.85f, z + 1.05f, 0.12f, 8); break;
            case Furn.Counter: case Furn.Bar: C(f.Kind == Furn.Bar ? 0x6A3820 : 0x94683E, Mat.Boards); Bx(-w, -d, 0, w, d, 0.98f); C(f.Kind == Furn.Bar ? 0x8E4E2A : 0xB08452, Mat.Floor); Bx(-w - 0.06f, -d - 0.06f, 0.98f, w + 0.06f, d + 0.06f, 1.05f); if (f.Kind == Furn.Bar) { C(0xD0A040, Mat.Metal); _m.Rod(P(-w - 0.14f, -d, 0.2f), P(-w - 0.14f, d, 0.2f), 0.03f, 0.03f, 6); } Goods3(1.05f, f.Kind == Furn.Bar ? 7 : 4); break;
            case Furn.Shelf: case Furn.Cabinet: case Furn.Bottles: case Furn.Dresser: case Furn.GunRack:
            {
                var h = f.Kind == Furn.Dresser ? 1.0f : f.Kind == Furn.GunRack ? 1.9f : 2.1f; C(f.Kind == Furn.Bottles ? 0x5E3420 : wood, Mat.Boards); Bx(-w, -d, 0, w, d, f.Kind == Furn.Dresser ? h : 0.1f); if (f.Kind == Furn.Dresser) { C(0xB8C8CC, Mat.Glass); Fb(-d, -0.28f, 1.05f, -d + 0.04f, 0.28f, 1.75f); C(0xD0A040, Mat.Metal); for (var i = 0; i < 3; i++) Fb(d, -0.05f, 0.22f + i * 0.27f, d + 0.03f, 0.05f, 0.26f + i * 0.27f); break; }
                var alongX = w > d; if (alongX) { Bx(-w, -d, 0, -w + 0.05f, d, h); Bx(w - 0.05f, -d, 0, w, d, h); } else { Bx(-w, -d, 0, w, -d + 0.05f, h); Bx(-w, d - 0.05f, 0, w, d, h); } if (f.Kind == Furn.Cabinet) { Bx(-w, -d, 0, w, d, h); break; }
                for (var i = 1; i <= 4; i++) { var zz = i * h / 4; C(wood, Mat.Boards); Bx(-w, -d, zz - 0.03f, w, d, zz); if (i == 4) break; if (f.Kind == Furn.GunRack) { C(0x4A4E54, Mat.Metal); if (i == 1) for (var a = -0.7f; a < 0.75f; a += 0.2f) { if (alongX && MathF.Abs(a) < w) { _m.Post(u + a, v, z + 0.5f, z + 1.6f, 0.025f, 5); C(0x7A4A28); Bx(a - 0.04f, -0.04f, 0.15f, a + 0.04f, 0.04f, 0.6f); C(0x4A4E54, Mat.Metal); } else if (!alongX && MathF.Abs(a) < d) { _m.Post(u, v + a, z + 0.5f, z + 1.6f, 0.025f, 5); C(0x7A4A28); Bx(-0.04f, a - 0.04f, 0.15f, 0.04f, a + 0.04f, 0.6f); C(0x4A4E54, Mat.Metal); } } } else if (f.Kind == Furn.Bottles) { var len = (alongX ? w : d) - 0.12f; for (var a = -len; a < len; a += 0.15f) { C(new[] { 0x8A4A1E, 0x3E6A44, 0xC89030, 0x6A2E28, 0xB8C0B8 }[r.I(5)], Mat.Glass); _m.Post(u + (alongX ? a : 0), v + (alongX ? 0 : a), z + zz, z + zz + r.F(0.2f, 0.34f), 0.042f, 6); } } else Goods3(zz, (int)((w + d) * 5)); } break;
            }
            case Furn.Barrel: C(0x8A6238, Mat.Boards); _m.Rod(P(0, 0, 0), P(0, 0, 0.42f), 0.25f, 0.30f, 9, false); _m.Rod(P(0, 0, 0.42f), P(0, 0, 0.84f), 0.30f, 0.25f, 9); C(0x3E3A36, Mat.Metal); _m.Rod(P(0, 0, 0.2f), P(0, 0, 0.26f), 0.29f, 0.29f, 9, false); _m.Rod(P(0, 0, 0.6f), P(0, 0, 0.66f), 0.29f, 0.29f, 9, false); break;
            case Furn.Trunk: C(0x5E4028, Mat.Boards); Bx(-w, -d, 0.03f, w, d, 0.33f); C(0x6E4A2E, Mat.Boards); { float e = 0.02f, t = 0.10f; _m.Hull(V(u - w - e, v - d - e, z + 0.33f), V(u + w + e, v - d - e, z + 0.33f), V(u + w + e, v + d + e, z + 0.33f), V(u - w - e, v + d + e, z + 0.33f), V(u - w - e + (w < d ? t : 0), v - d - e + (w < d ? 0 : t), z + 0.50f), V(u + w + e - (w < d ? t : 0), v - d - e + (w < d ? 0 : t), z + 0.50f), V(u + w + e - (w < d ? t : 0), v + d + e - (w < d ? 0 : t), z + 0.50f), V(u - w - e + (w < d ? t : 0), v + d + e - (w < d ? 0 : t), z + 0.50f)); } C(0x8A7A50, Mat.Metal); if (w >= d) { Bx(-w * 0.62f - 0.03f, -d - 0.025f, 0.03f, -w * 0.62f + 0.03f, d + 0.025f, 0.36f); Bx(w * 0.62f - 0.03f, -d - 0.025f, 0.03f, w * 0.62f + 0.03f, d + 0.025f, 0.36f); } else { Bx(-w - 0.025f, -d * 0.62f - 0.03f, 0.03f, w + 0.025f, -d * 0.62f + 0.03f, 0.36f); Bx(-w - 0.025f, d * 0.62f - 0.03f, 0.03f, w + 0.025f, d * 0.62f + 0.03f, 0.36f); } break;
            case Furn.Crate: C(0xA88458, Mat.Boards); Bx(-w, -d, 0, w, d, w * 1.7f); break;
            case Furn.Desk: C(wood, Mat.Boards); Bx(-w, -d, 0, -w + 0.35f, d, 0.72f); Bx(w - 0.35f, -d, 0, w, d, 0.72f); C(0x9E6E42, Mat.Floor); Bx(-w, -d, 0.72f, w, d, 0.78f); C(0xF0E8D6, Mat.Clean); Bx(-0.2f, -0.14f, 0.78f, 0.1f, 0.12f, 0.795f); C(0x1E2A3A); _m.Post(u + 0.28f, v, z + 0.78f, z + 0.85f, 0.035f, 6); break;
            case Furn.Piano: C(0x3A2218, Mat.Boards); Bx(-w, -0.05f, 0, w, d, 1.25f); Bx(-w, -d, 0.55f, w, 0, 0.72f); C(0xF2ECDC, Mat.Clean); Bx(-w + 0.1f, -d + 0.03f, 0.72f, w - 0.1f, -d + 0.2f, 0.74f); C(0x1A1614, Mat.Clean); for (var a = -w + 0.18f; a < w - 0.12f; a += 0.11f) Bx(a, -d + 0.1f, 0.74f, a + 0.05f, -d + 0.2f, 0.755f); C(0x5A3A24); Bx(-0.35f, -d - 0.75f, 0.42f, 0.35f, -d - 0.4f, 0.48f); break;
            case Furn.Stairs:
            {
                const int n = 16; const float up = World.LevelH, h = up / n; var run = 2 * d / n; var rail = w + 0.02f; var last = f.Level == _b.Spec.Levels - 1;
                if (!last)
                {
                    for (var i = 0; i < n; i++) { float y = -d + i * run, t = (i + 1) * h; C(0x7E5A38, Mat.Boards); Bx(-w, y, f.Level == 0 ? 0 : MathF.Max(0, t - 0.34f), w, y + run, t - 0.035f); C(i % 2 == 0 ? 0xA87C50 : 0xA27648, Mat.Plain); Bx(-w, y - 0.03f, t - 0.035f, w + 0.03f, y + run, t); }
                    C(dark); for (var i = 0; i < n; i += 2) Bx(rail - 0.02f, -d + (i + 0.4f) * run, (i + 1) * h, rail + 0.02f, -d + (i + 0.4f) * run + 0.04f, (i + 1) * h + 0.86f); Bx(rail - 0.05f, -d - 0.02f, 0, rail + 0.05f, -d + 0.08f, 1.16f); _m.Rod(P(rail, -d, 1.06f), P(rail, d, up + 0.94f), 0.035f, 0.035f, 6);
                    if (f.Level == 0) { C(0x8A6440, Mat.Boards); Bx(-w, d, 0, w, d + 1.2f, up - 0.16f); C(dark); Bx(w, d + 0.25f, 0.02f, w + 0.03f, d + 0.95f, 2.0f); C(0xD0A848, Mat.Metal); _m.Ball(P(w + 0.06f, d + 0.35f, 1.0f), V(0.035f, 0.035f, 0.035f), 2, 6); }
                }
                if (f.Level > 0) { C(dark); void Rail(float x0, float y0, float x1, float y1) { var l = MathF.Max(x1 - x0, y1 - y0); Bx(x0 - 0.03f, y0 - 0.03f, 0.88f, x1 + 0.03f, y1 + 0.03f, 0.95f); for (var a = 0f; a <= l + 0.01f; a += 0.22f) { var (x, y) = x1 > x0 ? (x0 + a, y0) : (x0, y0 + a); Bx(x - 0.018f, y - 0.018f, 0, x + 0.018f, y + 0.018f, 0.9f); } } Rail(rail, -d, rail, d); if (last) Rail(-w, -d, rail, -d); }
                break;
            }
            case Furn.Pew: case Furn.Bench: C(0x7E5634, Mat.Boards); Bx(-w, -d, 0.38f, w, d, 0.45f); if (w > d) { Bx(-w, s > 0 ? -d - 0.05f : d, 0.0f, w, s > 0 ? -d : d + 0.05f, 0.95f); Bx(-w, -d, 0, -w + 0.06f, d, f.Kind == Furn.Pew ? 0.75f : 0.4f); Bx(w - 0.06f, -d, 0, w, d, f.Kind == Furn.Pew ? 0.75f : 0.4f); } else { Bx(c > 0 ? -w - 0.05f : w, -d, 0, c > 0 ? -w : w + 0.05f, d, 0.95f); Bx(-w, -d, 0, w, -d + 0.06f, 0.4f); Bx(-w, d - 0.06f, 0, w, d, 0.4f); } break;
            case Furn.Altar: C(0xEFE6D2, Mat.Linen); Bx(-w, -d, 0, w, d, 1.0f); C(0xC8A040, Mat.Metal); Bx(-0.04f, -0.04f, 1.0f, 0.04f, 0.04f, 1.75f); Bx(-0.24f, -0.04f, 1.42f, 0.24f, 0.04f, 1.50f); foreach (var a in new[] { -0.6f, 0.6f }) { C(0xF6F0E0); _m.Post(u + a, v, z + 1.0f, z + 1.3f, 0.035f, 6); C(0xFFC060, Mat.Flame); _m.Ball(P(a, 0, 1.35f), V(0.02f, 0.02f, 0.05f), 2, 5); } break;
            case Furn.Anvil: C(0x6A5038, Mat.Log); _m.Post(u, v, z, z + 0.5f, 0.24f, 9); C(0x44484C, Mat.Metal); _m.Taper(u, v, z + 0.5f, z + 0.64f, 0.3f, 0.2f, 0.18f, 0.14f); Bx(-0.28f, -0.09f, 0.64f, 0.2f, 0.09f, 0.8f); _m.Rod(P(0.2f, 0, 0.74f), P(0.48f, 0, 0.76f), 0.08f, 0.01f, 6); break;
            case Furn.Forge: case Furn.Furnace: case Furn.Oven: { var h = f.Kind == Furn.Forge ? 0.9f : f.Kind == Furn.Oven ? 1.7f : 2.2f; C(0x94503C, Mat.Brick); Bx(-w, -d, 0, w, d, h); if (f.Kind == Furn.Forge) { C(0x2C2622, Mat.Stone); _m.Ball(P(0, 0, h), V(w * 0.6f, d * 0.55f, 0.12f), 3, 8, 0.2f, 1, 0, 1); C(0x5A524A, Mat.Metal); _m.Taper(u, v, z + 1.7f, z + 2.75f, w * 2, d * 2, 0.5f, 0.5f); } else { C(0x141010, Mat.Clean); Bx(-0.45f, -d - 0.01f, 0.5f, 0.45f, -d + 0.1f, 1.2f); C(0x3A332E, Mat.Stone); Bx(-0.38f, -d - 0.02f, 0.52f, 0.38f, -d + 0.08f, 0.60f); } break; }
            case Furn.Safe: C(0x3A4248, Mat.Metal); Bx(-w, -d, 0, w, d, 1.7f); C(0xC8A040, Mat.Metal); _m.Rod(P(0, -d, 0.9f), P(0, -d - 0.08f, 0.9f), 0.16f, 0.16f, 10); Bx(-w + 0.1f, -d - 0.02f, 0.15f, w - 0.1f, -d, 0.19f); Bx(-w + 0.1f, -d - 0.02f, 1.5f, w - 0.1f, -d, 1.54f); break;
            case Furn.Cell: C(0x44484C, Mat.Metal); { var len = Math.Max(w, d); var ax = w > d; for (var a = -len + 0.05f; a < len; a += 0.17f) _m.Post(u + (ax ? a : 0), v + (ax ? 0 : a), z, z + 2.3f, 0.018f, 4); if (ax) { Bx(-w, -0.03f, 1.1f, w, 0.03f, 1.16f); Bx(-w, -0.03f, 2.28f, w, 0.03f, 2.34f); } else { Bx(-0.03f, -d, 1.1f, 0.03f, d, 1.16f); Bx(-0.03f, -d, 2.28f, 0.03f, d, 2.34f); } } break;
            case Furn.Press: C(0x2E3032, Mat.Metal); Bx(-w, -d, 0, w, d, 0.6f); Bx(-w, -0.1f, 0.6f, -w + 0.2f, 0.1f, 1.7f); Bx(w - 0.2f, -0.1f, 0.6f, w, 0.1f, 1.7f); Bx(-w, -0.12f, 1.6f, w, 0.12f, 1.85f); C(0xC8A040, Mat.Metal); _m.Rod(P(0, -0.14f, 1.72f), P(0, -0.2f, 1.72f), 0.2f, 0.2f, 9); C(0xEEE6D4, Mat.Clean); Bx(-0.5f, -d + 0.1f, 0.6f, 0.5f, d - 0.1f, 0.63f); break;
            case Furn.Dynamo:
            {
                // an engine on a cast bed; the flywheel is drawn by itself, because it turns. Then the belt, and a tall two-legged dynamo wound with copper.
                C(0x2E4A40, Mat.Metal); Bx(-w, -d + 0.2f, 0, w * 0.12f, -d + 0.55f, 0.42f); Bx(-w, 0.25f, 0, w * 0.12f, 0.75f, 0.42f); Bx(w * 0.30f, -d + 0.1f, 0, w, d - 0.1f, 0.30f); _m.Rod(P(-w + 0.1f, 0.5f, 0.80f), P(-w + 1.15f, 0.5f, 0.80f), 0.33f, 0.33f, 12); C(0xB08A3C, Mat.Metal); foreach (var x in new[] { -w + 0.12f, -w + 1.10f }) _m.Rod(P(x - 0.04f, 0.5f, 0.80f), P(x + 0.04f, 0.5f, 0.80f), 0.37f, 0.37f, 12); C(0xA8ACAE, Mat.Metal); _m.Rod(P(-w + 1.15f, 0.5f, 0.80f), P(-0.35f, 0.5f, 0.95f), 0.05f, 0.05f, 6); _m.Rod(P(-0.35f, 0.62f, 1.10f), P(-0.35f, -d + 0.3f, 1.10f), 0.07f, 0.07f, 7);
                C(0x2E4A40, Mat.Metal); Bx(-0.55f, 0.35f, 0.42f, -0.15f, 0.65f, 1.05f); Bx(-0.55f, -d + 0.22f, 0.42f, -0.15f, -d + 0.42f, 1.05f); C(0x3A302A, Mat.Linen); foreach (var y in new[] { -0.62f, -0.55f, -0.48f }) { _m.Rod(P(-0.35f, y, 2.12f), P(1.45f, y, 0.94f), 0.036f, 0.036f, 4); _m.Rod(P(-0.35f, y, 0.10f), P(1.45f, y, 0.46f), 0.036f, 0.036f, 4); }
                C(0x2A2C2E, Mat.Metal); _m.Rod(P(1.45f, -0.72f, 0.70f), P(1.45f, 0.95f, 0.70f), 0.06f, 0.06f, 7); _m.Rod(P(1.45f, -0.64f, 0.70f), P(1.45f, -0.46f, 0.70f), 0.24f, 0.24f, 12); C(0x2E4A40, Mat.Metal); Bx(1.0f, -0.15f, 0.30f, 1.9f, 0.62f, 0.98f); foreach (var x in new[] { 1.18f, 1.72f }) { C(0xB4622E, Mat.Metal); for (var i = 0; i < 6; i++) _m.Rod(P(x, 0.24f, 1.02f + i * 0.17f), P(x, 0.24f, 1.17f + i * 0.17f), 0.25f, 0.25f, 11); C(0x2A2C2E, Mat.Metal); _m.Rod(P(x, 0.24f, 0.96f), P(x, 0.24f, 2.12f), 0.20f, 0.20f, 9); } C(0x2E4A40, Mat.Metal); Bx(0.90f, -0.06f, 2.08f, 2.0f, 0.54f, 2.34f); C(0xD08A44, Mat.Metal); _m.Rod(P(1.45f, 0.66f, 0.70f), P(1.45f, 0.86f, 0.70f), 0.17f, 0.17f, 11); break;
            }
            case Furn.Board:
            {
                C(0x3A3632, Mat.Metal); foreach (var x in new[] { -w + 0.06f, w - 0.06f }) Bx(x - 0.04f, 0.02f, 0, x + 0.04f, d, 2.25f); C(0xD8D4CC, Mat.Stone); Bx(-w, -0.02f, 0.75f, w, 0.05f, 2.2f); for (var i = 0; i < 3; i++) { var x = (i - 1) * w * 0.62f; C(0xB08A3C, Mat.Metal); _m.Rod(P(x, -0.02f, 1.93f), P(x, -0.09f, 1.93f), 0.15f, 0.15f, 14); C(0xF4EEDC, Mat.Clean); _m.Rod(P(x, -0.09f, 1.93f), P(x, -0.095f, 1.93f), 0.125f, 0.125f, 14); C(0x1A1614, Mat.Clean); _m.Rod(P(x, -0.10f, 1.88f), P(x + 0.06f, -0.10f, 2.02f), 0.008f, 0.008f, 3); }
                for (var i = 0; i < 6; i++) { var x = -w + 0.32f + i * (w * 2 - 0.64f) / 5; C(0xC07A3A, Mat.Metal); Bx(x - 0.05f, -0.06f, 1.02f, x + 0.05f, -0.02f, 1.10f); Bx(x - 0.05f, -0.06f, 1.48f, x + 0.05f, -0.02f, 1.56f); _m.Rod(P(x, -0.06f, 1.06f), P(x, i == 2 ? -0.34f : -0.08f, i == 2 ? 1.40f : 1.54f), 0.022f, 0.022f, 4); C(0x1A1614, Mat.Plain); _m.Rod(P(x, i == 2 ? -0.34f : -0.08f, i == 2 ? 1.40f : 1.54f), P(x, i == 2 ? -0.44f : -0.17f, i == 2 ? 1.50f : 1.62f), 0.024f, 0.024f, 5); } break;
            }
            case Furn.Saw: C(0x7E6446, Mat.Boards); Bx(-w, -d, 0.5f, w, d, 0.72f); Legs(0.5f, 0.07f); C(0xB8BCC0, Mat.Metal); _m.Rod(P(0, -0.015f, 0.72f), P(0, 0.015f, 0.72f), 0.46f, 0.46f, 18); C(0x8A6846, Mat.Boards); _m.Rod(P(-w, 0.22f, 0.92f), P(-0.3f, 0.22f, 0.92f), 0.2f, 0.2f, 8); break;
            case Furn.Still: C(0xC07840, Mat.Metal); _m.Rod(P(0, 0, 0.3f), P(0, 0, 1.2f), 0.62f, 0.66f, 12); _m.Ball(P(0, 0, 1.2f), V(0.64f, 0.64f, 0.5f), 3, 12, 0, 0, 0, 1); _m.Rod(P(0, 0, 1.65f), P(0.3f, 0.2f, 2.1f), 0.14f, 0.06f, 7); _m.Rod(P(0.3f, 0.2f, 2.1f), P(0.75f, 0.5f, 1.2f), 0.06f, 0.05f, 6); C(0x6A4034, Mat.Brick); Bx(-0.6f, -0.6f, 0, 0.6f, 0.6f, 0.3f); break;
            case Furn.Millstone: C(0xA8A296, Mat.Plaster); _m.Rod(P(0, 0, 0.5f), P(0, 0, 0.78f), 0.82f, 0.82f, 16); _m.Rod(P(0, 0, 0.8f), P(0, 0, 1.05f), 0.78f, 0.78f, 16); C(0x7E6446, Mat.Boards); _m.Rod(P(0, 0, 0), P(0, 0, 0.5f), 0.9f, 0.9f, 12); _m.Post(u, v, z + 1.05f, z + 2.6f, 0.09f, 6); _m.Taper(u, v, z + 1.4f, z + 1.9f, 0.3f, 0.3f, 0.8f, 0.8f); break;
            case Furn.Coffin: C(0x7A5A38, Mat.Boards); _m.Hull(P(-0.2f, -d, 0.5f), P(0.2f, -d, 0.5f), P(0.36f, 0.35f, 0.5f), P(-0.36f, 0.35f, 0.5f), P(-0.2f, -d, 0.9f), P(0.2f, -d, 0.9f), P(0.36f, 0.35f, 0.9f), P(-0.36f, 0.35f, 0.9f)); _m.Hull(P(-0.36f, 0.35f, 0.5f), P(0.36f, 0.35f, 0.5f), P(0.22f, d, 0.5f), P(-0.22f, d, 0.5f), P(-0.36f, 0.35f, 0.9f), P(0.36f, 0.35f, 0.9f), P(0.22f, d, 0.9f), P(-0.22f, d, 0.9f)); C(dark); Bx(-0.4f, -0.6f, 0, 0.4f, -0.5f, 0.5f); Bx(-0.4f, 0.5f, 0, 0.4f, 0.6f, 0.5f); break;
            case Furn.Hay: C(0xD8B45C, Mat.Earth); _m.Ball(P(0, 0, 0), V(w, d, 0.7f), 3, 9, 0.16f, 3, 0, 1); break; case Furn.Stall: C(0x8A6A48, Mat.Boards); Bx(-w, -d, 0, w, d, 1.35f); C(0x6A4E34); Bx(-w, -d - 0.03f, 1.3f, w, d + 0.03f, 1.4f); break;
            case Furn.Rug: C(new[] { 0x9A3E32, 0x4E5E7A, 0x8A6A3A, 0x5E7058 }[r.I(4)], Mat.Linen); Bx(-w, -d, 0.003f, w, d, 0.018f); C(0xE0C890, Mat.Linen); Bx(-w + 0.14f, -d + 0.14f, 0.018f, w - 0.14f, d - 0.14f, 0.022f); C(new[] { 0x7A2E26, 0x3E4C64, 0x6E522C, 0x4A5A46 }[r.I(4)], Mat.Linen); Bx(-w + 0.22f, -d + 0.22f, 0.022f, w - 0.22f, d - 0.22f, 0.026f); break;
            case Furn.Sacks: C(0xCDB68E, Mat.Linen); for (var i = 0; i < 5; i++) _m.Ball(P((i % 3 - 1) * 0.38f + (i > 2 ? 0.19f : 0), i % 2 * 0.2f - 0.1f, i > 2 ? 0.5f : 0.2f), V(0.24f, 0.3f, 0.2f), 3, 7, 0.1f, i); break;
            case Furn.Shaft: C(0x0E0B0A, Mat.Clean); Bx(-0.8f, -0.8f, 0.004f, 0.8f, 0.8f, 0.02f); C(0x6E5840, Mat.Boards); foreach (var a in new[] { -0.9f, 0.9f }) { Bx(a - 0.1f, -1.0f, 0, a + 0.1f, 1.0f, 0.3f); Bx(-1.0f, a - 0.1f, 0, 1.0f, a + 0.1f, 0.3f); Bx(a - 0.08f, -0.08f, 0, a + 0.08f, 0.08f, 2.7f); } Bx(-1.0f, -0.1f, 2.6f, 1.0f, 0.1f, 2.8f); C(0xB89A68); _m.Post(u, v, z - 0.1f, z + 2.6f, 0.025f, 4); break;
            case Furn.Blackboard: C(0x6A4A2E); Bx(-w - 0.06f, -d, 0.85f, w + 0.06f, d, 2.15f); C(0x26302A, Mat.Clean); Bx(-w, -d - 0.02f, 0.92f, w, -d, 2.08f); Say(F(0.14f, 0, 1.7f), "A B C D E", 0.26f, w * 1.7f, 0xE8E4D8); Say(F(0.14f, 0, 1.25f), $"{Cal.First}", 0.26f, w, 0xE8E4D8); break;
            case Furn.Sewing: C(0x2E2C2A, Mat.Metal); Legs(0.7f, 0.03f); C(wood, Mat.Floor); Bx(-w, -d, 0.7f, w, d, 0.76f); C(0x1E1C1E, Mat.Metal); Bx(-0.3f, -0.07f, 0.76f, 0.3f, 0.07f, 0.82f); Bx(0.16f, -0.06f, 0.82f, 0.28f, 0.06f, 1.1f); Bx(-0.26f, -0.05f, 1.04f, 0.2f, 0.05f, 1.14f); C(0x8A4A6A, Mat.Linen); Bx(-0.7f, -0.3f, 0.76f, -0.2f, 0.25f, 0.8f); break;
            case Furn.Fireplace: C(0x9A8E7E, Mat.Stone); Bx(-w, -d, 0, w, d, 1.25f); Bx(-w * 0.6f, -d, 1.25f, w * 0.6f, d, 2.75f); C(0x120E0C, Mat.Clean); Bx(-0.5f, -d - 0.01f, 0.05f, 0.5f, -d + 0.1f, 0.85f);  C(0x6A4A2E); Bx(-w - 0.1f, -d - 0.12f, 1.22f, w + 0.1f, d, 1.32f); break;
            default: C(wood, Mat.Boards); Bx(-w, -d, 0, w, d, 0.8f); break;
        }
        void Say(Vector3 at, string t, float size, float max, int col) { _t.Lay(_txt, t, size, max, col, (x, y) => _m.Map(at + new Vector3(x, 0, y))); }
    }
}
