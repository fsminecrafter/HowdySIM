using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>The price list on every other counter: departments down the left page, the article engraved and described on the right, and a page for what you have to sell.</summary>
public sealed partial class App
{
    static readonly (string Head, G[] Goods)[] Departments =
    [
        ("Provisions", [G.Bread, G.Meat, G.Fish, G.Vegetables, G.Eggs, G.Milk, G.Canned, G.Flour, G.Coffee, G.Whiskey, G.Tobacco]),
        ("Hats, coats & boots", [G.Hat, G.Jacket, G.Boots]),
        ("Household", [G.Clothes, G.Cloth, G.Medicine, G.Kerosene, G.Matches, G.Coal, G.Furniture, G.Coffin, G.Newspaper, G.Luxury]),
        ("Watches & plate", [G.GoldWatch, G.Silver, G.GoldBuckle, G.Buckle]),
        ("Hardware", [G.Tools, G.Broadaxe, G.Nails, G.Tackle, G.Pan, G.Knife, G.Throw, G.Dynamite, G.Charge, G.Wire, G.Blaster, G.Plank, G.Lumber, G.Log, G.Brick, G.CutStone, G.Glass, G.Iron, G.Copper]),
        ("Saddlery", [G.Saddle, G.Leather, G.Holster, G.Bandolier, G.Broad]),
        ("Field & stock", [G.Hay, G.Wheat, G.Corn, G.Cotton, G.Wool, G.Hide, G.Herbs]),
        ("Out of the ground", [G.Stone, G.Sand, G.Clay, G.IronOre, G.CopperOre, G.GoldOre, G.GoldDust]),
        ("Cartridges", [G.NineRev, G.Nine, G.Soft, G.Ammo, G.Heavy, G.Swift, G.Shells, G.Slugs]),
    ];
    static string WareCopy(G g) => g switch
    {
        G.Wool => "A whole fleece, rolled up the way it came off, and still greasy to the hand. The tailor weaves it into cloth.",
        G.Milk => "Drawn this morning and carried in at the back door. Drink it today. Tomorrow it will have other ideas.",
        G.Bulb => "A thread of carbon in an empty glass. It burns without a flame, and there is nothing to trim or fill.",
        G.Eggs => "Laid within sight of town and packed in straw. One in a dozen is bad, and it is never the first one you break.",
        G.Bread => "Out of the oven before light, with a crust that answers when you knock on it. Best eaten the day it is bought, and seldom lasts longer.",
        G.Meat => "Cut to order and wrapped in paper. It was walking about not long ago, and somebody rode a good way to see that it stopped.",
        G.Vegetables => "Cabbage, carrots and potatoes with the dirt still on. The frost decides the price, and the frost has never been reasoned with.",
        G.Canned => "Yellow peaches in heavy syrup, soldered shut in California. They keep for years, and taste of a better climate.",
        G.Flour => "Ground between stones and sifted twice. The bakery buys it by the wagon, and most kitchens by the sack.",
        G.Coffee => "Roasted dark. Boil it until it is the colour of the stove. It clears the head and puts off the night.",
        G.Whiskey => "Corn, water, charred oak and patience. It warms a body through, raises the spirits, and lowers the aim.",
        G.Tobacco => "Cut plug for the pipe or the paper. A small comfort on a long road, and good manners to offer.",
        G.Clothes => "A coat, trousers and a shirt, double sewn at the seams. Sound cloth keeps the cold off better than a second whiskey.",
        G.Cloth => "Calico, denim and ticking by the bolt. The tailor makes suits of it, and so will anybody with a needle and an evening.",
        G.Medicine => "For wounds, fevers and low feeling. It stops bleeding and fights sickness. What else is in it the maker would rather not say.",
        G.Kerosene => "Water white, and does not smoke. It lights the lamps, and it runs an automobile if you should be so fortunate.",
        G.Fish => "Caught hereabouts and laid on wet grass. Cook it today, and thank us tomorrow.",
        G.Tackle => "Six hooks, forty feet of line, a float and a sinker. The river supplies the rest.",
        G.Pan => "Pressed sheet iron, fifteen inches across. It has made some men rich, and a great many wet.",
        G.GoldDust => "Weighed by the pinch, in front of you, on an honest scale.",
        G.Matches => "Two dozen to the box, and every one strikes the first time. Keep them dry, and keep them away from the hay.",
        G.Coal => "Black, bright and dirty. It drives the forge, the kiln and the power house, and heats the water for your bath.",
        G.Furniture => "A table and chairs from the builder's yard, pegged and glued. Set it out in a house of your own.",
        G.Coffin => "Pine, planed and lined, with rope handles. The one article in this list that is never returned.",
        G.Newspaper => "Set by hand from what really happened. Births, deaths, prices, rewards, and who shot whom and why.",
        G.Luxury => "Watches, scent and pearl beads from the East. Given to the right person at the right moment, worth ten times the price.",
        G.Tools => "A saw, a hammer and a level, of steel that takes an edge and keeps it. No mine, mill or farm gets far without them.",
        G.Nails => "Cut wire, sharp, in the box. Nothing in this town would stay up without them.",
        G.Dynamite => "Sixty in the hundred, in waxed paper. Set it on a wall or floor and light the end, or wire it up and stand well away.",
        G.Charge => "A keg of powder packed for hard rock. It opens a seam, a strong room, or the side of a house. It is no toy, and it is heavy.",
        G.Wire => "Insulated copper on the coil. It runs from your charges to the blasting machine. Buy more than you think you need.",
        G.Blaster => "Press the plunger and everything wired to it goes at once. The makers advise a long wire and a stout wall.",
        G.Plank => "Sawn straight, dried and planed on one side. Walls, floors, roofs, counters, bars and coffins all begin here.",
        G.Lumber => "Squared from the trunk at the camp, ready for the plank mill. More than one person can lift with comfort.",
        G.Log => "Felled, limbed and cut to length. Good for a cabin as it is, or for the mill.",
        G.Brick => "Fired hard and square. They do not burn, which a town learns to value after its first bad fire.",
        G.CutStone => "Dressed on four sides for footings, banks and paving. Laid once, and there for good.",
        G.Glass => "Window glass, drawn and flattened, packed in straw. It lets in the light, and until someone is careless, keeps out the weather.",
        G.Iron => "Pig iron, run into bars. The smith turns it into tools and the gunsmith into arguments.",
        G.Copper => "Red metal in the bar, for wire and lamps. The electric age is made of it.",
        G.Saddle => "Double rigged, high in the cantle, tooled by hand. Your horse will notice, and so will you by evening.",
        G.Leather => "Tanned with oak bark and rolled. It becomes saddles, boots, belts and holsters.",
        G.Hay => "Cut in June and baled dry. A horse will tell you if it is not.",
        G.Wheat => "Hard winter wheat by the bushel. The mill wants it, and the whole town waits on the mill.",
        G.Corn => "Yellow dent. It feeds stock and people, and a good part of it ends up in a bottle.",
        G.Cotton => "Picked clean, by hand, by somebody with sore fingers. It goes to the tailor's by way of the loom.",
        G.Hide => "Salted and dried flat. The tannery pays for good ones without holes in them.",
        G.Herbs => "Gathered in the hills and tied in bunches. The doctor makes something of them.",
        G.Stone => "As it came out of the hill. Somebody will have to cut it.",
        G.Sand => "Washed river sand. With enough fire it turns into windows.",
        G.Clay => "Dug wet and heavy. It is a brick that has not been told yet.",
        G.IronOre => "Heavy red rock. There is iron in it, if you have coal and a foundry.",
        G.CopperOre => "Green where the weather has been at it. Copper, once the fire has had its say.",
        G.GoldOre => "White quartz with yellow in it. People have walked two thousand miles for less than you see here.",
        G.Paper => "Newsprint by the ream, for the press.",
        G.Throw => "Balanced on the finger, ground on both edges, and wrapped in cord. It crosses a street without a sound. Fetch it back afterwards: they are not given away.",
        G.Broadaxe => "Two edges and a yard of hickory. A door is four blows. It wants both hands and a good reason, and it fells a tree in two thirds of the time.",
        G.Silver => "A silver hunter with a lid, a white dial and a key on a chain. It loses four minutes a week and will outlive its owner.",
        G.GoldWatch => "Eighteen carat, jewelled in fifteen holes, with a chain as thick as a bootlace. There is usually a name inside the lid.",
        G.Buckle => "Coin silver, cut with a horse and a rope border. Worn by people who want you to know they can ride.",
        G.GoldBuckle => "Solid gold with a steer\'s head and two red stones. Not made for holding up trousers so much as for being looked at.",
        G.Hat => "Felt, straw or silk, in ten shapes and a good many colours. Ask for the glass and try some on.",
        G.Jacket => "From a waistcoat to a buffalo coat. Between November and March it is not a matter of looks.",
        G.Boots => "Cut on the last and pegged by hand. Nobody walks far in the snow without a pair.",
        G.Knife => "Clip point, brass guard and a stag handle. It skins, it cuts kindling, and it makes no noise.",
        G.Holster => "A second one for the other hip. There is another place on the wheel for a sidearm.",
        G.Bandolier => "Loops for a hundred, across the chest. You can carry more of every round.",
        G.Broad => "Two belts, crossed and riveted. As many rounds as one person can stand up under.",
        _ => Arms.SelectMany(a => a.list).FirstOrDefault(q => q.Good == g).Copy ?? "",
    };
    static string Trait(G g) => g switch
    {
        _ when Goods.Of(g).Meals > 0 => $"Eaten, it fills you {(Goods.Of(g).Meals > 1.2f ? "more than half way" : "nearly half way")}",
        G.Coffee => "Puts back some rest, and sobers", G.Whiskey => "Warms you, and lifts the spirits", G.Tobacco => "Lifts the spirits a little", G.Medicine => "Stops bleeding, mends wounds and fever", G.Clothes => "Keeps out the cold", G.Newspaper => "Read it for the news", G.Luxury => "A fine present", G.Kerosene => "Fuel for lamps and automobiles. It can be poured", G.Matches => "Lights whatever will burn",
        G.Dynamite or G.Charge => "Set it with Shift and a click", G.Wire => "Joins charges to the machine", G.Tackle => "Use it at the edge of any river or lake", G.Pan => "Wash gravel with it, below gold rock", G.GoldDust => "Any store will buy it", G.Blaster => "Sets off all that is wired to it", G.Knife => "A quiet weapon", G.Throw => "Silent, and deadly unseen", G.Broadaxe => "Slow and heavy. Opens doors", _ when Goods.IsPrize(g) => "Worn to be seen", G.Plank or G.Nails or G.Brick or G.Glass or G.CutStone or G.Log => "For building", G.Furniture => "For a house of your own", _ => null,
    };
    int _aisle; G _ware = G.Count; int _wareShop = -1; readonly Dictionary<(int, G), string> _origin = new(); int _originDay = -1;

    G? _seek; int _plates = -1;
    /// <summary>A proof sheet of the engravings, for looking them over.</summary>
    void Proofs()
    {
        var d = ImGui.GetForegroundDrawList(); var io = ImGui.GetIO().DisplaySize; var s = Ink.S; d.AddRectFilled(Ink.F(0, 0), io, Ink.C(0xF6ECD2)); var l = Departments.SelectMany(q => q.Goods).Concat([G.Gold, G.Paper, G.StreetLamp, G.GasLamp, G.Bulb, G.Dynamo, G.Automobile]).Where(g => !Goods.IsRound(g)).Skip(_plates * 12).Take(12).ToList(); for (var i = 0; i < l.Count; i++) { float w = io.X / 4, h = io.Y / 3, x = i % 4 * w, y = i / 4 * h; d.AddRect(Ink.F(x + 4, y + 4), Ink.F(x + w - 4, y + h - 4), Ink.C(Ink.Black, 0.5f)); Engrave(d, l[i], x + w / 2, y + h * 0.5f, w * 0.38f, 1, true); d.AddText(Ink.Bold, 16 * s, Ink.F(x + 14, y + 12), Ink.C(Ink.Black), Goods.Name(l[i])); Engrave(d, l[i], x + w - 44 * s, y + h - 34 * s, 32 * s, 1, false); }
    }

    /// <summary>Where the thing on the counter was made, and out of what. Nothing here comes from nowhere.</summary>
    string OriginOf(Building b, G g)
    {
        if (_originDay != W.Day) { _origin.Clear(); _originDay = W.Day; } if (_origin.TryGetValue((b.Id, g), out var was)) return was; Building best = null; Recipe how = null; var far = float.MaxValue;
        foreach (var q in W.Buildings) { if (q.Biz is not { Closed: false } || !q.Done || q.Ruined) continue; var land = q.Kind is BKind.Farm or BKind.Ranch or BKind.Trapper or BKind.Quarry or BKind.ClayPit or BKind.LumberCamp || Specs.IsMine(q.Kind); if (land && g != G.Charge && Array.IndexOf(q.Spec.Sells, g) >= 0) { var l = q == b ? -1 : Vector2.Distance(q.Center, b.Center) + (q.Town == b.Town ? 0 : 400); if (l < far) { far = l; best = q; how = null; } } foreach (var r in q.Spec.Recipes) if (r.Out.Any(o => o.Good == g)) { var l = q == b ? -1 : Vector2.Distance(q.Center, b.Center) + (q.Town == b.Town ? 0 : 400); if (l < far) { far = l; best = q; how = r; } } }
        var of = how is { In.Length: > 0 } ? " from " + string.Join(" and ", how.In.Select(i => Goods.Name(i.Good).ToLowerInvariant()).Distinct()) : ""; var place = best == null ? "" : best == b ? "on the premises" : $"at {best.Biz.Name}{(best.Town != b.Town && W.T(best.Town) is { } t && !best.Biz.Name.Contains(t.Name) ? $", {t.Name}" : "")}"; var got = best?.Kind is BKind.Farm or BKind.Ranch or BKind.Trapper ? "Comes from the land" : Specs.IsMine(best?.Kind ?? BKind.House) || best?.Kind is BKind.Quarry or BKind.ClayPit ? "Dug" : best?.Kind == BKind.LumberCamp ? "Felled" : "Made";
        var s = best != null ? $"{got} {place}{of}.{(Goods.Of(g).Import && best.Town != b.Town ? " Some comes by rail." : "")}" : Goods.Of(g).Import ? "Comes by rail from the East." : "Nobody hereabouts has any to send just now."; return _origin[(b.Id, g)] = s;
    }
    static string ShopLine(BKind k) => k switch { BKind.Store => "General merchandise, dry goods and provisions", BKind.Bakery => "Baked every morning before light", BKind.Saloon => "Bottles and tobacco to take away", BKind.Doctor => "Remedies dispensed", BKind.Tailor => "Hats, coats, suits and dress goods",  BKind.Barber => "Hair cut, chins shaved, no waiting", BKind.Leather => "Boots, saddles, harness and leather", BKind.Livery => "Feed and tack", BKind.Blacksmith => "Edged tools and ironmongery", BKind.Carpenter => "Timber, joinery and nails", BKind.Undertaker => "Everything arranged with discretion", BKind.News => "Today's paper", BKind.Farm or BKind.Ranch => "Sold at the door", BKind.Gunsmith => "What we buy over the counter", BKind.Junk => "Rags, bones, scrap iron and second-hand goods", _ => "Sold at the works, wholesale and retail" };

    /// <summary>In the yard: whether the curtain is behind you.</summary>
    bool _back, _backWas; bool Offered(Building b, G g) => W.Stocks(b, g) && (b.Kind != BKind.Junk || World.UnderCounter(g) == _back); long Bids(Building b, G g) => b.Kind == BKind.Junk && !_back && World.UnderCounter(g) ? 0 : W.Bid(b, g);

    void WaresPage(Building b)
    {
        var me = W.Player; var keeper = b.Biz.Slots.Select(s => W.P(s.Worker)).FirstOrDefault(p => p is { Alive: true } && p.In == b.Id); var open = keeper != null || W.Staffed(b); if (!Ink.Open("wares", 1330, 900, null)) { Page = Leaf.None; _plain = false; } var d = ImGui.GetWindowDrawList(); var s = Ink.S; var w0 = ImGui.GetWindowPos(); var z0 = ImGui.GetWindowSize();
        var fold = w0.X + z0.X * 0.415f; for (var i = 0; i < 16; i++) { var a = 0.055f * (1 - i / 16f); d.AddRectFilled(Ink.F(fold - (i + 1) * 2.2f * s, w0.Y + 14 * s), Ink.F(fold - i * 2.2f * s, w0.Y + z0.Y - 14 * s), Ink.C(0x3A2410, a)); d.AddRectFilled(Ink.F(fold + i * 3.2f * s, w0.Y + 14 * s), Ink.F(fold + (i + 1) * 3.2f * s, w0.Y + z0.Y - 14 * s), Ink.C(0x3A2410, a * 1.2f)); } d.AddLine(Ink.F(fold, w0.Y + 13 * s), Ink.F(fold, w0.Y + z0.Y - 13 * s), Ink.C(0x2A1808, 0.55f), 1.5f * s);
        var own = _plain && b.Kind == BKind.Gunsmith; var aisles = own ? [] : Departments.Select(q => (q.Head, Goods: q.Goods.Where(g => Offered(b, g)).ToArray())).Where(q => q.Goods.Length > 0).ToList(); if (aisles.Count > 1 && aisles.Sum(q => q.Goods.Length) <= 9) aisles = [("Price list", aisles.SelectMany(q => q.Goods).ToArray())]; var heads = aisles.Select(q => aisles.Count == 1 ? "Price list" : q.Head).Append("Yours to sell").ToArray(); var fresh = _wareShop != b.Id || _backWas != _back; if (fresh) { _wareShop = b.Id; _backWas = _back; _aisle = 0; _ware = G.Count; }
        if (_seek is { } want) { var at = want == G.Count ? heads.Length - 1 : aisles.FindIndex(q => Array.IndexOf(q.Goods, want) >= 0); if (at >= 0) { _aisle = at; _ware = want; _turned = 0; } _seek = null; } _aisle = Math.Clamp(_aisle, 0, heads.Length - 1); var left = (fold - w0.X) / s - 34 - 24; G[] List() => _aisle < aisles.Count ? aisles[_aisle].Goods : Enumerable.Range(0, Goods.N).Select(i => (G)i).Where(g => me.Inv[(int)g] > 0).OrderByDescending(g => Goods.IsPrize(g) && Bids(b, g) > 0).ThenByDescending(g => Bids(b, g) > 0).ToArray();
        Ink.Pane("index", left, -1, () =>
        {
            Ink.Centre(b.Biz.Name, Ink.Head, 25, Ink.Black, 1.2f); Ink.Centre(_back ? "What is behind the curtain. You were never here" : $"{ShopLine(b.Kind)}, {Cal.Months[Cal.Month(W.Day)]} {Cal.Year(W.Day)}", Ink.Italic, 16.5f, Ink.Faded); Ink.Rule(1); var was = _aisle;
            if (heads.Length <= 4) Ink.Tabs(heads, ref _aisle, 14.5f); else { var two = (heads.Length + 1) / 2; var p0 = ImGui.GetCursorScreenPos(); for (var i = 0; i < heads.Length; i++) { var cw = Ink.Width / (i < two ? two : heads.Length - two); if (i == two) { ImGui.NewLine(); } var c = i < two ? Ink.F(p0.X + i * cw, p0.Y) : Ink.F(p0.X + (i - two) * cw, p0.Y + 27 * s); ImGui.SetCursorScreenPos(c); var hit = Ink.Press(Ink.F(cw - 3 * s, 24 * s), out var hot); if (_aisle == i) d2().AddRectFilled(c, Ink.F(c.X + cw - 3 * s, c.Y + 24 * s), Ink.C(Ink.Black)); else d2().AddRect(c, Ink.F(c.X + cw - 3 * s, c.Y + 24 * s), Ink.C(Ink.Black, 0.35f), 0, default, 1); var tz = Ink.Size(Ink.Bold, 14.5f, heads[i]).X; d2().AddText(Ink.Bold, 14.5f * s, Ink.F(c.X + (cw - 3 * s - tz) / 2, c.Y + 4 * s), Ink.C(_aisle == i ? Ink.Sheet : hot ? Ink.Red : Ink.Black), heads[i]); if (hit) _aisle = i; } ImGui.SetCursorScreenPos(Ink.F(p0.X, p0.Y + 60 * s)); }
            if (_aisle != was) { _ware = G.Count; _sound?.Page(); }
            var list = List(); if (_ware == G.Count || Array.IndexOf(list, _ware) < 0 && _aisle < aisles.Count) { _ware = list.Length == 0 ? G.Count : list.FirstOrDefault(g => _aisle >= aisles.Count || World.Free(b, g) > 0, list[0]); _turned = 0; }
            Ink.Pane("goods", -1, -1, () =>
            {
                if (list.Length == 0) { Ink.Gap(8); Ink.Say("You are carrying nothing that could be sold.", Ink.Italic, 18, Ink.Faded); }
                foreach (var g in list)
                {
                    var mineTab = _aisle >= aisles.Count; var box = Goods.IsRound(g); var n = Offered(b, g) ? World.Free(b, g) : 0; var ask = W.Ask(b, g); var bid = Bids(b, g); var mine = me.Inv[(int)g]; var picked = _ware == g; var usual = Goods.Of(g).Price; var k = ask / (float)Math.Max(1, usual);
                    if (Ink.Card(Ink.Width / s - 2, 62, true, (dr, x, y, w, hot) =>
                    {
                        var dim = mineTab ? bid > 0 ? 1f : 0.45f : n > 0 ? 1f : 0.45f; dr.PushClipRect(Ink.F(x, y + 2 * s), Ink.F(x + 116 * s, y + 60 * s), true); Engrave(dr, g, x + 58 * s, y + 31 * s, (Goods.IsGun(g) && !Goods.IsSidearm(g) ? 50 : 41) * s, dim, false); dr.PopClipRect(); var tx = x + 124 * s; dr.AddText(Ink.Bold, 18.5f * s, Ink.F(tx, y + 8 * s), Ink.C(hot ? Ink.Red : Ink.Black, 0.6f + 0.4f * dim), Goods.Name(g));
                        var note = mineTab ? $"You have {mine}" : $"{(n > 1 ? $"{n} in stock" : n == 1 ? "the last one" : "sold out")}{(mine > 0 ? $".  You have {mine}" : "")}"; dr.AddText(Ink.Italic, 15 * s, Ink.F(tx, y + 33 * s), Ink.C(!mineTab && n == 0 ? Ink.Red : Ink.Faded), note); var pr = mineTab ? bid > 0 ? Goods.Money(bid) : "no use for it" : Goods.Money(box ? ask * 50 : ask); var pf = mineTab && bid <= 0 ? Ink.Italic : Ink.Bold; var pz = Ink.Size(pf, 18, pr).X; dr.AddText(pf, 18 * s, Ink.F(x + w - pz - 10 * s, y + 9 * s), Ink.C(mineTab || me.Money >= ask ? Ink.Black : Ink.Faded), pr);
                        var unit = box && !mineTab ? "the box" : mineTab ? bid > 0 ? "each" : "" : k > 1.5f ? "short supply" : k < 0.75f ? "plenty about" : Goods.Of(g).Unit is { Length: > 0 } un ? $"the {un}" : "each"; var uz = Ink.Size(Ink.Italic, 13.5f, unit).X; dr.AddText(Ink.Italic, 13.5f * s, Ink.F(x + w - uz - 10 * s, y + 33 * s), Ink.C(!mineTab && k > 1.5f ? Ink.Red : Ink.Faded), unit);
                    }, picked)) { if (!picked) _sound?.Page(); _ware = g; _turned = 0; } Ink.Gap(-2);
                }
            });
        });
        Ink.Beside(60); _turned = Math.Min(1, _turned + Dt * 4); Ink.Pane("plate", -1, -1, () => WarePlate(b, me, keeper, open)); ImGui.SetCursorScreenPos(Ink.F(w0.X + z0.X - 46 * s, w0.Y + 18 * s)); if (Ink.Cross()) { Page = Leaf.None; _plain = false; } Ink.Close();
        static ImDrawListPtr d2() => ImGui.GetWindowDrawList();
    }

    void WarePlate(Building b, Person me, Person keeper, bool open)
    {
        var d = ImGui.GetWindowDrawList(); var s = Ink.S; Ink.Say(keeper == null ? "There is nobody behind the counter just now." : $"{keeper.Name} at your service. You have {Goods.Money(me.Money)}.", Ink.Italic, 16.5f, Ink.Faded); Ink.Gap(4);
        if (_ware == G.Count) { Ink.Gap(20); if (b.Kind == BKind.Gunsmith && Ink.Button("Back to the catalogue", 0, size: 16)) _plain = false; return; }
        var g = _ware; var gun = Goods.IsGun(g); var box = Goods.IsRound(g); var sells = Offered(b, g); var free = sells ? World.Free(b, g) : 0; var ask = W.Ask(b, g); var bid = Bids(b, g); var usual = (long)Goods.Of(g).Price; var mine = me.Inv[(int)g]; var town = W.T(b.Town); var lots = box ? 50 : 1; var info = Goods.Of(g);
        var p = ImGui.GetCursorScreenPos(); var w = Ink.Width; var h = 300 * s; var q = Ink.F(p.X + w, p.Y + h); d.AddRectFilled(p, q, Ink.C(0xF6ECD2, 0.75f)); d.AddRect(p, q, Ink.C(Ink.Black, 0.8f), 0, default, 1.6f * s); d.AddRect(Ink.F(p.X + 5 * s, p.Y + 5 * s), Ink.F(q.X - 5 * s, q.Y - 5 * s), Ink.C(Ink.Black, 0.45f), 0, default, 1);
        d.AddText(Ink.Bold, 15 * s, Ink.F(p.X + 16 * s, p.Y + 13 * s), Ink.C(Ink.Black, 0.8f), $"No. {100 + (int)g * 7}"); var kg = info.Weight == 1 ? "1 kilo" : info.Weight >= 1 ? $"{info.Weight:0.#} kilos" : $"{info.Weight * 1000:0} grams"; var sz = Ink.Size(Ink.Italic, 14.5f, kg).X; d.AddText(Ink.Italic, 14.5f * s, Ink.F(q.X - sz - 16 * s, p.Y + 13 * s), Ink.C(Ink.Faded), kg);
        d.PushClipRect(Ink.F(p.X + 6 * s, p.Y + 6 * s), Ink.F(q.X - 6 * s, q.Y - 6 * s), true); Engrave(d, g, p.X + w / 2, p.Y + h * 0.53f, (gun && !Goods.IsSidearm(g) ? 325 : g is G.Knife ? 250 : 205) * s, Mx.Smooth(0, 1, _turned), true); d.PopClipRect(); ImGui.Dummy(Ink.F(w, h)); Ink.Gap(6);
        p = ImGui.GetCursorScreenPos(); Ink.Say(Goods.Name(g), Ink.Head, 34); var shown = sells ? ask : bid; var price = shown > 0 ? Goods.Money(shown * lots) : "No use for it"; var pz = Ink.Size(Ink.Head, 34, price).X; d.AddText(Ink.Head, 34 * s, Ink.F(p.X + w - pz, p.Y), Ink.C(Ink.Red), price); var k = shown / (float)Math.Max(1, usual);
        var each = box ? "the box of fifty" : info.Unit is { Length: > 0 } un ? $"the {un}" : "each"; var word = !sells ? bid > 0 ? "what they will give you" : "" : k > 1.5f ? $"{each}. Usually {Goods.Money(usual * lots)}. Short supply." : k < 0.75f ? $"{each}. Usually {Goods.Money(usual * lots)}. Plenty about." : MathF.Abs(k - 1) > 0.1f ? $"{each}. Usually {Goods.Money(usual * lots)}." : each; var wz = Ink.Size(Ink.Italic, 15.5f, word).X; d.AddText(Ink.Italic, 15.5f * s, Ink.F(p.X + w - wz, p.Y + 40 * s), Ink.C(sells && k > 1.5f ? Ink.Red : Ink.Faded), word);
        Ink.Gap(19); Ink.Say(WareCopy(g), Ink.Body, 18.5f); if (Garb.Is(g) && sells) { Ink.Gap(2); if (Ink.Button(g == G.Boots ? "Try some on" : "Try some on in front of the glass", 0, open, true, open ? "Every cut and colour, on you." : "Nobody is serving.", 17)) { LookInGlass(b.Id); if (Page == Leaf.Mirror) Show(g); return; } } Ink.Gap(6); if (Trait(g) is { } t) Ink.Row("What it does", t); if (box) { var fits = Armoury.Guns.Where(x => Array.IndexOf(x.Takes, g) >= 0 && me.Inv[(int)x.Id] > 0).Select(x => Goods.Name(x.Id).ToLowerInvariant()).ToList(); Ink.Row("Fits", fits.Count > 0 ? $"the {string.Join(" and the ", fits)} you carry" : "nothing you own", col: fits.Count > 0 ? Ink.Green : Ink.Red); } Ink.Say(OriginOf(b, g), Ink.Italic, 16.5f, Ink.Faded); Ink.Gap(4);
        if (town != null) { Ink.Label($"What {(box ? "a round has" : "it has")} cost in {town.Name}"); Ink.Chart(town.PriceLog[(int)g], town.LogHead, w / s, MathF.Max(54, Ink.Left / s - 150), Ink.Black, usual); Ink.Gap(4); } Ink.Rule(2);
        // the order slip
        if (sells)
        {
            var room = W.Room(g); foreach (var n in box ? new[] { 10, 20, 50, 100 } : ask > 2500 ? [1] : [1, 5, 20]) { if (Ink.Button(box ? n switch { 50 => "Buy a box", 100 => "Two boxes", _ => $"Buy {n}" } : ask > 2500 ? $"Buy it for {Goods.Money(ask)}" : n == 1 ? "Buy one" : $"Buy {n}", ask > 2500 ? 0 : 118, open && free >= n && room >= n && me.Money >= ask * n, n == (box ? 50 : 1), !open ? "Nobody is serving." : free < n ? free == 0 ? "Sold out." : $"There are only {free}." : room < n ? W.NoRoom(g) : me.Money < ask * n ? $"{n} would be {Goods.Money(ask * n)}, and you have not got it." : $"{n} for {Goods.Money(ask * n)}", 17)) { W.By.Sell(b, me, g, n).Then(got => { if (got > 0) { Say($"{got} {Goods.Name(g).ToLowerInvariant()} for {Goods.Money(ask * got)}.", 2.5f); _sound?.Coin(); } }); } Ink.Beside(8); }
        }
        ImGui.NewLine(); Ink.Gap(1);
        if (mine > 0) { if (bid <= 0) { Ink.Say(b.Kind == BKind.Junk && !_back && Goods.IsPrize(g) ? "\"Not out here,\" they say, and look toward the curtain." : $"You have {mine}, but they have no use for it here.", Ink.Italic, 16.5f, Ink.Faded); Ink.Beside(12); } else foreach (var n in new[] { 1, 5, 20, mine }.Where(n => n <= mine).Distinct().OrderBy(n => n)) { var can = open && b.Biz.Till >= bid * n; if (Ink.Button(n == mine && mine > 1 ? $"Sell all {mine}" : n == 1 ? $"Sell one, {Goods.Money(bid)}" : $"Sell {n}", 0, can, size: 15.5f, tip: !open ? "Nobody is serving." : b.Biz.Till < bid * n ? "There is not that much in the till." : $"{Goods.Money(bid * n)} for {n}")) { W.By.BuyFrom(b, me, g, n).Then(got => { if (got > 0) { Say($"Sold {got} for {Goods.Money(bid * got)}.", 2.5f); _sound?.Coin(); } }); } Ink.Beside(8); } }
        if (free > 0 && info.Weight <= 4 && W.Room(g) > 0) { if (Ink.Button("Slip one inside your coat", 0, size: 14.5f, tip: "It might go unnoticed. It might not.")) { W.By.Shoplift(b, g).Then(seen => { if (seen) Say("Somebody saw that."); else Say("Nobody looked up.", 3); }); } Ink.Beside(8); } if (b.Kind == BKind.Gunsmith && Ink.Button("Back to the catalogue", 0, size: 14.5f)) _plain = false;
    }
}
