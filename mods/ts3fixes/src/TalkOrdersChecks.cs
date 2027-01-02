namespace Ts3Fixes
{
    // Harness checks of TalkOrders.cs (docs/10000). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SocialordersCheck(string what) { return TkoCheck("socialorders", what, kTkoOrders); }
        public static object PetjoinstalkCheck(string what) { return TkoCheck("petjoinstalk", what, kTkoPet); }
        public static object HugkeepsgroupCheck(string what) { return TkoCheck("hugkeepsgroup", what, kTkoHug); }

        // would / fixed / errors are three slots in a row
        static object TkoCheck(string sw, string what, int would)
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
            bool rows = TkoKeep(true, false, true) && !TkoKeep(true, true, true) && !TkoKeep(true, false, false) && !TkoKeep(false, false, true) && TkoPlace(1, 4, 1, false, false) == 1 && TkoPlace(0, 3, 1, false, false) == 1 && TkoPlace(1, 4, 1, true, false) == -1 && TkoPlace(1, 4, 1, false, true) == -1 && TkoPlace(-1, 1, 1, false, false) == -1 && TkoPlace(2, 1, 1, false, false) == -1 && TkoRefuse(true, false) && TkoRefuse(false, true) && !TkoRefuse(false, false) && TkoWait(true, true, false, true, false, 1) && !TkoWait(true, false, false, true, false, 1) && !TkoWait(true, true, false, true, true, 2) && !TkoWait(true, true, false, true, false, 0) && TkoHungryBeg("Pet Beg For Food", -40f, -35f) && TkoHungryBeg("Beg For Harvestable", -35f, -35f) && !TkoHungryBeg("Pet Beg For Food", -30f, -35f) && !TkoHungryBeg("Talk To Pet", -40f, -35f) && !TkoHungryBeg(null, -40f, -35f) && TkoDrinks(true, true, false, true, true) && !TkoDrinks(true, false, false, true, true) && !TkoDrinks(true, true, true, true, true) && !TkoDrinks(true, true, false, false, true) && !TkoDrinks(true, true, false, true, false) && TkoStay(true, false, 3) && !TkoStay(true, true, 3) && !TkoStay(true, false, 2);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
