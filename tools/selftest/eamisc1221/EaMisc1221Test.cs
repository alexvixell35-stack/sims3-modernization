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
        Check(EaMisc1221Core.Redraw(true, true, false) == 1, "a roommate EA's kill rule leaves out: drawn again");
        Check(EaMisc1221Core.Redraw(true, true, true) == 0, "an allowed roommate: EA's draw");
        Check(EaMisc1221Core.Redraw(true, false, false) == 0, "nobody drawn: unchanged");
        Check(EaMisc1221Core.Redraw(false, true, false) == 2, "off: EA's draw, counted");
        Check(EaMisc1221Core.StipendFuture(true, true, false) == 1, "future world, career not there: skipped");
        Check(EaMisc1221Core.StipendFuture(false, true, false) == 2, "off: would skip");
        Check(EaMisc1221Core.StipendFuture(true, true, true) == 0, "career available in the future: EA");
        Check(EaMisc1221Core.StipendFuture(true, false, false) == 0, "home world: EA");
        Console.WriteLine("eamisc1221: " + (sRun - sFail) + "/" + sRun + " checks pass");
        return sFail == 0 ? 0 : 1;
    }
}
