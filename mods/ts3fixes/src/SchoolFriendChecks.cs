namespace Ts3Fixes
{
    // Harness checks of SchoolFriend.cs (docs/12545). Read-only. run: the pure rows; result: one line "<switch> result
    // (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log for the queue's logRequire)
    public static partial class Fixes
    {
        static object SfCheck(string sw, int would, bool rows, string what)
        {
            int[] c = PatchCounters();
            string arm = "(switch " + (ShortcutOn(sw) ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = sw + " result " + arm + ": would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1] + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            return sw + " check " + arm + ": rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : ShortcutOn(sw) ? "FIXED" : "BROKEN");
        }

        public static object FriendbuswaitCheck(string what)
        {
            return SfCheck("friendbuswait", kSfBus, SfFetch(false, true, true, false) && !SfFetch(true, true, true, false) && !SfFetch(false, false, true, false)
                && !SfFetch(false, true, false, false) && !SfFetch(false, true, true, true), what);
        }

        public static object FriendvisitstaleCheck(string what)
        {
            return SfCheck("friendvisitstale", kSfStale, !SfStale(5, 5, false, false) && SfStale(5, 6, true, true) && !SfStale(-1, 6, true, true)
                && SfStale(-1, 6, true, false) && SfStale(-1, 6, false, true), what);
        }
    }
}
