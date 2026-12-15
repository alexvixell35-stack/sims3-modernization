using System;
using Ts3Fixes;

// Offline checks of ResortFix1215Core (mods/ts3fixes/src/ResortFix1215Core.cs, docs/2067). EA's shared-bool loop (on = false) as the mutant.
static class RsrFix1215Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }
    static int W(bool on, bool[] asg, bool[] flag, bool[] can, bool[] gone) { return ResortFix1215Core.WarnIndex(on, asg, flag, can, gone); }
    static bool[] B(params bool[] v) { return v; }

    static int Main()
    {
        // close cleanup: only a false -> true flip made by DoUpdate, only when on
        Check(ResortFix1215Core.NeedsCloseCleanup(true, false, true), "flip runs the setter");
        Check(!ResortFix1215Core.NeedsCloseCleanup(false, false, true), "off: EA's bare write");
        Check(!ResortFix1215Core.NeedsCloseCleanup(true, true, true), "was closed already");
        Check(!ResortFix1215Core.NeedsCloseCleanup(true, false, false), "still open");

        // plain: entry 1 is in its last day, its Sim selectable; entry 0 is fresh (not assigned)
        Check(W(false, B(false, true), B(false, true), B(true, true), B(false, false)) == 1, "EA plain");
        Check(W(true, B(true, true), B(false, true), B(true, true), B(false, false)) == 1, "fix plain");
        // lost warning: the warning entry is followed by an expired one (EA's shared bool is false after the loop)
        Check(W(false, B(true, true), B(true, false), B(true, true), B(false, false)) == -1, "EA loses the warning");
        Check(W(true, B(true, true), B(true, false), B(true, true), B(false, false)) == 0, "fix keeps the warning");
        // spurious: entry 0 warns but its Sim is not selectable; entry 1 is fresh (unassigned) with a selectable Sim
        Check(W(false, B(true, false), B(true, false), B(false, true), B(false, false)) == 1, "EA warns the fresh entry's Sim");
        Check(W(true, B(true, true), B(true, false), B(false, true), B(false, false)) == -1, "fix: no warning");
        // gone SimDescription on the warning path: EA throws, fix skips it and warns the next
        Check(W(false, B(true, true), B(true, true), B(false, true), B(true, false)) == -2, "EA dereferences null");
        Check(W(true, B(true, true), B(true, true), B(false, true), B(true, false)) == 1, "fix skips a gone entry");
        // nothing to do
        Check(W(true, B(true), B(false), B(true), B(false)) == -1 && W(false, B(true), B(false), B(true), B(false)) == -1, "no warning anywhere");
        Check(W(true, new bool[0], new bool[0], new bool[0], new bool[0]) == -1, "empty");
        Console.WriteLine("rsrfix1215: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
