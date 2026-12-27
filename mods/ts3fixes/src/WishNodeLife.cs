using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // wishpromisedretest + wishkillremove + wishcompletefirst (docs/2903). Three switches, ON by default (they restore EA's
    // intent); each hook installs only when one of its switches is on at load (ApplyTuned).
    //
    // wishpromisedretest [verified, decompiled DreamsAndPromisesManager.RetestVisibleNodes / RetestNode, ActiveDreamNode.RunCheckFunction]:
    //   every 2 h (home world) EA retests the promised wishes in slots 1-4. RunCheckFunction answers kThrowAway when the wish's
    //   Sim subject is not IsContactable, and RetestNode puts a kThrowAway node on the timeout list: Update then removes it
    //   (RemoveActiveNode -> BreakPromise empties the slot). EA clears Contactable for passing states (riding an elevator,
    //   frozen solid, time machine trip, ServoBot pedestal) and sets it back after, so a promised wish about a living Sim
    //   is lost because the retest hit one of those moments. Fix: before EA's RetestNode, a promised node whose subject
    //   passes every test RunCheckFunction makes before and around the Contactable test (install, owner, availability,
    //   subject found, not the owner, species, id, not dead for good, not a mummy service Sim) except Contactable is not
    //   retested this pass; the next 2 h retest runs EA's test again. A gone subject (deleted, dead for good) keeps EA's
    //   path; docs/623 wishsubjectgone handles that one (ObjectDestroyedDelegate), this one does not touch it.
    // wishkillremove [verified, decompiled ActiveDreamNode.KillNode / Update]: KillNode sets mTimeActive = SatisfyTime so
    //   that Update times the node out, but Update times out only when SatisfyTime != 0; for a node with SatisfyTime 0 the
    //   killed node (child / teen lifetime-wish trees once the LTW is set, a child taken by the social worker) stays active
    //   with its event listener for good. Fix: after EA's Update, a killed, unpromised, non-root node with SatisfyTime 0
    //   that EA left NoNews is TimedOut, which is what KillNode does for every other node (EA's timeout test also skips
    //   roots and promised nodes; both are left as EA has them).
    // wishcompletefirst [verified, decompiled ActiveDreamNode.Update, DreamsAndPromisesManager.Update / PartialUpdate]:
    //   Update tests the timeout before IsComplete, so a node whose event completed it before a full Update in which its
    //   time ran out is TimedOut: RemoveActiveNode instead of EA's completion path (children scored, repeat reset/sleep).
    //   It stays in mCompletedNodes and a later PartialUpdate replays it on a removed node; a repeatable one with no repeat
    //   time gets Reset(true), which adds a listener to a node no longer in mActiveNodes. Fix: a node EA timed out that is
    //   complete (and not killed) returns Completed.
    //
    // Counters: [30460] promised wishes kept at a retest (subject away), [30461] would (off: EA removes it), [30462] retest
    // errors, [30463] killed nodes removed, [30464] would (off: killed node left active), [30465] completed instead of timed
    // out, [30466] would (off: timed out), [30467] Update hook errors. Check: WishNodeLifeCheck (forced repros).
    public static partial class Fixes
    {
        const int kWnlKept = 30460, kWnlKeptWould = 30461, kWnlRetestErr = 30462, kWnlKill = 30463, kWnlKillWould = 30464,
            kWnlFirst = 30465, kWnlFirstWould = 30466, kWnlUpdErr = 30467;
        static readonly MethodInfo sWnlRetest = typeof(DreamsAndPromisesManager).GetMethod("RetestNode", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
            new Type[] { typeof(ActiveDreamNode), typeof(int), typeof(List<ActiveNodeBase>), typeof(List<ActiveNodeBase>) }, null);
        static readonly FieldInfo sWnlTimeActive = typeof(ActiveDreamNode).GetField("mTimeActive", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplyWishNodeLife()
        {
            if (ShortcutOn("wishpromisedretest"))
            {
                if (sWnlRetest == null) AppliedLog().Add("wishpromisedretest: DreamsAndPromisesManager.RetestNode not found, not patched");
                else Patch(typeof(DreamsAndPromisesManager), "RetestNode", new Type[] { typeof(ActiveDreamNode), typeof(int), typeof(List<ActiveNodeBase>), typeof(List<ActiveNodeBase>) },
                    typeof(WnlMgrHook), "RetestHook", "RetestOrig");
            }
            if (ShortcutOn("wishkillremove") || ShortcutOn("wishcompletefirst"))
                Patch(typeof(ActiveDreamNode), "Update", new Type[] { typeof(float) }, typeof(WnlNodeHook), "UpdateHook", "UpdateOrig");
        }

        // Pure: a promised node is only away (not gone) when every other subject test RunCheckFunction makes passes and only
        // Contactable fails. Each argument is "this test passes" except contactable.
        internal static bool WnlAwayRule(bool promised, bool earlyGates, bool simSubject, bool found, bool notOwner, bool contactable,
            bool speciesOk, bool notDeadForGood, bool idSet, bool notServiceMummy)
        {
            return promised && earlyGates && simSubject && found && notOwner && !contactable && speciesOk && notDeadForGood && idSet && notServiceMummy;
        }

        // Live inputs of WnlAwayRule, read the way RunCheckFunction reads them (EA order: install, owner, availability, then subject).
        internal static bool WnlSubjectAway(ActiveDreamNode n)
        {
            if (n == null || !n.IsPromised || n.NodeInstance == null || n.NodeInstance.Primitive == null || n.Subject == null) return false;
            Sim o = n.Owner;
            SimDescription od = o == null ? null : o.SimDescription;
            bool early = n.IsSupportedWithCurrentInstall && od != null && od.CreatedSim != null;
            if (early)
            {
                CASAGSAvailabilityFlags f = n.NodeInstance.Primitive.AvailabilityFlags;
                if (f != CASAGSAvailabilityFlags.None && (od.GetCASAGSAvailabilityFlags() & f) == 0) early = false;
            }
            DreamNodePrimitive.InputSubjectType st = n.NodeInstance.SubjectType;
            bool simSubject = st == n.Subject.mType && (st == DreamNodePrimitive.InputSubjectType.Sim || st == DreamNodePrimitive.InputSubjectType.Pet
                || st == DreamNodePrimitive.InputSubjectType.SimOrPet || st == DreamNodePrimitive.InputSubjectType.OutOfWorldSim);
            IMiniSimDescription d = early && simSubject ? n.Subject.SimDescription : null;
            if (d == null) return false;
            CASAgeGenderFlags sp = d.Species;
            bool human = sp == CASAgeGenderFlags.Human || sp == CASAgeGenderFlags.None;
            bool speciesOk = st == DreamNodePrimitive.InputSubjectType.Pet ? !human
                : (st == DreamNodePrimitive.InputSubjectType.Sim || st == DreamNodePrimitive.InputSubjectType.OutOfWorldSim) ? human : true;
            return WnlAwayRule(true, true, true, true, d.SimDescriptionId != od.SimDescriptionId, d.IsContactable, speciesOk,
                !(d.IsDead && !d.IsPlayableGhost && !n.IsValidAfterSubjectDeath()), n.Subject.mSimDescriptionId != 0, !(d.IsMummy && d.IsServicePerson));
        }

        // Pure: the Update answer after EA's. killedIdle = killed, unpromised, non-root, SatisfyTime 0, EA said NoNews.
        internal static ActiveNodeBase.UpdateStatus WnlUpdateRule(ActiveNodeBase.UpdateStatus ea, bool killed, bool killedIdle, bool complete,
            bool killOn, bool firstOn)
        {
            if (killOn && killedIdle && ea == ActiveNodeBase.UpdateStatus.NoNews) return ActiveNodeBase.UpdateStatus.TimedOut;
            if (firstOn && !killed && complete && ea == ActiveNodeBase.UpdateStatus.TimedOut) return ActiveNodeBase.UpdateStatus.Completed;
            return ea;
        }

        public class WnlMgrHook
        {
            public void RetestHook(ActiveDreamNode node, int i, List<ActiveNodeBase> timeoutList, List<ActiveNodeBase> completedList)
            {
                bool away = false;
                try
                {
                    away = i >= 1 && node != null && !node.IsComplete && completedList != null && timeoutList != null
                        && !completedList.Contains(node) && !timeoutList.Contains(node) && WnlSubjectAway(node);
                    if (away && ShortcutOn("wishpromisedretest")) { PatchCounters()[kWnlKept]++; return; }  // not retested this pass
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWnlRetestErr]++; away = false; }
                RetestOrig(node, i, timeoutList, completedList);
                if (away && timeoutList != null && timeoutList.Contains(node)) PatchCounters()[kWnlKeptWould]++;  // switch off: EA drops it
            }
            public void RetestOrig(ActiveDreamNode node, int i, List<ActiveNodeBase> timeoutList, List<ActiveNodeBase> completedList) { } // DreamsAndPromisesManager.RetestNode
        }

        public class WnlNodeHook
        {
            public ActiveNodeBase.UpdateStatus UpdateHook(float simMinutesPassed)
            {
                ActiveNodeBase.UpdateStatus ea = UpdateOrig(simMinutesPassed);
                if (ea == ActiveNodeBase.UpdateStatus.Completed) return ea;
                try
                {
                    ActiveDreamNode n = (ActiveDreamNode)(object)this;
                    DreamNodeInstance ni = n.NodeInstance;
                    if (ni == null) return ea;
                    bool killed = n.WasKilled;
                    bool killedIdle = killed && !n.IsPromised && !ni.IsRootNode && ni.SatisfyTime == 0f;
                    bool complete = ea == ActiveNodeBase.UpdateStatus.TimedOut && !killed && n.IsComplete;
                    if (!killedIdle && !complete) return ea;
                    bool killOn = ShortcutOn("wishkillremove"), firstOn = ShortcutOn("wishcompletefirst");
                    ActiveNodeBase.UpdateStatus r = WnlUpdateRule(ea, killed, killedIdle, complete, killOn, firstOn);
                    int[] c = PatchCounters();
                    if (killedIdle && ea == ActiveNodeBase.UpdateStatus.NoNews) c[killOn ? kWnlKill : kWnlKillWould]++;
                    if (complete) c[firstOn ? kWnlFirst : kWnlFirstWould]++;
                    return r;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWnlUpdErr]++; return ea; }
            }
            public ActiveNodeBase.UpdateStatus UpdateOrig(float simMinutesPassed) { return ActiveNodeBase.UpdateStatus.NoNews; } // ActiveDreamNode.Update
        }
    }
}
