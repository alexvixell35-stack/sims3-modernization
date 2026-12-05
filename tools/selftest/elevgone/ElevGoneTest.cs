using System;
using Ts3Fixes;

// Offline self-check of ElevGoneCore (docs/996).
static class ElevGoneTest
{
    static int sFails, sChecks;
    static void Check(bool ok, string what) { sChecks++; if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

    static void Main()
    {
        // Stale(holderKnown, holderIsAsker, objectValid, inCar, routeThroughColumn, elevatorInteraction)
        Check(ElevGoneCore.Stale(true, false, false, false, false, false), "destroyed holder: stale");
        Check(ElevGoneCore.Stale(true, false, false, true, true, true), "destroyed holder: stale whatever its last state said");
        Check(ElevGoneCore.Stale(true, false, true, false, false, false), "live holder, not riding, no route here, no elevator action: stale");
        Check(!ElevGoneCore.Stale(true, false, true, true, false, false), "rider registered in a car: kept");
        Check(!ElevGoneCore.Stale(true, false, true, false, true, false), "route through the column: kept");
        Check(!ElevGoneCore.Stale(true, false, true, false, false, true), "WooHoo / go to floor: kept");
        Check(!ElevGoneCore.Stale(false, false, false, false, false, false), "unreadable holder: kept");
        int askerStale = 0;
        for (int m = 0; m < 16; m++)
            if (ElevGoneCore.Stale(true, true, (m & 1) != 0, (m & 2) != 0, (m & 4) != 0, (m & 8) != 0)) askerStale++;
        Check(askerStale == 0, "the asking Sim's own state is never stale");

        // Confirmed(objectValid, firstSeenMin, lastSeenMin, nowMin)
        Check(ElevGoneCore.Confirmed(false, -1, -1, 100), "destroyed: no second look");
        Check(!ElevGoneCore.Confirmed(true, -1, -1, 100), "live, first look: not yet");
        Check(!ElevGoneCore.Confirmed(true, 100, 100, 100.25f), "live, a quarter minute later: not yet");
        Check(ElevGoneCore.Confirmed(true, 100, 100.25f, 100.5f), "live, half a minute after the first look: confirmed");
        Check(!ElevGoneCore.Confirmed(true, 100, 100, 103), "live, looks more than 2 minutes apart: not confirmed");
        Check(!ElevGoneCore.Confirmed(true, 100, 100, 99), "clock went back (load): not confirmed");
        Check(ElevGoneCore.Restart(-1, -1, 5) && ElevGoneCore.Restart(100, 100, 103) && ElevGoneCore.Restart(100, 100, 99) && !ElevGoneCore.Restart(100, 100.25f, 100.5f), "watch restarts");

        // Decide(confirmed, pending, fixOn, inScope)
        Check(ElevGoneCore.Decide(0, 0, true, true) == ElevGoneCore.kKeep, "nothing left over: keep");
        Check(ElevGoneCore.Decide(0, 2, true, true) == ElevGoneCore.kPending, "only first looks: pending");
        Check(ElevGoneCore.Decide(1, 0, false, true) == ElevGoneCore.kWould && ElevGoneCore.Decide(1, 0, false, false) == ElevGoneCore.kWould, "off: would");
        Check(ElevGoneCore.Decide(1, 0, true, false) == ElevGoneCore.kExempt, "household asker without elevgonehh: exempt");
        Check(ElevGoneCore.Decide(1, 3, true, true) == ElevGoneCore.kFree, "on, in scope: free");
        int freed = 0;
        for (int n = 0; n < 3; n++) for (int m = 0; m < 4; m++)
            if (ElevGoneCore.Decide(n, 1, (m & 1) != 0, (m & 2) != 0) == ElevGoneCore.kFree && !(n > 0 && m == 3)) freed++;
        Check(freed == 0, "free only with confirmed state, the switch on and the asker in scope");

        // KeepReasons / Restore (ExitReason bits: TimedOut 1, UserCanceled 0x20, ObjectInUse 0x80, CanceledByScript 0x200, MidRoutePushRequested 0x100000)
        const int line = 0x1 | 0x80 | 0x100000;
        Check(ElevGoneCore.KeepReasons(0x1 | 0x80, line) == 0, "only the line's own reasons: nothing to keep");
        Check(ElevGoneCore.KeepReasons(0x1 | 0x80 | 0x20, line) == 0x20, "the player's cancel is kept");
        Check(ElevGoneCore.KeepReasons(0x1 | 0x200 | 0x100000, line) == 0x200, "a script cancel is kept, the mid-route push is the caller's");
        Check(ElevGoneCore.Restore(true, true, 0x20, true, 0), "same Sim, same tick, on, in scope: put back");
        Check(!ElevGoneCore.Restore(false, true, 0x20, true, 0) && !ElevGoneCore.Restore(true, false, 0x20, true, 0), "off or out of scope: not put back");
        Check(!ElevGoneCore.Restore(true, true, 0x20, false, 0) && !ElevGoneCore.Restore(true, true, 0x20, true, 1) && !ElevGoneCore.Restore(true, true, 0, true, 0), "another Sim, a later tick or nothing kept: not put back");

        Console.WriteLine(sFails == 0 ? "elevgone selftest: ok (" + sChecks + " checks)" : "elevgone selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
