using System.Collections.Generic;

namespace Ts3Fixes
{
    // Pure rules behind CloudedGeneric.cs GnFacts / GnJudge (docs/376 GC-2, test audit docs/393 gap 4). Sims are passed through
    // the shell's predicates (exempt = HouseholdExempt: household, selected or unknown scope), so a mutant here is testable offline.
    public static class CloudedGenericCore
    {
        public delegate bool Is<T>(T x);
        public delegate T Up<T>(T x);
        public delegate bool Lazy();

        // Sims using / referencing it: any Sim = busy; a household-scope one = household (first one ends the walk)
        public static void Sims<T>(List<T> l, Is<T> exempt, CloudedCore.BehaviourFacts f)
        {
            if (l == null) return;
            foreach (T s in l) { f.Busy = true; if (exempt(s)) { f.Household = true; return; } }
        }

        // one holder (inventory owner): null = none
        public static void Holder<T>(T s, Is<T> exempt, CloudedCore.BehaviourFacts f) where T : class
        {
            if (s == null) return;
            f.Busy = true;
            if (exempt(s)) f.Household = true;
        }

        // parent chain up to the first Sim (held / carried); longer than kParentHops = unreadable (a loop never spins)
        public const int kParentHops = 32;
        public static void Parents<T>(T start, Up<T> up, Is<T> isSim, Is<T> exempt, CloudedCore.BehaviourFacts f) where T : class
        {
            int hops = 0;
            for (T q = start; q != null; q = up(q))
            {
                if (isSim(q)) { f.Busy = true; if (exempt(q)) f.Household = true; break; }
                if (++hops > kParentHops) { f.Unreadable = true; f.Why = "parent chain"; break; }
            }
        }

        // one alarm callback: catch-up list = known; target local and (park off, or its code stays on the lot) = local; else out
        public const int kAlarmKnown = 0, kAlarmLocal = 1, kAlarmOut = 2;
        public static int Alarm(bool known, bool targetLocal, bool parkOn, Lazy reachLocal)
        {
            if (known) return kAlarmKnown;
            return targetLocal && (!parkOn || reachLocal()) ? kAlarmLocal : kAlarmOut;
        }
        public static void CountAlarm(CloudedCore.BehaviourFacts f, int kind)
        {
            if (kind == kAlarmKnown) f.AlarmsKnown++;
            else if (kind == kAlarmLocal) f.AlarmsLocal++;
            else f.AlarmsOut++;
        }

        // M4: framework assemblies hold no game objects
        public static bool ScannableName(string n) { return n != "mscorlib" && !n.StartsWith("System") && !n.StartsWith("Mono."); }

        // one log line per type, more only for pins up to the cap
        public static bool LogLine(bool first, bool pins, int pinLines, int max) { return first || (pins && pinLines < max); }
    }
}
