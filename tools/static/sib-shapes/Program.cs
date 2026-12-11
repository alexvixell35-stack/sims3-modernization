using Microsoft.CodeAnalysis.Text;
// sib-shapes: Roslyn syntax scan for the four bug shapes of docs/993 and docs/996 (and six more of older fixes in OldShapes.cs, docs/986) over decompiled EA C# and our mods.
// Roslyn parses every file (semgrep's C# parser reads about a quarter of the decompile, ast-grep's tree-sitter more but
// not all), so this is the coverage-complete pass; the .astgrep.yml next to it is the quick editor-side version.
//
// usage: dotnet run -c Release -- <out.tsv> <root>...      (roots: decompiled assembly dirs and/or mods/)
// Output TSV (keep it outside git: it quotes EA names and lines): rule, file, line, type.method, detail.
// Coverage lines go to stderr: files parsed, files with parse errors.
//
// Rules (syntax only; every hit needs a hand check of callers and of what the yield can change):
//  NULLYIELD   `A.B != null` (or `A.B == null` + jump) guards a region; inside it a yield point (Sleep, DoTimedLoop, DoLoop,
//              Wait*, RouteTo*/DoRoute, Animate*, RequestState, RunInteraction, or a method of the same file that calls one)
//              and then `A.B.x` with no re-check or re-assignment of A.B between the yield and the use (docs/993 whackwatchnull).
//  CLEANUPPUSH Cleanup/OnFailure/Exit/OnCancel that queues an interaction (PushSimInteraction, AddInteraction, Add*/Insert*
//              on an interaction queue, TryPushAsContinuation, CreateInstance) naming its own type's Singleton/Definition;
//              `self` = same interaction (docs/993 horsejumploop); CLEANUPOTHER = another type (check that type's Cleanup);
//              two-type cycles are listed as CYCLE.
//  CLEAREXIT   ClearExitReasons() / ExitReason = None after a yield in the same method; `checked` when an exit-reason read
//              lies between the yield and the clear (docs/996 elevcancelkeep).
//  SIMSTATE    A field holding Sims (List<Sim>, Dictionary<Sim,..>, SimQueue, Sim[] ...) that gets Add/Enqueue sites but whose
//              Remove sites are all on the normal path (none in finally, Cleanup, OnReset, Dispose, Destroy, Exit, or a
//              sweep that tests HasBeenDestroyed/InWorld) (docs/996 elevgone).
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

static partial class P
{
    static readonly HashSet<string> YieldExact = new() {
        "Sleep", "DoTimedLoop", "DoLoop", "DoLoopWithBuffer", "Yield", "YieldThread", "DoRoute", "RequestState",
        "AnimateSim", "AnimateJoinSims", "PlaySoloAnimation", "RunInteraction", "RunInteractionWithoutCleanup",
        "Route", "DoRouteWithFollowers", "RouteToObjectRadialRange", "RouteToSlot" };
    static readonly string[] YieldPrefix = { "Wait", "RouteTo", "RouteNear", "RouteOutside", "RouteInside", "RouteAway" };
    static bool BaseYield(string n) => !n.Contains("NoYield") && (YieldExact.Contains(n) || YieldPrefix.Any(p => n.StartsWith(p)) && !n.StartsWith("Waiter") && !n.StartsWith("Waiting") && !n.StartsWith("Waited"));

    static readonly HashSet<string> CleanupNames = new() { "Cleanup", "OnFailure", "Exit", "OnCancel", "Cancel", "CleanUp" };
    static readonly HashSet<string> PushNames = new() {
        "PushSimInteraction", "AddInteraction", "Add", "AddNext", "AddNextInteraction", "InsertInteraction", "PushInteraction",
        "TryPushAsContinuation", "PushAsContinuation", "CreateInstance", "CreateInstanceWithCallbacks", "AddAfterCheckingForDuplicates" };
    static readonly string[] SafeRemoveMeth = { "Cleanup", "Reset", "Dispose", "Destroy", "Exit", "Remove", "Cancel", "Fail", "Delete", "Clear", "Unload", "Shutdown", "Teardown" };

    static readonly List<string[]> Hits = new();
    static readonly HashSet<string> Nulled = new();
    static string Last(string path) { var x = path.Split('.').Last(); return x.StartsWith("m") && x.Length > 1 && char.IsUpper(x[1]) ? x.Substring(1) : x; }
    static string Rel = "";
    static readonly Dictionary<string, HashSet<string>> HelperYield = new();   // file -> method names that call a base yield

    static int Line(SyntaxNode n) => n.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
    static string Owner(SyntaxNode n)
    {
        var t = string.Join("+", n.Ancestors().OfType<BaseTypeDeclarationSyntax>().Reverse().Select(x => x.Identifier.Text));
        var m = n.AncestorsAndSelf().OfType<BaseMethodDeclarationSyntax>().FirstOrDefault();
        string mn = m switch { MethodDeclarationSyntax md => md.Identifier.Text, ConstructorDeclarationSyntax c => ".ctor", _ => "?" };
        if (m == null) { var acc = n.AncestorsAndSelf().OfType<AccessorDeclarationSyntax>().FirstOrDefault(); var pr = n.AncestorsAndSelf().OfType<PropertyDeclarationSyntax>().FirstOrDefault(); mn = pr != null ? pr.Identifier.Text + "." + acc?.Keyword.Text : "?"; }
        return t + "." + mn;
    }
    static void Hit(string rule, SyntaxNode n, string detail) => Hits.Add(new[] { rule, Rel, Line(n).ToString(), Owner(n), detail.Replace('\t', ' ').Replace('\n', ' ') });

    static string Name(InvocationExpressionSyntax inv) => inv.Expression switch {
        MemberAccessExpressionSyntax m => m.Name.Identifier.Text,
        IdentifierNameSyntax i => i.Identifier.Text,
        GenericNameSyntax g => g.Identifier.Text,
        MemberBindingExpressionSyntax b => b.Name.Identifier.Text,
        _ => "" };
    static bool InLambda(SyntaxNode n, SyntaxNode body) => n.Ancestors().TakeWhile(a => a != body).Any(a => a is AnonymousFunctionExpressionSyntax || a is LocalFunctionStatementSyntax);
    static IEnumerable<SyntaxNode> Live(SyntaxNode body) => body.DescendantNodes(x => x == body || !(x is AnonymousFunctionExpressionSyntax || x is LocalFunctionStatementSyntax));
    static string Norm(string s) => s.StartsWith("this.") ? s.Substring(5) : s;

    static bool IsYield(InvocationExpressionSyntax inv, HashSet<string> helpers, out string why)
    {
        var n = Name(inv); why = n;
        if (BaseYield(n)) return true;
        bool local = inv.Expression is IdentifierNameSyntax || (inv.Expression is MemberAccessExpressionSyntax m && m.Expression is ThisExpressionSyntax or BaseExpressionSyntax);
        if (local && helpers.Contains(n)) { why = n + "(helper)"; return true; }
        return false;
    }

    static int Main(string[] a)
    {
        if (a.Length == 4 && a[0] == "--typed") return Typed(a);
        bool stuck = a.Length > 2 && a[0] == "--stuck";   // StuckLoops.cs rules only (docs/889)
        if (stuck) a = a.Skip(1).ToArray();
        if (a.Length < 2) { Console.Error.WriteLine("usage: <out.tsv> <root>..."); return 2; }
        var files = a.Skip(1).SelectMany(r => File.Exists(r) ? new[] { r } : Directory.GetFiles(r, "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains("/obj/") && !f.Contains("/bin/")).ToList();
        string common = a.Length == 2 && Directory.Exists(a[1]) ? a[1] : "/";
        var trees = files.AsParallel().Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f), path: f)).ToList();
        int bad = trees.Count(t => t.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error));
        Console.Error.WriteLine($"coverage: {trees.Count} files parsed by Roslyn, {bad} with a parse error (parsed with error recovery), {trees.Count - bad} clean");

        // member names ever assigned null anywhere (a NULLYIELD path whose last member is never nulled is tagged `never-nulled`)
        foreach (var t in trees)
            foreach (var asg in t.GetRoot().DescendantNodes().OfType<AssignmentExpressionSyntax>())
                if (asg.Right.IsKind(SyntaxKind.NullLiteralExpression)) Nulled.Add(Last(asg.Left.ToString()));
        // pass 0: per-file helper methods that call a base yield (one level deep)
        foreach (var t in trees)
        {
            var hs = new HashSet<string>();
            foreach (var m in t.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>())
                if (m.Body != null && Live(m.Body).OfType<InvocationExpressionSyntax>().Any(i => BaseYield(Name(i)))) hs.Add(m.Identifier.Text);
            HelperYield[t.FilePath] = hs;
        }
        if (stuck)
        {
            StuckShapes(trees, common);
            File.WriteAllLines(a[0], Hits.Select(h => string.Join("\t", h)));
            foreach (var grp in Hits.GroupBy(h => h[0])) Console.Error.WriteLine($"{grp.Key}: {grp.Count()}");
            return 0;
        }
        var simFields = new Dictionary<string, (string file, int line, string owner, string type)>();
        var edges = new List<(string from, string to, string file, int line)>();
        foreach (var t in trees)
        {
            Rel = Path.GetRelativePath(common, t.FilePath);
            var root = t.GetRoot();
            var helpers = HelperYield[t.FilePath];
            foreach (var m in root.DescendantNodes().OfType<BaseMethodDeclarationSyntax>())
            {
                if (m.Body == null) continue;
                NullYield(m.Body, helpers);
                ClearExit(m.Body, helpers);
                if (m is MethodDeclarationSyntax md && CleanupNames.Contains(md.Identifier.Text)) CleanupPush(md, edges);
            }
            foreach (var f in root.DescendantNodes().OfType<FieldDeclarationSyntax>())
            {
                var ty = f.Declaration.Type.ToString();
                if (!SimHolding(ty)) continue;
                foreach (var v in f.Declaration.Variables)
                    simFields[v.Identifier.Text + "\t" + Rel] = (Rel, Line(v), Owner(v), ty);
            }
        }
        // CLEANUPPUSH cycles (2 or 3 types)
        var g = edges.GroupBy(e => e.from).ToDictionary(x => x.Key, x => x.Select(e => e.to).ToHashSet());
        foreach (var e in edges)
        {
            if (e.from == e.to) continue;
            if (g.TryGetValue(e.to, out var n2) && n2.Contains(e.from)) Hits.Add(new[] { "CYCLE", e.file, e.line.ToString(), e.from, "cleanup pushes " + e.to + " whose cleanup pushes back" });
        }
        SimState(trees, simFields);
        OldShapes(trees, common);
        Sib3Shapes(trees, common);
        File.WriteAllLines(a[0], Hits.Select(h => string.Join("\t", h)));
        foreach (var grp in Hits.GroupBy(h => h[0])) Console.Error.WriteLine($"{grp.Key}: {grp.Count()}");
        return 0;
    }

    // ---- NULLYIELD ----
    static ExpressionSyntax NullCheckedPath(BinaryExpressionSyntax b)
    {
        if (!(b.IsKind(SyntaxKind.NotEqualsExpression) || b.IsKind(SyntaxKind.EqualsExpression))) return null;
        ExpressionSyntax o = b.Right.IsKind(SyntaxKind.NullLiteralExpression) ? b.Left : b.Left.IsKind(SyntaxKind.NullLiteralExpression) ? b.Right : null;
        if (o is ParenthesizedExpressionSyntax p) o = p.Expression;
        return o is MemberAccessExpressionSyntax ma && ma.Expression is not PredefinedTypeSyntax ? o : null;
    }
    static bool Jumps(StatementSyntax s) => s switch {
        ReturnStatementSyntax or BreakStatementSyntax or ContinueStatementSyntax or ThrowStatementSyntax => true,
        BlockSyntax bl => bl.Statements.Count > 0 && Jumps(bl.Statements.Last()),
        _ => false };

    static void NullYield(BlockSyntax body, HashSet<string> helpers)
    {
        var done = new HashSet<string>();
        foreach (var b in Live(body).OfType<BinaryExpressionSyntax>())
        {
            var pe = NullCheckedPath(b); if (pe == null) continue;
            var path = Norm(pe.ToString());
            // region: the guarded statement
            var ifs = b.Ancestors().TakeWhile(x => x is not StatementSyntax || x is IfStatementSyntax || x is WhileStatementSyntax).OfType<StatementSyntax>().FirstOrDefault();
            TextSpan? region = null;
            bool inCond = ifs is IfStatementSyntax i0 ? i0.Condition.Span.Contains(b.Span) : ifs is WhileStatementSyntax w0 && w0.Condition.Span.Contains(b.Span);
            if (!inCond) continue;
            if (b.IsKind(SyntaxKind.NotEqualsExpression))
            {
                // positive guard only when not negated / not under ||
                if (b.Ancestors().TakeWhile(x => x != ifs).Any(x => x.IsKind(SyntaxKind.LogicalOrExpression) || x.IsKind(SyntaxKind.LogicalNotExpression))) continue;
                region = ifs is IfStatementSyntax i1 ? i1.Statement.Span : ((WhileStatementSyntax)ifs).Statement.Span;
            }
            else if (ifs is IfStatementSyntax i2 && Jumps(i2.Statement) && i2.Else == null && ifs.Parent is BlockSyntax blk)
            {
                if (b.Ancestors().TakeWhile(x => x != ifs).Any(x => x.IsKind(SyntaxKind.LogicalAndExpression) || x.IsKind(SyntaxKind.LogicalNotExpression))) continue;
                region = TextSpan.FromBounds(ifs.Span.End, blk.CloseBraceToken.SpanStart);
            }
            if (region == null) continue;
            var R = region.Value;
            // events in order
            int yieldPos = -1; string yieldName = null; int yieldLine = 0; int scopeEnd = int.MaxValue;
            foreach (var n in Live(body).Where(x => R.Contains(x.Span)).OrderBy(x => x.SpanStart))
            {
                if (n.SpanStart >= scopeEnd) { yieldPos = -1; scopeEnd = int.MaxValue; }   // left a block that ends in a jump: the yield does not reach here
                if (n is InvocationExpressionSyntax inv && IsYield(inv, helpers, out var why))
                {
                    yieldPos = n.Span.End; yieldName = why; yieldLine = Line(n);
                    var blk = n.Ancestors().OfType<BlockSyntax>().FirstOrDefault(x => R.Contains(x.Span));
                    scopeEnd = blk != null && blk.Statements.Count > 0 && Jumps(blk.Statements.Last()) ? blk.Span.End : int.MaxValue;
                    continue;
                }
                if (yieldPos < 0) continue;
                if (n is BinaryExpressionSyntax bb && NullCheckedPath(bb) is { } p2 && Norm(p2.ToString()) == path) { yieldPos = -1; continue; }
                if (n is AssignmentExpressionSyntax asg && (Norm(asg.Left.ToString()) == path || path.StartsWith(Norm(asg.Left.ToString()) + "."))) { yieldPos = -1; continue; }
                if (n is MemberAccessExpressionSyntax use && use.SpanStart > yieldPos && Norm(use.Expression.ToString()) == path && use.Parent is not ConditionalAccessExpressionSyntax)
                {
                    if (done.Add(path + "@" + Line(b)))
                        Hit("NULLYIELD", use, $"{(Nulled.Contains(Last(path)) ? "nulled-somewhere" : "never-nulled")} {path} checked line {Line(b)}, yield {yieldName} line {yieldLine}, then {use}");
                    break;
                }
            }
        }
    }

    // ---- CLEAREXIT ----
    static void ClearExit(BlockSyntax body, HashSet<string> helpers)
    {
        var nodes = Live(body).OrderBy(x => x.SpanStart).ToList();
        int yieldEnd = -1; string yn = null; bool checkedSince = false; int yl = 0;
        foreach (var n in nodes)
        {
            if (n is InvocationExpressionSyntax inv)
            {
                var nm = Name(inv);
                if (nm == "ClearExitReasons" || nm == "ClearExitReason")
                {
                    if (yieldEnd >= 0) Hit("CLEAREXIT", n, $"{inv} after {yn} line {yl}{(checkedSince ? " (checked)" : "")}");
                    continue;
                }
                if (IsYield(inv, helpers, out var why)) { yieldEnd = n.Span.End; yn = why; yl = Line(n); checkedSince = false; continue; }
                if (nm.Contains("ExitReason")) checkedSince = true;
            }
            else if (n is AssignmentExpressionSyntax asg && asg.Left.ToString().EndsWith("ExitReason") && asg.Right.ToString().EndsWith("None"))
            {
                if (yieldEnd >= 0) Hit("CLEAREXIT", n, $"{asg} after {yn} line {yl}{(checkedSince ? " (checked)" : "")}");
            }
            else if (n is MemberAccessExpressionSyntax ma && ma.Name.Identifier.Text.Contains("ExitReason") && n.Parent is not AssignmentExpressionSyntax) checkedSince = true;
        }
    }

    // ---- CLEANUPPUSH ----
    static void CleanupPush(MethodDeclarationSyntax md, List<(string, string, string, int)> edges)
    {
        var cls = md.Ancestors().OfType<BaseTypeDeclarationSyntax>().First().Identifier.Text;
        foreach (var inv in Live(md.Body).OfType<InvocationExpressionSyntax>())
        {
            if (!PushNames.Contains(Name(inv))) continue;
            if (Name(inv) == "Add" && !inv.Expression.ToString().Contains("InteractionQueue")) continue;
            var ids = inv.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>().Where(x => x.Name.Identifier.Text is "Singleton" or "Definition")
                .Select(x => x.Expression.ToString().Split('.').Last()).ToList();
            ids.AddRange(inv.DescendantNodesAndSelf().OfType<ObjectCreationExpressionSyntax>().Select(o => o.Type.ToString()).Where(s => s.EndsWith("Definition")).Select(s => s.Split('.').Reverse().Skip(1).FirstOrDefault() ?? cls));
            // bare Singleton / InteractionDefinition / this.InteractionDefinition = the interaction's own type
            if (inv.ArgumentList.Arguments.Any(x => Norm(x.Expression.ToString()) is "Singleton" or "InteractionDefinition" or "base.InteractionDefinition")) ids.Add(cls);
            // a Singleton held in a local of the method
            if (ids.Count == 0 && inv.Expression is MemberAccessExpressionSyntax mx && mx.Expression is IdentifierNameSyntax loc)
            {
                var decl = Live(md.Body).OfType<VariableDeclaratorSyntax>().FirstOrDefault(v => v.Identifier.Text == loc.Identifier.Text);
                if (decl?.Initializer != null) ids.AddRange(decl.Initializer.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>().Where(x => x.Name.Identifier.Text is "Singleton").Select(x => x.Expression.ToString().Split('.').Last()));
            }
            foreach (var id in ids.Distinct())
            {
                edges.Add((cls, id, Rel, Line(inv)));
                if (id == cls || id == "Definition") Hit("CLEANUPPUSH", inv, $"self: {md.Identifier.Text} pushes {id} via {Name(inv)}");
                else Hit("CLEANUPOTHER", inv, $"{md.Identifier.Text} pushes {id} via {Name(inv)}");
            }
        }
    }

    // ---- SIMSTATE ----
    static bool SimHolding(string ty) =>
        System.Text.RegularExpressions.Regex.IsMatch(ty, @"(<|,\s*|^)(Sim|SimDescription|IActor)(\s*[,>\[]|\[\])") || ty.StartsWith("SimQueue") || ty.Contains("Queue<Sim>");

    static void SimState(List<SyntaxTree> trees, Dictionary<string, (string file, int line, string owner, string type)> fields)
    {
        var byName = fields.Keys.Select(k => k.Split('\t')[0]).ToHashSet();
        var adds = new Dictionary<string, List<string>>(); var removes = new Dictionary<string, List<(string where, bool safe)>>();
        foreach (var t in trees)
        {
            var rel = Path.GetRelativePath("/", t.FilePath);
            foreach (var inv in t.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (inv.Expression is not MemberAccessExpressionSyntax ma) continue;
                var recv = ma.Expression switch { MemberAccessExpressionSyntax r => r.Name.Identifier.Text, IdentifierNameSyntax i => i.Identifier.Text, _ => null };
                if (recv == null || !byName.Contains(recv)) continue;
                var nm = ma.Name.Identifier.Text;
                var owner = Owner(inv);
                if (nm is "Add" or "Enqueue" or "Insert" or "AddSim" or "Push" or "AddLast" or "TryAdd")
                    (adds.TryGetValue(recv, out var l) ? l : adds[recv] = new()).Add(owner);
                else if (nm is "Remove" or "RemoveAt" or "Clear" or "Dequeue" or "RemoveAll" or "RemoveSim" or "Pop" or "RemoveFirst")
                {
                    var meth = owner.Split('.').Last();
                    bool safe = inv.Ancestors().Any(x => x is FinallyClauseSyntax)
                        || SafeRemoveMeth.Any(s => meth.Contains(s) && !meth.StartsWith("Run"))
                        || (inv.Ancestors().OfType<BaseMethodDeclarationSyntax>().FirstOrDefault()?.ToString() is string body && (body.Contains("HasBeenDestroyed") || body.Contains("InWorld") || body.Contains("IsValid")))
                        || owner.Contains("OnSimDisposed") || owner.Contains("EventCallback");
                    (removes.TryGetValue(recv, out var l) ? l : removes[recv] = new()).Add((owner, safe));
                }
            }
        }
        foreach (var kv in fields)
        {
            var name = kv.Key.Split('\t')[0];
            if (!adds.TryGetValue(name, out var ad)) continue;
            removes.TryGetValue(name, out var rm); rm ??= new();
            if (rm.Any(r => r.safe)) continue;
            var f = kv.Value;
            Hits.Add(new[] { "SIMSTATE", f.file, f.line.ToString(), f.owner, $"{f.type} {name}: adds in {string.Join(",", ad.Distinct().Take(3))}; removes only in {(rm.Count == 0 ? "(none)" : string.Join(",", rm.Select(r => r.where).Distinct().Take(3)))}" });
        }
    }
}
