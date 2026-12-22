namespace Ts3Fixes
{
    // Harness checks of SnRabbitHoles.cs (docs/6800). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object VaultTriviaRankCheck(string what) { return SnrCheck("vaulttriviarank", what, kSnrRank); }
        public static object RhCancelPayCheck(string what) { return SnrCheck("rhcancelpay", what, kSnrPay); }
        public static object CaravanTnsCheck(string what) { return SnrCheck("caravantns", what, kSnrTns); }

        // would / fixed / errors are three slots in a row
        static object SnrCheck(string sw, string what, int would)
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
            bool rows = SnrPlace(50f, new float[] { 5f, 20f, 50f }) == 1 && SnrPlace(5f, new float[] { 5f, 20f, 50f }) == 3 && SnrPlace(20f, new float[] { 20f, 20f }) == 1
                && SnrCut(Sims3.Gameplay.Actors.ExitReason.None, Sims3.Gameplay.Actors.ExitReason.UserCanceled) && !SnrCut(Sims3.Gameplay.Actors.ExitReason.None, Sims3.Gameplay.Actors.ExitReason.StageComplete | Sims3.Gameplay.Actors.ExitReason.HigherPriorityNext)
                && SnrCut(Sims3.Gameplay.Actors.ExitReason.Finished, Sims3.Gameplay.Actors.ExitReason.Finished | Sims3.Gameplay.Actors.ExitReason.UserCanceled) && !SnrCut(Sims3.Gameplay.Actors.ExitReason.Finished, Sims3.Gameplay.Actors.ExitReason.Finished);  // Finished left from an earlier action
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
