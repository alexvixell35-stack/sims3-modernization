namespace Ts3Fixes
{
    // Game-independent decisions of moonzombie (MoonZombie.cs, docs/2087), kept free of game types so the offline
    // self-test (tools/selftest/moonzombie) compiles it alone.
    public static class MzCore
    {
        public const int Ea = 0, Act = 1, Would = 2;

        // LunarCycleManager.IsZombifiable for one Sim. EA's own full-moon wave (TriggerLunarEvents) skips a Sim that is
        // already a zombie; the hourly spawner's test does not, so it can pick one again.
        public static int Pick(bool on, bool isZombie)
        {
            if (!isZombie) return Ea;
            return on ? Act : Would;
        }

        // Sim+BeReanimatedSolo.Run at its start. A Sim that already carries the Zombie buff gets the buff again as a
        // re-addition: no outfit task, no ready callback, and EA's outfit wait never ends. Nothing is left to reanimate.
        public static int Start(bool on, bool hasZombieBuff)
        {
            if (!hasZombieBuff) return Ea;
            return on ? Act : Would;
        }

        // After Run (normal end, early return or throw): EA hides the Sim before the buff add and shows it only in the
        // zombie reveal. revealed: the reveal applied the transformed outfit (the buff instance's effects are applied).
        public static int AfterRun(bool on, bool revealed)
        {
            if (revealed) return Ea;
            return on ? Act : Would;
        }
    }
}
