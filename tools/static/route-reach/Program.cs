using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
// route-reach: Roslyn syntax scan for reachuse2. Lists every route call inside an interaction's Run (and the same
// class's helpers it calls) with the route's form and what the caller does when the route answers false.
//
// usage: dotnet run -c Release -- <out.tsv> <root>...      (roots: decompiled assembly dirs)
// Output TSV (keep it outside git: it quotes EA names): class, method, line, call, form, onfail, inloop.
//   form    slot  (RouteToSlot*, RouteToUnusedPart, PlanToSlot): blockeduse's DoRoute rules see it
//           point (RouteToObjectRadius, RouteToPointRadialRange, CarryRouteTo*, RouteNear*, PlanToPoint*): reachuse's
//           other (RouteToContainer, RouteToOpenLand, DoRoute of a route built elsewhere)
//   onfail  fails  `if (!X) return false;` / `if (!X) { ...; return false; }`
//           kept   the result is assigned, compared or passed on (read the caller)
//           ignored the result is dropped (the interaction goes on where the Sim stands)
//   inloop  the call sits in a while/for/do/foreach: a failed route may be tried again (check the exit)
// Second rule, over every method (not only interactions): PREPLAN = a route is planned (`r.PlanTo*` / `r.Plan()`), its
// plan result is tested and a failed plan returns false before the method's `DoRoute(r)`. Such a route never reaches
// SimRoutingComponent.DoRoute with its failed plan, so the DoRoute rules (blockeduse, reachuse, reachuse2) never see it
// (Fridge.RouteToOpen: fridge use, leftovers, serving to the fridge). Rows: PREPLAN, class, method, line, route, file.
// Third rule, over every method: ROOMGOAL (docs/642, reachprop) = a route goal limited to one room (a room list
// argument: `new int[] { x.RoomId }`, a variable named *room*) or to a ring (a literal minimum > 0), with no later goal in
// the same method that drops both (a doorway fallback). A target in a small room behind an open door has no goal in its
// room (furniture covers it) and a ring round it lies behind its walls: the plan fails with no destination. Rows: ROOMGOAL,
// class, method, line, call, limit (room / ring / room+ring), fallback (none / same: another limited goal / any: a later
// unlimited goal), file. Rank with the routefail tally (docs/642).
// Fourth rule (docs/733, reachplay): DANCERING = a method of an IDanceable type (stereo, jukebox, karaoke, speaker, DJ
// booth, instruments ...) whose last goal is a ROOMGOAL ring with no unlimited fallback and whose route goes straight to
// `return x.DoRoute(route)` unchecked: a dance or listen ring in the object's room with nothing after it. Rows: DANCERING,
// class, method, line, call, min, max, callers (the interactions of the same file whose Run calls the method directly or
// through one method of the type), file.
static class P
{
    static readonly string[] SlotNames = { "RouteToSlot", "RouteToSlotList", "RouteToSlotListWithCustomRoute", "RouteToUnusedPart", "PlanToSlot", "RouteToSlotAndCheckInUse" };
    static readonly string[] PointPrefix = { "RouteToObjectRadius", "RouteToObjectRadialRange", "RouteToPointRadialRange", "RouteToPointRadius", "CarryRouteTo",
        "RouteNear", "PlanToPoint", "RouteToPoint", "RouteToFacePoint", "RouteTurnToFace", "RouteToObjectRadiusAndCheckInUse" };
    static readonly string[] OtherNames = { "RouteToContainer", "RouteToOpenLand", "DoRoute", "RouteToFrontOfObject", "RouteToObject", "RouteInsideOrNear", "RouteOutside" };

    static string Form(string n)
    {
        if (SlotNames.Contains(n)) return "slot";
        if (PointPrefix.Any(p => n.StartsWith(p))) return "point";
        if (OtherNames.Any(p => n.StartsWith(p))) return "other";
        return null;
    }

    static string Name(InvocationExpressionSyntax inv) => inv.Expression switch
    {
        MemberAccessExpressionSyntax m => m.Name.Identifier.Text,
        IdentifierNameSyntax i => i.Identifier.Text,
        GenericNameSyntax g => g.Identifier.Text,
        _ => ""
    };

    static string OnFail(InvocationExpressionSyntax inv)
    {
        SyntaxNode up = inv.Parent;
        while (up is ParenthesizedExpressionSyntax) up = up.Parent;
        if (up is ExpressionStatementSyntax) return "ignored";
        if (up is PrefixUnaryExpressionSyntax pu && pu.IsKind(SyntaxKind.LogicalNotExpression))
        {
            SyntaxNode c = pu.Parent;
            while (c is ParenthesizedExpressionSyntax || c is BinaryExpressionSyntax) c = c.Parent;
            if (c is IfStatementSyntax ifs)
            {
                var body = ifs.Statement;
                var ret = body is BlockSyntax b ? b.Statements.LastOrDefault() as ReturnStatementSyntax : body as ReturnStatementSyntax;
                if (ret != null && ret.Expression is LiteralExpressionSyntax l && l.IsKind(SyntaxKind.FalseLiteralExpression)) return "fails";
            }
        }
        return "kept";
    }

    static bool InLoop(SyntaxNode n, SyntaxNode stop) =>
        n.Ancestors().TakeWhile(a => a != stop).Any(a => a is WhileStatementSyntax || a is ForStatementSyntax || a is DoStatementSyntax || a is ForEachStatementSyntax);

    static bool IsInteraction(ClassDeclarationSyntax c) =>
        c.BaseList != null && c.BaseList.Types.Any(t => t.Type.ToString().Contains("Interaction"));

    // (line of the test, route variable) for each route of m that is planned, tested and left with return false before DoRoute(route)
    static IEnumerable<(int, string)> PrePlan(MethodDeclarationSyntax m)
    {
        if (m.Body == null) yield break;
        var invs = m.Body.DescendantNodes().OfType<InvocationExpressionSyntax>().ToList();
        var planned = new HashSet<string>();
        foreach (var inv in invs)
            if (inv.Expression is MemberAccessExpressionSyntax ma && ma.Expression is IdentifierNameSyntax id
                && (ma.Name.Identifier.Text.StartsWith("PlanTo") || ma.Name.Identifier.Text == "Plan")) planned.Add(id.Identifier.Text);
        foreach (string r in planned)
        {
            var doRoute = invs.FirstOrDefault(i => Name(i) == "DoRoute" && i.ArgumentList.Arguments.Count == 1 && i.ArgumentList.Arguments[0].Expression.ToString() == r);
            if (doRoute == null) continue;
            foreach (var ifs in m.Body.DescendantNodes().OfType<IfStatementSyntax>())
            {
                if (ifs.SpanStart >= doRoute.SpanStart) continue;
                string cond = ifs.Condition.ToString();
                // the plan's answer: r.PlanResult, r.PlanTo*(..) itself, or a local assigned from either
                var vars = m.Body.DescendantNodes().OfType<VariableDeclaratorSyntax>()
                    .Where(v => v.Initializer != null && v.Initializer.Value.ToString().StartsWith(r + ".Plan")).Select(v => v.Identifier.Text).ToList();
                bool tested = cond.Contains("!") && cond.Contains(".Succeeded()")
                    && (cond.Contains(r + ".PlanResult") || cond.Contains(r + ".PlanTo") || cond.Contains(r + ".Plan(") || vars.Any(v => cond.Contains(v + ".Succeeded()")));
                if (!tested) continue;
                var body = ifs.Statement;
                var ret = body is BlockSyntax b ? b.Statements.LastOrDefault() as ReturnStatementSyntax : body as ReturnStatementSyntax;
                if (ret != null && ret.Expression is LiteralExpressionSyntax l && l.IsKind(SyntaxKind.FalseLiteralExpression))
                    yield return (ifs.GetLocation().GetLineSpan().StartLinePosition.Line + 1, r);
            }
        }
    }

    static readonly string[] GoalCalls = { "PlanToPointRadialRange", "RouteToPointRadialRange", "RouteToObjectRadialRange", "RouteToObjectRadius",
        "RouteToPointRadius", "RouteToDynamicObjectRadius", "PlanToPoint", "RouteToPoint", "PlanToObjectRadialRange", "RadialRangeDestination" };

    static bool RoomArg(ArgumentSyntax a)
    {
        string t = a.Expression.ToString();
        if (a.Expression is ArrayCreationExpressionSyntax || a.Expression is ImplicitArrayCreationExpressionSyntax) return t.Contains("int");
        return a.Expression is IdentifierNameSyntax id && id.Identifier.Text.IndexOf("room", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    static bool RingArg(InvocationExpressionSyntax inv, string n)
    {
        if (!n.Contains("RadialRange")) return false;
        var args = inv.ArgumentList.Arguments;
        int i = n.StartsWith("PlanTo") || n == "RadialRangeDestination" ? 1 : 2;  // (point, min, max..) / (sim/route?, point, min, max..)
        for (int k = 1; k <= 2 && k < args.Count; k++)
            if (args[k].Expression is LiteralExpressionSyntax l && float.TryParse(l.Token.ValueText, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v)) return v > 0f && k <= i;
            else if (args[k].Expression is MemberAccessExpressionSyntax ma && ma.Name.Identifier.Text.IndexOf("min", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    static IEnumerable<(int, string, string, string)> RoomGoal(MethodDeclarationSyntax m)
    {
        if (m.Body == null) yield break;
        var goals = m.Body.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Select(i => (inv: i, n: Name(i))).Where(x => GoalCalls.Contains(x.n)).ToList();
        foreach (var g in goals)
        {
            bool room = g.inv.ArgumentList.Arguments.Any(RoomArg), ring = RingArg(g.inv, g.n);
            if (!room && !ring) continue;
            string fb = "none";
            foreach (var later in goals.Where(x => x.inv.SpanStart > g.inv.SpanStart))
            {
                bool lr = later.inv.ArgumentList.Arguments.Any(RoomArg), lg = RingArg(later.inv, later.n);
                if (!lr && !lg) { fb = "any"; break; }
                fb = "same";
            }
            yield return (g.inv.GetLocation().GetLineSpan().StartLinePosition.Line + 1, g.n, room && ring ? "room+ring" : room ? "room" : "ring", fb);
        }
    }

    // (line, call, min, max) of m's room-limited ring whose route is handed to an unchecked `return x.DoRoute(r)`, none after it
    static IEnumerable<(int, string, string, string)> DanceRing(MethodDeclarationSyntax m)
    {
        if (m.Body == null) yield break;
        var last = RoomGoal(m).Where(h => h.Item4 == "none" && h.Item3 != "ring").ToList();
        if (last.Count == 0) yield break;
        var ret = m.Body.Statements.LastOrDefault() as ReturnStatementSyntax;
        if (ret == null || !(ret.Expression is InvocationExpressionSyntax ri) || Name(ri) != "DoRoute") yield break;
        foreach (var h in last)
        {
            var inv = m.Body.DescendantNodes().OfType<InvocationExpressionSyntax>().First(i => i.GetLocation().GetLineSpan().StartLinePosition.Line + 1 == h.Item1 && Name(i) == h.Item2);
            var a = inv.ArgumentList.Arguments;
            yield return (h.Item1, h.Item2, a.Count > 2 ? a[1].Expression.ToString() : "?", a.Count > 2 ? a[2].Expression.ToString() : "?");
        }
    }

    static bool IsDanceable(TypeDeclarationSyntax t) =>
        t.BaseList != null && t.BaseList.Types.Any(b => b.Type.ToString().EndsWith("IDanceable"));

    // The interactions of the file whose Run calls method (directly, or through one method of owner that calls it).
    static string Callers(SyntaxNode root, TypeDeclarationSyntax owner, string method)
    {
        var via = new HashSet<string> { method };
        foreach (var m in owner.Members.OfType<MethodDeclarationSyntax>())
            if (m.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(i => Name(i) == method)) via.Add(m.Identifier.Text);
        var hits = root.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Where(c => c.Members.OfType<MethodDeclarationSyntax>().Any(m => m.Identifier.Text == "Run" && m.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(i => via.Contains(Name(i)))))
            .Select(c => string.Join("+", c.AncestorsAndSelf().OfType<BaseTypeDeclarationSyntax>().Reverse().Select(x => x.Identifier.Text)));
        return string.Join(",", hits.Distinct());
    }

    static int Main(string[] args)
    {
        if (args.Length < 2) { Console.Error.WriteLine("usage: route-reach <out.tsv> <root>..."); return 2; }
        var rows = new List<string>();
        int files = 0, errs = 0;
        foreach (var root in args.Skip(1))
            foreach (var f in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                files++;
                var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(f));
                if (tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error)) errs++;
                foreach (var m in tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>())
                    foreach (var hit in PrePlan(m))
                        rows.Add(string.Join("\t", "PREPLAN", string.Join("+", m.Ancestors().OfType<BaseTypeDeclarationSyntax>().Reverse().Select(x => x.Identifier.Text)),
                            m.Identifier.Text, hit.Item1, hit.Item2, Path.GetFileName(f)));
                foreach (var m in tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>())
                    foreach (var hit in RoomGoal(m))
                        rows.Add(string.Join("\t", "ROOMGOAL", string.Join("+", m.Ancestors().OfType<BaseTypeDeclarationSyntax>().Reverse().Select(x => x.Identifier.Text)),
                            m.Identifier.Text, hit.Item1, hit.Item2, hit.Item3, hit.Item4, Path.GetFileName(f)));
                foreach (var t in tree.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>().Where(IsDanceable))
                    foreach (var m in t.Members.OfType<MethodDeclarationSyntax>())
                        foreach (var hit in DanceRing(m))
                            rows.Add(string.Join("\t", "DANCERING", t.Identifier.Text, m.Identifier.Text, hit.Item1, hit.Item2, hit.Item3, hit.Item4,
                                Callers(tree.GetRoot(), t, m.Identifier.Text), Path.GetFileName(f)));
                foreach (var cls in tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().Where(IsInteraction))
                {
                    string owner = string.Join("+", cls.AncestorsAndSelf().OfType<BaseTypeDeclarationSyntax>().Reverse().Select(x => x.Identifier.Text));
                    var methods = cls.Members.OfType<MethodDeclarationSyntax>().ToList();
                    var run = methods.FirstOrDefault(m => m.Identifier.Text == "Run");
                    if (run == null) continue;
                    // Run and the helpers of this class it calls (one level)
                    var called = new HashSet<string>(run.DescendantNodes().OfType<InvocationExpressionSyntax>().Select(Name));
                    foreach (var m in methods.Where(m => m == run || called.Contains(m.Identifier.Text)))
                        foreach (var inv in m.DescendantNodes().OfType<InvocationExpressionSyntax>())
                        {
                            string n = Name(inv), form = Form(n);
                            if (form == null) continue;
                            int line = inv.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                            rows.Add(string.Join("\t", owner, m.Identifier.Text, line, n, form, OnFail(inv), InLoop(inv, m) ? "loop" : "", Path.GetFileName(f)));
                        }
                }
            }
        File.WriteAllLines(args[0], rows);
        Console.Error.WriteLine($"route-reach: files {files}, with parse errors {errs}, route calls in interactions {rows.Count}");
        return 0;
    }
}
