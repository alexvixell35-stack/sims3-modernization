namespace Ts3Fixes
{
    // Harness check of StudyGroupPick.cs (docs/12546). Read-only.
    public static partial class Fixes
    {
        // StudygrouppickCheck run: the pure rows; result: one line "studygrouppick result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object StudygrouppickCheck(string what)
        {
            int[] c = PatchCounters();
            string arm = "(switch " + (ShortcutOn("studygrouppick") ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "studygrouppick result " + arm + ": would " + kStgpWould + "=" + c[kStgpWould] + ", fixed " + (kStgpWould + 1) + "=" + c[kStgpWould + 1]
                    + ", errors " + (kStgpWould + 2) + "=" + c[kStgpWould + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "studygrouppick <run|result>";
            bool rows = SgpRoom(8, 8) == 7 && SgpRoom(3, 8) == 3 && SgpRoom(8, 4) == 3 && SgpRoom(8, 1) == 1;
            return "studygrouppick check " + arm + ": rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : ShortcutOn("studygrouppick") ? "FIXED" : "BROKEN");
        }
    }
}
