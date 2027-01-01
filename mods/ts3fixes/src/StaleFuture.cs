using System;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.TimeTravel;

namespace Ts3Fixes
{
    // docs/2308 stalefuture: Household.Remove tells FutureDescendantService.HouseholdSimRemoved, which reads the service's data without a null check.
    //   NRaas Traveler (v90) makes a new service while the world shuts down; the way to the main menu then clears only the data. In the next new game
    //   the first Household.Remove throws, which stops Household.Startup half way. Without data there is no descendant to forget, so the call can end.
    public static partial class Fixes
    {
        static readonly FieldInfo sStaleFutureData = typeof(FutureDescendantService).GetField("sPersistableData", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplyStaleFuture()
        {
            if (sStaleFutureData != null) Patch(typeof(FutureDescendantService), "HouseholdSimRemoved", new Type[] { typeof(SimDescription) }, typeof(StaleFutureHook), "RemovedHook", "RemovedOrig");
        }

        public class StaleFutureHook
        {
            public void RemovedHook(SimDescription sd)
            {
                if (sStaleFutureData.GetValue(null) == null && ShortcutOn("stalefuture")) return;
                RemovedOrig(sd);
            }

            public void RemovedOrig(SimDescription sd) { }   // receives EA's body
        }
    }
}
