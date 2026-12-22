using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // prefvenuerefresh (tuning kPrefVenueRefresh, ON by default, restores EA's intended venue lists; docs/3407).
    //
    // [verified, decompiled MetaAutonomyManager.UpdatePreferredVenuesForSim, Sim.HasReasonToGoToVenue(IMetaObject),
    // Sim.IsNPC, SkillManager.InternalAddElement / RemoveElement, Sim.OnStartup, ScubaDivingSkill.SkillLeveledUp,
    // Sim.OnBecameSelectable / OnBecameUnselectable] A Sim's preferred venues (Autonomy.PreferredVenues, read by meta
    // autonomy) are rebuilt only on OnStartup, skill add / remove, trait changes, career changes and seasonal lot markers.
    // For a diving lot the rule reads two things none of those cover: a selectable Sim (IsNPC = !IsSelectable) needs
    // scuba skill >= the lot's RequiredDivingLevel, an NPC needs no level. So (a) a scuba level-up past a lot's required
    // level does not add that lot, and (b) a Sim that leaves or joins the played household (household switch, move out)
    // keeps the list built under its old selectability: an ex-household Sim without the level never gets the diving lots
    // NPCs get, until its next startup.
    // Fix: swaps of ScubaDivingSkill.SkillLeveledUp, Sim.OnBecameSelectable and Sim.OnBecameUnselectable (installed only
    // when the switch is on at load): after EA's body, EA's UpdatePreferredVenuesForSim(sim) for that Sim, as EA's
    // skill-add path does.
    //
    // Counters: [34070] would (refreshes, runtime switch off), [34071] fixed (refreshes run), [34072] errors.
    // 34073-34079 spare. Check: PrefVenueRefreshChecks.cs.
    public static partial class Fixes
    {
        const int kPvrWould = 34070, kPvrFixed = 34071, kPvrErrors = 34072;
        static readonly int kSwPrefVenueRefresh = SwSlot("prefvenuerefresh");

        static void ApplyPrefVenueRefresh()
        {
            if (!ShortcutOn("prefvenuerefresh")) return;
            Patch(typeof(ScubaDivingSkill), "SkillLeveledUp", Type.EmptyTypes, typeof(PvrSkillHook), "LevelHook", "LevelOrig");
            Patch(typeof(Sim), "OnBecameSelectable", Type.EmptyTypes, typeof(PvrSimHook), "SelHook", "SelOrig");
            Patch(typeof(Sim), "OnBecameUnselectable", Type.EmptyTypes, typeof(PvrSimHook), "UnselHook", "UnselOrig");
        }

        // EA's rebuild of one Sim's preferred venues. Public: the repro calls it. True = rebuilt.
        public static bool PvrAfter(Sim sim)
        {
            try
            {
                if (sim == null || sim.HasBeenDestroyed || sim.Autonomy == null) return false;
                if (!SwOn(kSwPrefVenueRefresh)) { PatchCounters()[kPvrWould]++; return false; }
                MetaAutonomyManager.UpdatePreferredVenuesForSim(sim);
                PatchCounters()[kPvrFixed]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPvrErrors]++; return false; }
        }

        public class PvrSkillHook
        {
            public void LevelHook()
            {
                LevelOrig();
                ScubaDivingSkill self = (ScubaDivingSkill)(object)this;
                PvrAfter(self.SkillOwner == null ? null : self.SkillOwner.CreatedSim);
            }
            public void LevelOrig() { } // receives ScubaDivingSkill.SkillLeveledUp's body
        }

        public class PvrSimHook
        {
            public void SelHook() { SelOrig(); PvrAfter((Sim)(object)this); }
            public void SelOrig() { } // receives Sim.OnBecameSelectable's body
            public void UnselHook() { UnselOrig(); PvrAfter((Sim)(object)this); }
            public void UnselOrig() { } // receives Sim.OnBecameUnselectable's body
        }
    }
}
