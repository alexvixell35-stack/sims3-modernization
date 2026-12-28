using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Harness check of KindInsult.cs (docs/12598). force: EA's own ActionData.Test and the game's list for an impolite talk, for the same Sim with the trait Good, with
    // Friendly, with MeanSpirited: alone and ordered. A talk counts as closed only when EA's test names the trait as the reason.
    public static partial class Fixes
    {
        public static object KindinsultCheck(string what)
        {
            string line;
            int[] c = PatchCounters();
            try { line = what == "result" ? "kindinsult result (switch " + KiSw() + "): rules " + c[kKiSlot] + ", not found " + c[kKiSlot + 1] + ", errors " + (kKiSlot + 2) + "=" + c[kKiSlot + 2] : what == "force" ? KiForce() : "kindinsult <force|result>"; }
            catch (Exception ex) { line = "kindinsult " + what + " failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        static string KiSw() { return ShortcutOn("kindinsult") ? "on" : "off"; }

        static int KiClosed(Sim a, Sim other, bool alone)
        {
            int n = 0;
            foreach (string talk in sKiTalks)
            {
                GreyedOutTooltipCallback why = null;
                if (ActionData.Get(talk).Test(a, other, alone, null, ref why) == InteractionTestResult.Social_AD_HasTrait) n++;
            }
            return n;
        }

        static string KiForce()
        {
            KindInsultSync();
            string head = "kindinsult force (switch " + KiSw() + "): ";
            Sim a = PlumbBob.SelectedActor, other = null;
            if (a == null) return head + "no selected Sim; verdict: UNKNOWN";
            foreach (Sim s in a.Household.Sims) if (s != a && s.IsHuman && s.SimDescription.TeenOrAbove) { other = s; break; }
            if (other == null) return head + "no housemate; verdict: UNKNOWN";
            string r = "";
            int[] alone = new int[3], ordered = new int[3], five = new int[3];
            TraitNames[] who = { TraitNames.Good, TraitNames.Friendly, TraitNames.MeanSpirited };
            for (int i = 0; i < 3; i++)
            {
                a.TraitManager.RemoveAllElements();
                a.TraitManager.AddElement(who[i]);
                if (!a.TraitManager.HasElement(who[i])) return head + who[i] + " was refused; verdict: UNKNOWN";
                alone[i] = KiClosed(a, other, true);
                ordered[i] = KiClosed(a, other, false);
                foreach (SocialInteractionCandidate c in ActionAvailabilityData.Get(a, other, ShortTermContextTypes.Impolite, LongTermRelationshipTypes.Default, true, null, true)) if (c.Name == "Mean High Five") five[i]++;
                r += who[i] + " closed alone " + alone[i] + " of 4, ordered " + ordered[i] + ", offered Mean High Five " + five[i] + "; ";
            }
            bool free = ordered[0] == 0 && ordered[1] == 0 && ordered[2] == 0 && alone[2] == 0 && five[2] > 0;
            string v = free && alone[0] == 0 && alone[1] == 0 && five[0] > 0 ? "BROKEN" : free && alone[0] == 4 && alone[1] == 4 && five[0] == 0 && five[1] == 0 ? "FIXED" : "WRONG";
            return head + r + "verdict: " + v;
        }
    }
}
