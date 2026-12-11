using System;

namespace Ts3Fixes
{
    // Game-independent rules of unseenparkidle (UnseenParkIdle.cs, docs/897), free of game types so the offline self-test
    // (tools/selftest/unseenparkidle) compiles this file alone.
    //
    // A park starts when an idle unseen low-LOD NPC asks for an autonomy search (AutonomyManager.Add) and lasts a length
    // between the two tunables, fixed per Sim and park by a hash (no game RNG). The request that ends a park is always let
    // through, so one park stands for one search that did not run when EA would have run it.
    public static class UnseenParkIdleCore
    {
        public const int kSlot = 6988, kSlots = 12;
        // counter offsets from kSlot
        public const int kCStarted = 0, kCHoldPolls = 1, kCWakeTimed = 2, kCWakeSeen = 3, kCWakeLot = 4, kCWakeBusy = 5,
            kCWakeLodExempt = 6, kCNotExempt = 7, kCNotNeeds = 8, kCHeldMinutes = 9, kCHouseholdLeak = 10, kCErrors = 11;

        // verdicts of Step / Admit
        public const int kThroughPlayer = 0, kThroughSeen = 1, kThroughExempt = 2, kThroughNeeds = 3, kAdmit = 4, kStart = 5, kHold = 6,
            kWakeTimed = 7, kWakeSeen = 8, kWakeLot = 9, kWakeBusy = 10, kWakeLod = 11, kWakeExempt = 12, kWakeLeak = 13;

        public const float kLenFloorMin = 1f;   // a park shorter than EA's own 1 sim-minute update floor is no park
        public const float kLenCapMin = 60f;    // the approved upper bound; also Motive.kMaxUpdateHoursBeforeAutoSatisfy (1 sim-hour)
        // A held Sim asks every kSimLoopSleepTicksWhenNotInQueue (2) ticks. A gap this long between two asks means the Sim did
        // something else in between (a pushed interaction ran, autonomy was off): the park is over and the ask goes through.
        public const long kPollGapTicks = 40;   // about 1 sim-minute (37.5 ticks)
        public const int kMaxSims = 1024;       // records of Sims that left the world stay behind; a full table starts over (all wake)
        public const float kMotiveFloor = -50f; // a Sim with a failure motive under this is not parked (docs/897 §4)

        // why codes of UnseenFallbackCore, repeated so this file compiles alone (the self-test compares them by source text)
        public const int kWhyUnseen = 0, kWhyHousehold = 3, kWhyActiveLot = 4;

        public sealed class Rec
        {
            public float StartMin, UntilMin;
            public long LastTick;
        }

        public struct Poll
        {
            public bool Player;    // IsPlayerSim: household, selected, or scope unknown
            public int Why;        // UfWhy, -1 = the check failed
            public bool HighLod;   // Autonomy.IsRunningLocalAutonomy
            public bool Exempt;    // service, role, situation, conversation
            public float NowMin;
            public long Tick;
        }

        // household, selected, not live, gone, or a failed check: never parked (UnseenFallbackCore.HouseholdScope)
        public static bool PlayerScope(bool player, int why) { return player || (why != kWhyUnseen && why <= kWhyHousehold); }

        public static bool Stale(Rec r, long tick) { return tick < r.LastTick || tick - r.LastTick > kPollGapTicks; }

        // One ask. r = the Sim's live record or null. kAdmit = no record and nothing against a park so far: the caller runs
        // the admission tests (Admit). Every kWake* and kThrough* lets the ask through; only kHold and kStart keep it.
        public static int Step(Rec r, Poll p)
        {
            bool has = r != null;
            if (PlayerScope(p.Player, p.Why)) return has ? kWakeLeak : kThroughPlayer;
            if (has && Stale(r, p.Tick)) return kWakeBusy;
            if (p.HighLod) return has ? kWakeLod : kThroughSeen;
            if (p.Why != kWhyUnseen) return !has ? kThroughSeen : p.Why == kWhyActiveLot ? kWakeLot : kWakeSeen;
            if (p.Exempt) return has ? kWakeExempt : kThroughExempt;
            if (!has) return kAdmit;
            // a clock behind the park's start (a load, a travel) ends it
            if (p.NowMin >= r.UntilMin || p.NowMin < r.StartMin) return kWakeTimed;
            return kHold;
        }

        // Admission of a new park. plain = human, child or older, alive, in an ordinary household, not pregnant, standing on
        // foot out of a tomb (TownieUnseen); needsOk = no failure motive under the floor and no negative moodlet.
        public static int Admit(bool plain, bool needsOk, float lenMin)
        {
            if (!plain) return kThroughExempt;
            if (!needsOk) return kThroughNeeds;
            return lenMin >= kLenFloorMin ? kStart : kThroughExempt;
        }

        // Sim-minutes a park held when it ends (whole minutes, for the counter). A busy wake counts nothing: the Sim was not
        // idle for the part after its last ask, and that ask's minute is not kept.
        public static int HeldMinutes(Rec r, float nowMin, int verdict)
        {
            if (verdict == kWakeBusy) return 0;
            float m = Math.Min(nowMin, r.UntilMin) - r.StartMin;
            return m > 0f && m <= kLenCapMin ? (int)m : 0;
        }

        public static bool Holds(int verdict) { return verdict == kHold || verdict == kStart; }

        // Counter offset of a verdict, -1 = none (a seen or household Sim that was never parked is not counted: that is EA's path).
        public static int CounterOf(int verdict)
        {
            switch (verdict)
            {
                case kStart: return kCStarted;
                case kHold: return kCHoldPolls;
                case kWakeTimed: return kCWakeTimed;
                case kWakeSeen: return kCWakeSeen;
                case kWakeLot: return kCWakeLot;
                case kWakeBusy: return kCWakeBusy;
                case kWakeLod: case kWakeExempt: return kCWakeLodExempt;
                case kWakeLeak: return kCHouseholdLeak;
                case kThroughExempt: return kCNotExempt;
                case kThroughNeeds: return kCNotNeeds;
                default: return -1;
            }
        }

        public static int Hash(ulong simId, float startMin)
        {
            ulong x = (simId ^ (ulong)(long)startMin) * 0x9E3779B97F4A7C15UL;
            return (int)((x >> 33) & 0x7FFFFFFF);
        }

        // Park length in sim-minutes: between min and max (both inside [0, kLenCapMin]), spread by Sim and start minute so
        // Sims parked together do not wake together. 0 = no park (a tunable at or under 0, or under the floor).
        public static float Length(ulong simId, float startMin, float minMin, float maxMin)
        {
            float lo = Math.Min(minMin, kLenCapMin), hi = Math.Min(maxMin, kLenCapMin);
            if (float.IsNaN(lo) || float.IsNaN(hi) || lo < kLenFloorMin) return 0f;
            if (hi <= lo) return lo;
            return lo + (hi - lo) * (Hash(simId, startMin) % 1024) / 1023f;
        }

        // no failure motive (hunger, energy, bladder, hygiene, the occult ones) under the floor
        public static bool MotivesOk(float[] values, float floor)
        {
            for (int i = 0; i < values.Length; i++) if (float.IsNaN(values[i]) || values[i] < floor) return false;
            return true;
        }
    }
}
