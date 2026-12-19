namespace Ts3Fixes
{
    // Game-independent rule of burglarfightspot (BurglarFightSpot.cs, docs/2162), free of game types so the offline self-test
    // (tools/selftest/burglarfightspot) compiles it alone.
    public static class BfsCore
    {
        public const int Pass = 0, Walk = 1, Wait = 2;  // Pass = EA's retry runs now; Walk = look for a spot; Wait = re-arm EA's retry alarm
        public const int kMaxWaitTicks = 10;            // EA's 1-minute retry alarm is re-armed at most this often while the burglar walks
        public const float kMaxSpotDistance = 8f;       // EA's own radius in FightBurglar.Init (Sims pushed away from the burglar)
        public const float kMinMove = 0.3f;             // a spot this close is the same spot

        // At EA's retry point (FightBurglar.DoAssessment, armed by OnFightFailed only when a retry follows).
        // current: the cop's situation is still in this FightBurglar, cop and burglar alive, burglar on the cop's lot.
        // waiting: the burglar's situation is in WaitToBeFought, so EA's AssessBurglarSituation goes back to FightBurglar.
        // phase: 0 = this failure not looked at yet, 1 = walk pushed. walkLive: that walk is still in the burglar's queue.
        public static int Decide(bool on, bool current, bool waiting, bool burglarPlayer, int phase, bool walkLive, int ticks)
        {
            if (!on || !current || !waiting || burglarPlayer) return Pass;
            if (phase == 0) return Walk;
            if (phase == 1 && walkLive && ticks < kMaxWaitTicks) return Wait;
            return Pass;
        }

        // The walk's end: same lot and level as the burglar, a real move within EA's radius, no Sim standing there, no crib
        // near it, and EA's own jig test (PlaceJig's FindGoodLocationNearby) passes there.
        public static bool SpotOk(bool sameLot, bool sameLevel, float distance, bool simAtEnd, bool cribNear, bool eaFitsThere)
        {
            return sameLot && sameLevel && distance >= kMinMove && distance <= kMaxSpotDistance && !simAtEnd && !cribNear && eaFitsThere;
        }

        // Walk only when EA's jig test fails where the burglar stands (else the fight failed for another reason: EA's path).
        public static bool Walks(bool eaFitsHere, bool spotOk)
        {
            return !eaFitsHere && spotOk;
        }
    }
}
