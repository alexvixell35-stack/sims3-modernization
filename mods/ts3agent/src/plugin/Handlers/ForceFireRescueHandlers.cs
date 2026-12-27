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
using Sims3.Gameplay.ActiveCareer;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Careers;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/9101 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test Sim is an NPC without a job who becomes a firefighter. Nothing of the player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceFireRescue()
        {
            Dispatcher.Register("windowtask_force", delegate (Args a) { return FrdRun(a, 0); });
            Dispatcher.Register("firereach_force", delegate (Args a) { return FrdRun(a, 1); });
            Dispatcher.Register("fireuniform_force", delegate (Args a) { return FrdRun(a, 2); });
            Dispatcher.Register("gnomeplace_force", delegate (Args a) { return FrdRun(a, 3); });
        }

        static readonly string[] kFrdSwitch = { "windowtask", "firereach", "fireuniform", "gnomeplace" };
        static readonly int[] kFrdWould = { 78030, 78033, 78036, 78039 };
        const BindingFlags kFrdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFrdBase;
        static bool sFrdSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FrdPick(params Sim[] not)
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
        static T FrdObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFrdMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFrdMade = new List<GameObject>();
        delegate void FrdVoidFn();
        static object FrdGet(object o, Type t, string f) { return t.GetField(f, kFrdAll).GetValue(o); }
        static void FrdSet(object o, Type t, string f, object v) { t.GetField(f, kFrdAll).SetValue(o, v); }
        static Delegate FrdFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFrdAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FrdMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFrdAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // An idle NPC without a job who takes this active career for the test; undo ends it.
        static Sim sFrdHired;
        static Sim FrdHire(Sims3.Gameplay.Careers.OccupationNames career, int level)
        {
            Sim s = null;
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (c != null && !c.HasBeenDestroyed && c.InWorld && c.IsHuman && !c.IsSelectable && c.SimDescription.YoungAdultOrAbove && !c.SimDescription.Elder && !c.SimDescription.IsPregnant && !c.SimDescription.IsGhost && !c.SimDescription.IsRobot
                    && !c.SimDescription.IsMummy && c.Service == null && c.SimDescription.AssignedRole == null && c.Occupation == null && c.SimDescription.CareerManager.School == null && c.LotCurrent != null && !c.LotCurrent.IsWorldLot && c.Household != null && c.Parent == null)
                { if (s == null || c == sFrdWho) s = c; if (sFrdWho == null || c == sFrdWho) break; }
            if (s == null) throw new McpException("no idle NPC without a job on a lot");
            s.InteractionQueue.CancelAllInteractions();
            if (!s.AcquireOccupation(new Sims3.Gameplay.Careers.AcquireOccupationParameters(career, false, true)) || s.Occupation == null || s.Occupation.Guid != career) throw new McpException("the game refused the career " + career);
            sFrdHired = s;
            for (int i = 1; i < level && s.Occupation.Level < level; i++) s.Occupation.PromoteSim();
            return s;
        }

        static void FrdFire()
        {
            Sim s = sFrdHired;
            sFrdHired = null;
            if (s == null || s.HasBeenDestroyed || s.Occupation == null) return;
            s.InteractionQueue.CancelAllInteractions();
            FrdSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mJobs", null);  // made by hand for the test
            FrdSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mCurrentJobLocation", null);
            s.Occupation.LeaveJob(Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug);
        }

        // Books a job of the hired Sim by hand; with a task it counts as set up.
        static void FrdBook(Sims3.Gameplay.Careers.Job job, Lot lot, params Sims3.Gameplay.Careers.TaskId[] tasks)
        {
            Type o = typeof(Sims3.Gameplay.Careers.Occupation), j = typeof(Sims3.Gameplay.Careers.Job);
            Dictionary<Lot, Sims3.Gameplay.Careers.Job> jobs = (Dictionary<Lot, Sims3.Gameplay.Careers.Job>)FrdGet(sFrdHired.Occupation, o, "mJobs");
            if (jobs == null) { jobs = new Dictionary<Lot, Sims3.Gameplay.Careers.Job>(); FrdSet(sFrdHired.Occupation, o, "mJobs", jobs); }
            jobs[lot] = job;
            if (tasks.Length == 0) return;
            FrdSet(job, j, "mTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
            FrdSet(job, j, "mPendingTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
        }
        static FireFightingJob sFrdJob;
        static Lot sFrdBad;  // kept for the other arm, as the two below
        static Sim sFrdWho;
        static Vector3 sFrdAt;

        static string FrdLabel()
        {
            Occupation o = sFrdHired.Occupation;
            if (o.CurrentJob != sFrdJob || sFrdJob.Tasks == null || !sFrdJob.Tasks.Contains(TaskId.WindowFires)) return "the staged job is no longer the current one";
            OccupationStaticData d = Occupation.GetOccupationStaticData(o.Guid);
            System.Collections.IDictionary tasks = (System.Collections.IDictionary)FrdGet(d, typeof(OccupationStaticData), "TaskStaticDataMap"), labels = (System.Collections.IDictionary)FrdGet(d, typeof(OccupationStaticData), "TrackedAsStaticDataMap");
            if (!tasks.Contains((uint)TaskId.WindowFires)) return "the task is not in the game's table";
            string name = ((TaskStaticData)tasks[(uint)TaskId.WindowFires]).TrackedAs, all = "";
            foreach (object k in labels.Keys) all += " " + k;
            return "label " + name + (labels.Contains(name) ? " is in the table" : " is not in the table:" + all);
        }
        static bool sFrdBug;
        static string sFrdWhat;
        delegate Vector3 FrdSpotFn();
        static FireFightingJob FrdJob(Occupation o, JobId id, Lot lot)
        {
            JobCreationSpec spec = new JobCreationSpec(o, id);
            spec.mLot = lot;
            spec.mHoursAvailable = 4;
            return (FireFightingJob)typeof(FireFightingJob).GetConstructor(kFrdAll, null, new Type[] { typeof(JobCreationSpec) }, null).Invoke(new object[] { spec });
        }

        static Lot FrdLot(Job job) { return ((JobCreationSpec)FrdGet(job, typeof(Job), "Specification")).mLot; }
        static Lot FrdEmptyLot()
        {
            foreach (Lot l in LotManager.AllLots) if (!l.IsWorldLot && l.IsResidentialLot && l.Household != null && !l.Household.IsActive && l.GetSimsCount() == 0) return l;
            throw new McpException("no empty lot of another household");
        }

        static object FrdRun(Args a, int part)
        {
            RequireLive();
            string sw = kFrdSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FrdUndo(); sFrdSet = true; FrdSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFrdSet; FrdUndo(); return r; }
            if (!sFrdSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 78041) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFrdBase = (int[])c.Clone(); FrdTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFrdBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFrdWould[part];
            int would = c[ws] - sFrdBase[ws], fixd = c[ws + 1] - sFrdBase[ws + 1], err = c[ws + 2] - sFrdBase[ws + 2];
            bool bug;
            string detail = FrdRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FrdSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFrdSwitch[part];
            switch (sw)
            {
                case "windowtask":
                {
                    Sim s = FrdHire(OccupationNames.Firefighter, 1);
                    ActiveFireFighter f = (ActiveFireFighter)s.Occupation;
                    sFrdJob = FrdJob(f, JobId.LargeFires, FrdEmptyLot());
                    FrdBook(sFrdJob, FrdLot(sFrdJob), TaskId.WindowFires);
                    FrdSet(f, typeof(Occupation), "mCurrentJobLocation", FrdLot(sFrdJob));
                    break;
                }
                case "firereach":
                {
                    Sim s = FrdHire(OccupationNames.Firefighter, 1);
                    ActiveFireFighter f = (ActiveFireFighter)s.Occupation;
                    break;
                }
                case "fireuniform":
                {
                    Sim s = FrdHire(OccupationNames.Firefighter, 2);
                    ActiveFireFighter f = (ActiveFireFighter)s.Occupation;
                    if (f.CareerLevel != 2) throw new McpException("fireuniform_force: the Sim is at level " + f.CareerLevel);
                    s.SimDescription.RemoveOutfits(OutfitCategories.AuxCareer, true);  // as when he left the career before
                    break;
                }
            }
        }

        static void FrdTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFrdSwitch[part];
            switch (sw)
            {
                case "windowtask":
                {
                    sFrdBug = !sFrdHired.Occupation.ActiveJobTasks.ContainsKey((uint)TaskId.WindowFires);
                    sFrdWhat = "the panel leaves out the open task of the burning windows " + sFrdBug + " (" + FrdLabel() + ")";
                    break;
                }
                case "firereach":
                {
                    int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
                    int would = c[78033], done = c[78034], tries = 0;
                    Vector3 last = Vector3.Invalid;
                    List<Lot> lots = new List<Lot>();
                    foreach (Lot l in LotManager.AllLots) lots.Add(l);
                    if (sFrdBad != null)  // EA's bad place of the other arm once more: such a place is too rare to wait for
                    {
                        if (sFrdHired.CreateRoute().PlanToPointRadius(sFrdAt, 0.5f).Succeeded()) throw new McpException("firereach_force: " + sFrdHired.FullName + " can walk to the place that " + sFrdWho.FullName + " could not reach");
                        FieldInfo next = null;
                        foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType("Ts3Fixes.Fixes"); if (t != null) next = t.GetField("sFreNext", kFrdAll); }
                        next.SetValue(null, sFrdAt);
                        lots.Insert(0, sFrdBad);
                    }
                    foreach (Lot l in lots)
                    {
                        if (l.IsWorldLot || !l.IsResidentialLot || l.Household == null || l.Household.IsActive || tries >= 240) continue;
                        sFrdJob = FrdJob(sFrdHired.Occupation, JobId.LargeFires, l);
                        FrdSpotFn find = (FrdSpotFn)FrdFn(typeof(FrdSpotFn), sFrdJob, typeof(FireFightingJob), "FindIsolatedFirePosition");
                        for (int n = 0; n < 10 && c[78033] == would && c[78034] == done; n++, tries++)
                        {
                            Vector3 at = last = find();
                            if (c[78033] == would && c[78034] == done) continue;
                            sFrdBug = at != Vector3.Invalid && !sFrdHired.CreateRoute().PlanToPointRadius(at, 0.5f).Succeeded();
                        }
                        if (c[78033] != would || c[78034] != done) { if (sFrdBad == null) { sFrdBad = l; sFrdWho = sFrdHired; sFrdAt = last; } break; }
                    }
                    sFrdWhat = "after " + tries + " places the game chose one nobody can walk to " + sFrdBug;
                    break;
                }
                case "fireuniform":
                {
                    ActiveFireFighter f = (ActiveFireFighter)sFrdHired.Occupation;
                    sFrdBug = f.GetOutfitForCurrentLevel(sFrdHired.SimDescription.Age, sFrdHired.SimDescription.IsFemale) == ResourceKey.kInvalidResourceKey;
                    sFrdWhat = "hired at level 2, no turnout gear " + sFrdBug;
                    break;
                }
                case "gnomeplace":
                {
                    throw new McpException("no forced repro");
                    break;
                }
            }
        }

        static string FrdRead(int part, out bool bug)
        {
            bug = sFrdBug;
            return sFrdWhat;
        }

        static void FrdUndo()
        {
            FrdFire();
            sFrdJob = null; sFrdWhat = null; sFrdBug = false;
            sFrdSet = false; sFrdBase = null;
        }
    }
}
