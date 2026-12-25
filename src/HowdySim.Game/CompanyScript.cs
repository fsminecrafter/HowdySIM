using System.Net;
using HowdySim.Net;
using HowdySim.Party;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>
/// Playing together from a script, so that it can be tried without a hand on the mouse. Two copies of the game, each with its own HOWDYSIM_HOME:
/// one with "load FILE", "host code.txt", "friends 1", "live 20", the other with "join @code.txt Mae Tully lady", "live 15", "leave".
/// Only this computer can be reached unless a line "lan" comes first, so that no firewall asks. What takes time runs at the pace of the clock.
/// </summary>
public sealed partial class App
{
    /// <summary>Does the commands that have to do with company. False when it is none of them.</summary>
    bool Joint(string[] a)
    {
        string Rest(int from) => string.Join(' ', a.Skip(from)); if (_party == null && _visit == null && a[0] is "host" or "join") { if (!_onLan) _bind = IPAddress.Loopback; if (Set.PlayerKey == null) Set = Settings.Load(); _ui = true; }
        switch (a[0])
        {
            case "lan": _onLan = true; _bind = IPAddress.Any; return true; case "badline": _badLine = new BadLine { Delay = N(a[1]) / 2, Jitter = N(a[1]) / 20, Loss = a.Length > 2 ? N(a[2]) / 100 : 0 }; return true;
            case "host": { At = Stage.Play; var t = System.Diagnostics.Stopwatch.StartNew(); var no = OpenDoors(); Console.WriteLine(no == null ? $"  open, code {_party.Code}, {t.ElapsedMilliseconds} ms" : "  not opened: " + no); if (no == null && a.Length > 1) File.WriteAllText(a[1], _party.Code); Live(0.2f); return true; }
            case "copy": /* which copy of the game this is, and what it goes by; the key itself is not shown */ if (Set.PlayerKey == null) Set = Settings.Load(); Console.WriteLine($"  copy {Copies.Number}, alone {Copies.Alone}, saves as '{Copies.Autosave}', known by {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(PlayerKey()))[..8]}"); return true;
            case "tune": { if (a.Length > 2) { var q = typeof(Settings).GetProperty(a[1]); q.SetValue(Set, Convert.ChangeType(a[2], q.PropertyType, System.Globalization.CultureInfo.InvariantCulture)); Set.Save(); } var on = Settings.Load(); Console.WriteLine($"  written down: Music {on.Music}, Sound {on.Sound}, Mirrors {on.Mirrors}"); return true; }
            case "jot": /* the daily save, or one with a name */ if (a.Length > 1) KeepAs(Rest(1)); else KeepQuietly(); Live(0.3f); if (_moment != null) KeepQuietly(); _saving?.Wait(); Live(0.3f); Console.WriteLine("  saves: " + string.Join(", ", Saves().Select(f => $"{f.Name} {f.Length / 1024} KB").Order())); return true;
            case "flag": File.WriteAllText(a[1], ""); return true;
            case "word": _doorWord = _visitWord = a.Length > 1 ? a[1] : null; return true;
            case "shut": CloseDoors(); Live(0.5f); return true;
            case "friends": { var n = int.Parse(a[1]); var t = System.Diagnostics.Stopwatch.StartNew(); while (t.Elapsed.TotalSeconds < (a.Length > 2 ? N(a[2]) : 90) && Mates().Count(f => !f.You && !f.Coming && !f.Lost) < n) Live(0.1f); RollCall(); return true; }
            case "join":
            {
                var code = a[1]; if (code[0] == '@') { for (var i = 0; i < 900 && !File.Exists(code[1..]); i++) Thread.Sleep(100); Thread.Sleep(100); code = File.ReadAllText(code[1..]); } code = code.Trim(); if (code == "list") { using var l = new LanBrowser(!_onLan); for (var i = 0; i < 50 && l.Games.Count == 0; i++) Thread.Sleep(100); foreach (var q in l.Games) Console.WriteLine($"  {q.Name}, {q.Note}, {q.Players} of {q.MaxPlayers}, word {q.NeedsPassword}, code {q.NeedsCode}, {q.At}"); if (l.Games.Count > 0) GoVisiting(l.Games[0]); else return true; } else if (a.Length < 3) GoVisiting(code); else { SetOut(o => Visit.Join(code, o), a[2], a.Length > 3 ? a[3] : "", a.Length > 4 && a[4] == "lady"); _typed = code; }
                var t = System.Diagnostics.Stopwatch.StartNew(); while (t.Elapsed.TotalSeconds < 90 && _visit.State is not (VisitState.Playing or VisitState.Over or VisitState.Naming)) Live(0.05f); Console.WriteLine($"  {_visit.State} after {t.Elapsed.TotalSeconds:0.0} s at {At}, {_visit.HostName} {_visit.Why}"); Live(0.3f); return true;
            }
            case "callme": _visit?.Name(a[1], a.Length > 2 ? a[2] : "", a.Length > 3 && a[3] == "lady"); { var t = System.Diagnostics.Stopwatch.StartNew(); while (t.Elapsed.TotalSeconds < 60 && _visit is { State: not (VisitState.Playing or VisitState.Over) }) Live(0.05f); } return true;
            case "leave": GoHome(); { var until = DateTime.UtcNow.AddSeconds(60); while (_making != null && DateTime.UtcNow < until) Live(0.05f); } Console.WriteLine($"  {At}, {(W == null ? "no world" : W.Towns[0].Name)}"); return true;
            case "live": Live(N(a[1])); return true; case "chat": Chat(Rest(1)); Live(0.1f); return true; case "who": RollCall(); return true;
            case "oust": if (Mates().FirstOrDefault(f => f.Name.StartsWith(a[1])) is { } g) _party?.Kick(g.Body, Rest(2)); Live(0.2f); return true;
            case "await": { /* dead, alive, away, up, or a state of the visit */ var t = System.Diagnostics.Stopwatch.StartNew(); bool There() => a[1] switch { "dead" => W?.Player.Alive == false, "alive" => W?.Player.Alive == true && At == Stage.Play, "away" => W?.Away == true, "up" => W is { Away: false }, "file" => File.Exists(a[2]), _ => _visit?.State.ToString() == a[1] }; while (!There() && t.Elapsed.TotalSeconds < 60) Live(0.05f); Console.WriteLine($"  {(There() ? "yes" : "NO")}, after {t.Elapsed.TotalSeconds:0.0} s, {At}, {_visit?.State} {_visit?.Doing} {_visit?.Why}"); return true; }
            case "act": { Live(0.2f); var what = Rest(1); if (_opts.Find(o => o.Label.Contains(what, StringComparison.OrdinalIgnoreCase)) is not { Label: not null } o) { Console.WriteLine("  can do: " + string.Join(", ", _opts.Select(q => q.Label))); return true; } Console.WriteLine($"  {o.Label}"); Do(o); Live(0.5f); Console.WriteLine($"  page {Page}, note {_note}, talk {W.Conv?.Lines.LastOrDefault()?.Text}"); return true; }
            case "fell": if (_party != null && Mates().FirstOrDefault(f => f.Name.StartsWith(a[1])) is { } hit) W.Die(W.P(hit.Body), -1, "fell over for no reason"); Live(0.2f); return true;
            case "anew": W.By.NewLife(a[1], a[2], a.Length > 3).Then(_ => { R.Grey = 0; At = Stage.Play; Speed = 1; Page = Leaf.None; Scene.Free = false; }); Live(1); return true;
            case "allstay": { var inn = W.Buildings.First(b => World.Lets(b) && b.Done && !b.Ruined && b.Biz is { Closed: false }); foreach (var s in W.Seats) if (!s.Left) using (W.As(s)) { var p = W.Player; p.Riding = p.Driving = -1; p.X = p.LastX = inn.DoorIn.X; p.Y = p.LastY = inn.DoorIn.Y; p.In = inn.Id; p.Level = 0; p.Money += 2000; W.Ledger.MoneyIn += 2000; Console.WriteLine($"  {p.Name}: {W.BeginStay(inn, W.Time + N(a[1])) ?? "stays"}"); } Live(0.1f); return true; }
            case "head": { /* walk so many seconds in a direction given in degrees, or toward somebody by name */ var s = N(a[2]); var to = Mates().FirstOrDefault(f => f.Name.StartsWith(a[1])); var d = to == null ? N(a[1]) * MathF.PI / 180 : 0; _lead = () => { if (W?.Player is not { } me) return; if (to != null && W.P(to.Body) is { } p) { d = MathF.Atan2(p.Y - me.Y, p.X - me.X); if (System.Numerics.Vector2.Distance(p.Pos, me.Pos) < 1.6f) { W.Ctl.MX = W.Ctl.MY = 0; W.Ctl.AimDir = d; return; } } W.Ctl.MX = MathF.Cos(d); W.Ctl.MY = MathF.Sin(d); W.Ctl.AimDir = d; W.Ctl.Run = a.Length > 3; }; Live(s); _lead = null; if (W != null) { W.Ctl.MX = W.Ctl.MY = 0; W.Ctl.Run = false; } Live(0.1f); return true; }
            case "tell": { var me = W?.Player; Console.WriteLine($"  {At} {Page} {_visit?.State.ToString() ?? (_party != null ? "host" : "alone")}, {(me == null ? "nobody" : $"{me.Name} at {me.X:0.0},{me.Y:0.0} in {me.In} {me.Pose}, {Goods.Money(me.Money)}, alive {me.Alive}")}, clock {(W == null ? "none" : $"{W.Day} {Cal.Clock(W.Time)} {W.Time:0.00}")}, speed {Speed}, {_pictures} pictures, simulation {_simMs / Math.Max(1, _pictures):0.00} ms, scene {_sceneMs / Math.Max(1, _pictures):0.00} ms, longest {_longest:0.0} ms{(_visit == null ? "" : $", eased {_visit.Eased}, put right {_visit.Jumped}, {_visit.Line.Ms:0} ms away")}"); _pictures = 0; _simMs = _sceneMs = _longest = 0; return true; }
        }
        return false;
    }
    bool _onLan; int _pictures; double _simMs, _sceneMs, _longest;
    void RollCall() { foreach (var f in Mates()) Console.WriteLine($"  {f.Name}, {f.Place}, {f.Ms} ms, body {f.Body}{(f.You ? ", you" : "")}{(f.Host ? ", host" : "")}{(f.Coming ? ", coming" : "")}{(f.Lost ? ", lost" : "")}{(f.Idle ? ", idle" : "")}"); }
    /// <summary>Runs the game for so many real seconds, with the pages.</summary>
    void Live(float seconds) { _ui = true; var t = System.Diagnostics.Stopwatch.StartNew(); do { if (_party == null && _visit == null) Thread.Sleep(12); Frames(1); _pictures++; _simMs += Ms[0]; _sceneMs += Ms[1]; _longest = Math.Max(_longest, Ms[0]); } while (t.Elapsed.TotalSeconds < seconds); }
}
