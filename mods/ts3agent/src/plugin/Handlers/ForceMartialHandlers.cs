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
    //   zenfocuskeep_force:  the landing step of a Zeniport to a spot an object blocks; BROKEN = Meditative Focus is gone.
    //   giage_force:         EA's uniform list for an elder, asked for an adult; BROKEN = the adult's own list comes back.
    //   catacombsafe_force:  the bear in the catacombs for an NPC with martial arts level 6; BROKEN = horrified.
    //   toyplayrate_force:   an adult gives up before playing with a toddler; BROKEN = the learning rate drops.
    // over (boardwatch only) answers {over: the watcher's interaction has left his queue}: the repro polls it before read.
    // undo removes the objects, the moodlets and the interactions; skills given to the NPC for the test stay (the save is not kept).
    public static partial class Handlers
    {
        static void RegisterForceMartial()
        {
            Dispatcher.Register("boardgems_force", delegate (Args a) { return WmfqRun(a, 0); });
            Dispatcher.Register("sparwinkeep_force", delegate (Args a) { return WmfqRun(a, 1); });
            Dispatcher.Register("sparwatchend_force", delegate (Args a) { return WmfqRun(a, 2); });
            Dispatcher.Register("boardwatch_force", delegate (Args a) { return WmfqRun(a, 3); });
            Dispatcher.Register("dummytrainers_force", delegate (Args a) { return WmfqRun(a, 4); });
            Dispatcher.Register("dummycancel_force", delegate (Args a) { return WmfqRun(a, 5); });
            Dispatcher.Register("zenfocuskeep_force", delegate (Args a) { return WmfqRun(a, 6); });
            Dispatcher.Register("giage_force", delegate (Args a) { return WmfqRun(a, 7); });
            Dispatcher.Register("catacombsafe_force", delegate (Args a) { return WmfqRun(a, 8); });
            Dispatcher.Register("toyplayrate_force", delegate (Args a) { return WmfqRun(a, 9); });
        }

        static readonly string[] kWmfqSwitch = { "boardgems", "sparwinkeep", "sparwatchend", "boardwatch", "dummytrainers", "dummycancel", "zenfocuskeep", "giage", "catacombsafe", "toyplayrate" };
        static readonly int[] kWmfqWould = { 64000, 64003, 64006, 64012, 64015, 64018, 64021, 64024, 64027, 64030 };
        const BindingFlags kWmfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWmfqBase;
        static bool sWmfqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim WmfqPick(params Sim[] not)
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
        static T WmfqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sWmfqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sWmfqMade = new List<GameObject>();
        delegate void WmfqVoidFn();
        static object WmfqGet(object o, Type t, string f) { return t.GetField(f, kWmfqAll).GetValue(o); }
        static void WmfqSet(object o, Type t, string f, object v) { t.GetField(f, kWmfqAll).SetValue(o, v); }
        static Delegate WmfqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kWmfqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance WmfqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kWmfqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate void WmfqLoopFn(StateMachineClient smc, InteractionInstance.LoopData d);
        delegate void WmfqPostFn(StateMachineClient smc, IEvent e);
        delegate void WmfqSpawnFn(IGameObject g);
        static readonly Type sWmfqMa = typeof(MartialArts);
        static Sim sWmfqSim, sWmfqB, sWmfqC;
        static GameObject sWmfqObj;
        static InteractionInstance sWmfqInst;
        static bool sWmfqBug;
        static string sWmfqWhat;
        static readonly List<GameObject> sWmfqGems = new List<GameObject>();
        static List<RockGemMetalBase> sWmfqGemsBefore;
        static Sim sWmfqHeld;

        static MartialArts WmfqSkill(Sim s, int level)
        {
            MartialArts m = s.SkillManager.AddElement(SkillNames.MartialArts) as MartialArts;
            for (int i = 0; i < 10 && m.SkillLevel < level; i++) m.ForceSkillLevelUp(level);
            return m;
        }

        static bool WmfqQueued(Sim s, InteractionInstance i)
        {
            foreach (InteractionInstance q in s.InteractionQueue.InteractionList) if (q == i) return true;
            return false;
        }

        static void WmfqPlace(GameObject g, Sim s)
        {
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(g, new World.FindGoodLocationParams(s.Position), out pos, out fwd)) throw new McpException("no room for the test object");
            g.SetPosition(pos);
            g.SetForward(fwd);
            g.AddToWorld();
        }

        static object WmfqRun(Args a, int part)
        {
            RequireLive();
            string sw = kWmfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WmfqUndo(); sWmfqSet = true; WmfqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWmfqSet; WmfqUndo(); return r; }
            if (!sWmfqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 64032) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sWmfqBase = (int[])c.Clone(); WmfqTrigger(part, r); return r; }
            if (op == "over") { r["over"] = kWmfqSwitch[part] != "boardwatch" || WmfqWatchOver(); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|over|read|undo");
            if (sWmfqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWmfqWould[part];
            int would = c[ws] - sWmfqBase[ws], fixd = c[ws + 1] - sWmfqBase[ws + 1], err = c[ws + 2] - sWmfqBase[ws + 2];
            bool bug;
            string detail = WmfqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WmfqSetup(int part, Dictionary<string, object> r)
        {
            sWmfqSim = kWmfqSwitch[part] == "boardwatch" ? Sim.ActiveActor : WmfqPick();  // the game may take an NPC away during the walk
            if (sWmfqSim == null) throw new McpException("no active Sim");
            r["sim"] = sWmfqSim.FullName;
            switch (kWmfqSwitch[part])
            {
                case "boardgems": case "boardwatch":
                    sWmfqObj = WmfqObj<BoardBreaker>("BoardBreaker");
                    if (sWmfqMade.Contains(sWmfqObj)) WmfqPlace(sWmfqObj, sWmfqSim);
                    break;
                case "dummytrainers": case "dummycancel":
                    sWmfqObj = WmfqObj<TrainingDummy>("TrainingDummy");
                    if (sWmfqMade.Contains(sWmfqObj)) WmfqPlace(sWmfqObj, sWmfqSim);
                    break;
                case "toyplayrate": sWmfqObj = WmfqObj<Xylophone>("Xylophone", "ToyXylophone"); break;
                case "catacombsafe": sWmfqObj = WmfqObj<Mausoleum>(); break;
            }
            if (kWmfqSwitch[part] != "boardgems" && kWmfqSwitch[part] != "giage" && kWmfqSwitch[part] != "catacombsafe") sWmfqB = WmfqPick(sWmfqSim);
            if (kWmfqSwitch[part] == "sparwatchend") sWmfqC = WmfqPick(sWmfqSim, sWmfqB);
        }

        static void WmfqTrigger(int part, Dictionary<string, object> r)
        {
            Sim s = sWmfqSim;
            switch (kWmfqSwitch[part])
            {
                case "boardgems":
                {
                    MartialArts m = WmfqSkill(s, 1);
                    WmfqSet(m, sWmfqMa, "mBoardsBrokenToBeAdvancedBoardBreaker", 100000);
                    sWmfqGemsBefore = new List<RockGemMetalBase>(Sims3.Gameplay.Queries.GetObjects<RockGemMetalBase>());
                    WmfqSpawnFn spawn = (WmfqSpawnFn)WmfqFn(typeof(WmfqSpawnFn), sWmfqObj, typeof(BoardBreaker), "SpawnGemAroundMe");
                    for (int i = 0; i < 12; i++) spawn(m.UpdateBoardBreakerStatisticsAndProvideRewards(MartialArts.BoardType.SpaceRockBlock, 1));
                    // counted in op read: the game lists a new object only from its next tick on (12-22 load: "twelve rocks gave no gem")
                    break;
                }
                case "sparwinkeep":
                {
                    Type spar = sWmfqMa.GetNestedType("Spar", kWmfqAll);
                    InteractionInstance i = WmfqMake(spar, sWmfqB, s);
                    FieldInfo state = spar.GetField("mCurrentSparState", kWmfqAll);
                    state.SetValue(i, Enum.Parse(state.FieldType, "ActorWinsMatch"));
                    s.AddExitReason(ExitReason.UserCanceled);
                    ((WmfqVoidFn)WmfqFn(typeof(WmfqVoidFn), i, spar, "CheckIfSomeoneBailedOutOfTheMatch"))();
                    s.RemoveExitReason(ExitReason.UserCanceled);
                    string end = state.GetValue(i).ToString();
                    sWmfqBug = end != "ActorWinsMatch";
                    sWmfqWhat = "a won match, cancelled in the last animation, ends as " + end;
                    break;
                }
                case "sparwatchend":
                {
                    Type aud = sWmfqMa.GetNestedType("WatchSparMatch", kWmfqAll), def = aud.GetNestedType("WatchSparMatchDefinition", kWmfqAll);
                    InteractionDefinition d = (InteractionDefinition)def.GetConstructor(kWmfqAll, null, new Type[] { typeof(SimDescription[]) }, null).Invoke(new object[] { new SimDescription[] { s.SimDescription, sWmfqB.SimDescription } });
                    InteractionInstance i = d.CreateInstance(s, sWmfqC, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    ((WmfqLoopFn)WmfqFn(typeof(WmfqLoopFn), i, aud, "WatchDelegate"))(null, new InteractionInstance.LoopData());
                    sWmfqBug = !sWmfqC.HasExitReason(ExitReason.Finished);
                    sWmfqC.RemoveExitReason(ExitReason.Finished);
                    sWmfqWhat = "spectator of a match that is over goes on watching " + sWmfqBug;
                    break;
                }
                case "boardwatch":
                    sWmfqObj.AddToUseList(sWmfqB);
                    sWmfqInst = WmfqMake(typeof(BoardBreaker).GetNestedType("Watch", kWmfqAll), sWmfqObj, s);
                    s.InteractionQueue.CancelAllInteractions();
                    s.Autonomy.IncrementAutonomyDisabled();  // he stays for the test; undone in op undo
                    sWmfqHeld = s;
                    if (!s.InteractionQueue.Add(sWmfqInst)) throw new McpException("boardwatch_force: the NPC's queue refused the watch");
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                    {
                        // the breaker leaves as soon as the watcher's interaction runs (it is still walking then)
                        for (int n = 0; n < 2000 && sWmfqInst != null && s.InteractionQueue.RunningInteraction != sWmfqInst; n++) Simulator.Sleep(0u);
                        if (sWmfqObj != null) sWmfqObj.RemoveFromUseList(sWmfqB);
                    }));
                    break;
                case "dummytrainers":
                {
                    InteractionInstance i = WmfqMake(typeof(TrainingDummy.Train), sWmfqObj, s);
                    WmfqSet(i, typeof(TrainingDummy.Train), "mTrainee", sWmfqB);
                    ((WmfqLoopFn)WmfqFn(typeof(WmfqLoopFn), i, typeof(TrainingDummy.Train), "TrainLoopDelegate"))(null, new InteractionInstance.LoopData());
                    sWmfqBug = !s.HasExitReason(ExitReason.Finished);
                    s.RemoveExitReason(ExitReason.Finished);
                    WmfqSet(i, typeof(TrainingDummy.Train), "mTrainee", null);
                    sWmfqWhat = "trainer without a trainee goes on coaching " + sWmfqBug;
                    break;
                }
                case "dummycancel":
                {
                    TrainingDummy.Practice p = (TrainingDummy.Practice)WmfqMake(typeof(TrainingDummy.Practice), sWmfqObj, s), again = (TrainingDummy.Practice)WmfqMake(typeof(TrainingDummy.Practice), sWmfqObj, s);
                    WmfqSet(p, typeof(TrainingDummy.Practice), "mExitPlayFailureAnims", true);
                    again.SetAsContinuation(p, true);
                    if (!s.InteractionQueue.Add(again)) throw new McpException("dummycancel_force: the NPC's queue refused the practice");
                    s.AddExitReason(ExitReason.UserCanceled);
                    p.Cleanup();
                    s.RemoveExitReason(ExitReason.UserCanceled);
                    sWmfqBug = WmfqQueued(s, again);
                    if (sWmfqBug) s.InteractionQueue.RemoveInteractionByRef(again);
                    sWmfqWhat = "cancelled during the fall, the next practice stays queued " + sWmfqBug;
                    break;
                }
                case "zenfocuskeep":
                {
                    Type med = sWmfqMa.GetNestedType("Meditate", kWmfqAll);
                    InteractionInstance i = WmfqMake(med, s, s);
                    GameObject jig = GlobalFunctions.CreateObjectOutOfWorld("SimSittingOnFloorJig") as GameObject;
                    if (jig == null) throw new McpException("zenfocuskeep_force: no meditation jig (World Adventures is not installed)");
                    WmfqSet(i, med, "mSitOnFloorJig", jig);
                    // a spot outside the world counts as free (29 Dec run, NOBUG), so the landing goes to a spot an object of the town blocks
                    Vector3 taken = Vector3.Invalid;
                    foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>())
                    {
                        if (o == null || o.HasBeenDestroyed || !o.InWorld || o is Sim || o.LotCurrent == null || o.LotCurrent.IsWorldLot) continue;
                        if (World.TestObjectPlacement(jig.ObjectId, TestObjectPlacementBooleans.Routable, o.Position)) continue;
                        taken = o.Position;
                        break;
                    }
                    if (taken == Vector3.Invalid) throw new McpException("zenfocuskeep_force: no blocked spot found in this town");
                    WmfqSet(i, med, "mTeleportationDestination", taken);
                    // EA's data gives this moodlet a delay of 10 sim-minutes: AddElement only puts it on the waiting list (12-22 load)
                    s.BuffManager.AddElementIgnoreDelay(BuffNames.MeditativeFocus, int.MaxValue, Origin.FromMeditation);
                    if (!s.BuffManager.HasElement(BuffNames.MeditativeFocus)) throw new McpException("zenfocuskeep_force: the NPC did not get Meditative Focus");
                    ((WmfqPostFn)WmfqFn(typeof(WmfqPostFn), i, med, "PostTeleportCallback"))(null, null);
                    s.RemoveExitReason(ExitReason.Finished);
                    sWmfqBug = !s.BuffManager.HasElement(BuffNames.MeditativeFocus);
                    i.Cleanup();
                    sWmfqWhat = "Meditative Focus lost after a refused landing " + sWmfqBug;
                    break;
                }
                case "giage":
                {
                    MartialArts m = WmfqSkill(s, 1);
                    List<SimOutfit> own = m.GetSimUniforms(s.SimDescription.Age), elder = m.GetSimUniforms(CASAgeGenderFlags.Elder);
                    if (own == null || elder == null) throw new McpException("giage_force: no uniforms");
                    sWmfqBug = own[0].Key == elder[0].Key;
                    sWmfqWhat = "the uniform for an elder is the adult's " + sWmfqBug;
                    break;
                }
                case "catacombsafe":
                {
                    Type ex = typeof(Mausoleum).GetNestedType("Explore", kWmfqAll);
                    MartialArts m = WmfqSkill(s, 6);
                    if (!m.ImmuneToBadCatacombEvents) throw new McpException("catacombsafe_force: level 6 did not unlock the immunity");
                    s.BuffManager.RemoveElement(BuffNames.Horrified);
                    InteractionInstance i = WmfqMake(ex, sWmfqObj, s);
                    ((List<int>)WmfqGet(i, ex, "TriggeredEvents")).AddRange(new int[] { 0, 1, 2, 3, 4, 5 });  // only the bear is left to draw
                    ((WmfqVoidFn)WmfqFn(typeof(WmfqVoidFn), i, ex, "ExploreAlarmCallback"))();
                    AlarmManager.Global.RemoveAlarm((AlarmHandle)WmfqGet(i, ex, "EventAlarm"));
                    s.RemoveExitReason(ExitReason.Finished);
                    sWmfqBug = s.BuffManager.HasElement(BuffNames.Horrified);
                    sWmfqWhat = "level 6 martial artist horrified by the bear " + sWmfqBug;
                    break;
                }
                case "toyplayrate":
                {
                    Type play = typeof(Xylophone).GetNestedType("PlayWith", kWmfqAll);
                    InteractionInstance i = WmfqMake(play, sWmfqObj, s);
                    WmfqSet(i, play, "mbHasRun", true);
                    WmfqSet(i, play, "mToddler", sWmfqB);  // any Sim: only the learning rate is looked at
                    float was = sWmfqB.SkillManager.GetSkillGainModifier(SkillNames.Xylophone);
                    i.Cleanup();
                    float now = sWmfqB.SkillManager.GetSkillGainModifier(SkillNames.Xylophone);
                    if (now != was) sWmfqB.SkillManager.AddToSkillGainModifier(SkillNames.Xylophone, was - now);
                    sWmfqBug = now < was;
                    sWmfqWhat = "learning rate before " + was.ToString("0.00") + ", after " + now.ToString("0.00");
                    break;
                }
            }
        }

        static string WmfqRead(int part, out bool bug)
        {
            if (kWmfqSwitch[part] == "boardgems")
            {
                int lost = 0, got = 0;
                foreach (RockGemMetalBase g in Sims3.Gameplay.Queries.GetObjects<RockGemMetalBase>())
                {
                    if (g == null || g.HasBeenDestroyed || g.InInventory || sWmfqGemsBefore.Contains(g)) continue;
                    if (g.InWorld && (g.Position - sWmfqObj.Position).Length() > 15f) continue;  // a rock spawner elsewhere in town
                    sWmfqGems.Add(g);
                    if (g.InWorld) got++; else lost++;
                }
                if (got + lost == 0) throw new McpException("boardgems_force: twelve rocks gave no gem");
                sWmfqBug = lost > 0;
                sWmfqWhat = "12 space rocks: " + got + " gems on the ground, " + lost + " lost";
            }
            if (kWmfqSwitch[part] == "boardwatch")
            {
                if (!WmfqWatchOver()) throw new McpException("boardwatch_force: the watcher is still walking");
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                sWmfqBug = c[kWmfqWould[part]] > sWmfqBase[kWmfqWould[part]];  // counted only where EA's read has thrown
                // EA's script error itself destroys the watcher (an error trap makes the Sim again), so a destroyed one is no fault of the test then
                if (!sWmfqBug && sWmfqSim.HasBeenDestroyed) throw new McpException("boardwatch_force: the game took the watcher away during the walk; run the repro again");
                sWmfqWhat = "watching a board breaker who has left ends with a script error " + sWmfqBug;
            }
            bug = sWmfqBug;
            return sWmfqWhat;
        }

        // The watch has left the queue. A townie can be taken away by the game while he walks: his queue is gone then (12-22 load).
        static bool WmfqWatchOver() { return sWmfqSim.HasBeenDestroyed || sWmfqSim.InteractionQueue == null || !WmfqQueued(sWmfqSim, sWmfqInst); }

        static void WmfqUndo()
        {
            if (sWmfqHeld != null && !sWmfqHeld.HasBeenDestroyed && sWmfqHeld.Autonomy != null) sWmfqHeld.Autonomy.DecrementAutonomyDisabled();
            sWmfqHeld = null; sWmfqGemsBefore = null;
            foreach (Sim s in new Sim[] { sWmfqSim, sWmfqB, sWmfqC })
                if (s != null && !s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.BuffManager.RemoveElement(BuffNames.Horrified); s.BuffManager.RemoveElement(BuffNames.MeditativeFocus); }
            foreach (GameObject g in sWmfqGems) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            foreach (GameObject g in sWmfqMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sWmfqGems.Clear(); sWmfqMade.Clear();
            sWmfqSim = null; sWmfqB = null; sWmfqC = null; sWmfqObj = null; sWmfqInst = null; sWmfqBug = false; sWmfqWhat = null;
            sWmfqSet = false; sWmfqBase = null;
        }
    }
}
