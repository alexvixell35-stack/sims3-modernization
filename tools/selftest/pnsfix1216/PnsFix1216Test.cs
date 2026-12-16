using System;
using Ts3Fixes;

// Offline checks of PerformerFix1216Core (mods/ts3fixes/src/PerformerFix1216Core.cs, docs/2073). EA's unconditional bill (off) as the mutant.
static class PnsFix1216Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        Check(PerformerFix1216Core.Applies(true, true, true), "both on, active household lot: applies");
        Check(PerformerFix1216Core.Applies(true, true, false), "both on, other lot: applies");
        Check(!PerformerFix1216Core.Applies(false, false, true), "both off: EA's bill");
        Check(!PerformerFix1216Core.Applies(true, false, true), "hh twin off, active household lot: EA's bill");
        Check(PerformerFix1216Core.Applies(true, false, false), "hh twin off, other lot: base switch applies");
        Check(PerformerFix1216Core.Applies(false, true, true), "base off, hh twin on, active household lot: applies");
        Check(!PerformerFix1216Core.Applies(false, true, false), "base off, other lot: EA's notice");
        Console.WriteLine("pnsfix1216: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
