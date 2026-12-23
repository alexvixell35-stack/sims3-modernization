using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.ActiveCareer;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // docs/12364. A move to another town and the library write a household with ExportContent and read it back with ImportContent. What a job or a
    // school forgets there. The hooks always go in; the switches are read per call. [verified, decompiled]
    // Counters are would (switch off, something was lost) / fixed (switch on, put right) / errors.
    //
    //   movepension  [118441-118443] ON: a job on the map keeps the earnings its pension is made of and the day it was left; the age at hire comes back right
    //                (the earnings of a Sim who still works only together with movehiredate: they are divided by the days since the hire date)
    //   movehiredate [118444-118446] ON: dates are counted in the clock of the new town
    //   moveschool   [118447-118449] ON: the school grade and the after-school classes come along
    //
    // Every key is one of ours. EA's reader looks keys up and never sees one it does not ask for; an export without our keys gives us nothing to read.
    public static partial class Fixes
    {
        const int kMvjPension = 118441, kMvjDate = 118444, kMvjSchool = 118447;
        const long kMvjDay = 54000L;  // ticks of a Sim day (SimClock.ConvertToTicks)
        const uint kMvjEaAge = 159035943u;  // Occupation's own key for the age at hire
        const BindingFlags kMvjAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static uint sMvjEarned, sMvjLeft, sMvjAge, sMvjClock, sMvjGrade, sMvjClasses, sMvjRecitals;

        static readonly FieldInfo sMvjEarnedF = typeof(ActiveCareer).GetField("mLifetimeEarningsForPensionCalculation", kMvjAll), sMvjLevelF = typeof(Occupation).GetField("mWhenCurLevelStarted", kMvjAll),
            sMvjGradeF = typeof(Career).GetField("mPerformance", kMvjAll), sMvjGradeStartF = typeof(Career).GetField("mPerformanceAtBeginningOfData", kMvjAll),
            sMvjStateF = typeof(LongTermRelationship).GetField("mWhenStateStarted", kMvjAll), sMvjPostF = typeof(SocialNetworkingSkill).GetField("mNoPostTickCount", kMvjAll),
            sMvjSubjectsF = typeof(Photography).GetField("mSubjectRecords", kMvjAll), sMvjSizesF = typeof(Photography).GetField("mSizeRecords", kMvjAll),
            sMvjAuditionF = typeof(AfterschoolActivity).GetField("HasHadAuditionOffered", kMvjAll), sMvjRecitalF = typeof(AfterschoolActivity).GetField("HasHadRecitalOffered", kMvjAll);
        static readonly Type sMvjPhoto = typeof(Photography).GetNestedType("SubjectRecord", kMvjAll);
        static readonly FieldInfo sMvjPhotoF = sMvjPhoto == null ? null : sMvjPhoto.GetField("mLastCaptured", kMvjAll);
        static bool sMvjPensionOk, sMvjDateOk, sMvjSchoolOk;

        // Test only (ForceMoveJobHandlers.cs): the export is written as if the old town's clock were this far ahead. 0 in play.
        public static long sMvjTestAhead;

        static bool MvjHave(string sw, params FieldInfo[] all)
        {
            foreach (FieldInfo f in all) if (f == null) { AppliedLog().Add(sw + ": a field was not found, does nothing"); return false; }
            return true;
        }

        static void ApplyMoveJob()
        {
            sMvjPensionOk = MvjHave("movepension", sMvjEarnedF);
            sMvjDateOk = MvjHave("movehiredate", sMvjLevelF, sMvjStateF, sMvjPostF, sMvjSubjectsF, sMvjSizesF, sMvjPhotoF);
            sMvjSchoolOk = MvjHave("moveschool", sMvjGradeF, sMvjGradeStartF, sMvjAuditionF, sMvjRecitalF);
            sMvjEarned = ResourceUtils.HashString32("ts3fixes.MoveJob.PensionEarnings");
            sMvjLeft = ResourceUtils.HashString32("ts3fixes.MoveJob.DateLeft");
            sMvjAge = ResourceUtils.HashString32("ts3fixes.MoveJob.AgeAtHire");
            sMvjClock = ResourceUtils.HashString32("ts3fixes.MoveJob.ExportClock");
            sMvjGrade = ResourceUtils.HashString32("ts3fixes.MoveJob.SchoolGrade");
            sMvjClasses = ResourceUtils.HashString32("ts3fixes.MoveJob.AfterSchool");
            sMvjRecitals = ResourceUtils.HashString32("ts3fixes.MoveJob.Recitals");
            Type[] r = { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, w = { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) };
            // the reader first: data nobody reads is harmless, but it would be useless
            if (Patch(typeof(Occupation), "ImportContent", r, typeof(MvjJobHook), "ImportHook", "ImportOrig")) Patch(typeof(Occupation), "ExportContent", w, typeof(MvjJobHook), "ExportHook", "ExportOrig");
            if (Patch(typeof(Career), "ImportContent", r, typeof(MvjCareerHook), "ImportHook", "ImportOrig")) Patch(typeof(Career), "ExportContent", w, typeof(MvjCareerHook), "ExportHook", "ExportOrig");
            if (Patch(typeof(Household), "ImportContent", r, typeof(MvjHouseHook), "ImportHook", "ImportOrig")) Patch(typeof(Household), "ExportContent", w, typeof(MvjHouseHook), "ExportHook", "ExportOrig");
            World.OnWorldLoadFinishedEventHandler -= MvjWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += MvjWorldLoaded;
        }

        static bool MvjCase(string sw, int slot)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[slot]++;
            return false;
        }

        static void MvjError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // ---- pure rules (also used by the check)

        // A date of the old town in the clock of the new one: as long ago as it was at the export. known: the export told its clock. Without it only a
        // date in the future is certainly wrong, and that one becomes `instead`. 0 is EA's "never".
        // A date before the first day of the town is a negative number. EA asks for the weekday only within one day of now, and a negative number has
        // none (SimClock.IntToDay throws), so such a date is moved to one full day ago.
        internal static long MvjDate(long date, bool known, long shift, long now, long instead)
        {
            if (date == 0L) return 0L;
            long d = known ? date + shift : date;
            if (d > now) d = known ? now : instead;
            if (d < 0L && now - d < kMvjDay) d = now - kMvjDay;
            return d == 0L ? 1L : d;
        }

        // The same for the day of the last term, a plain number of days; below zero is EA's "never".
        internal static int MvjDayNumber(int day, bool known, long shift, long now)
        {
            if (day < 0) return day;
            long today = now / kMvjDay, d = known ? day + today - (now - shift) / kMvjDay : day;
            return (int)Math.Max(0L, Math.Min(today, d));
        }

        // ---- movepension

        static bool MvjIsJob(Occupation o) { return o.OwnerDescription != null && o.OwnerDescription.CareerManager != null && o.OwnerDescription.CareerManager.Occupation == o; }

        public class MvjJobHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(resKeyTable, objIdTable, writer);
                ActiveCareer a = (object)this as ActiveCareer;
                if (a == null || !sMvjPensionOk) return r;
                try
                {
                    int earned = (int)sMvjEarnedF.GetValue(a);
                    // A Sim who works has not left. A date there is an old one (EA forgets it, and that is right), or the marker of #1765, which is negative.
                    long left = a.mDateLeftOccupation.Ticks;
                    if (left > 0L && MvjIsJob(a)) left = 0L;
                    if (earned == 0 && left == 0L || !MvjCase("movepension", kMvjPension)) return r;
                    writer.WriteInt32(sMvjEarned, earned);
                    writer.WriteInt64(sMvjLeft, left);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { MvjError("movepension", kMvjPension, e); }
                return r;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                try
                {
                    Occupation o = (Occupation)(object)this;
                    if (!ShortcutOn("movepension")) return r;
                    // EA reads the age and then stores the id of the former boss in its place
                    uint age; int earned; long left; bool did = false;
                    if (reader.ReadUint32(kMvjEaAge, out age, 0u) && age != 0u && o.mAgeWhenJobFirstStarted != (CASAgeGenderFlags)age) { o.mAgeWhenJobFirstStarted = (CASAgeGenderFlags)age; did = true; }
                    if (sMvjPensionOk && o is ActiveCareer && reader.ReadInt32(sMvjEarned, out earned, 0))
                    {
                        sMvjEarnedF.SetValue(o, earned);
                        if (reader.ReadInt64(sMvjLeft, out left, 0L)) o.mDateLeftOccupation = new DateAndTime(left);
                        did = true;
                    }
                    if (did) PatchCounters()[kMvjPension + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { MvjError("movepension", kMvjPension, e); }
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }
        }

        // ---- moveschool; the age at hire of the jobs in a building, which EA doesn't write at all, belongs to movepension

        public class MvjCareerHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(resKeyTable, objIdTable, writer);
                Career c = (Career)(object)this;
                School s = c as School;
                try
                {
                    if (s == null) { if (c.mAgeWhenJobFirstStarted != 0 && MvjCase("movepension", kMvjPension)) writer.WriteUint32(sMvjAge, (uint)c.mAgeWhenJobFirstStarted); }
                    else if (sMvjSchoolOk && MvjCase("moveschool", kMvjSchool)) MvjSchoolOut(s, writer);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { MvjCareerError(s, e); }
                return r;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                Career c = (Career)(object)this;
                School s = c as School;
                try
                {
                    uint age;
                    if (s == null)
                    {
                        if (ShortcutOn("movepension") && reader.ReadUint32(sMvjAge, out age, 0u) && age != 0u) { c.mAgeWhenJobFirstStarted = (CASAgeGenderFlags)age; PatchCounters()[kMvjPension + 1]++; }
                    }
                    else if (sMvjSchoolOk && ShortcutOn("moveschool")) MvjSchoolIn(s, reader);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { MvjCareerError(s, e); }
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }
        }

        static void MvjCareerError(School s, Exception e)
        {
            if (s != null) MvjError("moveschool", kMvjSchool, e); else MvjError("movepension", kMvjPension, e);
        }

        static void MvjSchoolOut(School s, IPropertyStreamWriter w)
        {
            w.WriteFloat(sMvjGrade, (float)sMvjGradeF.GetValue(s));
            List<AfterschoolActivity> a = s.AfterschoolActivities;
            if (a != null && a.Count > 0)
            {
                int[] v = new int[a.Count];
                for (int i = 0; i < v.Length; i++) v[i] = (int)a[i].CurrentActivityType | ((bool)sMvjAuditionF.GetValue(a[i]) ? 256 : 0) | ((bool)sMvjRecitalF.GetValue(a[i]) ? 512 : 0);
                w.WriteInt32(sMvjClasses, v);
            }
            List<AfterschoolActivityType> done = s.CompletedAfterschoolActivityRecitals;
            int n = done == null ? 0 : done.Count;
            if (n == 0 && !s.HasCompletedTeenAfterschoolActivityRecital) return;
            int[] d = new int[n + 1];
            d[0] = s.HasCompletedTeenAfterschoolActivityRecital ? 1 : 0;
            for (int i = 0; i < n; i++) d[i + 1] = (int)done[i];
            w.WriteInt32(sMvjRecitals, d);
        }

        static void MvjSchoolIn(School s, IPropertyStreamReader r)
        {
            float grade; int[] v;
            if (!r.ReadFloat(sMvjGrade, out grade, 0f)) return;
            grade = Math.Max(-100f, Math.Min(100f, grade));
            sMvjGradeF.SetValue(s, grade);
            sMvjGradeStartF.SetValue(s, grade);  // EA compares the two at the end of a school day
            if (r.ReadInt32(sMvjRecitals, out v) && v != null && v.Length > 0)
            {
                s.HasCompletedTeenAfterschoolActivityRecital = v[0] == 1;
                s.CompletedAfterschoolActivityRecitals = new List<AfterschoolActivityType>();
                for (int i = 1; i < v.Length; i++) s.CompletedAfterschoolActivityRecitals.Add((AfterschoolActivityType)v[i]);
            }
            PatchCounters()[kMvjSchool + 1]++;
            // on a trip the classes stay with the school at home
            if (!Household.IsTravelImport && r.ReadInt32(sMvjClasses, out v) && v != null && v.Length > 0) new MvjJoin(s, v).Wait(1f);
        }

        // EA's way into a class needs the Sim in the world, and the Sim comes after the import. AlarmManager.Global is made anew at every load, so nothing
        // of this lives on in another save.
        class MvjJoin
        {
            readonly School mSchool; readonly int[] mClasses; int mTries;
            public MvjJoin(School s, int[] classes) { mSchool = s; mClasses = classes; }

            public void Wait(float minutes)
            {
                if (AlarmManager.Global == null) return;  // the library opened from the main menu
                AlarmManager.Global.AddAlarm(minutes, TimeUnit.Minutes, new AlarmTimerCallback(Run), "ts3fixes: after-school classes after a move", AlarmType.NeverPersisted, null);
            }

            public void Run()
            {
                try
                {
                    if (!ShortcutOn("moveschool")) return;
                    SimDescription d = mSchool.OwnerDescription;
                    if (d == null || d.CareerManager == null || d.CareerManager.School != mSchool) return;  // another school by now: the classes were of this one
                    Sim sim = d.CreatedSim;
                    if (sim == null) { if (++mTries < 24) Wait(60f); return; }  // a household without a home yet; a day is enough, then the player can sign up again
                    foreach (int c in mClasses) MvjJoinClass(sim, (AfterschoolActivityType)(c & 255), (c & 256) != 0, (c & 512) != 0);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { MvjError("moveschool", kMvjSchool, e); }
            }
        }

        static bool MvjJoinClass(Sim sim, AfterschoolActivityType type, bool audition, bool recital)
        {
            GreyedOutTooltipCallback why = null;
            // EA's own question at the school's desk: is there a school building, is the day free, no clash with a job, no birthday at hand
            if (!AfterschoolActivity.MeetsCommonAfterschoolActivityRequirements(sim, type, ref why) || !AfterschoolActivity.AddNewActivity(sim, type)) return false;
            foreach (AfterschoolActivity a in sim.School.AfterschoolActivities)
                if (a.CurrentActivityType == type)
                {
                    // otherwise the audition of last week, with its reward, is offered a second time
                    sMvjAuditionF.SetValue(a, audition);
                    sMvjRecitalF.SetValue(a, recital);
                }
            return true;
        }

        // ---- movehiredate

        public class MvjHouseHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(resKeyTable, objIdTable, writer);
                try { if (ShortcutOn("movehiredate")) writer.WriteInt64(sMvjClock, SimClock.CurrentTicks + sMvjTestAhead); }
                catch (ResetException) { throw; }
                catch (Exception e) { MvjError("movehiredate", kMvjDate, e); }
                return r;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                if (Household.IsTravelImport) return r;  // a trip runs on the clock of home, and only what EA merges comes back
                try
                {
                    Household h = (Household)(object)this;
                    long clock, now = SimClock.CurrentTicks;
                    bool known = reader.ReadInt64(sMvjClock, out clock, 0L);
                    if (!known || !sMvjDateOk || !ShortcutOn("movehiredate")) MvjNoEarnings(h);
                    if (!sMvjDateOk) return r;
                    MvjDates(h, known, known ? now - clock : 0L, now, now);
                    if (known) MvjStates(h, reader, now - clock, now);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { MvjError("movehiredate", kMvjDate, e); }
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }
        }

        static void MvjDates(Household h, bool known, long shift, long now, long instead)
        {
            if (h == null || known && shift == 0L) return;
            List<SimDescription> all = new List<SimDescription>(h.AllSimDescriptions);
            int n = 0;
            bool on = ShortcutOn("movehiredate");
            foreach (SimDescription d in all)
            {
                if (d == null) continue;
                CareerManager m = d.CareerManager;
                if (m != null)
                {
                    n += MvjJobDates(m.Occupation, true, on, known, shift, now, instead);
                    n += MvjJobDates(m.RetiredCareer, false, on, known, shift, now, instead);
                    if (m.QuitCareers != null) foreach (Occupation o in m.QuitCareers.Values) n += MvjJobDates(o, false, on, known, shift, now, instead);
                }
                AcademicDegreeManager g = m == null ? null : m.DegreeManager;
                if (g != null)
                {
                    int day = MvjDayNumber(g.LastTimeAtUniversity, known, shift, now);
                    if (day != g.LastTimeAtUniversity) { n++; if (on) g.LastTimeAtUniversity = day; }
                }
                if (d.SkillManager != null)
                {
                    Photography p = d.SkillManager.GetElement(SkillNames.Photography) as Photography;
                    if (p != null) { n += MvjPhotos(sMvjSubjectsF.GetValue(p) as IDictionary, on, known, shift, now, instead); n += MvjPhotos(sMvjSizesF.GetValue(p) as IDictionary, on, known, shift, now, instead); }
                    // the blogger's last day to write something before readers leave: the one date that may lie in the future
                    SocialNetworkingSkill b = d.SkillManager.GetElement(SkillNames.SocialNetworking) as SocialNetworkingSkill;
                    if (b != null && known) { long t = (long)sMvjPostF.GetValue(b); if (t != 0L) { n++; if (on) sMvjPostF.SetValue(b, Math.Max(1L, t + shift)); } }
                }
            }
            // At an import EA has just started every state anew (MvjStates); here only a date in the future is looked for.
            for (int i = 0; !known && i < all.Count; i++)
                for (int j = i + 1; j < all.Count; j++)
                {
                    Relationship q = all[i] == null || all[j] == null ? null : Relationship.Get(all[i], all[j], false);
                    if (q != null && q.LTR != null) n += MvjField(sMvjStateF, q.LTR, on, false, 0L, now, instead);
                }
            if (n > 0) PatchCounters()[on ? kMvjDate + 1 : kMvjDate] += n;
        }

        // How long two members have been what they are to each other. EA writes the date and reads it, but its reader then changes the state from "undefined"
        // to the one in the file, and that sets the date to now. So the date is set from the file, never shifted from what is there: movewedding (docs/12365)
        // sets the same date for a married couple, and in either order both end on the same day.
        const uint kMvjEaPairs = 2706303414u, kMvjEaPairCount = 308660384u, kMvjEaSimA = 3385230853u, kMvjEaSimB = 3205132738u, kMvjEaLtr = 931256501u, kMvjEaSince = 2228626419u, kMvjEaState = 413140402u;
        static void MvjStates(Household h, IPropertyStreamReader reader, long shift, long now)
        {
            IPropertyStreamReader pairs = reader.GetChild(kMvjEaPairs);
            uint count; int n = 0;
            if (pairs == null || !pairs.ReadUint32(kMvjEaPairCount, out count, 0u)) return;
            bool on = ShortcutOn("movehiredate");
            for (uint i = 0u; i < count; i++)
            {
                IPropertyStreamReader pair = pairs.GetChild(i), ltr = pair == null ? null : pair.GetChild(kMvjEaLtr);
                ulong a, b; long since; string state;
                if (ltr == null || !pair.ReadUint64(kMvjEaSimA, out a, 0uL) || !pair.ReadUint64(kMvjEaSimB, out b, 0uL) || !ltr.ReadInt64(kMvjEaSince, out since, 0L) || !ltr.ReadString(kMvjEaState, out state, "")) continue;
                SimDescription x = MvjMember(h, a), y = MvjMember(h, b);
                Relationship q = x == null || y == null || x == y ? null : Relationship.Get(x, y, false);
                if (q == null || q.LTR == null) continue;
                // another state than in the file did begin just now (EA works it out again from the clock)
                LTRData was = LTRData.Get(Relationship.GetLtrEnumValue(state)), is_ = LTRData.Get(q.LTR.CurrentLTR);
                if (was == null || is_ == null || was.Group != is_.Group) continue;
                long d = MvjDate(since, true, shift, now, now);
                if (d == 0L || d == q.LTR.WhenStateStarted.Ticks) continue;
                n++;
                if (on) sMvjStateF.SetValue(q.LTR, new DateAndTime(d));
            }
            if (n > 0) PatchCounters()[on ? kMvjDate + 1 : kMvjDate] += n;
        }

        // The Sim of this household for an id of the file. The map may still hold another copy of the family.
        static SimDescription MvjMember(Household h, ulong id)
        {
            SimDescription d;
            if (Household.sOldIdToNewSimDescriptionMap != null && Household.sOldIdToNewSimDescriptionMap.TryGetValue(id, out d) && d != null && h.AllSimDescriptions.Contains(d)) return d;
            foreach (SimDescription m in h.AllSimDescriptions) if (m != null && m.SimDescriptionId == id) return m;
            return null;
        }

        // The pension is earnings by days since the hire date. For a Sim who still works that date must be in the clock of the new town, or 200 days of
        // earnings are divided by one day, or by a negative number. Without it the earnings stay at 0, as EA has them. A retired Sim has both days, and the time between is right in any clock.
        static void MvjNoEarnings(Household h)
        {
            if (!sMvjPensionOk) return;
            foreach (SimDescription d in h.AllSimDescriptions)
            {
                ActiveCareer a = d == null || d.CareerManager == null ? null : d.CareerManager.Occupation as ActiveCareer;
                if (a != null) sMvjEarnedF.SetValue(a, 0);
                if (d == null || d.CareerManager == null || d.CareerManager.QuitCareers == null) continue;
                // a job EA ended at this import, because the town has no place for it, was a working one in the file
                foreach (Occupation o in d.CareerManager.QuitCareers.Values) if (o is ActiveCareer && o.mDateLeftOccupation.Ticks == SimClock.CurrentTicks) sMvjEarnedF.SetValue(o, 0);
            }
        }

        static int MvjField(FieldInfo f, object o, bool on, bool known, long shift, long now, long instead)
        {
            long t = ((DateAndTime)f.GetValue(o)).Ticks, d = MvjDate(t, known, shift, now, instead);
            if (d == t) return 0;
            if (on) f.SetValue(o, new DateAndTime(d));
            return 1;
        }

        static int MvjPhotos(IDictionary all, bool on, bool known, long shift, long now, long instead)
        {
            int n = 0;
            if (all == null) return 0;
            foreach (object rec in all.Values)
            {
                if (rec == null) continue;
                n += MvjField(sMvjPhotoF, rec, on, known, shift, now, instead);
                if (on && ((DateAndTime)sMvjPhotoF.GetValue(rec)).Ticks < 0L) sMvjPhotoF.SetValue(rec, new DateAndTime(1L));  // here EA always asks for the weekday
            }
            return n;
        }

        // working: this is the job the Sim has now. EA does not carry the dates of a job in a building: those are new at the import and stay.
        static int MvjJobDates(Occupation o, bool working, bool on, bool known, long shift, long now, long instead)
        {
            if (o == null || known && o is Career) return 0;
            long hired = o.mDateHired.Ticks, to = MvjDate(hired, known, shift, now, instead), left = o.mDateLeftOccupation.Ticks;
            int n = to == hired ? 0 : 1;
            if (n == 1 && on)
            {
                if (working && left < 0L) { to += left; left = 0L; }  // #1765 keeps the days of an earlier stay as a negative number; this is what it does itself when the Sim leaves
                else if (!working && !known && left > hired) { to = left > now ? now - (left - hired) : to; left = Math.Min(left, now); }  // both days are known, so the time between them is
                else if (!working && left != now) left = MvjDate(left, known, shift, now, now);  // left just now: EA ended the job at this import (no salon, no fire station), in the new clock already
                o.mDateHired = new DateAndTime(to == 0L ? 1L : to);
                o.mDateLeftOccupation = new DateAndTime(left);
            }
            return n + MvjField(sMvjLevelF, o, on, known, shift, now, instead);
        }

        // Families that moved before: how long ago they were hired is lost, but a date in the future is certainly wrong. It becomes the start of the town's
        // clock: nobody can have arrived earlier, so weekly pay starts at once and no pension comes out higher than it was.
        static void MvjWorldLoaded(object sender, EventArgs e)
        {
            // from an alarm: by then the clock of the save runs
            try { AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, new AlarmTimerCallback(MvjRepairAll), "ts3fixes: dates in the future", AlarmType.NeverPersisted, null); }
            catch (Exception x) { MvjError("movehiredate", kMvjDate, x); }
        }

        static void MvjRepairAll()
        {
            if (!sMvjDateOk || GameUtils.IsOnVacation() || GameUtils.IsUniversityWorld() || GameUtils.IsFutureWorld()) return;
            try { foreach (Household h in new List<Household>(Household.sHouseholdList)) MvjRepair(h); }
            catch (ResetException) { throw; }
            catch (Exception e) { MvjError("movehiredate", kMvjDate, e); }
        }

        public static void MvjRepair(Household h) { MvjDates(h, false, 0L, SimClock.CurrentTicks, 1L); }

        // ---- Ts3Fixes.Fixes.MoveJobCheck run: the hooks are in, every field was found, the rules answer right. result: one counter line per switch (also to ts3native.log).
        public static object MoveJobCheck(string what)
        {
            if (what == "result") return MvjLine("movepension", kMvjPension) + "\n" + MvjLine("movehiredate", kMvjDate) + "\n" + MvjLine("moveschool", kMvjSchool);
            if (what != "run") return "movejob <run|result>";
            int hooks = EpSwapCount(typeof(MvjJobHook)) + EpSwapCount(typeof(MvjCareerHook)) + EpSwapCount(typeof(MvjHouseHook));
            const long d = kMvjDay;
            bool rules = MvjDate(200 * d, true, -199 * d, 5 * d, 0L) == d && MvjDate(160 * d, true, -199 * d, d, 0L) == -39 * d && MvjDate(10 * d, true, 300 * d, 350 * d, 0L) == 310 * d
                && MvjDate(200 * d, false, 0L, 5 * d, 7L) == 7L && MvjDate(3 * d, false, 0L, 5 * d, 7L) == 3 * d && MvjDate(0L, true, -d, d, 0L) == 0L && MvjDate(199 * d + d / 2, true, -200 * d, d / 4, 0L) == d / 4 - d
                && MvjDayNumber(-1, true, -d, d) == -1 && MvjDayNumber(190, true, -199 * d, 201 * d - 199 * d) == 0 && MvjDayNumber(10, true, 300 * d, 350 * d) == 310;
            bool ok = hooks == 6 && sMvjPensionOk && sMvjDateOk && sMvjSchoolOk && rules;
            return "movejob check: hooks " + hooks + " of 6; fields pension " + sMvjPensionOk + ", dates " + sMvjDateOk + ", school " + sMvjSchoolOk + "; rules " + rules + "; verdict: " + (ok ? "OK" : "UNEXPECTED");
        }

        static string MvjLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}
