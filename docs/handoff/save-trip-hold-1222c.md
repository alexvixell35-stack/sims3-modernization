# Handoff 3: save-trip-hold-1222 (design read, no code changed yet)

Branch `bugfix/save-trip-hold-1222`, worktree `.claude/worktrees/save-audit-1222`. Read with save-trip-hold-1222b.md.
Only done in this round: counters 9636-9638 reserved (`fixes-9636`, int[9639]).

## Rodney's decision (2026-12-22), trip home, urn will not attach
The household goes home on the last try, old save kept as a full copy (as built). Repair the urn first. If it cannot be
repaired leave it broken; if it would then have no owner, delete the urn. "No owner" = the urn no longer points to a dead
Sim's record that still exists. Delete only the urn object, never a Sim's record; owner not readable for sure = leave
broken; no delete before the full copy exists. Log Sim, urn, outcome (repaired, left broken, deleted), with counters
(9636 repaired, 9637 left broken, 9638 deleted). Also goes into the design doc.

## Design worked out (CloudedBornUrn.cs, not written)
- `BuTripRefuse`: after `BuSaveAttach`, if `sThBack && sThLast`, run a last try on parks that are not `In`:
  1. judge the owner BEFORE any Fixup (`BuOwnerless`: 1 none, 0 owned, -1 unreadable). d = the paged-in urn's
     `DeadSimsDescription` if non-null, else `p.Desc`. null = 1. `IsValidDescription` = 0. Invalid AND private
     `mGenealogy` == null (EA's Dispose signature) = 1. Invalid with genealogy = 0 (flag is false before Fixup). Throw = -1.
  2. repair: if owned and `CreatedSim == null`, `p.Desc.Fixup()`; then `BuReattach()` and `BuSaveAttach()` once.
  3. restored or `In` = repaired; owner 1 = `p.Doomed = true`; else left broken. Clear `Doomed` at each trip check.
- Delete after the copy: in `SgKeepWrite` (CloudedSaveGuard.cs ~758-790), after `ea()`, only `travel && res == 1`, only
  guids in `us`: rejudge (still 1, not `In`/`Stuck`); if the page-in made an urn (`f != p.Logic`): skip when a Sim's
  `WorldBuilderDeath.ClaimedGrave` is it (EA's Urnstone.Dispose with no description destroys that Sim) or `MyGhost` set;
  set `f.DeadSimsDescription = null`, `f.Destroy()`. Then drop the park and its `sCiHeld` entry. Doomed without a copy =
  log left broken, 9637.

## Verified this round (decompile)
- `Urnstone.Dispose`: null description destroys claiming Sims; non-null with no CreatedSim disposes the description.
- `SimDescription.Dispose` sets `mIsValidDescription = false` and `mGenealogy = null`; `Fixup` sets the flag true.
- `UpdateDaysSpentInWorld` is a plain `+=` (negative is symmetric). Callers: TravelUtil 1159, Household 3963 (day past
  trip length, not travelling). Check that the Household caller cannot leave a stale `sThDays` entry that a later
  HomeHook takes off (entries clear only in `ThDaysApply`).

## Left (all of the task)
1. Red checks. travelhold/run.ts: 4 shape FAILs ("stuck trip is EA's own cancel", "trip home goes only after a good
   hold", "last round loads beside", "all hooks or none" = now 5 patches). The protections are in CloudedTravelHold.cs
   (BoardHook try/finally, ThHomeTask with ThDaysApply lines, ThHomeHold `sThLast = sThOut = sThBack = false`):
   confirm each, then fix the regex. saveaudit f3-trip: anchor is now
   `if (!ok) { ThDaysApply(sThHeld, -1); ThHomeOff(); if (!SbBusy()) SaveThaw(); }`; stubs need ThDaysApply, sThHeld.
   th-board likely needs sThFare/CloudedTravelFare/ThCost/ThPay/Simulator stubs.
2. Urn rule above; extend saveaudit `bu-attach` (same method list, add BuOwnerless, last try, delete) with cases
   repaired / left broken / deleted / unreadable kept / no copy kept, with mutants.
3. Tests: visa days once (HomeHook, ThDaysTake/Apply, ThHomeTask), fare in travelhold/TravelHoldTest.cs
   (`CloudedTravelFare` in CloudedTravelHoldCore.cs) plus `// mutant:` lines, healthy trip never held.
4. docs/registry.md text for 9636-9638, PLAN.md line, fix ledger rows, build `fixes.save-trip-hold-1222`, design doc.
5. Run managed build, travelhold, saveaudit, savebarrier, saveguard, householdexempt, cloudedcarry, check-docs-code.

Not ours: the safety copy at departure (step d).
