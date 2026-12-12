using System;
using Ts3Fixes;

// Offline checks of NearPortalClipCore (nearportalclip, docs/2012).
static class NearPortalClipTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int P(bool on, bool walkerHh, bool hhOn, bool walkerOk, bool near, int sims, int oos, int minor, int other, bool atDest)
    {
        return NearPortalClipCore.Pass(on, walkerHh, hhOn, walkerOk, near, sims, oos, minor, other, atDest);
    }

    static int Main()
    {
        const int G = NearPortalClipCore.kGo;
        // the fix
        Check(P(true, false, false, true, true, 1, 0, 0, 0, false) == G, "NPC, one Sim in the way near a portal passes");
        Check(P(true, false, false, true, true, 3, 0, 2, 0, false) == G, "NPC, Sims and minor objects near a portal pass");
        Check(P(true, false, false, true, true, 0, 0, 1, 0, false) == G, "NPC, a minor object only near a portal passes");
        Check(P(true, true, true, true, true, 1, 0, 0, 0, false) == G, "household walker with nearportalcliphh passes");
        // controls
        Check(P(true, false, false, true, false, 1, 0, 0, 0, false) == NearPortalClipCore.kKeptFar, "away from a portal: the grace of the other fixes");
        Check(P(true, false, false, true, true, 1, 0, 0, 1, false) == NearPortalClipCore.kKeptObject, "an object that is not minor keeps EA's wait");
        Check(P(true, false, false, true, true, 0, 0, 0, 2, false) == NearPortalClipCore.kNone, "objects only that are not minor: not a case");
        Check(P(true, false, false, true, true, 0, 0, 0, 0, false) == NearPortalClipCore.kNone, "nothing in the way: not a case");
        Check(P(true, false, false, true, true, 1, 0, 0, 0, true) == NearPortalClipCore.kKeptDest, "a Sim at the route's end: never end on a Sim");
        Check(P(true, true, false, true, true, 1, 0, 0, 0, false) == NearPortalClipCore.kExempt, "household walker without hh");
        Check(P(true, false, false, true, true, 2, 1, 0, 0, false) == NearPortalClipCore.kKeptScope, "a household Sim walked through needs hh");
        Check(P(true, false, false, false, true, 1, 0, 0, 0, false) == NearPortalClipCore.kKeptWalker, "toddler or pet walker stays EA's");
        Check(P(false, false, true, true, true, 1, 0, 0, 0, false) == NearPortalClipCore.kWould, "off now: would");
        Check(P(false, true, true, true, true, 1, 0, 0, 0, true) == NearPortalClipCore.kKeptDest, "off now, at the end: kept before would");
        Check(P(true, true, true, false, false, 1, 0, 0, 0, false) == NearPortalClipCore.kKeptWalker, "walker test before the zone");
        // minor objects
        Check(NearPortalClipCore.Minor(0.6f, 1.0f, 0.6f, false, false, false), "a chair is minor");
        Check(NearPortalClipCore.Minor(1.05f, 1.3f, 1.05f, false, false, false), "edges are minor");
        Check(!NearPortalClipCore.Minor(1.06f, 0.5f, 0.5f, false, false, false), "too wide (x)");
        Check(!NearPortalClipCore.Minor(0.5f, 0.5f, 1.06f, false, false, false), "too wide (z)");
        Check(!NearPortalClipCore.Minor(0.5f, 1.31f, 0.5f, false, false, false), "too high");
        Check(!NearPortalClipCore.Minor(0.5f, 0.5f, 0.5f, true, false, false), "a portal is never minor");
        Check(!NearPortalClipCore.Minor(0.5f, 0.5f, 0.5f, false, true, false), "a crib is never minor");
        Check(!NearPortalClipCore.Minor(0.5f, 0.5f, 0.5f, false, false, true), "a Sim is not an object");
        Check(!NearPortalClipCore.Minor(float.NaN, 0.5f, 0.5f, false, false, false), "NaN box not minor");
        Check(!NearPortalClipCore.Minor(-0.1f, 0.5f, 0.5f, false, false, false), "inverted box not minor");
        // timer, lane clip, door share, laneplanclip switches
        Check(NearPortalClipCore.TimerMinutes(1.5f) == 1.5f && NearPortalClipCore.TimerMinutes(0f) == 1.5f && NearPortalClipCore.TimerMinutes(0.1f) == 0.5f
            && NearPortalClipCore.TimerMinutes(9f) == 5f && NearPortalClipCore.TimerMinutes(float.NaN) == 1.5f, "timer clamp");
        Check(NearPortalClipCore.LaneClipAfter(true, 3) == 1 && NearPortalClipCore.LaneClipAfter(false, 3) == 3, "lane clip at cycle 1 in scope only");
        const int kStairs = 1, kDoor = 2, kGate = 3, kLadder = 4, kSpiral = 5;
        Check(NearPortalClipCore.DoorShareScope(kDoor, true, true, kDoor, kGate) && NearPortalClipCore.DoorShareScope(kGate, true, true, kDoor, kGate), "door / gate share for household");
        Check(!NearPortalClipCore.DoorShareScope(kStairs, true, true, kDoor, kGate) && !NearPortalClipCore.DoorShareScope(kSpiral, true, true, kDoor, kGate)
            && !NearPortalClipCore.DoorShareScope(kLadder, true, true, kDoor, kGate), "the stair queue is not touched");
        Check(!NearPortalClipCore.DoorShareScope(kDoor, true, false, kDoor, kGate) && !NearPortalClipCore.DoorShareScope(kDoor, false, true, kDoor, kGate), "door share needs both switches");
        Check(NearPortalClipCore.ReadStairs(true, true) && !NearPortalClipCore.ReadStairs(false, true) && !NearPortalClipCore.ReadStairs(true, false), "stairs read only when armed and on");
        Check(NearPortalClipCore.LpcOn(false, true) && NearPortalClipCore.LpcOn(true, false) && !NearPortalClipCore.LpcOn(false, false), "laneplanclip runs with either switch");
        Check(NearPortalClipCore.LpcHh(false, false, true, true) && NearPortalClipCore.LpcHh(true, true, false, false) && !NearPortalClipCore.LpcHh(false, true, true, false)
            && !NearPortalClipCore.LpcHh(false, false, false, true), "laneplanclip household half");

        Console.WriteLine((sFail == 0 ? "OK" : "FAIL") + " nearportalclip selftest: " + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
