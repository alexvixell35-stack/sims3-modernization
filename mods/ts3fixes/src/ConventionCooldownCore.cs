// Pure rule of conventioncooldown (docs/2155), shared with tools/selftest/conventioncooldown. C# 5, no game types.
namespace Ts3Fixes
{
    public static class ConventionCooldownCore
    {
        // Is EA's saved "convention on cooldown" flag stale? Only when it is set, the owner Sim object is known, and none of
        // that Sim's pending alarms runs this career's cooldown callback (callbacks[i] = method name, mine[i] = the delegate
        // targets this career). Anything unknown keeps EA's flag.
        public static bool Stale(bool flag, bool ownerKnown, string[] callbacks, bool[] mine, string cooldownCallback)
        {
            if (!flag || !ownerKnown || callbacks == null || mine == null || callbacks.Length != mine.Length || cooldownCallback == null) return false;
            for (int i = 0; i < callbacks.Length; i++)
                if (mine[i] && callbacks[i] == cooldownCallback) return false;
            return true;
        }
    }
}
