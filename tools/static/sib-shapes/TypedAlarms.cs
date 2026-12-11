using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

// Typed pass of the docs/986 alarm / handler rules (docs/907). One semantic compilation of the whole decompile, with the
// game's own mscorlib / System / System.Xml as references, so every AddAlarm, callback and field resolves to a symbol.
//
// usage: dotnet run -c Release -- --typed <out.tsv> <decompiled-root> <game-assemblies-dir>
//
// Facts per acquisition `F = <alarm | broadcaster | effect>`:
//   owner    who AlarmManager files the alarm under: `this` (GameObject wrapper with no receiver, or `this` passed),
//            `recv:<Type>` (GameObject wrapper called on another object, e.g. Actor), `null` (global, never purged),
//            `arg:<Type>` (AlarmManager call with another owner).  A `this` owner on a GameObject type is purged by
//            GameObject.Dispose (AlarmManager.OnDispose), so it cannot fire on that object once destroyed.
//   repeat   AddAlarmRepeating / AddAlarmDay (stays live until removed) vs one-shot.
//   twice    whether the assigning method can run again while the old handle is still live:
//              ctor     constructor / static constructor (field starts empty)
//              self     the method is reached only from the one-shot callback of an alarm stored in F (the old one fired)
//              inter    an interaction's method, no loop around it and no other method arming F (one run per instance)
//              once     OnStartup / OnCreation / OnLoad family (once per object), no other method arming F
//              else     `may` (tags loop / multi / never as the syntax rule)
//   effect   what the callback (3 call levels, whole program) does: `ends` (AddExitReason / Cancel* / Exit on a Sim's
//            interaction), `push` (queues an interaction), `destroy` (Destroy / Dispose / FadeOut on an object),
//            `inst` (callback is an instance method of the field's type: runs on that object even after it ended).
// ALARMNOTEARDOWN typed: drop the hit when the owner is `this` on a GameObject type (purged at Dispose) or when any
// teardown reaches (3 levels, whole program) a method that removes F.  ALARMDISCARD typed: owner + callback facts.
// Output columns: rule, file, line, type.method, verdict (drop:<why> | keep), score, detail.
static partial class P
{
    static readonly HashSet<string> OnceNames = new() { "OnStartup", "OnCreation", "OnLoad", "OnPreLoad", "OnPostLoad", "OnWorldLoadFinished",
        "OnLoadFixup", "PostLoadFixup", "OnLoadFinished", "Init", "Initialize", "OnSimInstantiated", "PostLoad", "PersistPostLoad", "PostWorldInit",
        "Startup", "OnPostWorldInit", "OnWorldLoadFinishedHandler" };
    static bool OnceLike(IMethodSymbol m) => m.MethodKind is MethodKind.Constructor or MethodKind.StaticConstructor || OnceNames.Contains(m.Name);
    static readonly HashSet<string> EndNames = new() { "AddExitReason", "CancelInteraction", "CancelAllInteractions", "CancelAllInteractionsExceptAdult",
        "CancelInteractionByAutonomy", "Exit", "ResetSim", "SetObjectToReset", "Cancel" };
    static readonly HashSet<string> PushNames2 = new() { "PushSimInteraction", "AddNext", "AddNextInteraction", "InsertInteraction", "PushInteraction", "TryPushAsContinuation", "PushAsContinuation" };
    static readonly HashSet<string> DestroyNames = new() { "Destroy", "FadeOut", "DestroyObject", "Dispose" };

    static Compilation Comp;
    static readonly Dictionary<IMethodSymbol, List<(IMethodSymbol caller, SyntaxNode site, bool deleg)>> Callers = new(SymbolEqualityComparer.Default);
    static readonly Dictionary<IMethodSymbol, HashSet<IMethodSymbol>> Callees = new(SymbolEqualityComparer.Default);
    static readonly Dictionary<IMethodSymbol, HashSet<string>> Effects = new(SymbolEqualityComparer.Default);
    static readonly Dictionary<IMethodSymbol, HashSet<IFieldSymbol>> Removes = new(SymbolEqualityComparer.Default);   // RemoveAlarm(F) / F.Dispose / F.Stop / F = null

    static bool Derives(ITypeSymbol t, string full)
    {
        for (var b = t; b != null; b = b.BaseType) if (b.ToDisplayString() == full) return true;
        return false;
    }
    static IMethodSymbol Def(IMethodSymbol m) => (m.ReducedFrom ?? m).OriginalDefinition;
    static IMethodSymbol Encl(SemanticModel sm, SyntaxNode n)
    {
        var d = n.AncestorsAndSelf().FirstOrDefault(x => x is BaseMethodDeclarationSyntax || x is AccessorDeclarationSyntax);
        return d == null ? null : sm.GetDeclaredSymbol(d) as IMethodSymbol;
    }

    static int Typed(string[] a)
    {
        string outp = a[1], root = a[2], asm = a[3];
        var files = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains("/obj/") && !f.Contains("/bin/")).ToList();
        var trees = files.AsParallel().Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f), path: f)).ToList();
        var refs = new[] { "mscorlib.dll", "System.dll", "System.Xml.dll" }.Select(d => MetadataReference.CreateFromFile(Path.Combine(asm, d)));
        Comp = CSharpCompilation.Create("all", trees, refs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true,
            metadataImportOptions: MetadataImportOptions.All));
        var models = trees.AsParallel().Select(t => (t, sm: Comp.GetSemanticModel(t, true))).ToList();
        Console.Error.WriteLine($"typed: {trees.Count} files in one compilation");

        // pass 1: whole-program call graph, delegate references, per-method effects and releases
        int unresolved = 0, resolved = 0;
        foreach (var (t, sm) in models)
            foreach (var n in t.GetRoot().DescendantNodes())
            {
                if (n is InvocationExpressionSyntax inv)
                {
                    var caller = Encl(sm, inv); if (caller == null) continue;
                    if (sm.GetSymbolInfo(inv).Symbol is not IMethodSymbol callee) { unresolved++; continue; }
                    resolved++;
                    callee = Def(callee);
                    AddEdge(caller, callee, inv, false);
                    var nm = callee.Name;
                    var eff = Get(Effects, caller);
                    if (EndNames.Contains(nm) && (callee.ContainingType.Name.Contains("Interaction") || callee.ContainingType.Name == "Sim" || nm == "AddExitReason")) eff.Add("ends");
                    if (PushNames2.Contains(nm)) eff.Add("push");
                    if (DestroyNames.Contains(nm) && Derives(callee.ContainingType, "Sims3.Gameplay.Abstracts.GameObject")) eff.Add("destroy");
                    // releases of a field
                    if (nm is "RemoveAlarm" or "Dispose" or "Stop" or "StopEffect" or "EndBroadcast" || nm.StartsWith("Stop") || nm.StartsWith("Remove") || nm.StartsWith("Kill"))
                    {
                        foreach (var arg in inv.ArgumentList.Arguments)
                            if (sm.GetSymbolInfo(arg.Expression).Symbol is IFieldSymbol af) Get(Removes, caller).Add(af.OriginalDefinition);
                        if (inv.Expression is MemberAccessExpressionSyntax ma && sm.GetSymbolInfo(ma.Expression).Symbol is IFieldSymbol rf) Get(Removes, caller).Add(rf.OriginalDefinition);
                    }
                }
                else if (n is AssignmentExpressionSyntax asg && (asg.Right.IsKind(SyntaxKind.NullLiteralExpression) || asg.Right.ToString().Contains("kInvalidHandle")))
                {
                    var caller = Encl(sm, asg);
                    if (caller != null && sm.GetSymbolInfo(asg.Left).Symbol is IFieldSymbol nf) Get(Removes, caller).Add(nf.OriginalDefinition);
                }
                else if (n is IdentifierNameSyntax or MemberAccessExpressionSyntax && n.Parent is not InvocationExpressionSyntax && !(n is IdentifierNameSyntax && n.Parent is MemberAccessExpressionSyntax pm && pm.Name == n))
                {
                    // method group used as a delegate
                    if (n.Parent is MemberAccessExpressionSyntax pma && pma.Expression == n) continue;
                    var si = sm.GetSymbolInfo((ExpressionSyntax)n);
                    var ms = si.Symbol as IMethodSymbol ?? si.CandidateSymbols.OfType<IMethodSymbol>().FirstOrDefault();
                    if (ms == null || ms.MethodKind != MethodKind.Ordinary) continue;
                    var caller = Encl(sm, n); if (caller == null) continue;
                    AddEdge(caller, Def(ms), n, true);
                }
            }
        Console.Error.WriteLine($"typed: invocations resolved {resolved}, unresolved {unresolved} ({100.0 * resolved / Math.Max(1, resolved + unresolved):F1}% resolved)");

        // pass 2: the acquisitions and the three rules
        var outRows = new List<string>();
        var stats = new Dictionary<string, int>();
        void Row(string rule, SyntaxNode n, string verdict, int score, string detail)
        {
            outRows.Add(string.Join("\t", rule, Path.GetRelativePath(root, n.SyntaxTree.FilePath), Line(n), Owner(n), verdict, score, detail.Replace('\t', ' ')));
            var k = rule + " " + (verdict.StartsWith("drop") ? verdict : "keep");
            stats[k] = stats.GetValueOrDefault(k) + 1;
        }
        var acq = new List<Acq>();
        foreach (var (t, sm) in models)
            foreach (var asg in t.GetRoot().DescendantNodes().OfType<AssignmentExpressionSyntax>())
            {
                var right = asg.Right is CastExpressionSyntax c ? c.Expression : asg.Right;
                var kind = AcquireKind(right); if (kind == null) continue;
                if (sm.GetSymbolInfo(asg.Left).Symbol is not IFieldSymbol f) continue;   // locals and properties: not a stored handle
                var m = Encl(sm, asg); if (m == null) continue;
                var x = new Acq { Asg = asg, Sm = sm, F = f.OriginalDefinition, M = m, Kind = kind };
                if (kind == "alarm" && sm.GetOperation(right) is IInvocationOperation io) AlarmFacts(x, io);
                acq.Add(x);
            }
        var byField = new Dictionary<IFieldSymbol, List<Acq>>(SymbolEqualityComparer.Default);
        foreach (var x in acq) { if (!byField.TryGetValue(x.F, out var l)) byField[x.F] = l = new(); l.Add(x); }

        foreach (var x in acq)
        {
            var body = x.Asg.AncestorsAndSelf().FirstOrDefault(n => n is BaseMethodDeclarationSyntax || n is AccessorDeclarationSyntax);
            var bodyNode = (SyntaxNode)(body as BaseMethodDeclarationSyntax)?.Body ?? (body as AccessorDeclarationSyntax)?.Body ?? body;
            if (bodyNode == null) continue;
            var fName = x.F.Name;
            // the syntax rule's own gate (release / test of F before the assignment, or a guarding if)
            var before = Live(bodyNode).Where(n => n.SpanStart < x.Asg.SpanStart && !x.Asg.Span.Contains(n.Span));
            if (before.Any(n => Touches(n, fName) || Touches(n, Norm(x.Asg.Left.ToString())))) continue;
            if (x.Asg.Ancestors().TakeWhile(n => n != bodyNode).OfType<IfStatementSyntax>().Any(i => i.Condition.DescendantNodesAndSelf().Any(n => Touches(n, fName)))) continue;
            // typed gate: a helper called before the assignment releases F (RemoveAlarms(), StopEffects(), ...)
            if (before.OfType<InvocationExpressionSyntax>().Any(i => x.Sm.GetSymbolInfo(i).Symbol is IMethodSymbol hm && ReachRemoves(Def(hm), x.F, 2)))
            { Row("HANDLEREARM", x.Asg, "drop:released", 0, $"{x.Kind} {fName} released by a helper before"); continue; }
            bool multi = byField[x.F].Any(o => !SymbolEqualityComparer.Default.Equals(o.M, x.M));
            // a loop re-arms the same field only when the next iteration can reach the assignment again (no break / return
            // right after it) and the field is this object's or static (not a field of the loop's own element)
            bool loop = (InLoop(x.Asg, bodyNode) && !JumpsAfter(x.Asg) && !OnLoopElement(x.Asg, x.Sm)) || CalledInLoop(x.M);
            bool never = !Removes.Any(kv => kv.Value.Contains(x.F));
            string twice;
            if (x.M.MethodKind is MethodKind.Constructor or MethodKind.StaticConstructor && !multi) twice = "ctor";
            else if (!loop && SelfOnly(x.M, x.F, byField[x.F], new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default), 0)) twice = "self";
            else if (!loop && !multi && Derives(x.M.ContainingType, "Sims3.Gameplay.Interactions.InteractionInstance") && !x.F.IsStatic) twice = "inter";
            else if (!loop && byField[x.F].All(o => OnceLike(o.M))) twice = "once";   // lifecycle entries run once per object / world (ctor or load, not both)
            else twice = "may";
            var tags = new List<string>(); if (loop) tags.Add("loop");
            // the callback of a repeating alarm kept in F overwrites F: the repeating alarm can no longer be removed
            bool selfRepeat = byField[x.F].Any(o => o.Repeat && o.Callback != null && (SymbolEqualityComparer.Default.Equals(o.Callback, x.M)
                || (Callees.TryGetValue(o.Callback, out var oc) && oc.Contains(x.M))) && !ReachRemoves(o.Callback, x.F, 1));
            if (selfRepeat) { tags.Add("selfrepeat"); if (twice != "may") twice = "may"; } if (multi) tags.Add("multi"); if (never) tags.Add("never");
            var eff = x.Callback == null ? new HashSet<string>() : Reach(x.Callback, 3);
            bool goPurged = x.Owner == "this" && Derives(x.M.ContainingType, "Sims3.Gameplay.Abstracts.GameObject");
            if (x.Callback != null && !x.Callback.IsStatic && SymbolEqualityComparer.Default.Equals(x.Callback.ContainingType.OriginalDefinition, x.F.ContainingType) && !goPurged) eff.Add("inst");
            int score = (twice == "may" ? 4 : 0) + (loop ? 3 : 0) + (selfRepeat ? 5 : 0) + (never ? 2 : 0) + (x.Repeat ? 2 : 0) + (eff.Contains("ends") ? 4 : 0) + (eff.Contains("destroy") ? 3 : 0)
                + (eff.Contains("push") ? 2 : 0) + (eff.Contains("inst") ? 2 : 0) + (x.Owner == "null" ? 1 : 0);
            var verdict = twice == "may" ? "keep" : "drop:" + twice;
            var detail = $"{x.Kind} {fName} owner={x.Owner ?? "-"} {(x.Repeat ? "repeat" : "oneshot")} cb={x.Callback?.ContainingType.Name}.{x.Callback?.Name} eff={string.Join(",", eff)} [{string.Join(",", tags)}]";
            Row("HANDLEREARM", x.Asg, verdict, score, detail);
        }

        // ALARMNOTEARDOWN typed
        foreach (var g in byField.Where(kv => kv.Value.Any(v => v.Kind == "alarm")))
        {
            var f = g.Key; var type = f.ContainingType;
            var teardown = type.GetMembers().OfType<IMethodSymbol>().Concat(Bases(type).SelectMany(b => b.GetMembers().OfType<IMethodSymbol>()))
                .Where(m => IsTeardown(m.Name)).ToList();
            if (teardown.Count == 0) continue;
            var first = g.Value.First(v => v.Kind == "alarm");
            // syntax-rule gate: an owner other than `this`
            string verdict;
            bool goType = Derives(type, "Sims3.Gameplay.Abstracts.GameObject");
            if (g.Value.Where(v => v.Kind == "alarm").All(v => v.Owner == "this") && goType) verdict = "drop:purged";   // GameObject.Dispose purges own alarms
            else if (teardown.Any(m => ReachRemoves(Def(m), f, 3))) verdict = "drop:removed";
            else if (g.Value.Where(v => v.Kind == "alarm").All(v => v.Callback != null && !v.Repeat && SelfClears(v.Callback, f))) verdict = "drop:oneshot-self";
            else verdict = "keep";
            var eff = first.Callback == null ? new HashSet<string>() : Reach(first.Callback, 3);
            bool inst = first.Callback != null && !first.Callback.IsStatic && SymbolEqualityComparer.Default.Equals(first.Callback.ContainingType.OriginalDefinition, type);
            if (inst) eff.Add("inst");
            bool interaction = Derives(type, "Sims3.Gameplay.Interactions.InteractionInstance");
            int score = (eff.Contains("ends") ? 4 : 0) + (eff.Contains("destroy") ? 3 : 0) + (eff.Contains("push") ? 2 : 0) + (inst ? 2 : 0) + (first.Repeat ? 2 : 0) + (interaction ? 2 : 0);
            Row("ALARMNOTEARDOWN", first.Asg, verdict, score, $"{f.Name} owner={first.Owner} {(first.Repeat ? "repeat" : "oneshot")} cb={first.Callback?.Name} eff={string.Join(",", eff)} type={(interaction ? "interaction" : goType ? "gameobject" : "other")} teardown={string.Join(",", teardown.Select(m => m.Name).Distinct().Take(4))}");
        }

        // ALARMDISCARD typed (the syntax rule's sites, with owner and callback facts)
        foreach (var (t, sm) in models)
            foreach (var type in t.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>())
            {
                if (sm.GetDeclaredSymbol(type) is not INamedTypeSymbol ts) continue;
                var hf = ts.GetMembers().OfType<IFieldSymbol>().Where(f => f.Type.Name == "AlarmHandle").ToList();
                var removedNeverSet = hf.Where(f => !byField.ContainsKey(f) && Removes.Any(kv => SymbolEqualityComparer.Default.Equals(kv.Key.ContainingType, ts) && kv.Value.Contains(f))).ToList();
                if (removedNeverSet.Count == 0) continue;
                foreach (var inv in type.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(i => AlarmAdd.Contains(Name(i)) && i.Parent is ExpressionStatementSyntax
                             && i.Ancestors().OfType<TypeDeclarationSyntax>().First() == type))
                {
                    if (sm.GetOperation(inv) is not IInvocationOperation io) continue;
                    var x = new Acq { Sm = sm }; AlarmFacts(x, io);
                    var eff = x.Callback == null ? new HashSet<string>() : Reach(x.Callback, 3);
                    bool purged = x.Owner == "this" && Derives(ts, "Sims3.Gameplay.Abstracts.GameObject");
                    // a callback named like a removed field's alarm is the one EA meant to keep
                    var verdict = purged && !eff.Contains("ends") ? "drop:purged" : "keep";
                    int score = (eff.Contains("ends") ? 4 : 0) + (eff.Contains("destroy") ? 3 : 0) + (eff.Contains("push") ? 2 : 0) + (x.Repeat ? 2 : 0) + (purged ? 0 : 2);
                    Row("ALARMDISCARD", inv, verdict, score, $"owner={x.Owner} {(x.Repeat ? "repeat" : "oneshot")} cb={x.Callback?.Name} eff={string.Join(",", eff)} unset={string.Join(",", removedNeverSet.Select(f => f.Name))}");
                }
            }

        // WRONGMANAGER: a field armed through the GameObject wrapper on a non-Sim object (the lot's manager when the
        // object is on a lot) and removed with AlarmManager.Global.RemoveAlarm (or armed on Global and removed through
        // the GameObject wrapper): the remove looks in the wrong manager and the alarm keeps running (BeekeepingBox).
        foreach (var (t, sm) in models)
            foreach (var inv in t.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (Name(inv) != "RemoveAlarm" || inv.ArgumentList.Arguments.Count != 1) continue;
                if (sm.GetSymbolInfo(inv.ArgumentList.Arguments[0].Expression).Symbol is not IFieldSymbol rf || !byField.TryGetValue(rf.OriginalDefinition, out var arms)) continue;
                if (sm.GetSymbolInfo(inv).Symbol is not IMethodSymbol rm) continue;
                bool removeGlobal = rm.ContainingType.Name == "AlarmManager" && inv.Expression is MemberAccessExpressionSyntax rma && rma.Expression.ToString().EndsWith("Global");
                bool removeWrapper = Derives(rm.ContainingType, "Sims3.Gameplay.Abstracts.GameObject");
                if (!removeGlobal && !removeWrapper) continue;
                var nonSimWrapperArms = arms.Where(a => a.Kind == "alarm" && a.Wrapper && (a.Owner == "this" ? !Derives(a.F.ContainingType, "Sims3.Gameplay.Actors.Sim") && Derives(a.F.ContainingType, "Sims3.Gameplay.Abstracts.GameObject")
                    : a.Owner.StartsWith("recv:") && a.Owner != "recv:Sim")).ToList();
                var globalArms = arms.Where(a => a.Kind == "alarm" && !a.Wrapper && a.Asg.Right.ToString().Contains("AlarmManager.Global.")).ToList();
                if (removeGlobal && nonSimWrapperArms.Count > 0)
                    Row("WRONGMANAGER", inv, "keep", 8, $"{rf.Name} armed through the GameObject wrapper on a non-Sim ({nonSimWrapperArms.Count} sites, first {Path.GetFileName(nonSimWrapperArms[0].Asg.SyntaxTree.FilePath)}:{Line(nonSimWrapperArms[0].Asg)}), removed on AlarmManager.Global");
                else if (removeWrapper && globalArms.Count > 0 && arms.All(a => a.Kind != "alarm" || a.Asg.Right.ToString().Contains("AlarmManager.Global.")) && !Derives(rf.ContainingType, "Sims3.Gameplay.Actors.Sim"))
                {
                    // the wrapper uses Global only for a Sim or an object with no lot: a removal from a Sim receiver is right
                    var recvType = inv.Expression is MemberAccessExpressionSyntax wm ? sm.GetTypeInfo(wm.Expression).Type : rm.ContainingType;
                    if (recvType != null && Derives(recvType, "Sims3.Gameplay.Actors.Sim")) continue;
                    Row("WRONGMANAGER", inv, "keep", 6, $"{rf.Name} armed on AlarmManager.Global, removed through the GameObject wrapper of {recvType?.Name} (lot manager when on a lot)");
                }
            }

        File.WriteAllLines(outp, outRows.OrderBy(r => r.Split('\t')[0]).ThenByDescending(r => r.Split('\t')[4] == "keep").ThenByDescending(r => int.Parse(r.Split('\t')[5])));
        foreach (var kv in stats.OrderBy(k => k.Key)) Console.Error.WriteLine($"{kv.Key}: {kv.Value}");
        return 0;
    }

    class Acq { public AssignmentExpressionSyntax Asg; public SemanticModel Sm; public IFieldSymbol F; public IMethodSymbol M; public string Kind, Owner; public bool Repeat, Wrapper; public IMethodSymbol Callback; }

    static bool JumpsAfter(AssignmentExpressionSyntax a)
    {
        var st = a.Ancestors().OfType<StatementSyntax>().FirstOrDefault();
        if (st?.Parent is not BlockSyntax b) return false;
        return b.Statements.SkipWhile(x => x != st).Skip(1).Any(x => x is BreakStatementSyntax or ReturnStatementSyntax);
    }
    static bool OnLoopElement(AssignmentExpressionSyntax a, SemanticModel sm)
    {
        if (a.Left is not MemberAccessExpressionSyntax ma || ma.Expression is ThisExpressionSyntax) return false;
        var loop = a.Ancestors().FirstOrDefault(n => n is ForStatementSyntax or ForEachStatementSyntax or WhileStatementSyntax or DoStatementSyntax);
        var sym = sm.GetSymbolInfo(ma.Expression).Symbol;
        if (loop == null || sym is not ILocalSymbol) return false;
        return sym.DeclaringSyntaxReferences.Any(r => loop.Span.Contains(r.Span));
    }
    static IEnumerable<INamedTypeSymbol> Bases(INamedTypeSymbol t) { for (var b = t.BaseType; b != null; b = b.BaseType) yield return b.OriginalDefinition; }
    static HashSet<T> Get<K, T>(Dictionary<K, HashSet<T>> d, K k) { if (!d.TryGetValue(k, out var s)) d[k] = s = new HashSet<T>(); return s; }
    static void AddEdge(IMethodSymbol caller, IMethodSymbol callee, SyntaxNode site, bool deleg)
    {
        caller = caller.OriginalDefinition;
        if (!Callers.TryGetValue(callee, out var l)) Callers[callee] = l = new();
        l.Add((caller, site, deleg));
        if (!Callees.TryGetValue(caller, out var s)) Callees[caller] = s = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        s.Add(callee);
        // virtual dispatch: a call to a base method may land in any override (resolved when asked, see CallersOf)
    }
    static IEnumerable<(IMethodSymbol caller, SyntaxNode site, bool deleg)> CallersOf(IMethodSymbol m)
    {
        for (var o = m; o != null; o = o.OverriddenMethod?.OriginalDefinition)
            if (Callers.TryGetValue(o, out var l)) foreach (var c in l) yield return c;
    }
    // a loop around a call on the same instance (no receiver, this, base) or of a static method; a loop over other
    // objects calls each one once
    static bool CalledInLoop(IMethodSymbol m) => CallersOf(m).Any(c => !c.deleg
        && (m.IsStatic || c.site is not InvocationExpressionSyntax ci || ci.Expression is IdentifierNameSyntax or GenericNameSyntax
            || ci.Expression is MemberAccessExpressionSyntax cm && cm.Expression is ThisExpressionSyntax or BaseExpressionSyntax)
        && c.site.Ancestors().TakeWhile(a => a is not BaseMethodDeclarationSyntax).Any(a => a is ForStatementSyntax or ForEachStatementSyntax or WhileStatementSyntax or DoStatementSyntax));

    static void AlarmFacts(Acq x, IInvocationOperation io)
    {
        var m = io.TargetMethod; var ct = m.ContainingType.ToDisplayString();
        x.Repeat = !m.Name.Contains("NonRepeating") && (m.Name.Contains("Repeating") || m.Name.StartsWith("AddAlarmDay"));
        IOperation ownerOp = null;
        if (ct.EndsWith("AlarmManager")) ownerOp = io.Arguments.FirstOrDefault(a => a.Parameter?.Name == "objectRef")?.Value;
        else if (Derives(m.ContainingType, "Sims3.Gameplay.Abstracts.GameObject")) { ownerOp = io.Instance; x.Wrapper = true; }
        else x.Owner = "wrap:" + m.ContainingType.Name;
        if (x.Owner == null)
        {
            while (ownerOp is IConversionOperation cv) ownerOp = cv.Operand;
            x.Owner = ownerOp switch {
                null => "?",
                IInstanceReferenceOperation => "this",
                ILiteralOperation l when l.ConstantValue.HasValue && l.ConstantValue.Value == null => "null",
                _ when ownerOp.ConstantValue.HasValue && ownerOp.ConstantValue.Value == null => "null",
                _ => (ct.EndsWith("AlarmManager") ? "arg:" : "recv:") + (ownerOp.Type?.Name ?? "?") };
        }
        var cbOp = io.Arguments.FirstOrDefault(a => a.Parameter?.Type.Name == "AlarmTimerCallback")?.Value;
        while (cbOp is IConversionOperation cv2) cbOp = cv2.Operand;
        if (cbOp is IDelegateCreationOperation dc)
        {
            if (dc.Target is IMethodReferenceOperation mr) x.Callback = Def(mr.Method);
            else if (dc.Target is IAnonymousFunctionOperation af) x.Callback = af.Symbol;   // lambda: effects via its body below
        }
        else if (cbOp is IMethodReferenceOperation mr2) x.Callback = Def(mr2.Method);
    }

    // whole-program reach of a callback: effects within `depth` call levels
    static HashSet<string> Reach(IMethodSymbol cb, int depth)
    {
        var res = new HashSet<string>(); var seen = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        var q = new List<IMethodSymbol> { cb };
        if (cb.MethodKind == MethodKind.AnonymousFunction) q = LambdaCallees(cb).ToList();
        for (int d = 0; d <= depth && q.Count > 0; d++)
        {
            var next = new List<IMethodSymbol>();
            foreach (var m in q)
            {
                if (!seen.Add(m)) continue;
                if (Effects.TryGetValue(m, out var e)) res.UnionWith(e);
                if (Callees.TryGetValue(m, out var cs)) next.AddRange(cs.Where(c => !c.ContainingType.ToDisplayString().StartsWith("System")));
            }
            q = next;
        }
        return res;
    }
    static IEnumerable<IMethodSymbol> LambdaCallees(IMethodSymbol lam)
    {
        var decl = lam.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(); if (decl == null) yield break;
        var sm = Comp.GetSemanticModel(decl.SyntaxTree, true);
        foreach (var inv in decl.DescendantNodes().OfType<InvocationExpressionSyntax>())
            if (sm.GetSymbolInfo(inv).Symbol is IMethodSymbol m) yield return Def(m);
    }
    static bool ReachRemoves(IMethodSymbol m, IFieldSymbol f, int depth)
    {
        var seen = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default); var q = new List<IMethodSymbol> { m };
        for (int d = 0; d <= depth && q.Count > 0; d++)
        {
            var next = new List<IMethodSymbol>();
            foreach (var x in q)
            {
                if (!seen.Add(x)) continue;
                if (Removes.TryGetValue(x, out var r) && r.Contains(f)) return true;
                if (Callees.TryGetValue(x, out var cs)) next.AddRange(cs);
                // overrides of x in derived types are not followed (teardown is looked up on the field's own type and bases)
            }
            q = next;
        }
        return false;
    }
    // a one-shot alarm whose callback clears / removes F itself (nothing to tear down once it fired; before it fires the
    // owner purge or the callback's own guard decides)
    static bool SelfClears(IMethodSymbol cb, IFieldSymbol f) => ReachRemoves(cb, f, 1);

    // the method runs only from the one-shot callback of an alarm stored in F (so the old handle in F has fired)
    static bool SelfOnly(IMethodSymbol m, IFieldSymbol f, List<Acq> arms, HashSet<IMethodSymbol> seen, int depth)
    {
        if (depth > 3) return false;
        if (!seen.Add(m)) return true;   // a cycle adds no new entry
        var callers = CallersOf(m).ToList();
        if (callers.Count == 0) return false;
        foreach (var c in callers)
        {
            if (c.deleg)
            {
                // the delegate is the callback of a one-shot alarm stored in F
                bool ok = arms.Any(a => !a.Repeat && a.Callback != null && SymbolEqualityComparer.Default.Equals(a.Callback, m) && a.Asg.Span.Contains(c.site.Span) && a.Asg.SyntaxTree == c.site.SyntaxTree);
                if (!ok) return false;
            }
            else if (!SelfOnly(c.caller, f, arms, seen, depth + 1)) return false;
        }
        return true;
    }
}
