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
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/9204 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Small states made by hand; undo takes them back.
    public static partial class Handlers
    {
        static void RegisterForceCareerCorners()
        {
            Dispatcher.Register("renocarowner_force", delegate (Args a) { return FccRun(a, 0); });
            Dispatcher.Register("emergencyflag_force", delegate (Args a) { return FccRun(a, 1); });
            Dispatcher.Register("selfmakeover_force", delegate (Args a) { return FccRun(a, 2); });
            Dispatcher.Register("filmguests_force", delegate (Args a) { return FccRun(a, 3); });
            Dispatcher.Register("jobfired_force", delegate (Args a) { return FccRun(a, 4); });
        }

        static readonly string[] kFccSwitch = { "renocarowner", "emergencyflag", "selfmakeover", "filmguests", "jobfired" };
        static readonly int[] kFccWould = { 79210, 79213, 79216, 79219, 79222 };
        const BindingFlags kFccAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFccBase;
        static bool sFccSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FccPick(params Sim[] not)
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
        static T FccObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFccMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFccMade = new List<GameObject>();
        delegate void FccVoidFn();
        static object FccGet(object o, Type t, string f) { return t.GetField(f, kFccAll).GetValue(o); }
        static void FccSet(object o, Type t, string f, object v) { t.GetField(f, kFccAll).SetValue(o, v); }
        static Delegate FccFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFccAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FccMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFccAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // An idle NPC without a job who takes this active career for the test; undo ends it.
        static Sim sFccHired;
        static Sim FccHire(Sims3.Gameplay.Careers.OccupationNames career, int level)
        {
            Sim s = null;
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (c != null && !c.HasBeenDestroyed && c.InWorld && c.IsHuman && !c.IsSelectable && c.SimDescription.YoungAdultOrAbove && !c.SimDescription.Elder && !c.SimDescription.IsPregnant && !c.SimDescription.IsGhost && !c.SimDescription.IsRobot
                    && !c.SimDescription.IsMummy && c.Service == null && c.SimDescription.AssignedRole == null && c.Occupation == null && c.SimDescription.CareerManager.School == null && c.LotCurrent != null && !c.LotCurrent.IsWorldLot && c.Household != null && c.Parent == null)
                { s = c; break; }
            if (s == null) throw new McpException("no idle NPC without a job on a lot");
            s.InteractionQueue.CancelAllInteractions();
            Sims3.Gameplay.Careers.CareerLocation at = null;
            if (Sims3.Gameplay.Careers.Occupation.GetOccupationType(career) == Sims3.Gameplay.Careers.OccupationType.Rabbithole)
            {
                at = Sims3.Gameplay.Careers.Career.FindClosestCareerLocation(s, career);
                if (at == null) throw new McpException("this town has no place of work for " + career);
            }
            if (!s.AcquireOccupation(new Sims3.Gameplay.Careers.AcquireOccupationParameters(career, at, false, true)) || s.Occupation == null || s.Occupation.Guid != career) throw new McpException("the game refused the career " + career);
            sFccHired = s;
            for (int i = 1; i < level && s.Occupation.Level < level; i++) s.Occupation.PromoteSim();
            return s;
        }

        static void FccFire()
        {
            Sim s = sFccHired;
            sFccHired = null;
            if (s == null || s.HasBeenDestroyed || s.Occupation == null) return;
            s.InteractionQueue.CancelAllInteractions();
            FccSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mJobs", null);  // made by hand for the test
            FccSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mCurrentJobLocation", null);
            s.Occupation.LeaveJob(Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug);
        }

        // Books a job of the hired Sim by hand; with a task it counts as set up.
        static void FccBook(Sims3.Gameplay.Careers.Job job, Lot lot, params Sims3.Gameplay.Careers.TaskId[] tasks)
        {
            Type o = typeof(Sims3.Gameplay.Careers.Occupation), j = typeof(Sims3.Gameplay.Careers.Job);
            Dictionary<Lot, Sims3.Gameplay.Careers.Job> jobs = (Dictionary<Lot, Sims3.Gameplay.Careers.Job>)FccGet(sFccHired.Occupation, o, "mJobs");
            if (jobs == null) { jobs = new Dictionary<Lot, Sims3.Gameplay.Careers.Job>(); FccSet(sFccHired.Occupation, o, "mJobs", jobs); }
            jobs[lot] = job;
            if (tasks.Length == 0) return;
            FccSet(job, j, "mTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
            FccSet(job, j, "mPendingTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
        }
        // Runs a public static method of ts3fixes (the pass that a world load starts).
        static void FccOurs(string method)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(method, BindingFlags.Static | BindingFlags.Public) : null;
                if (m != null) { m.Invoke(null, null); return; }
            }
            throw new McpException("ts3fixes has no " + method);
        }
        delegate void FccFiredFn(Sim s, float x);
        static readonly Sim[] sFccSims = new Sim[1];
        static Sim sFccSelf;
        static PromoteMovieSituation sFccFilm;
        static bool sFccBug;
        static string sFccWhat;

        static object FccRun(Args a, int part)
        {
            RequireLive();
            string sw = kFccSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FccUndo(); sFccSet = true; FccSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFccSet; FccUndo(); return r; }
            if (!sFccSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 79224) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFccBase = (int[])c.Clone(); FccTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFccBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFccWould[part];
            int would = c[ws] - sFccBase[ws], fixd = c[ws + 1] - sFccBase[ws + 1], err = c[ws + 2] - sFccBase[ws + 2];
            bool bug;
            string detail = FccRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FccSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFccSwitch[part];
            switch (sw)
            {
                case "emergencyflag":
                {
                    foreach (Situation x in Situation.sAllSituations) if (x is MedicalEmergencySituation) throw new McpException("an emergency is running in this save");
                    FccSet(null, typeof(MedicalEmergencySituation), "sEmergencyInProgress", true);  // the last game was quit in the middle of one
                    break;
                }
                case "selfmakeover":
                {
                    foreach (Sim s in Household.ActiveHousehold.Sims) if (s.IsHuman && s.SimDescription.TeenOrAbove) { sFccSelf = s; break; }
                    if (sFccSelf == null) throw new McpException("nobody in the household can have a makeover");
                    ActiveTopic.RemoveTopicFromSim(sFccSelf, "Got a Makeover");
                    CASChangeReporter.Instance.ClearChanges();  // the player left the screen without a change
                    break;
                }
                case "filmguests":
                {
                    Sim s = FccPick();
                    sFccSims[0] = FccPick(s);
                    sFccFilm = PromoteMovieSituation.Create(s, s.LotCurrent, 1, false);
                    break;
                }
                case "jobfired":
                {
                    FccHire(OccupationNames.Stylist, 1);
                    break;
                }
            }
        }

        static void FccTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFccSwitch[part];
            switch (sw)
            {
                case "renocarowner":
                {
                    throw new McpException("no forced repro");
                    break;
                }
                case "emergencyflag":
                {
                    FccOurs("CcrFlag");
                    sFccBug = (bool)FccGet(null, typeof(MedicalEmergencySituation), "sEmergencyInProgress");
                    sFccWhat = "the game believes that an emergency is running " + sFccBug;
                    break;
                }
                case "selfmakeover":
                {
                    Styling.PostMakeover(sFccSelf, sFccSelf, Styling.MakeoverOutcome.Success, false, SkillLevel.expert, true, true, null);
                    sFccBug = sFccSelf.SocialComponent.HasActiveTopic("Got a Makeover");
                    sFccWhat = "a cancelled makeover counts as one " + sFccBug;
                    break;
                }
                case "filmguests":
                {
                    if (sFccFilm.IsInTargetsList(sFccSims[0])) sFccFilm.RemoveJobTarget(sFccSims[0]);
                    FccSet(sFccFilm, typeof(FilmCareerSituation), "mSimsEnRoute", 0);  // set here: EA calls Sims after the start, and each of them changes the count
                    sFccFilm.AddJobTarget(sFccSims[0]);  // somebody who was there already
                    int way = (int)FccGet(sFccFilm, typeof(FilmCareerSituation), "mSimsEnRoute");
                    sFccBug = way < 0;
                    sFccWhat = "the count of Sims on the way is below zero " + sFccBug + " (" + way + ")";
                    break;
                }
                case "jobfired":
                {
                    try { ((FccFiredFn)FccFn(typeof(FccFiredFn), sFccHired.Occupation, typeof(Occupation), "GetFiredCallback"))(sFccHired, 0f); } catch (NullReferenceException) { sFccBug = true; }
                    sFccWhat = "the way out ended with a script error " + sFccBug;
                    break;
                }
            }
        }

        static string FccRead(int part, out bool bug)
        {
            bug = sFccBug;
            return sFccWhat;
        }

        static void FccUndo()
        {
            FccSet(null, typeof(MedicalEmergencySituation), "sEmergencyInProgress", false);
            if (sFccSelf != null) ActiveTopic.RemoveTopicFromSim(sFccSelf, "Got a Makeover");
            if (sFccFilm != null && !sFccFilm.SituationExited) sFccFilm.Exit();
            FccFire();
            sFccSims[0] = null; sFccSelf = null; sFccFilm = null; sFccWhat = null; sFccBug = false;
            sFccSet = false; sFccBase = null;
        }
    }
}
