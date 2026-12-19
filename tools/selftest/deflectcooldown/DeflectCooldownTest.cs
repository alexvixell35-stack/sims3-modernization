using System;
using Ts3Fixes;

// Offline checks of DeflectCooldownCore (mods/ts3fixes/src/DeflectCooldownCore.cs, docs/2163). EA (the handle always kept) as the mutant.
static class DeflectCooldownTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        const string cb = "RemoveDeflectScandalCooldown";
        string[] none = new string[0];
        bool[] noneB = new bool[0];
        // EA: a set handle blocks Deflect Scandal whatever the alarm table holds (mutant); fixed: stale only when no timer under it resets it
        Check(DeflectCooldownCore.Stale(true, true, none, noneB, cb), "handle set, no timer under it: stale");
        Check(!DeflectCooldownCore.Stale(true, true, new string[] { cb }, new bool[] { true }, cb), "own cooldown alarm pending: kept");
        Check(DeflectCooldownCore.Stale(true, true, new string[] { cb }, new bool[] { false }, cb), "same callback of another manager: stale");
        Check(DeflectCooldownCore.Stale(true, true, new string[] { "TurnOffLights" }, new bool[] { false }, cb), "handle reused by an unrelated alarm: stale");
        Check(!DeflectCooldownCore.Stale(true, true, new string[] { "TurnOffLights", cb }, new bool[] { false, true }, cb), "own alarm among others: kept");
        Check(!DeflectCooldownCore.Stale(false, true, none, noneB, cb), "handle not set: nothing to reset");
        Check(!DeflectCooldownCore.Stale(true, false, none, noneB, cb), "alarm table unreadable: EA's handle");
        Check(!DeflectCooldownCore.Stale(true, true, null, noneB, cb), "callbacks unreadable: EA's handle");
        Check(!DeflectCooldownCore.Stale(true, true, new string[] { cb }, noneB, cb), "length mismatch: EA's handle");
        Check(!DeflectCooldownCore.Stale(true, true, none, noneB, null), "no callback name: EA's handle");
        Console.WriteLine("deflectcooldown: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
