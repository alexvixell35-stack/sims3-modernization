using System;
using Ts3Fixes;

// Offline self-check of HouseboatHelmEndCore (docs/711 §7).
static class HouseboatHelmEndTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

    static void Main()
    {
        const int End = HouseboatHelmEndCore.kEnd, Wait = HouseboatHelmEndCore.kWait;
        double lim = HouseboatHelmEndCore.LimitMinutes(60f);
        Check(lim == 60.0, "limit 60");
        Check(HouseboatHelmEndCore.LimitMinutes(0f) == 60.0, "limit falls back to 60 when tuned 0");
        bool boat = HouseboatHelmEndCore.BoatOk(true, false, true, false, false, false);
        Check(boat, "a boat at sea with a gangway, no autopilot, no other driver is ok");

        // the logged case: unseen NPC, Helm+ReturnToPort still 3.2 sim-h (s2801/s2802) -> ends at the limit
        Check(HouseboatHelmEndCore.Decide(true, 3.2 * 60, lim, false, true, boat, false) == End, "logged stall ends");
        Check(HouseboatHelmEndCore.Decide(true, 60, lim, false, true, boat, false) == End, "ends at the limit");
        Check(HouseboatHelmEndCore.Decide(true, 59.9, lim, false, true, boat, false) == Wait, "waits below the limit");

        // controls: each one keeps EA's behaviour
        Check(HouseboatHelmEndCore.Decide(false, 300, lim, false, true, boat, false) == HouseboatHelmEndCore.kSkipNotHelm, "other interactions untouched");
        Check(HouseboatHelmEndCore.Decide(true, 300, lim, true, true, boat, false) == HouseboatHelmEndCore.kSkipPlayer, "player's Sim never");
        Check(HouseboatHelmEndCore.Decide(true, 300, lim, false, false, boat, false) == HouseboatHelmEndCore.kSkipSeen, "seen NPC kept");
        Check(HouseboatHelmEndCore.Decide(true, 300, lim, false, true, boat, true) == HouseboatHelmEndCore.kSkipPlayerAboard, "player's Sim aboard: kept");
        Check(HouseboatHelmEndCore.Decide(true, 300, lim, false, true, false, false) == HouseboatHelmEndCore.kSkipBoat, "bad boat kept");
        Check(!HouseboatHelmEndCore.BoatOk(false, false, true, false, false, false), "no boat");
        Check(!HouseboatHelmEndCore.BoatOk(true, true, true, false, false, false), "docked boat");
        Check(!HouseboatHelmEndCore.BoatOk(true, false, false, false, false, false), "no port gangway");
        Check(!HouseboatHelmEndCore.BoatOk(true, false, true, true, false, false), "broken helm");
        Check(!HouseboatHelmEndCore.BoatOk(true, false, true, false, true, false), "already on autopilot");
        Check(!HouseboatHelmEndCore.BoatOk(true, false, true, false, false, true), "another driver");

        Console.WriteLine(sFails == 0 ? "houseboathelmend selftest: ok" : "houseboathelmend selftest: " + sFails + " FAIL");
        if (sFails != 0) Environment.Exit(1);
    }
}
