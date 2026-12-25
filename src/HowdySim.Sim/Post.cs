using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

public enum Mailed : byte { Kin, Notice, Player, Reply, Cable, Word }

/// <summary>A letter. It lies in an office, or in a bag on a train, on a wagon or over somebody's shoulder, and what is in it is really in it.</summary>
public sealed class Letter
{
    public int Id, From = -1, To = -1, FromTown = -1, ToTown = -1, At = -1, Train = -1, Cart = -1, Hand = -1, About = -1, Day, Tone; public int Via = -1; /* the town the wagon that has it is bound for */ public Mailed Kind; public bool Mask, There; public long Cents; public double Since, Due; public string Text = "";
}

/// <summary>
/// The post. Whoever has kin or friends in another town writes to them now and then. A letter goes to the office, waits for
/// the next train, stagecoach or wagon that goes its way, and lies at the other end until it is called for. Nothing arrives that
/// was not carried there. Where nobody drives, the office hires somebody to walk.
/// </summary>
public sealed partial class World
{
    public List<Letter> Mail = new(); public int NextLetter; HashSet<int> _awaited = new(); public List<Letter> Abroad = new(); /* gone East, and what will come back of them */ public const int East = -2; public const long Postage = 2, CablePrice = 25; const int MailMost = 600;

    /// <summary>Where a town's letters go in and out: the depot, or else the store.</summary>
    public Building PostOf(Town t)
    {
        if (t == null) return null; if (WireStop(t) is >= 0 and var i && B(StopB[i]) is { } st && Open(st)) return st;
        foreach (var k in new[] { BKind.Store, BKind.Hotel, BKind.Saloon, BKind.Bakery, BKind.TownHall }) if (Find(t.Id, k) is { Done: true, Ruined: false } b && (b.Biz == null || !b.Biz.Closed)) return b; return null;
    }
    public bool IsPost(Building b) => b != null && PostOf(T(b.Town)) == b;
    /// <summary>The town on the railroad through which a place gets its mail.</summary>
    public Town HubOf(Town t) { if (t == null || OnWire(t)) return t; Town best = null; var bd = float.MaxValue; foreach (var o in Towns) if (o != t && OnWire(o) && Local(new(o.CX, o.CY), new(t.CX, t.CY)) && Vector2.Distance(new(o.CX, o.CY), new(t.CX, t.CY)) is var d && d < bd) { bd = d; best = o; } return best; }
    /// <summary>Which town a letter goes to next, and whether the train takes it there.</summary>
    public (Town next, bool rail) Hop(Town at, Town to)
    {
        if (at == null || to == null || at == to) return (to, false); bool a = OnWire(at), b = OnWire(to); if (a && b) return (to, true); if (a) { var hub = HubOf(to); return hub == null || hub == at ? (to, false) : (hub, true); }
        var mine = HubOf(at); if (mine == null || mine == to) return (to, false); float D(Town p, Town q) => Vector2.Distance(new(p.CX, p.CY), new(q.CX, q.CY)); return !b && D(at, to) < D(at, mine) * 1.2f && Local(new(at.CX, at.CY), new(to.CX, to.CY)) ? (to, false) : (mine, false);
    }

    /// <summary>The same for a letter. What goes to the old country or back East goes to any train there is.</summary>
    (Town next, bool rail) Hop(Town at, Letter l) => l.ToTown != East ? Hop(at, T(l.ToTown)) : OnWire(at) ? (null, true) : (HubOf(at), false);

    /// <summary>Puts a letter into the office of the town it is written in. The stamp is paid for, and so is what is enclosed.</summary>
    public Letter Send(Person from, int to, int toTown, Mailed kind, string text, long cents = 0, int tone = 0)
    {
        var t = from.IsPlayer ? NearestTown(from.X, from.Y, out _) : T(from.Town); if (PostOf(t) is not { } office || toTown < 0 && toTown != East || cents < 0 || from.Money < cents + Postage || Mail.Count >= MailMost) return null; from.Money -= cents + Postage; if (office.Biz != null) Earn(office, Postage); else t.Treasury += Postage;
        var l = new Letter { Id = NextLetter++, From = from.Id, To = to, FromTown = t.Id, ToTown = toTown, At = office.Id, Day = Day, Kind = kind, Text = text ?? "", Cents = cents, Since = Time, Tone = tone }; Mail.Add(l); if (t.Id == toTown) l.There = true; return l;
    }
    /// <summary>The sheriff writes to the next one, where the wire does not reach.</summary>
    void WriteNotice(Warrant w, Town from, Town to)
    {
        if (PostOf(from) is not { } office || Mail.Exists(l => l.Kind == Mailed.Notice && l.About == w.Who && l.Mask == w.Mask && l.ToTown == to.Id)) return; if (w.Sent.TryGetValue(to.Id, out var last) && Time - last < 1440 * 4) return; w.Sent[to.Id] = Time;
        Mail.Add(new Letter { Id = NextLetter++, FromTown = from.Id, ToTown = to.Id, At = office.Id, Day = Day, Kind = Mailed.Notice, About = w.Who, Mask = w.Mask, Since = Time, Text = $"To the sheriff of {to.Name}. Wanted for {w.For} in {from.Name}: {(w.Mask ? "a masked stranger" : P(w.Who)?.Name)}. {Goods.Money(w.Amount)} for the taking." });
    }
    /// <summary>The law of one town tells the others: down the wire where there is one, and else by letter. True when all of them know.</summary>
    bool Notify(Warrant w)
    {
        var from = T(w.Town); var wide = w.Amount >= 50000 || Counties.Count < 2; List<Town> now = [], later = []; /* the next county only takes the trouble for real money */
        foreach (var t in Towns) if (!w.Posted.Contains(t.Id) && (wide || t.County == from?.County)) (t.Id == w.Town || w.Posted.Exists(q => Linked(T(q), t)) || Linked(from, t) ? now : later).Add(t); foreach (var t in now) w.Posted.Add(t.Id);
        if (now.Count > 0 && Ours(w.Who)) using (As(w.Who)) Toast($"Word of {(w.Mask ? "the masked stranger" : "you")} has gone down the wire from {from?.Name}. The notice is up {(later.Count > 0 ? $"in {(now.Count == 1 ? now[0].Name : $"{now.Count} towns")}, and the rest will have it by mail" : wide ? "everywhere" : $"all over {CountyName(from)}")}.");
        else if (later.Count > 0 && w.Sent.Count == 0 && Ours(w.Who)) using (As(w.Who)) Toast(OnWire(from) ? $"The wire out of {from.Name} is dead. Word of {(w.Mask ? "the masked stranger" : "you")} has to go out with the mail." : $"Word of {(w.Mask ? "the masked stranger" : "you")} goes out from {from?.Name} with the mail.");
        foreach (var t in later) { var by = from; var bd = float.MaxValue; foreach (var q in w.Posted) if (T(q) is { } o && Vector2.Distance(new(o.CX, o.CY), new(t.CX, t.CY)) is var d && d < bd) { bd = d; by = o; } WriteNotice(w, by, t); } return later.Count == 0;
    }

    // ------------------------------------------------------------------ on the way

    void Lie(Letter l, Building office) { l.Hand = l.Train = l.Cart = -1; l.At = office.Id; l.Since = Time; }
    /// <summary>A letter has come to an office. If it is the right one it lies there until it is called for.</summary>
    void Arrive(Letter l, Building office)
    {
        Lie(l, office); if (office.Town != l.ToTown) return; l.There = true;
        if (l.Kind == Mailed.Notice) { Mail.Remove(l); foreach (var w in Warrants) if (w.Who == l.About && w.Mask == l.Mask && !w.Posted.Contains(l.ToTown)) { w.Posted.Add(l.ToTown); if (Ours(w.Who)) using (As(w.Who)) Toast($"The mail has brought a notice about {(w.Mask ? "the masked stranger" : "you")} to {T(l.ToTown)?.Name}."); } return; }
        if (l.Kind != Mailed.Word) Tidings(l); // those are thought over first
    }
    void Tidings(Letter l) { if (Ours(l.To) && P(l.To) is { Alive: true } me && NearestTown(me.X, me.Y, out var d)?.Id == l.ToTown && d < 500) using (As(l.To)) Toast(l.Kind == Mailed.Cable ? $"A boy from the depot has been looking for you: there is a telegram." : $"There is a letter for you at {NameOf(B(l.At))}."); }
    int Bags(Func<Letter, bool> which, Action<Letter> then) { var n = 0; foreach (var l in Mail.ToList()) if (which(l)) { then(l); n++; } return n; }
    /// <summary>Letters that lie in this office and have to go to that town next, by road.</summary>
    public int Outbound(Building office, Town to) { var n = 0; var at = T(office.Town); foreach (var l in Mail) if (l.At == office.Id && !l.There && Hop(at, l) is { rail: false } h && h.next == to) n++; return n; }
    void ByRoad(Building office, Town to, Action<Letter> then) { var at = T(office.Town); Bags(l => l.At == office.Id && !l.There && Hop(at, l) is { rail: false } h && h.next == to, l => { l.At = -1; then(l); }); }

    void TrainMail(Train t, Building st)
    {
        var no = -1; for (var i = 0; i < TrainN; i++) if (TrainNo(i) == t) no = i; if (no < 0) return; var town = T(st.Town); var here = StopB.IndexOf(st.Id);
        Bags(l => l.Train == no && (l.ToTown == st.Town || Hop(town, l) is { rail: false }), l => Arrive(l, st));
        Bags(l => l.At == st.Id && !l.There && l.ToTown == East && OnWire(town), l => { l.At = -1; l.Train = no; }); Bags(l => l.At == st.Id && !l.There && Hop(town, l) is { rail: true, next: not null } h && StopB.FindIndex(b => B(b).Town == h.next.Id) is >= 0 and var k && (k - here) * t.Dir > 0, l => { l.At = -1; l.Train = no; });
    }
    /// <summary>A train has left the territory. What it had for the East is there in a few days, and somebody there sits down and answers.</summary>
    void MailOut(Train t) { for (var i = 0; i < TrainN; i++) if (TrainNo(i) == t) Bags(l => l.Train == i && l.ToTown == East, l => { Mail.Remove(l); Ledger.MoneyOut += l.Cents; l.Cents = 0; l.Text = ""; l.Train = -1; if (P(l.From) is { Alive: true, IsPlayer: false } && R.Chance(0.7f) && Abroad.Count < 200) { l.Due = Time + R.F(3, 9) * 1440; Abroad.Add(l); } }); }
    void MailIn(Train t)
    {
        for (var i = 0; i < TrainN; i++) if (TrainNo(i) == t) foreach (var o in Abroad.Where(l => l.Due <= Time).ToList()) { Abroad.Remove(o); if (P(o.From) is not { Alive: true } p || Mail.Count >= MailMost) continue; var cents = R.Chance(0.15f) ? R.I(2, 13) * 100L : 0; Ledger.MoneyIn += cents; Mail.Add(new Letter { Id = NextLetter++, To = p.Id, FromTown = East, ToTown = p.Town, Train = i, Day = Day, Since = Time, Kind = Mailed.Reply, Cents = cents, Text = FromHome(p, cents) }); }
    }
    string FromHome(Person p, long cents) => $"Dear {p.First}. {R.Pick(new[] { "We had yours and read it aloud at the table.", "Your letter came, and Mother has kept it by her.", "We were glad to know you are alive." })} {R.Pick(new[] { "The winter was hard here and your uncle has sold the lower field.", "Your sister is married, to the miller's boy.", "They have closed the works, and half the street is out of a place.", "The old dog died in the spring.", "Father says you should come home. He says it every Sunday.", "Nothing changes here. You would know every stone." })}{(cents > 0 ? $" There is {Goods.Money(cents)} with this. Do not send it back." : "")} Your own people.";

    /// <summary>A freight driver takes along what goes his way. He is not asked, and not paid.</summary>
    void WagonMail(Vehicle v, Building at, bool loading, Building to)
    {
        if (Mail.Count == 0 || at == null) return; var t = T(at.Town); if (PostOf(t) is not { } office || Vector2.Distance(office.Center, at.Center) > 260) return;
        if (!loading) Bags(l => l.Cart == v.Id && l.Via == t.Id, l => Arrive(l, office)); else if (to != null && to.Town != at.Town && T(to.Town) is { } far && PostOf(far) is { } end && Vector2.Distance(end.Center, to.Center) < 260) ByRoad(office, far, l => { l.Cart = v.Id; l.Via = far.Id; });
    }

    /// <summary>What a town pays for carrying a bag of letters so far.</summary>
    public long BagPay(Town a, Town b) => 60 + (long)(Vector2.Distance(new(a.CX, a.CY), new(b.CX, b.CY)) / 14);
    void HourPost(int hour)
    {
        HourWord(); _awaited.Clear(); for (var i = Mail.Count - 1; i >= 0; i--)
        {
            var l = Mail[i];
            // a bag whose carrier is dead, or whose wagon is gone, is brought in by whoever finds it, a day later
            var lost = l.Hand >= 0 ? P(l.Hand) is not { Alive: true } : l.Cart >= 0 ? l.Cart >= Vehicles.Count || Vehicles[l.Cart].Gone || Vehicles[l.Cart].Driver < 0 && Time - l.Since > 2880 : l.At >= 0 ? B(l.At) is not { Ruined: false } : l.Train < 0;
            if (lost) { if (Time - l.Since < 1440 && l.At < 0) continue; var c = P(l.Hand) is { } h ? h.Pos : l.Cart >= 0 && l.Cart < Vehicles.Count ? new Vector2(Vehicles[l.Cart].X, Vehicles[l.Cart].Y) : B(l.At)?.Center ?? default; if (PostOf(NearestTown(c.X, c.Y, out _)) is { } o) { if (o.Town == l.ToTown) Arrive(l, o); else Lie(l, o); } else if (Time - l.Since > 1440 * 12) Dead(l); continue; }
            if (!l.There && Day - l.Day > 36) { Dead(l); continue; }
            if (l.There)
            {
                var to = P(l.To); if (to is { Alive: true }) { if (Ours(l.To)) continue; if (to.Town != l.ToTown && l.Kind != Mailed.Cable) { l.ToTown = to.Town; l.There = false; l.Since = Time; continue; } if (Time >= l.Due) { _awaited.Add(l.To); if (P(to.Spouse) is { Alive: true, IsPlayer: false } mate && mate.Town == to.Town) _awaited.Add(mate.Id); } if (Time - l.Since < 1440 * 14) continue; }
                if (P(l.From) is { Alive: true } back && l.Kind != Mailed.Reply && to is not { Alive: true }) { l.To = l.From; l.From = to?.Id ?? -1; l.FromTown = l.ToTown; l.ToTown = back.IsPlayer ? l.FromTown : back.Town; l.Kind = Mailed.Reply; l.Text = $"Returned. {to?.Name ?? "Nobody of that name"} is dead."; l.There = l.ToTown == B(l.At).Town; l.Since = Time; continue; } Dead(l);
            }
        }
        if (hour is < 7 or > 15) return; foreach (var t in Towns)
        {
            if (PostOf(t) is not { } office) continue; Town to = null; var old = 0.0; var n = 0; foreach (var l in Mail) if (l.At == office.Id && !l.There && Hop(t, l) is { rail: false, next: not null } h) { var age = (Time - l.Since) * (l.Kind == Mailed.Notice ? 5 : 1); if (LineBetween(t, h.next) is { Shut: false }) age -= 2880; if (age > old) { old = age; to = h.next; } n++; }
            if (to == null || old < 1440 || People.Exists(p => p.Alive && p.Plan.Exists(s => s.K == Step.Post && s.C >= 2 && s.B == to.Id)) || !CanWalk(office.DoorOut, PostOf(to)?.DoorOut ?? new(to.CX, to.CY))) continue; if (PostOf(to) is not { } end) continue;
            Person best = null; foreach (var p in People) if (p.Alive && !p.IsPlayer && p.Town == t.Id && p.Job < 0 && p.Gang < 0 && p.Adult(Day) && p.Age(Day) < 55 && p.JailUntil < Time && p.Captor < 0 && p.FoeUntil < Time && p.Health > 60 && p.Food > 0.45f && p.Rest > 0.5f && p.Pose != Pose.Sleep && p.Ticket < 0 && p.Navvy < 0 && (best == null || (p.Horse >= 0 ? 1 : 0) > (best.Horse >= 0 ? 1 : 0) || p.Horse >= 0 == best.Horse >= 0 && p.Money < best.Money)) best = p; if (best == null) continue;
            Do(best, $"carrying the mail to {to.Name}", [In(office.Id, Spot.Customer), new PlanStep(Step.Post) { C = 2, B = to.Id }, .. Packed(best, Vector2.Distance(office.Center, end.Center)), In(end.Id, Spot.Customer), new PlanStep(Step.Post) { C = 3, B = to.Id }]);
        }
    }
    /// <summary>Nobody will ever call for it. The office keeps what was in it.</summary>
    void Dead(Letter l) { Mail.Remove(l); if (l.Cents <= 0) return; if (B(l.At)?.Biz is { } z) z.Till += l.Cents; else if (T(l.FromTown) is { } t) t.Treasury += l.Cents; else Ledger.MoneyOut += l.Cents; l.Cents = 0; }
    /// <summary>A telegram is there as soon as the wire is whole.</summary>
    void TickPost() { if (Mail.Count == 0 || !Due(20, 7)) return; foreach (var l in Mail) if (l.Kind == Mailed.Cable && !l.There && Time >= l.Due && Linked(T(l.FromTown), T(l.ToTown)) && PostOf(T(l.ToTown)) is { } o) { Lie(l, o); l.There = true; Tidings(l); } }

    int PostStep(Person p, PlanStep s)
    {
        var o = B(p.In); if (o == null || !IsPost(o) && s.C < 3) return -1; p.Pose = Pose.Talk; if (s.T < 5) return 0;
        switch (s.C)
        {
            case 0: { if (s.A < 0) { var home = p.Money > 6000 && R.Chance(0.5f) ? Math.Min(800, p.Money / 10) / 25 * 25 : 0; Send(p, -1, East, Mailed.Kin, Penned(p, null, home), home); p.Company = Math.Min(1, p.Company + 0.1f); return 1; } if (P(s.A) is not { Alive: true } to) return 1; var gift = to.IsPlayer || p.Money < 4000 || to.Money > 600 ? 0 : Math.Min(500, p.Money / 12) / 25 * 25; Send(p, to.Id, to.IsPlayer ? s.B : to.Town, to.IsPlayer ? Mailed.Reply : Mailed.Kin, Penned(p, to, gift), gift, 0); return 1; }
            case 1: Bags(l => l.There && l.At == o.Id && Time >= l.Due && (l.To == p.Id || !Ours(l.To) && P(l.To) is { Alive: true } q && q.Town == p.Town && (q.Id == p.Spouse || p.Kids.Contains(q.Id) || q.Id == p.Mother || q.Id == p.Father)), l => { _awaited.Remove(l.To); Read(P(l.To), l); }); _awaited.Remove(p.Id); return 1;
            case 2: { var to = T(s.B); if (to == null) return -1; var n = 0; ByRoad(o, to, l => { l.Hand = p.Id; l.Since = Time; n++; }); return n == 0 ? -1 : 1; }
            default: { if (T(s.B) is not { } t || Bags(l => l.Hand == p.Id, l => Arrive(l, o)) == 0) return 1; var pay = BagPay(T(p.Town) ?? t, t); Ledger.MoneyIn += pay; /* the government pays for the star routes */ p.Money += pay; return 1; }
        }
    }
    /// <summary>Somebody reads what they were sent. It warms them, or frightens them, and they may write back there and then.</summary>
    void Read(Person p, Letter l)
    {
        if (l.Kind == Mailed.Word) { ReadWord(p, l); return; } Mail.Remove(l); p.Money += l.Cents; var gift = l.Cents; l.Cents = 0; p.Company = Math.Min(1, p.Company + 0.2f); if (P(l.From) is not { } from) { p.Fun = Math.Min(1, p.Fun + 0.2f); return; } var r = p.With(from.Id);
        if (l.Tone == 3) { r.Like = Math.Max(-1, r.Like - 0.25f); r.Fear = Math.Min(1, r.Fear + 0.3f * (1.2f - p.Brave)); } else { r.Like = Math.Min(1, r.Like + (l.Tone == 2 ? 0.07f : 0.05f) + (gift > 0 ? Math.Min(0.15f, gift / 8000f) : 0)); if (l.Tone == 2 && r.Like > 0.35f) r.Love = Math.Min(1, r.Love + 0.03f); p.Fun = Math.Min(1, p.Fun + 0.12f); }
        if (from.IsPlayer) using (As(from)) Recollect(p, l.Tone == 3 ? Dent.Threat : gift > 0 ? Dent.Gift : Dent.Talk, l.Tone == 3 ? "had a threatening letter from @" : gift > 0 ? $"had a letter from @ with {Goods.Money(gift)} in it" : "had a letter from @", l.Tone == 3 ? -0.3f : gift > 0 ? 0.2f : 0.06f);
        if (l.Kind != Mailed.Reply && from.Alive && p.Money > 20 && R.Chance(from.IsPlayer ? 0.85f : 0.35f)) { var back = l.FromTown; Send(p, from.Id, from.IsPlayer ? back : from.Town, Mailed.Reply, Penned(p, from, 0, l.Tone, gift)); }
    }
    /// <summary>In an idle hour: calls for a letter that has come, or writes to somebody far away.</summary>
    /// <summary>A letter lies there with one's name on it, or with that of husband or wife. That is worth being late for work.</summary>
    bool CallFor(Person p, Town t)
    {
        if (!_awaited.Contains(p.Id) || p.Gang >= 0 || !p.Adult(Day) || Hour is < 7 or > 20.5f || PostOf(t) is not { } o || o.Biz != null && !OpenNow(o) || Vector2.DistanceSquared(p.Pos, o.Center) > 500 * 500) return false;
        _awaited.Remove(p.Id); Do(p, "calling for a letter", In(o.Id, Spot.Customer), new PlanStep(Step.Post) { C = 1 }); return true;
    }
    bool Correspond(Person p, Town t, float h)
    {
        if (h is < 8 or > 18 || p.Gang >= 0 || !p.Adult(Day)) return false; if (CallFor(p, t)) return true;
        if (p.Money < 40 || !R.Chance(0.14f) || Mail.Count > MailMost / 2) return false; Person to = null; var most = 0.3f; void Ask(int id, float k) { if (id >= 0 && P(id) is { Alive: true, IsPlayer: false } q && q.Town != p.Town && q.Gang < 0 && q.Adult(Day) && T(q.Town) != null && k > most) { most = k; to = q; } }
        Ask(p.Spouse, 2); Ask(p.Mother, 1 + R.F()); Ask(p.Father, 1 + R.F()); foreach (var k in p.Kids) Ask(k, 1 + R.F()); if (to == null) foreach (var (id, r) in p.Rels) if (r.Like > most) Ask(id, r.Like); if (Mail.Exists(l => l.From == p.Id && l.To == (to?.Id ?? -1)) || to == null && (Abroad.Exists(l => l.From == p.Id) || !R.Chance(0.5f) || StopB.Count == 0)) return false;
        if (PostOf(t) is not { } office || office.Biz != null && !OpenNow(office)) return false; Do(p, to == null ? "posting a letter home" : $"posting a letter to {to.First}", In(office.Id, Spot.Customer), new PlanStep(Step.Post) { C = 0, A = to?.Id ?? -1 }); return true;
    }

    /// <summary>What stands in it. All of it is so: the trade, the weather, the prices and the news of the place it was written in.</summary>
    string Penned(Person p, Person to, long gift, int tone = -1, long thanks = 0)
    {
        var l = new List<string>(); var kin = to == null ? R.Pick(new[] { "Dear Mother", "Dear Sister", "Dear Brother", "Dear all of you" }) : p.Mother == to.Id ? "Dear Mother" : p.Father == to.Id ? "Dear Father" : p.Spouse == to.Id ? $"My dear {to.First}" : p.Kids.Contains(to.Id) ? $"My dear child" : p.LikeOf(to.Id) > 0.3f ? $"Dear {to.First}" : to.Name; var t = T(p.Town);
        if (tone == 3) l.Add(p.Brave > 0.6f ? "I have your letter. Come and say it to my face." : "I have your letter and I want no trouble. Leave us be."); else if (thanks > 0) l.Add($"The {Goods.Money(thanks)} came safely, and I thank you for it."); else if (tone >= 0) l.Add(R.Pick(new[] { "Yours came with the mail, and I was glad of it.", "I had your letter and have read it twice.", "It was good of you to write." }));
        var o = B(p.Job); l.Add(o?.Biz != null ? o.Biz.Owner == p.Id ? $"{o.Biz.Name} keeps me busy." : $"I have work at {o.Biz.Name}{(p.DaysUnpaid > 2 ? ", though the pay is late" : "")}." : p.DaysJobless > 3 ? "There is no work to be had here." : R.Pick(new[] { "We manage.", "I am well enough.", "The days go by." }));
        if (Events.Count > 0 && Events.TakeLast(120).LastOrDefault(e => e.Town == p.Town && e.Weight >= 0.4f && !e.Masked && e.Who != p.Id && Day - (int)(e.Time / 1440) < 6 && e.Text.Length < 130) is { } news) l.Add(news.Text); else l.Add(Sky.River > 0.4f ? "The river is over the low ground." : TempAt(p.Pos) < 0 ? "It is bitter cold." : TempAt(p.Pos) > 33 ? "The heat is hard on everybody." : Sky.Rain > 0.2f ? "It has rained for days." : R.Pick(new[] { $"{t?.Name} is much as you remember it.", "The nights are quiet." }));
        if (R.Chance(0.3f) && StageNews(p) is { } box) l.Add(box); else if (R.Chance(0.4f)) { var g = R.Pick(new[] { G.Bread, G.Meat, G.Coal, G.Whiskey }); l.Add($"{Goods.Name(g)} costs {Goods.Money(PriceIn(p.Town, g))} here."); } if (gift > 0) l.Add($"I put in {Goods.Money(gift)}."); return $"{kin}. {string.Join(" ", l)} {p.First}.";
    }

    // ------------------------------------------------------------------ the player at the counter

    /// <summary>What is waiting for the player at this office.</summary>
    public List<Letter> Letters(Building o) => Mail.FindAll(l => l.There && l.At == o.Id && l.To == You && Time >= l.Due);
    /// <summary>People the player could write to: whoever they know, the nearest hearts first.</summary>
    public List<Person> Friends() { var l = new List<(float, Person)>(); foreach (var q in People) if (q.Alive && !q.IsPlayer && q.Gang < 0 && q.Rels.TryGetValue(You, out var r) && r.Met > 0 && q.Adult(Day)) l.Add((r.Like, q)); return l.OrderByDescending(x => x.Item1).Take(40).Select(x => x.Item2).ToList(); }
    Building Counter() { var b = B(Player.In); return b != null && IsPost(b) ? b : null; }
    /// <summary>Hands the player what has come for them. The letters are kept, to be read again.</summary>
    public string CollectMail()
    {
        if (Counter() is not { } o) return "You are not at the post office."; var l = Letters(o); if (l.Count == 0) return "There is nothing for you."; long sum = 0; foreach (var q in l) { Mail.Remove(q); sum += q.Cents; Player.Money += q.Cents; q.Cents = 0; if (q.Kind == Mailed.Word) HeardFrom(q); Me.Letters.Insert(0, $"{Cal.Date(q.Day)}, {T(q.FromTown)?.Name ?? "back East"}\n{q.Text}"); }
        while (Me.Letters.Count > 24) Me.Letters.RemoveAt(Me.Letters.Count - 1); if (sum > 0) Toast($"There was {Goods.Money(sum)} in {(l.Count == 1 ? "it" : "them")}."); return null;
    }
    /// <summary>The player writes to somebody. The tone is what counts for them: 0 friendly, 1 with news, 2 warmly, 3 with a threat.</summary>
    public string WriteTo(int id, int tone, long cents)
    {
        if (Counter() is not { } o) return "You are not at the post office."; if (P(id) is not { Alive: true, IsPlayer: false } q || !Friends().Contains(q)) return "You know nobody of that name."; if (tone is < 0 or > 3 || cents is < 0 or > 50000) return "That will not go into an envelope."; if (Player.Money < cents + Postage) return "You have not got that much."; if (Mail.Exists(l => l.From == You && l.To == id)) return $"Your last letter to {q.First} is still on its way.";
        if (Send(Player, id, q.Town, Mailed.Player, "", cents, tone) == null) return "The office takes no more letters today."; Toast(q.Town == o.Town ? $"Your letter waits here for {q.First}." : $"Your letter to {q.First} goes out with the next mail for {T(q.Town)?.Name}."); return null;
    }
    /// <summary>What a dollar's worth of words costs on the wire.</summary>
    public string CableTo(int town, int what, int arg, long cents)
    {
        if (Counter() is not { } o || T(o.Town) is not { } here) return "You are not at the depot."; var to = T(town); if (to == null || to == here || !OnWire(here) || !OnWire(to)) return "There is no wire to that place."; if (Biz(o) && !Staffed(o)) return "There is nobody at the key."; if (cents is < 0 or > 50000) return "The company does not carry that much."; if (Player.Money < CablePrice + cents) return $"A telegram is {Goods.Money(CablePrice)}.";
        if (!Linked(here, to)) return "The operator taps, and listens, and shakes his head. The line is dead."; string text; if (what == 0) { if (arg is < 0 or >= Goods.N) return "Ask about something."; var c = PriceIn(to.Id, (G)arg); text = $"{to.Name}: {Goods.Name((G)arg).ToUpperInvariant()} AT {Goods.Money(c)} STOP"; }
        else { if (P(arg) is not { Alive: true, IsPlayer: false } q || q.Town != to.Id || !Friends().Contains(q)) return "Nobody of that name is known there."; var pay = B(StopB[WireStop(to)]); if (what == 2) { if (cents <= 0) return "Say how much."; if (pay.Biz.Till < cents) return $"The depot in {to.Name} cannot pay out that much today."; pay.Biz.Till -= cents; Player.Money -= cents; Earn(o, cents); q.Money += cents; } var r = q.With(You); r.Like = Math.Min(1, r.Like + 0.03f + (what == 2 ? Math.Min(0.15f, cents / 8000f) : 0)); if (what == 2) Recollect(q, Dent.Gift, $"were wired {Goods.Money(cents)} by @", 0.25f); text = what == 2 ? $"{to.Name}: {Goods.Money(cents)} RECEIVED STOP GOD BLESS YOU STOP {q.First.ToUpperInvariant()}" : r.Like > 0.2f ? $"{to.Name}: GLAD TO HEAR FROM YOU STOP ALL WELL STOP {q.First.ToUpperInvariant()}" : $"{to.Name}: RECEIVED STOP {q.First.ToUpperInvariant()}"; }
        Player.Money -= CablePrice; Earn(o, CablePrice); Mail.Add(new Letter { Id = NextLetter++, To = You, FromTown = to.Id, ToTown = here.Id, At = o.Id, Day = Day, Kind = Mailed.Cable, Since = Time, Due = Time + R.F(25, 90), Text = text }); Toast($"The key rattles. The answer will be here within the hour or two."); return null;
    }
    static bool Biz(Building b) => b.Biz != null;

    /// <summary>How many letters the player carries that are not theirs.</summary>
    public int BagSize() { var n = 0; foreach (var l in Mail) if (l.Hand == You) n++; return n; }
    /// <summary>Takes on the bag for the next town. It is paid for at the other end.</summary>
    public string TakeBag(int town)
    {
        if (Counter() is not { } o || T(town) is not { } to || T(o.Town) is not { } here) return "You are not at the post office."; if (Me.BagFor >= 0) return $"You have the bag for {T(Me.BagFor)?.Name} already."; if (Player.Bounty > 0 && Warrants.Exists(w => w.Who == You && !w.Mask && w.Posted.Contains(o.Town))) return "They do not give the mail to somebody whose face hangs on the wall."; var n = 0; ByRoad(o, to, l => { l.Hand = You; l.Since = Time; n++; });
        if (n == 0) return "There is nothing to carry there just now."; Me.BagFor = town; Me.BagPay = BagPay(here, to); Toast($"{n} {(n == 1 ? "letter" : "letters")} for {to.Name}. {Goods.Money(Me.BagPay)} when you hand the bag in there."); return null;
    }
    public string HandInBag()
    {
        if (Counter() is not { } o) return "You are not at the post office."; var held = Me.BagFor >= 0; var right = Me.BagFor == o.Town; var n = Bags(l => l.Hand == You, l => Arrive(l, o)); if (n == 0) { Me.BagFor = -1; return "You have no letters to hand in."; }
        if (right) { Ledger.MoneyIn += Me.BagPay; Player.Money += Me.BagPay; Toast($"The bag for {T(o.Town)?.Name} is in, and {Goods.Money(Me.BagPay)} is yours."); Me.BagFor = -1; } else if (held) { Toast("They take the bag back. It will go another way."); Me.BagFor = -1; }
        else { var pay = Math.Min(n * 4, Math.Max(0, o.Biz?.Till ?? 0)); if (pay > 0) { o.Biz.Till -= pay; Player.Money += pay; } Me.Suspect = Math.Max(0, Me.Suspect - 0.05f); Toast($"You say you found it by the road. {(pay > 0 ? $"They give you {Goods.Money(pay)} for the trouble." : "They thank you.")}"); } return null;
    }
    /// <summary>Other people's letters, opened by a fire somewhere. What is in them can be used, and what the law wrote never gets there.</summary>
    public string RifleBag()
    {
        var l = Mail.FindAll(q => q.Hand == You); if (l.Count == 0) return "You carry no letters."; long sum = 0; var notes = 0; var tell = new List<string>(); foreach (var q in l) { Mail.Remove(q); sum += q.Cents; q.Cents = 0; if (q.Kind == Mailed.Notice) { notes++; if (Ours(q.About)) tell.Insert(0, q.Text); } else if (q.Text.Contains("strongbox")) tell.Insert(0, q.Text); else tell.Add(q.Text); }
        Player.Money += sum; Me.BagFor = -1; foreach (var s in tell.Take(6)) if (s.Length > 0) Me.Letters.Insert(0, $"Not meant for you\n{s}"); while (Me.Letters.Count > 24) Me.Letters.RemoveAt(Me.Letters.Count - 1); Toast($"{l.Count} {(l.Count == 1 ? "letter" : "letters")} opened{(sum > 0 ? $", with {Goods.Money(sum)} in them" : ", and no money in any")}.{(notes > 0 ? $" {(notes == 1 ? "One was a notice" : $"{notes} were notices")} from the law." : "")}"); return null;
    }
    /// <summary>The bag of a dead rider, of a coach that has been stopped, or out of the express car.</summary>
    int GrabBag(Func<Letter, bool> which) => Bags(which, l => { l.At = l.Train = l.Cart = -1; l.Hand = You; l.Since = Time; });
}
