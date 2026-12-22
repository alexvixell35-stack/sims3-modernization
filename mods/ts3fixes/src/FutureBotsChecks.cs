namespace Ts3Fixes
{
    // Harness checks of FutureBots.cs (docs/11400). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object BotstationfirstCheck(string what) { return FbtCheck("botstationfirst", what, kFbtStation); }
        public static object BotchefwhoCheck(string what) { return FbtCheck("botchefwho", what, kFbtChef); }
        public static object BotstationcancelCheck(string what) { return FbtCheck("botstationcancel", what, kFbtCancel); }
        public static object BotbuildonCheck(string what) { return FbtCheck("botbuildon", what, kFbtBuild); }
        public static object BotownchoiceCheck(string what) { return FbtCheck("botownchoice", what, kFbtChoice); }
        public static object BotrepairnextCheck(string what) { return FbtCheck("botrepairnext", what, kFbtRepair); }
        public static object BottuneupownCheck(string what) { return FbtCheck("bottuneupown", what, kFbtTune); }
        public static object ScoutrobotformCheck(string what) { return FbtCheck("scoutrobotform", what, kFbtScout); }
        public static object NanitemanyCheck(string what) { return FbtCheck("nanitemany", what, kFbtMany); }

        // would / fixed / errors are three slots in a row
        static object FbtCheck(string sw, string what, int would)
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
            bool rows = FbtDrains(false, -85f, -80f) && !FbtDrains(true, -85f, -80f) && !FbtDrains(false, -65f, -80f)
                && FbtEats(true, true, true, false, true) && !FbtEats(false, true, true, false, true) && !FbtEats(true, true, false, false, true) && !FbtEats(true, true, true, true, true)
                && FbtGoesOn(true, false, true, false, false) && !FbtGoesOn(false, false, true, false, false) && !FbtGoesOn(true, true, true, false, false) && !FbtGoesOn(true, false, false, false, false)
                && !FbtGoesOn(true, false, true, true, false) && !FbtGoesOn(true, false, true, false, true) && !FbtBroken(Sims3.Gameplay.Actors.ExitReason.Finished) && FbtBroken(Sims3.Gameplay.Actors.ExitReason.UserCanceled) && UrnRows()
                && FbtPieces(5, true, true) == 4 && FbtPieces(5, false, true) == 5 && FbtPieces(5, false, false) == 4 && FbtPieces(1, true, true) == 0 && FbtPieces(1, false, true) == 1 && FbtPieces(1, false, false) == 0;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
