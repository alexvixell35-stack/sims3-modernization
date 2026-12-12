// Usage: node tools/selftest/doorstopstep/run.ts  (compiles this with DoorStopStepCore.cs)
// Offline self-check of the docs/2009 doorstopstep rules: which walk ends mark (in a door's portal, short of the goal),
// what a marked Sim does at its phone use or idle (moved, stale, out of the portal, privacy, scope, sync, posture, cooldown,
// a player's order, an object's slot), and where the step may end (beyond the lane's ends, clear of every lane end, no Sim,
// no crib, a short walk); and hand mutants of each rule, each of which must fail a check. Exit 1 on failure.
using System;
using Ts3Fixes;

static class DoorStopStepTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

    delegate bool PortalFn(float px, float py, float pz, float ax, float ay, float az, float bx, float by, float bz);
    delegate bool MarkFn(bool inPortal, float goalDist);
    delegate int DecideFn(float age, float moved, bool inPortal, bool routing, bool privacy, bool household, bool hhOn, bool synced, bool standing, float since, bool order);
    delegate int AtObjFn(int step, bool hasIa, bool targetSim, bool inInventory);
    delegate bool SpotFn(bool sameLot, float nearest, bool simNear, bool crib, bool routable);
    delegate bool WalkFn(float len);

    const int St = DoorStopStepCore.kStep, Ord = DoorStopStepCore.kStepOrder;

    // a door along x: lane ends at x = -0.6 and x = 0.6, z = 0, floor y = 0
    static int PortalChecks(PortalFn f, bool loud)
    {
        int n = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { n++; if (loud) Console.WriteLine("FAIL: " + w); } };
        ck(f(0.1f, 0f, 0.05f, -0.6f, 0f, 0f, 0.6f, 0f, 0f), "the player log's case: 0.1 m from the door's middle is in the portal");
        ck(f(0.6f, 0f, 0.45f, -0.6f, 0f, 0f, 0.6f, 0f, 0f), "0.45 m beside a lane end is in the portal");
        ck(f(1.05f, 0f, 0f, -0.6f, 0f, 0f, 0.6f, 0f, 0f), "0.45 m beyond a lane end, on the lane's line, is in the portal");
        ck(!f(1.2f, 0f, 0f, -0.6f, 0f, 0f, 0.6f, 0f, 0f), "0.6 m beyond a lane end is out of the portal");
        ck(!f(0f, 0f, 0.6f, -0.6f, 0f, 0f, 0.6f, 0f, 0f), "0.6 m beside the door's middle (along the wall) is out of the portal");
        ck(!f(0f, 3f, 0f, -0.6f, 0f, 0f, 0.6f, 0f, 0f), "the same spot a floor up is out of the portal");
        ck(f(0f, 1f, 0f, -0.6f, 0f, 0f, 0.6f, 0f, 0f), "1 m above the floor (a foundation step) is still that floor");
        return n;
    }

    static int MarkChecks(MarkFn f, bool loud)
    {
        int n = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { n++; if (loud) Console.WriteLine("FAIL: " + w); } };
        ck(f(true, 16.9f), "player log case: in the portal, 16.9 m short of the goal: marked");
        ck(f(true, 0.5f), "0.5 m short: marked");
        ck(!f(true, 0.3f), "a walk whose goal is the door spot itself (0.3 m): no mark");
        ck(!f(false, 16.9f), "short of the goal but not in a portal: no mark");
        ck(!f(true, -1f), "goal unknown: no mark");
        return n;
    }

    static int DecideChecks(DecideFn d, bool loud)
    {
        int n = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { n++; if (loud) Console.WriteLine("FAIL: " + w); } };
        // age, moved, inPortal, routing, privacy, household, hhOn, synced, standing, since, order
        ck(d(1f, 0f, true, false, false, false, false, false, true, -1f, false) == St, "an NPC still on its stop spot in the portal steps");
        ck(d(1f, 0f, true, false, false, true, true, false, true, -1f, false) == St, "a household Sim steps with doorstopstephh");
        ck(d(1f, 0f, true, false, false, true, false, false, true, -1f, false) == DoorStopStepCore.kExempt, "household without doorstopstephh: exempt");
        ck(d(1f, 0f, true, false, false, true, true, false, true, -1f, true) == Ord, "a player's order: steps, counted apart, the order runs after");
        ck(d(61f, 0f, true, false, false, false, false, false, true, -1f, false) == DoorStopStepCore.kStale, "a mark older than 60 sim-min is stale");
        ck(d(-1f, 0f, true, false, false, false, false, false, true, -1f, false) == DoorStopStepCore.kStale, "a mark from the future (clock reset) is stale");
        ck(d(1f, 0.3f, true, false, false, false, false, false, true, -1f, false) == DoorStopStepCore.kMoved, "moved 0.3 m since the walk stopped: dropped");
        ck(d(1f, 0.1f, true, false, false, false, false, false, true, -1f, false) == St, "0.1 m (an idle's sway) is still the spot");
        ck(d(1f, 0f, false, false, false, false, false, false, true, -1f, false) == DoorStopStepCore.kOutside, "no longer in a portal: dropped");
        ck(d(1f, 0f, true, true, false, false, false, false, true, -1f, false) == DoorStopStepCore.kRouting, "walking: kept");
        ck(d(1f, 0f, true, false, true, false, false, false, true, -1f, false) == DoorStopStepCore.kPrivacy, "the Sim of a privacy situation: kept");
        ck(d(1f, 0f, true, false, false, false, false, true, true, -1f, false) == DoorStopStepCore.kSynced, "synced to another Sim: kept");
        ck(d(1f, 0f, true, false, false, false, false, false, false, -1f, false) == DoorStopStepCore.kPosture, "not standing: kept");
        ck(d(1f, 0f, true, false, false, false, false, false, true, 2f, false) == DoorStopStepCore.kCooldown, "stepped 2 sim-min ago: kept");
        ck(d(1f, 0f, true, false, false, false, false, false, true, 6f, false) == St, "stepped 6 sim-min ago: steps again");
        ck(d(1f, 0f, true, false, true, true, false, false, true, -1f, false) == DoorStopStepCore.kPrivacy, "privacy before scope");
        return n;
    }

    static int AtObjChecks(AtObjFn f, bool loud)
    {
        int n = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { n++; if (loud) Console.WriteLine("FAIL: " + w); } };
        ck(f(St, false, false, false) == St, "no interaction: steps");
        ck(f(St, true, false, true) == St, "a phone (inventory target): steps");
        ck(f(Ord, true, true, false) == Ord, "a Sim target (a chat's wait): steps");
        ck(f(St, true, false, false) == DoorStopStepCore.kAtObject, "an object's slot (a sink): kept");
        ck(f(Ord, true, false, false) == DoorStopStepCore.kAtObject, "an order at an object's slot: kept");
        ck(f(DoorStopStepCore.kPrivacy, true, false, false) == DoorStopStepCore.kPrivacy, "another answer is kept as it is");
        return n;
    }

    static int SpotChecks(SpotFn s, WalkFn w, bool loud)
    {
        int n = 0;
        Action<bool, string> ck = (ok, m) => { if (!ok) { n++; if (loud) Console.WriteLine("FAIL: " + m); } };
        ck(s(true, 0.8f, false, false, true), "a clear spot is taken");
        ck(!s(false, 0.8f, false, false, true), "off the lot: no");
        ck(!s(true, 0.7f, false, false, true), "0.7 m from a lane end: no");
        ck(!s(true, 0.8f, true, false, true), "a Sim within 0.5 m: no");
        ck(!s(true, 0.8f, false, true, true), "a crib near: no");
        ck(!s(true, 0.8f, false, false, false), "not routable: no");
        ck(w(1.8f) && w(0f), "a walk up to 2 m is taken");
        ck(!w(2.5f), "a 2.5 m walk (round furniture or through the house) is not");
        ck(!w(-1f), "no length: no");
        return n;
    }

    static void CandidateChecks()
    {
        // lane ends A (-0.6, 0) and B (0.6, 0); a Sim at (0.2, 0.1) is nearer B: B's spots first
        float x, z;
        Check(DoorStopStepCore.Candidate(0, 0.2f, 0.1f, -0.6f, 0f, 0.6f, 0f, out x, out z) && Math.Abs(x - 1.4f) < 1e-4f && Math.Abs(z) < 1e-4f, "first spot: 0.8 m beyond the nearer end (B)");
        Check(DoorStopStepCore.Candidate(5, 0.2f, 0.1f, -0.6f, 0f, 0.6f, 0f, out x, out z) && Math.Abs(x + 1.4f) < 1e-4f, "sixth spot: 0.8 m beyond the far end (A)");
        Check(DoorStopStepCore.Candidate(0, -0.3f, 0f, -0.6f, 0f, 0.6f, 0f, out x, out z) && Math.Abs(x + 1.4f) < 1e-4f, "a Sim nearer A: A's spot first");
        Check(DoorStopStepCore.Candidate(2, 0.2f, 0f, -0.6f, 0f, 0.6f, 0f, out x, out z) && Math.Abs(x - 1.6f) < 1e-4f && Math.Abs(Math.Abs(z) - 0.45f) < 1e-4f, "third spot: 1 m out, 0.45 m aside");
        bool allClear = true;
        for (int i = 0; i < DoorStopStepCore.kCount; i++)
        {
            Check(DoorStopStepCore.Candidate(i, 0f, 0f, -0.6f, 0f, 0.6f, 0f, out x, out z), "candidate " + i + " exists");
            float da = (float)Math.Sqrt((x + 0.6f) * (x + 0.6f) + z * z), db = (float)Math.Sqrt((x - 0.6f) * (x - 0.6f) + z * z);
            if (Math.Min(da, db) < DoorStopStepCore.kSpotClear) allClear = false;
            if (DoorStopStepCore.InPortal(x, 0f, z, -0.6f, 0f, 0f, 0.6f, 0f, 0f)) allClear = false;
        }
        Check(allClear, "every candidate keeps 0.75 m from both lane ends and lies out of the portal");
        Check(!DoorStopStepCore.Candidate(DoorStopStepCore.kCount, 0f, 0f, -0.6f, 0f, 0.6f, 0f, out x, out z), "no candidate past the list");
        Check(!DoorStopStepCore.Candidate(0, 0f, 0f, 0f, 0f, 0f, 0f, out x, out z), "a lane with one point has no candidate");
    }

    static void Main()
    {
        Check(PortalChecks(DoorStopStepCore.InPortal, true) == 0, "portal rule");
        Check(MarkChecks(DoorStopStepCore.MarkDue, true) == 0, "mark rule");
        Check(DecideChecks(DoorStopStepCore.Decide, true) == 0, "decide rule");
        Check(AtObjChecks(DoorStopStepCore.AtObject, true) == 0, "object rule");
        Check(SpotChecks(DoorStopStepCore.SpotOk, DoorStopStepCore.WalkOk, true) == 0, "spot rule");
        CandidateChecks();

        PortalFn[] mp = {
            (px, py, pz, ax, ay, az, bx, by, bz) => Math.Abs(py - ay) <= 1.5f && Math.Sqrt((px - ax) * (px - ax) + (pz - az) * (pz - az)) <= 0.5f,  // lane ends only, not the middle
            (px, py, pz, ax, ay, az, bx, by, bz) => DoorStopStepCore.SegDist(px, pz, ax, az, bx, bz) <= 0.5f,                                     // any floor
            (px, py, pz, ax, ay, az, bx, by, bz) => Math.Abs(py - ay) <= 1.5f && DoorStopStepCore.SegDist(px, pz, ax, az, bx, bz) <= 0.7f,        // footprint too wide
        };
        MarkFn[] mm = { (p, g) => p, (p, g) => g >= 0.5f, (p, g) => p && g >= 0f };
        DecideFn[] md = {
            (a, m, p, r, pv, h, hh, sy, s, si, o) => DoorStopStepCore.Decide(a, m, p, r, pv, false, hh, sy, s, si, o),          // household ignored
            (a, m, p, r, pv, h, hh, sy, s, si, o) => DoorStopStepCore.Decide(a, 0f, p, r, pv, h, hh, sy, s, si, o),             // moved ignored
            (a, m, p, r, pv, h, hh, sy, s, si, o) => DoorStopStepCore.Decide(a, m, p, r, false, h, hh, sy, s, si, o),           // privacy ignored
            (a, m, p, r, pv, h, hh, sy, s, si, o) => DoorStopStepCore.Decide(a, m, p, r, pv, h, hh, false, s, si, o),           // sync ignored
            (a, m, p, r, pv, h, hh, sy, s, si, o) => DoorStopStepCore.Decide(a, m, p, r, pv, h, hh, sy, s, -1f, o),             // no cooldown
            (a, m, p, r, pv, h, hh, sy, s, si, o) => DoorStopStepCore.Decide(a, m, true, r, pv, h, hh, sy, s, si, o),           // portal ignored
            (a, m, p, r, pv, h, hh, sy, s, si, o) => DoorStopStepCore.Decide(a, m, p, r, pv, h, hh, sy, s, si, false),          // order not told apart
            (a, m, p, r, pv, h, hh, sy, s, si, o) => DoorStopStepCore.Decide(0f, m, p, r, pv, h, hh, sy, s, si, o),             // no stale mark
            (a, m, p, r, pv, h, hh, sy, s, si, o) => DoorStopStepCore.Decide(a, m, p, false, pv, h, hh, sy, true, si, o),       // routing and posture ignored
        };
        AtObjFn[] ma = { (st, h, t, i) => st, (st, h, t, i) => DoorStopStepCore.AtObject(st, h, t, false), (st, h, t, i) => h ? DoorStopStepCore.kAtObject : st };
        SpotFn[] ms = {
            (l, ne, sn, cr, ro) => l && !sn && !cr && ro,                 // lane ends ignored
            (l, ne, sn, cr, ro) => l && ne >= 0.75f && !cr && ro,         // Sims ignored
            (l, ne, sn, cr, ro) => ne >= 0.75f && !sn && !cr && ro,       // lot ignored
            (l, ne, sn, cr, ro) => l && ne >= 0.75f && !sn && ro,         // crib ignored
        };
        WalkFn[] mw = { len => len >= 0f, len => len <= 2f, len => len >= 0f && len <= 3f };
        int caught = 0, total = mp.Length + mm.Length + md.Length + ma.Length + ms.Length + mw.Length;
        for (int i = 0; i < mp.Length; i++) if (PortalChecks(mp[i], false) > 0) caught++; else Console.WriteLine("FAIL: portal mutant " + i + " not caught");
        for (int i = 0; i < mm.Length; i++) if (MarkChecks(mm[i], false) > 0) caught++; else Console.WriteLine("FAIL: mark mutant " + i + " not caught");
        for (int i = 0; i < md.Length; i++) if (DecideChecks(md[i], false) > 0) caught++; else Console.WriteLine("FAIL: decide mutant " + i + " not caught");
        for (int i = 0; i < ma.Length; i++) if (AtObjChecks(ma[i], false) > 0) caught++; else Console.WriteLine("FAIL: object mutant " + i + " not caught");
        for (int i = 0; i < ms.Length; i++) if (SpotChecks(ms[i], DoorStopStepCore.WalkOk, false) > 0) caught++; else Console.WriteLine("FAIL: spot mutant " + i + " not caught");
        for (int i = 0; i < mw.Length; i++) if (SpotChecks(DoorStopStepCore.SpotOk, mw[i], false) > 0) caught++; else Console.WriteLine("FAIL: walk mutant " + i + " not caught");
        Check(caught == total, "all " + total + " hand mutants caught");
        Console.WriteLine("doorstopstep: " + caught + " of " + total + " hand mutants caught");
        Console.WriteLine(sFails == 0 ? "doorstopstep selftest: PASS" : "doorstopstep selftest: FAIL (" + sFails + ")");
        if (sFails > 0) Environment.Exit(1);
    }
}
