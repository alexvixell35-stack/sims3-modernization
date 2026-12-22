using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // voodoosleepwait (tuning kVoodooSleepWait, ON by default, stuck fix; docs/2201). Extends voodoobindwait (docs/500,
    // EaBugs500.cs E500BindHook): same hook, no second swap.
    //
    // [verified, decompiled Sims3StoreObjects VoodooDoll] The store voodoo doll's Bind / Rebind (VoodooDoll+Bind, private)
    // waits in RunFromInventory for the picked Sim to wake before it queues the bind social: Simulator.Sleep(0) and
    // Actor.LoopIdle() while the picked Sim IsSleeping, with no exit-reason test and no time limit. voodoobindwait (ON)
    // already ends that wait on ExitReason.Canceled (UserCanceled, CanceledByScript, CancelledByPosture) or a destroyed
    // sleeper. Left open: any other exit reason of the caster (HigherPriorityNext from a pushed interaction, an
    // InterruptionRequested, a PriorityOverride) does not end it, and nothing bounds it: the caster stands until the victim
    // wakes, a whole night.
    // Fix: the wait also ends on any exit reason of the caster and after kVoodooSleepWaitMinutes sim-minutes (ours, not an
    // EA value); the interaction then ends with EA's own failure return (false, as the method's other early outs). A
    // victim that wakes in time goes on into EA's body, whose loop then passes at once. With voodoobindwait off and this
    // switch on, the hook runs the same wait with this rule alone (which also ends on a cancel and a destroyed victim).
    //
    // Counters: [29648] would (switch off: a Bind on a sleeping Sim this rule would end, once per wait), [29649] waits
    // ended by an exit reason voodoobindwait does not test (or by a cancel / gone victim with voodoobindwait off),
    // [29650] waits ended at the cap, [29651] errors. 29652-29655 spare. Check: VoodooSleepWaitChecks.cs.
    public static partial class Fixes
    {
        const int kVswWould = 29648, kVswExit = 29649, kVswCap = 29650, kVswErrors = 29651;
        internal const int kVswGo = 0, kVswEndExit = 1, kVswEndCap = 2;

        // Pure (also used by the check): one look of the wait for a still sleeping victim.
        internal static int VswStep(bool gone, bool exitReason, float minutes, float cap)
        {
            if (gone || exitReason) return kVswEndExit;
            return minutes >= cap ? kVswEndCap : kVswGo;
        }

        // One look from E500BindHook's loop. True = end the Bind now (false to EA's caller). Switch off: counts "would" once.
        static bool VswEnd(Sim actor, Sim sleeper, float start, bool on, ref bool counted)
        {
            try
            {
                int step = VswStep(sleeper.HasBeenDestroyed, actor.HasExitReason(), SimClock.ElapsedTime(TimeUnit.Minutes) - start, Instantiator.kVoodooSleepWaitMinutes);
                if (step == kVswGo) return false;
                int[] c = PatchCounters();
                if (!on)
                {
                    if (!counted) { counted = true; c[kVswWould]++; }
                    return false;
                }
                c[step == kVswEndCap ? kVswCap : kVswExit]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (System.Exception) { PatchCounters()[kVswErrors]++; return false; }
        }
    }
}
