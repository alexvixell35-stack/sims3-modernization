using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // tripfavfood_force (docs/2299): two Sims of our own, one stands for the Sim at home and one for the same Sim on the trip. The trip one turns, EA's MergeOccults
    // brings it home and EA's AddOccultType(fromRestore) makes the occult object there. Then: what would the cure give back? Both Sims are disposed.
    public static partial class Handlers
    {
        static void RegisterForceTripFavFood() { Dispatcher.Register("tripfavfood_force", TffForce); }

        static object TffForce(Args a)
        {
            RequireLive();
            int tested = 0, good = 0;
            string text = "";
            foreach (OccultTypes t in new OccultTypes[] { OccultTypes.Vampire, OccultTypes.Mermaid })
            {
                SimDescription home = null, trip = null;
                try
                {
                    home = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, GameUtils.GetCurrentWorld(), uint.MaxValue);
                    trip = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, GameUtils.GetCurrentWorld(), uint.MaxValue);
                    FavoriteFoodType human = FavoriteFoodType.None;
                    foreach (FavoriteFoodType f in Enum.GetValues(typeof(FavoriteFoodType)))
                        if (f != FavoriteFoodType.None && f != FavoriteFoodType.VampireFood && f != FavoriteFoodType.Kelp) { human = f; break; }
                    home.FavoriteFood = human;
                    trip.FavoriteFood = human;
                    if (!trip.OccultManager.AddOccultType(t, false, false, false)) { text += t + " not possible; "; continue; }
                    home.FavoriteFood = trip.FavoriteFood;   // SimDescription.CopyCoreFileds, which EA runs before the merge
                    home.OccultManager.MergeOccults(trip.OccultManager);
                    if (!home.OccultManager.AddOccultType(t, false, false, true)) { text += t + " not restored; "; continue; }
                    FavoriteFoodType back = home.OccultManager.PreviousFavoriteFood;   // OnRemoval sets exactly this; the vampire's needs a body
                    if (t == OccultTypes.Mermaid) { home.OccultManager.RemoveOccultType(t); back = home.FavoriteFood; }
                    tested++;
                    if (back == human) good++;
                    text += t + ": " + human + " before, " + back + " after the cure; ";
                }
                finally
                {
                    if (home != null) home.Dispose(true, false, true);
                    if (trip != null) trip.Dispose(true, false, true);
                }
            }
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["verdict"] = "verdict: " + (tested == 0 ? "NOT TESTED" : good == tested ? "FIXED" : good == 0 ? "BROKEN" : "HALF") + " (switch " + a.Str("sw", "unknown") + ")";
            d["line"] = "tripfavfood: " + text + d["verdict"];
            return d;
        }
    }
}
