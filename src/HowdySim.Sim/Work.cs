using System.Numerics;

namespace HowdySim.Sim;

/// <summary>What each trade actually does with its day.</summary>
public sealed partial class World
{
    int WorkStep(Person p, PlanStep s)
    {
        var b = B(s.A); if (b?.Biz == null || b.Biz.Closed || p.Job != b.Id) return 1; var slot = SlotOf(p); if (slot == null) return 1;
        if ((Time > s.Until && b.Biz.Progress <= 0 || Time > s.Until + 20) && !(p.Rest > 0.05f && Minds(p, b, slot))) return ShutUp(p, b, s) ? 0 : 1; if ((p.Food < 0.26f || p.Rest < 0.06f) && !(p.Food > 0.08f && p.Rest > 0.03f && Minds(p, b, slot)) || p.Health < 35) return 1;
        if (Time >= p.NextThink)
        {
            p.NextThink = Time + R.F(6, 14); var duty = Duty(p, b, slot); if (duty != null) { p.Plan.InsertRange(0, duty); p.Path = null; return 0; }
        }
        if (b.Kind == BKind.LumberCamp && YardSpot(b, b.Biz.Slots.IndexOf(slot)) is { } yd) return YardWork(p, b, yd.at, yd.dir, yd.pose);
        var front = slot.Trade is Trade.Shopkeeper or Trade.Bartender or Trade.Hotelier or Trade.Banker or Trade.Teacher or Trade.Preacher or Trade.Mayor or Trade.Agent || slot.Trade == Trade.Lawman && b.Kind == BKind.Sheriff; var kind = slot.Trade == Trade.Entertainer ? Spot.Stage : slot.Trade == Trade.Lawman && b.Kind == BKind.Bank ? Spot.Stand : front ? Spot.Clerk : Spot.Work; var sp = PickSpot(b, kind, b.Biz.Slots.IndexOf(slot), p); var w = b.ToWorld(sp.U, sp.V);
        if (p.In != b.Id || p.Level != sp.Level || Vector2.DistanceSquared(p.Pos, w) > 0.35f) { var r = Travel(p, b.Id, sp.Level, w, false); return r < 0 ? -1 : 0; }
        p.Dir = b.DirOf(MathF.Cos(sp.Rot), MathF.Sin(sp.Rot)); p.Pose = sp.Pose; if (Tending(b) is { } tend) { p.Plan.Insert(0, tend); return 0; } if (!Fronted(b.Kind) && Dim) Light(b); Produce(b, p, Dt); if (p.Pose == Pose.Hammer && R.Chance(0.012f)) Emit(Fxk.Hammer, p.X, p.Y, 1);
        if (b.Spec.Recipes.Length > 0 && b.Biz.Progress <= 0 && p.Doing == "waiting on materials") p.Pose = Pose.Stand; if (slot.Trade == Trade.Entertainer) foreach (var q in PeopleNear(p.X, p.Y, 8)) if (q.In == p.In) q.Fun = Math.Min(1, q.Fun + Dt * 0.0015f);
        return 0;
    }

    /// <summary>Anything more pressing than standing at the bench. Returned steps run first, then work resumes.</summary>
    List<PlanStep> Duty(Person p, Building b, Slot slot)
    {
        if (Minds(p, b, slot)) return CounterDuty(p, b, slot);
        if (p.Food < 0.5f && Provision(p, b) is { } meal) return meal;
        var z = b.Biz; var alone = z.Slots.Count(s => P(s.Worker) is { Alive: true }) <= 1;
        // fetch what has been ordered from close by
        if (b.Kind != BKind.Livery && slot.Trade is not (Trade.Lawman or Trade.Mayor or Trade.Preacher or Trade.Teacher or Trade.Entertainer or Trade.Banker or Trade.Engineer))
            foreach (var h in Hauls) if (h.State == HaulState.Waiting && !h.Far && !h.Player && (h.To == b.Id || h.From == b.Id && Time - h.Made > 120 || slot.Trade == Trade.Carpenter && B(h.To).Site >= 0 && B(h.To).Town == b.Town) && Time - h.Made > (alone ? 45 : 12))
                { if (b.Kind is BKind.Store or BKind.Saloon && z.Slots.IndexOf(slot) == 0 && !alone) continue; h.State = HaulState.Taken; h.Carrier = p.Id; p.Doing = $"fetching {Goods.Name(h.Good).ToLowerInvariant()}"; return [.. HaulSteps(h)]; }
        if (slot.Trade is Trade.Farmer or Trade.Carpenter && Siesta(b)) { p.Doing = "waiting out the heat"; return [In(b.Id, Spot.Work), Wait(35, Pose.Sit)]; }
        switch (slot.Trade)
        {
            case Trade.Farmer: return FarmDuty(p, b);
            case Trade.Rancher: return RanchDuty(p, b);
            case Trade.Lumberjack: return FellDuty(p, b);
            case Trade.Teamster: return CrewOf(p) != null ? null : FreightDuty(p, b);
            case Trade.Hunter: return TrapDuty(p, b);
            case Trade.Carpenter: return BuildDuty(p, b);
            case Trade.Undertaker: return BuryDuty(p, b);
            case Trade.Lawman when b.Kind == BKind.Sheriff: return LawDuty(p, b);
            case Trade.Laborer when b.Kind == BKind.TownHall: return CivicDuty(p, b); case Trade.Laborer when b.Kind == BKind.Power: return LineDuty(p, b); case Trade.Engineer when b.Kind == BKind.Power && T(b.Town) is { Pulled: true } && Spins(b): p.Doing = "finding out why the lamps are dark"; return [new PlanStep(Step.Breaker) { A = b.Id }];
            case Trade.Doctor: return Attend(b);
            default: return null;
        }
    }

    // ------------------------------------------------------------------ farms

    static G GoodOf(Crop c) => c switch { Crop.Wheat => G.Wheat, Crop.Corn => G.Corn, Crop.Vegetables => G.Vegetables, Crop.Cotton => G.Cotton, _ => G.Hay };
    static int YieldOf(Crop c) => c switch { Crop.Wheat => 11, Crop.Corn => 11, Crop.Vegetables => 7, Crop.Cotton => 5, _ => 10 };
    /// <summary>A small field is hoed row by row and gives more to the acre than a big one, which is only plowed and left to God.</summary>
    static float Tilth(Field f) => Mx.Lerp(1, 0.64f, Mx.Smooth(117, 216, f.N));
    static float DaysToRipe(Crop c) => c switch { Crop.Wheat => 10, Crop.Corn => 11, Crop.Vegetables => 7, Crop.Cotton => 11, _ => 7 };

    void DayFarmsSteps()
    {
        var lost = new List<Field>(); var frosty = false; Later("day farms", () => { Sky.High = Sky.HighT; Sky.Low = Sky.LowT; Sky.HighT = Sky.LowT = Sky.Temp; });
        for (var k = 0; k < Fields.Count; k += 80) { var from = k; var last = k + 80 >= Fields.Count; Later("day farms", () => frosty |= DayFields(from, last ? int.MaxValue : from + 80, lost)); } Later("day farms", () => Losses(lost, frosty));
    }
    bool DayFields(int from, int to, List<Field> lost)
    {
        var m = Cal.Month(Day); var frosty = false;
        for (var k = from; k < Math.Min(to, Fields.Count); k++)
        {
            var f = Fields[k];
            var here = Clime(f.X0, f.Y0); float high = Sky.High + here, low = Sky.Low + here, mean = (high * 2 + low) / 3; var frost = low < -1.5f; var c = CIdx(f.X0 + f.NX, f.Y0 + f.NY); var wet = Math.Max(Moist[c], f.Water); f.Water *= 0.72f; var water = Mx.Smooth(0.07f, 0.3f, wet) * (1 - Mx.Smooth(0.85f, 1, wet) * 0.5f); var warm = Mx.Smooth(2, 13, mean) * (1 - Mx.Smooth(38, 46, high)); var ripe = 0; var sown = 0; var sick = 0f;
            for (var i = 0; i < f.N; i++)
            {
                if (f.State[i] != 1) continue; sown++; f.Growth[i] = Math.Min(1, f.Growth[i] + (0.35f + 0.75f * water) * warm / DaysToRipe(f.Crop) * (0.85f + Mx.Hash01(i, f.Id) * 0.3f));
                if (wet < 0.1f) f.Health[i] -= 0.055f; if (frost && f.Crop != Crop.Hay) f.Health[i] -= 0.14f; if (Sky.Storm > 0.6f) f.Health[i] -= R.F(0, 0.05f); if (wet > 0.15f && !frost) f.Health[i] = Math.Min(1, f.Health[i] + 0.02f); if (f.Health[i] <= 0.05f) { f.State[i] = 0; f.Growth[i] = 0; } if (f.Growth[i] >= 1) ripe++; sick += f.Health[i];
            }
            if (sown > f.N / 3 && sick / sown < 0.4f && Day - f.Blight > 8) { f.Blight = Day; Blighted(f); lost.Add(f); frosty |= frost; }
            if (sown == 0 && f.State.Contains((byte)0)) f.Crop = ChooseCrop(f, m);
        }
        return frosty;
    }
    void Losses(List<Field> lost, bool frosty)
    {
        var farms = lost.Select(f => f.Farm).Distinct().Count(); if (farms > 2) Happen(frosty ? Ev.Frost : Ev.Drought, $"{(frosty ? "A black frost has gone through" : "Want of rain is killing")} the fields of {farms} farms. {string.Join(" and ", lost.Select(f => f.Crop.ToString()).Distinct().OrderBy(x => x == "Wheat" ? 0 : 1).Take(2)) switch { var c => char.ToUpperInvariant(c[0]) + c[1..].ToLowerInvariant() }} will be dear.", 0.75f, lost[0].X0, lost[0].Y0, town: -1);
        else foreach (var f in lost.DistinctBy(f => f.Farm)) Happen(frosty ? Ev.Frost : Ev.Drought, $"The {f.Crop.ToString().ToLowerInvariant()} at {Buildings[f.Farm].Biz.Name} {(f.Crop == Crop.Vegetables ? "are" : "is")} {(frosty ? "blackened by frost" : "withering for want of rain")}.", 0.5f, f.X0, f.Y0, place: f.Farm, town: Buildings[f.Farm].Town);
    }

    Crop ChooseCrop(Field f, int month)
    {
        // plant what pays, allowing for what is already in the ground
        if (month is 10 or 11 or 0 or 1) return Crop.None; if (f.Want != Crop.None && !(month >= 8 && f.Want is Crop.Corn or Crop.Cotton)) return f.Want; var best = Crop.Wheat; var bs = float.MinValue;
        foreach (var c in new[] { Crop.Wheat, Crop.Corn, Crop.Vegetables, Crop.Cotton, Crop.Hay })
        {
            if (month >= 8 && c is Crop.Corn or Crop.Cotton) continue; var g = GoodOf(c); var b = Buildings[f.Farm]; var price = b.Biz.Mult[(int)g] * Goods.Of(g).Price * YieldOf(c) / DaysToRipe(c); var already = 0; foreach (var o in Fields) if (o.Crop == c && o != f) already++; var need = MathF.Max(1, Fields.Count * c switch { Crop.Wheat => 0.42f, Crop.Vegetables => 0.28f, Crop.Corn => 0.15f, Crop.Cotton => 0.10f, _ => 0.08f });
            var s = price * 0.12f + (need - already) / need * 8 + Math.Min(c == Crop.Hay ? 4 : 6, Unmet[(int)g] / 40f) + R.F(0, 0.8f); if (s > bs) { bs = s; best = c; }
        }
        return best;
    }

    /// <summary>In the worst of the day nobody digs or hammers in the open who can help it.</summary>
    public bool Siesta(Building b) => Hour is > 12 and < 16 && TempAt(b) > 36 && Sky.Cloud < 0.7f;

    List<PlanStep> FarmDuty(Person p, Building b)
    {
        if (Sky.Storm > 0.6f || TempAt(b) < -4) return null; if (HerdDuty(p, b) is { } herd) return herd; if (b.Biz.Slots.FindIndex(s => s.Worker == p.Id) % 2 == 1 && BreakDuty(p, b) is { } first) return first;
        // in a dry spell the rows are watered by hand, from the well or the nearest ditch
        foreach (var f in Fields) if (f.Farm == b.Id && f.Water < 0.2f && Moist[CIdx(f.X0 + f.NX, f.Y0 + f.NY)] < 0.13f && f.State.Contains((byte)1) && R.Chance(0.6f)) { p.Doing = "carrying water to the rows"; f.Water = Math.Min(0.32f, f.Water + 0.1f); return [Go(b.Front), Wait(3, Pose.Crouch), Go(f.PlotPos(R.I(f.N))), Wait(6, Pose.Crouch), Go(f.PlotPos(R.I(f.N))), Wait(6, Pose.Crouch)]; }
        foreach (var f in Fields)
        {
            if (f.Farm != b.Id || f.Crop == Crop.None) continue; var k = R.I(f.N); var plan = new List<PlanStep>();
            for (var t = 0; t < f.N && plan.Count < 6; t++) { var i = (k / f.NX * f.NX + t) % f.N; var ripe = f.State[i] == 1 && f.Growth[i] >= 1; var bare = f.State[i] == 0; if (!ripe && !bare) continue; if (Claimed(f.Id, i, p)) continue; if (bare && !CanSow(f, b)) continue; plan.Add(new PlanStep(Step.Plot) { A = f.Id, B = i }); }
            if (plan.Count == 0) continue; if (p.Carrying > 70) { plan.Clear(); } plan.Add(In(b.Id, Spot.Work)); plan.Add(new PlanStep(Step.Unload) { A = b.Id }); p.Doing = "working the fields"; return plan;
        }
        if (BreakDuty(p, b) is { } land) return land;
        if (Fields.Exists(f => f.Farm == b.Id && f.State.Contains((byte)1)) && R.Chance(0.4f)) { var f = Fields.First(x => x.Farm == b.Id); var q = f.PlotPos(R.I(f.N)); p.Doing = "hoeing the rows"; return [Go(q), Wait(25, Pose.Dig)]; }
        return null;
    }
    bool Claimed(int f, int i, Person me) { foreach (var q in People) if (q != me && q.Job == me.Job) foreach (var s in q.Plan) if (s.K == Step.Plot && s.A == f && s.B == i) return true; return false; }
    bool CanSow(Field f, Building b) { var m = Cal.Month(Day); if (m is 10 or 11 or 0 or 1 || TempAt(b) < 3) return false; return b.Stock[(int)GoodOf(f.Crop)] > 0 || f.Crop == Crop.Hay || b.Biz.Till > 40; }

    int PlotStep(Person p, PlanStep s)
    {
        var f = Fields[s.A]; if (B(f.Farm) is not { } b) return 1;
        var q = f.PlotPos(s.B); if (Vector2.Distance(p.Pos, q) > 1.1f) { var r = Reach(p, s, q, 1.1f); return r < 0 ? 1 : 0; } p.Pose = f.State[s.B] == 2 ? Pose.Dig : f.State[s.B] == 0 ? Pose.Sow : Pose.Reap; if (s.T < (f.State[s.B] == 2 ? 13 : 6.5f)) return 0; var good = GoodOf(f.Crop);
        if (f.State[s.B] == 2) { BreakSod(f, s.B, q); return 1; }
        if (f.State[s.B] == 1 && f.Growth[s.B] >= 1) { var n = Math.Max(1, (int)MathF.Round(YieldOf(f.Crop) * Tilth(f) * f.Health[s.B] * (0.75f + p.Skill[(int)Trade.Farmer] * 0.35f))); Make(p.Inv, good, n); f.State[s.B] = 0; f.Growth[s.B] = 0; b.Biz.Cost[(int)good] = Goods.Of(good).Price * 0.55f; }
        else if (f.State[s.B] == 0) { if (f.Crop != Crop.Hay && !Use(b.Stock, good, 1)) { if (b.Biz.Till < 5) return 1; b.Biz.Till -= 2; Ledger.MoneyOut += 2; } f.State[s.B] = 1; f.Growth[s.B] = 0.01f; f.Health[s.B] = 1; } // saved seed if there is any, otherwise seed by post from back East
        return 1;
    }

    static readonly G[] Haulable = [G.Wheat, G.Corn, G.Vegetables, G.Cotton, G.Hay, G.Log, G.Meat, G.Hide, G.Herbs, G.Wool, G.Milk, G.Eggs, G.Fish];
    int Unload(Person p, Building b, bool boards = false) { if (boards && b != null && p.Inv[(int)G.Plank] > 0) Move(p.Inv, b.Stock, G.Plank, p.Inv[(int)G.Plank]); if (b is { Kind: BKind.Hideout, Project: >= 0 }) foreach (var q in b.Spec.Cost) if (p.Inv[(int)q.Good] > 0) Move(p.Inv, b.Stock, q.Good, p.Inv[(int)q.Good]); if (b is { Kind: BKind.Hideout, Project: >= 0 }) foreach (var g in Goods.Food) if (p.Inv[(int)g] > 4) Move(p.Inv, b.Stock, g, p.Inv[(int)g] - 4); if (b is { Project: >= 0 } && p.Inv[(int)G.Stone] > 0) Move(p.Inv, b.Stock, G.Stone, p.Inv[(int)G.Stone]); if (b != null) foreach (var g in Haulable) if (p.Inv[(int)g] > 0) Move(p.Inv, b.Stock, g, p.Inv[(int)g]); return 1; }

    // ------------------------------------------------------------------ ranch, woods, traps

    List<PlanStep> RanchDuty(Person p, Building b)
    {
        int head = 0, grown = 0; var fed = 0f; Animal pick = null; foreach (var a in Animals) if (a is { Dead: false, Kind: Species.Cow } && a.OwnerBiz == b.Id) { head++; fed += a.Food; if (Day - a.BornDay >= 20) { grown++; if (pick == null || a.BornDay < pick.BornDay) pick = a; } }
        if (pick != null && Free(b, G.Meat) < TargetOut(G.Meat) && head > 27 && grown > 12 && R.Chance(0.4f) && CanWalk(b.DoorOut, pick.Pos)) { p.Doing = "butchering a steer"; return [new PlanStep(Step.Slaughter) { A = pick.Id }, In(b.Id, Spot.Work), new PlanStep(Step.Unload) { A = b.Id }]; }
        if (b.Stock[(int)G.Hay] > 5 && head > 0 && (Grass[CIdx(b.Center.X, b.Center.Y)] < 0.16f && fed / head < 0.75f && R.Chance(0.3f) || fed / head < 0.45f)) { p.Doing = "feeding the herd"; return [Go(b.Front), new PlanStep(Step.Feed)]; }
        foreach (var a in AnimalsNear(b.Center.X, b.Center.Y, 220)) if (a.OwnerBiz == b.Id && a.Dead && a.MeatLeft > 4) { p.Doing = "dressing a carcass"; return [new PlanStep(Step.Slaughter) { A = a.Id }, In(b.Id, Spot.Work), new PlanStep(Step.Unload) { A = b.Id }]; }
        var asks = 1; foreach (var a in AnimalsNear(b.Center.X, b.Center.Y, 160)) if (a.Kind is Species.Wolf or Species.Coyote && !a.Dead && Goods.IsGun(p.Weapon) && Rounds(p) > 3 && CanWalk(b.DoorOut, a.Pos, ref asks)) { p.Doing = "driving off wolves"; return [new PlanStep(Step.Hunt) { A = a.Id, C = 1 }]; }
        if (R.Chance(0.5f)) { p.Doing = "riding the range"; var q = b.Front; for (var i = 0; i < 6; i++) { q = b.Front + new Vector2(R.F(-70, 70), R.F(-70, 70)); if (InMap((int)q.X, (int)q.Y) && Cost(Idx(q.X, q.Y), false) >= 0 && !Parted(b.Front, q)) break; } return [Go(q), Wait(20)]; } return null;
    }

    List<PlanStep> TrapDuty(Person p, Building b)
    {
        var asks = 1;
        if (b.Stock[(int)G.Herbs] < TargetOut(G.Herbs) && Cal.Month(Day) is >= 2 and <= 10 && R.Chance(0.45f))
            for (var k = 0; k < 12; k++) { var q = b.Center + new Vector2(R.F(-120, 120), R.F(-120, 120)); if (!InMap((int)q.X, (int)q.Y) || Cost(Idx(q.X, q.Y), false) < 0 || Grass[CIdx(q.X, q.Y)] < 0.3f || !CanWalk(b.DoorOut, q, ref asks)) continue; p.Doing = "gathering herbs"; return [new PlanStep(Step.Forage) { X = q.X, Y = q.Y }, new PlanStep(Step.Forage) { X = q.X + R.F(-6, 6), Y = q.Y + R.F(-6, 6) }, In(b.Id, Spot.Work), new PlanStep(Step.Unload) { A = b.Id }]; }
        if (Free(b, G.Meat) > TargetOut(G.Meat) || !Goods.IsGun(p.Weapon) || Rounds(p) < 4) { if (Goods.IsGun(p.Weapon) && Rounds(p) < 4 && p.Money > 100) BuyAmmo(p, b.Town); return FishDuty(p, b); }
        Animal best = null; var bd = 260f; var deer = Deer;
        foreach (var a in AnimalsNear(b.Center.X, b.Center.Y, 260)) { if (a.Dead && a.MeatLeft <= 0 || a.OwnerBiz >= 0 || a.Owner >= 0 || a.Kind is not (Species.Deer or Species.Rabbit or Species.Bison or Species.Coyote or Species.Wolf)) continue; if (a.Kind == Species.Deer && deer < 30) continue; var d = Vector2.Distance(a.Pos, p.Pos) * (a.Kind == Species.Deer ? 0.6f : a.Kind == Species.Bison ? 0.8f : 1); if (d < bd && CanWalk(b.DoorOut, a.Pos, ref asks)) { bd = d; best = a; } }
        if ((best == null || best.Kind != Species.Deer) && deer >= 30 && Hour < 12)
        {
            // nothing near the lodge: follow the tracks, and be gone most of the day for it
            Animal far = null; var fd = 620f; foreach (var a in Animals) if (a is { Dead: false, Kind: Species.Deer } && Vector2.Distance(a.Pos, b.Center) is var d && d > 120 && d < fd && TownAt(a.X, a.Y) == null && CanWalk(b.DoorOut, a.Pos, ref asks)) { fd = d; far = a; }
            if (far != null) { p.Doing = "following deer tracks"; var q = far.Pos + Vector2.Normalize(p.Pos - far.Pos) * 45; return [Go(q), new PlanStep(Step.Hunt) { A = far.Id }, In(b.Id, Spot.Work), new PlanStep(Step.Unload) { A = b.Id }]; }
        }
        if (best == null) return FishDuty(p, b); p.Doing = $"hunting {best.Kind.ToString().ToLowerInvariant()}"; return [new PlanStep(Step.Hunt) { A = best.Id }, In(b.Id, Spot.Work), new PlanStep(Step.Unload) { A = b.Id }];
    }
    void BuyAmmo(Person p, int town) { if (Armoury.Gun(p.Weapon) is not { } a) return; foreach (var g in a.Takes) foreach (var b in Buildings) if (b.Town == town && b.Biz != null && OpenNow(b) && Stocks(b, g) && Free(b, g) > 10) { Sell(b, p, g, 20); return; } }

    int HuntAnimal(Person p, PlanStep s)
    {
        var a = An(s.A); if (a == null || s.T > 160) { p.Drawn = false; return 1; } var d = Vector2.Distance(p.Pos, a.Pos);
        if (a.Dead) { p.Drawn = false; if (a.MeatLeft <= 0 || s.C == 1) return 1; if (d > 1.8f) { var r = Travel(p, -1, 0, a.Pos, false); return r < 0 ? 1 : 0; } p.Pose = Pose.Crouch; if (++s.B < 14 / Dt) return 0; Bagged(a); Make(p.Inv, G.Meat, a.MeatLeft); Make(p.Inv, G.Hide, a.HideLeft); Boned(a); return 1; }
        var range = p.Weapon == G.Carbine ? 40f : Goods.IsRifle(p.Weapon) ? 46f : p.Weapon == G.Sawn ? 11f : Goods.IsScatter(p.Weapon) ? 15f : p.Weapon == G.Derringer ? 11f : p.Weapon == G.Snub ? 17f : 22f; if (d > range || !Clear(p.X, p.Y, a.X, a.Y, Blk.Wall | Blk.Thing)) { if (d > 300) return 1; var r = Travel(p, -1, 0, a.Pos, d > range * 2); return r < 0 ? 1 : 0; }
        p.Drawn = true; p.Pose = Pose.Aim; p.Dir = MathF.Atan2(a.Y - p.Y, a.X - p.X); if (p.Cooldown <= 0 && p.PoseT > 1) { if (Rounds(p) <= 0) return 1; Shoot(p, p.Dir + R.Gauss() * (0.09f - p.Skill[(int)Trade.Outlaw] * 0.05f)); } return 0;
    }

    // ------------------------------------------------------------------ freight

    List<PlanStep> FreightDuty(Person p, Building b)
    {
        Vehicle w = null; var wd = float.MaxValue; foreach (var v in Vehicles) if (v.Biz == b.Id && v.Kind == VehicleKind.Wagon && v.Driver < 0 && !v.Gone && Vector2.Distance(new(v.X, v.Y), p.Pos) is var vd && vd < wd && !People.Exists(q => q != p && q.Alive && q.Plan.Exists(x => x.K == Step.TakeWagon && x.A == v.Id))) { w = v; wd = vd; }
        if (w == null) return null; if (R.Chance(0.4f) && CartDuty(p, b, w) is { } cart) return cart; Haul first = null; var bs = float.MinValue;
        foreach (var h in Hauls) { if (h.State != HaulState.Waiting || !h.Far || h.Player || !Local(B(h.From).Center, b.Center)) continue; var s = (float)(Time - h.Made) * 0.02f + h.Fee * 0.05f - Vector2.Distance(B(h.From).Center, b.Center) * 0.06f; s += Urgent(h) * 15; if (h.Good == G.Coal) s += 12; else if (h.Good is G.Flour or G.Wheat || Goods.Of(h.Good).Meals > 0) s += B(h.To) is { Kind: BKind.Store or BKind.Bakery } q && MealOf(q) == G.Count ? 60 : 26; if (s > bs) { bs = s; first = h; } }
        if (first == null) return CartDuty(p, b, w); Building fb = B(first.From), tb = B(first.To); var load = new List<Haul> { first }; float kg = first.Qty * Goods.Of(first.Good).Weight;
        foreach (var h in Hauls) { if (h == first || h.State != HaulState.Waiting || !h.Far || h.Player || load.Count >= 6) continue; var kw = h.Qty * Goods.Of(h.Good).Weight; if (kg + kw > 1400) continue; if (Vector2.Distance(B(h.From).Center, fb.Center) < 170 && Vector2.Distance(B(h.To).Center, tb.Center) < 170) { load.Add(h); kg += kw; } }
        var road = wd / 2 + (Vector2.Distance(new(w.X, w.Y), fb.Center) + Vector2.Distance(fb.Center, tb.Center) + Vector2.Distance(tb.Center, b.Center)) / 2.2f; var full = Math.Min(12, (int)(road / 1440 * 2.2f + 1.1f)); var need = full - Meals(p.Inv); // minutes on the way, and the meals that takes
        if (need > 0 && R.Chance(need > 2 ? 0.94f : 0.8f) && (T(p.Town) is { } mine && FoodShop(p, mine) is { } near && Vector2.Distance(near.Center, p.Pos) < 500 ? near : need > 2 ? FarShop(p, 900) : null) is { } sh)
        {
            var bill = Ask(sh, MealOf(sh)) * need; if (p.Money < bill && b.Biz.Till > bill * 3) { b.Biz.Till -= bill; p.Money += bill; } // road money from the yard
            if (p.Money > 30) { p.Doing = "packing food for the road"; return [In(sh.Id, Spot.Customer), new PlanStep(Step.Buy) { A = sh.Id, B = (int)MealOf(sh), C = need }]; }
        }
        if (full > 2 && Meals(p.Inv) == 0) return CartDuty(p, b, w); // nobody sets out for two days on an empty bag
        var plan = new List<PlanStep> { new(Step.TakeWagon) { A = w.Id } }; foreach (var h in load) { h.State = HaulState.Taken; h.Carrier = p.Id; plan.Add(Go(YardOf(B(h.From)))); plan.Add(new(Step.TakeCargo) { A = h.Id, B = w.Id, Dur = 9 }); }
        foreach (var h in load) { plan.Add(Go(YardOf(B(h.To)))); plan.Add(new(Step.GiveCargo) { A = h.Id, B = w.Id, Dur = 9 }); } plan.Add(Go(b.Front + new Vector2((w.Id % 4 - 1.5f) * 3.5f * (b.Facing % 2 == 0 ? 1 : 0), (w.Id % 4 - 1.5f) * 3.5f * (b.Facing % 2 == 1 ? 1 : 0)))); plan.Add(new(Step.LeaveWagon));
        p.Doing = $"hauling {Goods.Name(first.Good).ToLowerInvariant()} from {fb.Biz?.Name} to {NameOf(tb)}"; return plan;
    }
    Vector2 YardOf(Building b) => b.Front;

    // ------------------------------------------------------------------ builders, undertakers, town hands

    List<PlanStep> BuildDuty(Person p, Building b)
    {
        foreach (var pr in Projects) { if (pr.Done || pr.Player && pr.Budget <= 0 || pr.Town != b.Town && (pr.Town >= 0 && Find(pr.Town, BKind.Carpenter) != null)) continue; var site = B(pr.Building); if (pr.Short(site.Stock, 0.02f)) continue; if (Vector2.Distance(site.Center, b.Center) > 1300) continue; p.Doing = pr.Why == "down" ? $"taking down a {site.Spec.Name.ToLowerInvariant()}" : $"raising {NameOf(site)}"; return [Go(site.Front), new PlanStep(Step.Build) { A = pr.Id, Until = Time + 170 }]; }
        for (var i = 0; i < _signJobs.Count; i++) if (_signJobs[i].town == b.Town || Find(_signJobs[i].town, BKind.Carpenter) == null && T(_signJobs[i].town) is { } q0 && Local(new(q0.CX, q0.CY), b.Center)) { var t = T(_signJobs[i].town); if (b.Stock[(int)G.Plank] < 2 || t.Treasury < 60) break; Use(b.Stock, G.Plank, 2); t.Treasury -= 60; Earn(b, 60); var r = _signJobs[i].road; _signJobs.RemoveAt(i); p.Doing = "putting up a signpost"; return [new PlanStep(Step.PutSign) { A = r }]; }
        return null;
    }

    List<PlanStep> BuryDuty(Person p, Building b)
    {
        foreach (var d in People)
        {
            if (!d.Dead || d.Buried || d.Gone || Vector2.Distance(d.Pos, b.Center) is var off && (off > Afield || d.Town != b.Town && off > 260 || off > 300 && Day - d.DiedDay < 2 && !Favors.Exists(e => e.Kind == Want.Missing && e.About == d.Id && e.Found) /* nobody knows yet */) || People.Exists(q => q != p && q.Alive && q.Plan.Exists(s => s.K == Step.Collect && s.A == d.Id))) continue;
            if (b.Stock[(int)G.Coffin] < 1) { if (Day - d.DiedDay < 2) continue; } p.Doing = $"seeing to the remains of {d.Name}"; return [new PlanStep(Step.Collect) { A = d.Id }, Go(new(T(b.Town).CemX, T(b.Town).CemY)), new PlanStep(Step.Bury) { A = d.Id }];
        }
        return null;
    }

    /// <summary>How far from the yard an undertaker goes for somebody.</summary>
    const float Afield = 1100;
    /// <summary>Whoever dies too far out for an undertaker is buried where they lie, by somebody who lives near or comes past.</summary>
    void Found(Person d)
    {
        if (d.In >= 0 || Day <= d.DiedDay && R.Chance(0.5f)) return; foreach (var b in Buildings) if (b.Kind == BKind.Undertaker && b.Biz is { Closed: false } && Vector2.DistanceSquared(b.Center, d.Pos) < Afield * Afield) return;
        Person who = null; var bd = float.MaxValue; foreach (var q in PeopleNear(d.X, d.Y, Day - d.DiedDay > 1 ? 900 : 90))
        {
            if (!q.Alive || q.IsPlayer || !q.Adult(Day) || q.Gang >= 0 || q.FoeUntil > Time || q.JailUntil > Time || q.Captor >= 0 || q.Health < 60 || q.Rest < 0.2f || q.Food < 0.3f || q.Riding >= 0 || q.Pose == Pose.Sleep || Hired(q)) continue; if (q.Plan.Exists(s => s.K == Step.Collect && s.A == d.Id)) return;
            var l = Vector2.Distance(q.Pos, d.Pos); if (l < bd && CanWalk(q.Pos, d.Pos)) { bd = l; who = q; }
        }
        if (who == null) return; AbortHauls(who); var v = who.Driving; who.Plan.Clear(); who.Path = null; Do(who, $"burying {d.Name} beside the way", new PlanStep(Step.Collect) { A = d.Id }, new PlanStep(Step.Bury) { A = d.Id, B = 1 }); if (v >= 0) who.Plan.Add(new(Step.TakeWagon) { A = v });
    }
    /// <summary>A lone grave, a few steps off the road.</summary>
    void Wayside(Person d)
    {
        var at = d.Pos; for (var k = 0; k < 40; k++) { var a = k * 2.39996f; var r = 1.5f + k * 0.2f; var q = d.Pos + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r; int x = (int)q.X, y = (int)q.Y; if (!AreaFree(x - 1, y - 1, 3, 3) || Wear[World.Idx(q.X, q.Y)] > 60) continue; at = q; break; }
        d.Buried = true; Graves.Add(new Grave { X = at.X, Y = at.Y, Person = d.Id, Town = NearestTown(at.X, at.Y, out _).Id, Epitaph = Namer.Epitaph(R, d, this) });
    }

    int BuryStep(Person p, PlanStep s)
    {
        var d = P(s.A); if (d == null) return 1; p.Pose = Pose.Dig; if (s.T < 30) return 0; var t = T(p.Town); var b = s.B == 1 ? null : B(p.Job); var boxed = b != null && Use(b.Stock, G.Coffin, 1); if (boxed) { var fee = Math.Min(d.Money, Ask(b, G.Coffin) + 100); d.Money -= fee; Earn(b, fee); }
        if (s.B == 1) Wayside(d); else PlaceGrave(d, t); // what the dead carried goes to the family, or to the town if there is none
        Person heir = null; foreach (var id in new[] { d.Spouse }.Concat(d.Kids)) if (P(id) is { Alive: true } k) { heir = k; break; } if (heir != null) heir.Money += d.Money; else t.Treasury += d.Money; d.Money = 0; for (var i = 0; i < Goods.N; i++) if (d.Inv[i] > 0) Move(d.Inv, heir?.Inv ?? b?.Stock ?? p.Inv, (G)i, d.Inv[i]);
        if (s.B == 1) { Happen(Ev.Funeral, $"{p.Name} buried {d.Name} {Where(d)}, where {(d.Female ? "she" : "he")} had been found.", 0.12f, d.X, d.Y, d.Id, p.Id, town: t.Id); return 1; } Happen(Ev.Funeral, $"{d.Name} was laid to rest at {t.Name}{(boxed ? "" : ", without so much as a coffin")}.", 0.15f, t.CemX, t.CemY, d.Id, town: t.Id); return 1;
    }
    public void PlaceGrave(Person d, Town t) { var n = t.Graves++; d.Buried = true; Graves.Add(new Grave { X = t.CemX + (n % 7 - 3) * 2.2f, Y = t.CemY + (n / 7) * 3.2f - 5, Person = d.Id, Town = t.Id, Epitaph = Namer.Epitaph(R, d, this) }); }

    List<PlanStep> CivicDuty(Person p, Building b)
    {
        var t = T(b.Town); if (t == null) return null; if (Lamplight(p, b, t) is { } round) return [round]; if (Sky.Rain > 0.5f) return null; if (TipDuty(p, t) is { } tip) return tip; if (LampJob(t) is { } j && b.Stock[(int)(j.electric ? G.StreetLamp : G.GasLamp)] > 0 && !People.Exists(q => q.Plan.Exists(s => s.K == Step.Lamp) && q.Town == t.Id)) { p.Doing = j.i >= 0 && j.electric && Gas(t, j.i) ? "changing a gas lamp for an electric one" : "putting up a street lamp"; return [new PlanStep(Step.Lamp) { X = j.at.X, Y = j.at.Y, A = j.i, B = j.electric ? 1 : 0 }, In(b.Id, Spot.Work)]; }
        if (b.Stock[(int)G.CutStone] >= 4 && StreetToPave(t) != null) { p.Doing = "laying paving stones"; return [new PlanStep(Step.Pave)]; } return RoadDuty(p, b);
    }
}
