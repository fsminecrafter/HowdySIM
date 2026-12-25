using System.Collections;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>
/// What comes back from something a player does. Alone and on the host it is known at once, and whatever is to happen then happens
/// in the same moment. On a guest it happens when the host has answered and the world on this side shows what has changed.
/// </summary>
public readonly struct Ask<T>
{
    readonly T _now; readonly Errand _out;
    internal Ask(T now) { _now = now; _out = null; } internal Ask(Errand e) { _now = default; _out = e; }
    /// <summary>The answer is here already.</summary>
    public bool Known => _out == null;
    public void Then(Action<T> f) { if (_out == null) f(_now); else _out.Then += v => f(v is T t ? t : default); }
    public static implicit operator Ask<T>(T v) => new(v);
}
/// <summary>A command that has been sent and not been answered yet.</summary>
sealed class Errand { public uint No; public Command Of; public byte[] Told; public long Since; public Action<object> Then; }

// ------------------------------------------------------------------ what the host wants to see before it does as it is told

/// <summary>What must be true of an argument of a command. Only asked when the command comes from a guest.</summary>
[AttributeUsage(AttributeTargets.Parameter)]
public abstract class GuardAttribute : Attribute
{
    /// <summary>Null if it is in order, otherwise what the player is told: the world has moved on since they looked. Throws <see cref="Garbled"/> when no honest game would have sent it.</summary>
    internal abstract string Look(World w, object v);
}
/// <summary>A number between these two, or a text whose length is.</summary>
public sealed class OfAttribute(long lo, long hi) : GuardAttribute
{
    internal override string Look(World w, object v) { var ok = v switch { null => lo <= 0, string s => s.Length >= lo && s.Length <= hi, float f => f >= lo && f <= hi, double d => d >= lo && d <= hi, Vector2 q => q.X >= lo && q.X <= hi && q.Y >= lo && q.Y <= hi, ulong u => u <= (ulong)Math.Max(0, hi), _ => Convert.ToInt64(v) is var n && n >= lo && n <= hi }; return ok ? null : throw new Garbled($"{v} where {lo} to {hi} is asked for"); }
}
/// <summary>A building the player is in, or stands in front of.</summary>
public class HereAttribute : GuardAttribute { internal override string Look(World w, object v) => w.Reaches((Building)v) ? null : "You are not there any more."; }
/// <summary>The same, and there is a business in it.</summary>
public class ShopAttribute : HereAttribute { internal override string Look(World w, object v) => base.Look(w, v) ?? (((Building)v).Biz == null ? "There is no business here." : null); }
/// <summary>The same, and somebody is there to serve.</summary>
public sealed class OpenAttribute : ShopAttribute { internal override string Look(World w, object v) => base.Look(w, v) ?? (w.Staffed((Building)v) ? null : "Nobody is serving."); }
/// <summary>It belongs to the player, wherever they are.</summary>
public sealed class MineAttribute : GuardAttribute { internal override string Look(World w, object v) => w.Holds(v) ? null : "That is not yours."; }
/// <summary>A town the player has founded.</summary>
public sealed class RuleAttribute : GuardAttribute { internal override string Look(World w, object v) => ((Town)v).Founder == w.You ? null : "That is not for you to decide."; }
/// <summary>Somebody within this many metres and in the same building. A number is taken for that of a person.</summary>
public sealed class NearAttribute(float m) : GuardAttribute
{
    internal override string Look(World w, object v)
    {
        var p = w.Player; var (at, inside) = v switch { int i => w.P(i) is { } q ? (q.Pos, q.In) : throw new Garbled("nobody has that number"), Person q => (q.Pos, q.In), Animal a => (a.Pos, -1), _ => throw new Garbled("nothing to be near to") }; return inside == p.In && Vector2.DistanceSquared(at, p.Pos) <= m * m ? null : "They are too far away.";
    }
}
/// <summary>The player themselves.</summary>
public sealed class MeAttribute : GuardAttribute { internal override string Look(World w, object v) => v == w.Player ? null : throw new Garbled("somebody else"); }
/// <summary>Somebody who rides with the player or belongs to their outfit.</summary>
public sealed class MateAttribute : GuardAttribute { internal override string Look(World w, object v) => v is Person p && (w.Me.Crew.Contains(p.Id) || w.Mine(p)) ? null : "They do not ride with you."; }
/// <summary>A moment that is still to come, but not further off than this many minutes.</summary>
public sealed class AheadAttribute(double most) : GuardAttribute { internal override string Look(World w, object v) => (double)v - w.Time is var d && d <= most + 60 ? d > 0 ? null : "It is past that already." : throw new Garbled("too far ahead"); }
/// <summary>Nothing has to be true of it, or the action itself looks.</summary>
public sealed class AnyAttribute : GuardAttribute { internal override string Look(World w, object v) => null; }
/// <summary>May be nothing at all: null, or for goods the end of the list.</summary>
[AttributeUsage(AttributeTargets.Parameter)] public sealed class OrNoneAttribute : Attribute;

/// <summary>Can only be done when dead.</summary>
[AttributeUsage(AttributeTargets.Method)] public sealed class DeadAttribute : Attribute;
/// <summary>Can be done at any time, also when dead or while one lets the time pass.</summary>
[AttributeUsage(AttributeTargets.Method)] public sealed class AlwaysAttribute : Attribute;
/// <summary>The page asks for it in every picture until it has happened: it is only sent once.</summary>
[AttributeUsage(AttributeTargets.Method)] public sealed class OnceAttribute : Attribute;

/// <summary>One line of the table of commands, as it goes over the wire.</summary>
sealed class Command
{
    public int At; public MethodInfo M; public ParameterInfo[] P; public GuardAttribute[][] G; public bool[] None; public Type Of; public bool Dead, Always, Once; public string Name;
    public Command(MethodInfo m) { M = m; P = m.GetParameters(); G = [.. P.Select(p => p.GetCustomAttributes<GuardAttribute>().ToArray())]; None = [.. P.Select(p => p.IsDefined(typeof(OrNoneAttribute)))]; Of = m.ReturnType.GetGenericArguments()[0]; Dead = m.IsDefined(typeof(DeadAttribute)); Always = m.IsDefined(typeof(AlwaysAttribute)); Once = m.IsDefined(typeof(OnceAttribute)); Name = $"{Say(Of)} {m.Name}({string.Join(", ", P.Select(p => Say(p.ParameterType)))})"; }
    static string Say(Type t) => t.IsGenericType ? $"{t.Name}<{string.Join(",", t.GetGenericArguments().Select(Say))}>" : t.Name;
    readonly FieldInfo _now = null; public object Value(object r) => (_now ?? M.ReturnType.GetField("_now", BindingFlags.Instance | BindingFlags.NonPublic))!.GetValue(r);
    public bool Fits(string name, object[] with) { if (M.Name != name || P.Length != with.Length) return false; for (var i = 0; i < P.Length; i++) { var t = P[i].ParameterType; if (with[i] == null ? t.IsValueType && Nullable.GetUnderlyingType(t) == null : !t.IsInstanceOfType(with[i])) return false; } return true; }

    /// <summary>Every command there is, in the same order on both sides.</summary>
    public static readonly Command[] All = [.. typeof(Hands).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly).Where(m => m.ReturnType.IsGenericType && m.ReturnType.GetGenericTypeDefinition() == typeof(Ask<>)).Select(m => new Command(m)).OrderBy(c => c.Name, StringComparer.Ordinal).Select((c, i) => { c.At = i; return c; })];
    static readonly ILookup<string, Command> _named = All.ToLookup(c => c.M.Name);
    public static Command Find(string name, object[] with) { foreach (var c in _named[name]) if (c.Fits(name, with)) return c; throw new MissingMethodException($"{name} hands on other things than it was given"); }
    public static readonly ulong Schema = All.Aggregate(0xC0FFEEul, (h, c) => { h = Loom.Letters(c.Name, h); foreach (var p in c.P) if ((Nullable.GetUnderlyingType(p.ParameterType) ?? p.ParameterType) is { IsEnum: true } e) foreach (var n in Enum.GetNames(e)) h = Loom.Letters(n, h); return h; });
}

/// <summary>
/// Everything a player can do, one line each: the name and the arguments it has in the world, and what the host looks at when a
/// guest asks for it. Alone and on the host a line simply does it. On a guest it is written down, sent, and done there.
/// To add one, write a public method that returns <c>Ask&lt;T&gt;</c>, here or in another part of this class. See API.md.
/// </summary>
public sealed partial class Hands
{
    readonly World W; internal Hands(World w) => W = w;
    /// <summary>A number for the whole table. Both sides have to have the same.</summary>
    public static ulong Schema => Command.Schema;
    /// <summary>The names of all commands, for the test that looks for actions that go past this table.</summary>
    public static IEnumerable<string> Names => Command.All.Select(c => c.M.Name).Distinct();

    /// <summary>The command being done comes from a guest, so it may ask for anything.</summary>
    bool Far; string _no;
    /// <summary>For commands that do not answer with a text: tells the guest why it was not done.</summary>
    bool Deny(string why) { _no = why; return false; }

    Ask<T> Go<T>(Func<T> act, object[] with = null, [CallerMemberName] string name = null) => W.Courier == null ? new Ask<T>(act()) : new Ask<T>(Send(name, with ?? []));
    Ask<bool> Do(Action act, object[] with = null, [CallerMemberName] string name = null) { if (W.Courier != null) return new Ask<bool>(Send(name, with ?? [])); act(); return new Ask<bool>(true); }

    // ------------------------------------------------------------------ whatever lies at hand

    /// <summary>One of the things offered where one stands. The host makes the list itself and only does what is on it.</summary>
    public Ask<string> Perform([Any] Option o) => Go(() => !Far ? W.Perform(o) : W.Offered(o) is { } q ? W.Perform(q) : "That cannot be done from here any more.", [o]);
    public Ask<string> Take(Item i) => Go(() => W.Take(i), [i]);
    public Ask<string> Consume(G g) => Go(() => W.Consume(g), [g]);
    public Ask<bool> PutDown(G g, [Of(1, 99999)] int n) => Do(() => W.PutDown(g, n), [g, n]);
    public Ask<bool> ReadPaper([Any] Town t) => Do(() => W.ReadPaper(t), [t]);
    public Ask<bool> Spend(Knack k, [Of(-1, 1)] int by) => Go(() => W.Spend(k, by), [k, by]);
    [Dead] public Ask<bool> NewLife([Of(1, 24)] string first, [Of(1, 24)] string last, bool female) => Do(() => { W.NewLife(first, last, female); W.Served.Fresh = true; }, [first, last, female]);
    public Ask<bool> Arrive([Any] Look l) => Do(() => { if (Far && (!W.Served.Fresh || !World.Becoming(W.Player, l))) { Deny(W.Served.Fresh ? "Nobody looks like that." : "You have been seen already."); return; } W.Arrive(l); W.Served.Fresh = false; }, [l]);

    // ------------------------------------------------------------------ guns, the belt and the horse

    public Ask<string> LoadWith(G gun, G round) => Go(() => W.LoadWith(gun, round), [gun, round]);
    public Ask<bool> Hang([OrNone] G g) => Do(() => { if (!Far || Has(g)) W.Hang(g); }, [g]);
    public Ask<bool> Choose([OrNone] G g) => Do(() => { if (!Far || Has(g)) W.Choose(g); }, [g]);
    public Ask<bool> ChooseOff(bool both, [OrNone] G first) => Do(() => { if (!Far || Has(first)) W.ChooseOff(both, first); }, [both, first]);
    bool Has(G g) => g == G.Count || W.Player.Inv[(int)g] > 0 || Deny($"You have no {Goods.Name(g).ToLowerInvariant()}.");
    public Ask<string> Sling([Of(0, 3)] int i) => Go(() => W.Sling(i), [i]);
    public Ask<string> FeedNag() => Go(W.FeedNag);
    public Ask<bool> Mount([Me] Person p, [Near(8)] Animal h) => Do(() => { if (Far && (h != W.Nag || p.Riding >= 0)) { Deny("You cannot get on that one."); return; } W.Mount(p, h); }, [p, h]);
    public Ask<bool> Dismount([Me] Person p) => Do(() => { if (!Far || p.Riding >= 0) W.Dismount(p); }, [p]);

    // ------------------------------------------------------------------ over the counter

    public Ask<int> Sell([Open] Building b, [Me] Person to, G g, [Of(1, 99999)] int n) => Go(() => W.Sell(b, to, g, n), [b, to, g, n]);
    public Ask<int> BuyFrom([Open] Building b, [Me] Person from, G g, [Of(1, 99999)] int n) => Go(() => W.BuyFrom(b, from, g, n), [b, from, g, n]);
    public Ask<bool> Shoplift([Shop] Building b, G g) => Go(() => W.Shoplift(b, g), [b, g]);
    public Ask<string> Bespeak([Open] Building b, G g) => Go(() => W.Bespeak(b, g), [b, g]);
    public Ask<int> Collect([Shop] Building b) => Go(() => W.Collect(b), [b]);
    public Ask<string> Improve([Open] Building b, G gun, [Of(1, 4)] Fit f) => Go(() => W.Improve(b, gun, f), [b, gun, f]);
    public Ask<string> AskBack([Shop] Building b) => Go(() => W.AskBack(b), [b]);
    public Ask<string> BuyGarb([Shop] Building b, G g, [Any] byte cut, [Any] byte tint) => Go(() => !Far || Garb.Is(g) && Garb.Sold(g).Any(i => i == cut) && tint < Garb.Tints(g) ? W.BuyGarb(b, g, cut, tint) : "They do not make them like that.", [b, g, cut, tint]);
    public Ask<string> Don([Any] Rag r) => Go(() => W.Don(r), [r]);
    public Ask<string> Doff(G g) => Go(() => !Far || Garb.Is(g) ? W.Doff(g) : null, [g]);
    public Ask<string> SitDown([Shop] Building b, [Any] byte style, [Any] byte colour, [Any] byte beard) => Go(() => !Far || World.Becoming(W.Player, style, colour, beard) ? W.SitDown(b, style, colour, beard) : "Nobody can cut it like that.", [b, style, colour, beard]);

    // ------------------------------------------------------------------ inns, beds and waiting

    public Ask<string> Lodge([Open] Building b, [Any] int bed, [Of(1, 30)] int nights) => Go(() => W.Lodge(b, bed, nights), [b, bed, nights]);
    public Ask<string> Dine([Open] Building b, Dish d) => Go(() => W.Dine(b, d), [b, d]);
    public Ask<string> Bathe([Open] Building b) => Go(() => { if (Far && !World.Lets(b)) return "There is no tub here."; var no = W.Bathe(b); if (no == null) W.Emit(Fxk.Splash, W.Player.X, W.Player.Y); return no; }, [b]);
    public Ask<string> BeginStay([Here] Building b, [Ahead(World.LongestStay * 1440.0)] double until) => Go(() => W.BeginStay(b, until), [b, until]);
    [Always, Once] public Ask<bool> EndStay() => Do(() => W.EndStay());
    public Ask<string> SitOnBed() => Go(W.SitOnBed);
    public Ask<bool> SleepUntil([Ahead(World.LongestSleep)] double at) => Do(() => W.SleepUntil(at), [at]);
    [Once] public Ask<bool> GetUp() => Do(W.GetUp);
    [Once] public Ask<bool> Rouse([Of(0, 80)] string why) => Do(() => W.Rouse(why), [why]);

    // ------------------------------------------------------------------ cards

    public Ask<string> SitDown([Near(8)] int with, [Of(0, 1000000)] long stake) => Go(() => W.SitDown(with, stake), [with, stake]);
    public Ask<bool> Hit(bool palm = false) => Do(() => W.Hit(palm), [palm]);
    public Ask<bool> Stand() => Do(W.Stand);
    [Always, Once] public Ask<bool> LeaveCards() => Do(() => W.Table = null);
    [Always, Once] public Ask<bool> LeaveTable() => Do(W.LeaveTable);
    public Ask<string> PokerBid(Wager b) => Go(() => W.PokerBid(b), [b]);
    public Ask<string> PokerChange([Of(0, 31)] int keep) => Go(() => W.PokerChange(keep), [keep]);
    public Ask<string> PokerSlip([Of(0, 4)] int at) => Go(() => W.PokerSlip(at), [at]);
    public Ask<bool> PokerBottom(bool on) => Do(() => W.PokerBottom(on), [on]);
    public Ask<string> PokerAccuse([Any] int who) => Go(() => W.PokerAccuse(who), [who]);

    // ------------------------------------------------------------------ people

    public Ask<string> BeginTalk([Near(6)] Person q) => Go(() => W.BeginTalk(q), [q]);
    [Always, Once] public Ask<bool> EndTalk() => Do(W.EndTalk);
    [Once] public Ask<bool> Speak(Topic t, [Of(0, 400)] string said, [Any] int about = -1) => Do(() => { if (!Far || t == Topic.Free || W.Topics().Any(q => q.t == t && q.about == about)) W.Speak(t, Far && t != Topic.Free ? null : said, about); }, [t, said, about]);
    /// <summary>What can be said just now. On a guest the host is asked again whenever something has been said; <see cref="Topics"/> does that.</summary>
    public Ask<List<(Topic t, string label, int about)>> AskTopics() => Go(W.Topics);
    public Ask<bool> TakeAlong([Mate] Person p) => Do(() => { if (Far && (W.WithMe(p) || W.Company().Count >= World.CrewMost || Vector2.Distance(p.Pos, W.Player.Pos) >= 16)) { Deny("Go and ask them."); return; } W.TakeAlong(p); }, [p]);
    public Ask<bool> PartWith([Mate] Person p) => Do(() => W.PartWith(p), [p]);
    public Ask<bool> LetGo([Mate] Person p) => Do(() => W.LetGo(p), [p]);
    /// <summary>Tells several riders the same thing, and says how many of them nodded.</summary>
    public Ask<int> Order([Any] List<Person> some, Cue what, [Any, OrNone] Person at, [Any] Vector2 spot) => Go(() => { if (Far && (some.Count > World.CrewMost + 2 || at == null && what is Cue.Attack or Cue.Rob || at != null && Vector2.Distance(at.Pos, W.Player.Pos) > 160)) { Deny("They look at you and do not understand."); return 0; } var yes = 0; foreach (var p in some) if (W.Order(p, what, at, spot)) yes++; if (what is Cue.Attack or Cue.Rob && yes > 0 && at != null) W.Egged(at, what); return yes; }, [some, what, at, spot]);
    public Ask<bool> Box([Of(-1L << 50, 1L << 50)] long c) => Do(() => W.Box(c), [c]);

    // ------------------------------------------------------------------ cupboards, tills and the vault

    public Ask<int> TakeOut(G g, [Of(1, 99999)] int n) => Go(() => W.TakeOut(g, n), [g, n]);
    public Ask<long> TakeCash() => Go(W.TakeCash);
    public Ask<int> PutAway_(G g, [Of(0, 99999)] int n) => Go(() => W.PutAway_(g, n), [g, n]);
    public Ask<bool> SaveUp([Of(0, 1L << 50)] long c) => Do(() => W.SaveUp(c), [c]);
    [Always, Once] public Ask<bool> CloseUp() => Do(() => W.Rummaging = null);
    /// <summary>Where the dial of the vault stands. The page turns it with <see cref="Dial"/>.</summary>
    public Ask<bool> SetDial([Here] Building b, [Of(0, 100)] float at) => Do(() => { if (AtDial(b)) W.StrongOf(b).At = at % 100; }, [b, at]);
    public Ask<bool> TryDial([Here] Building b) { if (W.Courier != null) { Settle(b); _dialAt = -1; } return Go(() => (!Far || AtDial(b)) && W.TryDial(b), [b]); }
    bool AtDial(Building b) => b.Biz != null && b.Strong is { Open: false } && W.Player.In == b.Id && W.Options().Any(o => o.Act == Act.Dial) || Deny("You are not at the vault.");

    // ------------------------------------------------------------------ the bank, one's own business, freight

    public Ask<string> Bank([Of(0, 3)] int what, [Of(0, long.MaxValue)] long c) => Go(() => W.Bank(what, c), [what, c]);
    public Ask<string> Draw([Mine] Building b, [Of(0, long.MaxValue)] long c) => Go(() => W.Draw(b, c), [b, c]);
    public Ask<string> Fund([Mine] Building b, [Of(0, long.MaxValue)] long c) => Go(() => W.Fund(b, c), [b, c]);
    public Ask<bool> SetWage([Mine] Building b, [Any] Slot s, [Of(-100, 99999)] int wage) => Do(() => W.SetWage(b, s, wage), [b, s, wage]);
    public Ask<bool> LetGo([Mine] Building b, [Any] Slot s) => Do(() => W.LetGo(b, s), [b, s]);
    public Ask<bool> Hire([Mine] Building b, [Any] Slot s, [Me] Person p) => Do(() => { if (Far && s.Worker >= 0) { Deny("Somebody has that job."); return; } W.Hire(b, s, p); }, [b, s, p]);
    public Ask<string> TakeLoad([Any] Haul h) => Go(() => !Far || W.Posted(h) ? W.TakeLoad(h) : "It is not on the board here.", [h]);
    public Ask<bool> DropLoad() => Do(W.DropLoad);

    // ------------------------------------------------------------------ the post office and the notice board. Each of them looks for the counter itself

    public Ask<string> CollectMail() => Go(W.CollectMail);
    public Ask<string> WriteTo([Any] int id, [Of(0, 3)] int tone, [Of(0, 50000)] long cents) => Go(() => W.WriteTo(id, tone, cents), [id, tone, cents]);
    public Ask<string> CableTo([Any] int town, [Of(0, 2)] int what, [Of(0, 1 << 24)] int arg, [Of(0, 50000)] long cents) => Go(() => W.CableTo(town, what, arg, cents), [town, what, arg, cents]);
    public Ask<string> PutWord([Of(0, 400)] string text) => Go(() => W.PutWord(text), [text]);
    public Ask<string> CallTo([Any] int feeler, [Any] int who, [Of(0, 400)] string text) => Go(() => W.CallTo(feeler, who, text), [feeler, who, text]);
    public Ask<string> TakeBag([Any] int town) => Go(() => W.TakeBag(town), [town]);
    public Ask<string> HandInBag() => Go(W.HandInBag);
    /// <summary>The host looks at the board itself, and only gives what hangs there.</summary>
    public Ask<string> Accept(Want kind, [Any] int id) => Go(() => !Far || W.OnBoard(kind, id) ? W.Accept(kind, id) : "It is not on the board here.", [kind, id]);
    public Ask<string> Forsake([Any] int id) => Go(() => W.Forsake(id), [id]);

    // ------------------------------------------------------------------ building and furnishing

    public Ask<string> Stake(BKind k, [Of(0, 1 << 20)] int x, [Of(0, 1 << 20)] int y, [Of(0, 3)] int f, Tier tier = Tier.Plain) => Go(() => Far && Vector2.Distance(new(x, y), W.Player.Pos) > 130 ? "Too far off. Walk over there first." : W.Stake(k, x, y, f, tier), [k, x, y, f, tier]);
    public Ask<string> HireBuilders([Mine] Project p, [Of(0, 1L << 50)] long budget) => Go(() => Far && p.Done ? "It is finished." : W.HireBuilders(p, budget), [p, budget]);
    public Ask<string> Scrap([Any] Building b) => Go(() => !Far || W.MayScrap(b) ? W.Scrap(b) : "That is not yours to pull down.", [b]);
    public Ask<string> LeaveIt([Mine] Building b) => Go(() => W.LeaveIt(b), [b]);
    public Ask<string> OfferUp([Mine] Building b, [Of(0, 1L << 50)] long ask) => Go(() => W.OfferUp(b, ask), [b, ask]);
    public Ask<string> FitUp([Here] Building b, [Any] Craft c, [Any] FurnItem f) => Go(() => !Far || c.Kind == f.Kind && World.Sound(b, f) && MathF.Abs(c.W - f.W) < 0.01f && MathF.Abs(c.D - f.D) < 0.01f ? W.FitUp(b, c, f) : "It does not go there.", [b, c, f]);
    public Ask<string> Shift([Here] Building b, [Any] int item, [Any] FurnItem to) => Go(() => !Far || (uint)item < (uint)W.PlanOf(b).Items.Count && World.Sound(b, to) && W.PlanOf(b).Items[item] is var was && was.W == to.W && was.D == to.D ? W.Shift(b, item, to) : "It does not go there.", [b, item, to]);
    public Ask<string> TakeApart([Here] Building b, [Any] int item) => Go(() => !Far || (uint)item < (uint)W.PlanOf(b).Items.Count ? W.TakeApart(b, item) : "It is gone.", [b, item]);

    // ------------------------------------------------------------------ land and animals

    public Ask<string> BuyPlot([Of(0, 1 << 20)] int x, [Of(0, 1 << 20)] int y, [Of(1, 400)] int w, [Of(1, 400)] int h) => Go(() => W.BuyPlot(x, y, w, h), [x, y, w, h]);
    public Ask<string> LayField([Of(0, 1 << 20)] int x, [Of(0, 1 << 20)] int y, [Of(1, 200)] int nx, [Of(1, 200)] int ny, Crop want = Crop.None) => Go(() => W.LayField(x, y, nx, ny, want), [x, y, nx, ny, want]);
    public Ask<string> LayPen([Of(0, 1 << 20)] int x, [Of(0, 1 << 20)] int y, [Of(1, 400)] int w, [Of(1, 400)] int h) => Go(() => W.LayPen(x, y, w, h), [x, y, w, h]);
    public Ask<string> SetUse([Mine] Plot p, PlotUse u) => Go(() => W.SetUse(p, u), [p, u]);
    public Ask<string> ClearPlot([Mine] Plot p) => Go(() => W.ClearPlot(p), [p]);
    public Ask<string> SellPlot([Mine] Plot p) => Go(() => W.SellPlot(p), [p]);
    public Ask<string> SetHands([Mine] Building b, [Of(0, 99)] int n) => Go(() => b.Biz == null || Far && b.Spec.Jobs.Length == 0 ? null : W.SetHands(b, n), [b, n]);
    public Ask<string> Clear([Mine] Field f) => Go(() => W.Clear(f), [f]);
    public Ask<string> Clear([Mine] Paddock p) => Go(() => W.Clear(p), [p]);
    /// <summary>What is to grow in a field from now on.</summary>
    public Ask<bool> Plant([Mine] Field f, Crop c) => Do(() => { f.Want = c; if (!f.State.Contains((byte)1)) f.Crop = c; }, [f, c]);
    /// <summary>How much of the harvest stays on the farm.</summary>
    public Ask<bool> Spare([Mine] Building farm, [Of(-1, 99999)] int keep) => Do(() => farm.Keep = keep, [farm, keep]);
    public Ask<string> BuyHead([Mine] Building to, Species k, [Of(1, 999)] int n) => Go(() => Far && to.Kind is not (BKind.Farm or BKind.Ranch) ? "There is nowhere to put them." : W.BuyHead(to, k, n), [to, k, n]);
    public Ask<string> SellHead([Mine] Building from, Species k, [Of(1, 99999)] int n) => Go(() => W.SellHead(from, k, n), [from, k, n]);

    // ------------------------------------------------------------------ a town of one's own

    public Ask<(Town t, string no)> Charter([Of(0, 1 << 20)] float x, [Of(0, 1 << 20)] float y, [Of(0, 60)] string name, bool own, [Of(0, 1L << 50)] long chest) => Go(() => W.Charter(x, y, name, own, chest), [x, y, name, own, chest]);
    /// <summary>A name for a town of this kind that nobody has used yet.</summary>
    public Ask<string> NameTown([Of(0, 24)] string kind) => Go(() => W.NameTown(kind), [kind]);
    public Ask<string> LayStreet([Rule] Town t, [Of(0, 1 << 20)] float ax, [Of(0, 1 << 20)] float ay, [Of(0, 1 << 20)] float bx, [Of(0, 1 << 20)] float by) => Go(() => W.LayStreet(t, ax, ay, bx, by), [t, ax, ay, bx, by]);
    public Ask<string> DropStreet([Rule] Town t, [Any] int k) => Go(() => W.DropStreet(t, k), [t, k]);
    public Ask<string> SetAside([Rule] Town t, [Of(-4096, 1 << 20)] int x, [Of(-4096, 1 << 20)] int y, [Of(0, 4096)] int w, [Of(0, 4096)] int h, [OrNone] Zoned? use) => Go(() => W.SetAside(t, x, y, w, h, use), [t, x, y, w, h, use]);
    public Ask<string> Order([Rule] Town t, BKind k, [Of(0, 1 << 20)] int x, [Of(0, 1 << 20)] int y, [Of(0, 3)] int f) => Go(() => W.Order(t, k, x, y, f), [t, k, x, y, f]);
    public Ask<string> OrderRail([Rule] Town t) => Go(() => W.OrderRail(t), [t]);
    public Ask<bool> SetForce([Rule] Town t, [Of(-1, 99)] int men) => Do(() => W.SetForce(t, men), [t, men]);
    public Ask<string> Uniform([Rule] Town t) => Go(() => W.Uniform(t), [t]);
    public Ask<string> BuyWagon([Rule] Town t) => Go(() => W.BuyWagon(t), [t]);
    public Ask<bool> SetRates([Rule] Town t, [Of(-1, 99)] int tax, [Of(-1, 99)] int levy) => Do(() => W.SetRates(t, tax, levy), [t, tax, levy]);
    /// <summary>Puts money into the chest, or takes it out when it is less than nothing.</summary>
    public Ask<string> Chest([Rule] Town t, [Of(-1L << 50, 1L << 50)] long c) => Go(() => W.Chest(t, c), [t, c]);
    /// <summary>Whether the council may do as it thinks best.</summary>
    public Ask<bool> SetAuto([Rule] Town t, bool on) => Do(() => t.Auto = on, [t, on]);
    /// <summary>Whether the chest helps those who are short to open a trade.</summary>
    public Ask<bool> SetGrants([Rule] Town t, bool on) => Do(() => t.Grants = on, [t, on]);
    public Ask<string> Appoint([Rule] Town t, [Any] Person p) => Go(() => W.Appoint(t, p), [t, p]);
    public Ask<bool> Discharge([Rule] Town t) => Do(() => W.Discharge(t), [t]);

    // ------------------------------------------------------------------ what a page asks for in every picture

    List<(Topic t, string label, int about)> _topics = []; long _askedAt; int _askedOf = -1; bool _asking;
    /// <summary>What can be said just now. A guest has the list the host sent last.</summary>
    public List<(Topic t, string label, int about)> Topics()
    {
        if (W.Courier == null) return W.Topics(); if (W.Conv is not { } c) { _topics = []; _askedOf = -1; return _topics; } var of = c.With * 1000 + c.Lines.Count * 2 + (c.Waiting ? 1 : 0); var now = Environment.TickCount64;
        if (_asking && now - _askedAt > 4000) _asking = false; if (!_asking && (of != _askedOf && now - _askedAt > 150 || now - _askedAt > 1500)) { _asking = true; _askedOf = of; _askedAt = now; AskTopics().Then(l => { _asking = false; _topics = l ?? []; }); } return _topics;
    }

    float _dialAt = -1, _dialTold = -1; int _dialOf = -1; long _dialSent, _dialMoved;
    /// <summary>Turns the dial of a vault. To be called in every picture: on a guest it moves at once, and the host hears of it ten times a second.</summary>
    public void Dial(Building b, float by)
    {
        if (W.Courier == null) { if (by != 0) W.Dial(b, by); return; } var v = W.StrongOf(b); var now = Environment.TickCount64; if (_dialOf != b.Id) { _dialOf = b.Id; _dialAt = -1; } if (by != 0) { if (_dialAt < 0) _dialAt = _dialTold = v.At; _dialAt = ((_dialAt + by) % 100 + 100) % 100; _dialMoved = now; }
        if (_dialAt < 0) return; v.At = _dialAt; if (now - _dialSent > 100) Settle(b); if (now - _dialMoved > 1500) _dialAt = -1; /* from here on what the host says goes */
    }
    void Settle(Building b) { if (_dialAt < 0 || _dialAt == _dialTold) return; _dialTold = _dialAt; _dialSent = Environment.TickCount64; SetDial(b, _dialAt); }
}

public sealed partial class Seat
{
    /// <summary>They have just got off the train and may still choose what they look like.</summary>
    [JsonIgnore] internal bool Fresh;
}

public sealed partial class World
{
    /// <summary>Guest only: takes the bytes of a command to be sent, reliably and in order. Null on a host and for a player alone, where commands act at once.</summary>
    [JsonIgnore] public Action<byte[]> Courier;
    [JsonIgnore] Hands _by;
    /// <summary>Every player action the screens use: W.By.BuyFrom(...), W.By.Perform(...).</summary>
    [JsonIgnore] public Hands By => _by ??= new(this);
    /// <summary>Host: carries out a command of the player with this body, checked. Returns the answer to send back, or null if it was refused as nonsense.</summary>
    public byte[] Obey(int body, ReadOnlySpan<byte> command) => By.Obey(body, command);
    /// <summary>Guest: an answer from the host has come. To be called on the thread that draws, between two pictures.</summary>
    public void Answered(ReadOnlySpan<byte> answer) => By.Answered(answer);

    /// <summary>
    /// The one switch for it: what guests say to people may go to Claude as well, on the account of whoever has opened the game.
    /// Off, people answer guests in the words the game has itself.
    /// </summary>
    [JsonIgnore] public bool GuestMinds;
    static readonly INarrator Unaided = new OfflineNarrator(); INarrator Voice => _s == _host || GuestMinds ? Narrator : Unaided;
    /// <summary>Whoever puts words into the mouths of two people who meet: nobody, when only a guest can hear them and the host has not agreed to pay for that.</summary>
    INarrator Ears(Person a) => GuestMinds || P(_host.Body) is { } me && a.In == me.In && Vector2.DistanceSquared(a.Pos, me.Pos) < 30 * 30 ? Narrator : Unaided;

    // ------------------------------------------------------------------ what the guards ask

    /// <summary>The player is in this building, or right in front of it.</summary>
    internal bool Reaches(Building b) { var p = Player; return !b.Razed && TrainStop < 0 && (p.In == b.Id || p.In < 0 && b.Contains(p.X, p.Y, 6)); }
    /// <summary>It belongs to the player being served.</summary>
    internal bool Holds(object v) => v switch { Building b => !b.Razed && (b.Owner == You || b.Biz?.Owner == You), Plot p => p.Owner == You && !p.Sold, Field f => B(f.Farm) is { } b && (b.Owner == You || b.Biz?.Owner == You), Paddock p => B(p.Farm) is { } b && (b.Owner == You || b.Biz?.Owner == You), Project p => p.Payer == You, Vehicle c => c.Owner == You, Animal a => a.Owner == You, _ => false };
    /// <summary>The same thing among those offered here and now, or null. The words need not agree, and a number that only means something on the other side is found by its place.</summary>
    internal Option? Offered(Option o) { var l = Options(); foreach (var q in l) if (q.Act == o.Act && q.Id == o.Id) return q; foreach (var q in l) if (q.Act == o.Act && MathF.Abs(q.X - o.X) < 1.2f && MathF.Abs(q.Y - o.Y) < 1.2f) return q; return null; }
    /// <summary>The load hangs on the freight board of the town one stands in.</summary>
    internal bool OnBoard(Want kind, int id) => B(Player.In) is { } b && Notices(b).Exists(n => n.Kind == kind && n.Id == id);
    internal bool Posted(Haul h) => B(h.From) is { } from && B(h.To) != null && h.Carrier < 0 && h.Fee > 0 && Buildings.Exists(b => b.Town == from.Town && Reaches(b)) /* the board of a house is that of the town it belongs to, even if another town is nearer */;
    /// <summary>A piece of furniture that is not longer than the house, nor nowhere.</summary>
    internal static bool Sound(Building b, FurnItem f) => f.Level is >= 0 and < 3 && f.U > -1 && f.U < b.W + 1 && f.V > -1 && f.V < b.D + 1 && f.W is > 0 and < 12 && f.D is > 0 and < 12 && MathF.Abs(f.Rot) < 100;
    internal static bool Becoming(Person p, byte style, byte colour, byte beard) => colour < 8 && (p.Female ? Garb.LadiesHair : Garb.MensHair).Any(q => q.id == style) && (p.Female ? beard == 0 : Garb.Whiskers.Any(q => q.id == beard));
    internal static bool Becoming(Person p, Look l) => (l.HairStyle, l.Hair, l.Beard) == (p.HairStyle, p.Hair, p.Beard) | Becoming(p, l.HairStyle, l.Hair, l.Beard) && l.Skin < 16 && (l.Hat < Garb.Hats.Length || l.Hat == p.Hat) && (l.Coat < Garb.Coats.Length && l.Coat != 3 || l.Coat == p.Coat) && (l.Boots < Garb.Boots.Length || l.Boots == p.Boots) && l.HatColor < 8 && l.CoatColor < 8 && l.BootColor < 6 && l.Shirt < 32 && l.Pants < 16 && l.Height is > 0.87f and < 1.13f;
    /// <summary>What stands in the last paper of a town is known to whoever has bought one.</summary>
    internal void ReadPaper(Town t) { if (t.Papers.Count == 0 || Player.Inv[(int)G.Newspaper] <= 0) return; foreach (var e in t.Papers[^1].Ev) Learn(Player, Events[e], 0); }
}
