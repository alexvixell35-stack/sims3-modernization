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
        T(C.TiedControlOk(false, true, 0) && !C.TiedControlOk(true, true, 0) && !C.TiedControlOk(false, false, 0), "tied control");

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
        Console.WriteLine("farrepro: " + sN + " cases ok");
        return 0;
    }
}
