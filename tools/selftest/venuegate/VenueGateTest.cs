using System;
using Ts3Fixes;

// R12 venue gate (mods/ts3fixes/src/VenueGateCore.cs): every stage x scope x lot state x loop count, the refusal memo and the line
static class VenueGateTest
{
    static int bad;
    static void Eq(int got, int want, string what) { if (got != want) { Console.WriteLine("FAIL " + what + ": got " + got + " want " + want); bad++; } }

    static int Main()
    {
        VenueGateCore.Facts f = new VenueGateCore.Facts();
        int why, n = 0;
        bool[] tf = { false, true };
        foreach (bool on in tf) foreach (bool player in tf) foreach (bool linked in tf) foreach (bool tgt in tf) foreach (bool ud in tf)
        foreach (bool notest in tf) foreach (bool frozen in tf) foreach (bool loading in tf) foreach (bool far in tf)
        for (int stage = 0; stage < 3; stage++) for (int before = 0; before <= VenueGateCore.kMaxRefuse; before++)
        {
            f.Clear();
            f.On = on; f.Stage = stage; f.Player = player; f.Linked = linked; f.TargetPlayer = tgt; f.UserDirected = ud; f.NoTestStage = notest;
            f.Frozen = frozen; f.Loading = loading; f.FarLanding = far; f.RefusedBefore = before;
            int act = VenueGateCore.Decide(f, out why);
            n++;
            string k = " on=" + on + " stage=" + stage + " p=" + player + " l=" + linked + " t=" + tgt + " ud=" + ud + " nt=" + notest + " fz=" + frozen + " ld=" + loading + " far=" + far + " n=" + before;
            bool hh = player || linked || tgt || ud, gated = frozen || loading || far;
            // the household rule: household, selected, unknown scope, a household plan, a household target or a player's click is never
            // refused and never taken
            if (hh) Eq(act, VenueGateCore.kPass, "household never refused" + k);
            if (!on || !gated) { Eq(act, VenueGateCore.kPass, "off or not gated = pass" + k); continue; }
            if (hh) { Eq(why, VenueGateCore.kWhyHousehold, "household reason" + k); continue; }
            // NPC on a gated lot
            if (stage == VenueGateCore.kStageRun || notest) { Eq(act, VenueGateCore.kPageIn, "run stage only pages in" + k); continue; }
            if (before >= VenueGateCore.kMaxRefuse) { Eq(act, VenueGateCore.kPageIn, "loop cap pages in" + k); Eq(why, VenueGateCore.kWhyLoop, "loop reason" + k); continue; }
            if (frozen) { Eq(act, VenueGateCore.kRefuse, "frozen refused" + k); Eq(why, VenueGateCore.kWhyFrozen, "frozen reason" + k); continue; }
            if (loading) { Eq(act, VenueGateCore.kRefuse, "loading refused" + k); Eq(why, VenueGateCore.kWhyLoading, "loading reason" + k); continue; }
            Eq(act, stage == VenueGateCore.kStageInsert ? VenueGateCore.kPass : VenueGateCore.kFarTake, "far: insert passes, test takes" + k);
            Eq(why, VenueGateCore.kWhyFar, "far reason" + k);
        }
        Eq(n, 2 * 2 * 2 * 2 * 2 * 2 * 2 * 2 * 2 * 3 * (VenueGateCore.kMaxRefuse + 1), "rows");
        // no stage but the test stage takes a Sim into far-Sim, and the run stage never refuses
        f.Clear(); f.On = true; f.FarLanding = true; f.Stage = VenueGateCore.kStageRun;
        Eq(VenueGateCore.Decide(f, out why), VenueGateCore.kPageIn, "far at run = page-in");
        f.Stage = VenueGateCore.kStageTest; f.NoTestStage = true;
        Eq(VenueGateCore.Decide(f, out why), VenueGateCore.kPageIn, "far without a test stage = page-in");

        // refusal memo: window, per lot, done, bound
        VenueGateCore.RefuseMemo m = new VenueGateCore.RefuseMemo();
        Eq(m.Count(1, 10, 0), 0, "memo empty");
        m.Add(1, 10, 0); m.Add(1, 10, 5); m.Add(1, 11, 5);
        Eq(m.Count(1, 10, 5), 2, "memo counts per lot");
        Eq(m.Count(1, 11, 5), 1, "memo other lot");
        Eq(m.Count(2, 10, 5), 0, "memo other sim");
        Eq(m.Count(1, 10, VenueGateCore.kWindowMin), 1, "memo window drops the oldest");
        Eq(m.Count(1, 10, VenueGateCore.kWindowMin + 5), 0, "memo window drops all");
        m.Add(1, 10, 100); m.Done(1, 10);
        Eq(m.Count(1, 10, 100), 0, "memo done ends the streak");
        Eq(m.Count(1, 11, 5), 1, "memo done keeps the other lot");
        for (ulong s = 100; s < 100 + VenueGateCore.RefuseMemo.kMax + 5; s++) m.Add(s, 10, 0);
        Eq(m.Sims, VenueGateCore.RefuseMemo.kMax, "memo bounded");
        Eq(m.Count(1, 11, 5), 0, "memo drops the oldest Sim first");
        m.Clear();
        Eq(m.Sims, 0, "memo clear");

        Console.WriteLine("LINE " + VenueGateCore.Line(VenueGateCore.kStageTest, VenueGateCore.kRefuse, VenueGateCore.kWhyFrozen, "Bo Npc", 0x0908001F824947A0UL, 0x6C11001C113080A0UL, "VisitCommunityLot"));
        Console.WriteLine("LINE " + VenueGateCore.Line(VenueGateCore.kStageRun, VenueGateCore.kPageIn, VenueGateCore.kWhyNoTest, "Ann Lee", 0x0908001F82494700UL, 0x6C11001C113080A0UL, "SitTransition"));
        if (bad > 0) { Console.WriteLine(bad + " FAIL"); return 1; }
        Console.WriteLine("venuegate rules ok (" + n + " rows)");
        return 0;
    }
}
