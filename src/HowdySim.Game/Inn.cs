using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>The desk of a hotel, a boarding house or the bar of a saloon: the register, the kitchen and the bath, and a calendar for those who want to let the weeks go by.</summary>
public sealed partial class App
{
    int _innTab, _roomPick = -1, _nights = 1, _calYear = int.MinValue, _calPick = -1; float _calTurn; static readonly string[] InnTabs = ["Rooms", "Kitchen & bath", "Let time go by"];

    void LodgePage()
    {
        var b = W.B(_pageId); var me = W.Player; if (b?.Biz == null || me.In != b.Id || W.Away) { Page = Leaf.None; return; } if (!Ink.Open("lodge", 1180, 830, b.Biz.Name)) { Page = Leaf.None; }
        var keeper = b.Biz.Slots.Select(s => W.P(s.Worker)).FirstOrDefault(p => p is { Alive: true } && p.In == b.Id); var open = keeper != null || W.Staffed(b);
        Ink.Centre(keeper == null ? "There is nobody at the desk just now." : $"{keeper.Name} at your service. You have {Goods.Money(me.Money)}.", Ink.Italic, 17, Ink.Faded); Ink.Gap(2); Ink.Tabs(InnTabs, ref _innTab, 16.5f); Ink.Gap(4);
        if (_innTab == 0) RoomsTab(b, open); else if (_innTab == 1) KitchenTab(b, open); else CalendarTab(b); Ink.Close();
    }

    // ------------------------------------------------------------------ rooms

    void RoomsTab(Building b, bool open)
    {
        var me = W.Player; var l = W.Register(b); var mine = l.FindIndex(r => r.Guest == W.You); if (!l.Exists(r => r.Bed == _roomPick)) _roomPick = mine >= 0 ? l[mine].Bed : l.Where(r => r.Guest < 0).Select(r => r.Bed).DefaultIfEmpty(l.Count > 0 ? l[0].Bed : -1).First(); var s = Ink.S;
        Ink.Pane("register", 500, -1, () =>
        {
            var free = l.Count(r => r.Guest < 0); Ink.Say(free == 0 ? "No vacancy tonight" : free == 1 ? "One bed free tonight" : $"{free} beds free tonight", Ink.Head, 23); Ink.Gap(2); var level = -1;
            foreach (var r in l)
            {
                if (r.Level != level) { level = r.Level; Ink.Gap(4); Ink.Label(level == 0 ? "Ground floor" : level == 1 ? "First floor" : level == 2 ? "Second floor" : "Top floor"); }
                var p = ImGui.GetCursorScreenPos(); var w = Ink.Width; if (Ink.Card(w / s, 38, true, (d, x, y, cw, hot) =>
                {
                    d.AddText(Ink.Bold, 18 * s, Ink.F(x + 12 * s, y + 8 * s), Ink.C(hot ? Ink.Red : Ink.Black), $"{r.No}"); d.AddText(Ink.Italic, 15.5f * s, Ink.F(x + 58 * s, y + 10 * s), Ink.C(Ink.Faded), r.Front ? "over the street" : "at the back");
                    // whoever has it has signed for it
                    if (r.Guest >= 0) { var who = r.Guest == W.You ? me.Name : W.P(r.Guest).Name; var z = Ink.Size(Ink.Italic, 18, who).X; d.AddText(Ink.Italic, 18 * s, Ink.F(x + cw - z - 14 * s, y + 7 * s), Ink.C(r.Guest == W.You ? Ink.Red : Ink.Blue, 0.95f), who); d.AddLine(Ink.F(x + cw - z - 16 * s, y + 28 * s), Ink.F(x + cw - 12 * s, y + 27 * s), Ink.C(r.Guest == W.You ? Ink.Red : Ink.Blue, 0.4f), 1.1f * s); }
                    else { var t = Goods.Money(r.Price); var z = Ink.Size(Ink.Bold, 17, t).X; d.AddText(Ink.Bold, 17 * s, Ink.F(x + cw - z - 14 * s, y + 9 * s), Ink.C(me.Money >= r.Price ? Ink.Black : Ink.Faded), t); }
                }, _roomPick == r.Bed)) { _roomPick = r.Bed; _sound?.Page(); } Ink.Gap(-3);
            }
        });
        Ink.Beside(36); Ink.Pane("room", -1, -1, () =>
        {
            var i = l.FindIndex(r => r.Bed == _roomPick); if (i < 0) { Ink.Say("There are no beds in this house.", Ink.Italic, 18, Ink.Faded); return; } var r = l[i]; var pl = W.PlanOf(b); FloorPlan(b, pl, r.Level, pl.Spots[r.Bed], Ink.Width, 330 * s); Ink.Gap(8);
            var p = ImGui.GetCursorScreenPos(); Ink.Say($"Room {r.No}", Ink.Head, 30); var t = $"{Goods.Money(r.Price)} a night"; var z = Ink.Size(Ink.Head, 26, t).X; ImGui.GetWindowDrawList().AddText(Ink.Head, 26 * s, Ink.F(p.X + Ink.Width - z, p.Y + 2 * s), Ink.C(Ink.Red), t);
            Ink.Say(r.Front ? "A window on the street, and the noise that comes with it. The better part of the house." : "Quiet, and a little darker. A washstand, a hook for your coat, and clean sheets on Saturdays.", Ink.Body, 17.5f); Ink.Gap(3);
            if (W.Else(r.Guest)) { Ink.Say($"{W.P(r.Guest).Name} lives here.", Ink.Italic, 17, Ink.Red); return; } if (r.Guest == W.You) { Ink.Say($"The key is in your pocket, until {(W.Me.RoomUntil == W.Day ? "tonight" : W.Me.RoomUntil == W.Day + 1 ? "tomorrow night" : Cal.Date(W.Me.RoomUntil))}.", Ink.Italic, 17, Ink.Green); Ink.Gap(3); }
            Ink.Label(r.Guest == W.You ? "Stay longer" : "How many nights"); foreach (var n in new[] { 1, 2, 3, 6, 12 }) { if (Ink.Button($"{n}", 62, true, _nights == n, size: 16)) _nights = n; Ink.Beside(8); } ImGui.NewLine(); Ink.Gap(8); var sum = r.Price * _nights;
            if (Ink.Button(r.Guest == W.You ? $"Pay {Goods.Money(sum)} more" : $"Sign the register: {Goods.Money(sum)}", 0, open && me.Money >= sum, true, me.Money < sum ? "You have not the money for it." : !open ? "There is nobody to take your money." : null, 18)) { Try(W.By.Lodge(b, r.Bed, _nights), () => { _sound?.Coin(); Say($"Room {r.No}. {(r.Level == 0 ? "It is on this floor." : "Up the stairs.")} It is yours until {Cal.Date(W.Me.RoomUntil)}.", 5); }); }
            if (mine >= 0 && r.Guest < 0) { Ink.Gap(3); Ink.Say($"You would give up room {l[mine].No} for it.", Ink.Italic, 15.5f, Ink.Faded); }
        });
    }

    /// <summary>The floor as a surveyor would draw it, with one bed marked.</summary>
    static void FloorPlan(Building b, Layout pl, int level, SpotItem at, float w, float h)
    {
        var d = ImGui.GetWindowDrawList(); var s = Ink.S; var p = ImGui.GetCursorScreenPos(); ImGui.Dummy(Ink.F(w, h)); d.AddRectFilled(p, Ink.F(p.X + w, p.Y + h), Ink.C(0xF6ECD2, 0.75f)); d.AddRect(p, Ink.F(p.X + w, p.Y + h), Ink.C(Ink.Black, 0.8f), 0, default, 1.6f * s); d.AddRect(Ink.F(p.X + 5 * s, p.Y + 5 * s), Ink.F(p.X + w - 5 * s, p.Y + h - 5 * s), Ink.C(Ink.Black, 0.45f), 0, default, 1);
        var k = MathF.Min((w - 56 * s) / b.W, (h - 62 * s) / b.D); float ox = p.X + (w - b.W * k) / 2, oy = p.Y + (h - 22 * s + b.D * k) / 2; float2 P(float u, float v) => Ink.F(ox + u * k, oy - v * k); void Box(float u, float v, float bw, float bd, uint fill, float a, uint line, float t) { var a0 = P(u - bw / 2, v + bd / 2); var a1 = P(u + bw / 2, v - bd / 2); if (a > 0) d.AddRectFilled(a0, a1, Ink.C(fill, a)); if (t > 0) d.AddRect(a0, a1, Ink.C(line, 0.8f), 0, default, t * s); }
        for (var i = 1; i * 1f < b.D; i++) d.AddLine(P(0.2f, i), P(b.W - 0.2f, i), Ink.C(Ink.Black, 0.06f), 1);
        foreach (var f in pl.Items)
        {
            if (f.Level != level) continue; var turned = MathF.Abs(MathF.Sin(f.Rot)) > 0.7f; _ = turned;
            if (f.Kind == Furn.Wall) Box(f.U, f.V, MathF.Max(f.W, 0.16f), MathF.Max(f.D, 0.16f), Ink.Black, 0.85f, Ink.Black, 0); else if (f.Kind == Furn.Stairs) { Box(f.U, f.V, f.W, f.D, Ink.Shade, 0.6f, Ink.Black, 1); for (var i = 1; i < 10; i++) { var v = f.V - f.D / 2 + f.D * i / 10; d.AddLine(P(f.U - f.W / 2, v), P(f.U + f.W / 2, v), Ink.C(Ink.Black, 0.6f), 1); } }
            else if (f.Kind == Furn.Rug) Box(f.U, f.V, f.W, f.D, 0xB08060, 0.25f, Ink.Faded, 0.7f); else if (f.Kind == Furn.Bed) { var sel = MathF.Abs(f.U - at.U) < f.W / 2 + 0.05f && MathF.Abs(f.V - at.V) < f.D / 2 + 0.05f; Box(f.U, f.V, f.W, f.D, sel ? Ink.Red : 0xFFFFFFu, sel ? 0.85f : 0.55f, Ink.Black, 1.1f); var head = new Vector2(-MathF.Cos(at.Rot), -MathF.Sin(at.Rot)); if (!sel) head = f.W > f.D ? new(-1, 0) : new(0, 1); float pu = f.U + head.X * (f.W / 2 - 0.25f), pv = f.V + head.Y * (f.D / 2 - 0.25f); Box(pu, pv, head.X != 0 && MathF.Abs(head.X) > 0.5f ? 0.3f : f.W * 0.7f, head.X != 0 && MathF.Abs(head.X) > 0.5f ? f.D * 0.7f : 0.3f, 0xFFF8E8, 0.95f, Ink.Black, 0.8f); }
            else Box(f.U, f.V, f.W, f.D, 0xC9AE82, 0.45f, Ink.Black, 0.8f);
        }
        var c = Ink.C(Ink.Black, 0.92f); var th = 4.2f * s; d.AddLine(P(0, b.D), P(b.W, b.D), c, th); d.AddLine(P(0, 0), P(0, b.D), c, th); d.AddLine(P(b.W, 0), P(b.W, b.D), c, th); d.AddLine(P(0, 0), P(b.W, 0), c, th);
        foreach (var q in Shell.Windows(b)) if (q.Level == level) { var (u0, v0, u1, v1) = q.Side switch { 0 => (q.A - q.W / 2, 0f, q.A + q.W / 2, 0f), 1 => (q.A - q.W / 2, (float)b.D, q.A + q.W / 2, (float)b.D), 2 => (0f, q.A - q.W / 2, 0f, q.A + q.W / 2), _ => ((float)b.W, q.A - q.W / 2, (float)b.W, q.A + q.W / 2) }; d.AddLine(P(u0, v0), P(u1, v1), Ink.C(0xF6ECD2), th * 0.62f); d.AddLine(P(u0, v0), P(u1, v1), Ink.C(Ink.Blue, 0.9f), 1.1f * s); }
        if (level == 0) { d.AddLine(P(b.DoorU - 0.6f, 0), P(b.DoorU + 0.6f, 0), Ink.C(0xF6ECD2), th * 1.2f); d.AddLine(P(b.DoorU - 0.6f, 0), P(b.DoorU - 0.6f, 1.2f), c, 1.4f * s); }
        var m = P(at.U, at.V); var beat = 0.5f + 0.5f * MathF.Sin(Ink.T * 3); d.AddCircle(m, (15 + beat * 3) * s, Ink.C(Ink.Red, 0.75f - beat * 0.3f), 28, 2 * s); var note = "the street"; var nz = Ink.Size(Ink.Italic, 14, note).X; d.AddText(Ink.Italic, 14 * s, Ink.F(p.X + (w - nz) / 2, p.Y + h - 27 * s), Ink.C(Ink.Faded), note);
    }

    // ------------------------------------------------------------------ kitchen

    void KitchenTab(Building b, bool open)
    {
        var me = W.Player; var s = Ink.S; var fare = new (Dish d, string name, string copy, string what)[] { (Dish.Supper, "Supper", "Meat from the pan, greens, and as much gravy as the bread will hold.", "meat, vegetables and bread"), (Dish.Plate, "A plate of greens and bread", "For those who are not very hungry, or not very rich.", "vegetables and bread"), (Dish.Coffee, "Coffee", "Boiled since morning. It will keep you on your feet a while longer.", "coffee"), (Dish.Whiskey, "A glass of whiskey", "From the bottle under the counter. Good for the spirits, bad for the aim.", "whiskey") };
        Ink.Pane("fare", 560, -1, () =>
        {
            Ink.Say("Bill of fare", Ink.Head, 25); Ink.Say("Everything comes out of the larder. When that is empty, so are the plates.", Ink.Italic, 16, Ink.Faded); Ink.Gap(4);
            foreach (var (dish, name, copy, what) in fare)
            {
                var c = W.DishPrice(b, dish); if (dish == Dish.Whiskey && c == 0 && b.Kind != BKind.Saloon) continue; var on = open && c > 0 && me.Money >= c; Ink.Row(name, c > 0 ? Goods.Money(c) : "off the menu", col: c > 0 ? Ink.Black : Ink.Faded, size: 20); Ink.Say(c > 0 ? copy : $"The kitchen is out of {what}.", Ink.Italic, 16, c > 0 ? Ink.Faded : Ink.Red); Ink.Gap(1);
                if (Ink.Button(dish <= Dish.Plate ? "Order it" : "Have one", 110, on, size: 15.5f, tip: !open ? "There is nobody to serve you." : c > 0 && me.Money < c ? "You have not the money for it." : null)) { Try(W.By.Dine(b, dish), () => { _sound?.Coin(); Say(dish switch { Dish.Supper => "That was a proper meal.", Dish.Plate => "Plain, and it fills a corner.", Dish.Coffee => "Strong enough to stand a spoon in.", _ => "It goes down like a lamp." }, 3); }); } Ink.Gap(9);
            }
        });
        Ink.Beside(40); Ink.Pane("bath", -1, -1, () =>
        {
            Ink.Say("The bath", Ink.Head, 25); var p = ImGui.GetCursorScreenPos(); var w = Ink.Width; var h = 210 * s; Tub(ImGui.GetWindowDrawList(), p.X, p.Y + 4 * s, w, h); ImGui.Dummy(Ink.F(w, h + 10 * s)); var c = World.BathPrice(b); var coal = World.Free(b, G.Coal); Ink.Row("Hot water, soap and a towel", Goods.Money(c), size: 19); Ink.Say(coal > 0 ? "Puts new heart into anybody, and takes the cold out of your bones. A sack of coal goes under the boiler for each." : "The boiler is cold. There is no coal in the house.", Ink.Italic, 16, coal > 0 ? Ink.Faded : Ink.Red); Ink.Gap(3);
            if (Ink.Button("Take a bath", 0, open && coal > 0 && me.Money >= c, size: 17)) { Try(W.By.Bathe(b), () => { _sound?.Coin(); Say("You come out pink, clean, and a better person.", 4); }); }
            Ink.Gap(16); Ink.Hair(3); Ink.Row("Food", me.Food > 0.8f ? "well fed" : me.Food > 0.45f ? "peckish" : me.Food > 0.2f ? "hungry" : "starving"); Ink.Row("Rest", me.Rest > 0.75f ? "fresh" : me.Rest > 0.4f ? "a little tired" : me.Rest > 0.15f ? "tired" : "asleep on your feet"); Ink.Row("Spirits", me.Fun > 0.7f ? "high" : me.Fun > 0.35f ? "middling" : "low");
        });
    }

    static void Tub(ImDrawListPtr d, float x, float y, float w, float h)
    {
        var s = Ink.S; float cx = x + w / 2, by = y + h * 0.88f; d.AddRectFilled(Ink.F(x, y), Ink.F(x + w, y + h), Ink.C(0xF6ECD2, 0.75f)); d.AddRect(Ink.F(x, y), Ink.F(x + w, y + h), Ink.C(Ink.Black, 0.8f), 0, default, 1.6f * s); var ink = Ink.C(Ink.Black); for (var i = 0; i < 9; i++) d.AddLine(Ink.F(x + 8 * s, by + i * 2.4f * s), Ink.F(x + w - 8 * s, by + i * 2.4f * s), Ink.C(Ink.Black, 0.22f - i * 0.02f), 1);
        // tin sides, a rolled rim, water, and four feet
        var u = MathF.Min(w / 330, h / 190); float2 P(float a, float b) => Ink.F(cx + a * u, by - 8 * u + b * u); foreach (var fx in new[] { -72f, 72f }) { d.AddTriangleFilled(P(fx - 8, -10), P(fx + 8, -10), P(fx + MathF.Sign(fx) * 6, 8), ink); }
        float2[] body = [P(-118, -96), P(-112, -46), P(-92, -14), P(-62, -4), P(62, -4), P(92, -14), P(108, -40), P(112, -78)]; d.AddConcavePolyFilled(body, Ink.C(0xB9C0BE)); for (var i = 0; i < 26; i++) { var t = i / 25f; var bx = -104 + t * 208; d.AddLine(P(bx, -44 - (1 - t) * 14 + 14), P(bx * 0.84f, -8), Ink.C(Ink.Black, 0.10f + 0.28f * MathF.Abs(t - 0.4f)), 1); } for (var i = 0; i + 1 < body.Length; i++) d.AddLine(body[i], body[i + 1], ink, 2.4f * s);
        d.AddQuadFilled(P(-114, -80), P(110, -70), P(106, -62), P(-113, -70), Ink.C(0x9CC0C8, 0.9f)); d.AddLine(P(-122, -98), P(-60, -86), ink, 4 * s); d.AddLine(P(-60, -86), P(118, -78), ink, 4 * s); for (var i = 0; i < 11; i++) { var bx = -96 + i * 19 + MathF.Sin(i * 2.1f) * 5; var r = 5 + 3.5f * MathF.Abs(MathF.Sin(i * 1.7f)); d.AddCircleFilled(P(bx, -80 + i * 0.6f - r * 0.4f), r * u, Ink.C(0xFFFFFF, 0.92f), 16); d.AddCircle(P(bx, -80 + i * 0.6f - r * 0.4f), r * u, Ink.C(Ink.Black, 0.55f), 16, 1); }
        for (var i = 0; i < 4; i++) { var bx = -60 + i * 40f; float2? last = null; for (var j = 0; j <= 12; j++) { var t = j / 12f; var q = P(bx + MathF.Sin(t * 7 + Ink.T * 1.6f + i) * (4 + 5 * t), -96 - t * 62); if (last is { } l) d.AddLine(l, q, Ink.C(Ink.Black, 0.32f * (1 - t)), 1.6f * s); last = q; } }
    }

    // ------------------------------------------------------------------ the calendar

    /// <summary>How many of its days the world gets through in a second on this machine. Measured whenever it is done.</summary>
    double _dayRate = 0.45;
    static string Long(int days) { var y = days / Cal.DaysPerYear; var m = days % Cal.DaysPerYear / Cal.DaysPerMonth; var d = days % Cal.DaysPerMonth * 5; var l = new List<string>(); if (y > 0) l.Add(y == 1 ? "a year" : $"{y} years"); if (m > 0) l.Add(m == 1 ? "a month" : $"{m} months"); if (d > 0 && y == 0) l.Add($"{d} days"); return l.Count == 0 ? "no time" : string.Join(" and ", l); }

    void CalendarTab(Building b)
    {
        var me = W.Player; var s = Ink.S; var today = W.Day; var y0 = (int)Math.Floor(Cal.AbsDay(today) / (double)Cal.DaysPerYear); if (_calYear < y0 || _calYear > y0 + 10) _calYear = y0; if (_calPick <= today) _calPick = -1; _calTurn = Mx.MoveToward(_calTurn, 0, Dt * 4); var no = W.NoStay(b);
        Ink.Pane("months", 760, -1, () =>
        {
            var p0 = ImGui.GetCursorScreenPos(); if (Ink.Button("Earlier", 90, _calYear > y0, size: 15)) { _calYear--; _calTurn = 1; _sound?.Page(); } var year = $"{Cal.First + _calYear}"; var yz = Ink.Size(Ink.Head, 34, year).X; ImGui.GetWindowDrawList().AddText(Ink.Head, 34 * s, Ink.F(p0.X + (Ink.Width - yz) / 2 + _calTurn * 20 * s, p0.Y - 7 * s), Ink.C(Ink.Black, 1 - _calTurn * 0.8f), year); Ink.Beside(0); ImGui.SetCursorScreenPos(Ink.F(p0.X + Ink.Width - 92 * s + ImGui.GetCursorScreenPos().X * 0, p0.Y)); ImGui.SetCursorScreenPos(Ink.F(p0.X + 760 * s - 100 * s, p0.Y)); if (Ink.Button("Later", 90, _calYear < y0 + 10, size: 15)) { _calYear++; _calTurn = 1; _sound?.Page(); } Ink.Gap(5);
            var gap = 12f; var each = (Ink.Width / s - gap * 3) / 4; var born = ((Cal.AbsDay(me.BornDay) % Cal.DaysPerYear) + Cal.DaysPerYear) % Cal.DaysPerYear;
            for (var m = 0; m < 12; m++)
            {
                if (m % 4 != 0) Ink.Beside(gap); var p = ImGui.GetCursorScreenPos(); ImGui.PushID(m); ImGui.BeginGroup(); var d = ImGui.GetWindowDrawList(); var hue = m switch { 11 or 0 or 1 => 0xB9C6CEu, 2 or 3 or 4 => 0xC4CE9Eu, 5 or 6 or 7 => 0xE6CC84u, _ => 0xD8A472u }; var h = 184f; d.AddRectFilled(p, Ink.F(p.X + each * s, p.Y + h * s), Ink.C(0xFFF8E6, 0.42f)); d.AddRectFilled(p, Ink.F(p.X + each * s, p.Y + 34 * s), Ink.C(hue, 0.85f)); d.AddRect(p, Ink.F(p.X + each * s, p.Y + h * s), Ink.C(Ink.Black, 0.55f), 0, default, 1.2f * s); d.AddLine(Ink.F(p.X, p.Y + 34 * s), Ink.F(p.X + each * s, p.Y + 34 * s), Ink.C(Ink.Black, 0.55f), 1.2f * s);
                var name = Cal.Months[m]; var z = Ink.Size(Ink.Bold, 17, name).X; d.AddText(Ink.Bold, 17 * s, Ink.F(p.X + (each * s - z) / 2, p.Y + 7 * s), Ink.C(Ink.Black), name); var cw = each / 3; var ch = (h - 34) / 2;
                for (var i = 0; i < Cal.DaysPerMonth; i++)
                {
                    var abs = _calYear * Cal.DaysPerYear + m * Cal.DaysPerMonth + i; var day = abs - Cal.StartMonth * Cal.DaysPerMonth; float x = p.X + i % 3 * cw * s, y = p.Y + (34 + i / 3 * ch) * s; ImGui.SetCursorScreenPos(Ink.F(x, y)); var ok = day > today; var hit = Ink.Press(Ink.F(cw * s, ch * s), out var hot, ok); var q = Ink.F(x + cw * s, y + ch * s); var pick = day == _calPick; var within = _calPick > 0 && day > today && day < _calPick;
                    if (pick) d.AddRectFilled(Ink.F(x + 2 * s, y + 2 * s), Ink.F(q.X - 2 * s, q.Y - 2 * s), Ink.C(Ink.Red)); else if (hot) d.AddRectFilled(Ink.F(x + 2 * s, y + 2 * s), Ink.F(q.X - 2 * s, q.Y - 2 * s), Ink.C(Ink.Red, 0.18f)); else if (within) d.AddRectFilled(Ink.F(x + 1 * s, y + 1 * s), Ink.F(q.X - 1 * s, q.Y - 1 * s), Ink.C(Ink.Red, 0.09f));
                    var n = $"{1 + i * 5}"; var nz = Ink.Size(Ink.Head, 23, n); var sunday = Cal.IsSunday(day); d.AddText(Ink.Head, 23 * s, Ink.F(x + (cw * s - nz.X) / 2, y + 12 * s), Ink.C(pick ? Ink.Sheet : sunday ? Ink.Red : Ink.Black, ok || pick || day == today ? 1 : 0.32f), n);
                    var wd = Cal.Weekday(day)[..3]; var wz = Ink.Size(Ink.Italic, 12.5f, wd).X; d.AddText(Ink.Italic, 12.5f * s, Ink.F(x + (cw * s - wz) / 2, y + 44 * s), Ink.C(pick ? Ink.Sheet : Ink.Faded, ok || pick || day == today ? 1 : 0.4f), wd);
                    if (day < today) { d.AddLine(Ink.F(x + 14 * s, y + ch * s - 18 * s), Ink.F(q.X - 14 * s, y + 14 * s), Ink.C(Ink.Black, 0.38f), 1.4f * s); } if (day == today) d.AddCircle(Ink.F(x + cw * s / 2, y + 26 * s), 20 * s, Ink.C(Ink.Red), 32, 2 * s); if (abs % Cal.DaysPerYear == born) { Ink.Diamond(d, q.X - 10 * s, y + 10 * s, 4.5f * s, Ink.C(pick ? Ink.Sheet : Ink.Blue)); } if (W.Me.Loan > 0 && day == W.Me.LoanDue) Ink.Diamond(d, x + 10 * s, y + 10 * s, 4.5f * s, Ink.C(Ink.Red));
                    if (hit) { _calPick = day; _sound?.Click(); }
                }
                ImGui.SetCursorScreenPos(p); ImGui.Dummy(Ink.F(each * s, h * s)); ImGui.EndGroup(); ImGui.PopID(); if (m % 4 == 3) Ink.Gap(2);
            }
        });
        Ink.Beside(30); Ink.Pane("until", -1, -1, () =>
        {
            Ink.Say("Settle in for a while", Ink.Head, 23); Ink.Say("Help about the house for your bed and board, and let the world get on without you. You will want for nothing. Everybody else goes on living, dying, building and quarrelling as they please, and you grow older with the rest.", Ink.Body, 16.5f); Ink.Gap(5); Ink.Label("Quickly"); var ds = Cal.DaysPerMonth; foreach (var (n, k) in new[] { ("A month", ds), ("A season", ds * 3), ("Half a year", ds * 6), ("A year", ds * 12) }) { if (Ink.Button(n, 128, true, _calPick == today + k, size: 15)) { _calPick = today + k; _calYear = (int)Math.Floor(Cal.AbsDay(_calPick) / (double)Cal.DaysPerYear); _sound?.Click(); } if (n is "A month" or "Half a year") Ink.Beside(8); } Ink.Hair(6);
            if (_calPick < 0) { Ink.Say("Choose a day in the calendar.", Ink.Italic, 17, Ink.Faded); if (no != null) { Ink.Gap(4); Ink.Say(no, Ink.Italic, 16.5f, Ink.Red); } return; } var days = _calPick - today; var age = me.Age(_calPick); Ink.Say(Cal.Date(_calPick), Ink.Head, 22, Ink.Red); Ink.Row("From today", Long(days)); Ink.Row("Season", Cal.Season(_calPick)); Ink.Row("Your age then", $"{age}{(age > me.Age(today) ? "" : ", as now")}"); var secs = days / Math.Max(0.05, _dayRate); Ink.Row("It will take", secs < 50 ? $"about {Math.Max(5, (int)Math.Ceiling(secs / 5) * 5)} seconds" : secs < 90 ? "about a minute" : $"about {Math.Round(secs / 60)} minutes");
            if (W.Me.Loan > 0 && W.Me.LoanDue < _calPick) Ink.Say($"Your {Goods.Money(W.Me.Loan)} to the bank fall due on {Cal.Date(W.Me.LoanDue)}.", Ink.Italic, 16, Ink.Red); if (W.Company().Any()) Ink.Say("Whoever rides with you will go their own way.", Ink.Italic, 16, Ink.Faded); if (W.Me.RoomAt == b.Id && W.Me.RoomUntil >= today) { } Ink.Gap(8);
            if (Ink.Button("Let it go by", -1, no == null, true, no, 19)) { Try(W.By.BeginStay(b, _calPick * 1440.0 + 8 * 60), () => { if (_hushed == null) BeginWaiting(); }); } if (no != null) { Ink.Gap(3); Ink.Say(no, Ink.Italic, 16.5f, Ink.Red); } else { Ink.Gap(4); Ink.Say("You can stop at any time.", Ink.Italic, 15.5f, Ink.Faded); }
        });
    }

    // ------------------------------------------------------------------ the weeks going by

    INarrator _hushed; long _stayT; float _wait, _leafOff; int _wasDay; string _newsLine; float _newsAge; int _newsSeen; float _zoomWas;
    void BeginWaiting()
    {
        Page = Leaf.None; _hushed = W.Narrator; W.Narrator = new OfflineNarrator(); _stayT = System.Diagnostics.Stopwatch.GetTimestamp(); _wait = 0; _wasDay = W.Day; _leafOff = 0; _newsLine = null; _newsSeen = W.Events.Count; _zoomWas = Scene.ZoomTo; if (W.B(W.Me.Stay.At) is { } b) { Scene.Free = true; Scene.FreeAt = b.Center; Scene.ZoomTo = 46; } else Scene.ZoomTo = 34; _sound?.Page();
    }
    void DoneWaiting()
    {
        if (_hushed != null) { W.Narrator = _hushed; _hushed = null; } Scene.Free = false; Scene.ZoomTo = _zoomWas > 1 ? _zoomWas : 15; if (W.LastStay is { } s) { var took = (System.Diagnostics.Stopwatch.GetTimestamp() - _stayT) / (double)System.Diagnostics.Stopwatch.Frequency; var days = (s.Until - s.Began) / 1440; if (took > 2 && days > 1) _dayRate = days / took; _missed = W.Missed(s, 26); if (W.Player.Alive && (s.At >= 0 || days > 1.5)) { Page = Leaf.Since; _sound?.Page(); } } _wait = 0; W.Fx.Clear(); _acc = 0; Speed = 1; _toldDay = W.Day;
    }
    int _toldDay; List<WorldEvent> _missed;

    /// <summary>A tear-off calendar over the town, one leaf for every day, and a line of what is being talked about.</summary>
    void Waiting2()
    {
        if (W.Me.Stay is not { } st) { DoneWaiting(); return; } _wait = Math.Min(1, _wait + Dt * 1.4f); var d = ImGui.GetBackgroundDrawList(); var io = ImGui.GetIO().DisplaySize; var s = Ink.S; var k = Mx.Smooth(0, 1, _wait); d.AddRectFilledMultiColor(Ink.F(0, 0), io, Ink.C(0x0A0604, 0.10f * k), Ink.C(0x0A0604, 0.10f * k), Ink.C(0x0A0604, 0.55f * k), Ink.C(0x0A0604, 0.55f * k)); if (W.Day != _wasDay) { _wasDay = W.Day; _leafOff = 1; } _leafOff = Mx.MoveToward(_leafOff, 0, Dt * 3.2f);
        float w = 300 * s, h = 330 * s, x = (io.X - w) / 2, y = io.Y * 0.17f; for (var i = 4; i > 0; i--) Ink.Sheet_(d, x + i * 2.4f * s, y + i * 3 * s, w, h, k, false, 0.05f * i); Leaf1(W.Day, 0, 0, k); if (_leafOff > 0) Leaf1(W.Day - 1, (1 - _leafOff) * 190 * s, (1 - _leafOff), k * _leafOff * _leafOff);
        void Leaf1(int day, float off, float turn, float a)
        {
            float lx = x + off * 0.7f, ly = y - off * 0.35f; Ink.Sheet_(d, lx, ly, w, h, a, false); d.AddRectFilled(Ink.F(lx, ly), Ink.F(lx + w, ly + 58 * s), Ink.C(Ink.Red, a)); void Mid(string t, ImFontPtr f, float size, float ty, uint c) { var z = Ink.Size(f, size, t).X; d.AddText(f, size * s, Ink.F(lx + (w - z) / 2, ly + ty * s), Ink.C(c, a), t); } Mid(Cal.Months[Cal.Month(day)].ToUpperInvariant(), Ink.Head, 29, 12, Ink.Sheet); Mid($"{Cal.DayOfMonth(day)}", Ink.Head, 138, 74, Cal.IsSunday(day) ? Ink.Red : Ink.Black); Mid(Cal.Weekday(day), Ink.Italic, 22, 236, Ink.Faded); Mid($"{Cal.Year(day)}", Ink.Head, 27, 268, Ink.Black);
            if (turn == 0) { d.AddCircleFilled(Ink.F(lx + w * 0.3f, ly + 9 * s), 4 * s, Ink.C(0x1A0E08, a), 12); d.AddCircleFilled(Ink.F(lx + w * 0.7f, ly + 9 * s), 4 * s, Ink.C(0x1A0E08, a), 12); }
        }
        // what people are saying
        _newsAge += Dt; if (_newsAge > 2.6f || _newsLine == null) { WorldEvent best = null; for (var i = Math.Max(_newsSeen, W.Events.Count - 400); i < W.Events.Count; i++) if (W.Events[i] is var e && !string.IsNullOrEmpty(e.Text) && e.Kind is not (Ev.Shortage or Ev.Glut or Ev.Hired or Ev.TrainIn) && (best == null || e.Weight > best.Weight)) best = e; _newsSeen = W.Events.Count; if (best != null) { _newsLine = best.Text; _newsAge = 0; } } void Line(string t, ImFontPtr f, float size, float ty, uint c, float a) { var z = Ink.Size(f, size, t).X; if (z > io.X * 0.86f) { size *= io.X * 0.86f / z; z = io.X * 0.86f; } Ink.Over(d, t, f, size, (io.X - z) / 2, ty, c, a * k); }
        var ride = st.At < 0; var town = ride ? W.TrainStop >= 0 ? W.T(W.B(W.StopB[W.TrainStop]).Town) : W.StageBy(W.Me.Coach) is { } line ? W.EndOf(line, W.Me.CoachTo) : null : W.T(W.B(st.At)?.Town ?? 0); Line(ride ? $"On the {(W.TrainStop >= 0 ? "train" : "stagecoach")} to {town?.Name}, {Cal.Clock(W.Time)}, {W.TempAt(W.Player.Pos):0}°." : $"{town?.Name ?? "Out in the country"}, {W.TempAt(W.B(st.At)):0}°. {(town != null ? $"{town.Pop} people live here." : "")}", Ink.Body, 20, y + h + 30 * s, Ink.Sheet, 1); if (_newsLine != null) Line(_newsLine, Ink.Italic, 21, y + h + 62 * s, Ink.Shade, Mx.Sat(_newsAge * 3) * Mx.Sat(1.2f - (_newsAge - 3.2f)));
        float bw = 560 * s, bx = (io.X - bw) / 2, by = y + h + 112 * s; var done = (float)Math.Clamp((W.Time - st.Began) / Math.Max(1, st.Until - st.Began), 0, 1); d.AddLine(Ink.F(bx, by), Ink.F(bx + bw, by), Ink.C(Ink.Sheet, 0.35f * k), 2 * s); d.AddLine(Ink.F(bx, by), Ink.F(bx + bw * done, by), Ink.C(Ink.Sheet, 0.95f * k), 2.4f * s); Ink.Diamond(d, bx + bw * done, by, 7 * s, Ink.C(Ink.Sheet, k)); Line(ride ? $"about {Cal.Clock(st.Until)}{(Cal.Day(st.Until) != W.Day ? ", " + Cal.Date(Cal.Day(st.Until)) : "")}" : $"until {Cal.Date(Cal.Day(st.Until))}", Ink.Italic, 17, by + 14 * s, Ink.Shade, 1); Line("Press E or Escape to stop here", Ink.Italic, 16, by + 40 * s, Ink.Shade, 0.8f);
        if (_wait > 0.5f && (Hit(ImGuiKey.E) || Hit(ImGuiKey.Escape))) { W.By.EndStay().Then(_ => { if (_hushed != null) DoneWaiting(); }); }
    }

    // ------------------------------------------------------------------ what was missed

    void SincePage()
    {
        if (W.LastStay is not { } st || _missed == null) { Page = Leaf.None; return; } var me = W.Player; var from = Cal.Day(st.Began); var to = Cal.Day(st.Until); if (!Ink.Open("since", 1180, 850, st.At < 0 ? "While you were on the road" : "While you were in")) Page = Leaf.None; Ink.Centre($"{Cal.Date(from)} to {Cal.Date(to)}: {Long(to - from)}", Ink.Italic, 19, Ink.Faded); Ink.Rule(2); var s = Ink.S;
        Ink.Pane("events", 660, -58, () =>
        {
            if (_missed.Count == 0) Ink.Say("Nothing that anybody could remember.", Ink.Italic, 18, Ink.Faded); var month = -1; foreach (var e in _missed) { var day = Cal.Day(e.Time); var m = Cal.AbsDay(day) / Cal.DaysPerMonth; if (m != month) { month = m; Ink.Gap(5); Ink.Label($"{Cal.Months[Cal.Month(day)]} {Cal.Year(day)}"); } var close = e.Kind is Ev.Death or Ev.Killing or Ev.Funeral or Ev.Birth or Ev.Wedding && new[] { e.Who, e.Whom }.Any(i => W.P(i) is { IsPlayer: false } q && (q.LikeOf(W.You) > 0.25f || me.Spouse == i || me.Kids.Contains(i))); var place = e.Town >= 0 && e.Town < W.Towns.Count && !(e.Text ?? "").Contains(W.Towns[e.Town].Name) ? W.Towns[e.Town].Name + ": " : ""; var line = place + e.Text; Ink.Say(line.Length > 0 ? char.ToUpperInvariant(line[0]) + line[1..] : line, close ? Ink.Bold : Ink.Body, 17.5f, close ? Ink.Red : Ink.Black); }
        });
        Ink.Beside(36); Ink.Pane("figures", -1, -58, () =>
        {
            Ink.Say("The towns", Ink.Head, 22); for (var i = 0; i < W.Towns.Count; i++) { var t = W.Towns[i]; var was = i < st.Pops.Length ? st.Pops[i] : 0; var n = t.Pop - was; Ink.Row(t.Name, $"{t.Pop}", note: n == 0 ? "no change" : was == 0 ? "new on the map" : $"{(n > 0 ? "+" : "−")}{Math.Abs(n)}", col: n < -8 ? Ink.Red : Ink.Black); }
            int born = 0, died = 0, came = 0; for (var i = 0; i < W.People.Count; i++) { var q = W.People[i]; if (i >= st.Heads) { if (q.BornDay >= from) born++; else came++; } if (q.Dead && q.DiedDay >= from) died++; } Ink.Gap(4); Ink.Row("Born", $"{born}"); Ink.Row("Buried", $"{died}"); Ink.Row("Newcomers", $"{came}"); Ink.Gap(8);
            var town = W.B(st.At)?.Town ?? -1; if (town >= 0) { Ink.Say($"Prices in {W.Towns[town].Name}", Ink.Head, 22); var l = Enumerable.Range(0, Math.Min(Goods.N, st.Prices.Length)).Where(i => st.Prices[i] > 0).Select(i => (g: (G)i, was: st.Prices[i], now: W.PriceIn(town, (G)i))).Where(q => Math.Abs(q.now - q.was) >= 2 || q.was < 12 && q.now != q.was).OrderByDescending(q => Math.Abs(Math.Log(Math.Max(1, q.now) / (double)q.was))).Take(9).ToList(); if (l.Count == 0) Ink.Say("Much as they were.", Ink.Italic, 17, Ink.Faded); foreach (var (g, was, now) in l) Ink.Row(Goods.Name(g), Goods.Money(now), note: $"was {Goods.Money(was)}", col: now > was * 1.4f ? Ink.Red : now < was * 0.72f ? Ink.Green : Ink.Black); Ink.Gap(8); }
            Ink.Say("Yourself", Ink.Head, 22); Ink.Row("Age", $"{me.Age(W.Day)}"); Ink.Row("In your purse", Goods.Money(me.Money), note: me.Money != st.Purse ? $"was {Goods.Money(st.Purse)}" : null); if (W.Me.Bank > 0) Ink.Row("In the bank", Goods.Money(W.Me.Bank)); if (W.Me.Loan > 0) Ink.Row("Owed to the bank", Goods.Money(W.Me.Loan), col: Ink.Red);
        });
        Ink.Hair(4); if (Ink.Button("Back into the world", 0, true, true, size: 18)) Page = Leaf.None; Ink.Close();
    }
}
