namespace Ts3Fixes
{
    // Harness checks of GuestRules.cs (docs/9501). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object InvitedletinCheck(string what) { return GstCheck("invitedletin", what, kGstLetIn); }
        public static object CallboxguestsCheck(string what) { return GstCheck("callboxguests", what, kGstBuzz); }
        public static object CallmealgroupCheck(string what) { return GstCheck("callmealgroup", what, kGstMeal); }

        // would / fixed / errors are three slots in a row
        static object GstCheck(string sw, string what, int would)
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
            bool rows = GstLetIn(true, true, true, 0f, -20f) && GstLetIn(true, true, true, -20f, -20f) && !GstLetIn(true, true, true, -50f, -20f) && !GstLetIn(false, true, true, 0f, -20f)
                && !GstLetIn(true, false, true, 0f, -20f) && !GstLetIn(true, true, false, 0f, -20f);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
