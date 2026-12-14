using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rules of the skill and situation fixes (SkillFix.cs, docs/2039). Self-check: tools/selftest/skillfix.
    public static class SkillFixCore
    {
        public const float kEps = 0.0001f;

        public static bool Near(float a, float b) { return a - b < kEps && b - a < kEps; }

        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // ---- 1. activityboostsave ----
        // A gain EA makes while one of the boost activities runs on the task that makes it, to one of that activity's
        // skills (or to the body-shape multiplier for the two trainers), is a live activity boost.
        public static bool IsSiteAdd(float amount, bool siteRunning, bool siteKey) { return amount > 0f && siteRunning && siteKey; }

        // A loss of x takes back recorded boosts of the same Sim and skill: one record equal to x first, else records in
        // order whose sum is exactly x (EA's guitar gnome adds once per gnome and takes one back; guitargnomeboost takes the
        // rest in one call). Any other loss (a buff, a trait) takes nothing. Returns how many records were taken.
        public static int Consume(List<float> live, float x)
        {
            if (live == null || !(x > 0f)) return 0;
            for (int i = 0; i < live.Count; i++)
                if (Near(live[i], x)) { live.RemoveAt(i); return 1; }
            float left = x;
            int n = 0;
            for (int i = 0; i < live.Count && left > kEps; i++)
                if (live[i] <= left + kEps) { left -= live[i]; n++; }
            if (n == 0 || left > kEps) return 0;
            left = x;
            int taken = 0;
            for (int i = 0; i < live.Count && left > kEps; )
            {
                if (live[i] <= left + kEps) { left -= live[i]; live.RemoveAt(i); taken++; }
                else i++;
            }
            return taken;
        }

        public static float Sum(List<float> live)
        {
            float s = 0f;
            if (live != null) foreach (float a in live) s += a;
            return s;
        }

        // EA's UpdateShapeDeltaMultiplier clamps at 0: a strip that would go under 0 could not be put back exactly.
        public static bool ShapeStripOk(float current, float total) { return total > 0f && current - total >= 0f; }

        // ---- 2. logiclevelinit ----
        // SkillManager.AddElement calls SkillLeveledUp once, at the level InitSkill gave; a skill that starts above 1 never
        // runs its level-1 steps. The skill's InitSkill marks it with its level; its next SkillLeveledUp at that same level
        // runs them once. AddAutomaticSkill and AddRobotOverrideSkill call InitSkill without that SkillLeveledUp: a later
        // real level-up is one level higher and does nothing.
        public static bool RunLevelOne(bool marked, int markLevel, int level) { return marked && level > 1 && level == markLevel; }

        // EA's level-1 trait lines (Genius, Perceptive, Absent-Minded) add the trait share to the Logic modifier. The trait
        // path (AddTrait, or the load rebuild of a missing table) adds the same share for every linked skill, learned or
        // not; for a boosted child it came first (the age-up trait pick). The lines run only while the modifier holds no
        // share yet, so the share counts once with or without a fix of the trait-path double count.
        public static bool TraitLines(float logicModifier) { return Near(logicModifier, 0f); }

        // ---- 3. scoutgardenboost ----
        // Gardening.InitSkill sets the level from Child Gardening, then sets it again from Scouting: a lower Scouting level
        // overwrites a higher Child Gardening one. The fix keeps the higher level (at most the skill's max).
        public static int GardenLevel(int eaLevel, int childGardening, int max)
        {
            if (childGardening <= eaLevel) return eaLevel;
            int want = childGardening < max ? childGardening : max;
            return want > eaLevel ? want : eaLevel;
        }

        // ---- 5. recipeteach ----
        // GetAvailableRecipesForSimToLearn lists the learnable recipes the learner lacks at its level; the teacher only
        // needs the Cooking skill. The fix keeps the recipes the teacher knows. Returns how many were dropped.
        public static int KeepKnown(List<string> list, ICollection<string> known)
        {
            if (list == null || known == null) return 0;
            int n = 0;
            for (int i = list.Count - 1; i >= 0; i--)
                if (!known.Contains(list[i])) { list.RemoveAt(i); n++; }
            return n;
        }

        // ---- 7. partyguestdup ----
        // In ChooseHostAndGuests' top-up loop, a candidate host that has a relationship with the host and passes EA's test
        // is already in the list (GetCandidateNpcGuests takes every such Sim through the same test); EA adds and counts it
        // again.
        public static bool GuestDup(bool inTopUp, bool eaPass, bool hasRelationship) { return inTopUp && eaPass && hasRelationship; }

        // ---- 8. rockbandtravel ----
        // Skill.MergeTravelData copies level, points and rate; RockBand has no override, so the gig table the trip copy
        // carried (EA exports and imports it with the skill) is dropped.
        public static bool TakeGigStats(bool homeBand, bool tripBand, bool tripHasStats) { return homeBand && tripBand && tripHasStats; }
    }
}
