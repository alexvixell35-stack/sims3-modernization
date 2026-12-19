using System;
using Ts3Fixes;

// Offline self-check of SpOccultRemoveCore (docs/2107).
static class SpOccultRemoveTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        // Predict(on, found)
        Check(SpOccultRemoveCore.Predict(false, true) == SpOccultRemoveCore.kWould, "off: EA's body");
        Check(SpOccultRemoveCore.Predict(false, false) == SpOccultRemoveCore.kWould, "off, Sim gone: EA's body");
        Check(SpOccultRemoveCore.Predict(true, true) == SpOccultRemoveCore.kFix, "on: fixed prediction");
        Check(SpOccultRemoveCore.Predict(true, false) == SpOccultRemoveCore.kNone, "on, Sim gone: nothing predicted");

        // The bug: EA's prediction leaves the occult count unchanged, so the action scores no gain.
        int vamps = 12;
        Check(SpOccultRemoveCore.PredictedCount(vamps, true, SpOccultRemoveCore.PredictedFlag(false, true)) == vamps, "EA: count unchanged (the bug)");
        Check(SpOccultRemoveCore.PredictedCount(vamps, true, SpOccultRemoveCore.PredictedFlag(true, true)) == vamps - 1, "fix: one occult fewer");
        Check(SpOccultRemoveCore.PredictedCount(0, false, SpOccultRemoveCore.PredictedFlag(true, false)) == 0, "fix: no occult, no change");

        // Valid(on, picked, found, hasOccult, player)
        Check(!SpOccultRemoveCore.Valid(false, false, true, true, false), "nothing picked: invalid either way");
        Check(!SpOccultRemoveCore.Valid(true, false, true, true, false), "nothing picked, on: invalid");
        Check(SpOccultRemoveCore.Valid(false, true, false, false, true), "off: EA's verdict (picked = valid)");
        Check(SpOccultRemoveCore.Valid(true, true, true, true, false), "on: NPC occult valid");
        Check(!SpOccultRemoveCore.Valid(true, true, false, false, false), "on: Sim gone");
        Check(!SpOccultRemoveCore.Valid(true, true, true, false, false), "on: already cured");
        Check(!SpOccultRemoveCore.Valid(true, true, true, true, true), "on: played Sim");

        Console.WriteLine(sFails == 0 ? "spoccultremove selftest: ok" : "spoccultremove selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
