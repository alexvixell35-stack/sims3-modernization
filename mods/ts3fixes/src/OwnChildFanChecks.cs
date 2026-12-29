namespace Ts3Fixes
{
    // Harness checks of OwnChildFan.cs (docs/12560-12562). Read-only. run: hooks and pure rows; result: one line "<switch> result (switch on|off):
    // would N=, fixed N=, errors N=" (also to ts3native.log for the queue's logRequire).
    public static partial class Fixes
    {
        public static object OwnchildreactCheck(string what) { return SmfCheck("ownchildreact", kOcrWould, what, EpSwapCount(typeof(OcrPlayHook)) == 1 && EpSwapCount(typeof(OcrTestHook)) == 1); }
        public static object FanwowCheck(string what) { return SmfCheck("fanwow", kFwoWould, what, EpSwapCount(typeof(FwoHook)) == 1); }
        public static object ShotmoveCheck(string what)
        {
            bool rows = ShmAgo(0, 500) == -1 && ShmAgo(200, 500) == 300 && ShmAgo(600, 500) == 0 && ShmDate(-1, 500) == 0 && ShmDate(300, 100) == -200
                && ShmDate(300, 300) == -1 && ShmDate(300, 1000) == 700;
            return SmfCheck("shotmove", kShmWould, what, rows && EpSwapCount(typeof(ShmHook)) == 2);
        }

        static object SmfCheck(string sw, int slot, string what, bool ok)
        {
            string arm = "(switch " + (ShortcutOn(sw) ? "on" : "off") + ")";
            if (what == "result")
            {
                int[] c = PatchCounters();
                string line = sw + " result " + arm + ": would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            return sw + " check " + arm + "; verdict: " + (!ok ? "UNEXPECTED" : ShortcutOn(sw) ? "FIXED" : "BROKEN");
        }
    }
}
