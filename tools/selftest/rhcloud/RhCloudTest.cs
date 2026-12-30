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
        Ok(R.Decide(false, true, 0, 0, 3, 0, false) == R.kOff, "off");
        Ok(R.Decide(true, true, 0, 0, 3, 0, false) == R.kCloud, "NPCs only: cloud");
        Ok(R.Decide(true, false, 0, 0, 3, 0, false) == R.kKeep, "unknown facts keep");
        Ok(R.Decide(true, true, 1, 0, 3, 0, false) == R.kKeep, "household Sim inside keeps");
        Ok(R.Decide(true, true, 0, 1, 3, 0, false) == R.kKeep, "map tag keeps");
        Ok(R.Decide(true, true, 0, 0, 0, 0, false) == R.kKeep, "no keep set keeps");
        Ok(R.Decide(true, true, 0, 0, 1, 0, false) == R.kCloud, "one kept object is a keep set");

        Ok(R.Decide(true, true, 0, 0, 3, 1, false) == R.kKeep, "a Sim at the door keeps");
        Ok(R.Decide(true, true, 0, 0, 3, 0, true) == R.kKeep, "an award ceremony keeps");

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

        // a re-census: what was made on a kept object since joins the keep set (any order, any depth), nothing else does
        Dictionary<ulong, bool> gk = new Dictionary<ulong, bool>(); gk[1] = true; gk[2] = false;
        List<ulong> gv = new List<ulong>(new ulong[] { 1, 2, 12, 11, 10, 20, 21 });   // 12 on 11 on 1; 10 on 2; 20 loose; 21 on 20
        Converter<ulong, ulong> gp = o => o == 12 ? 11UL : o == 11 ? 1UL : o == 10 ? 2UL : o == 21 ? 20UL : 0UL;
        Ok(R.Grow(gv, gk, gp) == 3 && gk[11] && gk[12] && !gk[10] && !gk.ContainsKey(20) && !gk.ContainsKey(21), "grow: late children of kept objects");
        Ok(R.Trim(gv, gk) == 5 && gv.Count == 2 && gv[0] == 20 && gv[1] == 21, "grow + trim: no late child is left to destroy");
        OkSafe(() => R.Grow(gv, null, gp) == 0 && R.Grow(null, gk, gp) == 0, "grow null");

        // a port with a hull 1, its gangway 2 and a rabbit hole 5 with an effect 6 and an NPC 7
        var hs = new Dictionary<ulong, bool> { { 1, true }, { 2, true } };
        var hr = new Dictionary<ulong, bool> { { 5, true }, { 6, true }, { 7, false } };
        var hj = R.Join(hs, hr);
        Ok(hj.Count == 5 && hj[1] && hj[5] && !hj[7] && hs.Count == 2 && hr.Count == 3, "two keep sets: one union by id, neither set changed");
        Ok(R.Join(hs, null) == hs && R.Join(null, hr) == hr && R.Join(null, null) == null, "one keep set: that set");
        Ok(R.KeptNow(new List<ulong> { 1, 2, 5, 6, 7 }, o => hs.ContainsKey(o), hr).Count == 5, "page-in count: both sets");
        Ok(R.KeptNow(new List<ulong> { 2, 5, 9 }, o => hs.ContainsKey(o), hr).Count == 2, "page-in count: the hull sailed, the effect ended, the NPC left; a foreign object is not kept");
        Ok(R.KeptNow(new List<ulong> { 1, 5 }, o => true, hr).Count == 2 && R.KeptNow(new List<ulong> { 1, 5 }, o => o == 1, null).Count == 1, "page-in count: an id in both sets counts once; no rabbit hole");

        // rabbit hole 0, the NPC inside 1 (parented to it), its phone 2, a slotted child 3 of the hole
        int[] cp = new int[] { -1, 0, 1, 0 }; bool[] cs = new bool[] { false, true, false, false };
        Ok(R.Content(cp, cs, 0) && !R.Content(cp, cs, 1) && !R.Content(cp, cs, 2) && R.Content(cp, cs, 3), "kept NPC and what it carries are no lot content");

        // compare: the live hole's effect and the kept NPC are out, the hole itself and paged content stay in
        Dictionary<ulong, bool> ck = new Dictionary<ulong, bool>(); ck[0xA] = true; ck[0xB] = false;
        List<string> cl = R.Compared(new List<string>(new string[] { "000000000000000A:Hole", "FX000000000000000A.1:x", "000000000000000B:Sim", "000000000000000C:Chair", "FX000000000000000C.1:x", "odd" }), ck);
        Ok(cl.Count == 4 && cl[0] == "000000000000000A:Hole" && cl[1] == "000000000000000C:Chair" && cl[2] == "FX000000000000000C.1:x" && cl[3] == "odd", "compared census lines");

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

        // docs/1003 sec. 12: placeholders 5 and 6 go, the kept 7 is never on the destroy list
        List<ulong> ens = new List<ulong> { 5, 7, 6 };
        Ok(R.Spare(ens, o => o, o => o == 7) == 1 && ens.Count == 2 && ens[0] == 5 && ens[1] == 6, "destroy list: a kept live object leaves it, placeholders stay on it");

        Console.WriteLine("rhcloud rules: " + sPass + " pass, " + sFail + " fail");
        return sFail == 0 ? 0 : 1;
    }
}
