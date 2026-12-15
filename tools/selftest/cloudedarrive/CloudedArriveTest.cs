using System;
using Ts3Fixes;

// docs/391 MP-1: rules of the arrival guard, every state x scope x unseen x far
static class CloudedArriveTest
{
    static int bad;
    static void Eq(int got, int want, string what) { if (got != want) { Console.WriteLine("FAIL " + what + ": got " + got + " want " + want); bad++; } }

    static int Main()
    {
        const int L = CloudedArriveCore.kLoaded, C = CloudedArriveCore.kClouded, G = CloudedArriveCore.kLoading, U = CloudedArriveCore.kUnloading;
        Eq(CloudedArriveCore.State(false, false, false), L, "state loaded");
        Eq(CloudedArriveCore.State(false, false, true), C, "state clouded");
        Eq(CloudedArriveCore.State(false, true, true), G, "state loading wins over out");
        Eq(CloudedArriveCore.State(true, true, true), U, "state unloading first");
        foreach (bool hh in new[] { true, false })
            foreach (bool unseen in new[] { true, false })
                foreach (bool far in new[] { true, false })
                {
                    string k = " hh=" + hh + " unseen=" + unseen + " far=" + far;
                    Eq(CloudedArriveCore.Decide(L, hh, unseen, far), CloudedArriveCore.kNone, "loaded = none" + k);
                    bool farTake = !hh && unseen && far;   // household / selected / unknown scope never reach far
                    foreach (int st in new[] { C, U })
                        Eq(CloudedArriveCore.Decide(st, hh, unseen, far), farTake ? CloudedArriveCore.kFarNext : CloudedArriveCore.kPageIn, "state " + st + k);
                    Eq(CloudedArriveCore.Decide(G, hh, unseen, far), farTake ? CloudedArriveCore.kFarNext : CloudedArriveCore.kActivate, "loading" + k);
                }
        Eq(CloudedArriveCore.Retry(0, true) ? 1 : 0, 1, "retry while out");
        Eq(CloudedArriveCore.Retry(0, false) ? 1 : 0, 0, "no retry once in");
        Eq(CloudedArriveCore.Retry(CloudedArriveCore.kRetryTicks, true) ? 1 : 0, 0, "retry bounded");
        Console.WriteLine("LINE " + CloudedArriveCore.Line(C, "arrival", "Ann Lee", 0x6C11001C113080A0UL, true, CloudedArriveCore.kPageIn, 31.25));
        Console.WriteLine("LINE " + CloudedArriveCore.Line(U, "harness", "Bo Npc", 0x0908001F824947A0UL, false, CloudedArriveCore.kFarNext, 0.04));
        if (bad > 0) { Console.WriteLine(bad + " FAIL"); return 1; }
        Console.WriteLine("cloudedarrive rules ok");
        return 0;
    }
}
