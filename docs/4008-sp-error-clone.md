# 4008. Story scoring clones only what an action changes (sperrorclone, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `sperrorclone` (tuning `kSpErrorClone`), default ON (performance).
Source `mods/ts3fixes/src/SpErrorClone.cs`, check `Fixes.SpErrorCloneCheck run|result` (`SpErrorCloneChecks.cs`).

## The problem

- [verified, decompiled `Demographics.ScoreAction`, `CalculateNewError`, `StoryProgressionService.TryOneAction`] Story
  progression scores every candidate action by the town's error after it. `CalculateNewError` clones every demographic
  (about 35), calls `StartChangeCollection` on each, lets the action apply its change to the clones
  (`UpdateDemographics`), and sums `EndChangeCollectionError`. A histogram clone copies its value array and its
  `StartChangeCollection` allocates two lists.
- [verified, decompiled `Demographics.Demographic` and its subclasses] An action reaches a demographic only through the
  `Add` / `Remove` / `Modify` overloads, in four families (lot; household and household spec; Sim and Sim spec;
  relationship spec). A demographic that does not override any method of the families the action calls keeps its
  state, and its clone's `EndChangeCollectionError` is the start error: for a single-valued demographic the `Error` of
  the unchanged value, for a histogram the error taken at `StartChangeCollection`. Both are the original's `Error`.
- A relationship change, for example, reaches only the relationship demographics, yet all of them are cloned. Cloning
  everything to score one change is a work-saving shortcut.

## Fix

A swap of `CalculateNewError`:

1. the action applies its change to one recording probe (a `Demographic` that notes which overload family is called);
2. only demographics whose type overrides a method of a called family are cloned (with their own virtual `Clone`),
   started, and handed to the action (`Modify`'s default calls `Remove` and `Add` of the same family, so families are
   whole);
3. every other demographic adds its `Error`.

A call to any other member (`Error`, `BucketOf`, `Complete`, ...), an empty record, or an error falls back to EA's full
clone. The sum is EA's to float rounding. No EA tuning value changes. The action's `UpdateDemographics` runs twice
(probe, then clones); it only reads the world.

Existing hooks: upstream's Batch588 hooks on some demographics' `Clone` / `Add` (HouseholdTooBig / TooSmall, Horse,
LotDensity) and on `CombinationAction.UpdateDemographics` stay in the path: clones come from the virtual `Clone`, and the
combination hook runs for both passes. simler90's core mod changes `Demographics` (GetBadDemographic and the mermaid
option) but not `CalculateNewError` (docs/data/mod-method-diff.csv); its own demographic types, if any, are judged by
the same override test.

## Counters

| Slot | Meaning |
|------|---------|
| 37680 | would: EA's full clone, runtime switch off |
| 37681 | actions scored the short way |
| 37682 | clones skipped (sum) |
| 37683 | EA fallbacks (an unknown member called, or nothing called) |
| 37684 | errors (EA's full clone) |

## Proof status

Forced repro `sperrorclone-force`, queue `tools/harness/queues/force-sperrorclone-1222.json`. The agent step builds
story actions with EA's own factories (befriend, antagonize, romance, merge, job), scores each with the live
`CalculateNewError` and with EA's rule written out in the handler as a reference; only clones change and no action runs.
Off must raise `would` 37680, on 37681 and 37682 with every value equal to the reference (relative 1e-4), errors 37684 at
0. Built from code, not yet run in game; the saving is not measured in game yet.
