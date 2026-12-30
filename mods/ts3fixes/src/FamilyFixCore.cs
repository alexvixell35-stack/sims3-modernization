using System;

// mutant: ["household Sim changed without the hh switch","return on && (hhOn || !player)","return on"]
// mutant: ["hh switch alone acts","return on && (hhOn","return (on || hhOn) && (hhOn"]
// mutant: ["marriage base swapped when the funds equal EA's base"," && familyFunds != eaBase",""]
// mutant: ["tourist family moved with real funds","marriage && !foreign && !npcHousehold","marriage && !npcHousehold"]
// mutant: ["NPC service household moved with real funds","marriage && !foreign && !npcHousehold","marriage && !foreign"]
// mutant: ["share not capped by the member count","Math.Min(perPerson, 1f / (float)members)","perPerson"]
// mutant: ["transfer not capped at max","t = Math.Min(t, max);",";"]
// mutant: ["minimum transfer ignored","Math.Max(t, Math.Min(min, funds))","t"]
// mutant: ["source funds go negative","Math.Max(baseFunds - transfer, 0)","baseFunds - transfer"]
// mutant: ["funds probe passes a one-sided move","newTarget - targetFunds == funds - newSource","newTarget >= targetFunds"]
// mutant: ["in-law through an unmarried partner","(spouseLink && married)","spouseLink"]
// mutant: ["relationship state lowered","return current < target;","return current != target;"]
// mutant: ["twins raise the mother once","? babies : 0","? 1 : 0"]
// mutant: ["zero-weight paparazzo leaves its lot","if (hasCurrentLot) return kPapStay;","if (false) return kPapStay;"]
// mutant: ["paparazzo with no community lot gets none","communityLots > 0 ? kPapCommunity : kPapEa","kPapCommunity"]
namespace Ts3Fixes
{
    // Game-independent rules of the family-tie, moving-money and paparazzi fixes (FamilyFix.cs, docs/2030).
    // Self-check: tools/selftest/familyfix.
    public static class FamilyFixCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims (and the active household's money). The hh switch alone does nothing.
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // ---- 1. marrymovefunds ----
        // The marriage constructor stores Math.Min(FamilyFunds, cap) (0 for a homeless family) as the source base, and the
        // source side of GetHouseholdFunds subtracts the transfer from it. The real funds go in for the source side when the
        // move is a marriage that DoMarriageMove applies (not a tourist family, not the NPC service household) and they
        // differ from EA's base.
        public static bool MarryBaseSwap(bool marriage, bool foreign, bool npcHousehold, int familyFunds, int eaBase)
        {
            return MarryTargetReal(marriage, foreign, npcHousehold) && familyFunds != eaBase;
        }

        // The target side of the same marriages gains EA's source-side transfer of the real funds (under the cap too: EA's
        // target share counts the receiving household).
        public static bool MarryTargetReal(bool marriage, bool foreign, bool npcHousehold) { return marriage && !foreign && !npcHousehold; }

        // ---- 2. movesharegiver ----
        // EA's per-person share: the tunable, capped at 1 / members of the household it counts; the tunable alone when there
        // is no household (EA's own fallback). 0 members gives 1/0 = infinity, so the tunable, as in EA.
        public static float Share(float perPerson, bool hasHousehold, int members)
        {
            return hasHousehold ? Math.Min(perPerson, 1f / (float)members) : perPerson;
        }

        // EA's transfer arithmetic, the same in every money-moving branch of GameplayMovingModel.GetHouseholdFunds.
        public static int Transfer(int moved, float share, int funds, int max, int min)
        {
            int t = (int)((float)moved * share * (float)funds);
            t = Math.Min(t, max);
            return Math.Max(t, Math.Min(min, funds));
        }

        // EA's source side when the source household gives: what is left, never below 0.
        public static int SourceAfterGive(int baseFunds, int transfer) { return Math.Max(baseFunds - transfer, 0); }

        // The funds probe's test (FamilyFixCheck "funds"): what the source family loses is what the target household gains.
        public static bool FundsOk(int funds, int newSource, int targetFunds, int newTarget) { return newTarget - targetFunds == funds - newSource; }

        // ---- 3. inlawmarriedonly ----
        // A link through a sibling's partner makes an in-law (uncle or aunt by marriage, sibling-in-law) only when that
        // partner is a spouse. EA: direct || spouseLink (Genealogy.Spouse is also the steady and the engaged partner).
        public static bool InLawLink(bool direct, bool spouseLink, bool married) { return direct || (spouseLink && married); }

        // ---- 4. newbornparentltr ----
        // EA's LongTermRelationship.ForceIncreaseState test: raise only a state below the target (enum order), never lower.
        public static bool RaiseState(int current, int target) { return current < target; }

        // Raises one birth makes: the Sim who gives birth is raised once per baby when below Friend. The father's state is
        // not read: EA sets no father relationship at a human birth, so the fix sets none either (Rodney 2026-12-19).
        public static int BirthRaises(int motherState, int fatherState, int babies, int friend)
        {
            return babies > 0 && RaiseState(motherState, friend) ? babies : 0;
        }

        // ---- 5. paparazzizeroweight ----
        public const int kPapEa = 0, kPapStay = 1, kPapCommunity = 2;

        // GetRandomHighCelebrityLevelLot: with every weight 0 EA's weighted pick returns the first lot of LotManager.AllLots.
        // Then the paparazzo keeps the lot it is on, else goes to a random community lot; EA's lot when there is none.
        public static int PapChoice(float totalWeight, bool hasCurrentLot, int communityLots)
        {
            if (totalWeight > 0f) return kPapEa;  // NaN or a negative total is the same degenerate case
            if (hasCurrentLot) return kPapStay;
            return communityLots > 0 ? kPapCommunity : kPapEa;
        }
    }
}
