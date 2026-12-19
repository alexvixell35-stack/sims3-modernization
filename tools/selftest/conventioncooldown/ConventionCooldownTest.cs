using System;
using Ts3Fixes;

// Offline checks of ConventionCooldownCore (mods/ts3fixes/src/ConventionCooldownCore.cs, docs/2155). EA (the flag always kept) as the mutant.
static class ConventionCooldownTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        const string cb = "CompletePsychicConventionCooldown";
        string[] none = new string[0];
        bool[] noneB = new bool[0];
        // EA: the flag stays true whatever alarms exist (mutant); fixed: stale only when no alarm of this career clears it
        Check(ConventionCooldownCore.Stale(true, true, none, noneB, cb), "flag set, owner has no alarms: stale");
        Check(!ConventionCooldownCore.Stale(true, true, new string[] { cb }, new bool[] { true }, cb), "own cooldown alarm pending: kept");
        Check(ConventionCooldownCore.Stale(true, true, new string[] { cb }, new bool[] { false }, cb), "same callback of another career only: stale");
        Check(ConventionCooldownCore.Stale(true, true, new string[] { "UpdateMood", "CompleteGameConventionCooldown" }, new bool[] { true, true }, cb), "other callbacks of this career only: stale");
        Check(!ConventionCooldownCore.Stale(true, true, new string[] { "UpdateMood", cb }, new bool[] { false, true }, cb), "own alarm among others: kept");
        Check(!ConventionCooldownCore.Stale(false, true, none, noneB, cb), "flag not set: nothing to clear");
        Check(!ConventionCooldownCore.Stale(true, false, none, noneB, cb), "owner Sim not instantiated: EA's flag");
        Check(!ConventionCooldownCore.Stale(true, true, null, noneB, cb), "alarms unreadable: EA's flag");
        Check(!ConventionCooldownCore.Stale(true, true, new string[] { cb }, noneB, cb), "length mismatch: EA's flag");
        Check(!ConventionCooldownCore.Stale(true, true, none, noneB, null), "no callback name: EA's flag");
        Console.WriteLine("conventioncooldown: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
