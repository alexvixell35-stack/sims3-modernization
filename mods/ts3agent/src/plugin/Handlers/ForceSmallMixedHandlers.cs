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
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.FoodObjects;

namespace Ts3Agent
{
    // Forced repros for docs/11703 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The objects are made for the test. Chances of EA are changed for the test only.
    public static partial class Handlers
    {
        static void RegisterForceSmallMixed()
        {
            Dispatcher.Register("fridgegrill_force", delegate (Args a) { return FsxRun(a, 0); });
            Dispatcher.Register("watchskatersnull_force", delegate (Args a) { return FsxRun(a, 1); });
            Dispatcher.Register("skateexit_force", delegate (Args a) { return FsxRun(a, 2); });
            Dispatcher.Register("hologhost_force", delegate (Args a) { return FsxRun(a, 3); });
            Dispatcher.Register("beeperagain_force", delegate (Args a) { return FsxRun(a, 4); });
            Dispatcher.Register("towerslot_force", delegate (Args a) { return FsxRun(a, 5); });
            Dispatcher.Register("laptopback_force", delegate (Args a) { return FsxRun(a, 6); });
            Dispatcher.Register("vgnomegone_force", delegate (Args a) { return FsxRun(a, 7); });
            Dispatcher.Register("gnomescan_force", delegate (Args a) { return FsxRun(a, 8); });
        }

        static readonly string[] kFsxSwitch = { "fridgegrill", "watchskatersnull", "skateexit", "hologhost", "beeperagain", "towerslot", "laptopback", "vgnomegone", "gnomescan" };
        static readonly int[] kFsxWould = { 104180, 104183, 104186, 104189, 104192, 104195, 104198, 104201, 104204 };
        const BindingFlags kFsxAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsxBase;
        static bool sFsxSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FsxPick(params Sim[] not)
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
        static T FsxObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFsxMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFsxMade = new List<GameObject>();
        delegate void FsxVoidFn();
        static object FsxGet(object o, Type t, string f) { return t.GetField(f, kFsxAll).GetValue(o); }
        static void FsxSet(object o, Type t, string f, object v) { t.GetField(f, kFsxAll).SetValue(o, v); }
        static Delegate FsxFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFsxAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FsxMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFsxAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static Sim sFsxSim, sFsxOther;
        static bool sFsxBug, sFsxDone;
        static string sFsxWhat;

        // Runs what may wait on a task of its own and then notes that it is over.
        delegate void FsxWork();
        static void FsxTask(FsxWork work)
        {
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                try { work(); }
                catch (ResetException) { throw; }
                catch (Exception e) { sFsxWhat = "stopped: " + e.GetType().Name + " " + e.Message; }
                sFsxDone = true;
            }));
        }

        static void FsxWaitEnd(Sim s, InteractionInstance i, int max)
        {
            for (int n = 0; n < max && s != null && !s.HasBeenDestroyed && s.InteractionQueue.HasInteraction(i); n++) Simulator.Sleep(10u);
        }

        // An object with this script class and another object's model: enough for rules that need no model.
        static T FsxCls<T>() where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, typeof(T).FullName, null) as T;
            if (t == null) throw new McpException("no object of class " + typeof(T).Name);
            sFsxMade.Add(t);
            return t;
        }

        static readonly List<object[]> sFsxWas = new List<object[]>();
        static GameObject sFsxThing;
        delegate bool FsxRunFn();

        // A static value of EA's for the length of the test; put back by undo.
        static void FsxHold(Type t, string name, object v)
        {
            FieldInfo f = t.GetField(name, kFsxAll);
            sFsxWas.Add(new object[] { f, f.GetValue(null) });
            f.SetValue(null, v);
        }

        static Type FsxNest(Type t, string n) { return t.GetNestedType(n, kFsxAll); }

        // The thing on the lot of the NPC, next to him.
        static T FsxHere<T>(float dx) where T : GameObject
        {
            T t = FsxCls<T>();
            foreach (Vector3 d in new Vector3[] { new Vector3(dx, 0f, 0f), new Vector3(-dx, 0f, 0f), new Vector3(0f, 0f, dx), new Vector3(0f, 0f, -dx), new Vector3(0f, 0f, 0f) })
            {
                t.SetPosition(sFsxSim.Position + d);
                t.AddToWorld();
                if (t.LotCurrent == sFsxSim.LotCurrent) break;  // the Sim may stand at the edge of the lot
            }
            if (t.LotCurrent != sFsxSim.LotCurrent) throw new McpException(typeof(T).Name + " is not on the lot of the NPC");
            return t;
        }

        static object FsxRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsxSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsxUndo(); sFsxSet = true; FsxSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsxSet; FsxUndo(); return r; }
            if (!sFsxSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 104206) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsxBase = (int[])c.Clone(); FsxTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsxBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsxWould[part];
            int would = c[ws] - sFsxBase[ws], fixd = c[ws + 1] - sFsxBase[ws + 1], err = c[ws + 2] - sFsxBase[ws + 2];
            bool bug;
            string detail = FsxRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsxSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFsxSwitch[part];
            switch (sw)
            {
                case "fridgegrill":
                {
                    sFsxSim = Sim.ActiveActor;  // the repro buys a stove and a grill for the home lot
                    if (sFsxSim == null || sFsxSim.LotHome == null) throw new McpException("no active Sim with a home");
                    if (!Food.LotHasUsableStove(sFsxSim.LotHome) || !Food.LotHasUsableGrill(sFsxSim.LotHome)) throw new McpException("fridgegrill_force: no usable stove or grill on the home lot (the repro's buy_object steps buy them)");
                    break;
                }
                case "watchskatersnull":
                {
                    sFsxSim = FsxPick();
                    sFsxOther = FsxPick(sFsxSim);  // the balloon is for a group talk: a second watcher
                    sFsxThing = FsxCls<SkatingRinkIceSmall>();
                    break;
                }
                case "skateexit":
                {
                    sFsxSim = FsxPick();
                    sFsxThing = FsxHere<SkatingRinkIceSmall>(3f);
                    break;
                }
                case "hologhost":
                {
                    sFsxSim = FsxPick();
                    // The guest is away from home, or "go home" is refused.
                    for (List<Sim> not = new List<Sim>(new Sim[] { sFsxSim }); sFsxOther == null || sFsxOther.LotCurrent == sFsxOther.LotHome; not.Add(sFsxOther)) sFsxOther = FsxPick(not.ToArray());
                    break;
                }
                case "beeperagain":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (sFsxSim == null && s.InWorld && s.Occupation is Medical && !s.Occupation.HasVacationOrLeave) sFsxSim = s;
                    if (sFsxSim == null) throw new McpException("beeperagain_force: no doctor in town");
                    FsxHold(typeof(Medical), "kChanceOfBeeperGoingOffAgain", 1f);
                    break;
                }
                case "towerslot":
                {
                    sFsxSim = FsxPick();
                    sFsxThing = FsxCls<JungleGymLookOutTower>();
                    break;
                }
                case "laptopback":
                {
                    sFsxSim = FsxPick();
                    sFsxThing = FsxHere<ComputerLaptopModern>(1f);
                    break;
                }
                case "vgnomegone":
                {
                    sFsxSim = Sim.ActiveActor;  // EA destroys such a thing in the pocket of an NPC at once
                    if (sFsxSim == null) throw new McpException("no active Sim");
                    sFsxThing = FsxCls<VGnome>();
                    if (!sFsxSim.Inventory.TryToAdd(sFsxThing) || !sFsxSim.Inventory.Contains(sFsxThing)) throw new McpException("the active Sim cannot take the gnome, NPC " + sFsxSim.IsNPC);
                    break;
                }
                case "gnomescan":
                {
                    sFsxSim = FsxPick();
                    for (int n = 0; n < 5; n++) FsxHere<MagicGnome>(1f + n);
                    break;
                }
            }
        }

        static void FsxTrigger(int part, Dictionary<string, object> r)
        {
            sFsxDone = false; sFsxBug = false; sFsxWhat = "the action has not ended";
            string sw = kFsxSwitch[part];
            switch (sw)
            {
                case "fridgegrill":
                {
                    Recipe dish = null;
                    foreach (Recipe q in Recipe.NameToRecipeHash.Values)
                        if (dish == null && q.CookingProcessData != null && q.CookingProcessData.UsesAGrill && q.CookingProcessData.UsesAStove && q.CanMakeGroupServing) dish = q;
                    if (dish == null) throw new McpException("no recipe for stove and grill");
                    List<CookingStep> grill = null;
                    foreach (CookingStepsAndTargetPair p in dish.CookingProcessData.OrderOfStepsList) if (p.PrimaryCookObjectType == typeof(Grill)) grill = p.Steps;
                    int onGrill = 0;
                    for (int n = 0; n < 40; n++)
                    {
                        CookingProcess meal = new CookingProcess(dish, null, null, sFsxSim.LotHome, Recipe.MealDestination.SurfaceOnly, Recipe.MealQuantity.Group, Recipe.MealRepetition.MakeOne, "", new string[0], null, sFsxSim);
                        if (grill != null && meal.RemainingCookingProcess.Count == grill.Count && meal.RemainingCookingProcess[grill.Count - 1] == grill[grill.Count - 1]) onGrill++;
                    }
                    sFsxBug = onGrill == 0;
                    sFsxWhat = "40 group meals of " + dish.Key + " from the fridge on a lot with stove and grill: on the grill " + onGrill;
                    break;
                }
                case "watchskatersnull":
                {
                    Type t = typeof(SkatingRink.WatchSkaters);
                    FsxHold(t, "kChanceToShowSimInThoughtBalloon", 1f);
                    SkatingRink.WatchSkaters i = (SkatingRink.WatchSkaters)FsxMake(t, sFsxThing, sFsxSim);
                    FsxSet(i, t, "mTimeUntilNextReaction", -100000f);
                    InteractionInstance.LoopData d = new InteractionInstance.LoopData();
                    d.mDeltaTime = 60f;
                    FsxHold(typeof(Sim), "kGroupTalkSocialThreshold", 1000f);
                    Vector3 was = sFsxOther.Position;
                    int room = sFsxOther.RoomId;
                    string fault = "none";
                    try
                    {
                        // Both in one group talk and the other one has the word, so EA's step says nothing itself (that would wait) after the balloon.
                        sFsxSim.UnregisterGroupTalk(); sFsxOther.UnregisterGroupTalk();
                        sFsxSim.RegisterGroupTalk();
                        object talk = FsxGet(sFsxSim, typeof(Sim), "mGroupTalk");
                        if (talk == null) throw new McpException("watchskatersnull_force: no group talk for " + sFsxSim.FullName);
                        talk.GetType().GetMethod("AddMember", kFsxAll).Invoke(talk, new object[] { sFsxOther });
                        FsxSet(talk, talk.GetType(), "LastPersonToSpeak", null);
                        sFsxOther.SetPosition(sFsxSim.Position + sFsxSim.ForwardVector);
                        FsxSet(sFsxOther, typeof(GameObject), "mRoomId", sFsxSim.RoomId);  // the engine tells the room only after the tick
                        sFsxSim.GroupTalkCurrentSpeaker = sFsxOther;
                        // Without a group talk EA idles here, which only the Sim's own task may do.
                        if (!sFsxSim.CanGroupTalk) throw new McpException("watchskatersnull_force: no group talk possible, members " + sFsxSim.GroupTalkMembers.Count + ", rooms " + sFsxSim.RoomId + "/" + sFsxOther.RoomId + ", faces the other " + sFsxSim.IsFacingRightDirectionToSeeObject(sFsxOther));
                        i.ManLoopDelegate(null, d);
                    }
                    catch (NullReferenceException e) { fault = e.GetType().Name; }
                    finally { FsxRelease(); sFsxOther.SetPosition(was); FsxSet(sFsxOther, typeof(GameObject), "mRoomId", room); sFsxOther.UnregisterGroupTalk(); sFsxSim.UnregisterGroupTalk(); sFsxSim.ClearExitReasons(); }
                    sFsxBug = fault != "none";
                    sFsxWhat = "somebody watches a rink where nobody skates yet, error " + fault;
                    break;
                }
                case "skateexit":
                {
                    Type t = FsxNest(typeof(SkatingRink), "Skate");
                    InteractionInstance i = FsxMake(t, sFsxThing, sFsxSim);
                    FsxVoidFn leave = (FsxVoidFn)FsxFn(typeof(FsxVoidFn), i, t, "ExitRink");
                    FsxTask(delegate
                    {
                        string fault = "none";
                        try { leave(); }
                        catch (IndexOutOfRangeException e) { fault = e.GetType().Name; }
                        sFsxBug = fault != "none";
                        sFsxWhat = "a skater without an exit leaves the rink, error " + fault;
                    });
                    break;
                }
                case "hologhost":
                {
                    Type t = typeof(Sim.ProjectHologram);
                    InteractionInstance i = FsxMake(t, sFsxOther, sFsxSim);
                    FsxSet(i, t, "mVisitingSimId", sFsxOther.ObjectId);
                    sFsxOther.SetOpacity(0f, 0f);
                    i.Cleanup();  // no spot was found, or the player cancelled the walk
                    bool goes = false;
                    string queue = "";
                    foreach (InteractionInstance q in sFsxOther.InteractionQueue.InteractionList)
                    {
                        goes |= q is GoHome || q is Sim.GoToVirtualHome;  // the second one: he has no house in this town
                        queue += " " + q.GetType().Name;
                    }
                    sFsxOther.SetOpacity(1f, 0f);
                    sFsxBug = !goes;
                    sFsxWhat = "the projection has failed, the unseen guest goes home " + goes + " (queue:" + queue + ")";
                    break;
                }
                case "beeperagain":
                {
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    int was = c[104193];
                    FsxSet(sFsxSim.Occupation, typeof(Occupation), "mIsSpecialWorkTime", true); FsxSet(sFsxSim.Occupation, typeof(Medical), "mPunishForMissingWork", true);
                    float before = sFsxSim.Occupation.HoursUntilWork;
                    ((FsxVoidFn)FsxFn(typeof(FsxVoidFn), sFsxSim.Occupation, typeof(Medical), "EndOfBeeperEventHandler"))();
                    sFsxBug = c[104193] == was;
                    sFsxWhat = "an emergency is over: EA reckons with " + before.ToString("0") + " hours until work, now it is " + sFsxSim.Occupation.HoursUntilWork.ToString("0") + "; the flags were cleared before the next call was drawn " + !sFsxBug;
                    break;
                }
                case "towerslot":
                {
                    Type t = FsxNest(typeof(JungleGym), "HangOutOn");
                    Sim[] places = (Sim[])FsxGet(sFsxThing, typeof(JungleGymLookOutTower), "mSlotOccupied");
                    places[0] = sFsxSim;  // as when the action is broken off up there
                    InteractionInstance i = FsxMake(t, sFsxThing, sFsxSim);
                    FsxRunFn run = (FsxRunFn)FsxFn(typeof(FsxRunFn), i, t, "Run");
                    FsxTask(delegate
                    {
                        try { run(); }
                        finally
                        {
                            i.Cleanup();
                            sFsxBug = places[0] != null;
                            sFsxWhat = "the action on the tower is over, a place is still taken " + sFsxBug;
                        }
                    });
                    break;
                }
                case "laptopback":
                {
                    Type t = typeof(Sim.UseLaptopHere);
                    InteractionInstance i = FsxMake(t, sFsxThing, sFsxSim);
                    FsxSet(i, t, "mLaptop", sFsxThing);
                    i.Cleanup();  // as after a reset
                    bool back = sFsxSim.Inventory.Contains(sFsxThing);
                    if (back) sFsxSim.Inventory.RemoveByForce(sFsxThing);
                    sFsxBug = !back;
                    sFsxWhat = "using the laptop was broken off, the Sim has it back " + back;
                    break;
                }
                case "vgnomegone":
                {
                    Type t = FsxNest(typeof(MagicGnomeBase), "Disassemble");
                    if (sFsxThing.HasBeenDestroyed || !sFsxSim.Inventory.Contains(sFsxThing)) throw new McpException("vgnomegone_force: the gnome is not in the pocket any more, destroyed " + sFsxThing.HasBeenDestroyed);
                    List<GameObject> had = new List<GameObject>(sFsxSim.Inventory.FindAll<GameObject>(false));
                    InteractionInstance i = FsxMake(t, sFsxThing, sFsxSim);
                    bool ran = ((FsxRunFn)FsxFn(typeof(FsxRunFn), i, t, "RunFromInventory"))();
                    int parts = 0;
                    foreach (GameObject o in new List<GameObject>(sFsxSim.Inventory.FindAll<GameObject>(false))) if (!had.Contains(o)) { parts++; sFsxSim.Inventory.RemoveByForce(o); o.Destroy(); }
                    sFsxWhat = "a gnome was taken apart " + ran + " into " + parts + " parts, still in the pocket " + sFsxSim.Inventory.Contains(sFsxThing);
                    break;
                }
                case "gnomescan":
                {
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    int w = c[104204], f = c[104205], ms = System.Environment.TickCount;
                    GameObject gnome = sFsxMade[0];
                    FsxVoidFn like = (FsxVoidFn)FsxFn(typeof(FsxVoidFn), gnome, typeof(MagicGnomeBase), "SetFavoriteObject");
                    for (int n = 0; n < 10; n++) like();
                    ms = System.Environment.TickCount - ms;
                    int looks = c[104204] - w, saved = c[104205] - f;
                    sFsxBug = looks > 10;
                    sFsxWhat = "10 choices of a favourite on a lot with 5 gnomes: objects weighed " + (looks + saved) + ", questions for all gnomes " + looks + ", ms " + ms;
                    break;
                }
            }
        }

        static string FsxRead(int part, out bool bug)
        {
            if (kFsxSwitch[part] == "vgnomegone")  // Destroy() takes effect after the tick of the trigger
            {
                sFsxBug = !sFsxThing.HasBeenDestroyed;
                bug = sFsxBug;
                return sFsxWhat + ", it still exists " + sFsxBug;
            }
            bug = sFsxBug;
            return sFsxWhat;
        }

        static void FsxRelease()  // takes back every FsxHold
        {
            for (int i = sFsxWas.Count - 1; i >= 0; i--) ((FieldInfo)sFsxWas[i][0]).SetValue(null, sFsxWas[i][1]);
            sFsxWas.Clear();
        }

        static void FsxUndo()
        {
            FsxRelease();
            if (sFsxOther != null && !sFsxOther.HasBeenDestroyed) sFsxOther.InteractionQueue.CancelAllInteractions();
            sFsxThing = null;
            if (sFsxSim != null && !sFsxSim.HasBeenDestroyed) sFsxSim.InteractionQueue.CancelAllInteractions();
            foreach (GameObject o in sFsxMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFsxMade.Clear();
            sFsxSim = null; sFsxOther = null; sFsxWhat = null; sFsxBug = false; sFsxDone = false;
            sFsxSet = false; sFsxBase = null;
        }
    }
}
