using System.Collections.Generic;

namespace Ts3Fixes
{
    // Pure rules of farwalk (F3 street walkers) and farviewcars (F6 cars on the viewed road), FarWalk.cs; design
    // docs/handoff/farsim-liveness-design-1218.md sections F3 and F6. No game types: tools/selftest/farwalk compiles it with
    // plain csc. Positions in metres (x, z), real time in microseconds, both passed in (nothing here reads a clock).
    public sealed class FarWalkCore
    {
        // ---- view stand-in (F1 `farview` is built in another lane; swap ViewTracker for it at the merge)
        public const float kSettleM = 15f, kCloseM = 60f;   // design F1: moved < 15 m for 2 real s; camera < ~60 m above its target [inferred]
        public const long kSettleUs = 2000000;

        public sealed class ViewTracker
        {
            float mX, mZ;
            long mSinceUs = -1;
            public float X { get { return mX; } }
            public float Z { get { return mZ; } }
            // One sample of the view centre; true when it has stayed within kSettleM of its anchor for kSettleUs.
            // mutant: ["settle: move never restarts", "dx * dx + dz * dz >= kSettleM * kSettleM || ", ""]
            // mutant: ["settle: at once", "return us - mSinceUs >= kSettleUs;", "return true;"]
            public bool Sample(float x, float z, long us)
            {
                float dx = x - mX, dz = z - mZ;
                if (mSinceUs < 0 || dx * dx + dz * dz >= kSettleM * kSettleM || us < mSinceUs) { mX = x; mZ = z; mSinceUs = us; }
                return us - mSinceUs >= kSettleUs;
            }
            public long SettledUs(long us) { return mSinceUs < 0 ? 0 : us - mSinceUs; }
            public void Reset() { mSinceUs = -1; }
        }

        // mutant: ["close: any height", "h >= 0f && h < kCloseM", "h >= 0f"]
        public static bool Close(float camY, float targetY) { float h = camY - targetY; return h >= 0f && h < kCloseM; }

        // ---- F3 street walkers
        public const int kWalkersEnough = 2, kMaxWalkers = 3;
        public const long kGapUs = 20000000, kCheckUs = 1000000, kLeaseUs = 180000000;   // one new walker per 20 real s; a walker is ours for 3 real min at most
        public const float kSpotMinM = 40f, kSpotMaxM = 120f, kCrossM = 25f;
        public const float kWalkMaxM = 150f;   // EA calls a car or taxi for longer trips [inferred threshold, tune on the laptops]
        public const int kProbes = 6, kProbesPerCheck = 6, kTriesPerCheck = 3;

        // Walkers on screen in a close settled view below kWalkersEnough, under the cap, gap since the last make passed.
        // mutant: ["want: no cap", "ours < kMaxWalkers && ", ""]
        // mutant: ["want: no gap", "nowUs - lastUs >= kGapUs", "true"]
        // mutant: ["want: enough ignored", "onScreen < kWalkersEnough && ", ""]
        public static bool WantWalker(bool settled, bool close, int onScreen, int ours, long nowUs, long lastUs)
        {
            return settled && close && onScreen < kWalkersEnough && ours < kMaxWalkers && (lastUs < 0 || nowUs - lastUs >= kGapUs);
        }

        // Probe i (0 .. kProbes-1): beyond the view centre on the far side from the lot entry, 60 or 90 m out, straight or 25
        // degrees off. The road query (EA's footpath search, 30 m) finds the spot near it.
        public static void Probe(int i, float cx, float cz, float ex, float ez, out float px, out float pz)
        {
            float ux = cx - ex, uz = cz - ez, d = (float)System.Math.Sqrt(ux * ux + uz * uz);
            if (d < 0.01f) { ux = 1f; uz = 0f; } else { ux /= d; uz /= d; }
            float r = i % 2 == 0 ? 60f : 90f;
            double a = i < 2 ? 0 : (i < 4 ? 1 : -1) * 25 * System.Math.PI / 180;
            float c = (float)System.Math.Cos(a), s = (float)System.Math.Sin(a);
            px = cx + (ux * c - uz * s) * r;
            pz = cz + (ux * s + uz * c) * r;
        }

        // A lot whose entry is close enough that a walk from the far side of the view stays under kWalkMaxM.
        public static bool LotInReach(float cx, float cz, float ex, float ez) { return Dist(cx, cz, ex, ez) <= kWalkMaxM - kSpotMinM; }

        // The spot is 40-120 m from the centre, the straight walk to the lot entry is under kWalkMaxM and passes the centre
        // within kCrossM (shortcut: a straight line, not EA's route; EA's path along the footpaths may bend away from it).
        // mutant: ["spot: crossing ignored", " && SegDist(sx, sz, ex, ez, cx, cz) <= kCrossM", ""]
        // mutant: ["spot: walk length ignored", "Dist(sx, sz, ex, ez) <= kWalkMaxM && ", ""]
        // mutant: ["spot: too near allowed", "d >= kSpotMinM && ", ""]
        public static bool SpotOk(float sx, float sz, float cx, float cz, float ex, float ez)
        {
            float d = Dist(sx, sz, cx, cz);
            return d >= kSpotMinM && d <= kSpotMaxM && Dist(sx, sz, ex, ez) <= kWalkMaxM && SegDist(sx, sz, ex, ez, cx, cz) <= kCrossM;
        }

        public static float Dist(float ax, float az, float bx, float bz) { float dx = ax - bx, dz = az - bz; return (float)System.Math.Sqrt(dx * dx + dz * dz); }

        // Distance of point p from the segment a-b.
        public static float SegDist(float ax, float az, float bx, float bz, float px, float pz)
        {
            float vx = bx - ax, vz = bz - az, l2 = vx * vx + vz * vz;
            float t = l2 < 0.0001f ? 0f : ((px - ax) * vx + (pz - az) * vz) / l2;
            if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
            return Dist(ax + vx * t, az + vz * t, px, pz);
        }

        // Pick order (the floor's rule, LivenessCore.Order): a Sim the far model has at a venue, then a far record with a
        // placeholder, then a removed one; nearest first in each; ties by id.
        public const int CVenue = 0, CFar = 1, CRemoved = 2;
        public struct Cand
        {
            public ulong Id; public int Kind, DistCm;
            public Cand(ulong id, int kind, int distCm) { Id = id; Kind = kind; DistCm = distCm; }
        }
        // mutant: ["order: distance ignored", "if (t == 0) t = a.DistCm.CompareTo(b.DistCm);", ""]
        public static List<Cand> Order(List<Cand> c)
        {
            c.Sort(delegate(Cand a, Cand b)
            {
                int t = a.Kind.CompareTo(b.Kind);
                if (t == 0) t = a.DistCm.CompareTo(b.DistCm);
                return t != 0 ? t : a.Id.CompareTo(b.Id);
            });
            return c;
        }

        // F2's pick rule (design F2 step 2): human, young adult or adult, not a role or service Sim, idle in the far model.
        // mutant: ["pick: player allowed", "return !player && ", "return "]
        public static bool PickOk(bool player, bool human, bool yaOrAdult, bool roleOrService, bool idle, bool ours)
        {
            return !player && human && yaOrAdult && !roleOrService && idle && !ours;
        }

        // A walker's lease: 0 keep, 1 gone, 2 arrived on its lot, 3 over kLeaseUs (it stays an ordinary live NPC, only our
        // count drops). Every lease ends.
        public const int LKeep = 0, LGone = 1, LArrived = 2, LTimeout = 3;
        // mutant: ["lease: no maximum", "nowUs - startUs >= kLeaseUs || ", ""]
        public static int Lease(bool gone, bool arrived, long startUs, long nowUs)
        {
            if (gone) return LGone;
            if (arrived) return LArrived;
            return nowUs - startUs >= kLeaseUs || nowUs < startUs ? LTimeout : LKeep;
        }

        // ---- EA's off-screen road search: a call of kRoadSlowUs or more holds the next one, counted from the time it ENDED: first
        // kRoadHoldUs, doubled by each further slow call up to kRoadHoldMaxUs, back to the first after a fast ask whose spot the caller TOOK.
        // (A fast answer the caller refuses must not reset: VfwRoadSpot asks 30 m, refuses, then asks 200 m, which can be slow.)
        public const long kRoadSlowUs = 500000, kRoadHoldUs = 60000000, kRoadHoldMaxUs = 480000000;
        // mutant: ["road hold: counted from the start", "return endUs + lenUs;", "return startUs + lenUs;"]
        // mutant: ["road hold: never", "endUs - startUs < kRoadSlowUs", "true"]
        // mutant: ["road hold: a fast call ends it", "return holdUntilUs;", "return 0;"]
        // mutant: ["road hold: a fast ask resets with no spot taken", "return holdUntilUs;", "{ lenUs = 0; return holdUntilUs; }"]
        // mutant: ["road hold: no doubling", "System.Math.Min(lenUs * 2, kRoadHoldMaxUs)", "kRoadHoldUs"]
        // mutant: ["road hold: no ceiling", "System.Math.Min(lenUs * 2, kRoadHoldMaxUs)", "lenUs * 2"]
        public static long RoadHold(long startUs, long endUs, ref long lenUs, long holdUntilUs)
        {
            if (endUs - startUs < kRoadSlowUs) return holdUntilUs;
            lenUs = lenUs <= 0 ? kRoadHoldUs : System.Math.Min(lenUs * 2, kRoadHoldMaxUs);
            return endUs + lenUs;
        }
        // the hold length after the caller took a spot; spentUs = the search time that ask was judged by
        // mutant: ["road hold: a taken spot does not reset", "spentUs < kRoadSlowUs ? 0 : lenUs", "lenUs"]
        // mutant: ["road hold: a slow taken spot resets", "spentUs < kRoadSlowUs ? 0 : lenUs", "0"]
        public static long RoadTook(long spentUs, long lenUs) { return spentUs < kRoadSlowUs ? 0 : lenUs; }
        // mutant: ["road hold: ignored", "return nowUs < holdUntilUs", "return false"]
        // mutant: ["road hold: a clock going back holds for ever", " && holdUntilUs - nowUs <= kRoadHoldMaxUs", ""]
        public static bool RoadHeld(long holdUntilUs, long nowUs) { return nowUs < holdUntilUs && holdUntilUs - nowUs <= kRoadHoldMaxUs; }

        // A road point is kept only within the asked radius of the asked point (FindPlacesOnRoad has no radius of its own).
        // mutant: ["road point: radius ignored", "Dist(x, z, px, pz) <= m", "true"]
        public static bool RoadKeep(float x, float z, float px, float pz, float m) { return Dist(x, z, px, pz) <= m; }

        // ---- F6 cars on the viewed road
        public const long kEmptyUs = 30000000, kRoadRecheckUs = 10000000;
        public const float kTransitCrossM = 60f;
        long mEmptySinceUs = -1, mRoadAtUs = -1;
        bool mRoad;

        // The road answer of this settled view is asked again after kRoadRecheckUs or when the view moved.
        public bool RoadDue(bool settled, long nowUs) { return settled && (mRoadAtUs < 0 || nowUs - mRoadAtUs >= kRoadRecheckUs || nowUs < mRoadAtUs); }
        public void Road(bool road, long nowUs) { mRoad = road; mRoadAtUs = nowUs; }
        public void ViewMoved() { mRoadAtUs = -1; mRoad = false; mEmptySinceUs = -1; }
        // City world (fact 3, PR #3 Reads 3 and 4, follow-up and round 3): EA's traffic manager starts its driverless taxis only
        // when Late Night (EP3) is installed and the current world type is Downtown; no named list of worlds.
        // mutant: ["city: any world with the pack", "ep3 && downtown", "ep3"]
        // mutant: ["city: Downtown without the pack", "ep3 && downtown", "downtown"]
        public static bool CityWorld(bool ep3, bool downtown) { return ep3 && downtown; }

        // One sample: true once a settled view with a road has had no car on screen for kEmptyUs; the clock then starts again,
        // so one trigger per 30 s at most.
        // mutant: ["cars: a car does not reset", "carsOnScreen > 0", "false"]
        // mutant: ["cars: retrigger at once", "            mEmptySinceUs = nowUs;", ""]
        public bool CarTick(bool settled, int carsOnScreen, long nowUs)
        {
            if (!settled || !mRoad || carsOnScreen > 0) { mEmptySinceUs = -1; return false; }
            if (mEmptySinceUs < 0 || nowUs < mEmptySinceUs) { mEmptySinceUs = nowUs; return false; }
            if (nowUs - mEmptySinceUs < kEmptyUs) return false;
            mEmptySinceUs = nowUs;
            return true;
        }

        // Other worlds: a far Sim in transit whose straight line home -> destination passes the view centre within kTransitCrossM.
        public static bool TransitCrosses(float hx, float hz, float lx, float lz, float cx, float cz) { return SegDist(hx, hz, lx, lz, cx, cz) <= kTransitCrossM; }

        // ---- counters (FarWalk.cs mirrors K to slots kFwkSlots + i)
        public const int Checks = 0, Enough = 1, Capped = 2, NoLot = 3, NoSpot = 4, NoCand = 5, Made = 6, Push = 7, PushNo = 8,
            Arrived = 9, Timeout = 10, Gone = 11, Player = 12, Errors = 13, MadeOnScreen = 14, Live = 15,
            CChecks = 16, CRoad = 17, CCarsSeen = 18, CTrigger = 19, CNoSteer = 20, CTransit = 21, CTransitPush = 22, CNoTransit = 23, kK = 24;
        public static readonly string[] kName = { "checks", "enough", "capped", "nolot", "nospot", "nocand", "made", "push", "pushno",
            "arrived", "timeout", "gone", "player", "errors", "made-onscreen", "live",
            "car-checks", "road", "cars-seen", "trigger", "no-steer", "transit", "transit-push", "no-transit" };
        public readonly long[] K = new long[kK];

        public string Line(string head, int from, int to)
        {
            string s = head;
            for (int i = from; i < to; i++) s += " " + kName[i] + "=" + K[i];
            return s;
        }

        public void Clear() { for (int i = 0; i < kK; i++) K[i] = 0; mEmptySinceUs = -1; mRoadAtUs = -1; mRoad = false; }
    }
}
