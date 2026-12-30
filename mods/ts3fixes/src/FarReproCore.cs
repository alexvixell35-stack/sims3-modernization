namespace Ts3Fixes
{
    // Verdict rules of FarReproChecks.cs (harness only, docs/handoff/far-newrepros-1212.md). No game types:
    // offline selftest tools/selftest/farrepro. check for the mutants: node tools/selftest/farrepro/run.ts
    // hhHeld = household Sims found in any of our tables; it must be 0 everywhere.
    public static class FarReproCore
    {
        // farrebuildunseen off: nothing counted
        public static bool RebuildOff(bool on, int spot, int waits, int least) { return !on && spot == 0 && waits == 0 && least == 0; }
        // a wake that does not wait found an unseen spot; a least visible spot here is a finding, not a pass (far-review far-rebuild 6)
        public static bool RebuildOk(bool on, int spot, int least, int hhHeld) { return on && spot >= 1 && least == 0 && hhHeld == 0; }
        // the approach wake with the camera on the home: it waited, then built (least visible, or a spot that became unseen)
        public static bool RebuildWaitOk(bool on, int spot, int waits, int least, int hhHeld) { return on && waits >= 1 && (least >= 1 || spot >= 2) && hhHeld == 0; }

        public static bool ClaimOk(bool hasSim, int bodies, int woken, int failed, bool stillClaim, bool player, int hhHeld)
        {
            return hasSim && bodies == 1 && woken >= 1 && failed == 0 && !stillClaim && !player && hhHeld == 0;
        }

        public static bool TiedOk(bool body, bool lotLoaded, bool taken, int lotsKept, int romanceLots, int hhHeld)
        {
            return body && lotLoaded && !taken && lotsKept >= 1 && romanceLots >= 1 && hhHeld == 0;
        }
        // without the tie the same lot goes out and the Sim is taken (far record or claim). far-claims-tied rerun13: with unloaddesimhomewake a
        // visitor take is woken at its own home once its take lot is out (docs/405 §29), often before this check runs; a home wake from
        // this very lot, after the tie was cleared, proves the take too (wokeFromLot).
        // mutant: ["tied control: a home wake from the lot counts as taken","return !lotLoaded && (taken || wokeFromLot) && hhHeld == 0;","return !lotLoaded && taken && hhHeld == 0;"]
        // mutant: ["tied control: the lot must be out","return !lotLoaded && (taken || wokeFromLot) && hhHeld == 0;","return (taken || wokeFromLot) && hhHeld == 0;"]
        public static bool TiedControlOk(bool lotLoaded, bool taken, bool wokeFromLot, int hhHeld) { return !lotLoaded && (taken || wokeFromLot) && hhHeld == 0; }

        // the Sim "farnpc-teen" placed, before tied-arm: 0 on its lot, 1 it left (put back, ask again), 2 our code took it or its body is
        // gone = FAIL, never hollow (frb-claims-tied 12-27: placed=moved, 3 s later "no NPC on lot (hollow)")
        // mutant: ["placed npc: a taken Sim is not on","return !body || taken ? 2 : onLot ? 0 : 1;","return !body ? 2 : onLot ? 0 : 1;"]
        public static int PlacedState(bool body, bool taken, bool onLot) { return !body || taken ? 2 : onLot ? 0 : 1; }

        public static bool PartyOff(bool on, int back) { return !on && back == 0; }
        public static bool PartyOk(bool on, int back, int player, int hhHeld) { return on && back >= 1 && player == 0 && hhHeld == 0; }

        public static bool CrowdOk(bool on, int events, int brought, int errors, int player, int hhHeld)
        {
            return on && events >= 1 && brought >= 1 && errors == 0 && player == 0 && hhHeld == 0;
        }

        // farsimaway (return table F2, Liveness.cs La*). off: nobody brought, and the cause shows: Sims away with their home, none of
        // which the placeholder pickers can take. paged = homes a make paged in (must be 0).
        public static bool AwayOff(bool on, int brought, int away, int t4Pickable) { return !on && brought == 0 && away >= 1 && t4Pickable == 0; }
        // a venue or visit Sim: one body, on the lot it was sent to, its home still out, nothing paged in by the make
        public static bool AwayOk(bool on, bool body, int bodies, bool onLot, bool homeOut, int paged, int failed, int player, int hhHeld)
        {
            return on && body && bodies == 1 && onLot && homeOut && paged == 0 && failed == 0 && player == 0 && hhHeld == 0;
        }
        // a party host: EA has its party with this host. The home is not asked: EA places the host at home at once
        // (DisplayInvitation.EnsureHostAtHome) and clouding's own party rule pages the home in for that.
        public static bool AwayHostOk(bool on, bool body, int bodies, bool hostsParty, int made, int paged, int failed, int player, int hhHeld)
        {
            return on && body && bodies == 1 && hostsParty && made >= 1 && paged == 0 && failed == 0 && player == 0 && hhHeld == 0;
        }

        // no = FscForce's answer (null = accepted)
        public static bool TieOk(bool body, string no, bool farOrParked, int hhHeld) { return body && no == "excluded tie" && !farOrParked && hhHeld == 0; }

        // classes: FarBuffCore (1 carry, 3 end)
        public static bool BuffArmOk(string noPlain, string noEnd, int classPlain, int classEnd)
        {
            return noPlain == null && noEnd == "excluded timedBuff" && classPlain == FarBuffCore.kCarry && classEnd == FarBuffCore.kEnd;
        }
        public const float kBuffTolMin = 10f;   // EA lowers the count in Autonomy.Update only; the first one after the rebuild is not instant
        public static bool BuffBackOk(bool hasSim, int bodies, float left, float left0, float away, int putBack, int errors, bool endBody, bool endBuff, bool stillHeld, int hhHeld)
        {
            float want = left0 - away;
            return hasSim && bodies == 1 && left > 0f && left < left0 && left <= want + kBuffTolMin && left >= want - kBuffTolMin
                && putBack >= 1 && errors == 0 && endBody && endBuff && !stillHeld && hhHeld == 0;
        }

        public static bool SwitchReady(bool active, int far, int claims, int parked) { return !active && far + claims + parked >= 1; }
        public static bool SwitchOk(bool active, int members, int bodies, int atHome, int twins, int far, int claims, int parked, int jobDiff, int relDiff, int invDiff, int skillDiff, int motives, bool homeLoaded)
        {
            return active && members >= 1 && bodies == members && atHome == members && twins == 0 && far == 0 && claims == 0 && parked == 0
                && jobDiff == 0 && relDiff == 0 && invDiff == 0 && skillDiff == 0 && motives == members && homeLoaded;
        }

        // farcensus, old and new moodlet rule (far-buff-rule-1212.md to-do 2). cls: FarBuffCore class of the Sim; excl: its exclusion with
        // the switch as it is; exclOther: with the moodlet rule the other way (asked only for cls == kCarry). Returns bit 1 = far under
        // the old rule, bit 2 = far under the new rule.
        public static int CensusFar(int cls, bool on, bool farNow, bool farOther)
        {
            if (cls != FarBuffCore.kCarry) return farNow ? 3 : 0;   // both rules give the same answer
            bool farOld = on ? farOther : farNow, farNew = on ? farNow : farOther;
            return (farOld ? 1 : 0) | (farNew ? 2 : 0);
        }

        // mutant: ["rebuild: least visible passes", "spot >= 1 && least == 0 && hhHeld", "spot >= 1 && hhHeld"]
        // mutant: ["claim: two bodies pass", "hasSim && bodies == 1 && woken", "hasSim && woken"]
        // mutant: ["claim: failed wake passes", "woken >= 1 && failed == 0 &&", "woken >= 1 &&"]
        // mutant: ["tied: taken Sim passes", "body && lotLoaded && !taken", "body && lotLoaded"]
        // mutant: ["party: household host passes", "back >= 1 && player == 0 && hhHeld", "back >= 1 && hhHeld"]
        // mutant: ["crowd: player passes", "errors == 0 && player == 0 && hhHeld", "errors == 0 && hhHeld"]
        // mutant: ["away: off arm passes with the switch on", "return !on && brought == 0 && away", "return brought == 0 && away"]
        // mutant: ["away: off arm hollow", "brought == 0 && away >= 1 && t4Pickable", "brought == 0 && t4Pickable"]
        // mutant: ["away: second body passes", "return on && body && bodies == 1 && onLot", "return on && body && onLot"]
        // mutant: ["away: never arrived passes", "bodies == 1 && onLot && homeOut", "bodies == 1 && homeOut"]
        // mutant: ["away: home paged in passes", "onLot && homeOut && paged == 0 && failed", "onLot && failed"]
        // mutant: ["away host: no party passes", "bodies == 1 && hostsParty && made", "bodies == 1 && made"]
        // mutant: ["away host: make paged the home", "made >= 1 && paged == 0 && failed", "made >= 1 && failed"]
        // mutant: ["tie: other refusal passes", "no == \"excluded tie\"", "no != null"]
        // mutant: ["buff: end effect accepted", "noEnd == \"excluded timedBuff\"", "true"]
        // mutant: ["buff: no run-down", "left > 0f && left < left0 &&", "left > 0f &&"]
        // mutant: ["buff: away time free", "left <= want + kBuffTolMin", "left <= left0"]
        // mutant: ["switch: twin passes", "atHome == members && twins == 0", "atHome == members"]
        // mutant: ["switch: member missing", "bodies == members && atHome", "bodies >= 1 && atHome"]
        // mutant: ["switch: still a claim", "far == 0 && claims == 0 && parked", "far == 0 && parked"]
        // mutant: ["switch: home not loaded passes", "motives == members && homeLoaded", "motives == members"]
        // mutant: ["census: old rule reads the switch", "bool farOld = on ? farOther : farNow", "bool farOld = farNow"]
        // forced unloaddesimhomewake test (FarReproChecks.cs homewake-*). Under 310 m a near wake explains the result: harness, no verdict.
        // mutant: ["homewake: 310 m gone", "return distCm >= 31000;", "return distCm >= 0;"]
        // mutant: ["homewake: on twin passes", "bodies > 1 || (bodies == 0 && !held)) return kHwFail;   // twin", "bodies == 0 && !held) return kHwFail;   // twin"]
        // mutant: ["homewake: on never woken not a fail", "woke && wakes == 1 ? kHwHollow : kHwFail", "kHwHollow"]
        // mutant: ["homewake: on other wake passes", "woke && wakes == 1 ? kHwPass", "wakes <= 2 ? kHwPass"]
        // mutant: ["homewake: second wake passes", "wokeAgain || bodies > 1", "bodies > 1"]
        // mutant: ["homewake: off home wake passes", "woke || bodies > 1", "bodies > 1"]
        // mutant: ["homewake: off other wake passes", "bodies == 0 && wakes == 0 ? kHwPass", "bodies >= 0 ? kHwPass"]
        // mutant: ["homewake: off reads the switch on", "!HomeWakeFar(distCm) || sw || !lotIn", "!HomeWakeFar(distCm) || !lotIn"]
        public const int kHwPass = 0, kHwFail = 1, kHwHollow = 2;
        public static bool HomeWakeFar(int distCm) { return distCm >= 31000; }
        public static int HomeWakeOn(int distCm, bool sw, bool lotIn, int bodies, bool woke, int wakes, bool held)
        {
            if (!HomeWakeFar(distCm) || !sw || !lotIn) return kHwHollow;
            if (bodies > 1 || (bodies == 0 && !held)) return kHwFail;   // twin, or lost at the rebuild
            if (bodies == 0) return woke && wakes == 1 ? kHwHollow : kHwFail;   // woken and parked again, else never woken
            return woke && wakes == 1 ? kHwPass : kHwHollow;            // a body by another wake proves nothing
        }
        // a later park and placeholder of the woken Sim is fine; a second home wake is the loop
        public static int HomeWakeStay(int distCm, bool sw, bool lotIn, int bodies, bool wokeAgain, int wakes, bool held)
        {
            if (!HomeWakeFar(distCm) || !sw || !lotIn) return kHwHollow;
            if (wokeAgain || bodies > 1 || (bodies == 0 && !held)) return kHwFail;
            return wakes == 1 ? kHwPass : kHwHollow;
        }
        // forced final refusal: every Sim taken for the lot must be known to the release (else it is never given back, whatever else
        // wakes him later: FAIL), then have a body through the release wake. A body by another wake only: nothing proven.
        // what "recloud-poll" answers to the refusal job ("recloud-status" holds counters only): the job's own end line
        public const int kHwAskOther = 0, kHwAskRetry = 1, kHwAskRefused = 2, kHwAskRunning = 3;
        // mutant: ["homewake: guard cancel not seen", "return kHwAskRefused;", "return kHwAskOther;"]
        public static int HomeWakeAnswer(string poll)
        {
            if (poll.StartsWith("recloud: running ")) return kHwAskRunning;
            if (poll.Contains("REFUSED frozen lot cancelled (guard")) return kHwAskRefused;
            return poll.Contains("placeholder taken (retry)") ? kHwAskRetry : kHwAskOther;
        }
        // a take given back before the guard ask (stale release, another final refusal) makes the forced refusal prove nothing
        // mutant: ["homewake: early release asked", "knownNow >= knownKept", "true"]
        public static bool HomeWakeMayAsk(int knownNow, int knownKept) { return knownNow >= knownKept; }
        // stuck = takes the release still knew at the first poll that saw the final refusal (it releases before the answer)
        // mutant: ["homewake: stuck take passes", "|| stuck > 0 ", ""]
        // mutant: ["homewake: unforced refusal judged", "!forced || !sw || takes == 0", "!sw || takes == 0"]
        // mutant: ["homewake: unknown take passes", "known < takes || ", ""]
        // mutant: ["homewake: other wake is a release", "woke == takes ? kHwPass : kHwHollow", "kHwPass"]
        public static int HomeWakeRelease(bool forced, bool sw, int takes, int known, int woke, int bodies, int twins, int stuck)
        {
            if (!forced || !sw || takes == 0) return kHwHollow;
            if (known < takes || stuck > 0 || twins > 0 || bodies < takes) return kHwFail;
            return woke == takes ? kHwPass : kHwHollow;
        }
        public static int HomeWakeOff(int distCm, bool sw, bool lotIn, int bodies, bool woke, int wakes, bool held)
        {
            if (!HomeWakeFar(distCm) || sw || !lotIn) return kHwHollow;
            if (woke || bodies > 1 || (bodies == 0 && !held)) return kHwFail;
            return bodies == 0 && wakes == 0 ? kHwPass : kHwHollow;
        }
    }
}
