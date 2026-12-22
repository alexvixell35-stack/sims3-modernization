namespace Ts3Fixes
{
    // Game-independent rules of sprinklerbasement (SprinklerBasement.cs, docs/745), kept apart for the offline self-test.
    public static class SprinklerBasementCore
    {
        public const int kEa = 0;     // EA's own walk covers this tile (level 0 and up): nothing to add
        public const int kWould = 1;  // a basement tile EA skips, switch off: counted only
        public const int kRun = 2;    // a basement tile EA skips, switch on: walk its levels here

        // EA's Sprinkler.PlacePuddleIfSprayable walks from the sprayed tile's level down to level 0
        // (`for (sbyte b = loc.mLevel; b >= 0; b--)`, IL: ldloc.0; ldc.i4.0; bge), so a tile below ground is never visited.
        public static int Decide(bool on, int level)
        {
            if (level >= 0) return kEa;
            return on ? kRun : kWould;
        }

        // Lowest level of the walk: EA's 0 for a tile on or above ground, the tile's own level below it (min(0, level)).
        public static int Lowest(int level)
        {
            return level < 0 ? level : 0;
        }

        // Levels this fix walks for a tile at `level`: the ones EA's loop skips, top first; none from level 0 up.
        public static int[] Levels(int level)
        {
            if (level >= 0) return new int[0];
            int low = Lowest(level);
            int[] r = new int[level - low + 1];
            for (int i = 0; i < r.Length; i++) r[i] = level - i;
            return r;
        }
    }
}
