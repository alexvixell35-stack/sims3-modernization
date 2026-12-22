using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // omnifedleak_force (repro omnifedleak-force, docs/2115): an Omni Plant's fed item (OmniPlant.FedObject) is destroyed
    // only by PostHarvest. EA's Dispose chain leaves it out of the world, and a Re-Feed overwrites it.
    //   {op: "setup"}        the selected Sim; makes a Mature Omni Plant 1.5 m in front of it the way EA's own code makes a
    //                        plant (GardenSoil + Omni Plant seed + Plant.CreatePlantFromSeed + SetGrowthState), and feeds it
    //                        an apple the way DoFeed.Run does (FedObject = item, SetPosition, RemoveFromWorld).
    //   {op: "dispose"}      counters taken, then EA's Destroy on the plant (HarvestPlant.Dispose -> Plant.Dispose).
    //   {op: "read"}         line "omnifedleak force dispose (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + deltas.
    //                        BROKEN = the plant is gone and its fed item still exists, in no world and no inventory (would
    //                        up); FIXED = the fed item went with the plant (fixed dispose up).
    //   {op: "refeed"}       the Sim's queue is cancelled; a second fed Mature plant; a second apple into the Sim's inventory, set in use as Feed.Run does;
    //                        EA's OmniPlant+DoFeed queued on the Sim with it (the Sim walks to the plant and feeds it).
    //   {op: "refeed_read"}  line "omnifedleak force refeed (switch off|on): ...; verdict: BROKEN|FIXED|NOTRUN" + deltas.
    //                        BROKEN = the plant holds the new item and the first one is nobody's; FIXED = the first one is
    //                        back in the Sim's inventory (or destroyed); NOTRUN = the feed has not happened (route failed
    //                        or still queued). Informational: the queue's verdict rules use the dispose arm.
    //   {op: "undo"}         cancels a queued feed and destroys everything the steps made.
    public static partial class Handlers
    {
        static void RegisterForceOmniFedLeak() { Dispatcher.Register("omnifedleak_force", ForceOmniFedLeak); }

        const int kOffWould = 27412, kOffRefeed = 27413, kOffDispose = 27414, kOffErr = 27415;
        static Sim sOffSim;
        static OmniPlant sOffPlant, sOffPlant2;
        static GameObject sOffFedA, sOffFedA2, sOffFedB;
        static InteractionInstance sOffFeed;
        static int[] sOffBase, sOffBase2;

        static int[] OffCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kOffErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool OffGone(GameObject o) { return o == null || o.HasBeenDestroyed; }

        static GameObject OffApple()
        {
            IngredientData d;
            if (!IngredientData.NameToDataMap.TryGetValue("Apple", out d) || d == null) throw new McpException("omnifedleak_force: no Apple ingredient data");
            GameObject o = Ingredient.Create(d);
            if (o == null) throw new McpException("omnifedleak_force: Ingredient.Create(Apple) returned null");
            return o;
        }

        // A Mature Omni Plant at pos, made the way EA's own code makes a plant outside the Plant interaction.
        static OmniPlant OffMakePlant(Sim sim, Vector3 pos)
        {
            Soil soil = GlobalFunctions.CreateObjectOutOfWorld("GardenSoil") as Soil;
            if (soil == null) throw new McpException("omnifedleak_force: GardenSoil not created");
            soil.AddToWorld();
            soil.SetOwnerLot(sim.LotCurrent);
            soil.SetPlanted();
            soil.SetPosition(pos);
            IGameObject seed = PlantableNonIngredient.Create(PlantableNonIngredientData.GetSeedDataForName("Omni Plant"), Sims3.Gameplay.Objects.Quality.Nice, true, PlayerDisclosure.Exposed);
            OmniPlant plant = seed == null ? null : Plant.CreatePlantFromSeed(seed, soil, sim) as OmniPlant;
            if (seed != null) seed.Destroy();
            if (plant == null) { soil.Destroy(); throw new McpException("omnifedleak_force: Omni Plant not created (World Adventures / seed data missing?)"); }
            plant.SetGrowthState(PlantGrowthState.Mature);
            return plant;
        }

        // What DoFeed.Run does with the item once it is out of the inventory.
        static void OffFeedDirect(OmniPlant plant, GameObject item)
        {
            plant.FedObject = item as IOmniPlantFeedable;
            if (plant.FedObject == null) throw new McpException("omnifedleak_force: the apple is not IOmniPlantFeedable");
            item.SetPosition(plant.Position);
            item.RemoveFromWorld();
        }

        static Vector3 OffSpot(Sim s) { return s.Position + s.ForwardVector * 1.5f; }

        static string OffSwitch() { return ModOn("omnifedleak") == true ? "on" : "off"; }

        static object ForceOmniFedLeak(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["destroyed"] = OffUndo(); return r; }
            if (op == "setup")
            {
                OffUndo();
                Sim sim = PlumbBob.SelectedActor;
                if (sim == null || sim.HasBeenDestroyed || sim.Inventory == null || sim.LotCurrent == null) throw new McpException("omnifedleak_force: no selected Sim in the world");
                sOffSim = sim;
                sOffPlant = OffMakePlant(sim, OffSpot(sim));
                sOffFedA = OffApple();
                OffFeedDirect(sOffPlant, sOffFedA);
                r["sim"] = sim.FullName; r["plant_state"] = sOffPlant.GrowthState.ToString(); r["fed_in_world"] = sOffFedA.InWorld; r["fed_in_inventory"] = sOffFedA.InInventory;
                return r;
            }
            if (sOffSim == null) throw new McpException("omnifedleak_force: run op setup first");
            if (op == "dispose")
            {
                if (sOffPlant == null || sOffPlant.HasBeenDestroyed || OffGone(sOffFedA)) throw new McpException("omnifedleak_force: run op setup before dispose");
                sOffBase = (int[])OffCounters().Clone();
                sOffPlant.Destroy();
                r["plant_destroyed"] = sOffPlant.HasBeenDestroyed;
                return r;
            }
            if (op == "read")
            {
                if (sOffBase == null || sOffPlant == null) throw new McpException("omnifedleak_force: run op dispose before read");
                int[] c = OffCounters();
                int would = c[kOffWould] - sOffBase[kOffWould], fixedN = c[kOffDispose] - sOffBase[kOffDispose], err = c[kOffErr] - sOffBase[kOffErr];
                bool plantGone = sOffPlant.HasBeenDestroyed, fedGone = OffGone(sOffFedA);
                bool orphan = !fedGone && !sOffFedA.InWorld && !sOffFedA.InInventory;
                string verdict = err > 0 || !plantGone ? "NOBUG" : orphan && would > 0 && fixedN == 0 ? "BROKEN" : fedGone && fixedN > 0 && would == 0 ? "FIXED" : "NOBUG";
                r["line"] = "omnifedleak force dispose (switch " + OffSwitch() + "): plant destroyed " + plantGone + ", fed item destroyed with it " + fedGone
                    + ", fed item left in no world and no inventory " + orphan + "; would " + would + ", fixed dispose " + fixedN + ", errors " + err + "; verdict: " + verdict;
                r["would_27412"] = would; r["fixed_dispose_27414"] = fixedN; r["errors_27415"] = err;
                return r;
            }
            if (op == "refeed")
            {
                OffUndoRefeed();
                Sim sim = sOffSim;
                if (sim.HasBeenDestroyed || sim.Inventory == null) throw new McpException("omnifedleak_force: the Sim is gone");
                Type doFeed = typeof(OmniPlant).GetNestedType("DoFeed", BindingFlags.Public | BindingFlags.NonPublic);
                FieldInfo single = doFeed == null ? null : doFeed.GetField("Singleton", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                FieldInfo feedable = doFeed == null ? null : doFeed.GetField("Feedable", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                InteractionDefinition def = single == null ? null : single.GetValue(null) as InteractionDefinition;
                if (def == null || feedable == null) throw new McpException("omnifedleak_force: OmniPlant+DoFeed not found");
                if (sim.InteractionQueue != null) sim.InteractionQueue.CancelAllInteractions(); // the feed starts now, not after what the Sim was doing
                sOffPlant2 = OffMakePlant(sim, OffSpot(sim));
                sOffFedA2 = OffApple();
                OffFeedDirect(sOffPlant2, sOffFedA2);
                sOffFedB = OffApple();
                if (!sim.Inventory.TryToAdd(sOffFedB) || !sim.Inventory.SetInUse(sOffFedB)) throw new McpException("omnifedleak_force: the second apple did not go into the inventory");
                InteractionInstance inst = def.CreateInstance(sOffPlant2, sim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                feedable.SetValue(inst, sOffFedB);
                sOffBase2 = (int[])OffCounters().Clone();
                sOffFeed = inst;
                r["queued"] = sim.InteractionQueue.Add(inst);
                return r;
            }
            if (op != "refeed_read") throw new McpException("omnifedleak_force: op setup|dispose|read|refeed|refeed_read|undo");
            if (sOffBase2 == null || sOffPlant2 == null) throw new McpException("omnifedleak_force: run op refeed before refeed_read");
            {
                int[] c = OffCounters();
                int would = c[kOffWould] - sOffBase2[kOffWould], fixedN = c[kOffRefeed] - sOffBase2[kOffRefeed], err = c[kOffErr] - sOffBase2[kOffErr];
                bool fedNew = !sOffPlant2.HasBeenDestroyed && object.ReferenceEquals(sOffPlant2.FedObject, sOffFedB);
                bool oldGone = OffGone(sOffFedA2), oldInInv = !oldGone && sOffFedA2.InInventory, oldOrphan = !oldGone && !sOffFedA2.InWorld && !sOffFedA2.InInventory;
                string verdict = !fedNew ? "NOTRUN" : err > 0 ? "NOBUG" : oldOrphan && would > 0 && fixedN == 0 ? "BROKEN" : !oldOrphan && fixedN > 0 && would == 0 ? "FIXED" : "NOBUG";
                r["line"] = "omnifedleak force refeed (switch " + OffSwitch() + "): plant holds the new item " + fedNew + ", old item back in the inventory " + oldInInv
                    + ", old item destroyed " + oldGone + ", old item left in no world and no inventory " + oldOrphan + "; would " + would + ", fixed refeed " + fixedN
                    + ", errors " + err + "; verdict: " + verdict;
                r["would_27412"] = would; r["fixed_refeed_27413"] = fixedN; r["errors_27415"] = err;
                return r;
            }
        }

        static void OffKill(GameObject o, ref int n)
        {
            if (OffGone(o)) return;
            try
            {
                if (o.InInventory && sOffSim != null && !sOffSim.HasBeenDestroyed && sOffSim.Inventory != null)
                {
                    if (sOffSim.Inventory.GetInUse(o)) sOffSim.Inventory.SetNotInUse(o);
                    sOffSim.Inventory.TryToRemove(o);
                }
                o.Destroy();
                n++;
            }
            catch (Exception) { }
        }

        static int OffUndoRefeed()
        {
            int n = 0;
            try
            {
                if (sOffFeed != null && sOffSim != null && !sOffSim.HasBeenDestroyed && sOffSim.InteractionQueue != null && sOffSim.InteractionQueue.HasInteraction(sOffFeed))
                    sOffSim.InteractionQueue.CancelAllInteractions();
            }
            catch (Exception) { }
            sOffFeed = null;
            // The plant first: with the fix on its Dispose takes the fed item along; whatever is left is destroyed here.
            OffKill(sOffPlant2, ref n); OffKill(sOffFedA2, ref n); OffKill(sOffFedB, ref n);
            sOffPlant2 = null; sOffFedA2 = null; sOffFedB = null; sOffBase2 = null;
            return n;
        }

        static int OffUndo()
        {
            int n = OffUndoRefeed();
            OffKill(sOffPlant, ref n); OffKill(sOffFedA, ref n);
            sOffPlant = null; sOffFedA = null; sOffBase = null;
            return n;
        }
    }
}
