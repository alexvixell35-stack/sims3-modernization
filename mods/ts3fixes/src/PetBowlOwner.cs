using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Pets;

namespace Ts3Fixes
{
    // petbowlowner / petbowlownerhh (tuning kPetBowlOwner / kPetBowlOwnerHh, default off; docs/2119). PetBowl.EatFood.Run
    // calls PetBowl.SetOwner(Actor) on every lot that is not a dog park or cat jungle [verified, ilspycmd]:
    //   if (newOwner != null && newOwner.IsPet && !newOwner.IsWildAnimal && newOwner != mOwner)
    //   { RelinquishOwnershipOfBowls(newOwner); mOwner = newOwner; mOwner.Household.HouseholdSimsChanged += HouseholdSimsChanged; }
    // So a stray (a cat or dog in Household.PetHousehold, not a "wild animal") or a visiting pet that eats from a family's
    // bowl becomes its owner: the pie menu reads "Feed <stray>", that order (and Bonehilda) calls the stray over, and the
    // family pet loses its owned-bowl score. The previous owner's household handler is never removed, so every owner change
    // adds one more copy to that household's HouseholdSimsChanged, and a pet with no household throws. EA's intent: the
    // bowl's own HouseholdSimsChanged handler drops an owner whose household does not live on LotCurrent, and the sibling
    // BedSingle.ClaimOwnership asks Household.LotHome == LotCurrent before it takes an owner.
    // Fix: a pet whose household does not live on the bowl's lot does not take the bowl (EA's SetOwner is skipped); a
    // resident pet that takes it from another owner first releases the old owner through EA's RelinquishOwnership (which
    // unsubscribes the old household). Nothing else changes; no save-path code. The base switch covers bowls on lots that
    // are not the active household's home with NPC pets; petbowlownerhh adds the active household's lot and player pets.
    // Hooks install only when either switch is True at load; the runtime switches decide per call.
    // Counters [10350-10353]: owners refused (non-resident) / old owners released first / would (switch off or scope) / errors.
    public static partial class Fixes
    {
        static void ApplyPetBowlOwner()
        {
            if (!Instantiator.kPetBowlOwner && !Instantiator.kPetBowlOwnerHh) return;
            Patch(typeof(PetBowl), "SetOwner", new Type[] { typeof(Sim) }, typeof(PboHook), "SetOwnerHook", "SetOwnerOrig");
        }

        public class PboHook
        {
            public void SetOwnerHook(Sim newOwner)
            {
                if (PboRefuse((PetBowl)(object)this, newOwner)) return;
                SetOwnerOrig(newOwner);
            }
            public void SetOwnerOrig(Sim newOwner) { }  // receives PetBowl.SetOwner's original body
        }

        // true = the new owner is refused and EA's SetOwner is skipped
        static bool PboRefuse(PetBowl bowl, Sim newOwner)
        {
            try
            {
                Sim old = bowl.Owner;
                bool eaTakes = newOwner != null && newOwner.IsPet && !newOwner.IsWildAnimal && newOwner != old;
                if (!eaTakes) return false;
                Lot lot = bowl.LotCurrent;
                Household hh = newOwner.Household, active = Household.ActiveHousehold;
                bool resident = hh != null && lot != null && hh.LotHome == lot;
                bool household = (active != null && lot != null && active.LotHome == lot) || IsPlayerSim(newOwner) || (old != null && IsPlayerSim(old));
                int d = PboCore.Decide(ShortcutOn("petbowlowner"), ShortcutOn("petbowlownerhh"), household, true, resident, old != null);
                if (d == PboCore.Would) { PatchCounters()[10352]++; return false; }
                if (d == PboCore.Refuse) { PatchCounters()[10350]++; return true; }
                if (d == PboCore.Release)
                {
                    bowl.RelinquishOwnership(old);  // EA's own release: unsubscribes the old owner's household, clears mOwner
                    PatchCounters()[10351]++;
                }
            }
            catch (Exception) { PatchCounters()[10353]++; }
            return false;
        }

        // PetBowlOwnerCheck result: one line "petbowlowner result (switch on|off): would 10352=<n>, fixed 10350=<n>, released 10351=<n>,
        // errors 10353=<n>", also to ts3native.log (forced repro petbowlowner-force).
        public static string PetBowlOwnerCheck(string op)
        {
            if (op != "result") return "petbowlowner <result>";
            int[] c = PatchCounters();
            string line = "petbowlowner result (switch " + (ShortcutOn("petbowlowner") ? "on" : "off") + "): would 10352=" + c[10352]
                + ", fixed 10350=" + c[10350] + ", released 10351=" + c[10351] + ", errors 10353=" + c[10353];
            DiagLine(line);
            return line;
        }
    }
}
