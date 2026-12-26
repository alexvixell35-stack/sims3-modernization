using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;

namespace Ts3Fixes
{
    // svcadultpet harness check (docs/2139). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SvcAdultPetCheck run: the rule rows (EA's refusal stays; a human adult stays accepted; an animal stays accepted
        //   with the switch off and is refused with it on) and, live, the grown animals of the active household.
        //   result  one line "svcadultpet result (switch on|off): would 28608=, fixed 28609=, errors 28610=" (also to
        //           ts3native.log for the queue's logRequire)
        public static object SvcAdultPetCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("svcadultpet");
            string counters = "would 28608=" + c[kSapWould] + ", fixed 28609=" + c[kSapFixed] + ", errors 28610=" + c[kSapErrors];
            if (what == "result")
            {
                string line = "svcadultpet result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "svcadultpet <run|result>";
            bool rows = !SapAccept(false, false, true) && !SapAccept(false, true, false) && SapAccept(true, false, true) && SapAccept(true, false, false)
                && SapAccept(true, true, false) && !SapAccept(true, true, true);
            int pets = 0;
            Household h = Household.ActiveHousehold;
            if (h != null)
                foreach (SimDescription d in h.AllSimDescriptions)
                    if (d != null && !d.IsHuman && d.YoungAdultOrAbove) pets++;
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "svcadultpet check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + pets
                + " grown animals in the active household; verdict: " + verdict + "; " + counters;
        }
    }
}
