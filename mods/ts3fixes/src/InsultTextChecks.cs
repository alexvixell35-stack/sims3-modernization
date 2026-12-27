namespace Ts3Fixes
{
    // Harness checks of InsultText.cs (docs/12547). Read-only.
    public static partial class Fixes
    {
        // <run>: the pure rows; <result>: one line "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object InsulttextfoeCheck(string what)
        {
            return ItxCheck("insulttextfoe", kItxWould, what, ItxLiking(true, -60f, -25f, false) && ItxLiking(true, -1f, -25f, true) && !ItxLiking(true, 0f, -25f, true) && !ItxLiking(true, 60f, -25f, false));
        }

        public static object PhonenodialCheck(string what)
        {
            return ItxCheck("phonenodial", kPndWould, what, ItxLiking(false, -25f, -25f, false) && !ItxLiking(false, -26f, -25f, false) && ItxLiking(false, -60f, -25f, true) && ItxLiking(false, 60f, -25f, false));
        }

        static object ItxCheck(string sw, int slot, string what, bool rows)
        {
            int[] c = PatchCounters();
            string arm = "(switch " + (ShortcutOn(sw) ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = sw + " result " + arm + ": would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            return sw + " check " + arm + ": rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : ShortcutOn(sw) ? "FIXED" : "BROKEN");
        }
    }
}
