namespace Ts3Fixes
{
    // Harness checks of TraitPromises.cs (docs/12219). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object AvantgardevalueCheck(string what) { return PrmCheck("avantgardevalue", what, kPrmArt); }
        public static object SailorboatfishCheck(string what) { return PrmCheck("sailorboatfish", what, kPrmSail); }
        public static object EquestriantrainCheck(string what) { return PrmCheck("equestriantrain", what, kPrmHorse); }
        public static object SupernaturalfanalchemyCheck(string what) { return PrmCheck("supernaturalfanalchemy", what, kPrmFan); }

        // would / fixed / errors are three slots in a row
        static object PrmCheck(string sw, string what, int would)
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
            bool rows = PrmPercent(100, 15f) == 15 && PrmPercent(7, 15f) == 1 && PrmPercent(3, 15f) == 0 && PrmPercent(0, 15f) == 0 && PrmGain(1f, 0.25f) == 1.25f && PrmGain(0f, 0.25f) == 0f && PrmWait(0f, 100f, 0.5f) == 50f && PrmWait(100f, 200f, 0.5f) == 150f && PrmWait(100f, 100f, 0.5f) == 100f;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
