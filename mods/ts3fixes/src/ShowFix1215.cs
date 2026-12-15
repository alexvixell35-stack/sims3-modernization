using System;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;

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
    // Numbers are statics read by ShowFix1215Check.
    public static partial class Fixes
    {
        static int sSw15LogFrom = -1, sSw15LogTo = -1;
        static int sSw15Skipped, sSw15Errors;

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
                try
                {
                    Sims3.Gameplay.Careers.Job gig = (object)this as Sims3.Gameplay.Careers.Job;
                    SimDescription owner = gig == null || gig.Occupation == null ? null : gig.Occupation.OwnerDescription;
                    if (gig != null && ShortcutOn("giganorphan") && (ShortcutOn("giganorphanhh") || owner == null || !IsPlayerDesc(owner)))
                    {
                        orphan = ShowFix1215Core.Timeout(true, GpLive(gig)) == 1;
                        if (orphan) { gig.Cleanup(); sSw15Skipped++; }
                    }
                }
                catch (Exception) { sSw15Errors++; orphan = false; }
                if (!orphan) TimeoutOrig();
            }
            public void TimeoutOrig() { } // receives Gig.OnJobTimeout's original body
        }

        // 'status': swaps in place (1 on a full install), refused ones, how many orphan timeouts were cleaned up this session
        public static string ShowFix1215Check(string op)
        {
            if (op != "status") return "showfix1215 <status>";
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
                + " orphantimeouts=" + sSw15Skipped + " errors=" + sSw15Errors + " switches=" + (ShortcutOn("giganorphan") ? "1" : "0");
        }
    }
}
