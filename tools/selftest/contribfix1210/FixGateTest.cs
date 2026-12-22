using System;
using Ts3Fixes;

// Offline self-check of FixGateCore (2026-12-10 contributor-PR fixes): the household gate of caps and cached answers
// (#901 safespotradius, #908 shorememo) and the guard that keeps an exception out of EA's event (#857 castcolornow).
static class FixGateTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        // exempt = Fixes.HouseholdExempt(sim): household, selected and unknown-scope Sims are true
        Check(FixGateCore.Cap(true, false), "switch on, NPC: cap applies");
        Check(!FixGateCore.Cap(true, true), "switch on, household/selected/unknown: EA's own behaviour");
        Check(!FixGateCore.Cap(false, false), "switch off, NPC: nothing changes");
        Check(!FixGateCore.Cap(false, true), "switch off, household: nothing changes");

        var tab = new System.Collections.Generic.Dictionary<ulong, string>();
        tab[1] = "a"; tab[2] = "b";
        Check(FixGateCore.Forget(tab) == 2 && tab.Count == 0, "Forget drops every entry (world load / quit leak clears)");
        Check(FixGateCore.Forget<ulong, string>(null) == 0, "Forget of a missing table is a no-op");

        int errors = 0, ran = 0;
        Check(FixGateCore.Guard(delegate { ran++; }, delegate { errors++; }) && ran == 1 && errors == 0, "body ran, no error counted");
        bool escaped = false, ret = true;
        try { ret = FixGateCore.Guard(delegate { throw new InvalidOperationException("ApplyColor"); }, delegate { errors++; }); }
        catch (Exception) { escaped = true; }
        Check(!escaped, "an exception in the body never escapes (#857)");
        Check(!ret && errors == 1, "the failed body reports false and counts once");
        escaped = false;
        try { FixGateCore.Guard(delegate { throw new NullReferenceException(); }, null); } catch (Exception) { escaped = true; }
        Check(!escaped, "no error callback: still no escape");

        Console.WriteLine(sFails == 0 ? "contribfix1210 self-check: ok" : "contribfix1210 self-check: " + sFails + " failures");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
