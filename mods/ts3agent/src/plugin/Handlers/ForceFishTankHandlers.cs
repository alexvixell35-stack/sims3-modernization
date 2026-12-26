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
            Dispatcher.Register("tankstockfish_force", delegate (Args a) { return FftRun(a, 0); });
            Dispatcher.Register("tankdeadhungry_force", delegate (Args a) { return FftRun(a, 1); });
            Dispatcher.Register("tankfeedonce_force", delegate (Args a) { return FftRun(a, 2); });
            Dispatcher.Register("feedallgoeson_force", delegate (Args a) { return FftRun(a, 3); });
            Dispatcher.Register("bowldeadskip_force", delegate (Args a) { return FftRun(a, 4); });
            Dispatcher.Register("tankwatchend_force", delegate (Args a) { return FftRun(a, 5); });
        }

        static readonly string[] kFftSwitch = { "tankstockfish", "tankdeadhungry", "tankfeedonce", "feedallgoeson", "bowldeadskip", "tankwatchend" };
        static readonly int[] kFftWould = { 104000, 104003, 104006, 104009, 104012, 104015 };
        const BindingFlags kFftAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFftBase;
        static bool sFftSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FftPick(params Sim[] not)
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
        static T FftObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFftMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFftMade = new List<GameObject>();
        delegate void FftVoidFn();
        static object FftGet(object o, Type t, string f) { return t.GetField(f, kFftAll).GetValue(o); }
        static void FftSet(object o, Type t, string f, object v) { t.GetField(f, kFftAll).SetValue(o, v); }
        static Delegate FftFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFftAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FftMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFftAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static Sim sFftSim, sFftOther;
        static bool sFftBug, sFftDone;
        static string sFftWhat;

        // Runs what may wait on a task of its own and then notes that it is over.
        delegate void FftWork();
        static void FftTask(FftWork work)
        {
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                try { work(); }
                catch (ResetException) { throw; }
                catch (Exception e) { sFftWhat = "stopped: " + e.GetType().Name + " " + e.Message; }
                sFftDone = true;
            }));
        }

        static void FftWaitEnd(Sim s, InteractionInstance i, int max)
        {
            for (int n = 0; n < max && s != null && !s.HasBeenDestroyed && s.InteractionQueue.HasInteraction(i); n++) Simulator.Sleep(10u);
        }

        // An object with this script class and another object's model: enough for rules that need no model.
        static T FftCls<T>() where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, typeof(T).FullName, null) as T;
            if (t == null) throw new McpException("no object of class " + typeof(T).Name);
            sFftMade.Add(t);
            return t;
        }

        static FishTankModern sFftTank;
        static FishBowl[] sFftBowls;
        static List<Fish> sFftFish = new List<Fish>();
        delegate void FftEventFn(StateMachineClient sender, IEvent evt);
        delegate bool FftFeedFn(Sim a, FishTank target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        delegate FishBowlBase FftNextFn();

        static Fish FftNewFish()
        {
            Fish f = Fish.MakeFish(FishType.Goldfish, false);
            sFftFish.Add(f);
            return f;
        }

        static void FftFill(int n)
        {
            sFftTank = FftCls<FishTankModern>();
            for (int i = 0; i < n; i++) if (!sFftTank.Inventory.TryToAdd(FftNewFish())) throw new McpException("the test tank takes no fish");
        }

        static void FftMark(int index, bool dead, bool hungry)
        {
            Type t = typeof(FishTank).GetNestedType("FishTankItem", kFftAll);
            object it = ((System.Collections.IList)FftGet(sFftTank, typeof(FishTank), "mItems"))[index];
            FftSet(it, t, "mIsDead", dead); FftSet(it, t, "mIsHungry", hungry);
        }

        // Bowls on the floor of the NPC's lot, 1 m, 2 m .. from him; nobody walks to a bowl that stands on no table.
        static void FftBowls(int n)
        {
            sFftBowls = new FishBowl[n];
            for (int i = 0; i < n; i++)
            {
                FishBowl b = sFftBowls[i] = FftCls<FishBowl>();
                b.SetPosition(sFftSim.Position + new Vector3(1f + i, 0f, 0f));
                b.AddToWorld();
                FftSet(b, typeof(FishBowlBase), "mFishInBowl", FftNewFish());
                FftSet(b, typeof(FishBowlBase), "mHasBeenFedToday", false);
                if (b.LotCurrent != sFftSim.LotCurrent) throw new McpException("a test bowl is not on the lot of the NPC");
            }
        }

        static object FftRun(Args a, int part)
        {
            RequireLive();
            string sw = kFftSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FftUndo(); sFftSet = true; FftSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFftSet; FftUndo(); return r; }
            if (!sFftSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 104017) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFftBase = (int[])c.Clone(); FftTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFftBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFftWould[part];
            int would = c[ws] - sFftBase[ws], fixd = c[ws + 1] - sFftBase[ws + 1], err = c[ws + 2] - sFftBase[ws + 2];
            bool bug;
            string detail = FftRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FftSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFftSwitch[part];
            switch (sw)
            {
                case "tankstockfish":
                {
                    sFftSim = Sim.ActiveActor;  // EA deletes a fish that goes into the pocket of a Sim who is not in the active household
                    if (sFftSim == null) throw new McpException("no active Sim");
                    FftFill(5);
                    break;
                }
                case "tankdeadhungry":
                {
                    FftFill(3);
                    break;
                }
                case "tankfeedonce":
                {
                    sFftSim = FftPick();
                    FftFill(2);
                    break;
                }
                case "feedallgoeson":
                {
                    // The bowls go into the middle of a double bed: a bowl on the open floor can be reached and is fed.
                    BedDouble bed = null;
                    for (List<Sim> not = new List<Sim>(); bed == null; not.Add(sFftSim))
                    {
                        sFftSim = FftPick(not.ToArray());
                        foreach (BedDouble b in sFftSim.LotCurrent.GetObjects<BedDouble>()) bed = b;
                    }
                    FftBowls(2);
                    for (int k = 0; k < 2; k++) sFftBowls[k].SetPosition(bed.Position + new Vector3(0.1f * k, 0f, 0f));
                    break;
                }
                case "bowldeadskip":
                {
                    sFftSim = FftPick();
                    FftBowls(3);
                    break;
                }
                case "tankwatchend":
                {
                    sFftSim = FftPick();
                    FftFill(1);
                    break;
                }
            }
        }

        static void FftTrigger(int part, Dictionary<string, object> r)
        {
            sFftDone = false; sFftBug = false; sFftWhat = "the action has not ended";
            string sw = kFftSwitch[part];
            switch (sw)
            {
                case "tankstockfish":
                {
                    Fish a = FftNewFish(), b = FftNewFish();
                    sFftSim.Inventory.TryToAdd(a); sFftSim.Inventory.TryToAdd(b);
                    Type t = typeof(FishTank).GetNestedType("Stock", kFftAll);
                    InteractionInstance i = FftMake(t, sFftTank, sFftSim);
                    i.SelectedObjects = new List<object>(new object[] { a, b });
                    ((FftEventFn)FftFn(typeof(FftEventFn), i, t, "OnAddedFish"))(null, null);
                    bool one = a.InInventory, two = b.InInventory;
                    sFftBug = !one || !two;
                    sFftWhat = "a tank with one free place and two own fish: in the tank or with the Sim " + one + " and " + two;
                    break;
                }
                case "tankdeadhungry":
                {
                    FftMark(0, true, true); FftMark(1, false, false); FftMark(2, false, false);
                    bool hungry = sFftTank.HasHungryFish();
                    sFftBug = hungry;
                    sFftWhat = "a tank with one dead fish and two fed ones asks for food " + hungry;
                    break;
                }
                case "tankfeedonce":
                {
                    FftMark(0, false, false); FftMark(1, false, false);
                    Type f = typeof(FishTank).GetNestedType("Feed", kFftAll), d = f.GetNestedType("DefinitionBase", kFftAll);
                    FftFeedFn test = (FftFeedFn)Delegate.CreateDelegate(typeof(FftFeedFn), f.GetField("AutonomousSingleton", kFftAll).GetValue(null), d.GetMethod("Test", kFftAll | BindingFlags.DeclaredOnly));  // bind-ok: EA's concrete method
                    GreyedOutTooltipCallback tip = null;
                    bool own = test(sFftSim, sFftTank, true, ref tip), order = test(sFftSim, sFftTank, false, ref tip);
                    sFftBug = own;
                    sFftWhat = "a stranger wants to feed a tank that is fed " + own + ", an order is possible " + order;
                    break;
                }
                case "feedallgoeson":
                {
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    int was = c[104010];
                    InteractionInstance i = FftMake(typeof(Fish.FeedAllFishOnLot), sFftBowls[0], sFftSim);
                    if (!sFftSim.InteractionQueue.Add(i)) throw new McpException("feedallgoeson_force: the order was refused");
                    FftTask(delegate
                    {
                        FftWaitEnd(sFftSim, i, 3000);
                        sFftBug = c[104010] - was < 2;
                        sFftWhat = "two bowls that nobody can reach: passed over " + (c[104010] - was);
                    });
                    break;
                }
                case "bowldeadskip":
                {
                    FftSet(sFftBowls[1], typeof(FishBowlBase), "mFishDead", true);
                    FftSet(sFftBowls[0], typeof(FishBowlBase), "mHasBeenFedToday", true);
                    FishBowlBase next = ((FftNextFn)FftFn(typeof(FftNextFn), sFftBowls[0], typeof(FishBowlBase), "GetNextClosestUnfedFishBowl"))();
                    sFftBug = next == sFftBowls[1];
                    sFftWhat = "after the first bowl comes the one with the dead fish " + sFftBug + ", the living one " + (next == sFftBowls[2]);
                    break;
                }
                case "tankwatchend":
                {
                    InteractionInstance i = FftMake(typeof(FishTank).GetNestedType("Watch", kFftAll), sFftTank, sFftSim);
                    i.StandardEntry();
                    i.Cleanup();  // as after a reset
                    sFftBug = sFftTank.IsActorUsingMe(sFftSim);
                    if (sFftBug) sFftTank.RemoveFromUseList(sFftSim);
                    sFftWhat = "after a watch that was broken off the tank counts as used " + sFftBug;
                    break;
                }
            }
        }

        static string FftRead(int part, out bool bug)
        {
            bug = sFftBug;
            return sFftWhat;
        }

        static void FftUndo()
        {
            foreach (Fish f in sFftFish)
            {
                if (f == null || f.HasBeenDestroyed) continue;
                if (sFftSim != null && !sFftSim.HasBeenDestroyed && sFftSim.Inventory.Contains(f)) sFftSim.Inventory.RemoveByForce(f);
                if (sFftTank != null && !sFftTank.HasBeenDestroyed && sFftTank.Inventory.Contains(f)) sFftTank.Inventory.RemoveByForce(f);
                f.Destroy();
            }
            sFftFish.Clear(); sFftBowls = null; sFftTank = null;
            if (sFftSim != null && !sFftSim.HasBeenDestroyed) sFftSim.InteractionQueue.CancelAllInteractions();
            foreach (GameObject o in sFftMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFftMade.Clear();
            sFftSim = null; sFftOther = null; sFftWhat = null; sFftBug = false; sFftDone = false;
            sFftSet = false; sFftBase = null;
        }
    }
}
