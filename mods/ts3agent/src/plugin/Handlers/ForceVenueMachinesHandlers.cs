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
using Sims3.Gameplay.Objects.PerformanceObjects;

namespace Ts3Agent
{
    // Forced repros for docs/8602 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs. The machines are the ones the repro buys.
    public static partial class Handlers
    {
        static void RegisterForceVenueMachines()
        {
            Dispatcher.Register("karaokepending_force", delegate (Args a) { return FvmRun(a, 0); });
            Dispatcher.Register("karaokeother_force", delegate (Args a) { return FvmRun(a, 1); });
            Dispatcher.Register("photoboothlock_force", delegate (Args a) { return FvmRun(a, 2); });
            Dispatcher.Register("photoboothother_force", delegate (Args a) { return FvmRun(a, 3); });
            Dispatcher.Register("djgrooveodds_force", delegate (Args a) { return FvmRun(a, 4); });
            Dispatcher.Register("djlastgenre_force", delegate (Args a) { return FvmRun(a, 5); });
            Dispatcher.Register("djboothdance_force", delegate (Args a) { return FvmRun(a, 6); });
        }

        static readonly string[] kFvmSwitch = { "karaokepending", "karaokeother", "photoboothlock", "photoboothother", "djgrooveodds", "djlastgenre", "djboothdance" };
        static readonly int[] kFvmWould = { 73060, 73063, 73066, 73069, 73072, 73075, 73078 };
        const BindingFlags kFvmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFvmBase;
        static bool sFvmSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FvmPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && !s.SimInRabbitHolePosture && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FvmObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFvmMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFvmMade = new List<GameObject>();
        delegate void FvmVoidFn();
        static object FvmGet(object o, Type t, string f) { return t.GetField(f, kFvmAll).GetValue(o); }
        static void FvmSet(object o, Type t, string f, object v) { t.GetField(f, kFvmAll).SetValue(o, v); }
        static Delegate FvmFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFvmAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FvmMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFvmAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // Runs a public static method of ts3fixes (the pass that a world load starts).
        static void FvmOurs(string method)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(method, BindingFlags.Static | BindingFlags.Public) : null;
                if (m != null) { m.Invoke(null, null); return; }
            }
            throw new McpException("ts3fixes has no " + method);
        }
        static readonly Sim[] sFvmSims = new Sim[2];
        static KaraokeMachine sFvmMachine;
        static Sims3.Gameplay.Objects.Entertainment.PhotoBooth sFvmBooth;
        static DJTurntable sFvmDj;
        static bool sFvmBug;
        static string sFvmWhat;
        delegate bool FvmRunFn();
        delegate T FvmRollFn<T>();
        static int FvmOnce<T>(Delegate d) { return Convert.ToInt32(((FvmRollFn<T>)d)()); }

        static T FvmFind<T>(string name) where T : GameObject
        {
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t.InWorld && !t.InUse) return t;
            throw new McpException("no free " + name + " (the repro's buy_object step buys one)");
        }

        static object FvmRun(Args a, int part)
        {
            RequireLive();
            string sw = kFvmSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FvmUndo(); sFvmSet = true; FvmSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFvmSet; FvmUndo(); return r; }
            if (!sFvmSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 73080) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFvmBase = (int[])c.Clone(); FvmTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFvmBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFvmWould[part];
            int would = c[ws] - sFvmBase[ws], fixd = c[ws + 1] - sFvmBase[ws + 1], err = c[ws + 2] - sFvmBase[ws + 2];
            bool bug;
            string detail = FvmRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FvmSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFvmSwitch[part];
            switch (sw)
            {
                case "karaokepending":
                {
                    sFvmMachine = FvmFind<KaraokeMachine>("karaoke machine");
                    sFvmSims[0] = FvmPick();
                    break;
                }
                case "karaokeother":
                {
                    sFvmMachine = FvmFind<KaraokeMachine>("karaoke machine");
                    sFvmSims[0] = FvmPick(); sFvmSims[1] = FvmPick(sFvmSims);
                    break;
                }
                case "photoboothlock":
                {
                    sFvmBooth = FvmFind<Sims3.Gameplay.Objects.Entertainment.PhotoBooth>("photo booth");
                    break;
                }
                case "photoboothother":
                {
                    sFvmBooth = FvmFind<Sims3.Gameplay.Objects.Entertainment.PhotoBooth>("photo booth");
                    sFvmSims[0] = Sim.ActiveActor;  // a townie goes off to work instead
                    if (sFvmSims[0] == null) throw new McpException("no played Sim");
                    sFvmSims[0].InteractionQueue.CancelAllInteractions();
                    sFvmSims[1] = FvmPick(sFvmSims);
                    break;
                }
                case "djgrooveodds":
                {
                    sFvmDj = FvmFind<DJTurntable>("DJ booth");
                    sFvmSims[0] = FvmPick();
                    break;
                }
                case "djlastgenre":
                {
                    sFvmDj = FvmFind<DJTurntable>("DJ booth");
                    break;
                }
                case "djboothdance":
                {
                    sFvmDj = FvmFind<DJTurntable>("DJ booth");
                    sFvmSims[0] = FvmPick(); sFvmSims[1] = FvmPick(sFvmSims);
                    break;
                }
            }
        }

        static void FvmTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFvmSwitch[part];
            switch (sw)
            {
                case "karaokepending":
                {
                    InteractionInstance i = FvmMake(typeof(KaraokeMachine).GetNestedType("SingWith", kFvmAll), sFvmMachine, sFvmSims[0]);  // the chosen partner is gone
                    ((FvmRunFn)FvmFn(typeof(FvmRunFn), i, i.GetType(), "Run"))();
                    string now = FvmGet(sFvmMachine, typeof(KaraokeMachine), "mCurrentSongType").ToString();
                    sFvmBug = now != "None";
                    sFvmWhat = "after a duet without a partner the machine is marked " + now;
                    break;
                }
                case "karaokeother":
                {
                    List<Sim> singers = (List<Sim>)FvmGet(sFvmMachine, typeof(KaraokeMachine), "mSingers");
                    singers.Clear();
                    singers.Add(sFvmSims[0]);  // one sings
                    FvmMake(typeof(KaraokeMachine).GetNestedType("SingAlone", kFvmAll), sFvmMachine, sFvmSims[1]).Cleanup();  // the order of another one is cancelled in the queue
                    sFvmBug = singers.Count == 0;
                    sFvmWhat = "the order of another Sim ended the song " + sFvmBug;
                    singers.Clear();
                    break;
                }
                case "photoboothlock":
                {
                    sFvmBooth.LockDoor = true;  // as a save has it after a reset on the way to the booth
                    FvmOurs("VmcLoadPass");
                    sFvmBug = sFvmBooth.LockDoor;
                    sFvmWhat = "an empty photo booth is still locked " + sFvmBug;
                    break;
                }
                case "photoboothother":
                {
                    // as in EA's TakePhoto.Run after the first Sim has entered: the booth is his and the door is locked
                    InteractionInstance one = FvmInBooth.Singleton.CreateInstance(sFvmBooth, sFvmSims[0], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    if (!sFvmSims[0].InteractionQueue.AddNext(one)) throw new McpException("photoboothother_force: the queue does not take the action");
                    Sim first = sFvmSims[0], other = sFvmSims[1];
                    sFvmWhat = "the first Sim has not started";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 2000 && sFvmBooth != null && !(first.CurrentInteraction == one && one.StandardEntryCalled); n++) Simulator.Sleep(1u);
                        if (sFvmBooth == null || !one.StandardEntryCalled) return;
                        FvmMake(typeof(PhotoBooth.TakePhotoWith), sFvmBooth, other).Cleanup();  // a couple's order is cancelled in the queue
                        sFvmBug = !sFvmBooth.LockDoor;
                        sFvmWhat = "the order of another Sim unlocked the booth in use " + sFvmBug;
                        first.AddExitReason(ExitReason.Canceled);
                    }));
                    break;
                }
                case "djgrooveodds":
                {
                    Type t = typeof(DJTurntable).GetNestedType("MakeItGroove", kFvmAll);
                    Sim s = sFvmSims[0];
                    SkillNames dj = SkillNames.DJTurntable;
                    if (s.SkillManager.GetSkillLevel(dj) > 1) throw new McpException("djgrooveodds_force: this Sim is a trained DJ");
                    s.SkillManager.AddElement(dj);
                    while (s.SkillManager.GetSkillLevel(dj) < 1) s.SkillManager.GetElement(dj).ForceSkillLevelUp(1);
                    InteractionInstance i = FvmMake(t, sFvmDj, s);
                    MethodInfo roll = t.GetMethod("DetermineSuccessOrFailure", kFvmAll);
                    Delegate d = Delegate.CreateDelegate(typeof(FvmRollFn<>).MakeGenericType(roll.ReturnType), i, roll);  // bind-ok: EA's concrete method
                    MethodInfo once = typeof(Handlers).GetMethod("FvmOnce", kFvmAll).MakeGenericMethod(roll.ReturnType);
                    int top = 0;
                    for (int n = 0; n < 60; n++) if ((int)once.Invoke(null, new object[] { d }) >= 3) top++;
                    s.SkillManager.RemoveElement(dj);
                    sFvmBug = top > 0;
                    sFvmWhat = "critical results at level 1 came up in 60 tries: " + sFvmBug;
                    break;
                }
                case "djlastgenre":
                {
                    System.Collections.ICollection all = (System.Collections.ICollection)FvmGet(sFvmDj, typeof(DJTurntable), "mGenres");
                    if (all.Count == 0 || all.Count > sFvmDj.GenreTimers.Length) throw new McpException("djlastgenre_force: the booth has " + all.Count + " genres");
                    object was = FvmGet(sFvmDj, typeof(DJTurntable), "mCurrentGenre");
                    FvmSet(sFvmDj, typeof(DJTurntable), "mCurrentGenre", all.Count - 1);
                    float got = sFvmDj.GetAlarmTimer(), want = sFvmDj.GenreTimers[all.Count - 1];
                    FvmSet(sFvmDj, typeof(DJTurntable), "mCurrentGenre", was);
                    sFvmBug = got != want;
                    sFvmWhat = "the last genre gets " + got + " of its " + want + " seconds";
                    break;
                }
                case "djboothdance":
                {
                    string how = "no error";
                    bool on = sFvmDj.TurnedOn;
                    DJTurntable.DJTurntableStates state = sFvmDj.DJTurntableState;
                    Sim dj = sFvmDj.DJOwnerSim;
                    try
                    {
                        // EA refuses every dance at a booth that is silent or has no DJ, so it plays during this call
                        sFvmDj.TurnedOn = true; sFvmDj.DJTurntableState = DJTurntable.DJTurntableStates.Updating; sFvmDj.DJOwnerSim = sFvmSims[1];
                        string no = ForceHelp.Refused(FvmMake(typeof(DJTurntable.DanceSolo), sFvmDj, sFvmSims[0]));
                        if (no != null) throw new McpException("djboothdance_force: EA refuses a dance at this booth for " + sFvmSims[0].FullName + ": " + no);
                        try { sFvmDj.PushDanceSoloInteraction(sFvmSims[0], sFvmDj, new InteractionPriority(InteractionPriorityLevel.UserDirected)); }
                        catch (NullReferenceException) { how = "script error"; }
                        sFvmBug = true;
                        foreach (InteractionInstance i in sFvmSims[0].InteractionQueue.InteractionList) if (i is DJTurntable.DanceSolo) sFvmBug = false;
                    }
                    finally { sFvmDj.TurnedOn = on; sFvmDj.DJTurntableState = state; sFvmDj.DJOwnerSim = dj; }
                    sFvmWhat = "the Sim who was told to dance does so " + !sFvmBug + ", " + how;
                    break;
                }
            }
        }

        static string FvmRead(int part, out bool bug)
        {
            bug = sFvmBug;
            return sFvmWhat;
        }

        [DoesntRequireTuning]
        class FvmInBooth : Interaction<Sim, PhotoBooth>
        {
            [DoesntRequireTuning]
            class Definition : InteractionDefinition<Sim, PhotoBooth, FvmInBooth>
            {
                protected override bool Test(Sim a, PhotoBooth target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return true; }
                protected override string GetInteractionName(Sim a, PhotoBooth target, InteractionObjectPair iop) { return "ts3agent: in the photo booth"; }
            }

            internal static readonly InteractionDefinition Singleton = new Definition();

            protected override bool Run()
            {
                Target.LockDoor = true;
                StandardEntry();
                while (!Actor.HasExitReason(ExitReason.Default)) Simulator.Sleep(10);
                StandardExit();
                return true;
            }
        }

        static void FvmUndo()
        {
            for (int i = 0; i < 2; i++) { if (sFvmSims[i] != null && !sFvmSims[i].HasBeenDestroyed) sFvmSims[i].InteractionQueue.CancelAllInteractions(); sFvmSims[i] = null; }
            if (sFvmMachine != null && !sFvmMachine.HasBeenDestroyed) sFvmMachine.SetObjectToReset();
            if (sFvmBooth != null && !sFvmBooth.HasBeenDestroyed) { sFvmBooth.LockDoor = false; if (sFvmBooth.InUse) sFvmBooth.SetObjectToReset(); }
            foreach (GameObject g in sFvmMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFvmMade.Clear();
            sFvmMachine = null; sFvmBooth = null; sFvmDj = null; sFvmWhat = null; sFvmBug = false;
            sFvmSet = false; sFvmBase = null;
        }
    }
}
