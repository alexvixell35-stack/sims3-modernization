namespace Ts3Fixes
{
    // Harness check of SpaceRidePay.cs (docs/12253). Read-only.
    public static partial class Fixes
    {
        // run: the pure rows; result: one line "spacesimpay result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SpacesimpayCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("spacesimpay");
            if (what == "result")
            {
                string line = "spacesimpay result (switch " + (on ? "on" : "off") + "): would " + kSprdPay + "=" + c[kSprdPay] + ", fixed " + (kSprdPay + 1) + "=" + c[kSprdPay + 1]
                    + ", errors " + (kSprdPay + 2) + "=" + c[kSprdPay + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "spacesimpay <run|result>";
            bool rows = SprdNobody(false, false) && !SprdNobody(true, false) && !SprdNobody(false, true) && !SprdNobody(true, true);
            return "spacesimpay check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
