using System;
using Sims3.Gameplay.ActorSystems;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // tripfavfood (docs/2299, tuning kTripFavFood, on). A vampire's and a mermaid's favourite food is the occult one; OccultManager.PreviousFavoriteFood keeps the
    // human one for the cure. The way home from a trip copies the favourite food and the occult bits, but not that field: for a Sim who turned on the trip the occult
    // object made at home takes the vampire food or the kelp for the human favourite. The field comes along here, before EA's merge sets the bit.
    public static partial class Fixes
    {
        static int sTffErrors;

        static void ApplyTripFavFood()
        {
            Patch(typeof(OccultManager), "MergeOccults", new Type[] { typeof(OccultManager) }, typeof(TffHook), "MergeHook", "MergeOrig");
        }

        static bool TffTurned(OccultManager home, OccultManager trip, OccultTypes t) { return trip.HasOccultType(t) && !home.HasOccultType(t); }

        public class TffHook
        {
            public void MergeHook(OccultManager mergedManager)
            {
                try
                {
                    OccultManager home = (OccultManager)(object)this;
                    // also over an old value at home: EA never clears it after a cure
                    if (ShortcutOn("tripfavfood") && (TffTurned(home, mergedManager, OccultTypes.Vampire) || TffTurned(home, mergedManager, OccultTypes.Mermaid)))
                    {
                        FavoriteFoodType f = mergedManager.PreviousFavoriteFood;
                        if (f != FavoriteFoodType.None && f != FavoriteFoodType.VampireFood && f != FavoriteFoodType.Kelp) home.PreviousFavoriteFood = f;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { if (sTffErrors++ < 5) DiagLine("tripfavfood: error " + e.GetType().Name + ": " + e.Message); }
                MergeOrig(mergedManager);
            }
            public void MergeOrig(OccultManager mergedManager) { }
        }
    }
}
