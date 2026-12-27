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
using Sims3.Gameplay.Careers;

namespace Ts3Agent
{
    // Forced repros for docs/9200 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test Sim is an NPC without a job who takes the career, or an adult of the player's household who has it for the moment
    // of the test (EA's code asks whether the owner is played); undo gives back what that Sim had.
    public static partial class Handlers
    {
        static void RegisterForceJobBase()
        {
            Dispatcher.Register("jobtagoffhours_force", delegate (Args a) { return FjsRun(a, 0); });
            Dispatcher.Register("jobshiftend_force", delegate (Args a) { return FjsRun(a, 1); });
            Dispatcher.Register("jobreselect_force", delegate (Args a) { return FjsRun(a, 2); });
            Dispatcher.Register("jobontheway_force", delegate (Args a) { return FjsRun(a, 3); });
            Dispatcher.Register("jobendnote_force", delegate (Args a) { return FjsRun(a, 4); });
            Dispatcher.Register("jobtaskpay_force", delegate (Args a) { return FjsRun(a, 5); });
            Dispatcher.Register("jobcooldown_force", delegate (Args a) { return FjsRun(a, 6); });
            Dispatcher.Register("jobstars_force", delegate (Args a) { return FjsRun(a, 7); });
            Dispatcher.Register("jobxpzero_force", delegate (Args a) { return FjsRun(a, 8); });
            Dispatcher.Register("jobpension_force", delegate (Args a) { return FjsRun(a, 9); });
            Dispatcher.Register("jobnoticeall_force", delegate (Args a) { return FjsRun(a, 10); });
            Dispatcher.Register("jobmusic_force", delegate (Args a) { return FjsRun(a, 11); });
            Dispatcher.Register("jobbutton_force", delegate (Args a) { return FjsRun(a, 12); });
        }

        static readonly string[] kFjsSwitch = { "jobtagoffhours", "jobshiftend", "jobreselect", "jobontheway", "jobendnote", "jobtaskpay", "jobcooldown", "jobstars", "jobxpzero", "jobpension", "jobnoticeall", "jobmusic", "jobbutton" };
        static readonly int[] kFjsWould = { 79000, 79003, 79006, 79009, 79012, 79015, 79018, 79021, 79024, 79027, 79030, 79033, 79036 };
        const BindingFlags kFjsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFjsBase;
        static bool sFjsSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FjsPick(params Sim[] not)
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
        static T FjsObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFjsMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFjsMade = new List<GameObject>();
        delegate void FjsVoidFn();
        static object FjsGet(object o, Type t, string f) { return t.GetField(f, kFjsAll).GetValue(o); }
        static void FjsSet(object o, Type t, string f, object v) { t.GetField(f, kFjsAll).SetValue(o, v); }
        static Delegate FjsFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFjsAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FjsMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFjsAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // An idle NPC without a job who takes this active career for the test; undo ends it.
        static Sim sFjsHired;
        static Sim FjsHire(Sims3.Gameplay.Careers.OccupationNames career, int level)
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
            sFjsHired = s;
            for (int i = 1; i < level && s.Occupation.Level < level; i++) s.Occupation.PromoteSim();
            return s;
        }

        static void FjsFire()
        {
            Sim s = sFjsHired;
            sFjsHired = null;
            if (s == null || s.HasBeenDestroyed || s.Occupation == null) return;
            s.InteractionQueue.CancelAllInteractions();
            FjsSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mJobs", null);  // made by hand for the test
            FjsSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mCurrentJobLocation", null);
            s.Occupation.LeaveJob(Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug);
        }

        // Books a job of the hired Sim by hand; with a task it counts as set up.
        static void FjsBook(Sims3.Gameplay.Careers.Job job, Lot lot, params Sims3.Gameplay.Careers.TaskId[] tasks)
        {
            Type o = typeof(Sims3.Gameplay.Careers.Occupation), j = typeof(Sims3.Gameplay.Careers.Job);
            Dictionary<Lot, Sims3.Gameplay.Careers.Job> jobs = (Dictionary<Lot, Sims3.Gameplay.Careers.Job>)FjsGet(sFjsHired.Occupation, o, "mJobs");
            if (jobs == null) { jobs = new Dictionary<Lot, Sims3.Gameplay.Careers.Job>(); FjsSet(sFjsHired.Occupation, o, "mJobs", jobs); }
            jobs[lot] = job;
            if (tasks.Length == 0) return;
            FjsSet(job, j, "mTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
            FjsSet(job, j, "mPendingTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
        }
        // An adult of the player's household has this career for the test; undo gives back what that Sim had.
        static Sims3.Gameplay.Careers.Occupation sFjsLent, sFjsHad;
        static Sim FjsLend(Sims3.Gameplay.Careers.OccupationNames career)
        {
            Sims3.Gameplay.Careers.Occupation o = Sims3.Gameplay.Careers.CareerManager.GetStaticOccupation(career);
            if (o == null) throw new McpException("the career " + career + " is not in this game");
            foreach (Sim s in Household.ActiveHousehold.Sims)
            {
                if (!s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsVisuallyPregnant) continue;
                sFjsHad = s.Occupation;
                sFjsLent = o.Clone();
                sFjsLent.OwnerDescription = s.SimDescription;
                Sims3.Gameplay.Careers.Career c = sFjsLent as Sims3.Gameplay.Careers.Career;
                if (c != null) FjsSet(c, typeof(Sims3.Gameplay.Careers.Career), "mCurLevel", c.CareerLevels["Base"][1]);
                FjsSet(s.CareerManager, typeof(Sims3.Gameplay.Careers.CareerManager), "mJob", sFjsLent);
                return s;
            }
            throw new McpException("the household has no adult");
        }

        // The lent career is in its working day: it began days ago (EA gives the day of the start off), and it works on this weekday.
        static ActiveCareerLevelStaticData sFjsLevel;
        static DaysOfTheWeek sFjsDays;
        static void FjsWorkday()
        {
            DateAndTime now = SimClock.CurrentTime();
            FjsSet(sFjsLent, typeof(Occupation), "mWhenCurLevelStarted", new DateAndTime(now.Ticks - SimClock.ConvertToTicks(72f, TimeUnit.Hours)));
            sFjsLevel = sFjsLent.GetCurrentLevelStaticDataForActiveCareer();
            if (sFjsLevel == null) throw new McpException("no level data of this career");
            sFjsDays = sFjsLevel.DaysToWork;
            FjsSet(sFjsLevel, typeof(ActiveCareerLevelStaticData), "DaysToWork", sFjsDays | now.DayOfWeek);
            if (sFjsLent.IsDayOff || !sFjsLent.IsWorkHour(now))
                throw new McpException("no working hours: now " + now.DayOfWeek + " " + now.Hour + ", work " + sFjsLent.DaysOfWeekToWork + " " + sFjsLent.StartTime + " to " + sFjsLent.FinishTime + ", day off " + sFjsLent.IsDayOff);
        }

        static void FjsUnlend()
        {
            if (sFjsLevel != null) FjsSet(sFjsLevel, typeof(ActiveCareerLevelStaticData), "DaysToWork", sFjsDays);
            sFjsLevel = null;
            Sims3.Gameplay.Careers.Occupation o = sFjsLent;
            sFjsLent = null;
            if (o == null) return;
            Type t = typeof(Sims3.Gameplay.Careers.Occupation);
            Sims3.Gameplay.EventSystem.EventListener l = FjsGet(o, t, "mTaskEventListener") as Sims3.Gameplay.EventSystem.EventListener;
            if (l != null) Sims3.Gameplay.EventSystem.EventTracker.RemoveListener(l);
            FjsSet(o, t, "mCurrentJobLocation", null);
            FjsSet(o, t, "mJobs", null);
            foreach (string f in new string[] { "mRegularWorkDayGoToWorkHandle", "mRegularWorkDayTwoHoursBeforeStartHandle", "mRegularWorkDayStartHandle", "mRegularWorkDayEndHandle" }) Sims3.Gameplay.Utilities.AlarmManager.Global.RemoveAlarm((Sims3.Gameplay.Utilities.AlarmHandle)FjsGet(o, t, f));
            FjsSet(o.OwnerDescription.CareerManager, typeof(Sims3.Gameplay.Careers.CareerManager), "mJob", sFjsHad);
            sFjsHad = null;
        }

        // A job made by hand on this lot; it is on the map, and with a task it counts as set up.
        static readonly List<Sims3.Gameplay.Careers.Job> sFjsJobs = new List<Sims3.Gameplay.Careers.Job>();
        static Sims3.Gameplay.Careers.JobCreationSpec FjsSpec(Sims3.Gameplay.Careers.Occupation o, Sims3.Gameplay.Careers.OccupationNames data, Sims3.Gameplay.Careers.JobId id, Lot lot)
        {
            Sims3.Gameplay.Careers.JobCreationSpec spec = new Sims3.Gameplay.Careers.JobCreationSpec(data, id);
            spec.mOccupation = o;
            spec.mLot = lot;
            spec.mHoursAvailable = 4;
            return spec;
        }

        static T FjsPut<T>(T job, Lot lot, bool visible, params Sims3.Gameplay.Careers.TaskId[] tasks) where T : Sims3.Gameplay.Careers.Job
        {
            Type o = typeof(Sims3.Gameplay.Careers.Occupation), j = typeof(Sims3.Gameplay.Careers.Job);
            Dictionary<Lot, Sims3.Gameplay.Careers.Job> jobs = (Dictionary<Lot, Sims3.Gameplay.Careers.Job>)FjsGet(job.Occupation, o, "mJobs");
            if (jobs == null) { jobs = new Dictionary<Lot, Sims3.Gameplay.Careers.Job>(); FjsSet(job.Occupation, o, "mJobs", jobs); }
            jobs[lot] = job;
            sFjsJobs.Add(job);
            FjsSet(job, j, "bMapTagEnabled", visible);
            FjsSet(job, j, "bMapTagFirstEnabled", visible);
            if (tasks.Length == 0) return job;
            FjsSet(job, j, "mTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
            FjsSet(job, j, "mPendingTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
            return job;
        }

        static bool FjsVisible(Sims3.Gameplay.Careers.Job job) { return (bool)FjsGet(job, typeof(Sims3.Gameplay.Careers.Job), "bMapTagEnabled"); }

        static void FjsDropJobs()
        {
            Type j = typeof(Sims3.Gameplay.Careers.Job);
            foreach (Sims3.Gameplay.Careers.Job job in sFjsJobs)
            {
                Sims3.Gameplay.Utilities.AlarmManager.Global.RemoveAlarm((Sims3.Gameplay.Utilities.AlarmHandle)FjsGet(job, j, "mTimeoutAlarmHandle"));
                job.CloseNewJobNotification();
            }
            sFjsJobs.Clear();
        }

        static Lot FjsLot(bool home, params Lot[] not)
        {
            foreach (Lot l in LotManager.AllLots)
                if (!l.IsWorldLot && Array.IndexOf(not, l) < 0 && l.GetSimsCount() == 0 && (home ? l.IsResidentialLot && l.Household != null && !l.Household.IsActive : l.IsCommunityLot)) return l;
            throw new McpException(home ? "no empty home of another household" : "no empty community lot");
        }

        // The messages on the screen right now.
        static int FjsNotes()
        {
            System.Collections.IDictionary d = FjsGet(Sims3.UI.NotificationManager.Instance, typeof(Sims3.UI.NotificationManager), "mNotifications") as System.Collections.IDictionary;
            int n = 0;
            foreach (System.Collections.ICollection c in d.Values) n += c.Count;
            return n;
        }
        static Job sFjsJob;
        static Lot sFjsLot;
        static bool sFjsBug, sFjsRan;
        static string sFjsWhat;
        static Sims3.Gameplay.EventSystem.EventListener sFjsListener;
        static FjsVoidFn sFjsLate;  // what is looked at only when the verdict is read

        static object FjsRun(Args a, int part)
        {
            RequireLive();
            string sw = kFjsSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FjsUndo(); sFjsSet = true; FjsSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFjsSet; FjsUndo(); return r; }
            if (!sFjsSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 79038) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFjsBase = (int[])c.Clone(); FjsTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFjsBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFjsWould[part];
            int would = c[ws] - sFjsBase[ws], fixd = c[ws + 1] - sFjsBase[ws + 1], err = c[ws + 2] - sFjsBase[ws + 2];
            bool bug;
            string detail = FjsRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FjsSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFjsSwitch[part];
            switch (sw)
            {
                case "jobtagoffhours":
                {
                    Sim s = FjsLend(OccupationNames.Medical);
                    Lot l = FjsLot(true);
                    sFjsJob = FjsPut(new MedicalJob(FjsSpec(sFjsLent, OccupationNames.Medical, JobId.HouseCall, l)), l, true);
                    break;
                }
                case "jobshiftend":
                {
                    Sim s = FjsLend(OccupationNames.Medical);
                    if (s.LotCurrent == null || s.LotCurrent.IsWorldLot) throw new McpException("the lent Sim is not on a lot");
                    Lot l = s.LotCurrent;
                    sFjsJob = FjsPut(new MedicalJob(FjsSpec(sFjsLent, OccupationNames.Medical, JobId.Innoculation, l)), l, true, TaskId.Vaccination);
                    FjsSet(sFjsLent, typeof(Occupation), "mCurrentJobLocation", l);
                    break;
                }
                case "jobreselect":
                {
                    Sim s = FjsLend(OccupationNames.Stylist);
                    Lot l = FjsLot(true);
                    sFjsJob = FjsPut(new MedicalJob(FjsSpec(sFjsLent, OccupationNames.Medical, JobId.HouseCall, l)), l, false);
                    FjsSet(sFjsJob, typeof(Job), "bMapTagFirstEnabled", true);  // it was on the map before the player left
                    FjsWorkday();
                    break;
                }
                case "jobontheway":
                {
                    Sim s = FjsHire(OccupationNames.Stylist, 1);
                    Lot l = null;
                    InteractionInstance trip = null;
                    int closed = 0;
                    foreach (Lot x in LotManager.AllLots)  // a bar is closed by day: the farthest empty lot that EA lets him visit now
                    {
                        if (x.IsWorldLot || !x.IsCommunityLot || x == s.LotCurrent || x.GetSimsCount() != 0) continue;
                        trip = VisitCommunityLot.Singleton.CreateInstance(x, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                        if (!trip.Test()) closed++;
                        else if (l == null || (x.Position - s.Position).LengthSqr() > (l.Position - s.Position).LengthSqr()) l = x;
                    }
                    if (l == null) throw new McpException("jobontheway_force: the game refuses " + s.FullName + " the trip to each of " + closed + " empty community lots");
                    sFjsJob = FjsPut(new MedicalJob(FjsSpec(s.Occupation, OccupationNames.Medical, JobId.Innoculation, l)), l, true, TaskId.Vaccination);
                    sFjsLot = l;
                    s.Autonomy.IncrementAutonomyDisabled();
                    sFjsQuiet = s;
                    break;
                }
                case "jobendnote":
                {
                    Sim s = FjsLend(OccupationNames.Medical);
                    Lot l = FjsLot(true, s.LotCurrent);
                    sFjsJob = FjsPut(new MedicalJob(FjsSpec(sFjsLent, OccupationNames.Medical, JobId.Innoculation, l)), l, true, TaskId.Vaccination);
                    break;
                }
                case "jobtaskpay":
                {
                    Sim s = FjsLend(OccupationNames.Stylist);
                    ((FjsVoidFn)FjsFn(typeof(FjsVoidFn), sFjsLent, typeof(Occupation), "RegisterForTaskEvents"))();
                    sFjsListener = FjsGet(sFjsLent, typeof(Occupation), "mTaskEventListener") as Sims3.Gameplay.EventSystem.EventListener;
                    if (sFjsListener == null) throw new McpException("jobtaskpay_force: no listener for tasks");
                    break;
                }
                case "jobcooldown":
                {
                    FjsHire(OccupationNames.Stylist, 1);
                    FjsSet(null, typeof(Occupation), "sChanceToIgnoreCooldown", 1f);
                    FjsSet(sFjsHired.Occupation, typeof(Occupation), "mLastTimeRandomJobsWereSpawned", new DateAndTime(0L));
                    break;
                }
                case "jobxpzero":
                {
                    FjsLend(OccupationNames.Stylist);  // simler90's UpdateXp does nothing for a Sim who is not played
                    FjsSet(sFjsLent, typeof(XpBasedCareer), "mXp", 5f);
                    break;
                }
                case "jobpension":
                {
                    Occupation o = FjsHire(OccupationNames.Stylist, 1).Occupation;
                    FjsSet(o, typeof(ActiveCareer), "mLifetimeEarningsForPensionCalculation", 10000);
                    long hour = SimClock.ConvertToTicks(1f, TimeUnit.Hours);
                    o.mDateHired = new DateAndTime(SimClock.CurrentTicks - hour);
                    o.mDateLeftOccupation = new DateAndTime(SimClock.CurrentTicks - 3 * hour);  // left two hours before the return
                    break;
                }
                case "jobnoticeall":
                {
                    Sim s = FjsLend(OccupationNames.Medical);
                    Lot l = FjsLot(true), m = FjsLot(true, l);
                    FjsPut(new MedicalJob(FjsSpec(sFjsLent, OccupationNames.Medical, JobId.HouseCall, m)), m, true);
                    sFjsJob = FjsPut(new MedicalJob(FjsSpec(sFjsLent, OccupationNames.Medical, JobId.Innoculation, l)), l, true);
                    break;
                }
                case "jobmusic":
                {
                    Sim s = FjsHire(OccupationNames.Stylist, 1);
                    Lot l = FjsLot(true);
                    sFjsJob = FjsPut(new MedicalJob(FjsSpec(s.Occupation, OccupationNames.Medical, JobId.HouseCall, l)), l, false, TaskId.HouseCall);
                    break;
                }
                case "jobbutton":
                {
                    Sim s = FjsHire(OccupationNames.Stylist, 1);
                    Lot l = FjsLot(true);
                    sFjsJob = FjsPut(new MedicalJob(FjsSpec(s.Occupation, OccupationNames.Medical, JobId.HouseCall, l)), l, false);
                    break;
                }
            }
        }

        static void FjsTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFjsSwitch[part];
            switch (sw)
            {
                case "jobtagoffhours":
                {
                    sFjsJob.FinishDayAtWork();  // the end of the shift
                    sFjsBug = !FjsVisible(sFjsJob);
                    sFjsWhat = "the house call is gone from the map at the end of the shift " + sFjsBug;
                    break;
                }
                case "jobshiftend":
                {
                    sFjsJob.FinishDayAtWork();
                    sFjsBug = !FjsVisible(sFjsJob);
                    sFjsWhat = "the job was taken away while the Sim is at work there " + sFjsBug;
                    break;
                }
                case "jobreselect":
                {
                    sFjsLent.OnOwnerBecameSelectable();  // as when the player comes back to this household
                    sFjsBug = !FjsVisible(sFjsJob);
                    sFjsWhat = "the job is still hidden after the return to the household " + sFjsBug;
                    break;
                }
                case "jobontheway":
                {
                    Sim s = sFjsHired;
                    Lot l = sFjsLot;
                    Job job = sFjsJob;
                    if (s.LotCurrent == l) throw new McpException("jobontheway_force: the Sim is there already");
                    s.InteractionQueue.CancelAllInteractions();
                    if (!s.InteractionQueue.AddNext(VisitCommunityLot.Singleton.CreateInstance(l, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw new McpException("jobontheway_force: the queue refuses the trip");
                    sFjsWhat = null;
                    FjsVoidFn end = (FjsVoidFn)FjsFn(typeof(FjsVoidFn), job, typeof(Job), "OnJobTimeout");
                    // a trip that nobody sees is over in no time: the job runs out in the tick in which the trip has started
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 1500 && !s.HasBeenDestroyed && sFjsJob == job; n++)
                        {
                            InteractionInstance now = s.InteractionQueue.GetCurrentInteraction();
                            if (s.LotCurrent == l) { sFjsWhat = "the Sim was there before the trip was seen"; return; }
                            if (now != null && !now.Autonomous && now.GetTargetLot() == l)
                            {
                                end();
                                sFjsBug = s.Occupation == null || s.Occupation.JobCount == 0;
                                sFjsWhat = "the job ran out during the trip " + sFjsBug;
                                return;
                            }
                            Simulator.Sleep(0u);
                        }
                    }));
                    break;
                }
                case "jobendnote":
                {
                    int before = FjsNotes();
                    ((FjsVoidFn)FjsFn(typeof(FjsVoidFn), sFjsJob, typeof(Job), "OnJobTimeout"))();
                    sFjsBug = sFjsLent.JobCount == 0 && FjsNotes() <= before;
                    sFjsWhat = "the started job ended without a word " + sFjsBug;
                    break;
                }
                case "jobtaskpay":
                {
                    Sim idle = null;
                    foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (o.InWorld && o.IsHuman && o.Occupation == null) { idle = o; break; }
                    if (idle == null) throw new McpException("jobtaskpay_force: every Sim has a job");
                    Occupation.SimCompletedTask(idle, TaskId.Fires, null);  // a Sim without a job has put out a fire
                    sFjsBug = FjsGet(sFjsLent, typeof(Occupation), "mTaskEventListener") == null;
                    sFjsWhat = "the career has lost its listener for tasks " + sFjsBug;
                    break;
                }
                case "jobcooldown":
                {
                    FjsVoidFn make = (FjsVoidFn)FjsFn(typeof(FjsVoidFn), sFjsHired.Occupation, typeof(Occupation), "CreateJobsForRandomCustomers");
                    sFjsHired.StartOneShotFunction(delegate { make(); sFjsRan = true; }, GameObject.OneShotFunctionDisposeFlag.OnDispose);
                    sFjsLate = delegate
                    {
                        if (!sFjsRan) throw new McpException("jobcooldown_force: the offers are not made yet");
                        sFjsBug = (float)FjsGet(null, typeof(Occupation), "sChanceToIgnoreCooldown") != 0f;
                        sFjsWhat = "waiting times between jobs are still ignored " + sFjsBug;
                    };
                    break;
                }
                case "jobstars":
                {
                    throw new McpException("no forced repro");
                    break;
                }
                case "jobxpzero":
                {
                    bool drawn = false;
                    CareerManager.CareerPerformanceCallback on = delegate { drawn = true; };
                    CareerManager m = sFjsLent.OwnerDescription.CareerManager;
                    m.CareerPerformanceChanged += on;
                    try { ((XpBasedCareer)sFjsLent).UpdateXp(-100000f); }
                    finally { m.CareerPerformanceChanged -= on; }
                    sFjsBug = !drawn;
                    sFjsWhat = "experience 5 is now " + FjsGet(sFjsLent, typeof(XpBasedCareer), "mXp") + ", the bar still shows the old experience " + sFjsBug;
                    break;
                }
                case "jobpension":
                {
                    int pay = sFjsHired.Occupation.PensionAmount();
                    sFjsBug = pay < 0;
                    sFjsWhat = "the pension on offer is below zero " + sFjsBug;
                    break;
                }
                case "jobnoticeall":
                {
                    ((FjsVoidFn)FjsFn(typeof(FjsVoidFn), sFjsJob, typeof(Job), "ShowJobAvailableTns"))();
                    sFjsBug = FjsGet(sFjsJob, typeof(Job), "mNewJobNotification") == null;
                    sFjsWhat = "the second job of the day came without a word " + sFjsBug;
                    break;
                }
                case "jobmusic":
                {
                    sFjsJob.PersistPostLoad();  // as after a load
                    bool hears = false;
                    Delegate d = FjsGet(null, typeof(CameraController), "OnCameraMapViewEnabledCallback") as Delegate;
                    if (d != null) foreach (Delegate h in d.GetInvocationList()) if (ReferenceEquals(h.Target, sFjsJob)) { hears = true; CameraController.OnCameraMapViewEnabledCallback -= (CameraController.CameraMapViewEnabledHandler)h; }
                    sFjsBug = !hears;
                    sFjsWhat = "the job does not hear the map view any more " + sFjsBug;
                    break;
                }
                case "jobbutton":
                {
                    try { ((FjsVoidFn)FjsFn(typeof(FjsVoidFn), sFjsJob, typeof(Job), "PushPerformJob"))(); } catch (NullReferenceException) { sFjsBug = true; }
                    sFjsWhat = "the button ended with a script error " + sFjsBug;
                    break;
                }
            }
        }

        static string FjsRead(int part, out bool bug)
        {
            if (sFjsLate != null) sFjsLate();
            bug = sFjsBug;
            if (sFjsWhat == null) throw new McpException(kFjsSwitch[part] + "_force: the trip has not started yet");
            return sFjsWhat;
        }

        static Sim sFjsQuiet;
        static void FjsUndo()
        {
            if (sFjsQuiet != null && !sFjsQuiet.HasBeenDestroyed) sFjsQuiet.Autonomy.DecrementAutonomyDisabled();
            sFjsQuiet = null;
            if (sFjsListener != null) Sims3.Gameplay.EventSystem.EventTracker.RemoveListener(sFjsListener);
            FjsSet(null, typeof(Occupation), "sChanceToIgnoreCooldown", 0f);
            FjsDropJobs();
            FjsUnlend();
            FjsFire();
            sFjsListener = null; sFjsLate = null; sFjsRan = false; sFjsJob = null; sFjsWhat = null; sFjsBug = false;
            sFjsSet = false; sFjsBase = null;
        }
    }
}
