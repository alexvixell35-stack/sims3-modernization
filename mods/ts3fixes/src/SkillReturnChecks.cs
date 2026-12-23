namespace Ts3Fixes
{
    // Harness checks of SkillReturn.cs (docs/10102). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SkillreturnCheck(string what) { return SkrCheck("skillreturn", what, kSkrBack); }
        public static object BaitrememberCheck(string what) { return SkrCheck("baitremember", what, kSkrBait); }

        // would / fixed / errors are three slots in a row
        static object SkrCheck(string sw, string what, int would)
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
            bool rows = SkrCut(Sims3.Gameplay.Actors.ExitReason.MoodFailure, true, false) && !SkrCut(Sims3.Gameplay.Actors.ExitReason.MoodFailure, false, false) && !SkrCut(Sims3.Gameplay.Actors.ExitReason.MoodFailure | Sims3.Gameplay.Actors.ExitReason.UserCanceled, true, true)
                && SkrCut(Sims3.Gameplay.Actors.ExitReason.StageComplete, true, true) && !SkrCut(Sims3.Gameplay.Actors.ExitReason.StageComplete, true, false) && SkrCut(Sims3.Gameplay.Actors.ExitReason.HigherPriorityNext, false, false)
                && !SkrCut(Sims3.Gameplay.Actors.ExitReason.Finished, true, false) && SkrOtherOrder(true, false, 5, 1, 2) && !SkrOtherOrder(true, true, 5, 1, 2) && !SkrOtherOrder(true, false, 1, 1, 2) && !SkrOtherOrder(true, false, 2, 1, 2) && !SkrOtherOrder(false, false, 5, 1, 2) && UrnRows() && PlcRows()
                && SkrCut(SkrWhy(Sims3.Gameplay.Actors.ExitReason.UserCanceled, true, Sims3.Gameplay.Actors.ExitReason.UserCanceled, false), false, false) && !SkrCut(SkrWhy(Sims3.Gameplay.Actors.ExitReason.UserCanceled, true, Sims3.Gameplay.Actors.ExitReason.UserCanceled, true), true, true)
                && !SkrCut(SkrWhy(Sims3.Gameplay.Actors.ExitReason.UserCanceled, false, Sims3.Gameplay.Actors.ExitReason.None, false), true, true) && !SkrCut(SkrWhy(Sims3.Gameplay.Actors.ExitReason.UserCanceled | Sims3.Gameplay.Actors.ExitReason.CanceledByScript, true, Sims3.Gameplay.Actors.ExitReason.UserCanceled, false), true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + " " + PlcState() + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
