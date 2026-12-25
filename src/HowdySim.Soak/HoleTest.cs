using System.Numerics;
using HowdySim.Sim;

/// <summary>One stick on a wall, and then out through the hole on foot and back in, walking at it dead on and a little to each side: hole SEED</summary>
static class HoleTest
{
    public static int Run(string[] a)
    {
        var w = World.Create(int.Parse(a[0]), "Test", "Rider", false); w.Live = true; for (var i = 0; i < 50; i++) { w.Tick(); w.Fx.Clear(); } var p = w.Player; int tries = 0, noHole = 0, stuckOut = 0, stuckIn = 0, cells = 0, cellBad = 0;
        void Stand(Vector2 at, int inside) { p.X = p.LastX = at.X; p.Y = p.LastY = at.Y; p.In = inside; p.Level = 0; p.Lift = 0; p.Health = 100; p.Bleed = 0; p.JailUntil = -1; p.JailAt = -1; p.Pose = Pose.Stand; p.Surrender = 0; p.Riding = p.Driving = -1; w.Vel = default; }
        bool Walk(float dir, Func<bool> there) { w.Ctl.MX = MathF.Cos(dir); w.Ctl.MY = MathF.Sin(dir); for (var i = 0; i < 180 && !there(); i++) w.MovePlayer(1 / 60f, 1 / 60f); w.Ctl.MX = w.Ctl.MY = 0; return there(); }
        foreach (var b in w.Buildings.Where(x => x.Done && !x.Ruined && !Shell.Cave(x.Kind) && x.Kind is BKind.Sheriff or BKind.House or BKind.Store or BKind.Saloon or BKind.Bank or BKind.Shack).GroupBy(x => x.Kind).SelectMany(g => g.Take(g.Key == BKind.Sheriff ? 6 : 3)).ToList())
        {
            var pl = w.PlanOf(b); var spots = b.Kind == BKind.Sheriff ? pl.Spots.Where(s => s.Kind == Spot.Cell).Take(2).Select(s => (2, s.U)).ToList() : [(2, b.W * 0.5f)]; if (b.Kind == BKind.Sheriff) foreach (var s in pl.Spots.Where(s => s.Kind == Spot.Cell).Take(1)) spots = [(s.U < 2.6f ? 3 : 2, s.U < 2.6f ? s.V : s.U)];
            foreach (var (side, at) in spots)
            {
                var q = Shell.On(b, side, at, 0.1f); var g = b.ToWorld(q.X, q.Y); Stand(b.ToWorld(b.DoorU, -40), -1); w.Explode(new(g.X, g.Y, b.Z + 1.1f), -1, 0, 1, 0); for (var i = 0; i < 40; i++) { w.Tick(); w.Fx.Clear(); } if (b.Harm?.F is not { } f || b.Ruined) continue; float best = -1, bd = 9; for (var u = 0.3f; u < Shell.Len(b, side) - 0.3f; u += 0.05f) if (f.Through(side, u, 0) && MathF.Abs(u - at) < bd) { bd = MathF.Abs(u - at); best = u; }
                tries++; if (best < 0) { noHole++; Console.WriteLine($"  no way through the {b.Kind} {b.Id} wall, {w.NameOf(b)}"); continue; } var o = b.DirOf(side == 1 ? 1 : side == 3 ? -1 : 0, side == 2 ? 1 : 0);
                var shape = string.Concat(Enumerable.Range(0, 41).Select(k => best - 1 + k * 0.05f).Select(u => u < 0 || u > Shell.Len(b, side) ? " " : f.Through(side, u, 0) ? "O" : pl.Blocked(0, Shell.On(b, side, u, -0.75f).X, Shell.On(b, side, u, -0.75f).Y) ? "x" : ".")); Console.WriteLine($"  {b.Kind} {b.Id} side {side} hole at {best:0.00}: [{shape}]");
                foreach (var off in new[] { 0f, -0.45f, 0.45f })
                {
                    var u = Math.Clamp(best + off, 0.35f, Shell.Len(b, side) - 0.35f); var i0 = Shell.On(b, side, u, -0.75f); var o0 = Shell.On(b, side, u, 0.8f);
                    if (!pl.Blocked(0, i0.X, i0.Y)) { Stand(b.ToWorld(i0.X, i0.Y), b.Id); if (!Walk(o, () => p.In < 0)) { stuckOut++; var z = b.ToLocal(p.X, p.Y); Console.WriteLine($"  stuck going out of {b.Kind} {b.Id}, side {side}, hole at {best:0.00}, from {u:0.00}, at {z.X:0.00} {z.Y:0.00} of {b.W} {b.D}"); } }
                    var ow = b.ToWorld(o0.X, o0.Y); if (((Blk)w.Block[World.Idx(ow.X, ow.Y)] & (Blk.Wall | Blk.Water | Blk.Fence)) != 0) continue; Stand(ow, -1); if (!Walk(o + MathF.PI, () => p.In == b.Id)) { stuckIn++; var z = b.ToLocal(p.X, p.Y); Console.WriteLine($"  stuck going into {b.Kind} {b.Id}, side {side}, hole at {best:0.00}, from {u:0.00}, at {z.X:0.00} {z.Y:0.00} of {b.W} {b.D}"); }
                }
                if (b.Kind != BKind.Sheriff) continue; var cell = pl.Spots.First(s => s.Kind == Spot.Cell); cells++; Stand(b.ToWorld(cell.U, cell.V), b.Id); if (!Walk(o, () => p.In < 0)) { cellBad++; var z = b.ToLocal(p.X, p.Y); Console.WriteLine($"  stuck in the cell of jail {b.Id}, side {side}, hole at {best:0.00}, from {cell.U:0.00} {cell.V:0.00}, at {z.X:0.00} {z.Y:0.00} of {b.W} {b.D}"); }
            }
        }
        Console.WriteLine($"{(stuckOut + stuckIn + cellBad == 0 ? "  ok  " : "  BAD ")} {tries} walls blown, {noHole} held; stuck going out {stuckOut}, going in {stuckIn}, in a cell {cellBad} of {cells}"); return stuckOut + stuckIn + cellBad == 0 ? 0 : 1;
    }
}
