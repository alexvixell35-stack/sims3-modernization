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
using Sims3.Gameplay.ActiveCareer;
using Sims3.Gameplay.Situations;

namespace Ts3Agent
{
    // Forced repros for docs/9203 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test Sim is an NPC without a job who becomes a doctor or a stylist; undo ends the job.
    public static partial class Handlers
    {
        static void RegisterForceJobCarryOn()
        {
            Dispatcher.Register("doctorcarryon_force", delegate (Args a) { return FcyRun(a, 0); });
            Dispatcher.Register("filmcarryon_force", delegate (Args a) { return FcyRun(a, 1); });
            Dispatcher.Register("stylistcarryon_force", delegate (Args a) { return FcyRun(a, 2); });
            Dispatcher.Register("jobfrommap_force", delegate (Args a) { return FcyRun(a, 3); });
        }

        static readonly string[] kFcySwitch = { "doctorcarryon", "filmcarryon", "stylistcarryon", "jobfrommap" };
        static readonly int[] kFcyWould = { 79180, 79183, 79186, 79189 };
        const BindingFlags kFcyAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFcyBase;
        static bool sFcySet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FcyPick(params Sim[] not)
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
        static T FcyObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFcyMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFcyMade = new List<GameObject>();
        delegate void FcyVoidFn();
        static object FcyGet(object o, Type t, string f) { return t.GetField(f, kFcyAll).GetValue(o); }
        static void FcySet(object o, Type t, string f, object v) { t.GetField(f, kFcyAll).SetValue(o, v); }
        static Delegate FcyFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFcyAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FcyMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFcyAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // An idle NPC without a job who takes this active career for the test; undo ends it.
        static Sim sFcyHired;
        static Sim FcyHire(Sims3.Gameplay.Careers.OccupationNames career, int level)
        {
            Sim s = null;
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (c != null && !c.HasBeenDestroyed && c.InWorld && c.IsHuman && !c.IsSelectable && c.SimDescription.YoungAdultOrAbove && !c.SimDescription.Elder && !c.SimDescription.IsPregnant && !c.SimDescription.IsGhost && !c.SimDescription.IsRobot
                    && !c.SimDescription.IsMummy && c.Service == null && c.SimDescription.AssignedRole == null && c.Occupation == null && c.SimDescription.CareerManager.School == null && c.LotCurrent != null && !c.LotCurrent.IsWorldLot && c.Household != null && c.Parent == null)
                { s = c; if (!c.IsSleeping && c.Autonomy.SituationComponent.Situations.Count == 0) break; }  // a party or a visit gives orders
            if (s == null) throw new McpException("no idle NPC without a job on a lot");
            s.InteractionQueue.CancelAllInteractions();
            Sims3.Gameplay.Careers.CareerLocation at = null;
            if (Sims3.Gameplay.Careers.Occupation.GetOccupationType(career) == Sims3.Gameplay.Careers.OccupationType.Rabbithole)
            {
                at = Sims3.Gameplay.Careers.Career.FindClosestCareerLocation(s, career);
                if (at == null) throw new McpException("this town has no place of work for " + career);
            }
            if (!s.AcquireOccupation(new Sims3.Gameplay.Careers.AcquireOccupationParameters(career, at, false, true)) || s.Occupation == null || s.Occupation.Guid != career) throw new McpException("the game refused the career " + career);
            sFcyHired = s;
            for (int i = 1; i < level && s.Occupation.Level < level; i++) s.Occupation.PromoteSim();
            return s;
        }

        static void FcyFire()
        {
            Sim s = sFcyHired;
            sFcyHired = null;
            if (s == null || s.HasBeenDestroyed || s.Occupation == null) return;
            s.InteractionQueue.CancelAllInteractions();
            FcySet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mJobs", null);  // made by hand for the test
            FcySet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mCurrentJobLocation", null);
            s.Occupation.LeaveJob(Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug);
        }

        // Books a job of the hired Sim by hand; with a task it counts as set up.
        static void FcyBook(Sims3.Gameplay.Careers.Job job, Lot lot, params Sims3.Gameplay.Careers.TaskId[] tasks)
        {
            Type o = typeof(Sims3.Gameplay.Careers.Occupation), j = typeof(Sims3.Gameplay.Careers.Job);
            Dictionary<Lot, Sims3.Gameplay.Careers.Job> jobs = (Dictionary<Lot, Sims3.Gameplay.Careers.Job>)FcyGet(sFcyHired.Occupation, o, "mJobs");
            if (jobs == null) { jobs = new Dictionary<Lot, Sims3.Gameplay.Careers.Job>(); FcySet(sFcyHired.Occupation, o, "mJobs", jobs); }
            jobs[lot] = job;
            if (tasks.Length == 0) return;
            FcySet(job, j, "mTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
            FcySet(job, j, "mPendingTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
        }
        // An adult of the player's household has this career for the test; undo gives back what that Sim had.
        static Sims3.Gameplay.Careers.Occupation sFcyLent, sFcyHad;
        static Sim FcyLend(Sims3.Gameplay.Careers.OccupationNames career)
        {
            Sims3.Gameplay.Careers.Occupation o = Sims3.Gameplay.Careers.CareerManager.GetStaticOccupation(career);
            if (o == null) throw new McpException("the career " + career + " is not in this game");
            foreach (Sim s in Household.ActiveHousehold.Sims)
            {
                if (!s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsVisuallyPregnant) continue;
                sFcyHad = s.Occupation;
                sFcyLent = o.Clone();
                sFcyLent.OwnerDescription = s.SimDescription;
                Sims3.Gameplay.Careers.Career c = sFcyLent as Sims3.Gameplay.Careers.Career;
                if (c != null) FcySet(c, typeof(Sims3.Gameplay.Careers.Career), "mCurLevel", c.CareerLevels["Base"][1]);
                FcySet(s.CareerManager, typeof(Sims3.Gameplay.Careers.CareerManager), "mJob", sFcyLent);
                return s;
            }
            throw new McpException("the household has no adult");
        }

        static void FcyUnlend()
        {
            Sims3.Gameplay.Careers.Occupation o = sFcyLent;
            sFcyLent = null;
            if (o == null) return;
            Type t = typeof(Sims3.Gameplay.Careers.Occupation);
            Sims3.Gameplay.EventSystem.EventListener l = FcyGet(o, t, "mTaskEventListener") as Sims3.Gameplay.EventSystem.EventListener;
            if (l != null) Sims3.Gameplay.EventSystem.EventTracker.RemoveListener(l);
            FcySet(o, t, "mCurrentJobLocation", null);
            FcySet(o, t, "mJobs", null);
            foreach (string f in new string[] { "mRegularWorkDayGoToWorkHandle", "mRegularWorkDayTwoHoursBeforeStartHandle", "mRegularWorkDayStartHandle", "mRegularWorkDayEndHandle" }) Sims3.Gameplay.Utilities.AlarmManager.Global.RemoveAlarm((Sims3.Gameplay.Utilities.AlarmHandle)FcyGet(o, t, f));
            FcySet(o.OwnerDescription.CareerManager, typeof(Sims3.Gameplay.Careers.CareerManager), "mJob", sFcyHad);
            sFcyHad = null;
        }

        // A job made by hand on this lot; it is on the map, and with a task it counts as set up.
        static readonly List<Sims3.Gameplay.Careers.Job> sFcyJobs = new List<Sims3.Gameplay.Careers.Job>();
        static Sims3.Gameplay.Careers.JobCreationSpec FcySpec(Sims3.Gameplay.Careers.Occupation o, Sims3.Gameplay.Careers.OccupationNames data, Sims3.Gameplay.Careers.JobId id, Lot lot)
        {
            Sims3.Gameplay.Careers.JobCreationSpec spec = new Sims3.Gameplay.Careers.JobCreationSpec(data, id);
            spec.mOccupation = o;
            spec.mLot = lot;
            spec.mHoursAvailable = 4;
            return spec;
        }

        static T FcyPut<T>(T job, Lot lot, bool visible, params Sims3.Gameplay.Careers.TaskId[] tasks) where T : Sims3.Gameplay.Careers.Job
        {
            Type o = typeof(Sims3.Gameplay.Careers.Occupation), j = typeof(Sims3.Gameplay.Careers.Job);
            Dictionary<Lot, Sims3.Gameplay.Careers.Job> jobs = (Dictionary<Lot, Sims3.Gameplay.Careers.Job>)FcyGet(job.Occupation, o, "mJobs");
            if (jobs == null) { jobs = new Dictionary<Lot, Sims3.Gameplay.Careers.Job>(); FcySet(job.Occupation, o, "mJobs", jobs); }
            jobs[lot] = job;
            sFcyJobs.Add(job);
            FcySet(job, j, "bMapTagEnabled", visible);
            FcySet(job, j, "bMapTagFirstEnabled", visible);
            if (tasks.Length == 0) return job;
            FcySet(job, j, "mTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
            FcySet(job, j, "mPendingTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
            return job;
        }

        static bool FcyVisible(Sims3.Gameplay.Careers.Job job) { return (bool)FcyGet(job, typeof(Sims3.Gameplay.Careers.Job), "bMapTagEnabled"); }

        static void FcyDropJobs()
        {
            Type j = typeof(Sims3.Gameplay.Careers.Job);
            foreach (Sims3.Gameplay.Careers.Job job in sFcyJobs)
            {
                Sims3.Gameplay.Utilities.AlarmManager.Global.RemoveAlarm((Sims3.Gameplay.Utilities.AlarmHandle)FcyGet(job, j, "mTimeoutAlarmHandle"));
                job.CloseNewJobNotification();
            }
            sFcyJobs.Clear();
        }

        static Lot FcyLot(bool home, params Lot[] not)
        {
            foreach (Lot l in LotManager.AllLots)
                if (!l.IsWorldLot && Array.IndexOf(not, l) < 0 && l.GetSimsCount() == 0 && (home ? l.IsResidentialLot && l.Household != null && !l.Household.IsActive : l.IsCommunityLot)) return l;
            throw new McpException(home ? "no empty home of another household" : "no empty community lot");
        }

        // The messages on the screen right now.
        static int FcyNotes()
        {
            System.Collections.IDictionary d = FcyGet(Sims3.UI.NotificationManager.Instance, typeof(Sims3.UI.NotificationManager), "mNotifications") as System.Collections.IDictionary;
            int n = 0;
            foreach (System.Collections.ICollection c in d.Values) n += c.Count;
            return n;
        }
        static readonly Sim[] sFcySims = new Sim[1];
        static Job sFcyJob;
        static VaccinationSessionSituation sFcyClinic;
        static bool sFcyBug;
        static string sFcyWhat;
        static Lot FcySpecLot() { return ((JobCreationSpec)FcyGet(sFcyJob, typeof(Job), "Specification")).mLot; }

        // Runs the method of ts3fixes that an alarm runs every minute for the played household.
        static void FcyOurs(string method, params object[] args)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(method, BindingFlags.Static | BindingFlags.Public) : null;
                if (m != null) { m.Invoke(null, args); return; }
            }
            throw new McpException("ts3fixes has no " + method);
        }

        static object FcyRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcySwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcyUndo(); sFcySet = true; FcySetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFcySet; FcyUndo(); return r; }
            if (!sFcySet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 79191) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFcyBase = (int[])c.Clone(); FcyTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFcyBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFcyWould[part];
            int would = c[ws] - sFcyBase[ws], fixd = c[ws + 1] - sFcyBase[ws + 1], err = c[ws + 2] - sFcyBase[ws + 2];
            bool bug;
            string detail = FcyRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // This weekday is a working day of the career for the test, and it began days ago (EA gives the day of the start off).
        static ActiveCareerLevelStaticData sFcyLevel;
        static DaysOfTheWeek sFcyDays;
        static void FcyWorkday(ActiveCareer c)
        {
            DateAndTime now = SimClock.CurrentTime();
            FcySet(c, typeof(Occupation), "mWhenCurLevelStarted", new DateAndTime(now.Ticks - SimClock.ConvertToTicks(72f, TimeUnit.Hours)));
            sFcyLevel = c.GetCurrentLevelStaticDataForActiveCareer();
            if (sFcyLevel == null) throw new McpException("no level data of this career");
            sFcyDays = sFcyLevel.DaysToWork;
            FcySet(sFcyLevel, typeof(ActiveCareerLevelStaticData), "DaysToWork", sFcyDays | now.DayOfWeek);
            if (c.IsDayOff || !c.IsWorkHour(now)) throw new McpException("no working hours: now " + now.DayOfWeek + " " + now.Hour + ", work " + c.DaysOfWeekToWork + " " + c.StartTime + " to " + c.FinishTime + ", day off " + c.IsDayOff);
        }

        static void FcySetup(int part, Dictionary<string, object> r)
        {
            string sw = kFcySwitch[part];
            switch (sw)
            {
                case "doctorcarryon":
                {
                    Sim s = FcyHire(OccupationNames.Medical, 1);
                    Lot l = s.LotCurrent;
                    sFcyJob = FcyPut(new MedicalJob(FcySpec(s.Occupation, OccupationNames.Medical, JobId.Innoculation, l)), l, true, TaskId.Vaccination);
                    FcySet(s.Occupation, typeof(Occupation), "mCurrentJobLocation", l);
                    sFcySims[0] = FcyPick(s);
                    sFcySims[0].SetPosition(s.Position + 2f * s.ForwardVector);
                    s.Motives.MaxEverything();
                    sFcyClinic = VaccinationSessionSituation.Create(s, l);
                    sFcyClinic.SetVaccinatorArrived();
                    sFcyClinic.AddVaccinationSeeker(sFcySims[0]);
                    s.InteractionQueue.CancelAllInteractions();
                    break;
                }
                case "stylistcarryon":
                {
                    Sim s = FcyHire(OccupationNames.Stylist, 3);
                    FcyWorkday((ActiveCareer)s.Occupation);
                    Lot l = FcyLot(true, s.LotCurrent);
                    JobCreationSpec spec = FcySpec(s.Occupation, OccupationNames.Medical, JobId.HouseCall, l);  // sends to a home as Stylist.Makeover (internal) does; other ids of MedicalJob send to a rabbit hole
                    spec.mJobDestinationType = JobDestinaitonType.Residential;
                    sFcyJob = FcyPut(new MedicalJob(spec), l, true, TaskId.Hairstyle);
                    FcySet(s.Occupation, typeof(Occupation), "mCurrentJobLocation", l);
                    s.Motives.MaxEverything();
                    s.SetObjectToReset();  // an order that is still being cancelled would count as the player's
                    break;
                }
            }
        }

        static void FcyTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFcySwitch[part];
            switch (sw)
            {
                case "doctorcarryon":
                {
                    FcyOurs("CryStep", sFcyHired);  // the look that comes every minute
                    bool goes = false;
                    foreach (InteractionInstance i in sFcyHired.InteractionQueue.InteractionList) if (i.Target is Sim) goes = true;
                    sFcyBug = !goes;
                    sFcyWhat = "the doctor stands idle while a patient waits " + sFcyBug;
                    break;
                }
                case "filmcarryon":
                {
                    throw new McpException("no forced repro");
                    break;
                }
                case "stylistcarryon":
                {
                    FcyOurs("CryStep", sFcyHired);  // the stylist has left the client for a break
                    FcyOurs("CryStep", sFcyHired);  // a minute later the break is over
                    bool goes = false;
                    foreach (InteractionInstance i in sFcyHired.InteractionQueue.InteractionList) if (i.GetTargetLot() == FcySpecLot()) goes = true;
                    sFcyBug = !goes;
                    sFcyWhat = "the stylist does not go back to the client " + sFcyBug + " (working hours " + sFcyHired.Occupation.IsWorkHour(SimClock.CurrentTime()) + ", need " + sFcyHired.Motives.InMotiveDistress + ", asleep " + sFcyHired.IsSleeping + ", too late to visit " + VisitSituation.IsTooLateToVisit() + ", queue:";
                    foreach (InteractionInstance i in sFcyHired.InteractionQueue.InteractionList) sFcyWhat += " " + i.GetType().Name + (i.Autonomous ? " by himself" : " ordered");
                    sFcyWhat += ")";
                    break;
                }
                case "jobfrommap":
                {
                    throw new McpException("no forced repro");
                    break;
                }
            }
        }

        static string FcyRead(int part, out bool bug)
        {
            bug = sFcyBug;
            return sFcyWhat;
        }

        static void FcyUndo()
        {
            if (sFcyClinic != null && !sFcyClinic.SituationExited) sFcyClinic.Exit();
            FcyDropJobs();
            if (sFcyLevel != null) FcySet(sFcyLevel, typeof(ActiveCareerLevelStaticData), "DaysToWork", sFcyDays);
            sFcyLevel = null;
            FcyFire();
            sFcySims[0] = null; sFcyClinic = null; sFcyJob = null; sFcyWhat = null; sFcyBug = false;
            sFcySet = false; sFcyBase = null;
        }
    }
}
