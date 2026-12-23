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
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12231 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Plants, soil and the baby are made for the test and removed again. The pass of plantbareripe looks at the real plants in town too.
    public static partial class Handlers
    {
        static void RegisterForcePlantBirth()
        {
            Dispatcher.Register("plantbareripe_force", delegate (Args a) { return FpbRun(a, 0); });
            Dispatcher.Register("birthbabyshow_force", delegate (Args a) { return FpbRun(a, 1); });
            Dispatcher.Register("piefacefresh_force", delegate (Args a) { return FpbRun(a, 2); });
            Dispatcher.Register("mushroomrevive_force", delegate (Args a) { return FpbRun(a, 3); });
        }

        static readonly string[] kFpbSwitch = { "plantbareripe", "birthbabyshow", "piefacefresh", "mushroomrevive" };
        static readonly int[] kFpbWould = { 114600, 114603, 114606, 114609 };
        const BindingFlags kFpbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFpbBase;
        static bool sFpbSet;
        static readonly List<GameObject> sFpbMade = new List<GameObject>();
        static HarvestPlant[] sFpbPlants;
        static Sim sFpbSim, sFpbBaby;
        static OutfitCategories sFpbWore;
        static bool sFpbBug;
        static string sFpbWhat;
        delegate void FpbVoid();
        delegate bool FpbBool();
        static object FpbGet(object o, Type t, string f) { return t.GetField(f, kFpbAll).GetValue(o); }
        static void FpbSet(object o, Type t, string f, object v) { t.GetField(f, kFpbAll).SetValue(o, v); }

        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FpbPick(bool female, params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.IsFemale == female && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder
                    && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null
                    && s.SimDescription.AssignedRole == null && s.LotHome != null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        static InteractionInstance FpbMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFpbAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        // EA's own CreatePieFace for the test Sim; the key of the look it put on.
        static string FpbPie()
        {
            Type t = typeof(Sims3.Gameplay.Objects.Appliances.Fridge).Assembly.GetType("Sims3.Gameplay.Objects.Miscellaneous.EatingContestStand+ParticipateInContest", true);  // EA's class is internal
            object i = Activator.CreateInstance(t, true);
            FpbSet(i, t.BaseType, "Actor", sFpbSim);
            FpbBool pie = (FpbBool)Delegate.CreateDelegate(typeof(FpbBool), i, t.GetMethod("CreatePieFace", kFpbAll));  // bind-ok: EA's concrete method
            if (!pie()) throw new McpException("this Sim gets no pie on the face");
            SimOutfit o = sFpbSim.SimDescription.GetSpecialOutfit(ResourceUtils.HashString32("PieFace"));
            if (o == null) throw new McpException("no pie outfit was made (Seasons is not installed?)");
            return o.Key.ToString();
        }

        // A plant in new soil on the active household's lot, from this seed; null = the first mushroom.
        static HarvestPlant FpbPlant(string name)
        {
            IngredientData data = null;
            foreach (KeyValuePair<string, IngredientData> k in IngredientData.NameToDataMap)
                if (name == null ? k.Value.IsMushrooms : k.Key == name) { data = k.Value; break; }
            if (data == null) throw new McpException("no seed: " + (name ?? "mushroom (Supernatural is not installed?)"));
            IGameObject seed = Ingredient.Create(data);
            Lot lot = Sim.ActiveActor == null ? null : Sim.ActiveActor.LotHome;
            Soil soil = GlobalFunctions.CreateObjectOutOfWorld("GardenSoil") as Soil;
            if (soil == null || seed == null || lot == null) throw new McpException("no soil, seed or home lot");
            soil.SetPosition(lot.GetRandomPosition(false, true));
            soil.AddToWorld();
            soil.SetOwnerLot(lot);
            soil.SetPlanted();
            sFpbMade.Add(soil);
            HarvestPlant p = Plant.CreatePlantFromSeed(seed, soil, null) as HarvestPlant;
            if (p == null) throw new McpException("no plant from " + data.Name);
            sFpbMade.Insert(0, p);
            return p;
        }

        static int FpbFruit(HarvestPlant p)
        {
            int n = 0;
            foreach (Slot s in p.GetContainmentSlots()) if (p.GetContainedObject(s) != null) n++;
            return n;
        }

        // The pass of the fix, without the wait of one minute after a load.
        static void FpbPass()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod("PbiPass");
                if (m == null) continue;
                ((FpbVoid)Delegate.CreateDelegate(typeof(FpbVoid), m))();  // bind-ok: our own static method
                return;
            }
            throw new McpException("Fixes.PbiPass not found (older ts3fixes package)");
        }

        static object FpbRun(Args a, int part)
        {
            RequireLive();
            string sw = kFpbSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FpbUndo(); sFpbSet = true; FpbSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFpbSet; FpbUndo(); return r; }
            if (!sFpbSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114611) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFpbBase = (int[])c.Clone(); FpbTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFpbBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFpbWould[part];
            int would = c[ws] - sFpbBase[ws], fixd = c[ws + 1] - sFpbBase[ws + 1], err = c[ws + 2] - sFpbBase[ws + 2];
            bool bug;
            string detail = FpbRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FpbSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFpbSwitch[part];
            switch (sw)
            {
                case "plantbareripe":
                {
                    HarvestPlant bush = FpbPlant("Tomato"), stuck = FpbPlant("Tomato"), picked = FpbPlant("Tomato"), cold = FpbPlant("Tomato"), tree = FpbPlant("Apple");
                    foreach (HarvestPlant p in new HarvestPlant[] { stuck, picked })
                    {
                        FpbSet(p, typeof(Plant), "mLeaflessState", false);
                        FpbSet(p, typeof(Plant), "mDormant", false);
                        p.SetGrowthState(PlantGrowthState.Mature);
                        p.SetGrowthState(PlantGrowthState.Harvest);
                        if (FpbFruit(p) == 0) throw new McpException("no fruit on a tomato plant in plain weather");
                        foreach (Slot s in p.GetContainmentSlots())
                        {
                            GameObject g = p.GetContainedObject(s) as GameObject;
                            if (g != null) { g.UnParent(); g.Destroy(); }
                        }
                    }
                    stuck.RemoveHarvestStateTimeoutAlarm();
                    foreach (HarvestPlant p in new HarvestPlant[] { bush, cold, tree })
                    {
                        FpbSet(p, typeof(Plant), "mLeaflessState", true);
                        FpbSet(p, typeof(Plant), "mDormant", p == cold);
                        p.SetGrowthState(PlantGrowthState.Mature);
                    }
                    sFpbPlants = new HarvestPlant[] { bush, stuck, picked, cold, tree };
                    break;
                }
                case "birthbabyshow":
                {
                    sFpbSim = FpbPick(true);
                    Sim dad = FpbPick(false, sFpbSim);
                    if (sFpbSim.Household.NumMembers >= 8) throw new McpException("the household of the test mother is full");
                    SimDescription d = Genetics.MakeDescendant(dad.SimDescription, sFpbSim.SimDescription, CASAgeGenderFlags.Baby, CASAgeGenderFlags.Female, 0f, new Random(), false, false, true);
                    if (d == null) throw new McpException("no baby was made");
                    sFpbSim.Household.Add(d);
                    sFpbBaby = d.Instantiate(Vector3.Empty);
                    sFpbBaby.SetPosition(sFpbSim.Position);
                    Pregnancy.TotallyHideBaby(sFpbBaby);
                    break;
                }
                case "piefacefresh":
                {
                    sFpbSim = FpbPick(false);
                    if (sFpbSim.SimDescription.GetSpecialOutfitIndexFromKey(ResourceUtils.HashString32("PieFace")) >= 0) throw new McpException("the test Sim has been in a pie contest before");
                    sFpbWore = sFpbSim.CurrentOutfitCategory;
                    sFpbSim.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
                    break;
                }
                case "mushroomrevive":
                {
                    HarvestPlant m = FpbPlant(null);
                    m.SetGrowthState(PlantGrowthState.Mature);
                    m.SetDead();
                    if (m.Alive) throw new McpException("the mushroom did not die");
                    sFpbPlants = new HarvestPlant[] { m };
                    break;
                }
            }
        }

        static void FpbTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFpbSwitch[part];
            switch (sw)
            {
                case "plantbareripe":
                {
                    HarvestPlant bush = sFpbPlants[0], stuck = sFpbPlants[1], picked = sFpbPlants[2], cold = sFpbPlants[3], tree = sFpbPlants[4];
                    foreach (HarvestPlant p in new HarvestPlant[] { bush, cold, tree }) p.SetGrowthState(PlantGrowthState.Harvest);
                    int fruit = FpbFruit(bush), onCold = FpbFruit(cold), onTree = FpbFruit(tree), given = (int)FpbGet(stuck, typeof(HarvestPlant), "mLifetimeHarvestablesYielded");
                    FpbPass();
                    bool still = stuck.GrowthState == PlantGrowthState.Harvest;
                    sFpbWhat = "a tomato plant ripens while the trees are bare: fruit " + fruit + "; one that got stuck, after the pass that follows a load: still ripe and empty " + still
                        + "; must stay as they are: fruit on a frozen plant " + onCold + ", on a bare apple tree " + onTree + ", picked plant with its timer moved on " + (picked.GrowthState != PlantGrowthState.Harvest);
                    if (onCold != 0 || onTree != 0 || picked.GrowthState != PlantGrowthState.Harvest) throw new McpException("a plant changed that must not: " + sFpbWhat);
                    if (FpbFruit(stuck) != 0 || (int)FpbGet(stuck, typeof(HarvestPlant), "mLifetimeHarvestablesYielded") != given) throw new McpException("the repair gave fruit: " + sFpbWhat);
                    if ((fruit == 0) != still) throw new McpException("only one of the two is fixed: " + sFpbWhat);
                    if (!(bool)FpbGet(bush, typeof(Plant), "mLeaflessState")) throw new McpException("the bare flag of the plant was not put back");
                    sFpbBug = still;
                    break;
                }
                case "birthbabyshow":
                {
                    Type t = typeof(Pregnancy).GetNestedType("InternalHaveBabyHome", kFpbAll);
                    InteractionInstance i = FpbMake(t, sFpbBaby, sFpbSim);
                    FpbSet(i, t, "BabyIndex", 1);
                    FpbSet(i, t, "TotalCount", 2);
                    object posture = FpbGet(sFpbSim, typeof(Sim), "mPosture");
                    FpbSet(sFpbSim, typeof(Sim), "mPosture", null);  // as Sim.Dispose has it when it clears the queue
                    try { i.Cleanup(); }
                    finally { FpbSet(sFpbSim, typeof(Sim), "mPosture", posture); }
                    bool shown = sFpbBaby.InWorld && sFpbBaby.GetHiddenFlags() == HiddenFlags.Nothing;
                    sFpbBug = !shown;
                    sFpbWhat = "the mother goes during the birth of the first of twins: baby in the world " + sFpbBaby.InWorld + ", hidden flags " + sFpbBaby.GetHiddenFlags();
                    break;
                }
                case "piefacefresh":
                {
                    string first = FpbPie();
                    sFpbSim.SwitchToOutfitWithoutSpin(OutfitCategories.Formalwear, 0);
                    string second = FpbPie();
                    sFpbBug = first == second;
                    sFpbWhat = "first pie contest in everyday clothes, the second in formal wear: the second one shows the look of the first " + sFpbBug;
                    break;
                }
                case "mushroomrevive":
                {
                    HarvestPlant m = sFpbPlants[0];
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    int set = c[114610];
                    m.SetAlive();
                    if (!m.Alive || m.GrowthState != PlantGrowthState.Mature) throw new McpException("the mushroom is not alive in its old stage: " + m.GrowthState);
                    sFpbBug = c[114610] == set;
                    sFpbWhat = "a dead full-grown mushroom is revived: alive in its old stage, shape set again " + !sFpbBug;
                    break;
                }
            }
        }

        static string FpbRead(int part, out bool bug)
        {
            bug = sFpbBug;
            return sFpbWhat;
        }

        static void FpbUndo()
        {
            foreach (GameObject g in sFpbMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFpbMade.Clear();
            if (sFpbBaby != null)
            {
                SimDescription d = sFpbBaby.SimDescription;
                if (!sFpbBaby.HasBeenDestroyed) sFpbBaby.Destroy();
                if (d != null && d.Household != null) d.Household.Remove(d);
                if (d != null) d.Dispose();
            }
            else if (sFpbSim != null)
            {
                sFpbSim.SwitchToOutfitWithoutSpin(sFpbWore == OutfitCategories.Special ? OutfitCategories.Everyday : sFpbWore, 0);
                sFpbSim.SimDescription.RemoveSpecialOutfit("PieFace");
            }
            sFpbSim = null; sFpbBaby = null; sFpbPlants = null; sFpbWhat = null; sFpbBug = false;
            sFpbSet = false; sFpbBase = null;
        }
    }
}
