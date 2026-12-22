using Sims3.Gameplay.Core;

namespace Ts3Fixes
{
    // bbexitprivacy harness check (docs/4903). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // BbExitPrivacyCheck run: a door is wrong when privacy cost and privacy room disagree. live: the active lot's privacy
        //   rooms and wrong doors right now, and whether the exit handler is installed.
        // result  one line "bbexitprivacy result (switch on|off): would 43030=, fixed 43031=, doors 43033=, errors 43032="
        //         (also to ts3native.log for the queue's logRequire)
        public static object BbExitPrivacyCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("bbexitprivacy");
            string counters = "would 43030=" + c[kBxpWould] + ", fixed 43031=" + c[kBxpFixed] + ", doors 43033=" + c[kBxpDoors] + ", errors 43032=" + c[kBxpErrors];
            if (what == "result")
            {
                string line = "bbexitprivacy result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "bbexitprivacy <run|result>";
            bool rows = BxpWrong(true, false) && BxpWrong(false, true) && !BxpWrong(true, true) && !BxpWrong(false, false);
            Lot lot = LotManager.ActiveLot;
            System.Collections.Generic.List<int> rooms = lot == null ? null : BxpRooms(lot);
            string verdict = !rows || sBxpHandler == null || sBxpPrivacyCost == null ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "bbexitprivacy check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; installed " + sBxpListening + "; live: privacy rooms "
                + (rooms == null ? "none" : rooms.Count.ToString()) + ", wrong doors " + BxpWrongDoors(lot) + "; verdict: " + verdict + "; " + counters;
        }
    }
}
