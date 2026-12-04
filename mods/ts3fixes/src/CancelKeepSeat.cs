using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;

namespace Ts3Fixes
{
    // cancelkeepseat / cancelkeepseathh (docs/991 §3, default off). Posture thrash after a cancelled transition.
    //
    // [verified, decompiled InteractionQueue.ProcessOneInteraction] The posture loop runs the head's transitions one by
    // one. When a transition ends with ExitReason.CancelExternal (the player cancelled the head, or a push cancelled it),
    // EA adds the posture's standing transition, hidden, next in the queue (AddNext), then fails the head. It does this
    // whatever comes next: when the next queued action is satisfied by the posture the Sim is still in (another computer
    // action at the same desk, a seated social, ReadBook on the same sofa) the Sim stands up and the next action's own
    // transition sits it down again at once (stand, walk 0 m, sit). When the queue is empty the player's cancel still
    // makes the Sim stand.
    // [verified, decompiled Stand.Run / SittableComponent.StateMachineStandAndExit] A Stand transition is atomic (exit
    // state and PopPosture in one call), so the cancel branch only finds a seated Sim when the cancelled transition was
    // another one from the seat (angle change at a desk or table, seat change): the seat and its state machine are intact.
    //
    // Fix, in InteractionQueue.AddNext, only for that push (hidden, head locked and not running, no transition running,
    // the Sim has CancelExternal, a plain sitting posture with a live seat and the Sim attached): when the action after
    // the cancelled head is none or is satisfied by the current posture (EA's own Posture.Satisfies with EA's required
    // check), the stand is not added and the Sim stays seated; EA then fails the head as before. Any other next action
    // keeps EA's stand. Nothing else in the queue changes, no order is redirected. NPCs with cancelkeepseat, household and
    // selected Sims with cancelkeepseathh (each alone). Rule: CancelKeepSeatCore.Decide.
    // Counters 6720-6727 (seen with either switch state): [6720] cancel-branch stand pushes seen from a seat, [6721] kept
    // seated, [6722] would keep (switch off), [6723] next action needs another posture, [6724] of 6721+6722 with an empty
    // queue, [6725] not a settled seat, [6726] errors, [6727] AddNext calls checked past the cheap gate.
    public static partial class Fixes
    {
        const int kCksSeen = 6720, kCksKept = 6721, kCksWould = 6722, kCksOther = 6723, kCksEmpty = 6724, kCksLoose = 6725,
            kCksErrors = 6726, kCksGate = 6727;
        static FieldInfo sCksLocked, sCksActive, sCksActor;
        static bool sCksReady;

        static void ApplyCancelKeepSeat()
        {
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic;
            Type q = typeof(InteractionQueue);
            sCksLocked = q.GetField("mIsHeadInteractionLocked", inst);
            sCksActive = q.GetField("mIsHeadInteractionActive", inst);
            sCksActor = q.GetField("mActor", inst);
            if (sCksLocked == null || sCksActive == null || sCksActor == null)
            {
                AppliedLog().Add("cancelkeepseat: not found: InteractionQueue fields");
                return;
            }
            sCksReady = Patch(typeof(InteractionQueue), "AddNext", new Type[] { typeof(InteractionInstance) }, typeof(CksQueueHook), "AddNextHook", "AddNextOrig");
        }

        // True: drop the push (the Sim stays seated).
        static bool CksDrop(InteractionQueue q, InteractionInstance entry)
        {
            Sim sim = sCksActor.GetValue(q) as Sim;
            if (sim == null || !sim.HasExitReason(ExitReason.CancelExternal) || entry.InstanceActor != sim) return false;
            if (!(entry is Stand)) return false;
            if (q.TransitionInteraction != null || !(bool)sCksLocked.GetValue(q) || (bool)sCksActive.GetValue(q)) return false;
            int[] c = PatchCounters();
            c[kCksGate]++;
            SittingPosture sp = sim.Posture as SittingPosture;
            if (sp == null) return false;  // EA only builds a Stand here from a sitting posture
            c[kCksSeen]++;
            GameObject seat = sp.Container as GameObject;
            bool seated = sp.GetType() == typeof(SittingPosture) && seat != null && !seat.HasBeenDestroyed && sim.Parent != null
                && entry.Target == sp.Container;
            int next = CancelKeepSeatCore.kNextNone;
            InteractionInstance n = q.GetNextInteraction();
            if (seated && n != null)
            {
                next = CancelKeepSeatCore.kNextOther;
                if (!n.Cancelled && n.PosturePreconditions != null && n.Target != null && !n.Target.HasBeenDestroyed
                    && sp.Satisfies(n.PosturePreconditions, n.Target, sp.GetRequiredCheck()))
                    next = CancelKeepSeatCore.kNextSatisfied;
            }
            bool player = IsPlayerSim(sim);
            int d = CancelKeepSeatCore.Decide(true, seated, next, player, ShortcutOn("cancelkeepseat"), ShortcutOn("cancelkeepseathh"));
            switch (d)
            {
                case CancelKeepSeatCore.kKeep: c[kCksKept]++; if (n == null) c[kCksEmpty]++; return true;
                case CancelKeepSeatCore.kWould: c[kCksWould]++; if (n == null) c[kCksEmpty]++; return false;
                case CancelKeepSeatCore.kNeedsOther: c[kCksOther]++; return false;
                case CancelKeepSeatCore.kLoose: c[kCksLoose]++; return false;
            }
            return false;
        }

        public class CksQueueHook
        {
            public bool AddNextHook(InteractionInstance entry)
            {
                // cheap gate: EA marks only this push (and a few posture-cancel pushes) Hidden
                if (sCksReady && entry != null && entry.Hidden)
                {
                    try
                    {
                        if (CksDrop((InteractionQueue)(object)this, entry)) return false;  // EA's caller ignores the result
                    }
                    catch (Exception) { PatchCounters()[kCksErrors]++; }
                }
                return AddNextOrig(entry);
            }
            public bool AddNextOrig(InteractionInstance entry) { return false; } // receives InteractionQueue.AddNext's original body
        }
    }
}
