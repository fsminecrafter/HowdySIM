using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>What happens to houses when somebody is unkind to them: glass, doors, walls, the people underneath, and who pays to put it right.</summary>
public sealed partial class World
{
    [JsonIgnore] readonly HashSet<int> _shaky = new();
    public Harm HarmOf(Building b) => b.Harm ??= new Harm { Day = Day };
    public Fabric FabricOf(Building b) { var h = HarmOf(b); return h.F ??= h.Cells != null ? Fabric.Unpack(b, h.Cells) : new Fabric(b); }
    /// <summary>Wakes the damage up again after a save has been read.</summary>
    void WakeHarm() { foreach (var b in Buildings) if (b.Harm?.Cells != null) { b.Harm.F = Fabric.Unpack(b, b.Harm.Cells); _shaky.Add(b.Id); } OpenRubble(); OffPorches(); }
    /// <summary>Older saves have horses tied up on people's porches. They belong in the street.</summary>
    void OffPorches()
    {
        foreach (var a in Animals) if (a is { Dead: false, Rider: < 0, Kind: Species.Horse }) foreach (var b in BuildingsNear(a.X, a.Y, 4)) { var q = b.ToLocal(a.X, a.Y); var deep = Shell.PorchDepth(b.Kind); if (!b.Spec.Porch || q.X < 0 || q.X > b.W || q.Y > 0 || q.Y < -deep) continue; var to = b.ToWorld(q.X, -deep - 1.6f); int x = (int)to.X, y = (int)to.Y; if (NearestOpen(ref x, ref y, 4)) { a.X = x + 0.5f; a.Y = y + 0.5f; } break; }
    }
    void PackHarm() { foreach (var b in Buildings) if (b.Harm?.F != null) b.Harm.Cells = b.Harm.F.Pack(); PackRubble(); }
    void Changed(Building b) { b.Harm.Version++; b.MeshVersion++; b.Harm.When = Time; }
    /// <summary>How high above the ground of the building the soles of this person are.</summary>
    float Up(Person p, Building b) => StandHeight(p.X, p.Y, p.In, p.Level) - b.Z;

    // ------------------------------------------------------------------ explosions

    public void Explode(Vector3 at, int inB, int level, float power, int by)
    { using var served = ByWhom(by, at.X, at.Y);
        Emit(Fxk.Dynamite, at.X, at.Y, at.Z, power); if (inB < 0) { FellPoles(at, power); WireHit(at.X, at.Y, 3.4f * MathF.Sqrt(power), "blast"); } if (Barricades.Count > 0 && inB < 0) Splinter(new(at.X, at.Y), 4.5f * MathF.Sqrt(power)); if (by >= 0) _aggressor.Add(by); var k = MathF.Sqrt(power); var far = 7.5f * k; var worst = -1; var most = 0f;
        foreach (var b in BuildingsNear(at.X, at.Y, 18).ToList())
        {
            if (b.Ruined && b.Harm?.F == null || b.Project >= 0 && b.Harm == null) continue; if (Shell.Cave(b.Kind)) { var u = new Vector3(b.ToLocal(at.X, at.Y), at.Z - b.Z); if (inB == b.Id || inB < 0 && u.Y > -4 && u.Y < 1) Underground(b, u, power, by, inB == b.Id); continue; } var p = new Vector3(b.ToLocal(at.X, at.Y), at.Z - b.Z); var off = new Vector3(MathF.Max(0, MathF.Max(-p.X, p.X - b.W)), MathF.Max(0, MathF.Max(-p.Y, p.Y - b.D)), MathF.Max(0, p.Z - Shell.Top(b) - 2)); var d = off.Length(); var h = b.Harm; var told = false;
            if (d < 3.6f * k) { var f = FabricOf(b); h = b.Harm; var was = f.Fallen; f.Blast(p, power); h.By = by; _shaky.Add(b.Id); var n = f.Fallen - was; if (n > most) { most = n; worst = b.Id; } h.Heap += n; h.Heaped += n; told = true; if (!b.Ruined) { Shock(b, p, power, by, inB == b.Id); Crush(b, f); } f.Dropped.Clear(); foreach (var c in Charges) if (c.B == b.Id) c.Loose = true; }
            var wins = Shell.Windows(b); for (var i = 0; i < wins.Count; i++)
            {
                var w = wins[i]; var q = new Vector3(Shell.On(b, w.Side, w.A, 0), w.Z + w.H / 2); var e = Vector3.Distance(q, p) / k; if (e > 15 || b.Ruined) continue; if (b.Harm?.Of(i) is { Out: true, NoSash: true }) continue;
                if (e < 6.5f || e < 10 && R.Chance(0.5f)) { Smash(b, i, e < 3.2f); told = true; } else if (R.Chance(0.6f * (1 - e / 16))) { CrackPane(b, i, w.A + R.F(-0.4f, 0.4f) * w.W, w.Z + R.F(0.2f, 0.8f) * w.H, 0.2f); told = true; }
            }
            var door = new Vector3(b.DoorU, 0, 1.3f); var de = Vector3.Distance(door, p) / k; if (de < 5 && !b.Ruined) { h = HarmOf(b); if (h.Door > 0) { h.Door -= de < 3.2f ? 2 : 0.45f; if (h.Door <= 0) BurstDoor(b, false); told = true; } } if (Shell.Balcony(b) && !b.Ruined) { de = Vector3.Distance(new(Shell.BalcU, 0, Shell.Floor + LevelH + 1), p) / k; if (de < 5 && HarmOf(b).High > 0) { b.Harm.High -= de < 3.2f ? 2 : 0.45f; if (b.Harm.High <= 0) BurstDoor(b, true); told = true; } }
            if (told) { HarmOf(b).By = by; Loosen(b); b.Harm.Day = Day; b.Harm.Told = false; Changed(b); if (b.Kind == BKind.Bank || b.Biz != null) Safe(b, p, k); if (inB == b.Id) inB = b.Id; }
        }
        foreach (var q in PeopleNear(at.X, at.Y, far).ToList())
        {
            if (!q.Alive) continue; var d = Vector3.Distance(at, new(q.X, q.Y, StandHeight(q.X, q.Y, q.In, q.Level) + 0.9f)); if (d > far) continue; var open = q.In == inB && (inB < 0 || q.Level == level); var torn = !open && q.In >= 0 && B(q.In).Harm?.F != null && d < 4; Hurt(q, 135 * k * (open ? 1 : torn ? 0.5f : 0.28f) * // a wall that gives way still takes the worst of it
 (1 - d / (far + 1)), by, "was blown up");
        }
        Noise(at.X, at.Y, 90, "An explosion shakes you awake!"); foreach (var a in AnimalsNear(at.X, at.Y, far).ToList()) if (!a.Dead) KillAnimal(a, by); foreach (var a in AnimalsNear(at.X, at.Y, 90)) if (!a.Dead && a.Rider < 0) Startle(a, at.X, at.Y);
        if (inB < 0 && at.Z - HeightAt(at.X, at.Y) < 2) { foreach (var t in TreesNear(at.X, at.Y, 5 * k).ToList()) if (!t.Stump) Topple(t, MathF.Atan2(t.Y - at.Y, t.X - at.X), by); for (var j = -3; j <= 3; j++) for (var i = -3; i <= 3; i++) if (i * i + j * j < 10) Tread(at.X + i, at.Y + j, 200); }
        foreach (var c in Charges) if (c.Fuse < 0 || c.Fuse > 0.3f) if (Vector3.Distance(c.At, at) < 2.6f * k && Vector3.Distance(c.At, at) > 0.01f) { c.Fuse = R.F(0.06f, 0.22f); c.By = by; } Boxes.RemoveAll(x => { if (Vector3.Distance(x.At, at) > 1.6f * k) return false; Wires.RemoveAll(w => w.A == x.Id || w.B == x.Id); return true; }); Wires.RemoveAll(w => { for (var i = 0; i < w.X.Count; i++) if (Vector2.DistanceSquared(new(w.X[i], w.Y[i]), new(at.X, at.Y)) < 0.8f && MathF.Abs(w.Z[i] - at.Z) < 1.5f && R.Chance(0.5f)) return true; return false; });
        foreach (var q in PeopleNear(at.X, at.Y, 55).ToList()) if (!q.IsPlayer && q.Alive && q.Id != by && q.JailUntil < Time && q.FoeUntil < Time) { if (q.Pose == Pose.Sleep) { if (Vector2.Distance(q.Pos, new(at.X, at.Y)) < 40) q.Plan.Clear(); continue; } if (SlotOf(q)?.Trade != Trade.Lawman && !q.Deputy && Vector2.Distance(q.Pos, new(at.X, at.Y)) < 34) Panic(q, at.X, at.Y); }
        Kindled(at, inB, level, k, by); var who = P(by); if (who == null) return; var town = TownAt(at.X, at.Y); if (worst >= 0) { var b = B(worst); Crime(who, Ev.Blast, $"{who.Name} blew {(most > 260 ? "half of" : most > 60 ? "a great hole in" : "a hole in")} {NameOf(b)}{(town != null ? $" in {town.Name}" : "")} with dynamite.", b.Owner == by ? 1200 : 6000, at.X, at.Y, b.Owner, worst); } else if (town != null) Crime(who, Ev.Blast, $"{who.Name} set off dynamite {Where(who)}.", 3000, at.X, at.Y);
    }
    public void Blast(float x, float y, int by = -9) => Explode(new(x, y, HeightAt(x, y) + 0.2f), -1, 0, 1, by == -9 ? You : by);

    /// <summary>A charge close enough to a safe opens it, and the money lies there for whoever dares.</summary>
    void Safe(Building b, Vector3 p, float k)
    {
        if (b.Biz == null || b.Biz.Till <= 0) return; foreach (var f in PlanOf(b).Items) if (f.Kind == Furn.Safe && Vector3.Distance(new(f.U, f.V, Shell.Floor + 0.8f + f.Level * LevelH), p) < 2.9f * k) { if (BlowVault(b)) return; var n = b.Biz.Till * 9 / 10; if (n <= 0) return; b.Biz.Till -= n; b.Loose += n; Toast("The safe is open."); return; }
    }

    // ------------------------------------------------------------------ glass and doors

    /// <summary>Something has struck a window. It cracks round the hole, and after enough of them it falls out of its frame.</summary>
    public void CrackPane(Building b, int win, float a, float z, float force)
    {
        var h = HarmOf(b); var p = h.Of(win); if (p == null) h.Panes.Add(p = new Pane { Win = win, Seed = R.I(1 << 30) }); if (p.Out) return; var w = Shell.Windows(b)[win]; a = Math.Clamp(a, w.A - w.W / 2 + 0.05f, w.A + w.W / 2 - 0.05f); z = Math.Clamp(z, w.Z + 0.05f, w.Z + w.H - 0.05f); p.Holes.Add(new Mark { Side = (byte)w.Side, A = a, Z = z, R = force });
        var sum = 0f; foreach (var m in p.Holes) sum += m.R; var at = b.ToWorld(Shell.On(b, w.Side, a, 0).X, Shell.On(b, w.Side, a, 0).Y); if (sum >= 1) Smash(b, win, false); else { Emit(Fxk.Crack, at.X, at.Y, b.Z + z, force); Changed(b); } h.Day = Day;
    }
    public void Smash(Building b, int win, bool sash)
    {
        var h = HarmOf(b); var p = h.Of(win); if (p == null) h.Panes.Add(p = new Pane { Win = win, Seed = R.I(1 << 30) }); var w = Shell.Windows(b)[win]; if (!p.Out) { var q = Shell.On(b, w.Side, w.A, 0); var at = b.ToWorld(q.X, q.Y); Emit(Fxk.Shatter, at.X, at.Y, b.Z + w.Z + w.H / 2, w.W * w.H, b.Id); } p.Out = true; p.NoSash |= sash; h.Day = Day; Changed(b);
    }
    void BurstDoor(Building b, bool high)
    {
        var h = HarmOf(b); if (high) h.High = 0; else h.Door = 0; var at = high ? b.ToWorld(Shell.BalcU, 0) : b.ToWorld(b.DoorU, 0); Emit(Fxk.Burst, at.X, at.Y, b.Z + Shell.Floor + (high ? LevelH : 0) + 1, 0, b.Id); h.Day = Day; Changed(b);
    }

    /// <summary>A bullet has reached a wall. Glass lets it by with a hole in it, an open or broken door does too, and everything else stops it or very nearly.</summary>
    bool Pierce(Bullet s, Building b, int side, float a, float z)
    {
        if (Shell.Cave(b.Kind)) return side == 0 && z < Shell.Floor + 2.3f && MathF.Abs(a - b.DoorU) < 1.1f;
        var h = b.Harm; var (dw, dh, way, _) = Shell.DoorOf(b); var at = b.ToWorld(Shell.On(b, side, a, 0).X, Shell.On(b, side, a, 0).Y);
        if (side == 0 && z > Shell.Floor && z < Shell.Floor + dh && MathF.Abs(a - b.DoorU) < dw / 2) { if (way == Way.Barn && b.Kind != BKind.Carpenter || h is { Door: <= 0 } || way == Way.Bat && z is < 0.75f or > 1.75f) return true; h = HarmOf(b); h.Door -= s.Damage * 0.0045f; h.Marks.Add(new Mark { Side = 8, A = a, Z = z, R = 0.03f }); Emit(Fxk.Chop, at.X, at.Y); if (h.Door <= 0) BurstDoor(b, false); else Changed(b); s.Damage *= 0.6f; return s.Damage > 24; }
        if (Shell.Balcony(b) && side == 0 && z > Shell.Floor + LevelH && z < Shell.Floor + LevelH + Shell.BalcH && MathF.Abs(a - Shell.BalcU) < Shell.BalcW / 2) { if (h is { High: <= 0 }) return true; h = HarmOf(b); h.High -= s.Damage * 0.006f; if (h.High <= 0) BurstDoor(b, true); else Changed(b); s.Damage *= 0.6f; return s.Damage > 24; }
        var wins = Shell.Windows(b); for (var i = 0; i < wins.Count; i++) { var w = wins[i]; if (w.Side != side || MathF.Abs(a - w.A) > w.W / 2 || z < w.Z || z > w.Z + w.H) continue; if (h?.Of(i) is { Out: true }) return true; CrackPane(b, i, a, z, s.Damage < 20 ? 0.2f : s.Damage > 45 ? 0.45f : 0.34f); if (s.By == You) Broke(b, "shot out a window at", 250); s.Damage *= 0.85f; return true; }
        if (h?.F is { } f && f.Clear(side, a, z)) return true; h = HarmOf(b); if (h.Marks.Count > 90) h.Marks.RemoveAt(0); h.Marks.Add(new Mark { Side = (byte)side, A = a, Z = z, R = s.Damage < 20 ? 0.02f : 0.03f }); Changed(b); Emit(b.Spec.Walls is Walls.Brick or Walls.Stone ? Fxk.Spark : Fxk.Chop, at.X, at.Y, b.Z + z); return false;
    }
    /// <summary>Breaking things is a small crime, and nobody reports the same house twice in one go.</summary>
    void Broke(Building b, string did, long bounty) { if (b.Owner == You || _tattled.GetValueOrDefault(b.Id, -99) > Time - 20) return; _tattled[b.Id] = Time; Crime(Player, Ev.Broke, $"{Player.Name} {did} {NameOf(b)}.", bounty, Player.X, Player.Y, b.Owner, b.Id); }

    // ------------------------------------------------------------------ what is in front of somebody

    public readonly record struct Spotted(Building B, int Side, float A, float Z, bool Inside, float Far) { public Vector2 At(float o) { var q = Shell.On(B, Side, A, Inside ? -0.26f - o : o); return B.ToWorld(q.X, q.Y); } }
    /// <summary>The wall straight ahead, if there is one within reach.</summary>
    public Spotted? WallAhead(Person p, float dir, float reach)
    {
        var d = Along(dir); if (p.In >= 0 && Buildings[p.In] is { } r && !(p.Level == 1 && Shell.Balcony(r) && r.ToLocal(p.X, p.Y).Y < 0))
        {
            var a = r.ToLocal(p.X, p.Y); var v = r.ToLocal(p.X + d.X, p.Y + d.Y) - a; var best = reach; var side = -1; void Try(int s, float gap, float speed) { if (speed < 0.05f) return; var t = gap / speed; if (t >= 0 && t < best) { best = t; side = s; } }
            Try(0, a.Y - 0.26f, -v.Y); Try(1, r.W - 0.26f - a.X, v.X); Try(2, r.D - 0.26f - a.Y, v.Y); Try(3, a.X - 0.26f, -v.X); if (side < 0) return null; var q = a + v * best; return new(r, side, (side & 1) == 0 ? q.X : q.Y, Up(p, r) + 1.1f, true, best);
        }
        foreach (var b in BuildingsNear(p.X, p.Y, reach + 1))
        {
            if (b.Ruined || b.Project >= 0 && b.Harm == null) continue; var a = b.ToLocal(p.X, p.Y); var v = b.ToLocal(p.X + d.X, p.Y + d.Y) - a; var best = reach; var side = -1; void Try(int s, float gap, float speed, float along, float run, float len) { if (speed < 0.05f || gap < -0.4f) return; var t = MathF.Max(0, gap / speed); var x = along + run * t; if (t < best && x > 0.02f && x < len - 0.02f) { best = t; side = s; } }
            Try(0, -a.Y, v.Y, a.X, v.X, b.W); Try(1, a.X - b.W, -v.X, a.Y, v.Y, b.D); Try(2, a.Y - b.D, -v.Y, a.X, v.X, b.W); Try(3, -a.X, v.X, a.Y, v.Y, b.D); if (side < 0) continue; var q = a + v * best; return new(b, side, (side & 1) == 0 ? q.X : q.Y, Up(p, b) + 1.1f, false, best);
        }
        return null;
    }
    static int WinAt(Building b, int side, float a, float z, float wide = 0) { var l = Shell.Windows(b); for (var i = 0; i < l.Count; i++) if (l[i].Side == side && MathF.Abs(l[i].A - a) < l[i].W / 2 + wide && z > l[i].Z - wide && z < l[i].Z + l[i].H + wide) return i; return -1; }

    /// <summary>An axe, a knife, a boot or a fist against whatever wall, window or door is in front.</summary>
    bool Strike(Person p, float dir)
    {
        var wall = WallAhead(p, dir, 1.35f); if (SmashUp(p, dir, MathF.Min(1.25f, wall?.Far ?? 9))) return true; if (wall is not { } s) return false; var b = s.B; var tool = p.Drawn ? p.Weapon : G.Count; var axe = Goods.Hews(tool); var h = b.Harm; var at = s.At(0.1f); var (dw, _, way, _) = Shell.DoorOf(b); var level = (int)((s.Z - Shell.Floor) / LevelH);
        var low = s.Side == 0 && level == 0 && MathF.Abs(s.A - b.DoorU) < dw / 2 + 0.15f && !(way == Way.Barn && b.Kind != BKind.Carpenter); var high = s.Side == 0 && level == 1 && Shell.Balcony(b) && MathF.Abs(s.A - Shell.BalcU) < Shell.BalcW / 2 + 0.15f;
        if (low || high)
        {
            h = HarmOf(b); if ((low ? h.Door : h.High) <= 0) return false; var hit = (tool == G.Broadaxe ? 0.42f : axe ? 0.24f : tool == G.Knife ? 0.06f : 0.11f) * R.F(0.8f, 1.2f) * (way == Way.Bat ? 3 : way == Way.Barn ? 0.6f : 1); if (low) h.Door -= hit; else h.High -= hit; Emit(axe ? Fxk.Chop : Fxk.Thud, at.X, at.Y, b.Z + s.Z); h.Marks.Add(new Mark { Side = (byte)(low ? 8 : 9), A = s.A + R.F(-0.2f, 0.2f), Z = s.Z + R.F(-0.4f, 0.2f), R = axe ? 0.09f : 0.04f }); Changed(b);
            if ((low ? h.Door : h.High) <= 0) { BurstDoor(b, high); if (p.IsPlayer) Broke(b, "broke down the door of", 900); } return true;
        }
        var win = WinAt(b, s.Side, s.A, s.Z + 0.35f, 0.12f); if (win >= 0)
        {
            if (h?.Of(win) is { Out: true } g) { if (g.NoSash || !axe) return false; g.NoSash = true; Emit(Fxk.Chop, at.X, at.Y, b.Z + s.Z); Changed(b); return true; } if (axe) Smash(b, win, true); else CrackPane(b, win, s.A, s.Z + 0.35f, tool == G.Count ? 0.52f : 0.7f); if (tool == G.Count && b.Harm.Of(win).Out) { Hurt(p, 3, -1, "bled to death from a cut hand"); Gesture(p, Gest.Flinch, 0.4f); } if (p.IsPlayer) Broke(b, "broke a window at", 200); return true;
        }
        if (tool == G.Count) { Emit(Fxk.Thud, at.X, at.Y, b.Z + s.Z); return true; } var hard = b.Spec.Walls is Walls.Brick or Walls.Stone; Emit(hard ? Fxk.Spark : Fxk.Chop, at.X, at.Y, b.Z + s.Z); if (!axe || Shell.Cave(b.Kind)) return true; if (b.Ruined) return false; var f = FabricOf(b); if (f.Chop(s.Side, s.A, s.Z - 0.1f, hard ? 6 : 9, s.Inside)) { _shaky.Add(b.Id); b.Harm.By = p.Id; b.Harm.Day = Day; if (p.IsPlayer) Broke(b, "took an axe to", 700); } Changed(b); return true;
    }

    // ------------------------------------------------------------------ coming down

    void TickHarm()
    {
        if (Rubble.Count > 0 && Due(60, 53)) SweepRubble(); if (_shaky.Count == 0) return; foreach (var id in _shaky.ToArray())
        {
            var b = B(id); if (b?.Harm?.F is not { } f) { _shaky.Remove(id); continue; } if (f.Stir <= 0) { _shaky.Remove(id); Settled(b); continue; }
            var still = !f.Leaning; var moved = f.Settle(); if (still && f.Leaning) Going(b, f); if (!moved) continue; if (f.Toppled && f.LeanR > 0 && f.Dropped.Count > 150) Landed(b, f); var h = b.Harm; var n = f.Dropped.Count; h.Heap += n; h.Heaped += n; Changed(b); var what = NameOf(b); for (var i = 0; i < Math.Min(5, 1 + n / 8); i++) { var d = f.Dropped[R.I(n)]; var at = b.ToWorld(d.X, d.Y); Emit(Fxk.Crumble, at.X, at.Y, b.Z + d.Z, Math.Min(1, n / 60f), f.Mass ? 1 : 0); }
            foreach (var p in PeopleNear(b.Center.X, b.Center.Y, MathF.Max(b.W, b.D)).ToList())
            {
                if (!p.Alive || p.In != b.Id && (p.In >= 0 || !b.Contains(p.X, p.Y, 1.3f))) continue; var q = b.ToLocal(p.X, p.Y); var z = Up(p, b) + 1.5f; var hit = 0; foreach (var d in f.Dropped) if (d.Z > z && MathF.Abs(d.X - q.X) < 0.9f && MathF.Abs(d.Y - q.Y) < 0.9f) hit++;
                if (hit > 0 && R.Chance(0.55f)) Hurt(p, Math.Min(42, hit * (f.Mass ? 5.5f : 2.6f)) * R.F(0.6f, 1.3f), h.By, $"was crushed when {what} came down"); if (p.Alive && !p.IsPlayer && n > 12 && p.FoeUntil < Time) Panic(p, b.Center.X, b.Center.Y);
            }
            Crush(b, f); f.Dropped.Clear(); Loosen(b); Plunges(b);
        }
    }
    /// <summary>A side of the house has gone and what lay on it begins to go over: the frame twists, the glass springs out, and whoever can run runs.</summary>
    void Going(Building b, Fabric f)
    {
        var wins = Shell.Windows(b); for (var i = 0; i < wins.Count; i++) if (wins[i].Level > f.LeanL || wins[i].Level == f.LeanL && R.Chance(0.5f)) Smash(b, i, false); if (f.LeanL == 0 && b.Harm.High > 0 && Shell.Balcony(b)) BurstDoor(b, true);
        Emit(Fxk.Groan, b.Center.X, b.Center.Y, b.Z + Shell.Floor + (f.LeanL + 1) * LevelH); foreach (var p in PeopleNear(b.Center.X, b.Center.Y, MathF.Max(b.W, b.D) + 4).ToList()) if (p.Alive && !p.IsPlayer && p.FoeUntil < Time && p.JailUntil < Time) { if (R.Chance(0.3f)) Say(p, R.Pick(new[] { "It's coming down!", "The roof! Get out!", "Run! She's going!" }), 4); Panic(p, b.Center.X, b.Center.Y); }
    }
    /// <summary>And there it lies. The ground shakes and the dust comes out of every opening.</summary>
    void Landed(Building b, Fabric f)
    {
        Emit(Fxk.TreeFall, b.Center.X, b.Center.Y, b.Z + 1); var len = Shell.Len(b, f.LeanS); for (var i = 0; i < 7; i++) { var q = Shell.On(b, f.LeanS, len * (i + 0.5f) / 7, R.F(-1.5f, 0.8f)); var at = b.ToWorld(q.X, q.Y); Emit(Fxk.Crumble, at.X, at.Y, b.Z + 0.8f, 1, f.Mass ? 1 : 0); }
    }
    /// <summary>A window or a door cannot stay where it is when the wall it was nailed to has gone.</summary>
    void Loosen(Building b)
    {
        var h = b.Harm; if (h.F is not { } f) return; var wins = Shell.Windows(b); for (var i = 0; i < wins.Count; i++) { var w = wins[i]; if (h.Of(i) is { NoSash: true }) continue; var z = w.Z + w.H / 2; float a0 = MathF.Max(0.05f, w.A - w.W / 2 - 0.15f), a1 = MathF.Min(Shell.Len(b, w.Side) - 0.05f, w.A + w.W / 2 + 0.15f); if (f.Clear(w.Side, a0, z) || f.Clear(w.Side, a1, z)) Smash(b, i, true); }
        var (dw, _, _, _) = Shell.DoorOf(b); if (h.Door > 0 && (f.Clear(0, MathF.Max(0.05f, b.DoorU - dw / 2 - 0.15f), 1.4f) || f.Clear(0, MathF.Min(b.W - 0.05f, b.DoorU + dw / 2 + 0.15f), 1.4f))) BurstDoor(b, false); if (h.High > 0 && Shell.Balcony(b) && (f.Clear(0, Shell.BalcU - Shell.BalcW / 2 - 0.15f, Shell.Floor + LevelH + 1.2f) || f.Clear(0, Shell.BalcU + Shell.BalcW / 2 + 0.15f, Shell.Floor + LevelH + 1.2f))) BurstDoor(b, true);
    }
    /// <summary>Whoever has nothing left under their feet goes down to the floor below.</summary>
    void Plunges(Building b) { foreach (var p in PeopleNear(b.Center.X, b.Center.Y, MathF.Max(b.W, b.D)).ToList()) if (p.In == b.Id) Plunge(p, b); }
    void Plunge(Person p, Building b)
    {
        if (p.Level <= 0 || b.Harm?.F is not { } f) return; var q = b.ToLocal(p.X, p.Y); if (PlanOf(b).OnStairs(q) || f.HasFloor(p.Level, q.X, q.Y)) return; var n = 0; if (q.Y < 0) { n = p.Level; p.Level = 0; p.In = -1; } else while (p.Level > 0 && !f.HasFloor(p.Level, q.X, q.Y)) { p.Level--; n++; } Fall(p, n * LevelH);
    }
    [JsonIgnore] readonly List<Person> _falling = new();
    /// <summary>The player and others drop this far and land hard.</summary>
    void Fall(Person p, float far) { using var served = As(p); if (far < 0.5f) return; p.Lift = far; p.LiftV = 0; if (!p.IsPlayer && !_falling.Contains(p)) _falling.Add(p); p.Busted = MathF.Max(0, far - 1.6f) * 8.5f; p.Plan.Clear(); p.Path = null; if (p.IsPlayer) Busy = null; }
    /// <summary>Brings anybody in the air down to the ground. The player is done once for every picture, everyone else with the tick.</summary>
    void Airborne(Person p, float dt) { if (p.Lift <= 0 && p.LiftV == 0) return; p.LiftV -= 9.8f * dt; p.Lift += p.LiftV * dt; if (p.Lift > 0) return; p.Lift = p.LiftV = 0; if (p.Busted <= 0) return; var d = p.Busted * R.F(0.8f, 1.2f); p.Busted = 0; Emit(Fxk.Thud, p.X, p.Y, StandHeight(p.X, p.Y, p.In, p.Level)); if (p.Alive) Hurt(p, d, -1, "was killed by a fall"); }

    /// <summary>The dust has cleared. Is it a hole in the wall, a house nobody can live in, or a heap of boards?</summary>
    void Settled(Building b)
    {
        var h = b.Harm; var f = h.F; if (b.Ruined) return; var w = f.Wrecked; var (_, frame, floor, roof) = f.Lost; b.Condition = Math.Clamp(1 - w, 0.05f, b.Condition); b.MeshVersion++; if (b.Kind == BKind.Sheriff) Breakout(b, f); foreach (var p in PeopleNear(b.Center.X, b.Center.Y, MathF.Max(b.W, b.D)).ToList()) if (p.In == b.Id) Plunge(p, b);
        if (frame > 0.6f || roof > 0.85f && frame > 0.35f) { Raze(b); return; } if (w > 0.2f && !h.Unfit) Empty(b, "is not safe to stand up in"); if (!h.Told) Gawk(b); h.Told = true;
    }
    /// <summary>A hole in the wall of a jail is a door.</summary>
    void Breakout(Building b, Fabric f)
    {
        var holes = new List<Vector2>(); for (var s = 0; s < 4; s++) for (var a = 0.5f; a < Shell.Len(b, s); a += 0.5f) if ((s != 0 || MathF.Abs(a - b.DoorU) > 1.2f) && f.Through(s, a, 0)) holes.Add(Shell.On(b, s, a, 0)); if (holes.Count == 0 && f.Lost.frame <= 0.12f) return;
        foreach (var p in People)
        {
            if (!p.Alive || p.JailAt != b.Id || p.JailUntil <= Time) continue; if (p.IsPlayer) { LetLoose(p, b, $"{p.Name} walked out through a hole in the wall of the {T(b.Town)?.Name} jail.", "There is a hole in the wall. Run."); if (!Beside(b, p, holes)) SetDown(p, BarsOf(b, p)); continue; }
            p.JailUntil = -1; p.JailAt = -1; p.Plan.Clear(); p.Bounty += 1500; Happen(Ev.Escape, $"{p.Name} walked out through a hole in the wall of the {T(b.Town)?.Name} jail.", 0.7f, p.X, p.Y, p.Id, -1, b.Id, b.Town); Panic(p, b.Center.X, b.Center.Y);
        }
    }
    void Gawk(Building b) { var n = 0; foreach (var q in PeopleNear(b.Center.X, b.Center.Y, 100).ToList()) if (n < 6 && !q.IsPlayer && q.Alive && q.In < 0 && q.Gang < 0 && q.Riding < 0 && q.Driving < 0 && q.FoeUntil < Time && q.Adult(Day) && R.Chance(0.3f)) { n++; var f = b.ToWorld(b.DoorU + R.F(-5, 5), -R.F(6, 9)); Do(q, $"looking at what is left of {NameOf(b)}", Wait(R.F(4, 10), Pose.Stand), Go(f), Wait(R.F(10, 30), Pose.Stand)); } }

    /// <summary>Everybody out, and nobody back in until it has been mended.</summary>
    void Empty(Building b, string why, bool quiet = false)
    {
        var h = HarmOf(b); h.Unfit = true; foreach (var id in b.Folk.ToList()) if (P(id) is { } q && !q.IsPlayer) { q.Home = -1; b.Folk.Remove(id); } foreach (var q in PeopleNear(b.Center.X, b.Center.Y, MathF.Max(b.W, b.D)).ToList()) if (q.In == b.Id && !q.IsPlayer && q.Alive && q.JailUntil <= Time) { q.Plan.Clear(); Do(q, "getting out", Go(b.Front, true)); } foreach (var hl in Hauls) if (hl.From == b.Id && hl.State is HaulState.Waiting or HaulState.Taken) CancelHaul(hl); if (quiet) return;
        Happen(Ev.Blast, $"{Upper(NameOf(b))}{(T(b.Town) is { } t ? $" in {t.Name}" : "")} {why}. Nobody will go in until it has been put right.", 0.6f, b.Center.X, b.Center.Y, h.By, b.Owner, b.Id, b.Town);
    }
    static string Upper(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>Nothing left but a heap.</summary>
    public void Raze(Building b)
    {
        var h = HarmOf(b); var what = Upper(NameOf(b)); h.Unfit = true; h.Told = true; if (b.Project >= 0) { var pr = Projects[b.Project]; pr.Done = true; GiveBack(pr); b.Project = -1; } if (h.Mend >= 0) { var pr = Projects[h.Mend]; pr.Done = true; GiveBack(pr); h.Mend = -1; } foreach (var hl in Hauls) if (hl.From == b.Id && hl.State is HaulState.Waiting or HaulState.Taken) CancelHaul(hl); else if (hl.To == b.Id) LoseHaul(hl);
        Happen(Ev.Blast, $"{what}{(T(b.Town) is { } t ? $" in {t.Name}" : "")} has come down. There is nothing left of it but boards and dust.", 0.85f, b.Center.X, b.Center.Y, h.By, b.Owner, b.Id, b.Town); if (b.Biz is { Closed: false }) { var till = b.Biz.Till * 6 / 10; b.Biz.Till -= till; b.Loose += till; CloseBiz(b, "lies in pieces"); } b.ForSale = false;
        foreach (var p in People) { if (p.Home == b.Id) p.Home = -1; if (p.JailAt == b.Id) { if (p.IsPlayer && p.Alive && p.JailUntil > Time) LetLoose(p, b, $"{p.Name} got out when the {T(b.Town)?.Name} jail came down.", "The jail is coming down. Run."); p.JailAt = -1; p.JailUntil = -1; } if (p.In != b.Id) continue; var z = p.Level * LevelH; p.In = -1; p.Level = 0; p.LastX = p.X; p.LastY = p.Y; if (p.Alive) { if (z > 0) Fall(p, z); p.Plan.Clear(); p.Path = null; } } b.Folk.Clear(); for (var i = 0; i < Goods.N; i++) { var n = b.Stock[i] * 7 / 10; if (n > 0) Use(b.Stock, (G)i, n); }
        b.Loose += b.Tin; b.Tin = 0; b.Missed = 0; b.Ruined = true; if (h.F is { } bones) { var n0 = bones.Fallen; bones.Stumps(); n0 = bones.Fallen - n0; bones.Dropped.Clear(); h.Heap += n0; h.Heaped += n0; } for (var y = b.Y0; y < b.Y0 + b.WY; y++) for (var x = b.X0; x < b.X0 + b.WX; x++) if (InMap(x, y)) Block[y * Row + x] = (byte)(Block[y * Row + x] & ~(int)Blk.Wall); foreach (var c in Charges) if (c.B == b.Id) c.Loose = true; Changed(b); Gawk(b);
    }
    void GiveBack(Project p) { if (p.Budget <= 0) return; if (p.Payer == -1 && T(p.Town) is { } t) t.Treasury += p.Budget; else if (P(p.Payer) is { Alive: true } o) o.Money += p.Budget; else Ledger.MoneyOut += p.Budget; p.Budget = 0; }

    // ------------------------------------------------------------------ putting it right

    /// <summary>What it takes to mend a building, out of what it took to raise it.</summary>
    public (Dictionary<G, int> need, float labor) MendingOf(Building b)
    {
        var h = b.Harm; var need = new Dictionary<G, int>(); void Add(G g, float n) { var k = (int)MathF.Ceiling(n - 0.001f); if (k > 0) need[g] = need.GetValueOrDefault(g) + k; } var labor = 0f; var (skin, frame, floor, roof) = h.F?.Lost ?? default; var part = h.F == null ? 0 : Math.Max((skin + frame + floor + roof) / 4, h.F.LostCells > 0 ? 0.01f : 0);
        foreach (var q in b.Spec.Cost) { if (q.Good is G.Glass or G.Stone) continue; Add(q.Good, q.N * part * 0.9f); } var panes = h.Panes.Count(p => p.Out || p.Holes.Count > 0); if (panes > 0) Add(G.Glass, Math.Max(1, panes * 0.7f)); var doors = (h.Door < 0.6f ? 1 : 0) + (h.High < 0.6f ? 1 : 0); if (doors > 0) { Add(G.Plank, doors * 3); Add(G.Nails, doors); }
        var extra = 0f; Joinery(b, PlanOf(b), Add, ref extra); labor = extra + b.Spec.Labor * 60 * part * 1.1f + panes * 10 + doors * 18 + h.Heap * 0.12f + 6; return (need, labor);
    }
    long MendCost(Building b, Dictionary<G, int> need, float labor) { long c = 0; foreach (var (g, n) in need) c += PriceIn(Math.Max(0, b.Town), g) * n; return c * 5 / 4 + (long)(labor * HandRate) + 40; }

    /// <summary>Takes the money for repairs from whoever the place belongs to. Returns false when they have not got it.</summary>
    bool Charge(Building b, long c, out int payer)
    {
        payer = -3; if (P(b.Owner) is { Alive: true, IsPlayer: false } o && o.Money + (b.Biz is { Closed: false } y && y.Owner == o.Id ? y.Till : 0) > c + 300) { payer = o.Id; var a = b.Biz is { Closed: false } z && z.Owner == o.Id ? Math.Min(c, z.Till) : 0; if (a > 0) b.Biz.Till -= a; o.Money -= c - a; return true; }
        if (b.Biz is { Closed: false, Owner: < -1 }) { Ledger.MoneyIn += c; return true; } if (T(b.Town) is { } t && (b.Biz?.Owner == -1 || Specs.Public(b.Kind) || b.Harm.Day < Day - 4) && t.Treasury > c * (Specs.Public(b.Kind) ? 1 : 2)) { payer = -1; t.Treasury -= c; return true; } return false;
    }
    void MendDay(Town t)
    {
        foreach (var b in Buildings)
        {
            if (b.Harm is not { } h || b.Town != t.Id || _shaky.Contains(b.Id) || b.Project >= 0 || Ablaze.Contains(b.Id)) continue; if (h.Mend >= 0 && !Projects[h.Mend].Done) continue; h.Mend = -1;
            if (b.Ruined) { Rebuild(b, t); continue; } if (h.F == null && h.Fit?.Any(x => x <= 0) != true && h.Panes.Count == 0 && h.Door > 0.6f && h.High > 0.6f) { if (h.Day < Day - 2) { SweepUp(b, h.Heap); b.Harm = null; b.Blaze = null; b.Plan?.Refit(null); b.MeshVersion++; } continue; }
            var (need, labor) = MendingOf(b); var mine = Ours(b.Owner); var cost = MendCost(b, need, labor); var payer = mine ? b.Owner : 0; if (!mine && !Charge(b, cost, out payer)) continue; var p = new Project { Id = Projects.Count, Building = b.Id, Town = b.Town, Labor = labor, Payer = payer, Budget = mine ? 0 : cost, Started = Day, Why = "repair", Player = mine }; foreach (var (g, n) in need) p.Need[(int)g] = n; Projects.Add(p); h.Mend = p.Id;
        }
    }
    /// <summary>First the heap is cleared away and whatever is still good is saved. Then somebody builds again, if anybody can.</summary>
    void Rebuild(Building b, Town t)
    {
        var h = b.Harm; if (h.Heap > 0) { var labor = 20 + h.Heap * 0.10f; var cost = (long)(labor * HandRate) + 10; var mine = Ours(b.Owner); var payer = mine ? b.Owner : 0; if (!mine && !Charge(b, cost, out payer)) { if (t.Treasury < cost * 2) return; t.Treasury -= cost; payer = -1; } var p = new Project { Id = Projects.Count, Building = b.Id, Town = b.Town, Labor = labor, Payer = payer, Budget = mine ? 0 : cost, Started = Day, Why = "clear", Player = mine }; Projects.Add(p); h.Mend = p.Id; return; }
        if (Ours(b.Owner) || h.Day > Day - 2) return; var price = EstimateCost(b.Kind, t.Id, b.Tier); if (Projects.Count(x => !x.Done && x.Town == t.Id) >= 4) return; var who = P(b.Owner) is { Alive: true } own && own.Money > price * 11 / 10 ? own : null; var town = Specs.Public(b.Kind) && t.Treasury > price * 3 / 2;
        if (who == null && !town) { if (Day - h.Day < 12 || b.Biz != null && CountAll(t.Id, b.Kind) > 0) return; foreach (var p in People) if (p is { Alive: true, IsPlayer: false } && p.Gang < 0 && p.Town == t.Id && p.Adult(Day) && p.Money > price * 5 / 4 && (who == null || p.Ambition > who.Ambition)) who = p; if (who == null) return; }
        b.Harm = null; b.Plan = null; b.Ruined = false; b.Condition = 1; if (town) t.Treasury -= price; else { who.Money -= price; b.Owner = who.Id; } if (b.Biz != null) { b.Biz.Closed = false; b.Biz.BadDays = 0; if (!town) { b.Biz.Owner = who.Id; b.Sign = b.Biz.Name ?? b.Sign; } else b.Biz.Owner = -1; } StartProject(b, town ? -1 : who.Id, price, "rebuild"); Happen(Ev.Built, $"{(town ? "The town council" : who.Name)} is building {(b.Biz != null ? b.Biz.Name : $"the {b.Spec.Name.ToLowerInvariant()}")} up again in {t.Name}.", 0.5f, b.Center.X, b.Center.Y, town ? -1 : who.Id, -1, b.Id, b.Town);
    }
    /// <summary>The hammering shows: first the rubble goes, then the pieces come back in the order a builder would set them.</summary>
    void MendStep(Project p, float before)
    {
        var b = B(p.Building); if (b.Harm is not { } h) return; var now = p.Progress; var left = Math.Max(0.001f, 1 - before); var clear = p.Why == "clear" ? 1f : 0.25f; SweepUp(b, h.Heaped * (now - before) / clear); if (p.Why == "clear") { if ((int)(before * 24) != (int)(now * 24)) Changed(b); return; }
        if (now < clear || (int)(before * 24) == (int)(now * 24)) return; SweepUp(b, h.Heap); var did = Math.Clamp(((int)(now * 24) / 24f - (int)(before * 24) / 24f) / Math.Max(0.04f, 1 - (int)(before * 24) / 24f), 0, 1); if (h.F is { } f) f.Restore((int)MathF.Ceiling(f.LostCells * did)); Refurnish(b, did); Changed(b);
    }
    void MendDone(Project p)
    { using var served = As(p.Payer);
        var b = B(p.Building); var h = b.Harm; GiveBack(p); if (h == null) return; h.Mend = -1; SweepUp(b, h.Heap); if (p.Why == "clear") { h.Day = Day; var burnt = b.Blaze is { } bz ? 1 - bz.Worst / (float)bz.Heat.Length : 1; b.Blaze = null; foreach (var q in b.Spec.Cost) if (q.Good is G.Plank or G.Brick or G.Log or G.CutStone or G.Iron) { var n = (int)(q.N / 5 * (Flammable(q.Good) ? burnt : 1)); if (n > 0 && Buildings.Find(x => x.Town == b.Town && x.Kind is BKind.Carpenter or BKind.Store && x.Done && x.Biz is { Closed: false }) is { } yard) Make(yard.Stock, q.Good, n); } Changed(b); if (p.Player) Toast("The wreck has been cleared away."); return; }
        var big = h.Unfit; var f = h.F; b.Harm = null; b.Blaze = null; b.Condition = 1; b.MeshVersion++; if (f != null) b.Plan = null; else b.Plan?.Refit(null); if (b.Biz == null && big && P(b.Owner) is { Alive: true, IsPlayer: false } own) MoveIn(own, b); if (big) Happen(Ev.Built, $"{Upper(NameOf(b))}{(T(b.Town) is { } t ? $" in {t.Name}" : "")} has been put right again.", 0.4f, b.Center.X, b.Center.Y, b.Owner, -1, b.Id, b.Town); if (p.Player) Toast($"{Upper(NameOf(b))} is whole again.");
    }
}

public sealed partial class World
{
    // ------------------------------------------------------------------ windows as a way in, and other things to do with a broken house

    /// <summary>The ground floor window somebody outside is standing at, if any.</summary>
    public (Building b, int i)? WindowBy(Person p, float reach)
    {
        if (p.In >= 0 || p.Riding >= 0 || p.Driving >= 0) return null; (Building, int)? best = null; var bd = reach + 0.7f; foreach (var w in BuildingsNear(p.X, p.Y, reach + 0.6f))
        {
            if (w.Ruined || w.Project >= 0 && w.Harm == null) continue; var q = w.ToLocal(p.X, p.Y); var wins = Shell.Windows(w); for (var i = 0; i < wins.Count; i++)
            {
                var n = wins[i]; if (n.Level != 0 || (n.Side switch { 0 => q.Y > 0.1f, 1 => q.X < w.W - 0.1f, 2 => q.Y < w.D - 0.1f, _ => q.X > 0.1f })) continue; var at = Shell.On(w, n.Side, Math.Clamp((n.Side & 1) == 0 ? q.X : q.Y, n.A - n.W / 2, n.A + n.W / 2), 0); var d = Vector2.Distance(at, q); if (d >= reach) continue; var to = w.ToWorld(at.X, at.Y) - p.Pos; if (to.X * MathF.Cos(p.Dir) + to.Y * MathF.Sin(p.Dir) < 0) d += 0.7f; if (d < bd) { bd = d; best = (w, i); } // the one in front of their nose, not the one behind
            }
        }
        return best;
    }
     
    /// <summary>People do not care to be stared at through their own window.</summary>
    void Peep(Person p)
    {
        if (!Due(8)) return; if (Vel.LengthSquared() > 0.2f || Time - _shooed < 40 || WindowBy(p, 1.1f) is not { } at || !Specs.IsHome(at.b.Kind) || MyPlace(at.b)) { _peeping = 0; return; } _peeping += Dt * 8; if (_peeping < 7) return;
        foreach (var q in PeopleNear(p.X, p.Y, 9)) if (!q.IsPlayer && q.Alive && q.In == at.b.Id && q.Level == 0 && q.Pose != Pose.Sleep && q.LikeOf(You) < 0.4f && R.Chance(0.10f)) { _shooed = Time; _peeping = 0; q.Dir = MathF.Atan2(p.Y - q.Y, p.X - q.X); if (q.Plan.Count > 0) q.Plan.Insert(0, Wait(4)); Gesture(q, Gest.Point, 1.4f); Say(q, R.Pick(Night ? new[] { "Who's that at the window?", "There's a face at the window!", "Get off my porch!" } : new[] { "What are you staring at?", "This is not a shop window!", "Can I help you?" }), 5); var r = q.With(You); r.Like = Math.Max(-1, r.Like - 0.04f); r.Trust = Math.Max(-1, r.Trust - 0.05f); return; }
    }

    /// <summary>Is there no window here any more, because the wall it sat in has been blown away?</summary>
    static bool Gone(Building b, Win w)
    {
        if (b.Harm?.F is not { } f) return false; var end = Shell.Len(b, w.Side) - 0.05f; float a0 = MathF.Max(0.05f, w.A - w.W / 2 - 0.15f), a1 = MathF.Min(end, w.A + w.W / 2 + 0.15f), z = w.Z + w.H / 2; return f.Clear(w.Side, a0, z) || f.Clear(w.Side, a1, z) || f.Clear(w.Side, w.A, MathF.Max(0.3f, w.Z - 0.25f));
    }

    void HouseOptions(Person p, Action<Act, string, int, float, float> add)
    {
        if (p.Riding >= 0 || p.Driving >= 0) return; var b = p.In >= 0 ? B(p.In) : null; var near = b != null ? [b] : BuildingsNear(p.X, p.Y, 1.7f).ToList(); var shown = 0;
        foreach (var w in near)
        {
            if (w.Ruined || w.Project >= 0 && w.Harm == null) continue; var q = w.ToLocal(p.X, p.Y); var wins = Shell.Windows(w); var best = -1; var bd = b != null ? 1.6f : 1.25f; /* from inside there may be a table under it */ var porch = b != null && p.Level == 1 && q.Y < 0;
            for (var i = 0; i < wins.Count; i++) { var n = wins[i]; if (n.Level != p.Level || porch && n.Side != 0 || Gone(w, n)) continue; var at = Shell.On(w, n.Side, Math.Clamp((n.Side & 1) == 0 ? q.X : q.Y, n.A - n.W / 2, n.A + n.W / 2), 0); if (b == null && (n.Side switch { 0 => q.Y > 0.1f, 1 => q.X < w.W - 0.1f, 2 => q.Y < w.D - 0.1f, _ => q.X > 0.1f })) continue; var d = Vector2.Distance(at, q); if (d < bd) { bd = d; best = i; } }
            if (best >= 0 && shown++ == 0)
            {
                var n = wins[best]; var at = w.ToWorld(Shell.On(w, n.Side, n.A, 0).X, Shell.On(w, n.Side, n.A, 0).Y); var id = w.Id * 100 + best; var pane = w.Harm?.Of(best); if (pane is not { Out: true }) add(Act.Smash, pane == null ? "Break the window" : "Knock out the cracked window", id, at.X, at.Y);
                else if (n.W >= 0.55f) add(Act.Climb, b == null || porch ? "Climb in at the window" : p.Level == 0 || n.Side == 0 && p.Level == 1 && Shell.Balcony(w) ? "Climb out of the window" : "Climb out of the window (a long drop)", id, at.X, at.Y);
            }
            if (p.In < 0 && w.Owner == You && w.Harm is { Mend: >= 0 } h && Projects[h.Mend] is { Player: true, Done: false } pr && Vector2.Distance(w.DoorOut, p.Pos) < 3.4f) { var miss = Missing(pr, w, p); if (miss > 0) add(Act.Deposit, "Put materials by for the repairs", pr.Id, p.X, p.Y); if (!pr.Short(w.Stock)) add(Act.Build, "Mend the damage yourself", pr.Id, p.X, p.Y); var cost = MendCost(w, MendingOf(w).need, pr.Labor - pr.LaborDone); if (pr.Budget <= 0) add(Act.Order, $"Pay builders to mend it ({Goods.Money(cost)})", pr.Id, p.X, p.Y); }
        }
        var here = b ?? BuildingAt(p.X, p.Y); if (here is { Loose: > 0 }) add(Act.Grab, $"Gather up the money lying about ({Goods.Money(here.Loose)})", here.Id, p.X, p.Y);
    }
    string HouseAct(Option o)
    {
        var p = Player; var b = B(o.Act is Act.Grab ? o.Id : o.Act == Act.Order ? Projects[o.Id].Building : o.Id / 100); switch (o.Act)
        {
            case Act.Smash: { var n = Shell.Windows(b)[o.Id % 100]; Face(p, o); p.Pose = Pose.Punch; p.PoseT = 0; p.Cooldown = 0.5f; var tool = p.Weapon != G.Count && p.Inv[(int)p.Weapon] > 0 && p.Weapon is not (G.Dynamite or G.Blaster or G.Charge); if (tool) Smash(b, o.Id % 100, p.Weapon == G.Tools); else { CrackPane(b, o.Id % 100, n.A + R.F(-0.15f, 0.15f), n.Z + n.H * R.F(0.35f, 0.6f), 0.55f); if (b.Harm.Of(o.Id % 100).Out) { Hurt(p, 3, -1, "bled to death from a cut hand"); Toast("The glass goes, and some of the skin off your knuckles."); } } Broke(b, "broke a window at", 200); return null; }
            case Act.Climb:
            {
                var n = Shell.Windows(b)[o.Id % 100]; var q = b.ToLocal(p.X, p.Y); var a = (n.Side & 1) == 0 ? q.X : q.Y; a = Math.Clamp(a, n.A - n.W / 2 + 0.25f, n.A + n.W / 2 - 0.25f); if (n.W < 0.6f) a = n.A; var porch = p.In == b.Id && p.Level == 1 && q.Y < 0; var into = p.In < 0 || porch; var stay = Shell.Balcony(b) && n.Side == 0 && n.Level == 1; var go = Shell.On(b, n.Side, a, into ? -0.78f : 0.62f); if (into) go = Free(b, n, a); var to = b.ToWorld(go.X, go.Y); Face(p, o); Emit(Fxk.Cloth, p.X, p.Y);
                _climb = new Over { From = p.Pos, To = to, In = into || stay ? b.Id : -1, Level = into || stay ? n.Level : 0, Drop = into || stay ? 0 : n.Level * LevelH }; if (b.Harm?.Of(o.Id % 100) is { NoSash: false } && R.Chance(0.5f)) { Hurt(p, 2, -1, "bled to death from broken glass"); Toast("You cut yourself on what is left of the glass."); } if (into && p.In < 0) { if (Locked(b)) { _forced.Add(b.Id); Crime(p, Ev.Theft, $"{p.Name} climbed into {NameOf(b)} through a window.", 1000, p.X, p.Y, -1, b.Id); } } return null;
            }
            case Act.Grab: { var n = b.Loose; b.Loose = 0; p.Money += n; Emit(Fxk.Coin, p.X, p.Y); Toast($"{Goods.Money(n)} in your satchel."); if (b.Kind == BKind.Bank && Me.Raid is { } rd && rd.B == b.Id) rd.Took += n; else if (b.Owner != You) { Me.Robberies++; Crime(p, Ev.ShopRobbery, $"{p.Name} made off with {Goods.Money(n)} from {NameOf(b)}{(T(b.Town) is { } t ? $" in {t.Name}" : "")}.", 5000, p.X, p.Y, b.Owner, b.Id); } return null; }
            case Act.Order: { var pr = Projects[o.Id]; var c = MendCost(b, MendingOf(b).need, pr.Labor - pr.LaborDone); if (p.Money < c) return $"That would cost {Goods.Money(c)}."; p.Money -= c; pr.Budget += c; pr.Player = false; Toast("The builders will see to it as soon as the materials are there."); return null; }
        }
        return null;
    }
    static void Face(Person p, Option o) => p.Dir = MathF.Atan2(o.Y - p.Y, o.X - p.X);
    /// <summary>The nearest spot inside a window where there is room to stand.</summary>
    Vector2 Free(Building b, Win n, float a) { var pl = PlanOf(b); for (var deep = 0.78f; deep < 2.4f; deep += 0.25f) foreach (var off in new[] { 0, -0.5f, 0.5f, -1, 1 }) { var q = Shell.On(b, n.Side, Math.Clamp(a + off, 0.8f, Shell.Len(b, n.Side) - 0.8f), -deep); if (!pl.Blocked(n.Level, q.X, q.Y) && !pl.Blocked(n.Level, q.X - 0.2f, q.Y) && !pl.Blocked(n.Level, q.X + 0.2f, q.Y)) return q; } return Shell.On(b, n.Side, a, -0.8f); }

    // the checks drive these by hand
    public void TickBulletsForTest() => TickBullets(); public void SwingForTest(float dir) { Ctl.Aim = true; Swing(Player); Ctl.Aim = false; } public void PayOutForTest() => PayOut(Player); public void GridsForTest() => RebuildGrids(); public Reply SayForTest(Person q, Topic t) { Conv = new Talk { With = q.Id }; var r = Answer(q, t, "", null); Conv = null; return r; } public bool OffersForTest(Person q, Topic t) { Conv = new Talk { With = q.Id }; var l = Topics(); Conv = null; return l.Any(x => x.t == t); }
}
