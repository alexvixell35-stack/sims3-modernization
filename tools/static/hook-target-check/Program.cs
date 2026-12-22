// hook-target-check: does every hook of ts3fixes have a target in the game's assemblies, and does our code call a hooked
// method through MethodInfo.Invoke, and does a rethrow still have its exception? Read only; local-only (needs game-copy/assemblies).
//
//   dotnet run --project tools/static/hook-target-check -- [--repo <dir>] [--refs <dir>] [--base <rev>] [--all] [<rev>...]
//     no <rev>: the working tree. With revs (branches, commits), each is read from git; findings that <base> (default
//     upstream/main) has too are left out unless --all. Hooks of every rev and of the base form one set for check 2.
//   --hooks-only <rev,rev...>: revs that only add their hooks to that set
//   exit 1 when anything is found.
//
// 1. HOOK   a Patch(type, "method", args, hook, "replacement", "stub") whose type is null, whose method is not declared on
//    that type (Patch looks with DeclaredOnly), is ambiguous without argument types, has no body, or whose replacement or
//    stub does not exist. Such a fix compiles, logs one line in the applied log and never installs. The case that made this
//    check: `typeof(PieMenu)` bound the public Sims3.UI.Hud.PieMenu, the method is on the internal Sims3.Gameplay.UI.PieMenu.
// 2. INVOKE a MethodInfo.Invoke / PropertyInfo.GetValue / SetValue on an EA instance method that one of the hooks swaps
//    (a swap copies the hook's class word, so Mono's target check throws TargetException, docs/312). Call it directly or through Fixes.Bind (ts3agent: Delegate.CreateDelegate with // bind-ok).
//    A static hooked method has no target check and is not reported (Invoke on one with a ref argument ran in the
//    reactimmediate proof run, 2026-12-22).
// 3. RETHROW a bare `throw;` that an inner try, foreach, using or lock of the same catch block can reach by ending normally: the game's
//    Mono clears the pending exception on any `leave` inside the running catch handler (docs/data/mint-opcode-spec.csv, docs/5600), so
//    ExecutionEngineException comes out instead of EA's exception. Move the inner block to a method of its own.
// 4. Listed with --dynamic, never a failure: DYNAMIC, a type or name computed at run time (check by hand); REFARGS, Invoke
//    on a method with ref / out arguments (the caller must read them back from the argument array).
using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

static class P
{
    record Finding(string Kind, string File, int Line, string Text, string Why) { public string Key => Kind + "|" + File + "|" + Text + "|" + Why; }
    record Call(string File, int Line, string Text, IMethodSymbol M, bool Prop);
    sealed class Result { public List<Finding> Found = new(); public List<Call> Calls = new(); public Dictionary<string, string> Hooked = new(); public int Hooks, Dynamic; }

    static string Repo = Directory.GetCurrentDirectory(), Refs;
    static readonly ConcurrentDictionary<string, SyntaxTree> Trees = new();
    static MetadataReference[] MetaRefs;
    static readonly CSharpParseOptions Parse = new(LanguageVersion.CSharp5, preprocessorSymbols: new[] { "TS3" });

    static byte[] Git(params string[] args)
    {
        var si = new ProcessStartInfo("git") { RedirectStandardOutput = true, WorkingDirectory = Repo };
        foreach (var x in args) si.ArgumentList.Add(x);
        using var p = Process.Start(si);
        var ms = new MemoryStream(); p.StandardOutput.BaseStream.CopyTo(ms); p.WaitForExit();
        if (p.ExitCode != 0) throw new Exception("git " + string.Join(" ", args) + " failed");
        return ms.ToArray();
    }

    // path -> tree of one mod source directory, from the working tree (rev null) or from git (trees shared by blob)
    static Dictionary<string, SyntaxTree> Load(string rev, string dir)
    {
        var r = new Dictionary<string, SyntaxTree>();
        if (rev == null)
        {
            foreach (var f in Directory.GetFiles(Path.Combine(Repo, dir), "*.cs", SearchOption.AllDirectories))
                r[Path.GetRelativePath(Repo, f)] = CSharpSyntaxTree.ParseText(File.ReadAllText(f), Parse, f);
            return r;
        }
        foreach (var l in System.Text.Encoding.UTF8.GetString(Git("ls-tree", "-r", "-z", rev, "--", dir)).Split('\0'))
        {
            int tab = l.IndexOf('\t'); if (tab < 0 || !l.EndsWith(".cs")) continue;
            string sha = l.Substring(0, tab).Split(' ')[2], path = l.Substring(tab + 1);
            r[path] = Trees.GetOrAdd(sha + path, _ => CSharpSyntaxTree.ParseText(System.Text.Encoding.UTF8.GetString(Git("cat-file", "blob", sha)), Parse, path));
        }
        return r;
    }

    // ---- constant evaluation of the few shapes our hook code uses ----
    sealed class Eval
    {
        public CSharpCompilation C;
        readonly Dictionary<SyntaxTree, SemanticModel> models = new();
        public Dictionary<ISymbol, (ExpressionSyntax, Eval)> Env = new(SymbolEqualityComparer.Default);
        public SemanticModel Model(SyntaxNode n) { if (!models.TryGetValue(n.SyntaxTree, out var m)) models[n.SyntaxTree] = m = C.GetSemanticModel(n.SyntaxTree); return m; }
        public Eval With(Dictionary<ISymbol, (ExpressionSyntax, Eval)> env) => new() { C = C, Env = env };

        static ExpressionSyntax Strip(ExpressionSyntax e)
        {
            while (true) switch (e)
            {
                case ParenthesizedExpressionSyntax p: e = p.Expression; break;
                case CastExpressionSyntax c: e = c.Expression; break;
                case BinaryExpressionSyntax b when b.IsKind(SyntaxKind.AsExpression): e = b.Left; break;
                default: return e;
            }
        }
        // a name -> the expression it stands for (single initializer, single assignment or bound parameter)
        public (ExpressionSyntax, Eval) Deref(ExpressionSyntax e, int depth = 0)
        {
            e = Strip(e);
            if (depth > 8) return (e, this);
            if (e is ConditionalExpressionSyntax q)  // x == null ? null : expr
            {
                bool tn = Strip(q.WhenTrue).IsKind(SyntaxKind.NullLiteralExpression), fn = Strip(q.WhenFalse).IsKind(SyntaxKind.NullLiteralExpression);
                if (tn != fn) return Deref(tn ? q.WhenFalse : q.WhenTrue, depth + 1);
                return (e, this);
            }
            if (e is not (IdentifierNameSyntax or MemberAccessExpressionSyntax)) return (e, this);
            var s = Model(e).GetSymbolInfo(e).Symbol;
            if (s == null) return (e, this);
            if (Env.TryGetValue(s, out var bound)) return bound.Item2.Deref(bound.Item1, depth + 1);
            if (s is not (ILocalSymbol or IFieldSymbol) || s.DeclaringSyntaxReferences.Length != 1) return (e, this);
            var decl = s.DeclaringSyntaxReferences[0].GetSyntax() as VariableDeclaratorSyntax;
            if (decl == null) return (e, this);
            var init = decl.Initializer?.Value;
            if (init != null && Strip(init).IsKind(SyntaxKind.NullLiteralExpression)) init = null;
            var scope = s is ILocalSymbol ? decl.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault() : (SyntaxNode)decl.SyntaxTree.GetRoot();
            var sets = scope == null ? new() : scope.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                .Where(a => a.Left.ToString().Split('.').Last() == s.Name && SymbolEqualityComparer.Default.Equals(Model(a).GetSymbolInfo(a.Left).Symbol, s)).Select(a => a.Right).ToList();
            if (init != null && sets.Count == 0) return Deref(init, depth + 1);
            if (init == null && sets.Count == 1) return Deref(sets[0], depth + 1);
            return (e, this);
        }
        public string Str(ExpressionSyntax e)
        {
            var c = Model(e).GetConstantValue(e);
            if (c.HasValue) return c.Value as string;
            var (d, ev) = Deref(e);
            c = ev.Model(d).GetConstantValue(d);
            return c.HasValue ? c.Value as string : null;
        }
        public static readonly object Missing = new();  // the expression is understood and its type does not exist
        // ITypeSymbol, Missing, or null (computed at run time)
        public object Type(ExpressionSyntax e)
        {
            var (d, ev) = Deref(e);
            if (d is TypeOfExpressionSyntax t) return ev.Model(d).GetTypeInfo(t.Type).Type is { TypeKind: not TypeKind.Error } ty ? ty : Missing;
            if (d is MemberAccessExpressionSyntax ma)
            {
                if (ma.Name.Identifier.Text == "BaseType") return ev.Type(ma.Expression) is ITypeSymbol b ? b.BaseType : null;
                if (ma.Name.Identifier.Text == "FieldType" && ev.Member(ma.Expression) is IFieldSymbol f) return f.Type;
            }
            if (d is InvocationExpressionSyntax inv && inv.Expression is MemberAccessExpressionSyntax m)
            {
                var args = inv.ArgumentList.Arguments;
                string name = m.Name.Identifier.Text;
                if (name == "MakeByRefType") return ev.Type(m.Expression);
                if (name == "GetNestedType")
                {
                    var o = ev.Type(m.Expression); string n = ev.Str(args[0].Expression);
                    if (o == Missing) return Missing;
                    if (o is not INamedTypeSymbol ot || n == null) return null;
                    int tick = n.IndexOf('`'); string bare = tick < 0 ? n : n.Substring(0, tick);
                    return (object)ot.GetTypeMembers(bare).FirstOrDefault(x => x.MetadataName == n) ?? Missing;
                }
                if (name == "GetType" && args.Count > 0)
                {
                    string n = ev.Str(args[0].Expression); if (n == null) return null;
                    string full = n.Split(',')[0].Trim();
                    // <type>.Assembly.GetType(..): that assembly only
                    if (m.Expression is MemberAccessExpressionSyntax am && am.Name.Identifier.Text == "Assembly" && ev.Type(am.Expression) is ITypeSymbol at)
                        return (object)at.ContainingAssembly.GetTypeByMetadataName(full) ?? Missing;
                    if (n.Contains(','))
                    {
                        string asm = n.Split(',')[1].Trim();
                        var a = C.SourceModule.ReferencedAssemblySymbols.FirstOrDefault(x => x.Name == asm);
                        return a == null ? null : (object)a.GetTypeByMetadataName(full) ?? Missing;
                    }
                    return null;
                }
            }
            return null;
        }
        // Type[]: null = "no types given", Missing = not understood
        public object Types(ExpressionSyntax e)
        {
            var (d, ev) = Deref(e);
            if (d.IsKind(SyntaxKind.NullLiteralExpression)) return null;
            if (d is MemberAccessExpressionSyntax ma && ma.Name.Identifier.Text == "EmptyTypes") return new List<object>();
            var init = d is ArrayCreationExpressionSyntax ac ? ac.Initializer : d is ImplicitArrayCreationExpressionSyntax ic ? ic.Initializer : d as InitializerExpressionSyntax;
            if (init == null) return d is ArrayCreationExpressionSyntax z && z.Type.ToString() == "Type[0]" ? new List<object>() : Missing;
            return init.Expressions.Select(ev.ArgType).ToList();
        }
        sealed record ByRef(ITypeSymbol T);
        object ArgType(ExpressionSyntax e)
        {
            var (d, ev) = Deref(e);
            bool by = d is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.Text: "MakeByRefType" } };
            var t = ev.Type(d);
            return by && t is ITypeSymbol s ? new ByRef(s) : t;
        }
        // does parameter p have the asked type? (asked null = computed at run time: taken as yes)
        public static bool Is(IParameterSymbol p, object asked) =>
            asked is ByRef r ? p.RefKind != RefKind.None && Same(p.Type, r.T) : asked is not ITypeSymbol s || (p.RefKind == RefKind.None && Same(p.Type, s));
        // the member a GetMethod / GetProperty / GetField call names (null: not understood or not found)
        public ISymbol Member(ExpressionSyntax e)
        {
            var (d, ev) = Deref(e);
            if (d is not InvocationExpressionSyntax inv || inv.Expression is not MemberAccessExpressionSyntax m) return null;
            string k = m.Name.Identifier.Text;
            if (k != "GetMethod" && k != "GetProperty" && k != "GetField") return null;
            var args = inv.ArgumentList.Arguments;
            if (args.Count == 0 || ev.Type(m.Expression) is not ITypeSymbol t || ev.Str(args[0].Expression) is not string n) return null;
            object types = null;
            foreach (var a in args.Skip(1)) if (ev.Model(a).GetTypeInfo(a.Expression).Type is IArrayTypeSymbol at && at.ElementType.Name == "Type") types = ev.Types(a.Expression);
            for (var c = t; c != null; c = c.BaseType)
                foreach (var s in c.GetMembers(n))
                {
                    if (k == "GetField" ? s is IFieldSymbol : k == "GetProperty" ? s is IPropertySymbol : s is IMethodSymbol) { if (s is not IMethodSymbol ms || Fits(ms, types)) return s; }
                }
            return null;
        }
    }

    static bool Same(ITypeSymbol a, ITypeSymbol b) => a.ToDisplayString() == b.ToDisplayString();
    static bool Fits(IMethodSymbol m, object types) =>
        types is not List<object> l || (m.Parameters.Length == l.Count && m.Parameters.Zip(l).All(z => Eval.Is(z.First, z.Second)));

    static string Id(IMethodSymbol m) => m.OriginalDefinition.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);

    static void Hook(Eval ev, InvocationExpressionSyntax site, InvocationExpressionSyntax outer, string file, Result r, int depth)
    {
        var ps = site.ArgumentList.Arguments.Select(a => a.Expression).ToList();
        bool five = ps.Count == 5; if (ps.Count != 5 && ps.Count != 6) return;
        ExpressionSyntax tE = ps[0], nE = ps[1], aE = five ? null : ps[2], hE = ps[five ? 2 : 3], rE = ps[five ? 3 : 4], sE = ps[five ? 4 : 5];
        int line = outer.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
        string text = System.Text.RegularExpressions.Regex.Replace(outer.ToString(), @"\s+", " ");
        void Bad(string why) => r.Found.Add(new Finding("HOOK", file, line, text, why));
        object t = ev.Type(tE); string n = ev.Str(nE);
        if (t == Eval.Missing) { r.Hooks++; Bad("the target type does not exist"); return; }
        if (t is not ITypeSymbol type || n == null)
        {
            // a wrapper: the values are its parameters, so look at its callers
            var enc = ev.Model(site).GetEnclosingSymbol(site.SpanStart) as IMethodSymbol;
            if (depth < 3 && enc != null && enc.Parameters.Length > 0 && enc.Name != "Patch" && Callers(ev, enc) is { Count: > 0 } cs)
            {
                foreach (var c in cs)
                {
                    var env = new Dictionary<ISymbol, (ExpressionSyntax, Eval)>(ev.Env, SymbolEqualityComparer.Default);
                    var ca = c.ArgumentList.Arguments;
                    for (int i = 0; i < ca.Count && i < enc.Parameters.Length; i++) env[enc.Parameters[i]] = (ca[i].Expression, ev);
                    Hook(ev.With(env), site, c, c.SyntaxTree.FilePath, r, depth + 1);
                }
                return;
            }
            r.Hooks++; r.Dynamic++;
            r.Found.Add(new Finding("DYNAMIC", file, line, text, "type or method name computed at run time"));
            return;
        }
        r.Hooks++;
        var named = type.OriginalDefinition.GetMembers(n).OfType<IMethodSymbol>().ToList();
        if (named.Count == 0)
        {
            var other = type.BaseType; while (other != null && !other.GetMembers(n).OfType<IMethodSymbol>().Any()) other = other.BaseType;
            Bad(type.ToDisplayString() + " (" + type.ContainingAssembly?.Name + ") declares no method " + n + (other != null ? "; it is on the base " + other.ToDisplayString() : "")); return;
        }
        object types = aE == null ? null : ev.Types(aE);
        if (types is List<object> tl && tl.Contains(Eval.Missing)) { Bad("an argument type does not exist"); return; }
        var fit = named.Where(m => Fits(m, types)).ToList();
        if (fit.Count == 0) { Bad(type.ToDisplayString() + "." + n + " has no overload with these arguments; it has " + string.Join(", ", named.Select(m => "(" + string.Join(", ", m.Parameters.Select(p => p.RefKind + " " + p.Type.ToDisplayString())) + ")"))); return; }
        if (fit.Count > 1) { if (types == null) Bad(type.ToDisplayString() + "." + n + " has " + fit.Count + " overloads and no argument types are given"); return; }
        var target = fit[0];
        if (target.IsAbstract || target.IsExtern) { Bad(Id(target) + " has no IL body"); return; }
        r.Hooked[Id(target)] = file + ":" + line;
        if (ev.Type(hE) is not ITypeSymbol hook) return;
        foreach (var (e, what) in new[] { (rE, "replacement"), (sE, "stub") })
        {
            if (ev.Str(e) is not string hn) continue;
            var hm = hook.GetMembers(hn).OfType<IMethodSymbol>().ToList();
            if (hm.Count == 0) { Bad("the " + what + " " + hook.Name + "." + hn + " does not exist"); continue; }
            if (hm.Count > 1) { Bad("the " + what + " " + hook.Name + "." + hn + " has " + hm.Count + " overloads"); continue; }
            if (hm[0].ReturnsVoid != target.ReturnsVoid || hm[0].Parameters.Length + (hm[0].IsStatic ? 0 : 1) != target.Parameters.Length + (target.IsStatic ? 0 : 1))
                Bad("the " + what + " " + hook.Name + "." + hn + " does not have the signature of " + Id(target));
        }
    }

    static List<InvocationExpressionSyntax> Callers(Eval ev, IMethodSymbol m) =>
        ev.C.SyntaxTrees.Where(t => t.GetText().ToString().Contains(m.Name)).SelectMany(t => t.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
            .Where(i => NameOf(i) == m.Name && SymbolEqualityComparer.Default.Equals(ev.Model(i).GetSymbolInfo(i).Symbol, m)).ToList();

    static string NameOf(InvocationExpressionSyntax i) => i.Expression switch { IdentifierNameSyntax a => a.Identifier.Text, MemberAccessExpressionSyntax b => b.Name.Identifier.Text, _ => null };

    // ---- check 3 ----
    static bool HasLeave(SemanticModel m, SyntaxNode n) => n switch
    {
        TryStatementSyntax or LockStatementSyntax or UsingStatementSyntax => true,
        ForEachStatementSyntax f => m.GetTypeInfo(f.Expression).Type is not (IArrayTypeSymbol or { SpecialType: SpecialType.System_String }),  // others dispose their enumerator in a finally
        _ => false
    };
    static bool SameCode(SyntaxNode n) => n is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax);

    // can control come from the normal end of statement s to t, both in catch block c?
    static bool Reaches(SemanticModel m, StatementSyntax s, SyntaxNode t, BlockSyntax c)
    {
        for (SyntaxNode at = s; at != c; at = at.Parent)
        {
            if (at.Contains(t)) return at is ForStatementSyntax or ForEachStatementSyntax or WhileStatementSyntax or DoStatementSyntax;  // only by a second round
            if (at is not StatementSyntax st) continue;
            var last = st;
            if (at.Parent is BlockSyntax b)
            {
                int i = b.Statements.IndexOf(st);
                if (b.Statements.Skip(i + 1).Any(x => x.Contains(t)))
                {
                    int k = b.Statements.ToList().FindIndex(x => x.Contains(t));
                    return k == i + 1 ? End(m, st, st) : End(m, st, b.Statements[k - 1]);
                }
                last = b.Statements.Last();
            }
            if (!End(m, st, last)) return false;
        }
        return false;
    }
    static bool End(SemanticModel m, StatementSyntax a, StatementSyntax z)
    {
        var f = m.AnalyzeControlFlow(a, z);
        return !f.Succeeded || f.EndPointIsReachable || f.ExitPoints.Any(x => x is not ReturnStatementSyntax);
    }

    static void Rethrows(SemanticModel m, SyntaxTree tree, string path, Result r)
    {
        foreach (var t in tree.GetRoot().DescendantNodes().OfType<ThrowStatementSyntax>().Where(t => t.Expression == null))
        {
            var cc = t.Ancestors().OfType<CatchClauseSyntax>().First();
            var inner = cc.Block.DescendantNodes(SameCode).OfType<StatementSyntax>().FirstOrDefault(s => HasLeave(m, s) && s.SpanStart < t.SpanStart && Reaches(m, s, t, cc.Block));
            if (inner == null) continue;
            var me = t.Ancestors().OfType<MemberDeclarationSyntax>().First();
            string where = (me.Parent as TypeDeclarationSyntax)?.Identifier.Text + "." + ((me as MethodDeclarationSyntax)?.Identifier.Text ?? me.Kind().ToString());
            r.Found.Add(new Finding("RETHROW", path, t.GetLocation().GetLineSpan().StartLinePosition.Line + 1, where + ": throw;",
                "after the " + inner.Kind().ToString().Replace("Statement", "").ToLowerInvariant() + " in the same catch block it raises ExecutionEngineException"));
        }
    }

    // files: only these are searched for hooks and calls (null = all)
    static Result Scan(string rev, HashSet<string> files)
    {
        var r = new Result();
        foreach (var dir in new[] { "mods/ts3fixes/src", "mods/ts3agent/src/plugin" })
        {
            var src = Load(rev, dir);
            if (files != null && !src.Keys.Any(files.Contains)) continue;
            var c = CSharpCompilation.Create("x" + dir.Length, src.Values, MetaRefs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true, metadataImportOptions: MetadataImportOptions.All));
            var ev = new Eval { C = c };
            foreach (var (path, tree) in src)
            {
                if (files != null && !files.Contains(path)) continue;
                Rethrows(ev.Model(tree.GetRoot()), tree, path, r);
                foreach (var i in tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    string n = NameOf(i);
                    if (n == "Patch" && dir.Contains("ts3fixes")) { Hook(ev, i, i, path, r, 0); continue; }
                    if (n is not ("Invoke" or "GetValue" or "SetValue") || i.Expression is not MemberAccessExpressionSyntax ma) continue;
                    var recv = ev.Model(i).GetTypeInfo(ma.Expression).Type?.Name;
                    if (recv is not ("MethodInfo" or "MethodBase" or "PropertyInfo")) continue;
                    var m = ev.Member(ma.Expression);
                    var target = m as IMethodSymbol ?? (m is IPropertySymbol p ? (n == "GetValue" ? p.GetMethod : p.SetMethod) : null);
                    int line = i.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    string text = System.Text.RegularExpressions.Regex.Replace(i.ToString(), @"\s+", " ");
                    if (target != null) r.Calls.Add(new Call(path, line, text, target, m is IPropertySymbol));
                    else if (recv != "PropertyInfo") r.Found.Add(new Finding("DYNAMIC", path, line, text, "invoked method not resolved"));
                }
            }
        }
        return r;
    }

    static int Main(string[] a)
    {
        string baseRev = "upstream/main"; bool all = false, dynamic = false; var revs = new List<string>(); var extra = new List<string>();
        for (int i = 0; i < a.Length; i++)
            if (a[i] == "--repo") Repo = Path.GetFullPath(a[++i]); else if (a[i] == "--refs") Refs = a[++i]; else if (a[i] == "--base") baseRev = a[++i];
            else if (a[i] == "--all") all = true; else if (a[i] == "--dynamic") dynamic = true; else if (a[i] == "--hooks-only") extra.AddRange(a[++i].Split(','));
            else revs.Add(a[i]);
        Refs ??= Path.Combine(Repo, "game-copy", "assemblies");
        MetaRefs = Directory.GetFiles(Refs, "*.dll").Select(f => (MetadataReference)MetadataReference.CreateFromFile(f)).ToArray();
        var results = new List<(string rev, Result r)>();
        var hooked = new Dictionary<string, string>();
        Result b = null;
        if (revs.Count == 0) results.Add((null, Scan(null, null)));
        else
        {
            b = Scan(baseRev, null);
            Console.Error.WriteLine(baseRev + ": " + b.Hooks + " hooks, " + b.Hooked.Count + " methods");
            var got = new ConcurrentDictionary<string, Result>();
            Parallel.ForEach(revs.Concat(extra).Distinct(), new ParallelOptions { MaxDegreeOfParallelism = 6 }, rev =>
            {
                var files = System.Text.Encoding.UTF8.GetString(Git("diff", "--name-only", baseRev + "..." + rev, "--", "mods")).Split('\n').Where(f => f.EndsWith(".cs")).ToHashSet();
                got[rev] = files.Count == 0 ? new Result() : Scan(rev, files);
                Console.Error.Write(".");
            });
            Console.Error.WriteLine();
            foreach (var kv in b.Hooked) hooked[kv.Key] = baseRev + " " + kv.Value;
            foreach (var x in extra.Concat(revs)) foreach (var kv in got[x].Hooked) hooked.TryAdd(kv.Key, x + " " + kv.Value);
            foreach (var x in revs) results.Add((x, got[x]));
        }
        foreach (var (_, r) in results) foreach (var kv in r.Hooked) hooked.TryAdd(kv.Key, kv.Value);
        var skip = new HashSet<string>(); var skipCalls = new HashSet<string>();
        if (b != null && !all) { foreach (var f in b.Found) skip.Add(f.Key); foreach (var c in b.Calls) skipCalls.Add(c.File + c.Text); }
        int bad = 0;
        foreach (var (rev, r) in results)
        {
            string tag = rev == null ? "" : rev + "\t";
            foreach (var c in r.Calls)
            {
                if (skipCalls.Contains(c.File + c.Text)) continue;
                bool refs = c.M.Parameters.Any(p => p.RefKind != RefKind.None);
                string by = null; bool isHooked = !c.M.IsStatic && hooked.TryGetValue(Id(c.M), out by);
                if (isHooked) r.Found.Add(new Finding("INVOKE", c.File, c.Line, c.Text, Id(c.M) + " is hooked: " + by));
                else if (refs) r.Found.Add(new Finding("REFARGS", c.File, c.Line, c.Text, Id(c.M) + " has ref / out arguments"));
            }
            foreach (var f in r.Found.Where(f => !skip.Contains(f.Key) && (dynamic || f.Kind is "HOOK" or "INVOKE" or "RETHROW")))
            {
                Console.WriteLine(tag + f.Kind + "\t" + f.File + ":" + f.Line + "\t" + f.Why + "\t" + (f.Text.Length > 220 ? f.Text.Substring(0, 220) : f.Text));
                if (f.Kind is "HOOK" or "INVOKE" or "RETHROW") bad++;
            }
        }
        Console.WriteLine("hook-target-check: " + results.Count + " trees, " + results.Sum(x => x.r.Hooks) + " hooks (" + results.Sum(x => x.r.Dynamic) + " computed at run time), " + results.Sum(x => x.r.Calls.Count) + " reflection calls, " + bad + " findings");
        return bad > 0 ? 1 : 0;
    }
}
