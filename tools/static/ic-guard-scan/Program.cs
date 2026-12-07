// ic-guard-scan: every call of a script internal call that a mod declares itself ([MethodImpl(InternalCall)] extern in the
// scanned roots), with the readiness gate in front of it (docs/700).
// Why: EA's mint interpreter resolves an [InternalCall] whose name was never registered to 0 and calls it (eip 0 crash,
// docs/540 §2). No MissingMethodException is thrown, so a try/catch around the call protects nothing: a mod IC needs a
// readiness answer from the native side before its first call (ts3native viewer channel code 25 = [UnseenTable] ICs,
// 38 = AutShadowNative ICs).
//
// usage: dotnet run -c Release -- <out.tsv> <root>...      (roots: mods/ and/or decompiled assembly dirs)
// Output TSV: rule, file, line, type.method, IC, and for a row not gated the first caller chain that is not gated. Exit 1 when an UNGATED or CATCHONLY row is written.
//
// Rules (syntax only; names, not symbols):
//  GATED      the call's method, or every caller chain of it (by simple name, up to 8 levels), passes a gate first:
//             an invocation of a gate predicate (GatePreds) earlier in the method or in an enclosing if / && / ?: condition,
//             or an early `return` behind such a predicate.
//  CATCHONLY  no gate, the call sits inside a try with a catch: the catch never sees an unregistered IC.
//  UNGATED    no gate and no try.
// A method whose comment line right above it says `// ic-gate: <why>` counts as gated (hand-checked: the gate sits behind
// state the syntax cannot follow, e.g. AutShadow's go-live search objects that exist only after Ready()).
// EA's own [InternalCall] externs are registered by the exe at start and are not listed (only externs declared in the roots
// whose class name ends in "Native" are mod ICs: Ts3Fixes.*Native).
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

static class P
{
    // the readiness predicates of ts3fixes (Fixes.UtbIcReady: code 25; Fixes.AsIcReady: code 38)
    // Ready = AutShadow's per-load probe (AsIcReady first); more are derived: a bool method whose every return is false or a gate
    static readonly HashSet<string> GatePreds = new() { "UtbIcReady", "AsIcReady", "Ready" };
    // per-load state fields that are set only after a gate passed (AutShadow: sProbe = 1 after Ready, sInWork while a worker
    // job runs, sLiveMode set by LiveReady inside Ready, all only after Ready; UnseenTable: sUtbN >= 0 only after UtbIcReady said yes): a condition that reads one counts as a gate
    static readonly HashSet<string> GateFields = new() { "sProbe", "sInWork", "sLiveMode", "sUtbN" };

    static readonly HashSet<string> IcClasses = new();          // classes that declare mod ICs
    static readonly HashSet<string> IcNames = new();            // Class.Method
    static readonly List<(string file, SyntaxTree tree)> Trees = new();
    static readonly Dictionary<string, List<InvocationExpressionSyntax>> CallsByName = new();

    static int Line(SyntaxNode n) => n.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
    static SyntaxNode Body(SyntaxNode n) => n.AncestorsAndSelf().FirstOrDefault(a => a is BaseMethodDeclarationSyntax || a is AccessorDeclarationSyntax || a is LocalFunctionStatementSyntax);
    static string BodyName(SyntaxNode b) => b switch {
        MethodDeclarationSyntax m => m.Identifier.Text,
        ConstructorDeclarationSyntax => ".ctor",
        LocalFunctionStatementSyntax l => l.Identifier.Text,
        AccessorDeclarationSyntax a => (a.Parent?.Parent as PropertyDeclarationSyntax)?.Identifier.Text + "." + a.Keyword.Text,
        _ => "?" };
    static string Owner(SyntaxNode n)
    {
        var t = string.Join("+", n.Ancestors().OfType<BaseTypeDeclarationSyntax>().Reverse().Select(x => x.Identifier.Text));
        var b = Body(n);
        return t + "." + (b == null ? "?" : BodyName(b));
    }
    static string Callee(InvocationExpressionSyntax inv) => inv.Expression switch {
        MemberAccessExpressionSyntax m => m.Name.Identifier.Text,
        IdentifierNameSyntax i => i.Identifier.Text,
        GenericNameSyntax g => g.Identifier.Text,
        _ => "" };
    // a gate field read counts only outside the methods that write the field (Ready sets sProbe: its own reads gate nothing)
    static bool IsGateCall(SyntaxNode n) => n.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Any(i => GatePreds.Contains(Callee(i)))
        || n.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(i => GateFields.Contains(i.Identifier.Text) && !Writes(Body(n), i.Identifier.Text));
    static bool Writes(SyntaxNode body, string field) => body != null && body.DescendantNodes().OfType<AssignmentExpressionSyntax>()
        .Any(a => a.Left is IdentifierNameSyntax id && id.Identifier.Text == field);
    static bool IsIcCall(InvocationExpressionSyntax inv) => inv.Expression is MemberAccessExpressionSyntax ma && ma.Expression is IdentifierNameSyntax c
        && IcNames.Contains(c.Identifier.Text + "." + ma.Name.Identifier.Text);

    // derived predicates, to a fixpoint: bool methods whose every return is `false` or an expression with a gate in it
    static void DerivePreds()
    {
        for (bool grew = true; grew;)
        {
            grew = false;
            foreach (var (_, t) in Trees)
                foreach (var md in t.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>())
                {
                    if (md.ReturnType.ToString() != "bool" || GatePreds.Contains(md.Identifier.Text)) continue;
                    var rets = md.ExpressionBody != null ? new List<ExpressionSyntax> { md.ExpressionBody.Expression }
                        : md.Body?.DescendantNodes().OfType<ReturnStatementSyntax>().Where(r => Body(r) == md).Select(r => r.Expression).ToList();
                    if (rets == null || rets.Count == 0 || rets.Any(e => e == null)) continue;
                    // each return: `false`, an expression with a gate in it, or behind a gate earlier in the method
                    if (!rets.All(e => e.IsKind(SyntaxKind.FalseLiteralExpression) || IsGateCall(e) || GatedLocally(e))) continue;
                    if (rets.All(e => e.IsKind(SyntaxKind.FalseLiteralExpression))) continue;
                    // a predicate that calls an IC itself without a local gate is no gate (UtbFetch: Fetch in a try)
                    if (md.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(i => IsIcCall(i) && !GatedLocally(i))) continue;
                    GatePreds.Add(md.Identifier.Text);
                    grew = true;
                }
        }
    }

    // a gate that dominates `at` inside its own method body (syntactic approximation)
    static bool GatedLocally(SyntaxNode at)
    {
        var body = Body(at);
        if (body == null) return false;
        // a method marked `// ic-gate: <why>` (checked by hand: reached only after a gate, through state the syntax cannot follow)
        if (body.GetLeadingTrivia().Any(t => t.IsKind(SyntaxKind.SingleLineCommentTrivia) && t.ToString().Contains("ic-gate:"))) return true;
        // enclosing conditions: if (gate) { at }, gate && at, gate ? at : x
        for (var n = at; n != body && n != null; n = n.Parent)
        {
            var p = n.Parent;
            if (p is IfStatementSyntax ifs && ifs.Statement == n && IsGateCall(ifs.Condition)) return true;
            if (p is BinaryExpressionSyntax be && be.IsKind(SyntaxKind.LogicalAndExpression) && be.Right == n && IsGateCall(be.Left)) return true;
            if (p is ConditionalExpressionSyntax ce && ce.WhenTrue == n && IsGateCall(ce.Condition)) return true;
        }
        // an earlier statement of the body that returns / throws behind a gate: if (!gate) return ...; or `if (x || !gate()) return`
        int pos = at.SpanStart;
        foreach (var ifs in body.DescendantNodes().OfType<IfStatementSyntax>())
        {
            if (ifs.Span.End > pos || !IsGateCall(ifs.Condition)) continue;
            if (ifs.Statement.DescendantNodesAndSelf().Any(s => s is ReturnStatementSyntax || s is ThrowStatementSyntax)) return true;
        }
        return false;
    }

    // the first caller chain that is not gated (report column): method <- caller <- ... (entry = no caller found)
    static string Chain(string name, int depth, HashSet<string> seen)
    {
        if (depth > 8 || !seen.Add(name)) return name + " (cycle)";
        if (!CallsByName.TryGetValue(name, out var calls) || calls.Count == 0) return name + " (entry)";
        foreach (var c in calls)
            if (!GatedLocally(c) && Body(c) is SyntaxNode b && !CallersGated(BodyName(b), 0, new HashSet<string>()))
                return name + " <- " + Chain(BodyName(b), depth + 1, seen);
        return name;
    }

    static readonly Dictionary<string, bool> Memo = new();
    // every caller of method `name` is gated (callers found by simple name in the roots); no caller = an entry (hook,
    // delegate, event): not gated
    static bool CallersGated(string name, int depth, HashSet<string> seen)
    {
        if (GatePreds.Contains(name)) return false;  // a gate predicate's own ICs need a local gate in its body
        if (Memo.TryGetValue(name, out var m)) return m;
        if (depth > 8 || !seen.Add(name)) return false;
        bool ok = CallsByName.TryGetValue(name, out var calls) && calls.Count > 0
            // a call inside a gate predicate's own body needs a local gate (its callers trust its answer, not its body)
            && calls.All(c => GatedLocally(c) || (Body(c) is SyntaxNode b && !GatePreds.Contains(BodyName(b)) && CallersGated(BodyName(b), depth + 1, seen)));
        if (depth == 0) Memo[name] = ok;
        return ok;
    }

    static int Main(string[] a)
    {
        if (a.Length < 2) { Console.Error.WriteLine("usage: <out.tsv> <root>..."); return 2; }
        int files = 0, errs = 0;
        var opt = new CSharpParseOptions(LanguageVersion.Latest);
        foreach (var root in a.Skip(1))
            foreach (var f in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                if (f.Contains("/obj/") || f.Contains("/bin/")) continue;
                var t = CSharpSyntaxTree.ParseText(File.ReadAllText(f), opt, f);
                files++;
                if (t.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error)) errs++;
                Trees.Add((f, t));
            }
        // pass 1: mod ICs (extern + MethodImpl(InternalCall), class name ending in Native)
        foreach (var (_, t) in Trees)
            foreach (var md in t.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>())
            {
                if (!md.Modifiers.Any(SyntaxKind.ExternKeyword)) continue;
                if (!md.AttributeLists.SelectMany(l => l.Attributes).Any(at => at.ToString().Contains("InternalCall"))) continue;
                var cls = md.Parent as ClassDeclarationSyntax;
                if (cls == null || !cls.Identifier.Text.EndsWith("Native")) continue;
                IcClasses.Add(cls.Identifier.Text);
                IcNames.Add(cls.Identifier.Text + "." + md.Identifier.Text);
            }
        DerivePreds();
        // pass 2: call index by simple name
        foreach (var (_, t) in Trees)
            foreach (var inv in t.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var n = Callee(inv);
                if (n.Length == 0) continue;
                if (!CallsByName.TryGetValue(n, out var l)) CallsByName[n] = l = new();
                l.Add(inv);
            }
        // pass 3: each IC call
        var rows = new List<string>();
        int bad = 0;
        foreach (var (f, t) in Trees)
            foreach (var inv in t.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (!IsIcCall(inv)) continue;
                var ma = (MemberAccessExpressionSyntax)inv.Expression;
                var ic = ((IdentifierNameSyntax)ma.Expression).Identifier.Text + "." + ma.Name.Identifier.Text;
                bool gated = GatedLocally(inv) || (Body(inv) is SyntaxNode b && CallersGated(BodyName(b), 0, new HashSet<string>()));
                bool inTry = inv.Ancestors().OfType<TryStatementSyntax>().Any(tr => tr.Catches.Count > 0 && tr.Block.Span.Contains(inv.Span));
                string rule = gated ? "GATED" : inTry ? "CATCHONLY" : "UNGATED";
                if (!gated) bad++;
                string chain = gated || Body(inv) is not SyntaxNode cb ? "" : Chain(BodyName(cb), 0, new HashSet<string>());
                rows.Add(string.Join('\t', rule, Path.GetRelativePath(Directory.GetCurrentDirectory(), f), Line(inv), Owner(inv), ic, chain));
            }
        File.WriteAllLines(a[0], new[] { "rule\tfile\tline\tmethod\tic\tchain" }.Concat(rows));
        Console.Error.WriteLine($"ic-guard-scan: {files} files ({errs} with parse errors), {IcNames.Count} mod ICs in {IcClasses.Count} classes, {rows.Count} calls, {bad} not gated");
        return bad > 0 ? 1 : 0;
    }
}
