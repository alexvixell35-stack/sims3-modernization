using System;

namespace Ts3Fixes
{
    // Game-independent rules of cartrip (CarTrip.cs, docs/693): which NPC drive is tracked, and when a tracked drive that
    // nobody sees is ended at its planned end. Offline selftest tools/selftest/cartrip.
    public static class CarTripCore
    {
        // Sims3.SimIFace.PathType.VehiclePath
        public const uint kVehiclePath = 4027457938u;

        // Track verdicts (at the drive's start, VehicleFollowSubPathRouteAction.PerformAction)
        public const int kTrack = 0, kNotCar = 1, kCarClass = 2, kRiders = 3, kNoWalkAfter = 4, kNotVehiclePath = 5;

        // car: the routing object is a Car that is not a UFO; carClassOk: not a carpool / limo / school bus, service car,
        // moving van or driverless traffic car; ridersOk: every occupant other than the Sim is an NPC driver from EA's pool
        // (a taxi), and the Sim has no followers and is in no GoHereWith group; path0: the leg's path type; paths: the paths
        // left in the route (the leg and what follows it).
        public static int Track(bool car, bool carClassOk, bool ridersOk, uint path0, uint paths)
        {
            if (!car) return kNotCar;
            if (!carClassOk) return kCarClass;
            if (path0 != kVehiclePath) return kNotVehiclePath;
            if (paths < 2) return kNoWalkAfter;  // EndAsCar or a car-only route: no get-out and walk for EA to finish with
            if (!ridersOk) return kRiders;
            return kTrack;
        }

        // Check verdicts (each pass over a tracked drive)
        public const int kCut = 0, kGone = 1, kShort = 2, kActiveLot = 3, kSeen = 4, kDone = 5;

        // current: the drive is still the Sim's current route action and not killed; done: already cut or would-counted;
        // leftM: metres of the leg still to drive; minM: the tunable; activeLot: the car, the leg end or the route end is on
        // the active lot or the active household's lot; unseen: camsafe's verdict (CsDecideRider).
        public static int Check(bool current, bool done, float leftM, float minM, bool activeLot, bool unseen)
        {
            if (!current) return kGone;
            if (done) return kDone;
            if (!(leftM >= minM)) return kShort;  // NaN too
            if (activeLot) return kActiveLot;
            if (!unseen) return kSeen;
            return kCut;
        }

        // The result EA's DoRoute pops the leg on: only then is the car set at the leg's end (a cancel, a route fail or a
        // forced replan keeps EA's result and the car where it stopped).
        public const int kResContinueAndPopPath = 2, kResContinueAndPopPathAndReplan = 3;
        public static bool Placeable(int actionResult) { return actionResult == kResContinueAndPopPath || actionResult == kResContinueAndPopPathAndReplan; }
    }
}
