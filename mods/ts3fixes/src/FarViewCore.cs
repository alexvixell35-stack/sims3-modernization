using System;

namespace Ts3Fixes
{
    // Game-independent rules of farview (F1 of the far-Sim liveness design, 2026-12-18; game side FarView.cs). No game types:
    // offline selftest tools/selftest/farview. Real time in microseconds, distances in cm (x, z plane).
    // Settled: the view centre moved less than 15 m for 2 real seconds. Close: the camera is less than the tuning
    // (kFarViewCloseM, 60 m) above its target [inferred stand-in for zoom]. Map view: neither. Places in view lie within 80 m
    // of the view centre. Counters K: samples, samples settled and close, places (lots, road points), NPC Sims and cars on
    // screen at the last sample, seconds settled on an open place with nobody on screen (cumulative).
    public sealed class FarViewCore
    {
        public const long kSampleUs = 1000000, kSettleUs = 2000000;
        public const int kSettleCm = 1500, kPlaceCm = 8000;
        public const int Samples = 0, SettledClose = 1, Lots = 2, Roads = 3, Sims = 4, Cars = 5, EmptyS = 6, kK = 7;
        public static readonly string[] kName = { "samples", "settled-s", "lots", "roads", "sims", "cars", "empty-s" };
        public readonly long[] K = new long[kK];
        public bool Settled, Close;
        long mLastUs = long.MinValue, mAnchorUs = -1;
        int mAx, mAz;

        // once a real second
        // mutant: ["sampled every frame", "if (mLastUs != long.MinValue && us - mLastUs < kSampleUs) return false;", ""]
        public bool Due(long us)
        {
            if (mLastUs != long.MinValue && us - mLastUs < kSampleUs) return false;
            mLastUs = us;
            return true;
        }

        // one sample: view centre (cm), camera height above it (cm), the close limit (cm), map view
        // mutant: ["a 15 m move does not restart the settle clock", ">= (long)kSettleCm * kSettleCm", "> long.MaxValue - 1"]
        // mutant: ["settled at once", "us - mAnchorUs >= kSettleUs", "true"]
        // mutant: ["close from any height", "heightCm < closeCm", "true"]
        public void Sample(long us, int xCm, int zCm, int heightCm, int closeCm, bool mapView)
        {
            K[Samples]++;
            long dx = xCm - mAx, dz = zCm - mAz;
            if (mAnchorUs < 0 || mapView || dx * dx + dz * dz >= (long)kSettleCm * kSettleCm) { mAnchorUs = us; mAx = xCm; mAz = zCm; }
            Settled = !mapView && us - mAnchorUs >= kSettleUs;
            Close = !mapView && heightCm < closeCm;
            if (Settled && Close) K[SettledClose]++;
        }

        // a place (lot centre, road point) within 80 m of the view centre
        public static bool Near(int dxCm, int dzCm) { return (long)dxCm * dxCm + (long)dzCm * dzCm <= (long)kPlaceCm * kPlaceCm; }

        // road probes: the view centre and 8 rings of 16 points (8 to 64 m); probe i -> offset cm
        public const int kRoadProbes = 129;
        public static void Probe(int i, out int dxCm, out int dzCm)
        {
            if (i <= 0) { dxCm = 0; dzCm = 0; return; }
            double a = (i - 1) % 16 * Math.PI / 8, r = ((i - 1) / 16 + 1) * 800;   // rings 8 m apart to 64 m: a road is about that wide [inferred]
            dxCm = (int)Math.Round(Math.Cos(a) * r); dzCm = (int)Math.Round(Math.Sin(a) * r);
        }

        // the last sample's counts; an empty second = settled (and close) on an open place in view with no NPC Sim on screen
        // mutant: ["empty while moving", "if (Settled && Close && openPlace && sims == 0)", "if (openPlace && sims == 0)"]
        public void Counts(int lots, int roads, int sims, int cars, bool openPlace)
        {
            K[Lots] = lots; K[Roads] = roads; K[Sims] = sims; K[Cars] = cars;
            if (Settled && Close && openPlace && sims == 0) K[EmptyS]++;
        }

        public void Clear() { Array.Clear(K, 0, kK); Settled = Close = false; mLastUs = long.MinValue; mAnchorUs = -1; }

        // fixed names, read by the tour (tools/harness/queues/farsim-live-view-scene-1218.json)
        public string Line(string why)
        {
            string l = "farview: " + why + " settled=" + (Settled ? 1 : 0) + " close=" + (Close ? 1 : 0);
            for (int i = 1; i < kK; i++) l += " " + kName[i] + "=" + K[i];
            return l;
        }
    }
}
