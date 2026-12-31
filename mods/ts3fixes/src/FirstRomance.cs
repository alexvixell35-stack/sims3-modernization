using System;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // firstromance (docs/12620), ON by default (EA bug fix). No tuning change, nothing new in a save.
    // [verified, decompiled] LongTermRelationship.RomanceAndMarriageRelatedLtrUpdates runs at every change of a relationship's level. When the new
    // level is not romantic it takes the First Romance moodlet from both Sims, whoever their romance is: a classmate who becomes an acquaintance ends
    // it. The moodlet comes once per life (SimDescription.HadFirstRomance), so it is gone for good. A real break-up has its own clean-up
    // (SocialCallback.BreakUpCleanUp).
    // Here: two Sims who never had a romance with each other (Relationship.RomanceVisibilityState is made at the first one and stays) keep the
    // moodlet. EA's body runs with their moodlets held back; in this branch it uses them for nothing else.
    public static partial class Fixes
    {
        const int kFrkWould = 121010;  // would / kept / errors
        static readonly FieldInfo sFrkRomance = typeof(Relationship).GetField("RomanceVisibilityState", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        static bool FrkNeverRomantic(SimDescription a, SimDescription b)
        {
            Relationship r = Relationship.Get(a, b, false);
            return r == null || sFrkRomance.GetValue(r) == null;
        }

        class FrkHook
        {
            public void RomanceHook(LTRData ltrData, SimDescription simDescriptionA, SimDescription simDescriptionB, Genealogy simAGenealogy, Genealogy simBGenealogy, Sim simA, Sim simB, BuffManager simABuffManager, BuffManager simBBuffManager)
            {
                try
                {
                    if (ltrData != null && !ltrData.IsRomantic
                        && ((simABuffManager != null && simABuffManager.HasElement(BuffNames.FirstRomance)) || (simBBuffManager != null && simBBuffManager.HasElement(BuffNames.FirstRomance)))
                        && FrkNeverRomantic(simDescriptionA, simDescriptionB))
                    {
                        PatchCounters()[kFrkWould]++;
                        if (ShortcutOn("firstromance")) { PatchCounters()[kFrkWould + 1]++; simABuffManager = null; simBBuffManager = null; }
                    }
                }
                catch (Exception) { PatchCounters()[kFrkWould + 2]++; }
                RomanceOrig(ltrData, simDescriptionA, simDescriptionB, simAGenealogy, simBGenealogy, simA, simB, simABuffManager, simBBuffManager);
            }
            public void RomanceOrig(LTRData ltrData, SimDescription simDescriptionA, SimDescription simDescriptionB, Genealogy simAGenealogy, Genealogy simBGenealogy, Sim simA, Sim simB, BuffManager simABuffManager, BuffManager simBBuffManager) { } // receives LongTermRelationship.RomanceAndMarriageRelatedLtrUpdates
        }

        static void ApplyFirstRomance()
        {
            if (sFrkRomance == null) { AppliedLog().Add("firstromance: not found: Relationship.RomanceVisibilityState"); return; }
            Patch(typeof(LongTermRelationship), "RomanceAndMarriageRelatedLtrUpdates", null, typeof(FrkHook), "RomanceHook", "RomanceOrig");
            AppliedLog().Add("firstromance: the First Romance moodlet stays when another relationship changes (docs/12620)");
        }
    }
}
