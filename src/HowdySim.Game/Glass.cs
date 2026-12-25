using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>
/// The looking glass: whoever you are, close to, turned round by the mouse. The same page serves the wardrobe, the counter
/// where hats are sold, the barber's chair and the first minute off the train. Nothing is paid for until it is asked for.
/// </summary>
public sealed partial class App
{
    enum Glass { Own, Shop, Barber, Making }
    Glass _glass; int _glassShop = -1, _glassTab, _glassSeat; bool _glassOpen, _glassHelp; Look _try; G _tryG = G.Hat; byte _tryCut, _tryTint; float _glassYaw, _glassSpeed; bool _shorn;

    void LookInGlass(int building)
    {
        var b = W.B(building); _glass = b == null ? Glass.Own : b.Kind == BKind.Barber ? Glass.Barber : Glass.Shop; _glassShop = building; _glassTab = 0; OpenGlass();
    }
    /// <summary>Right after the train has gone: the game stands still while somebody decides who they are.</summary>
    void MakeYourself(bool help) { _glass = Glass.Making; _glassShop = -1; _glassTab = 0; _glassHelp = help; _glassSpeed = 1; OpenGlass(); Speed = 0; }
    void OpenGlass()
    {
        Page = Leaf.Mirror; var me = W.Player; _glassOpen = true; _try = Look.Of(me); _shorn = false; _tryCut = 0; _glassYaw = Scene.YawTo; Scene.Glass = true; Scene.GlassTurn = 0.35f; Scene.YawTo = Scene.Yaw + Mx.AngleDiff(Scene.Yaw, Vantage(me)); _sound?.Page();
        if (_glass == Glass.Shop) { var l = Racks(W.B(_glassShop)); if (l.Length > 0) Show(l[0]); }
    }
    void CloseGlass()
    {
        _glassOpen = false; Scene.Glass = false; Scene.Trying = null; Scene.YawTo = Scene.Yaw + Mx.AngleDiff(Scene.Yaw, _glassYaw); if (_glass != Glass.Making) return; Speed = _glassSpeed; if (_glassHelp && Page == Leaf.None) Page = Leaf.Help; _glassHelp = false;
    }
    G[] Racks(Building b) => b?.Biz == null ? [] : Garb.All.Where(g => W.Stocks(b, g)).ToArray();
    void Show(G g) { _tryG = g; _tryCut = (byte)Garb.Sold(g).First(); var me = W.Player; if (World.Worn(me, g) > 0) (_tryCut, _tryTint) = g == G.Hat ? (me.Hat, me.HatColor) : g == G.Jacket ? (me.Coat, me.CoatColor) : (me.Boots, me.BootColor); _tryTint = (byte)(_tryTint % Garb.Tints(g)); }

    /// <summary>The side to look from: whichever of the eight has nothing standing between the glass and the person.</summary>
    float Vantage(Person me)
    {
        var best = Scene.Yaw; var low = float.MaxValue; var b = W.B(me.In); var items = b == null ? null : W.PlanOf(b).Items;
        for (var i = 0; i < 8; i++)
        {
            var yaw = Scene.Yaw + i * MathF.PI / 4; var back = new Vector2(-MathF.Cos(yaw), -MathF.Sin(yaw)); var side = new Vector2(-back.Y, back.X); var score = MathF.Min(i, 8 - i) * 0.1f;
            foreach (var d in new[] { 0.35f, 0.65f, 0.95f, 1.15f }) foreach (var k in new[] { -0.4f, 0, 0.4f }) { var q = me.Pos + back * d + side * k; if (b == null) { if (W.Block[World.Idx(q.X, q.Y)] != 0) score += 1; } else { var l = b.ToLocal(q.X, q.Y); if (l.X < 0.15f || l.Y < 0.15f || l.X > b.W - 0.15f || l.Y > b.D - 0.15f) { score += 1.5f; continue; } foreach (var it in items) if (it.Level == me.Level && it.Kind is not (Furn.Rug or Furn.Picture or Furn.Antlers or Furn.Spittoon or Furn.Frame or Furn.Coats) && MathF.Abs(l.X - it.U) < MathF.Max(it.W, it.D) / 2 && MathF.Abs(l.Y - it.V) < MathF.Max(it.W, it.D) / 2) score += 1; } }
            if (score < low) { low = score; best = yaw; }
        }
        return best;
    }

    void MirrorPage()
    {
        var me = W.Player; var b = W.B(_glassShop); if (!_glassOpen) { if (_glass == Glass.Making) _glass = Glass.Own; OpenGlass(); } if (_glass != Glass.Making && (me.Riding >= 0 || me.Driving >= 0 || me.Pose == Pose.Dead || b != null && me.In != b.Id)) { Page = Leaf.None; return; } if (_glass == Glass.Making) Speed = 0;
        var io = ImGui.GetIO(); if (!io.WantCaptureMouse && ImGui.IsMouseDown(ImGuiMouseButton.Left)) Scene.GlassTurn += io.MouseDelta.X * 0.011f; else if (!io.WantCaptureMouse && io.MouseWheel != 0) Scene.GlassTurn += io.MouseWheel * 0.35f;
        var title = _glass switch { Glass.Making => "Who are you?", Glass.Barber => "In the barber's glass", Glass.Shop => "Try it on", _ => "What you have on" }; var open = Ink.Open("glass", 560, 860, title, 0.965f, 0.5f, 32, _glass != Glass.Making);
        switch (_glass) { case Glass.Making: Making(me); break; case Glass.Barber: Barbering(me, b); break; case Glass.Shop: Trying(me, b); break; default: Wardrobe(me); break; }
        Ink.Close(); if (!open) Page = Leaf.None; var tip = "Drag to turn round"; var z = Ink.Size(Ink.Italic, 17, tip); Ink.Over(ImGui.GetBackgroundDrawList(), tip, Ink.Italic, 17, io.DisplaySize.X * 0.32f - z.X / 2, io.DisplaySize.Y - 44 * Ink.S, Ink.Sheet, 0.8f);
    }

    // ------------------------------------------------------------------ pieces of the page

    /// <summary>A handful of words to choose between.</summary>
    bool Words((byte id, string name)[] l, ref byte at, int across = 3)
    {
        var hit = false; var w = Ink.Width / Ink.S; for (var i = 0; i < l.Length; i++) { if (i % across != 0) Ink.Beside(6); if (Ink.Button(l[i].name, (w - 6 * (across - 1)) / across, true, l[i].id == at, size: 15.5f)) { at = l[i].id; hit = true; _sound?.Click(); } } return hit;
    }
    /// <summary>A row of colours, with the chosen one framed.</summary>
    bool Dots(Func<int, int> col, int n, ref byte at, float size = 34, Func<int, string> name = null)
    {
        var hit = false; var row = Math.Max(1, (int)((Ink.Width / Ink.S + 6) / (size + 6))); for (var i = 0; i < n; i++) { if (i % row != 0) Ink.Beside(6); var c = (uint)col(i); if (Ink.Card(size, size * 0.8f, true, (d, x, y, w, hot) => { var s = Ink.S; d.AddRectFilled(Ink.F(x + 4 * s, y + 4 * s), Ink.F(x + w - 4 * s, y + size * 0.8f * s - 4 * s), Ink.C(c)); }, i == at, name?.Invoke(i))) { at = (byte)i; hit = true; _sound?.Click(); } } return hit;
    }
    static string Trade_(G g) => g == G.Hat ? "Hats" : g == G.Jacket ? "Coats" : "Boots";

    // ------------------------------------------------------------------ off the train

    /// <summary>Things a person with twenty-five dollars might own. The silk hats and the buffalo coats are in the shops.</summary>
    static IEnumerable<(byte, string)> Modest(G g, bool lady) { if (g != G.Boots) yield return (0, g == G.Hat ? "None" : "None"); foreach (var i in Garb.Sold(g)) if (Garb.Cuts(g)[i].Price <= 1.61f && !(g == G.Hat && (i == 9 || i == 4 && !lady))) yield return ((byte)i, Garb.Cuts(g)[i].Name); }

    void Making(Person me)
    {
        Ink.Tabs(["Yourself", "Your clothes", "Abilities"], ref _glassTab); var s = Ink.S;
        Ink.Pane("who", -1, -58, () =>
        {
            if (_glassTab == 2) Abilities(true); else if (_glassTab == 0)
            {
                Ink.Label("Skin"); Dots(i => Figures.SkinC[i], Figures.SkinC.Length, ref _try.Skin, 40); Ink.Gap(6);
                Ink.Label("Hair"); Dots(i => Figures.HairC[i], Figures.HairC.Length, ref _try.Hair, 40); Ink.Gap(4); Words(me.Female ? Garb.LadiesHair : Garb.MensHair, ref _try.HairStyle, 4); Ink.Gap(6);
                if (!me.Female) { Ink.Label("Whiskers"); Words(Garb.Whiskers, ref _try.Beard, 4); Ink.Gap(6); }
                Ink.Gap(6); var h = _try.Height; var cm = h * (me.Female ? 168 : 177); if (Ink.Slide("Height", ref h, 0.92f, 1.08f, 150, Set.Fahrenheit ? $"{(int)(cm / 2.54f) / 12} ft {(int)(cm / 2.54f) % 12}" : $"{cm:0} cm")) _try.Height = h; else _try.Height = h;
            }
            else
            {
                foreach (var g in Garb.All)
                {
                    Ink.Label(Trade_(g)); var l = Modest(g, me.Female).ToArray(); ref var cut = ref (g == G.Hat ? ref _try.Hat : ref g == G.Jacket ? ref _try.Coat : ref _try.Boots); ref var tint = ref (g == G.Hat ? ref _try.HatColor : ref g == G.Jacket ? ref _try.CoatColor : ref _try.BootColor); Words(l, ref cut, 4); if (cut > 0) { Ink.Gap(2); var c = cut; Dots(i => Figures.GarbTint(g, c, i), Garb.Tints(g), ref tint, 40); } Ink.Gap(5);
                }
                Ink.Label(me.Female ? "Dress" : "Shirt"); Dots(i => Figures.ShirtC[i], Figures.ShirtC.Length, ref _try.Shirt, 40); Ink.Gap(5);
                if (me.Female) { byte t = (byte)(_try.Pants % 8 == 4 ? 1 : 0); Ink.Label("Below"); if (Words([(0, "A skirt"), (1, "Trousers")], ref t, 4)) _try.Pants = (byte)(t == 1 ? 4 : 0); } else { Ink.Label("Trousers"); Dots(i => Figures.PantsC[i], Figures.PantsC.Length, ref _try.Pants, 40); }
            }
        });
        Scene.Trying = _try; Scene.TryShorn = true; Ink.Rule(2); if (Ink.Button("Surprise me", 160, size: 17)) { Chance(me); _sound?.Page(); } Ink.Beside(12);
        if (Ink.Button("Step into the street", -1, true, true, W.Me.Spare > 0 && _glassTab != 2 ? $"{Several(W.Me.Spare)} still to give out. You can do it later, in the journal." : null)) { W.By.Arrive(_try); Page = Leaf.None; _sound?.Click(); }
    }
    void Chance(Person me)
    {
        var r = Random.Shared; if (_glassTab == 2) { var left = W.Me.Spare; for (var k = 0; k < Knacks.N; k++) for (var i = W.Me.Knack[k]; i > 0; i--, left++) W.By.Spend((Knack)k, -1); var has = new int[Knacks.N]; while (left > 0) { var k = r.Next(Knacks.N); if (has[k] >= Knacks.Most) continue; has[k]++; left--; W.By.Spend((Knack)k, 1); } return; } byte Of(byte[] l) => l[r.Next(l.Length)]; _try.Skin = (byte)r.Next(10); _try.Hair = (byte)r.Next(6); _try.HairStyle = Of((me.Female ? Garb.LadiesHair : Garb.MensHair).Select(q => q.id).ToArray()); _try.Beard = me.Female ? (byte)0 : Of(Garb.Whiskers.Select(q => q.id).ToArray()); _try.Height = 0.94f + r.NextSingle() * 0.12f;
        _try.Hat = Of(Modest(G.Hat, me.Female).Select(q => q.Item1).ToArray()); _try.Coat = Of(Modest(G.Jacket, me.Female).Select(q => q.Item1).ToArray()); _try.Boots = Of(Modest(G.Boots, me.Female).Select(q => q.Item1).ToArray()); _try.HatColor = (byte)r.Next(8); _try.CoatColor = (byte)r.Next(8); _try.BootColor = (byte)r.Next(6); _try.Shirt = (byte)r.Next(16); _try.Pants = (byte)r.Next(8);
    }

    // ------------------------------------------------------------------ over the counter

    void Trying(Person me, Building b)
    {
        var l = Racks(b); if (l.Length == 0) { Ink.Say("They have nothing to wear here.", Ink.Italic, 18, Ink.Faded); return; } var at = Math.Max(0, Array.IndexOf(l, _tryG)); var was = at; if (l.Length > 1) { Ink.Tabs(l.Select(Trade_).ToArray(), ref at); if (at != was) Show(l[at]); } _tryG = l[at]; var g = _tryG;
        var free = World.Free(b, g); var open = W.OpenNow(b) && W.Staffed(b); Ink.Say($"{b.Biz.Name}. {(free > 1 ? $"{free} in the house, made up to suit" : free == 1 ? "The last one in the house" : "None left just now")}. You have {Goods.Money(me.Money)}.", Ink.Italic, 16.5f, Ink.Faded); Ink.Gap(4);
        var cuts = Garb.Cuts(g); foreach (var i in Garb.Sold(g)) { if (i == 4 && g == G.Hat && !me.Female || i == 10 && g == G.Hat && !me.Female) continue; if (Ink.Row(cuts[i].Name, Goods.Money(W.GarbPrice(b, g, i)), true, i == _tryCut, size: 19)) { _tryCut = (byte)i; _sound?.Click(); } }
        Ink.Gap(6); Ink.Say(cuts[_tryCut].About, Ink.Italic, 17.5f, Ink.Faded); Ink.Gap(4); Ink.Label("Colour"); Dots(i => Figures.GarbTint(g, _tryCut, i), Garb.Tints(g), ref _tryTint, 46); Ink.Gap(6); Warm(me, g, _tryCut); Ink.Rule(4);
        var look = Look.Of(me); if (g == G.Hat) { look.Hat = _tryCut; look.HatColor = _tryTint; } else if (g == G.Jacket) { look.Coat = _tryCut; look.CoatColor = _tryTint; } else { look.Boots = _tryCut; look.BootColor = _tryTint; } Scene.Trying = look; Scene.TryShorn = false;
        var cost = W.GarbPrice(b, g, _tryCut); var no = !open ? "Nobody is serving." : free <= 0 ? "They have none left." : me.Money < cost ? $"It costs {Goods.Money(cost)}, and you have not got it." : null; var had = World.Worn(me, g) > 0;
        if (Ink.Button($"Buy it for {Goods.Money(cost)}", -1, no == null, true, no ?? (had ? "What you have on goes into your bundle." : "You will walk out wearing it."), 19)) { Try(W.By.BuyGarb(b, g, _tryCut, _tryTint), () => { _sound?.Coin(); Say($"{cuts[_tryCut].Name}, for {Goods.Money(cost)}.{(had ? " The old one is in your bundle." : "")}", 4); }); }
        Ink.Gap(4); if (me.Inv[(int)g] > 0) { Ink.Label("In your bundle"); Bundle(me, g); }
    }
    static void Warm(Person me, G g, int cut)
    {
        var d = Garb.Cuts(g)[cut].Warmth - Garb.Cuts(g)[g == G.Hat ? me.Hat : g == G.Jacket ? me.Coat : me.Boots].Warmth; Ink.Row("Against the cold", MathF.Abs(d) < 0.03f ? "the same as you have on" : d > 0.3f ? "a great deal warmer" : d > 0 ? "warmer" : d < -0.3f ? "a great deal colder" : "cooler", col: d > 0.03f ? Ink.Green : Ink.Black);
    }
    void Bundle(Person me, G? only = null)
    {
        foreach (var r in W.Tidy().Where(r => only == null || r.Good == only).ToArray()) { var name = Garb.Cuts(r.Good)[r.Cut].Name; var p = ImGui.GetCursorScreenPos(); var s = Ink.S; if (Ink.Row("       " + name, "put on", true, size: 18)) { Try(W.By.Don(r), () => { _try = Look.Of(me); _sound?.Page(); }); } ImGui.GetWindowDrawList().AddRectFilled(Ink.F(p.X, p.Y + 4 * s), Ink.F(p.X + 22 * s, p.Y + 20 * s), Ink.C((uint)Figures.GarbTint(r.Good, r.Cut, r.Tint))); }
    }

    // ------------------------------------------------------------------ your own

    void Wardrobe(Person me)
    {
        Scene.Trying = null; Ink.Centre($"{char.ToUpperInvariant(World.Attire(me)[0])}{World.Attire(me)[1..]}.", Ink.Italic, 18, Ink.Faded); Ink.Rule(3);
        foreach (var g in Garb.All)
        {
            var on = World.Worn(me, g) > 0; var cut = g == G.Hat ? me.Hat : g == G.Jacket ? me.Coat : me.Boots; Ink.Label(g == G.Hat ? "On your head" : g == G.Jacket ? "On your back" : "On your feet"); if (Ink.Row(on ? Garb.Cuts(g)[cut].Name : g == G.Hat ? "Nothing" : g == G.Jacket ? "Shirtsleeves" : "Nothing", on ? "take off" : "", on, size: 19)) { Try(W.By.Doff(g), () => _sound?.Page()); } if (on) Ink.Say(Garb.Cuts(g)[cut].About, Ink.Italic, 16, Ink.Faded); Ink.Gap(6);
        }
        Ink.Rule(3); Ink.Label("In your bundle"); if (W.Tidy().Count == 0) Ink.Say("Nothing else to wear. The tailor has hats and coats, the leather works has boots, and the store has a few of each.", Ink.Italic, 17, Ink.Faded); else Ink.Pane("bundle", -1, -1, () => Bundle(me));
    }

    // ------------------------------------------------------------------ in the chair

    void Barbering(Person me, Building b)
    {
        var who = W.BarberOf(b); Ink.Say(who == null ? "There is nobody here with a razor just now." : $"\"What will it be?\" asks {who.Name}. You have {Goods.Money(me.Money)}.", Ink.Italic, 17.5f, Ink.Faded); Ink.Rule(3);
        Ink.Label("Cut"); Words(me.Female ? Garb.LadiesHair : Garb.MensHair, ref _try.HairStyle, 3); Ink.Gap(8); if (!me.Female) { Ink.Label("Whiskers"); Words(Garb.Whiskers, ref _try.Beard, 3); Ink.Gap(8); } Ink.Label("Colour"); Dots(i => Figures.HairC[i], Figures.HairC.Length, ref _try.Hair, 46); Ink.Gap(10); Ink.Rule(3);
        var look = Look.Of(me); (look.Hair, look.HairStyle, look.Beard, look.Hat) = (_try.Hair, _try.HairStyle, _try.Beard, 0); Scene.Trying = look; Scene.TryShorn = true; var cut = _try.HairStyle != me.HairStyle; var shave = _try.Beard != me.Beard; var dye = _try.Hair != me.Hair;
        if (cut) Ink.Row("A cut", Goods.Money(World.Trim)); if (shave) Ink.Row("Razor and wax", Goods.Money(World.Shave)); if (dye) Ink.Row("Colouring", Goods.Money(World.Dye)); if (!cut && !shave && !dye) Ink.Row("A trim, as you are", Goods.Money(World.Trim)); if ((cut || shave || dye) && me.Bounty > 0) Ink.Say("The posters show somebody else already.", Ink.Italic, 16.5f, Ink.Red); Ink.Gap(6);
        var cost = World.ShearPrice(me, _try.HairStyle, _try.Hair, _try.Beard); if (Ink.Button($"Sit down, {Goods.Money(cost)}", -1, who != null && me.Money >= cost, true, me.Money < cost ? "You have not got it." : null, 19)) { Try(W.By.SitDown(b, _try.HairStyle, _try.Hair, _try.Beard), () => Page = Leaf.None); }
    }
}
