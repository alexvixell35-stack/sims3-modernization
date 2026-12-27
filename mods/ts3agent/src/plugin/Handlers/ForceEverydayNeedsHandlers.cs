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
            Dispatcher.Register("clogavoid_force", delegate (Args a) { return FevRun(a, 0); });
            Dispatcher.Register("accidentrecheck_force", delegate (Args a) { return FevRun(a, 1); });
            Dispatcher.Register("handsinkpick_force", delegate (Args a) { return FevRun(a, 2); });
            Dispatcher.Register("vegputdown_force", delegate (Args a) { return FevRun(a, 3); });
        }

        static readonly string[] kFevSwitch = { "clogavoid", "accidentrecheck", "handsinkpick", "vegputdown" };
        static readonly int[] kFevWould = { 86040, 86043, 86046, 86049 };
        const BindingFlags kFevAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFevBase;
        static bool sFevSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FevPick(params Sim[] not)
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
        static T FevObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFevMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFevMade = new List<GameObject>();
        delegate void FevVoidFn();
        static object FevGet(object o, Type t, string f) { return t.GetField(f, kFevAll).GetValue(o); }
        static void FevSet(object o, Type t, string f, object v) { t.GetField(f, kFevAll).SetValue(o, v); }
        static Delegate FevFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFevAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FevMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFevAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sFevSim;
        static GameObject sFevThing;
        static bool sFevBug;
        static float sFevBladder;
        static string sFevWhat;

        // an NPC on a lot with two objects of this kind that he may go to
        static void FevAt<T>() where T : GameObject
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.IsSleeping || s.Parent != null || !s.SimDescription.TeenOrAbove || s.LotCurrent == null || s.LotCurrent.IsWorldLot
                    || s.BuffManager.HasElement(BuffNames.ReallyHasToPee)) continue;
                sFevSim = s;
                T one = FevNear<T>(null);
                if (one != null && FevNear<T>(one) != null) return;
            }
            sFevSim = null;
            throw new McpException("no NPC on a lot with two working objects of class " + typeof(T).Name);
        }

        static T FevNear<T>(GameObject not) where T : GameObject
        {
            foreach (T o in sFevSim.LotCurrent.GetObjects<T>())
                if (o != not && !o.HasBeenDestroyed && o.InWorld && !o.InUse && o.Repairable != null && !o.Repairable.Broken && sFevSim.IsAllowedInRoom(o.RoomId)) return o;
            return null;
        }

        static object FevRun(Args a, int part)
        {
            RequireLive();
            string sw = kFevSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FevUndo(); sFevSet = true; FevSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFevSet; FevUndo(); return r; }
            if (!sFevSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 86051) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFevBase = (int[])c.Clone(); FevTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFevBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFevWould[part];
            int would = c[ws] - sFevBase[ws], fixd = c[ws + 1] - sFevBase[ws + 1], err = c[ws + 2] - sFevBase[ws + 2];
            bool bug;
            string detail = FevRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FevSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFevSwitch[part];
            switch (sw)
            {
                case "clogavoid":
                {
                    FevAt<Toilet>();
                    sFevThing = FevNear<Toilet>(null);
                    if (FevNear<Toilet>(sFevThing) == null) throw new McpException("clogavoid_force: no second working toilet");
                    sFevThing.Repairable.BreakObject();
                    break;
                }
                case "accidentrecheck":
                {
                    sFevSim = FevPick();
                    sFevBladder = sFevSim.Motives.GetValue(CommodityKind.Bladder);
                    break;
                }
                case "handsinkpick":
                {
                    FevAt<Sink>();
                    sFevThing = Toilet.FindClosestSink(sFevSim);
                    if (sFevThing == null || FevNear<Sink>(sFevThing) == null) throw new McpException("handsinkpick_force: no second working sink");
                    sFevThing.Repairable.BreakObject();
                    break;
                }
                case "vegputdown":
                {
                    sFevSim = FevPick();
                    GameObject food = null;  // not by way of his pocket: EA deletes food there for an NPC
                    foreach (Sims3.Gameplay.Objects.FoodObjects.Recipe d in Sims3.Gameplay.Objects.FoodObjects.Recipe.Recipes)
                        if (d.CanMakeSingleServing && !d.IsSnack && !d.IsPetFood) { food = d.CreateFinishedFood(Sims3.Gameplay.Objects.FoodObjects.Recipe.MealQuantity.Single, Sims3.Gameplay.Objects.Quality.Neutral) as GameObject; if (food != null) break; }
                    if (food == null) throw new McpException("vegputdown_force: EA made no meal");
                    sFevMade.Add(food);
                    food.ParentToSlot(sFevSim, Sim.ContainmentSlots.RightHand);
                    CarrySystem.EnterWhileHolding(sFevSim, (ICarryable)food);  // EA's put-down asks for the carry state
                    sFevThing = food;
                    break;
                }
            }
        }

        static void FevTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFevSwitch[part];
            switch (sw)
            {
                case "clogavoid":
                {
                    Type use = typeof(Toilet).GetNestedType("UseToilet", kFevAll);
                    InteractionDefinition d = (InteractionDefinition)use.GetField("Singleton", kFevAll | BindingFlags.DeclaredOnly).GetValue(null);
                    InteractionInstanceParameters ip = new InteractionInstanceParameters(new InteractionObjectPair(d, sFevThing), sFevSim, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    GreyedOutTooltipCallback why = null;
                    sFevBug = d.Test(ref ip, ref why) == InteractionTestResult.Pass;
                    sFevWhat = "a clogged toilet and a working one on the lot: he may choose the clogged one " + sFevBug;
                    break;
                }
                case "accidentrecheck":
                {
                    InteractionInstance i = Sim.BladderFailure.Singleton.CreateInstance(sFevSim, sFevSim, new InteractionPriority(InteractionPriorityLevel.High), false, false);  // as the motive makes it at -100
                    sFevSim.Motives.SetValue(CommodityKind.Bladder, 100f);  // he was on the toilet meanwhile
                    sFevBug = i.Test();  // what the queue asks before it starts the accident
                    sFevSim.Motives.SetValue(CommodityKind.Bladder, sFevBladder);
                    sFevWhat = "an accident waits, the Sim comes from the toilet: it still happens " + sFevBug;
                    break;
                }
                case "handsinkpick":
                {
                    Sink k = Toilet.FindClosestSink(sFevSim);
                    sFevBug = k == null || k.Repairable.Broken;
                    sFevWhat = "the nearest sink is broken, another one works: he goes to the broken one " + sFevBug;
                    break;
                }
                case "vegputdown":
                {
                    Stack<InteractionInstance> run = (Stack<InteractionInstance>)FevGet(sFevSim.InteractionQueue, typeof(InteractionQueue), "mRunningInteractions");
                    sFevSim.InteractionQueue.CancelAllInteractions();
                    if (sFevThing.HasBeenDestroyed || sFevThing.Parent != sFevSim) throw new McpException("vegputdown_force: the plate is not in his hand");
                    run.Push(EatHeldFood.Singleton.CreateInstance(sFevThing, sFevSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                    try
                    {
                        TraitFunctions.VegetarianTraitEatingMeatCallback(sFevSim, true, null);  // all that EA does for a Vegetarian who stops early
                        sFevBug = !sFevSim.InteractionQueue.HasInteractionOfType(CarrySystem.PutDownHeldObject.Singleton);
                    }
                    finally { run.Pop(); sFevSim.InteractionQueue.CancelAllInteractions(); }
                    sFevWhat = "a Vegetarian stops eating with the plate in his hand: he keeps it " + sFevBug;
                    break;
                }
            }
        }

        static string FevRead(int part, out bool bug)
        {
            bug = sFevBug;
            return sFevWhat;
        }

        static void FevUndo()
        {
            if (sFevThing != null && !sFevThing.HasBeenDestroyed && !sFevMade.Contains(sFevThing) && sFevThing.Repairable != null && sFevThing.Repairable.Broken) sFevThing.Repairable.ForceRepaired(sFevSim);
            foreach (GameObject g in sFevMade)
                if (g != null && !g.HasBeenDestroyed) { g.UnParent(); g.Destroy(); }
            sFevMade.Clear();
            sFevSim = null; sFevThing = null; sFevBug = false; sFevWhat = null;
            sFevSet = false; sFevBase = null;
        }
    }
}
