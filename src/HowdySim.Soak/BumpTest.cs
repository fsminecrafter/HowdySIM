using System.Numerics;
using HowdySim.Sim;

/// <summary>Counts who stands inside a rock or a wall, and which beasts are stuck: bump SEED|SAVE [size=N] [hours=N]</summary>
static class BumpTest
{
    /// <summary>The player goes straight at every landmark, from eight sides and four ways, and must never end up inside it.</summary>
    static int Ram(World w)
    {
        var bad = 0; var me = w.Player; foreach (var how in new[] { "walking", "running", "riding", "driving" })
        {
            int runs = 0, inside = 0, noses = 0, reached = 0, blocked = 0; var worst = ""; var deepest = 0f; Animal horse = null; Vehicle car = null;
            foreach (var m in w.Landmarks) for (var k = 0; k < 8; k++)
            {
                var way = new Vector2(MathF.Cos(k * MathF.Tau / 8), MathF.Sin(k * MathF.Tau / 8)); var from = new Vector2(m.X, m.Y) - way * 14; if (!World.InMap((int)from.X, (int)from.Y)) continue; var clear = true; for (var d = 0f; d < 8; d += 0.5f) { var q = from + way * d; if (w.Cost(World.Idx(q.X, q.Y), false) < 0) clear = false; } if (!clear) { blocked++; continue; }
                if (me.Riding >= 0) w.Dismount(me); if (me.Driving >= 0) w.LeaveWagon(me); me.In = -1; me.Health = 100; me.Food = me.Rest = 100; me.X = from.X; me.Y = from.Y; me.Dir = MathF.Atan2(way.Y, way.X); w.Ctl.MX = w.Ctl.MY = w.Ctl.Throttle = w.Ctl.Steer = 0; w.Vel = default;
                if (how == "riding") { horse ??= w.AddAnimal(Species.Horse, me.X, me.Y, 400, -1, 0); horse.X = me.X; horse.Y = me.Y; horse.Dir = me.Dir; horse.Saddled = true; me.Horse = horse.Id; w.Mount(me, horse); } if (how == "driving") { car ??= w.AddCar(me, me.Pos); car.X = me.X; car.Y = me.Y; car.Dir = me.Dir; { car.Driver = -1; car.Speed = 0; car.Fuel = 100; w.BoardWagon(me, car); }; }
                runs++; var hit = false; var nose = false; var near = 99f; for (var t = 0; t < 140; t++)
                {
                    me.Health = 100; if (how == "driving") w.Ctl.Throttle = 1; else { w.Ctl.MX = way.X; w.Ctl.MY = way.Y; w.Ctl.Run = how != "walking"; } w.Tick(); var face = how == "riding" ? horse.Dir : me.Dir; var tip = me.Pos + new Vector2(MathF.Cos(face), MathF.Sin(face)) * (how == "riding" ? 1.0f : how == "driving" ? 1.4f : 0); if (MarkShape.Hits(m, me.Pos, 1.0f) || MarkShape.Hits(m, tip, how == "driving" ? 1.5f : 0.6f)) near = 0; if (MarkShape.Hits(m, tip, 0)) { nose = true; var deep = Vector2.Distance(MarkShape.Beside(m, tip, 0), tip); if (deep > deepest) deepest = deep; }
                    if (MarkShape.Hits(m, me.Pos, 0.02f)) { hit = true; if (worst == "") worst = $"{m.Name} ({World.MarkKinds[m.Kind]}) from side {k}, at {me.X - m.X:0.0},{me.Y - m.Y:0.0}"; }
                }
                if (hit) inside++; if (nose) noses++; if (near < 8) reached++;
            }
            if (me.Riding >= 0) w.Dismount(me); if (me.Driving >= 0) w.LeaveWagon(me); var ok = inside == 0 && reached > runs / 2; if (!ok) bad++; Console.WriteLine($"  {(ok ? "ok  " : "BAD ")}{how}: {runs} charges at {w.Landmarks.Count} landmarks, {reached} touched the rock, {inside} ended inside, {noses} with the nose in it (at most {deepest:0.00} m){(worst != "" ? ": " + worst : "")} ({blocked} sides had no free run-up)");
        }
        return bad == 0 ? 0 : 1;
    }

    public static int Run(string[] a)
    {
        var size = a.FirstOrDefault(x => x.StartsWith("size=")) is { } z ? int.Parse(z[5..]) : World.Least; var hours = a.FirstOrDefault(x => x.StartsWith("hours=")) is { } h ? int.Parse(h[6..]) : 30;
        var w = a[0].EndsWith(".howdy") ? World.Unpack(File.ReadAllBytes(a[0])) : World.Create(int.Parse(a[0]), "Test", "Rider", false, null, size); w.Player.Plan.Clear();
        if (a.Contains("ram")) return Ram(w);
        if (a.Contains("rocks")) { foreach (var m in w.Landmarks) { int solid = 0, open = 0; for (var y = -8; y <= 8; y++) for (var x = -8; x <= 8; x++) { var q = new Vector2(MathF.Floor(m.X) + x + 0.5f, MathF.Floor(m.Y) + y + 0.5f); if (!MarkShape.Hits(m, q, 0)) continue; if (w.Cost(World.Idx(q.X, q.Y), false) < 0) solid++; else open++; } Console.WriteLine($"  {(open == 0 ? "ok  " : "BAD ")} {m.Name}, a {World.MarkKinds[m.Kind]} of {m.Size:0.0} at {m.X:0},{m.Y:0}: {solid} squares solid, {open} open"); if (open > 0) Stuck.Draw(w, new(m.X, m.Y), 14, 8); } return 0; }
        long people = 0, beasts = 0; var bad = new Dictionary<string, (int n, string who)>(); void Bad(string k, string who) { var v = bad.GetValueOrDefault(k); bad[k] = (v.n + 1, v.who ?? who); }
        bool Sill(Vector2 p) => w.BuildingsNear(p.X, p.Y, 3).Any(b => Vector2.Distance(b.DoorOut, p) < 1.3f); bool Wall(Vector2 p) => World.InMap((int)p.X, (int)p.Y) && ((Blk)w.Block[World.Idx(p.X, p.Y)] & Blk.Wall) != 0; var spot = new Dictionary<int, (Vector2 at, double t)>(); var stuck = new HashSet<int>(); var shown = new HashSet<int>(); void Show(Person p) { Console.WriteLine($"  {p.Name} {p.Doing} {p.Pose} at {p.X:0.00},{p.Y:0.00} step {(p.Plan.Count > 0 ? p.Plan[0].K + $" {p.Plan[0].X:0.0},{p.Plan[0].Y:0.0} T {p.Plan[0].T:0}" : "none")} goal {p.PathGoal.X:0.0},{p.PathGoal.Y:0.0} lane {p.Lane:0.0} path {p.PathI}/{p.Path?.Count ?? -1}: {(p.Path == null ? "" : string.Join(" ", p.Path.Skip(Math.Max(0, p.PathI - 3)).Take(7).Select(q => $"{q.X:0.0},{q.Y:0.0}{(w.Cost(World.Idx(q.X, q.Y), false) < 0 ? "!" : "")}")))}"); Stuck.Draw(w, p.Pos, 16, 8); } var near = 0; var drawn = 0;
        for (var t = 0; t < hours * 600; t++)
        {
            w.Tick(); if (t % 25 != 0) continue;
            foreach (var p in w.People) { if (!p.Alive || p.In >= 0) continue; people++; var how = p.Driving >= 0 ? "driving" : p.Riding >= 0 ? "riding" : "on foot"; foreach (var m in w.Landmarks) { if (MarkShape.Hits(m, p.Pos, 0.05f)) { if (a.Contains("tell") && shown.Add(p.Id) && shown.Count < 5) Show(p); Bad($"person {how} in a {World.MarkKinds[m.Kind]}", $"{p.Name}, {p.Doing}, {p.X:0.0},{p.Y:0.0} at {m.Name} size {m.Size:0.0}"); } else if (Vector2.Distance(p.Pos, new(m.X, m.Y)) < 9) near++; } if (Wall(p.Pos) && !Sill(p.Pos)) { if (a.Contains("tell") && a.Contains("walls") && shown.Add(p.Id) && shown.Count < 8) Show(p); Bad($"person {how} in a wall", $"{p.Name}, {p.Doing}, {p.X:0.0},{p.Y:0.0} {w.BuildingAt(p.X, p.Y)?.Kind}"); } }
            foreach (var b in w.Animals)
            {
                if (b is not { Dead: false } || b.Mood == Mood.Ridden || b.Barn >= 0) continue; beasts++; var nose = b.Pos + new Vector2(MathF.Cos(b.Dir), MathF.Sin(b.Dir)) * w.Long(b); foreach (var m in w.Landmarks) if (MarkShape.Hits(m, b.Pos, 0.05f)) Bad($"{b.Kind} in a {World.MarkKinds[m.Kind]}", $"{b.Mood} {b.X:0.0},{b.Y:0.0}"); if (Wall(b.Pos) && !Sill(b.Pos)) Bad($"{b.Kind} in a wall", $"{b.Mood} drove {b.Drove} pen {b.Pen} {b.X:0.0},{b.Y:0.0} {w.BuildingAt(b.X, b.Y)?.Kind}"); else if (Wall(nose) && !Sill(nose)) Bad($"{b.Kind}'s head in a wall", $"{b.Mood} {b.X:0.0},{b.Y:0.0} {w.BuildingAt(nose.X, nose.Y)?.Kind}");
                if (b.Mood is not (Mood.Roam or Mood.Flee or Mood.Hunt or Mood.Follow) || !spot.TryGetValue(b.Id, out var s) || Vector2.Distance(s.at, b.Pos) > 1.2f) { spot[b.Id] = (b.Pos, w.Time); continue; } if (w.Time - s.t > 25 && Vector2.Distance(b.Pos, new(b.TX, b.TY)) > 2 && stuck.Add(b.Id)) { if (a.Contains("tell") && drawn++ < 4) { Console.WriteLine($"  {b.Kind} {b.Mood} dir {b.Dir:0.00} wants {MathF.Atan2(b.TY - b.Y, b.TX - b.X):0.00} side {b.Side} veer {b.Veer:0.00} {b.VeerT:0.0} T {b.T:0}"); Stuck.Draw(w, b.Pos, 14, 7); } Bad($"{b.Kind} stuck", $"{b.Mood} {b.X:0.0},{b.Y:0.0} wants {b.TX:0},{b.TY:0}, by {w.BuildingAt(b.X, b.Y, 3)?.Kind.ToString() ?? "nothing"}"); }
            }
        }
        Console.WriteLine($"{hours} hours, {people} looks at people out of doors ({near} of them close by a landmark), {beasts} at beasts, {w.Landmarks.Count} landmarks"); foreach (var (k, v) in bad.OrderByDescending(x => x.Value.n)) Console.WriteLine($"  {v.n,6} {k}: {v.who}"); if (bad.Count == 0) Console.WriteLine("  ok   nobody inside anything"); return 0;
    }
}
