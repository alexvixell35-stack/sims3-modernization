// node tools/harness/gate-check.ts --run-mutants mods/ts3fixes/src/CloudedTravelHoldCore.cs --check "node tools/selftest/travelhold/run.ts"
// mutant: ["progress does not reset the tries","{ mAny = true; mBest = left; mDry = 0; return kAgain; }","{ mAny = true; mBest = left; return ++mDry >= kDryTries ? kStuck : kAgain; }"]
// mutant: ["a stuck lot is waited for without end", "return ++mDry >= kDryTries ? kStuck : kAgain;", "return kAgain;"]
// mutant: ["an unknown count is progress","left >= 0 && (!mAny || left < mBest)","(!mAny || left < mBest)"]
// mutant: ["a settled attempt waits on", "if (ok) return kGo;", ""]
namespace Ts3Fixes
{
    // docs/handoff/travel-save-hold-1213.md: how long a trip or town move is held for lots that are still out. No time limit: the number
    // of missing lots can only fall a finite number of times, and kDryTries attempts in a row without a fall end the hold.
    public struct CloudedTravelHoldCore   // a struct: the holding frame can be saved asleep
    {
        public const int kDryTries = 1, kGo = 0, kAgain = 1, kStuck = 2;   // a stuck lot: one attempt and one retry
        public const int kRetryGapUs = 200000;
        int mBest, mDry; bool mAny;

        // after one attempt: ok = nothing is missing; left = lots still out or short, -1 = unknown
        public int Step(bool ok, int left)
        {
            if (ok) return kGo;
            if (left >= 0 && (!mAny || left < mBest)) { mAny = true; mBest = left; mDry = 0; return kAgain; }
            return ++mDry >= kDryTries ? kStuck : kAgain;
        }
    }

    // the travel cost of an outbound trip whose Sim waits in our hold. EA takes it before the boarding check and gives it back when the
    // check says no; a Sim reset or destroyed while it waits never gets there. Each method returns what to pay the household now.
    public sealed class CloudedTravelFare
    {
        public const int kIdleYields = 100;
        readonly int mCost;
        int mBeat, mSeen, mIdle;
        bool mDone, mBack;   // mBack: we paid it back

        public CloudedTravelFare(int cost) { mCost = cost; }
        public void Beat() { mBeat++; }   // the waiting Sim is alive
        public bool Over { get { return mDone || mBack; } }
        public bool Gone { get { return mBack && !mDone; } }   // no beat any more while the boarding check was open

        // the watcher, once per yield
        public int Watch()
        {
            if (Over) return 0;
            if (mBeat != mSeen) { mSeen = mBeat; mIdle = 0; return 0; }
            if (++mIdle < kIdleYields) return 0;
            mBack = true;
            return mCost;
        }

        // the boarding check is over. returned = EA's code runs on and refunds a refusal itself: a refund of ours is taken back
        public int End(bool returned)
        {
            if (mDone) return 0;
            mDone = true;
            if (returned) return mBack ? -mCost : 0;
            if (mBack) return 0;
            mBack = true;
            return mCost;
        }
    }
}
