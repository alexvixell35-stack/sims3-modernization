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

namespace Ts3Agent
{
    // Forced repros for docs/9104 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test Sims are NPCs. Nothing of the player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceHackWish()
        {
            Dispatcher.Register("hackhours_force", delegate (Args a) { return FhwqRun(a, 0); });
            Dispatcher.Register("wishperfect_force", delegate (Args a) { return FhwqRun(a, 1); });
        }

        static readonly string[] kFhwqSwitch = { "hackhours", "wishperfect" };
        static readonly int[] kFhwqWould = { 78150, 78153 };
        const BindingFlags kFhwqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFhwqBase;
        static bool sFhwqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FhwqPick(params Sim[] not)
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
        static T FhwqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFhwqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFhwqMade = new List<GameObject>();
        delegate void FhwqVoidFn();
        static object FhwqGet(object o, Type t, string f) { return t.GetField(f, kFhwqAll).GetValue(o); }
        static void FhwqSet(object o, Type t, string f, object v) { t.GetField(f, kFhwqAll).SetValue(o, v); }
        static Delegate FhwqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFhwqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FhwqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFhwqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // An idle NPC without a job who takes this active career for the test; undo ends it.
        static Sim sFhwqHired;
        static Sim FhwqHire(Sims3.Gameplay.Careers.OccupationNames career, int level)
        {
            Sim s = null;
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (c != null && !c.HasBeenDestroyed && c.InWorld && c.IsHuman && !c.IsSelectable && c.SimDescription.YoungAdultOrAbove && !c.SimDescription.Elder && !c.SimDescription.IsPregnant && !c.SimDescription.IsGhost && !c.SimDescription.IsRobot
                    && !c.SimDescription.IsMummy && c.Service == null && c.SimDescription.AssignedRole == null && c.Occupation == null && c.SimDescription.CareerManager.School == null && c.LotCurrent != null && !c.LotCurrent.IsWorldLot && c.Household != null && c.Parent == null)
                { s = c; break; }
            if (s == null) throw new McpException("no idle NPC without a job on a lot");
            s.InteractionQueue.CancelAllInteractions();
            if (!s.AcquireOccupation(new Sims3.Gameplay.Careers.AcquireOccupationParameters(career, false, true)) || s.Occupation == null || s.Occupation.Guid != career) throw new McpException("the game refused the career " + career);
            sFhwqHired = s;
            for (int i = 1; i < level && s.Occupation.Level < level; i++) s.Occupation.PromoteSim();
            return s;
        }

        static void FhwqFire()
        {
            Sim s = sFhwqHired;
            sFhwqHired = null;
            if (s == null || s.HasBeenDestroyed || s.Occupation == null) return;
            s.InteractionQueue.CancelAllInteractions();
            FhwqSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mJobs", null);  // made by hand for the test
            FhwqSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mCurrentJobLocation", null);
            s.Occupation.LeaveJob(Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug);
        }

        // Books a job of the hired Sim by hand; with a task it counts as set up.
        static void FhwqBook(Sims3.Gameplay.Careers.Job job, Lot lot, params Sims3.Gameplay.Careers.TaskId[] tasks)
        {
            Type o = typeof(Sims3.Gameplay.Careers.Occupation), j = typeof(Sims3.Gameplay.Careers.Job);
            Dictionary<Lot, Sims3.Gameplay.Careers.Job> jobs = (Dictionary<Lot, Sims3.Gameplay.Careers.Job>)FhwqGet(sFhwqHired.Occupation, o, "mJobs");
            if (jobs == null) { jobs = new Dictionary<Lot, Sims3.Gameplay.Careers.Job>(); FhwqSet(sFhwqHired.Occupation, o, "mJobs", jobs); }
            jobs[lot] = job;
            if (tasks.Length == 0) return;
            FhwqSet(job, j, "mTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
            FhwqSet(job, j, "mPendingTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
        }
        static Sim sFhwqSim;
        static bool sFhwqBug, sFhwqTrait;
        static readonly List<TraitNames> sFhwqOut = new List<TraitNames>();
        static string sFhwqWhat;
        delegate Sims3.Gameplay.EventSystem.ListenerAction FhwqFeedFn(Sims3.Gameplay.EventSystem.Event e);
        static void FhwqOurs(string field, object value)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType("Ts3Fixes.Fixes"); if (t != null) { FhwqSet(null, t, field, value); return; } }
            throw new McpException("ts3fixes is not loaded");
        }

        static object FhwqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFhwqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FhwqUndo(); sFhwqSet = true; FhwqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFhwqSet; FhwqUndo(); return r; }
            if (!sFhwqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 78155) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFhwqBase = (int[])c.Clone(); FhwqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFhwqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFhwqWould[part];
            int would = c[ws] - sFhwqBase[ws], fixd = c[ws + 1] - sFhwqBase[ws + 1], err = c[ws + 2] - sFhwqBase[ws + 2];
            bool bug;
            string detail = FhwqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FhwqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFhwqSwitch[part];
            switch (sw)
            {
                case "hackhours":
                {
                    Sim s = FhwqHire(OccupationNames.PrivateEye, 1);
                    if (s.HasTrait(TraitNames.Good)) throw new McpException("hackhours_force: the NPC is Good, take another save");
                    if (!s.HasTrait(TraitNames.ComputerWhiz))
                    {
                        sFhwqTrait = true;
                        foreach (Trait t in new List<Trait>(s.TraitManager.List))  // EA refuses a sixth trait and one that does not go with the others
                        {
                            if (s.TraitManager.AddElement(TraitNames.ComputerWhiz)) break;
                            if (t.IsReward || !t.IsVisible) continue;
                            s.TraitManager.RemoveElement(t.Guid);
                            sFhwqOut.Add(t.Guid);
                        }
                        if (!s.HasTrait(TraitNames.ComputerWhiz) && !s.TraitManager.AddElement(TraitNames.ComputerWhiz)) throw new McpException("hackhours_force: " + s.FullName + " cannot get the trait Computer Whiz");
                    }
                    break;
                }
                case "wishperfect":
                {
                    sFhwqSim = FhwqPick();
                    break;
                }
            }
        }

        static Sims3.Gameplay.DreamsAndPromises.DreamNodeInstance FhwqWish(Sims3.Gameplay.DreamsAndPromises.DreamNodeInstanceBase at, uint id)
        {
            if (at == null) return null;
            Sims3.Gameplay.DreamsAndPromises.DreamNodeInstance x = at as Sims3.Gameplay.DreamsAndPromises.DreamNodeInstance;
            if (x != null && x.PrimitiveId == id) return x;
            foreach (Sims3.Gameplay.DreamsAndPromises.DreamNodeInstanceBase c in at.Children) if ((x = FhwqWish(c, id)) != null) return x;
            return null;
        }

        static void FhwqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFhwqSwitch[part];
            switch (sw)
            {
                case "hackhours":
                {
                    Sims3.Gameplay.Objects.Electronics.Computer c = null;
                    foreach (Sims3.Gameplay.Objects.Electronics.Computer x in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Electronics.Computer>()) if (x.InWorld) { c = x; break; }
                    if (c == null) throw new McpException("hackhours_force: no computer in the world");
                    Type h = typeof(Sims3.Gameplay.Objects.Electronics.Computer.Hack);
                    InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(h.GetNestedType("Definition", kFhwqAll), true);  // the kind of the trait
                    float from = c.ComputerTuning.HackStartHour, to = c.ComputerTuning.HackEndHour;
                    InteractionInstance i;
                    c.ComputerTuning.HackStartHour = 0f; c.ComputerTuning.HackEndHour = 24f;  // the hours of this kind, EA's are at night
                    try { i = d.CreateInstance(c, sFhwqHired, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true); }
                    finally { c.ComputerTuning.HackStartHour = from; c.ComputerTuning.HackEndHour = to; }
                    sFhwqBug = (bool)FhwqGet(i, h, "mHackingForAdventure");
                    sFhwqWhat = "an investigator with the trait Computer Whiz hacks without an end " + sFhwqBug;
                    break;
                }
                case "wishperfect":
                {
                    Sims3.Gameplay.DreamsAndPromises.DreamNodeInstance n = null;
                    foreach (object t in ((System.Collections.IDictionary)FhwqGet(null, typeof(Sims3.Gameplay.DreamsAndPromises.DreamsAndPromisesManager), "sDreamTrees")).Values)
                        n = n ?? FhwqWish(((Sims3.Gameplay.DreamsAndPromises.DreamTree)t).Root, 153251832u);  // the table of nodes is empty in a tree from the cache
                    bool planted = n != null;
                    if (!planted)  // no tree of this game holds it: any other wish of the trees, with the picture and rules of this one
                    {
                        Sims3.Gameplay.DreamsAndPromises.DreamNodePrimitive p;
                        if (!Sims3.Gameplay.DreamsAndPromises.DreamsAndPromisesManager.sNodePrimitves.TryGetValue(153251832u, out p)) throw new McpException("wishperfect_force: the game does not know this wish (Ambitions not installed)");
                        foreach (Sims3.Gameplay.DreamsAndPromises.DreamNodeInstance x in Sims3.Gameplay.DreamsAndPromises.DreamsAndPromisesManager.sMajorWishes.Values) { n = x; break; }
                        if (n == null) throw new McpException("wishperfect_force: no wish to copy");
                        n = (Sims3.Gameplay.DreamsAndPromises.DreamNodeInstance)typeof(object).GetMethod("MemberwiseClone", kFhwqAll).Invoke(n, null);
                        FhwqSet(n, typeof(Sims3.Gameplay.DreamsAndPromises.DreamNodeInstanceBase), "mPrimitiveId", p.Id);
                    }
                    Sims3.Gameplay.DreamsAndPromises.ActiveDreamNode w = Sims3.Gameplay.DreamsAndPromises.ActiveDreamNode.CreateNodeForPotentialStartTesting(sFhwqSim, n);
                    FhwqOurs("sHwpEnding", true); FhwqOurs("sHwpPerfect", false);  // an emergency ends with a grade below A
                    object r1;
                    try { r1 = ((FhwqFeedFn)FhwqFn(typeof(FhwqFeedFn), w, typeof(Sims3.Gameplay.DreamsAndPromises.ActiveDreamNode), "RunFeedbackFunction"))(new Sims3.Gameplay.EventSystem.Event(Sims3.Gameplay.EventSystem.EventTypeId.kFirefighterHandleEmergencies, sFhwqSim)); }
                    finally { FhwqOurs("sHwpEnding", false); }
                    sFhwqBug = r1.ToString() == "Remove";
                    sFhwqWhat = "a badly handled emergency grants the wish to handle one perfectly " + sFhwqBug + " (in a tree of this game " + planted + ")";
                    break;
                }
            }
        }

        static string FhwqRead(int part, out bool bug)
        {
            bug = sFhwqBug;
            return sFhwqWhat;
        }

        static void FhwqUndo()
        {
            if (sFhwqTrait && sFhwqHired != null)
            {
                sFhwqHired.TraitManager.RemoveElement(TraitNames.ComputerWhiz);
                foreach (TraitNames t in sFhwqOut) sFhwqHired.TraitManager.AddElement(t);
            }
            sFhwqOut.Clear();
            FhwqFire();
            sFhwqSim = null; sFhwqWhat = null; sFhwqBug = false; sFhwqTrait = false;
            sFhwqSet = false; sFhwqBase = null;
        }
    }
}
