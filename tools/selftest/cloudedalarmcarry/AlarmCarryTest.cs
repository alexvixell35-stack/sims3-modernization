using System;
using Ts3Fixes;

// Offline cases of CloudedAlarmCarryCore (docs/clouded-mutations-objtime.md §4). Prints PASS/FAIL lines; exit 1 on any FAIL.
static class AlarmCarryTest
{
    static int sFail;
    static void Ok(bool c, string m) { Console.WriteLine((c ? "PASS " : "FAIL ") + m); if (!c) sFail++; }

    static int Main()
    {
        // capture: only on, live, paged, non-Sim, AlwaysPersisted, not yielding
        Ok(CloudedAlarmCarryCore.Capture(true, false, true, false, 0, false), "persisted alarm of a paged object is captured");
        Ok(!CloudedAlarmCarryCore.Capture(false, false, true, false, 0, false), "switch off: nothing");
        Ok(!CloudedAlarmCarryCore.Capture(true, true, true, false, 0, false), "cleared timer skipped");
        Ok(!CloudedAlarmCarryCore.Capture(true, false, false, false, 0, false), "owner not paged (kept / outside): it keeps its own alarm");
        Ok(!CloudedAlarmCarryCore.Capture(true, false, true, true, 0, false), "Sim owner never captured");
        Ok(!CloudedAlarmCarryCore.Capture(true, false, true, false, 1, false), "DeleteOnReset not carried");
        Ok(!CloudedAlarmCarryCore.Capture(true, false, true, false, 2, false), "NeverPersisted not carried");
        Ok(!CloudedAlarmCarryCore.Capture(true, false, true, false, 0, true), "yielding alarm not carried");
        // targets
        Ok(CloudedAlarmCarryCore.Target(true, false, false, false) == CloudedAlarmCarryCore.kTargetOwner, "static callback = owner kind");
        Ok(CloudedAlarmCarryCore.Target(false, true, true, false) == CloudedAlarmCarryCore.kTargetOwner, "owner target");
        Ok(CloudedAlarmCarryCore.Target(false, false, true, false) == CloudedAlarmCarryCore.kTargetObject, "other object target");
        Ok(CloudedAlarmCarryCore.Target(false, false, true, true) == CloudedAlarmCarryCore.kTargetOther, "Sim target never remapped");
        Ok(CloudedAlarmCarryCore.Target(false, false, false, false) == CloudedAlarmCarryCore.kTargetOther, "component / helper target skipped");
        // decide: owner, target, then startup wins (no double fire)
        Ok(CloudedAlarmCarryCore.Decide(true, true, false) == CloudedAlarmCarryCore.kRestore, "restore");
        Ok(CloudedAlarmCarryCore.Decide(true, true, true) == CloudedAlarmCarryCore.kSkipStartup, "startup armed the same callback: skip");
        Ok(CloudedAlarmCarryCore.Decide(false, true, true) == CloudedAlarmCarryCore.kSkipOwnerGone, "owner gone first");
        Ok(CloudedAlarmCarryCore.Decide(true, false, false) == CloudedAlarmCarryCore.kSkipTarget, "target gone");
        // time: replayed alarms keep their time left from the page-out, others keep their own time
        Ok(CloudedAlarmCarryCore.At(1000, 5000, 900, true) == 1000 + 4100, "replayed: shifted by the time out");
        Ok(CloudedAlarmCarryCore.At(1000, 5000, 900, false) == 1000, "not replayed: own time (EA's late fire)");
        Ok(CloudedAlarmCarryCore.At(1000, 800, 900, true) == 1000, "clock behind the page-out: unchanged");
        Ok(CloudedAlarmCarryCore.At(1000, 5000, 0, true) == 1000, "no page-out clock: unchanged");
        // kCloudedAlarmCarryAll (§4.2): what a save keeps, on the lot manager and Global, owner-less by anchor, never Sims
        Ok(CloudedAlarmCarryCore.CaptureAll(true, false, true, 0, false), "wide: AlwaysPersisted captured");
        Ok(CloudedAlarmCarryCore.CaptureAll(true, false, true, 1, false), "wide: DeleteOnReset captured (a save keeps it)");
        Ok(!CloudedAlarmCarryCore.CaptureAll(true, false, true, 2, false), "wide: NeverPersisted never");
        Ok(!CloudedAlarmCarryCore.CaptureAll(true, false, true, 0, true), "wide: yielding never");
        Ok(!CloudedAlarmCarryCore.CaptureAll(true, true, true, 0, false), "wide: cleared never");
        Ok(!CloudedAlarmCarryCore.CaptureAll(false, false, true, 0, false), "wide: off nothing");
        Ok(!CloudedAlarmCarryCore.CaptureAll(true, false, false, 0, false), "wide: not mine never");
        Ok(CloudedAlarmCarryCore.Mine(false, true, false, false, false), "mine: paged object owner");
        Ok(!CloudedAlarmCarryCore.Mine(false, true, true, true, false), "mine: Sim owner never (selected Sim, household)");
        Ok(!CloudedAlarmCarryCore.Mine(false, false, false, true, false), "mine: owner outside the page set keeps its alarm even if the target is paged");
        Ok(CloudedAlarmCarryCore.Mine(true, false, false, true, false), "mine: owner-less, anchor paged");
        Ok(!CloudedAlarmCarryCore.Mine(true, false, false, true, true), "mine: owner-less, Sim anchor never");
        Ok(!CloudedAlarmCarryCore.Mine(true, false, false, false, false), "mine: owner-less, anchor outside");
        Ok(CloudedAlarmCarryCore.RemoveStale(true, false), "Global stale removed at capture (no double fire)");
        Ok(CloudedAlarmCarryCore.RemoveStale(false, true), "owner-less lot stale removed at capture");
        Ok(!CloudedAlarmCarryCore.RemoveStale(false, false), "lot owner timer: Dispose clears it, nothing removed");
        Ok(CloudedAlarmCarryCore.ClosureField(true, false, false, false) == CloudedAlarmCarryCore.kFieldCopy, "closure null field copied");
        Ok(CloudedAlarmCarryCore.ClosureField(false, true, false, false) == CloudedAlarmCarryCore.kFieldCopy, "closure value field copied");
        Ok(CloudedAlarmCarryCore.ClosureField(false, false, true, false) == CloudedAlarmCarryCore.kFieldRemap, "closure object field remapped");
        Ok(CloudedAlarmCarryCore.ClosureField(false, false, true, true) == CloudedAlarmCarryCore.kFieldReject, "closure Sim field rejects");
        Ok(CloudedAlarmCarryCore.ClosureField(false, false, false, false) == CloudedAlarmCarryCore.kFieldReject, "closure interaction field rejects");
        Ok(CloudedAlarmCarryCore.TargetAll(false, false, false, false, true, false) == CloudedAlarmCarryCore.kTargetComponent, "component target");
        Ok(CloudedAlarmCarryCore.TargetAll(false, false, false, false, false, true) == CloudedAlarmCarryCore.kTargetClosure, "closure target");
        Ok(CloudedAlarmCarryCore.TargetAll(false, false, false, false, false, false) == CloudedAlarmCarryCore.kTargetOther, "helper target stays skip");
        Ok(CloudedAlarmCarryCore.TargetAll(false, false, true, true, false, true) == CloudedAlarmCarryCore.kTargetOther, "Sim target never, even with closure flag");
        Ok(CloudedAlarmCarryCore.TargetAll(false, true, true, false, false, false) == CloudedAlarmCarryCore.kTargetOwner, "wide keeps the owner kind");
        Ok(CloudedAlarmCarryCore.TargetAll(true, false, false, false, false, false) == CloudedAlarmCarryCore.kTargetOwner, "wide keeps the static kind");
        Console.WriteLine(sFail == 0 ? "cloudedalarmcarry: PASS" : "cloudedalarmcarry: " + sFail + " FAIL");
        return sFail == 0 ? 0 : 1;
    }
}
