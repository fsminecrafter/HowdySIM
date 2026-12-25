using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>How things stand with the law: the notice in the corner, and the marks over people who are looking at you.</summary>
public sealed partial class App
{
    float _heatK, _starT; int _starsWere; readonly Dictionary<int, float> _marks = new();

    static void Star(ImDrawListPtr d, float x, float y, float r, uint fill, uint line, float w)
    {
        var p = new float2[10]; for (var i = 0; i < 10; i++) { var a = i * MathF.PI / 5 - MathF.PI / 2; var q = i % 2 == 0 ? r : r * 0.44f; p[i] = Ink.F(x + MathF.Cos(a) * q, y + MathF.Sin(a) * q); } if (fill >> 24 > 0) d.AddConcavePolyFilled(p, fill); for (var i = 0; i < 10; i++) d.AddLine(p[i], p[(i + 1) % 10], line, w); if (fill >> 24 > 0) for (var i = 0; i < 10; i += 2) d.AddCircleFilled(p[i], r * 0.13f, fill, 8);
    }

    static readonly string[] Standing = ["", "Wanted for questioning", "Wanted", "Wanted, dead or alive", "To be shot on sight", "A town locked down for you", "Hunted from town to town", "The whole county is after you"];
    static readonly string[] Temper = ["", "they take you in quietly", "patrols are out", "they shoot if you run", "they shoot on sight", "locked down", "locked down", "locked down"];

    /// <summary>Both notices, yours and the masked stranger's, and what the law is doing about the face you are showing. Returns the next free line.</summary>
    float Trouble(ImDrawListPtr d, Person me, float rx, float ry, float s)
    {
        var m = W.Me; var price = m.Masked ? m.MaskBounty : me.Bounty; var other = m.Masked ? me.Bounty : m.MaskBounty; var heat = W.Heat; _heatK = Mx.MoveToward(_heatK, heat >= 2 ? 1 : 0, Dt * 3); if (price <= 0 && other <= 0 && heat == 0 && m.Suspect < 0.1f) { _starsWere = 0; return ry; }
        var stars = World.Stars(price); if (stars != _starsWere) { if (stars > _starsWere) _starT = 1; _starsWere = stars; } _starT = Math.Max(0, _starT - Dt * 1.2f); var bw = 282 * s; var lines = 0; if (other > 0) lines++; if (heat > 0 || price > 0) lines++; var suspect = !m.Masked && m.MaskBounty > 0 && m.Suspect > 0.08f; var h = (price > 0 ? 131 : 34) * s + lines * 25 * s + (suspect ? 36 * s : 0); var flash = heat == 3 ? 0.5f + 0.5f * MathF.Sin(Ink.T * 7) : 0; Ink.Sheet_(d, rx - bw, ry, bw, h); if (_heatK > 0) d.AddRect(Ink.F(rx - bw + 4 * s, ry + 4 * s), Ink.F(rx - 4 * s, ry + h - 4 * s), Ink.C(Ink.Red, _heatK * (0.35f + 0.65f * flash)), 0, default, 3.5f * s);
        var y = ry + (price > 0 ? 12 : 17) * s; void Mid(string q, ImFontPtr f, float size, uint c, float a = 1) { var z = Ink.Size(f, size, q); var k = Math.Min(1, (bw - 24 * s) / z.X); d.AddText(f, size * k * s, Ink.F(rx - bw / 2 - z.X * k / 2, y), Ink.C(c, a), q); }
        if (price > 0)
        {
            Mid("WANTED", Ink.Head, 27, Ink.Red); y += 34 * s; for (var i = 0; i < 7; i++) { var on = i < stars; var pop = on && i == stars - 1 ? 1 + 0.5f * _starT * _starT : 1; Star(d, rx - bw / 2 + (i - 3) * 28 * s, y + 11 * s, 11 * s * pop, on ? Ink.C(0xB9862B) : 0, Ink.C(Ink.Black, on ? 0.9f : 0.35f), 1.3f * s); } y += 27 * s; Mid((m.Masked ? "A masked stranger, " : "") + Goods.Money(price), Ink.Bold, 17, Ink.Black); y += 21 * s; Mid(Standing[stars], Ink.Italic, 14.5f, Ink.Faded); y += 23 * s;
        }
        if (heat > 0 || price > 0)
        {
            var town = W.TownAt(me.X, me.Y) ?? W.NearestTown(me.X, me.Y, out _); var here = W.PriceOn(me, town.Id); var q = heat == 3 ? "They see you" : heat == 2 ? "They are searching" : heat == 1 ? "Somebody is looking hard" : here > 0 ? Temper[W.GradeIn(town.Id, m.Masked)] is { Length: > 0 } how ? $"{town.Name}: {how}" : $"Posted in {town.Name}" : $"Not known in {town.Name}"; Mid(q, Ink.Bold, 16, heat >= 2 ? Ink.Red : heat == 1 ? 0x7A4E12u : here > 0 ? Ink.Black : Ink.Green); y += 21 * s;
            var k = heat == 2 ? 1 - Mx.Sat((float)(W.Time - m.SeenAt) / 60) : heat == 1 ? m.Noticed : 0; if (k > 0) d.AddRectFilled(Ink.F(rx - bw / 2 - 90 * s * k, y - 1 * s), Ink.F(rx - bw / 2 + 90 * s * k, y + 2 * s), Ink.C(heat == 2 ? Ink.Red : 0x7A4E12u)); y += 4 * s;
        }
        if (other > 0) { Mid(m.Masked ? $"{me.Name}: {Goods.Money(other)}" : $"The masked stranger: {Goods.Money(other)}", Ink.Italic, 15.5f, Ink.Faded); y += 24 * s; }
        if (suspect) { Mid("You are dressed like the masked stranger", Ink.Italic, 14.5f, Ink.Red); y += 20 * s; d.AddRectFilled(Ink.F(rx - bw / 2 - 90 * s, y), Ink.F(rx - bw / 2 - 90 * s + 180 * s * Mx.Sat(m.Suspect), y + 4 * s), Ink.C(Ink.Red)); d.AddRect(Ink.F(rx - bw / 2 - 90 * s, y), Ink.F(rx - bw / 2 + 90 * s, y + 4 * s), Ink.C(Ink.Black, 0.6f), 0, default, 1); } return ry + h + 12 * s;
    }

    /// <summary>A filling eye over an officer who is wondering about you, a red mark over one who has stopped wondering, and the little ring while you use something.</summary>
    void Eyes(Person me)
    {
        var d = ImGui.GetBackgroundDrawList(); var s = Ink.S; var v = Scene.View; var io = ImGui.GetIO().DisplaySize;
        if (W.Heat > 0) foreach (var p in W.PeopleNear(me.X, me.Y, 48))
        {
            if (p.IsPlayer || !p.Alive) continue; var after = p.Plan.Count > 0 && p.Plan[0] is { K: HowdySim.Sim.Step.Arrest or HowdySim.Sim.Step.Attack } && p.Plan[0].A == W.You; var wonders = p.Id == W.NoticedBy && !after; if (!after && !wonders) continue; float x, y; if (Scene.HeadOf(p) is { } h) { var q = v.Project(h); x = q.X; y = q.Y - 22 * s; } else if (after) { var q = v.Project(new(p.X, p.Y, W.HeightAt(p.X, p.Y) + 2)); x = q.X; y = q.Y; } else continue;
            var off = x < 24 * s || y < 24 * s || x > io.X - 24 * s || y > io.Y - 24 * s; if (off) { var c = new Vector2(io.X / 2, io.Y / 2); var to = new Vector2(x, y) - c; var k = MathF.Min((c.X - 40 * s) / MathF.Max(1, MathF.Abs(to.X)), (c.Y - 40 * s) / MathF.Max(1, MathF.Abs(to.Y))); if (k < 1) { x = c.X + to.X * k; y = c.Y + to.Y * k; } } var sees = after && W.Heat == 3;
            if (after) { var pulse = sees ? 1 + 0.12f * MathF.Sin(Ink.T * 9) : 1; d.AddCircleFilled(Ink.F(x, y), 12 * s * pulse, Ink.C(sees ? 0x9E2B22u : 0x5A4A3Au, 0.92f), 24); d.AddCircle(Ink.F(x, y), 12 * s * pulse, Ink.C(Ink.Sheet, 0.9f), 24, 1.6f * s); var q = sees ? "!" : "?"; var z = Ink.Size(Ink.Head, 19, q); d.AddText(Ink.Head, 19 * s, Ink.F(x - z.X / 2, y - z.Y / 2), Ink.C(Ink.Sheet), q); }
            else { var k = W.Me.Noticed; d.PathArcTo(Ink.F(x, y + 13 * s), 20 * s, -2.50f, -0.64f, 16); d.PathStroke(Ink.C(0x1A120C, 0.85f), default, 5 * s); d.PathArcTo(Ink.F(x, y + 13 * s), 20 * s, -2.50f, -2.50f + 1.86f * k, 16); d.PathStroke(Ink.C((uint)Mb.Mix(0xF4E6BE, 0xD8402E, k)), default, 3 * s); d.PathArcTo(Ink.F(x, y - 11 * s), 20 * s, 0.64f, 2.50f, 16); d.PathStroke(Ink.C(0x1A120C, 0.85f), default, 2.5f * s); d.AddCircleFilled(Ink.F(x, y + 1 * s), (4 + 2 * k) * s, Ink.C((uint)Mb.Mix(0xF4E6BE, 0xD8402E, k)), 16); }
        }
        if (W.Using is { } use && Scene.HeadOf(me) is { } mine) { var q = v.Project(mine); float x = q.X, y = q.Y - 30 * s; var k = Mx.Sat(W.UsingT / MathF.Max(0.01f, W.UsingFor)); d.AddCircleFilled(Ink.F(x, y), 21 * s, Ink.C(Ink.Sheet, 0.95f), 32); d.AddCircle(Ink.F(x, y), 21 * s, Ink.C(Ink.Black, 0.8f), 32, 1.5f * s); Thing(d, use, x, y, 14 * s, Ink.C(Ink.Black)); d.PathArcTo(Ink.F(x, y), 21 * s, -MathF.PI / 2, -MathF.PI / 2 + MathF.Tau * k, 32); d.PathStroke(Ink.C(Ink.Red), default, 4 * s); }
    }
}
