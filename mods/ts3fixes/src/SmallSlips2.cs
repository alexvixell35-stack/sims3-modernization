using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.TimeTravel;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Four small EA slips (docs/12662), each with its own switch, ON by default. No tuning change, nothing new in a save.
    public static partial class Fixes
    {
        const int kBdbWould = 121470;  // butlerbed: beds left to a butler who is gone (off) / free again (on) / errors
        const int kSgrdngWould = 121473;  // schoolgreeting: records that lost a finished school (off) / kept it (on) / errors
        const int kEcgWould = 121476;  // examcheer: cheers after an exam that was not passed (off) / not played (on) / errors
        const int kLsaWould = 121479;  // lottostatue: awards to the Sim who has the statue (off) / left out (on) / errors

        // ---- butlerbed ---------------------------------------------------------------------------------------------------
        // The player gives the live-in butler a bed. EA takes it back when he is dismissed, fired or done (ButlerSituation.UnsetButlerBed), but not when he
        // dies: then the job ends in CleanUp only, and nobody goes to sleep by himself in a single bed that still has an owner. Here CleanUp takes it back too.
        // A butler who lives in the house by now keeps his bed.
        static void ApplyButlerBed()
        {
            Patch(typeof(ServiceSituation), "CleanUp", Type.EmptyTypes, typeof(BdbHook), "CleanHook", "CleanOrig");
        }

        static bool BdbLivesThere(Sim s, Lot lot) { return s.Household != null && s.Household.LotHome != null && s.Household.LotHome == lot; }

        static void BdbEnd(ButlerSituation job)
        {
            int[] c = PatchCounters();
            try
            {
                Sim w = job.Worker;
                Bed bed = w == null ? null : w.Bed as Bed;
                if (bed == null || bed.PartComp == null || bed.LotCurrent != job.Lot || bed.GetPartOwnedBy(w) == null || BdbLivesThere(w, job.Lot)) return;
                if (!ShortcutOn("butlerbed")) { c[kBdbWould]++; return; }
                bed.RelinquishOwnership(w, null);  // as in EA's UnsetButlerBed
                c[kBdbWould + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBdbWould + 2]++; }
        }

        public class BdbHook
        {
            public void CleanHook()
            {
                ButlerSituation job = ((object)this) as ButlerSituation;
                if (job != null) BdbEnd(job);
                CleanOrig();
            }
            public void CleanOrig() { } // receives ServiceSituation.CleanUp (or another fix's hook over it)
        }

        // ---- schoolgreeting ----------------------------------------------------------------------------------------------
        // SchedulePickUp gives the student a new record, and the constructor copies nothing of the old one. The schools he has finished are lost, and with them the
        // greeting of the military school (Salute) or of the free school (Peace Sign), which SocialTest reads from there. Here the new record gets them.
        static void ApplySchoolGreeting()
        {
            Patch(typeof(BoardingSchool), "SchedulePickUp", new Type[] { typeof(Sim), typeof(Sim), typeof(BoardingSchool.BoardingSchoolTypes) }, typeof(SgrdngHook), "PickHook", "PickOrig");
        }

        static BoardingSchool.BoardingSchoolInfo SgrdngRecord(Sim student)
        {
            return student == null || student.SimDescription == null ? null : student.SimDescription.BoardingSchool;
        }

        static void SgrdngKeep(BoardingSchool.BoardingSchoolInfo was, BoardingSchool.BoardingSchoolInfo now)
        {
            const BoardingSchool.BoardingSchoolTypes none = BoardingSchool.BoardingSchoolTypes.None;
            int[] c = PatchCounters();
            try
            {
                if (was == null || now == null || was == now) return;
                bool child = was.GraduatedElementary != none && now.GraduatedElementary == none, teen = was.GraduatedHigh != none && now.GraduatedHigh == none;
                if (!child && !teen) return;
                if (!ShortcutOn("schoolgreeting")) { c[kSgrdngWould]++; return; }
                if (child) now.SetGraduatedSchoolType(was.GraduatedElementary, true);
                if (teen) now.SetGraduatedSchoolType(was.GraduatedHigh, false);
                c[kSgrdngWould + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSgrdngWould + 2]++; }
        }

        public static class SgrdngHook
        {
            public static bool PickHook(Sim enroller, Sim student, BoardingSchool.BoardingSchoolTypes type)
            {
                BoardingSchool.BoardingSchoolInfo was = SgrdngRecord(student);
                bool done = PickOrig(enroller, student, type);
                if (done) SgrdngKeep(was, SgrdngRecord(student));
                return done;
            }
            public static bool PickOrig(Sim enroller, Sim student, BoardingSchool.BoardingSchoolTypes type) { return false; } // receives BoardingSchool.SchedulePickUp
        }

        // ---- examcheer ---------------------------------------------------------------------------------------------------
        // A student who leaves the building after an exam cheers when he has the moodlet With Flying Colors. That moodlet can be from the first exam of the day while
        // the second one was broken off, ended by being caught cheating, or failed. Here he cheers only when this exam was passed: EA tells the course so
        // (AdjustAcademicPerformanceForTest) at the moment the moodlet is given. Without the moodlet EA's own choice stays.
        static readonly List<AcademicCourse> sEcgPassed = new List<AcademicCourse>();  // passed today, not yet out of the building
        static int sEcgDay = -1;
        static string sEcgShown = "";  // what the last exit played, for the check

        static void ApplyExamCheer()
        {
            // without the first hook every student would look sad
            if (Patch(typeof(AcademicCourse), "AdjustAcademicPerformanceForTest", new Type[] { typeof(bool) }, typeof(EcgMarkHook), "MarkHook", "MarkOrig"))
                Patch(typeof(AcademicCourse.TakeTestInRabbitHole), "AfterExitingRabbitHole", Type.EmptyTypes, typeof(EcgExitHook), "ExitHook", "ExitOrig");
        }

        // world quit (Instantiator): a passed exam without a way out (a substitute sat it) must not keep the old town's course and student
        public static void ExamCheerWorldQuit() { sEcgPassed.Clear(); }

        static void EcgMark(AcademicCourse course, bool passed)
        {
            int day = SimClock.ElapsedCalendarDays();
            if (day != sEcgDay) { sEcgPassed.Clear(); sEcgDay = day; }
            if (!passed) sEcgPassed.Remove(course);
            else if (!sEcgPassed.Contains(course)) sEcgPassed.Add(course);
        }

        // True: the moodlet is from another exam, he may not cheer.
        static bool EcgSad(AcademicCourse.TakeTestInRabbitHole exam)
        {
            int[] c = PatchCounters();
            try
            {
                bool passed = sEcgPassed.Remove(exam.Course);
                if (!exam.Actor.BuffManager.HasElement(BuffNames.WithFlyingColors)) { sEcgShown = "sad"; return false; }
                sEcgShown = "cheer";
                if (passed) return false;
                if (!ShortcutOn("examcheer")) { c[kEcgWould]++; return false; }
                c[kEcgWould + 1]++;
                sEcgShown = "sad";
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kEcgWould + 2]++; return false; }
        }

        public class EcgMarkHook
        {
            public void MarkHook(bool passedTest)
            {
                EcgMark((AcademicCourse)(object)this, passedTest);
                MarkOrig(passedTest);
            }
            public void MarkOrig(bool passedTest) { } // receives AcademicCourse.AdjustAcademicPerformanceForTest (or another fix's hook over it: TlCourseHook.TestHook of termlenguard goes on after this one)
        }

        public class EcgExitHook
        {
            public bool ExitHook()
            {
                AcademicCourse.TakeTestInRabbitHole exam = (AcademicCourse.TakeTestInRabbitHole)(object)this;
                if (!EcgSad(exam)) return ExitOrig();
                exam.EnterStateMachine("FinalExamReaction", "Enter", "x");
                exam.AnimateSim("FailExit");
                return true;
            }
            public bool ExitOrig() { return false; } // receives TakeTestInRabbitHole.AfterExitingRabbitHole
        }

        // ---- lottostatue -------------------------------------------------------------------------------------------------
        // The Philanthropist time statue is for a Sim who has donated enough and won the lottery. OnDonated leaves out the Sim who has it already, OnWonLotto does not:
        // each further win tells him again that he achieved it, with the event and the visitor from the future. Here OnWonLotto asks the same.
        static readonly FieldInfo sLsaGiven = typeof(PhilanthropistRecordData).GetField("mAmountsDonated", kInstAll), sLsaWinners = typeof(PhilanthropistRecordData).GetField("mLottoWinners", kInstAll);

        static void ApplyLottoStatue()
        {
            if (sLsaGiven == null || sLsaWinners == null) { AppliedLog().Add("lottostatue: not found: mAmountsDonated or mLottoWinners"); return; }
            Patch(typeof(PhilanthropistRecordData), "OnWonLotto", new Type[] { typeof(Event) }, typeof(LsaHook), "WonHook", "WonOrig");
        }

        // True: EA would give the statue to the Sim who has it.
        static bool LsaAgain(PhilanthropistRecordData data, Event e)
        {
            int[] c = PatchCounters();
            try
            {
                Sim sim = e == null ? null : e.Actor as Sim;
                if (sim == null || !sim.IsInActiveHousehold || sim.SimDescription.TeenOrBelow) return false;
                ulong id = sim.SimDescription.SimDescriptionId;
                int given;
                if (id != data.GetCurrentRecordHolderId() || !((Dictionary<ulong, int>)sLsaGiven.GetValue(data)).TryGetValue(id, out given) || given < PhilanthropistRecordData.kRequiredAmountDonated) return false;
                if (!ShortcutOn("lottostatue")) { c[kLsaWould]++; return false; }
                List<ulong> winners = (List<ulong>)sLsaWinners.GetValue(data);
                if (!winners.Contains(id)) winners.Add(id);  // the rest of EA's method
                c[kLsaWould + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kLsaWould + 2]++; return false; }
        }

        public class LsaHook
        {
            public ListenerAction WonHook(Event e)
            {
                if (LsaAgain((PhilanthropistRecordData)(object)this, e)) return ListenerAction.Keep;
                return WonOrig(e);
            }
            public ListenerAction WonOrig(Event e) { return ListenerAction.Keep; } // receives PhilanthropistRecordData.OnWonLotto
        }
    }
}
