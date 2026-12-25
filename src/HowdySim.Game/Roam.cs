using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>
/// A restless pair of hands for hunting mistakes: presses keys, clicks what can be clicked on whatever page is open, types
/// nonsense into every field, and wanders in and out of houses. Nothing it presses can reach outside the game: no sign-in,
/// no browser, no writer, no full screen, and it only runs where HOWDYSIM_HOME points at a folder of its own.
/// </summary>
public sealed partial class App
{
    bool _dry; // no page may start anything outside the game
    static readonly ImGuiKey[] Pressed = [ImGuiKey.E, ImGuiKey.E, ImGuiKey.E, ImGuiKey.E, ImGuiKey.R, ImGuiKey.M, ImGuiKey.J, ImGuiKey.I, ImGuiKey.B, ImGuiKey.N, ImGuiKey.H, ImGuiKey.G, ImGuiKey.C, ImGuiKey.X, ImGuiKey.Z, ImGuiKey.Q, ImGuiKey.F1, ImGuiKey.Escape, ImGuiKey.Escape, ImGuiKey.Escape, ImGuiKey.Space, ImGuiKey.Enter, ImGuiKey.Comma, ImGuiKey.Period, ImGuiKey.UpArrow, ImGuiKey.DownArrow, ImGuiKey.LeftArrow, ImGuiKey.RightArrow, ImGuiKey.Backspace, ImGuiKey.Delete, ImGuiKey.F, ImGuiKey.T, ImGuiKey.K, ImGuiKey.L, ImGuiKey.P, ImGuiKey.O, ImGuiKey.U, ImGuiKey.V, ImGuiKey.Y];
    static readonly ImGuiKey[] Digits = [ImGuiKey._1, ImGuiKey._2, ImGuiKey._3, ImGuiKey._4, ImGuiKey._5, ImGuiKey._6, ImGuiKey._7, ImGuiKey._8, ImGuiKey._9, ImGuiKey._0];

    /// <summary>roam FRAMES SEED [quiet]: lets the hands loose and tells what went wrong, which pages they saw and how long the slowest pictures took.</summary>
    void Roam(int frames, int seed)
    {
        if (Environment.GetEnvironmentVariable("HOWDYSIM_HOME") is not { Length: > 0 }) { Console.WriteLine("  roam only runs with HOWDYSIM_HOME set, so that it cannot touch anybody's saves"); return; }
        _dry = true; _pen?.Dispose(); Pen(); _ui = true; if (At == Stage.Splash) At = Stage.Play; Speed = 1; var r = new Random(seed); var io = ImGui.GetIO(); var trail = new Queue<string>(); var faults = new Dictionary<string, int>(); var pages = new SortedDictionary<string, int>(); var slow = new List<(double ms, string why)>(); var held = new Dictionary<ImGuiKey, int>(); var clock = System.Diagnostics.Stopwatch.StartNew(); int clicks = 0, typed = 0, deaths = 0, quits = 0, errors = 0; var down = -1;
        void Did(string s) { trail.Enqueue(s); while (trail.Count > 14) trail.Dequeue(); }
        void Fault(string key, string more) { faults[key] = faults.GetValueOrDefault(key) + 1; if (faults[key] > 1 || faults.Count > 25) return; Console.WriteLine($"  BAD: {key}\n{more}\n    after: {string.Join("; ", trail)}\n    {At}, page {Page}, tab {_tab}, talk {W?.Conv != null}, in {W?.Player.In}, day {W?.Day}"); }
        void Tap(ImGuiKey k, int n = 2) { if (!held.ContainsKey(k)) io.AddKeyEvent(k, true); held[k] = n; }
        for (var f = 0; f < frames; f++)
        {
            foreach (var (k, n) in held.ToList()) if (n <= 0) { io.AddKeyEvent(k, false); held.Remove(k); } else held[k] = n - 1;
            if (down >= 0 && --down < 0) for (var b = 0; b < 2; b++) io.AddMouseButtonEvent(b, false);
            if (_quit) { _quit = false; quits++; } var spots = Ink.Spots.ToArray(); Ink.Spots.Clear(); Ink.Spotting = true; var u = r.NextDouble(); var playing = At == Stage.Play && Page == Leaf.None && W?.Conv == null;
            if (At == Stage.Dead && r.Next(400) == 0) { deaths++; Did("began a new life"); W.NewLife("Robo", "Rover", r.Next(2) == 0); At = Stage.Play; Page = Leaf.None; }
            else if (down < 0 && spots.Length > 0 && u < 0.16) // something on a page
            {
                var s = spots[r.Next(spots.Length)]; float x = s.X + s.Z * (0.1f + 0.8f * r.NextSingle()), y = s.Y + s.W * (0.1f + 0.8f * r.NextSingle()); if (x < 0 || y < 0 || x > R.Final.Width || y > R.Final.Height) io.AddMouseWheelEvent(0, y > R.Final.Height ? -2 : 2);
                else { io.AddMousePosEvent(x, y); io.AddMouseButtonEvent(r.Next(14) == 0 ? 1 : 0, true); down = 2 + r.Next(3); clicks++; Did($"clicked {x:0},{y:0} on {(Page != Leaf.None ? Page : W?.Conv != null ? "talk" : At)}"); }
            }
            else if (down < 0 && u < (playing ? 0.06 : 0.18)) { float x = r.Next(R.Final.Width), y = r.Next(R.Final.Height); io.AddMousePosEvent(x, y); if (r.Next(2) == 0) { io.AddMouseButtonEvent(r.Next(3) == 0 ? 1 : 0, true); down = 1 + r.Next(playing ? 30 : 4); Did($"pressed the mouse at {x:0},{y:0}"); } }
            else if (u < 0.22) { var k = Pressed[r.Next(Pressed.Length)]; Tap(k, 1 + r.Next(3)); Did($"key {k}"); }
            else if (u < 0.25) { var k = Digits[r.Next(Digits.Length)]; Tap(k, 1); Did($"key {k}"); }
            else if (u < 0.28) { io.AddMouseWheelEvent(0, r.Next(-3, 4)); }
            else if (u < 0.31) { var n = 1 + r.Next(9); for (var i = 0; i < n; i++) io.AddInputCharacter((uint)(r.Next(12) switch { 0 => ' ', 1 => r.Next(0x21, 0x40), 2 => r.Next(0xC0, 0x24F), 3 => 0x20AC, _ => r.Next('a', 'z' + 1) })); typed += n; Did("typed"); }
            else if (u < 0.35) Tap(new[] { ImGuiKey.W, ImGuiKey.A, ImGuiKey.S, ImGuiKey.D }[r.Next(4)], 8 + r.Next(80));
            else if (u < 0.36) Tap(new[] { ImGuiKey.LeftShift, ImGuiKey.LeftCtrl, ImGuiKey.Tab, ImGuiKey.LeftAlt }[r.Next(4)], 5 + r.Next(60));
            else if (u < 0.363 && W != null && At == Stage.Play && !W.Away) // somewhere else, or straight to a page that is hard to come by
            {
                var pick = W.Courier != null ? r.Next(3, 6) : r.Next(6); /* the host would only put a guest back */ var me = W.Player; if (pick < 3 && me.Riding < 0 && me.Driving < 0) { var l = W.Buildings.Where(b => b.Done && !b.Ruined && b.Town >= 0).ToList(); if (l.Count > 0) { var b = l[r.Next(l.Count)]; W.EndTalk(); if (pick > 0) { Stand(b.DoorIn); me.In = b.Id; } else Stand(b.Front); Did($"went to {W.NameOf(b)}{(pick > 0 ? ", inside" : "")}"); } }
                else if (pick == 3) { var l = Enum.GetValues<Leaf>().Where(q => q is not (Leaf.Teller or Leaf.Since or Leaf.Rummage or Leaf.Bed or Leaf.Furnish or Leaf.Charter or Leaf.Hall or Leaf.Estate or Leaf.Lodge or Leaf.Dial or Leaf.Mirror or Leaf.Land)).ToArray(); var p = l[r.Next(l.Length)]; if (p != Leaf.Read) { Page = Leaf.None; Turnpage(p, me.In); Did($"opened {p}"); } }
                else if (pick == 4) { W.Ledger.MoneyIn += 20000; me.Money += 20000; Did("found money"); } else { W.Sky.Rain = r.Next(3) == 0 ? r.NextSingle() : 0; W.Sky.Cloud = r.NextSingle(); Speed = r.Next(5) == 0 ? 4 : 1; me.Food = me.Rest = 1; me.Health = 100; Did("the weather turned"); }
            }
            else if (u < 0.366 && playing && W.People.Count > 1) // beside somebody
            {
                var me = W.Player; var l = W.People.Where(p => p.Alive && !p.IsPlayer && p.Pose != Pose.Sleep && p.Riding < 0 && p.Driving < 0).ToList(); if (l.Count > 0 && me.Riding < 0 && me.Driving < 0) { var p = l[r.Next(l.Count)]; if (p.In >= 0) { Stand(p.Pos + new Vector2(0.5f, 0)); me.In = p.In; me.Level = p.Level; } else Stand(p.Pos + new Vector2(0.9f, 0.4f)); Did($"went to {p.Name}"); }
            }
            else if (u < 0.40 && playing && _opts.Count > 0) { var o = _opts[r.Next(_opts.Count)]; Did($"chose {o.Label}"); try { Do(o); } catch (Exception e) { errors++; Fault($"{e.GetType().Name}: {e.Message} at '{o.Label}'", string.Join('\n', e.ToString().Split('\n').Take(12))); } }
            var t0 = clock.Elapsed.TotalMilliseconds;
            try { Turn(Hands, Screen); }
            catch (Exception e) { errors++; var at = e.StackTrace?.Split('\n').FirstOrDefault(q => q.Contains("HowdySim"))?.Trim() ?? "?"; Fault($"{e.GetType().Name}: {e.Message} {at}", string.Join('\n', (e.ToString().Split('\n')).Take(14))); if (errors > 60) { Console.WriteLine("  BAD: too many faults, stopped"); break; } try { ImGui.EndFrame(); } catch { } }
            var ms = clock.Elapsed.TotalMilliseconds - t0; if (f > 30) slow.Add((ms, $"{At}/{Page} sim {Ms[0]:0} scene {Ms[1]:0} page {Ms[2]:0} picture {Ms[3]:0} wait {Ms[4]:0}, {W?.LastChore}; {trail.LastOrDefault()}")); var on = At != Stage.Play ? At.ToString() : W?.Conv != null ? "talk" : Page.ToString(); pages[on] = pages.GetValueOrDefault(on) + 1;
            if (W == null) continue; var q0 = W.Player; if (!float.IsFinite(q0.X + q0.Y + q0.Dir + q0.Health + q0.Food) || !float.IsFinite(Scene.Focus.X + Scene.Focus.Y + Scene.Focus.Z)) { Fault("a number went wrong", $"    {q0.X},{q0.Y} dir {q0.Dir} health {q0.Health} eye {Scene.Focus}"); break; } if (q0.Money < 0) Fault("money below nothing", $"    {q0.Money}"); if (f % 600 == 599 && W.Courier == null) { /* a guest has no ledger, the host keeps it */ var goods = W.TotalGoods(); for (var g = 0; g < Goods.N; g++) if (goods[g] != W.Ledger.Expected(g)) { Fault($"the books are off for {(G)g}", $"    there are {goods[g]}, the ledger says {W.Ledger.Expected(g)}"); W.Ledger.Initial[g] += goods[g] - W.Ledger.Expected(g); } var money = W.TotalMoney(); if (money != W.Ledger.ExpectedMoney) { Fault("the money is off", $"    by {money - W.Ledger.ExpectedMoney} cents"); W.Ledger.MoneyInitial += money - W.Ledger.ExpectedMoney; } }
        }
        foreach (var k in held.Keys) io.AddKeyEvent(k, false); for (var b = 0; b < 2; b++) io.AddMouseButtonEvent(b, false); Ink.Spotting = false; Ink.Spots.Clear(); _dry = false; slow.Sort((a, b) => b.ms.CompareTo(a.ms));
        Console.WriteLine($"  roam {seed}: {faults.Count} kinds of fault ({errors} errors), {frames} frames in {clock.Elapsed.TotalSeconds:0} s, {clicks} clicks, {typed} letters, {deaths} deaths, {quits} times out of the door"); Console.WriteLine("    saw " + string.Join(", ", pages.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}"))); foreach (var (ms, why) in slow.Take(6)) Console.WriteLine($"    {ms:0} ms: {why}");
    }
}
