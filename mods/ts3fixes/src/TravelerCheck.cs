using Sims3.Gameplay.TimeTravel;

namespace Ts3Fixes
{
    // docs/12573, script cost, same answers, on by default. [read in decompiled code]
    // travelercheck: the memory "Met the Time Traveller" is tested at every social interaction and asks CauseEffectService.IsTimeTravelerInUse.
    //   Until the time traveller has come for the first time his id is 0; EA still searches every household, and then every urn in the
    //   world, for a Sim with the id 0. Now the answer for the id 0 is no without a search. The memory's own test
    //   (IsTimeTravellerFeedbackFunction) is compiled before this mod loads and cannot be swapped. [120615-120617]
    // Counters: would (off) / fixed (on) = tests that need no search / errors.
    public static partial class Fixes
    {
        const int kTvcSlot = 120615;

        static void ApplyTravelerCheck()
        {
            Patch(typeof(CauseEffectService), "IsTimeTravelerInUse", typeof(TvcHook), "InUseHook", "InUseOrig");
        }

        class TvcHook
        {
            public bool InUseHook()
            {
                if (((CauseEffectService)(object)this).GetTimeTravelerSimID() != 0UL) return InUseOrig();
                if (!ShortcutOn("travelercheck")) { PatchCounters()[kTvcSlot]++; return InUseOrig(); }
                PatchCounters()[kTvcSlot + 1]++;
                return false;
            }
            public bool InUseOrig() { return false; } // CauseEffectService.IsTimeTravelerInUse
        }
    }
}
