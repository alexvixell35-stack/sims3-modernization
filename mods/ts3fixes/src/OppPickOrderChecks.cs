using Sims3.Gameplay.Opportunities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // opppickorder harness check (docs/3507). Read-only.
    public static partial class Fixes
    {
        // OppPickOrderCheck run: EA's table per category and world, and the cheap filters.
        //   result  one line "opppickorder result (switch on|off): would 34656=, fast 34657=, skipped 34658=, errors 34659="
        public static object OppPickOrderCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("opppickorder");
            string counts = "would 34656=" + c[kOpoWould] + ", fast 34657=" + c[kOpoFast] + ", skipped 34658=" + c[kOpoSkipped] + ", errors 34659=" + c[kOpoErrors];
            if (what == "result")
            {
                string line = "opppickorder result (switch " + (on ? "on" : "off") + "): " + counts;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "opppickorder <run|result>";
            OpportunityAvailability ph = OpportunityAvailability.Phone;
            bool rows = OpoTable(OpportunityCategory.None, WorldName.Egypt, false) == "sAdventureEgyptOpportunityList"
                && OpoTable(OpportunityCategory.None, WorldName.SunsetValley, false) == "sSkillOpportunityList"
                && OpoTable(OpportunityCategory.Special, WorldName.SunsetValley, false) == null
                && OpoTable(OpportunityCategory.Special, WorldName.SunsetValley, true) == "sCelebritySystemOpportunityList"
                && OpoCheap(ph, ph, false, 1f) && !OpoCheap(ph, (OpportunityAvailability)0, false, 1f) && !OpoCheap(ph, ph, true, 1f) && !OpoCheap(ph, ph, false, 0f);
            return "opppickorder check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; " + counts;
        }
    }
}
