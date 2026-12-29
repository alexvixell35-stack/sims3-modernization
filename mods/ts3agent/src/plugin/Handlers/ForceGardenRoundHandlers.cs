using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.ObjectComponents;

namespace Ts3Agent
{
    // Forced repros for docs/10100 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Plants made for the test on a home lot; the order stands in the queue for one question and never runs. Undo removes all.
    public static partial class Handlers
    {
        static void RegisterForceGardenRound()
        {
            Dispatcher.Register("forbiddenkeep_force", delegate (Args a) { return FgnRun(a, 0); });
            Dispatcher.Register("tendanyplant_force", delegate (Args a) { return FgnRun(a, 1); });
            Dispatcher.Register("tendorder_force", delegate (Args a) { return FgnRun(a, 2); });
        }

        static readonly string[] kFgnSwitch = { "forbiddenkeep", "tendanyplant", "tendorder" };
        static readonly int[] kFgnWould = { 88000, 88003, 88006 };
        const BindingFlags kFgnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFgnBase;
        static bool sFgnSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FgnPick(params Sim[] not)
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

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FgnObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFgnMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFgnMade = new List<GameObject>();
        delegate void FgnVoidFn();
        static object FgnGet(object o, Type t, string f) { return t.GetField(f, kFgnAll).GetValue(o); }
        static void FgnSet(object o, Type t, string f, object v) { t.GetField(f, kFgnAll).SetValue(o, v); }
        static Delegate FgnFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFgnAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FgnMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFgnAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Dictionary<Sims3.Gameplay.Objects.Gardening.Plant, float> sFgnWet = new Dictionary<Sims3.Gameplay.Objects.Gardening.Plant, float>();
        static bool sFgnSkill;
        static Sim sFgnSkilled;

        // An idle NPC at home, or the active Sim, who knows how to garden; undo takes a skill given here away.
        static Sim FgnGardener(bool active)
        {
            Sim s = active ? Sim.ActiveActor : null;
            if (!active)
                foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (c != null && !c.HasBeenDestroyed && c.InWorld && c.IsHuman && !c.IsSelectable && c.SimDescription.YoungAdultOrAbove && c.LotHome != null && c.LotCurrent == c.LotHome && c.Service == null && !c.IsSleeping && c.CurrentInteraction == null) { s = c; break; }
            if (s == null || s.LotHome == null) throw new McpException("no Sim at home for the test");
            if (!active) s.InteractionQueue.CancelAllInteractions();
            sFgnSkilled = s;
            sFgnSkill = !s.SkillManager.HasElement(SkillNames.Gardening);
            if (sFgnSkill) s.SkillManager.AddElement(SkillNames.Gardening).ForceSkillLevelUp(3);
            foreach (Sims3.Gameplay.Objects.Gardening.Plant p in s.LotHome.GetObjects<Sims3.Gameplay.Objects.Gardening.Plant>()) { sFgnWet[p] = p.WaterLevel; p.WaterLevel = 100f; }
            return s;
        }

        // A plant on the lot; seed null: an apple.
        static Sims3.Gameplay.Objects.Gardening.Plant FgnPlant(Lot lot, IGameObject seed, float water)
        {
            Sims3.Gameplay.Objects.Gardening.Soil soil = GlobalFunctions.CreateObjectOutOfWorld("GardenSoil") as Sims3.Gameplay.Objects.Gardening.Soil;
            if (seed == null) seed = Sims3.Gameplay.Objects.FoodObjects.Ingredient.Create(Sims3.Gameplay.Objects.FoodObjects.IngredientData.NameToDataMap["Apple"], Sims3.Gameplay.Objects.Quality.Neutral, true, Sims3.Gameplay.Objects.Gardening.PlayerDisclosure.Exposed);
            if (soil == null || seed == null) throw new McpException("no soil or seed");
            soil.SetPosition(lot.GetRandomPosition(false, true));
            soil.AddToWorld();
            soil.SetOwnerLot(lot);
            soil.SetPlanted();
            Sims3.Gameplay.Objects.Gardening.Plant p = Sims3.Gameplay.Objects.Gardening.Plant.CreatePlantFromSeed(seed, soil, null);
            seed.Destroy();
            if (p == null) throw new McpException("no plant");
            sFgnMade.Add(p); sFgnMade.Add(soil);
            p.SetGrowthState(Sims3.Gameplay.Objects.Gardening.PlantGrowthState.Sprout);
            p.WaterLevel = water;
            return p;
        }

        // Stands an order of the player at the head of the queue as if it ran, asks, and takes it away again (no walk, no waiting).
        delegate bool FgnAskFn();
        static bool FgnWhile(Sim s, InteractionInstance i, FgnAskFn ask)
        {
            Type q = typeof(Sims3.Gameplay.ActorSystems.InteractionQueue);
            List<InteractionInstance> list = (List<InteractionInstance>)FgnGet(s.InteractionQueue, q, "mInteractionList");
            bool was = (bool)FgnGet(s.InteractionQueue, q, "mIsHeadInteractionActive");
            list.Insert(0, i);
            FgnSet(s.InteractionQueue, q, "mIsHeadInteractionActive", true);
            FgnPretend(s);
            try { return ask(); }
            finally
            {
                FgnPretend(null);
                FgnSet(s.InteractionQueue, q, "mIsHeadInteractionActive", was);
                list.Remove(i);
                i.Cleanup();
            }
        }

        static void FgnPretend(Sim s)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod("GrnPretend", BindingFlags.Static | BindingFlags.Public) : null;
                if (m != null) { m.Invoke(null, new object[] { s }); return; }
            }
            throw new McpException("ts3fixes has no GrnPretend");
        }

        static InteractionInstance FgnOrder(InteractionDefinition d, IGameObject target, Sim s)
        {
            InteractionInstanceParameters q = new InteractionInstanceParameters(new InteractionObjectPair(d, target), s, new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None, InteractionFlags.UserDirected);
            return d.CreateInstanceFromParameters(ref q);
        }

        static void FgnBack()
        {
            foreach (GameObject g in sFgnMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFgnMade.Clear();
            foreach (KeyValuePair<Sims3.Gameplay.Objects.Gardening.Plant, float> k in sFgnWet) if (!k.Key.HasBeenDestroyed) k.Key.WaterLevel = k.Value;
            sFgnWet.Clear();
            if (sFgnSkill && sFgnSkilled != null && !sFgnSkilled.HasBeenDestroyed) sFgnSkilled.SkillManager.RemoveElement(SkillNames.Gardening);
            sFgnSkill = false; sFgnSkilled = null;
        }
        static Sim sFgnSim;
        static Plant sFgnA, sFgnB, sFgnC;
        static bool sFgnBug;
        static string sFgnWhat;

        static object FgnRun(Args a, int part)
        {
            RequireLive();
            string sw = kFgnSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FgnUndo(); sFgnSet = true; FgnSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFgnSet; FgnUndo(); return r; }
            if (!sFgnSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 88008) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFgnBase = (int[])c.Clone(); FgnTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFgnBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFgnWould[part];
            int would = c[ws] - sFgnBase[ws], fixd = c[ws + 1] - sFgnBase[ws + 1], err = c[ws + 2] - sFgnBase[ws + 2];
            bool bug;
            string detail = FgnRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FgnSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFgnSwitch[part];
            switch (sw)
            {
                case "forbiddenkeep":
                {
                    sFgnSim = FgnGardener(false);
                    IGameObject seed = null;
                    foreach (Sims3.Gameplay.Objects.Gardening.PlantableNonIngredientData d in Sims3.Gameplay.Objects.Gardening.PlantableNonIngredientData.PlantableNonIngredientDataList)
                        if (d.PlantName.IndexOf("orbidden") >= 0) seed = Sims3.Gameplay.Objects.Gardening.PlantableNonIngredient.Create(d, Sims3.Gameplay.Objects.Quality.Neutral, true, PlayerDisclosure.Exposed);
                    if (seed == null) throw new McpException("forbiddenkeep_force: no Forbidden Fruit seed (University Life is not installed)");
                    sFgnA = FgnPlant(sFgnSim.LotHome, null, -100f);
                    sFgnB = FgnPlant(sFgnSim.LotHome, seed, 100f);
                    if (!(sFgnB is ForbiddenFruitTree)) throw new McpException("forbiddenkeep_force: the seed gave no Forbidden Fruit tree");
                    sFgnB.SetGrowthState(PlantGrowthState.Harvest);
                    break;
                }
                case "tendanyplant":
                {
                    sFgnSim = FgnGardener(true);
                    sFgnA = FgnPlant(sFgnSim.LotHome, null, 100f);
                    sFgnB = FgnPlant(sFgnSim.LotHome, null, -100f);
                    break;
                }
                case "tendorder":
                {
                    sFgnSim = FgnGardener(false);
                    sFgnA = FgnPlant(sFgnSim.LotHome, null, 100f);
                    sFgnB = FgnPlant(sFgnSim.LotHome, null, -100f);
                    sFgnC = FgnPlant(sFgnSim.LotHome, null, -100f);
                    if (sFgnC.GetDistanceToObject(sFgnSim) < sFgnB.GetDistanceToObject(sFgnSim)) { Plant x = sFgnB; sFgnB = sFgnC; sFgnC = x; }
                    break;
                }
            }
        }

        static void FgnTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFgnSwitch[part];
            switch (sw)
            {
                case "forbiddenkeep":
                {
                    HarvestPlant tree = (HarvestPlant)sFgnB;
                    if (HarvestPlant.FindSlottedHarvestable(tree) == null)
                    {
                        Sims3.Gameplay.Objects.FoodObjects.Ingredient fruit = Sims3.Gameplay.Objects.FoodObjects.Ingredient.Create(Sims3.Gameplay.Objects.FoodObjects.IngredientData.NameToDataMap["Apple"], Sims3.Gameplay.Objects.Quality.Neutral, false, PlayerDisclosure.Exposed);
                        sFgnMade.Add(fruit);
                        fruit.ParentToSlot(tree, Slot.ContainmentSlot_0);
                    }
                    bool chain = FgnWhile(sFgnSim, FgnOrder(Plant.TendGarden<HarvestPlant>.Singleton, sFgnA, sFgnSim), delegate { return HarvestPlant.HarvestTest(tree, sFgnSim); });
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    bool direct = FgnWhile(sFgnSim, FgnOrder(Plant.TendGarden<HarvestPlant>.Singleton, tree, sFgnSim), delegate { return HarvestPlant.HarvestTest(tree, sFgnSim); });
                    sFgnBug = chain || !direct;
                    sFgnWhat = "the round picks the Forbidden Fruit " + chain + ", an order on the tree may pick it " + direct;
                    break;
                }
                case "tendanyplant":
                {
                    sFgnBug = !Plant.TendTest(sFgnA, sFgnSim);
                    sFgnWhat = "Tend Garden is missing on a plant that needs nothing while another one is dry " + sFgnBug;
                    break;
                }
                case "tendorder":
                {
                    Sim other = FgnPick(sFgnSim);
                    // the Sim stands at the plant in use, so that it is the nearest one whatever else grows here
                    Vector3 at = sFgnB.Position, to = Vector3.UnitZ;
                    if (!GlobalFunctions.FindGoodLocationNearby(sFgnSim, ref at, ref to)) throw new McpException("tendorder_force: no room at the plant");
                    sFgnSim.SetPosition(at);
                    foreach (Plant p in sFgnSim.LotHome.GetObjects<Plant>()) if (p != sFgnB && p.InWorld && p.GetDistanceToObject(sFgnSim) <= sFgnB.GetDistanceToObject(sFgnSim)) throw new McpException("tendorder_force: another plant is nearer; run setup again");
                    sFgnB.AddToUseList(other);
                    bool near = false, far = false;
                    try
                    {
                        FgnWhile(sFgnSim, FgnOrder(Plant.TendGarden<HarvestPlant>.Singleton, sFgnA, sFgnSim), delegate { near = Plant.TendTest(sFgnB, sFgnSim); foreach (Plant p in sFgnSim.LotHome.GetObjects<Plant>()) if (p != sFgnA && p != sFgnB && p.InWorld && !p.InUse && Plant.TendTest(p, sFgnSim)) far = true; return near; });
                    }
                    finally { sFgnB.RemoveFromUseList(other); }
                    if (!far) throw new McpException("tendorder_force: no free plant passes the test");
                    sFgnBug = near;
                    sFgnWhat = "the next plant is one somebody else is at " + near;
                    break;
                }
            }
        }

        static string FgnRead(int part, out bool bug)
        {
            bug = sFgnBug;
            return sFgnWhat;
        }

        static void FgnUndo()
        {
            FgnBack();
            sFgnSim = null; sFgnA = null; sFgnB = null; sFgnC = null; sFgnWhat = null; sFgnBug = false;
            sFgnSet = false; sFgnBase = null;
        }
    }
}
