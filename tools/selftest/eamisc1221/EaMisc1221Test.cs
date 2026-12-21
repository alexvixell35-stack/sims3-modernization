using System;
using Ts3Fixes;

// Offline checks of EaMisc1221Core (mods/ts3fixes/src/EaMisc1221Core.cs, docs/2368).
static class EaMisc1221Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        Check(EaMisc1221Core.WardrobeShow(true, false, true) == 1, "abandoned inside the wardrobe: shown");
        Check(EaMisc1221Core.WardrobeShow(false, false, true) == 2, "off: would show");
        Check(EaMisc1221Core.WardrobeShow(true, true, false) == 0, "full woohoo: EA");
        Check(EaMisc1221Core.WardrobeShow(true, false, false) == 0, "early return before entering: EA");
        Check(EaMisc1221Core.WardrobeShow(true, true, true) == 0, "returned true: EA");
        Check(EaMisc1221Core.RefuseBot(true, true, true), "plumbot roommate: refused");
        Check(!EaMisc1221Core.RefuseBot(true, true, false), "human roommate: EA");
        Check(!EaMisc1221Core.RefuseBot(true, false, true), "EA already says no: unchanged");
        Check(!EaMisc1221Core.RefuseBot(false, true, true), "off: EA");
        Check(EaMisc1221Core.StipendFuture(true, true, false) == 1, "future world, career not there: skipped");
        Check(EaMisc1221Core.StipendFuture(false, true, false) == 2, "off: would skip");
        Check(EaMisc1221Core.StipendFuture(true, true, true) == 0, "career available in the future: EA");
        Check(EaMisc1221Core.StipendFuture(true, false, false) == 0, "home world: EA");
        Console.WriteLine("eamisc1221: " + (sRun - sFail) + "/" + sRun + " checks pass");
        return sFail == 0 ? 0 : 1;
    }
}
