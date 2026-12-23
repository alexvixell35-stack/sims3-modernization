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
            Check(SibHitsCore.Free(false) && !SibHitsCore.Free(true), "sibling stands down while the shipped owner is on (#916)");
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
        // weatherstonestuck: every input against the rule written out again
        for (int m = 0; m < 128; m++)
        {
            bool after = B(m, 0), lis = B(m, 1), cur = B(m, 2), pend = B(m, 3), on = B(m, 4), hhOn = B(m, 5), hh = B(m, 6);
            bool stuck = after && lis && !cur && !pend;
            Check(SibHitsCore.WsStuck(after, lis, cur, pend) == stuck, "ws stuck " + m);
            Check(SibHitsCore.WsAct(on, hhOn, hh, stuck) == (stuck && (hh ? hhOn : on)), "ws act " + m);
        }
        // named: weather machine replaced the pending summon (not current, not pending) -> stuck
        Check(SibHitsCore.WsStuck(true, true, false, false), "ws replaced");
        // summon still pending (current weather slowly stopping) or summoned weather running -> EA's path
        Check(!SibHitsCore.WsStuck(true, true, false, true) && !SibHitsCore.WsStuck(true, true, true, false), "ws pending/running");
        // resting or ready stone, or no listener (EA already done) -> nothing
        Check(!SibHitsCore.WsStuck(false, true, false, false) && !SibHitsCore.WsStuck(true, false, false, false), "ws not after / no listener");
        // fertilitybuff: grant only to a Sim without the trait; remove only a recorded Sim that still has it
        Check(SibHitsCore.FbGrant(false) && !SibHitsCore.FbGrant(true), "fb grant");
        for (int m = 0; m < 4; m++) Check(SibHitsCore.FbRemove(B(m, 0), B(m, 1)) == (B(m, 0) && B(m, 1)), "fb remove " + m);
        // named (EA bug): Sim X had the trait already, Sim Y buffed later -> Y is granted and recorded, X never recorded
        Check(!SibHitsCore.FbGrant(true) && SibHitsCore.FbGrant(false), "fb X had, Y granted");
        // another Sim's baby: Y not the parent -> Y's record is not looked at (FbRemove only runs for the parent)
        Check(!SibHitsCore.FbRemove(false, true), "fb other baby");
        Console.WriteLine(sFails == 0 ? "sibhits selftest ok (" + sChecks + " checks)" : "sibhits selftest FAILED " + sFails + "/" + sChecks);
        if (sFails != 0) Environment.Exit(1);
    }
}
