using System;
using Ts3Fixes;

// Offline self-check of FirePutOutCore (docs/985).
static class FirePutOutTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        // Unpause: on, burning Sim alive, timer paused, being put out now
        Check(FirePutOutCore.Unpause(true, true, true, false), "put-out over, timer frozen: released");
        Check(!FirePutOutCore.Unpause(true, true, true, true), "control: another helper is putting the Sim out, EA's pause stays");
        Check(!FirePutOutCore.Unpause(true, true, false, false), "control: timer not paused");
        Check(!FirePutOutCore.Unpause(true, false, true, false), "control: burning Sim gone");
        Check(!FirePutOutCore.Unpause(false, true, true, false), "control: switch off");
        // WaitLimitMin: EA's 15 sim-minutes + grace
        Check(FirePutOutCore.WaitLimitMin(15f) == 25f, "limit = EA time + 10");
        Check(FirePutOutCore.WaitLimitMin(0f) == 25f, "limit falls back to 15 when the tunable is missing");
        Check(FirePutOutCore.WaitLimitMin(40f) == 50f, "limit follows a tuned extinguish time");
        // ReleaseWait: on, partner known, outfit ready, being put out, burning gone, partner over, minutes, limit
        Check(FirePutOutCore.ReleaseWait(true, true, false, true, true, false, 0f, 25f), "burning Sim deleted: released");
        Check(FirePutOutCore.ReleaseWait(true, true, false, true, false, true, 3f, 25f), "burning Sim's side over: released");
        Check(FirePutOutCore.ReleaseWait(true, true, false, true, false, false, 25f, 25f), "flag overdue: released");
        Check(!FirePutOutCore.ReleaseWait(true, true, false, true, false, false, 24.9f, 25f), "control: inside EA's own wait");
        Check(!FirePutOutCore.ReleaseWait(true, true, false, false, false, false, 99f, 25f), "control: not being put out yet (EA's first loop has its own exits)");
        Check(!FirePutOutCore.ReleaseWait(true, true, true, true, true, true, 99f, 25f), "control: flag already set");
        Check(!FirePutOutCore.ReleaseWait(true, false, false, false, true, true, 99f, 25f), "control: partner never seen");
        Check(!FirePutOutCore.ReleaseWait(false, true, false, true, true, true, 99f, 25f), "control: switch off");
        // scope
        Check(FirePutOutCore.Household(true, false) && FirePutOutCore.Household(false, true) && FirePutOutCore.Household(true, true), "household on either side: hh switch");
        Check(!FirePutOutCore.Household(false, false), "NPC pair: plain switch");

        // firebrave: EA's time x EA's multiplier (defaults 15 and 0.5)
        Check(FirePutOutCore.BraveTime(15f, 0.5f) == 7.5f, "Brave time = 15 x 0.5");
        Check(FirePutOutCore.BraveTime(15f, 0f) == 15f && FirePutOutCore.BraveTime(15f, -1f) == 15f, "unusable multiplier keeps EA's time");
        Check(FirePutOutCore.BraveTime(20f, 0.25f) == 5f, "tuned values are followed");
        Check(FirePutOutCore.BraveTake(true, true, 15f, 0.5f), "Brave helper: the run with EA's computed time");
        Check(!FirePutOutCore.BraveTake(true, false, 15f, 0.5f), "control: other helpers run EA's body");
        Check(!FirePutOutCore.BraveTake(true, true, 15f, 1f), "control: multiplier 1 changes nothing, EA's body");
        Check(!FirePutOutCore.BraveTake(false, true, 15f, 0.5f), "control: switch off");
        // firegonetile
        Check(FirePutOutCore.GoneTileTime(true, true, 15f) == 0f, "destroyed tile: no spraying time");
        Check(FirePutOutCore.GoneTileTime(true, false, 15f) == 15f, "control: live tile keeps EA's time");
        Check(FirePutOutCore.GoneTileTime(false, true, 15f) == 15f, "control: switch off");
        // firewatchlist: on, finished, result, listed
        Check(FirePutOutCore.WatchRemove(true, true, false, true), "watch returned false: removed");
        Check(FirePutOutCore.WatchRemove(true, false, false, true), "watch threw: removed");
        Check(!FirePutOutCore.WatchRemove(true, true, true, true), "control: a watch that ran keeps EA's list");
        Check(!FirePutOutCore.WatchRemove(true, true, false, false), "control: EA already removed the Sim");
        Check(!FirePutOutCore.WatchRemove(false, true, false, true), "control: switch off");

        if (sFails > 0) { Console.WriteLine("fireputout selftest: " + sFails + " FAIL"); Environment.Exit(1); }
        Console.WriteLine("fireputout selftest: ok");
    }
}
