using System.Numerics;
using System.Text;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>Something somebody wants to ask the player for, and what they would give for it. It is only a wish until the player gives their word.</summary>
public sealed class Favour
{
    public int Id, Who, Day, Until, Place = -1, Qty, Story = -1; public string Kind = "bring", Text = "", State = "waiting"; public G Good; public long Cents, Reward; public bool Told, Aired; /* they came looking for the player, and they have said what they want */ // waiting, asked, agreed, declined, done, failed
}

public sealed partial class World
{
    public List<Favour> Favours = new(); public int NextFavour; public const int FavourLimit = 40;

    public Favour Wants(Person q) => Favours.Find(f => f.Who == q.Id && f.State is "waiting" or "asked");
    /// <summary>They have said what they want, and the player has it with them.</summary>
    public bool AtHand(Person q) => Wants(q) is { Aired: true } f && (f.Kind == "bring" ? Player.Inv[(int)f.Good] >= f.Qty : f.Kind == "pay" && Player.Money >= f.Cents);
    public string Put(Favour f) => f.Kind switch { "bring" => $"{f.Qty} {Goods.Name(f.Good).ToLowerInvariant()}", "pay" => Goods.Money(f.Cents), _ => f.Text };

    /// <summary>Somebody makes up their mind to ask the player for something. They must be able to pay what they offer.</summary>
    public Deed Wish(Person q, string kind, G good, int qty, long cents, Building place, int days, long reward, string text, int story = -1)
    {
        if (q is not { Alive: true } || q.IsPlayer) return Deed.No("Refused: nobody living has that id."); if (q.Age(Day) < 14) return Deed.No("Refused: too young."); if (Wants(q) != null) return Deed.No("Refused: they want something from the player already."); if (Favours.Count(f => f.State is "waiting" or "asked") >= 6) return Deed.No("Refused: enough people want something from the player already.");
        if (kind == "bring" && (qty is < 1 or > 60 || (int)good >= Goods.N)) return Deed.No("Refused: say which goods and how many, up to 60."); if (kind == "pay" && cents is < 1 or > 50000) return Deed.No("Refused: say how many cents, up to 50000."); if (kind == "come" && place == null) return Deed.No("Refused: say where the player should come, by the id of a building."); if (kind is not ("bring" or "pay" or "come")) return Deed.No("Refused: kind must be bring, pay or come."); if (reward < 0 || reward > q.Money) return Deed.No($"Refused: {q.Name} has {Goods.Money(q.Money)} and cannot offer more.");
        text = (text ?? "").Trim(); if (text.Length > 160) text = text[..160]; Favours.Add(new Favour { Id = NextFavour++, Who = q.Id, Day = Day, Until = Day + Math.Clamp(days, 2, 20), Kind = kind, Good = good, Qty = qty, Cents = cents, Place = place?.Id ?? -1, Reward = reward, Text = text, Story = story }); if (Favours.Count > FavourLimit) Favours.Remove(Favours.FirstOrDefault(f => f.State is "done" or "failed" or "declined") ?? Favours[0]); return Deed.Done($"{q.Name} will look for the player to ask for {Put(Favours[^1])}.");
    }

    /// <summary>In their own words, when there is no narrator to find better ones.</summary>
    public string Plea(Favour f) { var why = f.Text.Length > 0 ? $" {f.Text.TrimEnd('.')}." : ""; var pay = f.Reward > 0 ? $" There's {Goods.Money(f.Reward)} in it for you." : " I can't pay, but I'd not forget it."; return f.Kind switch { "bring" => $"I need {Put(f)}, and soon.{why}{pay}", "pay" => $"I need {Put(f)}.{why} I'd not ask if I knew another way.", _ => $"Would you come to {NameOf(B(f.Place))}?{why}{pay}" }; }

    /// <summary>The player says yes.</summary>
    public Deed Agree(Person q) { if (Wants(q) is not { } f) return Deed.No("Refused: you have asked for nothing."); var d = Pledge(q, f.Kind, f.Good, f.Qty, f.Cents, B(f.Place), Math.Max(1, f.Until - Day), f.Text, f.Id); if (d.Ok) f.State = "agreed"; return d; }
    public Deed Decline(Person q) { if (Wants(q) is not { } f) return Deed.No("Refused: you have asked for nothing."); f.State = "declined"; q.With(Player.Id).Like = Math.Max(-1, q.With(Player.Id).Like - 0.02f); Outcome(f, false); return Deed.Done("They said no. You will have to manage without."); }

    /// <summary>What came of a promise that began as a favour: the reward is paid, and a story it belongs to goes on.</summary>
    void VowDone(Vow v, bool kept)
    { using var _ = As(v.By);
        if (v.Ask < 0 || Favours.Find(x => x.Id == v.Ask) is not { State: "agreed" } f) return; f.State = kept ? "done" : "failed"; if (kept && f.Reward > 0 && P(f.Who) is { } q && P(v.By) is { } me) { var n = Math.Min(f.Reward, q.Money); q.Money -= n; me.Money += n; if (n > 0) { Toast($"{q.First} pays you {Goods.Money(n)}."); Emit(Fxk.Coin, me.X, me.Y); } } Outcome(f, kept);
    }

    /// <summary>Whoever wants something looks for the player when both are about, and walks up to them. Nobody runs after somebody who fights, sleeps or hides their face.</summary>
    void HourFavours(int hour)
    {
        foreach (var f in Favours)
        {
            if (f.State is not ("waiting" or "asked")) continue; if (P(f.Who) is not { Alive: true } q || Day > f.Until) { f.State = "failed"; Outcome(f, false); continue; } using var _ = As(SeatNear(q.X, q.Y)); var me = Player; if (f.Told || hour is < 8 or > 20 || Conv != null || !me.Alive || me.JailUntil > Time || Me.Masked || me.Riding >= 0 || me.Driving >= 0 || q.JailUntil > Time || q.Pose == Pose.Sleep || q.Riding >= 0 || q.Driving >= 0 || q.Quarry >= 0 || WithMe(q) || q.FoeUntil > Time || q.LikeOf(me.Id) < -0.4f) continue;
            if (Vector2.Distance(q.Pos, me.Pos) > 80 || me.In >= 0 && B(me.In) is { } h && (h.Biz == null || h.Biz.Closed)) continue; if (q.Plan.Count > 0 && q.Plan[0].K is Step.Attack or Step.Rob or Step.RobShop or Step.Arrest or Step.Report or Step.Escort or Step.BoardTrain) continue;
            f.Told = true; f.State = "asked"; AbortHauls(q); Do(q, "looking for you", new PlanStep(Step.Back) { A = me.Id, Text = R.Pick(new[] { "A word with you, if you've time.", "I've been looking for you.", "Might I ask you something?" }) }, Wait(4, Pose.Lean)); q.NextThink = Time + 4; Toast($"{q.Name} would like a word with you."); return;
        }
    }

    /// <summary>For a narrator who speaks for this person.</summary>
    public string Wanting(Person q) { if (Wants(q) is not { } f) return ""; f.Aired = true; return $"You want to ask them for something: {Plea(f)} If they say yes, use accept_their_yes. If they refuse, use accept_their_no.\n"; }
}
