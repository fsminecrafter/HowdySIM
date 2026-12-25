using Microsoft.CodeAnalysis; using Microsoft.CodeAnalysis.CSharp; using Microsoft.CodeAnalysis.CSharp.Syntax;
var src = args[0]; var pk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
var refs = Directory.GetFiles(@"C:\Program Files\dotnet\packs\Microsoft.NETCore.App.Ref\10.0.16\ref\net10.0", "*.dll").ToList();
foreach (var d in Directory.GetDirectories(pk, "ahwoo.*")) { var v = Directory.GetDirectories(d).OrderBy(x => x).Last(); var lib = Path.Combine(v, "lib"); if (Directory.Exists(lib)) { var tf = Directory.GetDirectories(lib).OrderBy(x => x).Last(); refs.AddRange(Directory.GetFiles(tf, "*.dll")); } }
{ var d = Path.Combine(pk, "anthropic"); if (Directory.Exists(d)) { var v = Directory.GetDirectories(d).OrderBy(x => x).Last(); var lib = Path.Combine(v, "lib"); refs.AddRange(Directory.GetFiles(Directory.GetDirectories(lib).OrderBy(x => x).Last(x => x.Contains("net8") || x.Contains("net9") || x.Contains("net10") || x.Contains("standard")), "*.dll")); } }
var glob = CSharpSyntaxTree.ParseText("global using System; global using System.IO; global using System.Linq; global using System.Collections.Generic; global using System.Threading; global using System.Threading.Tasks; global using System.Net.Http;", new CSharpParseOptions(LanguageVersion.Preview));
var trees = new List<SyntaxTree> { glob }; foreach (var proj in new[] { "HowdySim.Sim", "HowdySim.Narrator", "HowdySim.Game" }) foreach (var f in Directory.GetFiles(Path.Combine(src, proj), "*.cs")) trees.Add(CSharpSyntaxTree.ParseText(File.ReadAllText(f), new CSharpParseOptions(LanguageVersion.Preview), f));
var c = CSharpCompilation.Create("all", trees, refs.Select(r => MetadataReference.CreateFromFile(r)), new CSharpCompilationOptions(OutputKind.ConsoleApplication, allowUnsafe: true, nullableContextOptions: NullableContextOptions.Disable));
var errs = c.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList(); Console.WriteLine($"errors {errs.Count}"); foreach (var e in errs.Take(8)) Console.WriteLine("  " + e.ToString()[..Math.Min(220, e.ToString().Length)]);
var world = c.GetTypeByMetadataName("HowdySim.Sim.World"); string FileOf(SyntaxNode n) => Path.GetFileName(n.SyntaxTree.FilePath); bool InSim(SyntaxNode n) => n.SyntaxTree.FilePath.Contains("HowdySim.Sim"); bool InGame(SyntaxNode n) => n.SyntaxTree.FilePath.Contains("HowdySim.Game");
bool Json(ISymbol s) => s.GetAttributes().Any(a => a.AttributeClass?.Name == "JsonIgnoreAttribute");
var mode = args[1];
if (mode == "fields")
{
    foreach (var f in world.GetMembers().OfType<IFieldSymbol>().Where(f => !f.IsConst && f.AssociatedSymbol == null).OrderBy(f => f.Locations[0].SourceTree.FilePath)) { var saved = f.DeclaredAccessibility == Accessibility.Public && !Json(f) && !f.IsStatic; Console.WriteLine($"{(f.IsStatic ? "STATIC" : saved ? "saved " : "RUN   ")} {Path.GetFileName(f.Locations[0].SourceTree.FilePath),-16} {f.Name,-18} {f.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)}"); }
    foreach (var f in world.GetMembers().OfType<IPropertySymbol>().Where(f => f.GetMethod != null && world.GetMembers().OfType<IFieldSymbol>().Any(q => SymbolEqualityComparer.Default.Equals(q.AssociatedSymbol, f)))) Console.WriteLine($"AUTO {f.Name} {f.Type} json {!Json(f)}");
    return;
}
// member usage
string Owner(SyntaxNode n) { var m = n.Ancestors().FirstOrDefault(a => a is MethodDeclarationSyntax or PropertyDeclarationSyntax or ConstructorDeclarationSyntax or FieldDeclarationSyntax or AccessorDeclarationSyntax { Parent.Parent: PropertyDeclarationSyntax }); return m switch { MethodDeclarationSyntax x => x.Identifier.Text, PropertyDeclarationSyntax x => x.Identifier.Text, ConstructorDeclarationSyntax x => ".ctor", FieldDeclarationSyntax x => "field", AccessorDeclarationSyntax a => ((PropertyDeclarationSyntax)a.Parent.Parent).Identifier.Text, _ => "?" }; }
if (mode == "who")
{
    var names = args[2].Split(','); var stat = new Dictionary<(string, string), int>(); foreach (var t in trees) { var sm = c.GetSemanticModel(t); foreach (var id in t.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>()) if (names.Contains(id.Identifier.Text) && sm.GetSymbolInfo(id).Symbol is { } s && SymbolEqualityComparer.Default.Equals(s.ContainingType, world)) { var k = (id.Identifier.Text, $"{FileOf(id)}:{Owner(id)}"); stat[k] = stat.GetValueOrDefault(k) + 1; } }
    foreach (var g in stat.GroupBy(k => k.Key.Item1)) Console.WriteLine($"{g.Key} ({g.Sum(x => x.Value)}): {string.Join(" ", g.OrderBy(x => x.Key.Item2).Select(x => $"{x.Key.Item2}*{x.Value}"))}"); return;
}
if (mode == "count")
{
    var simple = new Dictionary<string, int>(); void Add(string k) => simple[k] = simple.GetValueOrDefault(k) + 1; var zeros = new Dictionary<string, List<string>>(); void Z(string k, SyntaxNode n) { if (!zeros.TryGetValue(k, out var l)) zeros[k] = l = new(); var ln = n.GetLocation().GetLineSpan().StartLinePosition.Line + 1; l.Add($"{FileOf(n)}:{ln} {n.ToString()[..Math.Min(70, n.ToString().Length)]}"); }
    bool Zero(ExpressionSyntax e) => e is LiteralExpressionSyntax { Token.Text: "0" };
    foreach (var t in trees)
    {
        var sm = c.GetSemanticModel(t); var where = t.FilePath.Contains("HowdySim.Sim") ? "Sim" : t.FilePath.Contains("HowdySim.Game") ? "Game" : "Narr";
        foreach (var n in t.GetRoot().DescendantNodes())
        {
            if (n is SimpleNameSyntax id && id.Identifier.Text is "Player" or "Me" or "Ctl" or "IsPlayer") { var id2 = (SimpleNameSyntax)n; var s = sm.GetSymbolInfo(id2).Symbol; if (s != null && (SymbolEqualityComparer.Default.Equals(s.ContainingType, world) || s.ContainingType?.Name == "Person")) Add($"{where} {s.ContainingType.Name}.{id2.Identifier.Text}"); }
            if (n is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.Text: "MathF" or "Math" } } mm }) Add($"{where} math {mm.Name.Identifier.Text}");
            if (n is BinaryExpressionSyntax b && (Zero(b.Right) || Zero(b.Left)) && b.Kind() is SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression) { var bb = (BinaryExpressionSyntax)n; var o = Zero(bb.Right) ? bb.Left : bb.Right; var s = sm.GetSymbolInfo(o).Symbol; var ty = sm.GetTypeInfo(o).Type; if (ty?.SpecialType == SpecialType.System_Int32) Z($"cmp {(s?.ContainingType?.Name ?? "?")}.{s?.Name ?? o.ToString()}", n); }
            if (n is IsPatternExpressionSyntax ip && ip.Pattern.DescendantNodesAndSelf().OfType<ConstantPatternSyntax>().Any(q => q.Expression.ToString() == "0") && sm.GetTypeInfo(ip.Expression).Type?.SpecialType == SpecialType.System_Int32) { var s = sm.GetSymbolInfo(ip.Expression).Symbol; Z($"is {s?.ContainingType?.Name ?? "?"}.{s?.Name}", n); }
            if (n is SubpatternSyntax { Pattern: ConstantPatternSyntax cp } sp && cp.Expression.ToString() == "0") Z($"sub {sp.ToString()}", n);
            if (n is AssignmentExpressionSyntax a && Zero(a.Right) && a.Kind() == SyntaxKind.SimpleAssignmentExpression) { var s = sm.GetSymbolInfo(a.Left).Symbol; if (sm.GetTypeInfo(a.Left).Type?.SpecialType == SpecialType.System_Int32) Z($"set {s?.ContainingType?.Name ?? "?"}.{s?.Name}", n); }
            if (n is ArgumentSyntax ar && Zero(ar.Expression) && ar.Parent?.Parent is InvocationExpressionSyntax inv && sm.GetSymbolInfo(inv).Symbol is IMethodSymbol ms) { var i = ((ArgumentListSyntax)ar.Parent).Arguments.IndexOf(ar); var pr = ar.NameColon != null ? ms.Parameters.FirstOrDefault(p => p.Name == ar.NameColon.Name.Identifier.Text) : i < ms.Parameters.Length ? ms.Parameters[i] : null; if (pr?.Type.SpecialType == SpecialType.System_Int32) Z($"arg {ms.ContainingType?.Name}.{ms.Name}({pr.Name})", n.Parent.Parent); }
        }
    }
    foreach (var k in simple.OrderBy(k => k.Key)) Console.WriteLine($"{k.Key}: {k.Value}"); foreach (var k in zeros.OrderBy(k => k.Key)) Console.WriteLine($"[{k.Value.Count}] {k.Key} :: {string.Join(" | ", k.Value.Take(args.Length > 2 ? 99 : 2))}"); return;
}
if (mode == "calls")
{
    // direct mutation per method of Sim, then closure
    var simAsm = "HowdySim.Sim"; var bodies = new Dictionary<ISymbol, (SyntaxNode n, SemanticModel sm)>(SymbolEqualityComparer.Default);
    foreach (var t in trees.Where(t => t.FilePath.Contains("HowdySim.Sim"))) { var sm = c.GetSemanticModel(t); foreach (var m in t.GetRoot().DescendantNodes()) { ISymbol s = m switch { MethodDeclarationSyntax or AccessorDeclarationSyntax => sm.GetDeclaredSymbol(m), PropertyDeclarationSyntax { ExpressionBody: not null } p => ((IPropertySymbol)sm.GetDeclaredSymbol(p)).GetMethod, _ => null }; if (s != null) bodies[s] = (m, sm); } }
    var direct = new Dictionary<ISymbol, string>(SymbolEqualityComparer.Default); var callees = new Dictionary<ISymbol, HashSet<ISymbol>>(SymbolEqualityComparer.Default); var benign = new HashSet<string>((args.Length > 2 ? args[2] : "").Split(','));
    bool SimField(ISymbol s) => s is IFieldSymbol { IsStatic: false } f && f.ContainingNamespace?.ToString() == "HowdySim.Sim" || s is IPropertySymbol p && p.ContainingNamespace?.ToString() == "HowdySim.Sim" && p.SetMethod != null;
    bool Rooted(ExpressionSyntax e, SemanticModel sm) { while (true) { switch (e) { case ElementAccessExpressionSyntax x: e = x.Expression; continue; case ParenthesizedExpressionSyntax x: e = x.Expression; continue; case PostfixUnaryExpressionSyntax x: e = x.Operand; continue; } break; } var s = sm.GetSymbolInfo(e).Symbol; return s != null && SimField(s) && !(s.ContainingType.IsValueType && e is MemberAccessExpressionSyntax ma && sm.GetSymbolInfo(ma.Expression).Symbol is ILocalSymbol); }
    string[] muts = ["Add", "Remove", "RemoveAll", "RemoveAt", "Clear", "Insert", "AddRange", "Enqueue", "Dequeue", "TryDequeue", "Push", "Pop", "Sort", "TryAdd", "UnionWith"];
    foreach (var (s, (n, sm)) in bodies)
    {
        var set = callees[s] = new(SymbolEqualityComparer.Default); string why = null; foreach (var q in n.DescendantNodes())
        {
            if (q is AssignmentExpressionSyntax a && Rooted(a.Left, sm)) why ??= "=" + a.Left; if (q is PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.PreIncrementExpression or (int)SyntaxKind.PreDecrementExpression } pu && Rooted(pu.Operand, sm)) why ??= "++" + pu.Operand; if (q is PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.PostIncrementExpression or (int)SyntaxKind.PostDecrementExpression } po && Rooted(po.Operand, sm)) why ??= po.Operand + "++";
            if (q is InvocationExpressionSyntax inv) { var ms = sm.GetSymbolInfo(inv).Symbol as IMethodSymbol; if (ms != null) { if (ms.ContainingNamespace?.ToString() == "HowdySim.Sim") set.Add(ms.OriginalDefinition); else if (inv.Expression is MemberAccessExpressionSyntax ma && muts.Contains(ms.Name) && Rooted(ma.Expression, sm)) why ??= ma.Expression + "." + ms.Name; } }
            else if (q is SimpleNameSyntax nm && sm.GetSymbolInfo(nm).Symbol is IPropertySymbol { GetMethod: { } g } && g.ContainingNamespace?.ToString() == "HowdySim.Sim") set.Add(g);
        }
        if (why != null && !benign.Contains(s.Name)) direct[s] = why;
    }
    var bad = new Dictionary<ISymbol, string>(direct, SymbolEqualityComparer.Default); var again = true; while (again) { again = false; foreach (var (s, l) in callees) if (!bad.ContainsKey(s) && !benign.Contains(s.Name)) foreach (var q in l) if (bad.TryGetValue(q, out var y)) { bad[s] = q.Name + " < " + y; again = true; break; } }
    var sites = new Dictionary<string, (int used, int bare, string why, HashSet<string> files, string sig)>(); var sets = new Dictionary<string, int>(); var reads = new Dictionary<string, int>();
    foreach (var t in trees.Where(t => t.FilePath.Contains("HowdySim.Game"))) { var sm = c.GetSemanticModel(t); foreach (var q in t.GetRoot().DescendantNodes()) { if (q is InvocationExpressionSyntax inv && sm.GetSymbolInfo(inv).Symbol is IMethodSymbol ms && ms.ContainingNamespace?.ToString() == "HowdySim.Sim") { var od = ms.OriginalDefinition; if (bad.TryGetValue(od, out var why)) { var k = ms.ContainingType.Name + "." + ms.Name; var bare = inv.Parent is ExpressionStatementSyntax || inv.Parent is ArrowExpressionClauseSyntax; var o = sites.GetValueOrDefault(k, (0, 0, why, new HashSet<string>(), "")); o.Item4.Add(FileOf(inv)); sites[k] = (o.Item1 + (bare ? 0 : 1), o.Item2 + (bare ? 1 : 0), why, o.Item4, ms.ReturnType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) + " (" + string.Join(", ", ms.Parameters.Select(p => p.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat))) + ")"); } else reads[ms.ContainingType.Name + "." + ms.Name] = reads.GetValueOrDefault(ms.ContainingType.Name + "." + ms.Name) + 1; } if (q is AssignmentExpressionSyntax a && Rooted(a.Left, sm)) { var s = sm.GetSymbolInfo(a.Left is ElementAccessExpressionSyntax ee ? ee.Expression : a.Left).Symbol; var k = $"{s?.ContainingType?.Name}.{s?.Name} in {FileOf(q)}"; sets[k] = sets.GetValueOrDefault(k) + 1; } } }
    Console.WriteLine($"{sites.Count} changing methods of the world called from the game at {sites.Sum(s => s.Value.used + s.Value.bare)} places; {reads.Count} reading methods at {reads.Sum(r => r.Value)} places"); foreach (var (k, v) in sites.OrderBy(k => k.Key)) Console.WriteLine($"{k} {v.sig} used {v.used} bare {v.bare} [{string.Join(" ", v.files)}] {v.why[..Math.Min(110, v.why.Length)]}");
    Console.WriteLine("--- direct writes from the game"); foreach (var (k, v) in sets.OrderBy(k => k.Key)) Console.WriteLine($"{k} x{v}"); return;
}

if (mode == "who2")
{
    // methods with a Person parameter that ask whether that person is a player and also touch the state of the player being served
    var seat = new HashSet<string>(File.ReadAllText(args[2]).Split(new[] { ' ', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)); seat.UnionWith(["Me", "Ctl", "Player"]); var l = new List<string>(); var ids = 0; var rest = new List<string>();
    foreach (var t in trees.Where(t => t.FilePath.Contains("HowdySim.Sim"))) { var sm = c.GetSemanticModel(t); foreach (var m in t.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()) { if (!SymbolEqualityComparer.Default.Equals(sm.GetDeclaredSymbol(m).ContainingType, world)) continue; var ps = m.ParameterList.Parameters.Where(p => p.Type.ToString() == "Person").Select(p => p.Identifier.Text).ToHashSet(); var asks = m.DescendantNodes().OfType<MemberAccessExpressionSyntax>().Where(x => x.Name.Identifier.Text == "IsPlayer").Select(x => x.Expression.ToString()).ToHashSet(); var uses = m.DescendantNodes().OfType<SimpleNameSyntax>().Where(x => seat.Contains(x.Identifier.Text) && sm.GetSymbolInfo(x).Symbol is { } y && SymbolEqualityComparer.Default.Equals(y.ContainingType, world)).Select(x => x.Identifier.Text).ToHashSet(); if (asks.Count == 0 || uses.Count == 0) continue; (asks.Any(ps.Contains) ? l : rest).Add($"{FileOf(m)}:{m.Identifier.Text}({string.Join(",", asks)}; {string.Join(",", uses)})"); } }
    Console.WriteLine($"{l.Count} methods ask their own parameter: {string.Join("  ", l)}"); Console.WriteLine($"{rest.Count} ask somebody else: {string.Join("  ", rest)}"); return;
}
