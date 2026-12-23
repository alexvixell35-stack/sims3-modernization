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
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.ObjectComponents;

namespace Ts3Agent
{
    // Forced repros for docs/8001 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Each step builds the state of one switch on a real lot and runs EA's own method on it; undo removes the plants and
    // puts the water levels back. compostquality has no step: the Garden Station is a Store object.
    public static partial class Handlers
    {
        static void RegisterForceGarden()
        {
            Dispatcher.Register("roommatetend_force", delegate (Args a) { return WgdRun(a, 0); });
            Dispatcher.Register("dormantchain_force", delegate (Args a) { return WgdRun(a, 1); });
            Dispatcher.Register("neighborwater_force", delegate (Args a) { return WgdRun(a, 2); });
            Dispatcher.Register("harvestquality_force", delegate (Args a) { return WgdRun(a, 3); });
            Dispatcher.Register("waterkeepmost_force", delegate (Args a) { return WgdRun(a, 4); });
            Dispatcher.Register("waterfloor_force", delegate (Args a) { return WgdRun(a, 5); });
            Dispatcher.Register("seedpickeven_force", delegate (Args a) { return WgdRun(a, 6); });
            Dispatcher.Register("seedhelperall_force", delegate (Args a) { return WgdRun(a, 7); });
            Dispatcher.Register("plantseedkeep_force", delegate (Args a) { return WgdRun(a, 8); });
            Dispatcher.Register("roommatemeal_force", delegate (Args a) { return WgdRun(a, 9); });
        }

        static readonly string[] kWgdSwitch = { "roommatetend", "dormantchain", "neighborwater", "harvestquality", "waterkeepmost", "waterfloor", "seedpickeven", "seedhelperall", "plantseedkeep", "roommatemeal" };
        static readonly int[] kWgdWould = { 68020, 68023, 68026, 68029, 68032, 68035, 68038, 68041, 68044, 68050 };
        const BindingFlags kWgdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWgdBase;
        static bool sWgdSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim WgdPick(params Sim[] not)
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
        static T WgdObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sWgdMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sWgdMade = new List<GameObject>();
        delegate void WgdVoidFn();
        static object WgdGet(object o, Type t, string f) { return t.GetField(f, kWgdAll).GetValue(o); }
        static void WgdSet(object o, Type t, string f, object v) { t.GetField(f, kWgdAll).SetValue(o, v); }
        static Delegate WgdFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kWgdAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance WgdMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kWgdAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Dictionary<Plant, float> sWgdWet = new Dictionary<Plant, float>();
        delegate void WgdSimFn(Sim s);
        delegate void WgdPickFn(Sim s, GameObject o);
        static Sim sWgdSim, sWgdMate;
        static bool sWgdBug;
        static string sWgdWhat;
        // an idle NPC on the own home lot stands for the roommate and the neighbour
        static Sim WgdPickHome()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.LotHome != null && s.LotCurrent == s.LotHome && s.Service == null && !s.IsSleeping
                    && !s.TraitManager.HasElement(TraitNames.HatesOutdoors) && s.LotHome.GetObjects<Sims3.Gameplay.Objects.Appliances.Fridge>().Length > 0)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle NPC at home");
        }
        static Plant WgdPlant(Lot lot)
        {
            Soil soil = GlobalFunctions.CreateObjectOutOfWorld("GardenSoil") as Soil;
            Ingredient seed = Ingredient.Create(IngredientData.NameToDataMap["Apple"], Sims3.Gameplay.Objects.Quality.Neutral, true, PlayerDisclosure.Exposed);
            if (soil == null || seed == null) throw new McpException("no soil or seed");
            soil.SetPosition(lot.GetRandomPosition(false, true));
            soil.AddToWorld();
            soil.SetOwnerLot(lot);
            soil.SetPlanted();
            Plant p = Plant.CreatePlantFromSeed(seed, soil, null);
            seed.Destroy();
            if (p == null) throw new McpException("no plant");
            sWgdMade.Add(p); sWgdMade.Add(soil);
            p.SetGrowthState(PlantGrowthState.Sprout);
            return p;
        }
        static InteractionInstance WgdAsk(Sim mate, string chore)
        {
            Type t = typeof(RoommateManager.AskRoommateTo).GetNestedType("Definition", kWgdAll);
            object d = Activator.CreateInstance(t, true);
            FieldInfo f = t.GetField("mChoreType", kWgdAll);
            f.SetValue(d, Enum.Parse(f.FieldType, chore));
            return ((InteractionDefinition)d).CreateInstance(mate, mate, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static bool WgdQueued(Sim s, GameObject target)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i.Target == target) return true;
            return false;
        }

        static object WgdRun(Args a, int part)
        {
            RequireLive();
            string sw = kWgdSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WgdUndo(); sWgdSet = true; WgdSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWgdSet; WgdUndo(); return r; }
            if (!sWgdSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 68052) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sWgdBase = (int[])c.Clone(); WgdTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sWgdBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWgdWould[part];
            int would = c[ws] - sWgdBase[ws], fixd = c[ws + 1] - sWgdBase[ws + 1], err = c[ws + 2] - sWgdBase[ws + 2];
            bool bug;
            string detail = WgdRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WgdSetup(int part, Dictionary<string, object> r)
        {
            string sw = kWgdSwitch[part];
            switch (sw)
            {
                case "roommatetend":
                {
                    // placed here, not in the trigger: in the call that places it an object is not in the lot's list yet
                    sWgdMate = WgdPickHome();
                    WgdPlant(sWgdMate.LotHome); WgdPlant(sWgdMate.LotHome);
                    break;
                }
                case "dormantchain":
                {
                    sWgdMate = WgdPickHome();
                    break;
                }
                case "neighborwater":
                {
                    sWgdMate = WgdPickHome();
                    WgdPlant(sWgdMate.LotHome);
                    Vector3 at = sWgdMade[sWgdMade.Count - 1].Position;
                    CameraController.RequestLerpToTarget(at, 0.5f, false);  // the fix works only in view
                    break;
                }
                case "harvestquality":
                {
                    sWgdMate = WgdPickHome();
                    break;
                }
                case "waterkeepmost":
                {
                    sWgdMate = WgdPickHome();
                    break;
                }
                case "waterfloor":
                {
                    sWgdSim = Sim.ActiveActor;
                    if (sWgdSim == null || sWgdSim.LotHome == null) throw new McpException(sw + "_force: no active Sim with a home");
                    break;
                }
                case "plantseedkeep":
                {
                    sWgdSim = Sim.ActiveActor;
                    if (sWgdSim == null || sWgdSim.LotHome == null) throw new McpException(sw + "_force: no active Sim with a home");
                    break;
                }
                case "roommatemeal":
                {
                    sWgdMate = WgdPickHome();
                    IFoodPrepObject[] have = sWgdMate.LotHome.GetObjects<IFoodPrepObject>();
                    if (have.Length == 0) throw new McpException("roommatemeal_force: no fridge on the roommate's lot");
                    GameObject second = GlobalFunctions.CreateObjectOutOfWorld(((GameObject)have[0]).GetResourceKey()) as GameObject;
                    if (second == null) throw new McpException("roommatemeal_force: no second fridge");
                    sWgdMade.Add(second);
                    second.SetPosition(sWgdMate.LotHome.GetRandomPosition(false, true));
                    second.AddToWorld();  // in the lot's list only after this call
                    break;
                }
            }
        }

        static void WgdTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kWgdSwitch[part];
            switch (sw)
            {
                case "roommatetend":
                {
                    // every plant of the lot is satisfied but one new one that EA's code does not take (it takes the first of the list);
                    // the order comes as if the roommate had said yes
                    Plant[] all = sWgdMate.LotHome.GetObjects<Plant>();
                    Plant dry = null;
                    for (int n = 1; n < all.Length; n++) if (sWgdMade.Contains(all[n])) dry = all[n];
                    if (dry == null) throw new McpException("roommatetend_force: the new plants are not in the lot's list (" + all.Length + " plants there)");
                    foreach (Plant p in all) { sWgdWet[p] = p.WaterLevel; p.WaterLevel = 100f; }
                    if (Plant.TendTest(all[0], sWgdMate)) throw new McpException("roommatetend_force: the first plant of the lot needs tending for another reason, no case here");
                    dry.WaterLevel = -100f;
                    if (!Plant.WaterTestDisregardGardeningSkill(dry, sWgdMate)) throw new McpException("roommatetend_force: the dry plant cannot be watered by the roommate, no case here");
                    sWgdMate.InteractionQueue.CancelAllInteractions();
                    InteractionInstance ask = WgdAsk(sWgdMate, "TendToPlants");
                    SocialCallback.OnAskRoommateToAccepted(sWgdMate, sWgdMate, "", null, ask);
                    sWgdBug = !WgdQueued(sWgdMate, dry);
                    sWgdWhat = "the roommate is not sent to the dry plant " + sWgdBug;
                    break;
                }
                case "dormantchain":
                {
                    Plant p = WgdPlant(sWgdMate.LotHome);
                    p.WaterLevel = -100f;
                    WgdSet(p, typeof(Plant), "mDormant", true);
                    sWgdBug = Plant.WaterTestDisregardGardeningSkill(p, sWgdMate);
                    sWgdWhat = "the watering chain may pick a dormant plant " + sWgdBug;
                    break;
                }
                case "neighborwater":
                {
                    foreach (Plant p in sWgdMate.LotHome.GetObjects<Plant>()) { if (!sWgdWet.ContainsKey(p)) sWgdWet[p] = p.WaterLevel; p.WaterLevel = 50f; }  // as EA's AutoGrow leaves it
                    sWgdMate.InteractionQueue.CancelAllInteractions();
                    ((WgdSimFn)WgdFn(typeof(WgdSimFn), sWgdMate.LotHome, typeof(Lot), "MakeSimGardenOutside"))(sWgdMate);
                    sWgdBug = true;
                    foreach (InteractionInstance i in sWgdMate.InteractionQueue.InteractionList) if (i is Plant.WaterPlant) sWgdBug = false;
                    sWgdWhat = "the neighbour finds nothing to water " + sWgdBug;
                    break;
                }
                case "harvestquality":
                {
                    HarvestPlant plant = WgdPlant(sWgdMate.LotHome) as HarvestPlant;
                    if (plant == null) throw new McpException("harvestquality_force: no harvest plant");
                    Skill science = sWgdMate.SkillManager.AddElement(SkillNames.Science);
                    if (science == null) throw new McpException("harvestquality_force: no Science skill (University Life is not installed)");
                    science.ForceSkillLevelUp(10);
                    Ingredient apple = Ingredient.Create(IngredientData.NameToDataMap["Apple"], Sims3.Gameplay.Objects.Quality.Neutral, false, PlayerDisclosure.Exposed);
                    sWgdMade.Add(apple);
                    WgdPickFn pick = (WgdPickFn)WgdFn(typeof(WgdPickFn), plant, typeof(HarvestPlant), "ManipulateHarvestable");
                    for (int i = 0; i < 400 && apple.GetQuality() == Sims3.Gameplay.Objects.Quality.Neutral; i++) pick(sWgdMate, apple);
                    sWgdBug = apple.GetQuality() == Sims3.Gameplay.Objects.Quality.Neutral;
                    sWgdWhat = "400 harvests at Science 10 (10 percent each) never raise the quality " + sWgdBug;
                    break;
                }
                case "waterkeepmost":
                {
                    Plant plant = WgdPlant(sWgdMate.LotHome);
                    plant.WaterLevel = 150f;
                    Type bless = typeof(OccultUnicorn).GetNestedType("UnicornBlessPlant", kWgdAll);
                    if (bless == null) throw new McpException("waterkeepmost_force: no unicorn class");
                    InteractionInstance i = WgdMake(bless, plant, sWgdMate);
                    ((WgdVoidFn)WgdFn(typeof(WgdVoidFn), i, bless, "RunBehavior"))();
                    sWgdBug = plant.WaterLevel < 150f;
                    sWgdWhat = "a blessed plant loses water " + sWgdBug + " (" + plant.WaterLevel + " of 150)";
                    break;
                }
                case "waterfloor":
                {
                    Plant plant = WgdPlant(sWgdSim.LotHome);
                    plant.WaterLevel = -250f;
                    plant.EvaluatePlantGrowth();
                    if (plant.WaterLevel >= 50f) throw new McpException("waterfloor_force: it rains, run it again on a dry day");
                    sWgdBug = plant.WaterLevel < -100f;
                    sWgdWhat = "the water falls below the scale " + sWgdBug + " (" + plant.WaterLevel + ")";
                    break;
                }
                case "seedpickeven":
                {
                    int wrong = 0;
                    foreach (IGameObject o in PlantHelper.CreateRandomPlantables(IngredientData.GetSeeds(PlantRarity.Special), PlantableNonIngredientData.GetSeeds(PlantRarity.Special), Sims3.Gameplay.Objects.Quality.Neutral, false, true, PlayerDisclosure.Exposed, 40))
                    {
                        if (o is PlantableNonIngredient) wrong++;
                        o.Destroy();
                    }
                    sWgdBug = wrong > 0;
                    sWgdWhat = "a mushroom roll gives something else " + sWgdBug;
                    break;
                }
                case "seedhelperall":
                {
                    SeedSpawnerRarity spawner = null;
                    foreach (SeedSpawnerRarity x in Sims3.Gameplay.Queries.GetObjects<SeedSpawnerRarity>()) { spawner = x; break; }
                    if (spawner == null) throw new McpException("seedhelperall_force: no seed spawner in this world");
                    IGameObject seed = PlantableNonIngredient.Create(PlantableNonIngredientData.GetSeedDataForName("Money Tree"), Sims3.Gameplay.Objects.Quality.Neutral, true, PlayerDisclosure.Concealed);
                    sWgdMade.Add((GameObject)seed);
                    FieldInfo set = typeof(ObjectSpawner).GetField("mObjectSet", kWgdAll);
                    object was = set.GetValue(spawner);
                    System.Collections.IDictionary one = (System.Collections.IDictionary)Activator.CreateInstance(set.FieldType);
                    one.Add(seed, Activator.CreateInstance(set.FieldType.GetGenericArguments()[1], true));  // the list takes no null
                    set.SetValue(spawner, one);
                    try { sWgdBug = (spawner.SpawnerType & SpawnerBase.CollectionHelperSearchType.kSeeds) == 0; }
                    finally { set.SetValue(spawner, was); }
                    sWgdWhat = "a spawner with a Money Tree seed is not shown " + sWgdBug;
                    break;
                }
                case "plantseedkeep":
                {
                    // the seed is outside the inventory when the planting order gives up
                    Ingredient seed = Ingredient.Create(IngredientData.NameToDataMap["Apple"], Sims3.Gameplay.Objects.Quality.Neutral, true, PlayerDisclosure.Exposed);
                    sWgdMade.Add(seed);
                    PlantObject.UnreservePlantablePlantingFailed(seed, sWgdSim, PlantInteractionType.FromInventory);
                    sWgdBug = seed.HasBeenDestroyed || !sWgdSim.Inventory.Contains(seed);
                    sWgdWhat = "a failed planting order loses the seed " + sWgdBug;
                    break;
                }
                case "roommatemeal":
                {
                    IFoodPrepObject[] have = sWgdMate.LotHome.GetObjects<IFoodPrepObject>();
                    if (have.Length < 2) throw new McpException("roommatemeal_force: the second fridge is not in the lot's list");
                    GameObject busy = (GameObject)have[0];
                    Sim other = WgdPick(sWgdMate);
                    busy.AddToUseList(other);
                    try { SocialCallback.OnAskRoommateToAccepted(sWgdMate, sWgdMate, "", null, WgdAsk(sWgdMate, "MakeMeal")); }
                    finally { busy.RemoveFromUseList(other); }
                    sWgdBug = true;
                    foreach (InteractionInstance i in sWgdMate.InteractionQueue.InteractionList) if (i.Target is IFoodPrepObject && i.Target != busy) sWgdBug = false;
                    sWgdWhat = "the roommate is sent to the fridge in use " + sWgdBug;
                    break;
                }
            }
        }

        static string WgdRead(int part, out bool bug)
        {
            bug = sWgdBug;
            return sWgdWhat;
        }

        static void WgdUndo()
        {
            if (sWgdMate != null && !sWgdMate.HasBeenDestroyed) sWgdMate.InteractionQueue.CancelAllInteractions();
            foreach (KeyValuePair<Plant, float> k in sWgdWet) if (!k.Key.HasBeenDestroyed) k.Key.WaterLevel = k.Value;
            sWgdWet.Clear();
            foreach (GameObject g in sWgdMade) if (g != null && !g.HasBeenDestroyed) { if (g.InInventory && g.ItemComp != null && g.ItemComp.InventoryParent != null) g.ItemComp.InventoryParent.RemoveByForce(g); g.Destroy(); }
            sWgdMade.Clear();
            sWgdSim = null; sWgdMate = null; sWgdWhat = null; sWgdBug = false;
            sWgdSet = false; sWgdBase = null;
        }
    }
}
