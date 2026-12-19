namespace Ts3Fixes
{
    // Game-independent rules of studentleave / studentleavehh (StudentLeave.cs, docs/2143). Self-check: tools/selftest/studentleave.
    public static class StudentLeaveCore
    {
        // on: studentleave (NPC students), hhOn: studentleavehh (household and selected Sims, and any Sim of unknown scope).
        // mutant: ["off acts","if (!on && !hhOn) return false;","if (false) return false;"]
        // mutant: ["hh ignored","return household ? hhOn : on;","return on || hhOn;"]
        public static bool Active(bool on, bool hhOn, bool household)
        {
            if (!on && !hhOn) return false;
            return household ? hhOn : on;
        }

        // One entry of AcademicCareer.sAcademicSims as EA's RemoveStudent loop sees it: an AcademicCareer with a degree of the
        // leaving Sim's degree gets Coworkers.Remove(owner), so a null list there throws. True: give it an empty list first.
        // mutant: ["degree ignored","isAcademic && sameDegree && listNull","isAcademic && listNull"]
        public static bool NeedsList(bool isAcademic, bool sameDegree, bool listNull)
        {
            return isAcademic && sameDegree && listNull;
        }
    }
}
