using System.Numerics;
namespace HowdySim.Sim;

/// <summary>Getting a friend out of the cells: for money, with the keys, or through a hole in the wall. For those who play together; alone there is nobody to do it.</summary>
public sealed partial class World
{
    const float CellBars = 6.6f;

    /// <summary>What it costs to have somebody let go now: twenty dollars for every day they still have to sit, and five at the least.</summary>
    public long BailOf(Person q) => Math.Max(500, (long)Math.Ceiling(Math.Max(0, q.JailUntil - Time) / 1440 * 20) * 100);
    /// <summary>The other players who sit in this jail.</summary>
    List<Person> HeldIn(Building b, int but) { var l = new List<Person>(); foreach (var s in _seats) if (!s.Left && s.Body != but && P(s.Body) is { Alive: true } q && q.JailAt == b.Id && q.JailUntil > Time) l.Add(q); return l; }
    /// <summary>Somebody of the law who is on their feet and near enough to have a word to say about an open cell.</summary>
    Person Turnkey(Building b)
    {
        foreach (var q in PeopleNear(b.Center.X, b.Center.Y, 26)) if (q.Alive && !q.IsPlayer && IsLaw(q) && q.Town == b.Town && q.Pose != Pose.Sleep && q.JailUntil <= Time && q.Surrender <= 0 && q.Captor < 0 && q.Health >= 35 && (q.In == b.Id || q.In < 0)) return q; return null;
    }
    static int CellAt(Building b, float u) => Math.Clamp((int)((u - 0.3f) / ((b.W - 0.6f) / 3)), 0, 2);
    /// <summary>The place before the bars of the cell somebody sits in.</summary>
    Vector2 BarsOf(Building b, Person q) => b.ToWorld(0.3f + (CellAt(b, b.ToLocal(q.X, q.Y).X) + 0.5f) * (b.W - 0.6f) / 3, CellBars - 0.8f);

    /// <summary>A cell to oneself where there is one, and otherwise at least a place of one's own.</summary>
    SpotItem OwnCell(Building b, Person o)
    {
        var l = PlanOf(b).Spots.FindAll(s => s.Kind == Spot.Cell); if (l.Count < 6) return PickSpot(b, Spot.Cell, o.Id % 3, o); var held = HeldIn(b, o.Id); foreach (var i in new[] { 0, 2, 4, 1, 3, 5 }) { var at = b.ToWorld(l[i].U, l[i].V); if (!held.Exists(q => Vector2.Distance(q.Pos, at) < 0.4f)) return l[i]; } return l[0];
    }

    void CellOptions(Person p, Building b, Action<Act, string, int, float, float> add)
    {
        if (b.Kind != BKind.Sheriff || p.Level != 0 || _seats.Count < 2) return;
        foreach (var q in HeldIn(b, p.Id)) { add(Act.Bail, $"Pay bail for {q.First} ({Goods.Money(BailOf(q))})", q.Id, p.X, p.Y); var at = BarsOf(b, q); if (Vector2.Distance(at, p.Pos) < 2.4f) add(Act.Unlock, $"Unlock the cell and let {q.First} out", q.Id, at.X, at.Y); }
    }
    string Bail(Person p, Person q)
    {
        if (B(p.In) is not { Kind: BKind.Sheriff } b || q is not { Alive: true } || q.JailAt != b.Id || q.JailUntil <= Time) return "There is nobody to pay for any more."; if (Me.Masked) return "Nobody takes bail from somebody with a kerchief over the face."; if (PriceOn(p, b.Town) > 0) return "You are wanted here yourself. They would sooner put you in the next cell.";
        var c = BailOf(q); if (p.Money < c) return $"Bail for {q.First} is {Goods.Money(c)}, and you have {Goods.Money(p.Money)}."; var t = T(b.Town); p.Money -= c; t.Treasury += c; t.Took += c; q.JailUntil = Time; /* the rest is as on any day somebody is let go */
        Emit(Fxk.Coin, p.X, p.Y); Happen(Ev.Jail, $"{p.Name} put up {Goods.Money(c)} in bail for {q.Name}, who left the {t.Name} cells.", 0.4f, p.X, p.Y, p.Id, q.Id, b.Id, t.Id); Toast($"You pay {Goods.Money(c)}, and {q.First} is let go."); Tell(q, $"{p.First} paid {Goods.Money(c)} to get you out."); return null;
    }
    string Unlock(Person p, Person q)
    {
        if (B(p.In) is not { Kind: BKind.Sheriff } b || q is not { Alive: true } || q.JailAt != b.Id || q.JailUntil <= Time) return "The cell is empty."; if (Turnkey(b) is { } law) return $"Not while {law.Name} is on their feet. Deal with the law first, or pay the bail."; Begin(Act.Unlock, q.Id, 5, "trying the keys"); return null;
    }
    void UnlockStep(Person p)
    {
        if (P(BusyId) is not { Alive: true } q || B(p.In) is not { Kind: BKind.Sheriff } b || q.JailAt != b.Id || q.JailUntil <= Time) { Busy = null; return; } if (Turnkey(b) is { } law) { Busy = null; Toast($"{law.Name} is here. Leave the keys be."); return; }
        p.Pose = Pose.Crouch; p.Dir = Mx.TurnToward(p.Dir, MathF.Atan2(q.Y - p.Y, q.X - p.X), 0.9f); if ((int)(BusyT / 0.8f) != (int)((BusyT - Dt) / 0.8f)) Emit(Fxk.Coin, p.X, p.Y); if (BusyT < BusyNeed) return; Busy = null;
        Crime(p, Ev.Escape, $"{p.Name} took the keys and let {q.Name} out of the {T(b.Town)?.Name} cells.", 3000, p.X, p.Y, -1, b.Id); Toast($"The cell is open. Run, both of you."); LetLoose(q, b, $"{q.Name} is gone from the {T(b.Town)?.Name} cells. The door stood open.", "The cell is open. Run."); SetDown(q, BarsOf(b, q));
    }
    static void SetDown(Person q, Vector2 to) { q.X = q.LastX = to.X; q.Y = q.LastY = to.Y; q.Path = null; }

    /// <summary>A player gets out before their time. What they still had to sit for is held against them again, and breaking jail on top of it.</summary>
    void LetLoose(Person q, Building b, string news, string word)
    {
        using var served = As(q); var owed = Math.Max(1500, BailOf(q)); q.JailUntil = -1; q.JailAt = -1; q.Plan.Clear(); if (q.Pose == Pose.Sit) q.Pose = Pose.Stand; Toast(word); var e = Happen(Ev.Escape, news, 0.7f, q.X, q.Y, q.Id, -1, b.Id, b.Town); e.Amount = owed; LawLearns(e, T(b.Town));
    }
    /// <summary>Is one of these holes in the wall of the very cell somebody sits in? Then they can walk out by themselves; otherwise the bars are still in the way.</summary>
    static bool Beside(Building b, Person q, List<Vector2> holes) { var at = b.ToLocal(q.X, q.Y); foreach (var h in holes) if (h.Y > CellBars + 0.4f && CellAt(b, h.X) == CellAt(b, at.X)) return true; return false; }
}
