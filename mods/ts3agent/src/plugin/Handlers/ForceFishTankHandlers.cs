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
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Fishing;

namespace Ts3Agent
{
    // Forced repros for docs/11700 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The tank, the bowls and the fish are made for the test.
    public static partial class Handlers
    {
        static void RegisterForceFishTank()
        {
            Dispatcher.Register("tankstockfish_force", delegate (Args a) { return FshkRun(a, 0); });
            Dispatcher.Register("tankdeadhungry_force", delegate (Args a) { return FshkRun(a, 1); });
            Dispatcher.Register("tankfeedonce_force", delegate (Args a) { return FshkRun(a, 2); });
            Dispatcher.Register("feedallgoeson_force", delegate (Args a) { return FshkRun(a, 3); });
            Dispatcher.Register("bowldeadskip_force", delegate (Args a) { return FshkRun(a, 4); });
            Dispatcher.Register("tankwatchend_force", delegate (Args a) { return FshkRun(a, 5); });
        }

        static readonly string[] kFshkSwitch = { "tankstockfish", "tankdeadhungry", "tankfeedonce", "feedallgoeson", "bowldeadskip", "tankwatchend" };
        static readonly int[] kFshkWould = { 104000, 104003, 104006, 104009, 104012, 104015 };
        const BindingFlags kFshkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFshkBase;
        static bool sFshkSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FshkPick(params Sim[] not)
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
        static T FshkObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFshkMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFshkMade = new List<GameObject>();
        delegate void FshkVoidFn();
        static object FshkGet(object o, Type t, string f) { return t.GetField(f, kFshkAll).GetValue(o); }
        static void FshkSet(object o, Type t, string f, object v) { t.GetField(f, kFshkAll).SetValue(o, v); }
        static Delegate FshkFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFshkAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FshkMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFshkAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static Sim sFshkSim, sFshkOther;
        static bool sFshkBug, sFshkDone;
        static string sFshkWhat;

        // Runs what may wait on a task of its own and then notes that it is over.
        delegate void FshkWork();
        static void FshkTask(FshkWork work)
        {
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                try { work(); }
                catch (ResetException) { throw; }
                catch (Exception e) { sFshkWhat = "stopped: " + e.GetType().Name + " " + e.Message; }
                sFshkDone = true;
            }));
        }

        static void FshkWaitEnd(Sim s, InteractionInstance i, int max)
        {
            for (int n = 0; n < max && s != null && !s.HasBeenDestroyed && s.InteractionQueue.HasInteraction(i); n++) Simulator.Sleep(10u);
        }

        // An object with this script class and another object's model: enough for rules that need no model.
        static T FshkCls<T>() where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, typeof(T).FullName, null) as T;
            if (t == null) throw new McpException("no object of class " + typeof(T).Name);
            sFshkMade.Add(t);
            return t;
        }

        static FishTankModern sFshkTank;
        static FishBowl[] sFshkBowls;
        static List<Fish> sFshkFish = new List<Fish>();
        delegate void FshkEventFn(StateMachineClient sender, IEvent evt);
        delegate bool FshkFeedFn(Sim a, FishTank target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        delegate FishBowlBase FshkNextFn();

        static Fish FshkNewFish()
        {
            Fish f = Fish.MakeFish(FishType.Goldfish, false);
            sFshkFish.Add(f);
            return f;
        }

        static void FshkFill(int n)
        {
            sFshkTank = FshkCls<FishTankModern>();
            for (int i = 0; i < n; i++) if (!sFshkTank.Inventory.TryToAdd(FshkNewFish())) throw new McpException("the test tank takes no fish");
        }

        static void FshkMark(int index, bool dead, bool hungry)
        {
            Type t = typeof(FishTank).GetNestedType("FishTankItem", kFshkAll);
            object it = ((System.Collections.IList)FshkGet(sFshkTank, typeof(FishTank), "mItems"))[index];
            FshkSet(it, t, "mIsDead", dead); FshkSet(it, t, "mIsHungry", hungry);
        }

        // Bowls on the floor of the NPC's lot, 1 m, 2 m .. from him; nobody walks to a bowl that stands on no table.
        static void FshkBowls(int n)
        {
            sFshkBowls = new FishBowl[n];
            for (int i = 0; i < n; i++)
            {
                FishBowl b = sFshkBowls[i] = FshkCls<FishBowl>();
                b.SetPosition(sFshkSim.Position + new Vector3(1f + i, 0f, 0f));
                b.AddToWorld();
                FshkSet(b, typeof(FishBowlBase), "mFishInBowl", FshkNewFish());
                FshkSet(b, typeof(FishBowlBase), "mHasBeenFedToday", false);
                if (b.LotCurrent != sFshkSim.LotCurrent) throw new McpException("a test bowl is not on the lot of the NPC");
            }
        }

        static object FshkRun(Args a, int part)
        {
            RequireLive();
            string sw = kFshkSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FshkUndo(); sFshkSet = true; FshkSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFshkSet; FshkUndo(); return r; }
            if (!sFshkSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 104017) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFshkBase = (int[])c.Clone(); FshkTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFshkBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFshkWould[part];
            int would = c[ws] - sFshkBase[ws], fixd = c[ws + 1] - sFshkBase[ws + 1], err = c[ws + 2] - sFshkBase[ws + 2];
            bool bug;
            string detail = FshkRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FshkSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFshkSwitch[part];
            switch (sw)
            {
                case "tankstockfish":
                {
                    sFshkSim = Sim.ActiveActor;  // EA deletes a fish that goes into the pocket of a Sim who is not in the active household
                    if (sFshkSim == null) throw new McpException("no active Sim");
                    FshkFill(5);
                    break;
                }
                case "tankdeadhungry":
                {
                    FshkFill(3);
                    break;
                }
                case "tankfeedonce":
                {
                    sFshkSim = FshkPick();
                    FshkFill(2);
                    break;
                }
                case "feedallgoeson":
                {
                    // The bowls go into the middle of a double bed: a bowl on the open floor can be reached and is fed.
                    BedDouble bed = null;
                    for (List<Sim> not = new List<Sim>(); bed == null; not.Add(sFshkSim))
                    {
                        sFshkSim = FshkPick(not.ToArray());
                        foreach (BedDouble b in sFshkSim.LotCurrent.GetObjects<BedDouble>()) bed = b;
                    }
                    FshkBowls(2);
                    for (int k = 0; k < 2; k++) sFshkBowls[k].SetPosition(bed.Position + new Vector3(0.1f * k, 0f, 0f));
                    break;
                }
                case "bowldeadskip":
                {
                    sFshkSim = FshkPick();
                    FshkBowls(3);
                    break;
                }
                case "tankwatchend":
                {
                    sFshkSim = FshkPick();
                    FshkFill(1);
                    break;
                }
            }
        }

        static void FshkTrigger(int part, Dictionary<string, object> r)
        {
            sFshkDone = false; sFshkBug = false; sFshkWhat = "the action has not ended";
            string sw = kFshkSwitch[part];
            switch (sw)
            {
                case "tankstockfish":
                {
                    Fish a = FshkNewFish(), b = FshkNewFish();
                    sFshkSim.Inventory.TryToAdd(a); sFshkSim.Inventory.TryToAdd(b);
                    Type t = typeof(FishTank).GetNestedType("Stock", kFshkAll);
                    InteractionInstance i = FshkMake(t, sFshkTank, sFshkSim);
                    i.SelectedObjects = new List<object>(new object[] { a, b });
                    ((FshkEventFn)FshkFn(typeof(FshkEventFn), i, t, "OnAddedFish"))(null, null);
                    bool one = a.InInventory, two = b.InInventory;
                    sFshkBug = !one || !two;
                    sFshkWhat = "a tank with one free place and two own fish: in the tank or with the Sim " + one + " and " + two;
                    break;
                }
                case "tankdeadhungry":
                {
                    FshkMark(0, true, true); FshkMark(1, false, false); FshkMark(2, false, false);
                    bool hungry = sFshkTank.HasHungryFish();
                    sFshkBug = hungry;
                    sFshkWhat = "a tank with one dead fish and two fed ones asks for food " + hungry;
                    break;
                }
                case "tankfeedonce":
                {
                    FshkMark(0, false, false); FshkMark(1, false, false);
                    Type f = typeof(FishTank).GetNestedType("Feed", kFshkAll), d = f.GetNestedType("DefinitionBase", kFshkAll);
                    FshkFeedFn test = (FshkFeedFn)Delegate.CreateDelegate(typeof(FshkFeedFn), f.GetField("AutonomousSingleton", kFshkAll).GetValue(null), d.GetMethod("Test", kFshkAll | BindingFlags.DeclaredOnly));  // bind-ok: EA's concrete method
                    GreyedOutTooltipCallback tip = null;
                    bool own = test(sFshkSim, sFshkTank, true, ref tip), order = test(sFshkSim, sFshkTank, false, ref tip);
                    sFshkBug = own;
                    sFshkWhat = "a stranger wants to feed a tank that is fed " + own + ", an order is possible " + order;
                    break;
                }
                case "feedallgoeson":
                {
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    int was = c[104010];
                    InteractionInstance i = FshkMake(typeof(Fish.FeedAllFishOnLot), sFshkBowls[0], sFshkSim);
                    if (!sFshkSim.InteractionQueue.Add(i)) throw new McpException("feedallgoeson_force: the order was refused");
                    FshkTask(delegate
                    {
                        FshkWaitEnd(sFshkSim, i, 3000);
                        sFshkBug = c[104010] - was < 2;
                        sFshkWhat = "two bowls that nobody can reach: passed over " + (c[104010] - was);
                    });
                    break;
                }
                case "bowldeadskip":
                {
                    FshkSet(sFshkBowls[1], typeof(FishBowlBase), "mFishDead", true);
                    FshkSet(sFshkBowls[0], typeof(FishBowlBase), "mHasBeenFedToday", true);
                    FishBowlBase next = ((FshkNextFn)FshkFn(typeof(FshkNextFn), sFshkBowls[0], typeof(FishBowlBase), "GetNextClosestUnfedFishBowl"))();
                    sFshkBug = next == sFshkBowls[1];
                    sFshkWhat = "after the first bowl comes the one with the dead fish " + sFshkBug + ", the living one " + (next == sFshkBowls[2]);
                    break;
                }
                case "tankwatchend":
                {
                    InteractionInstance i = FshkMake(typeof(FishTank).GetNestedType("Watch", kFshkAll), sFshkTank, sFshkSim);
                    i.StandardEntry();
                    i.Cleanup();  // as after a reset
                    sFshkBug = sFshkTank.IsActorUsingMe(sFshkSim);
                    if (sFshkBug) sFshkTank.RemoveFromUseList(sFshkSim);
                    sFshkWhat = "after a watch that was broken off the tank counts as used " + sFshkBug;
                    break;
                }
            }
        }

        static string FshkRead(int part, out bool bug)
        {
            bug = sFshkBug;
            return sFshkWhat;
        }

        static void FshkUndo()
        {
            foreach (Fish f in sFshkFish)
            {
                if (f == null || f.HasBeenDestroyed) continue;
                if (sFshkSim != null && !sFshkSim.HasBeenDestroyed && sFshkSim.Inventory.Contains(f)) sFshkSim.Inventory.RemoveByForce(f);
                if (sFshkTank != null && !sFshkTank.HasBeenDestroyed && sFshkTank.Inventory.Contains(f)) sFshkTank.Inventory.RemoveByForce(f);
                f.Destroy();
            }
            sFshkFish.Clear(); sFshkBowls = null; sFshkTank = null;
            if (sFshkSim != null && !sFshkSim.HasBeenDestroyed) sFshkSim.InteractionQueue.CancelAllInteractions();
            foreach (GameObject o in sFshkMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFshkMade.Clear();
            sFshkSim = null; sFshkOther = null; sFshkWhat = null; sFshkBug = false; sFshkDone = false;
            sFshkSet = false; sFshkBase = null;
        }
    }
}
