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
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Objects.CookingObjects;

namespace Ts3Agent
{
    // Forced repros for docs/9902 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // One idle NPC; op undo repairs what was broken and takes the food away. Nothing of the player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceEverydayNeeds()
        {
            Dispatcher.Register("clogavoid_force", delegate (Args a) { return FevcqwRun(a, 0); });
            Dispatcher.Register("accidentrecheck_force", delegate (Args a) { return FevcqwRun(a, 1); });
            Dispatcher.Register("handsinkpick_force", delegate (Args a) { return FevcqwRun(a, 2); });
            Dispatcher.Register("vegputdown_force", delegate (Args a) { return FevcqwRun(a, 3); });
        }

        static readonly string[] kFevcqwSwitch = { "clogavoid", "accidentrecheck", "handsinkpick", "vegputdown" };
        static readonly int[] kFevcqwWould = { 86040, 86043, 86046, 86049 };
        const BindingFlags kFevcqwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFevcqwBase;
        static bool sFevcqwSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FevcqwPick(params Sim[] not)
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
        static T FevcqwObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFevcqwMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFevcqwMade = new List<GameObject>();
        delegate void FevcqwVoidFn();
        static object FevcqwGet(object o, Type t, string f) { return t.GetField(f, kFevcqwAll).GetValue(o); }
        static void FevcqwSet(object o, Type t, string f, object v) { t.GetField(f, kFevcqwAll).SetValue(o, v); }
        static Delegate FevcqwFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFevcqwAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FevcqwMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFevcqwAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sFevcqwSim;
        static GameObject sFevcqwThing;
        static bool sFevcqwBug;
        static float sFevcqwBladder;
        static string sFevcqwWhat;

        // an NPC on a lot with two objects of this kind that he may go to
        static void FevcqwAt<T>() where T : GameObject
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.IsSleeping || s.Parent != null || !s.SimDescription.TeenOrAbove || s.LotCurrent == null || s.LotCurrent.IsWorldLot
                    || s.BuffManager.HasElement(BuffNames.ReallyHasToPee)) continue;
                sFevcqwSim = s;
                T one = FevcqwNear<T>(null);
                if (one != null && FevcqwNear<T>(one) != null) return;
            }
            sFevcqwSim = null;
            throw new McpException("no NPC on a lot with two working objects of class " + typeof(T).Name);
        }

        static T FevcqwNear<T>(GameObject not) where T : GameObject
        {
            foreach (T o in sFevcqwSim.LotCurrent.GetObjects<T>())
                if (o != not && !o.HasBeenDestroyed && o.InWorld && !o.InUse && o.Repairable != null && !o.Repairable.Broken && sFevcqwSim.IsAllowedInRoom(o.RoomId)) return o;
            return null;
        }

        static object FevcqwRun(Args a, int part)
        {
            RequireLive();
            string sw = kFevcqwSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FevcqwUndo(); sFevcqwSet = true; FevcqwSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFevcqwSet; FevcqwUndo(); return r; }
            if (!sFevcqwSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 86051) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFevcqwBase = (int[])c.Clone(); FevcqwTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFevcqwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFevcqwWould[part];
            int would = c[ws] - sFevcqwBase[ws], fixd = c[ws + 1] - sFevcqwBase[ws + 1], err = c[ws + 2] - sFevcqwBase[ws + 2];
            bool bug;
            string detail = FevcqwRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FevcqwSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFevcqwSwitch[part];
            switch (sw)
            {
                case "clogavoid":
                {
                    FevcqwAt<Toilet>();
                    sFevcqwThing = FevcqwNear<Toilet>(null);
                    if (FevcqwNear<Toilet>(sFevcqwThing) == null) throw new McpException("clogavoid_force: no second working toilet");
                    sFevcqwThing.Repairable.BreakObject();
                    break;
                }
                case "accidentrecheck":
                {
                    sFevcqwSim = FevcqwPick();
                    sFevcqwBladder = sFevcqwSim.Motives.GetValue(CommodityKind.Bladder);
                    break;
                }
                case "handsinkpick":
                {
                    FevcqwAt<Sink>();
                    sFevcqwThing = Toilet.FindClosestSink(sFevcqwSim);
                    if (sFevcqwThing == null || FevcqwNear<Sink>(sFevcqwThing) == null) throw new McpException("handsinkpick_force: no second working sink");
                    sFevcqwThing.Repairable.BreakObject();
                    break;
                }
                case "vegputdown":
                {
                    sFevcqwSim = FevcqwPick();
                    GameObject food = null;  // not by way of his pocket: EA deletes food there for an NPC
                    foreach (Sims3.Gameplay.Objects.FoodObjects.Recipe d in Sims3.Gameplay.Objects.FoodObjects.Recipe.Recipes)
                        if (d.CanMakeSingleServing && !d.IsSnack && !d.IsPetFood) { food = d.CreateFinishedFood(Sims3.Gameplay.Objects.FoodObjects.Recipe.MealQuantity.Single, Sims3.Gameplay.Objects.Quality.Neutral) as GameObject; if (food != null) break; }
                    if (food == null) throw new McpException("vegputdown_force: EA made no meal");
                    sFevcqwMade.Add(food);
                    food.ParentToSlot(sFevcqwSim, Sim.ContainmentSlots.RightHand);
                    CarrySystem.EnterWhileHolding(sFevcqwSim, (ICarryable)food);  // EA's put-down asks for the carry state
                    sFevcqwThing = food;
                    break;
                }
            }
        }

        static void FevcqwTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFevcqwSwitch[part];
            switch (sw)
            {
                case "clogavoid":
                {
                    Type use = typeof(Toilet).GetNestedType("UseToilet", kFevcqwAll);
                    InteractionDefinition d = (InteractionDefinition)use.GetField("Singleton", kFevcqwAll | BindingFlags.DeclaredOnly).GetValue(null);
                    InteractionInstanceParameters ip = new InteractionInstanceParameters(new InteractionObjectPair(d, sFevcqwThing), sFevcqwSim, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    GreyedOutTooltipCallback why = null;
                    sFevcqwBug = d.Test(ref ip, ref why) == InteractionTestResult.Pass;
                    sFevcqwWhat = "a clogged toilet and a working one on the lot: he may choose the clogged one " + sFevcqwBug;
                    break;
                }
                case "accidentrecheck":
                {
                    InteractionInstance i = Sim.BladderFailure.Singleton.CreateInstance(sFevcqwSim, sFevcqwSim, new InteractionPriority(InteractionPriorityLevel.High), false, false);  // as the motive makes it at -100
                    sFevcqwSim.Motives.SetValue(CommodityKind.Bladder, 100f);  // he was on the toilet meanwhile
                    sFevcqwBug = i.Test();  // what the queue asks before it starts the accident
                    sFevcqwSim.Motives.SetValue(CommodityKind.Bladder, sFevcqwBladder);
                    sFevcqwWhat = "an accident waits, the Sim comes from the toilet: it still happens " + sFevcqwBug;
                    break;
                }
                case "handsinkpick":
                {
                    Sink k = Toilet.FindClosestSink(sFevcqwSim);
                    sFevcqwBug = k == null || k.Repairable.Broken;
                    sFevcqwWhat = "the nearest sink is broken, another one works: he goes to the broken one " + sFevcqwBug;
                    break;
                }
                case "vegputdown":
                {
                    Stack<InteractionInstance> run = (Stack<InteractionInstance>)FevcqwGet(sFevcqwSim.InteractionQueue, typeof(InteractionQueue), "mRunningInteractions");
                    sFevcqwSim.InteractionQueue.CancelAllInteractions();
                    if (sFevcqwThing.HasBeenDestroyed || sFevcqwThing.Parent != sFevcqwSim) throw new McpException("vegputdown_force: the plate is not in his hand");
                    run.Push(EatHeldFood.Singleton.CreateInstance(sFevcqwThing, sFevcqwSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                    try
                    {
                        TraitFunctions.VegetarianTraitEatingMeatCallback(sFevcqwSim, true, null);  // all that EA does for a Vegetarian who stops early
                        sFevcqwBug = !sFevcqwSim.InteractionQueue.HasInteractionOfType(CarrySystem.PutDownHeldObject.Singleton);
                    }
                    finally { run.Pop(); sFevcqwSim.InteractionQueue.CancelAllInteractions(); }
                    sFevcqwWhat = "a Vegetarian stops eating with the plate in his hand: he keeps it " + sFevcqwBug;
                    break;
                }
            }
        }

        static string FevcqwRead(int part, out bool bug)
        {
            bug = sFevcqwBug;
            return sFevcqwWhat;
        }

        static void FevcqwUndo()
        {
            if (sFevcqwThing != null && !sFevcqwThing.HasBeenDestroyed && !sFevcqwMade.Contains(sFevcqwThing) && sFevcqwThing.Repairable != null && sFevcqwThing.Repairable.Broken) sFevcqwThing.Repairable.ForceRepaired(sFevcqwSim);
            foreach (GameObject g in sFevcqwMade)
                if (g != null && !g.HasBeenDestroyed) { g.UnParent(); g.Destroy(); }
            sFevcqwMade.Clear();
            sFevcqwSim = null; sFevcqwThing = null; sFevcqwBug = false; sFevcqwWhat = null;
            sFevcqwSet = false; sFevcqwBase = null;
        }
    }
}
