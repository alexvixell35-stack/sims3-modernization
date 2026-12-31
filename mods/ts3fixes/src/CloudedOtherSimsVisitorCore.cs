// Clouded lots, package FV: the homeless service visitor (EA FakeMetaAutonomy). Pure; the game side is CloudedOtherSimsVisitor.cs.
namespace Ts3Fixes
{
    public static class OtherSimsVisitorCore
    {
        public const double kExitGapMin = 60;   // sim-minutes between two early exits
        public const int kDraws = 8;            // extra draws per service turn; each costs EA's lot scan

        // a refused pick: may EA draw again in this turn. any: a lot EA may pick is allowed
        public static bool DrawAgain(bool any, int tries) { return any && tries < kDraws; }

        // may EA send a service Sim to this lot. loaded: no page-in, page-out or clouded state on it
        public static bool LotAllowed(bool loaded, bool far, bool unseen, bool cloudable)
        {
            if (!loaded) return false;
            return !(far && unseen && cloudable);
        }

        // null = EA's own Exit() may run now, else why not. eaRemoves: EA's exit queues DestroyMyself only for a living Sim of the NPC household.
        // minutesSince: since the last early exit; negative = none yet
        public static string ExitHold(bool household, bool seen, bool slot, bool filterApplied, bool eaRemoves, bool asked, double minutesSince)
        {
            if (household) return "household";
            if (seen) return "seen";
            if (slot) return "slot";
            if (!filterApplied) return "lot filter not applied";
            if (!eaRemoves) return "EA's exit keeps the body";
            if (asked) return "exit started, still here";
            if (minutesSince >= 0 && minutesSince < kExitGapMin) return "one exit an hour";
            return null;
        }
    }
}
