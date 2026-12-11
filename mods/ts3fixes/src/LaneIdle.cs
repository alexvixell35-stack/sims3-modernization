using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // laneidlenudge / laneidlenudgehh (docs/686 §7f, 2026-12-11, default off, built from code, NOT RUN). One rule for every
    // Sim that stands still in an interaction on a door's lane end and so holds that door shut (readlane's story parent,
    // standwaitlane's holders, a social's waiting partner, a Sim waiting to join a conversation, TeachToWalk's adult).
    // [verified, decompiled] the game asks Sims on a lane end to step away only from Door.DoAdditionalLaneChecks (a Sim
    // arriving after a plan that succeeded) through RoutingComponent.PushSimsStatic, which drops a Sim in a conversation and
    // queues BePushed only for a Sim with no interaction (or an IBePushedCanCancel one): a Sim busy in place is never moved.
    // [verified bytes, docs/686 §7a] such a Sim's footprint fails the lane-end cell test of every plan through the door,
    // which answers FailedBecauseDestinationPortalLocked with no lock (no callback, no door locked during the plan).
    // Trigger (chosen over "every stationary start on a lane end"): that failed plan. RouteFailLog.RflPlan hands it to
    // LinPlanFailed, which marks the Sims within the door's 0.5 m of a lane end of the doors at the plan's start and goal
    // (RclNearestPortal, standwaitlane's door test). Cheaper: nothing runs until a plan really fails that way (a rare event),
    // where a start test would scan the lot's portals at every Sim.LoopIdle, which some wait loops call every tick
    // (Conversation.BeginJoin, SocialInteraction.ReceiveSocialInteraction). More robust: a Sim idling in a doorway nobody
    // needs is left alone, and the mark names the real blocked Sim (a sync partner coming to it may be stepped for).
    // Safe point: the marked Sim's next Sim.LoopIdle on its own task (LoopIdleHook.cs, before the idle): it walks to a free
    // spot of its own room 0.6-0.95 m away (EA's plan options as the game's push: SetValidRooms of its room, DoRouteFail
    // off), at least 0.75 m from every lane end, no Sim within 0.5 m, no crib, a planned walk of 1 m at most. Never through
    // the door (one room), never onto a Sim, never into a crib, never a teleport, nothing cancelled; the interaction goes on.
    // Not moved: a Sim walking, the Sim of a privacy situation, a Sim synced to a partner other than the blocked Sim (a jig
    // or social placement in progress), a Sim not standing, a Sim that stepped in the last 5 sim-min, household and selected
    // Sims without laneidlenudgehh. A player's order: only a shift under 0.5 m in its room (0.45 m ring, a walk < 0.5 m).
    // Reported, not moved: a marked Sim that never reaches an idle point (bound to an object slot: a mirror, a sink, a tub,
    // a bed's slot; or a wait loop with no LoopIdle) gets one "no idle point" line naming its interaction after 2 sim-min.
    // docs/704 §3 (2026-12-11, player log, laneplanclip's companion): an interaction whose target sits in an inventory (a
    // phone call) is not "at an object"; such a holder never reaches LoopIdle (Phone.Call waits on WaitForExitReason), so at
    // its mark it gets EA's door push forced out of the interaction at the blocked Sim's priority (LinPushInventory).
    // Off at load: nothing runs (one static test in each of the two existing hooks; no swap of its own). On at load and set
    // off later (an A/B arm): compare mode, "would step" counted, nobody moved.
    // Counters 6958-6965 (docs/registry.md fixes-6958). Check: LaneIdleCheck.
    public static partial class Fixes
    {
        const int kLinMarked = 6958, kLinStepped = 6959, kLinWould = 6960, kLinKept = 6961, kLinNoSpot = 6962,
            kLinNoIdle = 6963, kLinExempt = 6964, kLinErrors = 6965;
        const int kLinInvPushed = 9393, kLinInvRefused = 9394, kLinInvWould = 9395, kLinInvIdle = 9396;  // docs/704 §3: inventory-target holders
        const int kLinMaxMarks = 64, kLinMaxPlans = 4;

        sealed class LinMark
        {
            public float First, Last;
            public Vector3 End;
            public ulong Failer;
            public string FailerName;
            public bool Reported;
            public bool NoHold;  // made again after the holder's idle kept it: this mark does not hold the waiter's lane clip
        }

        static bool sLinOn;  // read once at load (ApplyLaneIdle): the steps run only when the switch was on then; the switches are read
                             // again at each step, so a switch set off later is compare mode (counted, nobody moved)
        static readonly Dictionary<ulong, LinMark> sLinDue = new Dictionary<ulong, LinMark>();
        static readonly Dictionary<ulong, float> sLinStepAt = new Dictionary<ulong, float>();
        static readonly Dictionary<ulong, float> sLinKeptAt = new Dictionary<ulong, float>();   // holder -> its last idle that did not step
        static readonly Dictionary<ulong, float> sLinStepFor = new Dictionary<ulong, float>();  // waiter -> the last step begun for it
        static readonly List<Vector3> sLinEnds = new List<Vector3>();
        static readonly LineCapCore sLinCap = new LineCapCore(20, 60000, 300);
        static string sLinLast = "";

        static void ApplyLaneIdle()
        {
            sLinOn = ShortcutOn("laneidlenudge");
            sLinDue.Clear();
            sLinStepAt.Clear();
            sLinKeptAt.Clear();
            sLinStepFor.Clear();
        }

        // standwaitlaneclip asks before it clips `waiter` through a door (StandWaitLane.SwnClip): true while a holder marked
        // for this waiter can still step off at its next idle, or began its step a moment ago (rule: LaneIdleCore.HoldClip).
        static bool LinHoldsClip(Sim waiter)
        {
            if (!sLinOn || !ShortcutOn("laneidlenudge")) return false;
            ulong id = waiter.ObjectId.Value;
            float now = LinNow(), first = -1f, t;
            bool marked = false;
            foreach (LinMark m in sLinDue.Values)
            {
                if (m.Failer != id || m.NoHold) continue;
                float age = now - m.First;
                if (!marked || age < first) first = age;
                marked = true;
            }
            return LaneIdleCore.HoldClip(true, marked, first, sLinStepFor.TryGetValue(id, out t) ? now - t : -1f);
        }

        static void LinKept(ulong holder, float now)
        {
            if (sLinKeptAt.Count >= 256) sLinKeptAt.Clear();
            sLinKeptAt[holder] = now;
        }

        static float LinNow() { return SimClock.ElapsedTime(TimeUnit.Minutes); }

        static void LinLine(string text)
        {
            sLinLast = text;
            if (sLinCap.Take(System.Environment.TickCount)) DiagLine("laneidlenudge: " + text);
        }

        // RouteFailLog.RflPlan, a failed plan of a Sim, switch on at load. Marks the lane holders of the doors at the start and goal.
        static void LinPlanFailed(ScriptCore.Route r, Sim sim, RoutePlanResult res)
        {
            if (res.mType != RoutePlanResultType.FailedBecauseDestinationPortalLocked || !RclNoDoorLock(sim)) return;
            int[] c = PatchCounters();
            try
            {
                float d;
                GameObject atSim = RclNearestPortal(sim.Position, out d);
                Vector3 goal = r.GetApproximateOriginalDestination();
                GameObject atGoal = goal != Vector3.Invalid && goal != Vector3.Origin ? RclNearestPortal(goal, out d) : null;
                if (!SwnIsDoor(atSim)) atSim = null;
                if (!SwnIsDoor(atGoal) || atGoal == atSim) atGoal = null;
                float now = LinNow();
                for (int k = 0; k < 2; k++)
                {
                    GameObject door = k == 0 ? atSim : atGoal;
                    PortalComponent pc = door != null ? door.PortalComponent : null;
                    if (pc == null) continue;
                    uint lanes = pc.GetNumLanes();
                    for (uint i = 0; i < lanes && i < 4; i++)
                    {
                        Slot[] ss = pc.GetSlotsForLaneIndex(i);
                        if (ss == null || ss.Length == 0) continue;
                        for (int e = 0; e < 2; e++)
                        {
                            Vector3 end = door.GetPositionOfSlot(ss[e == 0 ? 0 : ss.Length - 1]);
                            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(end, LaneIdleCore.kLaneRadius))
                                if (s != null && s != sim && !s.HasBeenDestroyed && s.SimDescription != null && !SwnWalking(s)) LinMarkSim(s, sim, end, now, c);
                        }
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kLinErrors]++; }
        }

        static void LinMarkSim(Sim s, Sim failer, Vector3 end, float now, int[] c)
        {
            ulong id = s.ObjectId.Value;
            LinMark m;
            if (sLinDue.TryGetValue(id, out m) && (m.End - end).Length() < 0.05f)
            {
                m.Last = now;
                m.Failer = failer.ObjectId.Value;
                m.FailerName = failer.FullName;
                // marked a while ago, still there, never idled: bound to its spot (an object slot, a loop with no idle)
                if (!m.Reported && now - m.First >= LaneIdleCore.kNoIdleMin)
                {
                    m.Reported = true;
                    c[kLinNoIdle]++;
                    LinLine("no idle point: " + s.FullName + " (" + ShlWho(s) + ", " + SwfIa(s) + ") on a lane end at " + V(s.Position) + " for "
                        + (now - m.First).ToString("0.0") + " sim-min, blocking " + failer.FullName + "; left as the game has it");
                    LhpFromIdle(s, failer);  // laneholderpush (LaneHolderPush.cs, docs/705): EA's push forced out of the loop
                }
                return;
            }
            if (sLinDue.Count >= kLinMaxMarks) sLinDue.Clear();
            float kept;
            bool noHold = sLinKeptAt.TryGetValue(id, out kept) && now - kept >= 0f && now - kept < LaneIdleCore.kCooldownMin;
            sLinDue[id] = new LinMark { First = now, Last = now, End = end, Failer = failer.ObjectId.Value, FailerName = failer.FullName, NoHold = noHold };
            c[kLinMarked]++;
            LinPushInventory(s, failer, now, c);
        }

        // the interaction's target sits in an inventory (a phone, a handheld): the Sim stands at no object (docs/704 §3)
        static bool LinInInventory(InteractionInstance ia)
        {
            GameObject t = ia != null ? ia.Target as GameObject : null;
            return t != null && !(t is Sim) && !t.HasBeenDestroyed && t.InInventory;
        }

        // docs/704 §3, a new mark: a holder whose push-relevant interaction targets an inventory object (Phone.Call never
        // reaches LoopIdle, so the idle step never runs) gets the door's own push (Door.DoAdditionalLaneChecks' call) forced
        // out of the interaction, at the blocked Sim's inherited priority (LaneIdleCore.PushDue; EA's queue takes it only for
        // a higher priority). Same gates as the idle step: NPC (household with laneidlenudgehh), standing, not walking, no
        // privacy, not a player's order, one per Sim per cooldown. The interaction ends as any interaction EA pushes out.
        static void LinPushInventory(Sim s, Sim failer, float now, int[] c)
        {
            InteractionInstance ia = s.InteractionQueue != null ? RoutingComponent.GetPushRelevantInteractionForSim(s) : null;
            if (!LinInInventory(ia)) return;
            Sim sync = s.SynchronizationTarget;
            bool synced = sync != null && s.SynchronizationLevel >= Sim.SyncLevel.Started && s.SynchronizationLevel < Sim.SyncLevel.Completed;
            float last;
            float since = sLinStepAt.TryGetValue(s.ObjectId.Value, out last) ? now - last : -1f;
            int step = LaneIdleCore.Decide(0f, true, s.IsRouting, SwnInPrivacy(s), IsPlayerSim(s), ShortcutOn("laneidlenudgehh"), synced, synced && sync == failer,
                s.Posture is Sim.StandingPosture, since, SwnPlayerOrder(s));
            step = LaneIdleCore.AtObject(step, true, false, true);
            if (!LaneIdleCore.PushDue(step, true)) return;
            string who = s.FullName + " (" + ShlWho(s) + ", " + SwfIa(s) + ") on a lane end at " + V(s.Position) + ", blocking " + failer.FullName;
            if (!ShortcutOn("laneidlenudge")) { c[kLinInvWould]++; LinLine("off: would push (interaction on an inventory object): " + who); return; }
            sLinStepAt[s.ObjectId.Value] = now;  // the cooldown: one push per Sim per kCooldownMin
            if (sLinStepAt.Count > 256) sLinStepAt.Clear();
            bool taken = RoutingComponent.PushSimsStatic(failer, new List<Sim> { s }, SimRoutingComponent.PushSimsAwayDistanceMin, SimRoutingComponent.PushSimsAwayDistanceMax,
                true, false, failer.InheritedPriority(), true);
            c[taken ? kLinInvPushed : kLinInvRefused]++;
            LinLine((taken ? "pushed (EA's door push, interaction on an inventory object): " : "push refused by EA's priority rule: ") + who);
        }

        // LoopIdleHook, before the idle, every Sim.LoopIdle. With no mark it is two tests.
        static void LinIdleBefore(Sim me)
        {
            if (!sLinOn || sLinDue.Count == 0) return;
            LinMark m;
            if (!sLinDue.TryGetValue(me.ObjectId.Value, out m) || Simulator.CurrentTask != me.ObjectId) return;  // another Sim's task (a sync's idle): wait for its own
            sLinDue.Remove(me.ObjectId.Value);
            int[] c = PatchCounters();
            int step;
            Vector3 p;
            float now;
            Lot lot;
            int room;
            try
            {
                now = LinNow();
                p = me.Position;
                lot = me.LotCurrent;
                room = me.RoomId;
                Sim sync = me.SynchronizationTarget;
                bool synced = sync != null && me.SynchronizationLevel >= Sim.SyncLevel.Started && me.SynchronizationLevel < Sim.SyncLevel.Completed;
                float last;
                float since = sLinStepAt.TryGetValue(me.ObjectId.Value, out last) ? now - last : -1f;
                step = LaneIdleCore.Decide(now - m.Last, LinNear(p, m.End) < LaneIdleCore.kLaneRadius, me.IsRouting, SwnInPrivacy(me), IsPlayerSim(me), ShortcutOn("laneidlenudgehh"),
                    synced, synced && sync.ObjectId.Value == m.Failer, me.Posture is Sim.StandingPosture, since, SwnPlayerOrder(me));
                InteractionInstance cur = me.CurrentInteraction;
                bool inv = LinInInventory(cur);
                step = LaneIdleCore.AtObject(step, cur != null, cur != null && cur.Target is Sim, inv);
                if (inv && (step == LaneIdleCore.kStep || step == LaneIdleCore.kStepNear)) c[kLinInvIdle]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kLinErrors]++; return; }
            string who = me.FullName + " (" + ShlWho(me) + ", " + SwfIa(me) + ") on a lane end at " + V(p) + ", blocking " + m.FailerName;
            LinKept(me.ObjectId.Value, now);  // until a step is done: a mark made again inside the cooldown does not hold the lane clip
            if (step == LaneIdleCore.kExempt) { c[kLinExempt]++; LinLine("exempt: " + who); return; }
            if (step != LaneIdleCore.kStep && step != LaneIdleCore.kStepNear)
            {
                c[kLinKept]++;
                if (step != LaneIdleCore.kStale && step != LaneIdleCore.kOffEnd) LinLine("kept (" + LaneIdleCore.kNames[step] + "): " + who);
                return;
            }
            bool near = step == LaneIdleCore.kStepNear;
            if (!ShortcutOn("laneidlenudge")) { c[kLinWould]++; LinLine("off: would step off" + (near ? " (under 0.5 m, player's order)" : "") + ": " + who); return; }
            Route r;
            Vector3 spot;
            int plans;
            try { r = LinPlan(me, lot, room, p, m.End, near, out spot, out plans); }
            catch (ResetException) { throw; }
            catch (Exception) { c[kLinErrors]++; return; }
            if (r == null) { c[kLinNoSpot]++; LinLine("kept, no free spot or short walk (" + plans + " plans): " + who); return; }
            sLinStepAt[me.ObjectId.Value] = now;
            if (sLinStepAt.Count > 256) sLinStepAt.Clear();
            if (sLinStepFor.Count >= 256) sLinStepFor.Clear();
            sLinStepFor[m.Failer] = now;
            bool ok = me.DoRoute(r);  // no catch round the walk: a reset must unwind the Sim's stack
            Vector3 at = me.Position;
            if (!ok || LinNear(at, m.End) < LaneIdleCore.kLaneRadius) { c[kLinNoSpot]++; LinLine("walk stopped on the lane end: " + who); return; }
            c[kLinStepped]++;
            LinLine((near ? "stepped under 0.5 m (player's order): " : "stepped off: ") + who + ", now at " + V(at));
        }

        // A plan to the first free candidate spot, or null. Same lot and room, kSpotClear from every lane end, no Sim near,
        // no crib, routable, planned within the room, walk short enough.
        static Route LinPlan(Sim me, Lot lot, int room, Vector3 p, Vector3 end, bool near, out Vector3 spot, out int plans)
        {
            spot = Vector3.Invalid;
            plans = 0;
            if (lot == null || lot.IsWorldLot || room < 0) return null;
            PrxLaneEnds(lot, p, sLinEnds);
            Route probe = null;
            for (int i = 0; i < LaneIdleCore.Count(near) && plans < kLinMaxPlans; i++)
            {
                float x, z;
                if (!LaneIdleCore.Candidate(i, near, p.x, p.z, end.x, end.z, out x, out z)) break;
                Vector3 c = new Vector3(x, p.y, z);
                LotLocation loc = LotLocation.Invalid;
                bool sameRoom = LotManager.GetLot(World.GetLotLocation(c, ref loc)) == lot && loc != LotLocation.Invalid && loc.mRoom == room;
                float nearest = float.MaxValue;
                for (int e = 0; e < sLinEnds.Count; e++)
                    if (Math.Abs(sLinEnds[e].y - p.y) <= PetRelaxCore.kLevelDy) nearest = Math.Min(nearest, LinNear(c, sLinEnds[e]));
                bool simNear = false;
                if (sameRoom && nearest >= LaneIdleCore.kSpotClear)
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(c, LaneIdleCore.kFree))
                        if (s != null && s != me && !s.HasBeenDestroyed) { simNear = true; break; }
                bool crib = !simNear && sameRoom && nearest >= LaneIdleCore.kSpotClear && SwfCribNear(c);
                if (!LaneIdleCore.SpotOk(sameRoom, nearest, simNear, crib, true)) continue;
                if (probe == null) probe = me.CreateRoute();
                if (!LaneIdleCore.SpotOk(true, nearest, false, false, probe.IsPointRoutable(c))) continue;
                Route r = me.CreateRoute();
                r.SetValidRooms(lot.LotId, new int[] { room });  // the game's push plan: stay in this room (never through the door)
                r.DoRouteFail = false;
                plans++;
                if (!r.PlanToPoint(c).Succeeded() || !LaneIdleCore.WalkOk(r.GetRouteLength(), near)) continue;
                spot = c;
                return r;
            }
            return null;
        }

        // TEST-ONLY aid for the laneidle-force repro: EA's Read to Sleep book pick queued as the parent's own autonomous pick
        // (the story's parent then idles in Bed.Bed_ReadToSleep.Run's LoopIdle loop while the child walks to the bed).
        static string LinForceRead(string names)
        {
            string[] n = names.Split('|');
            if (n.Length != 2) return "force-read: Parent Name|Child Name";
            Sim parent = null, child = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s.FullName == n[0]) parent = s;
                else if (s.FullName == n[1]) child = s;
            }
            if (parent == null || child == null || parent.InteractionQueue == null) return "force-read: Sim not found";
            InteractionInstance ia = Sim.Sim_ReadToSleep_PickBook.Singleton.CreateInstance(child, parent, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            return "force-read: Sim_ReadToSleep_PickBook " + (parent.InteractionQueue.Add(ia) ? "queued" : "refused") + " for " + parent.FullName + " -> " + child.FullName;
        }

        static float LinNear(Vector3 a, Vector3 b)
        {
            if (Math.Abs(a.y - b.y) > PetRelaxCore.kLevelDy) return float.MaxValue;
            float dx = a.x - b.x, dz = a.z - b.z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        // LaneIdleCheck run: the rules with controls (read-only). result: the counters and the last line.
        public static object LaneIdleCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "laneidlenudge (switch " + (ShortcutOn("laneidlenudge") ? "on" : "off") + ", household " + (ShortcutOn("laneidlenudgehh") ? "on" : "off")
                + ", hooked at load " + (sLinOn ? "yes" : "no") + "): marked " + c[kLinMarked] + ", stepped off " + c[kLinStepped] + ", off: would step " + c[kLinWould]
                + ", kept " + c[kLinKept] + ", no spot or walk " + c[kLinNoSpot] + ", no idle point (slot-bound) " + c[kLinNoIdle] + ", exempt " + c[kLinExempt]
                + ", errors " + c[kLinErrors] + ", marks open " + sLinDue.Count + "; inventory-target holders (docs/704 §3): pushed " + c[kLinInvPushed] + ", push refused by EA "
                + c[kLinInvRefused] + ", off: would push " + c[kLinInvWould] + ", stepped at an idle " + c[kLinInvIdle];
            if (what == "result") return counters + "; last: " + (sLinLast.Length > 0 ? sLinLast : "none");
            if (what != null && what.StartsWith("force-read:", StringComparison.Ordinal)) return LinForceRead(what.Substring(11));
            if (what != "run") return "laneidle <run|result|force-read:Parent Name|Child Name>";
            bool bug = LaneIdleCore.Decide(0.5f, true, false, false, false, false, false, false, true, -1f, false) == LaneIdleCore.kStep;
            bool controls = LaneIdleCore.Decide(4f, true, false, false, false, false, false, false, true, -1f, false) == LaneIdleCore.kStale
                && LaneIdleCore.Decide(0.5f, false, false, false, false, false, false, false, true, -1f, false) == LaneIdleCore.kOffEnd
                && LaneIdleCore.Decide(0.5f, true, true, false, false, false, false, false, true, -1f, false) == LaneIdleCore.kRouting
                && LaneIdleCore.Decide(0.5f, true, false, true, false, false, false, false, true, -1f, false) == LaneIdleCore.kPrivacy
                && LaneIdleCore.Decide(0.5f, true, false, false, true, false, false, false, true, -1f, false) == LaneIdleCore.kExempt
                && LaneIdleCore.Decide(0.5f, true, false, false, false, false, true, false, true, -1f, false) == LaneIdleCore.kSynced
                && LaneIdleCore.Decide(0.5f, true, false, false, false, false, false, false, false, -1f, false) == LaneIdleCore.kPosture
                && LaneIdleCore.Decide(0.5f, true, false, false, false, false, false, false, true, 1f, false) == LaneIdleCore.kCooldown
                && LaneIdleCore.Decide(0.5f, true, false, false, false, false, false, false, true, -1f, true) == LaneIdleCore.kStepNear
                && LaneIdleCore.AtObject(LaneIdleCore.kStep, true, false, false) == LaneIdleCore.kAtObject && LaneIdleCore.AtObject(LaneIdleCore.kStepNear, true, false, false) == LaneIdleCore.kAtObject
                && LaneIdleCore.AtObject(LaneIdleCore.kStep, false, false, false) == LaneIdleCore.kStep && LaneIdleCore.AtObject(LaneIdleCore.kStep, true, true, false) == LaneIdleCore.kStep
                && LaneIdleCore.AtObject(LaneIdleCore.kStep, true, false, true) == LaneIdleCore.kStep && LaneIdleCore.PushDue(LaneIdleCore.kStep, true)
                && !LaneIdleCore.PushDue(LaneIdleCore.kStepNear, true) && !LaneIdleCore.PushDue(LaneIdleCore.kExempt, true) && !LaneIdleCore.PushDue(LaneIdleCore.kStep, false)
                && LaneIdleCore.HoldClip(true, true, 0.5f, -1f) && LaneIdleCore.HoldClip(true, false, -1f, 0.5f) && !LaneIdleCore.HoldClip(false, true, 0.5f, 0.5f)
                && !LaneIdleCore.HoldClip(true, true, LaneIdleCore.kNoIdleMin, -1f) && !LaneIdleCore.HoldClip(true, false, 0.5f, LaneIdleCore.kNoIdleMin)
                && !LaneIdleCore.SpotOk(true, 0.5f, false, false, true) && !LaneIdleCore.SpotOk(false, 1f, false, false, true)
                && !LaneIdleCore.SpotOk(true, 1f, true, false, true) && !LaneIdleCore.SpotOk(true, 1f, false, true, true)
                && !LaneIdleCore.WalkOk(1.5f, false) && !LaneIdleCore.WalkOk(0.6f, true);
            return "laneidle check: a marked idle Sim on a lane end steps=" + bug + "; controls (stale, off the end, routing, privacy, household, sync, posture, cooldown, player order near, at an object (an inventory target is not), inventory push, lane clip held only for a fresh mark or step, spot: lane end, room, Sim, crib; walk length)="
                + controls + "; " + counters;
        }
    }
}
