namespace Ts3Fixes
{
    // Game-independent rules of the service fixes (ServiceFix.cs, docs/2040). Self-check: tools/selftest/servicefix.
    public static class ServiceFixCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // A household counts as the player's when it is the active household, or when its scope is unknown: no household,
        // or no active household (no selected Sim).
        public static bool PlayerHousehold(bool hasHousehold, bool hasActive, bool isActive) { return !hasHousehold || !hasActive || isActive; }

        // ---- 1 policeprank / 5 policeprankcurfew ----
        // A prank request: EA's prank call sites (egg throwing, flaming bag, stink bomb, school prank) pass bImmediate: true
        // with the prankster; the curfew check and the phone pass false. The requester has to be a live Sim of another
        // household than the lot's, with a home (EA's BringTeensHome drives there and reads LotHome without a null test).
        public static bool PrankRequest(bool immediate, bool live, bool lotHousehold, bool hasHome) { return immediate && live && !lotHousehold && hasHome; }

        // At curfew hours EA's RoundUpTeens takes the requester only as an unsupervised teen of the active household.
        public static bool CurfewTakes(bool activeHousehold, bool teen, bool supervised) { return activeHousehold && teen && !supervised; }

        // policeprankcurfew: EA's day branch (pick up the prankster) at curfew hours, for a requester the curfew loop leaves.
        public static bool NightPrank(bool curfewHours, bool prank, bool curfewTakes) { return curfewHours && prank && !curfewTakes; }

        // ---- 3 maidactiveonly ----
        // A requested visit to a lot that is not the active household's home waits; a move-in scenario stays EA's.
        public static bool MaidWaits(bool requested, bool moveIn, bool activeHome) { return requested && !moveIn && !activeHome; }

        // The wait's household gate (decision 2026-12-14): only a known home of another household waits. Unknown scope (no
        // household, no active household) counts as household and never waits, also with maidactiveonlyhh on: that switch
        // does not widen this wait. `player` is PlayerHousehold (the active household or unknown scope).
        public static bool MaidApplies(bool on, bool player) { return on && !player; }

        // The wait has a maximum in Sim time (game clock ticks: it scales with game speed and stops while paused). `since` is
        // the Sim tick of the wait's first held check, or MaidReleased once the cap was reached: from then on EA's method
        // decides until it sends the maid, and the next held check after that starts a new wait. Untuned or <= 0: 72 Sim
        // hours (docs/2040 section 4).
        public const long MaidReleased = long.MinValue;
        public const int MaidStart = 0, MaidHold = 1, MaidCapped = 2, MaidEa = 3;
        public static float MaidCapHours(float tuned) { return tuned > 0f ? tuned : 72f; }

        // One check that MaidWaits and the household gate hold. known: the lot has a wait. MaidStart: a new wait (also when
        // the clock went back: another save); MaidHold: held; MaidCapped: the cap is reached now (EA asked, counted once);
        // MaidEa: the cap was reached before (EA asked).
        public static int MaidStep(bool known, long since, long now, long capTicks)
        {
            if (known && since == MaidReleased) return MaidEa;
            if (!known || now < since) return MaidStart;
            return now - since < capTicks ? MaidHold : MaidCapped;
        }

        // ---- 4 repoarrivesettle ----
        // EA's CheckIfHouseholdIsPathetic acts on a positive debt only, so a second call right after the first does nothing.
        public static bool SettleDue(int debt) { return debt > 0; }

        // ---- 6 butlerweeklyactive ----
        // The weekly payment notice shows for the player's household only; the charge stays EA's.
        public static bool ButlerNotice(bool fixOn, bool playerHousehold) { return !fixOn || playerHousehold; }

        // ---- 7 carpoolreset ----
        // A maid whose finish alarm still runs keeps it when another maid's arrival starts her cleaning state again.
        public static bool KeepTimer(float minutesLeft) { return minutesLeft > 0f; }

        // ---- 9 firefightercharge1 ----
        // FirefighterSituation.ChargeForService's own last line: EA runs it after handing the callback to the base charge
        // too (the callback runs twice); the fix runs it only when the base charge did not get the callback.
        public static bool FireTail(bool fixOn, bool handedToBase) { return !fixOn || !handedToBase; }
    }
}
// mutant: ["hh gate open to household Sims", "return on && (hhOn || !player);", "return on;"]
// mutant: ["maid wait without a limit", "return now - since < capTicks ? MaidHold : MaidCapped;", "return MaidHold;"]
// mutant: ["maid cap off by one", "return now - since < capTicks ? MaidHold : MaidCapped;", "return now - since <= capTicks ? MaidHold : MaidCapped;"]
// mutant: ["untuned maid cap is zero", "return tuned > 0f ? tuned : 72f;", "return tuned;"]
// mutant: ["released wait held again", "if (known && since == MaidReleased) return MaidEa;", ""]
// mutant: ["clock going back keeps the old wait", "if (!known || now < since) return MaidStart;", "if (!known) return MaidStart;"]
// mutant: ["active home held", "return requested && !moveIn && !activeHome;", "return requested && !moveIn;"]
// mutant: ["unknown scope waits with the hh switch", "public static bool MaidApplies(bool on, bool player) { return on && !player; }", "public static bool MaidApplies(bool on, bool player) { return on; }"]
