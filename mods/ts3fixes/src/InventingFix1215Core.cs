namespace Ts3Fixes
{
    // Game-independent rules of InventingFix1215.cs (docs/2061). Self-check: tools/selftest/invfix1215.
    public static class InventingFix1215Core
    {
        // sculptsimcost: what Sculpt Sim charges once its sculpture was added to the station. EA's own CreateSculpture charges a
        // non-metal material's Cost unless the Sim is a Prolific Sculptor; Sculpt Sim has no scrap list, so metal is never charged.
        public static int SculptCharge(bool prolific, bool metal, float cost, bool simSculpture, bool resultNonEmpty, bool exitReason)
        {
            if (!simSculpture || !resultNonEmpty || exitReason || prolific || metal) return 0;
            return (int)cost;
        }

        // timemachinepast: the outcome ExecutePastEvent returns. EA returns the rolled outcome whatever its handler said.
        public static int PastOutcome(int rolled, bool handled, int none) { return handled ? rolled : none; }

        // sculptscraporphan: a scrap EA took out of the inventory by force (RemoveByForce adds it to the scene) and nobody destroys.
        public static bool OrphanScrap(bool destroyed, bool stillInInventory) { return !destroyed && !stillInInventory; }
    }
}
