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
    // moneytree_saveload is for the save and load repro: cansave; census counts the money trees of the world; mark, before a load,
    // keeps the counters; loadread, after it, tells what the pass of that load found; overwatch runs NRaas Overwatch's own pass.
    public static partial class Handlers
    {
        static void RegisterForceMoneyTreeSeed()
        {
            Dispatcher.Register("moneytree_saveload", FmtqSaveLoad);
            Dispatcher.Register("moneytreeseed_force", delegate (Args a) { return FmtqRun(a, 0); });
            Dispatcher.Register("moneytreestuck_force", delegate (Args a) { return FmtqRun(a, 1); });
        }

        static readonly string[] kFmtqSwitch = { "moneytreeseed", "moneytreestuck" };
        static readonly int[] kFmtqWould = { 109000, 109003 };
        const BindingFlags kFmtqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFmtqBase;
        static bool sFmtqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FmtqPick(params Sim[] not)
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

        static readonly List<GameObject> sFmtqMade = new List<GameObject>();
        static readonly List<GameObject> sFmtqHad = new List<GameObject>();
        static MoneyTree[] sFmtqTree;
        static HarvestPlant sFmtqApple;
        static Sim sFmtqSim;
        static bool sFmtqTrait, sFmtqSkill;
        static readonly List<TraitNames> sFmtqOut = new List<TraitNames>();   // his own traits that made room for the Gatherer trait
        static string sFmtqWhat;
        static readonly FieldInfo sFmtqChance = typeof(TraitTuning).GetField("kGathererTraitExtraHarvestablesChance", kFmtqAll);
        static float sFmtqWas = -1f;

        static void FmtqWhat(string s) { sFmtqWhat = s; }

        // A plant in new soil on the active household's lot. The plant keeps the seed.
        static HarvestPlant FmtqPlant(IGameObject seed)
        {
            Lot lot = Sim.ActiveActor.LotHome;
            Soil soil = GlobalFunctions.CreateObjectOutOfWorld("GardenSoil") as Soil;
            if (soil == null || seed == null || lot == null) throw new McpException("no soil, seed or home lot");
            soil.SetPosition(lot.GetRandomPosition(false, true));
            soil.AddToWorld();
            soil.SetOwnerLot(lot);
            soil.SetPlanted();
            sFmtqMade.Add(soil);
            HarvestPlant p = Plant.CreatePlantFromSeed(seed, soil, null) as HarvestPlant;
            if (p == null) throw new McpException("no plant");
            sFmtqMade.Insert(0, p);
            return p;
        }

        static int FmtqHanging(HarvestPlant p)
        {
            int n = 0;
            foreach (Slot s in p.GetContainmentSlots()) if (p.GetContainedObject(s) != null) n++;
            return n;
        }

        static void FmtqEmpty(HarvestPlant p)
        {
            p.RemoveHarvestStateTimeoutAlarm();
            foreach (Slot s in p.GetContainmentSlots())
            {
                GameObject g = p.GetContainedObject(s) as GameObject;
                if (g != null) { g.UnParent(); g.Destroy(); }
            }
        }

        // Two ripe money trees with bags on them.
        static void FmtqMake()
        {
            sFmtqTree = new MoneyTree[2];
            for (int i = 0; i < 2; i++)
            {
                sFmtqTree[i] = FmtqPlant(PlantableNonIngredient.Create(PlantableNonIngredientData.NameToDataMap["Money Tree Seed"])) as MoneyTree;
                if (sFmtqTree[i] == null) throw new McpException("the money tree seed gave another plant");
                sFmtqTree[i].SetGrowthState(PlantGrowthState.Harvest);
                if (FmtqHanging(sFmtqTree[i]) == 0) throw new McpException("a ripe money tree without bags");
            }
        }

        // EA refuses a trait that conflicts with one he has, or when he has all the traits of his age (most adults do): those that are in
        // the way go out until undo.
        static void FmtqGatherer(TraitManager m)
        {
            Trait other;
            while (m.IsConflictingTrait(TraitNames.GathererTrait, out other)) FmtqTakeOut(m, other);
            foreach (Trait t in new List<Trait>(m.List))
            {
                if (!m.TraitsMaxed()) break;
                if (t.IsVisible && !t.IsReward) FmtqTakeOut(m, t);
            }
            m.AddElement(TraitNames.GathererTrait);
        }

        static void FmtqTakeOut(TraitManager m, Trait t)
        {
            sFmtqOut.Add(t.Guid);
            m.RemoveElement(t.Guid);
            if (m.HasElement(t.Guid)) throw new McpException("a trait could not be taken out");
        }

        // A Gatherer harvests both, the first with harvestextras on, the second with EA's own harvest. The chance for extras is 1 meanwhile.
        static string FmtqHarvestBoth()
        {
            sFmtqSim = FmtqPick();
            sFmtqHad.Clear();
            sFmtqHad.AddRange(sFmtqSim.Inventory.FindAll<GameObject>(false));
            sFmtqTrait = !sFmtqSim.TraitManager.HasElement(TraitNames.GathererTrait);
            if (sFmtqTrait) FmtqGatherer(sFmtqSim.TraitManager);
            sFmtqSkill = sFmtqSim.SkillManager.GetElement(SkillNames.Gardening) == null;
            if (sFmtqSkill) sFmtqSim.SkillManager.AddElement(SkillNames.Gardening);
            if (!sFmtqSim.TraitManager.HasElement(TraitNames.GathererTrait)) throw new McpException("no Gatherer trait, " + sFmtqOut.Count + " traits taken out");
            if (sFmtqSim.SkillManager.GetElement(SkillNames.Gardening) == null) throw new McpException("no Gardening skill");
            System.Collections.IDictionary sw = AppDomain.CurrentDomain.GetData("ts3fixes.switches") as System.Collections.IDictionary;
            if (sw == null) throw new McpException("ts3fixes switches missing");
            bool had = sw.Contains("harvestextras");
            object was = had ? sw["harvestextras"] : null;
            string said = "";
            sFmtqWas = (float)sFmtqChance.GetValue(null);
            try
            {
                sFmtqChance.SetValue(null, 1f);
                for (int i = 0; i < 2; i++)
                {
                    sw["harvestextras"] = i == 0;
                    MoneyTree t = sFmtqTree[i];
                    int bags = FmtqHanging(t);
                    string error = "none";
                    t.RemoveHarvestStateTimeoutAlarm();   // EA's interaction does this first
                    try { t.DoHarvest(sFmtqSim, true, null); } catch (NullReferenceException e) { error = e.GetType().Name; }
                    said += (i == 0 ? "harvestextras: " : "; EA's harvest: ") + bags + " bags, script error " + error;
                }
            }
            finally
            {
                sFmtqChance.SetValue(null, sFmtqWas);
                if (had) sw["harvestextras"] = was; else sw.Remove("harvestextras");
            }
            int seeds = 0;
            foreach (GameObject g in sFmtqSim.Inventory.FindAll<GameObject>(false)) if (g is PlantableNonIngredient && !sFmtqHad.Contains(g)) seeds++;
            return said + "; bonus seeds in the pockets " + seeds;
        }

        static bool FmtqStuck(HarvestPlant p)
        {
            return p != null && !p.HasBeenDestroyed && p.Alive && p.GrowthState == PlantGrowthState.Harvest && FmtqHanging(p) == 0 && !p.HarvestableDeletionInProgress
                && (AlarmHandle)typeof(HarvestPlant).GetField("mHarvestStateTimeoutAlarm", kFmtqAll).GetValue(p) == AlarmHandle.kInvalidHandle;
        }

        static int[] sFmtqMark;   // the three counters of moneytreestuck before a load

        static int[] FmtqStuckCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 109005) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return new int[] { c[109003], c[109004], c[109005] };
        }

        // After a load the old references are dead, so every money tree of the world is counted.
        static void FmtqCount(out int all, out int stuck, out int young)
        {
            all = 0; stuck = 0; young = 0;
            foreach (MoneyTree t in Sims3.Gameplay.Queries.GetObjects<MoneyTree>())
            {
                if (t == null || t.HasBeenDestroyed) continue;
                all++;
                if (FmtqStuck(t)) stuck++;
                if (t.GrowthState == PlantGrowthState.Mature) young++;
            }
        }

        // NRaas Overwatch's delayed load pass over all harvest plants; null = Overwatch is not in the game.
        static Type FmtqOverwatch()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("NRaas.OverwatchSpace.Loadup.CleanupHarvestPlant", false);
                if (t != null) return t;
            }
            return null;
        }

        // cansave = EA would write a save without asking first.
        static object FmtqSaveLoad(Args a)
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
            if (op == "mark") { sFmtqMark = FmtqStuckCounters(); r["marked"] = true; return r; }
            int all, stuck, young;
            FmtqCount(out all, out stuck, out young);
            if (op == "loadread")
            {
                // The pass of the load runs before Overwatch's (which is delayed), so its counters tell the state EA's load left.
                if (sFmtqMark == null) throw new McpException("moneytree_saveload: run op mark before the load");
                int[] c = FmtqStuckCounters();
                int would = c[0] - sFmtqMark[0], fixd = c[1] - sFmtqMark[1], err = c[2] - sFmtqMark[2];
                sFmtqMark = null;
                r["line"] = "moneytree_saveload load (switch " + (ModOn("moneytreestuck") == true ? "on" : "off") + "): the pass of this load left " + would + " stuck trees alone, repaired " + fixd + ", errors " + err
                    + "; now money trees " + all + ", stuck " + stuck + ", growing the next bags " + young + "; NRaas Overwatch " + (FmtqOverwatch() != null ? "installed" : "not installed")
                    + "; verdict: " + (err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 && stuck == 0 ? "FIXED" : "NOBUG");
                return r;
            }
            if (op == "overwatch")
            {
                Type ow = FmtqOverwatch();
                if (ow == null) { r["line"] = "Overwatch pass: not installed"; return r; }
                foreach (MoneyTree t in Sims3.Gameplay.Queries.GetObjects<MoneyTree>())
                {
                    if (t == null || t.HasBeenDestroyed || !t.Alive) continue;
                    t.SetGrowthState(PlantGrowthState.Harvest);
                    FmtqEmpty(t);
                }
                int before, after;
                FmtqCount(out all, out before, out young);
                ow.GetMethod("OnDelayedWorldLoadFinished").Invoke(Activator.CreateInstance(ow), null);
                FmtqCount(out all, out after, out young);
                r["line"] = "Overwatch pass: stuck before " + before + ", after " + after + ", growing the next bags " + young;
                return r;
            }
            if (op != "census") throw new McpException("moneytree_saveload: op cansave|census|mark|loadread|overwatch");
            r["line"] = "moneytree_saveload census (switch " + (ModOn("moneytreestuck") == true ? "on" : "off") + "): money trees " + all + ", stuck " + stuck + ", growing the next bags " + young
                + "; verdict: " + (stuck > 0 ? "BROKEN" : young > 0 ? "FIXED" : "NOBUG");
            return r;
        }

        static object FmtqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFmtqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FmtqUndo(); sFmtqSet = true; FmtqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFmtqSet; FmtqUndo(); return r; }
            if (!sFmtqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 109005) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFmtqBase = (int[])c.Clone(); FmtqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFmtqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFmtqWould[part];
            int would = c[ws] - sFmtqBase[ws], fixd = c[ws + 1] - sFmtqBase[ws + 1], err = c[ws + 2] - sFmtqBase[ws + 2];
            bool bug;
            string detail = FmtqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FmtqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFmtqSwitch[part];
            switch (sw)
            {
                case "moneytreeseed":
                {
                    FmtqMake();
                    r["trees"] = 2;
                    break;
                }
                case "moneytreestuck":
                {
                    FmtqMake();
                    FmtqEmpty(sFmtqTree[0]);   // as the failed harvest leaves it
                    sFmtqApple = FmtqPlant(Ingredient.Create(IngredientData.NameToDataMap["Apple"], Quality.Neutral, true, PlayerDisclosure.Exposed));
                    sFmtqApple.SetGrowthState(PlantGrowthState.Harvest);
                    FmtqEmpty(sFmtqApple);     // another plant in the same state: not touched
                    r["bags_on_second_tree"] = FmtqHanging(sFmtqTree[1]);
                    break;
                }
            }
        }

        static void FmtqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFmtqSwitch[part];
            switch (sw)
            {
                case "moneytreeseed":
                {
                    FmtqWhat(FmtqHarvestBoth());
                    break;
                }
                case "moneytreestuck":
                {
                    FmtqWhat("one tree empty, one with bags");
                    break;
                }
            }
        }

        static string FmtqRead(int part, out bool bug)
        {
            if (part == 0)
            {
                bug = FmtqStuck(sFmtqTree[0]) && FmtqStuck(sFmtqTree[1]);
                return sFmtqWhat + "; trees left empty for good: " + ((FmtqStuck(sFmtqTree[0]) ? 1 : 0) + (FmtqStuck(sFmtqTree[1]) ? 1 : 0));
            }
            bug = FmtqStuck(sFmtqTree[0]);
            int bags = FmtqHanging(sFmtqTree[1]);
            if (bags == 0 || !FmtqStuck(sFmtqApple)) throw new McpException("the pass touched the tree with bags or the other plant");
            int again = 0;
            if (!bug)
            {
                sFmtqTree[0].SetGrowthState(PlantGrowthState.Harvest);   // the next ripe state, as EA's growth sets it
                again = FmtqHanging(sFmtqTree[0]);
                if (again == 0) bug = true;
            }
            return sFmtqWhat + "; after the pass the empty one is " + (bug ? "still empty" : "growing, next harvest " + again + " bags") + ", the other keeps " + bags;
        }

        static void FmtqUndo()
        {
            if (sFmtqSim != null && !sFmtqSim.HasBeenDestroyed)
            {
                foreach (GameObject g in sFmtqSim.Inventory.FindAll<GameObject>(false)) if ((g is HarvestMoneyBag || g is PlantableNonIngredient) && !sFmtqHad.Contains(g)) g.Destroy();
                if (sFmtqTrait) sFmtqSim.TraitManager.RemoveElement(TraitNames.GathererTrait);
                foreach (TraitNames t in sFmtqOut) sFmtqSim.TraitManager.AddElement(t);
                if (sFmtqSkill) sFmtqSim.SkillManager.RemoveElement(SkillNames.Gardening);
            }
            foreach (GameObject g in sFmtqMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFmtqMade.Clear(); sFmtqHad.Clear(); sFmtqOut.Clear();
            sFmtqTree = null; sFmtqApple = null; sFmtqSim = null; sFmtqWhat = null; sFmtqTrait = false; sFmtqSkill = false;
            sFmtqSet = false; sFmtqBase = null;
        }
    }
}
