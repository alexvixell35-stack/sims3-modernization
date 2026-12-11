namespace Ts3Fixes
{
    // Game-independent rules of papaoutside (PapaOutside.cs, docs/385 §3). Self-check: tools/selftest/papaoutside.
    // EA keeps a paparazzo that has not been greeted outside a residential house through the not-greeted door ban
    // (SimRoutingComponent.AboutToPlanRouteCallback) and lets FollowCelebrity wait outside when its walk fails
    // (RolePaparazzi.kPaparazziFailedIdleTicks: "Used when paparazzi are waiting outside the house for the sim"). A doorless
    // opening (an arch) is no portal, so the ban never covers it, and Sim.RoomChanged greets any Sim that ends up indoors
    // on a residential lot it does not own: once in, the paparazzo is greeted for good and follows the celebrity anywhere.
    public static class PapaOutsideCore
    {
        public const int kEa = 0, kWaitOutside = 1, kRouteOut = 2, kWould = 3, kWithhold = 4;

        // FollowCelebrity's walk to the celebrity (RouteCloseToSim).
        //   inScope: a paparazzo NPC (role Paparazzi; household, selected and unknown-scope Sims never);
        //   visiting: the paparazzo is a guest of a visit (invited: EA's visit code greets it, the house is open to it);
        //   closedHouse: the celebrity stands indoors (not in a public residential room) on a residential lot the paparazzo
        //     neither owns nor is greeted on (EA's ban would close every door of it);
        //   selfInside: the paparazzo itself stands indoors on that lot (it got in without a door).
        // kWaitOutside: no plan into the house, EA's own failed-walk branch (wander, idle, sleep: waiting outside);
        // kRouteOut: first EA's walk out to the front door (Lot.RouteToFrontDoorOrMailbox, wantToBeOutside), then the same.
        public static int Follow(bool on, bool inScope, bool visiting, bool closedHouse, bool selfInside)
        {
            if (!inScope || visiting || !closedHouse) return kEa;
            if (!on) return kWould;
            return selfInside ? kRouteOut : kWaitOutside;
        }

        // EA's auto-greet (Sim.GreetSimOnLot called from Sim.RoomChanged for a Sim indoors on a residential lot it does not
        // own, not yet greeted, not in a public residential room). fromRoomChange: the call comes from RoomChanged for the
        // lot the Sim stands on; a greet from anywhere else (the Greet social, CallOverPaparazzi, a visit) is EA's.
        public static int Greet(bool on, bool inScope, bool visiting, bool fromRoomChange)
        {
            if (!fromRoomChange || !inScope || visiting) return kEa;
            return on ? kWithhold : kWould;
        }
    }
}
