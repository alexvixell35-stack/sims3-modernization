using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Five more bug shapes, taken from older fixes proven in game or ON by default (docs/986). Syntax only; every hit needs a
// hand check of its callers.
//  HANDLEREARM    `F = AddAlarm*(..)` / `F = new *Broadcaster(..)` / `F = VisualEffect.Create(..)` into a field, in a method
//                 that neither releases F (RemoveAlarm(F), F.Dispose(), F.Stop(), F = null) nor tests F before the
//                 assignment: a second call leaks the first alarm / broadcaster / effect, which keeps firing with no handle
//                 (seeds sandwichalarm, serviceshowalarm, tvsyncalarm, hottubseatposture, chocfountaingeyser,
//                 heartbrokenbcast, rummagebcast, playpentalkcast, spoilbroadcast, sciencefxstop, petharvestvfx).
//                 Tags: `loop` (inside a loop), `multi` (another method of the type assigns F too), `never` (F is never
//                 released anywhere in the file).
//  DISPOSENOBASE  `override` Dispose / OnDestroy / Destroy / OnDisposed / OnRemovedFromWorld / Shutdown with no `base.<same>`
//                 call: the base teardown (alarm owner purge, queued interactions on the object, use lists) is skipped
//                 (seed disposebase). Interaction Cleanup is the docs/905 rule and is not repeated here.
//  EMPTYPICK      RandomUtil.GetRandomObjectFromList(X) (throws ArgumentException on an empty list) or X[0] on a list X
//                 the method never tests for Count/Length/Any (seeds prankditchempty, digsiteemptypick, spbucketindex).
//  WALKSTYLELEAK  `<sim>.RequestWalkStyle(..)` (Sim- or routing-component-level: not released by the interaction's
//                 Cleanup) in a file with no UnrequestWalkStyle, or whose only unrequests are on the normal path of the
//                 same method (seeds megaphonerun, dragoncurserun, vhomewalk, gohomewalk, turnrealwalk).
//  ALARMDISCARD   AddAlarm* whose result is thrown away in a type that RemoveAlarm()s an AlarmHandle field no AddAlarm ever
//                 sets: EA meant to keep the handle, so its Cleanup cannot cancel the alarm (found by this sweep: SnoopForClues).
//  ALARMNOTEARDOWN an alarm kept in field F, whose owner argument is not `this` (so AlarmManager.OnDispose does not purge
//                 it), in a type that has a teardown method (Dispose / Cleanup / Exit / OnReset / ...) none of which
//                 removes F: the callback runs after its owner ended (seeds agingalarmcancel, butlerpayalarm,
//                 lifeguardsurvey, celebalarmnull).
static partial class P
{
    static readonly string[] AlarmAdd = { "AddAlarm", "AddAlarmRepeating", "AddAlarmDay", "AddAlarmDayNonRepeating" };
    static readonly string[] TeardownNames = { "Dispose", "OnDestroy", "Destroy", "Cleanup", "CleanUp", "Exit", "OnReset", "Reset",
        "Shutdown", "OnRemoved", "Cancel", "OnDisposed", "Unregister", "OnShutdown", "CleanupAfter", "OnRemoval", "Unrequest", "OnExit", "Exit", "End", "Stop", "Finish", "Remove" };
    static readonly HashSet<string> DisposeLike = new() { "Dispose", "OnDestroy", "Destroy", "OnDisposed", "OnRemovedFromWorld", "Shutdown" };
    static bool IsTeardown(string m) => TeardownNames.Any(t => m.Contains(t)) && !m.StartsWith("Run") && !m.StartsWith("Add") && !m.StartsWith("Start");

    static string Field(ExpressionSyntax e) => e switch {
        IdentifierNameSyntax i => i.Identifier.Text,
        MemberAccessExpressionSyntax m when m.Expression is ThisExpressionSyntax => m.Name.Identifier.Text,
        MemberAccessExpressionSyntax m => m.ToString(),
        _ => null };

    static string AcquireKind(ExpressionSyntax e)
    {
        if (e is CastExpressionSyntax c) e = c.Expression;
        if (e is InvocationExpressionSyntax inv)
        {
            var n = Name(inv);
            if (AlarmAdd.Contains(n)) return "alarm";
            if (n == "Create" && inv.Expression is MemberAccessExpressionSyntax ma && ma.Expression.ToString().EndsWith("VisualEffect")) return "vfx";
            if (n == "CreateVisualEffect") return "vfx";
        }
        if (e is ObjectCreationExpressionSyntax oc && oc.Type.ToString().EndsWith("Broadcaster")) return "bcast";
        return null;
    }

    // F is released, nulled or tested in this node
    static bool Touches(SyntaxNode n, string f)
    {
        switch (n)
        {
            case InvocationExpressionSyntax inv:
                var nm = Name(inv);
                if (nm is "RemoveAlarm" or "Dispose" or "Stop" or "Cancel" or "Destroy" or "StopEffect" or "ResetAlarm" or "AlarmWillYield"
                    || nm.StartsWith("Remove") || nm.StartsWith("Kill") || nm.StartsWith("Stop") || nm.StartsWith("Clear"))
                {
                    if (inv.ArgumentList.Arguments.Any(a => Norm(a.Expression.ToString()) == f)) return true;
                    if (inv.Expression is MemberAccessExpressionSyntax m && Norm(m.Expression.ToString()) == f) return true;
                }
                if (inv.Expression is MemberAccessExpressionSyntax mm && Norm(mm.Expression.ToString()) == f && mm.Name.Identifier.Text is "Dispose" or "Stop" or "EndBroadcast") return true;
                return false;
            case AssignmentExpressionSyntax asg:
                return Norm(asg.Left.ToString()) == f && (asg.Right.IsKind(SyntaxKind.NullLiteralExpression) || asg.Right.ToString().Contains("kInvalidHandle"));
            case BinaryExpressionSyntax b:
                return Norm(b.Left.ToString()) == f || Norm(b.Right.ToString()) == f;
            case MemberAccessExpressionSyntax ma:
                return Norm(ma.Expression.ToString()) == f && ma.Name.Identifier.Text is "IsValid" or "Valid" or "HasValue";
            case ConditionalAccessExpressionSyntax ca:
                return Norm(ca.Expression.ToString()) == f;
        }
        return false;
    }

    static bool NullCmp(BinaryExpressionSyntax b, string v) => (b.IsKind(SyntaxKind.EqualsExpression) || b.IsKind(SyntaxKind.NotEqualsExpression))
        && ((Norm(b.Left.ToString()) == v && b.Right.IsKind(SyntaxKind.NullLiteralExpression)) || (Norm(b.Right.ToString()) == v && b.Left.IsKind(SyntaxKind.NullLiteralExpression)));
    static bool InLoop(SyntaxNode n, SyntaxNode body) => n.Ancestors().TakeWhile(a => a != body).Any(a => a is ForStatementSyntax or ForEachStatementSyntax or WhileStatementSyntax or DoStatementSyntax);


    // EMPTYPICK triage (docs/957): where X comes from and how the pick is reached, as one tag
    // [src=..;ctx=..;guard=..;tier=A|B|C|D]. src: filtered (new list filled by Add under a condition), query (a call that
    // returns what the world holds), removed (X loses entries in the method), runtime (a field the type adds to and
    // removes from), tuning (k-/s-prefixed or readonly field, set from XML), split (string.Split, never empty), copy, param.
    // ctx: debug (Debug/Cheat type or method), load (OnStartup/Parse/Load/static ctor: tuning data), play.
    // guard: caught (inside try with a catch), test (the interaction's Definition.Test calls the same query), none.
    // tier: A = can be empty at runtime, in play, unguarded, and EA tests the pick for null afterwards (EA meant "none");
    // B = can be empty, in play, unguarded; C = can be empty but guarded or debug/load; D = practically never empty.
    static readonly string[] EpQuery = { "GetObjects", "Query", "GetSims", "GetAll", "FindAll", "Where", "ToList", "GetLots", "Find", "Get", "Select", "Filter", "Collect", "Gather", "Sims", "Lots" };
    static string EpTier(string tag, bool nullAfter) => nullAfter ? tag.Replace("tier=B", "tier=A") : tag;
    static string EpClass(TypeDeclarationSyntax type, BaseMethodDeclarationSyntax m, SyntaxNode n, string nx, bool param, VariableDeclaratorSyntax decl, bool built)
    {
        string src;
        var rhs = new List<ExpressionSyntax>();
        if (decl?.Initializer != null) rhs.Add(decl.Initializer.Value);
        rhs.AddRange(Live(m.Body).OfType<AssignmentExpressionSyntax>().Where(a => Norm(a.Left.ToString()) == nx && a.SpanStart < n.SpanStart).Select(a => a.Right));
        var queries = new HashSet<string>();
        foreach (var r in rhs) foreach (var i in r.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>()) queries.Add(Name(i));
        bool removed = Live(m.Body).OfType<InvocationExpressionSyntax>().Any(i => i.SpanStart < n.SpanStart && i.Expression is MemberAccessExpressionSyntax ma
            && Norm(ma.Expression.ToString()) == nx && ma.Name.Identifier.Text is "Remove" or "RemoveAt" or "RemoveAll" or "Clear" or "RemoveRange");
        string fname = Norm(nx).Split('.').Last();
        bool lazy = Live(m.Body).OfType<InvocationExpressionSyntax>().Any(i => Name(i) == "Add" && i.Expression.ToString().StartsWith("Lazy") && i.ArgumentList.Arguments.Any(a => a.Expression.ToString() == nx))
            && Live(m.Body).OfType<BinaryExpressionSyntax>().Any(b => NullCmp(b, nx));
        bool shape = Live(m.Body).OfType<ElementAccessExpressionSyntax>().Any(e => Norm(e.Expression.ToString()) == nx && e.ArgumentList.Arguments.Count == 1
            && e.ArgumentList.Arguments[0].Expression is LiteralExpressionSyntax lit && lit.Token.Value is int k && k > 0);
        bool filledByCall = Live(m.Body).OfType<InvocationExpressionSyntax>().Any(i => i.SpanStart < n.SpanStart && i.ArgumentList.Arguments.Any(a => Norm(a.Expression.ToString()) == nx)
            && !(i.Expression is MemberAccessExpressionSyntax ma2 && Norm(ma2.Expression.ToString()) == nx));
        if (param) src = "param";
        else if (lazy) src = "lazy";
        else if (shape) src = "shape";
        else if (queries.Any(q => q == "Split")) src = "split";
        else if (removed) src = "removed";
        else if (built && rhs.All(r => r is ObjectCreationExpressionSyntax || r.IsKind(SyntaxKind.NullLiteralExpression))) src = "filtered";
        else if (queries.Any(q => EpQuery.Any(e => q.Contains(e)))) src = "query";
        else if (decl == null)
        {
            var fd = type.Members.OfType<FieldDeclarationSyntax>().FirstOrDefault(f => f.Declaration.Variables.Any(v => v.Identifier.Text == fname));
            bool ro = fd != null && fd.Modifiers.Any(SyntaxKind.ReadOnlyKeyword);
            bool tun = fname.Length > 1 && (fname[0] == 'k' || fname[0] == 's' && char.IsUpper(fname[1]) && nx.Contains("Tuning")) && char.IsUpper(fname[1]) || nx.Contains("Tuning") || nx.Contains("kTun");
            bool shrinks = type.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(i => i.Expression is MemberAccessExpressionSyntax ma
                && Norm(ma.Expression.ToString()).EndsWith(fname) && ma.Name.Identifier.Text is "Remove" or "RemoveAt" or "RemoveAll" or "Clear");
            src = tun || (ro && !shrinks) ? "tuning" : shrinks ? "runtime" : "copy";
        }
        else if (rhs.Any(r => r is ObjectCreationExpressionSyntax oc && oc.ArgumentList?.Arguments.Count > 0 && !(oc.ArgumentList.Arguments[0].Expression is LiteralExpressionSyntax))) src = "query";
        else if (filledByCall) src = "query";
        else src = "copy";
        var mname = m is MethodDeclarationSyntax md0 ? md0.Identifier.Text : m is ConstructorDeclarationSyntax c0 && c0.Modifiers.Any(SyntaxKind.StaticKeyword) ? ".cctor" : ".ctor";
        var tnames = string.Join("+", n.Ancestors().OfType<BaseTypeDeclarationSyntax>().Select(x => x.Identifier.Text));
        string ctx = (tnames + mname).Contains("Debug") || (tnames + mname).Contains("Cheat") || tnames.Contains("Test") && !tnames.Contains("Testing") ? "debug"
            : mname is "OnStartup" or ".cctor" or "OnWorldLoadFinished" || mname.StartsWith("Parse") || mname.StartsWith("Load") || mname.StartsWith("Init") && type.Identifier.Text.Contains("Tuning") ? "load" : "play";
        string guard = n.Ancestors().OfType<TryStatementSyntax>().Any(t => t.Catches.Count > 0 && t.Block.Span.Contains(n.Span)) ? "caught" : "none";
        if (guard == "none")
        {
            // the source the list is copied from is tested: new List<T>(D.Keys) with D.Count, GetSims() with GetSimsCount()
            var text = m.Body.ToString();
            foreach (var r in rhs)
            {
                var arg = (r as ObjectCreationExpressionSyntax)?.ArgumentList?.Arguments.FirstOrDefault()?.Expression ?? (r as BinaryExpressionSyntax)?.Left ?? r;
                var root = Norm(arg.ToString().Split('(')[0]);
                foreach (var suf in new[] { ".Keys", ".Values" }) if (root.EndsWith(suf)) root = root.Substring(0, root.Length - suf.Length);
                if (root.Length > 0 && (text.Contains(root + ".Count") || text.Contains(root + ".Length") || text.Contains(root + "Count()") || text.Contains(root + ".Any(")))
                    guard = "srccount";
            }
        }
        if (guard == "none" && queries.Count > 0)
        {
            // interaction Run whose Definition.Test calls one of the same queries: Test likely checks the list is not empty
            var outer = n.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            var defn = outer?.Members.OfType<TypeDeclarationSyntax>().FirstOrDefault(t => t.Identifier.Text.Contains("Definition"));
            var test = defn?.Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(x => x.Identifier.Text == "Test");
            if (test?.Body != null && test.Body.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(i => queries.Contains(Name(i)) && Name(i) is not ("ToList" or "Get" or "Where" or "Add")))
                guard = "test";
        }
        bool canEmpty = src is "filtered" or "query" or "removed" or "runtime" or "param";
        string tier = !canEmpty ? "D" : guard != "none" || ctx != "play" ? "C" : "B";
        return $"[src={src};ctx={ctx};guard={guard};tier={tier}]";
    }

    static void OldShapes(List<SyntaxTree> trees, string common)
    {
        int hr = 0, dn = 0, ep = 0, wl = 0, an = 0;
        foreach (var t in trees)
        {
            Rel = Path.GetRelativePath(common, t.FilePath);
            var root = t.GetRoot();
            foreach (var type in root.DescendantNodes().OfType<TypeDeclarationSyntax>())
            {
                var fields = type.Members.OfType<FieldDeclarationSyntax>().SelectMany(f => f.Declaration.Variables.Select(v => v.Identifier.Text)).ToHashSet();
                var methods = type.Members.OfType<BaseMethodDeclarationSyntax>().Where(m => m.Body != null).ToList();
                string MName(BaseMethodDeclarationSyntax m) => m is MethodDeclarationSyntax md ? md.Identifier.Text : m is ConstructorDeclarationSyntax ? ".ctor" : "?";

                // ---- HANDLEREARM + ALARMNOTEARDOWN ----
                var assigns = new List<(BaseMethodDeclarationSyntax m, AssignmentExpressionSyntax a, string f, string kind)>();
                foreach (var m in methods)
                    foreach (var asg in Live(m.Body).OfType<AssignmentExpressionSyntax>())
                    {
                        var kind = AcquireKind(asg.Right); if (kind == null) continue;
                        var f = Field(asg.Left); if (f == null) continue;
                        f = Norm(f);
                        bool isField = fields.Contains(f) || f.Contains('.');
                        if (!isField) continue;
                        assigns.Add((m, asg, f, kind));
                    }
                foreach (var (m, asg, f, kind) in assigns)
                {
                    if (m is ConstructorDeclarationSyntax) continue;
                    var before = Live(m.Body).Where(x => x.SpanStart < asg.SpanStart && !asg.Span.Contains(x.Span));
                    if (before.Any(x => Touches(x, f))) continue;
                    // the guarding if around the assignment tests F
                    if (asg.Ancestors().TakeWhile(x => x != m.Body).OfType<IfStatementSyntax>().Any(i => i.Condition.DescendantNodesAndSelf().Any(x => Touches(x, f)))) continue;
                    var tags = new List<string>();
                    if (InLoop(asg, m.Body)) tags.Add("loop");
                    if (assigns.Any(o => o.f == f && o.m != m)) tags.Add("multi");
                    bool released = root.DescendantNodes().Any(x => x is InvocationExpressionSyntax && Touches(x, f));
                    if (!released) tags.Add("never");
                    Hit("HANDLEREARM", asg, $"{kind} {f} in {MName(m)} [{string.Join(",", tags)}]"); hr++;
                }
                foreach (var grp in assigns.Where(x => x.kind == "alarm").GroupBy(x => x.f))
                {
                    var teardown = methods.Where(m => IsTeardown(MName(m))).ToList();
                    if (teardown.Count == 0) continue;
                    var inv = (InvocationExpressionSyntax)(grp.First().a.Right is CastExpressionSyntax c ? c.Expression : grp.First().a.Right);
                    var owner = inv.ArgumentList.Arguments.LastOrDefault()?.Expression.ToString() ?? "";
                    if (owner == "this" || owner.EndsWith("this")) continue;
                    var f = grp.Key;
                    if (teardown.Any(m => Live(m.Body).Any(x => Touches(x, f)))) continue;
                    // a teardown that calls a same-type helper which removes F
                    var helpers = methods.Where(m => Live(m.Body).Any(x => x is InvocationExpressionSyntax && Touches(x, f))).Select(MName).ToHashSet();
                    if (teardown.Any(m => Live(m.Body).OfType<InvocationExpressionSyntax>().Any(i => helpers.Contains(Name(i))))) continue;
                    Hit("ALARMNOTEARDOWN", grp.First().a, $"{f} owner `{owner}`; teardown {string.Join(",", teardown.Select(MName).Distinct().Take(4))} never removes it; removed in {(helpers.Count == 0 ? "(nowhere)" : string.Join(",", helpers.Take(3)))}"); an++;
                }

                // ---- ALARMDISCARD: AddAlarm result thrown away while the type removes a handle field nothing ever sets ----
                {
                    var handleFields = type.Members.OfType<FieldDeclarationSyntax>().Where(fd => fd.Declaration.Type.ToString().EndsWith("AlarmHandle"))
                        .SelectMany(fd => fd.Declaration.Variables.Select(v => v.Identifier.Text)).ToHashSet();
                    var setFromAdd = assigns.Where(x => x.kind == "alarm").Select(x => x.f).ToHashSet();
                    var removedNeverSet = handleFields.Where(hf => !setFromAdd.Contains(hf)
                        && methods.Any(m => Live(m.Body).OfType<InvocationExpressionSyntax>().Any(i => Name(i) == "RemoveAlarm" && i.ArgumentList.Arguments.Any(a => Norm(a.Expression.ToString()) == hf)))).ToList();
                    if (removedNeverSet.Count > 0)
                        foreach (var m in methods)
                            foreach (var inv in Live(m.Body).OfType<InvocationExpressionSyntax>().Where(i => AlarmAdd.Contains(Name(i)) && i.Parent is ExpressionStatementSyntax))
                            { Hit("ALARMDISCARD", inv, $"{Name(inv)} result discarded in {MName(m)}; {string.Join(",", removedNeverSet)} is removed but never set from AddAlarm"); an++; }
                }

                // ---- DISPOSENOBASE ----
                foreach (var md in type.Members.OfType<MethodDeclarationSyntax>())
                {
                    var n = md.Identifier.Text;
                    if (!DisposeLike.Contains(n) || !md.Modifiers.Any(SyntaxKind.OverrideKeyword)) continue;
                    var body = (SyntaxNode)md.Body ?? md.ExpressionBody; if (body == null) continue;
                    if (body.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(i => i.Expression is MemberAccessExpressionSyntax ma && ma.Expression is BaseExpressionSyntax && ma.Name.Identifier.Text == n)) continue;
                    var bases = type.BaseList?.Types.FirstOrDefault()?.ToString() ?? "?";
                    Hit("DISPOSENOBASE", md, $"{n} override, base {bases}, {md.Body?.Statements.Count ?? 1} statements"); dn++;
                }

                // ---- EMPTYPICK ----
                foreach (var m in methods)
                {
                    var text = m.Body.ToString();
                    foreach (var n in Live(m.Body))
                    {
                        string x = null; string how = null;
                        if (n is InvocationExpressionSyntax inv && Name(inv) == "GetRandomObjectFromList" && inv.ArgumentList.Arguments.Count == 1)
                        { x = inv.ArgumentList.Arguments[0].Expression.ToString(); how = "GetRandomObjectFromList"; }
                        else if (n is ElementAccessExpressionSyntax ea && ea.ArgumentList.Arguments.Count == 1 && ea.ArgumentList.Arguments[0].ToString() == "0"
                                 && ea.Expression is IdentifierNameSyntax) { x = ea.Expression.ToString(); how = "[0]"; }
                        if (x == null) continue;
                        if (x.Contains('(') || x.Contains('{'))
                        {
                            if (how != "GetRandomObjectFromList" || x.Contains("Enum.GetValues")) continue;
                            // a pick straight from a call: tier A when EA tests the pick for null (or uses ?.) right after
                            var cv = n.Parent is EqualsValueClauseSyntax cev && cev.Parent is VariableDeclaratorSyntax cvd ? cvd.Identifier.Text
                                   : n.Parent is AssignmentExpressionSyntax cpa ? Norm(cpa.Left.ToString()) : null;
                            bool cNull = n.Parent is ConditionalAccessExpressionSyntax
                                || cv != null && Live(m.Body).OfType<BinaryExpressionSyntax>().Any(b => b.SpanStart > n.SpanStart && (NullCmp(b, cv) || cv.StartsWith("m") && NullCmp(b, cv.Substring(1))));
                            Hit("EMPTYPICK", n, $"{how}({x}) on a call result, no count test possible in {MName(m)}{(cNull ? ", null-checked after (EA expected null) [src=call;tier=A]" : " [src=call;tier=B]")}"); ep++;
                            continue;
                        }
                        var nx = Norm(x);
                        if (text.Contains(nx + ".Count") || text.Contains(nx + ".Length") || text.Contains(nx + ".Any(") || text.Contains("Count(" + nx) || text.Contains(nx + " == null || " + nx + ".Count")) continue;
                        // declared with a non-empty initializer, or an array literal
                        var decl = Live(m.Body).OfType<VariableDeclaratorSyntax>().FirstOrDefault(v => v.Identifier.Text == nx);
                        if (decl?.Initializer?.Value is ObjectCreationExpressionSyntax oc && oc.Initializer != null && oc.Initializer.Expressions.Count > 0) continue;
                        if (decl?.Initializer?.Value is ArrayCreationExpressionSyntax or ImplicitArrayCreationExpressionSyntax or InitializerExpressionSyntax) continue;
                        bool param = m.ParameterList.Parameters.Any(p => p.Identifier.Text == nx);
                        bool built = decl != null && Live(m.Body).OfType<InvocationExpressionSyntax>().Any(i => i.Expression is MemberAccessExpressionSyntax ma && ma.Expression.ToString() == nx && ma.Name.Identifier.Text is "Add" or "AddRange");
                        if (how == "[0]" && !built && decl == null) continue;   // fields / params indexed at 0: too noisy, needs types
                        // EA tests the pick for null afterwards: it expected "nothing to pick" to give null, but the call throws
                        string nullAfter = "";
                        var pv = n.Parent is EqualsValueClauseSyntax ev && ev.Parent is VariableDeclaratorSyntax vd ? vd.Identifier.Text
                               : n.Parent is AssignmentExpressionSyntax pa ? Norm(pa.Left.ToString()) : null;
                        if (pv != null && Live(m.Body).OfType<BinaryExpressionSyntax>().Any(b => b.SpanStart > n.SpanStart && NullCmp(b, pv))) nullAfter = ", null-checked after (EA expected null)";
                        Hit("EMPTYPICK", n, $"{how} on {nx} ({(param ? "param" : decl != null ? (built ? "local filled by Add" : "local") : "field")}) with no Count/Length/Any test in {MName(m)}{nullAfter} {EpTier(EpClass(type, m, n, nx, param, decl, built), nullAfter.Length > 0)}"); ep++;
                    }
                }
            }

            // ---- WALKSTYLELEAK (per file: a Run that requests and a Cleanup of the same file that releases is fine) ----
            var reqs = root.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(i => Name(i) == "RequestWalkStyle"
                && i.Expression is MemberAccessExpressionSyntax ma && ma.Expression is not ThisExpressionSyntax and not BaseExpressionSyntax).ToList();
            if (reqs.Count == 0) continue;
            var unreqs = root.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(i => Name(i) == "UnrequestWalkStyle").ToList();
            foreach (var r in reqs)
            {
                var rm = r.Ancestors().OfType<BaseMethodDeclarationSyntax>().FirstOrDefault();
                var rmName = rm is MethodDeclarationSyntax md ? md.Identifier.Text : "?";
                var rType = r.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
                var mine = unreqs.Where(u => u.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault() == rType).ToList();
                var safe = mine.Where(u => u.Ancestors().Any(a => a is FinallyClauseSyntax) || (u.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault() is { } um && um != rm && IsTeardown(um.Identifier.Text))).ToList();
                if (safe.Count > 0) continue;
                var recv = ((MemberAccessExpressionSyntax)r.Expression).Expression.ToString();
                if (recv.Contains("nteraction") || recv.Contains("RabbitHoleBase") || rmName.Contains("RequestWalkStyle") || rmName == "Request") continue;  // interaction-scoped helper / the API itself
                var same = mine.Count(u => u.Ancestors().OfType<BaseMethodDeclarationSyntax>().FirstOrDefault() == rm);
                Hit("WALKSTYLELEAK", r, $"{r.Expression} in {rmName}: unrequests in the type {mine.Count} ({same} in the same method, normal path), none in a teardown or finally"); wl++;
            }
        }
        Console.Error.WriteLine($"old shapes: HANDLEREARM {hr}, ALARMNOTEARDOWN {an}, DISPOSENOBASE {dn}, EMPTYPICK {ep}, WALKSTYLELEAK {wl}");
    }
}
