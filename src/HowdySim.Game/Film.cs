using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>
/// Films the game picture by picture for a trailer: a camera that glides, slow motion, things that happen on cue, and a
/// list of every sound with its moment. A picture may take as long as it likes, the film runs smoothly all the same.
/// Places are given in metres to the right and up the screen from the anchor.
/// </summary>
public sealed partial class App
{
    Process _reel; StreamWriter _tape; int _fps = 30, _filmed; Vector2 _stageAt; float _rate = 1, _rateTo = 1; readonly List<(float at, string line)> _cues = new(); Sound _foley;

    Vector2 OnSet(string r, string u) { var k = Scene.Yaw; Scene.View.Yaw = k; Scene.View.Solve(); var a = Scene.View.Right; var b = Scene.View.Up; var up = Vector2.Normalize(new(b.X, b.Y)); return _stageAt + new Vector2(a.X, a.Y) * N(r) + up * N(u); }
    void Point(Vector2 at, float zoom, float yaw) { Scene.Free = true; Scene.FreeAt = at; Scene.Focus = new(at, W.HeightAt(at.X, at.Y)); Scene.Zoom = Scene.ZoomTo = zoom; Scene.Yaw = Scene.YawTo = yaw; }

    bool Film(string[] a)
    {
        switch (a[0])
        {
            case "reel": // reel FILE.mkv [fps] | reel end | reel sounds FOLDER
                if (a[1] == "end") { if (_reel != null) { _reel.StandardInput.Close(); _reel.WaitForExit(); _reel = null; _tape.Dispose(); _tape = null; Sound.Tape = null; Console.WriteLine($"  {_filmed} pictures"); } return true; }
                if (a[1] == "sounds") { Directory.CreateDirectory(a[2]); foreach (var (k, v) in Sound.Cook()) { using var w = new BinaryWriter(File.Create(Path.Combine(a[2], k + ".f32"))); foreach (var q in v) w.Write(q); } return true; }
                {
                    _fps = a.Length > 2 ? int.Parse(a[2]) : 30; _filmed = 0; _foley ??= new Sound(true); var i = new ProcessStartInfo("ffmpeg") { RedirectStandardInput = true, UseShellExecute = false }; foreach (var s in $"-y -loglevel error -f rawvideo -pix_fmt rgba -s {R.Final.Width}x{R.Final.Height} -r {_fps} -i - -c:v libx264 -preset veryfast -crf 13 -vf crop=trunc(iw/2)*2:trunc(ih/2)*2 -pix_fmt yuv420p".Split(' ')) i.ArgumentList.Add(s); i.ArgumentList.Add(a[1]);
                    _reel = Process.Start(i); _tape = new StreamWriter(Path.ChangeExtension(a[1], ".txt")); Sound.Tape = (k, name, g, pan, pitch) => _tape.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{k} {_filmed / (float)_fps:0.000} {name} {g:0.000} {pan:0.000} {pitch * (0.5f + 0.5f * MathF.Min(1, _rate)):0.000}")); return true;
                }
            case "anchor": // anchor | anchor KIND [town]: where the scene is set
                if (a.Length == 1) _stageAt = W.Player.Pos; else { var b = W.Buildings.First(q => q.Kind.ToString() == a[1] && q.Done && !q.Ruined && (a.Length < 3 || q.Town == int.Parse(a[2]))); _stageAt = b.Center; Console.WriteLine($"  {b.Biz?.Name ?? a[1]} facing {b.Facing}, {b.W} by {b.D}"); } return true;
            case "cam": Point(OnSet(a[1], a[2]), N(a[3]), a.Length > 4 ? N(a[4]) * MathF.PI / 180 : Scene.Yaw); return true;
            case "on": _cues.Add((N(a[1]), string.Join(' ', a.Skip(2)))); return true; // on SECOND COMMAND: happens that long after the next glide begins
            case "rate": _rateTo = N(a[1]); if (a.Length > 2) _rate = _rateTo; return true; // rate 0.25: slow motion, reached softly, or at once with a second word
            case "glide": // glide SECONDS RIGHT UP ZOOM YAW: the camera travels there while the cues are given
            {
                var from = Scene.FreeAt; var z0 = Scene.Zoom; var y0 = Scene.Yaw; var to = OnSet(a[2], a[3]); var z1 = N(a[4]); var y1 = a.Length > 5 ? N(a[5]) * MathF.PI / 180 : y0; var n = (int)(N(a[1]) * _fps); _cues.Sort((p, q) => p.at.CompareTo(q.at)); var beat = Beats;
                for (var i = 0; i < n; i++)
                {
                    while (_cues.Count > 0 && _cues[0].at <= i / (float)_fps) { var c = _cues[0].line; _cues.RemoveAt(0); var w = c.Split(' ', StringSplitOptions.RemoveEmptyEntries); try { if (!Film(w)) Command(w); } catch (Exception e) { Console.WriteLine($"! {c}: {e.Message}"); } }
                    var k = (i + 1f) / n; k = k * k * (3 - 2 * k) * 0.6f + k * 0.4f; Point(Vector2.Lerp(from, to, k), z0 * MathF.Pow(z1 / z0, k), y0 + (y1 - y0) * k); _rate = Mx.Lerp(_rate, _rateTo, 0.22f); Beats = _rate / _fps; var me = W.Player; me.Health = 100; me.Bleed = 0;
                    if (_reel != null) _grab = px => { _reel.StandardInput.BaseStream.Write(px); _filmed++; }; Frames(1); _foley?.Frame(this, Beats); Scene.Heard.Clear();
                }
                Beats = beat; _cues.Clear(); return true;
            }
            case "stand": { var p = OnSet(a[1], a[2]); var me = W.Player; me.In = -1; me.Level = 0; me.X = me.LastX = p.X; me.Y = me.LastY = p.Y; me.Path = null; if (a.Length > 3) { var q = OnSet(a[3], a[4]); me.Dir = MathF.Atan2(q.Y - p.Y, q.X - p.X); } return true; } // stand RIGHT UP [facing RIGHT UP]
            case "stride": { var me = W.Player; if (a.Length < 3) { W.Ctl.MX = W.Ctl.MY = 0; W.Ctl.Run = false; return true; } var d = Vector2.Normalize(OnSet(a[1], a[2]) - me.Pos); W.Ctl.MX = d.X; W.Ctl.MY = d.Y; W.Ctl.Run = a.Length > 3; return true; } // stride RIGHT UP [run]
            case "fell": { var me = W.Player; var q = OnSet(a[1], a[2]); if (a.Length < 4 && Goods.IsGun(me.Weapon)) W.ImportGood(me.Inv, Armoury.Feed(me.Weapon), 12); W.Ctl.Aim = W.Ctl.Fire = a.Length < 4; W.Ctl.AimAt = q; W.Ctl.AimDir = MathF.Atan2(q.Y - me.Y, q.X - me.X); return true; } // fell RIGHT UP [off]: the player shoots that way until told otherwise
            case "blast": { var p = OnSet(a[1], a[2]); W.Explode(new(p, W.HeightAt(p.X, p.Y) + N(a[3])), -1, 0, N(a[4]), -1); return true; } // blast RIGHT UP HEIGHT POWER
            case "hurl": { var f = OnSet(a[1], a[2]); var t = OnSet(a[3], a[4]); W.Sticks.Add(new Stick { By = -1, From = f, To = t }); return true; }
            case "funnel": { var f = OnSet(a[1], a[2]); var t = OnSet(a[3], a[4]); var tw = W.Touchdown(f, MathF.Atan2(t.Y - f.Y, t.X - f.X), 120); tw.From -= 20; tw.Until += 20; if (a.Length > 5) tw.R = N(a[5]); return true; } // funnel RIGHT UP towards RIGHT UP [wide]
            case "flame": { var p = OnSet(a[1], a[2]); var n = a.Length > 3 ? int.Parse(a[3]) : 1; for (var i = 0; i < n; i++) W.Ignite(p.X + i % 4 - 2, p.Y + i / 4, -1, true, 1); return true; }
            case "mob": // mob HOWMANY RIGHT UP WIDTH TEAM [gun]: people with guns in a loose line there. Everybody of team 1 goes for team 2 and the other way round, and team 0 is only out for a walk
            {
                var c = OnSet(a[2], a[3]); var wide = N(a[4]); var team = int.Parse(a[5]); var gun = a.Length > 6 ? Enum.Parse<G>(a[6]) : G.Revolver; var n = int.Parse(a[1]); var used = _mob.SelectMany(q => q).ToHashSet(); var got = W.People.Where(q => q.Alive && !q.IsPlayer && !used.Contains(q.Id) && q.Age(W.Day) is > 18 and < 60 && q.JailUntil < W.Time && q.Town >= 0).OrderBy(q => Vector2.Distance(q.Pos, c)).Take(n).ToList(); var k = 0;
                foreach (var p in got) { if (p.Riding >= 0) W.Dismount(p); if (p.Driving >= 0) W.LeaveWagon(p); var at = c + (OnSet("1", "0") - _stageAt) * ((k - (n - 1) / 2f) * wide / Math.Max(1, n - 1)) + new Vector2(MathF.Sin(k * 2.3f), MathF.Cos(k * 1.7f)) * 0.8f; k++; p.In = -1; p.Level = 0; p.X = p.LastX = at.X; p.Y = p.LastY = at.Y; p.Path = null; p.Plan.Clear(); p.Pose = Pose.Stand; p.Health = 100; p.Surrender = 0; if (team == 0) { p.Drawn = false; continue; } p.Brave = 1; W.ImportGood(p.Inv, gun, 1); W.ImportGood(p.Inv, Armoury.Feed(gun), 60); W.TakeUp(p, gun); p.Drawn = true; _mob[team - 1].Add(p.Id); }
                return true;
            }
            case "fight": for (var t = 0; t < 2; t++) for (var i = 0; i < _mob[t].Count; i++) { var foes = _mob[1 - t].Where(q => W.P(q).Alive).ToList(); if (foes.Count == 0 || W.P(_mob[t][i]) is not { Alive: true } p) continue; var foe = foes[i % foes.Count]; p.FoeId = foe; p.FoeUntil = W.Time + 60; p.Surrender = 0; p.Plan.Clear(); p.Plan.Add(new PlanStep { K = Sim.Step.Attack, A = foe, Run = true }); } return true;
            default: return false;
        }
    }
    readonly List<int>[] _mob = [new(), new()];
}
