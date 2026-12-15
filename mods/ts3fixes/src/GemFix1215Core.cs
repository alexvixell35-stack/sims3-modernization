namespace Ts3Fixes
{
    // Game-independent rules of GemFix1215.cs (docs/2070). Self-check: tools/selftest/gemfix1215.
    public static class GemFix1215Core
    {
        // gemcutgatherer: EA's Gem.CutGem(data, actor) with a Gatherer actor stores (int)(Cost * (multiplier + modifier)), Cost being
        // the uncut cost. The cutter paths pass null instead, so the modifier is dropped.
        public static int CutCost(int uncutCost, float multiplier, float modifier)
        {
            return (int)((float)uncutCost * (multiplier + modifier));
        }

        // Does the post-hook correct EA's result? Only when EA got no actor, a Sim is registered for this cut and has the trait,
        // and the tuned modifier is not 0 (then EA's own number is already right).
        public static bool Corrects(bool eaHadActor, bool registeredHasTrait, float modifier)
        {
            return !eaHadActor && registeredHasTrait && modifier != 0f;
        }
    }
}
