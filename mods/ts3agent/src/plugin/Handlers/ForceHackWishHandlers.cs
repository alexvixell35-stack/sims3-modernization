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
            Dispatcher.Register("hackhours_force", delegate (Args a) { return FhwRun(a, 0); });
            Dispatcher.Register("wishperfect_force", delegate (Args a) { return FhwRun(a, 1); });
        }

        static readonly string[] kFhwSwitch = { "hackhours", "wishperfect" };
        static readonly int[] kFhwWould = { 78150, 78153 };
        const BindingFlags kFhwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFhwBase;
        static bool sFhwSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FhwPick(params Sim[] not)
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
        static T FhwObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFhwMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFhwMade = new List<GameObject>();
        delegate void FhwVoidFn();
        static object FhwGet(object o, Type t, string f) { return t.GetField(f, kFhwAll).GetValue(o); }
        static void FhwSet(object o, Type t, string f, object v) { t.GetField(f, kFhwAll).SetValue(o, v); }
        static Delegate FhwFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFhwAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FhwMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFhwAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // An idle NPC without a job who takes this active career for the test; undo ends it.
        static Sim sFhwHired;
        static Sim FhwHire(Sims3.Gameplay.Careers.OccupationNames career, int level)
        {
            Sim s = null;
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (c != null && !c.HasBeenDestroyed && c.InWorld && c.IsHuman && !c.IsSelectable && c.SimDescription.YoungAdultOrAbove && !c.SimDescription.Elder && !c.SimDescription.IsPregnant && !c.SimDescription.IsGhost && !c.SimDescription.IsRobot
                    && !c.SimDescription.IsMummy && c.Service == null && c.SimDescription.AssignedRole == null && c.Occupation == null && c.SimDescription.CareerManager.School == null && c.LotCurrent != null && !c.LotCurrent.IsWorldLot && c.Household != null && c.Parent == null)
                { s = c; break; }
            if (s == null) throw new McpException("no idle NPC without a job on a lot");
            s.InteractionQueue.CancelAllInteractions();
            if (!s.AcquireOccupation(new Sims3.Gameplay.Careers.AcquireOccupationParameters(career, false, true)) || s.Occupation == null || s.Occupation.Guid != career) throw new McpException("the game refused the career " + career);
            sFhwHired = s;
            for (int i = 1; i < level && s.Occupation.Level < level; i++) s.Occupation.PromoteSim();
            return s;
        }

        static void FhwFire()
        {
            Sim s = sFhwHired;
            sFhwHired = null;
            if (s == null || s.HasBeenDestroyed || s.Occupation == null) return;
            s.InteractionQueue.CancelAllInteractions();
            FhwSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mJobs", null);  // made by hand for the test
            FhwSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mCurrentJobLocation", null);
            s.Occupation.LeaveJob(Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug);
        }

        // Books a job of the hired Sim by hand; with a task it counts as set up.
        static void FhwBook(Sims3.Gameplay.Careers.Job job, Lot lot, params Sims3.Gameplay.Careers.TaskId[] tasks)
        {
            Type o = typeof(Sims3.Gameplay.Careers.Occupation), j = typeof(Sims3.Gameplay.Careers.Job);
            Dictionary<Lot, Sims3.Gameplay.Careers.Job> jobs = (Dictionary<Lot, Sims3.Gameplay.Careers.Job>)FhwGet(sFhwHired.Occupation, o, "mJobs");
            if (jobs == null) { jobs = new Dictionary<Lot, Sims3.Gameplay.Careers.Job>(); FhwSet(sFhwHired.Occupation, o, "mJobs", jobs); }
            jobs[lot] = job;
            if (tasks.Length == 0) return;
            FhwSet(job, j, "mTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
            FhwSet(job, j, "mPendingTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
        }
        static Sim sFhwSim;
        static bool sFhwBug, sFhwTrait;
        static string sFhwWhat;
        delegate Sims3.Gameplay.EventSystem.ListenerAction FhwFeedFn(Sims3.Gameplay.EventSystem.Event e);
        static void FhwOurs(string field, object value)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType("Ts3Fixes.Fixes"); if (t != null) { FhwSet(null, t, field, value); return; } }
            throw new McpException("ts3fixes is not loaded");
        }

        static object FhwRun(Args a, int part)
        {
            RequireLive();
            string sw = kFhwSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FhwUndo(); sFhwSet = true; FhwSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFhwSet; FhwUndo(); return r; }
            if (!sFhwSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 78155) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFhwBase = (int[])c.Clone(); FhwTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFhwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFhwWould[part];
            int would = c[ws] - sFhwBase[ws], fixd = c[ws + 1] - sFhwBase[ws + 1], err = c[ws + 2] - sFhwBase[ws + 2];
            bool bug;
            string detail = FhwRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FhwSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFhwSwitch[part];
            switch (sw)
            {
                case "hackhours":
                {
                    Sim s = FhwHire(OccupationNames.PrivateEye, 1);
                    if (s.HasTrait(TraitNames.Good)) throw new McpException("hackhours_force: the NPC is Good, take another save");
                    if (!s.HasTrait(TraitNames.ComputerWhiz)) { s.TraitManager.AddElement(TraitNames.ComputerWhiz); sFhwTrait = true; }
                    break;
                }
                case "wishperfect":
                {
                    sFhwSim = FhwPick();
                    break;
                }
            }
        }

        static void FhwTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFhwSwitch[part];
            switch (sw)
            {
                case "hackhours":
                {
                    Sims3.Gameplay.Objects.Electronics.Computer c = null;
                    foreach (Sims3.Gameplay.Objects.Electronics.Computer x in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Electronics.Computer>()) if (x.InWorld) { c = x; break; }
                    if (c == null) throw new McpException("hackhours_force: no computer in the world");
                    Type h = typeof(Sims3.Gameplay.Objects.Electronics.Computer.Hack);
                    InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(h.GetNestedType("Definition", kFhwAll), true);  // the kind of the trait
                    InteractionInstance i = d.CreateInstance(c, sFhwHired, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    sFhwBug = (bool)FhwGet(i, h, "mHackingForAdventure");
                    sFhwWhat = "an investigator with the trait Computer Whiz hacks without an end " + sFhwBug;
                    break;
                }
                case "wishperfect":
                {
                    Sims3.Gameplay.DreamsAndPromises.DreamNodeInstance n = null;
                    foreach (object t in ((System.Collections.IDictionary)FhwGet(null, typeof(Sims3.Gameplay.DreamsAndPromises.DreamsAndPromisesManager), "sDreamTrees")).Values)
                        foreach (object b in ((Sims3.Gameplay.DreamsAndPromises.DreamTree)t).Nodes) { Sims3.Gameplay.DreamsAndPromises.DreamNodeInstance x = b as Sims3.Gameplay.DreamsAndPromises.DreamNodeInstance; if (x != null && x.PrimitiveId == 153251832u) n = x; }
                    if (n == null) throw new McpException("wishperfect_force: the wish is in no tree (Ambitions not installed)");
                    Sims3.Gameplay.DreamsAndPromises.ActiveDreamNode w = Sims3.Gameplay.DreamsAndPromises.ActiveDreamNode.CreateNodeForPotentialStartTesting(sFhwSim, n);
                    FhwOurs("sHwpEnding", true); FhwOurs("sHwpPerfect", false);  // an emergency ends with a grade below A
                    object r1;
                    try { r1 = ((FhwFeedFn)FhwFn(typeof(FhwFeedFn), w, typeof(Sims3.Gameplay.DreamsAndPromises.ActiveDreamNode), "RunFeedbackFunction"))(new Sims3.Gameplay.EventSystem.Event(Sims3.Gameplay.EventSystem.EventTypeId.kFirefighterHandleEmergencies, sFhwSim)); }
                    finally { FhwOurs("sHwpEnding", false); }
                    sFhwBug = r1.ToString() == "Remove";
                    sFhwWhat = "a badly handled emergency grants the wish to handle one perfectly " + sFhwBug;
                    break;
                }
            }
        }

        static string FhwRead(int part, out bool bug)
        {
            bug = sFhwBug;
            return sFhwWhat;
        }

        static void FhwUndo()
        {
            if (sFhwTrait && sFhwHired != null) sFhwHired.TraitManager.RemoveElement(TraitNames.ComputerWhiz);
            FhwFire();
            sFhwSim = null; sFhwWhat = null; sFhwBug = false; sFhwTrait = false;
            sFhwSet = false; sFhwBase = null;
        }
    }
}
