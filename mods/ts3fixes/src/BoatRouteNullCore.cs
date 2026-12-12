namespace Ts3Fixes
{
    // Game-independent rules of boatroutenull (BoatRouteNull.cs). Self-check: tools/selftest/boatroutenull.
    // A boat with no RoutingComponent (disposed while its driver still sits in it) makes GameObject.CreateRoute() return
    // null, and EA's boat code calls a method on that route at once. EA's own tests answer that state with false
    // (BoardBoat / GetOutOfBoat / BoatAround.Definition.Test: "routingComponent == null"), so with the switch on the call
    // gets EA's failed-plan answer instead of the NullReferenceException.
    public static class BoatRouteNullCore
    {
        public const int kEa = 0, kFail = 1, kWould = 2;

        // Before EA's body: a live boat runs EA's body; a disposed one gets the failed-plan answer (on) or is counted (off).
        public static int Entry(bool on, bool boatGone)
        {
            if (!boatGone) return kEa;
            return on ? kFail : kWould;
        }

        // A NullReferenceException out of EA's body (the boat was disposed while a plan or a walk yielded): answered false
        // only with the switch on and the boat gone now; any other exception, or a live boat, goes on as before.
        public static bool Swallow(bool on, bool isNre, bool boatGone)
        {
            return on && isNre && boatGone;
        }
    }
}
