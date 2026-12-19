using System;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // moveinrejectonce / moveinrejectoncehh (docs/2166): when an NPC asks the active Sim to move in and the player says
    // no, EA's NPCAskToMoveIn.Run calls SocialComponent.OnMoveInRequestRejected in the "no" branch and then again in the
    // "households still differ" test right after it, with no yield between [verified, ilspycmd]. Each call takes
    // MovingSituation.kRelationshipHitForRejectedMoveIn (-10) off the NPC's liking for the active Sim, so one "no" costs
    // -20. The second test is EA's catch for a "yes" that did not move anyone (moving already in progress, Move dialog
    // cancelled); it was not meant to repeat the "no".
    // Fix: a call for the same Sim in the same sim tick as the one before it is skipped (the day stamp it would write is
    // the same). Every other call is EA's. Swapped only when kMoveInRejectOnce is True at load; acts with
    // moveinrejectonce and moveinrejectoncehh both on (the active Sim's relationship), counts "would" otherwise.
    // Counters: [11200] repeat hits skipped, [11201] repeats seen with the switches off, [11202] errors
    // (11203-11209 spare; block 11200-11249, fixes-11200).
    public static partial class Fixes
    {
        static SocialComponent sMirLast;
        static long sMirLastTick = -1;

        static void ApplyMoveInRejectOnce()
        {
            if (!Instantiator.kMoveInRejectOnce) return;
            Patch(typeof(SocialComponent), "OnMoveInRequestRejected", typeof(MirHook), "RejHook", "RejOrig");
        }

        public class MirHook
        {
            public void RejHook()
            {
                int d = MirCore.Ea;
                try
                {
                    SocialComponent me = (object)this as SocialComponent;
                    long now = SimClock.CurrentTicks;
                    d = MirCore.Decide(ShortcutOn("moveinrejectonce"), ShortcutOn("moveinrejectoncehh"), me != null && me == sMirLast, now == sMirLastTick);
                    sMirLast = me;
                    sMirLastTick = now;
                    if (d == MirCore.Would) PatchCounters()[11201]++;
                }
                catch (Exception) { PatchCounters()[11202]++; d = MirCore.Ea; }
                if (d == MirCore.Skip) { PatchCounters()[11200]++; return; }
                RejOrig();
            }
            public void RejOrig() { }  // receives SocialComponent.OnMoveInRequestRejected's original body
        }
    }
}
