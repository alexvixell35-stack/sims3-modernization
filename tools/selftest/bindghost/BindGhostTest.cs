using System;
using Ts3Fixes;

// Offline self-check of BindGhostCore (docs/5800).
static class BindGhostTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        const int Keep = BindGhostCore.kBgKeep, Would = BindGhostCore.kBgWould, Fix = BindGhostCore.kBgFix;
        // BgAlarmRule(on, bound, handleValid, inGlobal)
        Check(BindGhostCore.BgAlarmRule(true, true, true, true) == Fix, "bound ghost keeps its return alarm: removed");
        Check(BindGhostCore.BgAlarmRule(false, true, true, true) == Would, "same, off: would");
        Check(BindGhostCore.BgAlarmRule(true, false, true, true) == Keep, "bind refused: the NPC ghost keeps its alarm");
        Check(BindGhostCore.BgAlarmRule(true, true, false, false) == Keep, "no handle");
        Check(BindGhostCore.BgAlarmRule(true, true, true, false) == Keep, "the urn's own (lot) spawn alarm: left to EA");
        // BgPlayableRule(on, canBecomePlayable)
        Check(BindGhostCore.BgPlayableRule(true, true) == Keep, "playable urn stays listed");
        Check(BindGhostCore.BgPlayableRule(true, false) == Fix, "unplayable urn: left out");
        Check(BindGhostCore.BgPlayableRule(false, false) == Would, "unplayable urn, off: would");
        // BgCapRule(on, isHumanOrNone, speciesFits, humanFits)
        Check(BindGhostCore.BgCapRule(true, true, false, true) == Keep, "human: EA's own test");
        Check(BindGhostCore.BgCapRule(true, false, true, true) == Keep, "pet with room: bound");
        Check(BindGhostCore.BgCapRule(true, false, false, true) == Fix, "pet cap full, human test open: refused");
        Check(BindGhostCore.BgCapRule(false, false, false, true) == Would, "same, off: would");
        Check(BindGhostCore.BgCapRule(true, false, false, false) == Keep, "EA refuses anyway: not counted");
        Console.WriteLine(sFails == 0 ? "bindghost selftest: ok" : "bindghost selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
