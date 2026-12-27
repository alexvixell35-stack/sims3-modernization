namespace Ts3Fixes
{
    // Harness checks of HolidayDay.cs (docs/12565). Read-only.
    public static partial class Fixes
    {
        static string HdLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }

        public static object ShortseasonholidayCheck(string what)
        {
            return what == "result" ? HdLine("shortseasonholiday", kHdShort) : "shortseasonholiday <result>";
        }

        public static object OwnholidaypartyCheck(string what)
        {
            return what == "result" ? HdLine("ownholidayparty", kHdOwn) : "ownholidayparty <result>";
        }
    }
}
