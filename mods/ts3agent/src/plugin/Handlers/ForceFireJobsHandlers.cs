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
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/8801 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test Sim is an NPC without a job who becomes a firefighter. Two steps lend two adults of the player's household a
    // firefighter career for the moment of the test, because EA's code looks at that household only; undo gives theirs back.
    public static partial class Handlers
    {
        static void RegisterForceFireJobs()
        {
            Dispatcher.Register("quaketimeout_force", delegate (Args a) { return FfjRun(a, 0); });
            Dispatcher.Register("firehandover_force", delegate (Args a) { return FfjRun(a, 1); });
            Dispatcher.Register("firejobstay_force", delegate (Args a) { return FfjRun(a, 2); });
            Dispatcher.Register("fireoffduty_force", delegate (Args a) { return FfjRun(a, 3); });
            Dispatcher.Register("firekeepalarm_force", delegate (Args a) { return FfjRun(a, 4); });
            Dispatcher.Register("quakebutton_force", delegate (Args a) { return FfjRun(a, 5); });
            Dispatcher.Register("firepromo_force", delegate (Args a) { return FfjRun(a, 6); });
            Dispatcher.Register("smashroute_force", delegate (Args a) { return FfjRun(a, 7); });
            Dispatcher.Register("fireleave_force", delegate (Args a) { return FfjRun(a, 8); });
            Dispatcher.Register("quakesub_force", delegate (Args a) { return FfjRun(a, 9); });
        }

        static readonly string[] kFfjSwitch = { "quaketimeout", "firehandover", "firejobstay", "fireoffduty", "firekeepalarm", "quakebutton", "firepromo", "smashroute", "fireleave", "quakesub" };
        static readonly int[] kFfjWould = { 75030, 75033, 75036, 75039, 75042, 75045, 75048, 75051, 75054, 75057 };
        const BindingFlags kFfjAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFfjBase;
        static bool sFfjSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FfjPick(params Sim[] not)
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
        static T FfjObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFfjMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFfjMade = new List<GameObject>();
        delegate void FfjVoidFn();
        static object FfjGet(object o, Type t, string f) { return t.GetField(f, kFfjAll).GetValue(o); }
        static void FfjSet(object o, Type t, string f, object v) { t.GetField(f, kFfjAll).SetValue(o, v); }
        static Delegate FfjFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFfjAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FfjMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFfjAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // An idle NPC without a job who takes this active career for the test; undo ends it.
        static Sim sFfjHired;
        static Sim FfjHire(Sims3.Gameplay.Careers.OccupationNames career, int level)
        {
            Sim s = null;
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (c != null && !c.HasBeenDestroyed && c.InWorld && c.IsHuman && !c.IsSelectable && c.SimDescription.YoungAdultOrAbove && !c.SimDescription.Elder && !c.SimDescription.IsPregnant && !c.SimDescription.IsGhost && !c.SimDescription.IsRobot
                    && !c.SimDescription.IsMummy && c.Service == null && c.SimDescription.AssignedRole == null && c.Occupation == null && c.SimDescription.CareerManager.School == null && c.LotCurrent != null && !c.LotCurrent.IsWorldLot && c.Household != null && c.Parent == null)
                { s = c; break; }
            if (s == null) throw new McpException("no idle NPC without a job on a lot");
            s.InteractionQueue.CancelAllInteractions();
            if (!s.AcquireOccupation(new Sims3.Gameplay.Careers.AcquireOccupationParameters(career, false, true)) || s.Occupation == null || s.Occupation.Guid != career) throw new McpException("the game refused the career " + career);
            sFfjHired = s;
            for (int i = 1; i < level && s.Occupation.Level < level; i++) s.Occupation.PromoteSim();
            return s;
        }

        static void FfjFire()
        {
            Sim s = sFfjHired;
            sFfjHired = null;
            if (s == null || s.HasBeenDestroyed || s.Occupation == null) return;
            s.InteractionQueue.CancelAllInteractions();
            FfjSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mJobs", null);  // made by hand for the test
            FfjSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mCurrentJobLocation", null);
            s.Occupation.LeaveJob(Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug);
        }

        // Books a job of the hired Sim by hand; with a task it counts as set up.
        static void FfjBook(Sims3.Gameplay.Careers.Job job, Lot lot, params Sims3.Gameplay.Careers.TaskId[] tasks)
        {
            Type o = typeof(Sims3.Gameplay.Careers.Occupation), j = typeof(Sims3.Gameplay.Careers.Job);
            Dictionary<Lot, Sims3.Gameplay.Careers.Job> jobs = (Dictionary<Lot, Sims3.Gameplay.Careers.Job>)FfjGet(sFfjHired.Occupation, o, "mJobs");
            if (jobs == null) { jobs = new Dictionary<Lot, Sims3.Gameplay.Careers.Job>(); FfjSet(sFfjHired.Occupation, o, "mJobs", jobs); }
            jobs[lot] = job;
            if (tasks.Length == 0) return;
            FfjSet(job, j, "mTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
            FfjSet(job, j, "mPendingTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
        }
        static readonly Sim[] sFfjSims = new Sim[1];
        static FireFightingJob sFfjJob;
        static bool sFfjBug;
        static string sFfjWhat;
        static FireFightingJob FfjJob(Occupation o, JobId id, Lot lot)
        {
            JobCreationSpec spec = new JobCreationSpec(o, id);
            spec.mLot = lot;
            spec.mHoursAvailable = 4;
            return (FireFightingJob)typeof(FireFightingJob).GetConstructor(kFfjAll, null, new Type[] { typeof(JobCreationSpec) }, null).Invoke(new object[] { spec });
        }

        static Lot FfjLot(Job job) { return ((JobCreationSpec)FfjGet(job, typeof(Job), "Specification")).mLot; }
        static float FfjLeft(Job job) { return AlarmManager.Global.GetTimeLeft((AlarmHandle)FfjGet(job, typeof(Job), "mTimeoutAlarmHandle"), TimeUnit.Hours); }
        static Lot FfjEmptyLot()
        {
            foreach (Lot l in LotManager.AllLots) if (!l.IsWorldLot && l.IsResidentialLot && l.Household != null && !l.Household.IsActive && l.GetSimsCount() == 0) return l;
            throw new McpException("no empty lot of another household");
        }

        // Two adults of the player's household are firefighters for the test; undo gives them back what they had.
        static readonly ActiveFireFighter[] sFfjLent = new ActiveFireFighter[2];
        static readonly Occupation[] sFfjHad = new Occupation[2];
        static void FfjLend()
        {
            int n = 0;
            foreach (Sim s in Household.ActiveHousehold.Sims)
            {
                if (n == 2 || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsVisuallyPregnant) continue;
                sFfjHad[n] = s.Occupation;
                ActiveFireFighter f = new ActiveFireFighter(OccupationNames.Firefighter);
                f.OwnerDescription = s.SimDescription;
                FfjSet(s.CareerManager, typeof(CareerManager), "mJob", f);
                sFfjLent[n++] = f;
            }
            if (n < 2) throw new McpException("the household has fewer than two adults");
        }

        static object FfjRun(Args a, int part)
        {
            RequireLive();
            string sw = kFfjSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FfjUndo(); sFfjSet = true; FfjSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFfjSet; FfjUndo(); return r; }
            if (!sFfjSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 75059) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFfjBase = (int[])c.Clone(); FfjTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFfjBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFfjWould[part];
            int would = c[ws] - sFfjBase[ws], fixd = c[ws + 1] - sFfjBase[ws + 1], err = c[ws + 2] - sFfjBase[ws + 2];
            bool bug;
            string detail = FfjRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FfjSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFfjSwitch[part];
            switch (sw)
            {
                case "quaketimeout":
                {
                    if (ActiveFireFighter.sActiveJob != null) throw new McpException("an emergency is running in this save");
                    Sim s = FfjHire(OccupationNames.Firefighter, 1);
                    sFfjJob = FfjJob(sFfjHired.Occupation, JobId.Earthquake, FfjEmptyLot());
                    FfjBook(sFfjJob, FfjLot(sFfjJob));
                    break;
                }
                case "firehandover":
                {
                    if (ActiveFireFighter.sActiveJob != null) throw new McpException("an emergency is running in this save");
                    Sim s = FfjHire(OccupationNames.Firefighter, 1);
                    sFfjJob = FfjJob(sFfjHired.Occupation, JobId.SmallFires, FfjEmptyLot());
                    FfjBook(sFfjJob, FfjLot(sFfjJob));
                    break;
                }
                case "firejobstay":
                {
                    if (ActiveFireFighter.sActiveJob != null) throw new McpException("an emergency is running in this save");
                    Sim s = FfjHire(OccupationNames.Firefighter, 1);
                    sFfjSims[0] = FfjPick(s);
                    if (sFfjSims[0].LotCurrent == s.LotCurrent) foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (o.LotCurrent != null && o.LotCurrent != s.LotCurrent && !o.LotCurrent.IsWorldLot && !o.IsSelectable && o.IsHuman && o.InWorld && o.SimDescription.YoungAdultOrAbove && !o.LotCurrent.CanSimTreatAsHome(s)) { sFfjSims[0] = o; break; }
                    if (sFfjSims[0].LotCurrent == s.LotCurrent) throw new McpException("firejobstay_force: no second NPC on another lot");
                    sFfjJob = FfjJob(sFfjHired.Occupation, JobId.SmallFires, sFfjSims[0].LotCurrent);
                    FfjBook(sFfjJob, FfjLot(sFfjJob), TaskId.IsolatedFires);
                    break;
                }
                case "fireoffduty":
                {
                    if (ActiveFireFighter.sActiveJob != null) throw new McpException("an emergency is running in this save");
                    FfjLend();
                    break;
                }
                case "firekeepalarm":
                {
                    if (ActiveFireFighter.sActiveJob != null) throw new McpException("an emergency is running in this save");
                    FfjLend();
                    break;
                }
                case "quakebutton":
                {
                    if (ActiveFireFighter.sActiveJob != null) throw new McpException("an emergency is running in this save");
                    Sim s = FfjHire(OccupationNames.Firefighter, 1);
                    sFfjJob = FfjJob(sFfjHired.Occupation, JobId.EarthquakeSubJob, FfjEmptyLot());
                    break;
                }
                case "firepromo":
                {
                    Sim s = FfjHire(OccupationNames.Firefighter, 1);
                    break;
                }
                case "fireleave":
                {
                    Sim s = FfjHire(OccupationNames.Firefighter, 1);
                    break;
                }
                case "quakesub":
                {
                    Sim s = FfjHire(OccupationNames.Firefighter, 1);
                    break;
                }
            }
        }

        static void FfjTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFfjSwitch[part];
            switch (sw)
            {
                case "quaketimeout":
                {
                    ((FfjVoidFn)FfjFn(typeof(FfjVoidFn), sFfjJob, typeof(FireFightingJob), "OnEarthquakeStartAlarmCallback"))();
                    float left = FfjLeft(sFfjJob);
                    sFfjBug = left <= 0f;
                    sFfjWhat = "the earthquake call is running " + (ActiveFireFighter.sActiveJob == sFfjJob) + ", it has an end " + !sFfjBug;
                    break;
                }
                case "firehandover":
                {
                    ActiveFireFighter.sActiveJob = sFfjJob;  // called, but nobody has answered yet
                    sFfjHired.Occupation.OnOwnerBecameUnselectable();  // as when the player goes to another household
                    sFfjBug = ActiveFireFighter.sActiveJob == sFfjJob;
                    sFfjWhat = "the next household has the emergency of the last one " + sFfjBug;
                    break;
                }
                case "firejobstay":
                {
                    FirefighterEmergencySituation crew = FirefighterEmergencySituation.CreateFirefighterEmergencySituation(FfjLot(sFfjJob), null, null, sFfjJob);
                    crew.Firefighters.Add(sFfjSims[0]);  // the housemate who came alone
                    FfjSet(sFfjJob, typeof(FireFightingJob), "mSituation", crew);
                    ((FfjVoidFn)FfjFn(typeof(FfjVoidFn), sFfjJob, typeof(Job), "OnJobTimeout"))();
                    sFfjBug = FfjGet(sFfjJob, typeof(FireFightingJob), "mSituation") == null;
                    sFfjWhat = "the job was taken away from a firefighter at work " + sFfjBug;
                    break;
                }
                case "fireoffduty":
                {
                    if (sFfjLent[1].IsWorkHour(SimClock.CurrentTime())) throw new McpException("fireoffduty_force: the housemate is on duty at this hour");
                    sFfjJob = FfjJob(sFfjLent[0], JobId.SmallFires, FfjEmptyLot());
                    sFfjJob.MakeMapTagForRandomJobVisible();
                    sFfjBug = sFfjLent[1].ActivateAlarm;
                    sFfjWhat = "a housemate who is off duty was called " + sFfjBug;
                    break;
                }
                case "firekeepalarm":
                {
                    sFfjJob = FfjJob(sFfjLent[0], JobId.SmallFires, FfjEmptyLot());
                    ActiveFireFighter.sActiveJob = sFfjJob;
                    sFfjLent[0].ActivateAlarm = true;  // called, not at the station yet
                    Lot other = null;
                    foreach (Lot l in LotManager.AllLots) if (l != FfjLot(sFfjJob) && !l.IsWorldLot && l.IsResidentialLot && l.Household != null && !l.Household.IsActive && l.GetSimsCount() == 0) { other = l; break; }
                    if (other == null) throw new McpException("firekeepalarm_force: no second empty lot");
                    FfjJob(sFfjLent[1], JobId.SmallFires, other).MakeMapTagForRandomJobVisible();  // the call of the second firefighter is dropped
                    sFfjBug = !sFfjLent[0].ActivateAlarm;
                    sFfjWhat = "the first firefighter does not hear of his call any more " + sFfjBug;
                    break;
                }
                case "quakebutton":
                {
                    ActiveFireFighter o = (ActiveFireFighter)sFfjHired.Occupation;
                    o.ActivateAlarm = false;
                    try { sFfjJob.OnEarthquakeButtonPressed(); } catch (NullReferenceException) { }
                    sFfjBug = o.ActivateAlarm;
                    sFfjWhat = "the button of a call that is over rings the station " + sFfjBug;
                    break;
                }
                case "firepromo":
                {
                    Occupation o = sFfjHired.Occupation;
                    AlarmHandle call = AlarmManager.Global.AddAlarm(5f, TimeUnit.Hours, delegate { }, "Ts3Agent.firepromo", AlarmType.NeverPersisted, null);
                    List<AlarmHandle> calls = new List<AlarmHandle>();
                    calls.Add(call);
                    FfjSet(o, typeof(Occupation), "mSpawnRandomJobs", calls);
                    o.PromoteSim();
                    sFfjBug = AlarmManager.Global.GetTimeLeft(call, TimeUnit.Hours) <= 0f;
                    AlarmManager.Global.RemoveAlarm(call);
                    FfjSet(o, typeof(Occupation), "mSpawnRandomJobs", null);
                    sFfjWhat = "the promotion took the call of the day away " + sFfjBug;
                    break;
                }
                case "smashroute":
                {
                    throw new McpException("no forced repro");
                    break;
                }
                case "fireleave":
                {
                    ActiveFireFighter o = (ActiveFireFighter)sFfjHired.Occupation;
                    o.mEmergencyVehicleGuid = new ObjectGuid(1uL);  // the engine was deleted meanwhile
                    try { o.LeaveJob(Career.LeaveJobReason.kDebug); }
                    catch (NullReferenceException) { sFfjBug = true; }
                    sFfjWhat = "quitting ended with a script error " + sFfjBug;
                    break;
                }
                case "quakesub":
                {
                    JobStaticData d = Occupation.GetJobStaticData(OccupationNames.Firefighter, JobId.EarthquakeSubJob);
                    FieldInfo f = typeof(JobStaticData).GetField("DaysAvailable");
                    object was = f.GetValue(d);
                    f.SetValue(d, DaysOfTheWeek.None);  // no lot can be found
                    try { ((ActiveFireFighter)sFfjHired.Occupation).PushEarthquakeSubJob(1); }
                    catch (NullReferenceException) { sFfjBug = true; }
                    finally { f.SetValue(d, was); }
                    sFfjWhat = "no lot for the next earthquake call: script error " + sFfjBug;
                    break;
                }
            }
        }

        static string FfjRead(int part, out bool bug)
        {
            bug = sFfjBug;
            return sFfjWhat;
        }

        static void FfjUndo()
        {
            if (sFfjJob != null)
            {
                AlarmManager.Global.RemoveAlarm((AlarmHandle)FfjGet(sFfjJob, typeof(Job), "mTimeoutAlarmHandle"));
                FfjSet(sFfjJob, typeof(Job), "mTimeoutAlarmHandle", AlarmHandle.kInvalidHandle);
                FirefighterEmergencySituation crew = (FirefighterEmergencySituation)FfjGet(sFfjJob, typeof(FireFightingJob), "mSituation");
                if (crew != null) { FfjSet(sFfjJob, typeof(FireFightingJob), "mSituation", null); crew.Exit(); }
                if (ActiveFireFighter.sActiveJob == sFfjJob) ActiveFireFighter.sActiveJob = null;
            }
            for (int n = 0; n < 2; n++)
            {
                if (sFfjLent[n] != null) FfjSet(sFfjLent[n].OwnerDescription.CareerManager, typeof(CareerManager), "mJob", sFfjHad[n]);
                sFfjLent[n] = null; sFfjHad[n] = null;
            }
            FfjFire();
            sFfjSims[0] = null; sFfjJob = null; sFfjWhat = null; sFfjBug = false;
            sFfjSet = false; sFfjBase = null;
        }
    }
}
