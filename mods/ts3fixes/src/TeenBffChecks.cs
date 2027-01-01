using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of TeenBff.cs (docs/12627). Real: a teen of the town, his birthday as the game runs it (AgeUp).
    // Forced: a pet and another townie become his best friends first.
    public static partial class Fixes
    {
        static ulong sTbfdlrTeen, sTbfdlrPet, sTbfdlrFriend;

        static void TbfdlrFriends(SimDescription a, SimDescription b)
        {
            Relationship r = Relationship.Get(a, b, true);
            r.LTR.SetLiking(80f);
            r.LTR.AddInteractionBit(LongTermRelationship.InteractionBits.BFF);
        }
        static bool TbfdlrHas(SimDescription a, ulong other)
        {
            SimDescription b = SimDescription.Find(other);
            Relationship r = b == null ? null : Relationship.Get(a, b, false);
            return r != null && r.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.BFF);
        }
        static string TbfdlrMake()
        {
            sTbfdlrTeen = 0;
            Sim teen = null, pet = null, friend = null;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || !s.IsNPC || s.HasBeenDestroyed || s.SimDescription == null || s.Household == null || s.Household.IsSpecialHousehold) continue;
                if (s.IsPet) { if (pet == null && s.SimDescription.AdultOrAbove) pet = s; continue; }
                if (!s.IsHuman) continue;
                if (s.SimDescription.Teen)
                {
                    if (teen == null && s.Posture == s.Standing && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.InteractionQueue.HasInteractionOfType(AgeUp.Singleton)
                        && !s.SimDescription.IsPregnant && !s.BuffManager.HasTransformBuff() && s.SimDescription.AgingState != null) teen = s;
                }
                else if (friend == null && s.SimDescription.YoungAdultOrAdult) friend = s;
            }
            // both must be new to him
            if (teen != null)
            {
                pet = null; friend = null;
                foreach (Sim s in LotManager.Actors)
                {
                    if (s == null || s == teen || s.HasBeenDestroyed || s.SimDescription == null || s.Household == null || s.Household.IsSpecialHousehold || Relationship.Get(teen, s, false) != null) continue;
                    if (s.IsPet) { if (pet == null && s.SimDescription.AdultOrAbove) pet = s; }
                    else if (friend == null && s.IsHuman && s.IsNPC && s.SimDescription.YoungAdultOrAdult) friend = s;
                }
            }
            if (teen == null || pet == null || friend == null) return "teen " + (teen != null) + ", pet " + (pet != null) + ", friend " + (friend != null);
            int old = 0;
            foreach (Relationship x in Relationship.Get(teen))
                if (x.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.BFF)) { old++; x.LTR.RemoveInteractionBit(LongTermRelationship.InteractionBits.BFF); }
            TbfdlrFriends(teen.SimDescription, pet.SimDescription);
            // the game goes through a table that fills old gaps first: take a person who comes after the pet in it
            int tries = 0;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || !s.IsHuman || !s.IsNPC || s.HasBeenDestroyed || s.SimDescription == null || !s.SimDescription.YoungAdultOrAdult || s.Household == null || s.Household.IsSpecialHousehold) continue;
                if (s != friend && Relationship.Get(teen, s, false) != null) continue;
                tries++; friend = s;
                TbfdlrFriends(teen.SimDescription, friend.SimDescription);
                bool petFirst = false;
                foreach (Relationship x in Relationship.Get(teen))
                    if (x.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.BFF)) { petFirst = x.GetOtherSimDescription(teen.SimDescription) == pet.SimDescription; break; }
                if (petFirst || tries >= 40) break;
                Relationship.Get(teen, friend, false).LTR.RemoveInteractionBit(LongTermRelationship.InteractionBits.BFF);
            }
            sTbfdlrTeen = teen.SimDescription.SimDescriptionId; sTbfdlrPet = pet.SimDescription.SimDescriptionId; sTbfdlrFriend = friend.SimDescription.SimDescriptionId;
            string r = "pet is best friend: " + TbfdlrHas(teen.SimDescription, sTbfdlrPet) + ", person is best friend: " + TbfdlrHas(teen.SimDescription, sTbfdlrFriend);
            int first = 0, n = 0;
            foreach (Relationship x in Relationship.Get(teen))
            {
                n++;
                if (first == 0 && x.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.BFF)) first = x.IsPetRel ? 1 : 2;
            }
            DiagLine("teenbff numbers: relationships " + n + ", best friends before the check " + old + ", persons tried " + tries + ", first best friend in the list " + (first == 1 ? "pet" : first == 2 ? "person" : "none"));
            teen.InteractionQueue.CancelAllInteractions();
            AgeUp.Execute(teen.SimDescription, false, true, null);
            return r;
        }
        static string TbfdlrForce()
        {
            SimDescription teen = sTbfdlrTeen == 0 ? null : SimDescription.Find(sTbfdlrTeen);
            if (teen == null) return "no teen; verdict: SETUP";
            bool grown = !teen.Teen, pet = TbfdlrHas(teen, sTbfdlrPet), person = TbfdlrHas(teen, sTbfdlrFriend);
            int left = 0;
            foreach (Relationship x in Relationship.Get(teen)) if (x.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.BFF)) left++;
            DiagLine("teenbff numbers: best friends left " + left);
            if (!grown) DiagLine("teenbff numbers: he does " + (teen.CreatedSim == null || teen.CreatedSim.CurrentInteraction == null ? "nothing" : teen.CreatedSim.CurrentInteraction.GetType().Name));
            return "birthday over: " + grown + ", pet still best friend: " + pet + ", person still best friend: " + person + "; verdict: " + (!grown ? "SETUP" : pet && !person ? "FIXED" : "BROKEN");
        }

        public static object TeenBffCheck(string what)
        {
            string line = "teenbff " + what + " (switch " + (ShortcutOn("teenbff") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + kTbfdlrWould + "=" + (c[kTbfdlrWould] > 0 ? 1 : 0) + ", done " + (kTbfdlrWould + 1) + "=" + (c[kTbfdlrWould + 1] > 0 ? 1 : 0) + ", errors " + (kTbfdlrWould + 2) + "=" + c[kTbfdlrWould + 2];
                else if (what == "make")
                {
                    for (int i = 0; i < 3; i++) c[kTbfdlrWould + i] = 0;
                    line += TbfdlrMake();
                }
                else line += TbfdlrForce();
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
