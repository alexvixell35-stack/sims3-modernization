using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // promaway (tuning kPromAway, docs/2979): an hour before the prom EA sends every teen of the town there, except those of the played
    // household. For them a limousine comes, and it takes only the teens who stand on the home lot at that moment. A teen who is still in the
    // park or at a friend's house after school misses the prom without a word. Those teens go by themselves now, with the call and the
    // priority EA uses for a played Sim when the limousine arrives: it is below an order of the player, which comes first.
    public static partial class Fixes
    {
        static readonly FieldInfo sPaPlace = typeof(PromSituation).GetField("mLocation", kInstAll);
        static int sPaSent;

        static void ApplyPromAway()
        {
            if (sPaPlace == null) { AppliedLog().Add("promaway: PromSituation.mLocation not found, off"); return; }
            Patch(typeof(PromSituation), "PushAllNpcTeensToLocation", typeof(PromAwayHook), "PushHook", "PushOrig");
        }

        public class PromAwayHook
        {
            public void PushHook()
            {
                PushOrig();
                if (ShortcutOn("promaway")) PaSend((PromSituation)(object)this);
            }
            public void PushOrig() { } // receives PromSituation.PushAllNpcTeensToLocation's original header
        }

        static void PaSend(PromSituation prom)
        {
            try
            {
                Household home = Household.ActiveHousehold;
                RabbitHole place = sPaPlace.GetValue(prom) as RabbitHole;
                if (home == null || place == null) return;
                foreach (Sim s in home.Sims)
                {
                    if (!s.SimDescription.Teen || s.LotCurrent == home.LotHome || s.LotCurrent == place.LotCurrent || s.IsAtWork || s.SimDescription.IsEnrolledInBoardingSchool()
                        || s.InteractionQueue.HasInteractionOfType(PromSituation.GoToProm.Singleton) || s.InteractionQueue.GetCurrentInteraction() is CarpoolManager.GetInCarpool) continue;
                    prom.ForceSituationSpecificInteraction(place, s, PromSituation.GoToProm.Singleton, null, null, null);
                    DiagLine("promaway: a teen who is not at home goes to the prom alone, " + ++sPaSent);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { DiagLine("promaway: " + e.GetType().Name + " " + e.Message); }
        }
    }
}
