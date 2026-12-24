using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro for docs/12253 (ops setup|trigger|read|undo; read prints "spacesimpay force (switch off|on): ...; verdict:
    // BROKEN|FIXED|NOBUG" with the counter deltas since trigger). SIMULATED: no installed pack has the simulator, so EA's class is put on a
    // base game body on a community lot, and trigger itself, in one command, makes the object and does the payment step of EA's Ride.Run for a townsperson there. Nobody rides.
    public static partial class Handlers
    {
        static void RegisterForceSpaceRidePay()
        {
            Dispatcher.Register("spacesimpay_force", FsprdRun);
        }

        const BindingFlags kFsprdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsprdBase;
        static bool sFsprdSet, sFsprdFails;
        static Sim sFsprdSim;
        static SpaceSimulator sFsprdRide;
        static int sFsprdPaid, sFsprdCost;
        delegate bool FsprdOwned(Sim a);

        static object FsprdRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsprdUndo(); sFsprdSet = true; return r; }
            if (op == "undo") { r["undone"] = sFsprdSet; FsprdUndo(); return r; }
            if (!sFsprdSet) throw new McpException("spacesimpay_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115282) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsprdBase = (int[])c.Clone(); FsprdSetup(r); FsprdGo(); return r; }
            if (op != "read") throw new McpException("spacesimpay_force: op setup|trigger|read|undo");
            if (sFsprdBase == null) throw new McpException("spacesimpay_force: run op trigger before read");
            int would = c[115280] - sFsprdBase[115280], fixd = c[115281] - sFsprdBase[115281], err = c[115282] - sFsprdBase[115282];
            bool? on = ModOn("spacesimpay");
            bool paid = sFsprdPaid == sFsprdCost;
            string verdict = err > 0 || !paid ? "NOBUG" : would > 0 && fixd == 0 && sFsprdFails ? "BROKEN" : fixd > 0 && would == 0 && !sFsprdFails ? "FIXED" : "NOBUG";
            r["line"] = "spacesimpay force (switch " + (on == true ? "on" : "off") + "): the payment step of a ride on a community lot (simulated): paid " + sFsprdPaid + " of " + sFsprdCost
                + ", then the order fails " + sFsprdFails + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsprdSetup(Dictionary<string, object> r)
        {
            Household mine = Household.ActiveHousehold;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsPregnant || s.SimDescription.IsRobot
                    || s.Service != null || s.SimDescription.AssignedRole != null || s.IsSleeping || s.Parent != null || s.Household == null || s.FamilyFunds < 1000) continue;
                Lot lot = s.LotCurrent;
                if (lot == null || lot.IsWorldLot || !lot.IsCommunityLot || lot.Household != null) continue;
                if (mine != null && mine.RealEstateManager.FindProperty(lot) != null) continue;  // on the player's own venue everybody rides free
                sFsprdSim = s;
                break;
            }
            if (sFsprdSim == null) throw new McpException("no adult townsperson with money on a community lot now");
            // the body of the base game's xylophone: the payment needs no slots and no animation
            sFsprdRide = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x593UL, 0x319E4F1Du, 0u), typeof(SpaceSimulator).FullName, null) as SpaceSimulator;
            if (sFsprdRide == null) throw new McpException("setup: the game makes no object with the class SpaceSimulator");
            if (!GlobalFunctions.PlaceAtGoodLocation(sFsprdRide, new World.FindGoodLocationParams(sFsprdSim.Position), false)) throw new McpException("no room for the space simulator near the test Sim");
            sFsprdRide.AddToWorld();
            Lot owner = sFsprdRide.GetOwnerLot();
            if (owner == null || owner.Household != null || !owner.IsCommunityLot) throw new McpException("setup: the space simulator does not belong to the community lot");
            if (mine != null && mine.RealEstateManager.FindProperty(owner) != null) throw new McpException("setup: the space simulator stands on a venue of the player");
            r["placed"] = true;
        }

        // The payment step of EA's Ride.Run, in EA's order: ask IsOwnedBy (our hook sits there), take the fee, pay the household of the lot.
        static void FsprdGo()
        {
            sFsprdCost = (int)typeof(SpaceSimulator).GetField("kCostOfRide", kFsprdAll).GetValue(null);
            FsprdOwned owned = (FsprdOwned)Delegate.CreateDelegate(typeof(FsprdOwned), sFsprdRide, typeof(SpaceSimulator).GetMethod("IsOwnedBy", kFsprdAll));  // bind-ok: private, not virtual
            Sim sim = sFsprdSim;
            int before = sim.FamilyFunds;
            sFsprdFails = false;
            if (!owned(sim))
            {
                sim.ModifyFunds(-sFsprdCost);
                Household to = sFsprdRide.GetOwnerLot().Household;
                if (to == null) sFsprdFails = true;  // EA calls ModifyFamilyFunds on it all the same: the order ends with an error here
                else to.ModifyFamilyFunds(sFsprdCost);
            }
            sFsprdPaid = before - sim.FamilyFunds;
        }

        static void FsprdUndo()
        {
            if (sFsprdSim != null && !sFsprdSim.HasBeenDestroyed && sFsprdPaid != 0) sFsprdSim.ModifyFunds(sFsprdPaid);
            if (sFsprdRide != null && !sFsprdRide.HasBeenDestroyed) sFsprdRide.Destroy();
            sFsprdSim = null; sFsprdRide = null; sFsprdSet = false; sFsprdBase = null; sFsprdPaid = 0; sFsprdFails = false;
        }
    }
}
