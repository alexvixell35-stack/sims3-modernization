using System;
using Ts3Fixes;
using C = Ts3Fixes.FarReproCore;

static class FarReproTest
{
    static int sN;
    static void T(bool ok, string what) { sN++; if (!ok) { Console.WriteLine("FAIL: " + what); Environment.Exit(1); } }

    static int Main()
    {
        T(C.RebuildOff(false, 0, 0, 0) && !C.RebuildOff(true, 0, 0, 0) && !C.RebuildOff(false, 1, 0, 0), "rebuild off");
        T(C.RebuildOk(true, 1, 0, 0), "rebuild: an unseen spot");
        T(!C.RebuildOk(true, 1, 1, 0), "rebuild: a least visible spot is a finding");
        T(!C.RebuildOk(true, 0, 0, 0) && !C.RebuildOk(false, 1, 0, 0) && !C.RebuildOk(true, 1, 0, 1), "rebuild: nothing built, switch off, household held");
        T(C.RebuildWaitOk(true, 1, 1, 1, 0) && C.RebuildWaitOk(true, 2, 1, 0, 0), "wait: least visible or a second unseen spot");
        T(!C.RebuildWaitOk(true, 1, 0, 1, 0) && !C.RebuildWaitOk(true, 1, 1, 0, 0), "wait: no wait counted, or nothing built after it");

        T(C.ClaimOk(true, 1, 1, 0, false, false, 0), "claim woken");
        T(!C.ClaimOk(true, 2, 1, 0, false, false, 0), "claim: two bodies");
        T(!C.ClaimOk(true, 1, 1, 1, false, false, 0), "claim: a failed wake");
        T(!C.ClaimOk(false, 0, 0, 0, true, false, 0) && !C.ClaimOk(true, 1, 1, 0, true, false, 0) && !C.ClaimOk(true, 1, 1, 0, false, true, 0) && !C.ClaimOk(true, 1, 1, 0, false, false, 1), "claim: no Sim, still a claim, player, household held");

        T(C.TiedOk(true, true, false, 1, 1, 0), "tied Sim kept");
        T(!C.TiedOk(true, true, true, 1, 1, 0) && !C.TiedOk(false, true, false, 1, 1, 0) && !C.TiedOk(true, false, false, 1, 1, 0) && !C.TiedOk(true, true, false, 0, 1, 0), "tied: taken, no body, lot out, not counted");
        T(C.TiedControlOk(false, true, false, 0) && !C.TiedControlOk(true, true, false, 0) && !C.TiedControlOk(false, false, false, 0) && !C.TiedControlOk(false, true, false, 1), "tied control");
        T(C.TiedControlOk(false, false, true, 0), "tied control: taken, then woken home once the lot was out (rerun13 Molly French)");
        T(!C.TiedControlOk(true, false, true, 0) && !C.TiedControlOk(false, false, true, 1), "tied control: a home wake with the lot still loaded, or household held");

        T(C.PlacedState(true, false, true) == 0 && C.PlacedState(true, false, false) == 1, "placed npc: on its lot, or walked off");
        T(C.PlacedState(false, false, false) == 2 && C.PlacedState(true, true, true) == 2 && C.PlacedState(true, true, false) == 2, "placed npc: body gone or taken by us fails");
        T(C.PartyOff(false, 0) && !C.PartyOff(false, 1) && !C.PartyOff(true, 0), "party off");
        T(C.PartyOk(true, 2, 0, 0) && !C.PartyOk(true, 0, 0, 0) && !C.PartyOk(true, 2, 1, 0) && !C.PartyOk(false, 2, 0, 0) && !C.PartyOk(true, 2, 0, 1), "party put-back");

        T(C.AwayOff(false, 0, 3, 0) && !C.AwayOff(true, 0, 3, 0) && !C.AwayOff(false, 1, 3, 0) && !C.AwayOff(false, 0, 0, 0) && !C.AwayOff(false, 0, 3, 1), "away off: on, brought, hollow, placeholder-pickable");
        T(C.AwayOk(true, true, 1, true, true, 0, 0, 0, 0), "away venue / visit");
        T(!C.AwayOk(false, true, 1, true, true, 0, 0, 0, 0) && !C.AwayOk(true, false, 1, true, true, 0, 0, 0, 0) && !C.AwayOk(true, true, 2, true, true, 0, 0, 0, 0)
            && !C.AwayOk(true, true, 1, false, true, 0, 0, 0, 0) && !C.AwayOk(true, true, 1, true, false, 0, 0, 0, 0) && !C.AwayOk(true, true, 1, true, true, 1, 0, 0, 0)
            && !C.AwayOk(true, true, 1, true, true, 0, 1, 0, 0) && !C.AwayOk(true, true, 1, true, true, 0, 0, 1, 0) && !C.AwayOk(true, true, 1, true, true, 0, 0, 0, 1),
            "away: off, no body, two bodies, not arrived, home in, paged, failed, player, household held");
        T(C.AwayHostOk(true, true, 1, true, 1, 0, 0, 0, 0), "away host");
        T(!C.AwayHostOk(true, true, 1, false, 1, 0, 0, 0, 0) && !C.AwayHostOk(true, true, 1, true, 0, 0, 0, 0, 0) && !C.AwayHostOk(true, true, 1, true, 1, 1, 0, 0, 0)
            && !C.AwayHostOk(true, true, 2, true, 1, 0, 0, 0, 0) && !C.AwayHostOk(true, true, 1, true, 1, 0, 0, 1, 0) && !C.AwayHostOk(true, true, 1, true, 1, 0, 0, 0, 1),
            "away host: no party, not made by us, paged, two bodies, player, household held");
        T(C.CrowdOk(true, 1, 3, 0, 0, 0), "crowd");
        T(!C.CrowdOk(true, 1, 3, 0, 1, 0) && !C.CrowdOk(true, 1, 3, 1, 0, 0) && !C.CrowdOk(true, 1, 0, 0, 0, 0) && !C.CrowdOk(true, 0, 3, 0, 0, 0) && !C.CrowdOk(false, 1, 3, 0, 0, 0), "crowd: player, error, nobody, no event, off");

        T(C.TieOk(true, "excluded tie", false, 0), "tie refused");
        T(!C.TieOk(true, "not far (120 m)", false, 0) && !C.TieOk(true, null, false, 0) && !C.TieOk(true, "excluded tie", true, 0) && !C.TieOk(false, "excluded tie", false, 0), "tie: other refusal, accepted, went far, no body");

        T(C.BuffArmOk(null, "excluded timedBuff", 1, 3), "buff arm");
        T(!C.BuffArmOk(null, null, 1, 3) && !C.BuffArmOk("excluded timedBuff", "excluded timedBuff", 1, 3) && !C.BuffArmOk(null, "excluded timedBuff", 2, 3) && !C.BuffArmOk(null, "excluded tie", 1, 3), "buff arm: end accepted, plain refused, wrong class, wrong reason");
        T(C.BuffBackOk(true, 1, 2500f, 2880f, 380f, 1, 0, true, true, false, 0), "buff back: left = before - away");
        T(C.BuffBackOk(true, 1, 2508f, 2880f, 380f, 1, 0, true, true, false, 0) && !C.BuffBackOk(true, 1, 2520f, 2880f, 380f, 1, 0, true, true, false, 0), "buff back: tolerance");
        T(!C.BuffBackOk(true, 1, 2880f, 2880f, 5f, 1, 0, true, true, false, 0), "buff back: no run-down at all");
        T(!C.BuffBackOk(true, 1, -1f, 2880f, 380f, 1, 0, true, true, false, 0) && !C.BuffBackOk(true, 1, 2500f, 2880f, 380f, 0, 0, true, true, false, 0)
            && !C.BuffBackOk(true, 1, 2500f, 2880f, 380f, 1, 1, true, true, false, 0) && !C.BuffBackOk(true, 1, 2500f, 2880f, 380f, 1, 0, false, true, false, 0)
            && !C.BuffBackOk(true, 2, 2500f, 2880f, 380f, 1, 0, true, true, false, 0) && !C.BuffBackOk(true, 1, 2500f, 2880f, 380f, 1, 0, true, true, true, 0)
            && !C.BuffBackOk(true, 1, 2500f, 2880f, 380f, 1, 0, true, true, false, 1), "buff back: moodlet gone, not counted, error, end Sim taken, twin, still held, household");

        T(C.SwitchReady(false, 1, 0, 0) && C.SwitchReady(false, 0, 1, 0) && C.SwitchReady(false, 0, 0, 1) && !C.SwitchReady(false, 0, 0, 0) && !C.SwitchReady(true, 1, 0, 0), "switch ready");
        T(C.SwitchOk(true, 3, 3, 3, 0, 0, 0, 0, 0, 0, 0, 0, 3, true), "switch ok");
        T(!C.SwitchOk(true, 3, 2, 2, 0, 0, 0, 0, 0, 0, 0, 0, 2, true), "switch: a member has no body");
        T(!C.SwitchOk(true, 3, 2, 3, 0, 0, 0, 0, 0, 0, 0, 0, 3, true), "switch: a member has no body, the at-home count alone does not show it");
        T(!C.SwitchOk(true, 3, 3, 2, 0, 0, 0, 0, 0, 0, 0, 0, 3, true), "switch: a member is not at home");
        T(!C.SwitchOk(true, 3, 3, 3, 1, 0, 0, 0, 0, 0, 0, 0, 3, true), "switch: two bodies");
        T(!C.SwitchOk(true, 3, 3, 3, 0, 1, 0, 0, 0, 0, 0, 0, 3, true) && !C.SwitchOk(true, 3, 3, 3, 0, 0, 1, 0, 0, 0, 0, 0, 3, true) && !C.SwitchOk(true, 3, 3, 3, 0, 0, 0, 1, 0, 0, 0, 0, 3, true), "switch: still far, a claim, parked");
        T(!C.SwitchOk(true, 3, 3, 3, 0, 0, 0, 0, 1, 0, 0, 0, 3, true) && !C.SwitchOk(true, 3, 3, 3, 0, 0, 0, 0, 0, 1, 0, 0, 3, true) && !C.SwitchOk(true, 3, 3, 3, 0, 0, 0, 0, 0, 0, 1, 0, 3, true)
            && !C.SwitchOk(true, 3, 3, 3, 0, 0, 0, 0, 0, 0, 0, 1, 3, true), "switch: job, relationships, inventory, skills differ");
        T(!C.SwitchOk(true, 3, 3, 3, 0, 0, 0, 0, 0, 0, 0, 0, 2, true) && !C.SwitchOk(true, 3, 3, 3, 0, 0, 0, 0, 0, 0, 0, 0, 3, false) && !C.SwitchOk(false, 3, 3, 3, 0, 0, 0, 0, 0, 0, 0, 0, 3, true) && !C.SwitchOk(true, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, true), "switch: motives, home out, not active, no members");

        // census: bit 1 old rule, bit 2 new rule
        T(C.CensusFar(FarBuffCore.kNone, false, true, false) == 3 && C.CensusFar(FarBuffCore.kEnd, true, false, true) == 0 && C.CensusFar(FarBuffCore.kOther, false, false, false) == 0, "census: no carried moodlet, both rules agree");
        T(C.CensusFar(FarBuffCore.kCarry, false, false, true) == 2, "census: switch off, the new rule lets it through");
        T(C.CensusFar(FarBuffCore.kCarry, true, true, false) == 2, "census: switch on, the old rule refused it");
        T(C.CensusFar(FarBuffCore.kCarry, false, false, false) == 0 && C.CensusFar(FarBuffCore.kCarry, true, false, false) == 0, "census: the tie still refuses under the new rule");
        // homewake-* verdicts: (dist cm, switch read back, lot in, bodies, woke by home wake, home wakes, still held)
        int P = C.kHwPass, F = C.kHwFail, H = C.kHwHollow;
        T(C.HomeWakeFar(31000) && !C.HomeWakeFar(30999), "homewake: 310 m");
        T(C.HomeWakeOn(31000, true, true, 1, true, 1, false) == P, "homewake on: woken at home");
        T(C.HomeWakeOn(30999, true, true, 1, true, 1, false) == H && C.HomeWakeOn(35000, false, true, 1, true, 1, false) == H
            && C.HomeWakeOn(35000, true, false, 1, true, 1, false) == H, "homewake on: near, switch off, lot not in");
        T(C.HomeWakeOn(35000, true, true, 2, true, 1, false) == F && C.HomeWakeOn(35000, true, true, 0, false, 0, false) == F, "homewake on: twin, lost");
        T(C.HomeWakeOn(35000, true, true, 0, false, 0, true) == F, "homewake on: never woken");
        T(C.HomeWakeOn(35000, true, true, 0, true, 1, true) == H, "homewake on: woken, parked again");
        T(C.HomeWakeOn(35000, true, true, 1, false, 0, false) == H && C.HomeWakeOn(35000, true, true, 1, true, 2, false) == H, "homewake on: other wake");
        T(C.HomeWakeStay(31000, true, true, 1, false, 1, false) == P && C.HomeWakeStay(35000, true, true, 0, false, 1, true) == P, "homewake stay: body, or parked again");
        T(C.HomeWakeStay(30999, true, true, 1, false, 1, false) == H && C.HomeWakeStay(35000, false, true, 1, false, 1, false) == H
            && C.HomeWakeStay(35000, true, false, 1, false, 1, false) == H && C.HomeWakeStay(35000, true, true, 1, false, 2, false) == H, "homewake stay: near, switch off, lot out, wake count");
        T(C.HomeWakeStay(35000, true, true, 1, true, 1, false) == F && C.HomeWakeStay(35000, true, true, 2, false, 1, false) == F
            && C.HomeWakeStay(35000, true, true, 0, false, 1, false) == F, "homewake stay: second wake, twin, lost");
        T(C.HomeWakeOff(31000, false, true, 0, false, 0, true) == P, "homewake off: stays held");
        T(C.HomeWakeOff(30999, false, true, 0, false, 0, true) == H && C.HomeWakeOff(35000, true, true, 0, false, 0, true) == H
            && C.HomeWakeOff(35000, false, false, 0, false, 0, true) == H, "homewake off: near, switch on, lot not in");
        T(C.HomeWakeOff(35000, false, true, 1, false, 0, false) == H && C.HomeWakeOff(35000, false, true, 0, false, 1, true) == H, "homewake off: another wake proves nothing");
        T(C.HomeWakeOff(35000, false, true, 1, true, 0, false) == F && C.HomeWakeOff(35000, false, true, 2, false, 0, false) == F
            && C.HomeWakeOff(35000, false, true, 0, false, 0, false) == F, "homewake off: home wake with the switch off, twin, lost");
        // forced final refusal: (refused and lot in, switch, takes, takes the release knows, woken by it, bodies, twins)
        T(C.HomeWakeRelease(true, true, 2, 2, 2, 2, 0, 0) == P, "homewake refusal: all woken by the release");
        T(C.HomeWakeRelease(false, true, 2, 2, 2, 2, 0, 0) == H && C.HomeWakeRelease(true, false, 2, 2, 2, 2, 0, 0) == H && C.HomeWakeRelease(true, true, 0, 0, 0, 0, 0, 0) == H, "homewake refusal: not forced, switch off, no takes");
        T(C.HomeWakeRelease(true, true, 2, 1, 1, 2, 0, 0) == F && C.HomeWakeRelease(true, true, 1, 1, 0, 0, 0, 0) == F && C.HomeWakeRelease(true, true, 1, 1, 1, 1, 1, 0) == F, "homewake refusal: unknown take, lost, twin");
        T(C.HomeWakeRelease(true, true, 2, 2, 1, 2, 0, 0) == H, "homewake refusal: a body by another wake");
        T(C.HomeWakeRelease(true, true, 2, 2, 0, 2, 0, 2) == F && C.HomeWakeRelease(true, true, 2, 2, 2, 2, 0, 1) == F, "homewake refusal: takes still held at the refusal fail, whoever woke them");
        // real "recloud-poll" lines (RcOutIter's refusal, the frozen cancel, the running job); the counters of "recloud-status" say nothing
        T(C.HomeWakeAnswer("recloud: recloud refused lot=0x0123456789ABCDEF: placeholder taken (retry)") == C.kHwAskRetry
            && C.HomeWakeAnswer("recloud: REFUSED frozen lot cancelled (guard-E3)") == C.kHwAskRefused
            && C.HomeWakeAnswer("recloud: running recloud:0x0123456789ABCDEF") == C.kHwAskRunning
            && C.HomeWakeAnswer("recloud: REFUSED frozen lot cancelled (household)") == C.kHwAskOther
            && C.HomeWakeAnswer("recloud: status out 1 reload equal 0 differs 0 pending 0 damaged 0 counters outs 1 in-ok 0") == C.kHwAskOther, "homewake refusal: poll answers");
        T(C.HomeWakeMayAsk(2, 2) && !C.HomeWakeMayAsk(1, 2) && !C.HomeWakeMayAsk(0, 1), "homewake refusal: no ask after an early release");
        Console.WriteLine("farrepro: " + sN + " cases ok");
        return 0;
    }
}
