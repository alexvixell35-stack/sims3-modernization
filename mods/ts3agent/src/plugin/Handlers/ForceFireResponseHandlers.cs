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
using Sims3.Gameplay.Objects.FireFightingObjects;
using Sims3.Gameplay.Objects.Vehicles;

namespace Ts3Agent
{
    // Forced repros for docs/9100 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test Sim is an NPC without a job who becomes a firefighter; one step lends a second NPC the career. Nothing of the
    // player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceFireResponse()
        {
            Dispatcher.Register("ownenginedone_force", delegate (Args a) { return FfrRun(a, 0); });
            Dispatcher.Register("firewalkcrew_force", delegate (Args a) { return FfrRun(a, 1); });
            Dispatcher.Register("fireretnobusy_force", delegate (Args a) { return FfrRun(a, 2); });
            Dispatcher.Register("fireresend_force", delegate (Args a) { return FfrRun(a, 3); });
            Dispatcher.Register("quakereturn_force", delegate (Args a) { return FfrRun(a, 4); });
            Dispatcher.Register("firecrewalarms_force", delegate (Args a) { return FfrRun(a, 5); });
            Dispatcher.Register("fireretry_force", delegate (Args a) { return FfrRun(a, 6); });
            Dispatcher.Register("fireboardwait_force", delegate (Args a) { return FfrRun(a, 7); });
            Dispatcher.Register("firestray_force", delegate (Args a) { return FfrRun(a, 8); });
        }

        static readonly string[] kFfrSwitch = { "ownenginedone", "firewalkcrew", "fireretnobusy", "fireresend", "quakereturn", "firecrewalarms", "fireretry", "fireboardwait", "firestray" };
        static readonly int[] kFfrWould = { 78000, 78003, 78006, 78009, 78012, 78015, 78018, 78021, 78024 };
        const BindingFlags kFfrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFfrBase;
        static bool sFfrSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FfrPick(params Sim[] not)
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
        static T FfrObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFfrMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFfrMade = new List<GameObject>();
        delegate void FfrVoidFn();
        static object FfrGet(object o, Type t, string f) { return t.GetField(f, kFfrAll).GetValue(o); }
        static void FfrSet(object o, Type t, string f, object v) { t.GetField(f, kFfrAll).SetValue(o, v); }
        static Delegate FfrFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFfrAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FfrMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFfrAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static bool FfrWalks(Sim s) { return s.RoutingComponent != null && s.RoutingComponent.IsRouting; }
        // The steps that need his place ask here first: cancelling does not stop a walk at once.
        static void FfrStands(string sw)
        {
            Sim s = sFfrHired;
            if (s.LotCurrent == null || s.LotCurrent.IsWorldLot || FfrWalks(s)) throw new McpException(sw + "_force: he does not stand on a lot yet");
        }
        // An idle NPC without a job who takes this active career for the test; undo ends it.
        static Sim sFfrHired;
        static Sim FfrHire(Sims3.Gameplay.Careers.OccupationNames career, int level, bool home = false)  // home: first of all one who is at home; others are sent home and drive away
        {
            Sim s = null;
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (c != null && !c.HasBeenDestroyed && c.InWorld && c.IsHuman && !c.IsSelectable && c.SimDescription.YoungAdultOrAbove && !c.SimDescription.Elder && !c.SimDescription.IsPregnant && !c.SimDescription.IsGhost && !c.SimDescription.IsRobot
                    && !c.SimDescription.IsMummy && c.Service == null && c.SimDescription.AssignedRole == null && c.Occupation == null && c.SimDescription.CareerManager.School == null && c.LotCurrent != null && !c.LotCurrent.IsWorldLot && c.Household != null && c.Parent == null)
                {
                    if (s == null) s = c;
                    if (FfrWalks(c) || home && (!c.IsAtHome || c.IsSleeping)) continue;
                    s = c;  // one who stands still: a walker is on another lot a second later
                    break;
                }
            if (s == null) throw new McpException("no idle NPC without a job on a lot");
            s.InteractionQueue.CancelAllInteractions();
            if (!s.AcquireOccupation(new Sims3.Gameplay.Careers.AcquireOccupationParameters(career, false, true)) || s.Occupation == null || s.Occupation.Guid != career) throw new McpException("the game refused the career " + career);
            sFfrHired = s;
            for (int i = 1; i < level && s.Occupation.Level < level; i++) s.Occupation.PromoteSim();
            return s;
        }

        static void FfrFire(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.Occupation == null) return;
            s.InteractionQueue.CancelAllInteractions();
            FfrSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mJobs", null);  // made by hand for the test
            FfrSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mCurrentJobLocation", null);
            s.Occupation.LeaveJob(Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug);
        }

        // Books a job of the hired Sim by hand; with a task it counts as set up.
        static void FfrBook(Sims3.Gameplay.Careers.Job job, Lot lot, params Sims3.Gameplay.Careers.TaskId[] tasks)
        {
            Type o = typeof(Sims3.Gameplay.Careers.Occupation), j = typeof(Sims3.Gameplay.Careers.Job);
            Dictionary<Lot, Sims3.Gameplay.Careers.Job> jobs = (Dictionary<Lot, Sims3.Gameplay.Careers.Job>)FfrGet(sFfrHired.Occupation, o, "mJobs");
            if (jobs == null) { jobs = new Dictionary<Lot, Sims3.Gameplay.Careers.Job>(); FfrSet(sFfrHired.Occupation, o, "mJobs", jobs); }
            jobs[lot] = job;
            if (tasks.Length == 0) return;
            FfrSet(job, j, "mTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
            FfrSet(job, j, "mPendingTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
        }
        static FireFightingJob sFfrJob;
        static Sim sFfrMate;
        static bool sFfrBug;
        static string sFfrWhat;
        delegate Car FfrCarFn(bool pending);
        delegate void FfrMinFn(float minutes);
        delegate bool FfrTestFn(Sim a, GameObject target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        static Delegate FfrFn(Type d, object o, Type t, string m, Type[] args) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFfrAll, null, args, null)); }  // bind-ok: EA's concrete methods
        static FireFightingJob FfrJob(Occupation o, JobId id, Lot lot)
        {
            JobCreationSpec spec = new JobCreationSpec(o, id);
            spec.mLot = lot;
            spec.mHoursAvailable = 4;
            return (FireFightingJob)typeof(FireFightingJob).GetConstructor(kFfrAll, null, new Type[] { typeof(JobCreationSpec) }, null).Invoke(new object[] { spec });
        }

        static Lot FfrLot(Job job) { return ((JobCreationSpec)FfrGet(job, typeof(Job), "Specification")).mLot; }
        static Lot FfrEmptyLot()
        {
            foreach (Lot l in LotManager.AllLots) if (!l.IsWorldLot && l.IsResidentialLot && l.Household != null && !l.Household.IsActive && l.GetSimsCount() == 0) return l;
            throw new McpException("no empty lot of another household");
        }

        // The nearest lot that this Sim reaches without a road part in the way.
        static Lot FfrNear(Sim s)
        {
            List<Lot> lots = new List<Lot>();
            foreach (Lot l in LotManager.AllLots) if (!l.IsWorldLot && l != s.LotCurrent && l != sFfrMate.LotCurrent && l.IsResidentialLot && l.Household != null) lots.Add(l);
            lots.Sort(delegate (Lot x, Lot y) { return (x.Position - s.Position).LengthSqr().CompareTo((y.Position - s.Position).LengthSqr()); });
            for (int n = 0; n < lots.Count && n < 12; n++)
            {
                s.GreetSimOnLot(lots[n]);
                Route r = s.CreateRoute();
                r.SetOption(Route.RouteOption.EnablePlanningAsCar, true);
                lots[n].PlanToLot(r);
                bool car = r.GetNumPaths() == 0;
                for (uint k = 0; k < r.GetNumPaths(); k++) car |= r.GetPathData(k).PathType == PathType.VehiclePath;
                if (!car) return lots[n];
            }
            throw new McpException("no lot in walking distance of the Sim");
        }

        static object FfrRun(Args a, int part)
        {
            RequireLive();
            string sw = kFfrSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FfrUndo(); sFfrSet = true; FfrSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFfrSet; FfrUndo(); return r; }
            if (!sFfrSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 78026) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFfrBase = (int[])c.Clone(); FfrTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFfrBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFfrWould[part];
            int would = c[ws] - sFfrBase[ws], fixd = c[ws + 1] - sFfrBase[ws + 1], err = c[ws + 2] - sFfrBase[ws + 2];
            bool bug;
            string detail = FfrRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FfrSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFfrSwitch[part];
            switch (sw)
            {
                case "ownenginedone":
                {
                    Sim s = FfrHire(OccupationNames.Firefighter, 1);
                    ActiveFireFighter f = (ActiveFireFighter)s.Occupation;
                    FireEngine e = GlobalFunctions.CreateObjectOutOfWorld("carFireEngine", ProductVersion.EP2, null, null) as FireEngine;
                    if (e == null) throw new McpException("ownenginedone_force: no fire engine (Ambitions not installed)");
                    sFfrMade.Add(e);
                    e.CommunityVehicle = false;
                    if (!s.Inventory.TryToAdd(e)) throw new McpException("ownenginedone_force: the engine did not go into the inventory");
                    f.mEmergencyVehicleGuid = e.ObjectId;  // as after an emergency in the family's own engine
                    break;
                }
                case "firewalkcrew":
                {
                    sFfrMate = FfrHire(OccupationNames.Firefighter, 1, true);
                    FfrHire(OccupationNames.Firefighter, 1, true);
                    sFfrMate.SetObjectToReset();  // cancelling does not end a walk or a drive at once
                    sFfrHired.SetObjectToReset();
                    break;
                }
                case "fireretnobusy":
                {
                    FfrHire(OccupationNames.Firefighter, 1);  // the trigger books the job: he may walk on to another lot until then
                    break;
                }
                case "fireresend":
                {
                    Sim s = FfrHire(OccupationNames.Firefighter, 1);
                    ActiveFireFighter f = (ActiveFireFighter)s.Occupation;
                    Lot lot = FfrEmptyLot();
                    if (!lot.FireManager.NoFire) throw new McpException("fireresend_force: the lot burns");
                    sFfrJob = FfrJob(f, JobId.LargeFires, lot);
                    FfrBook(sFfrJob, FfrLot(sFfrJob), TaskId.TrappedSims);
                    FfrSet(f, typeof(Occupation), "mCurrentJobLocation", FfrLot(sFfrJob));
                    break;
                }
                case "quakereturn":
                {
                    Sim s = FfrHire(OccupationNames.Firefighter, 1);
                    ActiveFireFighter f = (ActiveFireFighter)s.Occupation;
                    sFfrJob = FfrJob(f, JobId.EarthquakeSubJob, FfrEmptyLot());
                    FfrBook(sFfrJob, FfrLot(sFfrJob), TaskId.GasLeak);
                    FfrSet(f, typeof(Occupation), "mCurrentJobLocation", FfrLot(sFfrJob));
                    sFfrJob.NumJobsCompleted = (int)FfrGet(null, typeof(FireFightingJob), "kNumEarthquakeJobsToCreate") - 1;  // the last of the series
                    FirefighterEmergencySituation crew = FirefighterEmergencySituation.CreateFirefighterEmergencySituation(FfrLot(sFfrJob), null, null, sFfrJob);
                    if (!crew.Firefighters.Contains(s)) crew.Firefighters.Add(s);
                    FfrSet(sFfrJob, typeof(FireFightingJob), "mSituation", crew);
                    break;
                }
                case "firecrewalarms":
                {
                    Sim s = FfrHire(OccupationNames.Firefighter, 1);
                    ActiveFireFighter f = (ActiveFireFighter)s.Occupation;
                    AlarmHandle h = AlarmManager.Global.AddAlarm(1f, TimeUnit.Hours, delegate { }, "Ts3Agent.firecrewalarms", AlarmType.NeverPersisted, null);
                    AlarmManager.Global.RemoveAlarm(h);
                    FfrSet(f, typeof(ActiveFireFighter), "mReturnToStationAlarm", h);  // the alarm went with the old Sim object
                    break;
                }
                case "fireretry":
                {
                    Sim s = FfrHire(OccupationNames.Firefighter, 1);
                    ActiveFireFighter f = (ActiveFireFighter)s.Occupation;
                    if (s.LotCurrent.CountObjects<FireStationAlarm>() != 0) throw new McpException("fireretry_force: the Sim is at a place with a station alarm");
                    sFfrJob = FfrJob(f, JobId.SmallFires, FfrEmptyLot());
                    FfrBook(sFfrJob, FfrLot(sFfrJob));
                    FfrSet(f, typeof(Occupation), "mCurrentJobLocation", FfrLot(sFfrJob));
                    break;
                }
                case "firestray":
                {
                    Sim s = FfrHire(OccupationNames.Firefighter, 1);
                    ActiveFireFighter f = (ActiveFireFighter)s.Occupation;
                    FireEngine e = GlobalFunctions.CreateObjectOutOfWorld("carFireEngine", ProductVersion.EP2, null, null) as FireEngine;
                    if (e == null) throw new McpException("firestray_force: no fire engine (Ambitions not installed)");
                    sFfrMade.Add(e);
                    e.CommunityVehicle = true;
                    Vector3 at = Vector3.Zero;
                    Quaternion turn = Quaternion.Identity;
                    bool road = World.FindPlaceOnRoad(e.Proxy, s.LotCurrent.EntryPoint(), 0u, ref at, ref turn);
                    foreach (Lot l in LotManager.AllLots) if (!road && !l.IsWorldLot) road = World.FindPlaceOnRoad(e.Proxy, l.EntryPoint(), 0u, ref at, ref turn);
                    if (!road) throw new McpException("firestray_force: no place on the road");
                    e.SetPosition(at);
                    e.AddToWorld();
                    break;
                }
            }
        }

        static void FfrTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFfrSwitch[part];
            switch (sw)
            {
                case "ownenginedone":
                {
                    FfrStands(sw);
                    ActiveFireFighter f = (ActiveFireFighter)sFfrHired.Occupation;
                    FfrSet(f, typeof(ActiveFireFighter), "mLotId", sFfrHired.LotCurrent.LotId);  // he stands at his station
                    string at = " (a job " + (f.CurrentJob != null) + ", an alarm for the way back " + f.HasReturnToStationAlarm + ")";
                    Car c = ((FfrCarFn)FfrFn(typeof(FfrCarFn), f, typeof(ActiveFireFighter), "GetVehicle"))(false);
                    sFfrBug = c is FireEngine;
                    sFfrWhat = "back at the station, no emergency: the game hands out the fire engine for the next trip " + sFfrBug + at;
                    break;
                }
                case "firewalkcrew":
                {
                    FfrStands(sw);
                    if (!GlobalFunctions.PlaceAtGoodLocation(sFfrMate, new World.FindGoodLocationParams(sFfrHired.Position), false)) throw new McpException("firewalkcrew_force: no room for the other firefighter beside the driver");
                    ActiveFireFighter f = (ActiveFireFighter)sFfrHired.Occupation;
                    sFfrJob = FfrJob(f, JobId.SmallFires, FfrNear(sFfrHired));  // booked here: the walk is short only from where he stands now
                    // the crew of a played household shares one job; without it the other's answer would end at once
                    Dictionary<Lot, Job> same = new Dictionary<Lot, Job>();
                    same[FfrLot(sFfrJob)] = sFfrJob;
                    FfrSet(sFfrMate.Occupation, typeof(Occupation), "mJobs", same);
                    FfrSet(sFfrMate.Occupation, typeof(Occupation), "mCurrentJobLocation", FfrLot(sFfrJob));
                    FfrBook(sFfrJob, FfrLot(sFfrJob));
                    FfrSet(f, typeof(Occupation), "mCurrentJobLocation", FfrLot(sFfrJob));
                    sFfrJob.InitialFirefighters = new List<Sim>();
                    sFfrJob.InitialFirefighters.Add(sFfrMate);
                    Type t = typeof(ActiveFireFighter).Assembly.GetType("Sims3.Gameplay.ActiveCareer.ActiveCareers.RespondToEmegency");
                    if (!sFfrHired.InteractionQueue.AddNext(FfrMake(t, FfrLot(sFfrJob), sFfrHired))) throw new McpException("firewalkcrew_force: the answer was not queued");
                    break;
                }
                case "fireretnobusy":
                {
                    Sim s = sFfrHired;
                    ActiveFireFighter f = (ActiveFireFighter)s.Occupation;
                    FfrStands(sw);
                    if (s.InteractionQueue.HasInteractionOfType(VisitCommunityLot.Singleton)) { s.InteractionQueue.CancelAllInteractions(); throw new McpException("fireretnobusy_force: he has not stopped his own visit yet"); }
                    Lot town = null;
                    foreach (Lot l in LotManager.AllLots) if (l != s.LotCurrent && l.IsCommunityLot && !l.IsWorldLot) { town = l; break; }
                    if (town == null) throw new McpException("fireretnobusy_force: no community lot");
                    FfrSet(f, typeof(ActiveFireFighter), "mLotId", town.LotId);
                    sFfrJob = FfrJob(f, JobId.SmallFires, s.LotCurrent);
                    FfrBook(sFfrJob, FfrLot(sFfrJob), TaskId.IsolatedFires);
                    FfrSet(f, typeof(Occupation), "mCurrentJobLocation", FfrLot(sFfrJob));
                    string at = "his job is the current one " + (f.CurrentJob == sFfrJob) + ", he stands on its lot " + (s.LotCurrent == FfrLot(sFfrJob));
                    f.ReturnToStation();  // the alarm of the job before, while he is at the next one
                    sFfrBug = s.InteractionQueue.HasInteractionOfType(VisitCommunityLot.Singleton);
                    sFfrWhat = "a firefighter at work is sent back to the station " + sFfrBug + " (" + at + ")";
                    break;
                }
                case "fireresend":
                {
                    GreyedOutTooltipCallback tip = null;
                    bool can = ((FfrTestFn)FfrFn(typeof(FfrTestFn), GoToOccupationJobLocation.FirefighterSingleton, typeof(GoToOccupationJobLocation.FirefighterDefinition), "Test", new Type[] { typeof(Sim), typeof(GameObject), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }))(sFfrHired, FfrLot(sFfrJob), false, ref tip);
                    sFfrBug = !can;
                    sFfrWhat = "a trapped Sim is still inside, the fires are out: the firefighter cannot be sent " + sFfrBug;
                    break;
                }
                case "quakereturn":
                {
                    ((FfrVoidFn)FfrFn(typeof(FfrVoidFn), sFfrJob, typeof(FireFightingJob), "OnCompletion"))();
                    sFfrBug = !((ActiveFireFighter)sFfrHired.Occupation).HasReturnToStationAlarm;
                    sFfrWhat = "after the last earthquake job nobody goes back to the station " + sFfrBug;
                    break;
                }
                case "firecrewalarms":
                {
                    ActiveFireFighter f = (ActiveFireFighter)sFfrHired.Occupation;
                    ((FfrMinFn)FfrFn(typeof(FfrMinFn), f, typeof(ActiveFireFighter), "StartReturnToStationAlarm", new Type[] { typeof(float) }))(20f);
                    sFfrBug = AlarmManager.Global.GetTimeLeft((AlarmHandle)FfrGet(f, typeof(ActiveFireFighter), "mReturnToStationAlarm"), TimeUnit.Minutes) <= 0f;
                    sFfrWhat = "the way back to the station is never started " + sFfrBug;
                    break;
                }
                case "fireretry":
                {
                    ActiveFireFighter f = (ActiveFireFighter)sFfrHired.Occupation;
                    ((FfrVoidFn)FfrFn(typeof(FfrVoidFn), f, typeof(ActiveFireFighter), "RespondToEmergencyCallback"))();
                    sFfrBug = AlarmManager.Global.GetTimeLeft((AlarmHandle)FfrGet(f, typeof(ActiveFireFighter), "mGoToEmergencyAlarm"), TimeUnit.Minutes) <= 0f;
                    sFfrWhat = "away from the station for a moment: the automatic answer is given up " + sFfrBug;
                    break;
                }
                case "fireboardwait":
                {
                    throw new McpException("no forced repro");
                    break;
                }
                case "firestray":
                {
                    FireEngine e = (FireEngine)sFfrMade[0];
                    foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        Type t = a.GetType("Ts3Fixes.Fixes");
                        if (t != null) ((FfrVoidFn)Delegate.CreateDelegate(typeof(FfrVoidFn), t.GetMethod("FrsStrayPass", kFfrAll)))();  // bind-ok: our own static method
                    }
                    break;
                }
            }
        }

        static string FfrRead(int part, out bool bug)
        {
            if (part == 1)
            {
                Type t = typeof(ActiveFireFighter).Assembly.GetType("Sims3.Gameplay.ActiveCareer.ActiveCareers.RespondToEmegency");
                ActiveFireFighter f = (ActiveFireFighter)sFfrHired.Occupation;
                bool drove = f.mEmergencyVehicleGuid != ObjectGuid.InvalidObjectGuid;
                bug = !drove && !sFfrMate.InteractionQueue.HasInteractionOfType(t) && sFfrMate.LotCurrent != FfrLot(sFfrJob);
                InteractionInstance now = sFfrHired.CurrentInteraction;
                return "the driver walks, the other firefighter stays behind " + bug + " (the driver took an engine " + drove + ", his job is the current one " + (f.CurrentJob == sFfrJob) + ", he does " + (now == null ? "nothing" : now.GetType().Name)
                    + ", the answer is in his queue " + sFfrHired.InteractionQueue.HasInteractionOfType(t) + ", he is at the job " + (sFfrHired.LotCurrent == FfrLot(sFfrJob)) + "; the other is a firefighter " + (sFfrMate.Occupation is ActiveFireFighter)
                    + ", in a car " + (sFfrMate.Posture is SittingInVehicle) + ", first in his queue " + (sFfrMate.InteractionQueue.GetHeadInteraction() == null ? "nothing" : sFfrMate.InteractionQueue.GetHeadInteraction().GetType().Name) + ")";
            }
            if (kFfrSwitch[part] == "firestray")  // read now: EA's Destroy takes effect after the tick
            {
                FireEngine e = (FireEngine)sFfrMade[0];
                bug = !e.HasBeenDestroyed && e.Parent == null;
                return "a fire engine without a crew stays on the road " + bug + " (parked " + (e.Parent != null) + ")";
            }
            bug = sFfrBug;
            return sFfrWhat;
        }

        static void FfrUndo()
        {
            if (sFfrMate != null && !sFfrMate.HasBeenDestroyed)
            {
                foreach (Sim s in new Sim[] { sFfrMate, sFfrHired })
                {
                    ActiveFireFighter g = s == null || s.HasBeenDestroyed ? null : s.Occupation as ActiveFireFighter;
                    if (g == null) continue;
                    s.SetObjectToReset();
                    GameObject e = g.mEmergencyVehicleGuid == ObjectGuid.InvalidObjectGuid ? null : g.GetEmergencyVehicle() as GameObject;
                    if (e != null && !e.HasBeenDestroyed) e.Destroy();  // he drove after all
                    g.mEmergencyVehicleGuid = ObjectGuid.InvalidObjectGuid;
                    g.RemoveReturnToStationAlarm();
                }
            }
            if (sFfrHired != null && sFfrHired.Occupation is ActiveFireFighter)
            {
                ActiveFireFighter f = (ActiveFireFighter)sFfrHired.Occupation;
                f.mEmergencyVehicleGuid = ObjectGuid.InvalidObjectGuid;
                f.RemoveReturnToStationAlarm();
                f.RemoveRespondToEmergencyCallback();
            }
            if (sFfrJob != null)
            {
                FirefighterEmergencySituation crew = (FirefighterEmergencySituation)FfrGet(sFfrJob, typeof(FireFightingJob), "mSituation");
                if (crew != null) { FfrSet(sFfrJob, typeof(FireFightingJob), "mSituation", null); crew.Exit(); }
            }
            FfrFire(sFfrMate);
            FfrFire(sFfrHired);
            sFfrHired = null;
            foreach (GameObject g in sFfrMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFfrMade.Clear();
            sFfrMate = null; sFfrJob = null; sFfrWhat = null; sFfrBug = false;
            sFfrSet = false; sFfrBase = null;
        }
    }
}
