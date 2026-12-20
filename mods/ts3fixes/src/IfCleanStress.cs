using System;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;

namespace Ts3Fixes
{
    // ifcleanstress (tuning kIfCleanStress, off by default; docs/2265). EA bug fix, Generations imaginary friend.
    //
    // OccultImaginaryFriend+ImaginaryFriendCleanHouse.Run [verified, decompiled + ilspycmd] picks the best BeMaid action on
    // the lot (or mop puddles / burnt tiles), pushes it as a continuation and, when that push worked, adds a new
    // ImaginaryFriendCleanHouse to its own queue: one cleaning chain with no end but "nothing left to clean". The class
    // has a private ExitDueToStress() (tradeoff StressExit and Motives.StressExitCheck, then ExitReason.MoodFailure) that
    // nothing calls: dead code. Its sibling NeatTraitCleanHouse (TraitFunctions) runs the same check on each chained run
    // (mCheckStressFunExits). So the friend cleans on through hunger, fun and social distress, and a BeMaid pick that keeps
    // failing re-queues the chain again and again.
    // Fix: on a chained run (EA re-adds it cancellable by the player; the first run from the social is not), EA's own
    // ExitDueToStress runs first and, when it fires, Run returns false as NeatTraitCleanHouse does. The first run and
    // everything else stay EA's. Household-visible only as an earlier end of a cleaning chain, so no hh variant.
    // Swapped only when the switch is True at load. Counters: [12480] chains stopped by the stress exit, [12481] chained
    // runs that would have stopped with the switch off, [12482] errors (EA's run kept). Check: tools/selftest/ifcleanstress.
    public static partial class Fixes
    {
        static readonly MethodInfo sIfStress = typeof(OccultImaginaryFriend.ImaginaryFriendCleanHouse).GetMethod("ExitDueToStress", BindingFlags.Instance | BindingFlags.NonPublic);

        static void ApplyIfCleanStress()
        {
            if (Instantiator.kIfCleanStress && sIfStress != null)
                Patch(typeof(OccultImaginaryFriend.ImaginaryFriendCleanHouse), "Run", Type.EmptyTypes, typeof(IfCleanStressHook), "RunHook", "RunOrig");
        }

        public class IfCleanStressHook
        {
            public bool RunHook()
            {
                object self = this;
                try
                {
                    InteractionInstance ii = (InteractionInstance)self;
                    bool on = ShortcutOn("ifcleanstress");
                    bool chained = ii.CancellableByPlayer;
                    if (IfCleanStressCore.CheckStress(on, chained))
                    {
                        if ((bool)sIfStress.Invoke(self, null)) { PatchCounters()[12480]++; return false; }
                    }
                    else if (chained)
                    {
                        Tradeoff t = ii.InteractionObjectPair.Tuning.mTradeoff;
                        bool stressed = t.StressExit && ii.InstanceActor.Motives.StressExitCheck();
                        if (IfCleanStressCore.Outcome(on, chained, stressed) == 2) PatchCounters()[12481]++;
                    }
                }
                catch (Exception) { PatchCounters()[12482]++; }
                return RunOrig();
            }
            public bool RunOrig() { return false; } // OccultImaginaryFriend+ImaginaryFriendCleanHouse.Run
        }
    }
}
