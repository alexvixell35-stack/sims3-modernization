using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2055, three EA University Life bugs, all default on, each with a ...hh twin on (EA bugs: household Sims too).
    // Rules in UniFix1215Core.cs; EA's code stays EA's, the hooks wrap it. Verified against the decompile.
    //  classsocializetime   AcademicCourse.SocializeTone keeps mLastTime on the one shared tone object (sClassToneList), so N
    //                       students on the tone each get about 1/N of the minutes in Update. The fix keeps the last time per
    //                       InteractionInstance (Begin sets it, End removes it) and puts it into mLastTime around EA's Update.
    //                       shortcut: a reset interaction that never reaches End leaves its entry; the map is cleared past 256.
    //  scholarshipprobation AcademicDegreeManager.RenewSholarship sets onProbation after one term under C and never clears it;
    //                       after EA's call a passing term (credits > 0, grade >= C) on a still-held scholarship clears it.
    //  academiccoworkers    Occupation.Coworkers stays null for a student with no classmate of the same degree;
    //                       AttendUniversityClassInRabbitHole.InRabbitHole loops it without a null check (Socialize / Cheat /
    //                       TextChat chatty TNS), so a hook gives an academic occupation an empty list first.
    // Numbers are statics read by UniFix1215Check.
    public static partial class Fixes
    {
        static readonly FieldInfo sU15Last = typeof(AcademicCourse.SocializeTone).GetField("mLastTime", kInstAll);
        static readonly FieldInfo sU15Aid = typeof(AcademicDegreeManager).GetField("mFinacialAidType", kInstAll);
        static readonly FieldInfo sU15Prob = typeof(AcademicDegreeManager).GetField("onProbation", kInstAll);
        static readonly Dictionary<object, DateAndTime> sU15Times = new Dictionary<object, DateAndTime>();
        static int sU15LogFrom = -1, sU15LogTo = -1;
        static int sU15Time, sU15Prob2, sU15Cow, sU15Errors;

        static bool U15On(string sw, string hh, SimDescription who) { return ShortcutOn(sw) && (ShortcutOn(hh) || !IsPlayerDesc(who)); }

        static void ApplyUniFix1215()
        {
            sU15LogFrom = AppliedLog().Count;
            Patch(typeof(AcademicCourse.SocializeTone), "Begin", new Type[] { typeof(InteractionInstance) }, typeof(U15ToneHook), "BeginHook", "BeginOrig");
            Patch(typeof(AcademicCourse.SocializeTone), "End", new Type[] { typeof(InteractionInstance), typeof(Tone) }, typeof(U15ToneHook), "EndHook", "EndOrig");
            Patch(typeof(AcademicCourse.SocializeTone), "Update", new Type[] { typeof(InteractionInstance) }, typeof(U15ToneHook), "UpdateHook", "UpdateOrig");
            Patch(typeof(AcademicDegreeManager), "RenewSholarship", new Type[] { typeof(SimDescription), typeof(int), typeof(float) }, typeof(U15AidHook), "RenewHook", "RenewOrig");
            Patch(typeof(AcademicCourse.AttendUniversityClassInRabbitHole), "InRabbitHole", null, typeof(U15ClassHook), "ClassHook", "ClassOrig");
            sU15LogTo = AppliedLog().Count;
        }

        public class U15ToneHook
        {
            public void BeginHook(InteractionInstance ii)
            {
                BeginOrig(ii);
                try
                {
                    if (ii != null && ii.InstanceActor != null && U15On("classsocializetime", "classsocializetimehh", ii.InstanceActor.SimDescription))
                    {
                        if (sU15Times.Count > 256) sU15Times.Clear();
                        sU15Times[ii] = SimClock.CurrentTime();
                    }
                }
                catch (Exception) { sU15Errors++; }
            }
            public void BeginOrig(InteractionInstance ii) { } // receives SocializeTone.Begin's original body

            public void EndHook(InteractionInstance ii, Tone newTone)
            {
                try { if (ii != null) sU15Times.Remove(ii); }
                catch (Exception) { sU15Errors++; }
                EndOrig(ii, newTone);
            }
            public void EndOrig(InteractionInstance ii, Tone newTone) { } // receives SocializeTone.End's original body

            public void UpdateHook(InteractionInstance ii)
            {
                AcademicCourse.SocializeTone self = (AcademicCourse.SocializeTone)(object)this;
                bool on = false;
                try
                {
                    on = ii != null && sU15Last != null && ii.InstanceActor != null && U15On("classsocializetime", "classsocializetimehh", ii.InstanceActor.SimDescription);
                    if (on)
                    {
                        DateAndTime shared = (DateAndTime)sU15Last.GetValue(self);
                        DateAndTime mine = UniFix1215Core.LastFor(sU15Times, ii, shared);
                        sU15Last.SetValue(self, (object)mine);  // EA's minutes = now - mLastTime: this instance's own
                        if (!mine.Equals(shared)) sU15Time++;
                    }
                }
                catch (Exception) { sU15Errors++; on = false; }
                UpdateOrig(ii);
                try { if (on) sU15Times[ii] = (DateAndTime)sU15Last.GetValue(self); }  // EA set it to now
                catch (Exception) { sU15Errors++; }
            }
            public void UpdateOrig(InteractionInstance ii) { } // receives SocializeTone.Update's original body
        }

        public class U15AidHook
        {
            public void RenewHook(SimDescription simdesc, int creditsEarned, float gradePercentage)
            {
                RenewOrig(simdesc, creditsEarned, gradePercentage);
                try
                {
                    if (sU15Aid == null || sU15Prob == null || !U15On("scholarshipprobation", "scholarshipprobationhh", simdesc)) return;
                    AcademicDegreeManager self = (AcademicDegreeManager)(object)this;
                    if (!(bool)sU15Prob.GetValue(self)) return;
                    string aid = sU15Aid.GetValue(self).ToString();  // FinancialAidtype is a plain public enum
                    bool scholarship = aid == "PartialScholarship" || aid == "FullScholarship" || aid == "HonorsScholarship";
                    if (!UniFix1215Core.ClearProbation(scholarship, creditsEarned, gradePercentage, AcademicsUtility.kGradeCPercent)) return;
                    sU15Prob.SetValue(self, false);
                    sU15Prob2++;
                }
                catch (Exception) { sU15Errors++; }
            }
            public void RenewOrig(SimDescription simdesc, int creditsEarned, float gradePercentage) { } // receives AcademicDegreeManager.RenewSholarship's original body
        }

        public class U15ClassHook
        {
            public bool ClassHook()
            {
                try
                {
                    Sim actor = ((AcademicCourse.AttendUniversityClassInRabbitHole)(object)this).Actor;
                    AcademicCareer occ = actor == null || actor.CareerManager == null ? null : actor.CareerManager.Occupation as AcademicCareer;
                    if (occ != null && occ.Coworkers == null && U15On("academiccoworkers", "academiccoworkershh", actor.SimDescription))
                    {
                        occ.Coworkers = new List<SimDescription>();  // EA loops it without a null check after class
                        sU15Cow++;
                    }
                }
                catch (Exception) { sU15Errors++; }
                return ClassOrig();
            }
            public bool ClassOrig() { return false; } // receives AttendUniversityClassInRabbitHole.InRabbitHole's original body
        }

        static string U15Missed()
        {
            if (sU15LogFrom < 0 || sU15LogTo < sU15LogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sU15LogFrom; i < sU15LogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        // 'status': swaps in place (5 on a full install), refused ones, how often each fix changed EA's result this session
        public static string UniFix1215Check(string op)
        {
            if (op != "status") return "unifix1215 <status>";
            return "unifix1215: status hooks=" + (EpSwapCount(typeof(U15ToneHook)) + EpSwapCount(typeof(U15AidHook)) + EpSwapCount(typeof(U15ClassHook))) + "/5 missed=" + U15Missed()
                + " sociallasttime=" + sU15Time + " probation=" + sU15Prob2 + " coworkers=" + sU15Cow + " errors=" + sU15Errors + " tracked=" + sU15Times.Count
                + " not-found=" + (sU15Last == null || sU15Aid == null || sU15Prob == null ? "field" : "none")
                + " switches=" + (ShortcutOn("classsocializetime") ? "1" : "0") + (ShortcutOn("scholarshipprobation") ? "1" : "0") + (ShortcutOn("academiccoworkers") ? "1" : "0");
        }
    }
}
