using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // docs/376 §11.12 GC-11 kCloudedModPlaced, the pure half (self-test tools/selftest/cloudedmodplaced): which placed-in-lot
    // subscribers get a paged-in lot's objects, the per-lot mode (spread or at once) and the per-tick budget. No game types.
    public static class CloudedModPlacedCore
    {
        // EA's script assemblies (and the runtime). Their placed-in-lot subscribers (the six store objects of I-670-12) never see a
        // world-file object in vanilla: the native raises world event 0x12 only from the build/buy hand tool (0xD04C08, the one
        // call site of World_FireEvent 0x78F2B0 with 0x12) [verified], so the replay skips them. Exact names, no prefix match.
        public static readonly string[] kEa = { "mscorlib", "System", "System.Xml", "ScriptCore", "SimIFace", "UI", "Sims3Metadata",
            "Sims3GameplaySystems", "Sims3GameplayObjects", "Sims3StoreObjects" };

        public const int kPerTick = 8;          // objects per tick (each one goes to every mod subscriber)
        public const long kBudgetUs = 2000;     // and at most this much sim-thread time per tick, once one object went
        public const int kMaxObjects = 4096;    // per lot (fail closed: more objects are left out and counted, never looped)

        // the harness agent's assemblies (Ts3Agent loader, Ts3AgentPlugin[_<hot suffix>], tools/harness/build-agent.ts)
        public const string kAgentPrefix = "Ts3Agent";

        // a delegate's target assembly: replayed to = a mod (not EA, not ours, not the harness agent). Same EA set as AutShadow's
        // kGameModules.
        public static bool IsModSubscriber(string assembly, string ours)
        {
            if (string.IsNullOrEmpty(assembly)) return false;
            if (assembly == ours || assembly.StartsWith(kAgentPrefix, StringComparison.Ordinal)) return false;
            return Array.IndexOf(kEa, assembly) < 0;
        }

        // per lot: null = spread over ticks, else why it goes at once. Household rule: a household lot, the active lot, a lot with a
        // household or selected Sim on it, or no active household (unknown scope = household) never waits.
        public static string AtOnce(bool activeHhKnown, bool householdLot, bool activeLot, bool householdSimOnLot)
        {
            if (!activeHhKnown) return "unknown";
            if (householdLot) return "household-lot";
            if (activeLot) return "active-lot";
            if (householdSimOnLot) return "household-sim";
            return null;
        }

        // one more object this tick?
        public static bool Take(bool atOnce, int doneThisTick, long usedUs)
        {
            if (atOnce) return true;
            if (doneThisTick == 0) return true;
            return doneThisTick < kPerTick && usedUs < kBudgetUs;
        }

        // whole literal formats, so queue.ts preflight can check the queue regexes against the build
        public static string Queued(ulong lot, int objects, int handlers, int cut)
        {
            return "cloudedmodplaced: queued lot=0x" + lot.ToString("X16") + " objects=" + objects + " handlers=" + handlers + " mode=pending" + (cut > 0 ? " cut=" + cut : "");
        }

        public static string Done(ulong lot, int objects, int handlers, string mode, int ticks, double msMax, int throws, int cut)
        {
            return "cloudedmodplaced: done lot=0x" + lot.ToString("X16") + " objects=" + objects + " handlers=" + handlers + " mode=" + mode
                + " ticks=" + ticks + " ms-max=" + msMax.ToString("F2") + " throws=" + throws + (cut > 0 ? " cut=" + cut : "");
        }
    }
}
