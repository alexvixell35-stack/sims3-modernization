namespace Ts3Fixes
{
    // The rules of the walk-style hand-over (WalkHand.cs, docs/1016 §15). Pure: no game types, no clock.
    // GoHome.Run and GoToVirtualHomeInternal.Run request a walk style on the Sim and never release it; GoHomeHook (gohomewalk) and
    // VirtualHomeHook (vhomewalk) release it in their finally. A save that leaves the hook frame out (savestackmap) loses that
    // finally once. So, at the start of a save with savestackmap on, the one request EA's Run added moves onto the running
    // interaction itself (InteractionInstance.RequestWalkStyle: its helper, which EA's Cleanup releases), and the Sim-level
    // request is taken back: the count stays the same, only the holder changes. From then on EA's Cleanup releases it, and the
    // finally sees "handed" and does nothing. A stack under either hook is written without the frame only when that hand-over
    // is done (or the Run requested nothing).
    public static class WalkHandCore
    {
        // At a save start: move the request? before = the count the hook read before EA's Run (< 0: its finally releases nothing);
        // count = the count now; running = the Sim's running interaction is that Run's; styleSet = a walk style other than
        // AutoSelect; held = that interaction's helper already holds the style (handed earlier); on = the release is wanted;
        // household = a household, selected or unknown-scope Sim (IsPlayerSim): never handed, its request stays where EA put it
        // and its stack keeps the old rule (held), project rule "household Sims stay as they are" (EA laptop, 2026-12-15).
        public static bool Hand(int before, int count, bool running, bool styleSet, bool held, bool on, bool household)
        {
            if (household) return false;
            if (!on || !styleSet || !running || held) return false;
            if (before < 0) return false;  // the finally would release nothing: leave EA's request where it is
            return count > before;          // EA's Run has made its request; before that there is nothing to move
        }

        // savestackmap: a stack under GoHomeHook / VirtualHomeHook may lose the hook frame only when nothing is left for its
        // finally: no walk style was asked for, or the request already sits on the interaction (handed).
        public static bool MapFree(bool styleSet, bool held)
        {
            return !styleSet || held;
        }

        // The hook's finally: the interaction holds the request (handed in this session, or found on it after a load), so
        // EA's Cleanup releases it; releasing here as well would take back a second request.
        public static bool LeaveToCleanup(bool handedHere, bool held)
        {
            return handedHere || held;
        }
    }
}
// mutant: ["hand with the switch off","if (!on || !styleSet || !running || held) return false;","if (!styleSet || !running || held) return false;"]
// mutant: ["hand with no style","if (!on || !styleSet || !running || held) return false;","if (!on || !running || held) return false;"]
// mutant: ["hand when another interaction runs","if (!on || !styleSet || !running || held) return false;","if (!on || !styleSet || held) return false;"]
// mutant: ["hand twice","if (!on || !styleSet || !running || held) return false;","if (!on || !styleSet || !running) return false;"]
// mutant: ["hand without a before","if (before < 0) return false;","if (before < -1) return false;"]
// mutant: ["hand before EA's request","return count > before;","return count >= before;"]
// mutant: ["map with a pending release","return !styleSet || held;","return true;"]
// mutant: ["map refuses a handed request","return !styleSet || held;","return !styleSet;"]
// mutant: ["map refuses a Run without style","return !styleSet || held;","return held;"]
// mutant: ["finally ignores the hand of this session","return handedHere || held;","return held;"]
// mutant: ["finally ignores the hand found after a load","return handedHere || held;","return handedHere;"]
// mutant: ["household Sim handed","if (household) return false;",""]
