using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Academics;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Dialogs;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // The week of a student (docs/10601). Ten switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   firstclassnotice  [93030-93032] "your first course starts soon" comes before the first course of today
    //   groupstudyseats   [93033-93035] a study group takes the nearest tables, and whoever finds no chair studies too
    //   studytonekeep     [93036-93038] studying begins with the tone the player chose last
    //   workouttonekeep   [93039-93041] so do workouts and race training
    //   reportcardonce    [93042-93044] the report card is shown once per term, whoever is selected
    //   traitkeepneeds    [93045-93047] a change of traits leaves needs and term grade as they are
    //   gradefreezekeep   [93048-93050] a birthday after the last exam does not start the fall of the grade again
    //   bookgnome         [93051-93053] the graduation gnome helps with a textbook, too
    //   gradestudy        [93054-93056] a student with a D or F studies on his own once a day
    //   pregclasskeep     [93057-93059] a class of today is not dropped when the pregnancy shows
    public static partial class Fixes
    {
        const int kUwkFirst = 93030, kUwkSeats = 93033, kUwkStudy = 93036, kUwkGym = 93039, kUwkCard = 93042, kUwkTraits = 93045, kUwkFreeze = 93048, kUwkGnome = 93051, kUwkSelf = 93054, kUwkBaby = 93057;
        const BindingFlags kUwkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). UwkDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool UwkTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void UwkDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool UwkHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sUwkPlan = typeof(AcademicCareer).GetField("mCourseSchedule", kUwkAll), sUwkWarn = typeof(AcademicCareer).GetField("mFirstClassWarningAlarm", kUwkAll), sUwkLead = typeof(AcademicCareer).GetField("kHoursBeforeFirstCourseToDisplayTNS", kUwkAll), sUwkTag = typeof(AcademicCareer).GetField("kHoursBeforeCourseStartToDisplayMapTag", kUwkAll);
        static readonly MethodInfo sUwkTell = typeof(AcademicCareer).GetMethod("ShowCoursesStartingSoonTNS", kUwkAll), sUwkSit = typeof(StudyWithGroup).GetMethod("SitAndStudyInChair", kUwkAll);
        static readonly FieldInfo sUwkTones = typeof(InteractionInstance).GetField("mAvailableTones", kUwkAll), sUwkGrades = typeof(Sim.ReceiveReportCard).GetField("termGPAs", kUwkAll), sUwkDecay = typeof(Motive).GetField("mInstanceHasDecay", kUwkAll);
        static readonly FieldInfo sUwkLight = typeof(AcademicTextBook.StudyFromBook).GetField("mDefaultTone", kUwkAll), sUwkGain = typeof(AcademicStudyTone).GetField("mMotiveMultiplier", kUwkAll), sUwkLong = typeof(AcademicTextBook.StudyFromBook).GetField("kTimeToSpendStudying", kUwkAll), sUwkSleep = typeof(Sim).GetField("kDefaultSleepTime", kUwkAll);
        static readonly Type sUwkRace = typeof(TrainingPosts).GetNestedType("TrainForRacingBase", kUwkAll), sUwkShowing = typeof(Pregnancy).GetNestedType("ShowPregnancy", kUwkAll);
        public static Sim sUwkTest;  // forced repro: this NPC counts as a Sim of the player
        delegate void UwkSitFn(Sim sim, ISittable sittable);

        static void ApplyUniWeek()
        {
            World.OnWorldQuitEventHandler += delegate { sUwkStudied.Clear(); };  // an earlier save of the same day asks again
            if (ShortcutOn("firstclassnotice") && UwkHave("firstclassnotice", sUwkPlan, "AcademicCareer.mCourseSchedule") && UwkHave("firstclassnotice", sUwkWarn, "AcademicCareer.mFirstClassWarningAlarm") && UwkHave("firstclassnotice", sUwkLead, "AcademicCareer.kHoursBeforeFirstCourseToDisplayTNS") && UwkHave("firstclassnotice", sUwkTell, "AcademicCareer.ShowCoursesStartingSoonTNS"))
                Patch(typeof(AcademicCareer), "CreateCoursesForToday", Type.EmptyTypes, typeof(UwkDayHook), "DayHook", "DayOrig");
            if (ShortcutOn("groupstudyseats") && UwkHave("groupstudyseats", sUwkSit, "StudyWithGroup.SitAndStudyInChair"))
            {
                Patch(typeof(StudyWithGroup), "GetTablesToStudyAt", new Type[] { typeof(int) }, typeof(UwkTablesHook), "TablesHook", "TablesOrig");
                Patch(typeof(StudyWithGroup), "SitAndStudyAtTables", new Type[] { typeof(List<Sim>) }, typeof(UwkSeatsHook), "SeatsHook", "SeatsOrig");
            }
            bool study = ShortcutOn("studytonekeep") && UwkHave("studytonekeep", sUwkTones, "InteractionInstance.mAvailableTones"), gym = ShortcutOn("workouttonekeep") && UwkHave("workouttonekeep", sUwkTones, "InteractionInstance.mAvailableTones");
            bool gnome = ShortcutOn("bookgnome") && UwkHave("bookgnome", sUwkLight, "StudyFromBook.mDefaultTone") && UwkHave("bookgnome", sUwkGain, "AcademicStudyTone.mMotiveMultiplier") && UwkHave("bookgnome", sUwkTones, "InteractionInstance.mAvailableTones");
            if (study || gym) Patch(typeof(InteractionInstance), "set_CurrentITone", new Type[] { typeof(ITone) }, typeof(UwkPickHook), "PickHook", "PickOrig");  // for studytonekeep
            if (study || gnome) Patch(typeof(AcademicTextBook.StudyFromBook), "SetupInteractionTones", Type.EmptyTypes, typeof(UwkBookHook), "BookHook", "BookOrig");  // for studytonekeep
            if (study)
            {
                Patch(typeof(Computer.StudyAtComputer), "SetupInteractionTones", Type.EmptyTypes, typeof(UwkComputerHook), "ComputerHook", "ComputerOrig");  // for studytonekeep
                Patch(typeof(Phone.StudyWithPhone), "SetupInteractionTones", Type.EmptyTypes, typeof(UwkPhoneHook), "PhoneHook", "PhoneOrig");  // for studytonekeep
            }
            if (gym)
            {
                Patch(typeof(AthleticGameObject.WorkOut), "ConfigureInteraction", Type.EmptyTypes, typeof(UwkGymHook), "GymHook", "GymOrig");  // for workouttonekeep
                if (UwkHave("workouttonekeep", sUwkRace, "TrainingPosts.TrainForRacingBase")) Patch(sUwkRace, "ConfigureInteraction", Type.EmptyTypes, typeof(UwkRaceHook), "RaceHook", "RaceOrig");  // for workouttonekeep
            }
            if (gnome) Patch(typeof(AcademicTextBook.StudyFromBook), "DoStudyFromBook", new Type[] { typeof(bool) }, typeof(UwkReadHook), "ReadHook", "ReadOrig");  // for bookgnome
            if (ShortcutOn("reportcardonce") && UwkHave("reportcardonce", sUwkGrades, "ReceiveReportCard.termGPAs"))
            {
                Patch(typeof(ReportCard), "Show", new Type[] { typeof(IReportCardData[]) }, typeof(UwkCardHook), "CardHook", "CardOrig");
                Patch(typeof(Sim.ReceiveReportCard), "Run", Type.EmptyTypes, typeof(UwkLetterHook), "LetterHook", "LetterOrig");
            }
            bool traits = ShortcutOn("traitkeepneeds"), freeze = ShortcutOn("gradefreezekeep") && UwkHave("gradefreezekeep", sUwkDecay, "Motive.mInstanceHasDecay");
            if (traits || freeze) Patch(typeof(Autonomy), "RecreateAllMotives", Type.EmptyTypes, typeof(UwkNeedsHook), "NeedsHook", "NeedsOrig");  // for traitkeepneeds
            if (traits)
            {
                Patch(typeof(TraitManager), "AddRandomTrait", new Type[] { typeof(int), typeof(bool) }, typeof(UwkTraitHook), "AddHook", "AddOrig");  // for traitkeepneeds
                Patch(typeof(TraitManager), "RandomizeTraitsDuringGameplay", new Type[] { typeof(int) }, typeof(UwkTraitHook), "MixHook", "MixOrig");  // for traitkeepneeds
                Patch(typeof(TraitManager), "MakeOppositeDuringGameplay", new Type[] { typeof(int) }, typeof(UwkTraitHook), "TurnHook", "TurnOrig");  // for traitkeepneeds
            }
            if (ShortcutOn("gradestudy") && UwkHave("gradestudy", sUwkPlan, "AcademicCareer.mCourseSchedule") && UwkHave("gradestudy", sUwkTag, "AcademicCareer.kHoursBeforeCourseStartToDisplayMapTag") && UwkHave("gradestudy", sUwkLong, "StudyFromBook.kTimeToSpendStudying") && UwkHave("gradestudy", sUwkSleep, "Sim.kDefaultSleepTime"))
                Patch(typeof(InteractionQueue), "DeQueue", new Type[] { typeof(bool) }, typeof(UwkIdleHook), "DoneHook", "DoneOrig");
            if (ShortcutOn("pregclasskeep") && UwkHave("pregclasskeep", sUwkShowing, "Pregnancy.ShowPregnancy") && Patch(sUwkShowing, "Run", Type.EmptyTypes, typeof(UwkBellyHook), "BellyHook", "BellyOrig"))
                Patch(typeof(Occupation), "RemoveAllJobs", Type.EmptyTypes, typeof(UwkJobsHook), "JobsHook", "JobsOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The start hour of the next course of today; -1: none is left.
        internal static float UwkNext(float[] starts, bool[] today, float now)
        {
            float best = -1f;
            for (int i = 0; i < starts.Length; i++) if (today[i] && starts[i] > now && (best < 0f || starts[i] < best)) best = starts[i];
            return best;
        }

        // Is there time to study now? Hours until the next course of today (-1: none), until the Sim has to be asleep, and for one session.
        internal static bool UwkTime(float untilCourse, float untilBed, float session, float tag) { return untilBed > session && (untilCourse < 0f || untilCourse > session + tag); }

        // ---- firstclassnotice ----------------------------------------------------------------------------------------------

        static float UwkFirstToday(AcademicCareer c)
        {
            List<AcademicCareer.CourseCreationSpec> plan = (List<AcademicCareer.CourseCreationSpec>)sUwkPlan.GetValue(c);
            if (plan == null) return -1f;
            float[] at = new float[plan.Count];
            bool[] today = new bool[plan.Count];
            for (int i = 0; i < at.Length; i++) { at[i] = plan[i].mCourseStartTime; today[i] = (plan[i].mJobCreationSpec.JobStaticData.DaysAvailable & SimClock.CurrentDayOfWeek) != 0; }
            return UwkNext(at, today, SimClock.HoursPassedOfDay);
        }

        public class UwkDayHook
        {
            public void DayHook()
            {
                DayOrig();
                try
                {
                    AcademicCareer c = (AcademicCareer)(object)this;
                    AlarmHandle was = (AlarmHandle)sUwkWarn.GetValue(c);
                    if (was == AlarmHandle.kInvalidHandle || c.OwnerSim == null) return;  // no notice today
                    float next = UwkFirstToday(c), lead = (float)sUwkLead.GetValue(null), first = ((List<AcademicCareer.CourseCreationSpec>)sUwkPlan.GetValue(c))[0].mCourseStartTime;
                    if (next == first && next - lead >= SimClock.HoursPassedOfDay || !UwkTry("firstclassnotice", kUwkFirst)) return;  // EA's moment is right
                    c.OwnerSim.RemoveAlarm(was);
                    sUwkWarn.SetValue(c, AlarmHandle.kInvalidHandle);
                    if (next >= 0f)
                    {
                        float wait = next - lead - SimClock.HoursPassedOfDay;
                        sUwkWarn.SetValue(c, c.OwnerSim.AddAlarm(wait > 0f ? wait : 0f, TimeUnit.Hours, (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), c, sUwkTell), "Courses Starting Soon Alarm", AlarmType.AlwaysPersisted));
                    }
                    UwkDone(((AlarmHandle)sUwkWarn.GetValue(c) != AlarmHandle.kInvalidHandle) == next >= 0f, kUwkFirst);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUwkFirst + 2]++; }
            }
            public void DayOrig() { }
        }

        // ---- groupstudyseats -----------------------------------------------------------------------------------------------

        static float UwkFar(Sim s, ITableDining t)
        {
            GameObject g = t as GameObject;
            return g == null ? float.MaxValue : s.GetDistanceToObject(g) + (g.Level != s.Level ? 1000f : g.RoomId != s.RoomId ? 100f : 0f);  // this room, then this floor
        }

        public class UwkTablesHook
        {
            public List<ITableDining> TablesHook(int numSims)
            {
                List<ITableDining> l = TablesOrig(numSims);
                try
                {
                    Sim s = ((InteractionInstance)(object)this).InstanceActor;
                    if (l != null && l.Count > 1 && s != null && ShortcutOn("groupstudyseats")) l.Sort(delegate (ITableDining a, ITableDining b) { return UwkFar(s, a).CompareTo(UwkFar(s, b)); });
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUwkSeats + 2]++; }
                return l;
            }
            public List<ITableDining> TablesOrig(int numSims) { return null; }
        }

        static int UwkStudying(Sim s)
        {
            int n = 0;
            if (s != null && s.InteractionQueue != null) foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is StudyWith) n++;
            return n;
        }

        public class UwkSeatsHook
        {
            public bool SeatsHook(List<Sim> sims)
            {
                int[] had = null;
                try { if (sims != null) { had = new int[sims.Count]; for (int i = 0; i < had.Length; i++) had[i] = UwkStudying(sims[i]); } }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUwkSeats + 2]++; }
                bool r = SeatsOrig(sims);
                if (!r || had == null) return r;
                try
                {
                    List<Sim> left = new List<Sim>();
                    for (int i = 0; i < had.Length; i++) if (sims[i] != null && !sims[i].HasBeenDestroyed && UwkStudying(sims[i]) <= had[i]) left.Add(sims[i]);
                    if (left.Count == 0 || !UwkTry("groupstudyseats", kUwkSeats)) return r;
                    if (left.Count == had.Length) { UwkDone(true, kUwkSeats); return false; }  // nobody sits: EA's own way for a group without a table
                    UwkSitFn go = (UwkSitFn)Bind(typeof(UwkSitFn), this, sUwkSit);
                    foreach (Sim s in left) go(s, null);
                    UwkDone(UwkStudying(left[0]) > 0, kUwkSeats);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUwkSeats + 2]++; }
                return r;
            }
            public bool SeatsOrig(List<Sim> sims) { return false; }
        }

        // ---- studytonekeep, workouttonekeep ----------------------------------------------------------------------------------

        // Sim and kind of work -> name of the tone; "" = the default one ("study a little"). In memory only.
        static readonly Dictionary<string, string> sUwkTone = new Dictionary<string, string>();

        static string UwkName(Tone t)
        {
            AcademicStudyTone a = t as AcademicStudyTone;
            return a != null ? a.GetToneKeyName() : t.GetType().Name;
        }

        // What this work is remembered under; null: not one of these.
        static string UwkKey(InteractionInstance i, List<Tone> tones, out string sw)
        {
            sw = null;
            Sim s = i != null ? i.InstanceActor : null;
            if (s == null || s.SimDescription == null || tones == null || tones.Count == 0 || !(s.IsSelectable || s == sUwkTest)) return null;
            string kind;
            if (tones[0] is AcademicStudyTone) { kind = "study"; sw = "studytonekeep"; }
            else if (tones[0] is Athletic.AthleticTone) { kind = "gym"; sw = "workouttonekeep"; }
            else if (tones[0].GetType().DeclaringType == typeof(TrainingPosts)) { kind = "race"; sw = "workouttonekeep"; }
            else return null;
            return kind + s.SimDescription.SimDescriptionId.ToString();
        }

        public class UwkPickHook
        {
            // The setter only the queue panel of the player uses.
            public void PickHook(ITone value)
            {
                PickOrig(value);
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    List<Tone> tones = (List<Tone>)sUwkTones.GetValue(i);
                    string sw, key = UwkKey(i, tones, out sw);
                    if (key == null || !(ShortcutOn(sw) || i.InstanceActor == sUwkTest)) return;
                    if (i.CurrentTone != null) sUwkTone[key] = UwkName(i.CurrentTone);
                    else if (value == null) sUwkTone[key] = "";
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUwkStudy + 2]++; }
            }
            public void PickOrig(ITone value) { }
        }

        // The tones of a new piece of work are ready.
        static void UwkReady(InteractionInstance i)
        {
            int would = kUwkStudy;
            try
            {
                List<Tone> tones = (List<Tone>)sUwkTones.GetValue(i);
                string sw, name, key = UwkKey(i, tones, out sw);
                if (sw == "workouttonekeep") would = kUwkGym;
                if (key == null || !sUwkTone.TryGetValue(key, out name)) return;
                Tone want = null;
                foreach (Tone t in tones) if (UwkName(t) == name) want = t;
                Sims3.UI.Hud.StringDelegate why;
                if (want == i.CurrentTone || want == null && name != "" || want != null && !want.Test(i, out why) || !UwkTry(sw, would)) return;
                i.CurrentTone = want;
                UwkDone(i.CurrentTone == want, would);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[would + 2]++; }
        }

        public class UwkBookHook
        {
            public void BookHook()
            {
                BookOrig();
                InteractionInstance i = (InteractionInstance)(object)this;
                UwkGnome(i);
                if (ShortcutOn("studytonekeep") || i.InstanceActor == sUwkTest) UwkReady(i);
            }
            public void BookOrig() { }
        }

        public class UwkComputerHook
        {
            public void ComputerHook() { ComputerOrig(); UwkReady((InteractionInstance)(object)this); }
            public void ComputerOrig() { }
        }

        public class UwkPhoneHook
        {
            public void PhoneHook() { PhoneOrig(); UwkReady((InteractionInstance)(object)this); }
            public void PhoneOrig() { }
        }

        public class UwkGymHook
        {
            public void GymHook()
            {
                GymOrig();
                InteractionInstance i = (InteractionInstance)(object)this;
                if (i.InstanceActor != null && i.InstanceActor.SimDescription.TeenOrAbove) UwkReady(i);  // a child has no tones, and no stage for them
            }
            public void GymOrig() { }
        }

        public class UwkRaceHook
        {
            public void RaceHook() { RaceOrig(); UwkReady((InteractionInstance)(object)this); }
            public void RaceOrig() { }
        }

        // ---- bookgnome -----------------------------------------------------------------------------------------------------

        // Book: EA adds a variable that is never set. Computer and phone put the gnome's part there.
        static void UwkGnome(InteractionInstance i)
        {
            try
            {
                Sim s = i.InstanceActor;
                float more = s == null || s.Inventory == null || s.LotCurrent == null ? 0f : GraduationGnome.GetGraduationGnomeStudyMultiplier(s);
                if (more == 0f || !UwkTry("bookgnome", kUwkGnome)) return;
                List<Tone> all = new List<Tone>((List<Tone>)sUwkTones.GetValue(i));
                all.Add((Tone)sUwkLight.GetValue(i));
                foreach (Tone t in all) if (t is AcademicStudyTone) sUwkGain.SetValue(t, (float)sUwkGain.GetValue(t) + more);
                UwkDone(all.Count > 1, kUwkGnome);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kUwkGnome + 2]++; }
        }

        public class UwkReadHook
        {
            public bool ReadHook(bool addToUseList)
            {
                bool r = ReadOrig(addToUseList);
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    AcademicStudyTone t = i.CurrentTone as AcademicStudyTone;
                    if (t != null && t.GetToneKeyName() == "StudyHard" && i.InstanceActor != null && ShortcutOn("bookgnome")) GraduationGnome.AddGnomeToInventory(i.InstanceActor, false);  // as after studying at the computer; EA's chance
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUwkGnome + 2]++; }
                return r;
            }
            public bool ReadOrig(bool addToUseList) { return false; }
        }

        // ---- reportcardonce ------------------------------------------------------------------------------------------------

        static object sUwkShown;  // the grades of the term that were shown: one object for the whole household
        static bool sUwkOurs;

        static object UwkGradesOf(InteractionInstance i) { return i is Sim.ReceiveReportCard ? sUwkGrades.GetValue(i) : null; }

        public class UwkCardHook
        {
            public static void CardHook(IReportCardData[] ReportCardInfo)
            {
                try
                {
                    Sim s = PlumbBob.SelectedActor;
                    object now = sUwkOurs || s == null ? null : UwkGradesOf(s.CurrentInteraction);
                    if (now != null)
                    {
                        if (now == sUwkShown && UwkTry("reportcardonce", kUwkCard)) { UwkDone(true, kUwkCard); return; }
                        sUwkShown = now;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUwkCard + 2]++; }
                CardOrig(ReportCardInfo);
            }
            public static void CardOrig(IReportCardData[] ReportCardInfo) { }
        }

        // The window EA builds inside ReceiveReportCard.Run, for the whole household.
        static bool UwkCards(Dictionary<ulong, AcademicsUtility.AcademicGrade> grades)
        {
            List<IReportCardData> l = new List<IReportCardData>();
            string sting = "succ";
            foreach (Sim s in Household.ActiveHousehold.Sims)
            {
                if (s.DegreeManager == null) continue;
                AcademicDegree d = s.DegreeManager.GetElement(s.DegreeManager.LastStudiedDegree);
                if (d == null) continue;
                AcademicsUtility.AcademicGrade term;
                Sim.ReceiveReportCard.ReportCardData c = new Sim.ReceiveReportCard.ReportCardData();
                c.SimName = s.SimDescription.FullName;
                c.DegreeName = d.AcademicDegreeStaticData.DegreeName;
                c.OverallGPA = AcademicsUtility.GetGradeString(d.CurrentGpaAsLetterGrade);
                c.TermGPA = grades.TryGetValue(s.SimDescription.SimDescriptionId, out term) ? AcademicsUtility.GetGradeString(term) : Localization.LocalizeString("Ui/Caption/HUD/School:GradeA");  // as EA does
                if (s == PlumbBob.SelectedActor && d.CurrentGpaAsLetterGrade <= AcademicsUtility.AcademicGrade.C) sting = "fail";
                c.TotalCredits = d.RequiredNumberOfCredit;
                c.CreditsEarned = d.NumberOfCreditsTowardDegree;
                c.Graduating = c.CreditsEarned >= d.RequiredNumberOfCredit;
                l.Add(c);
            }
            if (l.Count == 0) return false;
            Audio.StartSound("sting_ep9_apptitude_" + sting);
            sUwkOurs = true;
            try { ReportCard.Show(l.ToArray()); }
            finally { sUwkOurs = false; }
            return true;
        }

        public class UwkLetterHook
        {
            public bool LetterHook()
            {
                bool r = LetterOrig();
                try
                {
                    InteractionInstance me = (InteractionInstance)(object)this;
                    Dictionary<ulong, AcademicsUtility.AcademicGrade> grades = (Dictionary<ulong, AcademicsUtility.AcademicGrade>)sUwkGrades.GetValue(me);
                    if (grades == null || grades.Count == 0 || grades == sUwkShown || me.InstanceActor == null || me.InstanceActor.Household == null || me.InstanceActor.Household != Household.ActiveHousehold) return r;
                    foreach (Sim s in Household.ActiveHousehold.Sims)
                        if (s.InteractionQueue != null) foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != me && UwkGradesOf(i) == grades) return r;  // somebody still has to read his
                    if (!UwkTry("reportcardonce", kUwkCard)) return r;
                    sUwkShown = grades;
                    UwkDone(UwkCards(grades), kUwkCard);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUwkCard + 2]++; }
                return r;
            }
            public bool LetterOrig() { return false; }
        }

        // ---- traitkeepneeds, gradefreezekeep ---------------------------------------------------------------------------------

        static int sUwkChanging;  // a trait change is running

        public class UwkNeedsHook
        {
            public void NeedsHook()
            {
                Sim s = null;
                Dictionary<CommodityKind, float> was = null;
                bool still = false;
                try
                {
                    s = ((Autonomy)(object)this).Actor;
                    if (s != null && s.Motives != null)
                    {
                        if (sUwkChanging > 0 && UwkTry("traitkeepneeds", kUwkTraits)) { was = new Dictionary<CommodityKind, float>(); foreach (Motive m in s.Motives.AllMotives) was[m.Commodity] = m.Value; }
                        Motive g = s.Motives.GetMotive(CommodityKind.AcademicPerformance);
                        still = g != null && s.OccupationAsAcademicCareer != null && s.OccupationAsAcademicCareer.HasTermStarted && !(bool)sUwkDecay.GetValue(g);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUwkTraits + 2]++; }
                NeedsOrig();
                try
                {
                    if (was != null)
                    {
                        // EA's own way at a birthday (AgeUp.RecreateAllMotivesPreservingValues)
                        foreach (KeyValuePair<CommodityKind, float> v in was) s.Motives.SetValue(v.Key, v.Value);
                        UwkDone(true, kUwkTraits);
                    }
                    Motive g = still ? s.Motives.GetMotive(CommodityKind.AcademicPerformance) : null;
                    if (g == null || !(bool)sUwkDecay.GetValue(g) || !UwkTry("gradefreezekeep", kUwkFreeze)) return;
                    g.FreezeDecay(false);
                    UwkDone(!(bool)sUwkDecay.GetValue(g), kUwkFreeze);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUwkFreeze + 2]++; }
            }
            public void NeedsOrig() { }
        }

        public class UwkTraitHook
        {
            public void AddHook(int NumberToAdd, bool duringGameplay)
            {
                sUwkChanging++;
                try { AddOrig(NumberToAdd, duringGameplay); }
                finally { sUwkChanging--; }
            }
            public void AddOrig(int NumberToAdd, bool duringGameplay) { }

            public bool MixHook(int numberToRandomize)
            {
                sUwkChanging++;
                try { return MixOrig(numberToRandomize); }
                finally { sUwkChanging--; }
            }
            public bool MixOrig(int numberToRandomize) { return false; }

            public int TurnHook(int numberToChange)
            {
                sUwkChanging++;
                try { return TurnOrig(numberToChange); }
                finally { sUwkChanging--; }
            }
            public int TurnOrig(int numberToChange) { return 0; }
        }

        // ---- gradestudy ----------------------------------------------------------------------------------------------------

        static readonly Dictionary<ulong, int> sUwkStudied = new Dictionary<ulong, int>();  // student -> day of the last session of his own

        // Would this student study now if he thought of it? Free will on, at home, nothing to do, no need low, awake for long enough.
        static bool UwkShould(Sim s)
        {
            AcademicCareer c = s.OccupationAsAcademicCareer;
            if (c == null || !(s.IsSelectable || s == sUwkTest) || !c.HasTermStarted || c.GetGradeAsLetter() >= AcademicsUtility.AcademicGrade.C || s.LotCurrent == null || s.LotCurrent != s.LotHome) return false;
            if (!AutonomyRestrictions.IsAnyAutonomyEnabled(s) || s.IsSleeping || s.Conversation != null || s.SimDescription.IsPregnant && s.Autonomy.BabyIsComing || s.Autonomy.IsFireOnLot || s.Autonomy.IsOnFire) return false;
            if (s.Motives.StressInteractionTest() || s.MoodManager.IsInStrongNegativeMood || s.BuffManager.HasElement(BuffNames.Tired) || s.BuffManager.HasElement(BuffNames.Exhausted) || s.BuffManager.HasElement(BuffNames.StudyFatigue)) return false;
            if (s.HasTrait(TraitNames.CouchPotato) || s.HasTrait(TraitNames.Rebellious) || s.HasTrait(TraitNames.Slob)) return false;
            if (Party.GetIsGuestOrHostAtAParty(s) != null || s.GetSituationOfType<GroupingSituation>() != null) return false;
            float next = UwkFirstToday(c), now = SimClock.HoursPassedOfDay;
            return UwkTime(next < 0f ? -1f : next - now, s.HoursUntilWakeupTime - (float)sUwkSleep.GetValue(null), (float)sUwkLong.GetValue(null) / 60f, (float)sUwkTag.GetValue(null));
        }

        public class UwkIdleHook
        {
            // An action of the Sim is over.
            public void DoneHook(bool succeeded)
            {
                Sim s = null;
                try
                {
                    InteractionInstance i = ((InteractionQueue)(object)this).GetHeadInteraction();
                    s = i != null ? i.InstanceActor : null;
                    if (s != null && (s.HasBeenDestroyed || s.OccupationAsAcademicCareer == null || s.InteractionQueue != (object)this)) s = null;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUwkSelf + 2]++; }
                DoneOrig(succeeded);
                if (s == null) return;
                try
                {
                    int day = SimClock.ElapsedCalendarDays(), was;
                    if (s.InteractionQueue.Count > 0 || sUwkStudied.TryGetValue(s.SimDescription.SimDescriptionId, out was) && was == day || !UwkShould(s)) return;
                    sUwkStudied[s.SimDescription.SimDescriptionId] = day;
                    if (!UwkTry("gradestudy", kUwkSelf)) return;
                    // EA's own action of a study group for one Sim: textbook or phone, whatever is in the pocket
                    UwkDone(s.InteractionQueue.Add(StudyWith.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true)), kUwkSelf);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUwkSelf + 2]++; }
            }
            public void DoneOrig(bool succeeded) { }
        }

        // ---- pregclasskeep -------------------------------------------------------------------------------------------------

        static readonly List<Sim> sUwkBelly = new List<Sim>();  // whose pregnancy is just showing

        public class UwkBellyHook
        {
            public bool BellyHook()
            {
                Sim s = ((InteractionInstance)(object)this).InstanceActor;
                sUwkBelly.Add(s);
                try { return BellyOrig(); }
                finally { sUwkBelly.Remove(s); }
            }
            public bool BellyOrig() { return false; }
        }

        public class UwkJobsHook
        {
            public void JobsHook()
            {
                try
                {
                    AcademicCareer c = sUwkBelly.Count > 0 ? (object)this as AcademicCareer : null;
                    if (c != null && c.Jobs != null && sUwkBelly.Contains(c.OwnerSim) && UwkTry("pregclasskeep", kUwkBaby)) { UwkDone(true, kUwkBaby); return; }  // a class is no gig; EA plans the next ones as before
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUwkBaby + 2]++; }
                JobsOrig();
            }
            public void JobsOrig() { }
        }
    }
}
