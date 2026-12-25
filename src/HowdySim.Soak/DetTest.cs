using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using HowdySim.Sim;

/// <summary>Plays the part of somebody at the keyboard who tries everything, the same way each time.</summary>
sealed class Robot(int seed)
{
    readonly Random _r = new(seed); long _k; int _way; public readonly SortedDictionary<string, int> Did = new(); public string Last = ""; public bool Mild; public int Deaths;
    void Note(string s) { Last = s; Did[s] = Did.GetValueOrDefault(s) + 1; }
    static void Put(World w, Person p, Building b, bool inside, int seed)
    {
        if (p.Riding >= 0 || p.Driving >= 0 || p.JailUntil > w.Time || w.TrainStop >= 0 || w.InBed) return; if (!inside) { p.In = -1; p.Level = 0; p.X = p.LastX = b.Front.X; p.Y = p.LastY = b.Front.Y; return; }
        var pl = w.PlanOf(b); if (pl.Spots.Count == 0) return; var s = pl.Spots[seed % pl.Spots.Count]; var at = b.ToWorld(s.U, s.V); p.In = b.Id; p.Level = s.Level; p.X = p.LastX = at.X; p.Y = p.LastY = at.Y;
    }
    /// <summary>What the hands do before each tick.</summary>
    public void Hands(World w)
    {
        var p = w.Player; var c = w.Ctl; _k++; if (!p.Alive) { if (_k % 50 == 0) { Deaths++; Note("new life"); w.NewLife("Cole", "Harlan" + Deaths, _r.Next(2) == 0); } return; }
        p.Food = Math.Max(p.Food, 0.4f); p.Rest = Math.Max(p.Rest, 0.3f); if (Mild && p.Health < 60) p.Health = 60; if (_k % 20 == 1) { _way = _r.Next(8); c.Run = _r.Next(2) == 0; c.Crouch = _r.Next(6) == 0; c.Aim = _r.Next(3) == 0; c.Fire = _r.Next(4) == 0; c.Surrender = _r.Next(40) == 0; }
        c.MX = MathF.Cos(_way * MathF.PI / 4); c.MY = MathF.Sin(_way * MathF.PI / 4); if (w.Busy != null) c.MX = c.MY = 0; c.AimDir = _way * MathF.PI / 4; c.AimAt = p.Pos + new Vector2(c.MX, c.MY) * 12; c.Throttle = c.MY; c.Steer = c.MX * 0.3f; if (p.JailUntil > w.Time + 60) p.JailUntil = w.Time + 60; if (_k % 17 != 0) return;
        try { Act(w, p); } catch (Exception e) when (e is not OutOfMemoryException) { Note("!! " + Last + " " + e.GetType().Name + " " + e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("HowdySim.Sim"))?.Trim()); }
    }
    void Act(World w, Person p)
    {
        if (w.Conv != null) { var l = w.Topics(); if (l.Count == 0 || _r.Next(5) == 0) { w.EndTalk(); return; } var t = l[_r.Next(l.Count)]; if (t.t == Topic.Free) { w.EndTalk(); return; } Note("say " + t.t); w.Speak(t.t, null, t.about); return; }
        var b = w.B(p.In); var near = w.PeopleNear(p.X, p.Y, 3).FirstOrDefault(q => q != p && q.Alive && q.In == p.In && q.Level == p.Level); var x = _r.Next(26); var seed = _r.Next(1000);
        switch (x)
        {
            case 0 or 1 or 2 or 3: { var town = w.TownAt(p.X, p.Y) ?? w.Towns[0]; if (seed % 9 == 0) town = w.Towns[seed / 9 % w.Towns.Count]; var l = w.Buildings.Where(q => q.Town == town.Id && q.Done && !q.Ruined).ToList(); if (l.Count == 0) return; Note("go"); Put(w, p, l[_r.Next(l.Count)], x > 0, seed); break; }
            case 4 or 5 or 6 or 7 or 8 or 9 or 10: { var l = w.Options(); if (l.Count == 0) return; var o = l[_r.Next(l.Count)]; if (Mild && o.Act is HowdySim.Sim.Act.Till or HowdySim.Sim.Act.Force or HowdySim.Sim.Act.Smash or HowdySim.Sim.Act.Ignite or HowdySim.Sim.Act.Knife) return; if (o.Act is HowdySim.Sim.Act.RobTrain or HowdySim.Sim.Act.Ride && Mild) return; Note("do " + o.Act); w.Perform(o); break; }
            case 11: if (b?.Biz != null) { var g = b.Spec.Sells.Length > 0 ? b.Spec.Sells[seed % b.Spec.Sells.Length] : G.Bread; Note("buy"); w.Sell(b, p, g, 1 + seed % 3); } break;
            case 12: if (b?.Biz != null) { var g = (G)(seed % Goods.N); Note("sell"); if (p.Inv[(int)g] > 0) w.BuyFrom(b, p, g, 1); } break;
            case 13: if (near != null) { Note("talk"); w.BeginTalk(near); } break;
            case 14: if (near != null) { Note("give"); if (seed % 2 == 0) w.GiveMoney(near, 25); else w.Gift(near, (G)(seed % Goods.N)); } break;
            case 15: { Note("use"); w.Consume((G)(seed % Goods.N)); break; }
            case 16: { Note("arms"); var g = Goods.Guns.FirstOrDefault(q => p.Inv[(int)q] > 0, G.Knife); w.TakeUp(p, g); p.Drawn = seed % 3 != 0; break; }
            case 17: { Note("bed"); if (b != null && w.SitOnBed() == null) return; if (w.InBed) w.SleepUntil(w.Time + 10 + seed % 90); break; }
            case 18: if (!Mild && near != null) { Note("rob"); if (seed % 2 == 0) w.Threaten(near); else w.Pickpocket(near); } break;
            case 19: if (!Mild && b?.Biz != null) { Note("lift"); if (b.Spec.Sells.Length > 0) w.Shoplift(b, b.Spec.Sells[seed % b.Spec.Sells.Length]); } break;
            case 20: if (!Mild) { Note("mask"); w.SetMask(!w.Me.Masked); } break;
            case 21: { Note("gun and cash"); if (p.Money < 3000) { p.Money += 5000; w.Ledger.MoneyIn += 5000; } if (p.Inv[(int)Goods.Guns[0]] == 0) { w.ImportGood(p.Inv, Goods.Guns[seed % Goods.Guns.Length], 1); foreach (var g in Goods.Rounds) w.ImportGood(p.Inv, g, 6); } break; }
            case 22: if (w.InBed) { Note("up"); w.GetUp(); } else if (b?.Kind == BKind.Bank) { Note("bank"); w.Bank(seed % 4, 500 + seed); } break;
            case 23: if (b != null && w.PriceOf(b) < p.Money && b.Owner != p.Id && b.ForSale) { Note("buy place"); w.BuyPlace(b); } else if (b?.Biz is { } z && z.Slots.FirstOrDefault(s => s.Worker < 0) is { } s) { Note("job"); w.TakeJob(b, s); } break;
            case 24: { var f = seed % 4; for (var i = 0; i < 40; i++) { int bx = (int)p.X + _r.Next(-60, 60), by = (int)p.Y + _r.Next(-60, 60); if (w.StakeCheck(BKind.House, bx, by, f, Tier.Plain) == null) { Note("stake"); w.Stake(BKind.House, bx, by, f); if (w.Projects[^1] is { Player: true } pr) w.HireBuilders(pr, 2000); break; } } break; }
            case 25: if (seed % 3 == 0 && p.Bounty > 0) { Note("pay off"); w.PayOff(); } else if (seed % 3 == 1 && near != null && !near.IsPlayer) { Note("hire"); w.Propose(near); } break;
        }
    }
}

/// <summary>Prints what a world is like after so many ticks, so that two builds can be compared.</summary>
static class DetTest
{
    static ulong Hash(ReadOnlySpan<byte> b) { ulong a = 14695981039346656037; var l = MemoryMarshal.Cast<byte, ulong>(b); foreach (var x in l) { a = (a ^ x) * 0x9E3779B185EBCA87; a ^= a >> 29; } for (var i = l.Length * 8; i < b.Length; i++) a = (a ^ b[i]) * 1099511628211; return a; }
    static ulong Ground(World w) { ulong a = 1; foreach (var p in w.Patches.OrderBy(p => (long)p.Y << 32 | (uint)p.X)) { a = a * 31 + Hash(MemoryMarshal.AsBytes(p.C.AsSpan())); a = a * 31 + Hash(MemoryMarshal.AsBytes(p.W.AsSpan())); } return a; }
    public static string Print(World w) { ulong f = 1; foreach (var p in w.People) f = (f * 31 + BitConverter.SingleToUInt32Bits(p.X)) * 31 + BitConverter.SingleToUInt32Bits(p.Y) + (ulong)p.Money + BitConverter.SingleToUInt32Bits(p.Food); return $"all {Hash(w.Plainly()):X16} rng {w.R.A ^ w.R.B:X16} folk {f:X16} ground {Ground(w):X16}"; }
    static void Walk(World w, long k) { var p = w.Player; p.Food = p.Rest = 1; p.Health = 100; w.Ctl.MX = MathF.Cos(k / 300 * 1.7f); w.Ctl.MY = MathF.Sin(k / 300 * 1.7f); w.Ctl.Run = k % 600 < 300; }
    public static int Books(World w) { var bad = 0; var g = w.TotalGoods(); for (var i = 0; i < Goods.N; i++) if (g[i] != w.Ledger.Expected(i)) { bad++; Console.WriteLine($"  !! {(G)i}: {g[i]} there, ledger {w.Ledger.Expected(i)}"); } if (w.TotalMoney() != w.Ledger.ExpectedMoney) { bad++; Console.WriteLine($"  !! money {w.TotalMoney()}, ledger {w.Ledger.ExpectedMoney}"); } return bad; }
    public static int Run(string[] a)
    {
        string Arg(string k, string d) => a.FirstOrDefault(x => x.StartsWith(k + "=")) is { } v ? v[(k.Length + 1)..] : d; var ticks = int.Parse(Arg("ticks", "1800")); var every = int.Parse(Arg("every", "300")); var w = World.Unpack(File.ReadAllBytes(Arg("load", null))); var bot = Arg("robot", null) is { } r ? new Robot(int.Parse(r)) { Mild = a.Contains("mild") } : null;
        if (bot != null && Arg("at", null) is { } t) { var q = w.Towns[int.Parse(t)]; int x = q.CX, y = q.CY; w.NearestOpen(ref x, ref y, 8); var p = w.Player; p.X = p.LastX = x; p.Y = p.LastY = y; p.In = -1; p.Riding = p.Driving = -1; } if (Arg("save", null) is { } sv) File.WriteAllBytes(sv, w.Pack());
        double ms = 0; var l = new List<double>(); var said = 1UL; for (long k = 0; k < ticks; k++) { if (bot != null) bot.Hands(w); else Walk(w, k); var t0 = Stopwatch.GetTimestamp(); w.Tick(); var m = Stopwatch.GetElapsedTime(t0).TotalMilliseconds; if (k >= 200) { ms += m; l.Add(m); } foreach (var s in w.Toasts) said = (said ^ Hash(MemoryMarshal.AsBytes(s.AsSpan()))) * 31; w.Fx.Clear(); w.Toasts.Clear(); if (Arg("dump", null) is { } du && du.Split(",") is var dd && dd[1..].Contains((k + 1).ToString())) File.WriteAllBytes(dd[0] + (k + 1) + ".json", w.Plainly()); if ((k + 1) % every == 0 || k == 299) Console.WriteLine($"{k + 1,6} {Print(w)} said {said:X16}"); }
        w.EndScouts(); if (Arg("times", null) is { } tf) File.WriteAllLines(tf, l.Select(x => x.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture))); l.Sort(); if (bot != null) Console.WriteLine($"did: {string.Join(", ", bot.Did.Select(d => $"{d.Key} {d.Value}"))}"); Console.WriteLine($"ledger faults {Books(w)}"); Console.Error.WriteLine($"mean {ms / l.Count:0.000} ms, median {l[l.Count / 2]:0.000}"); return 0;
    }
}
