using System;
using Ts3Fixes;

// Offline checks of PartnerPullCore (partnerpull, docs/686 §21).
static class PartnerPullTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        const int G = PartnerPullCore.kWaitGrace, P = PartnerPullCore.kPull, KP = PartnerPullCore.kKeepPlayer, KB = PartnerPullCore.kKeepBusy, KR = PartnerPullCore.kKeepRank;
        Check(PartnerPullCore.Step(0f, true, true, false, false, false, 0) == G && PartnerPullCore.Step(0.99f, true, true, false, false, false, 1) == G, "a quick hand-off is left alone");
        Check(PartnerPullCore.Step(1f, true, true, false, false, false, 0) == P && PartnerPullCore.Step(20f, true, true, false, false, false, 1) == P, "an autonomous head past the grace is pulled");
        Check(PartnerPullCore.Step(2f, false, true, false, false, false, 0) == KP, "a player's head is never cancelled");
        Check(PartnerPullCore.Step(2f, true, false, false, false, false, 0) == KP, "the player's queue ahead is never jumped");
        Check(PartnerPullCore.Step(2f, false, true, true, false, false, -1) == KP, "player first, before busy or rank");
        Check(PartnerPullCore.Step(2f, true, true, true, false, false, 0) == KB, "a busy head (must run, transition, not cancellable, linked to the waiter) is kept");
        Check(PartnerPullCore.Step(2f, true, true, false, false, false, -1) == KR, "a head that outranks the half is kept");
        Check(PartnerPullCore.Step(0.5f, false, false, true, false, false, -1) == G, "grace before anything");
        Check(PartnerPullCore.Step(2f, true, true, false, true, false, 0) == PartnerPullCore.kKeepTrip, "a lot trip (go to lot, visit, go home) is never cut short");
        Check(PartnerPullCore.Step(2f, true, true, false, false, true, 0) == PartnerPullCore.kKeepSocial, "a partner in a conversation is never pulled out");
        Check(PartnerPullCore.Step(2f, true, true, true, true, true, -1) == PartnerPullCore.kKeepTrip, "trip first among the keeps");
        Check(PartnerPullCore.Step(2f, false, true, false, true, true, 0) == KP, "player first, before trip or conversation");
        Check(PartnerPullCore.Act(true) && !PartnerPullCore.Act(false), "off = compare mode");
        Check(PartnerPullCore.Exempt(true, false, false) && PartnerPullCore.Exempt(false, true, false), "a household partner, or a household Sim linked to the head, is kept");
        Check(!PartnerPullCore.Exempt(false, false, false), "an NPC partner with an NPC (or no) linked Sim is not exempt");
        Check(!PartnerPullCore.Exempt(true, true, true), "partnerpullhh lifts the household exemption");
        bool offAll = true, openAll = true;
        int idleLooks = 0;
        for (int fire = 0; fire < 1000; fire++)
        {
            offAll &= PartnerPullCore.Scan(false, 0, fire);
            openAll &= PartnerPullCore.Scan(true, 1, fire) && PartnerPullCore.Scan(true, 7, fire);
            if (PartnerPullCore.Scan(true, 0, fire)) idleLooks++;
        }
        Check(offAll, "partnerpullidle off: every fire looks (the old pass)");
        Check(openAll, "a wait open: every fire looks, so the grace is timed as before");
        Check(idleLooks == 1000 / PartnerPullCore.kIdleEvery, "no wait open: one fire in " + PartnerPullCore.kIdleEvery + " looks");
        // the latest a wait is first seen: it starts just after a fire that looked, then waits out the skipped fires
        int worst = 0;
        for (int start = 0; start < 8; start++)
        {
            int f = start + 1;
            while (!PartnerPullCore.Scan(true, 0, f)) f++;
            if (f - start > worst) worst = f - start;
        }
        Check(worst == PartnerPullCore.kIdleEvery, "idle: a new wait is seen within " + PartnerPullCore.kIdleEvery + " fires (1 sim-minute), one fire later than before at most");
        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
