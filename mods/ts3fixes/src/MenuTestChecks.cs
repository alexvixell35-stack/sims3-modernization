using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;

namespace Ts3Fixes
{
    // Harness checks of MenuTest.cs (docs/12225). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object MenutestendsCheck(string what) { return MnuCheck("menutestends", what, kMnuEnds); }
        public static object HolodiscuserCheck(string what) { return MnuCheck("holodiscuser", what, kMnuDisc); }

        // would / fixed / errors are three slots in a row
        static object MnuCheck(string sw, string what, int would)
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
            bool rows = MnuText(CommodityKind.Bladder, false) == "BladderFailureTooltip" && MnuText(CommodityKind.Energy, false) == "EnergyFailureTooltip" && MnuText(CommodityKind.Temperature, true) == "SimTooColdFailureTooltip" && MnuText(CommodityKind.Temperature, false) == "SimTooHotFailureTooltip" && MnuText(CommodityKind.VampireThirst, false) == null && !MnuStops(BuffNames.Stressed) && !MnuStops(BuffNames.Starving) && MnuStops(BuffNames.Exhausted);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
