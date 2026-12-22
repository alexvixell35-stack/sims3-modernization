using System.Collections.Generic;

namespace Ts3Fixes
{
    // venuemotivelock harness check (docs/2196). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // VenueMotiveLockCheck run: the restore rule. Rows: no memory (EA's rule) restores every frozen lock kind once; with a
        //   memory only the remembered kinds go, the others are kept (counted); an empty memory restores nothing.
        //   result  one line "venuemotivelock result (switch on|off, own on|off): would leave 29608=, fixed leave 29609=,
        //           would select 29610=, fixed select 29611=, kinds 29612=, kept 29613=, no memory 29614=, errors 29615="
        //           (also to ts3native.log for the queue's logRequire)
        public static object VenueMotiveLockCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("venuemotivelock"), own = ShortcutOn("venuemotivelockown");
            string counters = "would leave 29608=" + c[kVmlWouldLeave] + ", fixed leave 29609=" + c[kVmlFixedLeave] + ", would select 29610=" + c[kVmlWouldSel]
                + ", fixed select 29611=" + c[kVmlFixedSel] + ", kinds 29612=" + c[kVmlKinds] + ", kept 29613=" + c[kVmlKept] + ", no memory 29614=" + c[kVmlNoMemory]
                + ", errors 29615=" + c[kVmlErrors];
            string sw = "switch " + (on ? "on" : "off") + ", own " + (own ? "on" : "off");
            if (what == "result")
            {
                string line = "venuemotivelock result (" + sw + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "venuemotivelock <run|result>";
            string energy = "Energy", hygiene = "Hygiene";
            List<string> frozen = new List<string>(new string[] { energy, hygiene, energy });
            int kept, kept2, kept3;
            List<string> all = VmlToRestore(frozen, null, out kept);
            List<string> mine = VmlToRestore(frozen, new List<string>(new string[] { hygiene }), out kept2);
            List<string> none = VmlToRestore(frozen, new List<string>(), out kept3);
            bool rows = all.Count == 2 && all[0] == energy && all[1] == hygiene && kept == 0
                && mine.Count == 1 && mine[0] == hygiene && kept2 == 2
                && none.Count == 0 && kept3 == 3;
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "venuemotivelock check (" + sw + "): rows=" + rows + "; verdict: " + verdict + "; " + counters;
        }
    }
}
