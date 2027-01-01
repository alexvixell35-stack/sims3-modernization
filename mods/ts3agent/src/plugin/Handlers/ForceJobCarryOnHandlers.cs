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
    // (the whole way to the job and back). doctorcarryon and stylistcarryon have pushed (a reaction, the player's click or something else
    // ends our step) and missed (three steps in a row come to nothing); doctorcarryon has far (a patient who is not on the lot).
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
        static readonly Sim[] sFcySims = new Sim[2];  // the patients; only the first one is waiting
        static readonly List<Sim> sFcyStill = new List<Sim>();  // no free will during the test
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

        // The set-up is a moment old: the needs have gone down, and passers-by may ask for a vaccination too. Everything the fix looks at is put
        // right again in the same command; what it does not put right is named by FcyWhy.
        static void FcyFresh(int part, bool both)
        {
            Sim s = sFcyHired;
            s.Motives.MaxEverything();
            FcyAhead(0f);
            if (part == 0)
            {
                List<Sim> seekers = (List<Sim>)FcyGet(sFcyClinic, typeof(VaccinationSessionSituation), "mVaccinationSeekers");
                if (seekers != null) foreach (Sim o in new List<Sim>(seekers)) if (o != sFcySims[0]) sFcyClinic.RemoveVaccinationSeeker(o);
                sFcyClinic.AddVaccinationSeeker(sFcySims[0]);
                if (both) sFcyClinic.AddVaccinationSeeker(sFcySims[1]);
            }
            FcyEmpty(s);
        }

        // The patients of a test with two of them are where the fix looks: on the lot of the doctor, in the world and awake.
        static void FcyBoth(string op)
        {
            for (int n = 0; n < 2; n++)
            {
                Sim o = sFcySims[n];
                if (o == null || o.HasBeenDestroyed || o.LotCurrent != sFcyHired.LotCurrent || !o.InWorld || o.IsSleeping)
                    throw new McpException(op + ": set-up, patient " + (n + 1) + " is not ready (there " + (o != null && !o.HasBeenDestroyed) + (o == null || o.HasBeenDestroyed ? "" : ", on the lot of the doctor " + (o.LotCurrent == sFcyHired.LotCurrent) + ", in the world " + o.InWorld + ", asleep " + o.IsSleeping) + ")");
            }
        }

        // A free place on this lot, 2 or 3 m from the doctor.
        static void FcyBeside(Sim o, Sim s, Lot l, float turn)
        {
            for (int n = 0; n < 16; n++)
            {
                double a = turn + n * Math.PI / 4;
                float far = n < 8 ? 2f : 3f;
                Vector3 want = s.Position + new Vector3(far * (float)Math.Cos(a), 0f, far * (float)Math.Sin(a)), at, fwd;
                if (!GlobalFunctions.FindGoodLocation(o, new World.FindGoodLocationParams(want), out at, out fwd) || LotManager.GetLotAtPoint(at) != l || (at - s.Position).Length() > 8f) continue;
                o.SetPosition(at);
                return;
            }
            throw new McpException("set-up: no free place on the lot beside the doctor");
        }

        // op ready (after setup, before the step that judges): is the set-up as it was made? A patient who has left the lot is put back beside the
        // doctor, a chore of his own day is taken from the test Sim. Called again until nothing had to be put right.
        static object FcyReady(int part)
        {
            Sim s = sFcyHired;
            string put = "";
            if (part == 0)
                for (int n = 0; n < 2; n++)
                {
                    Sim o = sFcySims[n];
                    if (o == null || o.HasBeenDestroyed) throw new McpException("ready: patient " + (n + 1) + " is gone");
                    if (o.LotCurrent == s.LotCurrent && o.InWorld && !o.IsSleeping) continue;
                    o.InteractionQueue.CancelAllInteractions();
                    o.Posture = o.Standing;
                    FcyBeside(o, s, s.LotCurrent, n == 0 ? 0f : (float)Math.PI);
                    put += " patient " + (n + 1) + " put back;";
                }
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                if (i.Autonomous) continue;
                put += " " + i.GetType().Name + " taken off;";
                if (part == 2) s.SetObjectToReset(); else s.InteractionQueue.CancelAllInteractions();
                break;
            }
            Dictionary<string, object> r = Util.Obj();
            r["ready"] = put.Length == 0;
            r["line"] = "set-up " + (put.Length == 0 ? "ready" : "put right:" + put);
            return r;
        }

        // Why did the fix add no step? All that it asks, by name.
        static string FcyWhy(int part)
        {
            Sim s = sFcyHired;
            InteractionInstance now = s.InteractionQueue.GetCurrentInteraction();
            string w = " (on the lot of the job " + (s.LotCurrent == FcySpecLot()) + ", working hours " + s.Occupation.IsWorkHour(SimClock.CurrentTime()) + " at " + SimClock.CurrentTime().Hour + ", distress " + s.Motives.InMotiveDistress + ", asleep " + s.IsSleeping + ", does now " + (now == null ? "nothing" : now.GetType().FullName);
            GreyedOutTooltipCallback no = null;
            InteractionInstanceParameters p;
            if (part == 0)
            {
                Sim o = sFcySims[0];
                Sims3.Gameplay.Socializing.SocialInteractionA.Definition d = new Sims3.Gameplay.Socializing.SocialInteractionA.Definition("Vaccinate", new string[0], null, false);
                p = new InteractionInstanceParameters(new InteractionObjectPair(d, o), s, new InteractionPriority(InteractionPriorityLevel.UserDirected, -1f), AutonomySearchType.None, InteractionFlags.None);
                w += ", clinic open " + (VaccinationSessionSituation.GetVaccinationSessionSituation(s) == sFcyClinic && sFcyClinic.VaccinatorArrived) + ", patient waits " + sFcyClinic.IsInSeekersList(o) + ", on this lot " + (o.LotCurrent == s.LotCurrent) + ", in the world " + o.InWorld + ", asleep " + o.IsSleeping
                    + ", EA's test " + d.Test(ref p, ref no);
            }
            else
            {
                InteractionDefinition d;
                GameObject target;
                sFcyJob.GetInteractionDefinitionAndTargetToGoToWork(out d, out target);
                if (d == null || target == null) return w + ", EA names no way to the job)";
                p = new InteractionInstanceParameters(new InteractionObjectPair(d, target), s, new InteractionPriority(InteractionPriorityLevel.UserDirected, -1f), AutonomySearchType.None, InteractionFlags.None);
                w += ", too late to visit " + VisitSituation.IsTooLateToVisit() + ", EA's test " + d.Test(ref p, ref no);
            }
            return w + (no == null ? "" : ": " + no()) + ")";
        }

        static void FcyAhead(float minutes)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                FieldInfo f = t != null ? t.GetField("sCryAhead", BindingFlags.Static | BindingFlags.Public) : null;
                if (f != null) { f.SetValue(null, minutes); return; }
            }
            throw new McpException("an older ts3fixes without sCryAhead");
        }

        // The player's click on the cross in the queue: EA's own method for it, which asks the selected Sim. The test Sim is that for this one call.
        static void FcyClickAway(Sim s, ulong id)
        {
            Sims3.Gameplay.UI.HudModel hud = Sims3.UI.Responder.Instance.HudModel as Sims3.Gameplay.UI.HudModel;
            if (hud == null) throw new McpException("no HudModel");
            FieldInfo sel = typeof(PlumbBob).GetField("mSelectedActor", kFcyAll);
            object was = sel.GetValue(PlumbBob.Singleton);
            try { sel.SetValue(PlumbBob.Singleton, s); hud.CancelInteraction(id); }
            finally { sel.SetValue(PlumbBob.Singleton, was); }
        }

        // op marks, kind reaction|click|home (after op setup): one look with that in the queue of the doctor, one look after it is gone.
        static object FcyMarks(string kind)
        {
            Sim s = sFcyHired;
            FcyFresh(0, false);
            InteractionInstance i = FcyQueue(s, sFcySims[0], kind);
            FcyOurs("CryStep", s);
            bool during = FcyTakes();
            s.InteractionQueue.RemoveInteractionByRef(i);
            if (s.InteractionQueue.HasInteraction(i)) throw new McpException("the " + kind + " could not be taken back");
            FcyOurs("CryStep", s);
            bool after = FcyTakes(), good = !during && after == (kind == "reaction");
            string why = kind == "reaction" && !after ? FcyWhy(0) : "";
            FcyEmpty(s);
            Dictionary<string, object> r = Util.Obj();
            bool on = ModOn("doctorcarryon") == true;
            r["line"] = "doctorcarryon marks (switch " + (on ? "on" : "off") + "): " + kind + " in the queue, flag UserDirected " + (kind == "click") + ", level " + (kind == "reaction" ? "High" : "UserDirected") + "; takes the patient during it " + during + ", after it " + after + why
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

        // The look that comes every minute, until the fix has added its step (the first look at the way back only sees that he has left).
        static InteractionInstance FcyNextStep(int part, string op)
        {
            FcyOurs("CryStep", sFcyHired);
            if (part != 0) FcyOurs("CryStep", sFcyHired);
            InteractionInstance mine = FcyStepOf(part);
            if (mine == null) throw new McpException(op + ": the fix added no step" + FcyWhy(part));
            return mine;
        }

        static void FcyOff(Sim s, InteractionInstance mine, ExitReason want)
        {
            if (!mine.Cancelled || mine.CancelledReason != want || s.InteractionQueue.HasInteraction(mine)) throw new McpException("the step is not off the queue: cancelled " + mine.Cancelled + ", reason " + mine.CancelledReason + ", in the queue " + s.InteractionQueue.HasInteraction(mine));
        }

        // The step runs, as far as the queue can tell: EA then only tells the Sim to stop, and the step leaves the queue when it has ended.
        static void FcyRuns(Sim s, InteractionInstance mine, bool runs)
        {
            InteractionQueue q = s.InteractionQueue;
            if (runs && q.GetHeadInteraction() != mine) throw new McpException("pushed: our step is not at the head of the queue");
            FcySet(q, typeof(InteractionQueue), "mIsHeadInteractionLocked", runs);
        }

        // op pushed (after op setup), for the next patient (doctor) and the way back (stylist): the fix has added its step, and then comes
        //   reaction, click   something of a higher level. In one command nothing runs yet, so it is added behind the step: EA's queue takes the
        //                     step off by the same method as in the game, where the reaction comes behind the running step
        //   cancel            the player's click on the cross, while the step still waits
        //   begun (doctor)    the same click in the middle of the talk: EA has counted the patient already (SocialCallback.BeforeVaccinate)
        //   gone (doctor)     the same click when the patient has just stopped asking (Sim.AskForVaccination.Cleanup takes him off the list)
        //   late              the same click, and a reaction before the running step has ended: EA's queue overwrites the reason
        // Only a reaction alone may lead to a new step; after an order or a click there is none, also not ten minutes later and with a second
        // patient waiting.
        static object FcyPushed(int part, string kind)
        {
            string sw = kFcySwitch[part], proof = "";
            Sim s = sFcyHired, other = part == 0 ? sFcySims[0] : FcyPick(s);
            bool begun = kind == "begun", gone = kind == "gone", late = kind == "late", click = begun || gone || late || kind == "cancel";
            if (!click && kind != "reaction" && kind != "click" || part != 0 && (begun || gone)) throw new McpException("pushed: no kind " + kind + " here");
            if (ModOn(sw) != true) throw new McpException("pushed needs the switch on");
            if (part == 0 && click) FcyBoth("pushed");
            FcyFresh(part, click);
            InteractionInstance mine = FcyNextStep(part, "pushed"), by = null;
            Sim patient = part == 0 ? (Sim)mine.Target : null, second = patient == sFcySims[0] ? sFcySims[1] : sFcySims[0];
            s.ClearExitReasons();
            if (begun || late) FcyRuns(s, mine, true);
            try
            {
                if (begun)
                {
                    int was = sFcyClinic.NumVaccinations;
                    sFcyClinic.NumVaccinations++;
                    sFcyClinic.AddToIgnoreList(patient);
                    if (sFcyClinic.NumVaccinations != was + 1 || !sFcyClinic.IsInIgnoreList(patient)) throw new McpException("pushed: EA did not count the patient");
                    proof = ", counted " + was + " to " + sFcyClinic.NumVaccinations;
                }
                if (gone) sFcyClinic.RemoveVaccinationSeeker(patient);
                if (begun || gone) proof += ", patient still on the list " + sFcyClinic.IsInSeekersList(patient);
                if (click) FcyClickAway(s, mine.Id);
                else by = FcyQueue(s, other, kind);
                if (begun || late)
                {
                    if (!s.HasExitReason(ExitReason.UserCanceled) || !s.InteractionQueue.HasInteraction(mine)) throw new McpException("pushed: the click did not reach the running step (the Sim has " + s.ExitReason + ")");
                    if (late) { by = FcyQueue(s, other, "reaction"); proof += ", clicked before the reaction"; }
                    s.InteractionQueue.DeQueue(false);
                }
            }
            finally { if (begun || late) FcyRuns(s, mine, false); }
            s.ClearExitReasons();
            ExitReason want = click && !late ? ExitReason.UserCanceled : ExitReason.HigherPriorityNext;
            FcyOff(s, mine, want);
            if (part == 0 && click)
            {
                if (!sFcyClinic.IsInSeekersList(second)) throw new McpException("pushed: no second patient waits");
                proof += ", a second patient waits";
            }
            FcyOurs("CryStep", s);
            bool during = FcyStepOf(part) != null;
            if (by != null) s.InteractionQueue.RemoveInteractionByRef(by);
            if (by != null && s.InteractionQueue.HasInteraction(by)) throw new McpException("the " + kind + " could not be taken back");
            if (by != null) FcyOurs("CryStep", s);
            bool after = FcyStepOf(part) != null;
            if (click) { FcyAhead(10f); FcyOurs("CryStep", s); after |= FcyStepOf(part) != null; }
            bool good = !during && after == (kind == "reaction");
            string why = kind == "reaction" && !after ? FcyWhy(part) : "";
            FcyAhead(0f);
            FcyEmpty(s);
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " pushed (switch on): the " + (part == 0 ? "patient" : "way back") + " was in the queue, then " + kind + proof + ", taken off for " + want + "; a new step at once " + during + ", at the look after it " + after + why + "; verdict: " + (good ? "FIXED" : "BROKEN");
            return r;
        }

        // op byhand (doctor, after op setup): the player orders the vaccination of the first patient himself, one look, then he clicks that
        // order away while a second patient waits: the doctor is left alone, also ten minutes later. Without the click the help goes on.
        static object FcyByHand(bool click)
        {
            Sim s = sFcyHired;
            if (ModOn("doctorcarryon") != true) throw new McpException("byhand needs the switch on");
            FcyBoth("byhand");
            FcyFresh(0, true);
            InteractionDefinition d = new Sims3.Gameplay.Socializing.SocialInteractionA.Definition("Vaccinate", new string[0], null, false);
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, sFcySims[0]), s, new InteractionPriority(InteractionPriorityLevel.UserDirected),
                AutonomySearchType.None, InteractionFlags.UserDirected);
            InteractionInstance i = d.CreateInstanceFromParameters(ref p);
            if (!s.InteractionQueue.Add(i) || !s.InteractionQueue.HasInteraction(i)) throw new McpException("byhand: EA's queue refused the order");
            FcyOurs("CryStep", s);
            InteractionInstance more = null;
            foreach (InteractionInstance q in s.InteractionQueue.InteractionList) if (q != i && !q.Autonomous) more = q;
            if (more != null) throw new McpException("byhand: a step beside the order of the player: " + more.GetType().Name);
            if (click) FcyClickAway(s, i.Id);
            else s.InteractionQueue.RemoveInteractionByRef(i);
            if (s.InteractionQueue.HasInteraction(i)) throw new McpException("byhand: the order is still in the queue");
            FcyOurs("CryStep", s);
            FcyOurs("CryStep", s);
            bool once = FcyStepOf(0) != null;
            if (click) { FcyAhead(10f); FcyOurs("CryStep", s); }
            bool later = FcyStepOf(0) != null;
            string why = !click && !later ? FcyWhy(0) : "";
            FcyAhead(0f);
            FcyEmpty(s);
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "doctorcarryon byhand (switch on): the player's own order " + (click ? "was clicked away" : "was over") + "; a new step at once " + once + ", later " + later + why + "; verdict: " + (once == !click && later == !click ? "FIXED" : "BROKEN");
            return r;
        }

        // op far (doctor, after op setup): the only one on EA's list is on another lot; EA's own search names him all the same. The fix does not
        // send the doctor off the lot for him, and takes the patient who comes next.
        static object FcyFar()
        {
            Sim s = sFcyHired, far = null;
            if (ModOn("doctorcarryon") != true) throw new McpException("far needs the switch on");
            FcyBoth("far");
            FcyFresh(0, false);
            foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (o != null && !o.HasBeenDestroyed && o.InWorld && o.IsHuman && !o.IsSelectable && o.LotCurrent != null && o.LotCurrent != s.LotCurrent && s.GetDistanceToObject(o) > 20f && o.SimDescription.YoungAdultOrAbove) { far = o; break; }
            if (far == null) throw new McpException("far: nobody is on another lot");
            sFcyClinic.RemoveVaccinationSeeker(sFcySims[0]);
            sFcyClinic.AddVaccinationSeeker(far);
            bool names, sent, next;
            try
            {
                names = sFcyClinic.GetNearestVaccinationSeeker() == far;
                if (!names) throw new McpException("far: EA's search does not name him");
                FcyOurs("CryStep", s);
                sent = FcyStepOf(0) != null;
            }
            finally { sFcyClinic.RemoveVaccinationSeeker(far); }
            FcyEmpty(s);
            sFcyClinic.AddVaccinationSeeker(sFcySims[0]);
            FcyOurs("CryStep", s);
            InteractionInstance i = FcyStepOf(0);
            next = i != null && i.Target == sFcySims[0];
            string why = next ? "" : FcyWhy(0);
            FcyEmpty(s);
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "doctorcarryon far (switch on): EA's search names one on another lot " + names + "; the doctor is sent to him " + sent + ", then the patient on the lot is taken " + next + why + "; verdict: " + (!sent && next ? "FIXED" : "BROKEN");
            return r;
        }

        // op missed (after op setup): three steps in a row come to nothing, and not by the player: the step is taken off with EA's own reason for
        // a script's cancel, as a failed walk or a partner who does not answer leaves it. The doctor takes the other patient at once; with
        // both left out, and for the way back, nothing comes until the minutes are over; after the third failure nothing comes at all.
        // kind gone (doctor): the patient is off EA's list of the waiting when the step ends, and asks again right after.
        static object FcyMissed(int part, string kind)
        {
            string sw = kFcySwitch[part], log = "";
            Sim s = sFcyHired;
            if (ModOn(sw) != true) throw new McpException("missed needs the switch on");
            bool gone = kind == "gone";
            if (gone && part != 0) throw new McpException("missed: no kind gone here");
            if (part == 0) FcyBoth("missed");
            FcyFresh(part, true);
            InteractionInstance mine = FcyNextStep(part, "missed");
            float ahead = 0f;
            bool good = true;
            IGameObject first = mine.Target;
            for (int n = 1; n <= 3; n++)
            {
                Sim patient = mine.Target as Sim;
                if (gone) sFcyClinic.RemoveVaccinationSeeker(patient);
                s.InteractionQueue.CancelInteraction(mine.Id, ExitReason.CanceledByScript);
                FcyOff(s, mine, ExitReason.CanceledByScript);
                FcyOurs("CryStep", s);  // sees that it came to nothing
                if (gone) sFcyClinic.AddVaccinationSeeker(patient);
                FcyOurs("CryStep", s);
                InteractionInstance soon = FcyStepOf(part), later = soon;
                if (soon == null) { ahead += 6f; FcyAhead(ahead); FcyOurs("CryStep", s); later = FcyStepOf(part); }
                bool takesOther = part == 0 && n == 1;
                good &= (soon != null) == takesOther && (later != null) == (n < 3);
                if (takesOther && soon != null) good &= soon.Target != first;
                log += " after failure " + n + ": a step at once " + (soon != null) + (takesOther && soon != null ? " (the other patient " + (soon.Target != first) + ")" : "") + ", after the pause " + (later != null) + ";";
                if (later == null) { if (n < 3) log += " no step" + FcyWhy(part) + ";"; break; }
                mine = later;
            }
            FcyAhead(0f);
            FcyEmpty(s);
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " missed (switch on)" + (gone ? ", the patient had stopped asking" : "") + ":" + log + " verdict: " + (good ? "FIXED" : "BROKEN");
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
            FcyFresh(0, false);
            InteractionInstance mine = FcyNextStep(0, "plans");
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

        static int sFcyClicks, sFcyAway;
        static string sFcySeen = "", sFcyLast = "";  // what stood first in his queue, one after the other

        static void FcyWayClick(Sim s)
        {
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(GoToOccupationJobLocation.Singleton, sFcyWayLot), s, new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None, InteractionFlags.UserDirected);
            GreyedOutTooltipCallback no = null;
            InteractionTestResult t = GoToOccupationJobLocation.Singleton.Test(ref p, ref no);
            if (!InteractionDefinitionUtilities.IsPass(t)) throw new McpException("EA refuses the way to the job: " + t);
            if (!s.InteractionQueue.Add(((InteractionDefinition)GoToOccupationJobLocation.Singleton).CreateInstanceFromParameters(ref p))) throw new McpException("EA's queue refused the way to the job");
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
            FcyWayClick(s);
            sFcyOutside = s.Position;
            sFcyClicks = 1; sFcyAway = 0; sFcySeen = ""; sFcyLast = "";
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
                InteractionInstance first = s.InteractionQueue.GetHeadInteraction(); string head = first == null ? "nothing" : first.GetType().Name;
                if (head != sFcyLast) { sFcyLast = head; if (sFcySeen.Length < 200) sFcySeen += " " + head; }
                // EA let go of the click on the way (no car, no way): click again, as a player would, at most twice
                sFcyAway = on || ordered || sFcyLeg != 1 ? 0 : sFcyAway + 1;
                if (sFcyAway >= 5 && sFcyClicks < 3) { sFcyAway = 0; sFcyClicks++; FcyWayClick(s); }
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
                + ", job set up " + (sFcyJob != null && sFcyJob.HasBeenSetup) + ", working hours " + (s != null && !s.HasBeenDestroyed && s.Occupation != null && s.Occupation.IsWorkHour(SimClock.CurrentTime())) + ", situation " + (s != null && !s.HasBeenDestroyed && VaccinationSessionSituation.GetVaccinationSessionSituation(s) != null) + ", queue:" + q + ", clicks " + sFcyClicks + ", seen:" + sFcySeen + (sFcyWayEnd == null ? "; still looking" : "; verdict: " + sFcyWayEnd);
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
            if ((part == 0 || part == 2) && op == "ready" && sFcySet) return FcyReady(part);
            if (part == 0 && op == "marks" && sFcySet) return FcyMarks(a.Str("kind", "reaction"));
            if ((part == 0 || part == 2) && op == "pushed" && sFcySet) return FcyPushed(part, a.Str("kind", "reaction"));
            if ((part == 0 || part == 2) && op == "missed" && sFcySet) return FcyMissed(part, a.Str("kind", ""));
            if (part == 0 && op == "far" && sFcySet) return FcyFar();
            if (part == 0 && op == "byhand" && sFcySet) return FcyByHand(a.Str("kind", "click") == "click");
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

        // Now and the next hours are working hours of the career for the test (the tests before this one take hours of the day), and it began
        // days ago (EA gives the day of the start off).
        static ActiveCareerLevelStaticData sFcyLevel;
        static DaysOfTheWeek sFcyDays;
        static float sFcyStart, sFcyLength;
        static void FcyWorkday(ActiveCareer c)
        {
            DateAndTime now = SimClock.CurrentTime();
            FcySet(c, typeof(Occupation), "mWhenCurLevelStarted", new DateAndTime(now.Ticks - SimClock.ConvertToTicks(72f, TimeUnit.Hours)));
            sFcyLevel = c.GetCurrentLevelStaticDataForActiveCareer();
            if (sFcyLevel == null) throw new McpException("no level data of this career");
            sFcyDays = sFcyLevel.DaysToWork;
            sFcyStart = sFcyLevel.StartTime; sFcyLength = sFcyLevel.DayLength;
            FcySet(sFcyLevel, typeof(ActiveCareerLevelStaticData), "DaysToWork", sFcyDays | now.DayOfWeek);
            FcySet(sFcyLevel, typeof(ActiveCareerLevelStaticData), "StartTime", (float)Math.Max(0, (int)now.Hour - 1));
            FcySet(sFcyLevel, typeof(ActiveCareerLevelStaticData), "DayLength", 10f);
            if (c.IsDayOff || !c.IsWorkHour(now)) throw new McpException("no working hours: now " + now.DayOfWeek + " " + now.Hour + ", work " + c.DaysOfWeekToWork + " " + c.StartTime + " to " + c.FinishTime + ", day off " + c.IsDayOff);
        }

        // They stay where they are until the undo. Free will that is only switched off is not enough: EA's search then finds nothing and sends a
        // townsperson home. A Sim who counts as waiting for the search is left alone by it.
        static void FcyStill(params Sim[] sims)
        {
            foreach (Sim s in sims) 
            {
                s.Autonomy.IncrementAutonomyDisabled();
                Sims3.Gameplay.Autonomy.AutonomyManager.RemoveActor(s);
                s.Autonomy.InAutonomyManagerQueue = true;
                sFcyStill.Add(s);
            }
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
                    FcyBeside(sFcySims[0], s, l, 0f);
                    sFcySims[1] = FcyPick(s, sFcySims[0]);
                    FcyBeside(sFcySims[1], s, l, (float)Math.PI);
                    s.Motives.MaxEverything();
                    sFcyClinic = VaccinationSessionSituation.Create(s, l);
                    sFcyClinic.SetVaccinatorArrived();
                    sFcyClinic.AddVaccinationSeeker(sFcySims[0]);
                    s.InteractionQueue.CancelAllInteractions();
                    FcyStill(s, sFcySims[0], sFcySims[1]);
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
                    FcyStill(s);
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
            foreach (Sim s in sFcyStill) if (s != null && !s.HasBeenDestroyed && s.Autonomy != null) { s.Autonomy.InAutonomyManagerQueue = false; s.Autonomy.DecrementAutonomyDisabled(); }
            sFcyStill.Clear();
            if (sFcySet) FcyAhead(0f);
            sFcyWayLot = null; sFcyWayEnd = null; sFcyWayNote = null;
            if (sFcyClinic != null && !sFcyClinic.SituationExited) sFcyClinic.Exit();
            FcyDropJobs();
            if (sFcyLevel != null)
            {
                FcySet(sFcyLevel, typeof(ActiveCareerLevelStaticData), "DaysToWork", sFcyDays);
                FcySet(sFcyLevel, typeof(ActiveCareerLevelStaticData), "StartTime", sFcyStart);
                FcySet(sFcyLevel, typeof(ActiveCareerLevelStaticData), "DayLength", sFcyLength);
            }
            sFcyLevel = null;
            FcyFire();
            sFcySims[0] = sFcySims[1] = null; sFcyClinic = null; sFcyJob = null; sFcyWhat = null; sFcyBug = false;
            sFcySet = false; sFcyBase = null;
        }
    }
}
