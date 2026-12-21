namespace Ts3Fixes
{
    // Game-independent rules of EaMisc1221.cs (docs/2368). Self-check: tools/selftest/eamisc1221.
    public static class EaMisc1221Core
    {
        // wardrobewoohooshow: WooHooInWardrobeB.Run returned false with mIsInWardrobe still true only on its
        // partner-abandoned branch (EA's earlier returns come before the flag is set, the full path clears it).
        // 0 = EA, 1 = make the Sim visible, 2 = would (switch off).
        public static int WardrobeShow(bool on, bool result, bool inWardrobe)
        {
            if (result || !inWardrobe) return 0;
            return on ? 1 : 2;
        }

        // killroommatebot: KillRoommate.CanKillSim refuses a plumbot, as KillSim.CanKillSim does. Only an EA yes is turned.
        public static bool RefuseBot(bool on, bool eaSays, bool isBot) { return on && eaSays && isBot; }

        // stipendfuturehh: the self-employed weekly stipend skips the future world unless the career is available there,
        // as ActiveCareer's stipend does. 0 = EA, 1 = skip, 2 = would skip (switch off).
        public static int StipendFuture(bool on, bool futureWorld, bool availableInFuture)
        {
            if (!futureWorld || availableInFuture) return 0;
            return on ? 1 : 2;
        }
    }
}
