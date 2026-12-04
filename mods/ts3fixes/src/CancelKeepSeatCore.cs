namespace Ts3Fixes
{
    // Game-independent rule of cancelkeepseat / cancelkeepseathh (CancelKeepSeat.cs, docs/991 §3). Offline checks:
    // tools/selftest/postureseat.
    public static class CancelKeepSeatCore
    {
        public const int kEa = 0;          // not the cancel-branch stand push: EA's AddNext, untouched
        public const int kKeep = 1;        // drop the hidden stand: the Sim stays seated
        public const int kWould = 2;       // would drop, the switch for this Sim's scope is off
        public const int kNeedsOther = 3;  // the next queued action needs another posture (or cannot be read): EA's stand
        public const int kLoose = 4;       // not a settled seat (posture, container or attachment): EA's stand

        public const int kNextNone = 0, kNextSatisfied = 1, kNextOther = 2;

        // window: the push is the hidden standing transition of InteractionQueue.ProcessOneInteraction's CancelExternal
        //         branch (head locked, not yet running, no transition running, the Sim has CancelExternal);
        // seated: the Sim is in a plain sitting posture, attached, its seat not destroyed;
        // next:   the action after the cancelled head: none, satisfied by the current posture, or anything else;
        // player: household or selected Sim (cancelkeepseathh), else cancelkeepseat.
        public static int Decide(bool window, bool seated, int next, bool player, bool onNpc, bool onHh)
        {
            if (!window) return kEa;
            if (!seated) return kLoose;
            if (next != kNextNone && next != kNextSatisfied) return kNeedsOther;
            return (player ? onHh : onNpc) ? kKeep : kWould;
        }
    }
}
