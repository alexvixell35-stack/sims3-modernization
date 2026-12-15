using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // livecensus (docs/1002 §4, docs/1003): game-independent rules of the world-liveness census. The game side
    // (LiveCensus.cs) feeds samples; this class keeps the sums, peaks and "first arrival per stay" sets and writes the
    // end line the queue and tools/harness/liveness-ratio.ts read. Changes nothing in the game.
    // Slots (own array, not the shared counter table: the maintainer counter blocks are full, docs/1003 §1):
    // L0 samples, L1 NPCs within the camera radius (sum), L2 of L1 on the street, L3 NPC arrivals on the household home
    // lot, L4 VisitSituation starts hosted by the household lot, L5 NPCs on community lots at peak hours (sum), L6 peak
    // samples, L7 live non-household actors (sum), L8 far-held records (sum), L9 peak of L1, L10 peak of L2.
    // Mutants (node tools/harness/run-mutants.ts mods/ts3fixes/src/LiveCensusCore.cs --check "node tools/selftest/livecensus/run.ts")
    // mutant: ["hour line worded apart", "? \"livecensus hour\" :", "? \"livecensus hourly\" :"]
    // mutant: ["venue counted off peak", "if (peak) { K[Venue] += venue;", "{ K[Venue] += venue;"]
    // mutant: ["peak is a sum", "if (near > K[NearPeak]) K[NearPeak] = near;", "K[NearPeak] += near;"]
    // mutant: ["a stay counts at every poll", "if (last.BinarySearch(id) < 0) n++;", "n++;"]
    // mutant: ["duplicate id counts twice", "if (!first && id == prev) continue;", ""]
    // mutant: ["ratio bar off by the OFF arm", "return off <= 0.0 || on >= bar * off;", "return off <= 0.0 || on >= bar;"]
    // mutant: ["evening peak ends late", "h >= 18f && h < 20f", "h >= 18f && h <= 20f"]
    public sealed class LiveCensusCore
    {
        public const int Samples = 0, Near = 1, Street = 2, Arrivals = 3, VisitStarts = 4, Venue = 5, VenueSamples = 6,
            Actors = 7, FarHeld = 8, NearPeak = 9, StreetPeak = 10, N = 11;
        public const float kRadiusM = 60f, kSampleMin = 10f, kPollMin = 2f;
        public readonly long[] K = new long[N];
        readonly List<ulong> mOnLot = new List<ulong>();
        readonly List<ulong> mVisits = new List<ulong>();

        public void Reset() { Array.Clear(K, 0, N); mOnLot.Clear(); mVisits.Clear(); }

        // EA's peak venue hours of docs/1002 §4 L5: 12:00-14:00 and 18:00-20:00
        public static bool PeakHour(float h) { return (h >= 12f && h < 14f) || (h >= 18f && h < 20f); }

        public void Sample(int near, int street, int actors, int farHeld, bool peak, int venue)
        {
            K[Samples]++; K[Near] += near; K[Street] += street; K[Actors] += actors; K[FarHeld] += farHeld;
            if (near > K[NearPeak]) K[NearPeak] = near;
            if (street > K[StreetPeak]) K[StreetPeak] = street;
            if (peak) { K[Venue] += venue; K[VenueSamples]++; }
        }

        // ids now present (any order, duplicates allowed); returns the ids not present at the last poll and keeps the new
        // set, so a Sim that stays counts once per stay and one that leaves and comes back counts again
        public static int NewIds(List<ulong> last, List<ulong> now)
        {
            now.Sort();
            int n = 0; ulong prev = 0; bool first = true;
            List<ulong> next = new List<ulong>(now.Count);
            foreach (ulong id in now)
            {
                if (!first && id == prev) continue;
                first = false; prev = id; next.Add(id);
                if (last.BinarySearch(id) < 0) n++;
            }
            last.Clear(); last.AddRange(next);
            return n;
        }

        public int PollArrivals(List<ulong> npcsOnHomeLot) { int n = NewIds(mOnLot, npcsOnHomeLot); K[Arrivals] += n; return n; }
        public int PollVisits(List<ulong> visitKeys) { int n = NewIds(mVisits, visitKeys); K[VisitStarts] += n; return n; }

        public static double Mean(long sum, long n) { return n <= 0 ? 0.0 : (double)sum / n; }
        public static double PerDay(long n, double days) { return days <= 0.0 ? 0.0 : n / days; }

        // the pass rule of docs/1002 §4: ON / OFF >= bar; an OFF arm with nothing to keep (0) passes
        public static bool RatioOk(double on, double off, double bar) { return off <= 0.0 || on >= bar * off; }

        public string Line(string why, double days)
        {
            // "livecensus hour" as one literal: the queue preflight can only check a required line whose words sit in one build string
            return (why == "hour" ? "livecensus hour" : "livecensus " + why) + ": days " + days.ToString("0.00") + " samples " + K[Samples]
                + " near " + Mean(K[Near], K[Samples]).ToString("0.00") + " nearPeak " + K[NearPeak]
                + " street " + Mean(K[Street], K[Samples]).ToString("0.00") + " streetPeak " + K[StreetPeak]
                + " arrivals " + K[Arrivals] + " arrivalsPerDay " + PerDay(K[Arrivals], days).ToString("0.00")
                + " visitStarts " + K[VisitStarts] + " visitsPerDay " + PerDay(K[VisitStarts], days).ToString("0.00")
                + " venue " + Mean(K[Venue], K[VenueSamples]).ToString("0.00") + " venueSamples " + K[VenueSamples]
                + " actors " + Mean(K[Actors], K[Samples]).ToString("0.00") + " farHeld " + Mean(K[FarHeld], K[Samples]).ToString("0.00");
        }
    }
}
