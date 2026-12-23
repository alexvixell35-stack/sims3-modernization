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
using Sims3.UI;
using Sims3.SimIFace.CustomContent;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.ObjectComponents;

namespace Ts3Agent
{
    // Forced repros for docs/8002 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Each step builds the state of one switch and runs EA's own method on it. storeovenpay has no step: both ovens are Store objects.
    public static partial class Handlers
    {
        static void RegisterForcePlantCarry()
        {
            Dispatcher.Register("crystalcarry_force", delegate (Args a) { return WpcRun(a, 0); });
            Dispatcher.Register("plantcarry_force", delegate (Args a) { return WpcRun(a, 1); });
            Dispatcher.Register("gardenskillcarry_force", delegate (Args a) { return WpcRun(a, 2); });
            Dispatcher.Register("dishlink_force", delegate (Args a) { return WpcRun(a, 3); });
            Dispatcher.Register("seedfootprint_force", delegate (Args a) { return WpcRun(a, 4); });
        }

        static readonly string[] kWpcSwitch = { "crystalcarry", "plantcarry", "gardenskillcarry", "dishlink", "seedfootprint" };
        static readonly int[] kWpcWould = { 68070, 68073, 68076, 68082, 68085 };
        const BindingFlags kWpcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWpcBase;
        static bool sWpcSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim WpcPick(params Sim[] not)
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
        static T WpcObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sWpcMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sWpcMade = new List<GameObject>();
        delegate void WpcVoidFn();
        static object WpcGet(object o, Type t, string f) { return t.GetField(f, kWpcAll).GetValue(o); }
        static void WpcSet(object o, Type t, string f, object v) { t.GetField(f, kWpcAll).SetValue(o, v); }
        static Delegate WpcFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kWpcAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance WpcMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kWpcAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sWpcSim;
        static bool sWpcBug;
        static string sWpcWhat;
        static Plant WpcPlant(IGameObject seed)
        {
            if (seed == null || Sim.ActiveActor == null || Sim.ActiveActor.LotHome == null) throw new McpException("no seed or no home lot");
            Soil soil = GlobalFunctions.CreateObjectOutOfWorld("GardenSoil") as Soil;
            soil.SetPosition(Sim.ActiveActor.LotHome.GetRandomPosition(false, true));
            soil.AddToWorld();
            soil.SetPlanted();
            Plant p = Plant.CreatePlantFromSeed(seed, soil, null);
            if (p == null) throw new McpException("no plant");
            sWpcMade.Add(p); sWpcMade.Add(soil); sWpcMade.Add((GameObject)seed);
            p.SetGrowthState(PlantGrowthState.Sprout);
            return p;
        }
        // the handlers on the disposed event of an object
        static int WpcLinks(GameObject o)
        {
            FieldInfo f = typeof(GameObject).GetField("ObjectDisposed", kWpcAll);
            Delegate d = f == null ? null : f.GetValue(o) as Delegate;
            if (f == null) throw new McpException("no event field");
            return d == null ? 0 : d.GetInvocationList().Length;
        }

        static object WpcRun(Args a, int part)
        {
            RequireLive();
            string sw = kWpcSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WpcUndo(); sWpcSet = true; WpcSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWpcSet; WpcUndo(); return r; }
            if (!sWpcSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 68087) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sWpcBase = (int[])c.Clone(); WpcTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sWpcBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWpcWould[part];
            int would = c[ws] - sWpcBase[ws], fixd = c[ws + 1] - sWpcBase[ws + 1], err = c[ws + 2] - sWpcBase[ws + 2];
            bool bug;
            string detail = WpcRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WpcSetup(int part, Dictionary<string, object> r)
        {
            string sw = kWpcSwitch[part];
            switch (sw)
            {
                case "gardenskillcarry":
                {
                    sWpcSim = WpcPick();
                    break;
                }
                case "dishlink":
                {
                    sWpcSim = WpcPick();
                    break;
                }
                case "seedfootprint":
                {
                    sWpcSim = Sim.ActiveActor;
                    if (sWpcSim == null || sWpcSim.LotHome == null) throw new McpException("seedfootprint_force: no active Sim with a home");
                    Sims3.Gameplay.Skills.Skill skill = sWpcSim.SkillManager.AddElement(SkillNames.Gardening);
                    break;
                }
            }
        }

        static void WpcTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kWpcSwitch[part];
            switch (sw)
            {
                case "crystalcarry":
                {
                    CrystalPlant a = WpcPlant(PlantableNonIngredient.Create(PlantableNonIngredientData.GetSeedDataForName("Crystal Plant"), Sims3.Gameplay.Objects.Quality.Neutral, true, PlayerDisclosure.Exposed)) as CrystalPlant;
                    CrystalPlant b = WpcPlant(PlantableNonIngredient.Create(PlantableNonIngredientData.GetSeedDataForName("Crystal Plant"), Sims3.Gameplay.Objects.Quality.Neutral, true, PlayerDisclosure.Exposed)) as CrystalPlant;
                    if (a == null || b == null) throw new McpException("crystalcarry_force: no crystal plant (Into the Future is not installed)");
                    a.SetToFullCharge(CrystalPlant.ChargeTypes.Love);

                    System.IO.MemoryStream mem = new System.IO.MemoryStream();
                    PropertyStreamWriter w = new PropertyStreamWriter();
                    w.Open(new System.IO.BinaryWriter(mem));
                    ResKeyTable keys = new ResKeyTable();
                    ObjectIdTable ids = new ObjectIdTable();
                    ids.AddId(a.ObjectId);
                    ids.AddId(a.Seed.ObjectId);
                    a.ExportContent(keys, ids, w);
                    w.Close();
                    mem.Position = 0;
                    PropertyStreamReader rd = new PropertyStreamReader();
                    rd.Open(new System.IO.BinaryReader(mem));
                    b.ImportContent(keys, ids, rd);

                    object type = WpcGet(b, typeof(CrystalPlant), "mCurrentChargeType");
                    sWpcBug = (CrystalPlant.ChargeTypes)type == CrystalPlant.ChargeTypes.Neutral;
                    sWpcWhat = "a moved crystal plant is neutral " + sWpcBug;
                    break;
                }
                case "plantcarry":
                {
                    Plant a = WpcPlant(Ingredient.Create(IngredientData.NameToDataMap["Apple"], Sims3.Gameplay.Objects.Quality.Neutral, true, PlayerDisclosure.Exposed)), b = WpcPlant(Ingredient.Create(IngredientData.NameToDataMap["Apple"], Sims3.Gameplay.Objects.Quality.Neutral, true, PlayerDisclosure.Exposed));
                    a.PlantedByMasterPlanter = true;

                    System.IO.MemoryStream mem = new System.IO.MemoryStream();
                    PropertyStreamWriter w = new PropertyStreamWriter();
                    w.Open(new System.IO.BinaryWriter(mem));
                    ResKeyTable keys = new ResKeyTable();
                    ObjectIdTable ids = new ObjectIdTable();
                    ids.AddId(a.ObjectId);
                    ids.AddId(a.Seed.ObjectId);
                    a.ExportContent(keys, ids, w);
                    w.Close();
                    mem.Position = 0;
                    PropertyStreamReader rd = new PropertyStreamReader();
                    rd.Open(new System.IO.BinaryReader(mem));
                    b.ImportContent(keys, ids, rd);

                    sWpcBug = !b.PlantedByMasterPlanter;
                    sWpcWhat = "the mark of the Master Planter is lost " + sWpcBug;
                    break;
                }
                case "gardenskillcarry":
                {
                    Sims3.Gameplay.Skills.Gardening from = (Sims3.Gameplay.Skills.Gardening)sWpcSim.SkillManager.AddElement(SkillNames.Gardening);
                    Sim other = WpcPick(sWpcSim);
                    Sims3.Gameplay.Skills.Gardening to = (Sims3.Gameplay.Skills.Gardening)other.SkillManager.AddElement(SkillNames.Gardening);
                    WpcSet(from, typeof(Sims3.Gameplay.Skills.Gardening), "mNumberBloomed", 7);
                    to.MergeTravelData(from);
                    sWpcBug = (int)WpcGet(to, typeof(Sims3.Gameplay.Skills.Gardening), "mNumberBloomed") != 7;
                    WpcSet(from, typeof(Sims3.Gameplay.Skills.Gardening), "mNumberBloomed", 0);
                    WpcSet(to, typeof(Sims3.Gameplay.Skills.Gardening), "mNumberBloomed", 0);
                    sWpcWhat = "the bloomed plants are forgotten on a trip " + sWpcBug;
                    break;
                }
                case "dishlink":
                {
                    Sims3.Gameplay.Objects.Appliances.Fridge fridge = null;
                    foreach (Sims3.Gameplay.Objects.Appliances.Fridge f in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Appliances.Fridge>()) { fridge = f; break; }
                    if (fridge == null) throw new McpException("dishlink_force: no fridge");
                    Sims3.Gameplay.Objects.CookingObjects.CookingProcess dish = (Sims3.Gameplay.Objects.CookingObjects.CookingProcess)Activator.CreateInstance(typeof(Sims3.Gameplay.Objects.CookingObjects.CookingProcess), true);
                    dish.ObjectClickedOn = fridge;
                    int was = WpcLinks(fridge);
                    ((WpcVoidFn)WpcFn(typeof(WpcVoidFn), dish, typeof(Sims3.Gameplay.Objects.CookingObjects.CookingProcess), "AddObjectListeners"))();
                    dish.ObjectClickedOnDestroyed((Sims3.Gameplay.EventSystem.Event)null);
                    sWpcBug = WpcLinks(fridge) > was;
                    sWpcWhat = "the fridge still holds the dish " + sWpcBug;
                    break;
                }
                case "seedfootprint":
                {
                    Ingredient seed = Ingredient.Create(IngredientData.NameToDataMap["Apple"], Sims3.Gameplay.Objects.Quality.Neutral, true, PlayerDisclosure.Exposed);
                    sWpcMade.Add(seed);
                    // EA takes only bare lot ground (no floor, no paving) on level 0 of the Sim's own home. A flat in a tower may have none:
                    // then somebody else at his own home.
                    seed.AddToWorld();
                    InteractionDefinition here = (InteractionDefinition)typeof(PlantObject).Assembly.GetType("Sims3.Gameplay.ObjectComponents.PlantObjectHere").GetField("Singleton", kWpcAll).GetValue(null);
                    InteractionObjectPair pair = new InteractionObjectPair(here, seed);
                    List<Sim> who = new List<Sim>();
                    who.Add(sWpcSim);
                    foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (who.Count < 12 && o != sWpcSim && !o.HasBeenDestroyed && o.InWorld && o.IsHuman && o.SimDescription.TeenOrAbove && o.LotHome != null && !who.Exists(delegate (Sim w) { return w.LotHome == o.LotHome; })) who.Add(o);
                    InteractionTestResult res = InteractionTestResult.GenericFail;
                    string why = "no bare ground";
                    int tries = 0;
                    bool pass = false;
                    foreach (Sim s in who)
                    {
                        bool had = s.SkillManager.HasElement(SkillNames.Gardening);
                        if (!had) s.SkillManager.AddElement(SkillNames.Gardening);
                        for (int n = 0; n < 25 && !pass; n++)
                        {
                            Vector3 at = s.LotHome.GetRandomPosition(false, true, TerrainType.LotTerrain, (sbyte)0), fwd = Vector3.UnitX;
                            if (at == Vector3.Invalid || !GlobalFunctions.FindGoodLocationNearby(seed, ref at, ref fwd)) continue;
                            seed.SetPosition(at);
                            seed.EnableFootprint();
                            InteractionInstanceParameters ip = new InteractionInstanceParameters(pair, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None, InteractionFlags.UserDirected, new GameObjectHit(GameObjectHitType.Object), null, false);
                            GreyedOutTooltipCallback tip = null;
                            res = here.Test(ref ip, ref tip);
                            tries++;
                            pass = IUtil.IsPass(res);
                            if (!pass) why = res + ", outside " + seed.IsOutside + ", ground " + (TerrainType)World.GetTerrainType(at.x, at.z, 0) + (tip != null ? ", " + tip() : "");
                        }
                        if (!had && s != sWpcSim) s.SkillManager.RemoveElement(SkillNames.Gardening);
                        if (pass) break;
                    }
                    if (!pass) throw new McpException("seedfootprint_force: EA's menu test passed on none of " + tries + " spots at " + who.Count + " homes (last: " + why + ")");
                    uint hash = 0u;
                    foreach (uint h in seed.GetFootprintNameHashes()) hash = h;
                    sWpcBug = !seed.IsFootprintEnabled(hash);
                    sWpcWhat = "looking at the menu switches the footprint off " + sWpcBug;
                    break;
                }
            }
        }

        static string WpcRead(int part, out bool bug)
        {
            bug = sWpcBug;
            return sWpcWhat;
        }

        static void WpcUndo()
        {
            foreach (GameObject g in sWpcMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sWpcMade.Clear();
            sWpcSim = null; sWpcWhat = null; sWpcBug = false;
            sWpcSet = false; sWpcBase = null;
        }
    }
}
