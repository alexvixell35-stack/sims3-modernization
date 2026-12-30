using System;

// mutant: ["apartment home value credited twice","hasTargetLot && !apartment","hasTargetLot"]
// mutant: ["home value credited when the family list is not empty","targetListCount == 0 && hasTargetLot","hasTargetLot"]
// mutant: ["home value credited without a moving source","sourceListCount > 0 && ",""]
// mutant: ["inventory handed to itself","return other == emptied ? null : other;","return other;"]
// mutant: ["preselected household's inventory to the receiver","else if (emptied == preselected) other = source;","else if (emptied == preselected) other = receiving;"]
// mutant: ["staying pupil on the target side re-instantiated"," || (inTargetList && inReceivingHousehold)",""]
// mutant: ["auto-move into an occupied lot","residential && !hasHousehold","residential"]
// mutant: ["auto-move into a player-reserved lot"," && !reservedForPlayer",""]
// mutant: ["auto-move into a dormitory"," && !dormitory",""]
// mutant: ["inventory kept on a move to the bin","return autoMove && !hasTargetLot","return !hasTargetLot"]
// mutant: ["kick-out branch in a marriage move","sellHomeBranch || marriageMove ||","sellHomeBranch ||"]
// mutant: ["kick-out branch with a target lot","targetListCount > 0 && !hasTargetLot","targetListCount > 0"]
// mutant: ["typed bio replaced by the old one","string.IsNullOrEmpty(target) && !string.IsNullOrEmpty(source)","!string.IsNullOrEmpty(source)"]
namespace Ts3Fixes
{
    // Game-independent rules of the household-move fixes (MoveFix.cs, docs/2042). The household gate is
    // FamilyFixCore.Applies. Self-check: tools/selftest/movefix.
    public static class MoveFixCore
    {
        // ---- 1. marrymovehomevalue ----
        // GameplayMovingModel.GetHouseholdFunds(true), marriage, branch "the target list is empty" (the player's whole
        // household moves into the family's home and its own home is vacated): EA adds the target lot's cost for an apartment
        // only. A home of any other kind is credited too, with EA's own target-side rule (GameEntryMovingModel :208-217).
        public static bool HomeValueCredit(bool marriageMove, int sourceListCount, int targetListCount, bool hasTargetLot, bool apartment)
        {
            return marriageMove && sourceListCount > 0 && targetListCount == 0 && hasTargetLot && !apartment;
        }

        // ---- 2. marrymoveinventory ----
        // The household that gets the family and fridge inventory of an emptied one: the source's goes to the receiving
        // household, the preselected household's (DoMarriageMove, the sell-home merge) to the source. null: not a pair of the move.
        public static T OtherHousehold<T>(T emptied, T source, T preselected, T receiving) where T : class
        {
            T other = null;
            if (emptied == null) return null;
            if (emptied == source) other = receiving;
            else if (emptied == preselected) other = source;
            return other == emptied ? null : other;
        }

        // ---- 3. boardingmovein ----
        // A pupil listed on a side whose household it already belongs to stays where it is: no removal from the school,
        // no instantiation. EA's move code does both for every listed pupil, staying or moving.
        public static bool PupilStays(bool inSourceList, bool inTargetList, bool inSourceHousehold, bool inReceivingHousehold)
        {
            return (inSourceList && inSourceHousehold) || (inTargetList && inReceivingHousehold);
        }

        // ---- 4. automovelotpick ----
        // MovingSituation.MoveActiveSimsToNPCLot's own test (:397) plus the three exclusions of EA's
        // LotManager.SelectRandomLotForNPCMoveIn (:2770): reserved for the player, apartment, dormitory.
        public static bool AutoMoveLot(bool residential, bool hasHousehold, bool canSupport, bool reservedForPlayer, bool apartment, bool dormitory)
        {
            return residential && !hasHousehold && canSupport && !reservedForPlayer && !apartment && !dormitory;
        }

        // ---- 6. automoveinventory ----
        // Apply (:1107) hands a moving Sim's inventory to a staying Sim whenever there is no target lot. That is right for the
        // bin; an automatic move keeps the Sims in the world, so their inventory stays with them.
        public static bool KeepInventory(bool autoMove, bool hasTargetLot, bool moverInTargetList, bool receiverInSourceList)
        {
            return autoMove && !hasTargetLot && moverInTargetList && receiverInSourceList;
        }

        // ---- 7. kickoutofflot ----
        // Apply's branch "the active household splits off Sims to no lot" (:1247-1253): reached when it is not the sell-home
        // branch, not DoMarriageMove, not the merge into a preselected household, the source side stays active and Sims move.
        public static bool KickOutBranch(bool sellHomeBranch, bool marriageMove, bool sourceIsActive, bool hasPreselected, bool sourceSideActive, int targetListCount, bool hasTargetLot)
        {
            if (sellHomeBranch || marriageMove || (!sourceIsActive && hasPreselected)) return false;
            return sourceSideActive && targetListCount > 0 && !hasTargetLot;
        }

        // ---- 8. movebiokeep ----
        // The sell-home branch (:978) writes the target side's description into the moving household; the dialog leaves it
        // empty unless the player types one. Then the household keeps the description it had.
        public static bool KeepBio(string target, string source)
        {
            return string.IsNullOrEmpty(target) && !string.IsNullOrEmpty(source);
        }
    }
}
