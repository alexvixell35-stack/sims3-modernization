using System;
using System.Reflection;

namespace Ts3Fixes
{
    // FS-14 rules without game types (game side: FarSimNraas.cs; decisions docs/355 §8.6), so tools/selftest/farsimnraas runs
    // them offline against a fake StoryProgression assembly.
    public static class FarSimNraasCore
    {
        // By name only, no reference and no NRaas method patched (docs/324 §4). Names [verified, docs/data/nraas-source-map.csv].
        public const string Asm = "NRaasStoryProgression";
        public static readonly string[] Types = {
            "NRaas.StoryProgressionSpace.Managers.ManagerSim",
            "NRaas.StoryProgressionSpace.Managers.ManagerHousehold",
            "NRaas.StoryProgressionSpace.Managers.ManagerSituation" };

        // Story actions guarded at EA's entry points; the wake counter of kind k is 4911 + k.
        public const int KAdd = 0, KRemove = 1, KJoin = 2, KLeave = 3, KAge = 4;
        public static readonly string[] kKindName = { "household add", "household remove", "job join", "job leave", "age-up" };

        // -1: StoryProgression not loaded; else how many of the manager types its assembly has (0-3).
        public static int Detect(Assembly[] loaded)
        {
            foreach (Assembly a in loaded)
            {
                if (a == null || a.GetName().Name != Asm) continue;
                int n = 0;
                foreach (string t in Types) if (a.GetType(t, false) != null) n++;
                return n;
            }
            return -1;
        }

        // docs/345 §14 compat rule: StoryProgression loaded (types found or not) while farsimnraas is off stands the machine down.
        public static bool CompatStandDown(int sp, bool on) { return sp >= 0 && !on; }

        public interface IPark
        {
            bool Asleep(object sim);           // held by FarHold or parked by FS-7 and not yet woken
            void Wake(object sim, int kind);   // FS-7's restore and the row released, before EA's body
        }

        // One story action reaching a Sim. The Sim wakes first; the action never waits and never owns a row (docs/324 §4 decision 4).
        public const int ANone = 0, AWake = 1, AOff = 2, AConflict = 3;
        public static int Touch(IPark p, object sim, int kind, bool on)
        {
            if (!p.Asleep(sim)) return ANone;
            if (!on) return AOff;              // read only: no wake with the switch off
            p.Wake(sim, kind);
            return p.Asleep(sim) ? AConflict : AWake;  // still parked after the wake: ownerConflict (docs/345 V1)
        }
    }
}
