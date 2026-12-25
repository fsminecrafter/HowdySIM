using System.Numerics;
using System.Text.RegularExpressions;

namespace HowdySim.Sim;

/// <summary>Somebody a call for partners has gone to, and how far it has got with them.</summary>
public sealed class Taker
{
    public int Who, Letter = -1, Cut, Place = -1; public double When; public string State = "sent"; // sent, silent, offered (the answer is on its way), read, asked (the letter with the place is on its way), coming, late, joined, parted
    public float Faith; public bool Told; public string Wrote = "", Last = ""; // how true they are, which nobody can see; the letter they offered themselves in, and the latest one
}
/// <summary>What a player has let it be known that they are looking for.</summary>
public sealed class Feeler
{
    public int Id, By, Day, Town; public string Text = "", Asked = ""; public bool Rob, Kill, Loyal; public List<Taker> Takers = new();
    public bool Dark => Rob || Kill;
}

/// <summary>
/// Finding people for work that is not talked about. For a dollar the clerk at the post office passes a letter on to those who might;
/// whoever has the need, the nerve and few enough scruples writes back and says who they are. They are told a place and an hour,
/// come there on their own feet, and ride for a share of the takings. How true they are only shows later.
/// </summary>
public sealed partial class World
{
    public List<Feeler> Feelers = new(); public int NextFeeler; public const long Hush = 100; const int Askings = 8, WordCall = 10, WordOffer = 11, WordPlace = 12, WordYes = 13, WordLate = 14;

    public List<Feeler> MyFeelers() => Feelers.Where(f => f.By == You).OrderByDescending(f => f.Id).ToList();
    /// <summary>What it costs to put the word out here just now, with a stamp in every letter for the answer.</summary>
    public long WordPrice(Building o) => o == null ? 0 : Hush + Willing(T(o.Town), new Feeler { Rob = true }).Count * Postage * 2;
    /// <summary>The understanding between the player and somebody who answered them, or null.</summary>
    public Taker Signed(Person q) { foreach (var f in Feelers) if (f.By == You) foreach (var k in f.Takers) if (k.Who == q.Id && k.State is ("coming" or "joined")) return k; return null; }
    Feeler FeelerOf(Taker k) => Feelers.Find(f => f.Takers.Contains(k));
    Taker Partner(Person q) => Signed(q) is { State: "joined" } k ? k : null;

    // ------------------------------------------------------------------ the word goes out

    static readonly string[] RobWords = ["rob", "robs", "robbing", "robbery", "robberies", "robber", "robbers", "bank", "banks", "heist", "vault", "safe", "safes", "steal", "stealing", "thief", "thieves", "loot", "stagecoach", "holdup", "holdups", "rustle", "rustling"];
    static readonly string[] KillWords = ["kill", "killing", "killer", "killers", "murder", "shoot", "shooting", "shooter", "shooters", "gunman", "gunmen", "gunslinger", "gunslingers", "revenge", "bury", "dead"];
    static readonly string[] TrueWords = ["loyal", "loyalty", "trust", "trusted", "faithful", "betray", "honest", "true", "rat", "rats", "snitch"];
    static List<string> WordsOf(string s) => Regex.Split((s ?? "").ToLowerInvariant().Replace("'", "").Replace("\u2019", ""), "[^a-z0-9:]+").Where(w => w.Length > 0).ToList();
    static Feeler Meant(string text) { var l = WordsOf(text); return new Feeler { Text = text, Rob = l.Exists(RobWords.Contains), Kill = l.Exists(KillWords.Contains), Loyal = l.Exists(TrueWords.Contains) }; }

    /// <summary>How much somebody is drawn to it: need, nerve and greed against scruples and those at home.</summary>
    float Pull(Person p, Feeler f)
    {
        var x = p.Brave * 0.45f + p.Greed * 0.3f + (p.Job < 0 ? 0.25f : 0) + (p.Money < 600 ? 0.15f : 0) + p.LikeOf(You) * 0.3f - p.Kids.Count * 0.04f; if (f.Dark) x += (1 - p.Honest) * 0.9f - p.Pious * 0.25f - 0.3f; if (f.Kill) x -= p.Kind * 0.35f; if (f.Loyal) x += p.Kind * 0.3f + p.Honest * 0.3f; // the clerk knows whom not to ask then
         return x;
    }
    List<Person> Willing(Town here, Feeler f)
    {
        var l = new List<(float, Person)>(); if (here == null) return []; var at = new Vector2(here.CX, here.CY); var open = new Dictionary<int, float>(); foreach (var t in Towns) { var far = Vector2.Distance(at, new(t.CX, t.CY)); if (t == here || far < 2600 && PostOf(t) != null && CanWalk(PostOf(here)?.DoorOut ?? at, PostOf(t).DoorOut)) open[t.Id] = far; }
        foreach (var p in People) if (p.Alive && !p.IsPlayer && p.Gang < 0 && open.TryGetValue(p.Town, out var d) && p.Age(Day) is >= 18 and <= 58 && !IsLaw(p) && !p.Deputy && p.JailUntil < Time && p.Captor < 0 && p.Navvy < 0 && p.Ticket < 0 && p.Health > 60 && p.Brave > 0.35f && (!f.Dark || p.Honest < 0.62f) && p.LikeOf(You) > -0.3f && !WithMe(p) && SlotOf(p)?.Trade is not (Trade.Mayor or Trade.Preacher or Trade.Doctor or Trade.Banker or Trade.Teacher) && !Feelers.Exists(o => o.By == You && Day - o.Day < 20 && o.Takers.Exists(k => k.Who == p.Id))) l.Add((Pull(p, f) - d / 4000, p));
        return l.OrderByDescending(x => x.Item1).ThenBy(x => x.Item2.Id).Take(Askings).Select(x => x.Item2).ToList();
    }
    /// <summary>Lets it be known what the player is looking for. Goes out as letters to whoever might be the sort.</summary>
    public string PutWord(string text)
    {
        if (Counter() is not { } o || T(o.Town) is not { } t) return "You are not at the post office."; text = (text ?? "").Trim(); if (text.Length < 8) return "Write what you are looking for."; if (text.Length > 300) text = text[..300]; if (Feelers.Exists(q => q.By == You && Day - q.Day < 2)) return "You have only just put the word out. Give them a day or two."; if (Player.Bounty > 0 && Posted(You, false, o.Town) > 0 && !Me.Masked) return "The clerk looks at the wall, and at you, and has never seen you. Not in this town.";
        var f = Meant(text); f.By = You; f.Day = Day; f.Town = t.Id; var l = Willing(t, f); if (l.Count == 0) return "The clerk thinks for a while. There is nobody left around here to ask."; var cost = Hush + l.Count * Postage * 2; if (Player.Money < cost) return $"That comes to {Goods.Money(cost)}."; f.Id = NextFeeler++;
        foreach (var p in l) if (Send(Player, p.Id, p.Town, Mailed.Word, text, Postage, WordCall) is { } s) { s.About = f.Id; f.Takers.Add(new Taker { Who = p.Id, Letter = s.Id, Cut = p.Greed > 0.66f ? 15 : p.Greed > 0.33f ? 12 : 10, Faith = Math.Clamp(0.27f + p.Honest * 0.45f + p.Kind * 0.25f + p.LikeOf(You) * 0.3f - p.Greed * 0.25f + R.Gauss() * 0.13f, 0.02f, 1) }); }
        if (f.Takers.Count == 0) return "The office takes no more letters today."; Player.Money -= Hush; if (o.Biz != null) Earn(o, Hush); else t.Treasury += Hush; Feelers.Add(f); if (Feelers.Count > 12) Feelers.Remove(Feelers.Find(q => Day - q.Day > 20 && !q.Takers.Exists(k => k.State == "joined")) ?? Feelers[0]);
        Me.Journal.Add($"{Cal.Date(Day)}: put the word out in {t.Name}: \"{text}\""); Toast($"The clerk pockets your dollar and forgets your face. {f.Takers.Count} {(f.Takers.Count == 1 ? "letter goes" : "letters go")} to people who might. Ask here for answers tomorrow."); return null;
    }

    /// <summary>One of these letters is read, by somebody who called for it at the office.</summary>
    void ReadWord(Person p, Letter l)
    {
        Mail.Remove(l); p.Money += l.Cents; l.Cents = 0; if (Feelers.Find(q => q.Id == l.About) is not { } f || f.Takers.Find(q => q.Who == p.Id) is not { } k || P(f.By) is not { Alive: true }) return; using var _ = As(f.By);
        if (l.Tone == WordCall)
        {
            if (Pull(p, f) + R.F(-0.12f, 0.12f) < 0.42f || R.Chance(0.2f) || p.JailUntil > Time) { k.State = "silent"; return; } k.State = "offered"; Answer(p, f, k, Offer(p, f, k), WordOffer, R.F(6, 14) * 60);
        }
        else if (l.Tone == WordPlace)
        {
            var b = B(k.Place); var to = b?.Front ?? p.Pos; var late = Time + WayTo(p.Pos, to) > k.When + 45; if (late || b is not { Ruined: false, Done: true } || !CanWalk(p.In >= 0 ? B(p.In).DoorOut : p.Pos, b.DoorOut)) { k.State = "late"; Answer(p, f, k, $"Yours came too late for me to be there {WhenIs(k.When)}. Name another day and I will come. {p.First}.", WordLate, 60); return; }
            foreach (var m in Meetings) if (m.Open && m.Who == p.Id) m.State = "off"; Meetings.Add(new Meeting { Id = NextMeeting++, Who = p.Id, With = You, Place = b.Id, X = to.X, Y = to.Y, Spot = NameOf(b), At = k.When, About = f.Dark ? "the work nobody talks about" : "the work you wrote about", Quiet = true }); if (Meetings.Count > MeetingsKept) Meetings.Remove(Meetings.Find(m => !m.Open) ?? Meetings[0]);
            k.State = "coming"; Answer(p, f, k, Accept(p, k, b, k.When), WordYes, R.F(1, 3) * 60);
        }
    }
    void Answer(Person p, Feeler f, Taker k, string text, int tone, double think)
    {
        k.Told = false; if (Send(p, f.By, f.Town, Mailed.Word, text, 0, tone) is not { } l) { if (tone == WordOffer) k.State = "silent"; return; } l.About = f.Id; l.Due = Time + think; k.Letter = l.Id;
        Voice.Letter(this, p, l, $"{(tone == WordOffer ? $"A stranger let it be known in {T(f.Town)?.Name}: \"{f.Text}\". You offer yourself." : $"You offered yourself for this work: \"{f.Text}\". The stranger wrote back: \"{f.Asked}\". {(tone == WordYes ? "You accept." : "You cannot make it in time.")}")}\nWhat you are like: {Bearing(p, k)}");
    }
    string Bearing(Person p, Taker k) => $"{p.Name}, {p.Age(Day)}, {(p.Female ? "a woman" : "a man")}, {Specs.TradeName(p.Calling)}. {p.Backstory} {p.Quirk}. {(p.Brave > 0.7f ? "Fearless. " : "")}{(p.Temper > 0.7f ? "Hot-tempered. " : "")}{(p.Thirst > 0.75f ? "Drinks. " : "")}{(k.Faith > 0.6f ? "You stand by people." : k.Faith < 0.32f ? "You look out for yourself first. Do not admit it; at most it shows between the lines." : "You are true as long as you are paid.")}";

    static G GunOf(Person p) { if (Goods.IsGun(p.Weapon)) return p.Weapon; for (var i = 0; i < Goods.N; i++) if (p.Inv[i] > 0 && Goods.IsGun((G)i)) return (G)i; return G.Count; }
    /// <summary>All of it is so, but for what they say of their own loyalty.</summary>
    string Offer(Person p, Feeler f, Taker k)
    {
        var gun = GunOf(p); var l = new List<string> { R.Pick(new[] { "I had your letter from the clerk.", "A letter found me, and I read it twice and burned it.", "I hear you are looking for people." }), $"I am {p.Name}, {p.Age(Day)}, {Specs.TradeName(p.Calling)}{(p.Job < 0 ? " without work" : $" at {B(p.Job)?.Biz?.Name}")}." };
        l.Add(gun != G.Count ? $"I have my own {Goods.Name(gun).ToLowerInvariant()}{(p.Skill[(int)Trade.Outlaw] > 0.4f || p.Skill[(int)Trade.Hunter] > 0.4f ? " and seldom miss with it" : R.Pick(new[] { " and can load it in the dark", ", and it has never let me down", " and keep it clean", ", though I have never pointed it at anybody" }))}." : R.Pick(new[] { "I own no gun. You would have to see to that.", "I have no gun, but I can hold one.", "You would have to find me a gun." })); l.Add(p.Horse >= 0 ? R.Pick(new[] { "I keep a horse.", "I have a horse of my own." }) : R.Pick(new[] { "I have no horse.", "I go on foot, having no horse." })); l.Add(p.Brave > 0.72f ? "Nothing much frightens me any more." : p.Brave > 0.5f ? "I keep my head when it gets loud." : "I am careful, and that is why I am still here."); if (p.Temper > 0.72f) l.Add("They say I have a temper."); if (p.Thirst > 0.78f) l.Add("I take a drink, but not on the day."); if (f.Kill && p.Kind > 0.55f) l.Add("I would sooner not shoot anybody who is not shooting at me.");
        if (f.Loyal || R.Chance(0.4f)) l.Add(k.Faith > 0.6f || k.Faith < 0.32f && p.Id % 3 == 0 ? R.Pick(new[] { "I have never left anybody behind, and I do not mean to start.", "If I give you my hand on it, that holds.", "Ask anybody I rode with. They would all have me back." }) : k.Faith < 0.32f ? R.Pick(new[] { "You ask a lot about loyalty. I go where the money is.", "Nobody ever stayed true to me, so I promise nothing.", "Loyal is a big word. Let us see the money first." }) : R.Pick(new[] { "Treat me fair and I will stay.", "Pay what you say, and you will have no trouble with me.", "Keep your side and I will keep mine.", "I do not cheat people who do not cheat me.", "I stay as long as the money is right." }));
        l.Add($"I want {k.Cut} cents of every dollar we take."); l.Add(R.Pick(new[] { "Name a place and I will come.", "Say where and when.", "Tell me where to find you, and burn this." })); return $"{string.Join(" ", l)} {p.First}.";
    }
    string Accept(Person p, Taker k, Building b, double at) => $"{R.Pick(new[] { "Good.", "Agreed.", "That suits me." })} I will be at {NameOf(b)}{(T(b.Town) is { } t ? $" in {t.Name}" : "")} {WhenOn(at)}. {(p.Female ? "Look for a woman" : "Look for a man")}{(p.Hat > 0 ? " in a hat" : " without a hat")} who asks after nobody. {p.First}.";
    static string WhenOn(double at) => $"on {Cal.Weekday(Cal.Day(at))} at {Cal.Clock(at)}";

    /// <summary>The player has a letter in their hands.</summary>
    void HeardFrom(Letter l)
    {
        if (Feelers.Find(q => q.Id == l.About) is not { } f || f.Takers.Find(q => q.Who == l.From) is not { } k) return; k.Last = l.Text; k.Letter = -1;
        if (l.Tone == WordOffer) { k.Wrote = l.Text; k.State = "read"; } else if (l.Tone == WordYes && Meetings.Find(m => m.Who == k.Who && m.With == You && m.Open) is { } m) { m.Quiet = false; Me.Journal.Add($"{Cal.Date(Day)}: {P(k.Who)?.Name} will come to {m.Spot}, {WhenIs(m.At)}."); }
    }
    /// <summary>Every hour: answers that have been thought over are there, and letters that were lost are given up.</summary>
    void HourWord()
    {
        foreach (var f in Feelers) foreach (var k in f.Takers)
        {
            if (k.State is "silent" or "parted" or "joined" or "read") continue; if (P(k.Who) is not { Alive: true }) { k.State = "silent"; continue; } if (k.Letter < 0) continue; var l = Mail.Find(q => q.Id == k.Letter); if (l == null) { if (k.State is "sent" or "offered") k.State = "silent"; else if (k.State == "asked") k.State = "read"; k.Letter = -1; continue; }
            if (!k.Told && l.To == f.By && l.There && Time >= l.Due) { k.Told = true; Tidings(l); }
        }
    }

    // ------------------------------------------------------------------ the place and the hour

    static readonly Dictionary<BKind, string[]> HouseWords = new() { [BKind.Saloon] = ["saloon", "bar", "pub", "tavern"], [BKind.Hotel] = ["hotel", "inn"], [BKind.Store] = ["store", "shop", "mercantile"], [BKind.Station] = ["station", "depot"], [BKind.Livery] = ["livery", "stable", "stables"], [BKind.Church] = ["church", "chapel"], [BKind.Blacksmith] = ["blacksmith", "smithy", "forge"], [BKind.Gunsmith] = ["gunsmith"], [BKind.Bakery] = ["bakery", "baker"], [BKind.Barber] = ["barber", "barbers"], [BKind.Bank] = ["bank"], [BKind.Undertaker] = ["undertaker"], [BKind.Junk] = ["yard", "salvage"], [BKind.Mill] = ["mill"], [BKind.Sawmill] = ["sawmill"] };
    static readonly HashSet<string> Plain = ["the", "and", "of", "a", "an", "at", "in", "on", "city", "town", "creek", "springs", "house", "company", "co", "sons", "general", "old", "new", "good", "nice", "lets", "let", "us", "we", "meet", "then", "first", "last", "day", "night"];
    /// <summary>The same word, but for a missing s or one slip of the pen.</summary>
    static bool Alike(string a, string b)
    {
        if (a == b) return true; if (a.Length < 3 || b.Length < 3) return false; if (a.TrimEnd('s') == b.TrimEnd('s')) return true; if (a.Length < 5 || b.Length < 5 || Math.Abs(a.Length - b.Length) > 1) return false; int i = 0, j = 0, slips = 0;
        while (i < a.Length && j < b.Length) { if (a[i] == b[j]) { i++; j++; continue; } if (++slips > 1) return false; if (a.Length > b.Length) i++; else if (b.Length > a.Length) j++; else { i++; j++; } } return slips + (a.Length - i) + (b.Length - j) <= 1;
    }
    /// <summary>Which house and what hour somebody means who writes "let us meet at Vogel's bar in Triston City tomorrow at nine".</summary>
    public (Building at, double when, string no) PlaceIn(string text, int town)
    {
        var l = WordsOf(text); if (l.Count == 0) return (null, 0, "Write where you want to meet them."); Town said = null; foreach (var t in Towns) { var own = WordsOf(t.Name).Where(w => !Plain.Contains(w)).ToList(); if (own.Count > 0 && own.TrueForAll(w => l.Exists(q => Alike(q, w))) && (said == null || t.Name.Length > said.Name.Length)) said = t; }
        var named = said == null ? [] : WordsOf(said.Name); if (said != null) l = l.Where(q => !named.Exists(w => Alike(q, w))).ToList(); // Concord Station is a town, and not its depot
        Building best = null; var most = 0.9f; foreach (var b in Buildings)
        {
            if (!b.Done || b.Ruined || b.Biz is not { Closed: false } || said != null && b.Town != said.Id || T(b.Town) is not { } bt) continue; var kinds = HouseWords.GetValueOrDefault(b.Kind); var kind = kinds != null && kinds.Any(l.Contains); var name = 0f; foreach (var w in WordsOf(b.Biz.Name)) if (!Plain.Contains(w) && !(kinds?.Contains(w) ?? false) && !HouseWords.Values.Any(v => v.Contains(w)) && !WordsOf(bt.Name).Contains(w) && l.Exists(q => Alike(q, w))) name += 2;
            if (name == 0 && (!kind || said == null && b.Town != town)) continue; var x = name + (kind ? 1 : 0) + (b.Town == town ? 0.5f : 0); if (x > most) { most = x; best = b; }
        }
        if (best == null) return (null, 0, said != null ? $"Which house in {said.Name}? Name a saloon, a hotel or a shop there." : "Nobody would know where that is. Name a saloon, a hotel or a shop, and the town.");
        // the hour, and if none is named the evening
        l = WordsOf(text); var s = " " + string.Join(' ', l) + " "; float? hour = null; var vague = false; string[] ones = ["one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve"]; for (var i = 0; i < 12; i++) s = s.Replace($" at {ones[i]} ", $" at {i + 1} ").Replace($" {ones[i]} oclock ", $" {i + 1} oclock ").Replace($" in {ones[i]} days ", $" in {i + 1} days "); var c = Regex.Match(s, @" (\d{1,2})(?::(\d\d))? ?(am|pm|oclock)? "); for (; c.Success; c = c.NextMatch()) { var h = int.Parse(c.Groups[1].Value); var half = c.Groups[3].Value; if (h > 23 || half == "" && !s[..c.Index].EndsWith(" at") && !c.Groups[2].Success) continue; if (half == "pm" && h < 12) h += 12; vague = half is ("" or "oclock") && h is > 0 and < 12 && !s.Contains(" morning "); if (half == "am" && h == 12) h = 0; hour = h + (c.Groups[2].Success ? int.Parse(c.Groups[2].Value) % 60 / 60f : 0); break; }
        hour ??= s.Contains(" noon ") ? 12 : s.Contains(" morning ") ? 10 : s.Contains(" afternoon ") ? 15 : s.Contains(" midnight ") ? 23.5f : null; var day = -1; if (s.Contains(" day after tomorrow ")) day = Day + 2; else if (s.Contains(" tomorrow ")) day = Day + 1; else if (s.Contains(" tonight ") || s.Contains(" today ")) day = Day; else if (Regex.Match(s, @" in (\d) days ") is { Success: true } n) day = Day + int.Parse(n.Groups[1].Value); else for (var d = 1; d <= 7; d++) if (l.Contains(Cal.Weekday(Day + d).ToLowerInvariant())) { day = Day + d; break; }
        var free = day < 0; if (free) day = Day + (best.Town == town ? 1 : 2); for (var k = 0; k < (free ? 7 : 1); k++, day++) { var (a, z) = Hours(best, day); if (z <= a) continue; var h = hour ?? Math.Clamp(20, a + 0.5f, z - 1.5f); if (vague && Within(h + 12, a, z - 0.5f)) h += 12; /* at nine, in a saloon, is at night */ if (!Within(h, a, z) || !Within(h, a, z - 0.5f)) return (best, 0, $"{NameOf(best)} is open from {Clocked(a)} to {Clocked(z)}."); var at = day * 1440.0 + h * 60; return at < Time + 60 ? (best, 0, "That is too soon for a letter.") : (best, at, null); }
        return (best, 0, $"{NameOf(best)} does not open that day.");
    }
    /// <summary>Writes to those who answered where to come and when. Who is told is given as bits, the first taker first.</summary>
    public string CallTo(int feeler, int who, string text)
    {
        if (Counter() is not { } o) return "You are not at the post office."; if (Feelers.Find(q => q.Id == feeler && q.By == You) is not { } f) return "That was long ago."; var l = f.Takers.Where((k, i) => i < 31 && (who >> i & 1) != 0 && k.State is ("read" or "late") && P(k.Who) is { Alive: true }).ToList(); if (l.Count == 0) return "Choose somebody to write to."; text = (text ?? "").Trim(); if (text.Length > 300) text = text[..300];
        var (b, at, no) = PlaceIn(text, o.Town); if (no != null) return no; if (Player.Money < l.Count * Postage) return $"The stamps are {Goods.Money(l.Count * Postage)}."; f.Asked = text; f.Town = o.Town; var n = 0; foreach (var k in l) if (Send(Player, k.Who, P(k.Who).Town, Mailed.Word, text, 0, WordPlace) is { } s) { s.About = f.Id; k.Letter = s.Id; k.Place = b.Id; k.When = at; k.State = "asked"; k.Told = false; n++; }
        if (n == 0) return "The office takes no more letters today."; Me.Journal.Add($"{Cal.Date(Day)}: asked {string.Join(", ", l.Select(k => P(k.Who).First))} to come to {NameOf(b)}, {WhenIs(at)}."); Toast($"You ask {(n == 1 ? P(l[0].Who).First : $"{n} of them")} to {NameOf(b)}, {WhenIs(at)}."); return null;
    }

    // ------------------------------------------------------------------ riding together

    /// <summary>They have shaken hands on it.</summary>
    void SignOn(Person p) { if (Signed(p) is not { State: "coming" } k) return; k.State = "joined"; var r = p.With(You); r.Like = Math.Max(r.Like, 0.12f + k.Faith * 0.2f); r.Trust = Math.Max(r.Trust, 0.2f); if (p.Job >= 0) Quit(p); Me.Journal.Add($"{Cal.Date(Day)}: {p.Name} rides with me now, for {k.Cut} cents of every dollar."); }
    /// <summary>After a robbery everybody who was in on it gets what was agreed. Now and then somebody helps themselves to more.</summary>
    void ShareOut(long took)
    {
        var l = Company().Where(p => Partner(p) != null).ToList(); if (l.Count == 0 || took <= 0) return; var all = l.Sum(p => Partner(p).Cut); var each = all > 70 ? 70f / all : 1; long paid = 0; foreach (var p in l)
        {
            var k = Partner(p); var c = Math.Min((long)(took * k.Cut * each / 100), Player.Money); if (k.Faith < 0.3f && R.Chance(0.35f)) { c = Math.Min(c * 3, Player.Money); Player.Money -= c; p.Money += c; k.State = "parted"; PartWith(p); Recollect(p, Dent.Cheat, "took more than the share @ had promised, and left", 0.05f); Toast($"{p.First} has gone, and {Goods.Money(c)} with them."); Me.Journal.Add($"{Cal.Date(Day)}: {p.Name} made off with {Goods.Money(c)} of what we took."); continue; }
            Player.Money -= c; p.Money += c; paid += c; k.Faith = Math.Min(1, k.Faith + 0.12f); var r = p.With(You); r.Like = Math.Min(1, r.Like + 0.08f); r.Trust = Math.Min(1, r.Trust + 0.1f); Recollect(p, Dent.Kept, $"had a fair share of the takings from @, {Goods.Money(c)}", 0.25f);
        }
        if (paid > 0) Toast($"You share out {Goods.Money(paid)}, as agreed."); 
    }
    /// <summary>Once a day: idle partners lose patience, and the false ones think about the price on your head. True when they are gone.</summary>
    bool Wavers(Person p, Taker k)
    {
        if (k.Faith < 0.32f && Player.Bounty >= 5000 && R.Chance(0.3f)) { WorldEvent e = null; for (var i = p.Knows.Count - 1; i >= 0 && e == null; i--) if (Events[p.Knows[i]] is { Solved: false, Masked: false } x && x.Who == You && x.Kind is Ev.Killing or Ev.Robbery or Ev.ShopRobbery or Ev.Assault or Ev.Theft) e = x; k.State = "parted"; PartWith(p); Toast($"{p.First} slipped away without a word."); Me.Journal.Add($"{Cal.Date(Day)}: {p.Name} is gone. I don't like it."); if (e != null && Find(NearestTown(p.X, p.Y, out _).Id, BKind.Sheriff) is { } s) { AbortHauls(p); p.Plan.Clear(); Do(p, "off to sell what they know", In(s.Id, Spot.Customer, -1, true), new PlanStep(Step.Report) { A = e.Id }); } return true; }
        k.Faith = Math.Max(0, k.Faith - 0.015f); if (k.Faith < 0.08f && R.Chance(0.4f)) { k.State = "parted"; PartWith(p); Toast($"{p.First} is tired of waiting for the money, and has left."); return true; } return false;
    }
    /// <summary>What a narrator has to know of it.</summary>
    string Bargain(Person q)
    {
        if (Signed(q) is not { } k || FeelerOf(k) is not { } f) return ""; var heart = k.Faith > 0.6f ? "You mean to stand by them." : k.Faith < 0.32f ? "In your heart you look out for yourself first; do not say so." : "You are true to whoever keeps their side.";
        return k.State == "joined" ? $"You ride with them as a partner in this: \"{f.Text}\". Your share is {k.Cut} cents of every dollar taken. {heart}\n" : $"They let it be known by letter: \"{f.Text}\". You answered: \"{k.Wrote}\". They wrote back: \"{f.Asked}\". You came to look them over and join them for {k.Cut} cents of every dollar taken. You know what sort of work it is and are willing. Unless they insult or frighten you off, say yes when they want you, and use do_errand with travel_with_them. {heart}\n";
    }
}
