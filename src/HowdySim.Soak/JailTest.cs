using System.Diagnostics;
using System.Numerics;
using HowdySim.Party;
using HowdySim.Sim;

/// <summary>One of the party behind bars, and what the others can do about it. usage: soak party jail [how=bail|keys|blast|time]</summary>
static partial class PartyTest
{
    static void Jail(string file, string only)
    {
        bool On(string how) => only == "" || only == how; if (On("bail")) JailBail(file); if (On("keys")) JailKeys(file); if (On("blast")) JailBlast(file); if (On("time")) JailTime(file);
    }
    static (Stage s, Beside a, Person host, Person mae, Building jail) Two(string file)
    {
        var w = New(file); var s = new Stage(w); var a = s.Join("Mae", 1); if (!s.Run(40, () => a.V.State == VisitState.Playing)) Say(false, "nobody got in: " + a.V.Why); s.Run(1); var jail = w.Find(0, BKind.Sheriff); return (s, a, w.Player, w.P(a.V.Body), jail);
    }
    static void LockUp(World w, Person p, long price, Building b) { w.Me.Masked = false; p.Riding = p.Driving = -1; Put(w, p, b.DoorIn, b.Id); p.Bounty = price; w.Jail(p, null, b); }
    /// <summary>Sends the law of the town out of the way, or brings one of them in.</summary>
    static void Law(World w, Building b, bool here) { var n = 0; foreach (var q in w.People) if (q.Alive && !q.IsPlayer && w.IsLaw(q) && q.Town == b.Town) { q.Plan.Clear(); q.Health = 100; if (here && n++ == 0) { Put(w, q, b.DoorIn, b.Id); q.Pose = Pose.Stand; } else Put(w, q, b.DoorOut + new Vector2(0, 160)); } }
/// <summary>Can they get from where they stand to the door without walking through anything?</summary>
    static bool WayOut(World w, Person p, Building b)
    {
        if (p.In != b.Id) return true; var pl = w.PlanOf(b); var at = b.ToLocal(p.X, p.Y); (int x, int y) from = ((int)(at.X * 2), (int)(at.Y * 2)), door = ((int)(b.DoorU * 2), 1); var seen = new HashSet<(int, int)> { from }; var q = new Queue<(int x, int y)>(); q.Enqueue(from);
        while (q.TryDequeue(out var c)) { if (c == door) return true; foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) { var n = (c.x + dx, c.y + dy); if (!pl.Blocked(0, n.Item1 / 2f + 0.25f, n.Item2 / 2f + 0.25f) && seen.Add(n)) q.Enqueue(n); } } return false;
    }
    /// <summary>Walks them out through a hole in the wall of their own cell, step by step, as somebody at the keys would.</summary>
    static bool Squeeze(World w, Person p, Building b)
    {
        var from = p.Pos; w.Live = true; for (var s = 1; s < 4; s++) for (var a = 0.5f; a < Shell.Len(b, s); a += 0.25f)
        {
            if (!b.Harm.F.Through(s, a, 0)) continue; Put(w, p, from, b.Id); foreach (var goal in new[] { Shell.On(b, s, a, -0.8f), Shell.On(b, s, a, 1.6f) }) for (var i = 0; i < 90 && p.In == b.Id; i++) { var to = b.ToWorld(goal.X, goal.Y) - p.Pos; if (to.Length() < 0.15f) break; to = Vector2.Normalize(to); (w.Ctl.MX, w.Ctl.MY) = (to.X, to.Y); w.MovePlayer(1 / 30f, 1 / 30f); if (i % 3 == 0) w.Tick(); } w.Ctl.MX = w.Ctl.MY = 0; if (p.In != b.Id) return true;
        }
        return false;
    }
    static string Ask(Stage s, Beside a, Act act) { string got = "no such option"; if (a.V.W.Options().Find(o => o.Act == act) is not { Label: not null } o) return got; got = "no answer"; a.V.W.By.Perform(o).Then(r => got = r); s.Run(3, () => got != "no answer"); return got; }
    static List<Option> OptionsOf(World w, Person p) { using var _ = w.As(w.SeatOf(p.Id)); return w.Options(); }
    static long Coins(World w) => w.TotalMoney() - w.Ledger.ExpectedMoney;

    static void JailBail(string file)
    {
        Console.WriteLine("\nbail"); var (s, a, host, mae, b) = Two(file); using var _ = s; var w = s.W; var off = Coins(w); LockUp(w, host, 6000, b); s.Run(1); Say(host.JailUntil > w.Time && a.Toasts.Exists(t => t.Contains("locked up") && t.Contains("Bail is")), "Mae is told: " + a.Toasts.LastOrDefault(t => t.Contains("locked up")));
        Say(!s.P.Hushed && !w.AllLocked, "one in the cells does not make time fly"); Say(!a.V.W.Options().Exists(o => o.Act == Act.Bail), "nothing to pay out in the street"); Put(w, mae, b.DoorIn, b.Id); mae.Money = 100; w.Ledger.MoneyIn += 0; off = Coins(w); s.Run(1); var o = a.V.W.Options().Find(q => q.Act == Act.Bail); var c = w.BailOf(host); Say(o.Label != null && o.Label.Contains(Goods.Money(c)), $"offered: {o.Label}"); Say(Ask(s, a, Act.Bail) is { } no && no.Contains("you have") && host.JailUntil > w.Time, "too poor: nothing happens");
        mae.Money += 20000; off = Coins(w); s.Run(1); var had = mae.Money; var box = w.T(b.Town).Treasury; c = w.BailOf(host); var why = Ask(s, a, Act.Bail); s.Run(1); Say(why == null && mae.Money == had - c, $"paid {Goods.Money(had - mae.Money)} of {Goods.Money(c)} {why}"); Say(host.JailUntil <= w.Time && host.JailAt < 0 && host.In < 0 && w.PriceOn(host, b.Town) == 0, $"{host.Name} stands in the street, wanted for {w.PriceOn(host, b.Town)}"); Say(Coins(w) == off, "no money made or lost"); s.Run(0.6); Say(!a.V.W.Options().Exists(q => q.Act == Act.Bail), "and nobody is left to pay for");
        // the other way round: the host pays for the guest
        LockUp(w, mae, 9000, b); Put(w, host, b.DoorIn, b.Id); host.Money += 30000; off = Coins(w); s.Run(1); Say(a.V.W.Player.JailUntil > a.V.W.Time, "Mae knows that she is locked up"); var o2 = w.Options().Find(q => q.Act == Act.Bail); Say(o2.Label != null && w.Perform(o2) == null, "the host: " + o2.Label); s.Run(1); Say(mae.In < 0 && a.V.W.Player.In < 0 && a.V.W.Player.JailUntil <= a.V.W.Time, "Mae is out, and sees it"); Say(Coins(w) == off, "no money made or lost"); s.Same(a, "after bail");
    }
    static void JailKeys(string file)
    {
        Console.WriteLine("\nthe keys"); var (s, a, host, mae, b) = Two(file); using var _ = s; var w = s.W; for (var i = 0; i < 3; i++)
        {
            LockUp(w, host, 6000, b); var u = 0.3f + (i + 0.5f) * (b.W - 0.6f) / 3; Put(w, mae, b.DoorOut + new Vector2(0, 20)); s.Run(0.4); Put(w, host, b.ToWorld(u, b.D - 1.6f), b.Id); Put(w, mae, b.ToWorld(u, 5.8f), b.Id); Law(w, b, true); s.Run(1.8); Say(!WayOut(w, host, b), $"cell {i + 1}: the bars hold"); if (i == 0) { Law(w, b, true); var no = Ask(s, a, Act.Unlock); Say(no != null && no.Contains("on their feet") && host.JailUntil > w.Time, "with the law there: " + no); }
            Law(w, b, false); mae.Health = host.Health = 100; Put(w, mae, b.ToWorld(u, 5.8f), b.Id); s.Run(1.8); Law(w, b, false); var why = Ask(s, a, Act.Unlock); if (why != null) Tell($"{mae.Name} in {mae.In} at {b.ToLocal(mae.X, mae.Y)} doing {mae.Doing}, health {mae.Health:0}, captor {mae.Captor}, jailed {mae.JailUntil > w.Time}, {mae.Pose}; {host.Name} jailed {host.JailUntil > w.Time} at {b.ToLocal(host.X, host.Y)}; she may {string.Join(", ", a.V.W.Options().Select(o => o.Act))}, by the host's book {string.Join(", ", OptionsOf(w, mae).Select(o => o.Act))}"); s.Run(8, () => { Law(w, b, false); return host.JailUntil <= w.Time; }); Say(why == null && host.JailUntil <= w.Time && host.JailAt < 0, $"cell {i + 1}: open {why}"); Say(WayOut(w, host, b), "and there is a way to the door"); Say(w.PriceOn(host, b.Town) >= 1500 && w.ChargesOn(host.Id, false).Contains("breaking jail"), $"wanted for {Goods.Money(w.PriceOn(host, b.Town))}: {w.ChargesOn(host.Id, false)}"); s.Run(0.5);
        }
        for (var i = 0; i < 3; i++)
        {
            Put(w, host, b.DoorOut + new Vector2(0, 20)); var u = 0.3f + (i + 0.5f) * (b.W - 0.6f) / 3; LockUp(w, mae, 6000, b); Put(w, mae, b.ToWorld(u, b.D - 1.6f), b.Id); Law(w, b, false); s.Run(1); w.Warrants.Clear(); Put(w, host, b.ToWorld(u, 5.8f), b.Id); host.Health = mae.Health = 100; var o = w.Options().Find(q => q.Act == Act.Unlock); var why = o.Label == null ? "no such option" : w.Perform(o); s.Run(8, () => { Law(w, b, false); return mae.JailUntil <= w.Time; }); s.Run(1.5, () => { Law(w, b, false); return false; });
            var hers = a.V.W.Player; Say(why == null && mae.JailUntil <= w.Time && WayOut(w, mae, b) && Vector2.Distance(hers.Pos, mae.Pos) < 0.5f, $"Mae out of cell {i + 1}: at {b.ToLocal(mae.X, mae.Y)}, her game says {b.ToLocal(hers.X, hers.Y)} {why}");
        }
        s.Same(a, "after the jailbreak");
    }
    static void JailBlast(string file)
    {
        Console.WriteLine("\ndynamite"); var (s, a, host, mae, b0) = Two(file); using var _ = s; var pack = s.W.Pack(); foreach (var (side, k) in new[] { (0, 0.12f), (0, 0.85f), (1, 0.25f), (1, 0.85f), (2, 0.5f), (2, 0.15f), (3, 0.3f), (3, 0.85f) })
        {
            var w = World.Unpack(pack); var h = w.Player; var b = w.B(b0.Id); LockUp(w, h, 6000, b); Law(w, b, false); var hp = h.Health; var len = Shell.Len(b, side); var q = b.ToWorld(Shell.On(b, side, len * k, 0.3f).X, Shell.On(b, side, len * k, 0.3f).Y); var n = 0; for (; n < 3 && h.Alive && h.JailUntil > w.Time; n++) { w.Explode(new(q.X, q.Y, b.Z + 0.6f), -1, 0, 1, w.You); for (var i = 0; i < 30; i++) w.Tick(); }
            Say(h.Alive ? h.JailUntil <= w.Time : true, $"wall {side} at {k:0.00}: {(h.Alive ? h.JailUntil <= w.Time ? "free" : "still in" : "killed")} after {n}, health {hp:0} to {h.Health:0}, in cell {(int)((b.ToLocal(h.X, h.Y).X - 0.3f) / ((b.W - 0.6f) / 3)) + 1}, wanted for {Goods.Money(w.PriceOn(h, b.Town))}"); if (h.Alive && h.JailUntil <= w.Time) { var door = WayOut(w, h, b); Say(door || Squeeze(w, h, b), door ? "and the way to the door is free" : $"and walked out through the hole, now {(h.In < 0 ? "outside" : "in " + h.In)}"); }
        }
    }
    static void JailTime(string file)
    {
        Console.WriteLine("\nall of them"); var (s, a, host, mae, b) = Two(file); using var _ = s; var w = s.W; var off = Coins(w); LockUp(w, host, 6000, b); s.Run(0.5); Say(!w.AllLocked, "one of two: time goes on as ever"); LockUp(w, mae, 9000, b); Say(Vector2.Distance(host.Pos, mae.Pos) > 2, $"each has a cell to themselves, {Vector2.Distance(host.Pos, mae.Pos):0.0} m apart"); var told = s.Run(4, () => a.V.W.AllLocked); Say(w.AllLocked && s.P.Hushed && told, "both: time may fly, and Mae's game knows it"); host.JailUntil = w.Time + 1440; mae.JailUntil = w.Time + 2160; var h = w.Time; var t = Stopwatch.StartNew(); s.Fast = true; while (w.AllLocked && t.Elapsed.TotalSeconds < 45) { s.P.Poll(); w.PassTime(22); s.P.AfterTick(); a.Picture(0.03f); Thread.Sleep(4); }
        var took = t.Elapsed.TotalSeconds; Say(Math.Abs(w.Time - h - 1440) < 2, $"{(w.Time - h) / 60:0.0} hours in {took:0.0} s, {(w.Time - h) / took:0} minutes a second; it stops when the first is let go"); s.Fast = false; s.Run(2); Say(host.In < 0 && mae.JailUntil > w.Time && Math.Abs(a.V.W.Time - w.Time) < 2 && a.V.State == VisitState.Playing, $"{host.Name} is out, Mae is still in, her clock {(a.V.W.Time - w.Time) * 60:0} s off"); Say(!w.AllLocked && !s.P.Hushed, "and time goes on as ever again"); Say(Coins(w) == off, "no money made or lost"); s.Same(a, "after the days in the cells");
    }
}
