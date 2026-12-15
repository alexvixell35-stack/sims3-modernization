using System;
using Ts3Fixes;

// docs/370 sec. 74: offline checks of CloudedRhHouseholdCore (kCloudedRabbitHoleHousehold rules)
static class RhHouseholdTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    static CloudedRhHouseholdCore.Facts Calm()
    {
        CloudedRhHouseholdCore.Facts f = new CloudedRhHouseholdCore.Facts();
        f.Known = true; f.ReadersOk = true;
        return f;
    }

    static int Main()
    {
        // a calm household job lot may cloud; every blocker keeps it in
        Check(CloudedRhHouseholdCore.MustLoad(Calm()) == null, "calm: may cloud");
        CloudedRhHouseholdCore.Facts f = Calm(); f.Known = false;
        Check(CloudedRhHouseholdCore.MustLoad(f) != null, "unknown facts: in (fail closed)");
        f = Calm(); f.ReadersOk = false;
        Check(CloudedRhHouseholdCore.MustLoad(f) != null, "unclassified reader: in (fail closed)");
        f = Calm(); f.AtLotOrInside = 1;
        Check(CloudedRhHouseholdCore.MustLoad(f) != null, "Sim at work / inside: in");
        f = Calm(); f.Commuting = 1;
        Check(CloudedRhHouseholdCore.MustLoad(f) != null, "commuting (carpool, bus, route): in");
        f = Calm(); f.OnDemand = 1;
        Check(CloudedRhHouseholdCore.MustLoad(f) != null, "on-demand page-in pending: in");
        f = Calm(); f.ScheduleUnknown = 1;
        Check(CloudedRhHouseholdCore.MustLoad(f) != null, "schedule unknown: in");
        f = Calm(); f.InWindow = 1;
        Check(CloudedRhHouseholdCore.MustLoad(f) != null, "commute window open: in");

        // commute window: a 9:00-17:00 work day opens at 6:00 (two-hour alarm at 7:00 minus the margin), closes at 17:00
        Check(!CloudedRhHouseholdCore.InWindow(true, 3, 9, 8), "3:00 before a 9:00 shift: closed");
        Check(!CloudedRhHouseholdCore.InWindow(true, 5.9, 9, 8), "5:54: closed");
        Check(CloudedRhHouseholdCore.InWindow(true, 6.0, 9, 8), "6:00 = start - 3 h: open");
        Check(CloudedRhHouseholdCore.InWindow(true, 6.99, 9, 8), "before the two-hour alarm: open");
        Check(CloudedRhHouseholdCore.InWindow(true, 12, 9, 8), "at work: open");
        Check(!CloudedRhHouseholdCore.InWindow(true, 17.5, 9, 8), "after the shift: closed");
        Check(!CloudedRhHouseholdCore.InWindow(false, 8, 9, 8), "day off: closed");
        // overnight shift 22:00 + 8 h: tail past midnight is open even on a day off; a lead crossing midnight is open
        Check(CloudedRhHouseholdCore.InWindow(false, 3, 22, 8), "overnight tail on a day off: open");
        Check(CloudedRhHouseholdCore.InWindow(true, 20, 22, 8), "22:00 shift at 20:00: open");
        Check(CloudedRhHouseholdCore.InWindow(false, 23, 1, 6), "1:00 shift: lead over midnight on a day off: open (fail closed)");
        Check(CloudedRhHouseholdCore.InWindow(true, 3, 9, 0), "no day length: open (fail closed)");
        // the page-in is always before the earliest commute alarm (two-hour warning at start - 2 h)
        for (double st = 0; st < 24; st += 0.5)
            Check(CloudedRhHouseholdCore.PageInHour(st) <= st - CloudedRhHouseholdCore.kAlarmLeadMinutes / 60.0 - 0.5, "page-in before the two-hour alarm at " + st);
        Check(CloudedRhHouseholdCore.kPageInMarginMinutes >= 30, "page-in margin >= 30 sim-min");

        // late page-in: arrival shifted back by exactly our wait, never more
        Check(Math.Abs(CloudedRhHouseholdCore.CompensatedArrivalHour(9.25, 15) - 9.0) < 1e-9, "15 min wait: 9:15 seen as 9:00");
        Check(CloudedRhHouseholdCore.CompensatedArrivalHour(9.25, 0) == 9.25, "no wait: unchanged");
        Check(CloudedRhHouseholdCore.CompensatedArrivalHour(9.25, -5) == 9.25, "negative wait: unchanged");
        Check(CloudedRhHouseholdCore.CompensatedArrivalHour(9.25, double.NaN) == 9.25, "unknown wait: unchanged");
        Check(Math.Abs(CloudedRhHouseholdCore.CompensatedArrivalHour(0.25, 30) - 23.75) < 1e-9, "wrap over midnight");

        // late page-in fix (Career.StartWorking): start ticks moved back by exactly our wait, never forward, never below 0
        Check(CloudedRhHouseholdCore.CompensatedStartTicks(10000, 15, 100) == 8500, "15 min wait: started 1500 ticks earlier");
        Check(CloudedRhHouseholdCore.CompensatedStartTicks(10000, 0, 100) == 10000, "no wait: unchanged");
        Check(CloudedRhHouseholdCore.CompensatedStartTicks(10000, -3, 100) == 10000, "negative wait: unchanged");
        Check(CloudedRhHouseholdCore.CompensatedStartTicks(10000, double.NaN, 100) == 10000, "unknown wait: unchanged");
        Check(CloudedRhHouseholdCore.CompensatedStartTicks(0, 15, 100) == 0, "not at work (0 ticks): unchanged");
        Check(CloudedRhHouseholdCore.CompensatedStartTicks(1000, 15, 100) == 1000, "wait past the epoch: unchanged");
        // go-to-work alarm: every input against the rule written out (bits: stale, targets, owner, bound, level, parked, waiting)
        for (int i = 0; i < 128; i++)
        {
            bool st = (i & 1) != 0, tg = (i & 2) != 0, ow = (i & 4) != 0, bo = (i & 8) != 0, lv = (i & 16) != 0, pk = (i & 32) != 0, wa = (i & 64) != 0;
            int want = CloudedRhHouseholdCore.kPush;
            if (st) { if (!ow) want = CloudedRhHouseholdCore.kPushStale; if (!lv) want = CloudedRhHouseholdCore.kPushStale; if (!bo) if (!tg || !pk) want = CloudedRhHouseholdCore.kPushStale; }
            if (tg) if (pk) if (wa) want = CloudedRhHouseholdCore.kPushWaiting;
            Check(CloudedRhHouseholdCore.WorkPush(st, tg, ow, bo, lv, pk, wa) == want, "work push case " + i);
        }
        Check(CloudedRhHouseholdCore.WorkPush(true, true, true, false, true, true, false) == 0, "lot out: pushed, the stand-in waits");
        Check(CloudedRhHouseholdCore.WorkPush(true, true, false, false, true, true, false) == 1, "fired or retired: no push");
        Check(CloudedRhHouseholdCore.WaitInTime(0.5, 0.5) && CloudedRhHouseholdCore.WaitInTime(0.45, 0.5) && CloudedRhHouseholdCore.WaitInTime(2, 5), "left on time");
        Check(!CloudedRhHouseholdCore.WaitInTime(0.3, 0.5) && !CloudedRhHouseholdCore.WaitInTime(0, 0) && !CloudedRhHouseholdCore.WaitInTime(-1, 0), "left late: vanilla is late too");
        for (int i = 0; i < 64; i++)
            Check(CloudedRhHouseholdCore.MissedStart((i & 1) != 0, (i & 2) != 0, (i & 4) != 0, (i & 8) != 0, (i & 16) != 0, (i & 32) != 0) == (i == 31), "missed start case " + i);
        // the wait counts from the vanilla leave hour (start - travel, never before start - 2 h)
        Check(Math.Abs(CloudedRhHouseholdCore.LeaveHour(9, 0.5) - 8.5) < 1e-9, "30 min travel: leave 8:30");
        Check(Math.Abs(CloudedRhHouseholdCore.LeaveHour(9, 5) - 7) < 1e-9, "travel over 2 h: clamped to 7:00");
        Check(CloudedRhHouseholdCore.LeaveHour(9, 0) == 9, "no travel history: leave at start (no over-credit)");
        // EA's end-of-day alarm (FinishTime + 0.016 h) reads the building: still in the window
        Check(CloudedRhHouseholdCore.InWindow(true, 17.02, 9, 8), "end alarm 17:01: open");
        Check(!CloudedRhHouseholdCore.InWindow(true, 17.3, 9, 8), "17:18: closed");

        // docs/370 §130 ProSports game day (first alarm 14:45 sandwich boards, drop-off 22:00)
        Check(!CloudedRhHouseholdCore.GameDayWindow(false, 18, 14.75, 22), "not a game day: closed");
        Check(!CloudedRhHouseholdCore.GameDayWindow(true, 13.7, 14.75, 22), "13:42 on a game day: closed");
        Check(CloudedRhHouseholdCore.GameDayWindow(true, 13.75, 14.75, 22), "first alarm - 1 h: open");
        Check(CloudedRhHouseholdCore.GameDayWindow(true, 18.75, 14.75, 22), "kick-off: open");
        Check(CloudedRhHouseholdCore.GameDayWindow(true, 22.2, 14.75, 22), "drop-off + 12 min: open");
        Check(!CloudedRhHouseholdCore.GameDayWindow(true, 22.3, 14.75, 22), "drop-off + 18 min: closed");

        // readers: any F or a missing guard = not ok; W needs no hook
        Check(CloudedRhHouseholdCore.ReadersOk("GSPW", new bool[] { true, true, true, false }), "all classified + guards in: ok");
        Check(!CloudedRhHouseholdCore.ReadersOk("GSPF", new bool[] { true, true, true, true }), "an F reader: not ok");
        Check(!CloudedRhHouseholdCore.ReadersOk("GSP", new bool[] { true, false, true }), "a guard not installed: not ok");
        Check(!CloudedRhHouseholdCore.ReadersOk("G?", new bool[] { true, true }), "unknown class: not ok");
        Check(!CloudedRhHouseholdCore.ReadersOk("", new bool[0]), "empty table: not ok");
        Check(!CloudedRhHouseholdCore.ReadersOk("GS", new bool[] { true }), "length mismatch: not ok");

        // performance credit (sec. 74.8): only the minutes after the shift start that our wait cost, never more than the wait
        Check(CloudedRhHouseholdCore.LostWorkMinutes(9.5, 9, 45) == 30, "arrive 9:30 after a 45 min wait: 30 min lost");
        Check(CloudedRhHouseholdCore.LostWorkMinutes(9.5, 9, 10) == 10, "arrive 9:30 after a 10 min wait: 10 min lost");
        Check(CloudedRhHouseholdCore.LostWorkMinutes(8.9, 9, 45) == 0, "arrive before the start: nothing lost");
        Check(CloudedRhHouseholdCore.LostWorkMinutes(9.5, 9, 0) == 0, "no wait: nothing lost");
        Check(CloudedRhHouseholdCore.LostWorkMinutes(0.25, 23.75, 60) == 30, "start 23:45, arrive 0:15: 30 min lost");
        Check(CloudedRhHouseholdCore.LostWorkMinutes(-1, 9, 30) == 0, "no arrival: nothing");
        Check(Math.Abs(CloudedRhHouseholdCore.PerfCredit(6, 30) - 3) < 1e-9, "6 per hour x 30 min = 3");
        Check(Math.Abs(CloudedRhHouseholdCore.PerfCredit(-4, 15) + 1) < 1e-9, "negative rate credited as EA would add it");
        Check(CloudedRhHouseholdCore.PerfCredit(6, 0) == 0, "nothing lost: no credit");

        // beeper: only the parked job's push NRE is ours
        Check(CloudedRhHouseholdCore.BeepIsOurs(true, true, true, "BeeperEventHandler"), "parked push: ours");
        Check(CloudedRhHouseholdCore.BeepIsOurs(true, true, true, null), "parked push, no frame info: ours");
        Check(!CloudedRhHouseholdCore.BeepIsOurs(false, true, true, "BeeperEventHandler"), "bound job: rethrow");
        Check(!CloudedRhHouseholdCore.BeepIsOurs(true, false, true, "BeeperEventHandler"), "before the last block: rethrow");
        Check(!CloudedRhHouseholdCore.BeepIsOurs(true, true, false, "BeeperEventHandler"), "no queue: rethrow");
        Check(!CloudedRhHouseholdCore.BeepIsOurs(true, true, true, "ShowOccupationTNS"), "throw in a callee: rethrow");

        Console.WriteLine(sFails == 0 ? "rhhousehold core: ok" : "rhhousehold core: " + sFails + " FAIL");
        return sFails == 0 ? 0 : 1;
    }
}
