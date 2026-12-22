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
using Sims3.Gameplay.Objects.Beds;

namespace Ts3Agent
{
    // Forced repros for docs/8404 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The Sim is an NPC who lies down in a pod made for the test. Nothing of the player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceDreamPodFixes()
        {
            Dispatcher.Register("dreamanimstate_force", delegate (Args a) { return FdpRun(a, 0); });
            Dispatcher.Register("dreamcleanupran_force", delegate (Args a) { return FdpRun(a, 1); });
            Dispatcher.Register("dreamskillneed_force", delegate (Args a) { return FdpRun(a, 2); });
            Dispatcher.Register("podshieldcount_force", delegate (Args a) { return FdpRun(a, 3); });
        }

        static readonly string[] kFdpSwitch = { "dreamanimstate", "dreamcleanupran", "dreamskillneed", "podshieldcount" };
        static readonly int[] kFdpWould = { 71100, 71103, 71106, 71109 };
        const BindingFlags kFdpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFdpBase;
        static bool sFdpSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FdpPick(params Sim[] not)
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
        static T FdpObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFdpMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFdpMade = new List<GameObject>();
        delegate void FdpVoidFn();
        static object FdpGet(object o, Type t, string f) { return t.GetField(f, kFdpAll).GetValue(o); }
        static void FdpSet(object o, Type t, string f, object v) { t.GetField(f, kFdpAll).SetValue(o, v); }
        static Delegate FdpFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFdpAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FdpMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFdpAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sFdpSim;
        static BedDreamPod sFdpPod;
        static BedDreamPod.DreamPodSleep sFdpSleep;
        static bool sFdpBug;
        static string sFdpWhat;
        delegate bool FdpDreamFn(DreamIdentification id, Sim s);
        delegate List<DreamIdentification> FdpListFn(Sim s);

        static void FdpPod()
        {
            sFdpPod = GlobalFunctions.CreateObjectOutOfWorld("dreamPod", ProductVersion.EP11) as BedDreamPod;
            if (sFdpPod == null) foreach (BedDreamPod b in Sims3.Gameplay.Queries.GetObjects<BedDreamPod>()) if (!b.InUse) { sFdpPod = b; return; }
            if (sFdpPod == null) throw new McpException("no dream pod (Into the Future is not installed)");
            sFdpMade.Add(sFdpPod);
        }

        static BedDreamPod.DreamData FdpDream()
        {
            BedDreamPod.DreamPodData d = sFdpPod.GetPartContaining(sFdpSim) as BedDreamPod.DreamPodData;
            return d == null ? null : d.DreamData;
        }

        static string FdpKind() { return FdpGet(sFdpSleep, typeof(BedDreamPod.DreamPodSleep), "mPreviousDreamScore").ToString(); }

        static object FdpRun(Args a, int part)
        {
            RequireLive();
            string sw = kFdpSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FdpUndo(); sFdpSet = true; FdpSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFdpSet; FdpUndo(); return r; }
            if (!sFdpSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 71111) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFdpBase = (int[])c.Clone(); FdpTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFdpBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFdpWould[part];
            int would = c[ws] - sFdpBase[ws], fixd = c[ws + 1] - sFdpBase[ws + 1], err = c[ws + 2] - sFdpBase[ws + 2];
            bool bug;
            string detail = FdpRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FdpSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFdpSwitch[part];
            switch (sw)
            {
                case "dreamanimstate":
                {
                    sFdpSim = FdpPick();
                    FdpPod();
                    Vector3 at = sFdpSim.Position, to = Vector3.UnitZ;
                    if (!GlobalFunctions.FindGoodLocationNearby(sFdpPod, ref at, ref to)) throw new McpException("no room for a dream pod next to the NPC");
                    sFdpPod.SetPosition(at); sFdpPod.SetForward(to); sFdpPod.AddToWorld();
                    Type lie = typeof(BedDreamPod).Assembly.GetType("Sims3.Gameplay.Objects.Beds.EnterRelaxing");
                    sFdpSim.InteractionQueue.Add(FdpMake(lie, sFdpPod, sFdpSim));  // he lies down
                    break;
                }
                case "dreamcleanupran":
                {
                    sFdpSim = FdpPick();
                    FdpPod();
                    Vector3 at = sFdpSim.Position, to = Vector3.UnitZ;
                    if (!GlobalFunctions.FindGoodLocationNearby(sFdpPod, ref at, ref to)) throw new McpException("no room for a dream pod next to the NPC");
                    sFdpPod.SetPosition(at); sFdpPod.SetForward(to); sFdpPod.AddToWorld();
                    Type lie = typeof(BedDreamPod).Assembly.GetType("Sims3.Gameplay.Objects.Beds.EnterRelaxing");
                    sFdpSim.InteractionQueue.Add(FdpMake(lie, sFdpPod, sFdpSim));  // he lies down
                    break;
                }
                case "dreamskillneed":
                {
                    sFdpSim = FdpPick();
                    FdpPod();
                    break;
                }
                case "podshieldcount":
                {
                    FdpPod();
                    break;
                }
            }
        }

        static void FdpTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFdpSwitch[part];
            switch (sw)
            {
                case "dreamanimstate":
                {
                    Sim s = sFdpSim;
                    BedDreamPod pod = sFdpPod;
                    if (pod.GetPartContaining(s) == null) throw new McpException("dreamanimstate_force: the NPC does not lie in the pod (no way to it?)");
                    DreamIdentification id = DreamIdentification.kDreamId_Invalid;
                    foreach (DreamIdentification k in BedDreamPod.sNonPersistableDreamDataList.Keys) { id = k; break; }
                    ((FdpDreamFn)FdpFn(typeof(FdpDreamFn), pod, typeof(BedDreamPod), "BeginDream"))(id, s);
                    FdpDream().CurrentDreamScore = (float)FdpGet(null, typeof(BedDreamPod), "kMinScoreForGoodDreamOutcome") * 100f;  // a dream that stays good
                    sFdpSleep = (BedDreamPod.DreamPodSleep)BedDreamPod.DreamPodSleep.Singleton.CreateInstance(pod, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    s.InteractionQueue.Add(sFdpSleep);
                    sFdpWhat = "the sleep has not begun";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 600 && (s.CurrentInteraction != sFdpSleep || !s.IsSleeping); n++) Simulator.Sleep(10u);
                        if (s.CurrentInteraction != sFdpSleep || FdpDream() == null) return;

                        FdpVoidFn ask = (FdpVoidFn)FdpFn(typeof(FdpVoidFn), sFdpSleep, typeof(BedDreamPod.DreamPodSleep), "RequestSleepAnimation");
                        string kinds = FdpKind();
                        int jumps = 0;
                        for (int n = 0; n < 6; n++)
                        {
                            string was = FdpKind();
                            ask();  // what EA does every few minutes of the dream
                            if (FdpKind() != was) jumps++;
                            kinds += " " + FdpKind();
                        }
                        sFdpBug = jumps > 0;
                        sFdpWhat = "a dream that is good all the time shows: " + kinds.Replace("k", "") + "; changes " + jumps;
                    }));
                    break;
                }
                case "dreamcleanupran":
                {
                    Sim s = sFdpSim;
                    BedDreamPod pod = sFdpPod;
                    if (pod.GetPartContaining(s) == null) throw new McpException("dreamcleanupran_force: the NPC does not lie in the pod (no way to it?)");
                    DreamIdentification id = DreamIdentification.kDreamId_Invalid;
                    foreach (DreamIdentification k in BedDreamPod.sNonPersistableDreamDataList.Keys) { id = k; break; }
                    ((FdpDreamFn)FdpFn(typeof(FdpDreamFn), pod, typeof(BedDreamPod), "BeginDream"))(id, s);
                    FdpDream().CurrentDreamScore = (float)FdpGet(null, typeof(BedDreamPod), "kMinScoreForGoodDreamOutcome") * 100f;  // a dream that stays good
                    sFdpSleep = (BedDreamPod.DreamPodSleep)BedDreamPod.DreamPodSleep.Singleton.CreateInstance(pod, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    s.InteractionQueue.Add(sFdpSleep);
                    sFdpWhat = "the sleep has not begun";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 600 && (s.CurrentInteraction != sFdpSleep || !s.IsSleeping); n++) Simulator.Sleep(10u);
                        if (s.CurrentInteraction != sFdpSleep || FdpDream() == null) return;

                        InteractionInstance second = BedDreamPod.DreamPodSleep.Singleton.CreateInstance(pod, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                        second.Cleanup();  // the second order is cancelled while it waits
                        bool dream = FdpDream() != null, asleep = s.IsSleeping;
                        sFdpBug = !dream || !asleep;
                        sFdpWhat = "after cancelling a second Sleep order: the dream goes on " + dream + ", the Sim counts as asleep " + asleep;
                    }));
                    break;
                }
                case "dreamskillneed":
                {
                    Sim s = sFdpSim;
                    Skill f = s.SkillManager.AddElement(SkillNames.Future);
                    while (f.SkillLevel < f.MaxSkillLevel) f.ForceSkillLevelUp(f.SkillLevel + 1);  // the most dreams per menu
                    FdpListFn list = (FdpListFn)FdpFn(typeof(FdpListFn), sFdpPod, typeof(BedDreamPod), "GetValidDreamsForSim");
                    string[] skills = { "Guitar", "BotBuilding", "Painting", "Fishing", "Gardening", "Handiness", "Logic", "Writing", "Athletic", "Charisma", "Cooking" };
                    int lacks = 0, offered = 0;
                    List<string> without = new List<string>();
                    foreach (string k in skills)
                        if (s.SkillManager.GetSkillLevel((SkillNames)Enum.Parse(typeof(SkillNames), k)) < 1) { lacks++; without.Add(k); }
                    if (lacks == 0) throw new McpException("dreamskillneed_force: this NPC has every skill the dreams ask for");
                    for (int n = 0; n < 40; n++)
                        foreach (DreamIdentification d in list(s))
                            foreach (string k in without) if (BedDreamPod.sNonPersistableDreamDataList[d].mDreamTheme.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0) offered++;
                    sFdpBug = offered > 0;
                    sFdpWhat = "skills the Sim lacks " + lacks + "; dreams about them in 40 menus " + offered;
                    break;
                }
                case "podshieldcount":
                {
                    sFdpPod.UnrequestForceField();  // the end of a nap in the pod
                    sFdpPod.RequestActivateForceField();  // the next Sim begins to dream
                    int n = (int)FdpGet(sFdpPod, typeof(BedDreamPod), "mForceFieldRequestCount");
                    sFdpBug = n != 1;
                    sFdpWhat = "after a nap the pod counts " + n + " dreamers when one dreams";
                    break;
                }
            }
        }

        static string FdpRead(int part, out bool bug)
        {
            bug = sFdpBug;
            return sFdpWhat;
        }

        static void FdpUndo()
        {
            if (sFdpSim != null && !sFdpSim.HasBeenDestroyed)
            {
                sFdpSim.InteractionQueue.CancelAllInteractions();
                if (sFdpPod != null && sFdpPod.GetPartContaining(sFdpSim) != null) sFdpSim.SetObjectToReset();
            }
            foreach (GameObject g in sFdpMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFdpMade.Clear();
            sFdpSim = null; sFdpPod = null; sFdpSleep = null; sFdpWhat = null; sFdpBug = false;
            sFdpSet = false; sFdpBase = null;
        }
    }
}
