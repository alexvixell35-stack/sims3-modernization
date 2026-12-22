using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Elevator;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Elevators and high-rises (docs/7702). Six switches, all ON by default. No tuning value changes. [verified, decompiled] each.
    //   elevatorslots   [66060-66062] a large dog in the car takes three spots off the free list and puts three back, also spots others stand
    //     on. The free list is made again from the riders' own spots whenever it does not match them.
    //   elevatordelete  [66063-66065] a deleted elevator, shaft or tube elevator is still on the lot when EA links the floors again, so they are
    //     linked through it until the next load. It is left out.
    //   floornumbers    [66066-66068] "Go to floor with" and the mailbox round a floor up without EA's own rounding first, so they can name
    //     the floor above.
    //   butlerkeep      [66069-66071] a neighbour who moves out of the player's high-rise sends the player's butler away.
    //   highrisemail    [66072-66074] neighbours in a high-rise placed by Edit Town get mail slots of real households.
    //   residentdoor    [66075-66077] a resident invited to another lot is never let out of the own front door.
    // 66078-66099 spare. Counters: would / fixed / errors.
    public static partial class Fixes
    {
        const int kHrsSlots = 66060, kHrsGone = 66063, kHrsFloor = 66066, kHrsButler = 66069, kHrsMail = 66072, kHrsDoor = 66075;
        const BindingFlags kHrsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sHrsCar = typeof(ElevatorInterior.ElevatorPortalComponent), sHrsRider = sHrsCar.GetNestedType("ActiveUserEntry", kHrsAll);
        static readonly FieldInfo sHrsRiders = sHrsCar.GetField("mAssignedSims", kHrsAll), sHrsFree = sHrsCar.GetField("mAvailableSlots", kHrsAll), sHrsOrder = sHrsCar.GetField("kSortSlots", kHrsAll),
            sHrsSpot = sHrsRider == null ? null : sHrsRider.GetField("mSlotAssignment", kHrsAll);
        static readonly Type sHrsWith = typeof(ElevatorDoors).GetNestedType("GoToSpecificFloorWith", kHrsAll);
        static readonly Type sHrsWithDef = sHrsWith == null ? null : sHrsWith.GetNestedType("Definition", kHrsAll);
        static readonly FieldInfo sHrsLabel = sHrsWithDef == null ? null : sHrsWithDef.GetField("mLevel", kHrsAll);
        static object sHrsLeaving;  // the piece whose deletion is being handled right now

        static bool HrsAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        // Pure: the free spots of a car. order = EA's six spots (two at the front, four behind); taken = the riders' spots, bigDog = that rider
        // is a large dog. EA's rule: a large dog at the first front spot also takes spots 5 and 6, at the second one 3 and 4.
        internal static List<int> HrsFree(int count, int[] taken, bool[] bigDog)
        {
            List<int> free = new List<int>();
            for (int i = 0; i < count; i++) free.Add(i);
            for (int i = 0; i < taken.Length; i++)
            {
                free.Remove(taken[i]);
                if (!bigDog[i]) continue;
                if (taken[i] == 0) { free.Remove(4); free.Remove(5); }
                else if (taken[i] == 1) { free.Remove(2); free.Remove(3); }
            }
            return free;
        }

        // Pure: EA's floor number for a height above the ground floor, with the rounding EA's "Go to floor" menu has. No 13th floor.
        internal static int HrsFloor(float height)
        {
            float n = (float)Math.Ceiling((float)Math.Round(height / 3f, 1));
            return (int)n + (n >= 12f ? 2 : 1);
        }

        static void ApplyHighriseFixes()
        {
            if (ShortcutOn("elevatorslots"))
            {
                if (sHrsRiders == null || sHrsFree == null || sHrsOrder == null || sHrsSpot == null) AppliedLog().Add("elevatorslots: ElevatorPortalComponent members not found");
                else
                {
                    Patch(sHrsCar, "RegisterSim", new Type[] { typeof(Sim), typeof(Slot), typeof(bool), typeof(float) }, typeof(HrsEnterHook), "EnterHook", "EnterOrig");
                    Patch(sHrsCar, "UnregisterSim", new Type[] { typeof(Sim) }, typeof(HrsExitHook), "ExitHook", "ExitOrig");
                }
            }
            if (ShortcutOn("elevatordelete"))
            {
                Patch(typeof(ElevatorDoors), "OnHandToolDeleted", Type.EmptyTypes, typeof(HrsDoorsGoneHook), "GoneHook", "GoneOrig");
                Patch(typeof(ElevatorShaft), "OnHandToolDeleted", Type.EmptyTypes, typeof(HrsShaftGoneHook), "GoneHook", "GoneOrig");
                Patch(typeof(TubeElevator), "OnHandToolDeleted", Type.EmptyTypes, typeof(HrsTubeGoneHook), "GoneHook", "GoneOrig");
                Patch(typeof(ElevatorInterior), "VerifyElevatorConnection", new Type[] { typeof(IElevatorObject), typeof(IElevatorObject), typeof(List<IElevatorObject>) }, typeof(HrsLinkHook), "LinkHook", "LinkOrig");
                Patch(typeof(TubeElevator), "VerifyElevatorConnection", new Type[] { typeof(ITubeElevatorObject), typeof(ITubeElevatorObject), typeof(List<ITubeElevatorObject>) }, typeof(HrsTubeLinkHook), "LinkHook", "LinkOrig");
                Patch(typeof(TubeElevator), "GetDisJointElevatorColumnObjects", new Type[] { typeof(ITubeElevatorObject), typeof(bool) }, typeof(HrsTubeColumnHook), "ColumnHook", "ColumnOrig");
            }
            if (ShortcutOn("floornumbers"))
            {
                if (sHrsLabel == null) AppliedLog().Add("floornumbers: GoToSpecificFloorWith.Definition.mLevel not found");
                else Patch(sHrsWithDef, "AddInteractions", new Type[] { typeof(InteractionObjectPair), typeof(Sim), typeof(ElevatorDoors), typeof(List<InteractionObjectPair>) }, typeof(HrsMenuHook), "MenuHook", "MenuOrig");
                Patch(typeof(MailboxWall), "GetFloorNumberFromPos", new Type[] { typeof(Vector3) }, typeof(HrsFloorHook), "FloorHook", "FloorOrig");
            }
            if (ShortcutOn("butlerkeep")) Patch(typeof(Service), "OnMoveOut", new Type[] { typeof(Lot) }, typeof(HrsButlerHook), "OutHook", "OutOrig");
            if (ShortcutOn("highrisemail")) Patch(typeof(Lot), "VirtualMoveIn", new Type[] { typeof(List<Household>) }, typeof(HrsMailHook), "InHook", "InOrig");
            if (ShortcutOn("residentdoor")) Patch(typeof(SimDescription), "Instantiate", new Type[] { typeof(Lot), typeof(ResourceKey) }, typeof(HrsDoorHook), "MakeHook", "MakeOrig");
        }

        // ---- elevatorslots ---- nothing changes while the list and the riders agree
        static void HrsCheckSpots(object car)
        {
            try
            {
                IDictionary riders = (IDictionary)sHrsRiders.GetValue(car);
                List<Slot> free = (List<Slot>)sHrsFree.GetValue(car), order = (List<Slot>)sHrsOrder.GetValue(null);
                int[] taken = new int[riders.Count];
                bool[] dog = new bool[riders.Count];
                int n = 0;
                foreach (DictionaryEntry e in riders)
                {
                    taken[n] = order.IndexOf((Slot)sHrsSpot.GetValue(e.Value));  // -1: EA's extra spot for a full car, never on the list
                    dog[n++] = ((SimDescription)e.Key).IsFullSizeDog;
                }
                List<int> want = HrsFree(order.Count, taken, dog);
                bool same = want.Count == free.Count;
                for (int i = 0; same && i < want.Count; i++) same = free[i] == order[want[i]];
                if (same || !HrsAct("elevatorslots", kHrsSlots)) return;
                free.Clear();
                foreach (int i in want) free.Add(order[i]);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHrsSlots + 2]++; }
        }

        public class HrsEnterHook
        {
            public bool EnterHook(Sim sim, Slot assignedSlot, bool bIsGoingUp, float minutesToDelayElevator)
            {
                bool ok = EnterOrig(sim, assignedSlot, bIsGoingUp, minutesToDelayElevator);
                if (ok) HrsCheckSpots(this);
                return ok;
            }
            public bool EnterOrig(Sim sim, Slot assignedSlot, bool bIsGoingUp, float minutesToDelayElevator) { return false; }
        }

        public class HrsExitHook
        {
            public bool ExitHook(Sim s)
            {
                bool ok = ExitOrig(s);
                if (ok) HrsCheckSpots(this);
                return ok;
            }
            public bool ExitOrig(Sim s) { return false; }
        }

        // ---- elevatordelete ----
        // Is o the piece that is being deleted, or the cabin inside the doors that are being deleted?
        static bool HrsLeaves(IGameObject o) { return o == sHrsLeaving || (o != null && o.Parent != null && o.Parent == sHrsLeaving); }

        static bool HrsGoneStart(GameObject piece, bool linked)
        {
            if (piece.LotCurrent == null || !linked || !HrsAct("elevatordelete", kHrsGone)) return false;
            sHrsLeaving = piece;
            return true;
        }

        public class HrsDoorsGoneHook
        {
            public void GoneHook()
            {
                ElevatorDoors d = (ElevatorDoors)(object)this;
                HrsGoneStart(d, ElevatorInterior.GetElevatorColumnObjects(d, true).Count > 0);
                try { GoneOrig(); }
                finally { sHrsLeaving = null; }
            }
            public void GoneOrig() { }
        }

        public class HrsShaftGoneHook
        {
            public void GoneHook()
            {
                ElevatorShaft d = (ElevatorShaft)(object)this;
                HrsGoneStart(d, ElevatorInterior.GetElevatorColumnObjects(d, true).Count > 0);
                try { GoneOrig(); }
                finally { sHrsLeaving = null; }
            }
            public void GoneOrig() { }
        }

        public class HrsTubeGoneHook
        {
            public void GoneHook()
            {
                TubeElevator d = (TubeElevator)(object)this;
                HrsGoneStart(d, TubeElevator.GetElevatorColumnObjects(d, true).Count > 0);
                try { GoneOrig(); }
                finally { sHrsLeaving = null; }
            }
            public void GoneOrig() { }
        }

        static bool HrsStays(IGameObject o) { return !HrsLeaves(o); }

        public static class HrsLinkHook
        {
            public static bool LinkHook(IElevatorObject x, IElevatorObject y, List<IElevatorObject> toCheck)
            {
                if (sHrsLeaving == null) return LinkOrig(x, y, toCheck);
                return !HrsLeaves(x) && !HrsLeaves(y) && LinkOrig(x, y, toCheck.FindAll(HrsStays));
            }
            public static bool LinkOrig(IElevatorObject x, IElevatorObject y, List<IElevatorObject> toCheck) { return false; }
        }

        public static class HrsTubeLinkHook
        {
            public static bool LinkHook(ITubeElevatorObject x, ITubeElevatorObject y, List<ITubeElevatorObject> toCheck)
            {
                if (sHrsLeaving == null) return LinkOrig(x, y, toCheck);
                return !HrsLeaves(x) && !HrsLeaves(y) && LinkOrig(x, y, toCheck.FindAll(HrsStays));
            }
            public static bool LinkOrig(ITubeElevatorObject x, ITubeElevatorObject y, List<ITubeElevatorObject> toCheck) { return false; }
        }

        public static class HrsTubeColumnHook
        {
            public static List<ITubeElevatorObject> ColumnHook(ITubeElevatorObject obj, bool bExcludeGivenElevatorObject)
            {
                List<ITubeElevatorObject> all = ColumnOrig(obj, bExcludeGivenElevatorObject);
                return sHrsLeaving == null ? all : all.FindAll(HrsStays);
            }
            public static List<ITubeElevatorObject> ColumnOrig(ITubeElevatorObject obj, bool bExcludeGivenElevatorObject) { return null; }
        }

        // ---- floornumbers ----
        public class HrsMenuHook
        {
            public void MenuHook(InteractionObjectPair iop, Sim actor, ElevatorDoors target, List<InteractionObjectPair> results)
            {
                int first = results.Count;
                MenuOrig(iop, actor, target, results);
                for (int i = first; i < results.Count; i++) HrsLabel(results[i]);
            }
            public void MenuOrig(InteractionObjectPair iop, Sim actor, ElevatorDoors target, List<InteractionObjectPair> results) { }
        }

        static void HrsLabel(InteractionObjectPair row)
        {
            try
            {
                ElevatorDoors d = row.Target as ElevatorDoors;
                if (d == null || !sHrsWithDef.IsInstanceOfType(row.InteractionDefinition)) return;
                LotLocation at = LotLocation.Invalid;
                ulong lot = World.GetLotLocation(d.Position, ref at);
                int ground = World.IsDeckFoundationAtLotLoc(lot, at.mX, at.mZ, 0) ? 1 : 0;
                if (d.Level <= ground) return;
                Vector3 p = d.PositionOnFloor;
                string right = Localization.LocalizeString("Sims3/Gameplay/Objects/Elevator/ElevatorDoors:FloorAboveGround", (float)HrsFloor(p.y - World.GetLevelHeight(p.x, p.z, ground)));
                if (right != (string)sHrsLabel.GetValue(row.InteractionDefinition) && HrsAct("floornumbers", kHrsFloor)) sHrsLabel.SetValue(row.InteractionDefinition, right);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHrsFloor + 2]++; }
        }

        public static class HrsFloorHook
        {
            public static int FloorHook(Vector3 pos)
            {
                int ea = FloorOrig(pos), right = HrsFloor(pos.y - World.GetLevelHeight(pos.x, pos.z, 0));
                return right != ea && HrsAct("floornumbers", kHrsFloor) ? right : ea;
            }
            public static int FloorOrig(Vector3 pos) { return 0; }
        }

        // ---- butlerkeep ---- when the household itself moves out, EA clears Lot.Household before this call
        public static class HrsButlerHook
        {
            public static void OutHook(Lot lot)
            {
                Butler b = Butler.Instance;
                if (lot.Household != null && b != null && b.IsAnySimAssignedToLot(lot) && HrsAct("butlerkeep", kHrsButler)) return;
                OutOrig(lot);
            }
            public static void OutOrig(Lot lot) { }
        }

        // ---- highrisemail ---- EA's single version does the same for one household, with the right kind of slot
        public class HrsMailHook
        {
            public void InHook(List<Household> households)
            {
                Lot lot = (Lot)(object)this;
                if (lot.IsWorldLot || households.Count == 0 || !(lot.FindMailbox() is MailboxWall) || !HrsAct("highrisemail", kHrsMail)) { InOrig(households); return; }
                foreach (Household h in households) lot.VirtualMoveIn(h);
            }
            public void InOrig(List<Household> households) { }
        }

        // ---- residentdoor ---- for a high-rise resident EA uses the lot argument only to ask whether the hall outside the door is public
        public class HrsDoorHook
        {
            public Sim MakeHook(Lot lot, ResourceKey outfitKey)
            {
                Lot home = ((SimDescription)(object)this).VirtualLotHome;
                return MakeOrig(home != null && home != lot && HrsAct("residentdoor", kHrsDoor) ? home : lot, outfitKey);
            }
            public Sim MakeOrig(Lot lot, ResourceKey outfitKey) { return null; }
        }
    }
}
