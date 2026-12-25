using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>A funnel of wind on its way over the plain.</summary>
public sealed class Twister
{
    public float X, Y, Dir, R, Speed; public double From, Until; public int Houses, Trees, Dead, Farms = 0; public bool Sighted; public List<int> Struck = new();
    [JsonIgnore] public Vector2 Pos => new(X, Y);
    /// <summary>From nothing to full strength and back again.</summary>
    public float Force(double t) => Mx.Smooth(0, 14, (float)(t - From)) * (1 - Mx.Smooth(-16, 0, (float)(t - Until)));
}

/// <summary>What bad weather does: rivers over their banks, streets of mud, hail, tornadoes and the heat of July.</summary>
public sealed partial class World
{
    // ------------------------------------------------------------------ rivers

    /// <summary>How far the rivers stand above their usual level, in metres. Never as high as the deck of a bridge.</summary>
    [JsonIgnore] public float Swell => 0.75f * Mx.Smooth(0.35f, 1, Sky.River);
    [JsonIgnore] public float RiverZ => WaterZ + Swell;

    /// <summary>Rain that the ground no longer drinks and snow that thaws run into the rivers, and it takes the rivers days to carry it off.</summary>
    void HourRivers(float melt)
    {
        var s = Sky; var soaked = Mean(d => d.Moist); var rain = s.Temp < 1 ? 0 : s.Rain; var was = s.River; s.River = Mx.Sat(s.River + rain * (0.15f + 0.85f * soaked) * 0.052f + melt * 1.4f - 0.0035f - s.River * 0.022f);
        if (was < 0.62f && s.River >= 0.62f && !s.InFlood) { s.InFlood = true; var t = Towns.Where(q => q.Pop > 0).MinBy(q => ShoreOff(q.CX, q.CY)); Happen(Ev.Flood, t != null && ShoreOff(t.CX, t.CY) < 600 ? $"The river at {t.Name} is over its banks. The fords are closed to everybody with any sense." : "After days of rain the rivers are over their banks, and the fords with them.", 0.5f, t?.CX ?? S / 2f, t?.CY ?? S / 2f, town: t?.Id ?? -1); }
        else if (s.InFlood && s.River < 0.35f) s.InFlood = false;
    }
    /// <summary>How deep flood water stands on ground that is dry at other times, or how much deeper a ford has become.</summary>
    public float FloodAt(float x, float y) { if (Sky.River < 0.36f) return 0; ref var q = ref At(Idx(x, y)); if ((Pave)q.Paving is Pave.Bridge or Pave.Rail or Pave.Board) return 0; var d = RiverZ - q.H; return d <= 0 ? 0 : MathF.Min(d, Swell); }

    // ------------------------------------------------------------------ mud

    /// <summary>How deep the mud is under somebody's boots, 0 to 1. Stone and boards stay firm, and frost makes a road of any mire.</summary>
    public float MudAt(float x, float y)
    {
        var c = Idx(x, y); var p = PatchOf(c); var pool = p.Pool[(int)(c >> 22 & 3) << 2 | (int)(c >> 4) & 3]; if (pool < 0.04f || Sky.Temp + p.Warm < -1) return 0; ref var q = ref p.C[Within(c)]; if ((Pave)q.Paving is not (Pave.None or Pave.Dirt)) return 0;
        return Mx.Smooth(0.04f, 0.6f, pool) * ((Pave)q.Paving == Pave.Dirt ? 1 : 0.35f + 0.65f * q.Wear / 255f) * ((Soil)q.Ground is Soil.Rock or Soil.Gravel ? 0.3f : 1);
    }
    /// <summary>What is left of somebody's pace in mud and high water.</summary>
    float Bogged(Person p)
    {
        var m = MudAt(p.X, p.Y); var car = p.Driving >= 0 && Vehicles[p.Driving].Kind == VehicleKind.Automobile; var k = 1 - m * (car ? 0.52f : p.Driving >= 0 ? 0.36f : p.Riding >= 0 ? 0.15f : 0.17f);
        if (FloodAt(p.X, p.Y) is > 0.05f and var f) k *= 1 - Mx.Smooth(0.05f, 0.55f, f) * (p.Riding >= 0 ? 0.45f : 0.6f); return k;
    }

    // ------------------------------------------------------------------ hail

    [JsonIgnore] public bool Hailing => Time < Sky.HailUntil;
    /// <summary>How hard it hails here, 0 to 1: only under the heart of the storm.</summary>
    public float HailAt(float x, float y) => Hailing ? Mx.Smooth(0.45f, 0.9f, RainAt(x, y)) : 0;
    /// <summary>Lets it hail, for as many minutes.</summary>
    public void Hail(float minutes) { Sky.HailUntil = Time + minutes; _hailT = Time + minutes * 0.6; }
    [JsonIgnore] double _hailT = -1;

    void HailTick()
    {
        if (_hailT > 0 && Time >= _hailT)
        {
            _hailT = -1; var fields = Fields.Where(f => HailAt(f.X0 + f.NX, f.Y0 + f.NY) > 0.25f).ToList(); var hit = new List<Field>(); foreach (var part in fields.Chunk(40)) Later("hail", () => { foreach (var f in part) Beaten(f, hit); }); Later("hail", () => HailNews(hit));
            foreach (var part in Buildings.Where(b => b.Done && !b.Ruined && b.Project < 0 && !Shell.Cave(b.Kind) && HailAt(b.Center.X, b.Center.Y) > 0.5f).ToList().Chunk(30)) Later("hail", () => { foreach (var b in part) if (R.Chance(0.10f)) Pelted(b); });
        }
        if (!Hailing || !Due(10)) return; foreach (var p in People)
        {
            if (!p.Alive || p.In >= 0 || Resting(p) || HailAt(p.X, p.Y) is var h && h < 0.2f) continue; if (R.Chance(0.35f)) { p.Health -= h * 1.1f * (p.Hat == 0 ? 1 : 0.45f); if (p.Health < 12) p.Health = 12; } if (!p.IsPlayer) Cover(p, 90, "running from the hail");
        }
    }
    void Beaten(Field f, List<Field> hit)
    {
        var h = HailAt(f.X0 + f.NX, f.Y0 + f.NY); if (h <= 0) h = 0.4f; int sown = 0, lost = 0; for (var i = 0; i < f.N; i++) { if (f.State[i] != 1) continue; sown++; f.Health[i] -= h * R.F(0.2f, 1.5f); if (f.Health[i] <= 0.05f) { f.State[i] = 0; f.Growth[i] = 0; f.Health[i] = 0; lost++; } } if (sown > f.N / 4 && lost * 3 > sown) hit.Add(f);
    }
    void HailNews(List<Field> hit)
    {
        var farms = hit.Select(f => f.Farm).Distinct().ToList(); if (farms.Count == 0) return; var b = Buildings[farms[0]]; Happen(Ev.Hail, farms.Count == 1 ? $"Hail the size of walnuts beat down the {hit[0].Crop.ToString().ToLowerInvariant()} at {b.Biz?.Name ?? "a farm"}." : $"Hail the size of walnuts beat down the crops of {farms.Count} farms.", farms.Count > 2 ? 0.65f : 0.4f, hit[0].X0, hit[0].Y0, place: farms[0], town: b.Town);
    }
    /// <summary>A window or two on the side the wind comes from.</summary>
    void Pelted(Building b)
    {
        var wins = Shell.Windows(b); if (wins.Count == 0) return; var best = -1; var bs = -1e9f; for (var i = 0; i < wins.Count; i++) { var a = Shell.On(b, wins[i].Side, wins[i].A, 0); var o = Shell.On(b, wins[i].Side, wins[i].A, 1); var d = b.ToWorld(o.X, o.Y) - b.ToWorld(a.X, a.Y); var s = -(d.X * Sky.WindX + d.Y * Sky.WindY) + R.F(0, 2); if (s > bs) { bs = s; best = i; } }
        var w = wins[best]; CrackPane(b, best, w.A + R.F(-0.35f, 0.35f) * w.W, w.Z + R.F(0.25f, 0.9f) * w.H, R.F(0.15f, 0.4f));
    }
    /// <summary>Under the nearest roof, and out again when it is over.</summary>
    bool Cover(Person p, float far, string why, Twister from = null)
    {
        if (p.IsPlayer || p.In >= 0 || p.Captor >= 0 || p.JailUntil > Time || p.FoeUntil > Time || p.Surrender > 0 || p.Pose == Pose.Dead || p.Plan.Exists(x => x.Text == "cover" || x.K is Step.Escort or Step.Arrest or Step.Attack or Step.Stalk)) return false; if (p.Plan.Count > 0 && p.Plan[0].K == Step.GoIn && B(p.Plan[0].A) is { Ruined: false } to && Vector2.Distance(to.Front, p.Pos) < 25 && (from == null || Vector2.Distance(to.Center, from.Pos) > from.R + 40)) { p.Plan[0].Run = true; return true; }
        Building at = null; var bd = far; foreach (var b in BuildingsNear(p.X, p.Y, far)) { if (!b.Done || b.Ruined || b.Project >= 0 || b.Harm is { Unfit: true } || Shell.Cave(b.Kind) || Ours(b.Owner) && !CrewOf(b.Owner, p) || (p.Gang >= 0 ? b.Id != p.Home : b.Kind == BKind.Hideout)) continue; if (from != null && Vector2.Distance(b.Center, from.Pos) < from.R + 45) continue; var d = Vector2.Distance(b.Front, p.Pos) * (b.Id == p.Home || b.Id == p.Job ? 0.7f : 1); if (d < bd) { bd = d; at = b; } }
        if (at == null) return false; var v = p.Driving; if (v >= 0 && from == null) return false; p.Path = null; var stop = new List<PlanStep> { new(Step.GoIn) { A = at.Id, B = (int)(at.Biz != null ? Spot.Customer : Spot.Stand), C = -1, Run = true, Text = "cover" }, Wait(from != null ? R.F(35, 60) : R.F(6, 14), Pose.Stand, "cover") }; if (v >= 0) stop.Add(new(Step.TakeWagon) { A = v }); p.Plan.InsertRange(0, stop); p.Doing = why; return true;
    }

    // ------------------------------------------------------------------ tornadoes

    [JsonInclude] public List<Twister> Twisters = new(); public int LastTwister = -99;

    /// <summary>One or two a year, out of a violent storm between April and August, over open country and never through the middle of a town.</summary>
    void MaybeTwister()
    {
        if (Sky.Storm < 0.6f || Sky.Snowing || Cal.Month(Day) is < 3 or > 7 || Hour is < 11 or > 21 || Twisters.Count > 0 || Day - LastTwister < 9 || !R.Chance(0.07f)) return;
        for (var k = 0; k < 40; k++)
        {
            Vector2 at; if (k < 14 && Anybody() is { Alive: true } me && !Resting(me)) { var a = R.F(0, MathF.Tau); at = me.Pos + new Vector2(MathF.Cos(a), MathF.Sin(a)) * R.F(320, 900); } else { var p = Patches[R.I(Patches.Count)]; at = new(p.X * 64 + 32, p.Y * 64 + 32); }
            var dir = MathF.Atan2(Sky.WindY, Sky.WindX) + R.F(-0.7f, 0.7f); if (Open(at, dir)) { Touchdown(at, dir); return; }
        }
    }
    public void MaybeForTest() => MaybeTwister();
    /// <summary>Whether a tornado could run this way for a while: plain country, and no town on the line.</summary>
    bool Open(Vector2 at, float dir)
    {
        var d = new Vector2(MathF.Cos(dir), MathF.Sin(dir)); var plain = 0; for (var i = 0; i <= 8; i++) { var q = at + d * (i * 110); if (!InMap((int)q.X - 40, (int)q.Y - 40) || !InMap((int)q.X + 40, (int)q.Y + 40)) return i > 5; foreach (var t in Towns) if (Vector2.Distance(new(t.CX, t.CY), q) < t.Zone + 90) return false; if ((Soil)Ground[Idx(q.X, q.Y)] is Soil.Grass or Soil.Dry or Soil.Desert or Soil.Tilled) plain++; } return plain >= 6;
    }
    public Twister Touchdown(Vector2 at, float dir, float minutes = 0)
    {
        var w = new Twister { X = at.X, Y = at.Y, Dir = dir, R = R.F(6.5f, 11), Speed = R.F(5.5f, 8.5f), From = Time, Until = Time + (minutes > 0 ? minutes : R.F(110, 190)) }; Twisters.Add(w); LastTwister = Day; return w;
    }

    void TwisterTick()
    {
        for (var k = Twisters.Count - 1; k >= 0; k--)
        {
            var w = Twisters[k]; if (Time > w.Until) { Twisters.RemoveAt(k); TwisterNews(w); continue; } var f = w.Force(Time); w.Dir += R.F(-1, 1) * 0.05f * MathF.Sqrt(Dt * 10);
            foreach (var t in Towns) { var o = w.Pos - new Vector2(t.CX, t.CY); if (o.Length() < t.Zone + 70) w.Dir = Mx.TurnToward(w.Dir, MathF.Atan2(o.Y, o.X), Dt * 0.25f); }
            w.X += MathF.Cos(w.Dir) * w.Speed * Dt; w.Y += MathF.Sin(w.Dir) * w.Speed * Dt; if (!InMap((int)w.X - 14, (int)w.Y - 14) || !InMap((int)w.X + 14, (int)w.Y + 14)) { w.Until = Math.Min(w.Until, Time); continue; }
            var r = w.R * (0.4f + 0.6f * f); if (Due(2)) { for (var i = 0; i < 5; i++) { var a = R.F(0, MathF.Tau); var q = w.Pos + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r * MathF.Sqrt(R.F()) * 0.8f; Tread(q.X, q.Y, 26); } }
            if (Due(5)) Tear(w, r, f); if (Due(20)) Flee(w, r);
            foreach (var turn in Everyone()) if (Player is { Alive: true } me && !Away) { var d = Vector2.Distance(me.Pos, w.Pos); if (!(turn == _seats[0] ? w.Sighted : turn.Sighted == w) && d < 1100) { if (turn == _seats[0]) w.Sighted = true; else turn.Sighted = w; Toast($"A tornado has come down to the {Bearing(w.Pos - me.Pos)}! Get out of its way, or under a roof."); } if (me.In < 0 && d < r * 3.2f && d > 0.5f) { var o = (w.Pos - me.Pos) / d; var pull = f * (1 - d / (r * 3.2f)); Vel += (o * 5.5f + new Vector2(-o.Y, o.X) * 7) * pull * Dt * 6; } }
        }
    }
    static string Bearing(Vector2 d) { var a = (int)MathF.Round(MathF.Atan2(d.Y, d.X) / (MathF.PI / 4)) & 7; return a switch { 0 => "east", 1 => "southeast", 2 => "south", 3 => "southwest", 4 => "west", 5 => "northwest", 6 => "north", _ => "northeast" }; }

    /// <summary>Everybody who can see it runs, and the animals go first.</summary>
    void Flee(Twister w, float r)
    {
        foreach (var a in AnimalsNear(w.X, w.Y, r + 130)) if (!a.Dead && a.Rider < 0 && R.Chance(0.5f)) Startle(a, w.X, w.Y);
        foreach (var p in PeopleNear(w.X, w.Y, 230).ToList())
        {
            if (!p.Alive || p.IsPlayer || p.In >= 0) continue; var d = Vector2.Distance(p.Pos, w.Pos); if (d < 75) { var o = p.Pos - w.Pos; var side = new Vector2(-MathF.Sin(w.Dir), MathF.Cos(w.Dir)); if (Vector2.Dot(side, o) < 0) side = -side; Panic(p, p.X - side.X * 10, p.Y - side.Y * 10); }
            else if (Cover(p, 160, "running from the tornado", w) && R.Chance(0.15f)) Say(p, R.Pick(new[] { "Twister! Get inside!", "Lord have mercy, look at that!", "To the cellar, quick!" }), 5);
        }
    }

    /// <summary>What the funnel does to whatever it stands on.</summary>
    void Tear(Twister w, float r, float f)
    {
        if (f < 0.25f) return; Emit(Fxk.Crumble, w.X + R.F(-r, r), w.Y + R.F(-r, r), HeightAt(w.X, w.Y) + 1, 1, 0);
        foreach (var b in BuildingsNear(w.X, w.Y, r + 14).ToList())
        {
            if (b.Ruined && b.Harm?.F == null || b.Project >= 0 && b.Harm == null || Shell.Cave(b.Kind)) continue; var q = b.ToLocal(w.X, w.Y); var off = new Vector2(MathF.Max(0, MathF.Max(-q.X, q.X - b.W)), MathF.Max(0, MathF.Max(-q.Y, q.Y - b.D))).Length(); if (off > r) continue;
            var at = new Vector3(Math.Clamp(q.X + R.F(-r, r) * 0.6f, 0, b.W), Math.Clamp(q.Y + R.F(-r, r) * 0.6f, 0, b.D), R.F(0.55f, 1.05f) * Shell.Top(b)); Wrench(b, at, (0.35f + 0.55f * f) * (1 - off / (r + 1)) + 0.12f); if (!w.Struck.Contains(b.Id)) { w.Struck.Add(b.Id); w.Houses++; }
        }
        FellPoles(new(w.X, w.Y, HeightAt(w.X, w.Y)), r / 7.5f); WireHit(w.X, w.Y, r, "whirlwind"); var n = 0; foreach (var t in TreesNear(w.X, w.Y, r).ToList()) if (!t.Stump && !t.Dead && n < 5 && R.Chance(0.35f * f)) { n++; w.Trees++; Topple(t, MathF.Atan2(t.Y - w.Y, t.X - w.X) + 1.3f); }
        foreach (var a in AnimalsNear(w.X, w.Y, r).ToList()) if (!a.Dead && a.Rider < 0 && R.Chance(0.12f * f)) KillAnimal(a, -1);
        foreach (var p in PeopleNear(w.X, w.Y, r).ToList())
        {
            if (!p.Alive || Resting(p) || p.Lift > 0) continue; if (p.In >= 0) { if (B(p.In)?.Harm?.F != null && R.Chance(0.08f * f)) { Hurt(p, R.F(8, 30), -1, "was crushed in a tornado"); if (!p.Alive) w.Dead++; } continue; }
            if (!R.Chance(0.5f * f)) continue; if (p.Riding >= 0) Dismount(p); if (p.Driving >= 0) LeaveWagon(p); var o = Vector2.Normalize(p.Pos - w.Pos + new Vector2(0.01f, 0)); var to = p.Pos + new Vector2(-o.Y, o.X) * R.F(3, 7) + o * R.F(1, 5); int x = (int)to.X, y = (int)to.Y; if (InMap(x, y) && NearestOpen(ref x, ref y, 5)) { p.X = x + 0.5f; p.Y = y + 0.5f; } Fall(p, R.F(2.2f, 5)); Hurt(p, R.F(6, 26), -1, "was carried off by a tornado"); if (!p.Alive) w.Dead++; else if (p.IsPlayer) using (As(p)) Toast("The wind picks you up and throws you!");
        }
        foreach (var x in Fields) { if (w.X < x.X0 - r || w.Y < x.Y0 - r || w.X > x.X0 + x.NX * 2 + r || w.Y > x.Y0 + x.NY * 2 + r) continue; var any = false; for (var i = 0; i < x.N; i++) if (x.State[i] == 1 && Vector2.DistanceSquared(x.PlotPos(i), w.Pos) < r * r) { x.State[i] = 0; x.Growth[i] = 0; x.Health[i] = 0; any = true; } if (any && x.Farm >= 0 && !w.Struck.Contains(~x.Farm)) { w.Struck.Add(~x.Farm); w.Farms++; } }
    }
    /// <summary>Wind tears at a house as a blast does, from the top down, but without fire or smoke.</summary>
    void Wrench(Building b, Vector3 at, float power)
    {
        HarmOf(b); var f = FabricOf(b); var h = b.Harm; var was = f.Fallen; f.Blast(at, power); h.By = -1; _shaky.Add(b.Id); var n = f.Fallen - was; h.Heap += n; h.Heaped += n; if (!b.Ruined) { Shock(b, at, power, -1, false); Crush(b, f); } f.Dropped.Clear(); foreach (var c in Charges) if (c.B == b.Id) c.Loose = true;
        if (!b.Ruined) { var wins = Shell.Windows(b); if (wins.Count > 0) { var i = R.I(wins.Count); if (b.Harm.Of(i) is not { Out: true }) Smash(b, i, R.Chance(0.3f)); } if (h.Door > 0 && R.Chance(0.12f)) { h.Door = 0; BurstDoor(b, false); } Loosen(b); } b.Harm.Day = Day; b.Harm.Told = false; Changed(b);
    }
    void TwisterNews(Twister w)
    {
        var t = Towns.Where(q => q.Pop > 0).MinBy(q => Vector2.Distance(new(q.CX, q.CY), w.Pos)); var near = t != null ? $"near {t.Name}" : "on the open plain"; var l = new List<string>(); if (w.Houses > 0) l.Add($"{(w.Houses == 1 ? "a building" : $"{w.Houses} buildings")} torn open"); if (w.Farms > 0) l.Add($"crops ripped out of the ground at {(w.Farms == 1 ? "a farm" : $"{w.Farms} farms")}"); if (w.Trees > 3) l.Add($"{w.Trees} trees down"); if (w.Dead > 0) l.Add($"{(w.Dead == 1 ? "one person" : $"{w.Dead} people")} dead");
        Happen(Ev.Tornado, $"A tornado crossed the country {near}{(l.Count == 0 ? " and hurt nobody" : ": " + (l.Count == 1 ? l[0] : string.Join(", ", l.Take(l.Count - 1)) + " and " + l[^1]))}.", w.Dead > 0 ? 0.95f : w.Houses > 0 ? 0.8f : 0.5f, w.X, w.Y, town: t?.Id ?? -1);
    }

    // ------------------------------------------------------------------ heat

    /// <summary>How hard the sun beats down here, 0 to 1.</summary>
    public float SwelterAt(float x, float y) => Mx.Sat((TempAt(x, y) - 25) / 13f) * (Hour is > 8 and < 19 ? 1 - Sky.Cloud * 0.5f : 0.35f);

    void Parch(Person p, float d)
    {
        if (p.In >= 0) { if (p.Dry > 0) p.Dry = MathF.Max(0, p.Dry - d * (B(p.In) is { Ruined: false } ? 160 : 0)); return; } // there is a jug of water in every house
        var hot = SwelterAt(p.X, p.Y); if (hot > 0.02f) { var hard = p.Riding >= 0 || p.Driving >= 0 ? 0.8f : p.Running ? 1.8f : p.Pose is Pose.Work or Pose.Dig or Pose.Chop or Pose.Hammer or Pose.Reap ? 1.4f : 1; p.Dry = MathF.Min(1, p.Dry + d * hot * 5.2f * hard * (p.Coat > 1 ? 1.25f : 1) * (p.Hat == 0 ? 1.15f : 1)); } else p.Dry = MathF.Max(0, p.Dry - d * 2);
        if (p.Dry >= 0.99f) { p.Health -= d * 55; p.Cause = "died of thirst"; } else if (!p.IsPlayer && p.Dry > 0.55f && p.Plan.Count > 0 && Due(80, p.Id)) Slake(p);
        if (!p.IsPlayer) { if (p.Dry > 0.3f && Due(40, p.Id) && WaterBy(p.Pos, 4) != null) { p.Dry = 0; Gesture(p, Gest.Drink, 2); } return; }
        if (An(p.Riding) is { } h) { h.Thirst = MathF.Min(1, h.Thirst + d * hot * (Pace > 7 ? 11 : 5)); if (Due(20) && h.Thirst > 0.1f && WaterBy(p.Pos, 5) != null) { h.Thirst = 0; Toast($"{h.Name ?? "Your horse"} drinks its fill."); } else if (Due(600) && h.Thirst > 0.75f) Toast($"{h.Name ?? "Your horse"} is parched and slows down. Let it drink at a river, a well or a trough."); }
        if (p.Dry > 0.7f && Due(900)) Toast("The heat has dried you out. Drink at a well, a river or in any house.");
    }
    /// <summary>To the nearest water, or into the nearest house where there is some, and then back to work.</summary>
    void Slake(Person p)
    {
        var s = p.Plan[0]; if (s.Text is "thaw" or "cover" or "water" || p.FoeUntil > Time || p.Captor >= 0 || p.JailUntil > Time || p.Plan.Exists(x => x.K is Step.Escort or Step.Arrest or Step.Attack or Step.Stalk or Step.BoardTrain) || s.K == Step.GoIn && B(s.A) is { Ruined: false } to && Vector2.Distance(to.Center, p.Pos) < 90) return; var v = p.Driving; var stop = new List<PlanStep>();
        if (WaterBy(p.Pos, 60) is { } w && !Parted(p.Pos, w)) { var q = w + Vector2.Normalize(p.Pos - w + new Vector2(0.01f, 0)) * 1.6f; stop.Add(new(Step.Go) { X = q.X, Y = q.Y, Text = "water" }); stop.Add(Wait(3, Pose.Crouch, "water")); }
        else { Building at = null; var bd = 260f; foreach (var b in BuildingsNear(p.X, p.Y, bd)) { if (!b.Done || b.Ruined || b.Project >= 0 || b.Harm is { Unfit: true } || Ours(b.Owner) || Shell.Cave(b.Kind) || (p.Gang >= 0 ? b.Id != p.Home : b.Kind == BKind.Hideout)) continue; var d = Vector2.Distance(b.Center, p.Pos) * (b.Id == p.Home || b.Id == p.Job ? 0.6f : b.Kind == BKind.Saloon ? 0.8f : b.Biz != null ? 1 : 1.4f); if (d < bd) { bd = d; at = b; } } if (at == null) return; stop.Add(new(Step.GoIn) { A = at.Id, B = (int)(at.Biz != null ? Spot.Customer : Spot.Stand), C = -1, Text = "water" }); stop.Add(Wait(9, Pose.Drink, "water")); }
        p.Path = null; s.Out = false; if (v >= 0) stop.Add(new(Step.TakeWagon) { A = v }); p.Plan.InsertRange(0, stop);
    }
    /// <summary>What thirst leaves of somebody's pace.</summary>
    static float Faint(float thirst) => 1 - 0.22f * Mx.Smooth(0.6f, 1, thirst);

    void DrinkOption(Person p, Action<Act, string, int, float, float> add) { if (p.In < 0 && p.Dry > 0.12f && WaterBy(p.Pos, 3.4f) is { } w) add(Act.Drink, "Drink", 0, w.X, w.Y); }

    // ------------------------------------------------------------------ the hour and the tick

    void HourTempest() { MaybeTwister(); if (Sky.Storm > 0.6f && !Sky.Snowing && !Hailing && Cal.Month(Day) is >= 3 and <= 8 && Sky.Temp > 8 && R.Chance(0.035f)) Hail(R.F(9, 20)); }
    void TickTempest() { if (Twisters.Count > 0) TwisterTick(); if (_hailT > 0 || Hailing) HailTick(); }
}
