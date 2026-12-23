using System;
using Ts3Fixes;

// Offline checks of RhExitShareCore (rhexitshare / rhexitsharehh, docs/686 §50).
static class RhExitShareTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        const int Go = RhExitShareCore.kGo, None = RhExitShareCore.kNone, Would = RhExitShareCore.kWould, Exempt = RhExitShareCore.kExempt, Keep = RhExitShareCore.kKeep;

        // the decision
        Check(RhExitShareCore.Exit(true, true, false, true, true, true) == Go, "every exit slot held, a plain Sim in scope shares");
        Check(RhExitShareCore.Exit(true, false, false, true, true, true) == None && RhExitShareCore.Exit(false, false, true, false, false, false) == None, "a free exit slot is the game's pick, on or off");
        Check(RhExitShareCore.Exit(false, true, false, true, true, true) == Would, "off: counted only");
        Check(RhExitShareCore.Exit(true, true, true, true, true, true) == Keep, "a mounted exit keeps the game's wait");
        Check(RhExitShareCore.Exit(true, true, false, false, true, true) == Keep, "an unknown Sim keeps the game's wait");
        Check(RhExitShareCore.Exit(true, true, false, true, true, false) == Keep, "a horse, rider, carrier or toddler keeps the game's wait");
        Check(RhExitShareCore.Exit(true, true, false, true, false, true) == Exempt, "a Sim out of scope keeps the game's wait");
        Check(RhExitShareCore.Exit(true, true, false, true, false, false) == Keep, "not plain wins over scope");

        // scope: exit sharing teleports (SetPosition), so household, selected and unknown-scope Sims (player Sims) need the hh switch
        Check(!RhExitShareCore.Scope(false, true), "scope: household, selected or unknown-scope Sim, hh off: out of scope");
        Check(RhExitShareCore.Exit(true, true, false, true, RhExitShareCore.Scope(false, true), true) == Exempt, "scope: player Sim, hh off: exempt, the game's wait");
        Check(RhExitShareCore.Exit(true, true, false, true, RhExitShareCore.Scope(false, false), true) == Go, "scope: NPC, hh off: shares");
        Check(RhExitShareCore.Scope(true, true) && RhExitShareCore.Scope(true, false), "scope: hh on: everyone");

        // the slot and the gap
        Check(RhExitShareCore.Pick(new long[] { 5, 3, 9 }) == 1 && RhExitShareCore.Pick(new long[] { 7 }) == 0, "the slot given longest ago");
        Check(RhExitShareCore.Pick(new long[] { 5, 0, 9 }) == 1, "a slot never seen given counts as oldest");
        Check(RhExitShareCore.Pick(new long[] { 4, 4 }) == 0, "ties: the first slot");
        Check(RhExitShareCore.Pick(new long[0]) == -1, "no slot");
        Check(RhExitShareCore.Ready(0, 10, 100), "a slot never seen given is ready");
        Check(!RhExitShareCore.Ready(50, 149, 100) && RhExitShareCore.Ready(50, 150, 100), "ready once the gap has passed");
        Check(RhExitShareCore.Ready(50, 50, 0), "gap 0: at once");
        Check(RhExitShareCore.Grant(151, 150) == 0 && RhExitShareCore.Grant(150, 150) == 150 && RhExitShareCore.Grant(0, 150) == 0, "a grant later than now counts as none, any other stays");
        Check(!RhExitShareCore.Ready(9000, 150, 100) && RhExitShareCore.Ready(RhExitShareCore.Grant(9000, 150), 150, 100), "after loading an earlier save: not ready by the raw stamp, ready by Grant");
        Check(RhExitShareCore.Gap(1f) == 1f && RhExitShareCore.Gap(0f) == 0f && RhExitShareCore.Gap(-3f) == 0f && RhExitShareCore.Gap(float.NaN) == 0f, "the tuned gap, never negative");
        Check(RhExitShareCore.Gap(60f) == RhExitShareCore.kMaxGap, "the gap's ceiling");
        Check(!RhExitShareCore.GiveUp(15f) && RhExitShareCore.GiveUp(15.1f), "our wait ends at the game's 15 sim-minutes");
        Check(RhExitShareCore.Tenths(0f) == 0 && RhExitShareCore.Tenths(-1f) == 0 && RhExitShareCore.Tenths(1.26f) == 13, "tenths of a sim-minute");

        Console.WriteLine((sFail == 0 ? "ok" : "FAILED") + ": rhexitshare " + (sRun - sFail) + "/" + sRun + " checks");
        return sFail == 0 ? 0 : 1;
    }
}
