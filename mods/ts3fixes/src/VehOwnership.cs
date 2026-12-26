using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Two vehicle ownership fixes (docs/6000), each behind its own switch, both ON by default (EA bug fixes):
    //
    // joinboatlot (kJoinBoatLot) [verified, decompiled]: Household.Add gives a joining Sim's reserved vehicle the new home lot
    //   as its owner lot, but not the reserved boat. EA's sibling Sim.OnHomeLotChanged does both, and nothing in Add calls it.
    //   A boat that is away when its Sim marries in or moves in keeps the old home as owner lot, so once the reservation ends
    //   Sim.CanUseVehicleRightNow (testOwnerLot) refuses it to the Sim and to the new household. Fix: after EA's Add, the boat
    //   step of OnHomeLotChanged, same tests. Counters [49600] would, [49601] fixed, [49602] errors.
    // resvehdead (kResVehDead) [verified]: Sim.GetReservedBoat drops a destroyed boat; GetReservedVehicle returns the field as
    //   it is. CarOwnable, Bicycle and MagicBroom Dispose clear the reservation only for the first match in the owner lot's
    //   household, and other vehicles (taxis, limos) clear nobody's. A Sim outside that household keeps the dead vehicle: the
    //   object stays in the save, Sim's lot-change code can Park it on arrival home, and SetReservedVehicle tests it before it
    //   takes another. GetReservedVehicle is a bare field getter that the game inlines, so the fix is at the source: after
    //   Vehicle.Dispose every Sim that still reserves that vehicle drops it (EA's SetReservedVehicle(null)), and one pass at
    //   world load drops destroyed ones already in a save. Counters [49603] would, [49604] fixed, [49605] errors.
    //
    // Neither moves a Sim or a vehicle, changes a tuning value or touches a player order. Both apply to all Sims (EA bug fixes,
    // docs/1024). Checks: VehOwnershipChecks.cs.
    public static partial class Fixes
    {
        const int kJblWould = 49600, kJblFixed = 49601, kJblErrors = 49602;
        const int kRvdWould = 49603, kRvdFixed = 49604, kRvdErrors = 49605;
        static bool sRvdHooked;

        static void ApplyVehOwnership()
        {
            if (ShortcutOn("joinboatlot"))
                Patch(typeof(Household), "Add", new Type[] { typeof(SimDescription) }, typeof(JblHook), "AddHook", "AddOrig");
            if (ShortcutOn("resvehdead") && !sRvdHooked)
            {
                sRvdHooked = true;
                Patch(typeof(Vehicle), "Dispose", Type.EmptyTypes, typeof(RvdHook), "DisposeHook", "DisposeOrig");
                World.OnWorldLoadFinishedEventHandler += delegate { RvdSweep(null); };
            }
        }

        // Pure: EA's test in Sim.OnHomeLotChanged for an owned reserved boat.
        internal static bool JblMoves(bool ownedBoat, bool hasNewLot, bool sameLot) { return ownedBoat && hasNewLot && !sameLot; }

        // Pure: is this reservation dead? `disposing` is the vehicle being disposed now, null for the load pass.
        internal static bool RvdDead(bool hasReserved, bool isDisposing, bool loadPass, bool destroyed)
        {
            return hasReserved && (loadPass ? destroyed : isDisposing);
        }

        public class JblHook
        {
            public void AddHook(SimDescription simDescription)
            {
                AddOrig(simDescription);
                int[] c = PatchCounters();
                try
                {
                    Sim s = simDescription != null ? simDescription.CreatedSim : null;
                    if (s == null) return;
                    Household h = (Household)(object)this;
                    if (simDescription.Household != h) return;
                    BoatOwnable b = s.GetReservedBoat() as BoatOwnable;
                    Lot home = h.LotHome;
                    if (b == null || !JblMoves(true, home != null, b.GetOwnerLot() == home)) return;
                    if (!ShortcutOn("joinboatlot")) { c[kJblWould]++; return; }
                    b.SetOwnerLot(home);
                    c[kJblFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kJblErrors]++; }
            }
            public void AddOrig(SimDescription simDescription) { }
        }

        public class RvdHook
        {
            public void DisposeHook()
            {
                Vehicle v = (Vehicle)(object)this;
                try { DisposeOrig(); }
                finally { RvdSweep(v); }
            }
            public void DisposeOrig() { }
        }

        static void RvdSweep(Vehicle gone)
        {
            int[] c = PatchCounters();
            try
            {
                IList<Sim> all = LotManager.Actors;
                if (all == null) return;
                bool on = ShortcutOn("resvehdead");
                for (int i = all.Count - 1; i >= 0; i--)
                {
                    Sim s = all[i];
                    if (s == null) continue;
                    Vehicle r = s.GetReservedVehicle();
                    if (r == null || !RvdDead(true, r == gone, gone == null, gone == null && r.HasBeenDestroyed)) continue;
                    if (!on) { c[kRvdWould]++; continue; }
                    s.SetReservedVehicle(null);
                    c[kRvdFixed]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kRvdErrors]++; }
        }
    }
}
