using System.Collections.Generic;

namespace Ts3Fixes
{
    // docs/370 §42 Sim-blocked unload, every unload path (born clouding, re-cloud, street cloud, Atlas tiles and paging;
    // kCloudedDesimStub, default off; Rodney 2026-12-05; far-Sims replace it). Pure rules, no game types, so
    // tools/selftest/unloaddesim runs them offline. UnloadDesim.cs applies them to live Sims (ClearArea / BeforeEnter).
    //   NPC homes cloud: a non-household Sim on the lot (or about to be, by its home) is de-instantiated through EA's own
    //   destroy path (SimDescription and household stay). Far-Sims replace this later.
    //   Household, selected and unknown-scope Sims are never touched, and any of them keeps the lot loaded.
    //   An unseen Sim is destroyed at once; a seen one has its queue cancelled, walks off screen (EA Go Here) and is destroyed
    //   once unseen; past the 2 s seen-NPC ceiling EA's own fade-out-and-destroy runs (never a pop in view).
    //   A Sim that heads to a clouded lot (queued target, go home, instantiation for it) pages the lot in first.
    public static class UnloadDesimCore
    {
        // the four rules one cause raises on an NPC home (docs/370 §23: Sim on lot, LotHome refers, occupied, household lives here)
        public static bool Lifts(int reason)
        {
            return reason == CloudedCore.kSimsOn || reason == CloudedCore.kSimRefers || reason == CloudedCore.kResidential || reason == CloudedCore.kOccupied;
        }

        // per-Sim answer for one lot
        public const int kIgnore = 0, kKeep = 1, kDestroy = 2, kWalkOff = 3, kPageIn = 4;
        static readonly string[] sNames = { "ignore", "keep", "destroy", "walkoff", "pagein" };
        public static string Name(int a) { return a >= 0 && a < sNames.Length ? sNames[a] : "action " + a; }

        // player: household (IsPlayerSim / IsPlayerDesc: active household, selectable, no active household, unknown) or selected.
        // scopeKnown false = unknown scope = household. onLot: stands on the lot; resident: its LotHome is the lot; heading: a
        // queued interaction targets the lot. clouded: the lot is already out (born / re-clouded), so heading pages it in;
        // before clouding a heading Sim is cleared like one on the lot.
        public static int Classify(bool player, bool scopeKnown, bool onLot, bool resident, bool heading, bool seen, bool clouded)
        {
            if (!onLot && !resident && !heading) return kIgnore;
            if (player || !scopeKnown) return kKeep;
            if (heading && clouded) return kPageIn;
            if (!onLot && !heading) return kIgnore;   // a resident elsewhere: its LotHome alone loads nothing; going home pages in
            return seen ? kWalkOff : kDestroy;
        }

        // the lot clouds (stays clouded) only when no Sim keeps it or needs it paged in
        public static bool LotClear(List<int> actions)
        {
            foreach (int a in actions) if (a == kKeep || a == kPageIn) return false;
            return true;
        }

        // walk-off step, polled once a frame: 2 s real-time ceiling (seen NPC rule), then EA's fade-out-and-destroy
        public const double kCeilingMs = 2000;
        public const int kWait = 0, kDoneDestroy = 1, kDoneFade = 2, kDoneGone = 3, kDoneHousehold = 4;
        static readonly string[] sStep = { "wait", "destroyed unseen", "faded at ceiling", "gone", "household now (left alone)" };
        public static string StepName(int s) { return s >= 0 && s < sStep.Length ? sStep[s] : "step " + s; }
        public static int WalkStep(double elapsedMs, bool alive, bool playerNow, bool unseenNow, bool walkFailed)
        {
            if (!alive) return kDoneGone;
            if (playerNow) return kDoneHousehold;   // selected or moved into the household mid-walk: hands off
            if (unseenNow) return kDoneDestroy;
            if (walkFailed || elapsedMs >= kCeilingMs) return kDoneFade;
            return kWait;
        }
    }
}
