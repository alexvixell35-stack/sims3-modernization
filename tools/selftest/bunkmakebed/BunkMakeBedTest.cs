using System;
using Ts3Fixes;

// Offline checks of BunkMakeBedCore (bunkmakebed / bunkmakebedhh, docs/723). The fix and six hand mutants run the same
// scenarios; each mutant must fail at least one check the fix passes.
static class BunkMakeBedTest
{
    static int sFails;
    static bool sQuiet;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (!sQuiet) Console.WriteLine("FAIL " + what); } }

    delegate int Decide(int freeUnmade, int elsewhere, bool sameTarget, bool targetLive);
    delegate bool Install(bool on, bool hhOn);
    delegate bool Take(bool partFound, bool inUse);
    const int N = BunkMakeBedCore.kNone, M = BunkMakeBedCore.kMixed, G = BunkMakeBedCore.kGo;

    static void Scenarios(Decide d, Install ins, Take take)
    {
        // the bug: an upper bunk, both parts unmade and free, both route on the container
        Check(d(2, 2, true, true) == G, "upper bunk, both parts unmade: walk to the container's slots");
        Check(d(1, 1, true, true) == G, "upper bunk, one part unmade (the other taken): walk to the container's slots");
        // controls: EA's walk
        Check(d(2, 0, true, true) == N, "a plain bed: the parts route on the bed, EA's walk is right");
        Check(d(0, 0, true, true) == N, "nothing to make: EA ends with FailedToStart");
        Check(d(2, 1, true, true) == M, "one part on the bed, one elsewhere: EA's walk");
        Check(d(2, 2, false, true) == M, "two different route objects: EA's walk");
        Check(d(2, 2, true, false) == M, "the route object is gone or out of the world: EA's walk");
        for (int f = 0; f < 4; f++)
            for (int e = 0; e <= f; e++)
                for (int m = 0; m < 4; m++)
                {
                    bool same = (m & 1) != 0, live = (m & 2) != 0;
                    int r = d(f, e, same, live);
                    Check(r != G || (e == f && f > 0 && same && live), "Go only when every free unmade part walks to one live object " + f + "/" + e + "/" + m);
                    Check((r == N) == (f == 0 || e == 0), "kNone exactly when nothing routes elsewhere " + f + "/" + e + "/" + m);
                }
        // install only with a switch on at load
        Check(!ins(false, false), "both switches off at load: no hook");
        Check(ins(true, false) && ins(false, true) && ins(true, true), "either switch on at load: the hook goes in");
        // the part after the walk
        Check(take(true, false), "the part is free: the Sim is put in it");
        Check(!take(true, true), "another Sim took the part during the walk: FailedToStart as EA");
        Check(!take(false, false), "no part for the slot: FailedToStart (EA would throw)");
    }

    static int Main()
    {
        Scenarios(BunkMakeBedCore.Decide, BunkMakeBedCore.Install, BunkMakeBedCore.Take);
        // scope (BlockedUseCore.Decide with bunkmakebed's switches)
        Check(BlockedUseCore.Decide(true, false, true, false) == BlockedUseCore.kGo && BlockedUseCore.Decide(true, true, true, false) == BlockedUseCore.kExempt, "bunkmakebed alone: NPCs only");
        Check(BlockedUseCore.Decide(true, true, false, true) == BlockedUseCore.kGo && BlockedUseCore.Decide(true, false, false, true) == BlockedUseCore.kWould, "bunkmakebedhh alone: household only");
        // the lift read during the make clip
        Check(BunkMakeBedCore.Lifted(1.3f, 0f) && BunkMakeBedCore.Lifted(-0.8f, 0f), "a Sim moved to the upper bunk's height (or below) reads lifted");
        Check(!BunkMakeBedCore.Lifted(0.1f, 0f) && !BunkMakeBedCore.Lifted(36.02f, 36f), "a Sim on its floor slot reads on its slot");
        if (sFails > 0) { Console.WriteLine("bunkmakebed selftest: " + sFails + " FAIL on the fix"); return 1; }

        Decide fd = BunkMakeBedCore.Decide; Install fi = BunkMakeBedCore.Install; Take ft = BunkMakeBedCore.Take;
        object[][] mutants = {
            // 1: any part routed elsewhere is enough (mixed targets walk to the first object)
            new object[] { (Decide)((f, e, s, l) => f <= 0 || e <= 0 ? N : G), fi, ft },
            // 2: the target's liveness is not read
            new object[] { (Decide)((f, e, s, l) => f <= 0 || e <= 0 ? N : e != f || !s ? M : G), fi, ft },
            // 3: every bed takes the new walk (also beds whose parts route on themselves)
            new object[] { (Decide)((f, e, s, l) => f <= 0 ? N : G), fi, ft },
            // 4: different route objects are not told apart
            new object[] { (Decide)((f, e, s, l) => f <= 0 || e <= 0 ? N : e != f || !l ? M : G), fi, ft },
            // 5: the hook always goes in (not default off)
            new object[] { fd, (Install)((o, h) => true), ft },
            // 6: a part taken during the walk is used anyway
            new object[] { fd, fi, (Take)((p, u) => p) },
        };
        sQuiet = true;
        for (int i = 0; i < mutants.Length; i++)
        {
            int before = sFails;
            Scenarios((Decide)mutants[i][0], (Install)mutants[i][1], (Take)mutants[i][2]);
            int caught = sFails - before;
            sFails = before;
            if (caught == 0) { sFails++; Console.WriteLine("FAIL mutant " + (i + 1) + " is not caught"); }
            else Console.WriteLine("mutant " + (i + 1) + ": caught by " + caught + " check(s)");
        }
        Console.WriteLine(sFails == 0 ? "bunkmakebed selftest: ok" : "bunkmakebed selftest: " + sFails + " FAIL");
        return sFails == 0 ? 0 : 1;
    }
}
