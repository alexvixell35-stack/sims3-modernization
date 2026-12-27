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
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Environment;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/11303 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Postures and running actions are set only for the moment of a call; undo puts lamps, owners and Sims back.
    public static partial class Handlers
    {
        static void RegisterForceStoryAndSleep()
        {
            Dispatcher.Register("cribstorytest_force", delegate (Args a) { return FsyRun(a, 0); });
            Dispatcher.Register("ghoststorylights_force", delegate (Args a) { return FsyRun(a, 1); });
            Dispatcher.Register("bagowner_force", delegate (Args a) { return FsyRun(a, 2); });
            Dispatcher.Register("seesawcallover_force", delegate (Args a) { return FsyRun(a, 3); });
        }

        static readonly string[] kFsySwitch = { "cribstorytest", "ghoststorylights", "bagowner", "seesawcallover" };
        static readonly int[] kFsyWould = { 100050, 100053, 100056, 100059 };
        const BindingFlags kFsyAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsyBase;
        static bool sFsySet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FsyPick(params Sim[] not)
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
        static T FsyObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFsyMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFsyMade = new List<GameObject>();
        delegate void FsyVoidFn();
        static object FsyGet(object o, Type t, string f) { return t.GetField(f, kFsyAll).GetValue(o); }
        static void FsySet(object o, Type t, string f, object v) { t.GetField(f, kFsyAll).SetValue(o, v); }
        static Delegate FsyFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFsyAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FsyMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFsyAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static readonly Sim[] sFsySims = new Sim[3];
        static SimDescription sFsyKid;
        static Crib sFsyCrib;
        static Seesaw sFsySaw;
        static LightGameObject sFsyLamp;
        static bool sFsyLampOn, sFsyLampManual;
        static Vector3 sFsyWas;
        static GameObject sFsyBag;
        static object sFsyBags;
        static bool sFsyBagsSet, sFsyBug;
        static string sFsyWhat;
        delegate bool FsyRunFn();
        delegate void FsyLampsFn(PairedListDictionary<ObjectGuid, Pair<bool, bool>> was);

        // The newest object of this class on the home lot (the repro buys one).
        static T FsyBought<T>() where T : GameObject
        {
            T r = null;
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>(Household.ActiveHousehold.LotHome)) if (t.InWorld && !t.InUse) r = t;
            if (r == null) throw new McpException("no free " + typeof(T).Name + " on the home lot (the repro's buy_object step buys one)");
            return r;
        }

        // For the moment of one call the Sim counts as being in this posture. Returns the one to put back.
        static object FsyPose(Sim s, object posture)
        {
            object was = FsyGet(s, typeof(Sim), "mPosture");
            FsySet(s, typeof(Sim), "mPosture", posture);
            return was;
        }

        static object FsyRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsySwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsyUndo(); sFsySet = true; FsySetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsySet; FsyUndo(); return r; }
            if (!sFsySet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 100061) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsyBase = (int[])c.Clone(); FsyTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsyBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsyWould[part];
            int would = c[ws] - sFsyBase[ws], fixd = c[ws + 1] - sFsyBase[ws + 1], err = c[ws + 2] - sFsyBase[ws + 2];
            bool bug;
            string detail = FsyRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsySetup(int part, Dictionary<string, object> r)
        {
            string sw = kFsySwitch[part];
            switch (sw)
            {
                case "cribstorytest":
                {
                    sFsyCrib = FsyBought<Crib>();
                    sFsySims[0] = FsyPick();
                    sFsyKid = Genetics.MakeSim(CASAgeGenderFlags.Toddler);
                    sFsyKid.FirstName = "Tired"; sFsyKid.LastName = "Test";
                    Household.ActiveHousehold.Add(sFsyKid);  // only somebody who lives here sleeps by himself on this lot
                    break;
                }
                case "ghoststorylights":
                {
                    foreach (LightGameObject g in Sims3.Gameplay.Queries.GetObjects<LightGameObject>()) if (sFsyLamp == null && g.InWorld && g.RoomId > 0 && g.LotCurrent != null && !g.LotCurrent.IsWorldLot) sFsyLamp = g;
                    if (sFsyLamp == null) throw new McpException("no lamp in a room");
                    sFsyLampOn = sFsyLamp.IsLightOn(); sFsyLampManual = sFsyLamp.UserControlled;
                    sFsySims[0] = FsyPick();
                    sFsyWas = sFsySims[0].Position;
                    sFsySims[0].SetPosition(sFsyLamp.Position);
                    break;
                }
                case "bagowner":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (sFsySims[0] == null && s.IsHuman && !s.IsSelectable && s.Household != null && MiniSimDescription.Find(s.SimDescription.SimDescriptionId) == null) sFsySims[0] = s;
                    if (sFsySims[0] == null) throw new McpException("no NPC without a travel record");
                    sFsyBag = GlobalFunctions.CreateObjectOutOfWorld("SleepingBagClassicRoll", ProductVersion.EP4) as GameObject;
                    if (!(sFsyBag is ISleepingBag)) throw new McpException("no sleeping bag (Generations is not installed)");
                    sFsyMade.Add(sFsyBag);
                    sFsyBags = FsyGet(null, typeof(SleepingBagUtil), "sSleepingBagOwnershipMap");
                    sFsyBagsSet = true;
                    FsySet(null, typeof(SleepingBagUtil), "sSleepingBagOwnershipMap", null);
                    SleepingBagUtil.UpdateOwnership(sFsySims[0].SimDescription.SimDescriptionId, sFsyBag.ObjectId);
                    break;
                }
                case "seesawcallover":
                {
                    sFsySaw = FsyBought<Seesaw>();
                    sFsySims[0] = FsyPick();
                    sFsySims[1] = FsyPick(sFsySims[0]);
                    break;
                }
            }
        }

        static void FsyTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFsySwitch[part];
            switch (sw)
            {
                case "cribstorytest":
                {
                    Sim kid = sFsySims[1] = sFsyKid.Instantiate(sFsyCrib.Position);
                    if (kid == null) throw new McpException("cribstorytest_force: no toddler");
                    FsySet(kid, typeof(GameObject), "mLotCurrent", sFsyCrib.LotCurrent);  // the game notes the lot at the next tick only
                    FsySet(kid, typeof(GameObject), "mOwnerLot", sFsyCrib.LotCurrent);
                    kid.BuffManager.RemoveAllElements();
                    kid.BuffManager.AddElement(BuffNames.Tired, Origin.None);
                    kid.Motives.SetValue(CommodityKind.Energy, -60f);  // his own choice to sleep asks for the need too
                    if (!kid.BuffManager.HasElement(BuffNames.Tired)) throw new McpException("cribstorytest_force: the toddler does not get the moodlet");
                    object was = FsyPose(kid, new Crib.InCribPosture(kid, sFsyCrib, null));
                    bool tired, hungry;
                    string why;
                    try
                    {
                        tired = sFsyCrib.TestReadToSleep(sFsySims[0], kid);
                        InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(Sims3.Gameplay.ActorSystems.Children.Sleep.Singleton, kid), kid, kid.InheritedPriority(), AutonomySearchType.None, InteractionFlags.Autonomous);
                        GreyedOutTooltipCallback tip = null;
                        why = Sims3.Gameplay.ActorSystems.Children.Sleep.Singleton.Test(ref p, ref tip).ToString();
                        kid.BuffManager.AddElement(BuffNames.VeryHungry, Origin.None);  // this one cannot fall asleep
                        hungry = sFsyCrib.TestReadToSleep(sFsySims[0], kid);
                    }
                    finally { FsyPose(kid, was); }
                    sFsyBug = !tired;
                    sFsyWhat = "a tired toddler in his crib can be read to " + tired + ", one who is too hungry to sleep " + hungry + ", may the tired one sleep: " + why;
                    break;
                }
                case "ghoststorylights":
                {
                    Sim s = sFsySims[0];
                    if (s.RoomId != sFsyLamp.RoomId || s.LotCurrent != sFsyLamp.LotCurrent) s.SetPosition(sFsyLamp.Position);  // he walked off in the meantime
                    FsySet(s, typeof(GameObject), "mRoomId", sFsyLamp.RoomId);  // the engine tells the room only after the tick
                    FsySet(s, typeof(GameObject), "mLotCurrent", sFsyLamp.LotCurrent);
                    bool[] manual = new bool[2], dark = new bool[2];
                    for (int i = 0; i < 2; i++)
                    {
                        sFsyLamp.SwitchLight(true, false);
                        sFsyLamp.UserControlled = false;
                        PairedListDictionary<ObjectGuid, Pair<bool, bool>> was = new PairedListDictionary<ObjectGuid, Pair<bool, bool>>();
                        was.Add(sFsyLamp.ObjectId, new Pair<bool, bool>(true, false));
                        InteractionInstance story = Sim.TellGhostStory.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                        ((FsyVoidFn)FsyFn(typeof(FsyVoidFn), story, typeof(Sim.TellGhostStory), "TurnOffLights"))();
                        if (sFsyLamp.IsLightOn()) throw new McpException("ghoststorylights_force: the lamp does not go out");
                        if (i == 0) ((FsyLampsFn)FsyFn(typeof(FsyLampsFn), story, typeof(Sim.TellGhostStory), "TurnOnLights"))(was);  // the normal end; the second story breaks off
                        story.Cleanup();
                        manual[i] = sFsyLamp.UserControlled; dark[i] = !sFsyLamp.IsLightOn();
                    }
                    sFsyBug = manual[0] || manual[1] || dark[0] || dark[1];
                    sFsyWhat = "after a story the lamp is dark " + dark[0] + " and no longer automatic " + manual[0] + ", after a broken-off story dark " + dark[1] + " and no longer automatic " + manual[1];
                    break;
                }
                case "bagowner":
                {
                    ISleepingBag bag;
                    bool before = SleepingBagUtil.TryGetOwnedSleepingBag(sFsySims[0].SimDescription.SimDescriptionId, out bag);
                    SleepingBagUtil.Shutdown();  // the listener, so that it is not there twice
                    SleepingBagUtil.Startup();   // as at a load
                    sFsyBug = !SleepingBagUtil.TryGetOwnedSleepingBag(sFsySims[0].SimDescription.SimDescriptionId, out bag);
                    sFsyWhat = "the bag has its owner before the load " + before + ", after it " + !sFsyBug;
                    break;
                }
                case "seesawcallover":
                {
                    Sim a = sFsySims[0], c = sFsySims[1];
                    InteractionDefinition teeter = (InteractionDefinition)typeof(Seesaw).GetNestedType("Teeter", kFsyAll).GetField("Singleton", kFsyAll).GetValue(null);
                    InteractionInstance i = teeter.CreateInstance(sFsySaw, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    List<InteractionInstance> queue = (List<InteractionInstance>)FsyGet(a.InteractionQueue, typeof(InteractionQueue), "mInteractionList");
                    bool active = a.CurrentInteraction != null;
                    object was = FsyPose(a, new Seesaw.SeesawPosture(a, sFsySaw, "x", null));
                    queue.Insert(0, i);
                    FsySet(a.InteractionQueue, typeof(InteractionQueue), "mIsHeadInteractionActive", true);
                    sFsySaw.mCallingOverSim = null;
                    try
                    {
                        InteractionInstance call = Seesaw.CallOverToSeesaw.Singleton.CreateInstance(a, c, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                        ((FsyRunFn)FsyFn(typeof(FsyRunFn), call, typeof(Seesaw.CallOverToSeesaw), "Run"))();
                        sFsyBug = sFsySaw.mCallingOverSim != null;
                    }
                    finally
                    {
                        queue.Remove(i);
                        FsySet(a.InteractionQueue, typeof(InteractionQueue), "mIsHeadInteractionActive", active);
                        FsyPose(a, was);
                        sFsySaw.mCallingOverSim = null;
                    }
                    sFsyWhat = "called over after the first child has started to teeter True, the second child waits for that order for ever " + sFsyBug;
                    break;
                }
            }
        }

        static string FsyRead(int part, out bool bug)
        {
            bug = sFsyBug;
            return sFsyWhat;
        }

        static void FsyUndo()
        {
            if (sFsyLamp != null && !sFsyLamp.HasBeenDestroyed)
            {
                sFsyLamp.SwitchLight(sFsyLampOn, false);
                sFsyLamp.UserControlled = sFsyLampManual;
                if (sFsySims[0] != null && !sFsySims[0].HasBeenDestroyed) sFsySims[0].SetPosition(sFsyWas);
            }
            if (sFsyBagsSet) FsySet(null, typeof(SleepingBagUtil), "sSleepingBagOwnershipMap", sFsyBags);
            if (sFsyKid != null)
            {
                if (sFsyKid.CreatedSim != null) sFsyKid.CreatedSim.Destroy();
                if (sFsyKid.Household != null) sFsyKid.Household.Remove(sFsyKid);
                sFsyKid.Dispose();
            }
            foreach (GameObject o in sFsyMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFsyMade.Clear();
            sFsySims[0] = sFsySims[1] = sFsySims[2] = null; sFsyKid = null; sFsyCrib = null; sFsySaw = null; sFsyLamp = null; sFsyBag = null; sFsyBags = null; sFsyBagsSet = false; sFsyWhat = null; sFsyBug = false;
            sFsySet = false; sFsyBase = null;
        }
    }
}
