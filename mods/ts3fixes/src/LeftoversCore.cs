// mutant: ["household Sim changed without the hh switch","return on && (hhOn || !player)","return on"]
// mutant: ["hh switch alone acts","return on && (hhOn","return (on || hhOn) && (hhOn"]
// mutant: ["non-household Sim needs the hh switch","(hhOn || !player)","(hhOn)"]
// mutant: ["Partner arm skipped","return !partnerArm && hasList","return hasList"]
// mutant: ["null list arm skipped","hasList && positives <= 0","positives <= 0"]
// mutant: ["one positive entry skipped","positives <= 0","positives <= 1"]
namespace Ts3Fixes
{
    // Game-independent rules of the leftover EA fixes (Leftovers.cs, docs/2033). Self-check: tools/selftest/leftovers.
    public static class LeftoversCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // ---- traitlearnempty ----
        // Relationship.ConsiderLearningAboutTargetSim enters its target-trait arm whenever the rule's list is not null, and
        // that arm can teach only a positive entry. The XML rule loader gives every rule with a Trait element a list, empty
        // when `y` is missing, so such a rule (and one with only negated entries) takes the arm, learns nothing and skips
        // the effectiveness and random-trait arms. The arm is skipped when it cannot teach (the Partner arm comes first).
        public static bool SkipTargetArm(bool partnerArm, bool hasList, int positives)
        {
            return !partnerArm && hasList && positives <= 0;
        }
    }
}
