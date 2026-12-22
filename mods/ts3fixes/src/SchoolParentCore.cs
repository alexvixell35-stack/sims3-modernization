namespace Ts3Fixes
{
    // Game-independent rules of the school and parenting fixes (SchoolParent.cs, docs/2046). Self-check: tools/selftest/schoolparent.
    public static class SchoolParentCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // ---- 1. boardingtraitswap ----
        // EA's cap of BoardingSchoolInfo.AlarmCallbackSchoolUpdates: no list yet, or fewer swaps than the school allows.
        public static bool BoardingUnderCap(bool noList, int gained, int cap) { return noList || gained < cap; }

        // The trait taken off goes back when no school trait was left after the removal or EA's AddElement refused the one
        // picked (EA's own else branch).
        public static bool BoardingPutBack(int candidates, bool added) { return candidates <= 0 || !added; }

        // ---- 2. forgivedecay ----
        // EA's Punishment.GetTroublePoints arithmetic: the daily decay times the days since the stamp, never below 0.
        public static float TroubleLeft(float points, float dailyDecay, float days)
        {
            if (!(points > 0f)) return points;
            float lost = dailyDecay * days;
            return points - (lost < points ? lost : points);
        }

        // After ForgiveSim: points left and the decay stamp at 0 (ClearPunishment's reset) -> stamp it now.
        public static bool ForgiveStamp(float pointsLeft, long stampTicks) { return pointsLeft > 0f && stampTicks == 0L; }

        // ---- 3. recitalreoffer ----
        // AfterschoolActivity.CheckForSpecialEvent's two recital branches with the guard the teen path has (`offered` =
        // the activity's HasHadRecitalOffered). For a teen `teenFlag` is already true whenever `offered` is.
        public static bool RecitalAtMaxSkill(bool teenFlag, bool child, bool offered, int level, int maxLevel)
        {
            return !teenFlag && child && !offered && level >= maxLevel;
        }

        public static bool RecitalBeforeAgeUp(bool teenFlag, bool offered, bool agingOn, float daysLeft, float trigger)
        {
            return !teenFlag && !offered && agingOn && daysLeft <= trigger;
        }

        // ---- 4. playdatepair ----
        // EA's "not too disliked" test of PlayDateManager.OnDailyPlayDateCheckAlarm: no relationship, or liking at or
        // above the threshold. The fix runs it on the two children (EA: our child and the other parent).
        public static bool LikingOk(bool hasRelationship, float liking, float threshold)
        {
            return !hasRelationship || !(liking < threshold);
        }

        // The other child of the first branch: EA tests only `.Child` (an age flag a puppy, kitten or foal also has); the fix
        // also asks for a human, as the second branch gets from CurrentMembers (humans only).
        public static bool PlayDateChild(bool child, bool human) { return child && human; }

        // Is this Sim dead for a play date? EA: any death type. With the ghost fix on, a playable ghost (EA's own rule: a ghost in a
        // household that is not the service one, and selectable) is not.
        public static bool PlayDateDead(bool dead, bool ghostFix, bool ghost, bool family, bool neverSelectable) { return dead && !(ghostFix && ghost && family && !neverSelectable); }

        // ---- 5. schoolwarnreset ----
        // The failing notice re-arms once EA's own failing test (Performance <= GradeThresholdF) no longer holds.
        public static bool RearmFailing(bool warned, float performance, float thresholdF) { return warned && !(performance <= thresholdF); }

        // The honor-roll notice re-arms once EA's own test (days with an A >= DaysWithAForHonorRoll) no longer holds:
        // FinishWorking sets the streak to 0 on any day without an A.
        public static bool RearmHonor(bool shown, int daysWithA, int needed) { return shown && daysWithA < needed; }

        // ---- 6. dreammanagerfirst ----
        // GetSleepDreamManagerForSim returned null although the Sim had no manager before and has one now: EA just made it.
        public static bool DreamUseNew(bool eaNull, bool hadBefore, bool hasNow) { return eaNull && !hadBefore && hasNow; }
    }
}
