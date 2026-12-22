namespace Ts3Fixes
{
    // Harness checks of HouseChoices.cs (docs/9601). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CleannextCheck(string what) { return HczCheck("cleannext", what, kHczNext); }
        public static object PartyplatesCheck(string what) { return HczCheck("partyplates", what, kHczParty); }
        public static object MealforawakeCheck(string what) { return HczCheck("mealforawake", what, kHczAwake); }
        public static object MealforallCheck(string what) { return HczCheck("mealforall", what, kHczMeal); }

        // would / fixed / errors are three slots in a row
        static object HczCheck(string sw, string what, int would)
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
            bool rows = HczEats(true, true, true, false, false) && HczEats(false, true, true, false, true) && !HczEats(false, true, true, true, true) && !HczEats(false, true, false, false, true) && !HczEats(false, false, true, false, true) && HczMeatless(true, false, false) && HczMeatless(false, true, true) && !HczMeatless(false, true, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
