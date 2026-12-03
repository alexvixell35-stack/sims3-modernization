using System;
using Ts3Fixes;

// Offline checks of CarTripCore (cartrip, docs/693): which NPC drives are tracked, when one is ended, which results place the car.
static class CarTripTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        uint car = CarTripCore.kVehiclePath, walk = 3328183143u;
        Check(CarTripCore.Track(true, true, true, car, 2) == CarTripCore.kTrack, "car leg then a walk: tracked");
        Check(CarTripCore.Track(false, true, true, car, 2) == CarTripCore.kNotCar, "bicycle / UFO: not tracked");
        Check(CarTripCore.Track(true, false, true, car, 2) == CarTripCore.kCarClass, "carpool / service / traffic: not tracked");
        Check(CarTripCore.Track(true, true, false, car, 2) == CarTripCore.kRiders, "other riders or a group: not tracked");
        Check(CarTripCore.Track(true, true, true, car, 1) == CarTripCore.kNoWalkAfter, "car-only route (EndAsCar): not tracked");
        Check(CarTripCore.Track(true, true, true, walk, 2) == CarTripCore.kNotVehiclePath, "leg is not a vehicle path: not tracked");
        Check(CarTripCore.Check(true, false, 200f, 80f, false, true) == CarTripCore.kCut, "unseen, far to go: cut");
        Check(CarTripCore.Check(false, false, 200f, 80f, false, true) == CarTripCore.kGone, "no longer the current action: gone");
        Check(CarTripCore.Check(true, true, 200f, 80f, false, true) == CarTripCore.kDone, "already decided: done");
        Check(CarTripCore.Check(true, false, 79f, 80f, false, true) == CarTripCore.kShort, "little left: kept");
        Check(CarTripCore.Check(true, false, float.NaN, 80f, false, true) == CarTripCore.kShort, "NaN left: kept");
        Check(CarTripCore.Check(true, false, 200f, 80f, true, true) == CarTripCore.kActiveLot, "active lot: kept");
        Check(CarTripCore.Check(true, false, 200f, 80f, false, false) == CarTripCore.kSeen, "seen: kept");
        Check(CarTripCore.Placeable(CarTripCore.kResContinueAndPopPath), "ContinueAndPopPath: place");
        Check(CarTripCore.Placeable(CarTripCore.kResContinueAndPopPathAndReplan), "ContinueAndPopPathAndReplan: place");
        Check(!CarTripCore.Placeable(0) && !CarTripCore.Placeable(1) && !CarTripCore.Placeable(4) && !CarTripCore.Placeable(5), "Terminate / Continue / FollowPath / Restart: keep EA's");
        Console.WriteLine("cartrip selftest: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}
