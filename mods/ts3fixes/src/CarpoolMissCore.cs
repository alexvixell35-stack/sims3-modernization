namespace Ts3Fixes
{
    // Rules of carpoolmisshh and sureshotkeep (docs/962, docs/963), pure so tools/selftest/career checks them offline.
    public static class CarpoolMissCore
    {
        // Sims3.Gameplay.Actors.ExitReason bits that mean somebody chose to end the ride: the player (UserCanceled), a more
        // urgent interaction (HigherPriorityNext, PriorityOverride), a script (CanceledByScript: job lost, EA's 360-minute
        // ride failsafe) or a suspension / interruption request. A ride that ended with one of these is left alone.
        public const int kChosen = 0x20 | 0x10 | 0x100 | 0x200 | 0x1000 | 0x80000;
        public const int kRouteFailed = 0x4;

        public const int kNone = 0, kPush = 1, kWould = 2, kChosenExit = 3, kNotWork = 4, kAlarm = 5;

        // A carpool or school bus ride from home did not take a household Sim. rideOk: the Sim got in (GetInCarpool.Run true).
        // pickUp: the ride leaves from the Sim's home lot (EA's GetInCarpool.mbIsPickUp). hasJob: the Sim still holds the job
        // (the school for a school bus) with a place of work. allowedNow: EA's Occupation.IsAllowedToWork. workQueued: the
        // work interaction is already in the Sim's queue (EA's own straggler push, or the player's click).
        //   kPush   add EA's work interaction at the END of the queue (nothing queued is moved or cancelled)
        //   kAlarm  too early for the work interaction's own test: set EA's go-to-work alarm, as for a Sim without a carpool
        public static int Rider(bool on, bool rideOk, bool pickUp, bool selectable, int exitReasons, bool seated, bool prom, bool hasJob, bool dayOff, bool allowedNow, bool workQueued)
        {
            if (rideOk || !pickUp || !selectable || seated) return kNone;
            if ((exitReasons & kChosen) != 0) return kChosenExit;
            if (prom || !hasJob || dayOff || workQueued) return kNotWork;
            if (!on) return kWould;
            return allowedNow ? kPush : kAlarm;
        }
    }

    public static class SureShotKeepCore
    {
        public const int kNone = 0, kRestore = 1, kWould = 2;

        // CareerEventManager.SureShotEvent is not saved: the constructor and OnLoadFixup copy it from the career's shared
        // data, CancelAllActiveEvents (the Sim stops being selectable) nulls it. Invariant: it equals Career.SureShotEvent.
        public static int After(bool on, bool hasCareer, bool fieldNull, bool careerHasSureShot)
        {
            if (!hasCareer || !fieldNull || !careerHasSureShot) return kNone;
            return on ? kRestore : kWould;
        }
    }
}
