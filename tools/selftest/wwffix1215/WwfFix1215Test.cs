using System;
using Ts3Fixes;

// Offline checks of WerewolfFix1215Core (mods/ts3fixes/src/WerewolfFix1215Core.cs, docs/2068). EA's occult-only test (on = false) as the mutant.
static class WwfFix1215Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        // ShouldAdd (args: on, EA's answer, CanBecomeWerewolf)
        Check(WerewolfFix1215Core.ShouldAdd(true, true, true), "ordinary Sim: buff added");
        Check(!WerewolfFix1215Core.ShouldAdd(true, true, false), "ghost / pregnant: buff refused");
        Check(WerewolfFix1215Core.ShouldAdd(false, true, false), "off: EA adds it");
        Check(!WerewolfFix1215Core.ShouldAdd(true, false, true) && !WerewolfFix1215Core.ShouldAdd(false, false, true), "EA's refusal stays");
        // OnRemoval (args: on, no occult yet, CanBecomeWerewolf)
        Check(WerewolfFix1215Core.TurnsIntoWerewolf(true, true, true), "ordinary Sim turns");
        Check(!WerewolfFix1215Core.TurnsIntoWerewolf(true, true, false), "pregnant since the bite: no turn");
        Check(WerewolfFix1215Core.TurnsIntoWerewolf(false, true, false), "off: EA turns her");
        Check(!WerewolfFix1215Core.TurnsIntoWerewolf(true, false, true) && !WerewolfFix1215Core.TurnsIntoWerewolf(false, false, true), "already occult: no turn");
        Console.WriteLine("wwffix1215: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
