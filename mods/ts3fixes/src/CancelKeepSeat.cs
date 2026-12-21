using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.SimIFace;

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
    // queue, [6725] not a settled seat, [6726] errors (all three fixes), [6727] AddNext calls checked past the cheap gate.
    // Every counter counts with the switches off too (detection is read-only; only the drop is switched). Log: CancelKeepSeatCheck("result").
    //
    // Same swap, two siblings found by tools/static/posture-siblings.semgrep.yml:
    // standdedupe / standdedupehh (docs/991 §5) [verified, decompiled TV.WatchTV.ChannelSpecificGameplayEffectsAndAnimations]
    //   On the horror channel EA loops over the channel's prerequisite traits and, for every trait the Sim has, adds the
    //   scared buff and AddNext's the seat's Stand (no break), on every channel event. A Stand pushed while the Sim already
    //   has a live Stand of the same seat queued (first 4 entries) or running is dropped: after the first the Sim stands
    //   and the duplicate only fails its test. Counters 6728-6730.
    // rockkeep / rockkeephh (docs/991 §6) [verified, decompiled RockingChair.Rock.Run, RockingPosture.GetStandingTransition]
    //   When Rock ends EA AddNext's GetOutOfChair at High priority unless Nap or ReadWhileRocking is queued; a next action
    //   that rocks on (Rock again, RockWith) gets the Sim out and back in. The get-up is dropped only while the head is the
    //   running Rock, the Sim is in that chair's RockingPosture and the next queued action is satisfied by the posture
    //   (EA's Posture.Satisfies); an empty queue keeps EA's get-up. Counters 6731-6734.
    public static partial class Fixes
    {
        const int kCksSeen = 6720, kCksKept = 6721, kCksWould = 6722, kCksOther = 6723, kCksEmpty = 6724, kCksLoose = 6725,
            kCksErrors = 6726, kCksGate = 6727;
        // standdedupe / standdedupehh (docs/991 §5): 6728 duplicate Stand pushes seen, 6729 dropped, 6730 would (switch off).
        // rockkeep / rockkeephh (docs/991 §6): 6731 after-rock get-ups seen, 6732 dropped (next action rocks), 6733 would,
        // 6734 kept (empty queue or the next action needs another posture).
        const int kSddSeen = 6728, kSddDrop = 6729, kSddWould = 6730, kRkSeen = 6731, kRkDrop = 6732, kRkWould = 6733, kRkKept = 6734;
        static FieldInfo sCksLocked, sCksActive, sCksActor;
        static Type sRkGetOut, sRkRock, sRkPosture;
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
            Assembly objs = typeof(Sims3.Gameplay.Objects.Seating.RockingChair).Assembly;
            sRkGetOut = objs.GetType("Sims3.Gameplay.Objects.Seating.RockingChair+GetOutOfChair");
            sRkRock = objs.GetType("Sims3.Gameplay.Objects.Seating.RockingChair+Rock");
            sRkPosture = objs.GetType("Sims3.Gameplay.Objects.Seating.RockingChair+RockingPosture");
            if (sRkGetOut == null || sRkRock == null || sRkPosture == null)
            {
                AppliedLog().Add("rockkeep: not found: RockingChair+GetOutOfChair / +Rock / +RockingPosture");
                sRkGetOut = null;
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

        // True: drop a Stand that duplicates one the Sim already has queued or running (TV horror channel: one push per matching
        // trait and per channel event, TV.WatchTV.ChannelSpecificGameplayEffectsAndAnimations).
        static bool SddDrop(InteractionQueue q, InteractionInstance entry)
        {
            Sim sim = entry.InstanceActor as Sim;
            if (sim == null) return false;
            bool dup = false;
            InteractionInstance tr = q.TransitionInteraction;
            if (tr != null) dup = CancelKeepSeatCore.IsDupStand(tr.InstanceActor == sim, tr.Target == entry.Target, tr is Stand, tr.Cancelled, tr == entry);
            int i = 0;
            if (!dup)
            {
                foreach (InteractionInstance x in q.InteractionList)
                {
                    if (i++ >= CancelKeepSeatCore.kDupScan) break;
                    if (x != null && CancelKeepSeatCore.IsDupStand(x.InstanceActor == sim, x.Target == entry.Target, x is Stand, x.Cancelled, x == entry)) { dup = true; break; }
                }
            }
            if (!dup) return false;
            int[] c = PatchCounters();
            c[kSddSeen]++;
            if (CancelKeepSeatCore.Scope(IsPlayerSim(sim), ShortcutOn("standdedupe"), ShortcutOn("standdedupehh")) == CancelKeepSeatCore.kKeep) { c[kSddDrop]++; return true; }
            c[kSddWould]++;
            return false;
        }

        // True: drop the get-up RockingChair.Rock pushes when it ends because the next queued action rocks on (RockingChair.Rock.Run
        // skips it only for Nap and ReadWhileRocking).
        static bool RkDrop(InteractionQueue q, InteractionInstance entry)
        {
            Sim sim = entry.InstanceActor as Sim;
            Posture p = sim != null ? sim.Posture : null;
            if (p == null || p.GetType() != sRkPosture || p.Container != entry.Target) return false;
            InteractionInstance head = q.GetHeadInteraction();
            if (head == null || head.GetType() != sRkRock || !(bool)sCksActive.GetValue(q)) return false;
            int[] c = PatchCounters();
            c[kRkSeen]++;
            InteractionInstance n = q.GetNextInteraction();
            int next = CancelKeepSeatCore.kNextNone;
            if (n != null)
                next = !n.Cancelled && n.PosturePreconditions != null && n.Target != null && !n.Target.HasBeenDestroyed
                    && p.Satisfies(n.PosturePreconditions, n.Target, p.GetRequiredCheck()) ? CancelKeepSeatCore.kNextSatisfied : CancelKeepSeatCore.kNextOther;
            int d = CancelKeepSeatCore.RockDecide(next, IsPlayerSim(sim), ShortcutOn("rockkeep"), ShortcutOn("rockkeephh"));
            if (d == CancelKeepSeatCore.kKeep) { c[kRkDrop]++; return true; }
            if (d == CancelKeepSeatCore.kWould) c[kRkWould]++; else c[kRkKept]++;
            return false;
        }

        // CancelKeepSeatCheck("result"): one log line per fix (DiagLine, read by queue logRequire in ts3native.log), each
        // "<sw> result (switch on|off): would <slot>=n, fixed <slot>=n, errors <slot>=n, ...; hh on|off". "would" = the case
        // was seen with the switch for that Sim's scope off (EA's push went through); "fixed" = the push was dropped. The
        // errors slot is shared by the three fixes (one hook). Forced repros: cancelkeepseat-force, standdedupe-force,
        // rockkeep-force (tools/harness/queues/force-pr924-1221.json).
        public static string CancelKeepSeatCheck(string what)
        {
            int[] c = PatchCounters();
            if (what != "result") return "cancelkeepseat <result>: hook " + (sCksReady ? "installed" : "not installed");
            string a = "cancelkeepseat result (switch " + (ShortcutOn("cancelkeepseat") ? "on" : "off") + "): would " + kCksWould + "=" + c[kCksWould]
                + ", fixed " + kCksKept + "=" + c[kCksKept] + ", errors " + kCksErrors + "=" + c[kCksErrors] + ", seen " + kCksSeen + "=" + c[kCksSeen]
                + ", needs other " + kCksOther + "=" + c[kCksOther] + ", empty queue " + kCksEmpty + "=" + c[kCksEmpty] + ", loose " + kCksLoose + "=" + c[kCksLoose]
                + "; hh " + (ShortcutOn("cancelkeepseathh") ? "on" : "off");
            string b = "standdedupe result (switch " + (ShortcutOn("standdedupe") ? "on" : "off") + "): would " + kSddWould + "=" + c[kSddWould]
                + ", fixed " + kSddDrop + "=" + c[kSddDrop] + ", errors " + kCksErrors + "=" + c[kCksErrors] + ", seen " + kSddSeen + "=" + c[kSddSeen]
                + "; hh " + (ShortcutOn("standdedupehh") ? "on" : "off");
            string r = "rockkeep result (switch " + (ShortcutOn("rockkeep") ? "on" : "off") + "): would " + kRkWould + "=" + c[kRkWould]
                + ", fixed " + kRkDrop + "=" + c[kRkDrop] + ", errors " + kCksErrors + "=" + c[kCksErrors] + ", seen " + kRkSeen + "=" + c[kRkSeen]
                + ", kept " + kRkKept + "=" + c[kRkKept] + "; hh " + (ShortcutOn("rockkeephh") ? "on" : "off");
            DiagLine(a); DiagLine(b); DiagLine(r);
            return a + "\n" + b + "\n" + r;
        }

        public class CksQueueHook
        {
            public bool AddNextHook(InteractionInstance entry)
            {
                // cheap gate: a type test; only Stand and the rocking chair's get-up go further
                if (sCksReady && entry != null)
                {
                    try
                    {
                        InteractionQueue q = (InteractionQueue)(object)this;
                        if (entry is Stand)
                        {
                            if (entry.Hidden && CksDrop(q, entry)) return false;  // EA's callers ignore the result
                            if (SddDrop(q, entry)) return false;
                        }
                        else if (sRkGetOut != null && entry.GetType() == sRkGetOut && RkDrop(q, entry)) return false;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kCksErrors]++; }
                }
                return AddNextOrig(entry);
            }
            public bool AddNextOrig(InteractionInstance entry) { return false; } // receives InteractionQueue.AddNext's original body
        }
    }
}
