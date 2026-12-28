using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // burnunseen (tuning kBurnUnseen, docs/2978): EA lets nobody die by fire where no Sim of the player is. BuffOnFire.OnTimeout then only notes
    // that the time is up, and OnRemoval sets the same Sim on fire again for one more minute, and so on: the NPC runs around burning until the
    // session ends and lights new fires on the lot. When the time of such an NPC is up the fire goes out now, and the panic ends
    // with it. A Sim who can die there and then, and every Sim of the player, is left to EA.
    public static partial class Fixes
    {
        static int sBuEnded;

        static void ApplyBurnUnseen() { Patch(typeof(BuffOnFire), "OnTimeout", typeof(BurnUnseenHook), "TimeoutHook", "TimeoutOrig"); }

        public class BurnUnseenHook
        {
            public void TimeoutHook(BuffManager bm, BuffInstance bi, Buff.OnTimeoutReasons reason)
            {
                Sim s = bm.Actor;
                bool unseen = ShortcutOn("burnunseen") && s.IsNPC && !s.CanBeKilled();  // asked first: a Sim that EA just killed cannot be killed either
                TimeoutOrig(bm, bi, reason);
                BuffOnFire.BuffInstanceOnFire f = unseen ? bi as BuffOnFire.BuffInstanceOnFire : null;
                if (f == null || !f.TimeoutOccurred) return;
                f.TimeoutOccurred = false;
                if (++sBuEnded <= 20) DiagLine("burnunseen: the fire of an NPC that nobody sees ended, " + sBuEnded);
            }
            public void TimeoutOrig(BuffManager bm, BuffInstance bi, Buff.OnTimeoutReasons reason) { } // receives BuffOnFire.OnTimeout's original header
        }
    }
}
