using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.Gameplay.TimeTravel;

namespace Ts3Fixes
{
    // docs/12573, script cost, same answers, on by default. [read in decompiled code]
    // travelercheck: the memory "Met the Time Traveller" is tested at every social interaction. EA first looks for the time traveller in
    //   every household of the town (SimDescription.Find) and only then asks whether the other Sim is that one. Now the other Sim's id is
    //   compared first; only the time traveller goes on to EA's test. [120615-120617]
    // Counters: would (off) / fixed (on) = tests that need no search / errors.
    public static partial class Fixes
    {
        const int kTvcSlot = 120615;

        static void ApplyTravelerCheck()
        {
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "IsTimeTravellerFeedbackFunction", typeof(TvcHook), "CheckHook", "CheckOrig");
        }

        // Is the answer "no" without a search? A false here always runs EA's test.
        static bool TvcOther(Event e)
        {
            try
            {
                Sim other = e == null ? null : e.TargetObject as Sim;
                CauseEffectService service = CauseEffectService.GetInstance();
                return other != null && other.SimDescription != null && service != null && service.GetTimeTravelerSimID() != other.SimDescription.SimDescriptionId;
            }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTvcSlot + 2]++; return false; }
        }

        class TvcHook
        {
            public static FeedbackResult CheckHook(Event e, ActiveDreamNode node)
            {
                if (!TvcOther(e)) return CheckOrig(e, node);
                if (!ShortcutOn("travelercheck")) { PatchCounters()[kTvcSlot]++; return CheckOrig(e, node); }
                PatchCounters()[kTvcSlot + 1]++;
                return new FeedbackResult(false);
            }
            public static FeedbackResult CheckOrig(Event e, ActiveDreamNode node) { return null; } // DreamsAndPromisesDelegateFunctions.IsTimeTravellerFeedbackFunction
        }
    }
}
