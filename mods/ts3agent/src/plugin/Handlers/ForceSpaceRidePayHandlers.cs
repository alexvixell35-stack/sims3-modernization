using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // Forced repro for docs/12253 (ops setup|trigger|read|undo; read prints "spacesimpay force (switch off|on): ...; verdict:
    // BROKEN|FIXED|NOBUG" with the counter deltas since trigger). A townsperson on a community lot takes EA's own ride order.
    public static partial class Handlers
    {
        static void RegisterForceSpaceRidePay()
        {
            Dispatcher.Register("spacesimpay_force", delegate (Args a) { return FsprdRun(a); });
        }

        const BindingFlags kFsprdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsprdBase;
        static bool sFsprdSet, sFsprdBegan;
        static Sim sFsprdSim;
        static SpaceSimulator sFsprdRide;
        static int sFsprdPaid, sFsprdCost;
        static float sFsprdMinutes;
        static string sFsprdWhy;  // null when the order ended by itself

        static object FsprdRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsprdUndo(); sFsprdSet = true; FsprdSetup(r); return r; }
            if (op == "undo") { r["undone"] = sFsprdSet; FsprdUndo(); return r; }
            if (!sFsprdSet) throw new McpException("spacesimpay_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115282) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsprdBase = (int[])c.Clone(); FsprdGo(); return r; }
            if (op != "read") throw new McpException("spacesimpay_force: op setup|trigger|read|undo");
            if (sFsprdBase == null) throw new McpException("spacesimpay_force: run op trigger before read");
            if (sFsprdWhy != null) throw new McpException("spacesimpay_force: no result: " + sFsprdWhy);
            int would = c[115280] - sFsprdBase[115280], fixd = c[115281] - sFsprdBase[115281], err = c[115282] - sFsprdBase[115282];
            bool? on = ModOn("spacesimpay");
            bool full = sFsprdBegan && sFsprdMinutes >= SpaceSimulator.kTimeRideLasts, paid = sFsprdPaid == sFsprdCost;
            string verdict = err > 0 || !paid ? "NOBUG" : would > 0 && fixd == 0 && !sFsprdBegan ? "BROKEN" : fixd > 0 && would == 0 && full ? "FIXED" : "NOBUG";
            r["line"] = "spacesimpay force (switch " + (on == true ? "on" : "off") + "): a ride on a community lot: paid " + sFsprdPaid + " of " + sFsprdCost + ", ride began " + sFsprdBegan
                + ", full time " + full + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err; r["minutes"] = sFsprdMinutes;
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
            sFsprdSim.InteractionQueue.CancelAllInteractions();
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf("space") < 0) continue;
                GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (o == null) continue;
                sFsprdRide = o as SpaceSimulator;
                if (sFsprdRide != null) break;
                o.Destroy();
            }
            if (sFsprdRide == null) throw new McpException("no space simulator in the catalogue (pack missing?)");
            if (!GlobalFunctions.PlaceAtGoodLocation(sFsprdRide, new World.FindGoodLocationParams(sFsprdSim.Position), false)) throw new McpException("no room for the space simulator near the test Sim");
            Lot owner = sFsprdRide.GetOwnerLot();
            if (owner == null || owner.Household != null || !owner.IsCommunityLot) throw new McpException("the space simulator does not belong to the community lot");
            r["placed"] = true;
        }

        // EA's order "Ride Alone", low speed (nobody is sick after it), and a task that watches it.
        static void FsprdGo()
        {
            sFsprdCost = (int)typeof(SpaceSimulator).GetField("kCostOfRide", kFsprdAll).GetValue(null);
            object item = Activator.CreateInstance(typeof(SpaceSimulator.RideItems), new object[] { SpaceSimulator.RideType.Low, sFsprdCost, "Low" });
            Type d = typeof(SpaceSimulator.Ride).GetNestedType("RideAloneDefinition", kFsprdAll);
            InteractionDefinition def = (InteractionDefinition)Activator.CreateInstance(d, new object[] { item });
            Sim sim = sFsprdSim;
            int before = sim.FamilyFunds;
            sFsprdPaid = 0; sFsprdBegan = false; sFsprdMinutes = 0f; sFsprdWhy = "the order did not end";
            InteractionInstance ride = def.CreateInstance(sFsprdRide, sim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (!sim.InteractionQueue.Add(ride)) { sFsprdWhy = "the Sim did not take the order"; return; }
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                try
                {
                    DateAndTime at = SimClock.CurrentTime();
                    while (!sim.HasBeenDestroyed && sim.InteractionQueue.HasInteraction(ride))
                    {
                        if (ride.StandardEntryCalled && !sFsprdBegan) { sFsprdBegan = true; at = SimClock.CurrentTime(); }
                        Simulator.Sleep(0u);
                    }
                    if (sFsprdSim != sim) return;  // undone meanwhile
                    if (sFsprdBegan) sFsprdMinutes = SimClock.ElapsedTime(TimeUnit.Minutes, at);
                    sFsprdPaid = before - sim.FamilyFunds;
                    sFsprdWhy = sFsprdPaid == 0 ? "the Sim did not get to the payment (no way there, or the order was dropped)" : null;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { sFsprdWhy = e.GetType().Name + ": " + e.Message; }
            }));
        }

        static void FsprdUndo()
        {
            if (sFsprdSim != null && !sFsprdSim.HasBeenDestroyed) sFsprdSim.InteractionQueue.CancelAllInteractions();
            if (sFsprdRide != null && !sFsprdRide.HasBeenDestroyed) sFsprdRide.Destroy();
            sFsprdSim = null; sFsprdRide = null; sFsprdSet = false; sFsprdBase = null;
        }
    }
}
