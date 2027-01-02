using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Pupils and homework (docs/9702). Seven switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   schoolmovekeep    [84040-84042] a new school building keeps grades, honour roll days and after-school activities
    //   homeworkbed       [84043-84045] a child or teen going to bed by free will does the homework first
    //   homeworkwithcount [84046-84048] homework done with others or with help counts like homework done alone
    //   schoolstaylate    [84049-84051] townie pupils stay for the club only when a child of the household does
    //   schoolclubdone    [84052-84054] an after-school activity that ended with its recital is no longer "missing"
    //   schoolresetday    [84055-84057] a reset on the way to school is no school day
    //   detentionhome     [84058-84060] a pupil goes home after detention
    public static partial class Fixes
    {
        const int kSdyMove = 84040, kSdyBed = 84043, kSdyWith = 84046, kSdyLate = 84049, kSdyDone = 84052, kSdyReset = 84055, kSdyHome = 84058;
        const BindingFlags kSdyAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SdyDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SdyTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SdyDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SdyHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sSdyPerf = typeof(Career).GetField("mPerformance", kSdyAll), sSdyDays = typeof(School).GetField("mConsecutiveDaysWithA", kSdyAll),
            sSdyFail = typeof(School).GetField("mReceivedFailingWarning", kSdyAll), sSdyHonor = typeof(School).GetField("mReceivedHonorRollTNS", kSdyAll), sSdyClub = typeof(GoToSchoolInRabbitHole).GetField("mParticipatedInAfterschoolActivity", kSdyAll);
        static readonly Type sSdyDoWith = typeof(Homework).GetNestedType("DoHomeworkWith", kSdyAll);

        static void ApplySchoolDays()
        {
            if (ShortcutOn("schoolmovekeep") && SdyHave("schoolmovekeep", sSdyPerf, "Career.mPerformance") && SdyHave("schoolmovekeep", sSdyDays, "School.mConsecutiveDaysWithA") && SdyHave("schoolmovekeep", sSdyFail, "School.mReceivedFailingWarning")
                && SdyHave("schoolmovekeep", sSdyHonor, "School.mReceivedHonorRollTNS"))
            {
                Patch(typeof(Career), "RepairLocation", Type.EmptyTypes, typeof(SdyMoveHook), "RepairHook", "RepairOrig");
                Patch(typeof(CareerManager), "FixUpCareersAndCareerLocations", Type.EmptyTypes, typeof(SdyMoveHook), "FixUpHook", "FixUpOrig");
                World.OnWorldQuitEventHandler += delegate { sSdyKept.Clear(); };
            }
            if (ShortcutOn("homeworkbed"))
                Patch(typeof(BedSleep), "Test", Type.EmptyTypes, typeof(SdyBedHook), "TestHook", "TestOrig");
            if (ShortcutOn("homeworkwithcount") && SdyHave("homeworkwithcount", sSdyDoWith, "Homework+DoHomeworkWith"))
            {
                Patch(typeof(Homework).GetNestedType("DoHomeworkWith", kSdyAll), "LoopDel", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(SdyWithHook), "WithHook", "WithOrig");
                Patch(typeof(Homework.GetHelpWithHomework), "LoopDel", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(SdyHelpHook), "HelpHook", "HelpOrig");
            }
            if (ShortcutOn("schoolstaylate"))
                Patch(typeof(GoToSchoolInRabbitHole), "GetAfterschoolActivity", new Type[] { typeof(Sim), typeof(School), typeof(ISchoolRabbitHole), typeof(bool).MakeByRefType() }, typeof(SdyLateHook), "ClubHook", "ClubOrig");
            if (ShortcutOn("schoolclubdone"))
                Patch(typeof(AfterschoolActivity), "HasAfterschoolActivityOnDays", new Type[] { typeof(Sim), typeof(DaysOfTheWeek) }, typeof(SdyDoneHook), "DaysHook", "DaysOrig");
            if (ShortcutOn("schoolresetday"))
                Patch(typeof(School), "FinishWorking", Type.EmptyTypes, typeof(SdyResetHook), "FinishHook", "FinishOrig");
            if (ShortcutOn("detentionhome") && SdyHave("detentionhome", sSdyClub, "GoToSchoolInRabbitHole.mParticipatedInAfterschoolActivity"))
                Patch(typeof(GoToSchoolInRabbitHole), "AfterExitingRabbitHole", Type.EmptyTypes, typeof(SdyHomeHook), "OutHook", "OutOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The evening a time belongs to: noon to noon, so a night has one number.
        internal static int SdyEvening(double days) { return (int)Math.Floor(days - 0.5); }

        // Was this pupil still in school well after the bell? Hours since the bell against the length of a detention.
        internal static bool SdyDetained(float sinceBell, float length) { return length > 0f && sinceBell >= length * 0.5f && sinceBell < 12f; }

        // ---- schoolmovekeep ------------------------------------------------------------------------------------------------

        internal class SdyRecord
        {
            public OccupationNames Guid;
            public School Old;
            public List<AfterschoolActivity> Clubs;  // EA empties the list of the old school when no school is left
        }
        static readonly Dictionary<ulong, SdyRecord> sSdyKept = new Dictionary<ulong, SdyRecord>();

        static void SdyNote(SimDescription d)
        {
            School s = d == null || d.CareerManager == null ? null : d.CareerManager.School;
            if (s == null || s.CareerLoc != null) return;
            SdyRecord r = new SdyRecord();
            r.Guid = s.Guid;
            r.Old = s;
            r.Clubs = s.AfterschoolActivities == null ? null : new List<AfterschoolActivity>(s.AfterschoolActivities);
            sSdyKept[d.SimDescriptionId] = r;
        }

        static void SdyGive(SimDescription d)
        {
            SdyRecord r;
            School s = d == null || d.CareerManager == null ? null : d.CareerManager.School;
            if (s == null || s.CareerLoc == null || !sSdyKept.TryGetValue(d.SimDescriptionId, out r) || r.Old == s) return;
            if (!SdyTry("schoolmovekeep", kSdyMove)) { sSdyKept.Remove(d.SimDescriptionId); return; }
            sSdyKept.Remove(d.SimDescriptionId);
            if (r.Guid != s.Guid) return;  // grew up in between
            sSdyPerf.SetValue(s, sSdyPerf.GetValue(r.Old));
            sSdyDays.SetValue(s, sSdyDays.GetValue(r.Old));
            sSdyFail.SetValue(s, sSdyFail.GetValue(r.Old));
            sSdyHonor.SetValue(s, sSdyHonor.GetValue(r.Old));
            s.AfterschoolActivities = r.Clubs;
            s.CompletedAfterschoolActivityRecitals = r.Old.CompletedAfterschoolActivityRecitals;
            s.HasCompletedTeenAfterschoolActivityRecital = r.Old.HasCompletedTeenAfterschoolActivityRecital;
            s.LastTone = r.Old.LastTone;
            SdyDone(s.Performance == r.Old.Performance, kSdyMove);
        }

        public class SdyMoveHook
        {
            // the building was deleted
            public void RepairHook()
            {
                School s = (object)this as School;
                SimDescription d = s == null ? null : s.OwnerDescription;
                try { if (d != null) SdyNote(d); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSdyMove + 2]++; }
                RepairOrig();
                try { if (d != null) SdyGive(d); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSdyMove + 2]++; }
            }
            public void RepairOrig() { }

            // leaving build mode or Edit Town
            public static void FixUpHook()
            {
                List<SimDescription> pupils = new List<SimDescription>();
                try
                {
                    foreach (Household h in Household.sHouseholdList)
                        foreach (SimDescription d in h.SimDescriptions)
                            if (d.Child || d.Teen) { pupils.Add(d); SdyNote(d); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSdyMove + 2]++; }
                FixUpOrig();
                try
                {
                    foreach (SimDescription d in pupils) SdyGive(d);
                    foreach (SdyRecord r in sSdyKept.Values) r.Clubs = null;  // no school at all: EA ends the activities
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSdyMove + 2]++; }
            }
            public static void FixUpOrig() { }
        }

        // ---- homeworkbed ---------------------------------------------------------------------------------------------------

        static readonly Dictionary<ulong, int> sSdyAsked = new Dictionary<ulong, int>();

        // The homework this Sim should do before going to bed now, else null. EA's own tests decide whether it can.
        static Homework SdyHomework(Sim s)
        {
            School c = s.School;
            Homework h = c == null ? null : c.OwnersHomework;
            if (h == null || h.HasBeenDestroyed || s.LotCurrent == null || s.LotCurrent != s.LotHome || !(s.SimDescription.Child || s.SimDescription.Teen) || s.Inventory == null || !s.Inventory.Contains(h) || !h.BaseTest(s) || !h.IsSimsHomework(s)) return null;
            if (s.Motives.StressInteractionTest() || s.BuffManager.HasElement(BuffNames.Tired) || s.BuffManager.HasElement(BuffNames.Exhausted)) return null;
            if (s.HasTrait(TraitNames.CouchPotato) || s.HasTrait(TraitNames.Rebellious) || s.HasTrait(TraitNames.Slob)) return null;
            if (Party.GetIsGuestOrHostAtAParty(s) != null) return null;
            // a school day follows
            DateAndTime start = SimClock.CurrentTime();
            start.Ticks += SimClock.ConvertToTicks(SimClock.HoursUntil(c.StartTime) + 0.1f, TimeUnit.Hours);
            return c.IsWorkHour(start) && (HolidayManager.Instance == null || !HolidayManager.Instance.IsThisDayAHoliday(start)) ? h : null;
        }

        public class SdyBedHook
        {
            // EA asks this before it puts the sleep into the queue, and again before it starts.
            public bool TestHook()
            {
                bool r = TestOrig();
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    Sim s = i.InstanceActor;
                    if (!r || !i.Autonomous || i.MustRun || s == null || s.InteractionQueue == null || s.IsSleeping) return r;
                    Homework h = SdyHomework(s);
                    if (h == null) return r;
                    int evening = SdyEvening(SimClock.ConvertFromTicks(SimClock.CurrentTicks, TimeUnit.Days)), was;
                    if (sSdyAsked.TryGetValue(s.SimDescription.SimDescriptionId, out was) && was == evening) return r;
                    foreach (InteractionInstance q in s.InteractionQueue.InteractionList) if (q != i && !q.Autonomous) return r;  // orders first
                    sSdyAsked[s.SimDescription.SimDescriptionId] = evening;
                    if (!SdyTry("homeworkbed", kSdyBed)) return r;
                    // the entry EA's free will uses for homework in the pocket; bed comes next
                    bool ok = s.InteractionQueue.Add(Homework.GetHomework.SingletonDoHomework.CreateInstance(h, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true));
                    if (!ok) return r;
                    SdyDone(true, kSdyBed);
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSdyBed + 2]++; }
                return r;
            }
            public bool TestOrig() { return false; }
        }

        // ---- homeworkwithcount ---------------------------------------------------------------------------------------------

        // EA's two lines of homework done alone; true: this step finished it.
        static void SdyCount(InteractionInstance i, bool before, bool sendEvent)
        {
            Homework h = i.Target as Homework;
            Sim s = i.InstanceActor;
            if (h == null || s == null || before) return;
            bool over = h.IsComplete();
            if (sendEvent && ShortcutOn("homeworkwithcount")) EventTracker.SendEvent(new HomeworkEvent(EventTypeId.kDidHomework, s, null, h));
            if (!over || !h.IsSimsHomework(s) || !SdyTry("homeworkwithcount", kSdyWith)) return;
            Punishment.ApplyAbsolvingActionToSim(s, Punishment.AbsolvingActionType.DoingHomework);
            SdyDone(true, kSdyWith);
        }

        public class SdyWithHook
        {
            public void WithHook(StateMachineClient smc, InteractionInstance.LoopData data)
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                Homework h = i.Target as Homework;
                bool before = h == null || h.IsComplete();
                WithOrig(smc, data);
                try { SdyCount(i, before, true); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSdyWith + 2]++; }
            }
            public void WithOrig(StateMachineClient smc, InteractionInstance.LoopData data) { }
        }

        public class SdyHelpHook
        {
            public void HelpHook(StateMachineClient smc, InteractionInstance.LoopData data)
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                Homework h = i.Target as Homework;
                bool before = h == null || h.IsComplete();
                HelpOrig(smc, data);
                try { SdyCount(i, before, false); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSdyWith + 2]++; }
            }
            public void HelpOrig(StateMachineClient smc, InteractionInstance.LoopData data) { }
        }

        // ---- schoolstaylate ------------------------------------------------------------------------------------------------

        // Does a child of the played household stay in this school for a club today?
        static bool SdyClubToday(RabbitHole school)
        {
            if (Household.ActiveHousehold == null) return false;
            foreach (Sim s in Household.ActiveHousehold.Sims)
            {
                School c = s.School;
                if (c == null || c.CareerLoc == null || c.CareerLoc.Owner != school || c.CurentDetentionStatus != School.DetentionStatus.NoDetention) continue;
                AfterschoolActivity a = AfterschoolActivity.GetAfterschoolActivityForToday(s);
                if (a != null && !AfterschoolActivity.HasCompletedRecitalForType(c, a.CurrentActivityType) && s.RabbitHoleCurrent == school) return true;
            }
            return false;
        }

        public class SdyLateHook
        {
            public AfterschoolActivity ClubHook(Sim actor, School school, ISchoolRabbitHole rabbitHole, ref bool has)
            {
                AfterschoolActivity r = ClubOrig(actor, school, rabbitHole, ref has);
                try
                {
                    if (has || rabbitHole == null || !rabbitHole.HasAfterschoolActivityToday || actor == null || actor.IsInActiveHousehold || SdyClubToday(rabbitHole as RabbitHole) || !SdyTry("schoolstaylate", kSdyLate)) return r;
                    rabbitHole.HasAfterschoolActivityToday = false;
                    SdyDone(!rabbitHole.HasAfterschoolActivityToday, kSdyLate);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSdyLate + 2]++; }
                return r;
            }
            public AfterschoolActivity ClubOrig(Sim actor, School school, ISchoolRabbitHole rabbitHole, ref bool has) { return null; }
        }

        // ---- schoolclubdone ------------------------------------------------------------------------------------------------

        public class SdyDoneHook
        {
            public static bool DaysHook(Sim actor, DaysOfTheWeek days)
            {
                bool r = DaysOrig(actor, days);
                try
                {
                    // only questions about today; the sign-up asks for all days of an activity
                    if (!r || days != SimClock.CurrentDayOfWeek) return r;
                    foreach (AfterschoolActivity a in actor.School.AfterschoolActivities)
                        if ((a.DaysForActivity & days) != 0 && !AfterschoolActivity.HasCompletedRecitalForType(actor.School, a.CurrentActivityType)) return r;
                    if (!SdyTry("schoolclubdone", kSdyDone)) return r;
                    SdyDone(true, kSdyDone);
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSdyDone + 2]++; }
                return r;
            }
            public static bool DaysOrig(Sim actor, DaysOfTheWeek days) { return false; }
        }

        // ---- schoolresetday ------------------------------------------------------------------------------------------------

        public class SdyResetHook
        {
            public void FinishHook()
            {
                try
                {
                    School c = (School)(object)this;
                    Sim s = c.OwnerDescription == null ? null : c.OwnerDescription.CreatedSim;
                    // only EA's own schools: the home school of NRaas Careers is never "at work", and each of its days ended here
                    if (s != null && !c.IsAtWork && s.RabbitHoleCurrent == null && c.GetType().Assembly == typeof(School).Assembly && SdyTry("schoolresetday", kSdyReset))
                    {
                        c.AddHomeworkToStudent(true);  // what EA does for a reset outside of school
                        SdyDone(true, kSdyReset);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSdyReset + 2]++; }
                FinishOrig();
            }
            public void FinishOrig() { }
        }

        // ---- detentionhome -------------------------------------------------------------------------------------------------

        public class SdyHomeHook
        {
            public bool OutHook()
            {
                bool r = OutOrig();
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    Sim s = i.InstanceActor;
                    School c = s == null ? null : s.School;
                    if (c == null || s.IsNPC || s.LotCurrent == s.LotHome || (bool)sSdyClub.GetValue(this) || !s.BuffManager.HasElement(BuffNames.Detention) || FieldTripSituation.GetFieldTripSituation(s) != null || s.InteractionQueue.GetNextInteraction() != null) return r;
                    if (!SdyDetained((SimClock.HoursPassedOfDay - c.FinishTime + 24f) % 24f, c.SchoolTuning.DetentionLengthInHours) || !SdyTry("detentionhome", kSdyHome)) return r;
                    SdyDone(Sim.MakeSimGoHome(s, false), kSdyHome);  // as EA after an activity
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSdyHome + 2]++; }
                return r;
            }
            public bool OutOrig() { return false; }
        }
    }
}
