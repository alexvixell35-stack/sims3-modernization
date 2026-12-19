namespace Ts3Fixes
{
    // Game-independent part of spoccultremove (SpOccultRemove.cs, docs/2107). Self-check: tools/selftest/spoccultremove.
    public static class SpOccultRemoveCore
    {
        public const int kEa = 0, kFix = 1, kWould = 2, kNone = 3;

        // What the "Decrease <occult> Population" prediction does. on: the switch; found: the action's Sim still exists.
        // EA's body with the switch off; with it on, a Sim that is gone predicts nothing (EA's RemoveRoommate does the
        // same), else the fixed prediction (the Sim without the occult).
        public static int Predict(bool on, bool found)
        {
            if (!on) return kWould;
            return found ? kFix : kNone;
        }

        // The occult flag the predicted Sim carries: EA copies it unchanged (so nothing changes), the fix clears it, the
        // way EA's Add* actions set it and RemoveRoommate clears IsRoommate.
        public static bool PredictedFlag(bool on, bool had) { return on ? false : had; }

        // IsValid: EA only tests that a Sim was picked. With the switch on, the Sim must still exist, still have the
        // occult (the Add* siblings re-test CanBecome<occult> before Execute) and still not be a played Sim (EA's picker
        // skips the active household; a household switch during the round's yields can make the pick one).
        public static bool Valid(bool on, bool picked, bool found, bool hasOccult, bool player)
        {
            if (!picked) return false;
            return !on || (found && hasOccult && !player);
        }

        // Pure model of one occult population demographic (count / humans) and its predicted change for one removal:
        // the count drops by one only when the predicted Sim's flag is cleared (Remove(old) then Add(new spec)).
        public static int PredictedCount(int count, bool had, bool predictedFlag)
        {
            return count - (had ? 1 : 0) + (predictedFlag ? 1 : 0);
        }
    }
}
