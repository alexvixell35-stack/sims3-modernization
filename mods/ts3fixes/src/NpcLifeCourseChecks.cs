using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // npcchildtrait, retiredstay harness checks (docs/12411). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // run: the pure rule and the hook. result: the counter line, also written to ts3native.log.
        public static object NpcChildTraitCheck(string what)
        {
            const CASAgeGenderFlags child = CASAgeGenderFlags.Child, teen = CASAgeGenderFlags.Teen;
            bool rows = NlcUntaught(child, true, false, false) && !NlcUntaught(child, true, true, false) && !NlcUntaught(child, true, false, true)
                && !NlcUntaught(child, false, false, false) && !NlcUntaught(teen, true, false, false);
            return NlcCheck("npcchildtrait", what, rows, sNlcTraitSwaps, kNlcTraitWould, kNlcTraitFixed, kNlcTraitErrors);
        }

        public static object RetiredStayCheck(string what)
        {
            bool rows = NlcRests(true, true, false) && NlcRests(true, false, true) && !NlcRests(true, false, false) && !NlcRests(false, true, false);
            return NlcCheck("retiredstay", what, rows, sNlcRetSwaps, kNlcRetWould, kNlcRetFixed, kNlcRetErrors);
        }

        static object NlcCheck(string name, string what, bool rows, int swaps, int would, int done, int errors)
        {
            int[] c = PatchCounters();
            string counters = "would " + would + "=" + c[would] + ", fixed " + done + "=" + c[done] + ", errors " + errors + "=" + c[errors];
            string head = name + " " + (what == "result" ? "result" : "check") + " (switch " + (ShortcutOn(name) ? "on" : "off") + "): ";
            if (what == "result") { string line = head + counters; DiagLine(line); return line; }
            if (what != "run") return name + " <run|result>";
            return head + "rows " + rows + ", hook " + (swaps > 0) + "; verdict: " + (rows && swaps > 0 ? "OK" : "UNEXPECTED") + "; " + counters;
        }
    }
}
