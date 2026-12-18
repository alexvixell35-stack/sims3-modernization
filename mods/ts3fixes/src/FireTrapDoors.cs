using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // firetrapdoors (tuning kFireTrapDoors, off by default; docs/2082). EA bug fix in the firefighter's large-fire emergency
    // (Ambitions): the doors locked to trap a Sim stay locked after that Sim has left the trap, so other Sims are shut in or
    // out (the lot's front door included) until the job ends.
    //
    // [verified, decompiled] FireFightingJob.SetupTask(TrappedSims) places a Sim and calls LockDoorsInRoom(room, new list).
    // Lot.GetObjectsInRoom<IPortalConnectionObject> matches portals by GetRoomConnections, so every door with the trap room
    // on either side is set to tLock.Nobody: the front door too when it opens from that room or from a room joined to it by
    // stairs or an elevator (non-door portals recurse; room 0 is skipped as a room, not as a door side). That is the trap:
    // a room with an unlocked outside door would not hold anyone. EA unlocks such a door only when a firefighter breaks it
    // down (BreakDownDoor) or at the job's end (CleanUpJob, large fires; firedoorkeep keeps the lot's own locks there).
    // A reset of the trapped Sim (Sim.DoReset -> AttemptToPutInSafeLocation: IsInSafeLocation fails in a room with no route
    // to the lot corners) moves it out, inside near the front door (FindRoutablePointInsideNearFrontDoor, placement checked
    // with IsPointSafelyRoutable), else at the mailbox, else home. The doors stay Nobody with nobody behind them, and any
    // other Sim the next reset or the emergency's flee order puts near them is shut in or out.
    // Fix: each top-level LockDoorsInRoom of a job (firedoorkeep's hook, FireDoorKeep.cs) records a trap: its Sim (the one
    // SetupTask just added to mTrappedSims), the rooms EA walked (the traversed list) and every door EA's body changed, with
    // its state just before. Every kFtdTickMinutes sim-minutes while a trap is open, a trap whose Sim stood outside all its
    // rooms (or off the lot, or out of the world) on FtdCore.OutChecks checks in a row is released: each of its doors that
    // still has the trap's bare Nobody lock and touches no room of a trap that still holds its Sim goes back to its state
    // before the trap (EA locks only unlocked doors, so: unlocked, one-way room kept; EA's lock effect stopped). A door a
    // firefighter broke down or the player changed is never touched, and no player lock is ever lifted. The task count,
    // the rescue interactions and the job's end stay EA's (and firedoorkeep's). The job's end drops its traps.
    // Not a teleport: household victims are included (CLAUDE.md household rule). Records are not saved (a game loaded
    // mid-job keeps EA's outcome).
    // Counters: [9930] traps recorded, [9931] traps released, [9932] doors given back, [9933] doors kept (another trapped
    // Sim behind them, or no longer the trap's lock), [9934] would release (switch off at run time), [9935] errors;
    // 9936-9937 spare. Check: FireTrapDoorsCheck (run / result).
    public static partial class Fixes
    {
        const int kFtdRecorded = 9930, kFtdReleased = 9931, kFtdDoors = 9932, kFtdKept = 9933, kFtdWould = 9934, kFtdErr = 9935;
        const int kFtdMax = 16;             // traps kept at once (EA rolls 2-4 per large fire)
        const float kFtdTickMinutes = 5f;   // sim-minutes between checks

        sealed class FtdTrap
        {
            public FireFightingJob Job;
            public Sim Victim;
            public ulong Lot;
            public List<int> Rooms;
            public Dictionary<Door, FdkState> Doors;  // door -> state before the trap's LockDoorsInRoom
            public int Outside;                       // checks in a row with the Sim outside its rooms
            public bool Released, WouldCounted;
        }
        static readonly List<FtdTrap> sFtdTraps = new List<FtdTrap>();
        static bool sFtdArmed, sFtdQuitHooked;
        static AlarmHandle sFtdAlarm = AlarmHandle.kInvalidHandle;

        // ApplyTuned: arms the recording in firedoorkeep's LockDoorsInRoom hook (installed in Apply) only when the package
        // has kFireTrapDoors True; no swap of its own.
        static void ApplyFireTrapDoors()
        {
            if (!Instantiator.kFireTrapDoors) return;
            string missing = FdkMissing();
            if (sFtcTrapped == null) missing += (missing.Length > 0 ? ", " : "") + "FireFightingJob.mTrappedSims";
            if (missing.Length > 0) { AppliedLog().Add("firetrapdoors: members not found (" + missing + "), not armed"); return; }
            sFtdArmed = true;
            TunedLog("kFireTrapDoors", EpSwapCount(typeof(FdkJobHook)) >= 2, "firetrapdoors (rides firedoorkeep's LockDoorsInRoom / CleanUpJob hooks)");
            if (!sFtdQuitHooked)
            {
                sFtdQuitHooked = true;
                World.OnWorldQuitEventHandler += delegate { sFtdTraps.Clear(); sFtdAlarm = AlarmHandle.kInvalidHandle; };  // EA drops alarms with the world
            }
        }

        // After a top-level LockDoorsInRoom. rooms: EA's traversed list (every room it walked); was: every door's state
        // before EA's body (FdkRead).
        static void FtdRecord(FireFightingJob job, List<int> rooms, Dictionary<Door, FdkState> was)
        {
            if (!sFtdArmed || job == null || rooms == null || rooms.Count == 0 || was == null) return;
            List<Sim> trapped = sFtcTrapped.GetValue(job) as List<Sim>;
            Sim v = trapped == null || trapped.Count == 0 ? null : trapped[trapped.Count - 1];
            Lot lot = sFgJobLot.GetValue(job, null) as Lot;
            if (v == null || lot == null) return;
            FtdTrap t = new FtdTrap { Job = job, Victim = v, Lot = lot.LotId, Rooms = new List<int>(rooms), Doors = new Dictionary<Door, FdkState>() };
            foreach (KeyValuePair<Door, FdkState> kv in was)
            {
                FdkState now = FdkOf(kv.Key);
                if (!kv.Value.Same(now) && now.Bare(FdkState.Nobody)) t.Doors[kv.Key] = kv.Value;
            }
            if (sFtdTraps.Count >= kFtdMax) sFtdTraps.RemoveAt(0);
            sFtdTraps.Add(t);
            PatchCounters()[kFtdRecorded]++;
            DiagLine("firetrapdoors: " + v.FullName + " trapped, rooms " + string.Join(",", rooms.ConvertAll(r => r.ToString()).ToArray()) + ", doors locked " + t.Doors.Count);
            FtdArm();
        }

        // The job's end (CleanUpJob): its traps go; the doors are EA's and firedoorkeep's from here.
        static void FtdForgetJob(FireFightingJob job)
        {
            sFtdTraps.RemoveAll(t => t.Job == job);
        }

        static void FtdArm()
        {
            if (sFtdAlarm != AlarmHandle.kInvalidHandle) return;
            sFtdAlarm = AlarmManager.Global.AddAlarm(kFtdTickMinutes, TimeUnit.Minutes, FtdTick, "Ts3Fixes.FireTrapDoors", AlarmType.NeverPersisted, null);
        }

        static bool FtdHeld(FtdTrap t)
        {
            Sim v = t.Victim;
            if (v == null || v.HasBeenDestroyed || !v.InWorld) return false;
            Lot lot = v.LotCurrent;
            return lot != null && lot.LotId == t.Lot && t.Rooms.Contains(World.GetRoomId(v.Position));
        }

        static void FtdTick()
        {
            sFtdAlarm = AlarmHandle.kInvalidHandle;
            try
            {
                bool on = ShortcutOn("firetrapdoors");
                List<FtdTrap> release = new List<FtdTrap>();
                foreach (FtdTrap t in sFtdTraps)
                {
                    if (t.Released) continue;
                    t.Outside = FtdHeld(t) ? 0 : t.Outside + 1;
                    int d = FtdCore.Decide(on, t.Outside);
                    if (d == FtdCore.Release) release.Add(t);
                    else if (d == FtdCore.Would && !t.WouldCounted) { t.WouldCounted = true; PatchCounters()[kFtdWould]++; }
                }
                foreach (FtdTrap t in release) FtdRelease(t, release);
                sFtdTraps.RemoveAll(t => t.Released);
            }
            catch (Exception) { PatchCounters()[kFtdErr]++; }
            if (sFtdTraps.Count > 0) FtdArm();
        }

        // One trap whose Sim is gone from it: its doors go back unless a trap that still holds its Sim uses them.
        static void FtdRelease(FtdTrap t, List<FtdTrap> releasing)
        {
            List<int> held = new List<int>();
            foreach (FtdTrap o in sFtdTraps)
                if (o != t && o.Job == t.Job && !o.Released && !releasing.Contains(o)) held.AddRange(o.Rooms);
            int back = 0, kept = 0;
            foreach (KeyValuePair<Door, FdkState> kv in t.Doors)
            {
                Door d = kv.Key;
                if (d == null || d.HasBeenDestroyed) continue;
                FdkState want = FtdCore.DoorBack(kv.Value, FdkOf(d), FtdCore.Shares(d.GetRoomConnections(), held));
                if (want == null) { kept++; continue; }
                d.SetLockTypeAndOwner((CommonDoor.tLock)want.Type, want.Owner as SimDescription, want.OneWay);
                d.StopEffect();  // the job's axe effect, as EA's own unlocks
                back++;
            }
            t.Released = true;
            PatchCounters()[kFtdReleased]++;
            PatchCounters()[kFtdDoors] += back;
            PatchCounters()[kFtdKept] += kept;
            DiagLine("firetrapdoors: " + (t.Victim == null ? "?" : t.Victim.FullName) + " left the trap: doors given back " + back + ", kept " + kept);
        }

        // FireTrapDoorsCheck run: FtdCore for the reported case and controls; read-only. off BROKEN / on FIXED.
        //   result  counters 9930-9935 and open traps
        public static object FireTrapDoorsCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "firetrapdoors: armed " + sFtdArmed + ", traps recorded 9930=" + c[kFtdRecorded] + ", released 9931=" + c[kFtdReleased]
                + ", doors given back 9932=" + c[kFtdDoors] + ", kept 9933=" + c[kFtdKept] + ", would 9934=" + c[kFtdWould] + ", errors 9935=" + c[kFtdErr]
                + "; open traps " + sFtdTraps.Count;
            if (what == "result") return counters;
            if (what != "run") return "firetrapdoors <run|result>";
            bool on = ShortcutOn("firetrapdoors");
            FdkState bareN = new FdkState(FdkState.Nobody, null, FdkState.NoRoom), bareA = new FdkState(FdkState.Anybody, null, FdkState.NoRoom);
            FdkState oneWay = new FdkState(FdkState.Anybody, null, 5), hh = new FdkState((int)CommonDoor.tLock.SelectedHousehold, new object(), FdkState.NoRoom);
            // the case: the Sim was out on two checks, the front door still has the trap's lock
            bool fixedCase = FtdCore.Decide(on, FtdCore.OutChecks) == FtdCore.Release && FtdCore.DoorBack(bareA, bareN, false) == bareA;
            bool controls = FtdCore.Decide(on, 0) == FtdCore.None && FtdCore.Decide(on, 1) == FtdCore.Wait
                && FtdCore.DoorBack(bareA, bareN, true) == null && FtdCore.DoorBack(bareA, bareA, false) == null
                && FtdCore.DoorBack(bareA, hh, false) == null && FtdCore.DoorBack(oneWay, bareN, false) == oneWay;
            string v = on ? (fixedCase ? "FIXED" : "UNEXPECTED") : (FtdCore.Decide(on, FtdCore.OutChecks) == FtdCore.Would ? "BROKEN" : "UNEXPECTED");
            return "firetrapdoors check (" + (on ? "on" : "off") + "): trap released after its Sim left=" + fixedCase + "; controls ok=" + controls
                + "; verdict: " + (controls ? v : "UNEXPECTED") + "; " + counters;
        }
    }
}
