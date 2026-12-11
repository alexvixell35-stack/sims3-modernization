// Usage: node tools/selftest/smooth2/run.ts  (compiles this with mods/ts3fixes/src/SmoothCore.cs)
// Offline self-check of SmoothCore.cs (docs/910): taxiwarm top-up counts, servicewarm budget, shorememo freshness.
using System;
using Ts3Fixes;

static class Smooth2Test
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

    static int Main()
    {
        Check(SmoothCore.TaxiTake(0, 3) == 3, "empty pool: take 3");
        Check(SmoothCore.TaxiTake(1, 3) == 3, "one free: take 3 (one reused, two built)");
        Check(SmoothCore.TaxiTake(3, 3) == 0, "enough free: nothing");
        Check(SmoothCore.TaxiTake(5, 3) == 0, "more free than wanted: nothing");
        Check(SmoothCore.TaxiTake(0, 0) == 0 && SmoothCore.TaxiTake(0, -2) == 0, "count 0 or below: off");
        Check(SmoothCore.TaxiTake(0, 50) == 8, "count capped at 8");
        Check(SmoothCore.TaxiBuilt(3, 1) == 2 && SmoothCore.TaxiBuilt(1, 3) == 0 && SmoothCore.TaxiBuilt(0, 0) == 0, "built = made - free, never below 0");
        Check(SmoothCore.ServiceWant(0, 1, 10) == 1, "empty pool of 1: one build");
        Check(SmoothCore.ServiceWant(1, 1, 10) == 0, "full pool: none");
        Check(SmoothCore.ServiceWant(2, 1, 10) == 0, "over tuning: none (EA removes, we never add)");
        Check(SmoothCore.ServiceWant(0, 5, 2) == 2, "budget caps");
        Check(SmoothCore.ServiceWant(0, 5, 0) == 0 && SmoothCore.ServiceWant(-1, 5, 3) == 0, "no budget or bad pool: none");
        Check(SmoothCore.ShoreFresh(100, 40, 60), "age 60 of ttl 60: fresh");
        Check(!SmoothCore.ShoreFresh(101, 40, 60), "age 61: stale");
        Check(!SmoothCore.ShoreFresh(10, 40, 60), "clock went back (new world): stale");
        Check(!SmoothCore.ShoreFresh(41, 40, 0) && SmoothCore.ShoreFresh(40, 40, 0), "ttl 0: only the same tick");
        Console.WriteLine(sFails == 0 ? "smooth2 selftest: ok" : "smooth2 selftest: " + sFails + " failed");
        return sFails == 0 ? 0 : 1;
    }
}
