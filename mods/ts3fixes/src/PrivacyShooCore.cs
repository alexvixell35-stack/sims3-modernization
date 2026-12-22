namespace Ts3Fixes
{
    // Game-independent rules of privacyshoo (PrivacyShoo.cs, docs/686 §51). Offline self-check: tools/selftest/privacyshoo.
    public static class PrivacyShooCore
    {
        // The watch over one ClearRoom (one start of a toilet, shower or bath with privacy).
        public sealed class Watch
        {
            public int Rounds;          // waits seen
            public int Ends;            // waits ended by us
            public bool InWait;         // a wait is running
            public bool Added;          // we set StageComplete in this wait
            public float ClearAt = -1f; // when the room was first seen clear in this wait (sim-min), -1 = not clear
            public float ClearWait;     // sim-min the room was clear while the wait still ran (with the switch off: EA's waste)
        }

        // One tick of the watch. `waiting`: EA's mWaitingForShooedSimsToLeave; `stageSet`: the shooer has the StageComplete
        // exit reason (EA's own "everyone left" signal); `clear`: no Sim on EA's shoo list is still in the shooer's room on the
        // shooer's lot; `act`: the switch is on for this shooer. True = set StageComplete now, which ends EA's wait.
        // shortcut: two waits with less than one tick between them are counted as one round (log only, the fix is not affected),
        // upgrade by hooking the wait itself if the round count matters.
        public static bool Tick(Watch w, bool waiting, bool stageSet, bool clear, bool act, float now)
        {
            // the wait we watched is over: EA cleared the flag, or it removed the StageComplete we set and began the next wait
            if (w.InWait && (!waiting || (w.Added && !stageSet)))
            {
                if (w.ClearAt >= 0f) w.ClearWait += now - w.ClearAt;
                w.InWait = false;
                w.Added = false;
                w.ClearAt = -1f;
            }
            if (!waiting) return false;
            if (!w.InWait) { w.InWait = true; w.Rounds++; }
            if (!clear) { w.ClearAt = -1f; return false; }  // someone on the list is (back) in the room
            if (w.ClearAt < 0f) w.ClearAt = now;
            if (!act || w.Added || stageSet) return false;  // off: count only; EA's own callback already ended it: nothing to add
            w.Added = true;
            w.Ends++;
            return true;
        }

        // The end of ClearRoom.Init (the flag is down): closes a wait still open.
        public static void Finish(Watch w, float now) { Tick(w, false, false, false, false, now); }

        // Scope (PlayerSims.cs, docs/289): the switch ends the wait of the Sim who shoos. privacyshoo covers a shooer the
        // player does not control, privacyshoohh adds household, selected and unknown-scope shooers.
        public static bool Act(bool on, bool hhOn, bool shooerExempt) { return on && (!shooerExempt || hhOn); }
    }
}
