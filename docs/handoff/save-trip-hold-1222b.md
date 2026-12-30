# Handoff 2: save-trip-hold-1222 (WIP, context cap)

Branch `bugfix/save-trip-hold-1222`, worktree `.claude/worktrees/save-audit-1222`. Previous: save-trip-hold-1222.md.

## In this WIP commit (managed build ok, not yet tested by new tests)
- a) EA's visa days are recorded (hook on VisaManager.UpdateDaysSpentInWorld), taken off at HomeHook, re-applied before HomeOrig,
  off again if it throws. Urn check now runs on the trip home; its LAST round gives way (else a bad urn traps the household
  abroad; travel save keeps a full copy). Counters 9633 (days held), 9634 (urn gave way), reserved fixes-9633.
- b) `CloudedTravelFare` (CloudedTravelHoldCore.cs): watcher task refunds the travel cost once if the waiting Sim stops
  ticking (100 yields) or unwinds; a refund is taken back if the waiter comes back. Counter 9635.
- c) No code. Read in decompile: OnTermCompleted runs once (day == TripLength; career is gone after it), a refused and repeated
  trip does not complete the term again. IsDroppingOut is cleared by EA before the hold; it only greys the HUD/relation panel
  and EA clears it on every whole-household trip home, so nothing is restored (cosmetic while refused).

## Left
1. Tests with mutants: Fare in tools/selftest/travelhold/TravelHoldTest.cs (+ `// mutant:` lines); saveaudit: `th-board` stubs
   need the new BoardHook names, add visa-days (ThDaysTake/Apply, HomeHook, ThHomeTask) and `home-checked`/give-way cases to
   `bu-attach`; travelhold shape check `=== 4` patches is now 5; f3-trip stubs need ThDaysApply/sThHeld.
2. PLAN.md line, fix ledger rows, docs/registry.md text, build registration (`fixes.save-trip-hold-1222`) for the whole branch.
3. Run build-fixes, travelhold, saveaudit, savebarrier, saveguard, householdexempt, cloudedcarry, check-docs-code.

## Inferred
- A reset Sim task stops ticking or unwinds (heartbeat covers both). Paused game: a false refund is taken back.
- University deducts tuition unchecked and EA floors funds at 0: our refund is the full cost, as EA's own.
- The visa hook goes in (not inlined, not yet compiled at install); if not, all travel hooks stay off ("SKIP" log line).
