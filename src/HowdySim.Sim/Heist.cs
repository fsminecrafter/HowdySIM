using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>The room at the back of a bank: a barred gate, and behind it the vault with its three numbers.</summary>
public sealed class Strongroom
{
    public int[] Combo = []; public int Got, Broke = -99; public float At; public long Full, Front; // the last is what lies in the drawers at the counter
    /// <summary>Is the gate open, is the vault open, and has somebody told the player the numbers?</summary>
    public bool Gate, Open, Told;
}

/// <summary>Somebody who has had a gun pointed at them, and how long ago that was.</summary>
public sealed class Held { public int Id; public float T; public bool Off, Outside; }

/// <summary>A bank robbery while it lasts.</summary>
public sealed class Raid
{
    public int B, Main = -1, Clerk = -1; public List<Held> Folk = new(); public List<int> Deeds = new(); public double Began, OutAt = -1; public long Took; public bool Told, Asked, Blown;
}

/// <summary>
/// Robbing a bank. A gun held on people keeps them quiet for a while, then less so, then they go for the law. The clerk opens
/// the gate at the back if nobody is left to stop you. The vault gives way to dynamite, which burns most of what is in it, or
/// to patience and a good ear.
/// </summary>
public sealed partial class World
{
    /// <summary>Seconds until somebody left alone grows restless, and until they make for the door.</summary>
    public const float Calm = 80, Restless = 140, Alarm = 30;
    const float GateU = 6.5f, GateV = 7.5f;

    public Strongroom StrongOf(Building b)
    {
        if (b.Strong is { Combo.Length: 3 } s) return s; if (Courier != null) return new() { Combo = [0, 0, 0] }; s = b.Strong ??= new(); NewNumbers(s); s.Front = Front(b); return s;
    }
    void NewNumbers(Strongroom s) { s.Combo = new int[3]; for (var i = 0; i < 3; i++) do s.Combo[i] = R.I(100); while (i > 0 && Round(s.Combo[i], s.Combo[i - 1]) < 14); s.Got = 0; s.Told = s.Open = false; s.Full = 0; s.At = R.I(100); }
    static float Round(float a, float b) { var d = MathF.Abs(a - b) % 100; return Math.Min(d, 100 - d); }

    /// <summary>A bank keeps a little in the drawers out front, and the rest behind the gate.</summary>
    static long Front(Building b) => b.Biz == null ? 0 : Math.Min(b.Biz.Till / 10, 4000);
    public long DrawerOf(Building b) => b.Biz == null ? 0 : Math.Min(b.Biz.Till, StrongOf(b).Front);
    public long VaultOf(Building b) => b.Biz == null ? 0 : b.Biz.Till - DrawerOf(b);

    void Swing(Building b, bool open) { StrongOf(b).Gate = open; var pl = PlanOf(b); pl.Ajar = open; pl.Refit(b.Harm?.Fit); b.MeshVersion++; b.Inner++; var at = b.ToWorld(GateU, GateV); Emit(Fxk.Door, at.X, at.Y, 0, b.Id); }
    /// <summary>Is the way to the vault free, by key or by dynamite?</summary>
    public bool GateOpen(Building b) => b.Strong?.Gate == true || PlanOf(b).Gate is >= 0 and var g && InBits(b, g);

    // ------------------------------------------------------------------ the hold-up

    /// <summary>Is the player holding a gun on somebody at this moment?</summary>
    bool Levelled(Person me) => me.Drawn && Goods.IsGun(me.Weapon) && (Ctl.Aim || Ctl.Fire) && me.Surrender <= 0 && Busy == null;
    bool Covered(Person me, Person q)
    {
        if (q.In != me.In || q.Level != me.Level) return false; var d = Vector2.Distance(me.Pos, q.Pos); if (d > 15) return false; var a = MathF.Abs(MathF.IEEERemainder(MathF.Atan2(q.Y - me.Y, q.X - me.X) - Ctl.AimDir, MathF.Tau)); return a < (d < 2 ? 0.9f : 0.44f);
    }
    bool Guards(Person q) => SlotOf(q)?.Trade == Trade.Lawman || q.Deputy;

    void StartRaid(Building b)
    {
        var me = Player; if (Me.Raid != null) return; var t = T(b.Town); var j = Me.Raid = new Raid { B = b.Id, Began = Time }; _aggressor.Add(You); me.Drawn = true; var hid = Hidden(me.X, me.Y); if (hid) { Me.MaskGarb = GarbOf(me); Me.MaskAt = Time; }
        var e = Happen(Ev.ShopRobbery, $"{(hid ? "A masked stranger" : me.Name)} held up {b.Biz.Name}{(t != null ? $" in {t.Name}" : "")}.", 0.85f, me.X, me.Y, You, -1, b.Id, b.Town); e.Amount = 8000; e.Masked = hid; j.Main = e.Id; j.Deeds.Add(e.Id); if (t != null) { t.LastCrimeDay = Day; t.Fear = Math.Min(1, t.Fear + 0.1f); }
        Say(me, R.Pick(new[] { "Nobody moves!", "Hands up, all of you!", "This is a robbery. Stand still and you'll see supper." }), 4); foreach (var q in PeopleNear(b.Center.X, b.Center.Y, 12).ToList()) if (q.In == b.Id) Freeze(j, q, me, Covered(me, q) ? 0 : 105); Toast("Keep the gun on them. Left alone, they lose their fear and go for the law.");
    }
    /// <summary>Somebody finds themselves in the middle of it.</summary>
    void Freeze(Raid j, Person q, Person me, float t)
    {
        if (q.IsPlayer || !q.Alive || WithMe(q) || j.Folk.Exists(h => h.Id == q.Id) || q.JailUntil > Time) return; var near = Vector2.Distance(q.Pos, me.Pos); var ev = Events[j.Main]; ev.Witnesses++; if (!q.Knows.Contains(ev.Id)) q.Knows.Add(ev.Id); if (!ev.Masked) { var r = q.With(You); r.Like = Math.Max(-1, r.Like - 0.4f); r.Fear = Math.Min(1, r.Fear + 0.5f); }
        var nerve = Guards(q) ? q.Brave + 0.22f - (t <= 0 && near < 7 ? 0.38f : 0) + R.Gauss() * 0.08f : q.Brave - (Goods.IsGun(q.Weapon) ? 0.05f : 0.6f) - (t <= 0 ? 0.2f : 0); if (nerve > (Guards(q) ? 0.5f : 0.72f) && q.Adult(Day)) { q.Surrender = 0; j.Folk.Add(new Held { Id = q.Id, T = 60 }); AbortHauls(q); q.FoeId = You; q.FoeUntil = Time + 25; Do(q, "putting a stop to it", new PlanStep(Step.Attack) { A = You }); Say(q, Guards(q) ? "Drop it!" : Namer.FightCry(R), 3); return; }
        j.Folk.Add(new Held { Id = q.Id, T = t }); AbortHauls(q); if (q.Driving < 0) { q.Plan.Clear(); q.Path = null; q.Surrender = 1; q.Drawn = false; } if (R.Chance(0.5f)) Say(q, Guards(q) ? "All right. Easy with that." : R.Pick(new[] { "Don't shoot!", "Oh Lord.", "Take what you want!", "Please, I have children.", "Easy, mister." }), 4);
    }

    /// <summary>How many there still are who would come between you and the vault.</summary>
    bool GuardOut(Raid j, Building b) { foreach (var q in PeopleNear(b.Center.X, b.Center.Y, 12)) if (q.In == b.Id && q.Alive && Guards(q) && !WithMe(q) && !q.IsPlayer && (q.Surrender <= 0 || !j.Folk.Exists(h => h.Id == q.Id))) return false; return true; }

    void TickRaid()
    {
        var me = Player; if (Me.Raid is not { } j)
        {
            if (Away || !me.Alive || me.In < 0 || !Levelled(me) || B(me.In) is not { Kind: BKind.Bank, Ruined: false, Biz: { Closed: false } } bk || MyPlace(bk) || me.Deputy) return; foreach (var q in PeopleNear(me.X, me.Y, 15)) if (!q.IsPlayer && q.Alive && !WithMe(q) && Covered(me, q)) { StartRaid(bk); return; } return;
        }
        var b = B(j.B); if (b == null || b.Ruined || b.Biz == null || !me.Alive || me.JailUntil > Time || Away) { EndRaid(j); return; }
        var inside = me.In == b.Id; var aims = Levelled(me); var help = 0; foreach (var q in PeopleNear(b.Center.X, b.Center.Y, 12)) if (q.In == b.Id && q.Alive && !q.IsPlayer) { if (WithMe(q)) { if (Goods.IsGun(q.Weapon)) help++; } else if (inside && !j.Told && !j.Folk.Exists(h => h.Id == q.Id)) Freeze(j, q, me, 122); }
        var pace = Dt / (1 + help); foreach (var h in j.Folk)
        {
            var q = P(h.Id); if (q is not { Alive: true } || q.Captor >= 0) continue; var busy = j.Clerk == q.Id && q.Plan.Count > 0 && q.Plan[0].K == Step.Unlock; var fights = q.Plan.Count > 0 && q.Plan[0].K == Step.Attack;
            if (aims && !fights && Covered(me, q)) { if (h.T > 8 && R.Chance(0.4f)) Say(q, R.Pick(new[] { "I'm not moving!", "All right, all right.", "Don't shoot!" }), 2.5f); if (h.T >= Restless || h.Off) { AbortHauls(q); q.Plan.Clear(); q.Path = null; h.Off = false; } h.T = 0; h.Outside = false; } else if (!(busy && h.T > 60)) h.T += pace;
            if (busy || fights || h.Off) continue; if (h.T < Restless) { if (!h.Outside && q.In == me.In | q.In == b.Id && (inside || j.OutAt >= 0 && Time - j.OutAt < 4)) { q.Surrender = Math.Max(q.Surrender, 1); if (inside) q.Dir = Mx.TurnToward(q.Dir, MathF.Atan2(me.Y - q.Y, me.X - q.X), Dt * 3); } continue; }
            if (j.Told) continue; q.Surrender = 0; h.Off = true; if (Guards(q)) { Say(q, "That's enough of that!", 3); q.FoeId = You; q.FoeUntil = Time + 25; Do(q, "putting a stop to it", new PlanStep(Step.Attack) { A = You }); h.Off = false; h.T = 60; continue; }
            AbortHauls(q); if (q.Adult(Day) && Find(b.Town, BKind.Sheriff) is { } s) { Do(q, "running for the law", In(s.Id, Spot.Customer, -1, true), new PlanStep(Step.Report) { A = j.Main }); if (inside) Toast($"{Cap(Describe(q))} is making a run for the law."); } else Panic(q, b.Center.X, b.Center.Y);
        }
        // whoever keeps the keys opens the gate, once there is nobody left to hide behind
        if (inside && !j.Asked && Time - j.Began > 4 && !GateOpen(b) && GuardOut(j, b))
        {
            Person clerk = null; foreach (var h in j.Folk) if (P(h.Id) is { Alive: true } q && q.In == b.Id && q.Surrender > 0 && h.T < Calm && SlotOf(q)?.Trade == Trade.Banker && q.Job == b.Id) { clerk = q; break; }
            if (clerk != null) { j.Asked = true; j.Clerk = clerk.Id; clerk.Surrender = 0; Say(me, "You. Open up the back.", 3); Do(clerk, "opening the strongroom", new PlanStep(Step.Unlock) { A = b.Id }); }
        }
        if (inside) { j.OutAt = -1; if (j.Told) return; } else
        {
            if (j.OutAt < 0) { j.OutAt = Time; Account(j, b); if (!j.Told) { if (Witnesses(j) == 0) { Toast("Nobody is left to tell what happened in there."); EndRaid(j); return; } Toast("Out. Somebody will raise the alarm within half a minute."); } } if (j.Told) { EndRaid(j); return; } if (Time - j.OutAt > Alarm) { if (Witnesses(j) > 0) Tell(null); EndRaid(j); }
        }
    }
    int Witnesses(Raid j) => j.Folk.Count(h => P(h.Id) is { Alive: true, Captor: < 0 });

    /// <summary>The clerk goes to the gate with the key. Some are frightened enough to give away the numbers as well.</summary>
    int UnlockStep(Person p, PlanStep s)
    {
        var b = B(s.A); if (b == null || p.In != b.Id || GateOpen(b)) return 1; var at = b.ToWorld(GateU, GateV - 0.8f); if (s.C == 0) { if (Vector2.Distance(p.Pos, at) > 0.7f) { if (Travel(p, b.Id, 0, at, false) < 0) return -1; return 0; } s.C = 1; s.T = 0; Emit(Fxk.Rattle, p.X, p.Y); }
        p.Pose = Pose.Work; p.Dir = b.DirOf(0, 1); if (s.T < 6) return 0; Swing(b, true); var v = StrongOf(b); var afraid = 0.3f + (1 - p.Brave) * 0.35f - p.Honest * 0.12f;
        if (R.Chance(afraid)) { v.Told = true; Say(p, $"{v.Combo[0]}, {v.Combo[1]}, {v.Combo[2]}! That's the vault. Now please, let me be.", 9); Toast($"The numbers of the vault: {v.Combo[0]}, {v.Combo[1]}, {v.Combo[2]}."); } else Say(p, R.Pick(new[] { "That's all I have a key for. Only the manager knows the numbers.", "The vault? They don't tell me the numbers. I swear it.", "It's open. I can't help you with the vault." }), 7); return 1;
    }

    /// <summary>What was taken so far goes into the report.</summary>
    void Account(Raid j, Building b)
    {
        var e = Events[j.Main]; var was = e.Amount; e.Amount = 8000 + j.Took / 8; e.Text = $"{(e.Masked ? "A masked stranger" : Player.Name)} {(j.Took > 0 ? $"robbed {b.Biz.Name} of {Goods.Money(j.Took)}" : $"tried to rob {b.Biz.Name}")}{(T(b.Town) is { } t ? $" in {t.Name}" : "")}{(j.Blown ? " and blew the vault off its hinges" : j.Took > 0 && b.Strong is { Open: true } ? " and opened the vault as neat as a watchmaker" : "")}."; if (e.Solved && e.Amount > was && Warrants.Find(w => w.Who == You && w.Mask == e.Masked && w.Town == b.Town) is { } w) { w.Amount += e.Amount - was; Tally(Player); }
    }
    /// <summary>The law hears of it, and everybody with a badge goes to see.</summary>
    void Tell(Person by)
    {
        if (Me.Raid is not { Told: false } j || B(j.B) is not { } b) return; j.Told = true; Account(j, b); var t = T(b.Town); if (t == null) return; foreach (var i in j.Deeds) if (!Events[i].Solved) LawLearns(Events[i], t); var near = Player.In == b.Id || Vector2.Distance(Player.Pos, b.Center) < 45; if (near) Seen(Player); else { Me.SeenAt = Time - 20; Me.SeenX = b.Front.X; Me.SeenY = b.Front.Y; Me.SeenIn = -1; Me.SeenLevel = 0; }
        var n = 0; foreach (var q in People) if (q.Alive && !q.IsPlayer && q.Town == t.Id && IsLaw(q) && q.JailUntil < Time && q.Surrender <= 0 && q.Captor < 0 && q.Job != b.Id && Vector2.Distance(q.Pos, b.Center) < 420 && (q.Duty || q.Pose != Pose.Sleep) && !(q.Plan.Count > 0 && q.Plan[0].K is Step.Attack or Step.Arrest or Step.Escort)) { AbortHauls(q); q.Duty = true; Do(q, $"running to {b.Biz.Name}", new PlanStep(Step.Arrest) { A = You }); n++; }
        Toast(Player.In == b.Id ? n > 0 ? $"The law knows. {(n == 1 ? "One badge is" : $"{n} badges are")} on the way here." : "The law knows, though there is nobody on duty to come." : $"The alarm is up in {t.Name}.");
    }
    void EndRaid(Raid j)
    {
        Me.Raid = null; if (B(j.B) is { Biz: not null } b) Account(j, b); if (Player.Alive && Player.JailUntil <= Time) ShareOut(j.Took); foreach (var h in j.Folk) if (P(h.Id) is { Alive: true } q && !h.Off && q.Surrender <= 1.2f && q.Surrender > 0) { q.Surrender = 0; q.NextThink = Time + R.F(1, 6); } if (j.Took > 0) { Me.Robberies++; Me.Journal.Add($"{Cal.Date(Day)}: {Goods.Money(j.Took)} out of {NameOf(B(j.B))}."); }
    }

    /// <summary>What the player does inside a bank that is being robbed is known to those inside, and to nobody else until one of them gets out.</summary>
    bool InRaid(WorldEvent e, long bounty)
    {
        var b = B(Me.Raid?.B ?? Player.In); if (b is not { Kind: BKind.Bank, Ruined: false, Biz: { Closed: false } } || MyPlace(b) || !(Player.In == b.Id || Me.Raid != null && b.Contains(e.X, e.Y, 2))) return false;
        if (Me.Raid == null) { var any = false; foreach (var q in PeopleNear(b.Center.X, b.Center.Y, 12)) if (q.In == b.Id && q.Alive && !q.IsPlayer && !WithMe(q) && q.Pose != Pose.Sleep) any = true; if (!any) return false; StartRaid(b); }
        var j = Me.Raid; e.Amount = bounty; if (j.Told) return false; if (!j.Deeds.Contains(e.Id)) j.Deeds.Add(e.Id); foreach (var h in j.Folk) if (P(h.Id) is { Alive: true } q && !h.Outside) { e.Witnesses++; if (!q.Knows.Contains(e.Id)) q.Knows.Add(e.Id); if (!e.Masked) { var r = q.With(You); r.Like = Math.Max(-1, r.Like - 0.3f); r.Fear = Math.Min(1, r.Fear + 0.35f); } } if (e.Kind == Ev.Blast) Overheard(j, b, 45, 85); return true;
    }
    /// <summary>A shot or worse carries through the wall, and somebody passing by begins to wonder.</summary>
    void Overheard(Raid j, Building b, float far, float t)
    {
        foreach (var q in PeopleNear(b.Center.X, b.Center.Y, far + 6)) if (q.In < 0 && !q.IsPlayer && q.Alive && !WithMe(q) && q.Adult(Day) && q.Gang < 0 && q.Honest > 0.35f && q.Driving < 0 && !IsLaw(q) && !j.Folk.Exists(h => h.Id == q.Id)) { j.Folk.Add(new Held { Id = q.Id, T = t + R.F(0, 20), Outside = true }); if (j.Folk.Count(h => h.Outside) >= 2) break; }
    }
    /// <summary>A shot inside a bank. True if that is all there is to say about it.</summary>
    bool ShotInBank(Person p)
    {
        if (!p.IsPlayer || p.In < 0 || B(p.In) is not { Kind: BKind.Bank, Ruined: false, Biz: { Closed: false } } b || MyPlace(b)) return false; if (Me.Raid == null && PeopleNear(p.X, p.Y, 14).Any(q => q != p && q.In == b.Id && q.Alive && !WithMe(q))) StartRaid(b); if (Me.Raid is not { } j) return false; Overheard(j, b, 11, 78); return true;
    }

    // ------------------------------------------------------------------ gate and vault

    bool MayHoldUp(Person p, Building b) => p.Level == 0 && !MyPlace(b) && !b.Ruined && Me.Raid == null && Goods.IsGun(p.Weapon) && PeopleNear(p.X, p.Y, 14).Any(o => o != p && o.In == b.Id && o.Alive && !WithMe(o));

    void BankOptions(Person p, Building b, Action<Act, string, int, float, float> add)
    {
        if (p.Level != 0 || b.Biz == null) return; var q = b.ToLocal(p.X, p.Y); var mine = MyPlace(b); var v = StrongOf(b); var pl = PlanOf(b); if (pl.Gate < 0) return; var g = b.ToWorld(GateU, GateV);
        if (!GateOpen(b) && Vector2.Distance(q, new(GateU, GateV)) < 1.8f && (mine || Me.Keys.Contains(b.Id))) add(Act.Key, "Unlock the strongroom", b.Id, g.X, g.Y);
        var i = pl.Items.FindIndex(f => f.Kind == Furn.Safe); if (i < 0 || InBits(b, i)) return; var s = pl.Items[i]; if (q.Y < GateV || Vector2.Distance(q, new(s.U, s.V - s.D / 2)) > 1.7f) return; var at = b.ToWorld(s.U, s.V); var n = VaultOf(b);
        if (!v.Open) add(Act.Dial, v.Got > 0 ? $"Go back to the dial ({v.Got} of 3 found)" : "Work the dial of the vault", b.Id, at.X, at.Y); else if (n > 0) add(Act.Empty, mine ? $"Take the money out ({Goods.Money(n)})" : $"Fill your bag from the vault ({Goods.Money(n)})", b.Id, at.X, at.Y);
    }
    /// <summary>How plainly the dial speaks at this place, 0 to 1. There is a false notch as well, which speaks softly.</summary>
    public float Feel(Building b) { var v = StrongOf(b); if (v.Got > 2) return 1; var d = Round(v.At, v.Combo[v.Got]); var f = Round(v.At, (v.Combo[v.Got] + 37 + v.Got * 11) % 100); return Math.Max(MathF.Exp(-d * d / 16f), 0.42f * MathF.Exp(-f * f / 9f)); }
    /// <summary>Turns the dial. It keeps its place when it is left alone.</summary>
    public void Dial(Building b, float by) { var v = StrongOf(b); v.At = ((v.At + by) % 100 + 100) % 100; }
    /// <summary>Leans on the wheel at this number. Right, and a bolt drops; wrong, and the dial jumps away.</summary>
    public bool TryDial(Building b)
    {
        var v = StrongOf(b); if (v.Open || v.Got > 2) return true; if (Round(v.At, v.Combo[v.Got]) > 1.6f) { v.At = (v.At + R.F(14, 40) * (R.Chance(0.5f) ? 1 : -1) + 200) % 100; Emit(Fxk.Rattle, Player.X, Player.Y); return false; }
        v.At = v.Combo[v.Got++]; Emit(Fxk.Bolt, Player.X, Player.Y, v.Got); if (v.Got > 2) { v.Open = true; v.Full = VaultOf(b); v.Broke = Day; b.MeshVersion++; b.Inner++; Toast("The last bolt drops, and the door swings open."); } return true;
    }
     void EmptyStep(Person p)
    {
        var b = B(BusyId); if (b?.Biz == null || p.In != b.Id || b.Strong is not { Open: true } v) { Busy = null; return; } p.Pose = Pose.Crouch; if ((int)(BusyT * 1.4f) != (int)((BusyT - Dt) * 1.4f)) Emit(Fxk.Coin, p.X, p.Y); var left = VaultOf(b); if (left <= 0) { Busy = null; return; } if (v.Full < left) v.Full = left;
        var n = Math.Min(left, Math.Max(100, (long)(v.Full * Dt / 14))); if (BusyT >= BusyNeed) n = left; b.Biz.Till -= n; p.Money += n; if (!MyPlace(b)) Stole(b, n); var st = (int)(VaultOf(b) * 6 / Math.Max(1, v.Full)); if (st != _shelf) { _shelf = st; b.MeshVersion++; b.Inner++; } if (VaultOf(b) <= 0 || BusyT >= BusyNeed) { Busy = null; Toast("The shelves are bare."); }
    }
    /// <summary>Notes down what is gone from a bank: in the report if it is being robbed, otherwise for whoever opens up in the morning.</summary>
    void Stole(Building b, long n) { if (Me.Raid is { } j && j.B == b.Id) j.Took += n; else b.Missed += n; }

    /// <summary>Dynamite opens a vault too, and burns more than half of what is in it.</summary>
    bool BlowVault(Building b)
    {
        if (b.Kind != BKind.Bank) return false; var v = StrongOf(b); if (v.Open) return true; v.Open = true; v.Got = 3; v.Broke = Day; b.MeshVersion++; b.Inner++; if (Me.Raid is { } j && j.B == b.Id) j.Blown = true; var all = VaultOf(b); if (all <= 0) { Toast("The door is off, and there is nothing behind it."); return true; } var keep = (long)(all * R.F(0.2f, 0.5f)); var burnt = all - keep; b.Biz.Till -= all; b.Loose += keep; Ledger.MoneyOut += burnt; var s = PlanOf(b).Items.Find(f => f.Kind == Furn.Safe); var at = b.ToWorld(s.U, s.V - 0.8f); Emit(Fxk.Bills, at.X, at.Y, keep / 100f, b.Id);
        Toast($"The vault door is off. {Goods.Money(burnt)} went up in smoke, {Goods.Money(keep)} is lying about."); Happen(Ev.Blast, $"{Goods.Money(burnt)} in notes burned when the vault of {b.Biz.Name} was blown open.", 0.5f, at.X, at.Y, -1, -1, b.Id, b.Town); return true;
    }

    /// <summary>A bank that has been broken into has new numbers cut and a new key made, if it can pay the smith.</summary>
    bool Raided(int b) { foreach (var s in _seats) if (s.Me.Raid?.B == b) return true; return false; }
    void DayBanks()
    {
        foreach (var b in Buildings) if (b.Kind == BKind.Bank && b.Strong is { } v && !Raided(b.Id) && !b.Ruined && b.Biz != null && !Within(b.Id))
            {
                v.Front = Front(b); if (v.Gate && !v.Open) { Swing(b, false); foreach (var s in _seats) s.Me.Keys.Remove(b.Id); if (v.Told) NewNumbers(v); } if (!v.Open || Day <= v.Broke + 1 || b.Biz.Closed) continue; if (b.Biz.Till < 1500) continue; b.Biz.Till -= 1500; if (Find(b.Town, BKind.Blacksmith) is { Biz: { Closed: false } } smith) Earn(smith, 1500); else Ledger.MoneyOut += 1500;
                NewNumbers(v); foreach (var s in _seats) s.Me.Keys.Remove(b.Id); Swing(b, false); Happen(Ev.Trade, $"{b.Biz.Name} has a new lock on the vault.", 0.25f, b.Center.X, b.Center.Y, place: b.Id, town: b.Town);
            }
        // money lent is money wanted back
        foreach (var _ in Everyone()) DayLoan();
    }
    void DayLoan()
    {
        if (Me.Loan <= 0 || Day <= Me.LoanDue) return; var bank = Buildings.Where(b => b.Kind == BKind.Bank && b.Biz is { Closed: false } && !b.Ruined).OrderBy(b => Vector2.Distance(b.Center, Player.Pos)).FirstOrDefault(); if (bank == null) return; var got = Math.Min(Me.Bank, Me.Loan); if (got > 0) { Me.Bank -= got; Me.Loan -= got; Earn(bank, got); Toast($"{bank.Biz.Name} has taken {Goods.Money(got)} of your savings toward your debt."); }
        if (Me.Loan <= 0) return; if (Day == Me.LoanDue + 1) Toast($"Your loan was due yesterday. {Goods.Money(Me.Loan)}, and it grows by the day."); Me.Loan += Math.Max(1, Me.Loan / 50); if (Day != Me.LoanDue + 6 || T(bank.Town) is not { } t) return; var e = Happen(Ev.Theft, $"{Player.Name} has not paid {bank.Biz.Name} what was borrowed, and the bank has gone to law.", 0.4f, bank.Center.X, bank.Center.Y, You, place: bank.Id, town: t.Id); e.Amount = Math.Max(400, Me.Loan / 4); LawLearns(e, t);
    }
}
