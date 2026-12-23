using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Lighting;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Rewards;
using Sims3.Gameplay.UI;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // The University term: grades, exams, graduation (docs/8500). Eight switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   gradestuck    [72000-72002] a first term without credits no longer turns the grade of the major into F for good; stuck grades are repaired
    //   techgown      [72003-72005] Technology graduates wear their own gown
    //   latestgown    [72006-72008] a second degree is celebrated in its own gown
    //   gradfinale    [72009-72011] the finale firework of the graduation plays
    //   gradcleanup   [72012-72014] ceremony sounds and search lights end with the ceremony
    //   degreeage     [72015-72017] only Sims from young adult up get degrees from story progression
    //   examskipped   [72018-72020] an exam a Sim sits does not count as a skipped class
    //   classtoolate  [116630-116632] a Sim still on the way when the class or exam ends turns back, and the class counts as missed
    public static partial class Fixes
    {
        const int kTrmGrade = 72000, kTrmTech = 72003, kTrmLatest = 72006, kTrmFinale = 72009, kTrmClean = 72012, kTrmAge = 72015, kTrmExam = 72018, kTrmLate = 116630;
        const BindingFlags kTrmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). TrmDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool TrmTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void TrmDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool TrmHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sTrmDiploma = typeof(UniversityDiploma).GetField("mUniversityGrade", kTrmAll);
        static readonly FieldInfo sTrmFinale = typeof(Annex).GetField("mGraduationCeremonyFireworksFinale", kTrmAll), sTrmOn = typeof(Annex).GetField("mGraduationCeremonyInProgress", kTrmAll),
            sTrmSounds = typeof(Annex).GetField("kDefaultAmbientSounds", kTrmAll);
        static readonly FieldInfo sTrmTimed = typeof(AcademicCourse).GetField("mHasTimedOut", kTrmAll), sTrmAlarm = typeof(Job).GetField("mTimeoutAlarmHandle", kTrmAll);
        static readonly Type sTrmStory = typeof(AcademicCareer).Assembly.GetType("Sims3.Gameplay.StoryProgression.AddAcademicsDegree");  // internal
        static readonly Type sTrmSearch = sTrmStory != null ? sTrmStory.GetNestedType("SimSearchContext", kTrmAll) : null;
        static readonly List<SearchLight> sTrmLit = new List<SearchLight>();  // switched on by a ceremony of this session

        static void ApplyTermFixes()
        {
            if (ShortcutOn("gradestuck") && TrmHave("gradestuck", sTrmDiploma, "UniversityDiploma.mUniversityGrade"))
            {
                Patch(typeof(AcademicDegree), "CommitCreditsAndGpaEarnedForTerm", new Type[] { typeof(int), typeof(float) }, typeof(TrmGradeHook), "CommitHook", "CommitOrig");
                World.OnWorldLoadFinishedEventHandler -= TrmWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += TrmWorldLoaded;
            }
            if (ShortcutOn("techgown") || ShortcutOn("latestgown"))
                Patch(typeof(CollegeGraduation), "GetGraduationUniform", new Type[] { typeof(Sim) }, typeof(TrmGownHook), "GownHook", "GownOrig");  // for techgown
            if (ShortcutOn("gradfinale") && TrmHave("gradfinale", sTrmFinale, "Annex.mGraduationCeremonyFireworksFinale"))
                Patch(typeof(Annex), "FinishGraduationCeremony", Type.EmptyTypes, typeof(TrmFinaleHook), "FinishHook", "FinishOrig");
            if (ShortcutOn("gradcleanup") && TrmHave("gradcleanup", sTrmOn, "Annex.mGraduationCeremonyInProgress") && TrmHave("gradcleanup", sTrmSounds, "Annex.kDefaultAmbientSounds"))
            {
                Patch(typeof(Annex), "IsAGraduationCeremonyInProgressAndIfNecessaryStartOne", Type.EmptyTypes, typeof(TrmCleanHook), "BeginHook", "BeginOrig");
                Patch(typeof(Annex), "CleanupAmbientSoundsAndVfx", Type.EmptyTypes, typeof(TrmCleanHook), "EndHook", "EndOrig");
            }
            if (ShortcutOn("degreeage") && TrmHave("degreeage", sTrmSearch, "AddAcademicsDegree+SimSearchContext"))
            {
                Patch(typeof(AcademicDegreeManager), "SimulateNumberOfTerms", new Type[] { typeof(SimDescription), typeof(int) }, typeof(TrmTermsHook), "TermsHook", "TermsOrig");
                Patch(sTrmSearch, "IsValid", new Type[] { typeof(SimDescription) }, typeof(TrmAgeHook), "ValidHook", "ValidOrig");
            }
            // always patched, for classtoolate too; the switches are read per call
            if (TrmHave("examskipped", sTrmTimed, "AcademicCourse.mHasTimedOut") && TrmHave("examskipped", sTrmAlarm, "Job.mTimeoutAlarmHandle"))
                Patch(typeof(AcademicCourse), "OnJobTimeout", Type.EmptyTypes, typeof(TrmExamHook), "TimeoutHook", "TimeoutOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is this grade broken (0 credits / 0 credits)? Then: 0 = leave, 1 = this term's grade, 2 = EA's grade for credits without a known one.
        internal static int TrmRepair(float gpa, int creditsBefore, bool termEnds) { return !float.IsNaN(gpa) ? 0 : creditsBefore > 0 ? 2 : termEnds ? 1 : 0; }

        // EA's outfit names of the six majors, in the order of AcademicDegreeNames.
        internal static string TrmGown(int major, bool elder, bool female)
        {
            string[] n = { "Business", "Technology", "ScienceMed", "FineArts", "Comm", "PhysEd" };
            return major < 1 || major > n.Length ? null : (elder ? "e" : "a") + (female ? "f" : "m") + "BodyEP9Graduation" + n[major - 1];
        }

        // ---- gradestuck --------------------------------------------------------------------------------------------------

        public class TrmGradeHook
        {
            public void CommitHook(int credits, float percent)
            {
                AcademicDegree d = (AcademicDegree)(object)this;
                int had = d.EarnedNumberOfCreditsTowardDegree;
                try { if (TrmRepair(d.CurrentGpaAsFloat, had, true) == 2) TrmMend(d); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrmGrade + 2]++; }
                CommitOrig(credits, percent);
                try
                {
                    if (TrmRepair(d.CurrentGpaAsFloat, had, true) != 1 || !TrmTry("gradestuck", kTrmGrade)) return;
                    d.SetGpa(percent);  // as EA does for a first term without bonus credits
                    TrmDone(!float.IsNaN(d.CurrentGpaAsFloat), kTrmGrade);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrmGrade + 2]++; }
            }
            public void CommitOrig(int credits, float percent) { }
        }

        // Credits are only earned with D or better, but the grades of those terms are lost. EA has one grade for credits whose terms were
        // never graded: the B of the honorary degree (HudModel). True when the grade was mended.
        static bool TrmMend(AcademicDegree d)
        {
            if (!TrmTry("gradestuck", kTrmGrade)) return false;
            d.SetGpa(AcademicsUtility.kGradeBPercent);
            TrmDone(!float.IsNaN(d.CurrentGpaAsFloat), kTrmGrade);
            return true;
        }

        static void TrmWorldLoaded(object sender, EventArgs e)
        {
            try { TrmRepairGrades(); }
            catch (Exception) { PatchCounters()[kTrmGrade + 2]++; }
        }

        // Every Sim of this world whose grade is stuck (world load; also from the forced repro).
        public static void TrmRepairGrades()
        {
            foreach (SimDescription s in Household.EveryHumanSimDescription())
            {
                AcademicDegreeManager m = s != null && s.CareerManager != null ? s.CareerManager.DegreeManager : null;
                if (m == null) continue;
                bool any = false;
                foreach (AcademicDegree d in new List<AcademicDegree>(m.List))
                    if (d != null && TrmRepair(d.CurrentGpaAsFloat, d.EarnedNumberOfCreditsTowardDegree, false) == 2) any |= TrmMend(d);
                if (!any) continue;
                Career job = s.CareerManager.OccupationAsCareer;
                if (job != null) job.UpdateCareerBonusesForDegree();  // EA's own step after a trip: pay and performance bonus of the degree
                if (s.CreatedSim != null && s.CreatedSim.Inventory != null)
                    foreach (UniversityDiploma d in s.CreatedSim.Inventory.FindAll<UniversityDiploma>(false)) TrmMendDiploma(d);
            }
            if (ShortcutOn("gradestuck")) foreach (UniversityDiploma d in Sims3.Gameplay.Queries.GetObjects<UniversityDiploma>()) TrmMendDiploma(d);
        }

        // No finished degree can have an F: its credits all came from terms with D or better.
        static void TrmMendDiploma(UniversityDiploma d)
        {
            if (d != null && (AcademicsUtility.AcademicGrade)sTrmDiploma.GetValue(d) == AcademicsUtility.AcademicGrade.F) sTrmDiploma.SetValue(d, AcademicsUtility.AcademicGrade.B);
        }

        // ---- techgown, latestgown ----------------------------------------------------------------------------------------

        public class TrmGownHook
        {
            public static ResourceKey GownHook(Sim sim)
            {
                try
                {
                    CareerManager c = sim != null ? sim.CareerManager : null;
                    AcademicDegreeManager m = c != null ? c.DegreeManager : null;
                    AcademicCareer now = c != null ? c.OccupationAsAcademicCareer : null;
                    AcademicDegreeNames major = now != null && now.DegreeInformation != null ? now.DegreeInformation.AcademicDegreeName : AcademicDegreeNames.Undefined;
                    bool forced = false;
                    if (major == AcademicDegreeNames.Undefined && m != null)
                    {
                        List<IDegreeEntry> all = m.GetCompletedDegreeEntries();
                        if (all.Count == 1) major = (AcademicDegreeNames)all[0].DegreeGuid;
                        else if (all.Count > 1 && m.HasCompletedDegree(m.LastStudiedDegree) && TrmTry("latestgown", kTrmLatest)) { major = m.LastStudiedDegree; forced = true; }
                    }
                    bool tech = major == AcademicDegreeNames.Technology && TrmTry("techgown", kTrmTech);
                    if (forced || tech)
                    {
                        string name = major == AcademicDegreeNames.Technology && !tech ? null : TrmGown((int)major, sim.SimDescription.Elder, sim.IsFemale);
                        ResourceKey k = name != null ? ResourceKey.CreateOutfitKeyFromProductVersion(name, ProductVersion.EP9) : ResourceKey.kInvalidResourceKey;
                        bool ok = k != ResourceKey.kInvalidResourceKey && new SimOutfit(k).IsValid;
                        if (forced && (ok || name != null)) TrmDone(ok, kTrmLatest);
                        if (tech) TrmDone(ok, kTrmTech);
                        if (ok) return Sim.CreateAndAddTempOutfit(sim, k);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrmTech + 2]++; }
                return GownOrig(sim);
            }
            public static ResourceKey GownOrig(Sim sim) { return ResourceKey.kInvalidResourceKey; }
        }

        // ---- gradfinale --------------------------------------------------------------------------------------------------

        public class TrmFinaleHook
        {
            public void FinishHook()
            {
                FinishOrig();
                try
                {
                    VisualEffect was = (VisualEffect)sTrmFinale.GetValue(this);
                    if (was == null || was.EffectName != "p9StadiumFireWorksFinale_main" || !TrmTry("gradfinale", kTrmFinale)) return;  // no such effect: the e is missing
                    was.Stop(VisualEffect.TransitionType.HardTransition);
                    VisualEffect fx = VisualEffect.Create("ep9StadiumFireWorksFinale_main");
                    sTrmFinale.SetValue(this, fx);
                    fx.ParentTo((Annex)(object)this, Slot.FXJoint_2);
                    fx.SubmitOneShotEffect(VisualEffect.TransitionType.HardTransition);
                    TrmDone(((VisualEffect)sTrmFinale.GetValue(this)).EffectName == "ep9StadiumFireWorksFinale_main", kTrmFinale);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrmFinale + 2]++; }
            }
            public void FinishOrig() { }
        }

        // ---- gradcleanup -------------------------------------------------------------------------------------------------

        public class TrmCleanHook
        {
            // EA asks this often; the ceremony begins in the call that turns the flag on.
            public bool BeginHook()
            {
                List<SearchLight> dark = null;
                try
                {
                    Annex a = (Annex)(object)this;
                    if (!(bool)sTrmOn.GetValue(this) && a.RabbitHoleProxy != null && a.RabbitHoleProxy.LotCurrent != null)
                        foreach (SearchLight l in a.RabbitHoleProxy.LotCurrent.GetObjects<SearchLight>()) if (!l.IsTurnedOn) { if (dark == null) dark = new List<SearchLight>(); dark.Add(l); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrmClean + 2]++; }
                bool r = BeginOrig();
                if (r && dark != null) sTrmLit.AddRange(dark);
                return r;
            }
            public bool BeginOrig() { return false; }

            public void EndHook()
            {
                bool clean = false;
                Annex a = (Annex)(object)this;
                try
                {
                    // EA only adds the default sounds once more; those of the ceremony and the old default ones stay
                    if (a.AmbientSounds != null && a.AmbientSounds.Count > 0 && TrmTry("gradcleanup", kTrmClean))
                    {
                        clean = true;
                        a.ClearAmbientSounds(a);
                        foreach (SearchLight l in sTrmLit) if (l != null && !l.HasBeenDestroyed && l.IsTurnedOn) l.TurnOff();
                        sTrmLit.Clear();
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrmClean + 2]++; }
                EndOrig();
                if (!clean) return;
                TrmDone(a.AmbientSounds.Count == ((string[])sTrmSounds.GetValue(null)).Length, kTrmClean);
                if (a.RabbitHoleProxy == null) return;
                foreach (Sim s in a.RabbitHoleProxy.ActorsUsingMe) if (s.IsSelectable) { a.StartAmbientSounds(s, a); break; }  // for Sims inside, as on entering
            }
            public void EndOrig() { }
        }

        // ---- degreeage ---------------------------------------------------------------------------------------------------

        static bool TrmTooYoung(SimDescription s) { return s != null && !s.YoungAdultOrAbove; }

        public class TrmTermsHook
        {
            public bool TermsHook(SimDescription s, int terms)
            {
                if (terms <= 0 || !TrmTooYoung(s) || !TrmTry("degreeage", kTrmAge)) return TermsOrig(s, terms);
                TrmDone(true, kTrmAge);
                return false;
            }
            public bool TermsOrig(SimDescription s, int terms) { return false; }
        }

        public class TrmAgeHook
        {
            public bool ValidHook(SimDescription s)
            {
                bool r = ValidOrig(s);
                if (!r || !TrmTooYoung(s) || !TrmTry("degreeage", kTrmAge)) return r;
                TrmDone(true, kTrmAge);
                return false;
            }
            public bool ValidOrig(SimDescription s) { return false; }
        }

        // ---- examskipped -------------------------------------------------------------------------------------------------

        // ---- classtoolate (same method) ----

        // The order that is still in the queue at the end hour: did the Sim never get to the class?
        internal static bool TrmTooLate(bool playable, bool runs, bool inside) { return playable && !(runs && inside); }

        static readonly MethodInfo sTrmMissed = typeof(AcademicCourse).GetMethod("TimeoutOccurred", kTrmAll);
        delegate void TrmVoid();

        // EA's branch for a class nobody came to, and the order of this class goes. False: not such a case, or the switch is off.
        static bool TrmLate(AcademicCourse c, Sim a)
        {
            List<InteractionInstance> late = new List<InteractionInstance>();
            foreach (InteractionInstance i in a.InteractionQueue.InteractionList)
            {
                AcademicCourse.AttendUniversityClassInRabbitHole o = i as AcademicCourse.AttendUniversityClassInRabbitHole;  // the exam's order is one too
                if (o == null || o.Course != c) continue;
                if (!TrmTooLate(a.IsSelectable, a.InteractionQueue.GetCurrentInteraction() == i, a.SimInRabbitHolePosture)) return false;
                late.Add(i);
            }
            if (late.Count == 0 || sTrmMissed == null || !TrmTry("classtoolate", kTrmLate)) return false;
            sTrmAlarm.SetValue(c, AlarmHandle.kInvalidHandle);  // first: whatever happens below, this hour is over
            foreach (InteractionInstance i in late) a.InteractionQueue.CancelInteraction(i, false);
            EventTracker.SendEvent(new OccupationJobEvent(EventTypeId.kOccupationJobMissed, c));
            ((TrmVoid)Bind(typeof(TrmVoid), c, sTrmMissed))();  // judges a substitute, or books the class as skipped
            c.Cleanup();
            TrmDone(!c.HasTimedOut, kTrmLate);
            return true;
        }

        public class TrmExamHook
        {
            public void TimeoutHook()
            {
                bool late = false;
                try
                {
                    AcademicCourse c = (AcademicCourse)(object)this;
                    Sim a = c.Occupation != null && c.Occupation.OwnerDescription != null ? c.Occupation.OwnerDescription.CreatedSim : null;
                    late = true;
                    if (a != null && a.InteractionQueue != null && TrmLate(c, a)) return;
                    late = false;
                    if (a != null && a.InteractionQueue != null && a.InteractionQueue.HasInteractionOfType(AcademicCourse.TakeTestInRabbitHole.Singleton)
                        && !a.InteractionQueue.HasInteractionOfType(AcademicCourse.AttendUniversityClassInRabbitHole.Singleton) && TrmTry("examskipped", kTrmExam))
                    {
                        // EA's branch for a class that is being attended
                        sTrmTimed.SetValue(this, true);
                        if (!a.IsSelectable)
                        {
                            a.InteractionQueue.CancelAllInteractionsByType(AcademicCourse.TakeTestInRabbitHole.Singleton);
                            c.Cleanup();
                        }
                        sTrmAlarm.SetValue(this, AlarmHandle.kInvalidHandle);
                        TrmDone(c.HasTimedOut, kTrmExam);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[(late ? kTrmLate : kTrmExam) + 2]++; }
                TimeoutOrig();
            }
            public void TimeoutOrig() { }
        }
    }
}
