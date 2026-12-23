namespace Ts3Fixes
{
    // Harness checks of HomeEmergency.cs (docs/12190). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PartybreakCheck(string what) { return HemCheck("partybreak", what, kHemParty); }
        public static object MalepregsafeCheck(string what) { return HemCheck("malepregsafe", what, kHemPreg); }
        public static object StuffbackCheck(string what) { return HemCheck("stuffback", what, kHemStuff); }
        public static object StolenputbackCheck(string what) { return HemCheck("stolenputback", what, kHemPut); }
        public static object PuddlestepCheck(string what) { return HemCheck("puddlestep", what, kHemPuddle); }

        // would / fixed / errors are three slots in a row
        static object HemCheck(string sw, string what, int would)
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
            bool rows = HemPartyChance(5f, 3f, 40f, true, 1f) == 40f && HemPartyChance(5f, 3f, 40f, false, 1f) == 15f && HemPartyChance(20f, 3f, 40f, true, 1f) == 60f
                && HemInAir(1.45f, 1f) && !HemInAir(1f, 1f) && !HemInAir(1.19f, 1f) && !HemInAir(0.9f, 1f);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
