using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // heckledstuck (tuning kHeckledStuck, ON by default, restores EA intent; docs/2140).
    //
    // [verified, decompiled Sim+Heckle / BuffFeelingUnlucky / AlarmManager] Sim+Heckle.Run sets the target's saved Sim.mHeckled
    // (Heckled) and arms a kHeckleCooldown (10 min) alarm owned by the heckler (Actor.AddAlarm); its callback HeckleReset is the only
    // code that clears the flag for a Sim outside a stage show (a show's own Cleanup clears it for the performer on stage). When the
    // heckler's Sim object goes inside the 10 minutes (an NPC heckler leaves and despawns), AlarmManager drops the alarm and the
    // target stays Heckled until its own Sim object is re-created: nobody can heckle it (Heckle's Test refuses a Heckled target) and
    // BuffFeelingUnlucky.ShouldAdd treats it like an Unlucky Sim.
    // Fix (lazy, at the two read sites): before EA's Heckle Definition.Test and BuffFeelingUnlucky.ShouldAdd, a Heckled Sim for whom
    // AlarmManager.Global keeps no HeckleReset timer naming it gets EA's own clear (Heckled = false, what HeckleReset does). A timer
    // of another HeckleReset (the stage show's watch interaction) counts as pending; an unreadable table keeps the flag. The scan
    // runs only for a Sim that is Heckled; after a scan that found a pending reset, not again for that Sim within a sim-minute. All Sims (an EA-intent restoration).
    //
    // Counters: [28628] Heckled cleared, [28629] would (stale flag seen with the runtime switch off: kept), [28630] errors.
    // Check: HeckledStuckChecks.cs.
    public static partial class Fixes
    {
        const int kHkdFixed = 28628, kHkdWould = 28629, kHkdErrors = 28630;
        static readonly FieldInfo sHkdTimers = typeof(AlarmManager).GetField("mTimers", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly Dictionary<ulong, float> sHkdLast = new Dictionary<ulong, float>();

        internal static Type HkdHeckleDef()
        {
            return typeof(Sim.Heckle).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
        }

        static void ApplyHeckledStuck()
        {
            if (!ShortcutOn("heckledstuck")) return;
            if (sHkdTimers == null) { AppliedLog().Add("heckledstuck: AlarmManager.mTimers not found, not patched"); return; }
            Type def = HkdHeckleDef();
            if (def != null)
                Patch(def, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(HkdTestHook), "TestHook", "TestOrig");
            else AppliedLog().Add("heckledstuck: Sim+Heckle+Definition not found, Heckle Test not patched");
            Patch(typeof(BuffFeelingUnlucky), "ShouldAdd", new Type[] { typeof(BuffManager), typeof(MoodAxis), typeof(int) }, typeof(HkdUnluckyHook), "ShouldAddHook", "ShouldAddOrig");
        }

        // Pure (also used by the check): 0 = leave, 1 = stale (clear), from the flag and the timer scan.
        // pendingMine = a Sim+Heckle HeckleReset naming this Sim; pendingOther = any other HeckleReset (stage watch).
        internal static bool HkdStale(bool heckled, bool known, bool pendingMine, bool pendingOther)
        {
            return heckled && known && !pendingMine && !pendingOther;
        }

        // Scan AlarmManager.Global for HeckleReset timers. known = false: the table could not be read.
        internal static void HkdScan(Sim target, out bool known, out bool mine, out bool other)
        {
            known = mine = other = false;
            AlarmManager m = AlarmManager.Global;
            IDictionary timers = m == null || sHkdTimers == null ? null : sHkdTimers.GetValue(m) as IDictionary;
            if (timers == null) return;
            known = true;
            foreach (object v in timers.Values)
            {
                IList list = v as IList;
                if (list == null) continue;
                foreach (object t in list)
                {
                    FieldInfo cbf = t == null ? null : t.GetType().GetField("CallBack", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    Delegate cb = cbf == null ? null : cbf.GetValue(t) as Delegate;
                    if (cb == null || cb.Method.Name != "HeckleReset") continue;
                    Sim.Heckle h = cb.Target as Sim.Heckle;
                    if (h == null) other = true;
                    else if (object.ReferenceEquals(h.Target, target)) mine = true;
                    if (mine) return;
                }
            }
        }

        // The repair at a read site (a Sim with a pending reset is scanned at most once per sim-minute).
        static void HkdRepair(Sim target)
        {
            if (target == null || !target.Heckled) return;
            int[] c = PatchCounters();
            try
            {
                ulong id = target.SimDescription != null ? target.SimDescription.SimDescriptionId : 0UL;
                float now = SimClock.ElapsedTime(TimeUnit.Minutes), last;
                if (sHkdLast.TryGetValue(id, out last) && now - last < 1f && now >= last) return;
                bool known, mine, other;
                HkdScan(target, out known, out mine, out other);
                if (!HkdStale(true, known, mine, other))
                {
                    if (sHkdLast.Count > 256) sHkdLast.Clear();
                    sHkdLast[id] = now; // a pending (or unreadable) reset: look again a sim-minute later at the earliest
                    return;
                }
                sHkdLast.Remove(id);
                if (!ShortcutOn("heckledstuck")) { c[kHkdWould]++; return; } // runtime switch off: EA's flag kept
                target.Heckled = false; // what EA's HeckleReset does
                c[kHkdFixed]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kHkdErrors]++; }
        }

        public class HkdTestHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                HkdRepair(target);
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // Sim+Heckle+Definition.Test
        }

        public class HkdUnluckyHook
        {
            public bool ShouldAddHook(BuffManager bm, MoodAxis axisEffected, int moodValue)
            {
                if (bm != null) HkdRepair(bm.Actor);
                return ShouldAddOrig(bm, axisEffected, moodValue);
            }
            public bool ShouldAddOrig(BuffManager bm, MoodAxis axisEffected, int moodValue) { return false; } // BuffFeelingUnlucky.ShouldAdd
        }
    }
}
