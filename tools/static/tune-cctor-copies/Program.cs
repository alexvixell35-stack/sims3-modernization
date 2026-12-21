// tune-cctor-copies: lists every static constructor (.cctor) in EA's script assemblies that copies a [Tunable] static
// field into another static (docs/2601). EA's TuningControl writes tunables with FieldInfo.SetValue, which runs the
// type's .cctor first, so anything a .cctor derives from a tunable keeps the C# default and the shipped tuning never
// reaches it (tunecctor fixes the known cases). Output quotes EA type and field names only: keep it in game-copy/ or a
// scratchpad, not in git.
//
// usage: dotnet run -c Release --project tools/static/tune-cctor-copies -- <assemblies-dir> <out.tsv> [tuning-xml-dir]
//        dotnet run -c Release --project tools/static/tune-cctor-copies -- --self-check
//   assemblies-dir: game-copy/assemblies (ScriptCore, SimIFace, Sims3Metadata, UI, Sims3Gameplay*, Sims3StoreObjects)
//   tuning-xml-dir: optional, one XML per type named <fnv64 of the lowercase "Ns.Outer+Inner">.xml (tuning-xml-dump.py);
//                   adds each feeding tunable's shipped value
// Columns: asm, type, derived (the static the .cctor builds; "~" = filled through a call on it, e.g. Dictionary.Add),
//   feeds (the tunables read on the way, Type::field), readers (methods outside the .cctor that read the derived static;
//   0 = nothing uses the copy), tuned (the feeds' shipped values, "-" = no XML).
// Heuristic (IL only): the .cctor body is cut at every stsfld; the tunables read since the last cut feed the field stored
// (or a non-tunable static loaded in that stretch, the receiver of a call). Each row needs a hand check.
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.RegularExpressions;

static class P
{
    static readonly string[] Asms = { "ScriptCore", "SimIFace", "Sims3Metadata", "UI", "Sims3GameplaySystems", "Sims3GameplayObjects", "Sims3StoreObjects" };
    static readonly Dictionary<short, OpCode> Ops = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)).ToDictionary(o => o.Value);

    // one IL field access in a method: opcode name and Type::field
    record Acc(string Op, string Field);
    record Row(string Asm, string Type, string Derived, bool ViaCall, List<string> Feeds);

    static readonly HashSet<string> Tunable = new();            // Type::field with [Tunable]
    static readonly HashSet<string> StaticFields = new();       // Type::field, static and not literal
    static readonly Dictionary<string, int> Readers = new();    // Type::field -> methods outside its .cctor that read it
    static readonly List<(string Asm, string Type, List<Acc> Il)> Cctors = new();

    static int Main(string[] a)
    {
        if (a.Length == 1 && a[0] == "--self-check") return SelfCheck();
        if (a.Length < 2) { Console.Error.WriteLine("usage: <assemblies-dir> <out.tsv> [tuning-xml-dir] | --self-check"); return 2; }
        foreach (var asm in Asms)
        {
            var path = Path.Combine(a[0], asm + ".dll");
            if (!File.Exists(path)) { Console.Error.WriteLine("missing " + path); continue; }
            using var pe = new PEReader(File.OpenRead(path));
            Scan(asm, pe, pe.GetMetadataReader());
        }
        var rows = Cctors.SelectMany(c => Segments(c.Asm, c.Type, c.Il)).ToList();
        string tun = a.Length > 2 ? a[2] : null;
        var sb = new StringBuilder("asm\ttype\tderived\tfeeds\treaders\ttuned\n");
        foreach (var r in rows.OrderBy(r => r.Asm).ThenBy(r => r.Type).ThenBy(r => r.Derived))
        {
            Readers.TryGetValue(r.Derived, out int n);
            sb.Append(r.Asm).Append('\t').Append(r.Type).Append('\t').Append(r.ViaCall ? "~" : "").Append(Short(r.Derived)).Append('\t')
              .Append(string.Join(",", r.Feeds.Select(Short))).Append('\t').Append(n).Append('\t')
              .Append(tun == null ? "" : string.Join(" | ", r.Feeds.Select(f => Short(f) + "=" + (Xml(tun, f) ?? "-")))).Append('\n');
        }
        File.WriteAllText(a[1], sb.ToString());
        Console.Error.WriteLine($"tune-cctor-copies: {Cctors.Count} static constructors, {rows.Count} copies of a tunable ({rows.Count(r => Readers.GetValueOrDefault(r.Derived) > 0)} read outside their .cctor) -> {a[1]}");
        return 0;
    }

    static string Short(string f) { int i = f.LastIndexOf('.', f.IndexOf("::", StringComparison.Ordinal)); return i < 0 ? f : f[(i + 1)..]; }

    // The rows of one .cctor: cut at every stsfld; tunables read since the last cut feed it.
    static List<Row> Segments(string asm, string type, List<Acc> il)
    {
        var rows = new List<Row>();
        var feeds = new List<string>();
        var loaded = new List<string>();  // non-tunable statics loaded since the last cut (call receivers)
        foreach (var x in il)
        {
            bool tun = Tunable.Contains(x.Field);
            if (x.Op is "ldsfld" or "ldsflda")
            {
                if (tun) { if (!feeds.Contains(x.Field)) feeds.Add(x.Field); }
                else if (StaticFields.Contains(x.Field) && !loaded.Contains(x.Field)) loaded.Add(x.Field);
            }
            else if (x.Op == "stsfld")
            {
                if (feeds.Count > 0 && !tun && !x.Field.Contains("<")) rows.Add(new Row(asm, type, x.Field, false, new List<string>(feeds)));
                feeds.Clear(); loaded.Clear();
            }
        }
        // a trailing stretch with no store: tunables passed into a call on a static (e.g. a dictionary filled in a loop)
        if (feeds.Count > 0) foreach (var l in loaded) rows.Add(new Row(asm, type, l, true, new List<string>(feeds)));
        return rows;
    }

    static string TName(MetadataReader md, EntityHandle h)
    {
        switch (h.Kind)
        {
            case HandleKind.TypeDefinition:
                {
                    var td = md.GetTypeDefinition((TypeDefinitionHandle)h);
                    var n = md.GetString(td.Name);
                    var dt = td.GetDeclaringType();
                    if (!dt.IsNil) return TName(md, dt) + "+" + n;
                    var ns = md.GetString(td.Namespace);
                    return ns.Length > 0 ? ns + "." + n : n;
                }
            case HandleKind.TypeReference:
                {
                    var tr = md.GetTypeReference((TypeReferenceHandle)h);
                    var n = md.GetString(tr.Name);
                    if (tr.ResolutionScope.Kind == HandleKind.TypeReference) return TName(md, (EntityHandle)tr.ResolutionScope) + "+" + n;
                    var ns = md.GetString(tr.Namespace);
                    return ns.Length > 0 ? ns + "." + n : n;
                }
            case HandleKind.TypeSpecification:
                {
                    // generic instance: the blob starts with GENERICINST, then the class or valuetype token
                    var r = md.GetBlobReader(md.GetTypeSpecification((TypeSpecificationHandle)h).Signature);
                    if (r.ReadByte() == 0x15) { r.ReadByte(); return TName(md, r.ReadTypeHandle()); }
                    return "?";
                }
        }
        return "?";
    }

    static string CtorType(MetadataReader md, EntityHandle ctor)
    {
        if (ctor.Kind == HandleKind.MethodDefinition) return TName(md, md.GetMethodDefinition((MethodDefinitionHandle)ctor).GetDeclaringType());
        if (ctor.Kind == HandleKind.MemberReference) return TName(md, md.GetMemberReference((MemberReferenceHandle)ctor).Parent);
        return "?";
    }

    static string FRef(MetadataReader md, EntityHandle h)
    {
        if (h.Kind == HandleKind.FieldDefinition)
        {
            var f = md.GetFieldDefinition((FieldDefinitionHandle)h);
            return TName(md, f.GetDeclaringType()) + "::" + md.GetString(f.Name);
        }
        if (h.Kind == HandleKind.MemberReference)
        {
            var r = md.GetMemberReference((MemberReferenceHandle)h);
            return TName(md, r.Parent) + "::" + md.GetString(r.Name);
        }
        return "?";
    }

    static void Scan(string asm, PEReader pe, MetadataReader md)
    {
        foreach (var th in md.TypeDefinitions)
        {
            var td = md.GetTypeDefinition(th);
            var tn = TName(md, th);
            foreach (var fh in td.GetFields())
            {
                var f = md.GetFieldDefinition(fh);
                if ((f.Attributes & FieldAttributes.Static) == 0 || (f.Attributes & FieldAttributes.Literal) != 0) continue;
                var key = tn + "::" + md.GetString(f.Name);
                StaticFields.Add(key);
                foreach (var ch in f.GetCustomAttributes())
                    if (CtorType(md, md.GetCustomAttribute(ch).Constructor).EndsWith("TunableAttribute")) Tunable.Add(key);
            }
            foreach (var mh in td.GetMethods())
            {
                var m = md.GetMethodDefinition(mh);
                if (m.RelativeVirtualAddress == 0) continue;
                var il = Walk(md, pe.GetMethodBody(m.RelativeVirtualAddress).GetILBytes());
                bool cctor = md.GetString(m.Name) == ".cctor";
                if (cctor) Cctors.Add((asm, tn, il));
                foreach (var x in il.Where(x => x.Op is "ldsfld" or "ldsflda").Select(x => x.Field).Distinct())
                    if (!(cctor && x.StartsWith(tn + "::", StringComparison.Ordinal))) Readers[x] = Readers.GetValueOrDefault(x) + 1;
            }
        }
    }

    // the static field accesses of one IL body, in order
    static List<Acc> Walk(MetadataReader md, byte[] il)
    {
        var o = new List<Acc>();
        int p = 0;
        while (p < il.Length)
        {
            short v = il[p++];
            if (v == 0xFE) v = (short)(0xFE00 | il[p++]);
            if (!Ops.TryGetValue(v, out var op)) break;
            int tok = 0;
            switch (op.OperandType)
            {
                case OperandType.InlineNone: break;
                case OperandType.ShortInlineBrTarget: case OperandType.ShortInlineI: case OperandType.ShortInlineVar: p += 1; break;
                case OperandType.InlineVar: p += 2; break;
                case OperandType.InlineI8: case OperandType.InlineR: p += 8; break;
                case OperandType.InlineSwitch: { int n = BitConverter.ToInt32(il, p); p += 4 + 4 * n; break; }
                case OperandType.InlineField: tok = BitConverter.ToInt32(il, p); p += 4; break;
                default: p += 4; break;
            }
            if (tok == 0 || !(op.Name is "ldsfld" or "ldsflda" or "stsfld")) continue;
            o.Add(new Acc(op.Name, FRef(md, MetadataTokens.EntityHandle(tok))));
        }
        return o;
    }

    // the shipped value of Type::field from the type's tuning XML, null when there is none
    static readonly Dictionary<string, string> XmlCache = new();
    static string Xml(string dir, string field)
    {
        int i = field.IndexOf("::", StringComparison.Ordinal);
        string type = field[..i], name = field[(i + 2)..];
        if (!XmlCache.TryGetValue(type, out var text))
        {
            var path = Path.Combine(dir, Fnv64(type.ToLowerInvariant()).ToString("x16") + ".xml");
            XmlCache[type] = text = File.Exists(path) ? File.ReadAllText(path) : null;
        }
        if (text == null) return null;
        var m = Regex.Match(text, "<" + Regex.Escape(name) + " value=\"([^\"]*)\"");
        return m.Success ? m.Groups[1].Value : null;
    }

    static ulong Fnv64(string s)
    {
        ulong h = 0xcbf29ce484222325;
        foreach (byte b in Encoding.UTF8.GetBytes(s)) { h *= 0x100000001b3; h ^= b; }
        return h;
    }

    // offline rows: the cut rule and the XML lookup, on hand-made input
    static int SelfCheck()
    {
        Tunable.Clear(); StaticFields.Clear();
        foreach (var f in new[] { "T::kA", "T::kB", "T::kC" }) { Tunable.Add(f); StaticFields.Add(f); }
        foreach (var f in new[] { "T::sJoin", "T::sDict" }) StaticFields.Add(f);
        var il = new List<Acc> {
            new("stsfld", "T::kA"), new("stsfld", "T::kB"),                       // the tunables' own defaults: no row
            new("ldsfld", "T::kA"), new("ldsfld", "T::kB"), new("stsfld", "T::sJoin"),  // sJoin <- kA, kB
            new("stsfld", "T::sDict"),                                             // a new dictionary: no tunable, no row
            new("ldsfld", "T::sDict"), new("ldsfld", "T::kC") };                   // filled through a call: ~sDict <- kC
        var rows = Segments("x", "T", il);
        bool ok = rows.Count == 2 && rows[0].Derived == "T::sJoin" && !rows[0].ViaCall && string.Join(",", rows[0].Feeds) == "T::kA,T::kB"
            && rows[1].Derived == "T::sDict" && rows[1].ViaCall && string.Join(",", rows[1].Feeds) == "T::kC";
        var re = new Regex("<" + Regex.Escape("kPartyTimesSunday") + " value=\"([^\"]*)\"");
        ok &= re.Match("    <kPartyTimesSunday value=\"12, 13.5, 15\">").Groups[1].Value == "12, 13.5, 15"
            && !re.IsMatch("    <kPartyTimesSundayX value=\"1\">") && !re.IsMatch("    <kPartyTimes value=\"1\">");
        ok &= Fnv64("sims3.gameplay.situations.npcparty") == 0xff8eb407674bd8a4UL;
        Console.WriteLine("tune-cctor-copies self-check: " + (ok ? "ok" : "FAIL"));
        return ok ? 0 : 1;
    }
}
