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

        // capture at page-out: only what a save + load keeps and a re-cloud cannot rebuild (DeleteOnReset alarms belong to
        // interactions the drop ends, NeverPersisted ones the object re-arms itself at startup). A yielding alarm is captured like any
        // other: until 2026-12-13 it was left out because it "needs its Sim's task" [inferred then, wrong]. EA runs it in a task of its
        // own (AlarmManager.InvokeYieldingAlarm) and saves it with its yielding bit [verified]; left out, a ChildPlaceholder never made
        // its child again. Only the catch-up may not fire one (it calls in our task): Replays.
        public static bool Capture(bool on, bool cleared, bool ownerPaged, bool ownerSim, int alarmType)
        {
            return on && !cleared && ownerPaged && !ownerSim && alarmType == kAlwaysPersisted;
        }

        public const int kYieldBit = 0x40;   // Timer.mData, YieldRequired [verified]; EA's getter is swapped (GameSpeed787), read the bit
        // an alarm the catch-up replays (and whose time is therefore shifted): the lot manager's, with an owner, never a yielding one
        public static bool Replays(bool global, bool hasOwner, int data, bool catchUpTakes)
        {
            return !global && hasOwner && (data & kYieldBit) == 0 && catchUpTakes;
        }

        // the page-out's answer while a yielding callback runs. The first 120 s "(retry)": asked again soon (SaveAllCore.After reads the
        // word). A callback that sleeps for longer: without the word the lot waits the trigger's normal 600 s. The callback is never cut.
        public const long kRunningRetryUs = 120000000L;
        public static string RunningAnswer(string callback, string type, long waitedUs)
        {
            return "a yielding alarm is running " + callback + " on " + type + " for " + waitedUs / 1000000 + " s" + (waitedUs < kRunningRetryUs ? " (retry)" : "");
        }

        // the page-in gave back fewer alarms than the page-out took. never = targets no page-in can find (a Sim, an interaction: known
        // at the capture), killed = owners the game destroyed during the drop
        public static bool Unequal(int captured, int back, int never, int killed) { return back != captured - never - killed; }

        // ChildPlaceholder: EA's own alarm is missing (a save written by a build that lost it, or a page-out between the placeholder and
        // its alarm). A body = EA's swap is still running: an alarm now would end the placeholder under it.
        public static bool PlaceholderRearm(bool noDescription, bool body, bool alarmLive) { return !noDescription && !body && !alarmLive; }

        // a baby or toddler that had a placeholder or our claim at the page-out and has nothing at the page-in
        public static bool ChildLost(bool residentNow, bool body, bool placeholder, bool claim, bool waiting, bool far, bool away)
        {
            return residentNow && !body && !placeholder && !claim && !waiting && !far && !away;
        }

        // kCloudedAlarmCarryAll (§4.2): everything a save keeps (Timer.Persisted = AlwaysPersisted or DeleteOnReset [verified]) on the
        // lot manager AND AlarmManager.Global. "Mine" = the timer belongs to the paged set: its owner is a paged non-Sim object, or it has
        // no owner and its callback's anchor (target object, a component's owner, a closure's object) is a paged non-Sim object.
        public static bool Mine(bool ownerNull, bool ownerPaged, bool ownerSim, bool anchorPaged, bool anchorSim)
        {
            return ownerNull ? anchorPaged && !anchorSim : ownerPaged && !ownerSim;
        }

        public static bool CaptureAll(bool on, bool cleared, bool mine, int alarmType)
        {
            return on && !cleared && mine && alarmType >= kAlwaysPersisted && alarmType < kNeverPersisted;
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

        // page-in: did the object's startup already make this carried alarm? Same callback method, same target (a closure is cloned at
        // the page-in, so for it the method is enough), same kind (repeating 0x80, yielding 0x40, type 0x18), live, and not answering for
        // another carried alarm yet (taken: also every timer the carry itself put back). Owner: the shell looks at that owner's only.
        public static bool StartupMade(bool sameMethod, bool sameTarget, bool closure, int liveData, int carriedData, bool taken)
        {
            return sameMethod && (sameTarget || closure) && ((liveData ^ carriedData) & 0xD8) == 0 && (liveData & 0x20) == 0 && !taken;
        }

        // ... and is it the same alarm by its time (ticks; period 0 = one-time)? One-time: the same due time. Repeating: the same period,
        // and for whole days also the same hour and day in it (Monday's and Wednesday's alarm are two). A shorter period counts
        // from the moment it was armed: the period is enough. Within a minute: EA computes the time through a float.
        public static bool SameTime(long liveDue, long livePeriod, long due, long period, long day, long minute)
        {
            if (livePeriod != period) return false;
            long off = liveDue > due ? liveDue - due : due - liveDue;
            if (period > 0)
            {
                if (period % day != 0) return true;
                off %= period;
                if (off > period - off) off = period - off;
            }
            return off <= minute;
        }

        // an alarm the startup already made wins (never two alarms for one mechanism)
        public const int kRestore = 0, kSkipStartup = 1, kSkipOwnerGone = 2, kSkipTarget = 3;
        public static int Decide(bool ownerBack, bool targetBack, bool sameCallbackArmed)
        {
            if (!ownerBack) return kSkipOwnerGone;
            if (!targetBack) return kSkipTarget;
            if (sameCallbackArmed) return kSkipStartup;
            return kRestore;
        }

        // save-load (CslAlarmPark, docs/418 §4.1): is this manager AlarmManager.Global? The loaded world lot's manager becomes Global in
        // a load event whose place before or after the hold is not settled: the world lot's manager counts as Global either way.
        public static bool ParkGlobal(bool isGlobalNow, bool worldLot) { return isGlobalNow || worldLot; }

        // at a lot's page-in, does a parked alarm go back? A lot manager's with its lot (kBackReplay: the catch-up may replay it); a
        // Global one once its object is there (any lot), always at its saved time (the catch-up reads the lot manager only).
        public const int kBackNot = 0, kBackReplay = 1, kBackSaved = 2;
        public static int ParkedBack(bool global, bool sameLot, bool objectThere)
        {
            if (global) return objectThere ? kBackSaved : kBackNot;
            return sameLot ? kBackReplay : kBackNot;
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
// mutants for gate-check --run-mutants (check: node tools/selftest/cloudedalarmcarry/run.ts)
// mutant: ["carry: cleared alarm captured","on && !cleared && ownerPaged","on && ownerPaged"]
// mutant: ["carry: a Sim's alarm captured","ownerPaged && !ownerSim && alarmType","ownerPaged && alarmType"]
// mutant: ["carry: yielding alarm replayed","(data & kYieldBit) == 0 && catchUpTakes","catchUpTakes"]
// mutant: ["carry: Global alarm replayed","!global && hasOwner","hasOwner"]
// mutant: ["carry: never soon enough","waitedUs < kRunningRetryUs ?","waitedUs < 0 ?"]
// mutant: ["carry: lost target not counted","captured - never - killed","captured - killed"]
// mutant: ["carry: killed owner not counted","captured - never - killed","captured - never"]
// mutant: ["carry: placeholder rearmed under its child","!noDescription && !body && !alarmLive","!noDescription && !alarmLive"]
// mutant: ["carry: second placeholder alarm","!noDescription && !body && !alarmLive","!noDescription && !body"]
// mutant: ["carry: far child counts as lost","!waiting && !far && !away","!waiting && !away"]
// mutant: ["carry: claimed child counts as lost","!placeholder && !claim && !waiting","!placeholder && !waiting"]
// mutant: ["carry: wide mode takes a Sim's closure","anchorPaged && !anchorSim","anchorPaged"]
// mutant: ["carry: wide mode takes never persisted","alarmType < kNeverPersisted;","alarmType <= kNeverPersisted;"]
// mutant: ["carry: stale Global timer left","return global || ownerNull;","return ownerNull;"]
// mutant: ["carry: closure with a Sim remapped","if (isGameObject && !isSim) return kFieldRemap;","if (isGameObject) return kFieldRemap;"]
// mutant: ["carry: Sim target taken","if (isGameObject && !isSim) return kTargetObject;","if (isGameObject) return kTargetObject;"]
// mutant: ["carry: wide Sim target taken as component","if (k != kTargetOther || isGameObject) return k;","if (k != kTargetOther) return k;"]
// mutant: ["carry: cleared startup alarm counts"," && (liveData & 0x20) == 0",""]
// mutant: ["carry: one startup alarm answers twice"," && !taken;",";"]
// mutant: ["carry: other period is the same","if (livePeriod != period) return false;",""]
// mutant: ["carry: other weekday is the same","if (period % day != 0) return true;","return true;"]
// mutant: ["carry: wrap of the period ignored","if (off > period - off) off = period - off;",""]
// mutant: ["carry: owner gone restored","if (!ownerBack) return kSkipOwnerGone;",""]
// mutant: ["carry: two alarms for one mechanism","if (sameCallbackArmed) return kSkipStartup;",""]
// mutant: ["carry: world lot manager not Global","return isGlobalNow || worldLot;","return isGlobalNow;"]
// mutant: ["carry: parked Global alarm back too early","return objectThere ? kBackSaved : kBackNot;","return kBackSaved;"]
// mutant: ["carry: lot alarm back with another lot","return sameLot ? kBackReplay : kBackNot;","return kBackReplay;"]
// mutant: ["carry: kept time shifted","if (!replayed || outT <= 0","if (outT <= 0"]
// mutant: ["carry: replayed time not shifted","return ticks + (now - outT);","return ticks;"]
