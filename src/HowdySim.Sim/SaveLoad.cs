using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>A save is the whole world: the people and their books as JSON, the ground as raw arrays, all compressed together.</summary>
public sealed partial class World
{
    const int SaveMagic = 0x59445748, SaveVersion = 2, OldS = 1536;
    static readonly JsonSerializerOptions Json = new() { IncludeFields = true, NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals, DefaultIgnoreCondition = JsonIgnoreCondition.Never };

    public byte[] Pack()
    {
        Between();
        return Squeeze(Snapshot());
    }
    /// <summary>For checking: the world written down without a copy in between.</summary>
    public byte[] Plainly() { Fold(); return JsonSerializer.SerializeToUtf8Bytes(this, Json); }
    /// <summary>The whole world as plain bytes, in one go.</summary>
    public ReadOnlyMemory<byte>[] Snapshot() { var h = Hold(); while (h.More()) { } return h.Write(); }
    /// <summary>Gets everything ready that a save needs, while nobody is waiting: the first one is then as quick as the rest.</summary>
    public void Limber() { Twin.Ready(typeof(World)); var h = Hold(); while (h.More()) { } h.Drop(); }
    [JsonIgnore] Moment _moment;
    /// <summary>
    /// The quick half of a save. Everything that lives is copied at once, between two moments of the world; the ground
    /// follows in a few helpings, and until <see cref="Moment.More"/> says no the world may not take another step.
    /// </summary>
    public Moment Hold() { var h = Interlocked.Exchange(ref _moment, null) ?? new Moment(this); h.Take(); return h; }

    /// <summary>A copy of the world as it was at one moment, to be written down on any thread while the world goes on.</summary>
    public sealed class Moment(World w)
    {
        World _twin; Patch[] _l = []; bool[] _changed = []; byte[] _o = []; readonly List<Cell[]> _full = new(); readonly MemoryStream _jot = new(1 << 24); int _at; const int Helping = 900;
        /// <summary>Milliseconds each part held the game up.</summary>
        public readonly List<double> Took = new();
        internal void Take()
        {
            var t0 = System.Diagnostics.Stopwatch.GetTimestamp(); Took.Clear(); w.GroundKnives(); w.Settle(); w.PackHarm(); w.PackFire(); w.PackPools(); w.GoodsN = Goods.N; w._moment = null; w.Fold(); _twin = Twin<World>.Of(w, _twin); _l = w.Patches.ToArray(); if (_changed.Length < _l.Length) { _changed = new bool[_l.Length + 512]; _o = new byte[(_l.Length + 512) * (5 + DampB)]; } while (_full.Count < _l.Length) _full.Add(null); _at = 0;
            Took.Add(System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
        }
        /// <summary>Copies the next helping of ground, and says whether there is more. Country that looks as it was made need not be written down, only that somebody has been there.</summary>
        public bool More()
        {
            if (_at >= _l.Length) return false; var t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            Parallel.For(_at, Math.Min(_l.Length, _at + Helping), i =>
            {
                var p = _l[i]; var c = _changed[i] = p.Print() != p.Born; var at = _o.AsSpan(i * (5 + DampB), 5 + DampB); BitConverter.TryWriteBytes(at, (short)p.X); BitConverter.TryWriteBytes(at[2..], (short)p.Y); at[4] = (byte)(c ? 1 : 0); MemoryMarshal.AsBytes(p.W.AsSpan()).CopyTo(at[5..]);
                if (c) p.C.AsSpan().CopyTo(_full[i] ??= new Cell[Patch.N * Patch.N]);
            });
            _at += Helping; Took.Add(System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds); return _at < _l.Length;
        }
        /// <summary>The slow half: writes the copy down. After this the copy belongs to the next save.</summary>
        public ReadOnlyMemory<byte>[] Write()
        {
            _jot.SetLength(0); using (var j = new Utf8JsonWriter(_jot, new JsonWriterOptions { SkipValidation = true })) JsonSerializer.Serialize(j, _twin, Json);
            var parts = new List<ReadOnlyMemory<byte>> { _jot.ToArray(), BitConverter.GetBytes(_l.Length), _o.AsSpan(0, _l.Length * (5 + DampB)).ToArray() }; var many = 0; for (var i = 0; i < _l.Length; i++) if (_changed[i]) many++;
            var full = new byte[many * CellB]; for (int i = 0, k = 0; i < _l.Length; i++) if (_changed[i]) MemoryMarshal.AsBytes(_full[i].AsSpan()).CopyTo(full.AsSpan(k++ * CellB)); parts.Add(full); Drop(); return [.. parts];
        }
        internal void Drop() { _l = []; w._moment = this; }
    }
    static readonly int CellB = Patch.N * Patch.N * Unsafe.SizeOf<Cell>(), DampB = 16 * Unsafe.SizeOf<Damp>();
    /// <summary>The slow half, which can be done on any thread.</summary>
    public static byte[] Squeeze(ReadOnlyMemory<byte>[] parts)
    {
        using var m = new MemoryStream(); using (var z = new BrotliStream(m, CompressionLevel.Fastest, true)) using (var w = new BinaryWriter(z)) { w.Write(SaveMagic); w.Write(SaveVersion); w.Write(parts[0].Length); foreach (var p in parts) w.Write(p.Span); } return m.ToArray();
    }

    /// <summary>Whether this looks like a save this build can read. Null if it does, otherwise what is wrong with it.</summary>
    public static string Unfit(string path)
    {
        try { using var f = File.OpenRead(path); using var z = new BrotliStream(f, CompressionMode.Decompress); using var r = new BinaryReader(z); if (r.ReadInt32() != SaveMagic) return "This is not a HowdySim save."; var v = r.ReadInt32(); return v is < 1 or > SaveVersion ? $"This save is version {v}; this build reads version {SaveVersion}." : null; } catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException) { return e.Message; }
    }

    public static World Unpack(byte[] data, Action<string> say = null, Action<World> seen = null)
    {
        say?.Invoke("Opening the book");
        using var z = new BrotliStream(new MemoryStream(data), CompressionMode.Decompress); using var r = new BinaryReader(z);
        if (r.ReadInt32() != SaveMagic) throw new InvalidDataException("This is not a HowdySim save."); var v = r.ReadInt32(); if (v is < 1 or > SaveVersion) throw new InvalidDataException($"This save is version {v}; this build reads version {SaveVersion}.");
        var w = JsonSerializer.Deserialize<World>(Full(r, r.ReadInt32()), Json); w.Unfold(); if (w.StartYear == 0) w.StartYear = 1899; Cal.First = w.StartYear; w.Widen(); w._keeper = Environment.CurrentManagedThreadId; if (v == 1) w.ReadOld(r); else { SetSize(w.Size); w.WakeLand(); seen?.Invoke(w); say?.Invoke("Walking the land again"); w.ReadPatches(r); } say?.Invoke("Lighting the stoves");
        foreach (var s in w._seats) s.Me.Stay = null; w.ChooseSeat(); w.IndexRail(); w.RebuildStatics(); w._lastHour = (int)(w.Time / 60); w._lastDay = w.Day; w.WakePools(); w.WakeHarm(); w.WakeFire(); foreach (var h in w.Hauls) if (h.State is HaulState.Waiting or HaulState.Taken or HaulState.Carried && w.SiteFor(w.B(h.To), h.Good) >= 0) w.AddComing(h); if (w.Spans == null) w.BuildBridges(); else w.IndexDecks(); w._wild = !w.Elder; if (w.Swept == 0) w.SweepRoads(); if (!w.Thick) { w.Thicket(new Rng(w.Seed ^ 0x7EE5), true); w.Thick = true; } if (!w.Poled) { w.Electrify(); w.Poled = true; } w.Furnish(true); w.CountBeasts(); w.TidyArms(); w.Outline(); if (w.Me.Following > 0) { w.TakeAlong(w.P(w.Me.Following)); w.Me.Following = -1; } w.EmptySeats(); return w;
    }
    /// <summary>Metres a side, as written in the save.</summary>
    public int Size;
    /// <summary>Land from before maps could be chosen: one river, one straight railroad, everything known from the start.</summary>
    public bool Elder;
    // older books kept the coarse net as four whole tables in the text
    [JsonPropertyName("Grass"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public float[] OldGrass; [JsonPropertyName("Moist"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public float[] OldMoist; [JsonPropertyName("Snow"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public float[] OldSnow; [JsonPropertyName("Fertile"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public float[] OldFertile;
    void ReadOld(BinaryReader r)
    {
        Elder = true; Size = OldS; SetSize(OldS); const int n = OldS / 64; var h = MemoryMarshal.Cast<byte, float>(Full(r, OldS * OldS * 4)).ToArray(); var a = new byte[5][]; for (var k = 0; k < 5; k++) a[k] = Full(r, OldS * OldS); for (var i = 0; i < n * n; i++) Put(new Patch(i % n, i / n) { Stirred = true });
        for (var i = 0; i < n * n; i++)
        {
            var p = Peek(i % n, i / n); for (var c = 0; c < p.C.Length; c++) { var o = (p.Y * 64 + (c >> 6)) * OldS + p.X * 64 + (c & 63); p.C[c] = new Cell { H = h[o], Ground = a[0][o], Wear = a[1][o], Paving = a[2][o], Block = a[3][o], WaterD = a[4][o] }; }
            for (var k = 0; k < 16; k++) { var o = (p.Y * 4 + (k >> 2)) * (OldS / 16) + p.X * 4 + (k & 3); p.W[k] = new Damp { Grass = OldGrass[o], Moist = OldMoist[o], Snow = OldSnow[o], Fertile = OldFertile[o] }; } Patches.Add(p); Spoil(p);
        }
        static long Moved(long c) => c / OldS * Row + c % OldS; Flames = Flames.ConvertAll(f => f with { C = Moved(f.C) }); foreach (var b in Barricades) for (var k = 0; k < b.Cells.Count; k++) b.Cells[k] = Moved(b.Cells[k]); foreach (var p in People) p.LastCell = -1; OldGrass = OldMoist = OldSnow = OldFertile = null; for (var k = 0; k < 64; k++) _belt[k] = new Damp { Moist = Mean(d => d.Moist), Snow = Mean(d => d.Snow) };
    }
    void ReadPatches(BinaryReader r)
    {
        var n = r.ReadInt32(); var o = Full(r, n * (5 + DampB)); var l = new Patch[n]; var changed = new int[n]; var many = 0; for (var i = 0; i < n; i++) { var at = i * (5 + DampB); l[i] = new Patch(BitConverter.ToInt16(o, at), BitConverter.ToInt16(o, at + 2)) { Stirred = true }; changed[i] = o[at + 4] != 0 ? many++ : -1; o.AsSpan(at + 5, DampB).CopyTo(MemoryMarshal.AsBytes(l[i].W.AsSpan())); }
        for (var i = 0; i < n; i++) if (changed[i] >= 0) Full(r, CellB).CopyTo(MemoryMarshal.AsBytes(l[i].C.AsSpan()));
        Parallel.For(0, n, i => { var w = l[i].W.ToArray(); if (changed[i] < 0) Make(l[i]); else if (!Elder) { var q = new Patch(l[i].X, l[i].Y); Make(q); l[i].Born = q.Print(); l[i].Warm = q.Warm; } w.CopyTo(l[i].W, 0); if (changed[i] < 0) l[i].Born = l[i].Print(); l[i].New = null; }); foreach (var p in l) { Put(p); Patches.Add(p); Spoil(p); }
    }
    /// <summary>How many kinds of goods there were when this was saved. Older saves know fewer and do not say so.</summary>
    public int GoodsN;
    /// <summary>Whether this world knows of poles and wires. Older ones only had lamps that burned by themselves.</summary>
    public bool Poled;
    /// <summary>The year on the first page. Books that do not say were begun in 1899.</summary>
    public int StartYear;
    /// <summary>Makes room in every ledger, pocket and shelf for goods that did not exist yet when the save was written.</summary>
    void Widen()
    {
        Shod(); var had = GoodsN > 0 ? GoodsN : 50; GoodsN = Goods.N; if (had == Goods.N) return; void I(ref int[] a, int fill = 0) { if (a == null || a.Length >= Goods.N) return; var n = a.Length; Array.Resize(ref a, Goods.N); Array.Fill(a, fill, n, Goods.N - n); } void F(ref float[] a, float fill = 0) { if (a == null || a.Length >= Goods.N) return; var n = a.Length; Array.Resize(ref a, Goods.N); Array.Fill(a, fill, n, Goods.N - n); } void L(ref long[] a) { if (a != null && a.Length < Goods.N) Array.Resize(ref a, Goods.N); }
        foreach (var p in People) { I(ref p.Inv); if ((int)p.Weapon == had) p.Weapon = G.Count; } foreach (var v in Vehicles) I(ref v.Cargo); foreach (var b in Buildings) { I(ref b.Stock); if (b.Biz is not { } z) continue; F(ref z.Mult, 1); F(ref z.Cost); I(ref z.Want); I(ref z.Reserved); I(ref z.Coming); } foreach (var p in Projects) { I(ref p.Need); I(ref p.Used); }
        foreach (var s in Spurs) I(ref s.Stock); foreach (var t in Towns) I(ref t.Crate); I(ref Train.Freight); foreach (var t in Others) I(ref t.Freight); F(ref Scare); I(ref ShortSince, -1); foreach (var s in _seats) I(ref s.Chamber, -1); L(ref Ledger.Initial); L(ref Ledger.Made); L(ref Ledger.Used); L(ref Ledger.Imported); L(ref Ledger.Exported); foreach (var t in Towns) if (t.PriceLog.Length < Goods.N) { var n = t.PriceLog.Length; Array.Resize(ref t.PriceLog, Goods.N); for (var i = n; i < Goods.N; i++) { t.PriceLog[i] = new float[48]; Array.Fill(t.PriceLog[i], Goods.All[i].Price / 100f); } }
        if (had <= (int)G.NineRev) SortRounds(); if (had <= (int)G.Hat) Outfitted();
    }
    static byte[] Full(BinaryReader r, int n) { var b = new byte[n]; var o = 0; while (o < n) { var k = r.Read(b, o, n - o); if (k <= 0) throw new InvalidDataException("The save file ends too early."); o += k; } return b; }

    /// <summary>Writes beside the old file first, so a crash half-way never costs the previous save.</summary>
    public static void WriteSave(string path, byte[] data) { Directory.CreateDirectory(Path.GetDirectoryName(path)!); var tmp = $"{path}.{Environment.ProcessId}.tmp"; try { File.WriteAllBytes(tmp, data); File.Move(tmp, path, true); } catch { try { File.Delete(tmp); } catch (IOException) { } throw; } }
}
