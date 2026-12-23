using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Moving;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Resort;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.TimeTravel;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // emptypickend / emptypickendhh (docs/929 §4, the leads of docs/957 §4.3): random picks on a list that can be empty
    // where EA wrote no null test right after, or wrote one the throw never reaches. Same mechanism as emptypick2: the
    // hook runs EA's method; when it throws the exception an empty pick of that site throws (EmptyPick2Core /
    // MissingEntryCore.Matches) and the list it read is empty now (re-read in the catch, no yield in between), the hook
    // takes the outcome named per site, otherwise it rethrows. Where nothing has happened before the pick, the guard
    // tests the list before the call instead. [verified, decompiled]
    //
    //   site 0  NectarMaker.PredictComboEffectiveness.Run: `list[0]` on the barrel's ingredients after the walk (Test wants
    //           a full barrel; it can be emptied meanwhile). EA's null test continues to a "just one fruit" message for an
    //           empty barrel; the fix ends the interaction as failed (Run returns false; Cleanup ends the commodity updates
    //           and the standard entry): no prediction for an empty barrel.
    //   site 1  PlayInSandJig.PlayInSand.GetBuriedObjectOrRandomReward: picks from the sandbox items not in use (tested only
    //           with NumItemsStored > 0). EA's own fallback right after: a random reward (GetRandomReward), which the
    //           hook returns, exactly EA's null path.
    //   site 2  ResortBuffetTable.DineHere.Run: picks a serving container on the table for each diner, no test; a table
    //           with no food throws before any diner is pushed. Fix: Run returns false (nobody is sent to an empty table).
    //           (ConsumeMoreFood, the same pick after a meal, is already covered by buffetemptypick in EpBatch1aLogic.cs,
    //           which draws only among tables that hold servings.)
    //   site 3  SocialWorkerAdoptionSituation.InstantiateNewKid.OnAdoptionDialogCompletion: picks an adult on the lot to
    //           receive the child; every adult can have left during the dialog. Guard before the call (EA would first
    //           create the child's SimDescription and leak it; it joins the family only after the pick). Ending: what EA does
    //           when she arrives and no teen or older is there (RouteToLot.OnRoute): its notice "NoAdultOnLot", she drives
    //           off, nothing is charged. Not EA's OnAdoptionDialogFailure: that goes to Leave, which charges the family.
    //           Household: emptypickendhh only.
    //   site 4  MailboxWall.MoveIn (apartments): with no unused door EA reassigns a random assigned one; an apartment
    //           with no door at all throws inside the move-in. Fix: no door for the household (the method's own
    //           "nothing to assign" return, as for a virtual household); nothing was changed before the pick.
    //   site 5  GhostHunter.GhostHunterJob.GetRandomRoomWithHiddenGhost: mJigs present but empty. Fix: the method's
    //           own "no room" value (36863, its other return).
    //   site 6  MovingSituation.CreateGoToLotWithFollowersInstance (from the Init / WaveFinished of its four child
    //           situations): MovingSims empty. Fix at the callers: the moving situation exits, what EA's
    //           OnParticipantDeleted does when the last mover goes.
    //   site 7  FutureDescendantService.UpdateHouseholdHomeLot: Sims moved out of the chosen lot are each sent to a
    //           random EP11 park / cafeteria / community centre; a world without one throws inside the loop, after the
    //           move-out, and skips the descendant household's move-in. EA's null branch skips the visit; the hook
    //           resumes after the loop: the lot EA chose (the one gone from its available lists) gets the descendant
    //           household, its Sims are sent home and their mini descriptions get the lot (the method's last statements,
    //           as calls; the method is not copied). The house they leave is free again.
    //
    // Who: emptypickend acts for NPCs and Sim-less callbacks; household and selected Sims (adoption, the active
    // household's move-in and moves, its ghost hunter, its Sims at the sandbox / nectar maker / buffet) only with
    // emptypickendhh. Counters [7620] taken, [7621] left (off or gate), [7622] errors, [7623-7630] per site 0-7.
    public static partial class Fixes
    {
        const BindingFlags kPeNested = BindingFlags.Public | BindingFlags.NonPublic;
        static readonly MethodInfo sPeReward = typeof(PlayInSandJig.PlayInSand).GetMethod("GetRandomReward", kInstAll);
        static readonly FieldInfo sPeSandbox = typeof(PlayInSandJig.PlayInSand).GetField("Sandbox", kInstAll);
        static readonly Type sPeDine = typeof(ResortBuffetTable).GetNestedType("DineHere", kPeNested);
        static readonly MethodInfo sPeAdoptEnd = typeof(SocialWorkerAdoptionSituation.InstantiateNewKid).GetMethod("OnDriveAwayRouteOrFail", kInstAll);
        static readonly MethodInfo sPeIsAdult = typeof(SocialWorkerSituation).GetMethod("IsAdultSimOnLot", kInstAll, null, new Type[] { typeof(GameObject) }, null);
        static readonly FieldInfo sPeAdoptResult = typeof(SocialWorkerAdoptionSituation).GetField("mAdoptResult", kInstAll);
        static readonly FieldInfo sPeUnused = typeof(MailboxWall).GetField("mUnusedDoors", kInstAll);
        static readonly FieldInfo sPeAssigned = typeof(MailboxWall).GetField("mAssignedDoors", kInstAll);
        static readonly FieldInfo sPeJigs = typeof(GhostHunter.GhostHunterJob).GetField("mJigs", kInstAll);
        static readonly string[] kPeMoving = { "ActiveSimsMovingToNPCLot", "SomeActiveSimsMovingToActiveLot", "AllActiveSimsMovingToActiveLot", "NPCsMovingToActiveLot" };
        static readonly string[] kPeLots = { "mAvailableRichLots", "mAvailableMiddleLots", "mAvailablePoorLots", "mAvailableUltraPoorLots" };
        static string sPeMissing = "";

        static void ApplyEmptyPickEnd()
        {
            Patch(typeof(NectarMaker.PredictComboEffectiveness), "Run", Type.EmptyTypes, typeof(EpeNectarHook), "RunHook", "RunOrig");
            if (sPeReward == null || sPeSandbox == null) sPeMissing += "PlayInSand.GetRandomReward/Sandbox ";
            else Patch(typeof(PlayInSandJig.PlayInSand), "GetBuriedObjectOrRandomReward", Type.EmptyTypes, typeof(EpeSandHook), "PickHook", "PickOrig");
            if (sPeDine == null) sPeMissing += "ResortBuffetTable.DineHere ";
            else Patch(sPeDine, "Run", Type.EmptyTypes, typeof(EpeDineHook), "RunHook", "RunOrig");
            if (sPeAdoptEnd == null || sPeIsAdult == null || sPeAdoptResult == null) sPeMissing += "adoption members ";
            else Patch(typeof(SocialWorkerAdoptionSituation.InstantiateNewKid), "OnAdoptionDialogCompletion", new Type[] { typeof(Sim), typeof(float) }, typeof(EpeAdoptHook), "DoneHook", "DoneOrig");
            if (sPeUnused == null || sPeAssigned == null) sPeMissing += "MailboxWall doors ";
            else Patch(typeof(MailboxWall), "MoveIn", new Type[] { typeof(Household), typeof(bool) }, typeof(EpeMailboxHook), "MoveInHook", "MoveInOrig");
            if (sPeJigs == null) sPeMissing += "GhostHunterJob.mJigs ";
            else Patch(typeof(GhostHunter.GhostHunterJob), "GetRandomRoomWithHiddenGhost", Type.EmptyTypes, typeof(EpeGhostHook), "RoomHook", "RoomOrig");
            for (int i = 0; i < kPeMoving.Length; i++)
            {
                Type t = typeof(MovingSituation).GetNestedType(kPeMoving[i], kPeNested);
                if (t == null) { sPeMissing += "MovingSituation." + kPeMoving[i] + " "; continue; }
                if (i == 0) Patch(t, "WaveFinished", new Type[] { typeof(Sim), typeof(float) }, typeof(EpeMoveWaveHook), "WaveHook", "WaveOrig");
                else if (i == 1) Patch(t, "Init", new Type[] { typeof(MovingSituation) }, typeof(EpeMoveSomeHook), "InitHook", "InitOrig");
                else if (i == 2) Patch(t, "Init", new Type[] { typeof(MovingSituation) }, typeof(EpeMoveAllHook), "InitHook", "InitOrig");
                else Patch(t, "Init", new Type[] { typeof(MovingSituation) }, typeof(EpeMoveNpcHook), "InitHook", "InitOrig");
            }
            bool lotsOk = true;
            foreach (string f in kPeLots) if (typeof(FutureDescendantService).GetField(f, kInstAll) == null) lotsOk = false;
            if (!lotsOk) sPeMissing += "FutureDescendantService lot lists";
            else Patch(typeof(FutureDescendantService), "UpdateHouseholdHomeLot", new Type[] { typeof(FutureDescendantService.FutureDescendantHouseholdInfo).MakeByRefType() }, typeof(EpeFutureHook), "UpdateHook", "UpdateOrig");
            sPeMissing = sPeMissing.Trim();
            if (sPeMissing.Length > 0) AppliedLog().Add("emptypickend: not found: " + sPeMissing);
        }

        // Take the site's outcome? (the exception shape was matched by the caller, `empty` is the list re-read now)
        static bool PeTake(int site, bool playerSide, bool empty)
        {
            if (!empty) return false;
            if (!EmptyPick2Core.Acts(ShortcutOn("emptypickend"), ShortcutOn("emptypickendhh"), playerSide)) { PatchCounters()[7621]++; return false; }
            PatchCounters()[7620]++;
            PatchCounters()[7623 + site]++;
            return true;
        }
        static bool PeShape(Exception e, int kind) { return e != null && MissingEntryCore.Matches(kind, e.GetType().Name, e.Message); }
        static bool PePlayer(Sim s) { return s != null && IsPlayerSim(s); }
        static bool PeActiveHh(Household h) { return h != null && h == Household.ActiveHousehold; }

        // Is the list the site picked from empty now? Methods of their own: a try inside a hook's catch would make its `throw;` raise
        // ExecutionEngineException (docs/5600).
        static bool PeNoFruit(InteractionInstance me)
        {
            try { NectarMaker t = me == null ? null : me.Target as NectarMaker; return t != null && t.Inventory.FindAll<Ingredient>(false).Count == 0; }
            catch (Exception) { PatchCounters()[7622]++; return false; }
        }
        static bool PeNoSand(InteractionInstance me)
        {
            try { GameObject sb = sPeSandbox.GetValue(me) as GameObject; return sb != null && sb.Inventory.FindAll<GameObject>(true).Count == 0; }
            catch (Exception) { PatchCounters()[7622]++; return false; }
        }
        static bool PeNoFood(InteractionInstance me)
        {
            try
            {
                ResortBuffetTable t = me == null ? null : me.Target as ResortBuffetTable;
                return t != null && t.GetContainedObjectList<ServingContainerGroup>(ResortBuffetTable.kFoodSlots).Count == 0;
            }
            catch (Exception) { PatchCounters()[7622]++; return false; }
        }
        static bool PeNoDoor(object wall)
        {
            try
            {
                System.Collections.ICollection unused = sPeUnused.GetValue(wall) as System.Collections.ICollection;
                PairedListDictionary<ulong, MailboxDoor> assigned = sPeAssigned.GetValue(wall) as PairedListDictionary<ulong, MailboxDoor>;  // EA's class has no plain ICollection
                return unused != null && assigned != null && unused.Count == 0 && assigned.Count == 0;
            }
            catch (Exception) { PatchCounters()[7622]++; return false; }
        }
        static bool PeNoJig(GhostHunter.GhostHunterJob me, out bool player)
        {
            player = true;
            try
            {
                PairedListDictionary<int, List<IGameObject>> jigs = sPeJigs.GetValue(me) as PairedListDictionary<int, List<IGameObject>>;  // EA's class has no plain ICollection
                SimDescription owner = me != null && me.Occupation != null ? me.Occupation.OwnerDescription : null;
                player = owner == null || PePlayer(owner.CreatedSim) || owner.Household == Household.ActiveHousehold;
                return jigs != null && jigs.Count == 0;
            }
            catch (Exception) { PatchCounters()[7622]++; return false; }
        }
        // The lots of EA's four lists; null after an error.
        static List<Lot> PeLots(object service)
        {
            try
            {
                List<Lot> all = new List<Lot>();
                foreach (string f in kPeLots)
                {
                    List<Lot> l = typeof(FutureDescendantService).GetField(f, kInstAll).GetValue(service) as List<Lot>;
                    if (l != null) all.AddRange(l);
                }
                return all;
            }
            catch (Exception) { PatchCounters()[7622]++; return null; }
        }
        // No lot to visit: the lot EA took from its lists; else null.
        static Lot PeTakenLot(object service, List<Lot> before)
        {
            try
            {
                List<Lot> visit = LotManager.GetCommercialLots(new List<CommercialLotSubType>(new CommercialLotSubType[] {
                    CommercialLotSubType.kEP11_CommunityLivingCenter, CommercialLotSubType.kEP11_RecreationPark, CommercialLotSubType.kEP11_Cafeteria }));
                List<Lot> now = before == null || (visit != null && visit.Count > 0) ? null : PeLots(service);
                if (now != null) foreach (Lot b in before) if (!now.Contains(b)) return b;
            }
            catch (Exception) { PatchCounters()[7622]++; }
            return null;
        }

        public class EpeNectarHook
        {
            public bool RunHook()
            {
                try { return RunOrig(); }
                catch (Exception e)
                {
                    InteractionInstance me = (object)this as InteractionInstance;
                    if (!PeShape(e, MissingEntryCore.kListIndexZero) || !PeTake(0, me != null && PePlayer(me.InstanceActor as Sim), PeNoFruit(me))) throw;
                    return false;
                }
            }
            public bool RunOrig() { return false; } // receives NectarMaker.PredictComboEffectiveness.Run
        }

        public class EpeSandHook
        {
            public GameObject PickHook()
            {
                try { return PickOrig(); }
                catch (Exception e)
                {
                    InteractionInstance me = (object)this as InteractionInstance;
                    if (!PeShape(e, EmptyPick2Core.kEmpty) || !PeTake(1, me != null && PePlayer(me.InstanceActor as Sim), PeNoSand(me))) throw;
                    return sPeReward.Invoke(me, null) as GameObject;  // EA's fallback right after the pick: a random reward
                }
            }
            public GameObject PickOrig() { return null; } // receives PlayInSandJig.PlayInSand.GetBuriedObjectOrRandomReward
        }

        public class EpeDineHook
        {
            public bool RunHook()
            {
                try { return RunOrig(); }
                catch (Exception e)
                {
                    InteractionInstance me = (object)this as InteractionInstance;
                    if (!PeShape(e, EmptyPick2Core.kEmpty) || !PeTake(2, me != null && PePlayer(me.InstanceActor as Sim), PeNoFood(me))) throw;
                    return false;
                }
            }
            public bool RunOrig() { return false; } // receives ResortBuffetTable.DineHere.Run
        }

        delegate bool PeAdultFn(GameObject o);

        // The drive away and its callback are those of EA's "no child picked" branch in the same method (the situation ends there).
        static void PeAdoptLeave(SocialWorkerAdoptionSituation.InstantiateNewKid me, Sim worker)
        {
            Callback end = (Callback)Bind(typeof(Callback), me, sPeAdoptEnd);
            StyledNotification.Show(new StyledNotification.Format(Localization.LocalizeString("Gameplay/Services/SocialWorkerAdoptionSituation/RouteToLot:NoAdultOnLot"),
                ObjectGuid.InvalidObjectGuid, worker.ObjectId, StyledNotification.NotificationStyle.kGameMessageNegative));
            me.ForceSituationSpecificInteraction(me.Lot, worker, new DriveAwayInServiceCar.Definition(me.Parent.SocialWorkerCar), null, end, end);
        }

        public class EpeAdoptHook
        {
            public void DoneHook(Sim actor, float x)
            {
                bool fail = false;
                try
                {
                    SocialWorkerAdoptionSituation.InstantiateNewKid me = (object)this as SocialWorkerAdoptionSituation.InstantiateNewKid;
                    SocialWorkerAdoptionSituation parent = me == null ? null : me.Parent;
                    if (parent != null && !((AdoptReturnStructure)sPeAdoptResult.GetValue(parent)).mCancelled && me.Lot != null)
                    {
                        bool none = true;
                        foreach (Sim s in me.Lot.GetObjects<Sim>())
                            if (((PeAdultFn)Bind(typeof(PeAdultFn), parent, sPeIsAdult))(s)) { none = false; break; }  // not Invoke: that throws once another fix hooks this method
                        fail = none && PeTake(3, true, true);  // always the household's adoption
                    }
                }
                catch (Exception) { PatchCounters()[7622]++; fail = false; }
                if (fail) { PeAdoptLeave((object)this as SocialWorkerAdoptionSituation.InstantiateNewKid, actor); return; }
                DoneOrig(actor, x);
            }
            public void DoneOrig(Sim actor, float x) { } // receives SocialWorkerAdoptionSituation.InstantiateNewKid.OnAdoptionDialogCompletion
        }

        public class EpeMailboxHook
        {
            public void MoveInHook(Household household, bool isVirtual)
            {
                try { MoveInOrig(household, isVirtual); }
                catch (Exception e)
                {
                    if (!PeShape(e, EmptyPick2Core.kEmpty) || !PeTake(4, PeActiveHh(household), PeNoDoor(this))) throw;
                }
            }
            public void MoveInOrig(Household household, bool isVirtual) { } // receives MailboxWall.MoveIn
        }

        public class EpeGhostHook
        {
            public int RoomHook()
            {
                try { return RoomOrig(); }
                catch (Exception e)
                {
                    bool player, empty = PeNoJig((object)this as GhostHunter.GhostHunterJob, out player);
                    if (!PeShape(e, EmptyPick2Core.kEmpty) || !PeTake(5, player, empty)) throw;
                    return 36863;  // the method's own "no room" return
                }
            }
            public int RoomOrig() { return 0; } // receives GhostHunter.GhostHunterJob.GetRandomRoomWithHiddenGhost
        }

        // site 6: the four MovingSituation child callers share this catch
        static bool PeMoveEnd(Exception e, MovingSituation parent, bool household)
        {
            bool empty = false;
            try { empty = parent != null && (parent.MovingSims == null || parent.MovingSims.Count == 0); }
            catch (Exception) { PatchCounters()[7622]++; }
            if (!PeShape(e, EmptyPick2Core.kEmpty) || !PeTake(6, household, empty)) return false;
            if (!parent.SituationExited) parent.Exit();  // EA's OnParticipantDeleted: no mover left -> Exit
            return true;
        }
        static MovingSituation PeMoveParent(object child)
        {
            try { FieldInfo f = child.GetType().GetField("Parent", kInstAll | BindingFlags.FlattenHierarchy); return f == null ? null : f.GetValue(child) as MovingSituation; }
            catch (Exception) { PatchCounters()[7622]++; return null; }
        }

        public class EpeMoveWaveHook
        {
            public void WaveHook(Sim s, float x)
            {
                try { WaveOrig(s, x); }
                catch (Exception e) { if (!PeMoveEnd(e, PeMoveParent(this), true)) throw; }
            }
            public void WaveOrig(Sim s, float x) { } // receives MovingSituation.ActiveSimsMovingToNPCLot.WaveFinished
        }
        public class EpeMoveSomeHook
        {
            public void InitHook(MovingSituation parent)
            {
                try { InitOrig(parent); }
                catch (Exception e) { if (!PeMoveEnd(e, parent, true)) throw; }
            }
            public void InitOrig(MovingSituation parent) { } // receives MovingSituation.SomeActiveSimsMovingToActiveLot.Init
        }
        public class EpeMoveAllHook
        {
            public void InitHook(MovingSituation parent)
            {
                try { InitOrig(parent); }
                catch (Exception e) { if (!PeMoveEnd(e, parent, true)) throw; }
            }
            public void InitOrig(MovingSituation parent) { } // receives MovingSituation.AllActiveSimsMovingToActiveLot.Init
        }
        public class EpeMoveNpcHook
        {
            public void InitHook(MovingSituation parent)
            {
                try { InitOrig(parent); }
                catch (Exception e) { if (!PeMoveEnd(e, parent, false)) throw; }
            }
            public void InitOrig(MovingSituation parent) { } // receives MovingSituation.NPCsMovingToActiveLot.Init
        }

        public class EpeFutureHook
        {
            public bool UpdateHook(ref FutureDescendantService.FutureDescendantHouseholdInfo household)
            {
                List<Lot> before = PeLots(this);
                try { return UpdateOrig(ref household); }
                catch (Exception e)
                {
                    Lot lot = PeTakenLot(this, before);
                    Household dh = household == null ? null : household.DescendantHousehold;
                    if (!PeShape(e, EmptyPick2Core.kEmpty) || lot == null || !PeTake(7, PeActiveHh(dh), true)) throw;
                    if (dh == null) return false;
                    Lot old = dh.LotHome;
                    lot.MoveIn(dh);
                    if (old != null && old != lot && old.Household == dh)
                    {
                        // EA's MoveIn leaves the old house in their name. As descleaveoldhome (docs/8401) does it; its hook on this
                        // method is never told when it lies inside of this one, and finds nothing to do when it lies outside.
                        old.MoveOut(dh);
                        dh.SetLot(lot);
                        dh.UpdateSharedInventories(lot, false);
                    }
                    foreach (SimDescription d in dh.AllSimDescriptions)
                    {
                        d.SendSimHome();
                        MiniSimDescription mini = d.GetMiniSimDescription();
                        if (mini != null) mini.LotHomeId = lot.LotId;
                    }
                    return true;
                }
            }
            public bool UpdateOrig(ref FutureDescendantService.FutureDescendantHouseholdInfo household) { return false; } // receives FutureDescendantService.UpdateHouseholdHomeLot
        }
    }
}
