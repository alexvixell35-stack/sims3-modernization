using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // siblingwaitcap (kSiblingWaitCap, default off; docs/958 §7.2). [verified, decompiled] The ten sibling waits the
    // lh-sib-other-sim-wait rule found (docs/958 §7.1): bare `while (cond) Simulator.Sleep(n);` loops on another Sim's
    // queue, posture or current interaction, with no cancel test and no cap; five of them follow CancelAllInteractions,
    // which a non-cancellable current interaction outlives. Fix: each method below is EA's body with only the wait
    // replaced by SwWait (rule LoopExitCore.SimWait, self-check tools/selftest/loophunt): the wait ends as in EA when EA's
    // condition turns false, and else when the waited Sim is gone (EA throws or waits forever), when the wait runs on the
    // waited Sim's own task (its queue cannot move: a deadlock), on a cancel of the waiting Sim (ExitReason.CancelExternal)
    // or after kSiblingWaitCapMinutes sim minutes (a hard ceiling; household Sims included, since it only trips in a
    // stuck state). What happens after an extra exit, per site:
    //   0 MagicWand.CastReanimate.GhostSpawn (ghost's queue after CancelAll): continues as EA after its wait.
    //   1 SocialWorkerChildAbuseSituation.RouteToLot.ShiftKidsToNewHouseholds (unicorn's queue after CancelAll): continues
    //     as EA (UnicornReturnToWild at MaxDeath priority is queued next).
    //   2 Phone.SendWooHootyText.GoToLotSuccess (caller's current interaction after CancelAll, on the visitor's task): no
    //     WooHoo push (the caller is still busy or gone).
    //   3 PlaypenClassic.TakeOut, toddler's current interaction at the start: the take-out ends (false, before any change).
    //   4 PlaypenClassic.TakeOut, the CancelAll loop after StandardEntry: continues as EA (posture test, pick-up). EA's
    //     outer loop also spins without a yield when the queue stays non-empty with nothing current: the fix keeps EA's
    //     first LoopExitCore.kSpinPasses passes unchanged, then yields between passes and counts them toward the cap.
    //   5 PlaypenClassic.PlayWithOutsideSim (toddler's current interaction after CancelAll): continues as EA (posture test).
    //   6 OpportunitiesOnCompletionFunctions.SetOffRainbowCloudVFX (Sim in a rabbit hole): on the Sim's own task the wait
    //     and the chat spawn move to a new task (EA: deadlock); after the cap (kSiblingWaitLongMinutes, a rabbit-hole shift
    //     can be long) or a gone Sim the chat is not spawned.
    //   7 Seesaw.Stand, the wait for another Stand's exit (mIsInExit) at the start: returns true as EA does after it.
    //   8/9 Seesaw.Stand, partner's Join after its Finished exit reason: continues as EA (exit animation, postures popped).
    //   10 ActivityTable.PlayWithBlocks, the knock-down interaction at the end: continues as EA (exit, route away).
    // Switch off: EA's bodies (the *Orig stubs). Saved stacks: every hook yields, so each keeps a stub and a
    // swap-stack-audit row. Counters: [5795] waits ended by the cap, [5796] by a cancel, [5797] by a gone Sim, [5798]
    // errors, [5799] by a wait on the waited Sim's own task; [6300+site] extra exits per site (0-10), [6311] rainbow waits
    // moved to their own task, [6312] playpen passes that yielded where EA spins, [6313] forced-repro waits ended. Check: SiblingWaitCapCheck force|run|result.
    public static partial class Fixes
    {
        static bool sSwReady;
        const BindingFlags kSwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static FieldInfo sSwPpChild1, sSwPpChild2, sSwPpPick1, sSwPpPick2, sSwPpPlaying, sSwPpOutside, sSwPpBump, sSwPwosChild, sSwPwosPen, sSwPickedUpSingleton, sSwPlayingSingleton;
        delegate void SwMoveKidFn(SimDescription sim);
        static MethodInfo sSwPpStartIdle, sSwPwosLoop, sSwAtLoop, sSwAtPick, sSwSocialMove, sSwSocialTeens;
        static FieldInfo sSwSocialIgnore, sSwSocialKids, sSwSocialPets, sSwAtMin, sSwAtMax;
        static Type sSwInPenIdle;

        static void ApplySiblingWaitCap()
        {
            Type pp = typeof(PlaypenClassic);
            Type takeOut = pp.GetNestedType("TakeOut", kSwAll), pwos = pp.GetNestedType("PlayWithOutsideSim", kSwAll);
            Type pickedUp = pp.GetNestedType("BeingPickedUp", kSwAll), playing = pp.GetNestedType("PlayingWithOutsideSim", kSwAll);
            sSwInPenIdle = pp.GetNestedType("InPenIdle", kSwAll);
            Type pwosDef = pwos != null ? pwos.GetNestedType("Definition", kSwAll) : null;
            Type stand = typeof(Seesaw).GetNestedType("Stand", kSwAll);
            sSwPpChild1 = pp.GetField("mChildSimId1", kSwAll); sSwPpChild2 = pp.GetField("mChildSimId2", kSwAll);
            sSwPpPick1 = pp.GetField("mToddlerBeingPickedUp1", kSwAll); sSwPpPick2 = pp.GetField("mToddlerBeingPickedUp2", kSwAll);
            sSwPpPlaying = pp.GetField("mPlayingWithOutsideSim", kSwAll); sSwPpOutside = pp.GetField("mOutsideSim", kSwAll);
            sSwPpBump = pp.GetField("kPlayTogetherRelationshipBump", kSwAll);
            sSwPpStartIdle = pp.GetMethod("StartToddlerPenIdle", kSwAll);
            sSwPwosChild = pwosDef != null ? pwosDef.GetField("mChild", kSwAll) : null;
            sSwPwosPen = pwosDef != null ? pwosDef.GetField("mPlaypen", kSwAll) : null;
            sSwPwosLoop = pwos != null ? pwos.GetMethod("PlayLoopDelegate", kSwAll) : null;
            sSwPickedUpSingleton = pickedUp != null ? pickedUp.GetField("Singleton", kSwAll) : null;
            sSwPlayingSingleton = playing != null ? playing.GetField("Singleton", kSwAll) : null;
            sSwAtLoop = typeof(ActivityTable.PlayWithBlocks).GetMethod("LoopCallback", kSwAll);
            sSwAtPick = typeof(ActivityTable.PlayWithBlocks).GetMethod("PickNewBuildTarget", kSwAll);
            sSwAtMin = typeof(ActivityTable.PlayWithBlocks).GetField("kMinDistanceToMoveAwayWhenFinished", kSwAll);
            sSwAtMax = typeof(ActivityTable.PlayWithBlocks).GetField("kMaxDistanceToMoveAwayWhenFinished", kSwAll);
            sSwSocialIgnore = typeof(SocialWorkerChildAbuseSituation).GetField("mIgnoreNegativeFactors", kSwAll);
            sSwSocialKids = typeof(SocialWorkerChildAbuseSituation).GetField("mTakeHousholdKids", kSwAll);
            sSwSocialPets = typeof(SocialWorkerChildAbuseSituation).GetField("mTakeHouseholdPets", kSwAll);
            sSwSocialMove = typeof(SocialWorkerChildAbuseSituation).GetMethod("MoveSimDescriptionToNewHousehold", kSwAll);
            sSwSocialTeens = typeof(SocialWorkerChildAbuseSituation).GetMethod("GetTeenOrAboveSimsFromHousehold", kSwAll);
            if (takeOut == null || pwos == null || stand == null || sSwInPenIdle == null || sSwPpChild1 == null || sSwPpChild2 == null || sSwPpPick1 == null || sSwPpPick2 == null
                || sSwPpPlaying == null || sSwPpOutside == null || sSwPpBump == null || sSwPpStartIdle == null || sSwPwosChild == null || sSwPwosPen == null || sSwPwosLoop == null
                || sSwPickedUpSingleton == null || sSwPlayingSingleton == null || sSwAtLoop == null || sSwAtPick == null || sSwAtMin == null || sSwAtMax == null
                || sSwSocialIgnore == null || sSwSocialKids == null || sSwSocialPets == null || sSwSocialMove == null || sSwSocialTeens == null)
            { AppliedLog().Add("siblingwaitcap: EA members not found, not patched"); return; }
            Patch(typeof(MagicWand.CastReanimate), "GhostSpawn", Type.EmptyTypes, typeof(SwGhostHook), "Hook", "Orig");
            Patch(typeof(SocialWorkerChildAbuseSituation.RouteToLot), "ShiftKidsToNewHouseholds", new Type[] { typeof(List<Sim>), typeof(bool) }, typeof(SwSocialHook), "Hook", "Orig");
            Patch(typeof(Phone.SendWooHootyText), "GoToLotSuccess", new Type[] { typeof(Sim), typeof(float) }, typeof(SwPhoneHook), "Hook", "Orig");
            Patch(typeof(PlaypenClassic).GetNestedType("TakeOut", BindingFlags.NonPublic), "Run", Type.EmptyTypes, typeof(SwTakeOutHook), "Hook", "Orig");
            Patch(typeof(PlaypenClassic).GetNestedType("PlayWithOutsideSim", BindingFlags.NonPublic), "Run", Type.EmptyTypes, typeof(SwPwosHook), "Hook", "Orig");
            Patch(typeof(OpportunitiesOnCompletionFunctions), "SetOffRainbowCloudVFX", new Type[] { typeof(Sim), typeof(GameObject), typeof(Opportunity) }, typeof(SwRainbowHook), "Hook", "Orig");
            Patch(typeof(Seesaw).GetNestedType("Stand", BindingFlags.NonPublic), "Run", Type.EmptyTypes, typeof(SwStandHook), "Hook", "Orig");
            Patch(typeof(ActivityTable.PlayWithBlocks), "Run", Type.EmptyTypes, typeof(SwBlocksHook), "Hook", "Orig");
            sSwReady = EpLive(typeof(SwGhostHook), 1).Length == 0 && EpLive(typeof(SwSocialHook), 1).Length == 0 && EpLive(typeof(SwPhoneHook), 1).Length == 0
                && EpLive(typeof(SwTakeOutHook), 1).Length == 0 && EpLive(typeof(SwPwosHook), 1).Length == 0 && EpLive(typeof(SwRainbowHook), 1).Length == 0
                && EpLive(typeof(SwStandHook), 1).Length == 0 && EpLive(typeof(SwBlocksHook), 1).Length == 0;
        }

        // would (forced repros, docs/958 §7): a capped wait reached its cap with the switch off (read per call, so a switch
        // flipped off mid-wait counts too); EA's wait goes on as before. Counted once per wait.
        static bool CapWouldOff(string sw, int slot, ref bool counted)
        {
            if (ShortcutOn(sw)) return false;
            if (!counted) { PatchCounters()[slot]++; counted = true; }
            return true;
        }

        static bool SwOn() { return sSwPpChild1 != null && ShortcutOn("siblingwaitcap"); }
        static long SwCap() { return SimClock.ConvertToTicks(Math.Max(0.1f, Instantiator.kSiblingWaitCapMinutes), TimeUnit.Minutes); }
        static long SwLongCap() { return SimClock.ConvertToTicks(Math.Max(0.1f, Instantiator.kSiblingWaitLongMinutes), TimeUnit.Minutes); }

        public delegate bool SwPred();

        static bool SwGone(Sim s) { return s == null || s.HasBeenDestroyed || s.InteractionQueue == null; }

        // the current script task is this Sim's own (its interactions run there)
        static bool SwOwnTask(Sim s)
        {
            if (s == null) return false;
            IScriptProxy tp = Simulator.GetProxy(Simulator.CurrentTask);
            return tp != null && tp.Target == (object)s;
        }

        // EA's `while (held()) Simulator.Sleep(sleep);` with the extra exits; waited = the Sim the condition reads (gone and
        // own-task tests), waiter = the Sim whose cancel ends the wait (null: none)
        static int SwWait(int site, Sim waiter, Sim waited, SwPred held, uint sleep, long cap)
        {
            long start = SimClock.CurrentTicks;
            bool self = SwOwnTask(waited), would = false;
            for (;;)
            {
                bool gone = SwGone(waited);
                int v = LoopExitCore.SimWait(!gone && held(), gone, self, waiter != null && waiter.HasExitReason(ExitReason.CancelExternal), Math.Max(0L, SimClock.CurrentTicks - start), cap);
                if (v == LoopExitCore.kWait || (v == LoopExitCore.kCap && CapWouldOff("siblingwaitcap", 25962, ref would))) { Simulator.Sleep(sleep); continue; }
                if (v != LoopExitCore.kDone)
                {
                    int[] c = PatchCounters();
                    c[6300 + site]++;
                    c[v == LoopExitCore.kCap ? 5795 : v == LoopExitCore.kCancel ? 5796 : v == LoopExitCore.kGone ? 5797 : 5799]++;
                }
                return v;
            }
        }

        // ---- 0 MagicWand.CastReanimate.GhostSpawn
        public class SwGhostHook
        {
            public bool Hook()
            {
                if (!SwOn()) return Orig();
                MagicWand.CastReanimate ci = (object)this as MagicWand.CastReanimate;
                Urnstone target = ci.Target;
                if (target != null && target.DeadSimsDescription != null)
                {
                    Sim sim;
                    if (target.MyGhost == null)
                    {
                        Household.NpcHousehold.Add(target.DeadSimsDescription);
                        sim = target.DeadSimsDescription.Instantiate(Vector3.Zero);
                    }
                    else
                    {
                        sim = target.MyGhost;
                        sim.InteractionQueue.CancelAllInteractions();
                        Sim g = sim;
                        SwWait(0, ci.Actor, g, delegate { return g.InteractionQueue.Count > 0; }, 1u, SwCap());
                    }
                    sim.SetOpacity(0f, 0f);
                    sim.GreetSimOnLot(ci.Target.LotCurrent);
                    sim.SetPosition(target.Position);
                    sim.SetForward(target.ForwardVector);
                    return true;
                }
                return false;
            }
            public bool Orig() { return false; } // receives MagicWand+CastReanimate.GhostSpawn's original body
        }

        // ---- 1 SocialWorkerChildAbuseSituation.RouteToLot.ShiftKidsToNewHouseholds
        public class SwSocialHook
        {
            public void Hook(List<Sim> listOfKidsInHousehold, bool adultsOnLot)
            {
                if (!SwOn()) { Orig(listOfKidsInHousehold, adultsOnLot); return; }
                SocialWorkerChildAbuseSituation.RouteToLot rl = (object)this as SocialWorkerChildAbuseSituation.RouteToLot;
                SocialWorkerChildAbuseSituation parent = rl.Parent;
                foreach (Sim item in listOfKidsInHousehold)
                {
                    if (item.IsUnicorn)
                    {
                        if (adultsOnLot)
                        {
                            item.InteractionQueue.CancelAllInteractions();
                            Sim u = item;
                            SwWait(1, null, u, delegate { return !u.InteractionQueue.IsInteractionQueueEmpty(); }, 0u, SwCap());
                            OccultUnicorn.UnicornReturnToWild unicornReturnToWild = OccultUnicorn.UnicornReturnToWild.Singleton.CreateInstance(item, item, new InteractionPriority(InteractionPriorityLevel.MaxDeath), false, false) as OccultUnicorn.UnicornReturnToWild;
                            unicornReturnToWild.ForceDueToAbuse = true;
                            item.InteractionQueue.Add(unicornReturnToWild);
                        }
                        else
                        {
                            OccultUnicorn.UnicornReturnToWild.ExecuteReturnToWild(item, true, null, null);
                        }
                    }
                    else
                    {
                        ((SwMoveKidFn)Bind(typeof(SwMoveKidFn), parent, sSwSocialMove))(item.SimDescription);  // not Invoke: that throws once another fix hooks this method
                    }
                }
                if ((bool)sSwSocialIgnore.GetValue(parent)) return;
                List<Sim> teens = (List<Sim>)sSwSocialTeens.Invoke(parent, new object[] { rl.Lot.EffectiveHousehold });
                foreach (Sim item2 in teens)
                {
                    if ((bool)sSwSocialKids.GetValue(parent)) item2.SocialComponent.SetHasTreatedKidsPoorly();
                    if ((bool)sSwSocialPets.GetValue(parent)) item2.SocialComponent.SetHasTreatedPetsPoorly();
                }
            }
            public void Orig(List<Sim> listOfKidsInHousehold, bool adultsOnLot) { } // receives SocialWorkerChildAbuseSituation+RouteToLot.ShiftKidsToNewHouseholds
        }

        // ---- 2 Phone.SendWooHootyText.GoToLotSuccess
        public class SwPhoneHook
        {
            public void Hook(Sim sim, float f)
            {
                if (!SwOn()) { Orig(sim, f); return; }
                Phone.SendWooHootyText ci = (object)this as Phone.SendWooHootyText;
                Sim actor = ci.Actor;
                if (actor == null) return;
                Relationship relationship = Relationship.Get(actor.SimDescription, ci.mOtherSimDesc as SimDescription, false);
                if (relationship != null)
                {
                    relationship.STC.Set(actor, sim, CommodityTypes.Amorous, 500f);
                    actor.InteractionQueue.CancelAllInteractions();
                    if (SwWait(2, sim, actor, delegate { return actor.CurrentInteraction != null; }, 5u, SwCap()) != LoopExitCore.kDone) return;
                    IBed bed = SocialCallback.FindNearestBed(actor, sim);
                    if (bed != null) bed.MakeSimsWooHootyOnMe(actor, sim);
                }
            }
            public void Orig(Sim sim, float f) { } // receives Phone+SendWooHootyText.GoToLotSuccess's original body
        }

        // ---- 3, 4 PlaypenClassic.TakeOut.Run
        public class SwTakeOutHook
        {
            public bool Hook()
            {
                if (!SwOn()) return Orig();
                Interaction<Sim, Sim> ci = (object)this as Interaction<Sim, Sim>;
                Sim actor = ci.Actor, target = ci.Target;
                if (actor == null || target == null || target.Posture == null || !(target.Posture is PlaypenClassic.InPlaypenPosture)) return false;
                PlaypenClassic pen = ((PlaypenClassic.InPlaypenPosture)target.Posture).mPlaypen;
                if (SwWait(3, actor, target, delegate { return target.CurrentInteraction != null && !sSwInPenIdle.IsInstanceOfType(target.CurrentInteraction); }, 5u, SwCap()) != LoopExitCore.kDone) return false;
                Slot slot = Slot.RoutingSlot_0;
                if (target.SimDescription.SimDescriptionId == (ulong)sSwPpChild2.GetValue(pen)) slot = Slot.RoutingSlot_1;
                if (!(target.Posture is PlaypenClassic.InPlaypenPosture)) return false;
                if (!actor.RouteToSlot(pen, slot)) return false;
                if (slot == Slot.RoutingSlot_0) { if ((ulong)sSwPpChild1.GetValue(pen) == 0) return false; }
                else if ((ulong)sSwPpChild2.GetValue(pen) == 0) return false;
                if (!(target.Posture is PlaypenClassic.InPlaypenPosture)) return false;
                ci.StandardEntry();
                StateMachineClient smc = StateMachineClient.Acquire(actor, "playpen_store");
                if (smc != null)
                {
                    (slot == Slot.RoutingSlot_0 ? sSwPpPick1 : sSwPpPick2).SetValue(pen, target.SimDescription.SimDescriptionId);
                    if (target.CurrentInteraction != null)
                    {
                        long start = SimClock.CurrentTicks, cap = SwCap();
                        int pass = 0;
                        while (target.InteractionQueue.Count > 0)
                        {
                            target.InteractionQueue.CancelAllInteractions();
                            long left = Math.Max(1L, cap - Math.Max(0L, SimClock.CurrentTicks - start));
                            if (SwWait(4, actor, target, delegate { return target.CurrentInteraction != null; }, 10u, left) != LoopExitCore.kDone) break;
                            if (target.InteractionQueue.Count > 0 && LoopExitCore.SpinYield(++pass))
                            {
                                if (SimClock.CurrentTicks - start >= cap) { int[] c = PatchCounters(); c[6304]++; c[5795]++; break; }
                                PatchCounters()[6312]++;
                                Simulator.Sleep(10u);
                            }
                        }
                    }
                    if (target.Posture is PlaypenClassic.InPlaypenPosture)
                    {
                        InteractionInstance entry = ((InteractionDefinition)sSwPickedUpSingleton.GetValue(null)).CreateInstance(pen, target, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, false);
                        target.InteractionQueue.Add(entry);
                        smc.SetActor("x", actor);
                        smc.SetActor("y", target);
                        smc.SetActor("playpen", pen);
                        smc.EnterState("x", "EnterStanding");
                        smc.EnterState("y", "EnterStanding");
                        ci.BeginCommodityUpdates();
                        smc.RequestState(false, "x", "PickUp");
                        smc.RequestState(true, "y", "PickUp");
                        smc.RequestState(false, "x", "ExitCarrying");
                        smc.RequestState(true, "y", "ExitCarrying");
                        ci.EndCommodityUpdates(true);
                        ci.StandardExit();
                        target.UnParent();
                        pen.RemoveFromUseList(target);
                        ChildUtils.CarryChild(actor, target, false);
                        if (target.SimDescription.SimDescriptionId == (ulong)sSwPpChild1.GetValue(pen)) sSwPpChild1.SetValue(pen, 0uL);
                        else sSwPpChild2.SetValue(pen, 0uL);
                    }
                    target.DisablePieMenuOnSim = false;
                    (slot == Slot.RoutingSlot_0 ? sSwPpPick1 : sSwPpPick2).SetValue(pen, 0uL);
                    return true;
                }
                ci.StandardExit();
                return false;
            }
            public bool Orig() { return false; } // receives PlaypenClassic+TakeOut.Run's original body
        }

        // ---- 5 PlaypenClassic.PlayWithOutsideSim.Run
        public class SwPwosHook
        {
            public bool Hook()
            {
                if (!SwOn()) return Orig();
                Interaction<Sim, Sim> ci = (object)this as Interaction<Sim, Sim>;
                Sim actor = ci.Actor, target = ci.Target;
                object def = ci.InteractionDefinition;
                Sim child = (Sim)sSwPwosChild.GetValue(def);
                PlaypenClassic pen = (PlaypenClassic)sSwPwosPen.GetValue(def);
                if (child == null) return false;
                Slot slotName = Slot.RoutingSlot_0;
                if (child.SimDescription.SimDescriptionId == (ulong)sSwPpChild2.GetValue(pen)) slotName = Slot.RoutingSlot_1;
                if (!actor.RouteToSlot(pen, slotName)) return false;
                if (child.CurrentInteraction != null)
                {
                    child.InteractionQueue.CancelAllInteractions();
                    SwWait(5, actor, target, delegate { return target.CurrentInteraction != null && !sSwInPenIdle.IsInstanceOfType(target.CurrentInteraction) && target.Posture is PlaypenClassic.InPlaypenPosture; }, 1u, SwCap());
                }
                if (!(target.Posture is PlaypenClassic.InPlaypenPosture)) return false;
                ci.StandardEntry();
                StateMachineClient smc = StateMachineClient.Acquire(actor, "playpen_store");
                sSwPpPlaying.SetValue(pen, true);
                sSwPpOutside.SetValue(pen, actor.SimDescription.SimDescriptionId);
                InteractionInstance continuation = ((InteractionDefinition)sSwPlayingSingleton.GetValue(null)).CreateInstance(pen, child, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, false);
                child.InteractionQueue.TryPushAsContinuation(child.CurrentInteraction, continuation);
                if (smc != null)
                {
                    smc.SetActor("x", actor);
                    smc.SetActor("y", child);
                    smc.SetActor("playpen", pen);
                    smc.EnterState("x", "EnterGrownupPlay");
                    smc.EnterState("y", "EnterSitting");
                    ci.BeginCommodityUpdates();
                    smc.RequestState(false, "x", "PlayWithAdult");
                    smc.RequestState(true, "y", "PlayWithAdult");
                    ci.DoLoop(ExitReason.Default, (InteractionInstance.InsideLoopFunction)Fixes.Bind(typeof(InteractionInstance.InsideLoopFunction), ci, sSwPwosLoop), smc);
                    smc.RequestState(false, "x", "ExitGrownUpPlay");
                    smc.RequestState(true, "y", "ExitGrownUpPlay");
                    ci.EndCommodityUpdates(true);
                    ci.StandardExit();
                    sSwPpStartIdle.Invoke(pen, new object[] { child });
                    sSwPpPlaying.SetValue(pen, false);
                    Relationship relationship = Relationship.Get(actor, child, true);
                    if (relationship != null)
                    {
                        relationship.LTR.UpdateLiking((float)sSwPpBump.GetValue(null));
                        SocialComponent.SetSocialFeedbackForActorAndTarget(CommodityTypes.Friendly, actor, target, true, 0, Sims3.UI.Controller.LongTermRelationshipTypes.Undefined, Sims3.UI.Controller.LongTermRelationshipTypes.Undefined);
                    }
                    return true;
                }
                sSwPpPlaying.SetValue(pen, false);
                sSwPpOutside.SetValue(pen, 0uL);
                ci.StandardExit();
                return false;
            }
            public bool Orig() { return false; } // receives PlaypenClassic+PlayWithOutsideSim.Run's original body
        }

        // ---- 6 OpportunitiesOnCompletionFunctions.SetOffRainbowCloudVFX
        public class SwRainbowHook
        {
            public static void Hook(Sim s, GameObject target, Opportunity opp)
            {
                if (!SwOn()) { Orig(s, target, opp); return; }
                VisualEffect visualEffect = VisualEffect.Create("ep11CAndEUtopiaCloud_main");
                visualEffect.SetPosAndOrient(target.Position, target.ForwardVector, target.UpVector);
                visualEffect.SubmitOneShotEffect(VisualEffect.TransitionType.SoftTransition);
                if (SwOwnTask(s) && s.SimInRabbitHolePosture && s.RabbitHoleCurrent != null)
                {
                    // EA would wait on the Sim's own task for the Sim to leave the rabbit hole: it never can
                    PatchCounters()[6311]++;
                    Simulator.AddObject(new OneShotFunctionTask(delegate { SwRainbowRest(s, target, opp); }));
                    return;
                }
                SwRainbowRest(s, target, opp);
            }
            public static void Orig(Sim s, GameObject target, Opportunity opp) { } // receives OpportunitiesOnCompletionFunctions.SetOffRainbowCloudVFX
        }

        static void SwRainbowRest(Sim s, GameObject target, Opportunity opp)
        {
            if (SwWait(6, null, s, delegate { return s.SimInRabbitHolePosture && s.RabbitHoleCurrent != null; }, 0u, SwLongCap()) != LoopExitCore.kDone) return;
            OpportunitiesOnCompletionFunctions.SpawnTTChat(s, target, opp);
        }

        // ---- 7, 8, 9 Seesaw.Stand.Run
        public class SwStandHook
        {
            public bool Hook()
            {
                if (!SwOn()) return Orig();
                Interaction<Sim, GameObject> ci = (object)this as Interaction<Sim, GameObject>;
                Sim actor = ci.Actor;
                Seesaw seesaw = (Seesaw)ci.Target;
                if (seesaw.mIsInExit)
                {
                    SwWait(7, actor, actor, delegate { return seesaw.mIsInExit; }, 0u, SwCap());
                    return true;
                }
                ci.StandardEntry(false);
                seesaw.mIsInExit = true;
                ci.BeginCommodityUpdates();
                ci.mCurrentStateMachine = actor.Posture.CurrentStateMachine;
                if (seesaw.Participant1 != null && seesaw.Participant2 != null)
                {
                    if (seesaw.Participant1 == actor)
                    {
                        Sim p2 = seesaw.Participant2;
                        p2.AddExitReason(ExitReason.Finished);
                        SwWait(8, actor, p2, delegate { return p2.CurrentInteraction is Seesaw.Join; }, 0u, SwCap());
                    }
                    if (seesaw.Participant2 == actor)
                    {
                        Sim p1 = seesaw.Participant1;
                        p1.AddExitReason(ExitReason.Finished);
                        SwWait(9, actor, p1, delegate { return p1.CurrentInteraction is Seesaw.Join; }, 0u, SwCap());
                    }
                    seesaw.mNorthSideIsUp = true;
                    ci.SetParameter("NorthSideIsUp", true);
                    ci.Animate((actor.Posture as Seesaw.SeesawPosture).SimName, "Exit Two People");
                }
                else if (seesaw.Participant1 != null)
                {
                    seesaw.mNorthSideIsUp = (actor.Posture as Seesaw.SeesawPosture).SimName == "x";
                    ci.SetParameter("NorthSideIsUp", seesaw.mNorthSideIsUp);
                    ci.Animate((actor.Posture as Seesaw.SeesawPosture).SimName, "Exit");
                }
                if (seesaw.Participant1 != null)
                {
                    seesaw.Participant1.PopPosture();
                    seesaw.RemoveFromUseList(seesaw.Participant1);
                    seesaw.Participant1 = null;
                }
                if (seesaw.Participant2 != null)
                {
                    seesaw.Participant2.PopPosture();
                    seesaw.RemoveFromUseList(seesaw.Participant2);
                    seesaw.Participant2 = null;
                }
                ci.StandardExit(false, true);
                ci.EndCommodityUpdates(true);
                return true;
            }
            public bool Orig() { return false; } // receives Seesaw+Stand.Run's original body
        }

        // ---- 10 ActivityTable.PlayWithBlocks.Run
        public class SwBlocksHook
        {
            public bool Hook()
            {
                if (!SwOn()) return Orig();
                ActivityTable.PlayWithBlocks ci = (object)this as ActivityTable.PlayWithBlocks;
                Sim actor = ci.Actor;
                ActivityTable target = ci.Target;
                Slot unused;
                ActivityTable.ActivityTablePartData part;
                if (!target.RouteToEmptyPartAndCheckInUse(actor, out unused, out part)) return false;
                part.SetContainedSim(actor, target.PartComponent);
                part.Activity = ActivityTable.Activities.Blocks;
                ci.AcquireStateMachine("ToyBlocks");
                ci.UseAutoParameters(TraitNames.Neat);
                ci.SetActorAndEnter("x", actor, "Enter");
                ci.SetActor("activityTable", target);
                ci.SetParameter("IkSuffix", part.Info.IkSuffix);
                ci.SetParameter("x:WalkingToddler", actor.Posture.Satisfies(CommodityKind.WalkingToddler, null));
                ci.SetParameter("NeedsKnockDown", false);
                ci.SingleBlock = ActivityTable.SingleBlock.CreateInstance();
                if (actor.SimDescription.Toddler) ci.SingleBlock.RandomizeShape();
                ci.SetActor("SingleBlock", ci.SingleBlock);
                ci.AddPersistentScriptEventHandler(103u, ci.SingleBlock.ChangeShape);
                if (actor.SimDescription.Child)
                {
                    ci.Blocks = ActivityTable.Blocks.CreateInstance();
                    ci.Blocks.SetHiddenFlags(HiddenFlags.Model);
                    ci.Blocks.Part = part;
                    ci.Blocks.ParentToSlot(target, part.Info.ContainmentSlot);
                    ci.Blocks.PlayWithBlocksInteraction = ci;
                    ci.SetActor("ToyBlocks", ci.Blocks);
                    ActivityTable.Blocks b = ci.Blocks;
                    ci.AddPersistentScriptEventHandler(100u, (SacsEventHandler)Fixes.Bind(typeof(SacsEventHandler), b, typeof(ActivityTable.Blocks).GetMethod("Show", kSwAll)));
                    ci.AddPersistentScriptEventHandler(101u, (SacsEventHandler)Fixes.Bind(typeof(SacsEventHandler), b, typeof(ActivityTable.Blocks).GetMethod("Hide", kSwAll)));
                    ci.AddPersistentScriptEventHandler(102u, (SacsEventHandler)Fixes.Bind(typeof(SacsEventHandler), b, typeof(ActivityTable.Blocks).GetMethod("KnockDownFx", kSwAll)));
                    ci.AddPersistentScriptEventHandler(103u, (SacsEventHandler)Fixes.Bind(typeof(SacsEventHandler), b, typeof(ActivityTable.Blocks).GetMethod("LoopComplete", kSwAll)));
                    ci.BlocksSkill = actor.SkillManager.AddElement(SkillNames.Blocks);
                    sSwAtPick.Invoke(ci, null);
                }
                ci.SetParameter("y:Age", (!actor.SimDescription.Child) ? Sims3.SimIFace.Enums.Age.todler : Sims3.SimIFace.Enums.Age.child);
                ci.StandardEntry();
                ci.AnimateSim("PlayWithBlocks");
                ci.BeginCommodityUpdates();
                actor.RegisterGroupTalk();
                bool flag = ci.DoLoop(ExitReason.Default, (InteractionInstance.InsideLoopFunction)Fixes.Bind(typeof(InteractionInstance.InsideLoopFunction), ci, sSwAtLoop), null);
                part.Activity = ActivityTable.Activities.None;
                if (ci.Blocks != null && ci.Blocks.KnockDownInteraction != null)
                {
                    Sim kd = ci.Blocks.KnockDownInteraction.Actor;
                    SwWait(10, actor, kd, delegate { return ci.Blocks != null && ci.Blocks.KnockDownInteraction != null && ci.Blocks.KnockDownInteraction == ci.Blocks.KnockDownInteraction.Actor.InteractionQueue.GetCurrentInteraction(); }, 1u, SwCap());
                }
                actor.UnregisterGroupTalk();
                ci.EndCommodityUpdates(flag);
                ci.AnimateSim("Exit");
                part.SetContainedSim(null, target.PartComponent);
                ci.StandardExit();
                if (actor.Posture.Satisfies(CommodityKind.WalkingToddler, null))
                    actor.RouteAway((float)sSwAtMin.GetValue(null), (float)sSwAtMax.GetValue(null), false, ci.GetPriority(), ci.Autonomous, ci.CancellableByPlayer, true, RouteDistancePreference.PreferNearestToRouteOrigin);
                return flag;
            }
            public bool Orig() { return false; } // receives ActivityTable+PlayWithBlocks.Run's original body
        }

        // ---- forced repro (test only; never runs unless the harness calls it)
        // force: a task runs SwWait on a held condition for the first active-household Sim (waited and waiter, not on its
        //   own task) with a 5 sim-minute cap (or the tunable if lower) when the switch is on, EA's loop shape when off.
        // run: BROKEN when the task is still waiting (EA: forever), FIXED when it ended by the cap.
        static volatile bool sSwTaskDone, sSwTaskStop;
        static int sSwTaskVerdict = -1;

        public static object SiblingWaitCapCheck(string what)
        {
            string missing = sSwReady ? "" : "siblingwaitcap hooks";
            string counters = B582Counters("siblingwaitcap", 5795, new[] { "ended by the cap", "ended by a cancel", "ended by a gone Sim", "errors", "ended by an own-task wait" }, missing);
            if (what == "result")
            {
                int[] c = PatchCounters();
                string res = "siblingwaitcap result (switch " + (ShortcutOn("siblingwaitcap") ? "on" : "off") + "): would 25962=" + c[25962] + ", fixed 5795=" + c[5795] + ", errors 5798=" + c[5798];
                DiagLine(res);
                counters = res + " | " + counters;
                string per = "";
                for (int i = 0; i <= 13; i++) per += (i == 0 ? "" : " ") + c[6300 + i];
                return counters + "; per site 6300-6313: " + per;
            }
            bool on = ShortcutOn("siblingwaitcap");
            if (what == "force")
            {
                Household hh = Household.ActiveHousehold;
                Sim sim = hh != null && hh.Sims.Count > 0 ? hh.Sims[0] : null;
                sSwTaskDone = false; sSwTaskStop = false; sSwTaskVerdict = -1;
                long cap = Math.Min(SimClock.ConvertToTicks(5f, TimeUnit.Minutes), SwCap());
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    sSwTaskVerdict = SwWait(13, sim, sim, delegate { return !sSwTaskStop; }, 0u, cap);  // off: waits on past the cap (EA), would 25962
                    sSwTaskDone = true;
                }));
                return "siblingwaitcap force: held wait started (switch " + (on ? "on" : "off") + ", Sim " + (sim != null ? "set" : "none") + ")";
            }
            if (what != "run") return "siblingwaitcap <force|run|result>";
            bool ended = sSwTaskDone && sSwTaskVerdict == LoopExitCore.kCap;
            string line = B582Line("siblingwaitcap", on, "a held sibling wait ends by the cap", ended && sSwReady, "wait ended=" + sSwTaskDone + ", verdict=" + sSwTaskVerdict, true, missing, counters);
            sSwTaskStop = true;
            return line;
        }
    }
}
