using System;
using Ts3Fixes;

// Offline self-check of mods/ts3fixes/src/PlayWaitCore.cs: steps, log times, movement, the guard's limits and two model waits.
static class PlayWaitTest
{
    static int sFail;
    static void Check(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static PlayWaitFacts Waiting()
    {
        PlayWaitFacts f = new PlayWaitFacts();
        f.MiniLoad = f.HouseholdActive = f.InLotWait = true;
        f.LotObjects = 900; f.LotSims = 4; f.Pending = -1; f.OursLeft = 0;
        return f;
    }

    delegate PlayWaitFacts FactsAt(int s);

    // seconds until the guard ends the wait (fed once a second), -1 = not within maxS
    static int EndsAt(bool on, int maxS, FactsAt at)
    {
        PlayWaitClock c = new PlayWaitClock(int.MaxValue - 5000, at(0));   // TickCount wraps 5 s into the wait
        for (int s = 1; s <= maxS; s++)
            if (c.Feed(unchecked(int.MaxValue - 5000 + s * 1000), at(s), on, PlayWaitCore.kMinMs, PlayWaitCore.kStillMs)) return s;
        return -1;
    }

    static int Main()
    {
        // steps
        PlayWaitFacts f = new PlayWaitFacts();
        Check(PlayWaitCore.Step(f) == PlayWaitStep.Done, "no MiniLoad = Done");
        f.InLotWait = true;
        Check(PlayWaitCore.Step(f) == PlayWaitStep.Done, "no MiniLoad = Done, whatever the hook says");
        f = new PlayWaitFacts(); f.MiniLoad = true;
        Check(PlayWaitCore.Step(f) == PlayWaitStep.NotStarted, "MiniLoad only = NotStarted");
        f.HouseholdActive = true;
        Check(PlayWaitCore.Step(f) == PlayWaitStep.Masked, "household active = Masked");
        Check(PlayWaitCore.StepText(f, true) == "Masked", "hooked: Masked");
        Check(PlayWaitCore.StepText(f, false) == "LotWait-or-sleep", "not hooked, off the map: a guess");
        f.MapView = true;
        Check(PlayWaitCore.StepText(f, false) == "Masked", "not hooked, map view: still Masked");
        f.InLotWait = true;
        Check(PlayWaitCore.Step(f) == PlayWaitStep.LotWait, "in the wait = LotWait");
        f.LotWaitDone = true;
        Check(PlayWaitCore.Step(f) == PlayWaitStep.AfterLot, "wait answered = AfterLot");

        // log times
        int[] due = { 10000, 30000, 60000, 120000, 180000 };
        int last = 0;
        foreach (int d in due)
        {
            Check(!PlayWaitCore.LogDue(d - 100, last), "no line at " + (d - 100) + " ms");
            Check(PlayWaitCore.LogDue(d, last), "a line at " + d + " ms");
            last = d + 16;   // a frame late
        }
        int lines = 0; last = 0;
        for (int t = 0; t < 3600000; t += 16) if (PlayWaitCore.LogDue(t, last)) { lines++; last = t; }
        Check(lines == 8, "8 lines in an hour, not " + lines);

        // the end rule, one term at a time
        Check(PlayWaitCore.EndDue(true, PlayWaitStep.LotWait, 120000, 60000, 120000, 60000, false), "120 s in the wait, 60 s still");
        Check(!PlayWaitCore.EndDue(false, PlayWaitStep.LotWait, 120000, 60000, 120000, 60000, false), "guard off");
        Check(!PlayWaitCore.EndDue(true, PlayWaitStep.Masked, 120000, 60000, 120000, 60000, false), "Masked");
        Check(!PlayWaitCore.EndDue(true, PlayWaitStep.AfterLot, 120000, 60000, 120000, 60000, false), "AfterLot");
        Check(!PlayWaitCore.EndDue(true, PlayWaitStep.LotWait, 119999, 60000, 120000, 60000, false), "under 120 s in the wait");
        Check(!PlayWaitCore.EndDue(true, PlayWaitStep.LotWait, 120000, 59999, 120000, 60000, false), "under 60 s still");
        Check(!PlayWaitCore.EndDue(true, PlayWaitStep.LotWait, 120000, 60000, 120000, 60000, true), "our work in flight");

        // a wait the native side never answers
        Check(EndsAt(true, 600, s => Waiting()) == 120, "dead wait: ended at 120 s, pending unknown");
        Check(EndsAt(false, 3600, s => Waiting()) == -1, "guard off: the dead wait never ends");
        Check(EndsAt(true, 600, s => { PlayWaitFacts w = Waiting(); w.Pending = 3; return w; }) == 120, "dead wait, 3 pending and unchanged: ended");
        Check(EndsAt(true, 600, s => { PlayWaitFacts w = Waiting(); w.LotObjects = s < 110 ? 900 : 901; return w; }) == 170, "an object at 110 s moves the end to 170 s");
        Check(EndsAt(true, 600, s => { PlayWaitFacts w = Waiting(); w.LotSims = s < 110 ? 3 : 4; return w; }) == 170, "a Sim at 110 s moves the end to 170 s");
        Check(EndsAt(true, 600, s => { PlayWaitFacts w = Waiting(); w.OursLeft = s < 110 ? 7 : 6; return w; }) == 170, "a page-in of ours at 110 s moves the end to 170 s");
        Check(EndsAt(true, 600, s => { PlayWaitFacts w = Waiting(); w.OursBusy = s <= 100; return w; }) == 160, "our work until 100 s: ended at 160 s");
        Check(EndsAt(true, 600, s => { PlayWaitFacts w = Waiting(); w.LotObjects = s < 100 ? 900 : s < 110 ? -1 : 905; return w; }) == 170, "a change behind unreadable seconds is seen");

        // loads that still move or cannot be read are never cut
        Check(EndsAt(true, 600, s => { PlayWaitFacts w = Waiting(); w.Pending = 20 - s / 50; return w; }) == -1, "one object every 50 s for 10 min: never cut");
        Check(EndsAt(true, 600, s => { PlayWaitFacts w = Waiting(); w.OursBusy = true; return w; }) == -1, "our work in flight for 10 min: never cut");
        Check(EndsAt(true, 600, s => { PlayWaitFacts w = Waiting(); w.LotObjects = -1; return w; }) == -1, "unreadable lot: never cut");
        Check(EndsAt(true, 600, s => { PlayWaitFacts w = Waiting(); w.LotWaitDone = true; return w; }) == -1, "answered wait: never cut");

        // the process stood still for an hour (laptop asleep): 2 s of it count
        PlayWaitClock c = new PlayWaitClock(0, Waiting());
        Check(!c.Feed(3600000, Waiting(), true, 120000, 60000) && c.WaitMs == 2000 && c.StillMs == 2000, "an hour of standstill counts as 2 s");

        // the limits can only be lowered in the forced repro
        Check(PlayWaitCore.Limit(20000, 120000, true) == 20000, "forced repro: 20 s");
        Check(PlayWaitCore.Limit(20000, 120000, false) == 120000, "normal game: never under 120 s");
        Check(PlayWaitCore.Limit(300000, 120000, false) == 300000, "normal game: longer is allowed");

        // the chosen lot before EA's wait (G2)
        Check(PlayWaitCore.InStep(false, true, 99999, 15000) == PlayInStep.In, "a lot that is in goes on at once");
        Check(PlayWaitCore.InStep(true, false, 0, 15000) == PlayInStep.Wait && PlayWaitCore.InStep(true, false, 14999, 15000) == PlayInStep.Wait, "not in yet: waited for");
        Check(PlayWaitCore.InStep(true, false, 15000, 15000) == PlayInStep.Limit, "at the limit the wait ends");
        Check(PlayWaitCore.InStep(true, true, 0, 15000) == PlayInStep.Failed, "a failed page-in is not waited for");
        Check(PlayWaitCore.StepMs(-5) == 0 && PlayWaitCore.StepMs(16) == 16 && PlayWaitCore.StepMs(600000) == 2000, "a standstill counts as 2 s");

        sFail += PlayLotWait.Run();   // the chosen lot's wait before EA's (PlayLotWaitTest.cs)

        Console.WriteLine(sFail == 0 ? "playwait: ok" : "playwait: " + sFail + " FAILED");
        return sFail == 0 ? 0 : 1;
    }
}
