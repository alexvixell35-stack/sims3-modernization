namespace Ts3Fixes
{
    // Rules of beeperend / beeperendhh, skipworkstale and medalarmnull (docs/976, 978, 979), pure so
    // tools/selftest/career2 checks them offline.
    public static class BeeperEndCore
    {
        public const int kEa = 0, kWithhold = 1, kWould = 2;

        // Medical / LawEnforcement.EndOfBeeperEventHandler: the alarm at the end of a pager call-out. EA clears the two
        // call-out flags and then, when the Sim may no longer work, adds ExitReason.CanceledByScript to the Sim with no
        // test of what the Sim is doing. It is meant to end the call-out's WorkInRabbitHole; for a Sim that ignored the
        // page, already left, or has left the job it ends whatever interaction is running instead. EA's own guarded
        // sites (Career.LeaveJob, Career.SetLevel) test `CurrentInteraction is WorkInRabbitHole` first.
        //   held: the career is still the Sim's occupation.  inWork: the Sim's current interaction is WorkInRabbitHole.
        //   scope: the switch that covers this Sim is on (beeperend for other Sims, beeperendhh for the household).
        // EA's body runs whenever its exit reason can only land on the work interaction of this job. Otherwise the two
        // flags are cleared (and Medical's next page rolled) as EA does, and no exit reason is added.
        // #934 review: a call-out whose Sim object is gone has unknown scope, and unknown scope counts as household
        // (the household switch decides), not as an NPC.
        public static bool HouseholdScope(bool hasSim, bool playerSim) { return !hasSim || playerSim; }

        public static int End(bool scope, bool hasSim, bool held, bool inWork)
        {
            if (hasSim && held && inWork) return kEa;
            return scope ? kWithhold : kWould;
        }
    }

    public static class SkipWorkStaleCore
    {
        public const int kEa = 0, kDrop = 1, kWould = 2;

        // Career.SkippingWorkCallback: a Sim-owned alarm set at the start of a school or part-time shift, due 30
        // sim-minutes later; it sends kSkippingWork when Career.IsMissingWork(). Career.LeaveJobNow does not remove it
        // and IsMissingWork has no test that the job is still held, so a job left in that half hour reports its former
        // owner as skipping (Punishment adds MissingWork / MissingSchool trouble points).
        //   held: the career is still the Sim's occupation or school.
        public static int Fire(bool on, bool hasOwner, bool held)
        {
            if (hasOwner && held) return kEa;
            return on ? kDrop : kWould;
        }
    }

    public static class MedAlarmNullCore
    {
        public const int kEa = 0, kClear = 1, kWould = 2;

        // Medical.RemoveLotAlarm: `if (handle is set) { OwnerDescription.CreatedSim.RemoveAlarm(handle); handle = invalid; }`.
        // The emergency alarm is Sim-owned and OnTriggerEmergency never clears the handle, so the handle stays set after
        // the alarm fired and after the Sim object is gone. Medical.LeaveJobNow calls it for a Sim that is not in the
        // world (SimDescription.Dispose, death of a Sim with no object): a NullReferenceException before
        // RemoveLotListeners and before the caller's remaining teardown. With no Sim object the Sim-owned alarm is gone
        // with it, so clearing the handle is all that is left to do.
        public static int Remove(bool on, bool handleSet, bool hasSim)
        {
            if (!handleSet || hasSim) return kEa;
            return on ? kClear : kWould;
        }
    }
}
