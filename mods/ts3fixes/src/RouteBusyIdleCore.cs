namespace Ts3Fixes
{
    // idlebusydefer / carpoolbusydefer (RouteBusyIdle.cs, docs/657 §6): the pure decisions. Offline model:
    // tools/selftest/routebusyidle.
    public static class RouteBusyIdleCore
    {
        public const int kIdleDeferCap = 3;    // idle alarms in a row one Sim may skip; the next one runs EA's check
        public const int kCarpoolDeferTicks = 8;  // as safespotdefer's kSafeSpotDeferTicks

        // Skip this idle alarm (EA re-arms it)? held: the route worker holds +0x918; exempt: household / selected / unknown
        // Sim; hh: idlebusydeferhh on; queued: an interaction heads the queue (EA returns at once, nothing to save);
        // skipped: alarms this Sim already skipped in a row.
        public static bool IdleDefer(bool held, bool exempt, bool hh, bool queued, int skipped)
        {
            return held && (!exempt || hh) && !queued && skipped < kIdleDeferCap;
        }

        // Sleep one more tick before the carpool skip check? first: the Run's first check; mayYield: the driver's own task
        // where a sleep is safe; exempt / hh: the rider's scope and carpoolbusydeferhh; busy: ROUTEBUSY; slept: ticks so far.
        public static bool CarpoolSleep(bool first, bool mayYield, bool exempt, bool hh, bool busy, int slept)
        {
            return first && mayYield && (!exempt || hh) && busy && slept < kCarpoolDeferTicks;
        }
    }
}
