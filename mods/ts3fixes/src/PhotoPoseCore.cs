namespace Ts3Fixes
{
    // Game-independent rules of photopose (PhotoPose.cs, docs/2086). Self-check: tools/selftest/photopose.
    public static class PhotoPoseCore
    {
        // Pose for Photo joining Sims who already pose for the same photographer. EA builds that route with the other
        // poser's CreateRoute (planned from where that Sim stands) and has the joining Sim walk it.
        // 0 = EA's Run (nobody else poses: EA's code has no route there), 1 = our Run with the joining Sim's own route,
        // 2 = would (switch off, counted only).
        public const int kEa = 0, kOwnRoute = 1, kWould = 2;
        // mutant: ["alone rerouted","!otherPoser) return kEa","false) return kEa"]
        // mutant: ["off reroutes","!on) return kWould","false) return kWould"]
        public static int DecideJoin(bool otherPoser, bool on)
        {
            if (!otherPoser) return kEa;
            if (!on) return kWould;
            return kOwnRoute;
        }

        // Pose.LoopDel each tick. EA counts mCountdown down (idle 1-5 sim-min, a pose its PoseData time) but advances the
        // state on every tick anyway. countdownLeft = mCountdown minus this tick's delta.
        // 0 = EA's LoopDel (advance), 1 = hold (count down, keep EA's exit and facing checks), 2 = would hold (switch off).
        public const int kAdvance = 0, kHold = 1, kWouldHold = 2;
        // mutant: ["hold at zero","countdownLeft <= 0f","countdownLeft < 0f"]
        // mutant: ["off holds","!on) return kWouldHold","false) return kWouldHold"]
        public static int DecideTick(float countdownLeft, bool on)
        {
            if (countdownLeft <= 0f) return kAdvance;
            if (!on) return kWouldHold;
            return kHold;
        }
    }
}
