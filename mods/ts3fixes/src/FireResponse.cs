using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.FireFightingObjects;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // The way to a firefighter emergency and back (docs/9100). Nine switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   ownenginedone     [78000-78002] after an emergency in the family's own fire engine the Sim uses the usual car again
    //   firewalkcrew      [78003-78005] when the emergency is near enough to walk, the whole crew goes
    //   fireretnobusy     [78006-78008] "return to the station" of the last emergency does not pull the crew off the next one
    //   fireresend        [78009-78011] a firefighter can still be sent to a job whose fires are out
    //   quakereturn       [78012-78014] after the last earthquake job the crew goes back to the station
    //   firecrewalarms    [78015-78017] the way back, the thank-you call and the automatic answer survive a new Sim object
    //   fireretry         [78018-78020] the automatic answer to a call tries again while nobody has answered
    //   fireboardwait     [78021-78023] the driver does not wait for ever for a firefighter who cannot come
    //   firestray         [78024-78026] fire engines that were left on the road go back to the station
    public static partial class Fixes
    {
        const int kFrsEngine = 78000, kFrsWalk = 78003, kFrsBusy = 78006, kFrsSend = 78009, kFrsQuake = 78012, kFrsAlarm = 78015, kFrsRetry = 78018, kFrsBoard = 78021, kFrsStray = 78024;
        const BindingFlags kFrsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). FrsDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool FrsTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void FrsDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool FrsHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sFrsRespond = typeof(ActiveFireFighter).Assembly.GetType("Sims3.Gameplay.ActiveCareer.ActiveCareers.RespondToEmegency");
        static readonly Type sFrsGetIn = typeof(ActiveFireFighter).Assembly.GetType("Sims3.Gameplay.ActiveCareer.ActiveCareers.GetInCar");
        static readonly FieldInfo sFrsSpec = typeof(Job).GetField("Specification", kFrsAll), sFrsStation = typeof(ActiveFireFighter).GetField("mLotId", kFrsAll), sFrsSituation = typeof(FireFightingJob).GetField("mSituation", kFrsAll),
            sFrsQuakes = typeof(FireFightingJob).GetField("kNumEarthquakeJobsToCreate", kFrsAll), sFrsBackAlarm = typeof(ActiveFireFighter).GetField("mReturnToStationAlarm", kFrsAll),
            sFrsThanksAlarm = typeof(ActiveFireFighter).GetField("mGratefulSimAlarm", kFrsAll), sFrsGoAlarm = typeof(ActiveFireFighter).GetField("mGoToEmergencyAlarm", kFrsAll),
            sFrsGetInOne = sFrsGetIn == null ? null : sFrsGetIn.GetField("FirefighterSingleton", kFrsAll), sFrsWait = typeof(ActiveFireFighter).GetField("kMinutesTillSimGoToEmergency", kFrsAll),
            sFrsSingleton = sFrsRespond == null ? null : sFrsRespond.GetField("Singleton", kFrsAll);
        static readonly MethodInfo sFrsAnyHome = typeof(FireFightingJob).GetMethod("AnyOneHome", kFrsAll, null, Type.EmptyTypes, null),
            sFrsBackIn = typeof(ActiveFireFighter).GetMethod("StartReturnToStationAlarm", kFrsAll, null, new Type[] { typeof(float) }, null),
            sFrsBack = typeof(ActiveFireFighter).GetMethod("StartReturnToStationAlarm", kFrsAll, null, Type.EmptyTypes, null);
        delegate bool FrsBoolFn();
        delegate void FrsVoidFn();
        delegate void FrsMinutesFn(float minutes);
        static bool sFrsWorld, sFrsStrayWorld;

        static void ApplyFireResponse()
        {
            bool spec = FrsHave("fireresend", sFrsSpec, "Job.Specification"), station = FrsHave("ownenginedone", sFrsStation, "ActiveFireFighter.mLotId");
            // the answer to a call is one method for five switches; each reads its own switch
            if ((ShortcutOn("firewalkcrew") || ShortcutOn("fireretnobusy") || ShortcutOn("ownenginedone") || ShortcutOn("fireboardwait") || ShortcutOn("firestray")) && FrsHave("firewalkcrew", sFrsRespond, "RespondToEmegency") && FrsHave("firewalkcrew", sFrsSingleton, "RespondToEmegency.Singleton") && spec && station)
                Patch(sFrsRespond, "Run", Type.EmptyTypes, typeof(FrsRespondHook), "RunHook", "RunOrig");
            if (ShortcutOn("ownenginedone") && station)
                Patch(typeof(ActiveFireFighter), "GetVehicle", new Type[] { typeof(bool) }, typeof(FrsEngineHook), "GetHook", "GetOrig");
            if (ShortcutOn("fireretnobusy") && spec)
                Patch(typeof(ActiveFireFighter), "ReturnToStation", Type.EmptyTypes, typeof(FrsBusyHook), "BackHook", "BackOrig");
            if (ShortcutOn("fireresend"))
                Patch(typeof(GoToOccupationJobLocation.FirefighterDefinition), "Test", new Type[] { typeof(Sim), typeof(GameObject), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(FrsSendHook), "TestHook", "TestOrig");
            if (ShortcutOn("quakereturn") && FrsHave("quakereturn", sFrsSituation, "FireFightingJob.mSituation") && FrsHave("quakereturn", sFrsQuakes, "FireFightingJob.kNumEarthquakeJobsToCreate")
                && FrsHave("quakereturn", sFrsAnyHome, "FireFightingJob.AnyOneHome") && FrsHave("quakereturn", sFrsBackIn, "ActiveFireFighter.StartReturnToStationAlarm(float)") && FrsHave("quakereturn", sFrsBack, "ActiveFireFighter.StartReturnToStationAlarm()"))
                Patch(typeof(FireFightingJob), "OnCompletion", Type.EmptyTypes, typeof(FrsQuakeHook), "DoneHook", "DoneOrig");
            if (ShortcutOn("firecrewalarms") && FrsHave("firecrewalarms", sFrsBackAlarm, "ActiveFireFighter.mReturnToStationAlarm") && FrsHave("firecrewalarms", sFrsThanksAlarm, "ActiveFireFighter.mGratefulSimAlarm")
                && FrsHave("firecrewalarms", sFrsGoAlarm, "ActiveFireFighter.mGoToEmergencyAlarm"))
            {
                Patch(typeof(ActiveFireFighter), "StartReturnToStationAlarm", new Type[] { typeof(float) }, typeof(FrsAlarmHook), "BackHook", "BackOrig");
                Patch(typeof(ActiveFireFighter), "StartRespondToEmergencyAlarm", Type.EmptyTypes, typeof(FrsAlarmHook), "GoHook", "GoOrig");
                Patch(typeof(ActiveFireFighter), "StartGratefulSimAlarm", new Type[] { typeof(Dictionary<SimDescription, FirefighterEmergencySituation.VictimState>) }, typeof(FrsAlarmHook), "ThanksHook", "ThanksOrig");
                if (!sFrsWorld)
                {
                    sFrsWorld = true;
                    World.OnWorldLoadFinishedEventHandler += delegate
                    {
                        try { if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(10f, TimeUnit.Minutes, FrsLoadPass, "Ts3Fixes.fireresponse", AlarmType.NeverPersisted, null); }
                        catch (ResetException) { throw; }
                        catch (Exception) { PatchCounters()[kFrsAlarm + 2]++; }
                    };
                }
            }
            if (ShortcutOn("firestray") && !sFrsStrayWorld)
            {
                sFrsStrayWorld = true;
                World.OnWorldLoadFinishedEventHandler += delegate
                {
                    try { if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(11f, TimeUnit.Minutes, FrsStrayPass, "Ts3Fixes.firestray", AlarmType.NeverPersisted, null); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kFrsStray + 2]++; }
                };
            }
            if (ShortcutOn("fireretry") && FrsHave("fireretry", sFrsGoAlarm, "ActiveFireFighter.mGoToEmergencyAlarm") && spec)
                Patch(typeof(ActiveFireFighter), "RespondToEmergencyCallback", Type.EmptyTypes, typeof(FrsRetryHook), "CallHook", "CallOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is the engine the firefighter took to an emergency no longer his ride? over: no emergency and no way back is open;
        // back: he is at home or at the station.
        internal static bool FrsEngineDone(bool gone, bool taken, bool over, bool back) { return gone || taken || over && back; }

        // May a firefighter still be sent to this job although nothing burns there?
        internal static bool FrsStillOpen(bool noFire, bool setUp, int pending) { return noFire && setUp && pending > 0; }

        // ---- shared ----------------------------------------------------------------------------------------------------------

        static Lot FrsLotOf(Job job) { return ((JobCreationSpec)sFrsSpec.GetValue(job)).mLot; }

        // Is this Sim on the way to an emergency (or in the queue for it)?
        static bool FrsGoing(Sim s)
        {
            if (s.Posture is SittingInVehicle) return true;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i.GetType() == sFrsRespond || i is GoToOccupationJobLocation || i is GetInCarPassenger) return true;
            return false;
        }

        // ---- ownenginedone ---------------------------------------------------------------------------------------------------

        // EA forgets a station engine when it has parked, but never one of the family. Called before EA asks for the car, and
        // for the crew when a new call is answered (newCall: what the career remembers then is from an earlier emergency).
        static void FrsForget(ActiveFireFighter f, bool newCall)
        {
            if (f.mEmergencyVehicleGuid == ObjectGuid.InvalidObjectGuid) return;
            Sim s = f.OwnerSim;
            FireEngine e = f.GetEmergencyVehicle() as FireEngine;
            if (s == null || e != null && e.CommunityVehicle) return;
            bool gone = e == null || e.HasBeenDestroyed, back = s.IsAtHome || s.LotCurrent != null && s.LotCurrent.LotId == (ulong)sFrsStation.GetValue(f);
            bool taken = !gone && (e.InUse && !e.IsActorUsingMe(s) || e.InInventory && !s.Inventory.Contains(e));
            if (!FrsEngineDone(gone, taken, newCall || f.CurrentJob == null && !f.HasReturnToStationAlarm, back) || !FrsTry("ownenginedone", kFrsEngine)) return;
            f.mEmergencyVehicleGuid = ObjectGuid.InvalidObjectGuid;
            if (!gone && s.GetReservedVehicle() == e && e.InInventory) s.SetReservedVehicle(null);  // as EA does at home; an engine parked at the station is still driven home
            FrsDone(f.GetEmergencyVehicle() == null, kFrsEngine);
        }

        public class FrsEngineHook
        {
            public Car GetHook(bool bAddPending)
            {
                try { FrsForget((ActiveFireFighter)(object)this, false); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFrsEngine + 2]++; }
                return GetOrig(bAddPending);
            }
            public Car GetOrig(bool bAddPending) { return null; }
        }

        // ---- the answer to a call: ownenginedone, fireretnobusy, firewalkcrew --------------------------------------------------

        static void FrsAnswer(InteractionInstance i)
        {
            Sim a = i.InstanceActor;
            Lot lot = i.Target as Lot;
            ActiveFireFighter f = a == null ? null : a.Occupation as ActiveFireFighter;
            FireFightingJob job = f == null ? null : f.CurrentJob as FireFightingJob;
            if (job == null || lot == null) return;
            List<Sim> crew = new List<Sim>();
            if (job.InitialFirefighters != null) foreach (Sim s in job.InitialFirefighters) if (s != null && s != a && !s.HasBeenDestroyed && s.Occupation is ActiveFireFighter && !crew.Contains(s)) crew.Add(s);
            try
            {
                FrsForget(f, true);
                foreach (Sim s in crew) FrsForget((ActiveFireFighter)s.Occupation, true);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFrsEngine + 2]++; }
            try
            {
                FrsNoWayBack(f);
                foreach (Sim s in crew) FrsNoWayBack((ActiveFireFighter)s.Occupation);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFrsBusy + 2]++; }
            try { FrsWalkCrew(i, a, lot, crew); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFrsWalk + 2]++; }
            try { if (crew.Count > 0 && sFrsGetInOne != null && sFrsWait != null) AlarmManager.Global.AddAlarm((float)sFrsWait.GetValue(null), TimeUnit.Minutes, delegate { FrsGoWithout(a, lot, crew); }, "Ts3Fixes.fireboardwait", AlarmType.NeverPersisted, a); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFrsBoard + 2]++; }
            FrsStrayPass();
        }

        static void FrsNoWayBack(ActiveFireFighter f)
        {
            if (!f.HasReturnToStationAlarm || !FrsTry("fireretnobusy", kFrsBusy)) return;
            f.RemoveReturnToStationAlarm();  // the end of the new emergency starts it again
            FrsDone(!f.HasReturnToStationAlarm, kFrsBusy);
        }

        // Near emergencies are reached on foot, and then EA leaves the method before it tells the others to get in.
        static void FrsWalkCrew(InteractionInstance i, Sim a, Lot lot, List<Sim> crew)
        {
            List<Sim> left = new List<Sim>();
            foreach (Sim s in crew) if (s.LotCurrent != lot && !s.SimDescription.IsVisuallyPregnant && !FrsGoing(s)) left.Add(s);
            if (left.Count == 0) return;
            a.GreetSimOnLot(lot);
            Route route = a.CreateRoute();
            route.SetOption(Route.RouteOption.EnablePlanningAsCar, true);
            lot.PlanToLot(route);
            uint n = route.GetNumPaths();
            if (n == 0) return;
            for (uint k = 0; k < n; k++) if (route.GetPathData(k).PathType == PathType.VehiclePath) return;  // EA takes them along in the engine
            if (!FrsTry("firewalkcrew", kFrsWalk)) return;
            InteractionDefinition go = (InteractionDefinition)sFrsSingleton.GetValue(null);
            bool good = true;
            foreach (Sim s in left) good &= s.InteractionQueue.AddNext(go.CreateInstance(lot, s, i.GetPriority(), false, true));  // same place in the queue as EA's Get In
            FrsDone(good, kFrsWalk);
        }

        public class FrsRespondHook
        {
            public bool RunHook()
            {
                try { FrsAnswer((InteractionInstance)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFrsWalk + 2]++; }
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        // ---- fireboardwait ---------------------------------------------------------------------------------------------------

        // Is the driver still waiting in an engine that stands there for a Sim who has not got in?
        internal static bool FrsStillWaits(bool driving, bool inEngine, bool moving) { return driving && inEngine && !moving; }

        // EA's driver waits as long as a "get in" is in somebody's queue, without a limit. A Sim who sleeps, is stuck or dies keeps the
        // whole crew at the station. The time is the one after which EA sends a firefighter who has not reacted.
        static void FrsGoWithout(Sim driver, Lot lot, List<Sim> crew)
        {
            try
            {
                if (driver == null || driver.HasBeenDestroyed || driver.InteractionQueue == null) return;
                InteractionInstance now = driver.CurrentInteraction;
                SittingInVehicle seat = driver.Posture as SittingInVehicle;
                Vehicle e = seat == null ? null : seat.Container as Vehicle;
                if (!FrsStillWaits(now != null && now.GetType() == sFrsRespond, e != null, e != null && e.RoutingComponent != null && e.RoutingComponent.IsRouting)) return;
                InteractionDefinition get = (InteractionDefinition)sFrsGetInOne.GetValue(null), go = (InteractionDefinition)sFrsSingleton.GetValue(null);
                foreach (Sim s in crew)
                {
                    if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null || !s.InteractionQueue.HasInteractionOfType(get) || s.Posture is SittingInVehicle) continue;
                    if (!FrsTry("fireboardwait", kFrsBoard)) continue;
                    s.InteractionQueue.CancelInteractionByType(get);
                    if (!s.IsDying()) s.InteractionQueue.AddAfterCheckingForDuplicates(go.CreateInstance(lot, s, now.GetPriority(), false, true));  // he follows when he can
                    FrsDone(!s.InteractionQueue.HasInteractionOfType(get) || s.CurrentInteraction is GetInCarPassenger, kFrsBoard);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFrsBoard + 2]++; }
        }

        // ---- firestray -------------------------------------------------------------------------------------------------------

        // An engine of the station, empty, standing on the road, that no firefighter is out with: the drive was broken off by a reset, or
        // the driver died, moved out or quit.
        internal static bool FrsIsStray(bool station, bool inWorld, bool parked, bool empty, bool moving, bool taken) { return station && inWorld && !parked && empty && !moving && !taken; }

        public static void FrsStrayPass()
        {
            try
            {
                List<ObjectGuid> used = null;
                foreach (FireEngine e in Sims3.Gameplay.Queries.GetObjects<FireEngine>())
                {
                    if (!FrsIsStray(e.CommunityVehicle, e.InWorld && !e.HasBeenDestroyed, e.Parent != null, e.Occupants.Length == 0, e.RoutingComponent != null && e.RoutingComponent.IsRouting, e.PendingUse || e.InUse)) continue;
                    if (used == null) used = FrsEnginesOut();
                    if (used.Contains(e.ObjectId) || !FrsTry("firestray", kFrsStray)) continue;
                    e.OnRouteFinished(null, false, false);  // EA's own end of a drive: parks at a station, or removes the engine when all places are taken
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) { ActiveFireFighter f = s.Occupation as ActiveFireFighter; if (f != null && f.mEmergencyVehicleGuid == e.ObjectId) f.mEmergencyVehicleGuid = ObjectGuid.InvalidObjectGuid; }  // as EA does when it has parked
                    FrsDone(true, kFrsStray);  // parked, or EA has called Destroy, which takes effect after this tick
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFrsStray + 2]++; }
        }

        // The engines of firefighters who are out: at a call or on the way, with the way back open, or away from home and station.
        static List<ObjectGuid> FrsEnginesOut()
        {
            List<ObjectGuid> used = new List<ObjectGuid>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                ActiveFireFighter f = s.HasBeenDestroyed ? null : s.Occupation as ActiveFireFighter;
                if (f == null || f.mEmergencyVehicleGuid == ObjectGuid.InvalidObjectGuid) continue;
                bool back = s.IsAtHome || s.LotCurrent != null && s.LotCurrent.LotId == (ulong)sFrsStation.GetValue(f);
                if (!back || FrsGoing(s) || f.CurrentJob != null || f.HasReturnToStationAlarm) used.Add(f.mEmergencyVehicleGuid);
            }
            return used;
        }

        // ---- fireretnobusy ---------------------------------------------------------------------------------------------------

        public class FrsBusyHook
        {
            public void BackHook()
            {
                ActiveFireFighter f = (ActiveFireFighter)(object)this;
                try
                {
                    FireFightingJob job = f.CurrentJob as FireFightingJob;
                    Sim s = f.OwnerSim;
                    if (job != null && s != null && (s.LotCurrent == FrsLotOf(job) || FrsGoing(s)) && FrsTry("fireretnobusy", kFrsBusy))
                    {
                        f.RemoveReturnToStationAlarm();
                        FrsDone(!f.HasReturnToStationAlarm, kFrsBusy);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFrsBusy + 2]++; }
                BackOrig();
            }
            public void BackOrig() { }
        }

        // ---- fireresend ------------------------------------------------------------------------------------------------------

        public class FrsSendHook
        {
            public bool TestHook(Sim a, GameObject target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool r = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                if (r || isAutonomous) return r;
                try
                {
                    Lot lot = target as Lot;
                    FireFightingJob job = lot == null || a == null || a.Occupation == null ? null : a.Occupation.FindJobForLot(lot, false) as FireFightingJob;
                    // trapped Sims, rubble, gas leaks and burning windows are not "fire" for EA's test
                    if (job == null || !FrsStillOpen(lot.FireManager.NoFire, job.HasBeenSetup, job.PendingTasks == null ? 0 : job.PendingTasks.Count) || !FrsTry("fireresend", kFrsSend)) return r;
                    FrsDone(true, kFrsSend);
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFrsSend + 2]++; }
                return r;
            }
            public bool TestOrig(Sim a, GameObject target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // ---- quakereturn -----------------------------------------------------------------------------------------------------

        // The next job may be missing: no lot was left for it (quakesub, docs/8801, ends the series then).
        static bool FrsMoreQuakes(Job done)
        {
            if (done.Occupation.Jobs != null) foreach (Job j in done.Occupation.Jobs) if (j != done && (j.Id == JobId.EarthquakeSubJob || j.Id == JobId.Earthquake)) return true;
            return false;
        }

        public class FrsQuakeHook
        {
            public void DoneHook()
            {
                FireFightingJob job = (FireFightingJob)(object)this;
                List<Sim> crew = null;
                bool home = false;
                try
                {
                    FirefighterEmergencySituation s = job.Id == JobId.Earthquake || job.Id == JobId.EarthquakeSubJob ? sFrsSituation.GetValue(job) as FirefighterEmergencySituation : null;
                    if (s != null && s.Firefighters != null) { crew = new List<Sim>(s.Firefighters); home = ((FrsBoolFn)Bind(typeof(FrsBoolFn), job, sFrsAnyHome))(); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFrsQuake + 2]++; }
                DoneOrig();
                try
                {
                    if (crew == null || job.NumJobsCompleted < (int)sFrsQuakes.GetValue(null) && FrsMoreQuakes(job)) return;  // the next job of the series sends them on
                    foreach (Sim s in crew)
                    {
                        ActiveFireFighter f = s == null || s.HasBeenDestroyed ? null : s.Occupation as ActiveFireFighter;
                        if (f == null || f.HasReturnToStationAlarm || !FrsTry("quakereturn", kFrsQuake)) continue;
                        if (home) ((FrsVoidFn)Bind(typeof(FrsVoidFn), f, sFrsBack))();
                        else ((FrsMinutesFn)Bind(typeof(FrsMinutesFn), f, sFrsBackIn))(1f);  // EA's own times for every other emergency
                        FrsDone(f.HasReturnToStationAlarm, kFrsQuake);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFrsQuake + 2]++; }
            }
            public void DoneOrig() { }
        }

        // ---- firecrewalarms --------------------------------------------------------------------------------------------------

        // These alarms belong to the Sim object and go with it; the career keeps the number and then never starts a new one.
        static void FrsDead(ActiveFireFighter f, FieldInfo handle)
        {
            AlarmHandle h = (AlarmHandle)handle.GetValue(f);
            if (h == AlarmHandle.kInvalidHandle || AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes) > 0f || !FrsTry("firecrewalarms", kFrsAlarm)) return;
            AlarmManager.Global.RemoveAlarm(h);
            handle.SetValue(f, AlarmHandle.kInvalidHandle);
            FrsDone((AlarmHandle)handle.GetValue(f) == AlarmHandle.kInvalidHandle, kFrsAlarm);
        }

        public static void FrsLoadPass()
        {
            try
            {
                if (Household.ActiveHousehold == null) return;
                foreach (Sim s in Household.ActiveHousehold.Sims)
                {
                    ActiveFireFighter f = s.Occupation as ActiveFireFighter;
                    if (f == null) continue;
                    FrsDead(f, sFrsBackAlarm);
                    FrsDead(f, sFrsThanksAlarm);
                    FrsDead(f, sFrsGoAlarm);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFrsAlarm + 2]++; }
        }

        public class FrsAlarmHook
        {
            public void BackHook(float minutes)
            {
                try { FrsDead((ActiveFireFighter)(object)this, sFrsBackAlarm); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFrsAlarm + 2]++; }
                BackOrig(minutes);
            }
            public void BackOrig(float minutes) { }

            public void GoHook()
            {
                try { FrsDead((ActiveFireFighter)(object)this, sFrsGoAlarm); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFrsAlarm + 2]++; }
                GoOrig();
            }
            public void GoOrig() { }

            public void ThanksHook(Dictionary<SimDescription, FirefighterEmergencySituation.VictimState> simsDescriptions)
            {
                try { FrsDead((ActiveFireFighter)(object)this, sFrsThanksAlarm); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFrsAlarm + 2]++; }
                ThanksOrig(simsDescriptions);
            }
            public void ThanksOrig(Dictionary<SimDescription, FirefighterEmergencySituation.VictimState> simsDescriptions) { }
        }

        // ---- fireretry -------------------------------------------------------------------------------------------------------

        public class FrsRetryHook
        {
            public void CallHook()
            {
                ActiveFireFighter f = (ActiveFireFighter)(object)this;
                bool away = false;
                try
                {
                    // EA gives up for good when the Sim is on the road, or somewhere the alarm is not heard, at this one moment
                    Sim s = f.OwnerSim;
                    FireFightingJob job = f.CurrentJob as FireFightingJob;
                    Lot lot = s == null ? null : s.LotCurrent;
                    away = job != null && s != null && !job.HasBeenSetup && lot != FrsLotOf(job) && (job.InitialFirefighters == null || !job.InitialFirefighters.Contains(s)) && !FrsGoing(s)
                        && (lot == null || lot.IsWorldLot || lot.CountObjects<FireStationAlarm>() == 0);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFrsRetry + 2]++; }
                CallOrig();
                try
                {
                    if (!away || (AlarmHandle)sFrsGoAlarm.GetValue(f) != AlarmHandle.kInvalidHandle || !FrsTry("fireretry", kFrsRetry)) return;
                    f.StartRespondToEmergencyAlarm();  // EA's own waiting time; ends with the call
                    FrsDone((AlarmHandle)sFrsGoAlarm.GetValue(f) != AlarmHandle.kInvalidHandle, kFrsRetry);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFrsRetry + 2]++; }
            }
            public void CallOrig() { }
        }
    }
}
