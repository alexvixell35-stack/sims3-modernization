using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // laneholderpush / laneholderpushhh (docs/705, 2026-12-11, default off, built from code, NOT RUN). One forced lane-holder
    // push for the two waits that end with a holder nobody can move (rules: LaneHolderPushCore):
    //   - laneidlenudge's "no idle point" holder (LaneIdle.LinMarkSim): marked by a failed portal-locked plan, still on the
    //     lane end 2 sim-min later and never at Sim.LoopIdle. tools/static/exit-reason-wait-loop.astgrep.yml lists the 49 EA
    //     loops that wait on WaitForExitReason with no LoopIdle (Phone.CallChat.DoChat, Interaction.DoLoop / DoTimedLoop
    //     behind most object loops, GroupChatB, WaitToBeTalkedTo, ...). Soak phase-20261211-*: "no idle point" by holder
    //     interaction MopPuddle 24, SocialInteractionB 13, SocialInteractionA 2, BrushTeeth 2, Fridge_EatLeftovers, Eat,
    //     UseToilet, StreamVideo, AgeUpEx 1 each.
    //   - standwaitlane's holder whose game push (standwaitfix: RoutingComponent.PushSims, no force) was refused
    //     LaneHolderPushCore.kDueRefusals times in the wait (lead 2: the game's handler call is not forced, so a Sim in any
    //     interaction other than the three IBePushedCanCancel ones never takes it).
    // [verified, decompiled] RoutingComponent.PushSimsStatic with bForceAllowPushOutOfInteraction queues BePushed with
    // AddNextIfPossible and the head is cancelled (HigherPriorityNext) only by a strictly higher priority; EA forces it for
    // fire (Fire priority) and footprint pushes. Here: forced, out of a conversation too (the door's own call allows that),
    // at the waiter's priority when higher, else one value step above an autonomous holder's (never above a player's order,
    // an NPC's scripted behaviour or a queued higher action). The holder walks EA's BePushed route (PlanRouteForPush, a walk:
    // no teleport, never into furniture, never through a lock); its interaction ends as EA's pushes end them.
    // Never pushed: a walking Sim, the Sim of a privacy situation, a player's order (running or head), a pet, a Sim not
    // standing, a Sim whose interaction is with the waiter (the waiter walks to it), a Sim within 1.5 m of its interaction's
    // object (mid use: a sink, a stove; Terrain targets such as MopPuddle are open floor), household and selected Sims without laneholderpushhh; one push per Sim
    // per 5 sim-min. Read once at load (ApplyLaneHolderPush): off at load, nothing runs; on at load and set off later, compare
    // mode ("would push", nothing moved). No hook of its own: it runs in laneidlenudge's plan-failed hook (needs
    // laneidlenudge on at load) and in standwaitfix's cycle hook (needs standwaitfix + standwaitlane).
    // Counters 9480-9494 (docs/registry.md). Check: LaneHolderPushCheck.
    public static partial class Fixes
    {
        const int kLhpAsked = 9480, kLhpPushed = 9481, kLhpRefused = 9482, kLhpWould = 9483, kLhpKeptOrder = 9484, kLhpKeptPrivacy = 9485,
            kLhpExempt = 9486, kLhpKeptSlot = 9487, kLhpKeptPartner = 9488, kLhpKeptOutranked = 9489, kLhpKeptOther = 9490,
            kLhpCooling = 9491, kLhpFromIdle = 9492, kLhpFromStandWait = 9493, kLhpErrors = 9494;

        static bool sLhpOn;  // read once at load: the push runs only when laneholderpush was on then
        static readonly Dictionary<ulong, float> sLhpAt = new Dictionary<ulong, float>();
        static readonly LineCapCore sLhpCap = new LineCapCore(20, 60000, 300);
        static string sLhpLast = "";

        static void ApplyLaneHolderPush()
        {
            sLhpOn = ShortcutOn("laneholderpush");
            sLhpAt.Clear();
        }

        static void LhpLine(string text)
        {
            sLhpLast = text;
            if (sLhpCap.Take(System.Environment.TickCount)) DiagLine("laneholderpush: " + text);
        }

        // laneidlenudge: a marked holder with no idle point (LinMarkSim, past LaneIdleCore.kNoIdleMin)
        static void LhpFromIdle(Sim holder, Sim waiter)
        {
            if (!sLhpOn) return;
            PatchCounters()[kLhpFromIdle]++;
            LhpTry(holder, waiter, true, "no idle point");
        }

        // standwaitlane: the game's push of a lane holder was not taken (StandWait.cs, after SwnPushed)
        static void LhpFromStandWait(Sim holder, Sim waiter, int notTaken)
        {
            if (!sLhpOn) return;
            PatchCounters()[kLhpFromStandWait]++;
            LhpTry(holder, waiter, LaneHolderPushCore.StandWaitDue(notTaken), "game push refused " + notTaken + "x");
        }

        static void LhpTry(Sim s, Sim waiter, bool due, string why)
        {
            int[] c = PatchCounters();
            try
            {
                if (s == null || waiter == null || s.HasBeenDestroyed || s.SimDescription == null || s.InteractionQueue == null) return;
                c[kLhpAsked]++;
                float now = SimClock.ElapsedTime(TimeUnit.Minutes), last;
                InteractionInstance ia = RoutingComponent.GetPushRelevantInteractionForSim(s);
                int target = LaneHolderPushCore.kTgtNone;
                float dist = -1f;
                if (ia != null)
                {
                    GameObject t = ia.Target as GameObject;
                    if (t is Sim) target = LaneHolderPushCore.kTgtSim;
                    else if (t is Terrain) target = LaneHolderPushCore.kTgtFloor;  // MopPuddle and the like: open floor, not a slot
                    else if (t != null && !t.HasBeenDestroyed)
                    {
                        target = t.InInventory ? LaneHolderPushCore.kTgtInv : LaneHolderPushCore.kTgtObject;
                        if (target == LaneHolderPushCore.kTgtObject) dist = (t.Position - s.Position).Length();
                    }
                }
                InteractionPriority wp = waiter.InheritedPriority();
                InteractionPriority hp = ia != null ? ia.GetPriority() : new InteractionPriority(InteractionPriorityLevel.Zero);
                int lv;
                float val;
                bool can = LaneHolderPushCore.Priority((int)wp.Level, wp.Value, (int)hp.Level, hp.Value, out lv, out val);
                bool on = ShortcutOn("laneholderpush");
                int step = LaneHolderPushCore.Decide(due, SwnWalking(s), SwnInPrivacy(s), SwnPlayerOrder(s), s.Posture is Sim.StandingPosture,
                    LhpPartner(s, ia, waiter), target, dist, !can, s.SimDescription.IsHuman, IsPlayerSim(s), on, ShortcutOn("laneholderpushhh"),
                    sLhpAt.TryGetValue(s.ObjectId.Value, out last) ? now - last : -1f);
                string who = s.FullName + " (" + ShlWho(s) + ", " + SwfIa(s) + ") on a lane end at " + V(s.Position) + ", blocking " + waiter.FullName + " (" + why + ")";
                switch (step)
                {
                    case LaneHolderPushCore.kGo: break;
                    case LaneHolderPushCore.kNotDue: return;
                    case LaneHolderPushCore.kWould: c[kLhpWould]++; LhpLine("off: would push: " + who); return;
                    case LaneHolderPushCore.kOrder: c[kLhpKeptOrder]++; break;
                    case LaneHolderPushCore.kPrivacy: c[kLhpKeptPrivacy]++; break;
                    case LaneHolderPushCore.kExempt: c[kLhpExempt]++; break;
                    case LaneHolderPushCore.kAtSlot: c[kLhpKeptSlot]++; break;
                    case LaneHolderPushCore.kPartner: c[kLhpKeptPartner]++; break;
                    case LaneHolderPushCore.kOutranked: c[kLhpKeptOutranked]++; break;
                    case LaneHolderPushCore.kCooling: c[kLhpCooling]++; return;
                    default: c[kLhpKeptOther]++; break;
                }
                if (step != LaneHolderPushCore.kGo) { LhpLine("kept (" + LaneHolderPushCore.kNames[step] + "): " + who); return; }
                if (sLhpAt.Count >= 256) sLhpAt.Clear();
                sLhpAt[s.ObjectId.Value] = now;
                bool taken = RoutingComponent.PushSimsStatic(waiter, new List<Sim> { s }, SimRoutingComponent.PushSimsAwayDistanceMin,
                    SimRoutingComponent.PushSimsAwayDistanceMax, true, false, new InteractionPriority((InteractionPriorityLevel)lv, val), true);
                c[taken ? kLhpPushed : kLhpRefused]++;
                LhpLine((taken ? "pushed (EA's push, forced out of the interaction): " : "push queued but not taken (a queued action outranks it): ") + who);
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kLhpErrors]++; }
        }

        // the holder's interaction, sync or conversation is with the waiter (pushing it would end what the waiter walks to)
        static bool LhpPartner(Sim s, InteractionInstance ia, Sim waiter)
        {
            if (ia != null && (ia.Target == waiter || (ia.LinkedInteractionInstance != null && ia.LinkedInteractionInstance.InstanceActor == waiter))) return true;
            if (s.SynchronizationTarget == waiter) return true;
            Conversation cv = s.Conversation;
            return cv != null && cv.Members != null && cv.Members.Contains(waiter);
        }

        // LaneHolderPushCheck run: the rules with controls (read-only). result: the counters and the last line.
        public static object LaneHolderPushCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "laneholderpush (switch " + (ShortcutOn("laneholderpush") ? "on" : "off") + ", household " + (ShortcutOn("laneholderpushhh") ? "on" : "off")
                + ", hooked at load " + (sLhpOn ? "yes" : "no") + "): asked " + c[kLhpAsked] + " (from no idle point " + c[kLhpFromIdle] + ", from standwait " + c[kLhpFromStandWait]
                + "), pushed " + c[kLhpPushed] + ", queued not taken " + c[kLhpRefused] + ", off: would push " + c[kLhpWould] + "; kept: player's order " + c[kLhpKeptOrder]
                + ", privacy " + c[kLhpKeptPrivacy] + ", household " + c[kLhpExempt] + ", at its object " + c[kLhpKeptSlot] + ", with the waiter " + c[kLhpKeptPartner]
                + ", outranked " + c[kLhpKeptOutranked] + ", other " + c[kLhpKeptOther] + ", cooling " + c[kLhpCooling] + ", errors " + c[kLhpErrors];
            if (what == "result") return counters + "; last: " + (sLhpLast.Length > 0 ? sLhpLast : "none");
            // TEST-ONLY aid (the retired laneholderpush-force, docs/705 §1): a new arm starts with no laneidlenudge marks or step times and no push times (a
            // mark reported in the arm before is never reported again, so its holder would not reach this push)
            if (what == "reset") { int n = sLinDue.Count; sLinDue.Clear(); sLinStepAt.Clear(); sLinKeptAt.Clear(); sLinStepFor.Clear(); sLhpAt.Clear(); return "reset: " + n + " marks dropped"; }
            if (what != "run") return "laneholderpush <run|result|reset>";
            int lv; float val;
            bool bug = LaneHolderPushCore.Decide(true, false, false, false, true, false, LaneHolderPushCore.kTgtSim, -1f, false, true, false, true, false, -1f) == LaneHolderPushCore.kGo
                && LaneHolderPushCore.Priority(1, 0f, 1, 0f, out lv, out val) && lv == 1 && val == 1f;
            bool controls = LaneHolderPushCore.Decide(true, false, false, true, true, false, LaneHolderPushCore.kTgtSim, -1f, false, true, false, true, true, -1f) == LaneHolderPushCore.kOrder
                && LaneHolderPushCore.Decide(true, false, false, false, true, false, LaneHolderPushCore.kTgtObject, 0.8f, false, true, false, true, true, -1f) == LaneHolderPushCore.kAtSlot
                && LaneHolderPushCore.Decide(true, false, false, false, true, true, LaneHolderPushCore.kTgtSim, -1f, false, true, false, true, true, -1f) == LaneHolderPushCore.kPartner
                && LaneHolderPushCore.Decide(true, false, false, false, true, false, LaneHolderPushCore.kTgtSim, -1f, false, true, true, true, false, -1f) == LaneHolderPushCore.kExempt
                && !LaneHolderPushCore.Priority(1, 0f, 2, 0f, out lv, out val) && !LaneHolderPushCore.Priority(1, 0f, 3, 0f, out lv, out val);
            return "laneholderpush check: a lane holder in a no-idle loop is pushed one step above its autonomous priority=" + bug
                + "; controls (player's order, at its object, with the waiter, household, NPC behaviour / player priority never outranked)=" + controls + "; " + counters;
        }
    }
}
