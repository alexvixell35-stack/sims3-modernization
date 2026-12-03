using System;
using Ts3Fixes;

// Offline checks of PrivacyShooCore (privacyshoo, docs/686 §51).
static class PrivacyShooTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static bool Near(float a, float b) { return Math.Abs(a - b) < 1e-4f; }

    static int Main()
    {
        // off (log only): EA waits its 7 sim-min although the room is clear from minute 1; the waste is measured, nothing set
        PrivacyShooCore.Watch w = new PrivacyShooCore.Watch();
        Check(!PrivacyShooCore.Tick(w, true, false, false, false, 0f), "someone still in the room: nothing");
        Check(w.InWait && w.Rounds == 1, "a wait starts a round");
        bool any = false;
        for (float t = 1f; t < 7f; t += 0.25f) any |= PrivacyShooCore.Tick(w, true, false, true, false, t);
        Check(!any && w.Ends == 0, "off: never sets StageComplete");
        PrivacyShooCore.Tick(w, false, false, false, false, 7f);
        Check(!w.InWait && Near(w.ClearWait, 6f) && w.Rounds == 1, "off: 6 of the 7 sim-min were waste");

        // on: ends the wait at the first clear tick, once
        w = new PrivacyShooCore.Watch();
        PrivacyShooCore.Tick(w, true, false, false, true, 0f);
        Check(PrivacyShooCore.Tick(w, true, false, true, true, 0.5f), "on: the first clear tick sets StageComplete");
        Check(!PrivacyShooCore.Tick(w, true, true, true, true, 0.75f), "on: not again while EA has not consumed it");
        PrivacyShooCore.Tick(w, false, false, false, true, 1f);
        Check(w.Ends == 1 && !w.InWait && Near(w.ClearWait, 0.5f), "on: the wait closes when EA drops the flag");

        // on: EA consumed our StageComplete and began the next wait between two ticks: that is a new round
        w = new PrivacyShooCore.Watch();
        PrivacyShooCore.Tick(w, true, false, true, true, 0f);
        Check(w.Added, "set in round 1");
        Check(!PrivacyShooCore.Tick(w, true, false, false, true, 0.25f), "round 2 with someone in the room: nothing");
        Check(w.Rounds == 2 && !w.Added, "a removed StageComplete under a raised flag starts round 2");
        Check(PrivacyShooCore.Tick(w, true, false, true, true, 0.5f) && w.Ends == 2, "round 2 ends when clear too");

        // a Sim who comes back resets the clear time
        w = new PrivacyShooCore.Watch();
        PrivacyShooCore.Tick(w, true, false, true, false, 0f);
        PrivacyShooCore.Tick(w, true, false, false, false, 1f);
        PrivacyShooCore.Tick(w, true, false, true, false, 3f);
        PrivacyShooCore.Finish(w, 4f);
        Check(Near(w.ClearWait, 1f) && !w.InWait, "clear time counts from the last time the room emptied");

        // EA's own callback already ended the wait (StageComplete set by EA): nothing added, not counted as ours
        w = new PrivacyShooCore.Watch();
        Check(!PrivacyShooCore.Tick(w, true, true, true, true, 0f) && w.Ends == 0, "EA ended it: nothing to add");

        // Finish on a closed watch changes nothing
        PrivacyShooCore.Finish(w, 9f);
        Check(w.Rounds == 1 && !w.InWait && Near(w.ClearWait, 9f), "Finish closes the open wait");
        float before = w.ClearWait;
        PrivacyShooCore.Finish(w, 12f);
        Check(Near(w.ClearWait, before), "Finish twice adds nothing");

        // scope
        Check(PrivacyShooCore.Act(true, false, false), "an NPC shooer with privacyshoo");
        Check(!PrivacyShooCore.Act(true, false, true), "a household shooer needs privacyshoohh");
        Check(PrivacyShooCore.Act(true, true, true), "privacyshoohh adds household shooers");
        Check(!PrivacyShooCore.Act(false, true, true) && !PrivacyShooCore.Act(false, true, false), "privacyshoohh alone does nothing");

        Console.WriteLine(sFail == 0 ? "privacyshoo selftest: ok (" + sRun + " checks)" : "privacyshoo selftest: " + sFail + " of " + sRun + " FAILED");
        return sFail == 0 ? 0 : 1;
    }
}
