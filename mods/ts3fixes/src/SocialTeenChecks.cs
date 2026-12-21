using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Services;

namespace Ts3Fixes
{
    // socialteen harness check (docs/2516). Read-only.
    public static partial class Fixes
    {
        // SocialTeenCheck run: rows for the drop and answer rules; live: social worker child-abuse visits now and the humans in
        //   their collect lists who are no longer children (EA would take them).
        //   result  one line (also written to ts3native.log): would 14300, fixed 13300, errors 13303, aging 13301, leave 13302
        public static object SocialTeenCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "socialteen: kept home 13300=" + c[13300] + ", aging given back 13301=" + c[13301] + ", visits to leave 13302=" + c[13302] + ", errors 13303=" + c[13303];
            if (what == "result")
            {
                string line = "socialteen result (switch " + (ShortcutOn("socialteen") ? "on" : "off") + "): would 14300=" + c[14300]
                    + ", fixed 13300=" + c[13300] + ", errors 13303=" + c[13303] + ", aging given back 13301=" + c[13301] + ", visits to leave 13302=" + c[13302];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "socialteen <run|result>";
            bool on = ShortcutOn("socialteen");
            bool rows = StDrop(true, false) && !StDrop(true, true) && !StDrop(false, false)
                && StAnswer(true, false, 0, true, false) && !StAnswer(true, true, 0, true, false) && StAnswer(true, true, 1, true, false)
                && StAnswer(true, true, 0, false, false) && !StAnswer(false, false, 1, true, true);
            int visits = 0, teens = 0;
            if (sStCollect != null)
                foreach (SocialWorkerChildAbuseSituation sw in Situation.GetSituations<SocialWorkerChildAbuseSituation>())
                {
                    if (sw == null || sw.SituationExited) continue;
                    visits++;
                    List<Sim> l = sStCollect.GetValue(sw) as List<Sim>;
                    if (l != null) foreach (Sim s in l) if (s != null && s.SimDescription != null && StDrop(s.SimDescription.IsHuman, s.SimDescription.ChildOrBelow)) teens++;
                }
            string verdict = !rows ? "UNEXPECTED" : teens > 0 ? (on ? "PENDING (dropped at arrival)" : "BROKEN") : on ? "FIXED" : "OK";
            return "socialteen check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + visits + " visits, " + teens
                + " aged-up Sims still on a collect list; verdict: " + verdict + "; " + counters;
        }
    }
}
