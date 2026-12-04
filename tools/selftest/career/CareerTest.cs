using System;
using Ts3Fixes;

// Offline self-check of the docs/962 and docs/963 rules (CarpoolMissCore.Rider, SureShotKeepCore.After).
static class CareerTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    // Rider(on, rideOk, pickUp, selectable, exitReasons, seated, prom, hasJob, dayOff, allowedNow, workQueued)
    static int R(bool on, bool rideOk, bool pickUp, bool sel, int exit, bool seated, bool prom, bool job, bool dayOff, bool allowed, bool queued)
    { return CarpoolMissCore.Rider(on, rideOk, pickUp, sel, exit, seated, prom, job, dayOff, allowed, queued); }

    static void Main()
    {
        const int rf = CarpoolMissCore.kRouteFailed;
        // the bug: a household Sim's ride from home failed on the route; EA queues nothing else
        Check(R(true, false, true, true, rf, false, false, true, false, true, false) == CarpoolMissCore.kPush, "route to the car failed: work pushed");
        Check(R(true, false, true, true, 0, false, false, true, false, true, false) == CarpoolMissCore.kPush, "seat refused with no exit reason: work pushed");
        Check(R(false, false, true, true, rf, false, false, true, false, true, false) == CarpoolMissCore.kWould, "switch off: counted, nothing done");
        Check(R(true, false, true, true, rf, false, false, true, false, false, false) == CarpoolMissCore.kAlarm, "too early for the work test: EA's go-to-work alarm");
        // rides that worked or are not a ride to work: untouched whatever the other inputs are
        for (int m = 0; m < 64; m++)
        {
            bool a = (m & 1) != 0, b = (m & 2) != 0, c = (m & 4) != 0, d = (m & 8) != 0, e = (m & 16) != 0, f = (m & 32) != 0;
            Check(R(true, true, a, b, rf, c, d, e, f, true, false) == CarpoolMissCore.kNone, "the Sim got in: nothing (" + m + ")");
            Check(R(true, false, false, a, rf, b, c, d, e, f, false) == CarpoolMissCore.kNone, "take-home ride: nothing (" + m + ")");
            Check(R(true, false, true, false, rf, a, b, c, d, e, f) == CarpoolMissCore.kNone, "not selectable: nothing (" + m + ")");
            Check(R(true, false, true, true, rf, true, a, b, c, d, e) == CarpoolMissCore.kNone, "seated in a vehicle: nothing (" + m + ")");
            int r = R(a, false, true, true, rf, false, b, c, d, e, f);
            if (b || !c || d || f) Check(r == CarpoolMissCore.kNotWork, "prom / no job / day off / already queued: left alone (" + m + ")");
        }
        // a chosen exit is never overridden: the player's cancel, a more urgent interaction, a script, a suspension
        int[] chosen = { 0x20, 0x10, 0x100, 0x200, 0x1000, 0x80000 };
        foreach (int bit in chosen)
        {
            Check(R(true, false, true, true, bit, false, false, true, false, true, false) == CarpoolMissCore.kChosenExit, "chosen exit 0x" + bit.ToString("X") + ": left alone");
            Check(R(true, false, true, true, bit | rf, false, false, true, false, true, false) == CarpoolMissCore.kChosenExit, "chosen exit with a route failure: left alone");
            Check((CarpoolMissCore.kChosen & bit) != 0, "bit in the mask");
        }
        // plain failures are not "chosen": RouteFailed, FailedToStart, ObjectInUse, TimedOut, Finished, StageComplete
        int[] plain = { 0x4, 0x2, 0x80, 0x1, 0x40, 0x2000 };
        foreach (int bit in plain) Check((CarpoolMissCore.kChosen & bit) == 0, "plain exit 0x" + bit.ToString("X") + " is not chosen");

        // sureshotkeep: restore only what the cancel nulled, only when the career has one
        Check(SureShotKeepCore.After(true, true, true, true) == SureShotKeepCore.kRestore, "nulled reference restored");
        Check(SureShotKeepCore.After(false, true, true, true) == SureShotKeepCore.kWould, "switch off: counted");
        for (int m = 0; m < 2; m++)
        {
            bool on = m != 0;
            Check(SureShotKeepCore.After(on, true, false, true) == SureShotKeepCore.kNone, "reference still set: nothing");
            Check(SureShotKeepCore.After(on, true, true, false) == SureShotKeepCore.kNone, "career without a sure-shot event: nothing");
            Check(SureShotKeepCore.After(on, false, true, true) == SureShotKeepCore.kNone, "no career: nothing");
        }
        Console.WriteLine(sFails == 0 ? "career selftest: ok" : "career selftest: " + sFails + " FAILED");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
