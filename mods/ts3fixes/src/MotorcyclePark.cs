using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Motorcycles (docs/8700). Four switches, all ON by default. No tuning value changes. [verified, decompiled].
    // A Motorcycle is a Bicycle to EA's code, but it stands in a parking space, not in a bike rack. Counters are would / fixed / errors.
    //
    //   motodeathpark  [74000-74002] the motorcycle of a Sim who is gone goes to a parking space at home or to the family, not to a bike rack or a sale
    //   motoresetstay  [74003-74005] a parked motorcycle that is reset stays where it stands, as a car does
    //   motospacekeep  [74006-74008] the home space of a motorcycle is held for it, and is lent to another household vehicle when nothing else is free
    //   motosnow       [74009-74011] a motorcycle ride wears the snow off the roads, as every other vehicle does
    public static partial class Fixes
    {
        const int kMpkDeath = 74000, kMpkReset = 74003, kMpkSpace = 74006, kMpkSnow = 74009;
        const BindingFlags kMpkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). MpkDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool MpkTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void MpkDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool MpkHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sMpkReserved = typeof(ParkingSpace).GetField("mReservedVehicle", kMpkAll), sMpkPending = typeof(Bicycle).GetField("mPendingUse", kMpkAll);

        static void ApplyMotorcyclePark()
        {
            if (ShortcutOn("motodeathpark"))
                Patch(typeof(Bicycle), "OnReservingSimDisposed", new Type[] { typeof(Sim) }, typeof(MpkGoneHook), "GoneHook", "GoneOrig");
            if (ShortcutOn("motoresetstay") && MpkHave("motoresetstay", sMpkPending, "Bicycle.mPendingUse"))
                Patch(typeof(Motorcycle), "Park", new Type[] { typeof(Lot), typeof(Sim) }, typeof(MpkParkHook), "ParkHook", "ParkOrig");
            if (ShortcutOn("motospacekeep") && MpkHave("motospacekeep", sMpkReserved, "ParkingSpace.mReservedVehicle"))
            {
                Patch(typeof(ParkingSpace), "FadeCarIn", Type.EmptyTypes, typeof(MpkFadeHook), "FadeHook", "FadeOrig");
                Patch(typeof(Vehicle), "TryParkCarInSpace", new Type[] { typeof(Lot), typeof(IUsesParkingSpace) }, typeof(MpkLendHook), "TryHook", "TryOrig");
            }
            if (ShortcutOn("motosnow"))
                Patch(typeof(Motorcycle), "OnRouteFinished", new Type[] { typeof(Route), typeof(bool), typeof(bool) }, typeof(MpkRideHook), "RideHook", "RideOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // May an empty space that is held for another vehicle be used by this one? gone: the holder no longer exists.
        // moto: the holder or the comer is a motorcycle (two cars are homespacelend's case). away: the holder is in an
        // inventory or stands on another lot.
        internal static bool MpkLend(bool empty, bool gone, bool moto, bool sameHome, bool away, bool busy)
        {
            return empty && (gone || (moto && sameHome && away && !busy));
        }

        // ---- motodeathpark -----------------------------------------------------------------------------------------------

        // EA's rule for a car without a driver (CarOwnable.Park): a space at home, else the first of the family who can carry it.
        static bool MpkKeep(Motorcycle m, Sim gone, Lot home)
        {
            if (m.TryParkCarInSpace(home, m)) return true;
            if (home.Household == null) return false;
            foreach (SimDescription d in home.Household.SimDescriptions)
            {
                Sim s = d.CreatedSim;
                if (s == null || s == gone || s.HasBeenDestroyed || s.Inventory == null) continue;
                if (s.Inventory.Contains(m) || s.Inventory.TryToAdd(m)) return true;
            }
            return false;
        }

        public class MpkGoneHook
        {
            public void GoneHook(Sim sim)
            {
                try
                {
                    Motorcycle m = (object)this as Motorcycle;
                    if (m != null && sim != null && sim.LotHome != null && !m.HasBeenDestroyed && Sim.ActiveActor != null)
                    {
                        Sim holder = m.InInventory && m.ItemComp != null && m.ItemComp.InventoryParent != null ? m.ItemComp.InventoryParent.Owner as Sim : null;
                        if (MpkTry("motodeathpark", kMpkDeath))
                        {
                            if (holder != null && holder != sim && !holder.HasBeenDestroyed) { MpkDone(true, kMpkDeath); return; }  // the family has it already
                            if (holder == sim) sim.Inventory.TryToRemove(m);
                            if (MpkKeep(m, sim, sim.LotHome)) { MpkDone(true, kMpkDeath); return; }
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMpkDeath + 2]++; }
                GoneOrig(sim);  // nobody can take it: EA's sale and notice
            }
            public void GoneOrig(Sim sim) { }
        }

        // ---- motoresetstay -----------------------------------------------------------------------------------------------

        public class MpkParkHook
        {
            // Bicycle.DoReset leaves only a bike in a bike rack alone and parks everything else at home
            public void ParkHook(Lot targetlot, Sim driver)
            {
                try
                {
                    Motorcycle m = (Motorcycle)(object)this;
                    if (driver == null && m.Parent is ParkingSpace && MpkTry("motoresetstay", kMpkReset))
                    {
                        sMpkPending.SetValue(m, false);  // the Sim who was on the way to it is not any more
                        MpkDone(m.Parent is ParkingSpace, kMpkReset);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMpkReset + 2]++; }
                ParkOrig(targetlot, driver);
            }
            public void ParkOrig(Lot targetlot, Sim driver) { }
        }

        // ---- motospacekeep -----------------------------------------------------------------------------------------------

        public class MpkFadeHook
        {
            public void FadeHook()
            {
                ParkingSpace p = (ParkingSpace)(object)this;
                Motorcycle m = null;
                try { m = p.ReservedVehicle as Motorcycle; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMpkSpace + 2]++; }
                FadeOrig();
                try
                {
                    if (m == null || m.HasBeenDestroyed || p.ReservedVehicle != null || p.LotCurrent == null || p.LotCurrent.Household == null || m.GetOwnerLot() != p.LotCurrent) return;
                    if (!MpkTry("motospacekeep", kMpkSpace)) return;
                    sMpkReserved.SetValue(p, m);
                    MpkDone(p.ReservedVehicle == m, kMpkSpace);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMpkSpace + 2]++; }
            }
            public void FadeOrig() { }
        }

        static ParkingSpace MpkFind(Lot lot, IUsesParkingSpace comer)
        {
            GameObject v = (GameObject)(object)comer;
            bool large = comer is FireEngine, wide = comer is FoodTruckBase;
            ParkingSpace best = null;
            float bestD = float.MaxValue;
            foreach (ParkingSpace p in Sims3.Gameplay.Queries.GetObjects<ParkingSpace>(lot))
            {
                if (p == null || (!large && p is LargeParkingSpace) || (!wide && p is WideParkingSpace)) continue;
                Vehicle h = p.ReservedVehicle as Vehicle;
                if (p.ReservedVehicle == null || p.ReservedVehicle == comer) continue;
                bool gone = h != null && h.HasBeenDestroyed;
                bool away = !gone && h != null && (h.InInventory || (h.Parent is ParkingSpace && h.Parent != p && h.LotCurrent != lot));
                IOwnableVehicle o = h as IOwnableVehicle;
                bool busy = !gone && h != null && (h.InUse || h.Driver != null || (o != null && o.PendingUse));
                if (!MpkLend(p.GetParkedVehicle() == null, gone, h is Motorcycle || comer is Motorcycle, h != null && !gone && h.GetOwnerLot() == lot && v.GetOwnerLot() == lot, away, busy)) continue;
                float d = (p.Position - v.Position).LengthSqr();
                if (d < bestD) { best = p; bestD = d; }
            }
            return best;
        }

        public class MpkLendHook
        {
            public bool TryHook(Lot targetlot, IUsesParkingSpace vehicle)
            {
                if (TryOrig(targetlot, vehicle)) return true;
                ParkingSpace p = null;
                try
                {
                    if (targetlot != null && vehicle != null) p = MpkFind(targetlot, vehicle);
                    if (p == null || !MpkTry("motospacekeep", kMpkSpace)) return false;
                    p.UnReserveSpot(p.ReservedVehicle);
                    MpkDone(p.ReservedVehicle == null, kMpkSpace);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMpkSpace + 2]++; }
                if (p == null || p.ReservedVehicle != null) return false;
                p.ParkVehicle(vehicle);  // EA's line after its own pick
                return true;
            }
            public bool TryOrig(Lot targetlot, IUsesParkingSpace vehicle) { return false; }
        }

        // ---- motosnow ----------------------------------------------------------------------------------------------------

        public class MpkRideHook
        {
            public void RideHook(Route r, bool routeSuccess, bool atDestination)
            {
                try
                {
                    // Vehicle.OnRouteFinished, which this class forgets to call
                    if (routeSuccess && r != null && SeasonsManager.Enabled && MpkTry("motosnow", kMpkSnow))
                    {
                        SeasonsManager.OnVehicleRouteFinished(r.GetRouteLength());
                        MpkDone(true, kMpkSnow);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMpkSnow + 2]++; }
                RideOrig(r, routeSuccess, atDestination);
            }
            public void RideOrig(Route r, bool routeSuccess, bool atDestination) { }
        }
    }
}
