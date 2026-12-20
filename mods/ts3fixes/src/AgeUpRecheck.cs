using System;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;

namespace Ts3Fixes
{
    // ageuprecheck / ageuprecheckhh (tunings kAgeUpRecheck / kAgeUpRecheckHousehold, off by default; docs/2190). EA bug fix
    // in aging.
    //
    // [verified, decompiled] AgingManager.DayPassedCallback (00:06 each day) arms AgingState.AgeTransitionWithoutCakeAlarm
    // only when SimIsOldEnoughToTransition says the Sim's stage is over: a repeating alarm the same evening for a child, teen
    // or adult (the "birthday without a cake" age-up), a 12-24 h alarm for an elder past the elder minimum (death of old
    // age). The callback (AgingState.AgeTransitionWithoutCakeCallback -> AgingManager.AgeTransitionWithoutCake ->
    // AgeUp.Execute or Kill) never looks at the Sim's age again. EA's age rewinds that land between the two leave the alarm
    // armed: Ambrosia (AgingState.ResetAndExtendAgingStage), gourmet food, Blessed sarcophagus sleep, mud bath, lemonade
    // (AgingState.ExtendAgingState) and the Fountain of Youth (writes AgingYearsSinceLastAgeTransition). So a Sim who eats
    // Ambrosia on the birthday still ages up that evening (the transition then sets the progress to 0, so the rewind is
    // lost), and an elder fed Ambrosia after the death alarm is armed still dies of old age. EA's own life fruit
    // (Ingredient.LifeFruitEatEffects) calls CancelAgingAlarmsForSim before it extends: the rewind is meant to stop today's
    // transition.
    // Fix: when the alarm fires and the Sim is no longer old enough (child to adult: progress below
    // GetCurrentAgingStageLength; elder: progress below the elder minimum plus extension, EA's first test in
    // SimIsCloseToAging), EA's CancelAgingAlarmsForSim runs (as life fruit does) and the transition is skipped. The next
    // DayPassedCallback arms a new alarm when the Sim is old enough again. Anything unexpected (no manager, no description,
    // EA's undefined progress -1, NaN, a reflection miss, an exception) runs EA's callback unchanged. The alarms are saved
    // data, so household, selected and unknown-scope Sims need ageuprecheckhh.
    //
    // Counters: [11600] stale transitions skipped (non-household), [11601] skipped (household, ageuprecheckhh),
    // [11602] household Sim left to EA (ageuprecheckhh off), [11603] errors (EA's callback ran), [11604] stale transitions
    // seen with both switches off (EA ages or kills the Sim). Check: AgeUpRecheckCheck below.
    public static partial class Fixes
    {
        static int sAurLines;
        static readonly System.Reflection.FieldInfo sAurStates = typeof(AgingManager).GetField("AgingStates", kInstAll);  // check only
        static readonly System.Reflection.FieldInfo sAurAlarm = typeof(AgingState).GetField("AgeTransitionWithoutCakeAlarm", kInstAll);  // check only

        static void ApplyAgeUpRecheck()
        {
            if (sAuDesc == null || sCancelAging == null)
            {
                AppliedLog().Add("ageuprecheck: AgingState.SimDescription or AgingManager.CancelAgingAlarmsForSim not found, not patched");
                return;
            }
            Patch(typeof(AgingState), "AgeTransitionWithoutCakeCallback", typeof(AurHook), "CakeHook", "CakeOrig");
        }

        // Pure: is the armed transition stale? years: progress in aging years; limit: the stage length (child to adult) or
        // the elder minimum plus extension (elder), in aging years. -1 is EA's "undefined" progress; NaN never compares.
        internal static bool AurStale(float years, float limit)
        {
            if (years == -1f || float.IsNaN(years) || float.IsNaN(limit) || float.IsInfinity(years)) return false;
            return years < limit;
        }

        // Pure: 0 = EA's callback, 1 = cancel the alarms and skip, 2 = household left to EA, 3 = stale with both off.
        internal static int AurDecide(bool on, bool onHh, bool household, bool stale)
        {
            if (!stale) return 0;
            if (household) return onHh ? 1 : (on ? 2 : 3);
            return on ? 1 : 3;
        }

        static float AurLimit(AgingManager m, AgingState st, SimDescription sd)
        {
            return sd.Elder ? m.SimDaysToAgingYears(st.MinimumElderLifeSpanInSimDays) : m.GetCurrentAgingStageLength(sd);
        }

        // True when EA's callback is skipped.
        static bool AurSkip(AgingState st)
        {
            AgingManager m = AgingManager.Singleton;
            if (m == null || !m.Enabled || st == null) return false;  // EA's callback returns at once when aging is off
            SimDescription sd = sAuDesc.GetValue(st) as SimDescription;
            if (sd == null) return false;
            bool hh = IsPlayerDesc(sd);
            int d = AurDecide(ShortcutOn("ageuprecheck"), ShortcutOn("ageuprecheckhh"), hh,
                AurStale(sd.AgingYearsSinceLastAgeTransition, AurLimit(m, st, sd)));
            if (d == 0) return false;
            if (d == 3) { PatchCounters()[11604]++; return false; }
            if (d == 2) { PatchCounters()[11602]++; return false; }
            // a delegate, not MethodInfo.Invoke: agingalarmcancel swaps CancelAgingAlarmsForSim and Invoke then throws TargetException
            // (every call failed in the 2026-12-19 soak; tools/selftest/swapinvoke now checks across files)
            ((DrCancelAgingFn)Bind(typeof(DrCancelAgingFn), m, sCancelAging))(st);
            PatchCounters()[hh ? 11601 : 11600]++;
            if (sAurLines++ < 5) ShortcutLog("ageuprecheck: " + sd.FullName + " (" + sd.Age + "): no longer old enough when the no-cake alarm fired; alarms cancelled, transition skipped");
            return true;
        }

        public class AurHook
        {
            public void CakeHook()
            {
                bool skip = false;
                try { skip = AurSkip((AgingState)(object)this); }
                catch (Exception e) { PatchCounters()[11603]++; skip = false; if (sAurLines++ < 5) ShortcutLog("ageuprecheck: error " + e.GetType().Name + ": " + e.Message + "; EA's callback runs"); }
                if (!skip) CakeOrig();
            }
            public void CakeOrig() { } // receives AgingState.AgeTransitionWithoutCakeCallback's original body
        }

        // Harness check (repro ageuprecheck). Read-only: nothing in the world changes.
        //   AgeUpRecheckCheck run: the decision for NPC and household Sims (stale: skip; not stale: EA) and the stale test
        //   (below the limit, at it, EA's -1, NaN). off BROKEN = a stale alarm still ages; on FIXED = skipped.
        //   live: Sims with a pending no-cake alarm, and how many of them are stale now.
        //   result: counters 11600-11604.
        public static object AgeUpRecheckCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "ageuprecheck: skipped 11600=" + c[11600] + ", skipped hh 11601=" + c[11601] + ", hh left to EA 11602=" + c[11602]
                + ", errors 11603=" + c[11603] + ", stale with switch off 11604=" + c[11604];
            if (what == "result") return counters;
            if (what != "run") return "ageuprecheck <run|result>";
            bool on = ShortcutOn("ageuprecheck"), onHh = ShortcutOn("ageuprecheckhh");
            bool npc = AurDecide(on, onHh, false, true) == 1, hh = AurDecide(on, onHh, true, true) == 1;
            bool control = AurDecide(on, onHh, false, false) != 0 || AurDecide(on, onHh, true, false) != 0;
            bool stale = AurStale(0.5f, 1f) && !AurStale(1f, 1f) && !AurStale(-1f, 1f) && !AurStale(float.NaN, 1f) && !AurStale(0.5f, float.NaN);
            int armed = 0, staleNow = 0;
            AgingManager m = AgingManager.Singleton;
            System.Collections.Generic.List<AgingState> states = m == null || sAurStates == null ? null : sAurStates.GetValue(m) as System.Collections.Generic.List<AgingState>;
            if (states != null && sAuDesc != null && sAurAlarm != null)
                foreach (AgingState st in states)
                {
                    if (st == null || (Sims3.Gameplay.Utilities.AlarmHandle)sAurAlarm.GetValue(st) == Sims3.Gameplay.Utilities.AlarmHandle.kInvalidHandle) continue;
                    SimDescription sd = sAuDesc.GetValue(st) as SimDescription;
                    if (sd == null) continue;
                    armed++;
                    if (AurStale(sd.AgingYearsSinceLastAgeTransition, AurLimit(m, st, sd))) staleNow++;
                }
            string verdict = control || !stale ? "UNEXPECTED" : !on && !onHh ? (npc || hh ? "UNEXPECTED" : "BROKEN") : (npc == on && hh == onHh ? "FIXED" : "UNEXPECTED");
            return "ageuprecheck check (switch " + (on ? "on" : "off") + ", hh " + (onHh ? "on" : "off") + "): stale skipped npc=" + npc + " household=" + hh
                + ", controls=" + control + ", stale test=" + stale + "; live: no-cake alarms armed " + armed + ", stale now " + staleNow + "; verdict: " + verdict + "; " + counters;
        }
    }
}
