using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Scenarios;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // scenariohelpcap harness check (docs/2501). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // ScenarioHelpCapCheck run: a Flooding or BurialGround worker is sent to HangAroundBeforeLeaving only in Fixing and
        //   only after its limit (ShcLimit); a HangAroundBeforeLeaving with no live alarm and no RouteToSim pending gets
        //   EA's leave alarm. Rows: capped kind past the time -> cap; before it, another kind, not in Fixing, switch off -> EA.
        //   Leave rows: no alarm, nothing pending -> arm; alarm live or RouteToSim pending or switch off -> EA.
        //   live: scenario situations now, how many in Fixing (Flooding / BurialGround), how long the poll has seen them.
        //   result  one line "scenariohelpcap result (switch on|off): would 14020=, would leave 14021=, fixed 13190= (Flooding), ..."
        //           (also to ts3native.log)
        public static object ScenarioHelpCapCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "scenariohelpcap: flooding capped 13190=" + c[13190] + ", burial capped 13191=" + c[13191] + ", leave alarm armed 13192=" + c[13192]
                + ", polls 13193=" + c[13193] + ", errors 13194=" + c[13194];
            if (what == "result")
            {
                string line = "scenariohelpcap result (switch " + (ShortcutOn("scenariohelpcap") ? "on" : "off") + "): would 14020=" + c[14020]
                    + ", would leave 14021=" + c[14021] + ", fixed 13190=" + c[13190] + ", fixed burial 13191=" + c[13191]
                    + ", fixed leave 13192=" + c[13192] + ", errors 13194=" + c[13194] + ", polls 13193=" + c[13193];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "scenariohelpcap <run|result>";
            bool on = ShortcutOn("scenariohelpcap");
            float t = ShcLimit(true), tb = ShcLimit(false);
            bool rows = ShcCap(true, true, t, t, true) && !ShcCap(true, true, t - 0.1f, t, true) && !ShcCap(false, true, t, t, true)
                && !ShcCap(true, false, t, t, true) && !ShcCap(true, true, t, t, false)
                && ShcArmLeave(true, false, false, true) && !ShcArmLeave(true, true, false, true) && !ShcArmLeave(true, false, true, true)
                && !ShcArmLeave(false, false, false, true) && !ShcArmLeave(true, false, false, false);
            int all = 0, fixing = 0;
            float oldest = 0f, now = SimClock.ElapsedTime(TimeUnit.Hours);
            foreach (Situation x in Situation.sAllSituations.ToArray())
            {
                ScenarioSituation s = x as ScenarioSituation;
                if (s == null || s.SituationExited) continue;
                all++;
                if (ShcKey(s) == null || !(s.Child is ScenarioSituation.Fixing)) continue;
                fixing++;
                float since;
                if (sShcSince.TryGetValue(s, out since) && now - since > oldest) oldest = now - since;
            }
            string found = sShcHangAlarm == null || sShcRouteToSim == null ? " (HangAroundBeforeLeaving.mAlarmHandle or RouteToSim NOT FOUND)" : "";
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "scenariohelpcap check (switch " + (on ? "on" : "off") + ", flooding limit " + t + " h, burial " + tb + " h)" + found + ": rows=" + rows + "; live: " + all
                + " scenario situations, " + fixing + " Flooding/BurialGround in Fixing, longest seen " + oldest.ToString("0.00") + " h; verdict: " + verdict + "; " + counters;
        }
    }
}
