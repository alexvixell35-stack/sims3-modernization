namespace Ts3Fixes
{
    // Game-independent rule of fvgardenerlevel (FvGardenerLevel.cs, docs/2187). Self-check: tools/selftest/fvgardenerlevel.
    public static class FvGardenerLevelCore
    {
        // EA's clamp in FVShoppingRegister.SellConsignedItems: the gardener bonus index is min(career level, 9).
        public const int kClampLevel = 9;

        // The bonus array the sale reads with the switch on, or null to keep EA's. EA indexes the array with the unclamped
        // career level (1-10), so a level-10 gardener reads past EA's 10 entries. With exactly kClampLevel + 1 entries the
        // copy gets one more entry equal to entry kClampLevel: every level then reads what EA's clamped index gives.
        // Any other length (a tuning that already covers level 10, or too short for EA's clamp) is left to EA.
        // mutant: ["no pad","if (a == null || a.Length != kClampLevel + 1) return null;","return null;"]
        // mutant: ["pad with zero","p[kClampLevel + 1] = a[kClampLevel];","p[kClampLevel + 1] = 0f;"]
        public static float[] Padded(float[] a)
        {
            if (a == null || a.Length != kClampLevel + 1) return null;
            float[] p = new float[kClampLevel + 2];
            for (int i = 0; i < a.Length; i++) p[i] = a[i];
            p[kClampLevel + 1] = a[kClampLevel];
            return p;
        }

        // The entry EA's clamped index picks for a career level (what the fixed sale must read).
        public static int ClampedIndex(int level) { return level > kClampLevel ? kClampLevel : level; }
    }
}
