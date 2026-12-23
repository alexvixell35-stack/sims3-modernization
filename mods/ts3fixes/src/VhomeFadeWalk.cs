using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/783 vhomefadewalk (tuning kVhomeFadeWalk, default off) and the vhomenodest lines (logging only, routefaillog).
    // [verified, decompiled Sim.GoToVirtualHome.GoToVirtualHomeInternal.Run] A townie with a virtual home (apartment
    // resident, service or role Sim) going home routes with RouteInsideShell (shell lots) or RouteToLot (Lot.PlanToLot ->
    // Route.PlanToLotCore, one LotDestination). When that route fails, EA's only fallback is the next line:
    // FadeOut(yield, destroyObject), so a Sim the player is looking at vanishes where it stands. A user log (12-09) has 14
    // such plans, 11 of them for Sims on screen, all FailedBecauseNoDestinationSpecified in 0 ms (the planner had no
    // destination point left for the lot; why is not in that log: the vhomenodest line below records the lot's facts).
    // Fix: when EA's route of that run fails for a Sim someone may see (UfWhy), the Sim first walks (an ordinary route, no
    // teleport) to the road spot EA's own off-screen search gives (World.FindPlaceOnRoadOffScreen, 200 m, as EA's service
    // code), then EA's fade runs as before. Unseen Sims, household and selectable Sims, and runs where the Sim already
    // stands on the lot are left to EA. Nothing else in Run changes (the public-area reaction, NPC door, elevators).
    // Hooks (installed only when the switch is on at load, ApplyTuned): RoutingComponent.RouteToLot and
    // ShellWithDoor.RouteInsideShell answer as EA; the walk runs only inside a GoToVirtualHomeInternal run of the same task
    // and Sim (context set by RouteFixes.cs VirtualHomeHook).
    // Counters: [8500] walked off before the fade (on), [8501] would walk (off, package built on), [8502] unseen, EA's fade,
    // [8503] no road spot or the walk failed (EA's fade), [8504] errors, [8505] vhomenodest plans seen, [8506] lines written,
    // [8507] probe lines naming the placed NPC (RhEntry627.cs), [8508] resident spot outcome lines (ResidentSpawnSlot.cs),
    // [8509] spare.
    public static partial class Fixes
    {
        // SfwPoll of v0.3.6, used only by the kept released bodies
        static void SfwPoll(Sim w, InteractionInstance go, DateAndTime start)
        {
            try
            {
                bool gone = w == null || w.HasBeenDestroyed || w.InteractionQueue == null;
                bool over = gone || !w.InteractionQueue.HasInteraction(go);
                bool seen = !gone && VfwSeen(w);
                if (!VhomeFadeWalkCore.FadeNow(over, seen, SimClock.ElapsedTime(TimeUnit.Minutes, start))) return;
                if (w != null) SfwStop(w.ObjectId.Value);
                if (gone) return;
                if (!over) w.InteractionQueue.CancelInteraction(go, false);
                PatchCounters()[8718]++;
                SfwFade(w);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[8719]++; if (w != null) SfwStop(w.ObjectId.Value); }
        }
        // SfwWalkOff of v0.3.6, used only by the kept released bodies
        static void SfwWalkOff(Sim w)
        {
            int[] c = PatchCounters();
            bool queued = false;
            try
            {
                Vector3 spot;
                if (!w.HasBeenDestroyed && VfwRoadSpot(w.Position, out spot))
                {
                    Terrain.GoHere go = Terrain.GoHere.SameLotSingleton.CreateInstance(Terrain.Singleton, w, new InteractionPriority(InteractionPriorityLevel.High), true, false) as Terrain.GoHere;
                    if (go != null)
                    {
                        go.SetDestination(spot, Terrain.GoHere.DestinationType.OnTerrain);
                        queued = w.InteractionQueue.AddNext(go);
                    }
                    if (queued)
                    {
                        ulong id = w.ObjectId.Value;
                        DateAndTime start = SimClock.CurrentTime();
                        AlarmHandle old;
                        if (sSfwAlarms.TryGetValue(id, out old)) AlarmManager.Global.RemoveAlarm(old);
                        if (sSfwAlarms.Count >= 32) SfwFlushDead();
                        // no owner: a reset of the worker must not drop the alarm (the fade would never run)
                        sSfwAlarms[id] = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, delegate { SfwPoll(w, go, start); }, 1f, TimeUnit.Minutes,
                            "ts3fixes servicefadewalk", AlarmType.NeverPersisted, null);
                        c[8714]++;
                        VfwLog(w, w.LotCurrent, "service ended: walks toward an off-screen road spot " + (spot - w.Position).Length().ToString("0") + " m away, EA's fade after");
                        return;
                    }
                }
                c[8717]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[8719]++; }
            if (!queued) SfwFade(w);
        }
        static bool sVfwPatched;
        static bool sVfwForceFail;  // repro only (VhomeFadeWalkForce "fail"): EA's route of the test Sim's run answers false unplanned
        static readonly Dictionary<ulong, KeyValuePair<Sim, Lot>> sVfwCtx = new Dictionary<ulong, KeyValuePair<Sim, Lot>>();

        static void ApplyVhomeFadeWalk()
        {
            if (!ShortcutOn("vhomefadewalk")) { AppliedLog().Add("vhomefadewalk: off at load, not patched"); return; }
            Patch(typeof(RoutingComponent), "RouteToLot", new Type[] { typeof(ulong) }, typeof(VfwLotHook), "LotHook", "LotOrig");
            Patch(typeof(ShellWithDoor), "RouteInsideShell", new Type[] { typeof(Sim) }, typeof(VfwShellHook), "ShellHook", "ShellOrig");
            // docs/783 §3: GoToVirtualHome.Run's own fade (no lot to go to, or the inner run could not be pushed)
            Patch(typeof(GameObject), "FadeOut", new Type[] { typeof(bool), typeof(bool) }, typeof(VfwFadeHook), "FadeHook", "FadeOrig");
            sVfwPatched = true;
        }

        // From VirtualHomeHook around EA's Run: this task's run, its Sim and target. EA's fade never returns (the Sim is
        // destroyed while its task sleeps), so an entry can outlive its run: capped, and dead Sims are never acted on.
        internal static bool VfwEnter(Sim sim, Lot target)
        {
            WhOpenVh(sim);  // vhomewalk's count before EA's Run, for the walk-style hand-over at a save (WalkHand.cs); VirtualHomeHook is the only caller
            if (!sVfwPatched || sim == null) return false;
            if (sVfwCtx.Count >= 64) sVfwCtx.Clear();
            sVfwCtx[Simulator.CurrentTask.Value] = new KeyValuePair<Sim, Lot>(sim, target);
            return true;
        }
        // world quit (Instantiator): Sim and Lot refs of the walks of the world that ended; its alarms went with its alarm manager
        public static void VhomeFadeWalkWorldQuit() { FixGateCore.Forget(sVfwCtx); FixGateCore.Forget(sSfwAlarms); }

        internal static void VfwLeave(bool entered) { if (entered) sVfwCtx.Remove(Simulator.CurrentTask.Value); }

        static bool VfwCtx(Sim sim, out Lot target)
        {
            target = null;
            KeyValuePair<Sim, Lot> e;
            if (sim == null || !sVfwCtx.TryGetValue(Simulator.CurrentTask.Value, out e) || e.Key != sim || sim.HasBeenDestroyed) return false;
            target = e.Value;
            return true;
        }

        static bool VfwForced(Sim sim) { Lot t; return sVfwForceFail && sim != null && sim == sVfwTest && VfwCtx(sim, out t); }

        static void VfwAfterFail(Sim sim)
        {
            Lot target;
            if (!VfwCtx(sim, out target)) return;
            int[] c = PatchCounters();
            try
            {
                if (sim.HasBeenDestroyed) return;
                bool household = false;  // docs/1024: an ordinary walk before EA's fade, every Sim
                int v = VhomeFadeWalkCore.Decide(ShortcutOn("vhomefadewalk"), true, household, sim.LotCurrent != target, VfwStanding(sim), VfwSeen(sim));
                if (v == VhomeFadeWalkCore.kExempt) return;
                if (v == VhomeFadeWalkCore.kUnseen) { c[8502]++; return; }
                if (v == VhomeFadeWalkCore.kWould) { c[8501]++; VfwLog(sim, target, "would walk off first (switch off), EA fades it here"); return; }
                VfwWalkHere(sim, target, 8500, 8503);
            }
            catch (ResetException) { throw; }
            catch (Exception err) { c[8504]++; ErrText("vhomefadewalk", err); }
        }

        // EA's own off-screen road spot for a Sim at start (World.FindPlaceOnRoadOffScreen, 30 m then 200 m, as EA's service
        // code); the first answer of each ask that GoalOk takes. sVfwNoSpot says why none was taken (for the log line).
        static string sVfwNoSpot;
        static bool VfwRoadSpot(Vector3 start, out Vector3 spot)
        {
            spot = Vector3.Invalid;
            sVfwNoSpot = null;
            foreach (float ask in VhomeFadeWalkCore.kAsks)
            {
                Vector3[] pos;
                Quaternion[] rot;
                if (!World.FindPlaceOnRoadOffScreen(null, start, FindPlaceOnRoadOption.FootpathOrSidewalk, ask, out pos, out rot) || pos == null || pos.Length == 0)
                {
                    sVfwNoSpot = (sVfwNoSpot != null ? sVfwNoSpot + ", " : "") + ask.ToString("0") + " m: none";
                    continue;
                }
                foreach (Vector3 p in pos)
                    if (VhomeFadeWalkCore.GoalOk((p - start).Length(), ask)) { spot = p; return true; }
                sVfwNoSpot = (sVfwNoSpot != null ? sVfwNoSpot + ", " : "") + ask.ToString("0") + " m: " + pos.Length + " refused (first " + (pos[0] - start).Length().ToString("0.0") + " m)";
            }
            return false;
        }

        // On the Sim's own task (EA's DoRoute refuses another): an ordinary walk toward that spot, then the caller's EA fade.
        static void VfwWalkHere(Sim sim, Lot target, int walkedSlot, int failSlot)
        {
            int[] c = PatchCounters();
            Vector3 start = sim.Position, spot;
            if (!VfwRoadSpot(start, out spot)) { c[failSlot]++; VfwLog(sim, target, "no off-screen road spot (" + sVfwNoSpot + "), EA fades it here"); return; }
            Route r = sim.CreateRoute();
            r.DoRouteFail = false;
            r.PlanToPointRadius(spot, 2f);
            bool walked = r.PlanResult.Succeeded() && sim.DoRoute(r);
            c[walked ? walkedSlot : failSlot]++;
            VfwLog(sim, target, (walked ? "walked off " : "walk off failed after ") + (sim.Position - start).Length().ToString("0") + " m toward an off-screen road spot, then EA's fade");
        }

        // In the world and not parented (a boat's driver, a car's passenger, a carried Sim): only such a Sim is walked.
        static bool VfwStanding(Sim sim) { return sim.Parent == null && sim.InWorld; }

        // UfWhy calls a Sim seen when the game is not live (travel, shutdown, build mode): never walk then.
        static bool VfwSeen(Sim sim)
        {
            return GameStates.IsLiveState && !GameStates.IsTravelling && !GameStates.IsWorldShuttingDown && UfWhy(sim) != 0;
        }

        static int sVfwMinute, sVfwInMinute;
        static void VfwLog(Sim sim, Lot target, string what)
        {
            int minute = System.Environment.TickCount / 60000;
            if (minute != sVfwMinute) { sVfwMinute = minute; sVfwInMinute = 0; }
            if (sVfwInMinute++ >= 10) return;
            PatchCounters()[8506]++;
            DiagLine("vhomefadewalk: " + sim.FullName + " 0x" + sim.SimDescription.SimDescriptionId.ToString("X") + ", home " + VfwLotFacts(target) + ": " + what);
        }

        // vhomenodest (logging only, routefaillog; from RouteFailLog.RflPlan for every failed plan): a plan with no
        // destination for a Sim (or the boat it drives) whose current interaction is GoToVirtualHomeInternal or VisitLot.
        // Says which lot gave none and what it has, so the next log names the cause. VisitLot's are mostly EA's mailbox
        // route on a lot with a callbox and no mailbox (Lot.RouteToMailbox returns an unplanned route that VisitLot still
        // runs; it then plans to the lot): harmless, 0 ms, no fade.
        static void VfwNoDest(IScriptProxy f, RoutePlanResult res)
        {
            if (res.mType != RoutePlanResultType.FailedBecauseNoDestinationSpecified || f == null) return;
            int[] c = PatchCounters();
            try
            {
                Boat boat = f.Target as Boat;
                Sim sim = boat != null ? boat.Driver : f.Target as Sim;
                if (sim == null || sim.SimDescription == null) return;
                InteractionInstance ia = sim.CurrentInteraction;
                string kind = ia is Sim.GoToVirtualHome.GoToVirtualHomeInternal ? "GoToVirtualHomeInternal" : ia is VisitLot ? "VisitLot" : null;
                if (kind == null) return;
                c[8505]++;
                if (!ShortcutOn("routefaillog")) return;
                int minute = System.Environment.TickCount / 60000;
                if (minute != sVfwMinute) { sVfwMinute = minute; sVfwInMinute = 0; }
                if (sVfwInMinute++ >= 10) return;
                c[8506]++;
                Lot at = sim.LotCurrent;
                DiagLine("vhomenodest: " + sim.FullName + " 0x" + sim.SimDescription.SimDescriptionId.ToString("X") + ", " + kind
                    + (boat != null ? " driving " + boat.GetType().Name : "") + ", to " + VfwLotFacts(ia.Target as Lot)
                    + ", virtual home " + VfwLotFacts(sim.SimDescription.VirtualLotHome) + ", from lot 0x" + (at != null ? at.LotId.ToString("X") : "0")
                    + " level " + sim.Level + " at " + V(sim.Position) + ", " + (UfWhy(sim) != 0 ? "seen" : "unseen"));
            }
            catch (Exception err) { c[8504]++; ErrText("vhomefadewalk", err); }
        }

        static string VfwLotFacts(Lot lot)
        {
            if (lot == null) return "none";
            if (lot.IsWorldLot) return "world lot";
            BuildableShell[] shells = lot.BuildableShells;
            Vector3[] entry = lot.LotEntryPnts;
            return "lot 0x" + lot.LotId.ToString("X") + " (" + (lot.IsResidentialLot ? "residential" : "community")
                + ", shells " + (shells != null ? shells.Length : 0) + (shells != null && shells.Length > 0 ? " main door " + (shells[0].MainEntranceDoor != null ? "yes" : "no") : "")
                + ", entry points " + (entry != null ? entry.Length : 0) + ", mailbox " + (lot.FindMailbox() != null ? "yes" : "no")
                + ", callbox " + (lot.FindCallbox() != null ? "yes" : "no") + ", virtual slots " + (lot.HasVirtualResidentialSlots ? "yes" : "no") + ")";
        }

        public class VfwLotHook
        {
            public bool LotHook(ulong lotId)
            {
                Sim sim = sVfwCtx.Count > 0 ? ((RoutingComponent)(object)this).Owner as Sim : null;
                bool ok = sim != null && VfwForced(sim) ? false : LotOrig(lotId);
                if (!ok && sim != null) VfwAfterFail(sim);
                return ok;
            }
            public bool LotOrig(ulong lotId) { return false; } // receives RoutingComponent.RouteToLot(ulong)'s original header
        }

        public class VfwShellHook
        {
            public bool ShellHook(Sim actor)
            {
                bool ok = sVfwCtx.Count > 0 && VfwForced(actor) ? false : ShellOrig(actor);
                if (!ok && sVfwCtx.Count > 0) VfwAfterFail(actor);
                return ok;
            }
            public bool ShellOrig(Sim actor) { return false; } // receives ShellWithDoor.RouteInsideShell's original header
        }

        // docs/783 §3, vhomefadewalk: GoToVirtualHome.Run (the outer interaction) fades the Sim where it stands when it found
        // no lot to go to or could not push GoToVirtualHomeInternal: FadeOut(yield, destroyObject) on the Sim's own task.
        // Same rule as the inner run (seen townie, not household); the walk runs first, then EA's fade.
        public class VfwFadeHook
        {
            public void FadeHook(bool yield, bool destroyObject)
            {
                if (yield && destroyObject && sVfwPatched)
                {
                    Sim sim = ((GameObject)(object)this) as Sim;
                    if (sim != null) VfwOuterFade(sim);
                }
                FadeOrig(yield, destroyObject);
            }
            public void FadeOrig(bool yield, bool destroyObject) { } // receives GameObject.FadeOut(bool, bool)'s original body
        }

        static void VfwOuterFade(Sim sim)
        {
            int[] c = PatchCounters();
            try
            {
                if (sim.HasBeenDestroyed || sim.SimDescription == null) return;
                InteractionInstance ia = sim.CurrentInteraction;
                if (ia == null || ia.GetType() != typeof(Sim.GoToVirtualHome) || Simulator.CurrentTask != sim.ObjectId) return;
                bool household = false;  // docs/1024: an ordinary walk before EA's fade, every Sim
                int v = VhomeFadeWalkCore.Decide(ShortcutOn("vhomefadewalk"), true, household, true, VfwStanding(sim), VfwSeen(sim));
                if (v == VhomeFadeWalkCore.kExempt) return;
                if (v == VhomeFadeWalkCore.kUnseen) { c[8712]++; return; }
                if (v == VhomeFadeWalkCore.kWould) { c[8711]++; VfwLog(sim, null, "GoToVirtualHome found no lot: would walk off first (switch off), EA fades it here"); return; }
                VfwWalkHere(sim, null, 8710, 8713);
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[8719]++; }
        }

        // ---- servicefadewalk (docs/783 §3, tuning kServiceFadeWalk, default off) ----
        // [verified, decompiled ServiceSituation] LeaveLot.OnEnterFailed pushes DriveAwayInServiceCar with OnRouteFailed =
        // Exit(); Exit runs ServiceSituation.CleanUp, which fades a service worker with no virtual home where it stands
        // (ResetParentingHierarchy, FadeOut(false, destroyObject)): a maid, repairman or other worker whose drive-away failed
        // vanishes on the player's lot in view. CleanUp runs on whatever task ends the situation (the interaction queue's
        // failure callback, a cancel from another task), so no walk can run inside it. Fix: when that fade would hit a worker
        // someone sees (standing on a lot, shown, not a household Sim, no game-state change pending), EA's CleanUp runs with
        // its destroy flag lowered for the one call, then the worker gets EA's own Go Here (an ordinary walk, no teleport)
        // to the off-screen road spot EA's search gives, and EA's fade (same two calls) runs from a 1-minute alarm once the
        // walk is over, nobody sees the worker, or after 30 sim-minutes. Unseen workers and every other case: EA as is.
        // Hook installed only when the switch is on at load (stacks over serviceshowalarm's CleanUp swap).
        // Counters [8714] walked off (on), [8715] would (off), [8716] unseen (EA's fade), [8717] no road spot, Go Here not
        // queued or the worker no longer standing after CleanUp (EA's fade at once), [8718] deferred fades run (walk over / unseen / cap);
        // [8719] errors (shared with §5's outer fade, 8710-8713).
        static readonly FieldInfo sSfwCleanup = typeof(ServiceSituation).GetField("mCleanupBehavior", kInstAll);
        static bool sSfwPatched;  // the CleanUp hook is in (repro gate)
        static readonly Dictionary<ulong, AlarmHandle> sSfwAlarms = new Dictionary<ulong, AlarmHandle>();

        static void ApplyServiceFadeWalk()
        {
            if (!ShortcutOn("servicefadewalk")) { AppliedLog().Add("servicefadewalk: off at load, not patched"); return; }
            if (sSsDestroy == null || sSfwCleanup == null || sSsShow == null) { AppliedLog().Add("servicefadewalk: not found: ServiceSituation fields"); return; }
            sSfwPatched = Patch(typeof(ServiceSituation), "CleanUp", Type.EmptyTypes, typeof(SfwCleanHook), "CleanHook", "CleanOrig");
        }

        public class SfwCleanHook
        {
            public void CleanHook()
            {
                ServiceSituation ss = (ServiceSituation)(object)this;
                Sim w = SfwDecide(ss);
                if (w == null) { CleanOrig(); return; }
                sSsDestroy.SetValue(ss, false);  // EA's CleanUp, all but the fade in place
                bool done = false;
                try { CleanOrig(); done = true; }
                finally
                {
                    sSsDestroy.SetValue(ss, true);
                    // EA's CleanUp threw with its fade lowered: the fade EA was about to make, then EA's exception goes on
                    if (!done) { try { PatchCounters()[8719]++; SfwFade(w); } catch (Exception) { } }
                }
                // read again after EA's CleanUp (it may have put the worker in a car or out of the world): no walk then
                if (!w.HasBeenDestroyed && !VfwStanding(w)) { PatchCounters()[8717]++; SfwFade(w); return; }
                SfwWalkOff(w, ss);
            }

            // CleanHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void CleanHook_v036()
            {
                ServiceSituation ss = (ServiceSituation)(object)this;
                Sim w = SfwDecide(ss);
                if (w == null) { CleanOrig(); return; }
                sSsDestroy.SetValue(ss, false);  // EA's CleanUp, all but the fade in place
                try { CleanOrig(); }
                finally { sSsDestroy.SetValue(ss, true); }
                SfwWalkOff(w);
            }
            public void CleanOrig() { } // receives ServiceSituation.CleanUp (or serviceshowalarm's hook over it)
        }

        // Workers whose NORMAL way out ends in EA's fade (docs/12249): the Grim Reaper and the Time Traveler have already faded in
        // place when CleanUp runs (LeaveLot.Run, TeleportAway), a walk-by of the fake meta autonomy goes to a lot or tower "to
        // disappear into". EA has no way to read an object's opacity, so it goes by situation. A Reaper who has not faded
        // (FadeDeathIn) gets EA's own fade from CleanUp as well.
        static bool SfwOwnFade(ServiceSituation ss)
        {
            return ss is GrimReaperSituation || ss is TimeTravelerSituation || ss is FakeMetaAutonomySituation;
        }

        // The worker to walk off first, or null = EA's CleanUp as is.
        static Sim SfwDecide(ServiceSituation ss)
        {
            int[] c = PatchCounters();
            try
            {
                Sim w = ss.Worker;
                if (w == null || w.HasBeenDestroyed || w.SimDescription == null) return null;
                bool fade = (bool)sSsDestroy.GetValue(ss) && w.Household != null && w.Household.IsServiceNpcHousehold && w.SimDescription.VirtualLotHome == null;
                AlarmHandle show = (AlarmHandle)sSsShow.GetValue(ss);
                bool pendingShow = show != AlarmHandle.kInvalidHandle && AlarmManager.Global.GetTimeLeft(show, TimeUnit.Minutes) > 0f;
                bool live = GameStates.IsLiveState && !GameStates.IsTravelling && !GameStates.IsWorldShuttingDown;
                bool household = false;  // docs/1024: an ordinary walk before EA's fade, every Sim
                bool onLot = w.LotCurrent != null && !w.LotCurrent.IsWorldLot;
                bool special = (ServiceSituation.ServiceCleanupBehavior)sSfwCleanup.GetValue(ss) != ServiceSituation.ServiceCleanupBehavior.None || SfwOwnFade(ss);
                // standing: not in a car, and still in the world. EA's DriveAwayInServiceCar.Run fades and removes the worker
                // from the world in its finally when its drive and walk-off both fail, before OnRouteFailed -> Exit reaches
                // CleanUp [verified, decompiled]: that worker is already out of sight, so EA's CleanUp stays as is.
                bool standing = VfwStanding(w);
                int v = VhomeFadeWalkCore.ServiceDecide(ShortcutOn("servicefadewalk"), live, fade, household, pendingShow, standing, onLot, special,
                    live && fade && !household && UfWhy(w) != 0);
                if (v == VhomeFadeWalkCore.kExempt) return null;
                if (v == VhomeFadeWalkCore.kUnseen) { c[8716]++; return null; }
                if (v == VhomeFadeWalkCore.kWould) { c[8715]++; VfwLog(w, w.LotCurrent, "service " + ss.GetType().Name + " ends: would walk off first (switch off), EA fades it here"); return null; }
                return w;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[8719]++; return null; }
        }

        // After EA's CleanUp (any task): EA's Go Here to the road spot, then EA's fade from the alarm. Any failure: EA's fade now.
        static void SfwWalkOff(Sim w, ServiceSituation ended)
        {
            int[] c = PatchCounters();
            bool queued = false;
            try
            {
                Vector3 spot;
                if (!w.HasBeenDestroyed && VfwRoadSpot(w.Position, out spot))
                {
                    Terrain.GoHere go = Terrain.GoHere.SameLotSingleton.CreateInstance(Terrain.Singleton, w, new InteractionPriority(InteractionPriorityLevel.High), true, false) as Terrain.GoHere;
                    if (go != null)
                    {
                        go.SetDestination(spot, Terrain.GoHere.DestinationType.OnTerrain);
                        queued = w.InteractionQueue.AddNext(go);
                    }
                    if (queued)
                    {
                        ulong id = w.ObjectId.Value;
                        DateAndTime start = SimClock.CurrentTime();
                        AlarmHandle old;
                        if (sSfwAlarms.TryGetValue(id, out old)) AlarmManager.Global.RemoveAlarm(old);
                        if (sSfwAlarms.Count >= 32) SfwFlushDead();
                        // no owner: a reset of the worker must not drop the alarm (the fade would never run)
                        sSfwAlarms[id] = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, delegate { SfwPoll(w, go, start, ended); }, 1f, TimeUnit.Minutes,
                            "ts3fixes servicefadewalk", AlarmType.NeverPersisted, null);
                        c[8714]++;
                        VfwLog(w, w.LotCurrent, "service ended: walks toward an off-screen road spot " + (spot - w.Position).Length().ToString("0") + " m away, EA's fade after");
                        return;
                    }
                }
                c[8717]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[8719]++; }
            if (!queued) SfwFade(w);
        }

        // The worker is still the one EA's CleanUp would have faded: no other service situation took him, still a service
        // household Sim with no virtual home (EA's own test; no household exemption, docs/1024).
        static bool SfwStillFade(Sim w, ServiceSituation ended)
        {
            if (w.SimDescription == null) return false;
            ServiceSituation now = ServiceSituation.FindServiceSituationInvolving(w);
            return VhomeFadeWalkCore.StillFade(now != null && now != ended, w.Household != null && w.Household.IsServiceNpcHousehold,
                w.SimDescription.VirtualLotHome != null);
        }

        static void SfwPoll(Sim w, InteractionInstance go, DateAndTime start, ServiceSituation ended)
        {
            try
            {
                bool gone = w == null || w.HasBeenDestroyed || w.InteractionQueue == null;
                if (!gone && !SfwStillFade(w, ended))
                {
                    // taken by a new service request, moved in, got a home: no fade, and our walk off the lot ends
                    SfwStop(w.ObjectId.Value);
                    if (w.InteractionQueue.HasInteraction(go)) w.InteractionQueue.CancelInteraction(go, false);
                    VfwLog(w, w.LotCurrent, "deferred service fade dropped: the worker is in use again (new service, household or home)");
                    return;
                }
                bool over = gone || !w.InteractionQueue.HasInteraction(go);
                bool seen = !gone && VfwSeen(w);
                if (!VhomeFadeWalkCore.FadeNow(over, seen, SimClock.ElapsedTime(TimeUnit.Minutes, start))) return;
                if (w != null) SfwStop(w.ObjectId.Value);
                if (gone) return;
                if (!over) w.InteractionQueue.CancelInteraction(go, false);
                PatchCounters()[8718]++;
                SfwFade(w);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[8719]++; if (w != null) SfwStop(w.ObjectId.Value); }
        }

        // EA's two calls of ServiceSituation.CleanUp's fade branch.
        static void SfwFade(Sim w)
        {
            if (w == null || w.HasBeenDestroyed) return;
            w.ResetParentingHierarchy(true);
            w.FadeOut(false, true);
        }

        static void SfwStop(ulong id)
        {
            AlarmHandle h;
            if (!sSfwAlarms.TryGetValue(id, out h)) return;
            AlarmManager.Global.RemoveAlarm(h);
            sSfwAlarms.Remove(id);
        }

        static void SfwFlushDead()
        {
            List<ulong> dead = new List<ulong>();
            foreach (KeyValuePair<ulong, AlarmHandle> e in sSfwAlarms)
                if (GameObject.GetObject(new ObjectGuid(e.Key)) == null) dead.Add(e.Key);
            foreach (ulong id in dead) SfwStop(id);
        }

        // ---- repro helper (tools/harness/repros.json vhomefadewalk-force) ----
        // setup: a townie (not household, no virtual home, adult human, not in the world) is put next to the selected Sim
        // (EA's SimDescription.Instantiate(Vector3); test set-up, not gameplay) and given a virtual home: the nearest other
        // lot without shells (its own mVirtualLotHome, saved for restore). fail on|off: EA's route of the test Sim's run
        // answers false without planning (the user log's failure; only that Sim, only inside its GoToVirtualHomeInternal).
        // go: EA's GoToVirtualHomeInternal is queued (Target = that lot). state: is the Sim still there, how far it moved,
        // seen or not, counters. restore: old virtual home back, a Sim still there removed.
        static Sim sVfwTest;
        static SimDescription sVfwDesc;
        static Lot sVfwPrevHome;
        static Vector3 sVfwStart;
        static bool sVfwBorrowed;  // the test Sim was already in the world (setup's fallback)
        // farthest distance moved since "go", sampled every 0.25 sim-minute: EA's fade after the walk can come before a later
        // state read (sfwforce1211b: walked 32 m, gone 10 s later)
        static float sVfwMax;
        // last sampled position: a jump of over 100 m in one 0.25 sim-minute sample is EA's removal moving the Sim out of
        // sight, not a walk (sfwforce1211c: max moved 1702.6 m on the off arm's fade); tracking ends there
        static Vector3 sVfwLast;
        const float kVfwJumpM = 100f;
        static AlarmHandle sVfwTrack = AlarmHandle.kInvalidHandle;
        static bool VfwTestGone() { return sVfwTest == null || sVfwTest.HasBeenDestroyed || !sVfwTest.InWorld; }
        static void VfwStopTrack()
        {
            if (sVfwTrack != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(sVfwTrack);
            sVfwTrack = AlarmHandle.kInvalidHandle;
        }
        static void VfwSample()
        {
            try
            {
                if (sVfwTrack == AlarmHandle.kInvalidHandle) return;
                if (VfwTestGone()) { VfwStopTrack(); return; }
                Vector3 at = sVfwTest.Position;
                if ((at - sVfwLast).Length() > kVfwJumpM) { VfwStopTrack(); return; }
                sVfwLast = at;
                float d = (at - sVfwStart).Length();
                if (d > sVfwMax) sVfwMax = d;
            }
            catch (ResetException) { throw; }
            catch (Exception) { VfwStopTrack(); }
        }
        static readonly FieldInfo sVfwHomeField = typeof(SimDescription).GetField("mVirtualLotHome", kInstAll);

        public static object VhomeFadeWalkForce(string what)
        {
            int[] c = PatchCounters();
            string counters = "vhomefadewalk: walked 8500=" + c[8500] + ", would 8501=" + c[8501] + ", unseen 8502=" + c[8502] + ", no spot or walk failed 8503=" + c[8503]
                + ", errors 8504=" + c[8504] + ", nodest plans 8505=" + c[8505] + ", lines 8506=" + c[8506] + "; patched " + sVfwPatched + ", switch " + ShortcutOn("vhomefadewalk");
            try
            {
                switch (what)
                {
                    case "result": return counters;
                    case "fail on": sVfwForceFail = true; return "forced route failure on; " + counters;
                    case "fail off": sVfwForceFail = false; return "forced route failure off; " + counters;
                    case "setup": return VfwSetup() + "; " + counters;
                    case "go":
                        {
                            if (sVfwTest == null || sVfwTest.HasBeenDestroyed || sVfwDesc == null) return "error: no test Sim (setup first)";
                            Lot home = sVfwDesc.VirtualLotHome;
                            sVfwStart = sVfwTest.Position;
                            sVfwLast = sVfwStart;
                            sVfwMax = 0f;
                            VfwStopTrack();
                            sVfwTrack = AlarmManager.Global.AddAlarmRepeating(0.25f, TimeUnit.Minutes, VfwSample, 0.25f, TimeUnit.Minutes,
                                "ts3fixes vhomefadewalk-force track", AlarmType.NeverPersisted, null);
                            InteractionInstance ia = Sim.GoToVirtualHome.GoToVirtualHomeInternal.Singleton.CreateInstance(home, sVfwTest,
                                new InteractionPriority(InteractionPriorityLevel.High), false, true);
                            bool queued = sVfwTest.InteractionQueue.AddNext(ia);
                            return "go: queued=" + queued + " " + sVfwTest.FullName + " to " + VfwLotFacts(home) + ", seen=" + (UfWhy(sVfwTest) != 0) + "; " + counters;
                        }
                    case "poll":
                        {
                            VfwSample();
                            Dictionary<string, object> r = new Dictionary<string, object>();
                            r["gone"] = VfwTestGone();
                            r["max_moved"] = sVfwMax;
                            r["walked"] = c[8500];
                            r["would"] = c[8501];
                            return r;
                        }
                    case "state":
                        {
                            VfwSample();
                            bool gone = sVfwTest == null || sVfwTest.HasBeenDestroyed;
                            return "state: gone=" + gone + (gone ? "" : ", moved " + (sVfwTest.Position - sVfwStart).Length().ToString("0.0") + " m, seen=" + (UfWhy(sVfwTest) != 0)
                                + ", interaction " + (sVfwTest.CurrentInteraction != null ? sVfwTest.CurrentInteraction.GetType().Name : "none")) + ", max moved " + sVfwMax.ToString("0.0") + " m; " + counters;
                        }
                    case "restore":
                        {
                            sVfwForceFail = false;
                            VfwStopTrack();
                            if (sVfwDesc != null && sVfwHomeField != null) sVfwHomeField.SetValue(sVfwDesc, sVfwPrevHome);
                            if (sVfwTest != null && !sVfwTest.HasBeenDestroyed && !sVfwBorrowed) sVfwTest.Destroy();  // a borrowed townie stays
                            sVfwTest = null; sVfwDesc = null; sVfwPrevHome = null; sVfwBorrowed = false;
                            return "restored; " + counters;
                        }
                }
                return "VhomeFadeWalkForce <setup|fail on|fail off|go|poll|state|restore|result>";
            }
            catch (Exception e) { c[8504]++; return "error: " + e.GetType().Name + " " + e.Message; }
        }

        static string VfwSetup()
        {
            Sim sel = PlumbBob.SelectedActor;
            if (sel == null || sVfwHomeField == null) return "error: no selected Sim or mVirtualLotHome not found";
            Lot pick = null;
            float best = float.MaxValue;
            foreach (Lot l in LotManager.Lots)
            {
                if (l == null || l.IsWorldLot || l == sel.LotCurrent || (l.BuildableShells != null && l.BuildableShells.Length > 0)) continue;
                float d = (l.Position - sel.Position).Length();
                if (d < best) { best = d; pick = l; }
            }
            if (pick == null) return "error: no other lot without shells";
            foreach (SimDescription d in SimDescription.GetSimDescriptionsInWorld())
            {
                // a normal townie: no special household (service NPCs such as the Grim Reaper, tourists, aliens, pets...),
                // no role (s2704 picked the Grim Reaper), not dead or a ghost
                if (d == null || d.CreatedSim != null || d.Household == null || d.Household == Household.ActiveHousehold || d.Household.IsSpecialHousehold
                    || d.AssignedRole != null || d.IsDead || d.IsGhost || d.Household.VirtualLotHome != null || d.VirtualLotHome != null || !d.IsHuman || !d.YoungAdultOrAdult) continue;
                Vector3 at = sel.Position + sel.ForwardVector * 3f;
                Sim s = d.Instantiate(at);
                if (s == null) continue;
                sVfwBorrowed = false;
                sVfwTest = s; sVfwDesc = d; sVfwPrevHome = (Lot)sVfwHomeField.GetValue(d);
                sVfwHomeField.SetValue(d, pick);
                sVfwStart = s.Position;
                // EA's off-screen road spot from here (s2704: none at the Bridgeport home lot, so the on arm could only fade)
                Vector3 spot;
                bool road = VfwRoadSpot(s.Position, out spot);
                return "setup: " + s.FullName + " at " + V(s.Position) + " (" + (s.Position - sel.Position).Length().ToString("0.0") + " m from " + sel.FullName
                    + "), virtual home " + VfwLotFacts(pick) + " " + best.ToString("0") + " m away, road spot " + (road ? "yes " + (spot - s.Position).Length().ToString("0") + " m" : "no (" + sVfwNoSpot + ")");
            }
            // s2798: no Sim out of the world passed (every candidate had a home lot, a role or a special household): borrow an ordinary
            // townie already in the world, set next to the selected Sim; restore leaves it in the world (only its virtual home goes back)
            foreach (Sim s in LotManager.Actors)
            {
                SimDescription d = s != null ? s.SimDescription : null;
                if (d == null || s == sel || s.HasBeenDestroyed || d.Household == null || d.Household == Household.ActiveHousehold || d.Household.IsSpecialHousehold
                    || d.AssignedRole != null || d.IsDead || d.IsGhost || d.Household.VirtualLotHome != null || d.VirtualLotHome != null || !d.IsHuman || !d.YoungAdultOrAdult
                    || s.IsSelectable || IsPlayerSim(s)) continue;
                s.InteractionQueue.CancelAllInteractions();
                s.SetPosition(sel.Position + sel.ForwardVector * 3f);
                sVfwTest = s; sVfwDesc = d; sVfwPrevHome = (Lot)sVfwHomeField.GetValue(d); sVfwBorrowed = true;
                sVfwHomeField.SetValue(d, pick);
                sVfwStart = s.Position;
                Vector3 spot;
                bool road = VfwRoadSpot(s.Position, out spot);
                return "setup: " + s.FullName + " (in the world, borrowed) at " + V(s.Position) + " (" + (s.Position - sel.Position).Length().ToString("0.0") + " m from " + sel.FullName
                    + "), virtual home " + VfwLotFacts(pick) + " " + best.ToString("0") + " m away, road spot " + (road ? "yes " + (spot - s.Position).Length().ToString("0") + " m" : "no (" + sVfwNoSpot + ")");
            }
            return "error: no townie to place";
        }
    }
}
