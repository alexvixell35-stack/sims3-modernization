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
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.HobbiesSkills.BrainEnhancingMachine;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Alchemy;

namespace Ts3Agent
{
    // Forced repros for docs/11802 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The Sims are NPCs, the items are made for the test. The interview runs with one question and no offence (two numbers in memory, put
    // back by undo). convertputback_force with item "fish" casts at a heavy fish with a name; with convertfishkeep (docs/6300) in the same
    // build it shows both fixes together: one such fish in the pocket, no bowl left ("same fish False": the old one was destroyed, an equal one made). poolbarlight has no step: it needs a bartender at a pool.
    public static partial class Handlers
    {
        static void RegisterForceRadioWand()
        {
            Dispatcher.Register("radiointerview_force", delegate (Args a) { return FrwRun(a, 0); });
            Dispatcher.Register("convertputback_force", delegate (Args a) { return FrwRun(a, 1); });
            Dispatcher.Register("remoteviewvalid_force", delegate (Args a) { return FrwRun(a, 2); });
        }

        static readonly string[] kFrwSwitch = { "radiointerview", "convertputback", "remoteviewvalid" };
        static readonly int[] kFrwWould = { 105060, 105063, 105066 };
        const BindingFlags kFrwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFrwBase;
        static bool sFrwSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FrwPick(params Sim[] not)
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
        static T FrwObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFrwMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFrwMade = new List<GameObject>();
        delegate void FrwVoidFn();
        static object FrwGet(object o, Type t, string f) { return t.GetField(f, kFrwAll).GetValue(o); }
        static void FrwSet(object o, Type t, string f, object v) { t.GetField(f, kFrwAll).SetValue(o, v); }
        static Delegate FrwFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFrwAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FrwMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFrwAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate bool FrwBoolFn();
        static readonly Sim[] sFrwSims = new Sim[2];
        static MobileRadioStation sFrwRadio;
        static Type sFrwTalk;
        static object sFrwLoops, sFrwChance;
        static GameObject sFrwItem;
        static bool sFrwWitch, sFrwBug;
        static string sFrwWhat;

        static object FrwRun(Args a, int part)
        {
            RequireLive();
            string sw = kFrwSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FrwUndo(); sFrwSet = true; if (part == 1 && a.Str("item", "apple") == "fish") FrwFishStart(); FrwSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFrwSet; FrwUndo(); return r; }
            if (!sFrwSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 105068) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFrwBase = (int[])c.Clone(); FrwTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFrwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFrwWould[part];
            int would = c[ws] - sFrwBase[ws], fixd = c[ws + 1] - sFrwBase[ws + 1], err = c[ws + 2] - sFrwBase[ws + 2];
            bool bug;
            string detail = FrwRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FrwSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFrwSwitch[part];
            switch (sw)
            {
                case "radiointerview":
                {
                    MobileRadioStation radio = null;
                    foreach (MobileRadioStation m in Sims3.Gameplay.Queries.GetObjects<MobileRadioStation>()) if (m.InWorld && !m.InUse) radio = m;
                    if (radio == null) throw new McpException("no radio station on a lot");
                    sFrwRadio = radio;
                    sFrwSims[0] = FrwPick(); sFrwSims[1] = FrwPick(sFrwSims);
                    foreach (Sim s in sFrwSims) if (!GlobalFunctions.PlaceAtGoodLocation(s, new World.FindGoodLocationParams(radio.Position), false)) throw new McpException("no room at the radio station");
                    sFrwTalk = typeof(MobileRadioStation).GetNestedType("ConductInterview", kFrwAll);
                    sFrwLoops = FrwGet(null, sFrwTalk, "kInterviewLoops"); sFrwChance = FrwGet(null, sFrwTalk, "kChanceOfTakingOffense");
                    FrwSet(null, sFrwTalk, "kInterviewLoops", 1); FrwSet(null, sFrwTalk, "kChanceOfTakingOffense", 0f);  // one question, no offence: for the test only
                    FrwSet(radio, typeof(MobileRadioStation), "mRadioPersonality", 20f);
                    break;
                }
                case "convertputback":
                {
                    Sim s = Sim.ActiveActor;
                    sFrwSims[0] = s;
                    if (!s.SimDescription.IsWitch)
                    {
                        sFrwWitch = true;
                        if (!s.OccultManager.AddOccultType(Sims3.UI.Hud.OccultTypes.Witch, false, false, false)) throw new McpException("this Sim cannot become a witch");
                        if (!s.HasTrait(TraitNames.WitchHiddenTrait)) s.TraitManager.AddHiddenElement(TraitNames.WitchHiddenTrait);
                    }
                    s.SkillManager.AddElement(SkillNames.Spellcasting);
                    s.SkillManager.GetElement(SkillNames.Spellcasting).ForceSkillLevelUp(10);
                    MagicWand w = GlobalFunctions.CreateObjectOutOfWorld("magicWandClassic", ProductVersion.EP7) as MagicWand;
                    if (w == null || !s.Inventory.TryToAddTemporary(w)) throw new McpException("no wand (Supernatural missing?)");
                    sFrwMade.Add(w);
                    if (sFrwFish)
                    {
                        Fish f = Fish.MakeFish(FishType.Goldfish, false, Fish.sFishData[FishType.Goldfish].MaxWeight, false);
                        f.NameComponent.SetName(kFrwFishName);
                        sFrwItem = f;
                    }
                    else sFrwItem = Ingredient.Create(IngredientData.NameToDataMap["Apple"]);
                    if (!s.Inventory.TryToAddTemporary(sFrwItem)) throw new McpException("the item does not go into the pocket");
                    sFrwMade.Add(sFrwItem);
                    break;
                }
                case "remoteviewvalid":
                {
                    sFrwSims[0] = FrwPick();
                    GameObject m = GlobalFunctions.CreateObjectOutOfWorld("BrainEnhancingMachineCollege", ProductVersion.EP9, "Sims3.Gameplay.Objects.HobbiesSkills.BrainEnhancingMachine.BrainEnhancingMachinePro,Sims3GameplayObjects", null) as GameObject;
                    if (!(m is BrainEnhancingMachinePro)) throw new McpException("no brain machine (University Life missing?)");
                    sFrwMade.Add(m); sFrwItem = m;
                    break;
                }
            }
        }

        static void FrwTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFrwSwitch[part];
            switch (sw)
            {
                case "radiointerview":
                {
                    InteractionInstance i = FrwMake(sFrwTalk, sFrwRadio, sFrwSims[0]);
                    i.SelectedObjects = new List<object>();
                    i.SelectedObjects.Add(sFrwSims[1]);
                    if (!sFrwSims[0].InteractionQueue.Add(i)) throw new McpException("the reporter does not take the order");
                    break;
                }
                case "convertputback":
                {
                    Sim s = sFrwSims[0];
                    GameObject item = sFrwItem;
                    if (!sFrwHeld) { s.Autonomy.IncrementAutonomyDisabled(); sFrwHeld = true; }
                    if (s.InteractionQueue.Count > 0 || s.Posture != s.Standing)
                    {
                        string does = s.InteractionQueue.GetHeadInteraction() == null ? "nothing" : s.InteractionQueue.GetHeadInteraction().GetType().Name;
                        s.InteractionQueue.CancelAllInteractions();
                        if (s.InteractionQueue.Count == 0) s.PopPosture();
                        throw new McpException("convertputback_force: the witch does not stand and wait yet (" + does + ", " + s.Posture + ")");
                    }
                    // no result is cheap enough for this witch: the spell always fails, by EA's own rule
                    int[] most = (int[])FrwGet(null, typeof(MagicWand.CastConvert), "kMaxConversionValue");
                    if (sFrwMost == null) sFrwMost = (int[])most.Clone();
                    for (int k = 0; k < most.Length; k++) most[k] = -1;
                    // and where EA draws no result at all the chance decides: far below zero for a witch of level 10
                    if (sFrwRate == null) sFrwRate = FrwGet(null, typeof(MagicWand), "kSkillLevelSuccessRateMultiplier");
                    FrwSet(null, typeof(MagicWand), "kSkillLevelSuccessRateMultiplier", -1000f);
                    // a disaster uses the item up by EA's rule: only the plain failure leaves it lying there
                    foreach (MagicWand any in s.Inventory.FindAll<MagicWand>(false))
                    {
                        Type t = any.GetType();
                        if (sFrwEpic.ContainsKey(t)) continue;
                        sFrwEpic[t] = FrwGet(null, t, "kEpicFailChance");
                        FrwSet(null, t, "kEpicFailChance", -1f);
                    }
                    // EA's own spell: NRaas Hybrid puts its own version into Singleton, and the fix does not act on that one
                    InteractionDefinition eaSpell = (InteractionDefinition)Activator.CreateInstance(typeof(MagicWand.CastConvert).GetNestedType("Definition", kFrwAll), true);
                    sFrwWhat = null; sFrwTries = "";
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                    {
                        // EA lays the item down first; where there is no way to a table and no room on the ground the spell does not begin: then from another spot of the yard
                        for (int again = 0; again < 5 && item.InInventory && !item.HasBeenDestroyed; again++)
                        {
                            Vector3 spot = s.LotHome.GetRandomPosition(false, true, TerrainType.LotTerrain);
                            if (spot == Vector3.OutOfWorld || !GlobalFunctions.PlaceAtGoodLocation(s, new World.FindGoodLocationParams(spot), false)) { sFrwTries += " no spot;"; continue; }
                            Simulator.Sleep(30u);  // his lot and room change with the next tick
                            InteractionInstance i = eaSpell.CreateInstance(item, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                            if (!s.InteractionQueue.Add(i)) { sFrwTries += " refused, posture " + s.Posture + ", orders " + s.InteractionQueue.Count + ";"; continue; }
                            while (!s.HasBeenDestroyed && s.InteractionQueue.HasInteraction(i)) Simulator.Sleep(5u);
                            sFrwTries += " ended by " + s.ExitReason + ", item in the pocket " + item.InInventory + ";";
                            if (item.HasBeenDestroyed || FrwNow(105063) != sFrwBase[105063] || FrwNow(105064) != sFrwBase[105064]) break;
                        }
                        sFrwWhat = "over";
                    }));
                    break;
                }
                case "remoteviewvalid":
                {
                    // Run in a task that is not the Sim's own: EA's walk fails there, so the machine is not used
                    Type view = typeof(BrainEnhancingMachinePro.RemoteViewing);
                    InteractionInstance i = FrwMake(typeof(BrainEnhancingMachinePro.RemoteViewingRandomSim), sFrwItem, sFrwSims[0]);
                    FrwSet(i, view, "mSimToSpyOn", sFrwSims[0]);  // drawn: somebody on the viewer's own lot
                    FrwSet(i, view, "mRandomSimSpiedOn", true);
                    FrwBoolFn run = (FrwBoolFn)FrwFn(typeof(FrwBoolFn), i, view, "Run");
                    Sim me = sFrwSims[0];
                    sFrwWhat = null;
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                    {
                        run();
                        Sim seen = (Sim)FrwGet(i, view, "mSimToSpyOn");
                        sFrwBug = seen.LotCurrent == me.LotCurrent || seen.SimDescription.TeenOrBelow;
                        sFrwWhat = "drawn: somebody on the same lot; looks at a Sim the menu would not offer " + sFrwBug;
                        i.Cleanup();
                    }));
                    break;
                }
            }
        }

        static string FrwRead(int part, out bool bug)
        {
            string sw = kFrwSwitch[part];
            if (sw == "radiointerview")
            {
                float f = (float)FrwGet(sFrwRadio, typeof(MobileRadioStation), "mRadioPersonality");
                bug = f <= 20f;
                return "a good interview: popularity 20 then " + f;
            }
            if (sw == "convertputback")
            {
                if (sFrwWhat == null) throw new McpException("convertputback_force: the spell is still being cast:" + sFrwTries);
                if (sFrwFish)
                {
                    List<Fish> mine = FrwFishes();
                    List<FishBowlBase> bowls = FrwBowls();
                    bool heavy = mine.Count == 1 && mine[0].Weight == Fish.sFishData[FishType.Goldfish].MaxWeight;
                    bug = !heavy || bowls.Count > 0;
                    return "the spell failed: the fish is in the pocket " + mine.Count + " times, with its weight " + heavy + ", same fish " + (mine.Count == 1 && mine[0] == sFrwItem) + ", bowls left " + bowls.Count + "; convertfishkeep on " + ModOn("convertfishkeep") + "; tries:" + sFrwTries;
                }
                bool gone = sFrwItem.HasBeenDestroyed;
                bug = !gone && !sFrwItem.InInventory && sFrwItem.InWorld;
                return "the spell failed: the item was used up " + gone + ", lies on the ground " + bug + (bug ? "" : " (in the pocket " + sFrwItem.InInventory + ", in the world " + sFrwItem.InWorld + "; tries:" + sFrwTries + ")");
            }
            if (sFrwWhat == null) throw new McpException(sw + "_force: not done yet");
            bug = sFrwBug;
            return sFrwWhat;
        }

        const string kFrwFishName = "Ts3PocketFish";
        static bool sFrwFish;
        static readonly List<FishBowlBase> sFrwBowls = new List<FishBowlBase>();  // bowls in town before the test
        // Before the rest of the setup, which can stop half-way: undo takes every bowl that is not in the list for one of the test.
        static void FrwFishStart()
        {
            sFrwBowls.Clear();
            sFrwBowls.AddRange(Sims3.Gameplay.Queries.GetObjects<FishBowlBase>());
            sFrwFish = true;
        }
        static List<Fish> FrwFishes()
        {
            List<Fish> l = new List<Fish>();
            if (sFrwSims[0] == null || sFrwSims[0].HasBeenDestroyed || sFrwSims[0].Inventory == null) return l;
            foreach (Fish f in sFrwSims[0].Inventory.FindAll<Fish>(false)) if (!f.HasBeenDestroyed && f.NameComponent != null && f.NameComponent.Name == kFrwFishName) l.Add(f);
            return l;
        }
        static List<FishBowlBase> FrwBowls()
        {
            List<FishBowlBase> l = new List<FishBowlBase>();
            foreach (FishBowlBase b in Sims3.Gameplay.Queries.GetObjects<FishBowlBase>()) if (b != null && !b.HasBeenDestroyed && !sFrwBowls.Contains(b)) l.Add(b);
            return l;
        }
        static string sFrwTries = "";
        static int FrwNow(int i) { return ((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters"))[i]; }
        static int[] sFrwMost;
        static object sFrwRate;
        static readonly Dictionary<Type, object> sFrwEpic = new Dictionary<Type, object>();
        static bool sFrwHeld;
        static void FrwUndo()
        {
            if (sFrwMost != null) sFrwMost.CopyTo((int[])FrwGet(null, typeof(MagicWand.CastConvert), "kMaxConversionValue"), 0);
            if (sFrwRate != null) FrwSet(null, typeof(MagicWand), "kSkillLevelSuccessRateMultiplier", sFrwRate);
            sFrwRate = null;
            foreach (KeyValuePair<Type, object> e in sFrwEpic) FrwSet(null, e.Key, "kEpicFailChance", e.Value);
            sFrwEpic.Clear();
            sFrwMost = null;
            if (sFrwHeld && sFrwSims[0] != null && !sFrwSims[0].HasBeenDestroyed) sFrwSims[0].Autonomy.DecrementAutonomyDisabled();
            sFrwHeld = false;
            if (sFrwLoops != null) { FrwSet(null, sFrwTalk, "kInterviewLoops", sFrwLoops); FrwSet(null, sFrwTalk, "kChanceOfTakingOffense", sFrwChance); }
            foreach (Sim s in sFrwSims) if (s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
            if (sFrwSims[0] != null && !sFrwSims[0].HasBeenDestroyed && sFrwMade.Exists(delegate (GameObject g) { return g is MagicWand; }))
            {
                sFrwSims[0].SkillManager.RemoveElement(SkillNames.Spellcasting);
                if (sFrwWitch) { sFrwSims[0].OccultManager.RemoveOccultType(Sims3.UI.Hud.OccultTypes.Witch); sFrwSims[0].TraitManager.RemoveElement(TraitNames.WitchHiddenTrait); }
            }
            if (sFrwFish)
            {
                foreach (Fish f in FrwFishes()) if (!sFrwMade.Contains(f)) sFrwMade.Add(f);
                foreach (FishBowlBase b in FrwBowls()) sFrwMade.Add(b);
                sFrwBowls.Clear();
                sFrwFish = false;
            }
            foreach (GameObject o in sFrwMade)
                if (o != null && !o.HasBeenDestroyed)
                {
                    if (o.InInventory && sFrwSims[0] != null && sFrwSims[0].Inventory != null) sFrwSims[0].Inventory.RemoveByForce(o);
                    o.Destroy();
                }
            sFrwMade.Clear();
            sFrwSims[0] = null; sFrwSims[1] = null;
            sFrwLoops = null; sFrwRadio = null; sFrwItem = null; sFrwWhat = null; sFrwBug = false; sFrwWitch = false;
            sFrwSet = false; sFrwBase = null;
        }
    }
}
