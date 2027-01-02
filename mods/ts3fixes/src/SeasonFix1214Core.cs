namespace Ts3Fixes
{
    // Game-independent rules of the Seasons fixes (SeasonFix1214.cs, docs/2045). Self-check: tools/selftest/seasonfix1214.
    public static class SeasonFix1214Core
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // ---- 1. kissboothpay ----
        // KissingBooth.AskToBeKissed.Run, Target (the attendant) selectable and the customer not: EA calls
        // Actor.ModifyFunds(+cost), so the NPC customer is paid. True = this ModifyFunds is that credit: it goes to the attendant.
        public static bool KissRedirect(bool askToBeKissed, bool customerSelectable, bool attendantSelectable, bool attendantAtBooth, int delta)
        {
            return askToBeKissed && !customerSelectable && attendantSelectable && attendantAtBooth && delta > 0;
        }

        // ---- 2. lovetesteroccult ----
        // LoveTesterMachine.UseWith: EA tests HasOccultType(None), which is (types & 0) != 0 and never true. Meant: one Sim
        // has the occult type, the other has none.
        public static bool OccultWithHuman(int aTypes, int bTypes, int occult)
        {
            return ((aTypes & occult) != 0 && bTypes == 0) || ((bTypes & occult) != 0 && aTypes == 0);
        }

        // ---- 3. giftodds ----
        // GiftPile.CreateGift compares one roll with the running sums bad, bad + age, bad + age + trait; whatever is left
        // over is the general gift. The factor that brings the three shares down to a sum of 1 when they sum to more
        // (1 when they fit, or when the sum is not a usable number).
        public static float GiftScale(float bad, float age, float trait)
        {
            float s = bad + age + trait;
            if (!(s > 1.0001f) || float.IsInfinity(s)) return 1f;  // a sum of 1 written as 0.2 + 0.3 + 0.5 rounds above 1
            return 1f / s;
        }

        public const int kGiftBad = 0, kGiftAge = 1, kGiftTrait = 2, kGiftMisc = 3;

        // EA's tier tests for one roll (the Lucky / Unlucky delta already added). hasAge / hasTrait: the Sim has a gift list
        // for the tier (sAgeGifts has the age, a trait of the Sim is in sTraitGifts); a tier without a list falls through.
        public static int GiftTier(float roll, float bad, float age, float trait, bool hasAge, bool hasTrait)
        {
            if (roll < bad) return kGiftBad;
            if (roll < bad + age && hasAge) return kGiftAge;
            if (roll < bad + age + trait && hasTrait) return kGiftTrait;
            return kGiftMisc;
        }

        // ---- 3b. giftpileempty ----
        // GiftPile.OpenNextGift's pick: mSimsReady[0] with no current Sim, else the one after the current Sim (wrapping).
        // An index not below count is EA's ArgumentOutOfRangeException (count 0).
        public static int GiftNextIndex(bool hasCurrent, int indexOfCurrent, int count)
        {
            if (!hasCurrent) return 0;
            int n = indexOfCurrent + 1;
            return n >= count ? 0 : n;
        }

        public static bool GiftOpenSkip(int readyCount) { return readyCount == 0; }

        // ---- 4. snowdayoff ----
        // At the two-hour alarm, after EA's handler: a snow day EA has just decided (reach = EA got past its early returns)
        // takes EA's holiday day off, unless a day off is already pending.
        public static bool SnowDayOff(bool reach, bool snowDay, bool hasLeave) { return reach && snowDay && !hasLeave; }

        // Hours until EA's "snow day" text ends (GetHoursUntilWorkString: until `after` hours past the end of school); 0 or less:
        // it has ended. A minute is added, so that the text is gone when the flag goes.
        public static float SnowFlagHours(float now, float finish, float after)
        {
            float left = finish + after - now;
            return left <= 0f ? 0f : left + 1f / 60f;
        }

        // Is a set flag one of today? Only from EA's decision (two hours before school) to the end of the text, on a school day.
        public static bool SnowFlagToday(bool schoolDay, float now, float start, float finish, float after) { return schoolDay && now >= start - 2f && now < finish + after; }

        // EA's end-of-day test for the "skipped school" event (ShouldHaveWorkedToday is a work hour without leave).
        public static bool SkippedSchoolEvent(bool workDay, bool hasLeave, bool skipped) { return workDay && !hasLeave && skipped; }

        // ---- 5. snowballhitchance ----
        // EA's DetermineHitChance reads the negative traits and buffs on the target (a Clumsy target is harder to hit).
        // The fix reads them on the thrower: EA's result moved by the per-trait and per-buff modifiers for the difference.
        public static float HitChance(float ea, float modTrait, int throwerTraits, int targetTraits, float modBuff, int throwerBuffs, int targetBuffs)
        {
            return ea + modTrait * (throwerTraits - targetTraits) + modBuff * (throwerBuffs - targetBuffs);
        }

        // ---- 6. insideoutsidespam ----
        // HealthManager's inside/outside listener: skip an event that finds the Sim in the state it had at its last event
        // (SimUpdate sends one every update while a Sim is protected from the sun). A Sim never seen runs EA's listener.
        public static bool IoSkip(bool seen, bool lastInside, bool inside) { return seen && lastInside == inside; }

        // ---- 7. vaccinationfill ----
        // BringRandomSimsToSession's second call when the sick NPCs did not fill the request: EA asks for num again; the
        // fix asks for the rest.
        public static int VacSecond(int num, int routed)
        {
            int rest = num - routed;
            return rest < 0 ? 0 : rest;
        }

        // The how-manyth Lot.RouteRandomNPCSimsHere call for the session's lot while its BringRandomSimsToSession runs: 1 = the
        // first pass, 2 = the one whose count the fix cuts, 0 = one EA's method does not make.
        public static int VacCall(int call) { return call == 1 || call == 2 ? call : 0; }

        // Of v0.3.6, used only by the kept released body. The Lot.RouteRandomNPCSimsHere call seen while a session's BringRandomSimsToSession runs: 1 = its sick pass,
        // 2 = its any-NPC pass (the one whose count the fix cuts), 0 = a call with another situation's or method's test.
        public static int VacPass(bool sameSession, bool sickTest, bool anyTest)
        {
            if (!sameSession) return 0;
            if (sickTest) return 1;
            return anyTest ? 2 : 0;
        }
    }
}
// mutant: ["the second pass asks for num again (EA)", "int rest = num - routed;", "int rest = num;"]
// mutant: ["the rest can go negative", "return rest < 0 ? 0 : rest;", "return rest;"]
// mutant: ["another session's route call is cut", "if (!sameSession) return 0;", ""]
// mutant: ["any other test counts as the any-NPC pass", "return anyTest ? 2 : 0;", "return 2;"]
// mutant: ["the sick pass's count is cut", "if (sickTest) return 1;", "if (sickTest) return 2;"]
