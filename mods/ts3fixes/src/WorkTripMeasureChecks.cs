using System;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // worktripmeasure harness check (docs/2817).
    public static partial class Fixes
    {
        // WorkTripMeasureCheck run      the pure rules (rows) and the bound alarm field; read-only.
        //   result   one line "worktripmeasure result (switch on|off): would 30270=, fixed 30271=, capped 30272=, errors 30273=,
        //            measured 30274=, discarded 30275=, pruned 30276=" (also to ts3native.log for the queue's logRequire)
        //   seedpush:<SimDescriptionId>:<hours ago>   test set-up for the forced repro: the side-table push of that Sim's job is
        //            set to that many sim-hours ago (as if EA's push alarm had fired then); the next successful enter measures from it
        //   forget:<SimDescriptionId>   drops that Sim's side-table entry (repro clean-up)
        //   entry:<SimDescriptionId>    the entry: push hours from now, trip hours
        public static object WorkTripMeasureCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("worktripmeasure");
            string counters = "would 30270=" + c[30270] + ", fixed 30271=" + c[30271] + ", capped 30272=" + c[30272] + ", errors 30273=" + c[30273]
                + ", measured 30274=" + c[30274] + ", discarded 30275=" + c[30275] + ", pruned 30276=" + c[30276];
            if (what == "result")
            {
                string line = "worktripmeasure result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            string[] p = (what ?? "").Split(':');
            ulong id = 0;
            if (p.Length >= 2 && !ulong.TryParse(p[1], out id)) return "worktripmeasure: bad SimDescriptionId " + p[1];
            if (p[0] == "seedpush" && p.Length == 3)
            {
                float ago;
                if (!float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out ago)) return "worktripmeasure: bad hours " + p[2];
                Sims3.Gameplay.CAS.SimDescription d = Sims3.Gameplay.CAS.SimDescription.Find(id);
                Sims3.Gameplay.Careers.Career job = d == null || d.CareerManager == null ? null : d.CareerManager.Occupation as Sims3.Gameplay.Careers.Career;
                if (job == null) return "worktripmeasure: no Career for " + id;
                WtmEntry e = WtmGet(job, true);
                e.PushTicks = SimClock.CurrentTicks - SimClock.ConvertToTicks(ago, TimeUnit.Hours);
                return "worktripmeasure seedpush " + id + ": push " + ago + " h ago";
            }
            if (p[0] == "forget" && p.Length == 2) return "worktripmeasure forget " + id + ": " + sWtm.Remove(id);
            if (p[0] == "entry" && p.Length == 2)
            {
                WtmEntry e;
                if (!sWtm.TryGetValue(id, out e)) return "worktripmeasure entry " + id + ": none";
                return "worktripmeasure entry " + id + ": push " + (e.PushTicks < 0 ? "none" : WtmHours(e.PushTicks - SimClock.CurrentTicks).ToString("0.00") + " h from now")
                    + ", trip " + e.Trip.ToString("0.00") + " h";
            }
            if (what != "run") return "worktripmeasure <run|result|seedpush:id:hours|forget:id|entry:id>";
            const float m = kWtmMarginH;
            bool rows = WtmNear(WtmLead(0.5f, 1.5f, 2f), 1.5f)          // measured trip larger: taken
                && WtmNear(WtmLead(0.5f, 3f, 2f), 2f - m)                // larger than the window: capped at window - 5 min
                && WtmNear(WtmLead(1f, 0.25f, 2f), 1f)                   // EA's mean larger: kept
                && WtmNear(WtmLead(1f, -1f, 2f), 1f)                     // no trip: EA's mean
                && WtmNear(WtmLead(1f, -1f, 1f), 1f - m)                 // code default window 1 h: EA's 1 h default capped (workleadclamp's rule)
                && WtmNear(WtmLead(1f, 3f, 0f), 3f)                      // no window (Occupation base 0): no cap
                && WtmTripOk(0.5f) && WtmTripOk(24f) && !WtmTripOk(0f) && !WtmTripOk(-2f) && !WtmTripOk(25f);
            bool bound = sWtmHandle != null || typeof(Sims3.Gameplay.Careers.Occupation).GetField("mRegularWorkDayGoToWorkHandle",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic) != null;
            string verdict = !rows || !bound ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "worktripmeasure check (switch " + (on ? "on" : "off") + "): rows=" + rows + " bound=" + bound + " hook=" + EpSwapCount(typeof(WtmHook))
                + " entries=" + sWtm.Count + "; verdict: " + verdict + "; " + counters;
        }

        static bool WtmNear(float a, float b) { return Math.Abs(a - b) < 0.0001f; }
    }
}
