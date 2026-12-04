using System;
using Ts3Fixes;

// Offline self-check of SibHitsCore (docs/967): every input combination against the rule written out a second time here,
// plus the named cases (disc A then disc B, the closest fryer, the no-target event, lineswitchaio off = as before).
static class SibHitsTest
{
    static int sFails, sChecks;
    static void Check(bool ok, string what) { sChecks++; if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }
    static bool B(int bits, int i) { return ((bits >> i) & 1) != 0; }

    static void Main()
    {
        for (int m = 0; m < 16; m++)
        {
            bool on = B(m, 0), hhOn = B(m, 1), hh = B(m, 2), x = B(m, 3);
            bool gate = hh ? hhOn : on;
            Check(SibHitsCore.Gate(on, hhOn, hh) == gate, "gate " + m);
            Check(SibHitsCore.TvDropOld(on, hhOn, hh, x) == (x && gate), "tv " + m);
            Check(SibHitsCore.FryerSkip(on, hhOn, hh, x) == (x && gate), "fryer " + m);
            // a switch that is off never acts (default build = EA)
            if (!on && !hhOn) Check(!SibHitsCore.TvDropOld(on, hhOn, hh, x) && !SibHitsCore.FryerSkip(on, hhOn, hh, x), "off " + m);
            // household scope never acts on the base switch alone
            if (hh && !hhOn) Check(!SibHitsCore.TvDropOld(on, hhOn, hh, x) && !SibHitsCore.FryerSkip(on, hhOn, hh, x), "hh " + m);
        }
        // named: TV on an NPC lot, disc B picked after disc A (field holds A's listener) -> drop A's
        Check(SibHitsCore.TvDropOld(true, false, false, true), "tv A then B");
        // first disc (no earlier listener): EA's path only
        Check(!SibHitsCore.TvDropOld(true, true, false, false), "tv first disc");
        // the target fryer itself and an event with no target keep EA's handler
        Check(!SibHitsCore.FryerSkip(true, true, false, false), "fryer is target / no target");
        Check(SibHitsCore.FryerSkip(true, true, true, true), "household fryer with hh on");
        // lineswitchaio: future kinds go to lineswitchaio, bath kinds stay on lineswitch; tracked only with it on
        Check(SibHitsCore.SwitchFor(SibHitsCore.kKindFuture) == 1 && SibHitsCore.SwitchFor(SibHitsCore.kKindBath) == 0, "switchfor");
        for (int m = 0; m < 4; m++) Check(SibHitsCore.TrackFuture(B(m, 0), B(m, 1)) == (B(m, 0) && B(m, 1)), "track " + m);
        Check(!SibHitsCore.TrackFuture(true, false), "aio off = never tracked");
        Console.WriteLine(sFails == 0 ? "sibhits selftest ok (" + sChecks + " checks)" : "sibhits selftest FAILED " + sFails + "/" + sChecks);
        if (sFails != 0) Environment.Exit(1);
    }
}
