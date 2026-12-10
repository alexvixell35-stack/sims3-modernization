namespace Ts3Fixes
{
    // Game-independent rule of emergencylift / emergencylifthh (EmergencyLift.cs, docs/713). Self-check: tools/selftest/emergencylift.
    public static class EmergencyLiftCore
    {
        public const int kEa = 0, kWould = 1, kRun = 2;

        // One verdict per ElevatorDoors.CanTravelInElevator answer.
        // eaAllows: EA's answer; virtualLot: the elevator's lot has virtual residential slots (an apartment building, the
        // only case where EA refuses anyone but toddlers); workingHere: the Sim's current job (Occupation.CurrentJob: the
        // firefighter's emergency, a ghost hunter's or designer's client call) is on this lot; player: household, selected
        // or selectable Sim. on / onHh: the NPC and household switches.
        // kRun: let the Sim ride, as EA lets an NPC service Sim, a greeted Sim and a ghost hunter at its job lot ride.
        public static int Decide(bool eaAllows, bool virtualLot, bool workingHere, bool player, bool on, bool onHh)
        {
            if (eaAllows || !virtualLot || !workingHere) return kEa;
            return (player ? onHh : on) ? kRun : kWould;
        }

        // jobdoorgreet / jobdoorgreethh: one verdict per route plan of a Sim with a current job.
        // gated: EA forbids the private doors of the lot the Sim stands on or goes to (residential, not its own, not greeted);
        // working: every such lot is the Sim's current job lot. kRun: the route ignores the greeting, as EA's ghost hunter's.
        // The household switch needs the NPC one (it is the base switch).
        public static int DecideDoor(bool gated, bool working, bool player, bool on, bool onHh)
        {
            if (!gated || !working) return kEa;
            return on && (!player || onHh) ? kRun : kWould;
        }
    }
}
