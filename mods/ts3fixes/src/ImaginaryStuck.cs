using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Imaginary friends that get stuck or lost (docs/7302). Five switches, all ON by default. No tuning value changes, no player order is
    // blocked. [verified, decompiled] each.
    //   imfrrealwait   [62040-62042] Turn Real: owner and friend wait for each other. The friend goes on only at one animation event of the
    //     owner; if it does not come, both stand frozen for good and saving stays off. After 60 sim-minutes (EA's own limit for partner waits)
    //     the friend goes on. A friend whose part never got into the queue is taken as cancelled.
    //   imfrdollkeep   [62043-62045] the friend carries the doll. When that doll is gone, turning back throws every night. A new doll is made
    //     with the same looks, name and owner. A doll that finds no place is posted to the owner's mailbox instead of destroyed.
    //   imfrlivefail   [62046-62048] when coming alive fails, the unseen friend stays on the lot and the doll never tries again. He leaves.
    //   imfrdollout    [62049-62051] switching households or moving puts the doll of a living friend into the owner's inventory. The friend then
    //     waits, unseen, until the player finds the doll. The doll is put down again beside the owner, or
    //     elsewhere on his home lot when his room is full. A doll that the player pocketed stays.
    //   cleanupbase    [62052-62054] three interactions here skip the game's own clean-up, so a cut one can leave the doll or mailbox "in use" or
    //     the friend running for good. It runs once after EA's part.
    // 62055-62059 spare. Counters: would / fixed / errors.
    public static partial class Fixes
    {
        const int kImsReal = 62040, kImsKeep = 62043, kImsFail = 62046, kImsOut = 62049, kImsBase = 62052;
        const float kImsWait = 60f;                    // sim-minutes, as Sim.WaitForSynchronizationLevelWithSim's callers use
        const int kImsLive = 2;                        // ImaginaryDoll.OwnershipState.Live
        const int kImsMark = -1222;                    // "the game took this doll from a living friend", in a counter EA reads only before the first time
        const BindingFlags kImsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void ImsVoidFn();
        delegate void ImsStateFn(int state);
        static readonly Type sImsTurnLive = typeof(ImaginaryDoll).GetNestedType("TurnLive", kImsAll), sImsMail = typeof(RockGemMetalBase).GetNestedType("MailImaginaryFriendRgm", kImsAll);
        static readonly FieldInfo sImsLinked = typeof(OccultImaginaryFriend.OfferToTurnReal).GetField("mLinkedInteraction", kImsAll);
        static readonly FieldInfo sImsDollId = typeof(OccultImaginaryFriend).GetField("mDollId", kImsAll), sImsTurnDoll = typeof(OccultImaginaryFriend.TurnIntoDoll).GetField("mDoll", kImsAll);
        static readonly FieldInfo sImsOwner = ImsDoll("mOwner"), sImsState = ImsDoll("mOwnershipState"), sImsLiveId = ImsDoll("mLiveStateSimDescId"), sImsPattern = ImsDoll("mPattern"), sImsGirl = ImsDoll("mIsFemale"),
            sImsGirlSet = ImsDoll("mGenderSet"), sImsLived = ImsDoll("mHasSuccessfullyTurnedLiveBefore"), sImsBond = ImsDoll("mRelationship"), sImsNeed = ImsDoll("kRelationshipThresholdToTurnLive"),
            sImsDays = ImsDoll("mDaysSinceRemindingPlayerToLetDollTurnLive");
        static readonly MethodInfo sImsEstablish = typeof(ImaginaryDoll).GetMethod("EstablishState", kImsAll);

        static FieldInfo ImsDoll(string name) { return typeof(ImaginaryDoll).GetField(name, kImsAll); }

        // Is the switch on? Off counts "would". The caller counts "fixed" (ImsDid) only once the state has really changed.
        static bool ImsAct(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }
        static void ImsDid(int would) { PatchCounters()[would + 1]++; }

        // Pure: 0 wait, 1 the friend's part is lost: cancelled, 2 the event did not come: go on. handed = the owner has given the potion.
        internal static int ImsRealStep(OccultImaginaryFriend.AcceptOfferToTurnReal.Status st, bool queued, bool handed, float minutes)
        {
            if (st == OccultImaginaryFriend.AcceptOfferToTurnReal.Status.NotStarted && !queued) return 1;
            return st == OccultImaginaryFriend.AcceptOfferToTurnReal.Status.Started && handed && minutes >= kImsWait ? 2 : 0;
        }

        // Pure: rows of ImsRealStep for the check.
        internal static bool ImsRealRows()
        {
            return ImsRealStep(OccultImaginaryFriend.AcceptOfferToTurnReal.Status.NotStarted, false, false, 0f) == 1 && ImsRealStep(OccultImaginaryFriend.AcceptOfferToTurnReal.Status.NotStarted, true, false, 500f) == 0
                && ImsRealStep(OccultImaginaryFriend.AcceptOfferToTurnReal.Status.Started, true, true, 59f) == 0 && ImsRealStep(OccultImaginaryFriend.AcceptOfferToTurnReal.Status.Started, true, true, 60f) == 2
                && ImsRealStep(OccultImaginaryFriend.AcceptOfferToTurnReal.Status.Started, true, false, 60f) == 0 && ImsRealStep(OccultImaginaryFriend.AcceptOfferToTurnReal.Status.Done, false, true, 90f) == 0;
        }

        // Pure: put the doll down again?
        internal static bool ImsPutOut(bool live, bool marked, bool ownerHome, bool awake, bool inOwnersPocket) { return live && marked && ownerHome && awake && inOwnersPocket; }

        static void ApplyImaginaryStuck()
        {
            if (ShortcutOn("imfrrealwait"))
            {
                if (sImsLinked == null) AppliedLog().Add("imfrrealwait: not found: OfferToTurnReal.mLinkedInteraction");
                else Patch(typeof(OccultImaginaryFriend.OfferToTurnReal), "Run", Type.EmptyTypes, typeof(ImsRealHook), "RunHook", "RunOrig");
            }
            bool doll = sImsOwner != null && sImsState != null && sImsLiveId != null && sImsPattern != null && sImsGirl != null && sImsGirlSet != null && sImsLived != null && sImsBond != null && sImsNeed != null
                && sImsDays != null && sImsEstablish != null && sImsDollId != null && sImsTurnDoll != null;
            if (!doll) AppliedLog().Add("imfrdollkeep, imfrdollout: ImaginaryDoll members not found");
            if (doll && ShortcutOn("imfrdollkeep"))
            {
                Patch(typeof(OccultImaginaryFriend), "RetrieveDoll", new Type[] { typeof(bool) }, typeof(ImsRetrieveHook), "RetrieveHook", "RetrieveOrig");
                Patch(typeof(OccultImaginaryFriend.TurnIntoDoll), "MoveDollToValidPosition", Type.EmptyTypes, typeof(ImsMoveHook), "MoveHook", "MoveOrig");
            }
            if (ShortcutOn("imfrlivefail"))
            {
                if (sImsTurnLive == null) AppliedLog().Add("imfrlivefail: not found: ImaginaryDoll.TurnLive");
                else Patch(sImsTurnLive, "Run", Type.EmptyTypes, typeof(ImsLiveHook), "RunHook", "RunOrig");
            }
            if (doll && ShortcutOn("imfrdollout"))
            {
                Patch(typeof(ImaginaryDoll), "OnOwnerBecameUnselectable", Type.EmptyTypes, typeof(ImsAwayHook), "AwayHook", "AwayOrig");
                Patch(typeof(OccultImaginaryFriend), "ForceHouseholdImaginaryFriendsBackToInventory", new Type[] { typeof(Household) }, typeof(ImsForceHook), "ForceHook", "ForceOrig");
                Patch(typeof(ImaginaryDoll), "MakeLive", new Type[] { typeof(bool) }, typeof(ImsMakeHook), "MakeHook", "MakeOrig");
            }
            if (ShortcutOn("cleanupbase"))
            {
                if (sImsTurnLive == null || sImsMail == null) AppliedLog().Add("cleanupbase: TurnLive or MailImaginaryFriendRgm not found");
                else
                {
                    Patch(sImsTurnLive, "Cleanup", Type.EmptyTypes, typeof(ImsCleanLiveHook), "CleanHook", "CleanOrig");
                    Patch(typeof(OccultImaginaryFriend.AcceptOfferToTurnReal), "Cleanup", Type.EmptyTypes, typeof(ImsCleanRealHook), "CleanHook", "CleanOrig");
                    Patch(sImsMail, "Cleanup", Type.EmptyTypes, typeof(ImsCleanMailHook), "CleanHook", "CleanOrig");
                }
            }
        }

        // ---- imfrrealwait ----
        // One Turn Real, looked at every sim-minute while the owner's part runs. Also used by the forced repro.
        public sealed class ImsWatch
        {
            readonly OccultImaginaryFriend.OfferToTurnReal mOffer;
            public float Minutes;
            bool mSaid;

            public ImsWatch(OccultImaginaryFriend.OfferToTurnReal offer) { mOffer = offer; }

            public void Tick()
            {
                try
                {
                    OccultImaginaryFriend.AcceptOfferToTurnReal part = (OccultImaginaryFriend.AcceptOfferToTurnReal)sImsLinked.GetValue(mOffer);
                    if (part == null) return;
                    bool queued = false, handed = mOffer.mCurrentStateMachine != null;
                    foreach (InteractionInstance i in part.InstanceActor.InteractionQueue.InteractionList) if (i == part) { queued = true; break; }
                    if (handed && part.CurrentStatus == OccultImaginaryFriend.AcceptOfferToTurnReal.Status.Started) Minutes += 1f;
                    int step = ImsRealStep(part.CurrentStatus, queued, handed, Minutes);
                    if (step == 0 || mSaid) return;
                    mSaid = true;
                    if (!ImsAct("imfrrealwait", kImsReal)) return;
                    part.CurrentStatus = step == 1 ? OccultImaginaryFriend.AcceptOfferToTurnReal.Status.Cancelled : OccultImaginaryFriend.AcceptOfferToTurnReal.Status.CanTransform;
                    ImsDid(kImsReal);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kImsReal + 2]++; }
            }
        }

        public class ImsRealHook
        {
            public bool RunHook()
            {
                OccultImaginaryFriend.OfferToTurnReal i = (OccultImaginaryFriend.OfferToTurnReal)(object)this;
                AlarmHandle h = i.Actor.AddAlarmRepeating(1f, TimeUnit.Minutes, new ImsWatch(i).Tick, "Imaginary friend: Turn Real watch", AlarmType.NeverPersisted);
                try { return RunOrig(); }
                finally { i.Actor.RemoveAlarm(h); }
            }
            public bool RunOrig() { return false; }
        }

        // ---- imfrdollkeep ----
        // A new doll for a living friend whose doll is gone, in his inventory as EA has it.
        static void ImsNewDoll(OccultImaginaryFriend occult, Sim friend, SimDescription owner)
        {
            ImaginaryDoll d = GlobalFunctions.CreateObjectOutOfWorld("imaginaryFriendDoll", ProductVersion.EP4) as ImaginaryDoll;
            if (d == null) return;
            d.SetOpacity(1f, 0f);
            sImsOwner.SetValue(d, owner);
            sImsLiveId.SetValue(d, friend.SimDescription.SimDescriptionId);
            sImsPattern.SetValue(d, occult.Pattern);
            d.SetMaterial(occult.Pattern.ToString());
            sImsGirl.SetValue(d, friend.SimDescription.IsFemale);
            sImsGirlSet.SetValue(d, true);
            sImsLived.SetValue(d, true);
            sImsBond.SetValue(d, (float)sImsNeed.GetValue(null));  // he had at least this much to come alive
            d.NameComponent.Enabled = true;
            d.NameComponent.SetName(friend.SimDescription.FirstName);
            d.NameComponent.Enabled = false;
            d.SetOwnerLot(owner.LotHome);
            friend.Inventory.ForceAdd(d);
            occult.UpdateDollGuid(d.ObjectId);
            ImsSetState(d, kImsLive);
        }

        static void ImsSetState(ImaginaryDoll d, int state)
        {
            sImsState.SetValue(d, Enum.ToObject(sImsState.FieldType, state));
            sImsEstablish.Invoke(d, new object[] { sImsState.GetValue(d) });
        }

        static Sim ImsFriend(OccultImaginaryFriend occult)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                OccultImaginaryFriend o;
                if (OccultImaginaryFriend.TryGetOccultFromSim(s, out o) && o == occult) return s;
            }
            return null;
        }

        public class ImsRetrieveHook
        {
            public IImaginaryDoll RetrieveHook(bool ownerWantsToBeLeftAlone)
            {
                OccultImaginaryFriend o = (OccultImaginaryFriend)(object)this;
                if (Simulator.GetProxy((ObjectGuid)sImsDollId.GetValue(o)) != null || !ImsAct("imfrdollkeep", kImsKeep)) return RetrieveOrig(ownerWantsToBeLeftAlone);
                try
                {
                    Sim friend = ImsFriend(o);
                    SimDescription owner = SimDescription.Find(o.OwnerSimDescriptionId);
                    if (friend != null && owner != null) ImsNewDoll(o, friend, owner);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kImsKeep + 2]++; }
                // No owner or no new doll: EA's "no doll" answer, the friend leaves.
                if (Simulator.GetProxy((ObjectGuid)sImsDollId.GetValue(o)) == null) return null;
                ImsDid(kImsKeep);
                return RetrieveOrig(ownerWantsToBeLeftAlone);
            }
            public IImaginaryDoll RetrieveOrig(bool ownerWantsToBeLeftAlone) { return null; }
        }

        // Would EA destroy the doll: away from home, no owner to hand it to and no room at the mailbox?
        static bool ImsNoPlace(IImaginaryDoll d, SimDescription owner)
        {
            if (owner == null || d.LotCurrent == owner.LotHome || (owner.CreatedSim != null && owner.CreatedSim.Inventory != null && owner.CreatedSim.Inventory.CanAdd(d))) return false;
            Mailbox m = owner.LotHome != null ? owner.LotHome.FindMailbox() : null;
            if (m == null) return true;
            Vector3 pos = m.Position, fwd = m.ForwardVector;
            return !GlobalFunctions.FindGoodLocationNearby(d, ref pos, ref fwd);
        }

        // Into the mailbox, else to somebody of the owner's household.
        static bool ImsPost(IImaginaryDoll d, SimDescription owner)
        {
            Mailbox m = owner.LotHome != null ? owner.LotHome.FindMailbox() : null;
            if (m != null && m.AddMail(d, true)) return true;
            if (owner.Household != null)
                foreach (Sim s in owner.Household.Sims) if (s != null && s.Inventory != null && s.Inventory.TryToAdd(d)) return true;
            return false;
        }

        public class ImsMoveHook
        {
            public void MoveHook()
            {
                IImaginaryDoll d = (IImaginaryDoll)sImsTurnDoll.GetValue(this);
                SimDescription owner = SimDescription.Find(d.GetOwnerSimDescriptionId());
                if (ImsNoPlace(d, owner) && ImsAct("imfrdollkeep", kImsKeep) && ImsPost(d, owner)) { ImsDid(kImsKeep); return; }
                MoveOrig();
            }
            public void MoveOrig() { }
        }

        // ---- imfrlivefail ----
        // After Turn Live has failed, or from the forced repro. True = he is being removed. The game removes a destroyed object at its next
        // script tick (docs/51 V-631-10), so "fixed" is counted by a task that sees him gone; still there = an error.
        public static bool ImsDropUnseen(Sim friend)
        {
            if (friend == null || friend.HasBeenDestroyed || IsPlayerSim(friend) || !friend.SimDescription.IsImaginaryFriend || !ImsAct("imfrlivefail", kImsFail)) return false;
            friend.Destroy();
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                for (int i = 0; i < 10 && !friend.HasBeenDestroyed; i++) Simulator.Sleep(1u);
                if (friend.HasBeenDestroyed) ImsDid(kImsFail); else PatchCounters()[kImsFail + 2]++;
            }));
            return true;
        }

        public class ImsLiveHook
        {
            public bool RunHook()
            {
                bool ok = RunOrig();
                if (!ok && ImsDropUnseen(((InteractionInstance)(object)this).InstanceActor)) Simulator.Sleep(uint.MaxValue);  // as EA's cancel branch
                return ok;
            }
            public bool RunOrig() { return false; }
        }

        // ---- imfrdollout ----
        static bool ImsWithFriend(ImaginaryDoll d)
        {
            Sim friend = d.GetLiveFormSim();
            return friend != null && d.ItemComp != null && d.ItemComp.InventoryParent != null && d.ItemComp.InventoryParent.Owner == friend;
        }

        static void ImsTaken(ImaginaryDoll d) { sImsDays.SetValue(d, kImsMark); }

        public class ImsAwayHook
        {
            public void AwayHook()
            {
                ImaginaryDoll d = (ImaginaryDoll)(object)this;
                bool with = ImsWithFriend(d);
                AwayOrig();
                if (with) ImsTaken(d);
            }
            public void AwayOrig() { }
        }

        public class ImsForceHook
        {
            public static void ForceHook(Household household)
            {
                foreach (ImaginaryDoll d in Sims3.Gameplay.Queries.GetObjects<ImaginaryDoll>())
                {
                    SimDescription owner = SimDescription.Find(d.GetOwnerSimDescriptionId());
                    if (owner != null && owner.Household == household && ImsWithFriend(d)) ImsTaken(d);
                }
                ForceOrig(household);
            }
            public static void ForceOrig(Household household) { }
        }

        // A free spot in the owner's room, else anywhere on his home lot where he may go (Turn Live needs the doll on that lot).
        static bool ImsRoomFor(ImaginaryDoll d, Sim owner, out Vector3 pos, out Vector3 fwd)
        {
            World.FindGoodLocationParams p = new World.FindGoodLocationParams(owner.Position, FindGoodLocationBooleans.Routable);
            p.RequiredRoomID = owner.RoomId;
            if (GlobalFunctions.FindGoodLocation(d, p, out pos, out fwd)) return true;
            p = new World.FindGoodLocationParams(owner.Position);  // the form EA's Inventory.ForceAdd uses beside a Sim
            if (!GlobalFunctions.FindGoodLocation(d, p, out pos, out fwd)) return false;
            LotLocation at = default(LotLocation);
            ulong lot = World.GetLotLocation(pos, ref at);
            return lot == owner.LotHome.LotId && owner.IsAllowedInRoom(lot, at.mRoom);
        }

        static void ImsPutDown(ImaginaryDoll d)
        {
            try
            {
                SimDescription desc = (SimDescription)sImsOwner.GetValue(d);
                Sim owner = desc != null ? desc.CreatedSim : null;
                if (owner == null || (int)sImsDays.GetValue(d) != kImsMark) return;
                bool pocket = d.ItemComp != null && d.ItemComp.InventoryParent != null && d.ItemComp.InventoryParent.Owner == owner;
                if (!pocket) { sImsDays.SetValue(d, int.MaxValue); return; }  // the player has moved it since
                if (!ImsPutOut(Convert.ToInt32(sImsState.GetValue(d)) == kImsLive, true, owner.IsAtHome, !owner.IsSleeping, pocket) || d.IsSuspended || d.IsNeglected) return;
                if (!ImsAct("imfrdollout", kImsOut)) { sImsDays.SetValue(d, int.MaxValue); return; }
                owner.Inventory.RemoveByForce(d);  // the search wants the doll out of the inventory
                Vector3 pos, fwd;
                if (!ImsRoomFor(d, owner, out pos, out fwd))
                {
                    owner.Inventory.ForceAdd(d);  // the mark stays: the next try to come alive looks again
                    return;
                }
                d.SetPosition(pos);
                d.SetForward(fwd);
                d.AddToWorld();
                sImsDays.SetValue(d, int.MaxValue);
                ImsDid(kImsOut);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kImsOut + 2]++; }
        }

        public class ImsMakeHook
        {
            public void MakeHook(bool ignoreNeglectedStatus)
            {
                ImsPutDown((ImaginaryDoll)(object)this);
                MakeOrig(ignoreNeglectedStatus);
            }
            public void MakeOrig(bool ignoreNeglectedStatus) { }
        }

        // ---- cleanupbase ----
        // The Cleanup of the class above EA's own; it does nothing twice.
        static void ImsBaseCleanup(object i, Type own)
        {
            if (!ImsAct("cleanupbase", kImsBase)) return;
            try { ((ImsVoidFn)Bind(typeof(ImsVoidFn), i, own.BaseType.GetMethod("Cleanup", Type.EmptyTypes)))(); ImsDid(kImsBase); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kImsBase + 2]++; }
        }

        public class ImsCleanLiveHook
        {
            public void CleanHook() { CleanOrig(); ImsBaseCleanup(this, sImsTurnLive); }
            public void CleanOrig() { }
        }

        public class ImsCleanRealHook
        {
            public void CleanHook() { CleanOrig(); ImsBaseCleanup(this, typeof(OccultImaginaryFriend.AcceptOfferToTurnReal)); }
            public void CleanOrig() { }
        }

        public class ImsCleanMailHook
        {
            public void CleanHook() { CleanOrig(); ImsBaseCleanup(this, sImsMail); }
            public void CleanOrig() { }
        }
    }
}
