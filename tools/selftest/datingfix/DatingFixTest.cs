using System;
using Ts3Fixes;

// Offline checks of DatingFixCore (mods/ts3fixes/src/DatingFix.cs, docs/2050). The mutant rows are EA's own behaviour:
// each one must give the broken result the fix is there to change.
static class DatingFixTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    const int U = DatingFixCore.kUnhappy, N = DatingFixCore.kNeutral, H = DatingFixCore.kHappy;
    // GroupingSituation.LeavingReasons
    const int Disband = 1, SimDestroyed = 2, UserDirected = 3, Mood = 4, Work = 5, AskToStayOver = 11, PdaWithOther = 12;

    // EA: ScoreDateParticipant returns at once when the leader is not selectable
    static bool EaScored(bool leaderSelectable) { return leaderSelectable; }
    // EA: StartGroupingSituation makes the initiator the leader of a new group
    static bool EaLeaderIsReceiver() { return false; }
    // EA: Cancel Wedding's row has no LTR bits; nothing clears the engagement bit
    static bool EaJiltClears() { return false; }
    // EA: OnParticpantAdded sets Fun and Social to kMax(Date)MotiveValue
    static float EaJoin(float before, float max) { return max; }
    // EA: AttractionDateAlarm calls whatever the relationship
    static bool EaCallBlocked() { return false; }
    // EA: TestDeclareNemesis = no MakeEnemy bit and liking below 0, whatever the LTR
    static bool EaNemesisShown(bool makeEnemy, float liking) { return !makeEnemy && !(liking >= 0f); }
    // EA phone test: the cooldown blocks unless the receiver is a Hopeless Romantic
    static bool EaPhoneBlocks(bool cooldown, bool receiverExempt) { return cooldown && !receiverExempt; }
    // the in-person rule the fix copies: the asker is exempt
    static bool InPersonBlocks(bool cooldown, bool askerExempt) { return cooldown && !askerExempt; }

    static int Main()
    {
        // household gate
        Check(DatingFixCore.Applies(true, false, false) && DatingFixCore.Applies(true, true, false), "base switch: non-household Sims");
        Check(!DatingFixCore.Applies(true, false, true), "base switch alone: not a household Sim");
        Check(DatingFixCore.Applies(true, true, true), "both switches: household Sims too");
        Check(!DatingFixCore.Applies(false, true, true) && !DatingFixCore.Applies(false, true, false), "hh switch alone does nothing");

        // 1. datenpcask
        Check(!EaScored(false), "mutant (EA): an NPC-led date is never scored");
        Check(!EaLeaderIsReceiver(), "mutant (EA): the NPC who asked leads");
        Check(DatingFixCore.LeadSwap(true, false, true, false, false, false, true), "fix: NPC asked a selectable Sim, nobody grouped: the selectable Sim leads");
        Check(EaScored(true), "the swapped date is scored (selectable leader)");
        Check(!DatingFixCore.LeadSwap(false, false, true, false, false, false, true), "not a date: EA's order");
        Check(!DatingFixCore.LeadSwap(true, true, true, false, false, false, true), "a selectable initiator already leads: EA's order");
        Check(!DatingFixCore.LeadSwap(true, false, false, false, false, false, true), "NPC asks NPC: EA's order");
        Check(!DatingFixCore.LeadSwap(true, false, true, true, false, false, true), "the NPC is in a group: EA joins the groups, not swapped");
        Check(!DatingFixCore.LeadSwap(true, false, true, false, true, false, true), "the selectable Sim is in a group: EA adds the NPC to it");
        Check(!DatingFixCore.LeadSwap(true, false, true, false, false, true, true), "another household Sim leads a group: EA would refuse the swapped call");
        Check(!DatingFixCore.LeadSwap(true, false, true, false, false, false, false), "the swapped start test fails (NPC works soon, tired, ghost): EA's order");

        // 2. jiltbreakup
        Check(!EaJiltClears(), "mutant (EA): the engagement bit stays after Cancel Wedding");
        Check(DatingFixCore.JiltReset(true, true, false, false), "fix: engaged pair, a jilter: reset");
        Check(DatingFixCore.JiltReset(true, false, true, false), "fix: committed pair: reset");
        Check(!DatingFixCore.JiltReset(false, true, false, false), "no jilter (rings-impatience cancel): no break-up");
        Check(!DatingFixCore.JiltReset(true, false, false, false), "bits already clear: nothing to do");
        Check(!DatingFixCore.JiltReset(true, true, false, true), "married: not a jilt, left to EA");

        // 3. dateresult: EA's level table
        Check(DatingFixCore.DateLevel(H, false, 2, Disband) == H, "happy, full date, two Sims: Happy");
        Check(DatingFixCore.DateLevel(H, false, 3, Disband) == N, "happy with 3+ Sims: Neutral");
        Check(DatingFixCore.DateLevel(H, true, 2, Disband) == N && DatingFixCore.DateLevel(N, true, 2, Disband) == U && DatingFixCore.DateLevel(U, true, 2, Disband) == U, "early date: one level down, Unhappy stays");
        Check(DatingFixCore.DateLevel(H, true, 3, Disband) == N, "early with 3+ Sims: only the early rule");
        Check(DatingFixCore.DateLevel(U, false, 2, AskToStayOver) == H, "stay over: Happy");
        Check(DatingFixCore.DateLevel(H, false, 2, PdaWithOther) == U && DatingFixCore.DateLevel(H, false, 2, Mood) == U, "PDA with another, mood: Unhappy");
        Check(DatingFixCore.DateLevel(H, false, 2, SimDestroyed) == N, "destroyed: Neutral");
        Check(DatingFixCore.DateLevel(N, false, 2, Work) == N && DatingFixCore.DateLevel(H, false, 2, UserDirected) == H, "other reasons keep the level");
        Check(!DatingFixCore.DateTns(AskToStayOver, true) && DatingFixCore.DateTns(AskToStayOver, false) && DatingFixCore.DateTns(Disband, true), "notice: not for a stay-over that ended an early date");
        // two selectable Sims, the partner (not the leader) leaves
        Check(!DatingFixCore.EaResult(true, true, true, true, true), "mutant (EA): a selectable Sim leaving a selectable date: no result");
        Check(DatingFixCore.FixResult(true, true, true, true, true), "fix: the result is shown");
        Check(DatingFixCore.EaResult(true, false, true, true, true) && !DatingFixCore.FixResult(true, false, true, true, true), "an NPC leaving: EA shows it, the fix adds nothing (no double)");
        Check(!DatingFixCore.FixResult(true, true, true, false, true), "selectable Sim leaving an NPC: EA's rule (partner must be selectable)");
        Check(!DatingFixCore.FixResult(false, true, true, true, true) && !DatingFixCore.FixResult(true, true, false, true, true) && !DatingFixCore.FixResult(true, true, true, true, false), "not scored / not in the date / no group result: nothing");

        // 4. groupmotiveraise
        Check(EaJoin(80f, 10f) == 10f, "mutant (EA): Fun 80 joins a group and drops to 10");
        Check(DatingFixCore.RaiseOnly(80f, EaJoin(80f, 10f)) == 80f, "fix: Fun 80 stays 80");
        Check(DatingFixCore.RaiseOnly(-40f, EaJoin(-40f, 10f)) == 10f, "fix: Fun -40 is raised to 10, as EA's other motives");
        Check(DatingFixCore.RaiseOnly(10f, 10f) == 10f && DatingFixCore.RaiseOnly(30f, 30f) == 30f, "no change: unchanged");

        // 5. attractioncallgate (shipped floor -10, cooldown 4 h)
        Check(!EaCallBlocked(), "mutant (EA): the NPC calls at liking -80");
        Check(DatingFixCore.CallBlocked(-80f, -10f, false, true, false), "fix: below the gift/letter floor: no call");
        Check(!DatingFixCore.CallBlocked(-10f, -10f, false, true, false) && !DatingFixCore.CallBlocked(40f, -10f, false, true, false), "at or above the floor: EA's call");
        Check(DatingFixCore.CallBlocked(40f, -10f, true, true, false), "enemies: no call");
        Check(DatingFixCore.CallBlocked(40f, -10f, false, false, false), "age pair the date test refuses: no call");
        Check(DatingFixCore.CallBlocked(40f, -10f, false, true, true), "bad-date cooldown: no call");
        Check(DatingFixCore.DateAge(true, true, false, false) && DatingFixCore.DateAge(false, false, true, true), "date ages: YA+ pair, teen pair");
        Check(!DatingFixCore.DateAge(true, false, false, true) && !DatingFixCore.DateAge(false, false, false, false), "date ages: adult and teen, children");
        Check(DatingFixCore.Cooldown(2f, 4f, false) && !DatingFixCore.Cooldown(5f, 4f, false) && !DatingFixCore.Cooldown(2f, 4f, true), "cooldown: within 4 h unless the asker is exempt");

        // 6. nemesispartner
        Check(EaNemesisShown(false, -30f), "mutant (EA): Declare Nemesis on a disliked spouse is offered");
        Check(DatingFixCore.NemesisHidden(DatingFixCore.kPartner) && DatingFixCore.NemesisHidden(DatingFixCore.kFiancee) && DatingFixCore.NemesisHidden(DatingFixCore.kSpouse), "fix: hidden for Partner, Fiancee, Spouse");
        Check(!DatingFixCore.NemesisHidden(10) && !DatingFixCore.NemesisHidden(12) && !DatingFixCore.NemesisHidden(3), "romantic interest, ex, disliked: EA's test");
        Check(DatingFixCore.kPartner == 15 && DatingFixCore.kFiancee == 16 && DatingFixCore.kSpouse == 17, "LongTermRelationshipTypes order (Undefined 0 .. Partner 15, Fiancee 16, Spouse 17)");

        // 7. phonedatecooldown: every (cooldown, receiver, caller) case
        for (int m = 0; m < 8; m++)
        {
            bool cool = (m & 1) != 0, rec = (m & 2) != 0, caller = (m & 4) != 0;
            int w = DatingFixCore.PhoneWhat(cool, rec, caller);
            bool ea = EaPhoneBlocks(cool, rec), fix = w == DatingFixCore.kPhoneLift ? false : w == DatingFixCore.kPhoneBlock ? true : ea;
            Check(fix == InPersonBlocks(cool, caller), "phone = in-person rule, case " + m);
        }
        Check(EaPhoneBlocks(true, false) && !InPersonBlocks(true, true), "mutant (EA): a Hopeless Romantic caller is blocked by phone, not in person");
        Check(!EaPhoneBlocks(true, true) && InPersonBlocks(true, false), "mutant (EA): any caller gets through to a Hopeless Romantic by phone");
        Check(DatingFixCore.PhoneWhat(false, false, true) == DatingFixCore.kPhoneEa, "no cooldown: EA's test");

        // 8. ceremonylisten
        Check(!DatingFixCore.EaReArm(false, false), "mutant (EA): after a load the field is null and PostLoad adds nothing");
        Check(DatingFixCore.ReArm(false, true), "fix: the missing listener is added");
        Check(!DatingFixCore.ReArm(true, true), "a listener in place: not added twice");
        Check(!DatingFixCore.ReArm(false, false), "no arch: no arch listener (as the constructor)");

        Console.WriteLine("datingfix selftest: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
