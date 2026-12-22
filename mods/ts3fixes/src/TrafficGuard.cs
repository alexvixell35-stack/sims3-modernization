using System;
using System.Reflection;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // trafficguard (tuning kTrafficGuard, ON by default: crash guard, and the user's 12-22 decision for car / taxi fixes;
    // docs/2742). EA bug, null street parking.
    //
    // [verified, decompiled Lot.StreetParking] The getter answers null for a houseboat lot whose houseboat is missing, is
    // not docked or has no port lot (and for the world lot). EA tests for null at some readers
    // (CarNpcManager.InitCarForLotRoute, HasValidStreetParking, the Free calls of services) and not at others:
    //   FoodTruckBase.OneShotRouteToLot / RouteTruckToLot  mDestinationLot.StreetParking.GetParkingSpotForCar: the lot is a
    //       random pick of ALL lots (FindLotToEndService), so any food or ice cream truck ending its service can pick an
    //       undocked houseboat lot and throw inside its route;
    //   IceCreamTruckManager.AddTruckIntoWorld            the first lot of LotManager.AllLots that is not the world lot;
    //   IceCreamTruck.OneShotRouteToLot, FoodTruckManager.AddTruckIntoWorld, CarNpcWithNoDriver+LiteDriver.Simulate,
    //   TrafficManager+UpdateTrafficTask.Simulate         the lot's StreetParking used with no test.
    // TrafficManager's task catches ResetException only: any other throw in a pass ends ambient traffic and the food
    // truck updates for the session (nothing restarts the task).
    // Fix, one place for every reader: a null answer of the getter becomes one shared StreetParking with no spots
    // (mParkingSpots null). EA's own methods then say what they say for a lot with no road: GetParkingSpotForCar false,
    // FreeParkingSpotForCar nothing. So that no null TEST changes its meaning, ParkingIsOnSamePieceOfLand answers false
    // for that one object: HasValidStreetParking (and through it LotManager.GetNearestLot(requireStreetParking)) and
    // CarpoolManager's skip test give exactly what they gave for null; the other tests guard a Free or a
    // GetParkingSpotForCar that now does nothing / says no. No car is moved, no tuning value is read or changed.
    // Second part: a throw of any other kind inside the traffic task costs that pass only; the task sleeps EA's own
    // kTrafficCheckTime and runs EA's loop again.
    //
    // Counters: [29920] spot requests answered on the empty parking (an EA null call avoided); [29921] null answers with
    // the switch off (would); [29922] errors; [29923] null answers replaced; [29924] traffic task ended by an exception,
    // switch off; [29925] traffic task passes restarted. Check: TrafficGuardChecks.cs.
    public static partial class Fixes
    {
        const int kTfgSpot = 29920, kTfgWould = 29921, kTfgErrors = 29922, kTfgNull = 29923, kTfgTaskWould = 29924, kTfgTaskRestart = 29925;
        static readonly FieldInfo sTfgSpots = typeof(StreetParking).GetField("mParkingSpots", kInstAll);
        static StreetParking sTfgEmpty;  // the one spot-less parking; made at the first null answer with the switch on

        static void ApplyTrafficGuard()
        {
            if (sTfgSpots == null) { AppliedLog().Add("trafficguard: StreetParking.mParkingSpots not found"); return; }
            if (!Patch(typeof(StreetParking), "ParkingIsOnSamePieceOfLand", new Type[] { typeof(Vector3) }, typeof(TfgLandHook), "LandHook", "LandOrig")) return;  // without it a null test would change its meaning
            Patch(typeof(Lot), "get_StreetParking", Type.EmptyTypes, typeof(TfgLotHook), "GetHook", "GetOrig");
            Patch(typeof(TrafficManager.UpdateTrafficTask), "Simulate", Type.EmptyTypes, typeof(TfgTaskHook), "SimHook", "SimOrig");
        }

        // Pure (also used by the check). What a null answer of the getter becomes: 0 = null (EA), 1 = the empty parking.
        internal static int TfgNullAnswer(bool on, bool haveEmpty) { return on && haveEmpty ? 1 : 0; }

        // Pure: after a throw in the traffic task. 0 = rethrow (EA: the task ends), 1 = sleep and run EA's loop again.
        internal static int TfgTaskAfterThrow(bool on) { return on ? 1 : 0; }

        internal static bool TfgIsEmpty(object parking) { return sTfgEmpty != null && parking == (object)sTfgEmpty; }

        static StreetParking TfgNull()
        {
            int[] c = PatchCounters();
            try
            {
                if (!ShortcutOn("trafficguard")) { c[kTfgWould]++; return null; }
                if (sTfgEmpty == null)
                {
                    StreetParking p = new StreetParking(Vector3.Zero);
                    sTfgSpots.SetValue(p, null);  // no spots whatever the road search found: EA's own "no road here" state
                    sTfgEmpty = p;
                }
                if (TfgNullAnswer(true, sTfgEmpty != null) == 0) return null;
                c[kTfgNull]++;
                return sTfgEmpty;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kTfgErrors]++; return null; }
        }

        public class TfgLotHook
        {
            public StreetParking GetHook()
            {
                StreetParking r = GetOrig();
                return r != null ? r : TfgNull();
            }
            public StreetParking GetOrig() { return null; } // receives Lot.get_StreetParking's original header
        }

        public class TfgLandHook
        {
            public bool LandHook(Vector3 testPosition)
            {
                if (TfgIsEmpty(this)) return false;  // as EA's readers treated null: no valid street parking
                return LandOrig(testPosition);
            }
            public bool LandOrig(Vector3 testPosition) { return false; } // receives StreetParking.ParkingIsOnSamePieceOfLand's original header
        }

        public class TfgTaskHook
        {
            public void SimHook()
            {
                while (true)
                {
                    bool again = false;
                    try { SimOrig(); }
                    catch (ResetException) { throw; }
                    catch (Exception)
                    {
                        if (TfgTaskAfterThrow(ShortcutOn("trafficguard")) == 0) { PatchCounters()[kTfgTaskWould]++; throw; }
                        PatchCounters()[kTfgTaskRestart]++;
                        again = true;
                    }
                    if (!again) return;
                    try { Simulator.Sleep((uint)SimClock.ConvertToTicks(RandomUtil.GetFloat(TrafficManager.kTrafficCheckTime[0], TrafficManager.kTrafficCheckTime[1]), TimeUnit.Hours)); }
                    catch (ResetException) { return; }  // as EA's own loop: a reset ends the task quietly
                }
            }
            public void SimOrig() { } // receives TrafficManager+UpdateTrafficTask.Simulate's original header
        }
    }
}
