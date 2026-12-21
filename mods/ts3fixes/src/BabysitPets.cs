using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // babysitpets (tuning kBabysitPets, ON by default: restores EA's intended behavior; docs/2490). EA bug fix: the babysitter's checks read every household
    // member by age only, and pets are household members [verified, decompiled].
    //   An adult or elder pet is TeenOrAbove, a puppy, kitten or foal is ChildOrBelow (pet Age Child). So
    //   - BabysitterSituationBase.ParentsAreHome: an adult dog or cat on the lot is a "parent at home". The sitter never reaches
    //     ParentsHaveLeft while the parents are out; she waits for TimeToLeave (23:00 or 3 h) and leaves the toddler alone.
    //   - Babysitter.ChildrenExist: a puppy or kitten is a "child": the phone offers the sitter to a pets-only household and the
    //     sitter there never ends her job (ServiceTerminated).
    //   - Lot.CheckIfLotNeedsBabysitter (household switch, placement): a toddler home with only an adult pet gets no sitter;
    //     a puppy home alone gets one.
    //   - Babysitter.CanAttendToSim (Babysitting.CheckForChild's loop, ValidHungryHouseholdMembers): a hungry or lonely puppy is
    //     attended like a child: she cooks human food for it and pushes a human Chat at it, before any real child is checked.
    // EA's intent: its own GrimReaperSituation.GetHouseholdInfo sorts a household with IsPet first, then ChildOrBelow, then
    // TeenOrAbove. Fix: the same species check in those four methods. A household with no pet gets EA's own body, unchanged.
    // Not covered: CaregiverRoutingMonitor (toddler-alone monitor) has the same shape in several places of one long method
    // (caregiver count, nearest caregiver to send back, adult-at-home test); a partial change there would send a pet back for
    // the toddler, so it is left to EA and listed as a lead in docs/2490 section 4.
    // Every lot, household included (an EA bug fix: nothing is teleported, faked or saved differently). Hooks go in only when
    // the switch is on at load.
    // Counters [13120] ParentsAreHome answers changed (a pet was the only "parent"), [13121] ChildrenExist changed, [13122]
    // CheckIfLotNeedsBabysitter changed, [13123] pets refused by CanAttendToSim, [13124] errors (EA's body ran).
    public static partial class Fixes
    {
        const int kBspParents = 13120, kBspChildren = 13121, kBspNeeds = 13122, kBspAttend = 13123, kBspErrors = 13124;

        static void ApplyBabysitPets()
        {
            if (!ShortcutOn("babysitpets")) return;
            Patch(typeof(BabysitterSituationBase), "ParentsAreHome", Type.EmptyTypes, typeof(BspParentsHook), "ParentsHook", "ParentsOrig");
            Patch(typeof(Babysitter), "ChildrenExist", new Type[] { typeof(Lot) }, typeof(BspChildrenHook), "ChildrenHook", "ChildrenOrig");
            Patch(typeof(Lot), "CheckIfLotNeedsBabysitter", Type.EmptyTypes, typeof(BspNeedsHook), "NeedsHook", "NeedsOrig");
            Patch(typeof(Babysitter), "CanAttendToSim", new Type[] { typeof(Sim) }, typeof(BspAttendHook), "AttendHook", "AttendOrig");
        }

        static List<BabysitPetsCore.Member> BspMembers(IEnumerable<Sim> sims, Lot lot)
        {
            List<BabysitPetsCore.Member> ms = new List<BabysitPetsCore.Member>();
            if (sims == null) return ms;
            foreach (Sim s in sims)
            {
                if (s == null || s.SimDescription == null) continue;
                ms.Add(new BabysitPetsCore.Member(s.IsPet, s.SimDescription.TeenOrAbove, s.SimDescription.ChildOrBelow, s.LotCurrent == lot, s.IsAtHome));
            }
            return ms;
        }

        // Agent check (repro babysitpets-check): hooks, switch, counters, and the rule for every household lot in the world:
        // how many lots have a pet that EA counts as a parent or a child.
        public static string BabysitPetsCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "parents=" + c[kBspParents] + " children=" + c[kBspChildren] + " needs=" + c[kBspNeeds] + " attend=" + c[kBspAttend] + " errors=" + c[kBspErrors];
            int lots = 0, petLots = 0, parentDiff = 0, childDiff = 0;
            try
            {
                foreach (Lot lot in LotManager.AllLots)
                {
                    if (lot == null || lot.Household == null) continue;
                    lots++;
                    List<BabysitPetsCore.Member> ms = BspMembers(lot.Household.Sims, lot);
                    if (!BabysitPetsCore.AnyPet(ms)) continue;
                    petLots++;
                    if (BabysitPetsCore.ParentsHome(ms, false) != BabysitPetsCore.ParentsHome(ms, true)) parentDiff++;
                    if (BabysitPetsCore.ChildrenExist(ms, false) != BabysitPetsCore.ChildrenExist(ms, true)) childDiff++;
                }
            }
            catch (Exception e) { return "babysitpets " + what + ": live scan failed: " + e.GetType().Name + "; " + counters; }
            return "babysitpets " + what + ": hooks=" + (EpSwapCount(typeof(BspParentsHook)) + EpSwapCount(typeof(BspChildrenHook)) + EpSwapCount(typeof(BspNeedsHook))
                + EpSwapCount(typeof(BspAttendHook))) + "/4 switch=" + (ShortcutOn("babysitpets") ? 1 : 0) + " lots=" + lots + " petlots=" + petLots
                + " parentdiff=" + parentDiff + " childdiff=" + childDiff + " " + counters;
        }

        // Swapped onto BabysitterSituationBase.ParentsAreHome: `this` is EA's situation.
        public class BspParentsHook
        {
            public bool ParentsHook()
            {
                if (!ShortcutOn("babysitpets")) return ParentsOrig();
                try
                {
                    BabysitterSituationBase sit = (BabysitterSituationBase)(object)this;
                    Lot lot = sit.Lot;
                    if (lot == null || lot.Household == null) return ParentsOrig();
                    List<BabysitPetsCore.Member> ms = BspMembers(Babysitter.GetExtendedHouseholdSims(lot), lot);
                    if (!BabysitPetsCore.AnyPet(ms)) return ParentsOrig();
                    bool fixedAnswer = BabysitPetsCore.ParentsHome(ms, true);
                    if (fixedAnswer != BabysitPetsCore.ParentsHome(ms, false)) PatchCounters()[kBspParents]++;
                    return fixedAnswer;
                }
                catch (Exception) { PatchCounters()[kBspErrors]++; return ParentsOrig(); }
            }
            public bool ParentsOrig() { return false; } // receives BabysitterSituationBase.ParentsAreHome
        }

        // Swapped onto Babysitter.ChildrenExist(Lot).
        public class BspChildrenHook
        {
            public static bool ChildrenHook(Lot lot)
            {
                if (!ShortcutOn("babysitpets") || lot == null) return ChildrenOrig(lot);
                try
                {
                    List<BabysitPetsCore.Member> ms = BspMembers(Babysitter.GetExtendedHouseholdSims(lot), lot);
                    if (!BabysitPetsCore.AnyPet(ms)) return ChildrenOrig(lot);
                    bool fixedAnswer = BabysitPetsCore.ChildrenExist(ms, true);
                    if (fixedAnswer != BabysitPetsCore.ChildrenExist(ms, false)) PatchCounters()[kBspChildren]++;
                    return fixedAnswer;
                }
                catch (Exception) { PatchCounters()[kBspErrors]++; return ChildrenOrig(lot); }
            }
            public static bool ChildrenOrig(Lot lot) { return false; } // receives Babysitter.ChildrenExist
        }

        // Swapped onto Lot.CheckIfLotNeedsBabysitter: `this` is EA's lot. With a pet in the household, EA's test without the
        // pets, then EA's own request call (Babysitter.Instance.MakeServiceRequest, immediate).
        public class BspNeedsHook
        {
            public bool NeedsHook()
            {
                if (!ShortcutOn("babysitpets")) return NeedsOrig();
                bool needs;
                Lot lot;
                try
                {
                    lot = (Lot)(object)this;
                    if (lot.Household == null) return NeedsOrig();
                    List<BabysitPetsCore.Member> ms = BspMembers(lot.Household.Sims, lot);
                    if (!BabysitPetsCore.AnyPet(ms)) return NeedsOrig();
                    needs = BabysitPetsCore.NeedsSitter(ms, true);
                    if (needs != BabysitPetsCore.NeedsSitter(ms, false)) PatchCounters()[kBspNeeds]++;
                }
                catch (Exception) { PatchCounters()[kBspErrors]++; return NeedsOrig(); }
                if (!needs) return false;
                Babysitter b = Babysitter.Instance;
                if (b == null) return false;
                b.MakeServiceRequest(lot, true, ObjectGuid.InvalidObjectGuid, true);
                return true;
            }
            public bool NeedsOrig() { return false; } // receives Lot.CheckIfLotNeedsBabysitter
        }

        // Swapped onto Babysitter.CanAttendToSim(Sim).
        public class BspAttendHook
        {
            public static bool AttendHook(Sim sim)
            {
                bool ea = AttendOrig(sim);
                if (!ea || sim == null || !ShortcutOn("babysitpets")) return ea;
                try
                {
                    if (BabysitPetsCore.CanAttend(sim.IsPet, ea, true)) return ea;
                    PatchCounters()[kBspAttend]++;
                    return false;
                }
                catch (Exception) { PatchCounters()[kBspErrors]++; return ea; }
            }
            public static bool AttendOrig(Sim sim) { return false; } // receives Babysitter.CanAttendToSim
        }
    }
}
