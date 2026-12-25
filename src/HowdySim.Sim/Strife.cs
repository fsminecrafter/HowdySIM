using System.Numerics;

namespace HowdySim.Sim;

/// <summary>Violence, crime, the law and the gangs.</summary>
public sealed partial class World
{
    // ------------------------------------------------------------------ guns

    /// <summary>The maker's figures for a gun with its ordinary round. <see cref="Stats(Person, G)"/> has what it does in somebody's hands.</summary>
    public static (float damage, float range, float wait, int mag, float spread) GunOf(G g) => Armoury.Gun(g) is { } a ? (a.Harm, a.Reach, a.Wait, a.Mag, a.Stray) : (0, 0, 0.5f, 0, 0);

    /// <summary>What is left in each of the player's guns while it hangs on the belt. -1 means it was loaded when it was bought.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("Chamber")] public int[] Chamber0 = Enumerable.Repeat(-1, Goods.N).ToArray();
    int Chambered(G g, int had) => !Goods.IsGun(g) ? 0 : Math.Min(had < 0 ? GunOf(g).mag : had, Player.Inv[(int)Feed(Player, g)]);
    public int LoadedIn(G g) => g == Player.Weapon && Me.Hand != 1 ? Player.Loaded : g == G.Count ? 0 : Chambered(g, Chamber[(int)g]);
    /// <summary>The player settles on a tool. If nothing was in hand it stays in the holster or on the back until it is wanted.</summary>
    public void Choose(G g) { var ready = Player.Drawn; TakeUp(Player, g); if (!ready) Player.Drawn = false; }
     

    /// <summary>Takes a weapon in hand, with whatever rounds there are already in it. For the player, <paramref name="hand"/> 1 means the one from the second holster and 2 means one in each hand.</summary>
    public void TakeUp(Person p, G g, int hand = 0)
    { using var served = As(p);
        if (!p.IsPlayer) { p.Weapon = g; p.Loaded = Goods.IsGun(g) ? Math.Min(GunOf(g).mag, Rounds(p, g)) : 0; p.Cooldown = MathF.Max(p.Cooldown, 0.26f); p.Reloading = false; return; }
        if (Goods.IsGun(p.Weapon) && p.Inv[(int)p.Weapon] > 0) { if (Me.Hand == 1) Me.OffLoaded = p.Loaded; else Chamber[(int)p.Weapon] = p.Loaded; } if (hand == 0 && g != G.Count && Me.Off == (int)g && p.Inv[(int)g] < 2) hand = 1;
        Me.Hand = Me.Off < 0 ? 0 : hand; p.Weapon = g; p.Loaded = g == G.Count ? 0 : Chambered(g, Me.Hand == 1 ? Me.OffLoaded : Chamber[(int)g]); p.Cooldown = MathF.Max(p.Cooldown, 0.26f); p.Reloading = OffLoading = false; OffWait = 0.3f; p.Drawn = g != G.Count; Idle = 0; _letGo = false; _fresh = true; if (p.Drawn) Emit(Fxk.Draw, p.X, p.Y, (float)g, 1);
    }

    /// <summary>One pull of the trigger. <paramref name="left"/> is the gun from the second holster, when there is one in each hand.</summary>
    public bool Shoot(Person p, float dir, float loose = 1, bool left = false)
    { using var served = As(p);
        var g = left ? OffGun : p.Weapon; if (!Goods.IsGun(g) || (left ? OffWait : p.Cooldown) > 0) return false; var (dmg, range, wait, mag, spread, pellets) = Stats(p, g); var had = left ? OffIn() : p.Loaded; var feed = Feed(p, g); if (p.IsPlayer) wait *= Knacks.ShotTime(Able(Knack.Reloading));
        if (had <= 0) { Reload(p, left); return false; } if (!Use(p.Inv, feed, 1)) { if (left) Me.OffLoaded = 0; else p.Loaded = 0; return false; }
        if (left) { Me.OffLoaded = had - 1; OffLoading = false; OffWait = wait; } else { p.Loaded = had - 1; p.Reloading = false; p.Cooldown = wait; } p.PoseT = 0; p.Drawn = true; if (p.IsPlayer) { LastHand = left ? 1 : 0; _fired++; }
        var head = p.IsPlayer ? Ctl.Head : P(p.FoeId) is { IsPlayer: false } f && R.Chance(0.06f) ? f.Id : -1; var far = head >= 0 && P(head) is { } h ? Vector2.Distance(h.Pos, p.Pos) : 0; var odds = Math.Clamp(0.86f - far * spread * (p.IsPlayer ? loose : 1.4f) * 0.9f, 0.10f, 0.86f); float ox = Both && p.IsPlayer ? MathF.Sin(dir) * (left ? 0.26f : -0.26f) : 0, oy = Both && p.IsPlayer ? -MathF.Cos(dir) * (left ? 0.26f : -0.26f) : 0;
        for (var i = 0; i < pellets; i++) { var a = dir + R.Gauss() * spread * (p.IsPlayer ? loose : p.Drunk > 0.3f ? 2.4f : 1); var z0 = StandHeight(p.X, p.Y, p.In, p.Level) + (p.Riding >= 0 ? 2.2f : 1.34f); var rise = p.IsPlayer && Ctl.AimZ != 0 ? Math.Clamp((Ctl.AimZ - z0) / MathF.Max(1, Vector2.Distance(p.Pos, Ctl.AimAt)), -1.2f, 1.2f) + R.Gauss() * spread * 0.5f * loose : p.IsPlayer ? 0 : Level(p, z0); Bullets.Add(new Bullet { X = p.X + ox + MathF.Cos(a) * 0.35f, Y = p.Y + oy + MathF.Sin(a) * 0.35f, Z = z0, DZ = rise, DX = MathF.Cos(a), DY = MathF.Sin(a), Left = range, Damage = dmg, By = p.Id, In = p.In, Level = p.Level, Head = head, Odds = odds }); }
        Emit(Fxk.Shot, p.X + ox + MathF.Cos(dir) * 0.8f, p.Y + oy + MathF.Sin(dir) * 0.8f, dir, (float)g, p.Id);
        foreach (var a in AnimalsNear(p.X, p.Y, 70)) if (a.Mood is Mood.Graze or Mood.Roam or Mood.Rest) Startle(a, p.X, p.Y); if (!p.IsPlayer) Noise(p.X, p.Y, 26, "A shot close by wakes you!"); Bang(p); return true;
    }

    void TickBullets()
    {
        for (var i = Bullets.Count - 1; i >= 0; i--)
        {
            var b = Bullets[i]; using var served = ByWhom(b.By, b.X, b.Y); var step = Math.Min(b.Left, b.Speed * Dt); var hit = false; var n = (int)(step / 0.45f) + 1; var ds = step / n;
            for (var k = 0; k < n && !hit; k++)
            {
                float ox = b.X, oy = b.Y; b.X += b.DX * ds; b.Y += b.DY * ds; b.Z += b.DZ * ds; if (b.Blade) { b.DZ -= KnifeFall * ds; if (b.In >= 0 && b.Z < StandHeight(b.X, b.Y, b.In, b.Level) + 0.03f) { hit = true; break; } } if (b.X < 1 || b.Y < 1 || b.X > S - 2 || b.Y > S - 2) { hit = true; break; }
                if (b.In < 0) { var c = (Blk)Block[Idx(b.X, b.Y)]; if ((c & Blk.Wall) != 0 && BuildingAt(b.X, b.Y) is { } w && b.Z < w.Z + Shell.Top(w) && (w.Project < 0 || w.Harm != null)) { var q = w.ToLocal(ox, oy); var side = 0; var o = -q.Y; if (q.X - w.W > o) { o = q.X - w.W; side = 1; } if (q.Y - w.D > o) { o = q.Y - w.D; side = 2; } if (-q.X > o) side = 3; if (!(b.Blade ? Gap(b, w, side, (side & 1) == 0 ? q.X : q.Y, b.Z - w.Z) : Pierce(b, w, side, (side & 1) == 0 ? q.X : q.Y, b.Z - w.Z))) { hit = true; break; } b.In = w.Id; b.Level = Math.Clamp((int)((b.Z - w.Z - Shell.Floor) / LevelH), 0, w.Spec.Levels - 1); } if ((c & Blk.Thing) != 0 && b.Z - HeightAt(b.X, b.Y) < (TreesNear(b.X, b.Y, 1).Any() ? 3.5f : 1.15f) && R.Chance(0.4f)) { Emit(Fxk.Chop, b.X, b.Y); hit = true; break; } if (b.DZ < 0 && b.Z < HeightAt(b.X, b.Y)) { Emit(Fxk.Dust, b.X, b.Y); hit = true; break; } }
                else { var bl = Buildings[b.In]; var q = bl.ToLocal(b.X, b.Y); if (q.Y < 0 && bl.ToLocal(ox, oy).Y < 0.05f) { b.In = -1; b.Level = 0; } else if (q.X < 0.1f || q.Y < 0.1f || q.X > bl.W - 0.1f || q.Y > bl.D - 0.1f) { var side = q.Y < 0.1f ? 0 : q.X > bl.W - 0.1f ? 1 : q.Y > bl.D - 0.1f ? 2 : 3; if (!(b.Blade ? Gap(b, bl, side, (side & 1) == 0 ? q.X : q.Y, b.Z - bl.Z) : Pierce(b, bl, side, (side & 1) == 0 ? q.X : q.Y, b.Z - bl.Z))) { if (!b.Blade) Emit(Fxk.Spark, b.X, b.Y); hit = true; break; } b.In = -1; b.Level = 0; var go = Shell.On(bl, side, (side & 1) == 0 ? q.X : q.Y, 0.2f); var at = bl.ToWorld(go.X, go.Y); b.X = at.X; b.Y = at.Y; } } if (!b.Blade && Charges.Count > 0 && ShotCharge(b)) { hit = true; break; }
                foreach (var p in PeopleNear(b.X, b.Y, 0.55f)) if (p.Id != b.By && p.Alive && (p.In == b.In && p.Level == b.Level || b.In < 0 && p.In >= 0 && p.Level == 1 && Buildings[p.In].ToLocal(p.X, p.Y).Y < 0) && MathF.Abs(StandHeight(p.X, p.Y, p.In, p.Level) + (p.Riding >= 0 ? 1.7f : 0.95f) - b.Z) < 1.05f) { if (b.Past == p.Id) continue; if (b.Blade) { b.Hit = hit = true; KnifeHit(b, p); break; } var skull = b.Head == p.Id && R.Chance(b.Odds); if (p.Hat > 0 && b.Z - StandHeight(p.X, p.Y, p.In, p.Level) - (p.Riding >= 0 ? 0.8f : 0) > 1.74f * SizeOf(p)) { b.Past = p.Id; HatShot(b, p); continue; } if (b.Head == p.Id && !skull && R.Chance(0.35f)) { b.Past = p.Id; if (R.Chance(0.6f)) HatShot(b, p); continue; } var by = P(b.By); Hurt(p, b.Damage * R.F(0.7f, 1.25f) * (skull ? 3 : 1), b.By, skull ? "was shot in the head" : "was shot dead"); if (skull) Emit(Fxk.Blood, p.X, p.Y, 1); if (b.By == You) { HitCount++; HitKilled = !p.Alive; HitHead = skull; Marked(p.Pos, skull, HitKilled); } p.Bleed = Math.Min(1, p.Bleed + 0.25f); hit = true; if (by != null) GunCrime(by, p); break; }
                if (!hit && b.In >= 0 && !b.Blade && !Riddle(b, Buildings[b.In], Buildings[b.In].ToLocal(b.X, b.Y))) { hit = true; break; } if (!hit && b.In < 0) foreach (var a in AnimalsNear(b.X, b.Y, 0.9f * 1)) if (!a.Dead && a.Rider != b.By && Vector2.Distance(a.Pos, new(b.X, b.Y)) < 0.4f + Fauna.Of(a.Kind).Size * 0.5f) { a.Health -= b.Damage * R.F(0.8f, 1.4f); Emit(Fxk.Blood, b.X, b.Y, 0.6f); if (b.By == You) { HitCount++; HitKilled = a.Health <= 0; HitHead = false; Marked(a.Pos, false, HitKilled); } if (a.Health <= 0) KillAnimal(a, b.By); else Startle(a, b.X - b.DX * 5, b.Y - b.DY * 5); hit = true; b.Hit = true; break; }
            }
            b.Left -= step; if (hit || b.Left <= 0) { if (b.Blade) KnifeLands(b); Bullets.RemoveAt(i); }
        }
    }

    /// <summary>An inch too high. The hat goes one way and whoever was under it usually goes the other.</summary>
    void HatShot(Bullet b, Person p)
    {
        var what = p.Hat < Garb.Hats.Length ? Garb.Hats[p.Hat].Name.ToLowerInvariant() : "hat"; if (Unhat(p, MathF.Atan2(b.DY, b.DX), R.F(1.4f, 3)) == null) return; Gesture(p, Gest.Flinch, 0.5f); if (b.By >= 0) { p.FoeId = b.By; p.FoeUntil = Time + 25; } if (P(b.By) is not { } by) return; if (b.By == You) Toast($"You take the {what} clean off {p.Name}."); if (p.IsPlayer && p.Id != b.By) using (As(p)) Toast($"There goes your {what}."); if (!p.IsPlayer) React(p, by); GunCrime(by, p, "shot the hat off");
    }
    /// <summary>How steeply somebody must aim to hit their foe, who may stand higher or lower.</summary>
    float Level(Person p, float z0) => P(p.FoeId) is { Alive: true } f && p.FoeUntil > Time ? Math.Clamp((StandHeight(f.X, f.Y, f.In, f.Level) + 1.15f - z0) / MathF.Max(2, Vector2.Distance(f.Pos, p.Pos)), -1, 1) : 0;
    void GunCrime(Person by, Person victim, string did = "shot")
    {
        if (by.Gang >= 0 && by.Gang == victim.Gang) return; var law = by.Deputy || SlotOf(by)?.Trade == Trade.Lawman; if (law && (victim.Bounty > 0 || victim.FoeId == by.Id)) return; if (by.FoeId == victim.Id && victim.FoeId == by.Id && by.FoeUntil > Time && !_aggressor.Contains(by.Id)) return; // self-defence
        _aggressor.Add(by.Id); if (victim.Dead) return; Crime(by, Ev.Assault, $"{by.Name} {did} {victim.Name} {Where(victim)}.", 2500, victim.X, victim.Y, victim.Id);
    }
    readonly HashSet<int> _aggressor = new();
    public string Where(Person p) => p.In >= 0 ? $"inside {NameOf(B(p.In))}" : $"at {PlaceName(p.X, p.Y)}";

    // ------------------------------------------------------------------ harm and death

    public void Hurt(Person p, float dmg, int by, string cause)
    {
        if (!p.Alive || Resting(p)) return; using var served = p.IsPlayer ? As(p) : ByWhom(by, p.X, p.Y); p.Health -= dmg; if (p.IsPlayer) Practise(Knack.Health, MathF.Min(dmg, 60) * 0.07f); Emit(Fxk.Blood, p.X, p.Y, Math.Min(1, dmg / 40)); p.Cause = cause; if (by == You && !p.IsPlayer && (IsLaw(p) || p.Quarry == You) && (dmg > 13 || Player.Drawn && Goods.IsGun(Player.Weapon))) Me.FiredAt = Time; Gesture(p, Gest.Flinch, 0.5f); if (by >= 0) { p.FoeId = by; p.FoeUntil = Time + 25; }
        if (p.Health <= 0) { Die(p, by, cause); return; } if (by == Player.Id && !p.IsPlayer && !Hidden(p.X, p.Y)) Recollect(p, Dent.Hurt, "hurt @", -0.5f); if (p.Pose == Pose.Sleep) p.Plan.Clear(); if (p.IsPlayer && _bed != null) Rouse("You are being hurt!", true); if (by >= 0 && !p.IsPlayer) React(p, P(by));
    }

    /// <summary>Fight, flee or put your hands up, according to nerve and the odds.</summary>
    void React(Person p, Person foe)
    { using var served = As(foe);
        if (foe == null || p.IsPlayer || !p.Alive) return; var armed = Armed(p); var law = SlotOf(p)?.Trade == Trade.Lawman || p.Deputy; var nerve = p.Brave + (armed ? 0.25f : -0.2f) + (law ? 0.4f : 0) + (p.Gang >= 0 ? 0.3f : 0) + p.Temper * 0.2f - (p.Health < 40 ? 0.35f : 0) + p.Drunk * 0.2f; p.FoeId = foe.Id; p.FoeUntil = Time + 25;
        if (foe.IsPlayer && Faceless(p)) { } else if (p.Rels.TryGetValue(foe.Id, out var r)) r.Like = Math.Max(-1, r.Like - 0.5f); else p.With(foe.Id).Like = -0.6f;
        if (law && foe.IsPlayer && !MayShoot(p)) { if (p.Plan.Count > 0 && p.Plan[0] is { K: Step.Arrest or Step.Attack } && p.Plan[0].A == You) return; Seen(foe); AbortHauls(p); Do(p, "making an arrest", new PlanStep(Step.Arrest) { A = You }); return; }
        if (nerve > 0.62f && p.Adult(Day)) { if (p.Plan.Count > 0 && p.Plan[0].K == Step.Attack && p.Plan[0].A == foe.Id) return; AbortHauls(p); Do(p, $"fighting {foe.Name}", new PlanStep(Step.Attack) { A = foe.Id }); if (R.Chance(0.4f)) Say(p, Namer.FightCry(R), 3); } else Panic(p, foe.X, foe.Y);
    }

    void AbortHauls(Person p) { foreach (var s in p.Plan) if (s.K is Step.GiveCargo && HaulBy(s.A) is { } h && h.Carrier == p.Id) { if (h.State == HaulState.Taken) { h.State = HaulState.Waiting; h.Carrier = -1; } else if (h.State == HaulState.Carried) { LoseHaul(h); } } }

    public void Panic(Person p, float x, float y)
    {
        if (p.IsPlayer || p.Surrender > 0 || p.Plan.Count > 0 && p.Plan[0].Run && p.Doing == "running for cover") return; if (p.Driving >= 0 && p.Plan.Count > 0) { p.Plan[0].Run = true; return; } AbortHauls(p); if (p.Riding < 0 && p.Driving >= 0) LeaveWagon(p);
        var home = B(p.Home); if (R.Chance(0.35f)) Emit(Fxk.Scream, p.X, p.Y, p.Female ? 1 : 0); if (p.In < 0 && home is { Done: true } && Vector2.Distance(home.Center, p.Pos) < 140 && Vector2.Distance(home.Center, new(x, y)) > 14) { Do(p, "running for cover", In(home.Id, Spot.Stand, -1, true), Wait(R.F(15, 40), Pose.Crouch)); return; }
        var d = p.Pos - new Vector2(x, y); d = d.LengthSquared() < 0.1f ? new Vector2(1, 0) : Vector2.Normalize(d); var q = p.Pos + d * 32 + new Vector2(R.F(-9, 9), R.F(-9, 9)); int qx = (int)Math.Clamp(q.X, 4, S - 5), qy = (int)Math.Clamp(q.Y, 4, S - 5); NearestOpen(ref qx, ref qy, 5); Do(p, "running for cover", Go(new(qx + 0.5f, qy + 0.5f), true), Wait(R.F(8, 25), Pose.Crouch));
    }

    /// <summary>How much this person will be missed, and why. This is what makes some deaths news.</summary>
    public (float weight, string role) Importance(Person p)
    {
        var slot = SlotOf(p); var t = T(p.Town); if (t != null && t.Mayor == p.Id) return (1, $"mayor of {t.Name}"); if (p.Badge > 0) return (0.5f, $"a {RankOf(p)}"); foreach (var g in Gangs) if (g.Leader == p.Id) return (0.95f, $"leader of {g.Name}");
        if (slot != null) { var b = B(p.Job); var only = !People.Exists(q => q != p && q.Alive && q.Town == p.Town && SlotOf(q)?.Trade == slot.Trade); if (slot.Trade == Trade.Lawman && b.Kind == BKind.Sheriff) return (0.9f, $"lawman of {t?.Name}"); if (only && slot.MinSkill > 0.3f) return (0.85f, $"the only {Specs.TradeName(slot.Trade)} in {t?.Name}"); if (b.Biz.Owner == p.Id) return (0.65f, $"owner of {b.Biz.Name}"); return (0.35f, $"a {Specs.TradeName(slot.Trade)} at {b.Biz.Name}"); }
        foreach (var b in Buildings) if (b.Biz != null && !b.Biz.Closed && b.Biz.Owner == p.Id) return (0.75f, $"owner of {b.Biz.Name}"); return (0.25f, p.Adult(Day) ? Specs.TradeName(p.Calling) is { } c ? (c[0] is 'a' or 'e' or 'i' or 'o' or 'u' ? $"an {c}" : $"a {c}") : "a drifter" : "a child");
    }

    public void Die(Person p, int by, string cause)
    { using var served = As(by);
        if (p.Dead) return; if (by == Player.Id && !p.IsPlayer && p.FoeUntil > Time && P(p.FoeId) is { Alive: true, IsPlayer: false } spared && spared.FoeId == p.Id && !Hidden(p.X, p.Y) && p.LikeOf(spared.Id) < 0.3f) Recollect(spared, Dent.Saved, $"stood by @ against {p.Name}", 0.6f); var abed = p.Pose == Pose.Sleep; var (w, role) = Importance(p); p.Dead = true; if (!abed) Unhat(p, P(by) is { } shot && shot != p ? MathF.Atan2(p.Y - shot.Y, p.X - shot.X) : p.Dir + MathF.PI, 1.35f); p.DiedDay = Day; p.Cause = cause; p.KilledBy = by; p.Pose = Pose.Dead; p.Health = 0; AbortHauls(p); if (p.Driving >= 0) LeaveWagon(p); if (p.Riding >= 0) Dismount(p); if (An(p.Horse) is { } h) { h.Owner = P(p.Spouse) is { Alive: true } s ? s.Id : -1; if (h.Owner < 0 && h.Mood == Mood.Tethered) h.Mood = Mood.Graze; }
        if (p.JailAt >= 0) p.JailUntil = -1; var killer = P(by); var t = TownAt(p.X, p.Y); var gunfight = killer != null; var text = killer != null ? $"{p.Name}, {role}, {cause} by {(killer.IsPlayer && Hidden(p.X, p.Y) ? "a masked stranger" : killer.Name)} {Where(p)}." : $"{p.Name}, {role}, {cause} {Where(p)}."; var e = Happen(gunfight ? Ev.Killing : Ev.Death, text, w, p.X, p.Y, by, p.Id, p.In, t?.Id ?? p.Town); if (killer is { IsPlayer: true } && Hidden(p.X, p.Y)) { e.Masked = true; Me.MaskGarb = GarbOf(killer); Me.MaskAt = Time; }
        foreach (var q in People) if (q.Alive && q.Rels.TryGetValue(p.Id, out var r) && r.Like > 0.3f) { q.Fun *= 0.4f; if (killer != null && q != killer && !(killer.IsPlayer && Me.Masked)) { var k = q.With(killer.Id); k.Like = Math.Max(-1, k.Like - r.Like); k.Fear = Math.Min(1, k.Fear + 0.3f); if (!q.Knows.Contains(e.Id)) q.Knows.Add(e.Id); } }
        if (P(p.Spouse) is { } sp) sp.Spouse = -1; if (killer != null)
        {
            if (killer.IsPlayer) Me.Kills++; if (t != null) t.Fear = Math.Min(1, t.Fear + 0.14f); var law = killer.Deputy || SlotOf(killer)?.Trade == Trade.Lawman; Frighten(p); if (p.Bounty > 0 && p.Bounty >= 1000 && (killer.IsPlayer || law || killer.Gang < 0)) { PayBounty(killer, p, t); return; } if (law && (p.Bounty > 0 || p.FoeId == by && _aggressor.Contains(p.Id) || !killer.IsPlayer)) return; var self = p.FoeId == by && _aggressor.Contains(p.Id) && !_aggressor.Contains(by) || p.Gang >= 0 && killer.Gang < 0; if (!self) Witness(killer, e, 9000);
        }
        foreach (var g in Gangs) if (g.Leader == p.Id && !g.Own) NewBoss(g);
        Frighten(p);
    }
    void PayBounty(Person k, Person dead, Town t) { using var served = As(k); t ??= NearestTown(dead.X, dead.Y, out _); var pay = Math.Min(dead.Bounty > 8000 ? dead.Bounty : dead.Bounty / 2, t.Treasury); if (k.Gang < 0) { t.Treasury -= pay; k.Money += pay; } Clear(dead); dead.Bounty = 0; Happen(Ev.Bounty, $"{k.Name} collected {Goods.Money(pay)} from {t.Name} for bringing down {dead.Name}.", 0.5f, dead.X, dead.Y, k.Id, dead.Id, town: t.Id); if (k.IsPlayer) Toast($"Bounty collected: {Goods.Money(pay)}"); }

    /// <summary>Gunfire in a town clears the street, and if it was for no good reason it brings the law.</summary>
    void Bang(Person p)
    { using var served = As(p);
        if (p.IsPlayer) FiredOn(); var t = TownAt(p.X, p.Y); if (t == null || Time - _bang < 1.2) return; _bang = Time; if (ShotInBank(p)) return; WorldEvent e = null; Person told = null;
        if (p.IsPlayer && p.FoeUntil < Time && Time - _rowdy > 30) { _rowdy = Time; e = Happen(Ev.Fight, $"{(Me.Masked ? "A masked stranger" : p.Name)} let off a gun {Where(p)} for no reason anybody could see.", 0.3f, p.X, p.Y, p.Id); e.Amount = 400; e.Masked = Hidden(p.X, p.Y); if (e.Masked) { Me.MaskGarb = GarbOf(p); Me.MaskAt = Time; } }
        foreach (var q in PeopleNear(p.X, p.Y, 30))
        {
            if (q == p || !q.Alive || q.IsPlayer || q.Pose == Pose.Sleep || q.In >= 0 && q.In != p.In || q.FoeUntil > Time || q.Gang >= 0 && q.Gang == p.Gang || q.JailUntil > Time) continue;
            if (SlotOf(q)?.Trade == Trade.Lawman || q.Deputy) { if (e != null) { LawLearns(e, T(q.Town)); if (p.IsPlayer) Hail(q); } continue; }
            if (e != null) { e.Witnesses++; q.Knows.Add(e.Id); if (!e.Masked) { var r = q.With(p.Id); r.Fear = Math.Min(1, r.Fear + 0.15f); r.Like = Math.Max(-1, r.Like - 0.06f); } } if (e != null && told == null && q.Adult(Day) && q.Honest > 0.45f && q.Driving < 0) told = q; else if (q.Brave < 0.8f) Panic(q, p.X, p.Y);
        }
        if (e is { Solved: false } && Find(t.Id, BKind.Sheriff) is { } s && Vector2.Distance(s.Center, p.Pos) < 70 && s.Biz?.Slots.Select(x => P(x.Worker)).FirstOrDefault(x => x is { Alive: true } && x.In == s.Id && x.Pose != Pose.Sleep) is { } law) { LawLearns(e, t); Hail(law); }
        else if (e is { Solved: false } && told != null && Find(t.Id, BKind.Sheriff) is { } o) { AbortHauls(told); Do(told, "running for the sheriff", In(o.Id, Spot.Customer, -1, true), new PlanStep(Step.Report) { A = e.Id }); }
    }
    double _bang;

    // ------------------------------------------------------------------ crime

    public WorldEvent Crime(Person by, Ev kind, string text, long bounty, float x, float y, int victim = -1, int place = -1)
    { using var served = As(by);
        var hid = by.IsPlayer && Hidden(x, y); if (hid) { text = text.Replace(by.Name, "A masked stranger"); Me.MaskGarb = GarbOf(by); Me.MaskAt = Time; } var e = Happen(kind, text, bounty > 5000 ? 0.8f : bounty > 1500 ? 0.55f : 0.35f, x, y, by.Id, victim, place); e.Masked = hid; Witness(by, e, bounty); return e;
    }
    /// <summary>Does the kerchief hide anything here, or is somebody looking on who knows who is under it?</summary>
    bool Hidden(float x, float y) { if (!Me.Masked) return false; foreach (var q in PeopleNear(x, y, 34)) if (Me.InOnIt.Contains(q.Id) && q.Alive && q.LikeOf(You) < 0.45f && Sees(q, Player)) return false; return true; }

    /// <summary>A crime only exists for the law if somebody saw it and lives to tell. Witnesses fight, flee, or run for the sheriff.</summary>
    void Witness(Person by, WorldEvent e, long bounty)
    { using var served = As(by);
        if (by.IsPlayer && InRaid(e, bounty)) return; e.Amount = bounty; var t = TownAt(e.X, e.Y); if (t != null) { t.LastCrimeDay = Day; t.Fear = Math.Min(1, t.Fear + 0.04f); } var sent = false;
        foreach (var q in PeopleNear(e.X, e.Y, 34))
        {
            if (q == by || !q.Alive || q.IsPlayer || q.Pose == Pose.Sleep || q.Gang >= 0 && q.Gang == by.Gang) continue; if (q.In != by.In && !(q.In < 0 && by.In < 0)) continue; if (!Sees(q, by) && q.Id != e.Whom) continue;
            e.Witnesses++; if (!q.Knows.Contains(e.Id)) q.Knows.Add(e.Id); if (!e.Masked) { var r = q.With(by.Id); r.Like = Math.Max(-1, r.Like - 0.3f - q.Honest * 0.3f); r.Fear = Math.Min(1, r.Fear + 0.35f); }
            var law = SlotOf(q)?.Trade == Trade.Lawman || q.Deputy; if (law) { LawLearns(e, T(q.Town)); if (by.IsPlayer) { if (Dangerous(by) || q.Id == e.Whom && bounty >= 2500) React(q, by); else if (bounty >= 500 && q.JailUntil < Time && !(q.Plan.Count > 0 && q.Plan[0] is { K: Step.Arrest or Step.Attack } && q.Plan[0].A == You)) { Seen(by); AbortHauls(q); Do(q, "making an arrest", new PlanStep(Step.Arrest) { A = You }); } Hail(q); } else React(q, by); continue; } if (q.FoeId == by.Id && q.FoeUntil > Time) continue;
            if (!sent && q.Adult(Day) && q.Honest > 0.35f && Find(q.Town, BKind.Sheriff) is { } s && Vector2.Distance(s.Center, q.Pos) < 400) { sent = true; AbortHauls(q); Do(q, "running for the sheriff", In(s.Id, Spot.Customer, -1, true), new PlanStep(Step.Report) { A = e.Id }); } else if (q.Brave < 0.75f || !Goods.IsGun(q.Weapon)) Panic(q, e.X, e.Y); else if (q.Honest > 0.5f && by.Bounty + bounty > 4000 && R.Chance(0.3f)) React(q, by);
        }
        // a shot is heard a long way off, and whoever is on duty comes to see what it was
        if (!e.Solved && e.Kind is Ev.Killing or Ev.Assault && by.In < 0) foreach (var q in PeopleNear(e.X, e.Y, 130).ToList()) if (q != by && q.Duty && q.Alive && !q.IsPlayer && q.FoeUntil < Time && q.Surrender <= 0 && q.Captor < 0 && IsLaw(q) && !(q.Plan.Count > 0 && q.Plan[0].K is Step.Arrest or Step.Attack or Step.Escort)) { AbortHauls(q); Do(q, "running toward the shots", Go(new(e.X + R.F(-3, 3), e.Y + R.F(-3, 3)), true), new PlanStep(Step.Inspect) { A = e.Id }); }
    }

    void Brawl(Person p)
    {
        Person o = null; foreach (var q in PeopleNear(p.X, p.Y, 5)) if (q != p && q.Alive && q.In == p.In && q.Level == p.Level && q.Adult(Day) && (o == null || q.LikeOf(p.Id) < o.LikeOf(p.Id))) o = q; if (o == null) return; Say(p, Namer.FightCry(R)); p.With(o.Id).Like -= 0.2f; Do(p, $"brawling with {o.Name}", new PlanStep(Step.Attack) { A = o.Id, C = 1, Dur = 14 }); p.Drawn = false; if (!o.IsPlayer && o.Brave > 0.4f) Do(o, $"brawling with {p.Name}", new PlanStep(Step.Attack) { A = p.Id, C = 1, Dur = 14 });
        Happen(Ev.Fight, $"{p.Name} and {o.Name} came to blows {Where(p)}.", 0.3f, p.X, p.Y, p.Id, o.Id, p.In);
    }

    int AttackStep(Person p, PlanStep s)
    {
        var o = P(s.A); using var served = As(o); if (o is not { Alive: true } || Resting(o) || s.T > (s.Dur > 0 ? s.Dur : 60) || o.JailUntil > Time) { p.Drawn = false; return 1; } if (o.Surrender > 0 && s.C == 0) { p.Drawn = false; if (SlotOf(p)?.Trade == Trade.Lawman) { p.Plan.Insert(0, new PlanStep(Step.Arrest) { A = o.Id }); return 0; } return 1; }
        if (o.IsPlayer && IsLaw(p) && (o.Surrender > 0 || o.Health < 45 && !Dangerous(o))) { p.Plan.Clear(); p.Plan.Add(new PlanStep(Step.Arrest) { A = You, C = 1 }); p.Path = null; return 0; } // hands up, or down: either way it is over
        var d = Vector2.Distance(p.Pos, o.Pos); if (d > 85) { p.Drawn = false; return 1; } var gun = s.C == 0 && Armed(p); var range = gun ? Stats(p, p.Weapon).range * 0.7f : 1.5f; p.FoeUntil = Time + 10; p.FoeId = o.Id;
        if (p.Health < 26 && p.Brave < 0.85f && s.C == 0 && R.Chance(0.04f)) { Panic(p, o.X, o.Y); return 0; }
        if (o.In != p.In || o.Level != p.Level || d > range || gun && p.In < 0 && !Clear(p.X, p.Y, o.X, o.Y, Blk.Wall)) { if (R.Chance(0.1f)) p.Path = null; var r = Travel(p, o.In, o.Level, o.Pos, true); p.Drawn = gun; return r < 0 ? 1 : 0; }
        p.Dir = MathF.Atan2(o.Y - p.Y, o.X - p.X);
        if (gun) { p.Drawn = true; p.Pose = Pose.Aim; if (p.Cooldown <= 0 && p.PoseT > 0.5f) { if (p.Gang < 0 && InTheWay(p, o)) { p.Cooldown = R.F(0.3f, 0.7f); var side = new Vector2(-MathF.Sin(p.Dir), MathF.Cos(p.Dir)) * (p.Id % 2 == 0 ? 2.5f : -2.5f); p.Path = null; Travel(p, p.In, p.Level, p.Pos + side, true); return 0; } if (p.Riding >= 0 && R.Chance(0.02f)) Dismount(p); Shoot(p, p.Dir + R.Gauss() * (0.16f - p.Skill[(int)Trade.Outlaw] * 0.11f) * (o.Pose == Pose.Walk ? 1.3f : 1)); p.Cooldown += R.F(0.5f, 1.4f); } return 0; }
        p.Pose = Pose.Punch; if (p.Cooldown <= 0) { p.Cooldown = R.F(0.7f, 1.3f); p.PoseT = 0; var knife = p.Weapon == G.Knife && s.C == 0; Emit(Fxk.Punch, o.X, o.Y); if (s.C == 1 && o.Health < 45) { p.Drawn = false; return 1; } Hurt(o, knife ? R.F(14, 26) : R.F(3, 8), s.C == 1 ? -1 : p.Id, knife ? "was stabbed to death" : "was beaten to death"); Stumble(o); if (o.IsPlayer) { o.FoeId = p.Id; o.FoeUntil = Time + 10; } } return 0;
    }

    /// <summary>Would a shot pass through somebody who has nothing to do with it?</summary>
    bool InTheWay(Person p, Person o)
    {
        var to = o.Pos - p.Pos; var d = to.Length(); if (d < 1) return false; to /= d; foreach (var q in PeopleNear(p.X, p.Y, d + 3)) { if (q == p || q == o || !q.Alive || q.In != p.In || q.Level != p.Level || q.Gang >= 0 && q.Gang == o.Gang) continue; var v = q.Pos - p.Pos; var a = Vector2.Dot(v, to); if (a > 0.3f && a < d + 2 && MathF.Abs(v.X * to.Y - v.Y * to.X) < 0.75f + a * 0.03f) return true; } return false;
    }

    int RobStep(Person p, PlanStep s)
    {
        var o = P(s.A); using var served = As(o); if (o is not { Alive: true } || s.T > 50) { p.Drawn = false; return 1; } var d = Vector2.Distance(p.Pos, o.Pos); if (s.C == 0) { if (d > (o.Driving >= 0 && StageOn(o.Driving) != null ? 16 : 9) || p.In != o.In) { if (R.Chance(0.1f)) p.Path = null; var r = Travel(p, o.In, o.Level, o.Pos, true); return r < 0 ? 1 : 0; } s.C = 1; s.T = 0; p.Drawn = true; Say(p, R.Pick(Namer.Holdups), 4); p.Dir = MathF.Atan2(o.Y - p.Y, o.X - p.X); p.Pose = Pose.Aim; if (o.IsPlayer) { Toast($"{p.Name} has a gun on you. Hold H to put your hands up, or fight."); return 0; } if (o.Driving >= 0 && StageOn(o.Driving) is { } coach) { AbortHauls(o); o.Plan.Clear(); o.Surrender = 16; if (Defended(coach, p)) Do(p, "shooting it out with the guard", new PlanStep(Step.Attack) { A = coach.Guard }, new PlanStep(Step.Rob) { A = o.Id }); return 0; } var nerve = o.Brave + (Armed(o) ? 0.3f : -0.35f) + R.Gauss() * 0.12f; if (nerve > 0.85f) { React(o, p); Do(p, $"shooting it out with {o.Name}", new PlanStep(Step.Attack) { A = o.Id }); return 0; } AbortHauls(o); o.Plan.Clear(); o.Surrender = 7; if (o.Riding >= 0) Dismount(o); if (o.Driving >= 0) { _robbed = o.Driving; LeaveWagon(o); } return 0; }
        p.Pose = Pose.Aim; p.Dir = MathF.Atan2(o.Y - p.Y, o.X - p.X); if (o.IsPlayer && o.Surrender <= 0) { if (s.T > 6) { Do(p, $"shooting it out with {o.Name}", new PlanStep(Step.Attack) { A = o.Id }); } return 0; } if (s.T < 5) return 0; if (o.Driving >= 0 && StageOn(o.Driving) is { } stage && !WithMe(p)) { StageCrime(p, stage, Plunder(p, stage), p.Gang >= 0 ? $"one of {Gangs[p.Gang].Name}" : p.Name); p.Drawn = false; return 1; }
        var take = o.Money * 8 / 10; if (WithMe(p) && !o.IsPlayer) take = Fleece(o, take); else o.Money -= take; p.Money += take; Strip(o, p); /* your own people are your own hands */ foreach (var g in new[] { G.Gold, G.Whiskey, G.Canned }.Concat(Goods.Rounds).Concat(Goods.Sidearms)) if (o.Inv[(int)g] > 0) Move(o.Inv, p.Inv, g, o.Inv[(int)g]); if (_robbed >= 0) { var v = Vehicles[_robbed]; foreach (var g in new[] { G.Gold, G.Meat, G.Bread, G.Canned, G.Whiskey, G.Clothes, G.Luxury, G.Leather }.Concat(Goods.Rounds).Concat(Goods.Guns)) if (v.Cargo[(int)g] > 0) Move(v.Cargo, p.Inv, g, Math.Min(v.Cargo[(int)g], 20)); _robbed = -1; }
        if (o.IsPlayer) Toast($"{p.Name} took {Goods.Money(take)} from you."); Crime(p, Ev.Robbery, $"{o.Name} was robbed of {Goods.Money(take)} by {(p.Gang >= 0 ? $"one of {Gangs[p.Gang].Name}" : p.Name)} {Where(o)}.", 2200, o.X, o.Y, o.Id); p.Drawn = false; return 1;
    }
    int _robbed = -1;

    int RobShopStep(Person p, PlanStep s)
    {
        var b = B(s.A); if (b?.Biz == null || p.In != b.Id) return 1; if (s.C == 1) { var g = Meal(b.Stock); if (g == G.Count) return 1; var n = p.Gang >= 0 ? Math.Min(8, b.Stock[(int)g]) : 1; b.Biz.Reserved[(int)g] = Math.Min(b.Biz.Reserved[(int)g], b.Stock[(int)g] - n); Move(b.Stock, p.Inv, g, n); if (R.Chance(0.4f)) Crime(p, Ev.Theft, $"{p.Name} was caught stealing food from {b.Biz.Name}.", 250, p.X, p.Y, -1, b.Id); p.Plan.Insert(1, new PlanStep(Step.Eat)); return 1; }
        p.Drawn = true; p.Pose = Pose.Aim; if (s.B < 0) { s.B = 1; Say(p, R.Pick(Namer.Holdups), 4); foreach (var q in PeopleNear(p.X, p.Y, 14)) if (q != p && q.In == b.Id && q.Alive && q.Gang != p.Gang && !q.IsPlayer) { if (q.Brave > 0.75f && Armed(q) || SlotOf(q)?.Trade == Trade.Lawman) React(q, p); else { AbortHauls(q); q.Plan.Clear(); q.Surrender = 10; } } } if (s.T < 8) return 0;
        var take = b.Biz.Till * (b.Kind == BKind.Bank ? 4 : 7) / 10; b.Biz.Till -= take; p.Money += take; Crime(p, Ev.ShopRobbery, $"{(p.Gang >= 0 ? Gangs[p.Gang].Name : p.Name)} held up {b.Biz.Name} in {T(b.Town)?.Name} and got away with {Goods.Money(take)}.", 6000, p.X, p.Y, -1, b.Id); p.Drawn = false; return 1;
    }

    int ExtortStep(Person p, PlanStep s)
    {
        var b = B(s.A); if (b?.Biz == null || p.In != b.Id) return 1; p.Pose = Pose.Talk; if (s.B < 0) { s.B = 1; Say(p, "Nice place. Be a shame if it burned."); } if (s.T < 8) return 0; var take = Math.Min(b.Biz.Till / 5, 1500); b.Biz.Till -= take; p.Money += take; var ev = Happen(Ev.Gang, $"{b.Biz.Name} in {T(b.Town)?.Name} is paying protection to {Gangs[p.Gang].Name}.", 0.4f, p.X, p.Y, p.Id, -1, b.Id); foreach (var q in PeopleNear(p.X, p.Y, 8)) if (q.In == p.In && q != p) { q.Knows.Add(ev.Id); q.With(p.Id).Fear = 0.6f; } T(b.Town).Fear = Math.Min(1, T(b.Town).Fear + 0.05f); return 1;
    }

    // ------------------------------------------------------------------ gangs

    void NewBoss(Gang g) { Person n = null; foreach (var p in People) if (p.Alive && p.Gang == g.Id && !p.IsPlayer && (n == null || p.Ambition + p.Brave > n.Ambition + n.Brave)) n = p; if (n == null) { g.Broken = true; g.Leader = -1; Happen(Ev.Gang, $"{g.Name} is finished. There is nobody left to lead it.", 0.8f, B(g.Hideout).Center.X, B(g.Hideout).Center.Y); return; } g.Leader = n.Id; Happen(Ev.Gang, $"{n.Full} now rides at the head of {g.Name}.", 0.55f, B(g.Hideout).Center.X, B(g.Hideout).Center.Y, n.Id); }

    void GangThink(Person p)
    {
        var g = Gangs[p.Gang]; var hd = B(g.Hideout); if (p.Money > 600 && p.In == g.Hideout) { var cut = p.Money - 400; p.Money -= cut; g.Loot += cut; }
        if (p.In == g.Hideout && Meals(p.Inv) < 2 && Meals(hd.Stock) > hd.Folk.Count) Move(hd.Stock, p.Inv, Meal(hd.Stock), 1); // something for the saddlebag
        if (p.FoeUntil < Time && p.Health > 60 && R.Chance(0.12f) && Peddle(p)) return;
        if (p.Food < 0.4f) { if (Meal(hd.Stock) != G.Count && p.In == hd.Id) { Use(hd.Stock, Meal(hd.Stock), 1); p.Food = Math.Min(1, p.Food + 0.5f); } else if (Meal(p.Inv) != G.Count) { Do(p, "eating", new PlanStep(Step.Eat)); return; } else if (Vector2.Distance(p.Pos, hd.Center) > 700 && p.Money > 25 && FarShop(p, 700) is { } near) { Do(p, "stopping for a bite", In(near.Id, Spot.Customer), new PlanStep(Step.Buy) { A = near.Id, B = (int)MealOf(near), C = 3 }, new PlanStep(Step.Eat)); return; } else if (Meal(hd.Stock) != G.Count) { Do(p, "going for grub", In(hd.Id, Spot.Seat), Wait(8, Pose.Sit)); return; } else if (GangSupper(p, g, hd) || p.Food < 0.3f && Larder(p, hd)) return; }
        foreach (var k in new[] { G.Bread, G.Meat, G.Canned, G.Vegetables, G.Whiskey, G.Hide }.Concat(Goods.Rounds)) { var keep = Armoury.Takes(p.Weapon, k) ? 30 : 0; if (p.In == hd.Id && p.Inv[(int)k] > keep) Move(p.Inv, hd.Stock, k, p.Inv[(int)k] - keep); } if (p.In == hd.Id && Goods.IsGun(p.Weapon) && Rounds(p) < 12) foreach (var k in Armoury.Gun(p.Weapon).Takes) if (Move(hd.Stock, p.Inv, k, 18) > 0) break;
        if (p.Health < 50 || p.Rest < 0.25f || (Hour is > 1 and < 8 && p.Rest < 0.85f)) { Do(p, "sleeping at the hideout", In(hd.Id, Spot.Bed, p.Id % 10), new PlanStep(Step.Sleep) { Until = Time + 500 }); return; }
        if (hd.Stock[(int)G.Meat] + hd.Stock[(int)G.Bread] < 6 && p.Id % 3 == 0 && Goods.IsGun(p.Weapon) && Rounds(p) > 5) { Animal a = null; var bd = 220f; foreach (var x in AnimalsNear(hd.Center.X, hd.Center.Y, 220)) if (!x.Dead && x.Kind is Species.Deer or Species.Rabbit or Species.Bison or Species.Cow && Vector2.Distance(x.Pos, p.Pos) < bd) { bd = Vector2.Distance(x.Pos, p.Pos); a = x; } if (a != null) { Do(p, "hunting for the pot", new PlanStep(Step.Hunt) { A = a.Id }, In(hd.Id, Spot.Stand), Wait(5)); return; } }
        var f = hd.Front; if (R.Chance(0.5f)) Do(p, "lying low", Go(f + new Vector2(R.F(-5, 5), R.F(-4, 4))), Wait(R.F(20, 60), R.Chance(0.5f) ? Pose.Crouch : Pose.Stand)); else Do(p, "lying low", In(hd.Id, Spot.Seat), Wait(R.F(30, 80), Pose.Sit));
    }
    /// <summary>Puts something to eat in the saddlebag before a day away from the hideout. False if there is nothing, and the stomach is empty already.</summary>
    bool Packed(Person p, Building hd) { if (Vector2.Distance(p.Pos, hd.Center) < 40) for (var k = Meals(p.Inv); k < 2 && Meal(hd.Stock) is var g && g != G.Count; k++) Move(hd.Stock, p.Inv, g, 1); return Meals(p.Inv) > 0 || p.Food > 0.55f; }
    /// <summary>Hungry, and not a cent among them: whatever runs about in the country round the hideout, or else what somebody has put by.</summary>
    bool Larder(Person p, Building hd)
    {
        var asks = 1; if (Goods.IsGun(p.Weapon) && Rounds(p) > 3 && R.Chance(0.6f)) { Animal a = null; var bd = 280f; /* a hunt is given up beyond three hundred */ foreach (var x in AnimalsNear(p.X, p.Y, 280)) if (!x.Dead && x.Kind is Species.Deer or Species.Rabbit or Species.Bison or Species.Cow && Vector2.Distance(x.Pos, p.Pos) is var d && d < bd && CanWalk(p.Pos, x.Pos, ref asks)) { bd = d; a = x; } if (a != null) { Do(p, "hunting for the pot", new PlanStep(Step.Hunt) { A = a.Id }, In(hd.Id, Spot.Stand), Wait(5)); return true; } }
        if (!R.Chance(0.35f)) return false; Building v = null; var near = 1800f; foreach (var b in Buildings) if (b.Biz != null && b.Kind is BKind.Farm or BKind.Ranch or BKind.Store or BKind.Bakery && Vector2.Distance(b.Center, p.Pos) is var d && d < near && Open(b) && Meal(b.Stock) != G.Count && CanWalk(p.Pos, b.DoorOut, ref asks)) { near = d; v = b; }
        if (v == null) return false; Do(p, "after somebody's larder", In(v.Id, Spot.Customer), new PlanStep(Step.RobShop) { A = v.Id, C = 1 }, In(hd.Id, Spot.Stand), Wait(5)); return true;
    }
    bool GangSupper(Person p, Gang g, Building hd)
    {
        if (g.Loot < 300 && p.Money < 60) return false; if (p.Bounty > 4000 && R.Chance(0.6f)) return false; var t = NearestTown(hd.Center.X, hd.Center.Y, out _); if (FoodShop(p, t) is not { } s) return false; var draw = Math.Min(g.Loot, 700); g.Loot -= draw; p.Money += draw; Do(p, "buying supplies", In(s.Id, Spot.Customer), new PlanStep(Step.Buy) { A = s.Id, B = (int)Meal(s.Stock), C = 24 }, In(hd.Id, Spot.Stand), Wait(6, Pose.Work)); return true;
    }

    /// <summary>A gang splits its takings, and a hand whose share never comes may walk away from the life.</summary>
    void DayGangs()
    {
        foreach (var b in Buildings) if (b.Kind == BKind.Hideout && b.Folk.Count > 0) b.Folk.RemoveAll(id => P(id) is not { Alive: true } p || p.Home != b.Id);
        foreach (var g in Gangs)
        {
            if (g.Broken || g.Own) continue; var crew = People.FindAll(p => p.Alive && p.Gang == g.Id && p.JailUntil < Time); if (crew.Count == 0) continue; var cut = g.Loot / 6 / crew.Count; foreach (var p in crew) { g.Loot -= cut; p.Money += cut; if (p.IsPlayer && cut > 0) using (As(p)) Toast($"Your share from {g.Name}: {Goods.Money(cut)}"); }
            if (g.Loot < 200 && crew.Count > 3 && R.Chance(0.08f)) { var p = crew.Find(q => !q.IsPlayer && q.Id != g.Leader && q.Honest > 0.22f); if (p != null) { p.Gang = -1; p.Town = NearestTown(p.X, p.Y, out _).Id; if (B(p.Home) is { } h) h.Folk.Remove(p.Id); p.Home = -1; p.Plan.Clear(); Happen(Ev.Gang, $"{p.Name} has quit {g.Name} and is looking for honest work.", 0.3f, p.X, p.Y, p.Id); } }
        }
    }

    void HourGangs(int hour)
    {
        foreach (var g in Gangs)
        {
            if (g.Broken || g.Own) continue; var crew = People.FindAll(p => p.Alive && p.Gang == g.Id && !p.IsPlayer && p.JailUntil < Time); if (crew.Count == 0) { if (!People.Exists(p => p.Alive && p.Gang == g.Id && !p.IsPlayer)) { g.Broken = true; } continue; } g.Heat = Math.Max(0, g.Heat - 0.01f);
            if (hour == 12 && crew.Count < 9 && R.Chance(0.22f)) Recruit(g); if (Day < g.NextJobDay || hour is not (9 or 14 or 20)) continue; var ready = crew.FindAll(p => p.Health > 60 && p.Food > 0.2f && p.Rest > 0.2f && Goods.IsGun(p.Weapon)); if (ready.Count < 2) continue; g.NextJobDay = Day + R.I(4, 9); var n = Math.Min(ready.Count, R.I(2, 5)); ready = ready.OrderBy(_ => R.F()).Take(n).ToList(); var boss = P(g.Leader); if (boss != null && ready.Contains(boss) && R.Chance(0.5f) && ready.Count > 2) ready.Remove(boss);
            var roll = R.F(); var hd = B(g.Hideout);
            if (hour == 20 && roll < 0.45f) { Building mark = null; foreach (var b in Buildings) if (b.Biz != null && OpenNow(b) && b.Biz.Till > 4000 && b.Kind is BKind.Saloon or BKind.Store or BKind.Hotel or BKind.Bank && Vector2.Distance(b.Center, hd.Center) < 900 && (mark == null || b.Biz.Till * R.F(0.5f, 1) > mark.Biz.Till * R.F(0.5f, 1))) mark = b; if (mark == null) continue; foreach (var p in ready) Do(p, $"riding on {T(mark.Town)?.Name}", In(mark.Id, Spot.Customer), p == ready[0] ? new PlanStep(Step.RobShop) { A = mark.Id } : Wait(9, Pose.Aim), In(hd.Id, Spot.Stand, -1, true), Wait(60, Pose.Sit)); g.Heat += 0.5f; continue; }
            if (hour == 14 && roll < 0.3f) { Building mark = null; foreach (var b in Buildings) if (b.Biz != null && OpenNow(b) && b.Kind is BKind.Saloon or BKind.Store or BKind.Bakery or BKind.Livery && Vector2.Distance(b.Center, hd.Center) < 700 && R.Chance(0.4f)) { mark = b; break; } if (mark != null) { foreach (var p in ready.Take(2)) Do(p, "collecting protection", In(mark.Id, Spot.Customer), p == ready[0] ? new PlanStep(Step.Extort) { A = mark.Id } : Wait(8), In(hd.Id, Spot.Stand), Wait(30, Pose.Sit)); continue; } }
            // otherwise wait by the busiest road nearby for somebody worth stopping
            Road best = null; foreach (var r in Roads) { var m = r.P(r.N / 2); if (Vector2.Distance(m, hd.Center) < 560 && (best == null || r.Trips + Lure(r) > best.Trips + Lure(best))) best = r; } if (best == null) continue; var at = best.P(best.N / 2 + R.I(-6, 7)); foreach (var p in ready) { if (!Packed(p, hd)) continue; var q = at + new Vector2(R.F(-9, 9), R.F(-9, 9)); Do(p, "lying in ambush", Go(q), new PlanStep(Step.Wait) { Dur = 230, Pose = Pose.Crouch, Text = "ambush" }, In(hd.Id, Spot.Stand), Wait(30, Pose.Sit)); }
        }
        // springing an ambush
        foreach (var p in People)
        {
            if (!p.Alive || p.Gang < 0 || p.Plan.Count == 0 || p.Plan[0].Text != "ambush") continue; p.Plan[0].C = 1;
        }
    }

    /// <summary>Checked often while a gang is lying in wait.</summary>
    void TryAmbush(Person p)
    {
        if (p.Gang < 0 || p.Plan.Count == 0 || p.Plan[0].Text != "ambush") return; foreach (var q in PeopleNear(p.X, p.Y, 26)) { if (!q.Alive || q.Gang == p.Gang || q.In >= 0 || !q.Adult(Day) || q.Surrender > 0 || q.IsPlayer && MeOf(q).Masked && q.LikeOf(p.Id) > 0) continue; if (q.Money < 150 && q.Driving < 0 || StageOf(q) is { } rolling && (!rolling.Out || rolling.Driver != q.Id)) continue; var mates = 0; foreach (var m in PeopleNear(p.X, p.Y, 22)) if (m.Gang == p.Gang && m.Alive) { mates++; if (m != p && !m.IsPlayer && m.Plan.Count > 0 && m.Plan[0].Text == "ambush") { m.Plan[0].Dur = m.Plan[0].T + 12; m.Drawn = true; } } p.Plan[0].Dur = p.Plan[0].T + 1; p.Plan.Insert(0, new PlanStep(Step.Rob) { A = q.Id }); p.Doing = $"robbing {q.Name}"; return; }
    }

    void Recruit(Gang g) { foreach (var p in People) if (p.Alive && (B(g.Hideout) is not { } den || Local(den.Center, p.Pos)) && !p.IsPlayer && p.Gang < 0 && p.Job < 0 && p.Adult(Day) && p.Age(Day) < 50 && p.Honest < 0.42f && p.DaysJobless > 5 && p.Money < 2500) { JoinGang(p, g); return; } }
    public void JoinGang(Person p, Gang g) { if (p.Job >= 0) Quit(p); p.Gang = g.Id; if (!p.IsPlayer) { if (B(p.Home) is { } h) h.Folk.Remove(p.Id); p.Home = g.Hideout; B(g.Hideout).Folk.Add(p.Id); p.Plan.Clear(); var hd = B(g.Hideout); if (p.Weapon == G.Count) foreach (var w in Goods.Guns) if (hd.Stock[(int)w] > 0) { Move(hd.Stock, p.Inv, w, 1); p.Weapon = w; break; } } Happen(Ev.Gang, $"{p.Name} has thrown in with {g.Name}.", 0.3f, p.X, p.Y, p.Id); }
}
