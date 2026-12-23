using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Abstracts;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        static void ApplyRouteBackoff()
        {
            // ScriptCore.Route.Plan is the one funnel for every PlanTo* helper (Sims3.SimIFace.Route) and is not overloaded
            Patch(typeof(ScriptCore.Route), "Plan", typeof(RouteBackoffHook), "PlanHook", "PlanOrig");
            // A10 (docs/87 §5): the Replan family through the same async handshake; ts3native [RouteAsync] Kinds decides
            Patch(typeof(ScriptCore.Route), "Replan", typeof(RouteBackoffHook), "ReplanHook", "ReplanOrig");
            Patch(typeof(ScriptCore.Route), "PlanFromPoint", typeof(RouteBackoffHook), "PlanFromPointHook", "PlanFromPointOrig");
            Patch(typeof(ScriptCore.Route), "ReplanFromPoint", typeof(RouteBackoffHook), "ReplanFromPointHook", "ReplanFromPointOrig");
            ApplyJobYieldRoad();  // step-asides at five more plan sites (JobYieldRoad.cs, docs/800)
        }

        // Route-failure backoff (docs/11 recommendation 3): a failed plan expands every reachable node, then runs a native
        // obstacle replan and 4-6 C# fail-path plans. When an unseen townie's plan to a destination fails, its next plans to
        // the same destination (1 m cell) fail at once for kBackoffMinutes, with no blocker, so callers take their normal
        // failure branch and DoRouteFailureBehavior skips its fail-path plans. Successes are never cached; a transient
        // failure (blocked by a Sim or vehicle) is not recorded. Counters: [24] plans seen, [25] failures recorded, [26] skipped.
        public partial class RouteBackoffHook : ScriptCore.Route
        {
            public RoutePlanResult PlanHook()
            {
                LpBeforePlan(this); // levelpin: a route-pinned level that is not the floor under the Sim is refreshed first (LevelPin.cs, docs/699)
                DoorMirror.SyncRoute(this, Vector3.Invalid); // doormirror: push the start/goal lots' doors to ts3native (DoorMirror.cs)
                uint rflT0 = SrcNowUs(); // routefaillog (RouteFailLog.cs)
                RouteSrcCall src = RouteSrcBegin(this, 0, Vector3.Invalid); // routesrc: source of this plan (RouteSources.cs, docs/151)
                RoutePlanResult iam;
                if (IaAnswer(0, Vector3.Invalid, out iam)) { NotePlanResult(Follower, false, this, true); RouteSrcEnd(this, src, false); return iam; }  // iafailmemo: the detectors still count the failure
                ActPlanBegin(); // actdelay (ActDelay.cs, docs/684): read-only
                byte urx = UrxBegin();
                RoutePlanResult r;
                if (RcBefore(this, 0)) r = FailFast(RoutePlanResultType.FailedBecauseDestinationPortalLocked);  // reachcache (ReachCache.cs, docs/688): every destination room is behind a locked portal
                else { try { r = UfPlan(0, Vector3.Invalid); } finally { if (urx != 0) UrxEnd(urx); } RcAfter(this, r); } // docs/202 unseenfbplan wraps the whole plan (UnseenFallback.cs)
                if (!UfTakeNotFail()) NotePlanResult(Follower, r.mType == RoutePlanResultType.Succeeded, this); // the stuck watchdog's route-fail count and success memo (RouteFixes.cs); docs/202: not for a cut plan
                StuckCheckPlanned(r.mType == RoutePlanResultType.Succeeded); // docs/163 §10 stuck-check outcome counters (FewerPlans.cs)
                RouteSrcEnd(this, src, r.mType == RoutePlanResultType.Succeeded);
                ActPlanEnd(r.mType == RoutePlanResultType.Succeeded);
                RflPlan(this, 0, rflT0, r);
                if (urx != 0) UrxAfter(urx, 0, Vector3.Invalid, r);
                if (ShortcutOn("boattrip")) { try { r = BtAfter(0, Vector3.Invalid, r, rflT0); } finally { KdRescopeEnd(); } }  // boattrip (BoatTrip.cs) + retryscope (RetryScope.cs)
                IaNote(0, Vector3.Invalid, r, rflT0);  // after BtAfter: iafailmemo sees the final result (boattrip may turn a failed boat plan into a working one)  // note: start and ms are read after BtAfter
                r = LfsAfterPlan(0, Vector3.Invalid, r);  // ladderfootshoo (LadderFoot.cs, docs/183 §9), off by default
                r = SnrAfterPlan(this, 0, r);  // stairadj (StairNear.cs, docs/876), off by default
                r = BuAfterPlan(this, 0, r);  // blockeduse's way out (BlockedUse.cs, docs/686 §10), off by default
                if (sRmdProbe.Count != 0) RmdNote(Follower != null ? Follower.Target as Sims3.Gameplay.Actors.Sim : null, r);  // reachmemodish's probe result (ReachMemoDish.cs)
                return r;
                return r;
            }

            // RouteBackoffHook.PlanHook as released in v0.3.4, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap,
            // docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            public RoutePlanResult PlanHook_v034()
            {
                DoorMirror.SyncRoute(this, Vector3.Invalid); // doormirror: push the start/goal lots' doors to ts3native (DoorMirror.cs)
                uint rflT0 = SrcNowUs(); // routefaillog (RouteFailLog.cs)
                RouteSrcCall src = RouteSrcBegin(this, 0, Vector3.Invalid); // routesrc: source of this plan (RouteSources.cs, docs/151)
                RoutePlanResult iam;
                if (IaAnswer(0, Vector3.Invalid, out iam)) { NotePlanResult(Follower, false, this, true); RouteSrcEnd(this, src, false); return iam; }  // iafailmemo: the detectors still count the failure
                ActPlanBegin(); // actdelay (ActDelay.cs, docs/684): read-only
                byte urx = UrxBegin();
                RoutePlanResult r;
                if (RcBefore(this, 0)) r = FailFast(RoutePlanResultType.FailedBecauseDestinationPortalLocked);  // reachcache (ReachCache.cs, docs/688): every destination room is behind a locked portal
                else { try { r = UfPlan(0, Vector3.Invalid); } finally { if (urx != 0) UrxEnd(urx); } RcAfter(this, r); } // docs/202 unseenfbplan wraps the whole plan (UnseenFallback.cs)
                if (!UfTakeNotFail()) NotePlanResult(Follower, r.mType == RoutePlanResultType.Succeeded, this); // the stuck watchdog's route-fail count and success memo (RouteFixes.cs); docs/202: not for a cut plan
                StuckCheckPlanned(r.mType == RoutePlanResultType.Succeeded); // docs/163 §10 stuck-check outcome counters (FewerPlans.cs)
                RouteSrcEnd(this, src, r.mType == RoutePlanResultType.Succeeded);
                ActPlanEnd(r.mType == RoutePlanResultType.Succeeded);
                RflPlan(this, 0, rflT0, r);
                if (urx != 0) UrxAfter(urx, 0, Vector3.Invalid, r);
                if (ShortcutOn("boattrip")) { try { r = BtAfter(0, Vector3.Invalid, r, rflT0); } finally { KdRescopeEnd(); } }  // boattrip (BoatTrip.cs) + retryscope (RetryScope.cs)
                IaNote(0, Vector3.Invalid, r, rflT0);  // after BtAfter: iafailmemo sees the final result (boattrip may turn a failed boat plan into a working one)  // note: start and ms are read after BtAfter
                r = LfsAfterPlan(0, Vector3.Invalid, r);  // ladderfootshoo (LadderFoot.cs, docs/183 §9), off by default
                r = SnrAfterPlan(this, 0, r);  // stairadj (StairNear.cs, docs/876), off by default
                return BuAfterPlan(this, 0, r);  // blockeduse's way out (BlockedUse.cs, docs/686 §10), off by default
            }

            // marked: this plan carries unseenfbplan's cut mark (an argument, not a static: UfPre's holds sleep before they plan)
            RoutePlanResult PlanBackoff(bool marked = false)
            {
                int[] c = PatchCounters();
                c[24]++;
                IScriptProxy proxy = Follower;
                Sims3.Gameplay.Actors.Sim sim = proxy != null ? proxy.Target as Sims3.Gameplay.Actors.Sim : null;
                if (sim != null && ShortcutOn("unseenboat")) UbTrip(sim, marked);  // docs/248: the plan below runs from where it leaves the Sim
                RoutePlanResult ubl;
                if (sim != null && ShortcutOn("unseenboatland") && UblLand(sim, out ubl)) return ubl;  // docs/687: land first when no boat trip is much shorter
                if (ShortcutOn("failrepeat") && sim != null) return PlanFailRepeat(sim);
                return PlanBackoffBody(sim);
            }

            // docs/163 §4: the same Sim asking the same failing plan again right after the last one returned (the shape of the
            // SV crowd pair of failed NoStart plans, 7,361 + 7,350 ms ~0.3 s apart; same goal inferred, not logged). Switch "failrepeat" (default off): when this Sim's previous plan
            // to the same destination (1 m cell) from the same spot (0.25 m) failed with no path, blocked by neither a Sim nor
            // a vehicle, and returned at most kFailRepeatMs real milliseconds ago, the plan returns that failure (all result
            // fields, so callers take the same failure branch) without searching again. Short hops (< kBackoffMinDistance)
            // and non-Sim followers are untouched. Differs from the game only when the world opened a path inside the window.
            // Counters: [241] failures recorded, [242] repeats answered, [243] ms of the recorded plans those repeats skipped.
            RoutePlanResult PlanFailRepeat(Sims3.Gameplay.Actors.Sim sim)
            {
                Vector3 dest = GetApproximateOriginalDestination();
                Vector3 at = sim.Position;
                if (dest == Vector3.Origin || dest == Vector3.Invalid || (at - dest).Length() < kBackoffMinDistance)
                    return PlanBackoffBody(sim);
                int[] c = PatchCounters();
                BackoffKey key = new BackoffKey(Follower.ObjectId.Value, dest);
                FailEntry e;
                if (sFailRepeat.TryGetValue(key, out e) && NoStartCore.Within(System.Environment.TickCount, e.Tick, kFailRepeatMs)
                    && (at - e.Start).LengthSqr() <= 0.0625f)
                {
                    c[242]++;
                    c[243] += e.Ms;
                    return FailFast(e.Result);
                }
                int t0 = System.Environment.TickCount;
                RoutePlanResult r = PlanBackoffBody(sim);
                if (r.mType == RoutePlanResultType.FailedBecauseNoPathToDestination
                    && r.mBlockerType != RouteBlockerType.Sim && r.mBlockerType != RouteBlockerType.Vehicle)
                {
                    // shortcut: whole map dropped at 256 live entries (a burst of distinct failures); entries expire by time anyway
                    if (sFailRepeat.Count >= 256) sFailRepeat.Clear();
                    e.Tick = System.Environment.TickCount;
                    e.Ms = unchecked(e.Tick - t0);
                    e.Start = at;
                    e.Result = r;
                    sFailRepeat[key] = e;
                    c[241]++;
                }
                else sFailRepeat.Remove(key);
                return r;
            }

            // The plan itself (PlanAsync below) is inlined here, its only caller: one interpreter frame less above the original
            // Plan (issue #92, docs/51 §386).
            RoutePlanResult PlanBackoffBody(Sims3.Gameplay.Actors.Sim sim)
            {
                int[] c = PatchCounters();
                IScriptProxy proxy = Follower;
                BackoffKey key = default(BackoffKey);
                BackoffEntry e = default(BackoffEntry);
                long now = 0;
                bool record = false;
                if (ShortcutOn("backoff"))
                {
                    Vector3 dest = GetApproximateOriginalDestination();
                    // non-Sim routers, no destination yet, or a short hop (turn in place, fail-path near the Sim): untouched
                    if (sim != null && dest != Vector3.Origin && dest != Vector3.Invalid && (sim.Position - dest).Length() >= kBackoffMinDistance)
                    {
                        key = new BackoffKey(proxy.ObjectId.Value, dest);
                        now = Sims3.Gameplay.Utilities.SimClock.CurrentTicks;
                        // From <= now guards against a clock that went back (another save loaded)
                        if (sBackoff.TryGetValue(key, out e) && e.From <= now && now < e.Until && BackoffEligible(sim))
                        {
                            c[26]++;
                            return FailFast(e.Type);
                        }
                        record = true;
                    }
                }
                // PlanAsync (docs/18, see below), inlined
                RoutePlanResult r;
                bool pre = false;
                bool ownStart = AsyncEligible(sim, "asyncroute");
                if (ownStart) DueStepAside(sim, 22049);  // jobyieldstart: START's own drain would wait for a running job
                bool started = ownStart ? PreCb(0, ref pre) && GetOption(kAsyncStart)
                    : OwnerTaskStart(ref pre) ? true
                    : ForeignEligible() && PreCb(0, ref pre) && GetOption2((Sims3.SimIFace.Route.RouteOption2)kArStart);
                if (!started)
                {
                    if (ReferenceEquals(sUfMarked, this) && UfNoSync(sim, out r)) return r;  // unseenfbnosync (docs/202 §3.10): a marked unseen plan about to run on the sim thread
                    int ts = UfSyncStart();
                    StepAside("Plan");
                    if (!GvuDefer(0, out r)) r = PlanOrig();
                    UfSyncEnd(ts);
                }
                else
                {
                    try
                    {
                        AsyncWait();
                        List<Door> doors = pre ? PrePlanCbCore.Snapshot(LockedDoors()) : null;
                        r = PlanOrig();
                        RestoreDoors(doors);
                        if (ownStart) DueStepAside(sim, 22050);  // jobyieldstart: the CANCEL below drains too; never in the finally (a reset passes through it)
                    }
                    finally
                    {
                        GetOption2(kAsyncCancel); // disarm, also when the Sim is reset while sleeping
                    }
                }
                if (record && (r.mType == RoutePlanResultType.FailedBecauseNoPathToDestination) // not plain Failed: ts3native's route cache returns that on a hit (docs/15)
                    && r.mBlockerType != RouteBlockerType.Sim && r.mBlockerType != RouteBlockerType.Vehicle && BackoffEligible(sim))
                {
                    if (sBackoff.Count >= kMaxBackoffEntries) PruneBackoff(now);
                    e.From = now;
                    e.Until = now + kBackoffTicks;
                    e.Type = r.mType;
                    sBackoff[key] = e;
                    CapHw(kCBackoffHw, sBackoff.Count);  // docs/321 lane 0
                    c[25]++;
                }
                return r;
            }

            // PlanBackoffBody as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            RoutePlanResult PlanBackoffBody_v036(Sims3.Gameplay.Actors.Sim sim)
            {
                int[] c = PatchCounters();
                IScriptProxy proxy = Follower;
                BackoffKey key = default(BackoffKey);
                BackoffEntry e = default(BackoffEntry);
                long now = 0;
                bool record = false;
                if (ShortcutOn("backoff"))
                {
                    Vector3 dest = GetApproximateOriginalDestination();
                    // non-Sim routers, no destination yet, or a short hop (turn in place, fail-path near the Sim): untouched
                    if (sim != null && dest != Vector3.Origin && dest != Vector3.Invalid && (sim.Position - dest).Length() >= kBackoffMinDistance)
                    {
                        key = new BackoffKey(proxy.ObjectId.Value, dest);
                        now = Sims3.Gameplay.Utilities.SimClock.CurrentTicks;
                        // From <= now guards against a clock that went back (another save loaded)
                        if (sBackoff.TryGetValue(key, out e) && e.From <= now && now < e.Until && BackoffEligible(sim))
                        {
                            c[26]++;
                            return FailFast(e.Type);
                        }
                        record = true;
                    }
                }
                // PlanAsync (docs/18, see below), inlined
                RoutePlanResult r;
                bool pre = false;
                bool started = AsyncEligible(sim, "asyncroute") ? PreCb(0, ref pre) && GetOption(kAsyncStart)
                    : OwnerTaskStart(ref pre) ? true
                    : ForeignEligible() && PreCb(0, ref pre) && GetOption2((Sims3.SimIFace.Route.RouteOption2)kArStart);
                if (!started)
                {
                    if (ReferenceEquals(sUfMarked, this) && UfNoSync(sim, out r)) return r;  // unseenfbnosync (docs/202 §3.10): a marked unseen plan about to run on the sim thread
                    int ts = UfSyncStart();
                    StepAside("Plan");
                    if (!GvuDefer(0, out r)) r = PlanOrig();
                    UfSyncEnd(ts);
                }
                else
                {
                    try
                    {
                        AsyncWait();
                        List<Door> doors = pre ? PrePlanCbCore.Snapshot(LockedDoors()) : null;
                        r = PlanOrig();
                        RestoreDoors(doors);
                    }
                    finally
                    {
                        GetOption2(kAsyncCancel); // disarm, also when the Sim is reset while sleeping
                    }
                }
                if (record && (r.mType == RoutePlanResultType.FailedBecauseNoPathToDestination) // not plain Failed: ts3native's route cache returns that on a hit (docs/15)
                    && r.mBlockerType != RouteBlockerType.Sim && r.mBlockerType != RouteBlockerType.Vehicle && BackoffEligible(sim))
                {
                    if (sBackoff.Count >= kMaxBackoffEntries) PruneBackoff(now);
                    e.From = now;
                    e.Until = now + kBackoffTicks;
                    e.Type = r.mType;
                    sBackoff[key] = e;
                    CapHw(kCBackoffHw, sBackoff.Count);  // docs/321 lane 0
                    c[25]++;
                }
                return r;
            }
            public RoutePlanResult PlanOrig() { return default(RoutePlanResult); } // receives ScriptCore.Route.Plan's original header

            // Async route plan (docs/18 "Async plan", ts3native [RouteAsync]): when the plan comes from the Sim's own task and
            // that task may yield, ts3native searches on its worker thread while this task sleeps one tick at a time; the sim
            // thread keeps running everything else. Handshake through GetOption on RouteOption bit 58, which has no name and
            // is never set by the game: without ts3native (or with it off) START answers false and this is one extra call.
            // The original Plan then runs once, as without us, and its internal call hands over the worker's result.
            // CheckYieldingContext is not enough: when this plan runs inside a native->managed call during the task, a
            // yield aborts the game (interp.c:3595 `pState->yieldReturn'), so ts3native refuses START there (MayYield).
            // Switch "asyncroute" (default on; ts3native decides). Counters: [56] started, [57] yields, [58] poll cap.
            // H6 M1 (docs/60 §2.4): live mode only, no travel, no world shutdown (ts3native also refuses START then).
            // docs/134: a plan from a yielding task that is not the route's Sim (another Sim's interaction planning this one's
            // route, a vehicle or other non-Sim follower, a situation or one-shot task) sends the foreign START instead
            // (GetOption2 bits 58 + 59, kind 0). ts3native 0.36.7+ starts it only with [RouteAsync] FallbackAsync=1 and refuses
            // it as "Foreign" otherwise; older ts3native and the game answer false, so the plan stays synchronous as before.
            // (The code is inlined in PlanBackoffBody above, issue #92.)

            // docs/240 asyncjigsync: no START while the Sim's interaction (or its linked one) holds a SocialJig not yet in the
            // world, so the partner never runs while the initiator sleeps between CreateObjectOutOfWorld and AddToWorld.
            // Counters: [758] own plans kept sync, [759] of those with the jig only in the linked interaction.
            bool AsyncEligible(Sims3.Gameplay.Actors.Sim sim, string shortcut)
            {
                if (!(sim != null && ShortcutOn(shortcut) && Simulator.CurrentTask == sim.ObjectId
                    && GameStates.IsLiveState && !GameStates.IsTravelling && !GameStates.IsWorldShuttingDown
                    && Simulator.CheckYieldingContext(false))) return false;
                int jig = JigPending(sim);
                if (jig == 0) return true;
                int[] c = PatchCounters();
                c[758]++;
                if (jig == 2) c[759]++;
                return false;
            }

            // docs/163 §7: foreign plans whose task is the only one that drives the follower, so the own START (bit 58) is as safe
            // as a Sim's own plan with [RouteAsync] FallbackAsync=0 (dropped from v0.1.5). Only that task sleeps; the follower
            // does not move meanwhile. Switch "drivertaskasync" (default off): a traffic car's route planned in its own
            // CarNpcWithNoDriver+LiteDriver task (the task's only plan is its car's, IL of LiteDriver.Simulate), and a vehicle's
            // route planned in the task of the Sim riding it (Boat.RouteBoatNearHouseboat from GetOutOfBoat.Run; Sim.Parent ==
            // vehicle inferred). Switch "stuckcheckown" (default off, needs stuckcheckasync): the stuck check's throwaway routes
            // planned in our drain task (never followed; a Sim that moves meanwhile is not stuck anyway). ts3native still
            // refuses NoYield / Active / M1 / QueueFull as for any own START. Counters: [251] car STARTs sent, [252] ridden
            // vehicle STARTs sent, [253] stuck check STARTs sent, [254] of those started by ts3native.
            bool OwnerTaskStart(ref bool pre)
            {
                int slot = OwnerTaskSlot();
                if (slot < 0 || !ForeignEligible()) return false;
                int[] c = PatchCounters();
                c[slot]++;
                PreCb(0, ref pre);
                // docs/163 §10 stuckcheckcap (FewerPlans.cs StuckCheckRun); §10.1: every stuck-check START sends the tagged form (round,
                // cut bit only with stuckcheckcap), so ts3native's own-job log lines name the round; ts3native answers true only for a cut
                if (slot == 253 && GetOption2(kProbe | (Sims3.SimIFace.Route.RouteOption2)NoStartCore.StuckTag(sStuckIn ? sStuckRound : 0, sStuckIn && sStuckCap, sStuckIn && sStuckLast)) && sStuckCap)
                    c[297]++;
                // docs/250 §7.1: the watchdog's idle check labels its job (tagged mark bit 10; ts3native 0.36.223 counts its job time, v179
                // wdJob*, and never cuts or kd-marks it); older ts3native would read it as an untagged stuck-check mark, so pair-only
                if (slot == 872) GetOption2(kProbe | (Sims3.SimIFace.Route.RouteOption2)0x10400UL);
                if (!GetOption(kAsyncStart)) return false;
                c[slot == 872 ? 873 : 254]++;
                return true;
            }

            int OwnerTaskSlot()
            {
                if (ShortcutOn("stuckcheckown") && sStuckTask.IsValid && Simulator.CurrentTask == sStuckTask) return 253;
                // docs/250 §7.1 A1 (watchdogasync): the idle check CheckIdle chose for A1 (never a household Sim, H4Core.WdRoute)
                if (WdA1Here()) return 872;
                if (!ShortcutOn("drivertaskasync")) return -1;
                IScriptProxy proxy = Follower;
                Sims3.Gameplay.Objects.Vehicles.Vehicle v = proxy != null ? proxy.Target as Sims3.Gameplay.Objects.Vehicles.Vehicle : null;
                if (v == null) return -1;
                IScriptProxy task = Simulator.GetProxy(Simulator.CurrentTask);
                object owner = task != null ? task.Target : null;
                if (owner != null && owner.GetType().FullName == kLiteDriver && v is Sims3.Gameplay.Objects.Vehicles.CarNpcWithNoDriver) return 251;
                Sims3.Gameplay.Actors.Sim rider = owner as Sims3.Gameplay.Actors.Sim;
                return rider != null && rider.Parent == v ? 252 : -1;
            }
            static bool WdA1Here() { return sWdA1Task != 0 && sWdA1Task == Simulator.CurrentTask.Value && sInOwnCheck; }
            const string kLiteDriver ="Sims3.Gameplay.Objects.Vehicles.CarNpcWithNoDriver+LiteDriver"; // private nested task class

            // any running script task that may yield here; ts3native still refuses a nested native->managed call (NoYield) and a
            // route being followed (Active)
            internal static bool ForeignEligible()
            {
                if (!(ShortcutOn("asyncroute") && GameStates.IsLiveState && !GameStates.IsTravelling && !GameStates.IsWorldShuttingDown
                    && Simulator.CheckYieldingContext(false))) return false;
                IScriptProxy task = Simulator.GetProxy(Simulator.CurrentTask);
                return JigPending(task != null ? task.Target as Sims3.Gameplay.Actors.Sim : null) == 0; // asyncjigsync (AsyncJigSync.cs), uncounted here
            }

            // after a START answered yes: sleep a tick at a time until READY
            void AsyncWait()
            {
                int[] c = PatchCounters();
                c[56]++;
                RflAsyncMark(); // routefaillog: this plan waits on a ts3native job
                ulong splitTask = Simulator.CurrentTask.Value;
                bool splitOn = sUfSplits.ContainsKey(splitTask);
                // jobyieldready (ON since import 2026-11-19; needs jobyield): no READY poll while JOBBUSY says a job of the sim thread still runs.
                // READY's DiscPollReady forces a DiscDrain once the oldest deferred footprint is >= 250 ms old, and that drain
                // waits for the running job with the sim thread stopped. JOBBUSY returns in ts3native's GetOptionHook before
                // DiscPoll / DiscPollReady and only serves one pending managed call of the job, as READY does, so the job keeps
                // moving and the READY poll that follows finds it done: the same drain, no wait. Same poll cap. Cost: a job of
                // another task that starts right after ours delays this task's collect until it ends. Timing only, no Sim
                // scope (same as jobyield's StepAside). Counters [1275] polls skipped, [1276] waits with one.
                // readyowndone (docs/664, default on; needs jobyieldready and a ts3native with JOBBUSY op 3): the same ask on this
                // plan's own route, so ts3native answers "not busy" once this route's job is done (and READY would force no
                // footprint drain): the task collects its result at once instead of skipping polls while other Sims' jobs run back
                // to back. Same result, same collect; only the tick moves. An older ts3native answers false (EA's GetOption: bit
                // 63 has no name), which is jobyieldready off. Counters [6036] asks, [6037] not busy (READY polled), [6038] busy.
                bool jr = ShortcutOn("jobyieldready"), ro = jr && ShortcutOn("readyowndone"), skipped = false;
                int t0 = System.Environment.TickCount, i = 0, tp = t0, maxPoll = 0;
                uint adT0 = SrcNowUs(); // actdelay (ActDelay.cs)
                for (; ; i++)
                {
                    if (jr && (ro ? ReadyOwnBusy(c) : sYieldProbe.GetOption2(kJobBusy))) { c[1275]++; skipped = true; }
                    else if (GetOption2(kAsyncReady)) break;
                    // shortcut: a fixed cap (~10-20 s real time); past it the plan waits natively and is then made
                    // again synchronously. Upgrade to a time-based cap if long searches ever reach it.
                    if (i >= kAsyncMaxPolls) { c[58]++; StepAside("poll cap"); break; }
                    c[57]++;
                    Simulator.Sleep(0);
                    // ufplansplit / spotwaitattr (docs/641): the longest single poll = the longest game frame this task slept through
                    if (splitOn) { int now = System.Environment.TickCount; if (unchecked(now - tp) > maxPoll) maxPoll = unchecked(now - tp); tp = now; }
                }
                ActJobWaited(adT0);
                // ufplansplit (log only): this task's entry (other Sims' plans ran during the polls; they keep their own)
                UfSplit su;
                if (splitOn && sUfSplits.TryGetValue(splitTask, out su))
                { su.WaitStart = t0; su.WaitMs = unchecked(System.Environment.TickCount - t0); su.Polls = i; su.MaxPollMs = maxPoll; su.Seen = true; sUfSplits[splitTask] = su; }
                if (skipped) c[1276]++;
            }

            // RouteBackoffHook.AsyncWait as released in v0.3.4, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap,
            // docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            void AsyncWait_v034()
            {
                int[] c = PatchCounters();
                c[56]++;
                RflAsyncMark(); // routefaillog: this plan waits on a ts3native job
                ulong splitTask = Simulator.CurrentTask.Value;
                bool splitOn = sUfSplits.ContainsKey(splitTask);
                // jobyieldready (ON since import 2026-11-19; needs jobyield): no READY poll while JOBBUSY says a job of the sim thread still runs.
                // READY's DiscPollReady forces a DiscDrain once the oldest deferred footprint is >= 250 ms old, and that drain
                // waits for the running job with the sim thread stopped. JOBBUSY returns in ts3native's GetOptionHook before
                // DiscPoll / DiscPollReady and only serves one pending managed call of the job, as READY does, so the job keeps
                // moving and the READY poll that follows finds it done: the same drain, no wait. Same poll cap. Cost: a job of
                // another task that starts right after ours delays this task's collect until it ends. Timing only, no Sim
                // scope (same as jobyield's StepAside). Counters [1275] polls skipped, [1276] waits with one.
                bool jr = ShortcutOn("jobyieldready"), skipped = false;
                int t0 = System.Environment.TickCount, i = 0, tp = t0, maxPoll = 0;
                uint adT0 = SrcNowUs(); // actdelay (ActDelay.cs)
                for (; ; i++)
                {
                    if (jr && sYieldProbe.GetOption2(kJobBusy)) { c[1275]++; skipped = true; }
                    else if (GetOption2(kAsyncReady)) break;
                    // shortcut: a fixed cap (~10-20 s real time); past it the plan waits natively and is then made
                    // again synchronously. Upgrade to a time-based cap if long searches ever reach it.
                    if (i >= kAsyncMaxPolls) { c[58]++; StepAside("poll cap"); break; }
                    c[57]++;
                    Simulator.Sleep(0);
                    // ufplansplit / spotwaitattr (docs/641): the longest single poll = the longest game frame this task slept through
                    if (splitOn) { int now = System.Environment.TickCount; if (unchecked(now - tp) > maxPoll) maxPoll = unchecked(now - tp); tp = now; }
                }
                ActJobWaited(adT0);
                // ufplansplit (log only): this task's entry (other Sims' plans ran during the polls; they keep their own)
                UfSplit su;
                if (splitOn && sUfSplits.TryGetValue(splitTask, out su))
                { su.WaitStart = t0; su.WaitMs = unchecked(System.Environment.TickCount - t0); su.Polls = i; su.MaxPollMs = maxPoll; su.Seen = true; sUfSplits[splitTask] = su; }
                if (skipped) c[1276]++;
            }

            // docs/185 §5: the original Plan/Replan runs Route.AboutToPlanCallback only after the async job (it is called after
            // AsyncWait), so the job planned without that plan's callback inputs (forbidden closed-venue / tomb / GoHere doors,
            // ForceUseMainEntrance, RouteAsGhost, BeginAsCar/Boat, EnablePlanningAsCar), and EA's callback then clears the
            // follower's LockedDoorsDuringPlan the job's door answers just filled. Switch "preplancb" (default off until its
            // A/B): a plan about to send a START (own, owner-task or foreign) first runs the callback with the arguments the
            // original passes (IL: "Plan" + destination point for Plan / PlanFromPoint, "Replan" / "ReplanFromPoint" +
            // PlanResult.mDestination), skipped like the original when the destination object is gone; after the original
            // returns, the job's door list is put back if the original's second callback emptied it. The second callback is
            // kept: every known subscriber is idempotent per plan (options set, forbidden list cleared then refilled, ignore
            // list adds; EA's own PlanToLotCore already calls it twice), and mods that add to the delegate keep running.
            // Counters: [295] pre-calls made, [296] door lists restored.
            // The watchdog's A1 job (WdA1Here) always takes the pre-call: its verdict is acted on (OkAt skips the Sim a sim-day), and
            // without the callback the job missed locked/forbidden doors, closed venues and tombs the sync check applies
            // (wdasync-fix2-1110: shadow mismatch A1 True vs sync False on residential lots).
            bool PreCb(int kind, ref bool pre) { return PreCb(kind, ref pre, false); }
            // force: routableasync's job takes the pre-call as the watchdog's A1 does (same check, same door / tomb rules)
            bool PreCb(int kind, ref bool pre, bool force)
            {
                if (pre) return true;
                Vector3 dest = Vector3.Invalid;
                bool greet = false;
                if (!(force || ShortcutOn("preplancb") || WdA1Here() || SpotAsyncHere()))
                {
                    if (!ShortcutOn("preplancbgreet")) return true;
                    dest = PreCbDest(kind);
                    if (!(greet = GreetDoorsHere(dest))) return true;
                }
                pre = true;
                Sims3.SimIFace.Route.AboutToPlanDelegate cb = Sims3.SimIFace.Route.AboutToPlanCallback;
                if (cb == null || DestObjectInvalid()) return true;
                cb(this, PrePlanCbCore.Name(kind), greet ? dest : PreCbDest(kind));
                PatchCounters()[295]++;
                return true;
            }

            // RouteBackoffHook.PreCb as released in v0.3.4, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap,
            // docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            bool PreCb_v034(int kind, ref bool pre, bool force)
            {
                if (pre || !(force || ShortcutOn("preplancb") || WdA1Here() || SpotAsyncHere())) return true;
                pre = true;
                Sims3.SimIFace.Route.AboutToPlanDelegate cb = Sims3.SimIFace.Route.AboutToPlanCallback;
                if (cb == null || DestObjectInvalid()) return true;
                cb(this, PrePlanCbCore.Name(kind), kind == 0 || kind == 2 ? GetApproximateOriginalDestination() : PlanResult.mDestination);
                PatchCounters()[295]++;
                return true;
            }
            // the point the original passes: Plan / PlanFromPoint the destination, Replan / ReplanFromPoint the last result's
            Vector3 PreCbDest(int kind) { return kind == 0 || kind == 2 ? GetApproximateOriginalDestination() : PlanResult.mDestination; }

            // docs/185 §5.2 preplancbgreet (default off): with preplancb off, an async job plans without the forbidden doors EA's
            // callbacks put on the route: SimRoutingComponent.AboutToPlanRouteCallback bans every front door of a residential lot
            // the Sim does not own and is not greeted on (current or goal lot) and every door of a closed venue it stands on;
            // TombRoomManager.AboutToPlanRouteCallback bans tomb doors and stairs of the current and goal lot. A paparazzo's
            // RouteCloseToSim (FindGoodLocation in the celebrity's room) then walks in through the front door, and Sim.RoomChanged
            // greets it once inside. This switch takes EA's own callback before the START for exactly those plans (EA's callbacks
            // decide the rest); everything else keeps preplancb's setting.
            bool GreetDoorsHere(Vector3 dest)
            {
                IScriptProxy proxy = Follower;
                Sims3.Gameplay.Actors.Sim sim = proxy != null ? proxy.Target as Sims3.Gameplay.Actors.Sim : null;
                if (sim == null || sim.SimDescription == null) return false;
                Lot cur = sim.LotCurrent;
                if (cur != null && !cur.IsWorldLot && PrePlanCbCore.DoorBan(cur.IsResidentialLot, cur.IsResidentialOwnedBy(sim), sim.IsGreetedOnLot(cur),
                    !cur.IsResidentialLot && !cur.IsOpenVenue(), HasTombs(cur))) return true;
                Lot goal = dest != Vector3.Invalid && dest != Vector3.Origin ? LotManager.GetLotAtPoint(dest) : null;
                return goal != null && goal != cur && !goal.IsWorldLot
                    && PrePlanCbCore.DoorBan(goal.IsResidentialLot, goal.IsResidentialOwnedBy(sim), sim.IsGreetedOnLot(goal), false, HasTombs(goal));
            }
            static bool HasTombs(Lot lot) { return lot.TombRoomManager != null && lot.TombRoomManager.HasAnyTombRooms(); }

            // the original's IsDestObjectInvalid (private; sets the same failed result the original sets right after)
            bool DestObjectInvalid()
            {
                if (sDestInvalid == null)
                    sDestInvalid = typeof(ScriptCore.Route).GetMethod("IsDestObjectInvalid", BindingFlags.Instance | BindingFlags.NonPublic);
                return sDestInvalid != null && (bool)sDestInvalid.Invoke(this, null);
            }
            static MethodInfo sDestInvalid;

            List<Door> LockedDoors()
            {
                IScriptProxy proxy = Follower;
                Sims3.Gameplay.Actors.Sim sim = proxy != null ? proxy.Target as Sims3.Gameplay.Actors.Sim : null;
                return sim != null && sim.SimRoutingComponent != null ? sim.SimRoutingComponent.LockedDoorsDuringPlan : null;
            }

            void RestoreDoors(List<Door> doors)
            {
                if (doors != null && PrePlanCbCore.Restore(LockedDoors(), doors)) PatchCounters()[296]++;
            }

            // A10 (docs/87 §5, ts3native [RouteAsync] Kinds): Replan (kind 1), PlanFromPoint (2) and ReplanFromPoint (3) the
            // same way. START is GetOption2 with bits 58 + 59 and the kind in bits 56-57; kinds 2-3 first send the point,
            // one component per call (bit 60, component in bits 56-57, float bits in the low dword). The game has no
            // RouteOption2 names up there, so without ts3native START answers false (the point calls are reads whose
            // answer is ignored). ts3native refuses a route that is being followed. Switch "asyncreplan" (default on).
            public RoutePlanResult ReplanHook()
            {
                uint rflT0 = SrcNowUs(); // routefaillog (RouteFailLog.cs)
                RouteSrcCall src = RouteSrcBegin(this, 1, Vector3.Invalid);
                RoutePlanResult iam;
                if (IaAnswer(1, Vector3.Invalid, out iam)) { RouteSrcEnd(this, src, false); return iam; }
                ActPlanBegin();
                byte urx = UrxBegin();
                RoutePlanResult r;
                if (RcBefore(this, 1)) r = FailFast(RoutePlanResultType.FailedBecauseDestinationPortalLocked);  // reachcache (ReachCache.cs, docs/688)
                else { try { r = UfPlan(1, Vector3.Invalid); } finally { if (urx != 0) UrxEnd(urx); } RcAfter(this, r); }
                RouteSrcEnd(this, src, r.mType == RoutePlanResultType.Succeeded);
                ActPlanEnd(r.mType == RoutePlanResultType.Succeeded);
                RflPlan(this, 1, rflT0, r);
                IaNote(1, Vector3.Invalid, r, rflT0);
                if (urx != 0) UrxAfter(urx, 1, Vector3.Invalid, r);
                r = LfsAfterPlan(1, Vector3.Invalid, r);  // ladderfootshoo (LadderFoot.cs, docs/183 §9), off by default
                r = SnrAfterPlan(this, 1, r);  // stairadj (StairNear.cs, docs/876), off by default
                return BuAfterPlan(this, 1, r);  // blockeduse's way out (BlockedUse.cs, docs/686 §10), off by default
            }
            RoutePlanResult ReplanAsync()
            {
                DoorMirror.SyncRoute(this, Vector3.Invalid);
                bool pre = false;
                if (!AsyncKindStart(1, Vector3.Origin, ref pre)) { RoutePlanResult d; int ts = UfSyncStart(); if (!GvuDefer(1, out d)) d = ReplanOrig(); UfSyncEnd(ts); return d; }
                try
                {
                    AsyncWait();
                    List<Door> doors = pre ? PrePlanCbCore.Snapshot(LockedDoors()) : null;
                    RoutePlanResult r = ReplanOrig();
                    RestoreDoors(doors);
                    return r;
                }
                finally { GetOption2(kAsyncCancel); }
            }
            public RoutePlanResult ReplanOrig() { return default(RoutePlanResult); }

            public RoutePlanResult PlanFromPointHook(Vector3 startPosition)
            {
                uint rflT0 = SrcNowUs(); // routefaillog (RouteFailLog.cs)
                RouteSrcCall src = RouteSrcBegin(this, 2, startPosition);
                RoutePlanResult iam;
                if (IaAnswer(2, startPosition, out iam)) { RouteSrcEnd(this, src, false); return iam; }
                ActPlanBegin();
                byte urx = UrxBegin();
                RoutePlanResult r;
                try { r = UfPlan(2, startPosition); } finally { if (urx != 0) UrxEnd(urx); }
                RouteSrcEnd(this, src, r.mType == RoutePlanResultType.Succeeded);
                ActPlanEnd(r.mType == RoutePlanResultType.Succeeded);
                SemCapture(r);  // docs/636 spotedgememo: which goal EA's full routability plan reached
                RflPlan(this, 2, rflT0, r);
                if (urx != 0) UrxAfter(urx, 2, startPosition, r);
                if (ShortcutOn("boattrip")) { try { r = BtAfter(2, startPosition, r, rflT0); } finally { KdRescopeEnd(); } }  // boattrip (BoatTrip.cs) + retryscope (RetryScope.cs)
                IaNote(2, startPosition, r, rflT0);  // after BtAfter, as above
                r = LfsAfterPlan(2, startPosition, r);  // ladderfootshoo (LadderFoot.cs, docs/183 §9), off by default
                return BuAfterPlan(this, 2, r);  // blockeduse's way out (BlockedUse.cs, docs/686 §10), off by default
            }
            RoutePlanResult PlanFromPointAsync(Vector3 startPosition)
            {
                DoorMirror.SyncRoute(this, startPosition);
                bool pre = false;
                // docs/635 spotcut: a spotasync check's job carries the unseen-fallback MARK, so ts3native gives it the
                // [UnseenFallback] job deadline instead of the watchdog tag's uncut KdUncutCeilMs (ts3native.cpp: a marked job's
                // t_fbCapUs = ufUs whatever its tag); a cut check answers no verdict (SpotVerdict null, not cached)
                bool spotMark = SpotCutMark() && UfSend(1);
                if (spotMark) PatchCounters()[3803]++;
                try { return PlanFromPointAsyncBody(startPosition, ref pre); }
                finally { if (spotMark && UfSend(2)) SpotCutNote(); }
            }
            RoutePlanResult PlanFromPointAsyncBody(Vector3 startPosition, ref bool pre)
            {
                if (!AsyncKindStart(2, startPosition, ref pre))
                {
                    // docs/635 spotbusydefer: a spotasync check whose tagged START was refused (the worker holds the routing lock
                    // for another job) answers "no verdict now" instead of a sync plan that waits on that lock on the sim thread
                    if (SpotBusyDeferNow() || WdBusyDeferNow()) return FailFast(RoutePlanResultType.FailedBecauseNoPathToDestination);
                    RoutePlanResult d; int ts = UfSyncStart(); if (!GvuDefer(2, out d)) d = PlanFromPointOrig(startPosition); UfSyncEnd(ts); return d;
                }
                try
                {
                    AsyncWait();
                    List<Door> doors = pre ? PrePlanCbCore.Snapshot(LockedDoors()) : null;
                    RoutePlanResult r = PlanFromPointOrig(startPosition);
                    RestoreDoors(doors);
                    return r;
                }
                finally { GetOption2(kAsyncCancel); }
            }
            public RoutePlanResult PlanFromPointOrig(Vector3 startPosition) { return default(RoutePlanResult); }

            public RoutePlanResult ReplanFromPointHook(Vector3 fromPt)
            {
                uint rflT0 = SrcNowUs(); // routefaillog (RouteFailLog.cs)
                RouteSrcCall src = RouteSrcBegin(this, 3, fromPt);
                RoutePlanResult iam;
                if (IaAnswer(3, fromPt, out iam)) { RouteSrcEnd(this, src, false); return iam; }
                ActPlanBegin();
                byte urx = UrxBegin();
                RoutePlanResult r;
                try { r = UfPlan(3, fromPt); } finally { if (urx != 0) UrxEnd(urx); }
                RouteSrcEnd(this, src, r.mType == RoutePlanResultType.Succeeded);
                ActPlanEnd(r.mType == RoutePlanResultType.Succeeded);
                RflPlan(this, 3, rflT0, r);
                IaNote(3, fromPt, r, rflT0);
                if (urx != 0) UrxAfter(urx, 3, fromPt, r);
                r = LfsAfterPlan(3, fromPt, r);  // ladderfootshoo (LadderFoot.cs, docs/183 §9), off by default
                return BuAfterPlan(this, 3, r);  // blockeduse's way out (BlockedUse.cs, docs/686 §10), off by default
            }
            RoutePlanResult ReplanFromPointAsync(Vector3 fromPt)
            {
                UbCountReplan();  // docs/248
                DoorMirror.SyncRoute(this, fromPt);
                bool pre = false;
                if (!AsyncKindStart(3, fromPt, ref pre)) { RoutePlanResult d; int ts = UfSyncStart(); if (!GvuDefer(3, out d)) d = ReplanFromPointOrig(fromPt); UfSyncEnd(ts); return d; }
                try
                {
                    AsyncWait();
                    List<Door> doors = pre ? PrePlanCbCore.Snapshot(LockedDoors()) : null;
                    RoutePlanResult r = ReplanFromPointOrig(fromPt);
                    RestoreDoors(doors);
                    return r;
                }
                finally { GetOption2(kAsyncCancel); }
            }
            public RoutePlanResult ReplanFromPointOrig(Vector3 fromPt) { return default(RoutePlanResult); }

            // obstacleasync / interruptasync (ObstacleAsync.cs, default off): a townie's own Replan inside EA's obstacle wait, or
            // inside one of the three other route interrupt actions, is tagged (probe channel bits 10 + 11, a label only); ts3native
            // [RouteAsync] ObstacleKind1 starts it without Kinds bit 1 when the route's scope answer (UfPlanBody, sent before this)
            // is non-household. Counters [22053-22055] obstacle, [22056-22058] interrupt: sent / started / refused.
            // Switch off: the same read-only route test counts would [97953] / [97954] (StepAsideBCheck); errors [97955].
            // Own methods and a static: AsyncKindStart sleeps, so its locals stay those of the released body (saved stacks). Nothing
            // sleeps between the two calls. sSbTag: 0 no tag, 1 obstacle, 2 interrupt.
            static int sSbTag;
            void SbTag(IScriptProxy proxy)
            {
                sSbTag = 0;
                if (proxy == null) return;
                try
                {
                    if (OerTownieRoute(proxy)) { if (ShortcutOn("obstacleasync")) sSbTag = 1; else PatchCounters()[kSbOerWould]++; }
                    else if (IraTownieRoute(proxy)) { if (ShortcutOn("interruptasync")) sSbTag = 2; else PatchCounters()[kSbIraWould]++; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSbErr]++; }
                if (sSbTag == 0) return;
                PatchCounters()[sSbTag == 1 ? 22053 : 22056]++;
                GetOption2(kProbe | (Sims3.SimIFace.Route.RouteOption2)0x10C00UL);
            }
            static void SbTagged(bool started)
            {
                if (sSbTag != 0) PatchCounters()[(sSbTag == 1 ? 22054 : 22057) + (started ? 0 : 1)]++;
                sSbTag = 0;
            }

            bool AsyncKindStart(int kind, Vector3 p, ref bool pre)
            {
                IScriptProxy proxy = Follower;
                // docs/176: not the route's own Sim task (a boat or car follower driven from its Sim's task, another Sim's or a
                // one-shot task) but a task that may yield: foreign START (bit 61). ts3native starts it only with [RouteAsync]
                // ForeignKinds and refuses it as "Foreign" otherwise; older ts3native and the game answer false (sync as before).
                // Switch "asyncreplanforeign" (default on; ts3native decides). Counters: [246] foreign STARTs sent, [247] started.
                // docs/250 §7.1 A1 (watchdogasync): the idle check's PlanFromPoint (IsPointInLotSafelyRoutable) from the watchdog task
                // CheckIdle chose for A1 (never a household Sim, H4Core.WdRoute) sends the own START like OwnerTaskStart's kind 0, counted
                // [872] sent / [873] started. Before 2026-11-10 it took the foreign branch and never counted ([873] 0 in release runs).
                // ts3native 0.36.239 [RouteAsync] WatchdogKind2: the PlanFromPoint START carries the watchdog tag (kProbe 0x10400, as
                // OwnerTaskStart's kind 0), and ts3native starts an own kind-2 START without Kinds bit 2 only with it; it labels the
                // job (v179 wdJob*). CheckIdle picks A1 only when ts3native answers q 9 (RouteFixes.cs WdA1Would).
                bool a1 = WdA1Here(), spot = !a1 && kind == 2 && SpotAsyncHere();  // docs/616 spotasync: SafeSpot's check takes A1's tagged path
                bool wd = (a1 || spot) && ForeignEligible();
                // routableasync (docs/584 §3, default ON; for an A/B with [RouteAsync] Kinds=2): a PlanFromPoint START only from
                // EA's Sim.IsPointInLotSafelyRoutable (RoutableCacheHook, sInRoutableCheck; our SpotVerdict's calls go through it
                // too) for an unseen Sim (UfWhyCut 0, household Sims too since docs/1024); every other PlanFromPoint stays
                // sync, as with Kinds=0. [2736] STARTs let through, [2737] refused here, [2738] let through but not started.
                bool rtGate = kind == 2 && !wd && ShortcutOn("routableasync");
                if (rtGate)
                {
                    Sims3.Gameplay.Actors.Sim rs = proxy != null ? proxy.Target as Sims3.Gameplay.Actors.Sim : null;
                    if (!sInRoutableCheck || sInWdCheck || rs == null || rs.SimDescription == null || rs.SimDescription.IsPet || UfWhyCut(rs) != 0)  // docs/1024: a worker answer, household Sims too
                    { PatchCounters()[2737]++; return false; }
                    PatchCounters()[2736]++;
                }
                bool own = wd || AsyncEligible(proxy != null ? proxy.Target as Sims3.Gameplay.Actors.Sim : null, "asyncreplan");
                if (!own && !(ShortcutOn("asyncreplan") && ShortcutOn("asyncreplanforeign") && ForeignEligible())) return false;
                PreCb(kind, ref pre, rtGate);
                if (kind >= 2) { AsyncPoint(0, p.x); AsyncPoint(1, p.y); AsyncPoint(2, p.z); }
                if (wd) { if (a1) PatchCounters()[872]++; GetOption2(kProbe | (Sims3.SimIFace.Route.RouteOption2)0x10400UL); }
                SbTag(kind == 1 && own && !wd ? proxy : null);  // obstacleasync / interruptasync, before the START
                bool started = GetOption2((Sims3.SimIFace.Route.RouteOption2)((own ? kArStart : kArStart | kArForeign) | (ulong)kind << 56));
                SbTagged(started);
                if (wd && spot) { SpotAsyncStarted(started); if (!started) SpotStartRefused(); }
                else if (wd) { if (started) PatchCounters()[873]++; else WdStartRefused(proxy); }  // docs/662 §3 watchdogbusydefer
                else if (!own)
                {
                    int[] c = PatchCounters();
                    c[246]++;
                    if (started) c[247]++;
                }
                if (!started) StepAside(kind == 1 ? "Replan" : kind == 2 ? "PlanFromPoint" : "ReplanFromPoint");  // the kind's sync plan follows
                if (rtGate && !started) PatchCounters()[2738]++;
                return started;
            }

            // docs/183 JobYield: a plan about to run here (START refused, or the READY poll cap) would wait natively for the
            // route job the worker runs, blocking the whole sim thread for the rest of it. Instead this task sleeps a tick at a
            // time while ts3native answers JOBBUSY (a job runs, this is the sim thread at the task's root state), then plans
            // with no job left to wait for. Off: one switch read. Without ts3native's [RouteAsync] JobYield the game answers
            // false (bit 63 has no name) and nothing changes. Switch "jobyield" (default ON). Counters: [248] step-asides,
            // [249] ticks slept, [250] gave up at the cap (the plan then waits natively, as before).
            // jobyieldstart (default off; needs jobyield and ts3native DISCDUE; townies only): the own START and the CANCEL after the
            // collect run GetOptionHook's DiscPoll, which forces a DiscDrain when the oldest deferred footprint is >= 250 ms old, and
            // that drain waits for the running job with the sim thread stopped (Bridgeport game ji1: 49 "disc" wait samples, 1212 ms
            // at the own START and 13, 472 ms at the CANCEL). jobyieldready only skips READY polls. Here the Sim's own task first asks
            // DISCDUE (GetOption2 optHi 0x8A000000, optLo 0: true = this poll would force a drain while a job runs; bits 63 + 59 + 57
            // have no RouteOption2 name, so the game and a ts3native without it answer false and nothing changes) and, if so, sleeps
            // while JOBBUSY (StepAside: MayYield guard, 10 s cap); START / CANCEL then drain with no job to wait for. The CANCEL ask is
            // made at the end of the try, never in the finally. Counters [22049] START asks answered due, [22050] CANCEL asks answered
            // due, [22051] slept, [22052] ms slept.
            static readonly Sims3.SimIFace.Route.RouteOption2 kDiscDue = unchecked((Sims3.SimIFace.Route.RouteOption2)0x8A00000000000000UL);
            static void DueStepAside(Sims3.Gameplay.Actors.Sim sim, int slot)
            {
                if (!ShortcutOn("jobyield") || !StepTownie(sim) || !sYieldProbe.GetOption2(kDiscDue)) return;
                int[] c = PatchCounters();
                if (!ShortcutOn("jobyieldstart")) { c[kSbStartWould]++; return; }  // would (switch off): DISCDUE is read-only
                c[slot]++;
                int n0 = c[248], t0 = System.Environment.TickCount;
                StepAside();  // may sleep: outside every catch
                if (c[248] == n0) return;
                c[22051]++;
                c[22052] += unchecked(System.Environment.TickCount - t0);
            }

            // docs/183 §7 (2026-11-21): the poll goes to the plan's own route, so ts3native can (1) hold that route's records
            // (refusal reason, scope answer, stuck-check and UnseenFallback marks) while this task sleeps and put them back
            // for the plan, and (2) answer "not busy" for a route that is being followed. The sleep ends with exactly one
            // closing message (StepAsideCore.cs): the "not busy" answer itself, kJobBusyEnd at the cap, kJobBusyDrop when an
            // exception leaves the sleep (a reset: no plan follows). An older ts3native ignores the low word and the handle.
            // No step-aside while the task's Sim or the route's Sim holds an unplaced social jig (asyncjigsync, docs/240):
            // that plan is kept synchronous so the partner cannot run before AddToWorld, and a sleep here would undo it.
            // No counter slot: the "jobyield:" log line carries the session counts (asides, kept sync for a jig, resets).
            void StepAside(string ic)
            {
                if (!ShortcutOn("jobyield") || !MayYield()) return;
                IScriptProxy fp = Follower, tp = Simulator.GetProxy(Simulator.CurrentTask);
                Sims3.Gameplay.Actors.Sim rs = fp != null ? fp.Target as Sims3.Gameplay.Actors.Sim : null;
                Sims3.Gameplay.Actors.Sim ts = tp != null ? tp.Target as Sims3.Gameplay.Actors.Sim : null;
                if (!GetOption2(kJobBusy)) return;
                if (StepAsideCore.KeepSync(JigPending(ts), rs != ts ? JigPending(rs) : 0))
                {
                    sJyJig++;
                    GetOption2(kJobBusy | (Sims3.SimIFace.Route.RouteOption2)(ulong)StepAsideLoop.kOpEnd);  // the busy answer took the records
                    return;
                }
                int[] c = PatchCounters();
                c[248]++;
                int t0 = System.Environment.TickCount;
                StepAsideLoop l = default(StepAsideLoop);
                l.Begin(t0, kStepAsideMaxMs);
                try
                {
                    for (;;)
                    {
                        c[249]++;
                        Simulator.Sleep(0);
                        // shortcut: a fixed real-time cap; a job queue that stays busy longer than this gets the old native wait
                        if (!l.AfterSleep(System.Environment.TickCount)) { c[250]++; break; }
                        if (!l.Answer(GetOption2(kJobBusy))) break;
                    }
                }
                finally
                {
                    int op = l.FinalOp();
                    if (op == StepAsideLoop.kOpDrop) sJyReset++;
                    if (op != StepAsideLoop.kOpNone) GetOption2(kJobBusy | (Sims3.SimIFace.Route.RouteOption2)(ulong)op);
                }
                StepAsideNote(ic, l, unchecked(System.Environment.TickCount - t0), rs, ts, fp);
            }
            // The step-asides with no route of their own (JobYieldRoad.cs spawn / turn-in-place / road / traffic sites,
            // BoatTrip.cs boarding): the poll goes through sYieldProbe (handle 0), so ts3native holds no records for them and
            // the old loop stays as it was.
            static void StepAside()
            {
                if (!ShortcutOn("jobyield") || !MayYield() || !sYieldProbe.GetOption2(kJobBusy)) return;
                int[] c = PatchCounters();
                c[248]++;
                int t0 = System.Environment.TickCount;
                do
                {
                    c[249]++;
                    Simulator.Sleep(0);
                    // shortcut: a fixed real-time cap; a job queue that stays busy longer than this gets the old native wait
                    if (unchecked(System.Environment.TickCount - t0) >= kStepAsideMaxMs) { c[250]++; return; }
                } while (sYieldProbe.GetOption2(kJobBusy));
            }
            static int sJyJig, sJyReset, sJyLogMinute, sJyLogged;
            const int kJyLinesPerMin = 30;
            // log only, after the closing message (the lines go through a route with handle 0, never this route's records)
            static void StepAsideNote(string ic, StepAsideLoop l, int ms, Sims3.Gameplay.Actors.Sim rs, Sims3.Gameplay.Actors.Sim ts, IScriptProxy fp)
            {
                int minute = System.Environment.TickCount / 60000;
                if (minute != sJyLogMinute) { sJyLogMinute = minute; sJyLogged = 0; }
                if (sJyLogged++ >= kJyLinesPerMin) return;
                try
                {
                    object ft = fp != null ? fp.Target : null;
                    string who = rs != null ? rs.FullName : ft != null ? ft.GetType().Name : "no follower";
                    string task = ts == null ? "a non-Sim task" : ts == rs ? "own task" : ts.FullName + "'s task";
                    Sims3.Gameplay.Interactions.InteractionInstance ia = rs != null ? rs.CurrentInteraction : null;
                    int[] c = PatchCounters();
                    DiagLine("jobyield: " + ic + ", " + l.Ticks + " ticks " + ms + " ms, " + StepAsideCore.EndName(l.End) + ", " + who + " in " + task
                        + ", " + (ia != null ? ia.GetType().Name : "no interaction") + "; session: asides " + c[248] + " capped " + c[250]
                        + ", kept sync for a jig " + sJyJig + ", resets " + sJyReset);
                }
                catch (Exception) { }
            }
            const int kStepAsideMaxMs = 10000;
            static readonly Sims3.SimIFace.Route.RouteOption2 kJobBusy = unchecked((Sims3.SimIFace.Route.RouteOption2)0x8500000000000000UL);
            const ulong kJobBusyReadyOwn = 3;  // docs/664: JOBBUSY op 3, AsyncWait's READY gate on the plan's own route
            bool ReadyOwnBusy(int[] c)
            {
                c[6036]++;
                bool busy = GetOption2(kJobBusy | (Sims3.SimIFace.Route.RouteOption2)kJobBusyReadyOwn);
                c[busy ? 6038 : 6037]++;
                return busy;
            }
            // docs/163 §10 PROBE mark (ts3native ScProbeMark): bits 63 + 58 + 57, no name; the game and older ts3native answer false
            static readonly Sims3.SimIFace.Route.RouteOption2 kProbe = unchecked((Sims3.SimIFace.Route.RouteOption2)0x8600000000000000UL);
            void AsyncPoint(int i, float f)
            {
                FloatBits b = default(FloatBits);
                b.F = f;
                GetOption2((Sims3.SimIFace.Route.RouteOption2)(kArPoint | (ulong)i << 56 | b.U));
            }

            const Sims3.SimIFace.Route.RouteOption kAsyncStart = (Sims3.SimIFace.Route.RouteOption)0x0400000000000000L;
            const Sims3.SimIFace.Route.RouteOption2 kAsyncReady = (Sims3.SimIFace.Route.RouteOption2)0x0400000000000000L;
            const Sims3.SimIFace.Route.RouteOption2 kAsyncCancel = (Sims3.SimIFace.Route.RouteOption2)0x4400000000000000L;
            const ulong kArStart = 0x0C00000000000000UL, kArPoint = 0x1C00000000000000UL, kArForeign = 0x2000000000000000UL;
            const int kAsyncMaxPolls = 1000;

            // What Plan leaves after a real failure, minus the blocker (so no fail-path plans): empty paths, invalid start points.
            RoutePlanResult FailFast(RoutePlanResultType type)
            {
                RoutePlanResult res = default(RoutePlanResult);
                res.mType = type;
                return FailFast(res);
            }

            // the same, with a recorded result (failrepeat keeps the blocker fields of the failure it repeats)
            RoutePlanResult FailFast(RoutePlanResult res)
            {
                ClearPaths();
                PlanResult = res;
                if (sStartFields == null)
                {
                    const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic;
                    Type t = typeof(ScriptCore.Route);
                    sStartFields = new FieldInfo[] { t.GetField("mOriginalStartPoint", f), t.GetField("mCurrentStartPoint", f), t.GetField("mPlanStartPoint", f) };
                }
                foreach (FieldInfo fi in sStartFields)
                    if (fi != null) fi.SetValue(this, Vector3.Invalid);
                return res;
            }
            static FieldInfo[] sStartFields;

            // ---- iafailmemo (contributor, default off, townies only) ----
            // A townie whose plan failed with an empty path asks again for the same interaction from the same lot to the same lot
            // (AI pushes, GoHome retries, routing loops of a failing interaction). The failure is remembered by Sim, interaction type
            // name, start lot, goal lot (0 = street / open world) and route options (IaOpts); the same ask within IaFailMemo.kWindowMs
            // (120 s real time) from any spot on that lot to any spot on that lot gets the remembered failure without planning
            // (FailFast, as failrepeat does). The Sim still fails its interaction as before, without the repeat plan. Plans with no
            // interaction and street goals are never remembered. Active-household, selected and no-household Sims are never
            // remembered or answered. Counters [4080] remembered, [4081] answered, [4082] ms of the remembered plans the answers
            // stood for. First 20 lines logged.
            static readonly IaFailMemo sIaMemo = new IaFailMemo();
            static int sIaLogged;
            Sims3.Gameplay.Actors.Sim IaSim(int kind, Vector3 from, out Vector3 start, out Vector3 goal)
            {
                start = Vector3.Invalid; goal = Vector3.Invalid;
                IScriptProxy f = Follower;
                Sims3.Gameplay.Actors.Sim sim = f != null ? f.Target as Sims3.Gameplay.Actors.Sim : null;
                if (sim == null) return null;  // docs/1024 §4: household Sims too
                start = kind >= 2 ? from : sim.Position;
                goal = GetApproximateOriginalDestination();
                return sim;
            }
            static string IaName(Sims3.Gameplay.Actors.Sim sim)
            {
                Sims3.Gameplay.Interactions.InteractionInstance ia = sim.CurrentInteraction;
                return ia != null ? ia.GetType().Name : null;
            }
            static ulong IaLot(Vector3 v)
            {
                Lot lot = v != Vector3.Invalid ? LotManager.GetLotAtPoint(v) : null;
                return lot != null && !lot.IsWorldLot ? lot.LotId : 0UL;
            }
            // the route options that change what a plan can reach (part of the memo key)
            static ulong IaOpts(ScriptCore.Route r)
            {
                ulong b = 0;
                if (r.GetOption(Sims3.SimIFace.Route.RouteOption.EnableWaterPlanning)) b |= 1;
                if (r.GetOption(Sims3.SimIFace.Route.RouteOption.EnablePondPlanning)) b |= 2;
                if (r.GetOption2(Sims3.SimIFace.Route.RouteOption2.EnablePlanningAsBoat)) b |= 4;
                if (r.GetOption2(Sims3.SimIFace.Route.RouteOption2.BeginAsBoat)) b |= 8;
                if (r.GetOption2(Sims3.SimIFace.Route.RouteOption2.EndAsBoat)) b |= 16;
                if (r.GetOption2(Sims3.SimIFace.Route.RouteOption2.DisablePlanningOnLand)) b |= 32;
                if (r.GetOption2(Sims3.SimIFace.Route.RouteOption2.DestinationMustBeInDeepWater)) b |= 64;
                if (r.GetOption2(Sims3.SimIFace.Route.RouteOption2.RouteAsMermaid)) b |= 128;
                if (r.GetOption(Sims3.SimIFace.Route.RouteOption.RouteAsGhost)) b |= 256;
                if (r.GetOption(Sims3.SimIFace.Route.RouteOption.EnablePlanningAsCar)) b |= 512;
                if (r.GetOption(Sims3.SimIFace.Route.RouteOption.BeginAsCar)) b |= 1024;
                if (r.GetOption(Sims3.SimIFace.Route.RouteOption.DisablePlanningAsPedestrian)) b |= 2048;
                if (r.GetOption(Sims3.SimIFace.Route.RouteOption.EnableSubwayPlanning)) b |= 4096;
                if (r.GetOption(Sims3.SimIFace.Route.RouteOption.EnableUFOPlanning)) b |= 8192;
                return b;
            }
            static void IaLog(string what, string ia, Sims3.Gameplay.Actors.Sim sim, int kind, Vector3 start, Vector3 goal, int ms, RoutePlanResult r)
            {
                if (sIaLogged >= 20) return;
                sIaLogged++;
                DiagLine("iafailmemo: " + what + " " + ia + ", " + sim.FullName + ", " + kRflKind[kind & 3] + " " + r.mType + " blocker " + r.mBlockerType + ", " + ms + " ms, start " + V(start) + ", goal " + V(goal));
            }
            bool IaAnswer(int kind, Vector3 from, out RoutePlanResult res)
            {
                res = default(RoutePlanResult);
                if (!ShortcutOn("iafailmemo") || sIaMemo.Count == 0) return false;
                try
                {
                    Vector3 start, goal;
                    Sims3.Gameplay.Actors.Sim sim = IaSim(kind, from, out start, out goal);
                    if (sim == null || !sIaMemo.HasSim(sim.ObjectId.Value)) return false;
                    string ia = IaName(sim);
                    object o;
                    int ms;
                    if (!sIaMemo.Answer(sim.ObjectId.Value, ia, IaLot(start), IaLot(goal), IaOpts(this), System.Environment.TickCount, out o, out ms)) return false;
                    int[] c = PatchCounters();
                    c[4081]++;
                    c[4082] += ms;
                    res = FailFast((RoutePlanResult)o);
                    IaLog("answered", ia, sim, kind, start, goal, ms, res);
                    return true;
                }
                catch (Exception) { return false; }  // on any doubt the Sim plans as usual
            }
            void IaNote(int kind, Vector3 from, RoutePlanResult r, uint t0)
            {
                if (r.mType == RoutePlanResultType.Succeeded || !ShortcutOn("iafailmemo")) return;
                try
                {
                    Vector3 start, goal;
                    Sims3.Gameplay.Actors.Sim sim = IaSim(kind, from, out start, out goal);
                    if (sim == null) return;
                    string ia = IaName(sim);
                    ulong gl = IaLot(goal);
                    if (!IaFailMemo.Remembers(true, r.mDistanceTotal, ia, gl)) return;
                    int ms = unchecked((int)((SrcNowUs() - t0) / 1000));
                    sIaMemo.Remember(sim.ObjectId.Value, ia, IaLot(start), gl, IaOpts(this), System.Environment.TickCount, ms, r);
                    PatchCounters()[4080]++;
                    IaLog("remembered", ia, sim, kind, start, goal, ms, r);
                }
                catch (Exception) { }
            }

            // ---- unseenrelax (contributor, ON since import 2026-11-20, townies only) ----
            // For an unseen Sim (UfWhyCut 0, household Sims too since docs/1024; never a no-household Sim; not a stuck-check, own-check,
            // routability probe or unseen-fallback leg plan) the plan runs without three route options, put back right after it
            // (finally): ReplanToFindObstacleWhenPathPlanFails 0x100 (a failing plan runs again only to name the blocker for the
            // route-fail reaction nobody sees), BlockedByPeople 0x4 and BlockedByDynamicFootprints 0x1000. Counters [4078] relaxed
            // plans (at least one bit was set and cleared), [4079] relaxed plans that still failed (first 10 logged).
            static int sUrxLogged;
            byte UrxBegin()
            {
                if (!ShortcutOn("unseenrelax")) return 0;
                try
                {
                    IScriptProxy f = Follower;
                    Sims3.Gameplay.Actors.Sim sim = f != null ? f.Target as Sims3.Gameplay.Actors.Sim : null;
                    if (sim == null || sim.Household == null) return 0;  // docs/1024: relaxed route options apply to household Sims too
                    if (sStuckIn || sInOwnCheck || sInRoutableCheck || sUfInLeg || UfWhyCut(sim) != 0) return 0;
                    bool a = GetOption(Sims3.SimIFace.Route.RouteOption.ReplanToFindObstacleWhenPathPlanFails), p = GetOption(Sims3.SimIFace.Route.RouteOption.BlockedByPeople),
                        d = GetOption(Sims3.SimIFace.Route.RouteOption.BlockedByDynamicFootprints);
                    byte bits = (byte)((a ? 1 : 0) | (p ? 2 : 0) | (d ? 4 : 0));
                    if (bits == 0) return 0;
                    if (a) SetOption(Sims3.SimIFace.Route.RouteOption.ReplanToFindObstacleWhenPathPlanFails, false);
                    if (p) SetOption(Sims3.SimIFace.Route.RouteOption.BlockedByPeople, false);
                    if (d) SetOption(Sims3.SimIFace.Route.RouteOption.BlockedByDynamicFootprints, false);
                    PatchCounters()[4078]++;
                    return bits;
                }
                catch (Exception) { return 0; }
            }
            // always (finally): the bits go back to what they were
            void UrxEnd(byte m)
            {
                if ((m & 1) != 0) SetOption(Sims3.SimIFace.Route.RouteOption.ReplanToFindObstacleWhenPathPlanFails, true);
                if ((m & 2) != 0) SetOption(Sims3.SimIFace.Route.RouteOption.BlockedByPeople, true);
                if ((m & 4) != 0) SetOption(Sims3.SimIFace.Route.RouteOption.BlockedByDynamicFootprints, true);
            }
            void UrxAfter(byte m, int kind, Vector3 from, RoutePlanResult r)
            {
                if (r.mType == RoutePlanResultType.Succeeded) return;
                try
                {
                    PatchCounters()[4079]++;
                    if (sUrxLogged >= 10) return;
                    sUrxLogged++;
                    IScriptProxy f = Follower;
                    Sims3.Gameplay.Actors.Sim sim = f != null ? f.Target as Sims3.Gameplay.Actors.Sim : null;
                    if (sim == null) return;
                    Vector3 start = kind >= 2 ? from : sim.Position, goal = GetApproximateOriginalDestination();
                    DiagLine("unseenrelax: relaxed plan failed " + r.mType + " blocker " + r.mBlockerType + ", path " + r.mDistanceTotal.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m, "
                        + sim.FullName + ", " + kRflKind[kind & 3] + ", cleared " + (((m & 1) != 0 ? "replan " : "") + ((m & 2) != 0 ? "people " : "") + ((m & 4) != 0 ? "dynamic" : "")).TrimEnd() + ", start " + V(start) + ", goal " + V(goal));
                }
                catch (Exception) { }
            }
        }

        [StructLayout(LayoutKind.Explicit)]
        struct FloatBits { [FieldOffset(0)] public float F; [FieldOffset(0)] public uint U; }

        // Whether a Simulator.Sleep here is safe. CheckYieldingContext only tests for a current task; EA's yield also needs
        // the running code to be the task's own top-level interpreter state, not a native->managed call made during the
        // task, or the game aborts on "interp.c:3595 `pState->yieldReturn' not met" (docs/18 "Crash: yield in a nested
        // call"). ts3native answers that through GetOption2 bit 58|61 (true = may not yield) on any Route, here one with
        // handle 0. Without ts3native the game answers false (handle 0 has no route), so the old rule applies.
        static bool MayYield()
        {
            return Simulator.CheckYieldingContext(false) && !sYieldProbe.GetOption2(kNoYield);
        }
        static readonly ScriptCore.Route sYieldProbe = new ScriptCore.Route();
        const Sims3.SimIFace.Route.RouteOption2 kNoYield = (Sims3.SimIFace.Route.RouteOption2)0x2400000000000000L;

        // Unseen townie on foot, not a pet or horse (their routes carry their own follower/owner logic).
        static bool BackoffEligible(Sims3.Gameplay.Actors.Sim sim)
        {
            return sim.SimDescription != null && !sim.SimDescription.IsPet && TownieUnseen(sim, null);
        }

        // Drops expired entries; if all are live (a burst of distinct failures), starts over rather than grow.
        static void PruneBackoff(long now)
        {
            List<BackoffKey> dead = new List<BackoffKey>();
            foreach (KeyValuePair<BackoffKey, BackoffEntry> kv in sBackoff)
                if (now >= kv.Value.Until || kv.Value.From > now) dead.Add(kv.Key);
            foreach (BackoffKey k in dead) sBackoff.Remove(k);
            if (sBackoff.Count >= kMaxBackoffEntries) { sBackoff.Clear(); CapCount(kCBackoffClears); }
        }

        const float kBackoffMinutes = 30f, kBackoffMinDistance = 5f;
        const int kMaxBackoffEntries = 2048;
        static readonly long kBackoffTicks = Sims3.Gameplay.Utilities.SimClock.ConvertToTicks(kBackoffMinutes, Sims3.Gameplay.Utilities.TimeUnit.Minutes);
        static readonly Dictionary<BackoffKey, BackoffEntry> sBackoff = new Dictionary<BackoffKey, BackoffEntry>(new BackoffKeyComparer());

        struct BackoffEntry { public long From, Until; public RoutePlanResultType Type; }

        const int kFailRepeatMs = 500;
        struct FailEntry { public int Tick, Ms; public Vector3 Start; public RoutePlanResult Result; }
        static readonly Dictionary<BackoffKey, FailEntry> sFailRepeat = new Dictionary<BackoffKey, FailEntry>(new BackoffKeyComparer());

        // Follower object id plus the destination's 1 m cell (x, height, z).
        struct BackoffKey
        {
            public readonly ulong Sim;
            public readonly int X, Y, Z;
            public BackoffKey(ulong sim, Vector3 p)
            {
                Sim = sim;
                X = (int)Math.Floor(p.x); Y = (int)Math.Floor(p.y); Z = (int)Math.Floor(p.z);
            }
        }

        // explicit comparer: the default one boxes structs on every lookup in this Mono
        class BackoffKeyComparer : IEqualityComparer<BackoffKey>
        {
            public bool Equals(BackoffKey a, BackoffKey b) { return a.Sim == b.Sim && a.X == b.X && a.Y == b.Y && a.Z == b.Z; }
            public int GetHashCode(BackoffKey k) { return k.Sim.GetHashCode() ^ (k.X * 73856093) ^ (k.Y * 19349663) ^ (k.Z * 83492791); }
        }
    }
}
