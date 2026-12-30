# Handoff 5: save-trip-hold-1222 (five red checks green, visa-days tests)

Read with save-trip-hold-1222d.md. Offline only, no game run.

## Done
- The four selftests (clearnpc, cloudedalarmcarry, cloudedsliced, pageincollections) passed on the branch base
  c12459cb1b and failed here: source shapes changed on purpose (BuSaveRefuse in the copy step, drop record built
  before AcCapture, Replaying skip, save flush walks a copy). Checks follow the new shapes.
- swap-stack audit: ThVisaHook.DaysHook row (no yield path, keep).
- saveaudit `visa-days`: ThVisaHook, ThDaysTake/Apply, HomeHook, with mutants.
- Household caller (Household.OneDayPassedVacationUpdates) read in the decompile: a stale sThDays entry is possible
  only when a Sim is dying (days counted, no trip home asked). Harmless when the trip goes (taken off and put back).
  If the next trip is held and then given up, that earlier count is dropped too; EA counts again on the next ask.

## Left
1. Travel fare tests: `CloudedTravelFare` cases + `// mutant:` lines in travelhold/TravelHoldTest.cs; `ThCost`/`ThPay`/`ThWatch`.
2. Items 3 to 5 of handoff 1222d "Left" (registry text, PLAN.md, fix ledger, design doc, build registration, gate-check,
   full incremental selftest-all on the head; the in-game Destroy() question).
