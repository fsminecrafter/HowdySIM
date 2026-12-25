using System.Numerics;
using HowdySim.Sim;

/// <summary>Banks and what can happen to them: "bank plan|cow|run|vault|blast|mask|night|day", each with an optional save file.</summary>
static class BankTest
{
    static int _bad; static void Say(bool ok, string s) { Console.WriteLine((ok ? "  ok   " : "  BAD  ") + s); if (!ok) _bad++; }
    static World New(string file) => file != null && File.Exists(file) ? World.Unpack(File.ReadAllBytes(file)) : World.Create(1899, "Cole", "Harlan", false);
    static void Books(World w) { var off = 0; var sum = w.TotalGoods(); for (var g = 0; g < Goods.N; g++) if (sum[g] != w.Ledger.Expected(g)) off++; Say(off == 0 && w.TotalMoney() == w.Ledger.ExpectedMoney, $"the books balance ({off} goods off, money off by {w.TotalMoney() - w.Ledger.ExpectedMoney})"); }
    static void Stand(World w, Building b, float u, float v) { var at = b.ToWorld(u, v); var p = w.Player; p.X = p.LastX = at.X; p.Y = p.LastY = at.Y; p.In = b.Id; p.Level = 0; w.Vel = default; }
    static void Out(World w, Building b, float far) { var d = b.DoorOut + (b.DoorOut - b.DoorIn) * far; var p = w.Player; p.In = -1; p.X = p.LastX = d.X; p.Y = p.LastY = d.Y; }
    static void Aim(World w, Person q) { w.Ctl.Aim = q != null; if (q != null) w.Ctl.AimDir = MathF.Atan2(q.Y - w.Player.Y, q.X - w.Player.X); }
    static void Go(World w, float minutes, Func<bool> until = null) { w.Live = false; for (var i = 0; i < minutes * 10 && until?.Invoke() != true; i++) { w.Player.Food = w.Player.Rest = w.Player.Warm = 1; w.Player.Health = 100; w.Player.Bleed = 0; w.Tick(); w.Fx.Clear(); } }

    /// <summary>Waits for the bank to be open and staffed, arms the player and stands them in the lobby.</summary>
    static (World w, Building b, Person guard, Person clerk) Lobby(string file, bool guard, bool mask = false)
    {
        var w = New(file); var b = w.Buildings.First(x => x.Kind == BKind.Bank && x.Done && x.Biz is { Closed: false }); Go(w, 3000, () => w.Hour is > 10.5f and < 14 && b.Biz.Slots.Exists(s => s.Trade == Trade.Banker && w.P(s.Worker) is { } q && q.In == b.Id)); var p = w.Player; p.Weapon = G.Revolver; p.Inv[(int)G.Revolver]++; p.Inv[(int)G.Ammo] += 60; w.Settled(); p.Loaded = 6; p.Drawn = true;
        Out(w, b, 6); if (mask) { w.Me.InOnIt.Clear(); w.Me.Masked = true; } foreach (var q in w.People.Where(q => q.Alive && q.In == b.Id && w.SlotOf(q)?.Trade == Trade.Lawman).ToList()) if (!guard) { q.In = -1; q.X = b.Front.X + 60; q.Plan.Clear(); q.JailUntil = w.Time + 9999; }
        Stand(w, b, 5, 1.2f); return (w, b, w.People.Find(q => q.Alive && q.In == b.Id && w.SlotOf(q)?.Trade == Trade.Lawman), w.People.Find(q => q.Alive && q.In == b.Id && w.SlotOf(q)?.Trade == Trade.Banker));
    }
    static Held H(World w, Person q) => w.Me.Raid?.Folk.Find(h => h.Id == q.Id);

    public static int Run(string what, string file)
    {
        switch (what)
        {
            case "plan":
                {
                    var w = New(file); foreach (var b in w.Buildings.Where(b => b.Kind == BKind.Bank && b.Done))
                    {
                        var pl = w.PlanOf(b); bool Way(Vector2 a, Vector2 to) { var l = pl.Walk(0, a, to); return l.Count > 0 && Vector2.Distance(l.Count > 1 ? l[^2] : l[^1], to) < 1.4f; /* the last step is always the goal itself, the one before it is how near anybody can get */ } var lobby = new Vector2(5, 1.2f); foreach (var s in pl.Spots) if (!Way(lobby, new(s.U, s.V))) Say(false, $"nobody can get to the {s.Kind} at {s.U:0.0},{s.V:0.0}"); Say(Way(lobby, new(6.5f, 6.7f)), "the gate can be walked up to"); Say(!Way(lobby, new(6.5f, 9)), "and it keeps people out");
                        Say(!Shell.Windows(b).Any(x => { var q = Shell.On(b, x.Side, x.A, 0); return q.X > 3.7f && q.Y > 7.4f; }), "no window looks into the strongroom"); w.StrongOf(b).Gate = true; b.Plan = null; pl = w.PlanOf(b); Say(Way(lobby, new(6.8f, 9)), "open, it lets them in"); Say(w.DrawerOf(b) + w.VaultOf(b) == b.Biz.Till && w.VaultOf(b) > w.DrawerOf(b), $"{Goods.Money(w.DrawerOf(b))} in the drawers, {Goods.Money(w.VaultOf(b))} in the vault"); break;
                    }
                    break;
                }
            case "cow":
                {
                    var (w, b, _, clerk) = Lobby(file, false); Aim(w, clerk); Go(w, 1); Say(w.Me.Raid != null, "pointing a gun at the clerk is a robbery"); if (w.Me.Raid == null) break; Say(clerk.Pose == Pose.HandsUp, "the clerk's hands are up"); Say(w.Player.Bounty == 0, "nobody outside knows yet"); Go(w, 40, () => w.GateOpen(b)); Say(w.GateOpen(b), $"the clerk opened the strongroom after {w.Time - w.Me.Raid.Began:0} s"); Say(w.Me.Raid.Clerk == clerk.Id, "it was the clerk who did it");
                    Aim(w, clerk); Go(w, 1); Aim(w, null); var t0 = w.Time; var h = H(w, clerk); Say(h.T < World.Calm, "calm at first"); Go(w, 200, () => h.T >= World.Calm); var y = w.Time - t0; Go(w, 200, () => h.T >= World.Restless); var r = w.Time - t0; Say(Math.Abs(y - 80) < 3 && Math.Abs(r - 140) < 4, $"restless after {y:0} s, off after {r:0} s"); Go(w, 1); Say(clerk.Doing.Contains("law"), $"and then: {clerk.Doing}"); Aim(w, clerk); Go(w, 0.6f); Say(h.T < 1 && clerk.Surrender > 0, "a gun on them again stops them"); Books(w); break;
                }
            case "run":
                {
                    var (w, b, _, clerk) = Lobby(file, false); Aim(w, clerk); Go(w, 1); Aim(w, null); Go(w, 420, () => w.Me.Raid?.Told != false); Say(w.Me.Raid?.Told == true, "left alone, somebody tells the law"); Say(w.Player.Bounty >= 8000, $"there is a price: {Goods.Money(w.Player.Bounty)}"); Go(w, 90, () => w.Heat >= 2 || w.People.Any(q => q.Alive && q.Plan.Count > 0 && q.Plan[0] is { K: Step.Arrest, A: 0 })); Say(w.People.Any(q => q.Alive && q.Plan.Count > 0 && q.Plan[0] is { K: Step.Arrest or Step.Attack, A: 0 }), "and badges come running"); Out(w, b, 40); Go(w, 3); Say(w.Me.Raid == null, "outside, the robbery is over"); Books(w); break;
                }
            case "vault":
                {
                    var (w, b, _, clerk) = Lobby(file, false); Aim(w, clerk); Go(w, 1); Go(w, 40, () => w.GateOpen(b)); Stand(w, b, 6.85f, 8.9f); Aim(w, null); Go(w, 0.2f); var o = w.Options(); Say(o.Exists(x => x.Act == Act.Dial), "the dial is offered: " + string.Join(", ", o.Select(x => x.Label))); var v = w.StrongOf(b); v.At = v.Combo[0] + 9; Say(!w.TryDial(b) && v.Got == 0, "a wrong number drops nothing"); var best = 0f; var at = 0; for (var i = 0; i < 100; i++) { v.At = i; var f = w.Feel(b); if (f > best) { best = f; at = i; } } Say(at == v.Combo[0], "the loudest place on the dial is the right one");
                    v.At = v.Combo[0]; Say(w.TryDial(b) && v.Got == 1, "the first bolt drops"); Stand(w, b, 5, 2); Go(w, 5); w = World.Unpack(w.Pack()); b = w.Buildings[b.Id]; v = w.StrongOf(b); Say(v.Got == 1 && w.Me.Raid != null, "walking off and saving keeps the place"); for (var i = 1; i < 3; i++) { v.At = v.Combo[i]; w.TryDial(b); } Say(v.Open, "three bolts and it is open"); Stand(w, b, 6.85f, 8.9f); var had = w.Player.Money; var all = w.VaultOf(b); o = w.Options(); var e = o.Find(x => x.Act == Act.Empty); Say(e.Label != null, "and can be emptied"); w.Perform(e); Go(w, 7); var half = w.Player.Money - had; Say(half > all / 4 && half < all * 3 / 4, $"half way through, {Goods.Money(half)} of {Goods.Money(all)}"); Go(w, 9); Say(w.Player.Money - had == all, $"all {Goods.Money(all)} in the bag"); var took = w.Me.Raid?.Took ?? -1; Say(took == all, "and in the reckoning");
                    Out(w, b, 30); Go(w, 1); Say(w.Player.Bounty == 0, "out of the door, and nobody has told"); Go(w, 27); Say(w.Player.Bounty == 0, "nor after 28 seconds"); Go(w, 5); Say(w.Player.Bounty >= 8000 + all / 8, $"after half a minute the alarm is up: {Goods.Money(w.Player.Bounty)}"); Say(w.Events.Exists(x => x.Kind == Ev.ShopRobbery && x.Text.Contains(Goods.Money(all))), "the paper will have: " + w.Events.FindLast(x => x.Kind == Ev.ShopRobbery)?.Text); Books(w); break;
                }
            case "blast":
                {
                    var (w, b, _, clerk) = Lobby(file, false); Aim(w, clerk); Go(w, 1); Go(w, 40, () => w.GateOpen(b)); Aim(w, null); Stand(w, b, 2, 1.2f); var all = w.VaultOf(b); var s = w.PlanOf(b).Items.Find(f => f.Kind == Furn.Safe); var at = b.ToWorld(s.U, s.V - 0.9f); w.Explode(new(at.X, at.Y, b.Z + 1.2f), b.Id, 0, 1, 0); Go(w, 0.2f); Say(w.StrongOf(b).Open, "a stick against the door opens it"); var share = b.Loose / (double)all; Say(share is > 0.19 and < 0.51, $"{share:P0} of it is left, {Goods.Money(b.Loose)}"); Say(w.VaultOf(b) == 0, "and the vault is empty"); Say(w.Player.Bounty == 0 || w.Me.Raid?.Told == true, "the law has not heard by itself"); Books(w); Stand(w, b, 6.85f, 8.4f); Go(w, 0.3f); var o = w.Options().Find(x => x.Act == Act.Grab); Say(o.Label != null, $"{o.Label}"); if (o.Label != null) { w.Perform(o); Say(w.Me.Raid == null || w.Me.Raid.Took > 0, "it counts"); } Books(w); break;
                }
            case "mask":
                {
                    var (w, b, _, clerk) = Lobby(file, false, true); Aim(w, clerk); Go(w, 1); Go(w, 40, () => w.GateOpen(b)); Out(w, b, 30); Aim(w, null); w.Me.InOnIt.Clear(); Go(w, 34); Say(w.Me.Raid == null, "it is over"); Say(w.Player.Bounty == 0 && w.Me.MaskBounty >= 8000, $"they want a masked stranger ({Goods.Money(w.Me.MaskBounty)}) and not you ({Goods.Money(w.Player.Bounty)})"); break;
                }
            case "guard":
                {
                    int fought = 0, gave = 0; for (var i = 0; i < 1; i++) { var (w, b, guard, clerk) = Lobby(file, true); if (guard == null) { Say(true, "nobody was guarding the bank that day"); break; } Console.WriteLine($"    guard {guard.Name}, brave {guard.Brave:0.00}, {Vector2.Distance(guard.Pos, w.Player.Pos):0.0} m away, armed {guard.Weapon}"); Aim(w, guard); Go(w, 1.5f); if (guard.Plan.Count > 0 && guard.Plan[0].K == Step.Attack) fought++; else gave++; Go(w, 10); if (fought > 0) { Say(!w.GateOpen(b), "nobody opens anything while the guard is standing"); w.Hurt(guard, 500, 0, "was shot dead"); Go(w, 1); Say(w.Player.Bounty == 0, "the law does not know of it by itself"); } Aim(w, clerk); Go(w, 1); Go(w, 40, () => w.GateOpen(b)); Say(w.GateOpen(b), "with the guard out of it the gate is opened"); Books(w); }
                    Console.WriteLine($"    fought {fought}, gave up {gave}"); break;
                }
            case "night":
                {
                    var w = New(file); var b = w.Buildings.First(x => x.Kind == BKind.Bank && x.Done && x.Biz is { Closed: false }); Go(w, 3000, () => w.Hour is > 1 and < 3); Stand(w, b, 6.5f, 6.6f); Go(w, 0.2f); Say(!w.Options().Exists(x => x.Act == Act.Key), "no key, no way in"); w.Me.Keys.Add(b.Id); var o = w.Options().Find(x => x.Act == Act.Key); Say(o.Label != null, "with the key: " + o.Label); w.Perform(o); Say(w.GateOpen(b), "the gate is open"); var v = w.StrongOf(b); foreach (var c in v.Combo.ToList()) { v.At = c; w.TryDial(b); } Stand(w, b, 6.85f, 8.9f); Go(w, 0.2f); var all = w.VaultOf(b); w.Perform(w.Options().Find(x => x.Act == Act.Empty)); Go(w, 16); Say(b.Missed == all, $"{Goods.Money(all)} is gone, and nobody knows"); Out(w, b, 60); var n = w.Events.Count; Go(w, 480); Console.WriteLine($"    {w.Hour:0.0} h, {Cal.Weekday(w.Day)}, open {w.OpenNow(b)}, in the bank: {string.Join(", ", w.People.Where(q => q.Alive && q.In == b.Id).Select(q => q.Doing))}; workers: {string.Join(", ", b.Biz.Slots.Select(s => w.P(s.Worker)?.Doing ?? "nobody"))}"); Go(w, 480, () => b.Missed == 0); Say(b.Missed == 0, "in the morning: " + w.Events.Skip(n).LastOrDefault(e => e.Kind == Ev.Theft)?.Text); Go(w, 1440 * 4); Say(!w.StrongOf(b).Open || b.Biz.Till < 1500 || b.Biz.Closed, $"days later: vault {(w.StrongOf(b).Open ? "open" : "shut")}, till {Goods.Money(b.Biz.Till)}, closed {b.Biz.Closed}"); Books(w); break;
                }
            case "loan":
                {
                    var w = New(file); var b = w.Buildings.First(x => x.Kind == BKind.Bank && x.Done && x.Biz is { Closed: false }); Stand(w, b, 5, 2); Console.WriteLine("    " + w.Bank(2, 5000)); w.Bank(0, 2000); w.Me.LoanDue = w.Day + 1; Out(w, b, 60); Go(w, 1440 * 3); Say(w.Me.Bank == 0 && w.Me.Loan is > 0 and < 5000, $"savings went to it, {Goods.Money(w.Me.Loan)} is left"); Go(w, 1440 * 5); Say(w.Warrants.Exists(x => x.Who == 0), $"and then the bank went to law: {Goods.Money(w.Player.Bounty)}"); Books(w); break;
                }
        }
        Console.WriteLine(_bad == 0 ? "bank: fine" : $"bank: {_bad} wrong"); return _bad;
    }
}
