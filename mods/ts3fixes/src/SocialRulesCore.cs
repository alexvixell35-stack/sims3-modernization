namespace Ts3Fixes
{
    // Game-independent rules of the social reply fixes (SocialRules.cs, docs/2023). Self-check: tools/selftest/socialrules.
    public static class SocialRulesCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        // mutant: ["socialrules: base switch takes household Sims", "return on && (hhOn || !player);", "return on;"]
        // mutant: ["socialrules: hh switch alone acts", "return on && (hhOn || !player);", "return (on || hhOn) && (hhOn || !player);"]
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // EA's SocialRuleLHS.Specificity() without the XML override and without the holiday bonus (the bonus is per
        // general commodity, so it is the same for every rule of one list). It ranks rules of equal priority: the rule
        // with more conditions goes first, the way EA's own formula orders rules that have no override.
        public static float Weight(bool general, bool speechAct, bool stcSign, bool stCommodity, bool stContext, bool mood,
            bool ltr, int ltrMin, int ltrMax, int actorTraits, int targetTraits, bool skill, int skillLevel,
            bool actorInc, bool actorRed, bool targetInc, bool targetRed, bool proc, bool partner, bool repetition,
            bool actorAge, bool targetAge, bool betrayed, bool wrongGender, int thirdParty)
        {
            // mutant: ["socialrules: a general rule weighs as a specific one", "float n = general ? 0.9f : 1f;", "float n = 1f;"]
            // mutant: ["socialrules: mood weighs 1", "if (mood) n += 10f;", "if (mood) n += 1f;"]
            // mutant: ["socialrules: a liking floor alone not weighed", "if (ltrMin != -100 || ltrMax != 100)", "if (ltrMax != 100)"]
            // mutant: ["socialrules: liking range share on 100", "(float)(ltrMax - ltrMin) / 200f", "(float)(ltrMax - ltrMin) / 100f"]
            // mutant: ["socialrules: a target trait weighs as an actor trait", "if (targetTraits > 0) n += 8f * targetTraits;", "if (targetTraits > 0) n += 4f * targetTraits;"]
            // mutant: ["socialrules: skill level not weighed", "if (skill) n += 4.5f + skillLevel * 0.1f;", "if (skill) n += 4.5f;"]
            // mutant: ["socialrules: proc test weighs 5", "if (proc) n += 25f;", "if (proc) n += 5f;"]
            // mutant: ["socialrules: every third-party kind weighs 50", "if (thirdParty == 1) n += 50f;", "if (thirdParty > 0) n += 50f;"]
            float n = general ? 0.9f : 1f;
            if (speechAct) n += 0.5f;
            if (stcSign) n += 0.5f;
            if (stCommodity) n += 1f;
            if (stContext) n += 2f;
            if (mood) n += 10f;
            if (ltr) n += 3f;
            if (ltrMin != -100 || ltrMax != 100) n += 3f + (1f - (float)(ltrMax - ltrMin) / 200f);
            if (actorTraits > 0) n += 4f * actorTraits;
            if (targetTraits > 0) n += 8f * targetTraits;
            if (skill) n += 4.5f + skillLevel * 0.1f;
            if (actorInc) n += 5f;
            if (actorRed) n += 5f;
            if (targetInc) n += 4f;
            if (targetRed) n += 4f;
            if (proc) n += 25f;
            if (partner) n += 8f;
            if (repetition) n += 10f;
            if (actorAge) n += 20f;
            if (targetAge) n += 20f;
            if (betrayed) n += 20f;
            if (wrongGender) n += 30f;
            if (thirdParty == 1) n += 50f;
            return n;
        }

        // The picker's order for one rule list: priority (EA's SpecificityOverride) descending as EA sorts it; rules of
        // equal priority by Weight descending, then by data index ascending, then by their place in the list. EA's
        // comparer answers 0 for equal priorities and Array.qsort is not stable, so EA's order inside a tie is an
        // accident of the sort. Returns the positions of the input in the new order; null = the input is already in it.
        public static int[] Order(float[] priority, float[] weight, int[] index)
        {
            int n = priority == null ? 0 : priority.Length;
            // mutant: ["socialrules: arrays of different length sorted", "|| weight.Length != n || index.Length != n) return null;", "|| index.Length != n) return null;"]
            // mutant: ["socialrules: sorted backwards", "while (j > 0 && Before(i, p[j - 1], priority, weight, index))", "while (j > 0 && Before(p[j - 1], i, priority, weight, index))"]
            // mutant: ["socialrules: an order with nothing moved handed back", "if (j != i) moved = true;", "if (false) moved = true;"]
            // mutant: ["socialrules: a list in order rewritten", "return moved ? p : null;", "return p;"]
            if (n < 2 || weight == null || index == null || weight.Length != n || index.Length != n) return null;
            int[] p = new int[n];
            bool moved = false;
            for (int i = 0; i < n; i++)
            {
                int j = i;
                while (j > 0 && Before(i, p[j - 1], priority, weight, index)) { p[j] = p[j - 1]; j--; }
                p[j] = i;
                if (j != i) moved = true;
            }
            return moved ? p : null;
        }

        // a NaN never goes before anything: it keeps its place
        static bool Before(int a, int b, float[] priority, float[] weight, int[] index)
        {
            // mutant: ["socialrules: priority crossed", "if (priority[a] != priority[b]) return priority[a] > priority[b];", "if (false) return priority[a] > priority[b];"]
            // mutant: ["socialrules: lower priority first", "if (priority[a] != priority[b]) return priority[a] > priority[b];", "if (priority[a] != priority[b]) return priority[a] < priority[b];"]
            // mutant: ["socialrules: catch-all first in a tie", "if (weight[a] != weight[b]) return weight[a] > weight[b];", "if (weight[a] != weight[b]) return weight[a] < weight[b];"]
            // mutant: ["socialrules: higher data index first", "return index[a] < index[b];", "return index[a] > index[b];"]
            // mutant: ["socialrules: a full tie moved", "return index[a] < index[b];", "return index[a] <= index[b];"]
            if (priority[a] != priority[b]) return priority[a] > priority[b];
            if (weight[a] != weight[b]) return weight[a] > weight[b];
            return index[a] < index[b];
        }

        // socialdesiretarget. EA keeps one desired social commodity per actor and computes it for one target; it is
        // computed again only when it is Undefined. true = the stored value was computed for another Sim (or nobody
        // this session), so it is computed again for this target.
        // mutant: ["socialdesiretarget: another target's value kept (EA)", "return !known || lastTarget != target;", "return !known;"]
        public static bool DesireStale(bool known, ulong lastTarget, ulong target) { return !known || lastTarget != target; }
    }
}
