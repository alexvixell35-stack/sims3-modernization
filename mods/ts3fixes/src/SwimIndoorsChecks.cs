namespace Ts3Fixes
{
    // Harness checks of SwimIndoors.cs (docs/9903). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SwimindoorsCheck(string what) { return SwiCheck("swimindoors", what, kSwiIn); }

        // would / fixed / errors are three slots in a row
        static object SwiCheck(string sw, string what, int would)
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
            bool rows = SwiPlayers(true, false, 5, 0) && SwiPlayers(true, true, 9, 5) && !SwiPlayers(true, true, 5, 9) && !SwiPlayers(false, false, 0, 0) && SwiWaterName("Sims3.Gameplay.Objects.Plumbing.Mimics") && SwiWaterName("Sims3.Gameplay.Pools") && !SwiWaterName("Sims3.Gameplay.Objects.Appliances") && !SwiWaterName(null);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
