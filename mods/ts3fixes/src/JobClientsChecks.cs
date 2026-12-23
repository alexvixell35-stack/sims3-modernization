namespace Ts3Fixes
{
    // Harness checks of JobClients.cs (docs/9202). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object StylistofferCheck(string what) { return JclCheck("stylistoffer", what, kJclOffer); }
        public static object StylistnoparentCheck(string what) { return JclCheck("stylistnoparent", what, kJclParent); }
        public static object StylistsolicitCheck(string what) { return JclCheck("stylistsolicit", what, kJclAsk); }
        public static object MakeoveragainCheck(string what) { return JclCheck("makeoveragain", what, kJclAgain); }
        public static object ClientholdCheck(string what) { return JclCheck("clienthold", what, kJclHold); }
        public static object RenotraitsCheck(string what) { return JclCheck("renotraits", what, kJclTraits); }
        public static object RenodarkCheck(string what) { return JclCheck("renodark", what, kJclDark); }
        public static object RenoreviewCheck(string what) { return JclCheck("renoreview", what, kJclReview); }
        public static object SelfemployedwishCheck(string what) { return JclCheck("selfemployedwish", what, kJclSelf); }

        // would / fixed / errors are three slots in a row
        static object JclCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = JclReviewCounts(true, false, true) && !JclReviewCounts(true, true, true) && !JclReviewCounts(true, false, false) && !JclReviewCounts(false, false, true) && JclHasHome(true, true, true, false) && !JclHasHome(true, true, true, true) && !JclHasHome(true, false, false, false) && PlcRows();
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + " " + PlcState() + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
