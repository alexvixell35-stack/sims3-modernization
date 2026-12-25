using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Harness check of TownStory.cs and of the family part of MoveInPartner.cs (docs/12455).
    public static partial class Fixes
    {
        static int TstSlot(string sw)
        {
            return sw == "petsmovealong" ? kMipPets : sw == "childrenmovealong" ? kMipKids : sw == "storyweight" ? kTstWeight : sw == "noteenwedding" ? kTstWedding : sw == "roommatepick" ? kTstRoommate : 0;
        }

        // run: the rules as pure rows, and whether the hooks are in. result <switch>: its counter line, also in ts3native.log.
        public static object TownStoryCheck(string what, string sw)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                int slot = TstSlot(sw);
                if (slot == 0) return "TownStoryCheck result <petsmovealong|childrenmovealong|storyweight|noteenwedding|roommatepick>";
                string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "TownStoryCheck <run|result> <switch>";
            bool fits = MipFits(4, 0, 4, 2) && !MipFits(5, 0, 4, 0) && !MipFits(1, 5, 1, 2) && !MipFits(6, 2, 2, 1) && MipFits(6, 2, 2, 0);
            bool kids = MipKidsPlan(false, false, true, true) == 0 && MipKidsPlan(true, true, true, true) == 0 && MipKidsPlan(true, false, false, false) == 0 && MipKidsPlan(true, false, true, false) == 1 && MipKidsPlan(true, false, true, true) == 2;
            bool weight = TstNewWeight(0f, 0.2f) == 0.2f && TstNewWeight(0.9f, 0.5f) == 1f && TstNewWeight(-0.9f, -0.5f) == -1f;
            bool teens = TstTooFar(true, LongTermRelationshipTypes.Fiancee) && TstTooFar(true, LongTermRelationshipTypes.Spouse) && !TstTooFar(true, LongTermRelationshipTypes.Partner) && !TstTooFar(false, LongTermRelationshipTypes.Spouse);
            bool pick = TstMayGo(false, false) && !TstMayGo(true, false) && !TstMayGo(false, true);
            bool core = CoreModStory(), hooks = EpSwapCount(typeof(TstFitHook)) == 1 && EpSwapCount(typeof(TstRemoveHook)) == 1 && EpSwapCount(typeof(TstKillHook)) == 1 && EpSwapCount(typeof(TstRelHook)) == (core ? 0 : 2) && sMipFamily == !core;
            bool ok = fits && kids && weight && teens && pick && hooks;
            return "townstory check: room " + fits + ", children " + kids + ", weight " + weight + ", teens " + teens + ", pick " + pick + ", hooks " + hooks + ", simler90's core " + core + "; verdict: " + (ok ? "OK" : "UNEXPECTED");
        }
    }
}
