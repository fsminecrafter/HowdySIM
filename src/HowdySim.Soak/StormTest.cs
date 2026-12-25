using System.Numerics;
using HowdySim.Sim;

/// <summary>Puddles, mud, floods, hail, tornadoes and thirst: storm [years|puddle|mud|flood|hail|twister|heat|save] [save].</summary>
static class StormTest
{
    static int _bad; static void Say(bool ok, string s) { Console.WriteLine((ok ? "  ok   " : "  BAD  ") + s); if (!ok) _bad++; }
    static World New(string file, int seed = 1899) => file != null ? World.Unpack(File.ReadAllBytes(file)) : World.Create(seed, "Cole", "Harlan", false);
    static void Books(World w, string when) { var f = new List<string>(); w.Settle(); var t = w.TotalGoods(); for (var i = 0; i < Goods.N; i++) if (t[i] != w.Ledger.Expected(i)) f.Add($"{(G)i} {t[i]} for {w.Ledger.Expected(i)}"); if (w.TotalMoney() != w.Ledger.ExpectedMoney) f.Add($"money {w.TotalMoney()} for {w.Ledger.ExpectedMoney}"); Say(f.Count == 0, f.Count == 0 ? $"money and goods add up {when}" : $"{when}: " + string.Join(", ", f.Take(6))); }
    static void Go(World w, int ticks, Func<bool> until = null) { w.Live = false; for (var i = 0; i < ticks && until?.Invoke() != true; i++) { w.Tick(); w.Fx.Clear(); w.Toasts.Clear(); var me = w.Player; me.Food = me.Rest = me.Warm = 1; } }
    static void Month(World w, int m, int hour) { while (Cal.Month(w.Day) != m) w.Time += 1440; w.Time = Math.Floor(w.Time / 1440) * 1440 + hour * 60; }
    static void Calm(World w) { var k = w.Sky; k.Rain = k.Storm = k.Fog = k.Dust = 0; k.Cloud = 0.2f; k.Pressure = 0.7f; k.Humid = 0.3f; }

    public static int Run(string[] a)
    {
        var what = a.Length > 0 ? a[0] : "all"; var file = a.Skip(1).FirstOrDefault(File.Exists); foreach (var (n, f) in new (string, Action<string>)[] { ("years", Years), ("puddle", Puddle), ("mud", Mud), ("flood", Flood), ("hail", Hail), ("twister", Twister), ("heat", Heat), ("save", Save) }) if (what == n || what == "all") { Console.WriteLine(n); f(file); }
        Console.WriteLine(_bad == 0 ? "storm: all ok" : $"storm: {_bad} BAD"); return _bad == 0 ? 0 : 1;
    }

    /// <summary>How often a year has high water, hail and tornadoes, and how long puddles stand.</summary>
    static void Years(string file)
    {
        var seeds = new[] { 1899, 7, 42 }; var gate = new object(); float floods = 0, hails = 0, twisters = 0, years = 0, stood = 0, high = 0, hours = 0; Parallel.ForEach(seeds, seed =>
        {
            var w = New(null, seed); int fl = 0, ha = 0, tw = 0, st = 0, hi = 0, n = 0; var was = false; double hail = -1; var y = 5; foreach (var _ in w.HoursForTest(24 * Cal.DaysPerYear * y))
            {
                n++; if (w.Sky.InFlood && !was) fl++; was = w.Sky.InFlood; if (w.Sky.HailUntil > hail) { if (hail > 0 || w.Sky.HailUntil > 0) ha++; hail = w.Sky.HailUntil; } if (w.Twisters.Count > 0) { tw++; w.Twisters.Clear(); } if (w._beltPool.Average() > 0.15f) st++; if (w.Swell > 0.15f) hi++;
            }
            lock (gate) { floods += fl; hails += ha; twisters += tw; years += y; stood += st; high += hi; hours += n; Console.WriteLine($"    land {seed}, {y} years: {fl} floods, {ha} hailstorms, {tw} tornadoes, puddles {st * 100f / n:0} % and high water {hi * 100f / n:0.0} % of the time"); }
        });
        Say(floods / years is > 0.4f and < 7, $"{floods / years:0.0} floods a year"); Say(hails / years is > 0.3f and < 8, $"{hails / years:0.0} hailstorms a year"); Say(twisters / years is > 0.1f and < 3, $"{twisters / years:0.0} tornadoes a year"); Say(stood / hours is > 0.05f and < 0.5f, $"puddles stand {stood * 100 / hours:0} % of the time"); Say(high / hours < 0.15f, $"rivers high {high * 100 / hours:0.0} % of the time");
    }

    static void Puddle(string file)
    {
        var w = New(file); Month(w, 5, 9); Calm(w); w.Drench(0); var t = w.Towns[0]; Say(w.PoolAt(t.CX, t.CY) == 0, "dry to begin with"); w.Sky.Rain = 0.8f; w.Sky.Cloud = 1; w.Sky.Humid = 0.9f; w.Sky.Pressure = 0.2f; var h = 0; float top = 0; foreach (var _ in w.HoursForTest(8)) { h++; w.Sky.Rain = 0.8f; w.Sky.Temp = 16; top = Math.Max(top, w.PoolAt(t.CX, t.CY)); }
        Say(top > 0.35f, $"eight hours of rain leave {top:0.00} standing in {t.Name}"); var dry = 0; foreach (var _ in w.HoursForTest(96)) { dry++; Calm(w); w.Sky.Temp = 22; if (w.PoolAt(t.CX, t.CY) < 0.02f) break; } Say(dry is > 3 and < 60, $"and fair weather takes {dry} hours to dry them");
        Month(w, 0, 1); w.Sky.Temp = -12; w.Drench(0.6f); foreach (var _ in w.HoursForTest(12)) { Calm(w); w.Sky.Temp = -8; } Say(w.PoolAt(t.CX, t.CY) > 0.5f, "frost keeps them as they are");
    }

    static void Mud(string file)
    {
        var w = New(file); Month(w, 5, 12); Calm(w); w.Sky.Temp = 18; var p = w.Player; p.In = -1; Vector2? dirt = null, stone = null; foreach (var (i, q) in w.Cells()) { if (q.Block != 0) continue; var at = new Vector2(World.Xo(i) + 0.5f, World.Yo(i) + 0.5f); if (dirt == null && q.Paving == (byte)Pave.Dirt) dirt = at; if (stone == null && q.Paving is (byte)Pave.Cobble or (byte)Pave.Flag) stone = at; if (dirt != null && stone != null) break; }
        float Speed(Vector2? at, float pool) { w.Drench(pool); p.X = at.Value.X; p.Y = at.Value.Y; return w.SpeedOf(p, false); }
        if (dirt == null) { Say(false, "no dirt road"); return; } float a = Speed(dirt, 0), b = Speed(dirt, 0.8f); Say(b < a * 0.9f, $"on foot {a:0.00} on a dry dirt road, {b:0.00} in mud"); if (stone != null) { float c = Speed(stone, 0), d = Speed(stone, 0.8f); Say(MathF.Abs(c - d) < 0.001f, $"a paved street stays as fast ({c:0.00})"); }
        var v = w.Vehicles.First(x => !x.Gone && x.Kind != VehicleKind.Automobile); p.Driving = v.Id; float e = Speed(dirt, 0), f = Speed(dirt, 0.8f); p.Driving = -1; Say(f < e * 0.75f, $"a wagon {e:0.00} dry and {f:0.00} in mud"); w.Sky.Temp = -10; Say(w.MudAt(dirt.Value.X, dirt.Value.Y) == 0, "frozen mud carries");
    }

    static void Flood(string file)
    {
        var w = New(file); Month(w, 4, 12); var low = 0; var fields = 0; var ways = 0; var lowest = 99f; foreach (var b in w.Buildings) { lowest = Math.Min(lowest, b.Z); if (b.Z + 0.1f < World.WaterZ + 0.75f) low++; } w.Sky.River = 1; foreach (var f in w.Fields) if (w.FloodAt(f.X0 + f.NX, f.Y0 + f.NY) > 0.05f) fields++; long cells = 0, all = 0; foreach (var (i, q) in w.Cells()) { all++; if (q.WaterD == 0 && w.FloodAt(World.Xo(i) + 0.5f, World.Yo(i) + 0.5f) > 0.02f) { cells++; if (q.Paving != 0) ways++; } }
        Say(w.Swell is > 0.7f and < 0.8f && w.RiverZ < World.BridgeZ - 0.03f, $"high water stands {w.Swell:0.00} m above the usual and stays under the bridges"); Say(cells > 200, $"{cells} of {all} square metres of dry land under water, {ways} of them road; {fields} fields"); Say(low == 0, $"no house stands in it (the lowest floor is at {lowest:0.00}, the water at {w.RiverZ:0.00}, {low} below)");
        w.Sky.River = 0; var h = 0; foreach (var _ in w.HoursForTest(80)) { h++; w.Sky.Rain = 0.75f; w.Sky.Temp = 14; if (w.Sky.InFlood) break; } Say(w.Sky.InFlood && h > 10, $"it takes {h} hours of heavy rain"); var d = 0; foreach (var _ in w.HoursForTest(24 * 12)) { d++; Calm(w); w.Sky.Temp = 18; if (w.Swell < 0.02f) break; } Say(d is > 12 and < 24 * 8, $"and {d} fair hours until the rivers are back in their beds"); Say(w.Events.Any(e => e.Kind == Ev.Flood), w.Events.LastOrDefault(e => e.Kind == Ev.Flood)?.Text ?? "nobody wrote about it");
        w.Sky.River = 1; Go(w, 3000, () => { w.Sky.River = 1; return false; }); Books(w, "after five hours of high water");
    }

    static void Hail(string file)
    {
        var w = New(file); Month(w, 6, 14); Calm(w); foreach (var f in w.Fields) { if (f.Crop == Crop.None) f.Crop = Crop.Wheat; for (var i = 0; i < f.N; i++) if (f.State[i] == 0) { f.State[i] = 1; f.Growth[i] = 0.5f; f.Health[i] = 1; } } var sown = w.Fields.Sum(f => f.State.Count(s => s == 1)); var panes = w.Buildings.Sum(b => b.Harm?.Panes.Count ?? 0); var dead = w.People.Count(p => p.Dead); w.Sky.Rain = 0.9f; w.Sky.Storm = 1; w.Sky.Cloud = 1; var outside = w.People.Count(p => p.Alive && p.In < 0); w.Hail(15); var least = outside; Go(w, 240, () => { w.Sky.Rain = 0.9f; least = Math.Min(least, w.People.Count(p => p.Alive && p.In < 0)); return false; });
        var left = w.Fields.Sum(f => f.State.Count(s => s == 1)); Say(left < sown * 0.97f && left > sown * 0.2f, $"{(sown - left) * 100f / Math.Max(1, sown):0} % of the crop beaten down"); Say(w.Buildings.Sum(b => b.Harm?.Panes.Count ?? 0) > panes, $"{w.Buildings.Sum(b => b.Harm?.Panes.Count ?? 0) - panes} windows cracked"); Say(least < outside * 0.8f, $"{outside} people out of doors before, {least} during"); Say(w.People.Count(p => p.Dead) - dead <= 1, "nobody dies of hail"); Say(!w.Hailing, "and it stops"); Say(w.Events.Any(e => e.Kind == Ev.Hail), w.Events.LastOrDefault(e => e.Kind == Ev.Hail)?.Text ?? "not in the news"); Books(w, "after the hail");
    }

    static void Twister(string file)
    {
        var struck = 0; // a funnel wanders, so it may pass a house by
        foreach (var seed in new[] { 1899, 7, 42 })
        {
            var w = New(file, seed); Month(w, 5, 15); Calm(w); var farm = w.Buildings.Where(b => b.Kind == BKind.Farm && b.Done && !b.Ruined && w.Towns.All(t => Vector2.Distance(new(t.CX, t.CY), b.Center) > t.Zone + 60)).OrderBy(b => b.Id).FirstOrDefault() ?? w.Buildings.First(b => b.Kind == BKind.Farm); w.Player.X = farm.Center.X - 300; w.Player.In = -1; var at = farm.Center + new Vector2(-40, 0); var alive = w.People.Count(p => p.Alive); var trees = w.Trees.Count(t => t.Down); var q = w.Touchdown(at, 0, 40); q.From -= 20; w.Sky.WindX = 6; w.Sky.WindY = 0; var ran = 0; Go(w, 460, () => { ran = Math.Max(ran, w.People.Count(p => p.Alive && p.Doing is "running from the tornado" or "running for cover")); return false; });
            struck += q.Houses; Say(q.Houses + q.Farms + q.Trees > 0 && ran > 10, $"land {seed}: {q.Houses} buildings struck, {q.Farms} farms' crops, {q.Trees} trees down, {ran} people ran, {alive - w.People.Count(p => p.Alive)} dead"); Say(w.Twisters.Count == 0, "it blows itself out"); Say(w.Events.Any(e => e.Kind == Ev.Tornado), w.Events.LastOrDefault(e => e.Kind == Ev.Tornado)?.Text ?? "not in the news"); Go(w, 14400); Books(w, "a day later");
        }
        Say(struck > 1, $"{struck} buildings struck in all");
        var x = New(file); Month(x, 5, 15); x.Sky.Storm = 1; int down = 0, near = 0; for (var i = 0; i < 3000; i++) { x.Sky.Storm = 1; x.LastTwister = -99; x.MaybeForTest(); if (x.Twisters.Count == 0) continue; down++; var y = x.Twisters[0]; for (var s = 0; s < 1000; s += 50) { var c = y.Pos + new Vector2(MathF.Cos(y.Dir), MathF.Sin(y.Dir)) * s; if (x.Towns.Any(t => Vector2.Distance(new(t.CX, t.CY), c) < t.Zone + 40)) { near++; break; } } x.Twisters.Clear(); } Console.WriteLine($"    {down} touched down by themselves, {near} of them on the way to a town"); Say(near <= down / 20, "they keep to the open country");
    }

    static void Heat(string file)
    {
        var w = New(file); Month(w, 6, 12); Calm(w); w.Sky.Temp = 38; w.Sky.Cloud = 0; var me = w.Player; me.In = -1; var worst = 0f; var dead = w.People.Count(p => p.Dead); var parched = 0; var idle = 0; long n = 0, dry = 0; Go(w, 3600, () => { idle = Math.Max(idle, w.People.Count(p => p.Doing == "waiting out the heat")); Calm(w); w.Sky.Cloud = 0; w.Sky.Temp = 38; worst = Math.Max(worst, w.People.Where(p => p.Alive && !p.IsPlayer).Max(p => p.Dry)); foreach (var p in w.People) if (p.Alive && !p.IsPlayer) { n++; if (p.Dry > 0.8f) dry++; } return false; });
        Say(idle > 2, $"{idle} field hands and builders sat out the worst of it indoors"); parched = w.People.Count(p => p.Dead && p.Cause == "died of thirst"); Say(me.Dry > 0.3f, $"six hours in 38 degrees leave you at {me.Dry:0.00}"); Say(parched == 0 && dry * 100 < n * 3, $"the townspeople look after themselves: {dry * 100f / n:0.0} % of the time very thirsty, worst {worst:0.00}, {parched} dead of it"); if (w.WaterBy(me.Pos, 5000) is { } at) { me.X = at.X + 1; me.Y = at.Y; w.Tick(); var o = w.Options().Find(q => q.Act == Act.Drink); Say(o.Act == Act.Drink, "there is a drink to be had at the water"); if (o.Act == Act.Drink) { w.Perform(o); Say(me.Dry == 0, "and it helps"); } } Books(w, "after the heat");
    }

    static void Save(string file)
    {
        foreach (var k in new[] { 0, 6000 }) // a new world, and one some hours old: what is written down must say the same after it has been opened
        {
            var a = New(file); for (var i = 0; i < k; i++) a.Tick(); a.Settle(); a._belt[30].Moist = 0.77f; if (k > 0) a = World.Unpack(a.Pack()); /* the first opening tidies up */ var b = World.Unpack(a.Pack()); a.Pack(); Say(b._belt[30].Moist == 0.77f, "the country nobody has seen keeps its weather"); b.Pack(); var p = a.Plainly(); var q = b.Plainly(); var at = p.AsSpan().CommonPrefixLength(q); string Bit(byte[] x) => System.Text.Encoding.UTF8.GetString(x, Math.Max(0, at - 100), Math.Min(x.Length - Math.Max(0, at - 100), 170)); Say(p.AsSpan().SequenceEqual(q), p.AsSpan().SequenceEqual(q) ? $"after {k / 10} minutes a saved world reads the same" : $"after {k / 10} minutes a saved world reads differently at {at} of {p.Length}\n      was {Bit(p)}\n      now {Bit(q)}");
        }
        var w = New(file); w.Drench(0.42f); w.Sky.River = 0.8f; w.Sky.InFlood = true; w.Touchdown(new(400, 400), 1, 60); w.Player.Dry = 0.3f; var x = World.Unpack(w.Pack()); var t = x.Towns[0]; Say(MathF.Abs(x.PoolAt(t.CX, t.CY) - 0.42f) < 0.01f && MathF.Abs(x._beltPool[30] - 0.42f) < 0.001f, $"puddles are kept ({x.PoolAt(t.CX, t.CY):0.00})"); Say(x.Sky.River == 0.8f && x.Sky.InFlood && x.Twisters.Count == 1 && x.Player.Dry == 0.3f, "and so are high water, the tornado and thirst"); Go(x, 600); Books(x, "after loading");
    }
}
