using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // storyaddsim (tuning kStoryAddSim, ON by default, restores EA intent; docs/5000). EA's own story progression
    // action "Add Sim" / "Have Baby" (Sims3.Gameplay.StoryProgression.AddSim) can never be valid.
    //
    // [verified, decompiled + IL] The AddSim constructor picks a random NPC household that CAN still take a human
    // (Household.CanAddSpeciesToHousehold(Human) true). It then keeps only members for whom CanParticipateInPregnancy is
    // true, and that method returns false as soon as the household CAN take a human: the test is inverted. No member of
    // the picked household ever qualifies, ChooseParents gets an empty list, both parents stay 0 and IsValid() is always
    // false, so StoryProgressionService never runs Execute (neither the pregnancy branch nor the new-child branch).
    // The sibling story actions (AddServoBot, AddPet, AddHorse) all skip households that cannot take one more; only
    // AddSim's participant test has the polarity backwards.
    // Fix: CanParticipateInPregnancy with the room test the right way round (a Sim takes part only when the household is
    // not the active or travel household and CAN take a human). Everything else is EA's test as before: no mummy, no
    // EP11 bot, the partner checked the same way, EA's ages per world, a woman not pregnant and not ageing. EA's weights,
    // kMultiplierForTwoParents and the household caps are untouched. Only NPC households are ever picked (the constructor
    // skips the active household), so no household Sim is touched.
    // Stand-down: the hook goes in only on EA's own body, Steam or EA app (BodyOwner.cs, docs/11900; it asked for the Steam
    // build's module id before, so it was off on the EA app). A core mod that replaces the assembly (simler90's Gameplay Core
    // Mod rewrites AddSim..ctor and CanParticipateInPregnancy) keeps its own code.
    // Counters: [43600] a Sim took part that EA's inverted test refused (switch on), [43601] would (the same with the
    // runtime switch off: EA's answer kept), [43602] errors, [43603] stood down at load (not EA's core).
    // Check: StoryAddSimChecks.cs.
    public static partial class Fixes
    {
        const int kSasFixed = 43600, kSasWould = 43601, kSasErrors1597 = 43602, kSasStoodDown = 43603;
        internal static readonly Type sSasType = typeof(Lot).Assembly.GetType("Sims3.Gameplay.StoryProgression.AddSim");

        internal static BodyOf SasBody() { return BodyOwner(sSasType, "CanParticipateInPregnancy", new Type[] { typeof(SimDescription), typeof(bool), typeof(bool) }); }

        static void ApplyStoryAddSim()
        {
            if (!ShortcutOn("storyaddsim")) return;
            if (sSasType == null) { AppliedLog().Add("storyaddsim: not found: StoryProgression.AddSim"); return; }
            BodyOf body = SasBody();
            if (body != BodyOf.Ea) { PatchCounters()[kSasStoodDown] = 1; AppliedLog().Add("storyaddsim: stood down: AddSim.CanParticipateInPregnancy is not EA's (" + BodyWord(body) + ")"); return; }
            Patch(sSasType, "CanParticipateInPregnancy", new Type[] { typeof(SimDescription), typeof(bool), typeof(bool) }, typeof(SasHook), "CanHook", "CanOrig");
        }

        // Pure (also used by the check): may the household take part? EA's room test the right way round.
        internal static bool SasHouseholdOk(bool active, bool travel, bool canAddHuman)
        {
            return !active && !travel && canAddHuman;
        }

        // Pure: EA's age rule (university world: adults only; men may also be elders).
        internal static bool SasAgeOk(bool uni, bool male, bool yaOrAdult, bool adult, bool yaOrAbove, bool adultOrAbove)
        {
            if (uni) return male ? adultOrAbove : adult;
            return male ? yaOrAbove : yaOrAdult;
        }

        // EA's CanParticipateInPregnancy with the household room test the right way round.
        internal static bool SasCan(SimDescription sim, bool checkPartner, bool forcePartner)
        {
            if (sim == null) return false;
            Household h = sim.Household;
            if (h == null || !SasHouseholdOk(h.IsActive, h == GameStates.TravelHousehold, h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human))) return false;
            if (sim.IsMummy || sim.IsEP11Bot) return false;
            if (checkPartner)
            {
                if (sim.Partner != null) { if (!SasCan(sim.Partner, false, false)) return false; }
                else if (forcePartner) return false;
            }
            bool age = SasAgeOk(GameUtils.IsUniversityWorld(), sim.IsMale, sim.YoungAdultOrAdult, sim.Adult, sim.YoungAdultOrAbove, sim.AdultOrAbove);
            if (sim.IsMale) return age;
            return age && !sim.IsPregnant && (sim.AgingState == null || !sim.AgingState.IsAgingInProgress());
        }

        public class SasHook
        {
            public static bool CanHook(SimDescription sim, bool checkPartner, bool forcePartner)
            {
                int[] c = PatchCounters();
                bool on = ShortcutOn("storyaddsim");
                bool r;
                try
                {
                    if (on)
                    {
                        r = SasCan(sim, checkPartner, forcePartner);
                        if (r) c[kSasFixed]++;  // EA's inverted test refuses every household that can take a human
                        return r;
                    }
                    r = CanOrig(sim, checkPartner, forcePartner);
                    if (!r && SasCan(sim, checkPartner, forcePartner)) c[kSasWould]++;
                    return r;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSasErrors1597]++; }
                return CanOrig(sim, checkPartner, forcePartner);
            }
            public static bool CanOrig(SimDescription sim, bool checkPartner, bool forcePartner) { return false; } // AddSim.CanParticipateInPregnancy
        }
    }
}
