using System;
using Ts3Fixes;

// Offline checks of DrinkFxCore (docs/933): the switch off changes nothing; flaming drinks (EA's one-shot fire) and drinks
// without an EA effect are never touched; a kept effect restarts only when gone and the drink is not finished, and stops
// once it is finished.
static class DrinkFxTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        bool[] tf = { false, true };
        foreach (bool data in tf) foreach (bool flaming in tf)
        {
            bool k = DrinkFxCore.Keepable(data, flaming);
            Check(k == (data && !flaming), "keepable data=" + data + " flaming=" + flaming);
        }
        foreach (bool on in tf) foreach (bool keep in tf) foreach (bool handle in tf) foreach (bool started in tf) foreach (bool empty in tf)
        {
            string w = " on=" + on + " keep=" + keep + " handle=" + handle + " started=" + started + " empty=" + empty;
            bool own = DrinkFxCore.Own(on, keep, handle), rs = DrinkFxCore.Restart(on, keep, handle, started, empty), st = DrinkFxCore.StopAtEnd(on, keep, handle, empty);
            if (!on) Check(!own && !rs && !st, "switch off acts" + w);
            if (!keep || !handle) Check(!own && !rs && !st, "not EA's kept effect but acts" + w);
            if (rs) Check(!started && !empty, "restart of a running effect or a finished drink" + w);
            if (rs) Check(!st, "restart and stop at once" + w);
            if (on && keep && handle && !started && !empty) Check(rs, "gone effect not restarted" + w);
            if (on && keep && handle && empty) Check(st, "finished drink keeps its effect" + w);
        }
        Console.WriteLine((sFail == 0 ? "PASS" : "FAIL") + " drinkfx: " + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
