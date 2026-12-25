using System.Numerics;
using HowdySim.Sim;

static partial class HouseTest
{
    /// <summary>With one side of a house gone, everything above goes over toward that side, and nowhere else.</summary>
    static void Lean()
    {
        foreach (var (k, side) in new[] { (BKind.TallHouse, 1), (BKind.TallHouse, 3), (BKind.House, 1), (BKind.Saloon, 2), (BKind.Hotel, 3), (BKind.Cabin, 1) })
        {
            var w = New(); Run(w, 30); var b = Pick(w, k); var len = Shell.Len(b, side); var n = Math.Max(3, (int)(len / 2.4f)); for (var i = 0; i < n; i++) { var q = Shell.On(b, side, len * (i + 0.5f) / n, 0.1f); var g = b.ToWorld(q.X, q.Y); w.Explode(new(g.X, g.Y, b.Z + 1.2f), -1, 0, k is BKind.Hotel ? 2.6f : 1.9f, -1); }
            var f = b.Harm.F; var lean = -1; var ticks = 0; var peak = 0f; var far = 0f; for (var i = 0; i < 160; i++) { Tick(w); if (f.Leaning) { lean = f.LeanS; ticks++; peak = MathF.Max(peak, f.LeanA); } }
            var z = Shell.Floor + World.LevelH * (f.LeanL + 1); float Drops(int s) { var q = Shell.On(b, s, Shell.Len(b, s) / 2, 0); return z - f.Tilted(new(q.X, q.Y, z), peak).at.Z; } far = Drops(side); var stay = Drops((side + 2) % 4);
            Console.WriteLine($"    {k} without side {side}: fell toward {lean} for {ticks / 10f:0.0} s, {peak * 57.3f:0} degrees, {Lost(b)}{(b.Ruined ? ", RAZED" : "")}"); Ok(lean == side, $"the top of the {k} goes toward side {side}"); Ok(ticks is > 8 and < 45, "it takes a moment to come down"); Ok(far > 1.8f && MathF.Abs(stay) < 0.1f, $"over the hole it comes down {far:0.0} m, on the far side it stays up ({stay:0.0} m)");
            var up = 0; for (var i = 0; i < f.Roof.Length; i++) if (f.Roof[i] is not (0 or 255)) up++; Ok(up == 0, "no roof is left hanging in the air"); Books(w, $"after the {k}");
        }
        { var w = New(); Run(w, 30); var b = Pick(w, BKind.TallHouse); var q = b.ToWorld(b.W + 0.1f, 4); w.Explode(new(q.X, q.Y, b.Z + 1.2f), -1, 0, 1, -1); Run(w, 100); Ok(b.Harm.F.LeanL < 0 && !b.Ruined, "one stick on the wall leaves the house standing straight"); }
    }

    /// <summary>Furniture takes blasts, bullets and axes, frees the floor when it breaks, and is made again out of real wood.</summary>
    static void Furniture()
    {
        var w = New(); Run(w, 60); var b = Pick(w, BKind.Saloon); var pl = w.PlanOf(b); var t = pl.Items.FindIndex(f => f.Kind == Furn.Table); var it = pl.Items[t]; var far = pl.Items.FindIndex(f => f.Kind == Furn.Piano); var stock = b.Stock[(int)G.Whiskey];
        Ok(pl.Blocked(0, it.U, it.V), "a table stands in the way"); var c = b.ToWorld(it.U + 0.8f, it.V + 0.8f); w.Explode(new(c.X, c.Y, b.Z + Shell.Floor + 0.3f), b.Id, 0, 1, -1); var gone = b.Harm.Fit.Count(x => x <= 0); Console.WriteLine($"    one stick in a saloon broke {gone} of {pl.Items.Count} pieces");
        Ok(World.InBits(b, t), "a stick beside a table breaks it"); Ok(!pl.Blocked(0, it.U, it.V), "one can walk where it stood"); Ok(gone < pl.Items.Count * 0.6f, "but not the whole saloon"); var seat = pl.Spots.FindIndex(s => s.Kind == Spot.Seat && MathF.Abs(s.U - it.U) < 1.2f && MathF.Abs(s.V - it.V) < 1.2f); Ok(pl.Bare[seat] && pl.Spots[seat].Pose == Pose.Stand, "nobody sits on a chair that is in pieces"); Books(w, "after the blast in the saloon");
        var data = w.Pack(); var v = World.Unpack(data); Ok(World.InBits(v.B(b.Id), t) && !v.PlanOf(v.B(b.Id)).Blocked(0, it.U, it.V), "it is still broken after loading");
        var days = 0; var d0 = w.Day; while (b.Harm != null && w.Day < d0 + 14) Tick(w); days = w.Day - d0; Ok(b.Harm == null && w.PlanOf(b).Blocked(0, it.U, it.V), $"the saloon has its tables back after {days} days"); Books(w, "after mending it");

        w = New(); Run(w, 60); b = Pick(w, BKind.Saloon); b.Stock[(int)G.Whiskey] += 30; w.Ledger.Made[(int)G.Whiskey] += 30; pl = w.PlanOf(b); var bar = pl.Items.FindIndex(f => f.Kind == Furn.Bottles); var o = pl.Items[bar]; var p = w.Player; Stand(w, b, o.U - 5, o.V - 0.5f, 0); stock = b.Stock[(int)G.Whiskey];
        for (var i = 0; i < 12 && !World.InBits(b, bar); i++) { var q = b.ToWorld(o.U - 3.5f, o.V + 0.3f * (i % 5)); var a = b.DirOf(1, 0); w.Bullets.Add(new Bullet { X = q.X, Y = q.Y, Z = b.Z + Shell.Floor + 1.4f, DX = MathF.Cos(a), DY = MathF.Sin(a), Left = 20, Damage = 32, By = 0, In = b.Id, Level = 0 }); w.Tick(); w.Tick(); w.Fx.Clear(); }
        Ok(World.InBits(b, bar), "bullets clear the shelf behind the bar"); Ok(b.Stock[(int)G.Whiskey] < stock * 0.8f, $"and the whiskey with it, {b.Stock[(int)G.Whiskey]} of {stock} bottles left"); Books(w, "after the shooting");

        w = New(); Run(w, 60); b = w.Buildings.First(x => x.Kind == BKind.House && x.Done && x.Owner > 0); pl = w.PlanOf(b); foreach (var q in w.People) if (q.In == b.Id && !q.IsPlayer) { q.In = -1; q.Plan.Clear(); (q.X, q.Y) = (b.Front.X, b.Front.Y); } var tr = pl.Items.FindIndex(f => f.Kind is Furn.Trunk or Furn.Shelf); o = pl.Items[tr]; p = w.Player; p.In = b.Id; p.Level = 0;
        var away = new Vector2(Math.Clamp(o.U, 1.2f, b.W - 1.2f), Math.Clamp(o.V, 1.2f, b.D - 1.2f)); if (Vector2.Distance(away, new(o.U, o.V)) < 0.5f) away += new Vector2(0, 0.9f); Stand(w, b, away.X, away.Y, 0); p.Inv[(int)G.Tools]++; w.Ledger.Made[(int)G.Tools]++; p.Weapon = G.Tools; p.Drawn = true; var at = b.ToWorld(o.U, o.V); var blows = 0;
        while (blows < 14 && !World.InBits(b, tr)) { blows++; w.Live = true; w.Ctl.Aim = true; Click(w, at, MathF.Atan2(at.Y - p.Y, at.X - p.X)); Real(w, 0.7f); p.Weapon = G.Tools; p.Drawn = true; Stand(w, b, away.X, away.Y, 0); } Ok(World.InBits(b, tr), $"an axe breaks a {World.PieceName(o.Kind)} in {blows} blows"); Books(w, "after the axe");
    }
}
