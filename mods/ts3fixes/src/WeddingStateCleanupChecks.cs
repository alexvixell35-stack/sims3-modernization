using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Situations;

namespace Ts3Fixes
{
    // weddingstatecleanup harness check (docs/2544). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // WeddingStateCleanupCheck run: switch, whether EA's ClearSituationSpecificInteractions was found, live wedding
        //   ceremonies and their current state; result: counters 13440-13441.
        public static object WeddingStateCleanupCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "weddingstatecleanup: cleaned 13440=" + c[kWscDone] + ", errors 13441=" + c[kWscErrors];
            if (what == "result") return counters;
            if (what != "run") return "weddingstatecleanup <run|result>";
            bool on = ShortcutOn("weddingstatecleanup");
            int n = 0;
            string states = "";
            foreach (Situation s in Situation.sAllSituations)
            {
                WeddingCeremony w = s as WeddingCeremony;
                if (w == null || w.SituationExited) continue;
                n++;
                states += (w.Child == null ? "none" : w.Child.GetType().Name) + " ";
            }
            string verdict = sWscClear == null ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "weddingstatecleanup check (switch " + (on ? "on" : "off") + ", base method " + (sWscClear != null) + "): live ceremonies "
                + n + (n > 0 ? " [" + states.Trim() + "]" : "") + "; verdict: " + verdict + "; " + counters;
        }
    }
}
