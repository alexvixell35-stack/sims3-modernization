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

        // firebrave: EA multiplies its extinguish time by kBraveSimExtinguishMultiplier for a Brave / OddlyPowerful helper and
        // then loops for the unscaled time. The time EA computed; the unscaled time when the multiplier is unusable.
        public static float BraveTime(float eaExtinguishMin, float braveMultiplier)
        {
            if (!(braveMultiplier > 0f) || !(eaExtinguishMin > 0f)) return eaExtinguishMin;
            return eaExtinguishMin * braveMultiplier;
        }

        // Our copy of the run is used only for a helper EA meant to be faster, and only when that changes the time.
        public static bool BraveTake(bool on, bool braveOrPowerful, float eaExtinguishMin, float braveMultiplier)
        {
            return on && braveOrPowerful && BraveTime(eaExtinguishMin, braveMultiplier) != eaExtinguishMin;
        }

        // firegonetile: a tile that was destroyed while the Sim walked to it needs no spraying time.
        public static float GoneTileTime(bool on, bool tileDestroyed, float eaTime)
        {
            return on && tileDestroyed ? 0f : eaTime;
        }

        // firewatchlist: a watch that ended without watching (failed route, error) leaves the fire's watcher list.
        public static bool WatchRemove(bool on, bool finished, bool result, bool listed)
        {
            return on && listed && !(finished && result);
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
