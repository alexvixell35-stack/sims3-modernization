namespace Ts3Fixes
{
    // Harness checks of PoolWarm.cs (docs/11204). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PoolwarmCheck(string what) { return PwaCheck("poolwarm", what, kPwaPool); }
        public static object UmbrellaskyCheck(string what) { return PwaCheck("umbrellasky", what, kPwaSky); }

        // would / fixed / errors are three slots in a row
        static object PwaCheck(string sw, string what, int would)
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
            bool rows = PwaSky(Sims3.SimIFace.Enums.Weather.Rain, true) && PwaSky(Sims3.SimIFace.Enums.Weather.Hail, false) && PwaSky(Sims3.SimIFace.Enums.Weather.Sunny, false) && !PwaSky(Sims3.SimIFace.Enums.Weather.Sunny, true) && !PwaSky(Sims3.SimIFace.Enums.Weather.Snow, false) && !PwaSky(Sims3.SimIFace.Enums.Weather.None, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
