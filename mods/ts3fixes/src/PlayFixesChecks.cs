namespace Ts3Fixes
{
    // Harness checks of PlayFixes.cs (docs/7902). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SerenadepianoCheck(string what) { return LnpCheck("serenadepiano", what, kLnpPiano); }
        public static object JamownkeepCheck(string what) { return LnpCheck("jamownkeep", what, kLnpJam); }
        public static object BandgoneCheck(string what) { return LnpCheck("bandgone", what, kLnpBand); }
        public static object ResetusersCheck(string what) { return LnpCheck("resetusers", what, kLnpUsers); }
        public static object GamespectatorCheck(string what) { return LnpCheck("gamespectator", what, kLnpWatch); }
        public static object PausedbuffresetCheck(string what) { return LnpCheck("pausedbuffreset", what, kLnpBuff); }
        public static object ArcadefreehomeCheck(string what) { return LnpCheck("arcadefreehome", what, kLnpArcade); }
        public static object DancefloornearCheck(string what) { return LnpCheck("dancefloornear", what, kLnpNear); }
        public static object DancemusiconceCheck(string what) { return LnpCheck("dancemusiconce", what, kLnpMusic); }
        public static object BubblewatchendCheck(string what) { return LnpCheck("bubblewatchend", what, kLnpBubble); }
        public static object LightsafterresetCheck(string what) { return LnpCheck("lightsafterreset", what, kLnpLights); }
        public static object FoosballstuckCheck(string what) { return LnpCheck("foosballstuck", what, kLnpFoos); }
        public static object KegstandselfCheck(string what) { return LnpCheck("kegstandself", what, kLnpKegSelf); }
        public static object KegstandresetCheck(string what) { return LnpCheck("kegstandreset", what, kLnpKegReset); }

        // would / fixed / errors are three slots in a row
        static object LnpCheck(string sw, string what, int would)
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
            bool rows = LnpGone(false, false, false, false) && !LnpGone(true, false, true, true) && LnpGone(false, true, true, true) && !LnpGone(false, true, false, true) && !LnpGone(false, true, true, false) && LnpFloorOrder(true, false, 1f, 9f, true, 3, -1) == -1 && LnpFloorOrder(false, false, 1f, 9f, true, 3, -1) > 0 && LnpFloorOrder(false, false, 1f, 9f, false, 3, -1) < 0;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
