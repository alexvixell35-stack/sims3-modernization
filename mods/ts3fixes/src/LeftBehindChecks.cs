using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // docs/12355 harness check. Changes nothing.
    public static partial class Fixes
    {
        // LeftBehindCheck run: every hook is in, and the decisions on made-up rows.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object LeftBehindCheck(string what)
        {
            if (what == "result")
                return LbhLineOf("duelcar", kLbhCar) + "\n" + LbhLineOf("boatfishcount", kLbhBoat) + "\n" + LbhLineOf("daycarechildreset", kLbhKid) + "\n" + LbhLineOf("singagramleft", kLbhSinger);
            if (what == "old") return "singers of earlier orders in this save: " + LbhOldSingers(null);
            if (what != "run") return "leftbehind <run|result|old>";
            string gone = LbhMissing(typeof(LbhQueueHook)) + LbhMissing(typeof(LbhFishHook)) + LbhMissing(typeof(LbhBoatHook)) + LbhMissing(typeof(LbhKidHook));
            bool rules = !LbhCounted(false, false) && LbhCounted(true, false) && LbhCounted(false, true) && LbhTries(1, true) == 0 && LbhTries(2, true) == 1 && LbhTries(3, true) == 3
                && LbhTries(1, false) == 1 && LbhTries(0, true) == 0 && !LbhKnownWell(LongTermRelationshipTypes.Stranger) && !LbhKnownWell(LongTermRelationshipTypes.Acquaintance)
                && LbhKnownWell(LongTermRelationshipTypes.Friend) && LbhKnownWell(LongTermRelationshipTypes.Disliked);
            return "leftbehind check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; rules " + (rules ? "right" : "WRONG") + "; verdict: " + (gone.Length == 0 && rules ? "OK" : "UNEXPECTED");
        }

        static string LbhMissing(System.Type hook) { return EpSwapCount(hook) > 0 ? "" : " " + hook.Name; }

        static string LbhLineOf(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}
