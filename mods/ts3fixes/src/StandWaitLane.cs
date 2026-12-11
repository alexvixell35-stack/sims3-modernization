using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // standwaitlane / standwaitlanehh (docs/686 §7c, 2026-12-11, default off, built from code, NOT RUN). Behaviour fix for the
    // bathroom-door lane-end deadlock of the Collins IP soak (phase-20261210-2303): Sims leaving a bathroom and Sims waiting to
    // enter stand on the two lane ends of its door; each one's stand-and-wait replans fail "destination portal locked" with
    // no lock answering, for 20-22 sim-min, and standwaitfix does nothing:
    //   - the plan names no blocker (blocker None), and the other Sim stands ~1.4 m away on the far lane end, outside
    //     standwaitfix's 0.6 m (goal) and 0.5 m (self) radii: no push, and the mutual rule never sees the pair;
    //   - its people-free pass plan fails the same way [verified native, LadderFoot.cs header: a standing Sim's footprint is in
    //     the routing cells the lane-end test 0x6338A0 reads, for every plan];
    //   - yield needs a push request that nobody sends.
    // [verified, decompiled] EA's own door rule for that spot: Door / NonAnimatedDoor.DoAdditionalLaneChecks pushes the Sims
    // within 0.5 m of the lane's two slots that are not routing (RoutingComponent.PushSimsStatic, the game's push distances),
    // but only when a Sim arrives at the door after a plan that succeeded, which here never happens. A routing Sim is pushed
    // by the game's mid-route push (SimRoutingComponent.RequestMidRoutePush), which standwaitfix's yield honours.
    // Fix: in that cycle shape (StandWaitLaneCore.Applies) the Sims on the lane ends of the door nearest the waiter (else its
    // goal) join the cycle's blockers, so standwaitfix's own rules decide: pushed with the game's push, except Sims out of
    // scope or unpushable; in a mutual wait only the outranked Sim is pushed and yields, the other walks on. A lane holder is
    // pushed even when it is the waiter's social partner (the door's rule does not spare partners). Never taken: a Sim of a
    // privacy situation (a bathroom in use stays as EA's privacy rule has it), a Sim on a player's order, a Sim that is walking
    // through. No teleport, no lock opened (a door the plan locked, or any locked callback answer in the wait, keeps EA's wait).
    // Needs standwaitfix (and standwaitfixhh for household waiters); household and selected Sims, as waiter or as the Sim
    // asked to step aside, need standwaitlanehh too (acts only with standwaitlane). No hook of its own: it runs in
    // standwaitfix's cycle hook. Off = compare mode: counted and named on the standwait line, nothing pushed.
    // Counters 6040-6043 (docs/registry.md fixes-6040). Check: StandWaitLaneCheck.
    public static partial class Fixes
    {
        const int kSwnCycles = 6040 /* cycles with lane holders named (on) */, kSwnWould = 6041, kSwnRefused = 6042, kSwnErrors = 6043;
        const float kSwnLaneRadius = 0.5f;  // Door.DoAdditionalLaneChecks
        static FieldInfo sSwnLotHandlers;
        static bool sSwnLooked;

        // Called by SwfBlockers before it fills the blocker records. Adds the lane holders (Lane = true) when the switch is
        // on for this waiter; else counts what it would have added. Returns the new count.
        static int SwnLaneHolders(SwfState st, Sim sim, Route path, RoutePlanResult res, bool fixOn, int n)
        {
            if (st == null || res.mType != RoutePlanResultType.FailedBecauseDestinationPortalLocked) return n;
            int[] c = PatchCounters();
            try
            {
                bool laneSw = ShortcutOn("standwaitlane");
                // the per-Sim record of locked answers (RouteCausePortal.cs) is kept only with one of these on; without it no
                // answer is seen at all, so the shape cannot be told from a real lock
                if (!laneSw && !ShortcutOn("routecauselog") && !ShortcutOn("standwaitlockway")) return n;
                RcpLast r;
                sRcpLast.TryGetValue(sim.ObjectId.Value, out r);
                int lockedDoors = sim.SimRoutingComponent != null ? sim.SimRoutingComponent.LockedDoorsDuringPlan.Count : 1;
                float d;
                GameObject door = RclNearestPortal(sim.Position, out d);
                if (!(door is Door || door is NonAnimatedDoor))
                {
                    Vector3 dest = path.GetApproximateOriginalDestination();
                    door = dest != Vector3.Invalid && dest != Vector3.Origin ? RclNearestPortal(dest, out d) : null;
                }
                if (!StandWaitLaneCore.Applies(true, lockedDoors, !RcpNoAnswerInWait(r, st.StartTick), door is Door || door is NonAnimatedDoor)) return n;
                bool on = fixOn && laneSw && SwfInScope(sim, ShortcutOn("standwaitfixhh") && ShortcutOn("standwaitlanehh"));
                st.LaneDoor = door.GetType().Name + " 0x" + door.ObjectId.Value.ToString("X");
                PortalComponent pc = door.PortalComponent;
                uint lanes = pc.GetNumLanes();
                int taken = 0;
                for (uint i = 0; i < lanes && i < 4; i++)
                {
                    Slot[] ss = pc.GetSlotsForLaneIndex(i);
                    if (ss == null || ss.Length == 0) continue;
                    for (int e = 0; e < 2; e++)
                        foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(door.GetPositionOfSlot(ss[e == 0 ? 0 : ss.Length - 1]), kSwnLaneRadius))
                        {
                            if (s == null || s.HasBeenDestroyed || s.SimDescription == null) continue;
                            int k = StandWaitLaneCore.Holder(s == sim, SwnWalking(s), SwnPlayerOrder(s), SwnInPrivacy(s));
                            if (k == StandWaitLaneCore.kSelf) continue;
                            if (k != StandWaitLaneCore.kTake)
                            {
                                c[kSwnRefused]++;
                                SwnNote(st, s.FullName + " (" + StandWaitLaneCore.kHolderNames[k] + ")");
                                continue;
                            }
                            SwnNote(st, s.FullName);
                            taken++;
                            if (!on) continue;
                            n = SwfAdd(sim, s, false, n);
                            for (int b = 0; b < n; b++) if (sSwfCand[b] == s) sSwfBlk[b].Lane = true;
                        }
                }
                if (taken == 0) return n;
                if (on) { c[kSwnCycles]++; st.LaneCycles++; }
                else { c[kSwnWould]++; st.LaneWould++; }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSwnErrors]++; }
            return n;
        }

        static void SwnNote(SwfState st, string w)
        {
            if (st.LaneWho.Length < 120 && st.LaneWho.IndexOf(w, StringComparison.Ordinal) < 0) st.LaneWho += (st.LaneWho.Length > 0 ? "; " : "") + w;
        }

        // routing and not itself in a blocked stand-and-wait: it is passing through (the door's own rule skips routing Sims)
        static bool SwnWalking(Sim s)
        {
            if (!s.IsRouting) return false;
            SwfState o;
            return !(sSwf.TryGetValue(s.ObjectId.Value, out o) && o.RunBlocked > 0);
        }

        // the running (else head) interaction is the player's order
        static bool SwnPlayerOrder(Sim s)
        {
            if (s.InteractionQueue == null) return false;
            InteractionInstance ia = s.CurrentInteraction ?? s.InteractionQueue.GetHeadInteraction();
            return ia != null && !ia.Autonomous && ia.GetPriority().Level >= InteractionPriorityLevel.UserDirected;
        }

        // the Sim of a privacy situation subscribed to its lot's portal event (how EA finds them, Lot.GetRoomPrivacySituations)
        static bool SwnInPrivacy(Sim s)
        {
            Lot lot = s.LotCurrent;
            if (lot == null || !lot.HasPrivacySituation) return false;
            if (!sSwnLooked)
            {
                sSwnLooked = true;
                sSwnLotHandlers = typeof(Lot).GetField("mOnPortalPathPlanHandler", BindingFlags.NonPublic | BindingFlags.Instance);
            }
            Delegate dl = sSwnLotHandlers != null ? sSwnLotHandlers.GetValue(lot) as Delegate : null;
            if (dl == null) return true;  // unreadable: count it as in one (never empty a bathroom on a guess)
            foreach (Delegate h in dl.GetInvocationList())
            {
                PrivacySituation p = h.Target as PrivacySituation;
                if (p != null && (p.SyncTarget == s || p.SimIsInPrivacySituation(s))) return true;
            }
            return false;
        }

        // standwait line part
        static string SwnEnd(SwfState st)
        {
            if (st.LaneWho.Length == 0) return "";
            return ", lane ends of " + st.LaneDoor + ": " + st.LaneWho + (st.LaneCycles > 0 ? ", standwaitlane on: named in " + st.LaneCycles + " cycles"
                : st.LaneWould > 0 ? ", standwaitlane off: would push in " + st.LaneWould + " cycles" : ", none taken");
        }

        // StandWaitLaneCheck run: the rules with controls (read-only). result: the counters.
        public static object StandWaitLaneCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "standwaitlane (switch " + (ShortcutOn("standwaitlane") ? "on" : "off") + ", household " + (ShortcutOn("standwaitlanehh") ? "on" : "off")
                + "): cycles with lane holders named (standwaitfix decides the push) " + c[kSwnCycles] + ", would " + c[kSwnWould] + ", holders refused " + c[kSwnRefused] + ", errors " + c[kSwnErrors];
            if (what == "result") return counters;
            if (what != "run") return "standwaitlane <run|result>";
            // bug case: the Collins shape, two waiters each on the other's lane end, equal rank: exactly one is pushed
            StandWaitCore.Blocker[] b = new StandWaitCore.Blocker[1];
            bool[] push = new bool[1];
            int rank = StandWaitCore.Rank(1, false);
            b[0] = new StandWaitCore.Blocker { Id = 2, Rank = rank, Pushable = true, InScope = true, Partner = true, Waiting = true, NamedMe = true, Lane = true };
            StandWaitCore.Decision dA = StandWaitCore.Decide(false, false, rank, 1, b, 1, push);
            b[0].Id = 1;
            StandWaitCore.Decision dB = StandWaitCore.Decide(false, false, rank, 2, b, 1, push);
            bool bug = dA.Pushes + dB.Pushes == 1 && dA.Withheld + dB.Withheld == 1;
            bool ctlShape = StandWaitLaneCore.Applies(true, 0, false, true) && !StandWaitLaneCore.Applies(true, 1, false, true)
                && !StandWaitLaneCore.Applies(true, 0, true, true) && !StandWaitLaneCore.Applies(true, 0, false, false) && !StandWaitLaneCore.Applies(false, 0, false, true);
            bool ctlHolder = StandWaitLaneCore.Holder(false, false, false, true) == StandWaitLaneCore.kPrivacy
                && StandWaitLaneCore.Holder(false, false, true, false) == StandWaitLaneCore.kPlayerOrder
                && StandWaitLaneCore.Holder(false, true, false, false) == StandWaitLaneCore.kWalking
                && StandWaitLaneCore.Holder(false, false, false, false) == StandWaitLaneCore.kTake;
            b[0] = new StandWaitCore.Blocker { Id = 2, Rank = rank, Pushable = true, InScope = true, Partner = true };
            bool ctlPartner = StandWaitCore.Decide(false, false, rank, 1, b, 1, push).Pushes == 0;  // not a lane holder: partner spared as before
            bool controls = ctlShape && ctlHolder && ctlPartner;
            return "standwaitlane check: two waiters on each other's lane end, one pushed=" + bug + "; controls: shape (door lock, callback answer, not a door)="
                + ctlShape + ", holders (privacy, player order, walking)=" + ctlHolder + ", partner off the lane spared=" + ctlPartner + "; controls ok=" + controls + "; " + counters;
        }
    }
}
