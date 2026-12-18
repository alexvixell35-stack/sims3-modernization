using System;
using Ts3Fixes;

// Offline self-check of ReviveMarryCore (docs/2090).
static class ReviveMarryTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        // Decide(on, human, marryable, dead, tiedGenie)
        Check(ReviveMarryCore.Decide(true, true, false, false, false) == ReviveMarryCore.kRestore, "revived human, on: Marryable restored");
        Check(ReviveMarryCore.Decide(false, true, false, false, false) == ReviveMarryCore.kWould, "revived human, off: would (EA's code only)");
        Check(ReviveMarryCore.Decide(true, false, false, false, false) == ReviveMarryCore.kNone, "pet: nothing");
        Check(ReviveMarryCore.Decide(true, true, true, false, false) == ReviveMarryCore.kNone, "already marryable: nothing");
        Check(ReviveMarryCore.Decide(true, true, false, true, false) == ReviveMarryCore.kNone, "still dead (GhostToSim did not finish): nothing");
        Check(ReviveMarryCore.Decide(true, true, false, false, true) == ReviveMarryCore.kNone, "lamp-bound genie: EA keeps it unmarryable");
        Check(ReviveMarryCore.Decide(false, false, false, false, false) == ReviveMarryCore.kNone, "pet, off: nothing counted");
        Console.WriteLine(sFails == 0 ? "revivemarry selftest: ok" : "revivemarry selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
