using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Clinics, house calls and lectures (docs/9201). Eleven switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   clinicclosing     [79060-79062] patients still waiting when a clinic closes do not count against the doctor
    //   clinicagain       [79063-79065] a clinic whose trip was cancelled can be held after all
    //   clinicend         [79066-79068] a clinic ends on time, also when the doctor was reset
    //   clinicquit        [79069-79071] quitting, being fired or retiring during a clinic or an emergency ends it cleanly
    //   housecallstale    [79072-79074] a house call does not go to a patient who died, moved or belongs to another call
    //   housecallpatient  [79075-79077] a house call picks a patient who is at home and awake, not one at work and not a pet
    //   housecallhold     [79078-79080] the patient waits again after a break while the doctor is on the way or there
    //   lecturecount      [79081-79083] a lecture that runs over the end of the day counts once
    //   lecturehour       [79084-79086] the lectures of the day are counted at the end of the shift the teacher has now
    //   autographload     [79087-79089] a game saved during an autograph session loads without an error
    //   autographclosing  [79090-79092] fans still waiting when an autograph session closes are not turned down
    public static partial class Fixes
    {
        const int kClnClose = 79060, kClnAgain = 79063, kClnEnd = 79066, kClnQuit = 79069, kClnStale = 79072, kClnPatient = 79075, kClnHold = 79078, kClnLecture = 79081, kClnHour = 79084, kClnFans = 79087, kClnFanEnd = 79090;
        const BindingFlags kClnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). ClnDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool ClnTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void ClnDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool ClnHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate bool ClnSimFn(Sim s);

        static readonly Type sClnTrip = typeof(VaccinationSessionSituation).GetNestedType("RouteEveryoneToLot", BindingFlags.Public | BindingFlags.NonPublic), sClnTone = typeof(Education.GiveLectures);
        static readonly FieldInfo sClnTasks = typeof(Job).GetField("mTasks", kClnAll), sClnPending = typeof(Job).GetField("mPendingTasks", kClnAll), sClnSituation = typeof(MedicalJob).GetField("mSituation", kClnAll), sClnSpec = typeof(Job).GetField("Specification", kClnAll),
            sClnFull = typeof(VaccinationSessionSituation).GetField("mRanFullDuration", kClnAll), sClnPatientOf = typeof(Medical).GetField("mHouseCallSim", kClnAll), sClnHome = typeof(Medical).GetField("mHouseCallLot", kClnAll),
            sClnBefore = typeof(Education.GiveLectures).GetField("mLecturesHeldBeforeStartOfTone", kClnAll), sClnLectures = typeof(Education).GetField("mUpdateLecturesHeldHandle", kClnAll),
            sClnFanList = typeof(AutographSessionSituation).GetField("mAutographSeekers", kClnAll), sClnFanPause = typeof(AutographSessionSituation).GetField("mInterruptedAutographSeekers", kClnAll),
            sClnDoctors = typeof(MedicalEmergencySituation).GetField("mDoctors", kClnAll);
        static readonly MethodInfo sClnValid = typeof(Medical).GetMethod("IsValidTarget", kClnAll, null, new Type[] { typeof(Sim) }, null), sClnMap = typeof(Job).GetMethod("OnCameraMapViewEnabledCallback", kClnAll, null, new Type[] { typeof(bool) }, null);
        static readonly PropertyInfo sClnMarks = typeof(VaccinationSessionSituation).GetProperty("SuccessRatingThreshold", kClnAll);
        static bool sClnWorld;

        static void ApplyClinics()
        {
            bool job = ClnHave("clinics", sClnTasks, "Job.mTasks") && ClnHave("clinics", sClnPending, "Job.mPendingTasks") && ClnHave("clinics", sClnSituation, "MedicalJob.mSituation") && ClnHave("clinics", sClnSpec, "Job.Specification");
            if (ShortcutOn("clinicclosing"))
                Patch(typeof(Sim.AskForVaccination), "FailSequence", Type.EmptyTypes, typeof(ClnFailHook), "FailHook", "FailOrig");
            if (ShortcutOn("autographclosing"))
                Patch(typeof(Sim.AskForAutograph), "FailSequence", Type.EmptyTypes, typeof(ClnFanHook), "FanHook", "FanOrig");
            if (ShortcutOn("clinicagain") && job && ClnHave("clinicagain", sClnTrip, "VaccinationSessionSituation+RouteEveryoneToLot") && ClnHave("clinicagain", sClnMap, "Job.OnCameraMapViewEnabledCallback"))
                Patch(typeof(VaccinationSessionSituation).GetNestedType("RouteEveryoneToLot", kClnAll), "OnVaccinatorRouteFail", new Type[] { typeof(Sim), typeof(float) }, typeof(ClnTripHook), "TripHook", "TripOrig");
            if (ShortcutOn("clinicend") && ClnHave("clinicend", sClnFull, "VaccinationSessionSituation.mRanFullDuration"))
                Patch(typeof(VaccinationSessionSituation), "SetVaccinatorArrived", Type.EmptyTypes, typeof(ClnEndHook), "ArriveHook", "ArriveOrig");
            if (ShortcutOn("clinicquit") && ClnHave("clinicquit", sClnMarks, "VaccinationSessionSituation.SuccessRatingThreshold") && ClnHave("clinicquit", sClnDoctors, "MedicalEmergencySituation.mDoctors"))
            {
                Patch(typeof(VaccinationSessionSituation), "GetLocalizedFlavorTextAndCalculateBonus", Type.EmptyTypes, typeof(ClnQuitHook), "BonusHook", "BonusOrig");
                Patch(typeof(MedicalEmergencySituation), "Finish", Type.EmptyTypes, typeof(ClnQuitHook), "FinishHook", "FinishOrig");
            }
            bool call = ClnHave("housecall", sClnPatientOf, "Medical.mHouseCallSim") && ClnHave("housecall", sClnHome, "Medical.mHouseCallLot") && ClnHave("housecall", sClnValid, "Medical.IsValidTarget");
            // one method for two switches, one for three; each reads its own switch
            if (call && (ShortcutOn("housecallstale") || ShortcutOn("housecallpatient")))
                Patch(typeof(Medical), "GetSimToFollowUp", Type.EmptyTypes, typeof(ClnCallHook), "PickHook", "PickOrig");
            if (call && job && (ShortcutOn("housecallstale") || ShortcutOn("housecallhold")))
                Patch(typeof(MedicalJob), "SetupTask", new Type[] { typeof(TaskId) }, typeof(ClnTaskHook), "SetupHook", "SetupOrig");
            if (ShortcutOn("lecturecount") && ClnHave("lecturecount", sClnBefore, "GiveLectures.mLecturesHeldBeforeStartOfTone"))
                Patch(typeof(Education), "LecturesGivenCallback", Type.EmptyTypes, typeof(ClnLectureHook), "CountHook", "CountOrig");
            if (ShortcutOn("lecturehour") && ClnHave("lecturehour", sClnLectures, "Education.mUpdateLecturesHeldHandle"))
                Patch(typeof(Education), "UpdateLecturesHeldAlarm", Type.EmptyTypes, typeof(ClnHourHook), "HourHook", "HourOrig");
            if (ShortcutOn("autographload") && ClnHave("autographload", sClnFanList, "AutographSessionSituation.mAutographSeekers") && ClnHave("autographload", sClnFanPause, "AutographSessionSituation.mInterruptedAutographSeekers"))
                Patch(typeof(AutographSessionSituation), "PostLoad", Type.EmptyTypes, typeof(ClnFansHook), "LoadHook", "LoadOrig");
            if (!sClnWorld && job && (ShortcutOn("clinicagain") || ShortcutOn("clinicend") || ShortcutOn("housecallhold")))
            {
                sClnWorld = true;
                World.OnWorldLoadFinishedEventHandler += delegate
                {
                    try { if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(10f, TimeUnit.Minutes, ClnLoadPass, "Ts3Fixes.clinics", AlarmType.NeverPersisted, null); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kClnAgain + 2]++; }
                };
                World.OnWorldQuitEventHandler += delegate { sClnPulse = AlarmHandle.kInvalidHandle; };
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // How good a patient for a house call is: awake at home first, then at home, then anywhere but at work.
        internal static int ClnRank(bool pet, bool atHome, bool awake, bool atWork) { return pet ? -1 : atWork ? 0 : !atHome ? 1 : awake ? 3 : 2; }

        // The day of the lectures ends in the middle of one: from which count must the running tone measure, so that it goes on
        // where it was? (EA: due = lectures of the tone so far > today - start)
        internal static int ClnToneStart(int today, int start) { return -(today - start); }

        // ---- shared ----------------------------------------------------------------------------------------------------------

        static IEnumerable<Medical> ClnDoctors()
        {
            List<Medical> list = new List<Medical>();
            if (Household.ActiveHousehold != null) foreach (Sim s in Household.ActiveHousehold.Sims) { Medical m = s.Occupation as Medical; if (m != null && m.OwnerSim == s) list.Add(m); }
            return list;
        }

        static bool ClnIsClinic(Job job) { return job is MedicalJob && (job.Id == JobId.Innoculation || job.Id == JobId.FreeClinic); }

        // ---- clinicclosing, autographclosing ----------------------------------------------------------------------------------

        public class ClnFailHook
        {
            public void FailHook()
            {
                Sim.AskForVaccination i = (Sim.AskForVaccination)(object)this;
                // the clinic told everybody to go: nobody was refused
                if (i.VaccinationSessionSituation != null && i.VaccinationSessionSituation.SituationExited && ClnTry("clinicclosing", kClnClose)) { ClnDone(true, kClnClose); return; }
                FailOrig();
            }
            public void FailOrig() { }
        }

        public class ClnFanHook
        {
            public void FanHook()
            {
                Sim.AskForAutograph i = (Sim.AskForAutograph)(object)this;
                if (i.AutographSessionSituation != null && i.AutographSessionSituation.SituationExited && ClnTry("autographclosing", kClnFanEnd)) { ClnDone(true, kClnFanEnd); return; }
                FanOrig();
            }
            public void FanOrig() { }
        }

        // ---- clinicagain -----------------------------------------------------------------------------------------------------

        // The clinic is over before it began: the job is one that was accepted but not set up, so "go to the job" starts it again.
        static void ClnReopen(Medical m)
        {
            Sim s = m == null ? null : m.OwnerSim;
            if (s == null || m.JobCount == 0 || VaccinationSessionSituation.GetVaccinationSessionSituation(s) != null) return;
            foreach (Job job in new List<Job>(m.Jobs))
            {
                if (!ClnIsClinic(job) || !job.HasBeenSetup || !ClnTry("clinicagain", kClnAgain)) continue;
                sClnTasks.SetValue(job, null);
                sClnPending.SetValue(job, null);
                sClnSituation.SetValue(job, null);
                job.StopMusic();
                CameraController.OnCameraMapViewEnabledCallback -= (CameraController.CameraMapViewEnabledHandler)Bind(typeof(CameraController.CameraMapViewEnabledHandler), job, sClnMap);
                if (s.CareerManager != null) s.CareerManager.UpdateJobTrackerUI();
                ClnDone(!job.HasBeenSetup, kClnAgain);
            }
        }

        public class ClnTripHook
        {
            public void TripHook(Sim actor, float x)
            {
                TripOrig(actor, x);
                try { if (actor != null) ClnReopen(actor.Occupation as Medical); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kClnAgain + 2]++; }
            }
            public void TripOrig(Sim actor, float x) { }
        }

        public static void ClnLoadPass()
        {
            try
            {
                foreach (Medical m in ClnDoctors())
                {
                    ClnReopen(m);  // clinics an old save brought into this state
                    VaccinationSessionSituation v = VaccinationSessionSituation.GetVaccinationSessionSituation(m.OwnerSim);
                    if (v != null && v.VaccinatorArrived && ShortcutOn("clinicend")) ClnWatch(v);
                }
                ClnPulseStart();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kClnAgain + 2]++; }
        }

        // ---- clinicend -------------------------------------------------------------------------------------------------------

        // EA's timer sits on the doctor and is deleted when the doctor is reset. This one is not.
        static void ClnWatch(VaccinationSessionSituation v)
        {
            AlarmManager.Global.AddAlarm(v.VaccinationSessionMaxDurationInHours + 0.1f, TimeUnit.Hours, delegate { ClnLate(v); }, "Ts3Fixes.clinicend", AlarmType.NeverPersisted, null);
        }

        public static void ClnLate(VaccinationSessionSituation v)
        {
            try
            {
                if (v.SituationExited || !v.VaccinatorArrived || !ClnTry("clinicend", kClnEnd)) return;
                sClnFull.SetValue(v, true);
                v.Exit();
                ClnDone(v.SituationExited, kClnEnd);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kClnEnd + 2]++; }
        }

        public class ClnEndHook
        {
            public void ArriveHook()
            {
                ArriveOrig();
                try { ClnWatch((VaccinationSessionSituation)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kClnEnd + 2]++; }
            }
            public void ArriveOrig() { }
        }

        // ---- clinicquit ------------------------------------------------------------------------------------------------------

        public class ClnQuitHook
        {
            public string BonusHook()
            {
                VaccinationSessionSituation v = (VaccinationSessionSituation)(object)this;
                Sim s = v.Vaccinator;
                // no career, or a new one: there is nobody to give the points to
                if (s.Occupation is Medical || !ClnTry("clinicquit", kClnQuit)) return BonusOrig();
                int[] marks = (int[])sClnMarks.GetValue(v, null);
                int all = v.NumVaccinations + v.NumVaccinationsMissed, share = v.NumVaccinations > 0 ? v.NumVaccinations * 100 / all : 0;
                string key = share < marks[0] ? "TnsFlavorTextBadPerformance" : share < marks[1] ? "TnsFlavorTextAveragePerformance" : "TnsFlavorTextGoodPerformance";
                ClnDone(true, kClnQuit);
                return Localization.LocalizeString(s.IsFemale, v.GetLocalizeKey() + ":" + key, s, v.Lot);
            }
            public string BonusOrig() { return null; }

            public void FinishHook()
            {
                MedicalEmergencySituation e = (MedicalEmergencySituation)(object)this;
                List<Sim> doctors = (List<Sim>)sClnDoctors.GetValue(e);
                bool gone = e.SuccessfulDoctor != null && e.SuccessfulDoctor.Occupation == null;
                if (doctors != null) foreach (Sim d in doctors) gone |= d.Occupation == null;
                if (!gone || !ClnTry("clinicquit", kClnQuit)) { FinishOrig(); return; }
                List<Sim> all = new List<Sim>(doctors);
                Sim best = e.SuccessfulDoctor;
                try
                {
                    doctors.RemoveAll(delegate(Sim d) { return d.Occupation == null; });
                    if (best != null && best.Occupation == null) { e.SuccessfulDoctor = null; doctors.Clear(); }  // helped, but has no career to gain from it
                    FinishOrig();
                }
                finally { doctors.Clear(); doctors.AddRange(all); e.SuccessfulDoctor = best; }
                ClnDone(true, kClnQuit);
            }
            public void FinishOrig() { }
        }

        // ---- housecallstale, housecallpatient -----------------------------------------------------------------------------------

        static bool sClnForJob;  // a house call is being set up (else: a follow-up by phone)

        static int ClnRankOf(Sim s)
        {
            bool work = s.IsAtWork || s.Occupation != null && s.Occupation.ShouldBeAtWork();
            return ClnRank(s.IsPet, s.LotHome != null && s.LotCurrent == s.LotHome, !s.IsSleeping, work);
        }

        public class ClnCallHook
        {
            public Sim PickHook()
            {
                Medical m = (Medical)(object)this;
                ClnSimFn valid = null;
                Lot home = null;
                Sim old = null;
                try
                {
                    valid = (ClnSimFn)Bind(typeof(ClnSimFn), m, sClnValid);
                    home = (Lot)sClnHome.GetValue(m);
                    old = (Sim)sClnPatientOf.GetValue(m);
                    if (old != null && (old.HasBeenDestroyed || old.SimDescription == null || old.SimDescription.IsDead || !old.IsNPC || home != null && old.LotHome != home) && ClnTry("housecallstale", kClnStale))
                    {
                        sClnPatientOf.SetValue(m, null);
                        old = null;
                        ClnDone(true, kClnStale);
                    }
                    if (old == null && home != null && !sClnForJob && ClnPool(home, valid).Count == 0 && ClnTry("housecallstale", kClnStale))
                    {
                        sClnHome.SetValue(m, null);  // the family is gone: the phone call goes to anybody, as on a first call
                        home = null;
                        ClnDone(true, kClnStale);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kClnStale + 2]++; }
                try
                {
                    if (old == null && valid != null)
                    {
                        List<Sim> pool = ClnPool(home, valid), best = new List<Sim>();
                        int top = -1, low = 9;
                        foreach (Sim s in pool) { int r = ClnRankOf(s); low = Math.Min(low, r); if (r > top) { top = r; best.Clear(); } if (r == top && r >= 0) best.Add(s); }
                        if (best.Count > 0 && low < top && ClnTry("housecallpatient", kClnPatient))
                        {
                            Sim s = RandomUtil.GetRandomObjectFromList(best);
                            sClnPatientOf.SetValue(m, s);
                            ClnDone(true, kClnPatient);
                            return s;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kClnPatient + 2]++; }
                return PickOrig();
            }
            public Sim PickOrig() { return null; }
        }

        // EA's two steps, but the residents who are out count in the first one, too: they come home for the call.
        static List<Sim> ClnPool(Lot home, ClnSimFn valid)
        {
            List<Sim> pool = new List<Sim>();
            if (home != null) { if (home.Household != null) foreach (Sim s in home.Household.AllActors) if (valid(s)) pool.Add(s); }
            else foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (valid(s)) pool.Add(s);
            return pool;
        }

        // ---- housecallstale, housecallhold --------------------------------------------------------------------------------------

        public class ClnTaskHook
        {
            public bool SetupHook(TaskId taskId)
            {
                if (taskId != TaskId.HouseCall) return SetupOrig(taskId);
                Job job = (Job)(object)this;
                try
                {
                    // with two calls booked, the career knows only the address of the later one
                    Lot lot = ((JobCreationSpec)sClnSpec.GetValue(job)).mLot;
                    if (lot != null && lot.IsResidentialLot && (Lot)sClnHome.GetValue(job.Occupation) != lot && ClnTry("housecallstale", kClnStale)) { sClnHome.SetValue(job.Occupation, lot); ClnDone(true, kClnStale); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kClnStale + 2]++; }
                bool r;
                sClnForJob = true;
                try { r = SetupOrig(taskId); }
                finally { sClnForJob = false; }
                try { if (r) ClnPulseStart(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kClnHold + 2]++; }
                return r;
            }
            public bool SetupOrig(TaskId taskId) { return false; }
        }

        static AlarmHandle sClnPulse = AlarmHandle.kInvalidHandle;

        static void ClnPulseStart()
        {
            if (sClnPulse == AlarmHandle.kInvalidHandle && ShortcutOn("housecallhold")) sClnPulse = AlarmManager.Global.AddAlarmRepeating(10f, TimeUnit.Minutes, ClnPulse, 10f, TimeUnit.Minutes, "Ts3Fixes.housecallhold", AlarmType.NeverPersisted, null);
        }

        static bool ClnWaits(Sim s, Sim doctor)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is WaitForSim || i.Target == doctor || !i.Autonomous) return true;
            return false;
        }

        static bool ClnToMailbox(Sim actor, Sim target, Lot lot) { return actor.LotCurrent == lot || Mailbox.RouteToMailboxOnLot(actor, lot); }

        public static void ClnPulse()
        {
            try
            {
                int calls = 0;
                foreach (Medical m in ClnDoctors())
                {
                    if (m.JobCount == 0) continue;
                    foreach (Job job in new List<Job>(m.Jobs))
                    {
                        MedicalJob call = job as MedicalJob;
                        if (call == null || call.Id != JobId.HouseCall || !call.HasBeenSetup) continue;
                        calls++;
                        Lot lot = ((JobCreationSpec)sClnSpec.GetValue(job)).mLot;
                        Sim p = call.TargetSim, d = m.OwnerSim;
                        if (p == null || p.HasBeenDestroyed || lot == null || !p.IsNPC || p.InteractionQueue == null) continue;
                        InteractionInstance trip = d.InteractionQueue.GetCurrentInteraction();
                        if (d.LotCurrent != lot && (trip == null || trip.GetTargetLot() != lot) || ClnWaits(p, d)) continue;
                        InteractionInstance now = p.InteractionQueue.GetCurrentInteraction();
                        if (now != null && p.LotCurrent == lot) continue;  // a need, at home: it comes first
                        if (!ClnTry("housecallhold", kClnHold)) continue;
                        // EA's own wait, without its message; the way to the mailbox only when the patient is out
                        WaitForSim.Definition wait = new WaitForSim.Definition(delegate(Sim a, Sim t) { return ClnToMailbox(a, t, lot); });
                        bool ok = p.InteractionQueue.Add(wait.CreateInstance(d, p, new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior, 0f), true, true));
                        ClnDone(ok, kClnHold);
                    }
                }
                if (calls == 0 && sClnPulse != AlarmHandle.kInvalidHandle) { AlarmManager.Global.RemoveAlarm(sClnPulse); sClnPulse = AlarmHandle.kInvalidHandle; }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kClnHold + 2]++; }
        }

        // ---- lecturecount, lecturehour ------------------------------------------------------------------------------------------

        public class ClnLectureHook
        {
            public void CountHook()
            {
                Education e = (Education)(object)this;
                int today = e.LecturesGivenToday;
                CountOrig();
                try
                {
                    WorkInRabbitHole work = e.OwnerSim == null ? null : e.OwnerSim.CurrentInteraction as WorkInRabbitHole;
                    Education.GiveLectures tone = work == null ? null : work.CurrentTone as Education.GiveLectures;
                    if (tone == null) return;
                    int start = (int)sClnBefore.GetValue(tone), next = ClnToneStart(today, start);
                    if (next == start || !ClnTry("lecturecount", kClnLecture)) return;
                    sClnBefore.SetValue(tone, next);  // the running lecture goes on; what was counted is not counted again
                    ClnDone(true, kClnLecture);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kClnLecture + 2]++; }
            }
            public void CountOrig() { }
        }

        public class ClnHourHook
        {
            public void HourHook()
            {
                try
                {
                    Education e = (Education)(object)this;
                    AlarmHandle h = (AlarmHandle)sClnLectures.GetValue(e);
                    if (h != AlarmHandle.kInvalidHandle && e.CurLevel != null)
                    {
                        float left = AlarmManager.Global.GetTimeLeft(h, TimeUnit.Hours), due = SimClock.HoursUntil(e.CurLevel.FinishTime()), off = Math.Abs(left - due) % 24f;
                        // set once, for the shift of the first level
                        if (off > 0.2f && off < 23.8f && ClnTry("lecturehour", kClnHour)) { AlarmManager.Global.RemoveAlarm(h); sClnLectures.SetValue(e, AlarmHandle.kInvalidHandle); ClnDone(true, kClnHour); }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kClnHour + 2]++; }
                HourOrig();
            }
            public void HourOrig() { }
        }

        // ---- autographload ---------------------------------------------------------------------------------------------------

        public class ClnFansHook
        {
            public void LoadHook()
            {
                if ((sClnFanList.GetValue(this) == null || sClnFanPause.GetValue(this) == null) && ClnTry("autographload", kClnFans))
                {
                    // EA makes these lists when the first fan needs them, but walks through them after every load
                    if (sClnFanList.GetValue(this) == null) sClnFanList.SetValue(this, new List<Sim>());
                    if (sClnFanPause.GetValue(this) == null) sClnFanPause.SetValue(this, Activator.CreateInstance(sClnFanPause.FieldType));
                    ClnDone(true, kClnFans);
                }
                LoadOrig();
            }
            public void LoadOrig() { }
        }
    }
}
