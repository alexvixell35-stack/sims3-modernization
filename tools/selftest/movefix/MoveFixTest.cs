using System;
using Ts3Fixes;

// Offline checks of MoveFixCore (mods/ts3fixes/src/MoveFix.cs, docs/2042). The mutant rows are EA's own rules: each one
// must give the broken result the fix is there to change.
static class MoveFixTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // GameplayMovingModel.GetHouseholdFunds(true), marriage, target list empty (:1408-1423): the source gains
    // num5 = target funds (+ lot cost for an apartment only) (- furniture worth when packed); credit = the fix's lot cost
    static int MarrySource(int srcFunds, int tgtFunds, bool apartment, int lotCost, bool pack, int furniture, bool credit)
    {
        int num5 = tgtFunds;
        if (apartment || credit) num5 += lotCost;
        if (pack) num5 -= furniture;
        return srcFunds + num5;
    }

    // EA's MoveActiveSimsToNPCLot test (:397)
    static bool EaLot(bool residential, bool hasHousehold, bool canSupport) { return residential && !hasHousehold && canSupport; }

    static int Main()
    {
        // household gate (FamilyFixCore.Applies): the player's household is in every one of these moves
        Check(!FamilyFixCore.Applies(true, false, true), "base switch alone: never the player's household");
        Check(FamilyFixCore.Applies(true, true, true) && !FamilyFixCore.Applies(false, true, true), "hh widens it, alone it does nothing");

        // 1. marrymovehomevalue (player funds 20000 move into a family with 3000; home 80000 with 30000 of furniture)
        bool house = MoveFixCore.HomeValueCredit(true, 3, 0, true, false);
        Check(house, "fix: whole household into the spouse's home, a house: credited");
        Check(MarrySource(3000, 20000, false, 80000, false, 30000, false) == 23000, "mutant (EA): the 80000 home is lost");
        Check(MarrySource(3000, 20000, false, 80000, true, 30000, false) == -7000,
            "mutant (EA): packing charges the household its own furniture (23000 - 30000, the dialog then says it cannot afford it)");
        Check(MarrySource(3000, 20000, false, 80000, false, 30000, house) == 103000, "fix: funds + home value");
        Check(MarrySource(3000, 20000, false, 80000, true, 30000, house) == 73000, "fix, packed: the home without its furniture (Edit Town: GetUnfurnishedCost)");
        Check(!MoveFixCore.HomeValueCredit(true, 3, 0, true, true), "apartment: EA credits it already, no second credit");
        Check(MarrySource(3000, 20000, true, 9000, false, 0, false) == 32000, "apartment: EA's own credit");
        Check(!MoveFixCore.HomeValueCredit(false, 3, 0, true, false), "not a DoMarriageMove: EA");
        Check(!MoveFixCore.HomeValueCredit(true, 3, 1, true, false), "a Sim stays in the home: no credit");
        Check(!MoveFixCore.HomeValueCredit(true, 0, 0, true, false), "empty source list: EA's 0");
        Check(!MoveFixCore.HomeValueCredit(true, 3, 0, false, false), "no home lot: nothing to credit");

        // 2. marrymoveinventory
        object src = new object(), pre = new object(), recv = new object(), stranger = new object();
        Check(MoveFixCore.OtherHousehold(src, src, pre, pre) == pre, "marriage, family emptied: to the player's household");
        Check(MoveFixCore.OtherHousehold(pre, src, pre, pre) == src, "marriage, player's household emptied: to the family");
        Check(MoveFixCore.OtherHousehold(src, src, null, recv) == recv, "merge: the source's to the receiving household");
        Check(MoveFixCore.OtherHousehold(pre, src, pre, pre) == src, "sell-home merge, preselected emptied: to the source");
        Check(MoveFixCore.OtherHousehold(stranger, src, pre, recv) == null, "another household's death: untouched");
        Check(MoveFixCore.OtherHousehold(src, src, pre, src) == null && MoveFixCore.OtherHousehold<object>(null, src, pre, recv) == null, "no pair: untouched");
        Check(MoveFixCore.OtherHousehold(src, src, pre, null) == null, "a new household (unknown here): untouched");

        // 3. boardingmovein
        Check(MoveFixCore.PupilStays(false, true, false, true), "fix: the receiving household's own pupil stays enrolled");
        Check(MoveFixCore.PupilStays(true, false, true, false), "fix: a pupil left in the source household stays enrolled");
        Check(!MoveFixCore.PupilStays(false, true, true, false), "a pupil moving to the receiving household: EA");
        Check(!MoveFixCore.PupilStays(true, false, false, true), "a pupil moving to the source household: EA");
        Check(!MoveFixCore.PupilStays(false, false, true, true), "not listed: EA");

        // 4. automovelotpick
        Check(EaLot(true, false, true) && !MoveFixCore.AutoMoveLot(true, false, true, true, false, false), "mutant (EA): a private lot is picked; fix: skipped");
        Check(EaLot(true, false, true) && !MoveFixCore.AutoMoveLot(true, false, true, false, true, false), "apartment: skipped");
        Check(!MoveFixCore.AutoMoveLot(true, false, true, false, false, true), "dormitory: skipped");
        Check(MoveFixCore.AutoMoveLot(true, false, true, false, false, false), "a plain free house: kept");
        Check(!FamilyFixCore.Applies(true, false, true) && FamilyFixCore.Applies(true, true, true),
            "automovelotpickhh (docs/2048): the player's Sims moving out automatically skip them too; the base switch alone keeps EA's pick for them");
        Check(!MoveFixCore.AutoMoveLot(false, false, true, false, false, false) && !MoveFixCore.AutoMoveLot(true, true, true, false, false, false)
            && !MoveFixCore.AutoMoveLot(true, false, false, false, false, false), "EA's own test still applies");

        // 6. automoveinventory
        Check(MoveFixCore.KeepInventory(true, false, true, true), "fix: automatic move keeps the mover's inventory");
        Check(!MoveFixCore.KeepInventory(false, false, true, true), "bin move: EA hands it to a staying Sim");
        Check(!MoveFixCore.KeepInventory(true, true, true, true), "a chosen lot: EA's loop never gives (mTargetLot != null)");
        Check(!MoveFixCore.KeepInventory(true, false, false, true) && !MoveFixCore.KeepInventory(true, false, true, false), "other givers: EA");

        // 7. kickoutofflot
        Check(MoveFixCore.KickOutBranch(false, false, true, false, true, 2, false), "active household splits Sims off to no lot: the branch");
        Check(!MoveFixCore.KickOutBranch(true, false, true, false, true, 2, false), "sell home: not the branch");
        Check(!MoveFixCore.KickOutBranch(false, true, true, false, true, 2, false), "marriage: not the branch");
        Check(!MoveFixCore.KickOutBranch(false, false, false, true, true, 2, false), "merge into a preselected household: not the branch");
        Check(!MoveFixCore.KickOutBranch(false, false, true, false, true, 2, true), "a chosen lot: EA moves the household in");
        Check(!MoveFixCore.KickOutBranch(false, false, true, false, false, 2, false) && !MoveFixCore.KickOutBranch(false, false, true, false, true, 0, false),
            "target side active, or nobody moving: not the branch");

        // 8. movebiokeep
        Check(MoveFixCore.KeepBio(null, "bio") && MoveFixCore.KeepBio("", "bio"), "fix: the dialog's empty description keeps the household's");
        Check(!MoveFixCore.KeepBio("typed", "bio"), "a description typed in the dialog wins");
        Check(!MoveFixCore.KeepBio(null, null) && !MoveFixCore.KeepBio(null, ""), "nothing to keep");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
