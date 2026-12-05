namespace Ts3Fixes
{
    // Game-independent decision of boatgone (BoatRouteNull.cs, docs/974 §2), checked offline by tools/selftest/boatgone.
    //
    // A Sim still seated (SittingInBoat) in a boat that has been destroyed cannot get out the game's way: every way out
    // (Boat.RouteBoatToLandOnWayToPosition, Boat.GetOut, the reset path SittingInBoat.OnReset -> Vehicle.GetOut) works
    // through the boat, whose RoutingComponent and object id are gone. A boat that only lost its RoutingComponent but is
    // not destroyed keeps boatroutenull's answer (EA's "no way to land" false).
    public static class BoatGoneCore
    {
        public const int kNone = 0;     // not this bug: boat alive (boatroutenull's case or none)
        public const int kFree = 1;     // on, in scope: free the Sim from the dead seat and reset it
        public const int kWould = 2;    // off: compare mode
        public const int kExempt = 3;   // household or selected Sim without boatgonehh

        public static int Decide(bool seatedInIt, bool boatDestroyed, bool fixOn, bool household, bool hhOn)
        {
            if (!seatedInIt || !boatDestroyed) return kNone;
            if (!fixOn) return kWould;
            if (household && !hhOn) return kExempt;
            return kFree;
        }
    }
}
