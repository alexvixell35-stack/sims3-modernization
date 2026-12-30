using System;
using Ts3Fixes;
static class TravelHoldTest
{
    static int sBad, sN;
    static void Ok(bool c, string s) { sN++; if (!c) { sBad++; Console.WriteLine("FAIL " + s); } }
    // steps of one hold until it ends; -1 = it never ended
    static int Run(Func<int, int> left, out int tries)
    {
        CloudedTravelHoldCore c = new CloudedTravelHoldCore();
        for (tries = 1; tries <= 1000; tries++) { int l = left(tries), s = c.Step(l == 0, l); if (s != CloudedTravelHoldCore.kAgain) return s; }
        return -1;
    }
    static int Main()
    {
        int n;
        Ok(Run(t => 0, out n) == CloudedTravelHoldCore.kGo && n == 1, "nothing out: one attempt");
        Ok(Run(t => 5 - t, out n) == CloudedTravelHoldCore.kGo && n == 5, "one lot per attempt: goes when all are in");
        Ok(Run(t => t == 1 ? 1 : 0, out n) == CloudedTravelHoldCore.kGo && n == 2, "in at the retry: goes");
        Ok(Run(t => 1, out n) == CloudedTravelHoldCore.kStuck && n == 2, "a stuck lot: one attempt, one retry");
        Ok(Run(t => t < 3 ? 3 - t : 1, out n) == CloudedTravelHoldCore.kStuck && n == 3, "progress first, then one retry");
        Ok(Run(t => -1, out n) == CloudedTravelHoldCore.kStuck && n == 1, "unknown count: stuck, never go");
        Ok(Run(t => t % 2 == 0 ? 2 : 3, out n) == CloudedTravelHoldCore.kStuck, "a lot that goes in and out again is no progress");
        Ok(CloudedTravelHoldCore.kRetryGapUs / 1000 + CloudedCore.kTripStuckMs < 1500, "stuck lots add under 1.5 s");
        CloudedCore.TripStart();
        Ok(CloudedCore.TripMore(2, -500) && CloudedCore.TripMore(2, 0) && CloudedCore.TripMore(2, 599) && !CloudedCore.TripMore(2, 600), "nothing moves for 1100 ms: ends");
        Ok(CloudedCore.TripMore(1, 5000) && CloudedCore.TripMore(1, 6099), "a lot came in: the time starts again");
        Ok(!CloudedCore.TripMore(1, 6100) && !CloudedCore.TripMore(2, 6200), "the retry and the trip's save do not wait again");
        Ok(CloudedCore.TripStop(true, 1, 6300), "a trip save stops on the spent wait");
        Ok(!CloudedCore.TripStop(false, 1, 6300), "a player save does not take the trip's wait");
        CloudedCore.TripStart();
        Ok(!CloudedCore.TripStop(true, 1, 0), "a new trip waits again");
        CloudedCore.TripStart();
        Ok(CloudedCore.TripMore(1, 0) && CloudedCore.TripMore(1, 5000), "one long frame is not stuck: two quiet looks first");
        // a big lot: docs measure 14.2 s longest, p90 7.6 s (RecloudCore.kLoadMs note); here 5 s with steady steps, one lot, no count change
        int obj = 0; long stamp = 0;
        CloudedCore.TripSign = delegate(out int o, out long s) { o = obj; s = stamp; };
        CloudedCore.TripStart();
        bool on = true;
        for (int t = 0; t <= 5000; t += 50) { stamp++; on &= CloudedCore.TripMore(1, t); }
        Ok(on, "steps keep a 5 s lot waited for");
        for (int t = 5050; t <= 10000; t += 50) { obj++; on &= CloudedCore.TripMore(1, t); }
        Ok(on, "objects loaded count as progress");
        obj = 0;
        Ok(CloudedCore.TripMore(1, 11000) && !CloudedCore.TripMore(1, 11100), "a falling object count is not progress");
        CloudedCore.TripStart();
        int gave = 0; while (gave < 60000 && CloudedCore.TripMore(1, gave)) gave += 50;
        Ok(gave + CloudedTravelHoldCore.kRetryGapUs / 1000 <= 1300, "a lot that never moves: given up at about 1.3 s");
        stamp++;
        Ok(CloudedCore.SaveRetry(1, true, 0) && !CloudedCore.SaveRetry(1, true, CloudedCore.kSaveRetryTravelMs), "a crawling lot ends at the 30 s ceiling");
        CloudedCore.TripSign = null;
        CloudedCore.TripWait = false;
        Ok(CloudedCore.SaveRetry(1, true, CloudedCore.kSaveRetryTravelMs - 1), "no trip: the save's own ceiling");
        Console.WriteLine("travelhold " + (sN - sBad) + "/" + sN + (sBad == 0 ? " ok" : ""));
        return sBad == 0 ? 0 : 1;
    }
}
