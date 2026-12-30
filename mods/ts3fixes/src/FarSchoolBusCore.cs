using System.Collections.Generic;

namespace Ts3Fixes
{
    // Pure rules of farschoolbus (F9 school bus run, option A: an ambient bus; FarSchoolBus.cs), design
    // docs/handoff/farsim-liveness-design-1218.md section F9. No game types: tools/selftest/farschoolbus compiles it with plain csc.
    // Hours of the day as floats (0-24), positions in metres (x, z), real time in microseconds, all passed in.
    // EA facts (PR #3 Read 4 and its follow-ups): EA's school bus only ever runs for the active household (riders from the
    // household only, no riders = no bus); NPC children go to school without a bus; a carpool bus waits up to
    // CarpoolManager.kExtraMinutesToWait (45 sim min in play) for boarders. So our bus is an addition, never a household bus.
    public sealed class FarSchoolBusCore
    {
        // ---- when: the hour before school and the hour after it, on a school day
        public const int WNone = 0, WMorning = 1, WAfternoon = 2;
        public const float kLeadH = 1f, kAfterH = 1f;

        // mutant: ["window: odd hours accepted", "if (startH < 0f || finishH <= startH) return WNone;", ""]
        // mutant: ["window: morning open at the start", "h >= startH - kLeadH && h < startH", "h >= startH - kLeadH && h <= startH"]
        // mutant: ["window: afternoon never ends", "h >= finishH && h < finishH + kAfterH", "h >= finishH"]
        public static int Window(float h, float startH, float finishH)
        {
            if (startH < 0f || finishH <= startH) return WNone;   // unknown or odd hours: no bus
            if (h >= startH - kLeadH && h < startH) return WMorning;
            if (h >= finishH && h < finishH + kAfterH) return WAfternoon;
            return WNone;
        }

        // The school's days hold today (EA's DaysOfWeek flags), EA's calendar has no holiday today, not on vacation.
        // mutant: ["day: weekend allowed", "(daysMask & todayBit) != 0 && ", ""]
        // mutant: ["day: holiday allowed", " && !holiday", ""]
        public static bool SchoolDay(int daysMask, int todayBit, bool holiday, bool vacation)
        {
            return (daysMask & todayBit) != 0 && !holiday && !vacation;
        }

        // ---- the household's own bus (CarpoolManager's, EA's path, never touched)
        // Due: the household has a scheduled school carpool and now is near that school's hours: from kHhLeadH before the start
        // to the start plus EA's extra wait (morning), from the finish minus that wait to kHhLeadH after it plus the wait
        // (afternoon). EA's pick-up hour itself is not read [guess: kHhLeadH covers it].
        public const float kHhLeadH = 2f;
        // mutant: ["due: morning bus ignored", "if (morningBus && h >= startH - kHhLeadH && h < startH + extraH) return true;", ""]
        // mutant: ["due: afternoon bus ignored", "return afternoonBus && h >= finishH - extraH && h < finishH + kHhLeadH + extraH;", "return false;"]
        public static bool HhDue(float h, float startH, float finishH, float extraH, bool morningBus, bool afternoonBus)
        {
            if (morningBus && h >= startH - kHhLeadH && h < startH + extraH) return true;
            return afternoonBus && h >= finishH - extraH && h < finishH + kHhLeadH + extraH;
        }

        // No bus of ours while one of EA's carpools is on the road, or while a household bus is due and fewer distinct EA
        // carpools than due ones have come this half day (one that came and went is done).
        // mutant: ["block: carpool on the road ignored", "return onRoad || ", "return "]
        // mutant: ["block: due ignored", "seenCount < dueCount", "false"]
        public static bool HhBlock(bool onRoad, int dueCount, int seenCount)
        {
            return onRoad || seenCount < dueCount;
        }

        // ---- where: the bus starts at an unseen road point on the far side of the view from the school, so that the
        // straight line start -> school passes the view centre (shortcut: EA's car route follows the roads and may bend away).
        public const float kStartMinM = 80f, kStartMaxM = 220f, kCrossM = 40f, kRouteMaxM = 700f, kRoadAskM = 40f;
        public const int kProbes = 6;

        public static bool SchoolInReach(float cx, float cz, float sx, float sz) { return Dist(cx, cz, sx, sz) <= kRouteMaxM - kStartMinM; }

        // Probe i (0 .. kProbes-1): beyond the view centre on the far side from the school, 110 or 170 m out, straight or 30
        // degrees off. EA's road query (kRoadAskM) finds the road point near it.
        public static void Probe(int i, float cx, float cz, float sx, float sz, out float px, out float pz)
        {
            float ux = cx - sx, uz = cz - sz, d = (float)System.Math.Sqrt(ux * ux + uz * uz);
            if (d < 0.01f) { ux = 1f; uz = 0f; } else { ux /= d; uz /= d; }
            float r = i % 2 == 0 ? 110f : 170f;
            double a = i < 2 ? 0 : (i < 4 ? 1 : -1) * 30 * System.Math.PI / 180;
            float c = (float)System.Math.Cos(a), s = (float)System.Math.Sin(a);
            px = cx + (ux * c - uz * s) * r;
            pz = cz + (ux * s + uz * c) * r;
        }

        // mutant: ["start: crossing ignored", " && SegDist(px, pz, sx, sz, cx, cz) <= kCrossM", ""]
        // mutant: ["start: too near allowed", "d >= kStartMinM && ", ""]
        // mutant: ["start: route length ignored", " && route <= kRouteMaxM", ""]
        public static bool StartOk(float px, float pz, float cx, float cz, float sx, float sz)
        {
            float d = Dist(px, pz, cx, cz), route = Dist(px, pz, sx, sz);
            return d >= kStartMinM && d <= kStartMaxM && route <= kRouteMaxM && SegDist(px, pz, sx, sz, cx, cz) <= kCrossM;   // 80 m out and a line within 40 m of the centre: the start is beyond the view from the school
        }

        public static float Dist(float ax, float az, float bx, float bz) { float dx = ax - bx, dz = az - bz; return (float)System.Math.Sqrt(dx * dx + dz * dz); }

        public static float SegDist(float ax, float az, float bx, float bz, float px, float pz)
        {
            float vx = bx - ax, vz = bz - az, l2 = vx * vx + vz * vz;
            float t = l2 < 0.0001f ? 0f : ((px - ax) * vx + (pz - az) * vz) / l2;
            if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
            return Dist(ax + vx * t, az + vz * t, px, pz);
        }

        // ---- whether to send one now: a settled view with a road, a school window on a school day, none of ours, no
        // household block, one run per school window, a failed try is asked again after kRetryUs.
        public const int kRunsPerWindow = 1;
        public const long kRetryUs = 10000000;
        // mutant: ["want: two of ours", "!ours && ", ""]
        // mutant: ["want: household block ignored", "!hhBlock && ", ""]
        // mutant: ["want: weekend", "schoolDay && ", ""]
        // mutant: ["want: no run cap", "runs < kRunsPerWindow", "true"]
        // mutant: ["want: no retry gap", "nowUs - lastTryUs >= kRetryUs", "true"]
        public static bool WantBus(bool settled, bool road, int window, bool schoolDay, bool ours, bool hhBlock, int runs, long nowUs, long lastTryUs)
        {
            return settled && road && window != WNone && schoolDay && !ours && !hhBlock && runs < kRunsPerWindow
                && (lastTryUs < 0 || nowUs < lastTryUs || nowUs - lastTryUs >= kRetryUs);
        }

        // ---- our bus while it lives: the record is memory only (FarSchoolBus.cs), never in a save.
        // Keep, gone (EA released it), remove now (unseen: the drive ended, it ran past kLeaseUs, or EA's carpool is on the
        // road), force (kHardUs, the ceiling of every wait: removed even in view, back to vanilla = no bus).
        public const int AKeep = 0, AGone = 1, ARemove = 2, AForce = 3;
        public const long kLeaseUs = 240000000, kHardUs = 480000000, kStartWaitUs = 15000000;
        // mutant: ["tend: no ceiling", "if (age >= kHardUs) return AForce;", ""]
        // mutant: ["tend: removed in view", "&& !seen", ""]
        // mutant: ["tend: no lease", " || age >= kLeaseUs", ""]
        // mutant: ["tend: household carpool ignored", " || eaCarpool", ""]
        public static int Tend(bool gone, bool driveEnded, bool seen, bool eaCarpool, long startUs, long nowUs)
        {
            if (gone) return AGone;
            long age = nowUs < startUs ? kHardUs : nowUs - startUs;   // a clock that went back counts as over
            if (age >= kHardUs) return AForce;
            if ((driveEnded || age >= kLeaseUs || eaCarpool) && !seen) return ARemove;
            return AKeep;
        }

        // The drive never started: pushed but not running after kStartWaitUs (EA dropped or refused it).
        // mutant: ["start wait: never", "!started && nowUs - pushUs >= kStartWaitUs", "false"]
        public static bool NeverStarted(bool started, long pushUs, long nowUs) { return !started && nowUs - pushUs >= kStartWaitUs; }

        // ---- emptying our bus. EA's exit first; after kGetOutTries passes that left somebody aboard, place() takes each one off; a
        // place that fails leaves that rider aboard (the bus is kept) and the passes go on every kSlowUs. getOut and place never
        // throw (the game side catches). True = nobody is left aboard.
        public const int kGetOutTries = 5;
        public const long kQuickUs = 1000000, kSlowUs = 30000000;
        public static bool EmptyPass<T>(IList<T> riders, System.Predicate<T> aboard, System.Action<T> getOut, System.Predicate<T> place, ref int fails)
        {
            bool left = false;
            // mutant: ["empty: nobody is let out", "if (aboard(s)) getOut(s);", ""]
            // mutant: ["empty: a rider that stayed is not seen", "if (aboard(s)) left = true;", ""]
            foreach (T s in riders) { if (aboard(s)) getOut(s); if (aboard(s)) left = true; }
            if (!left) return true;
            if (fails < kGetOutTries) fails++;
            // mutant: ["empty: placed on the first failure", "if (fails < kGetOutTries) return false;", ""]
            if (fails < kGetOutTries) return false;
            left = false;
            // mutant: ["empty: a failed place still empties", "if (aboard(s) && !place(s)) left = true;", "if (aboard(s)) place(s);"]
            foreach (T s in riders) if (aboard(s) && !place(s)) left = true;   // one that fails does not stop the others
            return !left;
        }

        // A kept bus is asked again: once a second while EA's exit is tried, then slowly. A clock that went back asks now.
        // mutant: ["retry: never slows", "fails < kGetOutTries ? kQuickUs : kSlowUs", "kQuickUs"]
        public static bool RetryDue(int fails, long lastUs, long nowUs)
        {
            return nowUs < lastUs || nowUs - lastUs >= (fails < kGetOutTries ? kQuickUs : kSlowUs);
        }

        // ---- one rider and the bus it sits in; the game side (FarSchoolBus.cs) and the selftest fakes implement it.
        public interface IRider
        {
            bool CarGone { get; }          // the bus object is destroyed
            bool InCar { get; }            // the Sim's parent or posture container is the bus, also a destroyed one
            bool Listed { get; }           // on the bus's driver seat or passenger list
            bool PooledDriver { get; }     // the driver, from EA's pool: EA's exit would destroy it, it goes with the car
            int OtherPassengers { get; }
            bool DriverStays { get; }      // the bus has a driver that is not this Sim and not from EA's pool
            void GetOut();                 // EA's exit
            bool Spot(int at);             // finds and holds a spot: kAtBus, kAtSchool, kAtHome routable; kAtAny anywhere in the world
            void ResetQueue(); void Detach(); void ReleaseRef(); void Move(); void Stand();
            void Placed(int at);
            void NoSpot();
        }
        public const int kAtBus = 0, kAtSchool = 1, kAtHome = 2, kAtAny = 3, kAtLast = kAtAny;
        // mutant: ["place: no last resort", "kAtLast = kAtAny", "kAtLast = kAtHome"]

        // our own driver goes with the car; a foreign or household-scope one is let out like a rider
        // mutant: ["rider: a household driver goes with the car", "!ourDriver || playerSim", "!ourDriver"]
        public static bool DriverIsRider(bool ourDriver, bool playerSim) { return !ourDriver || playerSim; }

        // Aboard comes from the Sim itself, also after the bus is gone: EA's Car.GetOut takes a Sim off the list even when it
        // did not get it out, and a bus emptied that way destroys itself.
        // mutant: ["aboard: the list is not asked", "r.InCar || (!r.CarGone && r.Listed)", "r.InCar"]
        // mutant: ["aboard: a gone bus counts as empty", "r.InCar || (!r.CarGone && r.Listed)", "!r.CarGone && (r.InCar || r.Listed)"]
        public static bool Aboard(IRider r) { return r.InCar || (!r.CarGone && r.Listed); }

        // EA's exit only while the bus outlives it: with no other passenger and no driver staying, EA would release the bus with
        // this Sim possibly still in it, so the Sim is placed by hand instead.
        // mutant: ["let out: a pool driver", "if (r.PooledDriver) return;", ""]
        // mutant: ["let out: the last rider by EA's exit", "r.OtherPassengers == 0 && !r.DriverStays", "false"]
        // mutant: ["let out: a driver that stays is ignored", " && !r.DriverStays", ""]
        public static void LetOut(IRider r)
        {
            if (r.PooledDriver) return;
            if (r.CarGone || (r.OtherPassengers == 0 && !r.DriverStays)) Place(r);
            else r.GetOut();
        }

        // Off the bus by hand. The spot is found first: none = nothing of the Sim is touched. The posture goes last, so a step
        // that throws leaves the Sim counted as aboard. True = off the bus.
        // mutant: ["place: spot check inverted", "while (at <= kAtLast && !r.Spot(at)) at++;", "while (at <= kAtLast && r.Spot(at)) at++;"]
        // mutant: ["place: posture set before the move", "r.Move(); r.Stand();", "r.Stand(); r.Move();"]
        // mutant: ["place: seat reference kept", "if (!r.CarGone) r.ReleaseRef();", ""]
        // mutant: ["place: a gone bus as a spot", "int at = r.CarGone ? kAtSchool : kAtBus;", "int at = kAtBus;"]
        // mutant: ["place: final check always passes", "if (Aboard(r)) return false;", ""]
        public static bool Place(IRider r)
        {
            int at = r.CarGone ? kAtSchool : kAtBus;
            while (at <= kAtLast && !r.Spot(at)) at++;
            if (at > kAtLast) { r.NoSpot(); return false; }
            r.ResetQueue();
            r.Detach();
            if (!r.CarGone) r.ReleaseRef();
            r.Move(); r.Stand();
            if (Aboard(r)) return false;
            r.Placed(at);
            return true;
        }

        // ---- a bus kept at a save has no record after the load. No ride owns a school bus that the carpool manager did not make,
        // that is not the live bus and still has a rider, with no driver or with a pool driver beside a household rider (how a
        // held bus is saved). EA only destroys out-of-world cars on load.
        // mutant: ["adopt: a carpool manager bus", "!managers && ", ""]
        // mutant: ["adopt: the live bus", "!live && ", ""]
        // mutant: ["adopt: a foreign driver", "(noDriver || (pooledDriver && held))", "true"]
        // mutant: ["adopt: a held bus with its driver is lost", "(pooledDriver && held)", "false"]
        // mutant: ["adopt: a pool driver with nobody of the household", "pooledDriver && held", "pooledDriver"]
        // mutant: ["adopt: an empty bus", "riders > 0", "true"]
        public static bool Orphan(bool schoolBus, bool managers, bool live, bool noDriver, bool pooledDriver, bool held, int riders)
        {
            return schoolBus && !managers && !live && (noDriver || (pooledDriver && held)) && riders > 0;
        }

        // A household Sim aboard holds the bus: nothing of it is emptied or destroyed. Unknown scope is not household here.
        // mutant: ["held: nobody holds the bus", "if (household(s) && aboard(s)) return true;", ""]
        // mutant: ["held: an unknown or NPC Sim holds it", "household(s) && aboard(s)", "aboard(s)"]
        // mutant: ["held: a Sim that left holds it", "household(s) && aboard(s)", "household(s)"]
        public static bool Held<T>(IList<T> riders, System.Predicate<T> aboard, System.Predicate<T> household)
        {
            foreach (T s in riders) if (household(s) && aboard(s)) return true;
            return false;
        }

        // ---- what a held bus does (Rodney 2026-12-24, option B): the pool driver stays aboard, the ride goes on after a save or
        // load (HResume), and once it has ended the household Sim gets off by EA's exit (HExit). The exit only with the driver
        // aboard: without one EA destroys the bus as its list empties, also when the Sim did not get out, so it stays parked (HStay).
        public const int HDrive = 0, HResume = 1, HExit = 2, HStay = 3;
        public delegate void Act();
        // mutant: ["held step: EA's exit with no driver", "if (!driverAboard) return HStay;", ""]
        // mutant: ["held step: the ride does not go on", "if (resume) return HResume;", ""]
        // mutant: ["held step: off while driving", "return ended ? HExit : HDrive;", "return HExit;"]
        public static int HeldStep(bool driverAboard, bool resume, bool ended)
        {
            if (!driverAboard) return HStay;
            if (resume) return HResume;
            return ended ? HExit : HDrive;
        }

        // Wall time of one beat that no wait or ceiling counts: all of it while the game is held, else what is over a beat.
        // mutant: ["beat: paused time counts", "held ? gapUs :", "held ? 0 :"]
        public static long NotCounted(long gapUs, bool held) { if (gapUs <= 0) return 0; return held ? gapUs : gapUs > 2 * kQuickUs ? gapUs - 2 * kQuickUs : 0; }

        // A household Sim still aboard at the try'th pass: EA's exit first; EA's reset of the Sim after kGetOutTries, or at once when
        // the bus is gone; after kTellTries the player is told.
        public const int kTellTries = 8;
        // mutant: ["strand: never reset", "return carGone || tries >= kGetOutTries;", "return false;"]
        // mutant: ["strand: a gone bus waits", "carGone || ", ""]
        public static bool ResetDue(bool carGone, int tries) { return carGone || tries >= kGetOutTries; }
        // mutant: ["strand: the player is never told", "tries >= kTellTries", "false"]
        public static bool TellDue(int tries) { return tries >= kTellTries; }

        // EA's exit for every household rider. EA takes a Sim off the list even when it did not get it out, and then queues the
        // bus's release on the driver: while one is still aboard, keepBus() takes that release back. exit and keepBus never throw.
        // True = no household Sim is left aboard.
        // mutant: ["exit: nobody is let out", "if (household(s) && aboard(s)) exit(s);", ""]
        // mutant: ["exit: an NPC is let out as household", "if (household(s) && aboard(s)) exit(s);", "if (aboard(s)) exit(s);"]
        // mutant: ["exit: a failed exit still releases the bus", "keepBus();", ""]
        public static bool ExitHeld<T>(IList<T> riders, System.Predicate<T> aboard, System.Predicate<T> household, System.Action<T> exit, Act keepBus)
        {
            foreach (T s in riders) if (household(s) && aboard(s)) exit(s);
            if (!Held(riders, aboard, household)) return true;
            keepBus();
            return false;
        }

        // A record of which nothing is in the loaded world is an old world's: forgotten, nothing of it touched.
        // mutant: ["old world: a stale record is kept", "if (carHere || driverHere) return false;", "return false;"]
        // mutant: ["old world: a rider of this world is forgotten", "if (here(s)) return false;", ""]
        public static bool OldWorld<T>(bool carHere, bool driverHere, IList<T> riders, System.Predicate<T> here)
        {
            if (carHere || driverHere) return false;
            foreach (T s in riders) if (here(s)) return false;
            return true;
        }

        // ---- per-window and per-half-day state
        long mWinKey = long.MinValue, mHalfKey = long.MinValue, mLastTryUs = -1;
        int mRuns;
        readonly List<ulong> mSeen = new List<ulong>();

        public static long WindowKey(long day, int window) { return day * 4 + window; }
        public static long HalfDayKey(long day, float h) { return day * 2 + (h < 12f ? 0 : 1); }

        // A new school window resets the run count and the retry clock.
        public void AtWindow(long key) { if (key != mWinKey) { mWinKey = key; mRuns = 0; mLastTryUs = -1; } }
        // A new half day forgets the EA carpools seen.
        public void AtHalfDay(long key) { if (key != mHalfKey) { mHalfKey = key; mSeen.Clear(); } }
        public int Runs { get { return mRuns; } }
        public long LastTryUs { get { return mLastTryUs; } }
        public void Tried(long nowUs) { mLastTryUs = nowUs; }
        public void Ran() { mRuns++; }
        // mutant: ["seen: counted twice", "if (mSeen.Contains(id)) return;", ""]
        public void EaCarpoolSeen(ulong id) { if (mSeen.Contains(id)) return; mSeen.Add(id); }
        public int SeenCount { get { return mSeen.Count; } }

        // ---- counters (FarSchoolBus.cs; no counter slots assigned yet: the status line carries them)
        public const int Checks = 0, NoWindow = 1, NotSchoolDay = 2, HhBlocked = 3, NoRoad = 4, NoSchool = 5, NoSpot = 6, CreateNo = 7,
            Made = 8, MadeOnScreen = 9, Player = 10, Pushed = 11, Drive = 12, DriveOk = 13, DriveNo = 14, NeverRan = 15, Seen = 16,
            Gone = 17, Removed = 18, Forced = 19, SaveDrop = 20, SaveDropSeen = 21, OffDrop = 22, Overlap = 23, Errors = 24, Live = 25,
            DriverLeft = 26, kK = 27;
        public static readonly string[] kName = { "checks", "nowindow", "notschoolday", "hhblocked", "noroad", "noschool", "nospot", "createno",
            "made", "made-onscreen", "player", "pushed", "drive", "drive-ok", "drive-no", "never-ran", "seen",
            "gone", "removed", "forced", "savedrop", "savedrop-seen", "offdrop", "overlap", "errors", "live", "driver-left" };
        public readonly long[] K = new long[kK];

        public string Line(string head)
        {
            string s = head;
            for (int i = 0; i < kK; i++) s += " " + kName[i] + "=" + K[i];
            return s;
        }

        public void Clear() { for (int i = 0; i < kK; i++) K[i] = 0; mWinKey = long.MinValue; mHalfKey = long.MinValue; mLastTryUs = -1; mRuns = 0; mSeen.Clear(); }
    }
}
