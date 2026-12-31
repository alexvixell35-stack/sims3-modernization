using System;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.RealEstate;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // propertyworth (docs/12665), ON by default (EA bug). No tuning change.
    // A packed family cannot take its businesses and second homes along. Bin.ExportHousehold pays their worth into the copy's cash when the family is saved without its
    // house, and forgets it when the house is saved too. The phone forgets it as well when it checks the money for a move to another town, although the move
    // window counts it and the packing pays it.
    // The money goes to the copy only. EA raises the family's funds, calls SendObjectsToProperLot, packs, and puts back the number it noted before: the worth is added
    // inside that stretch, so EA's own step takes it off again. The copy beside the original has the cash and no property, as without the house.
    // secondhomevalue (#2369) hooks ExportHousehold too, for the case without the house; the hooks stack and neither needs the other.
    public static partial class Fixes
    {
        const int kPwt = 121560;  // worth left out (off) / counted (on) / errors
        static Household sPwtPacking;
        static int sPwtAdded;

        static void ApplyPropertyWorth()
        {
            Type town = typeof(Bin).Assembly.GetType("Sims3.Gameplay.EditTownModel");  // internal
            if (town == null) AppliedLog().Add("propertyworth: not found: EditTownModel");
            else Patch(town, "SendObjectsToProperLot", new Type[] { typeof(Lot) }, typeof(PwtFundsHook), "SendHook", "SendOrig");
            Patch(typeof(Bin), "ExportHousehold", new Type[] { typeof(Household), typeof(bool), typeof(bool) }, typeof(PwtPackHook), "PackHook", "PackOrig");
            Patch(typeof(MovingWorldsModel), "ValidateHouseholdFundsForMove", new Type[] { typeof(Sim) }, typeof(PwtMoveHook), "FundsHook", "FundsOrig");
        }

        // What EA pays for the properties when they are left behind. The house the family lives in is paid for by its own line.
        static int PwtWorth(Household h)
        {
            int sum = 0;
            if (h.RealEstateManager == null) return 0;
            WorldName world = GameUtils.GetCurrentWorld();
            foreach (PropertyData p in h.RealEstateManager.AllProperties)
                if (h.LotHome == null || p.LotId != h.LotHome.LotId || p.World != world) sum += p.TotalValue;
            return sum;
        }

        static bool PwtTurn() { bool on = ShortcutOn("propertyworth"); PatchCounters()[on ? kPwt + 1 : kPwt]++; return on; }

        public class PwtPackHook
        {
            public string PackHook(Household household, bool includeLotContents, bool isMovingPacked)
            {
                if (!includeLotContents || household == null) return PackOrig(household, includeLotContents, isMovingPacked);
                bool done = false;
                sPwtPacking = household;
                sPwtAdded = 0;
                try
                {
                    string r = PackOrig(household, includeLotContents, isMovingPacked);
                    done = true;
                    return r;
                }
                finally
                {
                    // Broken off in the middle: EA has not put its number back, so ours goes at least.
                    if (!done && sPwtAdded > 0) household.SetFamilyFunds(household.FamilyFunds - sPwtAdded, false);
                    sPwtPacking = null;
                    sPwtAdded = 0;
                }
            }
            public string PackOrig(Household household, bool includeLotContents, bool isMovingPacked) { return null; } // receives Bin.ExportHousehold
        }

        public static class PwtFundsHook
        {
            public static bool SendHook(Lot lot)
            {
                bool r = SendOrig(lot);
                Household h = sPwtPacking;
                if (h == null || sPwtAdded != 0 || lot == null || lot != h.LotHome) return r;
                try
                {
                    int worth = PwtWorth(h);
                    if (worth <= 0 || !PwtTurn()) return r;
                    int had = h.FamilyFunds;
                    h.SetFamilyFunds(had + worth, false);
                    sPwtAdded = h.FamilyFunds - had;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPwt + 2]++; }
                return r;
            }
            public static bool SendOrig(Lot lot) { return false; } // receives EditTownModel.SendObjectsToProperLot
        }

        public static class PwtMoveHook
        {
            public static bool FundsHook(Sim a)
            {
                if (FundsOrig(a)) return true;
                try
                {
                    int worth = PwtWorth(a.Household);
                    if (worth <= 0) return false;
                    int sum = a.Household.FamilyFunds + worth;
                    if (a.LotHome != null) sum += World.GetUnfurnishedLotWorth(a.LotHome.LotId);
                    return sum >= MovingWorldsModel.kMinSimoleonsToMove && PwtTurn();
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPwt + 2]++; return false; }
            }
            public static bool FundsOrig(Sim a) { return false; } // receives MovingWorldsModel.ValidateHouseholdFundsForMove
        }
    }
}
