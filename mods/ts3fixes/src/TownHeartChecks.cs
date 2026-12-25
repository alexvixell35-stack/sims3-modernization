using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness checks of TownHeart.cs (docs/12398). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: EA's row and the hooks; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object LoveletterbarsCheck(string what) { return ThrCheck("loveletterbars", what, kThrLetter); }
        public static object DatecallvenueCheck(string what) { return ThrCheck("datecallvenue", what, kThrVenue); }
        public static object WeddinggiftdeadCheck(string what) { return ThrCheck("weddinggiftdead", what, kThrGift); }

        // would / fixed / errors are three slots in a row
        static object ThrCheck(string sw, string what, int would)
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
            // EA's row is there and bars somebody
            ActionData row = ActionData.Get("Write Love Letter");
            bool rows = sw != "loveletterbars" || !GameUtils.IsInstalled(ProductVersion.EP8) || row != null && row.ActorTraitsRestrictWhenAutonomous != null && row.ActorTraitsRestrictWhenAutonomous.Count > 0;
            string miss = CkLive(sw);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows " + rows + ", hooks " + (string.IsNullOrEmpty(miss) ? "in" : "missing: " + miss) + "; verdict: " + (rows && string.IsNullOrEmpty(miss) ? "OK" : "UNEXPECTED");
        }
    }
}
