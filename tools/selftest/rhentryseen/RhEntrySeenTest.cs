// Usage: node tools/selftest/rhentryseen/run.ts  (compiles this with RhEntrySeenCore.cs)
// Offline self-check of the docs/705 §3 rhentryrelaxseen rules: a failed rabbit hole entry clips in only at the door (a portal),
// only after a route failure with no earlier action, never with followers or when an unseen tier takes the Sim, household
// only with the hh key; and hand mutants of each rule, each of which must fail a check. Exit 1 on failure.
using System;
using Ts3Fixes;

static class RhEntrySeenTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

    delegate int DecideFn(bool on, bool hhOn, bool routeFailed, bool acted, bool alone, bool unseenTier, bool household, float doorDist);

    static int D(DecideFn d, bool on = true, bool hhOn = false, bool routeFailed = true, bool acted = false, bool alone = true, bool unseenTier = false,
        bool household = false, float dist = 1f)
    { return d(on, hhOn, routeFailed, acted, alone, unseenTier, household, dist); }

    static int Checks(DecideFn d, bool loud)
    {
        int f = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { f++; if (loud) Console.WriteLine("FAIL: " + w); } };
        const int Go = RhEntrySeenCore.kGo;
        ck(D(d) == Go, "a seen NPC whose entry route failed 1 m from the door clips in");
        ck(D(d, dist: RhEntrySeenCore.kDoorM) == Go, "at the door radius");
        ck(D(d, household: true, hhOn: true) == Go, "household with rhentryrelaxseenhh");
        ck(D(d, dist: 0f) == Go, "on the slot");
        // controls
        ck(D(d, routeFailed: false) == RhEntrySeenCore.kNotCase, "no route failure: EA's");
        ck(D(d, acted: true) == RhEntrySeenCore.kNotCase, "beforeEntering already ran: EA's");
        ck(D(d, alone: false) == RhEntrySeenCore.kNotCase, "followers, riding, carried: EA's");
        ck(D(d, unseenTier: true) == RhEntrySeenCore.kNotCase, "an unseen tier takes it first");
        ck(D(d, dist: 2.5f) == RhEntrySeenCore.kFar, "2.5 m from the door: a failed walk, never teleported");
        ck(D(d, dist: 30f, household: true, hhOn: true) == RhEntrySeenCore.kFar, "far is read before scope");
        ck(D(d, dist: -1f) == RhEntrySeenCore.kFar, "no enter slot: kept");
        ck(D(d, dist: float.NaN) == RhEntrySeenCore.kFar, "an unknown distance: kept");
        ck(D(d, household: true) == RhEntrySeenCore.kExempt, "household without hh: exempt");
        ck(D(d, household: true, on: false) == RhEntrySeenCore.kExempt, "household without hh, base off: exempt");
        ck(D(d, household: true, hhOn: true, on: false) == RhEntrySeenCore.kWould, "hh alone does nothing (needs the base)");
        ck(D(d, on: false) == RhEntrySeenCore.kWould, "switch off: would clip");
        return f;
    }

    static void Main()
    {
        Check(Checks(RhEntrySeenCore.Decide, true) == 0, "decide rules");
        DecideFn r = RhEntrySeenCore.Decide;
        DecideFn[] m = {
            (on, hh, rf, ac, al, ut, ho, di) => r(on, hh, true, ac, al, ut, ho, di),         // route failure dropped
            (on, hh, rf, ac, al, ut, ho, di) => r(on, hh, rf, false, al, ut, ho, di),        // acted dropped
            (on, hh, rf, ac, al, ut, ho, di) => r(on, hh, rf, ac, true, ut, ho, di),         // followers dropped
            (on, hh, rf, ac, al, ut, ho, di) => r(on, hh, rf, ac, al, false, ho, di),        // unseen tier precedence dropped
            (on, hh, rf, ac, al, ut, ho, di) => r(on, hh, rf, ac, al, ut, ho, di > 0f ? di / 2f : di),  // door radius doubled
            (on, hh, rf, ac, al, ut, ho, di) => r(on, hh, rf, ac, al, ut, ho, 0f),           // door test dropped
            (on, hh, rf, ac, al, ut, ho, di) => r(on, hh, rf, ac, al, ut, false, di),        // household scope dropped
            (on, hh, rf, ac, al, ut, ho, di) => r(on || hh, hh, rf, ac, al, ut, ho, di),     // hh alone acts
            (on, hh, rf, ac, al, ut, ho, di) => r(true, hh, rf, ac, al, ut, ho, di),         // switch ignored
        };
        int caught = 0;
        for (int i = 0; i < m.Length; i++) if (Checks(m[i], false) > 0) caught++; else Console.WriteLine("FAIL: mutant " + i + " not caught");
        Check(caught == m.Length, "all " + m.Length + " hand mutants caught");
        Console.WriteLine("rhentryseen: " + caught + " of " + m.Length + " hand mutants caught");
        if (sFails > 0) { Console.WriteLine("rhentryseen selftest: " + sFails + " FAILED"); Environment.Exit(1); }
        Console.WriteLine("rhentryseen selftest: ok");
    }
}
