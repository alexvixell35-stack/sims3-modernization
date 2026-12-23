using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.UI.Hud;
using Sims3.Gameplay.Objects.Elevator;
using Sims3.Gameplay.ObjectComponents;
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Door;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // docs/12370. A second home the family owns (Island Paradise villa, or an empty house bought in the home town) has no Household and is nobody's
    // LotHome; older code asks only those two. And the base camp or a rented resort room is a community lot to the scandal check. Switches are read per
    // call, nothing is kept in a save. [verified, decompiled + shipped tuning]
    // Counters are would (switch off, the case came up) / fixed (switch on, put right) / errors.
    //
    //   basecampprivate  [118611-118613] ON: WooHoo in the own bed at the base camp or in a rented resort room is no public scandal
    //   secondkitchen    [118614-118616] ON: microwave and food processor offer cooking in an owned second home, as the stove does
    //   villaboat        [118617-118619] ON: a boat sailed to the own villa goes to its mooring post; cars and boats bought there can be used
    //   secondhomeowner  [118620-118622] ON: four orders take things bought for the second home as the family's
    public static partial class Fixes
    {
        const int kSnhPrivate = 118611, kSnhKitchen = 118614, kSnhBoat = 118617, kSnhOwner = 118620;
        const BindingFlags kSnhAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int kSnhNoRoom = 36863;  // EA's "no room" in GetAdjoiningRoom / GetRoomConnections

        // The fields of the food menu order, by kitchen appliance (0 microwave, 1 food processor).
        class SnhMenu { public FieldInfo Recipe, Repetition, Quantity, Cost, Clicked; public bool Ok { get { return Recipe != null && Repetition != null && Quantity != null && Cost != null && Clicked != null; } } }
        static readonly SnhMenu[] sSnhMenu = new SnhMenu[2];
        static int sSnhAsking;  // > 0 while one of the four orders asks SimIsInOwnerHousehold; synchronous, always taken back

        internal static string SnhHooks = "";  // read by the check: which hooks are missing

        static void SnhGot(string sw, Type hook, bool done)
        {
            if (done) return;
            SnhHooks += (SnhHooks.Length > 0 ? ", " : "") + sw + " " + hook.Name;
            AppliedLog().Add(sw + ": " + hook.Name + " not installed");
        }

        static Type SnhNested(Type t, params string[] names)
        {
            foreach (string n in names) if (t != null) t = t.GetNestedType(n, kSnhAll);
            return t;
        }

        static bool SnhMenuFields(int i, Type def)
        {
            SnhMenu m = new SnhMenu();
            if (def != null)
            {
                m.Recipe = def.GetField("ChosenRecipe", kSnhAll); m.Repetition = def.GetField("Repetition", kSnhAll); m.Quantity = def.GetField("Quantity", kSnhAll);
                m.Cost = def.GetField("Cost", kSnhAll); m.Clicked = def.GetField("ObjectClickedOn", kSnhAll);
            }
            sSnhMenu[i] = m;
            return m.Ok;
        }

        static void ApplySecondHome()
        {
            SnhHooks = "";
            SnhGot("basecampprivate", typeof(SnhScandalHook), Patch(typeof(CelebrityManager), "WoohooDisgraceChecks", new Type[] { typeof(Sim), typeof(Sim) }, typeof(SnhScandalHook), "ScandalHook", "ScandalOrig"));

            Type micro = SnhNested(typeof(Microwave).Assembly.GetType("Sims3.Gameplay.Objects.Appliances.Microwave_Have"), "Definition");
            Type proc = SnhNested(typeof(FoodProcessor), "FoodProcessor_Have", "Definition");
            SnhGot("secondkitchen", typeof(SnhMicrowaveHook), SnhMenuFields(0, micro) && Patch(micro, "SpecificTest", null, typeof(SnhMicrowaveHook), "MicroHook", "MicroOrig"));
            SnhGot("secondkitchen", typeof(SnhProcessorHook), SnhMenuFields(1, proc) && Patch(proc, "SpecificTest", null, typeof(SnhProcessorHook), "ProcHook", "ProcOrig"));

            // BoatOwnable.Park is hooked by BoatParkGone.cs, which asks SnhMoor
            SnhGot("villaboat", typeof(SnhCarHook), Patch(typeof(CarOwnable), "CanBeUsedBy", new Type[] { typeof(Sim), typeof(bool) }, typeof(SnhCarHook), "CarHook", "CarOrig"));
            SnhGot("villaboat", typeof(SnhBoatHook), Patch(typeof(BoatOwnable), "CanBeUsedBy", new Type[] { typeof(Sim), typeof(bool) }, typeof(SnhBoatHook), "BoatHook", "BoatOrig"));
            SnhGot("villaboat", typeof(SnhRideHook), Patch(typeof(Sim), "CanUseVehicleRightNow", new Type[] { typeof(IOwnableVehicle), typeof(bool), typeof(bool) }, typeof(SnhRideHook), "RideHook", "RideOrig"));

            SnhGot("secondhomeowner", typeof(SnhOwnerHook), Patch(typeof(GameObject), "SimIsInOwnerHousehold", new Type[] { typeof(Sim) }, typeof(SnhOwnerHook), "OwnerHook", "OwnerOrig"));
            SnhGot("secondhomeowner", typeof(SnhPocketHook), Patch(typeof(PutInInventory.Definition), "Test", null, typeof(SnhPocketHook), "PocketHook", "PocketOrig"));
            Type stereo = SnhNested(typeof(Stereo), "PickUpStereo", "Definition");
            SnhGot("secondhomeowner", typeof(SnhStereoHook), stereo != null && Patch(stereo, "Test", null, typeof(SnhStereoHook), "StereoHook", "StereoOrig"));
            Type pit = SnhNested(typeof(FirePit), "PutAway", "Definition");
            SnhGot("secondhomeowner", typeof(SnhPitHook), pit != null && Patch(pit, "Test", null, typeof(SnhPitHook), "PitHook", "PitOrig"));
            Type gate = SnhNested(typeof(ElectronicGate), "ToggleGate", "Definition");
            SnhGot("secondhomeowner", typeof(SnhGateHook), gate != null && Patch(gate, "Test", null, typeof(SnhGateHook), "GateHook", "GateOrig"));
        }

        static void SnhError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // Is this change on? Counts would (off) or fixed (on).
        static bool SnhOn(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        // A lot nobody lives in that this family owns by EA's own property manager. A lot sold again is off that list; the home and community lots never count.
        internal static bool SnhOwned(Household h, Lot lot)
        {
            return h != null && lot != null && lot.IsResidentialLot && lot.Household == null && lot != h.LotHome
                && h.RealEstateManager != null && h.RealEstateManager.FindProperty(lot) != null;
        }

        // ---- basecampprivate

        // Which rooms can be reached from this one, with these doors taken as walls? EA's own walk (Sim.RecalculateAllowedRooms), without a Sim.
        static Dictionary<int, bool> SnhReach(Lot lot, int from, List<ObjectGuid> shut)
        {
            Dictionary<int, bool> seen = new Dictionary<int, bool>();
            Queue<int> todo = new Queue<int>();
            seen[from] = true;
            todo.Enqueue(from);
            while (todo.Count != 0)
            {
                int room = todo.Dequeue();
                foreach (IPortalConnectionObject p in lot.GetObjectsInRoom<IPortalConnectionObject>(room))
                {
                    if (shut != null && shut.Contains(p.ObjectId)) continue;
                    int[] next = p is ElevatorInterior ? p.GetRoomConnections() : new int[] { p.GetAdjoiningRoom(room) };
                    foreach (int n in next) if (n != kSnhNoRoom && !seen.ContainsKey(n)) { seen[n] = true; todo.Enqueue(n); }
                }
            }
            return seen;
        }

        // Is the room behind the VIP doors these two have rented? Then it is reached from outside only through them.
        static bool SnhVipRoom(ResortManager m, Lot lot, int room, Sim a, Sim b)
        {
            ulong ia = a.SimDescription.SimDescriptionId, ib = b.SimDescription.SimDescriptionId;
            foreach (ResortManager.VIPRoomData v in m.VIPRooms)
            {
                if (v.SimDescriptionId == 0 || v.DoorIds.Count == 0) continue;
                bool mine = (v.SimDescriptionId == ia || v.IsGuest(ia)) && m.IsCheckedIn(a) || (v.SimDescriptionId == ib || v.IsGuest(ib)) && m.IsCheckedIn(b);
                if (mine && SnhReach(lot, 0, null).ContainsKey(room) && !SnhReach(lot, 0, v.DoorIds).ContainsKey(room)) return true;
            }
            return false;
        }

        static bool SnhTower(ResortManager m, ResortTower tower, Sim s)
        {
            if (!m.IsCheckedIn(s)) return false;
            ObjectGuid mine = m.GetAssignedTower(s);
            // checked in for a tower room, but not told yet which tower: EA assigns the first one used
            return mine == tower.ObjectId || mine == ObjectGuid.InvalidObjectGuid && m.GetAssignedVIPGroupId(s) == 0;
        }

        static bool SnhOwnBed(IBed bed, Sim a, Sim b)
        {
            bool any = false;
            foreach (Sim o in bed.BedOwners())
            {
                if (o == null) continue;
                if (o.Household == a.Household || o.Household == b.Household) return true;
                any = true;
            }
            return !any;
        }

        internal static bool SnhPrivate(Sim a, Sim b)
        {
            Lot lot = a.LotCurrent;
            if (lot == null || !lot.IsCommunityLot) return false;
            IBed bed = a.Posture == null ? null : a.Posture.Container as IBed;
            if (lot.IsBaseCampLotType) return bed != null && (a.LotHome == lot || b.LotHome == lot) && SnhOwnBed(bed, a, b);
            if (lot.CommercialLotSubType != CommercialLotSubType.kEP10_Resort || lot.ResortManager == null) return false;
            ResortTower tower = a.CurrentInteraction == null ? null : a.CurrentInteraction.Target as ResortTower;
            if (tower != null) return SnhTower(lot.ResortManager, tower, a) || SnhTower(lot.ResortManager, tower, b);
            return SnhVipRoom(lot.ResortManager, lot, bed != null ? bed.RoomId : a.RoomId, a, b);
        }

        // The second half of EA's method, unchanged: WooHoo between two kinds of Sims is talked about wherever it happens.
        static void SnhOccult(Sim actor, Sim target)
        {
            SimDescription t = target.SimDescription, a = actor.SimDescription;
            OccultTypes ot = t.OccultManager.CurrentOccultTypes, oa = a.OccultManager.CurrentOccultTypes;
            if (ot == oa && t.IsGhost == a.IsGhost) return;
            if (ot != OccultTypes.None || t.IsGhost) SnhSend(actor, t);
            if (oa != OccultTypes.None || a.IsGhost) SnhSend(target, a);
        }

        static void SnhSend(Sim who, SimDescription with)
        {
            DisgracefulActionEvent e = new DisgracefulActionEvent(EventTypeId.kSimCommittedDisgracefulAction, who, DisgracefulActionType.WooHooWithOccult);
            e.TargetId = with.SimDescriptionId;
            EventTracker.SendEvent(e);
        }

        public class SnhScandalHook
        {
            public static void ScandalHook(Sim actor, Sim target)
            {
                bool quiet = false;
                try { quiet = SnhPrivate(actor, target) && SnhOn("basecampprivate", kSnhPrivate); }
                catch (ResetException) { throw; }
                catch (Exception e) { SnhError("basecampprivate", kSnhPrivate, e); }
                if (quiet) SnhOccult(actor, target);
                else ScandalOrig(actor, target);
            }
            public static void ScandalOrig(Sim actor, Sim target) { }  // CelebrityManager.WoohooDisgraceChecks
        }

        // ---- secondkitchen

        // EA said no only because nobody lives here, and the stove's own question (Lot.GetSharedFridgeInventory) says this Sim's family may cook here.
        static bool SnhKitchen(Sim a, GameObject o)
        {
            return o.LotCurrent != null && o.LotCurrent.Household == null && a != null && o.LotCurrent.GetSharedFridgeInventory(a) != null;
        }

        static bool SnhCanMake(int i, object def, Sim a, GameObject o, ref GreyedOutTooltipCallback tip)
        {
            SnhMenu m = sSnhMenu[i];
            Recipe r = (Recipe)m.Recipe.GetValue(def);
            Recipe.CanMakeFoodTestResult can = Food.CanMake(r, true, true, Recipe.MealTime.DO_NOT_CHECK, (Recipe.MealRepetition)m.Repetition.GetValue(def), o.LotCurrent, a,
                (Recipe.MealQuantity)m.Quantity.GetValue(def), (int)m.Cost.GetValue(def), (GameObject)m.Clicked.GetValue(def));
            return Food.PrepareTestResultCheckAndGrayedOutPieMenuSet(a, r, can, ref tip);
        }

        public class SnhMicrowaveHook
        {
            public bool MicroHook(Sim a, Microwave target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (MicroOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return true;
                try
                {
                    if (!SnhKitchen(a, target) || target.On || target.GetContainedObject(Microwave.kContainmentSlot) != null) return false;
                    Recipe r = (Recipe)sSnhMenu[0].Recipe.GetValue((object)this);
                    if (r == null || r.RecipeClassName != "MicrowaveOnlyMeal" && target.LotCurrent.GetObjects<Fridge>().Length == 0) return false;
                    return SnhOn("secondkitchen", kSnhKitchen) && SnhCanMake(0, (object)this, a, target, ref greyedOutTooltipCallback);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SnhError("secondkitchen", kSnhKitchen, e); return false; }
            }
            public bool MicroOrig(Sim a, Microwave target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }  // Microwave_Have.Definition.SpecificTest
        }

        public class SnhProcessorHook
        {
            public bool ProcHook(Sim a, FoodProcessor target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (ProcOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return true;
                try
                {
                    if (!SnhKitchen(a, target) || target.InUse || target.Parent is PoolTable || target.LotCurrent.GetObjects<Fridge>().Length == 0) return false;
                    return SnhOn("secondkitchen", kSnhKitchen) && SnhCanMake(1, (object)this, a, target, ref greyedOutTooltipCallback);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SnhError("secondkitchen", kSnhKitchen, e); return false; }
            }
            public bool ProcOrig(Sim a, FoodProcessor target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }  // FoodProcessor_Have.Definition.SpecificTest
        }

        // ---- villaboat

        // Called by BoatParkGone's hook: does this boat go to a post at the driver's own second home? Without a free post EA's way stands: the inventory.
        static bool SnhMoor(BoatOwnable boat, Lot lot, Sim driver, bool onReset)
        {
            try
            {
                if (driver == null || boat == null || boat.GeneratedOwnableForNpc || boat is WindSurfboard || !onReset && boat.HasAnyOccupants() || !SnhOwned(driver.Household, lot)) return false;
                foreach (MooringPost p in lot.GetObjects<MooringPost>())
                    if (p.GetParkedBoat() == null) return SnhOn("villaboat", kSnhBoat);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SnhError("villaboat", kSnhBoat, e); }
            return false;
        }

        // The buy mode makes the lot it is open on the owner of what is bought there, so a car bought for the second home has that lot as owner lot, not the home.
        static bool SnhRide(Sim s, GameObject v)
        {
            try { return s != null && v != null && SnhOwned(s.Household, v.GetOwnerLot()); }
            catch (ResetException) { throw; }
            catch (Exception e) { SnhError("villaboat", kSnhBoat, e); return false; }
        }

        public class SnhCarHook
        {
            public bool CarHook(Sim s, bool bIgnoreCanDrive)
            {
                if (CarOrig(s, bIgnoreCanDrive)) return true;
                CarOwnable v = (CarOwnable)(object)this;
                return SnhRide(s, v) && v.OwnableCarCanBeUsedBy(s, bIgnoreCanDrive) && SnhOn("villaboat", kSnhBoat);
            }
            public bool CarOrig(Sim s, bool bIgnoreCanDrive) { return false; }  // CarOwnable.CanBeUsedBy
        }

        public class SnhBoatHook
        {
            public bool BoatHook(Sim s, bool bIgnoreCanDrive)
            {
                if (BoatOrig(s, bIgnoreCanDrive)) return true;
                BoatOwnable v = (BoatOwnable)(object)this;
                return SnhRide(s, v) && v.OwnableCarCanBeUsedBy(s, bIgnoreCanDrive) && SnhOn("villaboat", kSnhBoat);
            }
            public bool BoatOrig(Sim s, bool bIgnoreCanDrive) { return false; }  // BoatOwnable.CanBeUsedBy
        }

        public class SnhRideHook
        {
            public bool RideHook(IOwnableVehicle vehicle, bool testOwnerLot, bool bIgnoreCanDrive)
            {
                if (RideOrig(vehicle, testOwnerLot, bIgnoreCanDrive)) return true;
                // the same question without EA's "owner lot is the home"; CanBeUsedBy above has already looked at the owner
                if (!testOwnerLot || !(vehicle is CarOwnable || vehicle is BoatOwnable) || !SnhRide((Sim)(object)this, vehicle as GameObject) || !ShortcutOn("villaboat")) return false;
                return RideOrig(vehicle, false, bIgnoreCanDrive);
            }
            public bool RideOrig(IOwnableVehicle vehicle, bool testOwnerLot, bool bIgnoreCanDrive) { return false; }  // Sim.CanUseVehicleRightNow
        }

        // ---- secondhomeowner. SimIsInOwnerHousehold keeps EA's answer for all its other callers (docs/12370 lists them).

        public class SnhOwnerHook
        {
            public bool OwnerHook(Sim sim)
            {
                if (OwnerOrig(sim)) return true;
                if (sSnhAsking <= 0) return false;
                try
                {
                    GameObject o = (GameObject)(object)this;
                    return sim != null && SnhOwned(sim.Household, o.GetOwnerLot() ?? o.LotCurrent) && SnhOn("secondhomeowner", kSnhOwner);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SnhError("secondhomeowner", kSnhOwner, e); return false; }
            }
            public bool OwnerOrig(Sim sim) { return false; }  // GameObject.SimIsInOwnerHousehold
        }

        public class SnhPocketHook
        {
            public bool PocketHook(Sim Actor, IGameObject Target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                sSnhAsking++;
                try { return PocketOrig(Actor, Target, isAutonomous, ref greyedOutTooltipCallback); } finally { sSnhAsking--; }
            }
            public bool PocketOrig(Sim Actor, IGameObject Target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }  // PutInInventory.Definition.Test
        }

        public class SnhStereoHook
        {
            public bool StereoHook(Sim a, Stereo target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                sSnhAsking++;
                try { return StereoOrig(a, target, isAutonomous, ref greyedOutTooltipCallback); } finally { sSnhAsking--; }
            }
            public bool StereoOrig(Sim a, Stereo target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }  // Stereo.PickUpStereo.Definition.Test
        }

        public class SnhPitHook
        {
            public bool PitHook(Sim a, FirePit target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                sSnhAsking++;
                try { return PitOrig(a, target, isAutonomous, ref greyedOutTooltipCallback); } finally { sSnhAsking--; }
            }
            public bool PitOrig(Sim a, FirePit target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }  // FirePit.PutAway.Definition.Test
        }

        public class SnhGateHook
        {
            public bool GateHook(Sim a, ElectronicGate target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                sSnhAsking++;
                try { return GateOrig(a, target, isAutonomous, ref greyedOutTooltipCallback); } finally { sSnhAsking--; }
            }
            public bool GateOrig(Sim a, ElectronicGate target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }  // ElectronicGate.ToggleGate.Definition.Test
        }
    }
}
