using System.Diagnostics;
using System.Numerics;
using HowdySim.Sim;

/// <summary>
/// A player who does anything at all, one thing after another: walks, rides, trades, talks, shoots, steals, builds, founds
/// towns, sleeps and goes to jail, with the same calls the screens of the game make. It looks for errors, for books that do
/// not balance, for people and things in places or ties that cannot be, and for saves that come back different.
/// With players=N every deed is done by any one of them, and with calm the first does nothing at all and must have nothing laid at their door.
/// usage: rover SEED [days=2] [size=2048] [load=FILE] [players=1] [calm] [say]
/// </summary>
static class RoverTest
{
    static World _w; static Random _r; static readonly Dictionary<string, (int n, string first)> _bad = new(); static readonly Dictionary<string, int> _did = new(); static string _doing = "nothing"; static bool _say; static long _ticks; static int _faults;
    static float F(float a, float b) => a + _r.NextSingle() * (b - a); static int I(int n) => _r.Next(Math.Max(1, n)); static T Any<T>(IReadOnlyList<T> l) => l.Count == 0 ? default : l[I(l.Count)]; static T Of<T>() where T : struct, Enum { var v = Enum.GetValues<T>(); return v[I(v.Length)]; }
    static Person Me => _w.Player; static Building Here => _w.B(Me.In);
    static Building Near(Func<Building, bool> fit = null) { var l = _w.BuildingsNear(Me.X, Me.Y, 70).Where(b => fit == null || fit(b)).ToList(); return Any(l); }
    static Building Mine(Func<Building, bool> fit = null) => Any(_w.Buildings.Where(b => b.Owner == _w.You && b.Done && !b.Ruined && (fit == null || fit(b))).ToList());
    static Person Near(float r) => Any(_w.PeopleNear(Me.X, Me.Y, r).Where(q => q.Alive && !q.IsPlayer && q.In == Me.In).ToList());
    static G Good() => (G)I(Goods.N); static long Cash() => _r.Next(4) switch { 0 => 100, 1 => I(5000), 2 => Me.Money / 2, _ => Me.Money };

    static void Fault(string kind, string what) { _faults++; if (_bad.TryGetValue(kind, out var v)) _bad[kind] = (v.n + 1, v.first); else { _bad[kind] = (1, $"day {_w.Day} {Cal.Clock(_w.Time)}, after {_doing}: {what}"); if (_say) Console.WriteLine($"  !! {kind}: {_bad[kind].first}"); } }
    static readonly Queue<string> _trail = new();
    static bool Try(string name, Action a, bool quiet = false)
    {
        if (!quiet) { _doing = name; _trail.Enqueue(name); if (_trail.Count > 7) _trail.Dequeue(); } if (!quiet) _did[name] = _did.GetValueOrDefault(name) + 1;
        try { a(); return true; }
        catch (Exception e) { var at = (e.StackTrace ?? "").Split('\n').FirstOrDefault(l => l.Contains("HowdySim.Sim")) ?? "?"; Fault($"{e.GetType().Name} {at.Trim().Split(" in ")[0]}:{at.Split(":line ").Last().Trim()}", $"{e.Message}\n{string.Join("\n", (e.StackTrace ?? "").Split('\n').Take(7).Select(l => "        " + l.Trim()))}"); return false; }
    }

    /// <summary>Lets the world go on for so many ticks, the player's legs included.</summary>
    static void Run(int ticks) { for (var i = 0; i < ticks; i++) { var ok = Try(_doing, () => { _w.MovePlayer(World.Dt / 2, World.Dt / 2); _w.MovePlayer(World.Dt / 2, World.Dt / 2); _w.Tick(); }, true); Mind(); _w.Fx.Clear(); _ticks++; if (!ok) break; if (_ticks % 300 == 0) Look(); if (_ticks % 400 == 0) Stuck.Look(_w); } }
    static int _wasIn = -1; static bool _off;
    /// <summary>The player must never count as being in a house they are not in.</summary>
    static void Mind() { var me = Me; var b = _w.B(me.In); var off = b != null && (me.X < b.X0 - 2.1f || me.Y < b.Y0 - 2.1f || me.X > b.X0 + b.WX + 2.1f || me.Y > b.Y0 + b.WY + 2.1f); if (off && !_off) Fault("the player counts as inside, yet is beside the house", $"{b.Kind}, {MathF.Max(MathF.Max(b.X0 - me.X, me.X - b.X0 - b.WX), MathF.Max(b.Y0 - me.Y, me.Y - b.Y0 - b.WY)):0.0} m off, riding {me.Riding}, driving {me.Driving}, was in {_wasIn}, now {me.In}, level {me.Level}, {me.Pose}, busy {_w.Busy}; trail: {string.Join(", ", _trail)}"); _off = off; _wasIn = me.In; }
    static void Still() { var c = _w.Ctl; c.MX = c.MY = c.Throttle = c.Steer = 0; c.Run = c.Crouch = c.Surrender = c.Aim = c.Fire = c.FireOff = c.Reload = false; }
    static void Put(Vector2 q, int inB = -1, int level = 0) { var me = Me; if (me.Riding >= 0) _w.Dismount(me); if (me.Driving >= 0) _w.LeaveWagon(me); int x = (int)q.X, y = (int)q.Y; if (inB < 0 && !_w.NearestOpen(ref x, ref y, 12)) return; me.In = inB; me.Level = level; me.X = me.LastX = inB < 0 ? x + 0.5f : q.X; me.Y = me.LastY = inB < 0 ? y + 0.5f : q.Y; me.Path = null; }

    static void Look()
    {
        var w = _w; void Seen(string k, string s) => Fault(k, s);
        foreach (var p in w.People)
        {
            if (p.Gone) continue; if (!float.IsFinite(p.X + p.Y + p.Dir) || !World.InMap((int)p.X, (int)p.Y)) { Seen("somebody off the map", $"{p.Name} at {p.X},{p.Y}"); p.X = p.LastX = World.S / 2f; p.Y = p.LastY = World.S / 2f; continue; } if (!p.Alive) continue;
            if (p.Money < 0) Seen("less than no money", $"{p.Name} has {p.Money}"); for (var i = 0; i < Goods.N; i++) if (p.Inv[i] < 0) Seen("less than nothing in a pocket", $"{p.Name}: {p.Inv[i]} {(G)i}");
            if (float.IsNaN(p.Health + p.Food + p.Rest + p.Warm + p.Fun)) Seen("a need that is not a number", p.Name);
            if (p.In >= 0) { var b = w.B(p.In); if (b == null) Seen("inside a building that is not there", $"{p.Name} in {p.In}"); else if (p.X < b.X0 - 2.1f || p.Y < b.Y0 - 2.1f || p.X > b.X0 + b.WX + 2.1f || p.Y > b.Y0 + b.WY + 2.1f) Seen("inside a building, yet beside it", $"{p.Name}, {p.Doing}, at {p.X:0.0},{p.Y:0.0} in {b.Kind} {b.X0},{b.Y0} {b.WX}x{b.WY}"); else if (p.Level < 0 || p.Level >= Math.Max(1, b.Spec.Levels) + 1) Seen("on a floor that is not there", $"{p.Name} on {p.Level} of a {b.Kind}"); }
            else if (((Blk)w.Block[World.Idx(p.X, p.Y)] & Blk.Wall) != 0 && p.Plan.Count > 0 && Vector2.Distance(new(p.LastX, p.LastY), p.Pos) < 0.001f) { var b = w.BuildingAt(p.X, p.Y, 0); if (b is { Ruined: false }) Seen("stands in a wall", $"{p.Name}{(p.IsPlayer ? " (the player)" : "")}, {p.Doing} {p.Plan[0].K}, at {p.X:0.000},{p.Y:0.000} by a {b.Kind}{(b.Done ? "" : " that is being built")}, in {p.In}, path {p.Path?.Count ?? -1}/{p.PathI}, wants {p.PathGoal.X:0.00},{p.PathGoal.Y:0.00}, house {b.X0},{b.Y0} {b.WX}x{b.WY}"); if (_say && b != null) Stuck.Draw(w, p.Pos, 20, 9); }
            if (p.Job >= 0 && w.B(p.Job) is { } jb && (jb.Biz == null || !jb.Biz.Slots.Exists(s => s.Worker == p.Id))) Seen("a job nobody has them down for", $"{p.Name} at {jb.Kind} {jb.Id}"); if (p.Home >= 0 && w.B(p.Home) is { } hm && !hm.Folk.Contains(p.Id) && !p.IsPlayer) Seen("a home that does not know them", $"{p.Name}, {hm.Kind} {hm.Id}");
            if (p.Riding >= 0 && (w.An(p.Riding) is not { } a || a.Rider != p.Id)) Seen("rides a horse that does not carry them", p.Name); if (p.Driving >= 0 && ((uint)p.Driving >= (uint)w.Vehicles.Count || w.Vehicles[p.Driving].Driver != p.Id)) Seen("drives a wagon with another driver", p.Name); if (p.Spouse >= 0 && w.P(p.Spouse) is { } sp && sp.Alive && sp.Spouse != p.Id) Seen("married to somebody who is not married to them", $"{p.Name} and {sp.Name}");
        }
        foreach (var b in w.Buildings) { if (b.Biz is { } z) { if (z.Till < 0) Seen("a till below nothing", $"{z.Name} {z.Till}"); foreach (var s in z.Slots) if (s.Worker >= 0 && w.P(s.Worker) is var q && (q == null || q.Gone || q.Dead && q.DiedDay < w.Day - 1 || q.Job != b.Id)) Seen("a post held by somebody who is not there", $"{z.Name}: {q?.Name} {(q == null ? "nobody" : q.Gone ? "gone" : q.Dead ? "dead" : $"works at {q.Job}")}"); } for (var i = 0; i < Goods.N; i++) if (b.Stock[i] < 0) Seen("less than nothing in stock", $"{b.Kind} {(G)i} {b.Stock[i]}"); foreach (var id in b.Folk) if (w.P(id) is var q && (q == null || q.Dead && q.DiedDay < w.Day - 1 || q.Gone || q.Home != b.Id)) Seen("a lodger who does not live there", $"{b.Kind} {b.Id}: {q?.Name} {(q == null ? "" : q.Dead ? "dead" : q.Gone ? "gone" : $"home {q.Home}")}"); }
        foreach (var a in w.Animals) if (a != null && a.Rider >= 0 && w.P(a.Rider)?.Riding != a.Id) Seen("a horse with a rider who is not on it", $"{a.Name} {a.Rider}"); foreach (var v in w.Vehicles) { if (v.Gone) continue; if (v.Driver >= 0 && w.P(v.Driver)?.Driving != v.Id) Seen("a wagon with a driver who is not on it", $"{v.Kind} {v.Id}, {w.P(v.Driver)?.Name}"); if (!float.IsFinite(v.X + v.Y)) Seen("a wagon nowhere", $"{v.Id}"); }
        var goods = w.TotalGoods(); for (var g = 0; g < Goods.N; g++) if (goods[g] != w.Ledger.Expected(g)) { Seen($"the books are off for {(G)g}", $"there are {goods[g]}, the ledger says {w.Ledger.Expected(g)}"); w.Ledger.Initial[g] += goods[g] - w.Ledger.Expected(g); } var money = w.TotalMoney(); if (money != w.Ledger.ExpectedMoney) { Seen("the money is off", $"by {money - w.Ledger.ExpectedMoney} cents"); w.Ledger.MoneyInitial += money - w.Ledger.ExpectedMoney; }
    }

    // ------------------------------------------------------------------ what the robot can think of

    static void Walk() { var c = _w.Ctl; var a = F(0, MathF.Tau); c.MX = c.Steer = MathF.Cos(a); c.MY = c.Throttle = MathF.Sin(a); c.Run = I(3) == 0; c.Crouch = I(8) == 0; Run(20 + I(120)); Still(); }
    static void Fight()
    {
        var c = _w.Ctl; var g = Any(Goods.Guns); if (I(3) == 0) g = (G)I(Goods.N); if (g != G.Count) { if (Me.Inv[(int)g] == 0) _w.ImportGood(Me.Inv, g, 1); foreach (var k in Goods.Rounds) if (Me.Inv[(int)k] < 12) _w.ImportGood(Me.Inv, k, 24); if (Goods.IsGun(g)) _w.Hang(g); _w.Choose(g); } Run(8); if (I(4) == 0) _w.ChooseOff(true, G.Count);
        var q = Near(25); for (var k = 0; k < 6; k++) { var at = q != null ? q.Pos + new Vector2(F(-1, 1), F(-1, 1)) : Me.Pos + new Vector2(F(-14, 14), F(-14, 14)); c.AimAt = at; c.AimDir = MathF.Atan2(at.Y - Me.Y, at.X - Me.X); c.AimZ = I(2) == 0 ? 0 : _w.HeightAt(Math.Clamp(at.X, 1, World.S - 2), Math.Clamp(at.Y, 1, World.S - 2)) + F(0, 4); c.Aim = I(3) > 0; c.Fire = k % 2 == 0; c.FireOff = I(4) == 0; c.Reload = I(5) == 0; c.Run = I(5) == 0; Run(3 + I(14)); } Still(); Run(4);
    }
    static void Blast()
    {
        foreach (var g in new[] { G.Dynamite, G.Blaster }) if (Me.Inv[(int)g] < 3) _w.ImportGood(Me.Inv, g, 3); _w.Choose(I(4) == 0 ? G.Blaster : G.Dynamite); Run(12); var c = _w.Ctl; c.AimDir = F(0, MathF.Tau); c.AimAt = Me.Pos + new Vector2(MathF.Cos(c.AimDir), MathF.Sin(c.AimDir)) * 3; c.Run = true; c.Fire = true; Run(40); Still(); Run(10);
        foreach (var o in _w.Options().Where(o => o.Act is Act.Fuse or Act.Wire or Act.Join or Act.Wind or Act.Push or Act.Unplant).ToList()) if (I(2) == 0) { _w.Perform(o); Run(30); } var a = F(0, MathF.Tau); c.MX = MathF.Cos(a); c.MY = MathF.Sin(a); c.Run = true; Run(90); Still(); Run(60);
    }
    static void Choice() { var l = _w.Options(); if (l.Count == 0) { Walk(); return; } var o = Any(l); _doing = $"option {o.Act}"; _trail.Enqueue(_doing); _did[_doing] = _did.GetValueOrDefault(_doing) + 1; if (o.Act == Act.Talk) { Chat(); return; } if (o.Act == Act.Sleep) { Nap(); return; } if (o.Act is Act.Trade or Act.Back or Act.Lodge or Act.Land or Act.Charter or Act.Hall or Act.Dial or Act.Mirror or Act.Barber or Act.Furnish) { Dealings(); return; } _w.Perform(o); for (var k = 0; k < 14 && _w.Busy != null; k++) Run(40); Run(6); if (I(3) == 0) _w.Busy = null; }
    static readonly string[] Words = ["hello", "where is the doctor?", "give me your money", "will you marry me", "do you have work", "I want to buy a horse", "", "   ", "who killed the banker???", "\"'<>{}[]\\", "ÆØÅ æøå 你好", "the the the the the the the the the the the the the the the the the the the the the the", "0", "-1", "sell me 99999999999999999999 rifles"];
    static void Chat()
    {
        var q = Near(9) ?? Any(_w.People.Where(p => p.Alive && !p.IsPlayer && p.JailUntil < _w.Time).ToList()); if (q == null) return; Put(q.Pos, q.In, q.Level); if (_w.BeginTalk(q) != null) return;
        for (var k = 0; k < 7 && _w.Conv != null; k++) { var l = _w.Topics(); if (I(4) == 0 || l.Count == 0) _w.Speak(Topic.Free, Any(Words)); else { var t = Any(l); _doing = $"topic {t.t}"; _w.Speak(t.t, null, t.about); } Run(5 + I(20)); }
        var c = Cash(); switch (I(16)) { case 0: _w.Gift(q, Good()); break; case 1: _w.GiveMoney(q, c); break; case 2: _w.Propose(q); break; case 3: _w.Threaten(q); break; case 4: _w.Pickpocket(q); break; case 5: _w.Court(q); break; case 6: _w.Lend(q, c); break; case 7: _w.Repay(q, c); break; case 8: if (_w.ThrowIn(q).yes) _w.TakeAlong(q); break; case 9: _w.TakeAlong(q); break; case 10: _w.Bribe(q); break; case 11: _w.Enlist(q); break; case 12: _w.SitDown(q.Id, Math.Min(c, 500)); for (var k = 0; k < 4; k++) _w.Hit(I(4) == 0); _w.Stand(); break; case 13: _w.Collar(q); break; case 14: _w.HandOver(q, Good(), 1); break; } if (I(5) > 0) _w.EndTalk(); Run(10);
    }
    static void Nap() { if (_w.SitOnBed() != null) return; Run(30); _w.SleepUntil(_w.Next(I(24))); Run(400 + I(2500)); if (I(2) == 0) _w.GetUp(); else _w.Rouse("a noise", I(2) == 0); Run(40); }
    static void Company() { var q = Any(_w.Company()); if (q == null) return; _w.Order(q, Of<Cue>(), Near(20), Me.Pos + new Vector2(F(-20, 20), F(-20, 20))); Run(60); if (I(8) == 0) _w.PartWith(q); }

    /// <summary>Every page of the game has buttons, and this presses them without reading.</summary>
    static void Dealings()
    {
        var b = Here ?? Near(); var t = _w.TownAt(Me.X, Me.Y) ?? _w.NearestTown(Me.X, Me.Y, out _); if (b == null) return; int x = (int)Me.X + I(40) - 20, y = (int)Me.Y + I(40) - 20, n = 1 + I(6); var c = Cash(); var g = Good(); var own = Mine(); var land = Any(_w.Plots.Where(p => !p.Sold).ToList()); var mayor = _w.MyTown() ?? _w.Towns.Find(q => q.Mayor == _w.You);
        var l = new List<(string, Action)>();
        void A(string s, Action a) => l.Add((s, a));
        if (b.Biz != null && b.Done) { A("buy", () => _w.Sell(b, Me, Any(Enumerable.Range(0, Goods.N).Where(i => b.Stock[i] > 0).Select(i => (G)i).DefaultIfEmpty(g).ToList()), n)); A("sell", () => _w.BuyFrom(b, Me, Any(Enumerable.Range(0, Goods.N).Where(i => Me.Inv[i] > 0).Select(i => (G)i).DefaultIfEmpty(g).ToList()), n)); A("order made", () => _w.Bespeak(b, g)); A("collect", () => _w.Collect(b)); A("shoplift", () => _w.Shoplift(b, g)); A("buy clothes", () => _w.BuyGarb(b, Any(new[] { G.Hat, G.Clothes }), (byte)I(12), (byte)I(12))); A("take a job", () => _w.TakeJob(b, Any(b.Biz.Slots))); A("buy the place", () => _w.BuyPlace(b)); }
        if (b.Kind == BKind.Livery) A("buy a horse", () => _w.BuyHorse(b)); if (b.Kind == BKind.Bank) { A("bank", () => _w.Bank(I(4), c)); A("dial", () => { _w.Dial(b, F(-20, 20)); _w.TryDial(b); }); } if (b.Kind == BKind.Barber) A("shave", () => _w.SitDown(b, (byte)I(6), (byte)I(6), (byte)I(6))); if (b.Kind == BKind.Gunsmith) A("improve a gun", () => _w.Improve(b, Me.Weapon, Of<Fit>()));
        if (b.Kind is BKind.Hotel or BKind.Saloon or BKind.Boarding && b.Biz != null) { A("take a room", () => { var r = Any(_w.Register(b)); _w.Lodge(b, r.Bed, 1 + I(3)); }); A("bathe", () => _w.Bathe(b)); A("dine", () => _w.Dine(b, Of<Dish>())); A("stay", () => { if (_w.NoStay(b) == null && _w.BeginStay(b, _w.Time + 60 + I(1500)) == null) { for (var k = 0; k < 200 && _w.Away; k++) _w.PassTime(20); _w.EndStay(); } }); }
        if (b.Kind == BKind.Junk) A("ask for the back room", () => _w.AskBack(b)); if (b.Kind == BKind.Doctor) A("doctor", () => _w.Treat(Me, b));
        A("loads", () => { var h = Any(_w.Loads(t.Id)); if (h != null) _w.TakeLoad(h); }); A("drop the load", () => _w.DropLoad()); A("put down", () => { var k = Any(Enumerable.Range(0, Goods.N).Where(i => Me.Inv[i] > 0).ToList()); if (Me.Inv[k] > 0) _w.PutDown((G)k, 1 + I(Me.Inv[k])); }); A("use", () => _w.Consume(g)); A("take", () => _w.Take(Of<Item>())); A("mask", () => _w.SetMask(I(2) == 0)); A("saddlebag", () => { _w.Sling(I(4)); _w.FeedNag(); }); A("search the map", () => _w.Seek(Any(Words))); A("dress", () => { var r = Any(_w.Tidy()); if (r != null) _w.Don(r); if (I(2) == 0) _w.Doff(G.Hat); }); A("ammunition", () => { if (Goods.IsGun(Me.Weapon)) _w.LoadWith(Me.Weapon, _w.NextLoad(Me.Weapon, I(2) * 2 - 1)); }); A("learn", () => _w.Spend((Knack)I((int)Knack.Count), 1 - 2 * I(2)));
        A("stake", () => { var k = (BKind)I((int)BKind.Count); _w.Stake(k, x, y, I(4), Of<Tier>()); }); A("camp", () => _w.Stake(BKind.Hideout, x, y, I(4))); A("buy land", () => _w.BuyPlot(x, y, 6 + I(40), 6 + I(40))); A("claim", () => { if (_w.Projects.Count > 0 && _w.Projects.FindLast(p => p.Player && !p.Done) is { } pr) _w.HireBuilders(pr, c); });
        if (land != null) { A("use of land", () => _w.SetUse(land, Of<PlotUse>())); A("sell land", () => _w.SellPlot(land)); A("clear land", () => _w.ClearPlot(land)); A("lay a field", () => _w.LayField(land.X0 + I(land.W), land.Y0 + I(land.H), 3 + I(12), 3 + I(12), Of<Crop>())); A("lay a pen", () => _w.LayPen(land.X0 + I(land.W), land.Y0 + I(land.H), 4 + I(14), 4 + I(14))); }
        if (_w.MyFarm(Me.X, Me.Y) is { } farm) { A("hands", () => _w.SetHands(farm, I(6))); A("buy beasts", () => _w.BuyHead(farm, (Species)I((int)Species.Count), n)); A("sell beasts", () => _w.SellHead(farm, (Species)I((int)Species.Count), n)); }
        if (own != null) { if (own.Biz != null) { A("till", () => { _w.Draw(own, c); _w.Fund(own, c); }); A("wage", () => { if (Any(own.Biz.Slots) is { } s) { _w.SetWage(own, s, I(900)); if (I(4) == 0) _w.LetGo(own, s); } }); } A("sell the place", () => _w.OfferUp(own, c)); A("leave it", () => _w.LeaveIt(own)); if (I(5) == 0) A("take it down", () => _w.Scrap(own)); }
        if (Here is { } room && (room.Owner == _w.You || I(6) == 0) && _w.MayFit(room)) { var plan = _w.PlanOf(room); A("furnish", () => { if (plan.Items.Count == 0) return; var i = I(plan.Items.Count); var it = plan.Items[i]; if (I(3) == 0) _w.TakeApart(room, i); else _w.Shift(room, i, it with { U = F(0, room.W), V = F(0, room.D), Rot = F(0, 6.3f) }); }); A("make furniture", () => { var cr = Any(World.Crafts); _w.FitUp(room, cr, new FurnItem(cr.Kind, F(0, room.W), F(0, room.D), cr.W, cr.D, I(4) * MathF.PI / 2, Me.Level)); }); }
        A("found a town", () => { if (_w.MyTown() != null && I(6) > 0) return; Me.Money += 900000; _w.Ledger.MoneyIn += 900000; for (var k = 0; k < 30; k++) { float fx = F(80, World.S - 80), fy = F(80, World.S - 80); if (_w.Charter(fx, fy, I(3) == 0 ? "" : "Rovertown " + I(99), I(2) == 0, I(300000)).t is { } nt) { Put(new(nt.CX, nt.CY)); break; } } });
        if (mayor is { } mt && I(2) == 0) { A("zone", () => _w.SetAside(mt, x, y, 8 + I(50), 8 + I(50), I(6) == 0 ? null : Of<Zoned>())); A("street", () => { _w.LayStreet(mt, mt.CX + F(-60, 60), mt.CY + F(-60, 60), mt.CX + F(-60, 60), mt.CY + F(-60, 60)); if (I(4) == 0) _w.DropStreet(mt, I(6)); }); A("taxes", () => _w.SetRates(mt, I(20), I(20))); A("police", () => { _w.SetForce(mt, I(9)); _w.Uniform(mt); }); A("treasury", () => _w.Chest(mt, I(2) == 0 ? c : -c)); A("steward", () => { if (I(2) == 0) { if (Any(_w.Candidates(mt)) is { } k) _w.Appoint(mt, k); } else _w.Discharge(mt); }); A("order a building", () => { var k = (BKind)I((int)BKind.Count); if (_w.OrderNo(mt, k) == null && _w.LotFor(mt, k) is { } lot) _w.Order(mt, k, lot.x, lot.y, lot.f); }); A("order rails", () => _w.OrderRail(mt)); A("buy a wagon", () => _w.BuyWagon(mt)); A("to town", () => Put(new(mt.CX, mt.CY))); }
        var (what, act) = Any(l); _doing = what; _trail.Enqueue(what); _did[what] = _did.GetValueOrDefault(what) + 1; act(); Run(4 + I(30));
    }
    static void Rummage() { if (Here is not { } b) { Enter(); return; } var plan = _w.PlanOf(b); if (plan.Items.Count == 0) return; if (_w.Options().Where(o => o.Act == Act.Search).ToList() is { Count: > 0 } l) { _w.Perform(Any(l)); Run(60); for (var k = 0; k < 4 && _w.Rummaging != null; k++) switch (I(4)) { case 0: _w.TakeOut(Good(), 1 + I(4)); break; case 1: _w.TakeCash(); break; case 2: var i = Any(Enumerable.Range(0, Goods.N).Where(j => Me.Inv[j] > 0).ToList()); if (Me.Inv[i] > 0) _w.PutAway_((G)i, 1); break; default: _w.SaveUp(Math.Min(Me.Money, 200)); break; } } }
    static void Enter() { var b = Near(q => q.Done && !q.Ruined) ?? Any(_w.Buildings.Where(q => q.Done && !q.Ruined).ToList()); if (b == null) return; Put(b.DoorIn, b.Id); Run(10); if (b.Spec.Levels > 1 && I(3) == 0) { Me.Level = 1; var plan = _w.PlanOf(b); for (var k = 0; k < 200 && plan.Blocked(1, b.ToLocal(Me.X, Me.Y).X, b.ToLocal(Me.X, Me.Y).Y); k++) { var q = b.ToWorld(F(0.6f, b.W - 0.6f), F(0.6f, b.D - 0.6f)); Me.X = Me.LastX = q.X; Me.Y = Me.LastY = q.Y; } Run(5); } }
    static void Leave() { if (Here is { } b) Put(b.DoorOut); Run(10); }
    static void Travel() { switch (I(7)) { case 0: var t = Any(_w.Towns); Put(new(t.CX + F(-40, 40), t.CY + F(-30, 30))); break; case 1: Put(new(F(30, World.S - 30), F(30, World.S - 30))); break; case 2: var a = Any(_w.AnimalsNear(Me.X, Me.Y, 400).Where(q => q is { Dead: false, Kind: Species.Horse, Rider: < 0 }).ToList()); if (a != null) { Put(a.Pos); _w.Mount(Me, a); for (var k = 0; k < 4; k++) Walk(); } break; case 3: var v = Any(_w.Vehicles.Where(q => !q.Gone && q.Driver < 0).ToList()); if (v != null) { Put(new(v.X, v.Y)); _w.BoardWagon(Me, v); for (var k = 0; k < 4; k++) Walk(); } break; case 4: if (Any(_w.Buildings.Where(b => b.Kind == BKind.Station && b.Done).ToList()) is { } s) Put(s.Front); break; case 5: if (Mine() is { } m) Put(m.DoorOut); break; default: var h = Any(_w.Buildings.Where(b => b.Kind == BKind.Hideout).ToList()); if (h != null) Put(h.Front); break; } Run(10); }
    static void Did(string s) { _doing = s; _trail.Enqueue(s); _did[s] = _did.GetValueOrDefault(s) + 1; }
    /// <summary>Letters, telegrams, the mail bag and the notice board, with sense and without.</summary>
    static void Post()
    {
        var t = Any(_w.Towns); if (_w.PostOf(t) is not { } b) return; if (I(3) > 0) { Put(b.DoorIn, b.Id); Run(5); } var c = I(4) == 0 ? Cash() : I(500);
        for (var k = 0; k < 3; k++) switch (I(9))
            {
                case 0: Did("collect mail"); _w.CollectMail(); break; case 1: Did("write"); _w.WriteTo(I(5) == 0 ? I(9999) - 9 : Any(_w.People).Id, I(6) - 1, c); break; case 2: Did("telegraph"); _w.CableTo(I(6) == 0 ? I(99) - 3 : Any(_w.Towns).Id, I(5) - 1, I(2) == 0 ? I(Goods.N) : Any(_w.People).Id, c); break;
                case 3: Did("take the mail bag"); _w.TakeBag(Any(_w.Towns).Id); break; case 4: Did("hand in the bag"); _w.HandInBag(); break; case 5: Did("open the bag"); _w.RifleBag(); break; case 6: case 7: { Did("take a notice"); if (Any(_w.Notices(b)) is { Title: not null } n) _w.Accept(n.Kind, n.Id); break; }
                default: { Did("follow a notice"); if (Any(_w.MyFavors()) is { } f) { if (I(4) == 0) _w.Forsake(f.Id); else { var n = _w.Slip(f); Put(new(n.X + F(-1.5f, 1.5f), n.Y + F(-1.5f, 1.5f))); Run(20); Choice(); } } break; }
            }
        if (I(4) == 0 && _w.Poles > 3) { Put(_w.PolePos(I(_w.Poles)) + new Vector2(0.8f, 0)); Run(4); Outfitted(G.Tools, G.Wire); var o = _w.Options().Find(o => o.Act is Act.Snip or Act.Splice); if (o.Label != null) { Did($"option {o.Act}"); _w.Perform(o); for (var j = 0; j < 20 && _w.Busy != null; j++) Run(40); } }
        Run(10);
    }
    static void Cards()
    {
        var g = Any(_w.Games); if (g == null || _w.B(g.B) is not { } b) return; Put(b.DoorIn, b.Id); Run(5); Did("sit down to cards"); if (I(3) == 0) _w.BuyPack(); if (_w.SitAtTable(g.Id) != null) return;
        for (var k = 0; k < 60 && _w.AtTable is { } v; k++) { Run(10); if (I(6) == 0) _w.PokerBottom(I(2) == 0); if (I(9) == 0) _w.PokerSlip(I(6) - 1); if (I(30) == 0) _w.PokerAccuse(I(5) == 0 ? I(999) : Any(_w.People).Id); if (v.Turn) { if (v.Phase == 1) _w.PokerChange(I(32)); else _w.PokerBid(Of<Wager>()); } } if (I(3) > 0) _w.LeaveTable(); else Walk();
    }
    static void Waters()
    {
        for (var k = 0; k < 12; k++) { if (_w.Waterside(new Vector2(F(40, World.S - 40), F(40, World.S - 40)), 200)?.bank is not { } q) continue; Put(q); break; } Did("by the water"); Outfitted(G.Tackle, G.Pan); for (var k = 0; k < 6; k++) { var o = Any(_w.Options().Where(o => o.Act is Act.Angle or Act.Strike or Act.Pan or Act.Drink).ToList()); if (o.Label == null) return; _w.Perform(o); Run(30 + I(300)); }
    }
    static void Outfitted(params G[] l) { foreach (var g in l) if (Me.Inv[(int)g] == 0) _w.Make(Me.Inv, g, 1); }
    static void Coach()
    {
        var c = Any(_w.Stages.Where(q => _w.CartOf(q) != null).ToList()); if (c == null) return; var v = _w.CartOf(c); Put(new(v.X + F(-2.5f, 2.5f), v.Y + F(-2.5f, 2.5f))); Run(4); if (I(3) == 0) { Outfitted(G.Shotgun); Me.Weapon = G.Shotgun; }
        for (var k = 0; k < 5; k++) { var o = Any(_w.Options().Where(o => o.Act is Act.Coach or Act.Shotgun or Act.HoldUp or Act.Strongbox or Act.Purses or Act.Rifle).ToList()); if (o.Label == null) break; Did($"option {o.Act}"); _w.Perform(o); for (var j = 0; j < 20 && _w.Busy != null; j++) Run(40); Run(100 + I(600)); if (I(3) == 0) Fight(); }
    }
    static void Weather() { var s = _w.Sky; switch (I(6)) { case 0: s.Rain = 1; s.Cloud = 1; s.Humid = 1; break; case 1: s.Rain = 0; s.Cloud = 0; s.Humid = 0; break; case 2: s.Fog = 1; break; case 3: s.Dust = 1; break; case 4: s.Storm = 1; s.Rain = 1; s.Cloud = 1; break; default: s.Temp += F(-20, 20); break; } Run(30); }

    /// <summary>Everybody who had left comes in again.</summary>
    static void Back() { foreach (var s in _w.Seats.ToList()) if (s.Left) _w.AddSeat(s.Key, null, null, false); }
    static string Holds() { var s = _w.Seats[0]; var p = _w.P(s.Body); return $"bank {s.Me.Bank} loan {s.Me.Loan} wanted {p.Bounty}/{s.Me.MaskBounty} kills {s.Me.Kills} robberies {s.Me.Robberies} built {s.Me.Built} crew {s.Me.Crew.Count} bids {s.Me.Bids.Count} orders {s.Me.Orders.Count} job {p.Job} gang {p.Gang} deputy {p.Deputy} jail {p.JailUntil > _w.Time} houses {_w.Buildings.Count(b => b.Owner == s.Body)} shops {_w.Buildings.Count(b => b.Biz?.Owner == s.Body)} beasts {_w.Animals.Count(q => q is { Dead: false } && q.Owner == s.Body)} towns {_w.Towns.Count(t => t.Founder == s.Body || t.Mayor == s.Body)} plots {_w.Plots.Count(q => !q.Sold && q.Owner == s.Body)} works {_w.Projects.Count(q => q.Payer == s.Body)} warrants {_w.Warrants.Count(q => q.Who == s.Body)} deeds {_w.Events.Count(e => e.Who == s.Body)} foes {_w.People.Count(q => q.Alive && !q.IsPlayer && q.Rels.TryGetValue(s.Body, out var r) && r.Like < -0.3f)}"; }
    static void Again()
    {
        _w = World.Unpack(_w.Pack()); /* the first opening tidies up: guns over the limit go home, beasts step off each other */ var w2 = World.Unpack(_w.Pack()); w2.Pack(); /* how deep the puddles stand is written down in the same place on both sides */ var p1 = _w.Plainly(); var p2 = w2.Plainly(); if (p1.AsSpan().SequenceEqual(p2)) { _w = w2; Back(); return; } var at = p1.AsSpan().CommonPrefixLength(p2); string Bit(byte[] b) => System.Text.Encoding.UTF8.GetString(b, Math.Max(0, at - 160), Math.Min(b.Length - Math.Max(0, at - 160), 230)); Fault("a save that comes back different", $"at byte {at} of {p1.Length}\n        was  {Bit(p1)}\n        now  {Bit(p2)}"); _w = w2; Back();
    }

    public static int Run(string[] a)
    {
        var seed = a.Length > 0 && int.TryParse(a[0], out var s0) ? s0 : 7; string Arg(string n) => a.FirstOrDefault(x => x.StartsWith(n + "="))?[(n.Length + 1)..]; var days = double.Parse(Arg("days") ?? "2"); _say = a.Contains("say"); _r = new Random(seed * 31 + int.Parse(Arg("dice") ?? "0"));
        _w = Arg("load") is { } f ? World.Unpack(File.ReadAllBytes(f)) : World.Create(seed, "Robo", "Rover", false, size: int.Parse(Arg("size") ?? World.Least.ToString())); var from = _w.Time; var clock = Stopwatch.StartNew(); var lives = 1; Me.Money += 200000; _w.Ledger.MoneyIn += 200000; for (var i = 1; i < int.Parse(Arg("players") ?? "1"); i++) { var s = _w.AddSeat("rover" + i, "Guest" + i, "Rover", i % 2 == 1); _w.P(s.Body).Money += 200000; _w.Ledger.MoneyIn += 200000; } var calm = a.Contains("calm"); if (calm) { _w.Warrants.RemoveAll(x => x.Who == 0); Me.Bounty = 0; _w.Me.MaskBounty = 0; if (_w.Me.Masked) _w.SetMask(false); foreach (var e in _w.Events) if (e.Who == 0) { e.Weight = 0; foreach (var p in _w.People) p.Knows.Remove(e.Id); } } var held = calm ? Holds() : ""; var purse = Me.Money; var pockets = string.Join(" ", Me.Inv); var news = new HashSet<string>(); Look();
        (string, int, Action)[] can = [("walk", 16, Walk), ("fight", 5, Fight), ("blast", 2, Blast), ("option", 26, Choice), ("chat", 9, Chat), ("deal", 26, Dealings), ("nap", 1, Nap), ("company", 4, Company), ("rummage", 5, Rummage), ("enter", 7, Enter), ("leave", 4, Leave), ("travel", 6, Travel), ("weather", 1, Weather), ("post", 5, Post), ("cards", 3, Cards), ("water", 3, Waters), ("coach", 4, Coach)]; var sum = can.Sum(c => c.Item2); var nextSave = _w.Time + 500;
        while (_w.Time - from < days * 1440)
        {
            if (_w.Seats.Count > 1) { if (calm) { var h = _w.P(0); h.Health = 100; h.Food = h.Rest = h.Warm = 1; h.Aflame = 0; foreach (var t in _w.Seats[0].Toasts) news.Add(t); if (Holds() is var now && now != held) { Fault("something laid at the door of somebody who did nothing", $"\n        was {held}\n        now {now}"); held = now; } if (h.Money != purse || string.Join(" ", h.Inv) != pockets) { Fault("the purse or the pockets of somebody who did nothing", $"{purse} became {h.Money}"); purse = h.Money; pockets = string.Join(" ", h.Inv); } } foreach (var s in _w.Seats) s.Toasts.Clear(); _w.Serve(_w.Seats[calm ? 1 + I(_w.Seats.Count - 1) : I(_w.Seats.Count)]); if (I(40) == 0 && _w.Served != _w.Seats[0]) { Try("leaving and coming back", () => { var s = _w.Served; _w.RemoveSeat(s); _w.Serve(_w.Seats[0]); for (var k = 0; k < 40; k++) _w.Tick(); _w.AddSeat(s.Key, null, null, false); _w.Serve(s); }); } } if (!Me.Alive) { Run(30); Try("a new life", () => _w.NewLife("Robo", "Rover " + ++lives, I(2) == 0)); Me.Money += 60000; _w.Ledger.MoneyIn += 60000; continue; } if (Me.JailUntil > _w.Time + 200) Me.JailUntil = _w.Time + 200; Me.Food = Math.Max(Me.Food, 0.3f); Me.Rest = Math.Max(Me.Rest, 0.3f); if (I(3) == 0) Me.Health = Math.Max(Me.Health, 60);
            var k = I(sum); foreach (var (n, much, act) in can) { if ((k -= much) >= 0) continue; Try(n, act); break; } Still(); if (_w.Time > nextSave) { nextSave = _w.Time + 1500; Try("saving and loading", Again); }
        }
        Look(); Console.WriteLine($"rover, seed {seed}: {_ticks} ticks in {clock.Elapsed.TotalSeconds:0} s, {lives} {(lives == 1 ? "life" : "lives")}, {_w.Towns.Count} towns, {_w.People.Count(p => p.Alive)} alive, {_w.Buildings.Count(b => b.Ruined)} ruins, {_did.Count} kinds of deeds: {string.Join(", ", _did.OrderByDescending(d => d.Value).Take(400).Select(d => $"{d.Key} {d.Value}"))}");
        if (news.Count > 0) Console.WriteLine($"told whoever did nothing: {string.Join(" | ", news)}"); if (typeof(World).GetField("Unsure")?.GetValue(null) is Dictionary<string, int> un) foreach (var (k, n) in un) Console.WriteLine($"  unserved {n} {k}"); foreach (var (k, v) in _bad.OrderByDescending(b => b.Value.n)) Console.WriteLine($"  BAD  {k} (x{v.n})\n       {v.first}"); Console.WriteLine(_bad.Count == 0 ? "  ok   nothing broke" : $"  {_bad.Count} kinds of trouble"); return _bad.Count == 0 ? 0 : 1;
    }
}
/// <summary>usage: corner SEED: says who and what a new world leaves in the far corner of the map</summary>
static class CornerTest
{
    public static int Run(string[] a)
    {
        var bad = 0; foreach (var s in a.Select(int.Parse)) { var w = World.Create(s, "Corner", "Watcher", false, size: World.Least); foreach (var p in w.People) if (!p.Gone && p.X < 8 && p.Y < 8) { bad++; Console.WriteLine($"  BAD  seed {s}: {p.Name} at {p.X},{p.Y} job {p.Job} home {p.Home} gang {p.Gang} town {p.Town} {p.Calling}"); } foreach (var h in w.Animals) if (h != null && h.X < 8 && h.Y < 8) { bad++; var o = w.P(h.Owner); Console.WriteLine($"  BAD  seed {s}: {h.Kind} {h.Id} {h.Name} {h.X},{h.Y} {h.Mood} owner {o?.Name} job {o?.Job} home {o?.Home} gang {o?.Gang} at {o?.X},{o?.Y}"); } foreach (var v in w.Vehicles) if (v.X < 8 && v.Y < 8) { bad++; Console.WriteLine($"  BAD  seed {s}: a {v.Kind} at {v.X},{v.Y}"); } }
        Console.WriteLine(bad == 0 ? "  ok   nobody was left in the corner" : $"  {bad} left in the corner"); return bad == 0 ? 0 : 1;
    }
}
