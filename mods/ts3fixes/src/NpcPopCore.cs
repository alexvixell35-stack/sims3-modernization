namespace Ts3Fixes
{
    // Game-independent rules of doorbumpdedup, sendhomenull / sendhomenullhh and npcpopcensus (NpcPop.cs, docs/997).
    // Offline selftest: tools/selftest/npcpop.
    public static class NpcPopCore
    {
        // doorbumpdedup: what a DoorGen hook does after EA's body ran.
        public const int kBump = 0, kSkip = 1, kWould = 2;
        public static readonly string[] kBumpNames = { "bump", "skip", "would skip" };

        // changed: the input the door answers read moved (greeted state, membership, a role made). A bump with nothing
        // changed only clears memos (ts3native DoorMemoX / DoorShare rows, replanmemo's change ring) for no reason.
        public static int Bump(bool on, bool changed)
        {
            if (changed) return kBump;
            return on ? kSkip : kWould;
        }

        // Household greeting state for one lot: how many lots the household is greeted on and how many of its Sims are
        // on the lot's per-Sim list (-1: no list). AddGreetedLotToHousehold only adds and RemoveGreetedLotForHousehold only
        // removes, so equal counts before and after mean nothing a door reads changed.
        public static bool GreetChanged(int lotsBefore, int simsBefore, int lotsAfter, int simsAfter)
        {
            return lotsBefore != lotsAfter || simsBefore != simsAfter;
        }

        // sendhomenull: SimDescription.SendSimHome with a home lot and no Sim instantiates the Sim at the lot and moves it
        // without a null check; Instantiate returns null when the engine refuses the object. hasHome / created: the
        // description's LotHome and CreatedSim before the call.
        public const int kSendEa = 0, kSendGuard = 1, kSendExempt = 2;
        public static int SendHome(bool on, bool inScope, bool hasHome, bool created)
        {
            if (!hasHome || created || !on) return kSendEa;  // every other branch of EA's method has its own checks
            return inScope ? kSendGuard : kSendExempt;
        }

        // npcpopcensus: a role removed this soon after it was made counts as churn (sim-minutes).
        public const float kShortRoleMin = 120f;
        public static bool ShortRole(float createdMin, float removedMin)
        {
            return createdMin >= 0f && removedMin >= createdMin && removedMin - createdMin < kShortRoleMin;
        }

        // npcpopcensus: the same description made into a Sim again this soon after its last instantiation (sim-minutes):
        // made, sent home and made again.
        public const float kReinstMin = 180f;
        public static bool Reinstantiated(float lastMin, float nowMin)
        {
            return lastMin >= 0f && nowMin >= lastMin && nowMin - lastMin < kReinstMin;
        }
    }
}
