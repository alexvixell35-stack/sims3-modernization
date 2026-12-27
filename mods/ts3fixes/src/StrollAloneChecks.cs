using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // Harness checks of StrollAlone.cs (docs/12548). Read-only.
    public static partial class Fixes
    {
        // <run>: the pure rows; <result>: one line "strollalone result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object StrollaloneCheck(string what)
        {
            int[] c = PatchCounters();
            string arm = "(switch " + (ShortcutOn("strollalone") ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "strollalone result " + arm + ": would " + kStaWould + "=" + c[kStaWould] + ", fixed " + (kStaWould + 1) + "=" + c[kStaWould + 1] + ", errors " + (kStaWould + 2) + "=" + c[kStaWould + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "strollalone <run|result>";
            bool rows = StaGoodTime(false, false, false, false) && !StaGoodTime(true, false, false, false) && !StaGoodTime(false, true, false, false)
                && !StaGoodTime(false, false, true, false) && !StaGoodTime(false, false, false, true)
                && StaWet(Weather.Rain) && StaWet(Weather.Snow) && StaWet(Weather.Hail) && !StaWet(Weather.Sunny) && !StaWet(Weather.Fog) && !StaWet(Weather.None);
            return "strollalone check " + arm + ": rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : ShortcutOn("strollalone") ? "FIXED" : "BROKEN");
        }
    }
}
