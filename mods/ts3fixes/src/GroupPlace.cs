using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Situations;

namespace Ts3Fixes
{
    // groupcentre (docs/12656), ON by default (EA bug). No tuning change, nothing new in a save.
    // A Sim joins a talk and there is no room for the bigger circle: the Sim who was spoken to walks to a free spot and EA places the circle again round
    // the spot he walked to; everybody, he too, steps onto it. EA asks for the places in the order [that Sim, the others] but hands them out in the order of the
    // talk. Unless that Sim is first there, he and those before him get each other's places and cross over. Here: that Sim goes first in the list.
    // Not covered: the engine's own second try inside one search (0x827430) answers with the two lists swapped, and the script can't tell. After such a try round
    // that Sim the members before him were right by luck with EA's order and are wrong with ours. The counters below count the order of the list, not right places.
    // The list is EA's own fresh copy (CalcSocialPlacement); the order of the talk itself is not touched.
    public static partial class Fixes
    {
        const int kGpc = 121340;  // answers read in the wrong order (off) / in the right order (on) / unused, always 0 / first placements / of them without room / second placements / of them with room

        static void ApplyGroupPlace()
        {
            Patch(typeof(SocialGroupInteractionSituation), "CalculateGroupPlacementInteractions", new Type[] { typeof(List<Sim>), typeof(Sim) }, typeof(GpcHook), "PlaceHook", "PlaceOrig");
        }

        // The centre goes first, the others keep their order: the order EA sends to the engine. A centre who is not in the list stays out, EA then gives up by itself.
        internal static void GpcFirst(List<Sim> sims, int at)
        {
            Sim centre = sims[at];
            sims.RemoveAt(at);
            sims.Insert(0, centre);
        }

        public class GpcHook
        {
            public bool PlaceHook(List<Sim> sims, Sim centre)
            {
                int[] c = PatchCounters();
                if (centre == null)
                {
                    c[kGpc + 3]++;
                    if (PlaceOrig(sims, null)) return true;
                    c[kGpc + 4]++;
                    return false;
                }
                c[kGpc + 5]++;
                int at = sims.IndexOf(centre);
                bool on = at > 0 && ShortcutOn("groupcentre");
                if (on) GpcFirst(sims, at);
                if (!PlaceOrig(sims, centre)) return false;
                c[kGpc + 6]++;
                if (at > 0) c[on ? kGpc + 1 : kGpc]++;
                return true;
            }
            public bool PlaceOrig(List<Sim> sims, Sim centre) { return false; } // receives SocialGroupInteractionSituation.CalculateGroupPlacementInteractions
        }
    }
}
