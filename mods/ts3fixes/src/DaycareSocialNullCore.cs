namespace Ts3Fixes
{
    // Game-independent rule of daycaresocialnull (DaycareSocialNull.cs, docs/2492). Self-check: tools/selftest/daycaresocialnull.
    public static class DaycareSocialNullCore
    {
        // Does EA's Household.TriggerSocialWorkerForChildAbuse throw on this daycare child? It adds
        // SimDescription.Find(id).CreatedSim unchecked and then calls a method on it.
        // mutant: ["missing Sim passes","return !descFound || !simFound;","return !descFound;"]
        public static bool EaThrows(bool descFound, bool simFound)
        {
            return !descFound || !simFound;
        }

        // What the hook does. kEa = EA's body, kOwn = the same check over EA's guarded DaycareWorkdaySituation.ChildSims.
        public const int kEa = 0, kOwn = 1;
        // mutant: ["fix runs when off","if (!on) return kEa;",""]
        public static int Decide(bool on, bool anyBadChild)
        {
            if (!on) return kEa;
            return anyBadChild ? kOwn : kEa;
        }
    }
}
