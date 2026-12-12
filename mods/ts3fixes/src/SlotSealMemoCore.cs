namespace Ts3Fixes
{
    // Game-independent rules of SlotSealMemo.cs (slotsealmemo, docs/2010 §2), checked offline by tools/selftest/slotsealmemo.
    //
    // A route plan to an object's routing slots that failed with no path (no Sim or vehicle the blocker), after a real search
    // (at least kMinMs), from a start within kNearM of a wanted slot on the slot's level, says those slots cannot be reached
    // from right beside them: every slot the route wanted is remembered as sealed, per object and per "through objects"
    // option. A later plan of an NPC whose every wanted slot is sealed fails at once with the same answer, without the
    // search, while the object stands where it stood and the world stamp (world and lot events, build/buy enters) holds.
    // Every kVerifyEvery-th such plan runs for real: a success drops the entry, a failure keeps it.
    public static class SlotSealMemoCore
    {
        public const float kNearM = 3f;        // the failed plan started this near a wanted slot (flat)
        public const float kNearDy = 1f;       // and on its level
        public const float kOnSlotM = 0.1f;    // a Sim this near a wanted slot already stands on it: never answered
        public const float kMovedM = 0.05f;    // an object moved farther than this since the record: the entry is dropped
        public const int kMinMs = 20;          // a failure faster than this was no search (an answer from a memo or a window)
        public const int kVerifyEvery = 8;     // every 8th answer the plan runs for real
        public const int kMax = 64;            // entries; at the cap the table starts again

        // Record's answers
        public const int kRecNo = 0, kRecYes = 1, kRecFast = 2, kRecFar = 3;

        // Answer's answers: kPlan = the game plans, kAnswer = fail at once, the others are why it plans
        public const int kPlan = 0, kAnswer = 1, kNotSealed = 2, kStale = 3, kOnSlot = 4, kHousehold = 5, kVerify = 6;

        // failedNoPath: the plan failed with "no path to destination"; blockerMoving: its blocker is a Sim or a vehicle;
        // slotRoute: the route's destinations are object slots, all read; nearestM / dy: flat distance and height from the
        // plan's start to the nearest wanted slot; ms: the plan's time.
        public static int Record(bool failedNoPath, bool blockerMoving, bool slotRoute, float nearestM, float dy, int ms)
        {
            if (!failedNoPath || blockerMoving || !slotRoute) return kRecNo;
            if (ms < kMinMs) return kRecFast;
            if (!(nearestM <= kNearM) || dy > kNearDy || dy < -kNearDy) return kRecFar;
            return kRecYes;
        }

        // npc: not a household, selected or unknown-scope Sim; allSealed: every wanted slot (weight above 0) of the route has
        // an entry for its object under this route's "through objects" option; fresh: those entries carry the current world
        // stamp; movedM: the farthest any of those objects moved since its record; onSlotM: the Sim's flat distance to the
        // nearest wanted slot; uses: answers given from the entry since its last real plan.
        public static int Answer(bool npc, bool allSealed, bool fresh, float movedM, float onSlotM, int uses)
        {
            if (!allSealed) return kNotSealed;
            if (!fresh || !(movedM <= kMovedM)) return kStale;
            if (!npc) return kHousehold;
            if (onSlotM <= kOnSlotM) return kOnSlot;
            if (uses + 1 >= kVerifyEvery) return kVerify;
            return kAnswer;
        }
    }
}
