// robust-walker: Roslyn semantic walker for robustness bug classes (docs/990). Builds one compilation per source folder
// against the game's assemblies, so receivers are typed (a Dictionary indexer is not a Hashtable one, a field's element
// type is known). Output TSV goes wherever the caller says: for EA code keep it in game-copy/ (it quotes EA names).
//
// usage: robust-walker <out.tsv> --refs <assemblies dir> --asm <Name>=<src dir> [--asm ...] [--ours]
//   --asm   one compilation; <Name>.dll is left out of the references (the source replaces it)
//   --ours  also run the hook classes (Patch(...) sites of mods/ts3fixes) and write <out.tsv>.hooks (hook, EA target, callee)
//
// Per method:  ASNODEREF   local from an `as` cast dereferenced, never null-tested in the method
//              NULLPROP    deref of a value EA returns null in normal play (CreatedSim, LotHome, Occupation, GetElement...)
//                          with no null test of the same expression or its local in the method
//              FIRSTEMPTY  First/Single/Last/ElementAt/Max/Min or [0] / [Count-1] with no Count/Length/Any of the receiver
//              DICTMISS    generic Dictionary indexer read with no ContainsKey/TryGetValue of the receiver, not in its foreach
//              SWALLOW / SWALLOW-HALF  catch-all with no rethrow; HALF = the try sets state (flag = true, Reserve, AddToUseList,
//                          AddAlarm, listeners, routes...) and neither a finally nor the catch undoes it
// Cross-file:  STALESTATIC static field holding a game object (Sim, GameObject, Lot, SimDescription, Household, interaction)
//                          or a collection of them, written outside its initializer and never nulled/cleared/reassigned
//              GROWONLY / GROWONLY-INST  collection field that is only ever added to (no Remove/Clear/reassign, never escapes)
//              SUBNOREMOVE  `+=` on a static event/delegate, or another object's, with no `-=` of the same handler anywhere
// --ours:      HOOK-NOCATCH hook body (Patch replacement) with no try/catch around it: an exception aborts EA's method
//              HOOK-LINQ / HOOK-ALLOC  LINQ, lambdas or new collections in a hook body or a same-class helper it calls
// Heuristics; every hit needs a hand check (docs/990 §3 has the precision).
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

static class P
{
    static readonly List<string[]> Hits = new();
    static string File_ = "", Meth = "", Root = "";
    static SemanticModel Sm;

    static readonly HashSet<string> NullProps = new() { "CreatedSim", "LotHome", "Occupation", "School", "ActiveHousehold", "ActiveActor",
        "SelectedActor", "Partner", "CurrentInteraction", "Household", "VirtualLotHome", "RoomieLotHome", "ActiveLot", "Pregnancy",
        "CarriedObject", "Service", "OwnerSimDescription" };
    static readonly HashSet<string> NullMethods = new() { "GetElement", "GetSkill", "GetHeadInteraction", "GetObject", "Find",
        "GetSimDescription", "GetOccupation", "GetBuff", "GetRelationship" };
    static readonly HashSet<string> Grow = new() { "Add", "Insert", "Enqueue", "Push", "AddRange", "AddLast", "AddFirst", "TryAdd", "InsertRange", "UnionWith" };
    static readonly HashSet<string> Shrink = new() { "Remove", "RemoveAt", "Clear", "Dequeue", "Pop", "RemoveAll", "RemoveRange", "RemoveLast",
        "RemoveFirst", "RemoveWhere", "TrimExcess", "ExceptWith", "IntersectWith", "TryRemove", "TryDequeue", "TryPop" };
    static readonly HashSet<string> Throwers = new() { "First", "Single", "Last", "ElementAt", "Max", "Min", "Average" };
    static readonly System.Text.RegularExpressions.Regex StateCall = new(@"^(Reserve|AddToUseList|SetInUse|AddAlarm|AddListener|AddInteraction|PushSimInteraction|RouteTo|Route|PlanRoute|Claim|Lock|BeginCriticalSection|StartCommodity|SetHiddenFlags|SetPosition|Suspend|AddToWorld|SetObjectToReset|AddExitReason|SetActorAndEnter|EnterStateMachine|Freeze|Attach|ParentTo|AddPortalReservation|AddReactionBroadcaster|AddToInventory|BeginCommodityUpdate)");
    static readonly System.Text.RegularExpressions.Regex UndoCall = new(@"^(Remove|Release|Unreserve|Unlock|Cancel|Clear|EndCriticalSection|Reset|Stop|Detach|Unparent|Dispose|SetObjectToReset|Destroy|FadeIn|Unfreeze|Resume)");

    class Field { public string Decl, Site; public bool Static, GameObj, Coll, Escaped, Bounded; public int Grow, Shrink, NullSet, Reassign, Write; public string Type; }
    static readonly Dictionary<string, Field> Fields = new();
    static readonly Dictionary<string, (string file, int line, string meth, string what, double sev)> Subs = new();
    static readonly HashSet<string> Unsubs = new();
    static readonly List<string> HookMap = new();

    static void Hit(string cls, SyntaxNode n, string detail)
    {
        var line = n.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
        Hits.Add(new[] { cls, File_, line.ToString(), Meth, detail.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ') });
    }
    static string Norm(SyntaxNode n) => new string(n.ToString().Where(c => !char.IsWhiteSpace(c)).ToArray()).Replace("this.", "");

    static int Main(string[] a)
    {
        if (a.Length < 3) { Console.Error.WriteLine("usage: robust-walker <out.tsv> --refs <dir> --asm <Name>=<src> [--asm ...] [--ours]"); return 2; }
        string refs = null; var asms = new List<(string, string)>(); bool ours = a.Contains("--ours");
        for (int i = 1; i < a.Length; i++)
        {
            if (a[i] == "--refs") refs = a[++i];
            else if (a[i] == "--asm") { var p = a[++i].Split('=', 2); asms.Add((p[0], p[1])); }
        }
        var compilations = new List<(CSharpCompilation c, string root)>();
        foreach (var (name, src) in asms)
        {
            var files = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains("/obj/") && !f.Contains("/bin/")).ToArray();
            var po = new CSharpParseOptions(LanguageVersion.Latest);
            var trees = files.AsParallel().Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f), po, path: f)).ToList();
            var mrefs = Directory.GetFiles(refs, "*.dll").Where(d => Path.GetFileNameWithoutExtension(d) != name).Select(d => (MetadataReference)MetadataReference.CreateFromFile(d));
            var c = CSharpCompilation.Create(name, trees, mrefs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));
            compilations.Add((c, src));
            Console.Error.WriteLine($"{name}: {trees.Count} files, {c.GetDiagnostics().Count(d => d.Severity == DiagnosticSeverity.Error)} errors (semantic model still usable)");
        }
        int scanned = 0;
        foreach (var (c, root) in compilations)
        {
            Root = root;
            foreach (var t in c.SyntaxTrees)
            {
                Sm = c.GetSemanticModel(t); File_ = Path.GetRelativePath(Path.GetDirectoryName(Path.GetFullPath(root).TrimEnd('/')), t.FilePath);
                FieldPass(t);
                foreach (var md in t.GetRoot().DescendantNodes().Where(n => n is BaseMethodDeclarationSyntax || n is AccessorDeclarationSyntax))
                {
                    var (type, name) = Owner(md);
                    if (type == null) continue;
                    Meth = type + "." + name; scanned++;
                    SyntaxNode body = md is BaseMethodDeclarationSyntax b ? (SyntaxNode)b.Body ?? b.ExpressionBody : ((AccessorDeclarationSyntax)md).Body ?? (SyntaxNode)((AccessorDeclarationSyntax)md).ExpressionBody;
                    if (body == null) continue;
                    MethodChecks(body);
                }
            }
            if (ours) HookPass(c);
        }
        foreach (var kv in Fields)
        {
            var f = kv.Value;
            if (f.Decl == null || f.Escaped) continue;
            var p = f.Decl.Split('\t');
            void Add(string cls, string d) => Hits.Add(new[] { cls, p[0], p[1], p[2], d });
            if (f.Static && f.GameObj && !f.Coll && f.Write > 0 && f.NullSet == 0 && f.Reassign <= 1)
                Add("STALESTATIC", $"{kv.Key} ({f.Type}) written {f.Write}x (first {f.Site}), never set to null");
            else if (f.Coll && !f.Bounded && f.Grow > 0 && f.Shrink == 0 && f.Reassign == 0 && f.NullSet == 0)
                Add(f.Static ? (f.GameObj ? "STALESTATIC" : "GROWONLY") : "GROWONLY-INST", $"{kv.Key} ({f.Type}) added to {f.Grow}x (first {f.Site}), never removed, cleared or replaced");
        }
        foreach (var kv in Subs)
            if (!Unsubs.Contains(kv.Key)) Hits.Add(new[] { "SUBNOREMOVE", kv.Value.file, kv.Value.line.ToString(), kv.Value.meth, kv.Value.what + $" (sev {kv.Value.sev})" });
        File.WriteAllLines(a[0], new[] { "class\tfile\tline\tmethod\tdetail" }.Concat(Hits.Select(h => string.Join("\t", h))));
        if (ours) File.WriteAllLines(a[0] + ".hooks", HookMap);
        Console.WriteLine($"methods scanned {scanned}, hits {Hits.Count}");
        foreach (var g in Hits.GroupBy(h => h[0]).OrderBy(g => g.Key)) Console.WriteLine($"  {g.Key} {g.Count()}");
        return 0;
    }

    // ---------- type helpers
    static readonly HashSet<string> GameObjTypes = new() { "GameObject", "IGameObject", "SimDescription", "MiniSimDescription", "IMiniSimDescription",
        "Household", "Lot", "InteractionInstance", "Sim", "IActor", "ScriptObject", "IScriptLogic" };
    static bool IsGameObj(ITypeSymbol t)
    {
        if (t == null) return false;
        if (t is IArrayTypeSymbol at) return IsGameObj(at.ElementType);
        for (var b = t; b != null; b = b.BaseType)
            if (GameObjTypes.Contains(b.Name) && (b.ContainingNamespace?.ToDisplayString().StartsWith("Sims3") ?? false)) return true;
        return t.AllInterfaces.Any(i => (i.Name == "IGameObject" || i.Name == "IScriptLogic") && i.ContainingNamespace.ToDisplayString().StartsWith("Sims3"));
    }
    static bool IsColl(ITypeSymbol t) => t is INamedTypeSymbol nt && nt.ContainingNamespace?.ToDisplayString() is "System.Collections.Generic" or "System.Collections"
        && nt.Name is "List" or "Dictionary" or "HashSet" or "Queue" or "Stack" or "LinkedList" or "SortedList" or "SortedDictionary" or "ArrayList" or "Hashtable";
    static bool CollOfGameObj(ITypeSymbol t) => t is INamedTypeSymbol nt && nt.TypeArguments.Any(x => IsGameObj(x) || CollOfGameObj(x));
    static bool IsDict(ITypeSymbol t) => t is INamedTypeSymbol nt && (nt.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.Dictionary<TKey, TValue>" or "System.Collections.Generic.IDictionary<TKey, TValue>" or "System.Collections.Generic.SortedDictionary<TKey, TValue>");
    static bool IsListLike(ITypeSymbol t) => t is IArrayTypeSymbol || t is INamedTypeSymbol nt && (nt.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.List<T>" or "System.Collections.Generic.IList<T>" or "System.Collections.Generic.IReadOnlyList<T>");

    // ---------- fields: every access to a field declared in source
    static Field F(IFieldSymbol fs)
    {
        var k = fs.OriginalDefinition.ToDisplayString();
        if (!Fields.TryGetValue(k, out var f))
        {
            f = new Field { Static = fs.IsStatic, Type = fs.Type.ToDisplayString(), Coll = IsColl(fs.Type) };
            f.GameObj = f.Coll ? CollOfGameObj(fs.Type) : IsGameObj(fs.Type);
            // keyed by a type, method, enum or bool: as many entries as the code has, not growing with play
            f.Bounded = fs.Type is INamedTypeSymbol bt && bt.TypeArguments.Length > 0 && bt.TypeArguments[0] is ITypeSymbol k0
                && (k0.TypeKind == TypeKind.Enum || k0.SpecialType == SpecialType.System_Boolean || k0.Name is "Type" or "MethodInfo" or "MethodBase" or "IntPtr" or "RuntimeMethodHandle" or "FieldInfo");
            var loc = fs.Locations.FirstOrDefault(l => l.IsInSource);
            if (loc != null && !fs.IsConst && loc.SourceTree.FilePath.StartsWith(Root))
                f.Decl = $"{Path.GetRelativePath(Path.GetDirectoryName(Path.GetFullPath(Root).TrimEnd('/')), loc.SourceTree.FilePath)}\t{loc.GetLineSpan().StartLinePosition.Line + 1}\t{fs.ContainingType.ToDisplayString()}";
            Fields[k] = f;
        }
        return f;
    }
    static bool InInit(SyntaxNode n, IFieldSymbol fs)
    {
        for (var p = n.Parent; p != null; p = p.Parent)
        {
            if (p is ConstructorDeclarationSyntax cd) return fs.IsStatic == cd.Modifiers.Any(SyntaxKind.StaticKeyword);
            if (p is FieldDeclarationSyntax) return true;
            if (p is BaseMethodDeclarationSyntax || p is AccessorDeclarationSyntax) return false;
        }
        return false;
    }
    static void FieldPass(SyntaxTree t)
    {
        foreach (var id in t.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>())
        {
            if (Sm.GetSymbolInfo(id).Symbol is not IFieldSymbol fs) continue;
            if (!(fs.IsStatic || IsColl(fs.Type))) continue;
            if (!(IsColl(fs.Type) || IsGameObj(fs.Type))) continue;
            var f = F(fs);
            SyntaxNode e = id.Parent is MemberAccessExpressionSyntax pm && pm.Name == id ? pm : id;
            string site = $"{File_}:{id.GetLocation().GetLineSpan().StartLinePosition.Line + 1}";
            var par = e.Parent;
            if (par is MemberAccessExpressionSyntax mc && mc.Expression == e && mc.Name.Identifier.Text == "Count" && mc.Parent is BinaryExpressionSyntax rb
                && (rb.IsKind(SyntaxKind.GreaterThanOrEqualExpression) || rb.IsKind(SyntaxKind.GreaterThanExpression) || rb.IsKind(SyntaxKind.LessThanExpression) || rb.IsKind(SyntaxKind.LessThanOrEqualExpression)))
                f.Bounded = true;   // capped: `if (sX.Count >= kMax) return;` before the add
            else if (par is MemberAccessExpressionSyntax ma && ma.Expression == e && ma.Parent is InvocationExpressionSyntax)
            {
                var n = ma.Name.Identifier.Text;
                if (Grow.Contains(n)) { f.Grow++; f.Site ??= site; }
                else if (Shrink.Contains(n)) f.Shrink++;
            }
            else if (par is ElementAccessExpressionSyntax ea && ea.Expression == e && ea.Parent is AssignmentExpressionSyntax aa && aa.Left == ea)
            { f.Grow++; f.Site ??= site; }
            else if (par is AssignmentExpressionSyntax asg && asg.Left == e)
            {
                if (InInit(e, fs)) continue;
                f.Write++; f.Site ??= site;
                if (asg.Right.IsKind(SyntaxKind.NullLiteralExpression) || asg.Right.IsKind(SyntaxKind.DefaultLiteralExpression)) f.NullSet++;
                else f.Reassign++;
            }
            else if (par is ArgumentSyntax arg)
            {
                // passed on: ref/out or to a method that may clear it; a Contains/IndexOf-style read does not count
                if (!arg.RefKindKeyword.IsKind(SyntaxKind.None)) f.Escaped = true;
                else if (arg.Parent?.Parent is InvocationExpressionSyntax inv && !(Sm.GetSymbolInfo(inv).Symbol is IMethodSymbol ms && ms.ContainingNamespace?.ToDisplayString().StartsWith("System") == true)) f.Escaped = true;
            }
            else if (par is EqualsValueClauseSyntax || par is AssignmentExpressionSyntax asg2 && asg2.Right == e || par is ReturnStatementSyntax || par is ArrowExpressionClauseSyntax)
            { if (f.Coll) f.Escaped = true; }   // aliased: the alias may be cleared
        }
        // subscriptions
        foreach (var ae in t.GetRoot().DescendantNodes().OfType<AssignmentExpressionSyntax>())
        {
            bool add = ae.IsKind(SyntaxKind.AddAssignmentExpression), rem = ae.IsKind(SyntaxKind.SubtractAssignmentExpression);
            if (!add && !rem) continue;
            var ls = Sm.GetSymbolInfo(ae.Left).Symbol;
            ITypeSymbol lt = ls is IEventSymbol es ? es.Type : ls is IFieldSymbol lf ? lf.Type : ls is IPropertySymbol lp ? lp.Type : null;
            if (lt == null || lt.TypeKind != TypeKind.Delegate) continue;
            var hs = Sm.GetSymbolInfo(ae.Right is ObjectCreationExpressionSyntax oc && oc.ArgumentList?.Arguments.Count == 1 ? oc.ArgumentList.Arguments[0].Expression : ae.Right).Symbol;
            string hk = hs is IMethodSymbol hm ? hm.OriginalDefinition.ToDisplayString() : hs is ILocalSymbol || hs is IFieldSymbol || hs is IParameterSymbol ? "var:" + hs.Name : "<lambda@" + ae.SpanStart + ">";
            string key = ls.OriginalDefinition.ToDisplayString() + "|" + hk;
            if (rem) { Unsubs.Add(key); continue; }
            bool isStatic = ls.IsStatic;
            bool onThis = !isStatic && (ae.Left is IdentifierNameSyntax || ae.Left is MemberAccessExpressionSyntax lm && lm.Expression is ThisExpressionSyntax);
            if (onThis) continue;   // own event: dies with the object
            var (ty, nm) = Owner(ae.Ancestors().FirstOrDefault(n => n is BaseMethodDeclarationSyntax || n is AccessorDeclarationSyntax) ?? ae);
            Subs.TryAdd(key, (File_, ae.GetLocation().GetLineSpan().StartLinePosition.Line + 1, ty + "." + nm,
                $"{ae.Left} += {(hk.StartsWith("<lambda") ? "lambda (cannot be removed)" : hk)}; no matching -= anywhere", isStatic ? 2.5 : 1.5));
        }
    }

    // ---------- per-method checks
    static void MethodChecks(SyntaxNode body)
    {
        // null-tested expressions (normalized text) and count-tested receivers
        var tested = new HashSet<string>(); var counted = new HashSet<string>(); var keyed = new HashSet<string>();
        foreach (var n in body.DescendantNodes())
        {
            switch (n)
            {
                case BinaryExpressionSyntax be when (be.IsKind(SyntaxKind.EqualsExpression) || be.IsKind(SyntaxKind.NotEqualsExpression)):
                    // x == null, and x == y / x != y too: compared with a value the code knows is set (a.LotHome == target.LotCurrent)
                    tested.Add(Norm(be.Left)); tested.Add(Norm(be.Right));
                    break;
                case BinaryExpressionSyntax co when co.IsKind(SyntaxKind.CoalesceExpression): tested.Add(Norm(co.Left)); break;
                case IsPatternExpressionSyntax ip: tested.Add(Norm(ip.Expression)); break;
                case BinaryExpressionSyntax ie when ie.IsKind(SyntaxKind.IsExpression): tested.Add(Norm(ie.Left)); break;
                case ConditionalAccessExpressionSyntax ca: tested.Add(Norm(ca.Expression)); break;
                case MemberAccessExpressionSyntax cm when cm.Name.Identifier.Text is "Count" or "Length" or "Any" or "IsEmpty" or "Exists" or "Contains" or "ContainsKey" or "TryGetValue" or "ContainsValue":
                    (cm.Name.Identifier.Text is "ContainsKey" or "TryGetValue" ? keyed : counted).Add(Norm(cm.Expression)); break;
                case InvocationExpressionSyntax iv when iv.ArgumentList.Arguments.Count >= 1:
                    // IsValid(x), x == null helpers, Count(x): the argument counts as tested
                    var nm = iv.Expression is MemberAccessExpressionSyntax m1 ? m1.Name.Identifier.Text : iv.Expression is IdentifierNameSyntax i1 ? i1.Identifier.Text : "";
                    if (nm.Contains("Valid") || nm.Contains("Null") || nm.StartsWith("Has") || nm.StartsWith("Is")) foreach (var ar in iv.ArgumentList.Arguments) tested.Add(Norm(ar.Expression));
                    if (nm is "Count" or "Any" or "IsNullOrEmpty") foreach (var ar in iv.ArgumentList.Arguments) counted.Add(Norm(ar.Expression));
                    break;
            }
        }
        bool InTry(SyntaxNode n) => n.Ancestors().TakeWhile(x => x != body).Any(x => x is TryStatementSyntax ts && ts.Block.Span.Contains(n.Span) && ts.Catches.Count > 0);
        bool InForeachOf(SyntaxNode n, string recv) => n.Ancestors().TakeWhile(x => x != body).OfType<ForEachStatementSyntax>().Any(f => { var e = Norm(f.Expression); return e == recv || e == recv + ".Keys"; });

        // locals from `as` and from null-returning sources
        var asLocals = new Dictionary<string, SyntaxNode>(); var nullLocals = new Dictionary<string, string>();
        foreach (var n in body.DescendantNodes())
        {
            ExpressionSyntax init = null; string name = null;
            if (n is VariableDeclaratorSyntax vd && vd.Initializer != null) { init = vd.Initializer.Value; name = vd.Identifier.Text; }
            else if (n is AssignmentExpressionSyntax ae && ae.IsKind(SyntaxKind.SimpleAssignmentExpression) && ae.Left is IdentifierNameSyntax li && Sm.GetSymbolInfo(li).Symbol is ILocalSymbol) { init = ae.Right; name = li.Identifier.Text; }
            if (init == null) continue;
            while (init is ParenthesizedExpressionSyntax pe) init = pe.Expression;
            if (init is BinaryExpressionSyntax ab && ab.IsKind(SyntaxKind.AsExpression)) asLocals.TryAdd(name, n);
            else if (NullSource(init) is string src) nullLocals.TryAdd(name, src);
        }
        var reported = new HashSet<string>();
        // a Definition.Test that returns false for autonomy first only runs for the player's pie menu (a throw there hides
        // one menu entry); tag it so the ranking can tell it from autonomy scoring
        bool playerOnly = body.DescendantNodes().OfType<IfStatementSyntax>().Any(i => Norm(i.Condition) is var c
            && (c == "isAutonomous" || c.StartsWith("isAutonomous||") || c.EndsWith("||isAutonomous") || c.Contains("parameters.Autonomous"))
            && i.Statement.DescendantNodesAndSelf().OfType<ReturnStatementSyntax>().Any(r => r.Expression is LiteralExpressionSyntax { Token.ValueText: "false" } || r.Expression?.ToString().Contains("Fail") == true));
        string Tag(SyntaxNode n) => (InTry(n) ? " [in try]" : "") + (playerOnly ? " [player-only]" : "");
        foreach (var ma in body.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
        {
            var recv = ma.Expression;
            while (recv is ParenthesizedExpressionSyntax pe) recv = pe.Expression;
            if (ma.Parent is InvocationExpressionSyntax && Sm.GetSymbolInfo(ma).Symbol is IMethodSymbol { IsExtensionMethod: true }) continue;   // x.Ext() takes null
            if (recv is IdentifierNameSyntax id)
            {
                var v = id.Identifier.Text;
                if (asLocals.TryGetValue(v, out var site) && !tested.Contains(v) && reported.Add("as:" + v))
                    Hit("ASNODEREF", ma, $"'{v}' = {Short(site)}; '{ma}' with no null test of '{v}' in the method{Tag(ma)}");
                else if (nullLocals.TryGetValue(v, out var src) && !tested.Contains(v) && !tested.Contains(src) && reported.Add("nl:" + v))
                    Hit("NULLPROP", ma, $"'{v}' = {src} (null in normal play); '{ma}' with no null test{Tag(ma)}");
            }
            else if (recv is BinaryExpressionSyntax ab && ab.IsKind(SyntaxKind.AsExpression) && reported.Add("asd:" + ab.SpanStart))
                Hit("ASNODEREF", ma, $"'({ab}).{ma.Name}' dereferences the cast directly");
            else if (NullSource(recv) is string s2)
            {
                var k = Norm(recv);
                if (!tested.Contains(k) && reported.Add("np:" + k)) Hit("NULLPROP", ma, $"'{Short(ma)}': {s2} is null in normal play, never null-tested here{Tag(ma)}");
            }
        }
        // throwing LINQ and fixed indexes on possibly empty lists
        foreach (var iv in body.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (iv.Expression is not MemberAccessExpressionSyntax m || !Throwers.Contains(m.Name.Identifier.Text)) continue;
            if (Sm.GetSymbolInfo(iv).Symbol is not IMethodSymbol ms || ms.ContainingType?.ToDisplayString() != "System.Linq.Enumerable") continue;
            var r = Norm(m.Expression);
            if (counted.Contains(r) || InTry(iv)) continue;
            if (ms.Name is "Max" or "Min" or "Average" && ms.ReturnType.IsReferenceType) continue;   // null for reference sequences
            Hit("FIRSTEMPTY", iv, $"{Short(iv)}: throws on an empty sequence, no Count/Any of '{r}' in the method");
        }
        foreach (var ea in body.DescendantNodes().OfType<ElementAccessExpressionSyntax>())
        {
            if (ea.ArgumentList.Arguments.Count != 1) continue;
            var t = Sm.GetTypeInfo(ea.Expression).Type;
            var r = Norm(ea.Expression); var arg = ea.ArgumentList.Arguments[0].Expression;
            bool lhs = ea.Parent is AssignmentExpressionSyntax aa && aa.Left == ea && aa.IsKind(SyntaxKind.SimpleAssignmentExpression);
            if (IsDict(t))
            {
                if (lhs || keyed.Contains(r) || InForeachOf(ea, r) || InTry(ea)) continue;
                Hit("DICTMISS", ea, $"{Short(ea)}: indexer read with no ContainsKey/TryGetValue of '{r}' in the method");
            }
            else if (IsListLike(t) && !lhs)
            {
                // [0] on a list, [x.Count-1] / [x.Length-1]: fixed-size arrays indexed by constants (counter slots) are left out
                bool fixedIdx = t is INamedTypeSymbol && arg is LiteralExpressionSyntax { Token.ValueText: "0" } || Norm(arg).EndsWith(".Count-1") || Norm(arg).EndsWith(".Length-1");
                if (!fixedIdx || counted.Contains(r) || InTry(ea)) continue;
                // a loop bounded by the same receiver guards it
                if (ea.Ancestors().TakeWhile(x => x != body).Any(x => x is ForStatementSyntax || x is WhileStatementSyntax || x is IfStatementSyntax ifs && Norm(ifs.Condition).Contains(r))) continue;
                Hit("FIRSTEMPTY", ea, $"{Short(ea)}: fixed index, no Count/Length of '{r}' in the method");
            }
        }
        // swallowed errors
        foreach (var ts in body.DescendantNodes().OfType<TryStatementSyntax>())
        foreach (var cc in ts.Catches)
        {
            var ct = cc.Declaration == null ? null : Sm.GetTypeInfo(cc.Declaration.Type).Type?.ToDisplayString();
            if (ct != null && ct != "System.Exception" && ct != "System.SystemException") continue;
            if (cc.Filter != null || cc.Block.DescendantNodes().Any(x => x is ThrowStatementSyntax || x is ThrowExpressionSyntax)) continue;
            var sets = new List<string>();
            foreach (var x in ts.Block.DescendantNodes())
            {
                if (x is AssignmentExpressionSyntax sa && sa.IsKind(SyntaxKind.SimpleAssignmentExpression) && sa.Right.IsKind(SyntaxKind.TrueLiteralExpression)
                    && Sm.GetSymbolInfo(sa.Left).Symbol is IFieldSymbol or IPropertySymbol) sets.Add(Norm(sa.Left) + "=true");
                else if (x is InvocationExpressionSyntax si)
                {
                    var n = si.Expression is MemberAccessExpressionSyntax mm ? mm.Name.Identifier.Text : si.Expression is IdentifierNameSyntax ii ? ii.Identifier.Text : "";
                    if (StateCall.IsMatch(n)) sets.Add(n + "()");
                }
            }
            bool undone = ts.Finally != null || cc.Block.DescendantNodes().Any(x => x is InvocationExpressionSyntax ui && UndoCall.IsMatch(ui.Expression is MemberAccessExpressionSyntax um ? um.Name.Identifier.Text : ui.Expression.ToString())
                || x is AssignmentExpressionSyntax ua && ua.Right.IsKind(SyntaxKind.FalseLiteralExpression));
            bool logs = cc.Block.Statements.Count > 0;
            if (sets.Count > 0 && !undone) Hit("SWALLOW-HALF", cc, $"catch {(ct ?? "all")} {(logs ? "handles" : "empty")}; try sets {string.Join(", ", sets.Distinct().Take(4))} and nothing undoes it");
            else Hit("SWALLOW", cc, $"catch {(ct ?? "all")} {(logs ? "with body" : "empty")}, no rethrow");
        }
    }
    static string NullSource(ExpressionSyntax e)
    {
        string name = e is MemberAccessExpressionSyntax m ? m.Name.Identifier.Text : e is InvocationExpressionSyntax iv ? (iv.Expression is MemberAccessExpressionSyntax im ? im.Name.Identifier.Text : (iv.Expression as SimpleNameSyntax)?.Identifier.Text) : e is IdentifierNameSyntax idn ? idn.Identifier.Text : null;
        if (name == null) return null;
        if (e is InvocationExpressionSyntax inv)
        {
            if (!NullMethods.Contains(name)) return null;
            if (Sm.GetSymbolInfo(inv).Symbol is not IMethodSymbol ms || !(ms.ContainingNamespace?.ToDisplayString().StartsWith("Sims3") ?? false) || ms.ReturnType.IsValueType) return null;
            if (name == "GetRelationship" || name == "Get") { if (inv.ArgumentList.Arguments.LastOrDefault()?.Expression.IsKind(SyntaxKind.TrueLiteralExpression) == true) return null; }
            return ms.ContainingType.Name + "." + name + "()";
        }
        if (!NullProps.Contains(name)) return null;
        var sym = Sm.GetSymbolInfo(e).Symbol;
        if (sym is not (IPropertySymbol or IFieldSymbol) || !(sym.ContainingNamespace?.ToDisplayString().StartsWith("Sims3") ?? false)) return null;
        var rt = sym is IPropertySymbol pp ? pp.Type : ((IFieldSymbol)sym).Type;
        if (rt.IsValueType) return null;
        // Sim.Household / Sim.SimDescription.Household: an instantiated Sim always has one; SimDescription.Household is null for the dead and the unborn
        if (name == "Household" && sym.ContainingType.Name == "Sim") return null;
        return sym.ContainingType.Name + "." + name;
    }
    static string Short(SyntaxNode n) { var s = n.ToString().Replace('\n', ' '); return s.Length > 90 ? s.Substring(0, 90) + "..." : s; }

    // ---------- hooks (mods/ts3fixes Patch(...) sites)
    static void HookPass(CSharpCompilation c)
    {
        var hooks = new Dictionary<IMethodSymbol, string>(SymbolEqualityComparer.Default);
        foreach (var t in c.SyntaxTrees)
        {
            var sm = c.GetSemanticModel(t);
            foreach (var iv in t.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (iv.Expression is not IdentifierNameSyntax { Identifier.Text: "Patch" }) continue;
                var args = iv.ArgumentList.Arguments.Select(x => x.Expression).ToList();
                var types = args.Select((x, i) => (x, i)).Where(p => p.x is TypeOfExpressionSyntax).ToList();
                if (types.Count < 2) continue;
                var target = sm.GetTypeInfo(((TypeOfExpressionSyntax)types[0].x).Type).Type; var hook = sm.GetTypeInfo(((TypeOfExpressionSyntax)types[1].x).Type).Type;
                string tm = (args[1] as LiteralExpressionSyntax)?.Token.ValueText; int hi = types[1].i;
                string rn = hi + 1 < args.Count ? (args[hi + 1] as LiteralExpressionSyntax)?.Token.ValueText : null;
                if (target == null || hook == null || tm == null || rn == null) continue;
                foreach (var m in hook.GetMembers(rn).OfType<IMethodSymbol>())
                    hooks.TryAdd(m, target.ToDisplayString() + "." + (tm == ".ctor" ? target.Name : tm));
            }
        }
        // hook bodies and same-assembly helpers they call (depth 2): the hotness of the EA target carries over
        var reach = new Dictionary<IMethodSymbol, string>(SymbolEqualityComparer.Default);
        var q = new Queue<(IMethodSymbol, string, int)>(hooks.Select(h => (h.Key, h.Value, 0)));
        while (q.Count > 0)
        {
            var (m, target, d) = q.Dequeue();
            if (!reach.TryAdd(m, target)) continue;
            var decl = m.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() as BaseMethodDeclarationSyntax;
            if (decl == null || d >= 2) continue;
            var sm = c.GetSemanticModel(decl.SyntaxTree);
            foreach (var iv in decl.DescendantNodes().OfType<InvocationExpressionSyntax>())
                if (sm.GetSymbolInfo(iv).Symbol is IMethodSymbol cm && SymbolEqualityComparer.Default.Equals(cm.ContainingAssembly, c.Assembly) && !cm.Name.StartsWith("Diag") && !cm.Name.EndsWith("Orig"))
                    q.Enqueue((cm.OriginalDefinition, target, d + 1));
        }
        foreach (var (m, target) in reach)
        {
            var decl = m.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() as BaseMethodDeclarationSyntax;
            if (decl?.Body == null && decl?.ExpressionBody == null) continue;
            var sm = c.GetSemanticModel(decl.SyntaxTree);
            File_ = Path.GetRelativePath(Path.GetDirectoryName(Path.GetFullPath(Root).TrimEnd('/')), decl.SyntaxTree.FilePath); Meth = m.ContainingType.ToDisplayString() + "." + m.Name;
            bool isHook = hooks.ContainsKey(m);
            HookMap.Add($"{Meth}\t{target}\t{(isHook ? "hook" : "callee")}");
            if (isHook && decl.Body != null)
            {
                // statements outside any try that dereference an EA/system object (an NRE there aborts EA's method too)
                var risky = new List<string>();
                // receivers that cannot be null: `this` cast to the EA type, locals holding it or a `new` object, our own
                // static fields (initialised by us), anything the hook null-tests first
                var safe = new HashSet<string>();
                foreach (var vd in decl.Body.DescendantNodes().OfType<VariableDeclaratorSyntax>())
                {
                    var iv0 = vd.Initializer?.Value; while (iv0 is CastExpressionSyntax ce0) iv0 = ce0.Expression;
                    while (iv0 is ParenthesizedExpressionSyntax pe0) { iv0 = pe0.Expression; while (iv0 is CastExpressionSyntax ce1) iv0 = ce1.Expression; }
                    if (iv0 is ThisExpressionSyntax || iv0 is ObjectCreationExpressionSyntax || iv0 is ArrayCreationExpressionSyntax) safe.Add(vd.Identifier.Text);
                }
                foreach (var n0 in decl.Body.DescendantNodes())
                    if (n0 is BinaryExpressionSyntax b0 && (b0.IsKind(SyntaxKind.EqualsExpression) || b0.IsKind(SyntaxKind.NotEqualsExpression)) && (b0.Left.IsKind(SyntaxKind.NullLiteralExpression) || b0.Right.IsKind(SyntaxKind.NullLiteralExpression)))
                        safe.Add(Norm(b0.Left.IsKind(SyntaxKind.NullLiteralExpression) ? b0.Right : b0.Left));
                foreach (var st in decl.Body.Statements)
                {
                    if (st is TryStatementSyntax ts0 && ts0.Catches.Count > 0) continue;
                    foreach (var ma in st.DescendantNodes(x => !(x is TryStatementSyntax tx && tx.Catches.Count > 0) && !(x is AnonymousFunctionExpressionSyntax)).OfType<MemberAccessExpressionSyntax>())
                    {
                        var ms = sm.GetSymbolInfo(ma).Symbol;
                        if (ms == null || ms.IsStatic || SymbolEqualityComparer.Default.Equals(ms.ContainingAssembly, c.Assembly)) continue;
                        if (ma.Expression is ThisExpressionSyntax || ma.Expression is BaseExpressionSyntax || safe.Contains(Norm(ma.Expression))) continue;
                        var rx = ma.Expression; while (rx is ParenthesizedExpressionSyntax || rx is CastExpressionSyntax) rx = rx is CastExpressionSyntax cx ? cx.Expression : ((ParenthesizedExpressionSyntax)rx).Expression;
                        if (rx is ThisExpressionSyntax || rx is ObjectCreationExpressionSyntax || rx is TypeOfExpressionSyntax || rx is LiteralExpressionSyntax) continue;
                        if (sm.GetSymbolInfo(rx).Symbol is ITypeSymbol or INamespaceSymbol || ms is IFieldSymbol { IsConst: true }) continue;   // Type.Member, enum values
                        if (sm.GetSymbolInfo(rx).Symbol is IFieldSymbol rf && rf.IsStatic && SymbolEqualityComparer.Default.Equals(rf.ContainingAssembly, c.Assembly)) continue;
                        if (sm.GetSymbolInfo(rx).Symbol is IMethodSymbol || rx is InvocationExpressionSyntax ri && sm.GetSymbolInfo(ri).Symbol is IMethodSymbol rm && SymbolEqualityComparer.Default.Equals(rm.ContainingAssembly, c.Assembly)) continue;   // our helpers return set objects (PatchCounters())
                        if (sm.GetTypeInfo(ma.Expression).Type is { IsReferenceType: true } && !(ma.Parent is ConditionalAccessExpressionSyntax))
                            if (ma.Parent is not InvocationExpressionSyntax || !(ms is IMethodSymbol { IsExtensionMethod: true })) risky.Add(ma.ToString());
                    }
                }
                if (risky.Count > 0) Hit("HOOK-NOCATCH", decl, $"hook for {target}: {risky.Count} unguarded derefs outside try ({Short(SyntaxFactory.ParseExpression(string.Join(", ", risky.Distinct().Take(3))))})");
            }
            foreach (var iv in decl.DescendantNodes().OfType<InvocationExpressionSyntax>())
                if (sm.GetSymbolInfo(iv).Symbol is IMethodSymbol lm && lm.ContainingType?.ToDisplayString() == "System.Linq.Enumerable" && !InDiag(iv))
                    Hit("HOOK-LINQ", iv, $"{lm.Name} in {(isHook ? "hook" : "helper")} for {target}");
            foreach (var lf in decl.DescendantNodes().OfType<AnonymousFunctionExpressionSyntax>())
                if (!InDiag(lf)) Hit("HOOK-LINQ", lf, $"lambda (delegate + closure allocation per call) in {(isHook ? "hook" : "helper")} for {target}");
            foreach (var oc in decl.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
                if (sm.GetTypeInfo(oc).Type is ITypeSymbol ot && IsColl(ot) && !InDiag(oc)) Hit("HOOK-ALLOC", oc, $"new {ot.Name} per call in {(isHook ? "hook" : "helper")} for {target}");
        }
    }
    // inside `if (diag...)`/catch blocks: only on the diagnostic path
    static bool InDiag(SyntaxNode n) => n.Ancestors().Any(x => x is CatchClauseSyntax || x is IfStatementSyntax ifs && ifs.Statement.Span.Contains(n.Span) && System.Text.RegularExpressions.Regex.IsMatch(ifs.Condition.ToString(), "(?i)diag|log|trace|verbose|census"));

    static (string, string) Owner(SyntaxNode md)
    {
        string name = md switch
        {
            MethodDeclarationSyntax m => m.Identifier.Text,
            ConstructorDeclarationSyntax c => c.Identifier.Text,
            OperatorDeclarationSyntax o => "op_" + o.OperatorToken.Text,
            AccessorDeclarationSyntax ac => ac.Parent?.Parent switch
            {
                PropertyDeclarationSyntax pd => pd.Identifier.Text,
                EventDeclarationSyntax ed => ed.Identifier.Text,
                IndexerDeclarationSyntax => "Item",
                _ => null
            },
            _ => null
        };
        if (name == null) return (null, null);
        var parts = new List<string>();
        for (var n = md.Parent; n != null; n = n.Parent)
        {
            if (n is BaseTypeDeclarationSyntax td) parts.Insert(0, td.Identifier.Text);
            else if (n is BaseNamespaceDeclarationSyntax ns) parts.Insert(0, ns.Name.ToString());
        }
        if (parts.Count == 0) return (null, null);
        return (string.Join(".", parts), name);
    }
}
