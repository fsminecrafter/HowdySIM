using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>A stick of dynamite, or a bundle, fixed to a wall or laid on the floor. Fuse is how long it still burns, below zero while nobody has lit it.</summary>
public sealed class Charge
{
    public int Id, B = -1, In = -1, Level, Sticks = 1, By = -1; public byte Side = 255; public float X, Y, Z, Dir, A; public float Fuse = -1; public bool Wired, Loose, Heavy; // Wired: fired by the machine, so there is nothing to see burning
    /// <summary>A mining charge is worth three sticks and a bit.</summary>
    [JsonIgnore] public float Power => MathF.Pow(Sticks * (Heavy ? 3.4f : 1), 0.9f); [JsonIgnore] public G Good => Heavy ? G.Charge : G.Dynamite; [JsonIgnore] public string Name => Heavy ? Sticks > 1 ? "charges" : "charge" : "dynamite";
    [JsonIgnore] public Vector3 At => new(X, Y, Z);
}
/// <summary>The box with the handle that sends a spark down the wire.</summary>
public sealed class Blaster { public int Id, In = -1, Level; public float X, Y, Z, Dir; [JsonIgnore] public float Pushed; [JsonIgnore] public Vector3 At => new(X, Y, Z); }
/// <summary>Wire laid along the ground between two charges, or a charge and a machine.</summary>
public sealed class Wire { public int A, B; public List<float> X = new(), Y = new(), Z = new(); public float Length; [JsonIgnore] public int Coils => Math.Max(1, (int)MathF.Ceiling(Length / World.Coil)); }

/// <summary>Dynamite that waits: planting it, lighting it, wiring several together and pushing the handle.</summary>
public sealed partial class World
{
    public const float Coil = 12, FuseTime = 7, PlantTime = 0.45f;
    public List<Charge> Charges = new(); public List<Blaster> Boxes = new(); public List<Wire> Wires = new(); public int NextCharge = 1;
      
    Charge ChargeBy(int id) => Charges.Find(c => c.Id == id); Blaster BoxBy(int id) => Boxes.Find(c => c.Id == id);
    public Vector3? NodeAt(int id) => ChargeBy(id)?.At ?? BoxBy(id)?.At;

    /// <summary>Where a stick, or the machine, would go if it were set down now: on the wall ahead if there is one in reach, or else on the ground.</summary>
    public Charge SetAt(bool floor = false)
    {
        var p = Player; var dir = Ctl.AimDir; if (!floor && WallAhead(p, dir, 1.75f) is { } s)
        {
            var hole = s.B.Harm?.F is { } f && f.Clear(s.Side, s.A, s.Z); if (!hole && WinAt(s.B, s.Side, s.A, s.Z) is var w && (w < 0 || s.B.Harm?.Of(w) is not { Out: true })) { var at = s.At(0.04f); var z = Ctl.Crouch ? 0.45f : 1.05f; return new Charge { B = s.B.Id, In = p.In, Level = p.Level, Side = (byte)s.Side, A = s.A, X = at.X, Y = at.Y, Z = StandHeight(p.X, p.Y, p.In, p.Level) + z, Dir = s.B.DirOf(Shell.On(s.B, s.Side, 0, 1).X - Shell.On(s.B, s.Side, 0, 0).X, Shell.On(s.B, s.Side, 0, 1).Y - Shell.On(s.B, s.Side, 0, 0).Y) + (s.Inside ? MathF.PI : 0) }; }
        }
        var d = Along(dir); var q = p.Pos; for (var t = 0.15f; t <= 0.75f; t += 0.15f) { var n = p.Pos + d * t; if (p.In >= 0 ? PlanOf(B(p.In)).Blocked(p.Level, B(p.In).ToLocal(n.X, n.Y).X, B(p.In).ToLocal(n.X, n.Y).Y) : (Block[Idx(n.X, n.Y)] & (byte)(Blk.Wall | Blk.Water)) != 0) break; q = n; }
        return new Charge { In = p.In, Level = p.Level, B = p.In, X = q.X, Y = q.Y, Z = StandHeight(q.X, q.Y, p.In, p.Level) + 0.03f, Dir = dir };
    }
    /// <summary>Shift and the left button held with dynamite in hand. Returns true while it has hold of the button.</summary>
    bool Plant(Person p, float real)
    {
        var c = Ctl; if (!c.Fire) { _planted = false; Planting = 0; return false; } if (_planted) return true; if (!c.Run && Planting > 0) { Planting = 0; _planted = true; return true; } if (!(c.Run && c.Fire) || p.Riding >= 0 || p.Driving >= 0 || Busy != null || p.Weapon != G.Blaster && !Goods.IsBlast(p.Weapon)) { Planting = 0; return false; }
        if (Planting == 0) Emit(Fxk.Cloth, p.X, p.Y); Planting += real / PlantTime / (p.Weapon == G.Charge ? 2.4f : 1); p.Dir = c.AimDir; if (Planting < 1) return true; Planting = 0; _planted = true; SetDown(p); return true;
    }
    void SetDown(Person p)
    {
        var g = p.Weapon; if (!Use(p.Inv, g, 1)) return; var s = SetAt(g == G.Blaster); p.Cooldown = 0.35f; p.PoseT = 0; Gesture(p, Gest.Pat, 0.5f); Emit(Fxk.Thud, s.X, s.Y, s.Z, 0.2f);
        if (g == G.Blaster) { var b = new Blaster { Id = NextCharge++, In = s.In, Level = s.Level, X = s.X, Y = s.Y, Z = s.Z, Dir = s.Dir }; Boxes.Add(b); if (Paying != null) Join(b.Id); else Toast(p.Inv[(int)G.Wire] > 0 ? "Fix a wire to it, and walk to the charge." : "It needs blasting wire to reach a charge."); }
        else
        {
            s.Heavy = g == G.Charge; var near = Charges.Find(c => c.Fuse < 0 && c.Heavy == s.Heavy && c.In == s.In && c.Level == s.Level && Vector3.Distance(c.At, s.At) < 0.42f); if (near != null) { near.Sticks++; Toast(near.Heavy ? $"{near.Sticks} charges side by side." : $"{near.Sticks} sticks in the bundle."); } else { s.Id = NextCharge++; s.By = p.Id; Charges.Add(s); if (Paying != null) Join(s.Id); }
            foreach (var q in PeopleNear(p.X, p.Y, 12)) if (!q.IsPlayer && q.Alive && q.In == p.In && q.Pose != Pose.Sleep && Sees(q, p) && R.Chance(0.4f)) { Say(q, R.Pick(new[] { "Is that dynamite?", "What have you got there?", "Good Lord. Run!" }), 4); Panic(q, p.X, p.Y); }
        }
        if (p.Inv[(int)g] <= 0) { p.Weapon = G.Count; p.Drawn = false; }
    }

    // ------------------------------------------------------------------ wires

    int[] Ends(int id) => Wires.Where(w => w.A == id || w.B == id).Select(w => w.A == id ? w.B : w.A).ToArray();
    /// <summary>Everything that hangs on the same net of wires as this.</summary>
    public List<Charge> Net(int id) { var seen = new HashSet<int> { id }; var q = new Queue<int>(); q.Enqueue(id); while (q.Count > 0) foreach (var n in Ends(q.Dequeue())) if (seen.Add(n)) q.Enqueue(n); return Charges.Where(c => seen.Contains(c.Id)).ToList(); }
    void StartWire(int id) { if (NodeAt(id) is not { } at) return; Paying = new Wire { A = id, B = -1 }; Paying.X.Add(at.X); Paying.Y.Add(at.Y); Paying.Z.Add(at.Z); Emit(Fxk.Cloth, at.X, at.Y); Toast("Walk to the other end. The wire pays out behind you."); }
    void Join(int id)
    {
        if (Paying is not { } w || NodeAt(id) is not { } at) return; if (w.A == id || Ends(id).Contains(w.A)) { Paying = null; return; } Lay(w, at); w.B = id; if (!Use(Player.Inv, G.Wire, Math.Min(Player.Inv[(int)G.Wire], w.Coils))) return; Wires.Add(w); Paying = null; Emit(Fxk.Match, at.X, at.Y, 1); var net = Net(id); var box = Boxes.Exists(b => net.Count > 0 && Net(b.Id).Contains(net[0])); Toast(box ? $"{(net.Count == 1 ? "One charge" : $"{net.Count} charges")} on the machine." : "Joined. It still needs a machine on the wire.");
    }
    static void Lay(Wire w, Vector3 at) { var last = new Vector3(w.X[^1], w.Y[^1], w.Z[^1]); w.Length += Vector3.Distance(last, at); w.X.Add(at.X); w.Y.Add(at.Y); w.Z.Add(at.Z); }
    void PayOut(Person p)
    {
        if (Paying is not { } w) return; if (NodeAt(w.A) == null || p.Inv[(int)G.Wire] <= 0 || !p.Alive) { Paying = null; return; } var at = new Vector3(p.X, p.Y, StandHeight(p.X, p.Y, p.In, p.Level) + 0.02f); var last = new Vector3(w.X[^1], w.Y[^1], w.Z[^1]); if (Vector3.DistanceSquared(at, last) < 0.2f) return;
        if (w.X.Count > 2 && Vector3.DistanceSquared(at, new(w.X[^2], w.Y[^2], w.Z[^2])) < 0.2f) { w.Length -= Vector3.Distance(last, new(w.X[^2], w.Y[^2], w.Z[^2])); w.X.RemoveAt(w.X.Count - 1); w.Y.RemoveAt(w.Y.Count - 1); w.Z.RemoveAt(w.Z.Count - 1); return; } // walking back takes it up again
        if (w.Length + Vector3.Distance(at, last) > p.Inv[(int)G.Wire] * Coil) { Paying = null; Toast("That is all the wire you have. You wind it up again."); return; } Lay(w, at);
    }
    void Unwire(int id, int[] into) { for (var i = Wires.Count - 1; i >= 0; i--) if (Wires[i].A == id || Wires[i].B == id) { into[(int)G.Wire] += Wires[i].Coils; Ledger.Used[(int)G.Wire] -= Wires[i].Coils; Wires.RemoveAt(i); } }

    // ------------------------------------------------------------------ what can be done with them

    void ChargeOptions(Person p, Action<Act, string, int, float, float> add)
    {
        var z = StandHeight(p.X, p.Y, p.In, p.Level); Blaster box = null; var bd = 1.5f; foreach (var b in Boxes) if (b.In == p.In && b.Level == p.Level && Vector2.Distance(new(b.X, b.Y), p.Pos) is var d && d < bd) { bd = d; box = b; }
        Charge c = null; var cd = 1.7f; foreach (var q in Charges) if (q.In == p.In && q.Level == p.Level && q.Fuse < 0 && Vector2.Distance(new(q.X, q.Y), p.Pos) is var d && d < cd) { cd = d; c = q; }
        if (box != null) { var n = Net(box.Id).Count; if (n > 0) add(Act.Push, n == 1 ? "Push down the handle" : $"Push down the handle ({n} charges)", box.Id, box.X, box.Y); if (Paying != null && Paying.A != box.Id) add(Act.Join, "Join the wire to the machine", box.Id, box.X, box.Y); else if (Paying == null && p.Inv[(int)G.Wire] > 0) add(Act.Wire, "Fix a wire to the machine", box.Id, box.X, box.Y); }
        if (c != null) { if (Paying != null && Paying.A != c.Id) add(Act.Join, $"Join the wire to the {c.Name}", c.Id, c.X, c.Y); add(Act.Fuse, $"Light the fuse ({FuseTime:0} seconds)", c.Id, c.X, c.Y); if (Paying == null && p.Inv[(int)G.Wire] > 0) add(Act.Wire, $"Fix a wire to the {c.Name}", c.Id, c.X, c.Y); add(Act.Unplant, c.Sticks > 1 ? $"Take the {c.Sticks} {(c.Heavy ? "charges" : "sticks")} back" : $"Take the {c.Name} back", c.Id, c.X, c.Y); }
        if (box != null && (c == null || bd < cd)) add(Act.Unplant, "Pick up the blasting machine", box.Id, box.X, box.Y); if (Paying != null) add(Act.Wind, "Wind the wire up again", 0, p.X, p.Y);
    }
    void ChargeAct(Act a, int id)
    {
        var p = Player; switch (a)
        {
            case Act.Fuse: if (ChargeBy(id) is { } c && c.Fuse < 0) { c.Fuse = FuseTime; c.Wired = false; c.By = You; Emit(Fxk.Match, c.X, c.Y); Gesture(p, Gest.Pat, 0.6f); Toast("Lit. Get away from it."); foreach (var q in PeopleNear(c.X, c.Y, 13).ToList()) if (!q.IsPlayer && q.Alive && q.In == c.In && q.Pose != Pose.Sleep) { if (R.Chance(0.5f)) Say(q, R.Pick(new[] { "Dynamite!", "It's lit! Run!", "Get back!" }), 4); Panic(q, c.X, c.Y); } } break;
            case Act.Unplant: if (ChargeBy(id) is { } d) { Unwire(id, p.Inv); p.Inv[(int)d.Good] += d.Sticks; Ledger.Used[(int)d.Good] -= d.Sticks; Charges.Remove(d); Emit(Fxk.Cloth, p.X, p.Y); } else if (BoxBy(id) is { } x) { Unwire(id, p.Inv); p.Inv[(int)G.Blaster]++; Ledger.Used[(int)G.Blaster]--; Boxes.Remove(x); Emit(Fxk.Cloth, p.X, p.Y); } if (Paying?.A == id) Paying = null; break;
            case Act.Wire: StartWire(id); break; case Act.Join: Join(id); break; case Act.Wind: Paying = null; Emit(Fxk.Cloth, p.X, p.Y); break;
            case Act.Push: if (BoxBy(id) is { } m) { m.Pushed = 0.8f; Emit(Fxk.Plunger, m.X, m.Y, m.Z); Gesture(p, Gest.Pat, 0.6f); var n = 0; foreach (var q in Net(id).OrderBy(q => Vector3.DistanceSquared(q.At, m.At))) { q.Fuse = 0.22f + n++ * 0.11f; q.Wired = true; q.By = You; } } break;
        }
    }
    /// <summary>Burning fuses and whatever has come loose from its wall. Runs with every picture.</summary>
    void BurnFuses(float dt)
    {
        foreach (var b in Boxes) if (b.Pushed > 0) b.Pushed -= dt; for (var i = Charges.Count - 1; i >= 0; i--)
        {
            if (i >= Charges.Count) continue; var c = Charges[i]; if (c.Loose) { c.Loose = false; if (c.B >= 0 && B(c.B) is { } h && (h.Ruined || c.Side < 4 && h.Harm?.F is { } f && f.Clear(c.Side, c.A, c.Z - h.Z))) { if (h.Ruined) { c.In = -1; c.Level = 0; } c.Side = 255; c.Z = StandHeight(c.X, c.Y, c.In, c.Level) + 0.03f; } else if (c.Side == 255 && c.In >= 0 && c.Level > 0 && B(c.In).Harm?.F is { } g) { var q = B(c.In).ToLocal(c.X, c.Y); while (c.Level > 0 && !g.HasFloor(c.Level, q.X, q.Y)) c.Level--; c.Z = StandHeight(c.X, c.Y, c.In, c.Level) + 0.03f; } }
            if (c.Fuse < 0) continue; c.Fuse -= dt; if (c.Fuse > 0) continue; Charges.RemoveAt(i); Wires.RemoveAll(w => w.A == c.Id || w.B == c.Id); foreach (var _ in Everyone()) if (Paying?.A == c.Id) Paying = null; Explode(c.At, c.In, c.Level, c.Power, c.By);
        }
    }
    /// <summary>A bullet through a stick does what one would expect.</summary>
    bool ShotCharge(Bullet b) { foreach (var c in Charges) if (c.In == b.In && MathF.Abs(c.X - b.X) < 0.3f && MathF.Abs(c.Y - b.Y) < 0.3f && MathF.Abs(c.Z - b.Z) < 0.45f) { c.Fuse = 0.01f; c.By = b.By; return true; } return false; }
}
