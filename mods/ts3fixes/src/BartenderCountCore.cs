namespace Ts3Fixes
{
    // Game-independent rule of bartendercount (BartenderCount.cs, docs/2581). Self-check: tools/selftest/bartendercount.
    public static class BartenderCountCore
    {
        // EA's BartenderService.NeedsAssignment: requested and none assigned, or (not requested, one assigned) extra < asked.
        public static bool EaNeeds(bool requested, bool anyAssigned, int extra, int asked)
        {
            if (requested && !anyAssigned) return true;
            if (!requested && anyAssigned) return extra < asked;
            return false;
        }

        // Is EA's "yes" only the stale extra-bartender count? Extras are counted only while a first bartender of a
        // multi-bar hire is on the job (EA's WaitToRoute.Init); with none, EA's count never moves and the yes repeats.
        // mutant: ["first bartender ignored","return eaYes && !requested && !firstSet;","return eaYes && !requested;"]
        public static bool Refuse(bool eaYes, bool requested, bool firstSet)
        {
            return eaYes && !requested && !firstSet;
        }
    }
}
