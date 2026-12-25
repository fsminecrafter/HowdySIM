using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HowdySim.Sim;

namespace HowdySim.Narration;

/// <summary>What a tool was asked to do, however it was written down: numbers may come as words and names as numbers.</summary>
public sealed class Args(IReadOnlyDictionary<string, JsonElement> all)
{
    public string S(string k) => all.TryGetValue(k, out var v) ? v.ValueKind == JsonValueKind.String ? Storyteller.Clean(v.GetString()) : v.ValueKind is JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False ? v.ToString() : "" : "";
    public int I(string k, int or = 0) => all.TryGetValue(k, out var v) ? v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) ? (int)Math.Clamp(d, -1e9, 1e9) : int.TryParse(S(k), out var n) ? n : or : or;
    public float F(string k) => all.TryGetValue(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) ? (float)Math.Clamp(d, -1e6, 1e6) : 0;
    public bool B(string k) => all.TryGetValue(k, out var v) && v.ValueKind == JsonValueKind.True;
    /// <summary>A list of things, each with fields of its own. Some models write the whole list as text.</summary>
    public List<Args> L(string k)
    {
        var l = new List<Args>(); if (!all.TryGetValue(k, out var v)) return l; if (v.ValueKind == JsonValueKind.String) try { using var d = JsonDocument.Parse(v.GetString()); v = d.RootElement.Clone(); } catch (JsonException) { return l; } if (v.ValueKind == JsonValueKind.Array) foreach (var x in v.EnumerateArray()) if (x.ValueKind == JsonValueKind.Object) l.Add(new Args(x.EnumerateObject().GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.Last().Value.Clone()))); return l;
    }
}

/// <summary>Whoever is holding the tools: the world they work on, the person they speak for in a conversation, and how many actions are left.</summary>
public sealed class Hand { public World World; public Person Self; public Desk Desk; public int Left = 14; public readonly List<string> Did = new(); }

/// <summary>One thing a storyteller can do. What it does is decided in the simulation, which may refuse.</summary>
public sealed class Knack
{
    public string Name, What; public Dictionary<string, JsonElement> Props; public string[] Need; public Func<Hand, Args, Deed> Do; public bool Reads;
    public object Schema => new Dictionary<string, object> { ["type"] = "object", ["properties"] = Props, ["required"] = Need };
}

public static class Kit
{
    static Knack K(string name, string what, string props, string need, Func<Hand, Args, Deed> act, bool reads = false) { using var d = JsonDocument.Parse("{" + props + "}"); return new Knack { Name = name, What = what, Props = d.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone()), Need = need.Split(' ', StringSplitOptions.RemoveEmptyEntries), Do = act, Reads = reads }; }
    static string P(string name, string type, string what) => $"\"{name}\":{{\"type\":\"{type}\",\"description\":\"{what}\"}}";
    static string One(string name, IEnumerable<string> of, string what) => $"\"{name}\":{{\"type\":\"string\",\"enum\":[{string.Join(",", of.Select(x => $"\"{x}\""))}],\"description\":\"{what}\"}}";
    static string All(params string[] p) => string.Join(",", p);
    static Deed Tell(string s) => Deed.Done(s);

    static Town TownBy(World w, string s) => int.TryParse(s, out var i) ? w.T(i) : w.Towns.Find(t => t.Name.Equals(s, StringComparison.OrdinalIgnoreCase));
    static Building PlaceBy(World w, string s) => int.TryParse(s, out var i) ? w.B(i) : w.Buildings.Find(b => b.Biz != null && b.Biz.Name.Equals(s, StringComparison.OrdinalIgnoreCase));
    static Gang GangBy(World w, string s) => int.TryParse(s, out var i) ? (uint)i < (uint)w.Gangs.Count ? w.Gangs[i] : null : w.Gangs.Find(g => g.Name.Equals(s, StringComparison.OrdinalIgnoreCase));
    static Deed With(Hand h, Args a, string k, Func<Person, Deed> f) => h.World.ByName(a.S(k)) is { } p ? f(p) : Deed.No($"Refused: nobody is called \"{a.S(k)}\". Use people or look_up to find the id.");

    /// <summary>Which goods are meant, by their name in the shop or in the code.</summary>
    static G Thing(string s) { s = s.Trim(); if (Enum.TryParse<G>(s.Replace(" ", ""), true, out var g) && Enum.IsDefined(g)) return g; return Goods.All.FirstOrDefault(x => x.Name.Equals(s, StringComparison.OrdinalIgnoreCase) || x.Name.Equals(s.TrimEnd('s'), StringComparison.OrdinalIgnoreCase))?.Id ?? G.Count; }
    static int Hour(Args a, string k, int or) => Math.Clamp(a.I(k, or), 0, 24);
    static Beat Step(World w, Args a) => new() { What = a.S("what").ToLowerInvariant(), If = a.S("only_if").ToLowerInvariant(), After = a.I("days_after", 1), Hour = Hour(a, "hour", 14), Text = Short(a.S("why"), 160), Who = w.ByName(a.S("who"))?.Id ?? -1, Whom = w.ByName(a.S("whom"))?.Id ?? -1, Place = PlaceBy(w, a.S("place"))?.Id ?? -1, Town = TownBy(w, a.S("town"))?.Id ?? -1, Gang = GangBy(w, a.S("gang"))?.Id ?? -1, Kind = a.S("ask") is { Length: > 0 } k ? k.ToLowerInvariant() : "bring", Good = Thing(a.S("item")), Qty = a.I("count", 1), Cents = a.I("cents"), Reward = Math.Max(0, a.I("reward")) };

    const string Who = "Name or id number of a person"; const string TownIs = "Name or id number of a town"; const string Why = "The reason, in a few words, as people in town would tell it";

    /// <summary>For finding things out. These change nothing.</summary>
    public static readonly Knack[] Reading =
    [
        K("look_up", "Everything known about one person: character, work, family, closest people, money, what has passed between them and the player.", P("who", "string", Who), "who", (h, a) => Tell(h.World.Dossier(h.World.ByName(a.S("who")))), true),
        K("people", "Lists people in a town, one per line with their id. which narrows it down: all, met (the player has dealt with them), jobless, outlaws, single, poor, rich, or a trade such as doctor, or a last name.", All(P("town", "string", TownIs + ", or empty for everywhere"), P("which", "string", "all, met, jobless, outlaws, single, poor, rich, a trade or a last name")), "which", (h, a) => Tell(h.World.Folk(TownBy(h.World, a.S("town")), a.S("which"))), true),
        K("town_report", "A town's people, treasury, tax, mayor, streets, what is being built, what is dear and what buildings would cost.", P("town", "string", TownIs), "town", (h, a) => Tell(h.World.TownReport(TownBy(h.World, a.S("town")))), true),
        K("businesses", "Every business with its id, its till, its hands and its owner.", P("town", "string", TownIs + ", or empty for everywhere"), "", (h, a) => Tell(h.World.Businesses(TownBy(h.World, a.S("town")))), true),
        K("gangs", "The outlaw gangs, their members and what they have.", "", "", (h, _) => Tell(h.World.GangReport()), true),
        K("recent_events", "What has happened lately, most important first cut.", All(P("days", "integer", "How many days back, 1 to 30"), P("town", "string", TownIs + ", or empty for everywhere")), "days", (h, a) => Tell(h.World.News(Math.Clamp(a.I("days", 6), 1, 30), TownBy(h.World, a.S("town")))), true),
        K("plans", "What is planned for the coming days, and what became of earlier plans.", "", "", (h, _) => Tell(h.World.PlanReport()), true),
        K("stories", "The stories that are going on, step by step, and how the last ones ended.", "", "", (h, _) => Tell(h.World.YarnReport()), true),
        K("roads_and_landmarks", "Roads and landmarks with their ids, names and stories.", "", "", (h, _) => Tell(h.World.RoadReport()), true),
    ];

    public static readonly Knack[] Events =
    [
        K("plan_event", "Plans something for a later day. It is carried out by real people who must still be alive and able then, so it can fail. robbery: a gang robs a bank, store, saloon, hotel or gunsmith (gang, place). protection: a gang squeezes a business (gang, place). ambush: a gang lies in wait on a road (gang, road). dance (town). speech: the mayor speaks (town; why is what is said). collection: the church collects for somebody (town, whom). strike: the hands at a business stop work (place). duel: one person goes after another they hate (who, whom). posse: a town's law rides after a gang (town, gang).",
            All(One("kind", World.FateKinds.Where(k => k != "newcomer"), "What happens"), P("day", "integer", "Day number, later than today"), P("hour", "integer", "0 to 23"), P("town", "string", TownIs), P("place", "string", "Name or id of a business"), P("gang", "string", "Name or id of a gang"), P("road", "integer", "Id of a road"), P("who", "string", Who), P("whom", "string", Who), P("why", "string", Why)), "kind day",
            (h, a) => { var w = h.World; return w.Plan(new Fated { Kind = a.S("kind"), Day = a.I("day"), Hour = a.I("hour"), Town = TownBy(w, a.S("town"))?.Id ?? -1, Place = PlaceBy(w, a.S("place"))?.Id ?? -1, Gang = GangBy(w, a.S("gang"))?.Id ?? -1, Road = a.I("road", -1), Who = w.ByName(a.S("who"))?.Id ?? -1, Whom = w.ByName(a.S("whom"))?.Id ?? -1, Why = Short(a.S("why"), 160) }); }),
        K("plan_story", "Plans something that goes on for days between people who live here, in 2 to 8 steps that follow each other. Every step is tried when its day comes, by the same rules as everything else, and may fail. ask_player: somebody looks for the player and asks them for goods (bring), money (pay) or to come somewhere (come); later steps can depend on the answer with only_if. The player may ignore it, so give it an ending either way. Only one story at a time in a town.",
            All(P("title", "string", "A short title, as in: The mule and the preacher"), P("town", "string", TownIs), P("why", "string", "What is at the bottom of it"), "\"steps\":{\"type\":\"array\",\"description\":\"In the order they happen\",\"items\":{\"type\":\"object\",\"properties\":{" + All(One("what", World.BeatNames, "What happens"), P("days_after", "integer", "Days after the step before, 0 to 8"), One("only_if", ["yes", "no"], "Only after the last ask_player or event went well (yes) or badly (no). Leave out for always"), P("who", "string", Who), P("whom", "string", Who + ", for steps between two people"), P("place", "string", "Name or id of a building"), P("town", "string", TownIs + ", for move_town"), P("gang", "string", "Name or id of a gang"), One("ask", ["bring", "pay", "come"], "For ask_player"), P("item", "string", "For bring: which goods, as in: medicine"), P("count", "integer", "For bring: how many"), P("cents", "integer", "For pay or steal"), P("reward", "integer", "For ask_player: cents they pay for it, out of their own pocket"), P("why", "string", "The reason, or what they say when they ask")) + "},\"required\":[\"what\"]}}"), "title town steps",
            (h, a) => { var w = h.World; return w.Spin(new Yarn { Title = Short(a.S("title"), 70), Why = Short(a.S("why"), 200), Town = TownBy(w, a.S("town"))?.Id ?? -1, Penned = true, Beats = a.L("steps").Select(x => Step(w, x)).ToList() }); }),
        K("end_story", "Lets a story end here.", All(P("id", "integer", "Its number"), P("why", "string", Why)), "id", (h, a) => h.World.Unspin(a.I("id"), a.S("why"))),
        K("cancel_event", "Calls off something that is planned.", P("id", "integer", "The plan's number"), "id", (h, a) => h.World.Unplan(a.I("id"))),
        K("expect_newcomer", "Somebody has written ahead and will come on a later train to settle. They bring their own past, look for work like anybody else, and are then a person like any other.",
            All(P("town", "string", TownIs), P("day", "integer", "Day number from which they may come"), P("first", "string", "First name"), P("last", "string", "Last name"), P("female", "boolean", "true for a woman"), P("age", "integer", "17 to 70"), One("trade", Enum.GetNames<Trade>().Where(t => t is not ("None" or "Outlaw" or "Mayor" or "Lawman" or "Count")).Select(t => t.ToLowerInvariant()), "What they know how to do"), P("past", "string", "Their past in two or three sentences, starting with a verb, as in: Came west with a trunk"), P("habit", "string", "One small habit, as in: hums when nervous")), "town day first last age trade",
            (h, a) => h.World.Expect(new Newcomer { Town = TownBy(h.World, a.S("town"))?.Id ?? -1, Day = a.I("day"), First = Short(a.S("first"), 18), Last = Short(a.S("last"), 18), Female = a.B("female"), Age = a.I("age", 30), Trade = Enum.TryParse<Trade>(a.S("trade"), true, out var t) ? t : Trade.Laborer, Story = a.S("past"), Quirk = a.S("habit") is { Length: > 2 } q ? q : "keeps to the edge of a crowd" })),
    ];

    public static readonly Knack[] Lives =
    [
        K("describe_person", "Writes down somebody's past, a habit, or one more true thing about them. Leave empty what should stay as it is. It must fit what look_up says.", All(P("who", "string", Who), P("past", "string", "Two or three sentences starting with a verb, as in: Came west with a trunk"), P("habit", "string", "One small habit, as in: hums when nervous"), P("fact", "string", "One more true thing")), "who", (h, a) => With(h, a, "who", p => h.World.Describe(p, a.S("past"), a.S("habit"), a.S("fact")))),
        K("quit_job", "Somebody leaves their work.", All(P("who", "string", Who), P("why", "string", Why)), "who why", (h, a) => With(h, a, "who", p => h.World.QuitWork(p, a.S("why")))),
        K("take_job", "Somebody starts work at a business that has an open place they are skilled enough for.", All(P("who", "string", Who), P("place", "string", "Name or id of the business"), P("why", "string", Why)), "who place", (h, a) => With(h, a, "who", p => h.World.TakeWork(p, PlaceBy(h.World, a.S("place")), a.S("why")))),
        K("bring_together", "Two people grow closer, as friends or more. Works once a day for the same two.", All(P("who", "string", Who), P("whom", "string", Who), P("why", "string", Why)), "who whom", (h, a) => With(h, a, "who", p => With(h, a, "whom", q => h.World.BringTogether(p, q, a.S("why"))))),
        K("fall_out", "Two people quarrel. Works once a day for the same two.", All(P("who", "string", Who), P("whom", "string", Who), P("why", "string", Why)), "who whom why", (h, a) => With(h, a, "who", p => With(h, a, "whom", q => h.World.FallOut(p, q, a.S("why"))))),
        K("marry", "Two people who are already in love are married.", All(P("who", "string", Who), P("whom", "string", Who)), "who whom", (h, a) => With(h, a, "who", p => With(h, a, "whom", q => h.World.Marry(p, q)))),
        K("move_town", "Somebody moves to another town with their family.", All(P("who", "string", Who), P("town", "string", TownIs), P("why", "string", Why)), "who town why", (h, a) => With(h, a, "who", p => h.World.MoveTown(p, TownBy(h.World, a.S("town")), a.S("why")))),
        K("join_gang", "Somebody crooked or desperate rides off to join a gang.", All(P("who", "string", Who), P("gang", "string", "Name or id of the gang"), P("why", "string", Why)), "who gang why", (h, a) => With(h, a, "who", p => h.World.TakeToTheRoad(p, GangBy(h.World, a.S("gang")), a.S("why")))),
        K("leave_gang", "An outlaw who is not the leader gives it up.", All(P("who", "string", Who), P("why", "string", Why)), "who why", (h, a) => With(h, a, "who", p => h.World.LeaveTheRoad(p, a.S("why")))),
        K("change_trait", "Something that happened changes somebody a little.", All(P("who", "string", Who), One("trait", World.Traits, "Which side of them"), P("by", "number", "From -0.15 to 0.15"), P("why", "string", Why)), "who trait by why", (h, a) => With(h, a, "who", p => h.World.Alter(p, a.S("trait"), a.F("by"), a.S("why")))),
    ];

    /// <summary>For those who run something: gangs and the law.</summary>
    public static readonly Knack[] Sides =
    [
        K("lie_low", "A gang keeps quiet for some days, because the law is close or somebody is hurt.", All(P("gang", "string", "Name or id of the gang"), P("days", "integer", "1 to 12"), P("why", "string", Why)), "gang days", (h, a) => h.World.LieLow(GangBy(h.World, a.S("gang")), a.I("days", 3), a.S("why"))),
        K("share_loot", "A gang's leader shares out half of what is in the chest.", P("gang", "string", "Name or id of the gang"), "gang", (h, a) => h.World.ShareOut(GangBy(h.World, a.S("gang")))),
        K("new_leader", "One of the riders takes over the gang. They must be a match for the old leader.", All(P("gang", "string", "Name or id of the gang"), P("who", "string", Who), P("why", "string", Why)), "gang who", (h, a) => With(h, a, "who", p => h.World.Overthrow(GangBy(h.World, a.S("gang")), p, a.S("why")))),
        K("raise_bounty", "A sheriff raises the price on somebody who is already wanted. The treasury must be able to pay it. Not for the player.", All(P("town", "string", TownIs), P("who", "string", Who), P("cents", "integer", "How much more, 100 to 10000"), P("why", "string", Why)), "town who cents", (h, a) => With(h, a, "who", p => h.World.RaisePrice(TownBy(h.World, a.S("town")), p, a.I("cents"), a.S("why")))),
        K("post_guard", "A sheriff sends a free lawman to stand outside a building for some hours, now.", All(P("town", "string", TownIs), P("place", "string", "Name or id of the business"), P("hours", "integer", "1 to 8")), "town place hours", (h, a) => h.World.StandGuard(TownBy(h.World, a.S("town")), PlaceBy(h.World, a.S("place")), a.I("hours", 3))),
    ];

    /// <summary>For those who own something: shops, works and farms.</summary>
    public static readonly Knack[] Owners =
    [
        K("change_price", "An owner sells something cheaper or dearer. The market pulls the price back within days.", All(P("place", "string", "Name or id of the business"), P("item", "string", "Which goods"), P("percent", "integer", "-30 to 30")), "place item percent", (h, a) => h.World.Reprice(PlaceBy(h.World, a.S("place")), Thing(a.S("item")), a.I("percent"), "")),
        K("change_wages", "An owner raises or cuts everybody's pay.", All(P("place", "string", "Name or id of the business"), P("percent", "integer", "-20 to 20"), P("why", "string", Why)), "place percent why", (h, a) => h.World.Payroll(PlaceBy(h.World, a.S("place")), a.I("percent"), a.S("why"))),
        K("change_hours", "A shop opens and closes at other hours.", All(P("place", "string", "Name or id of the business"), P("open", "integer", "Hour, from 4"), P("close", "integer", "Hour, until 24")), "place open close", (h, a) => h.World.NewHours(PlaceBy(h.World, a.S("place")), a.I("open", 8), a.I("close", 18))),
        K("look_for_help", "An owner looks for one more hand.", All(P("place", "string", "Name or id of the business"), P("why", "string", Why)), "place", (h, a) => h.World.Vacancy(PlaceBy(h.World, a.S("place")), a.S("why"))),
        K("let_go", "An owner sends somebody away who works there.", All(P("place", "string", "Name or id of the business"), P("who", "string", Who), P("why", "string", Why)), "place who why", (h, a) => With(h, a, "who", p => h.World.LayOff(PlaceBy(h.World, a.S("place")), p, a.S("why")))),
        K("sow_next", "A farmer grows something else in one of their fields next time.", All(P("place", "string", "Name or id of the farm"), One("crop", Enum.GetNames<Crop>().Where(c => c != "None").Select(c => c.ToLowerInvariant()), "What to sow")), "place crop", (h, a) => h.World.SowNext(PlaceBy(h.World, a.S("place")), Enum.TryParse<Crop>(a.S("crop"), true, out var c) ? c : Crop.None, "")),
        K("sell_field", "A farmer offers their farthest field for sale.", All(P("place", "string", "Name or id of the farm"), P("cents", "integer", "What they ask, or 0 for the usual price")), "place", (h, a) => h.World.OfferField(PlaceBy(h.World, a.S("place")), a.I("cents"))),
    ];

    public static readonly Knack[] Office =
    [
        K("build", "The mayor has something built at the town's expense. It must be affordable; carpenters raise it from materials that are bought and carried in, which takes days.", All(P("town", "string", TownIs), One("what", World.RaisedNames, "What to build"), P("why", "string", Why)), "town what why", (h, a) => h.World.Decree(TownBy(h.World, a.S("town")), a.S("what"), a.S("why"))),
        K("set_tax", "Sets the tax on private houses, in cents a day. More money for the town, fewer friends for the mayor.", All(P("town", "string", TownIs), P("cents", "integer", "0 to 20; 4 is usual"), P("why", "string", Why)), "town cents why", (h, a) => h.World.SetTax(TownBy(h.World, a.S("town")), a.I("cents", 4), a.S("why"))),
        K("advertise", "Puts notices in the papers back East, so that more people come on the next trains.", All(P("town", "string", TownIs), P("cents", "integer", "What to spend, in cents, at least 500")), "town cents", (h, a) => h.World.Advertise(TownBy(h.World, a.S("town")), a.I("cents"))),
        K("relief", "Shares money out among the poorest.", All(P("town", "string", TownIs), P("cents", "integer", "What to spend in all, in cents")), "town cents", (h, a) => h.World.Alms(TownBy(h.World, a.S("town")), a.I("cents"))),
        K("pave_street", "Chooses the street to be paved next.", All(P("town", "string", TownIs), P("street", "integer", "The number of the street in town_report")), "town street", (h, a) => h.World.PaveFirst(TownBy(h.World, a.S("town")), a.I("street", -1))),
    ];

    public static readonly Knack[] Places =
    [
        K("name_place", "Gives a road, street or landmark a new name and story, on every sign and map. Only when something happened there that people would name it after.", All(One("kind", ["road", "street", "landmark"], "What it is"), P("id", "integer", "Its id; for a street, the town's id"), P("street", "integer", "For a street, its number in the town"), P("name", "string", "At most four words"), P("story", "string", "How it got the name, in one to three sentences")), "kind id name story", (h, a) => h.World.NamePlace(a.S("kind"), a.I("id", -1), a.I("street", -1), a.S("name"), a.S("story"))),
    ];

    /// <summary>For the person the player is talking to. They speak and act only for themselves.</summary>
    public static readonly Knack[] Talking =
    [
        K("do_errand", "You do something with your own two feet because you agreed to: go upstairs and come back, step outside, bar or open the doors of a place that is yours to shut, go somewhere, sit, wait, travel along with them or stop. You do it as soon as you have finished speaking.", All(One("what", World.ErrandNames, "What you do"), P("place", "string", "For go_to_place: the name of the business"), P("minutes", "integer", "How long, 1 to 60")), "what", (h, a) => h.World.Errand(h.Self, a.S("what"), a.S("place"), a.I("minutes", 5))),
        K("lend_money", "You lend them money out of your own pocket. It is written down as a debt.", P("cents", "integer", "In cents: 1000 is ten dollars"), "cents", (h, a) => h.World.Lend(h.Self, a.I("cents"))),
        K("give_item", "You hand over something you carry.", All(P("item", "string", "What, as in: bread"), P("count", "integer", "How many")), "item count", (h, a) => Enum.TryParse<G>(a.S("item").Replace(" ", ""), true, out var g) || (g = Goods.All.FirstOrDefault(x => x.Name.Equals(a.S("item"), StringComparison.OrdinalIgnoreCase))?.Id ?? G.Count) != G.Count ? h.World.HandOver(h.Self, g, a.I("count", 1)) : Deed.No($"Refused: you carry {h.World.Carried(h.Self)}.")),
        K("note_promise", "They have just given you their word on something. It is written down with its day, and you will know whether they kept it. bring: goods. pay: money. come: to come by some day, without an hour; for a set hour use arrange_meeting instead. other: anything else, which only you can judge.", All(One("kind", ["bring", "pay", "come", "other"], "What sort of promise"), P("days", "integer", "In how many days, 1 to 30"), P("item", "string", "For bring: which goods"), P("count", "integer", "For bring: how many"), P("cents", "integer", "For pay"), P("place", "string", "For come: name of a business, or empty for coming to see you"), P("what", "string", "For other: what they will do, as in: mend the fence")), "kind days", (h, a) => h.World.Pledge(h.Self, a.S("kind"), Thing(a.S("item")), a.I("count", 1), a.I("cents"), PlaceBy(h.World, a.S("place")), a.I("days", 3), a.S("what"))),
        K("arrange_meeting", "The two of you agree to meet later at a place and an hour. You will really go there on your own feet when the time comes and wait for them. Use it as soon as you say yes to meeting, or when they accept a meeting you proposed. If something is agreed already, this changes it. It is refused if the place is closed then, you are at work, or it is too far.", All(P("place", "string", "here, for the place you are both in now; my home; their home; or the name of a business in town or a landmark nearby"), P("day", "integer", "0 today, 1 tomorrow, up to 14. An hour after midnight belongs to the next day"), P("hour", "integer", "0 to 23. This evening or tonight is 19 to 21, unless they say otherwise"), P("minute", "integer", "0 to 59, usually 0"), P("about", "string", "What it is about, in a few words, as in: the loan for the mill")), "place day hour", (h, a) => h.World.Arrange(h.Self, a.S("place"), a.I("day"), a.I("hour", -1) + Math.Clamp(a.I("minute"), 0, 59) / 60f, a.S("about"))),
        K("call_off_meeting", "The meeting the two of you agreed on will not take place.", "", "", (h, _) => h.World.CallOff(h.Self)),
        K("take_what_was_promised", "They hand over the goods or money they promised you. Only if you were told that they have it with them.", P("promise", "integer", "The number of the promise"), "promise", (h, a) => h.World.Fulfil(h.Self, h.World.Vows.Find(v => v.Id == a.I("promise", -1)))),
        K("judge_promise", "Decide whether a promise of the kind that only you can judge was kept.", All(P("promise", "integer", "The number of the promise"), P("kept", "boolean", "true if they kept it")), "promise kept", (h, a) => h.World.Judge(h.Self, a.I("promise", -1), a.B("kept"))),
        K("accept_their_yes", "They agreed to what you asked them for. It becomes a promise.", "", "", (h, _) => h.World.Agree(h.Self)),
        K("accept_their_no", "They will not do what you asked them for.", "", "", (h, _) => h.World.Decline(h.Self)),
        K("become_sweethearts", "You agree to walk out together, if they asked and you want to.", "", "", (h, _) => h.World.Court(h.Self)),
        K("end_courtship", "You break it off.", "", "", (h, _) => h.World.Uncourt(h.Self)),
        K("recall", "What you yourself know or have heard: about a person, the way to a place, prices in town, what is on your own shelves right now if you keep a shop (stock, with the name of the goods or without), work going, or news.", All(One("about", ["person", "way", "prices", "stock", "work", "news", "my_pockets"], "What to think about"), P("name", "string", "The person, place or goods, if there is one")), "about", (h, a) => Tell(h.World.Recall(h.Self, a.S("about"), a.S("name"))), true),
        K("add_to_your_story", "Something about your own life that you just told them and that should stay true from now on.", P("fact", "string", "One sentence about yourself"), "fact", (h, a) => h.World.Describe(h.Self, null, null, a.S("fact"))),
    ];

    static string Short(string s, int n) => s.Length <= n ? s : s[..n];
}

/// <summary>
/// Lets the player's own Claude Code reach the game's tools. It listens on this computer only, on a port picked at random,
/// and answers only to an address that holds a secret made for that one conversation.
/// </summary>
sealed class Bench : IDisposable
{
    public sealed class Seat { public string Secret; public IReadOnlyList<Knack> Tools; public Func<string, IReadOnlyDictionary<string, JsonElement>, CancellationToken, Task<Deed>> Call; }
    readonly TcpListener _l = new(IPAddress.Loopback, 0); readonly Dictionary<string, Seat> _seats = new(); readonly CancellationTokenSource _stop = new(); public readonly int Port;
    public Bench() { _l.Start(); Port = ((IPEndPoint)_l.LocalEndpoint).Port; _ = Accept(); }
    public Seat Sit(IReadOnlyList<Knack> tools) { var s = new Seat { Secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant(), Tools = tools }; lock (_seats) _seats[s.Secret] = s; return s; }
    public void Leave(Seat s) { if (s != null) lock (_seats) _seats.Remove(s.Secret); }
    public string Address(Seat s) => $"http://127.0.0.1:{Port}/mcp/{s.Secret}";
    public void Dispose() { _stop.Cancel(); _l.Stop(); }

    async Task Accept() { while (!_stop.IsCancellationRequested) { TcpClient c; try { c = await _l.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false); } catch { return; } _ = Task.Run(async () => { using (c) try { await Serve(c.GetStream()).ConfigureAwait(false); } catch (Exception e) when (e is IOException or OperationCanceledException or JsonException or FormatException or ObjectDisposedException) { } }); } }

    async Task Serve(NetworkStream s)
    {
        var buf = new byte[16384]; var have = 0; var head = -1; while (head < 0) { if (have == buf.Length) { if (have > 65536) return; Array.Resize(ref buf, have * 2); } var n = await s.ReadAsync(buf.AsMemory(have), _stop.Token).ConfigureAwait(false); if (n == 0) return; have += n; head = buf.AsSpan(0, have).IndexOf("\r\n\r\n"u8); }
        var lines = Encoding.ASCII.GetString(buf, 0, head).Split("\r\n"); var first = lines[0].Split(' '); if (first.Length < 2) return; var h = lines.Skip(1).Select(x => x.Split(':', 2)).Where(x => x.Length == 2).GroupBy(x => x[0].Trim().ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First()[1].Trim());
        Seat seat; lock (_seats) _seats.TryGetValue(first[1].StartsWith("/mcp/") ? first[1][5..].Split('?')[0] : "", out seat); if (seat == null) { await Answer(s, 404, null).ConfigureAwait(false); return; } if (first[0] != "POST") { await Answer(s, 405, null).ConfigureAwait(false); return; }
        if (h.TryGetValue("expect", out var ex) && ex.Contains("100")) await s.WriteAsync("HTTP/1.1 100 Continue\r\n\r\n"u8.ToArray(), _stop.Token).ConfigureAwait(false); var body = new MemoryStream(); body.Write(buf, head + 4, have - head - 4);
        if (h.TryGetValue("content-length", out var cl)) { var want = int.Parse(cl); if (want is < 0 or > 1_000_000) return; while (body.Length < want) { var n = await s.ReadAsync(buf, _stop.Token).ConfigureAwait(false); if (n == 0) return; body.Write(buf, 0, n); } }
        else if (h.TryGetValue("transfer-encoding", out var te) && te.Contains("chunked", StringComparison.OrdinalIgnoreCase)) { byte[] whole; while (!Chunks(body.ToArray(), out whole)) { if (body.Length > 1_000_000) return; var n = await s.ReadAsync(buf, _stop.Token).ConfigureAwait(false); if (n == 0) return; body.Write(buf, 0, n); } body = new MemoryStream(whole); }
        using var d = JsonDocument.Parse(body.ToArray()); var e = d.RootElement; if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty("id", out var id)) { await Answer(s, 202, null).ConfigureAwait(false); return; } var method = e.TryGetProperty("method", out var m) ? m.GetString() : ""; var ps = e.TryGetProperty("params", out var pp) && pp.ValueKind == JsonValueKind.Object ? pp : default; object result;
        switch (method)
        {
            case "initialize": result = new { protocolVersion = ps.ValueKind == JsonValueKind.Object && ps.TryGetProperty("protocolVersion", out var v) ? v.GetString() : "2025-11-25", capabilities = new { tools = new { } }, serverInfo = new { name = "howdy", version = "1" } }; break;
            case "tools/list": result = new { tools = seat.Tools.Select(t => new { name = t.Name, description = t.What, inputSchema = t.Schema }) }; break;
            case "tools/call":
            {
                var a = ps.TryGetProperty("arguments", out var ar) && ar.ValueKind == JsonValueKind.Object ? ar.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone()) : new(); var r = seat.Call == null ? Deed.No("Refused: the conversation is over.") : await seat.Call(ps.TryGetProperty("name", out var nm) ? nm.GetString() : "", a, _stop.Token).ConfigureAwait(false); result = new { content = new[] { new { type = "text", text = r.Text } }, isError = !r.Ok }; break;
            }
            default: result = new { }; break;
        }
        await Answer(s, 200, JsonSerializer.SerializeToUtf8Bytes(new { jsonrpc = "2.0", id, result })).ConfigureAwait(false);
    }
    static bool Chunks(byte[] b, out byte[] whole) { var o = new MemoryStream(); whole = null; var i = 0; while (true) { var e = b.AsSpan(i).IndexOf("\r\n"u8); if (e < 0) return false; var n = Convert.ToInt32(Encoding.ASCII.GetString(b, i, e).Split(';')[0].Trim(), 16); i += e + 2; if (n == 0) { whole = o.ToArray(); return true; } if (i + n + 2 > b.Length) return false; o.Write(b, i, n); i += n + 2; } }
    async Task Answer(NetworkStream s, int code, byte[] json) { json ??= []; var head = $"HTTP/1.1 {code} {(code < 300 ? "OK" : "No")}\r\nContent-Type: application/json\r\nContent-Length: {json.Length}\r\nConnection: close\r\n\r\n"; await s.WriteAsync(Encoding.ASCII.GetBytes(head).Concat(json).ToArray(), _stop.Token).ConfigureAwait(false); }
}
