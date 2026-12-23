using System;
using Ts3Fixes;

static class StandWaitMutualTest
{
    static int sBad, sRun;
    static void Is(string what, int got, int want) { sRun++; if (got != want) { sBad++; Console.WriteLine("FAIL " + what + ": " + got + ", expected " + want); } }

    static StandWaitMutualCore.Case Base()
    {
        StandWaitMutualCore.Case k = new StandWaitMutualCore.Case();
        k.PlanOk = true; k.OnWay = 1; k.Held = 1; k.NearPortal = true; k.ElapsedMin = 0f; k.GraceMin = 2.5f;
        return k;
    }

    static int Main()
    {
        const int none = StandWaitMutualCore.kNone, go = StandWaitMutualCore.kGo, would = StandWaitMutualCore.kWould, kept = StandWaitMutualCore.kKept;
        StandWaitMutualCore.Case k = Base();
        Is("at the lift, at once", StandWaitMutualCore.Decide(true, k), go);
        Is("off = would", StandWaitMutualCore.Decide(false, k), would);
        k.NearPortal = false;
        Is("open floor, before the grace", StandWaitMutualCore.Decide(true, k), none);
        k.ElapsedMin = 2.5f;
        Is("open floor, after the grace", StandWaitMutualCore.Decide(true, k), go);
        k = Base(); k.PlanOk = false; Is("failed plan is standwaitfix's", StandWaitMutualCore.Decide(true, k), none);
        k = Base(); k.Held = 0; Is("a Sim the game can push", StandWaitMutualCore.Decide(true, k), none);
        k = Base(); k.OnWay = 0; Is("nobody on the way", StandWaitMutualCore.Decide(true, k), none);
        k = Base(); k.Others = true; Is("an object too", StandWaitMutualCore.Decide(true, k), kept);
        k = Base(); k.AtEnd = true; Is("a Sim at the end", StandWaitMutualCore.Decide(true, k), kept);
        k = Base(); k.Partner = true; Is("his partner", StandWaitMutualCore.Decide(true, k), kept);
        k = Base(); k.Toddler = true; Is("a toddler walks", StandWaitMutualCore.Decide(true, k), kept);
        // every combination: walking on needs a plan, a held Sim, nothing kept, and the time
        for (int i = 0; i < 512; i++)
        {
            k = new StandWaitMutualCore.Case();
            k.PlanOk = (i & 1) != 0; k.Toddler = (i & 2) != 0; k.Others = (i & 4) != 0; k.AtEnd = (i & 8) != 0; k.Partner = (i & 16) != 0;
            k.OnWay = (i & 32) != 0 ? 2 : 0; k.Held = (i & 64) != 0 ? 1 : 0; k.NearPortal = (i & 128) != 0; k.ElapsedMin = (i & 256) != 0 ? 3f : 1f; k.GraceMin = 2.5f;
            bool want = k.PlanOk && !k.Toddler && !k.Others && !k.AtEnd && !k.Partner && k.OnWay > 0 && k.Held > 0 && (k.NearPortal || k.ElapsedMin > 2f);
            Is("combination " + i, StandWaitMutualCore.Decide(true, k) == go ? 1 : 0, want ? 1 : 0);
            Is("combination " + i + " off", StandWaitMutualCore.Decide(false, k) == go ? 1 : 0, 0);
        }
        Is("stood", StandWaitMutualCore.Stood(0.05f, 0f, 0.05f) ? 1 : 0, 1);
        Is("walked", StandWaitMutualCore.Stood(0.1f, 0f, 0.1f) ? 1 : 0, 0);
        Console.WriteLine("standwaitmutual: " + (sRun - sBad) + "/" + sRun + " ok");
        return sBad == 0 ? 0 : 1;
    }
}
