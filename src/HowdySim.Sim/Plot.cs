using System.Text;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>One step of a story. When is counted in days after the step before it; If says after which outcome it belongs: "" always, "yes" or "no".</summary>
public sealed class Beat
{
    public string What = "", If = "", Text = "", State = "to come", Result = ""; public int After = 1, Hour = 12, Who = -1, Whom = -1, Place = -1, Town = -1, Gang = -1, Qty, Tries, Fate = -1, Favour = -1, Day = -1; public G Good; public long Cents, Reward; public string Kind = "bring";
}

/// <summary>Something that goes on for days between people who live here. The player may be asked to take a hand in it, and may leave it alone.</summary>
public sealed class Yarn
{
    public int Id, Town = -1, Made, Ended = -1, Ready, Asks; public string Title = "", Why = "", State = "going on", Outcome = ""; public bool Penned, Known; public List<Beat> Beats = new(); [JsonIgnore] public IEnumerable<int> Cast => Beats.SelectMany(b => new[] { b.Who, b.Whom }).Where(i => i >= 0).Distinct();
}

/// <summary>
/// Stories. A narrator writes them, or the world picks one of a few that happen everywhere. Each step is one of the things
/// people can do anyway, tried by the same rules, so a story can go another way than it was meant to, or come to nothing.
/// </summary>
public sealed partial class World
{
    public List<Yarn> Yarns = new(); public int NextYarn, YarnDay = -4; const int YarnsKept = 30;

    static readonly string[] LifeBeats = ["fall_out", "grow_close", "marry", "quit_job", "take_job", "move_town", "join_gang", "leave_gang", "steal"], EventBeats = ["robbery", "ambush", "protection", "dance", "speech", "collection", "strike", "duel", "posse"];
    public static readonly string[] BeatNames = [.. LifeBeats, .. EventBeats, "ask_player"]; public const int MostBeats = 8;

    public Deed Spin(Yarn y)
    {
        y.Title = (y.Title ?? "").Trim(); if (y.Title.Length is < 3 or > 70) return Deed.No("Refused: give it a title of 3 to 70 letters."); if (T(y.Town) == null) return Deed.No("Refused: say in which town it plays."); if (y.Beats.Count is < 2 or > MostBeats) return Deed.No($"Refused: a story has 2 to {MostBeats} steps."); if (Yarns.Count(x => x.State == "going on") >= 4) return Deed.No("Refused: four stories are going on already. Let them end first."); if (Yarns.Exists(x => x.State == "going on" && x.Town == y.Town)) return Deed.No("Refused: that town has a story going on already.");
        var n = 0; foreach (var b in y.Beats)
        {
            n++; b.After = Math.Clamp(b.After, 0, 8); b.If = b.If is "yes" or "no" ? b.If : ""; b.State = "to come"; if (Array.IndexOf(BeatNames, b.What) < 0) return Deed.No($"Refused: step {n}: what must be one of {string.Join(", ", BeatNames)}."); if (b.Town < 0) b.Town = y.Town;
            Deed Need(int id, string who) => P(id) is not { Alive: true } p ? Deed.No($"Refused: step {n} ({b.What}) needs a living person as {who}. Use people or look_up to find the id.") : p.IsPlayer ? Deed.No($"Refused: step {n}: the player decides for themselves. Use ask_player to have somebody ask them.") : Deed.Done("");
            if (b.What is not ("dance" or "speech" or "robbery" or "ambush" or "protection" or "strike" or "posse" or "collection")) { var d = Need(b.Who, "who"); if (!d.Ok) return d; } if (b.What is "fall_out" or "grow_close" or "marry" or "duel" or "collection") { var d = Need(b.Whom, "whom"); if (!d.Ok) return d; if (b.Who == b.Whom) return Deed.No($"Refused: step {n}: who and whom are the same person."); }
            if (b.What is "robbery" or "ambush" or "protection" or "posse" or "join_gang" && ((uint)b.Gang >= (uint)Gangs.Count || Gangs[b.Gang].Broken)) return Deed.No($"Refused: step {n} ({b.What}) needs the id of a gang that still rides."); if (b.What is "robbery" or "protection" or "strike" or "take_job" or "steal" && B(b.Place)?.Biz == null) return Deed.No($"Refused: step {n} ({b.What}) needs the id of a business as place."); if (b.What == "ambush") b.Place = -1;
            if (b.What == "ask_player") { y.Asks++; if (b.Kind is not ("bring" or "pay" or "come")) return Deed.No($"Refused: step {n}: ask must be bring, pay or come."); if (b.Kind == "bring" && (b.Qty is < 1 or > 60 || (int)b.Good >= Goods.N)) return Deed.No($"Refused: step {n}: say which goods and how many, up to 60."); if (b.Kind == "pay" && b.Cents is < 1 or > 50000) return Deed.No($"Refused: step {n}: say how many cents, up to 50000."); if (b.Kind == "come" && B(b.Place) == null) return Deed.No($"Refused: step {n}: say where the player should come, by the id of a building."); }
        }
        if (y.Beats[0].If != "") return Deed.No("Refused: the first step cannot depend on an outcome."); for (var i = 1; i < y.Beats.Count; i++) if (y.Beats[i].If != "" && !y.Beats.Take(i).Any(b => b.What == "ask_player" || Array.IndexOf(EventBeats, b.What) >= 0)) return Deed.No($"Refused: step {i + 1} depends on an outcome, but nothing before it can go two ways. Only ask_player and events can.");
        y.Id = NextYarn++; y.Made = Day; y.Ready = Day + Math.Max(1, y.Beats[0].After); YarnDay = Day; Yarns.Add(y); if (Yarns.Count > YarnsKept) Yarns.Remove(Yarns.FirstOrDefault(x => x.State != "going on") ?? Yarns[0]); return Deed.Done($"Story {y.Id}, {y.Title}, begins on {Cal.Date(y.Ready)}.");
    }
    public Deed Unspin(int id, string why) { var y = Yarns.Find(x => x.Id == id); if (y is not { State: "going on" }) return Deed.No("Refused: no such story is going on."); End(y, "called off", why ?? ""); return Deed.Done("It ends here."); }

    void End(Yarn y, string state, string how)
    {
        y.State = state; y.Ended = Day; y.Outcome = how; foreach (var b in y.Beats) { if (b.State == "to come") b.State = "skipped"; if (b.State != "under way") continue; b.State = "skipped"; if (b.Fate >= 0) Unplan(b.Fate); if (Favours.Find(f => f.Id == b.Favour) is { State: "waiting" or "asked" } f) f.State = "failed"; }
        if (y.Known) foreach (var _ in Everyone()) Me.Journal.Add($"{Cal.Date(Day)}: {y.Title}: {(string.IsNullOrEmpty(how) ? "it is over" : how.TrimEnd('.'))}.");
    }

    /// <summary>Every hour: the stories whose next step is due.</summary>
    void HourYarns(int hour)
    {
        foreach (var y in Yarns) if (y.State == "going on")
        {
            if (y.Beats.Find(b => b.State == "under way") is { } on) { if (on.Fate >= 0 && Fates.Find(f => f.Id == on.Fate) is var f && f is not { State: "planned" }) Next(y, on, f?.State == "happened", f?.Result ?? ""); continue; }
            if (Day < y.Ready || hour is < 9 or > 20) continue; var b = y.Beats.Find(x => x.State == "to come"); if (b == null) { End(y, "over", LastWord(y)); continue; } if (b.Day == Day) continue; b.Day = Day; b.Tries++; var d = Try(y, b); if (!d.Ok) { b.Result = d.Text; if (b.Tries >= 3) Next(y, b, false, d.Text); continue; } if (b.State != "under way") Next(y, b, true, d.Text);
        }
    }
    static string LastWord(Yarn y) => y.Beats.FindLast(b => b.State is "done" or "failed") is { } l ? l.Result : "";

    /// <summary>A step has ended. What comes next depends on how.</summary>
    void Next(Yarn y, Beat b, bool ok, string how)
    {
        b.State = ok ? "done" : "failed"; b.Result = how ?? ""; var i = y.Beats.IndexOf(b); var forks = b.What == "ask_player" || Array.IndexOf(EventBeats, b.What) >= 0; if (forks) for (var k = i + 1; k < y.Beats.Count; k++) { if (y.Beats[k].What == "ask_player" && y.Beats[k].If == "") break; if (y.Beats[k].If == (ok ? "no" : "yes")) y.Beats[k].State = "skipped"; }
        if (!ok && !forks) { End(y, "came to nothing", how); return; } var n = y.Beats.Find(x => x.State == "to come"); if (n == null) { End(y, "over", how); return; } y.Ready = Day + n.After;
    }

    Deed Try(Yarn y, Beat b)
    {
        Person a = P(b.Who), c = P(b.Whom); if (b.Who >= 0 && a is not { Alive: true }) { b.Tries = 9; return Deed.No($"{a?.Name ?? "somebody"} is {(a?.Dead == true ? "dead" : "gone")}"); } if (b.Whom >= 0 && c is not { Alive: true }) { b.Tries = 9; return Deed.No($"{c?.Name ?? "somebody"} is {(c?.Dead == true ? "dead" : "gone")}"); }
        switch (b.What)
        {
            case "fall_out": return FallOut(a, c, b.Text); case "grow_close": return BringTogether(a, c, b.Text); case "marry": return Marry(a, c); case "quit_job": return QuitWork(a, b.Text); case "take_job": return TakeWork(a, B(b.Place), b.Text); case "move_town": return MoveTown(a, T(b.Town), b.Text); case "join_gang": return TakeToTheRoad(a, Gangs[b.Gang], b.Text); case "leave_gang": return LeaveTheRoad(a, b.Text); case "steal": return Pilfer(a, B(b.Place), b.Cents, b.Text);
            case "ask_player": { var d = Wish(a, b.Kind, b.Good, b.Qty, b.Cents, B(b.Place), 7, Math.Min(b.Reward, a.Money), b.Text, y.Id); if (d.Ok) { b.Favour = Favours[^1].Id; b.State = "under way"; } return d; }
            default: { var f = new Fated { Kind = b.What, Day = Day + 1, Hour = b.Hour, Town = b.Town, Place = b.Place, Who = b.Who, Whom = b.Whom, Gang = b.Gang, Why = b.Text }; if (b.What == "ambush") f.Road = Roads.FindIndex(r => Nodes[r.A].Town == b.Town || Nodes[r.B].Town == b.Town); var d = Plan(f); if (d.Ok) { b.Fate = f.Id; b.State = "under way"; } return d; }
        }
    }

    /// <summary>Called when a favour that belongs to a story has been done, or not.</summary>
    void Outcome(Favour f, bool kept) { if (f.Story < 0 || Yarns.Find(y => y.Id == f.Story) is not { State: "going on" } y || y.Beats.Find(b => b.Favour == f.Id && b.State == "under way") is not { } b) return; if (f.Told) y.Known = true; Next(y, b, kept, kept ? $"{P(f.Who)?.Name} got the help they asked for" : f.Told ? $"{P(f.Who)?.Name} asked for help and got none" : $"{P(f.Who)?.Name} found nobody to ask"); }

    /// <summary>Somebody takes money out of the till they work at. It is missed in the evening, and nobody knows whose hand it was.</summary>
    public Deed Pilfer(Person p, Building b, long cents, string why)
    {
        var g = Grown(p); if (!g.Ok) return g; if (b?.Biz == null || p.Job != b.Id) return Deed.No($"Refused: {p.Name} does not work there."); if (b.Biz.Owner == p.Id) return Deed.No("Refused: it is their own till."); if (p.Honest > 0.55f) return Deed.No($"Refused: {p.Name} is too honest for that."); var n = Math.Min(Math.Max(cents, 100), b.Biz.Till / 3); if (n < 50) return Deed.No("Refused: there is next to nothing in the till."); b.Biz.Till -= n; p.Money += n; Lived(p, $"took {Goods.Money(n)} from the till of {b.Biz.Name}");
        var e = Happen(Ev.Theft, $"{Goods.Money(n)} is missing from the till of {b.Biz.Name}.", 0.4f, b.Center.X, b.Center.Y, p.Id, b.Biz.Owner, b.Id, b.Town, n); e.Masked = true; if (P(b.Biz.Owner) is { Alive: true } o && !o.Knows.Contains(e.Id)) o.Knows.Add(e.Id); return Deed.Done($"{p.Name} took {Goods.Money(n)}, and nobody saw.");
    }

    // ------------------------------------------------------------------ stories that happen everywhere

    /// <summary>When no narrator has written one for a while, one of the old stories begins somewhere near the player.</summary>
    void DayYarns()
    {
        if (Day - YarnDay < 8 || Yarns.Count(y => y.State == "going on") >= 1 + Towns.Count / 6 || !R.Chance(0.35f)) return; var near = Anybody() ?? Player; var towns = Towns.Where(t => t.Pop >= 12 && !Yarns.Exists(y => y.Town == t.Id && y.State == "going on")).OrderBy(t => MathF.Abs(t.CX - near.X) + MathF.Abs(t.CY - near.Y)).Take(3).ToList(); if (towns.Count == 0) return; var town = R.Pick(towns); var from = R.I(4); for (var i = 0; i < 4; i++) if (Old((from + i) % 4, town) is { } y && Spin(y).Ok) return;
    }

    Yarn Old(int which, Town t)
    {
        bool Fit(Person p) => p.Alive && !p.IsPlayer && p.Town == t.Id && p.Adult(Day) && p.Gang < 0 && p.JailUntil < Time && !IsLaw(p) && !Yarns.Exists(y => y.State == "going on" && y.Cast.Contains(p.Id)); var folk = People.Where(Fit).ToList(); if (folk.Count < 6) return null; Yarn Y(string title, string why, params Beat[] b) => new() { Town = t.Id, Title = title, Why = why, Beats = [.. b] };
        switch (which)
        {
            case 0: // bad blood
            {
                var a = folk.Where(p => p.Temper > 0.5f).OrderByDescending(p => p.Temper + R.F(0, 0.4f)).FirstOrDefault(); if (a == null) return null; var c = folk.Where(p => p != a && !Kin(a, p) && a.Spouse != p.Id).OrderBy(p => a.LikeOf(p.Id) - R.F(0, 0.3f)).First(); var why = R.Pick(new[] { "over a card game", "over a fence line", "over money that was never paid back", "over something said in church" });
                return Y($"Bad blood between {a.Last} and {c.Last}", why, new() { What = "fall_out", Who = a.Id, Whom = c.Id, Text = why }, new() { What = "ask_player", After = 2, Who = c.Id, Kind = "bring", Good = G.Whiskey, Qty = 2, Reward = Math.Min(60, c.Money / 6), Text = $"{a.First} and I fell out {why}. I'd sooner drink on it than fight" }, new() { What = "grow_close", If = "yes", After = 1, Who = c.Id, Whom = a.Id, Text = "they drank on it" }, new() { What = "fall_out", If = "no", After = 1, Who = a.Id, Whom = c.Id, Text = why }, new() { What = "duel", If = "no", After = 2, Hour = 17, Who = a.Id, Whom = c.Id, Text = $"It began {why}." });
            }
            case 1: // the bill
            {
                var a = folk.Where(p => p.Money < 700 && p.Job >= 0 && (p.Kids.Any(k => P(k) is { Alive: true } x && x.Age(Day) < 14) || p.Spouse >= 0)).OrderBy(p => p.Money).FirstOrDefault(); if (a == null) return null; var kid = a.Kids.Select(P).FirstOrDefault(k => k is { Alive: true } && k.Age(Day) < 14) ?? P(a.Spouse); if (kid is not { Alive: true } || kid.IsPlayer) return null; var bad = a.Honest < 0.45f && B(a.Job)?.Biz is { } z && z.Owner != a.Id; var far = Towns.Where(x => x != t).OrderBy(x => MathF.Abs(x.CX - t.CX) + MathF.Abs(x.CY - t.CY)).FirstOrDefault(); if (!bad && far == null) return null;
                return Y($"{a.Last}'s trouble", $"{kid.First} needs medicine and there is no money for it", new() { What = "ask_player", Who = a.Id, Kind = "bring", Good = G.Medicine, Qty = 2, Text = $"{kid.First} is ailing and the medicine costs more than I have" }, new() { What = "grow_close", If = "yes", After = 1, Who = a.Id, Whom = kid.Age(Day) >= 16 ? kid.Id : folk.First(p => p != a).Id, Text = "the worst is over" }, bad ? new() { What = "steal", If = "no", After = 1, Who = a.Id, Place = a.Job, Cents = 600, Text = "for medicine" } : new() { What = "quit_job", If = "no", After = 1, Who = a.Id, Text = "to look for better wages" }, new() { What = "move_town", If = "no", After = 2, Who = a.Id, Town = far?.Id ?? t.Id, Text = bad ? "in a hurry" : "to look for better wages" });
            }
            case 2: // two hearts
            {
                foreach (var a in folk.Where(p => p.Spouse < 0 && p.Age(Day) is >= 18 and < 45).OrderBy(_ => R.F()).Take(12)) { var c = folk.Where(p => p != a && p.Female != a.Female && p.Spouse < 0 && p.Age(Day) >= 18 && Math.Abs(p.Age(Day) - a.Age(Day)) < 12 && !Kin(a, p) && a.LikeOf(p.Id) > -0.1f).OrderByDescending(p => a.LikeOf(p.Id)).FirstOrDefault(); if (c == null) continue; var m = a.Female ? c : a; var l = a.Female ? a : c; return Y($"{m.First} and {l.First}", "two people who might suit each other", new() { What = "grow_close", Who = m.Id, Whom = l.Id, Text = "at the pump" }, new() { What = "grow_close", After = 2, Who = m.Id, Whom = l.Id, Text = "walking home" }, new() { What = "ask_player", After = 2, Who = m.Id, Kind = "bring", Good = G.Cloth, Qty = 1, Reward = Math.Min(90, m.Money / 5), Text = $"I mean to ask {l.First}, and she ought to have cloth for a dress" }, new() { What = "grow_close", If = "yes", After = 2, Who = m.Id, Whom = l.Id, Text = "he asked, and she did not say no" }, new() { What = "fall_out", If = "no", After = 3, Who = l.Id, Whom = m.Id, Text = "he never found the words" }); } return null;
            }
            default: // the squeeze
            {
                var g = Gangs.FirstOrDefault(x => !x.Broken && People.Count(p => p.Alive && p.Gang == x.Id) >= 3); if (g == null) return null; var s = Buildings.Where(b => b.Town == t.Id && b.Done && b.Biz is { Closed: false } && b.Kind is BKind.Store or BKind.Saloon or BKind.Hotel && P(b.Biz.Owner) is { Alive: true, IsPlayer: false } && b.Biz.Till > 1500).OrderByDescending(b => b.Biz.Till).FirstOrDefault(); if (s == null || P(s.Biz.Owner) is not { } o || o.Town != t.Id) return null;
                var beats = new List<Beat> { new() { What = "protection", Gang = g.Id, Place = s.Id, Hour = 14 }, new() { What = "ask_player", After = 1, Who = o.Id, Kind = "bring", Good = G.Shells, Qty = 10, Reward = Math.Min(400, o.Money / 5), Text = $"{g.Name} wants money from me every week, and I mean to be ready next time" } }; if (Find(t.Id, BKind.Sheriff) != null) beats.Add(new() { What = "posse", If = "yes", After = 2, Gang = g.Id, Hour = 9 }); beats.Add(new() { What = "robbery", If = "no", After = 3, Gang = g.Id, Place = s.Id, Hour = 15 }); return Y($"{g.Name} and {s.Biz.Name}", "a gang has found out where money is", [.. beats]);
            }
        }
    }

    /// <summary>For a narrator: the stories that are going on, step by step, and how the last ones ended.</summary>
    public string YarnReport()
    {
        var s = new StringBuilder(); foreach (var y in Yarns.TakeLast(10)) { s.AppendLine($"Story {y.Id}: {y.Title} ({T(y.Town)?.Name}), {y.State}{(y.Outcome.Length > 0 ? ": " + y.Outcome : "")}."); if (y.State != "going on") continue; foreach (var b in y.Beats) s.AppendLine($"  - {b.What}{(b.If == "" ? "" : $" (if {b.If})")}{(P(b.Who) is { } a ? " " + a.Name : "")}{(P(b.Whom) is { } c ? ", " + c.Name : "")}: {b.State}{(b.Result.Length > 0 ? ", " + b.Result : "")}"); } return s.Length == 0 ? "None so far." : Cut(s);
    }
}
