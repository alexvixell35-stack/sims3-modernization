namespace Ts3Fixes
{
    // Harness checks of SmallParty.cs (docs/12242). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object IgloohelperCheck(string what) { return SmpCheck("igloohelper", what, kSmpIgloo); }
        public static object PartyfriendoddsCheck(string what) { return SmpCheck("partyfriendodds", what, kSmpFriend); }
        public static object GiftturnkeepCheck(string what) { return SmpCheck("giftturnkeep", what, kSmpGift); }

        // would / fixed / errors are three slots in a row
        static object SmpCheck(string sw, string what, int would)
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
            bool rows = SmpBefore(0) == -1 && SmpBefore(2) == 1 && !SmpDiffers(0, 4) && SmpDiffers(1, 4) && SmpDiffers(2, 4) && !SmpDiffers(3, 4) && !SmpDiffers(0, 1);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
