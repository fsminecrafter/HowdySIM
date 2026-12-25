using HowdySim.Sim;
using Brutal.ImGuiApi;
using System.Numerics;

namespace HowdySim.Game;

/// <summary>The counter where the mail is handed out, the key that talks to the next town, and the board by the door.</summary>
public sealed partial class App
{
    int _postTab, _penTo = -1, _tone, _wireTo = -1, _wireFriend = -1, _letter; long _penCents; G _askG = G.Bread; int _goalFavor = -1; List<Posting> _slips = new(); float _slipT;
    static readonly long[] Sums = [0, 100, 300, 500, 1000, 2500, 5000]; static readonly G[] Asked = [G.Bread, G.Meat, G.Whiskey, G.Coal, G.Plank, G.Brick, G.Iron, G.Leather, G.Cloth, G.Tools, G.Ammo, G.Gold];
    static readonly (string name, string tip)[] Tones = [("Friendly", "How are you, and all is well here."), ("With news", "What has happened in your part of the country."), ("Warmly", "They mean something to you, and it shows."), ("A threat", "They will not sleep well. They will not forget it either.")];

    void PostPage()
    {
        var b = W.B(_pageId); if (b == null || !W.IsPost(b) || W.Player.In != b.Id) { Page = Leaf.None; return; } var t = W.T(b.Town); if (!Ink.Open("post", 900, 760, "United States Mail")) Page = Leaf.None; Ink.Centre($"{t.Name}, at {W.NameOf(b)}. {(W.OnWire(t) ? "Letters, parcels and telegrams." : "Letters and parcels. The nearest telegraph is in " + (W.HubOf(t)?.Name ?? "another country") + ".")}", Ink.Italic, 17, Ink.Faded); Ink.Gap(4);
        var mine = W.Letters(b).Count; Ink.Tabs([mine > 0 ? $"Your mail ({mine})" : "Your mail", "Write a letter", "Find partners", "Telegraph", "Coaches"], ref _postTab); Ink.Gap(6); switch (_postTab) { case 0: MailLeaf(b, mine); break; case 1: PenLeaf(b); break; case 2: WordLeaf(b, t); break; case 3: WireLeaf(b, t); break; default: RoadLeaf(b, t); break; } Ink.Close();
    }
    void MailLeaf(Building b, int mine)
    {
        if (mine == 0) Ink.Say("There is nothing for you today.", Ink.Italic, 18, Ink.Faded); else if (Ink.Button(mine == 1 ? "Take your letter" : $"Take your {mine} letters", 220, true, true)) { Try(W.By.CollectMail()); _letter = 0; } Ink.Gap(4); Ink.Hair(); var l = W.Me.Letters; if (l.Count == 0) { Ink.Say("Letters you have read are kept here.", Ink.Italic, 17, Ink.Faded); return; }
        _letter = Math.Clamp(_letter, 0, l.Count - 1); Ink.Pane("kept", 250, -1, () => { for (var i = 0; i < l.Count; i++) { var cut = l[i].IndexOf('\n'); var head = cut < 0 ? l[i] : l[i][..cut]; if (Ink.Row(head, "", true, i == _letter, size: 16)) _letter = i; } }); Ink.Beside(22); Ink.Pane("open", -1, -1, () => { var s = l[Math.Min(_letter, l.Count - 1)]; var cut = s.IndexOf('\n'); Ink.Say(cut < 0 ? "" : s[..cut], Ink.Italic, 17, Ink.Faded); Ink.Gap(8); Ink.Say(cut < 0 ? s : s[(cut + 1)..], Ink.Hand, 24); });
    }
    void Sum(ref long c, long most) { for (var i = 0; i < Sums.Length; i++) { if (i > 0) Ink.Beside(6); if (Ink.Button(Sums[i] == 0 ? "None" : Goods.Money(Sums[i]), 88, Sums[i] <= most, c == Sums[i], size: 15)) c = Sums[i]; } if (c > most) c = 0; }
    /// <summary>The people one knows, to pick somebody from.</summary>
    void Faces(string id, List<Person> l, ref int at, float w, float h)
    {
        var pick = at; Ink.Pane(id, w, h, () => { foreach (var q in l) { var r = q.With(W.You); if (Ink.Row(q.Name, W.T(q.Town)?.Name ?? "", true, q.Id == pick, size: 17, note: r.Like > 0.5f ? "a good friend" : r.Like > 0.15f ? "thinks well of you" : r.Like < -0.4f ? "cannot stand you" : r.Like < -0.1f ? "does not care for you" : null)) pick = q.Id; } }); at = pick;
    }
    void PenLeaf(Building b)
    {
        var l = W.Friends(); if (l.Count == 0) { Ink.Say("You know nobody to write to yet. Talk to people first, and remember their names.", Ink.Italic, 18, Ink.Faded); return; } if (!l.Exists(q => q.Id == _penTo)) _penTo = l[0].Id; Ink.Label("To whom"); Faces("friends", l, ref _penTo, -1, 260); Ink.Gap(6); var q = W.P(_penTo); Ink.Label("How it is meant"); for (var i = 0; i < 4; i++) { if (i > 0) Ink.Beside(8); if (Ink.Button(Tones[i].name, 170, true, _tone == i, Tones[i].tip, 16)) _tone = i; } Ink.Say(Tones[_tone].tip, Ink.Italic, 16, Ink.Faded); Ink.Gap(4);
        Ink.Label("Money in the envelope"); Sum(ref _penCents, W.Player.Money - World.Postage); Ink.Say(_penCents > 0 ? "A coach can be robbed, and then it is gone." : "Nothing but the letter.", Ink.Italic, 16, Ink.Faded); Ink.Rule(); var c = World.Postage + _penCents; if (Ink.Button($"Post it to {q.First}, {Goods.Money(c)}", 330, W.Player.Money >= c, true)) Try(W.By.WriteTo(_penTo, _tone, _penCents), () => _penCents = 0);
    }
    readonly ImInputString _wantLine = new(300), _placeLine = new(300); int _wordPick, _wordOf = -1, _wordSeen = -1; bool _wordNew;
    static readonly string[] Wishes = ["I need people that will rob banks with me and be loyal.", "Looking for people who can shoot and keep their mouths shut.", "Work for steady hands. Good money, no questions."];
    static string HowFar(Taker k) => k.State switch { "sent" => "has not answered", "silent" => "no answer", "offered" => k.Told ? "an answer is here" : "has not answered", "read" => "waits for a place", "asked" => "your letter is on its way", "coming" => k.Letter >= 0 ? "has not answered yet" : "will be there", "late" => k.Letter >= 0 ? "has not answered yet" : "could not make it", "joined" => "rides with you", _ => "went their own way" };
    /// <summary>Putting the word out for people who do not ask questions, and telling those who answer where to come.</summary>
    void WordLeaf(Building b, Town t)
    {
        var all = W.MyFeelers(); var f = all.Find(q => q.Id == _wordOf) ?? all.FirstOrDefault(); if (f != null && f.Id != _wordSeen) { _wordSeen = f.Id; _wordPick = 0; _wordNew = false; } if (f == null || _wordNew)
        {
            Ink.Say("The clerk knows who asks for letters without a name on them. For a dollar he passes yours on, and forgets who wrote it.", Ink.Italic, 18, Ink.Faded); Ink.Gap(6); Ink.Label("What are you looking for?"); var go = Ink.Field("want", _wantLine, -1, "Write it in your own words", enter: true); Ink.Gap(4); foreach (var s in Wishes) if (Ink.Row(s, "", true, size: 16)) _wantLine.SetValue(s.AsSpan()); Ink.Rule();
            if (Ink.Button($"Send word, about {Goods.Money(W.WordPrice(b))}", 260, !_wantLine.IsEmpty, true) || go && !_wantLine.IsEmpty) Try(W.By.PutWord(_wantLine.ToString()), () => { _wantLine.Clear(); _wordNew = false; _wordOf = -1; }); if (f != null) { Ink.Beside(10); if (Ink.Button("Back", 110)) _wordNew = false; } return;
        }
        Ink.Say($"\"{f.Text}\"", Ink.Hand, 23); var mine = W.Letters(b).Count; if (mine > 0) { if (Ink.Button(mine == 1 ? "Take your letter" : $"Take your {mine} letters", 220, true, true)) { Try(W.By.CollectMail()); _letter = 0; } }
        var heard = f.Takers.Where(k => k.Wrote.Length > 0).ToList(); var open = f.Takers.Count(k => k.State is "sent" or "offered"); if (heard.Count == 0) { Ink.Gap(6); Ink.Say(mine > 0 ? "Somebody has answered." : open > 0 ? $"{f.Takers.Count} letters went out on {Cal.Weekday(f.Day)}. Answers take a day or so, and longer from another town. They come to {W.T(f.Town)?.Name}." : "Nobody wants any part of it. Try again in other words, or in another town.", Ink.Body, 18); Ink.Gap(8); if (Ink.Button("Write something else", 220, W.Day - f.Day >= 2, size: 16)) _wordNew = true; return; }
        Ink.Label($"Who has answered{(open > 0 ? $", and {open} may still" : "")}"); Ink.Pane("takers", -1, 330, () =>
        {
            foreach (var k in heard) if (W.P(k.Who) is { } q) { var i = f.Takers.IndexOf(k); var can = k.State is "read" || k.State == "late" && k.Letter < 0; var on = can && (_wordPick >> i & 1) != 0; if (Ink.Row($"{(on ? "To " : "")}{q.Name}, {q.Age(W.Day)}, {Specs.TradeName(q.Calling)}", HowFar(k), can, on, size: 18, tip: can ? on ? "Do not write to them" : "Write to them" : null)) _wordPick ^= 1 << i; Ink.Say(k.State is "read" ? k.Wrote : k.Last, Ink.Hand, 22, Ink.Black); Ink.Gap(8); }
        });
        var some = heard.Where(k => k.State is "read" || k.State == "late" && k.Letter < 0).ToList(); if (some.Count > 0)
        {
            Ink.Label("Where should they come?"); Ink.Field("place", _placeLine, -1, "Nice, let's meet at ..."); foreach (var x in W.Buildings.Where(x => x.Town == t.Id && x.Done && x.Kind is BKind.Saloon or BKind.Hotel && x.Biz is { Closed: false } && x.Town == t.Id).Take(3).Select((x, i) => (x, i))) { if (x.i > 0) Ink.Beside(8); if (Ink.Button(x.x.Biz.Name, 250, true, size: 15)) _placeLine.SetValue($"Nice, let's meet at {x.x.Biz.Name} in {t.Name} tomorrow at 8 pm.".AsSpan()); }
            var (at, when, no) = _placeLine.IsEmpty ? (null, 0, "Name a house and a town, and a day and an hour if you like.") : W.PlaceIn(_placeLine.ToString(), t.Id); Ink.Say(no ?? $"{W.NameOf(at)} in {W.T(at.Town)?.Name}, {W.WhenIs(when)}.", Ink.Italic, 17, no == null ? Ink.Green : Ink.Faded); var pick = _wordPick == 0 ? 0 : some.Count(k => (_wordPick >> f.Takers.IndexOf(k) & 1) != 0);
            if (Ink.Button(pick == 0 ? "Choose who to write to" : $"Write to {(pick == 1 ? "them" : pick == 2 ? "both" : $"all {pick}")}, {Goods.Money(pick * World.Postage)}", 260, no == null && pick > 0, true)) Try(W.By.CallTo(f.Id, _wordPick, _placeLine.ToString()), () => { _wordPick = 0; _placeLine.Clear(); }); Ink.Beside(10);
        }
        if (Ink.Button("Put out new word", 200, W.Day - f.Day >= 2, size: 16)) _wordNew = true;
    }
    void WireLeaf(Building b, Town t)
    {
        if (!W.OnWire(t)) { Ink.Say($"No wire comes to {t.Name}.{(W.HubOf(t) is { } hub ? $" From {hub.Name} you can reach every town along the railroad." : "")}", Ink.Italic, 18, Ink.Faded); return; } var l = W.Towns.Where(o => o != t && W.OnWire(o)).ToList(); if (l.Count == 0) { Ink.Say("There is nobody at the other end yet.", Ink.Italic, 18, Ink.Faded); return; } if (!l.Exists(o => o.Id == _wireTo)) _wireTo = l[0].Id;
        Ink.Label("To which town"); Ink.Pane("ends", -1, 150, () => { foreach (var o in l) if (Ink.Row(o.Name, W.Linked(t, o) ? "the line is open" : "the line is dead", true, o.Id == _wireTo, W.Linked(t, o) ? Ink.Black : Ink.Red, size: 17)) _wireTo = o.Id; }); var to = W.T(_wireTo); var open = W.Linked(t, to); if (!open) Ink.Say("The wire is down somewhere between here and there. Somebody has to climb a pole.", Ink.Italic, 17, Ink.Red); Ink.Gap(4);
        Ink.Label($"Ask what something costs in {to.Name}"); for (var i = 0; i < Asked.Length; i++) { if (i % 6 != 0) Ink.Beside(6); if (Ink.Button(Goods.Name(Asked[i]), 128, true, _askG == Asked[i], size: 15)) _askG = Asked[i]; } Ink.Gap(2); if (Ink.Button($"Ask for the price of {Goods.Name(_askG).ToLowerInvariant()}, {Goods.Money(World.CablePrice)}", 380, open && W.Player.Money >= World.CablePrice, true)) Try(W.By.CableTo(_wireTo, 0, (int)_askG, 0)); Ink.Hair();
        var there = W.Friends().Where(q => q.Town == to.Id).ToList(); Ink.Label($"To somebody in {to.Name}"); if (there.Count == 0) { Ink.Say("You know nobody there.", Ink.Italic, 17, Ink.Faded); return; } if (!there.Exists(q => q.Id == _wireFriend)) _wireFriend = there[0].Id; Faces("there", there, ref _wireFriend, -1, 96); Ink.Gap(4); Sum(ref _penCents, W.Player.Money - World.CablePrice); Ink.Gap(4);
        var name = W.P(_wireFriend).First; if (Ink.Button(_penCents > 0 ? $"Wire {Goods.Money(_penCents)} to {name}" : $"Send {name} a greeting", 300, open && W.Player.Money >= World.CablePrice + _penCents, true)) Try(W.By.CableTo(_wireTo, _penCents > 0 ? 2 : 1, _wireFriend, _penCents)); Ink.Beside(12); Ink.Say($"The telegram itself is {Goods.Money(World.CablePrice)}.", Ink.Italic, 16, Ink.Faded);
    }
    void RoadLeaf(Building b, Town t)
    {
        Ink.Label("Stagecoaches"); var l = W.Timetable(t); if (l.Count == 0) Ink.Say(W.OnWire(t) ? "No stagecoach stops here. There is the train." : "No stagecoach comes here yet.", Ink.Italic, 18, Ink.Faded); else foreach (var s in l) Ink.Say(s, Ink.Body, 18); if (l.Count > 0) Ink.Say("They stop in the street by the depot or the store. Be there a little early.", Ink.Italic, 16, Ink.Faded); Ink.Gap(8); Ink.Rule();
        Ink.Label("The mail bag"); var held = W.BagSize(); if (held > 0) { var to = W.T(W.Me.BagFor); Ink.Say(to == null ? $"You have {held} {(held == 1 ? "letter" : "letters")} that somebody is missing." : to == t ? $"You have the bag for {to.Name}, {held} {(held == 1 ? "letter" : "letters")}." : $"You carry the bag for {to.Name}. It has to be handed in there.", Ink.Body, 18); if (Ink.Button(to == t ? $"Hand it in, {Goods.Money(W.Me.BagPay)}" : "Give it back", 220, true, to == t)) Try(W.By.HandInBag()); return; }
        var any = false; foreach (var o in W.Towns) if (o != t && W.Outbound(b, o) is var n and > 0) { any = true; if (Ink.Row($"{n} {(n == 1 ? "letter" : "letters")} for {o.Name}", $"take the bag, {Goods.Money(W.BagPay(t, o))}", true)) Try(W.By.TakeBag(o.Id)); } if (!any) Ink.Say("Everything that goes by road is on its way.", Ink.Italic, 18, Ink.Faded);
    }

    // ------------------------------------------------------------------ the board by the door

    static string KindOf(Want k) => k switch { Want.Load => "FREIGHT", Want.Bag => "MAIL", Want.Guard => "GUARD WANTED", Want.Wire => "LINEMAN WANTED", Want.Missing => "MISSING", Want.Escort => "COMPANY WANTED", Want.Wages => "WAGES OWED", _ => "SITUATION VACANT" };
    void JobsPage()
    {
        var b = W.B(_pageId); if (b == null || W.Player.In != b.Id) { Page = Leaf.None; return; } _slipT -= Dt; if (_slipT <= 0) { _slips = W.Notices(b); _slips = _slips.OrderBy(n => n.Kind switch { Want.Missing => 0, Want.Escort => 1, Want.Wages => 2, Want.Wire => 3, Want.Guard => 4, Want.Bag => 5, Want.Load => 6, _ => 7 }).ToList(); _slipT = 0.5f; } if (!Ink.Open("jobs", 1010, 800, $"Notices in {W.T(b.Town)?.Name}")) Page = Leaf.None;
        Ink.Centre("What people here need done. Everything on the board is so.", Ink.Italic, 17, Ink.Faded); var mine = W.MyFavors(); if (mine.Count > 0) { Ink.Gap(4); Ink.Label("What you have promised"); foreach (var f in mine) { var n = W.Slip(f); if (Ink.Row(n.Title, "show me the way", true, size: 17, note: n.Text)) { Follow(f); Page = Leaf.None; } } } Ink.Rule(); if (_slips.Count == 0) { Ink.Gap(20); Ink.Centre("Nobody needs anything. That will not last.", Ink.Italic, 20, Ink.Faded); }
        Ink.Pane("slips", -1, -1, () =>
        {
            for (var i = 0; i < _slips.Count; i++) { var n = _slips[i]; if (i % 3 != 0) Ink.Beside(10); if (Ink.Card(302, 158, !n.Taken, (d, x, y, s, hot) => SlipCard(d, n, x, y, s, hot, i), n.Taken, n.Taken ? "You have this one" : n.Kind is Want.Guard or Want.Wire or Want.Hand ? "Show me the way" : "Take it")) TakeSlip(n); }
        });
        Ink.Close();
    }
    static void SlipCard(ImDrawListPtr d, Posting n, float x, float y, float s, bool hot, int i)
    {
        s /= 302; float w = 302 * s, h = 158 * s; d.AddRectFilled(Ink.F(x, y), Ink.F(x + w, y + h), Ink.C(hot ? 0xFBF3DCu : 0xF3E8CCu, 0.9f)); d.AddRect(Ink.F(x, y), Ink.F(x + w, y + h), Ink.C(Ink.Black, hot ? 0.9f : 0.45f), 0, default, 1.4f * s); d.AddCircleFilled(Ink.F(x + w / 2 + (i * 37 % 60 - 30) * s, y + 8 * s), 3.4f * s, Ink.C(Ink.Black, 0.75f), 10);
        var at = y + 16 * s; d.AddText(Ink.Bold, 13 * s, Ink.F(x + 14 * s, at), Ink.C(n.Kind is Want.Missing or Want.Wages or Want.Escort ? Ink.Red : Ink.Faded), KindOf(n.Kind)); at += 18 * s; foreach (var l in Ink.Lines(n.Title, Ink.Bold, 18, w - 28 * s).Take(2)) { d.AddText(Ink.Bold, 18 * s, Ink.F(x + 14 * s, at), Ink.C(Ink.Black), l); at += 21 * s; } at += 2 * s; foreach (var l in Ink.Lines(n.Text, Ink.Body, 15.5f, w - 28 * s).Take(3)) { d.AddText(Ink.Body, 15.5f * s, Ink.F(x + 14 * s, at), Ink.C(Ink.Black, 0.85f), l); at += 18 * s; }
        var pay = Goods.Money(n.Pay) + (n.Kind == Want.Hand ? " a day" : ""); d.AddText(Ink.Head, 22 * s, Ink.F(x + 14 * s, y + h - 32 * s), Ink.C(Ink.Black), pay); if (n.Taken) d.AddText(Ink.Italic, 16 * s, Ink.F(x + w - 74 * s, y + h - 28 * s), Ink.C(Ink.Red), "yours"u8);
    }
    void TakeSlip(Posting n)
    {
        if (n.Kind is Want.Guard or Want.Wire or Want.Hand) { _goalFavor = -1; _goal = new(n.X, n.Y); _goalName = n.Title; Page = Leaf.None; return; } W.By.Accept(n.Kind, n.Id).Then(said => { if (said != null) Say(said, 7); _slipT = 0; if (n.Kind is Want.Missing or Want.Escort or Want.Wages && W.FavorBy(n.Id) is { } f && f.By == W.You) Follow(f); });
    }
    void Follow(Favor f) { _goalFavor = f.Id; var n = W.Slip(f); _goal = new(n.X, n.Y); _goalName = n.Title; }
    /// <summary>The mark moves with whoever it is about, and goes when the thing is done.</summary>
    void FavorGoal() { if (_goalFavor < 0) return; if (W.FavorBy(_goalFavor) is { Done: false } f && f.By == W.You) Follow(f); else { _goalFavor = -1; _goal = null; _goalName = null; } }
}
