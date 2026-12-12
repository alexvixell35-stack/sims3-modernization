// Usage: node tools/selftest/badspotstep/run.ts  (compiles this with BadSpotStepCore.cs and DoorStopStepCore.cs)
// Offline self-check of the docs/2003 badspotstep rules: the site list, the stair-end test, what each site does for a Sim on
// a bad spot (the player's spot, scope, walking, privacy, posture, cooldown, a player's order), the idle look rate, the ring
// a radial destination asks for, the ring spots and which one is taken; and hand mutants of each rule, each of which must
// fail a check. Exit 1 on failure.
using System;
using Ts3Fixes;

static class BadSpotStepTest
{
    static int sFails, sMutants, sCaught;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

    delegate bool StairFn(float px, float py, float pz, float ex, float ey, float ez);
    delegate int DecideFn(int site, bool playerSpot, bool household, bool hhOn, bool routing, bool privacy, bool standing, float since, bool order);
    delegate float RingFn(float min, float max);
    delegate bool RingOkFn(bool sameLot, bool inCone, bool bad, bool simNear, bool crib, bool routable, float shift);
    delegate bool ConeFn(float cx, float cz, float x, float z, float ax, float az, float angle);
    delegate bool IdleFn(float since);

    const int R = BadSpotStepCore.kSiteRadial, S = BadSpotStepCore.kSiteSocial, P = BadSpotStepCore.kSitePhone, I = BadSpotStepCore.kSiteIdle;

    static int StairChecks(StairFn f, bool loud)
    {
        int n = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { n++; if (loud) Console.WriteLine("FAIL: " + w); } };
        ck(f(0.3f, 0f, 0.3f, 0f, 0f, 0f), "0.42 m from the bottom end on its floor is by the stair end");
        ck(f(0.74f, 0f, 0f, 0f, 0f, 0f), "0.74 m is by the stair end");
        ck(!f(0.8f, 0f, 0f, 0f, 0f, 0f), "0.8 m is not");
        ck(!f(0.2f, 3f, 0f, 0f, 0f, 0f), "the same spot a floor up is not by the bottom end");
        ck(f(0.2f, 1f, 0f, 0f, 0f, 0f), "1 m above (a foundation step) is the same floor");
        return n;
    }

    static int DecideChecks(DecideFn f, bool loud)
    {
        int n = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { n++; if (loud) Console.WriteLine("FAIL: " + w); } };
        foreach (int site in new int[] { R, S, P, I })
        {
            ck(f(site, false, false, false, false, false, true, -1f, false) == BadSpotStepCore.kAct, "an NPC on a bad spot acts at site " + site);
            ck(f(site, true, false, false, false, false, true, -1f, false) == BadSpotStepCore.kPlayerSpot, "a spot the player chose stays at site " + site);
            ck(f(site, true, true, true, false, false, true, -1f, true) == BadSpotStepCore.kPlayerSpot, "the player's spot wins over every other rule at site " + site);
            ck(f(site, false, true, false, false, false, true, -1f, false) == BadSpotStepCore.kExempt, "household without hh is exempt at site " + site);
            ck(f(site, false, true, true, false, false, true, -1f, false) == BadSpotStepCore.kAct, "household with hh acts at site " + site);
            ck(f(site, false, false, false, false, false, true, -1f, true) == BadSpotStepCore.kActOrder, "a player's order acts, counted apart, at site " + site);
        }
        foreach (int site in new int[] { S, P, I })
        {
            ck(f(site, false, false, false, true, false, true, -1f, false) == BadSpotStepCore.kRouting, "walking keeps at site " + site);
            ck(f(site, false, false, false, false, true, true, -1f, false) == BadSpotStepCore.kPrivacy, "privacy keeps at site " + site);
            ck(f(site, false, false, false, false, false, false, -1f, false) == BadSpotStepCore.kPosture, "not standing keeps at site " + site);
            ck(f(site, false, false, false, false, false, true, 2f, false) == BadSpotStepCore.kCooldown, "a step 2 sim-min ago keeps at site " + site);
            ck(f(site, false, false, false, false, false, true, 5f, false) == BadSpotStepCore.kAct, "a step 5 sim-min ago acts again at site " + site);
        }
        ck(f(R, false, false, false, true, true, false, 1f, false) == BadSpotStepCore.kAct, "radial acts before the walk: walking, privacy, posture and cooldown do not apply");
        return n;
    }

    static int RingChecks(RingFn f, bool loud)
    {
        int n = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { n++; if (loud) Console.WriteLine("FAIL: " + w); } };
        ck(Math.Abs(f(1f, -1f) - 1f) < 1e-4f, "a radius only (mop: 1 m) is that ring");
        ck(Math.Abs(f(1.5f, 3f) - 2.25f) < 1e-4f, "a range (fire: 1.5-3 m) is its middle");
        ck(Math.Abs(f(0f, 3f) - 1.8f) < 1e-4f, "a range from 0 is 0.6 of its outer edge");
        ck(f(0f, 0.3f) < 0f, "a splash ring (0-0.3 m) is too small to move");
        ck(f(0.4f, -1f) < 0f, "a 0.4 m ring is too small");
        ck(f(0.5f, -1f) > 0f, "a 0.5 m ring is kept");
        return n;
    }

    static int RingOkChecks(RingOkFn f, bool loud)
    {
        int n = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { n++; if (loud) Console.WriteLine("FAIL: " + w); } };
        ck(f(true, true, false, false, false, true, 1f), "a free routable ring spot on the lot is taken");
        ck(!f(false, true, false, false, false, true, 1f), "another lot is not");
        ck(!f(true, false, false, false, false, true, 1f), "outside the cone is not");
        ck(!f(true, true, true, false, false, true, 1f), "a bad spot is not");
        ck(!f(true, true, false, true, false, true, 1f), "a spot with a Sim on it is not");
        ck(!f(true, true, false, false, true, true, 1f), "a spot by a crib is not");
        ck(!f(true, true, false, false, false, false, 1f), "an unroutable spot is not");
        ck(!f(true, true, false, false, false, true, 4.5f), "a spot 4.5 m from the game's end is not");
        ck(!f(true, true, false, false, false, true, -1f), "a spot on another floor (no distance) is not");
        return n;
    }


    static int ConeChecks(ConeFn f, bool loud)
    {
        int n = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { n++; if (loud) Console.WriteLine("FAIL: " + w); } };
        float tau = 2f * (float)Math.PI;
        ck(f(0f, 0f, -1f, 0f, 1f, 0f, tau), "a full circle: everywhere");
        ck(f(0f, 0f, 1f, 0.2f, 1f, 0f, 1f), "in front of a TV (60 degree cone), 11 degrees off its axis: inside");
        ck(!f(0f, 0f, -1f, 0f, 1f, 0f, 1f), "behind the TV: outside");
        ck(!f(0f, 0f, 0.5f, 0.5f, 1f, 0f, 1f), "45 degrees off a 57 degree cone: outside");
        ck(f(0f, 0f, 0.5f, 0.5f, 1f, 0f, 2f), "45 degrees off a 115 degree cone: inside");
        ck(f(0f, 0f, 1f, 1f, 0f, 0f, 1f), "no axis: everywhere");
        return n;
    }

    static int IdleChecks(IdleFn f, bool loud)
    {
        int n = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { n++; if (loud) Console.WriteLine("FAIL: " + w); } };
        ck(f(-1f), "never looked: due");
        ck(!f(0.5f), "half a sim-minute ago: not due");
        ck(f(1f), "a sim-minute ago: due");
        ck(f(float.NaN), "an unknown time: due");
        return n;
    }

    static void Mutant(string name, int caught)
    {
        sMutants++;
        if (caught > 0) sCaught++; else { sFails++; Console.WriteLine("FAIL: mutant survived: " + name); }
    }

    static void Main()
    {
        // sites
        Check(BadSpotStepCore.SitesMask("") == 15 && BadSpotStepCore.SitesMask(null) == 15, "an empty list is every site");
        Check(BadSpotStepCore.SitesMask("radial social phone idle") == 15, "the default list is every site");
        Check(BadSpotStepCore.SitesMask("Social,phone") == 6, "names separated by commas, any case");
        Check(BadSpotStepCore.SitesMask("idle nonsense") == 8, "an unknown name is ignored");
        Check(BadSpotStepCore.SitesMask("nonsense") == 0, "only unknown names: no site");
        Check(BadSpotStepCore.Has(5, R) && !BadSpotStepCore.Has(5, S) && BadSpotStepCore.Has(5, P) && !BadSpotStepCore.Has(5, 9), "Has reads the bits");

        // ring spots: centre 0,0, radius 1, the game's end at +x: first +30, then -30, ... last 180 degrees
        float x, z;
        Check(BadSpotStepCore.RingCandidate(0, 0f, 0f, 1f, 1f, 0f, out x, out z) && Math.Abs(x - 0.866f) < 1e-3f && Math.Abs(z - 0.5f) < 1e-3f, "first ring spot is +30 degrees from the game's end");
        Check(BadSpotStepCore.RingCandidate(1, 0f, 0f, 1f, 1f, 0f, out x, out z) && Math.Abs(z + 0.5f) < 1e-3f, "second is -30 degrees");
        Check(BadSpotStepCore.RingCandidate(10, 0f, 0f, 1f, 1f, 0f, out x, out z) && Math.Abs(x + 1f) < 1e-3f, "last is opposite the game's end");
        Check(!BadSpotStepCore.RingCandidate(11, 0f, 0f, 1f, 1f, 0f, out x, out z), "past the last spot: none");
        Check(!BadSpotStepCore.RingCandidate(0, 0f, 0f, -1f, 1f, 0f, out x, out z), "no ring: no spot");
        bool allOn = true, noneAtEnd = true;
        for (int i = 0; i < BadSpotStepCore.kRingCount; i++)
        {
            BadSpotStepCore.RingCandidate(i, 5f, 5f, 2f, 5f, 8f, out x, out z);
            float r = (float)Math.Sqrt((x - 5f) * (x - 5f) + (z - 5f) * (z - 5f));
            allOn &= Math.Abs(r - 2f) < 1e-3f;
            noneAtEnd &= Math.Abs(x - 5f) > 1e-3f || Math.Abs(z - 7f) > 1e-3f;
        }
        Check(allOn, "every ring spot lies on the ring");
        Check(noneAtEnd, "no ring spot is the game's own end");
        Check(BadSpotStepCore.ConeKnown(2f * (float)Math.PI) && BadSpotStepCore.ConeKnown(1.18f) && !BadSpotStepCore.ConeKnown(45f) && !BadSpotStepCore.ConeKnown(0f), "a cone in radians is known; 45 (degrees) and 0 are not");
        Check(BadSpotStepCore.NoSpotHold(1f, 0f) && BadSpotStepCore.NoSpotHold(29f, 0.1f), "no spot: held while it stands there");
        Check(!BadSpotStepCore.NoSpotHold(30f, 0f) && !BadSpotStepCore.NoSpotHold(1f, 0.5f) && !BadSpotStepCore.NoSpotHold(-1f, 0f), "no spot: looked at again after 30 sim-min, once moved, or never held");
        Check(BadSpotStepCore.ReplanOk(true, false) && !BadSpotStepCore.ReplanOk(false, false) && !BadSpotStepCore.ReplanOk(true, true), "a replan is kept only when it planned off the bad spot");
        Check(BadSpotStepCore.Acts(BadSpotStepCore.kAct) && BadSpotStepCore.Acts(BadSpotStepCore.kActOrder) && !BadSpotStepCore.Acts(BadSpotStepCore.kExempt), "Acts");
        Check(BadSpotStepCore.kNames.Length == 8 && BadSpotStepCore.kKindNames.Length == 3 && BadSpotStepCore.kSiteNames.Length == 4, "name tables");

        Check(StairChecks(BadSpotStepCore.StairEndBad, true) == 0, "stair end rule");
        Check(DecideChecks(BadSpotStepCore.Decide, true) == 0, "decide rule");
        Check(RingChecks(BadSpotStepCore.RingRadius, true) == 0, "ring radius rule");
        Check(RingOkChecks(BadSpotStepCore.RingOk, true) == 0, "ring spot rule");
        Check(IdleChecks(BadSpotStepCore.IdleDue, true) == 0, "idle rate rule");
        Check(ConeChecks(BadSpotStepCore.InCone, true) == 0, "cone rule");

        // hand mutants
        Mutant("stair end ignores the floor", StairChecks((px, py, pz, ex, ey, ez) => (px - ex) * (px - ex) + (pz - ez) * (pz - ez) <= 0.5625f, false));
        Mutant("stair end radius 1 m", StairChecks((px, py, pz, ex, ey, ez) => Math.Abs(py - ey) <= 1.5f && (px - ex) * (px - ex) + (pz - ez) * (pz - ez) <= 1f, false));
        Mutant("player's spot not kept", DecideChecks((s, ps, hh, on, ro, pr, st, si, o) => BadSpotStepCore.Decide(s, false, hh, on, ro, pr, st, si, o), false));
        Mutant("household always acts", DecideChecks((s, ps, hh, on, ro, pr, st, si, o) => BadSpotStepCore.Decide(s, ps, false, on, ro, pr, st, si, o), false));
        Mutant("radial waits like a step", DecideChecks((s, ps, hh, on, ro, pr, st, si, o) => BadSpotStepCore.Decide(S, ps, hh, on, ro, pr, st, si, o), false));
        Mutant("no cooldown", DecideChecks((s, ps, hh, on, ro, pr, st, si, o) => BadSpotStepCore.Decide(s, ps, hh, on, ro, pr, st, -1f, o), false));
        Mutant("orders not counted apart", DecideChecks((s, ps, hh, on, ro, pr, st, si, o) => BadSpotStepCore.Decide(s, ps, hh, on, ro, pr, st, si, false), false));
        Mutant("privacy ignored", DecideChecks((s, ps, hh, on, ro, pr, st, si, o) => BadSpotStepCore.Decide(s, ps, hh, on, ro, false, st, si, o), false));
        Mutant("ring always the min", RingChecks((mn, mx) => mn >= 0.5f ? mn : -1f, false));
        Mutant("no small-ring floor", RingChecks((mn, mx) => mx < 0f ? mn : mn <= 0f ? mx * 0.6f : (mn + mx) * 0.5f, false));
        Mutant("ring spot may be a bad spot", RingOkChecks((l, k, b, s, c, r, sh) => BadSpotStepCore.RingOk(l, k, false, s, c, r, sh), false));
        Mutant("ring spot no shift cap", RingOkChecks((l, k, b, s, c, r, sh) => BadSpotStepCore.RingOk(l, k, b, s, c, r, Math.Min(sh, 1f)), false));
        Mutant("ring spot on a Sim", RingOkChecks((l, k, b, s, c, r, sh) => BadSpotStepCore.RingOk(l, k, b, false, c, r, sh), false));
        Mutant("cone ignored", ConeChecks((cx, cz, px, pz, ax, az, a) => true, false));
        Mutant("cone half-angle doubled", ConeChecks((cx, cz, px, pz, ax, az, a) => BadSpotStepCore.InCone(cx, cz, px, pz, ax, az, a * 2f), false));
        Mutant("ring spot outside the cone", RingOkChecks((l, k, b, s, c, r, sh) => BadSpotStepCore.RingOk(l, true, b, s, c, r, sh), false));
        Mutant("idle looked every call", IdleChecks(t => true, false));
        Mutant("idle never after the first", IdleChecks(t => !(t >= 0f), false));

        Console.WriteLine("badspotstep selftest: " + (sFails == 0 ? "ok" : sFails + " FAILED") + ", mutants caught " + sCaught + "/" + sMutants);
        if (sFails > 0) Environment.Exit(1);
    }
}
