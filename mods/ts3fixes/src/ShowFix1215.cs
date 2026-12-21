using System;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2063, one EA showtime bug, default on with a ...hh twin on (EA bug: household performers too). Rule in ShowFix1215Core.cs.
    //  giganorphan  PerformanceCareer.CreateGigFromSpec builds the Gig first; the Gig constructor adds the always-persisted job
    //               timeout alarm (SetTimeoutAlarm) before the career knows scheduling worked. When the booking fails (the venue
    //               day is taken, the proprietor refuses, the player declines the replacement) the gig is dropped and nothing
    //               calls its Cleanup, so the alarm stays; at the gig's end Gig.OnJobTimeout sends kOccupationJobMissed (steadygigmiss
    //               then charges it to the performer's steady gig of that day) and for a passport Sim sends the host home.
    //               The "PullAudience" alarm of such a gig is gigpullaudience's (ShowtimeLogic.cs). Hook: Gig.OnJobTimeout of a
    //               gig that is none of its career's jobs (gigpullaudience's own liveness test) runs EA's Cleanup only.
    // Counters (block 24480-24519): [24480] would (an orphan gig timeout seen with the runtime switch off, or a household
    // performer with giganorphanhh off: EA's body ran), [24481] fixed NPC (EA's Cleanup only), [24482] fixed household, [24483] errors.
    public static partial class Fixes
    {
        static int sSw15LogFrom = -1, sSw15LogTo = -1;
        const int kSw15Would = 24480, kSw15Fixed = 24481, kSw15FixedHh = 24482, kSw15Errors = 24483;

        static void ApplyShowFix1215()
        {
            sSw15LogFrom = AppliedLog().Count;
            if (sFtcSpec == null) AppliedLog().Add("giganorphan: Job.Specification not found, not patched");
            else Patch(typeof(Gig), "OnJobTimeout", Type.EmptyTypes, typeof(Sw15TimeoutHook), "TimeoutHook", "TimeoutOrig");
            sSw15LogTo = AppliedLog().Count;
        }

        public class Sw15TimeoutHook
        {
            public void TimeoutHook()
            {
                bool orphan = false;
                int[] c = PatchCounters();
                try
                {
                    Sims3.Gameplay.Careers.Job gig = (object)this as Sims3.Gameplay.Careers.Job;
                    SimDescription owner = gig == null || gig.Occupation == null ? null : gig.Occupation.OwnerDescription;
                    bool player = owner != null && IsPlayerDesc(owner);
                    // GpLive is read-only and runs once per gig end, so it runs the same way with the switch off (would count).
                    if (gig != null && ShowFix1215Core.Timeout(true, GpLive(gig)) == 1)
                    {
                        if (!ShortcutOn("giganorphan") || (player && !ShortcutOn("giganorphanhh"))) c[kSw15Would]++;
                        else { gig.Cleanup(); c[player ? kSw15FixedHh : kSw15Fixed]++; orphan = true; }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSw15Errors]++; orphan = false; }
                if (!orphan) TimeoutOrig();
            }
            public void TimeoutOrig() { } // receives Gig.OnJobTimeout's original body
        }

        // 'status': swaps in place (1 on a full install), refused ones, the counters.
        // 'result': one line "giganorphan result (switch on|off): would 24480=, fixed 24481=, fixed hh 24482=, errors 24483="
        //           (also to ts3native.log for the queue's logRequire).
        public static string ShowFix1215Check(string op)
        {
            int[] c = PatchCounters();
            if (op == "result")
            {
                string line = "giganorphan result (switch " + (ShortcutOn("giganorphan") ? "on" : "off") + "): would 24480=" + c[kSw15Would]
                    + ", fixed 24481=" + c[kSw15Fixed] + ", fixed hh 24482=" + c[kSw15FixedHh] + ", errors 24483=" + c[kSw15Errors];
                DiagLine(line);
                return line;
            }
            if (op != "status") return "showfix1215 <status|result>";
            string missed = "not-applied";
            if (sSw15LogFrom >= 0 && sSw15LogTo >= sSw15LogFrom)
            {
                System.Collections.Generic.List<object> log = AppliedLog();
                System.Collections.Generic.List<string> m = new System.Collections.Generic.List<string>();
                for (int i = sSw15LogFrom; i < sSw15LogTo && i < log.Count; i++)
                {
                    string s = log[i] as string;
                    if (s != null && !s.EndsWith(": ok")) m.Add(s);
                }
                missed = m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
            }
            return "showfix1215: status hooks=" + EpSwapCount(typeof(Sw15TimeoutHook)) + "/1 missed=" + missed
                + " orphantimeouts=" + (c[kSw15Fixed] + c[kSw15FixedHh]) + " would=" + c[kSw15Would] + " errors=" + c[kSw15Errors] + " switches=" + (ShortcutOn("giganorphan") ? "1" : "0");
        }
    }
}
