using System;

namespace Ts3Fixes
{
    // Game-independent rules of the spawn and population fixes (SpawnPop.cs, docs/2043). Self-check: tools/selftest/spawnpop.
    public static class SpawnPopCore
    {
        // ---- 1. npcanimalbigpark ----
        // NPCAnimal.ScoreLot weights a commercial lot by PreferredCommercialLotWeights[i] only when i > 0, so the first
        // preferred type keeps weight 1. The fixed score is EA's score times the first weight; a residential lot, another
        // type, a zero score (shooed, gnome) or a missing weight stays EA's.
        public static float BigParkScore(bool residential, int index, float[] weights, float ea)
        {
            if (residential || index != 0 || weights == null || weights.Length == 0 || !(ea > 0f)) return ea;
            return ea * weights[0];
        }

        // ---- 2. occultpopdenom ----
        // EA's share is (float)n / (float)eaDen: n counted by Demographics.Collect (no special household, no non-playable
        // ghost), eaDen = every human of every household but the previous travellers. n read back from EA's share.
        public static long Numerator(float ea, int eaDen)
        {
            if (eaDen <= 0 || float.IsNaN(ea) || float.IsInfinity(ea)) return 0;
            return (long)Math.Round((double)ea * eaDen);
        }

        // The same n divided by the humans Collect's filter counts (fixDen). EA's 0 for no human stays.
        public static float OccultShare(float ea, int eaDen, int fixDen)
        {
            if (eaDen <= 0 || float.IsNaN(ea) || float.IsInfinity(ea)) return ea;
            if (fixDen <= 0) return 0f;
            return (float)Numerator(ea, eaDen) / (float)fixDen;
        }

        // ---- 3. mausoleumghostguard ----
        // Mausoleum.OnFieldtripUpdate spawns the ghost of a random urn on its lot with no MyGhost == null test. True: this
        // GhostSpawn call is that pick and the urn's ghost is out, so a free urn of the lot spawns instead.
        public static bool RedirectBusy(bool inTrip, bool burialGround, bool ghostOut, bool sameLot)
        {
            return inTrip && !burialGround && ghostOut && sameLot;
        }
    }
}
