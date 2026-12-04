namespace Ts3Fixes
{
    // Rules of fireputout / fireputouthh (FirePutOut.cs, docs/982). No game types: tools/selftest/fireputout runs these offline.
    public static class FirePutOutCore
    {
        public const float kGraceMin = 10f;  // sim-minutes past EA's own extinguish time before a wait counts as dead

        // Either Sim in the player's hands (or of unknown scope) puts the pair under the household switch.
        public static bool Household(bool helperPlayer, bool burningPlayer)
        {
            return helperPlayer || burningPlayer;
        }

        // The burning Sim's OnFire / Torched timer runs again when the put-out is over and nobody is putting the Sim out now.
        public static bool Unpause(bool on, bool burningAlive, bool paused, bool beingPutOutNow)
        {
            return on && burningAlive && paused && !beingPutOutNow;
        }

        public static float WaitLimitMin(float eaExtinguishMin)
        {
            return (eaExtinguishMin > 0f ? eaExtinguishMin : 15f) + kGraceMin;
        }

        // The helper's wait for the burning Sim's "singed outfit ready" flag is released when nothing can set the flag any
        // more: the burning Sim is gone, its side of the put-out is over, or the flag is overdue.
        public static bool ReleaseWait(bool on, bool partnerKnown, bool outfitReady, bool beingPutOut, bool burningGone,
            bool partnerOver, float minutesSincePutOut, float limitMin)
        {
            if (!on || !partnerKnown || outfitReady) return false;
            if (burningGone || partnerOver) return true;
            return beingPutOut && minutesSincePutOut >= limitMin;
        }
    }
}
