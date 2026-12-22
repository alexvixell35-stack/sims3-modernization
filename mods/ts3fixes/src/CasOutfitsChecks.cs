namespace Ts3Fixes
{
    // Harness checks of CasOutfits.cs (docs/11800). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CasdeletefirstCheck(string what) { return CaoCheck("casdeletefirst", what, kCaoFirst); }
        public static object PedestaloutfitsCheck(string what) { return CaoCheck("pedestaloutfits", what, kCaoPedestal); }
        public static object TimeoutfitcapCheck(string what) { return CaoCheck("timeoutfitcap", what, kCaoCap); }
        public static object RandomundoCheck(string what) { return CaoCheck("randomundo", what, kCaoUndo); }
        public static object BreedlistkeepCheck(string what) { return CaoCheck("breedlistkeep", what, kCaoBreed); }

        // would / fixed / errors are three slots in a row
        static object CaoCheck(string sw, string what, int would)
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
            bool rows = CaoFirst(true, 0, 0, 2) && !CaoFirst(false, 0, 0, 2) && !CaoFirst(true, 0, 0, 1) && !CaoFirst(true, 1, 1, 2) && !CaoFirst(true, 0, 1, 2) && CaoMoved(true, 0, 0) == 1 && CaoMoved(true, 1, 0) == 0 && CaoMoved(false, 0, 0) == 0 && CaoRoom(2) && !CaoRoom(3);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
