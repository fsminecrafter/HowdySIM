namespace HowdySim.Sim;

/// <summary>Having a gun made: paid for over the counter, put on the bench with the shop's own iron and wood, and set aside when it is done.</summary>
public sealed partial class World
{
    public int OnOrder(Building b, G g) { var n = 0; foreach (var o in Me.Orders) if (o.B == b.Id && o.Good == g) n++; return n; }
    public bool Makes(Building b, G g) { foreach (var r in b.Spec.Recipes) foreach (var q in r.Out) if (q.Good == g) return true; return false; }

    /// <summary>Pays for one to be made. Says why not, if not.</summary>
    public string Bespeak(Building b, G g)
    {
        var p = Player; if (b.Biz is not { Closed: false } || !Makes(b, g)) return "They do not make those here."; if (OnOrder(b, g) > 0) return "One is being made for you already."; var c = Ask(b, g); if (p.Money < c) return "You cannot pay for it.";
        p.Money -= c; Earn(b, c); Me.Orders.Add(new Commission { B = b.Id, Good = g, Paid = c, Day = Day }); foreach (var r in b.Spec.Recipes) if (r.Out[0].Good == g) foreach (var i in r.In) b.Biz.Want[(int)i.Good] = Math.Max(b.Biz.Want[(int)i.Good], i.N * 2); return null;
    }

    /// <summary>Takes whatever is finished and waiting. Returns how many pieces that was.</summary>
    public int Collect(Building b)
    {
        var n = 0; for (var i = Me.Orders.Count - 1; i >= 0; i--) { var o = Me.Orders[i]; if (o.B != b.Id || !o.Ready) continue; ref var held = ref b.Biz.Reserved[(int)o.Good]; held = Math.Max(0, held - 1); if (b.Stock[(int)o.Good] <= 0) { o.Ready = false; continue; } if (Room(o.Good) <= 0) { held++; Toast(NoRoom(o.Good)); continue; } Move(b.Stock, Player.Inv, o.Good, 1); Me.Orders.RemoveAt(i); n++; }
        return n;
    }

    void TickOrders()
    {
        for (var i = Me.Orders.Count - 1; i >= 0; i--)
        {
            var o = Me.Orders[i]; var b = B(o.B); if (b?.Biz is not { Closed: false } || b.Ruined) { var back = b?.Biz == null ? 0 : Math.Min(o.Paid, b.Biz.Till); if (b?.Biz != null) b.Biz.Till -= back; Player.Money += back; Me.Orders.RemoveAt(i); Toast($"The {Goods.Name(o.Good).ToLowerInvariant()} you ordered will never be made.{(back > 0 ? $" You get {Goods.Money(back)} back." : " Your money is gone with the shop.")}"); continue; }
            if (o.Ready || Free(b, o.Good) <= 0) continue; b.Biz.Reserved[(int)o.Good]++; o.Ready = true; Toast($"The {Goods.Name(o.Good).ToLowerInvariant()} you ordered is ready at {b.Biz.Name}.");
        }
    }
}
