using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>What you carry and how it is used: the wheel behind Tab, the sight, the rounds in the gun.</summary>
public sealed partial class App
{
    /// <summary>One place on the wheel.</summary>
    readonly record struct Spoke(G Good, string Name, string Note, bool Off = false);
    static readonly Spoke[] Kit =
    [
        new(G.Count, "Empty hands", "Fists, if it comes to that"), new(G.Revolver, "Sidearm", "You do not own one"), new(G.Rifle, "Rifle", "You do not own one"),
        new(G.Dynamite, "Dynamite", "Click to throw it. Hold Shift to plant it on a wall or floor"), new(G.Blaster, "Blasting machine", "Set it down, run wire to the charges, push the handle"), new(G.Tools, "Axe", "Fells trees. Not much of a weapon"), new(G.Knife, "Hunting knife", "Quiet, and you have to be close"), new(G.Kerosene, "Kerosene", "Hold the left button to pour, the right one to pour farther out"), new(G.Shotgun, "Shotgun", "You do not own one"),
    ];
    static readonly Spoke[] KitTwo = [.. Kit[..2], new(G.Count, "Second holster", "Nothing hangs in it", true), .. Kit[2..]];
    /// <summary>The wheel has one place more for those who wear a second holster.</summary>
    Spoke[] Spokes => W.TwoHolsters ? KitTwo : Kit;
    static string About(G g) => g switch { G.Revolver => "Six shots, quick to draw, good across a street", G.Quick => "Six shots as fast as you can pull. It wanders", G.Derringer => "Two shots, and nobody sees it coming", G.Rifle => "Ten shots and a long reach", G.Sharps => "One shot. One is enough", G.Shotgun => "Two barrels, ruinous close up", G.Pump => "Five shells, as fast as you can work the slide", G.Long => "Slow to clear leather, and very straight", G.Snub => "Five shots and hardly any barrel", G.Auto => "Eight shots, as fast as you can pull", G.Broom => "Ten shots, and it carries", G.Carbine => "Seven shots, and quick on a horse", G.Bolt => "Five shots, dead straight, a long way", G.Trap => "One heavy shot at a time", G.Sawn => "Two barrels cut down. Only for close up", _ => "" };
    readonly G[] _of = [G.Revolver, G.Rifle, G.Shotgun, G.Dynamite, G.Knife, G.Tools, G.Kerosene]; static readonly G[] Blazes = [G.Kerosene, G.Matches], Blasts = [G.Dynamite, G.Charge], Blades = [G.Knife, G.Throw], Hafts = [G.Tools, G.Broadaxe];
    static int RackOf(Spoke p) => p.Off ? -1 : p.Good == G.Revolver ? 0 : p.Good == G.Rifle ? 1 : p.Good == G.Shotgun ? 2 : p.Good == G.Dynamite ? 3 : p.Good == G.Knife ? 4 : p.Good == G.Tools ? 5 : p.Good == G.Kerosene ? 6 : -1;
    static G[] Kinds(int k) => k == 0 ? Goods.Sidearms : k == 1 ? Goods.Rifles : k == 3 ? Blasts : k == 4 ? Blades : k == 5 ? Hafts : k == 6 ? Blazes : Goods.Scatters;
    /// <summary>Is there one of these for the first holster, besides the one in the second?</summary>
    bool Spare(G q) => q is G.Kerosene or G.Matches ? W.Holds(W.Player, q) : W.Player.Inv[(int)q] >= (q == W.OffGun ? 2 : 1);
    /// <summary>What hangs at this place on the wheel. Where there is more than one of a kind, the mouse wheel goes through them.</summary>
    G Hung(int i) { var at = Spokes[i]; if (at.Off) return W.OffGun; var k = RackOf(at); return k < 0 ? at.Good : First(k); }
    G First(int k) { var all = Kinds(k); var me = W.Player; if (Array.IndexOf(all, me.Weapon) >= 0 && _wheel <= 0.01f && W.Me.Hand != 1) _of[k] = me.Weapon; if (!Spare(_of[k])) foreach (var q in all) if (Spare(q)) { _of[k] = q; break; } return _of[k]; }
    /// <summary>What could hang there. For the second holster that is nothing, or any sidearm to spare.</summary>
    G[] Choices(int i) { var at = Spokes[i]; if (at.Off) { var first = First(0); return [G.Count, .. Goods.Sidearms.Where(q => W.CanHang(q, first))]; } var k = RackOf(at); return k < 0 ? [at.Good] : Kinds(k).Where(Spare).ToArray(); }
    void Shuffle(int i, int step) { var all = Choices(i); if (all.Length < 2) return; var q = all[(Math.Max(0, Array.IndexOf(all, Hung(i))) + step + all.Length) % all.Length]; if (Spokes[i].Off) W.By.Hang(q); else _of[RackOf(Spokes[i])] = q; _sound?.Click(); _sweep = 0.4f; }
    bool Stocked(Person me, int i) { var g = Hung(i); return Spokes[i].Off ? g != G.Count : RackOf(Spokes[i]) == 0 ? Spare(g) : Has(me, g); }
    bool InHand(Person me, int i) => Spokes[i].Off ? W.Me.Hand > 0 : me.Weapon == Hung(i) && W.Me.Hand != 1;
    /// <summary>The place between the two holsters that takes a gun in each hand.</summary>
    const int Pair = 90; bool CanPair => W.TwoHolsters && W.OffGun != G.Count && Spare(First(0)); int _chip = -1;
    float _wheel; int _spoke = -1; float2 _hub; G _before = G.Count; float _ready, _hitT; bool _hitKilled; int _hitSeen;

    bool Has(Person me, G g) => g == G.Count || W.Holds(me, g);
    void Pick(Person me, G g) { if (!Has(me, g) || g == me.Weapon && W.Me.Hand == 0) return; if (W.Me.Hand == 0) _before = me.Weapon; W.By.Choose(g); }

    static readonly (Item item, string name, string note)[] Pockets =
    [
        (Item.Mask, "Kerchief", "Over the face, and you are nobody"), (Item.Food, "Something to eat", "Whatever is first to hand"), (Item.Coffee, "Coffee", "Keeps the eyes open"), (Item.Whiskey, "Whiskey", "Lifts the spirits, not the aim"),
        (Item.Tobacco, "Tobacco", "Settles the nerves"), (Item.Medicine, "Medicine", "Closes wounds, eases fever"), (Item.Clothes, "Change of clothes", "Nobody remembers a new coat"), (Item.Lamp, "Lantern", "Lights the way, and lights you up"),
    ];
    /// <summary>What there is on and about the horse: up into the saddle, two scabbards, two saddlebags, something to eat.</summary>
    static readonly (int sling, string name)[] Tack = [(-1, "In the saddle"), (2, "Saddlebag"), (0, "Scabbard"), (-2, "Fodder"), (1, "Scabbard"), (3, "Saddlebag")];
    float _turn = 1, _sweep; int _face, _faceUp; bool _items => _face == 1; bool _horse => _face == 2; bool _stale; float2 _since; // which of the wheels is up, which was before it, how far it has turned over, and whether the pointer has moved since
    int Slices => _items ? Pockets.Length : _horse ? Tack.Length : Spokes.Length;
    void Rein(int i)
    {
        var (at, _) = Tack[i]; if (W.Nag is not { } h) { Say("Your horse is not here."); return; } if (at == -1) { if (W.Player.Riding == h.Id) W.By.Dismount(W.Player); else W.By.Mount(W.Player, h); _sound?.Click(); return; }
        Try(at == -2 ? W.By.FeedNag() : W.By.Sling(at), () => _sound?.Click(), 4);
    }
    void Choose(Person me, int i)
    {
        if (_horse) { Rein(i); return; } if (!_items)
        {
            if (i == Pair) { if (CanPair && !W.Both) { if (W.Me.Hand == 0) _before = me.Weapon; W.By.ChooseOff(true, First(0)); } return; } var g = Hung(i); if (_chip >= 0 && Armoury.Gun(g) is { } arm && _chip < arm.Takes.Length && Stocked(me, i)) { var no = false; W.By.LoadWith(g, arm.Takes[_chip]).Then(not => { if (not != null) { Say(not, 3); no = true; } else _sound?.Click(); }); if (no) return; }
            if (!Spokes[i].Off) { if (Stocked(me, i)) Pick(me, g); return; } if (g == G.Count) { var can = Choices(i); if (can.Length < 2) { Say("You need another sidearm to hang there.", 3); return; } W.By.Hang(can[1]); return; } if (W.Me.Hand != 1) { if (W.Me.Hand == 0) _before = me.Weapon; W.By.ChooseOff(false, First(0)); } return;
        } Try(W.By.Take(Pockets[i].item)); }

    /// <summary>
    /// Tab held down opens the wheel, pointing picks, letting go takes it, and E turns it over to what is in your pockets.
    /// The world runs slowly meanwhile.
    /// </summary>
    bool Wheel(Person me)
    {
        var held = ImGui.IsKeyDown(ImGuiKey.Tab) && !Typing && W.Conv == null && Page == Leaf.None && Scene.Placing == null && _lay == null && me.Alive; var io = ImGui.GetIO();
        if (held && _wheel <= 0) { _hub = io.MousePos; var r = 322 * Ink.S; _hub = new(Math.Clamp(_hub.X, r, Math.Max(r, io.DisplaySize.X - r)), Math.Clamp(_hub.Y, r, Math.Max(r, io.DisplaySize.Y - r))); _spoke = _chip = -1; _face = _faceUp = 0; _stale = false; _turn = 1; }
        _turn = Mx.MoveToward(_turn, 1, Dt * 5.5f); if (_turn >= 0.5f) _faceUp = _face; if (_horse && W.Nag == null) { _face = 0; _turn = 0; _spoke = -1; }
        if (held)
        {
            _wheel = Math.Min(1, _wheel + Dt * 9); if (ImGui.IsKeyPressed(ImGuiKey.E, false)) { _face = (_face + 1) % (W.Nag != null ? 3 : 2); _turn = 0; _spoke = -1; _stale = true; _since = io.MousePos; _sound?.Page(); }
            if (_stale && new Vector2(io.MousePos.X - _since.X, io.MousePos.Y - _since.Y).Length() > 9 * Ink.S) _stale = false; var d = new Vector2(io.MousePos.X - _hub.X, io.MousePos.Y - _hub.Y); var was = _spoke;
            // out past the rim are the rounds that fit the gun pointed at; between the holsters is the place for both
            var tau = MathF.Tau; float Off(float x) => MathF.Abs(MathF.IEEERemainder(x, tau)); var ang = MathF.Atan2(d.Y, d.X) + MathF.PI / 2; var lit = false; _chip = _stale ? _chip : -1;
            if (!_stale && _face == 0 && d.Length() > 224 * Ink.S && _spoke >= 0 && _spoke < Slices && Stocked(me, _spoke) && Armoury.Gun(Hung(_spoke)) is { } arm && Off(ang - _spoke * tau / Slices) < Fan * 2.2f) { lit = true; _chip = MathF.IEEERemainder(ang - _spoke * tau / Slices, tau) > 0 ? 1 : 0; if (_chip >= arm.Takes.Length) _chip = 0; }
            if (!_stale && _face == 0 && W.TwoHolsters && Vector2.Distance(d, Knot()) < 27 * Ink.S) { lit = true; _spoke = Pair; }
            if (!_stale && !lit) { if (d.Length() > 46 * Ink.S) { var a = MathF.Atan2(d.Y, d.X) + MathF.PI / 2; var n = Slices; _spoke = (int)MathF.Floor((a / MathF.Tau + 0.5f / n + 1) % 1 * n) % n; } else _spoke = -1; }
            for (var i = 0; i < Slices; i++) if (i < 9 && ImGui.IsKeyPressed(ImGuiKey._1 + i, false)) { _spoke = i; _stale = true; _since = io.MousePos; } if (_spoke != was) { _sweep = 0; if (_spoke >= 0) _sound?.Click(); } _sweep = Math.Min(1, _sweep + Dt * 11); if (_face == 0 && _spoke >= 0 && _spoke != Pair && io.MouseWheel != 0) Shuffle(_spoke, io.MouseWheel > 0 ? 1 : -1); if (_face == 0 && _spoke >= 0 && _spoke != Pair && ImGui.IsMouseClicked(ImGuiMouseButton.Right) && Stocked(me, _spoke) && Goods.IsGun(Hung(_spoke))) Swap(Hung(_spoke));
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left) && _spoke >= 0) { Choose(me, _spoke); if (_face != 0) { _spoke = -1; _stale = true; _since = io.MousePos; } } return true;
        }
        if (_wheel > 0) { if (_wheel > 0.3f && _spoke >= 0) { Choose(me, _spoke); _spoke = -1; } _wheel = Math.Max(0, _wheel - Dt * 8); } return false;
    }

    /// <summary>How far apart the kinds of round stand outside the rim, and where the knot between the holsters is.</summary>
    const float Fan = 0.19f; Vector2 Knot(float at = 197) { var a = 1.5f * MathF.Tau / KitTwo.Length - MathF.PI / 2; return new Vector2(MathF.Cos(a), MathF.Sin(a)) * at * Ink.S; }

    void WheelPage(Person me)
    {
        if (_wheel <= 0) return; var d = ImGui.GetForegroundDrawList(); var s = Ink.S; var e = 1 - MathF.Pow(1 - _wheel, 3); var back = _faceUp == 1; var nag = _faceUp == 2; var k = MathF.Abs(_turn * 2 - 1); k = k * k * (3 - 2 * k); var lean = (1 - k) * (_turn > 0.5f ? 0.5f : -0.5f); var grow = (0.75f + 0.25f * e) * (0.72f + 0.28f * k); var show = e * (0.15f + 0.85f * k);
        float r0 = 78 * s * grow, r1 = 218 * s * grow, mid = (r0 + r1) / 2, wide = r1 - r0; var kit = Spokes; var n = back ? Pockets.Length : nag ? Tack.Length : kit.Length; var io = ImGui.GetIO().DisplaySize; var sheet = back ? 0xE9E2CCu : nag ? 0xE6D6B8u : Ink.Sheet; var h0 = nag ? W.Nag : null; G On4(int i) => Tack[i].sling >= 0 ? World.SlungOn(h0, Tack[i].sling) : G.Count;
        bool Have(int i) => nag ? Tack[i].sling >= 0 ? On4(i) != G.Count || W.ToSling(Tack[i].sling) != G.Count : Tack[i].sling == -1 || W.Oats() != G.Count : back ? W.Holding(Pockets[i].item) > 0 : Stocked(me, i); bool Hot(int i) => i == _spoke || _spoke == Pair && !back && !nag && CanPair && i is 1 or 2; bool On(int i) => nag ? On4(i) != G.Count : back ? Pockets[i].item == Item.Mask && W.Me.Masked || Pockets[i].item == Item.Lamp && W.Me.Lamp : InHand(me, i); float Mid(int i) => i * MathF.Tau / n - MathF.PI / 2 + lean;
        d.AddRectFilled(Ink.F(0, 0), io, Ink.C(0x0A0604, 0.34f * e)); d.AddCircleFilled(Ink.F(_hub.X + 3 * s, _hub.Y + 7 * s), r1 + 6 * s, Ink.C(0x0A0604, 0.3f * e), 96);
        for (var i = 0; i < n; i++) { var a = Mid(i); var half = MathF.Tau / n / 2; var hot = Hot(i); var have = Have(i); d.PathArcTo(_hub, mid, a - half, a + half, 24); d.PathStroke(Ink.C(hot && have ? 0x9E2B22u : On(i) ? 0xD9C38Fu : sheet, (have ? 0.97f : 0.80f) * show), default, wide + (hot && have ? 12 * s * Mx.Smooth(0, 1, _sweep) : 0)); }
        for (var i = 0; i < n; i++) { var a = Mid(i) + MathF.PI / n; var c = new Vector2(MathF.Cos(a), MathF.Sin(a)); d.AddLine(Ink.F(_hub.X + c.X * r0, _hub.Y + c.Y * r0), Ink.F(_hub.X + c.X * r1, _hub.Y + c.Y * r1), Ink.C(Ink.Black, 0.55f * show), 1.4f * s); }
        d.AddCircle(_hub, r1, Ink.C(Ink.Black, 0.9f * e), 96, 3 * s); d.AddCircle(_hub, r1 - 6 * s, Ink.C(Ink.Black, 0.55f * e), 96, 1.1f * s); d.AddCircleFilled(_hub, r0, Ink.C(sheet, 0.99f * e), 64); d.AddCircle(_hub, r0, Ink.C(Ink.Black, 0.9f * e), 64, 2.4f * s);
        for (var i = 0; i < n; i++)
        {
            var a = Mid(i); var hot = Hot(i); var have = Have(i); float x = _hub.X + MathF.Cos(a) * mid, y = _hub.Y + MathF.Sin(a) * mid; var col = Ink.C(hot && have ? sheet : Ink.Black, (have ? 1 : 0.28f) * show); var size = (back ? 41 : 46) * s * (hot && have ? 1 + 0.14f * Mx.Smooth(0, 1, _sweep) : 1); string q;
            if (nag) { var at = Tack[i].sling; var g = On4(i); if (at == -1) Hoof(d, x, y - 9 * s, size, col, me.Riding >= 0); else if (at == -2) Sheaf(d, x, y - 9 * s, size, col); else if (g != G.Count) Icon(d, g, x, y - 9 * s, size, col); else if (at < 2) Icon(d, G.Rifle, x, y - 9 * s, size, Ink.C(Ink.Black, 0.16f * show)); else Holster(d, x, y - 9 * s, size, col); q = at == -1 ? me.Riding >= 0 ? "get down" : "mount" : at == -2 ? W.Oats() is var o && o != G.Count ? $"{Goods.Name(o).ToLowerInvariant()} x{me.Inv[(int)o]}" : "none" : g != G.Count ? at < 2 ? "long gun" : "small gun" : "empty"; }
            else if (back) { var (item, _, _) = Pockets[i]; Thing(d, item, x, y - 9 * s, size, col); q = item switch { Item.Mask => W.Me.Masked ? "take off" : "put on", Item.Lamp => W.Me.Lamp ? "put out" : "light", _ => have ? $"x{W.Holding(item)}" : "none" }; }
            else { var g = Hung(i); if (kit[i].Off && !have) Holster(d, x, y - 9 * s, size, col); else Icon(d, g, x, y - 9 * s, size, col); var all = Choices(i); var held = kit[i].Off ? all.Length - 1 : all.Length; if (held > 1) for (var j = 0; j < held; j++) d.AddCircleFilled(Ink.F(x + (j - (held - 1) / 2f) * 9 * s, y + 48 * s), 2.4f * s, all[kit[i].Off ? j + 1 : j] == g ? hot ? Ink.C(sheet, show) : Ink.C(Ink.Red, show) : col, 8); var inIt = kit[i].Off ? W.OffIn() : have ? W.LoadedIn(g) : 0; q = kit[i].Off && !have ? "empty" : g == G.Count ? "hands" : Goods.IsGun(g) ? $"{inIt} / {Math.Max(0, me.Inv[(int)W.Feed(me, g)] - inIt)}" : Goods.IsBlast(g) ? $"x{me.Inv[(int)g]}" : g == G.Matches ? $"{W.Me.Sticks + World.BoxFull * me.Inv[(int)g]} matches" : kit[i].Name.ToLowerInvariant().Replace("hunting ", ""); if (!have && !kit[i].Off) q = "none"; }
            var z = Ink.Size(Ink.Bold, 14.5f, q); d.AddText(Ink.Bold, 14.5f * s, Ink.F(x - z.X / 2, y + 27 * s), col, q);
        }
        string title, note; if (nag)
        {
            if (_spoke < 0) (title, note) = (h0?.Name ?? "Your horse", h0 == null ? "" : h0.Food < 0.35f ? "Hungry" : h0.Health < 50 ? "Hurt" : "Fed and rested"); else
            {
                var at = Tack[_spoke].sling; title = Tack[_spoke].name; var g = On4(_spoke); if (at == -1) (title, note) = me.Riding >= 0 ? ("Get down", "The horse stays where it is") : ("Mount", "Up into the saddle"); else if (at == -2) note = W.Oats() == G.Count ? "Hay, corn, greens or bread. You have none" : "A horse that has eaten goes farther";
                else { var mine = W.ToSling(at); if (g != G.Count) { title = Goods.Name(g); note = W.Room(g) > 0 ? "Take it down" : mine != G.Count ? $"Change it for the {Goods.Name(mine).ToLowerInvariant()}" : "You can carry no more"; } else note = mine == G.Count ? at < 2 ? "Room for a long gun" : "Room for a small gun" : $"Hang the {Goods.Name(mine).ToLowerInvariant()} here"; }
            }
        }
        else if (back) { if (_spoke >= 0) { (_, title, note) = Pockets[_spoke]; if (Pockets[_spoke].item == Item.Mask) note = W.Me.Masked ? "Bare your face, out of sight" : note; if (!Have(_spoke)) note = "You have none"; } else (title, note) = ("Your pockets", "Point at something"); } else if (_spoke == Pair || _spoke < 0 && W.Both) (title, note) = ("One in each hand", CanPair ? "Left button for the left hand, right button for the right" : "Hang a gun in both holsters first"); else
        {
            var at = _spoke >= 0 ? _spoke : Enumerable.Range(0, kit.Length).FirstOrDefault(q => InHand(me, q)); title = kit[at].Name; note = kit[at].Note; var hg = Hung(at); if (kit[at].Off && hg == G.Count) note = Choices(at).Length > 1 ? "Scroll to hang a gun in it" : "Buy another sidearm to hang in it"; else if (!Stocked(me, at)) note = kit[at].Off || RackOf(kit[at]) != 0 || !Has(me, hg) ? "You do not own one" : "It hangs in your second holster"; else if (Goods.IsGun(hg)) { title = Goods.Name(hg); note = Choices(at).Length > (kit[at].Off ? 2 : 1) && _spoke >= 0 ? "Scroll for another" : About(hg); } else if (hg is G.Throw or G.Broadaxe || RackOf(kit[at]) >= 4) { title = hg == G.Tools ? "Axe" : Goods.Name(hg); note = Choices(at).Length > 1 && _spoke >= 0 && _sweep <= 0 && (int)(ImGui.GetTime() * 0.4) % 2 == 0 ? "Scroll for the other" : hg == G.Throw ? $"{me.Inv[(int)hg]} of them. Silent, and good to twenty metres" : hg == G.Broadaxe ? "Slow and heavy. Nothing stands up to it twice" : hg == G.Matches ? $"{W.Me.Sticks + World.BoxFull * me.Inv[(int)G.Matches]} left. Click to strike one and hold it to whatever is in front of you" : kit[at].Note; }
        }
        var ty = _hub.Y - 30 * s; foreach (var l in Ink.Lines(title, Ink.Head, 20, 130 * s)) { var z = Ink.Size(Ink.Head, 20, l); d.AddText(Ink.Head, 20 * s, Ink.F(_hub.X - z.X / 2, ty), Ink.C(Ink.Black, show), l); ty += 21 * s; } ty += 3 * s; foreach (var l in Ink.Lines(note, Ink.Italic, 13.5f, 128 * s)) { var z = Ink.Size(Ink.Italic, 13.5f, l); d.AddText(Ink.Italic, 13.5f * s, Ink.F(_hub.X - z.X / 2, ty), Ink.C(Ink.Faded, show), l); ty += 14 * s; }
        if (!back && !nag && k > 0.6f)
        {
            // two arrows between the holsters: a gun in each hand
            if (W.TwoHolsters) { var o = Knot(197 * grow); var c = Ink.F(_hub.X + o.X, _hub.Y + o.Y); var on = W.Both; var hot = _spoke == Pair; var can = CanPair; d.AddCircleFilled(c, 20 * s, Ink.C(hot && can ? 0x9E2B22u : on ? 0xD9C38Fu : sheet, show), 32); d.AddCircle(c, 20 * s, Ink.C(Ink.Black, (can ? 0.9f : 0.4f) * show), 32, 2 * s); var t = new Vector2(-o.Y, o.X) / MathF.Max(1, o.Length()); var u = o / MathF.Max(1, o.Length()); var ac = Ink.C(hot && can ? sheet : Ink.Black, (can ? 1 : 0.35f) * show); foreach (var g in new[] { -1f, 1f }) { float2 A(float f, float r) => Ink.F(c.X + (t.X * f * g + u.X * r) * s, c.Y + (t.Y * f * g + u.Y * r) * s); d.AddLine(A(1.5f, 0), A(8, 0), ac, 3 * s); d.AddTriangleFilled(A(14.5f, 0), A(7, -6), A(7, 6), ac); } }
            // the rounds that fit, out past the rim
            if (_spoke >= 0 && _spoke != Pair && Stocked(me, _spoke) && Armoury.Gun(Hung(_spoke)) is { } arm) for (var i = 0; i < arm.Takes.Length; i++)
            {
                var round = arm.Takes[i]; var a = Mid(_spoke) + (i == 0 ? -Fan : Fan); var n2 = me.Inv[(int)round]; var on = W.Feed(me, arm.Id) == round; var hot = _chip == i; var label = Armoury.Load(round).Short; var lz = Ink.Size(Ink.Bold, 14, label).X; var w = MathF.Max(98 * s, lz + 44 * s); var h = 40 * s; var cx = _hub.X + MathF.Cos(a) * (232 * s + w * 0.5f * MathF.Abs(MathF.Cos(a)) + 18 * s); var cy = _hub.Y + MathF.Sin(a) * 262 * s; if (MathF.Abs(MathF.Cos(a)) > 0.8f) cy = _hub.Y + MathF.Sin(Mid(_spoke)) * 262 * s + (i == 0 == MathF.Cos(a) > 0 ? -23 : 23) * s;
                float x = cx - w / 2, y = cy - h / 2; d.AddRectFilled(Ink.F(x + 2 * s, y + 4 * s), Ink.F(x + w + 2 * s, y + h + 4 * s), Ink.C(0x0A0604, 0.3f * show), 6 * s); d.AddRectFilled(Ink.F(x, y), Ink.F(x + w, y + h), Ink.C(hot && n2 > 0 ? 0x9E2B22u : on ? 0xD9C38Fu : Ink.Sheet, (n2 > 0 ? 0.98f : 0.8f) * show), 6 * s); d.AddRect(Ink.F(x, y), Ink.F(x + w, y + h), Ink.C(Ink.Black, (n2 > 0 ? 0.9f : 0.4f) * show), 6 * s, default, (on ? 2.4f : 1.4f) * s); var ink = Ink.C(hot && n2 > 0 ? Ink.Sheet : Ink.Black, (n2 > 0 ? 1 : 0.4f) * show); Cartridge(d, round, x + 17 * s, y + h / 2, 27 * s, (n2 > 0 ? 1 : 0.4f) * show); d.AddText(Ink.Bold, 14 * s, Ink.F(x + 33 * s, y + 4 * s), ink, label); d.AddText(Ink.Italic, 13.5f * s, Ink.F(x + 33 * s, y + 20 * s), ink, n2 == 0 ? "none" : on ? $"{n2}, in use" : $"{n2}");
            }
        }
        // the two names over it, and the key that goes between them
        { var tabs = W.Nag != null ? new[] { "Weapons & tools", "Items", "Horse" } : ["Weapons & tools", "Items"]; var gap = 46 * s; var ws = tabs.Select(t => Ink.Size(Ink.Bold, 17, t).X).ToArray(); var all = ws.Sum() + gap * (tabs.Length - 1); var y = _hub.Y - 312 * s; var x = _hub.X - all / 2; if (y < 12 * s) y = _hub.Y + 292 * s; Ink.Sheet_(d, x - 20 * s, y - 9 * s, all + 40 * s, 38 * s, e, false); void Tab(string q, float tx, float tw, bool on) { d.AddText(Ink.Bold, 17 * s, Ink.F(tx, y), Ink.C(on ? Ink.Red : Ink.Faded, e), q); if (on) d.AddLine(Ink.F(tx, y + 22 * s), Ink.F(tx + tw, y + 22 * s), Ink.C(Ink.Red, e), 2 * s); } var kx = 0f; for (var i = 0; i < tabs.Length; i++) { Tab(tabs[i], x, ws[i], _face == i); x += ws[i] + gap; if (i == Math.Min(_face, tabs.Length - 2)) kx = x - gap / 2; } d.AddRectFilled(Ink.F(kx - 11 * s, y - 1 * s), Ink.F(kx + 11 * s, y + 21 * s), Ink.C(Ink.Black, e), 3 * s); d.AddText(Ink.Bold, 16 * s, Ink.F(kx - Ink.Size(Ink.Bold, 16, "E").X / 2, y + 1 * s), Ink.C(Ink.Sheet, e), "E"u8); }
    }

    /// <summary>A horseshoe, or a boot stepping down.</summary>
    static void Hoof(ImDrawListPtr d, float x, float y, float size, uint c, bool down)
    {
        var r = size * 0.9f; d.PathArcTo(Ink.F(x, y - 0.06f * r), 0.52f * r, MathF.PI * 0.62f, MathF.PI * 2.38f, 28); d.PathStroke(c, default, 0.24f * r); var gap = (c & 0x00FFFFFF) == (Ink.C(Ink.Black) & 0x00FFFFFF) ? Ink.C(Ink.Sheet, (c >> 24) / 255f) : Ink.C(0x9E2B22, (c >> 24) / 255f);
        for (var i = 0; i < 6; i++) { var a = MathF.PI * (0.80f + i * 0.28f); d.AddCircleFilled(Ink.F(x + MathF.Cos(a) * 0.52f * r, y - 0.06f * r + MathF.Sin(a) * 0.52f * r), 0.05f * r, gap, 8); } var w = down ? 1 : -1; var py = y + (down ? 0.10f : -0.10f) * r; d.AddTriangleFilled(Ink.F(x, py + 0.24f * w * r), Ink.F(x - 0.2f * r, py - 0.06f * w * r), Ink.F(x + 0.2f * r, py - 0.06f * w * r), c);
    }
    /// <summary>A sheaf of hay.</summary>
    static void Sheaf(ImDrawListPtr d, float x, float y, float size, uint c)
    {
        var r = size * 0.95f; for (var i = -3; i <= 3; i++) { var top = i * 0.19f; var foot = i * 0.13f; d.AddLine(Ink.F(x + top * r, y - (0.72f - MathF.Abs(i) * 0.05f) * r), Ink.F(x + i * 0.05f * r, y + 0.08f * r), c, 0.085f * r); d.AddLine(Ink.F(x + i * 0.05f * r, y + 0.08f * r), Ink.F(x + foot * r, y + 0.66f * r), c, 0.075f * r); d.AddCircleFilled(Ink.F(x + top * r, y - (0.72f - MathF.Abs(i) * 0.05f) * r), 0.085f * r, c, 8); }
        d.AddRectFilled(Ink.F(x - 0.24f * r, y), Ink.F(x + 0.24f * r, y + 0.16f * r), c, 0.05f * r);
    }

    /// <summary>What comes out of a pocket, drawn the same way as the tools.</summary>
    static void Thing(ImDrawListPtr d, Item i, float x, float y, float size, uint c)
    {
        var r = size * 0.95f; float2 P(float a, float b) => Ink.F(x + a * r, y + b * r); void L(float a, float b, float e, float f, float t) => d.AddLine(P(a, b), P(e, f), c, t * r); void Fill(params (float a, float b)[] q) { var v = new float2[q.Length]; for (var n = 0; n < q.Length; n++) v[n] = P(q[n].a, q[n].b); d.AddConcavePolyFilled(v, c); } void Arc(float a, float b, float rad, float from, float to, float t) { d.PathArcTo(P(a, b), rad * r, from, to, 18); d.PathStroke(c, default, t * r); } var gap = (c & 0x00FFFFFF) == (Ink.C(Ink.Black) & 0x00FFFFFF) ? Ink.C(Ink.Sheet, (c >> 24) / 255f) : Ink.C(0x9E2B22, (c >> 24) / 255f);
        switch (i)
        {
            case Item.Mask: Fill((-0.78f, -0.42f), (0, -0.56f), (0.78f, -0.42f), (0.66f, -0.02f), (0.06f, 0.72f), (-0.06f, 0.72f), (-0.66f, -0.02f)); L(-0.74f, -0.36f, -0.98f, -0.10f, 0.12f); L(0.74f, -0.36f, 0.98f, -0.10f, 0.12f); foreach (var (a, b) in new[] { (-0.40f, -0.20f), (0f, -0.28f), (0.40f, -0.20f), (-0.20f, 0.08f), (0.20f, 0.08f), (0f, 0.34f) }) d.AddCircleFilled(P(a, b), 0.065f * r, gap, 10); break;
            case Item.Food: d.AddCircleFilled(P(-0.22f, -0.14f), 0.46f * r, c, 28); Fill((-0.02f, 0.28f), (0.22f, 0.04f), (0.64f, 0.46f), (0.50f, 0.60f)); d.AddCircleFilled(P(0.70f, 0.50f), 0.13f * r, c, 14); d.AddCircleFilled(P(0.54f, 0.66f), 0.13f * r, c, 14); Arc(-0.26f, -0.18f, 0.28f, 3.4f, 4.9f, 0.07f); d.PathArcTo(P(-0.24f, -0.16f), 0.28f * r, 3.5f, 4.8f, 12); d.PathStroke(gap, default, 0.06f * r); break;
            case Item.Coffee: Fill((-0.56f, -0.18f), (0.40f, -0.18f), (0.32f, 0.62f), (-0.48f, 0.62f)); Arc(0.42f, 0.14f, 0.24f, -1.4f, 1.6f, 0.09f); foreach (var o in new[] { -0.32f, -0.06f, 0.20f }) for (var q = 0; q < 6; q++) L(o + 0.07f * MathF.Sin(q * 1.1f), -0.30f - q * 0.09f, o + 0.07f * MathF.Sin((q + 1) * 1.1f), -0.39f - q * 0.09f, 0.055f); break;
            case Item.Whiskey: Fill((-0.11f, -0.86f), (0.11f, -0.86f), (0.11f, -0.42f), (0.30f, -0.18f), (0.30f, 0.74f), (-0.30f, 0.74f), (-0.30f, -0.18f), (-0.11f, -0.42f)); d.AddRectFilled(P(-0.21f, 0.02f), P(0.21f, 0.44f), gap); L(-0.12f, 0.16f, 0.12f, 0.16f, 0.05f); L(-0.12f, 0.30f, 0.12f, 0.30f, 0.05f); break;
            case Item.Tobacco: Fill((-0.78f, -0.20f), (-0.28f, -0.20f), (-0.32f, 0.46f), (-0.44f, 0.56f), (-0.62f, 0.56f), (-0.74f, 0.46f)); Fill((-0.40f, 0.30f), (-0.10f, 0.34f), (0.50f, -0.08f), (0.92f, -0.14f), (0.92f, -0.02f), (0.54f, 0.06f), (-0.06f, 0.52f), (-0.44f, 0.52f)); for (var q = 0; q < 6; q++) L(-0.53f + 0.09f * MathF.Sin(q * 1.0f), -0.30f - q * 0.09f, -0.53f + 0.09f * MathF.Sin(q + 1f), -0.39f - q * 0.09f, 0.055f); break;
            case Item.Medicine: d.AddRectFilled(P(-0.17f, -0.80f), P(0.17f, -0.56f), c, 0.05f * r); Fill((-0.13f, -0.54f), (0.13f, -0.54f), (0.40f, -0.28f), (0.40f, 0.72f), (-0.40f, 0.72f), (-0.40f, -0.28f)); d.AddRectFilled(P(-0.085f, -0.10f), P(0.085f, 0.52f), gap); d.AddRectFilled(P(-0.28f, 0.12f), P(0.28f, 0.30f), gap); break;
            case Item.Clothes: Fill((-0.26f, -0.66f), (0, -0.46f), (0.26f, -0.66f), (0.52f, -0.54f), (0.94f, -0.08f), (0.68f, 0.14f), (0.46f, -0.10f), (0.46f, 0.70f), (-0.46f, 0.70f), (-0.46f, -0.10f), (-0.68f, 0.14f), (-0.94f, -0.08f), (-0.52f, -0.54f)); d.AddLine(P(0, -0.42f), P(0, 0.68f), gap, 0.045f * r); foreach (var q in new[] { -0.2f, 0.06f, 0.32f }) d.AddCircleFilled(P(0.09f, q), 0.04f * r, gap, 8); break;
            default: Arc(0, -0.44f, 0.30f, MathF.PI, MathF.Tau, 0.06f); d.AddRectFilled(P(-0.22f, -0.50f), P(0.22f, -0.36f), c, 0.04f * r); d.AddRectFilled(P(-0.34f, -0.36f), P(0.34f, -0.24f), c, 0.03f * r); d.AddRect(P(-0.28f, -0.24f), P(0.28f, 0.46f), c, 0.08f * r, default, 0.07f * r); d.AddRectFilled(P(-0.38f, 0.46f), P(0.38f, 0.70f), c, 0.05f * r); Fill((0, -0.14f), (0.12f, 0.14f), (0.09f, 0.32f), (-0.09f, 0.32f), (-0.12f, 0.14f)); break;
        }
    }

    /// <summary>The sight over the pointer, and the panel that says what is in the gun.</summary>
    void Sights(Person me)
    {
        var d = ImGui.GetForegroundDrawList(); var s = Ink.S; var io = ImGui.GetIO(); var g = me.Weapon; var gun = Goods.IsGun(g); var free = !io.WantCaptureMouse && Page == Leaf.None && W.Conv == null && _wheel <= 0 && Scene.Placing == null && _lay == null && me.Alive && me.Pose != Pose.Sleep;
        _ready = Mx.MoveToward(_ready, me.Drawn && free ? 1 : 0, Dt * 7); if (W.HitCount != _hitSeen) { _hitSeen = W.HitCount; _hitT = 0.32f; _hitKilled = W.HitKilled; } _hitT = Math.Max(0, _hitT - Dt);
        if (_ready > 0.01f && g != G.Count)
        {
            if (free) ImGui.SetMouseCursor(ImGuiMouseCursor.None); var m = io.MousePos; var v = Scene.View; var perM = v.H / (2 * v.HalfH); var aim = W.Ctl.AimAt - me.Pos; var dist = aim.Length(); var st = gun ? W.Stats(me, g) : default; var both = gun && W.Both; var reach = gun ? (both ? MathF.Max(st.range, W.Stats(me, W.OffGun).range) : st.range) : g == G.Dynamite ? 17 : 1.9f; var far = dist > reach; var a = _ready; var dark = Ink.C(0x120C08, 0.8f * a); var pale = Ink.C(far ? 0xD8543Eu : 0xFBF3DCu, a);
            var z0 = W.StandHeight(me.X, me.Y, me.In, me.Level) + 1.2f; var dir = dist > 0.01f ? aim / dist : new Vector2(1, 0);
            if (gun)
            {
                // the line of fire, up to whatever stops it
                if (W.Ctl.Aim && !me.Reloading)
                {
                    var stop = MathF.Min(reach, MathF.Max(dist, 2)); for (var t = 1.2f; t < stop; t += 0.5f) if (me.In < 0 && (W.Block[World.Idx(me.X + dir.X * t, me.Y + dir.Y * t)] & (byte)Blk.Wall) != 0) { stop = t; break; }
                    var rise = W.Ctl.AimZ != 0 ? (W.Ctl.AimZ - z0) / MathF.Max(1, dist) : 0; for (var t = 1.6f; t < stop - 0.4f; t += 1.1f) { var p = v.Project(new(me.X + dir.X * t, me.Y + dir.Y * t, z0 + rise * t)); var q = v.Project(new(me.X + dir.X * (t + 0.5f), me.Y + dir.Y * (t + 0.5f), z0 + rise * (t + 0.5f))); d.AddLine(Ink.F(p.X, p.Y), Ink.F(q.X, q.Y), Ink.C(0x120C08, 0.45f * a), 5 * s); d.AddLine(Ink.F(p.X, p.Y), Ink.F(q.X, q.Y), Ink.C(0xFFE9A8, 0.85f * a), 2.4f * s); }
                }
                var spread = st.spread * W.Loose * 1.5f; var r = Math.Clamp(MathF.Tan(MathF.Min(1, spread)) * MathF.Max(2, dist) * perM, 8 * s, 120 * s);
                if (me.Reloading) { var k = Mx.Sat(me.ReloadFor <= 0 ? 1 : 1 - me.Cooldown / me.ReloadFor); d.AddCircle(m, 19 * s, Ink.C(0x120C08, 0.72f * a), 40, 9 * s); d.PathArcTo(m, 19 * s, -MathF.PI / 2, -MathF.PI / 2 + MathF.Tau * k, 40); d.PathStroke(Ink.C(0xF2BE4E, a), default, 5 * s); d.AddCircleFilled(m, 2.2f * s, pale, 12); }
                else for (var i = 0; i < 4; i++) { var c = new Vector2(i == 0 ? 1 : i == 1 ? -1 : 0, i == 2 ? 1 : i == 3 ? -1 : 0); Vector2 p = new(m.X + c.X * r, m.Y + c.Y * r), q = new(m.X + c.X * (r + 15 * s), m.Y + c.Y * (r + 15 * s)); d.AddLine(Ink.F(p.X - c.X * 1.6f * s, p.Y - c.Y * 1.6f * s), Ink.F(q.X + c.X * 1.6f * s, q.Y + c.Y * 1.6f * s), dark, 7 * s); d.AddLine(Ink.F(p.X, p.Y), Ink.F(q.X, q.Y), pale, 3.6f * s); }
                d.AddCircleFilled(m, 4.2f * s, dark, 16); d.AddCircleFilled(m, 2.5f * s, pale, 16); if (Goods.IsScatter(g) && !me.Reloading) d.AddCircle(m, r, Ink.C(0xFBF3DC, 0.5f * a), 40, 1.3f * s);
                if (W.Ctl.Head >= 0 && W.P(W.Ctl.Head) is { } skull && Scene.HeadOf(skull) is { } crown && !far) { var hc = v.Project(crown - new Vector3(0, 0, 0.32f)); d.AddCircle(Ink.F(hc.X, hc.Y), MathF.Max(9 * s, 0.2f * perM), Ink.C(0x120C08, 0.6f * a), 28, 4.4f * s); d.AddCircle(Ink.F(hc.X, hc.Y), MathF.Max(9 * s, 0.2f * perM), Ink.C(0xE8543C, a), 28, 2.2f * s); }
                if (me.Loaded == 0 && !me.Reloading || both && W.OffIn() == 0 && !W.OffLoading) { var q = World.Rounds(me, me.Loaded == 0 ? g : W.OffGun) > 0 ? "R to load" : $"no {Goods.Name(W.Feed(me, me.Loaded == 0 ? g : W.OffGun)).ToLowerInvariant()}"; var z = Ink.Size(Ink.Bold, 15, q); Ink.Over(d, q, Ink.Bold, 15, m.X - z.X / 2, m.Y + r + 18 * s, 0xE8725C, a); }
            }
            else if (g == G.Throw)
            {
                var d0 = Vector2.Distance(me.Pos, W.Ctl.AimAt); var wide = d0 > 20; var r = Math.Clamp((0.01f + 0.018f * W.Loose) * MathF.Max(2, d0) * Vector2.Distance(v.Project(new(W.Ctl.AimAt, 0)), v.Project(new(W.Ctl.AimAt + new Vector2(1, 0), 0))), 7 * s, 60 * s); d.AddCircle(m, r, dark, 32, 6 * s); d.AddCircle(m, r, wide ? Ink.C(0xE8725C, a) : pale, 32, 2.4f * s); d.AddLine(Ink.F(m.X, m.Y - r - 9 * s), Ink.F(m.X, m.Y - r + 1 * s), pale, 2.6f * s); d.AddCircleFilled(m, 2.5f * s, pale, 12);
                if (wide) { var z = Ink.Size(Ink.Bold, 15, "too far"); Ink.Over(d, "too far", Ink.Bold, 15, m.X - z.X / 2, m.Y + r + 12 * s, 0xE8725C, a); }
            }
            else if (g is G.Blaster or G.Charge || g == G.Dynamite && W.Ctl.Run)
            {
                var spot = W.SetAt(g == G.Blaster); d.AddCircle(m, 13 * s, dark, 32, 7 * s); if (W.Planting > 0) { d.PathArcTo(m, 13 * s, -MathF.PI / 2, -MathF.PI / 2 + MathF.Tau * W.Planting, 32); d.PathStroke(Ink.C(0xF2BE4E, a), default, 4 * s); } else d.AddCircle(m, 13 * s, pale, 32, 2.4f * s); d.AddCircleFilled(m, 2.5f * s, pale, 12);
                var q = !W.Ctl.Run ? "Shift to set it down" : g == G.Blaster ? "Hold the left button to set it down here" : spot.Side < 4 ? "Hold the left button to fix it to the wall" : "Hold the left button to lay it on the ground"; var z = Ink.Size(Ink.Bold, 15, q); Ink.Over(d, q, Ink.Bold, 15, m.X - z.X / 2, m.Y + 26 * s, 0xFBF3DC, a);
            }
            else if (g == G.Dynamite)
            {
                var land = W.Landing(W.Ctl.AimAt); float Low(float x, float y) => W.StandHeight(x, y, me.In, me.Level); var zl = Low(land.X, land.Y) + 0.05f; var pts = new float2[33]; for (var ring = 0; ring < 2; ring++) { var rr = ring == 0 ? 4.6f : 0.5f; for (var i = 0; i <= 32; i++) { var q = v.Project(new(land.X + MathF.Cos(i * MathF.Tau / 32) * rr, land.Y + MathF.Sin(i * MathF.Tau / 32) * rr, zl)); pts[i] = Ink.F(q.X, q.Y); } d.AddPolyline(pts, Ink.C(0xE8725C, 0.85f * a), default, 2.2f * s); }
                for (var i = 0; i < 14; i++) { Vector3 At(float t) { var p = Vector2.Lerp(me.Pos, land, t); return new(p, Low(p.X, p.Y) + 1.3f * (1 - t) + MathF.Sin(t * MathF.PI) * 2.6f); } var p0 = v.Project(At(i / 14f)); var p1 = v.Project(At((i + 0.5f) / 14f)); d.AddLine(Ink.F(p0.X, p0.Y), Ink.F(p1.X, p1.Y), Ink.C(0xFBF3DC, 0.6f * a), 2 * s); }
            }
            else if (g is G.Kerosene or G.Matches)
            {
                d.AddCircle(m, 11 * s, dark, 28, 6 * s); d.AddCircle(m, 11 * s, pale, 28, 2.4f * s); if (g == G.Kerosene) { d.PathArcTo(m, 11 * s, -MathF.PI / 2, -MathF.PI / 2 + MathF.Tau * Mx.Sat(W.Me.Can / World.CanFull), 28); d.PathStroke(Ink.C(0xF2BE4E, a), default, 4 * s); } d.AddCircleFilled(m, 2.5f * s, g == G.Matches ? Ink.C(0xF2843E, a) : pale, 12);
                if (g == G.Kerosene && !W.Spilling || g == G.Matches && me.Cooldown <= 0) { var q = me.Riding >= 0 || me.Driving >= 0 ? "Not from up here" : g == G.Kerosene ? "Hold to pour" : "Click to strike a match"; var z = Ink.Size(Ink.Bold, 15, q); Ink.Over(d, q, Ink.Bold, 15, m.X - z.X / 2, m.Y + 22 * s, 0xFBF3DC, 0.85f * a); }
            }
            else { d.AddCircle(m, 10 * s, dark, 28, 6 * s); d.AddCircle(m, 10 * s, pale, 28, 3 * s); d.AddCircleFilled(m, 2.5f * s, pale, 12); }
            // who is under the sight
            Person who = null; var near = 26 * s; foreach (var p in W.PeopleNear(W.Ctl.AimAt.X, W.Ctl.AimAt.Y, 4)) if (!p.IsPlayer && p.Alive && p.In == me.In && p.Level == me.Level && Scene.HeadOf(p) is { } h) { var q = v.Project(h - new Vector3(0, 0, 0.7f)); var dd = Vector2.Distance(q, new(m.X, m.Y)); if (dd < near) { near = dd; who = p; } }
            if (who != null && gun) { var q = me.Rels.TryGetValue(who.Id, out var rel) && rel.Met > 0 ? who.Name : W.Describe(who); if (who.Bounty >= 1500) q += $", wanted for {Goods.Money(who.Bounty)}"; var z = Ink.Size(Ink.Bold, 15.5f, q); Ink.Over(d, q, Ink.Bold, 15.5f, m.X - z.X / 2, m.Y - 58 * s, who.Bounty >= 1500 ? 0xE8B04Au : 0xFBF3DCu, a); }
        }
        if (_hitT > 0) { var m = io.MousePos; var k = _hitT / 0.32f; var r = (8 + (1 - k) * 7) * s; var c = Ink.C(_hitKilled ? 0xE03A2Au : 0xFFFFFFu, k); foreach (var (i, j) in new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) }) d.AddLine(Ink.F(m.X + i * r, m.Y + j * r), Ink.F(m.X + i * (r + 9 * s), m.Y + j * (r + 9 * s)), c, (_hitKilled ? 3.6f : 2.4f) * s); }
        Coil(me); Rounds(me, g, gun);
    }

    /// <summary>How much wire is left on the coil while it is being paid out.</summary>
    void Coil(Person me) { if (W.Paying is not { } w || Page != Leaf.None) return; var d = ImGui.GetForegroundDrawList(); var s = Ink.S; var left = me.Inv[(int)G.Wire] * World.Coil - w.Length; var q = $"{w.Length:0} m of wire out, {left:0} m left. Fix it to a charge or the machine."; var io = ImGui.GetIO().DisplaySize; var z = Ink.Size(Ink.Bold, 16, q); Ink.Over(d, q, Ink.Bold, 16, (io.X - z.X) / 2, 30 * s, left < 3 ? 0xE8725Cu : 0xFBF3DCu, 1); }
    /// <summary>The panel in the corner: the tool in hand or on the belt, and every round that is in it.</summary>
    void Rounds(Person me, G g, bool gun)
    {
        if (Page is not (Leaf.None or Leaf.Map) || W.Conv != null || me.Pose == Pose.Sleep) return; var d = ImGui.GetBackgroundDrawList(); var s = Ink.S; var io = ImGui.GetIO().DisplaySize; var both = gun && W.Both; float w = 330 * s, h = (both ? 166 : gun ? 110 : 92) * s, x = io.X - w - 22 * s, y = io.Y - h - 22 * s; var shown = me.Drawn ? 1 : 0.86f; Ink.Sheet_(d, x, y, w, h, shown); var ink = Ink.C(Ink.Black, shown); float tx = x + 108 * s, ty = y + 13 * s;
        // one gun: its name, what is in it, and what that is
        void Row(G q, int had, bool loading, float k, string hand)
        {
            Icon(d, q, x + 56 * s, ty + 27 * s, 42 * s, ink); d.AddText(Ink.Bold, 18 * s, Ink.F(tx, ty), ink, Goods.Name(q)); if (hand != null) { var hz = Ink.Size(Ink.Italic, 13.5f, hand).X; d.AddText(Ink.Italic, 13.5f * s, Ink.F(x + w - 20 * s - hz, ty + 3 * s), Ink.C(Ink.Faded, shown), hand); } var mag = Armoury.Gun(q).Mag; var feed = W.Feed(me, q); var have = me.Inv[(int)feed]; var full = Math.Min(mag, have); if (loading) had = (int)Mx.Lerp(hand == "left" ? W.OffFrom : me.ReloadFrom, full, k); var ry = ty + 24 * s; var shell = Goods.IsScatter(q); var step = MathF.Min(shell ? 20 : 15, 128f / mag); var bw = MathF.Min(shell ? 13 : 9, step - 3) * s;
            for (var i = 0; i < mag; i++) { var bx = tx + i * step * s; var (hull, tip) = Colours(feed); if (i < had) { d.AddRectFilled(Ink.F(bx, ry + 5 * s), Ink.F(bx + bw, ry + 17 * s), Ink.C(hull, shown), 1.5f * s); d.AddRectFilled(Ink.F(bx + bw * 0.15f, ry), Ink.F(bx + bw * 0.85f, ry + 6 * s), Ink.C(tip, shown), 2.5f * s); } d.AddRect(Ink.F(bx, ry), Ink.F(bx + bw, ry + 17 * s), Ink.C(Ink.Black, i < had ? 0.85f : 0.35f), 2 * s, default, 1.1f * s); }
            var spare = $"{Math.Max(0, have - (loading ? full : had))}"; var z = Ink.Size(Ink.Head, 21, spare); d.AddText(Ink.Head, 21 * s, Ink.F(x + w - 20 * s - z.X, ry - 2 * s), have == 0 ? Ink.C(Ink.Red, shown) : ink, spare); d.AddText(Ink.Italic, 14.5f * s, Ink.F(tx, ry + 20 * s), Ink.C(Ink.Black, 0.8f * shown), Armoury.Load(feed).Short);
        }
        if (gun) { Row(g, me.Loaded, me.Reloading, Mx.Sat(1 - me.Cooldown / Math.Max(0.01f, me.ReloadFor)), both ? "right" : null); ty += 62 * s; if (both) { Row(W.OffGun, W.OffIn(), W.OffLoading, Mx.Sat(1 - W.OffWait / Math.Max(0.01f, W.OffFor)), "left"); ty += 62 * s; } }
        else { Icon(d, g, x + 56 * s, y + 46 * s, 44 * s, ink); d.AddText(Ink.Bold, 18 * s, Ink.F(tx, y + 15 * s), ink, g == G.Count ? "Empty hands" : Array.Find(Kit, k => k.Good == g).Name ?? Goods.Name(g)); if (g == G.Throw) { d.AddText(Ink.Body, 16 * s, Ink.F(tx, y + 38 * s), ink, me.Inv[(int)g] == 1 ? "the last one" : $"{me.Inv[(int)g]} in the belt"); } ty = y + 39 * s; if (g == G.Throw) ty += 22 * s; if (Goods.IsBlast(g)) { d.AddText(Ink.Body, 16 * s, Ink.F(tx, ty - 1 * s), ink, $"{me.Inv[(int)g]} {(g == G.Charge ? "in hand, each worth three sticks" : me.Inv[(int)g] == 1 ? "stick" : "sticks")}"); ty += 22 * s; } }
        if (g == G.Kerosene) { var k = Mx.Sat(W.Me.Can / World.CanFull); d.AddRectFilled(Ink.F(tx, ty + 3 * s), Ink.F(tx + 150 * s, ty + 13 * s), Ink.C(Ink.Shade, 0.5f * shown), 3 * s); if (k > 0.01f) d.AddRectFilled(Ink.F(tx, ty + 3 * s), Ink.F(tx + 150 * s * k, ty + 13 * s), Ink.C(0xB98A34, shown), 3 * s); d.AddRect(Ink.F(tx, ty + 3 * s), Ink.F(tx + 150 * s, ty + 13 * s), Ink.C(Ink.Black, 0.8f * shown), 3 * s, default, 1.1f * s); var more = me.Inv[(int)g]; if (more > 0) d.AddText(Ink.Body, 15 * s, Ink.F(tx + 158 * s, ty - 1 * s), ink, k > 0.01f ? $"+{more}" : more == 1 ? "a full can" : $"{more} cans"); ty += 17 * s; } else if (g == G.Matches) { var n = W.Me.Sticks > 0 ? W.Me.Sticks : World.BoxFull; for (var i = 0; i < World.BoxFull; i++) { var bx = tx + i * 6.3f * s; var on = i < n; d.AddLine(Ink.F(bx, ty + 4 * s), Ink.F(bx, ty + 14 * s), Ink.C(0xC8A870, on ? shown : 0.2f), 1.8f * s); if (on) d.AddCircleFilled(Ink.F(bx, ty + 3 * s), 2 * s, Ink.C(0x9E2B22, shown), 8); } var more = me.Inv[(int)g] - (W.Me.Sticks > 0 ? 0 : 1); if (more > 0) d.AddText(Ink.Body, 15 * s, Ink.F(tx + 158 * s, ty - 1 * s), ink, $"+{more}"); ty += 17 * s; }
        var say = g == G.Count ? "Hold Tab to choose" : me.Reloading || both && W.OffLoading ? "Loading" : me.Drawn ? g == G.Kerosene ? W.Spilling ? "Pouring" : "Hold the left button to pour" : "Ready" : g == G.Kerosene ? "By your side. Click to take it" : g == G.Matches ? "In your pocket. Click to take them" : both ? "Holstered. Click to draw both" : g == G.Derringer ? "Up your sleeve. Click to draw" : Goods.IsRifle(g) || Goods.IsScatter(g) || Goods.Hews(g) ? "On your back. Click to take it" : g == G.Dynamite ? "In your coat. Click to take it" : g is G.Knife or G.Throw ? "Sheathed. Click to draw" : "Holstered. Click to draw"; d.AddText(Ink.Italic, 15 * s, Ink.F(tx, ty + 2 * s), Ink.C(me.Drawn ? Ink.Red : Ink.Faded, shown), say);
        if (me.Drawn && W.Idle > 0.4f) { var k = 1 - W.Idle / World.PutAway; d.AddRectFilled(Ink.F(tx, y + h - 11 * s), Ink.F(tx + (w - 128 * s) * k, y + h - 8.5f * s), Ink.C(Ink.Red, 0.8f)); }
    }

    /// <summary>The case and the ball of a round, as they look in the hand.</summary>
    static (uint hull, uint tip) Colours(G g) => g switch { G.Shells => (0x9E2B22, 0xB98A34), G.Slugs => (0x3E5A34, 0x6B6A66), G.Soft => (0xB98A34, 0x8E8A84), G.Swift => (0xB98A34, 0xB4683A), G.Nine => (0xC49A46, 0xA86A3C), _ => (0xB98A34, 0x6B5A4A) };
    /// <summary>One round standing on its base, <paramref name="h"/> high at the longest.</summary>
    static void Cartridge(ImDrawListPtr d, G g, float x, float y, float h, float a)
    {
        var (hull, tip) = Colours(g); var (len, wide, ball) = g switch { G.NineRev => (0.78f, 0.17f, 0.30f), G.Nine => (0.68f, 0.17f, 0.36f), G.Soft => (0.74f, 0.18f, 0.28f), G.Ammo => (0.90f, 0.16f, 0.30f), G.Heavy => (1.0f, 0.17f, 0.30f), G.Swift => (1.0f, 0.15f, 0.36f), _ => (0.92f, 0.24f, 0.14f) }; var y1 = y + h * len / 2; var y0 = y - h * len / 2; var w = wide * h; var neck = g is G.Heavy or G.Swift ? 0.68f : 0.86f; var line = Ink.C(Ink.Black, 0.85f * a); var t = MathF.Max(1, h * 0.04f); var yb = y0 + (y1 - y0) * ball;
        if (g is G.Shells or G.Slugs) { d.AddRectFilled(Ink.F(x - w, y0 + h * 0.04f), Ink.F(x + w, y1), Ink.C(hull, a), 0.06f * h); if (g == G.Slugs) d.AddRectFilled(Ink.F(x - w * 0.62f, y0 - h * 0.03f), Ink.F(x + w * 0.62f, y0 + h * 0.12f), Ink.C(tip, a), 0.08f * h); d.AddRectFilled(Ink.F(x - w * 1.08f, y1 - h * 0.24f), Ink.F(x + w * 1.08f, y1), Ink.C(0xC79A44, a)); d.AddRect(Ink.F(x - w, y0 + h * 0.04f), Ink.F(x + w, y1), line, 0.06f * h, default, t); d.AddLine(Ink.F(x - w, y1 - h * 0.24f), Ink.F(x + w, y1 - h * 0.24f), line, t); return; }
        d.AddConcavePolyFilled([Ink.F(x - w * neck, yb), Ink.F(x - w * neck * 0.86f, y0 + (yb - y0) * 0.45f), Ink.F(x - w * (g == G.Soft ? 0.5f : g == G.Swift ? 0.12f : 0.32f), y0), Ink.F(x + w * (g == G.Soft ? 0.5f : g == G.Swift ? 0.12f : 0.32f), y0), Ink.F(x + w * neck * 0.86f, y0 + (yb - y0) * 0.45f), Ink.F(x + w * neck, yb)], Ink.C(tip, a)); var sh = neck < 0.8f ? yb + (y1 - yb) * 0.22f : yb; d.AddConcavePolyFilled([Ink.F(x - w * neck, yb), Ink.F(x + w * neck, yb), Ink.F(x + w, sh + h * 0.03f), Ink.F(x + w, y1), Ink.F(x - w, y1), Ink.F(x - w, sh + h * 0.03f)], Ink.C(hull, a)); d.AddLine(Ink.F(x - w * neck, yb), Ink.F(x + w * neck, yb), line, t); d.AddRectFilled(Ink.F(x - w * (g == G.Nine ? 1 : 1.2f), y1 - h * 0.05f), Ink.F(x + w * (g == G.Nine ? 1 : 1.2f), y1 + h * 0.02f), line);
    }
    /// <summary>An empty holster on its strap.</summary>
    static void Holster(ImDrawListPtr d, float x, float y, float size, uint c) { var r = size * 0.95f; float2 P(float a, float b) => Ink.F(x + a * r, y + b * r); d.AddLine(P(-0.9f, -0.52f), P(0.9f, -0.62f), c, 0.20f * r); d.AddConcavePolyFilled([P(-0.42f, -0.44f), P(0.40f, -0.50f), P(0.46f, -0.18f), P(0.24f, 0.10f), P(0.12f, 0.80f), P(-0.10f, 0.84f), P(-0.26f, 0.16f)], c); }

    /// <summary>The tools as small engravings. Drawn in a box two units wide, centred on the point given.</summary>
    static void Icon(ImDrawListPtr d, G g, float x, float y, float size, uint c)
    {
        var r = size * 0.95f; float2 P(float a, float b) => Ink.F(x + a * r, y + b * r); void L(float a, float b, float e, float f, float t) => d.AddLine(P(a, b), P(e, f), c, t * r); void Q(float a0, float b0, float a1, float b1, float a2, float b2, float a3, float b3) => d.AddQuadFilled(P(a0, b0), P(a1, b1), P(a2, b2), P(a3, b3), c);
        switch (g)
        {
            case G.Revolver:
                Q(-0.18f, -0.32f, 0.92f, -0.32f, 0.92f, -0.16f, -0.18f, -0.14f); Q(0.82f, -0.40f, 0.90f, -0.40f, 0.92f, -0.30f, 0.80f, -0.30f); Q(0.12f, -0.14f, 0.74f, -0.14f, 0.74f, -0.07f, 0.12f, -0.05f); // barrel, sight, ejector
                d.AddRectFilled(P(-0.30f, -0.34f), P(0.14f, 0.02f), c, 0.07f * r); Q(-0.56f, -0.30f, -0.26f, -0.34f, -0.26f, 0.06f, -0.48f, 0.10f); L(-0.52f, -0.28f, -0.66f, -0.44f, 0.10f); // cylinder, frame, hammer
                Q(-0.56f, -0.12f, -0.28f, 0.02f, -0.50f, 0.62f, -0.84f, 0.54f); d.AddCircleFilled(P(-0.67f, 0.57f), 0.17f * r, c, 20); d.PathArcTo(P(-0.10f, 0.06f), 0.16f * r, 0, MathF.PI, 16); d.PathStroke(c, default, 0.06f * r); L(-0.12f, 0.02f, -0.16f, 0.15f, 0.05f); break;
            case G.Quick:
                Q(-0.18f, -0.34f, 0.72f, -0.34f, 0.72f, -0.10f, -0.18f, -0.08f); Q(0.60f, -0.44f, 0.70f, -0.44f, 0.71f, -0.32f, 0.56f, -0.32f); d.AddRectFilled(P(-0.30f, -0.36f), P(0.16f, 0.04f), c, 0.08f * r); Q(-0.56f, -0.30f, -0.26f, -0.36f, -0.26f, 0.08f, -0.46f, 0.12f); L(-0.50f, -0.28f, -0.60f, -0.40f, 0.11f);
                Q(-0.56f, -0.12f, -0.28f, 0.04f, -0.40f, 0.60f, -0.72f, 0.60f); d.AddCircleFilled(P(-0.56f, 0.60f), 0.16f * r, c, 20); d.PathArcTo(P(-0.08f, 0.08f), 0.19f * r, 0, MathF.PI, 16); d.PathStroke(c, default, 0.06f * r); L(-0.10f, 0.02f, -0.14f, 0.18f, 0.05f); break;
            case G.Derringer:
                Q(-0.06f, -0.30f, 0.66f, -0.30f, 0.66f, -0.13f, -0.06f, -0.13f); Q(-0.06f, -0.10f, 0.66f, -0.10f, 0.66f, 0.07f, -0.06f, 0.07f); Q(-0.36f, -0.28f, 0.02f, -0.32f, 0.02f, 0.10f, -0.26f, 0.16f); L(-0.28f, -0.24f, -0.42f, -0.40f, 0.10f); Q(-0.36f, -0.10f, -0.06f, 0.10f, -0.30f, 0.50f, -0.62f, 0.40f); d.AddCircleFilled(P(-0.46f, 0.44f), 0.16f * r, c, 20); L(-0.02f, 0.10f, -0.06f, 0.24f, 0.06f); break;
            case G.Long:
                Q(-0.30f, -0.30f, 1.04f, -0.32f, 1.04f, -0.19f, -0.30f, -0.15f); Q(0.96f, -0.42f, 1.02f, -0.42f, 1.04f, -0.30f, 0.93f, -0.30f); Q(-0.02f, -0.14f, 0.74f, -0.16f, 0.74f, -0.09f, -0.02f, -0.06f); d.AddRectFilled(P(-0.40f, -0.33f), P(-0.02f, 0.0f), c, 0.07f * r); Q(-0.64f, -0.29f, -0.36f, -0.33f, -0.36f, 0.05f, -0.56f, 0.09f); L(-0.60f, -0.27f, -0.74f, -0.43f, 0.10f); Q(-0.64f, -0.12f, -0.38f, 0.02f, -0.60f, 0.60f, -0.92f, 0.52f); d.AddCircleFilled(P(-0.76f, 0.55f), 0.165f * r, c, 20); d.PathArcTo(P(-0.20f, 0.05f), 0.15f * r, 0, MathF.PI, 16); d.PathStroke(c, default, 0.06f * r); break;
            case G.Snub:
                Q(-0.02f, -0.30f, 0.46f, -0.30f, 0.46f, -0.10f, -0.02f, -0.08f); Q(0.36f, -0.38f, 0.43f, -0.38f, 0.45f, -0.28f, 0.32f, -0.28f); d.AddRectFilled(P(-0.24f, -0.34f), P(0.18f, 0.04f), c, 0.09f * r); Q(-0.50f, -0.30f, -0.20f, -0.34f, -0.20f, 0.08f, -0.42f, 0.12f); L(-0.46f, -0.28f, -0.58f, -0.42f, 0.10f); Q(-0.50f, -0.10f, -0.22f, 0.04f, -0.28f, 0.42f, -0.62f, 0.40f); d.AddCircleFilled(P(-0.45f, 0.40f), 0.17f * r, c, 20); d.PathArcTo(P(-0.04f, 0.07f), 0.16f * r, 0, MathF.PI, 16); d.PathStroke(c, default, 0.06f * r); break;
            case G.Auto:
                d.AddRectFilled(P(-0.52f, -0.44f), P(0.76f, -0.16f), c, 0.05f * r); Q(-0.46f, -0.18f, 0.62f, -0.18f, 0.60f, -0.02f, -0.44f, 0.0f); Q(0.66f, -0.52f, 0.72f, -0.52f, 0.73f, -0.42f, 0.62f, -0.42f); L(-0.50f, -0.36f, -0.62f, -0.50f, 0.10f); Q(-0.50f, -0.06f, -0.10f, -0.06f, -0.26f, 0.66f, -0.64f, 0.62f); d.PathArcTo(P(0.06f, -0.01f), 0.17f * r, 0, MathF.PI, 16); d.PathStroke(c, default, 0.06f * r); L(0.02f, -0.04f, -0.01f, 0.10f, 0.05f); break;
            case G.Broom:
                L(0.20f, -0.34f, 1.0f, -0.36f, 0.11f); Q(-0.56f, -0.44f, 0.24f, -0.44f, 0.24f, -0.18f, -0.56f, -0.16f); Q(0.04f, -0.20f, 0.30f, -0.20f, 0.30f, 0.26f, 0.06f, 0.26f); Q(0.92f, -0.46f, 0.97f, -0.46f, 0.99f, -0.36f, 0.88f, -0.36f); d.AddCircleFilled(P(-0.62f, -0.42f), 0.10f * r, c, 14); Q(-0.44f, -0.18f, -0.22f, -0.18f, -0.32f, 0.62f, -0.64f, 0.56f); d.AddCircleFilled(P(-0.47f, 0.58f), 0.17f * r, c, 20); d.PathArcTo(P(-0.10f, -0.10f), 0.14f * r, 0, MathF.PI, 14); d.PathStroke(c, default, 0.05f * r); break;
            case G.Carbine:
                L(-0.06f, -0.08f, 0.82f, -0.14f, 0.10f); L(0.0f, 0.03f, 0.62f, -0.02f, 0.11f); Q(-0.40f, -0.14f, 0.10f, -0.16f, 0.10f, 0.10f, -0.36f, 0.14f); Q(-0.40f, -0.14f, -0.34f, 0.14f, -0.98f, 0.40f, -0.98f, 0.08f); L(-0.36f, -0.14f, -0.44f, -0.27f, 0.08f); L(0.76f, -0.15f, 0.76f, -0.25f, 0.055f); d.PathArcTo(P(-0.20f, 0.15f), 0.15f * r, -0.2f, MathF.PI + 0.2f, 16); d.PathStroke(c, default, 0.055f * r); break;
            case G.Bolt:
                L(-0.10f, -0.10f, 1.04f, -0.18f, 0.065f); Q(-0.20f, -0.06f, 0.66f, -0.12f, 0.66f, -0.04f, -0.20f, 0.08f); L(-0.40f, -0.13f, 0.06f, -0.16f, 0.09f); L(-0.28f, -0.12f, -0.34f, 0.06f, 0.055f); d.AddCircleFilled(P(-0.35f, 0.09f), 0.055f * r, c, 12); Q(-0.02f, 0.02f, 0.22f, 0.0f, 0.18f, 0.18f, 0.0f, 0.20f); Q(-0.42f, -0.08f, -0.14f, 0.0f, -0.40f, 0.13f, -0.44f, 0.12f); Q(-0.44f, -0.08f, -0.30f, 0.12f, -1.0f, 0.36f, -1.0f, 0.04f); L(0.98f, -0.18f, 0.98f, -0.30f, 0.045f); L(0.14f, -0.17f, 0.24f, -0.25f, 0.045f); d.PathArcTo(P(-0.16f, 0.11f), 0.11f * r, 0, MathF.PI, 14); d.PathStroke(c, default, 0.045f * r); break;
            case G.Trap:
                L(-0.20f, -0.10f, 1.05f, -0.19f, 0.075f); Q(-0.30f, -0.07f, 0.88f, -0.14f, 0.88f, -0.06f, -0.30f, 0.09f); L(0.90f, -0.09f, 1.03f, -0.10f, 0.03f); foreach (var bx in new[] { 0.30f, 0.66f }) L(bx, -0.18f, bx, 0.01f, 0.055f); L(-0.24f, -0.12f, -0.02f, -0.15f, 0.12f); L(-0.36f, 0.02f, -0.38f, -0.26f, 0.08f); L(-0.38f, -0.25f, -0.46f, -0.28f, 0.06f); Q(-0.46f, -0.08f, -0.26f, 0.10f, -1.0f, 0.38f, -1.0f, 0.06f); d.PathArcTo(P(-0.24f, 0.11f), 0.11f * r, 0, MathF.PI, 14); d.PathStroke(c, default, 0.045f * r); break;
            case G.Sawn:
                L(-0.20f, -0.15f, 0.66f, -0.18f, 0.10f); L(-0.20f, -0.02f, 0.66f, -0.05f, 0.10f); L(0.02f, 0.08f, 0.42f, 0.06f, 0.12f); Q(-0.52f, -0.18f, -0.14f, -0.21f, -0.14f, 0.11f, -0.46f, 0.15f); Q(-0.52f, -0.18f, -0.44f, 0.15f, -1.0f, 0.46f, -1.0f, 0.12f); L(-0.44f, -0.18f, -0.56f, -0.35f, 0.09f); L(-0.34f, -0.20f, -0.44f, -0.35f, 0.09f); d.PathArcTo(P(-0.28f, 0.14f), 0.14f * r, 0, MathF.PI, 14); d.PathStroke(c, default, 0.05f * r); break;
            case G.Sharps:
                L(-0.16f, -0.10f, 1.04f, -0.20f, 0.12f); Q(-0.10f, -0.06f, 0.52f, -0.11f, 0.52f, 0.0f, -0.10f, 0.09f); Q(-0.42f, -0.14f, -0.06f, -0.18f, -0.06f, 0.14f, -0.36f, 0.14f); Q(-0.42f, -0.14f, -0.34f, 0.14f, -1.0f, 0.40f, -1.0f, 0.08f); L(-0.34f, -0.14f, -0.28f, -0.30f, 0.08f); L(-0.56f, -0.08f, -0.56f, -0.40f, 0.045f); L(0.98f, -0.20f, 0.98f, -0.32f, 0.05f); d.PathArcTo(P(-0.18f, 0.14f), 0.12f * r, 0, MathF.PI, 14); d.PathStroke(c, default, 0.045f * r); break;
            case G.Pump:
                L(-0.20f, -0.12f, 1.0f, -0.18f, 0.09f); L(-0.10f, 0.0f, 0.78f, -0.05f, 0.07f); L(0.22f, 0.0f, 0.54f, -0.02f, 0.15f); Q(-0.46f, -0.16f, -0.08f, -0.20f, -0.08f, 0.09f, -0.40f, 0.13f); Q(-0.46f, -0.16f, -0.38f, 0.13f, -1.0f, 0.40f, -1.0f, 0.10f); L(-0.42f, -0.16f, -0.50f, -0.26f, 0.07f); d.PathArcTo(P(-0.24f, 0.11f), 0.12f * r, 0, MathF.PI, 14); d.PathStroke(c, default, 0.045f * r); break;
            case G.Rifle:
                L(-0.10f, -0.06f, 1.02f, -0.14f, 0.085f); L(-0.05f, 0.03f, 0.74f, -0.03f, 0.10f); Q(-0.40f, -0.12f, 0.06f, -0.14f, 0.06f, 0.08f, -0.36f, 0.12f); Q(-0.40f, -0.12f, -0.34f, 0.12f, -1.0f, 0.36f, -1.0f, 0.06f); L(-0.36f, -0.12f, -0.44f, -0.24f, 0.07f); L(0.96f, -0.15f, 0.96f, -0.24f, 0.05f);
                d.PathArcTo(P(-0.22f, 0.12f), 0.13f * r, -0.2f, MathF.PI + 0.2f, 16); d.PathStroke(c, default, 0.05f * r); break;
            case G.Shotgun:
                L(-0.24f, -0.12f, 1.0f, -0.16f, 0.075f); L(-0.24f, -0.02f, 1.0f, -0.06f, 0.075f); L(0.0f, 0.06f, 0.46f, 0.04f, 0.10f); Q(-0.52f, -0.14f, -0.18f, -0.17f, -0.18f, 0.08f, -0.46f, 0.12f); Q(-0.52f, -0.14f, -0.44f, 0.12f, -1.0f, 0.40f, -1.0f, 0.08f); L(-0.46f, -0.14f, -0.56f, -0.28f, 0.07f); L(-0.38f, -0.16f, -0.46f, -0.28f, 0.07f);
                d.PathArcTo(P(-0.30f, 0.10f), 0.12f * r, 0, MathF.PI, 14); d.PathStroke(c, default, 0.045f * r); break;
            case G.Throw:
                for (var i = 0; i < 3; i++) { var (dx, dy) = ((i - 1) * 0.10f, (i - 1) * 0.42f); d.AddConcavePolyFilled([P(-0.02f + dx, -0.09f + dy), P(0.52f + dx, -0.13f + dy), P(0.92f + dx, 0.0f + dy), P(-0.02f + dx, 0.09f + dy)], c); d.AddRectFilled(P(-0.72f + dx, -0.055f + dy), P(-0.06f + dx, 0.055f + dy), c, 0.04f * r); d.AddCircleFilled(P(-0.74f + dx, dy), 0.09f * r, c, 12); } break;
            case G.Broadaxe:
                L(-0.72f, 0.74f, 0.40f, -0.46f, 0.12f); d.AddConcavePolyFilled([P(0.06f, -0.24f), P(0.30f, -0.50f), P(0.02f, -0.92f), P(-0.30f, -0.54f), P(-0.26f, -0.20f)], c); d.AddConcavePolyFilled([P(0.24f, -0.16f), P(0.48f, -0.40f), P(0.94f, -0.06f), P(0.62f, 0.32f), P(0.26f, 0.22f)], c); break;
            case G.Knife:
                d.AddConcavePolyFilled([P(-0.12f, -0.14f), P(0.70f, -0.14f), P(0.98f, 0.02f), P(0.60f, 0.15f), P(-0.12f, 0.12f)], c); L(-0.16f, -0.24f, -0.16f, 0.24f, 0.10f); d.AddRectFilled(P(-0.86f, -0.12f), P(-0.22f, 0.12f), c, 0.10f * r); d.AddCircleFilled(P(-0.86f, 0), 0.14f * r, c, 16); break;
            case G.Tools:
                L(-0.70f, 0.72f, 0.34f, -0.50f, 0.13f); d.AddConcavePolyFilled([P(0.12f, -0.52f), P(0.36f, -0.74f), P(0.62f, -0.50f), P(0.94f, -0.36f), P(0.98f, 0.02f), P(0.66f, 0.20f), P(0.56f, -0.10f), P(0.34f, -0.30f)], c); break;
            case G.Kerosene:
                d.AddRectFilled(P(-0.52f, -0.28f), P(0.44f, 0.80f), c, 0.08f * r); Q(-0.52f, -0.24f, -0.34f, -0.46f, 0.26f, -0.46f, 0.44f, -0.24f); L(0.26f, -0.40f, 0.86f, -0.72f, 0.13f); L(-0.26f, -0.48f, -0.22f, -0.70f, 0.07f); L(-0.22f, -0.70f, 0.10f, -0.70f, 0.08f); L(0.10f, -0.70f, 0.14f, -0.48f, 0.07f); d.AddCircleFilled(P(0.88f, -0.44f), 0.07f * r, c, 10); d.AddCircleFilled(P(0.92f, -0.18f), 0.055f * r, c, 10); break;
            case G.Matches:
                L(-0.72f, 0.72f, 0.20f, -0.20f, 0.09f); d.AddCircleFilled(P(0.24f, -0.24f), 0.13f * r, c, 14); d.AddConcavePolyFilled([P(0.10f, -0.30f), P(0.16f, -0.62f), P(0.40f, -0.96f), P(0.46f, -0.70f), P(0.62f, -0.52f), P(0.56f, -0.24f), P(0.36f, -0.10f)], c); break;
            case G.Blaster:
                d.AddRectFilled(P(-0.62f, 0.02f), P(0.62f, 0.78f), c, 0.06f * r); L(0, 0.02f, 0, -0.66f, 0.11f); L(-0.46f, -0.66f, 0.46f, -0.66f, 0.17f); L(-0.40f, 0.02f, -0.40f, -0.14f, 0.10f); L(0.40f, 0.02f, 0.40f, -0.14f, 0.10f); break;
            case G.Charge:
                d.AddRectFilled(P(-0.66f, -0.30f), P(0.60f, 0.62f), c, 0.10f * r); d.AddRectFilled(P(-0.40f, -0.44f), P(-0.24f, 0.76f), c); d.AddRectFilled(P(0.18f, -0.44f), P(0.34f, 0.76f), c); d.PathArcTo(P(0.62f, -0.34f), 0.24f * r, -MathF.PI * 0.02f + MathF.PI / 2, -MathF.PI * 0.45f, 12); d.PathStroke(c, default, 0.06f * r); for (var i = 0; i < 5; i++) { var a = -2.4f + i * 0.75f; L(0.68f + MathF.Cos(a) * 0.08f, -0.62f + MathF.Sin(a) * 0.08f, 0.68f + MathF.Cos(a) * 0.24f, -0.62f + MathF.Sin(a) * 0.24f, 0.05f); } break;
            case G.Dynamite:
                for (var i = 0; i < 3; i++) { var o = (i - 1) * 0.30f; d.AddRectFilled(P(-0.62f, o - 0.125f), P(0.50f, o + 0.125f), c, 0.06f * r); } d.PathArcTo(P(0.52f, -0.28f), 0.28f * r, -MathF.PI * 0.02f + MathF.PI / 2, -MathF.PI * 0.45f, 12); d.PathStroke(c, default, 0.05f * r); for (var i = 0; i < 5; i++) { var a = -2.4f + i * 0.75f; L(0.58f + MathF.Cos(a) * 0.08f, -0.60f + MathF.Sin(a) * 0.08f, 0.58f + MathF.Cos(a) * 0.24f, -0.60f + MathF.Sin(a) * 0.24f, 0.05f); } break;
            default:
                d.AddRectFilled(P(-0.36f, -0.04f), P(0.36f, 0.52f), c, 0.16f * r); Q(-0.26f, 0.46f, 0.24f, 0.46f, 0.22f, 0.86f, -0.24f, 0.86f); for (var i = 0; i < 4; i++) { var o = -0.36f + i * 0.185f; d.AddRectFilled(P(o, -0.30f - (i is 1 or 2 ? 0.08f : 0)), P(o + 0.155f, 0.12f), c, 0.075f * r); } L(0.34f, 0.22f, 0.54f, -0.08f, 0.17f); d.AddCircleFilled(P(0.54f, -0.08f), 0.085f * r, c, 12); break;
        }
    }
}
