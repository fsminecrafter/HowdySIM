namespace HowdySim.Sim;

/// <summary>Where a gun is worn, which is also what is wanted when somebody asks for "a rifle".</summary>
public enum Rack : byte { None, Side, Long, Scatter }

/// <summary>One kind of gun: the hurt of a shot (of each pellet, for a shotgun), how far it carries, the wait before the next, how many it holds, how it strays, and how long it takes to load.</summary>
public sealed record Arm(G Id, Rack Rack, float Harm, float Reach, float Wait, int Mag, float Stray, float Load, float Each, float Pitch, params G[] Takes)
{
    public float LoadTime(int rounds) => Load + Each * rounds;
}

/// <summary>One kind of round, and what it does to the figures of any gun that takes it.</summary>
public sealed record Round(G Id, string Short, string Note, float Harm = 1, float Reach = 1, float Stray = 1, int Pellets = 1);

/// <summary>What a gunsmith can do to a gun you already own.</summary>
[Flags] public enum Fit : byte { None = 0, Barrel = 1, Action = 2, Sight = 4 }

/// <summary>Every gun and every round there is, in one place.</summary>
public static class Armoury
{
    static readonly G[] Revs = [G.NineRev, G.Soft], Pists = [G.Nine, G.Soft], Reps = [G.Ammo, G.Swift], Rifs = [G.Heavy, G.Swift], Twelve = [G.Shells, G.Slugs];
    public static readonly Arm[] Guns =
    [
        new(G.Derringer, Rack.Side, 27, 13, 0.34f, 2, 0.070f, 0.30f, 0.15f, 1.30f, Revs), new(G.Snub, Rack.Side, 28, 22, 0.32f, 5, 0.055f, 0.30f, 0.10f, 1.22f, Revs), new(G.Revolver, Rack.Side, 33, 34, 0.45f, 6, 0.035f, 0.34f, 0.12f, 1.0f, Revs),
        new(G.Long, Rack.Side, 38, 45, 0.52f, 6, 0.024f, 0.36f, 0.12f, 0.93f, Revs), new(G.Quick, Rack.Side, 29, 30, 0.26f, 6, 0.046f, 0.36f, 0.07f, 1.10f, Revs), new(G.Auto, Rack.Side, 26, 32, 0.17f, 8, 0.042f, 0.62f, 0.03f, 1.18f, Pists), new(G.Broom, Rack.Side, 29, 43, 0.20f, 10, 0.034f, 0.78f, 0.03f, 1.12f, Pists),
        new(G.Carbine, Rack.Long, 48, 55, 0.76f, 7, 0.021f, 0.34f, 0.075f, 0.92f, Reps), new(G.Rifle, Rack.Long, 55, 70, 0.95f, 10, 0.014f, 0.34f, 0.075f, 0.85f, Reps), new(G.Trap, Rack.Long, 84, 76, 1.35f, 1, 0.016f, 0.95f, 0, 0.76f, Rifs),
        new(G.Bolt, Rack.Long, 74, 94, 1.05f, 5, 0.008f, 0.62f, 0.05f, 0.80f, Rifs), new(G.Sharps, Rack.Long, 125, 98, 1.3f, 1, 0.007f, 0.85f, 0, 0.66f, Rifs),
        new(G.Sawn, Rack.Scatter, 17, 13, 0.85f, 2, 0.24f, 0.34f, 0.22f, 0.80f, Twelve), new(G.Shotgun, Rack.Scatter, 17, 18, 1.1f, 2, 0.16f, 0.36f, 0.24f, 0.72f, Twelve), new(G.Pump, Rack.Scatter, 16, 19, 0.74f, 5, 0.15f, 0.36f, 0.17f, 0.75f, Twelve),
    ];
    public static readonly Round[] Rounds =
    [
        new(G.NineRev, "9mm revolver", "The ordinary round for any revolver"), new(G.Nine, "9mm", "The ordinary round for a pistol"), new(G.Soft, "9mm soft-nosed", "Hits a third harder, and falls short sooner", 1.35f, 0.78f, 1.1f),
        new(G.Ammo, "Repeater", "The ordinary round for a lever gun"), new(G.Heavy, "Rifle", "A long case and a heavy ball"), new(G.Swift, "High-velocity", "Flatter and farther, for a little less weight", 0.94f, 1.3f, 0.6f),
        new(G.Shells, "12 gauge shot", "Six pellets. Ruinous close up", Pellets: 6), new(G.Slugs, "12 gauge slug", "One great lump of lead, and it goes straight", 4.7f, 2.4f, 0.16f),
    ];
    static readonly Arm[] _arm = new Arm[Goods.N + 1]; static readonly Round[] _round = new Round[Goods.N + 1];
    static Armoury() { foreach (var a in Guns) _arm[(int)a.Id] = a; foreach (var r in Rounds) _round[(int)r.Id] = r; }
    public static Arm Gun(G g) => _arm[(int)g]; public static Round Load(G g) => _round[(int)g];
    /// <summary>What it is ordinarily loaded with.</summary>
    public static G Feed(G gun) => _arm[(int)gun]?.Takes[0] ?? G.NineRev;
    public static bool Takes(G gun, G round) => _arm[(int)gun] is { } a && Array.IndexOf(a.Takes, round) >= 0;
}

/// <summary>What is loaded, how much of it can be carried, the second holster, and what has been done to a gun on the bench.</summary>
public sealed partial class World
{
    // ------------------------------------------------------------------ rounds

    /// <summary>The kind of round somebody is using in a gun. The player chooses; other people use what they have.</summary>
    public G Feed(Person p, G gun)
    { using var served = As(p);
        if (Armoury.Gun(gun) is not { } a) return G.NineRev; if (p.IsPlayer) return Me.Load.TryGetValue((int)gun, out var c) && Array.IndexOf(a.Takes, (G)c) >= 0 ? (G)c : a.Takes[0];
        foreach (var t in a.Takes) if (p.Inv[(int)t] > 0) return t; return a.Takes[0];
    }
    /// <summary>Every round somebody has that fits the gun, in it and on them.</summary>
    public static int Rounds(Person p, G gun) { var n = 0; if (Armoury.Gun(gun) is { } a) foreach (var t in a.Takes) n += p.Inv[(int)t]; return n; }
    public static int Rounds(Person p) => Rounds(p, p.Weapon);
    public static bool Armed(Person p) => Goods.IsGun(p.Weapon) && Rounds(p) > 0;

    /// <summary>How the gun shoots in these hands: the maker's figures, changed by what it is loaded with and what the gunsmith has done to it.</summary>
    public (float damage, float range, float wait, int mag, float spread, int pellets) Stats(Person p, G gun) { using var served = As(p); return Stats(gun, Feed(p, gun), p.IsPlayer ? FitOf(gun) : Fit.None, p.IsPlayer && Ctl.Aim); }
    public static (float damage, float range, float wait, int mag, float spread, int pellets) Stats(G gun, G round, Fit fit, bool aimed)
    {
        if (Armoury.Gun(gun) is not { } a) return (0, 0, 0.5f, 0, 0, 1); var r = Armoury.Load(round); var (h, l, w, s) = (a.Harm * r.Harm, a.Reach * r.Reach, a.Wait, a.Stray * r.Stray);
        if ((fit & Fit.Barrel) != 0) { h *= 1.15f; l *= 1.15f; s *= 0.65f; } if ((fit & Fit.Action) != 0) w *= 0.78f; if ((fit & Fit.Sight) != 0 && aimed) { l *= 1.3f; s *= 0.45f; } return (h, l, w, a.Mag, s, r.Pellets);
    }

    /// <summary>Loads a gun with something else. What was in it goes back in the pocket.</summary>
    public string LoadWith(G gun, G round)
    {
        var p = Player; if (!Armoury.Takes(gun, round)) return "That does not fit it."; if (Feed(p, gun) == round) return null; if (p.Inv[(int)round] <= 0) return $"You have no {Goods.Name(round).ToLowerInvariant()}.";
        Me.Load[(int)gun] = (int)round; Chamber[(int)gun] = 0; if (Me.Off == (int)gun) { Me.OffLoaded = 0; OffWait = MathF.Min(OffWait, 0.1f); OffLoading = false; } if (p.Weapon == gun) { p.Loaded = 0; p.Reloading = false; p.Cooldown = MathF.Min(p.Cooldown, 0.1f); } _fresh = true;
        if (p.Drawn && (p.Weapon == gun || Me.Hand == 2 && Me.Off == (int)gun)) { Reload(p); if (Me.Hand == 2) Reload(p, true); } return null;
    }
    /// <summary>The next kind of round there is some of, for a gun that takes more than one.</summary>
    public G NextLoad(G gun, int step) { var t = Armoury.Gun(gun)?.Takes; if (t == null) return G.Count; var at = Array.IndexOf(t, Feed(Player, gun)); for (var i = 1; i < t.Length; i++) { var q = t[((at + step * i) % t.Length + t.Length) % t.Length]; if (Player.Inv[(int)q] > 0) return q; } return t[at]; }

    // ------------------------------------------------------------------ how much can be carried

    public int Pouch => Player.Inv[(int)G.Broad] > 0 ? 300 : Player.Inv[(int)G.Bandolier] > 0 ? 200 : 20;
    /// <summary>How many more of a thing the player has room for. Rounds are counted: pockets hold twenty of a kind, a bandolier two hundred. And so are guns: two small ones and one long.</summary>
    public int Room(G g) => Goods.IsGun(g) ? Math.Max(0, (Goods.IsSidearm(g) ? SmallMost : LongMost) - Armed(Goods.IsSidearm(g))) : Goods.IsRound(g) ? Math.Max(0, Pouch - Player.Inv[(int)g]) : int.MaxValue;
    public string NoRoom(G g) => Goods.IsGun(g) ? $"{(Goods.IsSidearm(g) ? "Two small guns are" : "One long gun is")} all you can carry. Hang one on your horse, or put it away at home." : $"You can carry {Pouch} {Goods.Name(g).ToLowerInvariant()} and no more.{(Pouch < 200 ? " A bandolier would hold two hundred." : Pouch < 300 ? " A broad bandolier would hold three hundred." : "")}";
    /// <summary>Takes what there is room for.</summary>
    int Pocket(int[] from, G g, int n) => Move(from, Player.Inv, g, Math.Min(n, Room(g)));

    // ------------------------------------------------------------------ the second holster

       
    public bool TwoHolsters => Player.Inv[(int)G.Holster] > 0;
    public G OffGun => Me.Off < 0 ? G.Count : (G)Me.Off;
    public bool Both => Me.Hand == 2 && Me.Off >= 0;
    /// <summary>What is loaded in the gun in the second holster, wherever that gun is just now.</summary>
    public int OffIn() { var g = OffGun; if (g == G.Count) return 0; if (Me.Hand == 1) return Player.Loaded; return Math.Min(Me.OffLoaded < 0 ? Armoury.Gun(g).Mag : Me.OffLoaded, Player.Inv[(int)Feed(Player, g)]); }
    /// <summary>Could this gun hang in the second holster while that one is in the first?</summary>
    public bool CanHang(G g, G first) => TwoHolsters && Goods.IsSidearm(g) && Player.Inv[(int)g] >= (g == first ? 2 : 1);
    public void Hang(G g)
    {
        if (Me.Off == (g == G.Count ? -1 : (int)g)) return; if (Me.Hand != 0) TakeUp(Player, Me.Hand == 2 ? Player.Weapon : G.Count); if (OffGun != G.Count) Chamber[Me.Off] = Me.OffLoaded; Me.Off = g == G.Count ? -1 : (int)g; if (Me.Off >= 0) { Me.OffLoaded = Player.Weapon == g && Me.Hand == 0 ? -1 : Chamber[(int)g]; OffWait = 0; OffLoading = false; }
    }
    /// <summary>Takes both sidearms in hand, or only the one from the second holster.</summary>
    public void ChooseOff(bool both, G first) { if (Me.Off < 0) return; var ready = Player.Drawn; if (both) TakeUp(Player, first, 2); else TakeUp(Player, OffGun, 1); if (!ready) Player.Drawn = false; }
    void CheckHolsters(Person p)
    {
        if (Me.Off < 0) { Me.Hand = 0; return; } if (TwoHolsters && p.Inv[Me.Off] > 0 && (Me.Hand != 2 || Goods.IsSidearm(p.Weapon) && p.Inv[(int)p.Weapon] >= (p.Weapon == OffGun ? 2 : 1))) return;
        if (Me.Hand == 1) p.Weapon = G.Count; Me.Hand = 0; if (!TwoHolsters || p.Inv[Me.Off] <= 0) Me.Off = -1;
    }

    // ------------------------------------------------------------------ the gunsmith's bench

    public Fit FitOf(G gun) => Me.Fits.TryGetValue((int)gun, out var f) && Player.Inv[(int)gun] > 0 ? (Fit)f : Fit.None;
    public static bool Suits(G gun, Fit f) => Goods.IsGun(gun) && (f != Fit.Sight || Goods.IsRifle(gun));
    static (G g, int n)[] Parts(Fit f) => f switch { Fit.Barrel => [(G.Iron, 2), (G.Coal, 1)], Fit.Action => [(G.Iron, 1), (G.Coal, 1)], _ => [(G.Scope, 1)] };
    public long FitPrice(Building b, G gun, Fit f) { var c = f switch { Fit.Barrel => Goods.Of(gun).Price * 0.28f + 250, Fit.Action => Goods.Of(gun).Price * 0.22f + 220, _ => 180 }; foreach (var (g, n) in Parts(f)) c += Ask(b, g) * n; return (long)c / 5 * 5; }
    /// <summary>What the bench is short of for the job, or null when it can be done now.</summary>
    public string FitLack(Building b, Fit f) { foreach (var (g, n) in Parts(f)) if (Free(b, g) < n) return Goods.Name(g).ToLowerInvariant(); return null; }
    /// <summary>Has a gun worked on while you wait. The iron and the glass come off the gunsmith's own shelf. Says why not, if not.</summary>
    public string Improve(Building b, G gun, Fit f)
    {
        var p = Player; if (gun >= G.Count || p.Inv[(int)gun] <= 0) return "You have to bring the gun."; if (!Suits(gun, f)) return "That cannot be done to one of those."; if ((FitOf(gun) & f) != 0) return "It has that already."; if (FitLack(b, f) is { } lack) { foreach (var (g, n) in Parts(f)) b.Biz.Want[(int)g] = Math.Max(b.Biz.Want[(int)g], n * 2); return $"They are out of {lack}, and have sent for more."; }
        var c = FitPrice(b, gun, f); if (p.Money < c) return "You cannot pay for it."; p.Money -= c; Earn(b, c); foreach (var (g, n) in Parts(f)) Use(b.Stock, g, n); Me.Fits[(int)gun] = Me.Fits.GetValueOrDefault((int)gun) | (int)f; Emit(Fxk.Hammer, p.X, p.Y); return null;
    }
    /// <summary>When the last gun of a kind is gone, what was done to it is gone with it.</summary>
    void DropFits() { if (Me.Fits.Count == 0) return; List<int> gone = null; foreach (var g in Me.Fits.Keys) if (!StillOwned(g)) (gone ??= new()).Add(g); if (gone != null) foreach (var g in gone) Me.Fits.Remove(g); }

    // ------------------------------------------------------------------ worlds from before there was more than one kind of round

    /// <summary>Old worlds had one cartridge for everything. This sorts what everybody has into the kinds their guns take, and keeps the books straight.</summary>
    void SortRounds()
    {
        void Turn(int[] at, G to, int n) { n = Math.Min(n, at[(int)G.Ammo]); if (n <= 0 || to == G.Ammo) return; Use(at, G.Ammo, n); Make(at, to, n); }
        foreach (var p in People)
        {
            var kinds = new List<G>(); foreach (var a in Armoury.Guns) if (p.Inv[(int)a.Id] > 0 && !kinds.Contains(a.Takes[0])) kinds.Add(a.Takes[0]); if (kinds.Count == 0) continue;
            var share = p.Inv[(int)G.Ammo] / kinds.Count; foreach (var k in kinds) Turn(p.Inv, k, share); if (!kinds.Contains(G.Ammo)) Turn(p.Inv, kinds[0], p.Inv[(int)G.Ammo]);
        }
        foreach (var b in Buildings) { var n = b.Stock[(int)G.Ammo]; Turn(b.Stock, G.NineRev, n * 4 / 10); Turn(b.Stock, G.Shells, n * 15 / 100); Turn(b.Stock, G.Heavy, n / 10); }
    }
}
