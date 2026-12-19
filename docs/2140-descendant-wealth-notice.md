# 2140: the descendants-changed money notice scores the descendants' worth (descwealthnotice)

Status: built 2026-12-19 from code (ilspycmd), offline self-check, not run in game. Default off.
Switches: `descwealthnotice` (`kDescWealthNotice`) and `descwealthnoticehh` (`kDescWealthNoticeHh`); both must be on.
Code: `mods/ts3fixes/src/DescWealthNotice.cs`, rule `DescWealthNoticeCore.cs`, self-check `tools/selftest/descwealthnotice`.
Counters: [10700] notice decisions changed (EA would have decided the other way), [10701] notices shown, [10702] errors
(EA's method ran). Slots 10703-10709 spare.

## Bug [verified, Sims3GameplaySystems `FutureDescendantService`]

- `FutureDescendantHouseholdInfo.CalculateHouseholdScores` (runs when the descendant specs are built before a future
  trip) scores the active household's **family funds** plus `RealEstateManager.GetValueOfAllProperties()`, or the total
  worth when EA's tunable `kUseActiveHouseholdHomeLotValue` is true (default false). It seeds
  `mPreviousHouseholdWealthScoreOnTNS` with that score. The future household's lot band comes from the same score.
- `FutureDescendantService.OnFundsChanged` (a `kFamilyFundsChanged` listener) always scores
  `CalculateTotalWorth()` (funds plus the home lot) plus properties, and shows "your descendants have changed"
  (`GeneralDescendantChange`, plus the `kDescendantsChanged` event) when its band differs from the saved one.

So the two sides compare different measures. With a valuable home and low funds, the first money change after a
trip shows the notice although nothing the descendants use moved. From then on the notice tracks total-worth bands,
so a real move of the funds band is missed while the house value keeps the total in its band. This was parked in
docs/572 ("descendant wealth notice compares two measures").

## Fix

With both switches on, a copy of `OnFundsChanged` scores the worth the way `CalculateHouseholdScores` does (EA's
own tunable decides funds or total worth) and otherwise does what EA does: band test against
`mPreviousHouseholdWealthScoreOnTNS`, store the new score, EA's private `ShowDescendantsChangedTns`. All decisions are
made before anything is written. Any missing member: not patched (applied log). Any error before the writes: EA's
method runs. No EA value is changed.

Every progenitor is a household Sim and the score is saved, so the household switch is needed too.

## Check

Offline: `node tools/selftest/descwealthnotice/run.ts` (EA's total-worth measure as the mutant).
In game (not run): an Into the Future household with a valuable home and low funds; travel to the future and back;
earn or spend a little. Off: the notice can show; on: it shows only when the funds band moves. The live-hook map
(`CheckLiveMap.cs`) names the hook and the members it needs.
