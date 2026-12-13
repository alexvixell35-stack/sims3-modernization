namespace Ts3Fixes
{
    // Pure decisions of BoatTrip.cs (test audit docs/393 part B, gap 9): the household rule (a household, selected, no-household or
    // unknown-scope Sim, and a boat BoatTownie keeps EA's, never take a step), the unseen-only steps 2 and 4, the placement move
    // and the leftover-boat sweep. No game types: compiled offline by tools/selftest/farsimshells.
    public static class BoatTripCore
    {
        // BtTownie: player = IsPlayerSim (household, selected, unknown scope); a Sim with no household keeps EA's too
        public static bool Townie(bool player, bool hasHousehold) { return !player && hasHousehold; }
        // a trip, a placement or a sweep is ours only when the Sim and the boat are both townie scope
        public static bool Scope(bool simTownie, bool boatTownie) { return simTownie && boatTownie; }
        // a Sim follower (not a boat): townie, not seated in a boat, and the route plans as a boat
        public static bool SimFollower(bool townie, bool seatedInBoat, bool planningAsBoat) { return townie && !seatedInBoat && planningAsBoat; }

        // a plan the steps leave alone: a FromPoint retry (kind bit 0), a plan that worked, or one that found a partial path
        public static bool PlanPasses(int kind, bool succeeded, float distanceTotal) { return (kind & 1) != 0 || succeeded || distanceTotal > 0f; }

        // placement: the boat moves to an open-water cell only on lot water or with another boat on its point
        public static bool MoveSpot(bool lotWater, bool boatNear) { return lotWater || boatNear; }

        // step 1: the blocker boat goes on the ignore list only when it is a townie boat (never a household or unknown-owner boat)
        public static bool Step1(bool blockerBoat, bool blockerTownie) { return blockerBoat && blockerTownie; }
        // step 2: the boat jumps to the cell: lot water start and an unseen driver (UfWhy == 0) only
        public static bool Step2(bool realLot, int ufWhy) { return realLot && ufWhy == 0; }
        // step 4: the Sim is put ashore up to 120 m on: seated driver of a live boat, unseen only
        public static bool Step4(bool seated, bool isDriver, bool boatGone, int ufWhy) { return seated && isDriver && !boatGone && ufWhy == 0; }

        // sweep: drop the watch (EA finished, or the boat is no longer townie scope)
        public static bool SweepDrop(bool gone, bool loose, bool boatTownie) { return gone || !loose || !boatTownie; }
        // sweep: the boat is in use (someone else, a driver, a boarding, a Sim in the water, routing): its idle clock restarts
        public static bool SweepBusy(bool other, bool driver, bool gettingIn, bool driverInWater, bool passengersInWater, bool routing)
        {
            return other || driver || gettingIn || driverInWater || passengersInWater || routing;
        }
        // sweep: EA's Park with the Sim: an ownable boat, a live townie Sim with an inventory, an NPC-generated boat or one of its home lot
        public static bool SweepPark(bool ownable, bool simAlive, bool simTownie, bool inventory, bool generated, bool homeBoat)
        {
            return ownable && simAlive && simTownie && inventory && (generated || homeBoat);
        }
    }
}
