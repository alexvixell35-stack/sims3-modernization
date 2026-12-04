namespace Ts3Fixes
{
    // World seed of the far machines (RX-5): pure in the world name hash, the sim ticks at load and the Sim count; no real time, no unseeded random.
    public static class FarSeedCore
    {
        public static ulong WorldSeed(ulong worldNameHash, long simTicksAtLoad, int simCount)
        {
            unchecked
            {
                ulong z = 0;
                ulong[] parts = { worldNameHash, (ulong)simTicksAtLoad, (ulong)(uint)simCount };
                for (int i = 0; i < parts.Length; i++)
                {
                    z ^= parts[i];
                    z += 0x9E3779B97F4A7C15UL;  // splitmix64
                    z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                    z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                    z ^= z >> 31;
                }
                return z;
            }
        }
    }
}
