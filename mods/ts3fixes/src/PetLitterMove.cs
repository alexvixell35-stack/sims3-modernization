using System;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // petlittermove (tuning kPetLitterMove, ON by default, restores EA intent; cosmetic; docs/2752).
    //
    // [verified, decompiled Household.Add, SimDescription family label] Household.Add time-stamps every non-human it adds
    // (mPetAddedToHousehold) and gives a pet added within kMinutesToBeConsideredLitterMates (10 Sim minutes) of another pet the
    // relationship bit AreLitterMates with it. That is how the pets of one birth become siblings: PetPregnancy adds the
    // newborns one after the other. The same Add is used when pets that already live together change household: a
    // household split or merge, a move-in, the re-add after a trip. All movers are added in the same minute, so two
    // unrelated pets (a dog and a cat too) are marked litter mates and the relationship panel shows them as siblings
    // (Sibling_Pet; the only reader of the bit).
    // Fix: two pets that already had a relationship before the add, without the bit, keep that state: the bit EA's 10-minute
    // rule just added is taken off again. Pets with no relationship before the add (a newborn litter, pets adopted
    // together) are left to EA's rule, and a pair that was already marked stays marked.
    // A relationship label only: no teleport, no fake, no change to what is saved besides the bit EA would not have set for
    // a litter. The hook goes in only when the switch is on at load.
    //
    // Counters: [28760] would (switch off: acquainted pets marked litter mates by an add), [28761] fixed (the mark taken
    // off), [28762] errors. Check: PetLitterMoveCheck (below).
    public static partial class Fixes
    {
        const int kPlmWould = 28760, kPlmFixed = 28761, kPlmErrors = 28762;

        static void ApplyPetLitterMove()
        {
            if (!ShortcutOn("petlittermove")) return;
            Patch(typeof(Household), "Add", new Type[] { typeof(SimDescription) }, typeof(PlmHook), "AddHook", "AddOrig");
        }

        // Pure (also used by the check): what happens to one pet pair after EA's add. 0 = EA's result stays, 1 = would
        // (switch off), 2 = the litter-mate bit is taken off.
        internal static int PlmPlan(bool knewBefore, bool markedBefore, bool markedNow, bool on)
        {
            return !knewBefore || markedBefore || !markedNow ? 0 : on ? 2 : 1;
        }

        // Before the add: the relationships the pet already has with the household's pets, unmarked. Null when there is none.
        static List<Relationship> PlmBefore(Household h, SimDescription pet)
        {
            if (h == null || pet == null || pet.IsHuman || h.IsSpecialHousehold) return null;
            List<Relationship> known = null;
            foreach (SimDescription m in h.AllSimDescriptions)
            {
                if (m == null || m == pet || m.IsHuman) continue;
                Relationship r = Relationship.Get(pet, m, false);
                if (r == null || r.LTR == null || r.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.AreLitterMates)) continue;
                if (known == null) known = new List<Relationship>();
                known.Add(r);
            }
            return known;
        }

        static void PlmAfter(List<Relationship> known)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("petlittermove");
            foreach (Relationship r in known)
            {
                int plan = PlmPlan(true, false, r.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.AreLitterMates), on);
                if (plan == 2) { r.LTR.RemoveInteractionBit(LongTermRelationship.InteractionBits.AreLitterMates); c[kPlmFixed]++; }
                else if (plan == 1) c[kPlmWould]++;
            }
        }

        public class PlmHook
        {
            public void AddHook(SimDescription simDescription)
            {
                List<Relationship> known = null;
                try { known = PlmBefore((Household)(object)this, simDescription); } catch (Exception) { PatchCounters()[kPlmErrors]++; }
                AddOrig(simDescription);
                if (known == null) return;
                try { PlmAfter(known); } catch (Exception) { PatchCounters()[kPlmErrors]++; }
            }
            public void AddOrig(SimDescription simDescription) { } // receives Household.Add(SimDescription)
        }

        // PetLitterMoveCheck (harness, docs/2752).
        //   force   forced repro, any world with the Pets pack: two throw-away adult dogs (EA's GeneticsPet.MakeRandomPet, never
        //           instantiated) that know each other (EA's Relationship.Get, no litter-mate bit) are added to a temporary
        //           household (not in the household list) with EA's Household.Add, one after the other in the same Sim minute;
        //           a third dog, a stranger, is added as the control (EA's litter rule must still mark it).
        //           One line "petlittermove force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". The dogs are disposed
        //           (no MiniSim) and the household destroyed afterwards.
        //   result  one line "petlittermove result (switch on|off): would 28760=, fixed 28761=, errors 28762=" (also to
        //           ts3native.log for the queue's logRequire)
        public static object PetLitterMoveCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("petlittermove");
            string sw = "(switch " + (on ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "petlittermove result " + sw + ": would " + kPlmWould + "=" + c[kPlmWould] + ", fixed " + kPlmFixed + "=" + c[kPlmFixed]
                    + ", errors " + kPlmErrors + "=" + c[kPlmErrors];
                DiagLine(line);
                return line;
            }
            if (what != "force") return "petlittermove <force|result>";
            bool rows = PlmPlan(true, false, true, true) == 2 && PlmPlan(true, false, true, false) == 1 && PlmPlan(false, false, true, true) == 0
                && PlmPlan(true, true, true, true) == 0 && PlmPlan(true, false, false, true) == 0;
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "petlittermove force " + sw + ": the Pets pack is not installed; verdict: NOBUG";
            int w0 = c[kPlmWould], f0 = c[kPlmFixed], e0 = c[kPlmErrors];
            Household h = null;
            SimDescription a = null, b = null, d = null;
            bool marked, strangerMarked;
            try
            {
                h = Household.Create(false);
                a = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Dog);
                b = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, CASAgeGenderFlags.Dog);
                d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, CASAgeGenderFlags.Dog);
                if (h == null || a == null || b == null || d == null) return "petlittermove force " + sw + ": no temporary household or dogs; verdict: NOBUG";
                // the case: two dogs that know each other, unmarked, added together (a move)
                Relationship r = Relationship.Get(a, b, true);
                r.LTR.RemoveInteractionBit(LongTermRelationship.InteractionBits.AreLitterMates);
                h.Add(a);
                h.Add(b);
                marked = r.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.AreLitterMates);
                // control: a stranger added in the same minute is EA's litter mate, on and off
                h.Add(d);
                Relationship rs = Relationship.Get(a, d, false);
                strangerMarked = rs != null && rs.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.AreLitterMates);
            }
            finally
            {
                foreach (SimDescription x in new SimDescription[] { a, b, d })
                {
                    if (x == null) continue;
                    try { if (h != null && x.Household == h) h.RemoveSimKeepHousehold(x); } catch (Exception) { }
                    try { x.Dispose(false, false, false); } catch (Exception) { }
                }
                try { if (h != null && !h.HasBeenDestroyed) h.Destroy(); } catch (Exception) { }
            }
            int would = c[kPlmWould] - w0, fixd = c[kPlmFixed] - f0, err = c[kPlmErrors] - e0;
            string verdict = !rows || err > 0 || !strangerMarked ? "NOBUG" : would > 0 && fixd == 0 && marked ? "BROKEN" : fixd > 0 && would == 0 && !marked ? "FIXED" : "NOBUG";
            return "petlittermove force " + sw + ": rows=" + rows + ", a stranger added with them marked=" + strangerMarked + " (EA's litter rule, kept), acquainted dogs moved together marked="
                + marked + ", would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
        }
    }
}
