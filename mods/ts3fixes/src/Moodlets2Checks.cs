using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // Harness checks of Moodlets2.cs (docs/12245). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object MassagebackacheCheck(string what) { return MduCheck("massagebackache", what, kMduBack); }
        public static object VibrateamusedCheck(string what) { return MduCheck("vibrateamused", what, kMduBed); }
        public static object PrankamusedCheck(string what) { return MduCheck("prankamused", what, kMduPrank); }

        // would / fixed / errors are three slots in a row
        static readonly int[] sMduBase = new int[3];

        // "base" notes the counters, "result" gives what came since: normal play counts too while the switch is on.
        static object MduCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "base") { for (int k = 0; k < 3; k++) sMduBase[k] = c[would + k]; return sw + " base"; }
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + (c[would] - sMduBase[0]) + ", fixed " + (would + 1) + "=" + (c[would + 1] - sMduBase[1])
                    + ", errors " + (would + 2) + "=" + (c[would + 2] - sMduBase[2]);
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|base|result>";
            bool rows = MduEnded(ExitReason.StageComplete, ExitReason.None) && !MduEnded(ExitReason.None, ExitReason.None) && !MduEnded(ExitReason.StageComplete | ExitReason.UserCanceled, ExitReason.None) && !MduEnded(ExitReason.StageComplete, ExitReason.UserCanceled) && MduHeals(MassageTable.MassageType.Swedish) && MduHeals(MassageTable.MassageType.DeepTissue) && !MduHeals(MassageTable.MassageType.HotStone) && MduBedAmused(BuffNames.Amused, Origin.FromVibratingBed) && !MduBedAmused(BuffNames.Amused, Origin.None) && !MduBedAmused(BuffNames.Excited, Origin.FromVibratingBed)
                && MduPrankAmused(BuffNames.Amused, Origin.FromFairy) && MduPrankAmused(BuffNames.Amused, Origin.FromBartenderMixologyAdvice) && !MduPrankAmused(BuffNames.Amused, Origin.None) && !MduPrankAmused(BuffNames.Amused, Origin.FromVibratingBed) && !MduPrankAmused(BuffNames.Scared, Origin.FromFairy);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
