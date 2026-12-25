using System.Collections;
using System.Numerics;
using System.Reflection;

namespace HowdySim.Sim;

/// <summary>How a command and its answer travel: written down here, read there, looked at closely, done, and answered.</summary>
public sealed partial class Hands
{
    // ------------------------------------------------------------------ the guest's side

    readonly List<Errand> _out = new(); readonly List<(Errand e, bool refused, string why, byte[] value, double time, long came)> _in = new(); uint _no0;
    /// <summary>How many commands wait for an answer.</summary>
    public int Waiting => _out.Count;
    /// <summary>What a guest may send at once and in a second. The host allows a little more than that.</summary>
    const int Burst = 120, Rate = 30, Longest = 2000; const long Patience = 15000, Held = 3000;

    Errand Send(string name, object[] with)
    {
        var now = Environment.TickCount64; _out.RemoveAll(e => now - e.Since > Patience); var c = Command.Find(name, with); var q = new Quill(64); q.Num((ulong)c.At); for (var i = 0; i < with.Length; i++) Put(q, c.P[i].ParameterType, with[i], with); var told = q.Span.ToArray();
        if (c.Once && _out.Find(e => e.Of == c && now - e.Since < 2000 && e.Told.AsSpan().SequenceEqual(told)) is { } same) return same;
        var o = new Errand { No = ++_no0, Of = c, Told = told, Since = now }; if (_out.Count >= Burst) return o; _out.Add(o); q.N = 0; q.Num(o.No); q.Raw(told); W.Courier(q.Span.ToArray()); return o;
    }

    internal void Answered(ReadOnlySpan<byte> a)
    {
        try
        {
            var e = new Eye(a, 1 << 20); var no = (uint)e.Upto(int.MaxValue); var refused = e.Byte() != 0; var time = Double(ref e); var why = refused ? e.Text() : null; var i = _out.FindIndex(o => o.No == no); if (i < 0) return; var of = _out[i]; _out.RemoveAt(i); _in.Add((of, refused, why, e.Raw(e.Left).ToArray(), time, Environment.TickCount64));
        }
        catch (Garbled) { } Deliver();
    }
    /// <summary>
    /// Gives the pages the answers whose time has come. Whatever an answer speaks of has to be there when the page looks, and the
    /// news of it comes after the answer, so an answer waits until the world on this side is later than the moment it was given.
    /// </summary>
    internal void Deliver()
    {
        while (_in.Count > 0)
        {
            var (e, refused, why, value, time, came) = _in[0]; if (!(W.Time > time) && Environment.TickCount64 - came < Held) return; _in.RemoveAt(0); object v = null; if (refused) { if (e.Of.Of == typeof(string)) v = why; else if (why != null) W.Toast(why); }
            else try { var eye = new Eye(value, 1 << 20); v = Get(ref eye, e.Of.Of, null); } catch (Garbled) { } e.Then?.Invoke(v);
        }
    }

    // ------------------------------------------------------------------ the host's side

    /// <summary>Commands no honest game would have sent, and commands that ran into something nobody had thought of. The second should stay nought.</summary>
    public int Nonsense, Faults; public Exception LastFault;
    /// <summary>For tests: every guest may send as much as they like.</summary>
    public bool Unhurried;

    internal byte[] Obey(int body, ReadOnlySpan<byte> m)
    {
        if (W.Courier != null || W.SeatOf(body) is not { Left: false } s || W.AtHome(s)) return null; if (!Unhurried) { var now = Environment.TickCount64; s.Leave = Math.Min(Burst * 1.5f, s.Leave + (now - s.LeftAt) * Rate * 1.3f / 1000); s.LeftAt = now; if (s.Leave < 1) { Nonsense++; return null; } s.Leave--; }
        using var served = W.As(s); if (W.Served != s) return null; try
        {
            if (m.Length > Longest) throw new Garbled("a command that long"); var e = new Eye(m, 1 << 18); var no = (uint)e.Upto(int.MaxValue); var c = Command.All[_latest = e.Upto(Command.All.Length - 1)]; var with = new object[c.P.Length]; string why = null;
            for (var i = 0; i < with.Length; i++)
            {
                with[i] = Get(ref e, c.P[i].ParameterType, with); var none = c.None[i]; if (with[i] == null && !none && c.P[i].ParameterType != typeof(string)) { why ??= "That is gone."; continue; }
                if (!none && with[i] is Enum x && Last(x)) throw new Garbled($"{c.M.Name} of nothing"); if (with[i] != null || c.P[i].ParameterType == typeof(string)) if (why == null) foreach (var g in c.G[i]) why ??= g.Look(W, with[i]); else foreach (var g in c.G[i]) if (g is OfAttribute) g.Look(W, with[i]);
            }
            if (!e.End) throw new Garbled("something is left over"); if (c.Always) { } else if (W.Player.Alive == c.Dead) why = c.Dead ? "You are alive." : "You are dead."; else if (W.Me.Stay != null) why ??= "You are resting.";
            object v = null; if (why == null) { Far = true; _no = null; try { v = Call(c, with); why = _no; if (why == null) _done.Add(c.At); } catch (Exception x) when (x is not Garbled) { Faults++; LastFault = new InvalidOperationException(c.Name, x); why = "Nothing comes of it."; } finally { Far = false; _no = null; } }
            var q = new Quill(64); q.Num(no); q.Byte(why != null ? (byte)1 : (byte)0); Double(q, W.Time); if (why != null) q.Text(why); else Put(q, c.Of, v, null); return q.Span.ToArray();
        }
        catch (Garbled x) { Nonsense++; LastNonsense = x.Message; return null; }
    }
    public string LastNonsense; /// <summary>The command looked at last, for whoever wants to know what took so long.</summary>
    public string Latest => Command.All[_latest].Name; int _latest; readonly HashSet<int> _done = new();

    // ------------------------------------------------------------------ for the test

    /// <summary>The commands that have never been carried out for a guest so far.</summary>
    public IEnumerable<string> Undone => Command.All.Where(c => !_done.Contains(c.At)).Select(c => c.Name); public static int Count => Command.All.Length;
    /// <summary>What is wrong with the table: an argument the host does not look at, or one that cannot be written down.</summary>
    public static IEnumerable<string> Flaws()
    {
        foreach (var c in Command.All)
        {
            if (!Knows(c.Of)) yield return $"{c.Name}: nobody knows how to write down its answer"; for (var i = 0; i < c.P.Length; i++) { var t = Nullable.GetUnderlyingType(c.P[i].ParameterType) ?? c.P[i].ParameterType; if (!Knows(t)) yield return $"{c.Name}: nobody knows how to write down {c.P[i].Name}"; if (c.G[i].Length == 0 && !t.IsEnum && t != typeof(bool)) yield return $"{c.Name}: nothing is said about {c.P[i].Name}. Put a guard before it, or [Any] if the action looks at it itself."; }
        }
    }
    /// <summary>A command as somebody might send it who wants to do harm: in order as far as the writing goes, and anything at all in it.</summary>
    public byte[] Mischief(Random r)
    {
        var c = Command.All[r.Next(Command.All.Length)]; var q = new Quill(64); q.Num((ulong)r.Next(1 << 20)); q.Num((ulong)c.At); var with = new object[c.P.Length]; for (var i = 0; i < with.Length; i++) { with[i] = Any(r, c.P[i].ParameterType, with); Put(q, c.P[i].ParameterType, with[i], with); } return q.Span.ToArray();
    }
    object Any(Random r, Type t, object[] with)
    {
        if (Nullable.GetUnderlyingType(t) is { } u) return r.Next(3) == 0 ? null : Any(r, u, with); T One<T>(IReadOnlyList<T> l) where T : class => l.Count == 0 || r.Next(40) == 0 ? null : l[r.Next(l.Count)]; var p = W.Player; long N() => r.Next(12) switch { 0 => -1, 1 => 0, 2 => 1, 3 => 2, 4 => r.Next(10), 5 => r.Next(100), 6 => r.Next(5000), 7 => -r.Next(5000), 8 => r.Next(1 << 20), 9 => r.NextInt64(), 10 => long.MinValue, _ => long.MaxValue };
        if (t.IsEnum) { var l = Values(t); return Enum.ToObject(t, l[r.Next(l.Length)]); } if (Tuple(t)) { var o = Activator.CreateInstance(t); foreach (var f in t.GetFields()) f.SetValue(o, Any(r, f.FieldType, with)); return o; }
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)) { if (r.Next(9) == 0) return null; var l = (IList)Activator.CreateInstance(t); for (var n = r.Next(5); n > 0; n--) l!.Add(Any(r, t.GetGenericArguments()[0], with)); return l; }
        switch (t.Name)
        {
            case "Int32": return (int)Math.Clamp(N(), int.MinValue, int.MaxValue); case "Int64": return N(); case "Byte": return (byte)r.Next(r.Next(2) == 0 ? 8 : 256); case "Boolean": return r.Next(2) == 0; case "Single": return r.Next(8) switch { 0 => float.NaN, 1 => float.MaxValue, 2 => -5f, _ => r.NextSingle() * World.S }; case "Double": return r.Next(5) switch { 0 => double.PositiveInfinity, 1 => -1e9, 2 => 1e12, _ => W.Time + r.Next(-100, 20000) }; case "Vector2": return p.Pos + new Vector2(r.Next(-90, 90), r.Next(-90, 90));
            case "String": return r.Next(6) switch { 0 => null, 1 => "", 2 => "Bob\u0000\u0007", 3 => new string('x', r.Next(3000)), _ => "Ab" + r.Next(100) }; case "Person": return r.Next(3) switch { 0 => p, 1 => One(W.PeopleNear(p.X, p.Y, 12).ToList()) ?? One(W.People), _ => One(W.People) }; case "Building": return r.Next(4) switch { 0 or 1 => W.B(p.In) ?? One(W.Buildings), 2 => W.Buildings.Find(b => b.Owner == p.Id) ?? One(W.Buildings), _ => One(W.Buildings) };
            case "Animal": return r.Next(2) == 0 ? W.Nag : One(W.Animals); case "Town": return W.Towns.Find(q => q.Founder == p.Id) is { } own && r.Next(2) == 0 ? own : One(W.Towns); case "Project": return One(W.Projects); case "Vehicle": return One(W.Vehicles); case "Plot": return r.Next(2) == 0 ? W.Plots.FindLast(q => q.Owner == p.Id) : One(W.Plots); case "Field": return One(W.Fields); case "Paddock": return One(W.Pens);
            case "Haul": return One(W.Hauls); case "Craft": return One(World.Crafts); case "Slot": return One(Whose(with)?.Slots ?? []); case "Rag": return One(W.Me.Closet); case "Option": { var l = W.Options(); return l.Count > 0 && r.Next(4) > 0 ? l[r.Next(l.Count)] : new Option((Act)Any(r, typeof(Act), null), "", (int)Math.Clamp(N(), int.MinValue, int.MaxValue), p.X, p.Y); }
            case "FurnItem": { var b = W.B(p.In); if (b != null && r.Next(3) > 0 && One(W.PlanOf(b).Items) is FurnItem f) return f; return new FurnItem((Furn)Any(r, typeof(Furn), null), r.NextSingle() * 9, r.NextSingle() * 9, r.NextSingle() * 4, r.NextSingle() * 4, r.NextSingle() * 7, r.Next(-1, 3)); }
        }
        var v = Activator.CreateInstance(t); foreach (var f in Parts(t)) f.SetValue(v, Any(r, f.FieldType, with)); return v;
    }
    object Call(Command c, object[] with) => c.Value(c.M.Invoke(this, BindingFlags.DoNotWrapExceptions, null, with, null));
    static bool Last(Enum x) => x.ToString() == "Count";

    // ------------------------------------------------------------------ how each kind of thing is written down

    static void Double(Quill q, double v) { Span<byte> b = stackalloc byte[8]; BitConverter.TryWriteBytes(b, v); q.Raw(b); }
    static double Double(ref Eye e) => BitConverter.ToDouble(e.Raw(8)) is var v && double.IsFinite(v) ? v : throw new Garbled("no number");
    static float Real(ref Eye e) => e.Real() is var v && float.IsFinite(v) ? v : throw new Garbled("no number");
    static FieldInfo[] Parts(Type t) => t.GetFields(BindingFlags.Instance | BindingFlags.Public);
    static bool Tuple(Type t) => t.IsValueType && t.IsGenericType && t.FullName!.StartsWith("System.ValueTuple");

    /// <summary>Things of the world go by their number, everything else by what it is made of. <paramref name="with"/> is what the command was given, for things that belong to something named before them.</summary>
    void Put(Quill q, Type t, object v, object[] with)
    {
        if (Nullable.GetUnderlyingType(t) is { } u) { q.Byte(v == null ? (byte)0 : (byte)1); if (v != null) Put(q, u, v, with); return; }
        if (t.IsEnum) { q.Int(Convert.ToInt64(v)); return; }
        if (Tuple(t)) { foreach (var f in t.GetFields()) Put(q, f.FieldType, f.GetValue(v), with); return; }
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)) { if (v is not IList l) { q.Num(0); return; } q.Num((ulong)l.Count + 1); foreach (var x in l) Put(q, t.GetGenericArguments()[0], x, with); return; }
        switch (v, t.Name)
        {
            case (int n, _): q.Int(n); break; case (long n, _): q.Int(n); break; case (byte n, _): q.Byte(n); break; case (bool b, _): q.Byte(b ? (byte)1 : (byte)0); break; case (float f, _): q.Real(f); break; case (double d, _): Double(q, d); break; case (Vector2 p, _): q.Real(p.X); q.Real(p.Y); break; case (_, "String"): q.Text((string)v); break;
            case (null, _): q.Int(-1); break; case (Person p, _): q.Int(p.Id); break; case (Building b, _): q.Int(b.Id); break; case (Animal a, _): q.Int(a.Id); break; case (Town a, _): q.Int(a.Id); break; case (Haul h, _): q.Int(h.Id); break; case (Project p, _): q.Int(p.Id); break; case (Vehicle c, _): q.Int(c.Id); break;
            case (Plot p, _): q.Int(W.Plots.IndexOf(p)); break; case (Field f, _): q.Int(W.Fields.IndexOf(f)); break; case (Paddock p, _): q.Int(W.Pens.IndexOf(p)); break; case (Craft c, _): q.Int(Array.IndexOf(World.Crafts, c)); break; case (Slot s, _): q.Int(Whose(with)?.Slots.IndexOf(s) ?? -1); break;
            case (Rag r, _): q.Int((int)r.Good); q.Byte(r.Cut); q.Byte(r.Tint); break; case (Option o, _): q.Int((int)o.Act); q.Int(o.Id); q.Real(o.X); q.Real(o.Y); break; case (FurnItem f, _): q.Int((int)f.Kind); foreach (var x in (ReadOnlySpan<float>)[f.U, f.V, f.W, f.D, f.Rot]) q.Real(x); q.Int(f.Level); break;
            default: if (!Plain(t)) throw new NotSupportedException("no way to hand over " + t); foreach (var f in Parts(t)) Put(q, f.FieldType, f.GetValue(v), with); break;
        }
    }
    static bool Plain(Type t) => t.IsValueType && !t.IsPrimitive && Parts(t).Length > 0;
    static Biz Whose(object[] with) { if (with != null) foreach (var x in with) if (x is Building b) return b.Biz; return null; }

    /// <summary>And read again. A number that nothing has is nonsense, for both sides know the same things; something that is not there any more comes back as null.</summary>
    object Get(ref Eye e, Type t, object[] with)
    {
        if (Nullable.GetUnderlyingType(t) is { } u) return e.Upto(1) == 0 ? null : Get(ref e, u, with);
        if (t.IsEnum) { var n = e.Int(); var i = Array.IndexOf(Values(t), n); return i >= 0 ? Enum.ToObject(t, n) : throw new Garbled($"no {t.Name} {n}"); }
        if (Tuple(t)) { var o = Activator.CreateInstance(t); foreach (var f in t.GetFields()) f.SetValue(o, Get(ref e, f.FieldType, with)); return o; }
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)) { var n = e.Upto(400) - 1; if (n < 0) return null; var l = (IList)Activator.CreateInstance(t); while (n-- > 0) if (Get(ref e, t.GetGenericArguments()[0], with) is { } x) l!.Add(x); /* who has gone in the meantime is left out */ return l; }
        T Of<T>(IReadOnlyList<T> l, ref Eye e) where T : class { var i = e.Int(); return i == -1 ? null : i >= 0 && i < l.Count ? l[(int)i] : throw new Garbled($"no {typeof(T).Name} {i}"); }
        switch (t.Name)
        {
            case "Int32": { var n = e.Int(); return n is >= int.MinValue and <= int.MaxValue ? (int)n : throw new Garbled("a number too large"); } case "Int64": return e.Int(); case "Byte": return e.Byte(); case "Boolean": return e.Upto(1) == 1; case "Single": return Real(ref e); case "Double": return Double(ref e); case "Vector2": return new Vector2(Real(ref e), Real(ref e));
            case "String": { var s = e.Text(); return s == null || s.Length <= Longest * 4 && s.All(c => c == '\n' && W.Courier != null || !char.IsControl(c)) ? s : throw new Garbled("no text"); }
            case "Person": return Of(W.People, ref e); case "Building": return Of(W.Buildings, ref e); case "Animal": return Of(W.Animals, ref e); case "Town": return Of(W.Towns, ref e); case "Project": return Of(W.Projects, ref e); case "Vehicle": return Of(W.Vehicles, ref e); case "Plot": return Of(W.Plots, ref e); case "Field": return Of(W.Fields, ref e); case "Paddock": return Of(W.Pens, ref e);
            case "Haul": { var n = e.Int(); return n is >= 0 and <= int.MaxValue ? W.HaulBy((int)n) : null; } case "Craft": return Of(World.Crafts, ref e); case "Slot": return Of(Whose(with)?.Slots ?? [], ref e);
            case "Rag": { var g = (G)Get(ref e, typeof(G), null); var cut = e.Byte(); var tint = e.Byte(); return W.Tidy().Find(r => r.Good == g && r.Cut == cut && r.Tint == tint); }
            case "Option": { var a = (Act)Get(ref e, typeof(Act), null); var id = (int)Get(ref e, typeof(int), null); return new Option(a, "", id, Real(ref e), Real(ref e)); }
            case "FurnItem": { var k = (Furn)Get(ref e, typeof(Furn), null); return new FurnItem(k, Real(ref e), Real(ref e), Real(ref e), Real(ref e), Real(ref e), (int)Get(ref e, typeof(int), null)); }
        }
        if (!Plain(t)) throw new NotSupportedException("no way to take over " + t); var v = Activator.CreateInstance(t); foreach (var f in Parts(t)) f.SetValue(v, Get(ref e, f.FieldType, with)); return v;
    }
    static readonly Dictionary<Type, long[]> _values = new(); static long[] Values(Type t) { lock (_values) { if (!_values.TryGetValue(t, out var l)) _values[t] = l = [.. Enum.GetValues(t).Cast<object>().Select(Convert.ToInt64).Distinct()]; return l; } }
    /// <summary>For the test: whether every argument and answer in the table can be written down.</summary>
    internal static bool Knows(Type t) => (Nullable.GetUnderlyingType(t) ?? t) is var u && (u.IsEnum || Tuple(u) && u.GetFields().All(f => Knows(f.FieldType)) || u.IsGenericType && u.GetGenericTypeDefinition() == typeof(List<>) && Knows(u.GetGenericArguments()[0]) || u.Name is "Int32" or "Int64" or "Byte" or "Boolean" or "Single" or "Double" or "Vector2" or "String" or "Person" or "Building" or "Animal" or "Town" or "Project" or "Vehicle" or "Plot" or "Field" or "Paddock" or "Haul" or "Craft" or "Slot" or "Rag" or "Option" or "FurnItem" || Plain(u) && Parts(u).All(f => Knows(f.FieldType)));
}

public sealed partial class Seat
{
    /// <summary>How many commands they may still send just now, and when that was last looked at.</summary>
    [System.Text.Json.Serialization.JsonIgnore] internal float Leave; [System.Text.Json.Serialization.JsonIgnore] internal long LeftAt;
}
