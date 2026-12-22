namespace Ts3Fixes
{
    // coworkerfill harness check (docs/4803). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // CoworkerFillCheck run: the fixed pick on fixed rows (rejected candidates dropped, the first accepted-and-hired wins, an
        //   all-rejected set ends with -1) and the EA member handles.
        //   result  counters 42430 would, 42431 fixed, 42432 errors, 42433 hired; also written to ts3native.log
        public static object CoworkerFillCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "coworkerfill result (switch " + (ShortcutOn("coworkerfill") ? "on" : "off") + "): would " + kCwfWould + "=" + c[kCwfWould]
                    + ", fixed " + kCwfFixed + "=" + c[kCwfFixed] + ", errors " + kCwfErrors + "=" + c[kCwfErrors] + ", hired " + kCwfHired + "=" + c[kCwfHired];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "coworkerfill <run|result>";
            int r1, r2, r3;
            bool rows = CwfPick(new bool[] { false, false }, new bool[] { true, true }, new int[] { 1, 0 }, out r1) == -1 && r1 == 2
                && CwfPick(new bool[] { false, true, true }, new bool[] { true, false, true }, new int[] { 0, 1, 2 }, out r2) == 2 && r2 == 1
                && CwfPick(new bool[] { true }, new bool[] { false }, new int[] { 0 }, out r3) == -1 && r3 == 0;
            bool handles = sCwfConsider != null && sCwfParams != null;
            bool on = ShortcutOn("coworkerfill");
            return "coworkerfill check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", handles=" + handles + "; verdict: " + (!rows || !handles ? "UNEXPECTED" : on ? "FIXED" : "BROKEN")
                + "; would=" + c[kCwfWould] + ", fixed=" + c[kCwfFixed] + ", errors=" + c[kCwfErrors];
        }
    }
}
