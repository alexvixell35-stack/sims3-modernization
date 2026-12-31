using System;
using System.Collections.Generic;
using System.Reflection;

namespace Ts3Fixes
{
    // swapdelegates (docs/576 §1, ON by default: it repairs a fault of our own swaps, like savedstacks): a saved delegate to
    // a swapped method comes back null, so EA drops the alarm or callback that held it, with every switch off.
    //
    // The save path [verified, ScriptCore decompiled]: DelegateFormatter.Write / MulticastDelegateFormatter.Write store
    // (Target, Method); PersistWriter's MethodInst case writes Method.DeclaringType, Method.Name and the parameter types.
    // MonoMethod.DeclaringType reads the native method's class (MonoMethodInfo.get_method_info -> parent), and SwapMethod
    // copies the hook's class word into the target (the body's tokens resolve through it), so the save names the hook class
    // with the original method name. PersistReader's MethodInst case resolves the class through PersistedClass ->
    // Persist.GetTypeByUnqualifiedName and calls type.GetMethod(name, all | FlattenHierarchy | ExactBinding, types): the hook
    // class has no method of that name (unless it derives from the game class), so the MethodInfo is null, the formatter's
    // Precreate returns null and AlarmManager.Read drops the alarm. Seen: TrickOrTreatSituation.SendNPCTrickOrTreaters
    // (Spooky Day NPC trick-or-treaters), NpcSeasonalPartyManager.ScheduleNpcParty; the full list is docs/576 §1.
    //
    // Fix: EA's own class remap. Persist.GetTypeByUnqualifiedName asks Persist.TypeFound, and the game's handler
    // (Simulator.TypeFoundHandler, registered in Simulator's static ctor) replaces a found type by
    // ScriptProxy.SubstituteClass(FullName), the table ScriptProxy.SetLogicReplacement fills. Each hook class whose swaps all
    // target one game class, and that has no methods besides its hook/stub pairs, is mapped to that game class: the reader
    // then finds the target under its own name, which runs our hook as before the save. The same lookup fixes a saved stack
    // frame in a hook body (it resumes in that body, the one it was saved in). A hook class with targets in two classes or
    // with other methods (helpers, anonymous methods, its own callbacks, which saves name by the hook class) is left alone and
    // listed by SwapDelegatesCheck. Nothing is written differently; saves made without our package are not touched.
    // Counters [2687] hook classes mapped, [2688] hook classes left alone (two owners or other methods).
    public static partial class Fixes
    {
        static readonly Dictionary<Type, List<Type>> sSdOwners = new Dictionary<Type, List<Type>>();
        static readonly Dictionary<Type, List<IntPtr>> sSdOwn = new Dictionary<Type, List<IntPtr>>();
        static readonly Dictionary<Type, string> sSdState = new Dictionary<Type, string>();  // hook -> "mapped Owner" / reason
        // docs/576 §1b: kept up to date per class. Counting all classes again at every swap (and once per class at world load) was
        // quadratic: 7 s at startup and 11 s after a world load with 5,168 swaps.
        static readonly Dictionary<Type, int> sSdExtra = new Dictionary<Type, int>();  // hook -> methods besides its pairs, as last counted
        static int sSdMapped, sSdLeft;

        // Patch calls this for every swap that went in: owner = the target's class before the swap.
        static readonly List<KeyValuePair<Type, MethodInfo>> sSdTargets = new List<KeyValuePair<Type, MethodInfo>>();  // (hook, target)

        static void SdRecord(Type hook, Type owner, MethodInfo target, MethodBase replacement, MethodBase stub)
        {
            try
            {
                if (hook == null || owner == null) return;
                if (target != null) sSdTargets.Add(new KeyValuePair<Type, MethodInfo>(hook, target));
                List<Type> o;
                if (!sSdOwners.TryGetValue(hook, out o)) { o = new List<Type>(); sSdOwners[hook] = o; }
                if (!o.Contains(owner)) o.Add(owner);
                List<IntPtr> own;
                if (!sSdOwn.TryGetValue(hook, out own)) { own = new List<IntPtr>(); sSdOwn[hook] = own; }
                if (replacement != null) own.Add(replacement.MethodHandle.Value);
                if (stub != null) own.Add(stub.MethodHandle.Value);
                sSdExtra.Remove(hook);  // its pairs changed: count again
                SdSync(hook);
            }
            catch (Exception) { PatchCounters()[2688]++; }
        }

        // Whether a hook class may stand for its game class in a save: one owner, no methods of its own besides the pairs.
        internal static bool SdEligible(int owners, int extraMethods)
        {
            return owners == 1 && extraMethods == 0;
        }

        static int SdExtra(Type hook, List<IntPtr> own)
        {
            int n = 0;
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            foreach (MethodInfo m in hook.GetMethods(all))
                if (!own.Contains(m.MethodHandle.Value)) n++;
            return n;
        }

        static void SdSync(Type hook)
        {
            List<Type> owners = sSdOwners[hook];
            int extra;
            if (!sSdExtra.TryGetValue(hook, out extra)) { extra = SdExtra(hook, sSdOwn[hook]); sSdExtra[hook] = extra; }
            bool on = ShortcutOn("swapdelegates");
            bool map = on && SdEligible(owners.Count, extra);
            // self = no remap (Simulator.TypeFoundHandler returns false when the name is unchanged)
            ScriptCore.ScriptProxy.SetLogicReplacement(hook.FullName, map ? owners[0].FullName : hook.FullName);
            string before;
            if (sSdState.TryGetValue(hook, out before)) SdCount(before, -1);
            string now = map ? "mapped " + owners[0].FullName
                : !on ? "off" : owners.Count != 1 ? "left alone: " + owners.Count + " owners" : "left alone: " + extra + " other methods";
            sSdState[hook] = now;
            SdCount(now, 1);
            int[] c = PatchCounters();
            c[2687] = sSdMapped; c[2688] = sSdLeft;
        }

        // "mapped ..." and "left alone: ..." are counted, "off" is not.
        static void SdCount(string state, int n)
        {
            if (state[0] == 'm') sSdMapped += n; else if (state[0] == 'l') sSdLeft += n;
        }

        // World load (Instantiator): the tuning is read by now; re-apply the table so a tuning change takes effect for the
        // next load.
        public static void SwapDelegatesWorldLoad()
        {
            try { foreach (Type h in new List<Type>(sSdOwners.Keys)) SdSync(h); }
            catch (Exception) { PatchCounters()[2688]++; }
        }

        // What the save reader resolves for a method the writer saw as (declaringType, name, types): the reader's own lookup,
        // with the class remapped (on) or as written (off).
        internal static MethodInfo SdRead(Type written, Type remapped, string name, Type[] types)
        {
            Type t = remapped ?? written;
            if (t == null || name == null) return null;
            try
            {
                return t.GetMethod(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic
                    | BindingFlags.FlattenHierarchy | BindingFlags.ExactBinding, null, types, null);
            }
            catch (Exception) { return null; }
        }

        static Type[] SdTypes(MethodInfo m)
        {
            ParameterInfo[] ps = m.GetParameters();
            Type[] r = new Type[ps.Length];
            for (int i = 0; i < ps.Length; i++) r[i] = ps[i].ParameterType;
            return r;
        }

        // One save/load round of a delegate's method as PersistWriter/PersistReader do it: true when the reader gets the same
        // method back. remap = the class the live lookup returns for the written class (Persist.GetTypeByUnqualifiedName).
        internal static bool SdRoundTrip(MethodInfo m, bool useRemap, out string written)
        {
            written = "";
            if (m == null) return false;
            Type decl = m.DeclaringType;
            written = (decl == null ? "?" : decl.FullName) + "::" + m.Name;
            Type remap = null;
            if (useRemap && decl != null)
            {
                Type live = ScriptCore.Persist.GetTypeByUnqualifiedName(decl.FullName);
                if (live != null && live != decl) remap = live;
            }
            MethodInfo back = SdRead(decl, remap, m.Name, SdTypes(m));
            return back != null && back.MethodHandle.Value == m.MethodHandle.Value;
        }
    
        // SwapDelegatesCheck run: every swapped target saved and read back as a delegate's method, the way the save does it.
        //   Off: the class is written and resolved as the hook class (EA's path today). On: the live lookup remaps it.
        //   Control: a method that is not swapped (AlarmManager.AddAlarm itself) round-trips both ways.
        //   Lists the targets that still fail with the switch on (their hook class is left alone) and whether EA passes
        //   them as a delegate (docs/576 §1 table).
        public static object SwapDelegatesCheck(string what)
        {
            string counters = "counters: [2687] hook classes mapped=" + PatchCounters()[2687] + ", [2688] left alone=" + PatchCounters()[2688];
            MethodInfo ctl = typeof(Sims3.Gameplay.Utilities.AlarmManager).GetMethod("AddAlarm", new Type[] { typeof(float), typeof(Sims3.Gameplay.Utilities.TimeUnit), typeof(Sims3.Gameplay.Utilities.AlarmTimerCallback), typeof(string), typeof(Sims3.Gameplay.Utilities.AlarmType), typeof(Sims3.Gameplay.Utilities.IAlarmOwner) });
            string missing = (ctl == null ? "AlarmManager.AddAlarm " : "") + (sSdTargets.Count == 0 ? "no swaps recorded" : "");
            missing = missing.Trim();
            if (what == "result")
            {
                List<string> left = new List<string>();
                foreach (KeyValuePair<Type, string> kv in sSdState) if (!kv.Value.StartsWith("mapped")) left.Add(kv.Key.Name + " (" + kv.Value + ")");
                return SaveNames.Line() + "; " + counters + "; members found=" + (missing.Length == 0) + "; left alone: " + string.Join(", ", left.ToArray());
            }
            if (what != "run") return "swapdelegates <run|result>";
            bool on = ShortcutOn("swapdelegates");
            SwapDelegatesWorldLoad();  // the table follows the switch now
            string w; List<MethodInfo> swapped = new List<MethodInfo>();
            foreach (KeyValuePair<Type, MethodInfo> kv in sSdTargets) swapped.Add(kv.Value);
            string readBack = SnReadBack(swapped, delegate(MethodInfo m) { string n; return SdRoundTrip(m, true, out n) ? null : n; });
            // the reported pair: TrickOrTreatSituation.SendNPCTrickOrTreaters when it is swapped, else the first target
            MethodInfo probe = typeof(Sims3.Gameplay.Situations.TrickOrTreatSituation).GetMethod("SendNPCTrickOrTreaters", BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (probe == null && sSdTargets.Count > 0) probe = sSdTargets[0].Value;
            bool fixedNow = SdRoundTrip(probe, true, out w);
            string probeName = w;
            bool ctlOk = SdRoundTrip(ctl, true, out w) && SdRoundTrip(ctl, false, out w);
            return "swapdelegates check (switch " + (on ? "on" : "off") + "): saved delegate to " + probeName + " read back=" + fixedNow
                + "; " + readBack
                + "; control: unswapped AlarmManager.AddAlarm read back=" + ctlOk + "; controls ok=" + ctlOk
                + "; verdict: " + GlVerdict(on, fixedNow, ctlOk, missing.Length == 0) + "; " + counters + "; members found=" + (missing.Length == 0);
        }
    }
}
