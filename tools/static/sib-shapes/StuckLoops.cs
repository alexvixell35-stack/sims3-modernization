using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Stuck-Sim loop shapes (docs/889). Syntax only; every hit needs a hand check. Runs over all decompiled files and mods/.
// usage: dotnet run -c Release -- --stuck <out.tsv> <root>...
//  WAITNOBOUND  while / do / for(;;) with a Sleep / Yield in its body and no bound: no counter stepped in the body and
//               tested in the condition or an `if` of the body, no ExitReason read, no clock read (SimClock, ElapsedTime,
//               DateAndTime, StopWatch). Tags: `other:<name>` the condition reads a local / parameter object (its exit
//               depends on another Sim or object: shape 2), `guarded` when the loop also tests HasBeenDestroyed / InWorld /
//               null of something, `event-only` when the condition is a field of the type whose every write sits in a
//               callback (a method passed as a delegate, a lambda, On* / *Callback / *Handler: shape 5), `jump` when the
//               body has a break / return (some other way out exists).
//  WAITEXITNARROW  WaitForExitReason(float.MaxValue, ..): the wait ends only on the listed exit reasons.
//  RETRYNOCAP   while / do / for(;;) whose body plans, routes or pushes (DoRoute, Plan, RouteTo*, PushSimInteraction,
//               TryPushAsContinuation, AddNext ..) with no counter and no collection walk in the condition. Tag `exit` when
//               an ExitReason is read. RUNREPUSH: Run / route-fail code that pushes its own type's Singleton with no
//               counter compare in the method.
//  FLAGSTALE    `F = true` (or F++) .. yield .. `F = false` (or F--) in one method, the clear not in a finally, and no
//               Cleanup / Reset / Dispose / Destroy / Exit-like method of the file clears a member of that name: a reset or
//               exception between the two leaves the flag set.
//  FOREACHMUT   foreach over C whose body calls C.Add / Remove / RemoveAt / Clear / Insert with no break / return after it.
//  FIRSTRET     foreach whose body always ends in `return` (no continue): only the first item is ever looked at.
static partial class P
{
    static readonly HashSet<string> SleepNames = new() { "Sleep", "Yield", "YieldThread", "WaitForTurn" };
    static readonly string[] ClockWords = { "SimClock", "ElapsedTime", "DateAndTime", "StopWatch", "Stopwatch", "TimeElapsed", "Ticks", "TickCount", "GetTime" };
    static readonly string[] GuardWords = { "HasBeenDestroyed", "InWorld", "IsValid", "== null", "!= null", "IsActive", "Disposed" };
    static readonly HashSet<string> RetryCalls = new() { "DoRoute", "Plan", "PlanPath", "PushSimInteraction", "TryPushAsContinuation", "PushAsContinuation", "AddNext", "AddNextInteraction", "DoRouteWithFollowers", "PushInteraction", "ForceSituationSpecificInteraction" };
    static readonly HashSet<string> MutNames = new() { "Add", "Remove", "RemoveAt", "Clear", "Insert", "RemoveAll", "AddRange", "RemoveRange" };

    static bool IsLoop(SyntaxNode n, out ExpressionSyntax cond, out StatementSyntax body)
    {
        cond = null; body = null;
        switch (n)
        {
            case WhileStatementSyntax w: cond = w.Condition; body = w.Statement; return true;
            case DoStatementSyntax d: cond = d.Condition; body = d.Statement; return true;
            case ForStatementSyntax f when f.Incrementors.Count == 0: cond = f.Condition; body = f.Statement; return true;
        }
        return false;
    }
    static IEnumerable<string> Stepped(SyntaxNode body)
    {
        foreach (var n in Live(body))
        {
            ExpressionSyntax t = n switch {
                PostfixUnaryExpressionSyntax p when p.IsKind(SyntaxKind.PostIncrementExpression) || p.IsKind(SyntaxKind.PostDecrementExpression) => p.Operand,
                PrefixUnaryExpressionSyntax p when p.IsKind(SyntaxKind.PreIncrementExpression) || p.IsKind(SyntaxKind.PreDecrementExpression) => p.Operand,
                AssignmentExpressionSyntax a when a.IsKind(SyntaxKind.AddAssignmentExpression) || a.IsKind(SyntaxKind.SubtractAssignmentExpression) => a.Left,
                AssignmentExpressionSyntax a when a.IsKind(SyntaxKind.SimpleAssignmentExpression) && a.Right is BinaryExpressionSyntax b && (b.IsKind(SyntaxKind.AddExpression) || b.IsKind(SyntaxKind.SubtractExpression)) && Norm(b.Left.ToString()) == Norm(a.Left.ToString()) => a.Left,
                _ => null };
            if (t != null) yield return Norm(t.ToString());
        }
    }
    static bool HasWord(string s, string w) => System.Text.RegularExpressions.Regex.IsMatch(s, @"(?<![\w.])(this\.)?" + System.Text.RegularExpressions.Regex.Escape(w) + @"(?!\w)");
    static string Bound(ExpressionSyntax cond, StatementSyntax body)
    {
        var tests = (cond?.ToString() ?? "") + " " + string.Join(" ", Live(body).OfType<IfStatementSyntax>().Select(i => i.Condition.ToString()))
            + " " + string.Join(" ", Live(body).OfType<ConditionalExpressionSyntax>().Select(i => i.Condition.ToString()));
        if (Stepped(body).Any(s => HasWord(tests, s))) return "counter";
        var all = (cond?.ToString() ?? "") + " " + body.ToString();
        if (all.Contains("ExitReason")) return "exit";
        if (ClockWords.Any(all.Contains)) return "clock";
        return null;
    }

    static void StuckShapes(List<SyntaxTree> trees, string common)
    {
        foreach (var t in trees)
        {
            Rel = Path.GetRelativePath(common, t.FilePath);
            var root = t.GetRoot();
            var helpers = HelperYield[t.FilePath];
            // per type: methods used as delegates, and where each member name is written
            var delegated = new HashSet<string>();
            foreach (var arg in root.DescendantNodes().OfType<ArgumentSyntax>())
            {
                var e = arg.Expression is ObjectCreationExpressionSyntax oc && oc.ArgumentList?.Arguments.Count == 1 ? oc.ArgumentList.Arguments[0].Expression : arg.Expression;
                var nm = e switch { IdentifierNameSyntax i => i.Identifier.Text, MemberAccessExpressionSyntax m => m.Name.Identifier.Text, _ => null };
                if (nm != null) delegated.Add(nm);
            }
            foreach (var asg in root.DescendantNodes().OfType<AssignmentExpressionSyntax>())
                if (asg.IsKind(SyntaxKind.AddAssignmentExpression) && asg.Right is IdentifierNameSyntax ri) delegated.Add(ri.Identifier.Text);
            var writes = new Dictionary<string, List<SyntaxNode>>();
            foreach (var asg in root.DescendantNodes().OfType<AssignmentExpressionSyntax>())
            {
                var k = Last(asg.Left.ToString());
                if (!writes.TryGetValue(k, out var l)) writes[k] = l = new List<SyntaxNode>();
                l.Add(asg);
            }
            bool CallbackWrite(SyntaxNode w)
            {
                if (w.Ancestors().Any(a => a is AnonymousFunctionExpressionSyntax)) return true;
                var md = w.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault(); if (md == null) return false;
                var n = md.Identifier.Text;
                return delegated.Contains(n) || n.StartsWith("On") || n.EndsWith("Callback") || n.EndsWith("CallBack") || n.EndsWith("Handler") || n.EndsWith("Listener");
            }
            bool CleanupClears(string member)
            {
                if (!writes.TryGetValue(member, out var l)) return false;
                foreach (var w in l)
                {
                    if (w.Ancestors().Any(a => a is FinallyClauseSyntax || a is CatchClauseSyntax)) return true;
                    var md = w.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault(); if (md == null) continue;
                    if (SafeRemoveMeth.Any(s => md.Identifier.Text.Contains(s)) || md.Identifier.Text.StartsWith("On")) return true;
                }
                return false;
            }

            foreach (var m in root.DescendantNodes().OfType<BaseMethodDeclarationSyntax>())
            {
                if (m.Body == null) continue;
                var locals = LocalTypes(m);
                string mname = m is MethodDeclarationSyntax mdd ? mdd.Identifier.Text : "";
                foreach (var n in Live(m.Body))
                {
                    if (IsLoop(n, out var cond, out var body))
                    {
                        var invs = Live(body).OfType<InvocationExpressionSyntax>().ToList();
                        bool sleeps = invs.Any(i => SleepNames.Contains(Name(i)));
                        string bound = Bound(cond, body);
                        string cs = cond?.ToString() ?? "true";
                        bool jump = Live(body).Any(x => x is ReturnStatementSyntax || x is ThrowStatementSyntax || (x is BreakStatementSyntax && !x.Ancestors().TakeWhile(a => a != n).Any(a => a is SwitchStatementSyntax || a is WhileStatementSyntax || a is DoStatementSyntax || a is ForStatementSyntax || a is ForEachStatementSyntax)));
                        if (sleeps && bound == null)
                        {
                            var tags = new List<string>();
                            if (cond != null)
                            {
                                var ids = cond.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Select(i => i.Identifier.Text).Distinct().ToList();
                                var oth = ids.Where(i => locals.TryGetValue(i, out var ty) && !IntTypes.Contains(ty) && ty != "bool" && ty != "float").ToList();
                                if (oth.Count > 0) tags.Add("other:" + string.Join(",", oth));
                                // event-only: every identifier of the condition that is a written member is written in callbacks only
                                var fl = ids.Where(i => !locals.ContainsKey(i) && writes.ContainsKey(Last(i))).ToList();
                                if (fl.Count > 0 && fl.All(i => writes[Last(i)].All(CallbackWrite))) tags.Add("event-only");
                            }
                            var allTxt = cs + " " + body;
                            if (GuardWords.Any(allTxt.Contains)) tags.Add("guarded");
                            if (jump) tags.Add("jump");
                            Hit("WAITNOBOUND", n, "[" + string.Join(" ", tags) + "] while (" + Trim(cs) + ")");
                        }
                        bool walk = cs.Contains("MoveNext") || cs.Contains(".Count") || cs.Contains(".Length");
                        var rc = invs.FirstOrDefault(i => RetryCalls.Contains(Name(i)) || Name(i).StartsWith("RouteTo"));
                        if (rc != null && !walk && bound != "counter" && bound != "clock")
                            Hit("RETRYNOCAP", n, "[" + (bound ?? "") + (jump ? " jump" : "") + "] " + Name(rc) + " in while (" + Trim(cs) + ")");
                    }
                    if (n is InvocationExpressionSyntax wi && Name(wi) == "WaitForExitReason" && wi.ArgumentList.Arguments.Count > 0 && wi.ArgumentList.Arguments[0].ToString().Contains("MaxValue"))
                        Hit("WAITEXITNARROW", n, Trim(wi.ArgumentList.ToString()));
                    if (n is ForEachStatementSyntax fe)
                    {
                        string c = Norm(fe.Expression.ToString());
                        foreach (var inv in Live(fe.Statement).OfType<InvocationExpressionSyntax>())
                        {
                            if (!(inv.Expression is MemberAccessExpressionSyntax ma) || !MutNames.Contains(ma.Name.Identifier.Text) || Norm(ma.Expression.ToString()) != c) continue;
                            var st = inv.Ancestors().OfType<StatementSyntax>().First();
                            bool exits = false;
                            for (SyntaxNode s = st; s != null && s != fe; s = s.Parent)
                                if (s.Parent is BlockSyntax bl) { int ix = bl.Statements.IndexOf((StatementSyntax)s); if (bl.Statements.Skip(ix + 1).Any(x => x is ReturnStatementSyntax || x is BreakStatementSyntax || x is ThrowStatementSyntax)) { exits = true; break; } }
                            if (!exits) Hit("FOREACHMUT", inv, c + "." + ma.Name.Identifier.Text + " inside foreach over it");
                        }
                        if (fe.Statement is BlockSyntax fb && fb.Statements.Count > 1 && fb.Statements.Last() is ReturnStatementSyntax
                            && !Live(fb).Any(x => x is ContinueStatementSyntax))
                            Hit("FIRSTRET", fe, "foreach (" + fe.Identifier.Text + " in " + Trim(c) + ") always returns in the first pass");
                    }
                }
                // RUNREPUSH
                var own = m.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.Text;
                if (own != null && (mname == "Run" || mname.Contains("RouteFail") || mname == "RunFromInventory"))
                {
                    foreach (var inv in Live(m.Body).OfType<InvocationExpressionSyntax>())
                    {
                        if (!PushNames.Contains(Name(inv)) || Name(inv) == "Add") continue;
                        var at = inv.ArgumentList.ToString() + inv.Expression;
                        if (!(HasWord(at, "Singleton") && !System.Text.RegularExpressions.Regex.IsMatch(at, @"\w\.Singleton")) && !at.Contains(own + ".Singleton") && !at.Contains("InteractionDefinition")) continue;
                        if (m.Body.ToString().Contains("ExitReason") && Stepped(m.Body).Any()) continue;
                        if (Stepped(m.Body).Any()) continue;
                        Hit("RUNREPUSH", inv, Trim(inv.ToString()));
                    }
                }
                // FLAGSTALE
                var sets = new List<(string f, int pos, bool count)>();
                var yields = Live(m.Body).OfType<InvocationExpressionSyntax>().Where(i => IsYield(i, helpers, out _)).Select(i => i.SpanStart).ToList();
                if (yields.Count == 0) continue;
                var seen = new HashSet<string>();
                foreach (var x in Live(m.Body))
                {
                    if (x is AssignmentExpressionSyntax a && a.IsKind(SyntaxKind.SimpleAssignmentExpression))
                    {
                        string f = Norm(a.Left.ToString());
                        if (locals.ContainsKey(f)) continue;
                        if (a.Right.IsKind(SyntaxKind.TrueLiteralExpression)) sets.Add((f, a.SpanStart, false));
                        else if (a.Right.IsKind(SyntaxKind.FalseLiteralExpression))
                        {
                            var s0 = sets.LastOrDefault(s => s.f == f && !s.count);
                            if (s0.f == null || !yields.Any(y => y > s0.pos && y < a.SpanStart)) continue;
                            if (a.Ancestors().Any(z => z is FinallyClauseSyntax) || CleanupClears(Last(f)) || !seen.Add(f)) continue;
                            Hit("FLAGSTALE", a, f + " = true .. yield .. = false, no finally, no cleanup clear");
                        }
                    }
                    else if (x is PostfixUnaryExpressionSyntax pu && pu.Parent is ExpressionStatementSyntax)
                    {
                        string f = Norm(pu.Operand.ToString());
                        if (locals.ContainsKey(f)) continue;
                        if (pu.IsKind(SyntaxKind.PostIncrementExpression)) sets.Add((f, pu.SpanStart, true));
                        else if (pu.IsKind(SyntaxKind.PostDecrementExpression))
                        {
                            var s0 = sets.LastOrDefault(s => s.f == f && s.count);
                            if (s0.f == null || !yields.Any(y => y > s0.pos && y < pu.SpanStart)) continue;
                            if (pu.Ancestors().Any(z => z is FinallyClauseSyntax) || !seen.Add(f)) continue;
                            Hit("FLAGSTALE", pu, "[count] " + f + "++ .. yield .. --, no finally");
                        }
                    }
                }
            }
        }
    }
    static string Trim(string s) { s = System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " "); return s.Length > 140 ? s.Substring(0, 140) + ".." : s; }
}
