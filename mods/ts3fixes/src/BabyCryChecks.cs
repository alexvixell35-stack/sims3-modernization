using Sims3.Gameplay.ActorSystems;

namespace Ts3Fixes
{
    // swingcryalarm / cryroomdrop harness check (docs/4101). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // BabyCryCheck run: decision rows (alarm kind per causes, Lot-to-Room drop).
        //   result  one line "babycry result (room on|off, swing on|off): would room 38212=, would swing 38213=, fixed room 38210=,
        //           fixed swing 38211=, errors 38214=" (also to ts3native.log for the queue's logRequire)
        public static object BabyCryCheck(string what)
        {
            int[] c = PatchCounters();
            bool onRoom = ShortcutOn("cryroomdrop"), onSwing = ShortcutOn("swingcryalarm");
            string sw = "(room " + (onRoom ? "on" : "off") + ", swing " + (onSwing ? "on" : "off") + ")";
            string counters = "would room 38212=" + c[kBcyWouldRoom] + ", would swing 38213=" + c[kBcyWouldSwing] + ", fixed room 38210=" + c[kBcyRoom]
                + ", fixed swing 38211=" + c[kBcySwing] + ", errors 38214=" + c[kBcyErrors];
            if (what == "result")
            {
                string line = "babycry result " + sw + ": " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "babycry <run|result>";
            IdleManager.CryingReasons hw = IdleManager.CryingReasons.HungryWarning, h = IdleManager.CryingReasons.Hungry, sm = IdleManager.CryingReasons.Smelly;
            bool rows = BcyAlarmFor(IdleManager.CryingReasons.None) == 0 && BcyAlarmFor(h | hw) == 1 && BcyAlarmFor(hw) == 2 && BcyAlarmFor(IdleManager.CryingReasons.Fell) == 0
                && BcyDroppedToRoom(h | hw, hw) && !BcyDroppedToRoom(h | sm | hw, sm | hw) && !BcyDroppedToRoom(hw, hw) && !BcyDroppedToRoom(h, IdleManager.CryingReasons.None);
            return "babycry check " + sw + ": rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : onRoom && onSwing ? "FIXED" : "BROKEN") + "; " + counters;
        }
    }
}
