using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.RabbitHoles;

namespace Ts3Agent
{
    // repro_spraytanresult (repro spraytanresult-forced, docs/2104): a Day Spa spray tan the player cancels during the stay,
    // the case where EA's AfterExitingRabbitHole still shows the "looks great" notice with no tan applied.
    //   {op: "push"}  the selected Sim gets EA's DaySpa.GetSprayTanInRabbitHole on the nearest Day Spa (a DaySpa, or a combo
    //                 rabbit hole holding one), queued as a player order. Family funds are topped up to the cost first when
    //                 lower (EA's Test refuses otherwise). Answer line "spraytanresult repro push: sim=... spa=... queued=True".
    //   {op: "state"} line "spraytanresult repro: running=True|False paid=True|False funds=..." where running = the Sim's
    //                 current interaction is the spray tan, paid = funds dropped by the cost since the push (EA's InRabbitHole
    //                 charges right before the tanning stage starts). The repro waits on "running=True paid=True", then
    //                 cancels with cancel_interactions (the player's X on the queue). The switch is set by the repro's patches
    //                 steps, never here.
    public static partial class Handlers
    {
        static void RegisterReproSprayTan() { Dispatcher.Register("repro_spraytanresult", ReproSprayTan); }

        static int sRstFunds = -1;
        static ulong sRstSim;

        static RabbitHole RstFindSpa(Sim me)
        {
            RabbitHole best = null;
            float bestD = float.MaxValue;
            foreach (RabbitHole rh in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
            {
                if (rh == null || !rh.InWorld) continue;
                if (!(rh is DaySpa) && rh.GetType().Name.IndexOf("DaySpa", StringComparison.Ordinal) < 0) continue;
                float dd = (rh.Position - me.Position).LengthSqr();
                if (dd < bestD) { bestD = dd; best = rh; }
            }
            return best;
        }

        static object ReproSprayTan(Args a)
        {
            RequireLive();
            string op = a.Str("op", "state");
            Dictionary<string, object> res = Util.Obj();
            Sim me = PlumbBob.SelectedActor;
            if (me == null || me.Household == null) throw new McpException("spraytanresult repro: no selected Sim");
            int cost = DaySpa.GetSprayTanInRabbitHole.kTanningCost;
            if (op == "push")
            {
                RabbitHole spa = RstFindSpa(me);
                if (spa == null) throw new McpException("spraytanresult repro: no Day Spa in this world");
                if (me.Household.FamilyFunds < cost + 50) me.Household.ModifyFamilyFunds(cost + 50 - me.Household.FamilyFunds);
                InteractionInstance ii = DaySpa.GetSprayTanInRabbitHole.Singleton.CreateInstance(spa, me,
                    new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                bool queued = ii != null && me.InteractionQueue.Add(ii);
                sRstFunds = me.Household.FamilyFunds;
                sRstSim = me.SimDescription.SimDescriptionId;
                res["line"] = "spraytanresult repro push: sim=" + me.FullName + " spa=" + spa.GetType().Name + " funds=" + sRstFunds + " queued=" + queued;
                if (!queued) throw new McpException((string)res["line"]);
                return res;
            }
            if (sRstFunds < 0 || me.SimDescription.SimDescriptionId != sRstSim) throw new McpException("spraytanresult repro: no push for this Sim");
            bool running = me.CurrentInteraction is DaySpa.GetSprayTanInRabbitHole;
            int funds = me.Household.FamilyFunds;
            res["line"] = "spraytanresult repro: running=" + running + " paid=" + (funds <= sRstFunds - cost) + " funds=" + funds;
            return res;
        }
    }
}
