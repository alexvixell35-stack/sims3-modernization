using System;

namespace Ts3Fixes
{
    // Game-independent rules of seenlotdirector (SeenLotDirector.cs, docs/898), free of game types so the offline self-test
    // (tools/selftest/seenlotdirector) compiles this file alone.
    //
    // A community venue the player can see that holds fewer Sims than EA's own target for this hour gets visitors from the
    // NPCs nobody can see: an idle unseen NPC that asks for an autonomy search is given EA's VisitCommunityLot on that lot
    // instead. EA's numbers decide how many (MetaAutonomyTuning.DesiredNumSims through Autonomy.GetDesiredNumSimsForMetaObject,
    // and Lot.HowMuchItWantsSimToCome per Sim); the constants below only limit how often we act. None of them is EA tuning.
    public static class SeenLotDirectorCore
    {
        public const int kSlot = 9200, kSlots = 30;
        // counter offsets from kSlot
        public const int kCScans = 0, kCSeenLots = 1, kCUnderLots = 2, kCCamSamples = 3, kCCamSims = 4, kCCamDesired = 5,
            kCDirected = 6, kCDirectedParked = 7, kCArrived = 8, kCArrivedSeen = 9, kCNoArrival = 10, kCWould = 11,
            kCRefExempt = 12, kCRefPlain = 13, kCRefNeeds = 14, kCRefSimGap = 15, kCRefNoWant = 16, kCRefTest = 17,
            kCRefPrefer = 18, kCRefPush = 19, kCLotGap = 20, kCLotHeld = 21, kCLeak = 22, kCErrors = 23,
            kCVenueArrivals = 24, kCCamUnder = 25, kCLotDwell = 26, kCVisitEnded = 27;  // 28-29 spare

        public const long kScanTicks = 40;      // lots are looked at about once a sim-minute (37.5 ticks)
        public const int kDwellScans = 2;       // a lot must be seen at this many scans in a row (a camera pan opens nothing)
        public const long kPreferTicks = 8;     // parked Sims ask every 2 ticks: they get this long before any other Sim may be taken
        public const long kRetestTicks = 40;    // a refused Sim is not tested again before this
        public const float kSimGapMin = 180f;   // one directed visit per Sim in this many sim-minutes
        public const float kArriveMaxMin = 120f;// a directed Sim not on its lot after this counts as a failed visit
        public const float kFailHoldMin = 60f;  // a lot whose directed visit failed gets none for this long
        public const float kLotGapFloorMin = 2f, kGlobalGapFloorMin = 1f;  // the two interval tunables cannot go under these
        public const int kMaxOpen = 8;          // lots that may want a visitor at once (a wide camera sees many)
        public const int kMaxSims = 1024, kMaxLots = 256, kMaxDirected = 64;

        // why codes of UnseenFallbackCore, repeated so this file compiles alone (the self-test compares them by source text)
        public const int kWhyUnseen = 0, kWhyHousehold = 3;

        // ---- lots ----

        public sealed class LotRec
        {
            public long LastSeenScanTick = -1;
            public int Streak;                  // scans in a row that found the lot seen
            public float LastDirectMin = float.NegativeInfinity, HoldUntilMin = float.NegativeInfinity;
            public bool Open;                   // wants one visitor until the next scan
            public long OpenTick;
        }

        // EA's Lot.NumSimsGoingToOrAtThisLot: Sims on the lot, Sims elsewhere with an interaction on it, and the followers
        // of those on a VisitCommunityLot.
        public static int Current(int onLot, int comingRefs, int followers) { return Math.Max(0, onLot) + Math.Max(0, comingRefs) + Math.Max(0, followers); }

        // EA's first test in Autonomy.ScoreMetaObject: a lot at or over its target wants nobody. current is never negative,
        // so a target of zero or less (closed, wrong hour) wants nobody, and so does one that is not a number (NaN compares false).
        public static bool Under(float desired, int current) { return current >= 0 && current < desired; }

        public static float LotGap(float tunedMin) { return float.IsNaN(tunedMin) || tunedMin < kLotGapFloorMin ? kLotGapFloorMin : tunedMin; }
        public static float GlobalGap(float tunedMin) { return float.IsNaN(tunedMin) || tunedMin < kGlobalGapFloorMin ? kGlobalGapFloorMin : tunedMin; }

        public const int kLotUnseen = 0, kLotDwell = 1, kLotAtTarget = 2, kLotHeld = 3, kLotGap = 4, kLotOpen = 5;

        // One lot at one scan. Sets r.Open. A lot opens only when it is seen now and was seen at the scan before, is under
        // EA's target, is not held after a failed visit, and had no directed visit inside the lot gap.
        public static int LotStep(LotRec r, bool seen, long tick, float nowMin, float desired, int current, float lotGapMin)
        {
            r.Open = false;
            if (!seen) { r.Streak = 0; return kLotUnseen; }
            // a scan was missed (nobody asked for a search, a pause in build mode): the streak starts over
            bool inRow = r.LastSeenScanTick >= 0 && tick >= r.LastSeenScanTick && tick - r.LastSeenScanTick <= 2 * kScanTicks;
            r.Streak = inRow ? Math.Min(r.Streak + 1, 1000) : 1;
            r.LastSeenScanTick = tick;
            if (r.Streak < kDwellScans) return kLotDwell;
            if (!Under(desired, current)) return kLotAtTarget;
            // a clock behind the stamp (a load, a travel) drops the stamp
            if (nowMin < r.HoldUntilMin && r.HoldUntilMin - nowMin <= kFailHoldMin) return kLotHeld;
            if (nowMin >= r.LastDirectMin && nowMin - r.LastDirectMin < LotGap(lotGapMin)) return kLotGap;
            r.Open = true;
            r.OpenTick = tick;
            return kLotOpen;
        }

        public static bool GlobalOk(float nowMin, float lastDirectMin, float globalGapMin)
        {
            return nowMin < lastDirectMin || nowMin - lastDirectMin >= GlobalGap(globalGapMin);
        }

        // A directed visit was queued (or would have been, with the switch off): the lot closes until its gap is over.
        public static void LotTaken(LotRec r, float nowMin) { r.Open = false; r.LastDirectMin = nowMin; }

        public static void LotFailed(LotRec r, float nowMin) { r.Open = false; r.HoldUntilMin = nowMin + kFailHoldMin; }

        // ---- Sims ----

        public sealed class SimRec
        {
            public long LastTestTick = long.MinValue / 2;  // never tested (half, so a difference cannot overflow)
            public float LastDirectMin = float.NegativeInfinity;
        }

        public struct SimPoll
        {
            public bool Player;     // IsPlayerSim: household, selected, or scope unknown
            public int Why;         // UfWhy, -1 = the check failed
            public bool HighLod;    // Autonomy.IsRunningLocalAutonomy
            public bool Exempt;     // service, role, situation, conversation, meta autonomy not allowed
            public bool Plain;      // human teen or older, ordinary household, standing on foot, not pregnant, not a lone carer, no curfew
            public bool NeedsOk;    // no failure motive under the floor, no negative moodlet
            public bool Parked;     // held by unseenparkidle right now
            public bool ParkPool;   // unseenparkidle is armed and on: parked Sims go first
            public float NowMin;
            public long Tick, OpenTick;  // OpenTick = when the oldest open lot opened
        }

        public const int kSimNever = 0, kSimExempt = 1, kSimPlain = 2, kSimNeeds = 3, kSimGap = 4, kSimPrefer = 5, kSimOk = 6;

        // household, selected, not live, gone, or a failed check: never directed (UnseenFallbackCore.HouseholdScope)
        public static bool PlayerScope(bool player, int why) { return player || (why != kWhyUnseen && why <= kWhyHousehold); }

        // The cheap part, asked before any game read beyond the scope: 0 = go on.
        public static bool Never(bool player, int why, bool highLod) { return PlayerScope(player, why) || highLod || why != kWhyUnseen; }

        public static bool RetestDue(SimRec r, long tick) { return r == null || tick < r.LastTestTick || tick - r.LastTestTick >= kRetestTicks; }

        // The Sim's side of a directed visit. kSimNever = household scope, seen or high-LOD: not ours, no counter.
        // Parked Sims are taken at once; any other Sim only after the parked pool had kPreferTicks to answer.
        public static int SimStep(SimRec r, SimPoll p)
        {
            if (Never(p.Player, p.Why, p.HighLod)) return kSimNever;
            if (p.Exempt) return kSimExempt;
            if (!p.Plain) return kSimPlain;
            if (!p.NeedsOk) return kSimNeeds;
            if (r != null && p.NowMin >= r.LastDirectMin && p.NowMin - r.LastDirectMin < kSimGapMin) return kSimGap;
            if (p.ParkPool && !p.Parked && p.Tick >= p.OpenTick && p.Tick - p.OpenTick < kPreferTicks) return kSimPrefer;
            return kSimOk;
        }

        // Does this answer hold for kRetestTicks? Not the wait for the parked pool: a Sim asks every 2 ticks and the scan
        // comes every 40, so a stamped wait would meet the same window at every scan and never be taken.
        public static bool Stamps(int verdict) { return verdict != kSimPrefer; }

        public const int kEndDirected = 10, kEndWould = 11, kEndNoWant = 12, kEndTest = 13, kEndPush = 14;

        // After the lots were asked. wanted = EA's HowMuchItWantsSimToCome was above zero for some open lot; tested = EA's
        // interaction test passed for one of those; act = the switch is on (off = measure only); pushed = the queue took it.
        public static int End(bool wanted, bool tested, bool act, bool pushed)
        {
            if (!wanted) return kEndNoWant;
            if (!tested) return kEndTest;
            if (!act) return kEndWould;
            return pushed ? kEndDirected : kEndPush;
        }

        // EA's score is the test: zero or less (or not a number) = this lot does not want this Sim now.
        // "Parked" for the director (review r3 M3) is held now, not "has a record": the record is live (asked within the
        // poll gap, UnseenParkIdleCore.Stale) and its time is not up. A Sim back from hours of a pushed interaction still
        // carries its old record until unseenparkidle's next ask drops it; it gets no parked priority and no parked count.
        public static bool Parked(bool hasRec, bool stale, float nowMin, float untilMin) { return hasRec && !stale && nowMin < untilMin; }

        public static bool Wants(float score) { return !float.IsNaN(score) && score > 0f; }

        public static int CounterOf(int verdict)
        {
            switch (verdict)
            {
                case kSimExempt: return kCRefExempt;
                case kSimPlain: return kCRefPlain;
                case kSimNeeds: return kCRefNeeds;
                case kSimGap: return kCRefSimGap;
                case kSimPrefer: return kCRefPrefer;
                case kEndDirected: return kCDirected;
                case kEndWould: return kCWould;
                case kEndNoWant: return kCRefNoWant;
                case kEndTest: return kCRefTest;
                case kEndPush: return kCRefPush;
                default: return -1;
            }
        }

        public static int LotCounterOf(int verdict)
        {
            switch (verdict)
            {
                case kLotDwell: return kCLotDwell;
                case kLotHeld: return kCLotHeld;
                case kLotGap: return kCLotGap;
                case kLotOpen: return kCUnderLots;
                default: return -1;
            }
        }

        // ---- directed visits under way ----

        public struct DirRec
        {
            public ulong SimId, LotId;
            public float Min;
        }

        public const int kDirWait = 0, kDirArrived = 1, kDirFailed = 2;

        // A directed Sim moved onto a lot (arrivedLot != 0), or the scan looks at the record (arrivedLot == 0).
        public static int DirStep(DirRec d, ulong arrivedLot, float nowMin)
        {
            bool late = nowMin < d.Min || nowMin - d.Min > kArriveMaxMin;
            if (arrivedLot != 0 && arrivedLot == d.LotId && !late) return kDirArrived;
            return late ? kDirFailed : kDirWait;
        }

        // The scan looks at the directed Sim itself (review r3 M2): a visit that ended is seen now, not at kArriveMaxMin.
        // found: the Sim is in the world; hasVisit: its visit to that lot runs or is queued; onLot: it stands on the lot.
        // On the lot = arrived (the listener's answer, should it have missed the move). No visit and not on the lot: the
        // visit ended; within kEarlyEndMin of the push it never got going (carpool, route, the lot) = failed, the lot is
        // held; later it was ended on the way for a reason that is not the lot's = dropped, no hold. A Sim gone: dropped.
        public const int kDirDropped = 3;
        public const float kEarlyEndMin = 5f;
        public static int DirLook(DirRec d, bool found, bool hasVisit, bool onLot, float nowMin)
        {
            int v = DirStep(d, 0, nowMin);
            if (v != kDirWait) return v;
            if (!found) return kDirDropped;
            if (onLot) return kDirArrived;
            if (hasVisit) return kDirWait;
            return nowMin - d.Min <= kEarlyEndMin ? kDirFailed : kDirDropped;
        }

        // Whole Sims EA wants on the lot, for the camera-lot sample counter.
        public static int Whole(float desired) { return float.IsNaN(desired) || desired <= 0f ? 0 : desired > 1000f ? 1000 : (int)(desired + 0.5f); }
    }
}
