using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // bathwaitfamily (docs/12628), ON by default (our own bug). No tuning change, no game method hooked.
    // familybath lets a household member use the toilet while someone of the family showers or bathes. bathroomwait's own search (BwFree) asks that
    // rule; the search it uses when the facility planner is on (FpBwPick, the default) did not: the Sim stayed waiting for a toilet it may use.
    public static partial class Fixes
    {
        const int kBwfWould = 121090;  // toilets held back although the family rule opens them (off) / free (on) / errors

        static void ApplyBathWaitFamily()
        {
            AppliedLog().Add("bathwaitfamily: a Sim who has to pee does not wait for a family member's shower (docs/12628)");
        }

        // may s not go to o because of another Sim's privacy?
        static bool BwfLocked(Lot home, Sim s, GameObject o)
        {
            if (!home.RoomLockedByPrivacy(s, o.RoomId)) return false;
            if (!FbOpenFor(s, o, false)) return true;
            bool on = ShortcutOn("bathwaitfamily");
            PatchCounters()[on ? kBwfWould + 1 : kBwfWould]++;
            return !on;
        }

        // the one the Sim is sent to: the family rule gets to know that it comes, as in BwFree
        static GameObject BwfGo(Lot home, Sim s, GameObject best)
        {
            if (best != null && ShortcutOn("bathwaitfamily") && home.RoomLockedByPrivacy(s, best.RoomId) && !FbOpenFor(s, best, true)) return null;
            return best;
        }
    }
}
