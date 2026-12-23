using Sims3.Gameplay.Autonomy;

namespace Ts3Fixes
{
    // Harness checks of SnFollowups.cs (docs/6903). Read-only.
    public static partial class Fixes
    {
        public static object MotiveFillSwapCheck(string what) { return SfuCheck("motivefillswap", what, kSfuFill); }
        public static object UnbreakableMoreCheck(string what) { return SfuCheck("unbreakablemore", what, kSfuBreak); }
        public static object GraffitiQueueCheck(string what) { return SfuCheck("graffitiqueue", what, kSfuPaint); }

        // would / fixed / errors are three slots in a row
        static object SfuCheck(string sw, string what, int would)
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
            bool rows = SfuInstead(CommodityKind.Energy, true, false) == CommodityKind.AlienBrainPower && SfuInstead(CommodityKind.Hygiene, false, true) == CommodityKind.MermaidDermalHydration
                && SfuInstead(CommodityKind.Energy, false, true) == CommodityKind.None && SfuInstead(CommodityKind.Hygiene, true, false) == CommodityKind.None && SfuInstead(CommodityKind.Fun, true, true) == CommodityKind.None
                && SfuTaken(true, false) && !SfuTaken(true, true) && !SfuTaken(false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
