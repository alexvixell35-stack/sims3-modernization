namespace Ts3Fixes
{
    // Harness check of SecondRoommate.cs (docs/12541). Read-only.
    public static partial class Fixes
    {
        // SecondroommateCheck run: the pure rows; result: one line "secondroommate result (switch on|off): would N=, fixed N=,
        // errors N=" (also to ts3native.log for the queue's logRequire)
        public static object SecondroommateCheck(string what)
        {
            int[] c = PatchCounters();
            string arm = "(switch " + (ShortcutOn("secondroommate") ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "secondroommate result " + arm + ": would " + kSrmWould + "=" + c[kSrmWould] + ", fixed " + (kSrmWould + 1) + "=" + c[kSrmWould + 1]
                    + ", errors " + (kSrmWould + 2) + "=" + c[kSrmWould + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "secondroommate <run|result>";
            bool rows = SrmMax(true, true, 1, 1, true, true) == 2 && SrmMax(true, true, 3, 2, true, true) == 4
                && SrmMax(true, true, 1, 2, true, true) == -1   // below the maximum: EA adds him
                && SrmMax(true, false, 0, 0, true, true) == -1  // service off: EA starts it
                && SrmMax(true, true, 1, 1, true, false) == -1  // household full
                && SrmMax(true, true, 1, 1, false, true) == -1 && SrmMax(false, true, 1, 1, true, true) == -1;
            return "secondroommate check " + arm + ": rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : ShortcutOn("secondroommate") ? "FIXED" : "BROKEN");
        }
    }
}
