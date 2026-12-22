using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.FireFightingObjects;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using Sims3.UI;

namespace Ts3Fixes
{
    // Firefighter emergencies (docs/8801). Ten switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   quaketimeout      [75030-75032] the first earthquake emergency ends after its tuned hours, and never replaces a running one
    //   firehandover      [75033-75035] an emergency nobody answered ends when the player leaves the household
    //   firejobstay       [75036-75038] an emergency goes on while a housemate works there, also without its owner
    //   fireoffduty       [75039-75041] housemates on a day off are not called to every emergency
    //   firekeepalarm     [75042-75044] a second emergency that is dropped does not silence the first one
    //   quakebutton       [75045-75047] the button of an old earthquake message rings no station any more
    //   firepromo         [75048-75050] a promotion before the call of the day does not lose the call
    //   smashroute        [75051-75053] a firefighter who cannot get there does not smash a burning object from afar
    //   fireleave         [75054-75056] quitting works when the borrowed fire engine is gone
    //   quakesub          [75057-75059] a series of earthquake calls ends properly when no lot is left for the next one
    public static partial class Fixes
    {
        const int kFjbQuake = 75030, kFjbHand = 75033, kFjbStay = 75036, kFjbDuty = 75039, kFjbAlarm = 75042, kFjbButton = 75045, kFjbPromo = 75048, kFjbSmash = 75051, kFjbLeave = 75054, kFjbSub = 75057;
        const BindingFlags kFjbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). FjbDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool FjbTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void FjbDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool FjbHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void FjbHoursFn(float hours);

        static readonly FieldInfo sFjbTimeout = typeof(Job).GetField("mTimeoutAlarmHandle", kFjbAll), sFjbSpec = typeof(Job).GetField("Specification", kFjbAll), sFjbSituation = typeof(FireFightingJob).GetField("mSituation", kFjbAll),
            sFjbDelay = typeof(FireFightingJob).GetField("mAdditonalAlarmDelay", kFjbAll), sFjbDelayMax = typeof(FireFightingJob).GetField("kMainteneceInitalTimeDelay", kFjbAll), sFjbNote = typeof(FireFightingJob).GetField("mEarthquakeNotification", kFjbAll),
            sFjbSpawn = typeof(Occupation).GetField("mSpawnRandomJobs", kFjbAll), sFjbSmashTime = typeof(ActiveFireFighter.SmashObject).GetField("kSmashLoopTimeRange", kFjbAll), sFjbSmashRadius = typeof(ActiveFireFighter.SmashObject).GetField("kFireExtinguishRadius", kFjbAll),
            sFjbSmashFx = typeof(ActiveFireFighter.SmashObject).GetField("mVFXName", kFjbAll);
        static readonly MethodInfo sFjbSetTimeout = typeof(Job).GetMethod("SetTimeoutAlarm", kFjbAll, null, new Type[] { typeof(float) }, null);
        static bool sFjbWorld;

        static void ApplyFireJobs()
        {
            bool time = FjbHave("quaketimeout", sFjbTimeout, "Job.mTimeoutAlarmHandle") && FjbHave("quaketimeout", sFjbSetTimeout, "Job.SetTimeoutAlarm") && FjbHave("quaketimeout", sFjbSpec, "Job.Specification");
            if (ShortcutOn("quaketimeout") && time && FjbHave("quaketimeout", sFjbDelay, "FireFightingJob.mAdditonalAlarmDelay") && FjbHave("quaketimeout", sFjbDelayMax, "FireFightingJob.kMainteneceInitalTimeDelay"))
                Patch(typeof(FireFightingJob), "OnEarthquakeStartAlarmCallback", Type.EmptyTypes, typeof(FjbQuakeHook), "AlarmHook", "AlarmOrig");
            if (ShortcutOn("firehandover"))
                Patch(typeof(ActiveFireFighter), "OnOwnerBecameUnselectable", Type.EmptyTypes, typeof(FjbHandHook), "UnselHook", "UnselOrig");
            if (ShortcutOn("firejobstay") && time && FjbHave("firejobstay", sFjbSituation, "FireFightingJob.mSituation"))
                Patch(typeof(Job), "OnJobTimeout", Type.EmptyTypes, typeof(FjbStayHook), "TimeHook", "TimeOrig");
            if (ShortcutOn("fireoffduty"))
            {
                Patch(typeof(FireFightingJob), "MakeMapTagForRandomJobVisible", Type.EmptyTypes, typeof(FjbDutyHook), "CallHook", "CallOrig");
                Patch(typeof(ActiveFireFighter), "StartAlarms", Type.EmptyTypes, typeof(FjbDutyHook), "StartHook", "StartOrig");
            }
            // one method for two switches; each reads its own switch
            if ((ShortcutOn("firekeepalarm") || ShortcutOn("quakebutton")) && FjbHave("quakebutton", sFjbNote, "FireFightingJob.mEarthquakeNotification"))
            {
                Patch(typeof(FireFightingJob), "CleanUpJob", Type.EmptyTypes, typeof(FjbCleanHook), "CleanHook", "CleanOrig");
                if (ShortcutOn("quakebutton")) Patch(typeof(FireFightingJob), "OnEarthquakeButtonPressed", Type.EmptyTypes, typeof(FjbCleanHook), "ButtonHook", "ButtonOrig");
            }
            if (ShortcutOn("firepromo") && FjbHave("firepromo", sFjbSpawn, "Occupation.mSpawnRandomJobs"))
            {
                Patch(typeof(ActiveCareer), "OnLevelUp", Type.EmptyTypes, typeof(FjbPromoHook), "LevelHook", "LevelOrig");
                Patch(typeof(Occupation), "RemoveJobCreationAlarms", Type.EmptyTypes, typeof(FjbPromoHook), "RemoveHook", "RemoveOrig");
            }
            if (ShortcutOn("smashroute") && FjbHave("smashroute", sFjbSmashTime, "SmashObject.kSmashLoopTimeRange") && FjbHave("smashroute", sFjbSmashRadius, "SmashObject.kFireExtinguishRadius") && FjbHave("smashroute", sFjbSmashFx, "SmashObject.mVFXName"))
                Patch(typeof(ActiveFireFighter.SmashObject), "Run", Type.EmptyTypes, typeof(FjbSmashHook), "RunHook", "RunOrig");
            if (ShortcutOn("fireleave"))
                Patch(typeof(ActiveFireFighter), "LeaveJobNow", new Type[] { typeof(Career.LeaveJobReason) }, typeof(FjbLeaveHook), "LeaveHook", "LeaveOrig");
            if (ShortcutOn("quakesub"))
                Patch(typeof(ActiveFireFighter), "PushEarthquakeSubJob", new Type[] { typeof(int) }, typeof(FjbSubHook), "PushHook", "PushOrig");
            if (!sFjbWorld && (ShortcutOn("quaketimeout") && time || ShortcutOn("firehandover")))
            {
                sFjbWorld = true;
                World.OnWorldLoadFinishedEventHandler += delegate
                {
                    try { if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(10f, TimeUnit.Minutes, FjbLoadPass, "Ts3Fixes.firejobs", AlarmType.NeverPersisted, null); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kFjbQuake + 2]++; }
                };
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The running emergency has nobody left who could answer it: its owner and the owner's housemates are not the player's.
        internal static bool FjbNobody(bool running, bool crewSelectable) { return running && !crewSelectable; }

        // The time is up, but somebody of the crew is still at work there while the owner is not.
        internal static bool FjbGoesOn(bool ownerThere, int crewThere) { return !ownerThere && crewThere > 0; }

        // ---- shared ----------------------------------------------------------------------------------------------------------

        static Lot FjbLotOf(Job job) { return ((JobCreationSpec)sFjbSpec.GetValue(job)).mLot; }

        static bool FjbTimed(Job job)
        {
            AlarmHandle h = (AlarmHandle)sFjbTimeout.GetValue(job);
            return h != AlarmHandle.kInvalidHandle && AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes) > 0f;
        }

        static void FjbTime(Job job, float hours) { ((FjbHoursFn)Bind(typeof(FjbHoursFn), job, sFjbSetTimeout))(hours); }

        // The other firefighters of the owner's household, only those on duty or only those off duty. Ask before the emergency is
        // the running one: from then on EA's IsWorkHour is true for everybody.
        static List<ActiveFireFighter> FjbMates(Job job, bool onDuty)
        {
            List<ActiveFireFighter> list = new List<ActiveFireFighter>();
            SimDescription owner = job.Occupation.OwnerDescription;
            if (owner == null || owner.Household == null) return list;
            foreach (Sim s in owner.Household.Sims)
            {
                ActiveFireFighter f = s.Occupation as ActiveFireFighter;
                if (s.SimDescription != owner && f != null && !s.SimDescription.IsVisuallyPregnant && f.IsWorkHour(SimClock.CurrentTime()) == onDuty) list.Add(f);
            }
            return list;
        }

        static bool FjbCrewSelectable(Job job)
        {
            SimDescription owner = job.Occupation.OwnerDescription;
            if (owner == null) return false;
            if (job.Occupation.IsOwnerSelectable()) return true;
            if (owner.Household != null) foreach (Sim s in owner.Household.Sims) if (s.IsSelectable && s.Occupation is ActiveFireFighter) return true;
            return false;
        }

        // Emergencies that an old save brought into a state they cannot leave.
        public static void FjbLoadPass()
        {
            try
            {
                FireFightingJob job = ActiveFireFighter.sActiveJob;
                if (job == null) return;
                if (FjbNobody(true, FjbCrewSelectable(job))) { FjbEnd(job); return; }
                if (job.Id == JobId.Earthquake && !FjbTimed(job) && FjbTry("quaketimeout", kFjbQuake)) { FjbTime(job, ((JobCreationSpec)sFjbSpec.GetValue(job)).mHoursAvailable); FjbDone(FjbTimed(job), kFjbQuake); }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFjbQuake + 2]++; }
        }

        // ---- quaketimeout --------------------------------------------------------------------------------------------------

        public class FjbQuakeHook
        {
            public void AlarmHook()
            {
                FireFightingJob job = (FireFightingJob)(object)this;
                List<ActiveFireFighter> mates = null;
                try
                {
                    FireFightingJob other = ActiveFireFighter.sActiveJob;
                    if (other != null && other != job && FjbTry("quaketimeout", kFjbQuake))
                    {
                        job.LeaveJob(Career.LeaveJobReason.kDebug);  // as EA does with every other emergency that comes second
                        FjbDone(ActiveFireFighter.sActiveJob == other, kFjbQuake);
                        return;
                    }
                    mates = FjbMates(job, true);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFjbQuake + 2]++; }
                AlarmOrig();
                try
                {
                    if (ActiveFireFighter.sActiveJob != job || FjbTimed(job) || !FjbTry("quaketimeout", kFjbQuake)) return;
                    // the end of EA's MakeMapTagForRandomJobVisible, which the first earthquake call skips
                    if (mates != null) foreach (ActiveFireFighter f in mates) f.StartAlarms();
                    Lot station = LotManager.GetLot(job.Occupation.ActiveCareerLotID);
                    FireStationAlarm[] bells = station == null ? null : station.GetObjects<FireStationAlarm>();
                    if (bells != null && bells.Length > 0) sFjbDelay.SetValue(job, MathHelpers.LinearInterpolate(0f, 100f, (float)sFjbDelayMax.GetValue(null), 0f, bells[0].MaintenenceComponent.MaintenanceLevel));
                    FjbTime(job, ((JobCreationSpec)sFjbSpec.GetValue(job)).mHoursAvailable);
                    FjbDone(FjbTimed(job), kFjbQuake);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFjbQuake + 2]++; }
            }
            public void AlarmOrig() { }
        }

        // ---- firehandover --------------------------------------------------------------------------------------------------

        static void FjbEnd(FireFightingJob job)
        {
            if (!FjbTry("firehandover", kFjbHand)) return;
            job.LeaveJob(Career.LeaveJobReason.kOwnerBecameInactive);  // EA's own reason and way; no loss of experience
            FjbDone(ActiveFireFighter.sActiveJob != job, kFjbHand);
        }

        public class FjbHandHook
        {
            public void UnselHook()
            {
                UnselOrig();
                try
                {
                    FireFightingJob job = ActiveFireFighter.sActiveJob;
                    if (job != null && FjbNobody(true, FjbCrewSelectable(job))) FjbEnd(job);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFjbHand + 2]++; }
            }
            public void UnselOrig() { }
        }

        // ---- firejobstay ---------------------------------------------------------------------------------------------------

        static int FjbCrewThere(FireFightingJob job)
        {
            FirefighterEmergencySituation s = sFjbSituation.GetValue(job) as FirefighterEmergencySituation;
            int n = 0;
            if (s != null && s.Firefighters != null) foreach (Sim f in s.Firefighters) if (f != null && !f.HasBeenDestroyed && f.LotCurrent == FjbLotOf(job)) n++;
            return n;
        }

        public class FjbStayHook
        {
            public void TimeHook()
            {
                try
                {
                    FireFightingJob job = (object)this as FireFightingJob;
                    if (job != null)
                    {
                        Sim owner = job.Occupation.OwnerDescription == null ? null : job.Occupation.OwnerDescription.CreatedSim;
                        if (FjbGoesOn(owner != null && owner.LotCurrent == FjbLotOf(job), FjbCrewThere(job)) && FjbTry("firejobstay", kFjbStay))
                        {
                            FjbTime(job, ActiveCareer.kTemporaryTimeoutIncreaseForJob);  // as EA does for the owner
                            FjbDone(FjbTimed(job), kFjbStay);
                            return;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFjbStay + 2]++; }
                TimeOrig();
            }
            public void TimeOrig() { }
        }

        // ---- fireoffduty ---------------------------------------------------------------------------------------------------

        static List<ActiveFireFighter> sFjbOff;  // housemates who were off duty when the running call came in

        public class FjbDutyHook
        {
            public void CallHook()
            {
                try { if (ActiveFireFighter.sActiveJob == null) sFjbOff = FjbMates((Job)(object)this, false); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFjbDuty + 2]++; }
                try { CallOrig(); }
                finally { sFjbOff = null; }
            }
            public void CallOrig() { }

            public void StartHook()
            {
                ActiveFireFighter f = (ActiveFireFighter)(object)this;
                if (sFjbOff != null && sFjbOff.Contains(f) && !f.ActivateAlarm && FjbTry("fireoffduty", kFjbDuty)) { FjbDone(true, kFjbDuty); return; }
                StartOrig();
            }
            public void StartOrig() { }
        }

        // ---- firekeepalarm, quakebutton --------------------------------------------------------------------------------------

        static bool FjbCloseNote(FireFightingJob job)
        {
            StyledNotification n = sFjbNote.GetValue(job) as StyledNotification;
            if (n == null) return false;
            sFjbNote.SetValue(job, null);
            n.CloseNow();
            return true;
        }

        public class FjbCleanHook
        {
            public void CleanHook()
            {
                FireFightingJob job = (FireFightingJob)(object)this;
                List<ActiveFireFighter> called = null;
                try
                {
                    if (ActiveFireFighter.sActiveJob != null && ActiveFireFighter.sActiveJob != job && Household.ActiveHousehold != null)
                    {
                        called = new List<ActiveFireFighter>();
                        foreach (Sim s in Household.ActiveHousehold.Sims) { ActiveFireFighter f = s.Occupation as ActiveFireFighter; if (f != null && f.ActivateAlarm) called.Add(f); }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFjbAlarm + 2]++; }
                CleanOrig();
                try
                {
                    // EA takes the call away from every firefighter of the household, whichever emergency it was for
                    if (called != null && called.Count > 0 && ActiveFireFighter.sActiveJob != null && FjbTry("firekeepalarm", kFjbAlarm))
                    {
                        foreach (ActiveFireFighter f in called) f.ActivateAlarm = true;
                        FjbDone(called[0].ActivateAlarm, kFjbAlarm);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFjbAlarm + 2]++; }
                try { if (ShortcutOn("quakebutton")) FjbCloseNote(job); }  // EA does this for the message of a new job, too
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFjbButton + 2]++; }
            }
            public void CleanOrig() { }

            public void ButtonHook()
            {
                FireFightingJob job = (FireFightingJob)(object)this;
                if (ActiveFireFighter.sActiveJob != job && FjbTry("quakebutton", kFjbButton))
                {
                    try { FjbCloseNote(job); FjbDone(true, kFjbButton); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kFjbButton + 2]++; }
                    return;
                }
                ButtonOrig();
            }
            public void ButtonOrig() { }
        }

        // ---- firepromo -----------------------------------------------------------------------------------------------------

        static Occupation sFjbLevel;  // the career that is being promoted right now

        public class FjbPromoHook
        {
            public void LevelHook()
            {
                Occupation was = sFjbLevel;
                sFjbLevel = (Occupation)(object)this;
                try { LevelOrig(); }
                finally { sFjbLevel = was; }
            }
            public void LevelOrig() { }

            public void RemoveHook()
            {
                try
                {
                    if (sFjbLevel == (object)this)
                    {
                        List<AlarmHandle> calls = (List<AlarmHandle>)sFjbSpawn.GetValue(this);
                        bool due = false;
                        if (calls != null) foreach (AlarmHandle h in calls) due |= AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes) > 0f;
                        // the jobs behind these alarms exist already; without the alarm they stay hidden and block a new one
                        if (due && FjbTry("firepromo", kFjbPromo)) { FjbDone(true, kFjbPromo); return; }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFjbPromo + 2]++; }
                RemoveOrig();
            }
            public void RemoveOrig() { }
        }

        // ---- smashroute ----------------------------------------------------------------------------------------------------

        static bool FjbSmashedByOther(GameObject o, Sim a)
        {
            foreach (Sim s in o.ActorsUsingMe) if (s != a && s.CurrentInteraction is ActiveFireFighter.SmashObject) return true;
            return false;
        }

        public class FjbSmashHook
        {
            public bool RunHook()
            {
                ActiveFireFighter.SmashObject i = (ActiveFireFighter.SmashObject)(object)this;
                Sim a = i.Actor;
                GameObject o = i.Target;
                Vector3 size = o.BoundingBox.max - o.BoundingBox.min;
                size.y = 0f;
                float far = Math.Max(size.Length(), 1f);
                if (!ShortcutOn("smashroute"))
                {
                    bool r = RunOrig();
                    if (i.StandardEntryCalled && !o.HasBeenDestroyed && a.GetDistanceToObject(o) > far + 2f) PatchCounters()[kFjbSmash]++;
                    return r;
                }
                // EA's action, with one change: EA stops only when the way failed and the object is not in use
                Route route = a.CreateRoute();
                route.SetOption(Route.RouteOption.DoLineOfSightCheckUserOverride, true);
                route.PlanToPointRadialRange(o.Position, far, far + 0.5f);
                bool there = a.DoRoute(route), taken = o.HasBeenDestroyed || FjbSmashedByOther(o, a);
                if (!there || taken)
                {
                    if (o.HasBeenDestroyed || o.InUse) PatchCounters()[kFjbSmash + 1]++;
                    return false;
                }
                string fx = (string)sFjbSmashFx.GetValue(i) + (far > 1f ? "Medium" : "Small");
                sFjbSmashFx.SetValue(i, fx);
                i.StandardEntry();
                i.EnterStateMachine("smashObjects", "Enter", "x");
                i.AddPersistentScriptEventHandler(2001u, i.TriggerSmashVisualEffect);
                i.AnimateSim("Loop");
                float[] range = (float[])sFjbSmashTime.GetValue(null);
                float time = RandomUtil.GetFloat(range[0], range[1]);
                i.BeginCommodityUpdates();
                bool ok = i.DoTimedLoop(time, ExitReason.Default);
                i.EndCommodityUpdates(ok);
                i.AnimateSim("Stop");
                i.StandardExit();
                if (ok)
                {
                    foreach (Fire f in Sims3.Gameplay.Queries.GetObjects<Fire>(o.Position, (float)sFjbSmashRadius.GetValue(null))) f.ExtinguishFire();
                    Simulator.Sleep(0u);
                    if (o.LotCurrent.FireManager.FireCount == 0)
                    {
                        Occupation.SimCompletedTask(a, TaskId.Fires, null);
                        Occupation.SimCompletedTask(a, TaskId.IsolatedFires, null);
                    }
                    if (!o.LotCurrent.FireManager.HasMajorWindowFires()) Occupation.SimCompletedTask(a, TaskId.WindowFires, null);
                    VisualEffect v = VisualEffect.Create(fx);
                    v.SetPosAndOrient(o.Position, o.ForwardVector, o.UpVector);
                    v.SubmitOneShotEffect(VisualEffect.TransitionType.SoftTransition);
                    o.FadeOut(true, true);
                }
                return ok;
            }
            public bool RunOrig() { return false; }
        }

        // ---- fireleave -----------------------------------------------------------------------------------------------------

        public class FjbLeaveHook
        {
            public void LeaveHook(Career.LeaveJobReason reason)
            {
                try
                {
                    ActiveFireFighter f = (ActiveFireFighter)(object)this;
                    if (f.mEmergencyVehicleGuid != ObjectGuid.InvalidObjectGuid && !(f.GetEmergencyVehicle() is Sims3.Gameplay.Objects.Vehicles.FireEngine) && FjbTry("fireleave", kFjbLeave))
                    {
                        f.mEmergencyVehicleGuid = ObjectGuid.InvalidObjectGuid;  // nothing to give back; EA's next step reads the engine without a look
                        FjbDone(true, kFjbLeave);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFjbLeave + 2]++; }
                LeaveOrig(reason);
            }
            public void LeaveOrig(Career.LeaveJobReason reason) { }
        }

        // ---- quakesub ------------------------------------------------------------------------------------------------------

        public class FjbSubHook
        {
            public void PushHook(int numJobsAlreadyCompleted)
            {
                NullReferenceException none = null;
                try { PushOrig(numJobsAlreadyCompleted); return; }
                catch (NullReferenceException e) { none = e; }
                // no lot for the next call: EA goes on without a look. The series ends here, with EA's own last message.
                if (!FjbTry("quakesub", kFjbSub)) throw none;
                try
                {
                    Sim s = ((Occupation)(object)this).OwnerSim;
                    if (s != null) s.ShowTNSIfSelectable(TNSNames.AllEarthquakeJobsCompleted, s, null, s);
                    FjbDone(true, kFjbSub);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFjbSub + 2]++; }
            }
            public void PushOrig(int numJobsAlreadyCompleted) { }
        }
    }
}
