namespace Ts3Fixes
{
    // Game-independent wait rules of the loophunt freeze fixes (docs/958 §7). Self-check: tools/selftest/loophunt.
    // Each rule decides one turn of a wait loop EA wrote without an exit; the Ea* rules model EA's loop for the self-check.
    //   hhcreatecap  (HhCreateCap.cs):   a Create*Household waiter. Done when the household exists; it takes over (creates the
    //                                    household itself) when the creating flag was cleared without a household (a creator
    //                                    that threw, with the fix's finally) or after cap yields.
    //   cleanpetwait (CleanPetWait.cs):  Counter.Clean waiting for a shooed pet's JumpOffObject. Done when the jump-off left the
    //                                    pet's queue; stops on a cancel of the cleaning Sim or after cap sim ticks.
    //   babywaitcap  (BabyWaitCap.cs):   Hospital.CreateBabyWith.AfterExitingRabbitHole waiting for the partner to leave the
    //                                    rabbit hole. Done when the partner is out; gone when the partner Sim no longer exists
    //                                    (EA throws there); stops on a cancel or after cap sim ticks.
    //   siblingwaitcap (SiblingWaits.cs): the ten sibling waits of docs/958 §7.1 on another Sim's queue, posture or current
    //                                    interaction. Done when EA's condition is false; gone when the waited Sim no longer
    //                                    exists (EA throws or waits forever); self when the wait runs on the waited Sim's own
    //                                    task (its queue cannot move while it waits: a deadlock); stops on a cancel of the
    //                                    waiting Sim or after cap sim ticks.
    public static class LoopExitCore
    {
        public const int kWait = 0;      // sleep one more turn
        public const int kDone = 1;      // EA's exit condition is met: continue as EA does
        public const int kCancel = 2;    // the waiting Sim was cancelled
        public const int kCap = 3;       // waited cap turns or ticks
        public const int kGone = 4;      // the Sim waited for no longer exists
        public const int kTakeOver = 5;  // hhcreatecap: nobody is creating the household any more, create it here
        public const int kThrow = 6;     // Ea* models: EA throws (NullReferenceException) here
        public const int kSelf = 7;      // siblingwaitcap: the wait runs on the waited Sim's own task

        public static int HhWait(bool fieldSet, bool flagSet, long n, long cap)
        {
            if (fieldSet) return kDone;
            if (!flagSet || n >= cap) return kTakeOver;
            return kWait;
        }
        public static int EaHhWait(bool fieldSet, bool flagSet) { return fieldSet ? kDone : kWait; }

        public static int PetWait(bool jumpQueued, bool canceled, long waited, long cap)
        {
            if (!jumpQueued) return kDone;
            if (canceled) return kCancel;
            if (waited >= cap) return kCap;
            return kWait;
        }
        public static int EaPetWait(bool jumpQueued, bool canceled) { return jumpQueued ? kWait : kDone; }

        public static int PartnerWait(bool partnerGone, bool inRabbitHole, bool canceled, long waited, long cap)
        {
            if (partnerGone) return kGone;
            if (!inRabbitHole) return kDone;
            if (canceled) return kCancel;
            if (waited >= cap) return kCap;
            return kWait;
        }
        public static int EaPartnerWait(bool partnerGone, bool inRabbitHole, bool canceled)
        {
            if (partnerGone) return kThrow;
            return inRabbitHole ? kWait : kDone;
        }

        public static int SimWait(bool held, bool gone, bool self, bool canceled, long waited, long cap)
        {
            if (gone) return kGone;
            if (!held) return kDone;
            if (self) return kSelf;
            if (canceled) return kCancel;
            if (waited >= cap) return kCap;
            return kWait;
        }
        public static int EaSimWait(bool held, bool gone, bool self, bool canceled)
        {
            if (gone) return kThrow;
            return held ? kWait : kDone;
        }

        // Playpen take-out's outer loop: EA re-runs CancelAllInteractions while the queue is not empty with no yield when
        // nothing is current (a hard spin). The fix allows kSpinPasses passes without a yield (EA's every ending case that
        // needs fewer passes is unchanged), then yields between passes and counts them toward the cap.
        public const int kSpinPasses = 100;
        public static bool SpinYield(int pass) { return pass >= kSpinPasses; }
    }
}
