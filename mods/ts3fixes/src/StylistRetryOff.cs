using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // stylistretryoff (tuning kStylistRetryOff, ON by default, restores EA intent; docs/4812). The low-level Stylist's
    // job retry no longer picks a Stylist who has the day off, so it stops eating that Sim's vacation days.
    //
    // [verified, decompiled Stylist / Occupation] Stylist.TryCreateJobForLowLevelStylistIfNecessary (a static repeating
    // alarm, every kTryCreateLowLevelStylistJobFrequency hours, started by any working Stylist's day start) picks one random
    // household Stylist that passes IsValidTryAgainToCreateJobCandidate (no jobs made today, no jobs, low level, IsWorkHour)
    // and calls its whole RegularWorkDayStartAlarmHandler. That runs Occupation.UpdateDaysOff first: on a work day with
    // mDaysOff > 0 (vacation) it takes one more day off the count and sets mTookDayOff / mPaySimForTimeOff again; on the last
    // day it clears mTookDayOff, so IsDayOff turns false and EA then makes jobs on the vacation day, and the day-off pay flag is
    // gone. The candidate test has no IsDayOff check. With two household Stylists, one on a multi-day vacation, each pulse
    // can burn one of that Sim's vacation days. EA's own day start skips its job logic on a day off
    // (ShouldAbortStartOfDayLogic tests !IsDayOff), so the retry was meant to skip such a Stylist too.
    // Fix: the same pick (EA's candidate test, uniform random over the candidates, EA's handler on the pick), with a Stylist
    // whose IsDayOff is true left out. For any other candidate UpdateDaysOff changes nothing, so EA's handler is kept as it is.
    //
    // Counters: [42520] would: switch off, the retry ran with a day-off Stylist among its candidates (and the pure probe, off),
    // [42521] fixed: retries that left a day-off Stylist out (and the pure probe, on), [42522] errors, [42523] retries run.
    // Check: StylistRetryOffChecks.cs.
    public static partial class Fixes
    {
        const int kSroWould = 42520, kSroFixed = 42521, kSroErrors = 42522, kSroRuns = 42523;
        const BindingFlags kSroAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly MethodInfo sSroValid = typeof(Stylist).GetMethod("IsValidTryAgainToCreateJobCandidate", kSroAll, null, new Type[] { typeof(Sim) }, null);
        static readonly MethodInfo sSroStart = typeof(Stylist).GetMethod("RegularWorkDayStartAlarmHandler", kSroAll, null, Type.EmptyTypes, null);
        static readonly FieldInfo sSroDaysOff = typeof(Occupation).GetField("mDaysOff", kSroAll);

        static void ApplyStylistRetryOff()
        {
            if (!ShortcutOn("stylistretryoff")) return;
            if (sSroValid == null || sSroStart == null) { AppliedLog().Add("tuned: kStylistRetryOff on: Stylist members MISSING"); return; }
            bool a = Patch(typeof(Stylist), "TryCreateJobForLowLevelStylistIfNecessary", Type.EmptyTypes, typeof(SroHook), "TryHook", "TryOrig");
            AppliedLog().Add("tuned: kStylistRetryOff on: Stylist.TryCreateJobForLowLevelStylistIfNecessary " + (a ? "patched" : "MISSING"));
        }

        // The fixed rule (live hook and probe): a candidate EA's test accepts is left out when its Stylist has the day off.
        internal static bool SroSkip(Stylist st) { return st != null && st.IsDayOff; }

        static bool SroCandidate(Sim s) { return s != null && (bool)sSroValid.Invoke(null, new object[] { s }); }

        public class SroHook
        {
            public static void TryHook()
            {
                int[] c = PatchCounters();
                if (!ShortcutOn("stylistretryoff"))
                {
                    try
                    {
                        Household h = Household.ActiveHousehold;
                        if (h != null && sSroValid != null)
                            foreach (Sim s in h.Sims) if (SroCandidate(s) && SroSkip(s.Occupation as Stylist)) { c[kSroWould]++; break; }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kSroErrors]++; }
                    TryOrig();
                    return;
                }
                Stylist pick = null;
                try
                {
                    Household hh = Household.ActiveHousehold;
                    if (hh == null) return;
                    List<Stylist> list = new List<Stylist>();
                    bool left = false;
                    foreach (Sim s in hh.Sims)
                    {
                        if (!SroCandidate(s)) continue;
                        Stylist st = s.Occupation as Stylist;
                        if (SroSkip(st)) { left = true; continue; }
                        list.Add(st);
                    }
                    if (left) c[kSroFixed]++;
                    if (list.Count == 0) return;
                    pick = list[RandomUtil.GetInt(list.Count - 1)];
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSroErrors]++; TryOrig(); return; }
                c[kSroRuns]++;
                ((Sims3.Gameplay.Function)Bind(typeof(Sims3.Gameplay.Function), pick, sSroStart))();  // EA's own handler on the pick, as EA's retry calls it
            }
            public static void TryOrig() { } // the original
        }

        // Pure probe (repro stylistretryoff-force): a constructed Stylist on vacation (mDaysOff = 2). EA's candidate test has no
        // day-off check, so EA would pick it and its UpdateDaysOff would take a vacation day; the fixed rule leaves it out.
        static string SroProbe(bool on)
        {
            Stylist st = (Stylist)FormatterServices.GetUninitializedObject(typeof(Stylist));
            sSroDaysOff.SetValue(st, 2);
            bool eaPicks = true;  // EA's IsValidTryAgainToCreateJobCandidate reads no day-off state
            bool fixedPicks = !SroSkip(st);
            bool bug = eaPicks && !fixedPicks;
            int[] c = PatchCounters();
            if (bug) c[on ? kSroFixed : kSroWould]++;
            return "stylistretryoff probe (switch " + (on ? "on" : "off") + "): Stylist on vacation (2 days left, IsDayOff " + st.IsDayOff + "); EA retry picks "
                + eaPicks + " (UpdateDaysOff takes a day), fixed picks " + fixedPicks + "; verdict: " + (!bug ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
