namespace Ts3Fixes
{
    // robotrepairshock harness check (docs/5502). Read-only.
    public static partial class Fixes
    {
        // RobotRepairShockCheck run: decision rows and the outlier types found.
        //   result  one line "robotrepairshock result (switch on|off): would 46630=, fixed 46631=, errors 46632="
        //           (also to ts3native.log for the queue's logRequire)
        public static object RobotRepairShockCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("robotrepairshock");
            if (what == "result")
            {
                string line = "robotrepairshock result (switch " + (on ? "on" : "off") + "): would 46630=" + c[kRrsWould] + ", fixed 46631=" + c[kRrsFixed]
                    + ", errors 46632=" + c[kRrsErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "robotrepairshock <run|result>";
            bool rows = RrsEnergize(true, true, true) && !RrsEnergize(false, true, true) && !RrsEnergize(true, false, true) && !RrsEnergize(true, true, false);
            int types = 0;
            if (sRrsTypes != null) foreach (System.Type t in sRrsTypes) if (t != null) types++;
            return "robotrepairshock check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; outlier repair types found " + types
                + " of 4; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
