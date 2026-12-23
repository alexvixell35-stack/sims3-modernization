namespace Ts3Fixes
{
    // Harness checks of EventRest.cs (docs/12232). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PromdateageCheck(string what) { return EvrCheck("promdateage", what, kEvrProm); }
        public static object BoothflirtyCheck(string what) { return EvrCheck("boothflirty", what, kEvrBooth); }
        public static object BachelorleftCheck(string what) { return EvrCheck("bachelorleft", what, kEvrLeft); }
        public static object BachelorretryCheck(string what) { return EvrCheck("bachelorretry", what, kEvrRetry); }
        public static object CelebinvitelostCheck(string what) { return EvrCheck("celebinvitelost", what, kEvrCeleb); }

        // would / fixed / errors are three slots in a row
        static object EvrCheck(string sw, string what, int would)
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
            bool rows = !EvrApart(true, true) && !EvrApart(false, false) && EvrApart(true, false) && EvrApart(false, true) && EvrLarger(4f, 1.3f) == 4f && EvrLarger(1.3f, 4f) == 4f && EvrCancelled(false, true) && !EvrCancelled(true, true) && !EvrCancelled(false, false);
            string live = sw == "boothflirty" ? EpLive(typeof(EvrBoothHook), 1) : "";  // a hook that Patch refused shows here
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows || live.Length > 0 ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + (live.Length > 0 ? " (live path: " + live + ")" : "");
        }
    }
}
