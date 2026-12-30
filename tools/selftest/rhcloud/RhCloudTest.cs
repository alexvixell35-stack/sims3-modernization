// Offline self-check of the partial re-cloud rules (mods/ts3fixes/src/CloudedRhCloudCore.cs + CloudedCore.KeepPlan, docs/1003).
// Built and run by run.ts (also once per mutant: every mutant must make this exit non-zero).
using System;
using System.Collections.Generic;
using R = Ts3Fixes.CloudedRhCloudCore;
using C = Ts3Fixes.CloudedCore;

static class RhCloudTest
{
    static int sFail, sPass;
    static void Ok(bool c, string what) { if (c) sPass++; else { sFail++; Console.WriteLine("FAIL " + what); } }
    // a check whose code must not throw: a throw is a FAIL line, not a crash
    static void OkSafe(Func<bool> c, string what) { bool ok; try { ok = c(); } catch (Exception x) { ok = false; what += " (threw " + x.GetType().Name + ")"; } Ok(ok, what); }

    static int Main()
    {
        // decide: off keeps the old refusal; household / selected / unknown scope inside, a map tag, unknown facts or no keep set keep the lot
        Ok(R.Decide(false, true, 0, 0, 3, 0) == R.kOff, "off");
        Ok(R.Decide(true, true, 0, 0, 3, 0) == R.kCloud, "NPCs only: cloud");
        Ok(R.Decide(true, false, 0, 0, 3, 0) == R.kKeep, "unknown facts keep");
        Ok(R.Decide(true, true, 1, 0, 3, 0) == R.kKeep, "household Sim inside keeps");
        Ok(R.Decide(true, true, 0, 1, 3, 0) == R.kKeep, "map tag keeps");
        Ok(R.Decide(true, true, 0, 0, 0, 0) == R.kKeep, "no keep set keeps");
        Ok(R.Decide(true, true, 0, 0, 1, 0) == R.kCloud, "one kept object is a keep set");

        Ok(R.Decide(true, true, 0, 0, 3, 1) == R.kKeep, "a Sim at the door keeps");

        // hidden: an NPC on the users list at the hide position, switch on; the walk-out; the churn counter
        Ok(R.Hidden(true, false, true, 0.24f), "hidden NPC");
        Ok(!R.Hidden(true, false, true, 0.26f), "at the door slot: visible");
        Ok(!R.Hidden(true, true, true, 0f), "household, selected or unknown scope is never hidden");
        Ok(!R.Hidden(true, false, false, 0f), "not on the users list");
        Ok(!R.Hidden(false, false, true, 0f), "switch off: every Sim counts");
        Ok(!R.SimsOn(2, 0, false), "scan: hidden NPCs only, no Sim on the lot");
        Ok(!R.SimsOn(0, 2, false), "page-out: the kept NPCs left the Sim list, no Sim on the lot");
        Ok(R.SimsOn(2, 0, true) && R.SimsOn(0, 2, true), "any other Sim on the lot counts");
        Ok(R.SimsOn(0, 0, false), "no hidden NPC explains EA's count: it stands");
        Ok(R.StaysInside(true, false, false), "trigger pre-check: a hidden worker does not hold the lot");
        Ok(R.StaysInside(true, true, true), "trigger commit: a worker of the keep set does not hold the lot");
        Ok(!R.StaysInside(true, true, false), "trigger commit: an NPC that went in after the keep set holds it");
        Ok(!R.StaysInside(false, false, false) && !R.StaysInside(false, true, true), "trigger: a Sim that is not hidden now holds the lot");
        Ok(!R.StaysInside(R.Hidden(true, true, true, 0f), false, false), "trigger: a household member at work inside holds the lot");
        Ok(R.ExitPagesIn(true, true, false) && R.ExitPagesIn(true, false, true), "walk-out: household or seen pages in");
        Ok(!R.ExitPagesIn(true, false, false) && !R.ExitPagesIn(false, true, true), "walk-out: unseen NPC waits for the scan; live lot: nothing");
        Ok(R.InForSim("must-load: on", "on", "refers") && R.InForSim("must-load: refers", "on", "refers"), "page-in for a Sim");
        OkSafe(() => !R.InForSim("savecomplete", "on", "refers") && !R.InForSim(null, "on", "refers"), "page-in for another cause");

        // trim: kept ids leave the vector, the rest keep their order
        List<ulong> v = new List<ulong>(new ulong[] { 1, 2, 3, 4, 5 });
        Dictionary<ulong, bool> keep = new Dictionary<ulong, bool>(); keep[2] = true; keep[4] = true; keep[9] = true;
        Ok(R.Trim(v, keep) == 2 && v.Count == 3 && v[0] == 1 && v[1] == 3 && v[2] == 5, "trim kept ids");
        Ok(R.Trim(v, keep) == 0 && v.Count == 3, "trim twice is a no-op");
        OkSafe(() => R.Trim(v, null) == 0 && R.Trim(null, keep) == 0 && R.Trim(v, new Dictionary<ulong, bool>()) == 0 && v.Count == 3, "trim null / empty");

        // left after the drop: live kept objects are expected, anything else still fails the drop
        Ok(R.Left(0, 0) == 0, "left: empty lot");
        Ok(R.Left(3, 3) == 0, "left: only kept");
        Ok(R.Left(4, 3) == 1, "left: one leftover beside kept");
        Ok(R.Left(2, 0) == 2, "left: no keep");
        Ok(R.Left(1, 3) == 1, "left: fewer on the lot than kept (a kept object died): counted, never negative");

        // keep plan by type: rabbit hole 0 + its slotted child 1 + door jig 2 kept, the rest pages; a parent off the lot refuses
        bool[] pins = new bool[5];
        bool[] k = C.KeepPlan(new int[] { -1, 0, -1, -1, 3 }, new bool[] { true, false, true, false, false }, pins);
        Ok(k != null && k[0] && k[1] && k[2] && !k[3] && !k[4], "keep plan: rabbit hole + child + jig");
        bool[] nj = C.KeepPlan(new int[] { -1, -1 }, new bool[] { true, false }, new bool[2]);
        Ok(nj != null && nj[0] && !nj[1], "keep plan: rabbit hole without a jig (its jig is gone)");
        Ok(C.KeepPlan(new int[] { -2, -1 }, new bool[] { true, false }, new bool[2]) == null, "keep plan: kept object parented off the lot");
        Ok(C.KeepPlan(new int[] { -1 }, new bool[] { true }, new bool[1]) == null, "keep plan: whole lot kept = no partial page-out");
        Ok(C.KeepPlan(new int[] { -1, -1 }, new bool[] { false, false }, new bool[2]) == null, "keep plan: no rabbit hole");

        Console.WriteLine("rhcloud rules: " + sPass + " pass, " + sFail + " fail");
        return sFail == 0 ? 0 : 1;
    }
}
