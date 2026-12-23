namespace Ts3Fixes
{
    // Harness checks of WaitTurn.cs (docs/12170). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object EvictwaitCheck(string what) { return WtuCheck("evictwait", what, kWtuEvict); }
        public static object CookwaitCheck(string what) { return WtuCheck("cookwait", what, kWtuCook); }
        public static object CookotherstoveCheck(string what) { return WtuCheck("cookotherstove", what, kWtuOther); }

        // would / fixed / errors are three slots in a row
        static object WtuCheck(string sw, string what, int would)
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
            bool rows = WtuAsks(true, true, true, true) && !WtuAsks(false, true, true, true) && !WtuAsks(true, false, true, true) && !WtuAsks(true, true, false, true) && !WtuAsks(true, true, true, false) && WtuNext(true, true, true, false, false, true, true) == kWtuClicked && WtuNext(true, false, true, true, false, true, true) == kWtuFree && WtuNext(true, false, true, true, false, true, false) == kWtuWait && WtuNext(true, false, false, true, false, true, true) == kWtuWait && WtuNext(true, false, false, true, true, true, true) == kWtuEa && WtuNext(true, false, false, true, false, false, true) == kWtuEa && WtuNext(false, false, true, true, false, true, false) == kWtuFree && WtuNext(false, false, false, false, false, true, true) == kWtuEa;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
