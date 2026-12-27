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
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.ObjectComponents;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/7604 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   relicradius_force:       a completed relic set that needs 300 m; BROKEN = the shared tuning keeps that radius.
    //   karaokewatch_force:      a karaoke machine sets its broadcaster up for a trained singer; BROKEN = the shared tuning grows.
    //   snakepanicend_force:     a prank ends while the panic of its target still waits in the queue; BROKEN = it stays there.
    //   foreignelderdeath_force: days pass for an elder abroad until EA picks him to die; BROKEN = his age is 0 again.
    //   bikefadegone_force:      the fade-in alarm of a bike that is in an inventory by now; BROKEN = the bike is in the world too.
    //   rubblecountonce_force:   one more hit on a rubble pile that is cleared; BROKEN = counted again.
    // undo removes the objects and the test record and puts the shared values back.
    public static partial class Handlers
    {
        static void RegisterForceWa()
        {
            Dispatcher.Register("relicradius_force", delegate (Args a) { return WsmRun(a, 0); });
            Dispatcher.Register("karaokewatch_force", delegate (Args a) { return WsmRun(a, 1); });
            Dispatcher.Register("snakepanicend_force", delegate (Args a) { return WsmRun(a, 2); });
            Dispatcher.Register("foreignelderdeath_force", delegate (Args a) { return WsmRun(a, 3); });
            Dispatcher.Register("bikefadegone_force", delegate (Args a) { return WsmRun(a, 4); });
            Dispatcher.Register("rubblecountonce_force", delegate (Args a) { return WsmRun(a, 5); });
        }

        static readonly string[] kWsmSwitch = { "relicradius", "karaokewatch", "snakepanicend", "foreignelderdeath", "bikefadegone", "rubblecountonce" };
        static readonly int[] kWsmWould = { 65100, 65103, 65106, 65109, 65112, 65115 };
        const BindingFlags kWsmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWsmBase;
        static bool sWsmSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim WsmPick(params Sim[] not)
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
        static T WsmObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sWsmMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sWsmMade = new List<GameObject>();
        delegate void WsmVoidFn();
        static object WsmGet(object o, Type t, string f) { return t.GetField(f, kWsmAll).GetValue(o); }
        static void WsmSet(object o, Type t, string f, object v) { t.GetField(f, kWsmAll).SetValue(o, v); }
        static Delegate WsmFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kWsmAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance WsmMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kWsmAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate void WsmDays(float years);
        delegate void WsmHit(StateMachineClient smc, IEvent evt);
        delegate void WsmRelicFn(Lot lot, int roomId, CollectableRelic relic, float radius);
        static Sim sWsmSim, sWsmB;
        static GameObject sWsmObj;
        static bool sWsmBug;
        static string sWsmWhat;
        static MiniSimDescription sWsmMini;
        static float sWsmRadius = -1f;
        static int sWsmTick = -1;

        static T WsmNew<T>(string name, params ProductVersion[] packs) where T : GameObject
        {
            foreach (ProductVersion v in packs)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(name, v) as GameObject;
                T t = g as T;
                if (t != null) { sWsmMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            throw new McpException("no " + name + " (the pack is not installed)");
        }

        static ReactionBroadcasterParams WsmTuning() { return (ReactionBroadcasterParams)typeof(CollectableRelic).GetField("kCompletedCollectionBroadcastParams", kWsmAll).GetValue(null); }

        static int WsmPanics(Sim s)
        {
            int n = 0;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i.GetType().Name == "OMGSnake") n++;
            return n;
        }

        static object WsmRun(Args a, int part)
        {
            RequireLive();
            string sw = kWsmSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WsmUndo(); sWsmSet = true; WsmSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWsmSet; WsmUndo(); return r; }
            if (!sWsmSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 65117) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sWsmBase = (int[])c.Clone(); WsmTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sWsmBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWsmWould[part];
            int would = c[ws] - sWsmBase[ws], fixd = c[ws + 1] - sWsmBase[ws + 1], err = c[ws + 2] - sWsmBase[ws + 2];
            bool bug;
            string detail = WsmRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WsmSetup(int part, Dictionary<string, object> r)
        {
            sWsmSim = WsmPick();
            r["sim"] = sWsmSim.FullName;
            switch (kWsmSwitch[part])
            {
                case "relicradius": sWsmObj = WsmNew<CollectableRelic>("relicSphinxStatue", ProductVersion.EP1); sWsmRadius = WsmTuning().PulseRadius; break;
                case "karaokewatch": sWsmObj = WsmNew<KaraokeMachine>("KaraokeMachineModern", ProductVersion.EP6, ProductVersion.EP3, ProductVersion.EP4, ProductVersion.EP5); sWsmTick = KaraokeMachine.kBroadcasterParams.MaxSimsToProcessPerTick; break;
                case "snakepanicend": sWsmObj = WsmNew<SnakeCharmingBasket>("SnakeCharmingBasket", ProductVersion.EP1); sWsmB = WsmPick(sWsmSim); break;
                case "foreignelderdeath":
                {
                    MiniSimDescription.AddMiniSim(sWsmSim.SimDescription);
                    sWsmMini = MiniSimDescription.Find(sWsmSim.SimDescription.SimDescriptionId);
                    if (sWsmMini == null) throw new McpException("foreignelderdeath_force: no record for the NPC");
                    WsmSet(sWsmMini, typeof(MiniSimDescription), "mHomeWorld", WorldName.Egypt);
                    sWsmMini.Instantiated = false;
                    sWsmMini.mbAgingEnabled = true;
                    sWsmMini.Age = CASAgeGenderFlags.Elder;
                    sWsmMini.AgingYearsSinceLastAgeTransition = 10000f;
                    break;
                }
                case "bikefadegone": sWsmObj = WsmNew<Bicycle>("BicycleAdultStreet", ProductVersion.BaseGame); break;
                case "rubblecountonce": sWsmObj = WsmNew<RubblePile>("RubblePileLargeLight", ProductVersion.EP1); break;
            }
        }

        static void WsmTrigger(int part, Dictionary<string, object> r)
        {
            Sim s = sWsmSim;
            switch (kWsmSwitch[part])
            {
                case "relicradius":
                {
                    WsmRelicFn f = (WsmRelicFn)Delegate.CreateDelegate(typeof(WsmRelicFn), typeof(CollectableRelic).GetMethod("StartBroadcasterInRoom", kWsmAll));  // bind-ok: EA's static method
                    f(s.LotCurrent, sWsmObj.RoomId, (CollectableRelic)sWsmObj, 300f);
                    sWsmBug = WsmTuning().PulseRadius != sWsmRadius;
                    sWsmWhat = "radius for every later relic set " + WsmTuning().PulseRadius.ToString("0.0") + ", tuned " + sWsmRadius.ToString("0.0");
                    break;
                }
                case "karaokewatch":
                {
                    ((List<Sim>)WsmGet(sWsmObj, typeof(KaraokeMachine), "mSingers")).Add(s);
                    Skill k = s.SkillManager.AddElement(SkillNames.Karaoke);
                    for (int i = 0; i < 10 && k.SkillLevel < 3; i++) k.ForceSkillLevelUp(3);
                    ((WsmVoidFn)WsmFn(typeof(WsmVoidFn), sWsmObj, typeof(KaraokeMachine), "SetBroadcaster"))();
                    int now = KaraokeMachine.kBroadcasterParams.MaxSimsToProcessPerTick;
                    sWsmBug = now != sWsmTick;
                    sWsmWhat = "Sims per tick for every later karaoke show " + now + ", tuned " + sWsmTick;
                    break;
                }
                case "snakepanicend":
                {
                    InteractionInstance i = WsmMake(typeof(SnakeCharmingBasket.Prank), sWsmObj, s);
                    WsmSet(i, typeof(SnakeCharmingBasket.Prank), "mPrankTarget", sWsmB);
                    ((WsmVoidFn)WsmFn(typeof(WsmVoidFn), i, typeof(SnakeCharmingBasket.Prank), "StartPlaying"))();
                    if (WsmPanics(sWsmB) == 0) throw new McpException("snakepanicend_force: the panic did not get into the queue");
                    ((WsmVoidFn)WsmFn(typeof(WsmVoidFn), i, typeof(SnakeCharmingBasket.Prank), "StopPlaying"))();
                    sWsmBug = WsmPanics(sWsmB) > 0;
                    sWsmWhat = "the panic still waits after the prank " + sWsmBug;
                    break;
                }
                case "foreignelderdeath":
                {
                    WsmDays day = (WsmDays)WsmFn(typeof(WsmDays), AgingManager.Singleton, typeof(AgingManager), "AgeVacationWorldSims");
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    int n = 0;
                    for (; n < 3000 && c[kWsmWould[part]] == sWsmBase[kWsmWould[part]] && c[kWsmWould[part] + 1] == sWsmBase[kWsmWould[part] + 1]; n++) day(0f);
                    sWsmBug = sWsmMini.AgingYearsSinceLastAgeTransition == 0f;
                    sWsmWhat = "an elder abroad who is about to die (day " + n + ") starts his old age again " + sWsmBug;
                    break;
                }
                case "bikefadegone":
                {
                    BikeRack rack = WsmNew<BikeRack>("BicycleRack", ProductVersion.BaseGame);
                    if (!s.Inventory.TryToAddTemporary(sWsmObj)) throw new McpException("bikefadegone_force: the bike did not go into the inventory");
                    Type fade = typeof(BikeRack).GetNestedType("FadeBikeIn", kWsmAll);
                    object f = fade.GetConstructor(kWsmAll, null, new Type[] { typeof(BikeRack), typeof(Bicycle), typeof(int) }, null).Invoke(new object[] { rack, sWsmObj, 0 });
                    ((WsmVoidFn)WsmFn(typeof(WsmVoidFn), f, fade, "Callback"))();
                    sWsmBug = sWsmObj.InWorld;
                    sWsmWhat = "a bike in an inventory is put into the world too " + sWsmBug;
                    break;
                }
                case "rubblecountonce":
                {
                    Type clear = typeof(RubblePile).GetNestedType("Clear", kWsmAll);
                    InteractionInstance i = WsmMake(clear, sWsmObj, s);
                    WsmSet(sWsmObj, typeof(RubblePile), "mTimeRemainingToClear", 0f);
                    int before = s.SimDescription.TombStats.NumberOfRubblePilesCleared;
                    ((WsmHit)WsmFn(typeof(WsmHit), i, clear, "OnHitRubblePile"))(null, null);
                    s.RemoveExitReason(ExitReason.Finished);
                    int more = s.SimDescription.TombStats.NumberOfRubblePilesCleared - before;
                    sWsmBug = more > 0;
                    sWsmWhat = "a hit on a cleared rubble pile counts " + more + " more";
                    break;
                }
            }
        }

        static string WsmRead(int part, out bool bug)
        {
            bug = sWsmBug;
            return sWsmWhat;
        }

        static void WsmUndo()
        {
            if (sWsmRadius >= 0f)
            {
                System.Collections.IList all = (System.Collections.IList)typeof(CollectableRelic).GetField("sCollectionReactionBroadcasters", kWsmAll).GetValue(null);
                for (int i = all == null ? -1 : all.Count - 1; i >= 0; i--) { ReactionBroadcaster b = (ReactionBroadcaster)all[i]; if (b.BroadcastingObject == sWsmObj) { b.Dispose(); all.RemoveAt(i); } }
                WsmTuning().PulseRadius = sWsmRadius;
            }
            if (sWsmTick >= 0)
            {
                KaraokeMachine.kBroadcasterParams.MaxSimsToProcessPerTick = sWsmTick;
                if (sWsmObj != null) ((WsmVoidFn)WsmFn(typeof(WsmVoidFn), sWsmObj, typeof(KaraokeMachine), "ResetBroadcaster"))();
            }
            if (sWsmMini != null) ((Dictionary<ulong, MiniSimDescription>)typeof(MiniSimDescription).GetField("sMiniSims", kWsmAll).GetValue(null)).Remove(sWsmMini.SimDescriptionId);
            foreach (Sim s in new Sim[] { sWsmSim, sWsmB }) if (s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
            foreach (GameObject g in sWsmMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sWsmMade.Clear();
            sWsmSim = null; sWsmB = null; sWsmObj = null; sWsmMini = null; sWsmRadius = -1f; sWsmTick = -1; sWsmBug = false; sWsmWhat = null;
            sWsmSet = false; sWsmBase = null;
        }
    }
}
