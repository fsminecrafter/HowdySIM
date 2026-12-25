using System.Text;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>
/// Decisions a narrator may take for those who run things: gang leaders, sheriffs, owners of businesses and farmers. Each is
/// something that person could decide, paid for out of their own purse, till or treasury. The player's own things are left alone.
/// </summary>
public sealed partial class World
{
    [JsonIgnore] readonly Dictionary<(string, int), int> _reined = new();
    bool Lately(string what, int id, int days) { if (_reined.TryGetValue((what, id), out var d) && Day - d < days) return true; _reined[(what, id)] = Day; return false; }
    Deed Runs(Building b, out Person o) { o = P(b?.Biz?.Owner ?? -1); return b?.Biz == null || b.Biz.Closed || !b.Done ? Deed.No("Refused: that needs the id of an open business. See businesses.") : o is { IsPlayer: true } ? Deed.No("Refused: that belongs to the player, who decides for themselves.") : o is not { Alive: true } ? Deed.No("Refused: nobody who lives here owns that place.") : o.JailUntil > Time ? Deed.No($"Refused: {o.Name} is locked up.") : Deed.Done(""); }

    // ------------------------------------------------------------------ owners

    /// <summary>A sale, or dearer goods. The market pulls prices back over the next days.</summary>
    public Deed Reprice(Building b, G g, float percent, string why)
    {
        var d = Runs(b, out var o); if (!d.Ok) return d; if ((int)g >= Goods.N || !Stocks(b, g) && !Produces(b, g)) return Deed.No("Refused: they do not sell that."); if (percent is 0 or < -30 or > 30) return Deed.No("Refused: from -30 to 30 per cent."); if (Lately("price", b.Id * 256 + (int)g, 3)) return Deed.No("Refused: that price was changed in the last three days."); var was = Ask(b, g); b.Biz.Mult[(int)g] = Math.Clamp(b.Biz.Mult[(int)g] * (1 + percent / 100), 0.5f, 3); return Deed.Done($"{b.Biz.Name} now asks {Goods.Money(Ask(b, g))} for {Goods.Name(g).ToLowerInvariant()} instead of {Goods.Money(was)}.");
    }
    public Deed Payroll(Building b, float percent, string why)
    {
        var d = Runs(b, out var o); if (!d.Ok) return d; var l = b.Biz.Slots.Where(s => s.Worker >= 0 && s.Worker != o.Id && P(s.Worker) is { IsPlayer: false }).ToList(); if (l.Count == 0) return Deed.No("Refused: nobody works there for wages."); if (percent is 0 or < -20 or > 20) return Deed.No("Refused: from -20 to 20 per cent."); if (Lately("pay", b.Id, 4)) return Deed.No("Refused: the wages were changed in the last four days."); if (percent > 0 && b.Biz.Till < l.Sum(s => (long)s.Wage) * 6) return Deed.No($"Refused: with {Goods.Money(b.Biz.Till)} in the till they cannot raise anybody's pay.");
        foreach (var s in l) { s.Wage = Math.Clamp((int)MathF.Round(s.Wage * (1 + percent / 100)), 40, 900); var r = P(s.Worker).With(o.Id); r.Like = Math.Clamp(r.Like + percent * 0.008f, -1, 1); } if (percent > 0) Strikes.Remove(b.Id); Happen(Ev.Hired, $"{o.Name} has {(percent > 0 ? "raised" : "cut")} wages at {b.Biz.Name}.{Because(why)}", 0.3f, b.Center.X, b.Center.Y, o.Id, place: b.Id, town: b.Town); return Deed.Done($"Wages at {b.Biz.Name} are {(percent > 0 ? "up" : "down")} by {MathF.Abs(percent):0} per cent.");
    }
    public Deed NewHours(Building b, int open, int close)
    {
        var d = Runs(b, out _); if (!d.Ok) return d; if (b.Kind is not (BKind.Store or BKind.Saloon or BKind.Gunsmith or BKind.Bakery or BKind.Tailor or BKind.Barber or BKind.Bank or BKind.Blacksmith or BKind.Livery)) return Deed.No("Refused: only shops keep hours of their own."); if (open is < 4 or > 18 || close is < 9 or > 24 || close - open < 5) return Deed.No("Refused: open from 4 at the earliest, until 24 at the latest, and for at least five hours."); b.Biz.Open = open; b.Biz.Close = close; return Deed.Done($"{b.Biz.Name} is open from {open} to {close} now.");
    }
    public Deed Vacancy(Building b, string why) { var d = Runs(b, out _); if (!d.Ok) return d; if (b.Biz.Slots.Exists(s => s.Worker < 0)) return Deed.No("Refused: they have an open place already."); if (b.Biz.Till < 4000) return Deed.No($"Refused: with {Goods.Money(b.Biz.Till)} in the till they cannot pay another hand."); var n = b.Biz.Slots.Count; TakeOn(b); return b.Biz.Slots.Count > n ? Deed.Done($"{b.Biz.Name} is looking for another hand.") : Deed.No("Refused: there is no room for another hand there."); }
    public Deed LayOff(Building b, Person p, string why) { var d = Runs(b, out var o); if (!d.Ok) return d; if (p == null || p.Job != b.Id || p == o) return Deed.No("Refused: that person does not work there for wages."); if (p.IsPlayer) return Deed.No("Refused: leave the player alone."); if (Lately("sack", b.Id, 3)) return Deed.No("Refused: somebody was let go there in the last three days."); AbortHauls(p); Quit(p); p.DaysJobless = 0; var r = p.With(o.Id); r.Like = Math.Max(-1, r.Like - 0.3f); Lived(p, $"was let go by {o.Name}{(string.IsNullOrWhiteSpace(why) ? "" : $" ({why.Trim().TrimEnd('.')})")}"); Happen(Ev.Hired, $"{o.Name} has let {p.Name} go from {b.Biz.Name}.{Because(why)}", 0.3f, b.Center.X, b.Center.Y, o.Id, p.Id, b.Id, b.Town); return Deed.Done($"{p.Name} is out of work."); }

    // ------------------------------------------------------------------ farmers

    public Deed SowNext(Building b, Crop c, string why) { var d = Runs(b, out _); if (!d.Ok) return d; if (b.Kind != BKind.Farm) return Deed.No("Refused: that is no farm."); if (c == Crop.None) return Deed.No("Refused: say which crop."); var l = Fields.Where(f => f.Farm == b.Id && f.Want != c).ToList(); if (l.Count == 0) return Deed.No("Refused: they have no other field, or grow that everywhere already."); var pick = l.OrderBy(f => f.Growth.Length == 0 ? 0 : f.Growth.Average()).First(); pick.Want = c; return Deed.Done($"{b.Biz.Name} will sow {c.ToString().ToLowerInvariant()} in one of its {Fields.Count(f => f.Farm == b.Id)} fields next time."); }
    public Deed OfferField(Building b, long cents) { var d = Runs(b, out _); if (!d.Ok) return d; if (b.Kind != BKind.Farm) return Deed.No("Refused: that is no farm."); var l = Fields.Where(f => f.Farm == b.Id).ToList(); if (l.Count < 2) return Deed.No("Refused: it is their only field."); if (l.Exists(f => f.Sale > 0)) return Deed.No("Refused: they are selling a field already."); var w = l.MaxBy(f => System.Numerics.Vector2.Distance(b.Center, new(f.X0 + f.NX, f.Y0 + f.NY))); var worth = FieldPrice(w.NX, w.NY); w.Sale = cents <= 0 ? worth : Math.Clamp(cents, worth / 2, worth * 2); w.SaleDay = Day; Happen(Ev.Land, $"{b.Biz.Name} has a field for sale at {Goods.Money(w.Sale)}.", 0.3f, w.X0 + w.NX, w.Y0 + w.NY, b.Biz.Owner, place: b.Id, town: b.Town); return Deed.Done($"A field is for sale at {Goods.Money(w.Sale)}."); }

    // ------------------------------------------------------------------ the law

    public Deed RaisePrice(Town t, Person who, long cents, string why)
    {
        if (t == null) return Deed.No("Refused: unknown town id."); if (Find(t.Id, BKind.Sheriff) == null) return Deed.No("Refused: that town has no sheriff."); if (who is not { Alive: true } || who.IsPlayer) return Deed.No("Refused: it needs somebody who is alive, and not the player: what they are wanted for is settled by what they did."); if (who.Bounty <= 0) return Deed.No($"Refused: {who.Name} is wanted for nothing."); if (cents is < 100 or > 10000) return Deed.No("Refused: from 100 to 10000 cents."); if (t.Treasury < who.Bounty + cents) return Deed.No($"Refused: the treasury holds {Goods.Money(t.Treasury)}, which could not pay it."); if (Lately("bounty", who.Id, 3)) return Deed.No("Refused: that price was raised in the last three days.");
        if (Warrants.Find(w => w.Who == who.Id && !w.Mask && w.Town == t.Id) is { } old) old.Amount += cents; else Warrants.Add(new Warrant { Who = who.Id, Town = t.Id, Amount = cents, Since = Time, For = "by order of the sheriff" }); Tally(who); Happen(Ev.Bounty, $"{t.Name} now pays {Goods.Money(who.Bounty)} for {who.Full}.{Because(why)}", 0.5f, t.CX, t.CY, who.Id, town: t.Id); return Deed.Done($"{who.Name} is worth {Goods.Money(who.Bounty)} now.");
    }
    public Deed StandGuard(Town t, Building b, int hours)
    {
        if (t == null || b == null || b.Town != t.Id || !b.Done) return Deed.No("Refused: it needs a building in that town."); hours = Math.Clamp(hours, 1, 8); var p = People.Find(x => x.Alive && !x.IsPlayer && IsLaw(x) && x.Town == t.Id && x.JailUntil < Time && x.Quarry < 0 && x.FoeUntil < Time && x.Pose != Pose.Sleep && x.Health > 50 && x.Riding < 0 && !(x.Plan.Count > 0 && x.Plan[0].K is Step.Arrest or Step.Attack or Step.Escort)); if (p == null) return Deed.No("Refused: no lawman is free just now."); AbortHauls(p); Do(p, $"keeping an eye on {NameOf(b)}", Go(b.Front), Wait(hours * 60, Pose.Lean)); p.NextThink = Time; return Deed.Done($"{p.Name} goes to stand outside {NameOf(b)} for {hours} hours.");
    }

    // ------------------------------------------------------------------ gangs

    Deed Leads(Gang g, out Person l) { l = P(g?.Leader ?? -1); return g == null || g.Broken ? Deed.No("Refused: it needs the id of a gang that still rides.") : g.Own ? Deed.No("Refused: that is the player's own gang.") : l is not { Alive: true } ? Deed.No("Refused: it has no leader just now.") : l.JailUntil > Time ? Deed.No($"Refused: {l.Name} is locked up.") : Deed.Done(""); }
    public Deed LieLow(Gang g, int days, string why) { var d = Leads(g, out var l); if (!d.Ok) return d; days = Math.Clamp(days, 1, 12); foreach (var f in Fates) if (f.State == "planned" && f.Gang == g.Id && f.Day <= Day + days) return Deed.No($"Refused: something is planned for them already (number {f.Id}). Call that off first."); g.NextJobDay = Math.Max(g.NextJobDay, Day + days); return Deed.Done($"{g.Name} lies low until {Cal.Date(g.NextJobDay)}."); }
    public Deed ShareOut(Gang g) { var d = Leads(g, out _); if (!d.Ok) return d; var l = People.FindAll(p => p.Alive && p.Gang == g.Id && !p.IsPlayer && p.JailUntil < Time); if (g.Loot < 500 || l.Count == 0) return Deed.No($"Refused: there is only {Goods.Money(g.Loot)} to share."); if (Lately("share", g.Id, 5)) return Deed.No("Refused: they shared out in the last five days."); var cut = g.Loot / 2 / l.Count; foreach (var p in l) { g.Loot -= cut; p.Money += cut; if (p.Id != g.Leader) { var r = p.With(g.Leader); r.Like = Math.Min(1, r.Like + 0.05f); } } return Deed.Done($"Each of {l.Count} gets {Goods.Money(cut)}; {Goods.Money(g.Loot)} stays in the chest."); }
    public Deed Overthrow(Gang g, Person p, string why)
    {
        if (g == null || g.Broken || g.Own) return Deed.No("Refused: it needs the id of a gang that still rides and is not the player's."); if (p is not { Alive: true } || p.IsPlayer || p.Gang != g.Id || p.Id == g.Leader || p.JailUntil > Time) return Deed.No("Refused: the new leader must ride with them already and be free."); var l = P(g.Leader); if (l is { Alive: true } && l.JailUntil < Time && p.Brave + p.Temper * 0.5f < l.Brave + l.Temper * 0.5f) return Deed.No($"Refused: {p.Name} is no match for {l.Name}."); if (Lately("chief", g.Id, 12)) return Deed.No("Refused: they had a new leader not long ago.");
        g.Leader = p.Id; Lived(p, $"took over {g.Name}"); if (l is { Alive: true }) { var r = l.With(p.Id); r.Like = Math.Max(-1, r.Like - 0.6f); Lived(l, $"was put out of the lead of {g.Name}"); } Happen(Ev.Gang, $"{p.Name} leads {g.Name} now.{Because(why)}", 0.5f, p.X, p.Y, p.Id, l?.Id ?? -1); return Deed.Done($"{p.Name} leads {g.Name} now.");
    }
}
