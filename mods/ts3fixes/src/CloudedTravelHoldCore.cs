// node tools/harness/gate-check.ts --run-mutants mods/ts3fixes/src/CloudedTravelHoldCore.cs --check "node tools/selftest/travelhold/run.ts"
// mutant: ["progress does not reset the tries", "{ mBest = left; mDry = 0; return kAgain; }", "{ mBest = left; return ++mDry >= kDryTries ? kStuck : kAgain; }"]
// mutant: ["a stuck lot is waited for without end", "return ++mDry >= kDryTries ? kStuck : kAgain;", "return kAgain;"]
// mutant: ["an unknown count is progress", "left >= 0 && left < mBest", "left < mBest"]
// mutant: ["a settled attempt waits on", "if (ok) return kGo;", ""]
namespace Ts3Fixes
{
    // docs/handoff/travel-save-hold-1213.md: how long a trip or town move is held for lots that are still out. No time limit: the number
    // of missing lots can only fall a finite number of times, and kDryTries attempts in a row without a fall end the hold.
    public sealed class CloudedTravelHoldCore
    {
        public const int kDryTries = 3, kGo = 0, kAgain = 1, kStuck = 2;
        int mBest = int.MaxValue, mDry;

        // after one attempt: ok = nothing is missing; left = lots still out or short, -1 = unknown
        public int Step(bool ok, int left)
        {
            if (ok) return kGo;
            if (left >= 0 && left < mBest) { mBest = left; mDry = 0; return kAgain; }
            return ++mDry >= kDryTries ? kStuck : kAgain;
        }
    }
}
