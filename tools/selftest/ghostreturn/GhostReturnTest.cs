using System;
using Ts3Fixes;

// The ghost rule of docs/12392 (CloudedGhostReturnCore.cs) and the part of the household test that decides whose ghost it is.
static class GhostReturnTest
{
    static int sFail, sRun;
    static void Eq(string got, string want, string what) { sRun++; if (got != want) { sFail++; Console.WriteLine("FAIL " + what + ": " + got + ", wanted " + want); } }

    // the good case with argument i flipped (-1 = none)
    static string Ask(int i)
    {
        bool[] v = { true, true, false, true, false, false, true, true, false, true };
        if (i >= 0) v[i] = !v[i];
        return GhostReturnCore.Name(GhostReturnCore.Decide(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8], v[9]));
    }

    // a dead Sim parked in the NPC household (so "no household"), no tie: only its grave speaks
    static string Whose(bool found, bool moveable, bool own)
    {
        bool rec = CloudScopeCore.Record(true, found, moveable, own, false);
        int c = CloudScopeCore.Decide(false, true, false, false, false, true, false, false, false, false, rec);
        return CloudScopeCore.Name(c) + (CloudScopeCore.Household(c) ? "/household" : "/may-leave");
    }

    static int Main()
    {
        string[] want = { "ghost-off", "not-a-ghost", "player-grave", "no-grave", "grave-gone", "grave-carried", "grave-not-loaded",
                          "grave-has-other-ghost", "angry-ghost", "no-queue" };
        Eq(Ask(-1), "return", "good case");
        for (int i = 0; i < want.Length; i++) Eq(Ask(i), want[i], "condition " + i);
        Eq(GhostReturnCore.Name(99), "unknown", "unknown code");

        Eq(GhostReturnCore.IsGhost(true, false, false).ToString(), "True", "dead");
        Eq(GhostReturnCore.IsGhost(false, true, false).ToString(), "True", "death style only");
        Eq(GhostReturnCore.IsGhost(false, false, false).ToString(), "False", "living");
        Eq(GhostReturnCore.IsGhost(true, true, true).ToString(), "False", "playable ghost");

        Eq(Whose(true, false, true), "record/household", "player ghost in the NPC household, original household id is the player's");
        Eq(Whose(true, true, false), "record/household", "grave the player may move");
        Eq(Whose(false, false, false), "record/household", "no grave found");
        Eq(Whose(true, false, false), "no-hh/may-leave", "town ghost");

        Console.WriteLine("ghostreturn: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}
