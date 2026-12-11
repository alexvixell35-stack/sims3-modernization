namespace Ts3Fixes
{
    // Rules of exitwaitclip / exitpushclip (ExitClip.cs, docs/891). Pure: no game types, checked offline by
    // tools/selftest/exitclip.
    public static class ExitClipCore
    {
        public const int kKeep = 0, kWait = 1, kRepush = 2, kClip = 3;
        public const int kSiteNone = 0, kSiteShower = 1, kSiteSpace = 2, kSiteBed = 3, kSiteRocker = 4;
        public const int kRepushMs = 500;      // EA's push is made again this often while a wait site is held by a Sim
        public const int kGapResetMs = 2000;   // polls of a wait site come every 5 ticks; a longer gap (pause, another wait) starts the grace again
        public const int kGrantMs = 3000;      // a push site's grant is read by EA's slot test right after the push; older = stale

        // A wait site polls its exit slot; a push site pushes once and tests once.
        public static bool WaitSite(int site) { return site == kSiteShower || site == kSiteSpace; }
        public static bool PushSite(int site) { return site == kSiteBed || site == kSiteRocker; }

        // The slot test EA makes for a Sim leaving an object: the game's own callers pass the plain 2-argument form
        // (Sims counted, nothing ignored, no route option, not an exit-slot test).
        public static bool ExitTest(bool hasSim, bool usesObject, bool checkForSims, bool ignoresObject, bool plainOptions, bool exitSlotFlag)
        {
            return hasSim && usesObject && checkForSims && !ignoresObject && plainOptions && !exitSlotFlag;
        }

        // scope: HhSharedCore.kGo acts; the hh switch counts only with the base switch (the caller passes on && hh).
        public static bool Acts(int scope) { return scope == HhSharedCore.kGo; }

        // Who may be clipped through: only Sims in the way (never an object or a wall), none of them a baby or toddler
        // (a child on the floor is never stood on), and not a pair partner another fix owns (showertogether).
        public static bool Clippable(bool blockedBySimOnly, int blockers, int small, bool pairOwned)
        {
            return blockedBySimOnly && blockers > 0 && small == 0 && !pairOwned;
        }

        // One poll of a wait site that answered "obstructed". elapsedMs: time the slot has been held in this wait;
        // sinceRepushMs: since EA's push was last made. graceMs: the waiter's own grace (npcclipgrace).
        public static int WaitStep(bool acts, bool clippable, int elapsedMs, int graceMs, int sinceRepushMs)
        {
            if (!acts || !clippable) return kKeep;
            if (elapsedMs >= graceMs) return kClip;
            return sinceRepushMs >= kRepushMs ? kRepush : kWait;
        }

        // The elapsed time of a wait after one more poll `gapMs` after the last one. A gap past kGapResetMs is not this
        // wait any more (the game was paused, or the Sim left and came back): the grace starts again.
        public static int Elapsed(int elapsedMs, int gapMs)
        {
            if (gapMs < 0 || gapMs > kGapResetMs) return 0;
            return elapsedMs + gapMs;
        }

        // A push site in scope, after EA's push was started without its wait (the game's own wait for the pushed Sims can
        // take kTotalSimMinutesToWaitForSimsToBePushed, 15 sim-min; the rule waits the grace instead, as seatclash does).
        // clear: nobody on the footprint and EA's slot test passes. otherSideFree: EA has another way out that it tries
        // next (a single bed's other side). kKeep = EA's own push with its wait answers (nothing to do, an object, a
        // child, EA's alternative); kWait = the grace runs.
        public static int PushStart(bool clear, bool bySimOnly, int small, bool otherSideFree)
        {
            if (clear) return kKeep;
            if (!bySimOnly || small > 0 || otherSideFree) return kKeep;
            return kWait;
        }

        // Which pushes the push hook takes: 0 EA's call as it is, 1 a wait site's exit push (started without EA's wait:
        // the poll that follows is the wait), 2 a push site (PushStart).
        public static int PushMode(int site, bool waitOn, bool pushOn, bool exitFootprint, bool inside, bool acts, bool pairOwned, bool hasExitReason)
        {
            if (!inside || !acts) return 0;
            if (WaitSite(site)) return waitOn && exitFootprint && !pairOwned ? 1 : 0;
            if (PushSite(site)) return pushOn && !hasExitReason ? 2 : 0;
            return 0;
        }

        // After the grace of a push site: clear = EA's answer is now good; else clip when still only Sims block.
        public static int PushEnd(bool cancelled, bool nowClear, bool clippable)
        {
            if (cancelled) return kKeep;
            if (nowClear) return kRepush;   // the area cleared by EA's own pushes: no clip
            return clippable ? kClip : kKeep;
        }

        public static bool GrantLive(bool sameObject, bool sameSlot, int ageMs) { return sameObject && sameSlot && ageMs >= 0 && ageMs <= kGrantMs; }

        // The leaver ends where a Sim stands: it steps away with EA's own BePushed unless it walks on at once anyway.
        public static bool StepOff(bool hasBlocker, int queuedAfterThis) { return hasBlocker && queuedAfterThis == 0; }
    }
}
