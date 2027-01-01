using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Scuba;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // vehresetpocket / vehresetpockethh (tuning kVehResetPocket / kVehResetPocketHousehold) and ageupvehkeep (tuning
    // kAgeUpVehKeep), all ON by default (docs/2662). Owned vehicles are not left stranded with their "pending use" flag on.
    //
    // [verified, decompiled Sim.GetVehicle, Sim.GetOwnedAndUsableVehicle, CarOwnable.Park, Sim.CanUseVehicleRightNow,
    // CarOwnable.HandToolAllowUserPickup, SittingInVehicle.OnReset, GetInVehicleRouteAction.PerformAction]
    // GetVehicle asks with bAddPending: the owned vehicle it picks gets PendingUse = true. Only Park clears it (cars, bikes,
    // motorcycles, brooms, boats); the field is saved. CanUseVehicleRightNow refuses a flagged vehicle for every Sim, and the
    // hand tool refuses to pick it up.
    //   Reset: SittingInVehicle.OnReset gets the Sim out and only puts a homeless NPC's generated car in the inventory. An
    //   owned vehicle stays where it stood, flagged. Nobody can use it; it heals only if the same Sim reaches home while it
    //   is still the reserved vehicle (the arrive-home handler parks it).
    //   Get-in: a throw or Terminate after PlaceAt and before the seat leaves the vehicle placed, flagged and not reserved.
    // Fix (vehresetpocket: Sims the player does not control; vehresetpockethh: household and selected Sims):
    //   - after EA's OnReset (car, bike, broom; SittingInBoat for boats) the reset driver's owned vehicle has its flag
    //     cleared and, when it stands loose (no space, rack, post or inventory) with nobody else in it, goes to the driver's
    //     inventory: EA's own line for the homeless NPC car, for every owned vehicle;
    //   - the same after a get-in that ended without seating the Sim (called from VehicleLeaks.cs; vehgetinleak keeps
    //     NPC-generated and throwaway vehicles);
    //   - hourly: an owned vehicle seen flagged, with no driver and no Sim in or using it, in two passes in a row (an hour
    //     apart, so never a get-in in progress) has its flag cleared and, when loose, takes EA's driverless
    //     Park(owner lot, null). This heals saves. A boat whose driver or passenger jumped off it and still swims, dives or
    //     windsurfs is in use (DriverInTheWaterSimId, PassengersInTheWater): it waits for them and is left alone. A fire engine
    //     whose crew is out at a fire, or is about to drive back, waits for them too (VrpOnCall).
    // ageupvehkeep [verified, AgingState.AgeTransitionCompleted, Sim.SetReservedVehicle]: a child that becomes a teen gets
    //   SetReservedVehicle(null), which clears with no park and no pocket (EA's own replace path pockets the old vehicle;
    //   TimePortal pockets before it clears). The child's bike or training broom stays in the rack or stand of the lot it
    //   rode to. Fix: when a selectable Sim's reservation of a home-owned vehicle it can no longer use is cleared while that
    //   vehicle stands idle away from home, the vehicle is brought home: EA's Park(home, null), else the Sim's inventory,
    //   else the first household Sim's inventory that takes it (EA's driverless car line).
    // No Sim is moved, no player order is touched, no EA tuning value changes. Hooks go in only when a switch is on at load.
    //
    // Counters: [29520] flag cleared only, [29521] pocketed (not player Sims), [29522] vehresetpocket would, [29523]
    // vehresetpockethh would, [29524] kept (inventory refused it), [29525] errors, [29526] hourly: healed, [29527] hourly:
    // would, [29528] pocketed (household or selected Sim), [29530] ageupvehkeep brought home, [29531] ageupvehkeep would,
    // [29532] ageupvehkeep kept (no place took it).
    // Check: VehResetPocketChecks.cs.
    public static partial class Fixes
    {
        const int kVrpFlag = 29520, kVrpPocket = 29521, kVrpWould = 29522, kVrpWouldHh = 29523, kVrpKept = 29524, kVrpErrors = 29525,
            kVrpSweep = 29526, kVrpSweepWould = 29527, kVrpPocketHh = 29528, kAvkHome = 29530, kAvkWould = 29531, kAvkKept = 29532;
        static readonly FieldInfo sVrpCarSim = typeof(SittingInVehicle).GetField("mSim", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sVrpBoatSim = typeof(SittingInBoat).GetField("mSim", BindingFlags.Instance | BindingFlags.NonPublic);
        static bool sVrpHooked;
        static readonly Dictionary<ulong, bool> sVrpSeen = new Dictionary<ulong, bool>();  // vehicles seen flagged and idle in the last hourly pass

        static void ApplyVehResetPocket()
        {
            if (!ShortcutOn("vehresetpocket") && !ShortcutOn("vehresetpockethh") && !ShortcutOn("ageupvehkeep")) return;
            Type[] sig = new Type[] { typeof(IGameObject) };
            bool a = Patch(typeof(SittingInVehicle), "OnReset", sig, typeof(VrpCarHook), "ResetHook", "ResetOrig");
            bool b = Patch(typeof(SittingInBoat), "OnReset", sig, typeof(VrpBoatHook), "ResetHook", "ResetOrig");
            bool c = Patch(typeof(Sim), "SetReservedVehicle", new Type[] { typeof(Vehicle) }, typeof(AvkHook), "SetHook", "SetOrig");
            sVrpHooked = true;
            AppliedLog().Add("tuned: kVehResetPocket / kVehResetPocketHousehold / kAgeUpVehKeep on: SittingInVehicle/SittingInBoat.OnReset, Sim.SetReservedVehicle " + (a && b && c ? "patched" : "MISSING"));
        }

        // Pure (also used by the check). 0 = leave, 1 = clear the flag only, 2 = clear the flag and put it in the driver's inventory.
        internal static int VrpAction(bool ownable, bool gone, bool othersInIt, bool loose, bool flagged, bool driverHasInventory, bool driversOwn)
        {
            if (!ownable || gone || othersInIt) return 0;
            if (loose && driverHasInventory && driversOwn) return 2;
            return flagged ? 1 : 0;
        }

        // Pure: the hourly rule. 0 = leave, 1 = remember (first sighting), 2 = heal.
        internal static int VrpSweepAction(bool flagged, bool gone, bool hasDriver, bool inUse, bool seenLastPass)
        {
            if (!flagged || gone || hasDriver || inUse) return 0;
            return seenLastPass ? 2 : 1;
        }

        // Does a Sim who jumped off this boat still count on it? He swims in the sea, dives, or rides a windsurfing board.
        static bool VrpInWater(ulong id)
        {
            Sim s = id != 0 ? SimDescription.GetCreatedSim(id) : null;
            if (s == null || s.HasBeenDestroyed) return false;
            SwimmingInPool sw = s.Posture as SwimmingInPool;
            return sw != null && sw.ContainerIsOcean || s.Posture is ScubaDiving || s.Posture is SittingInBoat && s.Posture.Container is WindSurfboard;
        }

        static bool VrpSwimmers(Vehicle v)
        {
            BoatOwnable b = v as BoatOwnable;
            if (b == null) return false;
            if (VrpInWater(b.DriverInTheWaterSimId)) return true;
            if (b.PassengersInTheWater == null) return false;
            foreach (ulong id in b.PassengersInTheWater.Keys) if (VrpInWater(id)) return true;
            return false;
        }

        // Is a firefighter's crew out with this engine? EA leaves it flagged and empty in front of the burning house until they drive back.
        static bool VrpOnCall(Vehicle v)
        {
            if (!(v is Sims3.Gameplay.Objects.Vehicles.FireEngine)) return false;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null) continue;
                Sims3.Gameplay.ActiveCareer.ActiveCareers.ActiveFireFighter f = s.Occupation as Sims3.Gameplay.ActiveCareer.ActiveCareers.ActiveFireFighter;
                if (f != null && f.mEmergencyVehicleGuid == v.ObjectId && (f.CurrentJob != null || f.HasReturnToStationAlarm)) return true;
            }
            return false;
        }

        // Pure: ageupvehkeep. Is the vehicle whose reservation is being cleared brought home?
        internal static bool AvkBring(bool clearing, bool selectable, bool ownable, bool gone, bool ownedByHome, bool usableBySim, bool inInventory, bool inUse, bool atHome)
        {
            return clearing && selectable && ownable && !gone && ownedByHome && !usableBySim && !inInventory && !inUse && !atHome;
        }

        // the driver's own: owned by its home lot, or an NPC-generated vehicle whose LotHome is the driver's home
        static bool VrpDriversOwn(Vehicle v, Sim s)
        {
            Lot home = s.LotHome;
            if (v.GetOwnerLot() == home) return true;
            CarOwnable c = v as CarOwnable;
            if (c != null) return c.GeneratedOwnableForNpc && c.LotHome == home;
            BoatOwnable b = v as BoatOwnable;
            return b != null && b.GeneratedOwnableForNpc && b.LotHome == home;
        }

        // After a reset or a failed get-in: s was (or was to be) the driver of v and is no longer in it.
        static void VrpAfter(Sim s, Vehicle v, string how)
        {
            int[] c = PatchCounters();
            try
            {
                IOwnableVehicle ov = v as IOwnableVehicle;
                if (ov == null || s == null) return;
                bool player = IsPlayerSim(s), gone = VlGone(v), hh = false, other = false;
                if (!gone) VlWho(v, s, out hh, out other);
                bool alive = !s.HasBeenDestroyed && s.Inventory != null && s.SimDescription != null;
                int act = gone ? 0 : VrpAction(true, false, hh || other, VlLoose(v), ov.PendingUse, alive, alive && VrpDriversOwn(v, s));
                if (act == 0) return;
                if (!ShortcutOn(player ? "vehresetpockethh" : "vehresetpocket")) { c[player ? kVrpWouldHh : kVrpWould]++; return; }
                ov.PendingUse = false;
                string did;
                if (act == 1) { c[kVrpFlag]++; did = "flag cleared"; }
                else if (s.Inventory.Contains(v) || s.Inventory.TryToAdd(v)) { c[player ? kVrpPocketHh : kVrpPocket]++; did = "flag cleared, put in the driver's inventory"; }
                else { c[kVrpKept]++; did = "flag cleared, kept (the inventory refused it)"; }
                VlLog("vehresetpocket", "vehresetpocket: " + VlName(v) + " left by " + s.FullName + " (" + how + "): " + did);
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kVrpErrors]++; }
        }

        // Called by VehicleLeaks.cs when a get-in ended without seating the Sim (any result but Continue, or a throw). Only the
        // vehicles vehgetinleak keeps: a household or selected Sim's, or an NPC's real (not generated, not throwaway) one.
        static void VrpGetInLeft(Sim s, Vehicle v, string how)
        {
            if (!sVrpHooked || s == null || v == null || !(v is IOwnableVehicle) || VlGone(v) || VlSeated(s, v)) return;
            if (!IsPlayerSim(s) && (VlNpcGenerated(v) || VlThrowaway(v))) return;
            Simulator.AddObject(new LoopTask(delegate { if (!VlGone(v) && !VlSeated(s, v)) VrpAfter(s, v, "get-in " + how); }));
        }

        // Hourly (VehicleLeaks.cs VlHourly) and from the check: owned vehicles flagged and idle in two passes in a row.
        internal static void VrpSweep()
        {
            if (!sVrpHooked) return;
            int[] c = PatchCounters();
            Dictionary<ulong, bool> now = new Dictionary<ulong, bool>();
            foreach (Vehicle v in Sims3.Gameplay.Queries.GetObjects<Vehicle>())
            {
                try
                {
                    IOwnableVehicle ov = v as IOwnableVehicle;
                    if (ov == null || !ov.PendingUse) continue;
                    bool gone = VlGone(v), hh = false, other = false;
                    if (!gone) VlWho(v, null, out hh, out other);
                    ulong id = v.ObjectId.Value;
                    int act = VrpSweepAction(true, gone, !gone && v.Driver != null, !gone && (hh || other || v.InUse || VrpSwimmers(v) || VrpOnCall(v)), sVrpSeen.ContainsKey(id));
                    if (act == 0) continue;
                    if (act == 1) { now[id] = true; continue; }
                    Lot owner = v.GetOwnerLot();
                    bool player = owner == null || owner.Household == null || owner.Household == Household.ActiveHousehold;  // unknown scope counts as household
                    if (!ShortcutOn(player ? "vehresetpockethh" : "vehresetpocket")) { c[kVrpSweepWould]++; now[id] = true; continue; }
                    if (VlLoose(v) && owner != null) ov.Park(owner, null);  // EA's driverless park: a space, rack or post at home, else a household Sim's inventory
                    ov.PendingUse = false;
                    c[kVrpSweep]++;
                    VlLog("vehresetpocket", "vehresetpocket: " + VlName(v) + " was flagged in use with nobody in it for an hour: flag cleared" + (v.Parent != null || v.InInventory ? ", parked by EA's Park" : ""));
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kVrpErrors]++; }
            }
            sVrpSeen.Clear();
            foreach (KeyValuePair<ulong, bool> kv in now) sVrpSeen[kv.Key] = true;
        }

        public static void VehResetPocketWorldLoad() { sVrpSeen.Clear(); }

        // ---- ageupvehkeep ----

        // Before EA clears the reservation: bring an idle vehicle the Sim can no longer use home.
        static void AvkBefore(Sim s, Vehicle newVehicle)
        {
            int[] c = PatchCounters();
            try
            {
                if (newVehicle != null || s == null) return;
                Vehicle old = s.GetReservedVehicle();
                IOwnableVehicle ov = old as IOwnableVehicle;
                if (ov == null) return;
                Lot home = s.LotHome;
                bool gone = VlGone(old);
                if (!AvkBring(true, s.IsSelectable, true, gone, !gone && home != null && old.GetOwnerLot() == home, !gone && ov.CanBeUsedBy(s, true),
                    !gone && old.InInventory, !gone && old.InUse, !gone && old.LotCurrent == home)) return;
                if (!ShortcutOn("ageupvehkeep")) { c[kAvkWould]++; return; }
                ov.PendingUse = false;
                ov.Park(home, null);
                bool placed = old.InInventory || old.LotCurrent == home;
                if (!placed && s.Inventory != null) placed = s.Inventory.TryToAdd(old);
                if (!placed && s.Household != null)
                {
                    // EA's driverless car line (CarOwnable.Park): the first household Sim whose inventory takes it
                    foreach (Sim m in s.Household.Sims)
                    {
                        if (m == null || m == s || m.HasBeenDestroyed || m.Inventory == null) continue;
                        if (m.Inventory.TryToAdd(old)) { placed = true; break; }
                    }
                }
                c[placed ? kAvkHome : kAvkKept]++;
                VlLog("ageupvehkeep", "ageupvehkeep: " + VlName(old) + " can no longer be used by " + s.FullName + ": " + (placed ? "brought home" : "kept where it is (no place took it)"));
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kVrpErrors]++; }
        }

        public class AvkHook
        {
            public void SetHook(Vehicle vehicle)
            {
                if (vehicle == null) AvkBefore((Sim)(object)this, vehicle);
                SetOrig(vehicle);
            }
            public void SetOrig(Vehicle vehicle) { } // the original
        }

        public class VrpCarHook
        {
            public Posture ResetHook(IGameObject objectBeingReset)
            {
                Sim s = null;
                Vehicle v = null;
                try
                {
                    s = sVrpCarSim != null ? sVrpCarSim.GetValue(this) as Sim : null;
                    v = ((Posture)(object)this).Container as Vehicle;
                    if (v == null || s == null || v.Driver != s) v = null;
                }
                catch (Exception) { v = null; }
                Posture r = ResetOrig(objectBeingReset);
                if (v != null) VrpAfter(s, v, "reset");
                return r;
            }
            public Posture ResetOrig(IGameObject objectBeingReset) { return null; } // the original
        }

        public class VrpBoatHook
        {
            public Posture ResetHook(IGameObject objectBeingReset)
            {
                Sim s = null;
                Vehicle v = null;
                try
                {
                    s = sVrpBoatSim != null ? sVrpBoatSim.GetValue(this) as Sim : null;
                    v = ((Posture)(object)this).Container as Vehicle;
                    if (v == null || s == null || v.Driver != s) v = null;
                }
                catch (Exception) { v = null; }
                Posture r = ResetOrig(objectBeingReset);
                if (v != null) VrpAfter(s, v, "reset");
                return r;
            }
            public Posture ResetOrig(IGameObject objectBeingReset) { return null; } // the original
        }
    }
}
