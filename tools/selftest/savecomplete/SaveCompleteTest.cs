using System;
using Ts3Fixes;

static class SaveCompleteTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        const long t = 1000000000L;
        // docs/370 §247: On(clouding, kCloudedSaveComplete, kCloudedNoEmptyLot)
        Check(SaveAllCore.On(true, false, true), "clouding on, save-complete off: a save pages in");
        Check(SaveAllCore.On(true, true, true) && SaveAllCore.On(true, true, false), "save-complete on: pages in as before");
        Check(!SaveAllCore.On(true, false, false), "both switches off: as before the fix");
        Check(!SaveAllCore.On(false, true, true) && !SaveAllCore.On(false, false, true), "clouding off: nothing pages in");
        Check(SaveAllCore.After("recloud: recloud out lot=0x0908001D21C2C960 objects=40 census=0x1 same=1", t, t) == 0, "re-clouded answer");
        Check(SaveAllCore.After("recloud: FAIL drop recloud out lot=0x0908001D21C2C960 objects=40", t, t) == 1, "a failed drop is not re-clouded");
        Check(SaveAllCore.After("recloud: recloud refused lot=0x09 : near the selected Sim", t, t) == 1, "refused stays in");
        Check(SaveAllCore.After("recloud: REFUSED a save is in progress", t, t) == 1, "refused by save stays in");
        Check(SaveAllCore.After("recloud: recloud refused lot=0x09: desim in flight (retry)", t, t + 1000000) == 2, "desim in flight: retry");
        Check(SaveAllCore.After("recloud: recloud refused lot=0x09: desim in flight (retry)", t, t + SaveAllCore.kRetryUs) == 1, "retry ends after 60 s");
        Check(SaveAllCore.After(null, t, t) == 1, "no answer: stays in");
        Check(SaveAllCore.Line(3, 12.34, "56.7", "game:0", 0, 2, 1) == "clouded-savecomplete: lots=3 pagein-ms=12.3 recloud-ms=56.7 save=game:0 left=0 reclouded=2 refused=1", "log line keys");
        string stale = "recloud: recloud refused lot=0x09: walk stale, the lot's objects changed since the walk began (retry)";
        const string late = "recloud: REFUSED frozen lot cancelled (frozen-timeout)";
        long hour = t + 3600000000L;
        Check(SaveAllCore.AfterSliced(stale, 0, t, hour) == 2, "stale walk: retried by count, not by time");
        Check(SaveAllCore.Counted(stale, t, t) && SaveAllCore.AfterSliced(stale, SaveAllCore.kWalkRetries, t, t) == 1, "a stale walk inside 60 s is counted and limited");
        Check(SaveAllCore.AfterSliced(late, SaveAllCore.kWalkRetries - 1, t, hour) == 2, "timed-out walk: retried");
        Check(SaveAllCore.AfterSliced(late, SaveAllCore.kWalkRetries, t, t) == 1, "walk retries have a limit");
        Check(SaveAllCore.AfterSliced("recloud: REFUSED frozen lot cancelled (save)", 0, t, t) == 2, "a freeze a save ended: retried");
        Check(SaveAllCore.AfterSliced("recloud: REFUSED frozen lot cancelled (household)", 0, t, t) == 1, "household arrived: stays in");
        Check(SaveAllCore.AfterSliced("recloud: recloud out lot=0x09 objects=1", 0, t, t) == 0, "sliced: re-clouded answer");
        Check(SaveAllCore.After(late, t, t) == 1, "switch off: a timed-out walk stays in as before");
        // a stale walk, then a retry reason past 60 s: still retried (new window), and it clouds
        const string desim = "recloud: recloud refused lot=0x09: desim in flight (retry)";
        Check(SaveAllCore.AfterSliced(stale, 0, t, t + 25000000) == 2 && SaveAllCore.AfterSliced(desim, 1, t, hour) == 2, "retry reason past 60 s after a stale walk: retried");
        Check(SaveAllCore.Counted(desim, t, hour) && !SaveAllCore.Counted(desim, t, t + 1000000), "a retry reason is counted only past 60 s");
        Check(SaveAllCore.AfterSliced(desim, SaveAllCore.kWalkRetries, t, hour) == 1, "retry reasons past 60 s have a limit");
        Check(!SaveAllCore.Counted(null, t, hour) && SaveAllCore.AfterSliced("recloud: recloud out lot=0x09 objects=1", 1, hour, hour) == 0, "the retried lot clouds");
        Check(SaveAllCore.BatchLots(new System.Collections.Generic.List<ulong> { 1, 2 }, true) == 3 && SaveAllCore.BatchLots(new System.Collections.Generic.List<ulong> { 1, 2 }, false) == 2, "carried lots= counts the queued and the running lot");
        var kept = SaveAllCore.Carry(new System.Collections.Generic.List<ulong> { 1, 2 }, new System.Collections.Generic.List<ulong> { 2, 3 });
        Check(string.Join(",", kept.ConvertAll(x => x.ToString()).ToArray()) == "1,2,3", "second save keeps the queued lots, none twice");
        Console.WriteLine(sFails == 0 ? "savecomplete selftest: PASS" : "savecomplete selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
