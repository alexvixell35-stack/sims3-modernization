// Offline self-check of stalelevellog's rules (mods/ts3fixes/src/StaleLevelCore.cs).
using System;
using Ts3Fixes;

static class StaleLevelTest
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        Check(StaleLevelCore.Layer(1, 4, 1, 4, 1, 4) == null, "all match: no line");
        Check(StaleLevelCore.Layer(-1, 14, 1, 4, 1, 4) == "script", "engine record matches live: script copy stale");
        Check(StaleLevelCore.Layer(-1, 14, -1, 14, 1, 4) == "native", "engine record holds the old room too: native stale (the 1210c case)");
        Check(StaleLevelCore.Layer(-1, 14, 0, 3, 1, 4) == "both", "three different answers");
        Check(StaleLevelCore.Layer(1, 14, 1, 14, 1, 4) == "native", "same level, other room counts");

        int n = 0;
        for (int i = 1; i <= 100; i++) if (StaleLevelCore.Due(i)) n++;
        Check(StaleLevelCore.Due(1) && StaleLevelCore.Due(3) && !StaleLevelCore.Due(4) && StaleLevelCore.Due(25) && n == 7, "first three, then every 25th");
        Check(!StaleLevelCore.Due(0), "no fail, no line");

        Check(StaleLevelCore.Nearest(new float[] { -1f, 30f, 5f, 2f, -1f }) == 3, "nearest within 12 m");
        Check(StaleLevelCore.Nearest(new float[] { -1f, 30f, 12.5f }) == -1, "nothing within 12 m");
        Check(StaleLevelCore.Nearest(new float[] { 12f }) == 0, "12 m still counts");
        Check(StaleLevelCore.Nearest(new float[0]) == -1, "no edits");

        int M = int.MaxValue;
        Check(StaleLevelCore.WantsRefresh(true, "native", true, true, false, true, false, M), "NPC, engine record stale, stalelevel on: refresh");
        Check(StaleLevelCore.WantsRefresh(true, "both", true, true, false, true, false, M), "three answers: refresh too");
        Check(!StaleLevelCore.WantsRefresh(true, "script", true, true, false, true, true, M), "only the script copy stale: no refresh (the planner does not read it)");
        Check(!StaleLevelCore.WantsRefresh(false, "native", true, true, false, true, true, M), "another plan result: no refresh");
        Check(!StaleLevelCore.WantsRefresh(true, "native", false, true, false, true, true, M), "parented or not standing: no refresh");
        Check(!StaleLevelCore.WantsRefresh(true, "native", true, false, false, true, true, M), "no valid live location: no refresh");
        Check(!StaleLevelCore.WantsRefresh(true, "native", true, true, true, true, false, M), "household with only stalelevel: left alone");
        Check(StaleLevelCore.WantsRefresh(true, "native", true, true, true, false, true, M), "household with stalelevelhh: refresh");
        Check(!StaleLevelCore.WantsRefresh(true, "native", true, true, false, false, true, M), "NPC with only stalelevelhh: left alone");
        Check(!StaleLevelCore.WantsRefresh(true, "native", true, true, false, true, false, 9999) && StaleLevelCore.WantsRefresh(true, "native", true, true, false, true, false, 10000),
            "one refresh per Sim per 10 s");

        Console.WriteLine(fails == 0 ? "stalelevel selftest: ok" : "stalelevel selftest: " + fails + " failed");
        return fails == 0 ? 0 : 1;
    }
}
