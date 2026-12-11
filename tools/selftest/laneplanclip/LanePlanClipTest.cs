// Usage: node tools/selftest/laneplanclip/run.ts  (compiles this with LanePlanClipCore.cs)
// Offline self-check of the docs/704 laneplanclip rules: which failed plans clip (18, a lane holder, no lock, no privacy,
// scope, compare mode, cooldown), which Sims are ignored, where the walk may end, what follows the walk; and hand mutants of
// each rule, each of which must fail a check. Exit 1 on failure.
using System;
using Ts3Fixes;

static class LanePlanClipTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

    delegate int DecideFn(int type, int holders, bool doorLock, bool privacy, bool human, bool player, bool on, bool hhOn, float sinceFail);
    delegate bool HolderFn(bool self, bool walking, int taken);
    delegate bool EndFn(bool planned, bool onSim, bool crib);
    delegate int AfterFn(bool walked, bool onSim);

    const int k18 = LanePlanClipCore.kPortalLocked, Go = LanePlanClipCore.kGo;

    static int DecideChecks(DecideFn d, bool loud)
    {
        int f = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { f++; if (loud) Console.WriteLine("FAIL: " + w); } };
        // the player log's case: an NPC walker and the household's orders (with hh), the phone holder on the lane end
        ck(d(k18, 1, false, false, true, false, true, false, -1f) == Go, "an NPC's portal-locked plan with a lane holder and no lock clips");
        ck(d(k18, 1, false, false, true, true, true, true, -1f) == Go, "a household walker (player's order) clips with laneplancliphh");
        ck(d(k18, 3, false, false, true, false, true, false, 5f) == Go, "three holders, an old failure: clips");
        ck(d(k18, 1, false, false, true, false, true, false, LanePlanClipCore.kRetryMin) == Go, "the cooldown ends");
        // controls
        ck(d(16, 1, false, false, true, false, true, false, -1f) == LanePlanClipCore.kNotCase, "no path (16) is not this case");
        ck(d(10, 1, false, false, true, false, true, false, -1f) == LanePlanClipCore.kNotCase, "no destination (10) is not this case");
        ck(d(k18, 0, false, false, true, false, true, false, -1f) == LanePlanClipCore.kNotCase, "no Sim on a lane end: not this case");
        ck(d(k18, 1, true, false, true, false, true, false, -1f) == LanePlanClipCore.kLocked, "a door locked to it: never clipped");
        ck(d(k18, 1, true, true, true, true, true, true, -1f) == LanePlanClipCore.kLocked, "a lock is read before anything else");
        ck(d(k18, 1, false, true, true, false, true, false, -1f) == LanePlanClipCore.kPrivacy, "a privacy situation that holds: never clipped");
        ck(d(k18, 1, false, true, true, true, false, false, -1f) == LanePlanClipCore.kPrivacy, "privacy is read before scope and the switch");
        ck(d(k18, 1, false, false, true, true, true, false, -1f) == LanePlanClipCore.kExempt, "household without laneplancliphh: exempt");
        ck(d(k18, 1, false, false, true, true, false, true, -1f) == LanePlanClipCore.kWould, "laneplancliphh alone does nothing (needs the base): compare mode");
        ck(d(k18, 1, false, false, false, false, true, false, -1f) == LanePlanClipCore.kExempt, "a pet: exempt");
        ck(d(k18, 1, false, false, true, false, false, false, -1f) == LanePlanClipCore.kWould, "switch off: would clip");
        ck(d(k18, 1, false, false, true, false, true, false, 0f) == LanePlanClipCore.kCooling, "a failed clip plan just now: cooling");
        ck(d(k18, 1, false, false, true, false, true, false, 0.9f) == LanePlanClipCore.kCooling, "a failed clip plan under a minute ago: cooling");
        return f;
    }

    static int HolderChecks(HolderFn h, bool loud)
    {
        int f = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { f++; if (loud) Console.WriteLine("FAIL: " + w); } };
        ck(h(false, false, 0), "a standing Sim on the lane end is ignored by the plan");
        ck(h(false, false, LanePlanClipCore.kMaxHolders - 1), "up to the cap");
        ck(!h(true, false, 0), "the walker itself is not a holder");
        ck(!h(false, true, 0), "a walking Sim passes (the door's rule skips routing Sims)");
        ck(!h(false, false, LanePlanClipCore.kMaxHolders), "never more than the cap");
        return f;
    }

    static int EndChecks(EndFn e, bool loud)
    {
        int f = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { f++; if (loud) Console.WriteLine("FAIL: " + w); } };
        ck(e(true, false, false), "a plan ending free is walked");
        ck(!e(false, false, false), "no plan: nothing walked");
        ck(!e(true, true, false), "the walk may not end on a Sim");
        ck(!e(true, false, true), "the walk may not end in a crib");
        return f;
    }

    static int AfterChecks(AfterFn a, bool loud)
    {
        int f = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { f++; if (loud) Console.WriteLine("FAIL: " + w); } };
        ck(a(true, false) == LanePlanClipCore.kArrived, "arrived free");
        ck(a(true, true) == LanePlanClipCore.kStepOff, "a Sim came where it ended: a step off");
        ck(a(false, false) == LanePlanClipCore.kStopped, "a stopped walk keeps the game's answer");
        ck(a(false, true) == LanePlanClipCore.kStopped, "a stopped walk is not stepped");
        return f;
    }

    delegate int PrivRoomFn(bool goalKnown, bool goalLot, int goalRoom);
    delegate int ToHolderFn(int step, bool targetIsHolder);

    // docs/704 §7 (combo1211g IP, Collins): every bath was in room 6; 14 of 17 cases at the 9>15 door were kept for that
    // privacy although no walk went into room 6. Only the goal room's privacy counts (EA's handler locks RoomTo only).
    static int PrivacyChecks(PrivRoomFn pr, bool loud)
    {
        int f = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { f++; if (loud) Console.WriteLine("FAIL: " + w); } };
        ck(!LanePlanClipCore.ReadsPrivacy(pr(true, true, 15), 6), "a bath in room 6 does not lock a walk into room 15");
        ck(LanePlanClipCore.ReadsPrivacy(pr(true, true, 15), 15), "a bath in the goal room 15 still locks it");
        ck(!LanePlanClipCore.ReadsPrivacy(pr(true, true, 13), 15), "a walk out of room 15 (goal room 13) is not locked by room 15's own privacy");
        ck(!LanePlanClipCore.ReadsPrivacy(pr(true, false, 15), 15), "another lot's room 15 is not the goal's room");
        ck(LanePlanClipCore.ReadsPrivacy(pr(false, true, -1), 6), "goal unknown: every room counts (as before)");
        ck(LanePlanClipCore.ReadsPrivacy(pr(true, true, -1), 6), "goal room unknown: every room counts");
        ck(LanePlanClipCore.ReadsPrivacy(pr(true, true, 0), 0) && !LanePlanClipCore.ReadsPrivacy(pr(true, true, 0), 6), "room 0 (outside) is a room");
        ck(LanePlanClipCore.ReadsPrivacy(LanePlanClipCore.kAnyRoom, 3), "kAnyRoom reads every room (tendclip)");
        ck(!LanePlanClipCore.ReadsPrivacy(LanePlanClipCore.kNoRoom, 3), "kNoRoom reads none");
        return f;
    }

    static int ToHolderChecks(ToHolderFn th, bool loud)
    {
        int f = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { f++; if (loud) Console.WriteLine("FAIL: " + w); } };
        ck(th(Go, true) == LanePlanClipCore.kToHolder, "a social to the partner waiting on the lane end: kept, no replan");
        ck(th(Go, false) == Go, "a walk past a holder to elsewhere: clips");
        ck(th(LanePlanClipCore.kLocked, true) == LanePlanClipCore.kLocked, "a lock is still named first");
        ck(th(LanePlanClipCore.kWould, true) == LanePlanClipCore.kWould, "compare mode still counts would");
        ck(th(LanePlanClipCore.kExempt, false) == LanePlanClipCore.kExempt, "scope unchanged");
        return f;
    }

    static void Main()
    {
        Check(PrivacyChecks(LanePlanClipCore.PrivacyRoom, true) == 0, "PrivacyRoom");
        Check(ToHolderChecks(LanePlanClipCore.ToHolder, true) == 0, "ToHolder");
        Check(DecideChecks(LanePlanClipCore.Decide, true) == 0, "Decide");
        Check(HolderChecks(LanePlanClipCore.Holder, true) == 0, "Holder");
        Check(EndChecks(LanePlanClipCore.EndOk, true) == 0, "EndOk");
        Check(AfterChecks(LanePlanClipCore.After, true) == 0, "After");

        // hand mutants: each one guard dropped, loosened or reordered
        DecideFn[] md = {
            (t, n, l, p, hu, pl, on, hh, s) => LanePlanClipCore.Decide(k18, n, l, p, hu, pl, on, hh, s),        // any failure taken as 18
            (t, n, l, p, hu, pl, on, hh, s) => LanePlanClipCore.Decide(t, 1, l, p, hu, pl, on, hh, s),          // no holder needed
            (t, n, l, p, hu, pl, on, hh, s) => LanePlanClipCore.Decide(t, n, false, p, hu, pl, on, hh, s),      // the player's lock bypassed
            (t, n, l, p, hu, pl, on, hh, s) => LanePlanClipCore.Decide(t, n, l, false, hu, pl, on, hh, s),      // privacy bypassed
            (t, n, l, p, hu, pl, on, hh, s) => LanePlanClipCore.Decide(t, n, l, p, hu, false, on, hh, s),       // household gate dropped
            (t, n, l, p, hu, pl, on, hh, s) => LanePlanClipCore.Decide(t, n, l, p, true, pl, on, hh, s),        // pets taken
            (t, n, l, p, hu, pl, on, hh, s) => LanePlanClipCore.Decide(t, n, l, p, hu, pl, on || hh, hh, s),    // hh without the base acts
            (t, n, l, p, hu, pl, on, hh, s) => LanePlanClipCore.Decide(t, n, l, p, hu, pl, true, hh, s),        // compare mode acts
            (t, n, l, p, hu, pl, on, hh, s) => LanePlanClipCore.Decide(t, n, l, p, hu, pl, on, hh, -1f),        // no cooldown (a replan loop)
            (t, n, l, p, hu, pl, on, hh, s) => { int r = LanePlanClipCore.Decide(t, n, l, p, hu, pl, on, hh, s);  // scope before the locks
                return (!hu || (pl && !hh)) && r != LanePlanClipCore.kNotCase ? LanePlanClipCore.kExempt : r; },
        };
        HolderFn[] mh = {
            (se, w, n) => !w && n < LanePlanClipCore.kMaxHolders,      // the walker ignores itself (no-op) / counted
            (se, w, n) => !se && n < LanePlanClipCore.kMaxHolders,     // walking Sims ignored too
            (se, w, n) => !se && !w,                                   // no cap
            (se, w, n) => !se && !w && n < LanePlanClipCore.kMaxHolders - 1,  // cap one short
        };
        EndFn[] me = {
            (p, s, c) => p,                 // ends on Sims and cribs walked
            (p, s, c) => p && !c,           // ends on a Sim walked
            (p, s, c) => p && !s,           // ends in a crib walked
            (p, s, c) => !s && !c,          // a failed plan walked
        };
        AfterFn[] ma = {
            (w, s) => w ? LanePlanClipCore.kArrived : LanePlanClipCore.kStopped,   // never stepped off a Sim
            (w, s) => s ? LanePlanClipCore.kStepOff : w ? LanePlanClipCore.kArrived : LanePlanClipCore.kStopped,  // a stopped walk stepped
            (w, s) => s ? LanePlanClipCore.kStepOff : LanePlanClipCore.kArrived,   // a stopped walk counted as arrived
        };
        PrivRoomFn[] mp = {
            (k, l, r) => LanePlanClipCore.kAnyRoom,                                   // the old lot-wide read
            (k, l, r) => r < 0 ? LanePlanClipCore.kAnyRoom : r,                       // another lot's room taken as the goal's
            (k, l, r) => !k || r < 0 ? LanePlanClipCore.kNoRoom : l ? r : LanePlanClipCore.kNoRoom,  // goal unknown: nothing counts
            (k, l, r) => !k || r <= 0 ? LanePlanClipCore.kAnyRoom : l ? r : LanePlanClipCore.kNoRoom, // room 0 dropped
        };
        ToHolderFn[] mt = {
            (st, h) => st,                                                            // walk to a holder replanned
            (st, h) => h ? LanePlanClipCore.kToHolder : st,                           // overrides a lock / compare mode
            (st, h) => st == Go ? LanePlanClipCore.kToHolder : st,                    // every walk kept
        };
        int caught = 0, total = md.Length + mh.Length + me.Length + ma.Length + mp.Length + mt.Length;
        for (int i = 0; i < mp.Length; i++) if (PrivacyChecks(mp[i], false) > 0) caught++; else Console.WriteLine("FAIL: privacy mutant " + i + " not caught");
        for (int i = 0; i < mt.Length; i++) if (ToHolderChecks(mt[i], false) > 0) caught++; else Console.WriteLine("FAIL: toholder mutant " + i + " not caught");
        for (int i = 0; i < md.Length; i++) if (DecideChecks(md[i], false) > 0) caught++; else Console.WriteLine("FAIL: decide mutant " + i + " not caught");
        for (int i = 0; i < mh.Length; i++) if (HolderChecks(mh[i], false) > 0) caught++; else Console.WriteLine("FAIL: holder mutant " + i + " not caught");
        for (int i = 0; i < me.Length; i++) if (EndChecks(me[i], false) > 0) caught++; else Console.WriteLine("FAIL: end mutant " + i + " not caught");
        for (int i = 0; i < ma.Length; i++) if (AfterChecks(ma[i], false) > 0) caught++; else Console.WriteLine("FAIL: after mutant " + i + " not caught");
        Check(caught == total, "all " + total + " hand mutants caught");
        Console.WriteLine("laneplanclip: " + caught + " of " + total + " hand mutants caught");
        Console.WriteLine(sFails == 0 ? "laneplanclip selftest: PASS" : "laneplanclip selftest: FAIL (" + sFails + ")");
        if (sFails > 0) Environment.Exit(1);
    }
}
