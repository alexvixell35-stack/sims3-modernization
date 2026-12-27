using System;
using System.Collections.Generic;
using System.Reflection;

namespace Ts3Fixes
{
    // Names of swapped methods in saves (docs/1016 §5). No game types here: tools/selftest/savenames compiles this file alone.
    // A swap moves the hook's class word and signature into EA's method, so reflection then answers with the hook class and
    // the hook's parameter types, and a save names those. This table keeps EA's answers, taken before the first swap.
    public static class SaveNames
    {
        public class Target
        {
            public MethodInfo Live;       // EA's method, whose body is the active hook's
            public Type Owner;            // EA's class: the first owner wins when a second hook stacks
            public string Name;
            public Type[] Types;          // EA's parameter types
            public List<string> Hooks = new List<string>();  // full names of every hook class ever asked for this method
            public SavedMethod Saved;     // what the writer gets; built at the first save
        }

        static readonly Dictionary<IntPtr, Target> sByHandle = new Dictionary<IntPtr, Target>();
        static readonly Dictionary<string, List<Target>> sByName = new Dictionary<string, List<Target>>();  // method name -> targets
        static readonly Dictionary<string, List<Target>> sAnon = new Dictionary<string, List<Target>>();    // "<Outer>" -> targets
        // Per session: names written as EA's, names of old saves mapped at load, names not resolved, errors (EA's answer was used).
        public static int Hits, Mapped, Unresolved, Errors;
        public static int Refused;  // formatter hooks that did not go in: saves then hold hook names again

        public static string Line()
        {
            return "savenames: methods=" + Count + ", written=" + Hits + ", mapped=" + Mapped + ", unresolved=" + Unresolved + ", errors=" + Errors + ", refused=" + Refused;
        }

        static int sHits0, sMapped0, sUnresolved0, sErrors0;

        // The counts since the last call (one save, or one load), null when nothing happened. The totals stay.
        public static string Since(string what)
        {
            int h = Hits - sHits0, m = Mapped - sMapped0, u = Unresolved - sUnresolved0, e = Errors - sErrors0;
            sHits0 = Hits; sMapped0 = Mapped; sUnresolved0 = Unresolved; sErrors0 = Errors;
            if ((h | m | u | e) == 0) return null;
            return "savenames " + what + ": written=" + h + ", mapped=" + m + ", unresolved=" + u + ", errors=" + e;
        }

        public static int Count { get { return sByHandle.Count; } }
        public static IEnumerable<Target> All { get { return sByHandle.Values; } }

        public static Type[] TypesOf(MethodInfo m)
        {
            ParameterInfo[] ps = m.GetParameters();
            Type[] r = new Type[ps.Length];
            for (int i = 0; i < ps.Length; i++) r[i] = ps[i].ParameterType;
            return r;
        }

        // The name the save holds: the writer cuts a compiler-made name "<Outer>b__5" to "<Outer>".
        public static string Written(string name)
        {
            int i = name.StartsWith("<") ? name.IndexOf('>') : -1;
            return i < 0 ? name : name.Substring(0, i + 1);
        }

        // Before every swap of m by hook, also one that is refused later: an older build may have made it. The owner comes from
        // the caller: another mod may have swapped m already, and m.DeclaringType is then that mod's class.
        public static Target Record(MethodInfo m, Type owner, string hook)
        {
            Target t;
            if (!sByHandle.TryGetValue(m.MethodHandle.Value, out t))
            {
                t = new Target();
                t.Live = m; t.Owner = owner; t.Name = m.Name; t.Types = TypesOf(m);
                sByHandle[m.MethodHandle.Value] = t;
                Index(sByName, t.Name, t);
                string w = Written(t.Name);
                if (w != t.Name) Index(sAnon, w, t);
            }
            if (!t.Hooks.Contains(hook)) t.Hooks.Add(hook);
            return t;
        }

        static void Index(Dictionary<string, List<Target>> d, string key, Target t)
        {
            List<Target> l;
            if (!d.TryGetValue(key, out l)) { l = new List<Target>(); d[key] = l; }
            l.Add(t);
        }

        // What a save should hold for a delegate's method: EA's description of a swapped method, else m itself. Never throws.
        public static MethodInfo ForSave(MethodInfo m)
        {
            try
            {
                Target t;
                if (m == null || !sByHandle.TryGetValue(m.MethodHandle.Value, out t)) return m;
                if (m.IsGenericMethod) return m;
                if (t.Saved == null) t.Saved = new SavedMethod(t);
                Hits++;
                return t.Saved;
            }
            catch (Exception) { Errors++; return m; }
        }

        internal static bool Same(Type[] a, Type[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // The swapped method a save means by (class, name, parameter types), null when none or more than one fits. The class is
        // a hook class (saves of v0.3.0 to v0.3.4) or EA's; a null entry in types is a type this game does not have.
        // A cut name "<Outer>" fits every compiler-made method of Outer, swapped or not: only a hook class says which one.
        public static MethodInfo Resolve(string cls, string name, Type[] types)
        {
            if (cls == null || name == null) return null;
            List<Target> l;
            bool cut = !sByName.TryGetValue(name, out l);
            if (cut && !sAnon.TryGetValue(name, out l)) return null;
            List<Target> of = new List<Target>();
            bool byHook = false;
            foreach (Target t in l)
                if (t.Hooks.Contains(cls)) { if (!byHook) of.Clear(); byHook = true; of.Add(t); }
                else if (!cut && !byHook && t.Owner != null && t.Owner.FullName == cls) of.Add(t);
            Target hit = null;
            int n = 0;
            foreach (Target t in of)
                if (Same(types, t.Types) || Same(types, TypesOf(t.Live))) { hit = t; n++; }
            if (n == 1) return hit.Live;
            // a hook whose own parameter types changed since the release that saved it: its only target with that name
            if (n == 0 && byHook && of.Count == 1 && (types == null || types.Length == of[0].Types.Length)) return of[0].Live;
            return null;
        }

        // ScriptCore.PersistWriter reads DeclaringType, Name, GetParameters and IsGenericMethod, and classifies the object as a
        // method because the class derives from MethodInfo [verified, Steam 1.67 and EA 1.69 IL]. All answers are fixed at
        // construction, so nothing can throw while the save is written.
        public class SavedMethod : MethodInfo
        {
            readonly Type mOwner;
            readonly string mName;
            readonly ParameterInfo[] mParams;
            readonly MethodInfo mLive;

            public SavedMethod(Target t)
            {
                if (t.Owner == null || t.Name == null) throw new ArgumentException("no name");
                mOwner = t.Owner; mName = t.Name; mLive = t.Live;
                mParams = new ParameterInfo[t.Types.Length];
                for (int i = 0; i < mParams.Length; i++)
                {
                    if (t.Types[i] == null) throw new ArgumentException("no type");
                    mParams[i] = new Param(t.Types[i]);
                }
            }

            public override Type DeclaringType { get { return mOwner; } }
            public override Type ReflectedType { get { return mOwner; } }
            public override string Name { get { return mName; } }
            public override ParameterInfo[] GetParameters() { return mParams; }
            public override bool IsGenericMethod { get { return false; } }
            public override Type ReturnType { get { return mLive.ReturnType; } }
#if SELFTEST  // the desktop runtime asks for it, the game's mscorlib does not have it
            public override ICustomAttributeProvider ReturnTypeCustomAttributes { get { return mLive.ReturnTypeCustomAttributes; } }
#endif
            public override MethodInfo GetBaseDefinition() { return mLive.GetBaseDefinition(); }
            public override MethodAttributes Attributes { get { return mLive.Attributes; } }
            public override RuntimeMethodHandle MethodHandle { get { return mLive.MethodHandle; } }
            public override MethodImplAttributes GetMethodImplementationFlags() { return mLive.GetMethodImplementationFlags(); }
            public override object Invoke(object obj, BindingFlags f, Binder b, object[] args, System.Globalization.CultureInfo c) { return mLive.Invoke(obj, f, b, args, c); }
            public override object[] GetCustomAttributes(bool inherit) { return mLive.GetCustomAttributes(inherit); }
            public override object[] GetCustomAttributes(Type type, bool inherit) { return mLive.GetCustomAttributes(type, inherit); }
            public override bool IsDefined(Type type, bool inherit) { return mLive.IsDefined(type, inherit); }
        }

        class Param : ParameterInfo
        {
            readonly Type mType;
            public Param(Type t) { mType = t; }
            public override Type ParameterType { get { return mType; } }
        }
    }
}
// tools/selftest/savenames/run.ts
// mutant: ["second record wins","if (!sByHandle.TryGetValue(m.MethodHandle.Value, out t))","sByHandle.TryGetValue(m.MethodHandle.Value, out t);"]
// mutant: ["second hook not recorded","if (!t.Hooks.Contains(hook)) t.Hooks.Add(hook);","if (t.Hooks.Count == 0) t.Hooks.Add(hook);"]
// mutant: ["hooked method written as it is","return t.Saved;","return m;"]
// mutant: ["write error not counted","catch (Exception) { Errors++; return m; }","catch (Exception) { return m; }"]
// mutant: ["write error loses the method","catch (Exception) { Errors++; return m; }","catch (Exception) { Errors++; return null; }"]
// mutant: ["hook class named in the save","public override Type DeclaringType { get { return mOwner; } }","public override Type DeclaringType { get { return mLive.DeclaringType; } }"]
// mutant: ["hook's parameter types in the save","mParams[i] = new Param(t.Types[i]);","mParams[i] = new Param(TypesOf(t.Live)[i]);"]
// mutant: ["old name by the game's types only","if (Same(types, t.Types) || Same(types, TypesOf(t.Live)))","if (Same(types, t.Types))"]
// mutant: ["name by the hook's types only","if (Same(types, t.Types) || Same(types, TypesOf(t.Live)))","if (Same(types, TypesOf(t.Live)))"]
// mutant: ["any class resolves","t.Owner != null && t.Owner.FullName == cls","t.Owner != null"]
// mutant: ["cut name by the game's class","else if (!cut && !byHook","else if (!byHook"]
// mutant: ["owner of another mod","t.Owner = owner;","t.Owner = m.DeclaringType;"]
// mutant: ["refused hooks not in the line","+ \", refused=\" + Refused",""]
// mutant: ["hook class ignored","if (t.Hooks.Contains(cls))","if (false)"]
// mutant: ["two candidates: the last one","if (n == 1) return hit.Live;","if (n >= 1) return hit.Live;"]
// mutant: ["changed types lost","if (n == 0 && byHook && of.Count == 1 &&","if (false &&"]
// mutant: ["changed types for any class","if (n == 0 && byHook && of.Count == 1 &&","if (n == 0 && of.Count == 1 &&"]
// mutant: ["parameter count ignored","(types == null || types.Length == of[0].Types.Length)","true"]
// mutant: ["cut names not indexed","if (w != t.Name) Index(sAnon, w, t);",""]
// mutant: ["log line counts the session","sHits0 = Hits; sMapped0","sMapped0"]
// mutant: ["empty log line","if ((h | m | u | e) == 0) return null;",""]
