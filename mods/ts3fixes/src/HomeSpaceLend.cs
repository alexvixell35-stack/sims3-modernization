using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // homespacelend / homespacelendhh (tuning kHomeSpaceLend / kHomeSpaceLendHousehold, both ON by default; docs/2665). A
    // household car may park in an empty home space that is held for another household car that is not coming.
    //
    // [verified, decompiled ParkingSpace.FadeCarIn, ParkingSpace.ParkVehicle] A home space keeps its reservation for a car
    // whose LotHome is this lot, also while that car is in an inventory or parked on another lot.
    // [verified, Vehicle.TryParkCarInSpace, Vehicle.GetClosestUnreservedParkingSpace, CarOwnable.Park] A car that comes
    // home takes its own reserved space, else the closest space with no reservation and no car. With none, it goes to the
    // driver's inventory, while a reserved space stands empty.
    // Rule added: when EA's pick finds no space, a household car at its own home lot may take an empty space reserved for
    // another car of the same lot that is in an inventory or parked on another lot, and is not in use or about to be used.
    // The reservation is released with EA's UnReserveSpot; EA's ParkVehicle then reserves the space for the car that parks.
    // The other car later takes any free space or the inventory, as EA already does. EA's size rules stay (large and wide
    // spaces). No EA tuning value changes.
    // Hook: Vehicle.TryParkCarInSpace, after EA's body returned false (no space). Only real parks reach it; a caller that
    // only asks GetClosestUnreservedParkingSpace changes nothing. The hook goes in only when a switch is on at load.
    // homespacelend: lots of households the player does not play. homespacelendhh: the active household's lot.
    //
    // Counters: [29570] space lent (other households), [29571] homespacelend would, [29572] space lent (active household),
    // [29573] homespacelendhh would, [29574] errors.
    // Check: HomeSpaceLendChecks.cs.
    public static partial class Fixes
    {
        const int kHslqLent = 29570, kHslqWould = 29571, kHslqLentHh = 29572, kHslqWouldHh = 29573, kHslqErrors = 29574;

        static bool sHslqHooked;

        static void ApplyHomeSpaceLend()
        {
            if (!ShortcutOn("homespacelend") && !ShortcutOn("homespacelendhh")) return;
            sHslqHooked = Patch(typeof(Vehicle), "TryParkCarInSpace", new Type[] { typeof(Lot), typeof(IUsesParkingSpace) }, typeof(HslqHook), "TryHook", "TryOrig");
            AppliedLog().Add("tuned: kHomeSpaceLend / kHomeSpaceLendHousehold on: Vehicle.TryParkCarInSpace " + (sHslqHooked ? "patched" : "MISSING"));
        }

        public class HslqHook
        {
            public bool TryHook(Lot targetlot, IUsesParkingSpace vehicle)
            {
                if (TryOrig(targetlot, vehicle)) return true;
                ParkingSpace ps = null;
                try { if (targetlot != null && vehicle != null) ps = HslqLend(Sims3.Gameplay.Queries.GetObjects<ParkingSpace>(targetlot), vehicle); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHslqErrors]++; ps = null; }
                if (ps == null) return false;
                ps.ParkVehicle(vehicle);  // EA's line after its own pick
                return true;
            }
            public bool TryOrig(Lot targetlot, IUsesParkingSpace vehicle) { return false; } // the original
        }

        // Pure (also used by the check): may this space be lent to the car?
        internal static bool HslqCan(bool spaceOnOwnerLot, bool reservedForOther, bool spaceEmpty, bool reservedSameOwner, bool reservedAway, bool reservedBusy, bool sizeOk)
        {
            return spaceOnOwnerLot && reservedForOther && spaceEmpty && reservedSameOwner && reservedAway && !reservedBusy && sizeOk;
        }

        // The space to lend, its reservation already released; null = nothing to lend (EA's result stands).
        static ParkingSpace HslqLend(ParkingSpace[] spaces, IUsesParkingSpace vehicle)
        {
            int[] c = PatchCounters();
            try
            {
                CarOwnable car = vehicle as CarOwnable;
                if (spaces == null || car == null || car.HasBeenDestroyed || car.GeneratedOwnableForNpc) return null;
                Lot owner = car.GetOwnerLot();
                if (owner == null || owner.Household == null) return null;
                bool large = vehicle is FireEngine, wide = vehicle is FoodTruckBase;
                ParkingSpace best = null;
                float bestD = float.MaxValue;
                foreach (ParkingSpace ps in spaces)
                {
                    if (ps == null || ps.HasBeenDestroyed) continue;
                    IUsesParkingSpace res = ps.ReservedVehicle;
                    CarOwnable rc = res as CarOwnable;
                    bool alive = rc != null && !rc.HasBeenDestroyed;
                    bool away = alive && (rc.InInventory || (rc.Parent is ParkingSpace && rc.Parent != ps && rc.LotCurrent != owner));
                    bool busy = alive && (rc.InUse || rc.Driver != null || ((IOwnableVehicle)rc).PendingUse);
                    if (!HslqCan(ps.LotCurrent == owner, res != null && res != vehicle, ps.GetParkedVehicle() == null, alive && rc.GetOwnerLot() == owner, away, busy,
                        (large || !(ps is LargeParkingSpace)) && (wide || !(ps is WideParkingSpace)))) continue;
                    float d = (ps.Position - vehicle.Position).LengthSqr();
                    if (d < bestD) { best = ps; bestD = d; }
                }
                if (best == null) return null;
                bool player = owner.Household == Household.ActiveHousehold;
                if (!ShortcutOn(player ? "homespacelendhh" : "homespacelend")) { c[player ? kHslqWouldHh : kHslqWould]++; return null; }
                IUsesParkingSpace was = best.ReservedVehicle;
                best.UnReserveSpot(was);
                c[player ? kHslqLentHh : kHslqLent]++;
                VlLog("homespacelend", "homespacelend: " + VlName(best) + " on " + owner.Name + " was held for " + VlName(was) + " (not coming): lent to " + VlName(vehicle));
                return best;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kHslqErrors]++; return null; }
        }
    }
}
