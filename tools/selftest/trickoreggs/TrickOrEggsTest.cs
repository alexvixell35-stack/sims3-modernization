using System;
using Ts3Fixes;

// Offline self-check of TrickOrEggsCore (docs/2585).
static class TrickOrEggsTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    const uint kChild = 0x2, kTeen = 0x4, kAdult = 0x10;  // stand-ins for CASAGSAvailabilityFlags bits

    static void Main()
    {
        // the shipped egg throw tuning allows teens only ("T")
        Check(!TrickOrEggsCore.AgeAllowed(kChild, kTeen), "child refused by a teen-only tuning");
        Check(TrickOrEggsCore.AgeAllowed(kTeen, kTeen), "teen allowed");
        Check(TrickOrEggsCore.AgeAllowed(kChild, kChild | kTeen | kAdult), "child allowed by C,T,Y,A,E");
        Check(TrickOrEggsCore.SkipEggRoll(true, true, true, false), "child vandal: egg roll skipped");
        Check(!TrickOrEggsCore.SkipEggRoll(true, true, true, true), "teen vandal: EA's roll");
        Check(!TrickOrEggsCore.SkipEggRoll(false, true, true, false), "off: EA");
        Check(!TrickOrEggsCore.SkipEggRoll(true, false, true, false), "no vandal: EA");
        Check(!TrickOrEggsCore.SkipEggRoll(true, true, false, false), "no tuning found: EA");
        Console.WriteLine(sFails == 0 ? "trickoreggs selftest: ok" : "trickoreggs selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
