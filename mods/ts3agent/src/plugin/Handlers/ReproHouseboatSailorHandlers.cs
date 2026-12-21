using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // repro_houseboatsailor {op: place|start|clear} (repro houseboatsailor-forced, docs/2193). Test step, Island Paradise.
    //   place: a human young adult / adult woman of the active household (not pregnant, not a plant Sim, household with room
    //     for a baby) is moved onto a houseboat lot (Lot.IsHouseboatLot: EA's game-placement search, Lot.GetRandomPosition +
    //     World.FindGoodLocation, kept only on that lot). Answer {mom, lot, on_houseboat}.
    //   start: EA's Pregnancy.Start(mom, dad) with dad = her partner, else any adult man of another household (the game's
    //     try-for-baby result); Start calls ApplyInitialMutationFactors (swapped), whose 0-100 roll of the 0-1 Sailor chance
    //     misses 99.7 %. Answer {forced_trait, on_houseboat}.
    //   clear: SimDescription.ClearPregnancyData() so the next arm can start again.
    public static partial class Handlers
    {
        static void RegisterReproHouseboatSailor() { Dispatcher.Register("repro_houseboatsailor", ReproHouseboatSailor); }

        static Sim sHbsMom;

        static object ReproHouseboatSailor(Args a)
        {
            RequireLive();
            string op = a.Str("op");
            Dictionary<string, object> r = Util.Obj();
            if (op == "place")
            {
                Household act = Household.ActiveHousehold;
                if (act == null) throw new McpException("repro_houseboatsailor: no active household");
                sHbsMom = null;
                foreach (Sim s in act.AllActors)
                {
                    SimDescription d = s.SimDescription;
                    if (d.IsHuman && d.IsFemale && (d.YoungAdult || d.Adult) && d.Pregnancy == null && !d.IsPlantSim) { sHbsMom = s; break; }
                }
                if (sHbsMom == null) throw new McpException("repro_houseboatsailor: no young adult / adult woman in the active household");
                if (!act.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human, 1, true)) throw new McpException("repro_houseboatsailor: the active household is full");
                foreach (Lot lot in LotManager.AllLots)
                {
                    if (lot == null || !lot.IsHouseboatLot()) continue;
                    for (int i = 0; i < 20; i++)
                    {
                        Vector3 start = lot.GetRandomPosition(true, false);
                        if (start == Vector3.Invalid) continue;
                        Vector3 pos, fwd;
                        if (!World.FindGoodLocation(sHbsMom.ObjectId, new World.FindGoodLocationParams(start), new ObjectGuid[0], out pos, out fwd) || LotManager.GetLotAtPoint(pos) != lot) continue;
                        sHbsMom.SetPosition(pos);
                        sHbsMom.SetForward(fwd);
                        r["mom"] = sHbsMom.FullName;
                        r["lot"] = lot.Name;
                        r["on_houseboat"] = sHbsMom.LotCurrent != null && sHbsMom.LotCurrent.IsHouseboatLot();
                        return r;
                    }
                }
                throw new McpException("repro_houseboatsailor: no houseboat lot with a free spot (Island Paradise world?)");
            }
            if (sHbsMom == null) throw new McpException("repro_houseboatsailor: run op place first");
            SimDescription md = sHbsMom.SimDescription;
            if (op == "clear") { md.ClearPregnancyData(); r["pregnant"] = md.Pregnancy != null; return r; }
            if (op != "start") throw new McpException("op: place, start or clear");
            SimDescription dad = md.Partner;
            if (dad == null || !dad.IsHuman)
                foreach (SimDescription d in SimDescription.GetSimDescriptionsInWorld())
                    if (d.IsHuman && d.IsMale && (d.YoungAdult || d.Adult) && d.Household != md.Household) { dad = d; break; }
            if (dad == null) throw new McpException("repro_houseboatsailor: no man to be the father");
            bool onBoat = sHbsMom.LotCurrent != null && sHbsMom.LotCurrent.IsHouseboatLot();
            if (!Pregnancy.Start(sHbsMom, dad)) throw new McpException("repro_houseboatsailor: EA's Pregnancy.Start refused (" + md.FullName + ")");
            r["forced_trait"] = md.Pregnancy != null ? md.Pregnancy.ForcedTrait.ToString() : "none";
            r["on_houseboat"] = onBoat;
            return r;
        }
    }
}
