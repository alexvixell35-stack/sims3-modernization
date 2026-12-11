using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Late Night celebrity fans (docs/701), EA bug fixes, default off. Rules in CelebrityFansCore.cs.
    //
    // celebwaitreact / celebwaitreacthh [verified, decompiled Celebrity.OnEntered / DoPositiveReaction]: a Sim that rolls
    // a reaction to a celebrity goes into the celebrity's mWaitingToReact list, and OnEntered skips every Sim on it. Only a
    // reaction callback or the pushed interaction's Cleanup takes it off. EA takes it off when the star-struck reaction or a
    // pushed autograph / photo is refused, but not when the boo or the base-game cheer is refused (PlayReaction returns
    // false without a callback: asleep, in a conversation, carrying a child) or the paired photo is skipped (busy queue).
    // That Sim then never reacts to the celebrity again (the list is saved with the Sim). Fix: when the Sim comes into the
    // celebrity's broadcaster again with nothing pending (CelebrityFansCore.WaitStale), it leaves the list through EA's
    // RemoveSimFromWaitingToReactList, and EA's OnEntered runs as usual (its 2-hour reaction memory still applies).
    // Scope: celebwaitreact = celebrity and reactor both outside the player's control, celebwaitreacthh = either one a
    // household or selected Sim. Gone reactors are DeadRefs.cs's (docs/523).
    //
    // autographfan / autographfanhh [verified, decompiled Sim.AskForAutograph]: the fan's individual ask
    // (Celebrity.OnSimReactedPositive -> Sim.PushAskForAutograph, which tests the autographer first) is queued through
    // DefinitionIndividual.Test, which calls SignAutographTest on the actor (the fan) instead of the target (the
    // autographer; the session definition and SocialTest.TestSignAutograph test the autographer). The queue's test fails,
    // so fans never ask a career celebrity for an autograph on their own. Fix: the test reads the target. With it, the ask's
    // loop (SingleAskForAutographLoop) follows the autographer within 5 m; when the autographer is gone or in a rabbit hole
    // the individual ask ends the EA way (CanceledByScript -> EA's FailSequence) instead of re-routing each pass until its
    // timers end. Scope: autographfan = fan and autographer both NPCs, autographfanhh = either one a household or selected
    // Sim.
    //
    // Counters: [8280] stale waits cleared, [8281] exempt (household, hh off), [8282] would clear (switches off),
    // [8283] celebwaitreact errors; [8284] asks queued by the fixed test, [8285] exempt, [8286] would, [8287] individual
    // asks ended (autographer gone / in a rabbit hole), [8288] autographfan errors. Check: CelebrityFansChecks.cs.
    public static partial class Fixes
    {
        static readonly FieldInfo sCfOwner = typeof(Celebrity).GetField("mOwner", kInstAll);

        static void ApplyCelebrityFans()
        {
            if (!Instantiator.kCelebWaitReact && !Instantiator.kAutographFan) return;  // the hh switches need their base
            if (Instantiator.kCelebWaitReact)
            {
                if (sCfOwner == null || sCelebWaiting == null) AppliedLog().Add("celebwaitreact: Celebrity.mOwner / mWaitingToReact not found, not patched");
                else Patch(typeof(Celebrity), "OnEntered", typeof(CfReactHook), "EnteredHook", "EnteredOrig");
            }
            if (!Instantiator.kAutographFan) return;
            Type ind = typeof(Sim.AskForAutograph).GetNestedType("DefinitionIndividual", BindingFlags.NonPublic);
            if (ind == null) { AppliedLog().Add("autographfan: Sim.AskForAutograph+DefinitionIndividual not found, not patched"); return; }
            Patch(ind, "Test", typeof(CfAskTestHook), "TestHook", "TestOrig");
            Patch(typeof(Sim.AskForAutograph), "SingleAskForAutographLoop", Type.EmptyTypes, typeof(CfAskLoopHook), "LoopHook", "LoopOrig");
        }

        // One scope for both fixes (HhSharedCore.Scope): the base switch for NPC pairs, the hh switch when either Sim is
        // a household or selected Sim. Counts go / exempt / would in the slots given.
        static bool CfGo(Sim a, Sim b, string sw, string swHh, int goSlot, int exemptSlot, int wouldSlot)
        {
            bool on = ShortcutOn(sw), hh = ShortcutOn(swHh);
            int scope = HhSharedCore.Scope(true, true, IsPlayerSim(a) || IsPlayerSim(b), on, on && hh);  // hh needs the base
            int[] n = PatchCounters();
            if (scope == HhSharedCore.kGo) { n[goSlot]++; return true; }
            n[scope == HhSharedCore.kExempt ? exemptSlot : wouldSlot]++;
            return false;
        }

        static bool CfOnCelebrity(Sim actor, Sim owner)
        {
            foreach (InteractionInstance i in actor.InteractionQueue.InteractionList)
                if (i != null && i.Target == owner) return true;
            InteractionInstance t = actor.InteractionQueue.TransitionInteraction;
            return t != null && t.Target == owner;
        }

        // celebwaitreact: returns true when a stale entry was found (cleared or counted).
        static bool CfClearStale(Celebrity c, Sim actor)
        {
            List<Sim> waiting = sCelebWaiting.GetValue(c) as List<Sim>;
            if (waiting == null || actor == null || actor.HasBeenDestroyed || actor.InteractionQueue == null || !waiting.Contains(actor)) return false;
            Sim owner = sCfOwner.GetValue(c) as Sim;
            if (owner == null) return false;
            bool queued = actor.InteractionQueue.HasInteractionOfType(ReactionInteraction.Singleton);
            if (!CelebrityFansCore.WaitStale(true, queued, !queued && CfOnCelebrity(actor, owner))) return false;
            if (CfGo(owner, actor, "celebwaitreact", "celebwaitreacthh", 8280, 8281, 8282)) c.RemoveSimFromWaitingToReactList(actor);
            return true;
        }

        public class CfReactHook
        {
            public void EnteredHook(Sim actor, ReactionBroadcaster broadcaster)
            {
                if (ShortcutOn("celebwaitreact") || ShortcutOn("celebwaitreacthh"))
                {
                    try { CfClearStale((Celebrity)(object)this, actor); }
                    catch (Exception) { PatchCounters()[8283]++; }
                }
                EnteredOrig(actor, broadcaster);
            }
            public void EnteredOrig(Sim actor, ReactionBroadcaster broadcaster) { } // receives Celebrity.OnEntered's original body
        }

        public class CfAskTestHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool ea = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                if (ea || !(ShortcutOn("autographfan") || ShortcutOn("autographfanhh"))) return ea;
                try
                {
                    if (target == null || !CelebrityFansCore.AskTest(Sim.SignAutographTest(target, AutographType.Individual))) return ea;
                    return CfGo(a, target, "autographfan", "autographfanhh", 8284, 8285, 8286);
                }
                catch (Exception) { PatchCounters()[8288]++; return ea; }
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives DefinitionIndividual.Test's original body
        }

        public class CfAskLoopHook
        {
            public void LoopHook()
            {
                if (ShortcutOn("autographfan") || ShortcutOn("autographfanhh"))
                {
                    try
                    {
                        Sim.AskForAutograph ask = (Sim.AskForAutograph)(object)this;
                        Sim fan = ask.Actor, star = ask.Target;
                        bool gone = star == null || star.HasBeenDestroyed || !star.InWorld;
                        if (fan != null && CelebrityFansCore.FollowEnds(ask.AutographType == AutographType.Individual, gone, !gone && star.SimInRabbitHolePosture)
                            && CfGo(fan, star, "autographfan", "autographfanhh", 8287, 8285, 8286))
                        {
                            fan.AddExitReason(ExitReason.CanceledByScript);  // EA's loop ends and runs its FailSequence
                            return;
                        }
                    }
                    catch (Exception) { PatchCounters()[8288]++; }
                }
                LoopOrig();
            }
            public void LoopOrig() { } // receives Sim.AskForAutograph.SingleAskForAutographLoop's original body
        }
    }
}
