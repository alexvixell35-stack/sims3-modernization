using System;

namespace Ts3Fixes
{
    // Rules of the far-rh L1 completion (docs/406 §9.6, switch farrhl1, default on): what the far-Sim career step's detach
    // also strips (ProSports game-day alarms, the demotion alarm, carpools) and what its reattach re-arms, including the
    // AlwaysPersisted go-to-work one-shot (docs/406 §9.4 item 7, the V-784-2 correction). Pure, no game types: selftest
    // tools/selftest/farrhl1. Game side: FarCareerL1.cs.
    public static class FarCareerL1Core
    {
        public const int KGameDay = 1, KDemotion = 2, KCarpool = 4;

        // detach: kinds that are armed now; a player, selected or unknown-scope Sim is never stripped (household rule)
        public static int StripMask(bool playerOrUnknown, bool gameDayArmed, bool demotionArmed, bool carpool)
        {
            if (playerOrUnknown) return 0;
            int m = 0;
            if (gameDayArmed) m |= KGameDay;
            if (demotionArmed) m |= KDemotion;
            if (carpool) m |= KCarpool;
            return m;
        }

        // ProSports game days: EA arms them in SetLevel only when none are armed and the owner has a Sim (ProSports.cs:888);
        // armed already (a level change at reattach ran SetLevel with a Sim) = leave them, no second set
        public static bool GameDayRearm(int mask, bool winLoss, bool endArmed, bool hasSim)
        {
            return (mask & KGameDay) != 0 && winLoss && !endArmed && hasSim;
        }

        // demotion: EA's SetLevel clears mDemotionImminent (Career.cs:4243 -> RemoveDemotionAlarm); still imminent = re-arm
        public static bool DemotionRearm(int mask, bool imminentNow)
        {
            return (mask & KDemotion) != 0 && imminentNow;
        }

        // carpool: under EA's Career.OnStartup condition (Career.cs:2221-2228); EA's ScheduleCarpool checks selectable itself
        public static bool CarpoolRearm(int mask, bool levelHasCarpool, bool enabled, bool pickUpNone)
        {
            return (mask & KCarpool) != 0 && levelHasCarpool && enabled && pickUpNone;
        }

        // go-to-work one-shot: EA makes it from the two-hours-before alarm (Occupation.cs:3366-3378), which the reattach
        // re-arms for the next work day only. Inside the window before today's start (0 < hours until start < 2, the start
        // on a work day) that alarm has already passed, so the reattach runs its handler once. Strict < 2: at exactly 2 h
        // the re-armed day alarm may still fire today (a second one-shot).
        public static bool GoToWorkDue(double nowAbsH, float startH, int daysMask, bool hasSim, bool atWork)
        {
            if (!hasSim || atWork) return false;   // no work days: WorksOn is false
            double hod = nowAbsH % 24.0;
            double h = ((startH - hod) % 24.0 + 24.0) % 24.0;
            if (h <= 0.0 || h >= 2.0) return false;
            long day = (long)Math.Floor(nowAbsH / 24.0) + (hod + h >= 24.0 ? 1 : 0);
            return FarCareerCore.WorksOn(daysMask, day);
        }

        // demotion warning time left at the reattach: EA's alarm had `leftAtDetachH` hours at the detach; the far time since
        // then counts (deadline = detach + left). At least 1 h so the warning still fires and never starts a fresh 48 h.
        public const double DemotionMinH = 1.0;
        public static double DemotionLeftH(double leftAtDetachH, double detachAbsH, double nowAbsH)
        {
            double left = leftAtDetachH - (nowAbsH - detachAbsH);
            return left < DemotionMinH ? DemotionMinH : left;
        }

        // ProSports game day, reattach after that day's hour-before alarm (start - 1 h) has passed: the re-armed alarm only
        // covers the next game day. Game still ahead (now before the end of the game) = run EA's hour-before handler once so
        // the Sim goes to work; the game is over = skip (far Sims are plausible, not exact). Window kept inside one day
        // (shortcut: start >= 1 and start + length <= 24 as in EA's tunables; otherwise never due, upgrade if EA changes them).
        public static bool GameDayPushDue(int mask, double nowAbsH, float startH, float lenH, int gameDaysMask, bool hasSim)
        {
            if ((mask & KGameDay) == 0 || !hasSim) return false;
            if (startH < 1f || startH + lenH > 24f) return false;
            double hod = nowAbsH % 24.0;
            if (hod < startH - 1.0 || hod >= startH + lenH) return false;
            return FarCareerCore.WorksOn(gameDaysMask, (long)Math.Floor(nowAbsH / 24.0));
        }

        // harness: re-armed set is right and has no double (counts per callback kind after the reattach)
        public static bool RearmOk(int mask, bool hasSim, bool winLoss, bool imminent, int gameDayN, int demotionN, int maxPerKind)
        {
            if (maxPerKind > 1) return false;
            bool wantGameDay = (mask & KGameDay) != 0 && hasSim && winLoss;
            if (wantGameDay && gameDayN != 5) return false;
            bool wantDemotion = (mask & KDemotion) != 0 && imminent;
            if (wantDemotion && demotionN != 1) return false;
            return true;
        }

        // save while stripped: which stripped kinds go back in for the write (AlwaysPersisted, EA's load does not re-arm them); no
        // Sim is asked for, EA's own save of such an NPC has them too. Carpools are not put back (EA's OnStartup schedules them)
        public static int SaveMask(int mask, bool winLoss, bool gameDayArmed, bool imminent, bool demotionArmed)
        {
            int m = 0;
            if ((mask & KGameDay) != 0 && winLoss && !gameDayArmed) m |= KGameDay;
            if ((mask & KDemotion) != 0 && imminent && !demotionArmed) m |= KDemotion;
            return m;
        }

        public delegate void Step();
        public delegate uint WriteFn();
        // the write with the alarms back in; stripped again whatever the write does (failed, threw)
        public static uint SaveWrite(Step back, WriteFn write, Step strip)
        {
            try { back(); return write(); }
            finally { strip(); }
        }

        // repair of a save written while stripped: missing = no handle and no timer; a Sim as EA's SetLevel asks (game days)
        public static int RepairMask(bool playerOrUnknown, bool hasSim, bool winLoss, bool gameDayHandle, int gameDayTimers, bool imminent, bool demotionHandle, int demotionTimers)
        {
            if (playerOrUnknown) return 0;
            int m = 0;
            if (hasSim && winLoss && !gameDayHandle && gameDayTimers == 0) m |= KGameDay;
            if (imminent && !demotionHandle && demotionTimers == 0) m |= KDemotion;
            return m;
        }

        public static string MaskName(int m)
        {
            if (m == 0) return "none";
            string s = "";
            if ((m & KGameDay) != 0) s += "+gameday";
            if ((m & KDemotion) != 0) s += "+demotion";
            if ((m & KCarpool) != 0) s += "+carpool";
            return s.Substring(1);
        }
    }
}
