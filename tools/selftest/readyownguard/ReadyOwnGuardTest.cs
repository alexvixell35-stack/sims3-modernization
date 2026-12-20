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
        for (int i = 0; i < 1000 && at < 0; i++) if (ReadyOwnGuardCore.Contradicts(true, false) && ReadyOwnGuardCore.GiveUp(++miss)) at = i;
        Check(at == ReadyOwnGuardCore.kMissMax - 1, "12-19 shape: op 0 from poll " + at);
        Console.WriteLine((sFails == 0 ? "OK" : "FAILED") + " readyownguard: " + sChecks + " checks, " + sFails + " failed");
        return sFails == 0 ? 0 : 1;
    }
}
