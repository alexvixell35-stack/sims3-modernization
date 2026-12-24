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
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/9201 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test Sim is an NPC without a job who becomes a doctor or a teacher; undo ends the job.
    public static partial class Handlers
    {
        static void RegisterForceClinics()
        {
            Dispatcher.Register("clinicclosing_force", delegate (Args a) { return FcnRun(a, 0); });
            Dispatcher.Register("clinicagain_force", delegate (Args a) { return FcnRun(a, 1); });
            Dispatcher.Register("clinicend_force", delegate (Args a) { return FcnRun(a, 2); });
            Dispatcher.Register("clinicquit_force", delegate (Args a) { return FcnRun(a, 3); });
            Dispatcher.Register("housecallstale_force", delegate (Args a) { return FcnRun(a, 4); });
            Dispatcher.Register("housecallpatient_force", delegate (Args a) { return FcnRun(a, 5); });
            Dispatcher.Register("housecallhold_force", delegate (Args a) { return FcnRun(a, 6); });
            Dispatcher.Register("lecturecount_force", delegate (Args a) { return FcnRun(a, 7); });
            Dispatcher.Register("lecturehour_force", delegate (Args a) { return FcnRun(a, 8); });
            Dispatcher.Register("autographclosing_force", delegate (Args a) { return FcnRun(a, 9); });
        }

        static readonly string[] kFcnSwitch = { "clinicclosing", "clinicagain", "clinicend", "clinicquit", "housecallstale", "housecallpatient", "housecallhold", "lecturecount", "lecturehour", "autographclosing" };
        static readonly int[] kFcnWould = { 79060, 79063, 79066, 79069, 79072, 79075, 79078, 79081, 79084, 79090 };
        const BindingFlags kFcnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFcnBase;
        static bool sFcnSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FcnPick(params Sim[] not)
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
        static T FcnObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFcnMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFcnMade = new List<GameObject>();
        delegate void FcnVoidFn();
        static object FcnGet(object o, Type t, string f) { return t.GetField(f, kFcnAll).GetValue(o); }
        static void FcnSet(object o, Type t, string f, object v) { t.GetField(f, kFcnAll).SetValue(o, v); }
        static Delegate FcnFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFcnAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FcnMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFcnAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // An idle NPC without a job who takes this active career for the test; undo ends it.
        static Sim sFcnHired;
        static Sim FcnHire(Sims3.Gameplay.Careers.OccupationNames career, int level)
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
            sFcnHired = s;
            for (int i = 1; i < level && s.Occupation.Level < level; i++) s.Occupation.PromoteSim();
            return s;
        }

        static void FcnFire()
        {
            Sim s = sFcnHired;
            sFcnHired = null;
            if (s == null || s.HasBeenDestroyed || s.Occupation == null) return;
            s.InteractionQueue.CancelAllInteractions();
            FcnSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mJobs", null);  // made by hand for the test
            FcnSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mCurrentJobLocation", null);
            s.Occupation.LeaveJob(Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug);
        }

        // Books a job of the hired Sim by hand; with a task it counts as set up.
        static void FcnBook(Sims3.Gameplay.Careers.Job job, Lot lot, params Sims3.Gameplay.Careers.TaskId[] tasks)
        {
            Type o = typeof(Sims3.Gameplay.Careers.Occupation), j = typeof(Sims3.Gameplay.Careers.Job);
            Dictionary<Lot, Sims3.Gameplay.Careers.Job> jobs = (Dictionary<Lot, Sims3.Gameplay.Careers.Job>)FcnGet(sFcnHired.Occupation, o, "mJobs");
            if (jobs == null) { jobs = new Dictionary<Lot, Sims3.Gameplay.Careers.Job>(); FcnSet(sFcnHired.Occupation, o, "mJobs", jobs); }
            jobs[lot] = job;
            if (tasks.Length == 0) return;
            FcnSet(job, j, "mTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
            FcnSet(job, j, "mPendingTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
        }
        // An adult of the player's household has this career for the test; undo gives back what that Sim had.
        static Sims3.Gameplay.Careers.Occupation sFcnLent, sFcnHad;
        static Sim FcnLend(Sims3.Gameplay.Careers.OccupationNames career)
        {
            Sims3.Gameplay.Careers.Occupation o = Sims3.Gameplay.Careers.CareerManager.GetStaticOccupation(career);
            if (o == null) throw new McpException("the career " + career + " is not in this game");
            foreach (Sim s in Household.ActiveHousehold.Sims)
            {
                if (!s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsVisuallyPregnant) continue;
                sFcnHad = s.Occupation;
                sFcnLent = o.Clone();
                sFcnLent.OwnerDescription = s.SimDescription;
                Sims3.Gameplay.Careers.Career c = sFcnLent as Sims3.Gameplay.Careers.Career;
                if (c != null) FcnSet(c, typeof(Sims3.Gameplay.Careers.Career), "mCurLevel", c.CareerLevels["Base"][1]);
                FcnSet(s.CareerManager, typeof(Sims3.Gameplay.Careers.CareerManager), "mJob", sFcnLent);
                return s;
            }
            throw new McpException("the household has no adult");
        }

        static void FcnUnlend()
        {
            Sims3.Gameplay.Careers.Occupation o = sFcnLent;
            sFcnLent = null;
            if (o == null) return;
            Type t = typeof(Sims3.Gameplay.Careers.Occupation);
            Sims3.Gameplay.EventSystem.EventListener l = FcnGet(o, t, "mTaskEventListener") as Sims3.Gameplay.EventSystem.EventListener;
            if (l != null) Sims3.Gameplay.EventSystem.EventTracker.RemoveListener(l);
            FcnSet(o, t, "mCurrentJobLocation", null);
            FcnSet(o, t, "mJobs", null);
            foreach (string f in new string[] { "mRegularWorkDayGoToWorkHandle", "mRegularWorkDayTwoHoursBeforeStartHandle", "mRegularWorkDayStartHandle", "mRegularWorkDayEndHandle" }) Sims3.Gameplay.Utilities.AlarmManager.Global.RemoveAlarm((Sims3.Gameplay.Utilities.AlarmHandle)FcnGet(o, t, f));
            FcnSet(o.OwnerDescription.CareerManager, typeof(Sims3.Gameplay.Careers.CareerManager), "mJob", sFcnHad);
            sFcnHad = null;
        }

        // A job made by hand on this lot; it is on the map, and with a task it counts as set up.
        static readonly List<Sims3.Gameplay.Careers.Job> sFcnJobs = new List<Sims3.Gameplay.Careers.Job>();
        static Sims3.Gameplay.Careers.JobCreationSpec FcnSpec(Sims3.Gameplay.Careers.Occupation o, Sims3.Gameplay.Careers.OccupationNames data, Sims3.Gameplay.Careers.JobId id, Lot lot)
        {
            Sims3.Gameplay.Careers.JobCreationSpec spec = new Sims3.Gameplay.Careers.JobCreationSpec(data, id);
            spec.mOccupation = o;
            spec.mLot = lot;
            spec.mHoursAvailable = 4;
            return spec;
        }

        static T FcnPut<T>(T job, Lot lot, bool visible, params Sims3.Gameplay.Careers.TaskId[] tasks) where T : Sims3.Gameplay.Careers.Job
        {
            Type o = typeof(Sims3.Gameplay.Careers.Occupation), j = typeof(Sims3.Gameplay.Careers.Job);
            Dictionary<Lot, Sims3.Gameplay.Careers.Job> jobs = (Dictionary<Lot, Sims3.Gameplay.Careers.Job>)FcnGet(job.Occupation, o, "mJobs");
            if (jobs == null) { jobs = new Dictionary<Lot, Sims3.Gameplay.Careers.Job>(); FcnSet(job.Occupation, o, "mJobs", jobs); }
            jobs[lot] = job;
            sFcnJobs.Add(job);
            FcnSet(job, j, "bMapTagEnabled", visible);
            FcnSet(job, j, "bMapTagFirstEnabled", visible);
            if (tasks.Length == 0) return job;
            FcnSet(job, j, "mTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
            FcnSet(job, j, "mPendingTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
            return job;
        }

        static bool FcnVisible(Sims3.Gameplay.Careers.Job job) { return (bool)FcnGet(job, typeof(Sims3.Gameplay.Careers.Job), "bMapTagEnabled"); }

        static void FcnDropJobs()
        {
            Type j = typeof(Sims3.Gameplay.Careers.Job);
            foreach (Sims3.Gameplay.Careers.Job job in sFcnJobs)
            {
                Sims3.Gameplay.Utilities.AlarmManager.Global.RemoveAlarm((Sims3.Gameplay.Utilities.AlarmHandle)FcnGet(job, j, "mTimeoutAlarmHandle"));
                job.CloseNewJobNotification();
            }
            sFcnJobs.Clear();
        }

        static Lot FcnLot(bool home, params Lot[] not)
        {
            foreach (Lot l in LotManager.AllLots)
                if (!l.IsWorldLot && Array.IndexOf(not, l) < 0 && l.GetSimsCount() == 0 && (home ? l.IsResidentialLot && l.Household != null && !l.Household.IsActive : l.IsCommunityLot)) return l;
            throw new McpException(home ? "no empty home of another household" : "no empty community lot");
        }

        // The messages on the screen right now.
        static int FcnNotes()
        {
            System.Collections.IDictionary d = FcnGet(Sims3.UI.NotificationManager.Instance, typeof(Sims3.UI.NotificationManager), "mNotifications") as System.Collections.IDictionary;
            int n = 0;
            foreach (System.Collections.ICollection c in d.Values) n += c.Count;
            return n;
        }
        delegate void FcnSimFn(Sim s, float x);
        delegate bool FcnTestFn(Sim s);
        static readonly Sim[] sFcnSims = new Sim[2];
        static Job sFcnJob;
        static VaccinationSessionSituation sFcnSession;
        static float sFcnLiking;
        static bool sFcnBug;
        static string sFcnWhat;

        // SIMULATED: EA's own session on the lot the doctor is on already, so nobody walks (EA's Init cancels the second entry in the
        // queue of a doctor who is somewhere else, and an idle test Sim has none). No visitors are called, and nobody is noticed.
        static VaccinationSessionSituation FcnClinic(Sim doctor)
        {
            Type t = typeof(VaccinationSessionSituation);
            object bring = FcnGet(null, t, "kNumSimsToInitiallyBring");
            VaccinationSessionSituation v;
            FcnSet(null, t, "kNumSimsToInitiallyBring", 0);
            try { v = VaccinationSessionSituation.Create(doctor, doctor.LotCurrent); }
            finally { FcnSet(null, t, "kNumSimsToInitiallyBring", bring); }
            if (v.VaccinationSessionBroadcaster != null) { v.VaccinationSessionBroadcaster.Dispose(); v.VaccinationSessionBroadcaster = null; }
            return v;
        }

        // The lot of a family with a grown Sim whom EA takes as a patient.
        static Lot FcnFamily(Lot not)
        {
            foreach (Lot l in LotManager.AllLots) if (l != not && l.IsResidentialLot && l.Household != null && !l.Household.IsActive && FcnAdult(l) != null) return l;
            throw new McpException("not enough families in town");
        }

        static Sim FcnAdult(Lot l)
        {
            foreach (Sim s in l.Household.Sims) if (s.IsNPC && s.SimDescription.YoungAdultOrAbove && s.InWorld && !s.IsPerformingAService && !s.SimDescription.HasActiveRole) return s;
            return null;
        }

        // Runs the method of ts3fixes that an alarm would run later.
        static void FcnOurs(string method, params object[] args)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(method, BindingFlags.Static | BindingFlags.Public) : null;
                if (m != null) { m.Invoke(null, args); return; }
            }
            throw new McpException("ts3fixes has no " + method);
        }

        static object FcnRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcnSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcnUndo(); sFcnSet = true; FcnSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFcnSet; FcnUndo(); return r; }
            if (!sFcnSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 79092) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFcnBase = (int[])c.Clone(); FcnTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFcnBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFcnWould[part];
            int would = c[ws] - sFcnBase[ws], fixd = c[ws + 1] - sFcnBase[ws + 1], err = c[ws + 2] - sFcnBase[ws + 2];
            bool bug;
            string detail = FcnRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FcnSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFcnSwitch[part];
            switch (sw)
            {
                case "clinicclosing":
                {
                    Sim s = FcnHire(OccupationNames.Medical, 1);
                    sFcnSession = FcnClinic(s);
                    sFcnSims[0] = FcnPick(s);
                    sFcnSims[1] = s;
                    sFcnLiking = Relationship.Get(sFcnSims[0], s, true).LTR.Liking;
                    break;
                }
                case "clinicagain":
                {
                    Sim s = FcnHire(OccupationNames.Medical, 1);
                    Lot l = s.LotCurrent;
                    sFcnJob = FcnPut(new MedicalJob(FcnSpec(s.Occupation, OccupationNames.Medical, JobId.Innoculation, l)), l, true, TaskId.Vaccination);
                    FcnSet(s.Occupation, typeof(Occupation), "mCurrentJobLocation", l);
                    sFcnSession = FcnClinic(s);
                    break;
                }
                case "clinicend":
                {
                    Sim s = FcnHire(OccupationNames.Medical, 1);
                    sFcnSession = FcnClinic(s);
                    break;
                }
                case "clinicquit":
                {
                    Sim s = FcnHire(OccupationNames.Medical, 1);
                    sFcnSession = FcnClinic(s);
                    break;
                }
                case "housecallstale":
                {
                    Sim s = FcnHire(OccupationNames.Medical, 1);
                    Lot l = FcnFamily(null), m = FcnFamily(l);
                    sFcnSims[0] = FcnAdult(l);
                    FcnSet(s.Occupation, typeof(Medical), "mHouseCallSim", sFcnSims[0]);
                    FcnSet(s.Occupation, typeof(Medical), "mHouseCallLot", m);  // the call goes to another family now
                    break;
                }
                case "housecallpatient":
                {
                    Sim s = FcnHire(OccupationNames.Medical, 1);
                    FcnTestFn valid = (FcnTestFn)FcnFn(typeof(FcnTestFn), s.Occupation, typeof(Medical), "IsValidTarget");
                    foreach (Lot l in LotManager.AllLots)
                    {
                        if (l.Household == null || l.Household.IsActive || !l.IsResidentialLot) continue;
                        FcnSet(s.Occupation, typeof(Medical), "mHouseCallLot", l);
                        List<Sim> grown = new List<Sim>();
                        foreach (Sim o in l.Household.Sims) if (o != s && o.IsHuman && o.InWorld && o.Parent == null && valid(o) && !o.IsAtWork && !(o.Occupation != null && o.Occupation.ShouldBeAtWork())) grown.Add(o);
                        if (grown.Count < 2) continue;
                        sFcnSims[0] = grown[0]; sFcnSims[1] = grown[1];
                        break;
                    }
                    if (sFcnSims[0] == null) throw new McpException("housecallpatient_force: no family with two grown Sims who are off work");
                    break;
                }
                case "lecturehour":
                {
                    Education e = (Education)FcnHire(OccupationNames.Education, 1).Occupation;
                    AlarmManager.Global.RemoveAlarm((AlarmHandle)FcnGet(e, typeof(Education), "mUpdateLecturesHeldHandle"));
                    // set in the time of an earlier level, whose shift ended three hours later
                    FcnSet(e, typeof(Education), "mUpdateLecturesHeldHandle", AlarmManager.Global.AddAlarmDay((e.CurLevel.FinishTime() + 3f) % 24f, DaysOfTheWeek.All, delegate { }, "Ts3Agent.lecturehour", AlarmType.NeverPersisted, null));
                    break;
                }
                case "autographclosing":
                {
                    sFcnSims[0] = FcnPick();
                    sFcnSims[1] = FcnPick(sFcnSims[0]);
                    sFcnLiking = Relationship.Get(sFcnSims[0], sFcnSims[1], true).LTR.Liking;
                    break;
                }
            }
        }

        static void FcnTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFcnSwitch[part];
            switch (sw)
            {
                case "clinicclosing":
                {
                    Sim s = sFcnHired;
                    sFcnSession.SetVaccinatorArrived();
                    Sim.AskForVaccination ask = (Sim.AskForVaccination)Sim.AskForVaccination.Singleton.CreateInstance(s, sFcnSims[0], new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior), true, true);
                    ask.VaccinationSessionSituation = sFcnSession;
                    sFcnSession.Exit();  // closing time
                    int before = sFcnSession.NumVaccinationsMissed;
                    ((FcnVoidFn)FcnFn(typeof(FcnVoidFn), ask, typeof(Sim.AskForVaccination), "FailSequence"))();  // the patient who was still waiting hears of it
                    sFcnBug = sFcnSession.NumVaccinationsMissed > before;
                    sFcnWhat = "a patient counted as refused after closing time " + sFcnBug;
                    break;
                }
                case "clinicagain":
                {
                    Type trip = typeof(VaccinationSessionSituation).GetNestedType("RouteEveryoneToLot", kFcnAll);
                    object child = FcnGet(sFcnSession, typeof(Situation), "mChild");
                    ((FcnSimFn)FcnFn(typeof(FcnSimFn), child, trip, "OnVaccinatorRouteFail"))(sFcnHired, 0f);  // the trip was cancelled
                    sFcnBug = sFcnJob.HasBeenSetup;
                    sFcnWhat = "the clinic counts as begun, but there is no session " + sFcnBug;
                    break;
                }
                case "clinicend":
                {
                    sFcnSession.SetVaccinatorArrived();
                    sFcnHired.RemoveAlarm(sFcnSession.VaccinationSessionTimer);  // as a reset of the doctor does
                    sFcnSession.VaccinationSessionTimer = AlarmHandle.kInvalidHandle;
                    FcnOurs("ClnLate", sFcnSession);  // the time is up
                    sFcnBug = !sFcnSession.SituationExited;
                    sFcnWhat = "the clinic is still open after its time " + sFcnBug;
                    break;
                }
                case "clinicquit":
                {
                    Occupation was = sFcnHired.Occupation;
                    sFcnSession.SetVaccinatorArrived();
                    sFcnSession.NumVaccinationsMissed = 1;
                    FcnSet(sFcnHired.CareerManager, typeof(CareerManager), "mJob", null);  // the doctor has just quit
                    try { sFcnSession.Exit(); } catch (NullReferenceException) { sFcnBug = true; sFcnSession.Dispose(); }
                    finally { FcnSet(sFcnHired.CareerManager, typeof(CareerManager), "mJob", was); }
                    sFcnWhat = "quitting during the clinic ended with a script error " + sFcnBug;
                    break;
                }
                case "housecallstale":
                {
                    Sim p = ((Medical)sFcnHired.Occupation).GetSimToFollowUp();
                    sFcnBug = p == sFcnSims[0];
                    sFcnWhat = "the patient lives somewhere else " + sFcnBug;
                    break;
                }
                case "housecallpatient":
                {
                    Medical m = (Medical)sFcnHired.Occupation;
                    // SIMULATED: for this one call both are at home, the first one awake, the second one asleep; nobody is moved.
                    Lot l = sFcnSims[0].LotHome;
                    List<Sim> there = (List<Sim>)FcnGet(l, typeof(Lot), "mSims"), were = new List<Sim>(there);
                    object[] lot = new object[2], asleep = new object[2];
                    for (int i = 0; i < 2; i++) { lot[i] = FcnGet(sFcnSims[i], typeof(GameObject), "mLotCurrent"); asleep[i] = FcnGet(sFcnSims[i], typeof(Sim), "mIsSleeping"); }
                    try
                    {
                        for (int i = 0; i < 2; i++)
                        {
                            FcnSet(sFcnSims[i], typeof(GameObject), "mLotCurrent", l);
                            FcnSet(sFcnSims[i], typeof(Sim), "mIsSleeping", i == 1);
                            if (!there.Contains(sFcnSims[i])) there.Add(sFcnSims[i]);
                        }
                        for (int n = 0; n < 100 && !sFcnBug; n++)
                        {
                            FcnSet(m, typeof(Medical), "mHouseCallSim", null);
                            sFcnBug = m.GetSimToFollowUp() == sFcnSims[1];
                        }
                    }
                    finally
                    {
                        for (int i = 0; i < 2; i++) { FcnSet(sFcnSims[i], typeof(GameObject), "mLotCurrent", lot[i]); FcnSet(sFcnSims[i], typeof(Sim), "mIsSleeping", asleep[i]); }
                        there.Clear();
                        there.AddRange(were);
                    }
                    sFcnWhat = "a patient who is asleep was picked while another one is awake at home " + sFcnBug;
                    break;
                }
                case "housecallhold":
                {
                    throw new McpException("no forced repro");
                    break;
                }
                case "lecturecount":
                {
                    throw new McpException("no forced repro");
                    break;
                }
                case "lecturehour":
                {
                    Education e = (Education)sFcnHired.Occupation;
                    ((FcnVoidFn)FcnFn(typeof(FcnVoidFn), e, typeof(Education), "UpdateLecturesHeldAlarm"))();
                    float left = AlarmManager.Global.GetTimeLeft((AlarmHandle)FcnGet(e, typeof(Education), "mUpdateLecturesHeldHandle"), TimeUnit.Hours), due = SimClock.HoursUntil(e.CurLevel.FinishTime());
                    sFcnBug = Math.Abs(left - due) > 0.2f;
                    sFcnWhat = "the lectures are counted at another hour than the end of the shift " + sFcnBug;
                    break;
                }
                case "autographclosing":
                {
                    Sim.AskForAutograph ask = new Sim.AskForAutograph();
                    AutographSessionSituation a = (AutographSessionSituation)typeof(AutographSessionSituation).GetConstructor(kFcnAll, null, Type.EmptyTypes, null).Invoke(null);
                    FcnSet(a, typeof(Situation), "mbSituationExited", true);  // closing time
                    InteractionInstanceParameters q = new InteractionInstanceParameters(new InteractionObjectPair(Sim.AskForVaccination.Singleton, sFcnSims[1]), sFcnSims[0], new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior), true, true);
                    ask.Init(ref q);
                    ask.AutographSessionSituation = a;
                    ((FcnVoidFn)FcnFn(typeof(FcnVoidFn), ask, typeof(Sim.AskForAutograph), "FailSequence"))();
                    LoadSaveManager.ObjectGroupsPostLoad -= a.PostLoad;
                    a.Dispose();
                    float now = Relationship.Get(sFcnSims[0], sFcnSims[1], true).LTR.Liking;
                    sFcnBug = now < sFcnLiking;
                    sFcnWhat = "the fan is angry although the session was over " + sFcnBug;
                    break;
                }
            }
        }

        static string FcnRead(int part, out bool bug)
        {
            bug = sFcnBug;
            return sFcnWhat;
        }

        static void FcnUndo()
        {
            if (sFcnSession != null && !sFcnSession.SituationExited) sFcnSession.Exit();
            if (sFcnHired != null && sFcnHired.Occupation is Medical) { FcnSet(sFcnHired.Occupation, typeof(Medical), "mHouseCallSim", null); FcnSet(sFcnHired.Occupation, typeof(Medical), "mHouseCallLot", null); }
            if (sFcnSims[0] != null && sFcnSims[1] != null && sFcnLiking != 0f) Relationship.Get(sFcnSims[0], sFcnSims[1], true).LTR.SetLiking(sFcnLiking);
            FcnDropJobs();
            FcnFire();
            sFcnSims[0] = sFcnSims[1] = null; sFcnSession = null; sFcnJob = null; sFcnWhat = null; sFcnLiking = 0f; sFcnBug = false;
            sFcnSet = false; sFcnBase = null;
        }
    }
}
