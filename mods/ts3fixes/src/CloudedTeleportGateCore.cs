using System;

namespace Ts3Fixes
{
    // docs/370 §136 clouded teleport gate: the pure rules (no game types; tools/selftest/tpgate checks them).
    // A landing lot is in one of four states. Clouded: paged out (born or re-clouded, page-in not started). Unloading: a page-out
    // of it is in progress (re-cloud op past its accept, or its drop is slicing). Loading: its sliced page-in has started.
    // Loaded: anything else (not clouded, or no clouded lots at all).
    public static class TpGateCore
    {
        public const int kLoaded = 0, kClouded = 1, kLoading = 2, kUnloading = 3, kGiveUp = -1;
        static readonly string[] sNames = { "loaded", "clouded", "loading", "unloading" };
        public static string Name(int st) { return st >= 0 && st < sNames.Length ? sNames[st] : st == kGiveUp ? "give-up" : "state " + st; }

        // order matters: a lot mid-drop is still listed loaded by the clouded index; a Loading lot may still be listed clouded
        public static int State(bool unloading, bool loading, bool clouded)
        {
            if (unloading) return kUnloading;
            if (loading) return kLoading;
            return clouded ? kClouded : kLoaded;
        }

        // R1 early-out (docs/389 S1b): true = nothing is clouded, loading, unloading or out, so every lot is Loaded and the gate
        // needs no GetLotAtPoint. Any listed fact makes it false (TgState also answers Loading / Unloading for lots outside the index).
        public static bool Idle(bool cloudedBorn, int cbCount, bool slicing, bool recloudJob, int loadingLots, bool inFlight, int outLots)
        {
            return !cloudedBorn || (cbCount <= 0 && !slicing && !recloudJob && loadingLots == 0 && !inFlight && outLots == 0);
        }

        // Loading waits until Loaded, Unloading until Clouded (then the clouded rule); Clouded and Loaded never wait
        public static bool Holds(int st) { return st == kLoading || st == kUnloading; }

        // the long hard ceiling (crash-guard style): unpaused real ms; past it the Sim takes EA's route (never stranded)
        public const double kHoldCeilingMs = 60000;
        public static bool Ceiling(double waitedMs) { return waitedMs >= kHoldCeilingMs; }

        // what a placement onto a landing lot does after any hold: 0 place, 1 far take first (refuse if far declines), 2 refuse
        public const int kPlace = 0, kFarFirst = 1, kRefuse = 2;
        public static int Placement(int st, bool farOn)
        {
            if (st == kLoaded) return kPlace;
            if (st == kClouded && farOn) return kFarFirst;
            return kRefuse;   // clouded with far off, give-up after a ceiling, or a hold that could not wait
        }

        // far arm at trip start (unloaddesimfar): only an unseen non-household NPC headed to another lot that is Clouded
        // (after an Unloading hold); Loading keeps the sliced page-in rules, Loaded is vanilla
        public static bool TripTake(bool farOn, bool npc, bool unseen, bool sameLot, int st)
        {
            return farOn && npc && unseen && !sameLot && st == kClouded;
        }

        // a queued trip to a Clouded lot waits for H1 (no page-in by the born scan) only while the far rule accepts the NPC and the
        // interaction has not started: a started one is past H1
        public static bool QueuedTake(bool farTakes, bool started) { return farTakes && !started; }

        // far-Sim scope (TgFarTake, TgTripStart, TgRouteStart): player = UdPlayer (household, selected or unknown scope; HouseholdToo
        // never lifts it: a far take is a fake); never the lot the Sim already stands on
        public static bool FarScope(bool farOn, bool player, bool sameLot) { return farOn && !player && !sameLot; }

        // landing states the far arm looks at before any hold (H1 TgTripStart, H2 TgFarCandidate): Clouded, or Unloading (held first)
        public static bool FarState(int st) { return st == kClouded || st == kUnloading; }

        // after a hold that ended Loaded: a Sim or spot that turned seen while held gives up (the caller's vanilla path)
        public static int AfterHold(int was, int st, bool stillUnseen)
        {
            return st == kLoaded && was != st && !stillUnseen ? kGiveUp : st;
        }

        // [inferred] a plausible on-foot / by-car trip time for the far record's arrival: 60 m per sim-minute, 1..120 sim-minutes
        public static float TravelMin(float distM)
        {
            float m = distM / 60f;
            return m < 1f ? 1f : m > 120f ? 120f : m;
        }
    }
}
// mutant: ["unloading first","if (unloading) return kUnloading;",""]
// mutant: ["ceiling","return waitedMs >= kHoldCeilingMs;","return false;"]
// mutant: ["trip: npc only","return farOn && npc && unseen && !sameLot && st == kClouded;","return farOn && unseen && !sameLot && st == kClouded;"]
// mutant: ["clouded far first only with far on","if (st == kClouded && farOn) return kFarFirst;","if (st == kClouded) return kFarFirst;"]
// mutant: ["queued trip: started","return farTakes && !started;","return farTakes;"]
// mutant: ["idle: flight counts","!inFlight && outLots == 0","outLots == 0"]
