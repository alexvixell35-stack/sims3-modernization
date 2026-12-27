using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Seasons;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // repro_hospitalexactcost (repro hospitalexactcost-forced, docs/2105): a Sim whose household funds equal the flu shot's
    // cost when the stage ends, the case EA's Hospital+GetFluShot.InRabbitHole bills (FamilyFunds > cost) although its Test
    // let the Sim in (FamilyFunds < cost greys out).
    //   {op: "push"}  the selected Sim gets EA's Hospital+GetFluShot (private class, its Singleton) on the nearest hospital,
    //                 queued as a player order; funds are set to exactly the cost first (EA's Test passes at funds == cost).
    //                 Answer line "hospitalexactcost repro push: sim=... cost=200 funds=200 unpaid=0 season=... queued=True".
    //   {op: "state"} line "hospitalexactcost repro: inside=True|False funds=... unpaid=..." where inside = the flu shot is the
    //                 Sim's current interaction and its timed stage has started (PortionComplete > 0).
    //   {op: "pin"}   funds set to exactly the cost again (inside the stage, so nothing bought on the way changes the case);
    //                 line "hospitalexactcost repro pin: funds=200 cost=200".
    //                 Spring and Summer are changed to Fall first (EA's Test refuses the shot then) and UnpaidBills starts at 0.
    //   {op: "restore"} the season from before the test.
    // The switch is set by the repro's patches steps, never here.
    public static partial class Handlers
    {
        static void RegisterReproHospitalCost() { Dispatcher.Register("repro_hospitalexactcost", ReproHospitalCost); }

        static ulong sRhcSim;

        static Type RhcFluType() { return typeof(Hospital).GetNestedType("GetFluShot", BindingFlags.Public | BindingFlags.NonPublic); }

        static int RhcCost()
        {
            Type t = RhcFluType();
            FieldInfo f = t != null ? t.GetField("kCostOfFluShot", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
            if (f == null) throw new McpException("hospitalexactcost repro: Hospital+GetFluShot.kCostOfFluShot not found");
            return (int)f.GetValue(null);
        }

        static void RhcPin(Sim me, int cost)
        {
            int funds = me.Household.FamilyFunds;
            if (funds != cost) me.Household.ModifyFamilyFunds(cost - funds);
        }

        static Season? sRhcSeason;  // the season before the test, when it had to change it

        // EA's GetFluShot.Definition.Test refuses in Spring and Summer (Hospital.cs:278): the test plays in Fall.
        static void RhcAutumn()
        {
            if (!SeasonsManager.Enabled) return;
            Season now = SeasonsManager.CurrentSeason;
            if (now != Season.Spring && now != Season.Summer) return;
            if (!sRhcSeason.HasValue) sRhcSeason = now;
            SeasonsManager.ForceRequestSeason(Season.Fall);
        }

        static object ReproHospitalCost(Args a)
        {
            RequireLive();
            string op = a.Str("op", "state");
            Dictionary<string, object> res = Util.Obj();
            Sim me = PlumbBob.SelectedActor;
            if (me == null || me.Household == null) throw new McpException("hospitalexactcost repro: no selected Sim");
            int cost = RhcCost();
            if (op == "push")
            {
                Hospital best = null;
                float bestD = float.MaxValue;
                foreach (Hospital h in Sims3.Gameplay.Queries.GetObjects<Hospital>())
                {
                    if (h == null || !h.InWorld) continue;
                    float dd = (h.Position - me.Position).LengthSqr();
                    if (dd < bestD) { bestD = dd; best = h; }
                }
                if (best == null) throw new McpException("hospitalexactcost repro: no hospital in this world");
                FieldInfo sf = RhcFluType().GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                InteractionDefinition def = sf != null ? sf.GetValue(null) as InteractionDefinition : null;
                if (def == null) throw new McpException("hospitalexactcost repro: GetFluShot.Singleton not found");
                RhcAutumn();
                RhcPin(me, cost);
                me.UnpaidBills = 0;
                InteractionInstanceParameters ip = new InteractionInstanceParameters(new InteractionObjectPair(def, best), me,
                    new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                GreyedOutTooltipCallback why = null;
                string test = def.Test(ref ip, ref why).ToString();
                InteractionInstance ii = def.CreateInstance(best, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                bool queued = ii != null && me.InteractionQueue.Add(ii);
                sRhcSim = me.SimDescription.SimDescriptionId;
                res["line"] = "hospitalexactcost repro push: sim=" + me.FullName + " cost=" + cost + " funds=" + me.Household.FamilyFunds + " unpaid=" + me.UnpaidBills
                    + " season=" + (SeasonsManager.Enabled ? SeasonsManager.CurrentSeason.ToString() : "none") + " test=" + test + " queued=" + queued;
                if (!queued) throw new McpException((string)res["line"]);
                return res;
            }
            if (op == "restore")
            {
                if (sRhcSeason.HasValue && SeasonsManager.Enabled) SeasonsManager.ForceRequestSeason(sRhcSeason.Value);
                res["line"] = "hospitalexactcost repro restore: season put back=" + sRhcSeason.HasValue;
                sRhcSeason = null;
                return res;
            }
            if (me.SimDescription.SimDescriptionId != sRhcSim) throw new McpException("hospitalexactcost repro: no push for this Sim");
            if (op == "pin")
            {
                RhcPin(me, cost);
                res["line"] = "hospitalexactcost repro pin: funds=" + me.Household.FamilyFunds + " cost=" + cost;
                return res;
            }
            InteractionInstance cur = me.CurrentInteraction;
            bool inside = cur != null && cur.GetType() == RhcFluType() && cur.ActiveStage != null && cur.ActiveStage.PortionComplete(cur) > 0f;
            res["line"] = "hospitalexactcost repro: inside=" + inside + " funds=" + me.Household.FamilyFunds + " unpaid=" + me.UnpaidBills;
            return res;
        }
    }
}
