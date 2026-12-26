using System;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.TuningValues;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // lostfriendorigin + hauntedbothsides (tunings kLostFriendOrigin, kHauntedBothSides; both ON by default, they restore
    // EA's evident intent; docs/3010). Two slips in Sims3.Gameplay.Socializing.LongTermRelationship.
    //
    // lostfriendorigin [verified, decompiled LongTermRelationship.FriendlyAndNonRomanticLtrUpdates]: when a friendship is
    // lost, EA gives both Sims "Lost a Friend" (and Brooding Sims "Misunderstood") with origin FromSocialization, switched to
    // FromNeglect only inside `if (simA != null)` (A's conversation does not hold B). When Sim A has no Sim object (a
    // townie or resident who is not instantiated: the usual case when liking decays) and B has one, B's moodlets keep
    // FromSocialization ("from socializing") though no conversation with A can be going on.
    // Fix: only in that case (A has no Sim, B has one, the lose-a-friend branch runs) EA's body runs with B's buff manager
    // held back (it still sets HaveLostFriendship and skips A's absent side), then B gets EA's own three steps with
    // FromNeglect. Every other call is EA's unchanged.
    //
    // hauntedbothsides [verified, decompiled LongTermRelationship.UpdateHauntedSimGhostRelationship]: after a liking change
    // EA removes Haunted from the Sim whose haunting ghost is the other one and who has just become friends with it, but
    // B's side is an `else if` of A having any Haunted buff: when A is haunted by some other ghost, B's "haunted by A, now
    // friends" case is never tested and B keeps the buff. Fix: after EA's body, when A had Haunted, B's side is tested the
    // same way (EA's own AreHauntedNewlyFriends) and B's buff removed as EA does for A.
    //
    // Counters: [31680] lostfriendorigin would (switch off: B's moodlets left "from socializing"), [31681] fixed,
    // [31682] errors; [31684] hauntedbothsides would (switch off: B's case skipped, B would lose the buff), [31685] fixed,
    // [31686] errors; 31683, 31687 spare. Checks: LtrUpdatesChecks.cs.
    public static partial class Fixes
    {
        const int kLfoWould = 31680, kLfoFixed = 31681, kLfoErrors = 31682;
        const int kHbsWould = 31684, kHbsFixed = 31685, kHbsErrors = 31686;

        static void ApplyLtrUpdates()
        {
            if (ShortcutOn("lostfriendorigin"))
                Patch(typeof(LongTermRelationship), "FriendlyAndNonRomanticLtrUpdates", null, typeof(LtuHook), "FriendHook", "FriendOrig");
            if (ShortcutOn("hauntedbothsides"))
                Patch(typeof(LongTermRelationship), "UpdateHauntedSimGhostRelationship", null, typeof(LtuHook), "HauntHook", "HauntOrig");
        }

        // Pure (also used by the check): does EA's lose-a-friend branch run for these bits and this state?
        internal static bool LfoLoseBranch(bool friendly, bool romantic, LongTermRelationship.InteractionBits bits)
        {
            return !friendly && !romantic && (bits & LongTermRelationship.InteractionBits.HaveBeenFriends) != 0
                && (bits & LongTermRelationship.InteractionBits.HaveLostFriendship) == 0;
        }

        // Pure: is this the case EA gets wrong (A has no Sim, B has one)?
        internal static bool LfoCase(bool hasSimA, bool hasSimB, bool loseBranch)
        {
            return !hasSimA && hasSimB && loseBranch;
        }

        // EA's AreHauntedNewlyFriends test without its side effect (it records the ghost as already friendly), for the off count.
        static bool HbsNewlyFriendsPure(BuffHaunted.BuffInstanceHaunted h)
        {
            if (h.mUrnStone == null || h.mUrnStone.MyGhost == null || h.mHauntedSim == null) return false;
            Relationship r = Relationship.Get(h.mHauntedSim, h.mUrnStone.MyGhost, false);
            return r != null && r.AreFriends() && (h.mGhostsAlreadyFriendlyWith == null || !h.mGhostsAlreadyFriendlyWith.Contains(h.mUrnStone.MyGhost));
        }

        public class LtuHook
        {
            public void FriendHook(LongTermRelationshipTypes newState, Genealogy simAGenealogy, Genealogy simBGenealogy, ulong simASimDescriptionId, ulong simBSimDescriptionId, Sim simA, Sim simB, BuffManager simABuffManager, BuffManager simBBuffManager, LTRData newStateLtrData)
            {
                bool ours = false;
                int[] c = PatchCounters();
                try
                {
                    if (simA == null && simB != null && simBBuffManager != null && newStateLtrData != null)
                    {
                        LongTermRelationship me = (LongTermRelationship)(object)this;
                        bool lose = LfoLoseBranch(newStateLtrData.IsFriendly, newStateLtrData.IsRomantic, me.LTRInteractionBits);
                        if (LfoCase(false, true, lose))
                        {
                            if (ShortcutOn("lostfriendorigin")) ours = true;
                            else c[kLfoWould]++;
                        }
                    }
                }
                catch (Exception) { ours = false; c[kLfoErrors]++; }
                if (!ours)
                {
                    FriendOrig(newState, simAGenealogy, simBGenealogy, simASimDescriptionId, simBSimDescriptionId, simA, simB, simABuffManager, simBBuffManager, newStateLtrData);
                    return;
                }
                // EA's branch with B's side held back: A has no Sim (its side is skipped), HaveLostFriendship is set
                FriendOrig(newState, simAGenealogy, simBGenealogy, simASimDescriptionId, simBSimDescriptionId, simA, simB, simABuffManager, null, newStateLtrData);
                try
                {
                    // B's side, EA's own steps, with the origin EA gives when the other Sim is not in the conversation
                    simBBuffManager.AddElement(BuffNames.LostAFriend, Origin.FromNeglect, simASimDescriptionId);
                    simBBuffManager.RemoveElement(BuffNames.NewFriend, simASimDescriptionId);
                    if (simB.TraitManager.HasElement(TraitNames.BroodingTrait))
                    {
                        simB.Motives.SetValue(CommodityKind.Social, TraitTuning.kBroodingSocialValueOnLoseFriend, 0.01f);
                        simBBuffManager.AddElement(BuffNames.Misunderstood, Origin.FromNeglect);
                    }
                    c[kLfoFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kLfoErrors]++; }
            }

            public void FriendOrig(LongTermRelationshipTypes newState, Genealogy simAGenealogy, Genealogy simBGenealogy, ulong simASimDescriptionId, ulong simBSimDescriptionId, Sim simA, Sim simB, BuffManager simABuffManager, BuffManager simBBuffManager, LTRData newStateLtrData) { } // receives LongTermRelationship.FriendlyAndNonRomanticLtrUpdates's original body

            public void HauntHook(Sim simA, Sim simB)
            {
                bool aHad = false;
                int[] c = PatchCounters();
                try { aHad = simA != null && simB != null && simA.BuffManager != null && simB.BuffManager != null && simA.BuffManager.HasElement(BuffNames.Haunted); }
                catch (Exception) { c[kHbsErrors]++; }
                HauntOrig(simA, simB);
                if (!aHad) return;  // EA tested B's side itself
                try
                {
                    BuffHaunted.BuffInstanceHaunted h = simB.BuffManager.GetElement(BuffNames.Haunted) as BuffHaunted.BuffInstanceHaunted;
                    if (h == null || h.mUrnStone == null || h.mUrnStone.MyGhost != simA) return;
                    if (!ShortcutOn("hauntedbothsides"))
                    {
                        if (HbsNewlyFriendsPure(h)) c[kHbsWould]++;
                        return;
                    }
                    if (!h.AreHauntedNewlyFriends()) return;
                    simB.BuffManager.RemoveElement(BuffNames.Haunted);
                    c[kHbsFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kHbsErrors]++; }
            }

            public void HauntOrig(Sim simA, Sim simB) { } // receives LongTermRelationship.UpdateHauntedSimGhostRelationship's original body
        }
    }
}
