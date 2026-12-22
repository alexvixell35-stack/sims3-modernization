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
using Sims3.Gameplay.Objects.Alchemy;

namespace Ts3Agent
{
    // Forced repros for docs/11802 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The Sims are NPCs, the items are made for the test. The interview runs with one question and no offence (two numbers in memory, put
    // back by undo). poolbarlight has no step: it needs a bartender at a pool.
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
            if (op == "setup") { FrwUndo(); sFrwSet = true; FrwSetup(part, r); return r; }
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
                    Sim s = FrwPick();
                    sFrwSims[0] = s;
                    if (!s.SimDescription.IsWitch) { s.TraitManager.AddHiddenElement(TraitNames.WitchHiddenTrait); sFrwWitch = true; }
                    s.SkillManager.AddElement(SkillNames.Spellcasting);
                    s.SkillManager.GetElement(SkillNames.Spellcasting).ForceSkillLevelUp(10);
                    MagicWand w = GlobalFunctions.CreateObjectOutOfWorld("magicWandClassic", ProductVersion.EP7) as MagicWand;
                    if (w == null || !s.Inventory.TryToAddTemporary(w)) throw new McpException("no wand (Supernatural missing?)");
                    sFrwMade.Add(w);
                    sFrwItem = Ingredient.Create(IngredientData.NameToDataMap["Apple"]);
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
                    InteractionInstance i = MagicWand.CastConvert.Singleton.CreateInstance(item, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    if (!s.InteractionQueue.Add(i)) throw new McpException("the witch does not take the order");
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                    {
                        // the player cancels while she bends down with the item: after her walk, before it lies there
                        bool walked = false;
                        for (int n = 0; n < 3000 && !item.HasBeenDestroyed && s.InteractionQueue.HasInteraction(i); n++)
                        {
                            if (s.IsRouting) walked = true;
                            else if (walked && item.InInventory) { s.AddExitReason(ExitReason.UserCanceled); return; }
                            Simulator.Sleep(0u);
                        }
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
                bool gone = sFrwItem.HasBeenDestroyed;
                bug = !gone && !sFrwItem.InInventory && sFrwItem.InWorld;
                return "the spell was cancelled: the item was used up " + gone + ", lies on the ground " + bug;
            }
            if (sFrwWhat == null) throw new McpException(sw + "_force: not done yet");
            bug = sFrwBug;
            return sFrwWhat;
        }

        static void FrwUndo()
        {
            if (sFrwLoops != null) { FrwSet(null, sFrwTalk, "kInterviewLoops", sFrwLoops); FrwSet(null, sFrwTalk, "kChanceOfTakingOffense", sFrwChance); }
            foreach (Sim s in sFrwSims) if (s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
            if (sFrwSims[0] != null && !sFrwSims[0].HasBeenDestroyed && sFrwMade.Exists(delegate (GameObject g) { return g is MagicWand; }))
            {
                sFrwSims[0].SkillManager.RemoveElement(SkillNames.Spellcasting);
                if (sFrwWitch) sFrwSims[0].TraitManager.RemoveElement(TraitNames.WitchHiddenTrait);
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
