using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>Rock that has come down in a working: where it lies, how far it reaches, and how many minutes of digging are left in it.</summary>
public sealed class RoofFall { public float U, V, R, Work, Whole; }

public sealed partial class Layout
{
    /// <summary>Where the working faces are, so that the picture can show the seam in them.</summary>
    public readonly List<(float u, float v)> Faces = new();
    /// <summary>Which half-metre squares of a mine are living rock, a row for each half metre from the door inward. Null in anything that was built.</summary>
    public bool[] Rock;

    /// <summary>
    /// The workings of a mine: a straight way in from the door with rails, galleries off it to either side, and a chamber
    /// at the end. Everything else is rock.
    /// </summary>
    void Cavern(float W, float D, Rng r)
    {
        var solid = Solid[0]; for (var j = 0; j < NV; j++) for (var i = 0; i < NU; i++) solid[Ix(i, j)] = true; var du = _b.DoorU; var tight = D < 12;
        void Carve(float u0, float v0, float u1, float v1, float rad)
        {
            var a = new Vector2(u0, v0); var d = new Vector2(u1, v1) - a; var l = MathF.Max(0.01f, d.LengthSquared()); for (var j = 0; j < NV - 1; j++) for (var i = 1; i < NU - 1; i++) { if (j == 0 && v0 > 0.1f) continue; var p = new Vector2((i + 0.5f) / 2, (j + 0.5f) / 2); var t = Mx.Sat(Vector2.Dot(p - a, d) / l); if (Vector2.Distance(p, a + d * t) < rad) solid[Ix(i, j)] = false; }
        }
        for (var i = (int)((du - 1.05f) * 2); i < (int)((du + 1.05f) * 2); i++) solid[Ix(i, 0)] = false; // the mouth
        Carve(du, 0.3f, du, D - 2.7f, 1.12f); Carve(du - 0.9f, D - 2.7f, du + 0.9f, D - 2.7f, 1.55f); var turn = r.Chance(0.5f) ? 1 : -1; var ends = new List<(float u, float v, int side)>();
        void Gallery(float v, int side) { var u = side < 0 ? 1.75f : W - 1.75f; var end = MathF.Min(D - 2.2f, v + (tight ? 0 : r.F(-0.3f, 1.9f))); var mid = du + side * MathF.Abs(u - du) * 0.5f; Carve(du, v, mid, v + 0.15f, 0.95f); Carve(mid, v + 0.15f, u, end, 0.95f); Carve(u, end, u, end, 1.35f); ends.Add((u, end, side)); }
        if (tight) { Gallery(5.4f, turn); if (D > 9.5f) Gallery(5.4f, -turn); } else { var k = 0; for (var v = 6.8f; v < D - 4.6f; v += 3.7f, k++) Gallery(v, k % 2 == 0 ? turn : -turn); }
        // a wide place near the way in, where the day's tally is kept
        var nook = du + turn * (tight ? 2.1f : 2.7f); Carve(du, 2.7f, nook, 2.7f, 1.35f); if (!tight) Carve(du, 3.0f, du - turn * 2.4f, 3.0f, 1.15f); Rock = new bool[NU * NV]; for (var j = 0; j < NV; j++) for (var i = 0; i < NU; i++) Rock[j * NU + i] = solid[Ix(i, j)]; if (!tight) { Put(Furn.Crate, du - turn * 2.9f, 3.0f, 0.8f, 0.8f); Put(Furn.Barrel, du - turn * 2.6f, 2.2f, 0.6f, 0.6f); }
        Put(Furn.Desk, nook + turn * 0.45f, 2.5f, 1.1f, 0.6f, Up); At(Spot.Clerk, nook + turn * 0.3f, 3.2f, Up); At(Spot.Customer, du + turn * 0.9f, 1.9f, turn > 0 ? Right : Left);
        void Bare(Furn k, float u, float v, float w, float d, float rot = 0) { Items.Add(new FurnItem(k, u, v, w, d, rot, 0)); _hard.Add(false); }
        Bare(Furn.Rails, du, (D - 2.2f) / 2, 0.8f, D - 2.6f); for (var v = 1.4f; v < D - 3.4f; v += 2.45f) if (!ends.Exists(e => MathF.Abs(e.v - v) < 0.2f)) Bare(Furn.Prop, du, v, 2.3f, 0.3f); var n = 0; for (var v = 2.4f; v < D - 2.5f; v += tight ? 3.1f : 4.4f) Bare(Furn.Lantern, du + (n++ % 2 == 0 ? 0.95f : -0.95f), v, 0.2f, 0.2f);
        foreach (var (u, v, side) in ends) { Bare(Furn.Lantern, u - side * 0.6f, v - 1.05f, 0.2f, 0.2f); At(Spot.Work, u + side * 0.35f, v, side > 0 ? Right : Left, 0, Pose.Dig); Faces.Add((u + side * 1.3f, v)); if (!tight) Bare(Furn.Prop, du + side * MathF.Abs(u - du) * 0.55f, v - 0.3f, 1.9f, 0.3f, MathF.PI / 2); }
        Bare(Furn.Lantern, du - 1.9f, D - 3.3f, 0.2f, 0.2f); At(Spot.Work, du - 1.2f, D - 1.75f, Down, 0, Pose.Dig); At(Spot.Work, du + 1.2f, D - 1.75f, Down, 0, Pose.Dig); Faces.Add((du - 1.2f, D - 0.9f)); Faces.Add((du + 1.2f, D - 0.9f)); if (ends.Count > 1) { var e = ends[^1]; At(Spot.Work, e.u + e.side * 0.1f, e.v + 0.75f, Down, 0, Pose.Dig); Faces.Add((e.u, e.v + 1.4f)); }
        Put(Furn.Cart, du, D - 3.6f, 0.9f, 1.3f); At(Spot.Stand, du, 4.2f, Down); if (_b.Falls is not { Count: > 0 } falls) return;
        // where the roof is down nobody gets past, and the digging goes on from this side of it
        foreach (var f in falls) { Items.Add(new FurnItem(Furn.Heap, f.U, f.V, f.R * 2, f.R * 2, f.U * 7 % 3, 0)); _hard.Add(false); for (var j = 1; j < NV - 1; j++) for (var i = 1; i < NU - 1; i++) if (Vector2.Distance(new((i + 0.5f) / 2, (j + 0.5f) / 2), new(f.U, f.V)) < f.R) solid[Ix(i, j)] = true; }
        var free = Reach(0); bool Stands(float u, float v) => free[Ix(Math.Clamp((int)(u * 2), 0, NU - 1), Math.Clamp((int)(v * 2), 0, NV - 1))]; Spots.RemoveAll(s => s.Kind != Spot.Clerk && !Stands(s.U, s.V)); var dug = 0;
        foreach (var f in falls) for (var k = 0; k < 24 && dug < 6; k++) { var a = k * 2.4f; float u = f.U + MathF.Cos(a) * (f.R + 0.55f), v = f.V + MathF.Sin(a) * (f.R + 0.55f); if (u < 0.6f || v < 0.6f || u > W - 0.6f || v > D - 0.6f || !Stands(u, v) || Spots.Exists(s => s.Kind == Spot.Work && Vector2.Distance(new(s.U, s.V), new(u, v)) < 0.8f)) continue; At(Spot.Work, u, v, MathF.Atan2(f.V - v, f.U - u), 0, Pose.Dig); dug++; }
        if (!Spots.Exists(s => s.Kind == Spot.Work)) At(Spot.Work, du, 1.2f, Down, 0, Pose.Dig);
    }
}

public sealed partial class World
{
    // ------------------------------------------------------------------ under the mountain

    /// <summary>What a gang of miners has to do before it can think of ore. True if there was such work.</summary>
    bool Shoring(Building b, Person w, float minutes)
    {
        var z = b.Biz; if (b.Falls is { Count: > 0 } l)
        {
            var f = l[0]; w.Doing = "digging out the roof fall"; var timber = b.Stock[(int)G.Log] > 0 || b.Stock[(int)G.Plank] > 3; var n = minutes * (timber ? 1 : 0.4f); f.Work -= n; z.Props += minutes / 500f; if (z.Props >= 1) { z.Props = 0.95f; if (!Use(b.Stock, G.Log, 1)) Use(b.Stock, G.Plank, 3); } z.Fallen = l.Sum(x => Math.Max(0, x.Work)); if (R.Chance(minutes * 0.05f)) Emit(Fxk.Thud, w.X, w.Y);
            if (f.Work > 0) return true; l.RemoveAt(0); if (l.Count == 0) { b.Falls = null; z.Fallen = 0; z.Props = 1; Happen(Ev.Opened, $"The way into {z.Name} is clear again, and the men are back at the face.", 0.45f, b.Center.X, b.Center.Y, place: b.Id, town: b.Town); } Reshape(b); return true;
        }
        z.Props -= minutes / 4200f; if (z.Props < 0.7f && Use(b.Stock, G.Log, 1)) { z.Props = Math.Min(1, z.Props + 0.5f); w.Doing = "setting props"; return true; } if (z.Props < 0.7f && Use(b.Stock, G.Plank, 3)) { z.Props = Math.Min(1, z.Props + 0.35f); w.Doing = "setting props"; return true; } z.Props = Math.Max(0, z.Props); return false;
    }

    /// <summary>A shot has gone off at the face. Now and then more comes down than was meant to, and far more often where nobody has put in new timber.</summary>
    void Shotfired(Building b, Person w)
    {
        var at = P(w.Id) is { } p && p.In == b.Id ? p.Pos : b.Center; Emit(Fxk.Boom, b.DoorOut.X, b.DoorOut.Y, b.Z + 1.2f, 0.5f); if (!R.Chance(b.Biz.Props > 0.35f ? 0.006f : 0.05f)) return; var q = b.ToLocal(at.X, at.Y); CaveIn(b, q.X, q.Y, R.F(1.4f, 2.0f), -1);
    }

    /// <summary>The roof comes down round a point in the workings.</summary>
    public void CaveIn(Building b, float u, float v, float r, int by)
    {
        if (b.Biz == null) return; u = Math.Clamp(u, 1.2f, b.W - 1.2f); v = Math.Clamp(v, 3.8f, b.D - 1.2f); var near = b.Falls?.Find(f => Vector2.Distance(new(f.U, f.V), new(u, v)) < f.R); if (near != null) { near.R = Math.Min(2.8f, near.R + 0.3f); near.Work += 900; near.Whole = Math.Max(near.Whole, near.Work); } else (b.Falls ??= new()).Add(new RoofFall { U = u, V = v, R = r, Work = 1500 * r * r, Whole = 1500 * r * r });
        b.Biz.Fallen = b.Falls.Sum(f => f.Work); b.Biz.Progress = 0; b.Biz.Props = Math.Min(b.Biz.Props, 0.3f); int dead = 0, hurt = 0; Person one = null; Reshape(b); var c = b.ToWorld(u, v); Emit(Fxk.Boom, b.DoorOut.X, b.DoorOut.Y, b.Z + 1.4f, 1 + r); Noise(c.X, c.Y, 80, "The ground shakes under you!");
        foreach (var p in PeopleNear(c.X, c.Y, r + 6).ToList())
        {
            if (p.In != b.Id || !p.Alive) continue; var d = Vector2.Distance(p.Pos, c); if (d < r + 0.6f) { Hurt(p, R.F(45, 135) * (1.15f - d / (r + 1.6f)), by, "was buried in a mine"); if (!p.Alive) { dead++; one ??= p; } else { hurt++; one ??= p; } }
            if (p.Alive && PlanOf(b).Blocked(0, b.ToLocal(p.X, p.Y).X, b.ToLocal(p.X, p.Y).Y)) Free(p, b); if (p.Alive && !p.IsPlayer) { p.Plan.Clear(); p.Path = null; Do(p, "running out of the mine", Go(b.Front + new Vector2(R.F(-3, 3), R.F(-3, 3)), true), Wait(R.F(15, 40), Pose.Stand, "shaken")); }
        }
        Happen(Ev.Cavein, $"The roof has come down at {b.Biz.Name}{(T(b.Town) is { } t ? $" near {t.Name}" : "")}. {(dead > 1 ? $"{dead} men are dead under it" : dead == 1 ? $"{one.Name} is dead under it" : hurt > 0 ? $"{(hurt == 1 ? one.Name + " was" : hurt + " were")} dragged out alive" : "Nobody was under it")}, and there will be no {Goods.Name(b.Spec.Recipes[0].Out[0].Good).ToLowerInvariant()} until it is dug clear.", dead > 0 ? 0.95f : 0.7f, c.X, c.Y, by >= 0 ? by : -1, one?.Id ?? -1, b.Id, b.Town);
        foreach (var r0 in b.Spec.Recipes) Scare[(int)r0.Out[0].Good] = Math.Min(0.8f, Scare[(int)r0.Out[0].Good] + 0.35f);
    }
    /// <summary>Whoever ends up inside the rubble is pushed to the nearest open spot.</summary>
    void Free(Person p, Building b) { var pl = PlanOf(b); var q = b.ToLocal(p.X, p.Y); for (var r = 0.5f; r < 9; r += 0.5f) for (var a = 0; a < 16; a++) { float u = q.X + MathF.Cos(a * 0.3927f) * r, v = q.Y + MathF.Sin(a * 0.3927f) * r; if (v < 0.6f || pl.Blocked(0, u, v)) continue; var w = b.ToWorld(u, v); p.X = w.X; p.Y = w.Y; return; } var o = b.DoorOut; p.X = o.X; p.Y = o.Y; p.In = -1; }
    void Reshape(Building b) { b.Plan = null; b.Inner++; b.MeshVersion++; }

    /// <summary>Dynamite in or against a mine. The mountain does not care, but the tunnels do.</summary>
    void Underground(Building b, Vector3 local, float power, int by, bool within)
    {
        var k = MathF.Sqrt(power); if (within) { CaveIn(b, local.X, local.Y, Math.Clamp(1.25f + 0.75f * k, 1.5f, 3f), by); if (by >= 0 && P(by) is { } who) Crime(who, Ev.Blast, $"{who.Name} brought the roof down at {b.Biz?.Name ?? "a mine"} with dynamite.", 8000, b.Center.X, b.Center.Y, b.Biz?.Owner ?? -1, b.Id); }
        else if (MathF.Abs(local.X - b.DoorU) < 2.5f && local.Y > -2.5f) { CaveIn(b, b.DoorU, 3.8f, 1.6f, by); }
    }
}
