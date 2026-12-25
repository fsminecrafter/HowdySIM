using System.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>Mines: a hump of rock with a timbered mouth from outside, and tunnels cut through it within.</summary>
public sealed partial class Houses
{
    static float Rnd(int a, int b, int c) => Mx.Hash01(a, b, c);
    int Rock() => _b.Kind switch { BKind.CoalMine => 0x77716A, BKind.IronMine => 0x8E6C5A, BKind.CopperMine => 0x85836E, _ => 0x9C8C70 };

    void Mound(List<int> marks, string sign)
    {
        var (dw, dh, _, _) = Shell.DoorOf(_b); float du = _b.DoorU, top = Shell.Top(_b), dl = du - dw / 2 - 0.1f, dr = du + dw / 2 + 0.1f, over = 0.25f + dh + 0.12f; var rock = Rock(); var h0 = _b.Seed & 0xFFFF; marks.Add(0);
        // the lines of the net across the hump. Two of them run through the sides of the mouth
        var us = new List<float>(); void Run(float a, float b) { var n = Math.Max(1, (int)MathF.Round((b - a) / 1.15f)); for (var i = 0; i < n; i++) us.Add(a + (b - a) * i / n); } Run(-0.9f, dl); int il = us.Count; Run(dl, dr); int ir = us.Count; Run(dr, W + 0.9f); us.Add(W + 0.9f); int nu = us.Count - 1, nv = (int)MathF.Round((D + 0.9f) / 1.2f); var g = new Vector3[nu + 1, nv + 1];
        for (var i = 0; i <= nu; i++) for (var j = 0; j <= nv; j++)
        {
            float u = us[i], v = (D + 0.9f) * j / nv; var a = Mx.Sat(MathF.Min(u + 0.9f, W + 0.9f - u) / (W * 0.40f)); var b = Mx.Sat((D + 0.9f - v) / (D * 0.42f)); var f = Mx.Lerp(0.60f, 1, Mx.Smooth(0, D * 0.36f, v)); var z = (top + 0.5f) * MathF.Pow(a, 0.55f) * MathF.Pow(b, 0.55f) * f * (0.80f + 0.36f * Rnd(i / 2 + h0, j / 2, 5)) + (Rnd(i + h0, j, 6) - 0.5f) * 0.9f;
            if (i == 0 || i == nu || j == nv) z = -0.7f; else { if (j > 0) { u += (Rnd(i + h0, j, 7) - 0.5f) * 0.7f; v += (Rnd(i + h0, j, 8) - 0.5f) * 0.7f; } if (j == 0 && i >= il - 1 && i <= ir + 1) z = MathF.Max(z, over + 0.75f + Rnd(i + h0, 3, 9) * 0.5f); z = MathF.Max(z, j == 0 ? 0.6f : 0.2f); }
            g[i, j] = V(u, v, z);
        }
        void Tri(Vector3 a, Vector3 b, Vector3 c, int k) { var m = (a + b + c) / 3; var n = Vector3.Normalize(Vector3.Cross(b - a, c - a)); var flat = MathF.Abs(n.Z); var shade = 0.82f + 0.26f * Rnd(k + h0, 11, 3); C(Mb.Dim(flat > 0.86f && Rnd(k, h0, 4) < 0.5f ? Mb.Mix(rock, 0x8A8458, 0.45f) : rock, shade), Mat.Plaster); _m.Poly(V(Mx.Lerp(m.X, W / 2, 0.35f), Mx.Lerp(m.Y, D / 2, 0.35f), m.Z - 2.5f), a, b, c); }
        for (var i = 0; i < nu; i++) for (var j = 0; j < nv; j++) { var (a, b, c, d) = (g[i, j], g[i + 1, j], g[i + 1, j + 1], g[i, j + 1]); var k = i * 97 + j; if (Rnd(k, h0, 2) < 0.5f) { Tri(a, b, c, k * 2); Tri(a, c, d, k * 2 + 1); } else { Tri(a, b, d, k * 2); Tri(b, c, d, k * 2 + 1); } }
        // the face they cut to get at the seam
        Vector3 Mid(int i, float low) { var t = g[i, 0]; var at = i == il || i == ir; return V(t.X, at ? 0 : -0.12f - 0.42f * Rnd(i + h0, 4, 4), Mx.Lerp(low, t.Z, 0.5f)); } Vector3 Foot(int i) => V(g[i, 0].X, i == il || i == ir ? 0 : -0.25f - 0.35f * Rnd(i + h0, 5, 4), -0.7f);
        void Front(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int k) { C(Mb.Dim(rock, 0.78f + 0.26f * Rnd(k + h0, 13, 3)), Mat.Plaster); var m = (a + b + c + d) / 4 + V(0, 2, 0); _m.Poly(m, a, b, c); _m.Poly(m, a, c, d); }
        for (var i = 0; i < nu; i++) if (i >= il && i < ir) { var (a, b) = (V(g[i, 0].X, 0, over), V(g[i + 1, 0].X, 0, over)); Front(a, b, g[i + 1, 0], g[i, 0], i); } else { Front(Foot(i), Foot(i + 1), Mid(i + 1, -0.7f), Mid(i, -0.7f), i); Front(Mid(i, -0.7f), Mid(i + 1, -0.7f), g[i + 1, 0], g[i, 0], i + 50); }
        C(Mb.Dim(rock, 0.45f), Mat.Plaster); _m.Box(dl - 0.2f, 0.01f, 0, dl, 1.0f, over); _m.Box(dr, 0.01f, 0, dr + 0.2f, 1.0f, over); _m.Box(dl, 0.01f, over, dr, 1.0f, over + 0.15f);
        // what has rolled down, and what has taken root
        for (var i = 0; i < 9; i++) { var side = i % 3; var t = Rnd(i, h0, 21); var (x, y) = side == 0 ? (-0.75f, D * t) : side == 1 ? (W + 0.75f, D * t) : (W * t, D + 0.7f); var s = 0.28f + 0.4f * Rnd(i, h0, 22); C(Mb.Dim(rock, 0.95f), Mat.Plaster); _m.Ball(V(x, y, s * 0.3f), V(s, s * 0.85f, s * 0.7f), 3, 6, 0.3f, i + h0); }
        for (var i = 0; i < 7; i++) { int a = 1 + (int)(Rnd(i, h0, 31) * (nu - 1)), b = 1 + (int)(Rnd(i, h0, 32) * (nv - 1)); var p = g[a, b]; if (p.Z < 1) continue; var s = 0.4f + 0.45f * Rnd(i, h0, 33); if (i < 3) { C(0x6B4E36, Mat.Log); _m.Rod(p - V(0, 0, 0.3f), p + V(0, 0, 1.1f * s + 0.3f), 0.07f, 0.05f, 5); C(0x5C6E48, Mat.Leaf); for (var q = 0; q < 3; q++) _m.Rod(p + V(0, 0, 0.35f + q * s * 0.95f), p + V(0, 0, 0.35f + q * s * 0.95f + s * 1.5f), s * (1.25f - q * 0.32f), 0.04f, 7); } else { C(0x7E8450, Mat.Leaf); _m.Ball(p + V(0, 0, s * 0.3f), V(s, s, s * 0.7f), 3, 6, 0.3f, i); } }

        marks.Add(_m.Mark); marks.Add(_m.Mark); marks.Add(_m.Mark);
        // an air shaft with a windlass, which is what one sees of a mine from far off
        { var p = g[nu / 2, (int)(nv * 0.62f)]; float x = p.X, y = p.Y, z = p.Z - 0.5f; C(0x7A634A, Mat.Boards); foreach (var q in new[] { -0.75f, 0.75f }) { _m.Box(x + q - 0.07f, y - 0.8f, z, x + q + 0.07f, y + 0.8f, z + 1.15f); _m.Box(x - 0.8f, y + q - 0.07f, z, x + 0.8f, y + q + 0.07f, z + 1.15f); _m.Rod(V(x + q, y, z + 0.8f), V(x + q * 0.9f, y, z + 2.7f), 0.08f, 0.07f, 5); } C(0x14100E, Mat.Clean); _m.Box(x - 0.68f, y - 0.68f, z + 0.9f, x + 0.68f, y + 0.68f, z + 1.02f); C(0x8A6A48, Mat.Log); _m.Rod(V(x - 0.85f, y, z + 1.9f), V(x + 0.85f, y, z + 1.9f), 0.13f, 0.13f, 7); C(0xB89A68); _m.Post(x + 0.1f, y, z + 1.0f, z + 1.9f, 0.025f, 4); C(_roofC, Mat.Shingle); foreach (var q in new[] { -1, 1 }) _m.Hull(V(x - 1.1f, y, z + 3.1f), V(x + 1.1f, y, z + 3.1f), V(x + 1.1f, y + q * 1.05f, z + 2.6f), V(x - 1.1f, y + q * 1.05f, z + 2.6f), V(x - 1.1f, y, z + 3.18f), V(x + 1.1f, y, z + 3.18f), V(x + 1.1f, y + q * 1.05f, z + 2.68f), V(x - 1.1f, y + q * 1.05f, z + 2.68f)); }
        marks.Add(_m.Mark); marks.Add(_m.Mark); marks.Add(_m.Mark);
        // the tracks run out onto a bank of waste rock and end there
        C(0x7E7264, Mat.Earth); _m.Hull(V(du - 1.5f, -6.4f, -0.6f), V(du + 1.5f, -6.4f, -0.6f), V(du + 1.7f, 0.1f, -0.6f), V(du - 1.7f, 0.1f, -0.6f), V(du - 0.85f, -6.0f, 0.06f), V(du + 0.85f, -6.0f, 0.06f), V(du + 1.05f, 0.1f, 0.24f), V(du - 1.05f, 0.1f, 0.24f)); C(0x6E5A46, Mat.Boards); for (var y = -5.7f; y < 0.1f; y += 0.62f) _m.Box(du - 0.6f, y - 0.09f, 0.05f, du + 0.6f, y + 0.09f, Mx.Lerp(0.12f, 0.27f, (y + 6) / 6)); C(0x6A6E72, Mat.Metal); foreach (var q in new[] { -0.36f, 0.36f }) _m.Hull(V(du + q - 0.03f, -5.9f, 0.08f), V(du + q + 0.03f, -5.9f, 0.08f), V(du + q + 0.03f, 0.9f, 0.24f), V(du + q - 0.03f, 0.9f, 0.24f), V(du + q - 0.03f, -5.9f, 0.19f), V(du + q + 0.03f, -5.9f, 0.19f), V(du + q + 0.03f, 0.9f, 0.35f), V(du + q - 0.03f, 0.9f, 0.35f)); C(0x6E5A46, Mat.Boards); _m.Box(du - 0.7f, -6.05f, 0.05f, du + 0.7f, -5.9f, 0.5f);
        Tub(V(du, -4.9f, 0.12f), Seam(), true); marks.Add(_m.Mark); marks.Add(_m.Mark);
        // round timber at the mouth, one log across, and the name of the place on a board
        C(0x7E6248, Mat.Log); foreach (var x in new[] { dl + 0.02f, dr - 0.02f }) { _m.Rod(V(x, -0.12f, -0.4f), V(x + (x < du ? 0.10f : -0.10f), -0.12f, over), 0.17f, 0.15f, 8); _m.Rod(V(x, 0.75f, -0.4f), V(x + (x < du ? 0.10f : -0.10f), 0.75f, over), 0.15f, 0.13f, 7); } _m.Rod(V(dl - 0.4f, -0.12f, over + 0.12f), V(dr + 0.4f, -0.12f, over + 0.12f), 0.18f, 0.16f, 8); C(0x6E5640, Mat.Boards); _m.Box(dl - 0.1f, -0.10f, over + 0.27f, dr + 0.1f, 0.9f, over + 0.34f);
        if (!string.IsNullOrEmpty(sign)) { var bw = Math.Min(W - 1.5f, Math.Max(2.6f, _t.Width(sign, 0.52f) + 0.7f)); C(0x34281F, Mat.Canvas); Slab(0, du - bw / 2, du + bw / 2, 0.42f, 0.51f, over + 0.36f, over + 1.08f); C(0x6E5640, Mat.Boards); foreach (var q in new[] { -0.36f, 0.36f }) Slab(0, du + bw * q - 0.05f, du + bw * q + 0.05f, 0.02f, 0.43f, over + 0.2f, over + 1.0f); Letters(0, du, 0.55f, over + 0.72f, sign, 0.52f, bw - 0.3f, 0xF2E2B4); }
        if (_b.Biz is { Closed: true }) { C(0x9A8466, Mat.Boards); Slab(0, dl, dr, 0.02f, 0.07f, 0.9f, 1.15f); Slab(0, dl, dr, 0.02f, 0.07f, 1.6f, 1.85f); }
        marks.Add(_m.Mark); marks.Add(_m.Mark); C(0x100D0B, Mat.Clean); Slab(0, dl, dr, -0.98f, -0.95f, 0.1f, over); marks.Add(_m.Mark); marks.Add(_m.Mark);
    }

    int Seam() => _b.Kind switch { BKind.CoalMine => 0x24211F, BKind.IronMine => 0x9A4E34, BKind.CopperMine => 0x4E8A70, _ => 0xD8B24A };
    /// <summary>An ore tub on its rails.</summary>
    void Tub(Vector3 at, int ore, bool full)
    {
        float x = at.X, y = at.Y, z = at.Z; C(0x5A5048, Mat.Boards); _m.Taper(x, y, z + 0.38f, z + 1.02f, 0.72f, 1.0f, 0.94f, 1.35f); C(0x3A3632, Mat.Metal); _m.Taper(x, y, z + 0.98f, z + 1.05f, 0.98f, 1.39f, 0.99f, 1.40f); foreach (var q in new[] { -0.36f, 0.36f }) { _m.Box(x + q - 0.05f, y - 0.6f, z + 0.28f, x + q + 0.05f, y + 0.6f, z + 0.4f); foreach (var v in new[] { -0.38f, 0.38f }) _m.Rod(V(x + q - 0.04f, y + v, z + 0.27f), V(x + q + 0.04f, y + v, z + 0.27f), 0.17f, 0.17f, 9); }
        C(0x1A1614, Mat.Clean); _m.Box(x - 0.40f, y - 0.6f, z + 1.05f, x + 0.40f, y + 0.6f, z + 1.06f); if (full) for (var i = 0; i < 14; i++) { C(Mb.Dim(ore, 0.8f + 0.4f * Rnd(i, 1, 71)), Mat.Plaster); _m.Ball(V(x + (Rnd(i, 2, 71) - 0.5f) * 0.62f, y + (Rnd(i, 3, 71) - 0.5f) * 1.0f, z + 1.06f + Rnd(i, 4, 71) * 0.12f), V(0.17f, 0.16f, 0.14f), 2, 5, 0.3f, i); }
    }

    /// <summary>
    /// The workings. All rock is cut off at the height of a man's chest so that one can see into the galleries. Where the rock lies on the far side it stands up
    /// to the roof, as high as there is rock behind it: that is built once for each direction, and the scene picks the two that face the eye.
    /// </summary>
    void Hollow(List<int> marks)
    {
        var pl = _w.PlanOf(_b); marks.Add(0); _inner = true; _m.Ranks(Behind); const float z0 = 0.25f, low = 1.05f; int NU = pl.NU, NV = pl.NV, h0 = _b.Seed & 0xFFFF; var rock = Rock(); C(Mb.Mix(0x5E5044, rock, 0.35f), Mat.Earth); _m.Box(0.1f, 0.02f, z0 - 0.15f, W - 0.1f, D - 0.1f, z0); C(0x7E7264, Mat.Stone); _m.Box(-0.06f, -0.06f, -1, W + 0.06f, D + 0.06f, z0 - 0.14f);
        bool Stone(int i, int j) => i < 0 || j < 0 || i >= NU || j >= NV || pl.Rock[j * NU + i]; float J(int i, int j, int k) => Rnd(i * 31 + h0, j, k) - 0.5f;
        // a corner of the net at a given height: the higher, the more it leans into the rock
        Vector3 P(int i, int j, float z, int k) { var rim = j == 0; var q = V(i * 0.5f + J(i, j, k) * 0.26f, rim ? 0.02f : j * 0.5f + J(i, j, k + 40) * 0.26f, z0 + z); q.X = Math.Clamp(q.X, 0.02f, W - 0.02f); q.Y = Math.Clamp(q.Y, 0.02f, D - 0.02f); return q; }
        float Low(int i, int j) => low + J(i, j, 9) * 0.22f; void Quad(Vector3 behind, Vector3 a, Vector3 b, Vector3 c, Vector3 d) { _m.Poly(behind, a, b, c); _m.Poly(behind, a, c, d); }
        for (var j = 0; j < NV; j++) for (var i = 0; i < NU; i++) if (Stone(i, j)) { var near = false; for (var y = -3; y <= 3 && !near; y++) for (var x = -3; x <= 3; x++) if (!Stone(i + x, j + y)) { near = true; break; } C(near ? Mb.Dim(rock, 0.34f) : 0x171412, near ? Mat.Plaster : Mat.Clean); Quad(V(i * 0.5f + 0.25f, j * 0.5f + 0.25f, 0), P(i, j, Low(i, j), 2), P(i + 1, j, Low(i + 1, j), 2), P(i + 1, j + 1, Low(i + 1, j + 1), 2), P(i, j + 1, Low(i, j + 1), 2)); }
        (int x, int y)[] way = [(0, -1), (1, 0), (0, 1), (-1, 0)]; void Edges(Action<int, int, int, int, int, int, int> f) { for (var j = 0; j < NV; j++) for (var i = 0; i < NU; i++) if (!Stone(i, j)) for (var s = 0; s < 4; s++) if (Stone(i + way[s].x, j + way[s].y) && !(s == 0 && j == 0)) { var (a0, b0, a1, b1) = s switch { 0 => (i, j, i + 1, j), 1 => (i + 1, j, i + 1, j + 1), 2 => (i, j + 1, i + 1, j + 1), _ => (i, j, i, j + 1) }; f(i, j, s, a0, b0, a1, b1); } }
        int Tone(int i, int j, int k) => Mb.Dim(rock, 0.72f + 0.34f * Rnd(i * 13 + h0, j, k));
        Edges((i, j, s, a0, b0, a1, b1) => { var back = V((i + way[s].x) * 0.5f + 0.25f, (j + way[s].y) * 0.5f + 0.25f, 0.6f); C(Tone(i, j, 21), Mat.Plaster); Quad(back, P(a0, b0, -0.05f, 1), P(a1, b1, -0.05f, 1), P(a1, b1, Low(a1, b1), 2), P(a0, b0, Low(a0, b0), 2)); });
        var ore = Seam(); foreach (var (u, v) in pl.Faces) for (var k = 0; k < 16; k++) { var a = Rnd(k, (int)(u * 10) + h0, 51) * MathF.Tau; var r = 0.1f; float x = u, y = v; while (r < 1.6f && !Stone((int)(x * 2), (int)(y * 2))) { r += 0.1f; x = u + MathF.Cos(a) * r; y = v + MathF.Sin(a) * r; } if (x < 0.2f || y < 0.2f || x > W - 0.2f || y > D - 0.2f || !Stone((int)(x * 2), (int)(y * 2))) continue; C(Mb.Dim(ore, 0.8f + 0.4f * Rnd(k, 4, 51)), _b.Kind is BKind.GoldMine ? Mat.Metal : Mat.Plaster); var s = 0.09f + 0.10f * Rnd(k, 5, 51); _m.Ball(V(x, y, z0 + 0.25f + Rnd(k, (int)(v * 10), 52) * 0.85f), V(s * 1.3f, s * 1.3f, s * 0.8f), 2, 5, 0.35f, k); }
        foreach (var f in pl.Items) Furnish(f, z0); marks.Add(_m.Mark);
        for (var side = 0; side < 4; side++)
        {
            _m.Ranks(Behind + 4); Edges((i, j, s, a0, b0, a1, b1) =>
            {
                if (s != side) return; var deep = 1; while (deep < 5 && Stone(i + way[s].x * (deep + 1), j + way[s].y * (deep + 1)) && i + way[s].x * (deep + 1) is >= 0 && i + way[s].x * (deep + 1) < NU && j + way[s].y * (deep + 1) is >= 0 && j + way[s].y * (deep + 1) < NV) deep++; var edge = i + way[s].x * (deep + 1) < 0 || j + way[s].y * (deep + 1) < 0 || i + way[s].x * (deep + 1) >= NU || j + way[s].y * (deep + 1) >= NV; var high = edge ? 2.6f : deep switch { 1 => 1.15f, 2 => 1.55f, 3 => 1.95f, 4 => 2.3f, _ => 2.6f }; if (high < 1.3f) return;
                float H(int a, int b) => high + J(a, b, 11) * 0.3f; var to = V(way[s].x, way[s].y, 0); Vector3 T(int a, int b) { var q = P(a, b, H(a, b), 3) + to * 0.14f; return V(Math.Clamp(q.X, 0.03f, W - 0.03f), Math.Clamp(q.Y, 0.03f, D - 0.03f), q.Z); } var (l0, l1, t0, t1) = (P(a0, b0, Low(a0, b0), 2), P(a1, b1, Low(a1, b1), 2), T(a0, b0), T(a1, b1)); var back = (l0 + l1) / 2 + to * 0.6f + V(0, 0, 0.5f);
                C(Tone(i, j, 22 + side), Mat.Plaster); Quad(back, l0, l1, t1, t0); var run = MathF.Min(deep * 0.5f, 1.3f); Vector3 B(Vector3 q) { var x = q + to * run; return V(Math.Clamp(x.X, 0.02f, W - 0.02f), Math.Clamp(x.Y, 0.02f, D - 0.02f), z0 + low - 0.1f); } var (e0, e1) = (B(t0), B(t1)); C(Mb.Dim(rock, 0.30f), Mat.Plaster); Quad((l0 + l1) / 2 + to * 0.3f, t0, t1, e1, e0); C(Mb.Dim(rock, 0.42f), Mat.Plaster); var mid = (t0 + t1 + e0 + e1) / 4 - V(0, 0, 0.4f); _m.Poly(mid, t0, e0, l0); _m.Poly(mid, t1, e1, l1);
            }); marks.Add(_m.Mark);
        }
        for (var side = 0; side < 5; side++) marks.Add(_m.Mark);
    }

    /// <summary>What stands about in a mine. True if it was one of these.</summary>
    bool Pit(FurnItem f, float z)
    {
        float u = f.U, v = f.V, w = f.W / 2, d = f.D / 2; switch (f.Kind)
        {
            case Furn.Rails: C(0x5E4A38, Mat.Boards); for (var y = v - d; y < v + d; y += 0.62f) _m.Box(u - 0.6f, y - 0.09f, z + 0.004f, u + 0.6f, y + 0.09f, z + 0.05f); C(0x6A6E72, Mat.Metal); foreach (var q in new[] { -0.36f, 0.36f }) _m.Box(u + q - 0.03f, v - d, z + 0.03f, u + q + 0.03f, v + d, z + 0.12f); return true;
            case Furn.Cart: Tub(V(u, v, z - 0.05f), Seam(), _b.Biz is { Fallen: <= 0 }); return true;
            case Furn.Prop: { var across = MathF.Abs(MathF.Sin(f.Rot)) > 0.7f; Vector3 A(float t, float h) => across ? V(u, v + t, z + h) : V(u + t, v, z + h); C(0x7E6248, Mat.Log); foreach (var q in new[] { -1, 1 }) _m.Rod(A(q * w, 0), A(q * (w - 0.08f), 2.15f), 0.10f, 0.09f, 6); _m.Rod(A(-w - 0.12f, 2.22f), A(w + 0.12f, 2.22f), 0.10f, 0.10f, 6); return true; }
            case Furn.Lantern: C(0x6E5640, Mat.Boards); _m.Rod(V(u, v, z), V(u, v, z + 1.62f), 0.045f, 0.035f, 5); _m.Rod(V(u, v, z + 1.55f), V(u + 0.2f, v, z + 1.62f), 0.02f, 0.02f, 4); C(0x2E2C2A, Mat.Metal); _m.Post(u + 0.2f, v, z + 1.22f, z + 1.27f, 0.075f, 8); _m.Post(u + 0.2f, v, z + 1.46f, z + 1.52f, 0.075f, 8); _m.Post(u + 0.2f, v, z + 1.52f, z + 1.6f, 0.02f, 4); foreach (var a in new[] { 0f, 2.1f, 4.2f }) _m.Post(u + 0.2f + MathF.Cos(a) * 0.065f, v + MathF.Sin(a) * 0.065f, z + 1.26f, z + 1.47f, 0.009f, 4); return true;
            case Furn.Heap: { var rock = Rock(); var k0 = (int)(u * 17 + v * 31); for (var i = 0; i < 46; i++) { var a = Rnd(i, k0, 61) * MathF.Tau; var t = MathF.Sqrt(Rnd(i, k0, 62)); var r = w * t * 0.98f; var h = (1 - t) * (1.1f + w * 0.35f); var s = 0.20f + 0.34f * Rnd(i, k0, 63); C(Mb.Dim(rock, 0.7f + 0.4f * Rnd(i, k0, 64)), Mat.Plaster); _m.Ball(V(u + MathF.Cos(a) * r, v + MathF.Sin(a) * r, z + h * 0.8f + s * 0.3f), V(s * 1.2f, s, s * 0.85f), 3, 6, 0.32f, i); } C(0x7E6248, Mat.Log); _m.Rod(V(u - w * 0.8f, v + 0.2f, z + 0.3f), V(u + w * 0.3f, v - 0.4f, z + 1.7f), 0.10f, 0.09f, 6); _m.Rod(V(u + w * 0.7f, v + 0.5f, z + 0.1f), V(u + w * 0.1f, v + 0.3f, z + 1.5f), 0.10f, 0.09f, 6); return true; }
        }
        return false;
    }
}
