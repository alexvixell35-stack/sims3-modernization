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
        Ok(Run(t => t < 9 ? 5 - t / 3 : 0, out n) == CloudedTravelHoldCore.kGo, "slow lots: two dry attempts between are not stuck");
        Ok(Run(t => 1, out n) == CloudedTravelHoldCore.kStuck && n == 4, "a lot that never loads: stuck after 3 dry attempts");
        Ok(Run(t => -1, out n) == CloudedTravelHoldCore.kStuck && n == 3, "unknown count: stuck, never go");
        Ok(Run(t => t % 2 == 0 ? 2 : 3, out n) == CloudedTravelHoldCore.kStuck, "a lot that goes in and out again is no progress");
        Console.WriteLine("travelhold " + (sN - sBad) + "/" + sN + (sBad == 0 ? " ok" : ""));
        return sBad == 0 ? 0 : 1;
    }
}
