namespace Ts3Fixes
{
    // Pure rules of CloudedAlarmCarry.cs (docs/clouded-mutations-objtime.md §4, kCloudedAlarmCarry). A re-cloud keeps exactly the
    // alarms a save + load keeps (AlarmType.AlwaysPersisted) for the objects it pages out, and gives them back at page-in under the
    // same handle. Household / selected / unknown: an alarm owned by a Sim or whose callback targets a Sim is never captured; the
    // shell skips the active household's lot and an unknown scope (no active household). No game types: compiled offline by
    // tools/selftest/cloudedalarmcarry.
    public static class CloudedAlarmCarryCore
    {
        public const int kAlwaysPersisted = 0, kDeleteOnReset = 1, kNeverPersisted = 2;   // AlarmType order [verified]

        // capture at page-out: only what a save + load keeps and a re-cloud cannot rebuild (a yielding alarm needs its Sim's task;
        // DeleteOnReset alarms belong to interactions the drop ends, NeverPersisted ones the object re-arms itself at startup)
        public static bool Capture(bool on, bool cleared, bool ownerPaged, bool ownerSim, int alarmType, bool yieldRequired)
        {
            return on && !cleared && ownerPaged && !ownerSim && alarmType == kAlwaysPersisted && !yieldRequired;
        }

        // kCloudedAlarmCarryAll (§4.2): everything a save keeps (Timer.Persisted = AlwaysPersisted or DeleteOnReset [verified]) on the
        // lot manager AND AlarmManager.Global. "Mine" = the timer belongs to the paged set: its owner is a paged non-Sim object, or it has
        // no owner and its callback's anchor (target object, a component's owner, a closure's object) is a paged non-Sim object.
        public static bool Mine(bool ownerNull, bool ownerPaged, bool ownerSim, bool anchorPaged, bool anchorSim)
        {
            return ownerNull ? anchorPaged && !anchorSim : ownerPaged && !ownerSim;
        }

        public static bool CaptureAll(bool on, bool cleared, bool mine, int alarmType, bool yieldRequired)
        {
            return on && !cleared && mine && alarmType >= kAlwaysPersisted && alarmType < kNeverPersisted && !yieldRequired;
        }

        // GameObject.Dispose clears only the owner's own lot manager by owner [verified]; a Global or owner-less timer stays with a dead
        // target and EA drops it at its fire (a static callback would still fire): remove it at capture so it can never fire beside the
        // restored one.
        public static bool RemoveStale(bool global, bool ownerNull) { return global || ownerNull; }

        // closure / helper targets (a compiler-generated display class or a functor class): every field is copied, an object field is remapped by id at page-in,
        // a Sim or any other reference (an interaction, another closure) refuses the whole alarm (counted target-skip)
        public const int kFieldCopy = 0, kFieldRemap = 1, kFieldReject = 2;
        public static int ClosureField(bool isNull, bool isValueOrString, bool isGameObject, bool isSim)
        {
            if (isNull || isValueOrString) return kFieldCopy;
            if (isGameObject && !isSim) return kFieldRemap;
            return kFieldReject;
        }

        // callback target kinds: the owner itself / a static callback, another object (paged or outside, found by id), anything else
        public const int kTargetOwner = 0, kTargetObject = 1, kTargetClosure = 2, kTargetComponent = 3, kTargetOther = -1;
        public static int Target(bool isNull, bool isOwner, bool isGameObject, bool isSim)
        {
            if (isNull || isOwner) return kTargetOwner;
            if (isGameObject && !isSim) return kTargetObject;
            return kTargetOther;
        }

        // the wide kinds: an ObjectComponent of a non-Sim object (found again by type on the new object), a closure whose fields all copy
        // or remap; the base kinds otherwise
        public static int TargetAll(bool isNull, bool isOwner, bool isGameObject, bool isSim, bool componentOfObject, bool closureOk)
        {
            int k = Target(isNull, isOwner, isGameObject, isSim);
            if (k != kTargetOther || isGameObject) return k;
            if (componentOfObject) return kTargetComponent;
            if (closureOk) return kTargetClosure;
            return kTargetOther;
        }

        // page-in: a startup that already armed the same callback on the same owner wins (never two alarms for one mechanism)
        public const int kRestore = 0, kSkipStartup = 1, kSkipOwnerGone = 2, kSkipTarget = 3;
        public static int Decide(bool ownerBack, bool targetBack, bool sameCallbackArmed)
        {
            if (!ownerBack) return kSkipOwnerGone;
            if (!targetBack) return kSkipTarget;
            if (sameCallbackArmed) return kSkipStartup;
            return kRestore;
        }

        // the fire time to restore. An alarm the catch-up replays (CxRun: allowed list or AlarmPark once) is put where the catch-up
        // reads its moment since the page-out exactly (time left from the page-out = ticks - outT, counted from now). Every other one
        // keeps its own time: when it is past, EA's AlarmManager fires it once at the next simulate as on a loaded lot that ran late.
        public static long At(long ticks, long now, long outT, bool replayed)
        {
            if (!replayed || outT <= 0 || now <= outT) return ticks;
            return ticks + (now - outT);
        }
    }
}
