using System.Numerics;
using System.Text;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

public enum Dent : byte { Talk, Gift, Loan, Repaid, Kept, Broke, Hurt, Robbed, Threat, Saved, Work, Insult, Court, Sorry, Cheat }

/// <summary>
/// One thing somebody remembers about the player. The text has no subject and holds signs for the people in it, so that it can be
/// told by whoever remembers it: @ is the one it was done to, # the player, and #s what is the player's.
/// </summary>
public sealed class Memo
{
    public int Day, Of, From = -1, Times = 1, Said = -99; public Dent Kind; public float Weight; public string Text; public bool Told; // From: whose story it is, if it is only hearsay. Said: when they last brought it up
}

/// <summary>Something the player has given their word on.</summary>
public sealed class Vow
{
    public int Id, To, By, Made, Due, Place = -1, Qty, Ask = -1; public long Cents; public G Good; public string Kind, Text, State = "open"; public bool Reminded, Nagged;
}

/// <summary>What people remember of the player: not one line, but what was done, on which day, and to whom. Family and friends hear of it.</summary>
public sealed partial class World
{
    public Dictionary<int, List<Memo>> Memos = new(); public List<Vow> Vows = new(); public int NextVow;
    const int MemosKept = 24, VowsKept = 60; public const int VowsOpen = 8;

    /// <summary>How much a memory still counts. Small things are gone in a month, great ones take years to fade.</summary>
    public float Fresh(Memo m) => MathF.Abs(m.Weight) * MathF.Pow(0.5f, (Day - m.Day) / (5 + 90 * MathF.Abs(m.Weight)));
    public IEnumerable<Memo> MindOf(Person q, int of) => Memos.TryGetValue(q.Id, out var l) ? l.Where(m => m.Of == of) : [];

    /// <summary>Somebody will remember this of the player. The same thing twice in a few days is one memory, and a stronger one.</summary>
    public Memo Recollect(Person q, Dent kind, string text, float weight, int from = -1)
    {
        if (q is not { Alive: true } || q.IsPlayer || string.IsNullOrWhiteSpace(text)) return null; var of = Player.Id; if (!Memos.TryGetValue(q.Id, out var l)) Memos[q.Id] = l = new(); text = text.Trim().TrimEnd('.'); if (text.Length > 200) text = text[..200];
        var m = l.Find(x => x.Of == of && x.Kind == kind && x.From == from && x.Text == text && Day - x.Day < 12); if (m != null) { m.Times++; m.Day = Day; m.Weight = Math.Clamp(m.Weight + weight * 0.35f, -1, 1); m.Told = false; return m; }
        if (kind == Dent.Talk && l.FindAll(x => x.Of == of && x.Kind == Dent.Talk && x.Day == Day && x.From == from) is { Count: >= 2 } today) l.Remove(today[0]); // two things out of one day's talk are enough
        l.Add(m = new Memo { Day = Day, Of = of, From = from, Kind = kind, Weight = Math.Clamp(weight, -1, 1), Text = text }); if (l.Count > MemosKept) l.Remove(l.Where(x => x != m).MinBy(Fresh)); return m;
    }

    /// <summary>Puts names to the signs. Said to the player's face it is "you gave me", and written down for a narrator "they gave you".</summary>
    public string Tell(Memo m, bool face)
    {
        if (m.Kind == Dent.Talk) return m.Text; /* those are whole sentences of their own */ var whom = m.From < 0 ? face ? "me" : "you" : P(m.From) is { } f ? face ? f.Female ? "her" : "him" : f.First : "them"; var s = m.Text.Replace("@", whom).Replace("#s", face ? "your" : "their").Replace("#", face ? "you" : "they"); return (face ? "you " : "they ") + s + (m.Times > 2 ? ", more than once" : m.Times == 2 ? ", twice" : "");
    }


    // ------------------------------------------------------------------ giving one's word

    public IEnumerable<Vow> VowsTo(Person q) => Vows.Where(v => v.State == "open" && v.To == q.Id && v.By == Player.Id);
    static string DueBy(int due, int day) => due <= day ? "today" : due == day + 1 ? "tomorrow" : due - day < 7 ? $"by {Cal.Weekday(due)}" : $"by {Cal.Date(due)[..^6]}";
    public string Terms(Vow v) => v.Kind switch { "bring" => $"bring {v.Qty} {Goods.Name(v.Good).ToLowerInvariant()}", "pay" => $"pay {Goods.Money(v.Cents)}", "come" => B(v.Place) is { } b ? $"come to {NameOf(b)}" : "come by", _ => v.Text };

    /// <summary>The player gives somebody their word. What can be checked is checked: goods, money, or being there.</summary>
    public Deed Pledge(Person q, string kind, G good, int qty, long cents, Building place, int days, string text, int ask = -1)
    {
        if (q is not { Alive: true } || q.IsPlayer) return Deed.No("Refused: nobody is there to promise anything to."); days = Math.Clamp(days, 1, 30); text = (text ?? "").Trim().TrimEnd('.'); if (text.Length > 120) text = text[..120];
        switch (kind) { case "bring": if (qty is < 1 or > 200 || (int)good >= Goods.N) return Deed.No("Refused: say which goods and how many, up to 200."); break; case "pay": if (cents is < 1 or > 1_000_000) return Deed.No("Refused: say how much, in cents."); break; case "come": break; case "other": if (text.Length < 4) return Deed.No("Refused: say in a few words what was promised."); break; default: return Deed.No("Refused: kind must be bring, pay, come or other."); }
        if (VowsTo(q).FirstOrDefault(v => v.Kind == kind && (kind != "bring" || v.Good == good) && (kind != "other" || v.Text == text)) is { } old) return Deed.No($"Refused: they have already promised to {Terms(old)} {DueBy(old.Due, Day)}."); if (VowsTo(q).Count() >= 3) return Deed.No("Refused: they have promised you enough already. See first whether they keep it."); if (Vows.Count(v => v.State == "open" && v.By == Player.Id) >= VowsOpen) return Deed.No("Refused: they have given their word to too many people already.");
        if (ask < 0 && Wants(q) is { } f && f.Kind == kind && (kind != "bring" || f.Good == good)) { f.State = "agreed"; ask = f.Id; } // it is what they had asked for
        var n = new Vow { Id = NextVow++, To = q.Id, By = Player.Id, Made = Day, Due = Day + days, Kind = kind, Good = good, Qty = qty, Cents = cents, Place = place?.Id ?? -1, Text = text, Ask = ask }; Vows.Add(n); if (Vows.Count > VowsKept) Vows.Remove(Vows.FirstOrDefault(v => v.State != "open") ?? Vows[0]);
        Me.Journal.Add($"{Cal.Date(Day)}: gave {q.Name} my word to {Terms(n)} {DueBy(n.Due, Day)}."); Toast($"You gave {q.First} your word: {Terms(n)} {DueBy(n.Due, Day)}."); return Deed.Done($"Noted: they are to {Terms(n)} {DueBy(n.Due, Day)}.");
    }

    /// <summary>Whether the player has on them what they promised.</summary>
    public bool Ready(Vow v) => v.State == "open" && (v.Kind == "bring" ? Player.Inv[(int)v.Good] >= v.Qty : v.Kind == "pay" && Player.Money >= v.Cents);
    /// <summary>Hands over what was promised.</summary>
    public Deed Fulfil(Person q, Vow v)
    {
        if (v == null || v.State != "open" || v.To != q.Id) return Deed.No("Nothing was promised."); var me = Player; if (v.Kind is not ("bring" or "pay")) return Deed.No("That is not something to hand over."); if (!Ready(v)) return Deed.No(v.Kind == "bring" ? $"They have only {me.Inv[(int)v.Good]} of {v.Qty} {Goods.Name(v.Good).ToLowerInvariant()} with them." : "They do not have the money on them.");
        if (v.Kind == "bring") { me.Inv[(int)v.Good] -= v.Qty; q.Inv[(int)v.Good] += v.Qty; } else { me.Money -= v.Cents; q.Money += v.Cents; Emit(Fxk.Coin, q.X, q.Y); } Kept(v, q); return Deed.Done("They have kept their word and handed it over.");
    }
    /// <summary>Whether a promise that only the two of them can judge was kept, in the eyes of the one it was made to.</summary>
    public Deed Judge(Person q, int id, bool kept) { var v = Vows.Find(x => x.Id == id && x.To == q.Id && x.State == "open"); if (v == null) return Deed.No("Refused: there is no such open promise to you."); if (v.Kind != "other") return Deed.No("Refused: that is settled by the thing itself, not by words."); if (kept) Kept(v, q); else Broken(v, q); return Deed.Done(kept ? "You take it as kept." : "You take it as broken."); }

    void Kept(Vow v, Person q)
    { using var _ = As(v.By);
        v.State = "kept"; var r = q.With(v.By); var worth = v.Kind == "pay" ? v.Cents : v.Kind == "bring" ? (long)v.Qty * Goods.Of(v.Good).Price : 60; r.Trust = Math.Min(1, r.Trust + 0.14f); r.Like = Math.Min(1, r.Like + 0.05f + Math.Min(0.12f, worth / 6000f)); Recollect(q, Dent.Kept, v.Kind switch { "bring" => $"gave your word on {Few(v)} and brought it to @ in good time".Replace("your", "#s"), "pay" => $"promised @ {Goods.Money(v.Cents)} and paid it", "come" => "said # would come, and came", _ => $"gave #s word to {v.Text}, and kept it" }, 0.4f);
        Me.Journal.Add($"{Cal.Date(Day)}: kept my word to {q.Name}."); Toast($"You kept your word to {q.First}."); VowDone(v, true);
    }
    void Broken(Vow v, Person q)
    { using var _ = As(v.By);
        v.State = "broken"; var r = q.With(v.By); r.Trust = Math.Max(0, r.Trust - 0.22f); r.Like = Math.Max(-1, r.Like - 0.05f - 0.10f * q.Temper); Recollect(q, Dent.Broke, v.Kind switch { "bring" => $"promised @ {Few(v)} and never brought it", "pay" => $"promised @ {Goods.Money(v.Cents)} and never paid", "come" => "said # would come, and never did", _ => $"gave #s word to {v.Text}, and did not" }, -0.45f);
        Me.Journal.Add($"{Cal.Date(Day)}: broke my word to {q.Name}."); Toast($"{q.First} waited in vain. You broke your word."); VowDone(v, false);
    }
    static string Few(Vow v) => $"{v.Qty} {Goods.Name(v.Good).ToLowerInvariant()}";

    /// <summary>Every hour: those who said they would come somewhere, and are there.</summary>
    void HourVows() { foreach (var v in Vows) if (v is { State: "open", Kind: "come" } && Time - v.Made * 1440 > 180 && P(v.By) is { Alive: true } me && P(v.To) is { Alive: true } q && (B(v.Place) is { } b ? me.In == b.Id || Vector2.Distance(me.Pos, b.Center) < 16 : Vector2.Distance(me.Pos, q.Pos) < 12)) Kept(v, q); }

    /// <summary>Every day: what is due, what is overdue, and what gets around.</summary>
    void DayMinds()
    {
        foreach (var v in Vows) if (v.State == "open") { if (P(v.To) is not { Alive: true } q || P(v.By) is not { Alive: true }) { v.State = "void"; VowDone(v, false); continue; } if (Day > v.Due) { if (v.Kind == "other" && !v.Nagged) { v.Nagged = true; v.Due = Day + 6; continue; } if (v.Kind == "other") { v.State = "forgotten"; VowDone(v, false); continue; } Broken(v, q); } else if (v.Due - Day <= 1 && !v.Reminded && v.Kind != "other") { v.Reminded = true; using (As(v.By)) Toast($"You promised {q.Name} to {Terms(v)} {DueBy(v.Due, Day)}."); } }
        foreach (var (id, l) in Memos.ToList()) { if (P(id) is not { Alive: true } q) { Memos.Remove(id); continue; } l.RemoveAll(m => Fresh(m) < 0.02f); if (l.Count == 0) { Memos.Remove(id); continue; } foreach (var m in l) if (m is { Told: false, From: < 0 } && Ours(m.Of) && MathF.Abs(m.Weight) >= 0.25f && m.Kind != Dent.Court) { m.Told = true; Spread(q, m); } }
    }
    /// <summary>At supper it is told at home, and to a friend or two. They think a little better or worse of the player for it.</summary>
    void Spread(Person q, Memo m)
    { using var _ = As(m.Of);
        var n = 0; void To(Person o) { if (o is not { Alive: true } || o.IsPlayer || o == q || o.Age(Day) < 8 || n > 6 || Memos.TryGetValue(o.Id, out var l) && l.Exists(x => x.From == q.Id && x.Text == m.Text)) return; n++; if (Recollect(o, m.Kind, m.Text, m.Weight * 0.45f, q.Id) is { } got) got.Told = true; var r = o.With(m.Of); r.Like = Math.Clamp(r.Like + 0.10f * m.Weight, -1, 1); r.Trust = Math.Clamp(r.Trust + 0.08f * m.Weight, 0, 1); }
        To(P(q.Spouse)); To(P(q.Mother)); To(P(q.Father)); foreach (var k in q.Kids) To(P(k)); foreach (var o in q.Rels.Where(x => x.Value.Like > 0.35f && P(x.Key) is { Alive: true } f && f.Town == q.Town).OrderByDescending(x => x.Value.Like).Take(3).Select(x => P(x.Key)).ToList()) To(o);
    }

    // ------------------------------------------------------------------ bringing it up

    /// <summary>What somebody says first when the player walks up to them, if there is something between them. Null when there is not.</summary>
    public string Reminder(Person q)
    {
        if (MeetingWith(q) is { } tryst) return tryst.State == "together" ? null : $"I'll see you at {tryst.Spot}, then. {char.ToUpperInvariant(WhenIs(tryst.At)[0])}{WhenIs(tryst.At)[1..]}."; var late = VowsTo(q).OrderBy(v => v.Due).FirstOrDefault(); if (late != null && late.Kind != "other") { if (Ready(late)) return R.Pick(new[] { $"Is that the {(late.Kind == "pay" ? "money" : Goods.Name(late.Good).ToLowerInvariant())} you promised me?", "You've brought it, I see." }); if (late.Due - Day <= 1) return $"You've not forgotten, I hope? You said you'd {Terms(late)} {DueBy(late.Due, Day)}."; }
        if (Tales.TryGetValue(q.Id, out var t) && t.Owed > 0 && Day - t.OwedDay > 6) return $"There's the matter of {Goods.Money(t.Owed)} between us. Since {Cal.Date(t.OwedDay)[..^6]}."; var m = MindOf(q, Player.Id).Where(x => Day - x.Said > 5 && x.Kind != Dent.Talk && Fresh(x) > 0.12f && !(Faceless(q))).MaxBy(Fresh); if (m == null) return null; m.Said = Day; var s = Tell(m, true);
        if (m.From >= 0) { var f = P(m.From); var who = f == null ? "Folks" : f.Id == q.Spouse ? f.Female ? "My wife" : "My husband" : f.Id == q.Mother ? "My mother" : f.Id == q.Father ? "My father" : q.Kids.Contains(f.Id) ? f.Female ? "My daughter" : "My boy" : f.First; return m.Weight > 0 ? $"{who} tells me {s}. That was decent of you." : $"{who} tells me {s}. I don't care for that."; }
        return m.Weight > 0 ? R.Pick(new[] { $"I've not forgotten that {s}.", $"There you are. I still think of how {s}." }) : R.Pick(new[] { $"You've some nerve. I remember that {s}.", $"I know you. I know that {s}." });
    }

    /// <summary>The same for a narrator: everything that still counts, oldest first, and what was promised.</summary>
    public string Remembered(Person q)
    {
        var s = new StringBuilder(); var l = MindOf(q, Player.Id).OrderByDescending(Fresh).Take(12).OrderBy(m => m.Day).ToList(); if (l.Count > 0) { s.AppendLine("What you remember of them:"); foreach (var m in l) s.AppendLine($"- {Cal.Date(m.Day)}: {(m.From >= 0 && m.Kind != Dent.Talk ? $"{P(m.From)?.First} told you that " : "")}{Tell(m, false)}"); }
        foreach (var v in VowsTo(q)) s.AppendLine($"They gave you their word (promise {v.Id}): to {Terms(v)} {DueBy(v.Due, Day)}{(v.Due - Day > 1 ? $", so there are {v.Due - Day} days left and they are not late" : v.Due == Day ? ", and today is the day" : "")}.{(Ready(v) ? " They have it with them now." : v.Kind == "other" ? " Only you can judge whether it was kept." : "")}"); s.Append(Agreed(q)); return s.ToString();
    }

    /// <summary>The dead are remembered as themselves: a new life starts with a clean slate.</summary>
    void PassMinds(int old) { foreach (var l in Memos.Values) foreach (var m in l) if (m.Of == You) m.Of = old; foreach (var v in Vows) if (v.By == You) { v.By = old; if (v.State == "open") v.State = "void"; } foreach (var m in Meetings) if (m.With == You) { m.With = old; if (m.Open) m.State = "off"; } }
}
