using System;
using Ts3Fixes;

// Offline self-check of CakeCarrierCore (docs/2091).
static class CakeCarrierTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        // Decide(on, babyOrToddler, eaPickCarries, humanFound)
        Check(CakeCarrierCore.Decide(true, true, false, true) == CakeCarrierCore.kHuman, "pet picked, human on the lot, on: human carries");
        Check(CakeCarrierCore.Decide(false, true, false, true) == CakeCarrierCore.kWould, "pet picked, off: would (EA's code)");
        Check(CakeCarrierCore.Decide(true, true, true, true) == CakeCarrierCore.kEa, "EA picked a human: EA's code");
        Check(CakeCarrierCore.Decide(true, false, false, true) == CakeCarrierCore.kEa, "child or older blows the candles itself: EA's code");
        Check(CakeCarrierCore.Decide(true, true, false, false) == CakeCarrierCore.kNoHuman, "no human who can carry: EA's code, counted");
        Check(CakeCarrierCore.CanCarry(true, true), "human teen or above carries");
        Check(!CakeCarrierCore.CanCarry(false, true), "adult pet does not carry");
        Check(!CakeCarrierCore.CanCarry(true, false), "human child does not carry");
        Console.WriteLine(sFails == 0 ? "cakecarrier selftest: ok" : "cakecarrier selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
