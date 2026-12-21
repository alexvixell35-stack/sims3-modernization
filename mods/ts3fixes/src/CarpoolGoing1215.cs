using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2072, one EA bug. carpoolgoingwork + carpoolgoingworkhh (default on, EA bug: household too). Rule in CarpoolGoing1215Core.cs.
    //  carpoolgoingwork  Occupation.IsSimGoingToWork looks only at the RUNNING interaction. CarpoolManager.GetInCarpool (school bus / carpool pickup,
    //                    SetTakingSimToWork) walks to the car inside a nested GetInCarPassenger.RunInteraction(): the running interaction is then
    //                    the nested one (not ITakeSimToWorkLocation, not ICountsAsWorking, target lot = street), so the Sim is "missing work" in
    //                    work/school hours (red "Skipping School", MissWorkPerfPerHour, Workaholic buff). Hook: when EA says false and the queue head
    //                    is another interaction, apply EA's same three tests to the head (the outer GetInCarpool).
    // Counters (PatchCounters, block 24360-24399): [24360] would (the head counts as going to work while EA said false, runtime switch off
    // or household Sim with carpoolgoingworkhh off: EA's false kept), [24361] true returned (NPC), [24362] true returned (household Sim),
    // [24363] errors. The detection (one head read and type tests, read-only) runs the same way on and off.
    public static partial class Fixes
    {
        const int kCgwWould = 24360, kCgwNpc = 24361, kCgwHh = 24362, kCgwErrors = 24363;
        static FieldInfo sCgwJobLot;
        static int sCgwLogFrom = -1, sCgwLogTo = -1;

        static void ApplyCarpoolGoing1215()
        {
            sCgwLogFrom = AppliedLog().Count;
            sCgwJobLot = typeof(Occupation).GetField("mCurrentJobLocation", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (sCgwJobLot == null) AppliedLog().Add("carpoolgoingwork: mCurrentJobLocation not found, not patched");
            else Patch(typeof(Occupation), "IsSimGoingToWork", Type.EmptyTypes, typeof(Cgw15Hook), "GoingHook", "GoingOrig");
            sCgwLogTo = AppliedLog().Count;
        }

        public class Cgw15Hook
        {
            public bool GoingHook()
            {
                if (GoingOrig()) return true;
                int[] c = PatchCounters();
                try
                {
                    Occupation o = (Occupation)(object)this;
                    Sim s = o.OwnerSim;
                    if (s == null || s.InteractionQueue == null) return false;
                    InteractionInstance head = s.InteractionQueue.GetHeadInteraction();
                    if (head == null || ReferenceEquals(head, s.InteractionQueue.RunningInteraction)) return false;
                    if (!CarpoolGoing1215Core.HeadCounts(head is ICountsAsWorking, ReferenceEquals(head.GetTargetLot(), sCgwJobLot.GetValue(o)),
                        head is ITakeSimToWorkLocation, head is ITakeSimToWorkLocation && ((ITakeSimToWorkLocation)head).IsTakingSimToWork())) return false;
                    bool hh = IsPlayerDesc(o.OwnerDescription);
                    if (!ShortcutOn("carpoolgoingwork") || (hh && !ShortcutOn("carpoolgoingworkhh"))) { c[kCgwWould]++; return false; } // EA's false kept
                    c[hh ? kCgwHh : kCgwNpc]++;
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kCgwErrors]++; return false; }
            }
            public bool GoingOrig() { return false; } // receives Occupation.IsSimGoingToWork's original body
        }

        static string Cgw15Missed()
        {
            if (sCgwLogFrom < 0 || sCgwLogTo < sCgwLogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sCgwLogFrom; i < sCgwLogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        // 'status': swap in place (1 on a full install), refused ones, the counters.
        // 'result': one line "carpoolgoingwork result (switch on|off): would 24360=, fixed 24361=, fixed hh 24362=, errors 24363="
        //           (also to ts3native.log for the queue's logRequire).
        public static string CarpoolGoing1215Check(string op)
        {
            int[] c = PatchCounters();
            string counts = "would 24360=" + c[kCgwWould] + ", fixed 24361=" + c[kCgwNpc] + ", fixed hh 24362=" + c[kCgwHh] + ", errors 24363=" + c[kCgwErrors];
            if (op == "result")
            {
                string line = "carpoolgoingwork result (switch " + (ShortcutOn("carpoolgoingwork") ? "on" : "off") + "): " + counts;
                DiagLine(line);
                return line;
            }
            if (op != "status") return "carpoolgoing1215 <status|result>";
            return "carpoolgoing1215: status hooks=" + EpSwapCount(typeof(Cgw15Hook)) + "/1 missed=" + Cgw15Missed()
                + " " + counts + " switches=" + (ShortcutOn("carpoolgoingwork") ? "1" : "0");
        }
    }
}
