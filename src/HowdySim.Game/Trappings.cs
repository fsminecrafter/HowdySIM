using System.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>What tells a poor house from a rich one, and one house from the next: patches and washing here, cornices, turrets and flower boxes there. Nothing stands more than a pace from the wall, so it never reaches the neighbours.</summary>
public sealed partial class Houses
{
    bool _mean, _grand;

    /// <summary>Paint and roofing for those with little and those with plenty.</summary>
    void Dress(Building b)
    {
        var k = b.Kind; _mean = b.Tier == Tier.Poor || k is BKind.Hovel or BKind.Tenement or BKind.Row; _grand = b.Tier == Tier.Fine || k is BKind.Townhouse or BKind.Villa or BKind.Mansion; var t = b.Tint;
        switch (k)
        {
            case BKind.Hovel: _wallM = Mat.Boards; _wall = new[] { 0x4E4842, 0x5C5046, 0x6E6456 }[t % 3]; _trim = 0x7A6A54; _roofM = Mat.Tin; _roofC = new[] { 0x6A5A50, 0x7E5440, 0x54504C }[t / 3 % 3]; return;
            case BKind.Row: _wall = new[] { 0xC2B8A4, 0xA8A290, 0xB09A7E, 0x9AA39A, 0xB28A78, 0xBDAF86 }[t % 6]; _trim = t % 3 == 0 ? 0x6E6252 : 0xD8D0BE; _roofM = t % 2 == 0 ? Mat.Tin : Mat.Shingle; _roofC = _roofM == Mat.Tin ? t % 4 == 0 ? 0x8A5E48 : 0x86827C : 0x5E544A; return;
            case BKind.Tenement: _wall = new[] { 0x9C8E7A, 0x8A8274, 0xA08C74, 0x7E7C74 }[t % 4]; _trim = 0x6A5E50; return;
            case BKind.Adobe: _wall = new[] { 0xD2B088, 0xC8A078, 0xDCC4A0, 0xBE9672 }[t % 4]; _trim = 0x7A5438; _door = new[] { 0x3E6E78, 0x7A4A2E, 0x4A6A8A }[t % 3]; return;
            case BKind.Townhouse: _wall = new[] { 0x8A4436, 0x7A3E34, 0x9C5A44, 0x6E4A40, 0xA8765A }[t % 5]; _trim = t % 2 == 0 ? 0xE2D8C2 : 0xC8BCA6; _door = new[] { 0x2A4A3A, 0x1E2A3E, 0x5A1E1E, 0x1C1A1A }[t / 5 % 4]; _roofC = 0x4A4C54; return;
            case BKind.Villa: _wall = new[] { 0xE8D9B0, 0x9DB4A8, 0xC8A0A0, 0xA8B8CC, 0xD8C0D0, 0x8FA584 }[t % 6]; _trim = t / 6 % 3 == 0 ? 0x5A3A34 : 0xFBF6EA; _roofC = new[] { 0x5A4A54, 0x4E5A5E, 0x744A40 }[t / 2 % 3]; return;
        }
        if (b.Tier == Tier.Poor) { _wallM = Mat.Boards; _wall = new[] { 0x8E8068, 0x7A7062, 0x9A8468, 0x746A5E }[t % 4]; _trim = 0x5E5242; _roofM = Mat.Tin; _roofC = t % 2 == 0 ? 0x8A5A44 : 0x7C7872; _door = new[] { 0x5E4632, 0x4E5A54, 0x6A3A30 }[t / 4 % 3]; }
        else if (b.Tier == Tier.Fine) { _trim = t % 3 == 0 ? 0xE8D9A8 : 0xF4EEDF; _door = new[] { 0x1E4236, 0x5A1C22, 0x1E2C48, 0x2A2220 }[t / 3 % 4]; }
    }

    static int Pick(Rng r, params int[] a) => a[r.I(a.Length)];

    void Trappings(float top)
    {
        var k = _b.Kind; var r = new Rng(_b.Seed * 31 + 7); var home = Specs.Dwelling(k); if (_mean || k == BKind.Shack) Shabby(top, r, home); if (_grand) Stately(top, r);
        if (k == BKind.Villa) Turret(top); if (k == BKind.Adobe) { C(0x7A5638, Mat.Log); for (var u = 0.8f; u < W - 0.3f; u += 1.05f) _m.Rod(V(u, -0.42f, top - 0.22f), V(u, 0.1f, top - 0.22f), 0.085f, 0.085f, 6); if (r.Chance(0.6f)) { C(0xA8321E, Mat.Plain); var a = _b.DoorU + 1.1f; for (var i = 0; i < 14; i++) _m.Rod(V(a + MathF.Sin(i * 2.4f) * 0.07f, -0.07f, 2.25f - i * 0.055f), V(a + MathF.Sin(i * 2.4f) * 0.11f, -0.11f, 2.15f - i * 0.055f), 0.025f, 0.008f, 4); } }
        if (home && k is BKind.House or BKind.TallHouse or BKind.Cabin or BKind.Row or BKind.Adobe or BKind.Villa or BKind.Townhouse) Everyday(r, k);
    }

    /// <summary>What stands about any home: a rain barrel, a stack of firewood, flowers under the windows. Which of them, differs from house to house.</summary>
    void Everyday(Rng r, BKind k)
    {
        if (k is BKind.Row or BKind.Adobe && r.Chance(0.55f)) { float u = r.Chance(0.5f) ? 0.45f : W - 0.45f, y = D + 0.42f; C(0x7A5C3E, Mat.Boards); _m.Rod(V(u, y, -0.1f), V(u, y, 0.82f), 0.27f, 0.25f, 10); C(0x3A3632, Mat.Metal); foreach (var z in new[] { 0.12f, 0.6f }) _m.Rod(V(u, y, z), V(u, y, z + 0.05f), 0.28f, 0.275f, 10, false); C(0x5A7078, Mat.Clean); _m.Rod(V(u, y, 0.80f), V(u, y, 0.83f), 0.22f, 0.22f, 10); }
        if (k is BKind.Row or BKind.Adobe && r.Chance(0.5f)) { var side = r.Chance(0.5f) ? 1 : 3; var a = D - 1.5f; for (var row = 0; row < 4; row++) for (var i = 0; i < 7 - row % 2; i++) { C(Pick(r, 0x8E6A48, 0x7E5C3E, 0x9C7A56), Mat.Log); var c = a - 0.6f + i * 0.2f + row % 2 * 0.1f; _m.Rod(On(side, c, 0.10f, 0.06f + row * 0.17f), On(side, c, 0.52f, 0.06f + row * 0.17f), 0.095f, 0.095f, 6); } }
        if (r.Chance(k is BKind.Villa or BKind.Townhouse ? 0.9f : k is BKind.Row or BKind.Cabin ? 0.2f : 0.5f)) { var bloom = Pick(r, 0xC8384A, 0xE0A83C, 0xD87AA0, 0x8A5AB0, 0xF0E8E0); foreach (var q in _wins) if (q.Side == 0 && q.Level < 2) Box(q, bloom, r); }
    }
    void Box(Win q, int bloom, Rng r)
    {
        float a0 = q.A - q.W / 2, a1 = q.A + q.W / 2; C(_door, Mat.Boards); Slab(q.Side, a0 - 0.02f, a1 + 0.02f, 0.05f, 0.27f, q.Z - 0.34f, q.Z - 0.12f); C(0x4E7038, Mat.Potted); for (var a = a0 + 0.08f; a < a1; a += 0.13f) { var p = On(q.Side, a, 0.16f + r.F(-0.04f, 0.04f), q.Z - 0.10f); _m.Ball(p, V(0.085f, 0.085f, 0.09f), 3, 5); }
        C(bloom, Mat.Potted); for (var a = a0 + 0.05f; a < a1; a += 0.10f) _m.Ball(On(q.Side, a, 0.18f + r.F(-0.06f, 0.06f), q.Z - 0.02f + r.F(-0.03f, 0.03f)), V(0.035f, 0.035f, 0.035f), 2, 5);
    }

    void Shabby(float top, Rng r, bool home)
    {
        var k = _b.Kind;
        // boards nailed over whatever let the wind in
        for (var i = 0; i < (k == BKind.Tenement ? 9 : 4); i++) { var side = r.I(4); var a = r.F(0.7f, Len(side) - 0.7f); var z = r.F(0.5f, top - 0.8f); if (side == 0 && MathF.Abs(a - _b.DoorU) < 1.4f || _wins.Exists(q => q.Side == side && MathF.Abs(q.A - a) < q.W / 2 + 0.75f && z > q.Z - 0.6f && z < q.Z + q.H + 0.4f)) continue; C(Pick(r, 0xA48C6A, 0x6E5E4C, 0xB09A78, 0x5A5650), r.Chance(0.25f) ? Mat.Tin : Mat.Boards); float w = r.F(0.3f, 0.6f), h = r.F(0.15f, 0.4f); Slab(side, a - w, a + w, 0.01f, 0.045f, z - h, z + h); }
        // a pane that was never replaced
        if (_wins.Count > 1) { var q = _wins[r.I(_wins.Count)]; if (!q.Shop && q.Side != 0) { C(0x9A8466, Mat.Boards); Slab(q.Side, q.A - q.W / 2 - 0.12f, q.A + q.W / 2 + 0.12f, 0.07f, 0.11f, q.Z + q.H * 0.55f, q.Z + q.H * 0.55f + 0.22f); Slab(q.Side, q.A - q.W / 2 - 0.08f, q.A + q.W / 2 + 0.15f, 0.07f, 0.11f, q.Z + q.H * 0.2f, q.Z + q.H * 0.2f + 0.2f); } }
        // the roof is mended with what was at hand
        if (_b.Spec.Roof == Roof.Shed) for (var i = 0; i < 4; i++) { float u = r.F(0.5f, W - 1.3f), v = r.F(0.6f, D - 1.4f), w = r.F(0.5f, 0.9f), d = r.F(0.5f, 0.9f); float Z(float y) => top + 0.87f - 0.85f * (y + 0.5f) / (D + 0.9f); C(Pick(r, 0x9A6A50, 0x8A867E, 0x4A4640, 0xA48C6A), r.Chance(0.6f) ? Mat.Tin : Mat.Boards); _m.Hull(V(u, v, Z(v)), V(u + w, v, Z(v)), V(u + w, v + d, Z(v + d)), V(u, v + d, Z(v + d)), V(u, v, Z(v) + 0.03f), V(u + w, v, Z(v) + 0.03f), V(u + w, v + d, Z(v + d) + 0.03f), V(u, v + d, Z(v + d) + 0.03f)); if (i == 0) { C(0x8A8070, Mat.Stone); foreach (var x in new[] { 0.15f, 0.55f }) _m.Ball(V(u + x, v + 0.3f, Z(v + 0.3f) + 0.08f), V(0.13f, 0.11f, 0.09f), 3, 6, 0.2f, i); } }
        if (k == BKind.Tenement) { Galleries(top, r); return; }
        if (home) { if (r.Chance(0.7f)) Washing(2, 0.4f, W - 0.4f, 2.1f, 0.62f, r); return; }
        // empties by the wall
        for (var i = 0; i < 2; i++) { var u = i == 0 ? 0.5f : W - 0.5f; if (MathF.Abs(u - _b.DoorU) < 1.2f) continue; if (r.Chance(0.5f)) { C(0x7E6244, Mat.Boards); _m.Rod(V(u, -0.42f, -0.1f), V(u, -0.42f, 0.72f), 0.25f, 0.23f, 9); C(0x5A4A3A, Mat.Metal); _m.Rod(V(u, -0.42f, 0.5f), V(u, -0.42f, 0.54f), 0.26f, 0.26f, 9, false); } else { C(0x9A8260, Mat.Boards); _m.Box(u - 0.3f, -0.72f, -0.1f, u + 0.3f, -0.14f, 0.45f); _m.Box(u - 0.22f, -0.62f, 0.45f, u + 0.2f, -0.2f, 0.82f); } }
    }
    /// <summary>A line full of shirts, sheets and stockings.</summary>
    void Washing(int side, float a0, float a1, float z, float o, Rng r)
    {
        C(0x5E5040, Mat.Boards); foreach (var a in new[] { a0, a1 }) Slab(side, a - 0.03f, a + 0.03f, 0, o + 0.05f, z - 0.03f, z + 0.03f); C(0xD8CCB0); _m.Rod(On(side, a0, o, z + 0.03f), On(side, a1, o, z + 0.03f), 0.01f, 0.01f, 3);
        for (var a = a0 + 0.3f; a < a1 - 0.5f;) { var w = r.F(0.3f, 0.8f); if (a + w > a1 - 0.1f) break; var h = w > 0.6f ? r.F(0.7f, 0.95f) : r.F(0.4f, 0.7f); C(Pick(r, 0xF0EADC, 0xE4DCC8, 0xB04A3E, 0x6A84A0, 0xC8B48A, 0xF4F0E8), Mat.Linen); Slab(side, a, a + w, o - 0.012f, o + 0.012f, z - h, z + 0.03f); a += w + r.F(0.08f, 0.35f); }
    }
    /// <summary>The galleries behind a tenement, where everybody has a yard of railing and hangs out the washing.</summary>
    void Galleries(float top, Rng r)
    {
        for (var l = 1; l < _b.Spec.Levels; l++)
        {
            var z = Shell.Floor + l * World.LevelH - 0.05f; C(0x8A7458, Mat.Boards); Slab(2, 0.2f, W - 0.2f, 0, 0.95f, z - 0.12f, z); C(0x6E5C48, Mat.Boards); for (var a = 0.25f; a < W - 0.2f; a += 0.32f) Slab(2, a, a + 0.05f, 0.86f, 0.91f, z, z + 0.92f); Slab(2, 0.2f, W - 0.2f, 0.84f, 0.93f, z + 0.90f, z + 0.98f);
            Washing(0, 0.6f + r.F(0, 1), W * 0.5f - 0.7f, z + 1.5f - 0.85f, 0.55f, r); if (r.Chance(0.7f)) Washing(2, W * 0.35f, W - 0.6f, z + 2.2f, 0.7f, r);
        }
        C(0x6E5C48, Mat.Boards); foreach (var a in new[] { 0.25f, W * 0.33f, W * 0.67f, W - 0.25f }) Slab(2, a - 0.06f, a + 0.06f, 0.82f, 0.94f, -0.2f, Shell.Floor + (_b.Spec.Levels - 1) * World.LevelH + 0.9f); foreach (var u in new[] { 2.2f, W - 2.2f }) Pipe(u, 2.0f, top, top + 1.5f, 0.09f);
    }

    void Stately(float top, Rng r)
    {
        var k = _b.Kind; var brick = _b.Spec.Walls == Walls.Brick;
        if (brick && k != BKind.Mansion)
        {
            // dressed stone at the corners, and a band at every floor
            C(Mb.Dim(_trim, 0.96f), Mat.Stone); foreach (var (x, y) in new[] { (0f, 0f), (W, 0f), (0f, D), (W, D) }) for (var z = 0.3f; z < top - 0.3f; z += 0.62f) { var l = ((int)(z / 0.62f) & 1) == 0 ? 0.42f : 0.26f; _m.Box(x == 0 ? -0.09f : W - l, y == 0 ? -0.09f : D - l, z, x == 0 ? l : W + 0.09f, y == 0 ? l : D + 0.09f, z + 0.34f); }
            foreach (var q in _wins) if (q.Side == 0 && !q.Shop) { C(_trim, Mat.Stone); Slab(0, q.A - q.W / 2 - 0.2f, q.A + q.W / 2 + 0.2f, 0, 0.17f, q.Z + q.H + 0.08f, q.Z + q.H + 0.3f); Slab(0, q.A - 0.09f, q.A + 0.09f, 0, 0.22f, q.Z + q.H + 0.06f, q.Z + q.H + 0.36f); }
            if (_b.Spec.Roof == Roof.Flat) { C(_trim); foreach (var side in new[] { 0, 1, 3 }) for (var a = 0.3f; a < Len(side); a += 0.55f) Slab(side, a - 0.07f, a + 0.07f, 0, 0.24f, top + 0.34f, top + 0.74f); if (k != BKind.Townhouse && k != BKind.Hotel) { Slab(0, W / 2 - 1.6f, W / 2 + 1.6f, -0.24f, 0.10f, top + 0.88f, top + 1.45f); C(0xD8B050, Mat.Metal); Slab(0, W / 2 - 1.7f, W / 2 + 1.7f, -0.28f, 0.16f, top + 1.42f, top + 1.54f); foreach (var x in new[] { -1.6f, 0, 1.6f }) _m.Ball(V(W / 2 + x, -0.05f, top + 1.68f), V(0.15f, 0.15f, 0.17f), 4, 8); } }
        }
        if (k == BKind.Townhouse)
        {
            // iron railings beside the step, and on some a steep slate roof with windows in it
            C(0x1E1E20, Mat.Metal); foreach (var (u0, u1) in new[] { (0.1f, _b.DoorU - 0.95f), (_b.DoorU + 0.95f, W - 0.1f) }) { if (u1 - u0 < 0.3f) continue; for (var u = u0; u <= u1; u += 0.17f) { _m.Rod(V(u, -0.72f, -0.1f), V(u, -0.72f, 0.92f), 0.014f, 0.014f, 4); _m.Rod(V(u, -0.72f, 0.92f), V(u, -0.72f, 1.02f), 0.026f, 0.002f, 4); } _m.Box(u0, -0.74f, 0.80f, u1, -0.70f, 0.84f); foreach (var u in new[] { u0, u1 }) _m.Box(u - 0.02f, -0.74f, 0.80f, u + 0.02f, 0, 0.84f); }
            if ((_b.Seed & 1) == 0) { C(_roofC, Mat.Shingle); _m.Taper(W / 2, D / 2, top + 0.6f, top + 2.1f, W - 0.5f, D - 0.5f, W - 2.2f, D - 2.2f); C(_trim); _m.Box(1.0f, 1.0f, top + 2.06f, W - 1.0f, D - 1.0f, top + 2.18f); C(Mb.Dim(_roofC, 0.8f), Mat.Earth); _m.Box(1.12f, 1.12f, top + 2.1f, W - 1.12f, D - 1.12f, top + 2.21f); foreach (var u in new[] { W * 0.27f, W * 0.73f }) { C(_trim); _m.Box(u - 0.5f, 0.32f, top + 0.7f, u + 0.5f, 1.3f, top + 1.85f); C(0xFFFFFF, Mat.Glass); _m.Box(u - 0.32f, 0.29f, top + 0.9f, u + 0.32f, 0.33f, top + 1.7f); C(_roofC, Mat.Shingle); _m.Gable(u - 0.5f, 0.3f, u + 0.5f, 1.4f, top + 1.85f, 0.4f, false, 0.1f, 0.05f, (_roofC, Mat.Shingle), (_trim, Mat.Plain), _trim); } }
        }
        if (_b.Tier != Tier.Fine) return;
        // a striped awning over the windows, and a tub with a little tree on either side of the door
        if (Specs.Retail(k) && !_b.Spec.Porch || k is BKind.Bakery or BKind.Tailor) { int a = Pick(r, 0x8A2A30, 0x2A5A48, 0x2C4470), n = Math.Max(4, (int)(W / 0.6f)); var dp = _b.Spec.Porch ? Shell.PorchDepth(k) + 0.55f : 1.1f; float from = _b.Spec.Porch ? dp - 0.6f : 0, z = 2.85f; for (var i = 0; i < n; i++) { float u0 = 0.2f + (W - 0.4f) * i / n, u1 = 0.2f + (W - 0.4f) * (i + 1) / n; C(i % 2 == 0 ? a : 0xF2EADA, Mat.Canvas); _m.Hull(V(u0, -dp, z - 0.45f), V(u1, -dp, z - 0.45f), V(u1, -from, z), V(u0, -from, z), V(u0, -dp, z - 0.42f), V(u1, -dp, z - 0.42f), V(u1, -from, z + 0.03f), V(u0, -from, z + 0.03f)); _m.Box(u0, -dp - 0.015f, z - 0.66f, u1, -dp + 0.01f, z - 0.42f); } }
        foreach (var q in new[] { -1, 1 }) { var u = _b.DoorU + q * 1.28f; C(0x3A5A4A, Mat.Boards); _m.Taper(u, -0.42f, 0.15f, 0.6f, 0.36f, 0.36f, 0.46f, 0.46f); C(0x3E6434, Mat.Potted); _m.Ball(V(u, -0.42f, 0.92f), V(0.26f, 0.26f, 0.3f), 5, 9); _m.Ball(V(u, -0.42f, 1.4f), V(0.19f, 0.19f, 0.22f), 5, 8); }
        if (k == BKind.Hotel) { foreach (var u in new[] { 1.2f, W - 1.2f }) Flag(u, 0.4f, top + 3.6f, top + 0.8f); }
        if (k == BKind.Saloon) { C(0xF4D89A, Mat.Lamp); for (var u = 0.5f; u < W - 0.3f; u += 0.75f) _m.Ball(V(u, -0.2f, top + 0.98f), V(0.07f, 0.07f, 0.07f), 3, 6); }
    }

    /// <summary>The corner tower of a villa. It hangs over the porch, so nobody walks into it.</summary>
    void Turret(float top)
    {
        float u = W - 1.75f, v = -0.10f, z0 = Shell.Floor + World.LevelH - 0.1f, z1 = top + 1.3f; const int n = 8; const float r = 1.5f; const float turn = MathF.PI / 8; C(_trim); _m.Rod(V(u, v, z0 - 0.55f), V(u, v, z0), 0.55f, r + 0.05f, n, true, turn); C(_wall, _wallM); _m.Rod(V(u, v, z0), V(u, v, z1), r, r, n, false, turn);
        C(_trim); foreach (var z in new[] { z0, z0 + 0.72f, z1 - 0.12f }) _m.Rod(V(u, v, z), V(u, v, z + 0.12f), r + 0.07f, r + 0.07f, n, true, turn);
        for (var i = 0; i < n; i++)
        {
            var a = i * MathF.Tau / n; var q = V(MathF.Cos(a), MathF.Sin(a), 0); if (q.Y > 0.3f) continue; var e = V(-q.Y, q.X, 0); var f = r * MathF.Cos(MathF.PI / n); void Panel(float w, float o0, float o1, float a0, float a1) { Vector3 P(float s, float o, float z) => V(u, v, z) + q * (f + o) + e * s; _m.Hull(P(-w, o0, a0), P(w, o0, a0), P(w, o1, a0), P(-w, o1, a0), P(-w, o0, a1), P(w, o0, a1), P(w, o1, a1), P(-w, o1, a1)); }
            C(_trim); Panel(0.42f, -0.02f, 0.04f, z0 + 0.95f, z0 + 2.55f); C(0xFFFFFF, Mat.Glass); Panel(0.32f, 0, 0.055f, z0 + 1.05f, z0 + 2.45f); C(_trim); Panel(0.32f, 0, 0.07f, z0 + 1.72f, z0 + 1.77f); Panel(0.32f, -0.02f, 0.04f, top + 0.35f, top + 0.95f); C(0xB86A5A, Mat.Glass); Panel(0.24f, 0, 0.055f, top + 0.42f, top + 0.88f);
        }
        C(_roofC, Mat.Shingle); _m.Rod(V(u, v, z1), V(u, v, z1 + 2.7f), r + 0.35f, 0.04f, n, true, turn); C(0xD0A848, Mat.Metal); _m.Rod(V(u, v, z1 + 2.6f), V(u, v, z1 + 3.4f), 0.03f, 0.01f, 5); _m.Ball(V(u, v, z1 + 2.85f), V(0.1f, 0.1f, 0.12f), 4, 8);
    }
}
