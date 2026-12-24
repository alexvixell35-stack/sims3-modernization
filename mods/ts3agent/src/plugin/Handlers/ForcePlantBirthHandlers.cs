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
            Dispatcher.Register("plantbareripe_force", delegate (Args a) { return FpbqRun(a, 0); });
            Dispatcher.Register("birthbabyshow_force", delegate (Args a) { return FpbqRun(a, 1); });
            Dispatcher.Register("piefacefresh_force", delegate (Args a) { return FpbqRun(a, 2); });
            Dispatcher.Register("mushroomrevive_force", delegate (Args a) { return FpbqRun(a, 3); });
        }

        static readonly string[] kFpbqSwitch = { "plantbareripe", "birthbabyshow", "piefacefresh", "mushroomrevive" };
        static readonly int[] kFpbqWould = { 114600, 114603, 114606, 114609 };
        const BindingFlags kFpbqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFpbqBase;
        static bool sFpbqSet;
        static readonly List<GameObject> sFpbqMade = new List<GameObject>();
        static HarvestPlant[] sFpbqPlants;
        static Sim sFpbqSim, sFpbqBaby;
        static OutfitCategories sFpbqWore;
        static bool sFpbqBug;
        static string sFpbqWhat, sFpbqFirst;
        delegate void FpbqVoid();
        delegate bool FpbqBool();
        static object FpbqGet(object o, Type t, string f) { return t.GetField(f, kFpbqAll).GetValue(o); }
        static void FpbqSet(object o, Type t, string f, object v) { t.GetField(f, kFpbqAll).SetValue(o, v); }

        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FpbqPick(bool female, params Sim[] not)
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

        static InteractionInstance FpbqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFpbqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        // EA's own CreatePieFace for the test Sim; the key of the look it put on.
        static string FpbqPie()
        {
            Type t = typeof(Sims3.Gameplay.Objects.Appliances.Fridge).Assembly.GetType("Sims3.Gameplay.Objects.Miscellaneous.EatingContestStand+ParticipateInContest", true);  // EA's class is internal
            object i = Activator.CreateInstance(t, true);
            FpbqSet(i, t.BaseType, "Actor", sFpbqSim);
            ((InteractionInstance)i).InstanceActor = sFpbqSim;  // EA sets both when it makes an order; the fix reads this one
            FpbqBool pie = (FpbqBool)Delegate.CreateDelegate(typeof(FpbqBool), i, t.GetMethod("CreatePieFace", kFpbqAll));  // bind-ok: EA's concrete method
            if (!pie()) throw new McpException("this Sim gets no pie on the face");
            SimOutfit o = sFpbqSim.SimDescription.GetSpecialOutfit(ResourceUtils.HashString32("PieFace"));
            if (o == null) throw new McpException("no pie outfit was made (Seasons is not installed?)");
            return FpbqLook(o);
        }

        // Clothes and hair, part by part. Not the outfit's key: EA builds it from a name that is the same for every pie outfit of this Sim.
        static string FpbqLook(SimOutfit o)
        {
            List<string> all = new List<string>();
            foreach (CASPart p in o.Parts) all.Add(p.Key.ToString());
            if (all.Count == 0) throw new McpException("setup: an outfit without parts");
            all.Sort(string.CompareOrdinal);
            return string.Join(",", all.ToArray());
        }

        // A plant in new soil on the active household's lot, from this seed; null = the first mushroom.
        static HarvestPlant FpbqPlant(string name)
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
            sFpbqMade.Add(soil);
            HarvestPlant p = Plant.CreatePlantFromSeed(seed, soil, null) as HarvestPlant;
            if (p == null) throw new McpException("no plant from " + data.Name);
            sFpbqMade.Insert(0, p);
            return p;
        }

        static int FpbqFruit(HarvestPlant p)
        {
            int n = 0;
            foreach (Slot s in p.GetContainmentSlots()) if (p.GetContainedObject(s) != null) n++;
            return n;
        }

        // The pass of the fix, without the wait of one minute after a load.
        static void FpbqPass()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod("PbiPass");
                if (m == null) continue;
                ((FpbqVoid)Delegate.CreateDelegate(typeof(FpbqVoid), m))();  // bind-ok: our own static method
                return;
            }
            throw new McpException("Fixes.PbiPass not found (older ts3fixes package)");
        }

        static object FpbqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFpbqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FpbqUndo(); sFpbqSet = true; FpbqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFpbqSet; FpbqUndo(); return r; }
            if (!sFpbqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114611) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFpbqBase = (int[])c.Clone(); FpbqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFpbqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFpbqWould[part];
            int would = c[ws] - sFpbqBase[ws], fixd = c[ws + 1] - sFpbqBase[ws + 1], err = c[ws + 2] - sFpbqBase[ws + 2];
            bool bug;
            string detail = FpbqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FpbqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFpbqSwitch[part];
            switch (sw)
            {
                case "plantbareripe":
                {
                    HarvestPlant bush = FpbqPlant("Tomato"), stuck = FpbqPlant("Tomato"), picked = FpbqPlant("Tomato"), cold = FpbqPlant("Tomato"), tree = FpbqPlant("Apple");
                    foreach (HarvestPlant p in new HarvestPlant[] { stuck, picked })
                    {
                        FpbqSet(p, typeof(Plant), "mLeaflessState", false);
                        FpbqSet(p, typeof(Plant), "mDormant", false);
                        p.SetGrowthState(PlantGrowthState.Mature);
                        p.SetGrowthState(PlantGrowthState.Harvest);
                        if (FpbqFruit(p) == 0) throw new McpException("no fruit on a tomato plant in plain weather");
                        foreach (Slot s in p.GetContainmentSlots())
                        {
                            GameObject g = p.GetContainedObject(s) as GameObject;
                            if (g != null) { g.UnParent(); g.Destroy(); }
                        }
                    }
                    stuck.RemoveHarvestStateTimeoutAlarm();
                    foreach (HarvestPlant p in new HarvestPlant[] { bush, cold, tree })
                    {
                        FpbqSet(p, typeof(Plant), "mLeaflessState", true);
                        FpbqSet(p, typeof(Plant), "mDormant", p == cold);
                        p.SetGrowthState(PlantGrowthState.Mature);
                    }
                    sFpbqPlants = new HarvestPlant[] { bush, stuck, picked, cold, tree };
                    break;
                }
                case "birthbabyshow":
                {
                    sFpbqSim = FpbqPick(true);
                    Sim dad = FpbqPick(false, sFpbqSim);
                    if (sFpbqSim.Household.NumMembers >= 8) throw new McpException("the household of the test mother is full");
                    SimDescription d = Genetics.MakeDescendant(dad.SimDescription, sFpbqSim.SimDescription, CASAgeGenderFlags.Baby, CASAgeGenderFlags.Female, 0f, new Random(), false, false, true);
                    if (d == null) throw new McpException("no baby was made");
                    sFpbqSim.Household.Add(d);
                    sFpbqBaby = d.Instantiate(Vector3.Empty);
                    sFpbqBaby.SetPosition(sFpbqSim.Position);
                    Pregnancy.TotallyHideBaby(sFpbqBaby);
                    break;
                }
                case "piefacefresh":
                {
                    sFpbqSim = FpbqPick(false);
                    if (sFpbqSim.SimDescription.GetSpecialOutfitIndexFromKey(ResourceUtils.HashString32("PieFace")) >= 0) throw new McpException("the test Sim has been in a pie contest before");
                    sFpbqWore = sFpbqSim.CurrentOutfitCategory;
                    SimOutfit day = sFpbqSim.SimDescription.GetOutfit(OutfitCategories.Everyday, 0), formal = sFpbqSim.SimDescription.GetOutfit(OutfitCategories.Formalwear, 0);
                    if (day == null || formal == null || FpbqLook(day) == FpbqLook(formal)) throw new McpException("setup: this Sim's formal wear is his everyday look");
                    sFpbqSim.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
                    sFpbqFirst = FpbqPie();
                    // The second contest is a step later: EA takes the clothes from the Sim's body, which must have changed by then.
                    sFpbqSim.SwitchToOutfitWithoutSpin(OutfitCategories.Formalwear, 0);
                    break;
                }
                case "mushroomrevive":
                {
                    HarvestPlant m = FpbqPlant(null);
                    m.SetGrowthState(PlantGrowthState.Mature);
                    m.SetDead();
                    if (m.Alive) throw new McpException("the mushroom did not die");
                    sFpbqPlants = new HarvestPlant[] { m };
                    break;
                }
            }
        }

        static void FpbqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFpbqSwitch[part];
            switch (sw)
            {
                case "plantbareripe":
                {
                    HarvestPlant bush = sFpbqPlants[0], stuck = sFpbqPlants[1], picked = sFpbqPlants[2], cold = sFpbqPlants[3], tree = sFpbqPlants[4];
                    foreach (HarvestPlant p in new HarvestPlant[] { bush, cold, tree }) p.SetGrowthState(PlantGrowthState.Harvest);
                    int fruit = FpbqFruit(bush), onCold = FpbqFruit(cold), onTree = FpbqFruit(tree), given = (int)FpbqGet(stuck, typeof(HarvestPlant), "mLifetimeHarvestablesYielded");
                    FpbqPass();
                    bool still = stuck.GrowthState == PlantGrowthState.Harvest;
                    sFpbqWhat = "a tomato plant ripens while the trees are bare: fruit " + fruit + "; one that got stuck, after the pass that follows a load: still ripe and empty " + still
                        + "; must stay as they are: fruit on a frozen plant " + onCold + ", on a bare apple tree " + onTree + ", picked plant with its timer moved on " + (picked.GrowthState != PlantGrowthState.Harvest);
                    if (onCold != 0 || onTree != 0 || picked.GrowthState != PlantGrowthState.Harvest) throw new McpException("a plant changed that must not: " + sFpbqWhat);
                    if (FpbqFruit(stuck) != 0 || (int)FpbqGet(stuck, typeof(HarvestPlant), "mLifetimeHarvestablesYielded") != given) throw new McpException("the repair gave fruit: " + sFpbqWhat);
                    if ((fruit == 0) != still) throw new McpException("only one of the two is fixed: " + sFpbqWhat);
                    if (!(bool)FpbqGet(bush, typeof(Plant), "mLeaflessState")) throw new McpException("the bare flag of the plant was not put back");
                    sFpbqBug = still;
                    break;
                }
                case "birthbabyshow":
                {
                    Type t = typeof(Pregnancy).GetNestedType("InternalHaveBabyHome", kFpbqAll);
                    InteractionInstance i = FpbqMake(t, sFpbqBaby, sFpbqSim);
                    FpbqSet(i, t, "BabyIndex", 1);
                    FpbqSet(i, t, "TotalCount", 2);
                    object posture = FpbqGet(sFpbqSim, typeof(Sim), "mPosture");
                    FpbqSet(sFpbqSim, typeof(Sim), "mPosture", null);  // as Sim.Dispose has it when it clears the queue
                    try { i.Cleanup(); }
                    finally { FpbqSet(sFpbqSim, typeof(Sim), "mPosture", posture); }
                    bool shown = sFpbqBaby.InWorld && sFpbqBaby.GetHiddenFlags() == HiddenFlags.Nothing;
                    sFpbqBug = !shown;
                    sFpbqWhat = "the mother goes during the birth of the first of twins: baby in the world " + sFpbqBaby.InWorld + ", hidden flags " + sFpbqBaby.GetHiddenFlags();
                    break;
                }
                case "piefacefresh":
                {
                    string worn = FpbqLook(sFpbqSim.CurrentOutfit), formal = FpbqLook(sFpbqSim.SimDescription.GetOutfit(OutfitCategories.Formalwear, 0));
                    if (worn != formal) throw new McpException("setup: the Sim does not wear the formal clothes yet");
                    sFpbqBug = sFpbqFirst == FpbqPie();
                    sFpbqWhat = "first pie contest in everyday clothes, the second in formal wear: the second one shows the look of the first " + sFpbqBug;
                    break;
                }
                case "mushroomrevive":
                {
                    HarvestPlant m = sFpbqPlants[0];
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    int set = c[114610];
                    m.SetAlive();
                    if (!m.Alive || m.GrowthState != PlantGrowthState.Mature) throw new McpException("the mushroom is not alive in its old stage: " + m.GrowthState);
                    sFpbqBug = c[114610] == set;
                    sFpbqWhat = "a dead full-grown mushroom is revived: alive in its old stage, shape set again " + !sFpbqBug;
                    break;
                }
            }
        }

        static string FpbqRead(int part, out bool bug)
        {
            bug = sFpbqBug;
            return sFpbqWhat;
        }

        static void FpbqUndo()
        {
            foreach (GameObject g in sFpbqMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFpbqMade.Clear();
            if (sFpbqBaby != null)
            {
                SimDescription d = sFpbqBaby.SimDescription;
                if (!sFpbqBaby.HasBeenDestroyed) sFpbqBaby.Destroy();
                if (d != null && d.Household != null) d.Household.Remove(d);
                if (d != null) d.Dispose();
            }
            else if (sFpbqSim != null)
            {
                sFpbqSim.SwitchToOutfitWithoutSpin(sFpbqWore == OutfitCategories.Special ? OutfitCategories.Everyday : sFpbqWore, 0);
                sFpbqSim.SimDescription.RemoveSpecialOutfit("PieFace");
            }
            sFpbqSim = null; sFpbqBaby = null; sFpbqPlants = null; sFpbqWhat = null; sFpbqFirst = null; sFpbqBug = false;
            sFpbqSet = false; sFpbqBase = null;
        }
    }
}
