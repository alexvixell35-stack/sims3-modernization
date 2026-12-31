using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // loadmenus (docs/12652), ON by default (EA bug). No tuning change, nothing new in a save.
    // GameObject.mInteractions is not saved. OnStartup and Sim.AddInteractions fill it again after a load; an entry EA adds later, while the game runs, is gone
    // unless its own load code adds it. Most have such code. These have none, and what they belong to is saved and goes on:
    //   the pizza deliverer at the door (Receive Pizza), Bonehilda at work (Chat, Dismiss, Chill Out), a performer's show (Watch), a street performer (starting a
    //   show by himself), a doctor's house call (Give Follow Up Exam).
    // A frozen Sim needs nothing: Sim.PostWorldLoadInit makes his statue anew in every load, with its two spells.
    // Here: once after a load the same entries are added while the state EA adds them in still holds.
    public static partial class Fixes
    {
        const int kLmWould = 121280;  // entries left out (off) / added again (on) / errors
        static readonly FieldInfo sLmShow = typeof(PerformerSituation).GetField("Broadcaster", kInstAll);

        static void ApplyLoadMenus()
        {
            if (sLmShow == null) AppliedLog().Add("loadmenus: PerformerSituation.Broadcaster was not found, Watch is left out");
            World.OnWorldLoadFinishedEventHandler -= LmLoaded;
            World.OnWorldLoadFinishedEventHandler += LmLoaded;
        }

        // By type, as EA's RemoveInteractionByType looks for them: many of EA's definitions count as equal to others.
        static int LmCount(GameObject o, InteractionDefinition d)
        {
            int n = 0;
            foreach (InteractionObjectPair p in o.Interactions)
                if (p.InteractionDefinition != null && p.InteractionDefinition.GetType() == d.GetType()) n++;
            return n;
        }

        static void LmAdd(GameObject o, InteractionDefinition d)
        {
            if (o == null || o.HasBeenDestroyed || LmCount(o, d) > 0) return;
            if (!ShortcutOn("loadmenus")) { PatchCounters()[kLmWould]++; return; }
            o.AddInteraction(d);
            PatchCounters()[kLmWould + 1]++;
        }

        static void LmSituation(Situation s)
        {
            if (s == null || s.SituationExited) return;
            PizzaDeliverySituation pizza = s as PizzaDeliverySituation;
            if (pizza != null)
            {
                // a delivery that was handed over has no entry any more (Receive Pizza takes it out)
                if (!pizza.DeliveredPizza && pizza.GetLeaf() is PizzaDeliverySituation.Waiting) LmAdd(pizza.Worker, PizzaDeliverySituation.ReceivePizza.Singleton);
                return;
            }
            BonehildaSituation maid = s as BonehildaSituation;
            if (maid != null)
            {
                if (!(maid.GetLeaf() is BonehildaSituation.Working)) return;
                LmAdd(maid.Bonehilda, BonehildaCoffin.ChatWithBonehilda.Singleton);
                LmAdd(maid.Bonehilda, BonehildaCoffin.DismissBonehildaSim.Singleton);
                LmAdd(maid.Bonehilda, BonehildaCoffin.ChillOut.Singleton);
                return;
            }
            PerformerSituation show = s as PerformerSituation;  // the broadcaster lives from PrepareShow to CleanUpShow, as the entry does
            if (show != null && sLmShow != null && sLmShow.GetValue(show) != null) LmAdd(show.Worker, PerformerSituation.Watch.Singleton);
        }

        static void LmSim(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.SimDescription == null) return;
            // not for one who moved in with a family: the show would freeze his motives and his own life (PerformerSituation)
            if (s.SimDescription.CreatedByService is PerformerBase && s.Household != null && s.Household.IsServiceNpcHousehold) LmAdd(s, PerformerSituation.AutonomouslyDecideToStartShow.Singleton);
            Medical doctor = s.Occupation as Medical;
            if (doctor == null || doctor.Jobs == null) return;
            foreach (Job j in doctor.Jobs)
            {
                MedicalJob call = j as MedicalJob;
                if (call == null || call.PendingTasks == null || !call.PendingTasks.Contains(TaskId.HouseCall) || call.TargetSim == null || call.TargetSim.HasBeenDestroyed) continue;
                LmAdd(call.TargetSim, Medical.GiveFollowUpExamInteraction.Singleton);
                LmAdd(s, Medical.GiveFollowUpExamInteraction.Singleton);  // EA gives it to the doctor too
            }
        }

        static void LmLoaded(object sender, EventArgs e)
        {
            if (Situation.sAllSituations != null)
                foreach (Situation s in new List<Situation>(Situation.sAllSituations))
                {
                    try { LmSituation(s); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kLmWould + 2]++; }
                }
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                try { LmSim(s); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLmWould + 2]++; }
            }
        }
    }
}
