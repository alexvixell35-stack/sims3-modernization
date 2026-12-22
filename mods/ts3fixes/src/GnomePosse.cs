using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // gnomeposse, gnomepossedelay (tuning kGnomePosse / kGnomePosseDelay, ON by default, restore EA intent; docs/2127).
    //
    // [verified, decompiled MagicGnome] MagicGnome.OnStartup arms the "posse up" roll once: "if (sPosseUpAlarm == invalid)
    // sPosseUpAlarm = AddAlarm(kPosseUpCooldown + rnd(-0.5, 0.5) days, PosseUp, AlwaysPersisted)". PosseUp always ends by
    // arming itself again on the home lot (AlwaysPersisted): a saved, self-renewing chain. sPosseUpAlarm is a plain static
    // (sSpawnToddlerAlarm, one line above it, is [PersistableStatic]), and nothing ever removes a chain.
    //   gnomeposse: after a game restart the static is invalid while the saved chain lives, so the first gnome to start up
    //     adds another chain: one more per play session, for good. Fix: when a world has loaded, the alarms whose callback
    //     is MagicGnome.PosseUp are listed (global and lot alarm managers); one is kept and its handle stored, the rest are
    //     removed with EA's RemoveAlarm. The static is reset at world quit (a handle of another save blocks the first arm).
    //   gnomepossedelay: PosseUp re-arms with kChancePosseUp (shipped 1.0, the roll's chance) as the delay in days, where
    //     the first arm uses kPosseUpCooldown (shipped 3, "Number of days until we should try to posse up again"): 0.5 to
    //     1.5 days instead of 2.5 to 3.5, and every roll is a gathering. Fix: after EA's PosseUp, the new alarm is moved by (kPosseUpCooldown - kChancePosseUp) days, so
    //     the delay is kPosseUpCooldown plus EA's own random part. No tuning value is changed.
    //
    // Counters: [47030] gnomeposse would, [47031] load steps that put the chain in step, [47032] extra chains removed,
    // [47033] static reset at quit, [47034] errors; [47036] gnomepossedelay would, [47037] re-arms moved to the cooldown,
    // [47038] errors.
    public static partial class Fixes
    {
        const int kGpWould = 47030, kGpSynced = 47031, kGpRemoved = 47032, kGpQuit = 47033, kGpErrors = 47034;
        const int kGpdWould = 47036, kGpdMoved = 47037, kGpdErrors = 47038;
        static readonly FieldInfo sGpAlarm = typeof(MagicGnome).GetField("sPosseUpAlarm", kStaticAll);
        static readonly FieldInfo sGpCooldown = typeof(MagicGnome).GetField("kPosseUpCooldown", kStaticAll);
        static readonly FieldInfo sGpChance = typeof(MagicGnome).GetField("kChancePosseUp", kStaticAll);
        static readonly MethodInfo sGpPosseUp = typeof(MagicGnome).GetMethod("PosseUp", kStaticAll, null, Type.EmptyTypes, null);
        static readonly FieldInfo sGpTimers = typeof(AlarmManager).GetField("mTimers", kInstAll);
        static readonly Type sGpTimerType = typeof(AlarmManager).GetNestedType("Timer", BindingFlags.NonPublic);
        static readonly FieldInfo sGpCallBack = sGpTimerType == null ? null : sGpTimerType.GetField("CallBack", kInstAll);
        static bool sGpHooked;
        static int[] sGpC0, sGpdC0;
        static int sGpStage, sGpdStage, sGpBase;
        static readonly List<AlarmHandle> sGpAdded = new List<AlarmHandle>();  // forced check: chains it added (global manager)
        static AlarmHandle sGpdBefore = AlarmHandle.kInvalidHandle;

        struct GpChain { public AlarmManager Mgr; public AlarmHandle Handle; }

        static void ApplyGnomePosse()
        {
            bool dedupe = ShortcutOn("gnomeposse"), delay = ShortcutOn("gnomepossedelay");
            if (!dedupe && !delay) return;
            if (sGpAlarm == null || sGpPosseUp == null || sGpTimers == null || sGpCallBack == null || sGpCooldown == null || sGpChance == null)
            {
                AppliedLog().Add("gnomeposse: not found: MagicGnome.sPosseUpAlarm / PosseUp / tunables or AlarmManager.mTimers (EA's code stays)");
                return;
            }
            if (delay) Patch(typeof(MagicGnome), "PosseUp", Type.EmptyTypes, typeof(GpPosseHook), "PosseHook", "PosseOrig");
            if (!dedupe || sGpHooked) return;
            sGpHooked = true;
            World.OnWorldLoadFinishedEventHandler += GpWorldLoaded;
            World.OnWorldQuitEventHandler += GpWorldQuit;
        }

        // Pure (also used by the checks).
        internal static int GpExtra(int chains) { return chains > 1 ? chains - 1 : 0; }
        // 1: the delay fits the chance (EA's bug), 2: it fits the cooldown, 0: neither, or both (tunings too close to tell).
        internal static int GpdRead(float days, float cooldownDays, float chance)
        {
            bool byChance = Math.Abs(days - chance) <= 0.51f, byCooldown = Math.Abs(days - cooldownDays) <= 0.51f;
            return byChance == byCooldown ? 0 : byChance ? 1 : 2;
        }
        internal static float GpdShift(float cooldownDays, float chance) { return cooldownDays > chance ? cooldownDays - chance : 0f; }

        static List<AlarmManager> GpManagers()
        {
            List<AlarmManager> list = new List<AlarmManager>();
            if (AlarmManager.Global != null) list.Add(AlarmManager.Global);
            ICollection lots = LotManager.AllLots;
            if (lots != null)
                foreach (object o in lots)
                {
                    Lot lot = o as Lot;
                    AlarmManager m = lot == null ? null : lot.AlarmManager;
                    if (m != null && !list.Contains(m)) list.Add(m);
                }
            return list;
        }

        static bool GpIsPosse(object timer)
        {
            Delegate cb = timer == null ? null : sGpCallBack.GetValue(timer) as Delegate;
            // By method handle: the swap of PosseUp copies the hook's class into the method, so DeclaringType is no longer MagicGnome.
            return cb != null && cb.Method.MethodHandle.Value == sGpPosseUp.MethodHandle.Value;
        }

        // Every live alarm whose callback is MagicGnome.PosseUp.
        static List<GpChain> GpCollect()
        {
            List<GpChain> found = new List<GpChain>();
            foreach (AlarmManager m in GpManagers())
            {
                IDictionary timers = sGpTimers.GetValue(m) as IDictionary;
                if (timers == null) continue;
                foreach (DictionaryEntry e in timers)
                {
                    IList list = e.Value as IList;
                    if (list == null) continue;
                    foreach (object t in list)
                    {
                        if (!GpIsPosse(t)) continue;
                        GpChain c = new GpChain(); c.Mgr = m; c.Handle = (AlarmHandle)e.Key;
                        found.Add(c);
                        break;
                    }
                }
            }
            return found;
        }

        // The load step. Returns what it did (for the check's line).
        static string GpDedupe()
        {
            List<GpChain> chains = GpCollect();
            if (chains.Count == 0) return "no chain";
            AlarmHandle cur = (AlarmHandle)sGpAlarm.GetValue(null);
            int extra = GpExtra(chains.Count);
            if (extra == 0 && cur == chains[0].Handle) return "in step";
            if (!ShortcutOn("gnomeposse")) { PatchCounters()[kGpWould]++; return chains.Count + " chains left"; }
            for (int i = 1; i < chains.Count; i++) { chains[i].Mgr.RemoveAlarm(chains[i].Handle); PatchCounters()[kGpRemoved]++; }
            sGpAlarm.SetValue(null, chains[0].Handle);
            PatchCounters()[kGpSynced]++;
            return "kept 1 of " + chains.Count + " chains";
        }

        static void GpWorldLoaded(object sender, EventArgs e)
        {
            try { GpDedupe(); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGpErrors]++; }
        }

        static void GpWorldQuit(object sender, EventArgs e)
        {
            try
            {
                if ((AlarmHandle)sGpAlarm.GetValue(null) == AlarmHandle.kInvalidHandle) return;
                if (!ShortcutOn("gnomeposse")) { PatchCounters()[kGpWould]++; return; }
                sGpAlarm.SetValue(null, AlarmHandle.kInvalidHandle);
                PatchCounters()[kGpQuit]++;
            }
            catch (Exception) { PatchCounters()[kGpErrors]++; }
        }

        // The alarm manager that holds PosseUp's new alarm `h` (EA arms it on the active household's home lot).
        static AlarmManager GpdOwner(AlarmHandle h)
        {
            List<AlarmManager> cand = new List<AlarmManager>();
            Household hh = Household.ActiveHousehold;
            if (hh != null && hh.LotHome != null && hh.LotHome.AlarmManager != null) cand.Add(hh.LotHome.AlarmManager);
            if (AlarmManager.Global != null && !cand.Contains(AlarmManager.Global)) cand.Add(AlarmManager.Global);
            foreach (AlarmManager m in cand)
            {
                IDictionary timers = sGpTimers.GetValue(m) as IDictionary;
                IList list = timers == null || !timers.Contains(h) ? null : timers[h] as IList;
                if (list == null) continue;
                foreach (object t in list) if (GpIsPosse(t)) return m;
            }
            return null;
        }

        static void GpdAfterPosse()
        {
            try
            {
                AlarmHandle h = (AlarmHandle)sGpAlarm.GetValue(null);
                float shift = GpdShift((float)sGpCooldown.GetValue(null), (float)sGpChance.GetValue(null));
                if (h == AlarmHandle.kInvalidHandle || shift <= 0f) return;
                if (!ShortcutOn("gnomepossedelay")) { PatchCounters()[kGpdWould]++; return; }
                AlarmManager m = GpdOwner(h);
                if (m == null) { PatchCounters()[kGpdErrors]++; return; }
                m.UpdateAlarmTime(h, shift, TimeUnit.Days);
                PatchCounters()[kGpdMoved]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGpdErrors]++; }
        }

        // MagicGnome.PosseUp (an alarm callback). EA's body runs unchanged, then its new alarm is moved to the cooldown.
        public class GpPosseHook
        {
            public static void PosseHook() { PosseOrig(); GpdAfterPosse(); }
            public static void PosseOrig() { } // receives MagicGnome.PosseUp's original body
        }

        static AlarmHandle GpAddChain()
        {
            AlarmTimerCallback cb = (AlarmTimerCallback)Delegate.CreateDelegate(typeof(AlarmTimerCallback), sGpPosseUp);
            return AlarmManager.Global.AddAlarm((float)sGpCooldown.GetValue(null), TimeUnit.Days, cb, "PosseUpAlarm", AlarmType.AlwaysPersisted, null);
        }

        static void GpForceEnd()
        {
            foreach (AlarmHandle h in sGpAdded) if (AlarmManager.Global != null) AlarmManager.Global.RemoveAlarm(h);
            sGpAdded.Clear();
            List<GpChain> left = GpCollect();
            sGpAlarm.SetValue(null, left.Count > 0 ? left[0].Handle : AlarmHandle.kInvalidHandle);
            sGpStage = 0;
        }

        // GnomePosseCheck run|result|setup|trigger|read|end.
        //   setup / trigger / read: the forced repro (gnomeposse-force). setup adds PosseUp alarms the way OnStartup does
        //     (same callback, name, delay and type) until two chains are live, and clears the static (the state after a
        //     restart and one gnome's OnStartup); trigger runs the load step; read counts the chains (BROKEN: more than
        //     one; FIXED: one) and removes the ones the step added.
        public static object GnomePosseCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("gnomeposse");
            string sw = "switch " + (on ? "on" : "off");
            string counters = "would 47030=" + c[kGpWould] + ", fixed 47031=" + c[kGpSynced] + ", removed 47032=" + c[kGpRemoved] + ", quit 47033=" + c[kGpQuit]
                + ", errors 47034=" + c[kGpErrors];
            try
            {
                if (what == "result")
                {
                    string line = "gnomeposse result (" + sw + "): " + counters;
                    DiagLine(line);
                    return line;
                }
                bool found = sGpAlarm != null && sGpPosseUp != null && sGpTimers != null && sGpCallBack != null && sGpCooldown != null && sGpChance != null;
                if (what == "run")
                {
                    bool rows = GpExtra(0) == 0 && GpExtra(1) == 0 && GpExtra(3) == 2;
                    return "gnomeposse check (" + sw + "): rows=" + rows + "; live: chains " + (found ? GpCollect().Count.ToString() : "?") + "; handlers=" + sGpHooked
                        + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
                }
                if (!found || AlarmManager.Global == null) return "gnomeposse force " + what + " refused: MagicGnome or AlarmManager members not found";
                if (what == "end") { GpForceEnd(); return "gnomeposse force end: added chains removed"; }
                if (what == "setup")
                {
                    GpForceEnd();
                    sGpBase = GpCollect().Count;
                    while (GpCollect().Count < 2 && sGpAdded.Count < 2) sGpAdded.Add(GpAddChain());
                    int n = GpCollect().Count;
                    if (n < 2) { GpForceEnd(); return "gnomeposse force setup failed: " + n + " chains after adding"; }
                    sGpAlarm.SetValue(null, AlarmHandle.kInvalidHandle);
                    sGpC0 = (int[])c.Clone();
                    sGpStage = 1;
                    return "gnomeposse force setup, " + sw + ": " + n + " PosseUp chains live (" + sGpBase + " in the save, " + sGpAdded.Count + " added as OnStartup adds them), static cleared";
                }
                if (what == "trigger")
                {
                    if (sGpStage != 1) return "gnomeposse force trigger refused: run setup first";
                    string did = GpDedupe();
                    sGpStage = 2;
                    return "gnomeposse force trigger, " + sw + ": load step: " + did;
                }
                if (what == "read")
                {
                    if (sGpStage != 2) return "gnomeposse force read refused: run setup and trigger first";
                    int n = GpCollect().Count;
                    int would = c[kGpWould] - sGpC0[kGpWould], synced = c[kGpSynced] - sGpC0[kGpSynced], err = c[kGpErrors] - sGpC0[kGpErrors];
                    string verdict = n > 1 ? "BROKEN" : on && n == 1 && synced > 0 ? "FIXED" : "NOBUG";
                    GpForceEnd();
                    return "gnomeposse force (" + sw + "): PosseUp chains " + n + "; deltas would 47030=" + would + ", fixed 47031=" + synced + ", errors 47034=" + err
                        + "; verdict: " + verdict;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { c[kGpErrors]++; return "gnomeposse " + what + " error " + e.GetType().Name + ": " + e.Message; }
            return "gnomeposse <run|result|setup|trigger|read|end>";
        }

        // GnomePosseDelayCheck run|result|setup|trigger|read.
        //   setup / trigger / read: the forced repro (gnomepossedelay-force). setup notes the static; trigger calls EA's
        //     PosseUp (the swapped method) once; read: the days left on the alarm it armed (BROKEN: within 0.5 of
        //     the chance, used as the delay; FIXED: within 0.5 of the cooldown), then that alarm is removed and the static put back.
        public static object GnomePosseDelayCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("gnomepossedelay");
            string sw = "switch " + (on ? "on" : "off");
            string counters = "would 47036=" + c[kGpdWould] + ", fixed 47037=" + c[kGpdMoved] + ", errors 47038=" + c[kGpdErrors];
            try
            {
                if (what == "result")
                {
                    string line = "gnomepossedelay result (" + sw + "): " + counters;
                    DiagLine(line);
                    return line;
                }
                if (what == "run")
                {
                    bool rows = GpdShift(1f, 0.1f) > 0.89f && GpdShift(1f, 0.1f) < 0.91f && GpdShift(0.1f, 0.1f) == 0f && GpdShift(0.05f, 0.1f) == 0f
                        && GpdShift(3f, 1f) == 2f && GpdRead(1.4f, 3f, 1f) == 1 && GpdRead(2.6f, 3f, 1f) == 2 && GpdRead(2f, 3f, 1f) == 0 && GpdRead(1.2f, 1.5f, 1f) == 0;
                    return "gnomepossedelay check (" + sw + "): rows=" + rows + "; hooks=" + EpSwapCount(typeof(GpPosseHook)) + "/1; verdict: "
                        + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
                }
                if (sGpAlarm == null || sGpPosseUp == null || sGpTimers == null || sGpCallBack == null) return "gnomepossedelay force " + what + " refused: MagicGnome or AlarmManager members not found";
                if (what == "setup")
                {
                    if (Household.ActiveHousehold == null || Household.ActiveHousehold.LotHome == null) return "gnomepossedelay force setup refused: no active household with a home lot";
                    if (EpSwapCount(typeof(GpPosseHook)) != 1) return "gnomepossedelay force setup refused: PosseUp is not swapped (the switch was off at load)";
                    sGpdBefore = (AlarmHandle)sGpAlarm.GetValue(null);
                    sGpdC0 = (int[])c.Clone();
                    sGpdStage = 1;
                    return "gnomepossedelay force setup, " + sw + ": static noted, EA's PosseUp ready";
                }
                if (what == "trigger")
                {
                    if (sGpdStage != 1) return "gnomepossedelay force trigger refused: run setup first";
                    sGpPosseUp.Invoke(null, null);
                    sGpdStage = 2;
                    return "gnomepossedelay force trigger, " + sw + ": EA's PosseUp ran and armed itself again";
                }
                if (what == "read")
                {
                    if (sGpdStage != 2) return "gnomepossedelay force read refused: run setup and trigger first";
                    AlarmHandle h = (AlarmHandle)sGpAlarm.GetValue(null);
                    AlarmManager m = GpdOwner(h);
                    float days = m == null ? -1f : m.GetTimeLeft(h, TimeUnit.Days);
                    int would = c[kGpdWould] - sGpdC0[kGpdWould], moved = c[kGpdMoved] - sGpdC0[kGpdMoved], err = c[kGpdErrors] - sGpdC0[kGpdErrors];
                    int fits = m == null ? 0 : GpdRead(days, (float)sGpCooldown.GetValue(null), (float)sGpChance.GetValue(null));
                    string verdict = fits == 1 && would > 0 ? "BROKEN" : on && fits == 2 && moved > 0 ? "FIXED" : "NOBUG";
                    if (m != null) m.RemoveAlarm(h);
                    sGpAlarm.SetValue(null, sGpdBefore);
                    sGpdStage = 0;
                    return "gnomepossedelay force (" + sw + "): next PosseUp in " + days.ToString("0.00") + " days; deltas would 47036=" + would + ", fixed 47037=" + moved
                        + ", errors 47038=" + err + "; verdict: " + verdict;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { c[kGpdErrors]++; return "gnomepossedelay " + what + " error " + e.GetType().Name + ": " + e.Message; }
            return "gnomepossedelay <run|result|setup|trigger|read>";
        }
    }
}
