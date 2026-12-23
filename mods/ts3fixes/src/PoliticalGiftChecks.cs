using Sims3.Gameplay.Careers;

namespace Ts3Fixes
{
    // politicalgift harness check (docs/3502). Read-only.
    public static partial class Fixes
    {
        // PoliticalGiftCheck run: the decision rows. Already Political: EA's body; Business with a pending Political transfer:
        //   remember; Business with no pending transfer or one to another career: EA's body.
        //   result  one line "politicalgift result (switch on|off): would 34616=, pending 34617=, applied 34618=, dropped 34619=, errors 34620="
        public static object PoliticalGiftCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("politicalgift");
            string counts = "would 34616=" + c[kPgqWould] + ", pending 34617=" + c[kPgqPending] + ", applied 34618=" + c[kPgqApplied] + ", dropped 34619=" + c[kPgqDropped] + ", errors 34620=" + c[kPgqErrors];
            if (what == "result")
            {
                string line = "politicalgift result (switch " + (on ? "on" : "off") + "): " + counts;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "politicalgift <run|result>";
            bool rows = PgqDecide(true, OccupationNames.Political) == 0 && PgqDecide(false, OccupationNames.Political) == 1
                && PgqDecide(false, OccupationNames.Undefined) == 0 && PgqDecide(false, OccupationNames.Medical) == 0;
            return "politicalgift check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; " + counts;
        }
    }
}
