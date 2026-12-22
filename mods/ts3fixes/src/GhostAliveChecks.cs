using Sims3.Gameplay.Autonomy;

namespace Ts3Fixes
{
    // Harness checks of GhostAlive.cs (docs/7402). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object OppGhostTargetCheck(string what) { return GafCheck("oppghosttarget", what, kGafOpp); }
        public static object GhostPlayableAwayCheck(string what) { return GafCheck("ghostplayableaway", what, kGafAway); }
        public static object GhostAnniversaryCheck(string what) { return GafCheck("ghostanniversary", what, kGafAnni); }
        public static object GhostLookAtsCheck(string what) { return GafCheck("ghostlookats", what, kGafLook); }
        public static object GhostInvestCheck(string what) { return GafCheck("ghostinvest", what, kGafInvest); }
        public static object GhostRomanceCheck(string what) { return GafCheck("ghostromance", what, kGafLove); }
        public static object GhostPlayDateCheck(string what) { return GafCheck("ghostplaydate", what, kGafPlay); }
        public static object GhostNpcPartyCheck(string what) { return GafCheck("ghostnpcparty", what, kGafParty); }
        public static object GhostWorkCheck(string what) { return GafCheck("ghostwork", what, kGafWork); }
        public static object GhostUrnKeepCheck(string what) { return GafCheck("ghosturnkeep", what, kGafUrn); }

        // would / fixed / errors are three slots in a row
        static object GafCheck(string sw, string what, int would)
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
            bool rows = GafPlayable(true, true, false, false) && !GafPlayable(true, false, false, false) && !GafPlayable(true, true, true, false) && !GafPlayable(true, true, false, true) && !GafPlayable(false, true, false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
