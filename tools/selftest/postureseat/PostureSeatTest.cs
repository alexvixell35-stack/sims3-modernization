// Offline checks of CancelKeepSeatCore (cancelkeepseat / cancelkeepseathh, docs/991 §3).
using System;
using Ts3Fixes;

static class PostureSeatTest
{
    static int sRun, sFail;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL: " + what); } }

    static int Main()
    {
        const int none = CancelKeepSeatCore.kNextNone, sat = CancelKeepSeatCore.kNextSatisfied, other = CancelKeepSeatCore.kNextOther;
        // not the cancel-branch push: EA untouched whatever the switches
        Check(CancelKeepSeatCore.Decide(false, true, sat, false, true, true) == CancelKeepSeatCore.kEa, "outside the window: EA");
        Check(CancelKeepSeatCore.Decide(false, false, other, true, true, true) == CancelKeepSeatCore.kEa, "outside the window, loose: EA");
        // not a settled seat: EA's stand
        Check(CancelKeepSeatCore.Decide(true, false, sat, false, true, true) == CancelKeepSeatCore.kLoose, "loose seat: EA stand");
        Check(CancelKeepSeatCore.Decide(true, false, none, true, true, true) == CancelKeepSeatCore.kLoose, "loose seat, household: EA stand");
        // next needs another posture: EA's stand
        Check(CancelKeepSeatCore.Decide(true, true, other, false, true, true) == CancelKeepSeatCore.kNeedsOther, "next needs standing: EA stand");
        Check(CancelKeepSeatCore.Decide(true, true, 7, false, true, true) == CancelKeepSeatCore.kNeedsOther, "unknown next code: EA stand");
        // scope
        Check(CancelKeepSeatCore.Decide(true, true, sat, false, true, false) == CancelKeepSeatCore.kKeep, "NPC, npc switch: keep");
        Check(CancelKeepSeatCore.Decide(true, true, none, false, true, false) == CancelKeepSeatCore.kKeep, "NPC, empty queue: keep");
        Check(CancelKeepSeatCore.Decide(true, true, sat, false, false, true) == CancelKeepSeatCore.kWould, "NPC, only hh switch: would");
        Check(CancelKeepSeatCore.Decide(true, true, sat, true, true, false) == CancelKeepSeatCore.kWould, "household, only npc switch: would");
        Check(CancelKeepSeatCore.Decide(true, true, sat, true, false, true) == CancelKeepSeatCore.kKeep, "household, hh switch alone: keep");
        Check(CancelKeepSeatCore.Decide(true, true, none, true, false, false) == CancelKeepSeatCore.kWould, "household, both off: would");
        Check(CancelKeepSeatCore.Decide(true, true, other, true, false, true) == CancelKeepSeatCore.kNeedsOther, "household, next needs standing: EA stand");
        Console.WriteLine("postureseat selftest: " + (sRun - sFail) + "/" + sRun + " ok");
        return sFail == 0 ? 0 : 1;
    }
}
