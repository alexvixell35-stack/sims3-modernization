using System;
using Ts3Fixes;

// Offline checks of ReadWalkCore (readwalk, docs/686 §22).
static class ReadWalkTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        const int W = ReadWalkCore.kWalk;
        Check(ReadWalkCore.Step(false, true, true, 1f) == W, "part known, slot clear: walk");
        Check(ReadWalkCore.Step(true, true, true, 1f) == ReadWalkCore.kKeepChildIn, "child already in bed: the game walks now");
        Check(ReadWalkCore.Step(false, false, true, 1f) == ReadWalkCore.kWaitPart, "part unknown: wait");
        Check(ReadWalkCore.Step(false, true, false, 1f) == ReadWalkCore.kKeepNoSlot, "no sit slot kept");
        Check(ReadWalkCore.Step(false, true, true, 0.48f) == ReadWalkCore.kKeepOnRoute && ReadWalkCore.Step(false, true, true, 0.5f) == W, "the 0.7 m line");
        Check(ReadWalkCore.SegDistSq(0f, 1f, -1f, 0f, 1f, 0f) == 1f, "beside the segment");
        Check(ReadWalkCore.SegDistSq(3f, 0f, -1f, 0f, 1f, 0f) == 4f, "past the end");
        Check(ReadWalkCore.SegDistSq(2f, 2f, 0f, 0f, 0f, 0f) == 8f, "a point segment");
        // readlane (docs/686 §22.8)
        Check(ReadWalkCore.LaneStep(false, true, true, true, true) == ReadWalkCore.kLaneStep, "readlane: parent on a lane end while the child walks to the bed: step off");
        Check(ReadWalkCore.LaneStep(false, true, true, false, true) == ReadWalkCore.kLaneWould, "readlane off: counted only");
        Check(ReadWalkCore.LaneStep(false, true, true, true, false) == ReadWalkCore.kLaneExempt, "household parent without readlanehh: kept");
        Check(ReadWalkCore.LaneStep(false, true, false, true, true) == ReadWalkCore.kLaneClear, "not on a lane end: the game's wait");
        Check(ReadWalkCore.LaneStep(true, true, true, true, true) == ReadWalkCore.kLaneNotYet, "child already in bed: EA walks the parent now");
        Check(ReadWalkCore.LaneStep(false, false, true, true, true) == ReadWalkCore.kLaneNotYet, "child not on its way to a bed yet: later");
        Check(ReadWalkCore.kLaneSpot > ReadWalkCore.kLaneEnd, "a new spot lies farther from lane ends than the on-end test");
        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
