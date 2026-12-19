using System.Collections.Generic;

namespace Ts3Fixes
{
    // Pure part of relglowstale (RelGlowStale.cs, docs/2134). No game types: the selftest (tools/selftest/relglowstale)
    // compiles it alone.
    public static class RelGlowStaleCore
    {
        // After the game's RelationshipsPanel.Repopulate has drawn the "relationship changed" glow for every id in the panel's
        // changed list, the list is spent: the game's other path (OnTick without a rebuild) clears it right after it shows
        // the glows. Returns how many ids were dropped (0 when the switch is off or the list is already empty).
        public static int AfterRepopulate(bool on, List<ulong> changed)
        {
            if (!on || changed == null || changed.Count == 0) return 0;
            int n = changed.Count;
            changed.Clear();
            return n;
        }
    }
}
