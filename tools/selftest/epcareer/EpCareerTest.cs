using System;
using Ts3Fixes;

// Offline self-check of EpCareerCore (docs/973).
static class EpCareerTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        // showstagerelease: stage decision (on, onHh, heldByActor, otherShowRunning, household)
        Check(EpCareerCore.StageDecide(true, false, true, false, false) == EpCareerCore.kStageRelease, "NPC show cut short, on: released");
        Check(EpCareerCore.StageDecide(false, false, true, false, false) == EpCareerCore.kStageWould, "NPC show cut short, off: counted only");
        Check(EpCareerCore.StageDecide(true, false, true, false, true) == EpCareerCore.kStageHousehold, "household show cut short, hh off: left");
        Check(EpCareerCore.StageDecide(true, true, true, false, true) == EpCareerCore.kStageRelease, "household show cut short, hh on: released");
        Check(EpCareerCore.StageDecide(false, true, true, false, true) == EpCareerCore.kStageRelease, "hh alone covers the household performer");
        Check(EpCareerCore.StageDecide(false, true, true, false, false) == EpCareerCore.kStageWould, "hh alone does not cover an NPC performer");
        Check(EpCareerCore.StageDecide(false, false, true, false, true) == EpCareerCore.kStageWould, "both off, household: counted only");
        for (int i = 0; i < 16; i++)
        {
            bool on = (i & 1) != 0, hh = (i & 2) != 0, other = (i & 4) != 0, house = (i & 8) != 0;
            Check(EpCareerCore.StageDecide(on, hh, false, other, house) == EpCareerCore.kStageNone, "stage already released by EA: nothing (" + i + ")");
            Check(EpCareerCore.StageDecide(on, hh, true, true, house) == EpCareerCore.kStageNone, "a live show holds the stage: nothing (" + i + ")");
        }
        // kill reference (allowed, release, normalEnd, marked, alive)
        Check(EpCareerCore.NormalEnd(false, false) && !EpCareerCore.NormalEnd(true, false) && !EpCareerCore.NormalEnd(false, true) && !EpCareerCore.NormalEnd(true, true), "normal end: only when no performer holds the stage and no other show of this Sim runs (#929)");
        Check(EpCareerCore.KillDecide(true, false, true, true, true) == EpCareerCore.kKillClear, "EA's end ran: used reference cleared");
        Check(EpCareerCore.KillDecide(true, false, true, true, false) == EpCareerCore.kKillClear, "EA's end ran, Sim gone: cleared");
        Check(EpCareerCore.KillDecide(true, true, false, true, true) == EpCareerCore.kKillThenClear, "cut short with a death owed: kill then clear");
        Check(EpCareerCore.KillDecide(true, true, false, true, false) == EpCareerCore.kKillClear, "cut short, marked Sim gone: cleared only");
        Check(EpCareerCore.KillDecide(true, false, false, true, true) == EpCareerCore.kKillNone, "stage left alone: reference left alone");
        Check(EpCareerCore.KillDecide(true, true, false, false, true) == EpCareerCore.kKillNone, "no reference: nothing");
        Check(EpCareerCore.KillDecide(false, false, true, true, true) == EpCareerCore.kKillNone && EpCareerCore.KillDecide(false, false, false, true, true) == EpCareerCore.kKillNone, "not allowed, stage not released: nothing");
        Check(EpCareerCore.KillDecide(false, true, false, true, true) == EpCareerCore.kKillClear, "household marked Sim, stage released: reference cleared, never killed");
        // npcshowautonomy (on, onHh, recorded, hoursSinceStart, flagStillSet, simAlive, autonomyOff, household)
        Check(EpCareerCore.NpcDecide(true, false, false, 99f, true, true, true, false) == EpCareerCore.kNpcWait, "no NPC recorded: nothing");
        Check(EpCareerCore.NpcDecide(true, false, true, -19f, true, true, true, false) == EpCareerCore.kNpcWait, "show not started: wait");
        Check(EpCareerCore.NpcDecide(true, false, true, 2f, true, true, true, false) == EpCareerCore.kNpcWait, "inside the grace: wait");
        Check(EpCareerCore.NpcDecide(true, false, true, 5f, false, true, false, false) == EpCareerCore.kNpcEaReleased, "EA's ForceStartGig ran: record dropped");
        Check(EpCareerCore.NpcDecide(true, false, true, 5f, false, true, true, false) == EpCareerCore.kNpcEaReleased, "flag cleared: never a second release, whatever the count says");
        Check(EpCareerCore.NpcDecide(true, false, true, 5f, true, true, true, false) == EpCareerCore.kNpcRelease, "EA never released, on: released");
        Check(EpCareerCore.NpcDecide(false, false, true, 5f, true, true, true, false) == EpCareerCore.kNpcWould, "EA never released, off: counted only");
        Check(EpCareerCore.NpcDecide(true, false, true, 5f, true, false, true, false) == EpCareerCore.kNpcGone, "Sim gone: dropped");
        Check(EpCareerCore.NpcDecide(true, false, true, 5f, true, true, false, false) == EpCareerCore.kNpcGone, "autonomy already on: dropped");
        Check(EpCareerCore.NpcDecide(true, false, true, 5f, true, true, true, true) == EpCareerCore.kNpcHousehold, "moved into the household, hh off: left");
        Check(EpCareerCore.NpcDecide(true, true, true, 5f, true, true, true, true) == EpCareerCore.kNpcRelease, "moved into the household, hh on: released");
        Check(EpCareerCore.NpcDecide(false, false, true, 5f, true, true, true, true) == EpCareerCore.kNpcWould, "both off, household: counted only");

        if (sFails > 0) { Console.WriteLine("epcareer selftest: " + sFails + " FAIL"); Environment.Exit(1); }
        Console.WriteLine("epcareer selftest: ok");
    }
}
