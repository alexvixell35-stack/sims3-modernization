using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // firerescuecount (tuning kFireRescueCount, off by default; docs/2001). EA bug fix in the firefighter's large-fire
    // emergency (Ambitions): "free N Sims" counts a Sim who is no longer trapped anywhere (player report 2026-12-12:
    // "I was supposed to save 4 Sims but there only were 3").
    //
    // [verified, decompiled] FireFightingJob.SetupTask(TrappedSims) picks a Sim (a household Sim at home, else any NPC),
    // calls SetObjectToReset, Sleep(0), SetPosition on a spot from mPossiblePlacementPositions, and LockDoorsInRoom sets
    // every door of that room to tLock.Nobody; one TrappedSims task per Sim. A reset of that Sim runs Sim.DoReset ->
    // AttemptToPutInSafeLocation, whose IsInSafeLocation needs a route from the Sim to the lot's corners
    // (IsPointInLotSafelyRoutable): the locked room has none, so EA's own placement moves the Sim out, near the front door
    // inside (FindPositionNearFrontDoor) or home. The situation's OnReset (Panic.AddSimInteractionOnReset) keeps the Sim
    // TrappedInRoom and pushes Panic again; the job keeps its task. Resets that reach a trapped Sim: the one SetupTask
    // itself requests when the native side runs it after the SetPosition [inferred: the request is queued natively, EA
    // only yields one tick], EA's stuck check (LotManager.RunStuckCheckHelper: 3 checks 20-60 sim-minutes apart on a Sim
    // that has not moved, skips only the active household's lot), mods' stuck checks (NRaas Overwatch, our watchdog).
    // So the count keeps a Sim who now stands in the hall (or anywhere a reset put it), while the player finds one locked
    // room fewer than the goal says. A Sim sent home leaves the lot: firetrapcount drops its task (docs/570 §5).
    // Fix: the job's own placement is kept. SetupTask's spot is recorded per Sim (the one key EA removes from
    // mPossiblePlacementPositions). When a recorded Sim that is still TrappedInRoom and was never freed
    // (kFirefighterSaveSims) stands outside its trap room after a reset (FirefighterEmergencySituation.OnReset, which
    // EA runs after the reset's placement) or when the job's setup ends (FireFightingJob.SetupTasks), it is put back on
    // its spot with EA's own calls (SetPosition, SetForward, footprint update), as SetupTask placed it. Nothing else
    // changes: the doors, the count, the rescue interactions are EA's. Household and selected Sims are never moved (a
    // household victim is the hh case, not covered). Earthquake rubble victims are not touched (EA makes a new pile where
    // the reset put them; firecount counts it once).
    // Counters: [9730] put back after a reset, [9731] put back at the end of setup, [9732] would put back (switch turned
    // off after load), [9733] errors. Check: FireRescueCountCheck (run / probe / result). Hooks only when kFireRescueCount
    // is True at load (ApplyTuned).
    public static partial class Fixes
    {
        const int kFrcReset = 9730, kFrcSetup = 9731, kFrcWould = 9732, kFrcErr = 9733;
        const int kFrcMax = 32;

        sealed class FrcTrap
        {
            public FireFightingJob Job;
            public Sim Sim;
            public Vector3 Spot, Fwd;
            public ulong Lot;
            public int Room, Level;
        }
        static readonly List<FrcTrap> sFrcTraps = new List<FrcTrap>();
        static readonly List<ulong> sFrcFreed = new List<ulong>();  // SimDescriptionIds freed by a firefighter (kFirefighterSaveSims)
        static EventListener sFrcListener;
        static bool sFrcInstalled, sFrcQuitHooked;
        static string sFrcProbe = "probe not run";

        static void ApplyFireRescueCount()
        {
            if (!Instantiator.kFireRescueCount) return;  // off in the package: no hook (called from ApplyTuned)
            string missing = FtcMissing();
            if (sFloSituation == null) missing += (missing.Length > 0 ? ", " : "") + "FireFightingJob.mSituation";
            if (missing.Length > 0) { AppliedLog().Add("firerescuecount: members not found (" + missing + "), not patched"); return; }
            Patch(typeof(FireFightingJob), "SetupTask", typeof(FrcJobHook), "SetupTaskHook", "SetupTaskOrig");
            Patch(typeof(FireFightingJob), "SetupTasks", typeof(FrcJobHook), "SetupTasksHook", "SetupTasksOrig");
            Patch(typeof(FirefighterEmergencySituation), "OnReset", typeof(FrcSitHook), "ResetHook", "ResetOrig");
            sFrcInstalled = EpSwapCount(typeof(FrcJobHook)) >= 2 && EpSwapCount(typeof(FrcSitHook)) >= 1;
            TunedLog("kFireRescueCount", sFrcInstalled, "firerescuecount hooks");
            if (!sFrcQuitHooked)
            {
                sFrcQuitHooked = true;
                World.OnWorldQuitEventHandler += delegate { sFrcTraps.Clear(); sFrcFreed.Clear(); sFrcListener = null; };  // EA drops listeners with the world
            }
        }

        static int FrcRoom(Vector3 p, out int level)
        {
            LotLocation loc = LotLocation.Invalid;
            World.GetLotLocation(p, ref loc);
            level = loc.mLevel;
            return World.GetRoomId(p);
        }

        static ulong FrcId(Sim s) { return s.SimDescription == null ? s.ObjectId.Value : s.SimDescription.SimDescriptionId; }

        static ListenerAction FrcSaved(Event e)
        {
            try
            {
                Sim v = e == null ? null : e.TargetObject as Sim;
                if (v != null && !sFrcFreed.Contains(FrcId(v)))
                {
                    if (sFrcFreed.Count >= 64) sFrcFreed.RemoveAt(0);
                    sFrcFreed.Add(FrcId(v));
                }
            }
            catch (Exception) { PatchCounters()[kFrcErr]++; }
            return ListenerAction.Keep;
        }

        static FrcTrap FrcFind(FireFightingJob job, Sim s)
        {
            foreach (FrcTrap t in sFrcTraps) if (t.Sim == s && (job == null || t.Job == job)) return t;
            return null;
        }

        // After EA's SetupTask(TrappedSims) placed a Sim: its spot is the key EA removed from the job's list.
        static void FrcRecord(FireFightingJob job, List<Vector3> before)
        {
            List<Sim> trapped = sFtcTrapped.GetValue(job) as List<Sim>;
            Dictionary<Vector3, Vector3> after = sFtcPositions.GetValue(job) as Dictionary<Vector3, Vector3>;
            if (trapped == null || trapped.Count == 0 || after == null) return;
            int i = FrcCore.TakenSpot(before, after.Keys);
            if (i < 0) return;
            Sim s = trapped[trapped.Count - 1];
            if (s == null || FrcFind(job, s) != null) return;
            FrcTrap t = new FrcTrap { Job = job, Sim = s, Spot = before[i], Fwd = s.ForwardVector };
            t.Room = FrcRoom(t.Spot, out t.Level);
            LotLocation loc = LotLocation.Invalid;
            t.Lot = World.GetLotLocation(t.Spot, ref loc);
            if (sFrcTraps.Count >= kFrcMax) sFrcTraps.RemoveAt(0);
            sFrcTraps.Add(t);
            sFrcFreed.Remove(FrcId(s));  // a new trap: an old job's rescue no longer counts
            if (sFrcListener == null) sFrcListener = EventTracker.AddListener(EventTypeId.kFirefighterSaveSims, FrcSaved);
            DiagLine("firerescuecount: " + s.FullName + " trapped in room " + t.Room + " level " + t.Level + " on lot 0x" + t.Lot.ToString("X16"));
        }

        static bool FrcInRoom(FrcTrap t)
        {
            Sim s = t.Sim;
            Lot lot = s.LotCurrent;
            if (lot == null || lot.LotId != t.Lot) return false;
            int level;
            int room = FrcRoom(s.Position, out level);
            return room == t.Room && level == t.Level;
        }

        // One recorded Sim: put back on its spot when the rule says so. counter: kFrcReset or kFrcSetup.
        static void FrcCheck(FirefighterEmergencySituation s, FrcTrap t, int counter, string when)
        {
            Sim sim = t.Sim;
            bool alive = sim != null && !sim.HasBeenDestroyed && sim.InWorld && sim.SimDescription != null && sim.SimDescription.CreatedSim == sim
                && !sim.SimDescription.IsDead && !sim.IsDying() && !IsPlayerSim(sim);
            bool trapped = alive && s != null && FtcState(s, sim) == FirefighterEmergencySituation.VictimState.TrappedInRoom;
            int d = FrcCore.Decide(ShortcutOn("firerescuecount"), true, alive && sFrcFreed.Contains(FrcId(sim)), trapped, alive, alive && FrcInRoom(t));
            if (d == FrcCore.None) return;
            int fromLevel;
            int from = FrcRoom(sim.Position, out fromLevel);
            if (d == FrcCore.Would) { PatchCounters()[kFrcWould]++; return; }
            sim.SetPosition(t.Spot);
            sim.SetForward(t.Fwd);
            if (sim.SimRoutingComponent != null) sim.SimRoutingComponent.ForceUpdateDynamicFootprint();
            PatchCounters()[counter]++;
            DiagLine("firerescuecount: " + sim.FullName + " put back in trap room " + t.Room + " (" + when + " left it in room " + from + " level " + fromLevel + ")");
        }

        public class FrcJobHook
        {
            public bool SetupTaskHook(TaskId taskId)
            {
                FireFightingJob job = (object)this as FireFightingJob;
                List<Vector3> before = null;
                try
                {
                    Dictionary<Vector3, Vector3> spots = taskId == TaskId.TrappedSims && job != null ? sFtcPositions.GetValue(job) as Dictionary<Vector3, Vector3> : null;
                    if (spots != null) before = new List<Vector3>(spots.Keys);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFrcErr]++; }
                bool ok = SetupTaskOrig(taskId);
                if (ok && before != null)
                {
                    try { FrcRecord(job, before); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kFrcErr]++; }
                }
                return ok;
            }
            public bool SetupTaskOrig(TaskId taskId) { return false; }

            public bool SetupTasksHook()
            {
                bool ok = SetupTasksOrig();
                try
                {
                    FireFightingJob job = (object)this as FireFightingJob;
                    FirefighterEmergencySituation s = job == null ? null : sFloSituation.GetValue(job) as FirefighterEmergencySituation;
                    if (ok && s != null)
                        foreach (FrcTrap t in new List<FrcTrap>(sFrcTraps)) if (t.Job == job) FrcCheck(s, t, kFrcSetup, "setup");
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFrcErr]++; }
                return ok;
            }
            public bool SetupTasksOrig() { return false; }
        }

        public class FrcSitHook
        {
            // EA runs this from Sim.DoReset (SituationComponent.OnReset) after the reset's placement.
            public void ResetHook(Sim s)
            {
                try
                {
                    FirefighterEmergencySituation me = (FirefighterEmergencySituation)(object)this;
                    FrcTrap t = s == null ? null : FrcFind(me.Job, s);
                    if (t != null) FrcCheck(me, t, kFrcReset, "a reset");
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFrcErr]++; }
                ResetOrig(s);
            }
            public void ResetOrig(Sim s) { }
        }

        // FireRescueCountCheck:
        //   run     the rule through FrcCore: off 'verdict: BROKEN' (a moved, never-freed trapped Sim stays out), on
        //           'verdict: FIXED' (put back); controls (in its room, freed, not trapped, gone, not recorded) the same.
        //   probe   forced repro (cheats-free, scripted): makes the active Sim a firefighter, creates a LargeFires job on an
        //           occupied residential lot, runs EA's SetupTasks, resets one trapped Sim and reports where it stands.
        //   result  the probe's line and counters 9730-9733.
        public static object FireRescueCountCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("firerescuecount");
            string counters = "firerescuecount: hooks live " + sFrcInstalled + ", switch " + (on ? "on" : "off") + ", put back after a reset " + c[kFrcReset]
                + ", at setup " + c[kFrcSetup] + ", would " + c[kFrcWould] + ", errors " + c[kFrcErr];
            if (what == "result") return sFrcProbe + " | " + counters;
            if (what == "probe")
            {
                sFrcProbe = "probe running";
                Simulator.AddObject(new OneShotFunctionTask(FrcProbe));
                return "firerescuecount probe started";
            }
            if (what != "run") return "firerescuecount <run|probe|result>";
            int moved = FrcCore.Decide(on, true, false, true, true, false);
            bool controls = true;
            foreach (bool a in new bool[] { false, true })
                controls &= FrcCore.Decide(a, true, false, true, true, true) == FrcCore.None && FrcCore.Decide(a, true, true, true, true, false) == FrcCore.None
                    && FrcCore.Decide(a, true, false, false, true, false) == FrcCore.None && FrcCore.Decide(a, true, false, true, false, false) == FrcCore.None
                    && FrcCore.Decide(a, false, false, true, true, false) == FrcCore.None;
            string verdict = !controls ? "UNEXPECTED" : on ? (moved == FrcCore.PutBack ? "FIXED" : "UNEXPECTED") : (moved == FrcCore.Would ? "BROKEN" : "UNEXPECTED");
            return "firerescuecount check (switch " + (on ? "on" : "off") + "): trapped Sim moved out of its locked room by a reset -> "
                + (moved == FrcCore.PutBack ? "put back" : moved == FrcCore.Would ? "left out (EA)" : "none") + "; controls ok=" + controls + "; verdict: " + verdict + "; " + counters;
        }

        // The forced repro. Lines (sFrcProbe): "frc probe: job on <lot>: trapped N, pending TrappedSims P; after setup in a
        // locked room K/N; reset <Sim>: room before R0 (locked yes), after R1 (locked yes|no); in trap room yes|no; count
        // check: pending P, trapped Sims in a locked room K2".
        static void FrcProbe()
        {
            try { sFrcProbe = FrcProbeRun(); }
            catch (ResetException) { throw; }
            catch (Exception e) { sFrcProbe = "frc probe: threw " + e.GetType().Name + " " + e.Message; }
        }

        static bool FrcRoomLocked(Lot lot, int room)
        {
            foreach (Sims3.Gameplay.Abstracts.Door d in lot.GetObjectsInRoom<Sims3.Gameplay.Abstracts.Door>(room))
                if (d.LockType == Sims3.Gameplay.Abstracts.CommonDoor.tLock.Nobody) return true;
            return false;
        }

        static string FrcProbeRun()
        {
            string err;
            Lot lot;
            FireFightingJob job = FlMakeJob(JobId.LargeFires, delegate(FireFightingJob j) { List<Sim> t = sFtcTrapped.GetValue(j) as List<Sim>; return t != null && t.Count > 0; }, null, out lot, out err);
            if (job == null) return "frc probe: " + err;
            return FrcProbeJob(job, lot, sFtcTrapped.GetValue(job) as List<Sim>);
        }

        // Test aid shared by the firefighter probes (FireRescueCountCheck / FireLeadsCheck probe): makes the active Sim a firefighter
        // if needed, then creates a job of this id on the first occupied residential lot (not the active household's, no job yet)
        // and runs EA's FireFightingJob.SetupTasks. A job that sets up without what want asks for is left (LeaveJob) and the next
        // lot tried. before runs just ahead of SetupTasks (null: nothing). Null with err set when no lot gave one.
        static FireFightingJob FlMakeJob(JobId id, Predicate<FireFightingJob> want, Action<Lot> before, out Lot lot, out string err)
        {
            lot = null;
            Sim actor = Sim.ActiveActor;
            if (actor == null) { err = "no active Sim"; return null; }
            SimDescription sd = actor.SimDescription;
            if (!(sd.Occupation is ActiveFireFighter))
                sd.AcquireOccupation(new AcquireOccupationParameters(OccupationNames.Firefighter, false, false));
            ActiveFireFighter occ = sd.Occupation as ActiveFireFighter;
            if (occ == null) { err = "could not make " + actor.FullName + " a firefighter (Ambitions?)"; return null; }
            string tried = "";
            foreach (object lo in LotManager.AllLots)
            {
                Lot l = lo as Lot;
                if (l == null || l.IsWorldLot || !l.IsResidentialLot || l.Household == null || l.Household.IsActive || l == actor.LotHome
                    || l.HasVirtualResidentialSlots || l.Household.Sims.Count == 0) continue;
                JobCreationSpec spec;
                if (!occ.TryCreateJobCreationSpec(id, l, out spec)) continue;
                spec.mStartTime = Sims3.Gameplay.Utilities.SimClock.CurrentTime();
                Job j;
                if (!occ.TryCreateJobForCustomer(spec, occ.GetCurrentLevelStaticData(), out j)) continue;
                FireFightingJob job = j as FireFightingJob;
                if (job == null) continue;
                if (ActiveFireFighter.sActiveJob == null) ActiveFireFighter.sActiveJob = job;
                if (before != null) before(l);
                bool set = job.SetupTasks();
                bool ok = set && (want == null || want(job));
                tried += l.Name + " (setup " + set + ", wanted " + ok + "); ";
                if (!ok)
                {
                    if (ActiveFireFighter.sActiveJob == job) ActiveFireFighter.sActiveJob = null;
                    try { job.LeaveJob(Career.LeaveJobReason.kDebug); } catch (ResetException) { throw; } catch (Exception) { }
                    if (tried.Length > 600) break;
                    continue;
                }
                lot = l;
                err = null;
                return job;
            }
            err = "no lot gave a " + id + " job: " + tried;
            return null;
        }

        static string FrcProbeJob(FireFightingJob job, Lot lot, List<Sim> trapped)
        {
            int locked = 0;
            Sim v = null;
            foreach (Sim s in trapped)
            {
                if (s == null || s.HasBeenDestroyed || s.LotCurrent != lot || !FrcRoomLocked(lot, s.RoomId)) continue;
                locked++;
                if (v == null && !IsPlayerSim(s)) v = s;
            }
            string head = "frc probe: job on " + lot.Name + ": trapped " + trapped.Count + ", pending TrappedSims " + FloCount(job.PendingTasks, TaskId.TrappedSims)
                + "; after setup in a locked room " + locked + "/" + trapped.Count;
            if (v == null) return head + "; no NPC victim in a locked room to reset";
            int r0 = v.RoomId;
            int back0 = PatchCounters()[kFrcReset];
            v.SetObjectToReset();
            for (int i = 0; i < 90; i++) Simulator.Sleep(1);
            int r1 = v.RoomId;
            bool l1 = v.LotCurrent == lot && FrcRoomLocked(lot, r1);
            int locked2 = 0;
            foreach (Sim s in trapped) if (s != null && !s.HasBeenDestroyed && s.LotCurrent == lot && FrcRoomLocked(lot, s.RoomId)) locked2++;
            return head + "; reset " + v.FullName + ": room before " + r0 + " (locked yes), after " + r1 + " (locked " + (l1 ? "yes" : "no") + ", on lot "
                + (v.LotCurrent == lot ? "yes" : "no") + "); in trap room " + (r1 == r0 && v.LotCurrent == lot ? "yes" : "no") + "; count check: pending "
                + FloCount(job.PendingTasks, TaskId.TrappedSims) + ", trapped Sims in a locked room " + locked2 + "; put back by the hook "
                + (PatchCounters()[kFrcReset] - back0) + "; probe verdict: " + FrcCore.ProbeVerdict(r1 == r0 && v.LotCurrent == lot, PatchCounters()[kFrcReset] > back0);
        }
    }
}
