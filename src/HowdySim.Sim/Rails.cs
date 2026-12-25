using System.Numerics;
using System.Text.Json.Serialization;
namespace HowdySim.Sim;

/// <summary>
/// The railroad. A short line has one train that goes one way and comes back the other. A long one has several, and since
/// there is only a single pair of rails they meet at the stations: whoever goes west takes the siding, and nobody leaves
/// for a stretch of line that somebody is coming down.
/// </summary>
public sealed partial class World
{
    public float RailLen; float[] _rs;
    public void IndexRail() { _rs = new float[RailX.Count]; for (var i = 1; i < RailX.Count; i++) _rs[i] = _rs[i - 1] + Vector2.Distance(new(RailX[i], RailY[i]), new(RailX[i - 1], RailY[i - 1])); RailLen = _rs.Length > 0 ? _rs[^1] : 0; _railBy.Clear(); for (var i = 0; i + 1 < RailX.Count; i++) { var k = i; Across(RailX[i], RailY[i], RailX[i + 1], RailY[i + 1], 64, q => { if (!_railBy.TryGetValue(q, out var l)) _railBy[q] = l = new(); l.Add(k); }); } }
    public (Vector2 p, float dir) RailAt(float s)
    {
        if (RailX.Count < 2) return (default, 0); s = Math.Clamp(s, -400, RailLen + 400); var i = Array.BinarySearch(_rs, s); if (i < 0) i = ~i - 1; i = Math.Clamp(i, 0, _rs.Length - 2); var a = new Vector2(RailX[i], RailY[i]); var b = new Vector2(RailX[i + 1], RailY[i + 1]); var l = Math.Max(0.01f, _rs[i + 1] - _rs[i]); return (a + (b - a) * ((s - _rs[i]) / l), MathF.Atan2(b.Y - a.Y, b.X - a.X));
    }
    /// <summary>The pieces of the line that pass within sixty-four metres of a tile, and from where to where along it a piece goes.</summary>
    public IReadOnlyList<int> RailsIn(int tx, int ty) => _railBy.TryGetValue(PKey(tx, ty), out var l) ? l : [];
    public (float a, float b) RailSpan(int i) => (_rs[i], _rs[i + 1]);
    /// <summary>How high the bed of the line lies there, as the land was made for it.</summary>
    public float RailTop(float s) { s = Math.Clamp(s, 0, RailLen); var i = Array.BinarySearch(_rs, s); if (i < 0) i = ~i - 1; i = Math.Clamp(i, 0, _rs.Length - 2); return Mx.Lerp(RailH[i], RailH[i + 1], (s - _rs[i]) / Math.Max(0.01f, _rs[i + 1] - _rs[i])); }
    /// <summary>Metres to the rails, if they are anywhere within sixty-four.</summary>
    public float NearRail(float x, float y) { var d = float.MaxValue; if (_railBy.TryGetValue(PKey(Math.Clamp((int)x >> 6, 0, TileN - 1), Math.Clamp((int)y >> 6, 0, TileN - 1)), out var l)) foreach (var i in l) { d = Math.Min(d, Vector2.DistanceSquared(new(x, y), new(RailX[i], RailY[i]))); if (Siding(_rs[i]) is > 0 and var o) d = Math.Min(d, Vector2.DistanceSquared(new(x, y), new(RailX[i], RailY[i] + o))); } return d < float.MaxValue ? MathF.Sqrt(d) : d; }

    /// <summary>Trains beside the first, on a line too long for one of them to serve every town in time.</summary>
    public List<Train> Others = new();
    [JsonIgnore] public int TrainN => 1 + Others.Count;
    public Train TrainNo(int i) => i <= 0 || i > Others.Count ? Train : Others[i - 1];
    /// <summary>How fast a train goes in open country, in metres a minute. On a short line it hardly gets going.</summary>
    [JsonIgnore] public float Cruise => RailLen < 6000 ? 13 : 28;
    /// <summary>How far a train reaches from the front of the engine to the last car, and where along the platform it stops.</summary>
    const float TrainLong = 73, Pulled = 14, SideOff = 4.4f, SideHalf = 66, SideEase = 36;

    /// <summary>The station that is so many halts along a train's run. Below nought and past the last lie the ends of the line.</summary>
    int At(Train t, int k) => t.Dir > 0 ? k : StopS.Count - 1 - k;
    float HaltS(Train t, int k) => t.Dir > 0 ? StopS[k] : StopS[StopS.Count - 1 - k] - 2 * Pulled;
    /// <summary>How far south of the line proper the siding lies there; nought where there is none.</summary>
    public float Siding(float s) { if (Elder) return 0; var best = 0f; foreach (var h in StopS) { var d = MathF.Abs(s - (h - Pulled)); if (d < SideHalf + SideEase) best = MathF.Max(best, SideOff * (1 - Mx.Smooth(SideHalf, SideHalf + SideEase, d))); } return best; }
    /// <summary>The place so many metres behind the front of a train, when its front stands at a given point of the line.</summary>
    public (Vector2 p, float dir, float s) TrainAt(Train t, float front, float back)
    {
        var s = front - t.Dir * back; var (p, d) = RailAt(s); if (t.Dir > 0) return (p, d, s); var o = Siding(s); if (o > 0) { p += new Vector2(-MathF.Sin(d), MathF.Cos(d)) * o; d += MathF.Atan((Siding(s + 1) - Siding(s - 1)) / 2); } return (p, d + MathF.PI, s);
    }

    /// <summary>May this train go on from its k-th halt to the next? Not against another, and not into a station where one going the same way still stands.</summary>
    bool Clear(Train t, int k)
    {
        if (Others.Count == 0) return true; int from = At(t, k), to = At(t, k + 1);
        for (var i = 0; i < TrainN; i++) { var o = TrainNo(i); if (o == t || o.State == 0) continue; var bound = At(o, o.StopI); if (o.Dir != t.Dir ? o.State == 1 && bound == from : bound == to && to >= 0 && to < StopS.Count) return false; } return true;
    }

    void TickTrain() { if (RailX.Count < 2 || StopS.Count == 0) return; for (var i = 0; i < TrainN; i++) Run(TrainNo(i)); }
    void Run(Train t)
    {
        if (t.State == 0) { if (Time >= t.NextRun && Clear(t, -1)) SendTrain(t); return; }
        if (t.State == 2) { if (Time < t.LeaveAt || !Clear(t, t.StopI)) return; t.State = 1; t.StopI++; var w = RailAt(t.S).p; Emit(Fxk.Whistle, w.X, w.Y); return; }
        if (Time < t.Hold) return; var top = Cruise; var ends = t.StopI >= StopS.Count; var goal = !ends ? HaltS(t, t.StopI) : t.Dir > 0 ? RailLen + 220 : -220; var left = (goal - t.S) * t.Dir; var off = 0f; var gang = Spurs.Count > 0 ? Wanting(t, out off) : null; if (gang != null && (off - t.S) * t.Dir < left) { left = (off - t.S) * t.Dir; ends = false; } else gang = null; var cut = gang == null ? WireAhead(t, left, out off) : null; if (cut != null) { left = (off - t.S) * t.Dir; ends = false; } var want = ends ? top : Math.Min(top, MathF.Sqrt(Math.Max(0.05f, left) * 1.6f) + 0.15f); t.Speed = Mx.MoveToward(t.Speed, want, Dt * 1.6f); t.S += t.Speed * Dt * t.Dir;
        var (p, _, _) = TrainAt(t, t.S, 0); if (t.Speed > 3 && Peek(Math.Clamp((int)p.X, 0, S - 1) >> 6, Math.Clamp((int)p.Y, 0, S - 1) >> 6) != null)
        {
            /* nobody has looked at the country out there, so there is nobody and nothing in the way */
            if (t.Speed > 4) { if (Due(10)) Sparks(p.X, p.Y); foreach (var a in AnimalsNear(p.X, p.Y, 40)) if (a.Mood is not (Mood.Ridden or Mood.Tethered or Mood.Dead or Mood.Flee)) Startle(a, p.X, p.Y); }
            foreach (var q in PeopleNear(p.X, p.Y, 1.7f)) if (q.Alive && q.In < 0 && !(q.IsPlayer && SeatOf(q.Id).TrainStop >= 0)) { if (q.IsPlayer || q.Drunk > 0.4f || R.Chance(0.01f)) Hurt(q, 120, -1, "was struck by the train"); else { var o = q.Pos - p; o = o.LengthSquared() < 0.01f ? Vector2.UnitY : Vector2.Normalize(o); int ox = (int)(p.X + o.X * 3.2f), oy = (int)(p.Y + o.Y * 3.2f); if (NearestOpen(ref ox, ref oy, 4)) { q.X = ox + 0.5f; q.Y = oy + 0.5f; q.Path = null; } } }
        }
        if (gang != null) { if (left < 0.4f) SetOff(t, gang); return; } if (cut != null) { if (left < 0.4f) TrainMends(t, cut); return; } if (!ends) { if (left < 0.4f) { t.State = 2; t.Speed = 0; t.LeaveAt = Time + 70; TrainStops(t, B(StopB[At(t, t.StopI)])); } return; }
        if (t.Dir > 0 ? t.S <= RailLen + 200 : t.S >= -200) return;
        t.State = 0; t.Dir = -t.Dir; t.NextRun = Others.Count > 0 ? Time + Math.Max(300, 2880 * TrainN - LineTime) : Math.Max(Time + 600, (Day + 2) * 1440 + 8.5 * 60); foreach (var id in t.Aboard) Depart(P(id)); t.Aboard.Clear(); t.AboardTo.Clear(); MailOut(t); if (t.Payroll > 0) { Ledger.MoneyOut += t.Payroll; t.Payroll = 0; } for (var i = 0; i < Goods.N; i++) if (t.Freight[i] > 0) ExportGood(t.Freight, (G)i, t.Freight[i]);
    }

    void SendTrain(Train t)
    {
        t.State = 1; t.S = t.Dir > 0 ? -120 : RailLen + 120; t.Speed = 12; t.StopI = 0; t.Spur = -1; Load(t); MailIn(t); var end = t.Dir > 0 ? 0 : RailX.Count - 1; Emit(Fxk.Whistle, RailX[end], RailY[end]);
    }
    /// <summary>Puts aboard what the stations ahead have asked for, less what other trains are bringing already, and the payroll in the safe.</summary>
    void Load(Train t)
    {
        t.Run++; t.Robbed = false; t.Payroll = 20000 + R.I(30000); Ledger.MoneyIn += t.Payroll; var need = new int[Goods.N];
        for (var k = t.StopI; k < StopB.Count; k++) { var b = B(StopB[At(t, k)]); SetWants(b); for (var i = 0; i < Goods.N; i++) if (Goods.All[i].Import && b.Biz.Want[i] > b.Stock[i]) need[i] += b.Biz.Want[i] - b.Stock[i]; }
        for (var i = 0; i < Goods.N; i++) { for (var j = 0; j < TrainN; j++) need[i] -= TrainNo(j).Freight[i]; if (need[i] > 0) ImportGood(t.Freight, (G)i, need[i]); }
        if (R.Chance(0.12f) && People.Any(p => p.Alive && p.Money > 500000 && !Vehicles.Any(v => v.Kind == VehicleKind.Automobile && v.Owner == p.Id))) ImportGood(t.Freight, G.Automobile, 1);
    }

    /// <summary>About how many minutes until a train stops at this depot, going either way. The timetable is a promise, not a clock.</summary>
    public double NextTrain(int station)
    {
        var k = StopB.IndexOf(station); if (k < 0 || RailX.Count < 2) return 1e9; var n = StopS.Count; var best = 1e9; for (var i = 0; i < TrainN; i++) { var t = TrainNo(i); if (t.Run == 0 && t.State == 0 && t.NextRun <= 0) continue; best = Math.Min(best, Due(t)); } return best;
        double Due(Train t)
        {
            var kk = At(t, k); var halt = HaltS(t, kk); if (t.State == 0) return Math.Max(0, t.NextRun - Time) + Math.Abs(halt - (t.Dir > 0 ? -120 : RailLen + 120)) / Cruise + 100 * kk;
            if (t.State == 2 && t.StopI == kk) return 0; var stands = t.State == 2 ? Math.Max(0, t.LeaveAt - Time) : 0; if (kk >= t.StopI) return stands + Math.Abs(halt - t.S) / Cruise + 100 * Math.Max(0, kk - t.StopI);
            // it has been here already: it has to run off the end of the line first, and come back
            var end = t.Dir > 0 ? RailLen + 220 : -220; var off = stands + Math.Abs(end - t.S) / Cruise + 100 * Math.Max(0, n - 1 - t.StopI); var wait = Others.Count > 0 ? Math.Max(300, 2880 * TrainN - LineTime) : Math.Max(600, ((int)((Time + off) / 1440) + 2) * 1440 + 510 - Time - off); var from = t.Dir > 0 ? RailLen + 120 : -120; return off + wait + Math.Abs((t.Dir > 0 ? StopS[k] - 2 * Pulled : StopS[k]) - from) / Cruise + 100 * (n - 1 - kk);
        }
    }

    /// <summary>
    /// Somebody who is through with this country goes about their days until a train is due, and is on the platform in good time.
    /// Nobody stands there for two days. False while there is nothing to do about it yet.
    /// </summary>
    bool Leaving(Person p)
    {
        if (B(p.Ticket) is not { Done: true, Ruined: false, Biz: not null } st || p.Job >= 0 || p.Gang >= 0 || OwnsOpenBiz(p)) { p.Ticket = -1; return false; } var far = Vector2.Distance(st.Center, p.Pos); var at = Go(st.Front + new Vector2(R.F(-5, 5), 0));
        if (far > 400 && T(p.Town) is { } mine && Vector2.Distance(p.Pos, new(mine.CX, mine.CY)) < 400 && LineBetween(mine, T(st.Town)) is { } line && CartOf(line) != null && p.Money > CoachFare(line) + 30) { if (Board(p, mine, T(st.Town), 200) is { } ride) { if (B(p.Home) is { } h0) { h0.Folk.Remove(p.Id); p.Home = -1; } Do(p, "taking the coach to the depot", ride, at); return true; } if (R.Chance(0.9f)) return false; }
        if (far > 400) { if (B(p.Home) is { } h) { h.Folk.Remove(p.Id); p.Home = -1; } Do(p, "walking to the depot", at); return true; }
        if (NextTrain(st.Id) > far * 0.8f + 150) return false; Do(p, "waiting for the train out", at, new PlanStep(Step.BoardTrain) { Dur = 600 }); return true;
    }

    /// <summary>About how many minutes a train takes from one end of the line to the other.</summary>
    float LineTime => RailLen / Cruise + StopS.Count * 100;
    /// <summary>
    /// How many trains a new line needs so that one calls everywhere about every other day, and where they are when the book
    /// opens. The first stands at the station where the player gets off.
    /// </summary>
    void SpaceTrains(int home)
    {
        if (RailLen < 6000 || StopS.Count < 2) return; var n = Math.Clamp((int)MathF.Ceiling((LineTime + 300) / 2880), 1, StopS.Count); for (var i = 1; i < n; i++) Others.Add(new Train()); var taken = new HashSet<(int, int)>();
        for (var i = 0; i < n; i++)
        {
            var t = TrainNo(i); t.Dir = i % 2 == 0 ? 1 : -1; var at = i == 0 ? home : (home + (int)((float)i * StopS.Count / n)) % StopS.Count; while (!taken.Add((t.Dir, at))) at = (at + 1) % StopS.Count;
            t.StopI = At(t, at); t.S = HaltS(t, t.StopI); t.State = 2; t.LeaveAt = Time + 40 + i * 9; Load(t);
        }
    }

    /// <summary>The second pair of rails at every station, where trains can pass each other.</summary>
    void LaySidings()
    {
        if (Elder) return; foreach (var h in StopS) for (var s = h - Pulled - SideHalf - SideEase; s < h - Pulled + SideHalf + SideEase; s += 0.4f)
        {
            var o = Siding(s); if (o < 1) continue; var (p, d) = RailAt(s); var n = new Vector2(-MathF.Sin(d), MathF.Cos(d)); p += n * o; foreach (var t in TreesNear(p.X, p.Y, 4).ToList()) Remove(t);
            for (var k = -1.4f; k <= 1.4f; k += 0.5f) { var q = p + n * k; int x = (int)q.X, y = (int)q.Y; if (!InMap(x, y)) continue; var c = y * Row + x; if ((Block[c] & (byte)Blk.Wall) != 0) continue; Paving[c] = (byte)Pave.Rail; Block[c] = (byte)(WaterD[c] > 0 ? Blk.Water : Blk.None); Wear[c] = 0; Touch(x, y); }
        }
    }

    /// <summary>For the tests: the railroad alone for so many days. Tells of every arrival, and of any two trains that got too close.</summary>
    public IEnumerable<(double time, int train, int station, bool crash)> RailForTest(double days)
    {
        var end = Time + days * 1440; var was = new int[TrainN]; for (var i = 0; i < TrainN; i++) was[i] = TrainNo(i).State; while (Time < end) { Time += Dt; TickTrain(); for (var i = 0; i < TrainN; i++) { var t = TrainNo(i); if (t.State == 2 && was[i] != 2) yield return (Time, i, At(t, t.StopI), false); was[i] = t.State; if (t.State == 0) continue; for (var j = 0; j < i; j++) { var o = TrainNo(j); if (o.State == 0) continue; var hit = false; for (var a = 0f; a <= TrainLong && !hit; a += 12) for (var b = 0f; b <= TrainLong && !hit; b += 12) hit = Vector2.DistanceSquared(TrainAt(t, t.S, a).p, TrainAt(o, o.S, b).p) < 9; if (hit) yield return (Time, i, j, true); } } }
    }

    // ------------------------------------------------------------------ what a train brings and takes

    void TrainStops(Train t, Building st)
    {
        var z = st.Biz; var town = T(st.Town); TrainMail(t, st); Emit(Fxk.Bell, st.Center.X, st.Center.Y); long bill = 0, sale = 0;
        for (var i = 0; i < Goods.N; i++)
        {
            var g = (G)i; var info = Goods.All[i]; var last = t.StopI == StopB.Count - 1;
            if (info.Import && t.Freight[i] > 0) { var n = g == G.Automobile ? t.Freight[i] : last ? t.Freight[i] : Math.Min(t.Freight[i], Math.Max(0, z.Want[i] - st.Stock[i])); Move(t.Freight, st.Stock, g, n); bill += (long)n * info.Price; z.Cost[i] = info.Price * 1.1f; }
            var gem = Goods.IsPrize(g); if (info.Export && (!info.Import || gem) && Free(st, g) > 0 && !(g is G.Wheat or G.Corn && FoodDays < FoodGoal)) { var n = gem ? Math.Max(0, Free(st, g) - z.Want[i]) : Free(st, g); ExportGood(st.Stock, g, n); sale += (long)n * info.Price * 11 / 10; }
        }
        if (z.Till < bill + 30000) { var put = bill + 30000 - z.Till; z.Till += put; Ledger.MoneyIn += put; } z.Till -= bill; Ledger.MoneyOut += bill; z.Till += sale; Ledger.MoneyIn += sale; if (z.Till > 70000) { Ledger.MoneyOut += z.Till - 70000; z.Till = 70000; }
        if (town != null) { var lease = 900; town.Treasury += lease; town.Took += lease; Ledger.MoneyIn += lease; } // the company pays the town for its yards
        for (var i = 0; i < Goods.N; i++) if (st.Stock[(int)G.Automobile] > 0) { SellCar(st); break; }
        // anyone waiting on the platform gets aboard
        foreach (var p in PeopleNear(st.Center.X, st.Center.Y, 40)) if (p.Alive && !p.IsPlayer && (p.Plan.Count > 0 && p.Plan[0].K == Step.BoardTrain || p.Ticket == st.Id && p.Job < 0 && p.JailUntil < Time && p.Captor < 0 && p.FoeUntil < Time)) { t.Aboard.Add(p.Id); t.AboardTo.Add(-1); }
        foreach (var id in t.Aboard) { var p = P(id); if (p.Gone) continue; p.Plan.Clear(); }
        foreach (var id in t.Aboard.ToList()) Depart(P(id)); t.Aboard.Clear(); t.AboardTo.Clear();
        Immigrants(st); Stockcars(st);
    }
}
