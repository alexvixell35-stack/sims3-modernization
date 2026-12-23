# 2751. Trip merge: fields dropped or reset when a traveller comes home (tripmergefields, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `tripmergefields` (tuning `kTripMergeFields`), default ON because it restores EA's intended behavior. Source: `mods/ts3fixes/src/TripMergeFields.cs`. Counters 28752-28759.

## Cause

[verified, decompiled `SimDescription.MergeTravelInformation`, `CelebrityManager`, the `Skill` subclasses]

When a traveller comes home (or revisits a world that kept a copy of the Sim), EA imports the travelling description and copies it field by field into the resident one: `SimDescription.MergeTravelInformation` calls `CelebrityManager.MergeTravelData` and, per skill, the virtual `Skill.MergeTravelData`. Each override lists its fields by hand. Comparing every override with the class's `ExportContent` / `ImportContent` shows three shapes of omission.

| Shape | Class | Fields | Effect |
|---|---|---|---|
| A: exported and imported, not merged | `CelebrityManager` | `mFalselyAccusedCount`, `mPubliclyDisgracedCount`, `mDiscountCount`, `mFreebiesCount`, `mMoneySaved`, `mBarsVisitedCount`, `mNumberOfTimesPhotographed`, `mAutographsSignedCount` | celebrity-journal counts earned on a trip are lost |
| A | `SculptingSkill` | `mHighestValueSculptureSold`, `mTotalMoneyEarned` | skill-journal numbers from the trip lost |
| A | `Jumping` | `mLowSuccesses` | same |
| A | `Bartending` | `mIsAutoPickIngredientsEnabled`, 5 `mLifetimeOpportunity...IsNew` flags | the auto-pick setting chosen on the trip is lost; "new" badges seen on the trip come back |
| A | `CatHuntingSkill` | 4 `mOpp...IsNew` flags | badges come back |
| A | `InventingSkill` | `mOppKnowFrankensimRecipeIsNew` (its 4 sibling flags are merged) | badge comes back |
| A | `ScienceSkill` | `mFreeRangeScientistIsNew`, `mExperiencedExperimentalistIsNew` | badges come back |
| A | `FutureSkill` | `mFoodSynthesized`, `mDigitalDreamer` | the synthesized-food count from a Future trip is lost |
| B: merged, never exported | `Collecting` | `mAmateurRockCollectorIsNew` | the imported copy holds the constructor default (`true`): the badge is "new" again after every trip |
| B | `StreetArtSkill` | `mPreventGettingCaught` | set while a mural commission is active; reset to `false` by any trip, so the Sim can be caught by the police while on the commission |
| C: merged and exported, not imported | `Racing` | `mChampionRacehorseIsNew`, `mLongDistanceRacerIsNew`, `mEnduranceEquineIsNew` | as B: the three badges are "new" again after every trip |

## Fix

- A: before EA's merge, the travel copy's value is written to the resident object (the overrides do not touch these fields).
- B: the home value is kept: it is written to the travel copy (a throw-away that EA disposes after the import) before EA's merge copies it back.
- C: after EA's `Racing.ImportContent`, the three flags are read with the keys EA's `ExportContent` writes them with (default: the current value), so the merge then copies the trip's value.

Every skill override calls `base.MergeTravelData` first, so one hook on `Skill.MergeTravelData` covers all skills; with `CelebrityManager.MergeTravelData` and `Racing.ImportContent` that is three hooks, installed only when the switch is on at load. Only travellers are merged (the active household); no teleport, no fake; what is saved differs only by the values EA's export already carried.

## Counters

| Slot | Meaning |
|---|---|
| 28752 | would: switch off, a field value EA's merge or import drops (one per differing field) |
| 28753 | fixed: a field value carried over |
| 28754 | errors |
| 28755-28759 | spare |

## Proof status

Not run in game yet. Forced repro `tripmergefields-force` (queue `tools/harness/queues/force-tripmergefields-1222.json`) is built but not yet run.

The harness cannot travel, so the repro calls EA's own `MergeTravelData` on two pairs of throw-away skill objects no Sim owns: a `Jumping` travel copy with 123 low jumps cleared merged into a fresh one (shape A) and a fresh `StreetArtSkill` travel copy merged into one with the commission flag set (shape B). Off: 0 and `False` at home (would 28752 +2). On: 123 and `True` (fixed 28753 +2). `CelebrityManager` and `Racing.ImportContent` are not forced (event listeners, property stream); they use the same carry routine, and the step checks that all 27 fields of the table were found.

## Siblings checked

Roslyn sweep of every `Merge*` method against the class's export and import key sets (67 methods, 136 raw hits). Fixed here: all hits of the three shapes above. Not a bug: `Photography.mOpp*Completed` (recomputed), `Fishing` and `Collecting` info fields (inside the merged containers), `RidingSkill.mJumpCompetitionsWon` (read as an array), `CelebrityManager.mBabyLevel` (set at birth only), `SimDescription` core fields (`CopyCoreFileds`), `LifeEventManager` (merged as a whole). Already fixed elsewhere: `Household.mUnpaidBills`, `MidlifeCrisisManager`, `VisaManager.mLastTimeOnVacation` (docs/2052), `BotBuildingSkill` (nanitemerge).

## Overlap

- docs/2052 / PR #1127 hook `Household.MergeTravelData` and `SimDescription.MergeTravelInformation`; upstream hooks `BotBuildingSkill.MergeTravelData` and `Writing.MergeTravelData`. None of them is swapped here (the base `Skill.MergeTravelData` and `CelebrityManager.MergeTravelData` are), and none of these fields is touched there.
- docs/620 (moodlets) and PR #1243 (`travelnewcar`) do not touch the merge.
