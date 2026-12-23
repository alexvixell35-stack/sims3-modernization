namespace Ts3Fixes
{
    // Harness checks of FullHouse.cs (docs/12171). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CurfewwarnallCheck(string what) { return FhsCheck("curfewwarnall", what, kFhsWarn); }
        public static object DogpaperreaderCheck(string what) { return FhsCheck("dogpaperreader", what, kFhsPaper); }
        public static object CurfewmovebreakCheck(string what) { return FhsCheck("curfewmovebreak", what, kFhsMove); }
        public static object PetpotionownerCheck(string what) { return FhsCheck("petpotionowner", what, kFhsPotion); }
        public static object GardencreditCheck(string what) { return FhsCheck("gardencredit", what, kFhsGarden); }
        public static object CallpetshomeCheck(string what) { return FhsCheck("callpetshome", what, kFhsPets); }

        // would / fixed / errors are three slots in a row
        static object FhsCheck(string sw, string what, int would)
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
            bool rows = FhsBest() == -1 && FhsBest(float.NaN, float.NaN) == -1 && FhsBest(float.NaN, 80f) == 1 && FhsBest(5f, 5f) == 0 && FhsBest(-20f, float.NaN, 30f) == 2 && FhsOwner(new int[] { 5, 9 }, new int[] { 5, 19 }) == 1 && FhsOwner(new int[] { 5, 9 }, new int[] { 6, 9 }) == 0 && FhsOwner(new int[] { 5, 9 }, new int[] { 5, 9 }) == -1;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
