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
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.Toys;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/7500 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   boardgems_force:     twelve space rocks broken by an NPC who is an advanced board breaker; BROKEN = gems left out of the world.
    //   sparwinkeep_force:   a sparring match that the NPC has won, and a cancel; BROKEN = EA's check makes it a loss.
    //   sparwatchend_force:  a spectator of two Sims who do not spar; BROKEN = the watch loop goes on.
    //   boardwatch_force:    an NPC walks over to watch a board breaker who then leaves; BROKEN = script error in the watcher's interaction.
    //   dummytrainers_force: a trainer whose trainee is gone; BROKEN = the coaching loop goes on.
    //   dummycancel_force:   a practice that ended with a fall and was cancelled, with EA's follow-up queued; BROKEN = it stays queued.
    //   zenfocuskeep_force:  the landing step of a Zeniport to a spot outside the world; BROKEN = Meditative Focus is gone.
    //   giage_force:         EA's uniform list for an elder, asked for an adult; BROKEN = the adult's own list comes back.
    //   catacombsafe_force:  the bear in the catacombs for an NPC with martial arts level 6; BROKEN = horrified.
    //   toyplayrate_force:   an adult gives up before playing with a toddler; BROKEN = the learning rate drops.
    // over (boardwatch only) answers {over: the watcher's interaction has left his queue}: the repro polls it before read.
    // undo removes the objects, the moodlets and the interactions; skills given to the NPC for the test stay (the save is not kept).
    public static partial class Handlers
    {
        static void RegisterForceMartial()
        {
            Dispatcher.Register("boardgems_force", delegate (Args a) { return WmfRun(a, 0); });
            Dispatcher.Register("sparwinkeep_force", delegate (Args a) { return WmfRun(a, 1); });
            Dispatcher.Register("sparwatchend_force", delegate (Args a) { return WmfRun(a, 2); });
            Dispatcher.Register("boardwatch_force", delegate (Args a) { return WmfRun(a, 3); });
            Dispatcher.Register("dummytrainers_force", delegate (Args a) { return WmfRun(a, 4); });
            Dispatcher.Register("dummycancel_force", delegate (Args a) { return WmfRun(a, 5); });
            Dispatcher.Register("zenfocuskeep_force", delegate (Args a) { return WmfRun(a, 6); });
            Dispatcher.Register("giage_force", delegate (Args a) { return WmfRun(a, 7); });
            Dispatcher.Register("catacombsafe_force", delegate (Args a) { return WmfRun(a, 8); });
            Dispatcher.Register("toyplayrate_force", delegate (Args a) { return WmfRun(a, 9); });
        }

        static readonly string[] kWmfSwitch = { "boardgems", "sparwinkeep", "sparwatchend", "boardwatch", "dummytrainers", "dummycancel", "zenfocuskeep", "giage", "catacombsafe", "toyplayrate" };
        static readonly int[] kWmfWould = { 64000, 64003, 64006, 64012, 64015, 64018, 64021, 64024, 64027, 64030 };
        const BindingFlags kWmfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWmfBase;
        static bool sWmfSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim WmfPick(params Sim[] not)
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
        static T WmfObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sWmfMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sWmfMade = new List<GameObject>();
        delegate void WmfVoidFn();
        static object WmfGet(object o, Type t, string f) { return t.GetField(f, kWmfAll).GetValue(o); }
        static void WmfSet(object o, Type t, string f, object v) { t.GetField(f, kWmfAll).SetValue(o, v); }
        static Delegate WmfFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kWmfAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance WmfMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kWmfAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate void WmfLoopFn(StateMachineClient smc, InteractionInstance.LoopData d);
        delegate void WmfPostFn(StateMachineClient smc, IEvent e);
        delegate void WmfSpawnFn(IGameObject g);
        static readonly Type sWmfMa = typeof(MartialArts);
        static Sim sWmfSim, sWmfB, sWmfC;
        static GameObject sWmfObj;
        static InteractionInstance sWmfInst;
        static bool sWmfBug;
        static string sWmfWhat;
        static readonly List<GameObject> sWmfGems = new List<GameObject>();
        static List<RockGemMetalBase> sWmfGemsBefore;
        static Sim sWmfHeld;

        static MartialArts WmfSkill(Sim s, int level)
        {
            MartialArts m = s.SkillManager.AddElement(SkillNames.MartialArts) as MartialArts;
            for (int i = 0; i < 10 && m.SkillLevel < level; i++) m.ForceSkillLevelUp(level);
            return m;
        }

        static bool WmfQueued(Sim s, InteractionInstance i)
        {
            foreach (InteractionInstance q in s.InteractionQueue.InteractionList) if (q == i) return true;
            return false;
        }

        static void WmfPlace(GameObject g, Sim s)
        {
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(g, new World.FindGoodLocationParams(s.Position), out pos, out fwd)) throw new McpException("no room for the test object");
            g.SetPosition(pos);
            g.SetForward(fwd);
            g.AddToWorld();
        }

        static object WmfRun(Args a, int part)
        {
            RequireLive();
            string sw = kWmfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WmfUndo(); sWmfSet = true; WmfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWmfSet; WmfUndo(); return r; }
            if (!sWmfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 64032) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sWmfBase = (int[])c.Clone(); WmfTrigger(part, r); return r; }
            if (op == "over") { r["over"] = kWmfSwitch[part] != "boardwatch" || WmfWatchOver(); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|over|read|undo");
            if (sWmfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWmfWould[part];
            int would = c[ws] - sWmfBase[ws], fixd = c[ws + 1] - sWmfBase[ws + 1], err = c[ws + 2] - sWmfBase[ws + 2];
            bool bug;
            string detail = WmfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WmfSetup(int part, Dictionary<string, object> r)
        {
            sWmfSim = WmfPick();
            r["sim"] = sWmfSim.FullName;
            switch (kWmfSwitch[part])
            {
                case "boardgems": case "boardwatch":
                    sWmfObj = WmfObj<BoardBreaker>("BoardBreaker");
                    if (sWmfMade.Contains(sWmfObj)) WmfPlace(sWmfObj, sWmfSim);
                    break;
                case "dummytrainers": case "dummycancel":
                    sWmfObj = WmfObj<TrainingDummy>("TrainingDummy");
                    if (sWmfMade.Contains(sWmfObj)) WmfPlace(sWmfObj, sWmfSim);
                    break;
                case "toyplayrate": sWmfObj = WmfObj<Xylophone>("Xylophone", "ToyXylophone"); break;
                case "catacombsafe": sWmfObj = WmfObj<Mausoleum>(); break;
            }
            if (kWmfSwitch[part] != "boardgems" && kWmfSwitch[part] != "giage" && kWmfSwitch[part] != "catacombsafe") sWmfB = WmfPick(sWmfSim);
            if (kWmfSwitch[part] == "sparwatchend") sWmfC = WmfPick(sWmfSim, sWmfB);
        }

        static void WmfTrigger(int part, Dictionary<string, object> r)
        {
            Sim s = sWmfSim;
            switch (kWmfSwitch[part])
            {
                case "boardgems":
                {
                    MartialArts m = WmfSkill(s, 1);
                    WmfSet(m, sWmfMa, "mBoardsBrokenToBeAdvancedBoardBreaker", 100000);
                    sWmfGemsBefore = new List<RockGemMetalBase>(Sims3.Gameplay.Queries.GetObjects<RockGemMetalBase>());
                    WmfSpawnFn spawn = (WmfSpawnFn)WmfFn(typeof(WmfSpawnFn), sWmfObj, typeof(BoardBreaker), "SpawnGemAroundMe");
                    for (int i = 0; i < 12; i++) spawn(m.UpdateBoardBreakerStatisticsAndProvideRewards(MartialArts.BoardType.SpaceRockBlock, 1));
                    // counted in op read: the game lists a new object only from its next tick on (12-22 load: "twelve rocks gave no gem")
                    break;
                }
                case "sparwinkeep":
                {
                    Type spar = sWmfMa.GetNestedType("Spar", kWmfAll);
                    InteractionInstance i = WmfMake(spar, sWmfB, s);
                    FieldInfo state = spar.GetField("mCurrentSparState", kWmfAll);
                    state.SetValue(i, Enum.Parse(state.FieldType, "ActorWinsMatch"));
                    s.AddExitReason(ExitReason.UserCanceled);
                    ((WmfVoidFn)WmfFn(typeof(WmfVoidFn), i, spar, "CheckIfSomeoneBailedOutOfTheMatch"))();
                    s.RemoveExitReason(ExitReason.UserCanceled);
                    string end = state.GetValue(i).ToString();
                    sWmfBug = end != "ActorWinsMatch";
                    sWmfWhat = "a won match, cancelled in the last animation, ends as " + end;
                    break;
                }
                case "sparwatchend":
                {
                    Type aud = sWmfMa.GetNestedType("WatchSparMatch", kWmfAll), def = aud.GetNestedType("WatchSparMatchDefinition", kWmfAll);
                    InteractionDefinition d = (InteractionDefinition)def.GetConstructor(kWmfAll, null, new Type[] { typeof(SimDescription[]) }, null).Invoke(new object[] { new SimDescription[] { s.SimDescription, sWmfB.SimDescription } });
                    InteractionInstance i = d.CreateInstance(s, sWmfC, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    ((WmfLoopFn)WmfFn(typeof(WmfLoopFn), i, aud, "WatchDelegate"))(null, new InteractionInstance.LoopData());
                    sWmfBug = !sWmfC.HasExitReason(ExitReason.Finished);
                    sWmfC.RemoveExitReason(ExitReason.Finished);
                    sWmfWhat = "spectator of a match that is over goes on watching " + sWmfBug;
                    break;
                }
                case "boardwatch":
                    sWmfObj.AddToUseList(sWmfB);
                    sWmfInst = WmfMake(typeof(BoardBreaker).GetNestedType("Watch", kWmfAll), sWmfObj, s);
                    s.InteractionQueue.CancelAllInteractions();
                    s.Autonomy.IncrementAutonomyDisabled();  // he stays for the test; undone in op undo
                    sWmfHeld = s;
                    if (!s.InteractionQueue.Add(sWmfInst)) throw new McpException("boardwatch_force: the NPC's queue refused the watch");
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                    {
                        // the breaker leaves as soon as the watcher's interaction runs (it is still walking then)
                        for (int n = 0; n < 2000 && sWmfInst != null && s.InteractionQueue.RunningInteraction != sWmfInst; n++) Simulator.Sleep(0u);
                        if (sWmfObj != null) sWmfObj.RemoveFromUseList(sWmfB);
                    }));
                    break;
                case "dummytrainers":
                {
                    InteractionInstance i = WmfMake(typeof(TrainingDummy.Train), sWmfObj, s);
                    WmfSet(i, typeof(TrainingDummy.Train), "mTrainee", sWmfB);
                    ((WmfLoopFn)WmfFn(typeof(WmfLoopFn), i, typeof(TrainingDummy.Train), "TrainLoopDelegate"))(null, new InteractionInstance.LoopData());
                    sWmfBug = !s.HasExitReason(ExitReason.Finished);
                    s.RemoveExitReason(ExitReason.Finished);
                    WmfSet(i, typeof(TrainingDummy.Train), "mTrainee", null);
                    sWmfWhat = "trainer without a trainee goes on coaching " + sWmfBug;
                    break;
                }
                case "dummycancel":
                {
                    TrainingDummy.Practice p = (TrainingDummy.Practice)WmfMake(typeof(TrainingDummy.Practice), sWmfObj, s), again = (TrainingDummy.Practice)WmfMake(typeof(TrainingDummy.Practice), sWmfObj, s);
                    WmfSet(p, typeof(TrainingDummy.Practice), "mExitPlayFailureAnims", true);
                    again.SetAsContinuation(p, true);
                    if (!s.InteractionQueue.Add(again)) throw new McpException("dummycancel_force: the NPC's queue refused the practice");
                    s.AddExitReason(ExitReason.UserCanceled);
                    p.Cleanup();
                    s.RemoveExitReason(ExitReason.UserCanceled);
                    sWmfBug = WmfQueued(s, again);
                    if (sWmfBug) s.InteractionQueue.RemoveInteractionByRef(again);
                    sWmfWhat = "cancelled during the fall, the next practice stays queued " + sWmfBug;
                    break;
                }
                case "zenfocuskeep":
                {
                    Type med = sWmfMa.GetNestedType("Meditate", kWmfAll);
                    InteractionInstance i = WmfMake(med, s, s);
                    GameObject jig = GlobalFunctions.CreateObjectOutOfWorld("SimSittingOnFloorJig") as GameObject;
                    if (jig == null) throw new McpException("zenfocuskeep_force: no meditation jig (World Adventures is not installed)");
                    WmfSet(i, med, "mSitOnFloorJig", jig);
                    WmfSet(i, med, "mTeleportationDestination", new Vector3(-5000f, 0f, -5000f));
                    // EA's data gives this moodlet a delay of 10 sim-minutes: AddElement only puts it on the waiting list (12-22 load)
                    s.BuffManager.AddElementIgnoreDelay(BuffNames.MeditativeFocus, int.MaxValue, Origin.FromMeditation);
                    if (!s.BuffManager.HasElement(BuffNames.MeditativeFocus)) throw new McpException("zenfocuskeep_force: the NPC did not get Meditative Focus");
                    ((WmfPostFn)WmfFn(typeof(WmfPostFn), i, med, "PostTeleportCallback"))(null, null);
                    s.RemoveExitReason(ExitReason.Finished);
                    sWmfBug = !s.BuffManager.HasElement(BuffNames.MeditativeFocus);
                    i.Cleanup();
                    sWmfWhat = "Meditative Focus lost after a refused landing " + sWmfBug;
                    break;
                }
                case "giage":
                {
                    MartialArts m = WmfSkill(s, 1);
                    List<SimOutfit> own = m.GetSimUniforms(s.SimDescription.Age), elder = m.GetSimUniforms(CASAgeGenderFlags.Elder);
                    if (own == null || elder == null) throw new McpException("giage_force: no uniforms");
                    sWmfBug = own[0].Key == elder[0].Key;
                    sWmfWhat = "the uniform for an elder is the adult's " + sWmfBug;
                    break;
                }
                case "catacombsafe":
                {
                    Type ex = typeof(Mausoleum).GetNestedType("Explore", kWmfAll);
                    MartialArts m = WmfSkill(s, 6);
                    if (!m.ImmuneToBadCatacombEvents) throw new McpException("catacombsafe_force: level 6 did not unlock the immunity");
                    s.BuffManager.RemoveElement(BuffNames.Horrified);
                    InteractionInstance i = WmfMake(ex, sWmfObj, s);
                    ((List<int>)WmfGet(i, ex, "TriggeredEvents")).AddRange(new int[] { 0, 1, 2, 3, 4, 5 });  // only the bear is left to draw
                    ((WmfVoidFn)WmfFn(typeof(WmfVoidFn), i, ex, "ExploreAlarmCallback"))();
                    AlarmManager.Global.RemoveAlarm((AlarmHandle)WmfGet(i, ex, "EventAlarm"));
                    s.RemoveExitReason(ExitReason.Finished);
                    sWmfBug = s.BuffManager.HasElement(BuffNames.Horrified);
                    sWmfWhat = "level 6 martial artist horrified by the bear " + sWmfBug;
                    break;
                }
                case "toyplayrate":
                {
                    Type play = typeof(Xylophone).GetNestedType("PlayWith", kWmfAll);
                    InteractionInstance i = WmfMake(play, sWmfObj, s);
                    WmfSet(i, play, "mbHasRun", true);
                    WmfSet(i, play, "mToddler", sWmfB);  // any Sim: only the learning rate is looked at
                    float was = sWmfB.SkillManager.GetSkillGainModifier(SkillNames.Xylophone);
                    i.Cleanup();
                    float now = sWmfB.SkillManager.GetSkillGainModifier(SkillNames.Xylophone);
                    if (now != was) sWmfB.SkillManager.AddToSkillGainModifier(SkillNames.Xylophone, was - now);
                    sWmfBug = now < was;
                    sWmfWhat = "learning rate before " + was.ToString("0.00") + ", after " + now.ToString("0.00");
                    break;
                }
            }
        }

        static string WmfRead(int part, out bool bug)
        {
            if (kWmfSwitch[part] == "boardgems")
            {
                int lost = 0, got = 0;
                foreach (RockGemMetalBase g in Sims3.Gameplay.Queries.GetObjects<RockGemMetalBase>())
                {
                    if (g == null || g.HasBeenDestroyed || g.InInventory || sWmfGemsBefore.Contains(g)) continue;
                    if (g.InWorld && (g.Position - sWmfObj.Position).Length() > 15f) continue;  // a rock spawner elsewhere in town
                    sWmfGems.Add(g);
                    if (g.InWorld) got++; else lost++;
                }
                if (got + lost == 0) throw new McpException("boardgems_force: twelve rocks gave no gem");
                sWmfBug = lost > 0;
                sWmfWhat = "12 space rocks: " + got + " gems on the ground, " + lost + " lost";
            }
            if (kWmfSwitch[part] == "boardwatch")
            {
                if (!WmfWatchOver()) throw new McpException("boardwatch_force: the watcher is still walking");
                if (sWmfSim.HasBeenDestroyed) throw new McpException("boardwatch_force: the game took the watcher away during the walk; run the repro again");
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                sWmfBug = c[kWmfWould[part]] > sWmfBase[kWmfWould[part]];  // counted only where EA's read has thrown
                sWmfWhat = "watching a board breaker who has left ends with a script error " + sWmfBug;
            }
            bug = sWmfBug;
            return sWmfWhat;
        }

        // The watch has left the queue. A townie can be taken away by the game while he walks: his queue is gone then (12-22 load).
        static bool WmfWatchOver() { return sWmfSim.HasBeenDestroyed || sWmfSim.InteractionQueue == null || !WmfQueued(sWmfSim, sWmfInst); }

        static void WmfUndo()
        {
            if (sWmfHeld != null && !sWmfHeld.HasBeenDestroyed && sWmfHeld.Autonomy != null) sWmfHeld.Autonomy.DecrementAutonomyDisabled();
            sWmfHeld = null; sWmfGemsBefore = null;
            foreach (Sim s in new Sim[] { sWmfSim, sWmfB, sWmfC })
                if (s != null && !s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.BuffManager.RemoveElement(BuffNames.Horrified); s.BuffManager.RemoveElement(BuffNames.MeditativeFocus); }
            foreach (GameObject g in sWmfGems) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            foreach (GameObject g in sWmfMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sWmfGems.Clear(); sWmfMade.Clear();
            sWmfSim = null; sWmfB = null; sWmfC = null; sWmfObj = null; sWmfInst = null; sWmfBug = false; sWmfWhat = null;
            sWmfSet = false; sWmfBase = null;
        }
    }
}
