namespace Ts3Fixes
{
    // Harness check of PetAdoptTeen.cs (docs/12313). Read-only.
    public static partial class Fixes
    {
        // run: the pure rows; result: one line with the switch and the counters
        public static object PetadoptteenCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("petadoptteen");
            if (what == "result")
            {
                string line = "petadoptteen result (switch " + (on ? "on" : "off") + "): would " + kPadWould + "=" + c[kPadWould] + ", fixed " + kPadFixed + "=" + c[kPadFixed]
                    + ", errors " + kPadErrors + "=" + c[kPadErrors] + ", nobody named " + kPadNobody + "=" + c[kPadNobody];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "petadoptteen <run|result>";
            bool rows = PadNobody(0, 0) && !PadNobody(1, 0) && !PadNobody(0, 1) && !PadNobody(2, 2);
            return "petadoptteen check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
