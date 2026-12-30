// mutant: ["household Sim changed without the hh switch","return on && (hhOn || !player)","return on"]
// mutant: ["hh switch alone acts","return on && (hhOn","return (on || hhOn) && (hhOn"]
// mutant: ["lead swap for a selectable initiator","askedForADate && !initiatorSelectable","askedForADate"]
// mutant: ["lead swap with a grouped initiator"," && !initiatorGrouped",""]
// mutant: ["lead swap while another household Sim leads"," && !householdLeads",""]
// mutant: ["lead swap without EA's swapped start test"," && canStartSwapped",""]
// mutant: ["jilt reset for a married pair","(propose || commit) && !marry","(propose || commit)"]
// mutant: ["early neutral date stays neutral","if (l == kNeutral) l = kUnhappy;","if (l == kNeutral) l = kNeutral;"]
// mutant: ["stay-over date not happy","else if (reason == kAskToStayOver) l = kHappy;","else if (reason == kAskToStayOver) l = kNeutral;"]
// mutant: ["early stay-over shows the notice","reason != kAskToStayOver || !early","true"]
// mutant: ["fix result for a non-selectable participant","return scored && participantSelectable","return scored"]
// mutant: ["group join lowers a motive","after < before ? before : after","after"]
// mutant: ["teen and adult may date","(aYaPlus && bYaPlus) || (aTeen && bTeen)","(aYaPlus || aTeen) && (bYaPlus || bTeen)"]
// mutant: ["cooldown ignores an exempt asker","return !askerExempt && hoursSince","return hoursSince"]
// mutant: ["call not blocked between enemies","|| enemies ",""]
// mutant: ["Declare Nemesis offered to a spouse"," || ltr == kSpouse",""]
// mutant: ["phone call let through on the receiver's trait","callerExempt ? kPhoneLift : kPhoneBlock","callerExempt ? kPhoneLift : kPhoneEa"]
// mutant: ["ceremony listener added twice","return !fieldSet && target","return target"]
namespace Ts3Fixes
{
    // Game-independent rules of the dating fixes (DatingFix.cs, docs/2050). Self-check: tools/selftest/datingfix.
    public static class DatingFixCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // ---- 1. datenpcask ----
        // An NPC asked a selectable Sim on a date (AttractionDateCall, or the NPC's accepted Ask on Date): the selectable Sim
        // leads. Only when EA's own call with the two Sims swapped builds the same thing, a new two-Sim date: neither Sim is
        // in a group, no other Sim of the selectable Sim's household leads one (EA refuses a second household group), and
        // EA's start test passes in the swapped order (it is stricter for an NPC receiver: work, energy, ghost).
        public static bool LeadSwap(bool askedForADate, bool initiatorSelectable, bool receiverSelectable, bool initiatorGrouped,
            bool receiverGrouped, bool householdLeads, bool canStartSwapped)
        {
            return askedForADate && !initiatorSelectable && receiverSelectable && !initiatorGrouped && !receiverGrouped && !householdLeads && canStartSwapped;
        }

        // ---- 2. jiltbreakup ----
        // After Cancel Wedding (a jilter): EA's break-up bit reset (Relationship.SetInteractionBitsAfterBreakup) when the
        // engagement or commitment bit is still set and the pair is not married.
        public static bool JiltReset(bool jilter, bool propose, bool commit, bool marry) { return jilter && (propose || commit) && !marry; }

        // ---- 3. dateresult ----
        public const int kUnhappy = -1, kNeutral = 0, kHappy = 1;  // GroupingSituation.HappinessLevel
        public const int kNoResult = -99;
        // GroupingSituation.LeavingReasons values the date level reads
        public const int kSimDestroyed = 2, kMood = 4, kAskToStayOver = 11, kPdaWithOther = 12;

        // EA's level for a Sim leaving its date (ScoreDateParticipant with the Sim in the date): early = the date ran less
        // than kMinimumTimeForSuccessfulDate hours; count = group size.
        public static int DateLevel(int baseLevel, bool early, int count, int reason)
        {
            int l = baseLevel;
            if (early) { if (l == kNeutral) l = kUnhappy; else if (l == kHappy) l = kNeutral; }
            else if (count > 2 && l == kHappy) l = kNeutral;
            if (reason == kSimDestroyed) l = kNeutral;
            else if (reason == kAskToStayOver) l = kHappy;
            else if (reason == kPdaWithOther || reason == kMood) l = kUnhappy;
            return l;
        }

        // EA's third ShowDateGroupResult argument: the notice, except a stay-over that ended an early date
        public static bool DateTns(int reason, bool early) { return reason != kAskToStayOver || !early; }

        // EA shows the date result only when the leaving Sim is not selectable (its `participant.IsSelectable` return sits
        // above the result, where it was meant to keep the go-home switch off selectable Sims).
        public static bool EaResult(bool scored, bool participantSelectable, bool inDate, bool otherSelectable, bool show)
        {
            return scored && !participantSelectable && inDate && otherSelectable && show;
        }

        // The result this fix adds: the same call for a selectable Sim leaving a date with another selectable Sim.
        public static bool FixResult(bool scored, bool participantSelectable, bool inDate, bool otherSelectable, bool show)
        {
            return scored && participantSelectable && inDate && otherSelectable && show;
        }

        // ---- 4. groupmotiveraise ----
        // Joining a group sets Fun and Social to kMax(Date)MotiveValue (shipped 10): raise-only, as EA does for the other four
        // motives (UpdateMotiveIfNecessary).
        public static float RaiseOnly(float before, float after) { return after < before ? before : after; }

        // ---- 5. attractioncallgate ----
        // CanGoOnDate's age rule: both young adult or older, or both teens.
        public static bool DateAge(bool aYaPlus, bool bYaPlus, bool aTeen, bool bTeen) { return (aYaPlus && bYaPlus) || (aTeen && bTeen); }

        // The bad-date cooldown as Ask on Date tests it in person: the asker is exempt with Hopeless Romantic or Raspberry Romance.
        public static bool Cooldown(float hoursSince, float cooldownHours, bool askerExempt) { return !askerExempt && hoursSince < cooldownHours; }

        // The NPC's daily attraction date call is skipped below the gift / love-letter liking floor (kAttractionLTRThresholds[0]),
        // between enemies, for an age pair EA's date test refuses, or in the bad-date cooldown.
        public static bool CallBlocked(float liking, float minLiking, bool enemies, bool ageOk, bool cooldown)
        {
            return liking < minLiking || enemies || !ageOk || cooldown;
        }

        // ---- 6. nemesispartner ----
        public const int kPartner = 15, kFiancee = 16, kSpouse = 17;  // Sims3.UI.Controller.LongTermRelationshipTypes

        // Declare Nemesis is hidden while the pair is going steady, engaged or married: its LTR bits drop the commitment and
        // engagement bits without EA's break-up path (no HeartBroken, no ex), and do nothing visible to a spouse.
        public static bool NemesisHidden(int ltr) { return ltr == kPartner || ltr == kFiancee || ltr == kSpouse; }

        // ---- 7. phonedatecooldown ----
        public const int kPhoneEa = 0, kPhoneLift = 1, kPhoneBlock = 2;

        // The phone's Ask on Date test exempts the receiver (Hopeless Romantic); in person the asker is exempt (Hopeless
        // Romantic or Raspberry Romance). Lift = EA blocks a caller exempt in person; block = EA lets a caller through only
        // because of the receiver's trait.
        public static int PhoneWhat(bool cooldown, bool receiverExempt, bool callerExempt)
        {
            if (!cooldown || receiverExempt == callerExempt) return kPhoneEa;
            return callerExempt ? kPhoneLift : kPhoneBlock;
        }

        // ---- 8. ceremonylisten ----
        // EA's WeddingCeremony.PostLoad re-adds a listener only when the field is set and not completed; both fields are
        // [Persistable(false)], so after a load they are null and nothing is re-added.
        public static bool EaReArm(bool fieldSet, bool completed) { return fieldSet && !completed; }

        // The fix re-adds a listener that is missing, as the constructor adds it (the arch one only with an arch).
        public static bool ReArm(bool fieldSet, bool target) { return !fieldSet && target; }
    }
}
