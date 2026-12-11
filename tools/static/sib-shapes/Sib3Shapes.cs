using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Seven more bug shapes from older fixes (docs/926). Syntax only; every hit needs a hand check of callers and data.
//  LAZYNULL     a collection field F that the type creates lazily (`F = new ..`) and nulls in another method (`F = null`), read
//               (F.x, F[..], foreach in F) in a method with no null test of F and no assignment of F before the read
//               (seed bribeguard: VelvetRopes.mBribeDictionary nulled by NightlyCleanUp, read by ChargeSimForBribe).
//               Tag `lazy` when the creation sits under `if (F == null)` (EA meant F to be absent at times).
//  DICTINDEX    `d[k]` read (not an assignment target) on a Dictionary-typed field, local or parameter, in a method with no
//               ContainsKey / TryGetValue / Contains / Keys walk of d and k not a key of a foreach over d: the game's Mono
//               throws KeyNotFoundException even through the IDictionary indexer (seeds relremovesafe, dreamcleanup).
//               Tag `teardown` in Remove / Dispose / Cleanup-like methods (a throw there leaves a half-removed object).
//  TABLEINDEX   `kX[i]` on an array field named k* (a tuning table) with a computed index and no kX.Length test in the
//               method: tables shorter than the value range throw IndexOutOfRange (seeds termlenguard, eavacation).
//               Tags `minus1` (index has `- 1`: a 0 / invalid value reads index -1), `cast` (enum or int cast).
//  INTDIV       `a / b` with both sides integer (int literal, .Count, .Length, int-declared local/param, (int) cast) in a
//               float context (float/double declaration, assignment, return, or next to a float operand): the fraction is
//               dropped (seeds taochance, bellydivision (582e), photostars, idleweights (589c), 582c bonus).
//  RANDINCL     RandomUtil.GetInt(X.Count) / GetInt(0, X.Count) (also through a local set from X.Count) and X[..] in the
//               same method: GetInt is inclusive, so 1 in Count+1 reads past the end (seed geniebanish; docs/559 swept it
//               by grep and semgrep, which miss do/while bodies and locals: this is the full-coverage pass).
//  ZERODIV      `x / n` or `x % n` where n is a `.Count` / `.Length` or a local set from one, with no comparison of n (or
//               Count/Any test of the collection) in the method: integer division throws DivideByZero, float gives NaN
//               (seed alarmzeroperiod load path, docs/609 §6.3).
//  ALARMWRONGMGR an alarm field F set from AlarmManager.Global.AddAlarm*(..) and released only through the object's own
//               RemoveAlarm(F) (bare / this. / Target.): GameObject.RemoveAlarm removes from the lot's manager for a non-Sim
//               object (nothing when the object has no lot), and an AlarmHandle carries its manager's lot id, so the Global
//               alarm is never removed; with an owner that is not `this` it is not purged at Dispose either (found by this
//               sweep: RelicStoreRegister.mDayPassedAlarm; cousins of the docs/986 alarm rules). Tag `owner-null`.
//  FOREACHCALL  foreach over a field F whose body calls a method of the same type that Adds / Removes / Clears F (one
//               level): "Collection was modified" on the next MoveNext (seeds viproomrefresh, dancefloorlistdiag; the direct
//               foreach + Remove form was swept in docs/958).
static partial class P
{
    static readonly string[] CollTypes = { "Dictionary<", "List<", "HashSet<", "Queue<", "Stack<", "SortedList<", "IDictionary", "IList", "ICollection", "LinkedList<" };
    static bool IsColl(string ty) => CollTypes.Any(c => ty.Contains(c)) || ty.EndsWith("[]");
    static bool IsDict(string ty) => ty.Contains("Dictionary<") || ty == "IDictionary" || ty.StartsWith("SortedList<");
    static readonly HashSet<string> IntTypes = new() { "int", "uint", "long", "ulong", "short", "ushort", "byte", "sbyte", "Int32", "UInt32", "Int64" };
    static readonly HashSet<string> FloatTypes = new() { "float", "double", "Single", "Double" };

    static string Base(ExpressionSyntax e) => e switch {
        IdentifierNameSyntax i => i.Identifier.Text,
        MemberAccessExpressionSyntax m when m.Expression is ThisExpressionSyntax => m.Name.Identifier.Text,
        _ => null };

    // locals and parameters of a method with their declared types
    static Dictionary<string, string> LocalTypes(BaseMethodDeclarationSyntax m)
    {
        var d = new Dictionary<string, string>();
        foreach (var p in m.ParameterList.Parameters) if (p.Type != null) d[p.Identifier.Text] = p.Type.ToString();
        foreach (var v in m.Body.DescendantNodes().OfType<VariableDeclarationSyntax>())
            foreach (var x in v.Variables)
            {
                var ty = v.Type.ToString();
                if (ty == "var" && x.Initializer?.Value is ObjectCreationExpressionSyntax oc) ty = oc.Type.ToString();
                d[x.Identifier.Text] = ty;
            }
        foreach (var fe in m.Body.DescendantNodes().OfType<ForEachStatementSyntax>()) d[fe.Identifier.Text] = fe.Type.ToString();
        return d;
    }

    static bool IsRead(ExpressionSyntax e) => !(e.Parent is AssignmentExpressionSyntax a && a.Left == e)
        && !(e.Parent is ArgumentSyntax arg && !arg.RefKindKeyword.IsKind(SyntaxKind.None));

    static bool IntIsh(ExpressionSyntax e, Dictionary<string, string> loc)
    {
        switch (e)
        {
            case LiteralExpressionSyntax l: return l.IsKind(SyntaxKind.NumericLiteralExpression) && !l.Token.Text.Contains('.') && !"fFdDmM".Contains(l.Token.Text.Last()) && !l.Token.Text.Contains('e') && !l.Token.Text.Contains('E');
            case ParenthesizedExpressionSyntax p: return IntIsh(p.Expression, loc);
            case CastExpressionSyntax c: return IntTypes.Contains(c.Type.ToString());
            case MemberAccessExpressionSyntax ma: return ma.Name.Identifier.Text is "Count" or "Length";
            case InvocationExpressionSyntax inv: return Name(inv) == "Count";
            case IdentifierNameSyntax id: return loc.TryGetValue(id.Identifier.Text, out var t) && IntTypes.Contains(t);
            case BinaryExpressionSyntax b when b.IsKind(SyntaxKind.AddExpression) || b.IsKind(SyntaxKind.SubtractExpression) || b.IsKind(SyntaxKind.MultiplyExpression):
                return IntIsh(b.Left, loc) && IntIsh(b.Right, loc);
        }
        return false;
    }
    static bool FloatIsh(ExpressionSyntax e, Dictionary<string, string> loc) => e switch {
        LiteralExpressionSyntax l => l.IsKind(SyntaxKind.NumericLiteralExpression) && (l.Token.Text.Contains('.') || "fFdD".Contains(l.Token.Text.Last())),
        IdentifierNameSyntax id => loc.TryGetValue(id.Identifier.Text, out var t) && FloatTypes.Contains(t),
        CastExpressionSyntax c => FloatTypes.Contains(c.Type.ToString()) && !(c.Expression is ParenthesizedExpressionSyntax),
        ParenthesizedExpressionSyntax p => FloatIsh(p.Expression, loc),
        _ => false };

    // the division's value lands in a float: walk up through + - * ( ) and look at the first non-arithmetic parent
    static string FloatContext(BinaryExpressionSyntax div, BaseMethodDeclarationSyntax m, Dictionary<string, string> loc)
    {
        SyntaxNode n = div;
        while (true)
        {
            var p = n.Parent;
            if (p is ParenthesizedExpressionSyntax) { n = p; continue; }
            if (p is CastExpressionSyntax c) return FloatTypes.Contains(c.Type.ToString()) ? "cast-after" : null;
            if (p is BinaryExpressionSyntax b && (b.IsKind(SyntaxKind.AddExpression) || b.IsKind(SyntaxKind.SubtractExpression) || b.IsKind(SyntaxKind.MultiplyExpression) || b.IsKind(SyntaxKind.DivideExpression)))
            {
                var other = b.Left == n ? b.Right : b.Left;
                if (FloatIsh(other, loc)) return "float-operand";
                n = p; continue;
            }
            if (p is EqualsValueClauseSyntax ev && ev.Parent is VariableDeclaratorSyntax vd && vd.Parent is VariableDeclarationSyntax decl)
                return FloatTypes.Contains(decl.Type.ToString()) ? "decl" : null;
            if (p is AssignmentExpressionSyntax a && a.Right == n)
                return a.Left is IdentifierNameSyntax li && loc.TryGetValue(li.Identifier.Text, out var t) && FloatTypes.Contains(t) ? "assign" : null;
            if (p is ReturnStatementSyntax && m is MethodDeclarationSyntax md) return FloatTypes.Contains(md.ReturnType.ToString()) ? "return" : null;
            return null;
        }
    }

    static void Sib3Shapes(List<SyntaxTree> trees, string common)
    {
        // k* array fields anywhere (tuning tables), by name
        var kArrays = new HashSet<string>();
        foreach (var t in trees)
            foreach (var f in t.GetRoot().DescendantNodes().OfType<FieldDeclarationSyntax>())
                if (f.Declaration.Type.ToString().EndsWith("[]"))
                    foreach (var v in f.Declaration.Variables)
                        if (v.Identifier.Text.Length > 1 && v.Identifier.Text[0] == 'k' && char.IsUpper(v.Identifier.Text[1])) kArrays.Add(v.Identifier.Text);

        foreach (var t in trees)
        {
            Rel = Path.GetRelativePath(common, t.FilePath);
            foreach (var type in t.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>())
            {
                var ftypes = new Dictionary<string, string>();
                foreach (var f in type.Members.OfType<FieldDeclarationSyntax>())
                    foreach (var v in f.Declaration.Variables) ftypes[v.Identifier.Text] = f.Declaration.Type.ToString();
                var methods = type.Members.OfType<BaseMethodDeclarationSyntax>().Where(m => m.Body != null).ToList();
                string MName(BaseMethodDeclarationSyntax m) => m is MethodDeclarationSyntax md ? md.Identifier.Text : m is ConstructorDeclarationSyntax ? ".ctor" : "?";

                // ---- LAZYNULL ----
                foreach (var (f, ty) in ftypes)
                {
                    if (!IsColl(ty)) continue;
                    var nulls = new List<BaseMethodDeclarationSyntax>(); bool created = false, lazy = false;
                    foreach (var m in methods)
                        foreach (var a in Live(m.Body).OfType<AssignmentExpressionSyntax>())
                        {
                            if (Base(a.Left) != f) continue;
                            if (a.Right.IsKind(SyntaxKind.NullLiteralExpression)) { if (!(m is ConstructorDeclarationSyntax)) nulls.Add(m); }
                            else if (a.Right is ObjectCreationExpressionSyntax || a.Right is ArrayCreationExpressionSyntax || a.Right is ImplicitObjectCreationExpressionSyntax)
                            {
                                created = true;
                                if (a.Ancestors().OfType<IfStatementSyntax>().Any(i => i.Condition.DescendantNodesAndSelf().OfType<BinaryExpressionSyntax>().Any(b => NullCmp(b, f)))) lazy = true;
                            }
                        }
                    if (nulls.Count == 0 || !created) continue;
                    // same-type helpers that test F for null (guards) or create F (VerifyX), one level
                    bool TestsF(SyntaxNode body) => Live(body).Any(x => x is BinaryExpressionSyntax b && NullCmp(b, f) || x is ConditionalAccessExpressionSyntax ca && Base(ca.Expression) == f);
                    var guardHelpers = methods.OfType<MethodDeclarationSyntax>().Where(h => TestsF(h.Body)).Select(h => h.Identifier.Text).ToHashSet();
                    var props = type.Members.OfType<PropertyDeclarationSyntax>().Where(pp => pp.DescendantNodes().OfType<BinaryExpressionSyntax>().Any(b => NullCmp(b, f))).Select(pp => pp.Identifier.Text).ToHashSet();
                    foreach (var m in methods)
                    {
                        if (m is ConstructorDeclarationSyntax || nulls.Contains(m) && false) continue;
                        var live = Live(m.Body).ToList();
                        bool tested = live.Any(x => x is BinaryExpressionSyntax b && NullCmp(b, f)
                            || x is ConditionalAccessExpressionSyntax ca && Base(ca.Expression) == f
                            || x is BinaryExpressionSyntax c && c.IsKind(SyntaxKind.CoalesceExpression) && Base(c.Left) == f
                            || x is IsPatternExpressionSyntax ip && Base(ip.Expression) == f);
                        if (tested) continue;
                        var firstAssign = live.OfType<AssignmentExpressionSyntax>().Where(a => Base(a.Left) == f).Select(a => a.SpanStart).DefaultIfEmpty(int.MaxValue).Min();
                        SyntaxNode use = live.FirstOrDefault(x => x.SpanStart < firstAssign && (
                            x is MemberAccessExpressionSyntax ma && Base(ma.Expression) == f && !(ma.Parent is AssignmentExpressionSyntax aa && aa.Left == ma)
                            || x is ElementAccessExpressionSyntax ea && Base(ea.Expression) == f
                            || x is ForEachStatementSyntax fe && Base(fe.Expression) == f));
                        if (use == null) continue;
                        bool helperGuard = live.Any(x => x.SpanStart < use.SpanStart && (x is InvocationExpressionSyntax hi && (hi.Expression is IdentifierNameSyntax || hi.Expression is MemberAccessExpressionSyntax hm && hm.Expression is ThisExpressionSyntax) && guardHelpers.Contains(Name(hi))
                            || x is IdentifierNameSyntax pid && props.Contains(pid.Identifier.Text)));
                        if (helperGuard) continue;
                        Hit("LAZYNULL", use, $"{f} ({ty}) nulled in {string.Join(",", nulls.Select(MName).Distinct())}; read in {MName(m)} with no null test" + (lazy ? " [lazy]" : ""));
                    }
                }

                foreach (var m in methods)
                {
                    var loc = LocalTypes(m);
                    string TypeOf(string n) => loc.TryGetValue(n, out var lt) ? lt : ftypes.TryGetValue(n, out var ft) ? ft : null;
                    var live = Live(m.Body).ToList();
                    var mn = MName(m);

                    // ---- DICTINDEX ----
                    foreach (var ea in live.OfType<ElementAccessExpressionSyntax>())
                    {
                        var d = Base(ea.Expression); if (d == null) continue;
                        var ty = TypeOf(d); if (ty == null || !IsDict(ty)) continue;
                        if (!IsRead(ea)) continue;
                        if (ea.Parent is AssignmentExpressionSyntax ca && ca.Left == ea) continue;
                        bool guarded = live.Any(x => x is InvocationExpressionSyntax inv && inv.Expression is MemberAccessExpressionSyntax ma && Base(ma.Expression) == d
                                && ma.Name.Identifier.Text is "ContainsKey" or "TryGetValue" or "Contains")
                            || live.Any(x => x is ForEachStatementSyntax fe && (Base(fe.Expression) == d || fe.Expression.ToString().EndsWith(d + ".Keys") || fe.Expression.ToString().EndsWith(d + ".Keys")));
                        if (guarded) continue;
                        // key written just before in the same method (d[k] = v / d.Add(k, ..)) counts as known
                        var key = ea.ArgumentList.Arguments.FirstOrDefault()?.ToString();
                        bool added = live.Any(x => x.SpanStart < ea.SpanStart && (x is AssignmentExpressionSyntax a && a.Left is ElementAccessExpressionSyntax l && Base(l.Expression) == d && l.ArgumentList.Arguments.FirstOrDefault()?.ToString() == key
                            || x is InvocationExpressionSyntax inv && inv.Expression is MemberAccessExpressionSyntax ma && Base(ma.Expression) == d && ma.Name.Identifier.Text == "Add" && inv.ArgumentList.Arguments.FirstOrDefault()?.ToString() == key));
                        if (added) continue;
                        bool inTry = ea.Ancestors().OfType<TryStatementSyntax>().Any(tr => tr.Catches.Count > 0 && tr.Block.Span.Contains(ea.Span));
                        Hit("DICTINDEX", ea, $"{d}[{key}] ({ty}) with no key test" + (IsTeardown(mn) ? " [teardown]" : "") + (inTry ? " [in-try]" : "") + (loc.ContainsKey(d) ? " [local]" : ""));
                    }

                    // ---- TABLEINDEX ----
                    foreach (var ea in live.OfType<ElementAccessExpressionSyntax>())
                    {
                        string arr = ea.Expression switch { IdentifierNameSyntax i => i.Identifier.Text, MemberAccessExpressionSyntax ma => ma.Name.Identifier.Text, _ => null };
                        if (arr == null || !kArrays.Contains(arr)) continue;
                        if (loc.ContainsKey(arr)) continue;
                        var idx = ea.ArgumentList.Arguments.FirstOrDefault()?.Expression; if (idx == null || idx is LiteralExpressionSyntax) continue;
                        if (ea.Parent is AssignmentExpressionSyntax a0 && a0.Left == ea) continue;
                        if (live.Any(x => x is MemberAccessExpressionSyntax ma && ma.Name.Identifier.Text is "Length" or "GetLength" && ma.Expression.ToString().EndsWith(arr))) continue;
                        if (idx.ToString().Contains("Math.Min") || idx.ToString().Contains("Clamp")) continue;
                        // a for loop bounded by the table itself
                        var tags = new List<string>();
                        if (idx.ToString().Contains("- 1")) tags.Add("minus1");
                        if (idx.DescendantNodesAndSelf().OfType<CastExpressionSyntax>().Any()) tags.Add("cast");
                        if (idx.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Any(i => Name(i) == "GetInt")) tags.Add("random");
                        Hit("TABLEINDEX", ea, $"{arr}[{idx}] no Length test" + (tags.Count > 0 ? " [" + string.Join(",", tags) + "]" : ""));
                    }

                    // ---- INTDIV + ZERODIV ----
                    foreach (var b in live.OfType<BinaryExpressionSyntax>())
                    {
                        if (!(b.IsKind(SyntaxKind.DivideExpression) || b.IsKind(SyntaxKind.ModuloExpression))) continue;
                        if (b.IsKind(SyntaxKind.DivideExpression) && IntIsh(b.Left, loc) && IntIsh(b.Right, loc) && !(b.Left is LiteralExpressionSyntax && b.Right is LiteralExpressionSyntax))
                        {
                            var ctx = FloatContext(b, m, loc);
                            if (ctx != null) Hit("INTDIV", b, $"{b} integer division in a float ({ctx})");
                        }
                        // ZERODIV: divisor is X.Count / X.Length / Count() or a local set from one
                        var r = b.Right is ParenthesizedExpressionSyntax pr ? pr.Expression : b.Right;
                        string coll = null, dv = r.ToString();
                        if (r is MemberAccessExpressionSyntax rm && rm.Name.Identifier.Text is "Count" or "Length") coll = rm.Expression.ToString();
                        else if (r is InvocationExpressionSyntax ri && Name(ri) == "Count" && ri.Expression is MemberAccessExpressionSyntax rim) coll = rim.Expression.ToString();
                        else if (r is IdentifierNameSyntax rid)
                        {
                            var init = live.OfType<VariableDeclaratorSyntax>().FirstOrDefault(v => v.Identifier.Text == rid.Identifier.Text)?.Initializer?.Value;
                            if (init is MemberAccessExpressionSyntax im && im.Name.Identifier.Text is "Count" or "Length") coll = im.Expression.ToString();
                        }
                        if (coll == null) continue;
                        bool tested = live.Any(x => x is BinaryExpressionSyntax c && (c.IsKind(SyntaxKind.EqualsExpression) || c.IsKind(SyntaxKind.NotEqualsExpression) || c.IsKind(SyntaxKind.GreaterThanExpression)
                                || c.IsKind(SyntaxKind.LessThanExpression) || c.IsKind(SyntaxKind.GreaterThanOrEqualExpression) || c.IsKind(SyntaxKind.LessThanOrEqualExpression))
                                && (c.Left.ToString() == dv || c.Right.ToString() == dv || c.Left.ToString().StartsWith(coll + ".") || c.Right.ToString().StartsWith(coll + ".")))
                            || live.Any(x => x is InvocationExpressionSyntax inv && Name(inv) is "Any" && inv.Expression is MemberAccessExpressionSyntax am && am.Expression.ToString() == coll)
                            || b.Ancestors().OfType<ForStatementSyntax>().Any(f => f.Condition != null && f.Condition.ToString().Contains(coll + "."))
                            || b.Ancestors().OfType<ForEachStatementSyntax>().Any(f => f.Expression.ToString() == coll);
                        if (tested) continue;
                        bool intDiv = IntIsh(b.Left, loc) || b.IsKind(SyntaxKind.ModuloExpression);
                        Hit("ZERODIV", b, $"{b} divisor {dv} never tested" + (intDiv ? " [int: throws]" : " [float: NaN/Inf]"));
                    }

                    // ---- RANDINCL ----
                    var cntLocals = live.OfType<VariableDeclaratorSyntax>().Where(v => v.Initializer?.Value is MemberAccessExpressionSyntax im && im.Name.Identifier.Text is "Count" or "Length")
                        .GroupBy(v => v.Identifier.Text).ToDictionary(g => g.Key, g => ((MemberAccessExpressionSyntax)g.First().Initializer.Value).Expression.ToString(), StringComparer.Ordinal);
                    foreach (var inv in live.OfType<InvocationExpressionSyntax>())
                    {
                        if (Name(inv) != "GetInt" || !inv.Expression.ToString().Contains("RandomUtil")) continue;
                        var args = inv.ArgumentList.Arguments; if (args.Count == 0) continue;
                        var last = args.Last().Expression;
                        string coll = last is MemberAccessExpressionSyntax lm && lm.Name.Identifier.Text is "Count" or "Length" ? lm.Expression.ToString()
                            : last is IdentifierNameSyntax li && cntLocals.TryGetValue(li.Identifier.Text, out var c0) ? c0 : null;
                        if (coll == null) continue;
                        bool indexed = live.Any(x => x is ElementAccessExpressionSyntax e && e.Expression.ToString() == coll)
                            || live.Any(x => x is InvocationExpressionSyntax i2 && Name(i2) is "ElementAt" or "RemoveAt" or "GetValue" && i2.Expression is MemberAccessExpressionSyntax im2 && im2.Expression.ToString() == coll);
                        Hit("RANDINCL", inv, $"{inv} inclusive of {coll}.Count" + (indexed ? " [indexes " + coll + "]" : " [no index seen]"));
                    }
                }

                // ---- ALARMWRONGMGR ----
                if (!(type.Identifier.Text == "Sim"))
                {
                    var gAlarms = new Dictionary<string, (SyntaxNode at, string owner)>();
                    var releases = new Dictionary<string, List<string>>();
                    var selfAlarms = new Dictionary<string, SyntaxNode>();
                    foreach (var m in methods)
                        foreach (var x in Live(m.Body))
                        {
                            if (x is AssignmentExpressionSyntax a && a.Right is InvocationExpressionSyntax ai && AlarmAdd.Contains(Name(ai)) && ai.Expression.ToString().StartsWith("AlarmManager.Global."))
                            {
                                var f = Base(a.Left); if (f == null || !ftypes.ContainsKey(f)) continue;
                                var args = ai.ArgumentList.Arguments;
                                gAlarms[f] = (a, args.Count > 0 ? args.Last().Expression.ToString() : "?");
                            }
                            if (x is AssignmentExpressionSyntax sa && sa.Right is InvocationExpressionSyntax si && AlarmAdd.Contains(Name(si))
                                && (si.Expression is IdentifierNameSyntax || si.Expression is MemberAccessExpressionSyntax sm && sm.Expression is ThisExpressionSyntax))
                            {
                                var f = Base(sa.Left); if (f != null && ftypes.ContainsKey(f)) selfAlarms[f] = sa;
                            }
                            if (x is InvocationExpressionSyntax ri && Name(ri) == "RemoveAlarm" && ri.ArgumentList.Arguments.Count == 1)
                            {
                                var f = Base(ri.ArgumentList.Arguments[0].Expression); if (f == null) continue;
                                string how = ri.Expression switch {
                                    IdentifierNameSyntax => "self",
                                    MemberAccessExpressionSyntax rm when rm.Expression is ThisExpressionSyntax || rm.Expression is BaseExpressionSyntax => "self",
                                    MemberAccessExpressionSyntax rm when rm.Expression.ToString().StartsWith("AlarmManager.Global") => "global",
                                    MemberAccessExpressionSyntax rm when rm.Expression.ToString().Contains("AlarmManager") => "lotmgr",
                                    MemberAccessExpressionSyntax rm => rm.Expression.ToString() is "Target" or "mTarget" or "Owner" or "mOwner" ? "obj:" + rm.Expression : "other:" + rm.Expression,
                                    _ => "?" };
                                if (!releases.TryGetValue(f, out var l)) releases[f] = l = new List<string>();
                                l.Add(how);
                            }
                        }
                    foreach (var (f, (at, owner)) in gAlarms)
                    {
                        if (!releases.TryGetValue(f, out var l) || l.Count == 0) continue;
                        if (l.Any(h => h == "global" || h == "lotmgr" || h.StartsWith("other:"))) continue;
                        Hit("ALARMWRONGMGR", at, $"{f} = AlarmManager.Global.Add.. (owner {owner}); released only by {string.Join(",", l.Distinct())}.RemoveAlarm" + (owner == "null" ? " [owner-null]" : ""));
                    }
                    foreach (var (f, at) in selfAlarms)
                    {
                        if (!releases.TryGetValue(f, out var l) || l.Count == 0) continue;
                        if (l.Any(h => h != "global")) continue;
                        Hit("ALARMWRONGMGR", at, $"{f} = AddAlarm.. (object's own: lot manager when on a lot); released only by AlarmManager.Global.RemoveAlarm [reverse]");
                    }
                }

                // ---- FOREACHCALL ----
                var mutators = new Dictionary<string, HashSet<string>>();   // method -> fields it mutates
                foreach (var m in methods)
                {
                    if (!(m is MethodDeclarationSyntax md)) continue;
                    var hs = Live(m.Body).OfType<InvocationExpressionSyntax>()
                        .Where(i => i.Expression is MemberAccessExpressionSyntax ma && ma.Name.Identifier.Text is "Add" or "Remove" or "RemoveAt" or "Clear" or "Insert" or "RemoveAll" or "AddRange")
                        .Select(i => Base(((MemberAccessExpressionSyntax)i.Expression).Expression)).Where(f => f != null && ftypes.ContainsKey(f)).ToHashSet();
                    if (hs.Count > 0) { if (!mutators.TryGetValue(md.Identifier.Text, out var ex)) mutators[md.Identifier.Text] = hs; else ex.UnionWith(hs); }
                }
                foreach (var m in methods)
                    foreach (var fe in Live(m.Body).OfType<ForEachStatementSyntax>())
                    {
                        var f = Base(fe.Expression); if (f == null || !ftypes.ContainsKey(f)) continue;
                        foreach (var inv in fe.Statement.DescendantNodes().OfType<InvocationExpressionSyntax>())
                        {
                            bool local = inv.Expression is IdentifierNameSyntax || inv.Expression is MemberAccessExpressionSyntax mm && mm.Expression is ThisExpressionSyntax;
                            if (!local) continue;
                            var n = Name(inv);
                            if (mutators.TryGetValue(n, out var hs) && hs.Contains(f) && n != MName(m))
                            {
                                bool brk = fe.Statement.DescendantNodes().Any(x => (x is BreakStatementSyntax || x is ReturnStatementSyntax) && x.SpanStart > inv.SpanStart);
                                Hit("FOREACHCALL", inv, $"foreach over {f} calls {n}, which changes {f}" + (brk ? " [break/return after]" : ""));
                            }
                        }
                    }
            }
        }
    }
}
