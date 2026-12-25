using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using Brutal.VulkanApi;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>The small round map in the corner, what the player knows of people who mean them harm, and the marks both maps share.</summary>
public sealed partial class App
{
    // ------------------------------------------------------------------ who is out there

    /// <summary>Somebody dangerous, where they were last seen or heard, and how long that is still worth remembering.</summary>
    sealed class Foe { public Vector2 At; public float Dir, Left, Ping; public bool Seen; }
    readonly Dictionary<int, Foe> _foes = new(); readonly List<(Vector2 at, float left)> _bangs = new(); float _lookT, _reach = 70;
    const float Linger = 6;

    bool Hostile(Person p)
    {
        return W.MeansHarm(p);
    }

    /// <summary>Ten times a second: whoever is in plain sight is marked where they are; whoever is only heard, roughly where the noise came from.</summary>
    void Watch(Person me)
    {
        if (Speed <= 0) return; foreach (var (kind, at, _, _, id) in Scene.Heard) if (kind == Fxk.Shot && id != W.You) _bangs.Add((new(at.X, at.Y), 0.8f)); for (var i = _bangs.Count - 1; i >= 0; i--) { var (at, left) = _bangs[i]; if (left <= Dt) _bangs.RemoveAt(i); else _bangs[i] = (at, left - Dt); }
        foreach (var (id, f) in _foes) { f.Left -= Dt; f.Ping -= Dt; } if ((_lookT -= Dt) > 0) return; _lookT = 0.1f; foreach (var id in _foes.Where(q => q.Value.Left <= 0 || W.P(q.Key) is not { } p || !Hostile(p)).Select(q => q.Key).ToList()) _foes.Remove(id);
        var v = Scene.View; foreach (var p in W.PeopleNear(me.X, me.Y, 95))
        {
            if (!Hostile(p)) continue; var to = p.Pos - me.Pos; var d = to.Length(); var s = v.Project(new(p.X, p.Y, W.HeightAt(p.X, p.Y) + 1)); var shown = s.X > 0 && s.Y > 0 && s.X < v.W && s.Y < v.H; var ahead = d < 4 || MathF.Abs(Mx.AngleDiff(me.Dir, MathF.Atan2(to.Y, to.X))) < 1.75f; var seen = shown && ahead && d < 75 && W.Sees(me, p);
            var moving = MathF.Abs(p.X - p.LastX) + MathF.Abs(p.Y - p.LastY) > 0.01f; var loud = _bangs.Exists(b => Vector2.DistanceSquared(b.at, p.Pos) < 9) ? 95f : !moving ? 0 : p.Riding >= 0 ? 42 : p.Running ? 27 : 12; if (me.In >= 0 != p.In >= 0) loud *= 0.6f; var heard = d < loud; if (!seen && !heard) continue;
            if (!_foes.TryGetValue(p.Id, out var f)) _foes[p.Id] = f = new(); f.Left = Linger; if (seen) { f.At = p.Pos; f.Dir = p.Dir; f.Seen = true; f.Ping = 0; } else if (f.Ping <= 0) { f.Seen = false; f.Ping = 0.7f; var a = Random.Shared.NextSingle() * MathF.Tau; f.At = p.Pos + new Vector2(MathF.Cos(a), MathF.Sin(a)) * d * 0.09f; }
        }
    }

    // ------------------------------------------------------------------ the marks

    static readonly BKind[] Trades = [BKind.Store, BKind.Gunsmith, BKind.Saloon, BKind.Hotel, BKind.Boarding, BKind.Bank, BKind.Doctor, BKind.Livery, BKind.Station, BKind.Sheriff, BKind.TownHall, BKind.Tailor, BKind.Barber, BKind.Leather, BKind.Bakery, BKind.Blacksmith, BKind.Carpenter, BKind.News, BKind.Church, BKind.School, BKind.Undertaker, BKind.Distillery, BKind.Trapper, BKind.Junk];
    static bool Marked(Building b) => b.Project < 0 && !b.Ruined && Array.IndexOf(Trades, b.Kind) >= 0;
    static uint Ground(BKind k) => k switch { BKind.Doctor => 0x9E2B22, BKind.Sheriff or BKind.TownHall or BKind.Station or BKind.Church or BKind.School => 0x2F4A5C, BKind.Bank => 0x3E5A34, BKind.Junk => 0x1C1614, _ => 0x3A2616 };

    /// <summary>The sign of a trade on a round ground, <paramref name="r"/> across the half.</summary>
    /// <summary>The star that marks the capital on every map, on a dark ground so that it stands out against anything.</summary>
    static void Star(ImDrawListPtr d, float x, float y, float r, float a = 1, bool ring = true)
    {
        void One(float k, uint c) { var q = new float2[10]; for (var i = 0; i < 10; i++) { var an = -MathF.PI / 2 + i * MathF.PI / 5; var l = r * k * (i % 2 == 0 ? 1 : 0.42f); q[i] = Ink.F(x + MathF.Cos(an) * l, y + MathF.Sin(an) * l); } d.AddConcavePolyFilled(q, c); }
        if (ring) { d.AddCircleFilled(Ink.F(x, y), r * 1.28f, Ink.C(0xF6ECD2, 0.95f * a), 30); d.AddCircleFilled(Ink.F(x, y), r * 1.14f, Ink.C(0x1A120C, a), 30); d.AddCircleFilled(Ink.F(x, y), r * 1.02f, Ink.C(0xA83226, a), 30); } else One(1.34f, Ink.C(0x1A120C, a)); One(0.98f, Ink.C(0xF4CE62, a));
    }

    void Mark(ImDrawListPtr d, Building b, float x, float y, float r, float a = 1)
    {
        if (W != null && W.IsCapitol(b)) { Star(d, x, y, r, a); return; }
        if (b.Biz is { Closed: true }) a *= 0.45f; var c = Ink.C(0xF6ECD2, a); var gap = Ink.C(Ground(b.Kind), a); d.AddCircleFilled(Ink.F(x, y), r + MathF.Max(1, r * 0.16f), Ink.C(0xF6ECD2, 0.9f * a), 24); d.AddCircleFilled(Ink.F(x, y), r, gap, 24); if (r < 4.5f) return; var u = r * 0.62f; float2 P(float px, float py) => Ink.F(x + px * u, y + py * u); void L(float x0, float y0, float x1, float y1, float t) => d.AddLine(P(x0, y0), P(x1, y1), c, MathF.Max(1, t * u)); void Box(float x0, float y0, float x1, float y1) => d.AddRectFilled(P(x0, y0), P(x1, y1), c);
        switch (b.Kind)
        {
            case BKind.Gunsmith: Icon(d, G.Revolver, x, y, u * 1.12f, c); break; case BKind.Saloon: Thing(d, Item.Whiskey, x, y, u * 1.05f, c); break; case BKind.Tailor: Thing(d, Item.Clothes, x, y, u, c); break; case BKind.Leather: Holster(d, x, y - 0.1f * u, u, c); break;
            case BKind.Barber: d.PushClipRect(P(-0.42f, -0.72f), P(0.42f, 0.72f), true); d.AddRectFilled(P(-0.42f, -0.72f), P(0.42f, 0.72f), c); for (var i = 0; i < 4; i++) d.AddLine(P(-0.6f, -0.35f + i * 0.5f), P(0.6f, -0.85f + i * 0.5f), Ink.C(0xB03A34, a), MathF.Max(1.2f, 0.26f * u)); d.PopClipRect(); Box(-0.55f, -0.98f, 0.55f, -0.74f); Box(-0.55f, 0.74f, 0.55f, 0.98f); break;
            case BKind.Doctor: Box(-0.26f, -0.9f, 0.26f, 0.9f); Box(-0.9f, -0.26f, 0.9f, 0.26f); break; case BKind.Church: Box(-0.17f, -1, 0.17f, 1); Box(-0.62f, -0.55f, 0.62f, -0.22f); break;
            case BKind.Bank: { var z = Ink.Size(Ink.Bold, r * 1.75f / Ink.S, "$"); d.AddText(Ink.Bold, r * 1.75f, Ink.F(x - z.X / 2, y - z.Y / 2), c, "$"u8); break; }
            case BKind.Hotel: case BKind.Boarding: Box(-0.95f, -0.6f, -0.72f, 0.7f); Box(-0.95f, 0.1f, 0.95f, 0.42f); Box(0.72f, 0.1f, 0.95f, 0.7f); d.AddCircleFilled(P(-0.42f, -0.12f), 0.22f * u, c, 12); Box(-0.12f, -0.22f, 0.95f, 0.1f); break;
            case BKind.Sheriff: { var q = new float2[10]; for (var i = 0; i < 10; i++) { var an = -MathF.PI / 2 + i * MathF.PI / 5; var k = i % 2 == 0 ? 1.12f : 0.46f; q[i] = P(MathF.Cos(an) * k, MathF.Sin(an) * k); } d.AddConcavePolyFilled(q, c); break; }
            case BKind.Livery: d.PathArcTo(P(0, -0.1f), 0.66f * u, MathF.PI * 0.72f, MathF.PI * 2.28f, 18); d.PathStroke(c, default, MathF.Max(1.4f, 0.36f * u)); Box(-0.86f, 0.52f, -0.3f, 0.82f); Box(0.3f, 0.52f, 0.86f, 0.82f); break;
            case BKind.Station: L(-0.4f, 1, -0.2f, -1, 0.2f); L(0.4f, 1, 0.2f, -1, 0.2f); for (var i = 0; i < 4; i++) L(-0.8f + i * 0.1f, 0.8f - i * 0.5f, 0.8f - i * 0.1f, 0.8f - i * 0.5f, 0.2f); break;
            case BKind.TownHall: d.AddTriangleFilled(P(-1, -0.4f), P(1, -0.4f), P(0, -1), c); Box(-0.95f, 0.65f, 0.95f, 0.92f); for (var i = 0; i < 4; i++) Box(-0.82f + i * 0.47f, -0.3f, -0.58f + i * 0.47f, 0.6f); break;
            case BKind.Bakery: d.AddRectFilled(P(-0.95f, -0.42f), P(0.95f, 0.5f), c, 0.45f * u); for (var i = 0; i < 3; i++) d.AddLine(P(-0.5f + i * 0.45f, 0.1f), P(-0.3f + i * 0.45f, -0.3f), gap, MathF.Max(1, 0.14f * u)); break;
            case BKind.Blacksmith: d.AddConcavePolyFilled([P(-1, -0.5f), P(0.95f, -0.5f), P(0.95f, -0.12f), P(0.3f, 0.1f), P(0.3f, 0.45f), P(0.6f, 0.75f), P(-0.6f, 0.75f), P(-0.3f, 0.45f), P(-0.3f, 0.1f), P(-0.6f, -0.1f)], c); break;
            case BKind.Carpenter: L(-0.7f, 0.85f, 0.3f, -0.35f, 0.24f); d.AddQuadFilled(P(-0.15f, -0.6f), P(0.2f, -0.95f), P(0.9f, -0.2f), P(0.6f, 0.1f), c); break; case BKind.News: Box(-0.7f, -0.9f, 0.7f, 0.9f); for (var i = 0; i < 4; i++) d.AddLine(P(-0.45f, -0.5f + i * 0.34f), P(0.45f, -0.5f + i * 0.34f), gap, MathF.Max(1, 0.13f * u)); break;
            case BKind.School: d.AddQuadFilled(P(-1, -0.55f), P(-0.08f, -0.35f), P(-0.08f, 0.7f), P(-1, 0.5f), c); d.AddQuadFilled(P(1, -0.55f), P(0.08f, -0.35f), P(0.08f, 0.7f), P(1, 0.5f), c); break; case BKind.Undertaker: d.AddConcavePolyFilled([P(-0.3f, -1), P(0.3f, -1), P(0.6f, -0.4f), P(0.32f, 1), P(-0.32f, 1), P(-0.6f, -0.4f)], c); break;
            case BKind.Junk: Box(-0.46f, -1.0f, 0.46f, -0.42f); Box(-1.0f, -0.46f, 1.0f, -0.22f); d.AddConcavePolyFilled([P(-0.66f, 0.12f), P(0.66f, 0.12f), P(0.52f, 0.55f), P(0, 1.05f), P(-0.52f, 0.55f)], Ink.C(0xD8483A, a)); Box(-0.42f, -0.12f, -0.12f, 0.03f); Box(0.12f, -0.12f, 0.42f, 0.03f); break; // a hat pulled down and a kerchief pulled up
            case BKind.Distillery: d.AddRectFilled(P(-0.6f, -0.9f), P(0.6f, 0.9f), c, 0.3f * u); foreach (var k in new[] { -0.45f, 0.45f }) d.AddLine(P(-0.62f, k), P(0.62f, k), gap, MathF.Max(1, 0.14f * u)); break; case BKind.Trapper: d.AddConcavePolyFilled([P(-0.9f, -0.8f), P(-0.3f, -0.55f), P(0.3f, -0.55f), P(0.9f, -0.8f), P(0.55f, 0), P(0.8f, 0.75f), P(0, 0.5f), P(-0.8f, 0.75f), P(-0.55f, 0)], c); break;
            default: Box(-0.8f, -0.25f, 0.8f, 0.85f); d.AddConcavePolyFilled([P(-0.95f, -0.32f), P(-0.7f, -0.9f), P(0.7f, -0.9f), P(0.95f, -0.32f)], c); d.AddRectFilled(P(-0.2f, 0.15f), P(0.25f, 0.85f), gap); break;
        }
    }
    static void Pin(ImDrawListPtr d, float x, float y, float r, float a = 1) { Ink.Diamond(d, x, y, r + 2, Ink.C(0xF6ECD2, 0.9f * a)); Ink.Diamond(d, x, y, r, Ink.C(Ink.Red, a)); }
    static string TradeOf(Building b) => b.Spec.Name.ToLowerInvariant();

    // ------------------------------------------------------------------ the map in the corner

    /// <summary>Draws it in the top right corner and says how far down it reaches.</summary>
    float Mini(ImDrawListPtr d, Person me, float right, float top, float s)
    {
        KeepMap(); Watch(me); var v = Scene.View; var rr = 104 * s; var c = new Vector2(right - rr - 9 * s, top + rr + 9 * s); _reach = Mx.Lerp(_reach, me.Driving >= 0 || W.Aboard ? 150 : me.Riding >= 0 ? 110 : me.In >= 0 ? 45 : 72, 1 - MathF.Exp(-Dt * 3)); var k = rr / _reach; var ax = new Vector2(v.Right.X, v.Right.Y); var ay = Vector2.Normalize(new Vector2(v.Up.X, v.Up.Y)); var o = me.Pos;
        Vector2 At(Vector2 q) { q -= o; return c + new Vector2(Vector2.Dot(q, ax), -Vector2.Dot(q, ay)) * k; } Vector2 Back(Vector2 p) { p = (p - c) / k; return o + ax * p.X - ay * p.Y; } float2 F(Vector2 p) => Ink.F(p.X, p.Y); bool In(Vector2 p, float less = 0) => Vector2.Distance(p, c) < rr - less;
        d.AddCircleFilled(Ink.F(c.X + 3 * s, c.Y + 6 * s), rr + 10 * s, Ink.C(0x0A0604, 0.32f), 72); d.AddCircleFilled(F(c), rr + 8 * s, Ink.C(Ink.Sheet), 72); d.AddCircleFilled(F(c), rr, Ink.C(0xD6CC9A), 72);
        // the country, cut round
        if (_hasMap) { const int n = 36; var sh = _close != null && _close.Of.Holds(o.X - _reach, o.Y - _reach, o.X + _reach, o.Y + _reach) || OneSheet ? _close : _wide; var of = sh.Of; float2 Uv(Vector2 p) { var q = (Back(p) - new Vector2(of.X0, of.Y0)) / of.Span; return Ink.F(q.X, q.Y); } Vector2 Rim(float i) { var a = i * MathF.Tau / n; return c + new Vector2(MathF.Cos(a), MathF.Sin(a)) * rr; } for (var i = 0; i < n; i++) { Vector2 p1 = Rim(i), p2 = Rim(i + 0.5f), p3 = Rim(i + 1); d.AddImageQuad(sh.Tex, F(c), F(p1), F(p2), F(p3), Uv(c), Uv(p1), Uv(p2), Uv(p3)); } }
        // roads and streets, drawn sharp over it
        void Way(Vector2 a, Vector2 b, float wide, uint col) { if (Cut(ref a, ref b, c, rr)) d.AddLine(F(a), F(b), col, wide); } var dirt = Ink.C(0x9A6E42, 0.85f); foreach (var r in W.Roads) { W.Bounds(r); var far = _reach + 12; if (r.Lo.X > o.X + far || r.Lo.Y > o.Y + far || r.Hi.X < o.X - far || r.Hi.Y < o.Y - far) continue; var had = false; Vector2 last = default; for (var i = 0; i < r.N; i++) { if (r.N > 200 && (i & 15) == 0 && Vector2.Distance(r.P(i), o) > far + 90) { had = false; i += 15; continue; } var q = r.P(i); if (Vector2.DistanceSquared(q, o) > (_reach + 12) * (_reach + 12)) { had = false; continue; } var p = At(q); if (had) Way(last, p, MathF.Max(1.5f, 3.2f * k), dirt); last = p; had = true; } }
        foreach (var t in W.Towns) if (Vector2.Distance(new(t.CX, t.CY), o) < _reach + 190) foreach (var st in t.Streets) { var a = new Vector2(st.X0, st.Y0); var b = a + (st.AlongX ? new Vector2(st.Len, 0) : new Vector2(0, st.Len)); Way(At(a), At(b), MathF.Max(2, st.Width * k), Ink.C(st.Paved ? 0x9A9082u : 0xAE8052u, 0.85f)); }
        // houses, by their walls
        Span<Vector2> box = stackalloc Vector2[4]; foreach (var b in W.BuildingsNear(o.X, o.Y, _reach + 4))
        {
            box[0] = At(new(b.X0, b.Y0)); box[1] = At(new(b.X0 + b.WX, b.Y0)); box[2] = At(new(b.X0 + b.WX, b.Y0 + b.WY)); box[3] = At(new(b.X0, b.Y0 + b.WY)); var fill = Ink.C(b.Project >= 0 ? 0xC09A6Au : b.Ruined ? 0x7A6A5Au : b.Id == me.In ? 0xB4583Au : W.MyPlace(b) ? 0x4E6E44u : 0x7A3A2Au, 0.95f); var edge = Ink.C(Ink.Black, 0.8f);
            if (In(box[0]) && In(box[1]) && In(box[2]) && In(box[3])) { d.AddQuadFilled(F(box[0]), F(box[1]), F(box[2]), F(box[3]), fill); d.AddQuad(F(box[0]), F(box[1]), F(box[2]), F(box[3]), edge, MathF.Max(1, 1.1f * s)); } else { var cut = Disc(box, c, rr); if (cut.Count > 2) d.AddConvexPolyFilled(cut.Select(F).ToArray(), fill); for (var i = 0; i < 4; i++) Way(box[i], box[(i + 1) % 4], MathF.Max(1, 1.1f * s), edge); }
        }
        if (Set.MapShops) foreach (var b in W.BuildingsNear(o.X, o.Y, _reach)) if (Marked(b) && b.Id != me.In) { var p = At(b.Center); if (In(p, 8 * s)) Mark(d, b, p.X, p.Y, 7.6f * s); }
        if (Set.MapMarks) { foreach (var l in W.Landmarks) { var p = At(new(l.X, l.Y)); if (In(p, 6 * s)) Pin(d, p.X, p.Y, 5.5f * s); } }
        // your horse, whoever is with you, and where you are bound
        foreach (var co in W.Company()) { var p = At(co.Pos); if (In(p, 5 * s)) { d.AddCircleFilled(F(p), 5 * s, Ink.C(0xF6ECD2), 16); d.AddCircleFilled(F(p), 3.6f * s, Ink.C(Ink.Green), 16); } }
        foreach (var x in W.Barricades) if (x.Up) { var p = At(new(x.X, x.Y)); if (!In(p, 5 * s)) continue; var a = At(new Vector2(x.X, x.Y) + new Vector2(-MathF.Sin(x.Dir), MathF.Cos(x.Dir))) - p; a = a.LengthSquared() > 1e-4f ? Vector2.Normalize(a) * 6.5f * s : new(6 * s, 0); d.AddLine(F(p - a), F(p + a), Ink.C(0xF6ECD2), 6 * s); d.AddLine(F(p - a), F(p + a), Ink.C(Ink.Red), 3.4f * s); }
        if (W.Me.Raid is { } rd) foreach (var h in rd.Folk) if (W.P(h.Id) is { Alive: true } hp) { var p = At(hp.Pos); if (!In(p, 5 * s)) continue; var pulse = h.T >= World.Restless ? 1.2f + 0.4f * MathF.Sin(Ink.T * 9) : 1; d.AddCircleFilled(F(p), 5.8f * s * pulse, Ink.C(0xF6ECD2), 18); d.AddCircleFilled(F(p), 4.3f * s * pulse, Ink.C(MoodOf(h)), 18); }
        if (W.Meetings.Count > 0) foreach (var x in W.MyMeetings()) if (x.At - W.Time < 240) { var p = At(new(x.X, x.Y)); var off = p - c; if (off.Length() > rr - 9 * s) p = c + Vector2.Normalize(off) * (rr - 9 * s); d.AddCircleFilled(F(p), 6 * s, Ink.C(0xF6ECD2), 20); d.AddCircleFilled(F(p), 4.3f * s, Ink.C(Ink.Blue), 20); }
        if (_goal is { } g) { var p = At(g); var off = p - c; var far = off.Length() > rr - 9 * s; if (far) p = c + Vector2.Normalize(off) * (rr - 9 * s); d.AddCircleFilled(F(p), 6.4f * s, Ink.C(0xF6ECD2), 20); d.AddCircleFilled(F(p), 4.6f * s, Ink.C(Ink.Red), 20); if (!far) d.AddCircle(F(p), (9 + 2.5f * MathF.Sin(Ink.T * 4)) * s, Ink.C(Ink.Red), 24, 1.8f * s); }
        // those who mean harm: sharp where they are seen, a ring where they are only heard, fading when neither
        foreach (var (id, f) in _foes)
        {
            var a = Mx.Sat(f.Left / 3.2f); var p = At(f.At); var off = p - c; var far = off.Length() > rr - 8 * s; if (far) p = c + Vector2.Normalize(off) * (rr - 8 * s); if (!f.Seen) { var w = 1 - Mx.Sat(f.Ping / 0.7f); d.AddCircle(F(p), (4 + 7 * w) * s, Ink.C(0xC8281C, a * (1 - 0.7f * w)), 24, 2 * s); d.AddCircleFilled(F(p), 3 * s, Ink.C(0xC8281C, 0.75f * a), 14); continue; }
            var dir = new Vector2(MathF.Cos(f.Dir), MathF.Sin(f.Dir)); var n = new Vector2(Vector2.Dot(dir, ax), -Vector2.Dot(dir, ay)); var t = new Vector2(-n.Y, n.X); void Head(float by, uint col, float al) => d.AddTriangleFilled(F(p + n * (8.5f + by) * s), F(p - n * (5 + by * 0.6f) * s + t * (5.4f + by) * s), F(p - n * (5 + by * 0.6f) * s - t * (5.4f + by) * s), Ink.C(col, al)); if (far) { d.AddCircleFilled(F(p), 5.6f * s, Ink.C(0xF6ECD2, a), 16); d.AddCircleFilled(F(p), 4 * s, Ink.C(0xC8281C, a), 16); } else { Head(2, 0xF6ECD2, a); Head(0, 0xC8281C, a); }
        }
        { var dir = new Vector2(MathF.Cos(me.Dir), MathF.Sin(me.Dir)); var n = new Vector2(Vector2.Dot(dir, ax), -Vector2.Dot(dir, ay)); var t = new Vector2(-n.Y, n.X); void Tip(float by, uint col) => d.AddConcavePolyFilled([F(c + n * (11 + by) * s), F(c - n * (7 + by) * s + t * (7 + by) * s), F(c - n * (3 + by * 0.2f) * s), F(c - n * (7 + by) * s - t * (7 + by) * s)], Ink.C(col)); Tip(2.4f, 0xF6ECD2); Tip(0, Ink.Black); }
        // the rim, and which way is north
        d.AddCircle(F(c), rr + 4 * s, Ink.C(Ink.Sheet), 72, 8 * s); d.AddCircle(F(c), rr, Ink.C(Ink.Black, 0.9f), 72, 2 * s); d.AddCircle(F(c), rr + 8 * s, Ink.C(Ink.Black, 0.9f), 72, 2.4f * s); var north = new Vector2(Vector2.Dot(new(0, -1), ax), -Vector2.Dot(new(0, -1), ay)); var np = c + north * (rr + 4 * s); d.AddCircleFilled(F(np), 10.5f * s, Ink.C(Ink.Sheet), 24); d.AddCircle(F(np), 10.5f * s, Ink.C(Ink.Black, 0.9f), 24, 1.6f * s); var nz = Ink.Size(Ink.Bold, 15, "N"); d.AddText(Ink.Bold, 15 * s, Ink.F(np.X - nz.X / 2, np.Y - nz.Y / 2), Ink.C(Ink.Red), "N"u8); return top + 2 * rr + 30 * s;
    }

    /// <summary>Cuts a line to the part of it that lies inside a circle. Says whether any does.</summary>
    static bool Cut(ref Vector2 a, ref Vector2 b, Vector2 c, float r) { var d = b - a; var f = a - c; var qa = Vector2.Dot(d, d); if (qa < 1e-6f) return false; var qb = 2 * Vector2.Dot(f, d); var qc = Vector2.Dot(f, f) - r * r; var disc = qb * qb - 4 * qa * qc; if (disc <= 0) return false; disc = MathF.Sqrt(disc); var t0 = MathF.Max(0, (-qb - disc) / (2 * qa)); var t1 = MathF.Min(1, (-qb + disc) / (2 * qa)); if (t0 >= t1) return false; (a, b) = (a + d * t0, a + d * t1); return true; }
    /// <summary>Cuts a four-cornered shape to a circle, near enough.</summary>
    static List<Vector2> Disc(ReadOnlySpan<Vector2> q, Vector2 c, float r)
    {
        var l = new List<Vector2>(q.Length + 8); foreach (var p in q) l.Add(p); const int n = 28; var next = new List<Vector2>(16); for (var i = 0; i < n && l.Count > 0; i++) { var a = i * MathF.Tau / n; var m = new Vector2(MathF.Cos(a), MathF.Sin(a)); float D(Vector2 p) => Vector2.Dot(p - c, m) - r; next.Clear(); for (var j = 0; j < l.Count; j++) { Vector2 u = l[j], w = l[(j + 1) % l.Count]; float du = D(u), dw = D(w); if (du <= 0) next.Add(u); if (du < 0 != dw < 0) next.Add(u + (w - u) * (du / (du - dw))); } (l, next) = (next, l); } return l;
    }
}
