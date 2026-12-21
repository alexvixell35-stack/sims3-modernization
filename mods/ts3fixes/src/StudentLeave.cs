using System;
using System.Collections.Generic;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.CAS;

namespace Ts3Fixes
{
    // studentleave / studentleavehh (tunings kStudentLeave / kStudentLeaveHh, default off; docs/2143). EA bug fix
    // [verified, decompiled + ilspycmd]: AcademicCareer.RemoveStudent (called only from AcademicCareer.LeaveJobNow) walks
    // AcademicCareer.sAcademicSims, the leaving student included, and calls Coworkers.Remove(owner) on every AcademicCareer of
    // the same degree with no null check. AcademicCareer derives from ActiveCareer, whose Clone is a plain MemberwiseClone,
    // so Coworkers starts null (only Career.Clone makes a list); EA's SetUpStudent makes one only when another student of the
    // same degree is already listed. A student alone in a major therefore throws NullReferenceException in their own
    // LeaveJobNow: the career is never left (base LeaveJobNow skipped: occupation still assigned, jobs, alarms and listeners
    // kept) and the Sim stays in sAcademicSims. Term end (Household.OneDayPassedUniversityUpdates) calls OnTermCompleted ->
    // LeaveJob for every student inside one try/catch, so the throw also skips every later student of every household (no
    // degree credit, no LeaveJob) and the one-hour notice and return-home alarms (the trip ends a day late through the
    // next day's fallback). Drop out (AcademicDegreeManager.DropOut) ends the same way with IsDroppingOut left set.
    // Fix: before EA's RemoveStudent, an AcademicCareer that EA's loop will touch and whose Coworkers is null gets an empty
    // list (what SetUpStudent makes when it has a classmate). Then EA's own code runs unchanged. The leaving student's scope
    // picks the switch: studentleave for NPC students, studentleavehh for household / selected Sims (and unknown scope).
    // Counters [10750] lists given, [10751] leaves that needed one, [10752] errors (EA's RemoveStudent ran as is), [16153]
    // would-fix: leaves that would have needed one with the Sim's switch off (read-only scan).
    public static partial class Fixes
    {
        static void ApplyStudentLeave()
        {
            Patch(typeof(AcademicCareer), "RemoveStudent", typeof(SlvHook), "LeaveHook", "LeaveOrig");
        }

        static bool SlvHousehold(SimDescription d)
        {
            if (d == null || d.Household == null || Household.ActiveHousehold == null || d.Household == Household.ActiveHousehold) return true;
            return d.CreatedSim != null && IsPlayerSim(d.CreatedSim);
        }

        static void SlvFill(AcademicCareer career)
        {
            try
            {
                if (career == null || career.DegreeInformation == null || AcademicCareer.sAcademicSims == null) return;
                // off for this Sim's scope: the same read-only scan counts would-fix [16153] and EA's code runs as is
                bool act = StudentLeaveCore.Active(ShortcutOn("studentleave"), ShortcutOn("studentleavehh"), SlvHousehold(career.OwnerDescription));
                uint guid = career.DegreeInformation.DegreeGuid;
                int given = 0;
                bool would = false;
                foreach (ulong id in new List<ulong>(AcademicCareer.sAcademicSims))
                {
                    SimDescription d = SimDescription.Find(id);
                    AcademicCareer c = d != null ? d.Occupation as AcademicCareer : null;
                    bool same = c != null && c.DegreeInformation != null && c.DegreeInformation.DegreeGuid == guid;
                    if (!StudentLeaveCore.NeedsList(c != null, same, c != null && c.Coworkers == null)) continue;
                    if (!act) { would = true; continue; }
                    c.Coworkers = new List<SimDescription>();
                    given++;
                }
                if (!act) { if (would) PatchCounters()[16153]++; return; }
                if (given == 0) return;
                PatchCounters()[10750] += given;
                PatchCounters()[10751]++;
            }
            catch (Exception) { PatchCounters()[10752]++; }
        }

        // Agent check (repro studentleave-check): hook in place, switches and counters. The live case is a student alone in a
        // major at term end (or a drop out): off, the Sim keeps the AcademicCareer; on, lists +1 and the career is left.
        public static string StudentLeaveCheck(string what)
        {
            int[] c = PatchCounters();
            return "studentleave " + what + ": hooks=" + EpSwapCount(typeof(SlvHook)) + "/1 switch=" + (ShortcutOn("studentleave") ? 1 : 0) + " hh=" + (ShortcutOn("studentleavehh") ? 1 : 0)
                + " lists=" + c[10750] + " leaves=" + c[10751] + " would=" + c[16153] + " errors=" + c[10752];
        }

        // Swapped onto AcademicCareer.RemoveStudent (over courselistener's ClHook): `this` is EA's career.
        public class SlvHook
        {
            public void LeaveHook() { SlvFill((AcademicCareer)(object)this); LeaveOrig(); }
            public void LeaveOrig() { } // receives AcademicCareer.RemoveStudent (as swapped by courselistener, then EA's body)
        }
    }
}
