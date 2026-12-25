using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>The poker table as the player sees it: a strip along the bottom, so that the saloon stays in view.</summary>
public sealed partial class App
{
    int _keep = 31; int _handNo = -1; bool _atTable;
    /// <summary>Sitting down opens the page, and closing it means getting up. Other pages may lie on top for a while.</summary>
    void MindTable() { if (W.AtTable == null) { if (_atTable && Page == Leaf.Poker) Page = Leaf.None; _atTable = false; return; } if (!_atTable) { _atTable = true; _keep = 31; Page = Leaf.Poker; } else if (Page == Leaf.None) Page = Leaf.Poker; }
    void QuitTable() => W.By.LeaveTable().Then(_ => { _atTable = false; if (Page == Leaf.Poker) Page = Leaf.None; });

    static void Suit(ImDrawListPtr d, int suit, float x, float y, float r, uint c)
    {
        void Ball(float dx, float dy, float k) => d.AddCircleFilled(Ink.F(x + r * dx, y + r * dy), r * k, c); void Stem(float top) => d.AddTriangleFilled(Ink.F(x, y + r * top), Ink.F(x + r * 0.35f, y + r * 1.1f), Ink.F(x - r * 0.35f, y + r * 1.1f), c);
        switch (suit) { case 3: d.AddTriangleFilled(Ink.F(x, y - r), Ink.F(x + r, y + r * 0.35f), Ink.F(x - r, y + r * 0.35f), c); Ball(-0.48f, 0.32f, 0.5f); Ball(0.48f, 0.32f, 0.5f); Stem(0); break; case 2: Ball(-0.46f, -0.35f, 0.52f); Ball(0.46f, -0.35f, 0.52f); d.AddTriangleFilled(Ink.F(x - r * 0.95f, y - r * 0.15f), Ink.F(x + r * 0.95f, y - r * 0.15f), Ink.F(x, y + r), c); break; case 1: Ink.Diamond(d, x, y, r, c); break; default: Ball(0, -0.5f, 0.48f); Ball(-0.52f, 0.22f, 0.48f); Ball(0.52f, 0.22f, 0.48f); Stem(-0.2f); break; }
    }
    /// <summary>One card. A rank of 0 is the back of it.</summary>
    static void Playing(ImDrawListPtr d, float x, float y, float w, int rank, int suit, float a = 1)
    {
        var g = w * 1.4f; var r = w * 0.08f; d.AddRectFilled(Ink.F(x + w * 0.03f, y + w * 0.045f), Ink.F(x + w * 1.03f, y + g + w * 0.045f), Ink.C(0, 0.3f * a), r);
        if (rank == 0) { d.AddRectFilled(Ink.F(x, y), Ink.F(x + w, y + g), Ink.C(0xF2E8D0, a), r); var m = w * 0.08f; d.AddRectFilled(Ink.F(x + m, y + m), Ink.F(x + w - m, y + g - m), Ink.C(0x7C2418, a), r * 0.6f); for (var i = 1; i < 5; i++) for (var k = 1; k < 4; k++) Ink.Diamond(d, x + w * k / 4, y + g * i / 5, w * 0.075f, Ink.C(Ink.Sheet, 0.55f * a)); return; }
        var col = Ink.C(suit is 1 or 2 ? 0xA02818u : 0x1C1410u, a); d.AddRectFilled(Ink.F(x, y), Ink.F(x + w, y + g), Ink.C(0xFBF4E2, a), r); d.AddRect(Ink.F(x, y), Ink.F(x + w, y + g), Ink.C(Ink.Black, 0.6f * a), r); d.AddText(Ink.Head, w * 0.37f, Ink.F(x + w * 0.09f, y + w * 0.02f), col, new Card((byte)rank, (byte)suit).Face); Suit(d, suit, x + w * 0.6f, y + g * 0.66f, w * 0.23f, col);
    }

    void PokerPage()
    {
        if (W.AtTable is not { } v) { Page = Leaf.None; return; } if (!Ink.Open("poker", 1080, 346, null, 0.5f, 1, 20)) { QuitTable(); return; } var s = Ink.S; var d = ImGui.GetWindowDrawList(); var o = ImGui.GetCursorScreenPos(); var wide = Ink.Width; var me = v.Chairs.Find(c => c.You); if (v.Hands != _handNo) { _handNo = v.Hands; _keep = 31; }
        // everybody else, from left to right as they sit
        var at = v.Chairs.IndexOf(me); var n = v.Chairs.Count; var others = new List<PokerSeen>(); for (var i = 1; i < n; i++) others.Add(v.Chairs[(at + i) % n]); var cw = (wide - 14 * s * (others.Count - 1)) / Math.Max(1, others.Count); PokerSeen point = null;
        for (var i = 0; i < others.Count; i++)
        {
            var c = others[i]; float x = o.X + i * (cw + 14 * s), y = o.Y, h = 108 * s; var on = c.Who >= 0; var dim = on && c.Out && !v.Between ? 0.45f : 1; d.AddRectFilled(Ink.F(x, y), Ink.F(x + cw, y + h), Ink.C(0x4E6A4A, on ? 0.22f : 0.08f), 5 * s); if (c.Now || c.Won) d.AddRect(Ink.F(x, y), Ink.F(x + cw, y + h), Ink.C(c.Won ? Ink.Brass : Ink.Red, 0.9f), 5 * s, default, 2.4f * s); if (!on) { var z0 = Ink.Size(Ink.Italic, 17, "an empty chair"); d.AddText(Ink.Italic, 17 * s, Ink.F(x + (cw - z0.X) / 2, y + (h - z0.Y) / 2), Ink.C(Ink.Faded, 0.8f), "an empty chair"u8); continue; }
            d.AddText(Ink.Bold, 19 * s, Ink.F(x + 11 * s, y + 6 * s), Ink.C(Ink.Black, dim), c.Name + (c.Deals ? "  (deals)" : "")); d.AddText(Ink.Italic, 16.5f * s, Ink.F(x + 11 * s, y + 30 * s), Ink.C(c.Won ? Ink.Green : Ink.Faded, dim), c.Won ? "takes the pot" : c.Now ? "is thinking" : c.Last); var money = $"{Goods.Money(c.Left)}"; var z = Ink.Size(Ink.Bold, 17, money); d.AddText(Ink.Bold, 17 * s, Ink.F(x + cw - z.X - 11 * s, y + 7 * s), Ink.C(Ink.Black, dim), money);
            if (c.In > 0) { var bet = $"in: {Goods.Money(c.In)}"; z = Ink.Size(Ink.Body, 15.5f, bet); d.AddText(Ink.Body, 15.5f * s, Ink.F(x + cw - z.X - 11 * s, y + 30 * s), Ink.C(Ink.Faded, dim), bet); } var kw = 34 * s; if (!c.Out || c.Hand != null) for (var k = 0; k < 5; k++) Playing(d, x + 11 * s + k * (c.Hand != null ? 38 * s : 22 * s), y + 54 * s, kw, c.Hand == null ? 0 : c.Hand[k * 2], c.Hand == null ? 0 : c.Hand[k * 2 + 1], dim); if (c.Threw >= 0 && !c.Out) { var t = c.Threw == 0 ? "stood pat" : $"drew {c.Threw}"; z = Ink.Size(Ink.Italic, 15, t); d.AddText(Ink.Italic, 15 * s, Ink.F(x + cw - z.X - 11 * s, y + 84 * s), Ink.C(Ink.Faded), t); }
            ImGui.SetCursorScreenPos(Ink.F(x, y)); ImGui.PushID(c.Who); if (Ink.Press(Ink.F(cw, h), out var hot)) _accused = _accused == c.Who ? -1 : c.Who; if (hot) point = c; ImGui.PopID(); if (_accused == c.Who) d.AddRect(Ink.F(x + 3 * s, y + 3 * s), Ink.F(x + cw - 3 * s, y + h - 3 * s), Ink.C(Ink.Black, 0.7f), 4 * s, default, 1.2f * s);
        }
        // the pot, and what has just happened
        var mid = o.Y + 116 * s; ImGui.SetCursorScreenPos(Ink.F(o.X, mid)); Ink.Centre($"{(v.Between ? "The last pot was" : "In the pot")} {Goods.Money(v.Pot)}.  {v.Word}", Ink.Bold, 19); if (!string.IsNullOrEmpty(v.Hint)) Ink.Centre(v.Hint, Ink.Hand, 18, Ink.Red); else Ink.Centre(point != null ? $"{point.Name} is {(point.Up == 0 ? "even" : point.Up > 0 ? $"{Goods.Money(point.Up)} up" : $"{Goods.Money(-point.Up)} down")} tonight{(point.Drunk ? ", and has had a few" : "")}." : v.Between ? "The cards are being gathered." : $"Ante {Goods.Money(v.Ante)}. Raises go by {Goods.Money(v.Step)}.", Ink.Italic, 16.5f, Ink.Faded);
        // the player's own hand
        var low = o.Y + 170 * s; var big = 92 * s; var draw = v.Turn && v.Phase == 1; if (me.Hand != null) for (var k = 0; k < 5; k++)
        {
            var x = o.X + k * (big + 10 * s); var y = low + (draw && (_keep >> k & 1) == 0 ? -14 * s : 0); Playing(d, x, y, big, me.Hand[k * 2], me.Hand[k * 2 + 1], me.Out ? 0.5f : 1); if (draw && (_keep >> k & 1) == 0) d.AddRectFilled(Ink.F(x, y), Ink.F(x + big, y + big * 1.4f), Ink.C(0x7C2418, 0.28f), big * 0.08f); ImGui.SetCursorScreenPos(Ink.F(x, y)); ImGui.PushID(1000 + k); if (Ink.Press(Ink.F(big, big * 1.4f), out _, draw)) _keep ^= 1 << k; ImGui.PopID();
        }
        var bx = o.X + 5 * (big + 10 * s) + 18 * s; var bw = wide - (bx - o.X); ImGui.SetCursorScreenPos(Ink.F(bx, low - 6 * s)); ImGui.BeginGroup(); var up = me.Up; Ink.Say(me.Hand == null ? "You wait for the next hand." : me.Out && !v.Between ? "You are out of this hand." : $"You hold {v.Hand}.", Ink.Bold, 19); Ink.Say($"{Goods.Money(me.Left)} before you, {Goods.Money(me.In)} in the pot{(up == 0 ? "" : up > 0 ? $", {Goods.Money(up)} up tonight" : $", {Goods.Money(-up)} down tonight")}.", Ink.Body, 16.5f, Ink.Faded); Ink.Gap(3);
        if (v.Turn) { if (draw) { var thrown = 5 - BitOperations.PopCount((uint)_keep); if (Ink.Button(thrown == 0 ? "Stand pat" : thrown == 1 ? "Change this card" : $"Change these {thrown}", 200, thrown <= Deal.MostNew, true)) Tell(W.By.PokerChange(_keep)); Ink.Beside(12); Ink.Say(thrown > Deal.MostNew ? "Four at the most." : "Click the cards you want to be rid of.", Ink.Italic, 16.5f, Ink.Faded); } else { if (Ink.Button(v.ToCall > 0 ? $"See it ({Goods.Money(v.ToCall)})" : "Check", 150, main: true) || Hit(ImGuiKey.C)) Tell(W.By.PokerBid(v.ToCall > 0 ? Wager.Call : Wager.Check)); Ink.Beside(); if (Ink.Button($"Raise {Goods.Money(v.Step)}", 150, v.MayRaise)) Tell(W.By.PokerBid(Wager.Raise)); Ink.Beside(); if (Ink.Button("Throw it in", 120, v.ToCall > 0, tip: v.ToCall > 0 ? null : "It costs nothing to stay in.")) Tell(W.By.PokerBid(Wager.Fold)); } if (v.Hurry is >= 0 and < 35) { Ink.Beside(12); Ink.Say("They are waiting.", Ink.Italic, 16.5f, Ink.Red); } } else Ink.Say(v.Between ? "The next hand comes in a moment." : v.Chairs.Find(c => c.Now) is { } who ? $"{who.Name} has the say." : " ", Ink.Italic, 18, Ink.Faded);
        Ink.Gap(4); var crook = me.Hand != null && !me.Out && !v.Between; if (v.Sleeve > 0) { if (Ink.Button($"Slip in a card ({v.Sleeve})", 185, crook, size: 15.5f, tip: "Swaps your worst card for a better one from your sleeve. Sober people with sharp eyes may see it, and if the same card lies on the table twice everybody will know.")) SlipBest(me); Ink.Beside(); } var bottom = W.PokerCrooked; if (Ink.Button(bottom ? "You will deal crooked" : "Deal from the bottom", 185, size: 15.5f, main: bottom, tip: "The next time it is your deal, you help your own luck along. It can be seen.")) W.By.PokerBottom(!bottom); Ink.Beside();
        var a2 = _accused < 0 ? null : v.Chairs.Find(c => c.Who == _accused && !c.You); if (a2 != null) { if (Ink.Button($"Call {a2.Name} a cheat", 190, size: 15.5f, main: true, tip: "It had better be true.")) { Tell(W.By.PokerAccuse(a2.Who)); _accused = -1; } Ink.Beside(); } if (Ink.Button("Get up", 90, size: 15.5f, tip: crook && me.In > 0 ? "What you have in the pot stays there." : null)) QuitTable(); ImGui.EndGroup(); Ink.Close();
        void Tell(Ask<string> a) => Try(a);
    }
    int _accused = -1;
    /// <summary>For pictures: a saloon with people in it who have money to lose, and the player down at a table with them.</summary>
    void CallGame(int many)
    {
        var b = W.Buildings.Where(q => q.Kind == BKind.Saloon && q.Done && q.Biz is { Closed: false }).OrderByDescending(q => (W.T(q.Town)?.Pop ?? 0) + (q.Tier == Tier.Fine ? 500 : 0)).First(); var l = W.People.Where(p => p.Alive && !p.IsPlayer && p.Town == b.Town && p.Adult(W.Day) && p.Pious < 0.7f && p.Job != b.Id && p.Gang < 0 && p.In >= 0).OrderBy(p => p.Pious).Take(many).ToList();
        foreach (var p in l) { p.Money = Math.Max(p.Money, 6000); p.Plan.Clear(); p.Riding = p.Driving = -1; p.In = b.Id; p.Level = 0; var q = b.DoorIn; p.X = p.LastX = q.X; p.Y = p.LastY = q.Y; p.Greed = p.Thirst = 0.8f; p.Plan.Add(new PlanStep(Sim.Step.GoIn) { A = b.Id, B = (int)Spot.Seat, C = 8 + l.IndexOf(p) }); p.Plan.Add(new PlanStep(Sim.Step.Wait) { Dur = 400, Pose = Pose.Sit }); }
        var me = W.Player; W.Me.Masked = false; me.Money = Math.Max(me.Money, 9000); me.Riding = me.Driving = -1; var items = W.PlanOf(b).Items; for (var go = 0; go < 25 && W.AtTable == null; go++) { for (var i = 0; i < 30; i++) Fed(); for (var i = 0; i < items.Count && W.AtTable == null; i++) if (items[i] is { Kind: Furn.Table, Level: 0 } t) { var q = b.ToWorld(t.U + 0.8f, t.V + 0.8f); me.In = b.Id; me.Level = 0; me.X = me.LastX = q.X; me.Y = me.LastY = q.Y; W.SitAtTable(-1 - i); } } Console.WriteLine($"  poker at {W.NameOf(b)}: {(W.AtTable == null ? "no, " + W.SitAtTable(-1 - items.FindIndex(t => t is { Kind: Furn.Table, Level: 0 })) : "yes")}"); for (var i = 0; i < 300 && W.AtTable is { Hand: "" or null }; i++) Fed(); W.Fx.Clear();
    }
    /// <summary>The card that does the least for the hand is the one to swap.</summary>
    void SlipBest(PokerSeen me) { var h = new Card[5]; for (var i = 0; i < 5; i++) h[i] = new(me.Hand[i * 2], me.Hand[i * 2 + 1]); var keep = Poker.Keep(h); var turn = new List<int>(); for (var i = 4; i >= 0; i--) if ((keep >> i & 1) == 0) turn.Add(i); for (var i = 4; i >= 0; i--) turn.Add(i); void Next(int k) => W.By.PokerSlip(turn[k]).Then(no => { if (no == null) return; if (k + 1 < turn.Count) Next(k + 1); else Say(no); }); Next(0); }
}

public sealed partial class Scene
{
    /// <summary>Cards and coins on the tables where people are playing. Only the backs: what somebody holds is for them to know.</summary>
    void Felt()
    {
        if (Zoom > 26 || _w.Games.Count == 0) return;
        foreach (var g in _w.Games)
        {
            if (g.B != _w.Player.In && !SeeIn(g.B) || g.B == _w.Player.In && _w.Player.Level != g.Level) continue; var d = g.Deal ?? g.Last; if (d == null) continue; var b = _w.B(g.B); var z = _w.StandHeight(g.X, g.Y, g.B, g.Level) + 0.792f; if (!View.Sees(new Vector3(g.X, g.Y, z), 2)) continue; var shown = g.Deal == null && d.Shown;
            foreach (var c in d.Chairs)
            {
                if (c.Out) continue; var i = Array.IndexOf(g.At, c.Who); if (i < 0 || _w.P(c.Who) is not { } p) continue; var to = p.Pos - new Vector2(g.X, g.Y); if (to.LengthSquared() < 0.01f) continue; to = Vector2.Normalize(to); var side = new Vector2(-to.Y, to.X); var yaw = MathF.Atan2(to.Y, to.X) + MathF.PI / 2; var own = c.Who == _w.You;
                for (var k = 0; k < 5; k++) { var f = (k - 2) * (shown || own ? 0.075f : 0.03f); var q = new Vector2(g.X, g.Y) + to * (0.40f - MathF.Abs(k - 2) * 0.008f) + side * f; _r.Put(shown ? _m.CardFace : _m.CardBack, Matrix4x4.CreateRotationZ(yaw - (k - 2) * 0.09f) * Matrix4x4.CreateTranslation(q.X, q.Y, z + k * 0.0022f), 0xFFFFFFFF); }
            }
            var pot = d.Pot; var coins = (int)Math.Min(26, 3 + pot / Math.Max(1, g.Ante)); if (g.Deal == null && _w.Time > g.Next - 1.5) continue; for (var i = 0; i < coins; i++) { var a = Mx.Hash01(g.Id * 31 + i, 5) * MathF.Tau; var r = 0.04f + 0.10f * Mx.Hash01(g.Id * 17 + i, 9); _r.Put(_m.Coin, Matrix4x4.CreateTranslation(g.X + MathF.Cos(a) * r, g.Y + MathF.Sin(a) * r, z + i % 4 * 0.012f), i % 5 == 0 ? 0xFFE0E0E0 : 0xFFFFFFFF); }
        }
    }
}
