using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Four switches of docs/12666, all ON by default (EA bugs). No tuning change, nothing new in a save.
    //
    // sitterchat: Babysitter.AttendToNeedsOfSim breaks off the sitter's work for a chat with any lonely child. The game has no chat with babies and toddlers (its
    // own age test refuses it), so the work is lost for nothing at every check and the children further down the list are never looked at. Here a baby or toddler
    // is passed over in that method, in which this chat is all there is for them. The sitter's own choice of actions goes on caring for them. The butler (docs/2493) and
    // Bonehilda use the same method; the two hooks chain in any order. simler90's core mod has the same rule already: beside it nothing is left to do here.
    //
    // repostuck: when even the last way to an object fails, the repo man is put next to it and takes it from where he stands. The failed walk has left RouteFailed
    // on him, and RepossessTeleport counts that as a reason to stop, so he takes nothing, reports success and begins again for ever. Here it is no reason to stop
    // in that action, which follows no route any more. If he leaves the same object behind twice in a row for another reason, it goes on EA's own list of failed objects.
    //
    // litterbroken: only the last part of a pet's birth loop takes away the "visibly pregnant" mark. EA's clean-up of a birth broken off before that ends the
    // pregnancy and leaves the mark. Here the mark goes with the pregnancy; pets of an existing save are put right once after a load.
    //
    // alienbabyback: an alien baby that was refused is sent back only when the father has put it down properly. Here EA's own order for that is given also when
    // the put-down fails or can't be ordered. Only for a baby of the alien household.
    public static partial class Fixes
    {
        const int kCbhSitter = 121580;  // called away for the impossible chat (off) / not called away for it (on) / errors
        const int kCbhRepo = 121584;    // object not taken (off) / taken or given up (on) / errors / given up
        const int kCbhLitter = 121589;  // mark left (off) / taken away (on) / errors / of these after a load
        const int kCbhAlien = 121594;   // refused baby left (off) / sent back or its way back made sure (on) / errors

        static readonly Type sCbhTeleport = typeof(RepomanSituation).GetNestedType("RepossessTeleport", BindingFlags.Public | BindingFlags.NonPublic),
            sCbhBirth = typeof(Pregnancy).GetNestedType("InternalHaveBabyHome", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sCbhLitter = typeof(Pregnancy.HaveLitter).GetField("mOffspring", kInstAll),
            sCbhDone = typeof(IopWithCallbacks).GetField("mCallbackOnCompletion", kInstAll), sCbhFail = typeof(IopWithCallbacks).GetField("mCallbackOnFailure", kInstAll);

        static void ApplyCareBirth()
        {
            Patch(typeof(Babysitter), "AttendToNeedsOfSim", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(bool) }, typeof(CbhSitterHook), "AttendHook", "AttendOrig");
            if (sCbhTeleport == null) AppliedLog().Add("repostuck: not found: RepomanSituation.RepossessTeleport");
            else
            {
                Patch(sCbhTeleport, "GetValidExitReasons", Type.EmptyTypes, typeof(CbhRepoHook), "ValidHook", "ValidOrig");
                Patch(typeof(RepomanSituation.RepoTeleport), "CheckIfMoreRepossessionNeeded", new Type[] { typeof(Sim), typeof(float) }, typeof(CbhRepoNextHook), "NextHook", "NextOrig");
            }
            if (sCbhLitter == null) AppliedLog().Add("litterbroken: not found: Pregnancy.HaveLitter.mOffspring");
            else
            {
                Patch(typeof(Pregnancy.HaveLitter), "Cleanup", Type.EmptyTypes, typeof(CbhLitterHook), "CleanupHook", "CleanupOrig");
                World.OnWorldLoadFinishedEventHandler -= CbhLoaded;
                World.OnWorldLoadFinishedEventHandler += CbhLoaded;
            }
            if (sCbhBirth == null || sCbhDone == null || sCbhFail == null) AppliedLog().Add("alienbabyback: not found: Pregnancy.InternalHaveBabyHome or the callbacks of IopWithCallbacks");
            else Patch(sCbhBirth, "Cleanup", Type.EmptyTypes, typeof(CbhAlienHook), "CleanupHook", "CleanupOrig");
        }

        // ---- sitterchat

        // EA's condition for the chat. A baby or toddler gets nothing else in this method.
        static bool CbhWantsChat(Sim worker, Sim sim, bool attending, bool cooking)
        {
            return !attending && !cooking && sim.Motives.IsLonely() && (sim.Conversation == null || !sim.Conversation.ContainsSim(worker));
        }

        // True: the little one is passed over. chat: EA's rule calls the sitter away for a baby or toddler here.
        static bool CbhPassOver(Sim worker, Sim sim, bool attending, bool cooking, out bool chat)
        {
            chat = false;
            try
            {
                chat = worker != null && sim != null && sim.IsHuman && sim.SimDescription.ToddlerOrBelow && CbhWantsChat(worker, sim, attending, cooking);
                if (!chat || !ShortcutOn("sitterchat")) return false;
                PatchCounters()[kCbhSitter + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCbhSitter + 2]++; return false; }
        }

        public class CbhSitterHook
        {
            public static bool AttendHook(Sim worker, Sim sim, bool attendingToChild, bool preparingFood)
            {
                bool chat;
                if (CbhPassOver(worker, sim, attendingToChild, preparingFood, out chat)) return false;
                bool called = AttendOrig(worker, sim, attendingToChild, preparingFood);
                if (chat && called) PatchCounters()[kCbhSitter]++;  // not called away when a core mod has the rule already
                return called;
            }
            public static bool AttendOrig(Sim worker, Sim sim, bool attendingToChild, bool preparingFood) { return false; } // receives Babysitter.AttendToNeedsOfSim
        }

        // ---- repostuck

        public class CbhRepoHook
        {
            // Asked once, right before the loop in which the object is taken. The walk is over by then.
            public ExitReason ValidHook()
            {
                ExitReason r = ValidOrig();
                try
                {
                    Sim worker = ((InteractionInstance)(object)this).InstanceActor;
                    bool failed = worker != null && worker.HasExitReason(ExitReason.RouteFailed);
                    PatchCounters()[kCbhRepo + 4]++;
                    if (!ShortcutOn("repostuck")) { if (failed) PatchCounters()[kCbhRepo]++; return r; }
                    if (failed) PatchCounters()[kCbhRepo + 1]++;
                    return r & ~ExitReason.RouteFailed;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCbhRepo + 2]++; return r; }
            }
            public ExitReason ValidOrig() { return ExitReason.None; } // receives RepomanSituation.RepossessTeleport.GetValidExitReasons
        }

        static ObjectGuid sCbhLeft = ObjectGuid.InvalidObjectGuid;  // the object the last try left behind

        static void CbhLeft(RepomanSituation.RepoTeleport st)
        {
            GameObject o = st.mObjectToRepossess;
            RepomanSituation parent = st.Parent;
            if (o == null || o.HasBeenDestroyed || !o.InWorld || parent == null) { sCbhLeft = ObjectGuid.InvalidObjectGuid; return; }
            bool again = sCbhLeft == o.ObjectId;
            sCbhLeft = o.ObjectId;
            if (!again || parent.FailedRepossessions == null || parent.FailedRepossessions.Contains(o)) return;
            parent.FailedRepossessions.Add(o);
            sCbhLeft = ObjectGuid.InvalidObjectGuid;
            PatchCounters()[kCbhRepo + 1]++;
            PatchCounters()[kCbhRepo + 3]++;
        }

        public class CbhRepoNextHook
        {
            public void NextHook(Sim actor, float x)
            {
                try { if (ShortcutOn("repostuck")) CbhLeft((RepomanSituation.RepoTeleport)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCbhRepo + 2]++; }
                NextOrig(actor, x);
            }
            public void NextOrig(Sim actor, float x) { } // receives RepomanSituation.RepoTeleport.CheckIfMoreRepossessionNeeded
        }

        // ---- litterbroken

        // True: the mark was there without a pregnancy.
        static bool CbhMark(SimDescription d, bool load)
        {
            if (d == null || !d.IsPet || !d.IsVisuallyPregnant || d.Pregnancy != null) return false;
            if (!ShortcutOn("litterbroken")) { PatchCounters()[kCbhLitter]++; return true; }
            d.SetPetPregnant(false);
            PatchCounters()[kCbhLitter + 1]++;
            if (load) PatchCounters()[kCbhLitter + 3]++;
            return true;
        }

        static void CbhLoaded(object sender, EventArgs e)
        {
            try
            {
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null || h.AllSimDescriptions == null) continue;
                    foreach (SimDescription d in h.AllSimDescriptions) CbhMark(d, true);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCbhLitter + 2]++; }
        }

        public class CbhLitterHook
        {
            public void CleanupHook()
            {
                CleanupOrig();
                try
                {
                    Sim mother = ((InteractionInstance)(object)this).InstanceActor;
                    if (sCbhLitter.GetValue(this) != null && mother != null && !mother.HasBeenDestroyed) CbhMark(mother.SimDescription, false);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCbhLitter + 2]++; }
            }
            public void CleanupOrig() { } // receives Pregnancy.HaveLitter.Cleanup
        }

        // ---- alienbabyback

        // EA has just ordered the put-down, or tried to.
        static void CbhReturn(Sim father, Sim baby)
        {
            if (father == null || baby == null || baby.HasBeenDestroyed || !father.IsMale || Household.AlienHousehold == null || baby.Household != Household.AlienHousehold || father.Household == baby.Household) return;
            InteractionInstance put = null;
            foreach (InteractionInstance i in father.InteractionQueue.InteractionList)
                if (i != null && i.Target == baby && i.InteractionDefinition == PutDownChild.Singleton && i.InteractionObjectPair is IopWithCallbacks) put = i;
            object back = put == null ? null : sCbhDone.GetValue(put.InteractionObjectPair);
            if (!ShortcutOn("alienbabyback")) { if (back == null) PatchCounters()[kCbhAlien]++; return; }  // an ordered put-down that fails later is not counted
            if (back != null) sCbhFail.SetValue(put.InteractionObjectPair, back);  // the same order of EA's for both ends; only one of them is ever called
            else if (!baby.InteractionQueue.HasInteractionOfType(AlienUtils.ReturnAlienBaby.Singleton))
                baby.InteractionQueue.AddNext(AlienUtils.ReturnAlienBaby.Singleton.CreateInstance(baby, baby, new InteractionPriority(InteractionPriorityLevel.Pregnancy), false, false));
            PatchCounters()[kCbhAlien + 1]++;
        }

        public class CbhAlienHook
        {
            public void CleanupHook()
            {
                CleanupOrig();
                try
                {
                    InteractionInstance me = (InteractionInstance)(object)this;
                    CbhReturn(me.InstanceActor, me.Target as Sim);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCbhAlien + 2]++; }
            }
            public void CleanupOrig() { } // receives Pregnancy.InternalHaveBabyHome.Cleanup
        }
    }
}
