# 2585. Child trick-or-treat vandals roll an egg throw they can never do (trickoreggs, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `trickoreggs` (tuning `kTrickOrEggs`), default ON because it restores
EA's intended behavior. Source `mods/ts3fixes/src/TrickOrEggs.cs`, rule `TrickOrEggsCore.cs`, offline self-check
`tools/selftest/trickoreggs`, agent check `Fixes.TrickOrEggsCheck`.

## What EA does

- [verified, decompiled `TrickOrTreatSituation+CommitVandalism.Init`] the vandal first rolls
  `kTrickOrTreatVandalismChanceThrowEggs` (0.25 in code, 0.4 in the shipped tuning). On success it forces
  `TrickOrTreatThrowEggs` with `OnFailure` = go to the next lot. Otherwise it creates the `TrickOrTreatVandal` motive, picks
  a random result of `FindActionsForCommodity` and forces it.
- [verified, extracted interaction tuning, not committed] `TrickOrTreatSituation+TrickOrTreatThrowEggs+Definition` and its
  base `Door+PrankThrowingEggs` allow `AgeSpeciesValue="T"` only. The other `TrickOrTreatVandal` adverts (pumpkin stomp,
  flamingo, gnome kick, trash can) allow C,T,Y,A,E.
- [verified, `InteractionQueue.InsertInteraction` / `InteractionDefinition.Test` / `Autonomy.CheckAvailability`] a
  forced interaction is tested on insert, and the age test runs for user-directed priority too: a child gets
  `Tuning_Age`, the failure callback fires, and the group walks on with no vandalism.
- Vandals come from `TrickOrTreaters` (children and teens). So the egg share of every child's vandalism (no one home, or a
  Mean-Spirited, Evil or Inappropriate kid) is lost. The tunable's comment says that when the egg chance is not met "they
  will try to do another vandalism interaction randomly", which is EA's second branch.

## Fix

A swap of `CommitVandalism.Init` (method-body swap with an original stub; the class is private, found with
`GetNestedType`). When EA's own age test on the egg throw's tuning (`InteractionObjectPair(TrickOrTreatSingleton,
LotCurrent).Tuning.Availability`, `CASUtils.CASAGSAvailabilityFlagsFromCASAgeGenderFlags`) refuses the vandal, the egg
roll is skipped and EA's second branch runs with EA's own calls and callbacks (`OnCompletion`, `OnFailure`,
`GoToNextLotOrHome`). Teens, and any case where the tuning is not found, keep EA's Init.

- No tuning value changes. All trick-or-treaters (NPC and player groups); nothing teleported, faked or saved differently.
- The hook goes in only when the switch is on at load.
- Counters 13650 egg rolls skipped for a vandal the egg throw refuses, 13651 of those with no other vandalism found (EA's
  next lot), 13652 errors, 14540 would (the same case with the switch off, EA's Init ran). `TrickOrEggsCheck("result")`
  writes one log line with all four.

## Proof status and forced repro (not run yet)

On Spooky Day, put a `TrashcanOutside` on a resident lot whose household is away. Create a trick-or-treat situation with a
child NPC, set `kTrickOrTreatVandalismChanceThrowEggs` = 1 for the test only, and `SetState(new CommitVandalism(parent,
child, true))` by reflection. Off: OnFailure fires and no vandal interaction runs. On: KnockOver (or another vandal
interaction) runs, counter 13650.

Committed as repro `trickoreggs-force` (agent step `trickoreggs_force`, Baseline-BP-Spring, the active household's lot)
and queue `tools/harness/queues/force-trickoreggs-1221.json`. Off: verdict BROKEN and `trickoreggs_would` >= 1. On:
verdict FIXED and `trickoreggs_fixed` >= 1, `trickoreggs_errors` 0. Built from code, not yet run in game.

## Overlap

`trickortreatalarm` and the festival leads touch other members of the situation. simler90's core mod: `CommitVandalism.Init`
is the same as EA's.
