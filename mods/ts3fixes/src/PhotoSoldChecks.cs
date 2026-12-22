namespace Ts3Fixes
{
    // photosold harness check (docs/3104). Read-only.
    public static partial class Fixes
    {
        // PhotoSoldCheck run: the hook's rule on objects that are not photos (null, a string, a boxed number): none applies.
        //   result  one line "photosold result (switch on|off): would 32232=, sent 32233=, errors 32234="
        //           (also to ts3native.log for the queue's logRequire)
        public static object PhotoSoldCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("photosold");
            string counters = "would 32232=" + c[kPsWould] + ", sent 32233=" + c[kPsFixed] + ", errors 32234=" + c[kPsErrors];
            if (what == "result")
            {
                string line = "photosold result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "photosold <run|result>";
            bool rows = !PsApplies(null) && !PsApplies("photo") && !PsApplies(1);
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "photosold check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + verdict + "; " + counters;
        }
    }
}
