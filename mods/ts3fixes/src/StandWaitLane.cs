using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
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
    //
    // standwaitlaneclip / standwaitlanecliphh (docs/686 §7d, 2026-12-11, default off, built from code, NOT RUN). The IP soak
    // lnsoak1211 with standwaitlane on: Omar (13 pushes) and Rosemarie (9) still stood 21.1 sim-min, Martina (0 pushes)
    // 23.7. Per-cycle routecause/routefail lines: the holders (Cristobel, then Martina) never left the bathroom doorway
    // (932.3-932.4,58.0,1202.5 before, during and after each wait); no replan failed for any other reason. [verified,
    // decompiled] RoutingComponent.PushSimsStatic, the push standwaitfix asks for, drops a Sim in a conversation and queues
    // BePushed for a standing Sim only when it runs no interaction (or one of three IBePushedCanCancel objects'); only a
    // routing Sim gets the mid-route push. Cristobel was Omar's social target; Martina stood in her own social, whose
    // plans out of the bathroom kept failing. "pushed N" counted asks, none was taken. Martina's 0: the lane rule read only
    // the door nearest her (a French door, nobody on it) and never the goal's door where Rosemarie stood; both are read now.
    // Fix: after StandWaitLaneCore.kClipAfterCycles blocked cycles in a row with a holder named (the earlier ones pushed),
    // the waiter is set on a free spot just beyond the door (the far lane end, else a little further in or to a side; same
    // room; no Sim within 0.5 m; no crib; routable) and its route is planned again: clipping at a portal is at once. Never:
    // through a door or into a room the player locked against it, into a room with a privacy situation that holds for it,
    // when its walk is to a Sim on the lane ends (passing it helps nothing; Omar's social), from more than 2 m, or when its
    // goal is not beyond the door. Holders are never moved by it, a player's order is never redirected (the waiter goes
    // on with its own walk). Household and selected waiters need standwaitlanecliphh. Off = compare mode ("would clip").
    // Counters 6044-6047 (fixes-6044). The standwait line is cut at 470 characters: a "standwaitlane:" line of its own
    // carries the door, holders (interaction, position), pushes taken and the clip.
    //
    // standwaitlanesocial / standwaitlanesocialhh (docs/686 §7e, default off, needs standwaitlaneclip). lnsoak1211 Omar:
    // his social's walk was to Cristobel standing in the bathroom doorway, so the clip kept it ("a walk to a lane holder").
    // [verified, decompiled SocialInteraction] a plain social's starter walks to a ring round its partner limited to the
    // partner's room (SocialRouteA / RouteSimsToSocial, SetValidRooms with the partner's RoomId); the partner waits in its
    // SocialInteractionB. When that room lies beyond the door, passing the door does bring the starter to its goal: the
    // clip takes the case (SwnSocialClip, StandWaitLaneCore.Social / ClipSocial). Not a jig social, not a subclass, not a
    // holder that is not its waiting partner. Counters 6048-6050 (fixes-6048).
    public static partial class Fixes
    {
        const int kSwnCycles = 6040 /* cycles with lane holders named (on) */, kSwnWould = 6041, kSwnRefused = 6042, kSwnErrors = 6043,
            kSwnClipped = 6044 /* standwaitlaneclip: waiters clipped through */, kSwnClipWould = 6045, kSwnClipRefused = 6046, kSwnClipPlanFailed = 6047 /* plans from the spot that failed (no clip) */,
            kSwnSocClipped = 6048 /* standwaitlanesocial: starters clipped to a partner's room beyond */, kSwnSocWould = 6049, kSwnSocKept = 6050;  // 6051 spare
        const float kSwnLaneRadius = 0.5f;  // Door.DoAdditionalLaneChecks
        static FieldInfo sSwnLotHandlers;
        static bool sSwnLooked;
        static string sSwnLast = "";

        static bool SwnIsDoor(GameObject o) { return o is Door || o is NonAnimatedDoor; }

        // Called by SwfBlockers before it fills the blocker records. Adds the lane holders (Lane = true) when the switch is
        // on for this waiter; else counts what it would have added. Returns the new count. Both the door nearest the waiter
        // and the door nearest its goal are read (lnsoak1211: Martina stood 0.5 m from a French door with nobody on its lane
        // ends while the holder stood on the goal's door, 3 m on; reading only the nearer door named nobody for 23.7 sim-min).
        static int SwnLaneHolders(SwfState st, Sim sim, Route path, RoutePlanResult res, bool fixOn, int n)
        {
            if (st == null) return n;
            if (res.mType != RoutePlanResultType.FailedBecauseDestinationPortalLocked) { st.LaneRun = 0; return n; }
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
                GameObject atSim = RclNearestPortal(sim.Position, out d);
                Vector3 dest = path.GetApproximateOriginalDestination();
                bool hasDest = dest != Vector3.Invalid && dest != Vector3.Origin;
                GameObject atGoal = hasDest ? RclNearestPortal(dest, out d) : null;
                if (!SwnIsDoor(atSim)) atSim = null;
                if (!SwnIsDoor(atGoal) || atGoal == atSim) atGoal = null;
                if (!StandWaitLaneCore.Applies(true, lockedDoors, !RcpNoAnswerInWait(r, st.StartTick), atSim != null || atGoal != null)) { st.LaneRun = 0; return n; }
                bool on = fixOn && laneSw && SwfInScope(sim, ShortcutOn("standwaitfixhh") && ShortcutOn("standwaitlanehh"));
                st.LaneOn = on;
                if (hasDest) st.LaneGoal = V(dest);
                int taken = 0;
                GameObject named = null;
                for (int k = 0; k < 2; k++)
                {
                    GameObject door = k == 0 ? atSim : atGoal;
                    if (door == null) continue;
                    int t = SwnScanDoor(st, sim, door, on, c, ref n);
                    if (t > 0 && named == null) named = door;
                    taken += t;
                }
                if (named == null && st.LaneDoorId == 0) named = atSim ?? atGoal;
                if (named != null)
                {
                    st.LaneDoor = named.GetType().Name + " 0x" + named.ObjectId.Value.ToString("X");
                    st.LaneDoorId = named.ObjectId.Value;
                }
                if (taken == 0) { st.LaneRun = 0; return n; }
                st.LaneRun++;
                if (st.LaneRun > st.LaneRunMax) st.LaneRunMax = st.LaneRun;
                if (on) { c[kSwnCycles]++; st.LaneCycles++; }
                else { c[kSwnWould]++; st.LaneWould++; }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSwnErrors]++; }
            return n;
        }

        // The Sims within the door's 0.5 m of each lane end; returns how many were taken (added as blockers when on).
        static int SwnScanDoor(SwfState st, Sim sim, GameObject door, bool on, int[] c, ref int n)
        {
            PortalComponent pc = door.PortalComponent;
            if (pc == null) return 0;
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
                            SwnNote(st, s, StandWaitLaneCore.kHolderNames[k]);
                            continue;
                        }
                        SwnNote(st, s, null);
                        taken++;
                        if (!on) continue;
                        n = SwfAdd(sim, s, false, n);
                        for (int b = 0; b < n; b++) if (sSwfCand[b] == s) sSwfBlk[b].Lane = true;
                    }
            }
            return taken;
        }

        // Once per holder and wait: name, what it does and where it stands (the evidence a soak line needs).
        static void SwnNote(SwfState st, Sim s, string refused)
        {
            if (st.LaneWho.Length >= 200 || st.LaneWho.IndexOf(s.FullName, StringComparison.Ordinal) >= 0) return;
            st.LaneWho += (st.LaneWho.Length > 0 ? "; " : "") + s.FullName + " (" + (refused ?? SwfIa(s)) + " at " + V(s.Position) + ")";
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

        // After standwaitfix pushed: whether each lane holder took the push (a BePushed queued or a mid-route push running).
        static void SwnPushed(SwfState st, bool lane, bool taken)
        {
            if (!lane) return;
            if (taken) st.LaneTaken++;
            else st.LaneNotTaken++;
        }

        // The lane of the door whose near end is closest to p: near and far end positions.
        static bool SwnLaneOf(GameObject door, Vector3 p, out Vector3 near, out Vector3 far)
        {
            near = far = Vector3.Invalid;
            PortalComponent pc = door.PortalComponent;
            if (pc == null) return false;
            float best = float.MaxValue;
            uint lanes = pc.GetNumLanes();
            for (uint i = 0; i < lanes && i < 4; i++)
            {
                Slot[] ss = pc.GetSlotsForLaneIndex(i);
                if (ss == null || ss.Length == 0) continue;
                Vector3 a = door.GetPositionOfSlot(ss[0]), b = door.GetPositionOfSlot(ss[ss.Length - 1]);
                float da = (a - p).Length(), db = (b - p).Length();
                if (Math.Min(da, db) >= best) continue;
                best = Math.Min(da, db);
                near = da <= db ? a : b;
                far = da <= db ? b : a;
            }
            return best < float.MaxValue;
        }

        // The waiter's interaction is a walk to a Sim that stands on a lane end of the door (Omar's social with Cristobel in
        // the doorway, lnsoak1211): clipping past that Sim does not bring the waiter to it.
        static bool SwnWalkToHolder(Sim sim, GameObject door)
        {
            InteractionInstance ia = sim.CurrentInteraction;
            Sim t = ia != null ? ia.Target as Sim : null;
            if (t == null || t.HasBeenDestroyed) return false;
            PortalComponent pc = door.PortalComponent;
            uint lanes = pc.GetNumLanes();
            for (uint i = 0; i < lanes && i < 4; i++)
            {
                Slot[] ss = pc.GetSlotsForLaneIndex(i);
                if (ss == null || ss.Length == 0) continue;
                if ((door.GetPositionOfSlot(ss[0]) - t.Position).Length() < kSwnLaneRadius
                    || (door.GetPositionOfSlot(ss[ss.Length - 1]) - t.Position).Length() < kSwnLaneRadius) return true;
            }
            return false;
        }

        // A free spot beyond the far lane end: same lot and room as that end, no Sim within kClipFree, no crib, routable.
        static bool SwnSpot(Sim sim, Lot lot, int room, Vector3 near, Vector3 far, out Vector3 spot)
        {
            spot = Vector3.Invalid;
            Route probe = null;
            for (int i = 0; i < StandWaitLaneCore.SpotCount; i++)
            {
                float x, z;
                if (!StandWaitLaneCore.Spot(i, far.x, far.z, far.x - near.x, far.z - near.z, out x, out z)) return false;
                Vector3 p = new Vector3(x, far.y, z);
                LotLocation loc = LotLocation.Invalid;
                bool sameRoom = LotManager.GetLot(World.GetLotLocation(p, ref loc)) == lot && loc != LotLocation.Invalid && loc.mRoom == room;
                bool onSim = false;
                if (sameRoom)
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(p, StandWaitLaneCore.kClipFree))
                        if (s != null && s != sim && !s.HasBeenDestroyed) { onSim = true; break; }
                float fromStart = (p - sim.Position).Length();
                if (!StandWaitLaneCore.SpotOk(sameRoom, onSim, sameRoom && !onSim && SwfCribNear(p), fromStart, true)) continue;
                if (probe == null) probe = sim.CreateRoute();
                if (!StandWaitLaneCore.SpotOk(true, false, false, fromStart, probe.IsPointRoutable(p))) continue;
                spot = p;
                return true;
            }
            return false;
        }

        // standwaitlaneclip (docs/686 §7d), off by default. A blocked cycle after standwaitfix's yield and pass and
        // standwaitdead had their turn, before the push: once the lane holders outlasted kClipAfterCycles cycles in a row
        // (each one pushed first), the waiter is set on a free spot beyond the door and its route planned again. True = the
        // handler's exit with "follow the path".
        static bool SwnClip(SwfState st, object action, Sim sim, Route path, int[] c)
        {
            bool due = StandWaitLaneCore.ClipDue(st.LaneRun, st.LaneClipCycle > 0) || NpzLaneClipDue(sim, st.LaneRun, st.LaneClipCycle > 0);  // nearportalclip (docs/2012 rule 4): at the 1st held cycle
            if (!due || st.LaneDoorId == 0 || !StandWaitLaneCore.PlanLeft(st.LaneClipPlanFails)) return false;
            GameObject door = GameObject.GetObject(new ObjectGuid(st.LaneDoorId)) as GameObject;
            Vector3 near, far;
            if (door == null || door.HasBeenDestroyed || !SwnIsDoor(door) || !SwnLaneOf(door, sim.Position, out near, out far)) return false;
            st.LaneSocial = false;  // review r6 F8: only this cycle's standwaitlanesocial answer makes the clip a social one (6048)
            // review r6 F4: laneidlenudge first. A holder with a fresh mark of this waiter steps off at its next idle (or just
            // began to): the clip waits for that (bounded by LaneIdleCore.kNoIdleMin per mark and per step).
            if (LinHoldsClip(sim))
            {
                if (st.LaneClipWhy < 0) c[kSwnClipRefused]++;
                st.LaneClipWhy = StandWaitLaneCore.kClipNudge;
                return false;
            }
            Vector3 goal = path.GetApproximateOriginalDestination();
            bool hasGoal = goal != Vector3.Invalid && goal != Vector3.Origin;
            CommonDoor cd = door as CommonDoor;
            bool locked = cd != null && cd.LockType != CommonDoor.tLock.Anybody && !cd.IsAllowedThrough(sim);
            LotLocation loc = LotLocation.Invalid;
            Lot lot = LotManager.GetLot(World.GetLotLocation(far, ref loc));
            int room = loc != LotLocation.Invalid ? loc.mRoom : -1;
            int all = 0, locking = 0;
            string who = "";
            if (lot != null && room >= 0)
            {
                locked = locked || HhDoorLockedAgainst(sim, lot, room);
                SwlRoom(sim, lot, room, true, ref all, ref locking, ref who);
            }
            float nearDist = (sim.Position - near).Length();
            float farToGoal = hasGoal ? (goal - far).Length() : float.MaxValue, nearToGoal = hasGoal ? (goal - near).Length() : 0f;
            bool toHolder = SwnWalkToHolder(sim, door);
            int why = StandWaitLaneCore.Clip(locked, locking > 0, toHolder, nearDist, farToGoal, nearToGoal, true);
            if (toHolder && why == StandWaitLaneCore.kClipToHolder) why = SwnSocialClip(st, sim, door, near, room, locked, locking > 0, nearDist, why, c);
            Vector3 spot = Vector3.Invalid;
            if (why == StandWaitLaneCore.kClipOk && (lot == null || room < 0 || !SwnSpot(sim, lot, room, near, far, out spot)))
                why = StandWaitLaneCore.kClipNoSpot;
            if (why != StandWaitLaneCore.kClipOk)
            {
                if (st.LaneClipWhy < 0) c[kSwnClipRefused]++;
                st.LaneClipWhy = why;
                return false;
            }
            bool refusedBefore = st.LaneClipWhy >= 0;  // kSwnClipRefused is per wait: a failed plan after a refusal is not a second one
            st.LaneClipWhy = -1;
            bool on = ShortcutOn("standwaitlaneclip") && st.LaneOn && (!IsPlayerSim(sim) || ShortcutOn("standwaitlanecliphh"));
            if (!on)
            {
                if (st.LaneClipWould == 0) { st.LaneClipWould = st.Blocked; c[kSwnClipWould]++; }
                return false;
            }
            // plan from the spot first (socialdoor1211: Christopher clipped into the bathroom, then the sink's way was held by
            // the same holder and he waited there): only a spot the walk goes on from is a clip; else EA's wait stays
            if (!StandWaitCore.MayPlan(st.PlannedCycle, st.Cycles)) return false;  // one plan per cycle: the clip is due again next cycle
            st.PlannedCycle = st.Cycles;
            if (!path.PlanFromPoint(spot).Succeeded())
            {
                c[kSwnClipPlanFailed]++;
                st.LaneClipPlanFails++;
                if (!refusedBefore && st.LaneClipPlanFails == 1) c[kSwnClipRefused]++;
                st.LaneClipWhy = StandWaitLaneCore.kClipNoWay;
                return false;
            }
            Vector3 fwd = far - near;
            fwd.y = 0f;
            bool face = fwd.Length() > 0.01f;
            if (face) fwd.Normalize();
            st.LaneClipFrom = V(sim.Position);
            HhSnap(sim, spot, fwd, face, false);  // a portal: the clip is at once, as at stairs and ladders
            st.LaneClipCycle = st.Blocked;
            st.LaneClipAt = V(spot);
            c[kSwnClipped]++;
            if (st.LaneSocial) c[kSwnSocClipped]++;  // set by SwnSocialClip only when its answer let this clip through
            st.LaneClipPlanned = true;
            sSwfReturn.SetValue(action, RouteAction.ActionResult.ContinueAndFollowPath);
            sSwfElected.SetValue(action, true);
            return true;
        }

        // standwaitlanesocial (docs/686 §7e), off by default; needs standwaitlaneclip (the clip itself and its gates). The walk
        // to a lane holder is clipped when it is a plain social's walk to its waiting partner whose room (the ring's only room,
        // EA's SetValidRooms) lies beyond the door: then passing the door brings the starter to its goal. Lock, privacy, reach
        // and spot hold as for any clip. Returns the clip answer to use (kClipToHolder = kept as before).
        static int SwnSocialClip(SwfState st, Sim sim, GameObject door, Vector3 near, int farRoom, bool locked, bool privacy, float nearDist, int why, int[] c)
        {
            SocialInteractionA a = sim.CurrentInteraction as SocialInteractionA;
            bool starter = a != null && a.GetType() == typeof(SocialInteractionA);
            Sim p = starter ? a.Target as Sim : null;
            bool partner = false;
            int partnerRoom = -1, nearRoom = -1;
            if (p != null && !p.HasBeenDestroyed && p.InteractionQueue != null)
            {
                SocialInteractionB b = (p.InteractionQueue.TransitionInteraction ?? p.CurrentInteraction) as SocialInteractionB;
                partner = b != null && b.GetType() == typeof(SocialInteractionB) && b.Target == sim;
                partnerRoom = p.RoomId;
            }
            LotLocation loc = LotLocation.Invalid;
            if (World.GetLotLocation(near, ref loc) != 0UL && loc != LotLocation.Invalid) nearRoom = loc.mRoom;
            int soc = StandWaitLaneCore.Social(starter, starter && a.SocialJig != null, partner, partnerRoom, nearRoom, farRoom);
            if (soc != StandWaitLaneCore.kSocOk) return why;
            int whyS = StandWaitLaneCore.ClipSocial(locked, privacy, nearDist, true);
            if (whyS != StandWaitLaneCore.kClipOk)
            {
                if (st.LaneSocialWhy < 0) c[kSwnSocKept]++;
                st.LaneSocialWhy = whyS;
                return whyS;
            }
            // needs standwaitlaneclip and standwaitlane (plain switch cases for the proven-fixes parser; the base gates are here and in SwnClip)
            if (!(ShortcutOn("standwaitlanesocial") && ShortcutOn("standwaitlaneclip") && st.LaneOn && (!IsPlayerSim(sim) || ShortcutOn("standwaitlanesocialhh"))))
            {
                if (st.LaneSocialWould == 0) { st.LaneSocialWould = st.Blocked; c[kSwnSocWould]++; }
                return why;
            }
            st.LaneSocial = true;
            return whyS;
        }

        // standwait line part
        static string SwnEnd(SwfState st)
        {
            if (st.LaneWho.Length == 0) return "";
            return ", lane ends of " + st.LaneDoor + ": " + st.LaneWho + (st.LaneCycles > 0 ? ", standwaitlane on: named in " + st.LaneCycles + " cycles"
                : st.LaneWould > 0 ? ", standwaitlane off: would push in " + st.LaneWould + " cycles" : ", none taken");
        }

        // The standwait line is cut at the diag channel's 470 characters, which lost the lane part in every lnsoak1211 line:
        // a short line of its own, written with it (standwaitlog).
        static string SwnLine(SwfState st, Sim sim, string scope, string end, float elapsed)
        {
            string clip = st.LaneClipCycle > 0 ? "clipped cycle " + st.LaneClipCycle + " from " + st.LaneClipFrom + " to " + st.LaneClipAt + (st.LaneClipPlanned ? ", plan ok" : ", plan failed")
                : st.LaneClipWould > 0 ? "off: would clip cycle " + st.LaneClipWould
                : st.LaneClipWhy >= 0 ? "kept (" + StandWaitLaneCore.kClipNames[st.LaneClipWhy] + ")"
                : "not due";
            if (st.LaneSocial && st.LaneClipCycle > 0) clip += ", standwaitlanesocial: to the partner's room";
            else if (st.LaneSocialWould > 0) clip += ", standwaitlanesocial off: would clip cycle " + st.LaneSocialWould;
            else if (st.LaneSocialWhy >= 0) clip += ", standwaitlanesocial kept (" + StandWaitLaneCore.kClipNames[st.LaneSocialWhy] + ")";
            // "at": where the waiter stands at the wait's end (after a clip: the spot; the clip part names where it came from)
            return "standwaitlane: " + sim.FullName + scope + ", " + SwfIa(sim) + ": at " + V(sim.Position) + ", goal " + (st.LaneGoal.Length > 0 ? st.LaneGoal : "none")
                + ", end " + end + ", " + elapsed.ToString("0.0") + " sim-min, door " + st.LaneDoor + ", lane cycles " + (st.LaneCycles + st.LaneWould) + " (run " + st.LaneRunMax
                + "), holder pushes taken " + st.LaneTaken + " of " + (st.LaneTaken + st.LaneNotTaken) + ", clip " + clip + "; holders " + st.LaneWho;
        }

        // StandWaitLaneCheck run: the rules with controls (read-only). result: the counters and the last lane line.
        // ends:<first last>: the lane ends of the door nearest that Sim and who stands on them (a repro's setup gate).
        public static object StandWaitLaneCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "standwaitlane (switch " + (ShortcutOn("standwaitlane") ? "on" : "off") + ", household " + (ShortcutOn("standwaitlanehh") ? "on" : "off")
                + "): cycles with lane holders named (standwaitfix decides the push) " + c[kSwnCycles] + ", would " + c[kSwnWould] + ", holders refused " + c[kSwnRefused] + ", errors " + c[kSwnErrors]
                + "; standwaitlaneclip (switch " + (ShortcutOn("standwaitlaneclip") ? "on" : "off") + ", household " + (ShortcutOn("standwaitlanecliphh") ? "on" : "off")
                + "): clipped " + c[kSwnClipped] + " (no way on from the spot " + c[kSwnClipPlanFailed] + "), would clip " + c[kSwnClipWould] + ", kept " + c[kSwnClipRefused]
                + "; standwaitlanesocial (switch " + (ShortcutOn("standwaitlanesocial") ? "on" : "off") + ", household " + (ShortcutOn("standwaitlanesocialhh") ? "on" : "off")
                + "): clipped " + c[kSwnSocClipped] + ", would " + c[kSwnSocWould] + ", kept " + c[kSwnSocKept];
            if (what == "result") return counters + "; last: " + (sSwnLast.Length > 0 ? sSwnLast : "none");
            if (what != null && what.StartsWith("ends:", StringComparison.Ordinal)) return SwnEndsOf(what.Substring(5).Trim());
            if (what != "run") return "standwaitlane <run|result|ends:<Sim name>>";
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
            // standwaitlaneclip: the soak case (1 m from the door, goal beyond, a free spot) clips; locks, privacy, a walk to
            // the holder, distance, the wrong side and no spot keep the wait; the clip is due only after the push cycles
            bool clip = StandWaitLaneCore.Clip(false, false, false, 1f, 1f, 2f, true) == StandWaitLaneCore.kClipOk
                && StandWaitLaneCore.ClipDue(StandWaitLaneCore.kClipAfterCycles, false);
            bool ctlClip = StandWaitLaneCore.Clip(true, false, false, 1f, 1f, 2f, true) == StandWaitLaneCore.kClipLock
                && StandWaitLaneCore.Clip(false, true, false, 1f, 1f, 2f, true) == StandWaitLaneCore.kClipPrivacy
                && StandWaitLaneCore.Clip(false, false, true, 1f, 1f, 2f, true) == StandWaitLaneCore.kClipToHolder
                && StandWaitLaneCore.Clip(false, false, false, 3f, 1f, 2f, true) == StandWaitLaneCore.kClipFar
                && StandWaitLaneCore.Clip(false, false, false, 1f, 2f, 1f, true) == StandWaitLaneCore.kClipSide
                && StandWaitLaneCore.Clip(false, false, false, 1f, 1f, 2f, false) == StandWaitLaneCore.kClipNoSpot
                && !StandWaitLaneCore.ClipDue(StandWaitLaneCore.kClipAfterCycles - 1, false) && !StandWaitLaneCore.ClipDue(9, true)
                && !StandWaitLaneCore.SpotOk(true, false, false, 0.1f, true) && StandWaitLaneCore.SpotOk(true, false, false, 0.8f, true);
            // standwaitlanesocial: Omar's case (starter, partner in the doorway, her room beyond) clips; a jig social, a holder that
            // is not the waiting partner, her room on the waiter's side, a lock and the 2 m reach keep the wait
            bool soc = StandWaitLaneCore.Social(true, false, true, 15, 9, 15) == StandWaitLaneCore.kSocOk
                && StandWaitLaneCore.ClipSocial(false, false, 0.4f, true) == StandWaitLaneCore.kClipOk;
            bool ctlSoc = StandWaitLaneCore.Social(false, false, true, 15, 9, 15) == StandWaitLaneCore.kSocNotStarter
                && StandWaitLaneCore.Social(true, true, true, 15, 9, 15) == StandWaitLaneCore.kSocJig
                && StandWaitLaneCore.Social(true, false, false, 15, 9, 15) == StandWaitLaneCore.kSocNotPartner
                && StandWaitLaneCore.Social(true, false, true, 9, 9, 15) == StandWaitLaneCore.kSocNotBeyond
                && StandWaitLaneCore.ClipSocial(true, false, 0.4f, true) == StandWaitLaneCore.kClipLock
                && StandWaitLaneCore.ClipSocial(false, false, 2.5f, true) == StandWaitLaneCore.kClipFar;
            bool controls = ctlShape && ctlHolder && ctlPartner && ctlClip && ctlSoc;
            return "standwaitlane check: two waiters on each other's lane end, one pushed=" + bug + ", held lane clipped=" + clip + "; controls: shape (door lock, callback answer, not a door)="
                + ctlShape + ", holders (privacy, player order, walking)=" + ctlHolder + ", partner off the lane spared=" + ctlPartner
                + ", no clip (lock, privacy, to holder, far, side, no spot, early, twice, own place)=" + ctlClip + ", social clip=" + soc
                + ", no social clip (not a starter, jig, not the partner, room not beyond, lock, far)=" + ctlSoc + "; controls ok=" + controls + "; " + counters;
        }

        static string SwnEndsOf(string name)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.FullName != name) continue;
                float d;
                GameObject door = RclNearestPortal(s.Position, out d);
                if (!SwnIsDoor(door)) return "ends: " + name + " at " + V(s.Position) + ", no door within 2 m";
                System.Text.StringBuilder b = new System.Text.StringBuilder("ends: " + name + " (" + SwfIa(s) + ") at " + V(s.Position) + ", door");
                RclLaneEnds(b, null, s.Position);
                return b.ToString();
            }
            return "ends: no Sim " + name;
        }
    }
}
