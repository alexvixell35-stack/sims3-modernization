using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // routeufoskip / routeufoskiphh (docs/894, default off; hooks go in only when a switch is on at load). With EP8 installed,
    // EA's SimRoutingComponent.SetRouteOptions runs before every route plan of every Sim and calls
    // OwnerSim.GetOwnedAndUsableVehicle(OwnerSim.LotHome, false, false, false, true) only to test the answer for CarUFO
    // (EnableUFOPlanning) [verified, decompiled]. That search ends in GetMostExpensiveUsableParkedVehicle's
    // Queries.GetObjects<ParkingSpace>(LotHome), a native lot walk (12 hitches, 5.9 s, p95 702 ms in the 12-05..12-11 logs,
    // docs/894 §1). When no CarUFO object exists in the world the answer cannot be a CarUFO, so the search is skipped for that
    // one call and SetRouteOptions sets no UFO option, as EA's would. Every other caller of GetOwnedAndUsableVehicle keeps EA's
    // body (a depth flag set by RouteOptionsHook while SetRouteOptions runs, and the exact argument shape).
    // "No CarUFO": one Queries.CountObjects<CarUFO>() per sim-hour (it counts inventory objects too: EA finds Sims' imaginary
    // dolls with the same world query), and any CarUFO.OnStartup (new or loaded UFO) makes it "may exist" at once.
    // Household and selected Sims keep EA's call unless routeufoskiphh. Counters: [6982] calls skipped, [6983] EA kept (a UFO
    // exists), [6984] household exempt, [6985] world counts, [6986] CarUFO startups seen, [6987] errors.
    public static partial class Fixes
    {
        const int kRufSkip = 6982, kRufUfo = 6983, kRufHh = 6984, kRufCount = 6985, kRufStart = 6986, kRufErr = 6987;
        static bool sRufHooked;
        static int sRufDepth, sRufGen;
        static readonly RouteUfoSkipCore.Presence sRufPresence = new RouteUfoSkipCore.Presence();
        static readonly long kRufLife = SimClock.ConvertToTicks(1f, TimeUnit.Hours);

        static void ApplyRouteUfoSkip()
        {
            if (!Instantiator.kRouteUfoSkip && !Instantiator.kRouteUfoSkipHh) return;
            bool veh = Patch(typeof(Sim), "GetOwnedAndUsableVehicle", new Type[] { typeof(Lot), typeof(bool), typeof(bool), typeof(bool), typeof(bool) },
                typeof(RufVehHook), "VehHook", "VehOrig");
            bool ufo = Patch(typeof(CarUFO), "OnStartup", Type.EmptyTypes, typeof(RufUfoHook), "StartHook", "StartOrig");
            sRufHooked = veh && ufo;  // without the startup hook a new UFO could be missed for up to a sim-hour
            if (!sRufHooked) AppliedLog().Add("routeufoskip: swaps refused (vehicle " + veh + ", CarUFO.OnStartup " + ufo + "), EA's search kept");
        }

        // From RouteOptionsHook.SetRouteOptionsHook: true = the caller keeps a depth count around EA's SetRouteOptions.
        static bool RufTrack() { return sRufHooked && !OnWorker(); }

        public class RufVehHook : Sim
        {
            public Vehicle VehHook(Lot lot, bool bAddPending, bool bAllowBikes, bool bIgnoreCanDrive, bool bAllowUFO)
            {
                if (sRufDepth <= 0 || OnWorker() || !ShortcutOn("routeufoskip")) return VehOrig(lot, bAddPending, bAllowBikes, bIgnoreCanDrive, bAllowUFO);
                int[] c = PatchCounters();
                try
                {
                    int d = RouteUfoSkipCore.Decide(true, lot != null && lot == LotHome, bAddPending, bAllowBikes, bIgnoreCanDrive, bAllowUFO,
                        RufUfoMayExist(c), HouseholdExempt(this) && !ShortcutOn("routeufoskiphh"));
                    if (d == RouteUfoSkipCore.kSkip) { c[kRufSkip]++; return null; }
                    if (d == RouteUfoSkipCore.kHhExempt) c[kRufHh]++;
                    else if (lot != null && lot == LotHome && !bAddPending && !bAllowBikes && !bIgnoreCanDrive && bAllowUFO) c[kRufUfo]++;
                }
                catch (Exception) { c[kRufErr]++; }
                return VehOrig(lot, bAddPending, bAllowBikes, bIgnoreCanDrive, bAllowUFO);
            }
            public Vehicle VehOrig(Lot lot, bool bAddPending, bool bAllowBikes, bool bIgnoreCanDrive, bool bAllowUFO) { return null; } // receives Sim.GetOwnedAndUsableVehicle(Lot, bool x4)'s original body
        }

        public class RufUfoHook : CarUFO
        {
            public void StartHook()
            {
                StartOrig();
                sRufGen++;
                PatchCounters()[kRufStart]++;
            }
            public void StartOrig() { } // receives CarUFO.OnStartup's original body
        }

        static bool RufUfoMayExist(int[] c)
        {
            long now = SimClock.CurrentTicks;
            if (sRufPresence.NeedCount(now, kRufLife))
            {
                c[kRufCount]++;
                sRufPresence.Counted((int)Sims3.Gameplay.Queries.CountObjects<CarUFO>(), now, sRufGen);
            }
            return sRufPresence.MayExist(sRufGen);
        }
    }
}
