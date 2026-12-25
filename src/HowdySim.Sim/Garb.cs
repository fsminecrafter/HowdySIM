using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>Everything about how somebody looks, so that it can be tried on before it is paid for.</summary>
public struct Look
{
    public byte Skin, Hair, HairStyle, Beard, Hat, HatColor, Shirt, Pants, Coat, CoatColor, Boots, BootColor; public float Height;
    public static Look Of(Person p) => new() { Skin = p.Skin, Hair = p.Hair, HairStyle = p.HairStyle, Beard = p.Beard, Hat = p.Hat, HatColor = p.HatColor, Shirt = p.Shirt, Pants = p.Pants, Coat = p.Coat, CoatColor = p.CoatColor, Boots = p.Boots, BootColor = p.BootColor, Height = p.Height };
    public readonly void On(Person p) { p.Skin = Skin; p.Hair = Hair; p.HairStyle = HairStyle; p.Beard = Beard; p.Hat = Hat; p.HatColor = HatColor; p.Shirt = Shirt; p.Pants = Pants; p.Coat = Coat; p.CoatColor = CoatColor; p.Boots = Boots; p.BootColor = BootColor; p.Height = Height; }
}

/// <summary>A hat, a coat or a pair of boots that somebody owns and is not wearing.</summary>
public sealed class Rag { public G Good; public byte Cut, Tint; }

/// <summary>The cuts there are of everything worn, and what each costs beside the plain one.</summary>
public static class Garb
{
    public readonly record struct Cut(string Name, float Price, float Warmth, string About);
    public static readonly Cut[] Hats =
    [
        new("Bareheaded", 0, 0, ""), new("Cattleman's hat", 1, 0.10f, "Felt, creased by hand, and wide enough to drink from."), new("Bowler", 1.1f, 0.08f, "Hard, round and respectable. It stays on in a wind."), new("Flat cap", 0.5f, 0.08f, "Wool. Worn by people who work under a roof."),
        new("Bonnet", 0.7f, 0.10f, "Cotton, tied under the chin, with a deep brim against the sun."), new("Top hat", 2.2f, 0.06f, "Silk over card. Nobody has ever roped a steer in one."), new("Straw hat", 0.4f, 0.02f, "Light and cool. It lasts a summer."), new("Sombrero", 1.3f, 0.10f, "A brim like a cartwheel and a cord to hold it down."),
        new("Gambler's hat", 1.2f, 0.08f, "Low in the crown and flat in the brim, for eyes that prefer the shade."), new("Fur cap", 1.6f, 0.30f, "Beaver outside, with the tail left on. Warm to twenty below."), new("Feathered hat", 2.4f, 0.05f, "Felt, ribbon and most of an ostrich."),
    ];
    public static readonly Cut[] Coats =
    [
        new("No coat", 0, 0, ""), new("Sack coat", 1, 0.5f, "Four buttons and three pockets. It goes with anything."), new("Frock coat", 1.7f, 0.7f, "To the knee, cut close, for bankers and burials."), new("Apron", 0, 0, ""),
        new("Duster", 1.5f, 0.55f, "Linen to the ankles. It keeps the road off everything beneath it."), new("Poncho", 0.7f, 0.6f, "One blanket and one hole. It sheds rain and hides a holster."), new("Waistcoat", 0.6f, 0.22f, "Leaves the arms free, and has a pocket for a watch."), new("Buffalo coat", 2.6f, 1.25f, "It weighs as much as a calf, and nothing gets through it."),
    ];
    public static readonly Cut[] Boots =
    [
        new("Barefoot", 0, 0, ""), new("Work boots", 1, 0.12f, "Pegged soles and iron in the heel."), new("Riding boots", 1.6f, 0.15f, "Tall in the leg, with a heel to hold a stirrup."), new("Town shoes", 1.2f, 0.06f, "Blacked every morning. They do not care for mud."), new("Moccasins", 0.6f, 0.08f, "Soft hide. Nobody hears them coming."),
    ];
    public static Cut[] Cuts(G g) => g == G.Hat ? Hats : g == G.Jacket ? Coats : Boots;
    public static int Tints(G g) => g == G.Boots ? 6 : 8;
    /// <summary>What a shop makes up: everything but bare skin and the apron.</summary>
    public static IEnumerable<int> Sold(G g) { var c = Cuts(g); for (var i = 0; i < c.Length; i++) if (c[i].Price > 0) yield return i; }
    public static bool Is(G g) => g is G.Hat or G.Jacket or G.Boots;
    public static readonly G[] All = [G.Hat, G.Jacket, G.Boots];

    public static readonly (byte id, string name)[] MensHair = [(0, "Short"), (4, "Slicked back"), (6, "Curls"), (2, "Long"), (5, "Tied back"), (3, "Thinning"), (8, "Bald")], LadiesHair = [(0, "Bun"), (1, "Long"), (7, "Braids"), (5, "Tied back"), (6, "Curls"), (4, "Combed back"), (9, "Bobbed")];
    public static readonly (byte id, string name)[] Whiskers = [(0, "Clean shaven"), (1, "Moustache"), (4, "Handlebars"), (3, "Goatee"), (5, "Side whiskers"), (2, "Full beard"), (6, "Long beard")];
}

/// <summary>
/// What people wear. A hat on a head is as much a thing as a hat on a shelf: somebody cut it out of cloth, it was sold,
/// it wears out, it blows off, and whoever finds it may put it on. The books count the ones being worn.
/// </summary>
public sealed partial class World
{
    // ------------------------------------------------------------------ counting it

    public static int Worn(Person p, G g) => g switch { G.Hat => p.Hat > 0 ? 1 : 0, G.Boots => p.Boots > 0 ? 1 : 0, G.Jacket => p.Coat is 0 or 3 ? 0 : 1, _ => 0 };
    /// <summary>What somebody walks in wearing came from wherever they did. Out goes the same way.</summary>
    void Tally(Person p, int sign) { foreach (var g in Garb.All) Ledger.Imported[(int)g] += sign * Worn(p, g); }
    void Leave(Person p) { foreach (var g in Garb.All) Ledger.Exported[(int)g] += Worn(p, g); }
    /// <summary>Changes what a newcomer has on without upsetting the count.</summary>
    void Clad(Person p, Action how) { Tally(p, -1); how(); Tally(p, 1); }
    /// <summary>Everybody in an old book gets the boots they must have had on all along.</summary>
    void Shod() { foreach (var p in People) { if (p == null) continue; if (p.Skill.Length < (int)Trade.Count) { var n = p.Skill.Length; Array.Resize(ref p.Skill, (int)Trade.Count); Array.Fill(p.Skill, 0.1f, n, (int)Trade.Count - n); } } }
    void Outfitted() { foreach (var p in People) { if (p == null) continue; if (p.Age(Day) >= 3) { p.Boots = p.IsPlayer ? (byte)2 : BootsFor(p); p.BootColor = (byte)((uint)(p.Id * 37) % 6); } p.CoatColor = p.HatColor; p.Shorn = Day - (p.Id * 13 & 7); if (!p.Gone) foreach (var g in Garb.All) Ledger.Initial[(int)g] += Worn(p, g); } }

    // ------------------------------------------------------------------ taste

    static byte BootsFor(Person p) => p.Calling switch { Trade.Rancher or Trade.Hunter or Trade.Outlaw or Trade.Lawman or Trade.Teamster => 2, Trade.Banker or Trade.Mayor or Trade.Doctor or Trade.Preacher or Trade.Teacher or Trade.Hotelier or Trade.Undertaker or Trade.Tailor or Trade.Barber => 3, _ => (byte)(p.Female && p.Id % 3 != 0 ? 3 : p.Id % 23 == 7 ? 4 : 1) };
    static byte HatFor(Person p) => p.Female ? (byte)(p.Money > 30000 ? 10 : p.Id % 3 == 0 ? 6 : 4) : (byte)(p.Calling switch { Trade.Banker or Trade.Mayor or Trade.Undertaker => (byte)(p.Id % 2 == 0 ? 5 : 2), Trade.Miner or Trade.Printer or Trade.Founder or Trade.Engineer or Trade.Mason => 3, Trade.Farmer => (byte)(p.Id % 5 < 3 ? 6 : 1), Trade.Shopkeeper or Trade.Bartender or Trade.Doctor or Trade.Barber or Trade.Tailor => 2, Trade.Hunter => 9, Trade.Entertainer => 8, _ => (byte)(p.Id % 11 == 4 ? 7 : p.Id % 9 == 2 ? 8 : 1) });
    static byte CoatFor(Person p) => p.Calling switch { Trade.Banker or Trade.Mayor or Trade.Preacher or Trade.Doctor or Trade.Undertaker => 2, Trade.Rancher or Trade.Teamster or Trade.Outlaw => (byte)(p.Id % 3 == 0 ? 4 : p.Id % 7 == 1 ? 5 : 1), Trade.Hunter => 7, Trade.Bartender or Trade.Barber => 6, _ => (byte)(p.Id % 6 == 3 ? 6 : 1) };
    static byte StyleFor(Person p, G g) => g == G.Hat ? HatFor(p) : g == G.Jacket ? CoatFor(p) : BootsFor(p);
    /// <summary>Puts something on somebody. It must already have been taken off a shelf, a floor or a back.</summary>
    static void Slip(Person p, G g, byte cut, byte tint) { if (g == G.Hat) { p.Hat = cut; p.HatColor = tint; } else if (g == G.Jacket) { p.Coat = cut; p.CoatColor = tint; } else { p.Boots = cut; p.BootColor = tint; } }
    static (byte cut, byte tint) On(Person p, G g) => g == G.Hat ? (p.Hat, p.HatColor) : g == G.Jacket ? (p.Coat, p.CoatColor) : (p.Boots, p.BootColor);

    // ------------------------------------------------------------------ everybody else

    /// <summary>Who in this household goes without: the one who does the buying, or a child of theirs.</summary>
    Person Without(Person p, G g)
    {
        if (Worn(p, g) == 0 && !(g == G.Jacket && p.Coat == 3)) return p; if (g != G.Boots) return null;
        foreach (var id in p.Kids) if (P(id) is { Alive: true, IsPlayer: false } k && k.Home == p.Home && !k.Adult(Day) && k.Age(Day) >= 3 && k.Boots == 0) return k; return null;
    }
    G Undressed(Person p, bool cold) => p.Money > 700 && Without(p, G.Boots) != null ? G.Boots : cold && p.Money > 1500 && Without(p, G.Jacket) != null ? G.Jacket : p.Money > 600 && p.Hat == 0 && R.Chance(0.12f) ? G.Hat : G.Count;
    /// <summary>Bought and put straight on.</summary>
    void PutOn(Person p, G g) { var who = Without(p, g) ?? p; if (Worn(who, g) > 0) return; if (g == G.Jacket && who.Coat == 3 || p.Inv[(int)g] <= 0) return; p.Inv[(int)g]--; Slip(who, g, StyleFor(who, g), (byte)R.I(Garb.Tints(g))); if (who.IsPlayer) Tidy(); }

    /// <summary>Things wear out: boots first, then hats, and a good coat last of all.</summary>
    void Fray(Person p)
    {
        if (p.Gone || p.IsPlayer) return; if (p.Boots > 0 && R.Chance(1 / 150f)) { p.Boots = 0; Ledger.Used[(int)G.Boots]++; } if (p.Hat > 0 && R.Chance(1 / 200f)) { p.Hat = 0; Ledger.Used[(int)G.Hat]++; } if (Worn(p, G.Jacket) > 0 && R.Chance(1 / 260f)) { p.Coat = 0; Ledger.Used[(int)G.Jacket]++; }
        if (p.Age(Day) == 3 && p.Boots == 0 && p.Money == 0 && P(p.Mother)?.Alive != true && P(p.Father)?.Alive != true) { /* an orphan gets something from the church box when somebody buys it */ }
        if (Day - p.Shorn > 13 + p.Id % 9 && !p.Female) p.Shorn = Day; // with a kitchen knife and no mirror
    }
    /// <summary>How well somebody is wrapped up: near 1 for the ordinary coat, hat and boots.</summary>
    static float Wrapped(Person p) => 0.45f + Garb.Coats[Math.Min((int)p.Coat, Garb.Coats.Length - 1)].Warmth * 0.8f + Garb.Hats[Math.Min((int)p.Hat, Garb.Hats.Length - 1)].Warmth + Garb.Boots[Math.Min((int)p.Boots, Garb.Boots.Length - 1)].Warmth + (p.Coat == 3 ? 0.25f : 0);

    // ------------------------------------------------------------------ hats on the ground

    [JsonIgnore] List<Drop> _hats;
    List<Drop> Hats() { if (_hats == null) { _hats = new(); foreach (var d in Drops) if (!d.Gone && d.Good == G.Hat) _hats.Add(d); } _hats.RemoveAll(d => d.Gone || d.N <= 0); return _hats; }
    /// <summary>Off it comes, over there, and somebody will have to go after it.</summary>
    public Drop Unhat(Person p, float dir, float far)
    {
        if (p.Hat == 0 || InUniform(p)) return null; float x = p.X + MathF.Cos(dir) * far, y = p.Y + MathF.Sin(dir) * far; if (p.In >= 0) { var b = B(p.In); var q = b.ToLocal(x, y); q = new(Math.Clamp(q.X, 0.4f, b.W - 0.4f), Math.Clamp(q.Y, 0.4f, b.D - 0.4f)); var o = b.ToWorld(q.X, q.Y); x = o.X; y = o.Y; } else { x = Math.Clamp(x, 2, S - 3); y = Math.Clamp(y, 2, S - 3); if ((Block[Idx(x, y)] & (byte)(Blk.Wall | Blk.Water)) != 0) { x = p.X; y = p.Y; } }
        var d = Lay(G.Hat, 1, x, y, p.In, p.Level, 0, dir, p.Hat | p.HatColor << 8); d.Born = Time; d.FX = p.X; d.FY = p.Y; d.FZ = (p.Riding >= 0 ? 2.5f : 1.68f) * SizeOf(p); d.Whose = p.Id; p.Hat = 0; if (_hats != null) _hats.Add(d); Emit(Fxk.Cloth, x, y); return d;
    }
    public static string Called(Drop d) => d.Good == G.Hat && (d.Look & 255) is var c && c > 0 && c < Garb.Hats.Length ? Garb.Hats[c].Name.ToLowerInvariant() : Goods.Name(d.Good).ToLowerInvariant();
    /// <summary>A lying hat worth stooping for: one's own from a good way off, a stranger's when it is close and nobody seems to want it.</summary>
    Drop HatNear(Person p)
    {
        Drop best = null; var bd = 26f; foreach (var d in Hats()) { if (d.In >= 0 || Time - d.Born < 0.9) continue; var q = Vector2.Distance(new(d.X, d.Y), p.Pos); var own = d.Whose == p.Id; if (q >= bd || !own && (q > 7 || p.Honest > 0.6f && Time - d.Born < 1440 && P(d.Whose) is { Alive: true } || p.Money > 40000)) continue; bd = q; best = d; }
        return best;
    }
    int DonStep(Person p, PlanStep s)
    {
        if (s.A < 0 || s.A >= Drops.Count || Drops[s.A] is not { Gone: false, Good: G.Hat } d || p.Hat > 0) return -1; if (Vector2.Distance(new(d.X, d.Y), p.Pos) > 2) return -1; p.Pose = Pose.Crouch; if (s.T < 1.2f) return 0; TakeHat(p, d); Emit(Fxk.Cloth, p.X, p.Y); return 1;
    }
    /// <summary>The hat goes from the ground to the head. Whatever was on the head stays with its owner.</summary>
    void TakeHat(Person p, Drop d) { d.N--; if (d.N <= 0) d.Gone = true; Slip(p, G.Hat, (byte)Math.Clamp(d.Look & 255, 1, Garb.Hats.Length - 1), (byte)((d.Look >> 8) % 8)); }

    /// <summary>In a real wind people walk with one hand on their hats. Those who forget go running after them.</summary>
    void Gusts()
    {
        if (Sky.Wind < 5.2f || !Due(60)) return; for (var i = 0; i < 3; i++) { var p = People[R.I(People.Count)]; if (!p.Alive || p.In >= 0 || p.Hat is 0 or 4 or 7 || p.Riding >= 0 || p.IsPlayer) continue; if (Unhat(p, MathF.Atan2(Sky.WindY, Sky.WindX), R.F(2.5f, 5)) != null) { p.NextThink = Math.Min(p.NextThink, Time + 1.2); if (p.Plan.Count > 0 && p.Plan[0].K is Step.Go or Step.Wait) p.Plan.Clear(); } break; }
    }
    /// <summary>A hat left out in the weather is nobody's hat after a week or two.</summary>
    void DayHats() { foreach (var _ in Everyone()) Me.Fresh = MathF.Max(0, Me.Fresh - 0.12f); /* the posters are drawn again in time */ foreach (var d in Hats()) if (Time - d.Born > 1440 * (d.In >= 0 ? 20 : 9)) { Ledger.Used[(int)G.Hat] += d.N; d.N = 0; d.Gone = true; } }

    // ------------------------------------------------------------------ the player's wardrobe

    /// <summary>Keeps the list of what hangs in the wardrobe in step with what is actually carried, however it came or went.</summary>
    public List<Rag> Tidy()
    {
        var p = Player; var l = Courier == null ? Me.Closet : [.. Me.Closet]; foreach (var g in Garb.All) { var have = p.Inv[(int)g]; var n = l.Count(r => r.Good == g); for (var i = l.Count - 1; i >= 0 && n > have; i--) if (l[i].Good == g) { l.RemoveAt(i); n--; } for (; n < have; n++) l.Add(new Rag { Good = g, Cut = (byte)(g == G.Hat && p.Female ? 4 : 1), Tint = (byte)((n * 3 + Day) % Garb.Tints(g)) }); }
        return l;
    }
    /// <summary>What the next one put down looks like: the last in the bundle.</summary>
    int LookOut(G g) { var r = Tidy().FindLast(q => q.Good == g); if (r == null) return 0; Me.Closet.Remove(r); return r.Cut | r.Tint << 8; }
    /// <summary>How somebody looks, for those who are asked to describe them.</summary>
    public static string Attire(Person p)
    {
        static string An(string s) => ("aeiou".Contains(char.ToLowerInvariant(s[0])) ? "an " : "a ") + s.ToLowerInvariant(); var l = new List<string>(); if (p.Hat > 0 && p.Hat < Garb.Hats.Length) l.Add(An(Garb.Hats[p.Hat].Name)); if (p.Coat > 0 && p.Coat < Garb.Coats.Length) l.Add(An(Garb.Coats[p.Coat].Name)); if (p.Boots > 0 && p.Boots < Garb.Boots.Length) l.Add(Garb.Boots[p.Boots].Name.ToLowerInvariant());
        var s = l.Count == 0 ? "bareheaded and barefoot" : "in " + (l.Count == 1 ? l[0] : string.Join(", ", l.Take(l.Count - 1)) + " and " + l[^1]); if (p.Hat == 0 && l.Count > 0) s += ", bareheaded"; if (p.Boots == 0 && l.Count > 0) s += ", barefoot"; if (!p.Female && p.Beard > 0) s += ", with " + p.Beard switch { 1 => "a moustache", 3 => "a goatee", 4 => "a waxed moustache", 5 => "side whiskers", 6 => "a beard to the chest", _ => "a full beard" }; return s;
    }
    /// <summary>Changes into something that is already yours. What was worn goes into the bundle.</summary>
    public string Don(Rag r)
    {
        var p = Player; if (!Tidy().Contains(r)) return "That is gone."; var g = r.Good; var (cut, tint) = On(p, g); var had = Worn(p, g) > 0; Me.Closet.Remove(r); p.Inv[(int)g]--; Slip(p, g, r.Cut, r.Tint); if (had) { p.Inv[(int)g]++; Me.Closet.Add(new Rag { Good = g, Cut = cut, Tint = tint }); } Emit(Fxk.Cloth, p.X, p.Y); Changed(p); return null;
    }
    public string Doff(G g)
    {
        var p = Player; if (Worn(p, g) == 0) return null; if (Room(g) <= 0) return NoRoom(g); var (cut, tint) = On(p, g); Slip(p, g, 0, tint); p.Inv[(int)g]++; Me.Closet.Add(new Rag { Good = g, Cut = cut, Tint = tint }); Emit(Fxk.Cloth, p.X, p.Y); Changed(p); return null;
    }
    /// <summary>A new outline is worth something to somebody the law is after, provided the law was not watching it being put on.</summary>
    void Changed(Person p) { if (Me.MaskBounty <= 0) return; foreach (var q in PeopleNear(p.X, p.Y, 18)) if (!q.IsPlayer && q.Alive && IsLaw(q) && Looking(q, p, 18)) return; Me.Suspect = 0; }

    public long GarbPrice(Building b, G g, int cut) => Math.Max(1, (long)MathF.Round(Ask(b, g) * Garb.Cuts(g)[cut].Price));
    /// <summary>Buys one, made up in the cut and colour asked for, and puts it on.</summary>
    public string BuyGarb(Building b, G g, byte cut, byte tint)
    {
        var p = Player; if (b?.Biz == null || !Garb.Is(g) || !Stocks(b, g)) return "They do not sell them here."; if (!OpenNow(b) || !Staffed(b)) return "There is nobody to serve you."; if (Free(b, g) <= 0) return $"They have no {Goods.Name(g).ToLowerInvariant()} left."; if (Room(g) <= 0) return NoRoom(g); var cost = GarbPrice(b, g, cut); if (p.Money < cost) return "You cannot pay for it.";
        p.Money -= cost; Earn(b, cost); Move(b.Stock, p.Inv, g, 1); Tidy(); var r = Me.Closet.FindLast(q => q.Good == g); r.Cut = cut; r.Tint = tint; Don(r); Emit(Fxk.Coin, p.X, p.Y); foreach (var s in b.Biz.Slots) if (P(s.Worker) is { Alive: true } c && c.In == b.Id) { Know(p, c, 0.02f, 0.015f); break; } return null;
    }

    // ------------------------------------------------------------------ the barber

    public const long Trim = 25, Shave = 15, Dye = 65;
    public static long ShearPrice(Person p, byte style, byte colour, byte beard) => (style != p.HairStyle ? Trim : 0) + (beard != p.Beard ? Shave : 0) + (colour != p.Hair ? Dye : 0) is var n && n > 0 ? n : Trim;
    public string SitDown(Building b, byte style, byte colour, byte beard)
    {
        var p = Player; if (b?.Kind != BKind.Barber || b.Biz == null) return "This is no barber's."; if (!OpenNow(b) || BarberOf(b) == null) return "There is nobody here with a razor."; if (p.Money < ShearPrice(p, style, colour, beard)) return "You cannot pay for it.";
        var i = PlanOf(b).Spots.FindIndex(s => s.Kind == Spot.Seat && !PeopleNear(p.X, p.Y, 14).Any(q => q != p && q.Alive && q.In == b.Id && Vector2.Distance(b.ToWorld(s.U, s.V), q.Pos) < 0.7f)); if (i < 0) return "Both chairs are taken. Wait a minute."; var c = PlanOf(b).Spots[i]; var at = b.ToWorld(c.U, c.V); p.X = p.LastX = at.X; p.Y = p.LastY = at.Y; p.Dir = b.DirOf(MathF.Cos(c.Rot), MathF.Sin(c.Rot)); _shear = (style, colour, beard); Begin(Act.Shear, b.Id, 7, "sitting for the barber"); if (BarberOf(b) is { } c1) Behind(b, c1, p); return null;
    }
    /// <summary>Whoever does the cutting comes round behind the chair that is sat in.</summary>
    void Behind(Building b, Person c, Person who)
    {
        var l = PlanOf(b).Spots; var q = b.ToLocal(who.X, who.Y); Spot at = Spot.Clerk; var bd = 1.6f; foreach (var s in l) if (s.Kind is Spot.Clerk or Spot.Work && Vector2.Distance(new(s.U, s.V), q) is var d && d < bd) { bd = d; at = s.Kind; } if (bd >= 1.6f || c.Doing == "cutting hair") return;
        AbortHauls(c); Do(c, "cutting hair", In(b.Id, at, 0), Wait(10, Pose.Work, "cutting hair")); c.NextThink = Time + 14;
    }
    public Person BarberOf(Building b) { foreach (var s in b.Biz.Slots) if (P(s.Worker) is { Alive: true } p && p.In == b.Id && p.Pose != Pose.Sleep) return p; return null; }
    void ShearStep(Person p)
    {
        var b = B(BusyId); p.Pose = Pose.Sit; if (b?.Biz == null || BarberOf(b) is not { } c) { Busy = null; Toast("The barber has gone off and left you half done."); return; } if ((int)(BusyT / 0.42f) != (int)((BusyT - Dt) / 0.42f)) Emit(Fxk.Snip, p.X, p.Y); if (Vector2.Distance(c.Pos, p.Pos) < 1.5f) c.Dir = MathF.Atan2(p.Y - c.Y, p.X - c.X); if (BusyT < BusyNeed) return; Busy = null; p.Pose = Pose.Stand; p.X = p.LastX = p.X - MathF.Sin(p.Dir) * 0.85f; p.Y = p.LastY = p.Y + MathF.Cos(p.Dir) * 0.85f; var (style, colour, beard) = _shear;
        var cost = Math.Min(p.Money, ShearPrice(p, style, colour, beard)); var other = style != p.HairStyle || colour != p.Hair || beard != p.Beard; p.Money -= cost; Earn(b, cost); p.HairStyle = style; p.Hair = colour; p.Beard = beard; p.Shorn = Day; Know(p, c, 0.03f, 0.03f); Emit(Fxk.Coin, p.X, p.Y); if (other && p.Bounty > 0) Me.Fresh = Math.Min(1, Me.Fresh + (beard != 0 || style != 0 ? 0.7f : 0.6f)); Toast(!other ? "A trim and a shave. You feel like a new coin." : p.Bounty > 0 ? "You hardly know yourself. With luck neither will the law." : "You hardly know yourself.");
    }
    bool Groom(Person p, Town t)
    {
        if (p.Shorn >= Day - 8 - p.Id % 8 || p.Money < 220 || !p.Adult(Day) || p.Female && p.Id % 3 != 0 || !R.Chance(0.35f)) return false; if (Find(t.Id, BKind.Barber, true) is not { } b || Vector2.Distance(b.Center, p.Pos) > 320) return false;
        Do(p, "off to the barber", In(b.Id, Spot.Seat, p.Id % 2), new PlanStep(Step.Shear) { A = b.Id }); return true;
    }
    int ShearSit(Person p, PlanStep s)
    {
        p.Pose = Pose.Sit; var b = B(s.A); if (b?.Biz == null || b.Biz.Closed) return -1; if (BarberOf(b) is not { } hand) return s.T > 14 ? -1 : 0; if (s.T < 1) Behind(b, hand, p); if (s.T < 11) return 0; if (p.Money < Trim) return -1; p.Money -= Trim; Earn(b, Trim); p.Shorn = Day; p.Fun = Math.Min(1, p.Fun + 0.1f); if (!p.Female && R.Chance(0.12f)) p.Beard = Garb.Whiskers[R.I(Garb.Whiskers.Length)].id; if (BarberOf(b) is { } c) Know(p, c, 0.02f, 0.02f); return 1;
    }
    /// <summary>The first minute off the train: you are whoever you say you are, in the clothes you came in.</summary>
    public void Arrive(Look l) { var p = Player; Clad(p, () => l.On(p)); p.Shorn = Day; Me.Closet.Clear(); }
    /// <summary>Freshly cut and decently dressed. It helps with nearly everybody.</summary>
    float Polish(Person p) => (Day - p.Shorn <= 5 ? 0.05f : Day - p.Shorn > 20 ? -0.03f : 0) + (p.Cloth - 0.5f) * 0.05f + (p.Coat is 2 or 1 or 6 ? 0.02f : 0) + (p.Boots == 0 ? -0.05f : 0);
}
