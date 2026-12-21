using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // daycaresocialnull (tuning kDaycareSocialNull, ON by default: restores EA's intended behavior; docs/2492). EA bug fix [verified, decompiled]:
    // Household.TriggerSocialWorkerForChildAbuse (the 2 h alarm SetSocialWorkerTrigger arms after a motive failure warning)
    // adds every daycare child of the home lot's DaycareWorkdaySituation as SimDescription.Find(id).CreatedSim without a null
    // check, then calls IsPetBelowSocialWorkerThresholds on each. A child id with no description, or a description with no
    // Sim (dematerialized, picked up, gone home), throws: no social worker request, and mbHouseholdUnderSocialServiceWatch,
    // cleared only at the end of that method, stays true. SetSocialWorkerTrigger then returns early for good: no warning
    // and no social worker for that household until a household switch (PlumbBob's ResetSocialWorkerTrigger).
    // EA's own sibling DaycareWorkdaySituation.ChildSims skips exactly those ids.
    // Fix: when such an id is there, the same check over EA's ChildSims (the household's Sims plus the daycare children with
    // a Sim; the first one below EA's thresholds makes EA's request); otherwise EA's body. Either way the watch flag is
    // cleared at the end, as EA's body does when it does not throw. Every household (an EA bug fix; nothing teleported,
    // faked or saved differently). The hook goes in only when the switch is on at load.
    // Counters [13140] checks run over ChildSims (EA would have thrown), [13141] watch flags cleared after EA's body threw or
    // returned without clearing it, [13142] errors, [14070] would: switch off at runtime, a bad daycare id seen and EA's
    // body run (the same read-only scan as the on path; it runs only when EA's 2 h alarm fires).
    public static partial class Fixes
    {
        const int kDsnOwn = 13140, kDsnCleared = 13141, kDsnErrors = 13142, kDsnWould = 14070;
        static readonly FieldInfo sDsnWatch = typeof(Household).GetField("mbHouseholdUnderSocialServiceWatch", kInstAll);
        static PropertyInfo sDsnInstance;

        static void ApplyDaycareSocialNull()
        {
            if (!ShortcutOn("daycaresocialnull")) return;
            Patch(typeof(Household), "TriggerSocialWorkerForChildAbuse", Type.EmptyTypes, typeof(DsnHook), "TriggerHook", "TriggerOrig");
        }

        // EA's internal SocialWorkerChildAbuse.Instance, as its Service base.
        static Service DsnService()
        {
            if (sDsnInstance == null)
            {
                Type t = typeof(Service).Assembly.GetType("Sims3.Gameplay.Services.SocialWorkerChildAbuse");
                if (t != null) sDsnInstance = t.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            }
            return sDsnInstance == null ? null : sDsnInstance.GetValue(null, null) as Service;
        }

        // A daycare child id on the household's home lot that EA's body would throw on.
        static bool DsnAnyBad(Household hh)
        {
            DaycareWorkdaySituation d = hh.LotHome == null ? null : DaycareWorkdaySituation.GetDaycareWorkdaySituationForLot(hh.LotHome);
            if (d == null) return false;
            foreach (ulong id in d.ChildSimDescriptionIds)
            {
                SimDescription sd = SimDescription.Find(id);
                if (DaycareSocialNullCore.EaThrows(sd != null, sd != null && sd.CreatedSim != null)) return true;
            }
            return false;
        }

        // EA's check, with the daycare children taken from EA's guarded ChildSims.
        static void DsnCheck(Household hh)
        {
            Service sw = DsnService();
            if (sw == null) return;
            List<Sim> sims = new List<Sim>(hh.AllActors);
            DaycareWorkdaySituation d = DaycareWorkdaySituation.GetDaycareWorkdaySituationForLot(hh.LotHome);
            if (d != null) sims.AddRange(d.ChildSims);
            foreach (Sim s in sims)
            {
                if (s == null) continue;
                if (s.IsPetBelowSocialWorkerThresholds() || s.IsChildBelowSocialWorkerThresholds())
                {
                    sw.MakeServiceRequest(hh.LotHome, true, ObjectGuid.InvalidObjectGuid);
                    break;
                }
            }
        }

        static void DsnClearWatch(Household hh)
        {
            try
            {
                if (sDsnWatch == null || !(bool)sDsnWatch.GetValue(hh)) return;
                sDsnWatch.SetValue(hh, false);
                PatchCounters()[kDsnCleared]++;
            }
            catch (Exception) { PatchCounters()[kDsnErrors]++; }
        }

        // Agent check (repro daycaresocialnull-check): hooks, switch, counters, and per daycare lot the ids EA would throw on.
        public static string DaycareSocialNullCheck(string what)
        {
            int[] c = PatchCounters();
            int households = 0, bad = 0, watched = 0;
            try
            {
                foreach (Household hh in Household.sHouseholdList)
                {
                    if (hh == null) continue;
                    households++;
                    if (DsnAnyBad(hh)) bad++;
                    if (sDsnWatch != null && (bool)sDsnWatch.GetValue(hh)) watched++;
                }
            }
            catch (Exception e) { return "daycaresocialnull " + what + ": scan failed: " + e.GetType().Name; }
            if (what == "result")
            {
                string line = "daycaresocialnull result (switch " + (ShortcutOn("daycaresocialnull") ? "on" : "off") + "): would " + kDsnWould + "=" + c[kDsnWould]
                    + ", fixed " + kDsnOwn + "=" + c[kDsnOwn] + ", errors " + kDsnErrors + "=" + c[kDsnErrors] + ", cleared " + kDsnCleared + "=" + c[kDsnCleared];
                DiagLine(line);
                return line;
            }
            return "daycaresocialnull " + what + ": hooks=" + EpSwapCount(typeof(DsnHook)) + "/1 switch=" + (ShortcutOn("daycaresocialnull") ? 1 : 0)
                + " service=" + (DsnService() != null ? 1 : 0) + " households=" + households + " baddaycare=" + bad + " underwatch=" + watched
                + " would=" + c[kDsnWould] + " own=" + c[kDsnOwn] + " cleared=" + c[kDsnCleared] + " errors=" + c[kDsnErrors];
        }

        // Swapped onto Household.TriggerSocialWorkerForChildAbuse: `this` is EA's household.
        public class DsnHook
        {
            public void TriggerHook()
            {
                Household hh = (Household)(object)this;
                bool bad = false;
                try { bad = DsnAnyBad(hh); } catch (Exception) { PatchCounters()[kDsnErrors]++; }
                if (!ShortcutOn("daycaresocialnull"))
                {
                    if (bad) PatchCounters()[kDsnWould]++;
                    TriggerOrig();
                    return;
                }
                try
                {
                    if (DaycareSocialNullCore.Decide(true, bad) == DaycareSocialNullCore.kEa) { TriggerOrig(); return; }
                    PatchCounters()[kDsnOwn]++;
                    DsnCheck(hh);
                }
                finally { DsnClearWatch(hh); }
            }
            public void TriggerOrig() { } // receives Household.TriggerSocialWorkerForChildAbuse
        }
    }
}
