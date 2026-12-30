# Handoff 4: save-trip-hold-1222 (urn rule built)

Read with save-trip-hold-1222c.md. Offline only so far, no game run.

## Done
- Urn rule (CloudedBornUrn.cs `BuOwnerless`, `BuLastTry`, `BuDeleteDoomed`; delete call in `SgKeepWrite`), inside `kCloudedTravelHold`, no new switch. Counters 9636-9638.
  - Last try of the trip home: owner judged first; owned urn gets one `Fixup` + reattach (repaired); else left broken. The trip goes either way.
  - No dead Sim's record (none, or disposed): deleted after the travel save, only with the full copy made (`res == 1`). Claimed, ghost, unreadable, household/selected record, or no copy: left broken.
- saveaudit `bu-lasttry` (new, with mutants), `keep-travel` delete check; stale shape/stub checks (f3-trip, th-board, travelhold) caught up. travelhold and saveaudit green; managed build ran.

## Left
1. Visa days once: tests for `HomeHook`, `ThDaysTake`, `ThVisaHook` (f3-trip only covers `ThHomeTask`'s apply and give-back). Check the `Household` 3963 caller of `UpdateDaysSpentInWorld` cannot leave a stale `sThDays` entry.
2. Travel fare: `CloudedTravelFare` cases + `// mutant:` lines in travelhold/TravelHoldTest.cs; `ThCost`/`ThPay`/`ThWatch` checks.
3. docs/registry.md text for 9636-9638 (and 9633-9635), PLAN.md line, fix ledger rows, design doc (urn rule), build registration `fixes.save-trip-hold-1222`, gate-check.
4. Run savebarrier, saveguard, householdexempt, cloudedcarry, check-docs-code (or selftest-all).
5. In-game: that `Destroy()` on a paged-in ownerless urn behaves is [inferred] from the decompile.

## selftest-all at bce79ba2df: 504 PASS, 5 FAIL (none in files of the urn rule; causes inferred from the messages)
- `tools/swap-stack-audit.ts`: `VisaManager.UpdateDaysSpentInWorld` swap not in the table (item 1; `--recompute` and review, docs/242).
- `tools/selftest/clearnpc` (copy-step shape in CloudedSaveBarrier.cs), `cloudedalarmcarry` (RcOut order), `cloudedsliced` (CbRunChecks parked check), `pageincollections` (anchor in CloudedBorn.cs): not urn code. Not checked whether the branch or its base broke them.
