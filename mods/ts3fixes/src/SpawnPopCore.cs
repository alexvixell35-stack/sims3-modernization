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
            // mutant: ["npcanimalbigpark: a residential lot weighted", "if (residential || index != 0 ||", "if (index != 0 ||"]
            // mutant: ["npcanimalbigpark: another preferred type weighted twice", "index != 0 || weights == null", "index < 0 || weights == null"]
            // mutant: ["npcanimalbigpark: an empty weight list read", "weights == null || weights.Length == 0 || !(ea > 0f)", "weights == null || !(ea > 0f)"]
            // mutant: ["npcanimalbigpark: first weight left out (EA)", "return ea * weights[0];", "return ea;"]
            if (residential || index != 0 || weights == null || weights.Length == 0 || !(ea > 0f)) return ea;
            return ea * weights[0];
        }

        // ---- 2. occultpopdenom ----
        // EA's share is (float)n / (float)eaDen: n counted by Demographics.Collect (no special household, no non-playable
        // ghost), eaDen = every human of every household but the previous travellers. n read back from EA's share.
        public static long Numerator(float ea, int eaDen)
        {
            if (eaDen <= 0 || float.IsNaN(ea) || float.IsInfinity(ea)) return 0;
            // mutant: ["occultpopdenom: n read back truncated", "return (long)Math.Round((double)ea * eaDen);", "return (long)Math.Floor((double)ea * eaDen);"]
            return (long)Math.Round((double)ea * eaDen);
        }

        // The same n divided by the humans Collect's filter counts (fixDen). EA's 0 for no human stays.
        public static float OccultShare(float ea, int eaDen, int fixDen)
        {
            // mutant: ["occultpopdenom: a NaN share rewritten", "if (eaDen <= 0 || float.IsNaN(ea) || float.IsInfinity(ea)) return ea;", "if (eaDen <= 0 || float.IsInfinity(ea)) return ea;"]
            // mutant: ["occultpopdenom: no counted human divides by 0", "if (fixDen <= 0) return 0f;", "if (fixDen < 0) return 0f;"]
            // mutant: ["occultpopdenom: EA's denominator kept", "return (float)Numerator(ea, eaDen) / (float)fixDen;", "return (float)Numerator(ea, eaDen) / (float)eaDen;"]
            if (eaDen <= 0 || float.IsNaN(ea) || float.IsInfinity(ea)) return ea;
            if (fixDen <= 0) return 0f;
            return (float)Numerator(ea, eaDen) / (float)fixDen;
        }

        // ---- 3. mausoleumghostguard ----
        // Mausoleum.OnFieldtripUpdate spawns the ghost of a random urn on its lot with no MyGhost == null test. True: this
        // GhostSpawn call is that pick and the urn's ghost is out, so a free urn of the lot spawns instead.
        public static bool RedirectBusy(bool inTrip, bool burialGround, bool ghostOut, bool sameLot)
        {
            // mutant: ["mausoleumghostguard: redirected outside the field trip", "return inTrip && !burialGround && ghostOut && sameLot;", "return !burialGround && ghostOut && sameLot;"]
            // mutant: ["mausoleumghostguard: a burial ground spawn redirected", "return inTrip && !burialGround && ghostOut && sameLot;", "return inTrip && ghostOut && sameLot;"]
            // mutant: ["mausoleumghostguard: a ghost in its urn redirected", "return inTrip && !burialGround && ghostOut && sameLot;", "return inTrip && !burialGround && sameLot;"]
            // mutant: ["mausoleumghostguard: an urn on another lot redirected", "return inTrip && !burialGround && ghostOut && sameLot;", "return inTrip && !burialGround && ghostOut;"]
            return inTrip && !burialGround && ghostOut && sameLot;
        }
    }
}
