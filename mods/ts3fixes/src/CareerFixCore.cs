namespace Ts3Fixes
{
    // Game-independent rules of the career fixes (CareerFix.cs, docs/2035). Self-check: tools/selftest/careerfix.
    public static class CareerFixCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // ---- 1. careerclonefresh ----
        // A holder of a career container (the static career or a Sim's career) gets its own copy when someone else holds
        // the same object too and it is in scope. The static career always keeps its object; the count drops by one per
        // copy, so the last holder keeps the original.
        public static bool NeedsCopy(int holders, bool isStatic, bool inScope) { return holders > 1 && !isStatic && inScope; }

        // ---- 2. reportsalarmkeep ----
        // After EA's UpdateReportsAndReviewsAlarm / UpdateReportsAlarm: EA just removed a live alarm (a promotion or
        // demotion with the alarm in place) while the Sim can still interview, so EA's add has to run once more.
        public static bool ReAdd(bool validBefore, bool validAfter, bool canInterview) { return validBefore && !validAfter && canInterview; }

        // ---- 3. skillstipendload ----
        // EA's weekly stipend alarm is never saved; it is armed again for a current job with a stipend, outside a
        // vacation or future world.
        public static bool ArmStipend(bool skillBased, bool quit, bool vacation, bool futureWorld, float stipend)
        {
            return skillBased && !quit && !vacation && !futureWorld && stipend > 0f;
        }

        // After EA's SkillBasedCareer.LeaveJob a live stipend alarm is removed (EA leaves it: the old career keeps paying).
        public static bool DropStipendAlarm(bool on, bool hhOn, bool player, bool live) { return live && Applies(on, hhOn, player); }

        // ---- 4. xplossbuffs ----
        // The product of the Jobtastic and Basil multipliers XpBasedCareer.UpdateXp applies without a sign test.
        public static float BuffFactor(bool jobtastic, float jobtasticMult, bool basil, float basilMult)
        {
            float f = 1f;
            if (jobtastic) f *= jobtasticMult;
            if (basil) f *= basilMult;
            return f;
        }

        // The xp to hand to EA's UpdateXp so that a loss comes out unscaled by the buffs (EA's own rule for every other
        // modifier: xp >= 0 or kApplyXpBonusToXpLoss). A gain, zero, and a factor that cannot be undone are left alone.
        public static float LossInput(float xp, float factor, bool applyToLoss)
        {
            if (!(xp < 0f) || applyToLoss) return xp;
            if (!(factor > 0f) || float.IsInfinity(factor) || factor == 1f) return xp;
            return xp / factor;
        }

        // ---- 5. overmaxgoal ----
        // XpBasedCareer.GetCurrentLevelGoalXp with the initial overmax multiplier multiplied in, as its tunable says
        // ("multiplier applied to the final level XP requirement"); EA adds it.
        public static float OvermaxGoal(int goalXp, int overmaxLevel, float initial, float additional)
        {
            float num = goalXp;
            if (overmaxLevel >= 0)
            {
                num *= initial;
                for (int i = 1; i <= overmaxLevel; i++) num *= additional;
            }
            return num;
        }

        // The same goal from EA's result: EA returns (goalXp + initial) * additional^level in overmax, so the fix scales it
        // by goalXp * initial / (goalXp + initial). A negative result (EA's no-level-data -1) or a zero sum stays EA's.
        public static float OvermaxFixUp(float ea, int goalXp, float initial)
        {
            if (ea < 0f) return ea;
            float sum = goalXp;
            sum += initial;
            if (sum == 0f) return ea;
            return (float)((double)ea / sum * goalXp * initial);
        }

        // ---- 6. embezzleclamp ----
        // EA's amount in Political.EventTakeCampaignFunds.RunEvent: a share of the fund held between the two tunables.
        public static int EmbezzleAmount(int fund, float share, int min, int max)
        {
            int num = (int)((float)fund * share);
            if (num > max) num = max;
            else if (num < min) num = min;
            return num;
        }

        // The event does not run when EA would take more than the fund holds (a fund under kEmbezzleMin, or a share above 1).
        public static bool EmbezzleSkip(int fund, int amount) { return amount > fund; }
    }
}
// mutant: ["EA's result returned (added multiplier)", "return (float)((double)ea / sum * goalXp * initial);", "return ea;"]
// mutant: ["the initial multiplier left out of the scale", "return (float)((double)ea / sum * goalXp * initial);", "return (float)((double)ea / sum * goalXp);"]
// mutant: ["EA's -1 rescaled", "if (ea < 0f) return ea;", ""]
// mutant: ["the scale uses goalXp alone as EA's base", "sum += initial;", ""]
