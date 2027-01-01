using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // talkheadstuck (docs/12672), ON by default: see OverlayStuck.cs, whose hook calls ThsBefore before EA's code.
    public static partial class Fixes
    {
        const int kThs = 121760;  // talks that kept the head (off) / put right (on) / errors

        // The head is marked, but no running overlay is one that uses the head. An overlay that claims the arms while they are not marked runs no more: a reset
        // gave the parts back and left it in the list.
        static bool ThsHeadOrphan(OverlayComponent oc)
        {
            int used = Convert.ToInt32(sRovPartsAw.GetValue(oc));
            if ((used & kOvsHead) == 0) return false;
            List<OverlayInstance> all = sOvsActive.GetValue(oc) as List<OverlayInstance>;
            if (all == null) return false;
            foreach (OverlayInstance oi in all)
            {
                if (OvsLevel(oi) == AwarenessLevel.OverlayHead || (OvsUsesArms(oi) && (used & kOvsArms) != 0)) return false;
            }
            return true;
        }

        static void ThsBefore(OverlayInstance oi, bool on)
        {
            int[] c = PatchCounters();
            try
            {
                if (OvsLevel(oi) != AwarenessLevel.OverlayFace || oi.Overlay == null || oi.Overlay.ReactionName != ReactionTypes.GroupTalk || oi.Actor == null) return;
                OverlayComponent oc = oi.Actor.OverlayComponent;
                if (oc == null || !ThsHeadOrphan(oc)) return;
                if (!on) { c[kThs]++; return; }
                int used = Convert.ToInt32(sRovPartsAw.GetValue(oc));
                sRovPartsAw.SetValue(oc, Enum.ToObject(sRovPartsAw.FieldType, (used & ~kOvsHead) | kOvsFace));
                c[kThs + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kThs + 2]++; }
        }
    }
}
