using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // npccarownerlot (tuning kNpcCarOwnerLot, ON by default, restores EA intent; docs/2527, corrects docs/544 §3). NPC cars
    // and bikes parked away from home stay their NPC's, so the NPC drives them away again instead of leaving them behind.
    //
    // [verified, decompiled Sim.GetNpcVehicle, GameObject.UpdateOwnerLot, CarOwnable.Park, Sim.CanUseVehicleRightNow,
    // Sim.SetReservedVehicle, Inventory.SetLotOwner] GetNpcVehicle makes the NPC's car out of the world and sets only LotHome;
    // its owner lot stays null. UpdateOwnerLot (on every lot change) sets a null owner lot to the first real lot the object
    // is on, so a new car that first touches a community lot (the departure lot or the lot where CarOwnable.Park puts it in a
    // space) is owned by that lot. On the next trip CanUseVehicleRightNow(testOwnerLot: true) rejects it (owner lot is not the
    // NPC's LotHome) in the reserved branch and in the parked search, GetNpcVehicle makes a second car, and SetReservedVehicle
    // moves the reservation to it without taking the first one (the same test fails), so the first car stays in the space
    // for good: no EA handler ever sees it again. EA's own path for the same car, the NPC's inventory, sets the owner lot to
    // the NPC's LotHome (Inventory.SetLotOwner); a car taken from there parks and is reused fine. Bikes (Bicycle.Park, e.g.
    // the France NPC Scooter, which is not marked GeneratedOwnableForNpc) take the same owner-lot path.
    // Fix: after EA's Park, a vehicle an NPC driver parked in a space or rack (not in an inventory) gets the driver's LotHome as
    // owner lot, as EA's inventory path gives it. World load: an NPC-generated car already parked in a community space whose
    // LotHome still belongs to an NPC household and whose owner lot is another lot gets its LotHome back (nothing is destroyed;
    // cars of NPCs that are gone are counted and kept). Household cars, cars in use and player drivers are never touched.
    //
    // Counters: [13340] NPC car owner lot set on park, [13341] NPC bike owner lot set on park, [13342] parked NPC cars
    // repaired at load, [13343] stranded NPC cars kept at load (no NPC home), [13344] errors, [14110] would: switch off at
    // runtime, an NPC driver's vehicle parked with an owner lot that is not the driver's home (EA's Park ran; the same
    // read-only test as the on path, once per park).
    // Check: NpcCarOwnerLotChecks.cs.
    public static partial class Fixes
    {
        const int kNcoCar = 13340, kNcoBike = 13341, kNcoRepaired = 13342, kNcoStranded = 13343, kNcoErrors = 13344, kNcoWould = 14110;

        static void ApplyNpcCarOwnerLot()
        {
            if (!ShortcutOn("npccarownerlot")) return;
            bool a = Patch(typeof(CarOwnable), "Park", new Type[] { typeof(Lot), typeof(Sim) }, typeof(NcoCarHook), "ParkHook", "ParkOrig");
            bool b = Patch(typeof(Bicycle), "Park", new Type[] { typeof(Lot), typeof(Sim) }, typeof(NcoBikeHook), "ParkHook", "ParkOrig");
            AppliedLog().Add("tuned: kNpcCarOwnerLot on: CarOwnable.Park/Bicycle.Park " + (a && b ? "patched" : "MISSING"));
        }

        // Pure (also used by the check): should a parked vehicle get its NPC driver's home as owner lot? Only an NPC driver,
        // only a vehicle left in the world (not in an inventory), only when the owner lot differs.
        internal static bool NcoShouldSet(bool hasDriver, bool driverIsNpc, bool inInventory, bool destroyed, bool ownerIsHome)
        {
            return hasDriver && driverIsNpc && !inInventory && !destroyed && !ownerIsHome;
        }

        // Pure: should the load pass give a parked NPC-generated car its LotHome back?
        internal static int NcoLoadAction(bool generated, bool communityLot, bool inUse, bool ownerIsHome, bool homeHasNpcHousehold)
        {
            if (!generated || !communityLot || inUse || ownerIsHome) return 0;  // 0 = leave
            return homeHasNpcHousehold ? 1 : 2;                                 // 1 = repair, 2 = stranded (kept)
        }

        static void NcoAfterPark(GameObject v, Sim driver, int counter)
        {
            int[] c = PatchCounters();
            try
            {
                if (v == null || driver == null) return;
                if (!NcoShouldSet(true, driver.IsNPC, v.InInventory, v.HasBeenDestroyed, v.GetOwnerLot() == driver.LotHome)) return;
                if (!ShortcutOn("npccarownerlot")) { c[kNcoWould]++; return; }
                v.SetOwnerLot(driver.LotHome);
                c[counter]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kNcoErrors]++; }
        }

        static bool NcoNpcHousehold(Lot home)
        {
            Household h = home != null ? home.Household : null;
            return h != null && h != Household.ActiveHousehold;
        }

        // Called on every world load (Instantiator).
        public static void NpcCarOwnerLotWorldLoad()
        {
            if (!ShortcutOn("npccarownerlot")) return;
            int[] c = PatchCounters();
            foreach (ParkingSpace ps in Sims3.Gameplay.Queries.GetObjects<ParkingSpace>())
            {
                try
                {
                    CarOwnable car = ps != null ? ps.GetParkedVehicle() as CarOwnable : null;
                    if (car == null || car.HasBeenDestroyed) continue;
                    Lot here = ps.LotCurrent;
                    int act = NcoLoadAction(car.GeneratedOwnableForNpc, here != null && here.IsCommunityLot, car.InUse, car.GetOwnerLot() == car.LotHome, NcoNpcHousehold(car.LotHome));
                    if (act == 1) { car.SetOwnerLot(car.LotHome); c[kNcoRepaired]++; }
                    else if (act == 2) c[kNcoStranded]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kNcoErrors]++; }
            }
        }

        public class NcoCarHook
        {
            public void ParkHook(Lot targetlot, Sim driver)
            {
                ParkOrig(targetlot, driver);
                CarOwnable car = (CarOwnable)(object)this;
                if (car.GeneratedOwnableForNpc) NcoAfterPark(car, driver, kNcoCar);
            }
            public void ParkOrig(Lot targetlot, Sim driver) { } // the original
        }

        public class NcoBikeHook
        {
            public void ParkHook(Lot targetlot, Sim driver)
            {
                ParkOrig(targetlot, driver);
                NcoAfterPark((Bicycle)(object)this, driver, kNcoBike);
            }
            public void ParkOrig(Lot targetlot, Sim driver) { } // the original
        }
    }
}
