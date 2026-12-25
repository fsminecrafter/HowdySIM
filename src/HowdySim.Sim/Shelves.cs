using System.Text;

namespace HowdySim.Sim;

/// <summary>What the people behind a counter know: what is really on their shelves, what it costs, what has run out, and what they would buy.</summary>
public sealed partial class World
{
    /// <summary>The places whose shelves this person knows by heart: where they serve, first, and whatever else they own.</summary>
    public List<Building> Counters(Person q)
    {
        var l = new List<Building>(); if (q == null) return l; void Try(Building b) { if (b is { Done: true, Ruined: false, Biz.Closed: false } && (b.Spec.Sells.Length > 0 || b.Kind == BKind.Livery) && !l.Contains(b)) l.Add(b); }
        if (SlotOf(q) is { } s && Serves(s.Trade)) Try(B(q.Job)); foreach (var b in Buildings) if (b.Biz != null && b.Biz.Owner == q.Id) Try(b); return l;
    }

    /// <summary>What one of these costs over the counter. Clothing starts at the plainest cut.</summary>
    long CounterPrice(Building b, G g) => Garb.Is(g) ? Enumerable.Range(0, Garb.Cuts(g).Length).Where(c => Garb.Cuts(g)[c].Price > 0).Min(c => GarbPrice(b, g, c)) : Ask(b, g);
    static string Each(G g) => Goods.Of(g).Unit is { Length: > 0 } u ? $"a {u}" : "each"; static string Low(G g) => Goods.Name(g) is var n && char.IsDigit(n[0]) ? n : n.ToLowerInvariant();
    string Priced(Building b, G g) => $"{(Garb.Is(g) ? "from " : "")}{Goods.Money(CounterPrice(b, g))} {Each(g)}";

    /// <summary>Everything a shopkeeper knows about the goods, for a narrator. Empty for people who keep no shop. With a name, only what goes by that name.</summary>
    public string Shelves(Person q, string name = null)
    {
        var l = Counters(q); if (l.Count == 0) return ""; var s = new StringBuilder(); if (!string.IsNullOrWhiteSpace(name) && GoodsIn(name) is { Count: > 0 } named) { foreach (var g in named.Take(6)) s.AppendLine(OneOf(l, g)); return s.ToString(); }
        foreach (var b in l.Take(3))
        {
            var z = b.Biz; s.AppendLine($"{z.Name}{(z.Owner == q.Id ? ", which is yours" : "")}{(q.In == b.Id || InYard(b, q) ? "" : " (you are not there now)")}. This is all there is to sell, with its price and how many are left:"); var gone = new List<string>(); var back = new List<string>();
            foreach (var g in b.Spec.Sells)
            {
                var n = Free(b, g); var hidden = b.Kind == BKind.Junk && UnderCounter(g); if (n <= 0) { if (!hidden) gone.Add(Low(g) + (z.Coming[(int)g] > 0 ? $" ({z.Coming[(int)g]} on the way)" : "")); continue; } var line = $"{Low(g)}, {Priced(b, g)}, {n} left"; if (hidden) back.Add(line); else s.AppendLine("- " + line);
            }
            if (b.Kind == BKind.Livery) s.AppendLine(HorseForSale(b) != null ? $"- a horse, {Goods.Money(HorsePrice)}" : "- no horse for sale just now"); if (gone.Count > 0) s.AppendLine($"Run out of: {string.Join(", ", gone)}.");
            if (back.Count > 0) s.AppendLine($"In the back room, {(Trusted(b) ? "which this stranger may know about" : "which you deny to this stranger, because you do not trust them yet")}: {string.Join("; ", back)}.");
            var need = Enumerable.Range(0, Goods.N).Where(i => z.Want[i] >= 2 && b.Stock[i] + z.Coming[i] < z.Want[i] * 0.4f && Bid(b, (G)i) > 0).OrderBy(i => b.Stock[i] / (float)z.Want[i]).ThenByDescending(i => z.Want[i] * Goods.All[i].Price).Take(4).Select(i => $"{Low((G)i)} ({Goods.Money(Bid(b, (G)i))} {Each((G)i)})").ToList(); if (need.Count > 0) s.AppendLine($"You are short of these and would buy them from anybody: {string.Join(", ", need)}.");
        }
        if (l.Count > 3) s.AppendLine($"You also own {string.Join(", ", l.Skip(3).Select(b => b.Biz.Name))}."); return s.ToString();
    }
    string OneOf(List<Building> mine, G g)
    {
        var s = new StringBuilder(); foreach (var b in mine) if (Stocks(b, g)) { var n = Free(b, g); s.Append($"{Goods.Name(g)} at {b.Biz.Name}: {(n > 0 ? $"{n} left, {Priced(b, g)}" : $"run out{(b.Biz.Coming[(int)g] > 0 ? $", {b.Biz.Coming[(int)g]} on the way" : ", none on the way")}")}. "); }
        if (s.Length == 0) s.Append($"{Goods.Name(g)}: you do not sell that. {(Elsewhere(mine[0], g) is { } o ? $"{o.Biz.Name} has it. " : "Nobody in town has any that you know of. ")}"); if (Bid(mine[0], g) is > 0 and var u) s.Append($"If somebody brought you some, you would pay {Goods.Money(u)} {Each(g)}."); return s.ToString().TrimEnd();
    }
    Building Elsewhere(Building b, G g) { Building best = null; foreach (var o in Buildings) if (o != b && o.Town == b.Town && o.Biz is { Closed: false } && o.Done && !o.Ruined && Stocks(o, g) && !(o.Kind == BKind.Junk && UnderCounter(g)) && Free(o, g) > 0 && (best == null || Ask(o, g) < Ask(best, g))) best = o; return best; }

    // ------------------------------------------------------------------ goods in somebody's words

    static readonly (string Word, G[] Goods)[] Slang = [("shotgun shell", [G.Shells]), ("12 gauge", [G.Shells, G.Slugs]), ("shell", [G.Shells]), ("slug", [G.Slugs]), ("rifle round", [G.Heavy, G.Ammo]), ("rifle ammo", [G.Heavy, G.Ammo]), ("rifle bullet", [G.Heavy, G.Ammo]), ("ammunition", [G.Ammo, G.Heavy, G.NineRev, G.Nine, G.Shells]), ("ammo", [G.Ammo, G.Heavy, G.NineRev, G.Nine, G.Shells]), ("bullet", [G.Ammo, G.Heavy, G.NineRev, G.Nine]), ("whisky", [G.Whiskey]), ("booze", [G.Whiskey]), ("liquor", [G.Whiskey]), ("lamp oil", [G.Kerosene]), ("oil", [G.Kerosene]), ("iron", [G.Iron]), ("lumber", [G.Lumber, G.Plank]), ("board", [G.Plank]), ("axe", [G.Broadaxe]), ("knive", [G.Knife]), ("jacket", [G.Jacket]), ("tonic", [G.Medicine]), ("fishing", [G.Tackle]), ("food", [G.Bread, G.Canned, G.Meat, G.Vegetables, G.Eggs]), ("something to eat", [G.Bread, G.Canned, G.Meat]), ("handgun", [G.Revolver, G.Snub, G.Derringer, G.Auto]), ("a gun", [G.Revolver, G.Rifle, G.Shotgun]), ("guns", [G.Revolver, G.Rifle, G.Shotgun]), ("scope", [G.Scope])];
    static readonly HashSet<string> Filler = ["and", "old", "fine", "good", "rough", "cut", "light", "street", "line", "second", "long", "double", "action", "army", "electric", "machine", "high", "nosed", "loading", "self", "action", "round", "gauge", "hook"];
    static List<string> Stems(string s) { var l = new List<string>(); foreach (var w in s.ToLowerInvariant().Split([' ', ',', '.', '-', '?', '!', '\'', '"', ';', ':', '(', ')'], StringSplitOptions.RemoveEmptyEntries)) l.Add(w.EndsWith("ches") || w.EndsWith("xes") || w.EndsWith("shes") ? w[..^2] : w.Length > 3 && w[^1] == 's' && w[^2] != 's' ? w[..^1] : w); return l; }
    /// <summary>The goods somebody means. The ones named in full, or else everything that shares a word with what was said.</summary>
    public static List<G> GoodsIn(string said)
    {
        var l = new List<G>(); if (string.IsNullOrWhiteSpace(said)) return l; var words = Stems(said); var flat = " " + string.Join(" ", words) + " "; foreach (var (w, gs) in Slang) if (flat.Contains($" {w} ")) { foreach (var g in gs) if (!l.Contains(g)) l.Add(g); flat = flat.Replace($" {w} ", " "); } words = Stems(flat);
        var part = new List<(G, int)>(); foreach (var g in Goods.All) { var name = Stems(g.Name); var hit = 0; foreach (var w in name) if (words.Contains(w) && !Filler.Contains(w)) hit++; if (hit == 0) continue; if (name.TrueForAll(words.Contains)) { if (!l.Contains(g.Id)) l.Add(g.Id); } else part.Add((g.Id, hit)); }
        l.RemoveAll(g => l.Exists(o => o != g && Stems(Goods.Name(o)) is var more && Stems(Goods.Name(g)) is var less && more.Count > less.Count && less.TrueForAll(more.Contains) && !more.Contains("shell"))); // a gold watch is not gold
        if (l.Count == 0) foreach (var (g, _) in part.OrderByDescending(p => p.Item2)) l.Add(g); return l;
    }
    /// <summary>Whether a sentence asks after goods, said to somebody who sells some.</summary>
    bool AsksForGoods(Person q, string l) { if (Counters(q).Count == 0) return false; if (l.Contains("in stock") || l.Contains("for sale") || l.Contains("do you sell") || l.Contains("your stock") || l.Contains("your shelves") || l.Contains("run out of")) return true; foreach (var w in new[] { "do you have", "have you", "you got", "got any", " any ", " sell", " buy", " need ", "looking for", " left", "some " }) if (l.Contains(w)) return GoodsIn(l).Count > 0; return false; }

    /// <summary>What a shopkeeper says without a narrator, about what was asked for or about the shelves as a whole.</summary>
    string ShelfTalk(Person q, string said)
    {
        var mine = Counters(q); var b = mine[0]; var s = new StringBuilder(); var low = " " + (said ?? "").ToLowerInvariant() + " "; var selling = low.Contains("you buy") || low.Contains("sell you") || low.Contains("want to sell") || low.Contains("like to sell") || low.Contains("can i sell"); bool Secret(G g) => b.Kind == BKind.Junk && UnderCounter(g) && !Trusted(b); var asked = GoodsIn(said); var here = asked.Where(g => Stocks(b, g)).ToList(); if (!selling && here.Count > 0) asked = here;
        foreach (var g in asked.Take(3))
        {
            if (s.Length > 0) s.Append(' '); if (selling) { s.Append(Bid(b, g) is > 0 and var u ? $"{Goods.Name(g)}? I'd give you {Goods.Money(u)} {Each(g)}." : $"I've no use for {Low(g)}."); continue; } var n = Free(b, g);
            s.Append(Secret(g) ? $"{Goods.Name(g)}? I don't know what you're talking about." : !Stocks(b, g) ? $"We don't sell {Low(g)}{(Elsewhere(b, g) is { } o ? $". Try {o.Biz.Name}" : "")}." : n <= 0 ? $"{Goods.Name(g)}? Clean out. {(b.Biz.Coming[(int)g] > 0 ? "More is on its way." : "I couldn't say when there'll be more.")}" : $"{Goods.Name(g)}, {Priced(b, g)}. {(n == 1 ? "It's the last one." : $"I've {n} left.")}");
        }
        if (s.Length > 0) return s.ToString(); if (b.Kind == BKind.Livery) s.Append(HorseForSale(b) != null ? $"I've a horse to sell, {Goods.Money(HorsePrice)}. " : "No horse for sale just now. ");
        var have = b.Spec.Sells.Where(g => !(b.Kind == BKind.Junk && UnderCounter(g)) && Free(b, g) > 0).OrderByDescending(g => Free(b, g) * (float)Ask(b, g)).ToList(); var few = have.Where(g => Free(b, g) <= 2 && b.Biz.Want[(int)g] > 3).Take(2).ToList(); var gone = b.Spec.Sells.Where(g => !(b.Kind == BKind.Junk && UnderCounter(g)) && Free(b, g) <= 0).Take(3).ToList();
        s.Append(have.Count == 0 ? "The shelves are bare, I'm sorry to say." : $"There's {string.Join(", ", have.Except(few).DefaultIfEmpty(have[0]).Take(4).Select(g => $"{Low(g)} at {Goods.Money(CounterPrice(b, g))}"))}."); if (few.Count > 0) s.Append($" Nearly gone: {string.Join(", ", few.Select(Low))}."); if (gone.Count > 0) s.Append($" No {string.Join(", no ", gone.Select(Low))}."); return s.ToString();
    }
}
