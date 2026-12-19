// Pure rule of deflectcooldown (docs/2163), shared with tools/selftest/deflectcooldown. C# 5, no game types.
namespace Ts3Fixes
{
    public static class DeflectCooldownCore
    {
        // Is a saved cooldown alarm handle stale? Only when it is set, the alarm table is readable, and none of the timers kept
        // under that handle (callbacks[i] = method name, mine[i] = the delegate targets this owner) runs the expected callback
        // on this owner. A handle missing from the table has no timers, so it is stale. Anything unknown keeps EA's handle.
        public static bool Stale(bool handleSet, bool tableKnown, string[] callbacks, bool[] mine, string cooldownCallback)
        {
            if (!handleSet || !tableKnown || callbacks == null || mine == null || callbacks.Length != mine.Length || cooldownCallback == null) return false;
            for (int i = 0; i < callbacks.Length; i++)
                if (mine[i] && callbacks[i] == cooldownCallback) return false;
            return true;
        }
    }
}
