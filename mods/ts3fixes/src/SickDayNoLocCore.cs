namespace Ts3Fixes
{
    // Game-independent rules of sickdaynolochh (SickDayNoLoc.cs, docs/968). Self-check: tools/selftest/sickdaynoloc.
    // "No workplace" = Occupation.CareerLoc is null: every ActiveCareer (firefighter, ghost hunter, investigator, stylist,
    // architectural designer, daycare, lifeguard, the Showtime performers). Only Career and AcademicCareer override CareerLoc.
    public static class SickDayNoLocCore
    {
        // The phone call's OnCallFinished: true = EA's sick branch would dereference the null CareerLoc, the hook finishes it.
        // stopped: Cancelled or an exit reason (EA returns before doing anything).
        public static bool CallNeedsFix(bool on, bool hasOccupation, bool hasWorkplace, bool sickOrFake, bool stopped)
        {
            return on && hasOccupation && !hasWorkplace && sickOrFake && !stopped;
        }

        // The work-day end: true = a fake sick day of a no-workplace occupation is pending (ours: recorded by the call hook;
        // eaFlag: EA's own mIsFakeSickDay, left by a vanilla call that threw after setting it).
        public static bool EndNeedsFix(bool on, bool hasWorkplace, bool eaFlag, bool ours)
        {
            return on && !hasWorkplace && (eaFlag || ours);
        }

        // EA's condition for the caught roll (mIsFakeSickDay && !mHasReceivedFakeSickDayPunishment && createdSim != null).
        public static bool Rolls(bool punished, bool hasSim)
        {
            return !punished && hasSim;
        }

        // EA's caught chance (Occupation.RegularWorkDayEndAlarmHandler), value for value.
        public static float CaughtChance(float chanceBase, float traitMod, bool greaterTrait, bool lesserTrait, bool leftHome,
            float leftHomeMod, int timesCalledInSick, float perSickDay, float sickDayCap)
        {
            float num = chanceBase;
            if (greaterTrait) num += traitMod;
            if (lesserTrait) num -= traitMod;
            if (leftHome) num += leftHomeMod;
            num += Clamp((float)timesCalledInSick * perSickDay, 0f, sickDayCap);
            return Clamp(num, 0f, 1f);
        }

        static float Clamp(float v, float lo, float hi) { return v < lo ? lo : (v > hi ? hi : v); }
    }
}
