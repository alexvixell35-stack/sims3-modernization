using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // overtimetone (tuning kOvertimeTone, ON by default, restores EA intent; docs/2814).
    //
    // [verified, decompiled Sims3.Gameplay.Careers.Career] PerformanceBonusPerHour is a running sum: each work tone adds its
    // modifier when it starts and subtracts it when it ends (WorkHardTone, TakeItEasyTone, SleepAtWorkTone and the career
    // tones), StartWorking adds the Ambitious bonus and FinishWorking subtracts it. RegularWorkDayEndAlarmHandler fires at
    // FinishTime + 0.016 h and sets the sum to 0 with no IsAtWork test. A Sim still at work then (overtime: UpdatePerformance
    // keeps paying performance until FinishTime + OvertimeHours and adds PerformanceBonusPerHour) loses the live tone and
    // Ambitious bonus, and every later tone end or FinishWorking subtracts from 0, so the sum goes negative (Work Hard to
    // another tone in overtime runs at minus the Work Hard modifier) until UpdatePerformance clears it after the Sim leaves.
    // Fix: when the Sim is still at work in WorkInRabbitHole after EA's handler, the sum from before the handler is put back,
    // so the tones' own begin/end pairs balance it to 0 when the Sim leaves. No tuning value changes. Household Sims by
    // design (UpdatePerformance runs for non-NPC Sims only); never touches a player order. Balance-visible: overtime with a
    // performance tone or the Ambitious trait counts again.
    // School overrides the handler without calling Career's and never zeroes the sum there (checked); the Film,
    // LawEnforcement, Medical and ProSports overrides call base, so they are covered by this one swap.
    //
    // Counters: [30240] would (live sum zeroed while at work, runtime switch off), [30241] fixed (sum kept), [30242] errors,
    // [30243] spare. Check: Fixes.OvertimeToneCheck.
    public static partial class Fixes
    {
        const int kOtWould = 30240, kOtFixed = 30241, kOtErrors = 30242;

        static void ApplyOvertimeTone()
        {
            if (!ShortcutOn("overtimetone")) return;
            Patch(typeof(Career), "RegularWorkDayEndAlarmHandler", typeof(OtHook), "EndHook", "EndOrig");
        }

        // Pure (also used by the check): is the pre-handler sum put back? Only when there was one, EA zeroed it, the Sim is
        // still at work in the work interaction and the switch is on.
        internal static bool OtRestore(float before, float after, bool atWork, bool on)
        {
            return on && atWork && before != 0f && after == 0f;
        }

        public class OtHook
        {
            public void EndHook()
            {
                Career c = (Career)(object)this;
                float before = c.PerformanceBonusPerHour;
                EndOrig();
                try
                {
                    if (before == 0f || c.PerformanceBonusPerHour != 0f || !c.IsAtWork) return;
                    Sim s = c.OwnerDescription == null ? null : c.OwnerDescription.CreatedSim;
                    if (s == null || !(s.CurrentInteraction is WorkInRabbitHole)) return;
                    int[] k = PatchCounters();
                    if (!OtRestore(before, 0f, true, ShortcutOn("overtimetone"))) { k[kOtWould]++; return; }
                    c.PerformanceBonusPerHour = before;
                    k[kOtFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kOtErrors]++; }
            }
            public void EndOrig() { } // receives Career.RegularWorkDayEndAlarmHandler's original body
        }

        // overtimetone harness check (docs/2814). Read-only.
        //   run     the rule rows; result  one line "overtimetone result (switch on|off): would 30240=, fixed 30241=,
        //   errors 30242=" (also to ts3native.log for the queue's logRequire)
        public static object OvertimeToneCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("overtimetone");
            string counters = "would 30240=" + c[kOtWould] + ", fixed 30241=" + c[kOtFixed] + ", errors 30242=" + c[kOtErrors];
            if (what == "result")
            {
                string line = "overtimetone result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "overtimetone <run|result>";
            bool rows = OtRestore(5f, 0f, true, true) && !OtRestore(5f, 0f, true, false) && !OtRestore(5f, 0f, false, true)
                && !OtRestore(0f, 0f, true, true) && !OtRestore(5f, 5f, true, true);
            return "overtimetone check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
        }
    }
}
