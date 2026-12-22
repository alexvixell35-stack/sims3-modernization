using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // deathcarkeep (tuning kDeathCarKeep) and npccarsale (tuning kNpcCarSale), both ON by default: they restore EA's intent
    // (docs/2660). One wrapper around EA's OnReservingSimDisposed on CarOwnable, BoatOwnable and Bicycle.
    //
    // [verified, decompiled Sim.Dispose, CarOwnable / BoatOwnable / Bicycle.OnReservingSimDisposed, GrimReaperSituation,
    // Sim.MoveInventoryItemsToSim, GameObject.SellBase] Sim.Dispose hands the Sim's reserved vehicle to
    // OnReservingSimDisposed. For cars and boats the first test is "not selectable and no home lot": destroy (meant for a
    // homeless NPC's generated car). Else park (moor) at the Sim's home; with no free space, a notice for a selectable Sim
    // and SellBase, which always pays the ACTIVE household.
    //   A1. A household Sim that dies has its inventory moved to a family member (the reserved car with it) and is then
    //       removed from the household, so at Dispose it has no home and is not selectable: the heir's car, or the car
    //       left in a community space, is destroyed with no notice and no money. EA's park-at-home / sold-with-notice
    //       path can never run for a household death.
    //   A2. A resident NPC disposed while its reserved vehicle is away from home, with no free space at its home: SellBase
    //       pays the player's household the vehicle's value with no notice.
    // deathcarkeep: a vehicle in another living Sim's inventory is left alone (the heir has it). A real owned vehicle (not
    //   GeneratedOwnableForNpc) of a Sim with no home whose owner lot still has a household takes EA's own path with that
    //   lot as home: park there, else EA's notice and SellBase when that household is the active one.
    // npccarsale: for a Sim outside the active household whose home has no free space, a generated vehicle is destroyed with
    //   no payment and a real one pays its owner lot's household, never the active one.
    // Never touched: selectable Sims (EA's path is right for them), homeless NPCs' generated cars (EA destroys them), a world
    // with no active Sim (shutdown). No EA tuning value changes. The hooks go in only when one switch is on at load.
    //
    // Counters: [29500] deathcarkeep vehicles left with the Sim holding them, [29501] parked / sold through the owner lot,
    // [29502] deathcarkeep would (switch off), [29503] npccarsale sales not paid to the active household, [29504] npccarsale
    // would (switch off: the active household's funds rose in EA's call), [29505] errors.
    // Check: DeathCarKeepChecks.cs.
    public static partial class Fixes
    {
        const int kDckKept = 29500, kDckHome = 29501, kDckWould = 29502, kNcsFixed = 29503, kNcsWould = 29504, kDckErrors = 29505;
        const int kDckCar = 0, kDckBoat = 1, kDckBike = 2;
        static readonly MethodInfo sDckBikeRack = typeof(Bicycle).GetMethod("TryParkBikeInRack", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new Type[] { typeof(Lot) }, null);

        static void ApplyDeathCarKeep()
        {
            if (!ShortcutOn("deathcarkeep") && !ShortcutOn("npccarsale")) return;
            Type[] sig = new Type[] { typeof(Sim) };
            bool a = Patch(typeof(CarOwnable), "OnReservingSimDisposed", sig, typeof(DckCarHook), "DisposedHook", "DisposedOrig");
            bool b = Patch(typeof(BoatOwnable), "OnReservingSimDisposed", sig, typeof(DckBoatHook), "DisposedHook", "DisposedOrig");
            bool c = Patch(typeof(Bicycle), "OnReservingSimDisposed", sig, typeof(DckBikeHook), "DisposedHook", "DisposedOrig");
            AppliedLog().Add("tuned: kDeathCarKeep / kNpcCarSale on: CarOwnable/BoatOwnable/Bicycle.OnReservingSimDisposed " + (a && b && c ? "patched" : "MISSING"));
        }

        // Pure (also used by the check). 0 = EA's code, 1 = leave the vehicle with the Sim holding it (deathcarkeep),
        // 2 = EA's park-or-sell with the vehicle's owner lot as home (deathcarkeep), 3 = NPC with a home: park, and a sale
        // that must not pay the active household (npccarsale).
        internal static int DckAction(bool heldByOther, bool simHasHome, bool selectable, bool generated, bool ownerLotHasHousehold, bool bike, bool simInActiveHousehold)
        {
            if (selectable) return 0;
            if (heldByOther) return bike && !simHasHome ? 0 : 1;  // EA's bike code already does nothing with no home
            if (!simHasHome) return !generated && ownerLotHasHousehold ? 2 : 0;
            return simInActiveHousehold ? 0 : 3;
        }

        // Pure: who is paid when an NPC's vehicle finds no space at home. 0 = nobody (destroy), 1 = the owner household,
        // 2 = EA's code (the owner is the active household).
        internal static int NcsPay(bool generated, bool hasOwnerHousehold, bool ownerIsActive)
        {
            if (generated || !hasOwnerHousehold) return 0;
            return ownerIsActive ? 2 : 1;
        }

        static Sim DckHolder(Vehicle v, Sim disposed)
        {
            if (!v.InInventory || v.ItemComp == null || v.ItemComp.InventoryParent == null) return null;
            Sim s = v.ItemComp.InventoryParent.Owner as Sim;
            return s != null && s != disposed && !s.HasBeenDestroyed && s.SimDescription != null ? s : null;
        }

        static bool DckTryPark(Vehicle v, Lot home, int kind)
        {
            if (kind == kDckBoat) return ((BoatOwnable)v).TryMoorBoat(home, (Boat)v, true);
            IUsesParkingSpace ps = v as IUsesParkingSpace;  // cars; a Motorcycle is a Bicycle that parks in a space (its own Park)
            if (ps != null) return v.TryParkCarInSpace(home, ps);
            return sDckBikeRack != null && (bool)sDckBikeRack.Invoke(v, new object[] { home });
        }

        // EA's destroy for a vehicle nobody is paid for (its own first branch).
        static void DckDestroy(Vehicle v)
        {
            if (Simulator.CheckYieldingContext(false)) v.FadeOut(false, true);
            else v.Destroy();
        }

        // EA's sale, paid to household h (the vehicle's owner). The active household gets EA's own notice and SellBase.
        static void DckSell(Vehicle v, Sim sim, Household h, int kind, bool notice)
        {
            if (h == Household.ActiveHousehold)
            {
                if (notice)
                {
                    string key = kind == kDckBike ? "Gameplay/Objects/Vehicles/Bicycle:BikeSoldDueToSimDeath" : "Gameplay/Objects/Vehicles/CarKeys:CarSoldDueToSimDeath";
                    StyledNotification.Show(new StyledNotification.Format(Localization.LocalizeString(key, v, sim, v.Value), v.ObjectId, sim.ObjectId, StyledNotification.NotificationStyle.kSystemMessage));
                }
                v.SellBase();
                return;
            }
            if (!v.CanBeSold()) return;  // as SellBase: kept
            h.ModifyFamilyFunds(v.Value);
            Simulator.AddObject(new OneShotFunction(v.Destroy));
        }

        // 0 = EA's body, 1 = handled here (EA's body is skipped), 2 = EA's body, with the active household's funds read
        // before and after (npccarsale off: its sale shows as a rise, SellBase pays at once).
        static int DckHandle(Vehicle v, Sim sim, bool generated, int kind)
        {
            int[] c = PatchCounters();
            try
            {
                if (v == null || sim == null || v.HasBeenDestroyed) return 0;
                Household activeHh = DckActive();
                if (activeHh == null) return 0;  // no active Sim (shutdown): EA's code neither pays nor sells
                Lot simHome = sim.LotHome, ownerLot = v.GetOwnerLot();
                Household ownerHh = ownerLot != null ? ownerLot.Household : null, simHh = sim.Household;
                int act = DckAction(DckHolder(v, sim) != null, simHome != null, sim.IsSelectable, generated, ownerHh != null, kind == kDckBike, simHh == activeHh);
                if (act == 0) return 0;
                if (act == 1 || act == 2)
                {
                    if (!ShortcutOn("deathcarkeep")) { c[kDckWould]++; return 0; }
                    if (act == 1) { c[kDckKept]++; return 1; }
                    if (sim.Inventory != null && sim.Inventory.Contains(v)) sim.Inventory.TryToRemove(v);
                    if (!DckTryPark(v, ownerLot, kind)) DckSell(v, sim, ownerHh, kind, true);
                    c[kDckHome]++;
                    return 1;
                }
                if (!ShortcutOn("npccarsale")) return 2;
                if (DckTryPark(v, simHome, kind)) return 1;  // EA's own outcome
                Household payee = ownerHh != null ? ownerHh : simHh;
                int pay = NcsPay(generated, payee != null, payee == activeHh);
                if (pay == 2) return 0;  // the active household owns it: EA's sale is right (the park just failed, nothing changed)
                if (pay == 1) DckSell(v, sim, payee, kind, false);
                else DckDestroy(v);
                c[kNcsFixed]++;
                return 1;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kDckErrors]++; return 0; }
        }

        static Household DckActive()
        {
            Sim active = Sim.ActiveActor;
            return active != null ? active.Household : null;
        }

        static int DckFunds()
        {
            Household h = DckActive();
            return h != null ? h.FamilyFunds : 0;
        }

        static void DckAfterOrig(int before)
        {
            if (DckFunds() > before) PatchCounters()[kNcsWould]++;
        }

        public class DckCarHook
        {
            public void DisposedHook(Sim sim)
            {
                CarOwnable v = (CarOwnable)(object)this;
                int r = DckHandle(v, sim, v.GeneratedOwnableForNpc, kDckCar);
                if (r == 1) return;
                int before = r == 2 ? DckFunds() : 0;
                DisposedOrig(sim);
                if (r == 2) DckAfterOrig(before);
            }
            public void DisposedOrig(Sim sim) { } // the original
        }

        public class DckBoatHook
        {
            public void DisposedHook(Sim sim)
            {
                BoatOwnable v = (BoatOwnable)(object)this;
                int r = DckHandle(v, sim, v.GeneratedOwnableForNpc, kDckBoat);
                if (r == 1) return;
                int before = r == 2 ? DckFunds() : 0;
                DisposedOrig(sim);
                if (r == 2) DckAfterOrig(before);
            }
            public void DisposedOrig(Sim sim) { } // the original
        }

        public class DckBikeHook
        {
            public void DisposedHook(Sim sim)
            {
                Bicycle v = (Bicycle)(object)this;
                int r = DckHandle(v, sim, false, kDckBike);
                if (r == 1) return;
                int before = r == 2 ? DckFunds() : 0;
                DisposedOrig(sim);
                if (r == 2) DckAfterOrig(before);
            }
            public void DisposedOrig(Sim sim) { } // the original
        }
    }
}
