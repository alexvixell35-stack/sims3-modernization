using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // The shared base of all careers with jobs on the map (docs/9200). Thirteen switches, all ON by default. No tuning value
    // changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   jobtagoffhours    [79000-79002] jobs the data shows outside working hours stay on the map at the end of the shift
    //   jobshiftend       [79003-79005] the end of the shift does not take away the job the Sim is working on
    //   jobreselect       [79006-79008] back in a household, its jobs are on the map again in working hours
    //   jobontheway       [79009-79011] a job does not run out while the Sim is on the way to it
    //   jobendnote        [79012-79014] a job that was started and is lost says so
    //   jobtaskpay        [79015-79017] a task done by a Sim without a job does not break the pay of the worker
    //   jobcooldown       [79018-79020] the waiting times between jobs hold again after the offers of the day are made
    //   jobstars          [79021-79023] a badly done job shows one star, not five
    //   jobxpzero         [79024-79026] the experience bar is drawn again when experience falls to zero
    //   jobpension        [79027-79029] the pension after a return to an old career counts the days of both times
    //   jobnoticeall      [79030-79032] a second and third job of the day are announced, too (doctor, film)
    //   jobmusic          [79033-79035] job music stops in map view after a load, and does not come back in another game
    //   jobbutton         [79036-79038] the button of an offer that cannot be done now does nothing instead of an error
    public static partial class Fixes
    {
        const int kJbsOff = 79000, kJbsEnd = 79003, kJbsBack = 79006, kJbsWay = 79009, kJbsNote = 79012, kJbsTask = 79015, kJbsCool = 79018, kJbsStars = 79021, kJbsZero = 79024, kJbsPension = 79027, kJbsMore = 79030, kJbsMusic = 79033, kJbsButton = 79036;
        const BindingFlags kJbsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). JbsDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool JbsTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void JbsDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool JbsHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void JbsHoursFn(float hours);
        delegate void JbsVoidFn();

        static readonly FieldInfo sJbsSpec = typeof(Job).GetField("Specification", kJbsAll), sJbsTag = typeof(Job).GetField("bMapTagEnabled", kJbsAll), sJbsTagFirst = typeof(Job).GetField("bMapTagFirstEnabled", kJbsAll),
            sJbsTimeout = typeof(Job).GetField("mTimeoutAlarmHandle", kJbsAll), sJbsListener = typeof(Occupation).GetField("mTaskEventListener", kJbsAll), sJbsChance = typeof(Occupation).GetField("sChanceToIgnoreCooldown", kJbsAll),
            sJbsXp = typeof(XpBasedCareer).GetField("mXp", kJbsAll), sJbsGoJob = typeof(GoToOccupationJobLocation).GetField("mJob", kJbsAll), sJbsMapEvent = typeof(CameraController).GetField("OnCameraMapViewEnabledCallback", kJbsAll);
        static readonly MethodInfo sJbsSetTimeout = typeof(Job).GetMethod("SetTimeoutAlarm", kJbsAll, null, new Type[] { typeof(float) }, null), sJbsAnnounce = typeof(Job).GetMethod("DoShowJobAvailableTNS", kJbsAll, null, Type.EmptyTypes, null),
            sJbsMapHandler = typeof(Job).GetMethod("OnCameraMapViewEnabledCallback", kJbsAll, null, new Type[] { typeof(bool) }, null);
        static bool sJbsQuit;

        static void ApplyJobBase()
        {
            bool spec = JbsHave("jobbase", sJbsSpec, "Job.Specification") && JbsHave("jobbase", sJbsTag, "Job.bMapTagEnabled");
            // one method for two switches; each reads its own switch
            if (spec && (ShortcutOn("jobtagoffhours") || ShortcutOn("jobshiftend")))
            {
                Patch(typeof(Job), "FinishDayAtWork", Type.EmptyTypes, typeof(JbsDayHook), "DayHook", "DayOrig");
                if (ShortcutOn("jobshiftend")) Patch(typeof(Occupation), "ClearCurrentJobLocationIfNecessary", Type.EmptyTypes, typeof(JbsClearHook), "ClearHook", "ClearOrig");
            }
            if (ShortcutOn("jobreselect") && spec && JbsHave("jobreselect", sJbsTagFirst, "Job.bMapTagFirstEnabled") && JbsHave("jobreselect", sJbsTimeout, "Job.mTimeoutAlarmHandle"))
                Patch(typeof(ActiveCareer), "OnOwnerBecameSelectable", Type.EmptyTypes, typeof(JbsBackHook), "BackHook", "BackOrig");
            if ((ShortcutOn("jobontheway") || ShortcutOn("jobendnote")) && spec && JbsHave("jobontheway", sJbsSetTimeout, "Job.SetTimeoutAlarm"))
                Patch(typeof(Job), "OnJobTimeout", Type.EmptyTypes, typeof(JbsTimeHook), "TimeHook", "TimeOrig");
            if (ShortcutOn("jobendnote") && spec && JbsHave("jobendnote", sJbsGoJob, "GoToOccupationJobLocation.mJob"))
                Patch(typeof(GoToOccupationJobLocation), "Run", Type.EmptyTypes, typeof(JbsGoHook), "GoHook", "GoOrig");
            if (ShortcutOn("jobtaskpay") && JbsHave("jobtaskpay", sJbsListener, "Occupation.mTaskEventListener"))
                Patch(typeof(Occupation), "OnSimCompletedOccupationTask", new Type[] { typeof(Event) }, typeof(JbsTaskHook), "TaskHook", "TaskOrig");
            if (ShortcutOn("jobcooldown") && JbsHave("jobcooldown", sJbsChance, "Occupation.sChanceToIgnoreCooldown"))
                Patch(typeof(Occupation), "CreateJobsForRandomCustomers", Type.EmptyTypes, typeof(JbsCoolHook), "CreateHook", "CreateOrig");
            if (ShortcutOn("jobstars"))
                Patch(typeof(ActiveCareer), "ShowJobCompletionXpEffect", new Type[] { typeof(Sim), typeof(string), typeof(float), typeof(int), typeof(int), typeof(int) }, typeof(JbsStarHook), "StarHook", "StarOrig");
            if (ShortcutOn("jobxpzero") && JbsHave("jobxpzero", sJbsXp, "XpBasedCareer.mXp"))
                Patch(typeof(XpBasedCareer), "UpdateXp", new Type[] { typeof(float), typeof(bool) }, typeof(JbsZeroHook), "ZeroHook", "ZeroOrig");
            if (ShortcutOn("jobpension"))
            {
                Patch(typeof(XpBasedCareer), "OnRejoiningQuitCareer", Type.EmptyTypes, typeof(JbsPensionHook), "RejoinHook", "RejoinOrig");
                Patch(typeof(ActiveCareer), "SetAttributesForNewJob", new Type[] { typeof(CareerLocation), typeof(ulong), typeof(bool) }, typeof(JbsPensionHook), "NewHook", "NewOrig");
                Patch(typeof(ActiveCareer), "LeaveJobNow", new Type[] { typeof(Career.LeaveJobReason) }, typeof(JbsPensionHook), "LeaveHook", "LeaveOrig");
                Patch(typeof(ActiveCareer), "PensionAmount", Type.EmptyTypes, typeof(JbsPensionHook), "AmountHook", "AmountOrig");
            }
            if (ShortcutOn("jobnoticeall") && JbsHave("jobnoticeall", sJbsAnnounce, "Job.DoShowJobAvailableTNS"))
                Patch(typeof(Job), "ShowJobAvailableTns", Type.EmptyTypes, typeof(JbsAllHook), "ShowHook", "ShowOrig");
            if (ShortcutOn("jobmusic") && JbsHave("jobmusic", sJbsMapHandler, "Job.OnCameraMapViewEnabledCallback") && JbsHave("jobmusic", sJbsMapEvent, "CameraController.OnCameraMapViewEnabledCallback"))
            {
                Patch(typeof(Job), "PersistPostLoad", Type.EmptyTypes, typeof(JbsMusicHook), "LoadHook", "LoadOrig");
                if (!sJbsQuit) { sJbsQuit = true; World.OnWorldQuitEventHandler += delegate { JbsWorldQuit(); }; }
            }
            if (ShortcutOn("jobbutton") && spec)
                Patch(typeof(Job), "PushPerformJob", Type.EmptyTypes, typeof(JbsButtonHook), "PushHook", "PushOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The shift ends: does the tag of this job stay?
        internal static bool JbsStay(bool dataSaysSo, bool workingHere) { return dataSaysSo || workingHere; }

        // Days that count for the pension: this time in the career plus the time before.
        internal static long JbsDays(long hired, long until, long before) { return until - hired + before; }

        // Experience below the lowest value of the level is worth the lowest number of stars, whatever the width of the range is.
        internal static float JbsStarXp(float xp, int low) { return xp < low ? Math.Min(xp, 0f) : xp; }

        // ---- shared ----------------------------------------------------------------------------------------------------------

        static JobCreationSpec JbsSpecOf(Job job) { return (JobCreationSpec)sJbsSpec.GetValue(job); }
        static bool JbsShown(Job job) { return (bool)sJbsTag.GetValue(job); }
        // Emergencies, classes and gigs have rules of their own.
        static bool JbsPlain(Job job) { return job != null && !(job is FireFightingJob) && !(job is AcademicJob) && !(job is Gig); }

        // EA's own idea of "still at this job" (Occupation.ClearCurrentJobLocationIfNecessary).
        static bool JbsWorking(Occupation o, Job job)
        {
            Sim s = o.OwnerSim;
            Lot lot = JbsSpecOf(job).mLot;
            return s != null && lot != null && o.CurrentJob == job && (s.LotCurrent == lot || s.CurrentInteraction != null && s.CurrentInteraction.GetTargetLot() == lot);
        }

        // ---- jobtagoffhours, jobshiftend --------------------------------------------------------------------------------------

        public class JbsDayHook
        {
            public void DayHook()
            {
                Job job = (Job)(object)this;
                try
                {
                    Occupation o = job.Occupation;
                    // a Sim of a household the player leaves loses all tags, as EA wants it
                    if (JbsPlain(job) && o != null && JbsShown(job) && o.IsOwnerSelectable())
                    {
                        JobStaticData d = JbsSpecOf(job).JobStaticData;
                        if (JbsStay(d != null && d.MapTagShowInOffHours, false) && JbsTry("jobtagoffhours", kJbsOff)) { JbsDone(JbsShown(job), kJbsOff); return; }
                        if (JbsStay(false, JbsWorking(o, job)) && JbsTry("jobshiftend", kJbsEnd)) { JbsDone(JbsShown(job), kJbsEnd); return; }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbsEnd + 2]++; }
                DayOrig();
            }
            public void DayOrig() { }
        }

        public class JbsClearHook
        {
            public void ClearHook()
            {
                Occupation o = (Occupation)(object)this;
                Job job = o.CurrentJob;
                ClearOrig();
                try
                {
                    // the Sim leaves after hours: now the tag goes, as it would have at the end of the shift
                    if (!JbsPlain(job) || !ShortcutOn("jobshiftend") || o.CurrentJob != null || !JbsShown(job)) return;
                    JobStaticData d = JbsSpecOf(job).JobStaticData;
                    if (d != null && d.MapTagShowInOffHours) return;
                    job.FinishDayAtWork();
                    if (o.OwnerSim != null && o.OwnerSim.MapTagManager != null) o.OwnerSim.MapTagManager.DisableMapTagsForActiveCareer();
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbsEnd + 2]++; }
            }
            public void ClearOrig() { }
        }

        // ---- jobreselect -----------------------------------------------------------------------------------------------------

        public class JbsBackHook
        {
            public void BackHook()
            {
                BackOrig();
                try
                {
                    ActiveCareer o = (ActiveCareer)(object)this;
                    if (o.JobCount == 0 || o.IsDayOff || Sims3.Gameplay.GameStates.IsTravelling || GameUtils.IsOnVacation() || !o.IsOwnerSelectable()) return;
                    bool shift = o.IsWorkHour(SimClock.CurrentTime());
                    int hidden = 0, shown = 0;
                    foreach (Job job in new List<Job>(o.Jobs))
                    {
                        JobCreationSpec spec = JbsSpecOf(job);
                        if (!JbsPlain(job) || JbsShown(job) || spec.JobStaticData == null || !shift && !(spec.JobStaticData.MapTagShowInOffHours && ShortcutOn("jobtagoffhours"))) continue;
                        if (spec.mCustomerType == JobCustomerType.Random && SimClock.ElapsedTime(TimeUnit.Hours, spec.mStartTime) < 0f) continue;  // its own alarm comes later
                        hidden++;
                        if (!ShortcutOn("jobreselect")) continue;
                        if (hidden == 1 && o.OwnerSim.MapTagManager != null) o.OwnerSim.MapTagManager.UpdateActiveCareerMapTags(JbsLots(o));
                        // its alarm rang while nobody could see it: announce it now, with its full time
                        // (EA's method for that does nothing for a job without a random customer; that one has its tag from the start of the day)
                        if (spec.mCustomerType == JobCustomerType.Random && !(bool)sJbsTagFirst.GetValue(job) && (AlarmHandle)sJbsTimeout.GetValue(job) == AlarmHandle.kInvalidHandle) job.MakeMapTagForRandomJobVisible();
                        else job.StartDayAtWork();
                        if (JbsShown(job)) shown++;
                    }
                    if (hidden > 0 && JbsTry("jobreselect", kJbsBack)) JbsDone(shown == hidden, kJbsBack);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbsBack + 2]++; }
            }
            public void BackOrig() { }
        }

        static Dictionary<Lot, Job> JbsLots(Occupation o)
        {
            Dictionary<Lot, Job> d = new Dictionary<Lot, Job>();
            foreach (Job job in o.Jobs) d[JbsSpecOf(job).mLot] = job;
            return d;
        }

        // ---- jobontheway, jobendnote -------------------------------------------------------------------------------------------

        // A started job is gone: one message. A client says it with EA's own words, any other job with its title.
        static bool JbsTell(Job job)
        {
            Sim s = job.Occupation == null ? null : job.Occupation.OwnerSim;
            if (s == null || !s.IsSelectable) return false;
            Stylist.Makeover m = job as Stylist.Makeover;
            if (m != null && m.MakeoverTarget != null && !m.MakeoverTarget.HasBeenDestroyed) { s.ShowTNSIfSelectable(TNSNames.StylistJobUnexpectedError, m.MakeoverTarget, s, m.MakeoverTarget, s); return true; }
            s.ShowTNSIfSelectable(s.FirstName + " has lost a job: " + job.JobTitle + ". It is no longer available.", StyledNotification.NotificationStyle.kGameMessageNegative, ObjectGuid.InvalidObjectGuid, s.ObjectId);
            return true;
        }

        static bool JbsGone(Job job)
        {
            if (job.Occupation == null || job.Occupation.JobCount == 0) return true;
            foreach (Job j in job.Occupation.Jobs) if (j == job) return false;
            return true;
        }

        public class JbsTimeHook
        {
            public void TimeHook()
            {
                Job job = (Job)(object)this;
                bool tell = false;
                try
                {
                    Occupation o = job.Occupation;
                    if (JbsPlain(job) && o != null)
                    {
                        Sim s = o.OwnerSim;
                        Lot lot = JbsSpecOf(job).mLot;
                        InteractionInstance now = s == null || s.InteractionQueue == null ? null : s.InteractionQueue.GetCurrentInteraction();
                        if (s != null && lot != null && s.LotCurrent != lot && now != null && !now.Autonomous && now.GetTargetLot() == lot && JbsTry("jobontheway", kJbsWay))
                        {
                            // EA gives a Sim who is there this extra time, again and again
                            ((JbsHoursFn)Bind(typeof(JbsHoursFn), job, sJbsSetTimeout))(ActiveCareer.kTemporaryTimeoutIncreaseForJob);
                            JbsDone(true, kJbsWay);
                            return;
                        }
                        tell = o.CurrentJob == job || job.HasBeenSetup && !(job is GenericRabbitHoleJob);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbsWay + 2]++; }
                TimeOrig();
                try { if (tell && JbsGone(job) && JbsTry("jobendnote", kJbsNote)) { JbsTell(job); JbsDone(true, kJbsNote); } }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbsNote + 2]++; }
            }
            public void TimeOrig() { }
        }

        public class JbsGoHook
        {
            public bool GoHook()
            {
                bool r = GoOrig();
                try
                {
                    Job job = r ? null : sJbsGoJob.GetValue(this) as Job;
                    // the set-up found nobody to work for, and EA took the job away
                    if (JbsPlain(job) && !job.HasBeenSetup && JbsGone(job) && JbsTry("jobendnote", kJbsNote)) { JbsTell(job); JbsDone(true, kJbsNote); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbsNote + 2]++; }
                return r;
            }
            public bool GoOrig() { return false; }
        }

        // ---- jobtaskpay ------------------------------------------------------------------------------------------------------

        public class JbsTaskHook
        {
            public ListenerAction TaskHook(Event e)
            {
                object was = sJbsListener.GetValue(this);
                ListenerAction r = TaskOrig(e);
                // EA answers "keep" and forgets the handle: later there are two listeners, or one nobody can take away
                if (r == ListenerAction.Keep && was != null && sJbsListener.GetValue(this) == null && JbsTry("jobtaskpay", kJbsTask))
                {
                    sJbsListener.SetValue(this, was);
                    JbsDone(sJbsListener.GetValue(this) != null, kJbsTask);
                }
                return r;
            }
            public ListenerAction TaskOrig(Event e) { return ListenerAction.Keep; }
        }

        // ---- jobcooldown -----------------------------------------------------------------------------------------------------

        public class JbsCoolHook
        {
            public void CreateHook()
            {
                try { CreateOrig(); }
                finally
                {
                    if ((float)sJbsChance.GetValue(null) != 0f && JbsTry("jobcooldown", kJbsCool)) { sJbsChance.SetValue(null, 0f); JbsDone(true, kJbsCool); }
                }
            }
            public void CreateOrig() { }
        }

        // ---- jobstars --------------------------------------------------------------------------------------------------------

        public class JbsStarHook
        {
            public static void StarHook(Sim sim, string icon, float xpGained, int lowEndXP, int highEndXP, int moneyEarned)
            {
                float xp = JbsStarXp(xpGained, lowEndXP);
                // with a first step above the lowest star this message is wrong
                if (xp != xpGained && highEndXP > lowEndXP && xpGained / (highEndXP - lowEndXP) > XpBasedCareer.kJobCompletionXPGainScale[0] && JbsTry("jobstars", kJbsStars)) { xpGained = xp; JbsDone(true, kJbsStars); }
                StarOrig(sim, icon, xpGained, lowEndXP, highEndXP, moneyEarned);
            }
            public static void StarOrig(Sim sim, string icon, float xpGained, int lowEndXP, int highEndXP, int moneyEarned) { }
        }

        // ---- jobxpzero -------------------------------------------------------------------------------------------------------

        public class JbsZeroHook
        {
            public void ZeroHook(float xp, bool fromSkillGain)
            {
                float was = (float)sJbsXp.GetValue(this);
                ZeroOrig(xp, fromSkillGain);
                try
                {
                    if (was <= 0f || (float)sJbsXp.GetValue(this) != 0f || xp >= 0f) return;
                    Occupation o = (Occupation)(object)this;
                    CareerManager m = o.OwnerDescription == null ? null : o.OwnerDescription.CareerManager;
                    if (m != null && JbsTry("jobxpzero", kJbsZero)) { m.UpdatePerformanceUI(o); JbsDone(true, kJbsZero); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbsZero + 2]++; }
            }
            public void ZeroOrig(float xp, bool fromSkillGain) { }
        }

        // ---- jobpension ------------------------------------------------------------------------------------------------------

        // The time of an earlier stay in the career is kept as a negative leaving date while the Sim works there again (EA never
        // writes one, and reads this field for the pension only). On leaving, it goes into the hire date, so EA's own sum is right.
        static readonly Dictionary<Occupation, long> sJbsBefore = new Dictionary<Occupation, long>();

        public class JbsPensionHook
        {
            public bool RejoinHook()
            {
                Occupation o = (Occupation)(object)this;
                sJbsBefore.Clear();
                if (o is ActiveCareer && o.mDateLeftOccupation.Ticks > o.mDateHired.Ticks) sJbsBefore[o] = o.mDateLeftOccupation.Ticks - o.mDateHired.Ticks;
                return RejoinOrig();
            }
            public bool RejoinOrig() { return false; }

            public void NewHook(CareerLocation location, ulong lotId, bool bRequestFromCharacterImport)
            {
                NewOrig(location, lotId, bRequestFromCharacterImport);
                Occupation o = (Occupation)(object)this;
                long before;
                if (!sJbsBefore.TryGetValue(o, out before)) return;
                sJbsBefore.Clear();
                if (JbsTry("jobpension", kJbsPension)) { o.mDateLeftOccupation = new DateAndTime(-before); JbsDone(true, kJbsPension); }
            }
            public void NewOrig(CareerLocation location, ulong lotId, bool bRequestFromCharacterImport) { }

            public void LeaveHook(Career.LeaveJobReason reason)
            {
                Occupation o = (Occupation)(object)this;
                long before = Math.Max(0L, -o.mDateLeftOccupation.Ticks);
                LeaveOrig(reason);
                if (before > 0L && o.mDateLeftOccupation.Ticks > 0L) o.mDateHired = new DateAndTime(o.mDateHired.Ticks - before);
            }
            public void LeaveOrig(Career.LeaveJobReason reason) { }

            public int AmountHook()
            {
                Occupation o = (Occupation)(object)this;
                DateAndTime left = o.mDateLeftOccupation, hired = o.mDateHired;
                // zero: never left; later than the hire date: EA's sum is right
                if (left.Ticks == 0L || left.Ticks > hired.Ticks || !JbsTry("jobpension", kJbsPension)) return AmountOrig();
                try
                {
                    // hired again: count until now, plus the days before if they are known
                    o.mDateLeftOccupation = new DateAndTime(0L);
                    o.mDateHired = new DateAndTime(SimClock.CurrentTicks - JbsDays(hired.Ticks, SimClock.CurrentTicks, Math.Max(0L, -left.Ticks)));
                    int r = AmountOrig();
                    JbsDone(r >= 0, kJbsPension);
                    return r;
                }
                finally { o.mDateLeftOccupation = left; o.mDateHired = hired; }
            }
            public int AmountOrig() { return 0; }
        }

        // ---- jobnoticeall ----------------------------------------------------------------------------------------------------

        public class JbsAllHook
        {
            public void ShowHook()
            {
                ShowOrig();
                try
                {
                    Job job = (Job)(object)this;
                    Occupation o = job.Occupation;
                    if (!JbsPlain(job) || o == null || o is ActiveCareer || o.NumActiveJobs < 2 || !o.IsOwnerSelectable() || !JbsTry("jobnoticeall", kJbsMore)) return;
                    ((JbsVoidFn)Bind(typeof(JbsVoidFn), job, sJbsAnnounce))();
                    JbsDone(true, kJbsMore);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbsMore + 2]++; }
            }
            public void ShowOrig() { }
        }

        // ---- jobmusic --------------------------------------------------------------------------------------------------------

        static bool JbsHears(Job job)
        {
            Delegate d = sJbsMapEvent.GetValue(null) as Delegate;
            if (d != null) foreach (Delegate h in d.GetInvocationList()) if (ReferenceEquals(h.Target, job)) return true;
            return false;
        }

        // The event is static: jobs, shells and placed objects of the world that ends would hear it in the next one.
        internal static int JbsWorldQuit()
        {
            int n = 0;
            try
            {
                Delegate d = sJbsMapEvent.GetValue(null) as Delegate;
                if (d == null) return 0;
                foreach (Delegate h in d.GetInvocationList())
                {
                    if (!(h.Target is Job) && !(h.Target is GameObject)) continue;
                    if (!JbsTry("jobmusic", kJbsMusic)) return n;
                    CameraController.OnCameraMapViewEnabledCallback -= (CameraController.CameraMapViewEnabledHandler)h;
                    n++;
                }
                if (n > 0) JbsDone(true, kJbsMusic);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kJbsMusic + 2]++; }
            return n;
        }

        public class JbsMusicHook
        {
            public void LoadHook()
            {
                LoadOrig();
                try
                {
                    Job job = (Job)(object)this;
                    // EA subscribes when a job is set up; the event itself is not in the save
                    if (!job.HasBeenSetup || job is GenericRabbitHoleJob || JbsHears(job) || !JbsTry("jobmusic", kJbsMusic)) return;
                    CameraController.OnCameraMapViewEnabledCallback += (CameraController.CameraMapViewEnabledHandler)Bind(typeof(CameraController.CameraMapViewEnabledHandler), job, sJbsMapHandler);
                    JbsDone(JbsHears(job), kJbsMusic);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbsMusic + 2]++; }
            }
            public void LoadOrig() { }
        }

        // ---- jobbutton -------------------------------------------------------------------------------------------------------

        public class JbsButtonHook
        {
            public void PushHook()
            {
                Job job = (Job)(object)this;
                Occupation o = job.Occupation;
                Lot lot = JbsSpecOf(job).mLot;
                // EA gets no action for a job that is not on the map right now, and puts the nothing into the queue
                if (o != null && o.OwnerDescription != null && o.OwnerDescription.CreatedSim != null && (lot == null || o.FindJobForLot(lot, true) != job) && JbsTry("jobbutton", kJbsButton))
                {
                    JbsDone(true, kJbsButton);
                    return;
                }
                PushOrig();
            }
            public void PushOrig() { }
        }
    }
}
