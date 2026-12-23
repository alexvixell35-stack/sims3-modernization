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
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Controllers;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/10802 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The NPC does not really brew or practise: his action is put at the head of his queue for the one question.
    public static partial class Handlers
    {
        static void RegisterForceBrewPractice()
        {
            Dispatcher.Register("brewretry_force", delegate (Args a) { return FbpRun(a, 0); });
            Dispatcher.Register("practiceon_force", delegate (Args a) { return FbpRun(a, 1); });
        }

        static readonly string[] kFbpSwitch = { "brewretry", "practiceon" };
        static readonly int[] kFbpWould = { 95060, 95063 };
        const BindingFlags kFbpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFbpBase;
        static bool sFbpSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled. Not in a room the household has not explored:
        // EA refuses every order there.
        static Sim FbpPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && (s.OccultManager.CurrentOccultTypes == OccultTypes.None || s.OccultManager.CurrentOccultTypes == OccultTypes.Witch) && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null && !TombRoomManager.IsObjectInAFoggedRoom(s))
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FbpObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFbpMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFbpMade = new List<GameObject>();
        delegate void FbpVoidFn();
        static object FbpGet(object o, Type t, string f) { return t.GetField(f, kFbpAll).GetValue(o); }
        static void FbpSet(object o, Type t, string f, object v) { t.GetField(f, kFbpAll).SetValue(o, v); }
        static Delegate FbpFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFbpAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FbpMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFbpAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sFbpSim;
        static AlchemyStation sFbpStation;
        static MagicWand sFbpWand;
        static AlchemyRecipe sFbpLearned;
        static bool sFbpWitch, sFbpBug;
        static string sFbpWhat;
        delegate void FbpAfterFn(InteractionInstance i);

        // Runs the test while this action counts as the one the Sim is at; then his queue is emptied again.
        static void FbpHead(Sim s, InteractionInstance i, FbpVoidFn test)
        {
            s.InteractionQueue.CancelAllInteractions();
            if (s.InteractionQueue.Count > 0) throw new McpException("the NPC is still busy, run setup again");
            FieldInfo active = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kFbpAll), locked = typeof(InteractionQueue).GetField("mIsHeadInteractionLocked", kFbpAll);
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            InteractionTestResult why = i.InteractionDefinition.Test(ref p, ref tip);  // Add answers no without a word: ask EA's test first
            if (!InteractionDefinitionUtilities.IsPass(why) || !s.InteractionQueue.Add(i))
                throw new McpException("EA refuses " + i.GetType().Name + " for " + s.FullName + ": " + why + (tip != null ? " (" + tip() + ")" : ""));
            object a = active.GetValue(s.InteractionQueue), l = locked.GetValue(s.InteractionQueue);
            try
            {
                active.SetValue(s.InteractionQueue, true);
                locked.SetValue(s.InteractionQueue, true);
                if (s.CurrentInteraction != i) throw new McpException("the NPC does something else");
                test();
            }
            finally
            {
                active.SetValue(s.InteractionQueue, a);
                locked.SetValue(s.InteractionQueue, l);
                s.InteractionQueue.CancelAllInteractions();
                s.ClearExitReasons();
            }
        }

        // The step of ts3fixes at the end of a brew; its hook on Run calls the same.
        static void FbpAfter(InteractionInstance brew)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod("BrpAfter", kFbpAll) : null;
                if (m != null) { ((FbpAfterFn)Delegate.CreateDelegate(typeof(FbpAfterFn), m))(brew); return; }  // bind-ok: ours, not hooked
            }
            throw new McpException("brewretry is not in this package");
        }

        static object FbpRun(Args a, int part)
        {
            RequireLive();
            string sw = kFbpSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FbpUndo(); sFbpSet = true; FbpSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFbpSet; FbpUndo(); return r; }
            if (!sFbpSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 95065) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFbpBase = (int[])c.Clone(); FbpTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFbpBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFbpWould[part];
            int would = c[ws] - sFbpBase[ws], fixd = c[ws + 1] - sFbpBase[ws + 1], err = c[ws + 2] - sFbpBase[ws + 2];
            bool bug;
            string detail = FbpRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FbpSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFbpSwitch[part];
            switch (sw)
            {
                case "brewretry":
                {
                    sFbpSim = FbpPick();
                    Skill k = sFbpSim.SkillManager.AddElement(SkillNames.Spellcraft);
                    while (k.SkillLevel < 3) k.ForceSkillLevelUp(k.SkillLevel + 1);
                    // EA offers the station only to Sims who know a recipe
                    List<AlchemyRecipe> known = ((SpellcraftSkill)k).KnownAlchemyRecipes;
                    if (known.Count == 0) foreach (AlchemyRecipe a in AlchemyRecipe.AlchemyRecipes) { sFbpLearned = a; known.Add(a); break; }
                    sFbpSim.Motives.MaxEverything();
                    AlchemyStation fogged = null;
                    foreach (AlchemyStation a in Sims3.Gameplay.Queries.GetObjects<AlchemyStation>())
                    {
                        if (a.HasBeenDestroyed || a.InUse || !a.InWorld) continue;
                        if (TombRoomManager.IsObjectInAFoggedRoom(a)) fogged = a; else sFbpStation = a;
                    }
                    if (sFbpStation == null && fogged != null)
                    {
                        // bought into a room the household has not explored (a neighbour's flat): beside the NPC instead
                        Vector3 v = sFbpSim.Position, f = Vector3.UnitZ;
                        if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocationNearby(fogged, ref v, ref f) || TombRoomManager.IsPointInAFoggedRoom(v)) throw new McpException("brewretry_force: the alchemy station stands in an unexplored room and there is no free spot beside the NPC");
                        fogged.SetPosition(v); fogged.SetForward(f);
                        sFbpStation = fogged;
                    }
                    if (sFbpStation == null) throw new McpException("brewretry_force: no free alchemy station");
                    break;
                }
                case "practiceon":
                {
                    // EA lets only a witch with a wand practise
                    sFbpSim = FbpPick();
                    if (sFbpSim.OccultManager.CurrentOccultTypes == OccultTypes.None)
                    {
                        sFbpWitch = sFbpSim.OccultManager.AddOccultType(OccultTypes.Witch, false, false, false);
                        if (!sFbpWitch) throw new McpException("practiceon_force: could not make the NPC a witch for the test");
                    }
                    if (!MagicWand.HasWand(sFbpSim))
                    {
                        sFbpWand = GlobalFunctions.CreateObjectOutOfWorld("magicWandClassic", ProductVersion.EP7, null, null) as MagicWand;
                        if (sFbpWand == null || !sFbpSim.Inventory.TryToAdd(sFbpWand)) throw new McpException("practiceon_force: could not give the NPC a wand (Supernatural not installed?)");
                    }
                    break;
                }
            }
        }

        static void FbpTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFbpSwitch[part];
            switch (sw)
            {
                case "brewretry":
                {
                    Sim s = sFbpSim;
                    Type mix = typeof(AlchemyStation).GetNestedType("MixPotion", kFbpAll);
                    InteractionInstance brew = FbpMake(mix, sFbpStation, s);
                    AlchemyRecipe rec = null;
                    foreach (AlchemyRecipe a in AlchemyRecipe.AlchemyRecipes) { rec = a; break; }
                    AlchemyPotion potion = AlchemyPotion.CreatePotion(rec, false, s.SimDescription.SimDescriptionId);
                    FbpSet(brew, mix, "mChosenRecipe", rec);
                    FbpSet(brew, mix, "mCreatedPotion", potion);
                    FbpHead(s, brew, delegate
                    {
                        s.ClearExitReasons();
                        s.AddExitReason(ExitReason.Finished);  // the time is over and the draw was a failure
                        FbpAfter(brew);
                        int n = 0;
                        foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != brew && i.GetType() == mix) n++;
                        sFbpBug = n == 0;
                    });
                    potion.Destroy();
                    sFbpWhat = "the order is over after a failed brew " + sFbpBug;
                    break;
                }
                case "practiceon":
                {
                    Sim s = sFbpSim;
                    MagicWand.PracticeSpellCasting practice = (MagicWand.PracticeSpellCasting)FbpMake(typeof(MagicWand.PracticeSpellCasting), s, s);
                    FbpSet(practice, typeof(MagicWand.PracticeSpellCasting), "mStartTime", SimClock.CurrentTicks - SimClock.ConvertToTicks(61f, TimeUnit.Minutes));
                    foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Bladder, CommodityKind.Energy, CommodityKind.Fun, CommodityKind.Social, CommodityKind.Hygiene, CommodityKind.Hunger }) s.Motives.SetMax(k);
                    FbpHead(s, practice, delegate
                    {
                        s.ClearExitReasons();
                        practice.LoopDel(null, new InteractionInstance.LoopData());
                        sFbpBug = s.HasExitReason(ExitReason.Finished);
                    });
                    sFbpWhat = "the ordered practice is over " + sFbpBug;
                    break;
                }
            }
        }

        static string FbpRead(int part, out bool bug)
        {
            bug = sFbpBug;
            return sFbpWhat;
        }

        static void FbpUndo()
        {
            Sim s = sFbpSim;
            if (s != null && !s.HasBeenDestroyed)
            {
                s.InteractionQueue.CancelAllInteractions();
                if (sFbpWand != null && s.Inventory.Contains(sFbpWand)) s.Inventory.RemoveByForce(sFbpWand);
                if (sFbpWitch) s.OccultManager.RemoveOccultType(OccultTypes.Witch);
                SpellcraftSkill k = s.SkillManager.GetElement(SkillNames.Spellcraft) as SpellcraftSkill;
                if (sFbpLearned != null && k != null) k.KnownAlchemyRecipes.Remove(sFbpLearned);
            }
            if (sFbpWand != null && !sFbpWand.HasBeenDestroyed) sFbpWand.Destroy();
            sFbpWand = null; sFbpWitch = false; sFbpLearned = null;
            sFbpSim = null; sFbpStation = null; sFbpWhat = null; sFbpBug = false;
            sFbpSet = false; sFbpBase = null;
        }
    }
}
