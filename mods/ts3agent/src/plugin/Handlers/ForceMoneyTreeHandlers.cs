using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.TuningValues;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros for docs/12200 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The plants stand on the active household's lot; undo takes them away, and the harvester's new items, trait and skill.
    // moneytree_saveload (ops cansave|census) counts the money trees of the world for the save and load repro.
    public static partial class Handlers
    {
        static void RegisterForceMoneyTree()
        {
            Dispatcher.Register("moneytree_saveload", FmtSaveLoad);
            Dispatcher.Register("moneytreeseed_force", delegate (Args a) { return FmtRun(a, 0); });
            Dispatcher.Register("moneytreestuck_force", delegate (Args a) { return FmtRun(a, 1); });
        }

        static readonly string[] kFmtSwitch = { "moneytreeseed", "moneytreestuck" };
        static readonly int[] kFmtWould = { 109000, 109003 };
        const BindingFlags kFmtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFmtBase;
        static bool sFmtSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FmtPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        static readonly List<GameObject> sFmtMade = new List<GameObject>();
        static readonly List<GameObject> sFmtHad = new List<GameObject>();
        static MoneyTree[] sFmtTree;
        static HarvestPlant sFmtApple;
        static Sim sFmtSim;
        static bool sFmtTrait, sFmtSkill;
        static readonly List<TraitNames> sFmtOut = new List<TraitNames>();   // his own traits that made room for the Gatherer trait
        static string sFmtWhat;
        static readonly FieldInfo sFmtChance = typeof(TraitTuning).GetField("kGathererTraitExtraHarvestablesChance", kFmtAll);
        static float sFmtWas = -1f;

        static void FmtWhat(string s) { sFmtWhat = s; }

        // A plant in new soil on the active household's lot. The plant keeps the seed.
        static HarvestPlant FmtPlant(IGameObject seed)
        {
            Lot lot = Sim.ActiveActor.LotHome;
            Soil soil = GlobalFunctions.CreateObjectOutOfWorld("GardenSoil") as Soil;
            if (soil == null || seed == null || lot == null) throw new McpException("no soil, seed or home lot");
            soil.SetPosition(lot.GetRandomPosition(false, true));
            soil.AddToWorld();
            soil.SetOwnerLot(lot);
            soil.SetPlanted();
            sFmtMade.Add(soil);
            HarvestPlant p = Plant.CreatePlantFromSeed(seed, soil, null) as HarvestPlant;
            if (p == null) throw new McpException("no plant");
            sFmtMade.Insert(0, p);
            return p;
        }

        static int FmtHanging(HarvestPlant p)
        {
            int n = 0;
            foreach (Slot s in p.GetContainmentSlots()) if (p.GetContainedObject(s) != null) n++;
            return n;
        }

        static void FmtEmpty(HarvestPlant p)
        {
            p.RemoveHarvestStateTimeoutAlarm();
            foreach (Slot s in p.GetContainmentSlots())
            {
                GameObject g = p.GetContainedObject(s) as GameObject;
                if (g != null) { g.UnParent(); g.Destroy(); }
            }
        }

        // Two ripe money trees with bags on them.
        static void FmtMake()
        {
            sFmtTree = new MoneyTree[2];
            for (int i = 0; i < 2; i++)
            {
                sFmtTree[i] = FmtPlant(PlantableNonIngredient.Create(PlantableNonIngredientData.NameToDataMap["Money Tree Seed"])) as MoneyTree;
                if (sFmtTree[i] == null) throw new McpException("the money tree seed gave another plant");
                sFmtTree[i].SetGrowthState(PlantGrowthState.Harvest);
                if (FmtHanging(sFmtTree[i]) == 0) throw new McpException("a ripe money tree without bags");
            }
        }

        // EA refuses a trait that conflicts with one he has, or when he has all the traits of his age (most adults do): those that are in
        // the way go out until undo.
        static void FmtGatherer(TraitManager m)
        {
            Trait other;
            while (m.IsConflictingTrait(TraitNames.GathererTrait, out other)) FmtTakeOut(m, other);
            foreach (Trait t in new List<Trait>(m.List))
            {
                if (!m.TraitsMaxed()) break;
                if (t.IsVisible && !t.IsReward) FmtTakeOut(m, t);
            }
            m.AddElement(TraitNames.GathererTrait);
        }

        static void FmtTakeOut(TraitManager m, Trait t)
        {
            sFmtOut.Add(t.Guid);
            m.RemoveElement(t.Guid);
            if (m.HasElement(t.Guid)) throw new McpException("a trait could not be taken out");
        }

        // A Gatherer harvests both, the first with harvestextras on, the second with EA's own harvest. The chance for extras is 1 meanwhile.
        static string FmtHarvestBoth()
        {
            sFmtSim = FmtPick();
            sFmtHad.Clear();
            sFmtHad.AddRange(sFmtSim.Inventory.FindAll<GameObject>(false));
            sFmtTrait = !sFmtSim.TraitManager.HasElement(TraitNames.GathererTrait);
            if (sFmtTrait) FmtGatherer(sFmtSim.TraitManager);
            sFmtSkill = sFmtSim.SkillManager.GetElement(SkillNames.Gardening) == null;
            if (sFmtSkill) sFmtSim.SkillManager.AddElement(SkillNames.Gardening);
            if (!sFmtSim.TraitManager.HasElement(TraitNames.GathererTrait)) throw new McpException("no Gatherer trait, " + sFmtOut.Count + " traits taken out");
            if (sFmtSim.SkillManager.GetElement(SkillNames.Gardening) == null) throw new McpException("no Gardening skill");
            System.Collections.IDictionary sw = AppDomain.CurrentDomain.GetData("ts3fixes.switches") as System.Collections.IDictionary;
            if (sw == null) throw new McpException("ts3fixes switches missing");
            bool had = sw.Contains("harvestextras");
            object was = had ? sw["harvestextras"] : null;
            string said = "";
            sFmtWas = (float)sFmtChance.GetValue(null);
            try
            {
                sFmtChance.SetValue(null, 1f);
                for (int i = 0; i < 2; i++)
                {
                    sw["harvestextras"] = i == 0;
                    MoneyTree t = sFmtTree[i];
                    int bags = FmtHanging(t);
                    string error = "none";
                    t.RemoveHarvestStateTimeoutAlarm();   // EA's interaction does this first
                    try { t.DoHarvest(sFmtSim, true, null); } catch (NullReferenceException e) { error = e.GetType().Name; }
                    said += (i == 0 ? "harvestextras: " : "; EA's harvest: ") + bags + " bags, script error " + error;
                }
            }
            finally
            {
                sFmtChance.SetValue(null, sFmtWas);
                if (had) sw["harvestextras"] = was; else sw.Remove("harvestextras");
            }
            int seeds = 0;
            foreach (GameObject g in sFmtSim.Inventory.FindAll<GameObject>(false)) if (g is PlantableNonIngredient && !sFmtHad.Contains(g)) seeds++;
            return said + "; bonus seeds in the pockets " + seeds;
        }

        static bool FmtStuck(HarvestPlant p)
        {
            return p != null && !p.HasBeenDestroyed && p.Alive && p.GrowthState == PlantGrowthState.Harvest && FmtHanging(p) == 0 && !p.HarvestableDeletionInProgress
                && (AlarmHandle)typeof(HarvestPlant).GetField("mHarvestStateTimeoutAlarm", kFmtAll).GetValue(p) == AlarmHandle.kInvalidHandle;
        }

        // moneytree_saveload: census = the money trees of the world (after a load the old references are dead, so all are counted);
        // cansave = EA would write a save without asking first.
        static object FmtSaveLoad(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            string op = a.Str("op", "census");
            if (op == "cansave")
            {
                string why = null;
                Sims3.UI.IOptionsModel om = Sims3.Gameplay.UI.Responder.Instance.OptionsModel;
                bool asks = Sims3.Gameplay.UI.Responder.Instance.HudModel.CheckForEmergency(ref why);
                r["cansave"] = !asks && om.CanSaveGame() && !om.SaveGameInProgress && Sims3.UI.UIManager.GetModalWindow() == null;
                r["emergency"] = why;
                return r;
            }
            if (op != "census") throw new McpException("moneytree_saveload: op cansave|census");
            int all = 0, stuck = 0, young = 0;
            foreach (MoneyTree t in Sims3.Gameplay.Queries.GetObjects<MoneyTree>())
            {
                if (t == null || t.HasBeenDestroyed) continue;
                all++;
                if (FmtStuck(t)) stuck++;
                if (t.GrowthState == PlantGrowthState.Mature) young++;
            }
            r["line"] = "moneytree_saveload census (switch " + (ModOn("moneytreestuck") == true ? "on" : "off") + "): money trees " + all + ", stuck " + stuck + ", growing the next bags " + young
                + "; verdict: " + (stuck > 0 ? "BROKEN" : young > 0 ? "FIXED" : "NOBUG");
            return r;
        }

        static object FmtRun(Args a, int part)
        {
            RequireLive();
            string sw = kFmtSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FmtUndo(); sFmtSet = true; FmtSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFmtSet; FmtUndo(); return r; }
            if (!sFmtSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 109005) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFmtBase = (int[])c.Clone(); FmtTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFmtBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFmtWould[part];
            int would = c[ws] - sFmtBase[ws], fixd = c[ws + 1] - sFmtBase[ws + 1], err = c[ws + 2] - sFmtBase[ws + 2];
            bool bug;
            string detail = FmtRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FmtSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFmtSwitch[part];
            switch (sw)
            {
                case "moneytreeseed":
                {
                    FmtMake();
                    r["trees"] = 2;
                    break;
                }
                case "moneytreestuck":
                {
                    FmtMake();
                    FmtEmpty(sFmtTree[0]);   // as the failed harvest leaves it
                    sFmtApple = FmtPlant(Ingredient.Create(IngredientData.NameToDataMap["Apple"], Quality.Neutral, true, PlayerDisclosure.Exposed));
                    sFmtApple.SetGrowthState(PlantGrowthState.Harvest);
                    FmtEmpty(sFmtApple);     // another plant in the same state: not touched
                    r["bags_on_second_tree"] = FmtHanging(sFmtTree[1]);
                    break;
                }
            }
        }

        static void FmtTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFmtSwitch[part];
            switch (sw)
            {
                case "moneytreeseed":
                {
                    FmtWhat(FmtHarvestBoth());
                    break;
                }
                case "moneytreestuck":
                {
                    FmtWhat("one tree empty, one with bags");
                    break;
                }
            }
        }

        static string FmtRead(int part, out bool bug)
        {
            if (part == 0)
            {
                bug = FmtStuck(sFmtTree[0]) && FmtStuck(sFmtTree[1]);
                return sFmtWhat + "; trees left empty for good: " + ((FmtStuck(sFmtTree[0]) ? 1 : 0) + (FmtStuck(sFmtTree[1]) ? 1 : 0));
            }
            bug = FmtStuck(sFmtTree[0]);
            int bags = FmtHanging(sFmtTree[1]);
            if (bags == 0 || !FmtStuck(sFmtApple)) throw new McpException("the pass touched the tree with bags or the other plant");
            int again = 0;
            if (!bug)
            {
                sFmtTree[0].SetGrowthState(PlantGrowthState.Harvest);   // the next ripe state, as EA's growth sets it
                again = FmtHanging(sFmtTree[0]);
                if (again == 0) bug = true;
            }
            return sFmtWhat + "; after the pass the empty one is " + (bug ? "still empty" : "growing, next harvest " + again + " bags") + ", the other keeps " + bags;
        }

        static void FmtUndo()
        {
            if (sFmtSim != null && !sFmtSim.HasBeenDestroyed)
            {
                foreach (GameObject g in sFmtSim.Inventory.FindAll<GameObject>(false)) if ((g is HarvestMoneyBag || g is PlantableNonIngredient) && !sFmtHad.Contains(g)) g.Destroy();
                if (sFmtTrait) sFmtSim.TraitManager.RemoveElement(TraitNames.GathererTrait);
                foreach (TraitNames t in sFmtOut) sFmtSim.TraitManager.AddElement(t);
                if (sFmtSkill) sFmtSim.SkillManager.RemoveElement(SkillNames.Gardening);
            }
            foreach (GameObject g in sFmtMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFmtMade.Clear(); sFmtHad.Clear(); sFmtOut.Clear();
            sFmtTree = null; sFmtApple = null; sFmtSim = null; sFmtWhat = null; sFmtTrait = false; sFmtSkill = false;
            sFmtSet = false; sFmtBase = null;
        }
    }
}
