using System;
using Ts3Fixes;

// Offline self-check of ReadyOwnGuardCore (docs/2237): op 3 "busy" with op 0 "idle" is the fall-through shape, every other
// pair is a ts3native that has op 3; the session gives up on op 3 only after kMissMax such answers.
static class ReadyOwnGuardTest
{
    static int sFails, sChecks;
    static void Check(bool ok, string what) { sChecks++; if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        Check(ReadyOwnGuardCore.Contradicts(true, false), "op 3 busy, op 0 idle: fall-through");
        Check(!ReadyOwnGuardCore.Contradicts(true, true), "both busy: a job runs (op 3 native)");
        Check(!ReadyOwnGuardCore.Contradicts(false, true), "own job done, another runs: op 3 native");
        Check(!ReadyOwnGuardCore.Contradicts(false, false), "both idle");
        Check(!ReadyOwnGuardCore.GiveUp(ReadyOwnGuardCore.kMissMax - 1), "under the limit: keep op 3");
        Check(ReadyOwnGuardCore.GiveUp(ReadyOwnGuardCore.kMissMax), "at the limit: op 0 for the session");
        Check(ReadyOwnGuardCore.kMissMax >= 2, "one race between the asks never gives up");
        // the 12-19 shape: 1000 polls, op 3 always busy, op 0 always idle -> gives up on poll kMissMax
        int miss = 0, at = -1;
        for (int i = 0; i < 1000 && at < 0; i++) if (ReadyOwnGuardCore.GiveUp(miss = ReadyOwnGuardCore.Misses(miss, true, false))) at = i;
        Check(at == ReadyOwnGuardCore.kMissMax - 1, "12-19 shape: op 0 from poll " + at);
        // op 3 "idle" = a native that has op 3: it is never given up, not even after many races in a row
        int known = ReadyOwnGuardCore.Misses(2, false, false);
        Check(known == ReadyOwnGuardCore.kKnown && ReadyOwnGuardCore.Misses(2, false, true) == known, "op 3 idle: this native has it");
        for (int i = 0; i < 100; i++) known = ReadyOwnGuardCore.Misses(known, true, false);
        Check(!ReadyOwnGuardCore.GiveUp(known), "op 3 native: 100 races in a row never give up");
        Check(ReadyOwnGuardCore.Misses(2, true, true) == 2, "both busy keeps the count");
        Check(ReadyOwnGuardCore.Misses(2, true, false) == 3, "a contradiction adds one");
        miss = 0; bool gave = false;
        for (int w = 0; w < 10000 && !gave; w++)  // op 3 native: one race per wait, then the wait ends on op 3 idle
        {
            int m = ReadyOwnGuardCore.Misses(miss, true, false); gave = ReadyOwnGuardCore.GiveUp(m); miss = ReadyOwnGuardCore.Misses(m, false, false);
        }
        Check(!gave, "op 3 native: 10000 waits with one race each never give up");
        miss = 0; at = -1;
        for (int w = 0; w < 100 && at < 0; w++)  // no op 3 native: op 3 always busy, op 0 idle at the end of each wait
        {
            miss = ReadyOwnGuardCore.Misses(ReadyOwnGuardCore.Misses(miss, true, true), true, false);
            if (ReadyOwnGuardCore.GiveUp(miss)) at = w;
        }
        Check(at == ReadyOwnGuardCore.kMissMax - 1, "no op 3 native: op 0 after wait " + at);
        Console.WriteLine((sFails == 0 ? "OK" : "FAILED") + " readyownguard: " + sChecks + " checks, " + sFails + " failed");
        return sFails == 0 ? 0 : 1;
    }
}
