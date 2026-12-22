namespace Ts3Fixes
{
    // rhtrybaby harness check (docs/5001). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // RhTryBabyCheck run: the pure rows of the fix's decision.
        //   result  one line "rhtrybaby result (switch on|off): would 43611=, fixed 43610=, errors 43612=" (also to ts3native.log)
        public static object RhTryBabyCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("rhtrybaby");
            if (what == "result")
            {
                string line = "rhtrybaby result (switch " + (on ? "on" : "off") + "): would 43611=" + c[43611] + ", fixed 43610=" + c[43610]
                    + ", errors 43612=" + c[43612] + ", conceived 43613=" + c[43613] + ", refused 43614=" + c[43614];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "rhtrybaby <run|result>";
            bool rows = RtbAction(true, true, true, true) == 3 && RtbAction(true, true, true, false) == 2 && RtbAction(false, true, true, false) == 1 && RtbAction(false, true, true, true) == 0 && RtbAction(true, false, true, true) == 0 && RtbAction(true, true, false, true) == 0;
            return "rhtrybaby check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }
    }
}
