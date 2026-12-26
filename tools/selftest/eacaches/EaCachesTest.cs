using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline self-check of EaCachesCore (docs/746).
static class EaCachesTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    static string Join(List<int> l) { return string.Join(",", l.ConvertAll(i => i.ToString()).ToArray()); }

    static void Main()
    {
        // agingscan
        Check(EaCachesCore.AgingDecide(false, true, true, false) == EaCachesCore.kAgeEa, "off: EA's scan");
        Check(EaCachesCore.AgingDecide(true, false, true, false) == EaCachesCore.kAgeEa, "a save lock held: EA's scan");
        Check(EaCachesCore.AgingDecide(true, true, false, false) == EaCachesCore.kAgeVerify, "first lock-free call of a world: EA's scan as the check");
        Check(EaCachesCore.AgingDecide(true, true, true, false) == EaCachesCore.kAgeFalse, "verified world, no lock: false without the scan");
        Check(EaCachesCore.AgingDecide(true, true, true, true) == EaCachesCore.kAgeEa, "stale flag seen: EA's scan for the rest of the world");
        Check(EaCachesCore.AgingDecide(true, true, false, true) == EaCachesCore.kAgeEa, "stale wins over verify");

        // startdup
        List<string> before = new List<string> { "RollForConcert", "ResetScore", "StopScore" };
        List<string> after = new List<string> { "RollForConcert", "ResetScore", "StopScore", "RollForConcert", "ResetScore", "StopScore", "Prepare" };
        List<bool> added = new List<bool> { false, false, false, true, true, true, true };
        Check(Join(EaCachesCore.AddedDuplicates(before, after, added)) == "3,4,5", "a load re-adds three saved alarms; the new one (Prepare) stays");
        Check(EaCachesCore.AddedDuplicates(new List<string>(), new List<string> { "a", "b" }, new List<bool> { true, true }).Count == 0, "new object: nothing older");
        Check(Join(EaCachesCore.AddedDuplicates(new List<string> { "a" }, new List<string> { "a", "a", "a" }, new List<bool> { false, true, true })) == "1",
            "one older copy pairs with one added copy only");
        Check(Join(EaCachesCore.AddedDuplicates(new List<string> { "a", "a" }, new List<string> { "a", "a", "a" }, new List<bool> { false, false, true })) == "2",
            "duplicates already in the save: only the newly added one counts here");
        Check(EaCachesCore.AddedDuplicates(new List<string> { "a" }, new List<string> { "a", "b" }, new List<bool> { false, true }).Count == 0, "other callback: kept");

        // activeactornull
        Check(EaCachesCore.DeathEventNoSelected(true, true, false), "dead Sim of the active household");
        Check(EaCachesCore.DeathEventNoSelected(true, false, true), "dead Sim on the active lot");
        Check(!EaCachesCore.DeathEventNoSelected(true, false, false), "elsewhere: no death event (third term needs a selected Sim)");
        Check(!EaCachesCore.DeathEventNoSelected(false, true, true), "no dead Sim");
        Check(EaCachesCore.FeedNoActive(false), "tank off the active lot: EA's feed branch");
        Check(!EaCachesCore.FeedNoActive(true), "tank on the active lot: EA's body");

        Console.WriteLine(sFails == 0 ? "eacaches selftest: ok" : "eacaches selftest: " + sFails + " failures");
        if (sFails != 0) Environment.Exit(1);
    }
}
