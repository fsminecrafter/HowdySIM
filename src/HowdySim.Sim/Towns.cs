using System.Numerics;

namespace HowdySim.Sim;

/// <summary>Streets, lots, town councils, homes, and the railroad that brings people and goods in.</summary>
public sealed partial class World
{
    // ------------------------------------------------------------------ lots and streets

    public bool AreaFree(int x, int y, int w, int h, bool allowPave = false, bool mine = false)
    {
        if (x < 6 || y < 6 || x + w > S - 6 || y + h > S - 6) return false;
        bool Bare(long c) { ref var q = ref At(c); return (q.Block & (byte)(Blk.Wall | Blk.Water | Blk.Fence)) == 0 && q.WaterD == 0 && (allowPave || q.Paving == 0) && (Soil)q.Ground != Soil.Tilled; }
        for (var i = x; i < x + w; i++) if (!Bare((y + h / 2) * Row + i)) return false; for (var j = y; j < y + h; j++) if (!Bare(j * Row + x + w / 2)) return false; // a cross through the middle meets almost anything that could be in the way
        if (Taken(x, y, w, h, mine)) return false; for (var j = y; j < y + h; j++) for (var i = x; i < x + w; i++) if (!Bare(j * Row + i)) return false;
        foreach (var b in Buildings) if (b.Ruined && x < b.X0 + b.WX && b.X0 < x + w && y < b.Y0 + b.WY && b.Y0 < y + h) return false; // a wreck still holds its lot
        return true;
    }

    /// <summary>Finds a free lot fronting one of the town's streets, opening a new street if every one is full.</summary>
    readonly List<(float sc, int n, int x, int y, int f)> _lots = new();
    public (int x, int y, int f)? FindLot(Town t, int w, int d, bool main, Zoned use = Zoned.Civic, BKind k = BKind.Count, Tier c = Tier.Plain)
    {
        var grown = !Ours(t.Founder) && k != BKind.Count; var smoke = grown ? WorksSide(t) : default; for (var attempt = 0; attempt < (grown ? 9 : 3); attempt++)
        {
            (int x, int y, int f)? best = null; var bs = float.MaxValue; _lots.Clear(); // every place beside a street, the best of them first, so that the ground itself is only looked at until one will do
            foreach (var s in t.Streets)
            {
                var off = s.Width / 2 + (s.Rank <= 1 ? 5 : 3); // the streets that may be paved one day keep room for their footways
                for (var p = 2; p < s.Len - w - 2; p += 1)
                    for (var side = 0; side < 2; side++)
                    {
                        int x, y, f;
                        if (s.AlongX) { x = s.X0 + p; if (side == 0) { y = s.Y0 - off - d; f = 2; } else { y = s.Y0 + off; f = 0; } }
                        else { y = s.Y0 + p; if (side == 0) { x = s.X0 - off - d; f = 1; } else { x = s.X0 + off; f = 3; } }
                        int wx = (f & 1) == 0 ? w : d, wy = (f & 1) == 0 ? d : w;
                        var cx = x + wx / 2f; var cy = y + wy / 2f; var far = Vector2.Distance(new(cx, cy), new(t.CX, t.CY));
                        var sc = main ? far + s.Rank * 14 : MathF.Abs(far - 62) * 0.6f + (s.Rank == 0 ? 40 : 0) + far * 0.2f; sc += Mx.Hash01(x / 5, y / 5, t.Id) * 9; var toward = grown ? (cx - t.CX) * smoke.X + (cy - t.CY) * smoke.Y : 0; if (grown) { if (Works(k) ? toward < 14 : Specs.Dwelling(k) && Specs.Standing(k) > 2 && toward > 34) continue; if (Works(k)) sc = MathF.Abs(far - 70) * 0.3f + far * 0.15f; sc += Quarter(k, c, toward, far, s.Rank == 0); } if (Ours(t.Founder) && !(MayStand(t, use, x + 1, y + 1) && MayStand(t, use, x + wx - 1, y + wy - 1) && MayStand(t, use, cx, cy))) continue;
                        if (Vector2.Distance(new(cx, cy), new(t.CemX, t.CemY)) >= 20) _lots.Add((sc, _lots.Count, x, y, f));
                    }
            }
            _lots.Sort(); foreach (var (at, _, x, y, f) in _lots)
            {
                if (at >= bs) break; int wx = (f & 1) == 0 ? w : d, wy = (f & 1) == 0 ? d : w; if (!AreaFree(x - 1, y - 1, wx + 2, wy + 2) || NearRail(x + wx / 2f, y + wy / 2f) < Math.Max(wx, wy) / 2f + 7) continue;
                var sc = at; if (grown) { var q = Neighbours(t, k, c, x, y, wx, wy); if (q < 0 || (sc += q) >= bs) continue; } bs = sc; best = (x, y, f);
            }
            if (best != null) return best; if (Ours(t.Founder) && use != Zoned.Civic && Behind(t, w, d, use) is { } back) return back; if (!GrowStreets(t)) return null;
        }
        return null;
    }

    public bool GrowStreets(Town t)
    {
        if (Planned(t) || t.Streets.Count == 0) return false; /* there the mayor lays the streets */
        // grid plan: the main street, then one across it, then parallels and more crossings as the town fills up
        var m = t.Streets[0]; var n = t.Streets.Count; int half = m.Len / 2;
        (bool along, int dx, int dy, int len)[] plan = [(true, 0, 0, m.Len), (false, 0, 0, t.Kind == "city" ? 220 : 130), (true, 0, -50, m.Len), (true, 0, 50, m.Len), (false, -62, 0, 150), (false, 62, 0, 150), (true, 0, -100, m.Len), (true, 0, 100, m.Len), (false, -112, 0, 150), (false, 112, 0, 150), (true, 0, -150, m.Len * 3 / 4), (true, 0, 150, m.Len * 3 / 4)];
        for (var k = 1; k < plan.Length; k++)
        {
            var (a, dx, dy, len) = plan[k]; var alongX = m.AlongX == a; int cx = m.AlongX ? dx : dy, cy = m.AlongX ? dy : dx; int X = t.CX + cx, Y = t.CY + cy;
            if (t.Streets.Any(s => s.AlongX == alongX && Math.Abs((alongX ? s.Y0 : s.X0) - (alongX ? Y : X)) < 20)) continue;
            if (TryStreet(t, alongX, X, Y, len, k)) { t.Zone = Math.Max(t.Zone, 70 + Math.Max(Math.Abs(dx), Math.Abs(dy))); return true; }
        }
        if (m.Len < 260) { m.Len += 40; if (m.AlongX) m.X0 -= 20; else m.Y0 -= 20; if (!m.Raw) { PaintStreet(m); m.Graded = 99999; } _raw = null; t.Zone += 15; return true; }
        return false;
    }

    /// <summary>In a town with a plan: a lot on the land set aside for this, away from the street but not far from one, with its door toward it.</summary>
    (int x, int y, int f)? Behind(Town t, int w, int d, Zoned use)
    {
        (int x, int y, int f)? best = null; var bs = 120f; foreach (var q in t.Quarters) if (q.Use == use) for (var j = q.Y0 + 3; j < q.Y0 + q.H - 6; j += 4) for (var i = q.X0 + 3; i < q.X0 + q.W - 6; i += 4)
        {
            var c = new Vector2(i + w / 2f, j + d / 2f); var near = c; var nd = 125f; foreach (var s in t.Streets) { var o = s.AlongX ? new Vector2(Math.Clamp(c.X, s.X0, s.X0 + s.Len), s.Y0) : new(s.X0, Math.Clamp(c.Y, s.Y0, s.Y0 + s.Len)); var v = Vector2.Distance(o, c); if (v < nd) { nd = v; near = o; } } if (near == c || nd + Vector2.Distance(c, new(t.CX, t.CY)) * 0.2f >= bs) continue;
            float dx = near.X - c.X, dy = near.Y - c.Y; var f = MathF.Abs(dx) > MathF.Abs(dy) ? dx > 0 ? 1 : 3 : dy > 0 ? 2 : 0; int wx = (f & 1) == 0 ? w : d, wy = (f & 1) == 0 ? d : w; if (i + wx + 2 > q.X0 + q.W || j + wy + 2 > q.Y0 + q.H || !AreaFree(i - 3, j - 3, wx + 6, wy + 6) || NearRail(c.X, c.Y) < Math.Max(wx, wy) / 2f + 7 || Vector2.Distance(c, new(t.CemX, t.CemY)) < 20) continue; bs = nd + Vector2.Distance(c, new(t.CX, t.CY)) * 0.2f; best = (i, j, f);
        }
        return best;
    }

    bool TryStreet(Town t, bool alongX, int cx, int cy, int len, int rank)
    {
        // trim the street to ground it can actually cross
        int lo = 0, hi = 0; bool Ok(int k) { int x = alongX ? cx + k : cx, y = alongX ? cy : cy + k; if (!InMap(x - 6, y - 6) || !InMap(x + 6, y + 6)) return false; for (var o = -4; o <= 4; o++) { var c = alongX ? (y + o) * Row + x : y * Row + x + o; if ((Block[c] & (byte)(Blk.Wall | Blk.Water | Blk.Fence)) != 0 || Paving[c] == (byte)Pave.Rail) return false; } return true; }
        while (hi < len / 2 && Ok(hi)) hi++; while (lo > -len / 2 && Ok(lo)) lo--; if (hi - lo < 45) return false;
        var s = new Street { AlongX = alongX, X0 = alongX ? cx + lo : cx, Y0 = alongX ? cy : cy + lo, Len = hi - lo, Rank = rank, Width = rank == 0 ? 10 : 8 };
        s.Name = Namer.Street(R, t, rank); t.Streets.Add(s); if (t.Founder >= 0) { s.Graded = 0; _raw = null; } else PaintStreet(s); return true;
    }

    public void PaintStreet(Street s)
    {
        for (var k = 0; k < s.Len; k++) for (var o = -s.Width / 2 - 2; o <= s.Width / 2 + 2; o++)
        {
            int x = s.AlongX ? s.X0 + k : s.X0 + o, y = s.AlongX ? s.Y0 + o : s.Y0 + k; if (!InMap(x, y)) continue; var c = y * Row + x; if (Math.Abs(o) > s.Width / 2) { if ((Block[c] & (byte)Blk.Thing) != 0) foreach (var tr in TreesNear(x + 0.5f, y + 0.5f, 0.8f).ToList()) Remove(tr); continue; }
            if (Paving[c] == 0) { Paving[c] = (byte)Pave.Dirt; Wear[c] = (byte)Math.Max(Wear[c], (byte)170); } Touch(x, y);
            if ((Block[c] & (byte)Blk.Thing) != 0) foreach (var tr in TreesNear(x, y, 1.5f).ToList()) { tr.Dead = true; Unblock(tr); }
        }
    }

    public Building PlaceBuilding(BKind k, int x, int y, int f, int town, Tier c = Tier.Plain)
    {
        var s = Specs.Of(k, c); var b = new Building { Id = Buildings.Count, Kind = k, Tier = c, X0 = x, Y0 = y, W = s.W, D = s.D, Facing = f, Town = town, Seed = R.I(1 << 30), Tint = (byte)R.I(256) };
        var z = 0f; var n = 0; for (var j = y; j < y + b.WY; j += 2) for (var i = x; i < x + b.WX; i += 2) { z = Math.Max(z, H[j * Row + i]); n++; }
        b.Z = z; Buildings.Add(b); IndexBuilding(b); return b;
    }

    public void StampBuilding(Building b)
    {
        for (var y = b.Y0 - 4; y < b.Y0 + b.WY + 4; y++) for (var x = b.X0 - 4; x < b.X0 + b.WX + 4; x++)
        {
            if (!InMap(x, y)) continue; var dx = Math.Max(0, Math.Max(b.X0 - x, x - b.X0 - b.WX)); var dy = Math.Max(0, Math.Max(b.Y0 - y, y - b.Y0 - b.WY)); var c = y * Row + x;
            if (WaterD[c] == 0) H[c] = Mx.Lerp(b.Z, H[c], Mx.Smooth(1, 4, Math.Max(dx, dy))); Touch(x, y); if (dx == 0 && dy == 0 && x < b.X0 + b.WX && y < b.Y0 + b.WY) Block[c] = (byte)(Block[c] & ~(int)Blk.Steep | (int)Blk.Wall);
        }
        foreach (var t in TreesNear(b.Center.X, b.Center.Y, 16).ToList()) if (b.Contains(t.X, t.Y, 2.5f)) { t.Dead = true; Unblock(t); }
        StampYard(b); Detour(b);
        // the porch or boardwalk along the front
        if (b.Spec.Porch && b.Town >= 0) for (var u = 0.5f; u < b.W; u++) for (var v = 0.5f; v < 2.5f; v++) { var q = b.ToWorld(u, -v); int x = (int)q.X, y = (int)q.Y; if (InMap(x, y) && Paving[y * Row + x] is 0 or (byte)Pave.Dirt) SetPave(x, y, Pave.Board); }
    }

    // ------------------------------------------------------------------ councils

    public Street StreetToPave(Town t)
    {
        if (CountAll(t.Id, BKind.TownHall) == 0) return null; if ((uint)t.PaveNext < (uint)t.Streets.Count && !t.Streets[t.PaveNext].Paved && !t.Streets[t.PaveNext].Raw) return t.Streets[t.PaveNext]; if (t.Wealth < 700000 || Planned(t)) return null;
        foreach (var s in t.Streets.OrderBy(s => s.Rank)) if (!s.Paved && !s.Raw && s.Rank <= 1) return s; return null;
    }
    int LampTarget(Town t) { if (t.Founder >= 0 && t.Pop < 40) return 0; /* a camp has other worries */ var n = 0; foreach (var s in t.Streets) n += LampLen(s) / 16; return n; }
    /// <summary>How much of a street is worth lighting: the main street always, the others once they are paved.</summary>
    static int LampLen(Street s) => s.Raw ? 0 : s.Paved || s.Rank == 0 ? s.Len : s.PavedTo > 30 ? s.PavedTo : 0;

    /// <summary>One labourer's worth of paving: a metre of street across its whole width.</summary>
    public bool PaveStep(Town t, Building hall)
    {
        var s = StreetToPave(t); if (s == null) return false; if (!Use(hall.Stock, G.CutStone, 4)) return false;
        PaveRow(s, s.PavedTo); s.PavedTo++; if (s.PavedTo >= s.Len) { s.Paved = true; Happen(Ev.Paved, $"{s.Name} in {t.Name} is paved from end to end. Ladies may keep their hems clean.", 0.5f, t.CX, t.CY, town: t.Id); }
        return true;
    }
    public void PaveRow(Street s, int k)
    {
        for (var o = -s.Width / 2 - 3; o <= s.Width / 2 + 3; o++)
        {
            int x = s.AlongX ? s.X0 + k : s.X0 + o, y = s.AlongX ? s.Y0 + o : s.Y0 + k; if (!InMap(x, y)) continue; var c = y * Row + x; if ((Block[c] & (byte)Blk.Wall) != 0 || Paving[c] == (byte)Pave.Rail) continue;
            SetPave(x, y, Math.Abs(o) <= s.Width / 2 ? Pave.Cobble : Pave.Flag);
        }
    }
    public Vector2 NextLamp(Town t)
    {
        var n = t.LampX.Count; foreach (var s in t.Streets.OrderBy(s => s.Rank)) { var len = LampLen(s); if (len == 0) continue; var c = len / 16; if (n >= c) { n -= c; continue; } var k = 8 + n * 16; var o = (n % 2 == 0 ? -1 : 1) * (s.Width / 2 + 0.8f); return s.AlongX ? new(s.X0 + k, s.Y0 + o + 0.5f) : new(s.X0 + o + 0.5f, s.Y0 + k); }
        return new(t.CX, t.CY);
    }
    public void AddLamp(Town t, Vector2 p) { t.LampX.Add(p.X); t.LampY.Add(p.Y); Block[Idx(p.X, p.Y)] |= (byte)Blk.Thing; while (t.LampS.Count < t.LampX.Count) t.LampS.Add(0); }

    void HourTowns(int hour)
    {
        foreach (var t in Towns)
        {
            t.Fear = Math.Max(0, t.Fear - 0.004f);
            HourPower(t, hour); if (t.Founder >= 0) CampHour(t);
        }
    }

    void DayTownsSteps() { Later("capital", MindSeat); foreach (var t in Towns) { Later("day towns", () => DayTown(t)); Later("current", () => DayPower(t)); Later("homes", () => Vacate(t)); { var own = People.FindAll(p => p.Alive && !p.IsPlayer && p.Town == t.Id && p.Gang < 0); for (var k = 0; k < own.Count; k += 24) { var from = k; Later("homes", () => Homes(t, own, from, from + 24)); } } Later("landlord", () => Landlord(t)); Later("tins", () => Tins(t)); Later("mending", () => MendDay(t)); if (t.Id == 0) Later("market", Market); if (t.Founder >= 0) { Later("word gets about", () => DrawFolk(t)); Later("plans", () => Aims(t)); Later("larder", () => Larder(t)); } Later("council", () => { if (Planned(t)) return; var build = Projects.Any(p => !p.Done && p.Town == t.Id && p.Payer == -1); if (!build && Day % 5 == t.Id % 5 && Day - Turns.GetValueOrDefault("mayor", -99) > 4) Council(t); }); } }
    void DayTown(Town t)
    {
        {
            int pop = 0, idle = 0; long wealth = t.Treasury; t.Fame *= 0.94f;
            foreach (var p in People) { if (!p.Alive || p.Town != t.Id) continue; pop++; wealth += p.Money; if (p.Job < 0 && p.Adult(Day) && p.Age(Day) < 66 && p.Gang < 0 && !p.IsPlayer) { if (P(p.Spouse) is { Alive: true, Job: >= 0 }) { p.DaysJobless = 0; continue; } idle++; p.DaysJobless++; } }
            foreach (var b in Buildings) if (b.Town == t.Id && b.Biz != null) wealth += b.Biz.Till; t.Pop = pop; t.Jobless = idle; t.Wealth = wealth; t.PopLog.Add(pop); if (t.PopLog.Count > 400) t.PopLog.RemoveAt(0);
            // property tax, and wear and tear that keeps carpenters in work
            foreach (var b in Buildings)
            {
                if (b.Town != t.Id || !b.Done) continue; b.Condition = Math.Max(0.1f, b.Condition - 0.0035f); if (b.Biz == null && P(b.Owner) is { Alive: true } o && !o.IsPlayer) { var tax = Math.Min(o.Money, t.Tax); o.Money -= tax; t.Treasury += tax; t.Took += tax; }
                if (b.Condition < 0.7f && b.Biz != null) { if (Use(b.Stock, G.Plank, 2)) { Use(b.Stock, G.Nails, 1); b.Condition += 0.12f; } } else if (b.Condition < 0.6f && P(b.Owner) is { Alive: true } w && w.Money > 600) RepairHome(b, w, t);
            }
            if (t.Mayor >= 0 && P(t.Mayor) is not { Alive: true }) { t.Mayor = Ours(t.Founder) ? t.Founder : -1; }
        }
    }
    void RepairHome(Building b, Person o, Town t)
    {
        foreach (var s in Buildings) if (s.Town == t.Id && s.Biz != null && Open(s) && Stocks(s, G.Plank) && Free(s, G.Plank) >= 3) { var c = Ask(s, G.Plank) * 3; if (o.Money < c) return; o.Money -= c; Earn(s, c); Use(s.Stock, G.Plank, 3); b.Condition += 0.25f; return; }
    }

    void Council(Town t)
    {
        if (Planned(t)) return; BKind? k = null; if (CountAll(t.Id, BKind.Sheriff) == 0 && t.Pop > (Other(t.Founder) ? 38 : 24)) k = BKind.Sheriff; else if (CountAll(t.Id, BKind.Church) == 0 && t.Pop > 26) k = BKind.Church; else if (CountAll(t.Id, BKind.School) == 0 && t.Pop > 40) k = BKind.School; else if (CountAll(t.Id, BKind.TownHall) == 0 && t.Pop > 80) k = BKind.TownHall; else if (CountAll(t.Id, BKind.Power) == 0 && t.Pop > 115 && t.Wealth > 1500000 && Day > 3 && t.LampX.Count > 0) k = BKind.Power;
        if (k is not { } kind) return; var cost = EstimateCost(kind, t.Id); if (t.Treasury < cost * 3 / 2) return; if (FindLot(t, kind) is not { } lot) return;
        var b = PlaceBuilding(kind, lot.x, lot.y, lot.f, t.Id); MakeBiz(b, Namer.Biz(R, kind, null, t), -1, 0); b.Owner = -1; t.Treasury -= cost; StartProject(b, -1, cost, "civic"); Happen(Ev.Built, $"The council of {t.Name} has voted to raise a {Specs.Of(kind).Name.ToLowerInvariant()}.", 0.4f, b.Center.X, b.Center.Y, t.Mayor, place: b.Id, town: t.Id);
    }

    /// <summary>A signpost is ordered for a fork people use. The nearest town pays and a carpenter walks out and plants it.</summary>
    void AskForSign(Town t, Road r)
    {
        if (_signJobs.Any(j => j.road == r.Id)) return; _signJobs.Add((r.Id, t.Id));
    }
    [System.Text.Json.Serialization.JsonIgnore] readonly List<(int road, int town)> _signJobs = new();

    public void PlantSign(Road r, Town t)
    {
        r.Signed = true; foreach (var end in new[] { 0, 1 })
        {
            var node = Nodes[end == 0 ? r.A : r.B]; if (node.Gang >= 0) continue; var i = end == 0 ? Math.Min(r.N - 1, 22) : Math.Max(0, r.N - 23); var p = r.P(i); var q = r.P(Math.Clamp(end == 0 ? i + 2 : i - 2, 0, r.N - 1)); var d = q - p; if (d.LengthSquared() < 0.01f) continue; d = Vector2.Normalize(d); var n = new Vector2(-d.Y, d.X) * 2.6f;
            var dest = Nodes[end == 0 ? r.B : r.A]; if (dest.Gang >= 0) continue; foreach (var s in Signs) if (Vector2.Distance(new(s.X, s.Y), p) < 14) { if (s.Lines.Count < 4) { s.Lines.Add(dest.Name); s.Dirs.Add(MathF.Atan2(d.Y, d.X)); } goto next; }
            var sg = new Sign { Id = Signs.Count, X = p.X + n.X, Y = p.Y + n.Y, Day = Day, Town = t.Id }; sg.Lines.Add(dest.Name); sg.Dirs.Add(MathF.Atan2(d.Y, d.X)); if (node.Town < 0 || Vector2.Distance(new(node.X, node.Y), p) > 40) { sg.Lines.Add(node.Name); sg.Dirs.Add(MathF.Atan2(-d.Y, -d.X)); } Signs.Add(sg); next:;
        }
    }

    // ------------------------------------------------------------------ homes

    public int Homeless(int town) { var n = 0; foreach (var p in People) if (p.Alive && p.Town == town && p.Home < 0 && p.Gang < 0 && !p.IsPlayer) n++; return n; }

    public void MoveIn(Person p, Building b)
    {
        foreach (var id in Family(p)) { var q = P(id); if (B(q.Home) is { } old) old.Folk.Remove(id); q.Home = b.Id; if (!b.Folk.Contains(id)) b.Folk.Add(id); }
    }
    /// <summary>The people who share a roof with this one: spouse and the children still at home.</summary>
    public List<int> Family(Person p)
    {
        var l = new List<int> { p.Id }; if (P(p.Spouse) is { Alive: true } s) { l.Add(s.Id); foreach (var k in s.Kids) if (P(k) is { Alive: true } c && !c.Adult(Day) && !l.Contains(k)) l.Add(k); }
        foreach (var k in p.Kids) if (P(k) is { Alive: true } c && !c.Adult(Day) && !l.Contains(k)) l.Add(k); return l;
    }

    public long HousePrice(Building b) { long c = 0; foreach (var q in b.Spec.Cost) c += Goods.Of(q.Good).Price * q.N; return (long)(c * (0.35f + b.Condition * 0.55f)); }
    void Vacate(Town t) { foreach (var b in Buildings) if (b.Town == t.Id && b.Folk.Count > 0) b.Folk.RemoveAll(id => P(id) is not { Alive: true } p || p.Home != b.Id); }
    void Homes(Town t, List<Person> own, int from, int to)
    {
        for (var k = from; k < Math.Min(to, own.Count); k++)
        {
            var p = own[k]; if (!p.Alive || p.IsPlayer || p.Town != t.Id || p.Gang >= 0 || !p.Adult(Day)) continue;
            if (p.Home < 0)
            {
                var fam = Family(p).Count; Building best = null; var bs = float.MaxValue;
                foreach (var b in Buildings) { if (b.Town != t.Id || !b.Done || !Specs.IsHome(b.Kind) || b.Kind is BKind.Hideout || b.Folk.Count + fam > b.Spec.Beds) continue; if (b.Biz != null && b.Kind != BKind.Boarding && p.Job != b.Id) continue; if (P(b.Owner) is { IsPlayer: true } && b.Biz == null) continue; if (b.Kind == BKind.Mansion) continue; var s = b.Rent + (p.Money > 5000 && Specs.Standing(b.Kind) < 2 ? 30 : 0) + (b.Folk.Count > 0 && b.Kind != BKind.Boarding ? 15 : 0) + Vector2.Distance(b.Center, B(p.Job)?.Center ?? new(t.CX, t.CY)) * 0.25f; if (s < bs && CanWalk(b, B(p.Job))) { bs = s; best = b; } }
                if (best != null) MoveIn(p, best);
            }
            else if (B(p.Home) is { } h)
            {
                if (B(p.Job) is { } wk && !CanWalk(h, wk) && !CanWalk(p.Pos, wk.DoorOut)) { if (h.Owner == p.Id) Quit(p); else { foreach (var id in Family(p)) if (P(id) is { } q) { h.Folk.Remove(id); q.Home = -1; } continue; } } // the river lies between, and the bridge is gone or never was: another roof, or another job
                if (h.Id != p.Job && h.Owner != p.Id && B(p.Job) is { Kind: BKind.Farm or BKind.Ranch, Done: true, Ruined: false } farm && farm.Town == t.Id && farm.Folk.Count + Family(p).Count <= farm.Spec.Beds) { MoveIn(p, farm); continue; } // the hands live where the work is
                if (h.Rent > 0 && h.Owner != p.Id) { var rent = Math.Min(p.Money, h.Rent); p.Money -= rent; if (h.Biz != null) Earn(h, rent); else if (P(h.Owner) is { Alive: true } o) o.Money += rent; else t.Treasury += rent; }
            }
            // a family with savings orders a house of its own
            var owns = B(p.Home)?.Owner == p.Id; var stand = owns ? Specs.Standing(B(p.Home).Kind) : -1; var poor = owns && (stand <= 1 || stand <= 3 && p.Money > 70000); if (owns && !poor || p.Money < (stand > 1 ? 70000 : poor ? 9000 : t.Founder >= 0 ? 700 : 2500) || p.Aim > 0 || !R.Chance(poor ? 0.04f : t.Founder >= 0 && p.Home < 0 ? 0.4f : p.Spouse >= 0 ? 0.10f : 0.03f) || Projects.Count(x => !x.Done && x.Town == t.Id) >= (t.Founder >= 0 ? 6 + t.Pop / 10 : 4) || Projects.Any(x => !x.Done && x.Payer == p.Id)) continue; if (p.Job >= 0 && B(p.Job).Kind is BKind.Farm or BKind.Ranch && B(p.Job).Biz.Owner == p.Id) continue;
            // an empty house is cheaper than a new one, and nobody builds while there are plenty standing empty
            Building empty = null; var stood = 0; foreach (var b in Buildings) if (b.Town == t.Id && b.Done && b.Biz == null && b.Folk.Count == 0 && Specs.Dwelling(b.Kind) && b.Kind is not (BKind.Mansion or BKind.Tenement) && P(b.Owner) is not { IsPlayer: true }) { stood++; if (!(poor && Specs.Standing(b.Kind) <= Math.Max(1, stand)) && !(p.Money > 30000 && Specs.Standing(b.Kind) < 3) && p.Money > HousePrice(b) * 5 / 4 && b.Spec.Beds >= Family(p).Count && (empty == null || HousePrice(b) > HousePrice(empty))) empty = b; }
            if (empty != null) { var c = HousePrice(empty); p.Money -= c; if (P(empty.Owner) is { Alive: true } o) o.Money += c; else t.Treasury += c; empty.Owner = p.Id; MoveIn(p, empty); continue; } if (stood > 1 + t.Pop / 60 && p.Money < 30000) continue;
            var kind = HomeOf(t, p.Money, Family(p).Count, t.Founder >= 0 ? WoodsBy(t) : t.Kind is "timber" or "mining", p.Id); while (Specs.Standing(kind) > 1 && p.Money < EstimateCost(kind, t.Id) * 13 / 10) kind = kind == BKind.Mansion ? BKind.Villa : kind == BKind.Villa ? BKind.TallHouse : kind is BKind.Townhouse ? BKind.TallHouse : kind == BKind.TallHouse ? BKind.House : BKind.Row; if (stand >= Specs.Standing(kind)) continue; var cost = EstimateCost(kind, t.Id); if (t.Founder >= 0 && !RoomFor(t, Zoned.Homes)) { Grumble(t, $"{p.Name} would build a house, but no land is set aside for homes."); continue; } if (p.Money < cost * 11 / 10) { var lack = cost * 11 / 10 - p.Money; if (t.Founder < 0 || !t.Grants || lack > t.Treasury / 12) continue; t.Treasury -= lack; p.Money += lack; }
            if (k + 1 < Math.Min(to, own.Count)) { var next = k + 1; Later("homes", () => Homes(t, own, next, to)); to = 0; } // one search for a lot is enough for one tick
            if (FindLot(t, kind) is not { } lot) { if (Planned(t)) Grumble(t, $"{p.Name} would build a house, but there is no free lot for one beside a street."); continue; } var nb = PlaceBuilding(kind, lot.x, lot.y, lot.f, t.Id); nb.Owner = p.Id; p.Money -= cost; StartProject(nb, p.Id, cost, "home");
        }
    }

    // ------------------------------------------------------------------ who comes and goes by train

    void SellCar(Building st)
    {
        Person rich = null; foreach (var p in People) if (p.Alive && !p.IsPlayer && p.Money > 260000 && (rich == null || p.Money > rich.Money) && !Vehicles.Any(v => v.Kind == VehicleKind.Automobile && v.Owner == p.Id)) rich = p; if (rich == null) return;
        var price = Goods.Of(G.Automobile).Price * 5 / 4; rich.Money -= price; Earn(st, price); Use(st.Stock, G.Automobile, 1); AddCar(rich, st.Front + new Vector2(6, 0)); Happen(Ev.Rich, $"{rich.Name} took delivery of a horseless carriage off the train. Dogs barked at it for an hour.", 0.6f, st.Center.X, st.Center.Y, rich.Id, town: st.Town);
    }
    public Vehicle AddCar(Person o, Vector2 at) { var v = new Vehicle { Id = Vehicles.Count, Kind = VehicleKind.Automobile, Owner = o.Id, X = at.X, Y = at.Y, LastX = at.X, LastY = at.Y }; Vehicles.Add(v); return v; }

    void Depart(Person p)
    {
        if (p == null || p.Gone || p.Dead) return; p.Ticket = -1; if (p.Job >= 0) Quit(p); if (B(p.Home) is { } h) h.Folk.Remove(p.Id); p.Home = -1; Leave(p); p.Gone = true; p.In = -1; Ledger.MoneyOut += p.Money; p.Money = 0;
        for (var i = 0; i < Goods.N; i++) if (p.Inv[i] > 0) ExportGood(p.Inv, (G)i, p.Inv[i]); if (An(p.Horse) is { } a) { a.Owner = -1; a.Mood = Mood.Graze; } p.Horse = -1;
    }

    void Immigrants(Building st)
    {
        var plat = st.Front; var count = 0;
        Person Arrive(Town t, Trade trade, float skill, long money)
        {
            var p = MakePerson(t.Id, R.I(17, 46), R.Chance(0.36f), trade, skill); p.Money = money; Ledger.MoneyIn += money; p.X = plat.X + R.F(-5, 5); p.Y = plat.Y + R.F(-2, 2); var xi = (int)p.X; var yi = (int)p.Y; if (NearestOpen(ref xi, ref yi, 6)) { p.X = xi + 0.5f; p.Y = yi + 0.5f; } p.LastX = p.X; p.LastY = p.Y; p.MovedInDay = Day; p.Cloth = 0.7f; count++; Deck(p, true);
            p.Plan.Add(new PlanStep(Step.Wait) { Dur = R.F(3, 20), Pose = Pose.Stand }); if (T(st.Town) is { } hub && hub != t) Transfer(p, hub, t); p.Plan.Add(new PlanStep(Step.Go) { X = t.CX + R.F(-8, 8), Y = t.CY + R.F(-3, 3) }); p.Doing = $"newly arrived, bound for {t.Name}"; return p;
        }
        foreach (var t in Towns)
        {
            if (!Elder && t.County != T(st.Town)?.County) continue; // someone answers an advertisement for a skilled hand
            foreach (var b in Buildings) if (b.Town == t.Id && b.Biz is { Closed: false } z && b.Done) foreach (var s in z.Slots) if (s.Worker < 0 && s.Advertised && count < 14 && R.Chance(s.MinSkill > 0.3f ? 0.6f : 0.32f)) { var p = Arrive(t, s.Trade, Math.Max(0.5f, s.MinSkill + R.F(0.05f, 0.3f)), 2500 + R.I(6000)); Hire(b, s, p); p.Plan.Add(new PlanStep(Step.Go) { X = b.Front.X, Y = b.Front.Y }); if (s.MinSkill > 0.3f) Happen(Ev.Hired, $"{p.Name}, a {Specs.TradeName(s.Trade)}, came in on the train to work at {z.Name} in {t.Name}.", 0.35f, plat.X, plat.Y, p.Id, place: b.Id, town: t.Id); }
            var pull = 0.62f - t.Fear * 0.8f - Math.Min(0.5f, t.Jobless * 0.05f) - t.Temper * 0.6f + Math.Min(0.5f, t.Wealth / 8000000f) + t.Fame * 0.5f - t.Pop / 420f; if (count >= 14) continue;
            if (t.Founder < 0) for (var i = 0; i < 3; i++) if (R.Chance(Math.Max(0.03f, pull))) { var trades = new[] { Trade.Laborer, Trade.Farmer, Trade.Miner, Trade.Rancher, Trade.Carpenter, Trade.Teamster, Trade.Shopkeeper, Trade.Bartender, Trade.Hunter }; var p = Arrive(t, R.Pick(trades), R.F(0.1f, 0.5f), 1500 + (long)(MathF.Exp(R.Gauss() * 0.9f) * 3500)); if (R.Chance(0.3f)) { var q = Arrive(t, Trade.Laborer, 0.2f, 1200); q.Female = !p.Female; Dress(q); q.First = Namer.First(R, q.Female); q.Last = p.Last; p.Spouse = q.Id; q.Spouse = p.Id; p.With(q.Id).Love = q.With(p.Id).Love = 0.8f; p.With(q.Id).Like = q.With(p.Id).Like = 0.7f; } }
        }
        // and whoever has written ahead
        foreach (var n in Expected.Where(n => n.Day <= Day).ToList())
        {
            if (T(n.Town) is not { } t) { Expected.Remove(n); continue; } if (StopB.OrderBy(id => Vector2.Distance(B(id).Center, new(t.CX, t.CY))).First() != st.Id) continue; Expected.Remove(n);
            var p = Arrive(t, n.Trade, 0.55f, 1800 + R.I(5000)); p.First = n.First; p.Last = n.Last; p.Female = n.Female; p.BornDay = Day - n.Age * Cal.DaysPerYear - R.I(Cal.DaysPerYear); Dress(p); Describe(p, n.Story, n.Quirk, null); LifeOf(p.Id).Touched = Day; Happen(Ev.Arrival, $"{p.Name}, {An(Specs.TradeName(n.Trade))}, stepped off the train to settle in {t.Name}.", 0.35f, plat.X, plat.Y, p.Id, town: t.Id); if (Fates.Find(f => f.Id == n.Fate) is { } fate) { fate.State = "happened"; fate.Result = "arrived"; fate.Who = p.Id; }
        }
        SetDown(st, Arrive, () => count >= 16); CallHunters(st, Arrive);
        if (count > 0) Happen(Ev.Arrival, $"The {(Hour < 12 ? "morning" : "afternoon")} train set down {count} new {(count == 1 ? "face" : "faces")} at {T(st.Town).Name}.", 0.2f, plat.X, plat.Y, town: st.Town);
    }
}
