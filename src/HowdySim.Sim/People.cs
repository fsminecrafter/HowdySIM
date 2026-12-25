using System.Numerics;

namespace HowdySim.Sim;

/// <summary>Making people, deciding what they do next, and moving them about.</summary>
public sealed partial class World
{
    public Person MakePerson(int town, int age, bool female, Trade trade, float skill, string last = null)
    {
        var p = new Person { Id = People.Count, Female = female, First = Namer.First(R, female), Last = last ?? Namer.Last(R), BornDay = Day - age * Cal.DaysPerYear - R.I(Cal.DaysPerYear), Town = town, Calling = trade };
        p.Brave = R.Bell(); p.Greed = R.Bell(); p.Kind = R.Bell(); p.Honest = R.Bell(0.62f); p.Social = R.Bell(); p.Temper = R.Bell(0.42f); p.Pious = R.Bell(0.5f, 0.25f); p.Ambition = R.Bell(0.45f, 0.24f); p.Thirst = R.Bell(0.45f, 0.24f);
        for (var i = 0; i < p.Skill.Length; i++) p.Skill[i] = R.F(0, 0.16f); p.Skill[(int)trade] = Math.Clamp(skill, 0, 1); p.Skill[(int)Trade.Laborer] = R.F(0.3f, 0.8f); p.Skill[(int)Trade.Outlaw] = R.F(0.05f, 0.4f); // Outlaw doubles as skill with a gun
        p.Money = (long)(MathF.Exp(R.Gauss() * 0.8f) * 1400); p.Lane = R.F(-1.3f, 1.3f); p.Food = R.F(0.5f, 1); p.Rest = R.F(0.5f, 1); p.Cloth = R.F(0.3f, 1); p.Quirk = Namer.Quirk(R);
        if (R.Chance(0.12f)) p.Nick = Namer.Nick(R, p); Dress(p); People.Add(p); return p;
    }

    public void Dress(Person p)
    {
        Tally(p, -1); p.Skin = (byte)R.I(10); p.Hair = (byte)(p.Age(Day) > 55 ? R.I(6, 8) : R.I(0, 6)); p.HairStyle = (byte)R.I(4); p.Shirt = (byte)R.I(16); p.Pants = (byte)R.I(8); p.HatColor = (byte)R.I(8); p.Beard = (byte)(p.Female || p.Age(Day) < 19 ? 0 : R.I(0, 4));
        p.Hat = p.Female ? (byte)(R.Chance(0.55f) ? 4 : R.Chance(0.3f) ? 6 : 0) : (byte)(p.Calling switch { Trade.Banker or Trade.Mayor or Trade.Undertaker => R.Chance(0.5f) ? 5 : 2, Trade.Miner or Trade.Printer or Trade.Founder or Trade.Engineer => R.Chance(0.7f) ? 3 : 0, Trade.Farmer => R.Chance(0.6f) ? 6 : 1, Trade.Shopkeeper or Trade.Bartender or Trade.Doctor => R.Chance(0.5f) ? 2 : 0, _ => R.Chance(0.85f) ? 1 : 0 });
        p.Coat = (byte)(p.Calling switch { Trade.Bartender or Trade.Smith or Trade.Baker or Trade.Shopkeeper => 3, Trade.Banker or Trade.Mayor or Trade.Preacher or Trade.Doctor or Trade.Undertaker => 2, Trade.Lawman => 1, _ => R.Chance(0.72f) ? 1 : 0 }); p.Height = Math.Clamp((p.Female ? 0.95f : 1.01f) + R.Gauss() * 0.035f, 0.88f, 1.12f);
        if (p.Hat == 1 && R.Chance(0.16f)) p.Hat = (byte)(R.Chance(0.5f) ? 7 : 8); if (p.Female && p.Hat > 0 && p.Money > 9000 && R.Chance(0.4f)) p.Hat = 10; if (p.Coat == 1 && p.Calling != Trade.Lawman && R.Chance(0.75f)) p.Coat = CoatFor(p); if (!p.Female && p.Beard > 0 && R.Chance(0.3f)) p.Beard = (byte)R.I(4, 7); if (R.Chance(0.25f)) p.HairStyle = p.Female ? Garb.LadiesHair[R.I(Garb.LadiesHair.Length)].id : Garb.MensHair[R.I(Garb.MensHair.Length)].id;
        p.Boots = BootsFor(p); p.BootColor = (byte)R.I(6); p.CoatColor = (byte)R.I(8); p.Shorn = Day - R.I(12); if (p.Age(Day) < 12) { p.Coat = 0; p.Beard = 0; p.Boots = 1; p.Hat = (byte)(R.Chance(0.4f) ? 3 : 0); } if (p.Age(Day) < 3) p.Hat = p.Boots = 0; Tally(p, 1);
    }
    public float SizeOf(Person p) { var a = p.Age(Day); return a >= 17 ? p.Height : Mx.Lerp(0.45f, 1, Mx.Sat(a / 17f)) * p.Height; }

    public void Say(Person p, string s, float minutes = 5) { p.Bubble = s; p.BubbleUntil = Time + minutes; }

    // ------------------------------------------------------------------ every tick

    // On a map with several counties whoever is far from the player, and from the camera, lives in steps four times as long, a
    // quarter of them at a time. It is the same stride the whole world takes when the weeks go by at an inn.
     Vector2 _eye1, _eye2; int _step;
    bool Thin() { if (Counties.Count < 2 || Dt > 0.2f) return false; _step = (int)((long)Math.Round(Time * 10) & 3); var host = _seats[0]; _eye1 = P(host.Body).Pos; _eye2 = host.Watched ?? _eye1; if (_seats.Count > 1) Eyes(); return true; }
    bool Distant(float x, float y) { const float R2 = 700 * 700; float a = x - _eye1.X, b = y - _eye1.Y, c = x - _eye2.X, d = y - _eye2.Y; return a * a + b * b > R2 && c * c + d * d > R2 && (_seats.Count == 1 || FarOff(x, y)); }
    /// <summary>
    /// True in the game, where a step ten times a second must not hold up the picture: then those far away wait with their turn
    /// until there is time between one frame and the next. Whoever has not had a turn when the next step begins gets it first.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool Paced; readonly List<Person> _farFolk = new(); readonly List<int> _farStock = new(); int _farAt; float _farBeat;
    [System.Text.Json.Serialization.JsonIgnore] public int Waiting => _farFolk.Count + _farStock.Count - _farAt;
    public void Between(int most = int.MaxValue)
    {
        if (Waiting <= 0) return; var beat = Dt; for (; most > 0 && Waiting > 0; most--, _farAt++) { Dt = _farBeat * 4; if (_farAt < _farFolk.Count) { var p = _farFolk[_farAt]; if (!p.Gone && !p.Out) Each(p); } else if (_farAt - _farFolk.Count is var i && _farStock[i] < Animals.Count && Animals[_farStock[i]] is { } a) Each(a, _farStock[i]); }
        Dt = beat; if (Waiting <= 0) { _farFolk.Clear(); _farStock.Clear(); _farAt = 0; }
    }
    void TickPeople()
    {
        PathBudget = 14; _nodes0 = PathNodes;
        var beat = Dt; var thin = Thin();
        for (int k = 0, n = People.Count, off = (int)(Time / Dt * 37 % Math.Max(1, n)); k < n; k++)
        {
            Dt = beat; var p = People[(k + off) % n]; if (p.Gone || p.Out) continue; if (thin && !p.IsPlayer && Distant(p.X, p.Y)) { if ((p.Id + _step & 3) != 0) continue; if (Paced) { _farBeat = beat; _farFolk.Add(p); continue; } Dt = beat * 4; } Each(p);
        }
        Dt = beat;
    }
    void Each(Person p)
    {
            p.LastX = p.X; p.LastY = p.Y; if (p.Dead) { p.Pose = Pose.Dead; return; } if (_seats.Count == 1) EachOne(p); else using (As(SeatFor(p))) EachOne(p);
    }
    void EachOne(Person p) // apart from Each, so that with one player nothing stands in the way of the compiler
    {
            if (p.IsPlayer && Away && !Aboard) return;
            Condition(p); if (p.Dead) return; if (p.BubbleUntil < Time) p.Bubble = null; if (!p.IsPlayer) { p.PoseT += Dt; if (p.Cooldown > 0 && (p.Cooldown -= Dt) <= 0) p.Reloading = false; }
            if (p.IsPlayer) { TickPlayer(p); return; }
            if (p.Captor >= 0 && Led(p)) return;
            if (p.Surrender > 0) { p.Surrender -= Dt; p.Pose = Pose.HandsUp; return; }
            if (Conv != null && Conv.With == p.Id && HoldTalk(p)) return; if (Me.Crew.Count > 0 && WithMe(p) && Tail(p)) return;
            if (p.Plan.Count == 0) { if (Time >= p.NextThink) { if (Aloud) { var t0 = System.Diagnostics.Stopwatch.GetTimestamp(); Think(p); Spent("think: " + (p.Doing ?? "").Split(' ')[0], t0); } else Think(p); } else if (p.Pose is Pose.Walk) p.Pose = Pose.Stand; }
            if (p.Job >= 0 && p.Plan.Count > 0 && Due(30, p.Id)) Recall(p); if (p.Food < 0.3f && p.In < 0 && p.Plan.Count > 0 && Due(100, p.Id)) Peckish(p); if (p.Driving >= 0 && p.Rest < 0.1f && !p.IsPlayer && p.Plan.Count > 0 && Due(100, p.Id)) Drowsy(p); else if (p.Driving < 0 && p.In < 0 && p.Rest < 0.05f && !p.IsPlayer && p.Plan.Count > 0 && Due(100, p.Id)) Footsore(p);
            if (p.Warm < 0.24f && p.In < 0 && p.Plan.Count > 0 && Due(50, p.Id)) Shiver(p);
            if (p.Plan.Count > 0) { var s = p.Plan[0]; s.T += Dt; var r = s.K is Step.Go or Step.GoIn && s.T > 700 && s.T > Patience(p) || s.T > 240 && p.Food < 0.1f && s.K is not (Step.Sleep or Step.Eat or Step.EatOut or Step.Buy or Step.Go or Step.GoIn or Step.Stage or Step.Ride) && Meal(p.Inv) != G.Count ? -1 : Aloud ? Timed(p, s) : Exec(p, s); if (r < 0 && s.Text == "maybe") r = 1; if (r != 0) { if (p.Plan.Count > 0 && p.Plan[0] == s) p.Plan.RemoveAt(0); else p.Plan.Remove(s); p.Path = null; if (r < 0) { p.Plan.Clear(); p.NextThink = Time + R.F(2, 8); } } }
            if (Time >= p.NextChat) { p.NextChat = Time + R.F(12, 50) * (1.4f - p.Social * 0.8f); TryChat(p); }
    }

    /// <summary>Where the time of the people goes, by what they are about. Only kept when the measurements are asked for.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public Dictionary<string, (long ticks, int n)> Spending = new();
    void Spent(string what, long since) { var v = Spending.GetValueOrDefault(what); var took = System.Diagnostics.Stopwatch.GetTimestamp() - since; Spending[what] = (v.ticks + took, v.n + 1); var ms = took * 1000.0 / System.Diagnostics.Stopwatch.Frequency; if (ms > 25) Console.WriteLine($"   {ms:0} ms for one {what} at {Cal.Clock(Time)}"); }
    int Timed(Person p, PlanStep s) { var t0 = System.Diagnostics.Stopwatch.GetTimestamp(); var r = Exec(p, s); Spent($"step {s.K}{(System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds > 25 ? $" by {p.Name}, {p.Doing}, stage {s.C}, A {s.A}, at {p.X:0},{p.Y:0} in {p.In}" : "")}", t0); return r; }

    void Condition(Person p)
    {
        var d = Dt / 1440f; p.Food = Math.Max(0, p.Food - d * 0.92f); if (p.Food < 0.32f && p.In < 0 && !p.IsPlayer && Meal(p.Inv) is var bite && bite != G.Count) { Use(p.Inv, bite, 1); p.Food = Math.Min(1, p.Food + 0.42f * Goods.Of(bite).Meals); p.DaysHungry = 0; }
        p.Fun = Math.Max(0, p.Fun - d * 0.7f); p.Company = Math.Max(0, p.Company - d * 0.6f); p.Drunk = Math.Max(0, p.Drunk - d * 5); if (p.Pose != Pose.Sleep) p.Rest = Math.Max(0, p.Rest - d * 1.35f); p.Cloth = Math.Max(0, p.Cloth - d * 0.024f);
        if (p.Bleed > 0) { p.Health -= p.Bleed * Dt * 0.25f; p.Bleed = Math.Max(0, p.Bleed - Dt * 0.012f); if (R.Chance(0.03f)) Emit(Fxk.Blood, p.X, p.Y, 0.2f); }
        if (p.Food <= 0) p.Health -= d * 45; if (p.Sick > 0) { p.Health -= d * 16 * p.Sick; p.Sick = Math.Max(0, p.Sick - d * 0.22f); }
        if (p.Food > 0.25f && p.Bleed <= 0 && p.Sick <= 0.3f) p.Health = Math.Max(p.Health, Math.Min(Hale(p), p.Health + d * (p.Pose == Pose.Sleep ? 46 : 18) * Hale(p) / 100));
        // a sound coat holds the cold off for as long as one likes. In rags nothing does
        var nip = p.In < 0 ? Mx.Sat((4 - TempAt(p.Pos)) / 26f) * (1.2f - p.Cloth * 0.8f) * Math.Clamp(1.6f - 0.6f * Wrapped(p), 0.55f, 1.25f) * (p.Driving >= 0 ? 0.75f : 1) + RainAt(p.X, p.Y) * 0.15f + (Wet(p) ? 0.45f : 0) : Draughty(p); var hold = Mx.Sat(1.08f - nip * 1.3f); p.Warm = p.Warm < hold ? Math.Min(hold, p.Warm + d * 20) : Math.Max(0, p.Warm + (hold - 0.02f - p.Warm) * d * 9); if (p.Warm <= 0.02f) p.Health -= d * 60;
        Parch(p, d);
        if (p.Health <= 0) Die(p, p.Bleed > 0 ? p.FoeId : -1, p.Bleed > 0 ? "bled to death" : p.Food <= 0 ? "starved" : p.Warm <= 0.05f ? "froze to death" : p.Dry >= 0.99f ? "died of thirst" : p.Sick > 0 ? "died of fever" : "died of their injuries");
    }

    // ------------------------------------------------------------------ moving

    /// <summary>Takes one step toward a place, through doors and up stairs as needed. 1 arrived, 0 still going, -1 no way there.</summary>
    public int Travel(Person p, int building, int level, Vector2 pos, bool run)
    {
        p.Bound = building;
        if (p.In >= 0 && Buildings[p.In] is { Spec.Levels: > 1 } house && PlanOf(house).OnStairs(house.ToLocal(p.X, p.Y))) { Stairs(p, house, building == p.In && level > p.Level, run); return 0; }
        if (p.In >= 0 && (building != p.In || level != p.Level))
        {
            var b = Buildings[p.In]; if (p.Level > 0 || building == p.In) { Stairs(p, b, building == p.In && level > p.Level, run); return 0; }
            if (Follow(p, b.DoorIn, run) == 0) return 0; var o = b.DoorOut; p.From = p.In; p.In = -1; p.Level = 0; p.X = o.X; p.Y = o.Y; p.Path = null; Emit(Fxk.Door, p.X, p.Y); return 0;
        }
        if (building >= 0 && p.In < 0)
        {
            var b = Buildings[building]; if (p.Riding >= 0) { var o = b.ToLocal(p.X, p.Y); var deep = Shell.PorchDepth(b.Kind) + 1.2f; if (o.Y > -deep - 1.5f && o.Y < 0 && o.X > -1.5f && o.X < b.W + 1.5f || Vector2.Distance(p.Pos, b.DoorOut) < 1) { var nag = An(p.Riding); Dismount(p); if (nag != null) { var at = b.ToLocal(nag.X, nag.Y); var tie = b.ToWorld(Math.Clamp(at.X, 0, b.W), -deep + 0.4f); if (at.Y > -deep + 0.6f && (Block[Idx(tie.X, tie.Y)] & (byte)(Blk.Wall | Blk.Water | Blk.Fence | Blk.Thing)) == 0) { nag.X = tie.X; nag.Y = tie.Y; } } } } // the horse waits in the street, not on the porch
            var r = Follow(p, b.DoorOut, run); if (r <= 0) return r;
            if (p.Riding >= 0) Dismount(p); if (p.Driving >= 0) LeaveWagon(p); var q = b.DoorIn; p.In = building; p.Level = 0; p.X = q.X; p.Y = q.Y; p.Path = null; Emit(Fxk.Door, p.X, p.Y); return 0;
        }
        return Follow(p, pos, run);
    }

    /// <summary>Walks to where a piece of work is. Below zero means giving up: there is no getting closer, or half a day has gone on the way.</summary>
    int Reach(Person p, PlanStep s, Vector2 to, float near, int building = -1)
    {
        s.T = 0; s.Way += Dt; var r = Travel(p, building, 0, to, false); return r < 0 || s.Way > 400 || r > 0 && p.In == building && Vector2.Distance(p.Pos, to) > near ? -1 : 0;
    }

    /// <summary>Walks to the stairs and up or down them, one step at a time. The floor counts as changed at the head of the flight.</summary>
    void Stairs(Person p, Building b, bool up, bool run)
    {
        var pl = PlanOf(b); if (pl.Levels < 2) { p.Level = 0; return; } var q = b.ToLocal(p.X, p.Y); if (!pl.OnStairs(q) && !(MathF.Abs(q.X - Layout.StairU) < 0.45f && (up ? q.Y > pl.Foot - 0.5f && q.Y <= pl.Foot : q.Y < pl.Head + 0.55f && q.Y >= pl.Head))) { if (Follow(p, b.ToWorld(Layout.StairU, up ? pl.Foot - 0.3f : pl.Head + 0.4f), run) == 0) return; q = b.ToLocal(p.X, p.Y); }
        if (p.Level == pl.Levels - 1 && pl.OnStairs(q)) p.Level--;
        p.Path = null; p.Running = run; var go = SpeedOf(p, run) * 0.72f * Dt; var v = q.Y + (up ? go : -go); if (up && v >= pl.Head) v = MathF.Max(v, pl.Head + 0.03f); else if (!up && q.Y >= pl.Head && v < pl.Head) v = MathF.Min(v, pl.Head - 0.03f); var at = b.ToWorld(Mx.MoveToward(q.X, Layout.StairU, go), v); p.X = at.X; p.Y = at.Y; p.Dir = Mx.TurnToward(p.Dir, b.DirOf(0, up ? 1 : -1), Dt * 14); p.Pose = Pose.Walk;
        if (up && v >= pl.Head) p.Level = Math.Min(p.Level + 1, pl.Levels - 1); else if (!up && q.Y >= pl.Head && v < pl.Head) p.Level = Math.Max(0, p.Level - 1);
    }

    public Layout PlanOf(Building b) { if (b.Plan is { } p) return p; p = b.Plan = new Layout(b); p.Ajar = b.Strong is { Gate: true }; if (b.Harm?.Fit is { } f) { if (f.Length == p.Items.Count) p.Refit(f); else b.Harm.Fit = null; } else if (p.Ajar) p.Refit(null); return p; }

    long _nodes0; // steps of searching done before this tick: whoever comes after a long search waits for the next one
    int Follow(Person p, Vector2 goal, bool run)
    {
        if (p.In < 0 && InMap((int)goal.X, (int)goal.Y) && (Block[Idx(goal.X, goal.Y)] & (byte)(Blk.Wall | Blk.Thing)) != 0) { int gx = (int)goal.X, gy = (int)goal.Y; if (NearestOpen(ref gx, ref gy, 7)) goal = new(gx + 0.5f, gy + 0.5f); } // beside the wall, not in it
        var here = p.Pos; if (Vector2.DistanceSquared(here, goal) < 0.09f) { if (p.Pose is Pose.Walk) p.Pose = Pose.Stand; return 1; }
        var slack = MathF.Max(0.55f, Vector2.Distance(here, goal) * 0.16f); if (p.Path == null || Vector2.DistanceSquared(p.PathGoal, goal) > slack * slack) // a moving quarry far off needs no new plan for every step it takes
        {
            List<Vector2> heard = null; var asked = Scouting && p.In < 0;
            if (asked) { if (!Inquire(p, here, goal, slack, out heard)) { if (p.Path == null) return 0; goto walk; } }
            else { if (p.Asked != null) { p.Asked.Dropped = true; p.Asked = null; } if (PathBudget-- <= 0 || PathNodes - _nodes0 > 9000) return 0; p.PathGoal = goal; p.PathI = 0; }
            if (p.In >= 0) { var b = Buildings[p.In]; var pl = PlanOf(b); p.Path = pl.Walk(p.Level, b.ToLocal(p.X, p.Y), b.ToLocal(goal.X, goal.Y)); for (var i = 0; i < p.Path.Count; i++) p.Path[i] = b.ToWorld(p.Path[i].X, p.Path[i].Y); }
            else { var t0 = System.Diagnostics.Stopwatch.GetTimestamp(); var nodes = PathNodes; _why.Clear(); if (Aloud && Vector2.Distance(here, goal) > 2500 && PathLog.Count < 4000) PathLog.Add($"SLOW 999.0 FAR {Vector2.Distance(here, goal):0} m {p.Doing} step {(p.Plan.Count > 0 ? p.Plan[0].K : 0)}"); p.Path = asked ? heard : Stroll(p, here, goal); if (PathLog.Count < 4000 && System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds is > 6 and var slow) PathLog.Add($"SLOW {slow:0.0} ms {PathNodes - nodes} nodes {p.Doing} {Vector2.Distance(here, goal):0} m: {string.Join(", ", _why)}"); { var key = p.Doing.Split(' ')[0] + (p.Path == null ? "!" : ""); var v = PathWho.GetValueOrDefault(key); PathWho[key] = (v.n + 1, v.nodes + PathNodes - nodes); if (p.Path == null && PathLog.Count < 4000) PathLog.Add($"{p.Name} {p.Doing} from {here.X:0},{here.Y:0} to {goal.X:0},{goal.Y:0} home {p.Home} ride {p.Riding}"); } Prof[7] += System.Diagnostics.Stopwatch.GetTimestamp() - t0; Prof[8]++; if (p.Path == null) { if (++p.PathFails > 2) { p.PathFails = 0; if (Wade(p, here, goal) is { } ford) { p.Path = ford; p.PathI = 0; return 0; } return -1; } p.NextThink = Time + 3; int x = (int)p.X, y = (int)p.Y; if (NearestOpen(ref x, ref y, 5)) { p.X = x + 0.5f; p.Y = y + 0.5f; } return 0; } p.PathFails = 0; }
        }
        walk: p.Running = run; var speed = SpeedOf(p, run); var left = speed * Dt; var far = p.Path.Count > 30;
        while (left > 0 && p.PathI < p.Path.Count)
        {
            var t = p.Path[p.PathI]; if (far && p.In < 0 && p.PathI > 4 && p.PathI < p.Path.Count - 6) { var q = p.Path[p.PathI + 1] - p.Path[p.PathI - 1]; if (q.LengthSquared() > 0.01f) { q = Vector2.Normalize(q); var lane = t + new Vector2(-q.Y, q.X) * p.Lane; if (Cost(Idx(lane.X, lane.Y), false) >= 0) t = lane; } }
            var d = t - here; var l = d.Length(); if (l > 0.05f) p.Dir = Mx.TurnToward(p.Dir, MathF.Atan2(d.Y, d.X), p.Driving >= 0 ? Dt * 5 : Dt * 14);
            if (l <= left) { here = t; left -= l; p.PathI++; } else { if (p.In < 0 && (Block[Idx(t.X, t.Y)] & (byte)(Blk.Wall | Blk.Fence)) != 0 && (Block[Idx(here.X, here.Y)] & (byte)(Blk.Wall | Blk.Fence)) == 0) { p.Path = null; break; } here = p.In < 0 ? Edge(here, d / l * left) : here + d / l * left; left = 0; }
        }
        p.X = here.X; p.Y = here.Y; p.Pose = p.Driving >= 0 ? Pose.Drive : p.Riding >= 0 ? Pose.Ride : Pose.Walk;
        if (p.In < 0) Trail(p);
        if (p.Path != null && p.PathI >= p.Path.Count) { p.Path = null; return Vector2.DistanceSquared(here, goal) < 40f ? 1 : -1; }
        return 0;
    }

    /// <summary>One step out of doors. Where it would cut the corner of a house or a rock it goes along the side instead.</summary>
    Vector2 Edge(Vector2 at, Vector2 step)
    {
        const byte no = (byte)(Blk.Wall | Blk.Thing | Blk.Fence); var to = at + step; if ((Block[Idx(to.X, to.Y)] & no) == 0 || (Block[Idx(at.X, at.Y)] & no) != 0) return to;
        var full = step.Length(); Vector2 x = new(to.X, at.Y), y = new(at.X, to.Y); var ox = MathF.Abs(step.X) > full * 0.12f && (Block[Idx(x.X, x.Y)] & no) == 0; var oy = MathF.Abs(step.Y) > full * 0.12f && (Block[Idx(y.X, y.Y)] & no) == 0;
        return ox && (!oy || MathF.Abs(step.X) >= MathF.Abs(step.Y)) ? x : oy ? y : to;
    }
    /// <summary>Whether somebody is up to the neck in it.</summary>
    bool Wet(Person p) { if (p.In >= 0) return false; var c = Idx(p.X, p.Y); return (Block[c] & (byte)Blk.Water) != 0 && (Pave)Paving[c] is not (Pave.Bridge or Pave.Rail); }
    /// <summary>Cut off by water, with no bridge anywhere near, and hungry, worn out, freezing or on the way home: then through it, where it is narrowest.</summary>
    List<Vector2> Wade(Person p, Vector2 a, Vector2 b)
    {
        /* a search that starts in the bend of a river runs all over the wrong side first, and gives up. From the other end the same way is easy to find */
        if (p.In < 0 && Vector2.Distance(a, b) is > 3 and < 1200 && !NoWay(b, a)) { if (Route(b, a) is { } back) { back = [.. back]; back.Reverse(); back.Add(b); return back; } Hopeless(b, a); }
        if (!(p.In < 0 && p.Driving < 0 && p.Plan.Count > 0 && p.Plan[0].K == Step.GoIn && Vector2.Distance(a, b) is > 3 and < 700 && (p.Food < 0.35f || p.Rest < 0.2f || p.Warm < 0.4f || p.Bleed > 0 || B(p.Home) is { } mine && Vector2.DistanceSquared(b, mine.DoorOut) < 36) && Parted(a, b))) return null;
        _ford = true; try { return FindPath(a, b, true, 40000, 3f); } finally { _ford = false; }
    }

    void Trail(Person p)
    {
        var c = Idx(p.X, p.Y); if (c == p.LastCell) return; p.LastCell = c;
        if (p.Riding >= 0) Tread(p.X, p.Y, 4); else if (p.Driving >= 0) { var q = new Vector2(-MathF.Sin(p.Dir), MathF.Cos(p.Dir)) * 0.8f; Tread(p.X + q.X, p.Y + q.Y, 6); Tread(p.X - q.X, p.Y - q.Y, 6); } else Tread(p.X, p.Y, 2);
    }

    public float SpeedOf(Person p, bool run)
    {
        var ground = p.In >= 0 ? 1 : Paving[Idx(p.X, p.Y)] != 0 ? 1.08f : 0.86f + Wear[Idx(p.X, p.Y)] / 255f * 0.2f; if (p.In < 0) ground *= 1 - Snow[CIdx(p.X, p.Y)] * (p.Boots switch { 0 => 0.38f, 3 => 0.34f, _ => 0.27f }); if (p.Boots == 0 && p.In < 0) ground *= 0.94f; if (p.In < 0) ground *= Bogged(p); if (p.Dry > 0.6f) ground *= Faint(p.Dry); if (p.Riding >= 0 && An(p.Riding) is { Thirst: > 0.6f } dry) ground *= Faint(dry.Thirst) * Faint(dry.Thirst);
        if (Wet(p)) ground *= 0.4f; if (p.Driving >= 0) return (Vehicles[p.Driving].Kind == VehicleKind.Automobile ? 11f : Vehicles[p.Driving].Kind == VehicleKind.Coach ? StageOn(p.Driving) is { } st && st.Bolt > Time ? 8.5f : CoachPace : 4.0f) * ground; if (p.Riding >= 0) return (run ? 9.5f : 6.4f) * ground;
        var age = p.Age(Day); var s = (run ? 4.5f : 2.0f + (p.Id % 7) * 0.05f) * (age < 12 ? 0.8f : age > 62 ? 0.75f : 1) * (p.Health < 40 ? 0.65f : 1) * (p.Rest < 0.1f ? 0.8f : 1) * (1 - p.Drunk * 0.3f); if (p.Plan.Count > 0 && p.Plan[0].K == Step.Wend) s = Math.Max(s, 3.2f); return s * ground * (p.Carrying > 60 ? 0.8f : 1);
    }

    public void Mount(Person p, Animal h) { if (h.Dead || h.Rider >= 0) return; p.Riding = h.Id; h.Rider = p.Id; h.Mood = Mood.Ridden; p.X = p.LastX = h.X; p.Y = p.LastY = h.Y; p.Dir = h.Dir; p.Path = null; if (p.IsPlayer) { using var served = As(p); Pace = 0; Vel = default; } }
    public void Dismount(Person p) { if (An(p.Riding) is { } h) { h.Rider = -1; h.Mood = Mood.Tethered; var s = new Vector2(-MathF.Sin(p.Dir), MathF.Cos(p.Dir)) * 1.6f; if (Cost(Idx(p.X + s.X, p.Y + s.Y), false) >= 0) { h.X = p.X + s.X; h.Y = p.Y + s.Y; } else { h.X = p.X; h.Y = p.Y; } h.LastX = h.X; h.LastY = h.Y; Settle(h, true); } p.Riding = -1; p.Path = null; }
    public void BoardWagon(Person p, Vehicle v) { if (v.Driver >= 0 || v.Gone) return; v.Driver = p.Id; p.Driving = v.Id; p.X = p.LastX = v.X; p.Y = p.LastY = v.Y; p.Dir = v.Dir; p.Path = null; if (p.IsPlayer) { using var served = As(p); Pace = Wheel = 0; Vel = default; } }
    public void LeaveWagon(Person p) { if (p.Driving >= 0) { var v = Vehicles[p.Driving]; v.Driver = -1; v.Speed = 0; if (p.IsPlayer) { using var served = As(p); Pace = Wheel = 0; Vel = default; foreach (var s in new[] { 1, -1 }) { var q = new Vector2(v.X, v.Y) + new Vector2(-MathF.Sin(v.Dir), MathF.Cos(v.Dir)) * 1.5f * s; if (Cost(Idx(q.X, q.Y), false) < 0) continue; p.X = p.LastX = q.X; p.Y = p.LastY = q.Y; break; } } } p.Driving = -1; p.Path = null; }

    void TickVehicles()
    {
        foreach (var v in Vehicles)
        {
            if (v.Gone) continue; v.LastX = v.X; v.LastY = v.Y; if (P(v.Driver) is { } d) { if (!d.Alive || d.Driving != v.Id) { v.Driver = -1; continue; } if (d.IsPlayer) continue; v.X = d.X; v.Y = d.Y; v.Dir = Mx.TurnToward(v.Dir, d.Dir, Dt * 4); v.Speed = Vector2.Distance(new(v.X, v.Y), new(v.LastX, v.LastY)) / Dt; } else v.Speed = 0;
        }
    }

    // ------------------------------------------------------------------ plans

    static PlanStep Go(Vector2 v, bool run = false) => new(Step.Go) { X = v.X, Y = v.Y, Run = run };
    static PlanStep In(int b, Spot s, int i = -1, bool run = false) => new(Step.GoIn) { A = b, B = (int)s, C = i, Run = run };
    static PlanStep Wait(float m, Pose pose = Pose.Stand, string text = null) => new(Step.Wait) { Dur = m, Pose = pose, Text = text };
    void Do(Person p, string doing, params PlanStep[] s) { p.Plan.Clear(); p.Plan.AddRange(s); p.Path = null; p.Doing = doing; }

    void Think(Person p)
    {
        p.NextThink = Time + R.F(1.5f, 5); p.Drawn = false; if (p.Driving >= 0 && !_owing.Contains(p.Id) && Hauls.Exists(h => h.State == HaulState.Carried && h.Carrier == p.Id && !h.Player)) _owing.Add(p.Id); /* with a load on board there is something to finish first */ if (p.Driving >= 0 && Vehicles[p.Driving] is { Kind: VehicleKind.Wagon } rig && !_owing.Contains(p.Id)) { if (p.FoeUntil < Time && p.Bleed <= 0 && B(rig.Biz) is { Ruined: false, Done: true } shed && Vector2.Distance(p.Pos, shed.Front) > 60 && R.Chance(0.9f)) { Do(p, "driving the wagon home", Go(shed.Front), new PlanStep(Step.LeaveWagon)); return; } LeaveWagon(p); } /* nobody leaves a wagon standing out in the country */ var h = Hour; var t = T(p.Town); var home = B(p.Home); var day = Day;
        if (p.JailUntil > Time) { if (p.Rest < 0.25f || Hour is >= 21 or < 6 && p.Rest < 0.9f) Do(p, "asleep in a cell", In(p.JailAt, Spot.Cell, p.Id % 3), new PlanStep(Step.Sleep) { Until = Time + 480 }); else Do(p, "serving time", In(p.JailAt, Spot.Cell, p.Id % 3), Wait(90, Pose.Sit)); return; } if (p.JailAt >= 0) { p.JailAt = -1; p.JailUntil = -1; }
        if (Meetings.Count > 0 && KeepMeeting(p)) return; if (Stages.Count > 0 && p.Gang < 0 && CrewThink(p)) return; if (p.Duty && p.Quarry < 0) p.Duty = false; if (p.Gang >= 0) { if (!Mine(p)) { GangThink(p); return; } if (OutfitThink(p)) return; }
        if (t == null) { p.Town = 0; return; } if (p.Navvy >= 0 && p.Health > 45 && p.Bleed <= 0 && NavvyThink(p)) return; if (t.Founder >= 0 && p.Health > 40 && p.Bleed <= 0 && Straggler(p, t)) return; if (_owing.Count > 0 && _owing.Contains(p.Id) && p.Bleed <= 0 && p.Health > 30 && Roadside(p, home)) return; if (_owing.Count > 0 && _owing.Contains(p.Id) && p.Food > 0.15f && p.Rest > 0.12f && Resume(p)) return;
        var kid = !p.Adult(day);
        // body first, and an empty stomach before anything a doctor can mend
        if (p.Food < 0.1f && p.Bleed <= 0 && p.Sick < 0.6f && Eat(p, t)) return;
        if (p.Bleed <= 0 && p.Health > 30 && SlotOf(p)?.Trade == Trade.Teamster && Fetch(p)) return;
        if (p.Health < 55 && !kid && p.Bleed <= 0 && p.Sick < 0.6f && (p.Food < 0.35f || p.Rest < 0.12f) && (Find(t.Id, BKind.Doctor) is not { } dr || Vector2.Distance(dr.Center, p.Pos) > 150)) { if (p.Food < 0.35f && Eat(p, t)) return; if (p.Rest < 0.12f && GoBed(p, t)) return; } // nobody worn out and hungry drags himself half a mile to have a bruise looked at
        if (p.Health < 55 && !kid || p.Sick > 0.45f || p.Bleed > 0) { if (SeeDoctor(p, t)) return; if (p.Health < 35) { if (GoBed(p, t)) return; } }
        // one's own hat, bowling down the street
        if (p.Hat == 0 && p.In < 0 && HatNear(p) is { } own && own.Whose == p.Id) { Do(p, "after a runaway hat", Go(new(own.X, own.Y), true), new PlanStep(Step.Don) { A = own.Id }); return; }
        // then the counter that would stand empty
        var job = B(p.Job); var slot = SlotOf(p); var struck = job != null && Strikes.Count > 0 && Strikes.ContainsKey(job.Id) && job.Biz.Owner != p.Id;
        if (!kid && !struck && job is { Biz.Closed: false } && slot != null && p.Rest > 0.09f && p.Health > 35 && (p.Food > 0.4f || p.Food > 0.15f && (Meal(p.Inv) != G.Count || Feeds(job.Kind) && MealOf(job) != G.Count && p.Money >= 12)) && Needed(p, job, slot)) { GoWork(p, job, slot); return; }
        if (p.Food < 0.55f && SlotOf(p)?.Trade == Trade.Teamster && Eat(p, t)) return; // a long road ahead
        if (p.Food < (home != null && p.In != home.Id && Vector2.DistanceSquared(home.Center, p.Pos) > 200 * 200 ? 0.55f : 0.40f) && Eat(p, t)) return;
        if (p.Rest < 0.12f && GoBed(p, t)) return; if (p.Hat == 0 && p.In < 0 && HatNear(p) is { } lost) { Do(p, "picking up a hat", Go(new(lost.X, lost.Y)), new PlanStep(Step.Don) { A = lost.Id }); return; }
        // trouble known to have happened gets reported
        if (kid) { KidDay(p, t, home, h); return; }
        if (p.Quarry >= 0 && (h is > 6 and < 23 || p.Rest > 0.5f) && HunterThink(p, t)) return; if (p.Ticket >= 0 && Leaving(p)) return;
        // Sunday service
        if (Cal.IsSunday(day) && h is >= 9 and < 11 && p.Pious > 0.4f && p.Rest > 0.2f && Find(t.Id, BKind.Church) is { } ch && p.Job != ch.Id && FreeUntil(p, h + 2.2f)) { Do(p, "at Sunday service", In(ch.Id, Spot.Seat), Wait(90 + R.F(0, 20), Pose.Sit)); return; }
        if (_awaited.Count > 0 && CallFor(p, t)) return;
        if (job != null && slot != null && !job.Biz.Closed)
        {
            if (struck && Picket(p, job)) return;
            if (!struck && p.Rest > 0.14f && OnShift(p, job, slot)) { GoWork(p, job, slot); return; }
        }
        else if (p.Job >= 0 && (job == null || slot == null || job.Biz.Closed)) p.Job = -1;
        if (p.Deputy && p.Job < 0 && h is > 8 and < 23 && p.Rest > 0.2f && Find(t.Id, BKind.Sheriff) is { Biz: not null } so) { p.Doing = "minding the street"; var duty = LawDuty(p, so) ?? [Go(so.DoorOut + new Vector2(R.F(-3, 3), R.F(-1, 1))), Wait(R.F(10, 25), Pose.Lean)]; Do(p, p.Doing, [.. duty]); return; }
        if (p.Food < 0.62f && h is (>= 5 and < 9) or (>= 12 and < 14) or (>= 17.5f and < 21) && Eat(p, t)) return;
        var bed = 22f; if (job is { Biz.Closed: false } && slot != null && Shift(job, slot, p) is var early && early.z > early.a) bed = Math.Clamp(early.a + 24 - 8.8f - Vector2.Distance(home?.Center ?? p.Pos, job.Center) * 0.0125f, 18.5f, 22);
        if ((h >= bed || h < 5.5f) && p.Rest < 0.86f || p.Rest < 0.2f || job is { Biz.Closed: false } && slot != null && Siesta(p, job, slot)) { if (GoBed(p, t)) return; }
        if (t.Alert >= 7 && SearchParty(p, t)) return;
        if (p.Money < 120 && Peddle(p)) return;
        if (Shopping(p, t, home) || Groom(p, t)) return;
        if (p.Job < 0 && h is > 6.5f and < 18) { if (Gig(p, t)) return; if (p.DaysJobless > (t.Founder >= 0 ? 30 : 11) && p.Money < 4000 && p.Aim == 0 && p.Navvy < 0 && !OwnsOpenBiz(p) && Homesick(p, t)) return; }
        if (Courting(p, t)) return;
        Leisure(p, t, home, h);
    }

    void KidDay(Person p, Town t, Building home, float h)
    {
        var age = p.Age(Day); if (age < 3) { if (home != null) Do(p, "being minded at home", In(home.Id, Spot.Seat), Wait(120, Pose.Sit)); p.Food = Math.Max(p.Food, 0.6f); return; }
        if (h is >= 8 and < 14.5f && age >= 5 && !Cal.IsSunday(Day) && Cal.Month(Day) is not (6 or 7) && Find(t.Id, BKind.School) is { } s && OpenNow(s)) { p.Skill[(int)Trade.Teacher] = Math.Min(0.5f, p.Skill[(int)Trade.Teacher] + 0.002f); Do(p, "at school", In(s.Id, Spot.Seat), Wait(120, Pose.Sit)); return; }
        if (h >= 20 || h < 6.5f) { if (GoBed(p, t)) return; }
        if (p.Food < 0.6f && Eat(p, t)) return; if (age >= 9 && (Errand(p, t) || Riverside(p, t, h))) return; if (home is { Done: true, Ruined: false } && (TempAt(p.Pos) < -2 || p.Warm < 0.5f)) { p.Fun = Math.Min(1, p.Fun + 0.2f); Do(p, "playing indoors", In(home.Id, Spot.Seat), Wait(R.F(30, 60), Pose.Sit)); return; } var c = home?.Front ?? new Vector2(t.CX, t.CY); p.Fun = Math.Min(1, p.Fun + 0.2f); var q = c + new Vector2(R.F(-14, 14), R.F(-14, 14)); Do(p, "playing", new PlanStep(Step.Go) { X = q.X, Y = q.Y, Run = true }, Wait(R.F(2, 12), R.Chance(0.3f) ? Pose.Crouch : Pose.Stand));
    }

    public Building Find(int town, BKind k, bool open = false)
    {
        foreach (var b in Buildings) if (b.Town == town && b.Kind == k && b.Done && (b.Biz == null || !b.Biz.Closed) && (!open || OpenNow(b))) return b; return null;
    }
    Building FindAny(Person p, BKind k) { Building best = null; var bd = float.MaxValue; foreach (var b in Buildings) if (b.Kind == k && Open(b)) { var d = Vector2.Distance(b.Center, p.Pos) + (b.Town == p.Town ? 0 : 400); if (d < bd) { bd = d; best = b; } } return best; }

    bool SeeDoctor(Person p, Town t)
    {
        var d = FindAny(p, BKind.Doctor); if (d == null || !OpenNow(d) || p.Money < 60 || Afoot(p.Pos, d.DoorOut) > (p.Bleed > 0 || p.Sick > 0.45f ? 2200 : 1100)) return false; // a day's walk would do more harm than the doctor could mend
        Do(p, "seeing the doctor", In(d.Id, Spot.Bed), Wait(35, Pose.Sleep, "doctor")); return true;
    }

    /// <summary>The doctor's treatment, when there is a doctor in. Medicine helps; so does skill.</summary>
    public string Treat(Person p, Building d)
    {
        Person doc = null; foreach (var s in d.Biz.Slots) if (P(s.Worker) is { Alive: true } q && q.In == d.Id) doc = q; if (doc == null) return "There is no doctor in.";
        var fee = Math.Min(p.Money, 80 + (long)(Ask(d, G.Medicine) / 2)); p.Money -= fee; Earn(d, fee); var med = Use(d.Stock, G.Medicine, 1); p.Bleed = 0; p.Health = Math.Min(Hale(p), p.Health + (med ? 45 : 20) * (0.6f + doc.Skill[(int)Trade.Doctor] * 0.6f)); p.Sick = Math.Max(0, p.Sick - (med ? 0.8f : 0.3f)); Know(p, doc, 0.12f, 0.1f); return med ? $"Dr. {doc.Last} patched you up for {Goods.Money(fee)}." : $"Dr. {doc.Last} did what could be done without medicine, for {Goods.Money(fee)}.";
    }

    static G Meal(int[] s) { foreach (var g in Goods.Food) if (s[(int)g] > 0) return g; return G.Count; }
    /// <summary>Something to eat that this place can still sell. What is promised to others does not count.</summary>
    G MealOf(Building b) { foreach (var g in Goods.Food) if (Free(b, g) > 0) return g; return G.Count; }
    /// <summary>Farms, pits and camps out in the country feed their own hands.</summary>
    static bool Feeds(BKind k) => k is BKind.Farm or BKind.Ranch or BKind.LumberCamp or BKind.Trapper or BKind.Foundry or BKind.Kiln or BKind.Sawmill or BKind.Mill or BKind.Distillery or BKind.Saloon or BKind.Hotel or BKind.Boarding or BKind.Store or BKind.Bakery or BKind.Station or BKind.Livery || Specs.IsMine(k) || Fronted(k);
    /// <summary>A meal from the stores at work, or failing that from the nearest shop, before hunger gets a hold.</summary>
    List<PlanStep> Provision(Person p, Building b)
    {
        if (Meal(p.Inv) != G.Count) return [new PlanStep(Step.Eat)]; if (p.Money < 12) return null; if (b != null && Feeds(b.Kind) && MealOf(b) is var g && g != G.Count) { p.Doing = "eating at work"; return [In(b.Id, Spot.Seat), new PlanStep(Step.Buy) { A = b.Id, B = (int)g, C = 2 }, new PlanStep(Step.Eat)]; }
        if (FarShop(p) is { } s && Vector2.Distance(s.Center, p.Pos) < 260) { p.Doing = "fetching something to eat"; return [In(s.Id, Spot.Customer), new PlanStep(Step.Buy) { A = s.Id, B = (int)MealOf(s), C = 5 }, new PlanStep(Step.Eat)]; } return null;
    }

    bool Eat(Person p, Town t)
    {
        var home = B(p.Home); if (Meal(p.Inv) != G.Count && p.In >= 0) { Do(p, "eating", new PlanStep(Step.Eat)); return true; }
        if (B(p.Job) is { } wk && home != wk && Vector2.Distance(wk.Center, p.Pos) < 60 && Feeds(wk.Kind) && MealOf(wk) != G.Count && p.Money > 12) { var l = Provision(p, wk); if (l != null) { Do(p, "eating at work", l.ToArray()); return true; } }
        if (home != null && p.In != home.Id && p.Money > 12 && Vector2.Distance(home.Center, p.Pos) is > 240 and var walk && FarShop(p, Math.Clamp(walk * 0.7f, 750, 3500)) is { } rd && Vector2.Distance(rd.Center, p.Pos) < Vector2.Distance(home.Center, p.Pos) * 0.7f) { Do(p, $"stopping at {rd.Biz.Name} for food", In(rd.Id, Spot.Customer), new PlanStep(Step.Buy) { A = rd.Id, B = (int)MealOf(rd), C = 4 }, new PlanStep(Step.Eat)); return true; }
        if (home != null && Meal(home.Stock) != G.Count) { Do(p, "eating at home", In(home.Id, Spot.Seat), new PlanStep(Step.Eat)); return true; }
        if (Meal(p.Inv) != G.Count) { Do(p, "eating", new PlanStep(Step.Eat)); return true; }
        if (t.Founder >= 0 && Mess(p, t)) return true;
        var kid = !p.Adult(Day); if (kid) { foreach (var id in new[] { p.Mother, p.Father }) if (P(id) is { Alive: true } m && m.Money > 0) { var s = FoodShop(p, t); if (s != null) { var g = MealOf(s); var c = Math.Min(m.Money, Ask(s, g)); m.Money -= c; Earn(s, c); if (Free(s, g) > 0) Move(s.Stock, p.Inv, g, 1); Do(p, "eating", new PlanStep(Step.Eat)); return true; } } }
        if (kid && p.Food < 0.3f && p.Money < 12) // no child goes hungry where somebody kind lives next door
        {
            Person good = null; var gs = 0.42f; foreach (var q in PeopleNear(p.X, p.Y, 220)) if (q.Alive && !q.IsPlayer && q.Gang < 0 && q.Town == p.Town && q.Adult(Day) && (q.Money > 300 || Meal(q.Inv) != G.Count) && q.Kind + (q.Home == p.Home && p.Home >= 0 ? 0.6f : 0) is var ks && ks > gs) { gs = ks; good = q; }
            if (good != null) { if (Meal(good.Inv) is var bite && bite != G.Count) { Move(good.Inv, p.Inv, bite, 1); Know(p, good, 0.2f, 0.15f); Do(p, "eating", new PlanStep(Step.Eat)); return true; } if (FoodShop(p, t) is { } s) { var g = MealOf(s); var c = Math.Min(good.Money, Ask(s, g) * 2); good.Money -= c; Earn(s, c); if (Free(s, g) > 0) Move(s.Stock, p.Inv, g, Math.Min(2, Free(s, g))); Know(p, good, 0.2f, 0.15f); Do(p, "eating", new PlanStep(Step.Eat)); return true; } }
        }
        // a hot meal out, for those who can pay
        if (p.Money > 120) foreach (var k in new[] { BKind.Saloon, BKind.Hotel }) if (Haunt(p, t, k) is { } e && MealOf(e) != G.Count && Vector2.Distance(e.Center, p.Pos) < 260) { Do(p, "having a meal", In(e.Id, Spot.Seat), new PlanStep(Step.EatOut) { A = e.Id }); return true; }
        if (p.Money > 8 && FoodShop(p, t) is { } sh) { Do(p, "buying food", In(sh.Id, Spot.Customer), new PlanStep(Step.Buy) { A = sh.Id, B = (int)MealOf(sh), C = home != null ? 4 : 2 }, new PlanStep(Step.Eat)); return true; }
        // the town looks after its own, a little, and the church hands it out
        if (p.Money < 25 && !kid && t.Treasury > 500 && Day - p.ReliefDay >= 2 && (Find(t.Id, BKind.Church) ?? Find(t.Id, BKind.TownHall)) is { Done: true, Ruined: false } parish && Vector2.Distance(parish.Center, p.Pos) < 420) { p.ReliefDay = Day; Do(p, "asking for help at the church", In(parish.Id, Spot.Customer), new PlanStep(Step.Relief) { A = t.Id }); return true; }
        // nothing in town: the next place with a full shelf, or the depot, however far it is
        if (p.Food < 0.26f && p.Money > 8 && !kid && FarShop(p) is { } fs) { Do(p, $"walking to {fs.Biz.Name} for food", In(fs.Id, Spot.Customer), new PlanStep(Step.Buy) { A = fs.Id, B = (int)MealOf(fs), C = 8 }, new PlanStep(Step.Eat)); return true; }
        if (p.Food < 0.08f && !kid && p.Job < 0 && !OwnsOpenBiz(p) && Pot(t) == 0 && !(WagonOf(t) is { } cart && Meals(cart.Cargo) > 0) && R.Chance(0.2f) && Homesick(p, t)) return true;
        if (p.Money < 12 && FishSupper(p, t)) return true;
        // nothing to eat and nothing to buy it with
        p.DaysHungry++; if (p.Food < 0.12f + t.Temper * 0.1f && p.Honest < 0.45f + t.Temper * 0.2f && p.Money < 10 && FoodShop(p, t, false) is { } v && R.Chance(0.3f)) { Do(p, "stealing food", In(v.Id, Spot.Customer), new PlanStep(Step.RobShop) { A = v.Id, C = 1 }); return true; }
        if (p.Food < 0.2f && p.Money < 15) foreach (var q in PeopleNear(p.X, p.Y, 30)) if (q != p && q.Alive && q.Kind + q.LikeOf(p.Id) > 0.75f && q.Money > 800 && !q.IsPlayer) { q.Money -= 40; p.Money += 40; Know(p, q, 0.25f, 0.1f); Say(q, "Here. Get yourself something to eat."); return true; }
        return false;
    }
    /// <summary>Somebody hungry on the road who passes a place that sells food goes in, then carries on with whatever it was.</summary>
    /// <summary>With a load to deliver nobody goes all the way home for supper or to bed: they eat where there is something to be had, and sleep by the wagon.</summary>
    bool Roadside(Person p, Building home)
    {
        if (p.In >= 0 || home != null && Vector2.DistanceSquared(home.Center, p.Pos) < 500 * 500) return false;
        if (p.Food < 0.4f)
        {
            if (Meal(p.Inv) != G.Count) { Do(p, "eating beside the road", new PlanStep(Step.Eat)); return true; }
            foreach (var h in Hauls) if (h.State == HaulState.Carried && h.Carrier == p.Id && T(B(h.To)?.Town ?? -1) is { Crate: not null } c && Pot(c) > 6 && Vector2.Distance(Kitchen(c), p.Pos) < 900) { Do(p, "eating by the fire", Go(Kitchen(c) + new Vector2(2, 1.6f)), new PlanStep(Step.Mess) { A = c.Id, B = 1, C = 3 }, new PlanStep(Step.Eat)); return true; }
            if (p.Money > 12 && FarShop(p, 3500) is { } s && (home == null || Vector2.Distance(s.Center, p.Pos) < Vector2.Distance(home.Center, p.Pos))) { Do(p, $"stopping at {s.Biz.Name} for food", In(s.Id, Spot.Customer), new PlanStep(Step.Buy) { A = s.Id, B = (int)MealOf(s), C = 6 }, new PlanStep(Step.Eat)); return true; }
        }
        if (p.Rest < 0.15f) { Do(p, "sleeping by the wagon", new PlanStep(Step.Sleep) { Until = Time + 360 }); return true; } return false;
    }
    /// <summary>A long haul takes more than a day, and nobody drives through two nights.</summary>
    void Drowsy(Person p) { if (p.Driving >= 0 && p.Bleed <= 0 && p.FoeUntil < Time && (p.Food > 0.15f || p.Rest < 0.03f && p.Food > 0.08f) && p.Plan[0].K == Step.Go && !p.Plan.Exists(s => s.K == Step.Sleep) && (B(p.Home) is not { } h || Vector2.DistanceSquared(h.Center, p.Pos) > 500 * 500)) { p.Plan.Insert(0, new PlanStep(Step.Sleep) { Until = Time + 360 }); p.Path = null; } }
    /// <summary>Somebody on foot who cannot go on lies down beside the road for a while, if what they are walking to is still far off.</summary>
    void Footsore(Person p)
    {
        if (p.Gang >= 0 && !p.Plan.TrueForAll(s => s.K is Step.Go or Step.GoIn or Step.Wait or Step.Eat or Step.Buy or Step.Sleep or Step.Hunt) || p.Bleed > 0 || p.FoeUntil > Time || p.Captor >= 0 || p.JailUntil > Time || p.Food < 0.06f || p.Riding >= 0 || p.Path == null || TempAt(p.Pos) < 2 || p.Plan[0].K is not (Step.Go or Step.GoIn or Step.TakeWagon) || p.Plan.Exists(s => s.K is Step.Escort or Step.Arrest or Step.Attack or Step.Stalk or Step.Bury) || Vector2.DistanceSquared(p.PathGoal, p.Pos) < 350 * 350) return;
        p.Plan.Insert(0, new PlanStep(Step.Sleep) { Until = Time + 300 }); p.Path = null;
    }
    /// <summary>A driver who had to leave the wagon somewhere goes back for it before anything else takes them home on foot.</summary>
    bool Fetch(Person p)
    {
        if (B(p.Job) is not { Ruined: false, Done: true } shed || p.Driving >= 0 || p.Riding >= 0) return false; var far = Vector2.Distance(p.Pos, shed.Front); if (far < 400) return false; Vehicle v = null; var bd = MathF.Min(600, far * 0.5f);
        foreach (var q in Vehicles) if (q.Biz == shed.Id && q.Kind == VehicleKind.Wagon && q.Driver < 0 && !q.Gone && Vector2.Distance(new(q.X, q.Y), p.Pos) is var d && d < bd) { bd = d; v = q; } if (v == null) return false;
        Do(p, "going back for the wagon", new PlanStep(Step.TakeWagon) { A = v.Id }, Go(shed.Front), new PlanStep(Step.LeaveWagon)); return true;
    }
    void Peckish(Person p)
    {
        if (p.Plan[0].K is not (Step.Go or Step.GoIn or Step.TakeWagon) || p.Money < 12 || p.Gang >= 0 && p.Bounty > 4000 || p.FoeUntil > Time || p.Captor >= 0 || Meal(p.Inv) != G.Count || p.Plan[0].K == Step.GoIn && p.Plan.Count > 1 && p.Plan[1].K is Step.Eat or Step.EatOut && B(p.Plan[0].A) is { } to && Vector2.Distance(to.Center, p.Pos) < 150 || p.Plan.Exists(x => x.K is Step.Buy or Step.BoardTrain or Step.Escort or Step.Arrest or Step.Attack or Step.Stalk or Step.Mourn)) return;
        var bd = p.Driving >= 0 && p.Food < 0.24f ? 1100f : p.Food < 0.14f ? 420f : 130f; var l = new List<(float, Building)>(); foreach (var b in Buildings) { if (b.Biz == null || b.Kind is not (BKind.Store or BKind.Bakery or BKind.Station or BKind.Farm) || Vector2.Distance(b.Center, p.Pos) is var d && d >= bd || !OpenNow(b) || !Staffed(b) || MealOf(b) is var g && (g == G.Count || Free(b, g) < 3)) continue; l.Add((d, b)); } if (l.Count == 0 || Nearest(p.Pos, l, bd * 1.5f) is not { } shop) return;
        var v = p.Driving; p.Path = null; var stop = new List<PlanStep> { In(shop.Id, Spot.Customer), new(Step.Buy) { A = shop.Id, B = (int)MealOf(shop), C = 4, Text = "maybe" }, new(Step.Eat) { Text = "maybe" } }; if (v >= 0) stop.Add(new(Step.TakeWagon) { A = v }); p.Plan.InsertRange(0, stop);
    }
    /// <summary>Somebody chilled through goes in at the nearest door with a stove behind it, thaws out, and then carries on with whatever it was. In such cold nobody is turned away.</summary>
    void Shiver(Person p)
    {
        var s = p.Plan[0]; if (s.Text == "thaw" || p.FoeUntil > Time || p.Captor >= 0 || p.JailUntil > Time || p.Plan.Exists(x => x.K is Step.Escort or Step.Arrest or Step.Attack or Step.Stalk) || s.K == Step.GoIn && B(s.A) is { Ruined: false } to && Vector2.Distance(to.Center, p.Pos) < 70) return;
        Building at = null; var bd = 700f; foreach (var b in Buildings)
        {
            if (!b.Done || b.Ruined || b.Project >= 0 || b.Harm is { Unfit: true } || Ours(b.Owner) || (p.Gang >= 0 ? b.Id != p.Home : b.Kind == BKind.Hideout)) continue;
            var d = Vector2.Distance(b.Center, p.Pos) * (b.Id == p.Home || b.Id == p.Job ? 0.6f : b.Biz != null || b.Kind == BKind.Church ? 1 : 1.4f); if (d < bd) { bd = d; at = b; }
        }
        if (at == null) return; var v = p.Driving; p.Path = null; s.Out = false; var stop = new List<PlanStep> { new(Step.GoIn) { A = at.Id, B = (int)(at.Biz != null ? Spot.Customer : Spot.Stand), C = -1, Run = true, Text = "thaw" }, Wait(s.K == Step.Sleep ? 240 : 55, Pose.Stand, "thaw") }; if (v >= 0) stop.Add(new(Step.TakeWagon) { A = v }); p.Plan.InsertRange(0, stop);
    }
    /// <summary>The children somebody has to dress, whose clothes are worn thinner than that.</summary>
    List<Person> Ragged(Person p, float under)
    {
        var l = new List<Person>(); foreach (var id in B(p.Home)?.Folk ?? []) if (P(id) is { Alive: true, IsPlayer: false } k && k != p && !k.Adult(Day) && k.Cloth < under && (k.Mother == p.Id || k.Father == p.Id || P(k.Mother) is not { Alive: true } && P(k.Father) is not { Alive: true })) l.Add(k); return l;
    }
    int ReliefStep(Person p, PlanStep s)
    {
        p.Pose = Pose.Talk; if (s.T < 6) return 0; var t = T(s.A); var kids = 0; foreach (var q in B(p.Home)?.Folk ?? []) if (P(q) is { Alive: true } c && !c.Adult(Day)) kids++; var sum = Math.Min(60 + 25 * kids, t.Treasury); t.Treasury -= sum; p.Money += sum; foreach (var q in PeopleNear(p.X, p.Y, 10)) if (q != p && q.In == p.In && q.Calling == Trade.Preacher) { Know(p, q, 0.2f, 0.1f); Say(q, "Nobody goes hungry if I can help it."); break; } return 1;
    }
    Building FoodShop(Person p, Town t, bool open = true) { Building best = null; var bd = float.MaxValue; foreach (var b in Buildings) { if (b.Town != t.Id || b.Biz == null || !Open(b) || open && !OpenNow(b) || b.Kind is not (BKind.Store or BKind.Bakery)) continue; var g = MealOf(b); if (g == G.Count || Free(b, g) <= 0) continue; var d = Vector2.Distance(b.Center, p.Pos); if (d < bd) { bd = d; best = b; } } return best; }

    Building FarShop(Person p, float within = 0) { var l = new List<(float, Building)>(); var bd = within > 0 ? within : T(p.Town) is { Founder: >= 0 } n && FoodShop(p, n, false) == null ? 2800f : 750f; foreach (var b in Buildings) { if (b.Biz == null || b.Kind is not (BKind.Store or BKind.Bakery or BKind.Station or BKind.Farm) || !OpenNow(b)) continue; var g = MealOf(b); if (g == G.Count || Free(b, g) < 3) continue; var d = Vector2.Distance(b.Center, p.Pos); if (d < bd) l.Add((d, b)); } return Nearest(p.Pos, l, bd * 1.5f); }

    bool GoBed(Person p, Town t)
    {
        var home = B(p.Home); if (home is { Done: true }) { var i = Math.Max(0, home.Folk.IndexOf(p.Id)); Do(p, "sleeping at home", In(home.Id, Spot.Bed, i), new PlanStep(Step.Sleep) { Until = Time + 600 }); return true; }
        if (p.Money > 250 && (Haunt(p, t, BKind.Hotel) ?? Haunt(p, t, BKind.Saloon)) is { } h && Vector2.Distance(h.Center, p.Pos) < 300) { Do(p, "taking a room", In(h.Id, Spot.Customer), new PlanStep(Step.Buy) { A = h.Id, B = -2 }, In(h.Id, Spot.Bed, p.Id % Math.Max(1, h.Spec.Beds)), new PlanStep(Step.Sleep) { Until = Time + 600 }); return true; }
        if (B(p.Ticket) is { Done: true, Ruined: false } depot && Vector2.Distance(depot.Center, p.Pos) < 400) { Do(p, "asleep in the waiting room", In(depot.Id, Spot.Seat), new PlanStep(Step.Sleep) { Until = Time + 480 }); return true; }
        if (t.Founder >= 0 && Vector2.Distance(p.Pos, new(t.CX, t.CY)) < 320) { Do(p, "sleeping in the camp", Go(Bunk(p, t)), new PlanStep(Step.Sleep) { Until = Time + 540 }); return true; }
        if ((Find(t.Id, BKind.Church) ?? Find(t.Id, BKind.Livery)) is { } c && Vector2.Distance(c.Center, p.Pos) < 300 && TempAt(p.Pos) < 9) { Do(p, "sleeping rough", In(c.Id, Spot.Stand), new PlanStep(Step.Sleep) { Until = Time + 480 }); return true; }
        Do(p, "sleeping rough", new PlanStep(Step.Sleep) { Until = Time + 420 }); return true;
    }

    bool Shopping(Person p, Town t, Building home)
    {
        if (p.Money < 40) return false; G want = G.Count; var n = 0;
        if (home != null && home.Biz?.Owner != -2) { int food = 0; foreach (var g in Goods.Food) food += home.Stock[(int)g] + p.Inv[(int)g]; var need = Math.Max(1, home.Folk.Count) * 3; if (food < need) { want = G.Bread; n = need * 2 - food; } else if (home.Stock[(int)G.Coal] < (TempAt(p.Pos) < 9 ? 2 : 1)) { want = G.Coal; n = TempAt(p.Pos) < 3 ? 7 : TempAt(p.Pos) < 9 ? 5 : 3; } else if (home.Stock[(int)G.Kerosene] < 1 && p.Money > 300) { want = G.Kerosene; n = 3; } else if (home.Stock[(int)G.Furniture] < Math.Min(4, home.Folk.Count + 1) && p.Money > 3500 && home.Owner == p.Id) { want = G.Furniture; n = 1; } }
        if (want == G.Count) { var cold = TempAt(p.Pos) < 8 || Cal.Month(Day) is 8 or 9; var thin = cold ? 0.42f : 0.16f; if (p.Money > (cold ? 300 : 450)) { n = Math.Min((p.Cloth < thin ? 1 : 0) + Ragged(p, thin).Count, (int)(p.Money / 270)); if (n > 0) want = G.Clothes; } } // everybody wants a sound coat before the snow
        if (want == G.Count) { want = Undressed(p, TempAt(p.Pos) < 11 || Cal.Month(Day) is 7 or 8 or 9); n = 1; }
        if (want == G.Count && p.Weapon == G.Count && p.Money > 4500 && (p.Brave > 0.5f || t.Fear > 0.4f) && p.Inv[(int)G.Revolver] == 0) { want = p.Money > 26000 && p.Id % 3 == 1 ? G.Auto : p.Money > 12000 && p.Id % 3 == 0 ? G.Quick : p.Money > 9000 && p.Id % 7 == 2 ? G.Long : p.Id % 5 == 1 ? G.Snub : p.Female || p.Id % 5 == 0 ? G.Derringer : G.Revolver; n = 1; }
        if (want == G.Count && Goods.IsGun(p.Weapon) && Rounds(p) < 12 && p.Money > 400) { want = Armoury.Feed(p.Weapon); n = 24; }
        if (want == G.Count && p.Money > 60000 && R.Chance(0.05f)) { want = G.Luxury; n = 1; } if (want == G.Count && p.Money > 6500 && R.Chance(0.05f) && Vanity(p) is var gem && gem != G.Count) { want = gem; n = 1; } if (want == G.Count && p.Thirst > 0.5f && p.Inv[(int)G.Tobacco] == 0 && R.Chance(0.1f) && p.Money > 200) { want = G.Tobacco; n = 1; } if (want == G.Count && p.Inv[(int)G.Newspaper] == 0 && R.Chance(0.1f) && Find(t.Id, BKind.News, true) is { } nw && Free(nw, G.Newspaper) > 0) { want = G.Newspaper; n = 1; }
        if (want == G.Count) return false;
        Building shop = null; var best = float.MaxValue; foreach (var b in Buildings) { if (b.Town != t.Id || b.Biz == null || !OpenNow(b)) continue; var g = want == G.Bread ? MealOf(b) : want; if (g == G.Count || !Stocks(b, g) || Free(b, g) <= 0 || b.Kind == BKind.Saloon) continue; var c = Ask(b, g) * (1 + Vector2.Distance(b.Center, p.Pos) / 400) * (1 + Odd(p, b) * 0.35f); if (want == G.Bread) c = c / Goods.Of(g).Meals; if (c < best) { best = c; shop = b; } }
        if (shop == null) return false; var good = want == G.Bread ? MealOf(shop) : want; var plan = new List<PlanStep> { In(shop.Id, Spot.Customer), new(Step.Buy) { A = shop.Id, B = (int)good, C = n } };
        if (want == G.Bread && n > 4 && R.Chance(0.4f) && (Free(shop, G.Eggs) > 1 ? G.Eggs : Free(shop, G.Milk) > 1 ? G.Milk : G.Count) is var fresh && fresh != G.Count) { plan[^1].C = n * 2 / 3; plan.Add(new(Step.Buy) { A = shop.Id, B = (int)fresh, C = Math.Max(1, n / 3) }); } else if (want == G.Bread && n > 4) foreach (var g in Goods.Food) if (g != good && Free(shop, g) > 0) { plan[^1].C = n / 2; plan.Add(new(Step.Buy) { A = shop.Id, B = (int)g, C = n / 2 }); break; }
        if (home != null) { plan.Add(In(home.Id, Spot.Work)); plan.Add(Wait(4, Pose.Work, "stow")); } Do(p, $"shopping for {Goods.Name(good).ToLowerInvariant()}", plan.ToArray()); return true;
    }

    /// <summary>Anyone out of work can earn the carriage fee on a waiting order.</summary>
    bool Gig(Person p, Town t)
    {
        if (Sky.Storm < 0.5f && p.Age(Day) < 62) { if (R.Chance(0.6f) && Scavenge(p, t)) return true; if (R.Chance(0.35f) && GradeGig(p, t)) return true; }
        if (p.Age(Day) < 60 && Sky.Storm < 0.5f && R.Chance(t.Founder >= 0 ? 0.85f : 0.4f)) for (var own = 1; own >= 0; own--) foreach (var pr in Projects) if (own == 0 || pr.Payer == p.Id) if (!pr.Done && pr.Town == t.Id && (pr.Budget > 60 || own == 1) && Vector2.Distance(B(pr.Building).Center, p.Pos) < 560 && !pr.Short(B(pr.Building).Stock, 0.02f)) { Do(p, $"hired on to build {NameOf(B(pr.Building))}", Go(B(pr.Building).Front), new PlanStep(Step.Build) { A = pr.Id, Until = Time + 200 }); return true; }
        foreach (var h in Hauls) { if (h.State != HaulState.Waiting || h.Far || h.Player || B(h.To).Town != t.Id && B(h.From).Town != t.Id || Time - h.Made < 30) continue; if (Vector2.Distance(B(h.From).Center, p.Pos) > 320 || Vector2.Distance(B(h.To).Center, p.Pos) > 420) continue; TakeHaul(p, h); return true; }
        return false;
    }
    /// <summary>Boys and girls carry small orders round to the shops after school and keep the pennies.</summary>
    bool Errand(Person p, Town t)
    {
        if (Sky.Storm > 0.5f || TempAt(p.Pos) < -4 || p.Rest < 0.25f) return false; foreach (var h in Hauls) if (h.State == HaulState.Waiting && !h.Far && !h.Player && Time - h.Made > 6 && h.Qty * Goods.Of(h.Good).Weight < 60 && B(h.To).Town == t.Id && Vector2.Distance(B(h.From).Center, p.Pos) < 260) { TakeHaul(p, h); return true; } return false;
    }
    void TakeHaul(Person p, Haul h) { h.State = HaulState.Taken; h.Carrier = p.Id; Do(p, $"carrying {Goods.Name(h.Good).ToLowerInvariant()} to {NameOf(B(h.To))}", HaulSteps(h)); }
    PlanStep[] HaulSteps(Haul h) { var to = B(h.To); return [In(h.From, Spot.Customer), new(Step.TakeCargo) { A = h.Id, Dur = 4 }, to.Project >= 0 || !to.Done ? Go(to.Front) : In(h.To, Spot.Customer), new(Step.GiveCargo) { A = h.Id, Dur = 3 }]; }
    public string NameOf(Building b) => b == null ? "nowhere" : b.Kind == BKind.Barn ? B(b.Farm) is { Biz: { } z } ? $"the barn of {z.Name}" : "the barn" : b.Biz != null ? b.Biz.Name : P(b.Owner) is { } o ? $"the {o.Last} {(b.Project >= 0 && !Falling(b) ? "building site" : "place")}" : b.Spec.Name.ToLowerInvariant();

    /// <summary>Whoever sets out on foot for a place half a day away or more buys something for the road first, where there is a shop.</summary>
    List<PlanStep> Packed(Person p, float far)
    {
        if (far < 900 || far > 1e6f || p.Money < 20 || p.Driving >= 0 || p.Riding >= 0) return []; var need = Math.Min(8, (int)(far / 1.33f / 1440 * 2.4f + 1.4f)) - Meals(p.Inv); if (need <= 0 || FarShop(p, 700) is not { } sh) return [];
        return [In(sh.Id, Spot.Customer), new PlanStep(Step.Buy) { A = sh.Id, B = (int)MealOf(sh), C = need }];
    }
    bool Homesick(Person p, Town t)
    {
        if (p.Id == t.Steward) return false;
        // out of work and out of luck: try another town, or take the train back East
        Town to = null; foreach (var o in Towns) if (o != t && o.Jobless < 4 && Local(new(o.CX, o.CY), p.Pos) && Afoot(p.Pos, new(o.CX, o.CY), 3600) < 3600 && (to == null || Vacancies(o) > Vacancies(to))) to = o;
        if (to != null && LineBetween(t, to) is { } line && CartOf(line) != null && p.Money > CoachFare(line) + 30 && Vacancies(to) > 1) { if (Board(p, t, to, 200) is not { } ride) { if (R.Chance(0.75f)) return false; } else { if (B(p.Home) is { } h0) h0.Folk.Remove(p.Id); p.Home = -1; p.Ticket = -1; p.Town = to.Id; p.DaysJobless = 0; Do(p, $"taking the coach to {to.Name}", ride, Go(new(to.CX + R.F(-10, 10), to.CY + R.F(-4, 4)))); return true; } }
        if (to != null && Vacancies(to) > 1 && Company(p, t, to)) return true;
        if (to != null && Vacancies(to) > 1 && R.Chance(0.6f)) { if (B(p.Home) is { } h) h.Folk.Remove(p.Id); p.Home = -1; p.Ticket = -1; p.Town = to.Id; p.DaysJobless = 0; Do(p, $"moving to {to.Name}", [.. Packed(p, Afoot(p.Pos, new(to.CX, to.CY))), Go(new(to.CX + R.F(-10, 10), to.CY + R.F(-4, 4)))]); return true; }
        if (p.Ticket >= 0) return Leaving(p); if (StopB.Count == 0 || !R.Chance(0.4f)) return false; p.Ticket = StopB.MinBy(b => Vector2.DistanceSquared(B(b).Center, p.Pos)); return Leaving(p);
    }
    int Vacancies(Town t) { var n = 0; foreach (var b in Buildings) if (b.Town == t.Id && b.Biz is { Closed: false } z && b.Done) foreach (var s in z.Slots) if (s.Worker < 0 && s.MinSkill < 0.15f) n++; return n; }

    void Leisure(Person p, Town t, Building home, float h)
    {
        p.Fun = Math.Min(1, p.Fun + 0.02f); if (HelpClear(p, t, h) || Riverside(p, t, h) || Correspond(p, t, h) || Outing(p, t, h)) return;
        if (h is >= 16 or < 1 && p.Money > 90 && (p.Thirst > 0.35f || p.Fun < 0.3f) && R.Chance(0.35f + p.Thirst * 0.5f) && Haunt(p, t, BKind.Saloon) is { } s)
        { Do(p, $"drinking at {s.Biz.Name}", In(s.Id, R.Chance(0.5f) ? Spot.Barstool : Spot.Seat), new PlanStep(Step.Drink) { A = s.Id }, Wait(R.F(20, 60), Pose.Sit), new PlanStep(Step.Drink) { A = s.Id }, Wait(R.F(10, 50), Pose.Sit)); return; }
        if (p.Company < 0.5f && R.Chance(0.5f)) { Person f = null; var bl = 0.12f; foreach (var kv in p.Rels) if (P(kv.Key) is { Alive: true } q && q.Town == p.Town && kv.Value.Like > bl && Vector2.Distance(q.Pos, p.Pos) < 180 && q.JailUntil < Time) { bl = kv.Value.Like; f = q; } if (f != null) { Do(p, $"visiting {f.Name}", new PlanStep(Step.Talk) { A = f.Id, Dur = R.F(10, 30) }); return; } }
        if (h is > 7 and < 20 && Sky.Rain < 0.3f && R.Chance(0.6f)) foreach (var pr in Projects) if (!pr.Done && pr.Payer == p.Id && pr.Town == t.Id && !pr.Short(B(pr.Building).Stock, 0.02f)) { Do(p, "building a place of their own", Go(B(pr.Building).Front), new PlanStep(Step.Build) { A = pr.Id, Until = Time + 120 }); return; }
        if (Graves.Count > 0 && R.Chance(0.02f)) foreach (var g in Graves) if (g.Town == t.Id && P(g.Person) is { } d && (d.Id == p.Mother || d.Id == p.Father || p.Rels.TryGetValue(d.Id, out var r) && r.Love > 0.5f)) { Do(p, $"at the grave of {d.Name}", Go(new(g.X, g.Y + 1.5f)), Wait(20, Pose.Pray)); return; }
        if (home != null && (h >= 20 || Sky.Rain > 0.2f || TempAt(p.Pos) < 3 || R.Chance(0.35f))) { Do(p, "resting at home", In(home.Id, Spot.Seat), Wait(R.F(40, 90), Pose.Sit)); return; }
        var st = t.Streets[R.I(Math.Min(2, t.Streets.Count))]; var k = R.F(4, st.Len - 4); var side = (R.Chance(0.5f) ? 1 : -1) * (st.Width / 2 + 2); var to = st.AlongX ? new Vector2(st.X0 + k, st.Y0 + side) : new Vector2(st.X0 + side, st.Y0 + k); if ((Block[Idx(to.X, to.Y)] & (byte)(Blk.Wall | Blk.Thing | Blk.Fence)) != 0) { int ox = (int)to.X, oy = (int)to.Y; if (NearestOpen(ref ox, ref oy, 6)) to = new(ox + 0.5f, oy + 0.5f); } to = new(MathF.Floor(to.X) + 0.3f + 0.4f * (to.X - MathF.Floor(to.X)), MathF.Floor(to.Y) + 0.3f + 0.4f * (to.Y - MathF.Floor(to.Y))); /* not with a shoulder in the wall */ Do(p, "taking the air", Go(to), Wait(R.F(6, 30), R.Chance(0.2f) ? Pose.Crouch : Pose.Stand));
    }

    // ------------------------------------------------------------------ doing. 0 still at it, 1 finished, -1 give up

    int Exec(Person p, PlanStep s)
    {
        if ((s.K is Step.Eat or Step.EatOut or Step.Wait || s.K == Step.Talk && s.C == 1) && p.In >= 0 && Buildings[p.In] is { Spec.Levels: > 1 } high && PlanOf(high).OnStairs(high.ToLocal(p.X, p.Y))) { if (s.K == Step.Talk && P(s.A) is { } other && other.In == p.In && PlanOf(high).OnStairs(high.ToLocal(other.X, other.Y))) return 1; Stairs(p, high, false, false); return 0; } // nobody has lunch or a chat halfway up the stairs
        switch (s.K)
        {
            case Step.Go:
            {
                var to = new Vector2(s.X, s.Y); if (!s.Out && p.In < 0) { s.Out = true; if (Saddle(p, to)) return 0; } var r = Travel(p, -1, 0, to, s.Run || p.FoeUntil > Time); if (r > 0 && p.Riding >= 0 && (p.Plan.Count < 2 || p.Plan[1].K is not (Step.Go or Step.GoIn or Step.Attack or Step.Rob))) Dismount(p); return r;
            }
            case Step.GoIn:
            {
                var b = B(s.A); if (b == null || b.Ruined) return -1; if (b.Project >= 0 || b.Harm is { Unfit: true } && p.JailUntil <= Time || p.In != b.Id && Shut(b) && p.Home != b.Id && p.Job != b.Id && !IsLaw(p)) { if (p.In >= 0 && p.In != b.Id) return Travel(p, -1, 0, b.Front, s.Run); return Vector2.Distance(p.Pos, b.Front) < 3 ? -1 : Travel(p, -1, 0, b.Front, s.Run); } if (!s.Out && p.In < 0) { s.Out = true; if (Saddle(p, b.DoorOut)) return 0; } var sp = PickSpot(b, (Spot)s.B, s.C, p); var r = Travel(p, b.Id, sp.Level, b.ToWorld(sp.U, sp.V), s.Run); if (r > 0) { p.Dir = b.DirOf(MathF.Cos(sp.Rot), MathF.Sin(sp.Rot)); p.Pose = sp.Pose == Pose.Stand ? Pose.Stand : sp.Pose; } return r;
            }
            case Step.Wait:
                if (s.Text == "doctor") { p.Pose = Pose.Sleep; if (s.T < s.Dur) return 0; if (B(p.In) is { Kind: BKind.Doctor } d) Treat(p, d); return 1; }
                if (s.Text == "ambush" && R.Chance(0.05f)) { TryAmbush(p); if (p.Plan[0] != s) return 0; } if (s.Text == "stow") Stow(p); p.Pose = s.Pose; if (s.Pose == Pose.Sit) p.Rest = Math.Min(1, p.Rest + Dt * 0.0002f); if (s.Pose == Pose.Pray) p.Company = Math.Min(1, p.Company + Dt * 0.004f); return s.T >= s.Dur ? 1 : 0;
            case Step.Work: return WorkStep(p, s);
            case Step.Eat:
            {
                p.Pose = Pose.Eat; if (s.T < 8) return 0; Stow(p); var home = B(p.In); var st = home != null && home.Id == p.Home && Meal(home.Stock) != G.Count ? home.Stock : p.Inv; var g = Meal(st); if (g == G.Count) return -1;
                Use(st, g, 1); p.Food = Math.Min(1, p.Food + 0.46f * Goods.Of(g).Meals); p.DaysHungry = 0; if (p.Food < 0.6f && Meal(st) != G.Count) { s.T = 0; return 0; }
                if (st != p.Inv && p.Adult(Day)) { var packed = 0; var left = 0; foreach (var q in Goods.Food) { packed += p.Inv[(int)q]; left += st[(int)q]; } while (packed < 3 && left > home.Folk.Count * 2 && Meal(st) is var pk && pk != G.Count) { Move(st, p.Inv, pk, 1); packed++; left--; } } return 1; // and a little to take along
            }
            case Step.EatOut:
            {
                p.Pose = Pose.Eat; if (s.T < 18) return 0; var b = B(s.A); var g = b == null ? G.Count : MealOf(b); if (g == G.Count || b.Biz.Closed) return -1; var c = Ask(b, g) * 3 / 2 + 8; if (p.Money < c) return -1; p.Money -= c; Earn(b, c); Use(b.Stock, g, 1); p.Food = Math.Min(1, p.Food + 0.6f * Goods.Of(g).Meals); p.Fun = Math.Min(1, p.Fun + 0.12f); return 1;
            }
            case Step.Drink:
            {
                p.Pose = Pose.Drink; if (s.T < 9) return 0; var b = B(s.A); if (b?.Biz == null || b.Biz.Closed || b.Stock[(int)G.Whiskey] <= 0) return -1; var c = Math.Max(4, Ask(b, G.Whiskey) / 3); if (p.Money < c) return -1; p.Money -= c; Earn(b, c); if (R.Chance(0.25f)) Use(b.Stock, G.Whiskey, 1);
                p.Drunk = Math.Min(1, p.Drunk + 0.16f); p.Fun = Math.Min(1, p.Fun + 0.2f); p.Company = Math.Min(1, p.Company + 0.1f); if (p.Drunk > 0.45f && p.Temper > 0.6f - Bitter(p) * 0.3f && R.Chance(0.05f + Bitter(p) * 0.1f)) Brawl(p); return 1;
            }
            case Step.Buy: return BuyStep(p, s);
            case Step.Sleep:
            {
                p.Pose = Pose.Sleep; p.Rest = Math.Min(1, p.Rest + Dt / 460f); if (p.In < 0 && Sky.Rain > 0.3f && R.Chance(0.002f)) return 1; var h = Hour; if (p.Food < 0.08f || p.Rest > 0.45f && p.Job >= 0 && Due(20, p.Id) && B(p.Job) is { Biz.Closed: false } wk && SlotOf(p) is { } sl && Needed(p, wk, sl)) return 1; return p.Rest >= 0.99f && h is > 5 and < 21 || Time > s.Until && h is > 5 and < 21 ? 1 : 0;
            }
            case Step.TakeCargo:
            {
                var h = HaulBy(s.A); if (h != null && s.T >= s.Dur && s.B >= 0) WagonMail(Vehicles[s.B], B(h.From), true, B(h.To)); if (h == null || h.State != HaulState.Taken || h.Carrier != p.Id) return -1; p.Pose = Pose.Work; if (s.T < s.Dur) return 0; var into = p.Driving >= 0 ? Vehicles[p.Driving].Cargo : s.B >= 0 ? Vehicles[s.B].Cargo : p.Inv; if (!TakeCargo(h, into)) { p.Plan.RemoveAll(x => x != s && x.A == h.Id && x.K == Step.GiveCargo); return s.B >= 0 ? 1 : -1; } return 1;
            }
            case Step.GiveCargo:
            {
                var h = HaulBy(s.A); if (h == null || h.State != HaulState.Carried) return 1; p.Pose = Pose.Work; if (s.T < s.Dur) return 0; if (s.B >= 0) WagonMail(Vehicles[s.B], B(h.To), false, null); var from = s.B >= 0 ? Vehicles[s.B].Cargo : p.Inv; if (T(B(h.To)?.Town ?? -1) is { Founder: >= 0 } camp && p.Food < 0.6f && Meals(p.Inv) < 2 && WagonOf(camp) is { } pot && Meals(pot.Cargo) > 4 && Vector2.Distance(p.Pos, new(pot.X, pot.Y)) < 200) for (var k = 0; k < 2; k++) Move(pot.Cargo, p.Inv, Meal(pot.Cargo), 1); /* whoever comes this far with a load is given something to eat */ var fee = GiveCargo(h, from); if (B(p.Job) is { Biz: not null } j && s.B >= 0) Earn(j, fee); else p.Money += fee; return 1;
            }
            case Step.Drill: return DrillStep(p, s); case Step.Fell: return FellStep(p, s); case Step.Buck: return BuckStep(p, s);
            case Step.Plot: return PlotStep(p, s);
            case Step.Fence: return FenceStep(p, s);
            case Step.Build:
            {
                var pr = Projects[s.A]; if (pr.Done) return 1; var b = B(pr.Building); if (s.B < 0) { s.B = R.I(100); } var q = b.ToWorld(1 + s.B % (b.W - 1), s.B % 2 == 0 ? -1.2f : -1.2f); if (Vector2.Distance(p.Pos, q) > 1.2f) { if (s.C > 0 && Time > s.Until) return 1; var r = Travel(p, -1, 0, q, false); if (r > 0) { s.B = R.I(100); if (Time > s.Until) return 1; } return r < 0 ? -1 : 0; } /* the new place may be blocked: then another one */
                p.Pose = Pose.Hammer; p.Dir = b.DirOf(0, 1); s.C++; if (s.C % 13 == 0) Emit(Fxk.Hammer, p.X, p.Y); var yard = B(p.Job) is { Kind: BKind.Carpenter } y ? y : null; if (yard == null && pr.Payer != p.Id && (int)(s.C * Dt / 30) != (int)((s.C - 1) * Dt / 30) && pr.Budget >= 5) { pr.Budget -= 5; p.Money += 5; } if (!BuildWork(pr, Dt * (0.8f + p.Skill[(int)Trade.Carpenter] * 0.5f), yard)) return 1; if (s.C % 400 == 399) s.B = R.I(100); return Time > s.Until ? 1 : 0;
            }
            case Step.Talk:
            {
                var o = P(s.A); if (o is not { Alive: true }) return 1; if (s.C == 0) { if (s.T > 150) return 1; if (o.In != p.In || o.Level != p.Level || Vector2.Distance(o.Pos, p.Pos) > 2.2f) { if (o.Pose == Pose.Sleep) return 1; var r = Travel(p, o.In, o.Level, o.Pos, false); return r < 0 ? -1 : 0; } s.C = 1; s.T = 0; Chat(p, o); if (p.Hat > 0 && p.LikeOf(o.Id) > -0.2f) Gesture(p, Gest.TipHat, 1.1f); else if (p.LikeOf(o.Id) > 0.3f) Gesture(p, Gest.Wave, 1.2f); }
                p.Pose = Pose.Talk; p.Dir = MathF.Atan2(o.Y - p.Y, o.X - p.X); if (!o.IsPlayer && o.Pose is Pose.Stand) o.Dir = p.Dir + MathF.PI; if (Vector2.Distance(o.Pos, p.Pos) > 5) return 1; return s.T > s.Dur ? 1 : 0;
            }
            case Step.Attack: return AttackStep(p, s);
            case Step.Hunt: return HuntAnimal(p, s);
            case Step.Mount: { var a = An(s.A); if (a == null || a.Dead || a.Rider >= 0) return 1; if (Vector2.Distance(a.Pos, p.Pos) > 2) { if (s.T > 140) return 1; var r = Travel(p, -1, 0, a.Pos, false); return r < 0 ? 1 : 0; } Mount(p, a); return 1; }
            case Step.Dismount: Dismount(p); return 1;
            case Step.TakeWagon: { var v = Vehicles[s.A]; if (v.Gone || v.Driver >= 0) return -1; if (p.In >= 0 || Vector2.Distance(new(v.X, v.Y), p.Pos) > 3.5f) { var r = Travel(p, -1, 0, new(v.X, v.Y), false); return r < 0 ? -1 : 0; } BoardWagon(p, v); return 1; }
            case Step.LeaveWagon: LeaveWagon(p); return 1; case Step.Load: return LoadStep(p, s); case Step.Tip: return TipStep(p, s); case Step.Burn: return BurnStep(p, s); case Step.Clear: return ClearStep(p, s);
            case Step.Unload: if (s.C == 2) { foreach (var g in new[] { G.Glass, G.Nails }) if (B(s.A) is { } bq && p.Inv[(int)g] > 0) Move(p.Inv, bq.Stock, g, p.Inv[(int)g]); return 1; } if (s.C == 1 && B(s.A) is { Project: >= 0 } bs) { var pr = Projects[bs.Project]; var c = Math.Min(pr.Budget, p.Inv[(int)G.Stone] * 6 + p.Inv[(int)G.Log] * 10); pr.Budget -= c; p.Money += c; } return Unload(p, B(s.A), s.B == 1); case Step.Mess: return MessStep(p, s); case Step.Glean: return GleanStep(p, s);
            case Step.Collect:
            {
                var d = P(s.A); if (d == null || d.Buried || !d.Dead) return 1; if (p.In != d.In || p.Level != d.Level || Vector2.Distance(p.Pos, d.Pos) > 1.8f) { var r = Travel(p, d.In, d.Level, d.Pos, false); return r < 0 ? -1 : 0; } p.Pose = Pose.Crouch; if (s.T < 8) return 0; d.Buried = true; s.C = 1; return 1;
            }
            case Step.Bury: return BuryStep(p, s);
            case Step.BoardTrain: p.Pose = Pose.Stand; if (p.Food < 0.2f && Meal(p.Inv) == G.Count) return 1; return s.T > s.Dur ? 1 : 0;
            case Step.Say: Say(p, s.Text); return 1;
            case Step.Rob: return RobStep(p, s);
            case Step.RobShop: return RobShopStep(p, s);
            case Step.Extort: return ExtortStep(p, s);
            case Step.Report: { p.Pose = Pose.Talk; if (s.T < 5) return 0; if (s.B == 1) { if (Me.MaskBounty > 0) Unmask(p, $"{p.Name} saw your face and went straight to the law."); return 1; } if (Me.Raid is { } rd && rd.Deeds.Contains(s.A)) Tell(p); else LawLearns(Events[s.A], T(p.Town)); Say(p, T(p.Town)?.Police == true ? "Officer! Come quick!" : "Sheriff! You have to come quick!"); return 1; }
            case Step.Stoop: return StoopStep(p, s); case Step.Grade: return GradeStep(p, s); case Step.Provision: return ProvisionStep(p, s); case Step.Ration: return RationStep(p, s); case Step.Track: return TrackStep(p, s); case Step.Douse: return DouseStep(p, s); case Step.Beat: return BeatStep(p, s); case Step.Relief: return ReliefStep(p, s); case Step.Raise: return RaiseStep(p, s); case Step.Hook: return HookStep(p, s); case Step.Lighter: return LighterStep(p, s); case Step.Breaker: return BreakerStep(p, s); case Step.Drove: return DroveStep(p, s); case Step.Rail: return RailStep(p, s); case Step.Tend: return TendStep(p, s); case Step.Fodder: return FodderStep(p, s); case Step.Escort: return EscortStep(p, s); case Step.Inspect: return InspectStep(p, s); case Step.TryDoor: return TryDoorStep(p, s); case Step.Barrier: return BarrierStep(p, s); case Step.Search: return SearchStep(p, s); case Step.Peddle: return PeddleStep(p, s); case Step.Don: return DonStep(p, s); case Step.Shear: return ShearSit(p, s); case Step.Hearth: return HearthStep(p, s); case Step.AskAbout: return AskStep(p, s); case Step.Stalk: return StalkStep(p, s); case Step.BuyNag: return BuyNagStep(p, s);
            case Step.Arrest: return ArrestStep(p, s); case Step.Unlock: return UnlockStep(p, s);
            case Step.Floor: return FloorStep(p, s); case Step.Door: return DoorStep(p, s); case Step.Back: return BackStep(p, s);
            case Step.Pave:
            {
                var t = T(p.Town); var hall = B(p.Job); var st = t == null ? null : StreetToPave(t); if (st == null || hall == null || hall.Stock[(int)G.CutStone] < 4) return 1; var q = st.AlongX ? new Vector2(st.X0 + st.PavedTo, st.Y0 + (p.Id % 5) - 2) : new Vector2(st.X0 + (p.Id % 5) - 2, st.Y0 + st.PavedTo); if (Vector2.Distance(p.Pos, q) > 2.5f) { var r = Reach(p, s, q, 2.5f); return r < 0 ? -1 : 0; }
                p.Pose = Pose.Crouch; if (R.Chance(0.02f)) Emit(Fxk.Hammer, p.X, p.Y); if (s.T < 7) return 0; if (!PaveStep(t, hall)) return 1; s.T = 0; return ++s.C > 14 ? 1 : 0;
            }
            case Step.Lamp: { var t = T(p.Town); if (Vector2.Distance(p.Pos, new(s.X, s.Y)) > 2.2f) { var r = Reach(p, s, new(s.X, s.Y), 2.2f); return r < 0 ? -1 : 0; } p.Pose = Pose.Hammer; if (s.T < 40) return 0; if (B(p.Job) is { } hall && Use(hall.Stock, s.B == 0 ? G.GasLamp : G.StreetLamp, 1)) SetLamp(t, hall, new(s.X, s.Y), s.A, s.B != 0); return 1; }
            case Step.Angle: return AngleAway(p, s); case Step.Pan: return PanAway(p, s); case Step.Vend: return VendStep(p, s); case Step.Wend: return WendStep(p, s); case Step.Splice: return SpliceStep(p, s); case Step.Post: return PostStep(p, s); case Step.Stage: return StageStep(p, s); case Step.Ride: return RideStep(p, s);
            case Step.Forage: { if (Vector2.Distance(p.Pos, new(s.X, s.Y)) > 1.5f) { var r = Reach(p, s, new(s.X, s.Y), 1.5f); return r < 0 ? -1 : 0; } p.Pose = Pose.Crouch; if (s.T < 14) return 0; var c = CIdx(p.X, p.Y); if (Grass[c] > 0.2f && Moist[c] > 0.12f) { Make(p.Inv, G.Herbs, 1 + R.I(3)); Grass[c] -= 0.01f; } return 1; }
            case Step.Slaughter: { var a = An(s.A); if (a == null || a.Dead && a.MeatLeft <= 0) return 1; if (Vector2.Distance(p.Pos, a.Pos) > 1.8f) { var r = Reach(p, s, a.Pos, 1.8f); if (r < 0 && a.Dead) a.MeatLeft = Math.Min(a.MeatLeft, 4); return r < 0 ? -1 : 0; } p.Pose = Pose.Crouch; if (!a.Dead) KillAnimal(a, p.Id); if (s.T < 18) return 0; Bagged(a); Make(p.Inv, G.Meat, a.MeatLeft); Make(p.Inv, G.Hide, a.HideLeft); a.MeatLeft = a.HideLeft = 0; RemoveAnimal(a); return 1; }
            case Step.Feed: { if (B(p.Job) is not { } b) return 1; p.Pose = Pose.Dig; if (s.T < 15) return 0; if (Use(b.Stock, G.Hay, Math.Min(6, b.Stock[(int)G.Hay]))) foreach (var a in AnimalsNear(b.Center.X, b.Center.Y, 100)) if (a.OwnerBiz == b.Id) a.Food = Math.Min(1, a.Food + 0.25f); return 1; }
            case Step.PutSign: { var r0 = Roads[s.A]; var q = r0.P(Math.Min(r0.N - 1, 22)); if (Vector2.Distance(p.Pos, q) > 3) { var r = Reach(p, s, q, 3); return r < 0 ? -1 : 0; } p.Pose = Pose.Hammer; if (s.T < 12) return 0; PlantSign(r0, T(p.Town)); return 1; }
            default: return 1;
        }
    }

    bool Saddle(Person p, Vector2 to)
    {
        if (p.In >= 0 || p.Riding >= 0 || p.Driving >= 0 || Vector2.Distance(p.Pos, to) < 130) return false;
        if (An(p.Horse) is not { Dead: false, Rider: < 0 } h || Vector2.Distance(h.Pos, p.Pos) > Math.Max(45, Vector2.Distance(p.Pos, to) * 0.25f)) return false; p.Plan.Insert(0, new PlanStep(Step.Mount) { A = h.Id }); return true;
    }

    SpotItem PickSpot(Building b, Spot k, int idx, Person p)
    {
        var l = PlanOf(b); var n = 0; foreach (var s in l.Spots) if (s.Kind == k) n++; if (n == 0) return l.Spots[p.Id % l.Spots.Count];
        var want = ((idx >= 0 ? idx : p.Id) % n + n) % n; var start = want; SpotItem fall = null;
        for (var t = 0; t < n; t++)
        {
            var i = (start + t) % n; var c = 0; foreach (var s in l.Spots) if (s.Kind == k && c++ == i) { fall ??= s; var w = b.ToWorld(s.U, s.V); var taken = false; if (idx < 0) foreach (var q in PeopleNear(w.X, w.Y, 0.5f)) if (q != p && q.In == b.Id && q.Level == s.Level && q.Alive) { taken = true; break; } if (!taken) return s; break; }
        }
        return fall;
    }

    void Stow(Person p)
    {
        if (p.In < 0 || p.In != p.Home) return; var h = B(p.Home); foreach (var g in new[] { G.Bread, G.Meat, G.Vegetables, G.Eggs, G.Milk, G.Fish, G.Canned, G.Coal, G.Kerosene, G.Furniture, G.Luxury }) if (p.Inv[(int)g] > 0) Move(p.Inv, h.Stock, g, p.Inv[(int)g]);
    }

    int BuyStep(Person p, PlanStep s)
    {
        p.Pose = Pose.Talk; var b = B(s.A); if (b?.Biz == null || b.Biz.Closed) return -1; if (s.T < 4) return 0;
        if (s.B == -2) { var rent = b.Kind == BKind.Hotel ? 90 : 45; if (p.Money < rent) return -1; p.Money -= rent; Earn(b, rent); return 1; }
        if (!Staffed(b) && s.T < 25) return 0; if (!Staffed(b)) { if (p.Town >= 0) T(p.Town).Fear += 0.0005f; return -1; } var g = (G)s.B; var n = Sell(b, p, g, s.C); if (n == 0) return -1;
        if (g == G.Clothes) for (var i = 0; i < n; i++) { var who = p.Cloth < 0.5f ? p : Ragged(p, 0.6f).MinBy(k => k.Cloth); if (who == null) { if (i > 0) break; who = p; } Use(p.Inv, g, 1); who.Cloth = 1; if (R.Chance(0.5f)) { who.Shirt = (byte)R.I(16); who.Pants = (byte)R.I(8); } } if (Goods.IsGun(g)) { p.Weapon = g; } if (Garb.Is(g)) PutOn(p, g); if (g == G.Luxury) p.Fun = 1; if (g == G.Newspaper) { ReadPaper(p); }
        foreach (var w in b.Biz.Slots) if (P(w.Worker) is { Alive: true } c && c.In == b.Id) { Know(p, c, 0.015f, 0.01f); break; } return 1;
    }
}
