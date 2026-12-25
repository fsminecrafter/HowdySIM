using System.Numerics;
using HowdySim.Sim;

/// <summary>Gas lamps, poles, wires and the dynamo: power [gas|grow DAYS OUT|line|cut|wreck|pull|bill|shine|old] [seed] [save].</summary>
static class PowerTest
{
    static int _bad; static void Say(bool ok, string s) { Console.WriteLine((ok ? "  ok   " : "  BAD  ") + s); if (!ok) _bad++; }
    static int _seed = 1899, _days = 18; static string _file, _out;
    static World New() { var w = _file != null ? World.Unpack(File.ReadAllBytes(_file)) : World.Create(_seed, "Cole", "Harlan", false); w.Live = false; return w; }
    static void Go(World w, int ticks, Action each = null) { for (var i = 0; i < ticks; i++) { w.Player.Food = w.Player.Rest = 1; w.Tick(); w.Fx.Clear(); each?.Invoke(); } }
    static void Until(World w, float hour, Action each = null) { do Go(w, 50, each); while (MathF.Abs(w.Hour - hour) > 0.1f); }
    static bool Books(World w) { var bad = 0; w.Settle(); var goods = w.TotalGoods(); for (var g = 0; g < Goods.N; g++) if (goods[g] != w.Ledger.Expected(g)) { bad++; Console.WriteLine($"         {Goods.Name((G)g)} {goods[g]} instead of {w.Ledger.Expected(g)}"); } if (w.TotalMoney() != w.Ledger.ExpectedMoney) { bad++; Console.WriteLine($"         money off by {w.TotalMoney() - w.Ledger.ExpectedMoney}"); } return bad == 0; }
    static int GasN(Town t) => Enumerable.Range(0, t.LampX.Count).Count(i => World.Gas(t, i));
    static int Lit(World w, Town t) => Enumerable.Range(0, t.LampX.Count).Count(i => w.Burning(t, i));
    static int On(World w, Town t) => w.Buildings.Count(b => b.Town == t.Id && b.Hook != -1); static int Bright(World w, Town t) => w.Buildings.Count(b => b.Town == t.Id && b.Bright && b.Lit);
    static string State(World w, Town t) { var p = w.Plant(t); return $"{t.LampX.Count} street lamps ({GasN(t)} gas), {t.Poles.Count} poles, {On(w, t)} places wired{(p == null ? "" : $", power house: till {Goods.Money(p.Biz.Till)}, {p.Stock[(int)G.Coal]} coal, {p.Stock[(int)G.Log]} logs, {p.Stock[(int)G.Wire]} wire, {p.Stock[(int)G.Bulb]} bulbs, hands {p.Biz.Slots.Count(s => w.P(s.Worker) is { Alive: true })}/{p.Biz.Slots.Count}")}, town {Goods.Money(t.Treasury)}"; }

    public static int Run(string[] a)
    {
        var what = a.Length > 0 ? a[0] : "all"; foreach (var x in a.Skip(1)) if (int.TryParse(x, out var n)) { if (n > 60) _seed = n; else _days = n; } else if (File.Exists(x) && _file == null) _file = x; else _out = x;
        foreach (var (n, f) in new (string, Action)[] { ("gas", GasLight), ("grow", Grow), ("line", Line), ("cut", Cut), ("wreck", Wreck), ("pull", Pull), ("bill", Bill), ("shine", Shine), ("old", Old), ("rain", Rains) }) if (what == n || what == "all") { Console.WriteLine($"-- {n}"); f(); }
        Console.WriteLine(_bad == 0 ? "all well" : $"{_bad} wrong"); return _bad;
    }

    /// <summary>A new world has gas lamps in the city, and somebody walks round to light them.</summary>
    static void GasLight()
    {
        var w = New(); var t = w.Towns[0]; Console.WriteLine($"       {t.Name}: {State(w, t)}"); Say(w.Plant(t) == null && t.LampX.Count >= 8 && GasN(t) == t.LampX.Count, "the city begins with gas lamps and no power house"); Say(Lit(w, t) == 0, "none of them burns by day");
        var first = -1f; var last = -1f; Until(w, 22, () => { var n = Lit(w, t); if (n > 0 && first < 0) first = w.Hour; if (n >= t.LampX.Count - 1 && last < 0) last = w.Hour; }); Say(first > 16 && first < 20, $"the first is lit at {first:0.0}"); Say(last > 0, $"all are lit by {last:0.0}"); Say(w.Ledger.Used[(int)G.Kerosene] > 0, "and kerosene has gone into them");
        var q = new Vector2(t.LampX[0], t.LampY[0]); Until(w, 8); Say(Lit(w, t) == 0, "in the morning they are out"); Say(Books(w), "the books balance");
    }

    /// <summary>A town that comes into money builds a power house, and then the wires go out.</summary>
    static void Grow()
    {
        var w = New(); var t = w.Towns[0]; var built = w.Plant(t) != null ? 0 : -1; var pole = -1; var wired = -1; var lamp = -1; var turned = -1; var d0 = w.Day;
        for (var d = 0; d < _days; d++) { Go(w, 14400, () => { if (built < 0 && w.Plant(t) != null) built = w.Day - d0; if (pole < 0 && t.Poles.Count > 0) pole = w.Day - d0; if (wired < 0 && On(w, t) > 0) wired = w.Day - d0; if (lamp < 0 && t.Changed) lamp = w.Day - d0; if (turned < 0 && t.PowerOn) turned = w.Day - d0; }); var pr = w.Projects.FirstOrDefault(p => !p.Done && w.B(p.Building).Kind == BKind.Power); Console.WriteLine($"       day {w.Day}: {State(w, t)}{(pr != null ? $"; building {pr.Progress * 100:0}%, dynamo {pr.Used[(int)G.Dynamo]}/{pr.Need[(int)G.Dynamo]}" : "")}"); }
        Say(built >= 0, $"the power house stands after {built} days"); Say(pole >= 0, $"the first pole after {pole}"); Say(lamp >= 0, $"the first electric street lamp after {lamp}"); Say(wired >= 0, $"the first place with electric light after {wired}"); Say(turned >= 0, $"the dynamo turns after {turned}"); Say(Books(w), "the books balance"); if (_out != null) { File.WriteAllBytes(_out, w.Pack()); Console.WriteLine("       saved"); }
    }

    static World Lively(out Town t, out Building p) { if (_file == null) throw new Exception("needs a save with a power house"); var w = New(); t = w.Towns[0]; p = w.Plant(t); Console.WriteLine($"       {State(w, t)}"); return w; }
    static void Coal(World w, Building p, int n) { var c = Math.Max(0, n - p.Stock[(int)G.Coal]); p.Stock[(int)G.Coal] += c; w.Ledger.Made[(int)G.Coal] += c; }
    static void Evening(World w, Building p, float h = 21) { Until(w, 16.5f); Coal(w, p, 60); Until(w, h); }

    static void Hands(World w, Building p) { foreach (var s in p.Biz.Slots) { var q = w.P(s.Worker); Console.WriteLine(q == null ? $"       {s.Trade}: nobody" : $"       {s.Trade}: {q.Name}, {(q.Alive ? "" : "dead, ")}{(q.In == p.Id ? "here" : q.In >= 0 ? "in " + w.B(q.In).Spec.Name : $"out, {Vector2.Distance(q.Pos, p.Center):0} metres off")}, {q.Doing}, plan {string.Join(" ", q.Plan.Take(4).Select(x => x.K))}, home {(w.B(q.Home) is { } h ? $"{Vector2.Distance(h.Center, p.Center):0} metres" : "none")}, wage {Goods.Money(s.Wage)}"); } }
    /// <summary>The line itself: every pole hangs from another, none stands in the way, and nobody is wired without one.</summary>
    static void Line()
    {
        var w = Lively(out var t, out var p); var bad = 0; var far = 0f; for (var i = 0; i < t.Poles.Count; i++) { var q = t.Poles[i]; if (q.From >= i) bad++; var a = q.From < 0 ? World.RootOf(p) : t.Poles[q.From].At; far = MathF.Max(far, Vector2.Distance(a, q.At)); } Say(bad == 0 && far < 36, $"{t.Poles.Count} poles, the longest span {far:0} metres");
        var inside = t.Poles.Count(q => w.BuildingAt(q.X, q.Y) != null); var door = t.Poles.Count(q => w.Buildings.Exists(b => !b.Ruined && Vector2.Distance(b.DoorOut, q.At) < 1.2f)); Say(inside == 0 && door == 0, $"{inside} inside a house, {door} before a door"); var loose = w.Buildings.Count(b => b.Hook >= t.Poles.Count && b.Town == t.Id); Say(loose == 0, "every wired place hangs on a pole that is there");
        var kinds = string.Join(", ", w.Buildings.Where(b => b.Town == t.Id && b.Hook != -1).Select(b => b.Spec.Name.ToLowerInvariant())); Console.WriteLine($"       with light: {kinds}"); var c = World.Unpack(w.Pack()); Say(c.Towns[0].Poles.Count == t.Poles.Count && On(c, c.Towns[0]) == On(w, t) && GasN(c.Towns[0]) == GasN(t), "poles, wires and lamps survive saving");
    }

    /// <summary>In the evening the current comes on, and the houses on the wires use no oil.</summary>
    static void Shine()
    {
        var w = Lively(out var t, out var p); Evening(w, p); Say(t.PowerOn, "the current is on at nine"); var elec = t.LampX.Count - GasN(t); var burn = Enumerable.Range(0, t.LampX.Count).Count(i => !World.Gas(t, i) && w.Burning(t, i)); Say(elec == 0 || burn > 0, $"{burn} of {elec} electric street lamps burn"); Say(Bright(w, t) > 0, $"{Bright(w, t)} places have bulbs burning"); var one = w.Buildings.Find(b => b.Town == t.Id && b.Bright && b.Lit); if (one != null) { var oil = one.Oil; Go(w, 600); Say(one.Oil >= oil, "and no oil goes"); } Coal(w, p, 60); Until(w, 9); Say(!t.PowerOn, "by day it is off"); Say(Books(w), "the books balance");
    }

    /// <summary>A pole falls: whoever hangs behind it sits in the dark until the lineman has been.</summary>
    static void Cut()
    {
        var w = Lively(out var t, out var p); Evening(w, p); var i = Enumerable.Range(0, t.Poles.Count).OrderByDescending(k => w.Buildings.Count(b => b.Town == t.Id && b.Bright && Behind(t, b.Hook, k))).First(); var before = Bright(w, t); var behind = w.Buildings.Count(b => b.Town == t.Id && b.Bright && b.Lit && Behind(t, b.Hook, i)); var q = t.Poles[i]; w.Explode(new Vector3(q.X + 0.8f, q.Y, w.HeightAt(q.X, q.Y) + 0.2f), -1, 0, 1, 0);
        Say(q.Down, "the blast brings the pole down"); Say(Bright(w, t) <= before - behind, $"{before} lit before, {Bright(w, t)} after, {behind} hung behind it"); Say(!w.Buildings.Exists(b => b.Town == t.Id && Behind(t, b.Hook, i) && w.Current(b)), "nobody behind it has current"); var days = 0; while (q.Down && days < 6) { var d0 = w.Day; if (days > 0) while (w.Day == d0) Go(w, 50); Until(w, 16); Coal(w, p, 60); days++; if (q.Down) { Console.WriteLine($"       {State(w, t)}, rain {w.Sky.Rain:0.0}, wind {w.Sky.Wind:0.0}"); Hands(w, p); } } Say(!q.Down, $"it stands again after {days} days"); Go(w, 800); Say(Books(w), "the books balance");
    }
    static bool Behind(Town t, int hook, int pole) { for (var n = 0; hook >= 0 && n < 200; n++) { if (hook == pole) return true; hook = t.Poles[hook].From; } return false; }

    /// <summary>Dynamite under the dynamo.</summary>
    static void Wreck()
    {
        var w = Lively(out var t, out var p); Evening(w, p); var before = Bright(w, t); var i = w.DynamoOf(p); var it = w.PlanOf(p).Items[i]; var at = p.ToWorld(it.U + 0.6f, it.V); Say(t.PowerOn && before > 0, $"{before} places lit"); w.Explode(new Vector3(at.X, at.Y, p.Z + 0.5f), p.Id, 0, 1, 0);
        Say(World.InBits(p, i) || p.Ruined, "a stick beside it wrecks the dynamo"); Say(!t.PowerOn && Bright(w, t) == 0, "and the whole town is dark"); Say(Enumerable.Range(0, t.LampX.Count).All(k => World.Gas(t, k) || !w.Burning(t, k)), "electric street lamps too"); Say(w.Events.TakeLast(20).Any(e => e.Kind == Ev.Blackout), "it is the talk of the town: " + w.Events.Last(e => e.Kind == Ev.Blackout).Text);
        Go(w, 1500); var oil = w.Buildings.Count(b => b.Town == t.Id && b.Hook != -1 && b.Lit); Say(oil > 0, $"{oil} of them have lit the old oil lamps"); var days = 0; while (days < _days && (World.InBits(p, w.DynamoOf(p)) || p.Ruined)) { Go(w, 14400); days++; } Say(!World.InBits(p, w.DynamoOf(p)) && !p.Ruined, $"a new dynamo is in after {days} days ({w.Ledger.Made[(int)G.Dynamo]} wound, {w.Ledger.Imported[(int)G.Dynamo]} by rail)"); Say(Books(w), "the books balance");
    }

    /// <summary>The main switch: the player walks in and throws it.</summary>
    static void Pull()
    {
        var w = Lively(out var t, out var p); Evening(w, p, 23); Go(w, 1000); /* a night to get used to the hours */ Evening(w, p, 22.5f); var i = w.DynamoOf(p); var it = w.PlanOf(p).Items[w.PieceOf(p, Furn.Board)]; var me = w.Player; me.In = p.Id; me.Level = 0; var at = p.ToWorld(it.U + 0.8f, it.V - 1.2f); me.X = at.X; me.Y = at.Y; var o = w.Options().FirstOrDefault(x => x.Act == Act.Switch); Say(o.Label != null, $"offered: {o.Label}"); var said = w.Perform(o); Say(!t.PowerOn && Bright(w, t) == 0, "the town goes dark"); Say(t.Pulled, "and stays so for now"); Until(w, 16.8f); Coal(w, p, 60); Until(w, 20.5f); Say(!t.Pulled && t.PowerOn, "the engineer has found it by the next evening"); me.In = -1; me.X = p.Center.X + 60; me.Y = p.Center.Y; t.Pulled = true; t.PulledAt = (int)w.Hour; t.PowerOn = false; var min = 0; while (t.Pulled && min < 200) { Go(w, 10); min++; } Say(!t.Pulled && t.PowerOn, $"found open on his shift, he closes it after {min} minutes"); Go(w, 600); Say(Books(w), "the books balance");
    }

    /// <summary>The player asks for light at a place of their own, pays for it, and is cut off when the bill goes unpaid.</summary>
    static void Bill()
    {
        var w = Lively(out var t, out var p); var b = w.Buildings.Where(x => x.Town == t.Id && x.Hook == -1 && x.Done && !x.Ruined && x.Biz == null && x.Kind is BKind.House or BKind.TallHouse or BKind.Cabin && x.Town == t.Id && Vector2.Distance(x.Center, new(t.CX, t.CY)) < t.Zone).OrderBy(x => Vector2.Distance(x.Center, p.Center)).First(); b.Owner = 0; w.Player.Money += 100000; w.Ledger.MoneyIn += 100000; var c = w.HookCost(b); var o = new Option(Act.Current, "", b.Id, 0, 0); w.Perform(o); Say(b.Asked, $"asked for at {b.Spec.Name.ToLowerInvariant()}, {Goods.Money(c)}"); var had = w.Player.Money; var days = 0; while (b.Hook == -1 && days < 8) { Go(w, 14400); days++; } Say(b.Hook != -1, $"it has light after {days} days"); Say(w.Player.Money < had - c / 2, $"and {Goods.Money(had - w.Player.Money)} less in the purse"); for (var i = 0; i < 5 * 24; i++) { w.Ledger.MoneyOut += w.Player.Money; w.Player.Money = 0; Go(w, 600); } /* whatever rent comes in is gone again within the hour */ Say(b.Hook == -1, "five days without paying, and it is cut off"); Say(Books(w), "the books balance");
    }

    /// <summary>How the weather goes, four times a day.</summary>
    static void Rains()
    {
        var w = New(); var wet = 0; var run = 0; var most = 0; var n = 0; for (var d = 0; d < _days; d++) { var s = ""; for (var k = 0; k < 4; k++) { Go(w, 3600); s += $"  p{w.Sky.Pressure:0.00} h{w.Sky.Humid:0.00} r{w.Sky.Rain:0.0}"; n++; if (w.Sky.Rain > 0.4f) { wet++; most = Math.Max(most, ++run); } else run = 0; } Console.WriteLine($"       day {w.Day}{s}"); } Say(most < 10, $"heavy rain {wet * 100 / n}% of the time, the longest spell {most * 6} hours");
    }

    /// <summary>A save from before there were poles.</summary>
    static void Old()
    {
        var w = New(); foreach (var t in w.Towns) if (w.Plant(t) != null) { Console.WriteLine($"       {t.Name}: {State(w, t)}"); Say(t.Poles.Count > 0 && On(w, t) > 0, "the lines are up"); var dark = Enumerable.Range(0, t.LampX.Count).Count(i => !World.Gas(t, i) && !t.Poles.Exists(q => Vector2.Distance(q.At, new(t.LampX[i], t.LampY[i])) < 28)); Say(dark == 0, $"{dark} electric street lamps out of reach, {GasN(t)} left on gas"); foreach (var i in Enumerable.Range(0, t.LampX.Count).Where(i => World.Gas(t, i))) { var q = t.Poles.OrderBy(q => Vector2.Distance(q.At, new(t.LampX[i], t.LampY[i]))).First(); Console.WriteLine($"       lamp {i} at {t.LampX[i]:0} {t.LampY[i]:0}, nearest pole {q.X:0} {q.Y:0}, square {t.CX} {t.CY}"); } } Say(Books(w), "the books balance"); Go(w, 14400); Say(Books(w), "and a day later too");
    }
}
