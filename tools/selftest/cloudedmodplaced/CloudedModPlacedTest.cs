using System;
using Ts3Fixes;

// Self-check of the GC-11 mod placed-in-lot replay's pure half (mods/ts3fixes/src/CloudedModPlacedCore.cs, docs/376 §11.12).
static class CloudedModPlacedTest
{
    static int sFail;
    static void Check(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        // subscribers: mods only
        Check(CloudedModPlacedCore.IsModSubscriber("NRaasMasterController", "Ts3Fixes"), "an NRaas assembly is a mod");
        Check(CloudedModPlacedCore.IsModSubscriber("Sims3Mod_Something", "Ts3Fixes"), "a Sims3-prefixed CC assembly is a mod (exact EA names only)");
        Check(!CloudedModPlacedCore.IsModSubscriber("Sims3StoreObjects", "Ts3Fixes"), "EA store objects are skipped");
        Check(!CloudedModPlacedCore.IsModSubscriber("Sims3GameplaySystems", "Ts3Fixes") && !CloudedModPlacedCore.IsModSubscriber("Sims3GameplayObjects", "Ts3Fixes"), "EA gameplay is skipped");
        Check(!CloudedModPlacedCore.IsModSubscriber("ScriptCore", "Ts3Fixes") && !CloudedModPlacedCore.IsModSubscriber("UI", "Ts3Fixes") && !CloudedModPlacedCore.IsModSubscriber("SimIFace", "Ts3Fixes"), "EA core is skipped");
        Check(!CloudedModPlacedCore.IsModSubscriber("Ts3Fixes", "Ts3Fixes"), "ours is skipped");
        Check(!CloudedModPlacedCore.IsModSubscriber("Ts3AgentPlugin", "Ts3Fixes") && !CloudedModPlacedCore.IsModSubscriber("Ts3AgentPlugin_k3x9", "Ts3Fixes"), "the harness agent is skipped");
        Check(!CloudedModPlacedCore.IsModSubscriber(null, "Ts3Fixes") && !CloudedModPlacedCore.IsModSubscriber("", "Ts3Fixes"), "unknown assembly is skipped");

        // household rule: anything household or unknown never waits
        Check(CloudedModPlacedCore.AtOnce(false, false, false, false) == "unknown", "no active household = unknown scope = at once");
        Check(CloudedModPlacedCore.AtOnce(true, true, false, false) == "household-lot", "household home at once");
        Check(CloudedModPlacedCore.AtOnce(true, false, true, false) == "active-lot", "active lot at once");
        Check(CloudedModPlacedCore.AtOnce(true, false, false, true) == "household-sim", "household Sim on the lot at once");
        Check(CloudedModPlacedCore.AtOnce(true, false, false, false) == null, "a plain NPC lot may be spread");

        // budget
        Check(CloudedModPlacedCore.Take(false, 0, 999999), "the first object of a tick always goes");
        Check(CloudedModPlacedCore.Take(false, CloudedModPlacedCore.kPerTick - 1, 0), "under the per-tick count");
        Check(!CloudedModPlacedCore.Take(false, CloudedModPlacedCore.kPerTick, 0), "per-tick count reached");
        Check(!CloudedModPlacedCore.Take(false, 1, CloudedModPlacedCore.kBudgetUs), "time budget reached");
        Check(CloudedModPlacedCore.Take(true, 100000, 999999), "at once ignores the budget");
        int ticks = 0, left = 700;
        while (left > 0) { int d = 0; while (left > 0 && CloudedModPlacedCore.Take(false, d, 0)) { d++; left--; } ticks++; }
        Check(ticks == (700 + CloudedModPlacedCore.kPerTick - 1) / CloudedModPlacedCore.kPerTick, "700 objects take ceil(700/kPerTick) ticks, got " + ticks);

        // lines
        string q = CloudedModPlacedCore.Queued(0x6C11001C113080A0UL, 412, 3, 0);
        Console.WriteLine("LINE " + q);
        Check(q == "cloudedmodplaced: queued lot=0x6C11001C113080A0 objects=412 handlers=3 mode=pending", "queued line: " + q);
        string d1 = CloudedModPlacedCore.Done(0x6C11001C113080A0UL, 412, 3, "spread", 52, 1.234, 0, 0);
        Console.WriteLine("LINE " + d1);
        Check(d1 == "cloudedmodplaced: done lot=0x6C11001C113080A0 objects=412 handlers=3 mode=spread ticks=52 ms-max=1.23 throws=0", "done line: " + d1);
        string d2 = CloudedModPlacedCore.Done(1UL, 4096, 1, "at-once:household-sim", 1, 9.5, 2, 7);
        Console.WriteLine("LINE " + d2);
        Check(d2.EndsWith(" mode=at-once:household-sim ticks=1 ms-max=9.50 throws=2 cut=7"), "done line with cut: " + d2);

        Console.WriteLine(sFail == 0 ? "cloudedmodplaced core ok" : "cloudedmodplaced core FAIL " + sFail);
        return sFail == 0 ? 0 : 1;
    }
}
