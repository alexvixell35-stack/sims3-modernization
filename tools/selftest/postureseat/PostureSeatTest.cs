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
        // Scope helper
        Check(CancelKeepSeatCore.Scope(false, true, false) == CancelKeepSeatCore.kKeep, "scope: NPC on");
        Check(CancelKeepSeatCore.Scope(true, true, false) == CancelKeepSeatCore.kWould, "scope: household needs hh");
        // rockkeep: only a next action the rocking posture satisfies drops the get-up
        Check(CancelKeepSeatCore.RockDecide(none, false, true, true) == CancelKeepSeatCore.kNeedsOther, "rock: empty queue keeps EA's get-up");
        Check(CancelKeepSeatCore.RockDecide(other, false, true, true) == CancelKeepSeatCore.kNeedsOther, "rock: next needs standing keeps get-up");
        Check(CancelKeepSeatCore.RockDecide(sat, false, true, false) == CancelKeepSeatCore.kKeep, "rock: NPC rocks on");
        Check(CancelKeepSeatCore.RockDecide(sat, true, true, false) == CancelKeepSeatCore.kWould, "rock: household without rockkeephh would");
        Check(CancelKeepSeatCore.RockDecide(sat, true, false, true) == CancelKeepSeatCore.kKeep, "rock: household with rockkeephh");
        // standdedupe: same Sim, same seat, a live Stand that is not the entry itself
        Check(CancelKeepSeatCore.IsDupStand(true, true, true, false, false), "dup: same Sim, seat, live Stand");
        Check(!CancelKeepSeatCore.IsDupStand(true, false, true, false, false), "dup: other seat is not a duplicate");
        Check(!CancelKeepSeatCore.IsDupStand(false, true, true, false, false), "dup: other Sim is not a duplicate");
        Check(!CancelKeepSeatCore.IsDupStand(true, true, false, false, false), "dup: not a Stand");
        Check(!CancelKeepSeatCore.IsDupStand(true, true, true, true, false), "dup: cancelled Stand does not count");
        Check(!CancelKeepSeatCore.IsDupStand(true, true, true, false, true), "dup: the entry itself does not count");
        Check(CancelKeepSeatCore.kDupScan >= 2, "dup scan covers head and next");
        Console.WriteLine("postureseat selftest: " + (sRun - sFail) + "/" + sRun + " ok");
        return sFail == 0 ? 0 : 1;
    }
}
