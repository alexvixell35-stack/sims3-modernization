namespace Ts3Fixes
{
    // Game-independent decisions of StandWaitNoDest.cs (docs/955 §2), checked offline by tools/selftest/standwaitnodest.
    //
    // standwaitfix's people-free pass (StandWait.cs: the blocked route replanned with Route.RouteOption.BlockedByPeople off)
    // that fails with "no destination specified" says the route has no valid goal left even with every Sim ignored: the
    // slot, ring or spot it was planned to is gone (a footprint, a moved or used object, a goal ruled out by the route's
    // own options). No Sim stepping aside can change that, yet the game's obstacle wait replans it every cycle until its
    // timeout (20 sim-minutes in the tuning). The social halves have their own rule (StandWaitSocialCore, docs/686 §30); this
    // is the same rule for every other interaction, keyed on the pass's failure, and it shares that rule's decision and
    // pass count (kStandWaitSocialPasses).
    public static class StandWaitNoDestCore
    {
        // Failed people-free passes in a row that found no destination. A social (its own rule) or a pass that failed for
        // another reason (no path, a lock) starts the count again: only a goal that is gone for every pass ends the wait.
        public static int Run(int run, bool social, bool noDest)
        {
            if (social || !noDest) return 0;
            return run < 1000 ? run + 1 : run;
        }

        // StandWaitSocialCore's answers: kKeep, kGiveUp, kWould (off), kExempt (household without the hh switch), kYieldFirst.
        public static int Decide(int run, int tunedPasses, bool fixOn, bool inScope, bool yieldDue)
        {
            return StandWaitSocialCore.Decide(run > 0, run, tunedPasses, fixOn, inScope, yieldDue);
        }
    }
}
