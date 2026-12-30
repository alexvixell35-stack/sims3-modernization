using System;
using Ts3Fixes;
using C = Ts3Fixes.NraasCompatCore;
using R = Ts3Fixes.CompatResolveCore;

// Offline self-check of the NRaas compat shims (mods/ts3fixes/src/NraasCompatCore.cs, docs/386 L2-L4): every decision exhaustive
// over its inputs (off, household / unknown scope, not far / not clouded = the mod's own body), and the two CompatResolve rows
// (mod absent = no target loaded = no hook; mod loaded = one hook slot each).
static class NraasCompatTest
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        bool[] tf = { false, true };
        foreach (bool on in tf) foreach (bool player in tf) foreach (bool parked in tf)
            Check(C.StuckSkip(on, player, parked) == (on && !player && parked), "StuckSkip " + on + "," + player + "," + parked);
        Check(!C.StuckSkip(true, true, true), "household parked Sim: the mod's reset (exempt)");
        foreach (bool stub in tf) foreach (bool shim in tf)
            Check(C.RecoverGate(stub, shim) == (stub || shim), "RecoverGate " + stub + "," + shim);
        foreach (bool on in tf) foreach (bool cl in tf) foreach (bool pl in tf)
            Check(C.InspectPass(on, cl, pl) == (on && cl && !pl), "InspectPass " + on + "," + cl + "," + pl);

        // CompatResolve rows: absent mod = nothing to hook; each row has its hook slot
        int sr = -1, ip = -1;
        for (int i = 0; i < R.Targets.Length; i++)
        {
            if (R.Targets[i].Kind == R.StuckReset) sr = i;
            if (R.Targets[i].Kind == R.InspectPass) ip = i;
        }
        Check(sr >= 0 && R.Targets[sr].Asm == "NRaasOverwatch" && R.Targets[sr].Fix == "overwatchshim" && R.Targets[sr].Type == "NRaas.OverwatchSpace.Alarms.StuckCheck+ResetTask", "StuckReset row");
        Check(ip >= 0 && R.Targets[ip].Asm == "NRaasStoryProgression" && R.Targets[ip].Fix == "storyprogressionshim" && R.Targets[ip].Method == "PassesHomeInspection", "InspectPass row");
        Check(R.Slots.Length == R.InspectPass + 1, "Slots has a row per kind");
        if (sr >= 0) Check(R.Slot(R.Targets, sr) == 0, "StuckReset slot 0");
        if (ip >= 0) Check(R.Slot(R.Targets, ip) == 0, "InspectPass slot 0");
        bool none = true;
        foreach (int i in R.Loaded(R.Targets, new string[] { "mscorlib", "Sims3GameplaySystems" })) if (i == sr || i == ip) none = false;
        Check(none, "mods absent: no shim target loaded (no-op)");
        bool both = false, ow = false;
        foreach (int i in R.Loaded(R.Targets, new string[] { "NRaasOverwatch", "NRaasStoryProgression" })) { if (i == sr) ow = true; if (i == ip) both = ow; }
        Check(ow && both, "mods loaded: both rows found");

        Console.WriteLine(fails == 0 ? "nraascompat: PASS" : "nraascompat: " + fails + " FAIL");
        return fails == 0 ? 0 : 1;
    }
}
