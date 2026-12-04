namespace Ts3Fixes
{
    // RX-5: the one world seed of the far lanes (docs/343 §9 "open answers 0", docs/350 §8). Pure: the world name (FNV-1a),
    // the sim ticks at load and the Sim description count at load, mixed with docs/350 §8's M. No real time, no draw. FO
    // (FarSidecar.FsSeed) reads it; the FS shadow can switch to it. Never 0 (bit 0 set). No EA types: compiled into
    // tools/selftest/farobj.
    public static class FarSeedCore
    {
        public static ulong WorldSeed(string world, long ticksAtLoad, int sims)
        {
            ulong h = 14695981039346656037UL;
            foreach (char c in world ?? "") h = unchecked((h ^ c) * 1099511628211UL);
            return FarObjModel.M(FarObjModel.M(h ^ (ulong)ticksAtLoad) ^ (ulong)(uint)sims) | 1UL;
        }
    }
}
