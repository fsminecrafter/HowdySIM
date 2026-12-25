using System.Text;
using System.Text.Json;

namespace HowdySim.Sim;

/// <summary>What is written on the outside of a kept territory, so a list of them can be shown without opening each one.</summary>
public sealed class TerritoryCard { public string Name { get; set; } public int Seed { get; set; } public int People { get; set; } public int Day { get; set; } public bool Named { get; set; } public string[] Towns { get; set; } = []; public int Stories { get; set; } /// <summary>Kilometres a side; nothing in templates from before that could be chosen.</summary>
    public int Km { get; set; } }

/// <summary>
/// A kept territory is a world with nobody's game in it: the land, the towns, the people, and every name and story that was
/// written for them. A new game can start from one as often as wanted, and nothing has to be written again.
/// </summary>
public sealed partial class World
{
    const string CardMagic = "HOWDYLAND1";
    /// <summary>True once Claude has named this territory.</summary>
    public bool Named;

    public TerritoryCard Card(string name) => new() { Name = name, Km = Size / 1024, Seed = Seed, Day = Day, Named = Named, People = People.Count(p => p.Alive && !p.Gone && !p.IsPlayer), Towns = Towns.Select(t => t.Name).ToArray(), Stories = Landmarks.Count(m => m.Written) + Graves.Count(g => g.Written) + Roads.Count(r => r.Story != null) };

    public static void WriteTerritory(string path, string name, World w)
    {
        using var m = new MemoryStream(); using (var b = new BinaryWriter(m, Encoding.UTF8, true)) { b.Write(CardMagic); b.Write(JsonSerializer.Serialize(w.Card(name))); b.Write(w.Pack()); } WriteSave(path, m.ToArray());
    }
    public static TerritoryCard ReadCard(string path) { using var f = File.OpenRead(path); using var b = new BinaryReader(f, Encoding.UTF8); if (f.Length < 16 || b.ReadString() != CardMagic) throw new InvalidDataException("This is not a kept territory."); return JsonSerializer.Deserialize<TerritoryCard>(b.ReadString()); }

    /// <summary>Opens a kept territory for a new game. Chance starts afresh, so two games in the same land go different ways.</summary>
    public static World ReadTerritory(string path, int luck, Action<string> say = null, Action<World> seen = null)
    {
        using var m = new MemoryStream(File.ReadAllBytes(path)); using var b = new BinaryReader(m, Encoding.UTF8); if (m.Length < 16 || b.ReadString() != CardMagic) throw new InvalidDataException("This is not a kept territory."); b.ReadString();
        var w = Unpack(b.ReadBytes((int)(m.Length - m.Position)), say, seen); w.R = new Rng(luck); return w;
    }

    /// <summary>The world as it stands, after the player has sold up and left on the train.</summary>
    public static World WithoutPlayer(byte[] packed)
    {
        var w = Unpack(packed); foreach (var s in w._seats.Skip(1).ToList()) w.Dissolve(s); var me = w.Player; w.AbortHauls(me); if (w.HaulBy(w.Me.HaulId) is { } h) w.CancelHaul(h); if (me.Driving >= 0) w.LeaveWagon(me); if (me.Riding >= 0) w.Dismount(me);
        foreach (var p in w.Projects) if (p.Player && !p.Done) { p.Player = false; if (p.Payer == w.You) p.Payer = -1; } w.NewLife("Cole", "Harlan", false); w.Me = new PlayerState(); w.Barred.Clear(); w.Memos.Clear(); w.Vows.Clear(); w.Meetings.Clear(); w.Feelers.Clear(); w.Favours.Clear(); w.Yarns.Clear(); foreach (var t in w.Tales.Values) { t.Said.Clear(); t.Owed = t.Lent = 0; t.Sweet = false; t.OwedDay = 0; t.Asked = -99; } var old = w.People[^1];
        foreach (var b in w.Buildings) { if (b.Owner == old.Id) b.Owner = -1; if (b.Biz != null && b.Biz.Owner == old.Id) b.Biz.Owner = -1; } foreach (var p in w.People) if (p.Spouse == old.Id) p.Spouse = -1; old.Spouse = -1; if (old.Alive) w.Depart(old); w.Settled(); return w;
    }

    /// <summary>The same land on its first morning, with the names and stories it has gathered since.</summary>
    /// <returns>Null if this build lays the land out differently, so that the stories would end up in the wrong places.</returns>
    public static World FirstDay(byte[] packed, Action<string> say = null)
    {
        var w = Unpack(packed); var first = Cal.First; var old = OldLand; World n; try { OldLand = w.Elder; n = Create(w.Seed, "Cole", "Harlan", false, say, w.Size, w.Wishes); } finally { OldLand = old; Cal.First = first; }
        if (n.Towns.Count != w.Towns.Count || n.Landmarks.Count > w.Landmarks.Count || n.Roads.Count > w.Roads.Count || n.Graves.Count > w.Graves.Count) return null; for (var i = 0; i < n.Towns.Count; i++) if (n.Towns[i].CX != w.Towns[i].CX || n.Towns[i].CY != w.Towns[i].CY || n.Towns[i].Streets.Count > w.Towns[i].Streets.Count) return null; for (var i = 0; i < n.Landmarks.Count; i++) if (n.Landmarks[i].X != w.Landmarks[i].X || n.Landmarks[i].Y != w.Landmarks[i].Y) return null; for (var i = 0; i < n.Roads.Count; i++) if (n.Roads[i].A != w.Roads[i].A || n.Roads[i].B != w.Roads[i].B) return null;
        // through a stand-in name first, so that two towns trading names do not run together
        for (var i = 0; i < n.Towns.Count; i++) n.Rename(n.Towns[i].Name, $"\u0001{i}\u0002"); for (var i = 0; i < n.Towns.Count; i++) { n.Rename($"\u0001{i}\u0002", w.Towns[i].Name); n.Towns[i].Motto = w.Towns[i].Motto; n.Towns[i].Story = w.Towns[i].Story; for (var k = 0; k < n.Towns[i].Streets.Count; k++) n.Towns[i].Streets[k].Name = w.Towns[i].Streets[k].Name; }
        for (var i = 0; i < n.Roads.Count; i++) if (n.Roads[i].Name is { Length: > 0 } o && !o.Contains('\u0001') && w.Roads[i].Name is { Length: > 0 }) n.Rename(o, $"\u0001{i}\u0002"); for (var i = 0; i < n.Roads.Count; i++) { if (w.Roads[i].Name is { Length: > 0 } r) n.Rename($"\u0001{i}\u0002", r); n.Roads[i].Story = w.Roads[i].Story; } for (var i = 0; i < n.Landmarks.Count; i++) { n.Landmarks[i].Name = w.Landmarks[i].Name; n.Landmarks[i].Story = w.Landmarks[i].Story; n.Landmarks[i].Written = w.Landmarks[i].Written; }
        for (var i = 0; i < n.Graves.Count; i++) if (n.Graves[i].X == w.Graves[i].X && n.Graves[i].Y == w.Graves[i].Y) { n.Graves[i].Epitaph = w.Graves[i].Epitaph; n.Graves[i].Written = w.Graves[i].Written; }
        // a past that was written for somebody holds from the first day on
        for (var i = 1; i < n.People.Count && i < w.People.Count; i++) if (w.Tales.TryGetValue(i, out var t) && t.Written && n.People[i].First == w.People[i].First && n.People[i].BornDay == w.People[i].BornDay) { n.People[i].Backstory = w.People[i].Backstory; n.People[i].Quirk = w.People[i].Quirk; n.TaleOf(i).Written = true; n.TaleOf(i).Facts.AddRange(t.Facts); } n.Named = w.Named; for (var i = 0; i < n.Tracts.Count && i < w.Tracts.Count; i++) { n.Tracts[i].Name = w.Tracts[i].Name; n.Tracts[i].Story = w.Tracts[i].Story; } for (var i = 0; i < n.Counties.Count && i < w.Counties.Count; i++) { n.Counties[i].Name = w.Counties[i].Name; n.Counties[i].Story = w.Counties[i].Story; n.Counties[i].Written = w.Counties[i].Written; } return n;
    }

    /// <summary>Brings the books back into balance after someone was lifted out of the world or put into it.</summary>
    public void Settled() { Ledger.MoneyInitial += TotalMoney() - Ledger.ExpectedMoney; var g = TotalGoods(); for (var i = 0; i < Goods.N; i++) Ledger.Initial[i] += g[i] - Ledger.Expected(i); }
}
