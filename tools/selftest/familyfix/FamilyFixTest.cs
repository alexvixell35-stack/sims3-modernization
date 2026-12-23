using System;
using Ts3Fixes;

// Offline checks of FamilyFixCore (mods/ts3fixes/src/FamilyFix.cs, docs/2030). The mutant rows are EA's own formulas:
// each one must give the broken number the fix is there to change. Shipped tuning: kMovePerPersonPrecentage 0.3,
// kMinMoneyTransferred 0, kMaxMoneyTransferredNormal 5000, kMaxMoneyTransferredRich 20000.
static class FamilyFixTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // EA's marriage source side when the NPC family gives: the base is Math.Min(funds, cap) (0 when homeless)
    static int EaMarrySource(int funds, bool homeless, int cap, int members, int moved)
    {
        int eaBase = homeless ? 0 : Math.Min(funds, cap);
        return FamilyFixCore.SourceAfterGive(eaBase, FamilyFixCore.Transfer(moved, FamilyFixCore.Share(0.3f, true, members), funds, cap, 0));
    }

    static int FixMarrySource(int funds, int cap, int members, int moved)
    {
        return FamilyFixCore.SourceAfterGive(funds, FamilyFixCore.Transfer(moved, FamilyFixCore.Share(0.3f, true, members), funds, cap, 0));
    }

    // EA's marriage target side when the NPC family gives: the share counts the receiving household, of the capped base
    static int EaMarryTarget(int funds, bool homeless, int cap, int receiverMembers, int moved, int targetFunds)
    {
        int eaBase = homeless ? 0 : Math.Min(funds, cap);
        return targetFunds + FamilyFixCore.Transfer(moved, FamilyFixCore.Share(0.3f, true, receiverMembers), eaBase, cap, 0);
    }

    // the fix: the household gains the source side's transfer (the giver's share of the real funds, EA's cap)
    static int FixMarryTarget(int funds, int cap, int giverMembers, int moved, int targetFunds)
    {
        return targetFunds + FamilyFixCore.Transfer(moved, FamilyFixCore.Share(0.3f, true, giverMembers), funds, cap, 0);
    }

    // EA's in-law test on a sibling: no partner type
    static bool EaLink(bool direct, bool spouseLink) { return direct || spouseLink; }

    // EA's RandomUtil.GetWeightedRandomObjectFromList loop for a roll in [0, total]
    static int EaPick(float[] w, float roll)
    {
        float sum = 0f;
        for (int j = 0; j < w.Length; j++) { sum += w[j]; if (roll <= sum) return j; }
        return -1;
    }

    static int Main()
    {
        // household gate
        Check(FamilyFixCore.Applies(true, false, false) && FamilyFixCore.Applies(true, true, false), "base switch: non-household Sims");
        Check(!FamilyFixCore.Applies(true, false, true), "base switch alone: not the player's household");
        Check(FamilyFixCore.Applies(true, true, true), "both switches: the player's household too");
        Check(!FamilyFixCore.Applies(false, true, true) && !FamilyFixCore.Applies(false, true, false), "hh switch alone does nothing");

        // 1. marrymovefunds
        Check(EaMarrySource(30000, false, 5000, 3, 1) == 0, "mutant (EA): a family with 30000 and 3 members ends with 0");
        Check(FixMarrySource(30000, 5000, 3, 1) == 25000, "fix: the family keeps 30000 - 5000");
        Check(FamilyFixCore.Transfer(1, FamilyFixCore.Share(0.3f, true, 3), 30000, 5000, 0) == 5000, "the transfer is EA's capped 5000 either way");
        Check(EaMarrySource(100000, false, 20000, 4, 1) == 0 && FixMarrySource(100000, 20000, 4, 1) == 80000, "rich family: EA 0, fix 100000 - 20000");
        Check(EaMarrySource(4000, true, 5000, 2, 1) == 0 && FixMarrySource(4000, 5000, 2, 1) == 2800, "homeless family: EA 0, fix 4000 - 1200");
        Check(EaMarrySource(3000, false, 5000, 3, 1) == FixMarrySource(3000, 5000, 3, 1), "funds under the cap: EA was right, same result");
        Check(FamilyFixCore.MarryBaseSwap(true, false, false, 30000, 5000), "marriage, funds over the cap: swapped");
        Check(!FamilyFixCore.MarryBaseSwap(false, false, false, 30000, 5000), "not a marriage: EA's base");
        Check(!FamilyFixCore.MarryBaseSwap(true, true, false, 30000, 5000), "tourist family (not DoMarriageMove): EA's base");
        Check(!FamilyFixCore.MarryBaseSwap(true, false, true, 30000, 5000), "NPC service household: EA's base");
        Check(!FamilyFixCore.MarryBaseSwap(true, false, false, 3000, 3000), "base already the funds: nothing to do");
        Check(FamilyFixCore.SourceAfterGive(100, 500) == 0, "never below 0, as EA");

        // 2. movesharegiver
        float giver = FamilyFixCore.Share(0.3f, true, 2), receiver = FamilyFixCore.Share(0.3f, true, 5);
        Check(giver == 0.3f && receiver == 0.2f, "shares: 2 members 0.3, 5 members 0.2");
        int lost = FamilyFixCore.Transfer(1, giver, 10000, 50000, 0);
        int eaGain = FamilyFixCore.Transfer(1, receiver, 10000, 50000, 0);
        Check(lost == 3000 && eaGain == 2000, "mutant (EA): the giver loses 3000, the receiver gains 2000");
        Check(FamilyFixCore.Transfer(1, giver, 10000, 50000, 0) == lost, "fix: the receiver gains what the giver loses");
        Check(FamilyFixCore.Share(0.3f, true, 3) == FamilyFixCore.Share(0.3f, true, 2), "both under 4 members: EA's shares already agree");
        Check(FamilyFixCore.Share(0.3f, false, 0) == 0.3f && FamilyFixCore.Share(0.3f, true, 0) == 0.3f, "no household or 0 members: the tunable, as EA");
        Check(FamilyFixCore.Transfer(2, 0.25f, 8000, 50000, 0) == 4000, "two Sims moved: twice the share");
        Check(FamilyFixCore.Transfer(1, 0.3f, 100000, 5000, 0) == 5000, "EA's cap");
        Check(FamilyFixCore.Transfer(1, 0.1f, 500, 5000, 1000) == 500 && FamilyFixCore.Transfer(1, 0.1f, 5000, 5000, 1000) == 1000, "EA's floor: min(kMin, funds)");
        Check(FamilyFixCore.Transfer(1, 0.3f, 0, 5000, 0) == 0, "no money: nothing moves");

        // the funds probe's test: Ask to Move In (real base 10000, a family of 2 gives 1 to a household of 5 with 8000)
        Check(!FamilyFixCore.FundsOk(10000, 10000 - lost, 8000, 8000 + eaGain), "mutant (EA): the family loses 3000, the household gains 2000");
        Check(FamilyFixCore.FundsOk(10000, 10000 - lost, 8000, 8000 + lost), "fix: what the family loses the household gains");
        // marriage target side (marrymovefunds + hh): the household gains EA's source-side transfer of the real funds.
        // Measured in play (ball-1214e): a family of 4 with 66128 (rich cap 20000) gives 1 to a household of 2 with 25919.
        Check(EaMarrySource(66128, false, 20000, 4, 1) == 3468 && EaMarryTarget(66128, false, 20000, 2, 1, 25919) == 31919,
            "mutant (EA), as measured: src 3468, tgt 31919 (the family loses 62660, the household gains 6000)");
        Check(FixMarrySource(66128, 20000, 4, 1) == 49596 && EaMarryTarget(66128, false, 20000, 4, 1, 25919) == 30919,
            "mutant (0050d1e54, giver's share of the capped base), as measured: src 49596, tgt 30919 (11532 lost)");
        Check(FixMarryTarget(66128, 20000, 4, 1, 25919) == 42451 && FamilyFixCore.FundsOk(66128, 49596, 25919, 42451),
            "fix: tgt 42451, the household gains the 16532 the family loses");
        Check(FixMarryTarget(30000, 5000, 3, 1, 8000) == 13000 && EaMarryTarget(30000, false, 5000, 2, 1, 8000) == 9500
            && FamilyFixCore.FundsOk(30000, FixMarrySource(30000, 5000, 3, 1), 8000, 13000), "normal cap: the household gains up to 5000 (EA 0.3 x 5000 = 1500)");
        Check(EaMarryTarget(4000, true, 5000, 2, 1, 8000) == 8000 && FixMarryTarget(4000, 5000, 2, 1, 8000) == 9200
            && FamilyFixCore.FundsOk(4000, FixMarrySource(4000, 5000, 2, 1), 8000, 9200), "homeless family: EA's household gains 0, the fix the 1200 the family loses");
        Check(FamilyFixCore.FundsOk(3000, FixMarrySource(3000, 5000, 3, 1), 8000, FixMarryTarget(3000, 5000, 3, 1, 8000)), "marriage under the cap: conserved");
        Check(FamilyFixCore.MarryTargetReal(true, false, false) && !FamilyFixCore.MarryTargetReal(false, false, false)
            && !FamilyFixCore.MarryTargetReal(true, true, false) && !FamilyFixCore.MarryTargetReal(true, false, true),
            "target side: marriages only, not a tourist family or the NPC service household");

        // 3. inlawmarriedonly
        Check(FamilyFixCore.InLawLink(false, true, false) == false, "fix: a steady / engaged partner of an aunt is no uncle");
        Check(EaLink(false, true), "mutant (EA): sibling == x || sibling.Spouse == x makes him one");
        Check(FamilyFixCore.InLawLink(false, true, true), "a spouse of an aunt: uncle");
        Check(FamilyFixCore.InLawLink(true, false, false) && FamilyFixCore.InLawLink(true, true, false), "a blood uncle stays one");
        Check(!FamilyFixCore.InLawLink(false, false, true), "no link: no in-law");

        // 4. newbornparentltr (LongTermRelationshipTypes order: Undefined 0, Stranger 1, Acquaintance 2, Disliked 3,
        // DistantFriend 4, Friend 5, GoodFriend 6, BestFriend 7, OldFriend 8, BestFriendsForever 9)
        const int undef = 0, acquaintance = 2, friend = 5, good = 6, bff = 9;
        Check(FamilyFixCore.RaiseState(undef, friend) && FamilyFixCore.RaiseState(acquaintance, friend), "no relationship or Acquaintance: raised to Friend");
        Check(!FamilyFixCore.RaiseState(friend, friend), "already Friend: left alone");
        Check(!FamilyFixCore.RaiseState(good, friend) && !FamilyFixCore.RaiseState(bff, friend), "higher: never lowered");
        const int disliked = 3;
        Check(FamilyFixCore.BirthRaises(undef, undef, 1, friend) == 1 && FamilyFixCore.BirthRaises(acquaintance, bff, 1, friend) == 1, "mother raised once per baby, the father's state does not matter");
        Check(FamilyFixCore.BirthRaises(good, undef, 1, friend) == 0 && FamilyFixCore.BirthRaises(bff, undef, 2, friend) == 0, "mother already higher: never lowered, no raise");
        Check(FamilyFixCore.BirthRaises(friend, undef, 1, friend) == 0, "mother already Friend: left alone");
        Check(FamilyFixCore.BirthRaises(undef, undef, 3, friend) == 3 && FamilyFixCore.BirthRaises(undef, undef, 2, friend) == 2, "multiples: one raise per baby, the mother only");
        Check(FamilyFixCore.BirthRaises(good, undef, 1, friend) == 0 && FamilyFixCore.BirthRaises(good, disliked, 1, friend) == 0, "father untouched, also an estranged one (Disliked / none): no raise for him");
        Check(FamilyFixCore.BirthRaises(undef, disliked, 1, friend) == 1 && FamilyFixCore.BirthRaises(undef, undef, 0, friend) == 0, "estranged father adds nothing; no baby, no raise");

        // 5. paparazzizeroweight
        float[] zero = new float[] { 0f, 0f, 0f, 0f };
        Check(EaPick(zero, 0f) == 0, "mutant (EA): all weights 0, the first lot of AllLots");
        Check(EaPick(new float[] { 0f, 0.2f, 0f }, 0.1f) == 1, "a weighted lot wins when there is one");
        Check(FamilyFixCore.PapChoice(0f, true, 3) == FamilyFixCore.kPapStay, "fix: total 0 on a lot: stay");
        Check(FamilyFixCore.PapChoice(0f, false, 3) == FamilyFixCore.kPapCommunity, "fix: total 0 on the street: a random community lot");
        Check(FamilyFixCore.PapChoice(0f, false, 0) == FamilyFixCore.kPapEa, "no community lot: EA's lot");
        Check(FamilyFixCore.PapChoice(0.2f, true, 3) == FamilyFixCore.kPapEa && FamilyFixCore.PapChoice(0.2f, false, 0) == FamilyFixCore.kPapEa, "a weight above 0: EA's pick");
        Check(FamilyFixCore.PapChoice(float.NaN, true, 3) == FamilyFixCore.kPapStay && FamilyFixCore.PapChoice(-1f, true, 3) == FamilyFixCore.kPapStay, "NaN or negative total: degenerate too");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
