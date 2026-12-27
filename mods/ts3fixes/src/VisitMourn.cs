using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12564, EA bug fix, on by default. [read in decompiled VisitSituation, SocialTest]
    // gardenpraise: a guest who starts his visit outdoors gets the topic "Compliment Garden" with himself as its parameter;
    //   EA's test compares the host's home with the parameter's home, so it is false for every host. After EA's answer: true when
    //   the target lives on the lot where the guest is and a living plant stands there. [120553-120555] would / fixed / errors
    public static partial class Fixes
    {
        const int kVmGarden = 120553;

        // from ApplyTuned
        static void ApplyVisitMourn()
        {
            if (ShortcutOn("gardenpraise"))
                Patch(typeof(SocialTest), "TestComplimentGarden", new Type[] { typeof(Sim), typeof(Sim), typeof(ActiveTopic), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(VmGardenHook), "PraiseHook", "PraiseOrig");
        }

        // Counts first (no array); the array is made only on a lot that has plants.
        static bool VmGarden(Lot lot)
        {
            if (lot.CountObjects<Plant>() == 0) return false;
            foreach (Plant p in lot.GetObjects<Plant>()) if (p != null && p.Alive) return true;
            return false;
        }

        public class VmGardenHook
        {
            public static bool PraiseHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (PraiseOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback)) return true;
                try
                {
                    if (actor == null || target == null || topic == null || topic.Parameter != actor.SimDescription) return false;
                    Lot lot = actor.LotCurrent;
                    if (lot == null || target.LotHome != lot || !VmGarden(lot)) return false;
                    bool on = ShortcutOn("gardenpraise");
                    PatchCounters()[on ? kVmGarden + 1 : kVmGarden]++;
                    return on;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVmGarden + 2]++; return false; }
            }
            public static bool PraiseOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives SocialTest.TestComplimentGarden
        }
    }
}
