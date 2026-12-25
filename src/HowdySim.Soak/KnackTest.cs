using System.Numerics;
using HowdySim.Sim;

/// <summary>Abilities: knack [spend|aim|load|sneak|talk|life|run|old] [save].</summary>
static class KnackTest
{
    static int _bad; static void Say(bool ok, string s) { Console.WriteLine((ok ? "  ok   " : "  BAD  ") + s); if (!ok) _bad++; }
    static World New(string file, int seed = 1899) => file != null ? World.Unpack(File.ReadAllBytes(file)) : World.Create(seed, "Cole", "Harlan", false);
    static void Set(World w, Knack k, int n) { w.Me.Knack[(int)k] = n; w.Me.Drill[(int)k] = 0; }
    static void Field(World w) { var p = w.Player; p.In = -1; p.Level = 0; for (var i = 0; i < 4000; i++) { var x = 60 + i * 37 % 1400; var y = 60 + i * 91 % 1400; var ok = w.TownAt(x, y) == null; for (var k = -12; k <= 45 && ok; k++) for (var j = -4; j <= 4; j++) if (w.Block[World.Idx(x + k, y + j)] != 0) { ok = false; break; } if (ok && !w.People.Any(q => !q.IsPlayer && q.Alive && Vector2.Distance(q.Pos, new(x, y)) < 90)) { p.X = p.LastX = x + 0.5f; p.Y = p.LastY = y + 0.5f; break; } } w.GridsForTest(); }
    static void Go(World w, int ticks) { w.Live = false; for (var i = 0; i < ticks; i++) { w.Tick(); w.Fx.Clear(); } }

    public static int Run(string[] a)
    {
        var what = a.Length > 0 ? a[0] : "all"; var file = a.Skip(1).FirstOrDefault(File.Exists);
        foreach (var (n, f) in new (string, Action<string>)[] { ("spend", Spend), ("aim", Aim), ("load", Load), ("sneak", Sneak), ("talk", Talk), ("life", Life), ("run", Sprint), ("old", Old) }) if (what == n || what == "all" && n != "old") { Console.WriteLine(n); f(file); }
        Console.WriteLine(_bad == 0 ? "all well" : $"{_bad} wrong"); return _bad;
    }

    static void Spend(string file)
    {
        var w = New(file); Say(w.Me.Spare == 7 && w.Me.Knack.All(n => n == 0), "a newcomer has seven steps to hand out"); for (var i = 0; i < 5; i++) w.Spend(Knack.Health, 1); Say(w.Me.Spare == 2 && w.Player.Health == 140, $"five on health make {w.Player.Health:0} points"); w.Spend(Knack.Health, -1); Say(w.Me.Spare == 3 && w.Player.Health == 132, "one taken back"); for (var i = 0; i < 5; i++) w.Spend(Knack.Charisma, 1); Say(w.Me.Spare == 0 && w.Me.Knack[(int)Knack.Charisma] == 3, "no more than seven in all");
        var v = World.Unpack(w.Pack()); Say(v.Me.Knack.SequenceEqual(w.Me.Knack) && v.Me.Spare == 0, "saved and read back"); w.Me.Drill[0] = 0; w.Practise(Knack.Shooting, Knacks.Need(0) + Knacks.Need(1) + 1); Say(w.Me.Knack[0] == 2 && MathF.Abs(w.Me.Drill[0] - 1) < 0.01f && w.Toasts.Count > 0, $"practice adds steps: \"{w.Toasts.LastOrDefault()}\""); w.Practise(Knack.Shooting, 99999); Say(w.Me.Knack[0] == 10 && w.Me.Drill[0] == 0, "and stops at ten"); var sum = 0f; for (var i = 0; i < 10; i++) sum += Knacks.Need(i); Console.WriteLine($"       from nothing to ten takes {sum:0} of practice: " + string.Join(" ", Enumerable.Range(0, 10).Select(i => $"{Knacks.Need(i):0}")));
        w.Player.Health = 0; w.Die(w.Player, -1, "was tested"); w.NewLife("Ada", "Moss", true); Say(w.Me.Spare == 7 && w.Me.Knack.All(n => n == 0) && w.Player.Health == 100, "the next arrival starts afresh");
    }
    static void Aim(string file)
    {
        foreach (var n in new[] { 0, 5, 10 })
        {
            var w = New(file); Field(w); var p = w.Player; Set(w, Knack.Shooting, n); w.ImportGood(p.Inv, G.Revolver, 1); w.ImportGood(p.Inv, Armoury.Feed(G.Revolver), 200); w.TakeUp(p, G.Revolver); var off = 0f; var k = 0; w.Ctl = new Controls { Aim = true, AimDir = 0, AimAt = p.Pos + new Vector2(20, 0) };
            for (var i = 0; i < 150; i++) { p.Cooldown = 0; p.Reloading = false; p.Loaded = 6; w.Bullets.Clear(); if (!w.Shoot(p, 0, w.Loose)) continue; foreach (var b in w.Bullets) { off += MathF.Abs(MathF.Atan2(b.DY, b.DX)); k++; } } Console.WriteLine($"       shooting {n}: {off / k * 180 / MathF.PI:0.00} degrees off on average, over {k} shots"); if (n == 0) _aim0 = off / k; else Say(off / k < _aim0 * (Knacks.Sway(n) + 0.12f), "steadier than an untrained hand");
        }
        { var w = New(file); Field(w); var p = w.Player; w.ImportGood(p.Inv, G.Rifle, 1); w.ImportGood(p.Inv, Armoury.Feed(G.Rifle), 200); w.TakeUp(p, G.Rifle); var d = w.AddAnimal(Species.Deer, p.X + 18, p.Y, 900); w.GridsForTest(); var shots = 0; for (var i = 0; i < 30 && w.Me.Drill[0] == 0 && w.Me.Knack[0] == 0; i++) { p.Cooldown = 0; p.Reloading = false; p.Loaded = 6; d.X = p.X + 18; d.Y = p.Y; w.GridsForTest(); w.Shoot(p, 0, 0.1f); shots++; for (var j = 0; j < 8; j++) w.TickBulletsForTest(); } Say(w.Me.Drill[0] > 0, $"hitting a deer teaches {w.Me.Drill[0]:0.0} after {shots} shots"); var was = w.Me.Drill[0]; w.Shoot(p, MathF.PI); for (var j = 0; j < 8; j++) w.TickBulletsForTest(); Say(w.Me.Drill[0] == was, "shooting at nothing teaches nothing"); }
    }
    static float _aim0;
    static void Load(string file)
    {
        var w = New(file); Field(w); var p = w.Player; w.ImportGood(p.Inv, G.Revolver, 1); w.ImportGood(p.Inv, Armoury.Feed(G.Revolver), 60); w.TakeUp(p, G.Revolver); var i = (int)Knack.Reloading; void Fire(int n) { for (var k = 0; k < n; k++) { p.Cooldown = 0; p.Reloading = false; w.Shoot(p, 0); w.Bullets.Clear(); } p.Cooldown = 0; }
        p.Cooldown = 0; if (p.Loaded < 6) { w.Reload(p); p.Reloading = false; } w.Me.Drill[i] = 0; Fire(2); w.Reload(p); Say(w.Me.Drill[i] == 0, "topping up a gun with four left teaches nothing"); p.Reloading = false; Fire(5); w.Reload(p); Say(w.Me.Drill[i] > 0, $"filling one with one left teaches {w.Me.Drill[i]:0.0}"); var slow = p.ReloadFor; var had = w.Me.Drill[i];
        for (var k = 0; k < 6; k++) { p.Reloading = false; p.Cooldown = 0; p.Loaded = 0; w.Reload(p); } Say(w.Me.Drill[i] < had + 2, $"emptying it by hand and filling it again does not ({w.Me.Drill[i] - had:0.0} for six times)"); Set(w, Knack.Reloading, 10); p.Reloading = false; p.Cooldown = 0; p.Loaded = 1; w.Reload(p); Say(MathF.Abs(p.ReloadFor / slow - 0.5f) < 0.02f, $"a master takes {p.ReloadFor:0.00} s, a beginner {slow:0.00}"); p.Reloading = false; p.Cooldown = 0; w.Shoot(p, 0); var fast = p.Cooldown; Set(w, Knack.Reloading, 0); p.Cooldown = 0; w.Shoot(p, 0); Say(fast < p.Cooldown * 0.72f, $"and fires again after {fast:0.00} s instead of {p.Cooldown:0.00}");
    }
    static void Sneak(string file)
    {
        var times = new float[2]; foreach (var j in new[] { 0, 1 })
        {
            var w = New(file); while (w.Hour < 10) Go(w, 20); Field(w); var p = w.Player; Set(w, Knack.Stealth, j * 10); w.Me.Spare = 0; w.Warrants.Add(new Warrant { Who = 0, Town = 0, Amount = 3000, Since = w.Time, For = "a test", Posted = { 0 } }); p.Bounty = 3000; var cop = w.People.First(q => q.Alive && w.IsLaw(q) && q.JailUntil < w.Time && q.Town == 0); cop.In = -1; cop.X = cop.LastX = p.X + 20; cop.Y = cop.LastY = p.Y; cop.Dir = MathF.PI; w.GridsForTest(); var t = 0; for (; t < 900 && w.Me.Noticed < 0.98f && w.Me.SeenAt < 0; t++) { cop.Plan.Clear(); cop.NextThink = w.Time + 50; cop.X = cop.LastX = p.X + 20; cop.Y = cop.LastY = p.Y; cop.Dir = MathF.PI; cop.Plan.Add(new PlanStep(Step.Wait) { Dur = 100, Pose = Pose.Stand }); Go(w, 1); } times[j] = t / 10f;
        }
        Say(times[1] > times[0] * 1.8f, $"an officer twenty metres off knows you after {times[0]:0.0} s, or {times[1]:0.0} s when you have the knack");
        { var w = New(file); while (w.Hour < 10) Go(w, 20); Field(w); var p = w.Player; var q = w.People.First(x => x.Alive && !x.IsPlayer && x.Adult(w.Day)); void At() { q.In = -1; q.X = q.LastX = p.X + 5; q.Y = q.LastY = p.Y; q.Plan.Clear(); q.Pose = Pose.Stand; q.NextThink = w.Time + 9; q.Plan.Add(new PlanStep(Step.Wait) { Dur = 100, Pose = Pose.Stand }); } var i = (int)Knack.Stealth; w.Me.Drill[i] = 0; w.Ctl = new Controls { MX = 1, Crouch = true }; for (var k = 0; k < 60; k++) { At(); q.Dir = 0; Go(w, 1); w.Ctl = new Controls { MX = k % 20 < 10 ? 1 : -1, Crouch = true }; } var got = w.Me.Drill[i]; Say(got > 0.3f, $"creeping behind a back teaches {got:0.0} in six seconds"); for (var k = 0; k < 60; k++) { At(); q.Dir = MathF.PI; Go(w, 1); w.Ctl = new Controls { MX = k % 20 < 10 ? 1 : -1, Crouch = true }; } Say(w.Me.Drill[i] - got < 0.15f, "in front of their nose it does not"); }
    }
    static void Talk(string file)
    {
        float Won(int n) { var w = New(file); Set(w, Knack.Charisma, n); var l = w.People.Where(x => x.Alive && !x.IsPlayer && x.Adult(w.Day) && x.Gang < 0).Take(40).ToList(); foreach (var q in l) { w.Player.In = q.In; w.Player.X = q.X + 1; w.Player.Y = q.Y; w.Player.Level = q.Level; w.GridsForTest(); w.BeginTalk(q); foreach (var t in new[] { Topic.Greet, Topic.Self, Topic.Praise, Topic.News }) { if (w.Conv == null) break; w.Speak(t, null); } w.EndTalk(); } if (n == 0) Say(w.Me.Drill[(int)Knack.Charisma] + w.Me.Knack[(int)Knack.Charisma] > 0, $"talking to forty people makes charisma {w.Me.Knack[(int)Knack.Charisma]}, {w.Me.Drill[(int)Knack.Charisma]:0} towards the next"); return l.Average(q => q.LikeOf(0)); }
        var a = Won(0); var b = Won(8); Say(b > a * 1.3f, $"forty people end up liking you {a:0.000}, or {b:0.000} with charisma 8");
        int Yes(int n) { var w = New(file); Set(w, Knack.Charisma, n); var y = 0; foreach (var q in w.People.Where(x => x.Alive && !x.IsPlayer && x.Adult(w.Day) && x.Gang < 0 && !w.IsLaw(x)).Take(120).ToList()) { var r = q.With(0); r.Like = 0.4f; r.Trust = 0.3f; if (w.ThrowIn(q).yes) y++; foreach (var g in w.Hands()) { g.Gang = -1; } } return y; }
        var y0 = Yes(0); var y1 = Yes(8); Say(y1 > y0, $"of 120 acquaintances {y0} would ride with you, or {y1}");
    }
    static void Life(string file)
    {
        var w = New(file); Field(w); var p = w.Player; var i = (int)Knack.Health; Go(w, 2); w.Hurt(p, 40, -1, "was tested"); Say(w.Me.Drill[i] > 2, $"forty points of hurt teach {w.Me.Drill[i]:0.0}"); var d = w.Me.Drill[i]; p.Bleed = 0; p.Food = 1; p.Pose = Pose.Stand; Go(w, 4800); p.Food = 1; Say(p.Health > 60 && w.Me.Drill[i] > d, $"and getting over it {w.Me.Drill[i] - d:0.0} more by {p.Health:0} points"); Set(w, Knack.Health, 10); p.Health = 100; p.Food = 1; p.Warm = 1; for (var k = 0; k < 6; k++) { p.Food = 1; p.Warm = 1; p.Sick = 0; Go(w, 7200); } Say(p.Health > 150, $"at ten, health goes on up to {p.Health:0} of {w.Hale(p):0}"); w.Hurt(p, 110, -1, "was tested"); Say(p.Alive, "a wound that kills others does not kill you");
    }
    static void Sprint(string file)
    {
        foreach (var n in new[] { 0, 10 })
        {
            var w = New(file); Field(w); var p = w.Player; Set(w, Knack.Stamina, n); w.Live = false; var t = 0; float went = 0; for (; t < 1500 && !w.Blown; t++) { w.Ctl = new Controls { MX = t / 60 % 2 == 0 ? 1 : -1, Run = true }; var at = p.Pos; w.Tick(); w.Fx.Clear(); went += Vector2.Distance(at, p.Pos); } Say(MathF.Abs(t / 10f - Knacks.RunFor(n)) < Knacks.RunFor(n) * 0.2f, $"stamina {n}: runs {t / 10f:0} s, {went:0} m"); Say(!p.Running && w.Blown, "then has to walk"); var r = 0; for (; r < 600 && w.Blown; r++) { w.Ctl = new Controls(); w.Tick(); w.Fx.Clear(); } Console.WriteLine($"       can run again after {r / 10f:0.0} s"); if (n == 0) Say(w.Me.Drill[(int)Knack.Stamina] > 1, $"and that taught {w.Me.Drill[(int)Knack.Stamina]:0.0}");
        }
    }
    static void Old(string file)
    {
        var w = New(file); Say(w.Me.Knack?.Length == Knacks.N && w.Me.Spare == 7, "an old hand gets the seven steps too, to hand out in the journal"); Go(w, 50); Say(w.Player.Health <= 100, "and nothing else changed");
    }
}
