using System.Numerics;

namespace HowdySim.Sim;

/// <summary>Something the map can be asked for: what it is called, what it is, where it is, and how much land to show around it.</summary>
public readonly record struct Found(string Name, string Note, Vector2 At, float Span, float Score, int Building = -1);

/// <summary>Looking a thing up by name, by trade or by what is sold there.</summary>
public sealed partial class World
{
    /// <summary>What people call a place when they do not know its proper name.</summary>
    static string Nicknames(BKind k) => k switch
    {
        BKind.Junk => "criminal illegal seller fence stolen goods black market crook thief outlaw loot junk scrap dealer dynamite explosives knives", BKind.Gunsmith => "gun shop guns weapons arms ammunition ammo bullets cartridges revolver rifle shotgun", BKind.Store => "general store shop food groceries supplies goods", BKind.Saloon => "bar drink pub whiskey beer cards poker gambling room", BKind.Hotel => "hotel bed sleep room inn", BKind.Boarding => "bed sleep room inn lodging cheap", BKind.Bank => "bank money loan savings",
        BKind.Doctor => "doctor physician medicine hospital heal", BKind.Livery => "horse horses stable livery wagon", BKind.Station => "train railroad depot station travel", BKind.Sheriff => "sheriff police law jail bounty marshal", BKind.TownHall => "mayor town hall land office council", BKind.Tailor => "clothes clothing coat jacket hat tailor", BKind.Barber => "hair beard shave barber haircut", BKind.Leather => "boots saddle holster leather", BKind.Bakery => "bread food baker", BKind.Blacksmith => "tools smith iron horseshoes",
        BKind.Carpenter => "builder furniture carpenter lumber", BKind.News => "newspaper paper press", BKind.Church => "church preacher", BKind.School => "school teacher", BKind.Undertaker => "funeral graves undertaker coffin", BKind.Distillery => "whiskey spirits", BKind.Trapper => "furs hides trapper hunting", BKind.Farm => "farm crops food", BKind.Ranch => "cattle ranch cows", BKind.Sawmill => "wood planks sawmill lumber", BKind.LumberCamp => "wood logs trees lumber", BKind.Quarry => "stone quarry", BKind.CoalMine or BKind.IronMine or BKind.CopperMine or BKind.GoldMine => "mine ore", BKind.Power => "electricity power light", _ => ""
    };

    /// <summary>Everything that answers to these words, the best and the nearest first. Every word has to fit somewhere.</summary>
    public List<Found> Seek(string words, int most = 9)
    {
        var ask = words.ToLowerInvariant().Split([' ', ',', '.', '\''], StringSplitOptions.RemoveEmptyEntries); var l = new List<Found>(); if (ask.Length == 0) return l; var me = Player.Pos;
        static float Fit(string hay, string w) { var i = -1; var best = 0f; while ((i = hay.IndexOf(w, i + 1, StringComparison.OrdinalIgnoreCase)) >= 0) { var head = i == 0 || !char.IsLetter(hay[i - 1]); var tail = i + w.Length >= hay.Length || !char.IsLetter(hay[i + w.Length]); best = MathF.Max(best, head ? tail ? 1 : 0.8f : w.Length >= 4 ? 0.35f : 0); } return best; }
        void Try(string name, string note, string also, Vector2 at, float span, float weight, int b = -1) { if (string.IsNullOrEmpty(name)) return; var s = 0f; foreach (var w in ask) { var n = MathF.Max(Fit(name, w) * 3, MathF.Max(Fit(note, w) * 1.6f, Fit(also, w) * 1.4f)); if (n <= 0) return; s += n; } l.Add(new(name, note, at, span, s / ask.Length + weight - Vector2.Distance(at, me) / S * 0.9f, b)); }
        foreach (var t in Towns) Try(t.Name, $"{Title(t)}, {t.Pop} people", IsCapital(t) ? "capital capitol town city" : "town city village", new(t.CX, t.CY), MathF.Max(500, t.Zone * 3), 1);
        foreach (var b in Buildings)
        {
            if (b.Razed || b.Kind == BKind.Hideout && b.Owner != You) continue; var town = T(b.Town)?.Name ?? ""; if (b.Biz == null) { if (b.Owner == You) Try(Upper(NameOf(b)), $"Yours, {town}", $"home house my own {b.Spec.Name}", b.Center, 260, 0.6f, b.Id); continue; } if (!b.Done) continue;
            var sells = ""; foreach (var g in b.Spec.Sells) if (b.Stock[(int)g] > 0) sells += Goods.Name(g) + " "; if (b.Kind == BKind.Junk) for (var i = 0; i < Goods.N; i++) if (UnderCounter((G)i) && b.Stock[i] > 0) sells += Goods.Name((G)i) + " "; Try(b.Biz.Name, $"{(b.Kind == BKind.Junk ? "Buys and sells without asking" : b.Spec.Name)}, {town}{(b.Biz.Closed ? ", shut up for good" : OpenNow(b) ? "" : ", shut at this moment")}", $"{Nicknames(b.Kind)} {sells}{(b.Owner == You || b.Biz.Owner == You ? "my own yours" : "")}", b.Center, 260, (b.Biz.Closed ? -1.2f : 0) + (b.Owner == You ? 0.6f : 0), b.Id);
        }
        foreach (var m in Landmarks) Try(m.Name, "A place of interest", "landmark poi rock sight", new(m.X, m.Y), 420, 0.1f); foreach (var t in Tracts) Try(t.Name, t.Kind switch { 0 => "A river", 1 => "A lake", 2 => "A mountain range", 3 => "A forest", _ => "Dry country" }, t.Kind switch { 0 or 1 => "water fish", 2 => "mountains hills", 3 => "woods trees", _ => "desert" }, new(t.X, t.Y), Math.Clamp(t.R * 3, 600, S * 0.5f), 0);
        foreach (var t in Towns) foreach (var s in t.Streets) Try(s.Name, $"A street in {t.Name}", "", s.AlongX ? new(s.X0 + s.Len / 2f, s.Y0) : new(s.X0, s.Y0 + s.Len / 2f), 320, -0.3f); foreach (var r in Roads) if (r.N > 10) Try(r.Name, "A road", "trail", r.P(r.N / 2), 1400, -0.3f);
        foreach (var p in People) if (p.Alive && !p.IsPlayer && p.Rels.TryGetValue(You, out var q) && (q.Met > 0 || MathF.Abs(q.Like) > 0.2f)) Try(p.Name, B(p.Job) is { Biz: { } z } ? $"Works at {z.Name}, {T(p.Town)?.Name}" : $"Somebody you know, {T(p.Town)?.Name ?? "no fixed home"}", "", B(p.Job)?.Front ?? B(p.Home)?.Front ?? p.Pos, 260, 0.2f);
        return l.OrderByDescending(f => f.Score).DistinctBy(f => (f.Name, f.Note)).Take(most).ToList();
    }

    /// <summary>What the map says about a yard that buys without asking.</summary>
    public string YardTalk(Building b) => Trusted(b) ? "Buys what was stolen. In the back they sell dynamite, throwing knives and gold watches." : "They say nobody here asks where a thing comes from. A bartender or an outlaw could tell you the word that opens the back room.";
}
