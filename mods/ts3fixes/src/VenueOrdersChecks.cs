namespace Ts3Fixes
{
    // Harness checks of VenueOrders.cs (docs/12317). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ContestplacesCheck(string what)
        {
            return VnoCheck("contestplaces", what, kVnoContest, VnoGuests(3, 0, false) == 3 && VnoGuests(3, 1, false) == 2 && VnoGuests(3, 2, false) == 1
                && VnoGuests(3, 1, true) == 3 && VnoGuests(3, 2, true) == 2 && VnoGuests(3, 4, false) == 1, EpSwapCount(typeof(VnoEatHook)) > 0 && EpSwapCount(typeof(VnoAppleHook)) > 0);
        }
        public static object BakesalecancelCheck(string what)
        {
            return VnoCheck("bakesalecancel", what, kVnoCancel, VnoTill(true, 100, 10) == kVnoCalledOff && VnoTill(true, 0, 10) == kVnoCalledOff && VnoTill(false, 100, 10) == kVnoSell, VnoTillIn());
        }
        public static object BakesalepoorCheck(string what)
        {
            return VnoCheck("bakesalepoor", what, kVnoPoor, VnoTill(false, 9, 10) == kVnoTooPoor && VnoTill(false, 10, 10) == kVnoSell, VnoTillIn());
        }
        public static object MakeoverclosedCheck(string what)
        {
            return VnoCheck("makeoverclosed", what, kVnoCas, VnoClosed(true, false, false) && !VnoClosed(true, true, false) && !VnoClosed(false, false, false) && !VnoClosed(true, false, true),
                EpSwapCount(typeof(VnoMakeoverHook)) > 0);
        }

        static bool VnoTillIn() { return EpSwapCount(typeof(VnoBrowseHook)) > 0 && EpSwapCount(typeof(VnoTillHook)) > 0; }

        // would / fixed / errors are three slots in a row
        static object VnoCheck(string sw, string what, int would, bool rows, bool hooked)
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
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", hooks=" + hooked + "; verdict: " + (!rows || !hooked ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
