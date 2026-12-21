using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // tunecctor (tuning kTuneCctor, ON by default, restores EA intent; docs/2601). Statics that EA builds in a static
    // constructor from [Tunable] fields keep the C# defaults, so the shipped tuning never reaches them.
    //
    // Mechanism [verified, decompiled Sims3.Gameplay.Tuning.TuningControl + Mono's field icall; seen in game, docs/124
    // §B14 line 670]: TuningControl (TuneAssemblies -> TryMemberData, and the cached TuneObject path) writes every tunable
    // with FieldInfo.SetValue(null, value). For a static field Mono initializes the class first (mono_runtime_class_init in
    // the SetValue icall), so the type's .cctor runs with the code defaults before the first tuned value lands; an array
    // tunable gets a new array object. Whatever the .cctor derived (a jagged array holding the old arrays, a dictionary, a
    // Curve, copied weights) keeps the code values, and nothing in EA's code rebuilds it later [verified, whole-tree search:
    // each derived static is assigned only in its .cctor].
    // Fix: once per session, at the first World.OnWorldLoadStarted (every EA assembly is tuned by then), each derived static
    // is rebuilt from the loaded k-fields with the same construction its .cctor uses:
    //   NpcParty.kPartyTimes                = { kPartyTimesSunday .. kPartyTimesSaturday }
    //   ImprovedProtestSituation.kprotestTimes = { kProtestTimesSunday .. kProtestTimesSaturday }
    //   BotArenaCareer.mTraitChipValues     = kScoutRobotTributeChips[i] -> kScoutRobotTributeChipValues[i], only when the
    //                                         lengths match (else empty, as EA's .cctor)
    //   IdleManager.sDistressIdleFrequency  = { kLow.., kMedium.., kHighPriorityDistressIdleFrequencyInMinutes }
    //   Glass.sAutonomyScore                = new Curve(kAutonomyScoresXValues, kAutonomyScoresYValues)
    //   CatJungleGym k*Activity weights     = kActivityWeights[(int)Activity] (EA's index per activity)
    // A target whose tuned data has the wrong shape (a day without three times, fewer than four weights) is left as EA
    // built it. No EA tuning value changes; only EA's tuned values finally reach the code that reads them. Applies to all
    // Sims (tunables restored, docs/1024). tools/static/tune-cctor-copies lists every .cctor copy of a tunable.
    //
    // Counters: [13710] targets rebuilt, [13711] of them whose value differed from what EA's .cctor built,
    //   [13712] targets left as EA built them (field missing, wrong shape), [13713] errors,
    //   [14330] would: the switch was off at run time when the pass ran (handler in), and a target's .cctor value differed
    //   from the loaded k-fields; the pass then only compares (read-only) and EA's values stay.
    // Check: TuneCctorChecks.cs.
    public static partial class Fixes
    {
        const int kTccRebuilt = 13710, kTccChanged = 13711, kTccKept = 13712, kTccErrors = 13713, kTccWould = 14330;
        const BindingFlags kTccStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static bool sTccDone;
        static string sTccLast = "";
        static readonly string[] kTccDays = { "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" };

        static void ApplyTuneCctor()
        {
            if (!ShortcutOn("tunecctor")) return;
            World.OnWorldLoadStartedEventHandler -= TccWorldLoad;
            World.OnWorldLoadStartedEventHandler += TccWorldLoad;
        }

        static void TccWorldLoad(object sender, EventArgs e)
        {
            if (sTccDone) return;
            sTccDone = true;
            try { TccRebuildAll(ShortcutOn("tunecctor")); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTccErrors]++; }
        }

        static object TccGet(Type t, string f)
        {
            FieldInfo fi = t.GetField(f, kTccStatic);
            return fi == null ? null : fi.GetValue(null);
        }

        static bool TccSet(Type t, string f, object v)
        {
            FieldInfo fi = t.GetField(f, kTccStatic);
            if (fi == null) return false;
            fi.SetValue(null, v);
            return true;
        }

        // Pure: the 7 day arrays as EA's .cctor joins them; null when a day is missing or has fewer than 3 times (EA reads
        // [0], [1] and [2]).
        internal static float[][] TccWeek(float[][] days)
        {
            if (days == null || days.Length != 7) return null;
            foreach (float[] d in days) if (d == null || d.Length < 3) return null;
            return (float[][])days.Clone();
        }

        // Pure: EA's BotArenaCareer .cctor loop (empty when the lengths differ, as EA's). Throws on a duplicate chip, as EA's.
        internal static Dictionary<TraitChipName, int> TccChips(TraitChipName[] chips, int[] values)
        {
            Dictionary<TraitChipName, int> d = new Dictionary<TraitChipName, int>();
            if (chips != null && values != null && chips.Length == values.Length)
                for (int i = 0; i < chips.Length; i++) d.Add(chips[i], values[i]);
            return d;
        }

        internal static bool TccSameWeek(float[][] a, float[][] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (!TccSameArr(a[i], b[i])) return false;
            return true;
        }

        internal static bool TccSameArr(float[] a, float[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // write false (switch off at run time): the same comparisons, nothing set; a target that would change counts as would.
        static void TccRebuildAll(bool write)
        {
            List<string> parts = new List<string>();
            TccOne(parts, "NpcParty.kPartyTimes", delegate (bool w) { return TccWeekOf(typeof(NpcParty), "kPartyTimes", "kPartyTimes", w); }, write);
            TccOne(parts, "ImprovedProtestSituation.kprotestTimes", delegate (bool w) { return TccWeekOf(typeof(ImprovedProtestSituation), "kProtestTimes", "kprotestTimes", w); }, write);
            TccOne(parts, "BotArenaCareer.mTraitChipValues", TccBotArena, write);
            TccOne(parts, "IdleManager.sDistressIdleFrequency", TccIdle, write);
            TccOne(parts, "Glass.sAutonomyScore", TccGlass, write);
            TccOne(parts, "CatJungleGym weights", TccJungleGym, write);
            sTccLast = (write ? "" : "switch off, nothing set: ") + string.Join("; ", parts.ToArray());
            DiagLine("tunecctor: " + sTccLast);
        }

        // 1 = rebuilt and changed (or would change), 0 = same values, -1 = left as EA built it.
        delegate int TccStep(bool write);

        static void TccOne(List<string> parts, string name, TccStep step, bool write)
        {
            int[] c = PatchCounters();
            try
            {
                int r = step(write);
                if (r < 0) { c[kTccKept]++; parts.Add(name + " kept"); return; }
                if (!write) { if (r > 0) c[kTccWould]++; parts.Add(name + (r > 0 ? " would rebuild (tuned values differ)" : " same")); return; }
                c[kTccRebuilt]++;
                if (r > 0) c[kTccChanged]++;
                parts.Add(name + (r > 0 ? " rebuilt (tuned values differ)" : " rebuilt (same)"));
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { c[kTccErrors]++; parts.Add(name + " error " + ex.GetType().Name); }
        }

        static int TccWeekOf(Type t, string prefix, string target, bool write)
        {
            float[][] days = new float[7][];
            for (int i = 0; i < 7; i++) days[i] = TccGet(t, prefix + kTccDays[i]) as float[];
            float[][] week = TccWeek(days);
            float[][] old = TccGet(t, target) as float[][];
            if (week == null || old == null) return -1;
            bool same = TccSameWeek(old, week);
            if (!write) return same ? 0 : 1;
            return TccSet(t, target, week) ? (same ? 0 : 1) : -1;
        }

        static int TccBotArena(bool write)
        {
            Type t = typeof(BotArenaCareer);
            Dictionary<TraitChipName, int> old = TccGet(t, "mTraitChipValues") as Dictionary<TraitChipName, int>;
            if (old == null) return -1;
            Dictionary<TraitChipName, int> d = TccChips(TccGet(t, "kScoutRobotTributeChips") as TraitChipName[], TccGet(t, "kScoutRobotTributeChipValues") as int[]);
            bool same = d.Count == old.Count;
            if (same) foreach (KeyValuePair<TraitChipName, int> kv in d) { int v; if (!old.TryGetValue(kv.Key, out v) || v != kv.Value) { same = false; break; } }
            if (!write) return same ? 0 : 1;
            return TccSet(t, "mTraitChipValues", d) ? (same ? 0 : 1) : -1;
        }

        static int TccIdle(bool write)
        {
            Type t = typeof(IdleManager);
            object lo = TccGet(t, "kLowPriorityDistressIdleFrequencyInMinutes"), med = TccGet(t, "kMediumPriorityDistressIdleFrequencyInMinutes"), hi = TccGet(t, "kHighPriorityDistressIdleFrequencyInMinutes");
            float[] old = TccGet(t, "sDistressIdleFrequency") as float[];
            if (!(lo is float) || !(med is float) || !(hi is float) || old == null) return -1;
            float[] a = new float[3] { (float)lo, (float)med, (float)hi };
            bool same = TccSameArr(old, a);
            if (!write) return same ? 0 : 1;
            return TccSet(t, "sDistressIdleFrequency", a) ? (same ? 0 : 1) : -1;
        }

        static int TccGlass(bool write)
        {
            Type t = typeof(Glass);
            float[] x = TccGet(t, "kAutonomyScoresXValues") as float[], y = TccGet(t, "kAutonomyScoresYValues") as float[];
            if (x == null || y == null || x.Length != y.Length || x.Length == 0) return -1;
            // EA's .cctor value is the curve of the code defaults; the tuned arrays are other objects only when tuning wrote them
            bool same = TccSameArr(x, new float[3] { 1f, 0.5f, 0.25f }) && TccSameArr(y, new float[3] { 0f, 0.25f, 0.8f });
            if (!write) return same ? 0 : 1;
            return TccSet(t, "sAutonomyScore", new Curve(x, y)) ? (same ? 0 : 1) : -1;
        }

        static int TccJungleGym(bool write)
        {
            Type t = typeof(CatJungleGym);
            float[] w = TccGet(t, "kActivityWeights") as float[];
            Type data = t.GetNestedType("ActivityWeightedData", BindingFlags.Public | BindingFlags.NonPublic);
            if (w == null || w.Length < 4 || data == null) return -1;
            FieldInfo act = data.GetField("Activity", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo wt = data.GetField("ActivityWeight", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (act == null || wt == null) return -1;
            int n = 0; bool changed = false;
            foreach (FieldInfo f in t.GetFields(kTccStatic))
            {
                if (f.FieldType != data) continue;
                object o = f.GetValue(null);
                if (o == null) continue;
                int i = Convert.ToInt32(act.GetValue(o));
                if (i < 0 || i >= w.Length) continue;
                if ((float)wt.GetValue(o) != w[i]) changed = true;
                if (write) wt.SetValue(o, w[i]);  // EA's .cctor: new ActivityWeightedData(activity, part, kActivityWeights[(int)activity])
                n++;
            }
            return n == 0 ? -1 : changed ? 1 : 0;
        }
    }
}
