using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>
/// The town the territory is governed from. Its hall has the dome, the land office sits there, and every map marks it with
/// a star. A capital that dies out loses the seat to the biggest city that is left.
/// </summary>
public sealed partial class World
{
    /// <summary>The town that has the government; below nought until somebody has chosen one.</summary>
    public int CapitalId = -1;
    [JsonIgnore] public Town Capital => (uint)CapitalId < (uint)Towns.Count ? Towns[CapitalId] : null;
    public bool IsCapital(Town t) => t != null && t.Id == CapitalId;
    /// <summary>Is this the hall with the dome, where land is sold?</summary>
    public bool IsCapitol(Building b) => b is { Kind: BKind.TownHall } && b.Town == CapitalId;

    /// <summary>How good a seat a town makes: a city, well placed for everybody, and of some size.</summary>
    float SeatWorth(Town t)
    {
        if (Ours(t.Founder) && t.Pop < 60) return -1e9f; var mid = new Vector2(S / 2f); var off = Vector2.Distance(new(t.CX, t.CY), mid) / S; return (t.Role == 0 ? 2 : 0) + MathF.Min(2, t.Pop / 200f) + MathF.Min(0.6f, t.Wealth / 12000000f) - off * 1.4f + Mx.Hash01(Seed, t.Id, 611) * 0.55f;
    }
    /// <summary>Picks the capital of a land that has none yet. The same land always gets the same one.</summary>
    public void ChooseSeat() { if (Capital != null || Towns.Count == 0) return; CapitalId = Towns.MaxBy(SeatWorth).Id; }

    /// <summary>The government does not stay in a ghost town.</summary>
    void MindSeat()
    {
        ChooseSeat(); if (Day % 6 != 3 || Capital is not { } c || c.Pop >= 14) return; var next = Towns.Where(t => t != c && t.Pop > Math.Max(40, c.Pop * 3)).MaxBy(SeatWorth); if (next == null) return; CapitalId = next.Id;
        foreach (var b in Buildings) if (b.Kind == BKind.TownHall && (b.Town == c.Id || b.Town == next.Id)) b.MeshVersion++;
        Happen(Ev.History, $"With hardly a soul left in {c.Name}, the government of the territory has packed its papers and moved to {next.Name}, which is now the capital.", 0.9f, next.CX, next.CY, town: next.Id);
    }

    /// <summary>What a town is, in a few words, for a map or a welcome.</summary>
    public string Title(Town t)
    {
        if (IsCapital(t)) return "The capital of the territory"; if (t.Founder == You) return t.Pop < 40 ? "Your settlement" : t.Pop < 120 ? "Your town" : "Your city"; if (Else(t.Founder) && t.Pop < 40) return "A new settlement";
        return t.Kind switch { "city" => "A railroad city", "mining" => "A mining town", "cattle" => "A cattle town", "farming" => "A farming town", "timber" => "A timber town", _ => "A town" };
    }
}
