using Sims3.Gameplay.StoryProgression;

namespace Ts3Fixes
{
    // sperrorclone harness check (docs/4008). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SpErrorCloneCheck run: rows for the touch rule, plus the live demographics by overload family.
        //   result  one line "sperrorclone result (switch on|off): would 37680=, fixed 37681=, skipped 37682=, fallback 37683=, errors 37684="
        //           (also to ts3native.log)
        public static object SpErrorCloneCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "would 37680=" + c[kEzWould] + ", fixed 37681=" + c[kEzServed] + ", skipped 37682=" + c[kEzSkipped] + ", fallback 37683="
                + c[kEzFallback] + ", errors 37684=" + c[kEzErrors];
            if (what == "result")
            {
                string line = "sperrorclone result (switch " + (ShortcutOn("sperrorclone") ? "on" : "off") + "): " + counters + "; CalculateNewError "
                    + (sEzSwapped ? "swapped" : "not swapped");
                DiagLine(line);
                return line;
            }
            if (what != "run") return "sperrorclone <run|result>";
            bool on = ShortcutOn("sperrorclone");
            bool rows = EzTouched(kEzHh | kEzSim, kEzSim) && !EzTouched(kEzHh | kEzSim, kEzRel) && EzTouched(kEzRel, kEzRel | kEzHh) && !EzTouched(0, kEzLot | kEzHh | kEzSim | kEzRel);
            int all = 0, lot = 0, hh = 0, sim = 0, rel = 0, none = 0;
            Demographics d = null;
            object svc = typeof(StoryProgressionService).GetField("sService", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).GetValue(null);
            if (svc != null) d = typeof(StoryProgressionService).GetField("mDemographics", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(svc) as Demographics;
            if (d != null)
                foreach (Demographics.Demographic x in d.DemographicList)
                {
                    int b = EzTypeBits(x.GetType());
                    all++;
                    if ((b & kEzLot) != 0) lot++;
                    if ((b & kEzHh) != 0) hh++;
                    if ((b & kEzSim) != 0) sim++;
                    if ((b & kEzRel) != 0) rel++;
                    if (b == 0) none++;
                }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "sperrorclone check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", CalculateNewError " + (sEzSwapped ? "swapped" : "not swapped")
                + "; live: " + all + " demographics, by family lot " + lot + ", household " + hh + ", Sim " + sim + ", relationship " + rel + ", none " + none
                + "; verdict: " + verdict + "; " + counters;
        }
    }
}
