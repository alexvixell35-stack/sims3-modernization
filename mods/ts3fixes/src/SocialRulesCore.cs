namespace Ts3Fixes
{
    // Game-independent rules of the social reply fixes (SocialRules.cs, docs/2023). Self-check: tools/selftest/socialrules.
    public static class SocialRulesCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // EA's SocialRuleLHS.Specificity() without the XML override and without the holiday bonus (the bonus is per
        // general commodity, so it is the same for every rule of one list). It ranks rules of equal priority: the rule
        // with more conditions goes first, the way EA's own formula orders rules that have no override.
        public static float Weight(bool general, bool speechAct, bool stcSign, bool stCommodity, bool stContext, bool mood,
            bool ltr, int ltrMin, int ltrMax, int actorTraits, int targetTraits, bool skill, int skillLevel,
            bool actorInc, bool actorRed, bool targetInc, bool targetRed, bool proc, bool partner, bool repetition,
            bool actorAge, bool targetAge, bool betrayed, bool wrongGender, int thirdParty)
        {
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
            if (priority[a] != priority[b]) return priority[a] > priority[b];
            if (weight[a] != weight[b]) return weight[a] > weight[b];
            return index[a] < index[b];
        }

        // socialdesiretarget. EA keeps one desired social commodity per actor and computes it for one target; it is
        // computed again only when it is Undefined. true = the stored value was computed for another Sim (or nobody
        // this session), so it is computed again for this target.
        public static bool DesireStale(bool known, ulong lastTarget, ulong target) { return !known || lastTarget != target; }
    }
}
