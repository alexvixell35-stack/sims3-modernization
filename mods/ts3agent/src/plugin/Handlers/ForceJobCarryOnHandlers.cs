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
    // doctorcarryon has more: marks (what counts as an order of the player), plans (the same at the end of the job) and way_setup, way
    // (the whole way to the job and back). doctorcarryon and stylistcarryon have pushed (a reaction in the middle of our step).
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

        // EA's own reaction to a strange Sim, as EA makes it (not autonomous, level High) or, for the other cases, with what a click in the
        // pie menu (flag and level) or the home button (level only) gives an order. Only the marks matter: it is taken back before it runs.
        static InteractionInstance FcyQueue(Sim s, Sim other, string kind)
        {
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(OccultFrankenstein.FrankensteinReaction.Singleton, other), s, new InteractionPriority(kind == "reaction" ? InteractionPriorityLevel.High : InteractionPriorityLevel.UserDirected),
                AutonomySearchType.None, kind == "click" ? InteractionFlags.UserDirected : InteractionFlags.None);
            InteractionInstance i = OccultFrankenstein.FrankensteinReaction.Singleton.CreateInstanceFromParameters(ref p);
            if (!s.InteractionQueue.Add(i) || !s.InteractionQueue.HasInteraction(i)) throw new McpException("EA's queue refused the " + kind);
            if (i.Autonomous || i.GetInteractionParameters().UserDirected != (kind == "click")) throw new McpException("the " + kind + " has the wrong marks");
            return i;
        }

        static bool FcyTakes()
        {
            foreach (InteractionInstance i in sFcyHired.InteractionQueue.InteractionList)
            {
                Sims3.Gameplay.Socializing.SocialInteractionA.Definition d = i.InteractionDefinition as Sims3.Gameplay.Socializing.SocialInteractionA.Definition;
                if (d != null && d.ActionKey == "Vaccinate" && !i.Autonomous) return true;
            }
            return false;
        }

        static void FcyEmpty(Sim s)
        {
            foreach (InteractionInstance i in new List<InteractionInstance>(s.InteractionQueue.InteractionList)) s.InteractionQueue.RemoveInteractionByRef(i);
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (!i.Autonomous) throw new McpException("the queue of the test Sim did not get empty: " + i.GetType().Name);
        }

        // op marks, kind reaction|click|home (after op setup): one look with that in the queue of the doctor, one look after it is gone.
        static object FcyMarks(string kind)
        {
            Sim s = sFcyHired;
            FcyEmpty(s);
            InteractionInstance i = FcyQueue(s, sFcySims[0], kind);
            FcyOurs("CryStep", s);
            bool during = FcyTakes();
            s.InteractionQueue.RemoveInteractionByRef(i);
            if (s.InteractionQueue.HasInteraction(i)) throw new McpException("the " + kind + " could not be taken back");
            FcyOurs("CryStep", s);
            bool after = FcyTakes(), good = !during && after == (kind == "reaction");
            FcyEmpty(s);
            Dictionary<string, object> r = Util.Obj();
            bool on = ModOn("doctorcarryon") == true;
            r["line"] = "doctorcarryon marks (switch " + (on ? "on" : "off") + "): " + kind + " in the queue, flag UserDirected " + (kind == "click") + ", level " + (kind == "reaction" ? "High" : "UserDirected") + "; takes the patient during it " + during + ", after it " + after
                + "; verdict: " + (!on ? "NOBUG" : good ? "FIXED" : "BROKEN");
            return r;
        }

        // What the fix itself has put in the queue of the test Sim: the next patient, or the trip back to the job.
        static InteractionInstance FcyStepOf(int part)
        {
            foreach (InteractionInstance i in sFcyHired.InteractionQueue.InteractionList)
                if (!i.Autonomous && (part == 0 ? i.Target is Sim && i.InteractionDefinition is Sims3.Gameplay.Socializing.SocialInteractionA.Definition : i.GetTargetLot() == FcySpecLot())) return i;
            return null;
        }

        // op pushed, kind reaction|click|cancel (after op setup), for the next patient (doctor) and the way back (stylist): the fix has added
        // its step, and then that comes. In one command nothing runs yet, so it is added behind the step: EA's queue takes the step off by
        // the same method as in the game, where the reaction comes behind the running step. Only a reaction may lead to a new step.
        static object FcyPushed(int part, string kind)
        {
            string sw = kFcySwitch[part];
            Sim s = sFcyHired, other = part == 0 ? sFcySims[0] : FcyPick(s);
            if (ModOn(sw) != true) throw new McpException("pushed needs the switch on");
            FcyEmpty(s);
            FcyOurs("CryStep", s);
            if (part != 0) FcyOurs("CryStep", s);  // the first look only sees that he has left
            InteractionInstance mine = FcyStepOf(part);
            if (mine == null) throw new McpException("pushed: the fix added no step");
            InteractionInstance by = null;
            if (kind == "cancel") s.InteractionQueue.CancelInteraction(mine.Id);  // what a click on the picture in the queue does
            else by = FcyQueue(s, other, kind);
            ExitReason want = kind == "cancel" ? ExitReason.UserCanceled : ExitReason.HigherPriorityNext;
            if (!mine.Cancelled || mine.CancelledReason != want || s.InteractionQueue.HasInteraction(mine)) throw new McpException("pushed: the step is not off the queue: cancelled " + mine.Cancelled + ", reason " + mine.CancelledReason + ", in the queue " + s.InteractionQueue.HasInteraction(mine));
            FcyOurs("CryStep", s);
            bool during = FcyStepOf(part) != null;
            if (by != null) s.InteractionQueue.RemoveInteractionByRef(by);
            if (by != null && s.InteractionQueue.HasInteraction(by)) throw new McpException("the " + kind + " could not be taken back");
            FcyOurs("CryStep", s);
            bool after = FcyStepOf(part) != null, good = !during && after == (kind == "reaction");
            FcyEmpty(s);
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " pushed (switch on): the " + (part == 0 ? "patient" : "way back") + " was in the queue, then " + kind + ", taken off for " + want + "; a new step at once " + during + ", at the look after it " + after + "; verdict: " + (good ? "FIXED" : "BROKEN");
            return r;
        }

        static bool FcyPlans(Sim s)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod("CryPlans", BindingFlags.Static | BindingFlags.Public) : null;
                if (m != null) return (bool)m.Invoke(null, new object[] { s });
            }
            throw new McpException("ts3fixes has no CryPlans");
        }

        // op plans (after op setup): what the end of the job asks before it sends the doctor back to work. Our own step behind a reaction,
        // and a reaction behind another one, are no plans of the player; a click behind a reaction is.
        static object FcyPlansRead()
        {
            Sim s = sFcyHired;
            if (ModOn("doctorcarryon") != true) throw new McpException("plans needs the switch on");
            FcyEmpty(s);
            FcyOurs("CryStep", s);
            InteractionInstance mine = FcyStepOf(0);
            if (mine == null) throw new McpException("plans: the fix added no step");
            InteractionInstance first = OccultFrankenstein.FrankensteinReaction.Singleton.CreateInstance(sFcySims[0], s, new InteractionPriority(InteractionPriorityLevel.High), false, true);
            bool added = s.InteractionQueue.AddNext(first);
            List<InteractionInstance> q = new List<InteractionInstance>(s.InteractionQueue.InteractionList);
            if (!added || q.IndexOf(first) < 0 || q.IndexOf(mine) < q.IndexOf(first)) throw new McpException("plans: the reaction is not in front of our step");
            bool own = FcyPlans(s);
            FcyQueue(s, sFcySims[0], "reaction");
            bool reaction = FcyPlans(s);
            InteractionInstance click = FcyQueue(s, sFcySims[0], "click");
            if (s.InteractionQueue.GetCurrentInteraction() == click) throw new McpException("plans: the click is not behind the reaction");
            bool order = FcyPlans(s);
            FcyEmpty(s);
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "doctorcarryon plans (switch on): plans of the player: our own step " + own + ", a reaction " + reaction + ", a click " + order + "; verdict: " + (!own && !reaction && order ? "FIXED" : "BROKEN");
            return r;
        }

        // The whole way: the player's own click on the map tag, EA sets the job up, EA's walk to the front door, the first patient; then
        // the doctor is put outside of the lot (a break), and goes back by himself to the next patient. One look a minute, by an alarm.
        static AlarmHandle sFcyWayAlarm = AlarmHandle.kInvalidHandle;
        static Lot sFcyWayLot;
        static Vector3 sFcyOutside;
        static int sFcyLeg, sFcyOnLot, sFcyTripOnLot, sFcyIdle, sFcyLooks;
        static string sFcyWayEnd, sFcyWayNote;
        // It is a working hour of this doctor now and for the next hours: the fix sends nobody back to a job after work. Undo puts it back.
        static CareerLevel sFcyShift;
        static object sFcyShiftDays, sFcyShiftStart, sFcyShiftLength;
        static void FcyShift(Career c)
        {
            Type t = typeof(CareerLevel);
            DateAndTime now = SimClock.CurrentTime();
            sFcyShift = c.CurLevel;
            sFcyShiftDays = FcyGet(sFcyShift, t, "DaysToWork"); sFcyShiftStart = FcyGet(sFcyShift, t, "StartTime"); sFcyShiftLength = FcyGet(sFcyShift, t, "DayLength");
            FcySet(sFcyShift, t, "DaysToWork", (DaysOfTheWeek)sFcyShiftDays | now.DayOfWeek);
            FcySet(sFcyShift, t, "StartTime", (float)Math.Max(0, (int)now.Hour - 1));
            FcySet(sFcyShift, t, "DayLength", 10f);
            FcySet(c, typeof(Occupation), "mWhenCurLevelStarted", new DateAndTime(now.Ticks - SimClock.ConvertToTicks(72f, TimeUnit.Hours)));
            if (!c.IsWorkHour(now)) throw new McpException("no working hours: now " + now.DayOfWeek + " " + now.Hour + ", work " + c.DaysOfWeekToWork + " " + c.StartTime + " to " + c.FinishTime + ", day off " + c.IsDayOff);
        }

        static void FcyUnshift()
        {
            if (sFcyShift == null) return;
            Type t = typeof(CareerLevel);
            FcySet(sFcyShift, t, "DaysToWork", sFcyShiftDays); FcySet(sFcyShift, t, "StartTime", sFcyShiftStart); FcySet(sFcyShift, t, "DayLength", sFcyShiftLength);
            sFcyShift = null;
        }

        static void FcyWayStart(Dictionary<string, object> r)
        {
            if (ModOn("doctorcarryon") != true) throw new McpException("the way needs the switch on");
            Sim s = FcyHire(OccupationNames.Medical, 1);
            FcyShift((Career)s.Occupation);
            sFcySims[0] = FcyPick(s);
            Lot best = null;
            float near = float.MaxValue;
            foreach (Lot l in LotManager.AllLots)
            {
                GreyedOutTooltipCallback why = null;
                if (l.IsWorldLot || !l.IsCommunityLot || l.IsDivingLot || l == s.LotCurrent || l.FindFrontDoor() == null || !VisitCommunityLot.SharedVisitVenueTests(s, l, ref why)) continue;
                float d = (l.Position - s.Position).Length();
                if (d < near) { near = d; best = l; }
            }
            if (best == null) throw new McpException("no open community lot with a front door");
            sFcyWayLot = best;
            sFcyJob = FcyPut(new MedicalJob(FcySpec(s.Occupation, OccupationNames.Medical, JobId.Innoculation, best)), best, true);  // accepted, not set up
            s.Motives.MaxEverything();
            FcyEmpty(s);
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(GoToOccupationJobLocation.Singleton, best), s, new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None, InteractionFlags.UserDirected);
            GreyedOutTooltipCallback no = null;
            InteractionTestResult t = GoToOccupationJobLocation.Singleton.Test(ref p, ref no);
            if (!InteractionDefinitionUtilities.IsPass(t)) throw new McpException("EA refuses the way to the job: " + t);
            if (!s.InteractionQueue.Add(((InteractionDefinition)GoToOccupationJobLocation.Singleton).CreateInstanceFromParameters(ref p))) throw new McpException("EA's queue refused the way to the job");
            sFcyOutside = s.Position;
            sFcyLeg = 1;
            sFcyOnLot = sFcyTripOnLot = sFcyIdle = sFcyLooks = 0;
            sFcyWayEnd = null; sFcyWayNote = "";
            sFcyWayAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, FcyWayLook, 1f, TimeUnit.Minutes, "Ts3Agent.doctorway", AlarmType.NeverPersisted, null);
            r["lot"] = best.Name; r["distance"] = near; r["on_lot_before"] = s.LotCurrent == best;
        }

        static void FcyWayLook()
        {
            if (sFcyWayEnd != null) return;
            try
            {
                Sim s = sFcyHired;
                if (s == null || s.HasBeenDestroyed) { sFcyWayEnd = "NOBUG (the doctor is gone)"; return; }
                sFcyLooks++;
                VaccinationSessionSituation v = VaccinationSessionSituation.GetVaccinationSessionSituation(s);
                bool on = s.LotCurrent == sFcyWayLot, trip = false, ordered = false;
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                {
                    if (i.Autonomous) continue;
                    ordered = true;
                    if (i is ITakeSimToWorkLocation && i.Target == sFcyWayLot) trip = true;
                }
                if (on) { sFcyOnLot++; if (trip) sFcyTripOnLot++; }
                else if (sFcyLeg == 1) sFcyOutside = s.Position;
                if (on && v != null)  // a patient waits, whoever else comes
                {
                    Sim p = sFcySims[0];
                    if (p.LotCurrent != sFcyWayLot) p.SetPosition(sFcyWayLot.GetEntraceTargetPoint());
                    if (!v.IsInSeekersList(p)) v.AddVaccinationSeeker(p);
                }
                FcyOurs("CryStep", s);
                if (!on || v == null) return;
                if (FcyTakes())
                {
                    sFcyWayNote += " leg " + sFcyLeg + ": looks on the lot " + sFcyOnLot + ", of these with the walk still in the queue " + sFcyTripOnLot + ", then the patient is taken True;";
                    // the case of leg 1 is one look with the player's walk in the queue; of leg 2 two looks with our own
                    if (sFcyTripOnLot < sFcyLeg) { sFcyWayEnd = "NOBUG (the walk had ended too early, leg " + sFcyLeg + " proves nothing)"; return; }
                    if (sFcyLeg == 2) { sFcyWayEnd = "FIXED"; return; }
                    FcyEmpty(s);
                    Vector3 at, fwd;
                    if (!GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(sFcyOutside), out at, out fwd)) { sFcyWayEnd = "NOBUG (no place outside)"; return; }
                    s.SetPosition(at);
                    sFcyLeg = 2;
                    sFcyOnLot = sFcyTripOnLot = sFcyIdle = 0;
                    return;
                }
                if (!v.VaccinatorArrived || ordered || trip) return;
                if (++sFcyIdle < 5) return;
                sFcyWayNote += " leg " + sFcyLeg + ": looks on the lot " + sFcyOnLot + ", of these with the walk still in the queue " + sFcyTripOnLot + ", then the patient is taken False;";
                sFcyWayEnd = "BROKEN";
            }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception e) { sFcyWayEnd = "NOBUG (" + e.GetType().Name + ": " + e.Message + ")"; }
        }

        static object FcyWayRead()
        {
            Sim s = sFcyHired;
            Dictionary<string, object> r = Util.Obj();
            r["finished"] = sFcyWayEnd != null;
            string q = "";
            if (s != null && !s.HasBeenDestroyed) foreach (InteractionInstance i in s.InteractionQueue.InteractionList) q += " " + i.GetType().Name + (i.Autonomous ? " by himself" : i.GetInteractionParameters().UserDirected ? " clicked" : " " + i.GetPriority().Level);
            r["line"] = "doctorcarryon way (switch " + (ModOn("doctorcarryon") == true ? "on" : "off") + "):" + sFcyWayNote + " leg " + sFcyLeg + ", looks " + sFcyLooks + ", on the lot " + (s != null && !s.HasBeenDestroyed && s.LotCurrent == sFcyWayLot)
                + ", job set up " + (sFcyJob != null && sFcyJob.HasBeenSetup) + ", working hours " + (s != null && !s.HasBeenDestroyed && s.Occupation != null && s.Occupation.IsWorkHour(SimClock.CurrentTime())) + ", situation " + (s != null && !s.HasBeenDestroyed && VaccinationSessionSituation.GetVaccinationSessionSituation(s) != null) + ", queue:" + q + "; verdict: " + (sFcyWayEnd ?? "NOT YET");
            return r;
        }

        static object FcyRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcySwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcyUndo(); sFcySet = true; FcySetup(part, r); return r; }
            if (part == 0 && op == "way_setup") { FcyUndo(); sFcySet = true; FcyWayStart(r); return r; }
            if (part == 0 && op == "way") return FcyWayRead();
            if (part == 0 && op == "marks" && sFcySet) return FcyMarks(a.Str("kind", "reaction"));
            if ((part == 0 || part == 2) && op == "pushed" && sFcySet) return FcyPushed(part, a.Str("kind", "reaction"));
            if (part == 0 && op == "plans" && sFcySet) return FcyPlansRead();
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
            if (sFcyWayAlarm != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(sFcyWayAlarm);
            sFcyWayAlarm = AlarmHandle.kInvalidHandle;
            if (sFcyWayLot != null && sFcyJob != null && sFcyJob.HasBeenSetup) sFcyJob.Cleanup();  // EA set this one up: its situation, music and callbacks
            FcyUnshift();
            sFcyWayLot = null; sFcyWayEnd = null; sFcyWayNote = null;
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
