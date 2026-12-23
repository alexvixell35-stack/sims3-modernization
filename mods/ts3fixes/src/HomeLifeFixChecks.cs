namespace Ts3Fixes
{
    // Harness checks of HomeLifeFix.cs (docs/12277). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PutdownherefirstCheck(string what) { return HlfCheck("putdownherefirst", what, kHlfChild); }
        public static object PetputdownfirstCheck(string what) { return HlfCheck("petputdownfirst", what, kHlfPet); }
        public static object ColdfireplaceCheck(string what) { return HlfCheck("coldfireplace", what, kHlfCold); }
        public static object HackcancelCheck(string what) { return HlfCheck("hackcancel", what, kHlfHack); }
        public static object ForumreplyfirstCheck(string what) { return HlfCheck("forumreplyfirst", what, kHlfForum); }

        static object HlfCheck(string sw, string what, int would)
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
            bool rows = HlfBefore(false, false, false, false, 0) && !HlfBefore(true, true, false, false, 0) && !HlfBefore(false, true, false, false, 0) && !HlfBefore(false, false, true, false, 0)
                && !HlfBefore(false, false, false, true, 0) && !HlfBefore(false, false, false, false, 1) && !HlfBefore(false, false, false, false, -1)
                && HlfCold(false, true) && !HlfCold(true, true) && !HlfCold(false, false) && HlfGrants(true, true) && !HlfGrants(false, true) && !HlfGrants(true, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
