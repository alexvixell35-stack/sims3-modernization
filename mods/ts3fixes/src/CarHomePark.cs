using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // carhomepark / carhomeparkhh (tuning kCarHomePark / kCarHomeParkHousehold, both ON by default; docs/2663). A Sim that
    // comes home with a household car or bike in the inventory parks it when a home space or rack is free.
    //
    // [verified, decompiled Sim.InternalOnSetLotCurrent] On arriving home EA parks the reserved vehicle only when it is
    // NOT in the inventory (!Inventory.Contains(v) && v.LotCurrent != home && !v.InUse), then clears the reservation. A
    // vehicle in the inventory stays there: after a taxi, subway or group ride home, or after any trip where EA's Park found
    // no space and pocketed it. [verified, Sim.CanUseVehicleRightNow] A vehicle in one Sim's inventory cannot be used by any
    // other Sim, and [verified, ParkingSpace.FadeCarIn] its home space stays reserved and empty.
    // Fix: Sim.OnLotChangedEvent (EA's own event, raised at the end of the same handler). When a Sim enters its home lot
    // from another lot, each car or bike in its inventory that the home lot owns, that is not flagged in use, and that has a
    // place now (its reserved space, else a free space; a rack with a free slot) is taken out and given to EA's
    // Park(home, sim), the call EA's OnRouteFinished makes when the Sim drives home.
    // Left alone: a vehicle that was already in the inventory when the Sim last left home in this session (the player or EA
    // put it there at home), NPC-generated cars (EA keeps those in the inventory), brooms and boats, and everything when no
    // place is free. Not done at world load: a Sim placed at home by a load is not an arrival; its car is parked the next
    // time it comes home.
    // No Sim is moved, no order is touched, no EA tuning value changes. The listener is added only when a switch is on at load.
    // carhomepark: Sims the player does not control. carhomeparkhh: household and selected Sims.
    //
    // Counters: [29550] parked (not player Sims), [29551] carhomepark would, [29552] parked (household), [29553]
    // carhomeparkhh would, [29554] back in the inventory (EA's Park found no place after all), [29555] errors, [29556] left
    // alone (in the inventory since the Sim left home).
    // Check: CarHomeParkChecks.cs.
    public static partial class Fixes
    {
        const int kChpParked = 29550, kChpWould = 29551, kChpParkedHh = 29552, kChpWouldHh = 29553, kChpBack = 29554, kChpErrors = 29555, kChpLeft = 29556;
        static Sim.OnLotChanged sChpListener;
        static readonly Dictionary<ulong, Dictionary<ulong, bool>> sChpCarried = new Dictionary<ulong, Dictionary<ulong, bool>>();  // Sim -> vehicles in its inventory when it last left home

        static void ApplyCarHomePark()
        {
            if (!ShortcutOn("carhomepark") && !ShortcutOn("carhomeparkhh")) return;
            AppliedLog().Add("tuned: kCarHomePark / kCarHomeParkHousehold on: Sim.OnLotChangedEvent listener is added at world load (no method swap)");
        }

        // Called on every world load (Instantiator).
        public static void CarHomeParkWorldLoad()
        {
            sChpCarried.Clear();
            if (sChpListener != null) { Sim.OnLotChangedEvent -= sChpListener; sChpListener = null; }
            if (!ShortcutOn("carhomepark") && !ShortcutOn("carhomeparkhh")) return;
            sChpListener = ChpLotChanged;
            Sim.OnLotChangedEvent += sChpListener;
        }

        // Pure (also used by the check). 0 = leave, 1 = left alone (carried from home), 2 = park.
        internal static int ChpAction(bool carOrBike, bool ownedByHome, bool generated, bool flagged, bool carriedFromHome, bool placeFree)
        {
            if (!carOrBike || !ownedByHome || generated || flagged || !placeFree) return 0;
            return carriedFromHome ? 1 : 2;
        }

        // Pure: is this lot change an arrival home, a leave from home, or neither? 1 = arrival, 2 = leave, 0 = neither.
        internal static int ChpEvent(bool hasHome, bool oldIsHome, bool newIsHome, bool oldIsNull)
        {
            if (!hasHome || oldIsHome == newIsHome) return 0;
            if (newIsHome) return oldIsNull ? 0 : 1;
            return 2;
        }

        static void ChpLotChanged(Sim sim, Lot oldLot, Lot newLot)
        {
            int[] c = PatchCounters();
            try
            {
                if (sim == null || sim.HasBeenDestroyed || sim.Inventory == null || sim.SimDescription == null || sim.IsPet) return;
                Lot home = sim.LotHome;
                int ev = ChpEvent(home != null, home != null && oldLot == home, home != null && newLot == home, oldLot == null);
                if (ev == 0) return;
                ulong sid = sim.ObjectId.Value;
                List<IOwnableVehicle> held = sim.Inventory.FindAll<IOwnableVehicle, Vehicle>(false);
                if (ev == 2)
                {
                    Dictionary<ulong, bool> ids = new Dictionary<ulong, bool>();
                    foreach (IOwnableVehicle ov in held) { Vehicle hv = ov as Vehicle; if (hv != null) ids[hv.ObjectId.Value] = true; }
                    sChpCarried[sid] = ids;
                    return;
                }
                Dictionary<ulong, bool> carried;
                sChpCarried.TryGetValue(sid, out carried);
                sChpCarried.Remove(sid);
                bool player = IsPlayerSim(sim);
                foreach (IOwnableVehicle ov in held)
                {
                    Vehicle v = ov as Vehicle;
                    if (v == null || v.HasBeenDestroyed) continue;
                    CarOwnable car = v as CarOwnable;
                    Bicycle bike = v as Bicycle;
                    int act = ChpAction(car != null || bike != null, v.GetOwnerLot() == home, car != null && car.GeneratedOwnableForNpc, ov.PendingUse,
                        carried != null && carried.ContainsKey(v.ObjectId.Value), ChpPlaceFree(home, car, bike));
                    if (act == 0) continue;
                    if (act == 1) { c[kChpLeft]++; continue; }
                    if (!ShortcutOn(player ? "carhomeparkhh" : "carhomepark")) { c[player ? kChpWouldHh : kChpWould]++; continue; }
                    if (!sim.Inventory.TryToRemove(v)) continue;
                    ov.Park(home, sim);  // EA: a space or rack at home, else back into the driver's inventory
                    bool parked = !v.HasBeenDestroyed && !v.InInventory && v.Parent != null;
                    if (!parked && !v.HasBeenDestroyed && !v.InInventory) sim.Inventory.TryToAdd(v);
                    c[parked ? (player ? kChpParkedHh : kChpParked) : kChpBack]++;
                    VlLog("carhomepark", "carhomepark: " + VlName(v) + " in " + sim.FullName + "'s inventory on arriving home: " + (parked ? "parked by EA's Park" : "back in the inventory (no place)"));
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kChpErrors]++; }
        }

        // A place for it at home right now: the space reserved for the car and empty, else a free unreserved space EA's own
        // pick returns; a rack EA's own picks return for a bike.
        static bool ChpPlaceFree(Lot home, CarOwnable car, Bicycle bike)
        {
            if (home == null) return false;
            if (car != null)
            {
                ParkingSpace[] spaces = Sims3.Gameplay.Queries.GetObjects<ParkingSpace>(home);
                if (spaces == null || spaces.Length == 0) return false;
                ParkingSpace own = Vehicle.GetReservedParkingSpace(spaces, car);
                if (own != null) return own.GetParkedVehicle() == null;
                return Vehicle.GetClosestUnreservedParkingSpace(spaces, car) != null;
            }
            if (bike != null)
            {
                BikeRack[] racks = Sims3.Gameplay.Queries.GetObjects<BikeRack>(home);
                if (racks == null || racks.Length == 0) return false;
                int slot;
                return bike.GetReservedBikeRack(racks, out slot) != null || bike.GetClosestUnreservedBikeRack(racks, out slot) != null;
            }
            return false;
        }
    }
}
